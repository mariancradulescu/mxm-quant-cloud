using System.Text.Json;
using Mxm.Core;
internal static class NativeRestartExposureReconciliationChecks
{
    internal static void Run(Action<bool,string> check)
    {
        string label="MXM/"+new string('a',64);
        var p=new NativeRecoveryPosition("P","EURUSD",1,60m,10,1m,2m,8m,.9m,null,label,"");
        var q=new NativeRecoveryPending("O2","GBPUSD",-1,20m,1m,20,4m,1.1m,null,"MXM/"+new string('b',64),"");
        var d1=new NativeRecoveryDeal("D1","O1","P","EURUSD",1,100m,1m,10,"Opening","Filled",label,"");
        var d2=new NativeRecoveryDeal("D2","O3","P","EURUSD",-1,40m,1m,30,"Closing","Filled",label,"");
        var s=new NativeRecoverySnapshot("A","EUR",40,300m,302m,8m,294m,0m,new[]{p},new[]{q},
            Array.Empty<NativeRecoveryOrder>(),new[]{d1,d2},Array.Empty<NativeRecoverySettlement>(),Array.Empty<NativeRecoveryCashflow>());
        NativeAcquiredRecovery A(NativeRecoverySnapshot x)=>new("OBSERVED",x,true,true,true,false,0,0,4m,Array.Empty<string>(),null);
        var first=NativeRestartExposureReconciliation.Assess(A(s));
        // New object graph, no reference to prior acquisition/session/model.
        var clone=JsonSerializer.Deserialize<NativeRecoverySnapshot>(JsonSerializer.Serialize(s))!;
        var second=NativeRestartExposureReconciliation.Assess(A(clone));
        check(JsonSerializer.Serialize(first)==JsonSerializer.Serialize(second),"stateless held and pending readback reconstructs identical observation from new source object graph");
        check(first.AllHeldVolumeArithmeticMatched&&first.Held[0].ReconstructedUnits==60m&&first.AllPendingIdentityObserved&&first.JointMarginEstimateEur==12m,"partial close and current pending margin arithmetic");
        check(!first.OrdersEnabled&&!first.MayRepeatRequest&&!first.GlobalDrawdownCertified&&!first.LifetimeHistoryCertified,"restart arithmetic never authorizes orders or certifies lifetime history");
        var missing=NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d2}}));
        check(!missing.AllHeldVolumeArithmeticMatched&&!missing.OrdersEnabled,"missing opening history is not reconstructed from current held units");
        var wrong=NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d1,d2 with {Symbol="GBPUSD"}}}));
        check(!wrong.AllHeldVolumeArithmeticMatched,"contradictory deal instrument fails held arithmetic");
        var duplicate=NativeRestartExposureReconciliation.Assess(A(s with {Pending=new[]{q with {Label=label}}}));
        check(duplicate.AmbiguousRequestIdentities.Length==1&&!duplicate.MayRepeatRequest,"same creation label across different exposure identities is ambiguous");
        var terminal=new NativeRecoveryOrder("O2","GBPUSD","",-1,20m,0m,20,"Cancelled",q.Label,"");
        check(!NativeRestartExposureReconciliation.Assess(A(s with {Orders=new[]{terminal}})).AllPendingIdentityObserved,"terminal historical order cannot silently reconcile active pending");
        var unknownMargin=NativeRestartExposureReconciliation.Assess(A(s with {Pending=new[]{q with {EstimatedMarginEur=null}}}));
        check(unknownMargin.JointMarginEstimateEur is null,"missing pending margin remains unknown");
        check(NativeRestartExposureReconciliation.Assess(A(s) with {CurrentInventoryStable=false}).Status=="RETRY_NATIVE_SOURCE","unstable inventory cannot supply restart reconciliation");
        check(first.Pending[0].CurrentServerExposureObserved&&!first.Pending[0].HistoricalOrderLinkSupported&&
            !first.Pending[0].OriginalIntentReconstructed&&!first.Pending[0].ResidualVolumeReconciled&&!first.AllPendingHistoricalLinksSupported,
            "active server pending is observed but historical intent and residual not inferred");
        var partiallyFilled=d1 with {Status="PartiallyFilled"};
        check(NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{partiallyFilled,d2}})).AllHeldVolumeArithmeticMatched,
            "official partial filled deal volume is counted once");
        foreach(string status in new[]{"Rejected","Error","Missed","InternallyRejected"})
        {
            var failed=d1 with {Id="failed-"+status,Status=status,Units=0m,Price=null,Impact=null};
            var report=NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d1,d2,failed}}));
            check(report.AllHeldVolumeArithmeticMatched&&report.Held[0].OpeningUnits==100m&&report.NonExecutedDealFacts==1&&report.ContradictoryOrUnknownDealFacts==0,
                "documented nonexecuted attempt contributes no volume "+status);
            var contradiction=NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d1 with {Status=status},d2}}));
            check(!contradiction.AllHeldVolumeArithmeticMatched&&contradiction.Held[0].OpeningUnits==0m&&contradiction.ContradictoryOrUnknownDealFacts==1,
                "nonexecution status with positive price/volume/impact fails closed "+status);
        }
        check(!NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d1 with {Status="UnknownFutureStatus"},d2}})).AllHeldVolumeArithmeticMatched,
            "unrecognized status does not invent an execution");
        var link=new NativeRecoveryOrder("O2","GBPUSD","P2",-1,30m,10m,20,"PartiallyFilled",q.Label,"");
        var pd=new NativeRecoveryDeal("PD","O2","P2","GBPUSD",-1,10m,1m,25,"Opening","PartiallyFilled",q.Label,"");
        var linked=NativeRestartExposureReconciliation.Assess(A(s with {Orders=new[]{link},Deals=new[]{d1,d2,pd}}));
        check(linked.AllPendingHistoricalLinksSupported&&linked.Pending[0].WitnessedOpeningUnits==10m&&!linked.Pending[0].ResidualVolumeReconciled,
            "supported historical pending link does not prove original intent or current residual semantics");
        var gate=NativeRestartExposureReconciliation.DecisionGate(s,first);
        check(gate.Decision=="WAIT"&&!gate.OrdersEnabled&&!gate.CanConsiderNewExposure&&!gate.MayRepeatRequest&&
            gate.ProtectionReviewRequired&&!gate.HistoricalPendingLinkSupported,"actual recovery report constrains observation-only decision gate");
        var economic=NativeAutonomousEconomicContext.Rebuild(s,new Ucp1Frame(s.At,Array.Empty<Ucp1MarketFrame>()),exposure:first);
        check(economic.RestartGate is {Decision:"WAIT",CanConsiderNewExposure:false,OrdersEnabled:false}&&!economic.OrdersEnabled,
            "shared economic report consumes actual restart gate instead of standalone log");
        check(NativeRestartExposureReconciliation.DecisionGate(s with {At=s.At+1},first).Reasons.Contains("EXPOSURE_LINKS_UNKNOWN_OR_CONTRADICTORY"),
            "gate does not reuse reconciliation from stale snapshot");

        var frame=new Ucp1Frame(s.At,Array.Empty<Ucp1MarketFrame>());
        var mark=new LedgerQuote("EURUSD",s.At,1m,1.01m,1m,1m,0m,0m,1m);
        var heldOnly=NativeAutonomousEconomicContext.Rebuild(s,frame with{ConditionalHoldingValuations=new[]{mark}},exposure:first);
        check(heldOnly.Markets==0&&heldOnly.Candidates.Length==0&&heldOnly.Positions[0].StopDistanceEur==-6m&&
            !heldOnly.OrdersEnabled,"native held-only valuation never becomes an opening candidate");
        check(NativeDirectionalEligibility.FromAlgoTradingMode("FullAccess")==0&&
            NativeDirectionalEligibility.FromAlgoTradingMode("CloseOnly")==1&&
            NativeDirectionalEligibility.FromAlgoTradingMode("DisabledWithPendingOrderExecution")==2&&
            NativeDirectionalEligibility.FromAlgoTradingMode("FullyDisabled")==3&&
            NativeDirectionalEligibility.FromAlgoTradingMode("1")==-1&&
            NativeDirectionalEligibility.AllowsHeldClose(NativeDirectionalEligibility.FromAlgoTradingMode("CloseOnly"),false,-1),
            "native Algo names map semantically, never by underlying numeric enum");
        check(first.SnapshotIdentitySha256==NativeAutonomousRecovery.SnapshotIdentitySha256(s)&&
            gate.SnapshotIdentitySha256==first.SnapshotIdentitySha256&&
            economic.SnapshotIdentitySha256==first.SnapshotIdentitySha256,
            "acquired full snapshot identity binds reconciliation gate and economic context");
        var protection=new NativeServerProtection("POSITION","P","EURUSD",1,60m,s.At,.9m,false,null,"Trade",
            new[]{new NativeProtectionTake(null,1.2m,false)},null,null,null,null,null,true);
        var protectedSnapshot=s with {ServerProtections=new[]{protection}};
        var protectedReport=NativeRestartExposureReconciliation.Assess(A(protectedSnapshot));
        check(!NativeRestartExposureReconciliation.DecisionGate(protectedSnapshot with {
                ServerProtections=new[]{protection with {Trailing=true}}},protectedReport).CurrentExposureObserved&&
            !NativeRestartExposureReconciliation.DecisionGate(protectedSnapshot with {
                ServerProtections=new[]{protection with {At=protection.At+1}}},protectedReport).CurrentExposureObserved,
            "server protection values and their observation clocks belong to the full snapshot binding");
        var mutations=new[]{
            s with {BalanceEur=s.BalanceEur+1m},s with {EquityEur=s.EquityEur+1m},
            s with {MarginEur=s.MarginEur+1m},s with {FreeMarginEur=s.FreeMarginEur+1m},
            s with {CreditEur=1m},s with {Currency="USD"},s with {HistoricalSnapshotAt=1},
            s with {Positions=new[]{p with {Units=61m}}},
            s with {Positions=new[]{p with {StopLoss=.8m}}},
            s with {Pending=new[]{q with {Units=21m}}},
            s with {Pending=new[]{q with {TakeProfit=.8m}}},
            s with {Deals=new[]{d1 with {Units=101m},d2}},
            s with {Orders=new[]{link}},s with {Deals=new[]{d1,d2 with {At=31}}}
        };
        foreach(var changed in mutations)
        {
            var rejected=NativeRestartExposureReconciliation.DecisionGate(changed,first);
            check(changed.At==s.At&&changed.AccountBinding==s.AccountBinding&&
                rejected.Reasons.Contains("RECONCILIATION_SNAPSHOT_IDENTITY_MISMATCH")&&
                !rejected.CurrentExposureObserved&&!rejected.CurrentMonetaryIdentity&&!rejected.OrdersEnabled,
                "same account and timestamp cannot reuse report across changed monetary inventory protection or history facts");
        }
        var reordered=s with {Deals=new[]{d2,d1}};
        check(NativeAutonomousRecovery.SnapshotIdentitySha256(reordered)==first.SnapshotIdentitySha256&&
            !NativeRestartExposureReconciliation.DecisionGate(reordered,first).Reasons.Contains("RECONCILIATION_SNAPSHOT_IDENTITY_MISMATCH"),
            "equivalent canonical snapshot ordering preserves exact identity");
        var moneySnapshot=s with {HistoricalSnapshotAt=s.At,Cashflows=new[]{
            new NativeRecoveryCashflow("cash0",1,"Deposit",300m,300m){EquityAfterEur=300m,ReportedMaximumEquityEur=500m},
            new NativeRecoveryCashflow("cash2",2,"Other",-20m,300m),
            new NativeRecoveryCashflow("cash1",2,"Other",20m,320m)}};
        NativeAcquiredRecovery Observed(NativeRecoverySnapshot x)=>A(x) with{
            CanonicalIdentitySha256=NativeAutonomousRecovery.SnapshotIdentitySha256(x)};
        var money=NativeObservedMoneyChronology.Assess(Observed(moneySnapshot));
        check(money.ConditionalBalanceChainMatched&&money.ConditionalOpeningBalanceEur==0m&&
            money.ObservedPeakLowerBoundEur==500m&&money.CurrentUnadjustedDrawdownLowerBound==.396m&&
            !money.CompleteHistoryCertified&&!money.ContinuousDrawdownCertified&&!money.OrdersEnabled,
            "official nullable transaction extrema give only observed peak lower bound; same-clock balance trail");
        var shuffled=moneySnapshot with{Cashflows=moneySnapshot.Cashflows.Reverse().ToArray()};
        check(NativeObservedMoneyChronology.Assess(Observed(shuffled))==money,"independent recovery is invariant to equal-clock row order");
        var disconnected=moneySnapshot with{Cashflows=new[]{moneySnapshot.Cashflows[0],
            moneySnapshot.Cashflows[1] with{BalanceAfterEur=900m},
            moneySnapshot.Cashflows[2] with{BalanceAfterEur=920m}}};
        check(!NativeObservedMoneyChronology.Assess(Observed(disconnected)).ConditionalBalanceChainMatched,
            "offsetting totals do not conceal a disconnected cash chronology");
        check(NativeObservedMoneyChronology.Assess(Observed(moneySnapshot with{HistoricalSnapshotAt=0})).ObservedPeakLowerBoundEur is null,
            "unbound history is not an equity witness");
        check(NativeObservedMoneyChronology.Assess(Observed(moneySnapshot) with{CanonicalIdentitySha256=null}).ObservedPeakLowerBoundEur is null,
            "unbound acquisition does not supply a monetary witness");
        var insolvent=NativeObservedMoneyChronology.Assess(Observed(moneySnapshot with{EquityEur=-10m}));
        check(insolvent.CurrentUnadjustedDrawdownLowerBound==1m&&insolvent.ObservedPeakLowerBoundEur==500m,
            "negative equity cannot use observed positive peak ratio as a global lower bound");
        var duplicateCashflow=moneySnapshot with{Cashflows=moneySnapshot.Cashflows.Append(moneySnapshot.Cashflows[0]).ToArray()};
        check(NativeObservedMoneyChronology.Assess(Observed(duplicateCashflow)).ObservedPeakLowerBoundEur is null,
            "duplicate cashflow identity cannot certify monetary observation");
        var inverted=moneySnapshot with{Cashflows=new[]{moneySnapshot.Cashflows[0] with{ReportedMinimumEquityEur=501m}}};
        check(NativeObservedMoneyChronology.Assess(Observed(inverted)).ObservedPeakLowerBoundEur is null,
            "contradictory extrema rejected");
        var heldWithMoney=protectedSnapshot with{Pending=Array.Empty<NativeRecoveryPending>(),HistoricalSnapshotAt=s.At,Cashflows=moneySnapshot.Cashflows};
        var heldReport=NativeRestartExposureReconciliation.Assess(Observed(heldWithMoney));
        var heldDecision=NativeAutonomousEconomicContext.Rebuild(heldWithMoney,frame,exposure:heldReport);
        check(heldDecision.RestartGate is {ProtectionReviewRequired:true,ObservedUnadjustedDrawdownLowerBound:.396m,OrdersEnabled:false}&&
            heldDecision.RestartGate.Reasons.Contains("OBSERVED_UNADJUSTED_DRAWDOWN_LIMIT_REVIEW")&&heldReport.ObservedMoney is {ContinuousDrawdownCertified:false}&&!heldReport.GlobalDrawdownCertified,
            "observed monetary risk is consumed by shared restart decision without certifying global drawdown");
        var benign=heldWithMoney with{Cashflows=heldWithMoney.Cashflows.Select(x=>x.Id=="cash0"?x with{ReportedMaximumEquityEur=302m}:x).ToArray()};
        var benignGate=NativeRestartExposureReconciliation.DecisionGate(benign,NativeRestartExposureReconciliation.Assess(Observed(benign)));
        check(!benignGate.ProtectionReviewRequired&&benignGate.ObservedUnadjustedDrawdownLowerBound==0m&&!benignGate.OrdersEnabled,
            "matched current protection and zero observed lower bound do not trigger review or authorize orders");
        foreach(var bad in new[]{protection with{Units=61m},protection with{At=s.At+1},protection with{StopLoss=.8m},protection with{Complete=false}})
        {
            var changed=benign with{ServerProtections=new[]{bad}};
            var review=NativeRestartExposureReconciliation.DecisionGate(changed,NativeRestartExposureReconciliation.Assess(Observed(changed)));
            check(review.ProtectionReviewRequired&&review.Reasons.Contains("SERVER_PROTECTION_READBACK_IDENTITY_OR_CLOCK_UNPROVEN")&&!review.OrdersEnabled,
                "contradictory protection readback triggers actual shared review");
        }
        var noStop=benign with{Positions=new[]{p with{StopLoss=0m}},ServerProtections=new[]{protection with{StopLoss=0m}}};
        check(NativeInterruptionRisk.Assess(noStop).Unprotected.SequenceEqual(new[]{"POSITION/P"}),"zero stop is not protection");
        check(NativeInterruptionRisk.Assess(benign with{ServerProtections=Array.Empty<NativeServerProtection>()}).UnboundProtectionReadbacks.SequenceEqual(new[]{"POSITION/P"}),"absent protection readback remains unknown");
        var rebuilt=NativeAutonomousEconomicContext.Rebuild(clone,frame,exposure:second);
        var alternate=NativeAutonomousEconomicContext.Rebuild(s,frame,
            new NativeAutonomousGeometryConfiguration(3m,"SYNTHETIC_CAUSAL_CONTEXT_ALTERNATIVE"),first);
        check(economic.EconomicContextIdentitySha256.Length==64&&economic.DecisionIdentitySha256.Length==64&&
            economic.EconomicContextIdentitySha256==rebuilt.EconomicContextIdentitySha256&&
            economic.DecisionIdentitySha256==rebuilt.DecisionIdentitySha256&&
            economic.EconomicContextIdentitySha256!=alternate.EconomicContextIdentitySha256&&
            economic.DecisionIdentitySha256!=alternate.DecisionIdentitySha256,
            "stateless exact economic inputs and resulting observation decision have separate reproducible identities");

    }
}
