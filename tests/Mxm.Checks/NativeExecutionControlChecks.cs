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
        var duplicateBudget=p with {HeldAndPending=p.HeldAndPending.Concat(new[]{p.HeldAndPending[0]}).ToArray()};
        check(NativeExecutionExposureControl.Underwrite(duplicateBudget,p.HeldAndPending[0],
            execution with {Symbol="EURUSD",SessionClosesAt=at+4*hour},at+hour,"held").Reason=="HELD_PENDING_IDENTITY_AMBIGUOUS",
            "replacement cannot hide duplicated held exposure");
        var fillBudget=new NativePortfolioLossBudget(at,300m,300m,new[]{
            tiny with {StopAndCostLoss=10m,EmpiricalAllInLoss=10m},
            p.HeldAndPending[0] with {StopAndCostLoss=75m,EmpiricalAllInLoss=70m}},true,true);
        check(NativeExecutionExposureControl.Underwrite(fillBudget,fillBudget.HeldAndPending[0],
            execution with {SessionClosesAt=at+4*hour},at+hour,tiny.Identity).Eligible&&
            !NativeExecutionExposureControl.Underwrite(fillBudget,fillBudget.HeldAndPending[0] with {StopAndCostLoss=15m},
            execution with {SessionClosesAt=at+4*hour},at+hour,tiny.Identity).Eligible,
            "a newly revalidated fill reserve can reject an otherwise admitted pending intention");
        var held=new NativeExposureLoss("owned","XAUUSD",false,4m,80m,60m,0m,0m,false,at-1);
        var budget=new NativePortfolioLossBudget(at,300m,300m,new[]{held,new NativeExposureLoss("other","EURUSD",true,1m,20m,18m,0m,0m,false,at-1)},true,true);
        var alternatives=new[]{
            new NativeResidualExposureAlternative("HOLD",4m,held,10m,0m,1m,0m,at-1),
            new NativeResidualExposureAlternative("REDUCE",3m,held with {Units=3m,StopAndCostLoss=60m,EmpiricalAllInLoss=45m},5m,0m,1m,0m,at-1),
            new NativeResidualExposureAlternative("CLOSE",0m,null,0m,0m,0m,0m,at-1)}
            .Select(x=>x with {PositionIdentity=held.Identity,ComparisonKey="SYNTHETIC_OWN_ACTION_REMAINING_TARGET",
                OriginalUnits=held.Units,DecisionAt=at,IndividualCounterfactualSupported=true,
                ClosedUnits=held.Units-x.ResidualUnits,ReferenceLiquidationEquity=300m,
                FinanciallyFeasible=true,ExecutionFeasible=true,FeasibilityEvidenceIdentity="SYNTHETIC_ASOF",
                FeasibilityKnownAt=at-1,ResidualRiskFromCurrentLiquidation=true}).ToArray();
        var reduced=NativeExecutionExposureControl.Manage(budget,held,execution with {SessionClosesAt=at+4*hour},at+hour,1m,1m,alternatives);
        check(reduced.Action=="REDUCE"&&reduced.ResidualUnits==3m&&!reduced.EconomicDominanceDemonstrated&&
            reduced.ComparableSubsetSuperiority&&!reduced.ContractVolumeDomainComplete&&reduced.ProtectiveActionRequired,
            "incomplete REDUCE lattice supports subset comparison but not economic dominance");
        var open=execution with {SessionClosesAt=at+4*hour};
        NativeExposureManagement Decide(NativeResidualExposureAlternative[] a)=>
            NativeExecutionExposureControl.Manage(budget,held,open,at+hour,1m,1m,a);
        var onlyClose=Decide(new[]{alternatives[2]});
        check(onlyClose.Action=="CLOSE"&&!onlyClose.EconomicDominanceDemonstrated&&onlyClose.ProtectiveActionRequired,
            "single CLOSE cannot prove economic dominance; protection is independent");
        var supportedHeld=held with {StopAndCostLoss=30m,EmpiricalAllInLoss=20m};
        var supportedBudget=budget with {HeldAndPending=new[]{supportedHeld,budget.HeldAndPending[1]}};
        var onlyHold=NativeExecutionExposureControl.Manage(supportedBudget,supportedHeld,open,at+hour,1m,1m,
            new[]{alternatives[0] with {ResidualRisk=supportedHeld}});
        check(onlyHold.Action=="HOLD"&&!onlyHold.EconomicDominanceDemonstrated&&!onlyHold.ProtectiveActionRequired,
            "single HOLD has no economic competitor");
        NativeResidualExposureAlternative Reduce(decimal units,decimal net)=>alternatives[1] with {
            ResidualUnits=units,ClosedUnits=held.Units-units,RemainingExpectedNet=net,
            ResidualRisk=held with {Units=units,StopAndCostLoss=units*20m,EmpiricalAllInLoss=units*15m}};
        var complete=alternatives.Concat(new[]{Reduce(1m,1m),Reduce(2m,2m)}).ToArray();
        var full=Decide(complete);
        check(full.Action=="REDUCE"&&full.ResidualUnits==3m&&full.EconomicDominanceDemonstrated&&
            full.ContractVolumeDomainComplete&&full.ProvenExcludedAlternatives==1,
            "complete conditional contract-volume domain supports strict comparison with proved risk exclusion");
        check(!Decide(complete.Select(x=>x.ResidualUnits==2m?x with {RemainingExpectedNet=null}:x).ToArray()).EconomicDominanceDemonstrated,
            "unknown economic outcome remains in the domain, not an inferior outcome");
        check(!Decide(complete.Select(x=>x.ResidualUnits==2m?x with {ComparisonKey="OTHER_TARGET"}:x).ToArray()).EconomicDominanceDemonstrated,
            "incompatible targets cannot establish dominance");
        check(!Decide(complete.Select(x=>x.ResidualUnits==2m?x with {ResidualRisk=x.ResidualRisk! with {Identity="foreign"}}:x).ToArray()).EconomicDominanceDemonstrated,
            "foreign residual risk cannot be used for a funded position");
        check(!Decide(complete.Select(x=>x.ResidualUnits==2m?x with {ClosedUnits=1m}:x).ToArray()).EconomicDominanceDemonstrated,
            "closed plus residual units must reconcile");
        check(!Decide(complete.Concat(new[]{complete[1]}).ToArray()).EconomicDominanceDemonstrated,
            "duplicate action-volume evidence cannot count as complete coverage");
        check(!Decide(complete.Select(x=>x.ResidualUnits==2m?x with {RemainingExpectedNet=5m}:x).ToArray()).EconomicDominanceDemonstrated,
            "a tie is not strict economic superiority");
        check(Decide(complete.Select(x=>x.ResidualUnits==2m?x with {FinanciallyFeasible=false,RemainingExpectedNet=null}:x).ToArray()).EconomicDominanceDemonstrated,
            "a supported financial exclusion differs from an unknown economic outcome");
        check(!Decide(complete.Select(x=>x.ResidualUnits==2m?x with {FinanciallyFeasible=null}:x).ToArray()).EconomicDominanceDemonstrated,
            "unknown financial feasibility cannot be treated as exclusion");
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
        // Reproduces the authentic integration failure: risk CLOSE still pending
        // when an independently observed native stop arrives before its fill.
        LedgerQuote Quote(long t,decimal bid=100m)=>new("XAUUSD",t,bid,bid+1m,1m,1m,0m,0m,1m){LiquidationSlippagePerSide=0m};
        LedgerEvent Fact(string id,long t,string kind,string reason,LedgerQuote[] quotes,decimal price=0m)=>
            new(id,t,kind,"protected","XAUUSD",1,1m,price,0m,1m,0m,t-1,t-1,1,reason,new string('0',64),quotes);
        var lifecycle=new NativeFundedLedger(0);
        lifecycle.Apply(Fact("intent",100,"REQUEST_OPEN","SYNTHETIC_CAUSAL_INTENT",new[]{Quote(100)}));
        lifecycle.Apply(Fact("open",101,"OPEN_FILL","SYNTHETIC_MODELED_FILL",new[]{Quote(101)},101m));
        string opened=lifecycle.Checkpoint();
        string protective=NativeActionTargets.ModelCloseRequestReason("UNSUPPORTED_RETENTION_OR_COMMON_LOSS_BUDGET",true);
        lifecycle.Apply(Fact("reduce-risk",102,"REQUEST_CLOSE",protective,new[]{Quote(102)}));
        var stop=Fact("native-stop",103,"MODEL_NATIVE_STOP_TRIGGER",NativeUnifiedPortfolioEngine.NativeStopModelReason,Array.Empty<LedgerQuote>());
        lifecycle.Apply(stop);
        var restored=NativeFundedLedger.Restore(lifecycle.Checkpoint());
        var close=Fact("native-fill",104,"CLOSE_FILL",NativeUnifiedPortfolioEngine.NativeStopModelReason,new[]{Quote(104,99m)},99m);
        lifecycle.Apply(close);restored.Apply(close);
        check(lifecycle.Summary(104)==restored.Summary(104)&&lifecycle.Summary(104).CashEur==298m&&
            lifecycle.Summary(104).CompleteRoundTrips==1,"native stop supersedes an untransmitted protective CLOSE and preserves restart/cash parity");
        var transmitted=NativeFundedLedger.Restore(opened);
        transmitted.Apply(Fact("real-close",102,"REQUEST_CLOSE","BROKER_TRANSMITTED_REQUEST",new[]{Quote(102)}));
        bool rejectedTransmitted=false;
        try{transmitted.Apply(stop);}catch(ArgumentException e){rejectedTransmitted=e.Message=="NATIVE_LEDGER_MODEL_STOP_TRIGGER";}
        check(rejectedTransmitted,"observed model stop cannot silently supersede a broker-transmitted CLOSE; original ledger protection remains");
        check(NativeActionTargets.ModelCloseRequestReason(protective,true)==protective,
            "model close identity normalization is idempotent");
        var feedback=Enumerable.Range(0,24).Select(i=>new NativeActionUtilityFeedback("action-"+i,"target",1L+i*86400000L,2L+i*86400000L,
            5m,i%2==0?-2m:0m,i%2==0,i%2!=0,true,true)).ToArray();
        long decision=30L*86400000L;
        var utility=NativeActionDecisionUtility.Estimate(feedback,"target",decision,5m)!;
        check(utility.FillProbability==.5m&&utility.ConditionalBias==-7m&&utility.ConditionalExpectedNet==-2m&&utility.IntentionExpectedNet==-1m,
            "positive prediction with adverse matured calibration and supported refusals yields negative intention value");
        check(!utility.IsCertifiedStatisticalBound,"residual uncertainty is diagnostic, not a certified statistical lower bound");
        check(utility.DistinctIntentionOrigins==24&&utility.DistinctExecutedOrigins==12&&
            utility.ExecutedMaturityDays==12&&utility.ExecutedEffectiveSampleSize==12m&&
            utility.ConditionalSupportMeetsRequestedMinima==false&&utility.MeanLossGivenLoss==2m&&
            utility.MeanGainGivenWin is null&&utility.ObservedConditionalExpectancy==-2m,
            "execution support and conditional monetary moments are not inflated by refusals");
        var refusals=feedback.Select(x=>x with {Executed=false,SupportedRefusal=true,ActualNet=0m}).ToArray();
        var fillOnly=NativeActionDecisionUtility.EstimateFillProbability(refusals,"target",decision,5m);
        check(fillOnly is {FillProbability:0m,Executed:0,Refused:24}&&
            NativeActionDecisionUtility.Estimate(refusals,"target",decision,5m) is null,
            "zero observed fills gives a fill-rate observation, not an invented conditional payoff");
        var sameOrigin=feedback.Select(x=>x with {Origin=1L}).ToArray();
        check(NativeActionDecisionUtility.EstimateFillProbability(sameOrigin,"target",decision,5m) is null,
            "many different intent identities at one origin do not meet distinct-origin support");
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
