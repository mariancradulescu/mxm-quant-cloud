using Mxm.Core;

internal static class NativeResourceFrontierChecks
{
    sealed record Offer(string Symbol,decimal Net,decimal Margin,decimal Risk);
    internal static void Run(Action<bool,string> check)
    {
        NativeOpportunityObservationClockChecks.Run(check);
        NativeFundedAdmissionCalibrationChecks.Run(check);
        var a=new Offer("A",8m,8m,8m);
        var b=new Offer("B",5m,2m,2m);
        var c=new Offer("C",5m,2m,2m);
        var offers=new[]{a,b,c,new Offer("B",4m,2m,2m),new Offer("D",-1m,1m,1m)};
        bool Feasible(Offer item,IReadOnlyList<Offer> prefix)=>prefix.Sum(x=>x.Margin)+item.Margin<=8m&&
            prefix.Sum(x=>x.Risk)+item.Risk<=8m;
        var chosen=NativeResourceFrontier.Search(offers,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Feasible,3);
        check(chosen.ValueEur==10m&&chosen.Items.Select(x=>x.Symbol).OrderBy(x=>x).SequenceEqual(new[]{"B","C"}),
            "resource frontier preserves efficient prefixes and maximizes feasible lower monetary value");
        check(chosen.AlternativeWithoutSymbolEur["B"]==8m&&chosen.AlternativeWithoutSymbolEur["C"]==8m,
            "resource frontier compares an alternative without reusing the same symbol or inventing a fill");
        var first=new Offer("X",1m,1m,1m);var second=new Offer("Y",2m,1m,1m);var third=new Offer("Z",9m,1m,1m);
        bool Ordered(Offer item,IReadOnlyList<Offer> prefix)=>item.Symbol!="Z"||prefix.Select(x=>x.Symbol).SequenceEqual(new[]{"Y","X"});
        var ordered=NativeResourceFrontier.Search(new[]{first,second,third},x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Ordered,8);
        check(ordered.ValueEur==12m&&ordered.Items.Select(x=>x.Symbol).SequenceEqual(new[]{"Y","X","Z"}),
            "resource frontier retains distinct feasible sequence orderings");
        var wait=NativeResourceFrontier.Search(new[]{a,b},x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,(_,__)=>false,8);
        check(wait.Items.Length==0&&wait.ValueEur==0m,"no financeable set selects CASH instead of fabricating released capital");
        var tie=NativeResourceFrontier.Search(new[]{new Offer("T",2m,3m,2m),new Offer("T",2m,1m,1m)},x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,(_,__)=>true,8);
        check(tie.Items.Single().Margin==1m,"equal lower NET retains the smaller resource commitment");
    }
}
