using System;
using System.Linq;
using System.Collections.Generic;
using Mxm.Core;
public static class NativeRemainingActionMoneyChecks
{
    public static void Run(Action<bool,string> check)
    {
        const long at=1000000;
        // Segment accounting oracle: 10 EUR reference, a 7 EUR loss at fill
        // and 3 EUR late debit produce a 10 EUR loss, not an entry-life comparison.
        var f=new LedgerClosedFragment("segment","X",10,30,2m,3m,0m,0m,0m,0m,0m,3m,true,"TEST");
        var segment=new NativeExposureSegmentReceipt("segment",20,30,2m,2m,10m,8m,3m,0m,false,"RESIDUAL_LIQUIDATION");
        var unsettled=NativeExposureSegmentAccounting.Reconcile(segment,new(f,0m),false);
        var settled=NativeExposureSegmentAccounting.Reconcile(segment,new(f,-3m),true);
        check(unsettled.FinalOverrunEur is null&&unsettled.OverrunAtFillEur is null&&
            settled.FinalSegmentLossEur==10m&&settled.FinalOverrunEur==2m,"late funding changes reconciled segment overrun; unknown remains unknown");
        var partialSegment=segment with{OriginalUnits=4m,ReferenceLifetimeNetEur=12m,ResidualLifetimeNetAtFillEur=7m,FundingKnownAtFill=true};
        var partialResult=NativeExposureSegmentAccounting.Reconcile(partialSegment,new(f with{CompletesRoundTrip=false},0m),true);
        check(partialResult.FinalSegmentLossEur==2m&&partialResult.FinalOverrunEur==0m,"partial segment includes residual liquidation exactly once");
        LedgerQuote Q(long time,decimal bid,decimal ask)=>new("X",time,bid,ask,1m,1m,.1m,1m,2m)
            {LiquidationSlippagePerSide=0m};
        var held=new LedgerPosition("held","X",1,4m,100m,100L,2m,2m,0m,Q(100,99m,100m),-3m);
        var state=new NativeRemainingMoneyState(held,Q(at,98m,99m),at,at,"SYNTHETIC_CURRENT_FRAME",1m,1m);
        // Current liquidation is -9; lifetime net is -14 with already booked entry fee and funding.
        var adverse=new NativeLifetimeAdverseEvidence("held","X",1,4m,-20m,at-1,"SYNTHETIC_SAME_BASIS",true);
        var risk=NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(state,adverse);
        check(risk is {CurrentLifetimeNetEur:-14m,AdditionalDownsideEur:6m,IsCertifiedLossBound:false},
            "loss already in liquidation equity is not reserved twice");
        var conversionState=state with {Position=held with {EntryConversionRemaining=1m}};
        check(NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(conversionState,adverse) is
            {CurrentLifetimeNetEur:-15m,AdditionalDownsideEur:5m},"booked entry conversion is also sunk in lifetime rebasing");
        var lateState=state with {BookedLateFundingAllocatedToHeld=-3m};
        check(NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(lateState,adverse) is
            {CurrentLifetimeNetEur:-17m,AdditionalDownsideEur:3m},
            "late held funding allocation changes lifetime basis without another cash debit");
        var profitState=state with {CurrentMark=Q(at,110m,111m)};
        check(NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(profitState,adverse) is
            {CurrentLifetimeNetEur:34m,AdditionalDownsideEur:54m},"floating profit giveback is part of residual downside");
        check(NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(state,adverse with {Units=2m}) is null&&
            NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(state,adverse with {SameHeldFragmentAndCompleteMonetaryBasis=false}) is null,
            "original reserve with incompatible fragment or unverified cost basis cannot be rebased");
        NativeRemainingActionPath Path(string id,decimal weight,decimal close,decimal residual,LedgerQuote? closeQ,LedgerQuote? exitQ,
            decimal? funding=0m,decimal? competing=0m)=>new(id,"held","SYNTHETIC_REMAINING_TARGET",
                "SYNTHETIC_PAST_PATH",10L,20L,weight,close,residual,closeQ,exitQ,funding,0m,competing,true,true);
        var closeNow=Path("close",1m,4m,0m,Q(at,98m,99m),null);
        var close=NativeRemainingActionEconomics.Evaluate(state,new[]{closeNow});
        check(close is {Action:"CLOSE",ExpectedIncrementalNet:0m,CurrentLiquidationIncrement:-9m},
            "immediate whole-position modeled liquidation is the zero incremental reference");
        var holdUp=Path("up",1m,0m,4m,null,Q(at+100,104m,105m),-2m,1m);
        var holdDown=Path("down",1m,0m,4m,null,Q(at+100,96m,97m),-2m,1m);
        var hold=NativeRemainingActionEconomics.Evaluate(state,new[]{holdUp,holdDown});
        // Up=+22, down=-10 relative to liquidation now; mean +6, opportunity cost 1.
        check(hold is {Action:"HOLD",ExpectedIncrementalNet:6m,ExpectedUtility:5m,
            PositiveProbability:.5m,NegativeProbability:.5m,MeanGainGivenWin:22m,MeanLossGivenLoss:10m,
            ConditionalRewardRisk:2.2m,NetProfitFactor:2.2m,WorstProjectedIncrementalLoss:10m},
            "complete conditional HOLD distribution includes future funding and competing capital value");
        var reduce=Path("reduce",1m,2m,2m,Q(at,98m,99m),Q(at+100,104m,105m),-1m,.5m);
        var partial=NativeRemainingActionEconomics.Evaluate(state,new[]{reduce});
        // Immediate -5; remaining +7; future funding -1; reference -9 -> +10.
        check(partial is {Action:"REDUCE",ClosedUnits:2m,ResidualUnits:2m,ExpectedIncrementalNet:10m,
            ExpectedUtility:9.5m,ExpectedExitCommissions:2m},
            "REDUCE prices both exit fee floors against one whole-position liquidation reference");
        check(NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {FutureSignedFunding=null}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {CompetingCapitalValue=null}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {AvailableAt=at}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {HistoricalPolicyContinuationOnly=true}}) is null,
            "unknown funding/capital and noncausal or historical-policy-only paths remain unsupported");
        check(NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {ResidualUnits=1m}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {ResidualExitProjection=Q(at,104m,105m)}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {ResidualExitProjection=Q(at+100,104m,105m) with {LiquidationSlippagePerSide=null}}}) is null,
            "unreconciled volumes, incomplete path chronology and missing execution cost are rejected");
        // Explicit side-specific boundary across current reference and both
        // exit legs. A missing executable output is not zero or a thrown
        // identity error in nullable economic/learning interfaces.
        var badMark=Q(at,1m,1m) with {LiquidationSlippagePerSide=2m};
        var badState=state with {CurrentMark=badMark};
        check(NativeRemainingActionEconomics.Evaluate(badState,new[]{reduce}) is null&&
            NativeRemainingActionEconomics.ConservativeCurrentReserve(badState,20m,true) is null&&
            NativeRemainingActionEconomics.RebaseAdverseLifetimeNet(badState,adverse) is null,
            "unsupported current mark cannot generate remaining value or reserve release");
        var badFirst=badMark with {At=at+10};
        var badResidual=badMark with {At=at+100};
        check(NativeRemainingActionEconomics.Evaluate(state,new[]{closeNow with {CloseProjection=badFirst}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{holdUp with {ResidualExitProjection=badResidual}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {CloseProjection=badFirst}}) is null&&
            NativeRemainingActionEconomics.Evaluate(state,new[]{reduce with {ResidualExitProjection=badResidual}}) is null,
            "CLOSE HOLD REDUCE require executable output on every nonempty leg");
        var observed=new NativeObservedHeldState("held","X",1,4m,100m,100L,900L,at,state.CurrentMark,1m,1m,"SOURCE");
        NativeObservedRemainingLabel? Observed(NativeObservedHeldState s,decimal closed,decimal residual,LedgerQuote? one,LedgerQuote? two)
            =>NativeRemainingObservedSettlement.Settle(s,"ID","KEY",closed,residual,one,two,0m,0m,
                closed>0m?"CLOSE":"",residual>0m?"RESIDUAL":"",true);
        var goodFirst=Q(at+10,98m,99m);var goodResidual=Q(at+100,104m,105m);
        check(Observed(observed with {CurrentMark=badMark},2m,2m,goodFirst,goodResidual) is null&&
            Observed(observed,4m,0m,badFirst,null) is null&&
            Observed(observed,0m,4m,null,badResidual) is null&&
            Observed(observed,2m,2m,badFirst,goodResidual) is null&&
            Observed(observed,2m,2m,goodFirst,badResidual) is null,
            "observed label producer returns unresolved for unsupported baseline or any exit leg");
        check(Observed(observed,2m,2m,goodFirst,goodResidual) is {IncrementalNet:11m}&&
            Observed(observed with {Side=-1,CurrentMark=badMark},4m,0m,badFirst,null) is {IncrementalNet:0m},
            "valid partial and short-side modeled output remains eligible");
        var reversed=NativeRemainingActionEconomics.Evaluate(state,new[]{holdDown,holdUp});
        check(reversed is not null&&hold is not null&&reversed.ExpectedIncrementalNet==hold.ExpectedIncrementalNet&&
            reversed.Distribution.SequenceEqual(hold.Distribution),"remaining-action money is stateless and input-order invariant");
        bool duplicate=false;try{NativeRemainingActionEconomics.Evaluate(state,new[]{holdUp,holdUp});}
        catch(ArgumentException){duplicate=true;}
        check(duplicate,"duplicate monetary scenario cannot inflate distribution support");

        // Exercise the same ledger-to-decision authority called by Replay.
        LedgerEvent Fact(string id,long t,string kind,LedgerQuote quote,decimal price=0m,decimal fee=0m)=>
            new(id,t,kind,"held","X",1,4m,price,fee,2m,0m,t-1,t-1,1,"SYNTHETIC",new string('0',64),new[]{quote});
        var atomic=new NativeFundedLedger(0,finalizeClockSampling:true);
        atomic.Apply(Fact("atomic-request",100,"REQUEST_OPEN",Q(100,99m,100m)));
        atomic.FinalizeModelClock(100,true);
        atomic.Apply(Fact("atomic-fill",101,"OPEN_FILL",Q(101,99m,100m),100m,1m));
        atomic.FinalizeModelClock(101,true);
        var covered=NativeFundedLedger.Restore(atomic.Checkpoint());
        var exactWitness=new NativePeakPositionInterval("held","X",1,4m,100m,112m,1m,2m,"SYNTHETIC_FULL_RANGE");
        check(covered.StageModelPeakInterval(101,102,new[]{exactWitness with{Units=3m}},true,"TEST")==null,
            "peak interval cannot omit or change held exposure");
        var bound=covered.StageModelPeakInterval(101,102,new[]{exactWitness},true,"TEST");
        check(bound is {PositiveFloatingUpperEur:48m,PositiveFundingUpperEur:2m,EquityUpperEur:349m},
            "interval upper includes cash, favorable raw side and positive funding without negative fee offset");
        covered=NativeFundedLedger.Restore(covered.Checkpoint());
        covered.Apply(Fact("covered-mark",102,"MARK",Q(102,110m,111m)));
        covered.Apply(Fact("covered-funding",102,"FINANCING",Q(102,110m,111m)) with{SignedFinancingEur=2m});
        covered.FinalizeModelClock(102,true);
        check(covered.ModelPeakEvidence(102,true).DemonstrableContinuousUpperEur==349m,
            "complete interval upper remains available through restore and exposed finalized clock");
        covered.Apply(Fact("covered-next",103,"MARK",Q(103,110m,111m)));
        covered.FinalizeModelClock(103,true);
        check(covered.ModelPeakEvidence(103,true).DemonstrableContinuousUpperEur is null,
            "later missing exposed interval cannot retain a stale continuous peak upper");
        atomic.Apply(Fact("atomic-mark",102,"MARK",Q(102,110m,111m)));
        check(atomic.Summary().ObservedPeakEur==300m,"intra-clock mark does not create permanent peak");
        atomic.Apply(Fact("atomic-funding",102,"FINANCING",Q(102,110m,111m)) with{SignedFinancingEur=-40m});
        atomic.FinalizeModelClock(102,true);
        check(atomic.Summary().ObservedPeakEur==300m&&atomic.ModelPeakEvidence(102,true).DemonstrableContinuousUpperEur is null,
            "funded final clock does not retain pre-funding fictitious peak or certify continuous bound");
        var restoredAtomic=NativeFundedLedger.Restore(atomic.Checkpoint());
        check(restoredAtomic.ModelPeakEvidence(102,true)==atomic.ModelPeakEvidence(102,true),"finalized clock and peak uncertainty survive restart");
        atomic.Apply(Fact("atomic-next",103,"MARK",Q(103,110m,111m)));
        atomic.FinalizeModelClock(103,false);
        check(atomic.ModelPeakEvidence(103,false).CompleteSampledPeakEur is null,"unknown funding blocks sampled peak support");
        // A bounded quote envelope is not a fabricated fresh executable mark.
        // Keep the missing sample forever while preserving a distinct upper.
        var boundedGap=new NativeFundedLedger(0,finalizeClockSampling:true,separateObservedPeakBoundFromMissingSamples:true);
        boundedGap.Apply(Fact("bound-request",100,"REQUEST_OPEN",Q(100,99m,100m)));
        boundedGap.FinalizeModelClock(100,true);
        boundedGap.Apply(Fact("bound-fill",101,"OPEN_FILL",Q(101,99m,100m),100m,1m));
        boundedGap.FinalizeModelClock(101,true);
        check(boundedGap.StageModelPeakInterval(101,102,new[]{exactWitness},true,"SOURCE_RANGE") is not null,
            "complete source envelope stages before an unsupported point valuation");
        boundedGap.Apply(Fact("unsupported-point",102,"MARK",Q(102,99m,100m)) with{Quotes=Array.Empty<LedgerQuote>()});
        boundedGap.FinalizeModelClock(102,true);
        check(boundedGap.Summary().LiquidationEquityEur is null&&boundedGap.Summary().HistoryEvidenceIncomplete&&
            boundedGap.ModelPeakEvidence(102,true) is {CompleteSampledPeakEur:null,DemonstrableContinuousUpperEur:null,UnboundedExposedInterval:false},
            "missing current equity blocks decisions without erasing independently bounded quote history");
        boundedGap=NativeFundedLedger.Restore(boundedGap.Checkpoint());
        check(boundedGap.StageModelPeakInterval(102,103,new[]{exactWitness},true,"SOURCE_RANGE_2") is not null,
            "bounded missing sample survives restart and cannot become an unbounded interval");
        boundedGap.Apply(Fact("fresh-after-gap",103,"MARK",Q(103,100m,101m)));
        boundedGap.FinalizeModelClock(103,true);
        var separated=boundedGap.ModelPeakEvidence(103,true);
        check(separated is {MissingSampledHistory:true,CompleteSampledPeakEur:null,DemonstrableContinuousUpperEur:349m}&&
            boundedGap.ModelRiskBudgetPeak(103,true,true)==349m&&boundedGap.ModelRiskBudgetPeak(103,true,false) is null&&
            boundedGap.Summary().ObservedPeakEur==300m,
            "only the source upper supports underwriting; sampled peak and history remain explicitly incomplete");
        boundedGap.Apply(Fact("unbounded-after-recovery",104,"MARK",Q(104,100m,101m)));
        boundedGap.FinalizeModelClock(104,true);
        check(boundedGap.ModelPeakEvidence(104,true) is {MissingSampledHistory:true,UnboundedExposedInterval:true,DemonstrableContinuousUpperEur:null},
            "a later genuinely unbounded interval revokes the upper without resetting money or peak");
        // Actual ledger chronology: charge due, protective close, delayed
        // exact settlement, all affected source envelopes, then resumed
        // common risk authority. No observation or funding is backdated.
        var recoverable=new NativeFundedLedger(0,finalizeClockSampling:true,
            separateObservedPeakBoundFromMissingSamples:true,trackPeakRecovery:true);
        string proof=new string('a',64),termsHash=new string('b',64);
        LedgerEvent R(string id,long at,string kind,decimal price=0m,decimal fee=0m,decimal units=4m)
            =>Fact(id,at,kind,Q(at,99m,100m),price,fee) with{Units=units,Reason=kind=="REQUEST_OPEN"?"NATIVE_CONDITIONAL_SELECTION":"FIXTURE"};
        recoverable.Apply(R("recover-request",200,"REQUEST_OPEN") with{TracksLateFunding=true});
        recoverable.FinalizeModelClock(200,true);
        recoverable.Apply(R("recover-fill",201,"OPEN_FILL",100m,1m));
        recoverable.FinalizeModelClock(201,true);
        var priceWitness=exactWitness with{FavorableQuotePrice=101m,PositiveFundingUpperEur=0m,SourceIdentity=proof};
        check(recoverable.StagePeakRecoverySource(201,202,new[]{priceWitness},true,proof),
            "retain original price envelope separately from missing funding");
        recoverable.Apply(R("recover-mark",202,"MARK"));
        LedgerEvent Charge(string id,long at,string kind,decimal amount)=>new(id,at,kind,"held","X",1,4m,0m,0m,0m,0m,
            at,202,0,kind==NativeFundedLedger.FundingChargeDueKind?"CONTRACT_CHARGE_OPERANDS_UNKNOWN":"CONDITIONAL_CONTRACT_CHARGE_SETTLEMENT",
            proof,new[]{Q(at,99m,100m)},amount){FundingChargeAt=202,FundingTermsSha256=termsHash};
        recoverable.Apply(Charge("recover-due",202,NativeFundedLedger.FundingChargeDueKind,0m));
        recoverable.Apply(R("recover-close-request",202,"REQUEST_CLOSE"));
        recoverable.FinalizeModelClock(202,false,contractualScheduleComplete:true);
        check(recoverable.ReconstructCumulativePeak(202,false)==null&&recoverable.UnresolvedPeakRecoveryGaps().Length==2,
            "unknown obligation cannot authorize cumulative recovery");
        check(recoverable.StagePeakRecoverySource(202,203,new[]{priceWitness},true,proof),
            "preserve new local source bounds even while prior risk is unresolved");
        recoverable.Apply(R("recover-close-fill",203,"CLOSE_FILL",99m,1m));
        recoverable.FinalizeModelClock(203,false,contractualScheduleComplete:true);
        recoverable=NativeFundedLedger.Restore(recoverable.Checkpoint());
        recoverable.Apply(R("recover-later-mark",210,"MARK"));
        recoverable.Apply(Charge("recover-settle",210,NativeFundedLedger.FundingChargeSettlementKind,2m));
        var beforeRecovery=recoverable.Summary();
        check(recoverable.FundingChargeAuthorityKnown&&recoverable.ModelRiskBudgetPeak(210,true,true)==null,
            "settlement alone cannot erase historical risk authority gap");
        var gapSet=recoverable.UnresolvedPeakRecoveryGaps();
        var bad=gapSet[0].Source! with{KnownAt=211};
        check(recoverable.ReconstructCumulativePeak(210,true,new Dictionary<string,NativePeakRecoverySource>{{gapSet[0].Identity,bad}})==null,
            "future reconstruction evidence cannot restore authority");
        var wrong=gapSet[0].Source! with{Positions=new[]{priceWitness with{Units=3m}}};
        check(recoverable.ReconstructCumulativePeak(210,true,new Dictionary<string,NativePeakRecoverySource>{{gapSet[0].Identity,wrong}})==null,
            "historical exposure cannot be shortened by recovery");
        var receipt=recoverable.ReconstructCumulativePeak(210,true);
        check(receipt is {PositiveLateChargeUpperEur:2m}&&receipt.ReconstructedUpperEur>=305m&&
            recoverable.Summary()==beforeRecovery&&recoverable.ModelRiskBudgetPeak(210,true,true)==receipt.ReconstructedUpperEur&&
            recoverable.ModelPeakEvidence(210,true).MissingSampledHistory&&recoverable.ModelRiskBudgetPeak(210,true,false)==null,
            "all bound historical intervals and unique delayed credit reconstruct cumulative upper without cash or sampled peak reset");
        check(recoverable.ReconstructCumulativePeak(210,true)==null&&recoverable.PeakRecoveryHistory().Length==1,
            "reconstruction idempotence");
        var restoredBudget=new NativePortfolioLossBudget(210,recoverable.Summary().LiquidationEquityEur,
            receipt!.ReconstructedUpperEur,Array.Empty<NativeExposureLoss>(),true,true){RequiresContinuousPeakUpper=true};
        check(recoverable.MatchesRiskPeak(restoredBudget)&&recoverable.MatchesExposureRoster(restoredBudget),
            "restored risk and actual common held pending roster agree before new admission");
        recoverable.FinalizeModelClock(210,true);
        recoverable=NativeFundedLedger.Restore(recoverable.Checkpoint());
        check(recoverable.ModelRiskBudgetPeak(210,true,true)==receipt!.ReconstructedUpperEur&&
            recoverable.PeakRecoveryHistory().Single().Identity==receipt.Identity&&recoverable.FundingChargeSnapshot().Single().SignedDeltaEur==2m,
            "restored book retains reconstructed cumulative upper and unique settlement");
        var ledger=new NativeFundedLedger(0);
        ledger.Apply(Fact("request",100,"REQUEST_OPEN",Q(100,99m,100m)));
        ledger.Apply(Fact("fill",101,"OPEN_FILL",Q(101,99m,100m),100m,1m));
        // MARK is the authoritative ledger valuation event.
        ledger.Apply(new LedgerEvent("mark",at,"MARK","", "",0,0m,0m,0m,0m,0m,at,at,0,"SYNTHETIC",
            new string('0',64),new[]{Q(at,98m,99m)}));
        var riskHeld=new NativeExposureLoss("held","X",false,4m,40m,30m,0m,0m,false,at);
        var budget=new NativePortfolioLossBudget(at,ledger.Summary(at).LiquidationEquityEur,300m,new[]{riskHeld},true,true);
        var execution=new NativeExecutabilityEvidence("X",at,at,true,at+10000,1L,1L,"SYNTHETIC",true,true);
        NativeRemainingActionProposal Proposal(decimal units,NativeRemainingActionPath[] paths,NativeExposureLoss? risk)=>
            new(units,paths,risk,true,true,"SYNTHETIC_ASOF",at,true,true)
            {Transition=new("held","X",4m,at,at+100L,10m,false,"SYNTHETIC_TRANSITION")};
        var closePaths=new[]{closeNow with {PathIdentity="up"},closeNow with {PathIdentity="down"}};
        var proposals=new[]{Proposal(0m,closePaths,null),Proposal(4m,new[]{holdUp,holdDown},riskHeld)};
        var decision=NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,proposals,true);
        check(decision.Decision.Action=="HOLD"&&decision.Decision.ComparableSubsetSuperiority&&
            !decision.Decision.EconomicDominanceDemonstrated&&decision.MatchedScenarioSupport&&decision.Distributions.Length==2,
            "ledger authority selects supported remaining utility, without certifying missing REDUCE volumes");
        var guarded=NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,proposals,true,requireDependenceSupport:true);
        check(guarded.DependenceGuardApplied&&!guarded.Decision.ComparableSubsetSuperiority&&
            !guarded.Decision.EconomicDominanceDemonstrated&&guarded.Decision.Action=="HOLD",
            "insufficient matched dependence support cannot authorize economic management");
        const long day=86400000L;
        var independentClockShape=Enumerable.Range(1,20).Select(i=>new NativeDependenceObservation(i*day,i*day+1000L,1m,10m+(i%3))).ToArray();
        var positive=NativeDependenceSensitivity.PairedAdvantage(independentClockShape,21*day);
        check(positive.Eligible&&positive.AdjustedAdvantage>0m&&!positive.ConfidenceCoverageCertified,
            "conditional paired sensitivity uses real support without certifying independence");
        var overlapping=independentClockShape.Select(x=>x with{AvailableAt=20*day+1000L}).ToArray();
        check(!NativeDependenceSensitivity.PairedAdvantage(overlapping,21*day).Eligible,
            "a single transitive overlap component is not twenty independent days");
        check(!NativeDependenceSensitivity.PairedAdvantage(independentClockShape.Select(x=>x with{Value=-x.Value}),21*day).Eligible,
            "negative paired utility cannot authorize action");
        var unpriced=proposals.Select(p=>p with {Transition=null}).ToArray();
        check(NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,unpriced,true)
            .Decision.SupportedAlternatives==0,"boolean transition support alone cannot authorize economic management");
        var expensive=proposals.Select(p=>p with {Transition=p.Transition! with {AllInAdditionalLossEur=100m}}).ToArray();
        check(NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,expensive,true)
            .Decision.SupportedAlternatives==0,"transition cannot release held risk before the close fill");
        var mismatched=proposals.Select(p=>p.ResidualUnits==0m?p with {Paths=p.Paths.Take(1).ToArray()}:p).ToArray();
        check(!NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,mismatched,true).MatchedScenarioSupport,
            "unmatched scenarios do not become economic comparisons");
        check(NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,proposals,false).Distributions.Length==0,
            "mixed portfolio risk basis cannot authorize economic management");
        var omitted=budget with {HeldAndPending=Array.Empty<NativeExposureLoss>()};
        check(!ledger.MatchesExposureRoster(omitted)&&
            NativeRemainingActionAuthority.Decide(ledger,omitted,riskHeld,execution,at+100,1m,1m,proposals,true)
            .Decision.ProtectiveActionRequired,"an omitted commitment cannot create common capital headroom");
        var restored=NativeFundedLedger.Restore(ledger.Checkpoint());
        var recovered=NativeRemainingActionAuthority.Decide(restored,budget,riskHeld,execution,at+100,1m,1m,proposals,true);
        check(recovered.Decision.Action==decision.Decision.Action&&recovered.Decision.RemainingValue==decision.Decision.RemainingValue,
            "ledger authority reconstructs without prior RAM");

        // Exercise the new complete joint-branch input and actual model
        // reduction request/preview/commit path, not merely a ledger primitive.
        var jointLedger=NativeFundedLedger.Restore(ledger.Checkpoint());
        NativeRemainingJointBatch Joint(NativeRemainingMoneyState current,NativePortfolioLossBudget b)
        {
            long t=current.DecisionAt;
            var templates=new[]{0m,2m,4m}.Select(u=>new NativeRemainingJointTemplate(u,
                u==0m?null:riskHeld with{Units=u,KnownAt=t,StopAndCostLoss=40m,EmpiricalAllInLoss=30m},
                true,true,"SYNTHETIC_JOINT_FEASIBILITY",t,
                new("held","X",4m,t,t+100L,20m,false,"SYNTHETIC_JOINT_TRANSITION"))).ToArray();
            var scenarios=Enumerable.Range(0,2).Select(i=>{
                string id="JOINT_"+i;
                var legs=new[]{0m,2m,4m}.Select(u=>{
                    decimal closeUnits=4m-u;
                    var p=new NativeRemainingActionPath(id,"held","JOINT_SYNTHETIC","SYNTHETIC_SOURCE",10L+i,50L+i,
                        1m,closeUnits,u,closeUnits==0m?null:Q(t+10,98m,99m),
                        u==0m?null:Q(t+100,104m,105m),-u/2m,0m,null,true,true);
                    return new NativeRemainingJointBranch(p,"COMMON_BOOK_"+i,id+"_"+u,30L+i,40L+i,60L+i,
                        u==2m?20m:0m,true,true,true);
                }).ToArray();
                return new NativeRemainingJointScenario(id,legs);
            }).ToArray();
            return new("SYNTHETIC_JOINT_SOURCE",current,b,"JOINT_SYNTHETIC",scenarios,templates);
        }
        var jointState=jointLedger.RemainingMoneyState("held",at,1m,1m)!;
        var jointBatch=Joint(jointState,budget);
        var jointProposals=NativeRemainingJointEvidence.Build(jointState,budget,jointBatch,2,1);
        check(jointProposals.Length==3&&jointProposals.Single(p=>p.ResidualUnits==2m).Paths.All(p=>p.CompetingCapitalValue==0m)&&
            jointProposals.Single(p=>p.ResidualUnits==4m).Paths.All(p=>p.CompetingCapitalValue==20m),
            "matched complete branch outcomes price competing capital on a common reference");
        // Whole-book conditional trajectories: no penalty coefficient or
        // artificial reward for REDUCE. Test affine endpoints, competing use
        // after settlement, and intrapath risk independent of terminal profit.
        NativeRemainingJointBatch Strict(NativeRemainingMoneyState s,NativePortfolioLossBudget b,
            decimal other,bool holdRisk=false,bool premature=false)
        {
            var batch=Joint(s,b);
            return batch with{RequireCommonTrajectoryAuthority=true,Scenarios=batch.Scenarios.Select(sc=>sc with{
                Branches=sc.Branches.Select(br=>{
                    var p=br.Path;long start=b.At,mid=start+10,end=start+100;
                    decimal initial=b.LiquidationEquity!.Value,peak=b.PeakEquity!.Value;
                    decimal net=NativeRemainingActionEconomics.Evaluate(s,new[]{p with{CompetingCapitalValue=0m}})!.ExpectedIncrementalNet;
                    decimal competing=p.ResidualUnits==2m?other:0m;
                    decimal terminal=initial+net+competing;
                    decimal release=p.ClosedUnits>0m?4m:0m;
                    var interval1=new NativeRemainingTrajectoryInterval(start,mid,initial,initial,initial,initial,
                        4m,10m,premature&&p.ResidualUnits==2m?4m:0m,0m,true,true,"SYNTHETIC_1");
                    var interval2=new NativeRemainingTrajectoryInterval(mid,end,initial,terminal,
                        holdRisk&&p.ResidualUnits==4m?.70m*peak:Math.Min(initial,terminal),Math.Max(initial,terminal),
                        p.ResidualUnits,10m,release,competing>0m?4m:0m,true,true,"SYNTHETIC_2");
                    return br with{PortfolioThrough=br.PortfolioFrom+100,PortfolioKnownAt=br.PortfolioFrom+101,
                        OtherPortfolioNet=competing,CommonTrajectory=new(p.PathIdentity,br.BranchReceiptIdentity,
                            br.PortfolioFrom+102,end,peak,competing,new[]{interval1,interval2})};
                }).ToArray()}).ToArray()};
        }
        var strictState=ledger.RemainingMoneyState("held",at,1m,1m)!;
        NativeRemainingActionProposal[] StrictProposals(decimal other,bool risk=false,bool early=false)=>
            NativeRemainingJointEvidence.Build(strictState,budget,Strict(strictState,budget,other,risk,early),2,1);
        NativeRemainingAuthorityDecision StrictDecision(NativeRemainingActionProposal[] pp)=>
            NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,pp,true);
        check(StrictDecision(StrictProposals(0m)).Decision.Action=="HOLD","strict trajectory without incremental competing value selects endpoint HOLD");
        check(StrictDecision(StrictProposals(20m)).Decision.Action=="REDUCE","strict trajectory selects REDUCE only for greater common money");
        check(StrictDecision(StrictProposals(0m,true)).Decision.Action=="REDUCE","strict trajectory rejects profitable HOLD at the exact 30 percent boundary");
        var vetoUnknown=StrictProposals(0m,true).Select(p=>p.ResidualUnits==4m?p:p with{FinanciallyFeasible=null,ExecutionFeasible=null}).ToArray();
        var vetoFallback=StrictDecision(vetoUnknown).Decision;
        check(vetoFallback.Action=="CLOSE"&&vetoFallback.ProtectiveActionRequired&&!vetoFallback.EconomicDominanceDemonstrated&&
            vetoFallback.ProtectiveCloseExecutionFeasible is null&&vetoFallback.SupportedAlternatives==0,
            "HOLD veto persists when other actions lack execution or financial support");
        var vetoExcluded=StrictDecision(vetoUnknown.Select(p=>p.ResidualUnits==4m?p:p with{FinanciallyFeasible=false}).ToArray()).Decision;
        check(vetoExcluded.Action=="CLOSE"&&vetoExcluded.ProtectiveActionRequired&&vetoExcluded.ProtectiveCloseExecutionFeasible==false,
            "protective obligation does not imply executable CLOSE when all alternatives excluded");
        var vetoGuarded=NativeRemainingActionAuthority.Decide(ledger,budget,riskHeld,execution,at+100,1m,1m,
            StrictProposals(0m,true),true,requireDependenceSupport:true);
        check(vetoGuarded.DependenceGuardApplied&&vetoGuarded.Decision.Action=="CLOSE"&&vetoGuarded.Decision.ProtectiveActionRequired&&
            !vetoGuarded.Decision.EconomicDominanceDemonstrated&&vetoGuarded.Decision.SupportedAlternatives==0,
            "dependence fallback preserves known risk veto without economic superiority");
        var incompleteVeto=StrictProposals(0m,true).Select(p=>p.ResidualUnits==0m?p with{CommonTrajectories=null}:p).ToArray();
        check(StrictDecision(incompleteVeto).Decision is {Action:"CLOSE",ProtectiveActionRequired:true,EconomicDominanceDemonstrated:false},
            "incomplete sibling trajectory cannot erase a validated HOLD veto");
        var prematureRefusal=StrictProposals(20m,false,true);
        check(prematureRefusal.Length>0&&prematureRefusal.All(p=>p.StrictEconomicComparisonRefused)&&
            !StrictDecision(prematureRefusal).MatchedScenarioSupport,
            "premature release is explicitly rejected before optimization");
        var sparseStrict=NativeRemainingJointEvidence.Build(strictState,budget,Strict(strictState,budget,0m,true),3,1);
        var sparseReview=StrictDecision(sparseStrict);
        check(sparseStrict.All(p=>p.StrictEconomicComparisonRefused)&&
            sparseReview.MonetaryStatus=="STRICT_COMMON_TRAJECTORY_PRODUCER_REFUSED"&&
            sparseReview.Decision is {Action:"CLOSE",ProtectiveActionRequired:true,EconomicDominanceDemonstrated:false}&&
            !sparseReview.MatchedScenarioSupport&&sparseReview.Distributions.Length==0,
            "producer preserves a bound veto when origin support fails");
        var missingStrict=Strict(strictState,budget,0m,true);
        missingStrict=missingStrict with{Scenarios=missingStrict.Scenarios.Select(sc=>sc with{
            Branches=sc.Branches.Where(br=>br.Path.ResidualUnits!=0m).ToArray()}).ToArray()};
        var missingReview=StrictDecision(NativeRemainingJointEvidence.Build(strictState,budget,missingStrict,2,1));
        check(missingReview.Decision is {Action:"CLOSE",ProtectiveActionRequired:true,EconomicDominanceDemonstrated:false}&&
            !missingReview.MatchedScenarioSupport,"producer preserves a bound veto when a sibling is absent");
        var noRiskSparse=StrictDecision(NativeRemainingJointEvidence.Build(strictState,budget,Strict(strictState,budget,0m),3,1));
        check(!noRiskSparse.Decision.ProtectiveActionRequired&&!noRiskSparse.MatchedScenarioSupport,
            "unqualified strict comparison without a risk veto is not a fabricated protective close");
        var strictLedger=NativeFundedLedger.Restore(ledger.Checkpoint());
        var strictIntent=NativeRemainingReductionExecution.Request(strictLedger,budget,riskHeld,execution,at+100,1m,1m,
            StrictProposals(20m),true,true,"strict-request",new string('c',64));
        check(strictIntent is {RequiresCommonTrajectoryAuthority:true}&&strictLedger.Summary().UsedMarginEur==8m,
            "strict request keeps original committed margin");
        if(strictIntent is null)throw new InvalidOperationException("STRICT_INTENT");
        strictLedger=NativeFundedLedger.Restore(strictLedger.Checkpoint());
        long strictLater=at+1;
        strictLedger.Apply(new LedgerEvent("strict-mark",strictLater,"MARK","","",0,0m,0m,0m,0m,0m,strictLater,strictLater,0,
            "SYNTHETIC",new string('c',64),new[]{Q(strictLater,98m,99m)}));
        var strictHeld=riskHeld with{KnownAt=strictLater};
        var strictBudget=budget with{At=strictLater,LiquidationEquity=strictLedger.Summary().LiquidationEquityEur,HeldAndPending=new[]{strictHeld}};
        var strictExecution=execution with{At=strictLater,KnownAt=strictLater};
        var strictNext=strictLedger.RemainingMoneyState("held",strictLater,1m,1m)!;
        var strictLegacy=NativeRemainingJointEvidence.Build(strictNext,strictBudget,Joint(strictNext,strictBudget),2,1);
        var strictBefore=strictLedger.Summary();
        check(NativeRemainingReductionExecution.Fill(strictLedger,strictIntent,strictBudget,strictHeld,strictExecution,strictLater+100,1m,1m,
            strictLegacy,true,true,0m,"strict-downgrade")==null&&strictLedger.Summary()==strictBefore,
            "strict request cannot downgrade to terminal-only evidence at fill");
        check(NativeRemainingReductionExecution.Fill(strictLedger,strictIntent with{RequiresCommonTrajectoryAuthority=false},strictBudget,strictHeld,strictExecution,strictLater+100,1m,1m,
            strictLegacy,true,true,0m,"strict-forged-downgrade")==null&&strictLedger.Summary()==strictBefore,
            "restored ledger binds trajectory requirement independently of caller intent");
        var forgedStrictFill=new LedgerEvent("strict-direct-fill",strictLater,"CLOSE_FILL","held","X",1,2m,98m,1m,0m,0m,
            strictLater,strictLater,1,NativeRemainingReductionExecution.Reason,new string('c',64),new[]{Q(strictLater,98m,99m)})
            {RequiresCommonTrajectoryAuthority=true,CommonTrajectoryDecisionHash=new string('d',64),ObservedExitSlippagePerSide=0m};
        bool directRejected=false;
        try{strictLedger.Apply(forgedStrictFill);}catch(ArgumentException ex){directRejected=ex.Message=="NATIVE_LEDGER_TRAJECTORY_AUTHORITY_REQUIRED";}
        check(directRejected&&strictLedger.Summary()==strictBefore,"direct ledger caller cannot forge strict revalidation using a flag or hash");
        // A genuine strict request was booked above. New mature bound veto
        // is supplied at the later clock, then the actual ledger (not a local
        // flag) retains the obligation across complete loss of the caller intent.
        var strictProtective=NativeFundedLedger.Restore(strictLedger.Checkpoint());
        var veto=NativeRemainingJointEvidence.Build(strictNext,strictBudget,Strict(strictNext,strictBudget,0m,true),3,1);
        var vetoReview=NativeRemainingActionAuthority.Decide(strictProtective,strictBudget,strictHeld,strictExecution,
            strictLater+100,1m,1m,veto,true);
        check(vetoReview.Decision.ProtectiveActionRequired&&vetoReview.Decision.Assessments.Any(a=>
            a.Action=="HOLD"&&a.ProtectionStatus=="INADMISSIBLE"),"new strict later HOLD veto is independently evaluated");
        var beforeVeto=strictProtective.Summary();
        var obligation=strictProtective.TryPersistStrictProtection(strictBudget,strictHeld,strictExecution,strictLater+100,
            1m,1m,veto,true,"strict-protective-supersession",false);
        check(obligation is {SupersededStrictDecisionHash.Length:64}&&strictProtective.Summary().CashEur==beforeVeto.CashEur&&
            strictProtective.Summary().UsedMarginEur==8m&&strictProtective.Summary().PendingIntents==1&&
            strictProtective.Summary().OpenPositions==1,"actual strict request supersession keeps full held and pending exposure");
        var cold=NativeFundedLedger.Restore(strictProtective.Checkpoint());
        check(cold.PendingStrictProtection("held")==obligation,"model obligation reconstructed from ledger without prior caller intent");
        long unsupportedClock=strictLater+1;
        var unsupportedQuote=Q(unsupportedClock,1m,1m) with {LiquidationSlippagePerSide=2m};
        cold.Apply(new LedgerEvent("strict-unsupported-mark",unsupportedClock,"MARK","","",0,0m,0m,0m,0m,0m,
            unsupportedClock,unsupportedClock,0,"SYNTHETIC",new string('c',64),new[]{unsupportedQuote}));
        var unsupportedExecution=strictExecution with{At=unsupportedClock,KnownAt=unsupportedClock,OpenNow=true};
        var beforeUnsupported=cold.Checkpoint();
        check(cold.TrySettleStrictProtection("held",unsupportedClock,unsupportedQuote,unsupportedExecution,true,"unsupported-fill")==null&&
            cold.Checkpoint()==beforeUnsupported&&cold.PendingStrictProtection("held")==obligation&&
            cold.Summary() is {LiquidationEquityEur:null,OpenPositions:1,PendingIntents:1,UsedMarginEur:8m},
            "strict persistent protection does not release held margin on an unsupported modeled execution");
        cold=NativeFundedLedger.Restore(cold.Checkpoint());
        long nextClock=strictLater+2;
        var nextQuote=Q(nextClock,98m,99m);
        cold.Apply(new LedgerEvent("strict-protective-next",nextClock,"MARK","","",0,0m,0m,0m,0m,0m,nextClock,nextClock,0,
            "SYNTHETIC",new string('c',64),new[]{nextQuote}));
        var unavailable=strictExecution with{At=nextClock,KnownAt=nextClock,OpenNow=false};
        var preUnavailable=cold.Summary();
        check(cold.TrySettleStrictProtection("held",nextClock,null,unavailable,true,"missing")==null&&
            cold.TrySettleStrictProtection("held",nextClock,nextQuote,unavailable,true,"closed")==null&&
            cold.TrySettleStrictProtection("held",nextClock,nextQuote,unavailable with{OpenNow=true},false,"disabled")==null&&
            cold.Summary()==preUnavailable&&cold.PendingStrictProtection("held")==obligation,
            "unknown and unavailable execution never release strict protective exposure");
        bool bypass=false;
        try{cold.Apply(Fact("strict-protective-bypass",nextClock,"CLOSE_FILL",nextQuote,98m,1m));}
        catch(ArgumentException){bypass=true;}
        check(bypass&&cold.Summary()==preUnavailable,"public close cannot bypass persisted strict protective execution");
        check(cold.TrySettleStrictProtection("held",nextClock,nextQuote,unavailable with{OpenNow=true},true,"strict-protective-fill")
            is {CompletesRoundTrip:true}&&cold.Summary() is {CashEur:290m,UsedMarginEur:0m,PendingIntents:0,OpenPositions:0}&&
            cold.PendingStrictProtection("held")==null,"later legitimate model fill settles reconstructed obligation exactly once");
        var strictUpdated=NativeRemainingJointEvidence.Build(strictNext,strictBudget,Strict(strictNext,strictBudget,20m),2,1);
        check(NativeRemainingReductionExecution.Fill(strictLedger,strictIntent,strictBudget,strictHeld,strictExecution,strictLater+100,1m,1m,
            strictUpdated,true,true,0m,"strict-fill") is not null&&strictLedger.Summary() is {CashEur:294m,UsedMarginEur:4m},
            "strict whole-book decision consumed by actual modeled partial settlement");
        var missingBranches=jointBatch.Scenarios[0].Branches.Select((x,i)=>i==0?x with{OtherPortfolioNet=null}:x).ToArray();
        check(NativeRemainingJointEvidence.Build(jointState,budget,jointBatch with{Scenarios=new[]{
            jointBatch.Scenarios[0] with{Branches=missingBranches},jointBatch.Scenarios[1]}},2,1).Length==0,
            "unknown competing portfolio outcome cannot become zero");
        var clonedScenario=jointBatch.Scenarios[0] with {Identity="CLONE",Branches=jointBatch.Scenarios[0].Branches.Select(x=>
            x with{Path=x.Path with{PathIdentity="CLONE"},BranchReceiptIdentity=x.BranchReceiptIdentity+"_COPY"}).ToArray()};
        check(NativeRemainingJointEvidence.Build(jointState,budget,jointBatch with{Scenarios=jointBatch.Scenarios.Append(clonedScenario).ToArray()},2,1).Length==0,
            "renamed scenario and receipt cannot duplicate the same physical common-book window");
        var reusedReceipt=jointBatch.Scenarios[1] with {Branches=jointBatch.Scenarios[1].Branches.Select((x,i)=>
            x with{BranchReceiptIdentity=jointBatch.Scenarios[0].Branches[i].BranchReceiptIdentity}).ToArray()};
        check(NativeRemainingJointEvidence.Build(jointState,budget,jointBatch with{Scenarios=new[]{jointBatch.Scenarios[0],reusedReceipt}},2,1).Length==0,
            "a receipt cannot support more than one historical scenario");
        check(!NativeRemainingActionAuthority.Decide(jointLedger,budget,riskHeld,execution,at+100,1m,1m,
            new[]{jointProposals[0]},true).MatchedScenarioSupport,"a single alternative is not a matched comparison");
        var jointReview=NativeRemainingActionAuthority.Decide(jointLedger,budget,riskHeld,execution,at+100,1m,1m,jointProposals,true);
        check(jointReview.Decision.Action=="REDUCE"&&jointReview.Decision.ResidualUnits==2m&&jointReview.Decision.ComparableSubsetSuperiority,
            "matched conditional portfolio utility selects a genuine reduction");
        var intent=NativeRemainingReductionExecution.Request(jointLedger,budget,riskHeld,execution,at+100,1m,1m,
            jointProposals,true,true,"joint-request",new string('a',64));
        check(intent is not null&&jointLedger.Summary() is {CashEur:299m,UsedMarginEur:8m,PendingIntents:1},
            "economic reduction intent retains full held capital");
        if(intent is null)throw new InvalidOperationException("SYNTHETIC_JOINT_INTENT");
        long later=at+1;
        jointLedger.Apply(new LedgerEvent("joint-mark",later,"MARK","","",0,0m,0m,0m,0m,0m,later,later,0,
            "SYNTHETIC",new string('a',64),new[]{Q(later,98m,99m)}));
        var newHeld=riskHeld with{KnownAt=later};
        var laterBudget=budget with{At=later,LiquidationEquity=jointLedger.Summary().LiquidationEquityEur,HeldAndPending=new[]{newHeld}};
        var laterExecution=execution with{At=later,KnownAt=later};
        var laterState=jointLedger.RemainingMoneyState("held",later,1m,1m)!;
        var laterBatch=Joint(laterState,laterBudget);
        var laterProposals=NativeRemainingJointEvidence.Build(laterState,laterBudget,laterBatch,2,1);
        var protective=NativeFundedLedger.Restore(jointLedger.Checkpoint());
        var beforeProtective=protective.Summary();
        protective.Apply(new LedgerEvent("global-replace",later,"MODEL_GLOBAL_PROTECTION_SUPERSEDE","held","X",1,4m,
            0m,0m,0m,0m,later,later,1,NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason,new string('a',64),Array.Empty<LedgerQuote>()));
        check(protective.Summary().CashEur==beforeProtective.CashEur&&protective.Summary().UsedMarginEur==beforeProtective.UsedMarginEur&&
            protective.Summary().PendingIntents==1,"global protection atomically supersedes REDUCE without releasing exposure");
        var beforeFailedFill=jointLedger.Summary();
        check(NativeRemainingReductionExecution.Fill(jointLedger,intent,laterBudget,newHeld,laterExecution,later+100,1m,1m,
            laterProposals,true,true,1000m,"joint-rejected")==null&&jointLedger.Summary()==beforeFailedFill,
            "fill revalidation includes competing pending margin and is nonmutating on rejection");
        check(NativeRemainingReductionExecution.Fill(jointLedger,intent,laterBudget,newHeld,laterExecution,later+100,1m,1m,
            laterProposals,true,true,0m,"joint-risk-rejected",_=>1000m)==null&&jointLedger.Summary()==beforeFailedFill,
            "actual residual price and cost floor is underwritten before settlement");
        check(NativeRemainingReductionExecution.Fill(jointLedger,intent,laterBudget,newHeld,laterExecution,later+100,1m,1m,
            laterProposals,true,true,null,"joint-pending-unknown")==null&&jointLedger.Summary()==beforeFailedFill,
            "unknown pending resources do not authorize a reduction fill");
        // 290 EUR pre-equity, 350 upper, 45 headroom; one additional exit
        // fee leaves 289 and only 44 headroom. A 44.5 reserve must fail,
        // although substituting the 300 observed peak would accept it.
        var highPeak=laterBudget with{PeakEquity=350m};
        var highProposals=NativeRemainingJointEvidence.Build(laterState,highPeak,Joint(laterState,highPeak),2,1);
        check(highPeak.Headroom==45m&&NativeRemainingActionAuthority.Decide(jointLedger,highPeak,newHeld,laterExecution,later+100,1m,1m,
            highProposals,true).Decision.Action=="REDUCE","higher upper still permits the pre-settlement economic instruction");
        check(NativeRemainingReductionExecution.Fill(jointLedger,intent,highPeak,newHeld,laterExecution,later+100,1m,1m,
            highProposals,true,true,0m,"peak-upper-post-fee-rejected",_=>44.5m)==null&&jointLedger.Summary()==beforeFailedFill,
            "post-reduction risk must keep the conservative peak after additional exit fee");
        var explicitUpper=highPeak with{RequiresContinuousPeakUpper=true};
        check(!jointLedger.MatchesRiskPeak(explicitUpper)&&jointLedger.RebaseRiskAfterSettlement(explicitUpper,explicitUpper.HeldAndPending) is null,
            "legacy ledger cannot certify a continuous upper merely from a supplied number");
        // A permitted reduction on the higher conservative basis retains
        // that reference even when the caller discards the returned budget.
        var retainedLedger=NativeFundedLedger.Restore(jointLedger.Checkpoint());
        var retainedFill=NativeRemainingReductionExecution.Fill(retainedLedger,intent,highPeak,newHeld,laterExecution,later+100,1m,1m,
            highProposals,true,true,0m,"retained-high-peak-fill");
        check(retainedFill is not null&&retainedLedger.RetainedUnderwritingPeakFloorEur==350m&&
            retainedLedger.Summary().ObservedPeakEur==300m,"retained risk floor is separate from sampled peak");
        if(retainedFill is null)throw new InvalidOperationException("RETAINED_HIGH_PEAK_FILL");
        var retainedRestart=NativeFundedLedger.Restore(retainedLedger.Checkpoint());
        var degraded=laterBudget with{LiquidationEquity=retainedFill.Summary.LiquidationEquityEur,
            HeldAndPending=new[]{retainedFill.ResidualRisk}};
        check(retainedRestart.RetainedUnderwritingPeakFloorEur==350m&&!retainedRestart.MatchesRiskPeak(degraded),
            "restored book rejects a lower peak in subsequent same-clock underwriting");
        var jointFill=NativeRemainingReductionExecution.Fill(jointLedger,intent,laterBudget,newHeld,laterExecution,later+100,1m,1m,
            laterProposals,true,true,0m,"joint-fill");
        check(jointFill is not null&&jointFill.ResidualState.Position.Units==2m&&
            jointLedger.Summary() is {CashEur:294m,UsedMarginEur:4m,PendingIntents:0,OpenPositions:1,CompleteRoundTrips:0},
            "actual economic reduction fill settles common cash and retains residual exposure");
        if(jointFill is null)throw new InvalidOperationException("SYNTHETIC_JOINT_FILL");
        var rebased=NativeFundedLedger.Restore(jointLedger.Checkpoint()).RebaseRiskAfterSettlement(highPeak,new[]{jointFill.ResidualRisk});
        check(rebased is {PeakEquity:350m,Headroom:44m},"same-clock settlement and checkpoint preserve conservative risk reference");
        check(jointLedger.MatchesExposureRoster(laterBudget with{LiquidationEquity=jointFill.Summary.LiquidationEquityEur,
            HeldAndPending=new[]{jointFill.ResidualRisk}}),"next allocation sees only the confirmed residual roster");

        // CLOSE has the same later-quote economic veto as REDUCE. Small fixture
        // disables only the separately tested dependence gate, not money/risk.
        NativeRemainingActionProposal[] CloseBest(NativeFundedLedger l,NativePortfolioLossBudget b)
        {
            var s=l.RemainingMoneyState("held",b.At,1m,1m)!;
            var batch=Joint(s,b);
            batch=batch with{Scenarios=batch.Scenarios.Select(x=>x with{Branches=x.Branches.Select(y=>y with{
                OtherPortfolioNet=0m,Path=y.Path.ResidualUnits==0m?y.Path:y.Path with{
                    ResidualExitProjection=Q(b.At+100,90m,91m)}}).ToArray()}).ToArray()};
            return NativeRemainingJointEvidence.Build(s,b,batch,2,1);
        }
        var closeLedger=NativeFundedLedger.Restore(ledger.Checkpoint());
        var closeBest=CloseBest(closeLedger,budget);
        var closeBefore=closeLedger.Summary();
        check(NativeRemainingCloseExecution.Request(closeLedger,budget,riskHeld,execution,at+100,1m,1m,
            closeBest,true,true,"close-dependence-refused",new string('b',64)) is null&&closeLedger.Summary()==closeBefore,
            "economic CLOSE cannot bypass the default dependence authority");
        var closeIntent=NativeRemainingCloseExecution.Request(closeLedger,budget,riskHeld,execution,at+100,1m,1m,
            closeBest,true,true,"close-request",new string('b',64),requireDependenceSupport:false);
        check(closeIntent is not null&&closeLedger.Summary() is {CashEur:299m,UsedMarginEur:8m,PendingIntents:1},
            "economic CLOSE request retains all capital and exposure");
        if(closeIntent is null)throw new InvalidOperationException("SYNTHETIC_ECONOMIC_CLOSE_INTENT");
        var protectiveClose=NativeFundedLedger.Restore(closeLedger.Checkpoint());
        protectiveClose.Apply(new LedgerEvent("protective-close-supersede",at,"MODEL_GLOBAL_PROTECTION_SUPERSEDE","held","X",1,4m,
            0m,0m,0m,0m,at,at,1,NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason,new string('b',64),Array.Empty<LedgerQuote>()));
        check(protectiveClose.Summary().CashEur==299m&&protectiveClose.Summary().UsedMarginEur==8m&&
            protectiveClose.Summary().PendingIntents==1,"protective CLOSE supersedes economic intent without a statistical veto or risk release");
        var expiredClose=NativeFundedLedger.Restore(closeLedger.Checkpoint());
        check(NativeRemainingCloseExecution.Expire(expiredClose,closeIntent,closeIntent.ExpiresAt+1,"close-expired")&&
            expiredClose.Summary().CashEur==299m&&expiredClose.Summary().OpenPositions==1&&expiredClose.Summary().PendingIntents==0,
            "untransmitted economic close expiry retains the held position after restoration");
        closeLedger=NativeFundedLedger.Restore(closeLedger.Checkpoint());
        closeLedger.Apply(new LedgerEvent("economic-close-mark",later,"MARK","","",0,0m,0m,0m,0m,0m,later,later,0,
            "SYNTHETIC",new string('b',64),new[]{Q(later,98m,99m)}));
        var closeBudget=laterBudget with{PeakEquity=310m,LiquidationEquity=closeLedger.Summary().LiquidationEquityEur};
        var closeFillBefore=closeLedger.Summary();
        var changed=NativeRemainingJointEvidence.Build(closeLedger.RemainingMoneyState("held",later,1m,1m)!,closeBudget,
            Joint(closeLedger.RemainingMoneyState("held",later,1m,1m)!,closeBudget),2,1);
        check(NativeRemainingCloseExecution.Fill(closeLedger,closeIntent,closeBudget,newHeld,laterExecution,later+100,1m,1m,
            changed,true,true,"economic-close-changed",requireDependenceSupport:false) is null&&closeLedger.Summary()==closeFillBefore,
            "changed later-quote economic authority rejects CLOSE without ledger mutation");
        var closeFill=NativeRemainingCloseExecution.Fill(closeLedger,closeIntent,closeBudget,newHeld,laterExecution,later+100,1m,1m,
            CloseBest(closeLedger,closeBudget),true,true,"economic-close-fill",requireDependenceSupport:false);
        check(closeFill is not null&&closeLedger.Summary() is {CashEur:290m,UsedMarginEur:0m,PendingIntents:0,OpenPositions:0,CompleteRoundTrips:1}&&
            NativeFundedLedger.Restore(closeLedger.Checkpoint()).RetainedUnderwritingPeakFloorEur==310m,
            "only economically revalidated full CLOSE settles one trip and preserves the conservative peak");

        // A modeled REDUCE must settle its own requested volume and reason.
        // Rejected events cannot mutate money, positions, pending or event chain.
        const string reductionReason="MODEL_UNTRANSMITTED_INTEGRATED_FAVORABLE_REDUCTION";
        void RejectUnchanged(LedgerEvent e,string label)
        {
            var before=ledger.Summary();
            bool rejected=false;
            try{ledger.Apply(e);}catch(ArgumentException){rejected=true;}
            check(rejected&&ledger.Summary()==before,label);
        }
        var reductionRequest=Fact("reduce-request",at+1,"REQUEST_CLOSE",Q(at+1,98m,99m)) with
            {Units=2m,Reason=reductionReason};
        RejectUnchanged(reductionRequest with {Units=0m},"zero-volume modeled reduction rejected");
        RejectUnchanged(reductionRequest with {Units=5m},"oversized modeled reduction rejected");
        RejectUnchanged(reductionRequest with {Units=4m},"full volume is not an economic reduction");
        var whole=NativeSimulatedCloseLifecycle.CanonicalCloseInstruction(
            new(NativeSimulatedCloseLifecycle.AdaptiveContinuationReduction,4m),4m);
        check(whole.Reason==NativeSimulatedCloseLifecycle.AdaptiveContinuationClose&&whole.Units==4m,
            "full-volume adaptive reduction becomes CLOSE before booking");
        RejectUnchanged(reductionRequest with {Side=-1},"wrong-side modeled reduction rejected");
        ledger.Apply(reductionRequest);
        check(ledger.Summary() is {CashEur:299m,UsedMarginEur:8m,PendingIntents:1},
            "reduction request does not release cash or held margin");
        var reductionFill=Fact("reduce-fill",at+2,"CLOSE_FILL",Q(at+2,98m,99m),98m,1m) with
            {Units=2m,Reason=reductionReason};
        RejectUnchanged(reductionFill with {Units=3m},"fill exceeding reduction instruction rejected");
        RejectUnchanged(reductionFill with {Units=1m},"incomplete modeled reduction fill rejected");
        RejectUnchanged(reductionFill with {Reason="SYNTHETIC"},"unattributed modeled reduction rejected");
        ledger.Apply(reductionFill);
        check(ledger.Summary() is {CashEur:294m,UsedMarginEur:4m,OpenPositions:1,PendingIntents:0,CompleteRoundTrips:0},
            "only attributable reduction fill releases margin and settles costs without completing the trip");
        check(ledger.ClosedFragments().Single() is {Units:2m,CompletesRoundTrip:false},
            "reduction fragment preserves residual position identity");
        var wholeResidual=NativeSimulatedCloseLifecycle.CanonicalCloseInstruction(
            new("INTEGRATED_FAVORABLE_REDUCTION",2m),2m);
        check(!NativeSimulatedCloseLifecycle.IsReductionReason("MODEL_UNTRANSMITTED_"+wholeResidual.Reason),
            "zero residual is a whole-position close, not a second reduction");
        var closeRest=Fact("close-rest-request",at+3,"REQUEST_CLOSE",Q(at+3,98m,99m)) with
            {Units=2m,Reason="MODEL_UNTRANSMITTED_"+wholeResidual.Reason};
        ledger.Apply(closeRest);
        ledger.Apply(Fact("close-rest-fill",at+4,"CLOSE_FILL",Q(at+4,98m,99m),98m,1m) with
            {Units=2m,Reason=closeRest.Reason});
        check(ledger.Summary() is {CashEur:289m,UsedMarginEur:0m,OpenPositions:0,PendingIntents:0,CompleteRoundTrips:1},
            "full residual close completes exactly one trip");
    }
}
