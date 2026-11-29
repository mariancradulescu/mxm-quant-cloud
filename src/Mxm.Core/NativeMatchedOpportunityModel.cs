namespace Mxm.Core;

// Conditional absolute distribution and matched competing-family contrast.
// All labels are isolated native monetary episodes, not shared-book trades.
// The fit is frozen at a causal boundary; no label from the decision clock.
internal sealed class NativeMatchedOpportunityModel
{
    const long Day=86_400_000L;
    sealed record Cell(string Family,int Side,string Scope,string State,int Session,int CostBand);
    sealed record Observation(NativeEurCalibrationOutcome Label,decimal Gross,decimal Net,decimal? PeerDelta);
    readonly Dictionary<Cell,NativeEurPayoff> cells;
    readonly long through;
    NativeMatchedOpportunityModel(long through,Dictionary<Cell,NativeEurPayoff> cells)
    {this.through=through;this.cells=cells;}
    static string? State(NativeEurDecisionContext c,int side)
    {
        var h=c.ClosedStates.SingleOrDefault(x=>x.Timeframe==NativeBarTimeframe.H1);
        var m=c.ClosedStates.SingleOrDefault(x=>x.Timeframe==NativeBarTimeframe.M15);
        var f=c.ClosedStates.SingleOrDefault(x=>x.Timeframe==NativeBarTimeframe.M5);
        if(h is null||m is null||f is null||c.CostRiskFraction<0m)return null;
        return FormattableString.Invariant($"{h.Direction*side}/{m.Direction*side}/{f.Direction*side}/{h.AboveRecentRange}");
    }
    static IEnumerable<Cell> Keys(string family,int side,NativeEurDecisionContext c)
    {
        if(State(c,side) is not string state)yield break;
        int session=c.UtcMinute/360,band=NativeCenteredLifecycle.CostBand(c.CostRiskFraction);
        yield return new(family,side,"SYMBOL:"+c.Symbol,state,session,band);
        yield return new(family,side,"SYMBOL:"+c.Symbol,state,-1,band);
        if(!string.IsNullOrWhiteSpace(c.AssetClass))
        {
            yield return new(family,side,"CLASS:"+c.AssetClass,state,session,band);
            yield return new(family,side,"CLASS:"+c.AssetClass,state,-1,band);
        }
    }
    internal static NativeMatchedOpportunityModel Fit(NativeEurCalibration calibration,int minEpisodes,int minDays,decimal penalty)
    {
        var eligible=calibration.Outcomes.Where(o=>o.Context is not null&&o.DecisionAt is long d&&d<o.ClosedAt&&
            o.ClosedAt<=o.AvailableAt&&o.AvailableAt<=calibration.ObservationThrough&&o.RiskEur>0m&&
            o.Side is -1 or 1).ToArray();
        // Compare simultaneously available alternative family outcomes at identical
        // symbol, decision and direction; do not treat repeated peers as independent.
        var peer=new Dictionary<string,decimal>(StringComparer.Ordinal);
        foreach(var g in eligible.GroupBy(o=>(o.Context!.Symbol,o.DecisionAt,o.Side)))
        {
            var byFamily=g.GroupBy(o=>o.Family).ToDictionary(x=>x.Key,x=>x.Average(o=>o.NetEur/o.RiskEur),StringComparer.Ordinal);
            if(byFamily.Count<2)continue;
            decimal sum=byFamily.Values.Sum();
            foreach(var o in g)peer.Add(o.PositionId,o.NetEur/o.RiskEur-(sum-byFamily[o.Family])/(byFamily.Count-1));
        }
        var groups=new Dictionary<Cell,List<Observation>>();
        foreach(var o in eligible)
        {
            var row=new Observation(o,o.GrossEur/o.RiskEur,o.NetEur/o.RiskEur,
                peer.TryGetValue(o.PositionId,out decimal p)?p:null);
            foreach(var key in Keys(o.Family,o.Side,o.Context!))
            {
                if(!groups.TryGetValue(key,out var values))groups.Add(key,values=new());
                values.Add(row);
            }
        }
        var fitted=new Dictionary<Cell,NativeEurPayoff>();
        foreach(var (key,rows) in groups)
        {
            if(rows.Count<minEpisodes||key.Scope.StartsWith("CLASS:",StringComparison.Ordinal)&&
                rows.Select(x=>x.Label.Context!.Symbol).Distinct().Take(2).Count()<2)continue;
            var days=rows.GroupBy(x=>x.Label.ClosedAt/Day).Select(g=>
            {
                var symbols=g.GroupBy(x=>x.Label.Context!.Symbol).Select(s=>(Gross:s.Average(x=>x.Gross),
                    Net:s.Average(x=>x.Net),Positive:s.Average(x=>x.Net>0m?1m:0m))).ToArray();
                return (Gross:symbols.Average(x=>x.Gross),Net:symbols.Average(x=>x.Net),Positive:symbols.Average(x=>x.Positive));
            }).ToArray();
            if(days.Length<minDays)continue;
            decimal Lower(decimal[] values)
            {
                decimal mean=values.Average();
                return mean-penalty*(decimal)Math.Sqrt(values.Sum(v=>Math.Pow((double)(v-mean),2))/(values.Length*(values.Length-1d)));
            }
            var paired=rows.Where(x=>x.PeerDelta.HasValue).GroupBy(x=>x.Label.ClosedAt/Day)
                .Select(g=>g.GroupBy(x=>x.Label.Context!.Symbol).Average(s=>s.Average(x=>x.PeerDelta!.Value))).ToArray();
            var gross=days.Select(x=>x.Gross).ToArray();var net=days.Select(x=>x.Net).ToArray();
            var ordered=rows.Select(x=>x.Net).OrderBy(x=>x).ToArray();
            fitted.Add(key,new(rows.Count,days.Length,gross.Average(),Lower(gross),net.Average(),Lower(net),
                days.Average(x=>x.Positive),ordered[0],ordered[^1])
                {Cohort="MATCHED_M5_M15_H1/"+(key.Scope.StartsWith("SYMBOL:")?"LOCAL":"CLASS")+
                    (key.Session<0?"/ALL_SESSIONS":"/SESSION"),LatestEligibleObservationAt=rows.Max(x=>x.Label.AvailableAt),
                    RelativeNetLowerR=paired.Length>=minDays?Lower(paired):null});
        }
        return new(calibration.ObservationThrough,fitted);
    }
    internal NativeEurPayoff? Estimate(string family,int side,NativeEurDecisionContext target,long at)
    {
        if(at<=through)return null;
        foreach(var key in Keys(family,side,target))
            if(cells.TryGetValue(key,out var estimate))return estimate; // fallback by support only
        return null;
    }
}
