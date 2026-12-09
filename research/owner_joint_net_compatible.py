"""New compatible-history policy only; exact prior report used without replay."""
import argparse,os,subprocess,hashlib
from pathlib import Path
from . import owner_joint_net_capital as original
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/joint-net-compatible-20261209.json")
OUT=Path("evidence/joint-net-compatible")
BASE=Path("research/JointNetCapital/bin/Release/net10.0")
def check():
    p=read(REG);old=original.check()
    need(p["Study"]=="OWNER_JOINT_NET_COMPATIBLE_CAPITAL_2" and
        p["SourceSha256"]==old["SourceSha256"] and p["OriginalRun"]==47781342427 and
        p["OriginalCommit"]=="01a6796fa6732a4d6edb00def2588e4368004761" and
        p["OriginalSummaryBlob"]=="22c3ef97f9d9b131fb4845010453323914578902" and
        p["SupportOrder"]=="STRICT_MATURITY_THEN_MONETARY_COMPATIBILITY_THEN_LAST_168" and
        all(p[k]==old[k] for k in ("MinimumRows","MinimumDays","TrainingMaturedMax","GeometryQuantiles","Objective","CostForecast","CapitalControl","CommonBook","Execution","DiagnosticHorizons","Controls")) and
        p["PreventiveVariant"]=="CONSERVATIVE_CURRENT_LIQUIDATION_RESERVE_NO_RELEASE_ON_UNKNOWN" and
        p["AllPeriodsAlreadyExposed"] and not p["IndependentConfirmation"] and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],"NET_COMPATIBLE_REGISTRATION")
    return p
def prepare(work):
    check();original.prepare(work)
def evaluate(work):
    p=check();b=read(work/"binding.json");src=Path(b["Source"]);plan=work/"information-plan.json"
    need(sha(src)==p["SourceSha256"] and sha(plan)==b["PlanSha256"],"NET_COMPATIBLE_INPUT_BINDING")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN")),"NET_NO_CREDENTIALS")
    frozen=BASE/"frozen-joint-net-summary.json";raw=frozen.read_bytes()
    need(hashlib.sha1(("blob "+str(len(raw))).encode()+bytes([0])+raw).hexdigest()==p["OriginalSummaryBlob"],"NET_FROZEN_BLOB")
    prior=read(frozen)
    need(prior["Study"]=="OWNER_JOINT_NET_CAPITAL_1" and prior["SourceSha256"]==p["SourceSha256"] and prior["ProtocolSha256"]==sha(plan),"NET_FROZEN_SOURCE_PARITY")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    subprocess.run(["dotnet",str((BASE/"Mxm.Replay.dll").resolve()),"--joint-net-compatible",str(plan),str(src),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==p["Study"] and d["SourceSha256"]==p["SourceSha256"] and d["ProtocolSha256"]==sha(plan) and
        not d["PriorStudyReexecuted"] and not d["RelativeInvestigationReexecuted"] and
        d["Orders"]==d["SourceBrokerRequests"]==d["OriginalPoliciesReplayed"]==0 and not d["CloudActivated"] and
        not d["IndependentConfirmation"] and not d["GlobalDrawdownCertified"],"NET_COMPATIBLE_RESULT_BINDING")
    def books(report,key="CommonBooks"):
        rows=report[key]["Policies"];keys={(x["Policy"],x["Cost"]):x for x in rows}
        need(len(keys)==len(rows) and all(x["InitialCapitalEur"]==300 for x in rows),"NET_COMMON_BOOK_ROSTER")
        return keys
    old,new=books(prior),books(d);need(old.keys()==new.keys(),"NET_PAIRED_BOOK_ROSTER")
    fields=("ClosedGross","ClosedSpread","ClosedSlippage","ClosedConversion","ClosedCommission","ClosedFundingDebit","ClosedNet","RiskOverrunCount","RiskOverrunEur","UnknownEquityClocks","UnknownFundingClocks")
    result=[]
    for key in sorted(old):
        a,b=old[key],new[key]
        result.append(dict(Policy=key[0],Cost=key[1],Original={f:a[f] for f in fields},
            Compatible={f:b[f] for f in fields},Delta={f:b[f]-a[f] for f in fields},
            OriginalTrips=a["Summary"]["CompleteRoundTrips"],CompatibleTrips=b["Summary"]["CompleteRoundTrips"],
            OriginalSampledDD=a["Summary"]["MaximumSampledDrawdown"],CompatibleSampledDD=b["Summary"]["MaximumSampledDrawdown"],
            OriginalCash=a["Summary"]["CashEur"],CompatibleCash=b["Summary"]["CashEur"],
            ComparableFinalFunding=b.get("FinalFundingKnown"),OriginalReferencePartialCashPossible=True))
    risk=books(d,"PreventiveCurrentLiquidationBooks");need(risk.keys()==new.keys(),"NET_RISK_VARIANT_ROSTER")
    preventive=[]
    for key in sorted(new):
        a,b=new[key],risk[key]
        need(b["CurrentLiquidationReserveGuardEnabled"] and not a["CurrentLiquidationReserveGuardEnabled"],"NET_RISK_VARIANT_SCOPE")
        preventive.append(dict(Policy=key[0],Cost=key[1],Control={f:a[f] for f in fields},
            Preventive={f:b[f] for f in fields},Delta={f:b[f]-a[f] for f in fields},
            ControlSampledDD=a["Summary"]["MaximumSampledDrawdown"],PreventiveSampledDD=b["Summary"]["MaximumSampledDrawdown"],
            ControlTrips=a["Summary"]["CompleteRoundTrips"],PreventiveTrips=b["Summary"]["CompleteRoundTrips"],
            Counts={k:v for k,v in b["Counts"].items() if k.startswith("CURRENT_LIQUIDATION_")},
            ConditionalReserveNotCertifiedLossBound=True))
    write(OUT/"preventive-risk-paired.json",dict(Rows=preventive,SamePredictions=True,IndependentConfirmation=False,
        GlobalDrawdownCertified=False,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
    write(OUT/"paired-frozen-reference.json",dict(OriginalRun=p["OriginalRun"],OriginalCommit=p["OriginalCommit"],OriginalSummaryBlob=p["OriginalSummaryBlob"],
        SourceSha256=p["SourceSha256"],ProtocolSha256=sha(plan),Rows=result,OriginalPoliciesReplayed=0,
        ConditionalModelComparisons=True,IndependentConfirmation=False,GlobalDrawdownCertified=False,Orders=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
