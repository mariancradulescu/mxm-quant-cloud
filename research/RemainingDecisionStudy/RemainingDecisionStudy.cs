using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string DecisionStudy="OWNER_REMAINING_CAUSAL_METHOD_VALUE_1";
    sealed record DecisionManifest(string Study,string SourceSha256,string[] Targets,string[] History,string[] OriginalScores,
        Dictionary<string,string> Hashes);
    sealed record DecisionForecast(string Source,string Policy,int Cost,string Symbol,int Horizon,string Identity,string Position,
        string Key,long Origin,long At,long AvailableAt,string Method,NativePooledRemainingMoment Moment,
        int SupportRows,int SupportOrigins,int SupportDays,long LatestAvailableAt,decimal ActualAdvantage,
        string CloseLabelIdentity,string HoldLabelIdentity,bool Chosen=false,string ChoiceReason="");
    public static int RunRemainingDecisionStudy(string manifestPath,string output)
    {
        var m=JsonSerializer.Deserialize<DecisionManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(m.Study!=DecisionStudy||m.SourceSha256!="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4"||
            m.Targets.Length!=4||m.History.Length!=16||m.OriginalScores.Length!=4)throw new InvalidDataException("DECISION_SCOPE");
        foreach(var file in m.Targets.Concat(m.History).Concat(m.OriginalScores))
            if(!m.Hashes.TryGetValue(file,out var h)||FactorialFileSha(file)!=h)throw new InvalidDataException("DECISION_FILE_HASH");
        RDecision[] ReadRows(string path)
        {
            var a=JsonSerializer.Deserialize<RDecision[]>(File.ReadAllBytes(path),Json)!;
            if(a.Any(r=>r.Source!="CURRENT_EXPOSED"))throw new InvalidDataException("DECISION_SOURCE_IDENTITY");
            return a;
        }
        var history=m.History.SelectMany(ReadRows).ToArray();
        Directory.CreateDirectory(output);
        var all=new List<DecisionForecast>();var conflicts=new List<object>();var support=new List<object>();var books=new List<object>();
        for(int fileIndex=0;fileIndex<m.Targets.Length;fileIndex++)
        {
            var rows=ReadRows(m.Targets[fileIndex]);
            if(rows.Length==0)throw new InvalidDataException("DECISION_EMPTY_TARGET");
            string policy=rows[0].Policy;int cost=rows[0].Cost;
            if(rows.Any(r=>r.Policy!=policy||r.Cost!=cost))throw new InvalidDataException("DECISION_TARGET_BOOK");
            var scores=JsonSerializer.Deserialize<IntrahourPairScore[]>(File.ReadAllBytes(m.OriginalScores[fileIndex]),Json)!;
            var old=scores.ToDictionary(s=>(s.Identity,s.Info));
            var targets=IntrahourBuild(rows).OrderBy(r=>r.State.State.DecisionAt).ThenBy(r=>r.State.State.Identity,StringComparer.Ordinal).ToArray();
            var labels=rows.Where(r=>r.Status=="ACTION_DOMAIN_EVALUATED").ToDictionary(r=>(r.Symbol,r.At,r.HorizonHours));
            var input=IntrahourBuild(history).Concat(targets).ToArray();
            var moneyBank=new List<NativePooledRemainingFeedback>();var contextBank=new List<NativePooledRemainingFeedback>();
            int duplicate=0,moneyConflict=0,knownFeatureConflict=0,coalesced=0,changedCells=0;
            foreach(var group in input.GroupBy(r=>(r.Source,r.State.State.Identity)))
            {
                var a=group.First();duplicate+=group.Count()-1;
                var known=group.Where(r=>r.Feedback is not null).ToArray();
                bool money=known.Length==group.Count()&&known.All(r=>{var f=r.Feedback!;var b=known[0].Feedback!;
                    return f.AvailableAt==b.AvailableAt&&f.CloseNet==b.CloseNet&&f.AlternativeNet==b.AlternativeNet;})&&
                    group.All(r=>r.State.State.Origin==a.State.State.Origin&&r.State.State.DecisionAt==a.State.State.DecisionAt&&
                        r.State.State.ComparisonKey==a.State.State.ComparisonKey&&
                        r.State.State.GeometryContext.SequenceEqual(a.State.State.GeometryContext));
                if(!money){moneyConflict++;conflicts.Add(new{Policy=policy,Cost=cost,Identity=group.Key.Identity,Kind="MONEY_OR_GEOMETRY_INCOMPATIBLE",Appearances=group.Count()});continue;}
                var canonical=known[0].Feedback!;moneyBank.Add(canonical);
                int width=a.State.State.MarketContext.Length;
                if(group.Any(r=>r.State.State.MarketContext.Length!=width))throw new InvalidDataException("DECISION_FEATURE_WIDTH");
                var merged=new decimal?[width];bool conflict=false;int gained=0;
                for(int column=0;column<width;column++)
                {
                    var values=group.Select(r=>r.State.State.MarketContext[column]).Where(v=>v.HasValue).Distinct().ToArray();
                    if(values.Length>1){conflict=true;break;}
                    merged[column]=values.Length==0?null:values[0];
                    if(merged[column].HasValue&&group.Any(r=>!r.State.State.MarketContext[column].HasValue))gained++;
                }
                if(conflict){knownFeatureConflict++;conflicts.Add(new{Policy=policy,Cost=cost,Identity=group.Key.Identity,Kind="KNOWN_CONTEXT_VALUE_CONFLICT_MONEY_ONLY_CONSUMER_COMPATIBLE",Appearances=group.Count()});continue;}
                if(gained>0){coalesced++;changedCells+=gained;conflicts.Add(new{Policy=policy,Cost=cost,Identity=group.Key.Identity,Kind="EXACT_PHYSICAL_CLOSED_BAR_KNOWN_VALUES_COALESCED",Appearances=group.Count(),KnownColumnsRecovered=gained});}
                var state=canonical.State with{State=canonical.State.State with{MarketContext=merged}};
                contextBank.Add(canonical with{State=state});
            }
            var observations=new List<NativeRemainingMethodOutcome>();int countBefore=all.Count;
            foreach(var item in targets)
            {
                var st=item.State.State;var actual=item.Feedback;
                if(actual is null)continue;
                var raw=labels[(item.Symbol,st.DecisionAt,item.Horizon)];
                var close=raw.Actions.Single(a=>a.ResidualUnits==0m).Label!;
                var hold=raw.Actions.Single(a=>a.ClosedUnits==0m).Label!;
                if(raw.Actions.Count(a=>a.ResidualUnits>0m)!=1)throw new InvalidDataException("DECISION_EXPLICIT_PARTIAL_MAPPING_REQUIRED");
                var forecasts=new List<DecisionForecast>();
                void Add(string name,NativePooledRemainingMoment moment,int n,int origins,int days,long latest)
                {
                    if(latest>=st.DecisionAt||origins<24||days<5)throw new InvalidDataException("DECISION_FORECAST_MATURITY");
                    forecasts.Add(new(item.Source,policy,cost,item.Symbol,item.Horizon,st.Identity,NativeActionTargets.Hash(raw.PositionIdentity),
                        st.ComparisonKey,st.Origin,st.DecisionAt,actual.AvailableAt,name,moment,n,origins,days,latest,actual.Advantage,
                        close.Identity,hold.Identity));
                }
                var prior=NativePooledRemainingLearning.EstimateUnconditionalPrior(moneyBank,item.State);
                if(prior is not null)Add("UNCONDITIONAL_PRIOR",prior.Prior,prior.Rows,prior.DistinctOrigins,prior.Days,prior.LatestAvailableAt);
                var geometry=NativePooledRemainingLearning.EstimateGeometry(moneyBank,item.State);
                if(geometry is not null)Add("GEOMETRY",geometry.Prior,geometry.Rows,geometry.DistinctOrigins,geometry.Days,geometry.LatestAvailableAt);
                foreach(var mode in new[]{NativeEconomicActionInformation.Local,NativeEconomicActionInformation.Relational})
                {
                    var diagnostic=NativePooledRemainingLearning.Diagnose(contextBank,item.State,mode);
                    support.Add(new{Policy=policy,Cost=cost,item.Symbol,item.Horizon,Identity=st.Identity,At=st.DecisionAt,
                        Information=mode.ToString(),Support=diagnostic,MoneyOnlySupported=prior is not null});
                    var fit=NativePooledRemainingLearning.Estimate(contextBank,item.State,mode);
                    if(fit is not null)
                    {
                        Add("MATCHED_PRIOR_"+mode,fit.Prior,fit.Rows,fit.DistinctOrigins,fit.Days,fit.LatestAvailableAt);
                        Add("MATCHED_GEOMETRY_"+mode,fit.Geometry,fit.Rows,fit.DistinctOrigins,fit.Days,fit.LatestAvailableAt);
                        Add("CONTEXT_"+mode,fit.Context,fit.Rows,fit.DistinctOrigins,fit.Days,fit.LatestAvailableAt);
                    }
                    if(old.TryGetValue((st.Identity,mode.ToString()),out var original)&&original.Estimate is {} e)
                    {
                        if(original.ActualAdvantage!=actual.Advantage||original.ActualAvailableAt!=actual.AvailableAt)
                            throw new InvalidDataException("DECISION_ORIGINAL_OUTCOME_PARITY");
                        Add("OLD_PRIOR_"+mode,e.Prior,e.Rows,e.DistinctOrigins,e.Days,e.LatestAvailableAt);
                        Add("OLD_GEOMETRY_"+mode,e.Geometry,e.Rows,e.DistinctOrigins,e.Days,e.LatestAvailableAt);
                        Add("OLD_CONTEXT_"+mode,e.Context,e.Rows,e.DistinctOrigins,e.Days,e.LatestAvailableAt);
                    }
                }
                string[] selectable={"UNCONDITIONAL_PRIOR","GEOMETRY","CONTEXT_Local","CONTEXT_Relational"};
                var available=forecasts.Where(f=>selectable.Contains(f.Method,StringComparer.Ordinal)).ToArray();
                var choice=NativeRemainingCausalMethod.Choose(observations,item.Source,st.ComparisonKey,st.Origin,st.DecisionAt,
                    available.Select(f=>f.Method));
                var selected=available.FirstOrDefault(f=>f.Method==choice.Method);
                if(selected is not null)forecasts.Add(selected with{Method="CAUSAL_MONEY_SELECTOR",Chosen=true,ChoiceReason=choice.Reason});
                // Eligibility in Choose requires strict maturity before each later decision.
                observations.AddRange(available.Select(f=>new NativeRemainingMethodOutcome(f.Source,f.Key,f.Position,f.Origin,f.At,f.AvailableAt,
                    f.Method,f.ActualAdvantage,f.Moment.Advantage>0m)));
                all.AddRange(forecasts);
            }
            books.Add(new{Policy=policy,Cost=cost,TargetStates=targets.Length,InputAppearances=input.Length,Duplicates=duplicate,
                MoneyIncompatiblePhysicalKeys=moneyConflict,KnownFeatureConflictKeys=knownFeatureConflict,
                CoalescedPhysicalKeys=coalesced,CoalescedKnownCells=changedCells,MoneyBank=moneyBank.Count,ContextBank=contextBank.Count,
                ForecastRows=all.Count-countBefore,HistoricalLabelsRegenerated=false});
        }
        object Metrics(IEnumerable<DecisionForecast> input)
        {
            var a=input.ToArray();
            decimal Loss(DecisionForecast r)=>(r.Moment.Advantage-r.ActualAdvantage)*(r.Moment.Advantage-r.ActualAdvantage);
            decimal Benefit(DecisionForecast r)=>r.Moment.Advantage>0m?r.ActualAdvantage:0m;
            decimal MeanGroups(Func<DecisionForecast,object> key,Func<DecisionForecast,decimal> value)
                =>a.GroupBy(key).Average(g=>g.Average(value));
            return new{Rows=a.Length,PositionEpisodes=a.Select(r=>r.Position).Distinct().Count(),Origins=a.Select(r=>r.Origin).Distinct().Count(),
                Days=a.Select(r=>r.Origin/86400000L).Distinct().Count(),
                RowMse=a.Average(Loss),EpisodeMse=MeanGroups(r=>r.Position,Loss),OriginMse=MeanGroups(r=>r.Origin,Loss),
                DayMse=a.GroupBy(r=>r.Origin/86400000L).Average(d=>d.GroupBy(r=>r.Origin).Average(o=>o.Average(Loss))),
                RowConditionalBenefit=a.Average(Benefit),EpisodeConditionalBenefit=MeanGroups(r=>r.Position,Benefit),
                OriginConditionalBenefit=MeanGroups(r=>r.Origin,Benefit),
                DayConditionalBenefit=a.GroupBy(r=>r.Origin/86400000L).Average(d=>d.GroupBy(r=>r.Origin).Average(o=>o.Average(Benefit))),
                NotPortfolioProfit=true,StatisticalIndependenceCertified=false};
        }
        var results=all.GroupBy(r=>(r.Policy,r.Cost,r.Symbol,r.Horizon,r.Method)).Select(g=>new{
            g.Key.Policy,g.Key.Cost,g.Key.Symbol,g.Key.Horizon,g.Key.Method,Metrics=Metrics(g)}).ToArray();
        var paired=new List<object>();
        foreach(var group in all.GroupBy(r=>(r.Policy,r.Cost,r.Symbol,r.Horizon)))
        {
            var baseline=group.Where(r=>r.Method=="OLD_PRIOR_Relational").ToDictionary(r=>r.Identity);
            foreach(var method in group.Select(r=>r.Method).Distinct().Where(x=>x!="OLD_PRIOR_Relational"))
            {
                var candidate=group.Where(r=>r.Method==method&&baseline.ContainsKey(r.Identity)).ToArray();
                if(candidate.Length==0)continue;
                var prior=candidate.Select(r=>baseline[r.Identity]).ToArray();
                paired.Add(new{group.Key.Policy,group.Key.Cost,group.Key.Symbol,group.Key.Horizon,Method=method,MatchedRows=candidate.Length,
                    Candidate=Metrics(candidate),FrozenPrior=Metrics(prior),NotPortfolioProfit=true});
            }
        }
        // Public scalar monetary projection only; no raw feature, quote or account field.
        var projected=all.Select(r=>new{r.Source,r.Policy,r.Cost,r.Symbol,r.Horizon,r.Identity,r.Position,r.Key,r.Origin,r.At,r.AvailableAt,
            r.Method,MeanCloseNet=r.Moment.CloseNet,MeanHoldNet=r.Moment.AlternativeNet,MeanAdvantage=r.Moment.Advantage,
            r.Moment.ProbabilityPositiveAdvantage,r.Moment.AdvantageQ10,r.Moment.AdvantageQ50,r.Moment.AdvantageQ90,
            r.Moment.EffectiveOrigins,r.Moment.EffectiveDays,r.SupportRows,r.SupportOrigins,r.SupportDays,r.LatestAvailableAt,
            r.ActualAdvantage,r.CloseLabelIdentity,r.HoldLabelIdentity,r.Chosen,r.ChoiceReason}).ToArray();
        XWriteShards(output,"forecasts",projected);
        File.WriteAllBytes(Path.Combine(output,"support.json"),JsonSerializer.SerializeToUtf8Bytes(support,Json));
        File.WriteAllBytes(Path.Combine(output,"conflicts.json"),JsonSerializer.SerializeToUtf8Bytes(conflicts,Json));
        var days=all.GroupBy(r=>(r.Policy,r.Cost,r.Symbol,r.Horizon,r.Method,Day:r.Origin/86400000L))
            .Select(g=>new{g.Key.Policy,g.Key.Cost,g.Key.Symbol,g.Key.Horizon,g.Key.Method,g.Key.Day,Metrics=Metrics(g)}).ToArray();
        File.WriteAllBytes(Path.Combine(output,"day-blocks.json"),JsonSerializer.SerializeToUtf8Bytes(days,Json));
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=DecisionStudy,m.SourceSha256,Books=books,
            Results=results,PairedComparisons=paired,Completed=true,LabelsRegenerated=false,OriginalForecastsCopiedWithoutRefit=true,
            CommonCapitalOpportunityPriced=false,PortfolioProfitMeasured=false,AnnualQualification=false,
            ContinuousDrawdownCertified=false,IndependentConfirmation=false,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
    public static int RemainingDecisionProof()
    {
        var state=new NativeRemainingPairState("I","P","K",1,1000,2m,2m,new[]{0m,0m,0m},new decimal?[]{null,null,null,null,null,null,null,null,null});
        var current=new NativePooledRemainingState("S",state);
        var bank=Enumerable.Range(1,30).Select(i=>{
            long origin=i*86400000L;var st=state with{Identity="I"+i,Origin=origin,DecisionAt=origin+1};
            return new NativePooledRemainingFeedback(new("S",st),origin+2,0m,1m);
        }).ToArray();
        current=current with{State=state with{Origin=40*86400000L,DecisionAt=40*86400000L+1000}};
        if(NativePooledRemainingLearning.EstimateUnconditionalPrior(bank,current) is null||
            NativePooledRemainingLearning.EstimateGeometry(bank,current) is null||
            NativePooledRemainingLearning.Estimate(bank,current,NativeEconomicActionInformation.Local) is not null||
            NativePooledRemainingLearning.Diagnose(bank,current,NativeEconomicActionInformation.Local).Status!="CURRENT_CONTEXT_UNAVAILABLE")
            throw new InvalidDataException("DECISION_MONEY_SUPPORT_CONTEXT_GATE_SEPARATION");
        var past=new[]{new NativeRemainingMethodOutcome("S","K","P",1,2,2000,"GEOMETRY",100m,true)};
        var choice=NativeRemainingCausalMethod.Choose(past,"S","K",3,1000,new[]{"GEOMETRY","UNCONDITIONAL_PRIOR"});
        if(choice.Method!="UNCONDITIONAL_PRIOR"||choice.Origins!=0)throw new InvalidDataException("DECISION_FUTURE_OUTCOME_REFUSAL");
        Console.WriteLine("DECISION_CONTEXT_FREE_SUPPORT_AND_CAUSAL_METHOD_PROOF_PASS");return 0;
    }
}
