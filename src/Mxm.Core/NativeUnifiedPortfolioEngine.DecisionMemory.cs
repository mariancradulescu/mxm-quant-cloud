using System.Text.Json;

namespace Mxm.Core;

public sealed partial class NativeUnifiedPortfolioEngine
{
    NativeOriginalDecisionMemory originalDecisionMemory=new();
    readonly NativeOriginalForecastFeedback originalFeedback=new();
    readonly HashSet<string> originalOutcomeIds=new(StringComparer.Ordinal);
    readonly HashSet<string> originalGrossOutcomeIds=new(StringComparer.Ordinal);
    bool IndependentOriginalComponents=>eurDevelopmentProfile?.OriginalDecisionFeedback?.UseIndependentComponents==true;
    bool CaptureOriginalMemory=>OwnerEur&&!researchFork&&eurDevelopmentProfile?.CaptureOriginalDecisionMemory==true;
    string OriginalBookDomain=>policy+"/"+(FundingScenarioId??"AUTHENTIC_TERMS")+"/"+
        eurDevelopmentProfile?.OriginalDecisionEpochId+"/"+Sha(JsonSerializer.Serialize(eurDevelopmentProfile));
    public NativeOriginalDecisionReceipt[] OriginalDecisions=>originalDecisionMemory.Snapshot();
    public IEnumerable<NativeOriginalDecisionReceipt> ReadOriginalDecisions()=>originalDecisionMemory.ReadAll();
    public object OriginalMemoryFootprint()=>originalDecisionMemory.Footprint();
    internal NativeEurDevelopmentProfile? OriginalResearchProfile=>eurDevelopmentProfile;
    internal NativeOriginalDecisionMemory.Archive? OriginalResearchArchive=>originalDecisionMemory.CaptureArchive();
    void RestoreOriginalDecisions(NativeOriginalDecisionReceipt[]? rows,string? archive,long through,
        NativeOriginalDecisionMemory.Archive? structured=null)
    {
        if(structured is not null)
        {
            if(rows is not null||archive is not null||!CaptureOriginalMemory||eurDevelopmentProfile?.CompactOriginalDecisionMemory!=true)
                throw new ArgumentException("ORIGINAL_STRUCTURED_ARCHIVE_CHECKPOINT_BINDING");
            originalDecisionMemory=NativeOriginalDecisionMemory.RestoreArchive(structured,through,OriginalBookDomain,plans.Keys);
            return;
        }
        if(archive is not null)
        {
            if(rows is not null||!CaptureOriginalMemory||eurDevelopmentProfile?.CompactOriginalDecisionMemory!=true)
                throw new ArgumentException("ORIGINAL_ARCHIVE_CHECKPOINT_BINDING");
            originalDecisionMemory=NativeOriginalDecisionMemory.RestoreArchive(archive,through,OriginalBookDomain,plans.Keys);
            return;
        }
        if(rows is null)return;
        if(!CaptureOriginalMemory||rows.Any(r=>NativeOriginalDecisionMemory.Read(r).BookDomain!=OriginalBookDomain))
            throw new ArgumentException("ORIGINAL_DECISION_CHECKPOINT_DOMAIN");
        originalDecisionMemory=NativeOriginalDecisionMemory.Restore(rows,through);
    }
    // Hash the actual supplied market and relational information, excluding
    // broker identity/credentials. Context and full original payoff are copied
    // into the receipt; raw source bars remain in the authenticated source estate.
    Ucp1Frame? originalInformationFrame;
    string? originalInformationHash;
    string OriginalInformation(Ucp1MarketFrame market,Ucp1Frame frame)
    {
        if(!ReferenceEquals(frame,originalInformationFrame))
        {
            originalInformationHash=Sha(JsonSerializer.Serialize(new{frame.At,frame.Markets,frame.ContextualH1Sources,frame.IntermarketBreadth}));
            originalInformationFrame=frame;
        }
        return originalInformationHash!;
    }
    void RememberOriginal(NativeOriginalDecision d)
    {
        if(!CaptureOriginalMemory)return;
        if(eurDevelopmentProfile?.CompactOriginalDecisionMemory==true&&!originalDecisionMemory.IsCompacted)originalDecisionMemory.EnableCompaction();
        originalDecisionMemory.Append(d with {LedgerEventChainSha256=model.Ledger.Summary().EventChainHash});
    }
    static long? OriginalClosedAt(Ucp1MarketFrame m,long at)
        =>m.M5.Concat(m.M15).Where(b=>b.CloseAt<at).Select(b=>(long?)b.CloseAt).Max();
    void RememberOriginalAdmission(NativeEurOpportunity o,string decision,Ucp1Frame frame,
        decimal? heldMargin,decimal pendingMargin)
    {
        if(!CaptureOriginalMemory)return;
        var m=frame.Markets.Single(x=>x.Symbol==o.Symbol);
        string key="UCP1/"+policy+"/"+o.Symbol+"/"+o.Family+"/"+o.At;
        bool accepted=decision is "LONG_PENDING" or "SHORT_PENDING";
        string opportunity=key+"/"+o.Side+"/"+o.Units.ToString(System.Globalization.CultureInfo.InvariantCulture);
        RememberOriginal(new NativeOriginalDecision(OriginalBookDomain,opportunity,accepted?key:null,o.At,o.Symbol,o.Family,o.Side,
            "ADMISSION",decision,o.Units,o.ReservedRiskEur??0m,o.KnownRoundTripCostEur,
            o.NextManagementFundingCeilingEur,o.GrossTargetEur,OriginalInformation(m,frame),OriginalClosedAt(m,o.At),
            NativeOriginalPrediction.From(o.Payoff,requireExplicitTarget:IndependentOriginalComponents),o.Context)
            {Capital=new(o.EquityEur,heldMargin,pendingMargin),RiskBasis="ADMISSION_RESERVED"});
    }
    void RememberOriginalFill(Ucp1Plan plan,Ucp1MarketFrame market,Ucp1Frame frame,NativeIntegratedPlan? fill)
    {
        if(!CaptureOriginalMemory)return;
        var predictions=fill?.OriginalFillPredictions;
        var f=fill?.FundedFillForecast;
        RememberOriginal(new NativeOriginalDecision(OriginalBookDomain,plan.Id,plan.Id,frame.At,plan.Symbol,plan.Family,
            plan.Side,"FILL","FILLED",plan.Units,plan.RiskEur,fill?.OriginalFillExecutionCostEur??f?.KnownRoundTripCostEur,
            fill?.OriginalFillFundingCeilingEur??f?.FundingCeilingEur,
            fill?.InitialRewardEur,OriginalInformation(market,frame),OriginalClosedAt(market,frame.At),
            predictions?.LastOrDefault()??NativeOriginalPrediction.From(f?.Payoff,requireExplicitTarget:IndependentOriginalComponents),fill?.OriginalFillContext)
            {ContributingPredictions=predictions,RiskBasis="ACTUAL_FILL_RESERVED",Capital=fill?.OriginalFillCapital});
    }
    void RememberOriginalUnfilled(Ucp1Plan plan,Ucp1Frame frame,string reason)
    {
        if(!CaptureOriginalMemory)return;
        // A requested volume/risk is retained explicitly as an unfilled reserve.
        // It is neither an execution forecast nor a financed counterfactual.
        RememberOriginal(new NativeOriginalDecision(OriginalBookDomain,plan.Id,plan.Id,frame.At,plan.Symbol,plan.Family,
            plan.Side,"FILL","WAIT/"+reason,plan.Units,plan.RiskEur,null,null,plan.Integrated?.InitialRewardEur,
            Sha(JsonSerializer.Serialize(new{frame.At,frame.Markets,frame.ContextualH1Sources,frame.IntermarketBreadth})),
            null,null,null){RiskBasis="ADMISSION_RESERVE_UNFILLED"});
        if(originalDecisionMemory.IsCompacted)originalDecisionMemory.ReleaseEpisode(OriginalBookDomain,plan.Id);
    }
    void RememberOriginalManagement(Ucp1Plan plan,LedgerPosition held,Ucp1MarketFrame market,Ucp1Frame frame,
        NativeModelCloseInstruction? instruction,NativeOriginalPrediction? prediction)
    {
        if(!CaptureOriginalMemory)return;
        string action=instruction is null?"HOLD":instruction.Units<held.Units?"REDUCE":"CLOSE";
        RememberOriginal(new(OriginalBookDomain,plan.Id,plan.Id,frame.At,plan.Symbol,plan.Family,plan.Side,
            "MANAGEMENT",action+(instruction is null?"":"/"+instruction.Reason),held.Units,plan.RiskEur,null,null,
            null,OriginalInformation(market,frame),OriginalClosedAt(market,frame.At),prediction,null)
            {RiskBasis="HELD_PLAN_RESERVED",ManagementBasis=new(held,market.Quote,facts.Count,
                instruction?.Units??0m,!plan.FinancingUnknown&&(fundingReserves is null||!fundingReserves.IsOutstanding(held.Id)),
                !plan.CrossedUnknownHistory)});
    }
    public NativeOriginalManagementLabel[] OriginalManagementLabels(bool incrementalFundingScope=false)
    {
        var closed=trips.ToDictionary(t=>t.PositionId,StringComparer.Ordinal);
        var settled=ReconciledModelEpisodes.ToDictionary(t=>t.PositionId,StringComparer.Ordinal);
        var events=facts.Select((fact,index)=>(Index:index,Fact:fact)).GroupBy(x=>x.Fact.PositionId)
            .ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
        var exitQuotes=NativeOriginalManagementLearning.ExactExitQuotePrefix(facts);
        var labels=new List<NativeOriginalManagementLabel>();
        foreach(var receipt in originalDecisionMemory.ReadAll())
        {
            var d=NativeOriginalDecisionMemory.Read(receipt);
            if(d.Stage!="MANAGEMENT"||d.ManagementBasis is null||d.EpisodeId is null||
                !closed.TryGetValue(d.EpisodeId,out var trip)||!settled.TryGetValue(d.EpisodeId,out var reconciliation))continue;
            labels.Add(NativeOriginalManagementLearning.ReconcileIndexed(receipt,OriginalBookDomain,trip.CloseAt,
                reconciliation.AvailableAt,reconciliation.Evidence.ConditionalNetKnown&&!trip.CrossedUnknownHistory,facts.Count,
                events.GetValueOrDefault(d.EpisodeId)??Array.Empty<(int,LedgerEvent)>(),exitQuotes,incrementalFundingScope));
        }
        return labels.ToArray();
    }
    NativeOriginalFundedOutcome? ComponentOutcome(Ucp1Episode trip,Ucp1ReconciledEpisode reconciled)
    {
        var e=reconciled.Evidence;
        if(trip.EconomicEntry is null||e.ClosedGrossEur is not decimal gross||!e.ConditionalGrossKnown||
            e.ReservedRiskEur<=0m)return null;
        // Same immutable monetary fields for ingestion and readback. A
        // discrepancy is surfaced, not silently used as a different label.
        if(gross!=trip.GrossEur)return null;
        bool complete=!trip.CrossedUnknownHistory||eurDevelopmentProfile?.OriginalDecisionFeedback?.UseReconciledMonetaryWithIncompletePath==true;
        return new(OriginalBookDomain,trip.PositionId,trip.Symbol,trip.Family,trip.Side,trip.OpenAt,trip.CloseAt,
            reconciled.AvailableAt,trip.Units,trip.EconomicEntry.ReservedRiskEur,gross,
            e.ConditionalNetKnown?e.ClosedNetEur:null,complete,JsonSerializer.Serialize(e))
            {GrossAvailableAt=trip.CloseAt};
    }
    public NativeOriginalDecisionError[] OriginalForecastErrors()
    {
        var complete=ReconciledModelEpisodes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        var closed=trips.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        var scores=new List<NativeOriginalDecisionError>();
        foreach(var receipt in originalDecisionMemory.ReadAll())
        {
            var d=NativeOriginalDecisionMemory.Read(receipt);
            if(d.EpisodeId is null||!closed.TryGetValue(d.EpisodeId,out var t)||t.EconomicEntry is null)continue;
            if(IndependentOriginalComponents)
            {
                var grossOnly=GrossOnlyReconciliation(t);
                var outcome=complete.GetValueOrDefault(d.EpisodeId)??grossOnly;
                if(outcome is not null&&ComponentOutcome(t,outcome) is { } component)
                    scores.Add(NativeOriginalDecisionMemory.Score(receipt,component,true));
                continue;
            }
            if(!complete.TryGetValue(d.EpisodeId,out var r))continue;
            var e=r.Evidence;
            scores.Add(NativeOriginalDecisionMemory.Score(receipt,new(OriginalBookDomain,t.PositionId,t.Symbol,t.Family,
                t.Side,t.OpenAt,t.CloseAt,r.AvailableAt,t.Units,t.EconomicEntry.ReservedRiskEur,t.GrossEur,e.ClosedNetEur,
                e.ConditionalNetKnown&&(!t.CrossedUnknownHistory||eurDevelopmentProfile?.OriginalDecisionFeedback?.UseReconciledMonetaryWithIncompletePath==true),JsonSerializer.Serialize(e))));
        }
        return scores.ToArray();
    }
    static Ucp1ReconciledEpisode? GrossOnlyReconciliation(Ucp1Episode trip)
        =>trip.EconomicEvidence is {CompletePair:true,ConditionalGrossKnown:true,ClosedGrossEur:not null} e?
            new(trip.PositionId,trip.CloseAt,e with {ConditionalNetKnown=false,ClosedNetEur=null,RealizedNetR=null}):null;
    void RememberOriginalOutcome(Ucp1Episode trip,Ucp1ReconciledEpisode reconciled,bool grossPhase=false)
    {
        if(!CaptureOriginalMemory||trip.EconomicEntry is null)return;
        var e=reconciled.Evidence;var options=eurDevelopmentProfile?.OriginalDecisionFeedback;
        NativeOriginalFundedOutcome outcome;
        if(IndependentOriginalComponents)
        {
            if(ComponentOutcome(trip,reconciled) is not { } component)
            {Count("COMPONENT_FEEDBACK_GROSS_UNAVAILABLE_OR_MISMATCH");return;}
            if(!component.Complete)return;
            outcome=component;
        }
        else
        {
            if((trip.CrossedUnknownHistory&&options?.UseReconciledMonetaryWithIncompletePath!=true)||!e.ConditionalNetKnown)return;
            outcome=new(OriginalBookDomain,trip.PositionId,trip.Symbol,trip.Family,trip.Side,
                trip.OpenAt,trip.CloseAt,reconciled.AvailableAt,trip.Units,trip.EconomicEntry.ReservedRiskEur,
                e.ClosedGrossEur!.Value,e.ClosedNetEur,true,JsonSerializer.Serialize(e));
        }
        if(!(grossPhase?originalGrossOutcomeIds:originalOutcomeIds).Add(trip.PositionId))return;
        if(IndependentOriginalComponents&&!grossPhase&&options?.AdjustGross==true&&originalGrossOutcomeIds.Contains(trip.PositionId)&&
            options.AdjustNet==false&&options.AdjustProbability==false)
        {
            if(originalDecisionMemory.IsCompacted)originalDecisionMemory.ReleaseEpisode(OriginalBookDomain,trip.PositionId);
            return;
        }
        if(options is not null)
            foreach(var receipt in originalDecisionMemory.ForEpisode(OriginalBookDomain,trip.PositionId))
                if(NativeOriginalDecisionMemory.Read(receipt).Stage is "ADMISSION" or "FILL")
                {
                    // If only GROSS was forecast and already ingested, later
                    // monetary settlement supplies no new requested component.
                    var scored=IndependentOriginalComponents?NativeOriginalDecisionMemory.Score(receipt,outcome,true):null;
                    bool hasFresh=!IndependentOriginalComponents||grossPhase||!originalGrossOutcomeIds.Contains(trip.PositionId)||
                        options.AdjustNet&&scored?.NetErrorEur is not null||options.AdjustProbability&&scored?.ProbabilityError is not null;
                    bool accepted=hasFresh&&originalFeedback.Observe(receipt,outcome,options);
                    if(IndependentOriginalComponents)
                    {
                        var score=scored!;
                        string phase=grossPhase?"GROSS_AT_CLOSE":"RECONCILED";
                        Count("COMPONENT_FEEDBACK/"+phase+"/"+score.Stage+"/"+score.Status);
                        Count("COMPONENT_FEEDBACK/"+phase+"/"+score.Stage+"/"+(accepted?"ACCEPTED":"NOT_ACCEPTED"));
                        if(score.GrossErrorEur.HasValue)Count("COMPONENT_FEEDBACK/"+phase+"/"+score.Stage+"/GROSS_VALID");
                        if(score.NetErrorEur.HasValue)Count("COMPONENT_FEEDBACK/"+phase+"/"+score.Stage+"/NET_VALID");
                        if(score.ProbabilityError.HasValue)Count("COMPONENT_FEEDBACK/"+phase+"/"+score.Stage+"/PROBABILITY_VALID");
                        if(trip.CrossedUnknownHistory&&accepted)Count("COMPONENT_FEEDBACK/"+phase+"/"+score.Stage+"/INCOMPLETE_PATH_ACCEPTED");
                    }
                }
        if(!grossPhase&&originalDecisionMemory.IsCompacted)originalDecisionMemory.ReleaseEpisode(OriginalBookDomain,trip.PositionId);
    }
}
