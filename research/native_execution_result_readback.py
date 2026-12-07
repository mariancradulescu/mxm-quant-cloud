"""Read existing native intervention books; never replay a policy or request broker data."""
import json,subprocess
from decimal import Decimal
from pathlib import Path
from .merge_eur_scenarios import read
from .bounded_exact_json import write
SOURCE=Path("native-intervention-result")
OUT=Path("evidence/native-execution-utility-readback")
FROZEN="57dd8ca7f1be35a3801573f6fbb0428b465e495d"
WITNESS=(1795208415000,"XAUUSD",1)
def origin(identity):
    a=identity.split("/")
    return int(a[2]),a[3],int(a[4][1:])
def original_book(model,cost):
    p="evidence/executable-action-native-maturity/CURRENT_EXPOSED/book-"+model+"-S"+str(cost)+".json"
    return json.loads(subprocess.check_output(["git","show",FROZEN+":"+p]),parse_float=Decimal)
def groups(rows,key):
    result=[]
    for value in sorted(set(key(r) for r in rows),key=str):
        selected=[r for r in rows if key(r)==value]
        result.append(dict(Value=value,Closed=len(selected),Gross=sum((r["GrossEur"] for r in selected),Decimal(0)),
                           Net=sum((r["NetEur"] for r in selected),Decimal(0))))
    return result
def main():
    summary=read(SOURCE/"summary.json")
    reports=[];witness=[]
    original=original_book("ACTION_PRIOR",2)
    old=[r for r in original["Closed"] if origin(r["PositionId"])==WITNESS]
    if len(old)!=1:raise ValueError("MATERIAL_ORIGINAL_WITNESS_NOT_UNIQUE")
    for s in summary["Sources"]:
        root=SOURCE/s["Source"]
        for p in s["Book"]["Policies"]:
            b=read(root/p["DetailsFile"])
            sides={f["Id"]:f["Side"] for f in b["Fills"] if f["Kind"]=="OPEN_FILL"}
            if sum(bool(r["CompletesRoundTrip"]) for r in b["Closed"])!=p["Summary"]["CompleteRoundTrips"]:
                raise ValueError("READBACK_ROUND_TRIP_CARDINALITY")
            reports.append(dict(Source=s["Source"],Policy=p["Policy"],Cost=p["Cost"],Summary=p,
                ProtectiveRequests=len(b["NativeManagementReceipts"]),HeldValuationRecoveries=len(b["HeldValuationRecoveries"]),
                BySymbol=groups(b["Closed"],lambda r:origin(r["PositionId"])[1]),
                ByDirection=groups(b["Closed"],lambda r:sides[r["PositionId"]]),
                ByHorizon=groups(b["Closed"],lambda r:origin(r["PositionId"])[2])))
            if s["Source"]=="CURRENT_EXPOSED" and p["Cost"]==2 and p["Policy"].startswith("ACTION_PRIOR"):
                same=lambda r:origin(r.get("PositionId",r.get("Id","")))==WITNESS
                witness.append(dict(Policy=p["Policy"],
                    Decisions=[d for d in b["Decisions"] if (d["At"],d["Symbol"],d["H"])==WITNESS],
                    NewFills=[r for r in b["Fills"] if same(r)],
                    NewClosed=[r for r in b["Closed"] if same(r)],
                    Management=[r for r in b["NativeManagementReceipts"] if same(r)],
                    OriginalOutcomeIsNotGuaranteedAlternativeOutcome=True))
    current=SOURCE/"CURRENT_EXPOSED";utility=[]
    for shard in read(current/"utility-index.json"):
        for r in read(current/shard["File"]):
            if r["Model"]=="ACTION_PRIOR" and (r["At"],r["Symbol"],r["H"])==WITNESS:utility.append(r)
    write(OUT/"portfolio-readback.json",dict(Study=summary["Study"],ReadbackOnly=True,Portfolios=reports,
        OriginalPoliciesReplayed=0,NewPoliciesReplayed=0,Orders=0,SourceBrokerRequests=0,CloudActivated=False,
        IndependentConfirmation=False,ContinuousDrawdownCertified=False))
    write(OUT/"material-witness.json",dict(Original=old,Interventions=witness,UtilityAtOriginalOrigin=utility,
        OriginalPoliciesReplayed=0,NewPoliciesReplayed=0,NoGuaranteedCounterfactualProfitClaim=True))
    write(OUT/"compact-summary.json",dict(Study=summary["Study"],Sources=[dict(Source=s["Source"],
        FrozenEquityRecovery=s["FrozenEquityRecovery"],UtilityFits=s["UtilityFits"],
        PredictiveAndDecisionMetrics=s["PredictiveAndDecisionMetrics"],Comparisons=s["Comparisons"],
        Portfolios=[dict(Policy=p["Policy"],Cost=p["Cost"],Gross=p["ClosedGross"],Net=p["ClosedNet"],
            ReconciledNet=p["FullyReconciledClosedNet"],Summary=p["Summary"],UnknownEquity=p["UnknownEquityClocks"],
            RiskOverruns=p["RiskOverrunCount"],RiskOverrunEur=p["RiskOverrunEur"],
            Management=p["Counts"].get("EXECUTABILITY_PROTECTIVE_CLOSE_REQUEST",0),
            MarginEurHours=p["MarginEurHours"],PendingMarginEurHours=p["PendingMarginEurHours"],
            NetPerKnownMarginEurHour=p["ObservedClosedNetPerKnownMarginEurHour"],
            CompleteDenominator=p["CapitalTimeDenominatorComplete"],Weeks=p["ObservedIsoWeeks"]) for p in s["Book"]["Policies"]])
        for s in summary["Sources"]],NativeSeconds=summary["NativeSeconds"],
        PeakWorkingSetBytes=summary["PeakWorkingSetBytes"],ReadbackOnly=True,
        ContinuousDrawdownCertified=False,IndependentConfirmation=False,OperationalQualification=False))
    print("READBACK_CONSERVED_PORTFOLIOS",len(reports),"MATERIAL_INTERVENTIONS",len(witness))
if __name__=="__main__":main()
