// MXM W5 Core-Replay-Cloud Parity (SEM-M4, docs/OWNER_SPEC.md:119):
// Deterministic Post-Decision / Pre-Fill Revalidation Authority.
//
// Between decision and fill, market quotes, spreads, margin requirements, and portfolio risk
// can shift. This pure, stateless, fail-closed engine revalidates every order immediately prior
// to fill/transmission across Core, Replay, and Cloud:
//   1. Quote & input validity (finite, positive Bid/Ask, Ask >= Bid, valid volume/equity/peak)
//   2. Spread bounds (absolute MaxSpreadBps cap + relative widening vs decision spread)
//   3. Executable fill price vs stop side & max adverse price drift
//   4. Updated round-trip cost (spread + slippage + MinimumCommissionEur per side + causal swap
//      + non-EUR PnL conversion fee + adverse price drift) does not invalidate positive net edge
//   5. Updated margin against FreeMarginEur and MarginCapFraction (50% of equity)
//   6. Updated Held + Pending + New worst-case loss against continuous DD < 30% floor (0.72 * Peak)
//      and FactorRiskCap (40% of drawdown room).
//
// Pure C# .NET 10, zero LocalStorage, zero I/O, AccessRights.None compatible.
#nullable enable
using System;

namespace Mxm.Core.CleanSlate;

public sealed record CleanSlateFillRevalidationRequest(
    string Symbol,
    string Factor,
    int Direction,
    decimal VolumeUnits,
    decimal DecisionEntryPrice,
    decimal StopPrice,
    decimal DecisionSpreadPrice,
    decimal CurrentBid,
    decimal CurrentAsk,
    decimal EurPerUnitPerPrice,
    decimal AdverseSlippagePrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal MinimumCommissionEur,
    decimal EstimatedSwapPerUnitEur,
    decimal PnlConversionFeeRate,
    bool IsEurQuoted,
    decimal ExpectedGrossPerUnitEur,
    decimal CurrentEquityEur,
    decimal EffectivePeakEquityEur,
    decimal CurrentUsedMarginEur,
    decimal CurrentFreeMarginEur,
    decimal RequiredMarginForOrderEur,
    decimal HeldPendingWorstCaseEur,
    decimal ExistingFactorWorstCaseEur,
    ContinuousRiskConfig? RiskConfig = null,
    decimal MaxSpreadWideningMultiplier = 2.5m,
    double MaxSpreadBps = 50.0d,
    decimal MaxAdversePriceDriftFraction = 0.005m,
    bool EnforcePositiveNetEdge = true);

public sealed record CleanSlateFillRevalidationResult(
    bool Passed,
    string Reason,
    decimal ExecutableFillPrice,
    decimal UpdatedRoundTripCostEur,
    decimal UpdatedExpectedNetEur,
    decimal UpdatedWorstCaseLossEur,
    decimal PostFillDrawdownFloorEur,
    decimal ProjectedWorstCaseEquityEur);

public static class CleanSlateFillRevalidator
{
    public const string ReasonPass = "FILL_REVAL_PASS";
    public const string ReasonInvalidQuote = "FILL_REVAL_INVALID_QUOTE";
    public const string ReasonSpreadWidened = "FILL_REVAL_SPREAD_WIDENED";
    public const string ReasonStopCrossed = "FILL_REVAL_STOP_CROSSED";
    public const string ReasonPriceDriftExceeded = "FILL_REVAL_PRICE_DRIFT_EXCEEDED";
    public const string ReasonCostInvalidatesEdge = "FILL_REVAL_COST_INVALIDATES_EDGE";
    public const string ReasonMarginExceeded = "FILL_REVAL_MARGIN_EXCEEDED";
    public const string ReasonRiskOrDdBreach = "FILL_REVAL_RISK_OR_DD_BREACH";
    public const string ReasonFactorCapBreach = "FILL_REVAL_FACTOR_CAP_BREACH";

    public static CleanSlateFillRevalidationResult Validate(CleanSlateFillRevalidationRequest? req)
    {
        static CleanSlateFillRevalidationResult Fail(
            string reason,
            decimal fillPx = 0m,
            decimal costEur = 0m,
            decimal netEur = 0m,
            decimal wclEur = 0m,
            decimal floorEur = 0m,
            decimal projEq = 0m) =>
            new(false, reason, fillPx, costEur, netEur, wclEur, floorEur, projEq);

        if (req is null ||
            string.IsNullOrWhiteSpace(req.Symbol) ||
            string.IsNullOrWhiteSpace(req.Factor) ||
            (req.Direction != 1 && req.Direction != -1) ||
            req.VolumeUnits <= 0m ||
            req.DecisionEntryPrice <= 0m ||
            req.StopPrice <= 0m ||
            req.DecisionSpreadPrice < 0m ||
            req.CurrentBid <= 0m ||
            req.CurrentAsk < req.CurrentBid ||
            req.EurPerUnitPerPrice <= 0m ||
            req.AdverseSlippagePrice < 0m ||
            req.GapFractionQ99 < 0m ||
            req.EntryCostPerUnitEur < 0m ||
            req.CloseCostPerUnitEur < 0m ||
            req.MinimumCommissionEur < 0m ||
            req.EstimatedSwapPerUnitEur < 0m ||
            req.PnlConversionFeeRate < 0m || req.PnlConversionFeeRate >= 1m ||
            req.CurrentEquityEur <= 0m ||
            req.EffectivePeakEquityEur <= 0m ||
            req.CurrentUsedMarginEur < 0m ||
            req.CurrentFreeMarginEur < 0m ||
            req.RequiredMarginForOrderEur <= 0m ||
            req.HeldPendingWorstCaseEur < 0m ||
            req.ExistingFactorWorstCaseEur < 0m ||
            !double.IsFinite(req.MaxSpreadBps) || req.MaxSpreadBps <= 0d)
        {
            return Fail(ReasonInvalidQuote);
        }

        try
        {
            var currentSpread = checked(req.CurrentAsk - req.CurrentBid);
            var mid = checked((req.CurrentBid + req.CurrentAsk) / 2m);
            if (mid <= 0m)
                return Fail(ReasonInvalidQuote);

            var spreadBps = (double)(currentSpread / mid * 10_000m);
            if (!double.IsFinite(spreadBps) || spreadBps > req.MaxSpreadBps)
                return Fail(ReasonSpreadWidened);

            if (req.DecisionSpreadPrice > 0m &&
                req.MaxSpreadWideningMultiplier > 0m &&
                currentSpread > checked(req.DecisionSpreadPrice * req.MaxSpreadWideningMultiplier))
            {
                return Fail(ReasonSpreadWidened);
            }

            var execFillPrice = req.Direction > 0 ? req.CurrentAsk : req.CurrentBid;
            // R1-M1: Check stop against TRIGGER side (Bid for Long, Ask for Short) so stops crossed inside spread fail closed.
            if ((req.Direction > 0 && req.StopPrice >= req.CurrentBid) ||
                (req.Direction < 0 && req.StopPrice <= req.CurrentAsk))
            {
                return Fail(ReasonStopCrossed, fillPx: execFillPrice);
            }

            var adverseDrift = req.Direction > 0
                ? checked(execFillPrice - req.DecisionEntryPrice)
                : checked(req.DecisionEntryPrice - execFillPrice);
            if (req.MaxAdversePriceDriftFraction > 0m &&
                adverseDrift > checked(req.DecisionEntryPrice * req.MaxAdversePriceDriftFraction))
            {
                return Fail(ReasonPriceDriftExceeded, fillPx: execFillPrice);
            }

            var entryComm = TrackACostAccounting.EffectiveSideCommissionEur(checked(req.VolumeUnits * req.EntryCostPerUnitEur), req.MinimumCommissionEur);
            var closeComm = TrackACostAccounting.EffectiveSideCommissionEur(checked(req.VolumeUnits * req.CloseCostPerUnitEur), req.MinimumCommissionEur);
            var spreadCostEur = checked(currentSpread * req.VolumeUnits * req.EurPerUnitPerPrice);
            var slippageCostEur = checked(req.AdverseSlippagePrice * req.VolumeUnits * req.EurPerUnitPerPrice);
            var swapCostEur = checked(req.EstimatedSwapPerUnitEur * req.VolumeUnits);
            var adverseDriftCostEur = adverseDrift > 0m
                ? checked(adverseDrift * req.VolumeUnits * req.EurPerUnitPerPrice)
                : 0m;
            var expectedGrossEur = checked(req.ExpectedGrossPerUnitEur * req.VolumeUnits);
            var pnlConvCostEur = (!req.IsEurQuoted && req.PnlConversionFeeRate > 0m && expectedGrossEur > 0m)
                ? checked(expectedGrossEur * req.PnlConversionFeeRate)
                : 0m;

            var updatedRoundTripCostEur = checked(
                spreadCostEur + slippageCostEur + entryComm + closeComm + swapCostEur + pnlConvCostEur + adverseDriftCostEur);
            var updatedExpectedNetEur = checked(expectedGrossEur - updatedRoundTripCostEur);

            // R1-M2: Fail-closed whenever EnforcePositiveNetEdge is enabled and gross <= 0 or net <= 0.
            if (req.EnforcePositiveNetEdge && (req.ExpectedGrossPerUnitEur <= 0m || updatedExpectedNetEur <= 0m))
            {
                return Fail(
                    ReasonCostInvalidatesEdge,
                    fillPx: execFillPrice,
                    costEur: updatedRoundTripCostEur,
                    netEur: updatedExpectedNetEur);
            }

            // Margin gate: updated order margin vs free margin & portfolio 50% margin cap.
            var marginCap = checked(req.CurrentEquityEur * NativeContinuousRiskAllocator.MarginCapFraction);
            var totalMarginAfter = checked(req.CurrentUsedMarginEur + req.RequiredMarginForOrderEur);
            if (req.RequiredMarginForOrderEur > req.CurrentFreeMarginEur || totalMarginAfter > marginCap)
            {
                return Fail(
                    ReasonMarginExceeded,
                    fillPx: execFillPrice,
                    costEur: updatedRoundTripCostEur,
                    netEur: updatedExpectedNetEur);
            }

            // Continuous DD < 30% floor & FactorRiskCap (0.40 * Room) on Held + Pending + New.
            // Wave 1A (D1): the SAME pre-trade floor F_t = 0.72 * Peak the allocator admitted against (the previous
            // 0.70 * Peak here silently consumed the 2% execution reserve and contradicted this comment's own intent).
            var cfg = req.RiskConfig ?? ContinuousRiskConfig.Canonical;
            var floor = checked(NativeContinuousRiskAllocator.AdmissionFloorEur(req.EffectivePeakEquityEur));
            var room = checked(req.CurrentEquityEur - floor);
            if (room <= 0m)
            {
                return Fail(
                    ReasonRiskOrDdBreach,
                    fillPx: execFillPrice,
                    costEur: updatedRoundTripCostEur,
                    netEur: updatedExpectedNetEur,
                    floorEur: floor,
                    projEq: req.CurrentEquityEur - req.HeldPendingWorstCaseEur);
            }

            var stopDist = Math.Abs(checked(execFillPrice - req.StopPrice));
            var effSlip = Math.Max(req.AdverseSlippagePrice, checked(execFillPrice * cfg.MinAdverseSlippageFractionOfPrice));
            // Wave 1A (E258): canonical additive Core WCL kernel (stop + slippage + gap), never max(stop, gap). Follow-up (m-N4): through
            // the EFFECTIVE entry point (same ContinuousRiskConfig.EffectiveGapFraction of the same inputs, identical value), so the raw
            // kernel is called only inside NativeContinuousRiskAllocator (lint D1-WCL-KERNEL).
            var priceLossEur = checked(NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(
                cfg, req.Factor, req.Symbol, req.VolumeUnits, stopDist, effSlip, execFillPrice, req.EurPerUnitPerPrice,
                req.GapFractionQ99, req.CanCrossClose, 0m, 0m));
            var wclPnlConvEur = (!req.IsEurQuoted && req.PnlConversionFeeRate > 0m)
                ? checked(priceLossEur * req.PnlConversionFeeRate)
                : 0m;
            var wclNew = checked(priceLossEur + wclPnlConvEur + entryComm + closeComm + swapCostEur);
            var projectedWorstCaseEquity = checked(req.CurrentEquityEur - req.HeldPendingWorstCaseEur - wclNew);

            if (projectedWorstCaseEquity < floor)
            {
                return Fail(
                    ReasonRiskOrDdBreach,
                    fillPx: execFillPrice,
                    costEur: updatedRoundTripCostEur,
                    netEur: updatedExpectedNetEur,
                    wclEur: wclNew,
                    floorEur: floor,
                    projEq: projectedWorstCaseEquity);
            }

            var factorCapEur = checked(NativeContinuousRiskAllocator.FactorCapFraction * room);
            if (checked(req.ExistingFactorWorstCaseEur + wclNew) > factorCapEur)
            {
                return Fail(
                    ReasonFactorCapBreach,
                    fillPx: execFillPrice,
                    costEur: updatedRoundTripCostEur,
                    netEur: updatedExpectedNetEur,
                    wclEur: wclNew,
                    floorEur: floor,
                    projEq: projectedWorstCaseEquity);
            }

            return new CleanSlateFillRevalidationResult(
                Passed: true,
                Reason: ReasonPass,
                ExecutableFillPrice: execFillPrice,
                UpdatedRoundTripCostEur: updatedRoundTripCostEur,
                UpdatedExpectedNetEur: updatedExpectedNetEur,
                UpdatedWorstCaseLossEur: wclNew,
                PostFillDrawdownFloorEur: floor,
                ProjectedWorstCaseEquityEur: projectedWorstCaseEquity);
        }
        catch (OverflowException)
        {
            return Fail(ReasonInvalidQuote);
        }
    }
}
