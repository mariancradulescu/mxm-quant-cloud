// MXM Gate 1 (2026-12-24): native constructor of the pre-cash-flow equity interval [L, H].
// Pure, deterministic, zero I/O. Fails closed (IsDemonstrated = false, explicit refusal codes) whenever ANY required native
// source is missing: realized balance after the flow, complete exposure evidence (entry time/price, side, volume), commission,
// swap accrued at the flow instant, bid/ask tick coverage spanning the flow instant, and FX conversion tick coverage.
// Transaction.MinEquity/MaxEquity are deliberately NOT inputs: their documented semantics ("account min/max equity after
// transaction") do not define a window that bounds the pre-flow equity.
//
// Declared assumptions (must hold for the interval to be valid):
//   A1 at most one swap charge is booked per position in any interval shorter than 24 h (daily rollover; the triple-swap
//      day is one tripled charge, cf. Symbol.Swap3DaysRollover). Swap at the entry instant is exactly 0.
//   A2 the broker marks open positions at the last bid (long) / ask (short) tick at or before the flow instant; timestamp
//      misalignment between broker transaction time and tick time is bounded by ClockToleranceMs (hull of all ticks in
//      [last tick <= t - tol, t + tol]).
//   A3 open-position equity contribution includes commission in [-|round-trip commission|, 0] (any convention covered).
//   A4 broker cent rounding: +/- 0.01 EUR per open position.
//   A5 (late-evidence remedy R2) PreFlowQuoteSeries.CoverageEndUtcMs, when set, declares the tick history complete up to that
//      instant (GetTicks/Bars read at ledger capture); without it, coverage of an instant requires a tick at or after it.
//
// Late-evidence remedy (R2/R4, 2026-12-24): besides [L, H] at the flow instant, the builder derives the evidence time t_e
// (latest instant the interval depends on: flow + tolerance, swap bracket end of every position open at the flow) and a
// native equity envelope [E_lo_min, E_hi_max] over the whole window [t_flow, t_e], segmented at every ledger event in the
// window (balance from BalanceAfterEur, floating from bid/ask + FX tick hull per segment, swap hull, commission, rounding).
// Any missing window source => WindowRefusals non-empty => the engine keeps the suspension (live and restart identically).
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Mxm.Core.CleanSlate;

public sealed record PreFlowSwapSnapshot(long TimestampUtcMs, decimal SwapEur);

/// <summary>One ledger exposure (closed deal or open position), fields nullable exactly as the broker surface may omit them.</summary>
public sealed record PreFlowPositionEvidence(
    string PositionId,
    string Symbol,
    int? Direction,
    decimal? VolumeUnits,
    decimal? EntryPrice,
    long? EntryTimeUtcMs,
    long? CloseTimeUtcMs,
    bool ClosedAfterSameTimestampCashFlows,
    decimal? CommissionRoundTripEur,
    IReadOnlyList<PreFlowSwapSnapshot>? LaterSwapSnapshots);

public sealed record PreFlowQuoteSeries(string Symbol, IReadOnlyList<HistoricalTickPoint>? Ticks, bool IsTruncated = false, long? CoverageEndUtcMs = null);

/// <summary>Ledger balance event (cash flow or realized deal) with the broker BalanceAfter, used for the window envelope.</summary>
public sealed record PreFlowBalanceEvent(long TimestampUtcMs, decimal? BalanceAfterEur, bool IsCashFlow, long Id);

public enum PreFlowConversionKind
{
    QuoteIsEur = 0,
    /// <summary>FX symbol price = EUR per 1 unit of quote currency (e.g. GBPEUR for a GBP-quoted symbol).</summary>
    DirectQuoteToEur = 1,
    /// <summary>FX symbol price = quote currency per 1 EUR (e.g. EURUSD for a USD-quoted symbol); rate = 1/price.</summary>
    InverseEurQuote = 2,
}

public sealed record PreFlowConversion(PreFlowConversionKind Kind, string? FxSymbol = null);

public sealed record PreFlowMarketEvidence(
    IReadOnlyDictionary<string, PreFlowQuoteSeries> QuoteSeries,
    IReadOnlyDictionary<string, PreFlowConversion> ConversionBySymbol,
    long ClockToleranceMs = 1000L);

public sealed record PreCashFlowEquityInterval(
    bool IsDemonstrated,
    decimal LowerEur,
    decimal UpperEur,
    IReadOnlyList<string> Refusals,
    int OpenPositionsCovered,
    long EvidenceTimeUtcMs = 0L,
    decimal? WindowEquityLowerEur = null,
    decimal? WindowEquityUpperEur = null,
    IReadOnlyList<string>? WindowRefusals = null)
{
    public static PreCashFlowEquityInterval Refused(IReadOnlyList<string> refusals) => new(false, 0m, 0m, refusals, 0);
    public string RefusalSummary => Refusals.Count == 0 ? "" : string.Join("|", Refusals);
    /// <summary>True when the native equity envelope over [t_flow, t_e] is demonstrated (R2 prerequisite).</summary>
    public bool IsWindowDemonstrated => IsDemonstrated && WindowEquityLowerEur.HasValue && WindowEquityUpperEur.HasValue &&
                                        (WindowRefusals is null || WindowRefusals.Count == 0);
    public string WindowRefusalSummary => WindowRefusals is null || WindowRefusals.Count == 0
        ? (WindowEquityLowerEur.HasValue ? "" : "WINDOW_EQUITY_LOWER_BOUND_MISSING")
        : string.Join("|", WindowRefusals);
}

public static class PreCashFlowEquityIntervalBuilder
{
    public const long SwapBracketMaxSpanMs = 86_400_000L - 1L; // strictly shorter than 24 h (A1)
    public const decimal RoundingPerPositionEur = 0.01m;      // A4
    public const string RefusalPrefix = "PRE_FLOW_INTERVAL_REFUSED";

    public static PreCashFlowEquityInterval Build(
        BrokerCashFlowTransaction cashFlow,
        IReadOnlyList<PreFlowPositionEvidence>? ledgerPositions,
        PreFlowMarketEvidence? market,
        IReadOnlyList<PreFlowBalanceEvent>? balanceEvents = null)
    {
        var refusals = new List<string>();
        if (cashFlow is null) return PreCashFlowEquityInterval.Refused(new[] { "CASH_FLOW_NULL" });
        var ts = cashFlow.TimestampUtcMs;
        if (!cashFlow.BalanceAfterEur.HasValue) refusals.Add("BALANCE_AFTER_MISSING");
        if (ledgerPositions is null) refusals.Add("LEDGER_POSITIONS_MISSING");
        if (market is null || market.QuoteSeries is null || market.ConversionBySymbol is null) refusals.Add("MARKET_EVIDENCE_MISSING");
        else if (market.ClockToleranceMs < 0L) refusals.Add("NEGATIVE_CLOCK_TOLERANCE");
        if (refusals.Count > 0) return PreCashFlowEquityInterval.Refused(refusals);

        decimal lo = 0m, hi = 0m;
        var covered = 0;
        var tol0 = market!.ClockToleranceMs;
        var evidenceTime = checked(ts + tol0);
        try
        {
            var balancePre = checked(cashFlow.BalanceAfterEur!.Value - cashFlow.SignedDeltaEur);
            lo = balancePre; hi = balancePre;
            for (var i = 0; i < ledgerPositions!.Count; i++)
            {
                var p = ledgerPositions[i];
                if (p is null) { refusals.Add("POSITION_EVIDENCE_NULL:" + i.ToString(CultureInfo.InvariantCulture)); continue; }
                // Same exclusion rule as CashFlowExposureWitness.ExposureNotExcludedAtCashFlow (unknown entry = possibly open).
                var openedBefore = !p.EntryTimeUtcMs.HasValue || p.EntryTimeUtcMs.Value <= ts;
                var stillOpen = !p.CloseTimeUtcMs.HasValue || p.CloseTimeUtcMs.Value > ts ||
                                (p.CloseTimeUtcMs.Value == ts && p.ClosedAfterSameTimestampCashFlows);
                if (!(openedBefore && stillOpen)) continue;
                if (!TryPositionRange(p, ts - tol0, ts + tol0, ts, ts, market!, refusals, "", out var pLo, out var pHi, out var swapEnd)) continue;
                lo = checked(lo + pLo); hi = checked(hi + pHi); covered++;
                if (swapEnd > evidenceTime) evidenceTime = swapEnd;
            }
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException or ArgumentOutOfRangeException)
        {
            refusals.Add("NUMERIC_FAILURE:" + ex.GetType().Name);
        }

        if (refusals.Count > 0) return PreCashFlowEquityInterval.Refused(refusals);
        if (lo <= 0m) return PreCashFlowEquityInterval.Refused(new[] { "LOWER_BOUND_NOT_POSITIVE" });
        if (cashFlow.Kind == BrokerCashFlowKind.Withdrawal && lo <= cashFlow.AmountEur)
            return PreCashFlowEquityInterval.Refused(new[] { "WITHDRAWAL_NOT_BELOW_LOWER_BOUND" });
        var windowRefusals = new List<string>();
        decimal? wLo = null, wHi = null;
        try
        {
            if (TryWindowEnvelope(cashFlow, ledgerPositions!, market!, balanceEvents, evidenceTime, windowRefusals, out var eLo, out var eHi))
            {
                wLo = Math.Min(eLo, checked(lo + cashFlow.SignedDeltaEur));
                wHi = Math.Max(eHi, checked(hi + cashFlow.SignedDeltaEur));
            }
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException or ArgumentOutOfRangeException)
        {
            windowRefusals.Add("WINDOW_NUMERIC_FAILURE:" + ex.GetType().Name);
        }
        if (windowRefusals.Count > 0) { wLo = null; wHi = null; }
        else if (wLo is null) windowRefusals.Add("WINDOW_EQUITY_LOWER_BOUND_MISSING");
        return new PreCashFlowEquityInterval(true, lo, hi, Array.Empty<string>(), covered, evidenceTime, wLo, wHi, windowRefusals);
    }

    /// <summary>
    /// R2: native equity envelope over [t_flow, t_e]. Segments are cut at every entry/close inside the window; per segment the
    /// realized balance is the broker BalanceAfter of the last ledger event at or before the segment start (flow included),
    /// and every position open in the segment contributes its floating hull over the segment (ticks + FX + swap + commission).
    /// Another cash flow inside (t_flow, t_e], a deal at exactly t_flow (ambiguous ordering), a missing BalanceAfter, a
    /// position overlapping the window without complete evidence, or tick coverage not reaching a segment end => refusal.
    /// </summary>
    private static bool TryWindowEnvelope(BrokerCashFlowTransaction cf, IReadOnlyList<PreFlowPositionEvidence> positions,
        PreFlowMarketEvidence market, IReadOnlyList<PreFlowBalanceEvent>? balanceEvents, long tE, List<string> refusals,
        out decimal envLo, out decimal envHi)
    {
        envLo = 0m; envHi = 0m;
        var ts = cf.TimestampUtcMs;
        var tol = market.ClockToleranceMs;
        if (balanceEvents is null) { refusals.Add("WINDOW_BALANCE_EVENTS_MISSING"); return false; }
        var inWindow = new List<PreFlowBalanceEvent>();
        foreach (var e in balanceEvents)
        {
            if (e is null) { refusals.Add("WINDOW_BALANCE_EVENT_NULL"); return false; }
            if (e.IsCashFlow && e.Id == cf.TransactionId) continue;
            if (e.TimestampUtcMs == ts && !e.IsCashFlow) { refusals.Add("WINDOW_DEAL_AT_CASH_FLOW_TIMESTAMP:" + e.Id.ToString(CultureInfo.InvariantCulture)); return false; }
            if (e.TimestampUtcMs < ts || e.TimestampUtcMs > tE) continue;
            if (e.IsCashFlow) { refusals.Add("WINDOW_CONTAINS_OTHER_CASH_FLOW:" + e.Id.ToString(CultureInfo.InvariantCulture)); return false; }
            if (!e.BalanceAfterEur.HasValue) { refusals.Add("WINDOW_BALANCE_AFTER_MISSING:" + e.Id.ToString(CultureInfo.InvariantCulture)); return false; }
            inWindow.Add(e);
        }
        inWindow.Sort((a, b) => a.TimestampUtcMs != b.TimestampUtcMs ? a.TimestampUtcMs.CompareTo(b.TimestampUtcMs) : a.Id.CompareTo(b.Id));

        var overlapping = new List<PreFlowPositionEvidence>();
        var cuts = new SortedSet<long> { ts, tE };
        for (var i = 0; i < positions.Count; i++)
        {
            var p = positions[i];
            if (p is null) { refusals.Add("WINDOW_POSITION_EVIDENCE_NULL:" + i.ToString(CultureInfo.InvariantCulture)); return false; }
            var entry = p.EntryTimeUtcMs ?? long.MinValue;            // unknown entry = possibly open over the window
            var close = p.CloseTimeUtcMs ?? long.MaxValue;
            var closedBeforeWindow = p.CloseTimeUtcMs.HasValue &&
                                     (close < ts || (close == ts && !p.ClosedAfterSameTimestampCashFlows));
            if (closedBeforeWindow || entry > tE) continue;
            if (!p.EntryTimeUtcMs.HasValue) { refusals.Add("WINDOW_ENTRY_TIME_MISSING:" + (p.PositionId ?? "?")); return false; }
            overlapping.Add(p);
            if (entry > ts && entry < tE) cuts.Add(entry);
            if (close > ts && close < tE) cuts.Add(close);
        }
        var points = new List<long>(cuts);
        var segments = new List<(long A, long B)>();
        for (var k = 0; k + 1 < points.Count; k++) segments.Add((points[k], points[k + 1]));
        segments.Add((tE, tE)); // state at t_e after every event at t_e

        var first = true;
        foreach (var (a, b) in segments)
        {
            var balance = cf.BalanceAfterEur!.Value;
            foreach (var e in inWindow) { if (e.TimestampUtcMs <= a && e.TimestampUtcMs > ts) balance = e.BalanceAfterEur!.Value; else if (e.TimestampUtcMs > a) break; }
            decimal segLo = balance, segHi = balance;
            foreach (var p in overlapping)
            {
                var entry = p.EntryTimeUtcMs!.Value;
                var close = p.CloseTimeUtcMs ?? long.MaxValue;
                var openInSegment = entry <= a && close > a;
                if (!openInSegment) continue;
                var to = Math.Min(b, close);
                var swapStart = Math.Max(entry, ts);
                var swapEnd = Math.Min(close, tE);
                if (!TryPositionRange(p, a - tol, to, swapStart, swapEnd, market, refusals, "WINDOW_", out var pLo, out var pHi, out _)) return false;
                segLo = checked(segLo + pLo); segHi = checked(segHi + pHi);
            }
            if (first) { envLo = segLo; envHi = segHi; first = false; }
            else { envLo = Math.Min(envLo, segLo); envHi = Math.Max(envHi, segHi); }
        }
        return true;
    }

    /// <summary>Floating hull of one position over [quoteFrom, quoteTo] (ticks) with swap bracket around [swapStart, swapEnd].</summary>
    private static bool TryPositionRange(PreFlowPositionEvidence p, long quoteFrom, long quoteTo, long swapStart, long swapEnd,
        PreFlowMarketEvidence market, List<string> refusals, string codePrefix, out decimal lo, out decimal hi, out long swapBracketEnd)
    {
        lo = 0m; hi = 0m; swapBracketEnd = long.MinValue;
        var id = p.PositionId ?? "?";
        var before = refusals.Count;
        if (!p.EntryTimeUtcMs.HasValue) refusals.Add("ENTRY_TIME_MISSING:" + id);
        if (!p.EntryPrice.HasValue || p.EntryPrice.Value <= 0m) refusals.Add("ENTRY_PRICE_MISSING:" + id);
        if (!p.Direction.HasValue || (p.Direction.Value != 1 && p.Direction.Value != -1)) refusals.Add("DIRECTION_MISSING:" + id);
        if (!p.VolumeUnits.HasValue || p.VolumeUnits.Value <= 0m) refusals.Add("VOLUME_MISSING:" + id);
        if (!p.CommissionRoundTripEur.HasValue) refusals.Add("COMMISSION_MISSING:" + id);
        if (string.IsNullOrWhiteSpace(p.Symbol)) refusals.Add("SYMBOL_MISSING:" + id);
        if (refusals.Count > before) return false;

        // Swap (A1): bracket t1 <= swapStart <= swapEnd <= t2 with t2 - t1 < 24 h; swap over [swapStart, swapEnd] in hull{S1, S2}.
        var snaps = new List<PreFlowSwapSnapshot> { new(p.EntryTimeUtcMs!.Value, 0m) };
        if (p.LaterSwapSnapshots is not null)
            foreach (var s in p.LaterSwapSnapshots) if (s is not null) snaps.Add(s);
        PreFlowSwapSnapshot? s1 = null, s2 = null;
        foreach (var s in snaps)
        {
            if (s.TimestampUtcMs <= swapStart && (s1 is null || s.TimestampUtcMs > s1.TimestampUtcMs)) s1 = s;
            if (s.TimestampUtcMs >= swapEnd && (s2 is null || s.TimestampUtcMs < s2.TimestampUtcMs)) s2 = s;
        }
        if (s1 is null || s2 is null || s2.TimestampUtcMs - s1.TimestampUtcMs > SwapBracketMaxSpanMs)
        { refusals.Add(codePrefix + "SWAP_AT_CASH_FLOW_UNDEMONSTRATED:" + id); return false; }
        swapBracketEnd = s2.TimestampUtcMs;
        var swapLo = Math.Min(s1.SwapEur, s2.SwapEur);
        var swapHi = Math.Max(s1.SwapEur, s2.SwapEur);

        if (!TryQuoteRange(market, p.Symbol, quoteFrom, quoteTo, refusals, codePrefix, out var bidLo, out var bidHi, out var askLo, out var askHi)) return false;
        if (!market.ConversionBySymbol.TryGetValue(p.Symbol, out var conv) || conv is null)
        { refusals.Add("FX_CONVERSION_MISSING:" + p.Symbol); return false; }
        decimal fxLo, fxHi;
        switch (conv.Kind)
        {
            case PreFlowConversionKind.QuoteIsEur: fxLo = 1m; fxHi = 1m; break;
            case PreFlowConversionKind.DirectQuoteToEur:
            case PreFlowConversionKind.InverseEurQuote:
                if (string.IsNullOrWhiteSpace(conv.FxSymbol)) { refusals.Add("FX_SYMBOL_MISSING:" + p.Symbol); return false; }
                if (!TryQuoteRange(market, conv.FxSymbol!, quoteFrom, quoteTo, refusals, codePrefix, out var fBidLo, out _, out _, out var fAskHi)) return false;
                if (conv.Kind == PreFlowConversionKind.DirectQuoteToEur) { fxLo = fBidLo; fxHi = fAskHi; }
                else { fxLo = 1m / fAskHi; fxHi = 1m / fBidLo; }
                break;
            default: refusals.Add("FX_CONVERSION_KIND_INVALID:" + p.Symbol); return false;
        }

        var v = p.VolumeUnits!.Value; var e = p.EntryPrice!.Value;
        decimal gLo, gHi;
        if (p.Direction!.Value == 1) { gLo = checked((bidLo - e) * v); gHi = checked((bidHi - e) * v); }
        else { gLo = checked((e - askHi) * v); gHi = checked((e - askLo) * v); }
        var c1 = checked(gLo * fxLo); var c2 = checked(gLo * fxHi); var c3 = checked(gHi * fxLo); var c4 = checked(gHi * fxHi);
        var eurLo = Math.Min(Math.Min(c1, c2), Math.Min(c3, c4));
        var eurHi = Math.Max(Math.Max(c1, c2), Math.Max(c3, c4));
        var comm = Math.Abs(p.CommissionRoundTripEur!.Value);
        lo = checked(eurLo - comm + swapLo - RoundingPerPositionEur);
        hi = checked(eurHi + swapHi + RoundingPerPositionEur);
        return true;
    }

    private static bool TryQuoteRange(PreFlowMarketEvidence market, string symbol, long from, long to, List<string> refusals,
        string codePrefix, out decimal bidLo, out decimal bidHi, out decimal askLo, out decimal askHi)
    {
        bidLo = bidHi = askLo = askHi = 0m;
        if (!market.QuoteSeries.TryGetValue(symbol, out var series) || series?.Ticks is null || series.Ticks.Count == 0)
        { refusals.Add(codePrefix + "TICKS_MISSING:" + symbol); return false; }
        if (series.IsTruncated) { refusals.Add(codePrefix + "TICKS_TRUNCATED:" + symbol); return false; }
        HistoricalTickPoint? baseTick = null;
        var spansAfter = series.CoverageEndUtcMs.HasValue && series.CoverageEndUtcMs.Value >= to; // A5
        for (var i = 0; i < series.Ticks.Count; i++)
        {
            var t = series.Ticks[i];
            if (t is null || t.Bid <= 0m || t.Ask < t.Bid) { refusals.Add("TICK_INVALID:" + symbol); return false; }
            if (i > 0 && series.Ticks[i - 1] is { } prev && t.TimestampUtcMs < prev.TimestampUtcMs) { refusals.Add("TICKS_UNORDERED:" + symbol); return false; }
            if (t.TimestampUtcMs <= from) baseTick = t;
            if (t.TimestampUtcMs >= to) spansAfter = true;
        }
        if (baseTick is null || !spansAfter) { refusals.Add(codePrefix + "TICK_COVERAGE_NOT_SPANNING_CASH_FLOW:" + symbol); return false; }
        bidLo = askLo = decimal.MaxValue; bidHi = askHi = decimal.MinValue;
        for (var i = 0; i < series.Ticks.Count; i++)
        {
            var t = series.Ticks[i];
            if (t.TimestampUtcMs < baseTick.TimestampUtcMs || t.TimestampUtcMs > to) continue;
            bidLo = Math.Min(bidLo, t.Bid); bidHi = Math.Max(bidHi, t.Bid);
            askLo = Math.Min(askLo, t.Ask); askHi = Math.Max(askHi, t.Ask);
        }
        return true;
    }
}
