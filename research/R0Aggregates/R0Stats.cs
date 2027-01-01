namespace Mxm.Research.R0;

internal static class R0Stats
{
    public static readonly double[] Q9 = { 0.01, 0.05, 0.10, 0.25, 0.50, 0.75, 0.90, 0.95, 0.99 };
    public static readonly double[] Q5 = { 0.50, 0.75, 0.90, 0.95, 0.99 };
    public const int MinCellN = 30;
    public const int MinPairN = 200; // QUANT M-3 decision: spec section 9 threshold; n < 200 => SUPPRESSED_LOW_N

    /// <summary>Pair correlation published only when n_pair &gt;= MinPairN (spec M18).</summary>
    public static double PairRho(List<double> a, List<double> b) => a.Count >= MinPairN ? Pearson(a, b) : double.NaN;

    /// <summary>Hyndman-Fan type 7 (numpy default) on an ascending array.</summary>
    public static double Quantile(double[] sorted, double p)
    {
        var n = sorted.Length;
        if (n == 0) return double.NaN;
        var h = (n - 1) * p;
        var lo = (int)Math.Floor(h);
        var hi = Math.Min(lo + 1, n - 1);
        return sorted[lo] + (h - lo) * (sorted[hi] - sorted[lo]);
    }

    /// <summary>Mean, sample SD, G1 skewness and G2 excess kurtosis (adjusted Fisher-Pearson).</summary>
    public static (double Mean, double Sd, double Skew, double Kurt) Moments(double[] x)
    {
        var n = x.Length;
        if (n == 0) return (double.NaN, double.NaN, double.NaN, double.NaN);
        double mean = 0; foreach (var v in x) mean += v; mean /= n;
        double m2 = 0, m3 = 0, m4 = 0;
        foreach (var v in x) { var d = v - mean; var d2 = d * d; m2 += d2; m3 += d2 * d; m4 += d2 * d2; }
        var sd = n > 1 ? Math.Sqrt(m2 / (n - 1)) : double.NaN;
        m2 /= n; m3 /= n; m4 /= n;
        double skew = double.NaN, kurt = double.NaN;
        if (n > 2 && m2 > 0) skew = Math.Sqrt((double)n * (n - 1)) / (n - 2) * m3 / Math.Pow(m2, 1.5);
        if (n > 3 && m2 > 0) kurt = (double)(n - 1) / ((n - 2) * (double)(n - 3)) * ((n + 1) * (m4 / (m2 * m2) - 3.0) + 6.0);
        return (mean, sd, skew, kurt);
    }

    public static double Pearson(List<double> a, List<double> b)
    {
        var n = a.Count;
        if (n < 2) return double.NaN;
        double ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
        for (var i = 0; i < n; i++) { var da = a[i] - ma; var db = b[i] - mb; sab += da * db; saa += da * da; sbb += db * db; }
        return saa > 0 && sbb > 0 ? sab / Math.Sqrt(saa * sbb) : double.NaN;
    }

    public static decimal? MedianDecimal(List<decimal> v)
    {
        if (v.Count == 0) return null;
        var s = v.ToArray(); Array.Sort(s);
        var m = s.Length / 2;
        return s.Length % 2 == 1 ? s[m] : (s[m - 1] + s[m]) / 2m;
    }

    /// <summary>6 significant digits (publication precision; avoids leaking exact raw values).</summary>
    public static double R6(double x) =>
        x == 0 || !double.IsFinite(x) ? x : double.Parse(x.ToString("G6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    public static JsonNode? Num(double x) => double.IsFinite(x) ? JsonValue.Create(R6(x)) : null;
    public static JsonNode? Num(decimal? x) => x is null ? null : Num((double)x.Value);

    public static JsonArray Arr(IEnumerable<JsonNode?> items) { var a = new JsonArray(); foreach (var i in items) a.Add(i); return a; }

    /// <summary>Distribution block; suppressed (only status and n) below the minimum cell size.</summary>
    public static JsonObject Stat(List<double> values)
    {
        var o = new JsonObject { ["n"] = values.Count };
        if (values.Count < MinCellN) { o["status"] = "SUPPRESSED_N_LT_30"; return o; }
        var s = values.ToArray(); Array.Sort(s);
        var (mean, sd, skew, kurt) = Moments(s);
        o["status"] = "OK";
        o["q"] = Arr(Q9.Select(p => Num(Quantile(s, p))));
        o["mean"] = Num(mean); o["sd"] = Num(sd); o["skew"] = Num(skew); o["kurtosis"] = Num(kurt);
        return o;
    }

    /// <summary>Spread quantile block (p50,p75,p90,p95,p99) in bps and price units.</summary>
    public static JsonObject SpreadQ(List<double> bps, List<double>? px)
    {
        var o = new JsonObject { ["n"] = bps.Count };
        if (bps.Count < MinCellN) { o["status"] = "SUPPRESSED_N_LT_30"; return o; }
        var s = bps.ToArray(); Array.Sort(s);
        o["status"] = "OK";
        o["bps"] = Arr(Q5.Select(p => Num(Quantile(s, p))));
        if (px is not null) { var t = px.ToArray(); Array.Sort(t); o["px"] = Arr(Q5.Select(p => Num(Quantile(t, p)))); }
        else o["px"] = null;
        return o;
    }
}

/// <summary>Event-weighted spread histogram: log bins of 0.5% relative width from 1e-3 bps to 1e5 bps.</summary>
internal sealed class LogHist
{
    public const double BaseBps = 1e-3;
    public static readonly double Step = Math.Log(1.005);
    public static readonly int Bins = (int)Math.Ceiling(Math.Log(1e8) / Math.Log(1.005)) + 1;
    private readonly long[] _bins = new long[Bins];
    public long Zero, N, Overflow;

    public void Add(double bps)
    {
        N++;
        if (bps <= 0) { Zero++; return; }
        var i = bps < BaseBps ? 0 : (int)(Math.Log(bps / BaseBps) / Step);
        if (i >= Bins) { i = Bins - 1; Overflow++; }
        _bins[i]++;
    }

    public void AddFrom(LogHist o) { for (var i = 0; i < Bins; i++) _bins[i] += o._bins[i]; Zero += o.Zero; N += o.N; Overflow += o.Overflow; }

    /// <summary>Quantile at rank p*(N-1) (nearest bin, geometric bin centre).</summary>
    public double Quantile(double p)
    {
        if (N == 0) return double.NaN;
        var rank = (long)Math.Round(p * (N - 1));
        if (rank < Zero) return 0;
        var c = Zero;
        for (var i = 0; i < Bins; i++) { c += _bins[i]; if (rank < c) return BaseBps * Math.Exp((i + 0.5) * Step); }
        return BaseBps * Math.Exp((Bins - 0.5) * Step);
    }

    public JsonObject Block()
    {
        var o = new JsonObject { ["n"] = N };
        if (N < R0Stats.MinCellN) { o["status"] = "SUPPRESSED_N_LT_30"; return o; }
        o["status"] = "OK";
        o["bps"] = R0Stats.Arr(R0Stats.Q5.Select(p => R0Stats.Num(Quantile(p))));
        o["px"] = null;
        return o;
    }
}
