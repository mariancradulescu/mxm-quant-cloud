using System.Runtime.CompilerServices;
namespace Mxm.Core;

// Cross-sectional ordinal mobility on the *same* contemporaneously observable
// cohort across adjacent H1 bars, not a peer return mean or local persistence.
// All matured labels (including no-trade opportunities) are reconstructed
// from completed price bars. No monetary observations or execution invented.
public sealed record NativeRankTransitionDiagnostic(decimal ContextWeight,decimal ContextMae,
    decimal UnconditionalMae,decimal ContextBrier,decimal UnconditionalBrier,
    decimal ContextExcursionMae,decimal UnconditionalExcursionMae,int RecentPairedLabels);
internal static class NativeRankTransition
{
    const long Hour=3_600_000L;
    sealed record Feature(decimal Rank,decimal Mobility,decimal Breadth);
    sealed record Row(long Origin,long Through,Feature X,decimal Y,decimal Up,decimal Down);
    sealed record Prediction(decimal Mean,decimal Probability,decimal Up,decimal Down,decimal Sd,decimal Low,decimal High);
    sealed class Panel {public Dictionary<(string,long),Feature> Features=new();}
    static readonly ConditionalWeakTable<NativeSourceSeries[],Panel> Cache=new();
    static bool Valid(NativeClosedMarketBar b)=>b.Open>0m&&b.Close>0m&&b.Low>0m&&
        b.Low<=Math.Min(b.Open,b.Close)&&b.High>=Math.Max(b.Open,b.Close)&&b.CloseAt-b.OpenAt==Hour;
    static Panel Build(NativeSourceSeries[] series)
    {
        var p=new Panel();
        foreach(var cls in series.Where(s=>!string.IsNullOrWhiteSpace(s.AssetClass)).GroupBy(s=>s.AssetClass))
        {
            var grid=cls.SelectMany(s=>s.Bars.Where(Valid).Select(b=>(s.Symbol,At:b.CloseAt,R:(b.Close-b.Open)/b.Open)))
                .GroupBy(b=>b.At).ToDictionary(g=>g.Key,g=>g.ToDictionary(x=>x.Symbol,x=>x.R,StringComparer.Ordinal));
            foreach(var pair in grid)
            {
                if(!grid.TryGetValue(pair.Key-Hour,out var prior))continue;
                var names=pair.Value.Keys.Where(prior.ContainsKey).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                if(names.Length<4)continue;
                decimal Rank(Dictionary<string,decimal> v,string s)=>(names.Count(n=>v[n]<v[s])+.5m*names.Count(n=>v[n]==v[s]))/names.Length;
                decimal breadth=names.Sum(n=>Math.Sign(pair.Value[n]))/(decimal)names.Length;
                foreach(string s in names)
                {
                    decimal rank=Rank(pair.Value,s);
                    p.Features[(s,pair.Key)]=new(rank,rank-Rank(prior,s),breadth);
                }
            }
        }
        return p;
    }
    static decimal Distance(Feature a,Feature b)=>Math.Abs(a.Rank-b.Rank)+Math.Abs(a.Mobility-b.Mobility)+Math.Abs(a.Breadth-b.Breadth)/2m;
    static Prediction Predict(Row[] rows,Feature target,bool conditional)
    {
        // Fixed kernel; no tuning on evaluation-period outcomes. Equal day
        // weighting prevents a single dense session dominating sample mass.
        var days=rows.GroupBy(x=>x.Origin/86_400_000L).ToDictionary(g=>g.Key,g=>g.Count());
        var w=rows.Select(r=>(R:r,W:(conditional?1m/(1m+4m*Distance(r.X,target)):1m)/days[r.Origin/86_400_000L])).ToArray();
        decimal mass=w.Sum(x=>x.W);
        decimal Avg(Func<Row,decimal> f)=>w.Sum(x=>x.W*f(x.R))/mass;
        decimal mean=Avg(x=>x.Y);
        decimal Quantile(decimal q){decimal cumulative=0;foreach(var x in w.OrderBy(x=>x.R.Y)){cumulative+=x.W;if(cumulative>=mass*q)return x.R.Y;}return w.Max(x=>x.R.Y);}
        return new(mean,Avg(x=>x.Y>0m?1m:0m),Avg(x=>x.Up),Avg(x=>x.Down),
            (decimal)Math.Sqrt((double)Avg(x=>(x.Y-mean)*(x.Y-mean))),Quantile(.1m),Quantile(.9m));
    }
    internal static NativeInnovationForecast? Estimate(NativeSourceSeries[] series,string symbol,long at,string source)
    {
        var b=series.SingleOrDefault(x=>x.Symbol==symbol)?.Bars;
        if(b is null||b.Length<40||b.Any(x=>!Valid(x))||b.Zip(b.Skip(1),(a,z)=>a.CloseAt<z.CloseAt).Any(x=>!x))return null;
        var panel=Cache.GetValue(series,Build).Features;
        if(!panel.TryGetValue((symbol,b[^1].CloseAt),out var target))return null;
        const int horizon=2;
        var rows=new List<Row>();
        for(int i=1;i+horizon<b.Length;i++)
        {
            if(!panel.TryGetValue((symbol,b[i].CloseAt),out var x)||b[i].CloseAt!=b[i+1].OpenAt||b[i+1].CloseAt!=b[i+2].OpenAt)continue;
            decimal p=b[i].Close;
            rows.Add(new(b[i].CloseAt,b[i+2].CloseAt,x,(b[i+2].Close-p)/p,
                Math.Max(0m,(Math.Max(b[i+1].High,b[i+2].High)-p)/p),
                Math.Max(0m,(p-Math.Min(b[i+1].Low,b[i+2].Low))/p)));
        }
        var all=rows.TakeLast(144).ToArray();
        if(all.Length<40)return null;
        var errors=new List<(decimal Model,decimal Base,decimal Brier,decimal BaseBrier,decimal Excursion,decimal BaseExcursion,decimal Residual)>();
        foreach(var row in all.TakeLast(24))
        {
            var known=all.Where(r=>r.Through<=row.Origin).TakeLast(96).ToArray();
            if(known.Length<24)continue;
            var a=Predict(known,row.X,true);var z=Predict(known,row.X,false);decimal hit=row.Y>0m?1m:0m;
            errors.Add((Math.Abs(row.Y-a.Mean),Math.Abs(row.Y-z.Mean),(a.Probability-hit)*(a.Probability-hit),
                (z.Probability-hit)*(z.Probability-hit),Math.Abs(row.Up-a.Up)+Math.Abs(row.Down-a.Down),
                Math.Abs(row.Up-z.Up)+Math.Abs(row.Down-z.Down),row.Y-a.Mean));
        }
        if(errors.Count<12)return null;
        decimal mae=errors.Average(x=>x.Model),baseline=errors.Average(x=>x.Base);
        decimal br=errors.Average(x=>x.Brier),bbr=errors.Average(x=>x.BaseBrier);
        decimal ex=errors.Average(x=>x.Excursion),bex=errors.Average(x=>x.BaseExcursion);
        // Continuous, recoverable relative skill from matched matured paths.
        // Equal errors give equal weights, not a permanent loss-based switch.
        decimal Share(decimal a,decimal z)=>a+z>0m?z/(a+z):.5m;
        decimal weight=source==NativeReconstructibleInnovation.RankAdaptive?
            (Share(mae,baseline)+Share(br,bbr)+Share(ex,bex))/3m:1m;
        var fit=all.TakeLast(96).ToArray();
        var c=Predict(fit,target,true);var u=Predict(fit,target,false);
        decimal Blend(decimal a,decimal z)=>weight*a+(1m-weight)*z;
        // Exact mixture moments; quantiles are computed from the same
        // mixture weights, not by averaging separate quantiles.
        var dayCounts=fit.GroupBy(x=>x.Origin/86_400_000L).ToDictionary(g=>g.Key,g=>g.Count());
        decimal W(Row r,bool conditional)=>(conditional?1m/(1m+4m*Distance(r.X,target)):1m)/dayCounts[r.Origin/86_400_000L];
        decimal cm=fit.Sum(r=>W(r,true)),um=fit.Sum(r=>W(r,false));
        decimal Mix(Row r)=>weight*W(r,true)/cm+(1m-weight)*W(r,false)/um;
        decimal Quantile(decimal q){decimal cumulative=0;foreach(var row in fit.OrderBy(r=>r.Y)){cumulative+=Mix(row);if(cumulative>=q)return row.Y;}return fit.Max(r=>r.Y);}
        decimal mean=Blend(c.Mean,u.Mean),price=b[^1].Close;
        decimal sd=(decimal)Math.Sqrt((double)(fit.Sum(r=>Mix(r)*(r.Y-mean)*(r.Y-mean))));
        // The empirical residual scale is descriptive, not an independence
        // claim; admission retains the existing planning/risk gates.
        decimal sem=sd/(decimal)Math.Sqrt(fit.Length);
        return new(symbol,source,at,fit[^1].Through,fit.Length,errors.Count,0,
            mean*price,sem*price,Blend(c.Probability,u.Probability),mae*price,
            "ORDINAL_COHORT_TRANSITION_PAIRED_MATURED_PRICE_PATHS_NOT_MONETARY_FORECAST")
        {OriginAt=b[^1].CloseAt,ValidUntil=checked(b[^1].CloseAt+horizon*Hour),AnchorPrice=price,HorizonBars=horizon,
         ResidualStandardDeviation=sd*price,EmpiricalLowerPriceChange=Quantile(.1m)*price,EmpiricalUpperPriceChange=Quantile(.9m)*price,
         ZeroForecastValidationMaePrice=errors.Count>0?all.TakeLast(errors.Count).Average(r=>Math.Abs(r.Y))*price:0m,
         DriftForecastValidationMaePrice=baseline*price,MeanFavorablePrice=Blend(c.Up,u.Up)*price,MeanAdversePrice=Blend(c.Down,u.Down)*price,
         RankDiagnostic=new(weight,mae,baseline,br,bbr,ex,bex,errors.Count)};
    }
}
