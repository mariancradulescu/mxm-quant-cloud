// R0 feasibility aggregates engine. Economic authority = Mxm.Core (allocator WCL, broker contract costs, FX two-hop,
// gap floors, spread filter). Everything here is measurement on Dev data; nothing is a trading decision.
using System.Text.Json.Serialization;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Research.R0;

internal sealed class TermsRow
{
    public string Symbol = "";
    public string AssetClass = "unknown";
    public string Factor = "unknown";
    public NativeObservedContractTerms Contract = null!;
    public decimal MarginPerUnitEur;
    public int? PriceDigits;
    public bool? AccountSwapFree;
    public List<(decimal Threshold, decimal Leverage, string Currency)>? RawTiers;
    public decimal? AccountPreciseLeverage;
}

internal static class TermsLoader
{
    private static readonly JsonSerializerOptions TermsJson = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    private static decimal Dec(JsonElement v) => v.ValueKind == JsonValueKind.String
        ? decimal.Parse(v.GetString()!, NumberStyles.Float, CultureInfo.InvariantCulture) : v.GetDecimal();

    public static Dictionary<string, TermsRow> Load(string path, long fromMs)
    {
        var res = new Dictionary<string, TermsRow>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.GetProperty("schema").GetString() != "mxm.wave2.terms.normalized.v2") throw new R0Failure("R0_TERMS_SCHEMA_UNKNOWN");
        foreach (var el in doc.RootElement.GetProperty("symbols").EnumerateArray())
        {
            var c = el.GetProperty("contract").Deserialize<NativeObservedContractTerms>(TermsJson) ?? throw new R0Failure("R0_TERMS_CONTRACT_MISSING");
            // D13: current capture projected backward (same as wave2eval projectTariff); never historical-certified.
            if (c.ObservedAtUtcMs > fromMs) c = c with { ObservedAtUtcMs = fromMs };
            var t = new TermsRow
            {
                Symbol = c.Symbol, Contract = c,
                AssetClass = el.TryGetProperty("assetClass", out var ac) && ac.ValueKind == JsonValueKind.String ? ac.GetString()! : "unknown",
                Factor = el.TryGetProperty("factor", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString()! : "unknown",
                MarginPerUnitEur = el.TryGetProperty("marginPerUnitEur", out var m) && m.ValueKind is JsonValueKind.String or JsonValueKind.Number ? Dec(m) : 0m,
                PriceDigits = el.TryGetProperty("priceDigits", out var pd) && pd.ValueKind == JsonValueKind.Number ? pd.GetInt32() : null,
                AccountSwapFree = el.TryGetProperty("accountSwapFree", out var sf) && sf.ValueKind is JsonValueKind.True or JsonValueKind.False ? sf.GetBoolean() : null,
                AccountPreciseLeverage = el.TryGetProperty("accountPreciseLeverage", out var al) && al.ValueKind is JsonValueKind.String or JsonValueKind.Number ? Dec(al) : null,
            };
            if (el.TryGetProperty("dynamicLeverageTiers", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                var list = new List<(decimal, decimal, string)>();
                foreach (var it in arr.EnumerateArray())
                {
                    if (it.ValueKind != JsonValueKind.Object || !it.TryGetProperty("leverage", out var lv)) continue;
                    if (it.TryGetProperty("notionalThresholdEur", out var ne)) list.Add((Dec(ne), Dec(lv), "EUR"));
                    else if (it.TryGetProperty("volume", out var vu)) list.Add((Dec(vu), Dec(lv), "USD"));
                }
                if (list.Count > 0) t.RawTiers = list;
            }
            if (el.GetProperty("symbol").GetString() != t.Symbol) throw new R0Failure("R0_TERMS_SYMBOL_MISMATCH");
            res[t.Symbol] = t;
        }
        return res;
    }
}

/// <summary>
/// Cloud tier conversion (src/Mxm.Cloud/CloudContractTermsResolver.cs:151-194): volThresholdEur = volThresholdUsd * usdToAccountRate
/// (checked), rejected when &lt;= 0 (:189-193). Replicated because the Cloud resolver depends on cAlgo Symbol and cannot run in a
/// console process. QUANT m-4, honestly declared: the Cloud code is NOT executed; research/test_r0_feasibility_aggregates.py pins the
/// Cloud source text of both statements and of this replica, and --selftest checks the replica's own arithmetic and rejection.
/// </summary>
internal static class CloudTierConversion
{
    public const string Source = "src/Mxm.Cloud/CloudContractTermsResolver.cs:151-194";
    public static decimal? VolumeThresholdEur(decimal volumeUsd, decimal usdToAccountRate)
    {
        decimal volThresholdEur;
        try { volThresholdEur = checked(volumeUsd * usdToAccountRate); }
        catch (OverflowException) { return null; }
        if (volThresholdEur <= 0m) return null;
        return volThresholdEur;
    }
}

internal sealed class SymState
{
    public readonly string Name, Source;
    public NativeTickBarAggregator[] Aggs = R0Engine.TfMs.Select(p => new NativeTickBarAggregator(p)).ToArray();
    public List<NativeTickBar>[] Bars = Array.Empty<List<NativeTickBar>>();
    /// <summary>One-sided buckets for the divergence parity TFs: [0] = M5, [1] = H1.</summary>
    public List<(long OpenUtcMs, int Side, NativeSideOhlc Ohlc)>[] OneSided = Array.Empty<List<(long, int, NativeSideOhlc)>>();
    public long OneSidedM5;
    public long LastAt = long.MinValue, Bid, Ask, BidAt = long.MinValue, AskAt = long.MinValue, LastMinute = long.MinValue, LastM5Open = long.MinValue;
    public long TicksBid, TicksAsk, NonPositive, CrossedSamples, CrossedTicks, BarRows;
    public readonly List<int> SMin = new();
    public readonly List<float> SBps = new(), SPx = new();
    public readonly List<bool> SPass = new();
    public readonly LogHist[] EvHour = Enumerable.Range(0, 24).Select(_ => new LogHist()).ToArray();
    /// <summary>Per-bar intrabar tick spread (sum, n, max) in bps for the divergence parity TFs: [0] = M5, [1] = H1.</summary>
    public readonly Dictionary<long, (double Sum, long N, double Max)>[] TickSpread = { new(), new() };
    public SymState(string name, string source) { Name = name; Source = source; }
}

internal sealed record WinRet(long OpenMs, long EndMs, double Rmid, double Rl, double Rs);

internal sealed partial class R0Engine
{
    public const long M5 = NativeTickBarAggregator.M5Ms, M15 = NativeTickBarAggregator.M15Ms, M30 = NativeTickBarAggregator.M30Ms,
        H1 = NativeTickBarAggregator.H1Ms, H4 = NativeTickBarAggregator.H4Ms, H8 = NativeTickBarAggregator.H8Ms, D1 = NativeTickBarAggregator.D1Ms;
    public const long DevFromMs = 1_727_740_800_000L, DevUntilMs = 1_759_276_800_000L;
    public static readonly long[] QStart = { DevFromMs, 1_735_689_600_000L, 1_743_465_600_000L, 1_751_328_000_000L };
    public static readonly string[] PeriodKeys = { "ALL", "2024Q4", "2025Q1", "2025Q2", "2025Q3" };
    public static readonly long[] TfMs = { M5, M15, M30, H1, H4, H8, D1 };
    public static readonly string[] HKeys = { "M15", "M30", "H1", "H4", "H8", "D1" }; // TfMs index = h + 1
    public static readonly string[] Sessions = { "ASIA", "LONDON", "OVERLAP", "NY", "ROLLOVER" };
    public static readonly long[] DivTfMs = { M5, H1 };
    public const long StaleQuoteMs = 3_600_000L, GapMinSilenceMs = 3_600_000L;
    public static readonly double[] KCost = { 1, 1.5, 2, 3, 5 };
    public static readonly string[] KCostKeys = { "1", "1.5", "2", "3", "5" };
    public static readonly double[] GapThr = { 2, 2.5, 3, 5 };
    public static readonly string[] GapThrKeys = { "2", "2.5", "3", "5" };
    public static readonly double[] StopMult = { 0.5, 1, 2, 3 };
    public static readonly string[] StopKeys = { "0.5", "1", "2", "3" };
    public static readonly int[] MarginPcts = { 5, 10, 20, 30 };
    public static readonly int[] LotMult = { 1, 2, 5, 10 };

    public readonly long From, To;
    public readonly decimal SlipBpsPerSide;
    public long OosRowsSeen, PrefixRowsUsed, PreWindowRowsSkipped;
    public readonly List<SymState> Symbols = new();
    private readonly CausalUnitEconomicsAdapter _adapter = new();

    public R0Engine(long from, long to, decimal slipBpsPerSide)
    {
        if (from != DevFromMs || to != DevUntilMs) throw new R0Failure("R0_WINDOW_NOT_DEV_2024_2025");
        From = from; To = to; SlipBpsPerSide = slipBpsPerSide;
    }

    public SymState AddSymbol(string name, string source)
    {
        if (string.IsNullOrWhiteSpace(name) || Symbols.Any(x => x.Name == name)) throw new R0Failure("R0_SYMBOL_DUPLICATE_OR_EMPTY");
        var s = new SymState(name, source); Symbols.Add(s); return s;
    }

    public static int Pq(long t) => t < QStart[1] ? 1 : t < QStart[2] ? 2 : t < QStart[3] ? 3 : 4;
    public static int HourOf(long t) => (int)(t % D1 / H1);
    public static int SessionOf(int hour) => hour < 7 ? 0 : hour < 12 ? 1 : hour < 16 ? 2 : hour < 21 ? 3 : 4;
    public static string IsoWeek(long ms)
    {
        var d = DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
        return ISOWeek.GetYear(d).ToString(CultureInfo.InvariantCulture) + "-W" + ISOWeek.GetWeekOfYear(d).ToString("D2", CultureInfo.InvariantCulture);
    }
    public static string DateOf(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ ingestion (single pass)
    public void OnTick(SymState s, long at, int side, long px)
    {
        if (px <= 0) { s.NonPositive++; return; }
        if (at >= To) { OosRowsSeen++; throw new R0Failure("R0_OOS_ROW_SEEN"); }
        if (at < From) { PreWindowRowsSkipped++; return; } // GUARD_PREFIX: pre-2024-10-01 prefix excluded entirely
        if (at < s.LastAt) throw new R0Failure("R0_TICK_ORDER_VIOLATION");
        s.LastAt = at;
        var curMin = at / 60_000L;
        if (s.LastMinute == long.MinValue) s.LastMinute = curMin;
        else if (curMin > s.LastMinute)
        {
            if (s.BidAt != long.MinValue && s.AskAt != long.MinValue)
            {
                var staleLimit = (Math.Min(s.BidAt, s.AskAt) + StaleQuoteMs) / 60_000L;
                var mEnd = Math.Min(curMin, staleLimit);
                for (var m = s.LastMinute + 1; m <= mEnd; m++) AddSample(s, m - 1, s.Bid, s.Ask);
            }
            s.LastMinute = curMin;
        }
        if (side == 0) { s.Bid = px; s.BidAt = at; s.TicksBid++; } else { s.Ask = px; s.AskAt = at; s.TicksAsk++; }
        foreach (var a in s.Aggs) a.Add(at, side, px);
        if (s.BidAt != long.MinValue && s.AskAt != long.MinValue)
        {
            if (s.Ask < s.Bid) { s.CrossedTicks++; return; }
            var bps = (s.Ask - s.Bid) / ((s.Ask + s.Bid) / 2.0) * 1e4;
            s.EvHour[HourOf(at)].Add(bps);
            for (var i = 0; i < DivTfMs.Length; i++)
            {
                var b = at / DivTfMs[i];
                var d = s.TickSpread[i];
                d[b] = d.TryGetValue(b, out var v) ? (v.Sum + bps, v.N + 1, Math.Max(v.Max, bps)) : (bps, 1, bps);
            }
        }
    }

    private void AddSample(SymState s, long minuteAbs, long bid, long ask)
    {
        if (ask < bid) { s.CrossedSamples++; return; }
        var bps = (ask - bid) / ((ask + bid) / 2.0) * 1e4;
        s.SMin.Add((int)(minuteAbs - From / 60_000L));
        s.SBps.Add((float)bps);
        s.SPx.Add((float)((ask - bid) / 1e5));
        var pass = _adapter.PassesLiquiditySpreadFilter(s.Name, bps);
        _adapter.ObserveSpread(s.Name, bps);
        s.SPass.Add(pass);
    }

    public void OnM5Bar(SymState s, long open, long bo, long bh, long bl, long bc, long ao, long ah, long al, long ac, long bn, long an)
    {
        if (open >= To || open + M5 > To) { OosRowsSeen++; throw new R0Failure("R0_OOS_ROW_SEEN"); }
        if (open < From) { PreWindowRowsSkipped++; return; } // GUARD_PREFIX
        if (open % M5 != 0 || open <= s.LastM5Open) throw new R0Failure("R0_BAR_ORDER_VIOLATION");
        s.LastM5Open = open;
        NativeTickBar bar;
        try { bar = new NativeTickBar(open, M5, NativeSideOhlc.FromOhlc(bo, bh, bl, bc, bn), NativeSideOhlc.FromOhlc(ao, ah, al, ac, an)); }
        catch (ArgumentException) { throw new R0Failure("R0_BAR_OHLC_INVALID"); }
        foreach (var a in s.Aggs) a.AddBar(bar);
        s.BarRows++;
        AddSample(s, (open + M5) / 60_000L - 1, bc, ac);
    }

    public void FinishIngestion()
    {
        foreach (var s in Symbols)
        {
            // QUANT m-1: flush the last minute of the tick stream (same staleness rule as the in-stream sampler)
            if (s.Source == "TICKS" && s.LastMinute != long.MinValue && s.BidAt != long.MinValue && s.AskAt != long.MinValue &&
                (Math.Min(s.BidAt, s.AskAt) + StaleQuoteMs) / 60_000L >= s.LastMinute + 1)
                AddSample(s, s.LastMinute, s.Bid, s.Ask);
            s.Bars = s.Aggs.Select(a => a.Bars()).ToArray();
            s.OneSided = new[] { s.Aggs[0].OneSidedBucketList(), s.Aggs[3].OneSidedBucketList() };
            s.OneSidedM5 = s.Aggs[0].OneSidedBuckets;
            s.Aggs = Array.Empty<NativeTickBarAggregator>();
            // QUANT m-2: prefix_rows_used is MEASURED on what was actually aggregated / sampled (independent of the ingestion guard)
            PrefixRowsUsed += s.Bars.Sum(l => (long)l.Count(b => b.OpenUtcMs < From)) + s.SMin.Count(m => m < 0)
                + s.OneSided.Sum(l => (long)l.Count(x => x.OpenUtcMs < From));
        }
        if (OosRowsSeen != 0) throw new R0Failure("R0_OOS_ROWS_SEEN_NONZERO");
        if (PrefixRowsUsed != 0) throw new R0Failure("R0_PREFIX_ROWS_USED_NONZERO");
    }

    // ------------------------------------------------------------------ shared measurements
    public static decimal? RefMid(SymState s, int p)
    {
        var v = new List<decimal>();
        foreach (var b in s.Bars[3]) if (p == 0 || Pq(b.OpenUtcMs) == p) v.Add(b.MidClose);
        return R0Stats.MedianDecimal(v);
    }

    public static List<(long Start, long End, long PrevOpen, long NextOpen)> Silences(SymState s, long minLen)
    {
        var res = new List<(long, long, long, long)>();
        var m5 = s.Bars[0];
        for (var i = 1; i < m5.Count; i++)
        {
            var st = m5[i - 1].OpenUtcMs + M5; var en = m5[i].OpenUtcMs;
            if (en - st > minLen) res.Add((st, en, m5[i - 1].OpenUtcMs, m5[i].OpenUtcMs));
        }
        return res;
    }

    public static bool TouchesSaturday(long start, long end)
    {
        for (var day = start / D1; day <= (end - 1) / D1; day++) if ((day + 4) % 7 == 6) return true;
        return false;
    }

    /// <summary>Non-overlapping log returns between consecutive existing UTC-grid bars; windows crossing a closure &gt; max(2H, 1h) are excluded.</summary>
    public static (List<WinRet> Valid, Dictionary<string, int[]> Weekly, int Endpoint, int Closure) Returns(SymState s, int h,
        List<(long Start, long End, long PrevOpen, long NextOpen)> sil)
    {
        var bars = s.Bars[h + 1]; var hm = TfMs[h + 1]; var thr = Math.Max(2 * hm, H1);
        var valid = new List<WinRet>(); var weekly = new Dictionary<string, int[]>(StringComparer.Ordinal);
        int endpoint = 0, closure = 0, j = 0;
        int[] W(string k) { if (!weekly.TryGetValue(k, out var a)) { a = new int[4]; weekly[k] = a; } return a; }
        for (var k = 1; k < bars.Count; k++)
        {
            var end = bars[k].OpenUtcMs + hm;
            var wk = W(IsoWeek(end - 1));
            // Consecutive EXISTING bars; a window that spans a closure > max(2H, 1h) is excluded (QUANT answer 2).
            // Non-adjacent pairs whose gap is not such a closure stay included and are counted.
            var nonAdjacent = bars[k].OpenUtcMs - bars[k - 1].OpenUtcMs != hm;
            long spanStart = bars[k - 1].OpenUtcMs, spanEnd = end;
            while (j < sil.Count && sil[j].End <= spanStart) j++;
            bool excl = false, nonWeekend = false;
            for (var t = j; t < sil.Count && sil[t].Start < spanEnd; t++)
                if (sil[t].End - sil[t].Start > thr) { excl = true; if (!TouchesSaturday(sil[t].Start, sil[t].End)) nonWeekend = true; }
            if (excl) { closure++; wk[2]++; wk[3] |= nonWeekend ? 2 : 1; continue; }
            var a = bars[k - 1]; var b = bars[k];
            var rm = Math.Log((double)b.MidClose / (double)a.MidClose);
            var rl = Math.Log((double)b.BidClose / (double)a.AskClose);
            var rs = Math.Log((double)a.BidClose / (double)b.AskClose);
            valid.Add(new WinRet(b.OpenUtcMs, end, rm, rl, rs));
            wk[0]++;
            if (nonAdjacent) { endpoint++; wk[1]++; }
        }
        return (valid, weekly, endpoint, closure);
    }
}
