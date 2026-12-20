// MXM Val 10 Phase B — Adversarial & Regression Checks for CausalCompactAlphaSignalEngine,
// Anti-Freeze HARD21 Governance, Swap Quantization/Weekend Fixes, Signed PerAssetClassTopPairs Sort,
// and Val 10A R1-m1 Fail-Closed Config Validation.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core;
using Mxm.Core.CleanSlate;


internal static class W10bCompactCausalAlphaChecks
{
    private const long HourMs = 3_600_000L;
    private const long BaseMs = 1_735_689_600_000L; // 2025-01-01T00:00:00Z (Wednesday)

    internal static void Run(Action<bool, string> check)
    {
        CheckConfigFailClosed(check);
        CheckZeroLookAheadBitExact(check);
        CheckRandomWalkAutoSilencing(check);
        CheckSyntheticMomentumRecovery(check);
        CheckHomoscedastic10xVolInvariance(check);
        CheckCapitalScaleInvariance(check);
        CheckPermutationInvariance(check);
        CheckExtremePriceOverflowGuard(check);
        CheckSwapWeekendAndQuantizationRegressions(check);
        CheckSignedPerAssetClassTopPairsSort(check);
        CheckAntiFreezeHard21AndCooldown(check);
    }

    private static void CheckConfigFailClosed(Action<bool, string> check)
    {
        static bool ThrowsCompact(CausalCompactAlphaConfig cfg)
        {
            try { _ = new CausalCompactAlphaSignalEngine(cfg); return false; }
            catch (ArgumentException) { return true; }
        }

        check(
            ThrowsCompact(new CausalCompactAlphaConfig { HorizonsHours = Array.Empty<int>() }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { HorizonsHours = new[] { 16, 16 } }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { HorizonsHours = new[] { 0, 24 } }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { WeightTsmom10d = -0.1d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { WeightTsmom2d = 0d, WeightTsmom10d = 0d, WeightDonchian72h = 0d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { FeatureEwmaAlpha = 0d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { FeatureEwmaAlpha = double.NaN }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { FeatureWinsorClip = 0d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { TargetClipZ = -1d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { EffectiveTauCycles = 1.0d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { PriorLambda0 = 0d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { LcbZ = double.PositiveInfinity }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { MaxFrictionToVolatilityRatio = 0d }) &&
            ThrowsCompact(new CausalCompactAlphaConfig { MinStopFraction = 0.05d, MaxStopFraction = 0.01d }),
            "W10B_COMPACT_ALPHA_CONFIG_FAIL_CLOSED");

        // Val 10A R1-m1: CausalFactorDiscoveryConfig fail-closed validation in constructor
        static bool ThrowsDiscovery(CausalFactorDiscoveryConfig cfg)
        {
            try { _ = new CausalFactorDiscoveryEngine(cfg); return false; }
            catch (ArgumentException) { return true; }
        }

        check(
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { ZClip = 0d }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { ZClip = -2d }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { ZClip = double.NaN }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { EwmaAlpha = 0d }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { EwmaAlpha = 1.0d }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { ActiveZThreshold = 0d }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { HighCorrelationThreshold = 1.5d }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { HorizonsHours = Array.Empty<int>() }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { HorizonsHours = new[] { 24, 24 } }) &&
            ThrowsDiscovery(new CausalFactorDiscoveryConfig { MaxHistoryBarsPerSymbol = 0 }) &&
            CausalFactorDiscoveryEngine.IsValidConfig(new CausalFactorDiscoveryConfig()),
            "W10A_R1M1_FACTOR_DISCOVERY_CONFIG_FAIL_CLOSED");
    }

    private static void CheckZeroLookAheadBitExact(Action<bool, string> check)
    {
        var engA = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var engB = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());

        const int totalSteps = 260;
        const int cutStep = 210;
        var sigsA = new List<string>();
        var sigsB = new List<string>();

        for (var step = 1; step <= totalSteps; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var p1A = 100m + (decimal)(0.05d * step + 0.4d * Math.Sin(step * 0.08d));
            var p2A = 50m + (decimal)(-0.02d * step + 0.3d * Math.Cos(step * 0.07d));

            // Perturb future bars strictly after cutStep in series B.
            var p1B = step <= cutStep ? p1A : p1A * 2.5m;
            var p2B = step <= cutStep ? p2A : p2A * 0.3m;

            var outA = engA.OnTimestampClosed(tClose, new[]
            {
                MakeBar("SYM_1", tClose, p1A, 1.0d, 1.5d),
                MakeBar("SYM_2", tClose, p2A, 1.0d, 1.5d),
            });
            var outB = engB.OnTimestampClosed(tClose, new[]
            {
                MakeBar("SYM_1", tClose, p1B, 1.0d, 1.5d),
                MakeBar("SYM_2", tClose, p2B, 1.0d, 1.5d),
            });

            if (step <= cutStep)
            {
                sigsA.Add(SerializeCandidates(outA));
                sigsB.Add(SerializeCandidates(outB));
            }
        }

        var bitIdenticalPrefix = sigsA.SequenceEqual(sigsB, StringComparer.Ordinal);

        // Explicit future bar (CloseTimeUtcMs > decisionTimeUtcMs) rejected fail-closed
        var futEng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var futOut = futEng.OnTimestampClosed(BaseMs + 10 * HourMs, new[]
        {
            MakeBar("SYM_1", BaseMs + 11 * HourMs, 100m, 1.0d, 1.5d),
        });
        check(bitIdenticalPrefix && futOut.Count == 0 && futEng.GetTelemetrySnapshot().IgnoredFutureUpdates == 1,
            "W10B_ZERO_LOOKAHEAD_BIT_EXACT");
    }

    private static void CheckRandomWalkAutoSilencing(Action<bool, string> check)
    {
        // Val 13: this legacy check verifies the Val 10b/12 LCB silencing parameters (LcbZ 0.65, tau 180, unpooled);
        // Val 13 defaults are covered by W13PureTsPooledAlphaChecks.CheckRandomWalkAutoSilencingVal13.
        var eng = new CausalCompactAlphaSignalEngine(LegacyGovernanceConfigs.Val12CompactAlpha);
        ulong state = 0x9E3779B97F4A7C15UL;
        static double NextSignedUnit(ref ulong s)
        {
            // Deterministic SplitMix64 (ZERO System.Random)
            s += 0x9E3779B97F4A7C15UL;
            var z = s;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            var u = (z >> 11) * (1.0d / (1UL << 53));
            return (u - 0.5d) * 2.0d;
        }

        var px = new[] { 100.0d, 100.0d, 100.0d, 100.0d };
        var emittedLate = 0;
        for (var step = 1; step <= 900; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var batch = new List<CausalRlsH1Bar>(px.Length);
            for (var i = 0; i < px.Length; i++)
            {
                var r = NextSignedUnit(ref state) * 0.004d;
                px[i] *= (1.0d + r);
                batch.Add(MakeBar($"RW_{i}", tClose, (decimal)px[i], 1.5d, 2.5d));
            }
            var cands = eng.OnTimestampClosed(tClose, batch);
            if (step >= 500)
                emittedLate += cands.Count;
        }

        var snap = eng.GetTelemetrySnapshot();
        var maxAbsBeta = snap.SlopeBetaByHorizon.Values.Max(Math.Abs);
        var lateRejectRate = snap.TotalEvaluations > 0 ? (double)snap.LcbRejects / snap.TotalEvaluations : 0d;
        // On pure i.i.d. random walk, beta_hat stays near 0 (bounded by Bayesian shrinkage) and LCB silences the vast majority of noise evaluations.
        check(snap.TotalMaturedUpdates > 1000 && maxAbsBeta < 0.12d && lateRejectRate >= 0.70d,
            "W10B_RANDOM_WALK_AUTO_SILENCING");
    }

    private static void CheckSyntheticMomentumRecovery(Action<bool, string> check)
    {
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var p1 = 100.0d;
        var p2 = 100.0d;
        var emitted = new List<CausalRlsSignalCandidate>();
        var aligned = 0;

        for (var step = 1; step <= 480; step++)
        {
            var tClose = BaseMs + step * HourMs;
            // Smooth persistent regime waves (period 240h -> strong 16h-48h momentum)
            var drift1 = 0.0035d * Math.Sin(step * 2.0d * Math.PI / 240.0d) + 0.0005d * Math.Cos(step * 0.7d);
            var drift2 = -0.0035d * Math.Sin(step * 2.0d * Math.PI / 240.0d) + 0.0005d * Math.Sin(step * 0.9d);
            p1 *= (1.0d + drift1);
            p2 *= (1.0d + drift2);

            var cands = eng.OnTimestampClosed(tClose, new[]
            {
                MakeBar("MOM_A", tClose, (decimal)p1, 1.0d, 1.8d),
                MakeBar("MOM_B", tClose, (decimal)p2, 1.0d, 1.8d),
            });
            foreach (var c in cands)
            {
                emitted.Add(c);
                var trueDrift = c.Symbol == "MOM_A" ? drift1 : drift2;
                if ((c.Direction > 0 && trueDrift > 0d) || (c.Direction < 0 && trueDrift < 0d))
                    aligned++;
            }
        }

        var allHorizonsAllowed = emitted.All(c => c.HorizonHours is 12 or 16 or 24 or 48);
        eng.TryGetHorizonSlope(24, out var beta24, out _, out _);
        check(emitted.Count >= 20 && allHorizonsAllowed && beta24 > 0.05d && (double)aligned / emitted.Count >= 0.75d,
            "W10B_SYNTHETIC_MOMENTUM_RECOVERY");
    }

    private static void CheckHomoscedastic10xVolInvariance(Action<bool, string> check)
    {
        // Two engines fed identical normalized return paths, except Engine B has 10x volatility.
        // Because y = r / sigma_H is unit-variance homoscedastic, learned beta_hat must match closely
        // without high-vol domination.
        var eng1x = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var eng10x = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());

        double pA1 = 100d, pB1 = 100d;
        double pA10 = 100d, pB10 = 100d;
        for (var step = 1; step <= 360; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var rA = 0.0012d * Math.Sin(step * 2.0d * Math.PI / 180.0d) + 0.0002d * Math.Cos(step * 1.1d);
            var rB = -0.0012d * Math.Sin(step * 2.0d * Math.PI / 180.0d) - 0.0002d * Math.Sin(step * 1.3d);

            pA1 *= Math.Exp(rA);
            pB1 *= Math.Exp(rB);
            pA10 *= Math.Exp(10.0d * rA);
            pB10 *= Math.Exp(10.0d * rB);

            eng1x.OnTimestampClosed(tClose, new[]
            {
                MakeBar("S1", tClose, (decimal)pA1, 0.5d, 1.0d),
                MakeBar("S2", tClose, (decimal)pB1, 0.5d, 1.0d),
            });
            eng10x.OnTimestampClosed(tClose, new[]
            {
                MakeBar("S1", tClose, (decimal)pA10, 5.0d, 10.0d),
                MakeBar("S2", tClose, (decimal)pB10, 5.0d, 10.0d),
            });
        }

        eng1x.TryGetHorizonSlope(24, out var b1, out _, out _);
        eng10x.TryGetHorizonSlope(24, out var b10, out _, out _);
        var relDiff = Math.Abs(b1 - b10) / Math.Max(0.05d, Math.Abs(b1));
        check(double.IsFinite(b1) && double.IsFinite(b10) && b1 > 0d && b10 > 0d && relDiff < 0.15d,
            "W10B_HOMOSCEDASTIC_10X_VOL_INVARIANCE");
    }

    private static void CheckCapitalScaleInvariance(Action<bool, string> check)
    {
        // Engine scoring has zero capital dependency; governance caps & DD-throttle scale identically at 300 vs 3,000 EUR.
        var cap300 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(240m, 300m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var cap3000 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(2400m, 3000m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var dd300 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(240m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);
        var dd3000 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(2400m, 3000m, LegacyGovernanceConfigs.Val8DdThrottle);

        var gate300 = new ExecutionUnitEconomicsInput(12d, 5d, 0.12m, 0.05m, 3.0m, 1m, 1m, false, dd300);
        var gate3000 = new ExecutionUnitEconomicsInput(12d, 5d, 1.20m, 0.50m, 30.0m, 10m, 10m, false, dd3000);
        var p300 = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(gate300, null, out _);
        var p3000 = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(gate3000, null, out _);

        check(cap300.Valid && cap3000.Valid &&
              cap3000.StopRiskCapEur == 10m * cap300.StopRiskCapEur &&
              cap3000.StressWclCapEur == 10m * cap300.StressWclCapEur &&
              dd300.WclCapMultiplier == dd3000.WclCapMultiplier &&
              p300 && p3000,
            "W10B_CAPITAL_INVARIANCE_300_VS_3000_EUR");
    }

    private static void CheckPermutationInvariance(Action<bool, string> check)
    {
        var engA = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var engB = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());

        var sigsA = new List<string>();
        var sigsB = new List<string>();
        for (var step = 1; step <= 220; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var bars = new[]
            {
                MakeBar("ALPHA", tClose, 100m + (decimal)(0.04d * step + 0.2d * Math.Sin(step * 0.1d)), 1.0d, 1.5d),
                MakeBar("BETA", tClose, 80m + (decimal)(-0.03d * step + 0.3d * Math.Cos(step * 0.09d)), 1.0d, 1.5d),
                MakeBar("GAMMA", tClose, 120m + (decimal)(0.02d * step + 0.25d * Math.Sin(step * 0.13d)), 1.0d, 1.5d),
            };
            var rev = new[] { bars[2], bars[0], bars[1] };

            sigsA.Add(SerializeCandidates(engA.OnTimestampClosed(tClose, bars)));
            sigsB.Add(SerializeCandidates(engB.OnTimestampClosed(tClose, rev)));
        }

        // Same-symbol tie-breaker on CloseTimeUtcMs when two bars for same symbol arrive in reversed order
        var tbA = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var tbB = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var b1 = MakeBar("TIE", BaseMs + 1 * HourMs, 100m, 1d, 2d);
        var b2 = MakeBar("TIE", BaseMs + 2 * HourMs, 101m, 1d, 2d);
        tbA.OnTimestampClosed(BaseMs + 2 * HourMs, new[] { b1, b2 });
        tbB.OnTimestampClosed(BaseMs + 2 * HourMs, new[] { b2, b1 });

        check(sigsA.SequenceEqual(sigsB, StringComparer.Ordinal) &&
              tbA.GetTelemetrySnapshot().InvalidInputRejects == 0 &&
              tbB.GetTelemetrySnapshot().InvalidInputRejects == 0,
            "W10B_PERMUTATION_INVARIANCE_AND_CLOSE_TIME_TIEBREAKER");
    }

    private static void CheckExtremePriceOverflowGuard(Action<bool, string> check)
    {
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var noThrow = true;
        try
        {
            for (var step = 1; step <= 180; step++)
            {
                var tClose = BaseMs + step * HourMs;
                var huge = 5e28m - (decimal)(step * 1e24d);
                var tiny = 0.000001m + (decimal)(step * 1e-9d);
                eng.OnTimestampClosed(tClose, new[]
                {
                    new CausalRlsH1Bar("HUGE", tClose - HourMs, tClose, huge, huge, huge, huge, 1.0d, 2.0d),
                    new CausalRlsH1Bar("TINY", tClose - HourMs, tClose, tiny, tiny, tiny, tiny, 1.0d, 2.0d),
                });
            }
        }
        catch (OverflowException)
        {
            noThrow = false;
        }

        var snap = eng.GetTelemetrySnapshot();
        check(noThrow && snap.SlopeBetaByHorizon.Values.All(double.IsFinite),
            "W10B_EXTREME_PRICE_OVERFLOW_GUARD");
    }

    private static void CheckSwapWeekendAndQuantizationRegressions(Action<bool, string> check)
    {
        // 1) Weekend swap propagation: 2025-01-03T22:00:00Z is Friday after 21:00 UTC rollover -> next 24h ends Saturday 22:00 UTC.
        // Without ChargeSwapAtWeekends, 24h has 0 swap days (forcing 72h fallback); WITH ChargeSwapAtWeekends=true, it has 1 swap day!
        var friNightUtcMs = new DateTimeOffset(2025, 1, 3, 22, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var daysNoWknd = CausalFinancingCostEstimator.CountEffectiveSwapDays(friNightUtcMs, 24, DayOfWeek.Wednesday, 21, chargeWeekends: false);
        var daysWithWknd = CausalFinancingCostEstimator.CountEffectiveSwapDays(friNightUtcMs, 24, DayOfWeek.Wednesday, 21, chargeWeekends: true);

        var profWknd = new CausalFinancingProfile(-10d, -10d, DayOfWeek.Wednesday, 21, UseProrataFloorWhenNoRollover: false, DecisionCloseTimeUtcMs: friNightUtcMs, ChargeSwapAtWeekends: true);
        var advWkndBps = CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, 24, friNightUtcMs, profWknd);

        // 2) Quantization regression: 1x MinimumUnits rounds small daily swap to 0.01 EUR (large bps error),
        //    while 100x MinimumUnits resolves exact daily swap bps within < 0.05 bps.
        var thuNoonMs = new DateTimeOffset(2025, 1, 2, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var terms = new NativeObservedContractTerms(
            Symbol: "SYNTH_SWAP",
            QuoteAsset: "EUR",
            ObservedAtUtcMs: thuNoonMs,
            MinimumUnits: 1m,
            VolumeStepUnits: 1m,
            MaximumUnits: 100_000m,
            LotUnits: 1m,
            CommissionType: 1,
            PreciseRateWire: 0L,
            MinimumCommissionType: 1,
            PreciseMinimumWire: 0L,
            MinimumCommissionAsset: "EUR",
            PnlConversionFeeBps: 0,
            SwapCalculationType: 1, // Percentage annual: -3.65% / 365 = -0.01% = -1.00 bps/day exact!
            LongSwap: -3.65m,
            ShortSwap: -3.65m,
            PipPosition: 2,
            SwapPeriodHours: 24,
            SwapTimeUtcMinute: 21 * 60,
            TripleSwapWeekday: 3,
            ChargeSwapAtWeekends: true,
            SkipSwapPeriods: 0);
        var quote = new NativeObservedRolloverQuote(50m, new NativeOriginalFxRate(1m, 1m, Array.Empty<string>())); // 1 unit notional = 50 EUR -> true swap = -0.005 EUR -> rounds to -0.01 EUR at 1x!
        var swap1x = NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoonMs, thuNoonMs + 24 * HourMs, 1, 1m, false, 0, 2, 2, _ => quote, thuNoonMs, SwapAccrualRounding.PerChargeMoneyDigits);
        var swap100x = NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoonMs, thuNoonMs + 24 * HourMs, 1, 100m, false, 0, 2, 2, _ => quote, thuNoonMs, SwapAccrualRounding.PerChargeMoneyDigits);

        var bps1x = swap1x is decimal s1 ? CausalFinancingCostEstimator.SignedSwapBpsFromEur(s1, 50m) : double.NaN;
        var bps100x = swap100x is decimal s100 ? CausalFinancingCostEstimator.SignedSwapBpsFromEur(s100, 5000m) : double.NaN;

        check(daysNoWknd == 0 && daysWithWknd == 1 && Math.Abs(advWkndBps - 10d) < 1e-9d &&
              double.IsFinite(bps1x) && double.IsFinite(bps100x) &&
              Math.Abs(bps100x - (-1.0d)) < 0.05d &&
              Math.Abs(bps100x - (-1.0d)) < Math.Abs(bps1x - (-1.0d)),
            "W10B_SWAP_WEEKEND_AND_QUANTIZATION_REGRESSIONS");
    }

    private static void CheckSignedPerAssetClassTopPairsSort(Action<bool, string> check)
    {
        var eng = new CausalFactorDiscoveryEngine(new CausalFactorDiscoveryConfig
        {
            HorizonsHours = new[] { 4, 24 },
            TopAssetClassPairsCount = 10,
        });

        var p1 = 100.0d;
        var p2 = 100.0d;
        for (var step = 1; step <= 260; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var d1 = 0.0025d * Math.Sin(step * 2.0d * Math.PI / 180.0d);
            var d2 = -0.0025d * Math.Sin(step * 2.0d * Math.PI / 180.0d);
            p1 *= (1.0d + d1);
            p2 *= (1.0d + d2);
            eng.OnTimestampClosed(tClose, new[]
            {
                new CausalFactorDiscoveryBar("S_FX", "FX_MAJOR", tClose - HourMs, tClose, (decimal)p1, (decimal)(p1 * 1.001d), (decimal)(p1 * 0.999d), (decimal)p1, 1.0d, 0.5d, 0.2d, null),
                new CausalFactorDiscoveryBar("S_IDX", "INDEX_CFD", tClose - HourMs, tClose, (decimal)p2, (decimal)(p2 * 1.001d), (decimal)(p2 * 0.999d), (decimal)p2, 1.0d, 0.5d, 0.2d, null),
            }, isEvaluationWindow: step >= 80);
        }

        var rpt = eng.BuildReport();
        var top = rpt.PerAssetClassTopPairs;
        var nonIncreasingSignedT = true;
        for (var i = 1; i < top.Count; i++)
        {
            if (top[i].NetTstatNw > top[i - 1].NetTstatNw + 1e-12d)
            {
                nonIncreasingSignedT = false;
                break;
            }
        }
        check(top.Count >= 2 && nonIncreasingSignedT,
            "W10B_PER_ASSET_CLASS_TOP_PAIRS_SIGNED_DESC_SORT");
    }

    private static void CheckAntiFreezeHard21AndCooldown(Action<bool, string> check)
    {
        // 1) At DD = 20% (240 / 300 EUR), ProgressiveDdThrottle keeps WclCapMultiplier = 0.50m and MinAdapterTrustMultiplier = 0.0d
        var dd20 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(240m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);
        var caps20 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(240m, 300m, dd20.WclCapMultiplier, LegacyGovernanceConfigs.Val9TwoTier);

        // 2) CausalUnitEconomicsAdapter soft-demotes on negative streak, then re-admits automatically after 168 H1 bars cooldown
        // Val 12 changed the default cooldown to 48 H1 bars; this legacy W10B check pins 168 explicitly.
        var adapter = new CausalUnitEconomicsAdapter(new CausalUnitEconomicsAdapterConfig { DemotedCooldownBarsH1 = 168 });
        var tDemote = BaseMs + 20 * HourMs;
        for (var k = 0; k < 15; k++)
            adapter.ObserveEpisode(new UnitEconomicsObservation("SYNTH_CD", "CAUSAL_COMPACT_ALPHA", "H1", -10d, 0d, 10d, BaseMs + (k + 1) * HourMs, true), tDemote);

        var blockedBefore = adapter.EvaluateTuple("SYNTH_CD", "CAUSAL_COMPACT_ALPHA", "H1", dd20.MinAdapterTrustMultiplier, tDemote + 100 * HourMs);
        var admittedAfter = adapter.EvaluateTuple("SYNTH_CD", "CAUSAL_COMPACT_ALPHA", "H1", dd20.MinAdapterTrustMultiplier, tDemote + 170 * HourMs);

        check(dd20.InputValid && dd20.IsRecoveryMode && dd20.WclCapMultiplier == 0.50m &&
              dd20.MinAdapterTrustMultiplier == 0.0d &&
              caps20.Valid && caps20.StopRiskCapEur > 1.75m &&
              !blockedBefore.Admitted && blockedBefore.IsDemoted &&
              admittedAfter.Admitted && !admittedAfter.IsDemoted && admittedAfter.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE",
            "W10B_ANTI_FREEZE_HARD21_AND_CAUSAL_COOLDOWN_READMIT");
    }

    private static CausalRlsH1Bar MakeBar(string sym, long closeMs, decimal px, double spreadBps, double rtCostBps)
    {
        var hi = px * 1.001m;
        var lo = px * 0.999m;
        return new CausalRlsH1Bar(sym, closeMs - HourMs, closeMs, px, hi, lo, px, spreadBps, rtCostBps, null);
    }

    private static string SerializeCandidates(IReadOnlyList<CausalRlsSignalCandidate> list) =>
        string.Join("|", list.Select(c =>
            $"{c.Symbol}:{c.HorizonHours}:{c.Direction}:{c.PredictedGrossEdgeBps:R}:{c.EdgeLcbBps:R}:{c.StopDistanceFraction:R}"));
}
