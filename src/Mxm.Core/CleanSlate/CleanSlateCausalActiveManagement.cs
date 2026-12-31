// MXM resume 2026-12-24 — Shared causal HOLD/REDUCE/CLOSE decision authority for Wave2Eval-parity
// management of EXISTING positions on Mxm.Replay (CleanSlateCoreSession) and Mxm.Cloud
// (CleanSlateCloudStatelessAdapter).
//
// Contract:
//  * Pure, stateless, deterministic. ZERO LocalStorage, ZERO I/O, ZERO DateTime.Now/UtcNow, ZERO Random.
//  * Replicates EXACTLY the Wave2Eval in-loop APM input construction (research/wave2eval/Program.cs,
//    "R1-M4 (SEM-M1 active in-loop)"): Wave2 anti-churn config, causal residual-edge rule
//    (ComputeCausalResidualEdge), best strictly-causal management signal per symbol, residual-edge
//    horizon decay, and the OpenPositionSnapshot fed to CleanSlateActivePositionManager.Evaluate.
//  * Management signals are supplied by the caller. Since main 5ff3af1f (PR #1276, E14/E180) Wave2Eval feeds
//    ExecutiveDecisionSet.ManagementSignals in executive modes; Replay and Cloud pass the same list.
//    Callers pass the list explicitly.
//  * Competing-candidate snapshots (opportunity rotation) stay surface-built: Wave2Eval prices them with its
//    own broker-terms commission/swap/FX model; Replay/Cloud price them with the canonical executive
//    CleanSlateCandidate economics. This is documented as an open parity gap (see report).
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>Surface-independent market/contract inputs of one open position at a closed decision bar.</summary>
public sealed record CausalManagedPositionInput(
    string PositionId,
    string Symbol,
    int Direction,
    int HorizonBars,
    int BarsHeld,
    decimal VolumeUnits,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal EntryPrice,
    decimal Bid,
    decimal Ask,
    decimal EurPerUnitPerPrice,
    decimal UnrealizedNetEur,
    decimal ExitCommissionEstimateEur,
    decimal ExitSlippageEstimateEur,
    decimal MarginUsedEur,
    decimal RiskBudgetUsedEur,
    double CurrentVolatilityBps,
    double EntryVolatilityBps,
    decimal BestUnrealizedNetEur,
    decimal InitialExpectedEdgeEur,
    decimal RealizedSoFarEur = 0m);

/// <summary>One causal HOLD/REDUCE/CLOSE decision for an existing position.</summary>
public sealed record CausalActiveManagementDecision(
    string PositionId,
    string Symbol,
    ActivePositionDecision Decision)
{
    public ActivePositionAction Action => Decision.Action;
    public bool IsActionable =>
        Decision.InputValid &&
        (Decision.Action == ActivePositionAction.Close ||
         (Decision.Action == ActivePositionAction.Reduce && Decision.CloseVolume > 0m));
}

public static class CleanSlateCausalActiveManagement
{
    public const string ReasonStateUnreconstructed = "MANAGEMENT_STATE_UNRECONSTRUCTED_FAIL_CLOSED";

    /// <summary>Wave2Eval anti-churn APM configuration (research/wave2eval/Program.cs Wave2AntiChurnApmConfig), bit-identical values.</summary>
    public static ActivePositionManagementConfig Wave2AntiChurnConfig { get; } = new()
    {
        SignalReversalMinConfidence = 0.55d,
        StrongReversalOverrideConfidence = 0.80d,
        MinHoldingBarsBeforeEdgeClose = 2,
        MinHoldingBarsBeforeRotation = 3,
        RequireNegativeResidualForEdgeClose = true,
        DegradationCloseThresholdEur = 0m,
        DegradationCloseFrictionMultiple = 1.50m,
        MinOpportunityAdvantageEur = 0.15m,
        MinOpportunityAdvantageBps = 8.0d,
        MinOpportunityFrictionMultiple = 2.00m,
    };

    /// <summary>Exact copy of Wave2Eval ComputeCausalResidualEdge (weak opposite signals never invert the residual sign).</summary>
    public static (double ResidualEdgeBps, decimal ResidualEdgeEur) ComputeCausalResidualEdge(
        int positionDirection,
        int signalDirection,
        double signalConfidence,
        double signalEdgeBps,
        double baseResidualEdgeBps,
        decimal baseResidualEdgeEur,
        decimal notionalEur,
        double reversalMinConfidence)
    {
        if (signalDirection == positionDirection)
        {
            var alignedBps = Math.Abs(signalEdgeBps);
            return (alignedBps, notionalEur * (decimal)(alignedBps / 10_000d));
        }
        if (signalConfidence >= reversalMinConfidence)
        {
            var reversedBps = -Math.Abs(signalEdgeBps);
            return (reversedBps, notionalEur * (decimal)(reversedBps / 10_000d));
        }
        var atten = Math.Clamp(1d - signalConfidence, 0d, 1d);
        return (baseResidualEdgeBps * atten, baseResidualEdgeEur * (decimal)atten);
    }

    /// <summary>Wave2Eval selection: first signal of the symbol with Direction != 0 and EdgeLcbBps &gt; 0 ordered by ScoreLowerBound desc.</summary>
    public static CausalRlsSignalCandidate? SelectBestManagementSignal(
        IReadOnlyList<CausalRlsSignalCandidate>? managementSignals, string symbol)
    {
        if (managementSignals is null || string.IsNullOrWhiteSpace(symbol)) return null;
        CausalRlsSignalCandidate? best = null;
        for (var i = 0; i < managementSignals.Count; i++)
        {
            var s = managementSignals[i];
            if (s is null || !string.Equals(s.Symbol, symbol, StringComparison.Ordinal) || s.Direction == 0 || !(s.EdgeLcbBps > 0d))
                continue;
            // LINQ OrderByDescending is stable: ties keep the earlier (canonical) element.
            if (best is null || s.ScoreLowerBound > best.ScoreLowerBound) best = s;
        }
        return best;
    }

    /// <summary>Builds the Wave2Eval-identical OpenPositionSnapshot and evaluates CleanSlateActivePositionManager.</summary>
    public static ActivePositionDecision EvaluatePosition(
        CausalManagedPositionInput p,
        IReadOnlyList<CausalRlsSignalCandidate>? managementSignals,
        IReadOnlyList<CompetingCandidateSnapshot>? competingCandidates,
        decimal freeMarginEur,
        decimal freeRiskBudgetEur,
        ActivePositionManagementConfig? config = null)
    {
        ArgumentNullException.ThrowIfNull(p);
        var cfg = config ?? Wave2AntiChurnConfig;
        var curPx = p.Direction > 0 ? p.Bid : p.Ask;
        var exitHalfSpreadEst = Math.Max(0m, (p.Ask - p.Bid) * 0.5m) * p.VolumeUnits * p.EurPerUnitPerPrice;
        var closeCostEur = Math.Max(0m, exitHalfSpreadEst + p.ExitCommissionEstimateEur + p.ExitSlippageEstimateEur);
        var notionalEur = p.VolumeUnits * curPx * p.EurPerUnitPerPrice;
        var closeCostBps = notionalEur > 0m ? (double)(closeCostEur / notionalEur * 10_000m) : 0d;
        var curVolBps = p.CurrentVolatilityBps;
        var entryVolBps = p.EntryVolatilityBps > 0d ? p.EntryVolatilityBps : curVolBps;

        var curSigDir = p.Direction;
        var curSigConf = 0d;
        var remFrac = (decimal)Math.Max(0, p.HorizonBars - p.BarsHeld) / Math.Max(1, p.HorizonBars);
        var residualEdgeEur = p.InitialExpectedEdgeEur * remFrac;
        var residualEdgeBps = notionalEur > 0m ? (double)(residualEdgeEur / notionalEur * 10_000m) : 0d;

        var best = SelectBestManagementSignal(managementSignals, p.Symbol);
        if (best is not null)
        {
            curSigDir = best.Direction;
            curSigConf = Math.Clamp(best.ScoreLowerBound / (1d + best.ScoreLowerBound), 0d, 1d);
            (residualEdgeBps, residualEdgeEur) = ComputeCausalResidualEdge(
                p.Direction, curSigDir, curSigConf, best.EdgeLcbBps,
                residualEdgeBps, residualEdgeEur, notionalEur, cfg.SignalReversalMinConfidence);
        }

        var snap = new OpenPositionSnapshot(
            PositionId: p.PositionId,
            Symbol: p.Symbol,
            Side: p.Direction,
            CurrentVolume: p.VolumeUnits,
            MinVolume: p.MinVolumeUnits,
            VolumeStep: p.VolumeStepUnits,
            EntryPrice: p.EntryPrice,
            CurrentPrice: curPx,
            UnrealizedNetEur: p.UnrealizedNetEur,
            RealizedSoFarEur: p.RealizedSoFarEur,
            CurrentExpectedResidualEdgeBps: residualEdgeBps,
            ExpectedResidualEdgeEur: residualEdgeEur,
            CurrentSignalDirection: curSigDir,
            SignalConfidence: curSigConf,
            CloseCostEur: closeCostEur,
            CloseCostBps: closeCostBps,
            MarginUsedEur: p.MarginUsedEur,
            RiskBudgetUsedEur: p.RiskBudgetUsedEur,
            CurrentVolatilityBps: curVolBps,
            EntryVolatilityBps: entryVolBps,
            HoldingBars: p.BarsHeld,
            BestUnrealizedNetEur: p.BestUnrealizedNetEur,
            InitialExpectedEdgeEur: p.InitialExpectedEdgeEur);

        return CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            snap, competingCandidates, freeMarginEur, freeRiskBudgetEur, cfg));
    }

    /// <summary>Deterministic canonical line of one management decision (parity digest input).</summary>
    public static string CanonicalLine(long timestampUtcMs, CausalActiveManagementDecision d) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{timestampUtcMs}|{d.PositionId}|{d.Symbol}|{d.Decision.Action}|{d.Decision.ExitReason}|{d.Decision.ReasonCode}|{d.Decision.CloseVolume}|{d.Decision.RemainingVolume}|{(d.Decision.InputValid ? 1 : 0)}");
}

/// <summary>
/// Opportunity-rotation competing candidate priced from the canonical executive CleanSlateCandidate economics
/// (shared by Replay and Cloud). NOTE: Wave2Eval prices competing candidates with its own broker-terms
/// commission / swap / FX model, so rotation inputs are economically analogous but not bit-identical.
/// </summary>
/// <summary>Market/contract inputs of one competing (rotation) candidate on Replay/Cloud bars.</summary>
public readonly record struct CleanSlateCompetingCandidateInput(
    string Symbol,
    decimal Bid,
    decimal Ask,
    decimal EurPerUnitPerPrice,
    decimal MinVolumeUnits,
    decimal MarginPerUnitEur,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal MinimumCommissionEur,
    decimal AdverseSlippagePrice,
    decimal GapFractionQ99,
    decimal SwapPerDayPerUnitEur,
    int RolloverUtcMinute,
    DayOfWeek TripleSwapWeekday,
    bool ChargeSwapAtWeekends,
    long DecisionCloseUtcMs,
    decimal? DirectionalSwapLongPerUnitEur = null,
    decimal? DirectionalSwapShortPerUnitEur = null,
    string? Factor = null);

/// <summary>
/// Opportunity-rotation candidate pricing. Mirrors the Wave2Eval competing-candidate construction
/// (research/wave2eval/Program.cs, "Build competing candidate snapshots for SEM-M1") term by term:
/// gross at mid, cost = spread + entry/exit commission + adverse swap over the candidate horizon + 2 × slippage,
/// risk reserve with gap and slippage reserve, rotation cost = expected cost × min units.
/// Inputs are the per-unit terms carried by Replay/Cloud bars (commission per unit with per-side minimum,
/// AdverseSlippagePrice as the per-side slippage price, GapFractionQ99, daily swap per unit).
/// </summary>
public static class CleanSlateCompetingCandidatePricing
{
    /// <summary>Wave2Eval canonical slippageBpsPerSide (research/mxm_wave2_custody_eval.py CANONICAL slippage_bps = 0.5; authentic Dev runs use 0.5).</summary>
    public const decimal Wave2EvalSlippageBpsPerSide = 0.5m;

    /// <summary>
    /// Rotation swap cost per unit. When the caller supplies BOTH directional signed daily swaps (EUR per unit, negative =
    /// cost), the candidate direction selects its own side and only an adverse swap is charged, scaled by the same rollover
    /// day count Wave2Eval accumulates over [closeTime, closeTime + horizon). Otherwise the legacy worst-case daily swap.
    /// </summary>
    public static decimal DirectionalRotationSwapCostPerUnitEur(
        int direction, int swapDays, decimal worstCaseSwapPerDayPerUnitEur,
        decimal? directionalLongPerUnitEur, decimal? directionalShortPerUnitEur)
    {
        if (directionalLongPerUnitEur is decimal l && directionalShortPerUnitEur is decimal sh && direction != 0)
        {
            var signed = direction > 0 ? l : sh;
            return signed < 0m ? -signed * Math.Max(0, swapDays) : 0m;
        }
        return Math.Max(0m, worstCaseSwapPerDayPerUnitEur) * swapDays;
    }

    public static decimal Wave2EvalSlippagePrice(decimal mid) => Math.Max(0m, mid) * Wave2EvalSlippageBpsPerSide / 10_000m;

    public static CompetingCandidateSnapshot? FromBarTerms(CleanSlateCompetingCandidateInput b, CausalRlsSignalCandidate? sig, ContinuousRiskConfig? riskConfig = null)
    {
        if (sig is null || b.Bid <= 0m || b.Ask < b.Bid || b.EurPerUnitPerPrice <= 0m) return null;
        if (sig.Direction == 0 || !double.IsFinite(sig.StopDistanceFraction) || !double.IsFinite(sig.PredictedGrossEdgeBps)) return null;
        var minU = b.MinVolumeUnits;
        if (minU <= 0m) return null;
        var cv = b.EurPerUnitPerPrice;
        var mid = (b.Bid + b.Ask) / 2m;
        if (mid <= 0m) return null;
        var stop = (decimal)sig.StopDistanceFraction * mid;
        var spread = b.Ask - b.Bid;
        var slipPrice = Math.Max(0m, b.AdverseSlippagePrice);
        // Wave2Eval: sSlip = max(spread, slippage price, 0.001 × stop, 0.00001)
        var slip = Math.Max(spread, Math.Max(slipPrice, Math.Max(0.001m * stop, 0.00001m)));
        var gap = Math.Max(0m, b.GapFractionQ99);
        var gross = (decimal)Math.Abs(sig.PredictedGrossEdgeBps) / 10_000m * mid * cv;
        // Wave2Eval Commission(...)/minU with the per-side minimum enforced by the Replay/Cloud contract terms.
        var entryComm = TrackACostAccounting.EffectiveSideCommissionEur(Math.Max(0m, b.EntryCostPerUnitEur) * minU, Math.Max(0m, b.MinimumCommissionEur)) / minU;
        var exitComm = TrackACostAccounting.EffectiveSideCommissionEur(Math.Max(0m, b.CloseCostPerUnitEur) * minU, Math.Max(0m, b.MinimumCommissionEur)) / minU;
        var horizonHours = Math.Max(0, sig.HorizonHours);
        long horizonEnd;
        try { horizonEnd = checked(b.DecisionCloseUtcMs + horizonHours * 3_600_000L); }
        catch (OverflowException) { return null; }
        var swapDays = CausalFinancingCostEstimator.CountRolloverSwapDays(
            b.DecisionCloseUtcMs, horizonEnd, b.RolloverUtcMinute, b.TripleSwapWeekday, b.ChargeSwapAtWeekends);
        // Wave2Eval: adverse swap only (positive swap credit ignored). Bar daily swap is a positive cost per unit.
        // Directional input carried by the bar (Wave2Eval ObservedDailySwapEur over the horizon, ExactFractional, per unit):
        // adverse cost only, exactly as Wave2Eval sSwapCost = sv < 0 ? -sv / sMinU : 0. Both sides must be supplied.
        var swapCost = DirectionalRotationSwapCostPerUnitEur(
            sig.Direction, swapDays, b.SwapPerDayPerUnitEur, b.DirectionalSwapLongPerUnitEur, b.DirectionalSwapShortPerUnitEur);
        var expCost = spread * cv + entryComm + exitComm + swapCost + 2m * slipPrice * cv;
        var expNetEur = (gross - expCost) * minU;
        if (expNetEur <= 0m) return null;
        var notional = minU * mid * cv;
        var expNetBps = notional > 0m ? (double)(expNetEur / notional * 10_000m) : 0d;
        var entryCostBps = notional > 0m ? (double)((spread * cv / 2m + entryComm + slipPrice * cv) * minU / notional * 10_000m) : 0d;
        var reqMargin = b.MarginPerUnitEur * minU;
        // Wave 1A (E258): required risk = the allocator's effective Core WCL of the candidate at the minimum lot
        // (additive stop + slippage + asset-class-floored gap + close + entry commission), never max(stop, gap).
        // Audit m5: the session RiskConfig (Replay / Cloud pass their own), Canonical only when none is supplied.
        var reqRisk = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(riskConfig, b.Factor ?? string.Empty, b.Symbol, minU, stop, slip, mid, cv,
            gap, true, exitComm * minU, entryComm * minU);
        var rotCost = expCost * minU;
        if (reqMargin < 0m || reqRisk < 0m || !double.IsFinite(expNetBps) || !double.IsFinite(entryCostBps)) return null;
        return new CompetingCandidateSnapshot(
            b.Symbol, sig.FamilyId, sig.Timeframe, sig.Direction,
            expNetBps, expNetEur, reqMargin, reqRisk, Math.Max(0m, rotCost), Math.Max(0d, entryCostBps));
    }
}
