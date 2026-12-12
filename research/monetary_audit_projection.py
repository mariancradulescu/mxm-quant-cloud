"""Price-free MODEL_REPLAY audit projection. No custody key or source quote required.

Version V1 verifies full-fill conditional books. A future reduction-aware version
must carry residual allocation operands explicitly. Unknowns stay unknown.
Monetary operands and model identities are not raw broker conversion proofs.
"""
import argparse, shutil, tempfile
from collections import defaultdict, Counter
from decimal import Decimal, localcontext
from pathlib import Path
from .decode import need, CaptureContractError
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha

VERSION="MXM_MODEL_MONETARY_AUDIT_V1"
TOL=Decimal("0.000000001")

def close(a,b):
    return a is not None and b is not None and abs(a-b)<=TOL

def subset(x,keys):
    return {k:x[k] for k in keys.split() if k in x}

EVENT="Ordinal At Kind ModelId Symbol Side Units AvailableAt CalibratedThrough LatencyMs Reason FeeEur ConvertedMovementEur SignedFundingEur FundingFromExclusive CashBeforeEur CashAfterEur ExpectedDeltaEur"
CLOCK="At CashEur ClosedNetEur ConditionalEquityEur LedgerEquityBeforeFundingGateEur UsedMarginEur FreeMarginEur PendingMarginEur RiskReservedEur Held Pending FundingDebts FundingKnown ObservedPeakEur MaximumSampledDrawdown PeakEvidence ConditionalIntervalPeak EventChainHash RetainedUnderwritingPeakFloorEur RiskBudgetPeakEur"
HELD="ModelId Symbol Side Units EntryAt Origin DecisionAt Horizon CloseRequestedAt FundingThrough EntryFeeRemaining EntryConversionRemaining FinancingRemaining BookedLateFundingAllocatedToHeld ConvertedFloatingMovementEur ExitFeeEur MarginEur MarkStatus RiskReservedEur OriginalReserveEur"
PENDING="ModelId Symbol Side Units Origin DecisionAt Horizon MarginEur RiskReservedEur OriginalReserveEur"
DEBT="ModelId OpenAt ClosedAt FundingThrough BookedFunding"
PEAK="At ObservedFinalizedPeakEur CompleteSampledPeakEur DemonstrableContinuousUpperEur LastFinalizedClock MissingSampledHistory UnboundedExposedInterval"
BOUND="From Through PreviousBookHash CashAtStartEur PositiveFundingUpperEur PositiveFloatingUpperEur EquityUpperEur EvidenceIdentity Positions BrokerContinuousPeakCertified"
BOUND_POS="ModelId Symbol Side Units PositiveFloatingUpperEur PositiveFundingUpperEur SourceIdentity"
CHECK="Kind At ModelId Symbol Side Origin DecisionAt Horizon Units Accepted Reason EquityEur PeakEur HeadroomEur FreeMarginEur PendingMarginEur TotalRiskEur ReserveEur PriorReserveEur MarginEur ImmediateCostEur FeeEur AdjustedUtilityEur MaximumSampledDrawdown GeometryValid FundingKnown CurrentRiskKnown NativeControlPassedIfAccepted Rank ConcurrentOffered"
CLOSED="PositionId Symbol OpenedAt ClosedAt Units GrossEur SpreadEur SlippageEur ConversionEur CommissionsEur FinancingEur NetEur CompletesRoundTrip Reason"
FILL="Id Kind At Side Units ResidualUnits ReservedRisk RequestedAt FundingReconciled NativeStop NativeTriggerAt FragmentNet"
MANAGEMENT="Id At Action Reason EconomicDominanceDemonstrated RetainedRisk Headroom CurrentMarkKnown InterGrid FillConfirmed SupersedesReduction ResidualUnits ClosedUnits CurrentResidualRisk FreeMarginEur LiquidationEquityEur BrokerActionTransmitted ComparableSubsetSuperiority ContractVolumeDomainComplete ProposalCount MonetaryStatus MatchedScenarioSupport DependenceGuardApplied Budget HeldPriceCostFloor"
PROTECTION="Id Kind At CoverageComplete AmbiguousTimestamp ExactStopFillAssumed"
FUNDING="Id OpenAt ClosedAt ResolvedAt PreviouslyBooked FullSupportedFunding PostedDelta ZeroDeltaSupported"
RECOVERY="At Symbol Status BidAt AskAt EvidenceIdentity NewAdmissionPermission ExecutionPermission"
SEGMENT="Receipt SegmentLossAtFillEur OverrunAtFillEur FinalFragmentNetEur FinalSegmentLossEur FinalOverrunEur FinalLifetimeFragmentLossEur"
SEGMENT_RECEIPT="PositionId From Through OriginalUnits ClosedUnits ReferenceLifetimeNetEur ReserveEur FragmentNetAtFillEur ResidualLifetimeNetAtFillEur FundingKnownAtFill ReferenceBasis"

def scalar_fields(x,keys):
    need(type(x) is dict and set(x)<=set(keys.split()),"MONEY_AUDIT_ALLOWLIST")
    need(all(v is None or type(v) in (str,int,bool,Decimal) for v in x.values()),"MONEY_AUDIT_SCALAR")

def rows(root,prefix,index_digest=None):
    idx=root/(prefix+"-index.json")
    if index_digest is not None:need(sha(idx)==index_digest,"MONEY_AUDIT_INDEX_SHA")
    index=read(idx);all_rows=[]
    for i,part in enumerate(index):
        name=prefix+"-"+format(i,"04d")+".json"
        need(part["File"]==name and sha(root/name)==part["Sha256"],"MONEY_AUDIT_SHARD_SHA")
        data=read(root/name);need(len(data)==part["Rows"],"MONEY_AUDIT_SHARD_COUNT")
        all_rows.extend(data)
    return all_rows

def validate_clock_schema(c):
    need(set(c)<=set(CLOCK.split()),"MONEY_AUDIT_CLOCK_ALLOWLIST")
    for x in c["Held"]:scalar_fields(x,HELD)
    for x in c["Pending"]:scalar_fields(x,PENDING)
    for x in c["FundingDebts"]:scalar_fields(x,DEBT)
    scalar_fields(c["PeakEvidence"],PEAK)
    if c["ConditionalIntervalPeak"] is not None:
        b=c["ConditionalIntervalPeak"]
        need(set(b)<=set(BOUND.split()),"MONEY_AUDIT_BOUND_ALLOWLIST")
        for x in b["Positions"]:scalar_fields(x,BOUND_POS)
    scalar_fields({k:v for k,v in c.items() if k not in ("Held","Pending","FundingDebts","PeakEvidence","ConditionalIntervalPeak")},CLOCK)

def project(native,book,completion,dest,policy,cost):
    key=policy+"-S"+str(cost)
    binding=native/("money-audit-binding-"+key+".json");b=read(binding)
    need(b["Version"]==VERSION and b["Policy"]==policy and b["Cost"]==cost and
        b["DetailsSha256"]==completion["DetailsSha256"] and b["ProtocolDigest"]==completion["ProtocolDigest"] and
        not b["RawPricesIncluded"] and not b["BrokerIdentifiersIncluded"] and not b["IndependentConfirmation"],"MONEY_AUDIT_NATIVE_BINDING")
    dest.mkdir(parents=True,exist_ok=False)
    for kind in ("events","clocks","checks"):
        prefix="money-audit-"+kind+"-"+key
        idx=native/(prefix+"-index.json")
        data=rows(native,prefix,b[kind.capitalize()+"IndexSha256"])
        need(len(data)==b[kind.capitalize()],"MONEY_AUDIT_NATIVE_COUNT")
        for x in data:
            if kind=="clocks":validate_clock_schema(x)
            else:scalar_fields(x,EVENT if kind=="events" else CHECK)
        for part in read(idx):shutil.copyfile(native/part["File"],dest/part["File"])
        shutil.copyfile(idx,dest/idx.name)
    detail=read(book)
    # Copy only explicit monetary operands; nested raw quotes, geometry prices,
    # account IDs, source data and native diagnostic objects are never exported.
    result=dict(Version=VERSION,Policy=policy,Cost=cost,BookSha256=sha(book),NativeBindingSha256=sha(binding),
        Completion=completion,NativeBinding=b,
        Closed=[subset(x,CLOSED) for x in detail["Closed"]],
        Fills=[subset(x,FILL) for x in detail["Fills"]],
        Management=[subset(x,MANAGEMENT) for x in detail["NativeManagementReceipts"]],
        Protection=[subset(x,PROTECTION) for x in detail["NativeProtectionReceipts"]],
        Funding=[subset(x,FUNDING) for x in detail["FundingReconciliationReceipts"]],
        ValuationRecoveries=[subset(x,RECOVERY) for x in detail["HeldValuationRecoveries"]],
        ExposureSegments=[dict(subset(x,SEGMENT),Receipt=subset(x["Receipt"],SEGMENT_RECEIPT)) for x in detail["ExposureSegments"]],
        Unresolved=[subset(x,"Id Symbol H OpenAt CloseRequestedAt FundingThrough") for x in detail["Unresolved"]],
        RawPricesIncluded=False,BrokerIdentifiersIncluded=False,IndependentConfirmation=False,
        FullHistoricalBrokerMonetaryAuthority=False,ContinuousDrawdownCertified=False)
    write(dest/"receipt.json",result)
    report=verify(dest)
    # Independently compare every price-free finalized clock against the
    # encrypted original details while both are available; no original rewrite.
    public_clocks=rows(dest,"money-audit-clocks-"+key,b["ClocksIndexSha256"])
    need(len(public_clocks)==len(detail["Curve"]),"MONEY_AUDIT_CURVE_COUNT")
    for a,c in zip(public_clocks,detail["Curve"]):
        need(all(a[k]==c[k] for k in ("At","CashEur","ConditionalEquityEur","UsedMarginEur","FundingKnown","MaximumSampledDrawdown","PeakEvidence","RiskBudgetPeakEur")) and
            len(a["Held"])==c["Held"] and len(a["Pending"])==c["Pending"] and
            a["PendingMarginEur"]==c["PendingMargin"] and a["RiskReservedEur"]==c["RiskReserved"],"MONEY_AUDIT_PRIVATE_CURVE_PARITY")
    write(dest/"arithmetic-readback.json",report)
    return dict(Version=VERSION,ReceiptSha256=sha(dest/"receipt.json"),ArithmeticReadbackSha256=sha(dest/"arithmetic-readback.json"),Report=report)

def verify(root):
    with localcontext() as ctx:
        ctx.prec=60
        return _verify(Path(root))

def _verify(root):
    r=read(root/"receipt.json");b=r["NativeBinding"];p=r["Completion"]["Policy"]
    need(r["Version"]==VERSION and b["Version"]==VERSION and r["BookSha256"]==b["DetailsSha256"]==r["Completion"]["DetailsSha256"] and
        r["Completion"]["CompletedWithoutError"] and p["InitialCapitalEur"]==300 and not any(r[k] for k in
        ("RawPricesIncluded","BrokerIdentifiersIncluded","IndependentConfirmation","FullHistoricalBrokerMonetaryAuthority","ContinuousDrawdownCertified")),"MONEY_AUDIT_RECEIPT")
    key=r["Policy"]+"-S"+str(r["Cost"])
    events=rows(root,"money-audit-events-"+key,b["EventsIndexSha256"])
    clocks=rows(root,"money-audit-clocks-"+key,b["ClocksIndexSha256"])
    checks=rows(root,"money-audit-checks-"+key,b["ChecksIndexSha256"])
    need(len(events)==b["Events"] and len(clocks)==b["Clocks"] and len(checks)==b["Checks"] and bool(clocks),"MONEY_AUDIT_ROSTER")
    for x in events:scalar_fields(x,EVENT)
    for x in clocks:validate_clock_schema(x)
    for x in checks:scalar_fields(x,CHECK)
    for key2,fields in (("Closed",CLOSED),("Fills",FILL),("Management",MANAGEMENT),("Protection",PROTECTION),("Funding",FUNDING),
        ("ValuationRecoveries",RECOVERY),("Unresolved","Id Symbol H OpenAt CloseRequestedAt FundingThrough")):
        for x in r[key2]:scalar_fields(x,fields)
    cash=Decimal(300);peak=Decimal(300);dd=Decimal(0)
    held={};pending={};opens={};closes={};funding=defaultdict(Decimal);j=0;unknown=0;gaps=Counter();prior=None
    missing=False;unbounded=False
    accepted_checks={}
    for q in checks:
        e=q["EquityEur"];h=q["PeakEur"];expected=e-Decimal(".70")*h if e is not None and h is not None and 0<e<=h else None
        need((expected is None and q["HeadroomEur"] is None) or close(expected,q["HeadroomEur"]),"MONEY_AUDIT_HEADROOM")
        need(q["At"]>=q["DecisionAt"] and q["DecisionAt"]>=q["Origin"],"MONEY_AUDIT_DECISION_CLOCK")
        if q["Accepted"]:
            k=(q["Kind"],q["ModelId"],q["At"]);need(k not in accepted_checks,"MONEY_AUDIT_ACCEPT_DUPLICATE")
            accepted_checks[k]=q
            needed=q["MarginEur"]+(q["FeeEur"] if q["Kind"]=="FILL" else q["ImmediateCostEur"])
            need(q["FundingKnown"] and q["NativeControlPassedIfAccepted"] and q["MaximumSampledDrawdown"]<Decimal(".30") and
                q["TotalRiskEur"]<q["HeadroomEur"] and needed<q["FreeMarginEur"]-q["PendingMarginEur"],"MONEY_AUDIT_ACCEPTED_RESOURCE")
            if q["Kind"]=="FILL":
                need(q["At"]>q["DecisionAt"] and q["GeometryValid"] and q["CurrentRiskKnown"] and
                    q["ReserveEur"]>=q["PriorReserveEur"] and q["AdjustedUtilityEur"]>0,"MONEY_AUDIT_FILL_REVALIDATION")
    for c in clocks:
        at=c["At"];need(prior is None or at>prior["At"],"MONEY_AUDIT_CLOCK_ORDER")
        while j<len(events) and events[j]["At"]<=at:
            e=events[j];j+=1;k=e["Kind"];mid=e["ModelId"];units=e["Units"]
            need(e["Ordinal"]==j and e["At"]==at and e["AvailableAt"]<=at and e["CalibratedThrough"]<=at and close(e["CashBeforeEur"],cash),"MONEY_AUDIT_EVENT_CLOCK_CASH")
            expected=Decimal(0)
            if k=="REQUEST_OPEN":
                need(mid not in opens and mid not in pending and mid not in held and units>0 and
                    ("ADMISSION",mid,at) in accepted_checks,"MONEY_AUDIT_OPEN_REQUEST")
                pending[mid]=units
            elif k=="MODEL_OPEN_INTENT_EXPIRED":
                need(mid in pending and mid not in held,"MONEY_AUDIT_PENDING_EXPIRATION");del pending[mid]
            elif k=="OPEN_FILL":
                need(pending.get(mid)==units and ("FILL",mid,at) in accepted_checks and mid not in opens,"MONEY_AUDIT_OPEN_FILL")
                del pending[mid];held[mid]=units;opens[mid]=e;expected=-e["FeeEur"]
            elif k=="CLOSE_FILL":
                need(held.get(mid)==units and mid not in closes and mid in opens,"MONEY_AUDIT_FULL_CLOSE_SCOPE")
                del held[mid];closes[mid]=e;expected=e["ConvertedMovementEur"]-e["FeeEur"]
            elif k in ("FINANCING","CLOSED_FUNDING_SETTLEMENT"):
                need(mid in opens and (k=="FINANCING" and mid in held or k=="CLOSED_FUNDING_SETTLEMENT" and mid in closes),"MONEY_AUDIT_FUNDING_ID")
                expected=e["SignedFundingEur"];funding[mid]+=expected
            else:
                need(k in ("REQUEST_CLOSE","MODEL_NATIVE_STOP_TRIGGER","MODEL_GLOBAL_PROTECTION_SUPERSEDE","MODEL_AUTHORITY_PROTECTION_SUPERSEDE") and mid in held,"MONEY_AUDIT_EVENT_KIND")
            cash+=expected;need(close(expected,e["ExpectedDeltaEur"]) and close(cash,e["CashAfterEur"]),"MONEY_AUDIT_EVENT_DELTA")
        need(close(cash,c["CashEur"]) and {x["ModelId"]:x["Units"] for x in c["Held"]}==held and
            {x["ModelId"]:x["Units"] for x in c["Pending"]}==pending,"MONEY_AUDIT_CLOCK_EXPOSURE")
        need(close(sum(x["RiskReservedEur"] for x in c["Held"]+c["Pending"]),c["RiskReservedEur"]) and
            close(sum(x["MarginEur"] for x in c["Pending"]),c["PendingMarginEur"]),"MONEY_AUDIT_RESERVES")
        known=not c["FundingDebts"] and all(x["FundingThrough"]==at for x in c["Held"])
        need(known==c["FundingKnown"],"MONEY_AUDIT_FUNDING_GATE")
        ledger_equity=None
        if all(x["ConvertedFloatingMovementEur"] is not None and x["ExitFeeEur"] is not None for x in c["Held"]):
            ledger_equity=cash+sum(x["ConvertedFloatingMovementEur"]-x["ExitFeeEur"] for x in c["Held"])
        need((ledger_equity is None and c["LedgerEquityBeforeFundingGateEur"] is None) or close(ledger_equity,c["LedgerEquityBeforeFundingGateEur"]),"MONEY_AUDIT_EQUITY")
        eq=ledger_equity if known else None
        need((eq is None and c["ConditionalEquityEur"] is None) or close(eq,c["ConditionalEquityEur"]),"MONEY_AUDIT_CONDITIONAL_EQUITY")
        if ledger_equity is not None:
            margin=sum(x["MarginEur"] for x in c["Held"])
            need(close(margin,c["UsedMarginEur"]) and close(ledger_equity-margin,c["FreeMarginEur"]),"MONEY_AUDIT_MARGIN")
        if eq is None:
            unknown+=1;missing=True
            for x in c["Held"]:
                if x["MarkStatus"]!="SUPPORTED":gaps[(x["Symbol"],x["MarkStatus"])]+=1
            if not known:gaps[("COMMON","FUNDING_UNRECONCILED")]+=1
        else:
            peak=max(peak,eq);dd=max(dd,1-eq/peak)
        need(close(peak,c["ObservedPeakEur"]) and close(dd,c["MaximumSampledDrawdown"]),"MONEY_AUDIT_SAMPLED_PEAK_DD")
        pe=c["PeakEvidence"];need(pe["At"]==at and pe["LastFinalizedClock"]==at and close(pe["ObservedFinalizedPeakEur"],peak) and
            pe["MissingSampledHistory"]==missing and (not unbounded or pe["UnboundedExposedInterval"]),"MONEY_AUDIT_HISTORY")
        unbounded=pe["UnboundedExposedInterval"]
        need(not unbounded or pe["DemonstrableContinuousUpperEur"] is None,"MONEY_AUDIT_UNBOUNDED")
        bound=c["ConditionalIntervalPeak"]
        if bound is not None:
            need(prior is not None and bound["From"]==prior["At"] and bound["Through"]==at and
                bound["PreviousBookHash"]==prior["EventChainHash"] and close(bound["CashAtStartEur"],prior["CashEur"]) and
                {x["ModelId"]:x["Units"] for x in bound["Positions"]}=={x["ModelId"]:x["Units"] for x in prior["Held"]} and
                close(sum(x["PositiveFundingUpperEur"] for x in bound["Positions"]),bound["PositiveFundingUpperEur"]) and
                close(sum(x["PositiveFloatingUpperEur"] for x in bound["Positions"]),bound["PositiveFloatingUpperEur"]) and
                close(bound["CashAtStartEur"]+bound["PositiveFloatingUpperEur"]+bound["PositiveFundingUpperEur"],bound["EquityUpperEur"]),"MONEY_AUDIT_CONDITIONAL_INTERVAL")
        prior=c
    need(j==len(events),"MONEY_AUDIT_EVENT_TAIL")
    net=Decimal(0);gross=Decimal(0);contributions=defaultdict(lambda:dict(RoundTrips=0,NetEur=Decimal(0),GrossEur=Decimal(0)))
    seen=set()
    for f in r["Closed"]:
        mid=f["PositionId"];need(mid not in seen and mid in closes and f["CompletesRoundTrip"] and
            f["OpenedAt"]==opens[mid]["At"] and f["ClosedAt"]==closes[mid]["At"] and
            f["Units"]==opens[mid]["Units"]==closes[mid]["Units"],"MONEY_AUDIT_EPISODE")
        seen.add(mid);cost=f["SpreadEur"]+f["SlippageEur"]+f["ConversionEur"]
        need(close(f["GrossEur"]-cost,closes[mid]["ConvertedMovementEur"]) and
            close(f["CommissionsEur"],opens[mid]["FeeEur"]+closes[mid]["FeeEur"]) and
            close(-f["FinancingEur"],funding[mid]) and
            close(f["GrossEur"]-cost-f["CommissionsEur"]-f["FinancingEur"],f["NetEur"]),"MONEY_AUDIT_FRAGMENT_COMPONENTS")
        net+=f["NetEur"];gross+=f["GrossEur"];s=contributions[f["Symbol"]];s["RoundTrips"]+=1;s["NetEur"]+=f["NetEur"];s["GrossEur"]+=f["GrossEur"]
    need(seen==set(closes) and close(net,p["ClosedNet"]) and close(gross,p["ClosedGross"]) and
        close(cash,p["Summary"]["CashEur"]) and close(dd,p["Summary"]["MaximumSampledDrawdown"]),"MONEY_AUDIT_TOTALS")
    for s in r["ExposureSegments"]:
        need(set(s)<=set(SEGMENT.split()),"MONEY_AUDIT_SEGMENT_ALLOWLIST")
        a=s["Receipt"];scalar_fields(a,SEGMENT_RECEIPT)
        if s["FinalFragmentNetEur"] is not None:
            loss=max(0,a["ReferenceLifetimeNetEur"]-s["FinalFragmentNetEur"]-a["ResidualLifetimeNetAtFillEur"])
            need(close(loss,s["FinalSegmentLossEur"]) and close(max(0,loss-a["ReserveEur"]),s["FinalOverrunEur"]),"MONEY_AUDIT_SEGMENT_RISK")
        if a["FundingKnownAtFill"]:
            loss=max(0,a["ReferenceLifetimeNetEur"]-a["FragmentNetAtFillEur"]-a["ResidualLifetimeNetAtFillEur"])
            need(close(loss,s["SegmentLossAtFillEur"]) and close(max(0,loss-a["ReserveEur"]),s["OverrunAtFillEur"]),"MONEY_AUDIT_SEGMENT_FILL_RISK")
    need(len(r["ExposureSegments"])==len(r["Closed"]) and len(seen)==p["Summary"]["CompleteRoundTrips"],"MONEY_AUDIT_ROUNDTRIPS")
    return dict(Version=VERSION,Policy=r["Policy"],Cost=r["Cost"],Events=len(events),FinalizedClocks=len(clocks),Checks=len(checks),
        ClosedNetEur=net,ClosedGrossEur=gross,FinalCashEur=cash,CompleteRoundTrips=len(seen),MaximumSampledDrawdown=dd,
        ObservedPeakEur=peak,UnknownFinalizedEquityClocks=unknown,UnknownMarkCauses=[dict(Symbol=s,Reason=t,Count=n) for (s,t),n in sorted(gaps.items())],
        InstrumentAttribution=[dict(Symbol=s,**x) for s,x in sorted(contributions.items())],
        MonetaryArithmeticVerified=True,RawMarketInputsRecomputed=False,CounterfactualMarginalAttributionCertified=False,
        IndependentConfirmation=False,ContinuousDrawdownCertified=False)

def literal():
    # Allowlist controls catch leaking quote objects/unknown future fields.
    scalar_fields(dict(At=1,FeeEur=Decimal(".1234567890123456789012345678")),EVENT)
    for invalid in (dict(At=1,Bid=123),dict(At=1,Reason={"Ask":123})):
        rejected=False
        try:scalar_fields(invalid,EVENT)
        except CaptureContractError:rejected=True
        need(rejected,"MONEY_AUDIT_NEGATIVE_ALLOWLIST")
    need(close(Decimal("1.00000000000000001"),Decimal(1)) and not close(Decimal("1.01"),Decimal(1)),"MONEY_AUDIT_TOLERANCE")
    print("MONEY_AUDIT_PROJECTION_V1_LITERAL_PASS",flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","verify"]);a.add_argument("--root",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    else:print(verify(v.root))
