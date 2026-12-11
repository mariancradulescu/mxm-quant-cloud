"""Independent arithmetic of realized held-action operands, without raw quotes.
These conditional labels do not establish joint competing-book value or policy profit.
"""
import argparse,tempfile
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
FIELDS=set("policy Cost Symbol Side HorizonHours Identity ComparisonKey Position Origin DecisionAt AvailableAt Action ClosedUnits ResidualUnits OriginalUnits FirstExitAt ResidualExitAt CurrentMovementEur CurrentExitFeeEur FirstMovementEur FirstExitFeeEur ResidualMovementEur ResidualExitFeeEur CurrentLiquidationIncrement IncrementalPriceAndExitCosts FutureSignedFunding IncrementalNet FirstExitReason ResidualExitReason BookedEntryCostsRecharged ConditionalModelLabel CommonCompetingCapitalKnown HistoricalBrokerMoneyCertified".split())
TOL=Decimal("1e-12")
def close(a,b):return a is not None and b is not None and abs(a-b)<=TOL
def row(x):
    need(set(x)==FIELDS and all(y is None or type(y) in (str,int,bool,Decimal) for y in x.values()) and
        type(x["Side"]) is int and x["Side"] in (-1,1) and type(x["HorizonHours"]) is int and x["HorizonHours"] in (1,2) and
        x["Origin"]<x["DecisionAt"]<x["AvailableAt"] and not x["BookedEntryCostsRecharged"] and
        x["ConditionalModelLabel"] and not x["CommonCompetingCapitalKnown"] and not x["HistoricalBrokerMoneyCertified"],
        "REALIZED_REMAINING_SCHEMA_MATURITY")
    c,r,u=(x[k] for k in ("ClosedUnits","ResidualUnits","OriginalUnits"))
    need(u>0 and c>=0 and r>=0 and c+r==u and
        x["Action"]==("CLOSE" if r==0 else "HOLD" if c==0 else "REDUCE"),"REALIZED_REMAINING_VOLUME")
    for units,at,move,fee in ((c,x["FirstExitAt"],x["FirstMovementEur"],x["FirstExitFeeEur"]),
        (r,x["ResidualExitAt"],x["ResidualMovementEur"],x["ResidualExitFeeEur"])):
        need((units==0 and at is None and move==fee==0) or (units>0 and at>x["DecisionAt"] and fee>=0),
            "REALIZED_REMAINING_EXIT_CLOCK")
    need(c==0 or r==0 or x["FirstExitAt"]<x["ResidualExitAt"],"REALIZED_REMAINING_PARTIAL_ORDER")
    need(x["AvailableAt"]==max(x["FirstExitAt"] or 0,x["ResidualExitAt"] or 0) and x["CurrentExitFeeEur"]>=0,
        "REALIZED_REMAINING_AVAILABILITY")
    current=x["CurrentMovementEur"]-x["CurrentExitFeeEur"]
    future=x["FirstMovementEur"]-x["FirstExitFeeEur"]+x["ResidualMovementEur"]-x["ResidualExitFeeEur"]
    need(close(current,x["CurrentLiquidationIncrement"]) and close(future-current,x["IncrementalPriceAndExitCosts"]),
        "REALIZED_REMAINING_PRICE_COST_ARITHMETIC")
    funding=x["FutureSignedFunding"]
    need((funding is None and x["IncrementalNet"] is None) or
        (funding is not None and close(future-current+funding,x["IncrementalNet"])),"REALIZED_REMAINING_NET_ARITHMETIC")
def verify(root):
    with localcontext() as ctx:
        ctx.prec=80
        summary=read(root/"summary.json");index=read(root/"realized-operands-index.json")
        need(summary["Study"] in ("OWNER_RECOVERED_HELD_ACTION_LABELS_1","OWNER_INTRAHOUR_HELD_ACTION_LABELS_1") and summary["CompleteStudy"] and
            summary["ProjectionVersion"]=="MXM_REALIZED_REMAINING_OPERANDS_V1","REALIZED_REMAINING_STUDY")
        allrows=[];names=set()
        for x in index:
            name=x["File"]
            need(Path(name).name==name and name.startswith("realized-operands-") and name.endswith(".json") and
                name not in names and sha(root/name)==x["Sha256"],"REALIZED_REMAINING_SHARD_ID")
            names.add(name);rows=read(root/name);need(len(rows)==x["Rows"],"REALIZED_REMAINING_SHARD_ROWS")
            for r in rows:row(r)
            allrows.extend(rows)
        need(len({x["Identity"] for x in allrows})==len(allrows),"REALIZED_REMAINING_IDENTITY_DUPLICATE")
        by=[]
        for b in summary["Books"]:
            selected=[x for x in allrows if x["policy"]==b["Policy"] and x["Cost"]==b["Cost"]]
            need(sum(x["IncrementalNet"] is not None for x in selected)==b["FundedLabels"] and
                sum(x["IncrementalNet"] is None for x in selected)==b["PriceOnlyLabels"] and
                sum(x["Action"]=="REDUCE" and x["IncrementalNet"] is not None for x in selected)==b["FundedReduceLabels"],
                "REALIZED_REMAINING_SUMMARY_COUNTS")
            by.append(dict(Policy=b["Policy"],Cost=b["Cost"],OperandRows=len(selected),FundedLabels=b["FundedLabels"],
                FundedReduceLabels=b["FundedReduceLabels"]))
        return dict(Version="MXM_REALIZED_REMAINING_OPERANDS_V1",Books=by,OperandRows=len(allrows),
            ArithmeticVerified=True,RawQuotesRecomputed=False,CommonCompetingCapitalKnown=False,
            FullEconomicManagementEffectCertified=False,ContinuousDrawdownCertified=False,IndependentConfirmation=False)
def literal():
    from .guard import CaptureContractError
    x=dict.fromkeys(FIELDS,0)
    x.update(policy="SYNTHETIC",Cost=0,Symbol="X",Side=1,HorizonHours=1,Identity="I",ComparisonKey="K",Position="P",
        Origin=1,DecisionAt=2,AvailableAt=4,Action="REDUCE",ClosedUnits=Decimal(1),ResidualUnits=Decimal(1),OriginalUnits=Decimal(2),
        FirstExitAt=3,ResidualExitAt=4,CurrentMovementEur=Decimal(3),CurrentExitFeeEur=Decimal(1),
        FirstMovementEur=Decimal(2),FirstExitFeeEur=Decimal(1),ResidualMovementEur=Decimal(5),ResidualExitFeeEur=Decimal(1),
        CurrentLiquidationIncrement=Decimal(2),IncrementalPriceAndExitCosts=Decimal(3),
        FutureSignedFunding=Decimal(-1),IncrementalNet=Decimal(2),FirstExitReason="A",ResidualExitReason="B",
        BookedEntryCostsRecharged=False,ConditionalModelLabel=True,CommonCompetingCapitalKnown=False,HistoricalBrokerMoneyCertified=False)
    row(x)
    for k,v in (("IncrementalNet",Decimal(3)),("CurrentExitFeeEur",Decimal(2)),("FutureSignedFunding",Decimal(1)),
        ("OriginalUnits",Decimal(3)),("AvailableAt",2),("RawBid",Decimal(100))):
        bad=dict(x);bad[k]=v
        try:row(bad)
        except CaptureContractError:continue
        raise RuntimeError("REALIZED_REMAINING_NEGATIVE_CONTROL")
    print("REALIZED_REMAINING_ARITHMETIC_AND_SIX_NEGATIVE_CONTROLS_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","verify"]);a.add_argument("--root",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    else:write(v.root/"arithmetic-readback.json",verify(v.root))
