using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

public static class NativePooledRemainingChecks
{
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true,
        NumberHandling=JsonNumberHandling.AllowReadingFromString,WriteIndented=true};
    const string Study="OWNER_NATIVE_REMAINING_POOLED_SUPPORT_1";
    const string OriginalRecipe="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1";
    sealed record ActionRow(decimal ClosedUnits,decimal ResidualUnits,string Status,NativeObservedRemainingLabel? Label);
    sealed record Review(string Source,string Policy,int Cost,string PositionIdentity,string Symbol,int Side,
        long OpenedAt,long Origin,long At,int HorizonHours,decimal OriginalUnits,decimal? MinimumUnits,decimal? UnitStep,
        decimal? EntryPrice,decimal Stop,decimal Target,decimal? CurrentExitSide,decimal?[]? ClosedBarFeatures,
        string Status,ActionRow[] Actions);
    sealed record Candidate(NativePooledRemainingState State,int Cost,string Symbol,int Side,int Horizon,
        decimal? CurrentLiquidation,NativePooledRemainingFeedback? Feedback,string Policy);
    sealed record Score(string Source,int Cost,string Symbol,int Side,int Horizon,string Identity,long At,string Info,
        int OriginRows,int? Days,NativePooledRemainingEstimate? Estimate,decimal? ObservedAdvantage,long? AvailableAt)
    {
        public NativePooledRemainingPriorEstimate? UnconditionalPrior {get;init;}
    }

    public static void Run(Action<bool,string> check)
    {
        const long day=86400000L;
        NativePooledRemainingState S(string id,long at,decimal g)=>new("S",new NativeRemainingPairState(id,id,"K",at-1,at,1m,1m,
            new[]{g,0m,0m},new decimal?[]{0m,0m,0m,0m,0m,0m,0m,0m,0m}));
        var a=new NativePooledRemainingFeedback(S("A",day,0m),day+1,0m,2m);
        var b=new NativePooledRemainingFeedback(S("B",2*day,10m),2*day+1,0m,-2m);
        var c=S("C",3*day,0m);
        var future=new NativePooledRemainingFeedback(S("F",3*day-2,0m),3*day,0m,100m);
        var fit=NativePooledRemainingLearning.Estimate(new[]{a,b,future},c,NativeEconomicActionInformation.Local,2,2);
        check(fit is {DistinctOrigins:2,Days:2}&&fit.Prior.Advantage==0m&&fit.Geometry.Advantage>0m&&
            fit.Context.Advantage==fit.Geometry.Advantage&&fit.LatestAvailableAt<c.State.DecisionAt,
            "pooled learning measures cross-day contextual affinity without future labels");
        var alternate=a with {State=a.State with {State=a.State.State with {Identity="A2",PositionIdentity="A2"}}};
        var multiple=NativePooledRemainingLearning.Estimate(new[]{a,alternate,b},c,NativeEconomicActionInformation.Local,2,2);
        check(multiple is {Rows:3,DistinctOrigins:2}&&multiple.Prior.Advantage==fit?.Prior.Advantage&&
            multiple.Geometry.Advantage==fit?.Geometry.Advantage,"different geometries at same origin divide rather than multiply mass");
        bool duplicate=false;try{NativePooledRemainingLearning.Estimate(new[]{a,a,b},c,NativeEconomicActionInformation.Local,2,2);}
        catch(ArgumentException){duplicate=true;}
        check(duplicate,"exact duplicate states cannot inflate pooled learning");
        check(NativePooledRemainingLearning.Estimate(new[]{a,b},c,NativeEconomicActionInformation.Local,2,2)==fit,
            "pooled estimates reconstruct from mature source prefix");
        var badState=S("INCOMPATIBLE",2*day+100,0m);
        badState=badState with {State=badState.State with {MarketContext=new decimal?[]{0m,null,null,null,null,0m,0m,0m,0m}}};
        var bad=new NativePooledRemainingFeedback(badState,2*day+101,0m,100m);
        var compatible=NativePooledRemainingLearning.Estimate(new[]{a,b,bad,future},c,NativeEconomicActionInformation.Local,2,2,2);
        check(compatible==fit,"pooled bound applied after filtering incompatible mature origins");
        var noContext=c with{State=c.State with{MarketContext=new decimal?[9]}};
        var fullPrior=NativePooledRemainingLearning.EstimateUnconditionalPrior(new[]{a,b,future},noContext,2,2);
        check(NativePooledRemainingLearning.Estimate(new[]{a,b},noContext,NativeEconomicActionInformation.Local,2,2) is null&&
            fullPrior is {Rows:2,DistinctOrigins:2,Days:2}&&fullPrior.Prior==fit?.Prior&&fullPrior.LatestAvailableAt<noContext.State.DecisionAt,
            "unconditional prior remains causal without requiring or imputing market-context features");
        var nullContext=c with {State=c.State with {MarketContext=null!}};
        var nullGeometry=c with {State=c.State with {GeometryContext=null!}};
        check(NativePooledRemainingLearning.Estimate(new[]{a,b},nullContext,NativeEconomicActionInformation.Local,2,2) is null&&
            NativePooledRemainingLearning.EstimateUnconditionalPrior(new[]{a,b},nullContext,2,2) is not null&&
            NativeEconomicActionInformationWeights.Affinity(null,null,NativeEconomicActionInformation.Prior)==1m,
            "missing market array is absent context, not a dereference or a veto on the unconditional prior");
        check(NativePooledRemainingLearning.Estimate(new[]{a,b},nullGeometry,NativeEconomicActionInformation.Local,2,2) is null&&
            NativePooledRemainingLearning.EstimateUnconditionalPrior(new[]{a,b},nullGeometry,2,2) is null&&
            NativeRemainingActionLearning.Estimate(new[]{new NativeRemainingPairFeedback(a.State.State,a.AvailableAt,a.CloseNet,a.AlternativeNet),
                new NativeRemainingPairFeedback(b.State.State,b.AvailableAt,b.CloseNet,b.AlternativeNet)},nullGeometry.State,
                NativeEconomicActionInformation.Local,2,2) is null,
            "missing required geometry is refused consistently by pooled and paired learning");
        var priorWithMissing=NativePooledRemainingLearning.EstimateUnconditionalPrior(new[]{a,b,bad,future},noContext,2,2);
        check(priorWithMissing is {Rows:3,DistinctOrigins:3}&&priorWithMissing.Prior.Advantage==100m/3m&&
            NativePooledRemainingLearning.EstimateUnconditionalPrior(new[]{a,b,bad,future},c,2,2)==priorWithMissing,
            "mature same-recipe monetary labels remain usable by the prior when optional context is absent");
        check(NativePooledRemainingLearning.EstimateUnconditionalPrior(new[]{a,b},noContext,3,2) is null,
            "prior context independence does not lower maturity or physical-origin support floors");
        NativeRemainingPairFeedback Pair(NativePooledRemainingFeedback x)=>new(x.State.State,x.AvailableAt,x.CloseNet,x.AlternativeNet);
        var pair=NativeRemainingActionLearning.Estimate(new[]{a,b,bad,future}.Select(Pair),c.State,NativeEconomicActionInformation.Local,2,2,2);
        check(pair is {Rows:2,DistinctOrigins:2,Days:2}&&pair.MatchedPrior.MeanAdvantage==0m&&pair.LatestAvailableAt<c.State.DecisionAt,
            "pair bound applied after filtering incompatible mature rows; current label never enters prefix");
        // Same physical day, two distinct origins: duplicating a geometry
        // at one origin cannot give that origin more prior mass.
        var sameDay=Pair(b) with {State=b.State.State with {Identity="D",PositionIdentity="D",Origin=a.State.State.Origin-1,DecisionAt=day},AvailableAt=day+1};
        var original=NativeRemainingActionLearning.Estimate(new[]{Pair(a),sameDay,Pair(b)},c.State,NativeEconomicActionInformation.Local,2,2);
        var repeated=NativeRemainingActionLearning.Estimate(new[]{Pair(a),Pair(alternate),sameDay,Pair(b)},c.State,NativeEconomicActionInformation.Local,2,2);
        check(original is not null&&repeated is not null&&original.MatchedPrior.MeanAdvantage==repeated.MatchedPrior.MeanAdvantage&&
            original.MatchedPrior.EffectiveOrigins==repeated.MatchedPrior.EffectiveOrigins&&repeated.MatchedPrior.EffectiveDays==2m,
            "remaining pair prior allocates day and physical origin mass, not geometry row mass");
        var delayed=Pair(a) with {AvailableAt=2*day+1};
        check(NativeRemainingActionLearning.Estimate(new[]{delayed,Pair(b)},c.State,NativeEconomicActionInformation.Local,2,2) is {Days:2},
            "maturation clock does not redefine the physical origin day");
        var correlated=Enumerable.Range(1,24).Select(i=>new NativeDependenceObservation(i*day,(i+2L)*day,1m,i<13?1m:-1m,i%2==0?"X":"Y")).ToArray();
        var dep=NativeDependenceSensitivity.Assess(correlated,28*day);
        check(dep is {Rows:24,OriginDays:24,ObservedInstruments:2,OverlapComponents:1,RequiredLagDays:4,LagSupportLimited:false}&&
            dep.PositiveBartlettStandardError>dep.DayScoreStandardError&&dep.AutocorrelationAdjustedDayProxy<dep.DayWeightConcentration&&
            dep.CombinedSupportProxy==1m&&!dep.StatisticalIndependenceCertified,
            "overlapping cross-instrument intervals and serial covariance do not create independent days");
        var split=NativeDependenceSensitivity.Assess(correlated.SelectMany(x=>new[]{x with {Weight=.5m},x with {Weight=.5m}}),28*day);
        check(split is not null&&dep is not null&&split.DayWeightConcentration==dep.DayWeightConcentration&&
            split.PositiveBartlettStandardError==dep.PositiveBartlettStandardError&&split.CombinedSupportProxy==dep.CombinedSupportProxy,
            "splitting observation mass does not increase dependence-adjusted support");
        var constant=NativeDependenceSensitivity.Assess(correlated.Select(x=>x with {Value=1m}),28*day);
        check(constant is not null&&constant.AutocorrelationAdjustedDayProxy is null,
            "zero empirical variance does not certify effective independent support");
        check(constant is {ObservedVarianceStatus:"CONSTANT_NONZERO"}&&
            NativeDependenceSensitivity.PairedAdvantage(correlated.Select(x=>x with{Value=1m}),28*day).Status==
                "CONSTANT_NONZERO_UNCERTAINTY_UNRESOLVED",
            "constant nonzero advantage is distinguished without manufacturing zero uncertainty");
        check(dep is not null&&dep.DirectOverlapWeightSupportProxy>dep.ComponentWeightConcentration&&
            split is not null&&Math.Abs(split.DirectOverlapWeightSupportProxy-dep.DirectOverlapWeightSupportProxy)<.00000000000000000001m&&
            Math.Abs(split.DirectOverlapScoreStandardError!.Value-dep.DirectOverlapScoreStandardError!.Value)<.00000000000000000001m,
            "direct temporal intersections differ from transitive connectedness and preserve split-mass sensitivity");
        var cancellation=NativeDependenceSensitivity.Assess(Enumerable.Range(1,8).SelectMany(i=>new[]{
            new NativeDependenceObservation(i*day,i*day+1,1m,1m),
            new NativeDependenceObservation(i*day,i*day+1,1m,-1m)}),10*day);
        check(cancellation is {ObservedVarianceStatus:"WITHIN_DAY_SCORE_CANCELLATION"}&&
            cancellation.DirectOverlapScoreStandardError>0m&&cancellation.DayScoreStandardError==0m,
            "zero aggregate daily score can conceal real within-day monetary variation");
        bool nonmature=false;try{NativeDependenceSensitivity.Assess(correlated,25*day);}catch(ArgumentException){nonmature=true;}
        check(nonmature,"dependence measure cannot see future matured outcomes");
        var longPrefix=Enumerable.Range(1,170).Select(i=>new NativePooledRemainingFeedback(S("M"+i,i*day,0m),i*day+1,0m,i)).ToArray();
        var later=S("LATER",172*day,0m);
        check(NativePooledRemainingLearning.Estimate(longPrefix,later,NativeEconomicActionInformation.Local,2,2) is {DistinctOrigins:170}&&
            NativePooledRemainingLearning.Estimate(longPrefix,later,NativeEconomicActionInformation.Local,2,2,168) is {DistinctOrigins:168},
            "full compatible mature prefix is default; explicit resource limit remains available");
        check(NativeRemainingActionLearning.Estimate(longPrefix.Select(Pair),later.State,NativeEconomicActionInformation.Local,2,2) is {Rows:170}&&
            NativeRemainingActionLearning.Estimate(longPrefix.Select(Pair),later.State,NativeEconomicActionInformation.Local,2,2,168) is {Rows:168},
            "pair full mature support is default, not an arbitrary 168-row ceiling");
    }

    public static void ReadFrozen(string root,string output)
    {
        Directory.CreateDirectory(output);var input=new List<Candidate>();
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
        foreach(string variant in new[]{"RISK","UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string policy=model+"_"+variant;
            var rows=JsonSerializer.Deserialize<Review[]>(File.ReadAllBytes(Path.Combine(root,source+"-"+policy+"-S"+cost+".json")),Json)!;
            foreach(var r in rows.Where(x=>x.Status=="ACTION_DOMAIN_EVALUATED"&&x.ClosedBarFeatures is not null))
            {
                if(r.Source!=source||r.Cost!=cost||r.Policy!=policy||r.EntryPrice is not decimal entry||
                    r.CurrentExitSide is not decimal now||r.Target==r.Stop||r.Origin>=r.At)
                    throw new InvalidDataException("POOLED_REMAINING_SOURCE_IDENTITY");
                decimal span=Math.Abs(r.Target-r.Stop);
                string key=NativeActionTargets.Hash(new {Recipe=OriginalRecipe,r.Symbol,r.Side,Units=r.OriginalUnits,
                    Minimum=r.MinimumUnits,Step=r.UnitStep,HorizonHours=r.HorizonHours,Cost=r.Cost});
                var close=r.Actions.SingleOrDefault(x=>x.ResidualUnits==0m)?.Label;
                foreach(var alt in r.Actions.Where(x=>x.ResidualUnits>0m))
                {
                    string id=NativeActionTargets.Hash(new{r.Source,r.Cost,r.Symbol,r.Side,r.OpenedAt,r.Origin,r.At,r.HorizonHours,
                        r.OriginalUnits,r.MinimumUnits,r.UnitStep,r.EntryPrice,r.Stop,r.Target,r.CurrentExitSide,alt.ResidualUnits});
                    var state=new NativeRemainingPairState(id,r.PositionIdentity,key,r.Origin,r.At,r.OriginalUnits,alt.ResidualUnits,
                        new[]{r.Side*(now-r.Stop)/span,r.Side*(now-entry)/span,(r.At-r.OpenedAt)/3600000m},r.ClosedBarFeatures!);
                    var wrapper=new NativePooledRemainingState(source,state with {PositionIdentity=id});
                    var feedback=close is not null&&alt.Label is { } label?NativeRemainingPairFeedback.FromLabels(state,close,label):null;
                    if(close is not null&&close.ComparisonKey!=key||alt.Label is not null&&alt.Label.ComparisonKey!=key)
                        throw new InvalidDataException("POOLED_REMAINING_RECIPE");
                    input.Add(new(wrapper,cost,r.Symbol,r.Side,r.HorizonHours,close?.CurrentLiquidationIncrement,
                        feedback is null?null:new(wrapper,feedback.AvailableAt,feedback.CloseNet,feedback.AlternativeNet),policy));
                }
            }
        }
        var unique=new List<Candidate>();var conflicts=new List<object>();int duplicateAppearances=0;
        foreach(var g in input.GroupBy(x=>x.State.State.Identity,StringComparer.Ordinal))
        {
            var first=g.First();duplicateAppearances+=g.Count()-1;
            if(g.Any(x=>x.State.SourceIdentity!=first.State.SourceIdentity||x.State.State.ComparisonKey!=first.State.State.ComparisonKey||
                !x.State.State.GeometryContext.SequenceEqual(first.State.State.GeometryContext)||
                !x.State.State.MarketContext.SequenceEqual(first.State.State.MarketContext)||
                x.CurrentLiquidation!=first.CurrentLiquidation||
                (x.Feedback is null)!=(first.Feedback is null)||
                x.Feedback is { } b&&first.Feedback is { } a&&
                (a.AvailableAt!=b.AvailableAt||a.CloseNet!=b.CloseNet||a.AlternativeNet!=b.AlternativeNet)))
            {conflicts.Add(new{Identity=g.Key,Appearances=g.Count(),Policies=g.Select(x=>x.Policy).ToArray()});continue;}
            unique.Add(first);
        }
        var banks=unique.Where(x=>x.Feedback is not null).Select(x=>x.Feedback!)
            .GroupBy(x=>(x.State.SourceIdentity,x.State.State.ComparisonKey,x.State.State.AlternativeResidualUnits))
            .ToDictionary(g=>g.Key,g=>g.ToArray());
        var scores=new List<Score>();
        foreach(var x in unique)
        {
            var s=x.State.State;var key=(x.State.SourceIdentity,s.ComparisonKey,s.AlternativeResidualUnits);
            var prior=banks.GetValueOrDefault(key)??Array.Empty<NativePooledRemainingFeedback>();
            var unconditional=NativePooledRemainingLearning.EstimateUnconditionalPrior(prior,x.State);
            if(unconditional is not null&&unconditional.LatestAvailableAt>=s.DecisionAt)throw new InvalidDataException("POOLED_PRIOR_FUTURE");
            foreach(var info in new[]{NativeEconomicActionInformation.Local,NativeEconomicActionInformation.Relational})
            {
                var fit=NativePooledRemainingLearning.Estimate(prior,x.State,info);
                if(fit is not null&&fit.LatestAvailableAt>=s.DecisionAt)throw new InvalidDataException("POOLED_REMAINING_FUTURE");
                scores.Add(new(x.State.SourceIdentity,x.Cost,x.Symbol,x.Side,x.Horizon,s.Identity,s.DecisionAt,info.ToString(),
                    fit?.DistinctOrigins??0,fit?.Days,fit,x.Feedback?.Advantage,x.Feedback?.AvailableAt){UnconditionalPrior=unconditional});
            }
        }
        object Metrics(IEnumerable<Score> group)
        {
            var g=group.ToArray();var both=g.Where(x=>x.Estimate is not null&&x.ObservedAdvantage.HasValue).ToArray();
            decimal Sq(decimal x)=>x*x;
            decimal? Mse(Func<NativePooledRemainingEstimate,decimal> f)=>both.Length==0?null:
                both.Average(x=>Sq(f(x.Estimate!)-x.ObservedAdvantage!.Value));
            decimal? Value(Func<NativePooledRemainingEstimate,decimal> f)=>both.Length==0?null:
                both.Where(x=>f(x.Estimate!)>0m).Sum(x=>x.ObservedAdvantage!.Value);
            var priorKnown=g.Where(x=>x.UnconditionalPrior is not null&&x.ObservedAdvantage.HasValue).ToArray();
            var priorMatched=both.Where(x=>x.UnconditionalPrior is not null).ToArray();
            object Dependence(Func<NativePooledRemainingEstimate,NativePooledRemainingMoment> select)
            {
                var estimates=g.Where(x=>x.Estimate is not null).Select(x=>select(x.Estimate!)).ToArray();
                var d=estimates.Select(x=>x.Dependence).OfType<NativeDependenceSensitivityResult>().ToArray();
                return new{Estimates=estimates.Length,Assessed=d.Length,
                    OneTransitiveComponent=d.Count(x=>x.OverlapComponents==1),
                    CombinedSupportBelowFive=d.Count(x=>x.CombinedSupportProxy is <5m),
                    CombinedSupportUnavailable=d.Count(x=>x.CombinedSupportProxy is null),
                    LagSupportLimited=d.Count(x=>x.LagSupportLimited),
                    ActiveSupportEligible=d.Count(x=>!x.LagSupportLimited&&x.CombinedSupportProxy is >=5m),
                    DirectOverlapSensitivitySupportEligible=d.Count(x=>!x.LagSupportLimited&&x.DirectOverlapCombinedSupportProxy is >=5m),
                    TransitiveOnlySupportRefusals=d.Count(x=>!x.LagSupportLimited&&x.CombinedSupportProxy is <5m&&
                        x.DirectOverlapCombinedSupportProxy is >=5m),
                    VarianceStatuses=d.GroupBy(x=>x.ObservedVarianceStatus).ToDictionary(x=>x.Key,x=>x.Count()),
                    DistinctIntervalsTotal=d.Sum(x=>(long)x.DistinctInformationIntervals),
                    DirectOverlapIsDiagnosticOnly=true,StatisticalIndependenceCertified=false,
                    ActualManagementDecisionsChanged=0};
            }
            return new{Rows=g.Length,Forecasts=g.Count(x=>x.Estimate is not null),Comparable=both.Length,
                UnconditionalPriorForecasts=g.Count(x=>x.UnconditionalPrior is not null),
                PriorRecoveredWhenMatchedContextUnavailable=g.Count(x=>x.Estimate is null&&x.UnconditionalPrior is not null),
                UnconditionalPriorComparable=priorKnown.Length,
                UnconditionalPriorMse=priorKnown.Length==0?(decimal?)null:priorKnown.Average(x=>Sq(x.UnconditionalPrior!.Prior.Advantage-x.ObservedAdvantage!.Value)),
                FullPriorMseOnMatchedContextSubset=priorMatched.Length==0?(decimal?)null:priorMatched.Average(x=>Sq(x.UnconditionalPrior!.Prior.Advantage-x.ObservedAdvantage!.Value)),
                MatchedPriorMseOnSameSubset=priorMatched.Length==0?(decimal?)null:priorMatched.Average(x=>Sq(x.Estimate!.Prior.Advantage-x.ObservedAdvantage!.Value)),
                MissingMarketContextImputed=false,MatchedContextAblationPreserved=true,
                PriorMse=Mse(x=>x.Prior.Advantage),GeometryMse=Mse(x=>x.Geometry.Advantage),ContextMse=Mse(x=>x.Context.Advantage),
                GeometryChanges=both.Count(x=>(x.Estimate!.Prior.Advantage>0m)!=(x.Estimate.Geometry.Advantage>0m)),
                ContextChanges=both.Count(x=>(x.Estimate!.Prior.Advantage>0m)!=(x.Estimate.Context.Advantage>0m)),
                PriorIsolatedAdvantage=Value(x=>x.Prior.Advantage),GeometryIsolatedAdvantage=Value(x=>x.Geometry.Advantage),
                ContextIsolatedAdvantage=Value(x=>x.Context.Advantage),
                PriorDependence=Dependence(x=>x.Prior),GeometryDependence=Dependence(x=>x.Geometry),
                ContextDependence=Dependence(x=>x.Context),NotPortfolioProfit=true};
        }
        File.WriteAllText(Path.Combine(output,"scores.json"),JsonSerializer.Serialize(scores,Json));
        File.WriteAllText(Path.Combine(output,"identity-conflicts.json"),JsonSerializer.Serialize(conflicts,Json));
        var result=new{Study,SourceCommit="34aee96a0ab1fd2b1e68c821092e9903a78d0d9b",
            OriginalLabelAppearances=input.Count,DuplicateAppearances=duplicateAppearances,ConflictingIdentities=conflicts.Count,
            UniqueActionStates=unique.Count,UniqueKnownPairs=unique.Count(x=>x.Feedback is not null),
            Metrics=scores.GroupBy(x=>(x.Source,x.Cost,x.Horizon,x.Info)).Select(g=>new{g.Key.Source,g.Key.Cost,g.Key.Horizon,g.Key.Info,Results=Metrics(g)}).ToArray(),
            OriginalLabelsRegenerated=0,OriginalPoliciesReplayed=0,Orders=0,SourceBrokerRequests=0,
            CloudActivated=false,IndependentConfirmation=false,CapitalOpportunityPriceKnown=false,FullEconomicManagementEffectCertified=false};
        File.WriteAllText(Path.Combine(output,"summary.json"),JsonSerializer.Serialize(result,Json));
        Console.WriteLine(JsonSerializer.Serialize(result));
    }
}
