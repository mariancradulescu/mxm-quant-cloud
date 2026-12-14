namespace Mxm.Core;

public sealed record NativeMultiHorizonSurfaceReceipt(NativeOpportunitySurfaceReceipt Near,
    NativeOpportunitySurfaceReceipt? FarGrossOnly,decimal? FarGrossMeanEur,decimal? FarGrossLowerEur,
    decimal? FarFundingCeilingEur,decimal? FarNetAfterCeilingEur,decimal? FarNetLowerAfterCeilingEur,
    decimal AllocationUtilityEur,string Status);
public sealed record NativeProductivityEpisode(string Id,string Family,int Side,long OpenAt,long CloseAt,long AvailableAt,
    decimal GrossEur,decimal NetEur,decimal InitialRiskEur,decimal InitialMarginEur,decimal ProjectedRewardEur);
public sealed record NativeProductivityCell(string Family,int Side,int Episodes,int Days,long LatestAvailableAt,
    decimal GrossEur,decimal NetEur,decimal CostEur,decimal InitialRiskHourProxy,decimal InitialMarginHourProxy,
    decimal GrossCaptureRatio,decimal RecentNetPerMarginHour,decimal ReferenceNetPerMarginHour,
    decimal RelativeAllocationFactor);
public static class NativeEconomicProductivityFeedback
{
    const long Day=86_400_000L;
    // Whole-episode conditional modeled receipts, not horizon proxy errors.
    // Only completely reconciled funded executions are eligible. Initial
    // reserved resources * holding duration are proxies, not true integrals.
    public static NativeProductivityEpisode[] Reconstruct(IEnumerable<Ucp1Episode> trips,IEnumerable<Ucp1ReconciledEpisode> settled,long at)
    {
        var complete=settled.Where(x=>x.AvailableAt<at&&x.Evidence.ConditionalNetKnown&&x.Evidence.ConditionalGrossKnown)
            .ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        return trips.Where(t=>!t.CrossedUnknownHistory&&t.EconomicEntry is {ReservedRiskEur:>0m,ReservedMarginEur:>0m,ProjectedRewardEur:>0m}&&
            t.OpenAt<t.CloseAt&&complete.ContainsKey(t.PositionId)).Select(t=>{
                var s=complete[t.PositionId];var a=t.EconomicEntry!;
                return new NativeProductivityEpisode(t.PositionId,t.Family,t.Side,t.OpenAt,t.CloseAt,s.AvailableAt,
                    s.Evidence.ClosedGrossEur!.Value,s.Evidence.ClosedNetEur!.Value,a.ReservedRiskEur,a.ReservedMarginEur,a.ProjectedRewardEur);
            }).ToArray();
    }
    public static NativeProductivityCell[] Estimate(IEnumerable<NativeProductivityEpisode> history,long at)
    {
        var rows=history.Where(x=>x.AvailableAt<at).ToArray();
        if(rows.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=rows.Length||
            rows.Any(x=>x.Side is not (-1 or 1)||x.OpenAt>=x.CloseAt||x.CloseAt>x.AvailableAt||
                x.InitialRiskEur<=0m||x.InitialMarginEur<=0m||x.ProjectedRewardEur<=0m))
            throw new ArgumentException("PRODUCTIVITY_MATURED_IDENTITY");
        decimal Hours(NativeProductivityEpisode x)=>(x.CloseAt-x.OpenAt)/3_600_000m;
        decimal Margin(NativeProductivityEpisode x)=>x.InitialMarginEur*Hours(x);
        decimal Risk(NativeProductivityEpisode x)=>x.InitialRiskEur*Hours(x);
        decimal Weight(long day)=>(decimal)Math.Pow(.5,Math.Max(0L,at/Day-day)/7d);
        // Equalize each maturation day, then recency-weight it. 7-day half
        // life and 3 prior day units are fixed exposed research choices.
        decimal Rate(NativeProductivityEpisode[] a)
        {
            var days=a.GroupBy(x=>x.AvailableAt/Day).Select(g=>(Day:g.Key,R:g.Sum(x=>x.NetEur)/g.Sum(Margin))).ToArray();
            if(days.Length==0)return 0m;
            // Relative weights preserve the rate; absolute mass below still shrinks stale allocation.
            long newest=days.Max(d=>d.Day);
            var scaled=days.Select(d=>(W:(decimal)Math.Pow(.5,(newest-d.Day)/7d),d.R)).ToArray();
            return scaled.Sum(d=>d.W*d.R)/scaled.Sum(d=>d.W);
        }
        decimal reference=Rate(rows);
        return rows.GroupBy(x=>(x.Family,x.Side)).OrderBy(g=>g.Key.Family,StringComparer.Ordinal).ThenBy(g=>g.Key.Side).Select(g=>{
            var a=g.ToArray();var days=a.Select(x=>x.AvailableAt/Day).Distinct().ToArray();
            decimal recent=Rate(a),mass=days.Sum(Weight),den=Math.Abs(recent)+Math.Abs(reference);
            decimal factor=1m+(den==0m?0m:mass/(mass+3m)*(recent-reference)/den);
            return new NativeProductivityCell(g.Key.Family,g.Key.Side,a.Length,days.Length,a.Max(x=>x.AvailableAt),
                a.Sum(x=>x.GrossEur),a.Sum(x=>x.NetEur),a.Sum(x=>x.GrossEur-x.NetEur),
                a.Sum(Risk),a.Sum(Margin),a.Sum(x=>x.GrossEur)/a.Sum(x=>x.ProjectedRewardEur),recent,reference,factor);
        }).ToArray();
    }
}
