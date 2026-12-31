// MXM Val 6 (SEM-M1 + SEM-M6) unit and adversarial regression checks.
// Covers:
//  - SEM-M1: CleanSlateActivePositionManager (HOLD / REDUCE / CLOSE, MinVolume/VolumeStep,
//    HARD21 partial exclusion, opportunity-cost rotation vs free-margin preservation, fail-closed).
//  - SEM-M6: CausalMultiTimeframeAggregator (M5 -> M15/M30/H1/H4 exact OHLCV, no partial buckets,
//    1000x future-corruption anti-lookahead) and MultiFamilyCausalSignalEngine (MH_TSR,
//    MEAN_REVERSION_VOL_BAND, BREAKOUT_VOL_COMPRESSION, causal swap cost, PortfolioCandidateRanker).
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

internal static class W6ActiveMgmtMultiFamilyChecks
{
    public static void Run(Action<bool, string> check)
    {
        RunSemM1Checks(check);
        RunSemM6Checks(check);
        RunR1AdversarialRegressionWitnesses(check);
    }

    private static OpenPositionSnapshot MakeBasePosition() => new(
        PositionId: "W6-POS-001",
        Symbol: "EURUSD",
        Side: 1,
        CurrentVolume: 2000m,
        MinVolume: 1000m,
        VolumeStep: 100m,
        EntryPrice: 1.1000m,
        CurrentPrice: 1.1025m,
        UnrealizedNetEur: 0.30m,
        RealizedSoFarEur: 0m,
        CurrentExpectedResidualEdgeBps: 18d,
        ExpectedResidualEdgeEur: 1.20m,
        CurrentSignalDirection: 1,
        SignalConfidence: 0.70d,
        CloseCostBps: 2d,
        CloseCostEur: 0.10m,
        CurrentVolatilityBps: 40d,
        EntryVolatilityBps: 40d,
        MarginUsedEur: 60m,
        RiskBudgetUsedEur: 15m,
        HoldingBars: 4,
        BestUnrealizedNetEur: 0.35m,
        InitialExpectedEdgeEur: 1.50m);

    private static void RunSemM1Checks(Action<bool, string> check)
    {
        var basePos = MakeBasePosition();

        // 1. Default HOLD when residual edge > 0, vol normal, no superior constrained candidate.
        var holdDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(basePos));
        check(holdDec.InputValid &&
              holdDec.Action == ActivePositionAction.Hold &&
              !holdDec.IsPartialReduction &&
              holdDec.CloseVolume == 0m &&
              holdDec.RemainingVolume == 2000m &&
              holdDec.ExitReason == CleanSlateActivePositionManager.ExitReasonHold &&
              holdDec.ResidualNetEdgeAfterCloseCostEur == 1.10m,
            "W6_SEM_M1_DEFAULT_HOLD_RESIDUAL_EDGE_POSITIVE");

        // 2. Active CLOSE on signal reversal (long & short).
        var revLong = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            basePos with { CurrentSignalDirection = -1, SignalConfidence = 0.55d }));
        check(revLong.InputValid &&
              revLong.Action == ActivePositionAction.Close &&
              !revLong.IsPartialReduction &&
              revLong.CloseVolume == 2000m &&
              revLong.RemainingVolume == 0m &&
              revLong.ExitReason == CleanSlateActivePositionManager.ExitReasonSignalReversal,
            "W6_SEM_M1_CLOSE_SIGNAL_REVERSAL_LONG");

        var revShort = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            basePos with { Side = -1, CurrentSignalDirection = 1, SignalConfidence = 0.55d }));
        check(revShort.InputValid &&
              revShort.Action == ActivePositionAction.Close &&
              !revShort.IsPartialReduction &&
              revShort.CloseVolume == 2000m &&
              revShort.ExitReason == CleanSlateActivePositionManager.ExitReasonSignalReversal,
            "W6_SEM_M1_CLOSE_SIGNAL_REVERSAL_SHORT");

        // 3. Active CLOSE on severe residual edge degradation (< 0 after close cost).
        var degDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            basePos with { ExpectedResidualEdgeEur = 0.08m, CloseCostEur = 0.10m }));
        check(degDec.InputValid &&
              degDec.Action == ActivePositionAction.Close &&
              !degDec.IsPartialReduction &&
              degDec.CloseVolume == 2000m &&
              degDec.RemainingVolume == 0m &&
              degDec.ResidualNetEdgeAfterCloseCostEur == -0.02m &&
              degDec.ExitReason == CleanSlateActivePositionManager.ExitReasonEdgeDegradation,
            "W6_SEM_M1_CLOSE_EDGE_DEGRADATION");

        // 4. Partial REDUCE on volatility expansion.
        var volRed = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            basePos with { CurrentVolatilityBps = 64d, EntryVolatilityBps = 40d }));
        check(volRed.InputValid &&
              volRed.Action == ActivePositionAction.Reduce &&
              volRed.IsPartialReduction &&
              volRed.ExitReason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce &&
              volRed.CloseVolume == 1000m &&
              volRed.RemainingVolume == 1000m &&
              Math.Abs(volRed.VolatilityRatio - 1.6d) < 1e-12,
            "W6_SEM_M1_REDUCE_VOLATILITY_EXPANSION");

        // 5. Partial REDUCE on edge capture (UnrealizedNetEur >= 0.25 and captured >= 0.65).
        var capRed = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            basePos with { UnrealizedNetEur = 1.05m, InitialExpectedEdgeEur = 1.50m }));
        check(capRed.InputValid &&
              capRed.Action == ActivePositionAction.Reduce &&
              capRed.IsPartialReduction &&
              capRed.ExitReason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce &&
              capRed.CloseVolume == 1000m &&
              capRed.RemainingVolume == 1000m &&
              Math.Abs(capRed.CapturedEdgeFraction - 0.70d) < 1e-12,
            "W6_SEM_M1_REDUCE_EDGE_CAPTURE");

        // 6. CRITICAL HARD21 integration: partial reductions are NEVER counted toward 21 weekly round trips.
        check(!CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(volRed.ExitReason),
            "W6_SEM_M1_PARTIAL_REDUCE_EXIT_REASON_EXCLUDED_BY_HARD21_HELPER");
        {
            const long mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z
            const long hour = 3_600_000L;
            var trades = new List<CleanSlateFitnessTradePoint>();
            for (var i = 0; i < 20; i++)
            {
                trades.Add(new CleanSlateFitnessTradePoint(
                    CloseTimeUtcMs: mon1 + (i + 1) * hour,
                    NetProfitEur: 1.00m,
                    Symbol: "EURUSD",
                    PositionId: $"COMPLETE-{i}",
                    IsCompleteRoundTrip: true,
                    IsLegitimatelyFunded: true,
                    IsPartialReduction: false,
                    IsSignalOnly: false,
                    ExitReason: "HORIZON"));
            }
            for (var i = 0; i < 5; i++)
            {
                trades.Add(new CleanSlateFitnessTradePoint(
                    CloseTimeUtcMs: mon1 + (21 + i) * hour,
                    NetProfitEur: 0.50m,
                    Symbol: "EURUSD",
                    PositionId: $"PARTIAL-{i}",
                    IsCompleteRoundTrip: false,
                    IsLegitimatelyFunded: true,
                    IsPartialReduction: volRed.IsPartialReduction,
                    IsSignalOnly: false,
                    ExitReason: volRed.ExitReason));
            }

            var fitness = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 22.50m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.04m,
                TotalTrades: trades.Count,
                WinningTrades: trades.Count,
                LosingTrades: 0,
                ProfitFactor: double.PositiveInfinity,
                ClosedTrades: trades,
                EvaluationStartUtcMs: mon1,
                EvaluationEndUtcMs: mon1 + 7 * 24 * hour));

            check(!fitness.SearchEligible &&
                  fitness.CompleteRoundTrips == 20 &&
                  fitness.MinEligibleWeekRoundTrips == 20 && !fitness.Hard21AllEligibleWeeksMet &&
                  fitness.ExcludedNonCompleteEntries == 5 &&
                  fitness.Rejections.Any(r => r.Contains("HARD21", StringComparison.OrdinalIgnoreCase)),
                "W6_SEM_M1_HARD21_EVALUATOR_EXCLUDES_PARTIAL_REDUCTIONS");
        }

        // 7. MinVolume & VolumeStep quantization and dust prevention.
        {
            // CurrentVolume=1500, MinVolume=1000, Step=100 -> impossible to reduce >=1000 AND leave >=1000 -> Hold.
            var noHeadroom = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolume = 1500m, MinVolume = 1000m, VolumeStep = 100m, CurrentVolatilityBps = 70d }));
            check(noHeadroom.InputValid && noHeadroom.Action == ActivePositionAction.Hold &&
                  noHeadroom.CloseVolume == 0m && noHeadroom.RemainingVolume == 1500m,
                "W6_SEM_M1_NO_DUST_BELOW_MIN_VOLUME_HOLDS");

            // CurrentVolume=2300, MinVolume=1000, Step=100, targetFraction=0.70 -> raw 1610 -> rem 700 < 1000 -> clamped to 1300 / rem 1000.
            var adjusted = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolume = 2300m, MinVolume = 1000m, VolumeStep = 100m, CurrentVolatilityBps = 70d },
                Config: new ActivePositionManagementConfig { VolatilityReduceFraction = 0.70m }));
            check(adjusted.InputValid && adjusted.Action == ActivePositionAction.Reduce &&
                  adjusted.IsPartialReduction && adjusted.CloseVolume == 1300m && adjusted.RemainingVolume == 1000m,
                "W6_SEM_M1_ADJUSTS_REDUCE_TO_PRESERVE_MIN_VOLUME");

            // Emergency volatility escalation when partial reduction has no headroom.
            var emerg = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolume = 1500m, MinVolume = 1000m, VolumeStep = 100m, CurrentVolatilityBps = 130d }));
            check(emerg.InputValid && emerg.Action == ActivePositionAction.Close &&
                  !emerg.IsPartialReduction && emerg.ExitReason == CleanSlateActivePositionManager.ExitReasonEmergencyVolatilityClose,
                "W6_SEM_M1_EMERGENCY_VOLATILITY_ESCALATES_TO_CLOSE");

            // EscalateDustReduceToClose = true closes instead of holding when dust blocks partial reduce.
            var esc = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolume = 1500m, MinVolume = 1000m, VolumeStep = 100m, CurrentVolatilityBps = 70d },
                Config: new ActivePositionManagementConfig { EscalateDustReduceToClose = true }));
            check(esc.InputValid && esc.Action == ActivePositionAction.Close &&
                  !esc.IsPartialReduction && esc.ExitReason == CleanSlateActivePositionManager.ExitReasonDustReduceEscalatedClose,
                "W6_SEM_M1_ESCALATE_DUST_REDUCE_TO_CLOSE");
        }

        // 8. Opportunity-cost rotation vs HOLD (cost coverage, free-margin preservation, unlockability, tie-breaking).
        {
            var superior = new CompetingCandidateSnapshot(
                Symbol: "XAUUSD",
                FamilyId: MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression,
                Timeframe: "H1",
                Direction: 1,
                ExpectedNetEdgeBps: 50d,
                ExpectedNetEdgeEur: 2.50m,
                RequiredMarginEur: 50m,
                RequiredRiskBudgetEur: 12m,
                RotationRoundTripCostEur: 0.25m,
                EntryCostBps: 3d);

            // Wave 1A (E329): ExpectedNetEdgeEur is already NET of the candidate round trip -> deducted once only.
            // Constrained + advantage = 2.50 - 1.20 - 0.10 (position close) = 1.20 > 0.10 -> Close & Rotate.
            var rot = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { superior }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            check(rot.InputValid && rot.Action == ActivePositionAction.Close &&
                  !rot.IsPartialReduction &&
                  rot.ExitReason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation &&
                  rot.RotatedToSymbol == "XAUUSD" &&
                  rot.BestOpportunityAdvantageEur == 1.20m,
                "W6_SEM_M1_OPPORTUNITY_ROTATION_CLOSES_WHEN_NET_ADVANTAGE_EXCEEDS_COST");

            // Advantage does NOT cover the close cost + buffer: 1.25 - 1.20 - 0.10 = -0.05 <= 0.10 -> Hold.
            var marginal = superior with { ExpectedNetEdgeEur = 1.25m, ExpectedNetEdgeBps = 20d };
            var holdNotCovered = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { marginal }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            check(holdNotCovered.InputValid && holdNotCovered.Action == ActivePositionAction.Hold &&
                  holdNotCovered.ReasonCode == "HOLD_OPPORTUNITY_COST_NOT_COVERED" &&
                  holdNotCovered.BestOpportunityAdvantageEur == -0.05m,
                "W6_SEM_M1_OPPORTUNITY_HOLDS_WHEN_ROTATION_COST_NOT_COVERED");

            // Free margin & free risk ALREADY suffice -> must NOT close existing profitable position!
            var holdFreeOk = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { superior }, FreeMarginEur: 100m, FreeRiskBudgetEur: 50m));
            check(holdFreeOk.InputValid && holdFreeOk.Action == ActivePositionAction.Hold &&
                  holdFreeOk.CloseVolume == 0m,
                "W6_SEM_M1_DOES_NOT_CLOSE_PROFITABLE_POSITION_WHEN_FREE_RESOURCES_SUFFICE");

            // Even closing this position does NOT unlock enough margin (10 + 60 = 70 < 120) -> Hold.
            var tooLarge = superior with { RequiredMarginEur = 120m };
            var holdCannotUnlock = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { tooLarge }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            check(holdCannotUnlock.InputValid && holdCannotUnlock.Action == ActivePositionAction.Hold,
                "W6_SEM_M1_DOES_NOT_ROTATE_IF_UNLOCKED_MARGIN_INSUFFICIENT");

            // Permutation invariance on equal-advantage competing candidates.
            var candA = superior with { Symbol = "AUDUSD" };
            var candB = superior with { Symbol = "USDJPY" };
            var p1 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { candB, candA }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            var p2 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { candA, candB }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            check(p1 == p2 && p1.RotatedToSymbol == "AUDUSD",
                "W6_SEM_M1_OPPORTUNITY_CANDIDATE_PERMUTATION_INVARIANT");
        }

        // 9. Determinism & fail-closed validation on corrupt/NaN/null inputs.
        {
            var d1 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(basePos));
            var d2 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(basePos));
            check(d1 == d2, "W6_SEM_M1_STATELESS_DETERMINISTIC");

            var nullDec = CleanSlateActivePositionManager.Evaluate(null);
            var nanDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolatilityBps = double.NaN }));
            var zeroVolDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolume = 0m }));
            var negCostDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CloseCostEur = -0.01m }));

            check(!nullDec.InputValid && nullDec.Action == ActivePositionAction.Hold && nullDec.CloseVolume == 0m &&
                  !nanDec.InputValid && nanDec.Action == ActivePositionAction.Hold &&
                  !zeroVolDec.InputValid && zeroVolDec.Action == ActivePositionAction.Hold &&
                  !negCostDec.InputValid && negCostDec.Action == ActivePositionAction.Hold,
                "W6_SEM_M1_FAIL_CLOSED_ON_NULL_NAN_INVALID_INPUTS");
        }
    }

    private static void RunSemM6Checks(Action<bool, string> check)
    {
        const long t0 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z (Monday)
        const long m5Ms = 300_000L;
        const long h1Ms = 3_600_000L;

        // 1. Exact OHLCV aggregation M5 -> M15, M30, H1, H4 + no partial bucket leakage.
        {
            var m5 = new List<CausalOhlcvBar>();
            for (var i = 0; i < 60; i++) // 5 hours of M5 bars
            {
                var o = 100m + i * 0.1m;
                var c = o + 0.05m;
                var h = Math.Max(o, c) + (i == 7 ? 5m : 0.2m);
                var l = Math.Min(o, c) - (i == 2 ? 3m : 0.1m);
                m5.Add(new CausalOhlcvBar(t0 + i * m5Ms, t0 + (i + 1) * m5Ms, o, h, l, c, 10m + i));
            }

            // Decision time at 4h 45m -> 19 closed M15 bars, 9 closed M30 bars, 4 closed H1 bars, 1 closed H4 bar!
            var decisionMs = t0 + (4 * 60 + 45) * 60_000L;
            var all = CausalMultiTimeframeAggregator.AggregateAll(
                m5, CausalTimeframe.M5,
                new[] { CausalTimeframe.M15, CausalTimeframe.M30, CausalTimeframe.H1, CausalTimeframe.H4 },
                decisionMs);

            check(all[CausalTimeframe.M15].Count == 19 &&
                  all[CausalTimeframe.M30].Count == 9 &&
                  all[CausalTimeframe.H1].Count == 4 &&
                  all[CausalTimeframe.H4].Count == 1,
                "W6_SEM_M6_AGGREGATOR_EXACT_CLOSED_BUCKET_COUNTS_NO_PARTIAL_LEAK");

            // Verify exact OHLCV of first H1 bar (M5 bars 0..11).
            var firstH1 = all[CausalTimeframe.H1][0];
            var expHigh = m5.Take(12).Max(b => b.High);
            var expLow = m5.Take(12).Min(b => b.Low);
            var expVol = m5.Take(12).Sum(b => b.Volume);
            check(firstH1.OpenTimeUtcMs == t0 &&
                  firstH1.CloseTimeUtcMs == t0 + h1Ms &&
                  firstH1.Open == m5[0].Open &&
                  firstH1.High == expHigh &&
                  firstH1.Low == expLow &&
                  firstH1.Close == m5[11].Close &&
                  firstH1.Volume == expVol,
                "W6_SEM_M6_AGGREGATOR_EXACT_OHLCV_ARITHMETIC");

            // Input permutation invariance (reversed source bars).
            var reversed = m5.AsEnumerable().Reverse().ToList();
            var h1Rev = CausalMultiTimeframeAggregator.Aggregate(reversed, CausalTimeframe.M5, CausalTimeframe.H1, decisionMs);
            check(h1Rev.SequenceEqual(all[CausalTimeframe.H1]),
                "W6_SEM_M6_AGGREGATOR_PERMUTATION_INVARIANT");
        }

        // 2. Targeted synthetic regimes for all 3 orthogonal families + 1000x adversarial anti-lookahead test.
        var trendBars = BuildTrendSeries(t0, h1Ms, 60, direction: 1);
        var downTrendBars = BuildTrendSeries(t0, h1Ms, 60, direction: -1);
        var meanRevUpExtBars = BuildMeanReversionSeries(t0, h1Ms, 60, spikeDirection: 1, explosiveVol: false);
        var meanRevDownExtBars = BuildMeanReversionSeries(t0, h1Ms, 60, spikeDirection: -1, explosiveVol: false);
        var fallingKnifeBars = BuildMeanReversionSeries(t0, h1Ms, 60, spikeDirection: -1, explosiveVol: true);
        var breakoutUpBars = BuildBreakoutSqueezeSeries(t0, h1Ms, 60, breakoutDirection: 1, compressed: true);
        var breakoutDownBars = BuildBreakoutSqueezeSeries(t0, h1Ms, 60, breakoutDirection: -1, compressed: true);
        var noSqueezeBars = BuildBreakoutSqueezeSeries(t0, h1Ms, 60, breakoutDirection: 1, compressed: false);

        var decisionAt40 = t0 + 40 * h1Ms; // bars 0..39 closed; bars 40..59 strictly in the future

        var trendSigs = MultiFamilyCausalSignalEngine.EvaluateSeries("TREND_UP", CausalTimeframe.H1, trendBars, decisionAt40, 1.5d);
        var downSigs = MultiFamilyCausalSignalEngine.EvaluateSeries("TREND_DN", CausalTimeframe.H1, downTrendBars, decisionAt40, 1.5d);
        check(trendSigs.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyMhTsr && s.Direction == 1 && s.ExpectedNetEdgeBps > 0d) &&
              downSigs.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyMhTsr && s.Direction == -1 && s.ExpectedNetEdgeBps > 0d),
            "W6_SEM_M6_FAMILY_MH_TSR_TREND_UP_AND_DOWN");

        var mrUpSigs = MultiFamilyCausalSignalEngine.EvaluateSeries("MR_UP", CausalTimeframe.H1, meanRevUpExtBars, decisionAt40, 1.5d);
        var mrDnSigs = MultiFamilyCausalSignalEngine.EvaluateSeries("MR_DN", CausalTimeframe.H1, meanRevDownExtBars, decisionAt40, 1.5d);
        var mrKnife = MultiFamilyCausalSignalEngine.EvaluateSeries("MR_KNIFE", CausalTimeframe.H1, fallingKnifeBars, decisionAt40, 1.5d);
        check(mrUpSigs.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyMeanReversionVolBand && s.Direction == -1 && s.ExpectedNetEdgeBps > 0d) &&
              mrDnSigs.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyMeanReversionVolBand && s.Direction == 1 && s.ExpectedNetEdgeBps > 0d) &&
              !mrKnife.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyMeanReversionVolBand),
            "W6_SEM_M6_FAMILY_MEAN_REVERSION_AND_ANTI_FALLING_KNIFE");

        var boUpSigs = MultiFamilyCausalSignalEngine.EvaluateSeries("BO_UP", CausalTimeframe.H1, breakoutUpBars, decisionAt40, 1.5d);
        var boDnSigs = MultiFamilyCausalSignalEngine.EvaluateSeries("BO_DN", CausalTimeframe.H1, breakoutDownBars, decisionAt40, 1.5d);
        var boNoSq = MultiFamilyCausalSignalEngine.EvaluateSeries("BO_NOSQ", CausalTimeframe.H1, noSqueezeBars, decisionAt40, 1.5d);
        check(boUpSigs.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression && s.Direction == 1 && s.ExpectedNetEdgeBps > 0d) &&
              boDnSigs.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression && s.Direction == -1 && s.ExpectedNetEdgeBps > 0d) &&
              !boNoSq.Any(s => s.FamilyId == MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression),
            "W6_SEM_M6_FAMILY_BREAKOUT_VOL_COMPRESSION_AND_SQUEEZE_GATE");

        // 3. Adversarial 1000x future corruption anti-lookahead test across ALL 3 families simultaneously.
        {
            static List<CausalOhlcvBar> CorruptFuture(IReadOnlyList<CausalOhlcvBar> bars, long decisionMs) =>
                bars.Select(b => b.CloseTimeUtcMs > decisionMs
                    ? new CausalOhlcvBar(b.OpenTimeUtcMs, b.CloseTimeUtcMs, b.Open * 1000m, b.High * 1000m, b.Low * 1000m, b.Close * 1000m, b.Volume * 1000m)
                    : b).ToList();

            var origUniverse = new[]
            {
                new MultiFamilySymbolSeries("SYM_TREND", "fx", CausalTimeframe.H1, trendBars, 1.5d),
                new MultiFamilySymbolSeries("SYM_MR", "fx", CausalTimeframe.H1, meanRevUpExtBars, 1.5d),
                new MultiFamilySymbolSeries("SYM_BO", "metal", CausalTimeframe.H1, breakoutUpBars, 1.5d),
            };
            var corruptedUniverse = new[]
            {
                new MultiFamilySymbolSeries("SYM_TREND", "fx", CausalTimeframe.H1, CorruptFuture(trendBars, decisionAt40), 1.5d),
                new MultiFamilySymbolSeries("SYM_MR", "fx", CausalTimeframe.H1, CorruptFuture(meanRevUpExtBars, decisionAt40), 1.5d),
                new MultiFamilySymbolSeries("SYM_BO", "metal", CausalTimeframe.H1, CorruptFuture(breakoutUpBars, decisionAt40), 1.5d),
            };

            var h1OnlyCfg = new MultiFamilySignalConfig { Timeframes = new[] { CausalTimeframe.H1, CausalTimeframe.H4 } };
            var resOrig = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(origUniverse, decisionAt40, h1OnlyCfg);
            var resCorrupt = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(corruptedUniverse, decisionAt40, h1OnlyCfg);

            check(resOrig.Candidates.Count == resCorrupt.Candidates.Count &&
                  resOrig.Candidates.SequenceEqual(resCorrupt.Candidates) &&
                  resOrig.ActiveFamilyCount == 3 &&
                  resOrig.CountsByFamily.ContainsKey(MultiFamilyCausalSignalEngine.FamilyMhTsr) &&
                  resOrig.CountsByFamily.ContainsKey(MultiFamilyCausalSignalEngine.FamilyMeanReversionVolBand) &&
                  resOrig.CountsByFamily.ContainsKey(MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression) &&
                  resOrig.EffectiveFamilyCount > 1.5d,
                "W6_SEM_M6_ADVERSARIAL_1000X_FUTURE_CORRUPTION_BIT_IDENTICAL_ALL_3_FAMILIES");

            // 4. Direct compatibility with PortfolioCandidateRanker + permutation invariance.
            var ranked1 = MultiFamilyCausalSignalEngine.RankWithPortfolioRanker(
                resOrig.Candidates,
                Array.Empty<PortfolioRiskExposure>());
            var reversedUniverse = origUniverse.Reverse().ToArray();
            var resRev = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(reversedUniverse, decisionAt40, h1OnlyCfg);
            var ranked2 = MultiFamilyCausalSignalEngine.RankWithPortfolioRanker(
                resRev.Candidates,
                Array.Empty<PortfolioRiskExposure>());

            check(ranked1.Count == resOrig.Candidates.Count &&
                  ranked1.Any(r => r.Eligible) &&
                  resOrig.Candidates.SequenceEqual(resRev.Candidates) &&
                  ranked1.SequenceEqual(ranked2),
                "W6_SEM_M6_PORTFOLIO_RANKER_COMPATIBILITY_AND_PERMUTATION_INVARIANCE");
        }

        // 5. Causal swap cost integration & fail-closed NaN swap rejection.
        {
            var heavySwap = new CausalFinancingProfile(SwapLongBpsPerDay: -5000d, SwapShortBpsPerDay: -5000d, UseProrataFloorWhenNoRollover: true);
            var nanSwap = new CausalFinancingProfile(SwapLongBpsPerDay: double.NaN, SwapShortBpsPerDay: double.NaN, UseProrataFloorWhenNoRollover: true);
            var cfg = new MultiFamilySignalConfig { Timeframes = new[] { CausalTimeframe.H1 } };

            var resHeavy = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
                new[] { new MultiFamilySymbolSeries("SYM_TREND", "fx", CausalTimeframe.H1, trendBars, 1.5d, heavySwap) },
                decisionAt40, cfg);
            var resNan = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
                new[] { new MultiFamilySymbolSeries("SYM_TREND", "fx", CausalTimeframe.H1, trendBars, 1.5d, nanSwap) },
                decisionAt40, cfg);

            check(resHeavy.AdmittedNetPositiveSignals == 0 && resHeavy.RejectedCostFilteredSignals > 0 &&
                  resNan.AdmittedNetPositiveSignals == 0 && resNan.RejectedCostFilteredSignals > 0,
                "W6_SEM_M6_CAUSAL_SWAP_COST_AND_NAN_SWAP_FAIL_CLOSED");
        }
    }

    private static List<CausalOhlcvBar> BuildTrendSeries(long t0, long stepMs, int count, int direction)
    {
        var list = new List<CausalOhlcvBar>(count);
        var px = 100m;
        for (var i = 0; i < count; i++)
        {
            var open = px;
            var delta = direction * (0.35m + (i % 3 == 0 ? 0.15m : -0.05m));
            px = Math.Max(1m, px + delta);
            var high = Math.Max(open, px) + 0.15m;
            var low = Math.Min(open, px) - 0.15m;
            list.Add(new CausalOhlcvBar(t0 + i * stepMs, t0 + (i + 1) * stepMs, open, high, low, px, 100m));
        }
        return list;
    }

    private static List<CausalOhlcvBar> BuildMeanReversionSeries(long t0, long stepMs, int count, int spikeDirection, bool explosiveVol)
    {
        var list = new List<CausalOhlcvBar>(count);
        var prevClose = 100m;
        for (var i = 0; i < count; i++)
        {
            decimal close;
            decimal spread;
            if (i == 39)
            {
                // Decision bar at index 39: extreme deviation outside prior [19..38] band.
                close = 100m + spikeDirection * (explosiveVol ? 6.0m : 1.35m);
                spread = explosiveVol ? 6.5m : 0.30m;
            }
            else
            {
                var wave = (i % 4) switch { 0 => 0.40m, 1 => -0.35m, 2 => 0.30m, _ => -0.35m };
                close = 100m + wave;
                spread = 0.35m;
            }
            var open = prevClose;
            var high = Math.Max(open, close) + spread;
            var low = Math.Min(open, close) - spread;
            list.Add(new CausalOhlcvBar(t0 + i * stepMs, t0 + (i + 1) * stepMs, open, high, low, close, 100m));
            prevClose = close;
        }
        return list;
    }

    private static List<CausalOhlcvBar> BuildBreakoutSqueezeSeries(long t0, long stepMs, int count, int breakoutDirection, bool compressed)
    {
        var list = new List<CausalOhlcvBar>(count);
        var prevClose = 100m;
        for (var i = 0; i < count; i++)
        {
            decimal close;
            decimal halfRange;
            if (i < 30)
            {
                // Earlier high-volatility regime (long ATR large).
                close = 100m + (i % 2 == 0 ? 1.5m : -1.5m);
                halfRange = 2.0m;
            }
            else if (i < 39)
            {
                // Recent regime: tight squeeze if compressed==true, wide if compressed==false.
                close = 100m + (i % 2 == 0 ? (compressed ? 0.15m : 1.6m) : (compressed ? -0.15m : -1.6m));
                halfRange = compressed ? 0.25m : 2.2m;
            }
            else if (i == 39)
            {
                // Confirmed breakout close outside prior 12-bar channel [27..38].
                close = 100m + breakoutDirection * 4.5m;
                halfRange = 0.6m;
            }
            else
            {
                close = 100m + breakoutDirection * 5.0m;
                halfRange = 0.5m;
            }
            var open = prevClose;
            var high = Math.Max(open, close) + halfRange;
            var low = Math.Min(open, close) - halfRange;
            list.Add(new CausalOhlcvBar(t0 + i * stepMs, t0 + (i + 1) * stepMs, open, high, low, close, 100m));
            prevClose = close;
        }
        return list;
    }

    private static void RunR1AdversarialRegressionWitnesses(Action<bool, string> check)
    {
        const long t0 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z (Monday)
        const long m5 = 300_000L;
        const long hour = 3_600_000L;

        // W4 (R1-m2): OHLC-inconsistent bar (Open=100, High=99 < Open, Low=98, Close=100) must be rejected fail-closed.
        {
            var badBar = new CausalOhlcvBar(t0, t0 + m5, 100m, 99m, 98m, 100m, 10m);
            var badLowBar = new CausalOhlcvBar(t0 + m5, t0 + 2 * m5, 100m, 102m, 101m, 100.5m, 10m);
            var agg = CausalMultiTimeframeAggregator.Aggregate(
                new[] { badBar, badLowBar }, CausalTimeframe.M5, CausalTimeframe.M5, t0 + 2 * m5, 1.0d);
            check(agg.Count == 0, "W6_R2_W4_OHLC_INCONSISTENT_BARS_REJECTED_FAIL_CLOSED");
        }

        // W5 (R1-m3): Conflicting duplicates at the same OpenTimeUtcMs must be order-invariant & fail-closed;
        // exact benign duplicates must remain order-invariant and emit 1 bar.
        {
            var barA = new CausalOhlcvBar(t0, t0 + m5, 100m, 101m, 99m, 100.5m, 10m);
            var barB = new CausalOhlcvBar(t0, t0 + m5, 100m, 106m, 99m, 105.5m, 10m);
            var ab = CausalMultiTimeframeAggregator.Aggregate(new[] { barA, barB }, CausalTimeframe.M5, CausalTimeframe.M5, t0 + m5, 1.0d);
            var ba = CausalMultiTimeframeAggregator.Aggregate(new[] { barB, barA }, CausalTimeframe.M5, CausalTimeframe.M5, t0 + m5, 1.0d);
            check(ab.Count == 0 && ba.Count == 0 && ab.SequenceEqual(ba),
                "W6_R2_W5_CONFLICTING_DUPLICATES_ORDER_INVARIANT_FAIL_CLOSED");

            var exactDup = CausalMultiTimeframeAggregator.Aggregate(new[] { barA, barA }, CausalTimeframe.M5, CausalTimeframe.M5, t0 + m5, 1.0d);
            check(exactDup.Count == 1 && exactDup[0] == barA,
                "W6_R2_W5_EXACT_DUPLICATES_COLLAPSE_DETERMINISTICALLY");
        }

        // W8 (R1-M3): Invalid MultiFamilySignalConfig (negative lookbacks, inverted windows, NaN thresholds)
        // must fail closed with empty results and NEVER throw ArgumentOutOfRangeException.
        {
            var series = BuildTrendSeries(t0, hour, 40, +1);
            var decMs = t0 + 40 * hour;
            var invalidConfigs = new[]
            {
                new MultiFamilySignalConfig { MhTsrFastLookback = -5 },
                new MultiFamilySignalConfig { MhTsrFastLookback = 16, MhTsrSlowLookback = 16 },
                new MultiFamilySignalConfig { MhTsrVolLookback = 1 },
                new MultiFamilySignalConfig { MeanRevLookback = 0 },
                new MultiFamilySignalConfig { BreakoutShortAtrBars = 12, BreakoutLongAtrBars = 6 },
                new MultiFamilySignalConfig { BreakoutChannelBars = 1 },
                new MultiFamilySignalConfig { MhTsrHorizonBars = 0 },
                new MultiFamilySignalConfig { MinStopDistanceFraction = 0.20d, MaxStopDistanceFraction = 0.10d },
                new MultiFamilySignalConfig { MinNetEdgeBps = double.NaN },
                new MultiFamilySignalConfig { MinCoverageFraction = 0d },
            };

            var threw = false;
            var allEmpty = true;
            foreach (var badCfg in invalidConfigs)
            {
                try
                {
                    if (MultiFamilyCausalSignalEngine.IsValidConfig(badCfg)) allEmpty = false;
                    var sRes = MultiFamilyCausalSignalEngine.EvaluateSeries("EURUSD", CausalTimeframe.H1, series, decMs, 2d, null, badCfg);
                    var uRes = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
                        new[] { new MultiFamilySymbolSeries("EURUSD", "fx", CausalTimeframe.H1, series, 2d) }, decMs, badCfg);
                    if (sRes.Count != 0 || uRes.Candidates.Count != 0 || uRes.TotalRawSignals != 0) allEmpty = false;
                }
                catch
                {
                    threw = true;
                }
            }
            check(!threw && allEmpty, "W6_R2_W8_INVALID_MULTIFAMILY_CONFIG_FAIL_CLOSED_NO_EXCEPTION");
        }

        // W12 (R1-M2): Position with legitimate PARTIAL_ACTIVE_REDUCE at t1 followed by full terminal close
        // (ACTIVE_SIGNAL_REVERSAL) at t2 must consolidate to exactly 1 HARD21-eligible CompleteRoundTrip,
        // while partial-only or partial+END_OF_WINDOW remain strictly excluded.
        {
            var trades = new List<CleanSlateFitnessTradePoint>();
            for (var i = 0; i < 20; i++)
            {
                trades.Add(new CleanSlateFitnessTradePoint(
                    CloseTimeUtcMs: t0 + (i + 1) * hour,
                    NetProfitEur: 1.50m,
                    Symbol: "EURUSD",
                    PositionId: $"W12-DIRECT-{i}",
                    IsCompleteRoundTrip: true,
                    IsLegitimatelyFunded: true,
                    IsPartialReduction: false,
                    IsSignalOnly: false,
                    ExitReason: "HORIZON"));
            }
            // 21st position: legitimate PARTIAL_ACTIVE_REDUCE at t=25h, then full ACTIVE_SIGNAL_REVERSAL at t=30h.
            trades.Add(new CleanSlateFitnessTradePoint(
                CloseTimeUtcMs: t0 + 25 * hour,
                NetProfitEur: 0.60m,
                Symbol: "EURUSD",
                PositionId: "W12-PARTIAL-THEN-FULL",
                IsCompleteRoundTrip: false,
                IsLegitimatelyFunded: true,
                IsPartialReduction: true,
                IsSignalOnly: false,
                ExitReason: CleanSlateActivePositionManager.ExitReasonPartialActiveReduce));
            trades.Add(new CleanSlateFitnessTradePoint(
                CloseTimeUtcMs: t0 + 30 * hour,
                NetProfitEur: 0.90m,
                Symbol: "EURUSD",
                PositionId: "W12-PARTIAL-THEN-FULL",
                IsCompleteRoundTrip: true,
                IsLegitimatelyFunded: true,
                IsPartialReduction: false,
                IsSignalOnly: false,
                ExitReason: CleanSlateActivePositionManager.ExitReasonSignalReversal));

            var week = new[] { new CleanSlateEligibleWeek("2025-W02", t0, t0 + 7 * 24 * hour, true) };
            var receipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 31.50m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.04m,
                TotalTrades: 21,
                WinningTrades: 21,
                LosingTrades: 0,
                ProfitFactor: 10d,
                ClosedTrades: trades,
                SystemWeeks: week));

            check(receipt.CompleteRoundTrips == 21 && receipt.SearchEligible && receipt.Rejections.Length == 0,
                "W6_R2_W12_PARTIAL_THEN_FULL_CLOSE_CONSOLIDATES_TO_1_HARD21_ROUND_TRIP");

            // Negative control: PARTIAL_ACTIVE_REDUCE followed by synthetic END_OF_WINDOW must stay excluded (20 < 21).
            var syntheticTrades = trades.Take(20).ToList();
            syntheticTrades.Add(new CleanSlateFitnessTradePoint(
                CloseTimeUtcMs: t0 + 25 * hour, NetProfitEur: 0.60m, Symbol: "EURUSD",
                PositionId: "W12-PARTIAL-THEN-EOW", IsCompleteRoundTrip: false, IsLegitimatelyFunded: true,
                IsPartialReduction: true, IsSignalOnly: false,
                ExitReason: CleanSlateActivePositionManager.ExitReasonPartialActiveReduce));
            syntheticTrades.Add(new CleanSlateFitnessTradePoint(
                CloseTimeUtcMs: t0 + 30 * hour, NetProfitEur: 0.90m, Symbol: "EURUSD",
                PositionId: "W12-PARTIAL-THEN-EOW", IsCompleteRoundTrip: false, IsLegitimatelyFunded: true,
                IsPartialReduction: false, IsSignalOnly: false, ExitReason: "END_OF_WINDOW"));

            var synReceipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 31.50m, InitialEquityEur: 300m, MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.04m, TotalTrades: 20, WinningTrades: 20, LosingTrades: 0,
                ProfitFactor: 10d, ClosedTrades: syntheticTrades, SystemWeeks: week));

            check(synReceipt.CompleteRoundTrips == 20 && !synReceipt.SearchEligible &&
                  synReceipt.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
                "W6_R2_W12_PARTIAL_THEN_END_OF_WINDOW_REMAINS_EXCLUDED");
        }

        // W14 (R1-M1c): Candidate shadowing — ineligible C1 (high EUR adv, bps <= MinOpportunityAdvantageBps)
        // must NOT shadow valid C2 (XAUUSD passing both EUR & bps thresholds).
        {
            var pos = MakeBasePosition() with
            {
                ExpectedResidualEdgeEur = 1.00m,
                CurrentExpectedResidualEdgeBps = 10d,
                CloseCostEur = 0.10m,
                CloseCostBps = 2d,
                MarginUsedEur = 60m,
                RiskBudgetUsedEur = 15m,
            };
            var c1IneligibleBps = new CompetingCandidateSnapshot(
                Symbol: "GBPUSD", FamilyId: MultiFamilyCausalSignalEngine.FamilyMhTsr, Timeframe: "H1", Direction: 1,
                ExpectedNetEdgeBps: 16d, // advBps = 16 - 10 - 2 - 2 = 2 <= 5 (ineligible!)
                ExpectedNetEdgeEur: 12.00m, // advEur = 12 - 1 - 0.50 = +10.50 (higher EUR than C2!)
                RequiredMarginEur: 50m, RequiredRiskBudgetEur: 10m,
                RotationRoundTripCostEur: 0.40m, EntryCostBps: 2d);
            var c2Valid = new CompetingCandidateSnapshot(
                Symbol: "XAUUSD", FamilyId: MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, Timeframe: "H1", Direction: 1,
                ExpectedNetEdgeBps: 45d, // advBps = 45 - 10 - 2 - 3 = 30 > 5 (valid!)
                ExpectedNetEdgeEur: 8.80m, // advEur = 8.80 - 1 - 0.35 = +7.45 > 0.10 (valid!)
                RequiredMarginEur: 50m, RequiredRiskBudgetEur: 10m,
                RotationRoundTripCostEur: 0.25m, EntryCostBps: 3d);

            var dec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                pos, new[] { c1IneligibleBps, c2Valid }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m));

            check(dec.InputValid && dec.Action == ActivePositionAction.Close &&
                  dec.ExitReason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation &&
                  dec.RotatedToSymbol == "XAUUSD",
                "W6_R2_W14_NO_CANDIDATE_SHADOWING_SELECTS_VALID_XAUUSD");
        }

        // W15 (R1-M1a): Same (Symbol, Direction) candidate must NEVER trigger self-rotation / churn.
        {
            var pos = MakeBasePosition() with { Symbol = "EURUSD", Side = 1, MarginUsedEur = 60m, RiskBudgetUsedEur = 15m };
            var sameSymSameDir = new CompetingCandidateSnapshot(
                Symbol: "eurusd", FamilyId: MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, Timeframe: "M30", Direction: 1,
                ExpectedNetEdgeBps: 80d, ExpectedNetEdgeEur: 15.00m,
                RequiredMarginEur: 50m, RequiredRiskBudgetEur: 10m,
                RotationRoundTripCostEur: 0.20m, EntryCostBps: 2d);

            var dec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                pos, new[] { sameSymSameDir }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m));

            check(dec.InputValid && dec.Action == ActivePositionAction.Hold && dec.RotatedToSymbol is null,
                "W6_R2_W15_NO_SELF_ROTATION_ON_SAME_SYMBOL_AND_DIRECTION");
        }

        // W16 (R1-M1b): CloseCostEur must be subtracted from unlocked margin and risk budget headroom.
        {
            var pos = MakeBasePosition() with
            {
                ExpectedResidualEdgeEur = 3.00m,
                MarginUsedEur = 50m,
                RiskBudgetUsedEur = 10m,
                CloseCostEur = 2m,
            };
            var candNeeds10Risk = new CompetingCandidateSnapshot(
                Symbol: "XAUUSD", FamilyId: MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, Timeframe: "H1", Direction: 1,
                ExpectedNetEdgeBps: 60d, ExpectedNetEdgeEur: 10.00m,
                RequiredMarginEur: 40m,
                RequiredRiskBudgetEur: 10m, // unlockedRisk = 0 + 10 - 2 = 8 < 10 -> MUST NOT ROTATE!
                RotationRoundTripCostEur: 0.20m, EntryCostBps: 2d);

            var decBlocked = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                pos, new[] { candNeeds10Risk }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m));
            var decAllowed = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                pos, new[] { candNeeds10Risk with { RequiredRiskBudgetEur = 8m } }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m));

            check(decBlocked.InputValid && decBlocked.Action == ActivePositionAction.Hold &&
                  decAllowed.InputValid && decAllowed.Action == ActivePositionAction.Close &&
                  decAllowed.ExitReason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation,
                "W6_R2_W16_CLOSE_COST_SUBTRACTED_FROM_UNLOCKED_RISK_AND_MARGIN");
        }

        // W17 (R1-m1): CurrentVolume < MinVolume must be rejected fail-closed with InputValid == false.
        {
            var subMinPos = MakeBasePosition() with { CurrentVolume = 500m, MinVolume = 1000m };
            var dec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(subMinPos));
            check(!dec.InputValid && dec.Action == ActivePositionAction.Hold &&
                  dec.ReasonCode.Contains("CURRENT_VOLUME_BELOW_MIN_VOLUME", StringComparison.Ordinal),
                "W6_R2_W17_SUB_MIN_VOLUME_FAIL_CLOSED_INPUT_INVALID");
        }
    }
}
