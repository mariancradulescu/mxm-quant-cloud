using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core;

namespace Mxm.Cloud;

// The very SAME C# Core portfolio, funded ledger, signal and modeled
// intent/exit lifecycle used by Ucp1OriginalUnifiedRunner in Mxm.Replay.
// No Robot, TradeOperation or order API is called by this adapter.
public sealed class NativeUnifiedCloudParityAdapter
{
    private NativeUnifiedPortfolioEngine engine;
    private readonly NativeQuoteResidenceStream? residence;
    private readonly HashSet<string> fitnessObservedSymbols=new(StringComparer.Ordinal);
    public NativeUnifiedCloudParityAdapter(string policy="JOINT",
        
        string brokerAccountBinding="",Scp1ScoreModel? scoreModel=null,NativeCompleteModels? models=null,
        NativeStructuralModels? closedContextModels=null, NativeFundedActionModel? actionModel=null,
        bool reserveAccruedFunding=false)
    {
        engine=new NativeUnifiedPortfolioEngine(policy,brokerAccountBinding,scoreModel,models,
            closedContextModels:closedContextModels, actionModel:actionModel,
            reserveAccruedFunding:reserveAccruedFunding);
        if(NativeCompletePolicy.IsPolicy(policy)) residence=new NativeQuoteResidenceStream();
    }
    public Ucp1FrameResult Observe(Ucp1Frame frame)
    {
        var result=engine.Advance(residence?.Observe(frame)??frame);
        foreach(var m in frame.Markets.Where(m=>m.M5.Any(b=>b.CloseAt<frame.At)&&m.M15.Any(b=>b.CloseAt<frame.At)))
            fitnessObservedSymbols.Add(m.Symbol);
        return result;
    }
    public NativeCommonBookFitnessReceipt CommonBookFitness(NativeCommonBookFitnessRequest request)
        =>engine.CommonBookFitness(request,fitnessObservedSymbols.ToArray());
    public void UseFundedActionModel(NativeFundedActionModel snapshot, long at)=>engine.UseFundedActionModel(snapshot,at);
    public void CalibrateEurRankFrom(NativeUnifiedCloudParityAdapter first)=>engine.CalibrateEurRankFrom(first.engine);
    public void LoadEurCalibration(NativeEurCalibration calibration)=>engine.LoadEurCalibration(calibration);
    public long LastObservationAt=>engine.LastObservationAt;
    public NativeResearchSurveyPayoff[] LatestEurSurveyPayoffs(long at)=>engine.LatestEurSurveyPayoffs(at);
    public string PolicyName=>engine.PolicyName;
    public NativeFundingExposure[] FundingExposureSnapshot()=>engine.FundingExposureSnapshot();
    public string[] ActiveSymbols=>engine.ActiveSymbols;
    public LedgerEvent[] ModelFacts=>engine.OriginalModelEvents;
    public Scp1ChoiceReceipt[] Scp1Choices=>engine.Scp1ChoiceReceipts;
    public LedgerSummary ModelBook=>engine.ModelSummary;
    public Ucp1ReconciledEpisode[] ReconciledModelEpisodes=>engine.ReconciledModelEpisodes;
    public NativeFundedActionReceipt[] FundedActions=>engine.FundedActionReceipts;
    public NativeOriginalDecisionReceipt[] OriginalDecisions=>engine.OriginalDecisions;
    public NativeOriginalDecisionError[] OriginalForecastErrors()=>engine.OriginalForecastErrors();
    public NativeEconomicActionOutcome RealizeActionTarget(NativeEconomicAction action,LedgerQuote entry,LedgerQuote exit,
        decimal entrySlippage,decimal exitSlippage,long requestedAt,string reason,decimal? funding,
        long fundingAvailableAt,bool pathComplete,decimal marginHours)
        =>NativeActionTargets.Settle(action,entry,exit,entrySlippage,exitSlippage,requestedAt,reason,
            funding,fundingAvailableAt,pathComplete,marginHours);
    public NativeEconomicActionForecast? EstimateActionTarget(NativeWeightedActionOutcome[] history,string key,long at)
        =>NativeEconomicActionLearning.Estimate(history,key,at);
    // Reconstruct from explicit complete-cycle operands, never a GitHub model,
    // a persisted fitted state, or an assumed historical broker authority.
    public NativeCompleteCycleProjection? ProjectCompleteCycles(NativeCompleteCycleSample[] sample,
        decimal equity,decimal risk,decimal roundTripCostNet,Func<NativeCompleteCycleOutcome,decimal?> projectedFunding)
        =>NativeCausalMonetaryCalibration.ProjectCompleteCycles(sample,equity,risk,roundTripCostNet,projectedFunding);
    public decimal MaximumContractVolume(decimal minimum,decimal step,decimal maximum,decimal unitMargin,
        decimal riskBudget,decimal marginBudget,Func<decimal,decimal?> completeRisk)
        =>NativeContractVolumeSearch.Maximum(minimum,step,maximum,unitMargin,riskBudget,marginBudget,completeRisk);
    // Native callers supply reconstructed mature official/model outcomes;
    // no GitHub feed, stored fitted parameter or order authority is introduced.
    public NativeCycleGrossForecast? ForecastCompleteCycleGross(IEnumerable<NativeCompleteCycleOutcome> history,
        NativeCycleGrossQuery query,IEnumerable<NativeCycleGrossCalibration> calibration,int minimumOrigins,int minimumDays,bool monetaryCalibration=true)
        =>NativePrequentialCycleTransfer.Forecast(history,query,calibration,minimumOrigins,minimumDays,monetaryCalibration);
    public string Checkpoint()=>engine.Checkpoint();
    public void Restore(string checkpoint)
    {
        var restored=NativeUnifiedPortfolioEngine.Restore(checkpoint);
        if(restored.FundingScenarioId is not null)throw new ArgumentException("FUNDING_SCENARIO_REPLAY_ONLY");
        engine=restored;
        fitnessObservedSymbols.Clear(); // resumed state alone is not research-path evidence
    }
}
