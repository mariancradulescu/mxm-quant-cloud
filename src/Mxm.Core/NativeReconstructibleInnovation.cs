using System.Runtime.CompilerServices;
namespace Mxm.Core;

public sealed record NativeInnovationForecast(string Symbol,string Source,long At,long Through,int Samples,
    int ValidationSamples,int PeerObservations,decimal MeanPriceChange,decimal MeanUncertainty,
    decimal PositiveProbability,decimal ValidationMaePrice,string Status);

// A bounded, deterministic PRICE model, rebuilt from completed native bars.
// Labels include every adjacent matured bar, including untraded/rejected opportunities.
// Its one-bar forecast horizon does not impose a time exit. No execution or equity is invented.
public static class NativeReconstructibleInnovation
{
    public const string Peer="RECONSTRUCTIBLE_PEER_INNOVATION", Shock="RECONSTRUCTIBLE_LOCAL_SHOCK";
    public const int RequiredBars=72;
    public const int MaximumNativeHistoryBars=288;
    const long Hour=3_600_000L;
    sealed record Row(long Through,decimal X,decimal Y,int Peers);
    sealed class Cached
    {
        public long Latest;
        public Dictionary<(string,string),NativeInnovationForecast?> Values=new();
    }
    static readonly ConditionalWeakTable<NativeSourceSeries[],Cached> cache=new();
    static (decimal A,decimal B) Fit(Row[] rows)
    {
        decimal x=rows.Average(r=>r.X),y=rows.Average(r=>r.Y);
        decimal xx=rows.Sum(r=>(r.X-x)*(r.X-x));
        decimal xy=rows.Sum(r=>(r.X-x)*(r.Y-y));
        // Fixed shrinkage improves numerical stability; no held-out outcome selects it.
        decimal b=xx>0m?xy/(xx*1.25m):0m;
        return (y-b*x,b);
    }
    public static NativeInnovationForecast? Forecast(NativeSourceSeries[] series,string symbol,long at,string source)
    {
        if(source is not (Peer or Shock))throw new ArgumentException("INNOVATION_SOURCE");
        // Context arrays are immutable snapshots. Validate their identity once per H1 context.
        var savedContext=cache.GetValue(series,rows=>{
            if(rows.Select(s=>s.Symbol).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
                throw new ArgumentException("INNOVATION_DUPLICATE_SOURCE");
            return new Cached{Latest=rows.SelectMany(s=>s.Bars).Select(b=>b.CloseAt).DefaultIfEmpty(long.MinValue).Max()};
        });
        if(savedContext.Latest>=at)throw new ArgumentException("INNOVATION_CAUSAL_SOURCE");
        var byKey=savedContext.Values;
        lock(byKey)
        {
            if(byKey.TryGetValue((symbol,source),out var saved))return saved is null?null:saved with {At=at};
            var value=Estimate(series,symbol,at,source);byKey[(symbol,source)]=value;return value;
        }
    }
    static NativeInnovationForecast? Estimate(NativeSourceSeries[] series,string symbol,long at,string source)
    {
        var b=series.SingleOrDefault(s=>s.Symbol==symbol)?.Bars.TakeLast(MaximumNativeHistoryBars).ToArray();
        if(b is null||b.Length<40||b.Any(x=>x.Open<=0m||x.Close<=0m||x.High<x.Low||
            x.OpenAt>=x.CloseAt||x.CloseAt-x.OpenAt!=Hour)||
            b.Select(x=>x.CloseAt).Distinct().Count()!=b.Length)return null;
        if(!b.SequenceEqual(b.OrderBy(x=>x.CloseAt)))throw new ArgumentException("INNOVATION_UNSORTED_HISTORY");
        var peers=series.Where(s=>s.Symbol!=symbol).Select(s=>s.Bars
            .Where(x=>x.Open>0m&&x.Close>0m&&x.CloseAt-x.OpenAt==Hour)
            .GroupBy(x=>(x.OpenAt,x.CloseAt)).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single())).ToArray();
        (decimal X,int Peers)? Feature(int i)
        {
            if(i<4||Enumerable.Range(i-3,4).Any(j=>b[j-1].CloseAt!=b[j].OpenAt))return null;
            decimal local=(b[i].Close-b[i].Open)/b[i].Open;
            if(source==Shock)
            {
                decimal center=b.Skip(i-4).Take(4).Average(x=>x.Close);
                return ((b[i].Close-center)/center,0);
            }
            var moves=peers.Where(p=>p.ContainsKey((b[i].OpenAt,b[i].CloseAt)))
                .Select(p=>p[(b[i].OpenAt,b[i].CloseAt)]).Select(p=>(p.Close-p.Open)/p.Open).OrderBy(x=>x).ToArray();
            if(moves.Length<3)return null;
            // Median limits the influence of extreme return magnitudes; correlated peers can still be redundant.
            decimal median=moves.Length%2==1?moves[moves.Length/2]:(moves[moves.Length/2-1]+moves[moves.Length/2])/2m;
            return (median-local,moves.Length);
        }
        var rows=new List<Row>();
        for(int i=4;i+1<b.Length;i++)
            if(b[i].CloseAt==b[i+1].OpenAt&&Feature(i) is { } f)
                rows.Add(new(b[i+1].CloseAt,f.X,(b[i+1].Close-b[i].Close)/b[i].Close,f.Peers));
        rows=rows.TakeLast(RequiredBars).ToList();
        if(rows.Count<30||Feature(b.Length-1) is not { } target)return null;
        int split=rows.Count*2/3;var older=rows.Take(split).ToArray();var validation=rows.Skip(split).ToArray();
        var first=Fit(older);
        var errors=validation.Select(r=>r.Y-first.A-first.B*r.X).ToArray();
        decimal bias=errors.Average(),mae=errors.Average(Math.Abs);
        decimal sem=(decimal)Math.Sqrt(errors.Sum(e=>Math.Pow((double)(e-bias),2))/(errors.Length*(errors.Length-1d)));
        var fit=Fit(rows.ToArray());decimal mean=fit.A+fit.B*target.X+bias;
        decimal positive=errors.Count(e=>mean+e-bias>0m)/(decimal)errors.Length;
        decimal price=b[^1].Close;
        return new(symbol,source,at,rows[^1].Through,rows.Count,validation.Length,target.Peers,
            mean*price,sem*price,positive,mae*price,
            "CONDITIONAL_ONE_HOUR_PRICE_FORECAST_ALL_MATURED_BARS_NO_FILL_COST_OR_EQUITY_CLAIM");
    }
}
