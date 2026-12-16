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
    static object ShadowCommonFrontier(IReadOnlyList<JointAllocation> roster,
        Func<JointAllocation,IReadOnlyList<JointAllocation>,bool> feasible,decimal equity)
    {
        if(roster.Count==0||roster.Any(x=>x.Marginal is null||x.Offer.H!=roster[0].Offer.H||
            (x.Offer.Cycles is null)!=(roster[0].Offer.Cycles is null)))
            return new{Status="MISSING_OR_INCOMPATIBLE_ROSTER",ActualSelectionChanged=false};
        // Only this static symmetric resource predicate permits canonical combinations.
        // Sequential execution and management retain their order.
        roster=roster.OrderBy(x=>x.Offer.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Offer.Side)
            .ThenBy(x=>x.Units).ThenBy(x=>x.Offer.Stop).ThenBy(x=>x.Offer.Target)
            .ThenBy(x=>x.Offer.ForecastOrigin).ToArray();
        var states=roster.Select(x=>x.Marginal!).ToArray();
        if(states.Any(x=>x.Origins.Distinct().Count()!=x.Origins.Length||
            x.Origins.Length!=x.Net.Length||x.Origins.Length!=x.Days.Length))
            return new{Status="UNKNOWN_SCENARIO_IDENTITY",ActualSelectionChanged=false};
        var maps=states.Select(x=>x.Origins.Select((o,i)=>(o,i)).ToDictionary(x=>x.o,x=>x.i)).ToArray();
        var common=states[0].Origins.Where(o=>maps.All(x=>x.ContainsKey(o))).OrderBy(x=>x).ToArray();
        var days=common.Select(o=>states[0].Days[maps[0][o]]).ToArray();
        var coverage=new{Roster=roster.Count,UnionOrigins=states.SelectMany(x=>x.Origins).Distinct().Count(),
            MinimumIndividualOrigins=states.Min(x=>x.Origins.Length),MaximumIndividualOrigins=states.Max(x=>x.Origins.Length),
            CommonOrigins=common.Length,CommonDays=days.Distinct().Count(),
            Individual=states.Select((x,i)=>new{Index=i,Origins=x.Origins.Length,Days=x.Days.Distinct().Count(),
                RemovedOrigins=x.Origins.Length-common.Length}).ToArray()};
        if(common.Length<24||days.Distinct().Count()<5||common.Select((o,i)=>(o,i)).Any(x=>
            states.Select((s,j)=>s.Days[maps[j][x.o]]).Any(d=>d!=days[x.i])))
            return new{Status="INSUFFICIENT_OR_INCONSISTENT_COMMON_SUPPORT",Coverage=coverage,ActualSelectionChanged=false};
        var counts=days.GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count());
        var weights=days.Select(d=>1m/counts.Count/counts[d]).ToArray();
        var indices=Enumerable.Range(0,roster.Count).ToArray();
        var cache=new Dictionary<string,(decimal[] Nets,NativeEconomicUtility Utility)>(StringComparer.Ordinal);
        (decimal[] Nets,NativeEconomicUtility Utility) Metrics(IReadOnlyList<int> selected)
        {
            string key=string.Join(",",selected);
            if(cache.TryGetValue(key,out var old))return old;
            var nets=common.Select(o=>selected.Sum(j=>states[j].Net[maps[j][o]])).ToArray();
            var value=(nets,NativeRobustEconomicUtility.Evaluate(nets,weights,days,equity,true));
            cache.Add(key,value);return value;
        }
        decimal? Score(IReadOnlyList<int> selected)=>Metrics(selected).Utility.LowerMeanEur;
        bool Positive(IReadOnlyList<int> selected)
        {
            var u=Metrics(selected).Utility;
            return selected.Count==0||u.LowerMeanEur>0m&&double.IsFinite(u.LowerExpectedLog)&&u.LowerExpectedLog>0d;
        }
        bool FitsIndex(int i,IReadOnlyList<int> prefix)=>feasible(roster[i],prefix.Select(j=>roster[j]).ToArray());
        var netOnly=NativeResourceFrontier.SearchJoint(indices,i=>roster[i].Offer.Symbol,FitsIndex,Score,128,permutationInvariant:true);
        var dual=NativeResourceFrontier.SearchJoint(indices,i=>roster[i].Offer.Symbol,FitsIndex,Score,128,
            permutationInvariant:true,witnessAllowed:Positive);
        decimal? LogScore(IReadOnlyList<int> selected)
        {
            var u=Metrics(selected).Utility;
            return double.IsFinite(u.LowerExpectedLog)?(decimal)u.LowerExpectedLog:null;
        }
        var logOptimal=NativeResourceFrontier.SearchJoint(indices,i=>roster[i].Offer.Symbol,FitsIndex,LogScore,128,
            permutationInvariant:true,witnessAllowed:Positive);
        object Describe(IReadOnlyList<int> selected)
        {
            var u=Metrics(selected).Utility;
            return new{Indices=selected.ToArray(),u.MeanEur,u.LowerMeanEur,u.DownsideEur,u.PositiveProbability,
                LowerExpectedLog=double.IsFinite(u.LowerExpectedLog)?(double?)u.LowerExpectedLog:null,
                PositiveAgainstWait=selected.Count>0&&Positive(selected)};
        }
        var bestSingle=indices.Where(i=>FitsIndex(i,Array.Empty<int>())&&Positive(new[]{i}))
            .OrderByDescending(i=>Metrics(new[]{i}).Utility.LowerMeanEur).ThenBy(i=>i).Select(i=>new[]{i})
            .FirstOrDefault()??Array.Empty<int>();
        object? paired=null;
        if(dual.Indices is {} chosen)
        {
            var n=Metrics(chosen).Nets;var baseline=Metrics(bestSingle).Nets;
            if(n.All(x=>x>-equity)&&baseline.All(x=>x>-equity))
            {
                var differences=n.Select((x,i)=>x-baseline[i]).ToArray();
                var logs=n.Select((x,i)=>(decimal)(Math.Log((double)((equity+x)/equity))-
                    Math.Log((double)((equity+baseline[i])/equity)))).ToArray();
                var du=NativeRobustEconomicUtility.Evaluate(differences,weights,days,1m+differences.Max(x=>Math.Abs(x)),true);
                var lu=NativeRobustEconomicUtility.Evaluate(logs,weights,days,1m+logs.Max(x=>Math.Abs(x)),true);
                paired=new{Baseline=Describe(bestSingle),Candidate=Describe(chosen),PairedLowerNetEur=du.LowerMeanEur,
                    PairedLowerLog=lu.LowerMeanEur,PairedMeanNetEur=du.MeanEur,
                    DifferenceOfLowerNetEur=Metrics(chosen).Utility.LowerMeanEur-Metrics(bestSingle).Utility.LowerMeanEur,
                    PairedBothPositive=du.LowerMeanEur>0m&&lu.LowerMeanEur>0m};
            }
        }
        // Compare forced and excluded witnesses on the identical frozen scenario population.
        // A paired statistic of two witnesses is not a bound on the unknown optimum.
        object? PairWitness(int[]? with,int[]? without)
        {
            if(with is null||without is null)return null;
            var a=Metrics(with).Nets;var b=Metrics(without).Nets;
            if(a.Any(x=>x<=-equity)||b.Any(x=>x<=-equity))return null;
            var d=a.Select((x,i)=>x-b[i]).ToArray();
            var l=a.Select((x,i)=>(decimal)(Math.Log((double)((equity+x)/equity))-
                Math.Log((double)((equity+b[i])/equity)))).ToArray();
            var du=NativeRobustEconomicUtility.Evaluate(d,weights,days,1m+d.Max(x=>Math.Abs(x)),true);
            var lu=NativeRobustEconomicUtility.Evaluate(l,weights,days,1m+l.Max(x=>Math.Abs(x)),true);
            return new{With=Describe(with),Without=Describe(without),PairedLowerNetEur=du.LowerMeanEur,
                PairedLowerLog=lu.LowerMeanEur,PairedMeanNetEur=du.MeanEur};
        }
        return new{Status="CONDITIONAL_COMMON_SUPPORT",Coverage=coverage,NetOnly=netOnly,Dual=dual,LogOptimal=logOptimal,
            NetOnlyDiagnostic=true,LogOptimalWitness=logOptimal.Indices is {} lw?Describe(lw):null,
            DualMarginalWitnesses=dual.Marginals.Select(x=>new{x.CandidateIndex,x.ExactDifference,
                Pair=PairWitness(x.WithIndices,x.WithoutIndices),ConditionalOptimaCertified=dual.ObjectiveComplete&&x.ExactDifference.HasValue}).ToArray(),
            LogMarginalWitnesses=logOptimal.Marginals.Select(x=>new{x.CandidateIndex,x.ExactDifference,
                Pair=PairWitness(x.WithIndices,x.WithoutIndices),ConditionalOptimaCertified=logOptimal.ObjectiveComplete&&x.ExactDifference.HasValue}).ToArray(),
            NetWitness=netOnly.Indices is {} nw?Describe(nw):null,DualWitness=dual.Indices is {} dw?Describe(dw):null,
            PairedAgainstBestSingleOrWait=paired,
            Roster=roster.Select(x=>new{x.Offer.Symbol,x.Offer.H,x.Offer.Side,x.Units,x.Offer.Stop,x.Offer.Target,x.Offer.ForecastOrigin,
                IndividualEconomicFeasible=x.LowerMeanEur>0m&&double.IsFinite(x.LowerLog)&&x.LowerLog>0d,
                x.LowerMeanEur,x.MarginHours}).ToArray(),
            ExactOnlyOnSampledRosterAndConditionalObjective=true,ManagementPathCertified=false,
            ValidTruncatedObjectiveUpperBoundGenerated=false,ActualSelectionChanged=false,CapitalReleasedEur=0m};
    }
    static void VerifyMarginalVolumeSearch()
    {
        var choices=new[]{0,1,2};
        var witness=NativeResourceFrontier.SearchJoint(choices,i=>i.ToString(),(i,p)=>p.Count<2,
            p=>p.Sum(i=>i+1),32,permutationInvariant:true);
        var first=witness.Marginals[0];
        Check(witness.ObjectiveComplete&&first.ExactDifference==-1m&&first.WithIndices is {Length:2} wi&&
            wi.SequenceEqual(new[]{0,2})&&first.WithoutIndices is {Length:2} wo&&wo.SequenceEqual(new[]{1,2}),
            "MARGINAL_FULL_EXCLUDED_OPTIMUM_WITNESS");
        var truncated=NativeResourceFrontier.SearchJoint(choices,i=>i.ToString(),(i,p)=>p.Count<2,
            p=>p.Sum(i=>i+1),2,permutationInvariant:true);
        Check(!truncated.ObjectiveComplete&&truncated.Marginals.All(x=>x.ExactDifference is null),"MARGINAL_TRUNCATED_NOT_CERTIFIED");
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
