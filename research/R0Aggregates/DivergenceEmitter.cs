using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Research.R0;

/// <summary>
/// PRIVATE inputs (never uploaded) for the D31 barDivergence Level 1 reference (research/d31_bar_divergence_reference.py):
/// per symbol, H1 and M5 bars from the SAME Core aggregation pass, including one-sided buckets (empty side), plus the
/// intrabar tick spread mean/max per bar (tick symbols) and a causal fx.csv (asset to EUR at each EURUSD H1 close, Core
/// two-hop resolver for non-USD quotes).
/// </summary>
internal static class DivergenceEmitter
{
    public const string Header = "symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks,spread_mean_bps,spread_max_bps";

    public static void Write(R0Engine e, Dictionary<string, TermsRow> terms, string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var s in e.Symbols)
        {
            WriteTf(s, Path.Combine(dir, s.Name + "-H1.csv"), 1, 3);
            WriteTf(s, Path.Combine(dir, s.Name + "-M5.csv"), 0, 0);
        }
        WriteFx(e, terms, Path.Combine(dir, "fx.csv"));
    }

    private static string F(long v) => NativeTickBarAggregator.FormatScaled(v);
    private static string D(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    public static void WriteTf(SymState s, string path, int k, int tfIndex)
    {
        var rows = new List<(long Open, string Line)>();
        var ts = s.TickSpread[k];
        var tfMs = R0Engine.DivTfMs[k];
        string Spread(long open) => s.Source == "TICKS" && ts.TryGetValue(open / tfMs, out var v) && v.N > 0 ? D(v.Sum / v.N) + "," + D(v.Max) : ",";
        foreach (var b in s.Bars[tfIndex])
            rows.Add((b.OpenUtcMs, string.Join(',', s.Name, b.OpenUtcMs.ToString(CultureInfo.InvariantCulture), F(b.Bid.O), F(b.Bid.H), F(b.Bid.L), F(b.Bid.C),
                F(b.Ask.O), F(b.Ask.H), F(b.Ask.L), F(b.Ask.C), b.Bid.N.ToString(CultureInfo.InvariantCulture), b.Ask.N.ToString(CultureInfo.InvariantCulture)) + "," + Spread(b.OpenUtcMs)));
        foreach (var (open, side, o) in s.OneSided[k])
        {
            var full = string.Join(',', F(o.O), F(o.H), F(o.L), F(o.C));
            var bid = side == 0 ? full : ",,,"; var ask = side == 1 ? full : ",,,";
            var bn = side == 0 ? o.N.ToString(CultureInfo.InvariantCulture) : ""; var an = side == 1 ? o.N.ToString(CultureInfo.InvariantCulture) : "";
            rows.Add((open, string.Join(',', s.Name, open.ToString(CultureInfo.InvariantCulture), bid, ask, bn, an) + ",,"));
        }
        rows.Sort((x, y) => x.Open.CompareTo(y.Open));
        using var w = new StreamWriter(path, false, new UTF8Encoding(false));
        w.Write(Header + "\n");
        foreach (var r in rows) w.Write(r.Line + "\n");
    }

    public static void WriteFx(R0Engine e, Dictionary<string, TermsRow> terms, string path)
    {
        var assets = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in terms.Values)
        {
            if (t.Contract.QuoteAsset is { Length: > 0 } q && q != "EUR") assets.Add(q);
            if (t.Contract.MinimumCommissionAsset is { Length: > 0 } m && m != "EUR") assets.Add(m);
        }
        assets.Add("USD");
        using var w = new StreamWriter(path, false, new UTF8Encoding(false));
        w.Write("open_ms,asset,to_eur\n");
        var eu = e.Symbols.FirstOrDefault(x => x.Name == "EURUSD");
        if (eu is null) return;
        var h1 = e.Symbols.ToDictionary(x => x.Name, x => x.Bars[3], StringComparer.Ordinal);
        var ptr = e.Symbols.ToDictionary(x => x.Name, _ => -1, StringComparer.Ordinal);
        foreach (var b in eu.Bars[3])
        {
            var t = b.OpenUtcMs + R0Engine.H1;
            foreach (var kv in h1)
            {
                var i = ptr[kv.Key];
                while (i + 1 < kv.Value.Count && kv.Value[i + 1].OpenUtcMs + R0Engine.H1 <= t) i++;
                ptr[kv.Key] = i;
            }
            decimal? Mid(string n) => ptr.TryGetValue(n, out var i) && i >= 0 ? h1[n][i].MidClose : null;
            foreach (var a in assets)
            {
                decimal? r = a == "USD" ? (Mid("EURUSD") is decimal m && m > 0m ? 1m / m : null)
                    : CloudContractTermsValidator.TryResolveTwoHopUsdRate(a, "EUR", Mid, out var rr) ? rr : null;
                if (r is decimal v && v > 0m) w.Write(t.ToString(CultureInfo.InvariantCulture) + "," + a + "," + v.ToString(CultureInfo.InvariantCulture) + "\n");
            }
        }
    }
}
