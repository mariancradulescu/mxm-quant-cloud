"""Native prequential estimator on original decisions; never advance the policy."""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_frozen_lifecycle_cause_readback as lifecycle
from . import owner_compact_monetary_reference as compact
STUDY="OWNER_FROZEN_MANAGEMENT_VALUE_1"
REG=Path("ops/frozen-management-value-20261207.json")
OUT=Path("evidence/frozen-management-value")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["Target"]=="REALIZED_POLICY_CONTINUATION_VS_LIQUIDATE_NOW" and p["MinimumEntryDays"]==p["MinimumEpisodes"]==5 and
        p["FitClock"]=="UTC_DAY_START_STRICTLY_PRIOR_AVAILABLE" and p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["IndependentConfirmation"],"MANAGEMENT_VALUE_REG")
    compact.check()
    return p
def restore(work,cost,book):
    check();lifecycle.restore(work,cost,book)
    compact.restore(work/"compact",(cost,book))
def evaluate(work,cost,book,dll):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"MANAGEMENT_VALUE_NO_CREDENTIALS")
    b=read(work/"binding.json")
    need(sha(work/"checkpoint.json")==b["CheckpointSha256"]==lifecycle.CHECKPOINTS[cost,book][0],"MANAGEMENT_VALUE_CHECKPOINT")
    pin=next(x for x in compact.check()["Pins"] if (x["Cost"],x["Book"])==(cost,book))
    oldfile=work/"compact"/f"S{cost}-B{book}.json"
    need(sha(oldfile)==pin["EconomicSha256"],"MANAGEMENT_VALUE_ORIGINAL_LABELS")
    old=read(oldfile)["ManagementRecovered"];prior={x["DecisionSequence"]:x for x in old}
    oldsummary=read(work/"compact"/f"S{cost}-B{book}-summary.json")
    dest=work/"native.json"
    subprocess.run(["dotnet",str(dll),str(work/"checkpoint.json"),original.BOOKS[book],str(cost),str(dest)],check=True)
    d=read(dest);private=read(Path(str(dest)+".private"))
    need(d["TerminalLedgerEventHash"]==oldsummary["TerminalLedgerEventHash"] and d["StrictLabels"]==oldsummary["Management"]["Rows"] and
        d["Id"]==oldsummary["Id"] and d["Cost"]==cost and len(prior)==oldsummary["Management"]["KnownRemaining"] and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==d["DecisionChanges"]==0 and
        not d["CloudActivated"] and not d["IndependentConfirmation"],"MANAGEMENT_VALUE_ORIGINAL_BINDING")
    qualified=[x for x in private["Labels"] if x["RemainingNetVsLiquidateEur"] is not None]
    need(len(qualified)==d["QualifiedLabels"] and all(x["DecisionSequence"] in prior and
        x["ReceiptHash"]==prior[x["DecisionSequence"]]["ReceiptHash"] and
        x["RemainingNetVsLiquidateEur"]==prior[x["DecisionSequence"]]["RemainingNetVsLiquidateEur"] for x in qualified),"MANAGEMENT_VALUE_QUALIFIED_PARITY")
    old_status={}
    for x in private["Labels"]:
        if x["DecisionSequence"] in prior:
            k=x["Status"];old_status[k]=old_status.get(k,0)+1
    d.update(Study=STUDY,Binding=b,Registration=p,PreviousRecovered=len(old),PreviouslyRecoveredNowByStatus=old_status,
        PreviousCashLabelsUnchanged=True,NoRetrospectivePolicySelection=True)
    OUT.mkdir(parents=True,exist_ok=True)
    m=seal_files([(Path(str(dest)+".private"),Path("management-qualified-individual.json"))],OUT/"protected",
        (work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d["ProtectedWitnessSha256"]=m["Files"][0]["Sha256"]
    write(OUT/"summary.json",d)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path)
    a.add_argument("--cost",type=int,choices=[0,2]);a.add_argument("--book",type=int,choices=[0,1]);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore(v.work,v.cost,v.book)
    else:evaluate(v.work,v.cost,v.book,v.dll)
