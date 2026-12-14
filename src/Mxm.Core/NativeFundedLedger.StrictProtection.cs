using System;
using System.Linq;
namespace Mxm.Core;

// Model-only obligation bound to the exact ledger and native review.
// A closed market or missing execution evidence cannot erase this receipt.
// This is not a broker instruction, a broker fill or a historical risk certificate.
public sealed record NativeStrictProtectionReceipt(string PositionId,string Symbol,int Side,decimal Units,long RequestedAt,
    string PriorBookHash,string? SupersededStrictDecisionHash,string ReviewHash,string Reason,string MonetaryStatus,
    bool? CloseFeasibleAtReview);

public sealed partial class NativeFundedLedger
{
    public NativeStrictProtectionReceipt? PendingStrictProtection(string positionId)
        =>state.Pending.TryGetValue(positionId,out var pending)?pending.StrictProtection:null;

    public NativeStrictProtectionReceipt? TryPersistStrictProtection(NativePortfolioLossBudget budget,
        NativeExposureLoss held,NativeExecutabilityEvidence? execution,long commitmentUntil,
        decimal minimumUnits,decimal unitStep,NativeRemainingActionProposal[] proposals,
        bool currentRiskBasis,string eventId,bool requireDependenceSupport=true,bool independentGlobalProtection=false)
    {
        if(state.MonetaryDomain!="MODEL_REPLAY"||budget.At!=state.Clock||
            !state.Positions.TryGetValue(held.Identity,out var position)||position.Symbol!=held.Symbol||
            position.Units!=held.Units||held.Pending)return null;
        state.Pending.TryGetValue(held.Identity,out var pending);
        if(pending?.StrictProtection is {} retained)return retained;
        bool strictPrior=pending is {RequiresCommonTrajectoryAuthority:true,CommonTrajectoryDecisionHash:not null};
        if(!strictPrior&&!proposals.Any(p=>p.CommonTrajectories is not null||p.StrictEconomicComparisonRefused))return null;
        if(pending is not null&&(pending.Kind!="REQUEST_CLOSE"||
            !NativeProtectiveIntentPriority.CanSupersede(pending.Reason,"MODEL_GLOBAL_PROTECTION_SUPERSEDE")))return null;
        var review=NativeRemainingActionAuthority.Decide(this,budget,held,execution,commitmentUntil,
            minimumUnits,unitStep,proposals,currentRiskBasis,requireDependenceSupport);
        // The separate portfolio safety path cannot be displaced by an economic HOLD.
        bool globalVeto=independentGlobalProtection&&(Summary().MaximumSampledDrawdown>=.30m||
            !currentRiskBasis||budget.Headroom is not decimal room||room<=0m||
            budget.HeldAndPending.Any(x=>x.Total is null)||budget.HeldAndPending.Sum(x=>x.Total??0m)>=room);
        if(!review.Decision.ProtectiveActionRequired&&!globalVeto)return null;
        var receipt=new NativeStrictProtectionReceipt(position.Id,position.Symbol,position.Side,position.Units,budget.At,
            state.EventChainHash,pending?.CommonTrajectoryDecisionHash,
            NativeActionTargets.Hash(new{Book=state.EventChainHash,Pending=pending,Budget=budget,Held=held,
                Execution=execution,Commitment=commitmentUntil,Review=review,Proposals=proposals,GlobalVeto=globalVeto}),
            globalVeto?"INDEPENDENT_GLOBAL_PORTFOLIO_PROTECTION":review.Decision.Reason,
            review.MonetaryStatus,review.Decision.ProtectiveCloseExecutionFeasible);
        var e=new LedgerEvent(eventId,budget.At,pending is null?"REQUEST_CLOSE":"MODEL_GLOBAL_PROTECTION_SUPERSEDE",
            position.Id,position.Symbol,position.Side,position.Units,0m,0m,0m,0m,budget.At,budget.At,1,
            NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason,NativeActionTargets.Hash(receipt),
            Array.Empty<LedgerQuote>()){StrictProtection=receipt};
        ApplyChecked(e,false,true);
        return receipt;
    }

    // Reconstruct from the pending ledger receipt, never from an earlier
    // caller's bool/intent. Execution is checked against the new exact clock.
    // Unknown funding does not prevent protective liquidation; debts stay due.
    public LedgerClosedFragment? TrySettleStrictProtection(string positionId,long at,LedgerQuote? mark,
        NativeExecutabilityEvidence? execution,bool directionAllowed,string eventId)
    {
        var receipt=PendingStrictProtection(positionId);
        if(receipt is null||at!=state.Clock||at<=receipt.RequestedAt||!directionAllowed||
            mark is null||mark.Symbol!=receipt.Symbol||mark.At!=at||mark.LiquidationSlippagePerSide is not decimal slip||slip<0m||
            execution is null||execution.Symbol!=receipt.Symbol||execution.At!=at||execution.KnownAt<=0||execution.KnownAt>at||
            !execution.OpenNow||!execution.HistoricallyApplicable||
            (execution.EvidenceKind!="CAUSAL_OBSERVED_SUPPORT_MODEL"&&!execution.HolidayExceptionsCovered)||
            string.IsNullOrWhiteSpace(execution.SourceIdentity)||
            !state.Positions.TryGetValue(positionId,out var held)||held.Units!=receipt.Units||held.Side!=receipt.Side||
            !state.Quotes.TryGetValue(receipt.Symbol,out var current)||current!=mark)return null;
        if(!mark.HasExecutableMonetaryOperands()||
            NativeExecutableEconomics.ExecutableExitPriceOrUnknown(held.Side>0?mark.Bid:mark.Ask,held.Side,slip) is not decimal px)
            return null; // pending strict protection remains intact
        var e=new LedgerEvent(eventId,at,"CLOSE_FILL",held.Id,held.Symbol,held.Side,held.Units,px,
            Fee(mark,held.Units,-held.Side),0m,0m,at,at,1,"LATER_AUTHENTIC_QUOTE_CONDITIONAL_CLOSE",
            NativeActionTargets.Hash(new{Receipt=receipt,Book=state.EventChainHash,Execution=execution,Mark=mark}),
            new[]{mark}){ObservedExitSlippagePerSide=slip,StrictProtection=receipt};
        ApplyChecked(e,false,true);
        return state.Closed.Last(f=>f.PositionId==positionId);
    }

    void ValidateStrictProtectionState()
    {
        foreach(var p in state.Pending.Values.Where(e=>e.StrictProtection is not null))
        {
            var w=p.StrictProtection!;
            if(state.MonetaryDomain!="MODEL_REPLAY"||p.Kind!="REQUEST_CLOSE"||
                p.Reason!=NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason||
                w.PositionId!=p.PositionId||w.Symbol!=p.Symbol||w.Side!=p.Side||w.Units!=p.Units||w.RequestedAt!=p.At||
                w.RequestedAt>state.Clock||!state.Positions.TryGetValue(w.PositionId,out var h)||
                h.Symbol!=w.Symbol||h.Side!=w.Side||h.Units!=w.Units||
                w.PriorBookHash.Length!=64||w.ReviewHash.Length!=64||
                !w.PriorBookHash.All(Uri.IsHexDigit)||!w.ReviewHash.All(Uri.IsHexDigit)||
                w.SupersededStrictDecisionHash is string hash&&(hash.Length!=64||!hash.All(Uri.IsHexDigit))||
                p.EvidenceHash!=NativeActionTargets.Hash(w))
                throw new ArgumentException("NATIVE_LEDGER_STRICT_PROTECTION_CHECKPOINT");
        }
    }
}
