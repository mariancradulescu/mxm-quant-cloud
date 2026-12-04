"""New preregistered interruption sensitivity; existing policies/data are frozen.
Not a full state-loss recovery proof and not native CLI Monte Carlo/optimisation.
"""
import argparse,json,os,subprocess
from pathlib import Path
from decimal import Decimal
from . import owner_common_family_components as components
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
STUDY="MONETARY_EXISTING_COMMON_BOOK_INTERRUPTION_1"
def prepare(work):
    os.environ["MXM_ESTATE_MONETARY_RESUME"]="1"
    components.check()
    root,receipt=staged.restore_source(work)
    need(receipt["SourceSha256"]==components.SOURCE,"INTERRUPTION_AUTHENTIC_SOURCE")
    old=read(root/"plan.json")
    names=read(Path("research/pav1_market_time_fx_1.json"))["Instruments"]
    plan=dict(old,Study=components.STUDY,OriginalInstruments=names,Variants=components.variants())
    path=work/"interruption-policy-plan.json";write(path,plan)
    registry=estate.risk.restore_registry(work,estate.check())
    need(sha(registry)==components.REGISTRY,"INTERRUPTION_AUTHENTIC_REGISTRY")
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    (work/"recipient.pem").write_bytes(public)
    # Paths contain no credentials. Raw source remains in runner-private storage.
    write(work/"paths.json",dict(Root=str(root.resolve()),Plan=str(path.resolve()),Registry=str(registry.resolve()),
        SourceSha256=sha(root/"source.json"),PlanSha256=sha(path),RegistrySha256=sha(registry)))
def evaluate(work,cost,minutes):
    paths=read(work/"paths.json");root=Path(paths["Root"]);plan=Path(paths["Plan"]);registry=Path(paths["Registry"])
    need(sha(root/"source.json")==paths["SourceSha256"]==components.SOURCE and
        sha(plan)==paths["PlanSha256"] and sha(registry)==paths["RegistrySha256"]==components.REGISTRY,"INTERRUPTION_INPUT_UNCHANGED")
    out=Path("evidence/common-book-interruption");out.mkdir(parents=True,exist_ok=True)
    write(out/"registered-policy-plan.json",read(plan))
    write(out/"experiment.json",dict(Study=STUDY,Cost=cost,Minutes=minutes,SourceSha256=paths["SourceSha256"],
        PlanSha256=paths["PlanSha256"],RegistrySha256=paths["RegistrySha256"],Periods="WEEKLY",
        FirstOffAt=read(plan)["SelectionFrom"]+86400000+36000000,
        Orders=0,SourceBrokerRequests=0,CloudActivated=False,PriorProcessMemoryLost=False))
    result=work/"result";result.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS="1",MXM_ECONOMIC_PAIRED_DISTRIBUTION="1",
        MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_COMPACT_PATH="1",MXM_ECONOMIC_STREAM_REGISTRY="1",
        MXM_ECONOMIC_MAPPED_PROTECTION="1",MXM_ECONOMIC_COMPACT_CLOCK_INDEX="1",MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR="1",
        DOTNET_GCHeapHardLimit="0x280000000")
    # Custody key and GH token are deliberately absent from this process environment.
    need(not any(k in env for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","GH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"NO_RESEARCH_PROCESS_CREDENTIALS")
    with (out/"progress.log").open("w") as log:
        proc=subprocess.Popen(["dotnet",str(Path("src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
            "--owner-common-book-interruption",str(plan),str(root/"source.json"),str(result),str(root/"verified-protection"),
            str((Decimal(0),Decimal(".5"),Decimal(1))[cost]),str(registry),str(minutes)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,"NATIVE_INTERRUPTION_REPLAY_FAILED")
    report=read(result/"result.json")
    need(report["Study"]==STUDY and report["SourcePolicyStudy"]==components.STUDY and
        report["SourceSha256"]==components.SOURCE and report["SharedPortfolioEvaluations"]==5 and
        report["Orders"]==0 and not report["CloudActivated"] and not report["FullAutonomousRestartCertified"],"INTERRUPTION_RESULT")
    for n in ("result.json","holding-valuation-gaps.json","selection.json"):
        if (result/n).exists():(out/n).write_bytes((result/n).read_bytes())
    # Preserve research continuity encrypted for audit; never an operational dependency.
    state_files=sorted((result/"checkpoints").glob("*/*.json"))
    protected="common-book-interruption-protected"
    seal_files([(p,p.relative_to(result)) for p in state_files]+[(plan,Path("registered-policy-plan.json"))],
        protected,(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,components.SOURCE,
        protocol_sha=sha(plan))
    write(out/"research-checkpoints.json",{"Files":{str(p.relative_to(result)):sha(p) for p in (result/"checkpoints").glob("*/*.json")},
        "OperationalDependency":False})
    rows=[]
    for b in report["CommonBooks"]:
        r=b["Result"]
        rows.append(dict(Id=b["Id"],Result=r,HeldOutMonetary=b["HeldOutMonetary"]))
    write(out/"summary.json",dict(Study=STUDY,Cost=cost,Minutes=minutes,SourceSha256=components.SOURCE,Books=rows,
        ResearchOnly=True,Orders=0,CloudActivated=False,FullAutonomousRestartCertified=False))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["prepare","evaluate"]);p.add_argument("--work",type=Path,required=True)
    p.add_argument("--cost",type=int,choices=[0,2]);p.add_argument("--minutes",type=int,choices=[0,15,180]);a=p.parse_args()
    if a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work,a.cost,a.minutes)
