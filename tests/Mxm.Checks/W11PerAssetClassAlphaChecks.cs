// MXM Val 11 — Adversarial & Regression Checks for Per-AssetClass Bidirectional Causal Alpha,
// R1-m1 Zero-Decay Guard, 168h Cooldown Fix, 24h Stop Anchor, and Adverse-Only Discovery Swap.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mxm.Core;
using Mxm.Core.CleanSlate;

internal static class W11PerAssetClassAlphaChecks
{
    private const long HourMs = 3_600_000L;
    private const long BaseMs = 1_735_689_600_000L; // 2025-01-01T00:00:00Z (Wednesday)

    internal static void Run(Action<bool, string> check)
    {
        CheckSimultaneousTrendAndContrarianRecoveryAndEffectiveSwap(check);
        CheckRandomWalkAutoSilencingNeutralPrior(check);
        CheckR1m1ZeroDecayOnRejectedAndClosedClasses(check);
        CheckCooldown168hUnderContinuousNegativeNoise(check);
        CheckStopAnchorAt24hHorizon(check);
        CheckDiscoveryAdverseOnlySwapCost(check);
        CheckZeroLookAheadBitExact(check);
        CheckCapitalPermutationOverflowAndConfigFailClosed(check);
    }

    private static void CheckSimultaneousTrendAndContrarianRecoveryAndEffectiveSwap(Action<bool, string> check)
    {
        // Class A: EnergyCfd (SpotCrude) with smooth persistent 220h wave -> positive beta (+trend).
        // Class B: FxMinorOrCross (EURJPY) with fast oscillating 48h wave -> negative beta (-contrarian).
        // Verify both classes learn opposite signs simultaneously, emit trend & contrarian candidates,
        // and evaluate adverseSwapBps on the EFFECTIVE proposed direction (not raw sign(S)).
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        double pEnergy = 100.0d;
        double pCross = 100.0d;

        // Asymmetric swap on EURJPY: long swap = 0 bps/day, short swap = -10 bps/day (adverse when SHORT).
        var asymSwap = new CausalFinancingProfile(
            SwapLongBpsPerDay: 0.0d,
            SwapShortBpsPerDay: -10.0d,
            TripleSwapDayOfWeek: DayOfWeek.Wednesday,
            RolloverHourUtc: 21,
            ChargeSwapAtWeekends: false);

        var energyEmitted = new List<CausalRlsSignalCandidate>();
        var crossEmitted = new List<CausalRlsSignalCandidate>();
        var shortSwapVerified = false;
        var longSwapVerified = false;

        // Val 13: +240 steps so the scenario still covers MinHistoryBarsForFeatures = 241 (tsmom_10d warmup).
        for (var step = 1; step <= 720; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var rEnergy = 0.0038d * Math.Sin(step * 2.0d * Math.PI / 220.0d) + 0.0004d * Math.Cos(step * 0.7d);
            // Val 13: 72h contrarian wave (a 48h sine is invisible to the pure tsmom_2d 48h lookback, |S| < 0.45).
            var rCross = 0.0042d * Math.Sin(step * 2.0d * Math.PI / 72.0d) + 0.0003d * Math.Cos(step * 1.1d);
            pEnergy *= (1.0d + rEnergy);
            pCross *= (1.0d + rCross);

            var cands = eng.OnTimestampClosed(tClose, new[]
            {
                MakeBar("SpotCrude", tClose, (decimal)pEnergy, 1.0d, 1.8d, financing: null),
                MakeBar("EURJPY", tClose, (decimal)pCross, 0.8d, 1.5d, financing: asymSwap),
            });

            foreach (var c in cands)
            {
                if (c.Symbol == "SpotCrude")
                    energyEmitted.Add(c);
                else if (c.Symbol == "EURJPY")
                {
                    crossEmitted.Add(c);
                    var expectedAdverse = CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                        c.Direction, c.HorizonHours, tClose, asymSwap);
                    var expectedTrueCost = 1.5d + expectedAdverse;
                    if (c.Direction < 0 && expectedAdverse > 0d && Math.Abs(c.EstimatedTrueCostBps - expectedTrueCost) < 1e-9d)
                        shortSwapVerified = true;
                    if (c.Direction > 0 && Math.Abs(c.EstimatedTrueCostBps - 1.5d) < 1e-9d)
                        longSwapVerified = true;
                }
            }
        }

        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.EnergyCfd, 24, out var betaEnergy, out _, out _);
        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.FxMinorOrCross, 24, out var betaCross, out _, out _);
        var snap = eng.GetTelemetrySnapshot();

        check(
            betaEnergy > 0.05d &&
            betaCross < -0.05d &&
            energyEmitted.Count >= 10 &&
            crossEmitted.Count >= 10 &&
            snap.EmittedTrendCandidates > 0 &&
            snap.EmittedContrarianCandidates > 0 &&
            snap.SlopeBetaByClassHorizon is not null &&
            snap.SlopeBetaByClassHorizon.ContainsKey("ENERGY_CFD_24h") &&
            snap.SlopeBetaByClassHorizon.ContainsKey("FX_CROSS_24h") &&
            shortSwapVerified &&
            longSwapVerified,
            "W11_SIMULTANEOUS_TREND_AND_CONTRARIAN_RECOVERY_WITH_EFFECTIVE_SWAP");
    }

    private static void CheckRandomWalkAutoSilencingNeutralPrior(Action<bool, string> check)
    {
        var cfg = new CausalCompactAlphaConfig();
        var eng = new CausalCompactAlphaSignalEngine(cfg);
        ulong state = 0x517CC1B727220A95UL;
        static double NextSignedUnit(ref ulong s)
        {
            s += 0x9E3779B97F4A7C15UL;
            var z = s;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            var u = (z >> 11) * (1.0d / (1UL << 53));
            return (u - 0.5d) * 2.0d;
        }

        var syms = new[] { "EURUSD", "SpotCrude", "ETHUSD", "US500" };
        var px = new[] { 100.0d, 100.0d, 100.0d, 100.0d };
        for (var step = 1; step <= 900; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var batch = new List<CausalRlsH1Bar>(syms.Length);
            for (var i = 0; i < syms.Length; i++)
            {
                px[i] *= (1.0d + NextSignedUnit(ref state) * 0.004d);
                batch.Add(MakeBar(syms[i], tClose, (decimal)px[i], 1.5d, 2.5d));
            }
            eng.OnTimestampClosed(tClose, batch);
        }

        var snap = eng.GetTelemetrySnapshot();
        var maxAbsClassBeta = snap.SlopeBetaByClassHorizon is { Count: > 0 }
            ? snap.SlopeBetaByClassHorizon.Values.Max(Math.Abs)
            : 1d;
        // Val 12: silenced fraction = 1 - emitted / evaluations (LCB rejects + MinEffectiveObsForLive warmup rejects).
        var emittedRw = snap.EmittedTrendCandidates + snap.EmittedContrarianCandidates;
        var rejectRate = snap.TotalEvaluations > 0 ? 1.0d - (double)emittedRw / snap.TotalEvaluations : 0d;

        check(
            cfg.PriorBeta0 == 0.0d &&
            snap.TotalMaturedUpdates > 1000 &&
            maxAbsClassBeta < 0.14d &&
            rejectRate >= 0.70d,
            "W11_RANDOM_WALK_AUTO_SILENCING_NEUTRAL_PRIOR");
    }

    private static void CheckR1m1ZeroDecayOnRejectedAndClosedClasses(Action<bool, string> check)
    {
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        double pFx = 100d, pCrypto = 100d;
        long lastT = BaseMs;

        // Val 13: +300 steps so labels mature after the 241-bar tsmom_10d + 72-bar standardization warmup.
        for (var step = 1; step <= 560; step++)
        {
            lastT = BaseMs + step * HourMs;
            pFx *= 1.0d + 0.002d * Math.Sin(step * 0.06d);
            pCrypto *= 1.0d + 0.003d * Math.Cos(step * 0.05d);
            eng.OnTimestampClosed(lastT, new[]
            {
                MakeBar("EURUSD", lastT, (decimal)pFx, 0.8d, 1.5d),
                MakeBar("ETHUSD", lastT, (decimal)pCrypto, 1.5d, 3.0d),
            });
        }

        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.FxMajor, 24, out var fxBetaBefore, out _, out var fxNeffBefore);
        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.CryptoCfd, 24, out _, out _, out var cryptoNeffBefore);

        // 1) 100 calls with ONLY invalid / duplicate / future bars -> ZERO decay on BOTH classes.
        for (var k = 1; k <= 100; k++)
        {
            var tAdv = lastT + k * HourMs;
            eng.OnTimestampClosed(tAdv, new[]
            {
                MakeBar("EURUSD", tAdv + HourMs, 100m, 0.8d, 1.5d), // future
                MakeBar("ETHUSD", lastT, 100m, 1.5d, 3.0d),         // duplicate timestamp
                MakeBar("EURUSD", tAdv, -1m, 0.8d, 1.5d),           // invalid negative price
            });
        }

        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.FxMajor, 24, out var fxBetaAfterInvalid, out _, out var fxNeffAfterInvalid);
        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.CryptoCfd, 24, out _, out _, out var cryptoNeffAfterInvalid);

        // 2) 48 weekend hours where ONLY CryptoCfd trades (FxMajor closed) -> ZERO decay on FxMajor, decay occurs on CryptoCfd.
        for (var w = 1; w <= 48; w++)
        {
            var tWknd = lastT + (100 + w) * HourMs;
            pCrypto *= 1.0d + 0.002d * Math.Sin(w * 0.2d);
            eng.OnTimestampClosed(tWknd, new[]
            {
                MakeBar("ETHUSD", tWknd, (decimal)pCrypto, 1.5d, 3.0d),
            });
        }

        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.FxMajor, 24, out var fxBetaAfterWknd, out _, out var fxNeffAfterWknd);

        check(
            fxNeffBefore > 0d &&
            cryptoNeffBefore > 0d &&
            fxNeffAfterInvalid == fxNeffBefore &&
            fxBetaAfterInvalid == fxBetaBefore &&
            cryptoNeffAfterInvalid == cryptoNeffBefore &&
            fxNeffAfterWknd == fxNeffBefore &&
            fxBetaAfterWknd == fxBetaBefore,
            "W11_R1M1_ZERO_DECAY_ON_REJECTED_AND_CLOSED_CLASSES");
    }

    private static void CheckCooldown168hUnderContinuousNegativeNoise(Action<bool, string> check)
    {
        var adapter = new CausalUnitEconomicsAdapter(new CausalUnitEconomicsAdapterConfig
        {
            MinObservationsForDemote = 6d,
            DemoteZ = 0.5d,
            DemotedCooldownBarsH1 = 168,
        });

        long demotedAt = 0L;
        for (var i = 1; i <= 10; i++)
        {
            var t = BaseMs + i * HourMs;
            adapter.ObserveEpisode(new UnitEconomicsObservation("EURJPY", "CAUSAL_COMPACT_ALPHA", "H1", -12d, -10d, 2d, t, true), t);
            var a = adapter.EvaluateTuple("EURJPY", "CAUSAL_COMPACT_ALPHA", "H1", 0d, t);
            if (!a.Admitted && demotedAt == 0L)
                demotedAt = t;
        }

        // Inject continuous negative shadow observations throughout the 168h cooldown window.
        foreach (var h in new[] { 24L, 72L, 120L, 160L, 167L })
        {
            var tNoise = demotedAt + h * HourMs;
            adapter.ObserveEpisode(new UnitEconomicsObservation("EURJPY", "CAUSAL_COMPACT_ALPHA", "H1", -15d, -13d, 2d, tNoise, true), tNoise);
        }

        var beforeExpiry = adapter.EvaluateTuple("EURJPY", "CAUSAL_COMPACT_ALPHA", "H1", 0d, demotedAt + 167L * HourMs);
        var atExpiry = adapter.EvaluateTuple("EURJPY", "CAUSAL_COMPACT_ALPHA", "H1", 0d, demotedAt + 168L * HourMs);

        check(
            demotedAt > 0L &&
            !beforeExpiry.Admitted &&
            beforeExpiry.ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED" &&
            atExpiry.Admitted &&
            atExpiry.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE",
            "W11_COOLDOWN_168H_UNDER_CONTINUOUS_NEGATIVE_NOISE");
    }

    private static void CheckStopAnchorAt24hHorizon(Action<bool, string> check)
    {
        // Val 12 moved defaults to a 16h anchor (covered by W12 checks); this legacy Val 11 check pins Val 11 parameters.
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig
        {
            HorizonsHours = new[] { 16, 24, 48 },
            LcbZ = 0.35d,
            MinEffectiveObsForLive = 0.0d,
            StopVolatilityMultiple = 1.25d,
            MaxStopHorizonRefHours = 24,
            MaxStopFraction = 0.0250d,
        });
        double p1 = 100d, p2 = 100d;
        var matchedPairs = 0;
        var allWithinBounds = true;

        for (var step = 1; step <= 420; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var r1 = 0.0030d * Math.Sin(step * 2.0d * Math.PI / 220.0d) + 0.0004d * Math.Cos(step * 0.7d);
            var r2 = -0.0030d * Math.Sin(step * 2.0d * Math.PI / 220.0d) + 0.0004d * Math.Sin(step * 0.9d);
            p1 *= (1.0d + r1);
            p2 *= (1.0d + r2);

            var cands = eng.OnTimestampClosed(tClose, new[]
            {
                MakeBar("SpotCrude", tClose, (decimal)p1, 0.8d, 1.5d),
                MakeBar("SpotBrent", tClose, (decimal)p2, 0.8d, 1.5d),
            });

            foreach (var c in cands)
            {
                if (c.StopDistanceFraction < 0.0020d - 1e-12d || c.StopDistanceFraction > 0.0250d + 1e-12d)
                    allWithinBounds = false;
            }

            var bySym = cands.GroupBy(c => c.Symbol);
            foreach (var g in bySym)
            {
                var c16 = g.FirstOrDefault(x => x.HorizonHours == 16);
                var c24 = g.FirstOrDefault(x => x.HorizonHours == 24);
                var c48 = g.FirstOrDefault(x => x.HorizonHours == 48);
                if (c24 is not null && c48 is not null)
                {
                    if (Math.Abs(c48.StopDistanceFraction - c24.StopDistanceFraction) <= 1e-12d)
                    {
                        if (c16 is null || c24.StopDistanceFraction >= c16.StopDistanceFraction - 1e-12d)
                            matchedPairs++;
                    }
                    else
                    {
                        allWithinBounds = false;
                    }
                }
            }
        }

        check(matchedPairs >= 5 && allWithinBounds, "W11_STOP_ANCHOR_24H_HORIZON");
    }

    private static void CheckDiscoveryAdverseOnlySwapCost(Action<bool, string> check)
    {
        // Positive swap credit (+80 bps/day) must NEVER reduce MeanTrueCostBps below spread+comm+slip (2.0 bps).
        var engCredit = new CausalFactorDiscoveryEngine(new CausalFactorDiscoveryConfig());
        var engAdverse = new CausalFactorDiscoveryEngine(new CausalFactorDiscoveryConfig());

        var creditProfile = new CausalFinancingProfile(
            SwapLongBpsPerDay: 80.0d, SwapShortBpsPerDay: 80.0d,
            TripleSwapDayOfWeek: DayOfWeek.Wednesday, RolloverHourUtc: 21, ChargeSwapAtWeekends: true);
        var adverseProfile = new CausalFinancingProfile(
            SwapLongBpsPerDay: -20.0d, SwapShortBpsPerDay: -20.0d,
            TripleSwapDayOfWeek: DayOfWeek.Wednesday, RolloverHourUtc: 21, ChargeSwapAtWeekends: true);

        double pA = 100d, pB = 50d;
        for (var step = 1; step <= 320; step++)
        {
            var t = BaseMs + step * HourMs;
            pA *= 1.0d + 0.002d * Math.Sin(step * 0.05d) + 0.0005d;
            pB *= 1.0d - 0.002d * Math.Sin(step * 0.05d) + 0.0002d;
            var isEval = step >= 80;

            engCredit.OnTimestampClosed(t, new[]
            {
                new CausalFactorDiscoveryBar("SYM_A", "ENERGY_CFD", t - HourMs, t, (decimal)pA, (decimal)(pA * 1.002d), (decimal)(pA * 0.998d), (decimal)pA, 1.0d, 0.5d, 0.5d, creditProfile),
                new CausalFactorDiscoveryBar("SYM_B", "ENERGY_CFD", t - HourMs, t, (decimal)pB, (decimal)(pB * 1.002d), (decimal)(pB * 0.998d), (decimal)pB, 1.0d, 0.5d, 0.5d, creditProfile),
            }, isEvaluationWindow: isEval);

            engAdverse.OnTimestampClosed(t, new[]
            {
                new CausalFactorDiscoveryBar("SYM_A", "ENERGY_CFD", t - HourMs, t, (decimal)pA, (decimal)(pA * 1.002d), (decimal)(pA * 0.998d), (decimal)pA, 1.0d, 0.5d, 0.5d, adverseProfile),
                new CausalFactorDiscoveryBar("SYM_B", "ENERGY_CFD", t - HourMs, t, (decimal)pB, (decimal)(pB * 1.002d), (decimal)(pB * 0.998d), (decimal)pB, 1.0d, 0.5d, 0.5d, adverseProfile),
            }, isEvaluationWindow: isEval);
        }

        var rptCredit = engCredit.BuildReport();
        var rptAdverse = engAdverse.BuildReport();

        var activeCreditPairs = rptCredit.Pairs.Where(p => p.ActiveObs > 0).ToList();
        var activeAdversePairs = rptAdverse.Pairs.Where(p => p.ActiveObs > 0 && p.HorizonHours >= 24).ToList();

        var minCreditTrueCost = activeCreditPairs.Count > 0 ? activeCreditPairs.Min(p => p.MeanTrueCostBps) : 0d;
        var minAdverseTrueCost = activeAdversePairs.Count > 0 ? activeAdversePairs.Min(p => p.MeanTrueCostBps) : 0d;

        check(
            activeCreditPairs.Count > 0 &&
            activeAdversePairs.Count > 0 &&
            Math.Abs(minCreditTrueCost - 2.5d) < 1e-9d &&
            minAdverseTrueCost >= 22.5d - 1e-9d,
            "W11_DISCOVERY_ADVERSE_ONLY_SWAP_COST");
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
            var p2A = 50m + (decimal)(-0.02d * step + 0.3d * Math.Cos(step * 0.11d));
            var p1B = step <= cutStep ? p1A : p1A * 2.5m;
            var p2B = step <= cutStep ? p2A : p2A * 0.4m;

            var outA = engA.OnTimestampClosed(tClose, new[]
            {
                MakeBar("SpotCrude", tClose, p1A, 1.0d, 2.0d),
                MakeBar("EURJPY", tClose, p2A, 0.8d, 1.5d),
            });
            var outB = engB.OnTimestampClosed(tClose, new[]
            {
                MakeBar("SpotCrude", tClose, p1B, 1.0d, 2.0d),
                MakeBar("EURJPY", tClose, p2B, 0.8d, 1.5d),
            });

            if (step <= cutStep)
            {
                sigsA.Add(SerializeCandidates(outA));
                sigsB.Add(SerializeCandidates(outB));
            }
        }

        var bitIdenticalPrefix = sigsA.Count == cutStep && sigsA.SequenceEqual(sigsB, StringComparer.Ordinal);
        var futEng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var futOut = futEng.OnTimestampClosed(BaseMs + HourMs, new[]
        {
            MakeBar("SpotCrude", BaseMs + 2 * HourMs, 100m, 1.0d, 2.0d)
        });
        check(
            bitIdenticalPrefix && futOut.Count == 0 && futEng.GetTelemetrySnapshot().IgnoredFutureUpdates == 1,
            "W11_ZERO_LOOKAHEAD_BIT_EXACT");
    }

    private static void CheckCapitalPermutationOverflowAndConfigFailClosed(Action<bool, string> check)
    {
        // 1) Capital invariance (300 vs 3,000 EUR)
        var cap300 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(240m, 300m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var cap3000 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(2400m, 3000m, 1.0m, LegacyGovernanceConfigs.Val9TwoTier);
        var capitalOk = cap300.Valid && cap3000.Valid &&
                        cap3000.StopRiskCapEur == 10m * cap300.StopRiskCapEur &&
                        cap3000.StressWclCapEur == 10m * cap300.StressWclCapEur;

        // 2) Permutation invariance across multiple asset classes
        var engA = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var engB = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var permOk = true;
        for (var step = 1; step <= 260; step++)
        {
            var tClose = BaseMs + step * HourMs;
            var bars = new[]
            {
                MakeBar("SpotCrude", tClose, 100m + (decimal)(0.04d * step + 0.5d * Math.Sin(step * 0.09d)), 1.0d, 2.0d),
                MakeBar("EURJPY", tClose, 150m + (decimal)(0.6d * Math.Cos(step * 0.15d)), 0.8d, 1.5d),
                MakeBar("ETHUSD", tClose, 2500m + (decimal)(5.0d * Math.Sin(step * 0.05d)), 1.5d, 3.0d),
            };
            var rev = bars.Reverse().ToArray();
            if (SerializeCandidates(engA.OnTimestampClosed(tClose, bars)) !=
                SerializeCandidates(engB.OnTimestampClosed(tClose, rev)))
            {
                permOk = false;
                break;
            }
        }

        // 3) Extreme decimal price overflow guard
        var ovEng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var ovOk = true;
        try
        {
            for (var step = 1; step <= 180; step++)
            {
                var tClose = BaseMs + step * HourMs;
                var px = step % 2 == 0 ? 5_000_000_000_000_000_000_000_000_000m : 4_999_000_000_000_000_000_000_000_000m;
                ovEng.OnTimestampClosed(tClose, new[]
                {
                    new CausalRlsH1Bar("SpotCrude", tClose - HourMs, tClose, px, px, px, px, 1.0d, 2.0d)
                });
            }
        }
        catch (OverflowException)
        {
            ovOk = false;
        }

        // 4) Config fail-closed (including MaxStopHorizonRefHours and neutral PriorBeta0 = 0.0)
        static bool Throws(CausalCompactAlphaConfig cfg)
        {
            try { _ = new CausalCompactAlphaSignalEngine(cfg); return false; }
            catch (ArgumentException) { return true; }
        }
        var cfgOk =
            CausalCompactAlphaSignalEngine.IsValidConfig(new CausalCompactAlphaConfig { PriorBeta0 = 0.0d }) &&
            Throws(new CausalCompactAlphaConfig { MaxStopHorizonRefHours = 0 }) &&
            Throws(new CausalCompactAlphaConfig { MaxStopHorizonRefHours = 241 }) &&
            Throws(new CausalCompactAlphaConfig { PriorBeta0 = double.NaN }) &&
            Throws(new CausalCompactAlphaConfig { PriorLambda0 = 0d }) &&
            Throws(new CausalCompactAlphaConfig { MinStopFraction = 0.03d, MaxStopFraction = 0.025d });

        check(capitalOk && permOk && ovOk && cfgOk, "W11_CAPITAL_PERMUTATION_OVERFLOW_AND_CONFIG_FAIL_CLOSED");
    }

    private static CausalRlsH1Bar MakeBar(
        string sym, long closeMs, decimal px, double spreadBps, double rtCostBps,
        CausalFinancingProfile? financing = null)
    {
        var hi = px * 1.0015m;
        var lo = px * 0.9985m;
        return new CausalRlsH1Bar(sym, closeMs - HourMs, closeMs, px, hi, lo, px, spreadBps, rtCostBps, financing);
    }

    private static string SerializeCandidates(IReadOnlyList<CausalRlsSignalCandidate> list) =>
        string.Join("|", list.Select(c =>
            string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3:R}:{4:R}:{5:R}",
                c.Symbol, c.HorizonHours, c.Direction, c.PredictedGrossEdgeBps, c.EdgeLcbBps, c.StopDistanceFraction)));
}
