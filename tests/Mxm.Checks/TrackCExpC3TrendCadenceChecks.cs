// MXM Track C EXP-C3 — Deterministic Unit Checks for:
//   1. Clean accounting fix (PARTIAL_ACTIVE_REDUCE excluded from HARD21, included in economic eligibility;
//      END_OF_WINDOW / FLOOR_GUARD_PENDING_AT_END excluded from both).
//   2. Native C# EXP-C3 arms: IntradayC3TrendM30 (Arm 1), IntradayC3TrendM15 (Arm 2), IntradayC3TrendM15Cooldown (Arm 3):
//      TREND-only (ZERO RANGE), H4/H8-only (ZERO H2), ATR_H / TrueCost >= 8x, ER_4h >= 0.25,
//      bidirectional Long/Short, Prior-Anchored Cholesky SPD (0 collapses).
//   3. Causal per-symbol anti-reentry cooldown (>= 120 min) in Arm 3 (suppression < 120m, expiry >= 120m).
//   4. Bit-for-bit AUTO-01 stateless restart parity (ReconstructFromHistory vs Decide) on mixed universe
//      (Executable subset of Informational) for ALL 3 EXP-C3 arms (especially Arm 3 with cooldown).
//   5. Core-Replay-Cloud parity and fail-closed validation.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class TrackCExpC3TrendCadenceChecks
{
    private const long M5Ms = 300_000L;
    private const long M15Ms = 900_000L;
    private const long M30Ms = 1_800_000L;
    private const long HourMs = 3_600_000L;
    private const long DayMs = 24L * HourMs;
    private const long Cooldown120MinMs = 120L * 60_000L;
    private const long BaseMs = 1_730_000_000_000L - (1_730_000_000_000L % HourMs);

    public static void Run(Action<bool, string> check)
    {
        CheckCleanAccountingPartialActiveReducePredicatesAndHard21(check);
        CheckC3ConfigsAndFailClosedGuards(check);
        CheckC3TrendOnlyH4H8BidirectionalAndGating(check);
        CheckC3Arm3CausalCooldownSuppressionAndExpiry(check);
        CheckC3Auto01StatelessRestartParityMixedUniverseAll3Arms(check);
        CheckC3CoreReplayCloudParity(check);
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
            double wick = Math.Abs(nxt - px) * 0.25d + px * 0.0005d;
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

    private static CausalRlsH1Bar BuildBarAtCadence(
        string symbol,
        IReadOnlyList<CausalOhlcvBar> m5Series,
        int endM5Index,
        int windowM5Bars,
        double costBps)
    {
        int startM5 = Math.Max(0, endM5Index - windowM5Bars + 1);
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
        var snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Series, closeMs);
        return new CausalRlsH1Bar(symbol, openMs, closeMs, o, h, l, c, costBps * 0.5d, costBps, null, double.NaN, snap);
    }

    private static void CheckCleanAccountingPartialActiveReducePredicatesAndHard21(Action<bool, string> check)
    {
        check(!CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(CleanSlateActivePositionManager.ExitReasonPartialActiveReduce, requireNonEmpty: true) &&
              CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason(CleanSlateActivePositionManager.ExitReasonPartialActiveReduce, requireNonEmpty: true) &&
              CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason("HORIZON", requireNonEmpty: true) &&
              CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason("STOP", requireNonEmpty: true) &&
              !CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason("END_OF_WINDOW", requireNonEmpty: true) &&
              !CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason("FLOOR_GUARD_PENDING_AT_END", requireNonEmpty: true) &&
              !CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason("", requireNonEmpty: true),
            "EXPC3_ACCOUNTING_PREDICATES_PARTIAL_ECONOMIC_YES_HARD21_NO_TERMINAL_NO");

        const long mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z (Monday)
        var trades = new List<CleanSlateFitnessTradePoint>
        {
            new(mon1 + 2 * HourMs, 20.39m, "SpotCrude", "POS_0", IsCompleteRoundTrip: false, IsLegitimatelyFunded: true,
                IsPartialReduction: true, IsSignalOnly: false, ExitReason: CleanSlateActivePositionManager.ExitReasonPartialActiveReduce),
            new(mon1 + 6 * HourMs, -12.64m, "SpotCrude", "POS_0", IsCompleteRoundTrip: true, IsLegitimatelyFunded: true,
                IsPartialReduction: false, IsSignalOnly: false, ExitReason: "STOP"),
        };
        for (int i = 1; i <= 20; i++)
        {
            trades.Add(new CleanSlateFitnessTradePoint(
                mon1 + (i + 6) * HourMs, 1.00m, "EURUSD", $"POS_{i}", IsCompleteRoundTrip: true, IsLegitimatelyFunded: true,
                IsPartialReduction: false, IsSignalOnly: false, ExitReason: "HORIZON"));
        }
        // Synthetic END_OF_WINDOW trade that must never count toward HARD21
        trades.Add(new CleanSlateFitnessTradePoint(
            mon1 + 3 * DayMs, 50.00m, "EURUSD", "POS_EOW", IsCompleteRoundTrip: false, IsLegitimatelyFunded: true,
            IsPartialReduction: false, IsSignalOnly: false, ExitReason: "END_OF_WINDOW"));

        var bars = new List<long>();
        for (int d = 0; d < 5; d++) bars.Add(mon1 + d * DayMs + 12 * HourMs);
        var weeks = CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(bars);

        var receipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 27.75m,
            InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.04m,
            MaxBalanceDrawdownFraction: 0.04m,
            TotalTrades: 21,
            WinningTrades: 21,
            LosingTrades: 0,
            ProfitFactor: 20.0d,
            ClosedTrades: trades,
            SystemWeeks: weeks,
            EvaluationStartUtcMs: mon1,
            EvaluationEndUtcMs: mon1 + 7 * DayMs));

        check(receipt.CompleteRoundTrips == 21 &&
              receipt.Hard21AllEligibleWeeksMet &&
              receipt.SearchEligible &&
              receipt.MinEligibleWeekRoundTrips == 21,
            "EXPC3_ACCOUNTING_CORE_HARD21_CONSOLIDATES_PARTIAL_WITHOUT_DOUBLE_COUNT");
    }

    private static void CheckC3ConfigsAndFailClosedGuards(Action<bool, string> check)
    {
        var c1 = CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM30);
        var c2 = CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15);
        var c3 = CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15Cooldown);

        check(c1.Arm == IntradayStructureArm.Arm4C3TrendM30 &&
              c1.HorizonsHours.SequenceEqual(new[] { 4, 8 }) &&
              c1.SubHourCadenceMinutes == 30 &&
              c1.MinAtrToCostRatio == 8.0d &&
              c1.TrendEfficiencyThreshold == 0.25d &&
              c1.RangeEfficiencyThreshold == 0.0d &&
              c1.SymbolCooldownMinutes == 0 &&
              c1.UsesSubHourCadence && c1.IsC3TrendOnlyArm,
            "EXPC3_ARM1_M30_CONFIG_EXACT");

        check(c2.Arm == IntradayStructureArm.Arm5C3TrendM15 &&
              c2.HorizonsHours.SequenceEqual(new[] { 4, 8 }) &&
              c2.SubHourCadenceMinutes == 15 &&
              c2.MinAtrToCostRatio == 8.0d &&
              c2.TrendEfficiencyThreshold == 0.25d &&
              c2.RangeEfficiencyThreshold == 0.0d &&
              c2.SymbolCooldownMinutes == 0 &&
              c2.UsesSubHourCadence && c2.IsC3TrendOnlyArm,
            "EXPC3_ARM2_M15_CONFIG_EXACT");

        check(c3.Arm == IntradayStructureArm.Arm6C3TrendM15Cooldown &&
              c3.HorizonsHours.SequenceEqual(new[] { 4, 8 }) &&
              c3.SubHourCadenceMinutes == 15 &&
              c3.MinAtrToCostRatio == 8.0d &&
              c3.TrendEfficiencyThreshold == 0.25d &&
              c3.RangeEfficiencyThreshold == 0.0d &&
              c3.SymbolCooldownMinutes == 120 &&
              c3.UsesSubHourCadence && c3.IsC3TrendOnlyArm,
            "EXPC3_ARM3_M15_COOLDOWN_CONFIG_EXACT");

        bool negCooldownRejected = false;
        try { _ = new CausalIntradayStructureSignalEngine(c3 with { SymbolCooldownMinutes = -1 }); }
        catch (ArgumentException) { negCooldownRejected = true; }
        check(negCooldownRejected, "EXPC3_NEGATIVE_COOLDOWN_FAIL_CLOSED");
    }

    private static void CheckC3TrendOnlyH4H8BidirectionalAndGating(Action<bool, string> check)
    {
        // Alternating sustained up-trend and down-trend regimes (high ER_4h >= 0.25) so RLS learns bidirectional trend alpha
        int totalM5 = 240 * 12;
        var m5UpDown = BuildSyntheticM5Series(totalM5, 100.0d, k =>
        {
            int block = (k / 144) % 2; // 12h up, 12h down
            return block == 0 ? 0.0014d : -0.0014d;
        });

        var modes = new[]
        {
            (SignalEngineMode.IntradayC3TrendM30, 6, CausalIntradayStructureSignalEngine.FamilyC3TrendM30, "M30"),
            (SignalEngineMode.IntradayC3TrendM15, 3, CausalIntradayStructureSignalEngine.FamilyC3TrendM15, "M15"),
            (SignalEngineMode.IntradayC3TrendM15Cooldown, 3, CausalIntradayStructureSignalEngine.FamilyC3TrendM15Cooldown, "M15"),
        };

        foreach (var (mode, stepM5, expectedFamily, expectedTf) in modes)
        {
            var cfg = CausalIntradayStructureConfig.ForSignalEngineMode(mode);
            var engine = new CausalIntradayStructureSignalEngine(cfg);
            bool anyH2 = false;
            bool allFamilyAndTfValid = true;
            int longs = 0, shorts = 0;

            for (int endIdx = 48; endIdx < totalM5; endIdx += stepM5)
            {
                bool isHourBoundary = ((endIdx + 1) % 12) == 0;
                int win = isHourBoundary ? 12 : stepM5;
                var bar = BuildBarAtCadence("SpotCrude", m5UpDown, endIdx, win, costBps: 2.0d);
                var cands = engine.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar });
                foreach (var c in cands)
                {
                    if (c.HorizonHours == 2 || (c.HorizonHours != 4 && c.HorizonHours != 8)) anyH2 = true;
                    if (c.FamilyId != expectedFamily || c.Timeframe != expectedTf) allFamilyAndTfValid = false;
                    if (c.Direction > 0) longs++;
                    else if (c.Direction < 0) shorts++;
                }
            }

            var tel = engine.GetIntradayTelemetrySnapshot();
            check(!anyH2 &&
                  allFamilyAndTfValid &&
                  tel.EmittedRangeRegimeCandidates == 0 &&
                  tel.CholeskyRejects == 0 &&
                  tel.MinCholeskyDiagonalObserved > 0d &&
                  longs > 0 && shorts > 0,
                $"EXPC3_{mode}_TREND_ONLY_H4H8_BIDIRECTIONAL_CHOLESKY_SPD");
        }

        // Strict ATR_H / TrueCost >= 8x gate: with huge costBps = 500, ATR_H / TrueCost < 8 -> 0 emitted, AtrToCostRejects > 0
        {
            var cfg = CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15);
            var engine = new CausalIntradayStructureSignalEngine(cfg);
            int emittedHighCost = 0;
            for (int endIdx = 48; endIdx < totalM5; endIdx += 3)
            {
                int win = ((endIdx + 1) % 12) == 0 ? 12 : 3;
                var bar = BuildBarAtCadence("EURUSD", m5UpDown, endIdx, win, costBps: 500.0d);
                emittedHighCost += engine.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }).Count;
            }
            var tel = engine.GetIntradayTelemetrySnapshot();
            check(emittedHighCost == 0 && tel.AtrToCostRejects > 0,
                "EXPC3_ATR_TO_COST_8X_GATE_STRICTLY_ENFORCED");
        }

        // Strict ER_4h >= 0.25 gate: pure alternating noise has ER_4h ~ 0 < 0.25 -> 0 emitted, RegimeRejects > 0
        {
            var m5Chop = BuildSyntheticM5Series(140 * 12, 100.0d, k => (k % 2 == 0) ? 0.0020d : -0.0020d);
            var cfg = CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15);
            var engine = new CausalIntradayStructureSignalEngine(cfg);
            int emittedChop = 0;
            for (int endIdx = 48; endIdx < 140 * 12; endIdx += 3)
            {
                int win = ((endIdx + 1) % 12) == 0 ? 12 : 3;
                var bar = BuildBarAtCadence("SpotCrude", m5Chop, endIdx, win, costBps: 1.0d);
                emittedChop += engine.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }).Count;
            }
            var tel = engine.GetIntradayTelemetrySnapshot();
            check(emittedChop == 0 && tel.RegimeRejects > 0 && tel.EmittedRangeRegimeCandidates == 0,
                "EXPC3_ER4H_025_TREND_ONLY_GATE_REJECTS_CHOP_ZERO_RANGE");
        }
    }

    private static void CheckC3Arm3CausalCooldownSuppressionAndExpiry(Action<bool, string> check)
    {
        int totalM5 = 220 * 12;
        var m5Trend = BuildSyntheticM5Series(totalM5, 100.0d, k => ((k / 144) % 2 == 0) ? 0.0015d : -0.0015d);

        var engNoCd = new CausalIntradayStructureSignalEngine(
            CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15));
        var engCd = new CausalIntradayStructureSignalEngine(
            CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15Cooldown));

        var emitTimesCd = new List<long>();
        int countNoCd = 0;
        for (int endIdx = 48; endIdx < totalM5; endIdx += 3)
        {
            int win = ((endIdx + 1) % 12) == 0 ? 12 : 3;
            var bar = BuildBarAtCadence("SpotCrude", m5Trend, endIdx, win, costBps: 2.0d);
            countNoCd += engNoCd.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar }).Count;
            var candsCd = engCd.OnTimestampClosed(bar.CloseTimeUtcMs, new[] { bar });
            if (candsCd.Count > 0)
                emitTimesCd.Add(bar.CloseTimeUtcMs);
        }

        bool allGapsAtLeast120Min = true;
        for (int i = 1; i < emitTimesCd.Count; i++)
        {
            if (emitTimesCd[i] - emitTimesCd[i - 1] < Cooldown120MinMs)
            {
                allGapsAtLeast120Min = false;
                break;
            }
        }
        var telNoCd = engNoCd.GetIntradayTelemetrySnapshot();
        var telCd = engCd.GetIntradayTelemetrySnapshot();

        check(allGapsAtLeast120Min &&
              emitTimesCd.Count >= 3 &&
              telCd.CooldownSuppressedCount > 0 &&
              telNoCd.CooldownSuppressedCount == 0 &&
              countNoCd > emitTimesCd.Count,
            "EXPC3_ARM3_CAUSAL_COOLDOWN_120MIN_SUPPRESSES_REENTRY_AND_ALLOWS_EXPIRY");
    }

    private static void CheckC3Auto01StatelessRestartParityMixedUniverseAll3Arms(Action<bool, string> check)
    {
        int totalM5 = 200 * 12;
        var m5Exec = BuildSyntheticM5Series(totalM5, 75.0d, k => ((k / 144) % 2 == 0) ? 0.0014d : -0.0014d);
        var m5Info1 = BuildSyntheticM5Series(totalM5, 1.10d, k => ((k / 120) % 2 == 0) ? 0.0008d : -0.0008d);
        var m5Info2 = BuildSyntheticM5Series(totalM5, 2500.0d, k => ((k / 160) % 2 == 0) ? -0.0012d : 0.0012d);

        // Mixed universe: Executable subset of Informational (SpotCrude executable; EURUSD & ETHUSD informational-only via high margin)
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["SpotCrude"] = new ExecutiveInstrumentEconomics("SpotCrude", 12m, 3m),
            ["EURUSD"] = new ExecutiveInstrumentEconomics("EURUSD", 500m, 100m),
            ["ETHUSD"] = new ExecutiveInstrumentEconomics("ETHUSD", 500m, 100m),
        };

        var arms = new[]
        {
            (SignalEngineMode.IntradayC3TrendM30, 6),
            (SignalEngineMode.IntradayC3TrendM15, 3),
            (SignalEngineMode.IntradayC3TrendM15Cooldown, 3),
        };

        foreach (var (mode, stepM5) in arms)
        {
            var compactCfg = new CausalCompactAlphaConfig();
            var partCfg = new UniversePartitionConfig();
            var intradayCfg = CausalIntradayStructureConfig.ForSignalEngineMode(mode, compactCfg);

            var liveAuth = new NativeExecutiveAuthority(compactCfg, partCfg, null, intradayCfg);
            var history = new List<(long DecisionTimeUtcMs, IReadOnlyList<CausalRlsH1Bar> Bars)>();
            var liveDecisions = new List<ExecutiveDecisionSet>();
            int restartCut = 150 * 12;

            for (int endIdx = 48; endIdx < totalM5; endIdx += stepM5)
            {
                int win = ((endIdx + 1) % 12) == 0 ? 12 : stepM5;
                var b1 = BuildBarAtCadence("SpotCrude", m5Exec, endIdx, win, 2.0d);
                var b2 = BuildBarAtCadence("EURUSD", m5Info1, endIdx, win, 1.5d);
                var b3 = BuildBarAtCadence("ETHUSD", m5Info2, endIdx, win, 3.0d);
                var batch = new[] { b1, b2, b3 };
                long t = b1.CloseTimeUtcMs;
                if (endIdx <= restartCut)
                {
                    history.Add((t, batch));
                    _ = liveAuth.Decide(new ExecutiveSnapshot(t, batch, 300m, econ));
                }
                else
                {
                    liveDecisions.Add(liveAuth.Decide(new ExecutiveSnapshot(t, batch, 300m, econ)));
                }
            }

            var restartedAuth = NativeExecutiveAuthority.ReconstructFromHistory(
                history, compactCfg, partCfg, macroMicroConfig: null, intradayConfig: intradayCfg);

            var restartedDecisions = new List<ExecutiveDecisionSet>();
            for (int endIdx = restartCut + stepM5; endIdx < totalM5; endIdx += stepM5)
            {
                int win = ((endIdx + 1) % 12) == 0 ? 12 : stepM5;
                var b1 = BuildBarAtCadence("SpotCrude", m5Exec, endIdx, win, 2.0d);
                var b2 = BuildBarAtCadence("EURUSD", m5Info1, endIdx, win, 1.5d);
                var b3 = BuildBarAtCadence("ETHUSD", m5Info2, endIdx, win, 3.0d);
                restartedDecisions.Add(restartedAuth.Decide(new ExecutiveSnapshot(b1.CloseTimeUtcMs, new[] { b1, b2, b3 }, 300m, econ)));
            }

            string liveDigest = NativeExecutiveAuthority.ComputeDecisionDigest(liveDecisions);
            string restartDigest = NativeExecutiveAuthority.ComputeDecisionDigest(restartedDecisions);
            check(liveDecisions.Count > 0 &&
                  liveDigest == restartDigest &&
                  liveAuth.GetIntradayTelemetrySnapshot()!.CooldownSuppressedCount ==
                  restartedAuth.GetIntradayTelemetrySnapshot()!.CooldownSuppressedCount,
                $"EXPC3_{mode}_AUTO01_STATELESS_RESTART_PARITY_MIXED_UNIVERSE_BIT_EXACT");
        }
    }

    private static void CheckC3CoreReplayCloudParity(Action<bool, string> check)
    {
        int totalM5 = 160 * 12;
        var m5Series = BuildSyntheticM5Series(totalM5, 80.0d, k => ((k / 144) % 2 == 0) ? 0.0014d : -0.0014d);
        var compactCfg = new CausalCompactAlphaConfig();
        var partCfg = new UniversePartitionConfig();
        var intradayCfg = CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayC3TrendM15Cooldown, compactCfg);

        var coreAuth = new NativeExecutiveAuthority(compactCfg, partCfg, null, intradayCfg);
        var replayAuth = new NativeExecutiveAuthority(compactCfg, partCfg, null, intradayCfg);
        var cloudAuth = new NativeExecutiveAuthority(compactCfg, partCfg, null, intradayCfg);

        var coreSets = new List<ExecutiveDecisionSet>();
        var replaySets = new List<ExecutiveDecisionSet>();
        var cloudSets = new List<ExecutiveDecisionSet>();

        for (int endIdx = 48; endIdx < totalM5; endIdx += 3)
        {
            var mb = m5Series[endIdx];
            long t = mb.CloseTimeUtcMs;
            var snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Series, t);
            decimal bid = mb.Close;
            decimal ask = mb.Close + 0.02m;

            var coreBar = ExecutiveBarAdapter.FromQuote(
                "SpotCrude", t, bid, ask, mb.High, mb.Low, mb.Open, 2.0d, null, double.NaN, snap);
            var replayBar = new CleanSlateReplayBar(
                TimestampUtcMs: t, Symbol: "SpotCrude", AssetClass: "Energy", Factor: "Energy", Family: "INTRADAY",
                Bid: bid, Ask: ask, High: mb.High, Low: mb.Low, EurPerUnitPerPrice: 0.90m,
                MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m, MarginPerUnitEur: 12m,
                EntryCostPerUnitEur: 0m, CloseCostPerUnitEur: 0m, AdverseSlippagePrice: 0.01m,
                GapFractionQ99: 0.005m, CanCrossClose: true, CostBps: 2.0d, ObservedMarketPrice: (bid + ask) / 2m,
                Open: mb.Open, IntradayM5Snapshot: snap);
            var (rBar, rEcon) = CleanSlateCoreSession.BuildExecutiveInputs(replayBar, 0.05m, includeCausalSwap: false);

            var cloudBar = new CloudBarQuote(
                TimestampUtcMs: t, Symbol: "SpotCrude", AssetClass: "Energy", Factor: "Energy", Family: "INTRADAY",
                Bid: bid, Ask: ask, High: mb.High, Low: mb.Low, EurPerUnitPerPrice: 0.90m,
                MarginPerUnitEur: 12m, EntryCostPerUnitEur: 0m, CloseCostPerUnitEur: 0m,
                AdverseSlippagePrice: 0.01m, GapFractionQ99: 0.005m, CanCrossClose: true,
                MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m, CostBps: 2.0d,
                ObservedMarketPrice: (bid + ask) / 2m, Open: mb.Open, IntradayM5Snapshot: snap);
            var (cBar, cEcon) = CleanSlateCloudStatelessAdapter.BuildExecutiveInputs(cloudBar, 0.05m, includeCausalSwap: false);

            if (coreBar.HasValue && rBar.HasValue && cBar.HasValue)
            {
                var econCore = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal) { ["SpotCrude"] = rEcon };
                var econReplay = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal) { ["SpotCrude"] = rEcon };
                var econCloud = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal) { ["SpotCrude"] = cEcon };
                coreSets.Add(coreAuth.Decide(new ExecutiveSnapshot(t, new[] { coreBar.Value }, 300m, econCore)));
                replaySets.Add(replayAuth.Decide(new ExecutiveSnapshot(t, new[] { rBar.Value }, 300m, econReplay)));
                cloudSets.Add(cloudAuth.Decide(new ExecutiveSnapshot(t, new[] { cBar.Value }, 300m, econCloud)));
            }
        }

        string coreDigest = NativeExecutiveAuthority.ComputeDecisionDigest(coreSets);
        string replayDigest = NativeExecutiveAuthority.ComputeDecisionDigest(replaySets);
        string cloudDigest = NativeExecutiveAuthority.ComputeDecisionDigest(cloudSets);
        check(coreSets.Count > 0 && coreDigest == replayDigest && coreDigest == cloudDigest,
            "EXPC3_CORE_REPLAY_CLOUD_BIT_EXACT_PARITY_M15_COOLDOWN");
    }
}
