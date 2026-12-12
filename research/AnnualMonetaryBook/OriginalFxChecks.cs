using Mxm.Core;
internal static partial class Program
{
    static void VerifyOriginalFxRoutes()
    {
        const long at=100000;
        var a=new NativeOriginalFxHop("EURJPY","EUR","JPY",at-10,150m,151m,true);
        var b=new NativeOriginalFxHop("USDJPY","USD","JPY",at-20,140m,141m,true);
        var hops=new[]{b,a};
        var route=NativeCurrentFxRoutes.ResolveOriginal("USD",at,hops);
        Check(route is not null&&route.Select(x=>x.Symbol).SequenceEqual(new[]{"USDJPY","EURJPY"}),"ORIGINAL_OFFICIAL_GRAPH_SHORTEST_ROUTE");
        var rate=NativeBrokerContractCosts.ComposeCausalQuoteToEur("USD",at,route!);
        Check(rate.CreditToEur==140m/151m&&rate.DebitToEur==141m/150m,"ORIGINAL_FX_DIRECTIONAL_BID_ASK");
        Check(NativeCurrentFxRoutes.Resolve("USD",at,hops) is null,"ORIGINAL_CANNOT_LEAK_INTO_CURRENT_DOMAIN");
        Check(NativeCurrentFxRoutes.ResolveOriginal("USD",at,new[]{a,b with{OriginalBrokerAuthenticated=false}}) is null,"MIXED_PROVENANCE_REFUSED");
        Check(NativeCurrentFxRoutes.ResolveOriginal("USD",at,new[]{a,b with{AtUtcMs=at+1}}) is null,"FUTURE_FX_REFUSED");
        Check(NativeCurrentFxRoutes.ResolveOriginal("USD",at,new[]{a,b with{AtUtcMs=at-30001}}) is null,"STALE_FX_REFUSED");
        Check(NativeCurrentFxRoutes.ResolveOriginal("USD",at,new[]{a,b,b with{Bid=139m}}) is null,"CONFLICTING_FX_REFUSED");
        Console.WriteLine("ORIGINAL_CURRENT_FX_GRAPH_PROVENANCE_TIME_CONFLICT_DIRECTION_PASS");
    }
}
