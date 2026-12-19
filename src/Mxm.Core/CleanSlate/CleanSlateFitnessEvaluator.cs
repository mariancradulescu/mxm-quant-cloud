// MXM Val 4 / Stream W4-A: OWNER-Aligned Native cTrader Fitness Evaluator.
//
// Evaluates backtest/optimization fitness strictly aligned with OWNER objectives:
//   1. Positive NET profit (disqualifies <= 0 net profit).
//   2. Continuous Equity/Balance Drawdown STRICTLY < 30% (hard disqualification >= 30% or negative/corrupt).
//   3. HARD21 cadence & recurrence across 21-day windows (penalizes dead periods > 21 days
//      and non-recurrent equity curves; overflow-safe against extreme timestamps, R1-m2).
//   4. 100% win-rate handling (ProfitFactor == +Infinity with LosingTrades == 0 & WinningTrades > 0 ->
//      capped deterministically to MaxEffectiveProfitFactorCap, R1-M2).
//   5. Safe double -> decimal conversion without OverflowException or null-args crash (R1-M3).
//   6. Works identically for ANY positive initial equity (150, 200, 300, 500, 1000+ EUR),
//      zero external runtime dependencies, 100% deterministic.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record CleanSlateFitnessTradePoint(
    long CloseTimeUtcMs,
    decimal NetProfitEur);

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
    int MinTradesForQualification = CleanSlateFitnessEvaluator.DefaultMinTrades,
    decimal MaxAllowedDrawdownFraction = CleanSlateFitnessEvaluator.CanonicalHardDrawdownCeiling);

public sealed record CleanSlateFitnessReceipt(
    double Score,
    bool SearchEligible,
    string[] Rejections,
    decimal NetProfitEur,
    decimal InitialEquityEur,
    decimal EffectiveMaxDrawdownFraction,
    int TotalTrades,
    double MaxInterTradeGapDays,
    double ActiveWindowRecurrence,
    double PositiveWindowRecurrence,
    double MaxSingleTradeProfitShare);

public static class CleanSlateFitnessEvaluator
{
    public const double DisqualifiedScore = -1_000_000d;
    public const decimal CanonicalHardDrawdownCeiling = 0.30m;
    public const int DefaultMinTrades = 3;
    public const double Hard21MaxGapDays = 21.0d;
    public const long Window21DaysMs = 21L * 24L * 60L * 60L * 1000L;
    public const double MaxEffectiveProfitFactorCap = 20.0d;
    public const int MaxRecurrenceWindows = 10_000;
    private const double SafeDecimalMagnitudeLimit = 7.0e28d;

    public static CleanSlateFitnessReceipt RejectNullArgs() =>
        Reject(0m, 0m, 1m, 0, "NULL_FITNESS_ARGS");

    /// <summary>
    /// Overflow-safe double -> decimal converter (R1-M3). Never throws OverflowException.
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

    /// <summary>
    /// Fail-closed entry point from raw cTrader double metrics (GetFitnessArgs, R1-M3).
    /// Guards non-finite/overflowing doubles and preserves negative drawdown for fail-closed rejection.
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
        IReadOnlyList<(long CloseTimeUtcMs, double NetProfit)>? rawClosedTrades = null)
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
                var (closeTs, tradePnl) = rawClosedTrades[i];
                if (!TryConvertFiniteDoubleToDecimal(tradePnl, out var tradePnlDec))
                    return Reject(netProfitDec, inferredInitialEquity, Math.Max(eqDdFrac, balDdFrac), 0, "NON_FINITE_OR_OVERFLOW_TRADE_PNL");
                closedTrades.Add(new CleanSlateFitnessTradePoint(closeTs, tradePnlDec));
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
            ClosedTrades: closedTrades));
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

        var minTrades = Math.Max(1, input.MinTradesForQualification);
        if (input.TotalTrades < minTrades)
            rejections.Add("INSUFFICIENT_TRADE_COUNT");

        // R1-M2: Explicitly handle 100% win-rate (ProfitFactor == +Infinity when LosingTrades == 0 && WinningTrades > 0 && NetProfit > 0)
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

        // Compute cadence, recurrence, and single-trade spike concentration from closed trades when provided.
        double maxGapDays = 0d;
        double activeRecurrence = 1d;
        double positiveRecurrence = 1d;
        double maxSingleShare = 0d;

        if (input.ClosedTrades is { Count: > 0 } rawTrades)
        {
            var sorted = new List<CleanSlateFitnessTradePoint>(rawTrades.Count);
            decimal positiveGross = 0m;
            decimal maxPositiveTrade = 0m;
            for (var i = 0; i < rawTrades.Count; i++)
            {
                var t = rawTrades[i];
                if (t is null) continue;
                sorted.Add(t);
                if (t.NetProfitEur > 0m)
                {
                    positiveGross += t.NetProfitEur;
                    if (t.NetProfitEur > maxPositiveTrade)
                        maxPositiveTrade = t.NetProfitEur;
                }
            }

            if (positiveGross > 0m)
                maxSingleShare = (double)(maxPositiveTrade / positiveGross);

            sorted.Sort((a, b) => a.CloseTimeUtcMs.CompareTo(b.CloseTimeUtcMs));

            if (sorted.Count >= 2)
            {
                // R1-m2: Overflow-safe span & windowCount computation (eliminates W13 silent int overflow / OOM).
                decimal spanMsDec = (decimal)sorted[^1].CloseTimeUtcMs - (decimal)sorted[0].CloseTimeUtcMs;
                decimal rawWindowsDec = Math.Floor(spanMsDec / Window21DaysMs) + 1m;
                if (spanMsDec < 0m || rawWindowsDec > MaxRecurrenceWindows)
                {
                    rejections.Add("INVALID_TRADE_TIMESTAMP_SPAN");
                }
                else
                {
                    decimal maxGapMsDec = 0m;
                    for (var i = 1; i < sorted.Count; i++)
                    {
                        var gapDec = (decimal)sorted[i].CloseTimeUtcMs - (decimal)sorted[i - 1].CloseTimeUtcMs;
                        if (gapDec > maxGapMsDec) maxGapMsDec = gapDec;
                    }
                    maxGapDays = (double)(maxGapMsDec / (24m * 60m * 60m * 1000m));

                    var windowCount = Math.Max(1, (int)rawWindowsDec);
                    if (windowCount > 1)
                    {
                        var windowPnl = new decimal[windowCount];
                        var windowTrades = new int[windowCount];
                        var startMsDec = (decimal)sorted[0].CloseTimeUtcMs;
                        for (var i = 0; i < sorted.Count; i++)
                        {
                            var idxDec = Math.Floor(((decimal)sorted[i].CloseTimeUtcMs - startMsDec) / Window21DaysMs);
                            var idx = (int)Math.Min(windowCount - 1, Math.Max(0, (int)idxDec));
                            windowTrades[idx]++;
                            windowPnl[idx] += sorted[i].NetProfitEur;
                        }

                        int activeWindows = 0;
                        int positiveWindows = 0;
                        for (var w = 0; w < windowCount; w++)
                        {
                            if (windowTrades[w] > 0) activeWindows++;
                            if (windowPnl[w] > 0m) positiveWindows++;
                        }
                        activeRecurrence = (double)activeWindows / windowCount;
                        positiveRecurrence = (double)positiveWindows / windowCount;
                    }
                }
            }
        }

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
                MaxInterTradeGapDays: maxGapDays,
                ActiveWindowRecurrence: activeRecurrence,
                PositiveWindowRecurrence: positiveRecurrence,
                MaxSingleTradeProfitShare: maxSingleShare);
        }

        // 1. Scale-invariant net return (works identically across 150, 200, 300, 500, 1000+ EUR).
        var netReturn = (double)(input.NetProfitEur / input.InitialEquityEur);
        var returnComponent = Math.Log(1.0d + netReturn) * 100.0d;

        // 2. Continuous drawdown headroom factor: smoothly rewards low DD and steeply penalizes approaching 30%.
        var ddCeilingDouble = (double)ddCeiling;
        var ddRatio = Math.Clamp((double)effectiveDd / ddCeilingDouble, 0.0d, 1.0d);
        var ddHeadroomFactor = Math.Pow(1.0d - ddRatio, 1.5d);

        // 3. HARD21 cadence penalty if max inter-trade gap exceeds 21 days.
        var cadenceFactor = maxGapDays <= Hard21MaxGapDays
            ? 1.0d
            : Math.Max(0.10d, Hard21MaxGapDays / maxGapDays);

        // 4. Multi-window recurrence factor (rewards steady profit across 21-day windows, not one lucky burst).
        var recurrenceFactor = 0.25d + (0.35d * activeRecurrence) + (0.40d * positiveRecurrence);

        // 5. Anti-spike concentration factor: penalizes single trade dominating > 35% of gross positive profit.
        var excessConcentration = Math.Max(0.0d, maxSingleShare - 0.35d);
        var antiSpikeFactor = Math.Max(0.10d, 1.0d - (excessConcentration * 1.35d));

        // 6. Profit factor stabilizer (bounded log scaling).
        var pfStabilizer = Math.Min(2.0d, 0.5d + (0.5d * Math.Log(1.0d + effectiveProfitFactor)));

        // 7. Trade sample confidence factor (saturates at 30 trades).
        var sampleConfidence = Math.Min(1.0d, Math.Sqrt(input.TotalTrades / 30.0d));

        var score = returnComponent * ddHeadroomFactor * cadenceFactor * recurrenceFactor * antiSpikeFactor * pfStabilizer * sampleConfidence;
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
            MaxInterTradeGapDays: maxGapDays,
            ActiveWindowRecurrence: activeRecurrence,
            PositiveWindowRecurrence: positiveRecurrence,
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
            MaxInterTradeGapDays: 0d,
            ActiveWindowRecurrence: 0d,
            PositiveWindowRecurrence: 0d,
            MaxSingleTradeProfitShare: 0d);
}
