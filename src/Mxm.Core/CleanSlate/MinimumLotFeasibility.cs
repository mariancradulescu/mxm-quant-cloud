// IA-1283-m2 (D2 research feed only): read-only minimum-lot feasibility under the allocator's granularity caps.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>
/// READ-ONLY check that the broker minimum lot of a candidate passes the SAME granularity caps that
/// NativeContinuousRiskAllocator.Evaluate applies after its edge test (REJECT_GRANULARITY_WCL, REJECT_REENTRY_RESERVE,
/// REJECT_MARGIN_CAP and the rounding invariant; Val 1C: the fixed factor cap is retired, the re-entry reserve R and its single
/// empty-book minimum-lot exception are applied exactly as in Evaluate), with the same book WCL (asset-class gap floor included), floor and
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
        var held = 0m; var pendingMargin = 0m;
        try
        {
            foreach (var e in book)
            {
                if (e is null || e.CloseCostEur < 0m || e.EntryCostEur < 0m || e.MarginEur < 0m) return RejectDegradedBook;
                var wcl = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(cfg, e); // Wave 1A m2: single Core authority
                held = checked(held + wcl);
                if (e.Kind == CleanSlateExposureKind.Pending) pendingMargin = checked(pendingMargin + e.MarginEur);
            }
            var room = checked(equityEur - floor);
            if (room <= 0m) return "REJECT_EQUITY_AT_OR_BELOW_FLOOR";
            var perUnit = NativeContinuousRiskAllocator.CandidateWorstCaseLossEur(cfg, c, 1m); // Wave 1A m2: allocator per-unit WCL
            if (perUnit <= 0m) return RejectInvalid;
            var uWcl = (equityEur - held - floor) / perUnit;
            // Val 1C: the same reserve as Evaluate (R = ReentryReserveLots x WCL_min); the empty-book re-entry is admitted against F.
            var reserve = book.Count == 0 ? 0m : NativeContinuousRiskAllocator.ReentryReserveEur(cfg, c);
            var uReserve = (equityEur - held - floor - reserve) / perUnit;
            var uMargin = c.MarginPerUnitEur == 0m
                ? c.MaxVolumeUnits
                : (NativeContinuousRiskAllocator.MarginCapFraction * equityEur - usedMarginEur - pendingMargin) / c.MarginPerUnitEur;
            if (uWcl < c.MinVolumeUnits) return "REJECT_GRANULARITY_WCL";
            if (uReserve < c.MinVolumeUnits) return NativeContinuousRiskAllocator.RejectReentryReserve;
            if (uMargin < c.MinVolumeUnits) return "REJECT_MARGIN_CAP";
            var wclMin = perUnit * c.MinVolumeUnits;
            if (equityEur - held - wclMin < floor + reserve ||
                (c.MarginPerUnitEur > 0m && usedMarginEur + pendingMargin + c.MarginPerUnitEur * c.MinVolumeUnits >
                    NativeContinuousRiskAllocator.MarginCapFraction * equityEur))
                return "REJECT_ROUNDING_INVARIANT_FAIL_CLOSED";
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or DivideByZeroException) { return RejectDegradedBook; }
        return Feasible;
    }
}
