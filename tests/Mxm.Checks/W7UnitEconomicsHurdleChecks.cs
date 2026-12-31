// MXM Val 7 — XIX-A Unit-Economics Hurdle, Anti-Churn Active Position Management, and Fail-Closed Regression Checks.
// Synthetic unit checks only; NOT an economic demonstration.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

public static class W7UnitEconomicsHurdleChecks
{
    public static void Run(Action<bool, string> check)
    {
        RunUnitEconomicsHurdleChecks(check);
        RunMultiFamilyCostDisciplineChecks(check);
        RunActivePositionAntiChurnChecks(check);
    }

    private static void RunUnitEconomicsHurdleChecks(Action<bool, string> check)
    {
        const long tDec = 1_736_121_600_000L;
        var defaultCfg = new MultiFamilySignalConfig();

        // 1. Sub-economic signal: positive net edge (+6 bps) but gross (18 bps) < 2.25 * 12 + 1.5 = 28.5 bps -> REJECT.
        var subEconomic = new MultiFamilySignalCandidate(
            Symbol: "ETHUSD", FamilyId: MultiFamilyCausalSignalEngine.FamilyMhTsr, Timeframe: CausalTimeframe.M15,
            Direction: 1, RawStrength: 0.9d, ExpectedGrossEdgeBps: 18.0d, EstimatedCostBps: 12.0d, ExpectedNetEdgeBps: 6.0d,
            EstimatedVolatilityBps: 22.0d, SuggestedStopDistanceFraction: 0.01d, SuggestedHorizonBars: 6, SuggestedHorizonHours: 2,
            Confidence: 0.40d, DecisionTimeUtcMs: tDec);
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(subEconomic, defaultCfg),
            "W7_XIXA_REJECTS_POSITIVE_NET_BELOW_FRICTION_MULTIPLE");

        // 2. Boundary just below and just above requiredGrossBps = 2.25 * 12 + 1.5 = 28.5 bps.
        var justBelow = subEconomic with { ExpectedGrossEdgeBps = 28.49d, ExpectedNetEdgeBps = 16.49d };
        var justAbove = subEconomic with { ExpectedGrossEdgeBps = 28.51d, ExpectedNetEdgeBps = 16.51d };
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(justBelow, defaultCfg) &&
              MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(justAbove, defaultCfg),
            "W7_XIXA_EXACT_BOUNDARY_2_25X_PLUS_UNCERTAINTY");

        // 3. Tiny-spread instrument: even with 0.2 bps friction, gross < MinNetEdgeBps + cost (or < UncertaintyHaircut) is rejected.
        var tinyNoise = subEconomic with { ExpectedGrossEdgeBps = 1.8d, EstimatedCostBps = 0.2d, ExpectedNetEdgeBps = 1.6d };
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(tinyNoise, defaultCfg),
            "W7_XIXA_REJECTS_TINY_NOISE_BELOW_MIN_NET_EDGE");

        // 4. Small-volume high-minimum-commission scenario (e.g. min commission per side => 40 bps round-trip cost).
        var minCommCrushed = subEconomic with { Symbol = "EQ_MIN_COMM", ExpectedGrossEdgeBps = 55.0d, EstimatedCostBps = 40.0d, ExpectedNetEdgeBps = 15.0d };
        var minCommStrong = subEconomic with { Symbol = "EQ_MIN_COMM", ExpectedGrossEdgeBps = 95.0d, EstimatedCostBps = 40.0d, ExpectedNetEdgeBps = 55.0d };
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(minCommCrushed, defaultCfg) &&
              MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(minCommStrong, defaultCfg),
            "W7_XIXA_HIGH_MIN_COMMISSION_HURDLE_ENFORCED");

        // 5. Fail-closed on NaN/Inf/negative cost or invalid Val 7 config parameters.
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(subEconomic with { ExpectedGrossEdgeBps = double.NaN }, defaultCfg) &&
              !MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(subEconomic with { EstimatedCostBps = -1.0d }, defaultCfg) &&
              !MultiFamilyCausalSignalEngine.IsValidConfig(new MultiFamilySignalConfig { MinGrossToFrictionMultiple = 0.99d }) &&
              !MultiFamilyCausalSignalEngine.IsValidConfig(new MultiFamilySignalConfig { UncertaintyHaircutBps = -0.1d }) &&
              !MultiFamilyCausalSignalEngine.IsValidConfig(new MultiFamilySignalConfig { MhTsrGrossEdgeScale = 0d }) &&
              !MultiFamilyCausalSignalEngine.IsValidConfig(new MultiFamilySignalConfig { MeanRevGrossEdgeScale = -0.1d }) &&
              !MultiFamilyCausalSignalEngine.IsValidConfig(new MultiFamilySignalConfig { BreakoutGrossEdgeBaseScale = double.NaN }) &&
              !MultiFamilyCausalSignalEngine.IsValidConfig(new MultiFamilySignalConfig { BreakoutGrossEdgeMagScale = -0.05d }),
            "W7_XIXA_CONFIG_AND_INPUT_VALIDATION_FAIL_CLOSED");
    }

    private static void RunMultiFamilyCostDisciplineChecks(Action<bool, string> check)
    {
        const long t0 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z
        const long h1Ms = 3_600_000L;

        // Build a calm trending H1 series with ~20 bps/bar drift + small noise.
        var bars = new List<CausalOhlcvBar>();
        var px = 100m;
        for (var i = 0; i < 48; i++)
        {
            var open = px;
            var drift = 0.0020m + ((i % 3 == 0) ? 0.0005m : -0.0002m);
            var close = open * (1m + drift);
            var high = Math.Max(open, close) * 1.0006m;
            var low = Math.Min(open, close) * 0.9994m;
            bars.Add(new CausalOhlcvBar(t0 + i * h1Ms, t0 + (i + 1) * h1Ms, open, high, low, close, 100m));
            px = close;
        }
        var decisionMs = t0 + 40 * h1Ms;
        var cfg = new MultiFamilySignalConfig { Timeframes = new[] { CausalTimeframe.H1 } };

        // Low friction (1.0 bps) admits; high friction (40.0 bps) rejects fail-closed via XIX-A hurdle.
        var resLowCost = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
            new[] { new MultiFamilySymbolSeries("SYM_CALM", "fx", CausalTimeframe.H1, bars, 1.0d) }, decisionMs, cfg);
        var resHighCost = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
            new[] { new MultiFamilySymbolSeries("SYM_CALM", "fx", CausalTimeframe.H1, bars, 40.0d) }, decisionMs, cfg);

        check(resLowCost.TotalRawSignals > 0 &&
              resLowCost.AdmittedNetPositiveSignals > 0 &&
              resHighCost.TotalRawSignals == resLowCost.TotalRawSignals &&
              resHighCost.AdmittedNetPositiveSignals == 0 &&
              resHighCost.RejectedCostFilteredSignals == resHighCost.TotalRawSignals,
            "W7_MULTIFAMILY_HIGH_FRICTION_REJECTED_BY_XIXA_HURDLE");

        // Anti-lookahead & determinism: corrupting future bars 1000x produces bit-identical results.
        var futureCorrupted = bars.Select(b => b.CloseTimeUtcMs > decisionMs
            ? new CausalOhlcvBar(b.OpenTimeUtcMs, b.CloseTimeUtcMs, b.Open * 1000m, b.High * 1000m, b.Low * 1000m, b.Close * 1000m, b.Volume * 1000m)
            : b).ToList();
        var resCorrupt = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
            new[] { new MultiFamilySymbolSeries("SYM_CALM", "fx", CausalTimeframe.H1, futureCorrupted, 1.0d) }, decisionMs, cfg);
        check(resLowCost.Candidates.SequenceEqual(resCorrupt.Candidates),
            "W7_MULTIFAMILY_ANTI_LOOKAHEAD_AND_DETERMINISM");
    }

    private static void RunActivePositionAntiChurnChecks(Action<bool, string> check)
    {
        static OpenPositionSnapshot MakePos(
            int holdingBars = 3,
            int curSigDir = 1,
            double sigConf = 0.50d,
            decimal residualEdgeEur = 0.50m,
            decimal closeCostEur = 0.10m) =>
            new(
                PositionId: "P-W7-1",
                Symbol: "EURUSD",
                Side: 1,
                CurrentVolume: 2000m,
                MinVolume: 1000m,
                VolumeStep: 1000m,
                EntryPrice: 1.1000m,
                CurrentPrice: 1.1010m,
                UnrealizedNetEur: 0.10m,
                RealizedSoFarEur: 0m,
                CurrentExpectedResidualEdgeBps: 5d,
                ExpectedResidualEdgeEur: residualEdgeEur,
                CurrentSignalDirection: curSigDir,
                SignalConfidence: sigConf,
                CloseCostBps: 2d,
                CloseCostEur: closeCostEur,
                CurrentVolatilityBps: 40d,
                EntryVolatilityBps: 40d,
                MarginUsedEur: 60m,
                RiskBudgetUsedEur: 15m,
                HoldingBars: holdingBars,
                BestUnrealizedNetEur: 0.10m,
                InitialExpectedEdgeEur: 0.80m);

        var antiChurnCfg = new ActivePositionManagementConfig
        {
            SignalReversalMinConfidence = 0.55d,
            StrongReversalOverrideConfidence = 0.80d,
            MinHoldingBarsBeforeEdgeClose = 2,
            RequireNegativeResidualForEdgeClose = true,
            DegradationCloseThresholdEur = 0m,
            DegradationCloseFrictionMultiple = 1.50m,
            MinOpportunityAdvantageEur = 0.15m,
            MinOpportunityAdvantageBps = 8.0d,
            MinOpportunityFrictionMultiple = 2.00m,
        };

        // 1. Weak opposite signal (confidence 0.25 < 0.55) with negative residual (-0.05) must HOLD, not churn-close!
        var weakRev = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 4, curSigDir: -1, sigConf: 0.25d, residualEdgeEur: -0.05m, closeCostEur: 0.10m),
            Config: antiChurnCfg));
        check(weakRev.InputValid && weakRev.Action == ActivePositionAction.Hold,
            "W7_APM_WEAK_REVERSAL_DOES_NOT_CHURN_CLOSE");

        // 2. Holding-bar hysteresis: moderate reversal (0.60) on bar 1 (< 2) holds, while strong reversal (0.85 >= 0.80) closes!
        var earlyModRev = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 1, curSigDir: -1, sigConf: 0.60d, residualEdgeEur: -0.05m, closeCostEur: 0.10m),
            Config: antiChurnCfg));
        var earlyStrongRev = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 1, curSigDir: -1, sigConf: 0.85d, residualEdgeEur: -0.05m, closeCostEur: 0.10m),
            Config: antiChurnCfg));
        check(earlyModRev.InputValid && earlyModRev.Action == ActivePositionAction.Hold &&
              earlyStrongRev.InputValid && earlyStrongRev.Action == ActivePositionAction.Close &&
              earlyStrongRev.ExitReason == CleanSlateActivePositionManager.ExitReasonSignalReversal,
            "W7_APM_HOLDING_HYSTERESIS_AND_STRONG_REVERSAL_OVERRIDE");

        // 3. RequireNegativeResidualForEdgeClose + DegradationCloseFrictionMultiple = 1.50:
        //    residual = 0.00 or -0.10 (>= -0.15) -> HOLD (never pay close cost to exit zero edge);
        //    residual = -0.20 (< -0.15) -> CLOSE_EDGE_DEGRADATION.
        var zeroResidual = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 3, curSigDir: 1, sigConf: 0.10d, residualEdgeEur: 0m, closeCostEur: 0.10m),
            Config: antiChurnCfg));
        var severeDeg = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 3, curSigDir: 1, sigConf: 0.10d, residualEdgeEur: -0.20m, closeCostEur: 0.10m),
            Config: antiChurnCfg));
        check(zeroResidual.InputValid && zeroResidual.Action == ActivePositionAction.Hold &&
              severeDeg.InputValid && severeDeg.Action == ActivePositionAction.Close &&
              severeDeg.ExitReason == CleanSlateActivePositionManager.ExitReasonEdgeDegradation,
            "W7_APM_ZERO_RESIDUAL_HOLDS_SEVERE_DEGRADATION_CLOSES");

        // 4. Opportunity rotation requires advantageEur >= 2.0 * totalRotationCostEur.
        //    pos.CloseCostEur = 0.10, cand.RotationRoundTripCostEur = 0.30 => totalRotationCost = 0.40, minAdvantage = 0.80.
        var candBelow2x = new CompetingCandidateSnapshot(
            Symbol: "XAUUSD", FamilyId: MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, Timeframe: "H1", Direction: 1,
            ExpectedNetEdgeBps: 35d, ExpectedNetEdgeEur: 1.35m, // Wave 1A (E329): advEur = 1.35 - 0.50 - 0.10 = 0.75 < 0.80 -> HOLD
            RequiredMarginEur: 50m, RequiredRiskBudgetEur: 10m, RotationRoundTripCostEur: 0.30m, EntryCostBps: 3d);
        var candAbove2x = candBelow2x with { ExpectedNetEdgeEur = 1.45m }; // advEur = 0.85 >= 0.80 -> ROTATE

        var rotBlocked = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 3), new[] { candBelow2x }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m, Config: antiChurnCfg));
        var rotAllowed = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(holdingBars: 3), new[] { candAbove2x }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m, Config: antiChurnCfg));
        check(rotBlocked.InputValid && rotBlocked.Action == ActivePositionAction.Hold &&
              rotAllowed.InputValid && rotAllowed.Action == ActivePositionAction.Close &&
              rotAllowed.ExitReason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation &&
              rotAllowed.RotatedToSymbol == "XAUUSD",
            "W7_APM_OPPORTUNITY_ROTATION_REQUIRES_2X_FRICTION_COVERAGE");

        // 5. Fail-closed validation on invalid Val 7 APM config values.
        var badApm1 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(), Config: new ActivePositionManagementConfig { SignalReversalMinConfidence = 0.70d, StrongReversalOverrideConfidence = 0.50d }));
        var badApm2 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(), Config: new ActivePositionManagementConfig { MinHoldingBarsBeforeEdgeClose = -1 }));
        var badApm3 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(), Config: new ActivePositionManagementConfig { MinOpportunityFrictionMultiple = -0.5m }));
        var badApm4 = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            MakePos(), Config: new ActivePositionManagementConfig { DegradationCloseFrictionMultiple = -1m }));
        check(!badApm1.InputValid && !badApm2.InputValid && !badApm3.InputValid && !badApm4.InputValid,
            "W7_APM_INVALID_VAL7_CONFIG_FAIL_CLOSED");
    }
}
