"""Registered ordinal cohort path and adaptive management ablation, exposed source only."""
import argparse,os,subprocess,shutil
from pathlib import Path
from decimal import Decimal
from . import owner_global_innovation as original
from . import owner_common_family_components as components
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
STUDY="MONETARY_ORDINAL_COHORT_1"
REG=Path("ops/ordinal-cohort-20261205.json")
OUT=Path("evidence/ordinal-cohort")
def recipes():
    root=next(x["Profile"] for x in original.recipes() if x["Id"]=="PEER_INNOVATION_ALL")
    fixed=dict(root,PredictiveSignalSource="RECONSTRUCTIBLE_ORDINAL_COHORT_TRANSITION",EconomicManagement="BRACKET")
    adaptive=dict(fixed,PredictiveSignalSource="RECONSTRUCTIBLE_ORDINAL_COHORT_ADAPTIVE")
    managed=dict(adaptive,EconomicManagement=root["EconomicManagement"],UseInnovationNetManagement=True)
    return [dict(Id=n,Scope="ALL",HistoryBars=288,Profile=p) for n,p in
        (("ORDINAL_FIXED_BRACKET",fixed),("ORDINAL_ADAPTIVE_BRACKET",adaptive),("ORDINAL_ADAPTIVE_CONTINUATION",managed))]
def check(work):
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==components.SOURCE and p["Costs"]==[0,2] and
        p["Cases"]==[r["Id"] for r in recipes()] and p["Orders"]==0 and not p["CloudActivated"],"ORDINAL_REGISTRATION")
    work.mkdir(parents=True,exist_ok=True)
    file=work/"profiles.json";write(file,[r["Profile"] for r in recipes()])
    subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--profiles",str(file)],check=True)
def prepare(work):
    original.prepare(work)
    plan=read(work/"global-plan.json");plan.update(Study=STUDY,Cases=recipes(),RegistrationSha256=sha(REG))
    write(work/"ordinal-plan.json",plan)
def evaluate(work,cost):
    paths=read(work/"paths.json");root=Path(paths["Root"]);plan=work/"ordinal-plan.json"
    need(sha(root/"source.json")==components.SOURCE and sha(Path(paths["Registry"]))==components.REGISTRY,"ORDINAL_SOURCE_BINDING")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ORDINAL_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True);write(OUT/"registered-plan.json",read(plan))
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS="1",MXM_ECONOMIC_PAIRED_DISTRIBUTION="1",
        MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_COMPACT_PATH="1",MXM_ECONOMIC_STREAM_REGISTRY="1",
        MXM_ECONOMIC_MAPPED_PROTECTION="1",MXM_ECONOMIC_COMPACT_CLOCK_INDEX="1",MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR="1",
        DOTNET_GCHeapHardLimit="0x280000000")
    with (OUT/"progress.log").open("w") as log:
        proc=subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
            str(plan),str(root/"source.json"),str(OUT),str(root/"verified-protection"),
            str((Decimal(0),Decimal(".5"),Decimal(1))[cost]),paths["Registry"]],env=env,stdout=log,stderr=subprocess.STDOUT)
    need(proc.returncode==0,"ORDINAL_EVALUATION")
    files=sorted((OUT/"checkpoints").glob("*/*.json"))+sorted((OUT/"checkpoints").glob("*/*.jsonl"))
    seal_files([(f,f.relative_to(OUT)) for f in files]+[(plan,Path("registered-plan.json"))],
        "ordinal-cohort-protected",(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,components.SOURCE,protocol_sha=sha(plan))
    shutil.rmtree(OUT/"checkpoints")
    result=read(OUT/"result.json")
    need(result["Study"]==STUDY and result["SharedPortfolioEvaluations"]==3 and result["Orders"]==0,"ORDINAL_RESULT")
    rows=[]
    for b in result["CommonBooks"]:
        r=b["Result"];n=r["Closed"];gross=r["ClosedGrossEur"];net=r["ClosedNetEur"]
        rows.append(dict(Id=b["Id"],HistoryBars=b["HistoryBars"],Closed=n,GrossEur=gross,NetEur=net,
            CostEur=None if net is None else gross-net,GrossPerEpisodeEur=gross/n if n else None,
            NetPerEpisodeEur=net/n if n and net is not None else None,Result=r,Later=b["HeldOutMonetary"]))
    write(OUT/"summary.json",dict(Study=STUDY,Cost=cost,Books=rows,SourceSha256=components.SOURCE,
        IndependentConfirmationCertified=False,FullPolicyRamLossRecoveryCertified=False,Orders=0,CloudActivated=False,ResearchOnly=True))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","prepare","evaluate"]);p.add_argument("--work",type=Path,required=True)
    p.add_argument("--cost",type=int,choices=[0,2]);a=p.parse_args()
    if a.stage=="check":check(a.work)
    elif a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work,a.cost)
