namespace Mxm.Core;

// Same Core orthogonal estimator and paired-day selector, with a different
// information layout. Labels are H1 next-bar price changes, never fills/NET.
public sealed record NativeComplementaryTimeframePrediction(string Symbol,long OriginAt,decimal AnchorPrice,
    int SelectedMask,NativeBarTimeframe[] AvailableTimeframes,NativeBarTimeframe[] SelectedTimeframes,
    int Samples,int ValidationDays,decimal BaselineLoss,decimal SelectedLoss,decimal MeanPriceChange,long Through)
{
    internal NativeSourceForecast Fit {get;init;}=null!;
    internal NativeSourceForecast BaselineFit {get;init;}=null!;
    internal NativeSourceForecast? M15OnlyFit {get;init;}
}
public static class NativeComplementaryTimeframes
{
    static readonly NativeBarTimeframe[] Frames={NativeBarTimeframe.M1,NativeBarTimeframe.M5,NativeBarTimeframe.M15,
        NativeBarTimeframe.M30,NativeBarTimeframe.H4,NativeBarTimeframe.D1};
    const long Hour=3_600_000L,Day=86_400_000L;
    public static int HistoryBars(NativeBarTimeframe tf)=>Math.Max(
        NativeClosedMarketContext.CoverageWindows.Single(w=>w.Timeframe==tf).Count,
        tf==NativeBarTimeframe.H1?NativeReconstructibleInnovation.MaximumNativeHistoryBars:
            (int)(72L*Hour/NativeClosedMarketContext.Duration(tf))+3);
    internal static bool Valid(NativeTimeframeSourceSeries s,long at)
    {
        long width=NativeClosedMarketContext.Duration(s.Timeframe);
        return s.Bars.All(x=>x.Bar.OpenAt>=0&&x.Bar.CloseAt-x.Bar.OpenAt==width&&x.Bar.CloseAt<=x.SuccessorAt&&x.SuccessorAt<at&&
            x.Bar.Low>0m&&x.Bar.Low<=Math.Min(x.Bar.Open,x.Bar.Close)&&x.Bar.High>=Math.Max(x.Bar.Open,x.Bar.Close)&&x.Bar.TickVolume>=0)&&
            s.Bars.Zip(s.Bars.Skip(1),(a,b)=>a.Bar.OpenAt<b.Bar.OpenAt&&a.SuccessorAt<=b.Bar.OpenAt).All(x=>x);
    }
    static decimal? Feature(NativeWitnessedBar[] bars,long origin,long width)
    {
        // Historical feature available only if successor already witnessed at that origin.
        int lo=0,hi=bars.Length;
        while(lo<hi){int m=lo+(hi-lo)/2;if(bars[m].SuccessorAt<=origin)lo=m+1;else hi=m;}
        int i=lo-1;if(i<0)return null;
        var b=bars[i].Bar;
        if(origin-b.CloseAt>=width||b.High<=b.Low)return null;
        return (b.Close-b.Open)/(b.High-b.Low);
    }
    sealed record Row(long Origin,long Through,decimal?[] Features,decimal Outcome,decimal Favorable,decimal Adverse);
    static bool Support(Row[] rows)
    {
        var a=rows.TakeLast(72).ToArray();
        var dates=a.Select(r=>r.Through/Day).Distinct().OrderBy(x=>x).ToArray();
        if(dates.Length<3)return false;
        long split=dates[^2]*Day;
        return a.Count(r=>r.Through<split)>=16&&a.Count(r=>r.Origin>=split&&r.Through>=split)>=8&&
            a.Where(r=>r.Origin>=split&&r.Through>=split).Select(r=>r.Through/Day).Distinct().Count()>=2;
    }
    sealed record Cached(long Latest,long ComputedAt,NativeComplementaryTimeframePrediction[] Values);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NativeTimeframeSourceSeries[],Cached> cache=new();
    public static NativeComplementaryTimeframePrediction[] Predict(NativeTimeframeSourceSeries[] series,long at)
    {
        // Immutable acquisition snapshots, like the existing H1 predictor.
        // Never reuse a forecast across an earlier clock or stale anchor.
        if(cache.TryGetValue(series,out var saved)&&saved.Latest<at&&saved.ComputedAt<=at)
            return saved.Values.Where(x=>x.OriginAt<at&&at<x.OriginAt+Hour).ToArray();
        long latest=series.SelectMany(s=>s.Bars).Select(x=>x.SuccessorAt).DefaultIfEmpty(0L).Max();
        var values=Compute(series,at);
        if(latest<at)cache.GetValue(series,_=>new(latest,at,values));
        return values;
    }
    static NativeComplementaryTimeframePrediction[] Compute(NativeTimeframeSourceSeries[] series,long at)
    {
        var output=new List<NativeComplementaryTimeframePrediction>();
        foreach(var group in series.GroupBy(s=>s.Symbol,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            // Isolate duplicate or invalid lanes. No future OHLC in a fitted prefix.
            var lanes=group.GroupBy(s=>s.Timeframe).Where(g=>g.Count()==1&&Valid(g.Single(),at))
                .ToDictionary(g=>g.Key,g=>g.Single().Bars);
            if(!lanes.TryGetValue(NativeBarTimeframe.H1,out var hours)||hours.Length<40)continue;
            hours=hours.TakeLast(73).ToArray();
            var anchor=hours[^1].Bar;
            if(anchor.CloseAt>=at||at>=anchor.CloseAt+Hour||anchor.High<=anchor.Low)continue;
            decimal?[] Features(int i)
            {
                var bar=hours[i].Bar;long origin=hours[i].SuccessorAt;
                var values=new decimal?[7];values[0]=bar.High>bar.Low?(bar.Close-bar.Open)/(bar.High-bar.Low):null;
                for(int k=0;k<Frames.Length;k++)
                    if(lanes.TryGetValue(Frames[k],out var lane))values[k+1]=Feature(lane,origin,NativeClosedMarketContext.Duration(Frames[k]));
                return values;
            }
            var target=Features(hours.Length-1);
            if(!target[0].HasValue)continue;
            var rows=new List<Row>();
            for(int i=0;i<hours.Length-1;i++)
            {
                var a=hours[i];var b=hours[i+1];decimal scale=a.Bar.High-a.Bar.Low;
                if(scale<=0m||a.Bar.CloseAt!=b.Bar.OpenAt||a.SuccessorAt>=b.SuccessorAt||b.SuccessorAt>=at)continue;
                rows.Add(new(a.SuccessorAt,b.SuccessorAt,Features(i),(b.Bar.Close-a.Bar.Close)/scale,
                    Math.Max(0m,(b.Bar.High-a.Bar.Close)/scale),Math.Max(0m,(a.Bar.Close-b.Bar.Low)/scale)));
            }
            var common=rows.Where(r=>r.Features[0].HasValue).ToArray();if(!Support(common))continue;
            var active=new List<int>{0};
            // Select coverage only by availability and predeclared fit support,
            // not by the price labels. Every compared mask uses the same rows.
            for(int k=1;k<=Frames.Length;k++)
            {
                if(!target[k].HasValue)continue;
                var next=common.Where(r=>r.Features[k].HasValue).ToArray();
                if(!Support(next))continue;
                active.Add(k);common=next;
            }
            // Inactive slots are structural padding, not imputed observations;
            // the shared fitter never reads an inactive column.
            var data=common.Select(r=>new NativeSourceObservation(r.Origin,r.Through,
                r.Features.Select((v,i)=>active.Contains(i)?v!.Value:0m).ToArray(),r.Outcome,r.Favorable,r.Adverse)).ToArray();
            var query=target.Select((v,i)=>active.Contains(i)?v!.Value:0m).ToArray();
            var candidates=new List<NativeSourceCandidate>();
            int allowed=active.Where(i=>i>0).Aggregate(0,(mask,i)=>mask|(1<<((i-1)/2)));
            foreach(int mask in NativeComplementarySources.Masks.Where(m=>(m&~allowed)==0))
            {
                NativeSourceDayLoss[] days=Array.Empty<NativeSourceDayLoss>();
                var fit=NativeComplementarySources.Estimate(data,query,at,mask,1,anchor.High-anchor.Low,
                    x=>days=x,active.ToArray());
                if(fit is not null)candidates.Add(new(mask,fit,days));
            }
            if(!candidates.Any(x=>x.Mask==0))continue;
            var baseline=candidates.Single(x=>x.Mask==0);var best=NativeComplementarySources.SelectAdaptive(candidates);
            output.Add(new(group.Key,anchor.CloseAt,anchor.Close,best.Mask,active.Where(i=>i>0).Select(i=>Frames[i-1]).ToArray(),
                active.Where(i=>i>0&&(best.Mask&(1<<((i-1)/2)))!=0&&!best.Forecast.RedundantFeatures.Contains(i)).Select(i=>Frames[i-1]).ToArray(),
                best.Forecast.Samples,best.Forecast.ValidationDays,baseline.Forecast.ValidationLoss,best.Forecast.ValidationLoss,
                best.Forecast.Mean*best.Forecast.PriceRange,best.Forecast.LatestAvailableAt){Fit=best.Forecast,BaselineFit=baseline.Forecast,
                 M15OnlyFit=active.Contains(3)&&!active.Contains(4)?candidates.SingleOrDefault(c=>c.Mask==2)?.Forecast:null});
        }
        return output.ToArray();
    }
}
