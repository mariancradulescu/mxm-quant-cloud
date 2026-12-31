// MXM Val 6 SEM-M1 — Deterministic, stateless Active Position Manager (HOLD / REDUCE / CLOSE).
//
// Design contract:
//  * Pure C# .NET 10 computation: zero LocalStorage, zero I/O, zero DateTime.Now/UtcNow,
//    zero Random, zero hidden mutable state between calls.
//  * Evaluates each open position on every bar for:
//      1. Active CLOSE on signal reversal or severe residual edge degradation (< 0 after close cost).
//      2. Active CLOSE / rotation on opportunity cost ONLY when a superior competing candidate
//         cannot be funded from free margin/risk, freeing this position unlocks it, AND the
//         net advantage strictly covers total rotation cost + configured minimum buffer.
//      3. Partial REDUCE on volatility expansion or edge capture, strictly honoring MinVolume
//         and VolumeStep without leaving dust < MinVolume, and ALWAYS marking
//         IsPartialReduction = true + ExitReason = "PARTIAL_ACTIVE_REDUCE" so HARD21 never
//         counts partial reductions as complete round trips.
//      4. Default HOLD with full transparent telemetry (residual edge, opportunity cost, vol ratio).
//  * Fail-closed on any NaN/Infinity/invalid volume or negative cost input.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public enum ActivePositionAction
{
    Hold = 0,
    Reduce = 1,
    Close = 2,
}

public sealed record OpenPositionSnapshot(
    string PositionId,
    string Symbol,
    int Side,
    decimal CurrentVolume,
    decimal MinVolume,
    decimal VolumeStep,
    decimal EntryPrice,
    decimal CurrentPrice,
    decimal UnrealizedNetEur,
    decimal RealizedSoFarEur,
    double CurrentExpectedResidualEdgeBps,
    decimal ExpectedResidualEdgeEur,
    int CurrentSignalDirection,
    double SignalConfidence,
    double CloseCostBps,
    decimal CloseCostEur,
    double CurrentVolatilityBps,
    double EntryVolatilityBps,
    decimal MarginUsedEur,
    decimal RiskBudgetUsedEur,
    int HoldingBars,
    decimal BestUnrealizedNetEur,
    decimal InitialExpectedEdgeEur = 0m);

/// <summary>
/// Rotation candidate priced at its minimum lot. Contract (Wave 1A, E329): ExpectedNetEdgeEur / ExpectedNetEdgeBps are
/// already NET of the candidate's complete round trip; RotationRoundTripCostEur is that same round-trip cost, used ONLY
/// for the anti-churn friction hurdle; EntryCostBps is descriptive (never deducted again); RequiredRiskBudgetEur is the
/// effective Core WCL (NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur) at the minimum lot.
/// </summary>
public sealed record CompetingCandidateSnapshot(
    string Symbol,
    string FamilyId,
    string Timeframe,
    int Direction,
    double ExpectedNetEdgeBps,
    decimal ExpectedNetEdgeEur,
    decimal RequiredMarginEur,
    decimal RequiredRiskBudgetEur,
    decimal RotationRoundTripCostEur,
    double EntryCostBps = 0d);

public sealed record ActivePositionManagementConfig
{
    public double SignalReversalMinConfidence { get; init; } = 0.45d;
    public double StrongReversalOverrideConfidence { get; init; } = 0.75d;
    public int MinHoldingBarsBeforeEdgeClose { get; init; } = 0;
    public int MinHoldingBarsBeforeRotation { get; init; } = 3;
    public bool RequireNegativeResidualForEdgeClose { get; init; } = false;
    public decimal DegradationCloseThresholdEur { get; init; } = 0m;
    public decimal DegradationCloseFrictionMultiple { get; init; } = 0m;
    public decimal MinOpportunityAdvantageEur { get; init; } = 0.10m;
    public double MinOpportunityAdvantageBps { get; init; } = 5.0d;
    public decimal MinOpportunityFrictionMultiple { get; init; } = 2.00m;
    public double VolatilityExpansionRatio { get; init; } = 1.50d;
    public double EmergencyVolatilityRatio { get; init; } = 3.00d;
    public double EdgeCaptureReduceThreshold { get; init; } = 0.65d;
    public decimal MinUnrealizedProfitForEdgeCaptureEur { get; init; } = 0.25m;
    public decimal VolatilityReduceFraction { get; init; } = 0.50m;
    public decimal EdgeCaptureReduceFraction { get; init; } = 0.50m;
    public bool EscalateDustReduceToClose { get; init; } = false;
}

public sealed record ActivePositionManagementRequest(
    OpenPositionSnapshot Position,
    IReadOnlyList<CompetingCandidateSnapshot>? CompetingCandidates = null,
    decimal FreeMarginEur = 0m,
    decimal FreeRiskBudgetEur = 0m,
    ActivePositionManagementConfig? Config = null);

public sealed record ActivePositionDecision(
    ActivePositionAction Action,
    string ExitReason,
    string ReasonCode,
    bool IsPartialReduction,
    decimal CloseVolume,
    decimal RemainingVolume,
    decimal ResidualNetEdgeAfterCloseCostEur,
    decimal BestOpportunityAdvantageEur,
    string? RotatedToSymbol,
    string? RotatedToFamilyId,
    string? RotatedToTimeframe,
    double VolatilityRatio,
    double CapturedEdgeFraction,
    bool InputValid);

public static class CleanSlateActivePositionManager
{
    public const string ExitReasonHold = "HOLD";
    public const string ExitReasonSignalReversal = "ACTIVE_SIGNAL_REVERSAL";
    public const string ExitReasonEdgeDegradation = "ACTIVE_EDGE_DEGRADATION";
    public const string ExitReasonOpportunityRotation = "ACTIVE_OPPORTUNITY_ROTATION";
    public const string ExitReasonPartialActiveReduce = "PARTIAL_ACTIVE_REDUCE";
    public const string ExitReasonEmergencyVolatilityClose = "ACTIVE_EMERGENCY_VOLATILITY_CLOSE";
    public const string ExitReasonDustReduceEscalatedClose = "ACTIVE_DUST_REDUCE_ESCALATED_CLOSE";
    public const string ExitReasonInvalidInputFailClosed = "INVALID_INPUT_FAIL_CLOSED";

    public static ActivePositionDecision Evaluate(ActivePositionManagementRequest? request)
    {
        if (request is null || request.Position is null)
            return FailClosed("NULL_REQUEST_OR_POSITION", 0m);

        var pos = request.Position;
        var cfg = request.Config ?? new ActivePositionManagementConfig();

        var validationError = ValidateInputs(request, pos, cfg);
        if (validationError is not null)
            return FailClosed(validationError, pos.CurrentVolume > 0m ? pos.CurrentVolume : 0m);

        var residualAfterCloseCostEur = pos.ExpectedResidualEdgeEur - pos.CloseCostEur;
        var volRatio = pos.EntryVolatilityBps > 0d && pos.CurrentVolatilityBps > 0d
            ? pos.CurrentVolatilityBps / pos.EntryVolatilityBps
            : 1.0d;
        var capturedEdgeFraction = ComputeCapturedEdgeFraction(pos);

        // Priority 1a: Active CLOSE on signal reversal against the open position (anti-churn: requires confidence >= threshold
        // AND holding-bar hysteresis unless strong reversal override triggers).
        var reversalConfidenceMet = pos.SignalConfidence >= cfg.SignalReversalMinConfidence;
        var holdingGateMetForReversal = pos.HoldingBars >= cfg.MinHoldingBarsBeforeEdgeClose ||
                                        pos.SignalConfidence >= cfg.StrongReversalOverrideConfidence;
        if (pos.CurrentSignalDirection != 0 &&
            pos.CurrentSignalDirection == -pos.Side &&
            reversalConfidenceMet &&
            holdingGateMetForReversal)
        {
            return new ActivePositionDecision(
                Action: ActivePositionAction.Close,
                ExitReason: ExitReasonSignalReversal,
                ReasonCode: "CLOSE_SIGNAL_REVERSAL",
                IsPartialReduction: false,
                CloseVolume: pos.CurrentVolume,
                RemainingVolume: 0m,
                ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                BestOpportunityAdvantageEur: 0m,
                RotatedToSymbol: null,
                RotatedToFamilyId: null,
                RotatedToTimeframe: null,
                VolatilityRatio: volRatio,
                CapturedEdgeFraction: capturedEdgeFraction,
                InputValid: true);
        }

        // Priority 1b: Active CLOSE on severe residual edge degradation (with holding-bar & friction hysteresis).
        var holdingGateMetForDegradation = pos.HoldingBars >= cfg.MinHoldingBarsBeforeEdgeClose;
        var degradationThresholdEur = cfg.DegradationCloseThresholdEur + cfg.DegradationCloseFrictionMultiple * pos.CloseCostEur;
        var degradationTriggered = cfg.RequireNegativeResidualForEdgeClose
            ? pos.ExpectedResidualEdgeEur < -degradationThresholdEur
            : residualAfterCloseCostEur < -degradationThresholdEur;
        if (holdingGateMetForDegradation && degradationTriggered)
        {
            return new ActivePositionDecision(
                Action: ActivePositionAction.Close,
                ExitReason: ExitReasonEdgeDegradation,
                ReasonCode: "CLOSE_EDGE_DEGRADATION",
                IsPartialReduction: false,
                CloseVolume: pos.CurrentVolume,
                RemainingVolume: 0m,
                ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                BestOpportunityAdvantageEur: 0m,
                RotatedToSymbol: null,
                RotatedToFamilyId: null,
                RotatedToTimeframe: null,
                VolatilityRatio: volRatio,
                CapturedEdgeFraction: capturedEdgeFraction,
                InputValid: true);
        }

        // Priority 2: Opportunity-cost evaluation against competing candidates requiring capital rotation.
        // R1-M1 (W14, W15, W16):
        //   (a) Never self-rotate into a candidate on the same (Symbol, Direction).
        //   (b) Subtract realized pos.CloseCostEur from unlocked margin & risk headroom.
        //   (c) Filter strictly eligible candidates (passing both EUR & bps advantage thresholds)
        //       BEFORE selecting the optimal rotation target so an ineligible candidate cannot shadow a valid one.
        CompetingCandidateSnapshot? bestEligibleCand = null;
        var bestEligibleAdvantageEur = 0m;
        var bestObservedAdvantageEur = 0m;
        var foundConstrainedCandidate = false;

        if (pos.HoldingBars >= cfg.MinHoldingBarsBeforeRotation &&
            request.CompetingCandidates is not null && request.CompetingCandidates.Count > 0)
        {
            for (var i = 0; i < request.CompetingCandidates.Count; i++)
            {
                var cand = request.CompetingCandidates[i];
                if (cand is null || !IsValidCandidate(cand))
                    continue;

                // R1-M1a (W15): Prevent self-rotation / churn on the same symbol and same direction.
                if (string.Equals(cand.Symbol, pos.Symbol, StringComparison.OrdinalIgnoreCase) &&
                    cand.Direction == pos.Side)
                    continue;

                // Only evaluate rotation if free resources CANNOT already fund the candidate.
                var needsMargin = cand.RequiredMarginEur > request.FreeMarginEur;
                var needsRisk = cand.RequiredRiskBudgetEur > request.FreeRiskBudgetEur;
                if (!needsMargin && !needsRisk)
                    continue;

                // R1-M1b (W16): Closing this position immediately realizes pos.CloseCostEur,
                // reducing post-close equity/margin and DD<30% risk headroom.
                var unlockedMargin = request.FreeMarginEur + pos.MarginUsedEur - pos.CloseCostEur;
                var unlockedRisk = request.FreeRiskBudgetEur + pos.RiskBudgetUsedEur - pos.CloseCostEur;
                if (unlockedMargin < cand.RequiredMarginEur || unlockedRisk < cand.RequiredRiskBudgetEur)
                    continue;

                // Wave 1A (E329): CompetingCandidateSnapshot.ExpectedNetEdgeEur / Bps are NET of the candidate's own round
                // trip (gross - spread - commissions - swap - slippage). Subtracting RotationRoundTripCostEur (EUR) or
                // EntryCostBps (bps) again was a double deduction, and EUR and bps disagreed. Advantage = candidate NET -
                // residual edge - the close cost realized now; the candidate cost enters ONLY the anti-churn friction hurdle.
                var totalRotationCostEur = pos.CloseCostEur + cand.RotationRoundTripCostEur;
                var advantageEur = cand.ExpectedNetEdgeEur - pos.ExpectedResidualEdgeEur - pos.CloseCostEur;
                var advantageBps = cand.ExpectedNetEdgeBps - pos.CurrentExpectedResidualEdgeBps - pos.CloseCostBps;
                if (!double.IsFinite(advantageBps))
                    continue;

                if (!foundConstrainedCandidate || advantageEur > bestObservedAdvantageEur)
                {
                    foundConstrainedCandidate = true;
                    bestObservedAdvantageEur = advantageEur;
                }

                // R1-M1c (W14) + Val 7 anti-churn: Candidate must satisfy EUR, bps, AND friction-multiple thresholds
                // so rotation net advantage comfortably covers at least MinOpportunityFrictionMultiple * totalRotationCostEur.
                var minFrictionAdvantageEur = cfg.MinOpportunityFrictionMultiple * totalRotationCostEur;
                if (advantageEur <= cfg.MinOpportunityAdvantageEur ||
                    advantageEur < minFrictionAdvantageEur ||
                    advantageBps <= cfg.MinOpportunityAdvantageBps)
                    continue;

                if (bestEligibleCand is null ||
                    advantageEur > bestEligibleAdvantageEur ||
                    (advantageEur == bestEligibleAdvantageEur && IsCanonicallyEarlier(cand, bestEligibleCand)))
                {
                    bestEligibleCand = cand;
                    bestEligibleAdvantageEur = advantageEur;
                }
            }
        }

        if (bestEligibleCand is not null)
        {
            return new ActivePositionDecision(
                Action: ActivePositionAction.Close,
                ExitReason: ExitReasonOpportunityRotation,
                ReasonCode: "CLOSE_OPPORTUNITY_ROTATION",
                IsPartialReduction: false,
                CloseVolume: pos.CurrentVolume,
                RemainingVolume: 0m,
                ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                BestOpportunityAdvantageEur: bestEligibleAdvantageEur,
                RotatedToSymbol: bestEligibleCand.Symbol,
                RotatedToFamilyId: bestEligibleCand.FamilyId,
                RotatedToTimeframe: bestEligibleCand.Timeframe,
                VolatilityRatio: volRatio,
                CapturedEdgeFraction: capturedEdgeFraction,
                InputValid: true);
        }

        // Priority 3: Partial REDUCE on volatility expansion or substantial edge capture.
        var volTriggered = volRatio >= cfg.VolatilityExpansionRatio;
        var edgeCaptureTriggered =
            pos.UnrealizedNetEur >= cfg.MinUnrealizedProfitForEdgeCaptureEur &&
            capturedEdgeFraction >= cfg.EdgeCaptureReduceThreshold;

        if (volTriggered || edgeCaptureTriggered)
        {
            var targetFraction = volTriggered && edgeCaptureTriggered
                ? Math.Max(cfg.VolatilityReduceFraction, cfg.EdgeCaptureReduceFraction)
                : (volTriggered ? cfg.VolatilityReduceFraction : cfg.EdgeCaptureReduceFraction);

            var rawReduce = pos.CurrentVolume * targetFraction;
            var quantizedReduce = QuantizeFloor(rawReduce, pos.VolumeStep);
            var remaining = pos.CurrentVolume - quantizedReduce;

            // Enforce MinVolume on BOTH reduced volume and remaining volume (no dust < MinVolume).
            if (remaining < pos.MinVolume)
            {
                var maxValidReduce = QuantizeFloor(pos.CurrentVolume - pos.MinVolume, pos.VolumeStep);
                if (maxValidReduce >= pos.MinVolume && (pos.CurrentVolume - maxValidReduce) >= pos.MinVolume)
                {
                    quantizedReduce = maxValidReduce;
                    remaining = pos.CurrentVolume - quantizedReduce;
                }
                else
                {
                    quantizedReduce = 0m;
                    remaining = pos.CurrentVolume;
                }
            }

            if (quantizedReduce >= pos.MinVolume && remaining >= pos.MinVolume)
            {
                var reasonCode = volTriggered && edgeCaptureTriggered
                    ? "REDUCE_VOLATILITY_AND_EDGE_CAPTURE"
                    : (volTriggered ? "REDUCE_VOLATILITY_EXPANSION" : "REDUCE_EDGE_CAPTURE");

                return new ActivePositionDecision(
                    Action: ActivePositionAction.Reduce,
                    ExitReason: ExitReasonPartialActiveReduce,
                    ReasonCode: reasonCode,
                    IsPartialReduction: true,
                    CloseVolume: quantizedReduce,
                    RemainingVolume: remaining,
                    ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                    BestOpportunityAdvantageEur: foundConstrainedCandidate ? bestObservedAdvantageEur : 0m,
                    RotatedToSymbol: null,
                    RotatedToFamilyId: null,
                    RotatedToTimeframe: null,
                    VolatilityRatio: volRatio,
                    CapturedEdgeFraction: capturedEdgeFraction,
                    InputValid: true);
            }

            // Partial reduction cannot satisfy MinVolume/VolumeStep constraints.
            if (volRatio >= cfg.EmergencyVolatilityRatio)
            {
                return new ActivePositionDecision(
                    Action: ActivePositionAction.Close,
                    ExitReason: ExitReasonEmergencyVolatilityClose,
                    ReasonCode: "CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM",
                    IsPartialReduction: false,
                    CloseVolume: pos.CurrentVolume,
                    RemainingVolume: 0m,
                    ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                    BestOpportunityAdvantageEur: foundConstrainedCandidate ? bestObservedAdvantageEur : 0m,
                    RotatedToSymbol: null,
                    RotatedToFamilyId: null,
                    RotatedToTimeframe: null,
                    VolatilityRatio: volRatio,
                    CapturedEdgeFraction: capturedEdgeFraction,
                    InputValid: true);
            }

            if (cfg.EscalateDustReduceToClose)
            {
                return new ActivePositionDecision(
                    Action: ActivePositionAction.Close,
                    ExitReason: ExitReasonDustReduceEscalatedClose,
                    ReasonCode: "CLOSE_DUST_REDUCE_ESCALATED",
                    IsPartialReduction: false,
                    CloseVolume: pos.CurrentVolume,
                    RemainingVolume: 0m,
                    ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                    BestOpportunityAdvantageEur: foundConstrainedCandidate ? bestObservedAdvantageEur : 0m,
                    RotatedToSymbol: null,
                    RotatedToFamilyId: null,
                    RotatedToTimeframe: null,
                    VolatilityRatio: volRatio,
                    CapturedEdgeFraction: capturedEdgeFraction,
                    InputValid: true);
            }

            return new ActivePositionDecision(
                Action: ActivePositionAction.Hold,
                ExitReason: ExitReasonHold,
                ReasonCode: "HOLD_REDUCE_BLOCKED_MIN_VOLUME_CONSTRAINT",
                IsPartialReduction: false,
                CloseVolume: 0m,
                RemainingVolume: pos.CurrentVolume,
                ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
                BestOpportunityAdvantageEur: foundConstrainedCandidate ? bestObservedAdvantageEur : 0m,
                RotatedToSymbol: null,
                RotatedToFamilyId: null,
                RotatedToTimeframe: null,
                VolatilityRatio: volRatio,
                CapturedEdgeFraction: capturedEdgeFraction,
                InputValid: true);
        }

        // Priority 4: Default HOLD with full opportunity-cost transparency.
        return new ActivePositionDecision(
            Action: ActivePositionAction.Hold,
            ExitReason: ExitReasonHold,
            ReasonCode: foundConstrainedCandidate ? "HOLD_OPPORTUNITY_COST_NOT_COVERED" : "HOLD_RESIDUAL_EDGE_POSITIVE",
            IsPartialReduction: false,
            CloseVolume: 0m,
            RemainingVolume: pos.CurrentVolume,
            ResidualNetEdgeAfterCloseCostEur: residualAfterCloseCostEur,
            BestOpportunityAdvantageEur: foundConstrainedCandidate ? bestObservedAdvantageEur : 0m,
            RotatedToSymbol: null,
            RotatedToFamilyId: null,
            RotatedToTimeframe: null,
            VolatilityRatio: volRatio,
            CapturedEdgeFraction: capturedEdgeFraction,
            InputValid: true);
    }

    private static string? ValidateInputs(
        ActivePositionManagementRequest req,
        OpenPositionSnapshot pos,
        ActivePositionManagementConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(pos.PositionId)) return "BLANK_POSITION_ID";
        if (string.IsNullOrWhiteSpace(pos.Symbol)) return "BLANK_SYMBOL";
        if (pos.Side != 1 && pos.Side != -1) return "INVALID_SIDE";
        if (pos.CurrentSignalDirection != -1 && pos.CurrentSignalDirection != 0 && pos.CurrentSignalDirection != 1)
            return "INVALID_SIGNAL_DIRECTION";
        if (pos.CurrentVolume <= 0m) return "NON_POSITIVE_CURRENT_VOLUME";
        if (pos.MinVolume <= 0m) return "NON_POSITIVE_MIN_VOLUME";
        if (pos.CurrentVolume < pos.MinVolume) return "CURRENT_VOLUME_BELOW_MIN_VOLUME";
        if (pos.VolumeStep <= 0m) return "NON_POSITIVE_VOLUME_STEP";
        if (pos.EntryPrice <= 0m || pos.CurrentPrice <= 0m) return "NON_POSITIVE_PRICE";
        if (pos.CloseCostEur < 0m) return "NEGATIVE_CLOSE_COST_EUR";
        if (pos.MarginUsedEur < 0m || pos.RiskBudgetUsedEur < 0m) return "NEGATIVE_POSITION_RESOURCE_USED";
        if (pos.HoldingBars < 0) return "NEGATIVE_HOLDING_BARS";
        if (req.FreeMarginEur < 0m || req.FreeRiskBudgetEur < 0m) return "NEGATIVE_FREE_RESOURCES";
        if (!double.IsFinite(pos.CurrentExpectedResidualEdgeBps)) return "NON_FINITE_RESIDUAL_EDGE_BPS";
        if (!double.IsFinite(pos.SignalConfidence) || pos.SignalConfidence < 0d || pos.SignalConfidence > 1d)
            return "INVALID_SIGNAL_CONFIDENCE";
        if (!double.IsFinite(pos.CloseCostBps) || pos.CloseCostBps < 0d) return "INVALID_CLOSE_COST_BPS";
        if (!double.IsFinite(pos.CurrentVolatilityBps) || pos.CurrentVolatilityBps < 0d) return "INVALID_CURRENT_VOLATILITY_BPS";
        if (!double.IsFinite(pos.EntryVolatilityBps) || pos.EntryVolatilityBps < 0d) return "INVALID_ENTRY_VOLATILITY_BPS";

        if (!double.IsFinite(cfg.SignalReversalMinConfidence) || cfg.SignalReversalMinConfidence < 0d || cfg.SignalReversalMinConfidence > 1d)
            return "INVALID_CONFIG_REVERSAL_CONFIDENCE";
        if (!double.IsFinite(cfg.StrongReversalOverrideConfidence) || cfg.StrongReversalOverrideConfidence < cfg.SignalReversalMinConfidence || cfg.StrongReversalOverrideConfidence > 1d)
            return "INVALID_CONFIG_STRONG_REVERSAL_OVERRIDE_CONFIDENCE";
        if (cfg.MinHoldingBarsBeforeEdgeClose < 0)
            return "INVALID_CONFIG_MIN_HOLDING_BARS";
        if (cfg.MinHoldingBarsBeforeRotation < 0)
            return "INVALID_CONFIG_MIN_HOLDING_BARS_ROTATION";
        if (cfg.DegradationCloseThresholdEur < 0m || cfg.DegradationCloseFrictionMultiple < 0m)
            return "INVALID_CONFIG_DEGRADATION_THRESHOLD";
        if (cfg.MinOpportunityAdvantageEur < 0m || cfg.MinOpportunityFrictionMultiple < 0m ||
            !double.IsFinite(cfg.MinOpportunityAdvantageBps) || cfg.MinOpportunityAdvantageBps < 0d)
            return "INVALID_CONFIG_OPPORTUNITY_THRESHOLD";
        if (!double.IsFinite(cfg.VolatilityExpansionRatio) || cfg.VolatilityExpansionRatio <= 1.0d)
            return "INVALID_CONFIG_VOLATILITY_RATIO";
        if (!double.IsFinite(cfg.EmergencyVolatilityRatio) || cfg.EmergencyVolatilityRatio < cfg.VolatilityExpansionRatio)
            return "INVALID_CONFIG_EMERGENCY_VOLATILITY_RATIO";
        if (!double.IsFinite(cfg.EdgeCaptureReduceThreshold) || cfg.EdgeCaptureReduceThreshold <= 0d || cfg.EdgeCaptureReduceThreshold > 1d)
            return "INVALID_CONFIG_EDGE_CAPTURE_THRESHOLD";
        if (cfg.MinUnrealizedProfitForEdgeCaptureEur < 0m) return "INVALID_CONFIG_MIN_UNREALIZED_PROFIT";
        if (cfg.VolatilityReduceFraction <= 0m || cfg.VolatilityReduceFraction >= 1m)
            return "INVALID_CONFIG_VOL_REDUCE_FRACTION";
        if (cfg.EdgeCaptureReduceFraction <= 0m || cfg.EdgeCaptureReduceFraction >= 1m)
            return "INVALID_CONFIG_EDGE_REDUCE_FRACTION";

        return null;
    }

    private static bool IsValidCandidate(CompetingCandidateSnapshot cand)
    {
        if (string.IsNullOrWhiteSpace(cand.Symbol)) return false;
        if (cand.Direction != 1 && cand.Direction != -1) return false;
        if (!double.IsFinite(cand.ExpectedNetEdgeBps) || cand.ExpectedNetEdgeBps <= 0d) return false;
        if (!double.IsFinite(cand.EntryCostBps) || cand.EntryCostBps < 0d) return false;
        if (cand.ExpectedNetEdgeEur <= 0m) return false;
        if (cand.RequiredMarginEur < 0m || cand.RequiredRiskBudgetEur < 0m || cand.RotationRoundTripCostEur < 0m)
            return false;
        return true;
    }

    private static bool IsCanonicallyEarlier(CompetingCandidateSnapshot a, CompetingCandidateSnapshot b)
    {
        var cmp = string.CompareOrdinal(a.Symbol, b.Symbol);
        if (cmp != 0) return cmp < 0;
        cmp = string.CompareOrdinal(a.FamilyId, b.FamilyId);
        if (cmp != 0) return cmp < 0;
        cmp = string.CompareOrdinal(a.Timeframe, b.Timeframe);
        if (cmp != 0) return cmp < 0;
        return a.Direction < b.Direction;
    }

    private static double ComputeCapturedEdgeFraction(OpenPositionSnapshot pos)
    {
        if (pos.UnrealizedNetEur <= 0m)
            return 0d;

        if (pos.InitialExpectedEdgeEur > 0m)
        {
            var ratio = (double)(pos.UnrealizedNetEur / pos.InitialExpectedEdgeEur);
            return Math.Clamp(double.IsFinite(ratio) ? ratio : 0d, 0d, 1d);
        }

        var remainingPositive = pos.ExpectedResidualEdgeEur > 0m ? pos.ExpectedResidualEdgeEur : 0m;
        var denom = pos.UnrealizedNetEur + remainingPositive;
        if (denom <= 0m) return 0d;
        var frac = (double)(pos.UnrealizedNetEur / denom);
        return Math.Clamp(double.IsFinite(frac) ? frac : 0d, 0d, 1d);
    }

    private static decimal QuantizeFloor(decimal value, decimal step)
    {
        if (value <= 0m || step <= 0m) return 0m;
        return Math.Floor(value / step) * step;
    }

    private static ActivePositionDecision FailClosed(string reasonCode, decimal remainingVolume) =>
        new(
            Action: ActivePositionAction.Hold,
            ExitReason: ExitReasonInvalidInputFailClosed,
            ReasonCode: reasonCode,
            IsPartialReduction: false,
            CloseVolume: 0m,
            RemainingVolume: remainingVolume,
            ResidualNetEdgeAfterCloseCostEur: 0m,
            BestOpportunityAdvantageEur: 0m,
            RotatedToSymbol: null,
            RotatedToFamilyId: null,
            RotatedToTimeframe: null,
            VolatilityRatio: 0d,
            CapturedEdgeFraction: 0d,
            InputValid: false);
}
