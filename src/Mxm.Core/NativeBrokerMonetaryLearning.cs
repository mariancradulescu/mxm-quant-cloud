namespace Mxm.Core;
public sealed record NativeBrokerMonetaryEpisode(string PositionId,string Symbol,string Family,int Side,
    long OpenedAt,long ClosedAt,decimal OpeningUnits,decimal GrossEur,decimal CommissionsEur,
    decimal SwapEur,decimal NetEur)
{
    // Upper witness of availability, not first publication time.
    public long? ObservedAvailableBy {get;init;}
}
public sealed record NativeBrokerMonetaryCell(string Symbol,string Family,int Side,int Episodes,
    decimal GrossEur,decimal NetEur,decimal MeanNetEurPerOpeningUnit,decimal? Recent28DayMeanNetEurPerOpeningUnit);
public sealed record NativeBrokerMonetaryStatistics(NativeBrokerMonetaryEpisode[] MatchedEpisodes,
    NativeBrokerMonetaryCell[] Cells,string[] UnattributedPositionIds,
    string Scope="RETURNED_NATIVE_FULLY_VOLUME_MATCHED_IDENTIFIED_EPISODES_ONLY",
    bool LifetimeHistoryComplete=false,bool OriginalAdaptiveStateRestored=false,bool ForecastCertified=false);

// A new deterministic sufficient-statistic definition over witnessed native
// executions and their native settlements. No R, initial risk, hypothetical
// outcome, missed opportunity or monetary counterfactual is fabricated.
public static class NativeBrokerMonetaryLearning
{
    static string? Family(string text)
    {
        const string prefix="MXM1;family=";
        if(!text.StartsWith(prefix,StringComparison.Ordinal))return null;
        string family=text[prefix.Length..];
        return NativeEconomicMechanisms.All.Contains(family,StringComparer.Ordinal)&&family!=NativeEconomicMechanisms.Scored
            ?family:null;
    }
    public static NativeBrokerMonetaryStatistics Rebuild(NativeRecoverySnapshot s)
    {
        var episodes=new List<NativeBrokerMonetaryEpisode>();var unknown=new List<string>();
        if(s.HistoricalSnapshotAt<0||s.HistoricalSnapshotAt>s.At)
            return new(Array.Empty<NativeBrokerMonetaryEpisode>(),Array.Empty<NativeBrokerMonetaryCell>(),
                s.Settlements.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                "HISTORICAL_SNAPSHOT_CLOCK_CONTRADICTION");
        long? observedBy=s.HistoricalSnapshotAt>0?s.HistoricalSnapshotAt:null;
        var byPosition=s.Deals.GroupBy(x=>x.PositionId,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
        var byOrder=s.Orders.GroupBy(x=>x.Id,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
        var factsByOrder=s.Deals.GroupBy(x=>x.OrderId,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
        var filledByOrder=factsByOrder.ToDictionary(g=>g.Key,g=>g.Value.Where(NativeRecoveryDealExecution.Executed).Sum(x=>x.Units),StringComparer.Ordinal);
        var held=s.Positions.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
        foreach(var group in s.Settlements.GroupBy(x=>x.PositionId,StringComparer.Ordinal).OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            var settlements=group.ToArray();var linkedFacts=byPosition.GetValueOrDefault(group.Key)??Array.Empty<NativeRecoveryDeal>();
            var facts=linkedFacts.Where(NativeRecoveryDealExecution.Executed).ToArray();
            var opened=facts.Where(x=>x.Impact=="Opening").ToArray();
            var closed=facts.Where(x=>x.Impact=="Closing").ToArray();
            var families=opened.Select(x=>Family(x.Comment)).Distinct().ToArray();
            bool linked=!linkedFacts.Any(NativeRecoveryDealExecution.Contradictory)&&settlements.Select(x=>x.DealId).Distinct().Count()==settlements.Length&&
                facts.Select(x=>x.Id).Distinct().Count()==facts.Length&&
                !held.Contains(group.Key)&&opened.Length>0&&closed.Length>0&&facts.Length==opened.Length+closed.Length&&
                facts.All(x=>x.Units>0&&x.Price is >0&&x.At>0&&x.At<s.At&&
                    (!observedBy.HasValue||x.At<=observedBy.Value)&&(x.Side is -1 or 1))&&
                facts.Select(x=>x.Symbol).Distinct().Count()==1&&opened.Select(x=>x.Side).Distinct().Count()==1&&
                closed.All(x=>x.Side==-opened[0].Side)&&opened.Sum(x=>x.Units)==closed.Sum(x=>x.Units)&&
                NativeRecoveryDealExecution.VolumePath(facts,requireContinuous:true)==0m&&families.Length==1&&families[0] is not null&&
                opened.All(x=>x.Label.StartsWith("MXM/",StringComparison.Ordinal))&&
                settlements.Length==closed.Length&&settlements.All(x=>closed.Any(d=>d.Id==x.DealId&&d.At==x.At)&&
                    Math.Abs(x.GrossEur+x.CommissionsEur+x.SwapEur-x.NetEur)<=.00000001m)&&
                facts.All(d=>byOrder.TryGetValue(d.OrderId,out var orders)&&orders.Length==1&&
                    orders[0] is { } o&&o.Symbol==d.Symbol&&o.PositionId==d.PositionId&&
                    o.Side==d.Side&&o.SubmittedAt>0&&o.SubmittedAt<=d.At&&
                    o.Filled is decimal fill&&fill>0&&fill<=o.Requested&&filledByOrder.GetValueOrDefault(o.Id)==fill&&
                    factsByOrder[o.Id].All(x=>!NativeRecoveryDealExecution.Contradictory(x)&&
                        (!NativeRecoveryDealExecution.Executed(x)||x.Symbol==o.Symbol&&x.PositionId==o.PositionId&&
                         x.Side==o.Side&&x.At>=o.SubmittedAt&&x.At<s.At)));
            if(!linked){unknown.Add(group.Key);continue;}
            episodes.Add(new(group.Key,opened[0].Symbol,families[0]!,opened[0].Side,opened.Min(x=>x.At),
                closed.Max(x=>x.At),opened.Sum(x=>x.Units),settlements.Sum(x=>x.GrossEur),
                settlements.Sum(x=>x.CommissionsEur),settlements.Sum(x=>x.SwapEur),settlements.Sum(x=>x.NetEur))
                {ObservedAvailableBy=observedBy});
        }
        var cells=episodes.GroupBy(x=>(x.Symbol,x.Family,x.Side)).OrderBy(x=>x.Key.Symbol,StringComparer.Ordinal)
            .ThenBy(x=>x.Key.Family,StringComparer.Ordinal).ThenBy(x=>x.Key.Side).Select(g=>
            {
                var recent=g.Where(x=>x.ClosedAt>=s.At-28*86400000L).ToArray();
                return new NativeBrokerMonetaryCell(g.Key.Symbol,g.Key.Family,g.Key.Side,g.Count(),g.Sum(x=>x.GrossEur),
                    g.Sum(x=>x.NetEur),g.Average(x=>x.NetEur/x.OpeningUnits),
                    recent.Length==0?(decimal?)null:recent.Average(x=>x.NetEur/x.OpeningUnits));
            }).ToArray();
        return new(episodes.OrderBy(x=>x.ClosedAt).ThenBy(x=>x.PositionId,StringComparer.Ordinal).ToArray(),cells,unknown.ToArray());
    }
}
