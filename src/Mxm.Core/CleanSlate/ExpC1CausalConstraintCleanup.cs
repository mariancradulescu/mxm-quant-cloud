// MXM EXP-C1 — Causal Constraint Cleanup (OPT-IN, default OFF; DIRECTOR ask-bvubmb, 2026-12-25).
// One shared Core implementation consumed identically by NativeExecutiveAuthority (Core / Wave2Eval), Mxm.Replay and Mxm.Cloud.
// When the flag is OFF nothing in this file is called on any decision path, so every surface stays byte-identical to main.
// When ON (only on the opt-in path):
//  1. the executive partition prices the min-lot WCL with the REAL candidate stop (not the engine MaxStopFraction 2.5%);
//  2. the gap reserve is the causally observed Q99; the asset-class floor applies only when the causal gap history is
//     missing/insufficient or the holding window crosses an observed session/weekend close (no 2.0% FX floor intraday);
//  3. one per-position WCL cap = the allocator factor cap on the DD room (FactorCapFraction x (E - (Floor+Buffer) x Peak)) and
//     one margin cap = min(allocator MarginCapFraction x E - used margin, broker free margin);
//  4. the execution-time duplicate of the friction/volatility filter is skipped (the signal engine filter is kept).
// Untouched (fail-closed): NativeContinuousRiskAllocator (aggregate Held+Pending WCL vs the 0.70 x peak floor, its own flash-gap
// floor, factor cap, 50% margin cap), DD < 30%, real costs/spread/slippage/swap, NET > 0, EnableCleanSlateExecution = false.
// Deterministic: clock only from closed-bar timestamps; no I/O, no wall clock, no randomness, no capital/symbol/date constant.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>Causal gap profile of one instrument at one decision instant (EXP-C1, opt-in).</summary>
public readonly record struct ExpC1GapProfile(
    decimal ObservedQ99,
    int ObservedGaps,
    decimal ClassFloor,
    bool HistorySufficient,
    bool AlwaysFloor,
    ulong CloseMask0,
    ulong CloseMask1,
    ulong CloseMask2)
{
    /// <summary>True when an observed session/weekend close lies in (decision, decision + horizon] (hour-of-week calendar).</summary>
    public bool CrossesObservedClose(long decisionBarMs, int horizonHours)
    {
        if (horizonHours <= 0) return true; // fail-closed
        if ((CloseMask0 | CloseMask1 | CloseMask2) == 0UL) return false;
        if (horizonHours >= ExpC1CausalConstraintCleanup.HoursPerWeek) return true;
        for (var k = 1; k <= horizonHours; k++)
        {
            var how = ExpC1CausalConstraintCleanup.HourOfWeek(decisionBarMs + k * CleanSlateCausalGapReserve.HourMs);
            if (ExpC1CausalConstraintCleanup.MaskHas(CloseMask0, CloseMask1, CloseMask2, how)) return true;
        }
        return false;
    }

    /// <summary>
    /// EXP-C1 gap reserve fraction: max(class floor, observed Q99) when the history is missing/insufficient, the class is always
    /// floored (24/7 crypto flash gaps) or the holding window crosses an observed close; otherwise the observed Q99 with the
    /// canonical minimum reserve (ContinuousRiskConfig.DefaultMinGapReserveFraction).
    /// </summary>
    public decimal Fraction(long decisionBarMs, int horizonHours)
    {
        var observed = ObservedQ99 > 0m ? ObservedQ99 : 0m;
        if (AlwaysFloor || !HistorySufficient || ObservedGaps <= 0 || CrossesObservedClose(decisionBarMs, horizonHours))
            return Math.Max(ClassFloor, observed);
        return Math.Max(observed, ContinuousRiskConfig.DefaultMinGapReserveFraction);
    }
}

/// <summary>Per-symbol min-lot inputs for the EXP-C1 per-candidate partition (same fields as ExecutiveInstrumentEconomics.FromQuote).</summary>
public sealed record ExpC1InstrumentInputs(
    string Symbol,
    decimal Bid,
    decimal Ask,
    decimal EurPerUnitPerPrice,
    decimal MinVolumeUnits,
    decimal MarginPerUnitEur,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal AdverseSlippagePrice,
    ExpC1GapProfile Gap);

public static class ExpC1CausalConstraintCleanup
{
    /// <summary>Wave2Eval config key (boolean, default false). Replay/Cloud: CleanSlateReplayConfig/CleanSlateCloudConfig.ExpC1CausalConstraintCleanup.</summary>
    public const string ConfigKey = "expC1CausalConstraintCleanup";
    public const string RejectMissingInputs = "REJECT_EXPC1_MISSING_INPUTS";
    public const string RejectMinLotMarginOverUnifiedCap = "REJECT_EXPC1_MIN_LOT_MARGIN_OVER_UNIFIED_MARGIN_CAP";
    public const string RejectInvalidCandidateStop = "REJECT_EXPC1_INVALID_CANDIDATE_STOP";
    public const string RejectCandidateWclOverUnifiedCap = "REJECT_EXPC1_CANDIDATE_MIN_LOT_WCL_OVER_UNIFIED_POSITION_CAP";
    public const int HoursPerWeek = 168;
    /// <summary>1970-01-01T00:00Z was a Thursday: +72 h maps the epoch hour index onto a Monday-based hour of week.</summary>
    private const long EpochThursdayToMondayHours = 72L;

    /// <summary>Monday-based hour of week (0..167) of a UTC timestamp, from the timestamp only (no wall clock).</summary>
    public static int HourOfWeek(long utcMs)
    {
        var h = utcMs >= 0L ? utcMs / CleanSlateCausalGapReserve.HourMs
            : -((-utcMs + CleanSlateCausalGapReserve.HourMs - 1L) / CleanSlateCausalGapReserve.HourMs);
        var r = (h + EpochThursdayToMondayHours) % HoursPerWeek;
        return (int)(r < 0L ? r + HoursPerWeek : r);
    }

    internal static bool MaskHas(ulong m0, ulong m1, ulong m2, int how) => how switch
    {
        < 64 => (m0 & (1UL << how)) != 0UL,
        < 128 => (m1 & (1UL << (how - 64))) != 0UL,
        _ => (m2 & (1UL << (how - 128))) != 0UL,
    };

    private static void MaskSet(ulong[] mask, int how)
    {
        if (how < 64) mask[0] |= 1UL << how;
        else if (how < 128) mask[1] |= 1UL << (how - 64);
        else mask[2] |= 1UL << (how - 128);
    }

    /// <summary>
    /// Passive calendar update: the last bar before an observed gap marks a session/weekend close at its hour of week. The
    /// neighbouring hours are marked too (one-hour DST shift of session times), which only widens the floored window.
    /// </summary>
    internal static void MarkClose(ulong[] mask, long lastBarMsBeforeGap)
    {
        var how = HourOfWeek(lastBarMsBeforeGap);
        MaskSet(mask, how);
        MaskSet(mask, (how + 1) % HoursPerWeek);
        MaskSet(mask, (how + HoursPerWeek - 1) % HoursPerWeek);
    }

    /// <summary>Raw observed Q99 (same rank as Wave2Eval GapQ99, WITHOUT the class floor); 0 when no gap was observed.</summary>
    public static decimal ObservedQ99(IReadOnlyList<decimal> sortedGaps)
    {
        ArgumentNullException.ThrowIfNull(sortedGaps);
        if (sortedGaps.Count == 0) return 0m;
        var rank = (int)Math.Ceiling(0.99 * sortedGaps.Count) - 1;
        if (rank < 0) rank = 0;
        return sortedGaps[Math.Min(rank, sortedGaps.Count - 1)];
    }

    /// <summary>
    /// Builds the causal gap profile at decisionBarMs. sortedGaps/firstSeenMs: the surface's causal gap history (only events
    /// known at decisionBarMs); closeCalendar: the observed close calendar (null = unknown, which floors fail-closed).
    /// History is sufficient only after CleanSlateCausalGapReserve.CanCrossHistoryMs (14 days, existing constant) of
    /// observation with at least one observed gap.
    /// </summary>
    public static ExpC1GapProfile BuildGapProfile(
        IReadOnlyList<decimal> sortedGaps, long firstSeenMs, CleanSlateCausalGapState? closeCalendar, string? wave2AssetClass, long decisionBarMs)
    {
        ArgumentNullException.ThrowIfNull(sortedGaps);
        var cls = CleanSlateCausalGapReserve.NormalizeAssetClass(wave2AssetClass, null);
        var floor = CleanSlateCausalGapReserve.GapFloor(cls);
        var alwaysFloor = string.Equals(cls, "crypto", StringComparison.Ordinal) || closeCalendar is null;
        var sufficient = firstSeenMs != long.MaxValue && firstSeenMs <= decisionBarMs &&
                         decisionBarMs - firstSeenMs >= CleanSlateCausalGapReserve.CanCrossHistoryMs && sortedGaps.Count > 0;
        var m = closeCalendar?.ExpC1CloseMask;
        return new ExpC1GapProfile(ObservedQ99(sortedGaps), sortedGaps.Count, floor, sufficient, alwaysFloor,
            m?[0] ?? 0UL, m?[1] ?? 0UL, m?[2] ?? 0UL);
    }

    /// <summary>Profile from a Core causal gap state (Replay / Cloud / Core paths).</summary>
    public static ExpC1GapProfile BuildGapProfile(CleanSlateCausalGapState? g, string? wave2AssetClass, long decisionBarMs) =>
        g is null
            ? BuildGapProfile(Array.Empty<decimal>(), long.MaxValue, null, wave2AssetClass, decisionBarMs)
            : BuildGapProfile(g.Sorted, g.FirstSeenMs, g, wave2AssetClass, decisionBarMs);

    /// <summary>
    /// Single per-position WCL cap (EUR): the allocator factor cap on the DD room, FactorCapFraction x (E - (FloorFraction +
    /// SafetyBufferFraction) x max(Peak, E)), times an optional DD-throttle multiplier in (0, 1]. Zero (reject) when invalid.
    /// </summary>
    public static decimal UnifiedPositionWclCapEur(decimal equityEur, decimal peakEquityEur, decimal ddThrottleMultiplier = 1m)
    {
        if (equityEur <= 0m || ddThrottleMultiplier <= 0m || ddThrottleMultiplier > 1m) return 0m;
        try
        {
            var peak = Math.Max(peakEquityEur, equityEur);
            var room = equityEur - (NativeContinuousRiskAllocator.FloorFraction + NativeContinuousRiskAllocator.SafetyBufferFraction) * peak;
            return room <= 0m ? 0m : NativeContinuousRiskAllocator.FactorCapFraction * room * ddThrottleMultiplier;
        }
        catch (OverflowException) { return 0m; }
    }

    /// <summary>Single margin headroom (EUR): min(MarginCapFraction x E - used margin, broker free margin), never negative.</summary>
    public static decimal UnifiedMarginHeadroomEur(decimal equityEur, decimal usedMarginEur, decimal? brokerFreeMarginEur = null)
    {
        if (equityEur <= 0m || usedMarginEur < 0m) return 0m;
        try
        {
            var cap = NativeContinuousRiskAllocator.MarginCapFraction * equityEur - usedMarginEur;
            var free = brokerFreeMarginEur ?? (equityEur - usedMarginEur);
            var h = Math.Min(cap, free);
            return h > 0m ? h : 0m;
        }
        catch (OverflowException) { return 0m; }
    }

    /// <summary>Min-lot WCL (EUR) of one candidate: FromQuote formula with the REAL candidate stop and the EXP-C1 gap reserve.</summary>
    public static decimal CandidateMinLotWclEur(ExpC1InstrumentInputs i, double candidateStopFraction, long decisionBarMs, int horizonHours)
    {
        ArgumentNullException.ThrowIfNull(i);
        if (!IsValidStop(candidateStopFraction)) return 0m;
        var gap = i.Gap.Fraction(decisionBarMs, horizonHours);
        var e = ExecutiveInstrumentEconomics.FromQuote(i.Symbol, i.Bid, i.Ask, i.EurPerUnitPerPrice, i.MinVolumeUnits, i.MarginPerUnitEur,
            i.EntryCostPerUnitEur, i.CloseCostPerUnitEur, i.AdverseSlippagePrice, gap, (decimal)candidateStopFraction);
        return e.MinLotWorstCaseLossEur;
    }

    /// <summary>Candidate stop must be finite, positive and below the allocator geometry bound.</summary>
    public static bool IsValidStop(double stopFraction) =>
        double.IsFinite(stopFraction) && stopFraction > 0d &&
        (decimal)stopFraction < NativeContinuousRiskAllocator.MaxStopDistanceFractionOfReferencePrice;

    /// <summary>Eligibility config of the EXP-C1 path: one margin cap (per-symbol = total = allocator cap) and the unified WCL cap.</summary>
    public static DynamicUniverseEligibilityConfig ApplyToEligibility(DynamicUniverseEligibilityConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        return cfg with
        {
            MaxMarginFractionPerSymbol = NativeContinuousRiskAllocator.MarginCapFraction,
            MaxTotalMarginFraction = NativeContinuousRiskAllocator.MarginCapFraction,
            ExpC1UnifiedPositionWclCap = true,
        };
    }

    /// <summary>Builds the EXP-C1 inputs of one symbol (shared by every surface).</summary>
    public static ExpC1InstrumentInputs BuildInputs(
        string symbol, decimal bid, decimal ask, decimal eurPerUnitPerPrice, decimal minVolumeUnits, decimal marginPerUnitEur,
        decimal entryCostPerUnitEur, decimal closeCostPerUnitEur, decimal adverseSlippagePrice, ExpC1GapProfile gap) =>
        new(symbol, bid, ask, eurPerUnitPerPrice, minVolumeUnits, marginPerUnitEur, entryCostPerUnitEur, closeCostPerUnitEur,
            adverseSlippagePrice, gap);

    /// <summary>
    /// EXP-C1 symbol partition: validity checks as UniversePartition.Compute, then ONE margin check against the unified margin
    /// headroom. The WCL check is per candidate (real stop), see <see cref="EvaluateCandidate"/>.
    /// </summary>
    public static UniversePartition ComputePartition(ExecutiveSnapshot snapshot, IEnumerable<string> informationalSymbols)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(informationalSymbols);
        var info = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var s in informationalSymbols)
            if (!string.IsNullOrWhiteSpace(s)) info.Add(s);
        var infoList = new List<string>(info);
        var exec = new List<string>();
        var excl = new List<UniverseExclusion>();
        var headroom = UnifiedMarginHeadroomEur(snapshot.EquityEur, snapshot.ExpC1UsedMarginEur, snapshot.ExpC1BrokerFreeMarginEur);
        foreach (var s in infoList)
        {
            string? reason = null;
            if (snapshot.EquityEur <= 0m) reason = UniversePartition.RejectInvalidEquity;
            else if (snapshot.Economics is null || !snapshot.Economics.TryGetValue(s, out var e)) reason = UniversePartition.RejectMissingEconomics;
            else if (snapshot.ExpC1Inputs is null || !snapshot.ExpC1Inputs.ContainsKey(s)) reason = RejectMissingInputs;
            else if (e.MinLotMarginEur <= 0m) reason = UniversePartition.RejectNonPositiveMargin;
            else if (e.MinLotWorstCaseLossEur <= 0m) reason = UniversePartition.RejectNonPositiveWcl;
            else if (e.MinLotMarginEur > headroom) reason = RejectMinLotMarginOverUnifiedCap;
            if (reason is null) exec.Add(s);
            else excl.Add(new UniverseExclusion(s, reason));
        }
        return new UniversePartition(snapshot.EquityEur, infoList, exec, excl);
    }

    /// <summary>Per-candidate EXP-C1 WCL check (real stop, causal gap) against the single per-position cap.</summary>
    public static bool EvaluateCandidate(ExecutiveSnapshot snapshot, CausalRlsSignalCandidate candidate, out decimal minLotWclEur, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(candidate);
        minLotWclEur = 0m;
        if (snapshot.ExpC1Inputs is null || !snapshot.ExpC1Inputs.TryGetValue(candidate.Symbol, out var inp))
        { reason = RejectMissingInputs; return false; }
        if (!IsValidStop(candidate.StopDistanceFraction)) { reason = RejectInvalidCandidateStop; return false; }
        minLotWclEur = CandidateMinLotWclEur(inp, candidate.StopDistanceFraction, snapshot.DecisionTimeUtcMs, candidate.HorizonHours);
        if (minLotWclEur <= 0m) { reason = UniversePartition.RejectNonPositiveWcl; return false; }
        var cap = UnifiedPositionWclCapEur(snapshot.EquityEur, snapshot.ExpC1PeakEquityEur > 0m ? snapshot.ExpC1PeakEquityEur : snapshot.EquityEur);
        if (minLotWclEur > cap) { reason = RejectCandidateWclOverUnifiedCap; return false; }
        reason = null;
        return true;
    }

    /// <summary>Unified caps for the Wave2Eval two-tier gate: both tiers collapse onto the single per-position cap (DD throttle kept).</summary>
    public static TwoTierRiskCaps UnifiedTwoTierCaps(decimal equityEur, decimal peakEquityEur, decimal ddThrottleMultiplier)
    {
        var cap = UnifiedPositionWclCapEur(equityEur, peakEquityEur, ddThrottleMultiplier);
        return cap > 0m ? new TwoTierRiskCaps(cap, cap, true) : new TwoTierRiskCaps(0m, 0m, false);
    }
}
