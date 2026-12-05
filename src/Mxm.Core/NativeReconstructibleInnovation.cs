using System.Runtime.CompilerServices;
namespace Mxm.Core;

public sealed record NativeInnovationForecast(string Symbol,string Source,long At,long Through,int Samples,
    int ValidationSamples,int PeerObservations,decimal MeanPriceChange,decimal MeanUncertainty,
    decimal PositiveProbability,decimal ValidationMaePrice,string Status)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeRankTransitionDiagnostic? RankDiagnostic {get;init;}
    public long OriginAt {get;init;}
    public long ValidUntil {get;init;}
    public decimal AnchorPrice {get;init;}
    public int HorizonBars {get;init;}=1;
    public string MeanUncertaintyKind => "STANDARD_ERROR_OF_VALIDATION_RESIDUAL_MEAN_NOT_PREDICTIVE_INTERVAL";
    public string DistributionKind => "EMPIRICAL_RESIDUAL_LOCATION_HEURISTIC_UNVALIDATED_COVERAGE";
    public decimal ResidualStandardDeviation {get;init;}
    public decimal EmpiricalLowerPriceChange {get;init;}
    public decimal EmpiricalUpperPriceChange {get;init;}
    public decimal ZeroForecastValidationMaePrice {get;init;}
    public decimal DriftForecastValidationMaePrice {get;init;}
    public decimal MeanFavorablePrice {get;init;}
    public decimal MeanAdversePrice {get;init;}
    public decimal DirectionPersistenceFraction {get;init;}
}

// A bounded, deterministic PRICE model, rebuilt from completed native bars.
// Labels include every adjacent matured bar, including untraded/rejected opportunities.
// Its one-bar forecast horizon does not impose a time exit. No execution or equity is invented.
public static class NativeReconstructibleInnovation
{
    public const string Peer="RECONSTRUCTIBLE_PEER_INNOVATION", Shock="RECONSTRUCTIBLE_LOCAL_SHOCK",
        Persistence="RECONSTRUCTIBLE_PATH_PERSISTENCE";
    public const string RankTransition="RECONSTRUCTIBLE_ORDINAL_COHORT_TRANSITION", RankAdaptive="RECONSTRUCTIBLE_ORDINAL_COHORT_ADAPTIVE";
    public static bool IsRankSource(string? source)=>source is RankTransition or RankAdaptive;
    public static bool IsSource(string? source)=>source is Peer or Shock or Persistence or RankTransition or RankAdaptive;
    public static bool IsFresh(NativeInnovationForecast forecast,long at)=>forecast.OriginAt<at&&at<forecast.ValidUntil;
    // Same opportunity is defined by the forecast's local anchor clock and
    // target horizon, not by the time at which global context is observed.
    // This classifies output revisions, not equivalence of raw source evidence.
    public static string CompareObservation(NativeInnovationForecast previous,NativeInnovationForecast current)
    {
        if(previous.Symbol!=current.Symbol||previous.Source!=current.Source||
            previous.OriginAt!=current.OriginAt||previous.ValidUntil!=current.ValidUntil||
            previous.HorizonBars!=current.HorizonBars)
            return "DISTINCT_OPPORTUNITY";
        if(previous.At>current.At)throw new ArgumentException("INNOVATION_OBSERVATION_CLOCK");
        return previous with {At=0} == current with {At=0}
            ? "REPEATED_FORECAST_OUTPUT" : "REVISED_FORECAST_OUTPUT";
    }
    public const int RequiredBars=72;
    public const int MaximumNativeHistoryBars=288;
    const long Hour=3_600_000L;
    sealed record Row(long Through,decimal X,decimal Y,int Peers,decimal Favorable,decimal Adverse,decimal Persistence);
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
        if(!IsSource(source))throw new ArgumentException("INNOVATION_SOURCE");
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
            if(byKey.TryGetValue((symbol,source),out var saved))return saved is null||!IsFresh(saved,at)?null:saved with {At=at};
            var value=IsRankSource(source)?NativeRankTransition.Estimate(series,symbol,at,source):Estimate(series,symbol,at,source);byKey[(symbol,source)]=value;return value is not null&&IsFresh(value,at)?value:null;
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
            if(source==Persistence)
            {
                if(i<12||Enumerable.Range(i-11,12).Any(j=>b[j-1].CloseAt!=b[j].OpenAt))return null;
                decimal path=Enumerable.Range(i-11,12).Sum(j=>Math.Abs(b[j].Close-b[j-1].Close));
                return (path>0m?(b[i].Close-b[i-12].Close)/path:0m,0);
            }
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
        int horizon=source==Persistence?4:1;
        for(int i=4;i+horizon<b.Length;i++)
            if(Enumerable.Range(i+1,horizon).All(j=>b[j-1].CloseAt==b[j].OpenAt)&&Feature(i) is { } f)
            {
                var future=b.Skip(i+1).Take(horizon).ToArray();
                decimal y=(b[i+horizon].Close-b[i].Close)/b[i].Close;
                rows.Add(new(b[i+horizon].CloseAt,f.X,y,f.Peers,
                    Math.Max(0m,(future.Max(x=>x.High)-b[i].Close)/b[i].Close),
                    Math.Max(0m,(b[i].Close-future.Min(x=>x.Low))/b[i].Close),
                    future.Count(x=>Math.Sign(x.Close-x.Open)==Math.Sign(y))/(decimal)horizon));
            }
        rows=rows.TakeLast(RequiredBars).ToList();
        if(rows.Count<30||Feature(b.Length-1) is not { } target)return null;
        int split=rows.Count*2/3;var older=rows.Take(split).ToArray();var validation=rows.Skip(split).ToArray();
        if(horizon>1)older=older.Where(r=>r.Through<=validation[0].Through-horizon*Hour).ToArray();
        if(older.Length<16)return null;
        var first=Fit(older);
        var errors=validation.Select(r=>r.Y-first.A-first.B*r.X).ToArray();
        decimal bias=errors.Average(),mae=errors.Average(Math.Abs);
        decimal sem=(decimal)Math.Sqrt(errors.Sum(e=>Math.Pow((double)(e-bias),2))/(errors.Length*(errors.Length-1d)));
        var fit=Fit(rows.ToArray());decimal mean=fit.A+fit.B*target.X+bias;
        decimal positive=errors.Count(e=>mean+e-bias>0m)/(decimal)errors.Length;
        decimal price=b[^1].Close;
        var centered=errors.Select(e=>e-bias).OrderBy(e=>e).ToArray();
        decimal Quantile(decimal p)=>centered[(int)decimal.Floor(p*(centered.Length-1))];
        decimal sd=(decimal)Math.Sqrt(errors.Sum(e=>Math.Pow((double)(e-bias),2))/(errors.Length-1d));
        return new(symbol,source,at,rows[^1].Through,rows.Count,validation.Length,target.Peers,
            mean*price,sem*price,positive,mae*price,
            "CONDITIONAL_PRICE_FORECAST_ALL_MATURED_BARS_NO_FILL_COST_OR_EQUITY_CLAIM")
        {OriginAt=b[^1].CloseAt,ValidUntil=checked(b[^1].CloseAt+horizon*Hour),AnchorPrice=price,HorizonBars=horizon,
         ResidualStandardDeviation=sd*price,EmpiricalLowerPriceChange=(mean+Quantile(.1m))*price,
         EmpiricalUpperPriceChange=(mean+Quantile(.9m))*price,
         ZeroForecastValidationMaePrice=validation.Average(r=>Math.Abs(r.Y))*price,
         DriftForecastValidationMaePrice=validation.Average(r=>Math.Abs(r.Y-older.Average(o=>o.Y)))*price,
         MeanFavorablePrice=validation.Average(r=>r.Favorable)*price,MeanAdversePrice=validation.Average(r=>r.Adverse)*price,
         DirectionPersistenceFraction=validation.Average(r=>r.Persistence)};
    }
}
