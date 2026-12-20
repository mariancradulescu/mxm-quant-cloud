// MXM Val 10 Phase A Adversarial Checks — CausalFactorDiscoveryEngine (B5 read-only observer)
// + Val 9 R1 Minor Regressions (R1-m1 global PSD, R1-m2 CloseTimeUtcMs tie-breaker, R1-m3 decimal overflow).
// Synthetic & adversarial invariants only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Mxm.Core.CleanSlate;

internal static class W10aCausalFactorDiscoveryChecks
{
    private const long HourMs = 3_600_000L;

    public static void Run(Action<bool, string> check)
    {
        TestZeroLookAheadBitExactAndFutureRejection(check);
        TestSyntheticFactorRecoveryAndRandomWalkControl(check);
        TestB5PrivacyCompactSizeAndAssetClassBreakdown(check);
        TestVal9R1m1GlobalPsdUnderAggressiveConfig(check);
        TestVal9R1m2PermutationInvarianceSameSymbolTieBreaker(check);
        TestVal9R1m3ExtremeDecimalPricesNoOverflow(check);
    }

    private static void TestZeroLookAheadBitExactAndFutureRejection(Action<bool, string> check)
    {
        var engA = new CausalFactorDiscoveryEngine();
        var engB = new CausalFactorDiscoveryEngine();

        const int cutoff = 260;
        const int total = 340;
        var baseBars = BuildDeterministicBars(total, trendDrift: 0.0006d, seed: 0x10A001L);

        // Feed identical history up to cutoff, then inspect reports at cutoff.
        for (var t = 0; t < cutoff; t++)
        {
            var closeMs = (t + 1L) * HourMs;
            var batch = baseBars[t];
            engA.OnTimestampClosed(closeMs, batch, isEvaluationWindow: t >= 80);
            engB.OnTimestampClosed(closeMs, batch, isEvaluationWindow: t >= 80);
        }

        // Inject future bars into engB at cutoff (must be rejected fail-closed with zero effect).
        var cutoffMs = cutoff * HourMs;
        engB.OnTimestampClosed(cutoffMs, new[]
        {
            new CausalFactorDiscoveryBar("SYN_FX_1", "FX", cutoffMs, cutoffMs + 5L * HourMs, 9999m, 10000m, 9990m, 9995m, 0.5d, 0.3d, 0.5d),
            new CausalFactorDiscoveryBar("SYN_EQ_1", "EQUITY", cutoffMs + HourMs, cutoffMs + 2L * HourMs, 1m, 2m, 0.5m, 1.5m, 0.5d, 0.3d, 0.5d),
        }, isEvaluationWindow: true);

        var repA = engA.BuildReport();
        var repB = engB.BuildReport();

        check(repA.IgnoredFutureBars == 0 && repB.IgnoredFutureBars == 2,
            "W10A_FUTURE_BARS_REJECTED_FAIL_CLOSED");
        check(repA.PairCount == 120 && repB.PairCount == 120,
            "W10A_PAIR_COUNT_EXACT_120");

        var pairsJsonA = JsonSerializer.Serialize(repA.Pairs);
        var pairsJsonB = JsonSerializer.Serialize(repB.Pairs);
        check(string.Equals(pairsJsonA, pairsJsonB, StringComparison.Ordinal),
            "W10A_ZERO_LOOKAHEAD_BIT_EXACT_AT_CUTOFF");

        // Now feed massively perturbed future bars to engB vs normal bars to engA; verify earlier snapshot was unaffected
        // and verify non-monotonic timestamps are rejected fail-closed.
        engB.OnTimestampClosed(cutoffMs + HourMs, new[]
        {
            new CausalFactorDiscoveryBar("SYN_FX_1", "FX", cutoffMs - 2L * HourMs, cutoffMs - HourMs, 100m, 101m, 99m, 100m, 1d, 0.5d, 0.5d),
        }, isEvaluationWindow: true);
        check(engB.NonMonotonicBarsRejected >= 1, "W10A_NON_MONOTONIC_BAR_REJECTED_FAIL_CLOSED");
    }

    private static void TestSyntheticFactorRecoveryAndRandomWalkControl(Action<bool, string> check)
    {
        // 1. Strong persistent multi-day trend (TSMOM) across 4 synthetic symbols -> tsmom_* must recover IC > 0, q_BH < 0.05, net > 0, consistentQuarters >= 3.
        var trendEng = new CausalFactorDiscoveryEngine();
        const int steps = 900;
        var trendBars = BuildRegimeTrendBars(steps, seed: 0x10A002L);
        for (var t = 0; t < steps; t++)
        {
            var closeMs = (t + 1L) * HourMs;
            trendEng.OnTimestampClosed(closeMs, trendBars[t], isEvaluationWindow: t >= 260);
        }

        var trendRep = trendEng.BuildReport();
        var bestTsmom = trendRep.Pairs
            .Where(p => p.FactorCode.StartsWith("tsmom_", StringComparison.Ordinal) && p.ActiveObs >= 30)
            .OrderByDescending(p => p.MeanNetBps)
            .FirstOrDefault();

        check(bestTsmom is not null &&
              bestTsmom.PearsonIc > 0.05d &&
              bestTsmom.SpearmanIc > 0.05d &&
              bestTsmom.QBh < 0.05d &&
              bestTsmom.MeanNetBps > 0d &&
              bestTsmom.ConsistentQuarters >= 3,
            "W10A_SYNTHETIC_TSMOM_RECOVERY_IC_QBH_NET_3Q");

        // 2. Pure random walk (zero drift, realistic costs) -> no systematic false-positive survivors (q_BH < 0.05 & net > 0 & 3/4 Q).
        var rwEng = new CausalFactorDiscoveryEngine();
        var rwBars = BuildDeterministicBars(steps, trendDrift: 0.0d, seed: 0x10A003L, spreadBps: 2.5d, commBps: 1.0d);
        for (var t = 0; t < steps; t++)
        {
            var closeMs = (t + 1L) * HourMs;
            rwEng.OnTimestampClosed(closeMs, rwBars[t], isEvaluationWindow: t >= 260);
        }

        var rwRep = rwEng.BuildReport();
        check(rwRep.SurvivorsQBh05NetPos3Q <= 2,
            "W10A_RANDOM_WALK_NO_SYSTEMATIC_FALSE_POSITIVES");
    }

    private static void TestB5PrivacyCompactSizeAndAssetClassBreakdown(Action<bool, string> check)
    {
        var eng = new CausalFactorDiscoveryEngine();
        var synthSymbols = new[]
        {
            ("PRIV_SYM_ALPHA", PepperstoneSymbolTaxonomy.Classify("EURUSD").AssetClassName),
            ("PRIV_SYM_BETA", PepperstoneSymbolTaxonomy.Classify("XAUUSD").AssetClassName),
            ("PRIV_SYM_GAMMA", PepperstoneSymbolTaxonomy.Classify("US500").AssetClassName),
            ("PRIV_SYM_DELTA", PepperstoneSymbolTaxonomy.Classify("BTCUSD").AssetClassName),
        };

        long rng = 0x55AA33CC77EE1199L;
        double NextUnit()
        {
            rng = unchecked(rng * 6364136223846793005L + 1442695040888963407L);
            return ((rng >> 33) & 0x7FFFFFFF) / (double)0x7FFFFFFF * 2.0d - 1.0d;
        }

        var px = new[] { 1.10d, 2400.0d, 5500.0d, 65000.0d };
        for (var t = 0; t < 420; t++)
        {
            var closeMs = (t + 1L) * HourMs;
            var batch = new CausalFactorDiscoveryBar[synthSymbols.Length];
            for (var s = 0; s < synthSymbols.Length; s++)
            {
                var r = 0.0004d * (s % 2 == 0 ? 1d : -1d) + 0.0018d * NextUnit();
                var open = px[s];
                var close = Math.Max(0.01d, open * (1.0d + r));
                var hi = Math.Max(open, close) * 1.001d;
                var lo = Math.Min(open, close) * 0.999d;
                px[s] = close;
                batch[s] = new CausalFactorDiscoveryBar(
                    synthSymbols[s].Item1,
                    synthSymbols[s].Item2,
                    closeMs - HourMs,
                    closeMs,
                    (decimal)open, (decimal)hi, (decimal)lo, (decimal)close,
                    SpreadBps: 1.0d, CommissionBps: 0.5d, SlippageBpsPerSide: 0.5d,
                    Financing: new CausalFinancingProfile(s % 2 == 0 ? 0.6d : -0.8d, s % 2 == 0 ? -0.9d : 0.5d));
            }
            eng.OnTimestampClosed(closeMs, batch, isEvaluationWindow: t >= 100);
        }

        var rpt = eng.BuildReport();
        var json = JsonSerializer.Serialize(rpt);

        check(rpt.ReadOnlyObserver && rpt.B5AggregateOnly, "W10A_B5_FLAGS_TRUE");
        check(rpt.AssetClassesObserved == 4, "W10A_ASSET_CLASSES_OBSERVED_4");
        check(rpt.PerAssetClassTopPairs.Count > 0 && rpt.PerAssetClassTopPairs.Count <= 20,
            "W10A_PER_ASSET_CLASS_TOP_PAIRS_POPULATED");
        check(json.Length < 250_000, "W10A_REPORT_JSON_COMPACT_UNDER_250KB");

        // Zero leakage of individual symbol names or raw bar/timestamp fields.
        var noSymbolLeak = !json.Contains("PRIV_SYM_ALPHA", StringComparison.Ordinal) &&
                           !json.Contains("PRIV_SYM_BETA", StringComparison.Ordinal) &&
                           !json.Contains("PRIV_SYM_GAMMA", StringComparison.Ordinal) &&
                           !json.Contains("PRIV_SYM_DELTA", StringComparison.Ordinal) &&
                           !json.Contains("OpenMid", StringComparison.Ordinal) &&
                           !json.Contains("CloseTimeUtcMs", StringComparison.Ordinal);
        check(noSymbolLeak, "W10A_B5_ZERO_SYMBOL_OR_BAR_LEAKAGE");

        // Asset class labels come from PepperstoneSymbolTaxonomy generic classes.
        var allClasses = rpt.PerAssetClassTopPairs.SelectMany(p => p.AssetClasses.Select(a => a.AssetClass)).ToHashSet(StringComparer.Ordinal);
        check(allClasses.Contains(PepperstoneSymbolTaxonomy.Classify("EURUSD").AssetClassName) && allClasses.Contains(PepperstoneSymbolTaxonomy.Classify("BTCUSD").AssetClassName),
            "W10A_PER_ASSET_CLASS_USES_TAXONOMY_CLASSES");
    }

    private static void TestVal9R1m1GlobalPsdUnderAggressiveConfig(Action<bool, string> check)
    {
        // Exact reproducer from Val 9 R1 Audit (W4c): EffectiveTauCycles = 2.0, InitialRidgeAlpha = 0.12
        // with cyclic negative correlation over 500 updates. Must remain strictly PSD on EVERY step.
        var cfg = new CausalOnlineRlsConfig
        {
            EffectiveTauCycles = 2.0d,
            InitialRidgeAlpha = 0.12d,
            HorizonsHours = new[] { 4, 8 },
        };
        var engine = new CausalOnlineRlsSignalEngine(cfg);
        check(engine.IsConfigValid, "W10A_R1M1_AGGRESSIVE_CONFIG_VALID");

        var allStrictPsd = true;
        var x = new double[CausalOnlineRlsSignalEngine.FeatureDimension];
        for (var step = 0; step < 500; step++)
        {
            x[0] = 1.0d;
            var phase = step % 4;
            for (var j = 1; j < CausalOnlineRlsSignalEngine.FeatureDimension; j++)
            {
                // Strong cyclic negative correlation across feature pairs that triggered indefinite P_t pre-fix
                x[j] = ((j + phase) % 2 == 0 ? 3.5d : -3.5d) * (1.0d + 0.1d * Math.Sin(step * 0.3d + j));
            }
            var y = (phase % 2 == 0 ? 120.0d : -120.0d);
            var ok4 = engine.ObserveMaturedLabel("SYN_STRESS", 4, x, y, (step + 1L) * HourMs, (step + 1L) * HourMs);
            var ok8 = engine.ObserveMaturedLabel("SYN_STRESS", 8, x, -y, (step + 1L) * HourMs, (step + 1L) * HourMs);
            if (!ok4 || !ok8) { allStrictPsd = false; break; }

            if (!engine.TryGetPooledCovarianceMatrix(4, out var p4) || !CausalOnlineRlsSignalEngine.IsStrictPsd(p4))
            {
                allStrictPsd = false;
                break;
            }
            if (!engine.TryGetPooledCovarianceMatrix(8, out var p8) || !CausalOnlineRlsSignalEngine.IsStrictPsd(p8))
            {
                allStrictPsd = false;
                break;
            }
        }

        check(allStrictPsd, "W10A_R1M1_GLOBAL_CHOLESKY_PSD_500_UPDATES_AGGRESSIVE_CONFIG");
    }

    private static void TestVal9R1m2PermutationInvarianceSameSymbolTieBreaker(Action<bool, string> check)
    {
        // Exact reproducer from Val 9 R1 Audit (W6b): 2 bars for the same symbol with different CloseTimeUtcMs
        // passed in forward vs reversed order inside one OnTimestampClosed call must yield bit-exact identical state.
        var engFwd = new CausalOnlineRlsSignalEngine(new CausalOnlineRlsConfig { HorizonsHours = new[] { 4 } });
        var engRev = new CausalOnlineRlsSignalEngine(new CausalOnlineRlsConfig { HorizonsHours = new[] { 4 } });

        var barEarly = new CausalRlsH1Bar("SYN_SAME", 0L, 1L * HourMs, 100m, 101m, 99m, 100.5m, 1.0d, 3.0d);
        var barLate = new CausalRlsH1Bar("SYN_SAME", 1L * HourMs, 2L * HourMs, 100.5m, 102m, 100m, 101.5m, 1.0d, 3.0d);

        var outFwd = engFwd.OnTimestampClosed(2L * HourMs, new[] { barEarly, barLate });
        var outRev = engRev.OnTimestampClosed(2L * HourMs, new[] { barLate, barEarly });

        // Feed 40 more identical bars so both engines mature labels and emit comparable state.
        for (var t = 3; t <= 42; t++)
        {
            var c = 100m + 0.2m * t;
            var b = new CausalRlsH1Bar("SYN_SAME", (t - 1L) * HourMs, t * HourMs, c - 0.1m, c + 0.5m, c - 0.5m, c, 1.0d, 3.0d);
            outFwd = engFwd.OnTimestampClosed(t * HourMs, new[] { b });
            outRev = engRev.OnTimestampClosed(t * HourMs, new[] { b });
        }

        var tFwd = engFwd.GetTelemetrySnapshot();
        var tRev = engRev.GetTelemetrySnapshot();
        var wFwdOk = engFwd.TryGetPooledWeights(4, out var wFwd);
        var wRevOk = engRev.TryGetPooledWeights(4, out var wRev);
        var weightsBitExact = wFwdOk && wRevOk && wFwd.Length == wRev.Length;
        for (var i = 0; weightsBitExact && i < wFwd.Length; i++)
            if (BitConverter.DoubleToInt64Bits(wFwd[i]) != BitConverter.DoubleToInt64Bits(wRev[i]))
                weightsBitExact = false;

        check(tFwd.TotalEvaluations == tRev.TotalEvaluations &&
              tFwd.TotalPooledUpdates == tRev.TotalPooledUpdates &&
              outFwd.Count == outRev.Count &&
              weightsBitExact,
            "W10A_R1M2_SAME_SYMBOL_CLOSETIME_TIEBREAKER_BIT_EXACT");
    }

    private static void TestVal9R1m3ExtremeDecimalPricesNoOverflow(Action<bool, string> check)
    {
        // Exact reproducer from Val 9 R1 Audit (W6c2): extreme decimal prices (5e28m) must NOT throw OverflowException.
        var engine = new CausalOnlineRlsSignalEngine(new CausalOnlineRlsConfig { HorizonsHours = new[] { 4 } });
        var noException = true;
        try
        {
            const decimal huge = 50_000_000_000_000_000_000_000_000_000m; // 5e28m
            for (var t = 1; t <= 40; t++)
            {
                var p = huge + t * 1_000_000_000_000_000_000_000_000m;
                var b = new CausalRlsH1Bar(
                    "SYN_HUGE",
                    (t - 1L) * HourMs,
                    t * HourMs,
                    p,
                    p + 1_000_000_000_000_000_000_000_000m,
                    p - 1_000_000_000_000_000_000_000_000m,
                    p + 500_000_000_000_000_000_000_000m,
                    1.0d,
                    3.0d);
                _ = engine.OnTimestampClosed(t * HourMs, new[] { b });
            }
        }
        catch (OverflowException)
        {
            noException = false;
        }

        check(noException, "W10A_R1M3_EXTREME_DECIMAL_5E28_NO_OVERFLOW_EXCEPTION");
    }

    private static List<CausalFactorDiscoveryBar[]> BuildDeterministicBars(
        int steps, double trendDrift, long seed, double spreadBps = 0.8d, double commBps = 0.4d)
    {
        long rng = seed;
        double NextUnit()
        {
            rng = unchecked(rng * 6364136223846793005L + 1442695040888963407L);
            return ((rng >> 33) & 0x7FFFFFFF) / (double)0x7FFFFFFF * 2.0d - 1.0d;
        }

        var syms = new[] { ("SYN_FX_1", "FX"), ("SYN_EQ_1", "EQUITY"), ("SYN_CM_1", "COMMODITY_METAL") };
        var px = new[] { 100.0d, 50.0d, 200.0d };
        var res = new List<CausalFactorDiscoveryBar[]>(steps);
        for (var t = 0; t < steps; t++)
        {
            var closeMs = (t + 1L) * HourMs;
            var batch = new CausalFactorDiscoveryBar[syms.Length];
            for (var s = 0; s < syms.Length; s++)
            {
                var r = trendDrift + 0.0020d * NextUnit();
                var open = px[s];
                var close = Math.Max(0.1d, open * (1.0d + r));
                var hi = Math.Max(open, close) * 1.001d;
                var lo = Math.Min(open, close) * 0.999d;
                px[s] = close;
                batch[s] = new CausalFactorDiscoveryBar(
                    syms[s].Item1, syms[s].Item2, closeMs - HourMs, closeMs,
                    (decimal)open, (decimal)hi, (decimal)lo, (decimal)close,
                    spreadBps, commBps, 0.5d,
                    new CausalFinancingProfile(0.2d, -0.3d));
            }
            res.Add(batch);
        }
        return res;
    }

    private static List<CausalFactorDiscoveryBar[]> BuildRegimeTrendBars(int steps, long seed)
    {
        // Multi-week alternating trend regimes (200h up / 200h down) so TSMOM has strong positive IC & positive net in >= 3/4 quarters.
        long rng = seed;
        double NextUnit()
        {
            rng = unchecked(rng * 6364136223846793005L + 1442695040888963407L);
            return ((rng >> 33) & 0x7FFFFFFF) / (double)0x7FFFFFFF * 2.0d - 1.0d;
        }

        var syms = new[] { ("TREND_FX", "FX"), ("TREND_IDX", "INDEX"), ("TREND_MET", "COMMODITY_METAL"), ("TREND_CR", "CRYPTO") };
        var px = new[] { 100.0d, 200.0d, 300.0d, 400.0d };
        var res = new List<CausalFactorDiscoveryBar[]>(steps);
        for (var t = 0; t < steps; t++)
        {
            var closeMs = (t + 1L) * HourMs;
            var batch = new CausalFactorDiscoveryBar[syms.Length];
            for (var s = 0; s < syms.Length; s++)
            {
                var regime = ((t + s * 50) / 180) % 2 == 0 ? 1.0d : -1.0d;
                var r = regime * 0.0018d + 0.0015d * NextUnit();
                var open = px[s];
                var close = Math.Max(1.0d, open * (1.0d + r));
                var hi = Math.Max(open, close) * 1.0008d;
                var lo = Math.Min(open, close) * 0.9992d;
                px[s] = close;
                batch[s] = new CausalFactorDiscoveryBar(
                    syms[s].Item1, syms[s].Item2, closeMs - HourMs, closeMs,
                    (decimal)open, (decimal)hi, (decimal)lo, (decimal)close,
                    SpreadBps: 0.5d, CommissionBps: 0.2d, SlippageBpsPerSide: 0.25d,
                    Financing: new CausalFinancingProfile(0.1d, -0.1d));
            }
            res.Add(batch);
        }
        return res;
    }
}
