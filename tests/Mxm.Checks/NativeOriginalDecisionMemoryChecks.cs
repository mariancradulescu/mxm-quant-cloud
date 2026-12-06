using System.Text.Json;
using Mxm.Core;

internal static class NativeOriginalDecisionMemoryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L,at=10*day;
        var state=new NativeEurDecisionContext("X","FX",0,new[]{new NativeEurBarState(NativeBarTimeframe.H1,1,true)},0m,.1m,true)
            {MarketState=new decimal?[]{.25m}};
        var payoff=new NativeEurPayoff(10,5,1m,.5m,.8m,.3m,.55m,-1m,2m){LatestEligibleObservationAt=at-1};
        var a=new NativeOriginalDecision("BOOK/S0/A","op","ep",at,"X","F",1,"ADMISSION","LONG_PENDING",
            2m,3m,.2m,0m,4m,new string('a',64),at-1,NativeOriginalPrediction.From(payoff),state);
        var memory=new NativeOriginalDecisionMemory();var admission=memory.Append(a);
        state.MarketState![0]=999m;
        check(NativeOriginalDecisionMemory.Read(admission).Context!.MarketState![0]==.25m,
            "original decision freezes its actual information before later caller mutation");
        var fill=memory.Append(a with {At=at+1,Stage="FILL",Decision="FILLED",Units=1m,RiskEur=1m});
        var outcome=new NativeOriginalFundedOutcome(a.BookDomain,"ep","X","F",1,at+1,at+10,at+20,1m,1m,
            -.4m,-.7m,true,"EXPLICIT_SYNTHETIC_SETTLED_OUTCOME");
        var ae=NativeOriginalDecisionMemory.Score(admission,outcome);
        var fe=NativeOriginalDecisionMemory.Score(fill,outcome);
        check(ae.Status=="RESIZED_VOLUME_NOT_DIRECTLY_COMPARABLE"&&ae.NetErrorEur is null&&
            fe is {Status:"RECONCILED",GrossErrorEur:-1.4m,NetErrorEur:-1.5m,ProbabilityError:-.55m,Brier:.3025m},
            "original fill units risk and EUR errors never use the larger admission reserve as realized reward");
        check(NativeOriginalDecisionMemory.Score(fill,outcome with {Complete=false}).Status=="INCOMPLETE_OUTCOME"&&
            NativeOriginalDecisionMemory.Score(fill,outcome with {FillRiskEur=2m}).Status=="FILL_RISK_MISMATCH",
            "incomplete paths and unmatched fill risk retain their identity without monetary scoring");
        var management=memory.Append(a with {At=at+2,Stage="MANAGEMENT",Decision="HOLD",Units=1m,
            Prediction=a.Prediction! with {Target="REMAINING_VS_LIQUIDATE_NOW"}});
        check(NativeOriginalDecisionMemory.Score(management,outcome).Status=="REMAINING_OUTCOME_NOT_RECONCILED",
            "management remaining reward is not labeled with the whole entry-to-close result");
        var wait=memory.Append(a with {At=at+3,EpisodeId=null,Decision="WAIT_COMMON_CAPITAL"});
        check(NativeOriginalDecisionMemory.Read(wait).EpisodeId is null,
            "WAIT information is conserved without claiming an automatic funded counterfactual");
        var restored=NativeOriginalDecisionMemory.Restore(memory.Snapshot(),at+3);
        check(JsonSerializer.Serialize(restored.Snapshot())==JsonSerializer.Serialize(memory.Snapshot()),
            "original receipt chain restarts without reconstructing predictions");
        void Reject(Action action,string label)
        {bool rejected=false;try{action();}catch(ArgumentException){rejected=true;}check(rejected,label);}
        Reject(()=>NativeOriginalDecisionMemory.Read(fill with {PayloadJson=fill.PayloadJson+" "}),"original payload modification breaks receipt hash");
        Reject(()=>NativeOriginalDecisionMemory.Restore(memory.Snapshot().Skip(1),at+3),"missing original receipt breaks checkpoint sequence");
        Reject(()=>NativeOriginalDecisionMemory.Restore(memory.Snapshot(),at+2),"checkpoint cannot import a future decision");
        Reject(()=>memory.Append(a with {At=at+4,Prediction=a.Prediction! with {LatestEligibleObservationAt=at+4}}),
            "prediction support must mature strictly before the stage decision");
        Reject(()=>NativeOriginalDecisionMemory.Score(fill,outcome with {BookDomain="BOOK/S1/A"}),
            "cost scenarios and alternative capital books cannot exchange original forecast outcomes");
        Reject(()=>memory.Append(a with {At=at+4,ForecastOrigin="RECONSTRUCTED"}),
            "experimental reconstructed estimates cannot enter the original prediction lane");
        var learner=new NativeOriginalForecastFeedback();
        check(!learner.Observe(admission,outcome)&&learner.Observe(fill,outcome),"actual stage learner accepts only reconciled same-volume original forecasts");
        Reject(()=>learner.Observe(fill,outcome),"one financed episode supplies at most one label per stage");
        var monetary=new NativeOriginalFeedbackOptions(MinimumDays:1,PriorDays:1m);
        var independent=monetary with {UseIndependentComponents=true,AdjustGross=false,AdjustNet=true,AdjustProbability=false};
        var typed=payoff with {ExplicitTarget=NativePredictiveTarget.WholeEpisodeMoney};
        check(NativeOriginalPrediction.TargetOf(payoff,true)=="UNKNOWN_TARGET"&&
            NativeOriginalPrediction.TargetOf(typed,true)=="WHOLE_EPISODE"&&
            NativeOriginalPrediction.TargetOf(typed with {ExplicitTarget=NativePredictiveTarget.FavorableExcursion},true)=="FAVORABLE_EXCURSION",
            "strict target identity is explicit and independent of cohort names");
        var componentMemory=new NativeOriginalDecisionMemory();
        var componentReceipt=componentMemory.Append(a with {At=at+1,Stage="FILL",Decision="FILLED",Units=1m,RiskEur=1m,
            Prediction=NativeOriginalPrediction.From(typed,requireExplicitTarget:true)! with {GrossEur=null,PositiveNetProbability=null}});
        var partial=NativeOriginalDecisionMemory.Score(componentReceipt,outcome,true);
        var componentLearner=new NativeOriginalForecastFeedback();
        check(partial is {Status:"RECONCILED",GrossErrorEur:null,NetErrorEur:-1.5m,ProbabilityError:null}&&
            componentLearner.Observe(componentReceipt,outcome,independent),"NET observation without BRUT forecast or probability enters only its own axis");
        Reject(()=>componentLearner.Observe(componentReceipt,outcome,independent),"component learning rejects duplicate stage episode");
        check(componentLearner.Adjust(typed,a.BookDomain,"X","F",1,"FILL",outcome.AvailableAt,1m,.2m,state,independent)==typed,
            "component maturity excludes equal clock");
        var adjustedComponent=componentLearner.Adjust(typed,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,independent);
        check(adjustedComponent.NetMeanEur==.05m&&adjustedComponent.GrossMeanEur==typed.GrossMeanEur&&
            adjustedComponent.ObservedPositiveNetFraction==typed.ObservedPositiveNetFraction&&
            adjustedComponent.OriginalFeedback?.ComponentSupport is {Net:{Episodes:1,Days:1,Shift:-.75m},Gross:{Episodes:0,Shift:null},Probability:{Episodes:0,Shift:null}},
            "component NET only adjusts with separate support and no fabricated zero residuals");
        var grossReceipt=componentMemory.Append(a with {At=at+2,EpisodeId="gross-only",Stage="FILL",Decision="FILLED",Units=1m,RiskEur=1m,
            Prediction=NativeOriginalPrediction.From(typed,requireExplicitTarget:true)! with {NetEur=null,PositiveNetProbability=null}});
        var grossOutcome=outcome with {EpisodeId="gross-only",FillAt=at+2,NetEur=null};
        var grossOpts=independent with {AdjustGross=true,AdjustNet=false};
        check(NativeOriginalDecisionMemory.Score(grossReceipt,grossOutcome,true) is {GrossErrorEur:-1.4m,NetErrorEur:null,ProbabilityError:null}&&
            componentLearner.Observe(grossReceipt,grossOutcome,grossOpts),"reconciled gross can mature separately from unavailable NET");
        var both=independent with {AdjustGross=true,AdjustNet=true,AdjustProbability=true};
        var staged=new NativeOriginalForecastFeedback();
        var stagedReceipt=new NativeOriginalDecisionMemory().Append(a with {At=at+1,Stage="FILL",Decision="FILLED",Units=1m,RiskEur=1m,
            Prediction=NativeOriginalPrediction.From(typed,requireExplicitTarget:true)});
        var priceOnly=outcome with {NetEur=null,AvailableAt=outcome.ClosedAt,GrossAvailableAt=outcome.ClosedAt};
        check(staged.Observe(stagedReceipt,priceOnly,both),"gross is accepted at close before financing settlement");
        var beforeNet=staged.Adjust(typed,a.BookDomain,"X","F",1,"FILL",outcome.ClosedAt+1,1m,.2m,state,both);
        check(beforeNet.OriginalFeedback?.ComponentSupport is {Gross:{Episodes:1,Days:1},Net:{Episodes:0,Shift:null},Probability:{Episodes:0,Shift:null}},
            "unsettled components do not dilute gross support");
        check(staged.Observe(stagedReceipt,outcome with {GrossAvailableAt=outcome.ClosedAt},both),"later NET settlement adds only new axes");
        var afterNet=staged.Adjust(typed,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,both);
        check(afterNet.OriginalFeedback is {Episodes:1,ComponentSupport:{Gross:{Episodes:1},Net:{Episodes:1},Probability:{Episodes:1}}},
            "same episode is not duplicated by later financing maturity");
        Reject(()=>staged.Observe(stagedReceipt,outcome,both),"repeated already matured axes rejected");
        var unsupported=componentLearner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,independent);
        check(unsupported==payoff,"unknown target receives no component adjustment");
        var restoredComponent=NativeOriginalDecisionMemory.Restore(componentMemory.Snapshot(),at+2);
        var rebuilt=new NativeOriginalForecastFeedback();
        check(rebuilt.Observe(restoredComponent.ForEpisode(a.BookDomain,"ep").Single(),outcome,independent)&&
            JsonSerializer.Serialize(rebuilt.Adjust(typed,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,independent))==
            JsonSerializer.Serialize(adjustedComponent),"receipt replay preserves component adjustment without new observations");
        var proxy=payoff with {Cohort="PAV1_LOCAL_ADJACENT_PRICE_PROXY_NOT_REALIZED_LIFECYCLE"};
        var proxyMemory=new NativeOriginalDecisionMemory();
        var proxyReceipt=proxyMemory.Append(a with {At=at+1,Stage="FILL",Decision="FILLED",Units=1m,RiskEur=1m,
            Prediction=NativeOriginalPrediction.From(proxy)});
        check(NativeOriginalDecisionMemory.Score(proxyReceipt,outcome).Status=="FORECAST_TARGET_MISMATCH"&&
            learner.Adjust(proxy,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,monetary)==proxy,
            "barrier and price proxies retain original targets and never learn whole funded episode reward as their own target");
        check(NativeOriginalPrediction.From(payoff with {Cohort="REALIZABLE_SURFACE_CONTEXT_RELATIVE_PRICE_CONDITIONAL_PRICE_PROXY_COST_CEILING_NOT_SETTLEMENT"})!.Target=="PRICE_PROXY",
            "horizon price proxy must not be scored against whole funded episode");
        check(NativeOriginalPrediction.From(payoff with {Cohort="HELD_INCREMENTAL_CONDITIONAL_PRICE_ONLY_NOT_NET_SETTLEMENT"})!.Target=="PRICE_PROXY",
            "conditional incremental price is not whole episode NET");
        check(NativeOriginalPrediction.From(payoff with {Cohort="CENTERED_LOCAL/CORROBORATED_PAV1_DIRECT_PRICE_PROXY"})!.Target=="WHOLE_EPISODE",
            "funded lifecycle prediction corroborated by a price proxy keeps its original primary lifecycle target");
        var unchanged=learner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",outcome.AvailableAt,1m,.2m,state,monetary);
        var corrected=learner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,monetary);
        check(unchanged==payoff&&corrected.GrossMeanEur==.3m&&corrected.NetMeanEur==.05m&&
            corrected.ObservedPositiveNetFraction==payoff.ObservedPositiveNetFraction&&corrected.OriginalFeedback is {Episodes:1,Days:1},
            "equal-clock labels are excluded; BRUT NET correction and probability calibration are independent axes");
        var probability=learner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,
            monetary with {AdjustGross=false,AdjustNet=false,AdjustProbability=true});
        check(probability.GrossMeanEur==payoff.GrossMeanEur&&probability.NetMeanEur==payoff.NetMeanEur&&
            probability.ObservedPositiveNetFraction==.275m,"probability-only calibration preserves the monetary means");
        check(learner.Adjust(payoff,a.BookDomain,"X","F",1,"ADMISSION",at+day,1m,.2m,state,monetary)==payoff&&
            learner.Adjust(payoff,"BOOK/S0/B","X","F",1,"FILL",at+day,1m,.2m,state,monetary)==payoff&&
            learner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,monetary with {Context="REGIME"})==payoff,
            "insufficient stage book or contextual support never falls back to another profitable pool");
        var positive=new NativeOriginalForecastFeedback();positive.Observe(fill,outcome with {GrossEur=2m,NetEur=1.8m});
        var raised=positive.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+day,1m,.2m,state,monetary);
        check(raised.GrossMeanEur==1.5m&&raised.NetMeanEur==1.3m,
            "original decision learning can raise underestimated favorable reward, beyond reducing optimistic forecasts");
        check(learner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+32*day,1m,.2m,state,monetary)==payoff&&
            learner.Adjust(payoff,a.BookDomain,"X","F",1,"FILL",at+32*day,1m,.2m,state,monetary with {LookbackDays=0}).OriginalFeedback is not null,
            "memory support and regularization are explicit research parameters rather than permanent day limits");
    }
}
