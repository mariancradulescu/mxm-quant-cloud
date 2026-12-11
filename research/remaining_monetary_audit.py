"""Recalculate conditional HOLD/REDUCE/CLOSE money from price-free operands.
No native summary is used as an arithmetic operand. This is not a raw-source audit.
"""
import argparse, copy, re
from decimal import Decimal, localcontext
from pathlib import Path
from .decode import need, CaptureContractError
from .merge_eur_scenarios import read
from .bounded_exact_json import write

VERSION="MXM_REMAINING_MONETARY_OPERANDS_V1"
TOL=Decimal(".000000001")
TOP="Version PositionHash ComparisonHash DecisionAt Action OriginalUnits MinimumUnits UnitStep CurrentConvertedMovementEur CurrentExitFeeEur CurrentLiquidationIncrementEur AlreadyBookedEntryFeeEur AlreadyBookedEntryConversionEur AlreadyBookedFundingEur AlreadyBookedLateFundingAllocatedToHeldEur CurrentHeldMarginEur RequestedMarginReleaseEur ActualMarginReleasedOnRequestEur Paths Totals RawPricesIncluded BrokerIdentifiersIncluded HistoricalBrokerMonetaryAuthorityCertified CompleteCommonPortfolioReconciled IndependentConfirmation OrdersEnabled"
ROW="PathHash SourceOrigin AvailableAt Weight ClosedUnits ResidualUnits CloseAt ResidualExitAt CloseConvertedMovementEur CloseExitFeeEur ResidualConvertedMovementEur ResidualExitFeeEur FutureSignedFundingEur AdditionalDebitEur CompetingCapitalValueEur IncrementalNetEur UtilityEur"
TOTAL="Paths DistinctOrigins MaturityDays LatestAvailableAt ExpectedIncrementalNetEur ExpectedCompetingCapitalValueEur ExpectedUtilityEur ExpectedExitCommissionsEur ExpectedFutureSignedFundingEur ExpectedAdditionalDebitEur PositiveProbability NegativeProbability ZeroProbability Q10 Q50 Q90 WorstProjectedIncrementalLossEur"
def equal(a,b):return abs(a-b)<=TOL
def verify(receipt):
    with localcontext() as ctx:
        ctx.prec=60
        return _verify(receipt)
def _verify(r):
    need(type(r) is dict and set(r)==set(TOP.split()) and r["Version"]==VERSION and
        not any(r[k] for k in ("RawPricesIncluded","BrokerIdentifiersIncluded","HistoricalBrokerMonetaryAuthorityCertified",
            "CompleteCommonPortfolioReconciled","IndependentConfirmation","OrdersEnabled")),"REMAINING_AUDIT_SCOPE")
    need(all(type(r[k]) is str and re.fullmatch(r"[a-f0-9]{64}",r[k]) for k in ("PositionHash","ComparisonHash")),"REMAINING_AUDIT_IDENTITY_HASH")
    need(type(r["DecisionAt"]) is int and r["DecisionAt"]>0 and r["OriginalUnits"]>0 and
        r["MinimumUnits"]>0 and r["UnitStep"]>0 and r["ActualMarginReleasedOnRequestEur"]==0 and
        r["CurrentExitFeeEur"]>=0 and r["AlreadyBookedEntryFeeEur"]>=0 and r["AlreadyBookedEntryConversionEur"]>=0,
        "REMAINING_AUDIT_REFERENCE")
    current=r["CurrentConvertedMovementEur"]-r["CurrentExitFeeEur"]
    need(equal(current,r["CurrentLiquidationIncrementEur"]),"REMAINING_AUDIT_LIQUIDATION")
    need(type(r["Paths"]) is list and bool(r["Paths"]) and type(r["Totals"]) is dict and
        set(r["Totals"])==set(TOTAL.split()),"REMAINING_AUDIT_ROSTER")
    first=r["Paths"][0];closed=first["ClosedUnits"];residual=first["ResidualUnits"]
    def grid(n):return n==0 or n>=r["MinimumUnits"] and n%r["UnitStep"]==0
    need(closed>=0 and residual>=0 and closed+residual==r["OriginalUnits"] and grid(closed) and grid(residual) and
        r["Action"]==("CLOSE" if residual==0 else "HOLD" if closed==0 else "REDUCE"),"REMAINING_AUDIT_VOLUME_DOMAIN")
    need(r["CurrentHeldMarginEur"]>=0 and equal(r["CurrentHeldMarginEur"]*closed/r["OriginalUnits"],r["RequestedMarginReleaseEur"]),"REMAINING_AUDIT_REQUESTED_MARGIN")
    seen=set();rows=[]
    for p in r["Paths"]:
        need(type(p) is dict and set(p)==set(ROW.split()) and type(p["PathHash"]) is str and re.fullmatch(r"[a-f0-9]{64}",p["PathHash"]) and p["PathHash"] not in seen and
            p["ClosedUnits"]==closed and p["ResidualUnits"]==residual and p["Weight"]>0 and
            0<p["SourceOrigin"]<p["AvailableAt"]<r["DecisionAt"],"REMAINING_AUDIT_MATURE_PATH")
        seen.add(p["PathHash"])
        need((p["CloseAt"] is None if closed==0 else p["CloseAt"]>=r["DecisionAt"]) and
            (p["ResidualExitAt"] is None if residual==0 else p["ResidualExitAt"]>=r["DecisionAt"]) and
            (closed==0 or residual==0 or p["CloseAt"]<p["ResidualExitAt"]),"REMAINING_AUDIT_LEG_ORDER")
        for units,movement,fee in ((closed,p["CloseConvertedMovementEur"],p["CloseExitFeeEur"]),
            (residual,p["ResidualConvertedMovementEur"],p["ResidualExitFeeEur"])):
            need(fee>=0 and (units>0 or movement==fee==0),"REMAINING_AUDIT_ABSENT_LEG")
        need(p["AdditionalDebitEur"]>=0 and p["CompetingCapitalValueEur"]>=0,"REMAINING_AUDIT_COST_DOMAIN")
        net=p["CloseConvertedMovementEur"]-p["CloseExitFeeEur"]+p["ResidualConvertedMovementEur"]-p["ResidualExitFeeEur"]+p["FutureSignedFundingEur"]-p["AdditionalDebitEur"]-current
        utility=net-p["CompetingCapitalValueEur"]
        need(equal(net,p["IncrementalNetEur"]) and equal(utility,p["UtilityEur"]),"REMAINING_AUDIT_PATH_ARITHMETIC")
        rows.append(dict(p,RecalculatedNet=net,RecalculatedUtility=utility))
    mass=sum(x["Weight"] for x in rows)
    def mean(f):return sum(x["Weight"]*f(x) for x in rows)/mass
    def quantile(q):
        total=Decimal(0)
        for x in sorted(rows,key=lambda x:(x["RecalculatedNet"],x["PathHash"])):
            total+=x["Weight"]
            if total>=q*mass:return x["RecalculatedNet"]
        raise AssertionError("REMAINING_AUDIT_QUANTILE")
    values=dict(Paths=len(rows),DistinctOrigins=len({x["SourceOrigin"] for x in rows}),
        MaturityDays=len({x["AvailableAt"]//86400000 for x in rows}),LatestAvailableAt=max(x["AvailableAt"] for x in rows),
        ExpectedIncrementalNetEur=mean(lambda x:x["RecalculatedNet"]),
        ExpectedCompetingCapitalValueEur=mean(lambda x:x["CompetingCapitalValueEur"]),
        ExpectedUtilityEur=mean(lambda x:x["RecalculatedUtility"]),
        ExpectedExitCommissionsEur=mean(lambda x:x["CloseExitFeeEur"]+x["ResidualExitFeeEur"]),
        ExpectedFutureSignedFundingEur=mean(lambda x:x["FutureSignedFundingEur"]),
        ExpectedAdditionalDebitEur=mean(lambda x:x["AdditionalDebitEur"]),
        PositiveProbability=mean(lambda x:Decimal(x["RecalculatedNet"]>0)),
        NegativeProbability=mean(lambda x:Decimal(x["RecalculatedNet"]<0)),
        ZeroProbability=mean(lambda x:Decimal(x["RecalculatedNet"]==0)),
        Q10=quantile(Decimal(".1")),Q50=quantile(Decimal(".5")),Q90=quantile(Decimal(".9")),
        WorstProjectedIncrementalLossEur=max(0,-min(x["RecalculatedNet"] for x in rows)))
    need(all(equal(v,r["Totals"][k]) for k,v in values.items()),"REMAINING_AUDIT_TOTAL_ARITHMETIC")
    return dict(Version=VERSION,Action=r["Action"],Recalculated=values,MonetaryArithmeticVerified=True,
        RawSourceRecomputed=False,CommonPortfolioOrManagementQualification=False,IndependentConfirmation=False)
def run(source,out):
    r=read(source);reports=[verify(x) for x in r]
    need(len(reports)==6 and {x["Action"] for x in reports}=={"HOLD","REDUCE","CLOSE"},"REMAINING_AUDIT_SYNTHETIC_COVERAGE")
    # Independent negative controls alter one monetary operand, timing, volume,
    # cost or public schema while keeping the native claim unchanged.
    for change in ("net","fee","funding","capital","maturity","volume","price","release"):
        x=copy.deepcopy(r[1])
        if change=="net":x["Paths"][0]["IncrementalNetEur"]+=Decimal(".01")
        elif change=="fee":x["Paths"][0]["CloseExitFeeEur"]+=Decimal(".01")
        elif change=="funding":x["Paths"][0]["FutureSignedFundingEur"]+=Decimal(".01")
        elif change=="capital":x["Paths"][0]["CompetingCapitalValueEur"]+=Decimal(".01")
        elif change=="maturity":x["Paths"][0]["AvailableAt"]=x["DecisionAt"]
        elif change=="volume":x["Paths"][0]["ResidualUnits"]+=1
        elif change=="price":x["Paths"][0]["Bid"]=100
        else:x["ActualMarginReleasedOnRequestEur"]=1
        rejected=False
        try:verify(x)
        except CaptureContractError:rejected=True
        need(rejected,"REMAINING_AUDIT_NEGATIVE_CONTROL:"+change)
    write(out,dict(Reports=reports,SyntheticOnly=True,NegativeControls=8,AuthenticManagementLabelsProduced=0,
        RawSourceRecomputed=False,CompleteCommonPortfolioReconciled=False,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print("REMAINING_MONETARY_INDEPENDENT_ARITHMETIC_PASS",flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("source",type=Path);a.add_argument("out",type=Path);v=a.parse_args();run(v.source,v.out)
