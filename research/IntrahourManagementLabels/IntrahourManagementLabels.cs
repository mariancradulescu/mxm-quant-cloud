using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string IntrahourManagementStudy="OWNER_INTRAHOUR_HELD_ACTION_LABELS_1";
    sealed record IntrahourManagementManifest(string Study,SSource[] Sources,string BookDirectory,
        Dictionary<string,string> BookHashes,string RecoveredFxWitness,string RecoveredFxSha256,
        string[] HistoricalRowFiles,Dictionary<string,string> HistoricalHashes,int ReviewStepMs,bool ExcludeWholeHour);
    public static int RunIntrahourManagementLabels(string manifestPath,string output)
    {
        var m=JsonSerializer.Deserialize<IntrahourManagementManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(m.Study!=IntrahourManagementStudy||m.Sources.Length!=1||m.Sources[0].Label!="CURRENT_EXPOSED"||m.BookHashes.Count!=4||m.ReviewStepMs!=300000||!m.ExcludeWholeHour||m.HistoricalRowFiles.Length!=16)
            throw new InvalidDataException("RECOVERED_MANAGEMENT_SCOPE");
        var spec=m.Sources[0];
        if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("RECOVERED_MANAGEMENT_SOURCE_HASH");
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
        using var tape=new EerProtectionTape(spec.TickDirectory);
        var evidence=new EerEvidence(input);
        evidence.RecoveredFxPoints=PCReadRecoveredFx(m.RecoveredFxWitness,m.RecoveredFxSha256,spec.SourceSha256);
        var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true,RecoveredFxPoints=evidence.RecoveredFxPoints};
        var panel=new NativePartialPricePanel(input.Markets.Select(x=>
            new NativeSourceSeries(x.Market.Name,x.Market.OfficialAssetClass,x.Market.H1)),NativePriceFeatureAvailability.IndependentV2);
        var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
        long[] clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(x=>x).ToArray();
        Directory.CreateDirectory(output);Directory.CreateDirectory(Path.Combine(output,"raw"));
        var history=new List<RDecision>();
        foreach(string file in m.HistoricalRowFiles)
        {
            if(!m.HistoricalHashes.TryGetValue(file,out var h)||FactorialFileSha(file)!=h)
                throw new InvalidDataException("INTRAHOUR_HISTORICAL_ROWS_HASH");
            var r=JsonSerializer.Deserialize<RDecision[]>(File.ReadAllBytes(file),Json)!;
            if(r.Any(x=>x.Source!="CURRENT_EXPOSED"))throw new InvalidDataException("INTRAHOUR_HISTORICAL_SOURCE");
            history.AddRange(r);
        }
        var reports=new List<object>();var operands=new List<object>();
        foreach(string policy in new[]{"CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string name="book-"+policy+"-S"+cost+".json",path=Path.Combine(m.BookDirectory,name);
            if(!m.BookHashes.TryGetValue(name,out var expected)||FactorialFileSha(path)!=expected)
                throw new InvalidDataException("RECOVERED_MANAGEMENT_BOOK_HASH");
            var book=JsonSerializer.Deserialize<RBook>(File.ReadAllBytes(path),Json)!;
            if(book.Policy!=policy||book.Cost!=cost)throw new InvalidDataException("RECOVERED_MANAGEMENT_BOOK_ID");
            var closed=book.Fills.Where(f=>f.Kind=="CLOSE_FILL").ToDictionary(f=>f.Id,StringComparer.Ordinal);
            var unresolved=book.Unresolved.ToDictionary(f=>f.Id,StringComparer.Ordinal);
            var decisions=new List<RDecision>();int opens=0,reviews=0,pendingReviews=0,missingContext=0;
            foreach(var open in book.Fills.Where(f=>f.Kind=="OPEN_FILL"))
            {
                opens++;
                if(!closed.TryGetValue(open.Id,out var prior)&&!unresolved.ContainsKey(open.Id))
                    throw new InvalidDataException("RECOVERED_MANAGEMENT_POSITION_ROSTER");
                var market=markets[open.Quote.Symbol];var contract=market.Market.DatedDevelopment?.Contract;
                long until=prior?.At??input.End;
                long pending=prior?.RequestedAt??unresolved.GetValueOrDefault(open.Id)?.CloseRequestedAt??0;
                foreach(long at in clocks.Where(t=>t>open.At&&t<until&&(t-EurOffset)%m.ReviewStepMs==0&&(t-EurOffset)%InfoHour!=0))
                {
                    reviews++;
                    if(pending>0&&pending<=at){pendingReviews++;continue;}
                    var bar=market.Market.H1.LastOrDefault(b=>b.CloseAt+EurOffset<at);
                    if(bar is null){missingContext++;continue;}
                    var current=NCurrent(evidence,market,at,cost)??SCurrent(evidence,tape,market,at,cost,0,out _,valuationOnly:true);
                    var info=panel.State(open.Quote.Symbol,bar.CloseAt,at);
                    decimal? side=current is null?null:open.Side>0?current.Bid:current.Ask;
                    string? missing=contract is null?"CONTRACT_UNKNOWN":current is null?"CURRENT_MONEY_UNKNOWN":
                        info is null?"CLOSED_BAR_INFORMATION_UNKNOWN":
                        open.Side*(side!.Value-open.Stop)<=0m||open.Side*(open.Target-side.Value)<=0m?"PROTECTION_ALREADY_CROSSED":
                        contract.MinimumUnits<=0m||contract.VolumeStepUnits<=0m||open.Units<contract.MinimumUnits||
                        open.Units/contract.VolumeStepUnits!=decimal.Truncate(open.Units/contract.VolumeStepUnits)?"CONTRACT_VOLUME_UNKNOWN":null;
                    foreach(int h in new[]{1,2})
                    {
                        var actions=new List<RAction>();
                        if(missing is null)
                        {
                            var state=new NativeObservedHeldState(open.Id,open.Quote.Symbol,open.Side,open.Units,open.Price,
                                open.At,bar.CloseAt,at,current!,contract!.MinimumUnits,contract.VolumeStepUnits,spec.SourceSha256);
                            var first=RResolve(input,market,evidence,tape,clocks,open,at,at+h*InfoHour,cost,true);
                            var rest=RResolve(input,market,evidence,tape,clocks,open,at,at+h*InfoHour,cost,false);
                            string key=NativeActionTargets.Hash(new {Recipe=RemainingLabelStudy,state.Symbol,state.Side,state.Units,
                                Minimum=state.MinimumUnits,Step=state.UnitStep,HorizonHours=h,Cost=cost});
                            void Label(decimal close,decimal residual)
                            {
                                string identity=NativeActionTargets.Hash(new {Study=IntrahourManagementStudy,spec.SourceSha256,policy,cost,
                                    open.Id,At=at,HorizonHours=h,Close=close,Residual=residual});
                                var a=RLabel(state,open,market,funding,cost,h,close,residual,first,rest,key,identity);
                                actions.Add(a);
                                if(a.Label is not { } l)return;
                                (decimal Move,decimal Fee) Money(LedgerQuote? q,decimal units)
                                {
                                    if(units==0m)return(0m,0m);
                                    decimal exit=NativeExecutableEconomics.ExitPrice(open.Side>0?q!.Bid:q!.Ask,open.Side,q!.LiquidationSlippagePerSide!.Value);
                                    return(NativeFundedLedger.ConvertQuote(q,open.Side*units*(exit-open.Price)),NativeFundedLedger.Fee(q,units,-open.Side));
                                }
                                var now=Money(current,open.Units);var one=Money(first.Quote,close);var two=Money(rest.Quote,residual);
                                decimal incremental=one.Move-one.Fee+two.Move-two.Fee-now.Move+now.Fee;
                                if(Math.Abs(incremental-l.IncrementalPriceAndExitCosts)>1e-12m)
                                    throw new InvalidDataException("RECOVERED_MANAGEMENT_OPERAND_RECONCILIATION");
                                operands.Add(new {policy,Cost=cost,Symbol=state.Symbol,state.Side,HorizonHours=h,l.Identity,l.ComparisonKey,
                                    Position=NativeActionTargets.Hash(open.Id),l.Origin,l.DecisionAt,l.AvailableAt,l.Action,l.ClosedUnits,l.ResidualUnits,
                                    OriginalUnits=open.Units,l.FirstExitAt,l.ResidualExitAt,
                                    CurrentMovementEur=now.Move,CurrentExitFeeEur=now.Fee,
                                    FirstMovementEur=one.Move,FirstExitFeeEur=one.Fee,ResidualMovementEur=two.Move,ResidualExitFeeEur=two.Fee,
                                    l.CurrentLiquidationIncrement,l.IncrementalPriceAndExitCosts,l.FutureSignedFunding,l.IncrementalNet,
                                    l.FirstExitReason,l.ResidualExitReason,BookedEntryCostsRecharged=false,
                                    ConditionalModelLabel=true,CommonCompetingCapitalKnown=false,HistoricalBrokerMoneyCertified=false});
                            }
                            Label(open.Units,0m);Label(0m,open.Units);
                            decimal min=decimal.Ceiling(contract.MinimumUnits/contract.VolumeStepUnits)*contract.VolumeStepUnits;
                            for(decimal close=min;open.Units-close>=contract.MinimumUnits;close+=contract.VolumeStepUnits)
                                Label(close,open.Units-close);
                        }
                        decisions.Add(new(spec.Label,policy,cost,open.Id,open.Quote.Symbol,open.Side,open.At,bar.CloseAt,at,h,open.Units,
                            contract?.MinimumUnits,contract?.VolumeStepUnits,open.Price,open.Stop,open.Target,side,info?.Features,
                            missing??"ACTION_DOMAIN_EVALUATED",actions.ToArray()));
                    }
                }
            }
            var all=decisions.SelectMany(d=>d.Actions).ToArray();var learning=IntrahourLearn(decisions.ToArray(),history.ToArray());
            File.WriteAllBytes(Path.Combine(output,"raw",policy+"-S"+cost+".json"),JsonSerializer.SerializeToUtf8Bytes(decisions,Json));
            File.WriteAllBytes(Path.Combine(output,"raw",policy+"-S"+cost+"-prequential.json"),JsonSerializer.SerializeToUtf8Bytes(learning.Scores,Json));
            reports.Add(new{Policy=policy,Cost=cost,OpenedPositions=opens,HeldIntrahourReviewStates=reviews,PendingReviewsExcluded=pendingReviews,MissingClosedH1Context=missingContext,
                DistinctPositionDecisionClocks=decisions.Select(d=>(d.PositionIdentity,d.At)).Distinct().Count(),
                DiagnosticHorizonRows=decisions.Count,DistinctClosedH1Origins=decisions.Select(d=>d.Origin).Distinct().Count(),ConditionalActions=all.Length,
                FundedLabels=all.Count(a=>a.Label?.IncrementalNet is not null),
                FundedReduceLabels=all.Count(a=>a.Label?.IncrementalNet is not null&&a.ClosedUnits>0m&&a.ResidualUnits>0m),
                PriceOnlyLabels=all.Count(a=>a.Label is not null&&a.Label.IncrementalNet is null),
                UnsupportedActions=all.Count(a=>a.Label is null),ByStatus=all.GroupBy(a=>a.Status).ToDictionary(g=>g.Key,g=>g.Count()),
                StateStatus=decisions.GroupBy(d=>d.Status).ToDictionary(g=>g.Key,g=>g.Count()),
                Prequential=learning.Metrics,HistoricalBank=learning.Bank,OriginalAcceptedBookReplayed=false});
            File.WriteAllBytes(Path.Combine(output,"partial-books.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=IntrahourManagementStudy,Books=reports,CompleteStudy=false},Json));
        }
        XWriteShards(output,"realized-operands",operands);
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=IntrahourManagementStudy,SourceSha256=spec.SourceSha256,ManifestSha256=FactorialFileSha(manifestPath),Books=reports,
            CompleteStudy=true,ProjectionVersion="MXM_REALIZED_REMAINING_OPERANDS_V1",FeatureAvailability="INDEPENDENT_V2",
            LabelsAreConditionalNotForecasts=true,OriginalDecisionBooksReplayed=false,
            IntrahourReviewStepMs=300000,PreviouslyEvaluatedWholeHourClocksExcluded=true,
            StatisticalOriginMass="H1_CLOSED_ORIGIN_AND_DAY_NOT_REVIEW_CLOCK_COUNT",OriginalHistoricalLabelsRegenerated=false,
            CapitalOpportunityPriceKnown=false,FullEconomicManagementEffectCertified=false,LegacyTwelveDomainsClosed=false,
            ContinuousDrawdownCertified=false,HistoricalBrokerConversionCertified=false,Orders=0,SourceBrokerRequests=0,
            CloudActivated=false,IndependentConfirmation=false},Json));
        return 0;
    }
    sealed record IntrahourPairItem(string Source,string Symbol,int Cost,int Horizon,NativePooledRemainingState State,NativePooledRemainingFeedback? Feedback);
    sealed record IntrahourPairScore(string Identity,string Symbol,int Cost,int Horizon,long At,string Info,
        NativePooledRemainingEstimate? Estimate,decimal? ActualAdvantage,long? ActualAvailableAt);
    static IntrahourPairItem[] IntrahourBuild(RDecision[] rows)
    {
        var items=new List<IntrahourPairItem>();
        foreach(var r in rows.Where(r=>r.Status=="ACTION_DOMAIN_EVALUATED"&&r.ClosedBarFeatures is not null))
        {
            decimal span=Math.Abs(r.Target-r.Stop);
            if(span<=0m||r.CurrentExitSide is not decimal now||r.EntryPrice is not decimal entry)continue;
            string key=NativeActionTargets.Hash(new {Recipe=RemainingLabelStudy,r.Symbol,r.Side,Units=r.OriginalUnits,
                Minimum=r.MinimumUnits,Step=r.UnitStep,HorizonHours=r.HorizonHours,Cost=r.Cost});
            var close=r.Actions.FirstOrDefault(x=>x.ResidualUnits==0m)?.Label;
            foreach(var alt in r.Actions.Where(x=>x.ResidualUnits>0m))
            {
                string identity=NativeActionTargets.Hash(new {r.Source,r.Cost,r.Symbol,r.Side,r.OpenedAt,r.At,r.HorizonHours,
                    r.OriginalUnits,r.MinimumUnits,r.UnitStep,r.EntryPrice,r.Stop,r.Target,alt.ResidualUnits});
                var state=new NativeRemainingPairState(identity,r.PositionIdentity,key,r.Origin,r.At,r.OriginalUnits,
                    alt.ResidualUnits,new[]{r.Side*(now-r.Stop)/span,r.Side*(now-entry)/span,(r.At-r.OpenedAt)/3600000m},r.ClosedBarFeatures!);
                var feedback=close is not null&&alt.Label is { } label?NativeRemainingPairFeedback.FromLabels(state,close,label):null;
                if(close is not null&&alt.Label is not null&&(close.ComparisonKey!=key||alt.Label.ComparisonKey!=key))
                    throw new InvalidDataException("INTRAHOUR_COMPARISON_KEY");
                var pooled=new NativePooledRemainingState(r.Source,state);
                items.Add(new(r.Source,r.Symbol,r.Cost,r.HorizonHours,pooled,feedback is null?null:
                    new(pooled,feedback.AvailableAt,feedback.CloseNet,feedback.AlternativeNet)));
            }
        }
        return items.ToArray();
    }
    static IntrahourPairItem[] IntrahourDeduplicate(IntrahourPairItem[] input,out int duplicates,out int conflicts)
    {
        duplicates=0;conflicts=0;var result=new List<IntrahourPairItem>();
        foreach(var g in input.GroupBy(x=>(x.Source,x.State.State.Identity)))
        {
            var a=g.First();var b=a.Feedback;duplicates+=g.Count()-1;
            bool Same(IntrahourPairItem x)=>x.State.State.GeometryContext.SequenceEqual(a.State.State.GeometryContext)&&
                x.State.State.MarketContext.SequenceEqual(a.State.State.MarketContext)&&
                ((b is null&&x.Feedback is null)||(b is not null&&x.Feedback is { } f&&
                    b.AvailableAt==f.AvailableAt&&b.CloseNet==f.CloseNet&&b.AlternativeNet==f.AlternativeNet));
            if(g.Any(x=>!Same(x))){conflicts++;continue;}
            result.Add(a);
        }
        return result.OrderBy(x=>x.State.State.Origin).ThenBy(x=>x.State.State.Identity,StringComparer.Ordinal).ToArray();
    }
    static (IntrahourPairScore[] Scores,object Metrics,object Bank) IntrahourLearn(RDecision[] target,RDecision[] historical)
    {
        var targets=IntrahourBuild(target);var input=IntrahourBuild(historical).Concat(targets).ToArray();
        var bank=IntrahourDeduplicate(input,out int dup,out int conflicts);
        var by=bank.Where(x=>x.Feedback is not null).GroupBy(x=>(x.Source,x.State.State.ComparisonKey,x.State.State.AlternativeResidualUnits))
            .ToDictionary(g=>g.Key,g=>g.Select(x=>x.Feedback!).ToArray());
        var scores=new List<IntrahourPairScore>();
        foreach(var item in targets)
        foreach(var mode in new[]{NativeEconomicActionInformation.Local,NativeEconomicActionInformation.Relational})
        {
            var key=(item.Source,item.State.State.ComparisonKey,item.State.State.AlternativeResidualUnits);
            var prior=by.GetValueOrDefault(key)??Array.Empty<NativePooledRemainingFeedback>();
            var fit=NativePooledRemainingLearning.Estimate(prior,item.State,mode);
            if(fit is not null&&fit.LatestAvailableAt>=item.State.State.DecisionAt)
                throw new InvalidDataException("INTRAHOUR_FUTURE_FEEDBACK");
            scores.Add(new(item.State.State.Identity,item.Symbol,item.Cost,item.Horizon,item.State.State.DecisionAt,
                mode.ToString(),fit,item.Feedback?.Advantage,item.Feedback?.AvailableAt));
        }
        object Metrics(IntrahourPairScore[] s)
        {
            var both=s.Where(x=>x.Estimate is not null&&x.ActualAdvantage.HasValue).ToArray();
            decimal Sq(decimal x)=>x*x;
            return new{Rows=s.Length,Forecasts=s.Count(x=>x.Estimate is not null),KnownActual=s.Count(x=>x.ActualAdvantage.HasValue),
                MatchedForecastAndActual=both.Length,
                PriorMse=both.Length==0?(decimal?)null:both.Average(x=>Sq(x.Estimate!.Prior.Advantage-x.ActualAdvantage!.Value)),
                GeometryMse=both.Length==0?(decimal?)null:both.Average(x=>Sq(x.Estimate!.Geometry.Advantage-x.ActualAdvantage!.Value)),
                ContextMse=both.Length==0?(decimal?)null:both.Average(x=>Sq(x.Estimate!.Context.Advantage-x.ActualAdvantage!.Value)),
                ContextVsPriorSignChanges=both.Count(x=>(x.Estimate!.Prior.Advantage>0m)!=(x.Estimate.Context.Advantage>0m)),
                PriorIsolatedAdvantage=both.Where(x=>x.Estimate!.Prior.Advantage>0m).Sum(x=>x.ActualAdvantage!.Value),
                ContextIsolatedAdvantage=both.Where(x=>x.Estimate!.Context.Advantage>0m).Sum(x=>x.ActualAdvantage!.Value),
                NotPortfolioProfit=true,StatisticalIndependenceCertified=false,CapitalOpportunityPriceKnown=false};
        }
        return(scores.ToArray(),scores.GroupBy(x=>(x.Symbol,x.Info,x.Horizon)).Select(g=>new{g.Key.Symbol,g.Key.Info,g.Key.Horizon,
            Results=Metrics(g.ToArray())}).ToArray(),
            new{InputAppearances=input.Length,Duplicates=dup,ConflictingPhysicalKeysExcluded=conflicts,UniqueStates=bank.Length,
                KnownFeedback=bank.Count(x=>x.Feedback is not null),MinimumOrigins=24,MinimumDays=5,
                OriginMass="H1_CLOSED_ORIGIN",TargetPredictionsOnly=true,HistoricalLabelsRegenerated=false});
    }
    public static int IntrahourPoolProof()
    {
        var s=new NativeRemainingPairState("I","P","K",1,2,2m,2m,new[]{0m,0m,0m},new decimal?[]{0m,0m,0m,0m,0m,0m,0m,0m,0m});
        var p=new NativePooledRemainingState("S",s);var f=new NativePooledRemainingFeedback(p,3,1m,2m);
        var row=new IntrahourPairItem("S","X",0,1,p,f);
        if(IntrahourDeduplicate(new[]{row,row},out int duplicate,out int conflict).Length!=1||duplicate!=1||conflict!=0||
            IntrahourDeduplicate(new[]{row,row with{Feedback=f with{AlternativeNet=3m}}},out _,out conflict).Length!=0||conflict!=1)
            throw new InvalidDataException("INTRAHOUR_PHYSICAL_DUPLICATE_OR_CONFLICT_PROOF");
        Console.WriteLine("INTRAHOUR_EXACT_PHYSICAL_DEDUP_AND_CONFLICT_REFUSAL_PASS");return RemainingActionLabelProof();
    }

}
