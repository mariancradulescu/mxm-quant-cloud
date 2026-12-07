using System;
using System.Linq;
using Mxm.Core;
public static class NativeExecutionControlChecks
{
    public static void Run(Action<bool,string> check)
    {
        long at=DateTimeOffset.Parse("2026-11-20T21:00:15Z").ToUnixTimeMilliseconds(),hour=3600000,step=300000,week=604800000;
        var execution=new NativeExecutabilityEvidence("XAUUSD",at-1,at,true,at+hour,step,step,"SYNTHETIC_OFFICIAL_ASOF",true,true);
        var candidate=new NativeExposureLoss("candidate","XAUUSD",true,1m,15.527136m,15m,null,0m,true,at-1);
        var portfolio=new NativePortfolioLossBudget(at,235.4164m,300m,Array.Empty<NativeExposureLoss>(),true,true);
        var no=NativeExecutionExposureControl.Underwrite(portfolio,candidate,execution,at+hour);
        check(!no.Eligible&&no.Reason=="INTERRUPTION_DOWNSIDE_UNPRICED","the material horizon crossing rejects an unpriced interruption, without a fill-at-stop assumption");
        check(!NativeExecutionExposureControl.Underwrite(portfolio,candidate,execution with {KnownAt=at+1},at+hour).Eligible,"a later official calendar cannot enter the historical information set");
        check(NativeExecutionExposureControl.Underwrite(portfolio,candidate with {RetentionCrossesInterruption=false},execution with {SessionClosesAt=at+4*hour},at+hour).Eligible,"same instrument/side/volume can remain eligible with supported uninterrupted commitment");
        var p=new NativePortfolioLossBudget(at,300m,300m,new[]{
            new NativeExposureLoss("held","EURUSD",false,1m,40m,35m,0m,0m,false,at-1),
            new NativeExposureLoss("pending","GBPUSD",true,1m,35m,30m,0m,0m,false,at-1)},true,true);
        var tiny=candidate with {StopAndCostLoss=15m,EmpiricalAllInLoss=10m,RetentionCrossesInterruption=false};
        check(!NativeExecutionExposureControl.Underwrite(p,tiny,execution with {SessionClosesAt=at+4*hour},at+hour).Eligible,"held plus pending plus candidate equal to EUR90 is rejected at strict thirty percent");
        check(NativeExecutionExposureControl.Underwrite(p,tiny with {StopAndCostLoss=14m},execution with {SessionClosesAt=at+4*hour},at+hour).Eligible,"empirical all-in loss and bracket are alternatives, with no double counting");
        check(!NativeExecutionExposureControl.Underwrite(p with {PeakSupported=false},tiny,execution,at+hour).Eligible,"unsupported lifetime peak does not create certified risk headroom");
        var held=new NativeExposureLoss("owned","XAUUSD",false,4m,80m,60m,0m,0m,false,at-1);
        var budget=new NativePortfolioLossBudget(at,300m,300m,new[]{held,new NativeExposureLoss("other","EURUSD",true,1m,20m,18m,0m,0m,false,at-1)},true,true);
        var alternatives=new[]{
            new NativeResidualExposureAlternative("HOLD",4m,held,10m,0m,1m,0m,at-1),
            new NativeResidualExposureAlternative("REDUCE",3m,held with {Units=3m,StopAndCostLoss=60m,EmpiricalAllInLoss=45m},5m,0m,1m,0m,at-1),
            new NativeResidualExposureAlternative("CLOSE",0m,null,0m,0m,0m,0m,at-1)}
            .Select(x=>x with {PositionIdentity=held.Identity,ComparisonKey="SYNTHETIC_OWN_ACTION_REMAINING_TARGET",
                OriginalUnits=held.Units,DecisionAt=at,IndividualCounterfactualSupported=true}).ToArray();
        var reduced=NativeExecutionExposureControl.Manage(budget,held,execution with {SessionClosesAt=at+4*hour},at+hour,1m,1m,alternatives);
        check(reduced.Action=="REDUCE"&&reduced.ResidualUnits==3m&&reduced.EconomicDominanceDemonstrated,"exact admissible residual alternative reduces the aggregate budget without a universal volume multiplier");
        var wrong=alternatives.Select(x=>x with {PositionIdentity="another-position"}).ToArray();
        check(!NativeExecutionExposureControl.Manage(budget,held,execution,at+hour,1m,1m,wrong).EconomicDominanceDemonstrated,
            "remaining-value labels from another position cannot authorize management");
        var historical=alternatives.Select(x=>x with {HistoricalPolicyContinuationOnly=true}).ToArray();
        check(!NativeExecutionExposureControl.Manage(budget,held,execution,at+hour,1m,1m,historical).EconomicDominanceDemonstrated,
            "historical policy continuation is not counterfactual HOLD or REDUCE");
        var future=alternatives.Select(x=>x with {LatestMatureEvidenceAt=at}).ToArray();
        check(!NativeExecutionExposureControl.Manage(budget,held,execution,at+hour,1m,1m,future).EconomicDominanceDemonstrated,"unmatured remaining-action labels cannot establish economic dominance");
        var clocks=Enumerable.Range(1,2).SelectMany(w=>Enumerable.Range(0,30).Select(i=>
            new NativeExecutableClockObservation(at-w*week+i*step,i<12))).ToArray();
        var profile=new NativeCausalExecutabilityProfile("XAUUSD",step,clocks,"SYNTHETIC_PAST_BIDASK");
        var observed=profile.At(at,at+hour,true);
        check(observed.SessionClosesAt==at+hour&&observed.KnownAt<at&&observed.EvidenceKind=="CAUSAL_OBSERVED_SUPPORT_MODEL",
            "repeated past support losses anticipate a break without reading a future official calendar");
        var augmented=new NativeCausalExecutabilityProfile("XAUUSD",step,clocks.Concat(new[]{new NativeExecutableClockObservation(at+hour,true)}),"SYNTHETIC_PAST_BIDASK");
        check(augmented.At(at,at+hour,true)==observed,"future quote observations cannot change the executability forecast");
        var feedback=Enumerable.Range(0,24).Select(i=>new NativeActionUtilityFeedback("action-"+i,"target",1L+i*86400000L,2L+i*86400000L,
            5m,i%2==0?-2m:0m,i%2==0,i%2!=0,true,true)).ToArray();
        long decision=30L*86400000L;
        var utility=NativeActionDecisionUtility.Estimate(feedback,"target",decision,5m)!;
        check(utility.FillProbability==.5m&&utility.ConditionalBias==-7m&&utility.ConditionalExpectedNet==-2m&&utility.IntentionExpectedNet==-1m,
            "positive prediction with adverse matured calibration and supported refusals yields negative intention value");
        check(!utility.IsCertifiedStatisticalBound,"residual uncertainty is diagnostic, not a certified statistical lower bound");
        check(NativeActionDecisionUtility.Estimate(feedback.Reverse(),"target",decision,5m)==utility,"utility reconstructs identically without prior RAM or input order");
        check(NativeActionDecisionUtility.Estimate(feedback.Select(x=>x with {AvailableAt=decision}),"target",decision,5m) is null,"utility feedback uses strict maturity");
        var mark=new LedgerQuote("X",at,99m,101m,.9m,1m,.2m,.1m,1m){LiquidationSlippagePerSide=.5m,SellFeePerUnit=.3m};
        check(NativeExecutableEconomics.LiquidationIncremental(mark,1,2m,100m)==-3.6m,
            "incremental long liquidation is negative EUR3.6 after sell fee, without another entry-fee debit");
        check(NativeExecutableEconomics.LiquidationIncremental(mark,-1,2m,100m)==-3.4m,
            "incremental short liquidation uses ASK, adverse signed FX and buy exit commission");
        check(NativeExecutableEconomics.LiquidationIncremental(mark,1,2m,95m)==5.7m,
            "positive floating conversion uses credit FX and only future liquidation fee");
        bool duplicate=false;try{NativeActionDecisionUtility.Estimate(feedback.Concat(new[]{feedback[0]}),"target",decision,5m);}catch(ArgumentException){duplicate=true;}
        check(duplicate,"duplicated action identity never increases utility support");
    }
}
