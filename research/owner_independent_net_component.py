"""Two new independent EUR300 component feedback books; historical NET_ONLY is never replayed."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from decimal import Decimal as D
from . import owner_soft_regime as source
from . import owner_original_stage_feedback as previous
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .owner_capital_productivity import summarize
STUDY="MONETARY_INDEPENDENT_NET_COMPONENT_1"
REG=Path("ops/independent-net-component-20261206.json")
OUT=Path("evidence/independent-net-component")
IDS=("COMPONENT_NET_COMPLETE_PATH","COMPONENT_NET_RECONCILED_PATH")
DLL=Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()
def recipes():
    baseline=next(v["Profile"] for v in previous.variants() if v["Id"]=="NET_ONLY")
    rows=[]
    for i,name in enumerate(IDS):
        opts=dict(baseline["OriginalDecisionFeedback"],UseIndependentComponents=True,UseReconciledMonetaryWithIncompletePath=i==1)
        profile=dict(baseline,OriginalDecisionEpochId=STUDY+"/"+os.environ.get("GITHUB_RUN_ID","TECHNICAL")+"/"+name,OriginalDecisionFeedback=opts)
        rows.append(dict(Id=name,UniverseCount=7,Profile=profile))
    return rows
def check(work):
    p=read(REG);rows=recipes();need(p["Study"]==STUDY and p["Cases"]==list(IDS) and p["OriginalSourceSha256"]==source.SOURCE and p["RegistrySha256"]==source.REGISTRY and p["Costs"]==[0,2] and p["Orders"]==0 and not p["CloudActivated"],"COMPONENT_REGISTRATION")
    work.mkdir(parents=True,exist_ok=True)
    file=work/"profiles.json";write(file,[x["Profile"] for x in rows]);subprocess.run(["dotnet",str(DLL),"--profiles",str(file)],check=True)
    source.check()
def prepare(work):
    source.prepare(work)
    plan=read(work/"grid-plan.json");data=read(work/"grid-source.json");parent=read(source.OUT/"source-receipt.json")
    need(parent["Proof"]["OriginalSourceSha256"]==source.SOURCE and parent["Proof"]["RegistrySha256"]==source.REGISTRY,"COMPONENT_ORIGINAL_BINDING")
    plan.update(Study=STUDY,Variants=recipes())
    proof=dict(parent["Proof"],Study=STUDY,RegistrationSha256=sha(REG),OriginalPolicyReplayed=False,
        Cases=list(IDS),TargetBinding="EXPLICIT_WHOLE_EPISODE",IndependentComponentMaturity=True,OriginalForecasts=True)
    digest=lambda x:hashlib.sha256(exact_json(x).encode()).hexdigest()
    registration=digest(plan);evidence=digest(proof)
    data.update(ProtocolSha256=registration,EvidenceManifestSha256=evidence,EngineRevision=os.environ["GITHUB_SHA"])
    plan.update(SourceProtocolSha256=registration,EvidenceManifestSha256=evidence)
    write(work/"grid-source.json",data);write(work/"grid-plan.json",plan)
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    (work/"recipient.pem").write_bytes(public)
    OUT.mkdir(parents=True,exist_ok=True)
    write(OUT/"source-receipt.json",dict(Study=STUDY,SourceSha256=sha(work/"grid-source.json"),ProtocolSha256=sha(work/"grid-plan.json"),Proof=proof))
    write(OUT/"registered-plan.json",plan)
def evaluate(work,cost):
    receipt=read(OUT/"source-receipt.json");plan=read(work/"grid-plan.json")
    need(sha(work/"grid-source.json")==receipt["SourceSha256"] and sha(work/"grid-plan.json")==receipt["ProtocolSha256"],"COMPONENT_SOURCE_HASH")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"COMPONENT_NO_CREDENTIALS")
    dest=work/"native-result";dest.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_COMPACT_COMMON_BOOKS="1",MXM_ECONOMIC_BOUNDED_NEIGHBORS="1",MXM_ECONOMIC_PAIRED_DISTRIBUTION="1",MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_COMPACT_PATH="1",MXM_ECONOMIC_STREAM_REGISTRY="1",MXM_ECONOMIC_MAPPED_PROTECTION="1",DOTNET_GCHeapHardLimit="0x280000000")
    with (OUT/"progress.log").open("w") as log:
        proc=subprocess.Popen(["dotnet",str(DLL),"--component-feedback",str(work/"grid-plan.json"),str(work/"grid-source.json"),str(dest),str(work/"verified-protection"),str(D(cost)/2)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,"COMPONENT_NATIVE_EVALUATION")
    result=read(dest/"result.json")
    need(result["Study"]==STUDY and result["SharedPortfolioEvaluations"]==3 and result["SharedCapitalEur"]==300 and result["SourceSha256"]==receipt["SourceSha256"] and result["ProtocolSha256"]==receipt["ProtocolSha256"] and result["Orders"]==0 and not result["CloudActivated"],"COMPONENT_RESULT_BINDING")
    books={b["Id"]:dict(Full=summarize(b,plan["SelectionFrom"],plan["End"]),Later=summarize(b,plan["EvaluationFrom"],plan["End"]),
        Result={k:b["Result"].get(k) for k in ("Closed","ClosedGrossEur","ClosedNetEur","AllTerminalNetEur","UnknownEquityClocks","SampledDrawdown","Hard21AllFullRegisteredWeeks","BeyondFillRisk","OpenPositions","NativeDecisions","Weeks","ByMarketFamily")}) for b in result["CommonBooks"]}
    need(list(books)==[*IDS,"CASH_MARKET_TIME"],"COMPONENT_BOOK_ROSTER")
    baseline=read(Path(f"docs/original-stage-recovery-20261203/S{cost}/comparison.json"))["Books"]["NET_ONLY"]
    write(OUT/"summary.json",dict(Study=STUDY,Cost=cost,Books=books,FrozenLegacyNetOnly=baseline["Full"],
        FrozenLegacyComparisonDescriptive=True,NewPathFlagPairedSameEngine=True,IndependentConfirmation=False,Orders=0,CloudActivated=False))
    (OUT/"component-stage-evidence.json").write_bytes((dest/"component-stage-evidence.json").read_bytes())
    files=sorted(p for p in (dest/"checkpoints").rglob("*") if p.is_file())
    need(bool(files),"COMPONENT_ORIGINAL_CHECKPOINTS")
    seal_files([(p,p.relative_to(dest)) for p in files]+[(dest/"result.json",Path("result.json")),(work/"grid-plan.json",Path("registered-plan.json"))],
        "independent-net-component-protected",(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,receipt["SourceSha256"],protocol_sha=receipt["ProtocolSha256"])
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path,required=True);a.add_argument("--cost",type=int,choices=[0,2]);v=a.parse_args()
    if v.stage=="check":check(v.work)
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work,v.cost)
