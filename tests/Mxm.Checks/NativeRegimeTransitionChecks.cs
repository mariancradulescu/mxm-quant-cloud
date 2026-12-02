using Mxm.Core;

internal static class NativeRegimeTransitionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var bars=Enumerable.Range(0,6).Select(i=>new NativeClosedMarketBar(i*1000,(i+1)*1000,
            100m,101m,99m,100m,10)).ToArray();
        bars[^1]=bars[^1] with {High=103m,Close=102m};
        check(NativeRegimeTransition.Shape(bars,6001,1)?.Shape==1&&
            NativeRegimeTransition.Shape(bars,6001,-1)?.Shape==-1,"regime breakout uses offer direction and excludes its own range");
        check(NativeRegimeTransition.Shape(bars,6000,1) is null&&
            NativeRegimeTransition.Shape(bars.Select((b,i)=>i==2?b with {OpenAt=b.OpenAt+1}:b).ToArray(),6001,1) is null,
            "regime state rejects forming or discontinuous context");
        var state=new NativeRegimeTransitionState(1,3,1,null);
        var context=new NativeEurDecisionContext("A","FX",0,new[]{new NativeEurBarState(NativeBarTimeframe.H1,1,true)},0m,.1m,true)
            {RegimeTransition=state};
        NativeEurCalibrationOutcome Outcome(int day,decimal gross,NativeRegimeTransitionState shape,long? available=null)
            =>new("EP"+day+"/"+gross,"FAMILY",1,day*86_400_000L,available??day*86_400_000L,gross,gross-.1m,1m)
                {Context=context with {RegimeTransition=shape}};
        var losses=Enumerable.Range(1,3).Select(day=>Outcome(day,-1m,state)).ToArray();
        var other=Enumerable.Range(1,8).Select(day=>Outcome(day,10m,state with {Slow=2}));
        var estimate=NativeRegimeTransition.Estimate(losses.Concat(other),"FAMILY",1,context,10*86_400_000L,3,3,0m);
        check(estimate is {GrossMeanEur:<0m}&&estimate.Cohort!.EndsWith("REGIME_TRANSITION_LEVEL:0"),
            "supported adverse transition never falls back to profitable broader history");
        var future=losses.Select(x=>x with {AvailableAt=10*86_400_000L});
        check(NativeRegimeTransition.Estimate(future,"FAMILY",1,context,10*86_400_000L,3,3,0m) is null,
            "regime labels require settlement strictly before the decision");
        var items=new[]{(Symbol:"A",Net:3m),(Symbol:"B",Net:2m),(Symbol:"C",Net:1.9m)};
        decimal Utility(IReadOnlyList<(string Symbol,decimal Net)> x)=>
            x.Sum(a=>a.Net/(1m+x.Count(b=>b.Symbol!=a.Symbol&&new[]{a.Symbol,b.Symbol}.All(s=>s is "A" or "B"))));
        var selected=NativeEurMonetaryAllocation.Search(items,x=>x.Symbol,x=>x.Net,(_,previous)=>previous.Count<2,8,Utility);
        var reversed=NativeEurMonetaryAllocation.Search(items.Reverse().ToArray(),x=>x.Symbol,x=>x.Net,(_,previous)=>previous.Count<2,8,Utility);
        check(selected.Items.Select(x=>x.Symbol).ToHashSet().SetEquals(new[]{"A","C"})&&
            selected.ValueEur==reversed.ValueEur,"marginal utility favors distinct opportunity under actual capacity and is order invariant");
        var original=NativeEurMonetaryAllocation.Search(items,x=>x.Symbol,x=>x.Net,(_,previous)=>previous.Count<2,8);
        check(original.Items.Select(x=>x.Symbol).ToHashSet().SetEquals(new[]{"A","B"})&&original.ValueEur==5m,
            "legacy additive monetary search remains unchanged by default");
        var duplicate=NativeEurMonetaryAllocation.Search(new[]{items[0],items[0]},x=>x.Symbol,x=>x.Net,(_,_)=>true,8,Utility);
        check(duplicate.Items.Length==1,"marginal search cannot finance the same symbol twice");
    }
}
