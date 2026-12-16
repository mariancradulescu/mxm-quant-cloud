using Mxm.Core;
internal static partial class Program
{
    // Legal contract grid coverage is not an economic optimality certificate.
    // Preserve incumbent candidates; bisect largest uncovered legal intervals.
    static decimal[] RefineLegalVolumes(decimal minimum,decimal step,decimal maximum,
        IEnumerable<decimal> incumbent,int budget)
    {
        Check(minimum>0&&step>0&&maximum>=minimum&&(maximum-minimum)%step==0&&budget>=2,"MARGINAL_LEGAL_GRID");
        var indices=new SortedSet<decimal>(incumbent.Select(x=>(x-minimum)/step));
        decimal last=(maximum-minimum)/step;
        Check(indices.All(x=>x>=0&&x<=last&&x==decimal.Truncate(x)),"MARGINAL_INCUMBENT_GRID");
        indices.Add(0);indices.Add(last);
        while(indices.Count<budget)
        {
            var a=indices.ToArray();
            var gap=a.Zip(a.Skip(1),(lo,hi)=>(Lo:lo,Hi:hi)).OrderByDescending(x=>x.Hi-x.Lo).ThenBy(x=>x.Lo).FirstOrDefault();
            if(gap.Hi-gap.Lo<=1m)break;
            indices.Add(gap.Lo+decimal.Floor((gap.Hi-gap.Lo)/2m));
        }
        return indices.Select(i=>minimum+i*step).ToArray();
    }
    sealed record MarginalVolumeScenario(long[] Origins,long[] Days,decimal[] Weights,decimal[] Net,
        decimal[] Gross,decimal[] Hours,decimal Risk,decimal Margin);
    sealed record MarginalComparison(int Origins,int Days,decimal MeanNet,decimal LowerNet,decimal MeanGross,
        decimal MeanCosts,decimal LowerLogDifference,decimal IncrementalRisk,decimal IncrementalMargin,
        decimal IncrementalMarginHours,decimal CandidateDownside,decimal ComparatorDownside,bool Positive,bool CandidatePositiveAgainstWait);
    static MarginalComparison? PairedVolume(MarginalVolumeScenario high,MarginalVolumeScenario? low,decimal equity)
    {
        int n=high.Net.Length;
        if(n<24||high.Days.Distinct().Count()<5||high.Origins.Distinct().Count()!=n||equity<=0||
            high.Origins.Length!=n||high.Days.Length!=n||high.Weights.Length!=n||high.Gross.Length!=n||high.Hours.Length!=n||
            high.Weights.Any(x=>x<=0)||high.Hours.Any(x=>x<=0))return null;
        if(low is not null&&(!high.Origins.SequenceEqual(low.Origins)||!high.Days.SequenceEqual(low.Days)||
            !high.Weights.SequenceEqual(low.Weights)||!high.Hours.SequenceEqual(low.Hours)||low.Net.Length!=n||low.Gross.Length!=n))return null;
        decimal[] baseline=low?.Net??new decimal[n],gross0=low?.Gross??new decimal[n];
        if(high.Net.Any(x=>x<=-equity)||baseline.Any(x=>x<=-equity))return null;
        var diff=high.Net.Select((v,i)=>v-baseline[i]).ToArray();
        decimal[] logDiff=high.Net.Select((v,i)=>(decimal)(Math.Log((double)((equity+v)/equity))-
            Math.Log((double)((equity+baseline[i])/equity)))).ToArray();
        decimal WMean(decimal[] v)=>v.Select((x,i)=>x*high.Weights[i]).Sum()/high.Weights.Sum();
        var delta=NativeRobustEconomicUtility.Evaluate(diff,high.Weights,high.Days,1m+diff.Max(x=>Math.Abs(x)),true);
        // Use the monetary lower statistic on the already-paired log differences.
        // This is a research HAC estimate, not a certified confidence bound.
        var log=NativeRobustEconomicUtility.Evaluate(logDiff,high.Weights,high.Days,1m+logDiff.Max(x=>Math.Abs(x)),true);
        var candidate=NativeRobustEconomicUtility.Evaluate(high.Net,high.Weights,high.Days,equity,true);
        var comparator=NativeRobustEconomicUtility.Evaluate(baseline,high.Weights,high.Days,equity,true);
        decimal gross=WMean(high.Gross.Select((x,i)=>x-gross0[i]).ToArray());
        return new(n,high.Days.Distinct().Count(),delta.MeanEur,delta.LowerMeanEur,gross,gross-delta.MeanEur,
            log.LowerMeanEur,high.Risk-(low?.Risk??0m),high.Margin-(low?.Margin??0m),
            (high.Margin-(low?.Margin??0m))*WMean(high.Hours),candidate.DownsideEur,comparator.DownsideEur,
            delta.LowerMeanEur>0&&log.LowerMeanEur>0,candidate.LowerMeanEur>0&&double.IsFinite(candidate.LowerExpectedLog)&&candidate.LowerExpectedLog>0);
    }
    // Same exact issue-time origin, economic day and horizon only. Do not
    // manufacture dependence by independently sorting or pairing quantiles.
    sealed record CommonPortfolioMarginal(MarginalComparison Comparison,decimal ProposedMarginHours,decimal ComparatorMarginHours);
    static CommonPortfolioMarginal? PairedCommonPortfolio(JointAllocation[] proposed,JointAllocation baseline,decimal equity)
    {
        var all=proposed.Append(baseline).ToArray();
        if(all.Any(x=>x.Marginal is null||x.Offer.H!=baseline.Offer.H||
            (x.Offer.Cycles is null)!=(baseline.Offer.Cycles is null)))return null;
        var states=all.Select(x=>x.Marginal!).ToArray();
        if(states.Any(x=>x.Origins.Distinct().Count()!=x.Origins.Length))return null;
        var lookup=states.Select(x=>x.Origins.Select((origin,i)=>(origin,i)).ToDictionary(x=>x.origin,x=>x.i)).ToArray();
        var common=states[0].Origins.Where(o=>lookup.All(x=>x.ContainsKey(o))).OrderBy(x=>x).ToArray();
        if(common.Length<24)return null;
        var days=common.Select(o=>states[0].Days[lookup[0][o]]).ToArray();
        if(days.Distinct().Count()<5||common.Select((o,i)=>(o,i)).Any(x=>
            states.Select((s,j)=>s.Days[lookup[j][x.o]]).Any(d=>d!=days[x.i])))return null;
        var counts=days.GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count());
        // Equal economic day, then equal exact common origin. Marginal and
        // standalone scores are recomputed on this identical intersection.
        var weights=days.Select(d=>1m/counts.Count/counts[d]).ToArray();
        decimal[] Sum(bool gross)=>common.Select(o=>Enumerable.Range(0,proposed.Length)
            .Sum(j=>(gross?states[j].Gross:states[j].Net)[lookup[j][o]])).ToArray();
        decimal[] Base(bool gross)=>common.Select(o=>(gross?states[^1].Gross:states[^1].Net)[lookup[^1][o]]).ToArray();
        // Common log comparison only; occupancy summed separately from
        // individual scenario durations, not a falsely shared time path.
        var hours=common.Select(_=>1m).ToArray();
        var paired=PairedVolume(new(common,days,weights,Sum(false),Sum(true),hours,
            proposed.Sum(x=>x.RiskEur),proposed.Sum(x=>x.Marginal!.Margin)),
            new(common,days,weights,Base(false),Base(true),hours,baseline.RiskEur,states[^1].Margin),equity);
        if(paired is null)return null;
        decimal Hours(int j)=>common.Select((o,i)=>weights[i]*states[j].Hours[lookup[j][o]]*states[j].Margin).Sum()/weights.Sum();
        return new(paired,Enumerable.Range(0,proposed.Length).Sum(Hours),Hours(states.Length-1));
    }
    // Shadow only: a common roster-wide support, no pairwise changing
    // populations, no invented mixed-horizon terminal path or capital release.
    static object? ShadowCommonFrontier(IReadOnlyList<JointAllocation> roster,
        Func<JointAllocation,IReadOnlyList<JointAllocation>,bool> feasible,decimal equity)
    {
        if(roster.Count==0||roster.Any(x=>x.Marginal is null||x.Offer.H!=roster[0].Offer.H||
            (x.Offer.Cycles is null)!=(roster[0].Offer.Cycles is null)))return null;
        var states=roster.Select(x=>x.Marginal!).ToArray();
        if(states.Any(x=>x.Origins.Distinct().Count()!=x.Origins.Length))return null;
        var maps=states.Select(x=>x.Origins.Select((o,i)=>(o,i)).ToDictionary(x=>x.o,x=>x.i)).ToArray();
        var common=states[0].Origins.Where(o=>maps.All(x=>x.ContainsKey(o))).OrderBy(x=>x).ToArray();
        if(common.Length<24)return null;
        var days=common.Select(o=>states[0].Days[maps[0][o]]).ToArray();
        if(days.Distinct().Count()<5||common.Select((o,i)=>(o,i)).Any(x=>
            states.Select((s,j)=>s.Days[maps[j][x.o]]).Any(d=>d!=days[x.i])))return null;
        var counts=days.GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count());
        var weights=days.Select(d=>1m/counts.Count/counts[d]).ToArray();
        var indices=Enumerable.Range(0,roster.Count).ToArray();
        decimal? Score(IReadOnlyList<int> selected)
        {
            if(selected.Count==0)return 0m;
            var nets=common.Select(o=>selected.Sum(j=>states[j].Net[maps[j][o]])).ToArray();
            if(nets.Any(x=>x<=-equity))return null;
            return NativeRobustEconomicUtility.Evaluate(nets,weights,days,equity,true).LowerMeanEur;
        }
        var result=NativeResourceFrontier.SearchJoint(indices,i=>roster[i].Offer.Symbol,
            (i,prefix)=>feasible(roster[i],prefix.Select(j=>roster[j]).ToArray()),Score,128);
        return new{CommonOrigins=common.Length,CommonDays=counts.Count,Search=result,
            Roster=roster.Select(x=>new{x.Offer.Symbol,x.Offer.H,x.Offer.Side,x.Units,
                IndividualEconomicFeasible=x.LowerMeanEur>0m&&double.IsFinite(x.LowerLog)&&x.LowerLog>0d,
                x.LowerMeanEur,x.MarginHours}).ToArray(),
            ExactOnlyOnSampledRosterAndConditionalObjective=true,ManagementPathCertified=false,
            ActualSelectionChanged=false,CapitalReleasedEur=0m};
    }
    static void VerifyMarginalVolumeSearch()
    {
        var old=new[]{1000m,2000m,5000m,10000m,20000m};
        var exact=RefineLegalVolumes(1000m,1000m,20000m,old,64);
        Check(exact.SequenceEqual(Enumerable.Range(1,20).Select(x=>x*1000m)),"MARGINAL_SMALL_GRID_EXACT");
        var large=RefineLegalVolumes(1,1,1000,new[]{1m,1000m},64);
        Check(large.Length==64&&large[0]==1&&large[^1]==1000&&large.Distinct().Count()==64,"MARGINAL_LARGE_GRID_BOUNDED");
        var origins=Enumerable.Range(0,30).Select(i=>(long)i).ToArray();
        var days=origins.Select(i=>i/5).ToArray();var weights=origins.Select(_=>1m).ToArray();
        MarginalVolumeScenario Make(decimal n,decimal g)=>new(origins,days,weights,origins.Select(_=>n).ToArray(),
            origins.Select(_=>g).ToArray(),weights,2m,3m);
        var positive=PairedVolume(Make(3m,5m),Make(1m,2m),300m);
        Check(positive is {MeanNet:2m,MeanGross:3m,MeanCosts:1m,Positive:true},"MARGINAL_PAIRED_NET_GROSS_COST_IDENTITY");
        Check(PairedVolume(Make(1m,2m),Make(3m,5m),300m) is {Positive:false},"MARGINAL_NEGATIVE_INCREMENT_REFUSED");
        Check(PairedVolume(Make(3m,5m),Make(1m,2m) with{Origins=origins.Reverse().ToArray()},300m) is null,
            "MARGINAL_NO_FALSE_SCENARIO_ALIGNMENT");
        Check(PairedVolume(Make(3m,5m),null,300m) is {Positive:true,CandidatePositiveAgainstWait:true},"MARGINAL_WAIT_COMPARATOR");
        Check(PairedVolume(Make(-1m,2m),Make(-3m,1m),300m) is {Positive:true,CandidatePositiveAgainstWait:false},
            "MARGINAL_RELATIVE_IMPROVEMENT_NOT_ABSOLUTE_ADVANTAGE");
    }
}
