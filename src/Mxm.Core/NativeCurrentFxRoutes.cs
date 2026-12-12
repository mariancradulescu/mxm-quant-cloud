namespace Mxm.Core;

// Conditional current Algo evidence, not original-account historical authority.
// Never choose a favorable conversion rate retrospectively. The shortest
// usable path and its ordinal symbol ordering determine the route.
public static class NativeCurrentFxRoutes
{
    public const long MaximumAgeMs=30000L;

    public static NativeOriginalFxHop[]? Resolve(string asset,long at,IEnumerable<NativeOriginalFxHop> observed)
        =>ResolveDomain(asset,at,observed,false);
    public static NativeOriginalFxHop[]? ResolveOriginal(string asset,long at,IEnumerable<NativeOriginalFxHop> observed)
        =>ResolveDomain(asset,at,observed,true);
    static NativeOriginalFxHop[]? ResolveDomain(string asset,long at,IEnumerable<NativeOriginalFxHop> observed,bool original)
    {
        if(string.IsNullOrWhiteSpace(asset)||at<=0)throw new ArgumentException("NATIVE_CURRENT_ROUTE_INPUT");
        if(asset=="EUR")return Array.Empty<NativeOriginalFxHop>();
        var edges=observed.GroupBy(x=>x.Symbol,StringComparer.Ordinal).Select(g=>
        {
            var a=g.ToArray();long latest=a.Max(x=>x.AtUtcMs);
            // Do not conceal a future observation, contract mismatch or
            // latest-timestamp conflicting quotes behind an older valid row.
            if(a.Any(x=>x.AtUtcMs>at||x.BaseAsset!=a[0].BaseAsset||x.QuoteAsset!=a[0].QuoteAsset||x.OriginalBrokerAuthenticated!=original))return null;
            var t=a.Where(x=>x.AtUtcMs==latest).Distinct().ToArray();
            if(t.Length!=1)return null;
            var h=t[0];
            return h.AtUtcMs>0&&at-h.AtUtcMs<=MaximumAgeMs&&h.Bid>0&&h.Ask>=h.Bid&&
                !string.IsNullOrWhiteSpace(h.Symbol)&&!string.IsNullOrWhiteSpace(h.BaseAsset)&&
                !string.IsNullOrWhiteSpace(h.QuoteAsset)&&h.BaseAsset!=h.QuoteAsset?h:null;
        }).OfType<NativeOriginalFxHop>().OrderBy(x=>x.Symbol,StringComparer.Ordinal).ToArray();
        var queue=new Queue<(string Asset,NativeOriginalFxHop[] Route,HashSet<string> Seen)>();
        queue.Enqueue((asset,Array.Empty<NativeOriginalFxHop>(),new(StringComparer.Ordinal){asset}));
        while(queue.Count>0)
        {
            var x=queue.Dequeue();
            // The existing shared composition contract supports up to four
            // legs. This is its compatibility scope, not a financial universe ceiling.
            if(x.Route.Length>=4)continue;
            foreach(var h in edges)
            {
                string? next=h.BaseAsset==x.Asset?h.QuoteAsset:h.QuoteAsset==x.Asset?h.BaseAsset:null;
                if(next is null||x.Seen.Contains(next))continue;
                var route=x.Route.Append(h).ToArray();
                if(next=="EUR")
                {
                    try{if(original)NativeBrokerContractCosts.ComposeCausalQuoteToEur(asset,at,route);
                        else NativeBrokerContractCosts.ComposeCurrentAlgoQuoteToEur(asset,at,route);return route;}
                    catch(ArgumentException){continue;}
                    catch(OverflowException){continue;}
                    catch(DivideByZeroException){continue;}
                }
                var seen=new HashSet<string>(x.Seen,StringComparer.Ordinal){next};
                queue.Enqueue((next,route,seen));
            }
        }
        return null;
    }
}
