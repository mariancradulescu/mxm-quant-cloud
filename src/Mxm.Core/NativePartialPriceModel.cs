namespace Mxm.Core;

internal enum NativePriceComponent { Endpoint, Favorable, Adverse, ObservedBarExtremaOrder }
internal enum NativePriceFeatureAvailability { HistoricalCoupledV1, IndependentV2 }
internal sealed record NativePartialPriceState(string Symbol,long Origin,decimal Anchor,decimal Scale,decimal?[] Features);
internal sealed record NativePartialPriceLabel(long Origin,long AvailableAt,decimal? Endpoint,decimal? Favorable,decimal? Adverse,decimal? ObservedBarExtremaOrder)
{
    internal decimal? Value(NativePriceComponent target)=>target switch {
        NativePriceComponent.Endpoint=>Endpoint,NativePriceComponent.Favorable=>Favorable,
        NativePriceComponent.Adverse=>Adverse,NativePriceComponent.ObservedBarExtremaOrder=>ObservedBarExtremaOrder,_=>null};
}
internal sealed record NativePartialPriceRow(NativePartialPriceState State,NativePartialPriceLabel Label);
internal sealed record NativePartialPriceForecast(NativePriceComponent Target,int Mask,int SupportMask,int Samples,int Days,
    int EndpointWithoutPathSamples,long LatestAvailableAt,decimal Mean,decimal Lower,decimal Median,decimal Upper,decimal PositiveProbability);

// The panel indexes source bars, not executed orders. Each State reads only
// completed bars at or before Origin. Each Label is a separate exact-clock
// observation, never supplied as a feature. The runtime can construct the same
// state from the available closed prefix without external persistent storage.
internal sealed class NativePartialPricePanel
{
    internal const long Hour=3_600_000L,Day=86_400_000L;
    readonly Dictionary<string,(NativeSourceSeries Series,Dictionary<long,NativeClosedMarketBar> Bars)> data;
    readonly NativePriceFeatureAvailability availability;
    internal NativePartialPricePanel(IEnumerable<NativeSourceSeries> series,
        NativePriceFeatureAvailability availability=NativePriceFeatureAvailability.IndependentV2)
    {
        if(availability is not (NativePriceFeatureAvailability.HistoricalCoupledV1 or NativePriceFeatureAvailability.IndependentV2))
            throw new ArgumentOutOfRangeException(nameof(availability));
        this.availability=availability;
        data=series.ToDictionary(s=>s.Symbol,s=>(s,s.Bars.ToDictionary(b=>b.CloseAt)),StringComparer.Ordinal);
    }
    static bool Valid(NativeClosedMarketBar b,long at)=>b.CloseAt==at&&b.OpenAt==at-Hour&&b.Low>0m&&
        b.Open>=b.Low&&b.Close>=b.Low&&b.High>=Math.Max(b.Open,b.Close)&&b.TickVolume>=0;
    NativeClosedMarketBar? Bar(string symbol,long at)=>data[symbol].Bars.TryGetValue(at,out var b)&&Valid(b,at)?b:null;
    static decimal Range(NativeClosedMarketBar b,NativeClosedMarketBar p)
        =>Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-p.Close),Math.Abs(b.Low-p.Close)));
    internal NativePartialPriceState? State(string symbol,long origin,long decisionAt)
    {
        if(origin>=decisionAt||origin<=0)throw new ArgumentException("PARTIAL_PRICE_CAUSAL_STATE");
        if(Bar(symbol,origin) is not { } current||Bar(symbol,origin-Hour) is not { } previous)return null;
        decimal range=Range(current,previous);if(range<=0m)return null;
        var features=new decimal?[9];features[0]=(current.Close-previous.Close)/range;
        var history=Enumerable.Range(0,13).Select(j=>Bar(symbol,origin-j*Hour)).ToArray();
        bool independent=availability==NativePriceFeatureAvailability.IndependentV2;
        if((independent?history.Take(5):history).All(b=>b is not null))
            features[1]=(current.Close-history[4]!.Close)/range;
        if(history.All(b=>b is not null))
        {
            decimal path=Enumerable.Range(0,12).Sum(j=>Math.Abs(history[j]!.Close-history[j+1]!.Close));
            features[2]=path>0m?(current.Close-history[12]!.Close)/path:0m;
        }
        if(independent)
        {
            if(history.Skip(1).Take(6).All(b=>b is not null))
            {
                decimal volume=history.Skip(1).Take(6).Average(b=>(decimal)b!.TickVolume);
                if(volume>0m)features[3]=current.TickVolume/volume-1m;
            }
            if(history.Take(8).All(b=>b is not null))
            {
                decimal oldRange=Enumerable.Range(1,6).Average(j=>Range(history[j]!,history[j+1]!));
                if(oldRange>0m)features[4]=range/oldRange-1m;
            }
        }
        else if(history.Take(8).All(b=>b is not null))
        {
            decimal volume=history.Skip(1).Take(6).Average(b=>(decimal)b!.TickVolume);
            decimal oldRange=Enumerable.Range(1,6).Average(j=>Range(history[j]!,history[j+1]!));
            if(volume>0m&&oldRange>0m){features[3]=current.TickVolume/volume-1m;features[4]=range/oldRange-1m;}
        }
        string? kind=data[symbol].Series.AssetClass;
        // Contemporaneous and one-hour earlier peer information are separate
        // blocks. Absence of either never invalidates local features.
        void Peers(long through,int first)
        {
            if(kind is null)return;
            var observed=data.Where(k=>k.Key!=symbol&&k.Value.Series.AssetClass is not null)
                .Select(k=>(Class:k.Value.Series.AssetClass,Bar:Bar(k.Key,through))).Where(k=>k.Bar is not null).ToArray();
            var own=observed.Where(k=>k.Class==kind).ToArray();
            var other=observed.Where(k=>k.Class!=kind).GroupBy(k=>k.Class).ToArray();
            if(!independent&&(own.Length<2||other.Length<2))return;
            decimal Move(NativeClosedMarketBar b)=>(b.Close-b.Open)/b.Open*current.Close/range;
            if(own.Length>=2)features[first]=own.Average(k=>Move(k.Bar!));
            if(other.Length>=2)features[first+1]=other.Average(g=>g.Average(k=>Move(k.Bar!)));
        }
        Peers(origin,5);Peers(origin-Hour,7);
        return new(symbol,origin,current.Close,range,features);
    }
    internal NativePartialPriceLabel Label(NativePartialPriceState state,int horizon,long observedThrough)
    {
        if(horizon is <1 or >2)throw new ArgumentException("PARTIAL_PRICE_HORIZON");
        long end=state.Origin+horizon*Hour;
        if(end>observedThrough)throw new ArgumentException("PARTIAL_PRICE_UNMATURED_LABEL");
        var terminal=Bar(state.Symbol,end);
        decimal? endpoint=terminal is null?null:(terminal.Close-state.Anchor)/state.Scale;
        var path=Enumerable.Range(1,horizon).Select(j=>Bar(state.Symbol,state.Origin+j*Hour)).ToArray();
        if(path.Any(b=>b is null))return new(state.Origin,end,endpoint,null,null,null);
        decimal up=Math.Max(0m,(path.Max(b=>b!.High)-state.Anchor)/state.Scale);
        decimal down=Math.Max(0m,(state.Anchor-path.Min(b=>b!.Low))/state.Scale);
        int hi=Array.FindIndex(path,b=>b!.High==path.Max(x=>x!.High));
        int lo=Array.FindIndex(path,b=>b!.Low==path.Min(x=>x!.Low));
        // Only observed order of extrema on DISTINCT completed bars. Same
        // bar, ties across bars, zero excursion and physical first-touch
        // order cannot be inferred. No path label is manufactured.
        bool unique=path.Count(b=>b!.High==path.Max(x=>x!.High))==1&&path.Count(b=>b!.Low==path.Min(x=>x!.Low))==1;
        decimal? order=up>0m&&down>0m&&unique&&hi!=lo?(hi<lo?1m:0m):null;
        return new(state.Origin,end,endpoint,up,down,order);
    }
}
internal enum NativePartialHistorySelection { Compatible72, HistoricalRaw72 }

internal static class NativePartialPriceModel
{
    internal static int[] Columns(int mask)=>new[]{0}.Concat((mask&1)!=0?new[]{1,2}:Array.Empty<int>())
        .Concat((mask&2)!=0?new[]{3,4}:Array.Empty<int>()).Concat((mask&4)!=0?new[]{5,6}:Array.Empty<int>())
        .Concat((mask&8)!=0?new[]{7,8}:Array.Empty<int>()).ToArray();
    internal static bool Supports(NativePartialPriceState state,int mask)
        =>mask is >=0 and <=15&&state.Features.Length==9&&Columns(mask).All(i=>state.Features[i].HasValue);
    internal static NativePartialPriceForecast? Estimate(IEnumerable<NativePartialPriceRow> history,NativePartialPriceState target,
        long decisionAt,NativePriceComponent component,int mask,int supportMask,
        NativePartialHistorySelection selection=NativePartialHistorySelection.Compatible72)
    {
        if(mask is <-1 or >15||supportMask is <0 or >15||mask>=0&&(mask&supportMask)!=mask||target.Origin>=decisionAt)
            throw new ArgumentException("PARTIAL_PRICE_MODEL_BINDING");
        if(!Supports(target,supportMask))return null;
        var causal=history.Where(r=>r.State.Symbol==target.Symbol&&r.State.Origin==r.Label.Origin&&r.State.Origin<r.Label.AvailableAt&&
            r.Label.AvailableAt<decisionAt&&r.State.Origin<target.Origin).OrderBy(r=>r.State.Origin);
        bool Compatible(NativePartialPriceRow r)=>Supports(r.State,supportMask)&&r.Label.Value(component).HasValue;
        // The 72-row relevance/resource comparison is retained. Only the
        // eligible mature population can consume that budget. The historical
        // ordering is explicitly named for immutable experiment reproduction.
        var eligible=selection switch
        {
            NativePartialHistorySelection.Compatible72=>causal.Where(Compatible).ToArray(),
            NativePartialHistorySelection.HistoricalRaw72=>causal.TakeLast(72).Where(Compatible).ToArray(),
            _=>throw new ArgumentException("PARTIAL_PRICE_HISTORY_SELECTION")
        };
        if(eligible.Select(r=>r.State.Origin).Distinct().Count()!=eligible.Length)
            throw new ArgumentException("PARTIAL_PRICE_DUPLICATE_ORIGIN");
        var rows=eligible.TakeLast(72).ToArray();
        var byDay=rows.GroupBy(r=>r.Label.AvailableAt/NativePartialPricePanel.Day).ToDictionary(g=>g.Key,g=>g.Count());
        if(rows.Length<16||byDay.Count<3)return null;
        int[] columns=mask<0?Array.Empty<int>():Columns(mask);
        var scales=columns.Select(i=>
        {
            decimal mean=rows.Average(r=>r.State.Features[i]!.Value);
            return rows.Average(r=>Math.Abs(r.State.Features[i]!.Value-mean));
        }).ToArray();
        var weighted=rows.Select(r=>
        {
            decimal distance=0m;int count=0;
            for(int j=0;j<columns.Length;j++)if(scales[j]>0m)
            {distance+=Math.Abs(r.State.Features[columns[j]]!.Value-target.Features[columns[j]]!.Value)/scales[j];count++;}
            decimal affinity=1m/(1m+(count>0?distance/count:0m));
            return (Value:r.Label.Value(component)!.Value,Weight:affinity/byDay[r.Label.AvailableAt/NativePartialPricePanel.Day]);
        }).OrderBy(r=>r.Value).ToArray();
        decimal mass=weighted.Sum(r=>r.Weight);
        decimal Quantile(decimal p)
        {
            decimal acc=0m;foreach(var row in weighted){acc+=row.Weight;if(acc>=p*mass)return row.Value;}
            return weighted[^1].Value;
        }
        return new(component,mask,supportMask,rows.Length,byDay.Count,
            rows.Count(r=>r.Label.Endpoint.HasValue&&!r.Label.Favorable.HasValue),rows.Max(r=>r.Label.AvailableAt),
            weighted.Sum(r=>r.Weight*r.Value)/mass,Quantile(.1m),Quantile(.5m),Quantile(.9m),
            weighted.Where(r=>r.Value>0m).Sum(r=>r.Weight)/mass);
    }
}
