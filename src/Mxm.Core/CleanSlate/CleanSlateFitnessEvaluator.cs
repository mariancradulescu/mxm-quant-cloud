// MXM P0 Canonical HARD21 & OWNER-Aligned Native cTrader Fitness Evaluator (R2).
//
// Evaluates backtest/optimization fitness strictly aligned with docs/OWNER_SPEC.md:
//   1. Positive NET profit (disqualifies <= 0 net profit).
//   2. Continuous Equity/Balance Drawdown STRICTLY < 30% (hard disqualification >= 30% or negative/corrupt).
//   3. Canonical HARD21 (docs/OWNER_SPEC.md lines 10, 99, 107, 119):
//      - HARD qualification gate (NOT a soft multiplicative penalty): minimum 21 legitimately funded,
//        fully closed complete round trips IN EACH prospectively eligible system week (ISO Monday
//        00:00 UTC weeks), aggregated across the ONE common portfolio (NOT per isolated symbol).
//      - Supports explicit SystemWeeks (with per-week prospective eligibility) AND explicit
//        EvaluationStartUtcMs / EvaluationEndUtcMs window boundaries (including full Monday-Friday
//        FX trading weeks without truncating the final FX week, R1-M3) so dead eligible weeks with
//        0 trades at the start, interior, or end of the evaluation window are strictly caught.
//      - Explicitly excludes partial reductions (PositionId consolidation requires a HARD21-eligible
//        terminal leg and zero HARD21-ineligible exit reasons across the position, R1-M2; trimmed
//        OpenPositionIds, R1-m2), raw signals, unfunded entries, and synthetic END_OF_WINDOW /
//        FLOOR_GUARD_PENDING_AT_END closures.
//      - Prospectively ineligible weeks (e.g. market closed / holiday / no coverage) are NOT required
//        to produce 21 round trips and NEVER force trading (right to abstain preserved).
//   4. 100% win-rate handling (ProfitFactor == +Infinity with LosingTrades == 0 & WinningTrades > 0
//      & NetProfit > 0 -> capped deterministically to MaxEffectiveProfitFactorCap).
//   5. Safe double -> decimal conversion without OverflowException or null-args crash, and
//      overflow-safe / epoch-safe (1970-01-01..1970-01-04, R1-m1) ISO week computation.
//   6. Dynamic runtime capital: scale-invariant for ANY positive initial equity (150, 200, 300,
//      500, 1000+ EUR), zero external runtime dependencies, 100% deterministic.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Mxm.Core.CleanSlate;

public sealed record CleanSlateFitnessTradePoint(
    long CloseTimeUtcMs,
    decimal NetProfitEur,
    string Symbol = "",
    string PositionId = "",
    bool IsCompleteRoundTrip = true,
    bool IsLegitimatelyFunded = true,
    bool IsPartialReduction = false,
    bool IsSignalOnly = false,
    string ExitReason = "");

public sealed record CleanSlateRawBrokerTrade(
    long CloseTimeUtcMs,
    double NetProfit,
    string Symbol = "",
    string PositionId = "",
    bool IsCompleteRoundTrip = true,
    bool IsLegitimatelyFunded = true,
    bool IsPartialReduction = false,
    bool IsSignalOnly = false,
    string ExitReason = "");

public sealed record CleanSlateEligibleWeek(
    string WeekKey,
    long WeekStartUtcMs,
    long WeekEndUtcMs,
    bool IsProspectivelyEligible = true,
    string? IneligibilityReason = null);

public sealed record CleanSlateFitnessInput(
    decimal NetProfitEur,
    decimal InitialEquityEur,
    decimal MaxEquityDrawdownFraction,
    decimal MaxBalanceDrawdownFraction,
    int TotalTrades,
    int WinningTrades,
    int LosingTrades,
    double ProfitFactor,
    IReadOnlyList<CleanSlateFitnessTradePoint>? ClosedTrades = null,
    IReadOnlyList<CleanSlateEligibleWeek>? SystemWeeks = null,
    IReadOnlyCollection<string>? OpenPositionIds = null,
    decimal MaxAllowedDrawdownFraction = CleanSlateFitnessEvaluator.CanonicalHardDrawdownCeiling,
    long? EvaluationStartUtcMs = null,
    long? EvaluationEndUtcMs = null);

public sealed record CleanSlateFitnessReceipt(
    double Score,
    bool SearchEligible,
    string[] Rejections,
    decimal NetProfitEur,
    decimal InitialEquityEur,
    decimal EffectiveMaxDrawdownFraction,
    int TotalTrades,
    int CompleteRoundTrips,
    int ExcludedNonCompleteEntries,
    int EligibleWeeksCount,
    int IneligibleWeeksCount,
    int EligibleWeeksMeetingHard21,
    int MinEligibleWeekRoundTrips,
    bool Hard21AllEligibleWeeksMet,
    IReadOnlyDictionary<string, int> EligibleWeekRoundTrips,
    double PositiveWeekRecurrence,
    double MaxSingleTradeProfitShare);

public static class CleanSlateFitnessEvaluator
{
    public const double DisqualifiedScore = -1_000_000d;
    public const decimal CanonicalHardDrawdownCeiling = 0.30m;
    public const int Hard21MinCompleteRoundTripsPerEligibleWeek = 21;
    public const long IsoWeekMs = 7L * 24L * 60L * 60L * 1000L; // 604_800_000L
    // Minimum trading-week span from Monday 00:00 UTC to Friday 20:00 UTC (4d 20h) so full Mon-Fri FX
    // trading weeks are never truncated when Saturday/Sunday markets are closed (R1-M3).
    public const long FxTradingWeekMinCoverageMs = ((4L * 24L) + 20L) * 60L * 60L * 1000L; // 417_600_000L
    // Monday 1969-12-29T00:00:00Z is the ISO week start for Unix epoch 1970-01-01..1970-01-04 (R1-m1).
    public const long MinValidIsoWeekStartUtcMs = -259_200_000L;
    public const long MaxValidUtcMs = 253_402_300_799_999L; // 9999-12-31T23:59:59.999Z
    public const double MaxEffectiveProfitFactorCap = 20.0d;
    public const int MaxRecurrenceWindows = 10_000;
    private const double SafeDecimalMagnitudeLimit = 7.0e28d;

    public static CleanSlateFitnessReceipt RejectNullArgs() =>
        Reject(0m, 0m, 1m, 0, "NULL_FITNESS_ARGS");

    /// <summary>
    /// Canonical HARD21 exit-reason filter: excludes synthetic END_OF_WINDOW,
    /// FLOOR_GUARD_PENDING_AT_END, and partial reduction closures.
    /// Empty exit reason is allowed when broker History does not expose an exit reason string.
    /// </summary>
    /// <summary>
    /// Identifies synthetic terminal exit reasons (END_OF_WINDOW / FLOOR_GUARD_PENDING_AT_END)
    /// that permanently disqualify a position from HARD21 round-trip qualification.
    /// </summary>
    public static bool IsSyntheticTerminalExitReason(string? exitReason)
    {
        if (string.IsNullOrWhiteSpace(exitReason))
            return false;
        var r = exitReason.Trim();
        return string.Equals(r, "END_OF_WINDOW", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(r, "FLOOR_GUARD_PENDING_AT_END", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsHard21EligibleExitReason(string? exitReason, bool requireNonEmpty = false)
    {
        if (string.IsNullOrWhiteSpace(exitReason))
            return !requireNonEmpty;
        var r = exitReason.Trim();
        if (IsSyntheticTerminalExitReason(r) ||
            r.Contains("PARTIAL", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    /// <summary>
    /// Canonical economic-PnL eligibility filter (EXP-C3 clean accounting fix):
    /// Excludes ONLY synthetic terminal / forced end-of-window exits (END_OF_WINDOW,
    /// FLOOR_GUARD_PENDING_AT_END) while INCLUDING real realized PnL from legitimate
    /// intermediate partial reductions (e.g. PARTIAL_ACTIVE_REDUCE).
    /// Note: PARTIAL_ACTIVE_REDUCE remains strictly excluded from IsHard21EligibleExitReason
    /// so HARD21 weekly round-trip counts are never double-counted.
    /// </summary>
    public static bool IsEconomicallyEligibleExitReason(string? exitReason, bool requireNonEmpty = false)
    {
        if (string.IsNullOrWhiteSpace(exitReason))
            return !requireNonEmpty;
        var r = exitReason.Trim();
        return !IsSyntheticTerminalExitReason(r);
    }

    /// <summary>
    /// Overflow-safe double -> decimal converter. Never throws OverflowException.
    /// </summary>
    public static bool TryConvertFiniteDoubleToDecimal(double value, out decimal result)
    {
        result = 0m;
        if (!double.IsFinite(value) || value < -SafeDecimalMagnitudeLimit || value > SafeDecimalMagnitudeLimit)
            return false;
        try
        {
            result = (decimal)value;
            return true;
        }
        catch (OverflowException)
        {
            result = 0m;
            return false;
        }
    }

    public static bool IsValidUtcTimestampMs(long utcMs) =>
        utcMs >= 0L && utcMs <= MaxValidUtcMs;

    public static bool IsValidIsoWeekBoundaryMs(long utcMs) =>
        utcMs >= MinValidIsoWeekStartUtcMs && utcMs <= MaxValidUtcMs;

    /// <summary>
    /// Returns the Monday 00:00:00.000 UTC timestamp of the ISO system week containing utcMs.
    /// Handles 1970-01-01..1970-01-04 safely without throwing (returns 1969-12-29T00:00:00Z, R1-m1).
    /// </summary>
    public static long GetIsoWeekStartUtcMs(long utcMs)
    {
        if (!IsValidUtcTimestampMs(utcMs))
            throw new ArgumentOutOfRangeException(nameof(utcMs), "Timestamp must be in [0, MaxValidUtcMs].");
        var dt = DateTimeOffset.FromUnixTimeMilliseconds(utcMs).UtcDateTime.Date;
        var offsetFromMonday = ((int)dt.DayOfWeek + 6) % 7;
        var monday = dt.AddDays(-offsetFromMonday);
        return new DateTimeOffset(monday, TimeSpan.Zero).ToUnixTimeMilliseconds();
    }

    public static string FormatIsoWeekKey(long weekStartUtcMs)
    {
        if (!IsValidIsoWeekBoundaryMs(weekStartUtcMs))
            throw new ArgumentOutOfRangeException(nameof(weekStartUtcMs), "Timestamp must be in [MinValidIsoWeekStartUtcMs, MaxValidUtcMs].");
        return DateTimeOffset.FromUnixTimeMilliseconds(weekStartUtcMs).UtcDateTime
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds all prospectively eligible ISO system weeks covered by [fromUtcMs, toUtcMs).
    /// Includes both full Monday-Monday calendar weeks AND full Monday-Friday FX trading weeks
    /// (covering at least Monday 00:00 UTC through Friday 20:00 UTC, R1-M3) so the final FX week
    /// is neither falsely dropped nor allowed to hide 0-trade dead weeks.
    /// </summary>
    public static IReadOnlyList<CleanSlateEligibleWeek> BuildCompleteIsoWeeks(
        long fromUtcMs,
        long toUtcMs,
        bool isProspectivelyEligible = true,
        string? ineligibilityReason = null)
    {
        if (!IsValidUtcTimestampMs(fromUtcMs) || !IsValidUtcTimestampMs(toUtcMs) || toUtcMs <= fromUtcMs)
            return Array.Empty<CleanSlateEligibleWeek>();

        var firstMondayMs = GetIsoWeekStartUtcMs(fromUtcMs);
        if (firstMondayMs < fromUtcMs)
            firstMondayMs += IsoWeekMs;
        if (firstMondayMs >= toUtcMs || firstMondayMs > MaxValidUtcMs - IsoWeekMs)
            return Array.Empty<CleanSlateEligibleWeek>();

        var remaining = toUtcMs - firstMondayMs;
        if (remaining < FxTradingWeekMinCoverageMs)
            return Array.Empty<CleanSlateEligibleWeek>();

        var fullCalendarWeeks = remaining / IsoWeekMs;
        var trailingRemainder = remaining % IsoWeekMs;
        var count = fullCalendarWeeks + (trailingRemainder >= FxTradingWeekMinCoverageMs ? 1L : 0L);
        if (count <= 0L || count > MaxRecurrenceWindows)
            return Array.Empty<CleanSlateEligibleWeek>();

        var weeks = new List<CleanSlateEligibleWeek>((int)count);
        for (var i = 0; i < (int)count; i++)
        {
            var start = firstMondayMs + (i * IsoWeekMs);
            if (start > MaxValidUtcMs - IsoWeekMs)
                break;
            var end = start + IsoWeekMs;
            weeks.Add(new CleanSlateEligibleWeek(
                WeekKey: FormatIsoWeekKey(start),
                WeekStartUtcMs: start,
                WeekEndUtcMs: end,
                IsProspectivelyEligible: isProspectivelyEligible,
                IneligibilityReason: isProspectivelyEligible ? null : ineligibilityReason));
        }
        return weeks;
    }

    /// <summary>
    /// Builds canonical ISO system weeks directly from observed market bar timestamps (R1-M3).
    /// An ISO week is marked prospectively eligible when observed bars cover all 5 trading weekdays
    /// (Mon-Fri) or span at least FxTradingWeekMinCoverageMs from Monday 00:00 UTC. Partial boundary
    /// or market-closed/no-coverage weeks are explicitly marked IsProspectivelyEligible = false.
    /// </summary>
    public static IReadOnlyList<CleanSlateEligibleWeek> BuildSystemWeeksFromBarTimestamps(
        IReadOnlyList<long>? barTimestampsUtcMs)
    {
        if (barTimestampsUtcMs is null || barTimestampsUtcMs.Count == 0)
            return Array.Empty<CleanSlateEligibleWeek>();

        long minTs = long.MaxValue;
        long maxTs = long.MinValue;
        var weekdayMaskByWeek = new Dictionary<long, int>();

        for (var i = 0; i < barTimestampsUtcMs.Count; i++)
        {
            var ts = barTimestampsUtcMs[i];
            if (!IsValidUtcTimestampMs(ts))
                return Array.Empty<CleanSlateEligibleWeek>();

            if (ts < minTs) minTs = ts;
            if (ts > maxTs) maxTs = ts;

            var weekStart = GetIsoWeekStartUtcMs(ts);
            var dow = DateTimeOffset.FromUnixTimeMilliseconds(ts).UtcDateTime.DayOfWeek;
            var bit = dow switch
            {
                DayOfWeek.Monday => 1 << 0,
                DayOfWeek.Tuesday => 1 << 1,
                DayOfWeek.Wednesday => 1 << 2,
                DayOfWeek.Thursday => 1 << 3,
                DayOfWeek.Friday => 1 << 4,
                _ => 0,
            };
            if (!weekdayMaskByWeek.TryGetValue(weekStart, out var existing))
                weekdayMaskByWeek[weekStart] = bit;
            else
                weekdayMaskByWeek[weekStart] = existing | bit;
        }

        const int fullFiveWeekdaysMask = (1 << 5) - 1; // Mon..Fri
        var firstWeekStart = GetIsoWeekStartUtcMs(minTs);
        var lastWeekStart = GetIsoWeekStartUtcMs(maxTs);
        decimal spanWeeksDec = Math.Floor(((decimal)lastWeekStart - (decimal)firstWeekStart) / IsoWeekMs) + 1m;
        if (spanWeeksDec < 1m || spanWeeksDec > MaxRecurrenceWindows)
            return Array.Empty<CleanSlateEligibleWeek>();

        var totalWeeks = (int)spanWeeksDec;
        var result = new List<CleanSlateEligibleWeek>(totalWeeks);
        for (var w = 0; w < totalWeeks; w++)
        {
            var weekStart = firstWeekStart + (w * IsoWeekMs);
            if (weekStart > MaxValidUtcMs - IsoWeekMs)
                break;
            var weekEnd = weekStart + IsoWeekMs;
            var hasWeek = weekdayMaskByWeek.TryGetValue(weekStart, out var mask);
            var eligible = hasWeek && mask == fullFiveWeekdaysMask;
            result.Add(new CleanSlateEligibleWeek(
                WeekKey: FormatIsoWeekKey(weekStart),
                WeekStartUtcMs: weekStart,
                WeekEndUtcMs: weekEnd,
                IsProspectivelyEligible: eligible,
                IneligibilityReason: eligible ? null : (hasWeek ? "PARTIAL_TRADING_WEEK_COVERAGE" : "NO_MARKET_DATA_COVERAGE")));
        }
        return result;
    }

    /// <summary>
    /// Fail-closed entry point from raw cTrader double metrics (GetFitnessArgs).
    /// Guards non-finite/overflowing doubles, preserves negative drawdown for fail-closed rejection,
    /// and passes broker History + open Positions + full evaluation window into canonical HARD21.
    /// </summary>
    public static CleanSlateFitnessReceipt EvaluateFromRawDoubles(
        double netProfit,
        double terminalEquity,
        double fallbackAccountBalance,
        double maxEquityDrawdownPct,
        double maxBalanceDrawdownPct,
        double totalTrades,
        double winningTrades,
        double losingTrades,
        double profitFactor,
        IReadOnlyList<CleanSlateRawBrokerTrade>? rawClosedTrades = null,
        IReadOnlyList<CleanSlateEligibleWeek>? systemWeeks = null,
        IReadOnlyCollection<string>? openPositionIds = null,
        long? evaluationStartUtcMs = null,
        long? evaluationEndUtcMs = null)
    {
        if (!TryConvertFiniteDoubleToDecimal(netProfit, out var netProfitDec) ||
            !TryConvertFiniteDoubleToDecimal(terminalEquity, out var terminalEquityDec) ||
            !TryConvertFiniteDoubleToDecimal(maxEquityDrawdownPct / 100.0d, out var eqDdFrac) ||
            !TryConvertFiniteDoubleToDecimal(maxBalanceDrawdownPct / 100.0d, out var balDdFrac) ||
            !double.IsFinite(totalTrades) || !double.IsFinite(winningTrades) || !double.IsFinite(losingTrades))
        {
            return Reject(0m, 0m, 1m, 0, "NON_FINITE_OR_OVERFLOW_FITNESS_INPUT");
        }

        decimal inferredInitialEquity;
        try
        {
            inferredInitialEquity = checked(terminalEquityDec - netProfitDec);
        }
        catch (OverflowException)
        {
            return Reject(0m, 0m, 1m, 0, "NON_FINITE_OR_OVERFLOW_FITNESS_INPUT");
        }

        if (inferredInitialEquity <= 0m &&
            TryConvertFiniteDoubleToDecimal(fallbackAccountBalance, out var fallbackBalDec) &&
            fallbackBalDec > 0m)
        {
            inferredInitialEquity = fallbackBalDec;
        }

        List<CleanSlateFitnessTradePoint>? closedTrades = null;
        if (rawClosedTrades is not null)
        {
            closedTrades = new List<CleanSlateFitnessTradePoint>(rawClosedTrades.Count);
            for (var i = 0; i < rawClosedTrades.Count; i++)
            {
                var raw = rawClosedTrades[i];
                if (raw is null) continue;
                if (!TryConvertFiniteDoubleToDecimal(raw.NetProfit, out var tradePnlDec))
                    return Reject(netProfitDec, inferredInitialEquity, Math.Max(eqDdFrac, balDdFrac), 0, "NON_FINITE_OR_OVERFLOW_TRADE_PNL");
                closedTrades.Add(new CleanSlateFitnessTradePoint(
                    CloseTimeUtcMs: raw.CloseTimeUtcMs,
                    NetProfitEur: tradePnlDec,
                    Symbol: raw.Symbol,
                    PositionId: raw.PositionId,
                    IsCompleteRoundTrip: raw.IsCompleteRoundTrip,
                    IsLegitimatelyFunded: raw.IsLegitimatelyFunded,
                    IsPartialReduction: raw.IsPartialReduction,
                    IsSignalOnly: raw.IsSignalOnly,
                    ExitReason: raw.ExitReason));
            }
        }

        var totTradesInt = totalTrades <= 0d ? 0 : (totalTrades >= int.MaxValue ? int.MaxValue : (int)Math.Round(totalTrades));
        var winTradesInt = winningTrades <= 0d ? 0 : (winningTrades >= int.MaxValue ? int.MaxValue : (int)Math.Round(winningTrades));
        var loseTradesInt = losingTrades <= 0d ? 0 : (losingTrades >= int.MaxValue ? int.MaxValue : (int)Math.Round(losingTrades));

        return Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: netProfitDec,
            InitialEquityEur: inferredInitialEquity,
            MaxEquityDrawdownFraction: eqDdFrac,
            MaxBalanceDrawdownFraction: balDdFrac,
            TotalTrades: totTradesInt,
            WinningTrades: winTradesInt,
            LosingTrades: loseTradesInt,
            ProfitFactor: profitFactor,
            ClosedTrades: closedTrades,
            SystemWeeks: systemWeeks,
            OpenPositionIds: openPositionIds,
            EvaluationStartUtcMs: evaluationStartUtcMs,
            EvaluationEndUtcMs: evaluationEndUtcMs));
    }

    private struct PositionConsolidationState
    {
        public long MaxCloseTs;
        public decimal SumNetPnl;
        public bool TerminalAllCompleting;
        public bool AllFunded;
        public bool AnySyntheticTerminalExitReason;
        public int LegCount;
    }

    public static CleanSlateFitnessReceipt Evaluate(CleanSlateFitnessInput? input)
    {
        if (input is null)
            return Reject(0m, 0m, 1m, 0, "NULL_FITNESS_INPUT");

        var rejections = new List<string>();

        if (input.InitialEquityEur <= 0m)
            rejections.Add("NON_POSITIVE_INITIAL_EQUITY");

        if (input.MaxEquityDrawdownFraction < 0m || input.MaxBalanceDrawdownFraction < 0m)
            rejections.Add("NEGATIVE_DRAWDOWN_INPUT");

        var effectiveDd = Math.Max(input.MaxEquityDrawdownFraction, input.MaxBalanceDrawdownFraction);
        var ddCeiling = input.MaxAllowedDrawdownFraction > 0m
            ? Math.Min(input.MaxAllowedDrawdownFraction, CanonicalHardDrawdownCeiling)
            : CanonicalHardDrawdownCeiling;

        if (effectiveDd >= ddCeiling)
            rejections.Add("DRAWDOWN_CEILING_BREACHED_GE_30PCT");

        if (input.NetProfitEur <= 0m)
            rejections.Add("NON_POSITIVE_NET_PROFIT");

        // R1-M2 (W4A): Explicitly handle 100% win-rate (ProfitFactor == +Infinity when LosingTrades == 0 && WinningTrades > 0 && NetProfit > 0)
        // while strictly disqualifying NaN, -Infinity, <= 1.0, or inconsistent +Infinity.
        double effectiveProfitFactor;
        if (double.IsPositiveInfinity(input.ProfitFactor))
        {
            if (input.LosingTrades == 0 && input.WinningTrades > 0 && input.NetProfitEur > 0m)
            {
                effectiveProfitFactor = MaxEffectiveProfitFactorCap;
            }
            else
            {
                effectiveProfitFactor = 0d;
                rejections.Add("NON_POSITIVE_PROFIT_FACTOR");
            }
        }
        else if (!double.IsFinite(input.ProfitFactor) || input.ProfitFactor <= 1.0d)
        {
            effectiveProfitFactor = 0d;
            rejections.Add("NON_POSITIVE_PROFIT_FACTOR");
        }
        else
        {
            effectiveProfitFactor = Math.Min(input.ProfitFactor, MaxEffectiveProfitFactorCap);
        }

        // R1-m2: Normalize OpenPositionIds with .Trim() so whitespace-padded IDs match PositionId.Trim().
        HashSet<string>? openIds = null;
        if (input.OpenPositionIds is not null)
        {
            openIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rawId in input.OpenPositionIds)
            {
                if (!string.IsNullOrWhiteSpace(rawId))
                    openIds.Add(rawId.Trim());
            }
        }

        // Canonical HARD21 complete-round-trip consolidation (common portfolio, no partial reductions/signals/synthetic exits).
        var completedTrips = new List<(long CloseTimeUtcMs, decimal NetProfitEur)>();
        var excludedNonComplete = 0;
        var invalidTimestamp = false;

        if (input.ClosedTrades is not null)
        {
            var groupedByPosId = new Dictionary<string, PositionConsolidationState>(StringComparer.Ordinal);

            for (var i = 0; i < input.ClosedTrades.Count; i++)
            {
                var t = input.ClosedTrades[i];
                if (t is null) continue;

                if (!IsValidUtcTimestampMs(t.CloseTimeUtcMs))
                {
                    invalidTimestamp = true;
                    continue;
                }

                var exitReasonEligible = IsHard21EligibleExitReason(t.ExitReason);
                var isSyntheticTerminal = IsSyntheticTerminalExitReason(t.ExitReason);
                var isCompletingLeg = !t.IsSignalOnly &&
                                      t.IsCompleteRoundTrip &&
                                      t.IsLegitimatelyFunded &&
                                      !t.IsPartialReduction &&
                                      exitReasonEligible;

                if (!string.IsNullOrWhiteSpace(t.PositionId))
                {
                    var pid = t.PositionId.Trim();
                    if (openIds is not null && openIds.Contains(pid))
                    {
                        excludedNonComplete++;
                        continue;
                    }

                    // Val 6 R1-M2 (W12): Distinguish legitimate intermediate partial reductions (PARTIAL_ACTIVE_REDUCE)
                    // from synthetic terminal closures (END_OF_WINDOW, FLOOR_GUARD_PENDING_AT_END).
                    // A partial reduction alone NEVER qualifies (TerminalAllCompleting == false), nor does any
                    // position containing a synthetic terminal exit or still in OpenPositionIds; however, a
                    // legitimate intermediate partial reduction followed by a legitimate full terminal closure
                    // consolidates to exactly 1 CompleteRoundTrip at MaxCloseTs with combined NetProfitEur.
                    if (!groupedByPosId.TryGetValue(pid, out var agg))
                    {
                        groupedByPosId[pid] = new PositionConsolidationState
                        {
                            MaxCloseTs = t.CloseTimeUtcMs,
                            SumNetPnl = t.NetProfitEur,
                            TerminalAllCompleting = isCompletingLeg,
                            AllFunded = t.IsLegitimatelyFunded && !t.IsSignalOnly,
                            AnySyntheticTerminalExitReason = isSyntheticTerminal,
                            LegCount = 1,
                        };
                    }
                    else
                    {
                        if (t.CloseTimeUtcMs > agg.MaxCloseTs)
                        {
                            agg.MaxCloseTs = t.CloseTimeUtcMs;
                            agg.TerminalAllCompleting = isCompletingLeg;
                        }
                        else if (t.CloseTimeUtcMs == agg.MaxCloseTs)
                        {
                            agg.TerminalAllCompleting = agg.TerminalAllCompleting && isCompletingLeg;
                        }

                        agg.SumNetPnl += t.NetProfitEur;
                        agg.AllFunded = agg.AllFunded && t.IsLegitimatelyFunded && !t.IsSignalOnly;
                        agg.AnySyntheticTerminalExitReason = agg.AnySyntheticTerminalExitReason || isSyntheticTerminal;
                        agg.LegCount++;
                        groupedByPosId[pid] = agg;
                    }
                }
                else
                {
                    if (isCompletingLeg)
                    {
                        completedTrips.Add((t.CloseTimeUtcMs, t.NetProfitEur));
                    }
                    else
                    {
                        excludedNonComplete++;
                    }
                }
            }

            foreach (var kvp in groupedByPosId)
            {
                var agg = kvp.Value;
                if (agg.TerminalAllCompleting && agg.AllFunded && !agg.AnySyntheticTerminalExitReason)
                {
                    completedTrips.Add((agg.MaxCloseTs, agg.SumNetPnl));
                    if (agg.LegCount > 1)
                        excludedNonComplete += agg.LegCount - 1;
                }
                else
                {
                    excludedNonComplete += agg.LegCount;
                }
            }
        }

        if (invalidTimestamp)
            rejections.Add("INVALID_TRADE_TIMESTAMP_SPAN");

        // Compute anti-spike concentration over completed round trips.
        double maxSingleShare = 0d;
        decimal positiveGross = 0m;
        decimal maxPositiveTrip = 0m;
        for (var i = 0; i < completedTrips.Count; i++)
        {
            var pnl = completedTrips[i].NetProfitEur;
            if (pnl > 0m)
            {
                positiveGross += pnl;
                if (pnl > maxPositiveTrip)
                    maxPositiveTrip = pnl;
            }
        }
        if (positiveGross > 0m)
            maxSingleShare = (double)(maxPositiveTrip / positiveGross);

        // Resolve prospectively eligible system weeks:
        //   Priority 1: explicit input.SystemWeeks
        //   Priority 2: explicit EvaluationStartUtcMs..EvaluationEndUtcMs window (catches dead 0-trade weeks at start/end, incl. Mon-Fri FX weeks!)
        //   Priority 3: contiguous ISO weeks spanning completedTrips (fallback when only broker History is provided)
        IReadOnlyList<CleanSlateEligibleWeek>? resolvedWeeks = input.SystemWeeks;
        if (resolvedWeeks is null && (input.EvaluationStartUtcMs.HasValue || input.EvaluationEndUtcMs.HasValue))
        {
            if (!input.EvaluationStartUtcMs.HasValue || !input.EvaluationEndUtcMs.HasValue ||
                !IsValidUtcTimestampMs(input.EvaluationStartUtcMs.Value) ||
                !IsValidUtcTimestampMs(input.EvaluationEndUtcMs.Value) ||
                input.EvaluationEndUtcMs.Value <= input.EvaluationStartUtcMs.Value)
            {
                rejections.Add("INVALID_EVALUATION_WINDOW");
            }
            else
            {
                decimal spanWeeksDec = Math.Floor(((decimal)input.EvaluationEndUtcMs.Value - (decimal)input.EvaluationStartUtcMs.Value) / IsoWeekMs);
                if (spanWeeksDec > MaxRecurrenceWindows)
                {
                    rejections.Add("INVALID_EVALUATION_WINDOW");
                }
                else
                {
                    resolvedWeeks = BuildCompleteIsoWeeks(
                        input.EvaluationStartUtcMs.Value,
                        input.EvaluationEndUtcMs.Value,
                        isProspectivelyEligible: true);
                }
            }
        }

        // Evaluate canonical HARD21 per prospectively eligible system week (common portfolio).
        var eligibleWeekCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        int eligibleWeeksCount = 0;
        int ineligibleWeeksCount = 0;
        int eligibleWeeksMeetingHard21 = 0;
        int minEligibleWeekTrips = 0;
        bool hard21AllMet = false;
        double positiveWeekRecurrence = 0d;

        if (resolvedWeeks is not null)
        {
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var eligibleWeeks = new List<CleanSlateEligibleWeek>();
            var invalidWeekDef = false;

            for (var i = 0; i < resolvedWeeks.Count; i++)
            {
                var w = resolvedWeeks[i];
                if (w is null ||
                    string.IsNullOrWhiteSpace(w.WeekKey) ||
                    !seenKeys.Add(w.WeekKey) ||
                    !IsValidIsoWeekBoundaryMs(w.WeekStartUtcMs) ||
                    !IsValidIsoWeekBoundaryMs(w.WeekEndUtcMs) ||
                    w.WeekEndUtcMs <= w.WeekStartUtcMs)
                {
                    invalidWeekDef = true;
                    continue;
                }

                if (w.IsProspectivelyEligible)
                    eligibleWeeks.Add(w);
                else
                    ineligibleWeeksCount++;
            }

            eligibleWeeks.Sort((a, b) => a.WeekStartUtcMs.CompareTo(b.WeekStartUtcMs));
            for (var i = 1; i < eligibleWeeks.Count; i++)
            {
                if (eligibleWeeks[i].WeekStartUtcMs < eligibleWeeks[i - 1].WeekEndUtcMs)
                {
                    invalidWeekDef = true;
                    break;
                }
            }

            if (invalidWeekDef)
                rejections.Add("INVALID_SYSTEM_WEEK_DEFINITION");

            eligibleWeeksCount = eligibleWeeks.Count;
            if (eligibleWeeksCount == 0)
            {
                rejections.Add("NO_PROSPECTIVELY_ELIGIBLE_WEEKS");
            }
            else if (!invalidWeekDef)
            {
                minEligibleWeekTrips = int.MaxValue;
                var positiveEligibleWeeks = 0;

                for (var wIdx = 0; wIdx < eligibleWeeks.Count; wIdx++)
                {
                    var week = eligibleWeeks[wIdx];
                    var count = 0;
                    decimal weekPnl = 0m;

                    for (var tIdx = 0; tIdx < completedTrips.Count; tIdx++)
                    {
                        var trip = completedTrips[tIdx];
                        if (trip.CloseTimeUtcMs >= week.WeekStartUtcMs && trip.CloseTimeUtcMs < week.WeekEndUtcMs)
                        {
                            count++;
                            weekPnl += trip.NetProfitEur;
                        }
                    }

                    eligibleWeekCounts[week.WeekKey] = count;
                    if (count < minEligibleWeekTrips)
                        minEligibleWeekTrips = count;
                    if (count >= Hard21MinCompleteRoundTripsPerEligibleWeek)
                        eligibleWeeksMeetingHard21++;
                    if (weekPnl > 0m)
                        positiveEligibleWeeks++;
                }

                hard21AllMet = eligibleWeeksMeetingHard21 == eligibleWeeksCount;
                if (!hard21AllMet)
                    rejections.Add("HARD21_ELIGIBLE_WEEK_BELOW_21");

                positiveWeekRecurrence = (double)positiveEligibleWeeks / eligibleWeeksCount;
            }
        }
        else if (input.ClosedTrades is null)
        {
            rejections.Add("HARD21_WEEKLY_HISTORY_REQUIRED");
        }
        else if (!invalidTimestamp && !rejections.Contains("INVALID_EVALUATION_WINDOW"))
        {
            if (completedTrips.Count == 0)
            {
                rejections.Add("HARD21_ELIGIBLE_WEEK_BELOW_21");
            }
            else
            {
                long minTs = long.MaxValue;
                long maxTs = long.MinValue;
                for (var i = 0; i < completedTrips.Count; i++)
                {
                    var ts = completedTrips[i].CloseTimeUtcMs;
                    if (ts < minTs) minTs = ts;
                    if (ts > maxTs) maxTs = ts;
                }

                var firstWeekStart = GetIsoWeekStartUtcMs(minTs);
                var lastWeekStart = GetIsoWeekStartUtcMs(maxTs);
                decimal spanWeeksDec = Math.Floor(((decimal)lastWeekStart - (decimal)firstWeekStart) / IsoWeekMs) + 1m;
                if (spanWeeksDec < 1m || spanWeeksDec > MaxRecurrenceWindows)
                {
                    rejections.Add("INVALID_TRADE_TIMESTAMP_SPAN");
                }
                else
                {
                    var weekCount = (int)spanWeeksDec;
                    var counts = new int[weekCount];
                    var pnls = new decimal[weekCount];

                    for (var i = 0; i < completedTrips.Count; i++)
                    {
                        var trip = completedTrips[i];
                        var wIdx = (int)((trip.CloseTimeUtcMs - firstWeekStart) / IsoWeekMs);
                        if (wIdx >= 0 && wIdx < weekCount)
                        {
                            counts[wIdx]++;
                            pnls[wIdx] += trip.NetProfitEur;
                        }
                    }

                    eligibleWeeksCount = weekCount;
                    minEligibleWeekTrips = int.MaxValue;
                    var positiveEligibleWeeks = 0;

                    for (var w = 0; w < weekCount; w++)
                    {
                        var weekStart = firstWeekStart + (w * IsoWeekMs);
                        var key = FormatIsoWeekKey(weekStart);
                        var c = counts[w];
                        eligibleWeekCounts[key] = c;
                        if (c < minEligibleWeekTrips)
                            minEligibleWeekTrips = c;
                        if (c >= Hard21MinCompleteRoundTripsPerEligibleWeek)
                            eligibleWeeksMeetingHard21++;
                        if (pnls[w] > 0m)
                            positiveEligibleWeeks++;
                    }

                    hard21AllMet = eligibleWeeksMeetingHard21 == eligibleWeeksCount;
                    if (!hard21AllMet)
                        rejections.Add("HARD21_ELIGIBLE_WEEK_BELOW_21");

                    positiveWeekRecurrence = (double)positiveEligibleWeeks / eligibleWeeksCount;
                }
            }
        }

        if (minEligibleWeekTrips == int.MaxValue)
            minEligibleWeekTrips = 0;

        if (rejections.Count > 0)
        {
            return new CleanSlateFitnessReceipt(
                Score: DisqualifiedScore,
                SearchEligible: false,
                Rejections: rejections.ToArray(),
                NetProfitEur: input.NetProfitEur,
                InitialEquityEur: input.InitialEquityEur,
                EffectiveMaxDrawdownFraction: effectiveDd,
                TotalTrades: input.TotalTrades,
                CompleteRoundTrips: completedTrips.Count,
                ExcludedNonCompleteEntries: excludedNonComplete,
                EligibleWeeksCount: eligibleWeeksCount,
                IneligibleWeeksCount: ineligibleWeeksCount,
                EligibleWeeksMeetingHard21: eligibleWeeksMeetingHard21,
                MinEligibleWeekRoundTrips: minEligibleWeekTrips,
                Hard21AllEligibleWeeksMet: hard21AllMet,
                EligibleWeekRoundTrips: eligibleWeekCounts,
                PositiveWeekRecurrence: positiveWeekRecurrence,
                MaxSingleTradeProfitShare: maxSingleShare);
        }

        // 1. Scale-invariant net return (works identically across 150, 200, 300, 500, 1000+ EUR).
        var netReturn = (double)(input.NetProfitEur / input.InitialEquityEur);
        var returnComponent = Math.Log(1.0d + netReturn) * 100.0d;

        // 2. Continuous drawdown headroom factor: smoothly rewards low DD and steeply penalizes approaching 30%.
        var ddCeilingDouble = (double)ddCeiling;
        var ddRatio = Math.Clamp((double)effectiveDd / ddCeilingDouble, 0.0d, 1.0d);
        var ddHeadroomFactor = Math.Pow(1.0d - ddRatio, 1.5d);

        // 3. Weekly positive NET recurrence across prospectively eligible weeks (zero incentive to force extra trades).
        var recurrenceFactor = 0.30d + (0.70d * positiveWeekRecurrence);

        // 4. Anti-spike concentration factor: penalizes single round trip dominating > 35% of gross positive profit.
        var excessConcentration = Math.Max(0.0d, maxSingleShare - 0.35d);
        var antiSpikeFactor = Math.Max(0.10d, 1.0d - (excessConcentration * 1.35d));

        // 5. Profit factor stabilizer (bounded log scaling).
        var pfStabilizer = Math.Min(2.0d, 0.5d + (0.5d * Math.Log(1.0d + effectiveProfitFactor)));

        var score = returnComponent * ddHeadroomFactor * recurrenceFactor * antiSpikeFactor * pfStabilizer;
        if (!double.IsFinite(score) || score <= 0.0d)
            return Reject(input.NetProfitEur, input.InitialEquityEur, effectiveDd, input.TotalTrades, "NON_FINITE_OR_NON_POSITIVE_SCORE");

        return new CleanSlateFitnessReceipt(
            Score: score,
            SearchEligible: true,
            Rejections: Array.Empty<string>(),
            NetProfitEur: input.NetProfitEur,
            InitialEquityEur: input.InitialEquityEur,
            EffectiveMaxDrawdownFraction: effectiveDd,
            TotalTrades: input.TotalTrades,
            CompleteRoundTrips: completedTrips.Count,
            ExcludedNonCompleteEntries: excludedNonComplete,
            EligibleWeeksCount: eligibleWeeksCount,
            IneligibleWeeksCount: ineligibleWeeksCount,
            EligibleWeeksMeetingHard21: eligibleWeeksMeetingHard21,
            MinEligibleWeekRoundTrips: minEligibleWeekTrips,
            Hard21AllEligibleWeeksMet: hard21AllMet,
            EligibleWeekRoundTrips: eligibleWeekCounts,
            PositiveWeekRecurrence: positiveWeekRecurrence,
            MaxSingleTradeProfitShare: maxSingleShare);
    }

    private static CleanSlateFitnessReceipt Reject(
        decimal netProfitEur,
        decimal initialEquityEur,
        decimal effectiveDd,
        int totalTrades,
        string reason) =>
        new(
            Score: DisqualifiedScore,
            SearchEligible: false,
            Rejections: new[] { reason },
            NetProfitEur: netProfitEur,
            InitialEquityEur: initialEquityEur,
            EffectiveMaxDrawdownFraction: effectiveDd,
            TotalTrades: totalTrades,
            CompleteRoundTrips: 0,
            ExcludedNonCompleteEntries: 0,
            EligibleWeeksCount: 0,
            IneligibleWeeksCount: 0,
            EligibleWeeksMeetingHard21: 0,
            MinEligibleWeekRoundTrips: 0,
            Hard21AllEligibleWeeksMet: false,
            EligibleWeekRoundTrips: new Dictionary<string, int>(StringComparer.Ordinal),
            PositiveWeekRecurrence: 0d,
            MaxSingleTradeProfitShare: 0d);
}
