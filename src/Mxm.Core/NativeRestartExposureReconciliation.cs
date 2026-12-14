namespace Mxm.Core;

// Stateless current-exposure reconciliation. This is a positively witnessed
// volume/identity check, not an attestation of complete lifetime history,
// original strategy intents, executable stop prices or a permission to trade.
public sealed record NativeRestartHeldEvidence(string Id,string Symbol,int Side,decimal ObservedUnits,
    decimal OpeningUnits,decimal ClosingUnits,decimal? ReconstructedUnits,string Status);
public sealed record NativeRestartPendingEvidence(string Id,string Symbol,int Side,decimal ObservedUnits,
    decimal WitnessedOpeningUnits,decimal? HistoricalRequestedUnits,string Status)
{
    public bool CurrentServerExposureObserved {get;init;}
    public bool HistoricalOrderLinkSupported {get;init;}
    public bool OriginalIntentReconstructed {get;init;}
    public bool ResidualVolumeReconciled {get;init;}
}
public sealed record NativeRestartExposureReport(string Status,NativeRestartHeldEvidence[] Held,
    NativeRestartPendingEvidence[] Pending,string[] AmbiguousRequestIdentities,decimal? JointMarginEstimateEur,
    bool CurrentEquityAndFreeMarginIdentity,bool AllHeldVolumeArithmeticMatched,bool AllPendingIdentityObserved,
    bool LifetimeHistoryCertified=false,bool GlobalDrawdownCertified=false,bool OrdersEnabled=false,bool MayRepeatRequest=false)
{
    public int NonExecutedDealFacts {get;init;}
    public int ContradictoryOrUnknownDealFacts {get;init;}
    public bool AllPendingHistoricalLinksSupported {get;init;}
    public bool ObservedCashArithmeticMatched {get;init;}
    public string? AccountBinding {get;init;}
    public long SnapshotAt {get;init;}
    public string? SnapshotIdentitySha256 {get;init;}
    public NativeObservedMoneyReport? ObservedMoney {get;init;}
}
public enum NativeDealExecutionKind { Executed, NonExecuted, ContradictoryOrUnknown }

// Official cTrader Algo DealStatus / Deal.VolumeInUnits / Deal.ExecutionPrice:
// Filled and PartiallyFilled may supply executed volume; other documented
// statuses have no execution. A status/price/impact/volume contradiction is
// not silently dropped or turned into a successful historical fill.
public static class NativeRecoveryDealExecution
{
    public static NativeDealExecutionKind Classify(NativeRecoveryDeal d)
    {
        if(d.Status is "Filled" or "PartiallyFilled")
            return d.Units>0m&&d.Price is >0m&&d.Impact is ("Opening" or "Closing")&&
                d.At>0&&d.Side is (-1 or 1)&&!string.IsNullOrWhiteSpace(d.OrderId)&&!string.IsNullOrWhiteSpace(d.PositionId)
                ?NativeDealExecutionKind.Executed:NativeDealExecutionKind.ContradictoryOrUnknown;
        if(d.Status is "Rejected" or "Error" or "Missed" or "InternallyRejected")
            return d.Units==0m&&d.Price is null&&d.Impact is null
                ?NativeDealExecutionKind.NonExecuted:NativeDealExecutionKind.ContradictoryOrUnknown;
        return NativeDealExecutionKind.ContradictoryOrUnknown;
    }
    public static bool Executed(NativeRecoveryDeal d)=>Classify(d)==NativeDealExecutionKind.Executed;
    public static bool Contradictory(NativeRecoveryDeal d)=>Classify(d)==NativeDealExecutionKind.ContradictoryOrUnknown;

    // Reconcile volume at distinct official clocks without inventing order
    // inside equal-clock groups. For complete feedback episodes, require that
    // no possible same-clock ordering flattens then reopens the position.
    public static decimal? VolumePath(IEnumerable<NativeRecoveryDeal> executed,bool requireContinuous=false)
    {
        var facts=executed.ToArray();
        if(facts.Length==0||facts.Any(d=>!Executed(d)))return null;
        var groups=facts.GroupBy(d=>d.At).OrderBy(g=>g.Key).ToArray();
        decimal running=0m;
        for(int i=0;i<groups.Length;i++)
        {
            decimal opening=groups[i].Where(d=>d.Impact=="Opening").Sum(d=>d.Units);
            decimal closing=groups[i].Where(d=>d.Impact=="Closing").Sum(d=>d.Units);
            if(requireContinuous&&opening>0m&&closing>0m&&running<=closing)return null;
            running+=opening-closing;
            if(running<0m||requireContinuous&&running==0m&&i<groups.Length-1)return null;
        }
        return running;
    }
}

public sealed record NativeRestartDecisionGate(string Decision,string[] Reasons,bool ProtectionReviewRequired,
    bool CurrentExposureObserved,bool CurrentMonetaryIdentity,bool HistoricalPendingLinkSupported,
    bool CanConsiderNewExposure=false,bool OrdersEnabled=false,bool MayRepeatRequest=false)
{
    public string? SnapshotIdentitySha256 {get;init;}
    public decimal? ObservedUnadjustedDrawdownLowerBound {get;init;}
};

public static class NativeRestartExposureReconciliation
{
    static bool LabelIdentity(string s)=>s.Length==68&&s.StartsWith("MXM/",StringComparison.Ordinal)&&s[4..].All(Uri.IsHexDigit);
    public static NativeRestartExposureReport Assess(NativeAcquiredRecovery acquired)
    {
        var s=acquired.Snapshot;
        if(s is null||!acquired.CurrentInventoryStable)
            return new("RETRY_NATIVE_SOURCE",Array.Empty<NativeRestartHeldEvidence>(),Array.Empty<NativeRestartPendingEvidence>(),
                Array.Empty<string>(),null,false,false,false);
        var held=new List<NativeRestartHeldEvidence>();var pending=new List<NativeRestartPendingEvidence>();
        foreach(var p in s.Positions.OrderBy(x=>x.Id,StringComparer.Ordinal))
        {
            var linked=s.Deals.Where(x=>x.PositionId==p.Id).ToArray();
            var deals=linked.Where(NativeRecoveryDealExecution.Executed).OrderBy(x=>x.At).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
            var opening=deals.Where(x=>x.Impact=="Opening").ToArray();
            var closing=deals.Where(x=>x.Impact=="Closing").ToArray();
            decimal op=opening.Sum(x=>x.Units),cl=closing.Sum(x=>x.Units);
            bool valid=!linked.Any(NativeRecoveryDealExecution.Contradictory)&&deals.All(x=>x.Symbol==p.Symbol&&x.At>=p.EntryAt&&x.At<=s.At&&x.Units>0m&&x.Price is >0m&&
                (x.Impact=="Opening"&&x.Side==p.Side||x.Impact=="Closing"&&x.Side==-p.Side));
            // Same timestamp partial deals have no proved order. Only check
            // net cumulative units at each distinct completed timestamp.
            bool nonnegative=deals.Length==0||NativeRecoveryDealExecution.VolumePath(deals).HasValue;
            string status=!valid||!nonnegative?"CONTRADICTORY_OR_UNSUPPORTED_DEAL_FACT":
                opening.Length==0?"OPENING_HISTORY_UNPROVEN":
                op-cl!=p.Units?"REMAINING_VOLUME_NOT_RECONCILED":"OBSERVED_DEAL_VOLUME_MATCHED_HISTORY_COMPLETENESS_UNPROVEN";
            held.Add(new(p.Id,p.Symbol,p.Side,p.Units,op,cl,valid&&nonnegative&&opening.Length>0?op-cl:null,status));
        }
        foreach(var p in s.Pending.OrderBy(x=>x.Id,StringComparer.Ordinal))
        {
            var orders=s.Orders.Where(x=>x.Id==p.Id).ToArray();
            var linked=s.Deals.Where(x=>x.OrderId==p.Id).ToArray();
            var deals=linked.Where(NativeRecoveryDealExecution.Executed).ToArray();
            bool valid=!linked.Any(NativeRecoveryDealExecution.Contradictory)&&orders.Length<=1&&orders.All(x=>x.Symbol==p.Symbol&&x.Side==p.Side&&x.Label==p.Label&&
                x.SubmittedAt==p.SubmittedAt&&x.Requested>0m&&x.Filled is null or >=0m)
                &&deals.All(x=>x.Symbol==p.Symbol&&x.Side==p.Side&&x.Impact=="Opening"&&x.Units>0m&&x.Price is >0m&&
                    x.At>=p.SubmittedAt&&x.At<=s.At);
            var order=orders.Length==1?orders[0]:null;decimal filled=deals.Sum(x=>x.Units);
            // Do not assume the API's current pending volume denotes an
            // original request or residual without separate native evidence.
            bool terminal=order is not null&&(order.Status.Equals("Filled",StringComparison.OrdinalIgnoreCase)||
                order.Status.Equals("Cancelled",StringComparison.OrdinalIgnoreCase)||order.Status.Equals("Expired",StringComparison.OrdinalIgnoreCase)||
                order.Status.Equals("Rejected",StringComparison.OrdinalIgnoreCase));
            string status=!valid||terminal||order is not null&&(filled>order.Requested||order.Filled.HasValue&&order.Filled.Value!=filled)
                ?"CONTRADICTORY_OR_INCOMPLETE_PENDING_LINK":
                "ACTIVE_SERVER_PENDING_OBSERVED_NO_PREFILL_VETO_OR_RESUBMISSION";
            bool linkSupported=valid&&!terminal&&order is not null&&order.Filled.HasValue&&order.Filled.Value==filled&&filled<=order.Requested;
            pending.Add(new(p.Id,p.Symbol,p.Side,p.Units,filled,order?.Requested,status)
                {CurrentServerExposureObserved=true,HistoricalOrderLinkSupported=linkSupported,
                    OriginalIntentReconstructed=false,ResidualVolumeReconciled=false});
        }
        var labels=s.Positions.Select(x=>x.Label).Concat(s.Pending.Select(x=>x.Label))
            .Concat(s.Orders.Select(x=>x.Label)).Concat(s.Deals.Select(x=>x.Label)).Where(LabelIdentity).Distinct(StringComparer.Ordinal);
        var ambiguous=labels.Where(x=>{
            var observed=NativeRecoveryOrderIdentity.Resolve(acquired,x);
            // Multiple *opening* orders for one creation request are ambiguous.
            // Closing orders are deliberately not counted as duplicate openings.
            var ids=s.Pending.Where(p=>p.Label==x).Select(p=>p.Id)
                .Concat(s.Deals.Where(d=>d.Label==x&&d.Impact=="Opening"&&NativeRecoveryDealExecution.Executed(d)).Select(d=>d.OrderId))
                .Distinct(StringComparer.Ordinal).ToArray();
            var symbols=s.Positions.Where(p=>p.Label==x).Select(p=>(p.Symbol,p.Side))
                .Concat(s.Pending.Where(p=>p.Label==x).Select(p=>(p.Symbol,p.Side)))
                .Concat(s.Deals.Where(d=>d.Label==x&&d.Impact=="Opening"&&NativeRecoveryDealExecution.Executed(d)).Select(d=>(d.Symbol,d.Side))).Distinct().ToArray();
            return ids.Length>1||symbols.Length>1||observed.MoreThanOneLabelCorrelatedOrder&&ids.Length==0;
        }).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        bool heldMatched=held.All(x=>x.Status=="OBSERVED_DEAL_VOLUME_MATCHED_HISTORY_COMPLETENESS_UNPROVEN");
        bool pendingObserved=pending.All(x=>x.Status=="ACTIVE_SERVER_PENDING_OBSERVED_NO_PREFILL_VETO_OR_RESUBMISSION");
        bool money=acquired.CurrentEquityIdentity&&acquired.CurrentFreeMarginIdentity;
        decimal? margin=s.Pending.All(x=>x.EstimatedMarginEur is >=0m)?s.MarginEur+s.Pending.Sum(x=>x.EstimatedMarginEur!.Value):null;
        int contradictions=s.Deals.Count(NativeRecoveryDealExecution.Contradictory);
        string status0=!money?"RETRY_CURRENT_MONETARY_IDENTITY":!heldMatched||!pendingObserved||ambiguous.Length>0||contradictions>0?
            "EXPOSURE_LINKS_REQUIRE_RECONCILIATION_NO_REPEAT":"CURRENT_EXPOSURE_OBSERVED_HISTORY_PEAK_AND_ADAPTATION_UNPROVEN";
        return new(status0,held.ToArray(),pending.ToArray(),ambiguous,margin,money,heldMatched,pendingObserved)
            {NonExecutedDealFacts=s.Deals.Count(x=>NativeRecoveryDealExecution.Classify(x)==NativeDealExecutionKind.NonExecuted),
             ContradictoryOrUnknownDealFacts=contradictions,AllPendingHistoricalLinksSupported=pending.All(x=>x.HistoricalOrderLinkSupported),
             ObservedCashArithmeticMatched=acquired.ObservedCashArithmeticMatched,AccountBinding=s.AccountBinding,SnapshotAt=s.At,SnapshotIdentitySha256=NativeAutonomousRecovery.SnapshotIdentitySha256(s),ObservedMoney=NativeObservedMoneyChronology.Assess(acquired)};
    }
    public static NativeRestartDecisionGate DecisionGate(NativeRecoverySnapshot account,NativeRestartExposureReport? exposure)
    {
        var reasons=new List<string>();
        string? snapshot=null;
        try{snapshot=NativeAutonomousRecovery.SnapshotIdentitySha256(account);}
        catch(Exception ex) when(ex is not OutOfMemoryException){reasons.Add("SNAPSHOT_CANONICAL_IDENTITY_INVALID");}
        bool bound=snapshot is not null&&exposure is not null&&exposure.AccountBinding==account.AccountBinding&&
            exposure.SnapshotAt==account.At&&exposure.SnapshotIdentitySha256==snapshot;
        if(!bound)reasons.Add("RECONCILIATION_SNAPSHOT_IDENTITY_MISMATCH");
        bool current=bound&&exposure!.AllHeldVolumeArithmeticMatched&&exposure.AllPendingIdentityObserved&&
            exposure.AmbiguousRequestIdentities.Length==0&&exposure.ContradictoryOrUnknownDealFacts==0;
        bool money=bound&&exposure!.CurrentEquityAndFreeMarginIdentity;
        bool pending=bound&&exposure!.AllPendingHistoricalLinksSupported;
        if(!current)reasons.Add("EXPOSURE_LINKS_UNKNOWN_OR_CONTRADICTORY");
        if(!money)reasons.Add("CURRENT_EQUITY_OR_FREE_MARGIN_UNPROVEN");
        if(!bound||!exposure!.ObservedCashArithmeticMatched)reasons.Add("OBSERVED_CASH_ARITHMETIC_UNPROVEN");
        if(!pending)reasons.Add("PENDING_HISTORICAL_LINK_UNPROVEN");
        if(account.Pending.Length>0)reasons.Add("PENDING_ORIGINAL_INTENT_RESIDUAL_AND_PREFILL_REVALIDATION_UNPROVEN");
        if(!bound||!exposure!.JointMarginEstimateEur.HasValue)reasons.Add("JOINT_MARGIN_ESTIMATE_UNKNOWN");
        // Current arithmetic never restores lifetime capital/peak or original
        // adaptive decisions. Keep these hard blockers until a separate,
        // positively qualified reconstruction is integrated.
        reasons.Add("LIFETIME_CAPITAL_PEAK_AND_GLOBAL_DRAWDOWN_UNPROVEN");
        reasons.Add("ORIGINAL_ADAPTIVE_STATE_AND_UNCONFIRMED_INTENTS_UNPROVEN");
        var interruption=NativeInterruptionRisk.Assess(account);
        decimal? observedLower=bound&&money?exposure!.ObservedMoney?.CurrentUnadjustedDrawdownLowerBound:null;
        bool observedLimit=observedLower is decimal lower&&lower>=OwnerRiskAuthority.MaximumSystemDrawdown;
        if(observedLimit)reasons.Add("OBSERVED_UNADJUSTED_DRAWDOWN_LIMIT_REVIEW");
        if(interruption.UnboundProtectionReadbacks.Length>0)reasons.Add("SERVER_PROTECTION_READBACK_IDENTITY_OR_CLOCK_UNPROVEN");
        bool review=account.Positions.Length>0&&(!current||!money||interruption.Unprotected.Length>0)||
            account.Pending.Length>0||account.EquityEur<=0m||account.FreeMarginEur<=0m||observedLimit||interruption.UnboundProtectionReadbacks.Length>0;
        return new("WAIT",reasons.ToArray(),review,current,money,pending){SnapshotIdentitySha256=snapshot,ObservedUnadjustedDrawdownLowerBound=observedLower};
    }
}
