// IA-1283-m2 (D2 research feed only): read-only minimum-lot feasibility under the allocator's granularity caps.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>
/// READ-ONLY check that the broker minimum lot of a candidate passes the SAME granularity caps that
/// NativeContinuousRiskAllocator.Evaluate applies after its edge test (REJECT_GRANULARITY_WCL, REJECT_FACTOR_CAP,
/// REJECT_MARGIN_CAP and the rounding invariant), with the same book WCL (asset-class gap floor included), floor and
/// cap fractions read from the allocator. Independent of the candidate's edge (the Kelly frontier is undefined for a
/// non-positive edge). It never observes equity and never changes peak, floor, caps or any limit; it is never used for
/// admission. Intended for candidates that already passed Evaluate's validation and reached REJECT_NO_NET_EDGE.
/// The allocator's public surface is unchanged (MAI-11 allowlist).
/// </summary>
public static class MinimumLotFeasibility
{
    public const string Feasible = "FEASIBLE_AT_MIN_LOT";
    public const string RejectInvalid = "REJECT_INVALID_CANDIDATE";
    public const string RejectDegradedBook = "REJECT_DEGRADED_BOOK_FAIL_CLOSED";
    public const string RejectPeakUnbounded = "REJECT_PEAK_UNBOUNDED_FAIL_CLOSED";

    public static string Check(NativeContinuousRiskAllocator allocator, decimal equityEur, decimal usedMarginEur,
        IReadOnlyList<CleanSlateExposure>? book, CleanSlateCandidate? c)
    {
        if (allocator is null || c is null) return RejectInvalid;
        if (book is null) return RejectDegradedBook;
        if (c.MinVolumeUnits <= 0m || c.ReferencePrice <= 0m || c.EurPerUnitPerPrice <= 0m || c.MarginPerUnitEur < 0m ||
            c.StopDistancePrice <= 0m || c.AdverseSlippagePrice <= 0m || c.GapFractionQ99 < 0m || usedMarginEur < 0m ||
            c.EntryCostPerUnitEur < 0m || c.CloseCostPerUnitEur < 0m || c.MaxVolumeUnits < c.MinVolumeUnits)
            return RejectInvalid;
        if (!allocator.PeakKnown) return RejectPeakUnbounded;
        var cfg = allocator.Config;
        var floor = allocator.FloorEur;
        var held = 0m; var factorUsed = 0m; var pendingMargin = 0m;
        try
        {
            foreach (var e in book)
            {
                if (e is null || e.CloseCostEur < 0m || e.EntryCostEur < 0m || e.MarginEur < 0m) return RejectDegradedBook;
                var wcl = NativeContinuousRiskAllocator.WorstCaseLoss(e);
                var effGap = cfg.EffectiveGapFraction(e.Factor, e.Symbol, e.GapFractionQ99, e.CanCrossClose);
                var baseGap = e.CanCrossClose ? e.GapFractionQ99 : 0m;
                if (effGap > baseGap) wcl = checked(wcl + e.VolumeUnits * e.ReferencePrice * e.EurPerUnitPerPrice * (effGap - baseGap));
                held = checked(held + wcl);
                if (string.Equals(e.Factor, c.Factor, StringComparison.Ordinal)) factorUsed = checked(factorUsed + wcl);
                if (e.Kind == CleanSlateExposureKind.Pending) pendingMargin = checked(pendingMargin + e.MarginEur);
            }
            var room = checked(equityEur - floor);
            if (room <= 0m) return "REJECT_EQUITY_AT_OR_BELOW_FLOOR";
            var cGap = cfg.EffectiveGapFraction(c.Factor, c.Symbol, c.GapFractionQ99, c.CanCrossClose);
            var perUnit = (c.StopDistancePrice + c.AdverseSlippagePrice) * c.EurPerUnitPerPrice
                          + (cGap > 0m ? c.ReferencePrice * c.EurPerUnitPerPrice * cGap : 0m)
                          + c.CloseCostPerUnitEur + c.EntryCostPerUnitEur;
            if (perUnit <= 0m) return RejectInvalid;
            var uWcl = (equityEur - held - floor) / perUnit;
            var uFactor = (NativeContinuousRiskAllocator.FactorCapFraction * room - factorUsed) / perUnit;
            var uMargin = c.MarginPerUnitEur == 0m
                ? c.MaxVolumeUnits
                : (NativeContinuousRiskAllocator.MarginCapFraction * equityEur - usedMarginEur - pendingMargin) / c.MarginPerUnitEur;
            if (uWcl < c.MinVolumeUnits) return "REJECT_GRANULARITY_WCL";
            if (uFactor < c.MinVolumeUnits) return "REJECT_FACTOR_CAP";
            if (uMargin < c.MinVolumeUnits) return "REJECT_MARGIN_CAP";
            var wclMin = perUnit * c.MinVolumeUnits;
            if (equityEur - held - wclMin < floor || factorUsed + wclMin > NativeContinuousRiskAllocator.FactorCapFraction * room ||
                (c.MarginPerUnitEur > 0m && usedMarginEur + pendingMargin + c.MarginPerUnitEur * c.MinVolumeUnits >
                    NativeContinuousRiskAllocator.MarginCapFraction * equityEur))
                return "REJECT_ROUNDING_INVARIANT_FAIL_CLOSED";
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or DivideByZeroException) { return RejectDegradedBook; }
        return Feasible;
    }
}
