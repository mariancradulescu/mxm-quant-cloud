namespace Mxm.Core;

// Transaction equity fields are nullable official observations, not proof of
// the entire interval, lifetime peak, or capital-adjusted drawdown.
public sealed record NativeObservedMoneyReport(string Status,bool ConditionalBalanceChainMatched,
    decimal? ConditionalOpeningBalanceEur,int TimestampGroups,int TransactionEquityObservations,
    decimal? ObservedPeakLowerBoundEur,decimal? CurrentUnadjustedDrawdownLowerBound,
    bool CompleteHistoryCertified=false,bool ContinuousDrawdownCertified=false,bool OrdersEnabled=false);

public static class NativeObservedMoneyChronology
{
    readonly record struct Edge(long At,decimal Delta,decimal After);
    public static NativeObservedMoneyReport Assess(NativeAcquiredRecovery acquired)
    {
        var s=acquired.Snapshot;
        if(s is null||!acquired.CurrentInventoryStable||!acquired.CurrentEquityIdentity||
            !acquired.CurrentFreeMarginIdentity||s.Currency!="EUR"||s.HistoricalSnapshotAt<=0||s.HistoricalSnapshotAt>s.At||
            acquired.CanonicalIdentitySha256!=NativeAutonomousRecovery.SnapshotIdentitySha256(s))
            return new("SOURCE_OR_CURRENT_IDENTITY_UNPROVEN",false,null,0,0,null,null);
        if(s.Cashflows.Any(x=>x.At<=0||x.At>s.HistoricalSnapshotAt)||
            s.Settlements.Any(x=>x.At<=0||x.At>s.HistoricalSnapshotAt))
            return new("HISTORY_CLOCK_CONTRADICTION",false,null,0,0,null,null);
        if(s.Cashflows.GroupBy(x=>x.Id,StringComparer.Ordinal).Any(g=>g.Count()!=1)||
            s.Settlements.GroupBy(x=>x.DealId,StringComparer.Ordinal).Any(g=>g.Count()!=1)||
            s.Cashflows.Any(x=>string.IsNullOrWhiteSpace(x.Id)||
                x.ReportedMinimumEquityEur is decimal lo&&x.ReportedMaximumEquityEur is decimal hi&&lo>hi))
            return new("HISTORY_IDENTITY_OR_EXTREMA_CONTRADICTION",false,null,0,0,null,null);
        // Keep credit/debit histories distinct from any assertion of initial EUR300.
        // Closing net is a conditional delta hypothesis: opening commission or
        // separately posted transactions can invalidate it. Never fill gaps.
        var edges=s.Cashflows.Select(x=>new Edge(x.At,x.AmountEur,x.BalanceAfterEur))
            .Concat(s.Settlements.Select(x=>new Edge(x.At,x.NetEur,x.BalanceAfterEur)))
            .GroupBy(x=>x.At).OrderByDescending(x=>x.Key).ToArray();
        decimal end=s.BalanceEur;bool chain=edges.Length>0;
        foreach(var g in edges)
        {
            decimal start=end-g.Sum(x=>x.Delta);
            // Equal-clock rows have no demonstrated order. Check existence of
            // a complete directed trail, not arbitrary ID ordering.
            if(!Trail(g.ToArray(),start,end)){chain=false;break;}
            end=start;
        }
        var values=s.Cashflows.SelectMany(x=>new decimal?[]{x.EquityAfterEur,x.ReportedMaximumEquityEur})
            .Where(x=>x.HasValue).Select(x=>x!.Value).ToArray();
        int n=s.Cashflows.Count(x=>x.EquityAfterEur.HasValue||x.ReportedMinimumEquityEur.HasValue||x.ReportedMaximumEquityEur.HasValue);
        // No assumption about which interval the reported extrema span.
        // No synthetic maximum from balances. No capital-flow adjustment.
        decimal peak=values.Append(s.EquityEur).Max();
        // For negative current equity the ratio decreases as the unknown true
        // positive peak increases. Only 100% is a universally valid lower bound.
        decimal? dd=peak>0m?(s.EquityEur<0m?1m:(peak-s.EquityEur)/peak):null;
        return new(chain?"OBSERVED_CONDITIONAL_BALANCE_CHAIN_MATCHED":"OBSERVED_BALANCE_CHAIN_UNPROVEN",
            chain,chain?end:null,edges.Length,n,peak,dd);
    }
    static bool Trail(Edge[] edges,decimal start,decimal end)
    {
        var degree=new Dictionary<decimal,int>();
        var graph=new Dictionary<decimal,List<decimal>>();
        void Link(decimal a,decimal b)
        {
            if(!graph.TryGetValue(a,out var row))graph[a]=row=new();
            row.Add(b);
        }
        foreach(var e in edges)
        {
            var a=e.After-e.Delta;var b=e.After;
            degree[a]=degree.GetValueOrDefault(a)+1;
            degree[b]=degree.GetValueOrDefault(b)-1;
            Link(a,b);Link(b,a);
        }
        if(!graph.ContainsKey(start)||!graph.ContainsKey(end))return false;
        foreach(var kv in degree)
            if(kv.Value!=(kv.Key==start?1:0)-(kv.Key==end?1:0))return false;
        var seen=new HashSet<decimal>();var todo=new Stack<decimal>();todo.Push(start);
        while(todo.Count>0)
        {
            var node=todo.Pop();if(!seen.Add(node))continue;
            foreach(var next in graph[node])todo.Push(next);
        }
        return seen.Count==graph.Count;
    }
}
