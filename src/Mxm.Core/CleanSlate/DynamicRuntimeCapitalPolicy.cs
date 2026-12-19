// MXM Val 4 / Stream W4-A: Dynamic Runtime Capital Policy & Stateless Order Label Codec.
//
// Guarantees:
//   * ZERO hardcoded 300 EUR constants in LiveOperational runtime eligibility or sizing.
//   * Operates dynamically for ANY strictly positive runtime equity/balance (e.g., 150, 200, 300, 500, 1000+ EUR).
//   * Stateless idempotent order label codec (MXM/CS/H{h}/{sym}/{dir}/{ts}) allows deterministic
//     BarsHeld & HorizonExit reconstruction across arbitrary cTrader Cloud stop/restart cycles
//     with ZERO LocalStorage.
#nullable enable
using System;
using System.Globalization;

namespace Mxm.Core.CleanSlate;

public sealed record CleanSlateDynamicSymbolEligibilityResult(
    string Symbol,
    bool IsEligible,
    string Reason,
    decimal CurrentEquityEur,
    decimal FreeMarginEur,
    decimal MinVolumeMarginEur,
    decimal MinVolumeRoundTripCostEur,
    decimal AvailableDrawdownHeadroomEur);

public sealed record CleanSlateParsedOrderLabel(
    int HorizonBars,
    string Symbol,
    int Direction,
    long SignalTimestampUtcMs,
    string RawLabel);

public static class DynamicRuntimeCapitalPolicy
{
    /// <summary>
    /// Evaluates whether a symbol is dynamically admissible at the ACTUAL current runtime equity
    /// and free margin (any strictly positive capital: 150, 200, 300, 500, 1000+ EUR).
    /// NEVER references a hardcoded 300 EUR constant.
    /// </summary>
    public static CleanSlateDynamicSymbolEligibilityResult EvaluateSymbolEligibility(
        string symbol,
        decimal currentEquityEur,
        decimal freeMarginEur,
        decimal floorEur,
        decimal minVolumeUnits,
        decimal marginPerUnitEur,
        decimal entryCostPerUnitEur,
        decimal closeCostPerUnitEur,
        decimal minimumCommissionEur,
        ContinuousRiskConfig? riskConfig = null)
    {
        var sym = string.IsNullOrWhiteSpace(symbol) ? "UNKNOWN" : symbol.Trim();
        _ = riskConfig ?? ContinuousRiskConfig.Canonical;

        if (currentEquityEur <= 0m)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "NON_POSITIVE_RUNTIME_EQUITY",
                currentEquityEur, freeMarginEur, 0m, 0m, 0m);
        }

        if (minVolumeUnits <= 0m || marginPerUnitEur <= 0m || entryCostPerUnitEur < 0m || closeCostPerUnitEur < 0m || minimumCommissionEur < 0m)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "INVALID_CONTRACT_TERMS",
                currentEquityEur, freeMarginEur, 0m, 0m, 0m);
        }

        decimal minVolMarginEur;
        decimal minVolEntryCostEur;
        decimal minVolCloseCostEur;
        decimal minVolRoundTripCostEur;
        decimal headroomEur;
        try
        {
            minVolMarginEur = checked(minVolumeUnits * marginPerUnitEur);
            minVolEntryCostEur = Math.Max(checked(minVolumeUnits * entryCostPerUnitEur), minimumCommissionEur);
            minVolCloseCostEur = Math.Max(checked(minVolumeUnits * closeCostPerUnitEur), minimumCommissionEur);
            minVolRoundTripCostEur = checked(minVolEntryCostEur + minVolCloseCostEur);
            headroomEur = currentEquityEur - floorEur;
        }
        catch (OverflowException)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "ARITHMETIC_OVERFLOW",
                currentEquityEur, freeMarginEur, 0m, 0m, 0m);
        }

        if (headroomEur <= 0m)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "BELOW_OR_AT_DRAWDOWN_FLOOR",
                currentEquityEur, freeMarginEur, minVolMarginEur, minVolRoundTripCostEur, headroomEur);
        }

        var maxAllowedMarginEur = currentEquityEur * NativeContinuousRiskAllocator.MarginCapFraction;
        if (minVolMarginEur > maxAllowedMarginEur)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "MIN_VOLUME_EXCEEDS_DYNAMIC_MARGIN_CAP",
                currentEquityEur, freeMarginEur, minVolMarginEur, minVolRoundTripCostEur, headroomEur);
        }

        if (freeMarginEur < minVolMarginEur)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "INSUFFICIENT_FREE_MARGIN_FOR_MIN_VOLUME",
                currentEquityEur, freeMarginEur, minVolMarginEur, minVolRoundTripCostEur, headroomEur);
        }

        if (minVolRoundTripCostEur >= headroomEur)
        {
            return new CleanSlateDynamicSymbolEligibilityResult(
                sym, false, "MIN_VOLUME_COST_EXCEEDS_HEADROOM",
                currentEquityEur, freeMarginEur, minVolMarginEur, minVolRoundTripCostEur, headroomEur);
        }

        return new CleanSlateDynamicSymbolEligibilityResult(
            sym, true, "ELIGIBLE_AT_RUNTIME_EQUITY",
            currentEquityEur, freeMarginEur, minVolMarginEur, minVolRoundTripCostEur, headroomEur);
    }
}

public static class CleanSlateOrderLabel
{
    public const string Prefix = "MXM/CS/";

    public static string Format(int horizonBars, string symbol, int direction, long signalTimestampUtcMs)
    {
        if (horizonBars <= 0)
            throw new ArgumentOutOfRangeException(nameof(horizonBars), "HorizonBars must be strictly positive.");
        if (string.IsNullOrWhiteSpace(symbol))
            throw new ArgumentException("Symbol must be non-empty.", nameof(symbol));
        if (direction != 1 && direction != -1)
            throw new ArgumentOutOfRangeException(nameof(direction), "Direction must be +1 or -1.");
        if (signalTimestampUtcMs < 0L)
            throw new ArgumentOutOfRangeException(nameof(signalTimestampUtcMs), "Timestamp must be non-negative.");

        var cleanSym = symbol.Trim().Replace('/', '_').ToUpperInvariant();
        var dirToken = direction > 0 ? "L" : "S";
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0}H{1}/{2}/{3}/{4}",
            Prefix,
            horizonBars,
            cleanSym,
            dirToken,
            signalTimestampUtcMs);
    }

    public static bool TryParse(string? label, out CleanSlateParsedOrderLabel? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(label))
            return false;
        if (!label.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var parts = label.Split('/');
        // Expected: ["MXM", "CS", "H{horizon}", "{symbol}", "{L|S}", "{timestampUtcMs}"]
        if (parts.Length != 6)
            return false;
        if (!string.Equals(parts[0], "MXM", StringComparison.Ordinal) ||
            !string.Equals(parts[1], "CS", StringComparison.Ordinal))
            return false;
        if (parts[2].Length < 2 || parts[2][0] != 'H')
            return false;
        if (!int.TryParse(parts[2].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var horizon) || horizon <= 0)
            return false;
        if (string.IsNullOrWhiteSpace(parts[3]))
            return false;

        int direction;
        if (string.Equals(parts[4], "L", StringComparison.Ordinal))
            direction = 1;
        else if (string.Equals(parts[4], "S", StringComparison.Ordinal))
            direction = -1;
        else
            return false;

        if (!long.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out var ts) || ts < 0L)
            return false;

        parsed = new CleanSlateParsedOrderLabel(horizon, parts[3], direction, ts, label);
        return true;
    }

    /// <summary>
    /// Resolves canonical bar period in milliseconds from a cTrader TimeFrame name (R1-M1).
    /// Eliminates weekend-gap distortion from taking delta of the last two bar open times.
    /// </summary>
    public static long ResolveCanonicalTimeFramePeriodMs(string? timeFrameName)
    {
        if (string.IsNullOrWhiteSpace(timeFrameName))
            return 3_600_000L; // H1 canonical default

        return timeFrameName.Trim() switch
        {
            "Minute" or "m1" or "M1" => 60_000L,
            "Minute2" or "m2" or "M2" => 120_000L,
            "Minute3" or "m3" or "M3" => 180_000L,
            "Minute4" or "m4" or "M4" => 240_000L,
            "Minute5" or "m5" or "M5" => 300_000L,
            "Minute10" or "m10" or "M10" => 600_000L,
            "Minute15" or "m15" or "M15" => 900_000L,
            "Minute30" or "m30" or "M30" => 1_800_000L,
            "Hour" or "h1" or "H1" => 3_600_000L,
            "Hour2" or "h2" or "H2" => 7_200_000L,
            "Hour4" or "h4" or "H4" => 14_400_000L,
            "Hour6" or "h6" or "H6" => 21_600_000L,
            "Hour8" or "h8" or "H8" => 28_800_000L,
            "Hour12" or "h12" or "H12" => 43_200_000L,
            "Daily" or "D1" or "d1" => 86_400_000L,
            _ => 3_600_000L,
        };
    }

    /// <summary>
    /// Statelessly counts actual closed bars in a symbol's broker bar series strictly after EntryTimeUtcMs
    /// and up to currentBarTimeUtcMs (R1-M1). Immune to weekends, holidays, and maintenance closures.
    /// </summary>
    public static int ComputeBarsHeldFromClosedBarTimes(
        long entryTimeUtcMs,
        long currentBarTimeUtcMs,
        System.Collections.Generic.IReadOnlyList<long>? closedBarOpenTimesUtcMs)
    {
        if (closedBarOpenTimesUtcMs is null || closedBarOpenTimesUtcMs.Count == 0 || currentBarTimeUtcMs <= entryTimeUtcMs)
            return 0;

        var seen = new System.Collections.Generic.HashSet<long>();
        for (var i = 0; i < closedBarOpenTimesUtcMs.Count; i++)
        {
            var ts = closedBarOpenTimesUtcMs[i];
            if (ts > entryTimeUtcMs && ts <= currentBarTimeUtcMs)
                seen.Add(ts);
        }
        return seen.Count;
    }

    /// <summary>
    /// Statelessly computes closed market bars held from EntryTimeUtcMs to currentBarTimeUtcMs,
    /// excluding closed-market/weekend hours via MarketHoursSchedule or FX weekend window (R1-M1).
    /// Zero LocalStorage required across stop/restart cycles.
    /// </summary>
    public static int ComputeBarsHeld(
        long entryTimeUtcMs,
        long currentBarTimeUtcMs,
        long barPeriodMs,
        MarketHoursSchedule? marketHours = null)
    {
        if (barPeriodMs <= 0L || currentBarTimeUtcMs <= entryTimeUtcMs)
            return 0;

        var elapsed = currentBarTimeUtcMs - entryTimeUtcMs;
        var rawSteps = elapsed / barPeriodMs;
        if (rawSteps <= 0L)
            return 0;

        // Bound iteration count for adversarial/corrupt timestamp spans.
        const long maxSteppedBars = 100_000L;
        if (rawSteps > maxSteppedBars)
            return (int)maxSteppedBars;

        var held = 0;
        for (var step = 1L; step <= rawSteps; step++)
        {
            var barTs = entryTimeUtcMs + (step * barPeriodMs);
            var isOpen = marketHours is not null
                ? marketHours.IsMarketOpen(barTs)
                : !IsDefaultFxWeekendClose(barTs);
            if (isOpen)
                held++;
        }
        return held;
    }

    public static bool IsHorizonReached(
        long entryTimeUtcMs,
        long currentBarTimeUtcMs,
        long barPeriodMs,
        int horizonBars,
        MarketHoursSchedule? marketHours = null)
    {
        if (horizonBars <= 0)
            return false;
        return ComputeBarsHeld(entryTimeUtcMs, currentBarTimeUtcMs, barPeriodMs, marketHours) >= horizonBars;
    }

    private static bool IsDefaultFxWeekendClose(long utcMs)
    {
        var dto = DateTimeOffset.FromUnixTimeMilliseconds(utcMs);
        return dto.DayOfWeek switch
        {
            DayOfWeek.Saturday => true,
            DayOfWeek.Friday => dto.Hour >= 22,
            DayOfWeek.Sunday => dto.Hour < 22,
            _ => false,
        };
    }
}
