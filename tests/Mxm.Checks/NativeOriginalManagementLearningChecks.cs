using Mxm.Core;

internal static class NativeOriginalManagementLearningChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var q=new LedgerQuote("X",10,110m,111m,1m,1m,.5m,1m,4m);
        var position=new LedgerPosition("ep","X",1,2m,100m,1,5m,4m,0m,q,-2m);
        var d=new NativeOriginalDecision("BOOK/S1/ORIGINAL","op","ep",10,"X","F",1,"MANAGEMENT","REDUCE/X",
            2m,3m,null,null,null,new string('a',64),9,
            new("NATIVE","REMAINING_VS_LIQUIDATE_NOW",null,2m,null,null,null,9,null,null),null)
            {ManagementBasis=new(position,q,1,1m,true,true)};
        NativeOriginalDecisionReceipt Receipt(NativeOriginalDecision row)=>new NativeOriginalDecisionMemory().Append(row);
        LedgerEvent Fact(string id,string kind,long at,decimal units=0m,decimal price=0m,decimal fee=0m,decimal funding=0m)
            =>new(id,at,kind,"ep","X",1,units,price,fee,4m,0m,at,at-1,1,"VERIFIED_SYNTHETIC_NATIVE_FACT",
                new string('b',64),new[]{q with {At=at,Bid=price>0m?price:q.Bid,Ask=price>0m?price+1m:q.Ask}},funding);
        var facts=new[]{Fact("past","FINANCING",10,funding:-2m),Fact("reduce","CLOSE_FILL",20,1m,115m,1m),
            Fact("close","CLOSE_FILL",30,1m,112m,1m),Fact("future-carry","CLOSED_FUNDING_SETTLEMENT",31,funding:-3m)};
        NativeOriginalManagementLabel Score(NativeOriginalDecision row,LedgerEvent[]? fs=null,bool complete=true)
            =>NativeOriginalManagementLearning.Reconcile(Receipt(row),d.BookDomain,30,40,complete,fs??facts);
        // The exact independent counterexample: price 1, long entry 100,
        // slip 2, no fees or carry, later eligible exit 1. Former +2
        // relative label had an impossible negative liquidation reference.
        var tiny=q with {Bid=1m,Ask=1m,ExitFeePerUnit=0m,ExitFeeFloor=0m,
            LiquidationSlippagePerSide=2m,MarginPerUnit=0m};
        var tinyDecision=d with {Units=1m,Prediction=d.Prediction! with {Target=NativeOriginalManagementLearning.Target},
            ManagementBasis=new(position with {Units=1m},tiny,0,0m,true,true)};
        var tinyExit=Fact("tiny-exit","CLOSE_FILL",30,1m,1m,0m) with
            {Quotes=new[]{tiny with {At=30,LiquidationSlippagePerSide=0m}},ObservedExitSlippagePerSide=0m};
        foreach(bool incremental in new[]{false,true})
        {
            var receipt=Receipt(tinyDecision);
            var rejectedLabel=incremental?
                NativeOriginalManagementLearning.ReconcileIncremental(receipt,d.BookDomain,30,40,true,new[]{tinyExit}):
                NativeOriginalManagementLearning.Reconcile(receipt,d.BookDomain,30,40,true,new[]{tinyExit});
            check(rejectedLabel is {Status:"EXECUTABLE_DECISION_MARK_NOT_WITNESSED",
                LiquidateNowCashEur:null,RemainingNetVsLiquidateEur:null,PredictionTargetMatched:false,PredictionErrorEur:null},
                "impossible baseline is not a matured management label or predictive error");
        }
        var eligibleTiny=tinyDecision with {ManagementBasis=tinyDecision.ManagementBasis! with
            {Quote=tiny with {LiquidationSlippagePerSide=0m}}};
        check(Score(eligibleTiny,new[]{tinyExit}) is {LiquidateNowCashEur:-99m,RemainingNetVsLiquidateEur:0m},
            "legitimate loss and zero relative value remain known without margin");
        var label=Score(d);
        check(label is {Status:"RECONCILED_POLICY_REMAINING_CASH",LiquidateNowCashEur:19m,FuturePriceCashEur:27m,
            FutureExitFeesEur:2m,FutureSignedFundingEur:-3m,RemainingNetVsLiquidateEur:3m,FutureExitFills:2,
            RequestedMarginReleaseEur:4m,PredictionTargetMatched:false,PredictionErrorEur:null},
            "management label reconciles actual reduced-volume future cash against witnessed liquidation now rather than whole-episode PnL");
        check(Score(d with {ManagementBasis=d.ManagementBasis! with {Position=position with {EntryFeeRemaining=999m,
            EntryConversionRemaining=111m,FinancingRemaining=-777m}}}).RemainingNetVsLiquidateEur==3m,
            "sunk entry costs conversion and past funding are not charged again as remaining management reward");
        check(label.CapitalOpportunityCostEur is null&&!label.FullVolumeHoldCounterfactualCertified,
            "realized subsequent policy neither certifies an unfinanced full-volume HOLD alternative nor invents capital opportunity value");
        check(Score(d with {Prediction=d.Prediction! with {Target=NativeOriginalManagementLearning.Target}}) is
            {PredictionTargetMatched:true,PredictionErrorEur:1m},
            "only an original forecast of the same realized-policy remaining target receives its monetary error");
        check(Score(d with {ManagementBasis=d.ManagementBasis! with {AccruedFundingKnown=false}}).RemainingNetVsLiquidateEur is null&&
            Score(d,complete:false).RemainingNetVsLiquidateEur is null,
            "unknown decision funding or an incomplete future cash path remains unknown instead of becoming management learning");
        check(Score(d,facts.Where(f=>f.EventId!="reduce").ToArray()).Status=="REMAINING_VOLUME_OR_CLOSE_PATH_NOT_RECONCILED",
            "missing partial exits prevent remaining-unit reconciliation");
        var future=facts.ToArray();future[1]=future[1] with {Quotes=new[]{q with {At=19}}};
        check(Score(d,future).Status=="FUTURE_EXIT_CONVERSION_NOT_WITNESSED",
            "management conversion uses authentic exit clocks rather than the decision conversion or a later substitute");
        var priorMark=facts[1] with {EventId="same-clock-mark",Kind="MARK",PositionId=""};
        var detached=facts[1] with {Quotes=Array.Empty<LedgerQuote>()};
        var exactPrefix=new[]{facts[0],priorMark,detached,facts[2],facts[3]};
        check(Score(d,exactPrefix).RemainingNetVsLiquidateEur==3m,
            "a unique exact-clock quote in the actual preceding ledger prefix reconciles the identical realized management cash");
        var laterMark=new[]{facts[0],detached,priorMark,facts[2],facts[3]};
        check(Score(d,laterMark).Status=="FUTURE_EXIT_CONVERSION_NOT_WITNESSED",
            "a later same-clock fact cannot supply the prior exit conversion");
        var futureMark=priorMark with {AvailableAt=21};
        check(Score(d,new[]{facts[0],futureMark,detached,facts[2],facts[3]}).RemainingNetVsLiquidateEur is null,
            "a quote fact unavailable at the fill cannot become an exact witness");
        var conflicting=priorMark with {EventId="conflicting-mark",Quotes=new[]{priorMark.Quotes[0] with {EurDebit=1.1m}}};
        check(Score(d,new[]{facts[0],priorMark,conflicting,detached,facts[2],facts[3]}).RemainingNetVsLiquidateEur is null,
            "same-clock conflicting quote terms remain unknown");
        check(Score(d,new[]{facts[0],priorMark,detached with {ExecutionPrice=116m},facts[2],facts[3]}).Status==
            "FUTURE_EXIT_EXECUTION_BASIS_NOT_EXACT","recovered quote must reproduce actual executable fill price");
        check(Score(d,new[]{facts[0],priorMark,detached with {FeeEur=2m},facts[2],facts[3]}).Status==
            "FUTURE_EXIT_EXECUTION_BASIS_NOT_EXACT","recovered quote must reproduce actual exit fee");
        NativeOriginalManagementLabel Strict(NativeOriginalDecision row,LedgerEvent[] fs)
            =>NativeOriginalManagementLearning.ReconcileIncremental(Receipt(row),d.BookDomain,30,40,true,fs);
        var typed=facts.ToArray();
        typed[3]=typed[3] with {Units=1m,CalibratedThrough=30,FundingFromExclusive=20,Reason="CONDITIONAL_SCENARIO_FUNDING_MODEL_SETTLEMENT"};
        check(Strict(d,typed) is {FundingScope:"EXACT_POST_DECISION_WINDOW_DELTAS",RemainingNetVsLiquidateEur:3m},
            "delayed booking for a verified post-decision reduced-volume window is included once");
        check(Strict(d,facts).RemainingNetVsLiquidateEur is null,
            "legacy cash label without typed funding evidence is not a qualified incremental target");
        var straddle=new[]{facts[0],facts[1],facts[2],typed[3] with{FundingFromExclusive=1,CalibratedThrough=20,Units=2m}};
        check(Strict(d,straddle).Status=="FUNDING_STRADDLES_DECISION_WITHOUT_PREFIX_AMOUNT",
            "nonzero delayed settlement spanning decision requires exact cumulative window witness");
        var wrongVolume=typed.ToArray();wrongVolume[3]=wrongVolume[3] with{Units=2m};
        check(Strict(d,wrongVolume).Status=="FUNDING_INCREMENTAL_EXPOSURE_MISMATCH",
            "delayed settlement must use exposure volume of its own window, not initial volume");
        var wrongStart=typed.ToArray();wrongStart[3]=wrongStart[3] with{FundingFromExclusive=19};
        check(Strict(d,wrongStart).Status=="FUNDING_INCREMENTAL_WINDOW_IDENTITY",
            "a renamed window after REDUCE is rejected");
        var lateDecision=d with {At=25,Units=1m,ManagementBasis=new(position with {Units=1m},q with {At=25},2,0m,true,true)};
        var late=new[]{facts[0],facts[1],facts[2],typed[3] with{FundingFromExclusive=1,CalibratedThrough=20,Units=2m}};
        check(Strict(lateDecision,late).Status=="FUNDING_PRIOR_WINDOW_LATE_NONZERO_CONTRADICTION",
            "nonzero settlement for already ended exposure cannot become value of continuing remaining volume");
        var noCarry=facts.Take(3).ToArray();
        check(Strict(d,noCarry) is {FundingScope:"EXACT_POST_DECISION_WINDOW_DELTAS",RemainingNetVsLiquidateEur:6m},
            "no future funding events with complete funded path qualify without invented funding");
        const long day=86400000L;
        var samples=Enumerable.Range(0,5).Select(i=>new NativeManagementMonetarySample(
            new(d.BookDomain,"ep"+i,"F",i*day+20,i*day+10,2m,1m),i+1,i*day+30,2m,
            NativeOriginalManagementLearning.Target,NativeOriginalManagementEstimator.QualifiedFundingScope)).ToArray();
        var query=new NativeManagementMonetaryState(d.BookDomain,"new","F",5*day+20,5*day+10,3m,1m);
        var duplicate=samples[0] with{DecisionSequence=20,RemainingNetEur=2m};
        var estimator=NativeOriginalManagementEstimator.Fit(d.BookDomain,5*day,samples.Append(duplicate));
        check(estimator.Estimate(query,NativeOriginalManagementEstimator.Modes[1]) is
            {MeanEur:3m,DistinctEpisodes:5,DistinctEntryDays:5},
            "native estimator balances episode identity rather than overlapping receipts and retains five-day support");
        check(NativeOriginalManagementEstimator.Fit(d.BookDomain,4*day+30,samples).Estimate(query,
            NativeOriginalManagementEstimator.Modes[0]) is null,
            "a label maturing exactly at cutoff cannot contribute support");
        check(estimator.Estimate(query with {LiquidateNowCashEur=-1m},NativeOriginalManagementEstimator.Modes[1]) is null,
            "unsupported state does not silently borrow a different conditional cohort");
        bool rejected=false;
        try{NativeOriginalManagementLearning.Reconcile(Receipt(d),"BOOK/S2/OTHER",30,40,true,facts);}catch(ArgumentException){rejected=true;}
        check(rejected,"remaining-management labels cannot migrate across alternative capital books or cost scenarios");
        rejected=false;future=facts.ToArray();future[3]=future[3] with {AvailableAt=41};
        try{Score(d,future);}catch(ArgumentException){rejected=true;}
        check(rejected,"a management label cannot mature before its financing evidence becomes available");
    }
}
