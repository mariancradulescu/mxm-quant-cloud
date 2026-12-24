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
//  * Management signals are supplied by the caller. On main (0e85f67d) Wave2Eval feeds
//    ExecutiveDecisionSet.ExecutableSignals in executive modes; PR #1276 (E14/E180) switches Wave2Eval to
//    ExecutiveDecisionSet.ManagementSignals. Callers therefore pass the list explicitly.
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
public static class CleanSlateCompetingCandidatePricing
{
    public static CompetingCandidateSnapshot? FromExecutiveCandidate(
        CleanSlateCandidate? cand, CausalRlsSignalCandidate? sig, decimal bid, decimal ask, decimal eurPerUnitPerPrice)
    {
        if (cand is null || sig is null || bid <= 0m || ask < bid || eurPerUnitPerPrice <= 0m) return null;
        var minU = cand.MinVolumeUnits;
        if (minU <= 0m) return null;
        var mid = (bid + ask) / 2m;
        var spread = ask - bid;
        var expNetEur = (cand.ExpectedGrossPerUnitEur - cand.ExpectedCostPerUnitEur) * minU;
        if (expNetEur <= 0m) return null;
        var notionalEur = minU * mid * eurPerUnitPerPrice;
        var expNetBps = notionalEur > 0m ? (double)(expNetEur / notionalEur * 10_000m) : 0d;
        var entryCostBps = notionalEur > 0m
            ? (double)((spread * eurPerUnitPerPrice / 2m + cand.EntryCostPerUnitEur + cand.AdverseSlippagePrice * eurPerUnitPerPrice) * minU / notionalEur * 10_000m)
            : 0d;
        var reqMargin = cand.MarginPerUnitEur * minU;
        var reqRisk = (Math.Max(cand.StopDistancePrice, mid * cand.GapFractionQ99) + cand.AdverseSlippagePrice) * eurPerUnitPerPrice * minU
                      + (cand.EntryCostPerUnitEur + cand.CloseCostPerUnitEur) * minU;
        var rotCost = cand.ExpectedCostPerUnitEur * minU + spread * eurPerUnitPerPrice * minU;
        if (reqMargin < 0m || reqRisk < 0m || !double.IsFinite(expNetBps) || !double.IsFinite(entryCostBps)) return null;
        return new CompetingCandidateSnapshot(
            cand.Symbol, sig.FamilyId, sig.Timeframe, cand.Direction,
            expNetBps, expNetEur, reqMargin, reqRisk, Math.Max(0m, rotCost), Math.Max(0d, entryCostBps));
    }
}
