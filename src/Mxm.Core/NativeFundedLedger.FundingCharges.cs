using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

public sealed record NativeContractChargeExposure(string PositionId,string Symbol,int Side,decimal Units,long OpenedAt);

public sealed record NativeFundingChargeWitness(string EventId,long ObservedAt);
public sealed record NativeFundingCharge(string Key,string PositionId,string Symbol,int Side,decimal Units,
    long OpenedAt,long ChargeAt,string TermsSha256,long FirstObservedAt,NativeFundingChargeWitness[] UnknownWitnesses,
    decimal? SignedDeltaEur=null,long? SettledAt=null,string? SettlementEvidenceSha256=null);

public sealed partial class NativeFundedLedger
{
    public const string FundingChargeDueKind="MODEL_FUNDING_CHARGE_DUE";
    public const string FundingChargeSettlementKind="MODEL_FUNDING_CHARGE_SETTLEMENT";
    public static string FundingChargeKey(string positionId,long chargeAt)=>positionId.Length+":"+positionId+":"+chargeAt;
    public bool FundingChargeAuthorityKnown=>state.FundingCharges is null||state.FundingCharges.Values.All(x=>x.SignedDeltaEur.HasValue);
    public bool PositionFundingChargeAuthorityKnown(string positionId)=>state.FundingCharges is null||
        state.FundingCharges.Values.Where(x=>x.PositionId==positionId).All(x=>x.SignedDeltaEur.HasValue);
    public NativeFundingCharge[] FundingChargeSnapshot()=>state.FundingCharges?.Values.OrderBy(x=>x.ChargeAt)
        .ThenBy(x=>x.PositionId,StringComparer.Ordinal).Select(x=>x with{UnknownWitnesses=x.UnknownWitnesses.ToArray()}).ToArray()
        ??Array.Empty<NativeFundingCharge>();

    // Reconstruct retained + subsequently closed units at the contractual
    // charge. A reduction before the charge is excluded; one at that clock
    // follows the charge under this ledger's producer ordering.
    public NativeContractChargeExposure? FundingExposureAt(string positionId,long charge)
    {
        var fragments=state.Closed.Where(x=>x.PositionId==positionId).ToArray();
        state.Positions.TryGetValue(positionId,out var held);
        string? symbol=held?.Symbol??fragments.FirstOrDefault()?.Symbol;
        long? opened=held?.EntryAt??fragments.FirstOrDefault()?.OpenedAt;
        int? side=held?.Side;
        if(side is null&&state.FundingPositionSides?.TryGetValue(positionId,out int known)==true)side=known;
        if(symbol is null||opened is null||side is not (1 or -1)||charge<=opened||
            fragments.Any(x=>x.Symbol!=symbol||x.OpenedAt!=opened))return null;
        decimal units=(held?.Units??0m)+fragments.Where(x=>x.ClosedAt>=charge).Sum(x=>x.Units);
        return units>0m?new(positionId,symbol,side.Value,units,opened.Value):null;
    }

    static bool FundingHash(string? value)=>value is {Length:64}&&value.All(Uri.IsHexDigit);
    static void ValidateChargeEvent(LedgerEvent e)
    {
        if(e.FundingChargeAt is not long charge||charge<=0||charge>e.At||e.CalibratedThrough!=charge||
            e.AvailableAt<charge||e.AvailableAt>e.At||!FundingHash(e.FundingTermsSha256)||
            string.IsNullOrWhiteSpace(e.PositionId)||string.IsNullOrWhiteSpace(e.Symbol)||e.Side is not (1 or -1)||
            e.Units<=0||e.ExecutionPrice!=0||e.FeeEur!=0||e.MarginPerUnit!=0||e.SlippagePerSide!=0||e.LatencyMs!=0||
            e.FundingFromExclusive.HasValue||e.ObservedExitSlippagePerSide.HasValue||e.TracksLateFunding)
            throw new ArgumentException("NATIVE_LEDGER_FUNDING_CHARGE_CONTRACT");
    }
    void RegisterFundingCharge(LedgerEvent e)
    {
        ValidateChargeEvent(e);
        if(e.SignedFinancingEur!=0||e.Reason is not ("CONTRACT_CHARGE_OPERANDS_UNKNOWN" or "CONTRACT_CHARGE_OPERANDS_READY"))
            throw new ArgumentException("NATIVE_LEDGER_FUNDING_CHARGE_WITNESS");
        long charge=e.FundingChargeAt!.Value;string key=FundingChargeKey(e.PositionId,charge);
        var charges=state.FundingCharges is null?new Dictionary<string,NativeFundingCharge>(StringComparer.Ordinal):
            new Dictionary<string,NativeFundingCharge>(state.FundingCharges,StringComparer.Ordinal);
        if(charges.TryGetValue(key,out var prior))
        {
            if(prior.Symbol!=e.Symbol||prior.Side!=e.Side||prior.Units!=e.Units||prior.TermsSha256!=e.FundingTermsSha256)
                throw new ArgumentException("NATIVE_LEDGER_CONFLICTING_FUNDING_CHARGE");
            // New witnesses never reopen a reconciled debt or change its cash.
            if(e.Reason=="CONTRACT_CHARGE_OPERANDS_UNKNOWN")
                charges[key]=prior with{UnknownWitnesses=prior.UnknownWitnesses.Concat(new[]{new NativeFundingChargeWitness(e.EventId,e.At)}).ToArray()};
        }
        else
        {
            var exposure=FundingExposureAt(e.PositionId,charge);
            if(exposure is null||exposure.Symbol!=e.Symbol||exposure.Side!=e.Side||e.Units!=exposure.Units||
                state.ClosedFunding?.Any(x=>x.PositionId==e.PositionId&&charge>x.FromExclusive&&charge<=x.ThroughInclusive)==true)
                throw new ArgumentException("NATIVE_LEDGER_FUNDING_CHARGE_EXPOSURE");
            charges.Add(key,new(key,exposure.PositionId,exposure.Symbol,exposure.Side,exposure.Units,exposure.OpenedAt,charge,e.FundingTermsSha256!,e.At,
                e.Reason=="CONTRACT_CHARGE_OPERANDS_UNKNOWN"?new[]{new NativeFundingChargeWitness(e.EventId,e.At)}:
                    Array.Empty<NativeFundingChargeWitness>()));
        }
        state=state with{FundingCharges=charges};
    }
    LedgerClosedFundingSettlement? SettleFundingCharge(LedgerEvent e)
    {
        ValidateChargeEvent(e);
        if(e.Reason!="CONDITIONAL_CONTRACT_CHARGE_SETTLEMENT"||state.FundingCharges is null||
            !state.FundingCharges.TryGetValue(FundingChargeKey(e.PositionId,e.FundingChargeAt!.Value),out var debt)||
            debt.Symbol!=e.Symbol||debt.Side!=e.Side||debt.Units!=e.Units||debt.TermsSha256!=e.FundingTermsSha256)
            throw new ArgumentException("NATIVE_LEDGER_FUNDING_SETTLEMENT_BINDING");
        if(debt.SignedDeltaEur is decimal booked)
        {
            if(booked!=e.SignedFinancingEur)throw new ArgumentException("NATIVE_LEDGER_CONFLICTING_FUNDING_SETTLEMENT");
            throw new ArgumentException("NATIVE_LEDGER_FUNDING_CHARGE_ALREADY_SETTLED");
        }
        decimal closed=state.Closed.Where(x=>x.PositionId==e.PositionId&&x.ClosedAt>=debt.ChargeAt).Sum(x=>x.Units);
        decimal heldUnits=state.Positions.TryGetValue(e.PositionId,out var p)?p.Units:0m;
        if(closed+heldUnits!=debt.Units)throw new ArgumentException("NATIVE_LEDGER_FUNDING_EXPOSURE_CONSERVATION");
        var charges=new Dictionary<string,NativeFundingCharge>(state.FundingCharges,StringComparer.Ordinal)
        {[debt.Key]=debt with{SignedDeltaEur=e.SignedFinancingEur,SettledAt=e.At,SettlementEvidenceSha256=e.EvidenceHash}};
        state=state with{FundingCharges=charges};
        // The preexisting late-funding allocator distributes this charge over
        // all later partial/full closes and retained units, preserving residual precision.
        return new(e.EventId,e.PositionId,e.Symbol,e.Side,e.Units,debt.ChargeAt-1,debt.ChargeAt,
            e.AvailableAt,e.At,e.SignedFinancingEur,e.EvidenceHash);
    }
    void ValidateFundingChargeState()
    {
        if(state.FundingCharges is null)return;
        foreach(var pair in state.FundingCharges)
        {
            var c=pair.Value;
            if(pair.Key!=c.Key||c.Key!=FundingChargeKey(c.PositionId,c.ChargeAt)||c.ChargeAt<=c.OpenedAt||
                c.FirstObservedAt<c.ChargeAt||c.FirstObservedAt>state.Clock||c.Units<=0||c.Side is not (1 or -1)||
                !FundingHash(c.TermsSha256)||c.UnknownWitnesses.Any(x=>x.ObservedAt<c.ChargeAt||x.ObservedAt>state.Clock||
                    !state.AppliedEventHashes.ContainsKey(x.EventId))||
                c.UnknownWitnesses.Select(x=>x.EventId).Distinct(StringComparer.Ordinal).Count()!=c.UnknownWitnesses.Length||
                c.SignedDeltaEur.HasValue!=c.SettledAt.HasValue||
                c.SignedDeltaEur.HasValue!=FundingHash(c.SettlementEvidenceSha256)||
                c.SettledAt<c.FirstObservedAt||c.SettledAt>state.Clock)
                throw new ArgumentException("NATIVE_LEDGER_FUNDING_CHECKPOINT_STATE");
            var settled=state.ClosedFunding?.Where(x=>x.PositionId==c.PositionId&&x.ThroughInclusive==c.ChargeAt&&
                x.FromExclusive==c.ChargeAt-1).ToArray()??Array.Empty<LedgerClosedFundingSettlement>();
            if(c.SignedDeltaEur.HasValue?(settled.Length!=1||settled[0].SignedDeltaEur!=c.SignedDeltaEur||
                settled[0].Units!=c.Units||settled[0].PostedAt!=c.SettledAt||settled[0].EvidenceHash!=c.SettlementEvidenceSha256):
                settled.Length!=0)
                throw new ArgumentException("NATIVE_LEDGER_FUNDING_CHECKPOINT_SETTLEMENT");
        }
    }
}
