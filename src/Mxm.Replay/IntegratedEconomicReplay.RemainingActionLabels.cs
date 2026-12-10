using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string RemainingLabelStudy="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1";
    const string AdaptiveRemainingLabelStudy="OWNER_NATIVE_ADAPTIVE_FUNDED_REMAINING_LABELS_1";
    const string AdaptiveFrozenRevision="1b15c61045d54656821fd8f8b1a9bf2f61329d9d";
    sealed record RManifest(SSource[] Sources,string FrozenDirectory,string Study,string? FrozenRevision=null);
    sealed record RFill(string Id,string Kind,long At,decimal Price,int Side,decimal Units,
        decimal Stop,decimal Target,long RequestedAt,LedgerQuote Quote);
    sealed record RUnresolved(string Id,long OpenAt,long CloseRequestedAt);
    sealed record RBook(string Policy,int Cost,RFill[] Fills,RUnresolved[] Unresolved);
    sealed record RExit(LedgerQuote? Quote,long RequestedAt,string Reason,bool NativeStop);
    sealed record RAction(decimal ClosedUnits,decimal ResidualUnits,string Status,NativeObservedRemainingLabel? Label);
    sealed record RDecision(string Source,string Policy,int Cost,string PositionIdentity,string Symbol,int Side,
        long OpenedAt,long Origin,long At,int HorizonHours,decimal OriginalUnits,decimal? MinimumUnits,decimal? UnitStep,
        decimal? EntryPrice,decimal Stop,decimal Target,decimal? CurrentExitSide,decimal?[]? ClosedBarFeatures,
        string Status,RAction[] Actions);

    // Independent conditional exit recipe, using only the actual later quote
    // path for labels. No original close timestamp or outcome enters it.
    // Diagnostic horizon is a registered label boundary, not a runtime rule.
    static RExit RResolve(EerInput input,EerMarket market,EerEvidence evidence,EerProtectionTape tape,
        long[] clocks,RFill open,long at,long horizon,int cost,bool immediate)
    {
        long request=immediate?at:0L,native=0L,previous=at;string reason=immediate?"REQUEST_CLOSE_LATER_GRID":"";
        int start=Array.BinarySearch(clocks,at);start=start>=0?start+1:~start;
        for(int i=start;i<clocks.Length&&clocks[i]<input.End;i++)
        {
            long through=clocks[i];
            if(native==0)
            {
                var touch=tape.FirstSideThreshold(open.Quote.Symbol,open.Side>0,open.Side>0,open.Stop,previous+1,through);
                if(touch is not null)
                {
                    if(!touch.CoverageComplete||touch.AmbiguousTimestamp)
                        return new(null,0,"STOP_ORDER_OR_COVERAGE_UNKNOWN",false);
                    native=touch.At;request=native;reason="NATIVE_STOP_LATER_QUOTE";
                }
                else if(!tape.ActionSideCoverage(open.Quote.Symbol,open.Side,previous+1,through))
                    return new(null,0,"PROTECTION_PATH_INCOMPLETE",false);
            }
            if(native>0)
            {
                foreach(long stamp in tape.ObservedQuoteClocks(open.Quote.Symbol,Math.Max(native+1,previous+1),through))
                    if(SCurrent(evidence,tape,market,stamp,cost,open.Side,out _,heldExit:true) is { } raw)
                        return new(raw,request,reason,true);
            }
            var grid=NCurrent(evidence,market,through,cost,open.Side,heldExit:true)??
                SCurrent(evidence,tape,market,through,cost,open.Side,out _,heldExit:true);
            if(request>0&&through>request&&grid is not null)return new(grid,request,reason,native>0);
            if(request==0&&grid is not null)
            {
                string? why=NativeActionTargets.CloseReason(open.Side,open.Side>0?grid.Bid:grid.Ask,
                    open.Stop,open.Target,false,through,horizon);
                if(why is not null){request=through;reason=why;}
            }
            previous=through;
        }
        return new(null,request,"NO_SUPPORTED_LATER_EXIT",native>0);
    }
    static RAction RLabel(NativeObservedHeldState state,RFill open,EerMarket market,EerEvidence funding,
        int cost,int horizon,decimal close,decimal residual,RExit first,RExit rest,string key,string identity)
    {
        string action=residual==0m?"CLOSE":close==0m?"HOLD":"REDUCE";
        if(close>0m&&first.Quote is null)return new(close,residual,"CLOSE_LEG/"+first.Reason,null);
        if(residual>0m&&rest.Quote is null)return new(close,residual,"RESIDUAL_LEG/"+rest.Reason,null);
        if(close>0m&&residual>0m&&(first.NativeStop||rest.RequestedAt<=first.Quote!.At||
            rest.Quote!.At<=first.Quote!.At))
            return new(close,residual,"REDUCTION_PREEMPTED_OR_ORDER_UNRESOLVED",null);
        decimal? Funding(decimal units,LedgerQuote? exit)
        {
            if(units==0m)return 0m;
            var terms=market.Market.DatedDevelopment!;
            try
            {
                var amount=Financing(terms,state.DecisionAt,exit!.At,state.Side,units,
                    t=>funding.Charge(state.Symbol,terms.Contract.QuoteAsset,t),open.At);
                return amount<0m?amount*(1m+cost/2m):amount;
            }
            catch(ArgumentException){return null;}
        }
        var label=NativeRemainingObservedSettlement.Settle(state,identity,key,close,residual,
            close==0m?null:first.Quote,residual==0m?null:rest.Quote,
            Funding(close,first.Quote),Funding(residual,rest.Quote),
            close==0m?"":first.Reason,residual==0m?"":rest.Reason,true);
        return new(close,residual,label is null?"MONETARY_IDENTITY_UNSUPPORTED":
            label.IncrementalNet is null?"FUNDING_UNRESOLVED":
            close>0m&&first.NativeStop?"SUPPORTED_NATIVE_STOP_PREEMPTION":"SUPPORTED_CONDITIONAL_"+action,label);
    }

    sealed record RPairScore(string Identity,long At,int HorizonHours,decimal ResidualUnits,string Information,
        NativeRemainingPairEstimate? Estimate,decimal? ActualAdvantage,long? ActualAvailableAt);
    static (RPairScore[] Scores,object Metrics) RLearn(RDecision[] rows)
    {
        var states=new List<(NativeRemainingPairState State,RDecision Row,NativeRemainingPairFeedback? Feedback)>();
        foreach(var row in rows.Where(r=>r.Status=="ACTION_DOMAIN_EVALUATED"&&r.ClosedBarFeatures is not null))
        {
            decimal span=Math.Abs(row.Target-row.Stop);
            if(span<=0m||row.CurrentExitSide is not decimal now||row.EntryPrice is not decimal entry)continue;
            var key=NativeActionTargets.Hash(new {Recipe=RemainingLabelStudy,row.Symbol,row.Side,Units=row.OriginalUnits,
                Minimum=row.MinimumUnits,Step=row.UnitStep,HorizonHours=row.HorizonHours,Cost=row.Cost});
            var close=row.Actions.FirstOrDefault(x=>x.ResidualUnits==0m)?.Label;
            foreach(var alternative in row.Actions.Where(x=>x.ResidualUnits>0m))
            {
                var id=NativeActionTargets.Hash(new {row.Source,row.Policy,row.Cost,row.PositionIdentity,row.At,row.HorizonHours,alternative.ResidualUnits});
                var state=new NativeRemainingPairState(id,row.PositionIdentity,key,row.Origin,row.At,row.OriginalUnits,alternative.ResidualUnits,
                    new[]{row.Side*(now-row.Stop)/span,row.Side*(now-entry)/span,(row.At-row.OpenedAt)/3600000m},row.ClosedBarFeatures!);
                var feedback=close is not null&&alternative.Label is { } label?
                    NativeRemainingPairFeedback.FromLabels(state,close,label):null;
                // The key is reconstructed even when the outcome is unknown.
                // A supported pair with a different key is an identity defect.
                if(close is not null&&alternative.Label is not null&&
                    (close.ComparisonKey!=key||alternative.Label.ComparisonKey!=key))
                    throw new InvalidDataException("REMAINING_LEARNING_COMPARISON_KEY");
                states.Add((state,row,feedback));
            }
        }
        var banks=states.Where(x=>x.Feedback is not null).Select(x=>x.Feedback!)
            .GroupBy(x=>(x.State.ComparisonKey,x.State.AlternativeResidualUnits))
            .ToDictionary(g=>g.Key,g=>g.ToArray());
        var scores=new List<RPairScore>();
        foreach(var item in states)
        foreach(var mode in new[]{NativeEconomicActionInformation.Local,NativeEconomicActionInformation.Relational})
        {
            var key=(item.State.ComparisonKey,item.State.AlternativeResidualUnits);
            var prior=banks.GetValueOrDefault(key)??Array.Empty<NativeRemainingPairFeedback>();
            var estimate=NativeRemainingActionLearning.Estimate(prior,item.State,mode);
            if(estimate is not null&&estimate.LatestAvailableAt>=item.State.DecisionAt)
                throw new InvalidDataException("REMAINING_LEARNING_FUTURE_OUTCOME");
            scores.Add(new(item.State.Identity,item.State.DecisionAt,item.Row.HorizonHours,item.State.AlternativeResidualUnits,
                mode.ToString(),estimate,item.Feedback?.Advantage,item.Feedback?.AvailableAt));
        }
        object Metrics(IEnumerable<RPairScore> group)
        {
            var g=group.ToArray();var both=g.Where(x=>x.Estimate is not null&&x.ActualAdvantage.HasValue).ToArray();
            decimal Sq(decimal x)=>x*x;
            return new{Rows=g.Length,Forecasts=g.Count(x=>x.Estimate is not null),
                ActualPairKnown=g.Count(x=>x.ActualAdvantage.HasValue),ComparableForecastAndActual=both.Length,
                MatchedPriorMse=both.Length==0?(decimal?)null:both.Average(x=>Sq(x.Estimate!.MatchedPrior.MeanAdvantage-x.ActualAdvantage!.Value)),
                ContextualMse=both.Length==0?(decimal?)null:both.Average(x=>Sq(x.Estimate!.Contextual.MeanAdvantage-x.ActualAdvantage!.Value)),
                DecisionChanges=both.Count(x=>(x.Estimate!.MatchedPrior.MeanAdvantage>0m)!=(x.Estimate.Contextual.MeanAdvantage>0m)),
                PriorIsolatedAdvantage=both.Where(x=>x.Estimate!.MatchedPrior.MeanAdvantage>0m).Sum(x=>x.ActualAdvantage!.Value),
                ContextualIsolatedAdvantage=both.Where(x=>x.Estimate!.Contextual.MeanAdvantage>0m).Sum(x=>x.ActualAdvantage!.Value),
                NotPortfolioProfit=true,MatchedSupport=true,CapitalOpportunityPriceKnown=false};
        }
        return (scores.ToArray(),scores.GroupBy(x=>(x.Information,x.HorizonHours))
            .Select(g=>new{g.Key.Information,g.Key.HorizonHours,Results=Metrics(g)}).ToArray());
    }

    public static int RunRemainingActionSourceLabels(string manifestPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<RManifest>(File.ReadAllBytes(manifestPath),Json)!;
        bool adaptive=manifest.Study==AdaptiveRemainingLabelStudy;
        if((!adaptive&&manifest.Study!=RemainingLabelStudy)||manifest.Sources.Length!=2||
            adaptive&&manifest.FrozenRevision!=AdaptiveFrozenRevision)
            throw new InvalidDataException("REMAINING_LABEL_REGISTERED_SCOPE");
        string[] policies=adaptive?new[]{"ADAPTIVE_DOMAIN_VOLUME_REGIME_COMPONENT_UTILITY_RISK"}:
            (from model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"}
             from variant in new[]{"RISK","UTILITY_RISK"} select model+"_"+variant).ToArray();
        Directory.CreateDirectory(output);var reports=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("REMAINING_LABEL_SOURCE_HASH");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)));
            var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
            var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(t=>t).ToArray();
            foreach(string policy in policies)
            foreach(int cost in new[]{0,2})
            {
                var book=JsonSerializer.Deserialize<RBook>(File.ReadAllBytes(Path.Combine(manifest.FrozenDirectory,spec.Label,"book-"+policy+"-S"+cost+".json")),Json)!;
                if(book.Policy!=policy||book.Cost!=cost)throw new InvalidDataException("REMAINING_LABEL_BOOK_IDENTITY");
                var closed=book.Fills.Where(x=>x.Kind=="CLOSE_FILL").ToDictionary(x=>x.Id,StringComparer.Ordinal);
                var unresolved=book.Unresolved.ToDictionary(x=>x.Id,StringComparer.Ordinal);
                var rows=new List<RDecision>();int openCount=0,heldStates=0,pendingStates=0;
                foreach(var open in book.Fills.Where(x=>x.Kind=="OPEN_FILL"))
                {
                    openCount++;
                    if(!closed.TryGetValue(open.Id,out var priorClose)&&!unresolved.ContainsKey(open.Id))
                        throw new InvalidDataException("REMAINING_LABEL_POSITION_ROSTER");
                    var market=markets[open.Quote.Symbol];
                    var contract=market.Market.DatedDevelopment?.Contract;
                    long until=priorClose?.At??input.End;
                    long pending=priorClose?.RequestedAt??unresolved.GetValueOrDefault(open.Id)?.CloseRequestedAt??0L;
                    // The frozen historical trajectory is used only to identify
                    // positions actually held as of each review clock; its later
                    // execution is never the HOLD outcome label.
                    foreach(var bar in market.Market.H1.Where(b=>b.CloseAt+EurOffset>open.At&&b.CloseAt+EurOffset<until))
                    {
                        long at=bar.CloseAt+EurOffset;heldStates++;
                        if(pending>0&&pending<=at){pendingStates++;continue;}
                        var current=NCurrent(evidence,market,at,cost)??SCurrent(evidence,tape,market,at,cost,0,out _,valuationOnly:true);
                        var information=panel.State(open.Quote.Symbol,bar.CloseAt,at);
                        decimal? currentSide=current is null?null:open.Side>0?current.Bid:current.Ask;
                        string? missing=contract is null?"CONTRACT_UNKNOWN":current is null?"CURRENT_MONEY_UNKNOWN":
                            information is null?"CLOSED_BAR_INFORMATION_UNKNOWN":
                            open.Side*(currentSide!.Value-open.Stop)<=0m||open.Side*(open.Target-currentSide.Value)<=0m?"PROTECTION_ALREADY_CROSSED":
                            contract.MinimumUnits<=0m||contract.VolumeStepUnits<=0m||open.Units<contract.MinimumUnits||
                            open.Units/contract.VolumeStepUnits!=decimal.Truncate(open.Units/contract.VolumeStepUnits)?"CONTRACT_VOLUME_UNKNOWN":null;
                        foreach(int h in new[]{1,2})
                        {
                            var actions=new List<RAction>();
                            if(missing is null)
                            {
                                var state=new NativeObservedHeldState(open.Id,open.Quote.Symbol,open.Side,open.Units,open.Price,
                                    open.At,bar.CloseAt,at,current!,contract!.MinimumUnits,contract.VolumeStepUnits,spec.SourceSha256);
                                long horizon=at+h*InfoHour;
                                var first=RResolve(input,market,evidence,tape,clocks,open,at,horizon,cost,true);
                                var rest=RResolve(input,market,evidence,tape,clocks,open,at,horizon,cost,false);
                                var key=NativeActionTargets.Hash(new {Recipe=RemainingLabelStudy,state.Symbol,state.Side,state.Units,
                                    Minimum=state.MinimumUnits,Step=state.UnitStep,HorizonHours=h,Cost=cost});
                                void Label(decimal close,decimal residual)
                                {
                                    var id=NativeActionTargets.Hash(new{spec.SourceSha256,policy,cost,open.Id,At=at,HorizonHours=h,Close=close,Residual=residual});
                                    actions.Add(RLabel(state,open,market,funding,cost,h,close,residual,first,rest,key,id));
                                }
                                Label(open.Units,0m);Label(0m,open.Units);
                                decimal step=contract.VolumeStepUnits,min=contract.MinimumUnits;
                                decimal smallest=decimal.Ceiling(min/step)*step;
                                for(decimal close=smallest;open.Units-close>=min;close+=step)
                                    Label(close,open.Units-close);
                            }
                            rows.Add(new(spec.Label,policy,cost,open.Id,open.Quote.Symbol,open.Side,open.At,bar.CloseAt,at,h,
                                open.Units,contract?.MinimumUnits,contract?.VolumeStepUnits,open.Price,open.Stop,open.Target,
                                currentSide,information?.Features,missing??"ACTION_DOMAIN_EVALUATED",actions.ToArray()));
                        }
                    }
                }
                string file=spec.Label+"-"+policy+"-S"+cost+".json";
                File.WriteAllBytes(Path.Combine(output,file),JsonSerializer.SerializeToUtf8Bytes(rows,Json));
                var learned=RLearn(rows.ToArray());
                string learningFile=spec.Label+"-"+policy+"-S"+cost+"-prequential.json";
                File.WriteAllBytes(Path.Combine(output,learningFile),JsonSerializer.SerializeToUtf8Bytes(learned.Scores,Json));
                var all=rows.SelectMany(x=>x.Actions).ToArray();
                var paired=rows.Select(x=>(Close:x.Actions.FirstOrDefault(a=>a.ResidualUnits==0m)?.Label,
                    Hold:x.Actions.FirstOrDefault(a=>a.ClosedUnits==0m)?.Label))
                    .Where(x=>x.Close?.IncrementalNet is not null&&x.Hold?.IncrementalNet is not null).ToArray();
                var distinct=rows.Select(x=>(x.PositionIdentity,x.At)).Distinct().Count();
                reports.Add(new{Source=spec.Label,Policy=policy,Cost=cost,OpenFills=openCount,ActualHeldReviewStates=heldStates,
                    PendingCloseReviewStatesExcluded=pendingStates,DistinctReviewStates=distinct,DiagnosticHorizonRows=rows.Count,
                    DomainSupported=rows.Count(x=>x.Status=="ACTION_DOMAIN_EVALUATED"),
                    ContractReductionVolumeRows=rows.Count(x=>x.Actions.Any(a=>a.ClosedUnits>0m&&a.ResidualUnits>0m)),
                    Actions=all.Length,FundedLabels=all.Count(x=>x.Label?.IncrementalNet is not null),
                    PriceOnlyLabels=all.Count(x=>x.Label is not null&&x.Label.IncrementalNet is null),
                    UnsupportedActions=all.Count(x=>x.Label is null),
                    ByStatus=all.GroupBy(x=>x.Status).ToDictionary(g=>g.Key,g=>g.Count()),
                    StateStatus=rows.GroupBy(x=>x.Status).ToDictionary(g=>g.Key,g=>g.Count()),
                    PairedHoldCloseRows=paired.Length,
                    ConditionalHoldBetter=paired.Count(x=>x.Hold!.IncrementalNet>x.Close!.IncrementalNet),
                    ConditionalCloseBetter=paired.Count(x=>x.Close!.IncrementalNet>x.Hold!.IncrementalNet),
                    ConditionalEqual=paired.Count(x=>x.Close!.IncrementalNet==x.Hold!.IncrementalNet),
                    MeanPairedHoldMinusClose=paired.Length==0?(decimal?)null:paired.Average(x=>x.Hold!.IncrementalNet!.Value-x.Close!.IncrementalNet!.Value),
                    RowFile=file,PrequentialFile=learningFile,PrequentialMetrics=learned.Metrics,
                    NoCounterfactualPortfolioProfitClaimed=true});
            }
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=manifest.Study,ManifestSha256=FactorialFileSha(manifestPath),Books=reports,
            FrozenCommit=adaptive?AdaptiveFrozenRevision:"c567ee491a321b7c730650254f45aecb0aa03f82",OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,
            ConditionalLabelsOnly=true,IndependentConfirmation=false,ContinuousDrawdownCertified=false,
            CapitalOpportunityPriceKnown=false,FullEconomicManagementEffectCertified=false,
            Orders=0,SourceBrokerRequests=0,CloudActivated=false},Json));return 0;
    }

    public static int RemainingActionLabelProof()
    {
        LedgerQuote Q(long at,decimal bid)=>new("X",at,bid,bid+1m,1m,1m,.1m,1m,2m){LiquidationSlippagePerSide=0m};
        var s=new NativeObservedHeldState("P","X",1,4m,100m,100L,900L,1000L,Q(1000,98m),1m,1m,"SYNTHETIC");
        NativeObservedRemainingLabel? Label(decimal? funding,long at=1200L,bool complete=true)=>
            NativeRemainingObservedSettlement.Settle(s,"R","K",2m,2m,Q(1100,98m),Q(at,104m),0m,funding,"FIRST","REST",complete);
        var label=Label(-1m);
        if(label is not {IncrementalNet:10m,IncrementalPriceAndExitCosts:11m,AvailableAt:1200L}||
            label.MatureAt(1200L)||!label.MatureAt(1201L)||Label(null) is not {IncrementalNet:null}||
            Label(-1m,1100L) is not null||Label(-1m,1200L,false) is not null)
            throw new InvalidDataException("REMAINING_OBSERVED_LABEL_PROOF");
        const long day=86400000L;
        NativeRemainingPairState State(string id,long at,decimal geometry)=>new(id,id,"K",at-1,at,4m,2m,
            new[]{geometry,0m,0m},new decimal?[]{0m,0m,0m,0m,0m,0m,0m,0m,0m});
        var first=new NativeRemainingPairFeedback(State("A",day,0m),day+1,0m,2m);
        var second=new NativeRemainingPairFeedback(State("B",2*day,10m),2*day+1,0m,-2m);
        var future=new NativeRemainingPairFeedback(State("F",3*day-2,0m),3*day,0m,100m);
        var current=State("C",3*day,0m);
        var fit=NativeRemainingActionLearning.Estimate(new[]{first,second,future},current,NativeEconomicActionInformation.Local,2,2);
        // Equal day mass: one observation per day cannot be reweighted across
        // days; future and repeated-origin rows never inflate support.
        if(fit is not {Rows:2,DistinctOrigins:2,Days:2}||fit.LatestAvailableAt>=current.DecisionAt||
            fit.MatchedPrior.MeanAdvantage!=0m||fit.Contextual.MeanAdvantage!=0m||
            NativeRemainingActionLearning.Estimate(new[]{second,first},current,NativeEconomicActionInformation.Local,2,2)!=fit)
            throw new InvalidDataException("REMAINING_PREQUENTIAL_LEARNING_PROOF");
        Console.WriteLine("REMAINING_OBSERVED_LABEL_PROOF PASS; conditional synthetic only");return 0;
    }
}
