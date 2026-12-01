using System.Runtime.CompilerServices;

namespace Mxm.Core;

// Experimental price destination only. The shared ledger still performs
// executable-price, fees, funding, margin, fill and held-position protection.
// These are not probability claims at a later intrahour entry or time exits.
internal static class NativeTrajectoryGeometry
{
    internal const string Empirical="TRAJECTORY_EMPIRICAL_GEOMETRY";
    internal const string Conditional="TRAJECTORY_CONDITIONAL_GEOMETRY";
    internal const string Available="TRAJECTORY_AVAILABLE_GEOMETRY";
    internal static bool IsMode(string? mode)=>mode is Empirical or Conditional or Available;
    sealed record CachedMarket(NativeConditionalTrajectory.Market Market,
        Dictionary<(long Close,int Mask,bool Conditional),NativeTrajectoryDistribution?> Forecasts);
    static readonly ConditionalWeakTable<NativeSourceSeries[],Dictionary<string,CachedMarket>> Cache=new();

    internal static NativeSourceSeries[] ClosedSeries(IEnumerable<NativeSourceSeries> sources,long at)
    {
        NativeClosedMarketBar[] Prefix(NativeClosedMarketBar[] bars)
        {
            int lo=0,hi=bars.Length;
            while(lo<hi){int m=lo+(hi-lo)/2;if(bars[m].CloseAt<at)lo=m+1;else hi=m;}
            int end=lo;lo=0;hi=end;long start=at-8*NativeConditionalTrajectory.Day;
            while(lo<hi){int m=lo+(hi-lo)/2;if(bars[m].CloseAt<start)lo=m+1;else hi=m;}
            return bars[Math.Max(0,lo-13)..end];
        }
        return sources.Select(s=>s with {Bars=Prefix(s.Bars)}).ToArray();
    }

    internal static decimal? Target(NativeSourceSeries[]? series,string symbol,long closeAt,long at,int side,string mode)
    {
        if(!IsMode(mode)||side is not (-1 or 1)||series is null||closeAt>=at||
            at-closeAt>NativeConditionalTrajectory.Hour||series.Any(s=>s.Bars.Any(b=>b.CloseAt>=at)))return null;
        var local=series.SingleOrDefault(x=>x.Symbol==symbol);
        if(local is null||local.Bars.LastOrDefault()?.CloseAt!=closeAt)return null;
        var markets=Cache.GetOrCreateValue(series);
        lock(markets)
        {
            if(!markets.TryGetValue(symbol,out var saved))
            {
                saved=new(new NativeConditionalTrajectory.Market(local,series),new());
                markets.Add(symbol,saved);
            }
            // Freeze the forecast at the first causal instant following the
            // completed H1 state. No partially elapsed path is re-scored as new.
            long forecastAt=closeAt+1;
            if(saved.Market.State(closeAt,forecastAt) is not { } target)return null;
            bool conditional=mode!=Empirical;
            // Availability hierarchy is registered and never chooses by P/L.
            // Failure of optional context falls back to actual local evidence.
            foreach(int mask in mode==Available?new[]{7,3,4,0}:new[]{0})
            {
                var key=(closeAt,mask,conditional);
                if(!saved.Forecasts.TryGetValue(key,out var d))
                {
                    d=saved.Market.Forecast(closeAt,forecastAt,1,mask,conditional);
                    saved.Forecasts.Add(key,d);
                }
                if(d is null)continue;
                if(d.LatestAvailableAt>=forecastAt)throw new InvalidOperationException("TRAJECTORY_GEOMETRY_FUTURE");
                decimal favorable=d.Quantile(p=>p.Favorable(side),.5m);
                if(favorable<=0m)return null;
                return target.Close+side*favorable*target.Range;
            }
            return null;
        }
    }
}
