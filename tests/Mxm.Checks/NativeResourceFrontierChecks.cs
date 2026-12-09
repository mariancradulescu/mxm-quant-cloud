using Mxm.Core;

internal static class NativeResourceFrontierChecks
{
    sealed record Offer(string Symbol,decimal Net,decimal Margin,decimal Risk);
    // Native algorithm microbenchmark. Representative bounded offer arrays
    // are synthetic, not an assertion of historical candidate frequencies.
    internal static void Benchmark()
    {
        var reports=new List<object>();
        foreach(int symbols in new[]{7,25,61})
        foreach(int positive in new[]{0,1,3})
        {
            var rows=Enumerable.Range(0,symbols).SelectMany(i=>Enumerable.Range(0,3).Select(j=>
                new Offer("S"+i,i<positive?(i+1m)/(j+1m):-.1m,20m+j*3m,1m+j))).ToArray();
            bool Fits(Offer x,IReadOnlyList<Offer> prefix)=>prefix.Sum(v=>v.Margin)+x.Margin<=210m&&prefix.Sum(v=>v.Risk)+x.Risk<=12m;
            NativeResourceFrontier.ResourceChoice<Offer> Run(bool full)=>NativeResourceFrontier.Search(rows,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Fits,8,forceGeneral:full);
            var baseline=Run(true);var fast=Run(false);
            if(!baseline.Items.SequenceEqual(fast.Items)||baseline.ValueEur!=fast.ValueEur||baseline.MarginEur!=fast.MarginEur||
                baseline.RiskProxyEur!=fast.RiskProxyEur||baseline.ExploredStates!=fast.ExploredStates||
                !baseline.AlternativeWithoutSymbolEur.OrderBy(x=>x.Key).SequenceEqual(fast.AlternativeWithoutSymbolEur.OrderBy(x=>x.Key)))
                throw new InvalidDataException("RESOURCE_BENCHMARK_PARITY");
            int n=positive==3?400:10000;
            for(int i=0;i<100;i++){Run(true);Run(false);}
            var fullTimes=new List<double>();var fastTimes=new List<double>();var fullBytes=new List<long>();var fastBytes=new List<long>();
            void Measure(bool full)
            {
                long alloc=GC.GetAllocatedBytesForCurrentThread();
                var watch=System.Diagnostics.Stopwatch.StartNew();
                decimal checksum=0m;for(int i=0;i<n;i++)checksum+=Run(full).ValueEur;
                watch.Stop();long bytes=GC.GetAllocatedBytesForCurrentThread()-alloc;
                if(checksum!=baseline.ValueEur*n)throw new InvalidDataException("RESOURCE_BENCHMARK_CHECKSUM");
                (full?fullTimes:fastTimes).Add(watch.Elapsed.TotalMilliseconds);
                (full?fullBytes:fastBytes).Add(bytes);
            }
            for(int round=0;round<5;round++){Measure(round%2==0);Measure(round%2!=0);}
            double a=fullTimes.OrderBy(x=>x).ElementAt(2),b=fastTimes.OrderBy(x=>x).ElementAt(2);
            reports.Add(new{Symbols=symbols,Offers=rows.Length,PositiveSymbols=positive,Iterations=n,Width=8,
                BaselineMs=a,ShortcutMs=b,Speedup=a/b,BaselineAllocatedBytes=fullBytes.OrderBy(x=>x).ElementAt(2),
                ShortcutAllocatedBytes=fastBytes.OrderBy(x=>x).ElementAt(2),BaselineSamplesMs=fullTimes,ShortcutSamplesMs=fastTimes,
                ExploredStates=baseline.ExploredStates,ExactParity=true});
        }
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{Study="RESOURCE_FRONTIER_NATIVE_BENCHMARK_1",
            SyntheticOffers=true,ActualNativeSearch=true,CompleteFinanceGuardBenchmark=false,WholeReplayBenchmark=false,
            Orders=0,CloudActivated=false,Reports=reports}));
    }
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
        var exact=NativeResourceFrontier.Certify(offers,x=>x.Symbol,x=>x.Net,Feasible,chosen,1000);
        check(exact.Common.Exact&&exact.Common.LowerEur==10m&&exact.Exclusions["B"].ExactConditionalAdditiveMarginal&&
            exact.Exclusions["B"].MarginalLowerEur==2m&&exact.Exclusions["B"].MarginalUpperEur==2m,
            "finite independent sequence oracle certifies additive marginal only when search bounds coincide");
        var bounded=NativeResourceFrontier.Certify(offers,x=>x.Symbol,x=>x.Net,Feasible,chosen,0);
        check(bounded.Common.LowerEur==10m&&bounded.Common.UpperEur==18m&&bounded.Exclusions["B"].MarginalLowerEur<=2m&&
            bounded.Exclusions["B"].MarginalUpperEur>=2m&&!bounded.Exclusions["B"].ExactConditionalAdditiveMarginal,
            "zero oracle budget produces a conservative interval, not exact retained marginal");
        var trap=new[]{new Offer("A",10m,1m,1m),new Offer("B",2m,1m,1m),new Offer("C",9m,1m,1m)};
        bool Trap(Offer item,IReadOnlyList<Offer> prefix)=>item.Symbol!="C"||prefix.Any(x=>x.Symbol=="B");
        var narrow=NativeResourceFrontier.Search(trap,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Trap,1);
        var independent=NativeResourceFrontier.Certify(trap,x=>x.Symbol,x=>x.Net,Trap,narrow,100);
        check(independent.Common.Exact&&independent.Common.LowerEur==21m&&
            independent.Exclusions.Values.All(x=>x.ExactConditionalAdditiveMarginal&&!x.RealizablePortfolioValueCertified),
            "oracle explores order-dependent paths and cannot certify realized portfolio payoff");
        var first=new Offer("X",1m,1m,1m);var second=new Offer("Y",2m,1m,1m);var third=new Offer("Z",9m,1m,1m);
        bool Ordered(Offer item,IReadOnlyList<Offer> prefix)=>item.Symbol!="Z"||prefix.Select(x=>x.Symbol).SequenceEqual(new[]{"Y","X"});
        var ordered=NativeResourceFrontier.Search(new[]{first,second,third},x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Ordered,8);
        check(ordered.ValueEur==12m&&ordered.Items.Select(x=>x.Symbol).SequenceEqual(new[]{"Y","X","Z"}),
            "resource frontier retains distinct feasible sequence orderings");
        var duration=NativeResourceFrontier.Search(offers,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Feasible,8,
            capitalHours:x=>x.Margin*2m);
        check(duration.ValueEur==10m&&duration.Items.Select(x=>x.Symbol).OrderBy(x=>x).SequenceEqual(new[]{"B","C"}),
            "shared frontier causal occupancy lane retains feasible combined value");
        bool invalidHours=false;
        try{NativeResourceFrontier.Search(offers,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Feasible,8,capitalHours:_=>0m);}
        catch(ArgumentException){invalidHours=true;}
        check(invalidHours,"shared frontier cannot use unpriced capital time as a positive candidate");
        var wait=NativeResourceFrontier.Search(new[]{a,b},x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,(_,__)=>false,8);
        check(wait.Items.Length==0&&wait.ValueEur==0m,"no financeable set selects CASH instead of fabricating released capital");
        var tie=NativeResourceFrontier.Search(new[]{new Offer("T",2m,3m,2m),new Offer("T",2m,1m,1m)},x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,(_,__)=>true,8);
        check(tie.Items.Single().Margin==1m,"equal lower NET retains the smaller resource commitment");
        // Exhaust the small finite axes with same-symbol alternative sizes and
        // zero/negative offers. Compare all returned semantics, not just NET.
        foreach(int width in new[]{1,2,8})
        foreach(int v in Enumerable.Range(-1,4))
        foreach(int w in Enumerable.Range(-1,4))
        foreach(int limit in Enumerable.Range(0,4))
        {
            var rows=new[]{new Offer("S",v,1m,2m),new Offer("S",w,2m,1m),new Offer("OTHER",0m,1m,1m)};
            bool Fits(Offer x,IReadOnlyList<Offer> prefix)=>prefix.Count==0&&x.Margin<=limit;
            var fast=NativeResourceFrontier.Search(rows,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Fits,width);
            var full=NativeResourceFrontier.Search(rows,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Fits,width,forceGeneral:true);
            check(fast.Items.SequenceEqual(full.Items)&&fast.ValueEur==full.ValueEur&&fast.MarginEur==full.MarginEur&&
                fast.RiskProxyEur==full.RiskProxyEur&&fast.ExploredStates==full.ExploredStates&&
                fast.AlternativeWithoutSymbolEur.OrderBy(x=>x.Key).SequenceEqual(full.AlternativeWithoutSymbolEur.OrderBy(x=>x.Key)),
                "certified single-positive-symbol shortcut is exactly equivalent to full resource search");
        }
    }
}
