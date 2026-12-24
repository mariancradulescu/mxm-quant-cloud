// MXM P0.1: Stateless Historical Floating Peak (MFE) Reconstructor + Fail-Closed Coverage Gate.
//
// Reconstructs a mathematically guaranteed conservative upper bound on historical unitized NAV HWM
// across closed historical trades, currently open positions, broker cash-flow transactions (including
// Transaction.MaxEquity floors), and bounded M1 historical bars (+ optional tick slices + cross FX->EUR bars).
//
// Guarantees:
//   * Pure decimal arithmetic, ZERO I/O, ZERO LocalStorage, ZERO broker SDK dependencies.
//   * Long MFE on Bid-only M1 bars uses Bar.High (exact achievable Bid peak).
//   * Short MFE on Bid-only M1 bars uses Bar.Low (guaranteed conservative upper bound since Bid Low <= Ask Low).
//   * Optional tick slices refine Long to max(Bid) and Short to min(Ask) when covering the bucket.
//   * Concurrent overlapping positions are summed on shared M1 sub-segments with exact causal Balance/Units
//     across intra-minute cash flows and deals (R1-M2: zero phantom NAV peaks).
//   * Fail-closed coverage gate (R1-B1): emits HISTORICAL_PEAK_COVERAGE_GAP (CanOpenNewRisk = false) on
//     ServerFirstBarOpenTime > EntryTime, IsTruncated, earliest loaded bar > EntryTime, latest loaded bar < CloseTime,
//     missing FX bars, or internal weekday M1 bar gaps.
//   * Transaction.MaxEquity floor uses max(unitsBefore, unitsAfter) to prevent post-deposit phantom NAV (R1-m1).
//   * Full round-trip commission deduction matches Replay intrabar liquidation equity 100% (R1-m3).
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record HistoricalPositionInterval(
    string PositionId,
    string Symbol,
    int Direction,
    decimal VolumeUnits,
    long EntryTimeUtcMs,
    long? ClosingTimeUtcMs,
    decimal EntryPrice,
    decimal? ClosingPrice = null,
    decimal CommissionsEur = 0m,
    decimal SwapEur = 0m);

public sealed record HistoricalM1Bar(
    long OpenTimeUtcMs,
    decimal High,
    decimal Low,
    decimal Close);

public sealed record HistoricalTickPoint(
    long TimestampUtcMs,
    decimal Bid,
    decimal Ask);

public sealed record MarketTradingSessionUtc(
    DayOfWeek StartDay,
    TimeSpan StartTimeUtc,
    DayOfWeek EndDay,
    TimeSpan EndTimeUtc);

public sealed record MarketClosedIntervalUtc(
    long StartUtcMs,
    long EndUtcMs);

/// <summary>
/// Pure deterministic MarketHours schedule DTO (R2-m1), populated in Cloud from Symbol.MarketHours.Sessions.
/// Distinguishes genuine scheduled market closures / maintenance breaks / holidays from mid-session M1 bar gaps.
/// </summary>
public sealed record MarketHoursSchedule(
    IReadOnlyList<MarketTradingSessionUtc> WeeklySessionsUtc,
    IReadOnlyList<MarketClosedIntervalUtc>? HolidaysUtc = null)
{
    private const long WeekMinutes = 7L * 24L * 60L;

    public bool IsMarketOpen(long minuteUtcMs)
    {
        if (HolidaysUtc is { Count: > 0 })
        {
            for (var i = 0; i < HolidaysUtc.Count; i++)
            {
                var h = HolidaysUtc[i];
                if (h is not null && minuteUtcMs >= h.StartUtcMs && minuteUtcMs < h.EndUtcMs)
                    return false;
            }
        }

        if (WeeklySessionsUtc is null || WeeklySessionsUtc.Count == 0)
            return true;

        var dto = DateTimeOffset.FromUnixTimeMilliseconds(minuteUtcMs);
        var weekMinute = ((long)dto.DayOfWeek * 1440L) + (dto.Hour * 60L) + dto.Minute;

        for (var i = 0; i < WeeklySessionsUtc.Count; i++)
        {
            var s = WeeklySessionsUtc[i];
            if (s is null) continue;
            var startMin = ((long)s.StartDay * 1440L) + (long)s.StartTimeUtc.TotalMinutes;
            var endMin = ((long)s.EndDay * 1440L) + (long)s.EndTimeUtc.TotalMinutes;
            if (startMin == endMin)
                return true; // 24/7 continuous session
            if (startMin < endMin)
            {
                if (weekMinute >= startMin && weekMinute < endMin)
                    return true;
            }
            else
            {
                // Wraps across Saturday 23:59 -> Sunday 00:00 boundary
                if (weekMinute >= startMin || weekMinute < endMin)
                    return true;
            }
        }

        return false;
    }
}

public sealed record HistoricalSymbolCoverage(
    string Symbol,
    long? ServerFirstBarOpenTimeUtcMs,
    IReadOnlyList<HistoricalM1Bar> Bars,
    IReadOnlyList<HistoricalTickPoint>? Ticks = null,
    string? FxToEurSymbol = null,
    bool FxInvert = false,
    bool IsQuoteEur = false,
    bool IsTruncated = false,
    MarketHoursSchedule? MarketHours = null,
    string? FxLeg2ToEurSymbol = null,
    bool FxLeg2Invert = false);

public sealed record HistoricalTransactionFloor(
    long TransactionId,
    long TimestampUtcMs,
    decimal? MaxEquityEur,
    decimal? MinEquityEur = null);

public sealed record HistoricalFloatingPeakInput(
    OperationalCapitalMode Mode,
    decimal InitialBalanceEur,
    IReadOnlyList<BrokerCashFlowTransaction> OrderedCashFlows,
    IReadOnlyList<BrokerRealizedDeal> OrderedDeals,
    IReadOnlyList<HistoricalPositionInterval> Positions,
    IReadOnlyDictionary<string, HistoricalSymbolCoverage> SymbolCoverage,
    long AsOfUtcMs,
    decimal CurrentEquityEur,
    IReadOnlyList<HistoricalTransactionFloor>? TransactionFloors = null,
    IReadOnlyList<CashFlowExposureWindow>? ExposureWindows = null,
    Func<BrokerCashFlowTransaction, PreCashFlowEquityInterval?>? PreEquityIntervalResolver = null,
    // IA-1285-M3 (TEAM_DIRECTION_2026-12-24_2337): optional bar period (e.g. H1 = 3_600_000 ms) of the Replay intrabar floating peak.
    // When set, a second pass bounds every bar window by the SUM of each active position's per-bar floating maximum (Replay
    // ObserveIntrabarFloatingPeak: Long at Bar.High, Short at the bar low), on top of the shared-minute pass. Null = unchanged behaviour.
    long? IntrabarBarPeriodMs = null);

public sealed record HistoricalFloatingPeakResult(
    bool IsValid,
    bool HasCoverageGap,
    bool CanOpenNewRisk,
    string? FailureReason,
    decimal PeakNavPerUnit,
    decimal MaxObservedFloatingUpperBoundNavPerUnit,
    decimal MaxObservedFloatingUpperBoundEquityEur,
    long? PeakBucketUtcMs,
    int EvaluatedBuckets,
    int CoveredPositions,
    IReadOnlyList<string> CoverageGaps);

public static class HistoricalFloatingPeakReconstructor
{
    public const long MinuteMs = 60_000L;
    public const string CoverageGapPrefix = "HISTORICAL_PEAK_COVERAGE_GAP";

    private sealed record TimelineCheckpoint(
        long TimestampUtcMs,
        bool IsDeal,
        decimal BalanceBeforeEur,
        decimal UnitsBefore,
        decimal BalanceAfterEur,
        decimal UnitsAfter);

    public static HistoricalFloatingPeakResult Reconstruct(HistoricalFloatingPeakInput input)
    {
        if (input is null)
            return Fail("HISTORICAL_PEAK_INPUT_NULL");
        if (input.InitialBalanceEur <= 0m)
            return Fail("HISTORICAL_PEAK_NON_POSITIVE_INITIAL_BALANCE");
        if (input.CurrentEquityEur <= 0m)
            return Fail("HISTORICAL_PEAK_NON_POSITIVE_CURRENT_EQUITY");
        if (input.AsOfUtcMs < 0L)
            return Fail("HISTORICAL_PEAK_NEGATIVE_ASOF");
        if (input.OrderedCashFlows is null || input.OrderedDeals is null || input.Positions is null || input.SymbolCoverage is null)
            return Fail("HISTORICAL_PEAK_COLLECTION_NULL");

        // 1. Replay ordered cash flows and deals to build exact unitized NAV timeline checkpoints.
        CashFlowAdjustedPeakEngine baseEngine;
        var checkpoints = new List<TimelineCheckpoint>(input.OrderedCashFlows.Count + input.OrderedDeals.Count + 1);
        var txUnitsBounds = new Dictionary<long, (decimal Before, decimal After)>();
        try
        {
            baseEngine = new CashFlowAdjustedPeakEngine(input.Mode, input.InitialBalanceEur, "HIST_FLOATING_PEAK_BASE");
            var sortedCfs = new List<BrokerCashFlowTransaction>(input.OrderedCashFlows);
            sortedCfs.Sort(static (a, b) =>
            {
                var cmp = a.TimestampUtcMs.CompareTo(b.TimestampUtcMs);
                return cmp != 0 ? cmp : a.TransactionId.CompareTo(b.TransactionId);
            });

            var sortedDeals = new List<BrokerRealizedDeal>(input.OrderedDeals);
            sortedDeals.Sort(static (a, b) =>
            {
                var cmp = a.TimestampUtcMs.CompareTo(b.TimestampUtcMs);
                if (cmp != 0) return cmp;
                cmp = a.AfterSameTimestampCashFlows.CompareTo(b.AfterSameTimestampCashFlows);
                return cmp != 0 ? cmp : a.DealId.CompareTo(b.DealId);
            });

            var cfIdx = 0;
            var dealIdx = 0;
            while (cfIdx < sortedCfs.Count || dealIdx < sortedDeals.Count)
            {
                var nextCfTs = cfIdx < sortedCfs.Count ? sortedCfs[cfIdx].TimestampUtcMs : long.MaxValue;
                var nextDealTs = dealIdx < sortedDeals.Count ? sortedDeals[dealIdx].TimestampUtcMs : long.MaxValue;
                var nextTs = Math.Min(nextCfTs, nextDealTs);

                while (dealIdx < sortedDeals.Count &&
                       sortedDeals[dealIdx].TimestampUtcMs == nextTs &&
                       !sortedDeals[dealIdx].AfterSameTimestampCashFlows)
                {
                    var balBefore = baseEngine.RealizedBalanceEur;
                    var uBefore = baseEngine.Units;
                    var d = sortedDeals[dealIdx++];
                    // Gate 1: peak-neutral when another exposure is demonstrably open at the deal moment.
                    if (input.ExposureWindows is not null &&
                        CashFlowExposureWitness.OtherExposureDemonstratedAtDeal(input.ExposureWindows, d.TimestampUtcMs, d.AfterSameTimestampCashFlows))
                        baseEngine.ApplyRealizedDealPeakNeutral(d);
                    else
                        baseEngine.ApplyRealizedDeal(d, 0m);
                    checkpoints.Add(new TimelineCheckpoint(d.TimestampUtcMs, true, balBefore, uBefore, baseEngine.RealizedBalanceEur, baseEngine.Units));
                }

                while (cfIdx < sortedCfs.Count && sortedCfs[cfIdx].TimestampUtcMs == nextTs)
                {
                    var balBefore = baseEngine.RealizedBalanceEur;
                    var uBefore = baseEngine.Units;
                    var cf = sortedCfs[cfIdx++];
                    // Gate 1: floating 0 only when absence of exposure at the cash-flow moment is demonstrated.
                    if (cf.PreCashFlowEquityEur is null && input.ExposureWindows is not null &&
                        CashFlowExposureWitness.ExposureNotExcludedAtCashFlow(input.ExposureWindows, cf.TimestampUtcMs))
                        baseEngine.ApplyCashFlowWithUnknownPreEquityResolved(cf, input.PreEquityIntervalResolver?.Invoke(cf));
                    else
                        baseEngine.ApplyCashFlow(cf, 0m);
                    txUnitsBounds[cf.TransactionId] = (uBefore, baseEngine.Units);
                    checkpoints.Add(new TimelineCheckpoint(cf.TimestampUtcMs, false, balBefore, uBefore, baseEngine.RealizedBalanceEur, baseEngine.Units));
                }

                while (dealIdx < sortedDeals.Count &&
                       sortedDeals[dealIdx].TimestampUtcMs == nextTs &&
                       sortedDeals[dealIdx].AfterSameTimestampCashFlows)
                {
                    var balBefore = baseEngine.RealizedBalanceEur;
                    var uBefore = baseEngine.Units;
                    var d = sortedDeals[dealIdx++];
                    // Gate 1: peak-neutral when another exposure is demonstrably open at the deal moment.
                    if (input.ExposureWindows is not null &&
                        CashFlowExposureWitness.OtherExposureDemonstratedAtDeal(input.ExposureWindows, d.TimestampUtcMs, d.AfterSameTimestampCashFlows))
                        baseEngine.ApplyRealizedDealPeakNeutral(d);
                    else
                        baseEngine.ApplyRealizedDeal(d, 0m);
                    checkpoints.Add(new TimelineCheckpoint(d.TimestampUtcMs, true, balBefore, uBefore, baseEngine.RealizedBalanceEur, baseEngine.Units));
                }
            }

            baseEngine.ObserveEquity(input.CurrentEquityEur);
        }
        catch (Exception ex)
        {
            return Fail($"HISTORICAL_PEAK_TIMELINE_FAILED:{ex.Message}");
        }

        decimal peakNav = baseEngine.PeakNavPerUnit;
        decimal maxFloatingNav = baseEngine.PeakNavPerUnit;
        decimal maxFloatingEquity = checked(baseEngine.PeakNavPerUnit * baseEngine.Units);
        long? peakBucket = null;

        // 2. Incorporate conservative Transaction.MaxEquity floors (R1-m1: use max(unitsBefore, unitsAfter)
        //    so post-deposit MaxEquity is never divided by pre-deposit unit count).
        if (input.TransactionFloors is not null)
        {
            for (var i = 0; i < input.TransactionFloors.Count; i++)
            {
                var floor = input.TransactionFloors[i];
                if (floor is null || !floor.MaxEquityEur.HasValue || floor.MaxEquityEur.Value <= 0m)
                    continue;

                decimal unitsForTx;
                if (txUnitsBounds.TryGetValue(floor.TransactionId, out var bounds))
                {
                    unitsForTx = Math.Max(bounds.Before, bounds.After);
                }
                else
                {
                    (_, var uBefore) = GetStateAtOrBefore(input.InitialBalanceEur, checkpoints, floor.TimestampUtcMs, inclusive: false);
                    (_, var uAfter) = GetStateAtOrBefore(input.InitialBalanceEur, checkpoints, floor.TimestampUtcMs, inclusive: true);
                    unitsForTx = Math.Max(uBefore, uAfter);
                }

                if (unitsForTx > 0m)
                {
                    var floorNav = floor.MaxEquityEur.Value / unitsForTx;
                    if (floorNav > peakNav)
                    {
                        peakNav = floorNav;
                        maxFloatingNav = Math.Max(maxFloatingNav, floorNav);
                        maxFloatingEquity = Math.Max(maxFloatingEquity, floor.MaxEquityEur.Value);
                    }
                }
            }
        }

        if (input.Positions.Count == 0)
        {
            return new HistoricalFloatingPeakResult(
                IsValid: true,
                HasCoverageGap: false,
                CanOpenNewRisk: true,
                FailureReason: null,
                PeakNavPerUnit: peakNav,
                MaxObservedFloatingUpperBoundNavPerUnit: maxFloatingNav,
                MaxObservedFloatingUpperBoundEquityEur: maxFloatingEquity,
                PeakBucketUtcMs: null,
                EvaluatedBuckets: 0,
                CoveredPositions: 0,
                CoverageGaps: Array.Empty<string>());
        }

        // 3. Index bars per symbol by floored M1 open timestamp and track actual loaded bounds [min, max].
        var barMapBySymbol = new Dictionary<string, Dictionary<long, HistoricalM1Bar>>(StringComparer.Ordinal);
        var loadedBoundsBySymbol = new Dictionary<string, (long MinBucket, long MaxBucket)>(StringComparer.Ordinal);
        foreach (var kv in input.SymbolCoverage)
        {
            var cov = kv.Value;
            if (cov is null || cov.Bars is null)
                continue;
            var map = new Dictionary<long, HistoricalM1Bar>(cov.Bars.Count);
            long minB = long.MaxValue;
            long maxB = long.MinValue;
            for (var i = 0; i < cov.Bars.Count; i++)
            {
                var b = cov.Bars[i];
                if (b is null || b.OpenTimeUtcMs < 0L || b.High <= 0m || b.Low <= 0m || b.High < b.Low || b.Close <= 0m)
                    continue;
                var bucket = FloorToMinute(b.OpenTimeUtcMs);
                map[bucket] = b;
                if (bucket < minB) minB = bucket;
                if (bucket > maxB) maxB = bucket;
            }
            barMapBySymbol[kv.Key] = map;
            if (map.Count > 0)
                loadedBoundsBySymbol[kv.Key] = (minB, maxB);
        }

        var gaps = new List<string>();
        var bucketSet = new SortedSet<long>();
        var validatedPositions = new List<(HistoricalPositionInterval Pos, long StartBucket, long EndBucket, HistoricalSymbolCoverage Cov, HistoricalSymbolCoverage? FxCov, HistoricalSymbolCoverage? FxLeg2Cov)>();

        for (var i = 0; i < input.Positions.Count; i++)
        {
            var pos = input.Positions[i];
            if (pos is null || string.IsNullOrWhiteSpace(pos.Symbol) ||
                (pos.Direction != 1 && pos.Direction != -1) ||
                pos.VolumeUnits <= 0m || pos.EntryPrice <= 0m || pos.EntryTimeUtcMs < 0L)
            {
                gaps.Add($"INVALID_POSITION:{pos?.PositionId ?? i.ToString()}");
                continue;
            }

            var endTs = pos.ClosingTimeUtcMs ?? input.AsOfUtcMs;
            if (endTs < pos.EntryTimeUtcMs)
            {
                gaps.Add($"INVALID_POSITION_WINDOW:{pos.PositionId}");
                continue;
            }

            var startBucket = FloorToMinute(pos.EntryTimeUtcMs);
            var endBucket = FloorToMinute(endTs);

            if (!input.SymbolCoverage.TryGetValue(pos.Symbol, out var cov) || cov is null)
            {
                gaps.Add($"MISSING_SYMBOL_COVERAGE:{pos.Symbol}:{pos.PositionId}");
                continue;
            }

            if (cov.IsTruncated)
            {
                gaps.Add($"TRUNCATED_HISTORY:{pos.Symbol}:{pos.PositionId}");
                continue;
            }

            if (!cov.ServerFirstBarOpenTimeUtcMs.HasValue || cov.ServerFirstBarOpenTimeUtcMs.Value > pos.EntryTimeUtcMs)
            {
                gaps.Add($"SERVER_FIRST_BAR_AFTER_ENTRY:{pos.Symbol}:{pos.PositionId}");
                continue;
            }

            if (!barMapBySymbol.TryGetValue(pos.Symbol, out var symBars) || symBars.Count == 0 ||
                !loadedBoundsBySymbol.TryGetValue(pos.Symbol, out var symBounds))
            {
                gaps.Add($"NO_BARS_FOR_SYMBOL:{pos.Symbol}:{pos.PositionId}");
                continue;
            }

            // R1-B1: Verify actual loaded bars span [startBucket, endBucket] (eliminates W2 silent truncation bypass).
            if (symBounds.MinBucket > startBucket)
            {
                gaps.Add($"LOADED_FIRST_BAR_AFTER_ENTRY:{pos.Symbol}:{pos.PositionId}");
                continue;
            }
            if (symBounds.MaxBucket < endBucket)
            {
                gaps.Add($"LOADED_LAST_BAR_BEFORE_END:{pos.Symbol}:{pos.PositionId}");
                continue;
            }

            HistoricalSymbolCoverage? fxCov = null;
            Dictionary<long, HistoricalM1Bar>? fxBars = null;
            HistoricalSymbolCoverage? fxLeg2Cov = null;
            Dictionary<long, HistoricalM1Bar>? fxLeg2Bars = null;
            if (!cov.IsQuoteEur)
            {
                if (string.IsNullOrWhiteSpace(cov.FxToEurSymbol) ||
                    !input.SymbolCoverage.TryGetValue(cov.FxToEurSymbol, out fxCov) ||
                    fxCov is null)
                {
                    gaps.Add($"MISSING_FX_COVERAGE:{cov.FxToEurSymbol ?? "NULL"}:{pos.PositionId}");
                    continue;
                }
                if (fxCov.IsTruncated)
                {
                    gaps.Add($"FX_TRUNCATED_HISTORY:{cov.FxToEurSymbol}:{pos.PositionId}");
                    continue;
                }
                if (!fxCov.ServerFirstBarOpenTimeUtcMs.HasValue || fxCov.ServerFirstBarOpenTimeUtcMs.Value > pos.EntryTimeUtcMs)
                {
                    gaps.Add($"FX_SERVER_FIRST_BAR_AFTER_ENTRY:{cov.FxToEurSymbol}:{pos.PositionId}");
                    continue;
                }
                if (!barMapBySymbol.TryGetValue(cov.FxToEurSymbol, out fxBars) || fxBars.Count == 0 ||
                    !loadedBoundsBySymbol.TryGetValue(cov.FxToEurSymbol, out var fxBounds))
                {
                    gaps.Add($"NO_FX_BARS:{cov.FxToEurSymbol}:{pos.PositionId}");
                    continue;
                }
                if (fxBounds.MinBucket > startBucket)
                {
                    gaps.Add($"FX_LOADED_FIRST_BAR_AFTER_ENTRY:{cov.FxToEurSymbol}:{pos.PositionId}");
                    continue;
                }
                if (fxBounds.MaxBucket < endBucket)
                {
                    gaps.Add($"FX_LOADED_LAST_BAR_BEFORE_END:{cov.FxToEurSymbol}:{pos.PositionId}");
                    continue;
                }

                // R2-m2: Optional 2nd FX hop (e.g. Quote -> USD -> EUR) validation (fail-closed if incomplete).
                if (!string.IsNullOrWhiteSpace(cov.FxLeg2ToEurSymbol))
                {
                    if (!input.SymbolCoverage.TryGetValue(cov.FxLeg2ToEurSymbol, out fxLeg2Cov) || fxLeg2Cov is null)
                    {
                        gaps.Add($"MISSING_FX_LEG2_COVERAGE:{cov.FxLeg2ToEurSymbol}:{pos.PositionId}");
                        continue;
                    }
                    if (fxLeg2Cov.IsTruncated)
                    {
                        gaps.Add($"FX_LEG2_TRUNCATED_HISTORY:{cov.FxLeg2ToEurSymbol}:{pos.PositionId}");
                        continue;
                    }
                    if (!fxLeg2Cov.ServerFirstBarOpenTimeUtcMs.HasValue || fxLeg2Cov.ServerFirstBarOpenTimeUtcMs.Value > pos.EntryTimeUtcMs)
                    {
                        gaps.Add($"FX_LEG2_SERVER_FIRST_BAR_AFTER_ENTRY:{cov.FxLeg2ToEurSymbol}:{pos.PositionId}");
                        continue;
                    }
                    if (!barMapBySymbol.TryGetValue(cov.FxLeg2ToEurSymbol, out fxLeg2Bars) || fxLeg2Bars.Count == 0 ||
                        !loadedBoundsBySymbol.TryGetValue(cov.FxLeg2ToEurSymbol, out var fx2Bounds))
                    {
                        gaps.Add($"NO_FX_LEG2_BARS:{cov.FxLeg2ToEurSymbol}:{pos.PositionId}");
                        continue;
                    }
                    if (fx2Bounds.MinBucket > startBucket)
                    {
                        gaps.Add($"FX_LEG2_LOADED_FIRST_BAR_AFTER_ENTRY:{cov.FxLeg2ToEurSymbol}:{pos.PositionId}");
                        continue;
                    }
                    if (fx2Bounds.MaxBucket < endBucket)
                    {
                        gaps.Add($"FX_LEG2_LOADED_LAST_BAR_BEFORE_END:{cov.FxLeg2ToEurSymbol}:{pos.PositionId}");
                        continue;
                    }
                }
            }

            // R1-B1 + R2-m1: Verify continuous in-session M1 coverage across [startBucket, endBucket]
            // (using MarketHours schedule when provided, or weekend close window fallback) and FX coverage
            // (1-hop or 2-hop) on every active symbol bar.
            var foundAnyBar = false;
            var hasGap = false;
            for (var b = startBucket; b <= endBucket; b += MinuteMs)
            {
                if (!symBars.ContainsKey(b))
                {
                    var isScheduledClosure = cov.MarketHours is not null
                        ? !cov.MarketHours.IsMarketOpen(b)
                        : IsWeekendCloseMinute(b);
                    if (!isScheduledClosure)
                    {
                        gaps.Add($"INTERNAL_BAR_GAP:{pos.Symbol}:{b}:{pos.PositionId}");
                        hasGap = true;
                        break;
                    }
                    continue;
                }
                foundAnyBar = true;
                if (fxBars is not null && !fxBars.ContainsKey(b))
                {
                    gaps.Add($"MISSING_FX_BAR:{cov.FxToEurSymbol}:{b}:{pos.PositionId}");
                    hasGap = true;
                    break;
                }
                if (fxLeg2Bars is not null && !fxLeg2Bars.ContainsKey(b))
                {
                    gaps.Add($"MISSING_FX_LEG2_BAR:{cov.FxLeg2ToEurSymbol}:{b}:{pos.PositionId}");
                    hasGap = true;
                    break;
                }
                bucketSet.Add(b);
            }

            if (hasGap)
                continue;

            if (!foundAnyBar)
            {
                gaps.Add($"NO_BARS_IN_POSITION_INTERVAL:{pos.Symbol}:{pos.PositionId}");
                continue;
            }

            validatedPositions.Add((pos, startBucket, endBucket, cov, fxCov, fxLeg2Cov));
        }

        if (gaps.Count > 0)
        {
            return new HistoricalFloatingPeakResult(
                IsValid: false,
                HasCoverageGap: true,
                CanOpenNewRisk: false,
                FailureReason: $"{CoverageGapPrefix}:{string.Join(";", gaps)}",
                PeakNavPerUnit: peakNav,
                MaxObservedFloatingUpperBoundNavPerUnit: maxFloatingNav,
                MaxObservedFloatingUpperBoundEquityEur: maxFloatingEquity,
                PeakBucketUtcMs: peakBucket,
                EvaluatedBuckets: 0,
                CoveredPositions: validatedPositions.Count,
                CoverageGaps: gaps.ToArray());
        }

        // 4. Evaluate shared M1 buckets with sub-segment splitting on intra-minute cash flows / entries / exits
        //    so Balance & Units are always causally exact (R1-M2: eliminates W5 phantom NAV peak).
        var evaluatedBuckets = 0;
        try
        {
            foreach (var bucket in bucketSet)
            {
                var bucketEnd = bucket + MinuteMs;
                var segPoints = new SortedSet<long> { bucket };

                for (var c = 0; c < checkpoints.Count; c++)
                {
                    var cpTs = checkpoints[c].TimestampUtcMs;
                    if (cpTs > bucket && cpTs < bucketEnd)
                        segPoints.Add(cpTs);
                }
                for (var i = 0; i < validatedPositions.Count; i++)
                {
                    var pos = validatedPositions[i].Pos;
                    if (pos.EntryTimeUtcMs > bucket && pos.EntryTimeUtcMs < bucketEnd)
                        segPoints.Add(pos.EntryTimeUtcMs);
                    var posEnd = pos.ClosingTimeUtcMs ?? input.AsOfUtcMs;
                    if (posEnd > bucket && posEnd < bucketEnd)
                        segPoints.Add(posEnd);
                }

                var segStarts = new List<long>(segPoints);
                var bucketEvaluated = false;

                for (var s = 0; s < segStarts.Count; s++)
                {
                    var segStart = segStarts[s];
                    var segEnd = s + 1 < segStarts.Count ? segStarts[s + 1] : bucketEnd;

                    // Determine positions active during sub-segment [segStart, segEnd).
                    decimal sumFloatingEur = 0m;
                    var activeCount = 0;

                    for (var i = 0; i < validatedPositions.Count; i++)
                    {
                        var (pos, _, _, cov, fxCov, fxLeg2Cov) = validatedPositions[i];
                        var posEnd = pos.ClosingTimeUtcMs ?? input.AsOfUtcMs;

                        // Active if position overlaps [segStart, segEnd) (or zero-duration position exactly at segStart).
                        var isActive = pos.EntryTimeUtcMs == posEnd
                            ? (pos.EntryTimeUtcMs == segStart)
                            : (pos.EntryTimeUtcMs < segEnd && posEnd > segStart);
                        if (!isActive)
                            continue;

                        if (!barMapBySymbol[pos.Symbol].TryGetValue(bucket, out var bar))
                            continue;

                        activeCount++;

                        decimal peakPrice;
                        if (TryGetTickPeakInWindow(cov.Ticks, Math.Max(segStart, pos.EntryTimeUtcMs), Math.Min(segEnd - 1L, posEnd), pos.Direction, out var tickPeak))
                        {
                            peakPrice = tickPeak;
                        }
                        else
                        {
                            // Bid-only M1 bar: Long -> Bar.High, Short -> Bar.Low (conservative upper bound)
                            peakPrice = pos.Direction > 0 ? bar.High : bar.Low;
                        }

                        var grossQuote = checked(pos.Direction * (peakPrice - pos.EntryPrice) * pos.VolumeUnits);
                        decimal grossEur;
                        if (cov.IsQuoteEur)
                        {
                            grossEur = grossQuote;
                        }
                        else
                        {
                            var fxBar = barMapBySymbol[fxCov!.Symbol][bucket];
                            var fxMax = cov.FxInvert ? (1m / fxBar.Low) : fxBar.High;
                            var fxMin = cov.FxInvert ? (1m / fxBar.High) : fxBar.Low;
                            if (fxLeg2Cov is not null)
                            {
                                var fx2Bar = barMapBySymbol[fxLeg2Cov.Symbol][bucket];
                                var fx2Max = cov.FxLeg2Invert ? (1m / fx2Bar.Low) : fx2Bar.High;
                                var fx2Min = cov.FxLeg2Invert ? (1m / fx2Bar.High) : fx2Bar.Low;
                                fxMax = checked(fxMax * fx2Max);
                                fxMin = checked(fxMin * fx2Min);
                            }
                            grossEur = checked(grossQuote >= 0m ? grossQuote * fxMax : grossQuote * fxMin);
                        }

                        // R1-m3: Deduct full round-trip commission (matching Replay intrabar liquidation equity 100%).
                        var roundTripCommEur = pos.CommissionsEur < 0m ? pos.CommissionsEur : 0m;
                        var positiveSwapEur = pos.SwapEur > 0m ? pos.SwapEur : 0m;
                        sumFloatingEur = checked(sumFloatingEur + grossEur + roundTripCommEur + positiveSwapEur);
                    }

                    if (activeCount == 0)
                        continue;

                    // Take causal Balance & Units at segStart: includes all cash flows <= segStart and
                    // all deals strictly < segStart (plus deals == segStart for already-closed positions,
                    // which are excluded from activeCount above -> zero double-counting).
                    var (balAtSeg, unitsAtSeg) = GetStateAtOrBefore(input.InitialBalanceEur, checkpoints, segStart, inclusive: true);
                    if (unitsAtSeg <= 0m)
                        continue;

                    var equityUb = checked(balAtSeg + sumFloatingEur);
                    bucketEvaluated = true;
                    if (equityUb > 0m)
                    {
                        var navUb = equityUb / unitsAtSeg;
                        if (navUb > maxFloatingNav)
                        {
                            maxFloatingNav = navUb;
                            maxFloatingEquity = equityUb;
                            peakBucket = bucket;
                        }
                        if (navUb > peakNav)
                        {
                            peakNav = navUb;
                        }
                    }
                }

                if (bucketEvaluated)
                    evaluatedBuckets++;
            }
        }
        catch (OverflowException)
        {
            return Fail("HISTORICAL_PEAK_ARITHMETIC_OVERFLOW");
        }

        // 5. IA-1285-M3: bar-period intrabar pass (Replay ObserveIntrabarFloatingPeak semantics). For every bar window
        //    [barStart, barStart + P) (epoch-aligned, P divides a day; sub-split only where a cash flow or a units-changing deal moves
        //    the unit base), the equity upper bound is Balance(window start) + SUM over positions active in the window of each
        //    position's OWN maximum floating upper bound inside the window (same per-minute bound as step 4: Bid-only M1 High for Long,
        //    Low for Short, FX max/min, round-trip commission, positive swap only). Deals of positions closed inside the window are not
        //    in the window-start balance (no double counting); their floating maximum is >= their realized result. This is the
        //    sum-of-maxima Replay applies per bar, so restart is never looser than Replay's intrabar peak and live (restart-parity
        //    shadow) reads exactly the same value from the same broker data.
        if (input.IntrabarBarPeriodMs is long barPeriod)
        {
            if (barPeriod < MinuteMs || barPeriod % MinuteMs != 0L || 86_400_000L % barPeriod != 0L)
                return Fail("HISTORICAL_PEAK_INTRABAR_BAR_PERIOD_UNSUPPORTED:" + barPeriod.ToString(System.Globalization.CultureInfo.InvariantCulture));
            try
            {
                var barStarts = new SortedSet<long>();
                foreach (var bucket in bucketSet)
                    barStarts.Add(bucket / barPeriod * barPeriod);
                foreach (var barStart in barStarts)
                {
                    var barEnd = barStart + barPeriod;
                    var cuts = new SortedSet<long> { barStart };
                    for (var c = 0; c < checkpoints.Count; c++)
                    {
                        var cp = checkpoints[c];
                        if (cp.TimestampUtcMs > barStart && cp.TimestampUtcMs < barEnd && (!cp.IsDeal || cp.UnitsAfter != cp.UnitsBefore))
                            cuts.Add(cp.TimestampUtcMs);
                    }
                    var cutList = new List<long>(cuts);
                    for (var w = 0; w < cutList.Count; w++)
                    {
                        var ws = cutList[w];
                        var we = w + 1 < cutList.Count ? cutList[w + 1] : barEnd;
                        decimal sumMaxFloatingEur = 0m;
                        var active = 0;
                        for (var i = 0; i < validatedPositions.Count; i++)
                        {
                            var (pos, _, _, cov, fxCov, fxLeg2Cov) = validatedPositions[i];
                            var posEnd = pos.ClosingTimeUtcMs ?? input.AsOfUtcMs;
                            var isActive = pos.EntryTimeUtcMs == posEnd
                                ? (pos.EntryTimeUtcMs >= ws && pos.EntryTimeUtcMs < we)
                                : (pos.EntryTimeUtcMs < we && posEnd > ws);
                            if (!isActive)
                                continue;
                            var from = Math.Max(ws, pos.EntryTimeUtcMs);
                            var to = Math.Max(from, Math.Min(we - 1L, posEnd));
                            decimal? best = null;
                            for (var b = FloorToMinute(from); b <= FloorToMinute(to); b += MinuteMs)
                            {
                                if (!barMapBySymbol[pos.Symbol].TryGetValue(b, out var m1))
                                    continue;
                                var f = FloatingUpperBoundEur(pos, cov, fxCov, fxLeg2Cov, m1, b, Math.Max(from, b), Math.Min(to, b + MinuteMs - 1L), barMapBySymbol);
                                if (f is decimal fv && (best is null || fv > best.Value))
                                    best = fv;
                            }
                            if (best is null)
                                continue;
                            active++;
                            sumMaxFloatingEur = checked(sumMaxFloatingEur + best.Value);
                        }
                        if (active == 0)
                            continue;
                        var (balW, unitsW) = GetStateAtOrBefore(input.InitialBalanceEur, checkpoints, ws, inclusive: true);
                        if (unitsW <= 0m)
                            continue;
                        var equityUb = checked(balW + sumMaxFloatingEur);
                        if (equityUb <= 0m)
                            continue;
                        var navUb = equityUb / unitsW;
                        if (navUb > maxFloatingNav)
                        {
                            maxFloatingNav = navUb;
                            maxFloatingEquity = equityUb;
                            peakBucket = ws;
                        }
                        if (navUb > peakNav)
                            peakNav = navUb;
                    }
                }
            }
            catch (OverflowException)
            {
                return Fail("HISTORICAL_PEAK_ARITHMETIC_OVERFLOW");
            }
        }

        return new HistoricalFloatingPeakResult(
            IsValid: true,
            HasCoverageGap: false,
            CanOpenNewRisk: true,
            FailureReason: null,
            PeakNavPerUnit: peakNav,
            MaxObservedFloatingUpperBoundNavPerUnit: maxFloatingNav,
            MaxObservedFloatingUpperBoundEquityEur: maxFloatingEquity,
            PeakBucketUtcMs: peakBucket,
            EvaluatedBuckets: evaluatedBuckets,
            CoveredPositions: validatedPositions.Count,
            CoverageGaps: Array.Empty<string>());
    }

    private static long FloorToMinute(long timestampUtcMs) => (timestampUtcMs / MinuteMs) * MinuteMs;

    /// <summary>IA-1285-M3: the step-4 per-minute floating upper bound of one position (same formula), null if an FX bar is missing.</summary>
    private static decimal? FloatingUpperBoundEur(
        HistoricalPositionInterval pos,
        HistoricalSymbolCoverage cov,
        HistoricalSymbolCoverage? fxCov,
        HistoricalSymbolCoverage? fxLeg2Cov,
        HistoricalM1Bar bar,
        long bucket,
        long tickWinStart,
        long tickWinEnd,
        Dictionary<string, Dictionary<long, HistoricalM1Bar>> barMapBySymbol)
    {
        var peakPrice = TryGetTickPeakInWindow(cov.Ticks, tickWinStart, tickWinEnd, pos.Direction, out var tickPeak)
            ? tickPeak
            : (pos.Direction > 0 ? bar.High : bar.Low);
        var grossQuote = checked(pos.Direction * (peakPrice - pos.EntryPrice) * pos.VolumeUnits);
        decimal grossEur;
        if (cov.IsQuoteEur)
        {
            grossEur = grossQuote;
        }
        else
        {
            if (fxCov is null || !barMapBySymbol.TryGetValue(fxCov.Symbol, out var fxMap) || !fxMap.TryGetValue(bucket, out var fxBar))
                return null;
            var fxMax = cov.FxInvert ? (1m / fxBar.Low) : fxBar.High;
            var fxMin = cov.FxInvert ? (1m / fxBar.High) : fxBar.Low;
            if (fxLeg2Cov is not null)
            {
                if (!barMapBySymbol.TryGetValue(fxLeg2Cov.Symbol, out var fx2Map) || !fx2Map.TryGetValue(bucket, out var fx2Bar))
                    return null;
                var fx2Max = cov.FxLeg2Invert ? (1m / fx2Bar.Low) : fx2Bar.High;
                var fx2Min = cov.FxLeg2Invert ? (1m / fx2Bar.High) : fx2Bar.Low;
                fxMax = checked(fxMax * fx2Max);
                fxMin = checked(fxMin * fx2Min);
            }
            grossEur = checked(grossQuote >= 0m ? grossQuote * fxMax : grossQuote * fxMin);
        }
        var roundTripCommEur = pos.CommissionsEur < 0m ? pos.CommissionsEur : 0m;
        var positiveSwapEur = pos.SwapEur > 0m ? pos.SwapEur : 0m;
        return checked(grossEur + roundTripCommEur + positiveSwapEur);
    }

    private static bool IsWeekendCloseMinute(long minuteUtcMs)
    {
        var dto = DateTimeOffset.FromUnixTimeMilliseconds(minuteUtcMs);
        return dto.DayOfWeek switch
        {
            DayOfWeek.Saturday => true,
            DayOfWeek.Friday => dto.Hour >= 22,
            DayOfWeek.Sunday => dto.Hour < 22,
            _ => false,
        };
    }

    private static (decimal BalanceEur, decimal Units) GetStateAtOrBefore(
        decimal initialBalanceEur,
        List<TimelineCheckpoint> checkpoints,
        long timestampUtcMs,
        bool inclusive)
    {
        var bal = initialBalanceEur;
        var units = initialBalanceEur;
        for (var i = 0; i < checkpoints.Count; i++)
        {
            var cp = checkpoints[i];
            if (inclusive ? cp.TimestampUtcMs > timestampUtcMs : cp.TimestampUtcMs >= timestampUtcMs)
                break;
            bal = cp.BalanceAfterEur;
            units = cp.UnitsAfter;
        }
        return (bal, units);
    }

    private static bool TryGetTickPeakInWindow(
        IReadOnlyList<HistoricalTickPoint>? ticks,
        long winStart,
        long winEnd,
        int direction,
        out decimal peakPrice)
    {
        peakPrice = 0m;
        if (ticks is null || ticks.Count == 0 || winEnd < winStart)
            return false;

        var found = false;
        for (var i = 0; i < ticks.Count; i++)
        {
            var t = ticks[i];
            if (t is null || t.TimestampUtcMs < winStart || t.TimestampUtcMs > winEnd)
                continue;
            if (t.Bid <= 0m || t.Ask < t.Bid)
                continue;
            var px = direction > 0 ? t.Bid : t.Ask;
            if (!found)
            {
                peakPrice = px;
                found = true;
            }
            else if (direction > 0 ? px > peakPrice : px < peakPrice)
            {
                peakPrice = px;
            }
        }
        return found;
    }

    private static HistoricalFloatingPeakResult Fail(string reason) =>
        new(
            IsValid: false,
            HasCoverageGap: true,
            CanOpenNewRisk: false,
            FailureReason: reason,
            PeakNavPerUnit: 0m,
            MaxObservedFloatingUpperBoundNavPerUnit: 0m,
            MaxObservedFloatingUpperBoundEquityEur: 0m,
            PeakBucketUtcMs: null,
            EvaluatedBuckets: 0,
            CoveredPositions: 0,
            CoverageGaps: new[] { reason });
}
