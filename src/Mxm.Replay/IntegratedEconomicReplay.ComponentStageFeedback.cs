using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    static readonly string[] ComponentStageIds={"COMPONENT_NET_COMPLETE_PATH","COMPONENT_NET_RECONCILED_PATH"};
    static void VerifyComponentStagePlan(PavMarketPlan p,EerInput input,decimal stress)
    {
        if(p.Exposure!=ExposedDevelopment||p.Start!=input.Start||p.End!=input.End||input.Markets.Length!=7||
            p.SourceProtocolSha256!=input.ProtocolSha256||p.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            !(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End)||
            !p.Stresses.SequenceEqual(new[]{0m,.5m,1m})||stress is not (0m or 1m)||
            !p.OriginalInstruments.Order().SequenceEqual(input.Markets.Select(m=>m.Market.Name).Order())||
            !p.Variants.Select(v=>v.Id).SequenceEqual(ComponentStageIds))
            throw new InvalidDataException("COMPONENT_STAGE_SOURCE_BINDING");
        NativeEurDevelopmentProfile Normalize(NativeEurDevelopmentProfile p)=>p with {
            CaptureOriginalDecisionMemory=false,CompactOriginalDecisionMemory=false,OriginalDecisionEpochId=null,OriginalDecisionFeedback=null};
        var control=Normalize(p.Variants[0].Profile);
        if(!control.CompeteEconomicFamilies||!control.LearnFromOpportunityEpisodes||!control.ObserveFamilyDirectionsOnClosedBars||
            !control.UseMarketTimeFxValuation||!control.ReserveObservedBarGaps||!control.ReserveMarginForStopRisk||
            !control.UseWitnessedPortfolioDrawdownGuard||!control.ReservePreventiveDrawdownHeadroom||
            !control.PersistWitnessedPortfolioCloseUntilExecutable||!control.KeepAdmissionRiskAtFill||!control.ResizeWithinAdmissionRiskAtFill||
            control.CompetitiveOpportunitySource!="BOTH"||control.Pav1CompetitiveForecast!="NORMALIZED_DIRECT"||
            control.CompetitiveTransitionHistoryBars!=72||control.LifecycleEstimator!="CENTERED_TRANSFER"||
            control.EconomicGeometryTimeframe!="H1"||control.DistributionTargetRanges!=2.5m||control.EconomicManagement!="TRANSITION_VALUE"||
            control.CaptureRegimeTransitionContext)throw new InvalidDataException("COMPONENT_STAGE_PROTECTION_OR_CONTROL");
        foreach(var v in p.Variants)
        {
            var expected=new NativeOriginalFeedbackOptions(AdjustGross:false,AdjustNet:true,ErrorBasis:"RAW_BASELINE_V2")
                {UseIndependentComponents=true,UseReconciledMonetaryWithIncompletePath=v.Id==ComponentStageIds[1]};
            if(v.UniverseCount!=7||!v.Profile.CaptureOriginalDecisionMemory||!v.Profile.CompactOriginalDecisionMemory||
                string.IsNullOrWhiteSpace(v.Profile.OriginalDecisionEpochId)||v.Profile.OriginalDecisionFeedback!=expected||
                JsonSerializer.Serialize(Normalize(v.Profile),Json)!=JsonSerializer.Serialize(control,Json))
                throw new InvalidDataException("COMPONENT_STAGE_CONTROLLED_AXES");
        }
        if(p.Variants.Select(v=>v.Profile.OriginalDecisionEpochId).Distinct(StringComparer.Ordinal).Count()!=2)
            throw new InvalidDataException("COMPONENT_STAGE_DOMAIN");
    }
    sealed class ComponentReceiptScore
    {
        public long Rows,Active,NetShifted,GrossShifted,ProbabilityShifted;
        public decimal AbsoluteNetShift,AbsoluteGrossShift;
    }
    static void WriteComponentStageEvidence((string Id,NativeUnifiedPortfolioEngine Book)[] books,string directory,long later,long end)
    {
        var reports=new List<object>();
        foreach(var book in books.Where(b=>ComponentStageIds.Contains(b.Id)))
        {
            var groups=new Dictionary<(string Phase,string Stage,string Decision,string Target),ComponentReceiptScore>();
            foreach(var receipt in book.Book.ReadOriginalDecisions())
            {
                var d=NativeOriginalDecisionMemory.Read(receipt);
                var key=(d.At<later?"EARLIER":"LATER",d.Stage,d.Decision,d.Prediction?.Target??"NO_FORECAST");
                if(!groups.TryGetValue(key,out var score))groups.Add(key,score=new());
                score.Rows++;
                if(d.Prediction?.OriginalPayoffJson is not { } json)continue;
                var payoff=JsonSerializer.Deserialize<NativeEurPayoff>(json);
                if(payoff?.OriginalFeedback?.ComponentSupport is null)continue;
                var feedback=payoff.OriginalFeedback;
                score.Active++;
                if(feedback.NetShiftEur!=0m)score.NetShifted++;
                if(feedback.GrossShiftEur!=0m)score.GrossShifted++;
                if(feedback.ProbabilityShift!=0m)score.ProbabilityShifted++;
                score.AbsoluteNetShift+=Math.Abs(feedback.NetShiftEur);score.AbsoluteGrossShift+=Math.Abs(feedback.GrossShiftEur);
            }
            var trips=book.Book.CompleteModelTrips.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
            var errors=book.Book.OriginalForecastErrors().Where(x=>x.Stage is "ADMISSION" or "FILL"&&x.AvailableAt<=end).ToArray();
            var scores=errors.GroupBy(e=>(e.At<later?"EARLIER":"LATER",e.Stage,e.Status,Path:trips.GetValueOrDefault(e.EpisodeId)?.CrossedUnknownHistory==true?"INCOMPLETE":"COMPLETE"))
                .Select(g=>new{Phase=g.Key.Item1,g.Key.Stage,g.Key.Status,g.Key.Path,Rows=g.Count(),
                    GrossKnown=g.Count(e=>e.GrossErrorEur.HasValue),NetKnown=g.Count(e=>e.NetErrorEur.HasValue),
                    ProbabilityKnown=g.Count(e=>e.ProbabilityError.HasValue),
                    GrossMae=g.Average(e=>e.GrossErrorEur.HasValue?Math.Abs(e.GrossErrorEur.Value):(decimal?)null),
                    NetMae=g.Average(e=>e.NetErrorEur.HasValue?Math.Abs(e.NetErrorEur.Value):(decimal?)null),
                    Brier=g.Average(e=>e.Brier)}).ToArray();
            reports.Add(new{book.Id,DecisionGroups=groups.Select(g=>new{g.Key.Phase,g.Key.Stage,g.Key.Decision,g.Key.Target,
                g.Value.Rows,g.Value.Active,g.Value.NetShifted,g.Value.GrossShifted,g.Value.ProbabilityShifted,g.Value.AbsoluteNetShift,g.Value.AbsoluteGrossShift}).ToArray(),
                Scores=scores,Ingestion=book.Book.ResearchDecisionCounts.Where(x=>x.Key.StartsWith("COMPONENT_FEEDBACK",StringComparison.Ordinal)).ToDictionary(x=>x.Key,x=>x.Value),
                EligibleReconciledIncompleteEpisodes=book.Book.ReconciledModelEpisodes.Count(x=>x.Evidence.ConditionalNetKnown&&trips.GetValueOrDefault(x.PositionId)?.CrossedUnknownHistory==true)});
        }
        // Descriptive paired stage changes; decision identities are matched
        // within one clock, not across different volumes or portfolio states.
        var left=books.Single(b=>b.Id==ComponentStageIds[0]).Book.ReadOriginalDecisions().Select(NativeOriginalDecisionMemory.Read)
            .Where(d=>d.Stage is "ADMISSION" or "FILL").GroupAdjacentClock();
        var right=books.Single(b=>b.Id==ComponentStageIds[1]).Book.ReadOriginalDecisions().Select(NativeOriginalDecisionMemory.Read)
            .Where(d=>d.Stage is "ADMISSION" or "FILL").GroupAdjacentClock();
        using var a=left.GetEnumerator();using var b=right.GetEnumerator();bool ha=a.MoveNext(),hb=b.MoveNext();
        long matched=0,ambiguous=0,onlyA=0,onlyB=0,decisionChanged=0,predictionChanged=0;
        while(ha||hb)
        {
            if(!hb||ha&&a.Current.At<b.Current.At){onlyA+=a.Current.Rows.Count;ha=a.MoveNext();continue;}
            if(!ha||b.Current.At<a.Current.At){onlyB+=b.Current.Rows.Count;hb=b.MoveNext();continue;}
            var aa=a.Current.Rows.GroupBy(d=>(d.Stage,d.Symbol,d.Family,d.Side,d.Units,d.OpportunityKey)).ToDictionary(g=>g.Key,g=>g.ToArray());
            var bb=b.Current.Rows.GroupBy(d=>(d.Stage,d.Symbol,d.Family,d.Side,d.Units,d.OpportunityKey)).ToDictionary(g=>g.Key,g=>g.ToArray());
            foreach(var k in aa.Keys.Intersect(bb.Keys))
            {
                if(aa[k].Length!=1||bb[k].Length!=1){ambiguous++;continue;}
                var x=aa[k][0];var y=bb[k][0];matched++;
                if(x.Decision!=y.Decision)decisionChanged++;
                if(x.Prediction?.Target!=y.Prediction?.Target||x.Prediction?.GrossEur!=y.Prediction?.GrossEur||
                    x.Prediction?.NetEur!=y.Prediction?.NetEur||x.Prediction?.PositiveNetProbability!=y.Prediction?.PositiveNetProbability)predictionChanged++;
            }
            onlyA+=aa.Keys.Except(bb.Keys).Sum(k=>aa[k].Length);onlyB+=bb.Keys.Except(aa.Keys).Sum(k=>bb[k].Length);
            ha=a.MoveNext();hb=b.MoveNext();
        }
        File.WriteAllBytes(Path.Combine(directory,"component-stage-evidence.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study="MONETARY_INDEPENDENT_NET_COMPONENT_1",Books=reports,PairedStageChanges=new{Matched=matched,Ambiguous=ambiguous,
                OriginalOnly=onlyA,PartialPathOnly=onlyB,DecisionChanged=decisionChanged,PredictionChanged=predictionChanged,
                Scope="DESCRIPTIVE_SAME_CLOCK_TERMS_NOT_COUNTERFACTUAL"},
            SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false},Json));
    }
}
internal static class ComponentDecisionClockGrouping
{
    internal static IEnumerable<(long At,List<NativeOriginalDecision> Rows)> GroupAdjacentClock(this IEnumerable<NativeOriginalDecision> rows)
    {
        long clock=-1;var group=new List<NativeOriginalDecision>();
        foreach(var row in rows)
        {
            if(row.At<clock)throw new InvalidDataException("COMPONENT_DECISION_CLOCK_ORDER");
            if(row.At!=clock&&group.Count>0){yield return (clock,group);group=new();}
            clock=row.At;group.Add(row);
        }
        if(group.Count>0)yield return (clock,group);
    }
}
