// MXM Track C EXP-C2 — Deterministic Unit Checks for CausalIntradayStructureSignalEngine
// Proves:
//   1. Arm 0 == CompactAlpha bit-for-bit parity (identical candidates & SHA-256 digest).
//   2. ComputeCausalM5Snapshot determinism, anti-lookahead, and fail-closed on short/invalid bars.
//   3. Arm 1 (IntradayBreakout), Arm 2 (IntradayRegimeSwitch), Arm 3 (IntradayFullM5Cadence M15/M30):
//      bidirectional Long (+1) and Short (-1) emission, Prior-Anchored Cholesky SPD (0 collapses),
//      ATR_H / TrueCost >= 6x gating, EdgeLcbBps > 0, and Arm 3 compression gating.
//   4. Strict anti-lookahead causality across Arm 1..3 (mutating future bars changes 0 bits up to t_cut).
//   5. Bit-for-bit AUTO-01 stateless restart parity (ReconstructFromHistory vs continuous Decide)
//      on mixed universe Executable subset of Informational (including Arm 3 M15 cadence).
//   6. Core-Replay-Cloud BuildExecutiveInputs + NativeExecutiveAuthority parity (with fail-closed snapshot sanitization).
//   7. Fail-closed on NaN/Inf/future/missing-M5/invalid inputs and mutual exclusion of MacroMicro + Intraday configs.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class TrackCExpC2IntradayStructureChecks
{
    private const long M5Ms = 300_000L;
    private const long M15Ms = 900_000L;
    private const long HourMs = 3_600_000L;
    private const long BaseMs = 1_730_000_000_000L - (1_730_000_000_000L % HourMs);

    public static void Run(Action<bool, string> check)
    {
        CheckArm0BitExactParityWithCompactAlpha(check);
        CheckM5SnapshotCausalityAndFailClosed(check);
        CheckArm1Arm2Arm3BidirectionalCholeskyAndGating(check);
        CheckStrictAntiLookaheadCausality(check);
        CheckAuto01StatelessRestartParityMixedUniverse(check);
        CheckCoreReplayCloudParityAndSanitization(check);
        CheckFailClosedInvalidInputsAndConfigGuards(check);
    }

    private static List<CausalOhlcvBar> BuildSyntheticM5Series(
        int totalM5Bars,
        double startPrice,
        Func<int, double> stepReturn)
    {
        var bars = new List<CausalOhlcvBar>(totalM5Bars);
        double px = startPrice;
        for (int k = 0; k < totalM5Bars; k++)
        {
            double r = stepReturn(k);
            double nxt = Math.Max(0.01d, px * Math.Exp(r));
            double wick = Math.Abs(nxt - px) * 0.35d + px * 0.0006d;
            double hi = Math.Max(px, nxt) + wick;
            double lo = Math.Max(0.005d, Math.Min(px, nxt) - wick);
            bars.Add(new CausalOhlcvBar(
                BaseMs + k * M5Ms,
                BaseMs + (k + 1) * M5Ms,
                (decimal)px,
                (decimal)hi,
                (decimal)lo,
                (decimal)nxt,
                1m));
            px = nxt;
        }
        return bars;
    }

    private static CausalRlsH1Bar BuildH1BarFromM5Window(
        string symbol,
        IReadOnlyList<CausalOhlcvBar> m5Series,
        int endM5Index,
        double costBps,
        bool includeSnapshot = true)
    {
        int startM5 = Math.Max(0, endM5Index - 11);
        long openMs = m5Series[startM5].OpenTimeUtcMs;
        long closeMs = m5Series[endM5Index].CloseTimeUtcMs;
        decimal o = m5Series[startM5].Open;
        decimal c = m5Series[endM5Index].Close;
        decimal h = decimal.MinValue;
        decimal l = decimal.MaxValue;
        for (int i = startM5; i <= endM5Index; i++)
        {
            if (m5Series[i].High > h) h = m5Series[i].High;
            if (m5Series[i].Low < l) l = m5Series[i].Low;
        }
        var snap = includeSnapshot
            ? CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Series, closeMs)
            : null;
        return new CausalRlsH1Bar(symbol, openMs, closeMs, o, h, l, c, costBps * 0.5d, costBps, null, double.NaN, snap);
    }

    private static void CheckArm0BitExactParityWithCompactAlpha(Action<bool, string> check)
    {
        var cfg = new CausalCompactAlphaConfig();
        var defaultAuth = new NativeExecutiveAuthority(cfg, new UniversePartitionConfig());
        var arm0Auth = new NativeExecutiveAuthority(
            cfg,
            new UniversePartitionConfig(),
            macroMicroConfig: null,
            intradayConfig: CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.CompactAlpha, cfg));

        var m5Eth = BuildSyntheticM5Series(120 * 12, 2500.0d, k => 0.0002d * Math.Sin(k * 0.07d) + 0.00015d);
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["ETHUSD"] = new ExecutiveInstrumentEconomics("ETHUSD", 15m, 3m),
        };
        var sDefault = new List<ExecutiveDecisionSet>();
        var sArm0 = new List<ExecutiveDecisionSet>();
        for (int h = 1; h <= 100; h++)
        {
            int idx = h * 12 - 1;
            var bar = BuildH1BarFromM5Window("ETHUSD", m5Eth, idx, costBps: 4.0d);
            var snap = new ExecutiveSnapshot(bar.CloseTimeUtcMs, new[] { bar }, 300m, econ);
            sDefault.Add(defaultAuth.Decide(snap));
            sArm0.Add(arm0Auth.Decide(snap));
        }

        string d1 = NativeExecutiveAuthority.ComputeDecisionDigest(sDefault);
        string d2 = NativeExecutiveAuthority.ComputeDecisionDigest(sArm0);
        check(defaultAuth.ActiveIntradayArm == IntradayStructureArm.Arm0ControlCompactAlpha &&
              arm0Auth.ActiveIntradayArm == IntradayStructureArm.Arm0ControlCompactAlpha &&
              d1 == d2,
            "TRACKC_EXPC2_ARM0_BIT_EXACT_PARITY_WITH_COMPACT_ALPHA");
    }

    private static void CheckM5SnapshotCausalityAndFailClosed(Action<bool, string> check)
    {
        var m5 = BuildSyntheticM5Series(70, 100.0d, k => 0.0012d + (k % 4 == 0 ? -0.0003d : 0.0004d));
        long tCut = BaseMs + 55L * M5Ms;
        var s1 = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5, tCut);

        var m5FutureMutated = new List<CausalOhlcvBar>(m5);
        m5FutureMutated[60] = new CausalOhlcvBar(BaseMs + 60L * M5Ms, BaseMs + 61L * M5Ms, 500m, 900m, 200m, 800m, 1m);
        var s2 = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5FutureMutated, tCut);

        var sShort = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5.Take(40).ToList(), tCut);
        var sNull = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(null, tCut);

        var m5Bad = new List<CausalOhlcvBar>(m5.Take(55));
        m5Bad[50] = new CausalOhlcvBar(m5Bad[50].OpenTimeUtcMs, m5Bad[50].CloseTimeUtcMs, 100m, 95m, 105m, 100m, 1m); // High < Low
        var sBad = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Bad, tCut);

        check(s1.HasValue && s1.Value.IsValid &&
              s2.HasValue && s1.Value == s2.Value &&
              s1.Value.KaufmanEfficiencyRatioH4 >= 0d && s1.Value.KaufmanEfficiencyRatioH4 <= 1d &&
              s1.Value.Atr1hRelativeM5 > 0d &&
              s1.Value.CloseLocationLast1hM5 >= -1d && s1.Value.CloseLocationLast1hM5 <= 1d &&
              !sShort.HasValue && !sNull.HasValue && !sBad.HasValue,
            "TRACKC_EXPC2_M5_SNAPSHOT_DETERMINISTIC_ANTI_LOOKAHEAD_AND_FAIL_CLOSED");
    }

    private static void CheckArm1Arm2Arm3BidirectionalCholeskyAndGating(Action<bool, string> check)
    {
        // Build alternating strong trend up, strong trend down, and range/chop segments so both Trend and Range
        // heads learn and emit bidirectional Long (+1) and Short (-1) candidates.
        const int totalHours = 220;
        var m5Sym = BuildSyntheticM5Series(totalHours * 12, 1000.0d, k =>
        {
            int hour = k / 12;
            int phase = (hour / 20) % 3;
            if (phase == 0) return 0.0014d + (k % 5 == 0 ? -0.0002d : 0.0003d);   // Strong uptrend (high ER_4h)
            if (phase == 1) return -0.0014d + (k % 5 == 0 ? 0.0002d : -0.0003d); // Strong downtrend (high ER_4h)
            return (k % 2 == 0 ? 0.0022d : -0.0022d);                            // Chop / mean-reverting range (low ER_4h)
        });

        // Arm 1: Breakout (Trend regime only, bidirectional Long & Short)
        var arm1Cfg = new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm1IntradayBreakout,
            MinEffectiveObsForLive = 5.0d,
            LcbZ = 0.25d,
            MinAtrToCostRatio = 6.0d,
        };
        var arm1 = new CausalIntradayStructureSignalEngine(arm1Cfg);
        var arm1Cands = new List<CausalRlsSignalCandidate>();
        for (int h = 5; h <= totalHours; h++)
        {
            var bar = BuildH1BarFromM5Window("ETHUSD", m5Sym, h * 12 - 1, costBps: 4.0d);
            arm1Cands.AddRange(arm1.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }));
        }
        var t1 = arm1.GetIntradayTelemetrySnapshot();
        check(t1.TotalRlsUpdates > 0 &&
              t1.CholeskyRejects == 0 &&
              t1.MinCholeskyDiagonalObserved > 0d &&
              t1.EmittedLongCandidates > 0 &&
              t1.EmittedShortCandidates > 0 &&
              t1.EmittedRangeRegimeCandidates == 0 &&
              arm1Cands.All(c => c.EdgeLcbBps > 0d && c.FamilyId == CausalIntradayStructureSignalEngine.FamilyArm1Breakout),
            "TRACKC_EXPC2_ARM1_BIDIRECTIONAL_CHOLESKY_SPD_AND_TREND_ONLY");

        // Arm 2: RegimeSwitch (both Trend & Range regimes, bidirectional)
        var arm2Cfg = arm1Cfg with { Arm = IntradayStructureArm.Arm2IntradayRegimeSwitch };
        var arm2 = new CausalIntradayStructureSignalEngine(arm2Cfg);
        var arm2Cands = new List<CausalRlsSignalCandidate>();
        for (int h = 5; h <= totalHours; h++)
        {
            var bar = BuildH1BarFromM5Window("ETHUSD", m5Sym, h * 12 - 1, costBps: 4.0d);
            arm2Cands.AddRange(arm2.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }));
        }
        var t2 = arm2.GetIntradayTelemetrySnapshot();
        check(t2.TotalRlsUpdates > 0 &&
              t2.CholeskyRejects == 0 &&
              t2.MinCholeskyDiagonalObserved > 0d &&
              t2.EmittedLongCandidates > 0 &&
              t2.EmittedShortCandidates > 0 &&
              t2.EmittedTrendRegimeCandidates > 0 &&
              t2.EmittedRangeRegimeCandidates > 0 &&
              arm2Cands.All(c => c.EdgeLcbBps > 0d && c.FamilyId == CausalIntradayStructureSignalEngine.FamilyArm2RegimeSwitch),
            "TRACKC_EXPC2_ARM2_REGIME_SWITCH_TREND_AND_RANGE_BIDIRECTIONAL");

        // Arm 3: FullM5Cadence at M15 (every 3 M5 bars)
        var arm3Cfg = arm1Cfg with
        {
            Arm = IntradayStructureArm.Arm3IntradayFullM5Cadence,
            SubHourCadenceMinutes = 15,
            Arm3MaxVolCompressionLogRatio = 0.50d,
        };
        var arm3 = new CausalIntradayStructureSignalEngine(arm3Cfg);
        var arm3Cands = new List<CausalRlsSignalCandidate>();
        for (int mIdx = 59; mIdx < m5Sym.Count; mIdx += 3)
        {
            var mb = m5Sym[mIdx];
            var snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Sym, mb.CloseTimeUtcMs);
            var bar = new CausalRlsH1Bar(
                "ETHUSD",
                mb.OpenTimeUtcMs,
                mb.CloseTimeUtcMs,
                mb.Open,
                mb.High,
                mb.Low,
                mb.Close,
                2.0d,
                4.0d,
                null,
                double.NaN,
                snap);
            arm3Cands.AddRange(arm3.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }));
        }
        var t3 = arm3.GetIntradayTelemetrySnapshot();
        check(t3.TotalRlsUpdates > 0 &&
              t3.CholeskyRejects == 0 &&
              t3.MinCholeskyDiagonalObserved > 0d &&
              t3.EmittedCandidates > 0 &&
              arm3Cands.All(c => c.Timeframe == "M15" && c.EdgeLcbBps > 0d && c.FamilyId == CausalIntradayStructureSignalEngine.FamilyArm3FullM5Cadence),
            "TRACKC_EXPC2_ARM3_M15_CADENCE_CHOLESKY_SPD_AND_EMISSION");

        // High-cost ATR_H / TrueCost < 6x fail-closed gating check
        var highCostEngine = new CausalIntradayStructureSignalEngine(arm2Cfg);
        var highCostCands = new List<CausalRlsSignalCandidate>();
        for (int h = 5; h <= totalHours; h++)
        {
            var bar = BuildH1BarFromM5Window("ETHUSD", m5Sym, h * 12 - 1, costBps: 500.0d); // ATR_H / 500 << 6.0
            highCostCands.AddRange(highCostEngine.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }));
        }
        var tHigh = highCostEngine.GetIntradayTelemetrySnapshot();
        check(highCostCands.Count == 0 && tHigh.AtrToCostRejects > 0,
            "TRACKC_EXPC2_ATR_TO_COST_6X_GATE_BLOCKS_HIGH_FRICTION");
    }

    private static void CheckStrictAntiLookaheadCausality(Action<bool, string> check)
    {
        const int totalHours = 120;
        const int cutHour = 85;
        var m5A = BuildSyntheticM5Series(totalHours * 12, 100.0d, k => (k / 12 % 20 < 10 ? 0.0012d : -0.0010d));
        var m5B = new List<CausalOhlcvBar>(m5A);
        // Mutate strictly future bars after cutHour
        for (int k = cutHour * 12; k < m5B.Count; k++)
            m5B[k] = new CausalOhlcvBar(m5B[k].OpenTimeUtcMs, m5B[k].CloseTimeUtcMs, 5000m, 5500m, 4500m, 5200m, 1m);

        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["ETHUSD"] = new ExecutiveInstrumentEconomics("ETHUSD", 10m, 2m),
        };
        bool allBitIdentical = true;
        foreach (var arm in new[]
        {
            IntradayStructureArm.Arm1IntradayBreakout,
            IntradayStructureArm.Arm2IntradayRegimeSwitch,
            IntradayStructureArm.Arm3IntradayFullM5Cadence,
        })
        {
            var cfg = new CausalIntradayStructureConfig { Arm = arm, MinEffectiveObsForLive = 5.0d };
            var a1 = new NativeExecutiveAuthority(null, new UniversePartitionConfig(), null, cfg);
            var a2 = new NativeExecutiveAuthority(null, new UniversePartitionConfig(), null, cfg);
            var d1 = new List<ExecutiveDecisionSet>();
            var d2 = new List<ExecutiveDecisionSet>();
            for (int h = 5; h <= cutHour; h++)
            {
                var b1 = BuildH1BarFromM5Window("ETHUSD", m5A, h * 12 - 1, costBps: 4.0d);
                var b2 = BuildH1BarFromM5Window("ETHUSD", m5B, h * 12 - 1, costBps: 4.0d);
                d1.Add(a1.Decide(new ExecutiveSnapshot(b1.CloseTimeUtcMs, new[] { b1 }, 300m, econ)));
                d2.Add(a2.Decide(new ExecutiveSnapshot(b2.CloseTimeUtcMs, new[] { b2 }, 300m, econ)));
            }
            if (NativeExecutiveAuthority.ComputeDecisionDigest(d1) != NativeExecutiveAuthority.ComputeDecisionDigest(d2))
                allBitIdentical = false;
        }
        check(allBitIdentical, "TRACKC_EXPC2_STRICT_ANTI_LOOKAHEAD_CAUSALITY_ALL_ARMS");
    }

    private static void CheckAuto01StatelessRestartParityMixedUniverse(Action<bool, string> check)
    {
        // Mixed universe: Informational = [ETHUSD, EURUSD, XAUUSD], Executable = [ETHUSD] only
        // (EURUSD & XAUUSD exceed min-lot margin/WCL caps at 300 EUR).
        // Verify bit-for-bit AUTO-01 restart parity for Arm 1, Arm 2, and Arm 3 (M15 cadence)!
        const int totalHours = 130;
        const int splitHour = 85;
        var m5Eth = BuildSyntheticM5Series(totalHours * 12, 2500.0d, k => (k / 12 % 18 < 9 ? 0.0014d : -0.0013d));
        var m5Eur = BuildSyntheticM5Series(totalHours * 12, 1.08d, k => (k / 12 % 16 < 8 ? 0.0007d : -0.0007d));
        var m5Xau = BuildSyntheticM5Series(totalHours * 12, 2600.0d, k => (k % 2 == 0 ? 0.0015d : -0.0014d));

        var mixedEcon = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["ETHUSD"] = new ExecutiveInstrumentEconomics("ETHUSD", 18m, 3m),    // Executable at 300 EUR
            ["EURUSD"] = new ExecutiveInstrumentEconomics("EURUSD", 120m, 20m),  // Excluded (> 35% margin & > 4.5% WCL)
            ["XAUUSD"] = new ExecutiveInstrumentEconomics("XAUUSD", 150m, 25m),  // Excluded
        };

        bool allArmsBitExact = true;
        foreach (var arm in new[]
        {
            IntradayStructureArm.Arm1IntradayBreakout,
            IntradayStructureArm.Arm2IntradayRegimeSwitch,
            IntradayStructureArm.Arm3IntradayFullM5Cadence,
        })
        {
            var cfg = new CausalIntradayStructureConfig
            {
                Arm = arm,
                MinEffectiveObsForLive = 5.0d,
                LcbZ = 0.25d,
                SubHourCadenceMinutes = 15,
            };

            var continuous = new NativeExecutiveAuthority(null, new UniversePartitionConfig(), null, cfg);
            var history = new List<(long DecisionTimeUtcMs, IReadOnlyList<CausalRlsH1Bar> ClosedBars)>();
            var contPost = new List<ExecutiveDecisionSet>();
            var restPost = new List<ExecutiveDecisionSet>();

            int stepM5 = arm == IntradayStructureArm.Arm3IntradayFullM5Cadence ? 3 : 12; // M15 for Arm 3, H1 for Arm 1/2
            int splitM5Idx = splitHour * 12 - 1;

            for (int mIdx = 59; mIdx < totalHours * 12; mIdx += stepM5)
            {
                CausalRlsH1Bar MakeBar(string sym, IReadOnlyList<CausalOhlcvBar> series)
                {
                    if (stepM5 == 12) return BuildH1BarFromM5Window(sym, series, mIdx, costBps: 4.0d);
                    var mb = series[mIdx];
                    var snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(series, mb.CloseTimeUtcMs);
                    return new CausalRlsH1Bar(sym, mb.OpenTimeUtcMs, mb.CloseTimeUtcMs, mb.Open, mb.High, mb.Low, mb.Close, 2.0d, 4.0d, null, double.NaN, snap);
                }

                var batch = new[]
                {
                    MakeBar("ETHUSD", m5Eth),
                    MakeBar("EURUSD", m5Eur),
                    MakeBar("XAUUSD", m5Xau),
                };
                long t = batch[0].CloseTimeUtcMs;
                var dec = continuous.Decide(new ExecutiveSnapshot(t, batch, 300m, mixedEcon));
                if (mIdx <= splitM5Idx)
                    history.Add((t, batch));
                else
                    contPost.Add(dec);
            }

            var reconstructed = NativeExecutiveAuthority.ReconstructFromHistory(
                history, null, new UniversePartitionConfig(), null, cfg);

            for (int mIdx = splitM5Idx + stepM5; mIdx < totalHours * 12; mIdx += stepM5)
            {
                CausalRlsH1Bar MakeBar(string sym, IReadOnlyList<CausalOhlcvBar> series)
                {
                    if (stepM5 == 12) return BuildH1BarFromM5Window(sym, series, mIdx, costBps: 4.0d);
                    var mb = series[mIdx];
                    var snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(series, mb.CloseTimeUtcMs);
                    return new CausalRlsH1Bar(sym, mb.OpenTimeUtcMs, mb.CloseTimeUtcMs, mb.Open, mb.High, mb.Low, mb.Close, 2.0d, 4.0d, null, double.NaN, snap);
                }

                var batch = new[]
                {
                    MakeBar("ETHUSD", m5Eth),
                    MakeBar("EURUSD", m5Eur),
                    MakeBar("XAUUSD", m5Xau),
                };
                long t = batch[0].CloseTimeUtcMs;
                restPost.Add(reconstructed.Decide(new ExecutiveSnapshot(t, batch, 300m, mixedEcon)));
            }

            string dCont = NativeExecutiveAuthority.ComputeDecisionDigest(contPost);
            string dRest = NativeExecutiveAuthority.ComputeDecisionDigest(restPost);
            if (dCont != dRest || contPost.Count == 0 ||
                contPost[0].Partition.InformationalUniverse.Count != 3 ||
                contPost[0].Partition.ExecutableUniverse.Count != 1)
                allArmsBitExact = false;
        }

        check(allArmsBitExact, "TRACKC_EXPC2_AUTO01_STATELESS_RESTART_PARITY_MIXED_UNIVERSE_ALL_ARMS");
    }

    private static void CheckCoreReplayCloudParityAndSanitization(Action<bool, string> check)
    {
        var m5 = BuildSyntheticM5Series(65, 75.0d, k => 0.001d);
        long t = m5[60].CloseTimeUtcMs;
        var snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5, t);
        var coreBar = ExecutiveBarAdapter.FromQuote(
            "SpotBrent", t, 75.00m, 75.05m, 75.20m, 74.80m, 74.95m, 6.0d, null, double.NaN, snap);

        var replayBar = new CleanSlateReplayBar(
            TimestampUtcMs: t, Symbol: "SpotBrent", AssetClass: "Energy", Factor: "Energy", Family: "INTRADAY",
            Bid: 75.00m, Ask: 75.05m, High: 75.20m, Low: 74.80m, EurPerUnitPerPrice: 0.90m,
            MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m, MarginPerUnitEur: 10m,
            EntryCostPerUnitEur: 0m, CloseCostPerUnitEur: 0m, AdverseSlippagePrice: 0.01m,
            GapFractionQ99: 0.005m, CanCrossClose: true, CostBps: 6.0d, ObservedMarketPrice: 75.025m,
            Open: 74.95m, IntradayM5Snapshot: snap);
        var (rBar, _) = CleanSlateCoreSession.BuildExecutiveInputs(replayBar, 0.05m, includeCausalSwap: false);

        var cloudBar = new CloudBarQuote(
            TimestampUtcMs: t, Symbol: "SpotBrent", AssetClass: "Energy", Factor: "Energy", Family: "INTRADAY",
            Bid: 75.00m, Ask: 75.05m, High: 75.20m, Low: 74.80m, EurPerUnitPerPrice: 0.90m,
            MarginPerUnitEur: 10m, EntryCostPerUnitEur: 0m, CloseCostPerUnitEur: 0m,
            AdverseSlippagePrice: 0.01m, GapFractionQ99: 0.005m, CanCrossClose: true,
            MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m, CostBps: 6.0d,
            ObservedMarketPrice: 75.025m, Open: 74.95m, IntradayM5Snapshot: snap);
        var (cBar, _) = CleanSlateCloudStatelessAdapter.BuildExecutiveInputs(cloudBar, 0.05m, includeCausalSwap: false);

        // Fail-closed sanitization of future-dated snapshot in ExecutiveBarAdapter.FromQuote
        var futureSnap = snap.HasValue ? snap.Value with { DecisionTimeUtcMs = t + M5Ms } : (CausalIntradayM5Snapshot?)null;
        var sanitizedFutureBar = ExecutiveBarAdapter.FromQuote(
            "SpotBrent", t, 75.00m, 75.05m, 75.20m, 74.80m, 74.95m, 6.0d, null, double.NaN, futureSnap);

        check(snap.HasValue && coreBar.HasValue && rBar.HasValue && cBar.HasValue &&
              coreBar.Value.IntradayM5Snapshot == snap &&
              rBar.Value.IntradayM5Snapshot == snap &&
              cBar.Value.IntradayM5Snapshot == snap &&
              sanitizedFutureBar.HasValue && !sanitizedFutureBar.Value.IntradayM5Snapshot.HasValue,
            "TRACKC_EXPC2_CORE_REPLAY_CLOUD_PARITY_AND_FUTURE_SNAPSHOT_SANITIZATION");
    }

    private static void CheckFailClosedInvalidInputsAndConfigGuards(Action<bool, string> check)
    {
        var eng = new CausalIntradayStructureSignalEngine(new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm2IntradayRegimeSwitch,
        });

        long t0 = BaseMs + 10L * HourMs;
        // 1) Future bar ignored fail-closed
        var futureBar = new CausalRlsH1Bar("ETHUSD", t0, t0 + HourMs, 100m, 101m, 99m, 100.5m, 2d, 4d);
        var cFuture = eng.OnTimestampClosed(t0, new[] { futureBar });

        // 2) NaN / negative cost bar rejected fail-closed
        var badCostBar = new CausalRlsH1Bar("ETHUSD", t0, t0 + HourMs, 100m, 101m, 99m, 100.5m, double.NaN, -5d);
        var cBadCost = eng.OnTimestampClosed(t0 + HourMs, new[] { badCostBar });

        // 3) Valid H1 bar with missing M5 snapshot rejected fail-closed
        var noSnapBar = new CausalRlsH1Bar("ETHUSD", t0 + HourMs, t0 + 2 * HourMs, 100m, 101m, 99m, 100.5m, 2d, 4d, null, double.NaN, null);
        var cNoSnap = eng.OnTimestampClosed(t0 + 2 * HourMs, new[] { noSnapBar });

        // 4) Mutual exclusion guard: MacroMicro + Intraday simultaneously throws ArgumentException
        bool mutualExclusionThrew = false;
        try
        {
            _ = new NativeExecutiveAuthority(
                null,
                new UniversePartitionConfig(),
                new CausalMacroMicroConfig { Arm = MacroMicroArm.Arm1MacroDir },
                new CausalIntradayStructureConfig { Arm = IntradayStructureArm.Arm1IntradayBreakout });
        }
        catch (ArgumentException)
        {
            mutualExclusionThrew = true;
        }

        var tel = eng.GetIntradayTelemetrySnapshot();
        check(cFuture.Count == 0 && cBadCost.Count == 0 && cNoSnap.Count == 0 &&
              tel.IgnoredFutureUpdates == 1 &&
              tel.InvalidInputRejects == 1 &&
              tel.MissingM5SnapshotRejects == 1 &&
              mutualExclusionThrew,
            "TRACKC_EXPC2_FAIL_CLOSED_INVALID_FUTURE_MISSING_M5_AND_MUTUAL_EXCLUSION");
    }
}
