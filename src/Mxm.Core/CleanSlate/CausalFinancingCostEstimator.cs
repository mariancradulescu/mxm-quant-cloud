// MXM Val 3 C1 — Strictly causal financing / swap cost estimator in basis points.
//
// Design contract:
//  * Pure C# .NET 10 computation: zero LocalStorage, zero I/O, zero DateTime.Now/UtcNow,
//    zero Random, zero Math.Exp (uses only + - * / and integer calendar arithmetic).
//  * Strictly causal: uses ONLY the decision bar close timestamp (t) and contract swap
//    schedule known at t to estimate financing cost over (t, t + horizonHours].
//  * Conservative / fail-closed: only adverse financing (cost > 0) increases CostBps;
//    positive carry never inflates expected edge above gross return, and non-finite inputs
//    fall back fail-closed to a positive sentinel or zero-safe clamp as documented.
// Synthetic checks only; nothing here is an economic qualification.
namespace Mxm.Core.CleanSlate;

/// <summary>
/// Per-symbol causal swap/financing schedule known at decision time t.
/// Sign convention for daily rates in bps:
///   negative = adverse financing paid by the position (cost),
///   positive = favorable carry received by the position.
/// </summary>
public readonly record struct CausalFinancingProfile(
    double SwapLongBpsPerDay,
    double SwapShortBpsPerDay,
    DayOfWeek TripleSwapDayOfWeek = DayOfWeek.Wednesday,
    int RolloverHourUtc = 21,
    bool UseProrataFloorWhenNoRollover = false,
    long? DecisionCloseTimeUtcMs = null,
    bool ChargeSwapAtWeekends = false);

public static class CausalFinancingCostEstimator
{
    public const long HourMs = 3_600_000L;
    public const long DayMs = 86_400_000L;

    /// <summary>
    /// Counts the exact number of swap-charge days accrued over the half-open interval
    /// (decisionCloseTimeUtcMs, decisionCloseTimeUtcMs + horizonHours * 1h], respecting
    /// the broker rollover hour (UTC) and triple-swap weekday (typically Wednesday).
    /// Strictly causal: depends solely on the closed bar timestamp and fixed schedule.
    /// </summary>
    public static int CountEffectiveSwapDays(
        long decisionCloseTimeUtcMs,
        int horizonHours,
        DayOfWeek tripleSwapDayOfWeek = DayOfWeek.Wednesday,
        int rolloverHourUtc = 21,
        bool chargeWeekends = false)
    {
        if (horizonHours <= 0) return 0;
        if (rolloverHourUtc < 0 || rolloverHourUtc > 23)
            throw new ArgumentOutOfRangeException(nameof(rolloverHourUtc), "Rollover hour must be in [0, 23].");

        var startUtc = DateTimeOffset.FromUnixTimeMilliseconds(decisionCloseTimeUtcMs).UtcDateTime;
        var endMs = decisionCloseTimeUtcMs + (long)horizonHours * HourMs;

        // First candidate rollover instant on the UTC calendar date of startUtc.
        var dayStart = new DateTime(startUtc.Year, startUtc.Month, startUtc.Day, rolloverHourUtc, 0, 0, DateTimeKind.Utc);
        var rolloverMs = new DateTimeOffset(dayStart, TimeSpan.Zero).ToUnixTimeMilliseconds();
        if (rolloverMs <= decisionCloseTimeUtcMs)
            rolloverMs += DayMs;

        var effectiveDays = 0;
        while (rolloverMs <= endMs)
        {
            var rolloverDate = DateTimeOffset.FromUnixTimeMilliseconds(rolloverMs).UtcDateTime;
            var dow = rolloverDate.DayOfWeek;
            if (chargeWeekends)
            {
                // 7/7 instruments (e.g. Crypto) charge 1x every calendar day (never 3x Wed + Sat/Sun = 9d/wk).
                effectiveDays += 1;
            }
            else if (dow != DayOfWeek.Saturday && dow != DayOfWeek.Sunday)
            {
                // FX/CFD markets do not charge discrete weekend rollovers on Saturday/Sunday
                // (weekend days are priced into the triple-swap weekday).
                effectiveDays += dow == tripleSwapDayOfWeek ? 3 : 1;
            }
            rolloverMs += DayMs;
        }

        return effectiveDays;
    }

    /// <summary>
    /// Estimates signed financing in bps over (decisionCloseTimeUtcMs, decisionCloseTimeUtcMs + horizonHours].
    /// Negative = adverse financing paid; positive = favorable carry.
    /// </summary>
    public static double EstimateSignedSwapBps(
        int direction,
        int horizonHours,
        long decisionCloseTimeUtcMs,
        CausalFinancingProfile profile)
    {
        if (direction == 0 || horizonHours <= 0) return 0d;

        var dailyBps = direction > 0 ? profile.SwapLongBpsPerDay : profile.SwapShortBpsPerDay;
        // M31-m1 fail-closed: non-finite swap rates must NEVER silently evaluate to 0 cost.
        if (!double.IsFinite(dailyBps)) return double.NaN;
        if (dailyBps == 0d) return 0d;

        var effectiveDays = CountEffectiveSwapDays(
            decisionCloseTimeUtcMs,
            horizonHours,
            profile.TripleSwapDayOfWeek,
            profile.RolloverHourUtc,
            profile.ChargeSwapAtWeekends);

        double multiplier = effectiveDays;
        if (effectiveDays == 0 && profile.UseProrataFloorWhenNoRollover)
        {
            multiplier = horizonHours / 24d;
        }

        var signed = dailyBps * multiplier;
        return double.IsFinite(signed) ? signed : double.NaN;
    }

    /// <summary>
    /// Estimates conservative adverse financing cost in bps (>= 0) to add to CostBps
    /// before signal evaluation. Only adverse financing (signed swap &lt; 0) increases CostBps;
    /// favorable carry returns 0 so positive swap never masks negative price edge.
    /// M31-m1 fail-closed: non-finite swap rates return double.PositiveInfinity so downstream
    /// gates reject the candidate rather than treating corrupt financing as zero cost.
    /// </summary>
    public static double EstimateAdverseSwapBps(
        int direction,
        int horizonHours,
        long decisionCloseTimeUtcMs,
        CausalFinancingProfile profile)
    {
        var signed = EstimateSignedSwapBps(direction, horizonHours, decisionCloseTimeUtcMs, profile);
        if (!double.IsFinite(signed)) return double.PositiveInfinity;
        return signed < 0d ? -signed : 0d;
    }

    /// <summary>
    /// Converts an adverse expected swap amount in EUR (negative = cost) and position notional
    /// in EUR into a non-negative adverse financing cost in basis points.
    /// </summary>
    public static double AdverseSwapBpsFromEur(decimal expectedSwapEur, decimal notionalEur)
    {
        if (expectedSwapEur >= 0m || notionalEur <= 0m) return 0d;
        var bps = (double)(-expectedSwapEur / notionalEur * 10_000m);
        return double.IsFinite(bps) && bps > 0d ? bps : 0d;
    }

    /// <summary>
    /// Converts a signed swap amount in EUR (negative = cost, positive = credit) and notional
    /// in EUR into a signed bps value.
    /// </summary>
    public static double SignedSwapBpsFromEur(decimal expectedSwapEur, decimal notionalEur)
    {
        if (expectedSwapEur == 0m || notionalEur <= 0m) return 0d;
        var bps = (double)(expectedSwapEur / notionalEur * 10_000m);
        return double.IsFinite(bps) ? bps : 0d;
    }

    /// <summary>
    /// Canonical Core-Replay-Cloud discrete rollover swap-day counter over the half-open interval
    /// (entryTimeUtcMs, endTimeUtcMs], respecting rolloverUtcMinute (default 1320 = 22:00 UTC),
    /// triple-swap weekday (default Wednesday = 3x), and weekend rollover skip.
    /// </summary>
    public static int CountRolloverSwapDays(
        long entryTimeUtcMs,
        long endTimeUtcMs,
        int rolloverUtcMinute = 1320,
        DayOfWeek tripleSwapDayOfWeek = DayOfWeek.Wednesday,
        bool chargeWeekends = false)
    {
        if (endTimeUtcMs <= entryTimeUtcMs || rolloverUtcMinute < 0 || rolloverUtcMinute >= 1440)
            return 0;

        var startUtc = DateTimeOffset.FromUnixTimeMilliseconds(entryTimeUtcMs).UtcDateTime;
        var rolloverHour = rolloverUtcMinute / 60;
        var rolloverMin = rolloverUtcMinute % 60;
        var dayStart = new DateTime(startUtc.Year, startUtc.Month, startUtc.Day, rolloverHour, rolloverMin, 0, DateTimeKind.Utc);
        var rolloverMs = new DateTimeOffset(dayStart, TimeSpan.Zero).ToUnixTimeMilliseconds();
        if (rolloverMs <= entryTimeUtcMs)
            rolloverMs += DayMs;

        var totalDays = 0;
        while (rolloverMs <= endTimeUtcMs)
        {
            var dow = DateTimeOffset.FromUnixTimeMilliseconds(rolloverMs).UtcDateTime.DayOfWeek;
            if (chargeWeekends)
            {
                // R1-m1: 7/7 instruments (e.g. Crypto) charge 1x every calendar day (never 3x Wed + Sat/Sun = 9d/wk).
                totalDays += 1;
            }
            else if (dow != DayOfWeek.Saturday && dow != DayOfWeek.Sunday)
            {
                totalDays += dow == tripleSwapDayOfWeek ? 3 : 1;
            }
            rolloverMs += DayMs;
        }

        return totalDays;
    }

    /// <summary>
    /// Canonical Core-Replay-Cloud causal adverse swap cost per unit in EUR over
    /// (decisionCloseTimeUtcMs, decisionCloseTimeUtcMs + horizonHours * 1h], respecting daily
    /// rollover and triple-swap Wednesday (3x Wed). Replaces linear horizonHours/24 approximations.
    /// </summary>
    public static decimal EstimateCausalAdverseSwapPerUnitEur(
        decimal adverseSwapPerDayPerUnitEur,
        long decisionCloseTimeUtcMs,
        int horizonHours,
        int rolloverUtcMinute = 1320,
        DayOfWeek tripleSwapDayOfWeek = DayOfWeek.Wednesday,
        bool chargeWeekends = false)
    {
        if (adverseSwapPerDayPerUnitEur <= 0m || horizonHours <= 0)
            return 0m;

        var endUtcMs = checked(decisionCloseTimeUtcMs + (long)horizonHours * HourMs);
        var effectiveDays = CountRolloverSwapDays(
            decisionCloseTimeUtcMs,
            endUtcMs,
            rolloverUtcMinute,
            tripleSwapDayOfWeek,
            chargeWeekends);
        return effectiveDays > 0 ? checked(adverseSwapPerDayPerUnitEur * effectiveDays) : 0m;
    }

    /// <summary>
    /// Converts a non-negative daily swap cost per unit in EUR into a CausalFinancingProfile
    /// with symmetric adverse daily bps (for replay bars providing a single conservative daily swap cost).
    /// </summary>
    public static CausalFinancingProfile FromAdverseDailySwapPerUnitEur(
        decimal adverseSwapPerDayPerUnitEur,
        decimal referenceMidPrice,
        decimal eurPerUnitPerPrice,
        DayOfWeek tripleSwapDayOfWeek = DayOfWeek.Wednesday,
        int rolloverHourUtc = 21,
        bool useProrataFloorWhenNoRollover = true,
        long? decisionCloseTimeUtcMs = null,
        bool chargeWeekends = false)
    {
        if (adverseSwapPerDayPerUnitEur <= 0m || referenceMidPrice <= 0m || eurPerUnitPerPrice <= 0m)
            return new CausalFinancingProfile(0d, 0d, tripleSwapDayOfWeek, rolloverHourUtc, useProrataFloorWhenNoRollover, decisionCloseTimeUtcMs, chargeWeekends);

        var notionalPerUnitEur = referenceMidPrice * eurPerUnitPerPrice;
        var adverseBpsPerDay = (double)(adverseSwapPerDayPerUnitEur / notionalPerUnitEur * 10_000m);
        if (!double.IsFinite(adverseBpsPerDay))
            adverseBpsPerDay = double.PositiveInfinity;
        else if (adverseBpsPerDay < 0d)
            adverseBpsPerDay = 0d;

        return new CausalFinancingProfile(
            SwapLongBpsPerDay: -adverseBpsPerDay,
            SwapShortBpsPerDay: -adverseBpsPerDay,
            TripleSwapDayOfWeek: tripleSwapDayOfWeek,
            RolloverHourUtc: rolloverHourUtc,
            UseProrataFloorWhenNoRollover: useProrataFloorWhenNoRollover,
            DecisionCloseTimeUtcMs: decisionCloseTimeUtcMs,
            ChargeSwapAtWeekends: chargeWeekends);
    }
}
