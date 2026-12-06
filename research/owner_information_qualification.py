"""Causal sign/amplitude separation and RAW72 parity/walk-forward on already exposed data."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from . import owner_information_amplitude as prior
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
STUDY="OWNER_INFORMATION_QUALIFICATION_2"
REG=Path("ops/information-qualification-20261206.json")
OUT=Path("evidence/information-qualification")
COMMIT="f9bcf0e1f923e50789b6f5c0f5b883f7482d2d1f"
BLOB="041510df93cee452d0e534b8f35125428c7c6180"
ORIGINAL="7f5863930a4c32d5df0ce70e1799a5560db4a694e238d6267fb283e90a61236d"
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==prior.check()["SourceSha256"] and p["OriginalPartialRun"]==47656545066 and
         p["ParameterModes"]==["RAW72","RAW36","ELAPSED72H","VALID72"] and p["NoLaterSelection"] and p["Orders"]==0 and
         not p["CloudActivated"],"INFORMATION_QUALIFICATION_REGISTRATION")
    return p
def prepare(work):
    p=check();prior.prepare(work)
    dest=work/"partial-compact.json"
    with dest.open("wb") as stream:
        subprocess.run(["gh","api","-H","Accept: application/vnd.github.raw+json",
            f"repos/{os.environ['GITHUB_REPOSITORY']}/contents/evidence/partial-price-compact/summary.json?ref={COMMIT}"],stdout=stream,check=True)
    raw=dest.read_bytes()
    need(hashlib.sha1(("blob "+str(len(raw))+"\0").encode()+raw).hexdigest()==BLOB,"QUALIFICATION_COMPACT_BLOB")
    d=read(dest)
    need(d["OriginalSummarySha256"]==ORIGINAL and d["SourceSha256"]==p["SourceSha256"] and d["OriginalRun"]==p["OriginalPartialRun"],"QUALIFICATION_COMPACT_BINDING")
    plan=read(work/"information-plan.json");plan["Study"]="OWNER_PARTIAL_PRICE_COMPONENTS_1"
    partial=work/"partial-price-original-plan.json";write(partial,plan)
    need(sha(partial)==d["ProtocolSha256"],"QUALIFICATION_PARTIAL_ORIGINAL_PLAN")
def evaluate(work):
    p=check();b=read(work/"binding.json");src=Path(b["Source"]);plan=work/"information-plan.json"
    need(sha(src)==p["SourceSha256"] and sha(plan)==b["PlanSha256"]==prior.check()["ProtocolSha256"],"QUALIFICATION_EXACT_SOURCE")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"QUALIFICATION_NO_CREDENTIALS")
    OUT.mkdir(parents=True,exist_ok=True)
    subprocess.run(["dotnet",str(prior.DLL),"--information-qualification",str(plan),str(src),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json");old=read(work/"partial-compact.json")
    need(d["Study"]==STUDY and d["SourceSha256"]==p["SourceSha256"] and d["ProtocolSha256"]==sha(plan) and
         d["Raw72NativeParityChecks"]>0 and d["Raw72NativeSupportedParity"]>0 and
         not d["ParameterSelectedOnLaterEvaluation"] and d["CalibrationUsesOnlyPriorMatured"] and
         d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"],"QUALIFICATION_SCOPE")
    fields=("Days","Observations","TrainingAppearances","PartialPathEndpointTrainingAppearances","DayBalancedMse",
            "DayBalancedMae","DayBalancedPinball","DayBalancedBrier","DayBalancedCoverage","DayBalancedSignedPrice")
    def key(x):return x["Phase"],x["H"],x["Target"],x["Mask"]
    expected={key(dict(x,Mask=0 if x["Model"]=="MASK_0" else 7)):x for x in old["Summaries"] if
        (x["Scope"],x["Model"]) in (("OWN_BASE","MASK_0"),("COMMON_BLOCKS","MASK_7"))}
    got={key(x):x for x in d["Raw72OriginalScopeSummary"]}
    need(expected.keys()==got.keys(),"QUALIFICATION_ORIGINAL_SCOPE_ROSTER")
    differences=[dict(Key=list(k),Field=f,Original=expected[k][f],Reproduced=got[k][f]) for k in got for f in fields if got[k][f]!=expected[k][f]]
    write(OUT/"original-raw72-binding.json",dict(OriginalRun=p["OriginalPartialRun"],OriginalSummarySha256=ORIGINAL,
        CompactCommit=COMMIT,CompactBlob=BLOB,OriginalProtocolSha256=old["ProtocolSha256"],
        Scopes=["OWN_BASE/MASK_0","COMMON_BLOCKS/MASK_7"],RowsMatched=len(got),FieldsPerRow=len(fields),
        PerForecastNativeParityChecks=d["Raw72NativeParityChecks"],ExactOriginalAggregateParity=not differences,
        Differences=differences,OriginalPoliciesReplayed=0,IndependentConfirmation=False))
    need(not differences,"QUALIFICATION_RAW72_ORIGINAL_AGGREGATE_MISMATCH")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
