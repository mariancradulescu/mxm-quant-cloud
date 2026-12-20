// MXM Val 9 Adversarial Checks — CausalOnlineRlsSignalEngine + Two-Tier Pre-Allocator Risk Cap.
// Synthetic & adversarial invariants only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using Mxm.Core;
using Mxm.Core.CleanSlate;

internal static class W9CausalRlsSignalChecks
{
    private const long HourMs = 3_600_000L;

    public static void Run(Action<bool, string> check)
    {
        TestSyntheticSignalRecovery(check);
        TestRandomWalkAutoSilencing(check);
        TestAntiLookAheadBitExact(check);
        TestScaleSymbolPermutationAndCapitalInvariance(check);
        TestCovarianceNumericalStabilityUnderAdversarialShocks(check);
        TestTwoTierWclCapNormalThrottleMultilotAndFailClosed(check);
    }

    private static void TestSyntheticSignalRecovery(Action<bool, string> check)
    {
        // Deterministic multi-symbol synthetic trending/momentum series with strong post-cost SNR.
        // Strictly causal: RLS starts at w = 0 and learns purely from matured H1 returns.
        var cfg = new CausalOnlineRlsConfig
        {
            HorizonsHours = new[] { 4, 8 },
            MinPooledEffectiveObservations = 20.0d,
            LcbZ = 0.75d,
        };
        var engine = new CausalOnlineRlsSignalEngine(cfg);
        var shadow = new ShadowCounterfactualReplay(new ShadowReplayConfig { MaxPendingEpisodes = 4096 });
        var symbols = new[] { "SYN_A", "SYN_B", "SYN_C" };
        var prices = new Dictionary<string, double> { ["SYN_A"] = 100d, ["SYN_B"] = 50d, ["SYN_C"] = 200d };
        var regSign = new Dictionary<string, double> { ["SYN_A"] = 1d, ["SYN_B"] = -1d, ["SYN_C"] = 1d };
        var prevRet = new Dictionary<string, double> { ["SYN_A"] = 0d, ["SYN_B"] = 0d, ["SYN_C"] = 0d };

        long rng = 0x13579BDF2468ACE1L;
        double NextUnit()
        {
            rng = unchecked(rng * 6364136223846793005L + 1442695040888963407L);
            return ((rng >> 33) & 0x7FFFFFFF) / (double)0x7FFFFFFF * 2.0d - 1.0d;
        }

        const int totalBars = 600;
        double shadowNetSum = 0d;
        int shadowMatured = 0;
        int emitted = 0;
        var baseMs = 1_700_000_000_000L;

        for (var t = 0; t < totalBars; t++)
        {
            var openMs = baseMs + t * HourMs;
            var closeMs = openMs + HourMs;
            var batch = new List<CausalRlsH1Bar>(symbols.Length);
            var quotes = new Dictionary<string, ShadowClosedQuote>(symbols.Length, StringComparer.Ordinal);

            foreach (var sym in symbols)
            {
                // Persistent AR(1) momentum + slow regime flips so RLS must learn momentum (not just constant bias).
                if (t > 0 && t % 120 == 0) regSign[sym] = -regSign[sym];
                var noise = 0.0008d * NextUnit();
                var r = 0.65d * prevRet[sym] + 0.0014d * regSign[sym] + noise;
                r = Math.Clamp(r, -0.02d, 0.02d);
                prevRet[sym] = r;

                var openP = (decimal)prices[sym];
                var closeP = (decimal)(prices[sym] * (1.0d + r));
                var highP = Math.Max(openP, closeP) * 1.0006m;
                var lowP = Math.Min(openP, closeP) * 0.9994m;
                prices[sym] = (double)closeP;

                batch.Add(new CausalRlsH1Bar(sym, openMs, closeMs, openP, highP, lowP, closeP, 0.8d, 3.0d));
                quotes[sym] = new ShadowClosedQuote(sym, closeP, 0.8d, 0.6d, 0d, 0.5d, 0d);
            }

            var matured = shadow.OnBarClosed(t, quotes);
            for (var m = 0; m < matured.Count; m++)
            {
                shadowMatured++;
                shadowNetSum += matured[m].NetShadowBps;
            }

            var cands = engine.OnTimestampClosed(closeMs, batch);
            foreach (var c in cands)
            {
                emitted++;
                shadow.EnqueueEpisode(new ShadowEpisodeCandidate(
                    c.Symbol, c.Direction, c.HorizonHours, (decimal)prices[c.Symbol], c.EstimatedTrueCostBps,
                    new[] { c.PredictedGrossEdgeBps, c.ScoreLowerBound, c.SigmaHorizon * 10_000d, 0d, 0d, 0d, 0d, 0d },
                    new[] { c.PredictedGrossEdgeBps, c.EdgeLcbBps, c.PredictedGrossEdgeBps },
                    t, t + c.HorizonHours, closeMs, null, c.FamilyId, c.Timeframe, c.PredictedGrossEdgeBps, 1.0d));
            }
        }

        var meanShadowNetBps = shadowMatured > 0 ? shadowNetSum / shadowMatured : 0d;
        var tele = engine.GetTelemetrySnapshot();
        check(emitted > 20 && shadowMatured > 20 && meanShadowNetBps > 0d && shadowNetSum > 0d && tele.TotalPooledUpdates > 200,
            $"W9_SYNTHETIC_SIGNAL_RECOVERY_POSITIVE_SHADOW_AND_NET (emitted={emitted}, matured={shadowMatured}, meanNetBps={meanShadowNetBps:F2})");
    }

    private static void TestRandomWalkAutoSilencing(Action<bool, string> check)
    {
        // Pure zero-drift random walk (SNR = 0) with realistic round-trip cost (6 bps).
        // LCB gate + L2 ridge shrinkage must auto-silence almost all evaluations.
        var cfg = new CausalOnlineRlsConfig
        {
            HorizonsHours = new[] { 4, 8, 16, 24 },
            MinPooledEffectiveObservations = 30.0d,
            LcbZ = 0.75d,
        };
        var engine = new CausalOnlineRlsSignalEngine(cfg);
        var symbols = new[] { "RW_1", "RW_2", "RW_3" };
        var prices = new Dictionary<string, double> { ["RW_1"] = 100d, ["RW_2"] = 100d, ["RW_3"] = 100d };

        ulong state = 0x9E3779B97F4A7C15UL;
        double NextCentered()
        {
            // Sum of 4 uniform draws -> symmetric zero-mean pseudo-Gaussian.
            double s = 0d;
            for (var k = 0; k < 4; k++)
            {
                state = unchecked(state * 2862933555777941757UL + 3037000493UL);
                s += ((state >> 33) & 0x7FFFFFFFUL) / (double)0x7FFFFFFFUL - 0.5d;
            }
            return s;
        }

        const int totalBars = 500;
        var baseMs = 1_700_000_000_000L;
        for (var t = 0; t < totalBars; t++)
        {
            var openMs = baseMs + t * HourMs;
            var closeMs = openMs + HourMs;
            var batch = new List<CausalRlsH1Bar>(symbols.Length);
            foreach (var sym in symbols)
            {
                var r = 0.0020d * NextCentered();
                var openP = (decimal)prices[sym];
                var closeP = (decimal)(prices[sym] * (1.0d + r));
                var highP = Math.Max(openP, closeP) * 1.0005m;
                var lowP = Math.Min(openP, closeP) * 0.9995m;
                prices[sym] = (double)closeP;
                batch.Add(new CausalRlsH1Bar(sym, openMs, closeMs, openP, highP, lowP, closeP, 2.0d, 6.0d));
            }
            engine.OnTimestampClosed(closeMs, batch);
        }

        var tele = engine.GetTelemetrySnapshot();
        var postWarmupEvals = Math.Max(1L, tele.TotalEvaluations - tele.WarmupRejects);
        var admissionRate = (double)tele.EmittedCandidates / postWarmupEvals;
        check(tele.TotalPooledUpdates > 300 && admissionRate < 0.10d,
            $"W9_RANDOM_WALK_AUTO_SILENCING (emitted={tele.EmittedCandidates}/{postWarmupEvals}, rate={admissionRate:P2})");
    }

    private static void TestAntiLookAheadBitExact(Action<bool, string> check)
    {
        var cfg = new CausalOnlineRlsConfig
        {
            HorizonsHours = new[] { 4, 8 },
            MinPooledEffectiveObservations = 10.0d,
        };
        var eBase = new CausalOnlineRlsSignalEngine(cfg);
        var ePert = new CausalOnlineRlsSignalEngine(cfg);

        const int cutoffT = 220;
        const int totalBars = 280;
        var baseMs = 1_700_000_000_000L;

        static List<CausalRlsH1Bar> MakeBatch(int t, long baseMs, bool perturbAfterCutoff)
        {
            var openMs = baseMs + t * HourMs;
            var closeMs = openMs + HourMs;
            var syms = new[] { "S1", "S2" };
            var list = new List<CausalRlsH1Bar>(2);
            for (var i = 0; i < syms.Length; i++)
            {
                var mult = (perturbAfterCutoff && t > cutoffT) ? (i == 0 ? 1.85d : 0.45d) : 1.0d;
                var p0 = (100.0d + 0.08d * t + (i == 0 ? 0.5d : -0.3d) * ((t % 12) - 6)) * mult;
                var p1 = (100.0d + 0.08d * (t + 1) + (i == 0 ? 0.5d : -0.3d) * (((t + 1) % 12) - 6)) * mult;
                var openP = (decimal)Math.Max(1.0d, p0);
                var closeP = (decimal)Math.Max(1.0d, p1);
                list.Add(new CausalRlsH1Bar(syms[i], openMs, closeMs, openP, Math.Max(openP, closeP) * 1.001m,
                    Math.Min(openP, closeP) * 0.999m, closeP, 1.0d, 3.0d));
            }
            return list;
        }

        bool bitExactUpToCutoff = true;
        for (var t = 0; t < totalBars; t++)
        {
            var closeMs = baseMs + (t + 1) * HourMs;
            var outA = eBase.OnTimestampClosed(closeMs, MakeBatch(t, baseMs, perturbAfterCutoff: false));
            var outB = ePert.OnTimestampClosed(closeMs, MakeBatch(t, baseMs, perturbAfterCutoff: true));

            if (t <= cutoffT)
            {
                if (outA.Count != outB.Count) { bitExactUpToCutoff = false; break; }
                for (var k = 0; k < outA.Count; k++)
                {
                    if (outA[k].Symbol != outB[k].Symbol ||
                        outA[k].HorizonHours != outB[k].HorizonHours ||
                        outA[k].Direction != outB[k].Direction ||
                        BitConverter.DoubleToInt64Bits(outA[k].PredictedGrossEdgeBps) != BitConverter.DoubleToInt64Bits(outB[k].PredictedGrossEdgeBps) ||
                        BitConverter.DoubleToInt64Bits(outA[k].StandardErrorBps) != BitConverter.DoubleToInt64Bits(outB[k].StandardErrorBps) ||
                        BitConverter.DoubleToInt64Bits(outA[k].StopDistanceFraction) != BitConverter.DoubleToInt64Bits(outB[k].StopDistanceFraction))
                    {
                        bitExactUpToCutoff = false;
                        break;
                    }
                }
                if (t == cutoffT)
                {
                    eBase.TryGetPooledWeights(4, out var wA);
                    ePert.TryGetPooledWeights(4, out var wB);
                    eBase.TryGetPooledCovarianceMatrix(4, out var pA);
                    ePert.TryGetPooledCovarianceMatrix(4, out var pB);
                    for (var i = 0; i < CausalOnlineRlsSignalEngine.FeatureDimension; i++)
                    {
                        if (BitConverter.DoubleToInt64Bits(wA[i]) != BitConverter.DoubleToInt64Bits(wB[i]))
                            bitExactUpToCutoff = false;
                        for (var j = 0; j < CausalOnlineRlsSignalEngine.FeatureDimension; j++)
                            if (BitConverter.DoubleToInt64Bits(pA[i, j]) != BitConverter.DoubleToInt64Bits(pB[i, j]))
                                bitExactUpToCutoff = false;
                    }
                }
            }
        }

        // Explicit future observation rejection fail-closed
        var futureLabelOk = eBase.ObserveMaturedLabel(
            "S1", 4, new double[CausalOnlineRlsSignalEngine.FeatureDimension], 25.0d,
            labelCloseTimeUtcMs: baseMs + 999L * HourMs,
            decisionTimeUtcMs: baseMs + 500L * HourMs);
        var futureBar = new CausalRlsH1Bar("S1", baseMs + 500L * HourMs, baseMs + 501L * HourMs, 100m, 101m, 99m, 100.5m, 1d, 3d);
        var futureBarOut = eBase.OnTimestampClosed(baseMs + 500L * HourMs, new[] { futureBar });
        var tele = eBase.GetTelemetrySnapshot();

        check(bitExactUpToCutoff && !futureLabelOk && futureBarOut.Count == 0 && tele.IgnoredFutureUpdates == 2,
            "W9_ANTI_LOOKAHEAD_BIT_EXACT_AND_FUTURE_REJECTED");
    }

    private static void TestScaleSymbolPermutationAndCapitalInvariance(Action<bool, string> check)
    {
        var cfg = new CausalOnlineRlsConfig { HorizonsHours = new[] { 4, 8 }, MinPooledEffectiveObservations = 10.0d };
        var e1 = new CausalOnlineRlsSignalEngine(cfg);
        var e2 = new CausalOnlineRlsSignalEngine(cfg);

        var baseMs = 1_700_000_000_000L;
        IReadOnlyList<CausalRlsSignalCandidate> last1 = Array.Empty<CausalRlsSignalCandidate>();
        IReadOnlyList<CausalRlsSignalCandidate> last2 = Array.Empty<CausalRlsSignalCandidate>();

        for (var t = 0; t < 240; t++)
        {
            var openMs = baseMs + t * HourMs;
            var closeMs = openMs + HourMs;
            var pA0 = (decimal)(100.0d + 0.12d * t);
            var pA1 = (decimal)(100.0d + 0.12d * (t + 1));
            var pB0 = (decimal)(50.0d + 0.04d * t);
            var pB1 = (decimal)(50.0d + 0.04d * (t + 1));

            // Engine 1: names ("ALPHA", "BETA"), price scale 1x, order [A, B]
            var b1 = new[]
            {
                new CausalRlsH1Bar("ALPHA", openMs, closeMs, pA0, Math.Max(pA0, pA1) * 1.001m, Math.Min(pA0, pA1) * 0.999m, pA1, 1.0d, 3.0d),
                new CausalRlsH1Bar("BETA", openMs, closeMs, pB0, Math.Max(pB0, pB1) * 1.001m, Math.Min(pB0, pB1) * 0.999m, pB1, 1.0d, 3.0d),
            };
            // Engine 2: renamed ("SYM_01", "SYM_02"), price scale 10x, reversed input order [B, A]
            var b2 = new[]
            {
                new CausalRlsH1Bar("SYM_02", openMs, closeMs, pB0 * 10m, Math.Max(pB0, pB1) * 10.01m, Math.Min(pB0, pB1) * 9.99m, pB1 * 10m, 1.0d, 3.0d),
                new CausalRlsH1Bar("SYM_01", openMs, closeMs, pA0 * 10m, Math.Max(pA0, pA1) * 10.01m, Math.Min(pA0, pA1) * 9.99m, pA1 * 10m, 1.0d, 3.0d),
            };
            last1 = e1.OnTimestampClosed(closeMs, b1);
            last2 = e2.OnTimestampClosed(closeMs, b2);
        }

        bool match = last1.Count == last2.Count && last1.Count > 0;
        if (match)
        {
            var map1 = new Dictionary<(string, int), CausalRlsSignalCandidate>();
            foreach (var c in last1) map1[(c.Symbol == "ALPHA" ? "1" : "2", c.HorizonHours)] = c;
            foreach (var c2 in last2)
            {
                var k = (c2.Symbol == "SYM_01" ? "1" : "2", c2.HorizonHours);
                if (!map1.TryGetValue(k, out var c1) ||
                    c1.Direction != c2.Direction ||
                    Math.Abs(c1.PredictedGrossEdgeBps - c2.PredictedGrossEdgeBps) > 1e-9d ||
                    Math.Abs(c1.StopDistanceFraction - c2.StopDistanceFraction) > 1e-9d)
                {
                    match = false;
                    break;
                }
            }
        }

        // Dynamic capital invariance: 300 EUR vs 3,000 EUR -> exact 10x caps and exact same % of equity.
        var cap300 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(300m, 300m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var cap3000 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(3000m, 3000m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var capitalInvariant = cap300.Valid && cap3000.Valid &&
            cap300.StopRiskCapEur == 10.50m && cap3000.StopRiskCapEur == 105.00m &&
            cap300.StressWclCapEur == 37.50m && cap3000.StressWclCapEur == 375.00m &&
            (cap300.StopRiskCapEur / 300m) == (cap3000.StopRiskCapEur / 3000m) &&
            (cap300.StressWclCapEur / 300m) == (cap3000.StressWclCapEur / 3000m);

        check(match && capitalInvariant, "W9_SCALE_SYMBOL_PERMUTATION_AND_CAPITAL_INVARIANCE");
    }

    private static void TestCovarianceNumericalStabilityUnderAdversarialShocks(Action<bool, string> check)
    {
        var cfg = new CausalOnlineRlsConfig { HorizonsHours = new[] { 4 } };
        var engine = new CausalOnlineRlsSignalEngine(cfg);

        var collinear = new double[CausalOnlineRlsSignalEngine.FeatureDimension];
        for (var step = 0; step < 2500; step++)
        {
            var baseVal = ((step % 17) - 8) * 0.4d;
            collinear[0] = 1.0d;
            for (var j = 1; j < CausalOnlineRlsSignalEngine.FeatureDimension; j++)
                collinear[j] = baseVal; // perfectly collinear features

            var target = (step % 250 == 0) ? 1e6d : ((step % 250 == 125) ? -1e6d : baseVal * 12.0d);
            engine.ObserveMaturedLabel("ADV_SYM", 4, collinear, target, step * HourMs, step * HourMs);
        }

        // Inject NaN and Infinity fail-closed (must not throw or poison state)
        var nanVec = new double[CausalOnlineRlsSignalEngine.FeatureDimension];
        nanVec[3] = double.NaN;
        var infVec = new double[CausalOnlineRlsSignalEngine.FeatureDimension];
        infVec[5] = double.PositiveInfinity;
        var okNan = engine.ObserveMaturedLabel("ADV_SYM", 4, nanVec, 10d, 3000 * HourMs, 3000 * HourMs);
        var okInf = engine.ObserveMaturedLabel("ADV_SYM", 4, infVec, double.NaN, 3001 * HourMs, 3001 * HourMs);

        var gotP = engine.TryGetPooledCovarianceMatrix(4, out var p);
        var gotW = engine.TryGetPooledWeights(4, out var w);
        bool stable = gotP && gotW && !okNan && !okInf;
        if (stable)
        {
            for (var i = 0; i < CausalOnlineRlsSignalEngine.FeatureDimension; i++)
            {
                if (!double.IsFinite(w[i]) || !double.IsFinite(p[i, i]) ||
                    p[i, i] < cfg.DiagonalFloor - 1e-12d || p[i, i] > cfg.DiagonalCap + 1e-12d)
                    stable = false;
                for (var j = 0; j < CausalOnlineRlsSignalEngine.FeatureDimension; j++)
                {
                    if (!double.IsFinite(p[i, j]) || Math.Abs(p[i, j] - p[j, i]) > 1e-12d)
                        stable = false;
                }
            }
            // Verify x^T P x >= 0 on probing vectors
            for (var k = 0; k < CausalOnlineRlsSignalEngine.FeatureDimension; k++)
            {
                var v = new double[CausalOnlineRlsSignalEngine.FeatureDimension];
                v[k] = 1.0d;
                v[(k + 1) % CausalOnlineRlsSignalEngine.FeatureDimension] = -1.0d;
                double q = 0d;
                for (var i = 0; i < CausalOnlineRlsSignalEngine.FeatureDimension; i++)
                    for (var j = 0; j < CausalOnlineRlsSignalEngine.FeatureDimension; j++)
                        q += v[i] * p[i, j] * v[j];
                if (!double.IsFinite(q) || q < -1e-9d) stable = false;
            }
        }

        check(stable, "W9_COVARIANCE_NUMERICAL_STABILITY_2500_SHOCKS_AND_NAN_FAIL_CLOSED");
    }

    private static void TestTwoTierWclCapNormalThrottleMultilotAndFailClosed(Action<bool, string> check)
    {
        // 1. FX min-lot (EURUSD-like: 1,000 notional EUR, 2% flash-gap, 0.6% stop -> StopRisk ~6.36 <= 10.50, StressWCL ~26.26 <= 37.50)
        var capsNormal = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(300m, 300m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var stopPerUnit = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(
            stopDistancePrice: 0.006m, adverseSlippagePrice: 0.0002m, eurPerUnitPerPrice: 1.0m,
            entryCostPerUnitEur: 0.00003m, closeCostPerUnitEur: 0.00003m, spreadPrice: 0.0001m);
        var stressPerUnit = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
            ContinuousRiskConfig.Canonical, "fx_eur_usd", "SYNTH_FX", referencePrice: 1.0m,
            stopDistancePrice: 0.006m, adverseSlippagePrice: 0.0002m, eurPerUnitPerPrice: 1.0m,
            gapFractionQ99: 0.020m, canCrossClose: true, entryCostPerUnitEur: 0.00003m, closeCostPerUnitEur: 0.00003m);

        var (maxU, rejNormal) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(
            capsNormal, stopPerUnit, stressPerUnit, minVolumeUnits: 1000m, volumeStepUnits: 1000m, maxVolumeUnits: 100_000m);
        var postMinLotOk = CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
            capsNormal, 1000m, stopPerUnit, 1000m * stressPerUnit, out _);
        var postMultiLotBlocked = !CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
            capsNormal, 2000m, stopPerUnit, 2000m * stressPerUnit, out var multiRej) &&
            multiRej == CausalUnitEconomicsGovernance.RejectTwoTierStopCap;

        check(capsNormal.Valid && maxU == 1000m && string.IsNullOrEmpty(rejNormal) && postMinLotOk && postMultiLotBlocked,
            "W9_TWO_TIER_FX_MINLOT_UNLOCKED_AND_MULTILOT_CAPPED");

        // 2. DD-Throttle tightening (14% DD -> m_DD = 0.675; 18% DD -> m_DD = 0.35)
        var dd14 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(258m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);
        var dd18 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(246m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);
        var capsDd14 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(258m, 300m, dd14.WclCapMultiplier, LegacyGovernanceConfigs.Val9TwoTier);
        var capsDd18 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(246m, 300m, dd18.WclCapMultiplier, LegacyGovernanceConfigs.Val9TwoTier);

        var (_, rejDd18) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(
            capsDd18, stopPerUnit, stressPerUnit, 1000m, 1000m, 100_000m);
        var postDd18Blocked = !CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
            capsDd18, 1000m, stopPerUnit, 1000m * stressPerUnit, out var postDd18Rej);

        check(capsDd14.Valid && capsDd18.Valid &&
              capsDd18.StopRiskCapEur < capsDd14.StopRiskCapEur && capsDd14.StopRiskCapEur < capsNormal.StopRiskCapEur &&
              capsDd18.StressWclCapEur < capsDd14.StressWclCapEur && capsDd14.StressWclCapEur < capsNormal.StressWclCapEur &&
              rejDd18 == CausalUnitEconomicsGovernance.RejectTwoTierStopCap &&
              postDd18Blocked && postDd18Rej == CausalUnitEconomicsGovernance.RejectTwoTierStopCap,
            "W9_TWO_TIER_DD_THROTTLE_MONOTONIC_AND_POST_GUARD_BLOCKS");

        // 3. Tier 2 Stress-WCL cap specifically triggered when StopRisk passes Tier 1 but StressWCL violates Tier 2
        var postStressOnlyBlocked = !CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
            capsNormal, 1000m, stopPerUnit, 40.00m, out var stressRej);

        // 4. Fail-closed on invalid config, negative equity, and decimal overflow
        var badCfg = new TwoTierRiskCapConfig { StopRiskEquityCapFraction = 0.20m, StressWclEquityCapFraction = 0.10m };
        var capsBadCfg = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(300m, 300m, 1.0m, badCfg);
        var capsNegEq = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(-10m, 300m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var ovfStop = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(decimal.MaxValue, 1m, 2m, 0m, 0m);
        var postOvf = CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
            capsNormal, decimal.MaxValue, 2m, 10m, out var ovfRej);

        check(postStressOnlyBlocked && stressRej == CausalUnitEconomicsGovernance.RejectTwoTierStressWclCap &&
              !capsBadCfg.Valid && !capsNegEq.Valid && ovfStop == 0m &&
              !postOvf && ovfRej == CausalUnitEconomicsGovernance.RejectInvalidInput,
            "W9_TWO_TIER_STRESS_GUARD_AND_OVERFLOW_FAIL_CLOSED");
    }
}
