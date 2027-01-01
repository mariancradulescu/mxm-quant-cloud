// R0 (MC-90): canonical Core port of the Dev tick -> BID/ASK bar rule.
// Source of the rule (Python, unchanged): research/mxm_wave2_readonly_collect.py Agg/add_ticks_to_bars/write_bars
// and research/mxm_wave2_custody_eval.py aggregate_ticks (origin/main 1ea8f6b2). Semantics are those of
// ExecutiveBarAdapter.FromQuote (src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs): separate BID and ASK
// OHLC, mid close = (bid close + ask close) / 2, no imputation.
// Pure and deterministic: no clock, no I/O, no broker dependency. Prices stay integers (price * 1e5).
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Mxm.Core;

/// <summary>One side (BID or ASK) of a bar in integer price units (price * 1e5).</summary>
public sealed class NativeSideOhlc
{
    public long O { get; private set; }
    public long H { get; private set; }
    public long L { get; private set; }
    public long C { get; private set; }
    public long N { get; private set; }

    public NativeSideOhlc(long px) { O = H = L = C = px; N = 1; }

    internal NativeSideOhlc(long o, long h, long l, long c, long n) { O = o; H = h; L = l; C = c; N = n; }

    /// <summary>Validated side of an already aggregated broker/collector bar (fail-closed on inconsistent OHLC).</summary>
    public static NativeSideOhlc FromOhlc(long o, long h, long l, long c, long n)
    {
        if (o <= 0 || h <= 0 || l <= 0 || c <= 0 || n <= 0 || l > h || o > h || c > h || o < l || c < l)
            throw new ArgumentException("NATIVE_TICK_BAR_OHLC_INVALID");
        return new NativeSideOhlc(o, h, l, c, n);
    }

    internal void Add(long px)
    {
        if (px > H) H = px;
        if (px < L) L = px;
        C = px;
        N++;
    }

    /// <summary>Appends a later, already aggregated sub-bar of the same side (open kept, close replaced).</summary>
    internal void Append(NativeSideOhlc later)
    {
        if (later.H > H) H = later.H;
        if (later.L < L) L = later.L;
        C = later.C;
        N = checked(N + later.N);
    }

    internal NativeSideOhlc Clone() => new(O, H, L, C, N);
}

/// <summary>A closed bar [OpenUtcMs, OpenUtcMs + PeriodMs) that has at least one tick on BOTH sides.</summary>
public sealed record NativeTickBar(long OpenUtcMs, long PeriodMs, NativeSideOhlc Bid, NativeSideOhlc Ask)
{
    public decimal BidClose => Bid.C / NativeTickBarAggregator.PriceScale;
    public decimal AskClose => Ask.C / NativeTickBarAggregator.PriceScale;
    public decimal BidOpen => Bid.O / NativeTickBarAggregator.PriceScale;
    public decimal AskOpen => Ask.O / NativeTickBarAggregator.PriceScale;
    /// <summary>Mid close exactly as ExecutiveBarAdapter.FromQuote: (bid + ask) / 2.</summary>
    public decimal MidClose => (BidClose + AskClose) / 2m;
    public decimal MidOpen => (BidOpen + AskOpen) / 2m;
    public long CloseUtcMs => OpenUtcMs + PeriodMs;
}

/// <summary>
/// UTC bucket aggregator: bucket = floor(t / period) * period anchored at the Unix epoch (so H8 = 00/08/16 UTC and
/// D1 = 00:00 UTC). BID and ASK are aggregated independently; ticks with price &lt;= 0 are skipped and counted; a
/// bucket with only one side never becomes a bar (counted as one-sided); empty buckets do not exist (no imputation).
/// </summary>
public sealed class NativeTickBarAggregator
{
    public const decimal PriceScale = 100_000m;
    public const long M1Ms = 60_000L, M5Ms = 300_000L, M15Ms = 900_000L, M30Ms = 1_800_000L, H1Ms = 3_600_000L,
        H4Ms = 14_400_000L, H8Ms = 28_800_000L, D1Ms = 86_400_000L;

    private readonly Dictionary<long, NativeSideOhlc?[]> _slots = new();
    private readonly Dictionary<long, long> _lastSubBarOpen = new();
    private long _lastBucket = long.MinValue;
    private NativeSideOhlc?[]? _lastSlot;

    public long PeriodMs { get; }
    public long SkippedNonPositivePrice { get; private set; }
    public long Accepted { get; private set; }

    public NativeTickBarAggregator(long periodMs)
    {
        if (periodMs <= 0 || D1Ms % periodMs != 0 && periodMs % D1Ms != 0)
            throw new ArgumentException("NATIVE_TICK_BAR_PERIOD_INVALID");
        PeriodMs = periodMs;
    }

    /// <summary>Adds one tick. side 0 = BID, 1 = ASK. Returns false when the tick is skipped (price &lt;= 0).</summary>
    public bool Add(long atUtcMs, int side, long priceScaled)
    {
        if (side is not (0 or 1)) throw new ArgumentException("NATIVE_TICK_BAR_SIDE_INVALID");
        if (atUtcMs < 0) throw new ArgumentException("NATIVE_TICK_BAR_TIME_INVALID");
        if (priceScaled <= 0) { SkippedNonPositivePrice++; return false; }
        var bucket = atUtcMs / PeriodMs;
        NativeSideOhlc?[] slot;
        if (bucket == _lastBucket && _lastSlot is not null) slot = _lastSlot;
        else
        {
            if (!_slots.TryGetValue(bucket, out var s)) { s = new NativeSideOhlc?[2]; _slots[bucket] = s; }
            slot = s; _lastBucket = bucket; _lastSlot = s;
        }
        var a = slot[side];
        if (a is null) slot[side] = new NativeSideOhlc(priceScaled); else a.Add(priceScaled);
        Accepted++;
        return true;
    }

    /// <summary>Adds an already closed finer bar (both sides) whose period divides this aggregator's period.</summary>
    public void AddBar(NativeTickBar bar)
    {
        if (bar is null || bar.PeriodMs <= 0 || PeriodMs % bar.PeriodMs != 0 || bar.OpenUtcMs % bar.PeriodMs != 0)
            throw new ArgumentException("NATIVE_TICK_BAR_SUBBAR_INVALID");
        var bucket = bar.OpenUtcMs / PeriodMs;
        // Sub-bars must arrive in strictly increasing time order inside a bucket (fail-closed otherwise).
        if (_lastSubBarOpen.TryGetValue(bucket, out var prevOpen) && bar.OpenUtcMs <= prevOpen)
            throw new ArgumentException("NATIVE_TICK_BAR_SUBBAR_ORDER");
        _lastSubBarOpen[bucket] = bar.OpenUtcMs;
        if (!_slots.TryGetValue(bucket, out var slot)) { slot = new NativeSideOhlc?[2]; _slots[bucket] = slot; }
        for (var side = 0; side < 2; side++)
        {
            var src = side == 0 ? bar.Bid : bar.Ask;
            if (slot[side] is null) slot[side] = src.Clone();
            else slot[side]!.Append(src);
        }
        _lastSlot = null; _lastBucket = long.MinValue;
        Accepted++;
    }

    public long OneSidedBuckets
    {
        get { long n = 0; foreach (var s in _slots.Values) if (s[0] is null || s[1] is null) n++; return n; }
    }

    /// <summary>
    /// Buckets with ticks on exactly one side (never bars under the Dev rule), ordered by open time. Exposed read-only
    /// so that the BID-only cTrader Cloud trendbar view can be measured against the canonical both-sided rule
    /// (counts only downstream). Side 0 = BID present, 1 = ASK present.
    /// </summary>
    public List<(long OpenUtcMs, int Side, NativeSideOhlc Ohlc)> OneSidedBucketList()
    {
        var keys = new List<long>();
        foreach (var kv in _slots) if ((kv.Value[0] is null) != (kv.Value[1] is null)) keys.Add(kv.Key);
        keys.Sort();
        var res = new List<(long, int, NativeSideOhlc)>(keys.Count);
        foreach (var k in keys) { var s = _slots[k]; res.Add(s[0] is not null ? (k * PeriodMs, 0, s[0]!) : (k * PeriodMs, 1, s[1]!)); }
        return res;
    }

    /// <summary>Bars with both sides, ordered by open time.</summary>
    public List<NativeTickBar> Bars()
    {
        var keys = new List<long>(_slots.Keys);
        keys.Sort();
        var bars = new List<NativeTickBar>(keys.Count);
        foreach (var k in keys)
        {
            var s = _slots[k];
            if (s[0] is null || s[1] is null) continue;
            bars.Add(new NativeTickBar(k * PeriodMs, PeriodMs, s[0]!, s[1]!));
        }
        return bars;
    }

    /// <summary>Exact text of Python str(Decimal(v) / Decimal(100000)) for v &gt; 0 (no exponent, trailing zeros trimmed).</summary>
    public static string FormatScaled(long v)
    {
        if (v < 0) throw new ArgumentException("NATIVE_TICK_BAR_NEGATIVE_PRICE");
        var ip = v / 100_000L;
        var fp = v % 100_000L;
        if (fp == 0) return ip.ToString(CultureInfo.InvariantCulture);
        var frac = fp.ToString("D5", CultureInfo.InvariantCulture).TrimEnd('0');
        return ip.ToString(CultureInfo.InvariantCulture) + "." + frac;
    }

    /// <summary>Parses a decimal price string with at most 5 decimals into integer units (fail-closed otherwise).</summary>
    public static long ParseScaled(string s)
    {
        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) || d <= 0m)
            throw new ArgumentException("NATIVE_TICK_BAR_PRICE_PARSE");
        var scaled = d * PriceScale;
        if (scaled != decimal.Truncate(scaled)) throw new ArgumentException("NATIVE_TICK_BAR_PRICE_SCALE");
        return checked((long)scaled);
    }

    /// <summary>
    /// Canonical CSV identical byte-for-byte to research/mxm_wave2_custody_eval.py aggregate_ticks dump():
    /// header, rows ordered by (open time, symbol ordinal string order), CRLF line endings (Python csv default).
    /// </summary>
    public static string CanonicalCsv(IReadOnlyDictionary<string, List<NativeTickBar>> barsBySymbol)
    {
        using var sw = new System.IO.StringWriter(CultureInfo.InvariantCulture);
        WriteCanonicalCsv(barsBySymbol, sw);
        return sw.ToString();
    }

    /// <summary>Streaming form of <see cref="CanonicalCsv"/> (same bytes), for annual-size outputs.</summary>
    public static void WriteCanonicalCsv(IReadOnlyDictionary<string, List<NativeTickBar>> barsBySymbol, System.IO.TextWriter sb)
    {
        var rows = new List<(long Open, string Sym, NativeTickBar Bar)>();
        foreach (var kv in barsBySymbol) foreach (var b in kv.Value) rows.Add((b.OpenUtcMs, kv.Key, b));
        rows.Sort((x, y) => { var c = x.Open.CompareTo(y.Open); return c != 0 ? c : string.CompareOrdinal(x.Sym, y.Sym); });
        sb.Write("symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\r\n");
        var line = new StringBuilder(160);
        foreach (var (open, sym, b) in rows)
        {
            line.Clear();
            line.Append(sym).Append(',').Append(open.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(FormatScaled(b.Bid.O)).Append(',').Append(FormatScaled(b.Bid.H)).Append(',')
              .Append(FormatScaled(b.Bid.L)).Append(',').Append(FormatScaled(b.Bid.C)).Append(',')
              .Append(FormatScaled(b.Ask.O)).Append(',').Append(FormatScaled(b.Ask.H)).Append(',')
              .Append(FormatScaled(b.Ask.L)).Append(',').Append(FormatScaled(b.Ask.C)).Append(',')
              .Append(b.Bid.N.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(b.Ask.N.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Write(line);
        }
    }
}
