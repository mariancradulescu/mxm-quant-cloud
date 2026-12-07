using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string RemainingLabelStudy="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1";
    sealed record RManifest(SSource[] Sources,string FrozenDirectory,string Study);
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
                    if(SCurrent(evidence,tape,market,stamp,cost,0,out _,valuationOnly:true) is { } raw)
                        return new(raw,request,reason,true);
            }
            var grid=NCurrent(evidence,market,through,cost)??SCurrent(evidence,tape,market,through,cost,0,out _,valuationOnly:true);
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

    public static int RunRemainingActionSourceLabels(string manifestPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<RManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(manifest.Study!=RemainingLabelStudy||manifest.Sources.Length!=2)
            throw new InvalidDataException("REMAINING_LABEL_REGISTERED_SCOPE");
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
            foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
            foreach(string variant in new[]{"RISK","UTILITY_RISK"})
            foreach(int cost in new[]{0,2})
            {
                string policy=model+"_"+variant;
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
                    RowFile=file,NoCounterfactualPortfolioProfitClaimed=true});
            }
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=RemainingLabelStudy,ManifestSha256=FactorialFileSha(manifestPath),Books=reports,
            FrozenCommit="c567ee491a321b7c730650254f45aecb0aa03f82",OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,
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
            label.MatureAt(1200L)||!label.MatureAt(1201L)||Label(null)?.IncrementalNet is not null||
            Label(-1m,1100L) is not null||Label(-1m,1200L,false) is not null)
            throw new InvalidDataException("REMAINING_OBSERVED_LABEL_PROOF");
        Console.WriteLine("REMAINING_OBSERVED_LABEL_PROOF PASS; conditional synthetic only");return 0;
    }
}
