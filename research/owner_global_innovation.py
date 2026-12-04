"""Funded causal ablation and distinct reconstructible price sources. No live orders."""
import argparse,os,subprocess
from pathlib import Path
from decimal import Decimal
from . import owner_common_book_interruption as base
from . import owner_common_family_components as components
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
STUDY="MONETARY_GLOBAL_RECONSTRUCTIBLE_INNOVATION_1"
def recipes():
    control=next(v["Profile"] for v in components.variants() if v["Id"]=="PAV1_V33")
    root={k:v for k,v in control.items() if k!="ComponentProfiles"}
    root.update(RequirePav1DualHorizonAtFill=False,MatchEconomicTransitionHorizonAtFill=False,UseRangeNormalizedPav1=False,
        FamilyBarrierHorizonBars=0,UseNormalizedManagement=False,UseMultiscaleBoundaryManagement=False,Pav1TransitionBars=0)
    peer=dict(root,EconomicMechanism="INTERMARKET_DISLOCATION",PredictiveSignalSource="RECONSTRUCTIBLE_PEER_INNOVATION")
    shock=dict(root,EconomicMechanism="EQUILIBRIUM_REVERSION",PredictiveSignalSource="RECONSTRUCTIBLE_LOCAL_SHOCK")
    cases=[dict(Id=n,Scope=scope,Profile=profile) for n,scope,profile in (
        ("PAV1_V33_CONTROL","ALL",control),("PAV1_V33_WITHOUT_US500","WITHOUT_US500",control),
        ("PAV1_V33_US500_ONLY","US500_ONLY",control),("PEER_INNOVATION_ALL","ALL",peer),
        ("LOCAL_SHOCK_ALL","ALL",shock),("PEER_INNOVATION_WITHOUT_US500","WITHOUT_US500",peer),
        ("LOCAL_SHOCK_WITHOUT_US500","WITHOUT_US500",shock))]
    return cases
def check(work):
    components.check();work.mkdir(parents=True,exist_ok=True)
    path=work/"profile-recipes.json";write(path,[c["Profile"] for c in recipes()])
    subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--profiles",str(path)],check=True)
def prepare(work):
    base.prepare(work)
    paths=read(work/"paths.json");old=read(Path(paths["Plan"]))
    plan=dict(Study=STUDY,SourceSha256=components.SOURCE,Cases=recipes(),
        **{k:old[k] for k in ("SelectionFrom","EvaluationFrom","End")})
    write(work/"global-plan.json",plan)
def evaluate(work,cost):
    paths=read(work/"paths.json");root=Path(paths["Root"]);plan=work/"global-plan.json"
    need(sha(root/"source.json")==components.SOURCE and sha(Path(paths["Registry"]))==components.REGISTRY,"GLOBAL_SOURCE_BINDING")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_CLI_PASSWORD")),"GLOBAL_NO_CREDENTIALS")
    out=Path("evidence/global-innovation");out.mkdir(parents=True,exist_ok=True)
    write(out/"registered-plan.json",read(plan))
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS="1",MXM_ECONOMIC_PAIRED_DISTRIBUTION="1",
        MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_COMPACT_PATH="1",MXM_ECONOMIC_STREAM_REGISTRY="1",
        MXM_ECONOMIC_MAPPED_PROTECTION="1",MXM_ECONOMIC_COMPACT_CLOCK_INDEX="1",MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR="1",
        DOTNET_GCHeapHardLimit="0x280000000")
    with (out/"progress.log").open("w") as log:
        proc=subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
            str(plan),str(root/"source.json"),str(out),str(root/"verified-protection"),
            str((Decimal(0),Decimal(".5"),Decimal(1))[cost]),paths["Registry"]],env=env,stdout=log,stderr=subprocess.STDOUT)
    need(proc.returncode==0,"GLOBAL_INNOVATION_EXECUTION")
    saved=sorted((out/"checkpoints").glob("*/*.json"))
    seal_files([(f,f.relative_to(out)) for f in saved]+[(plan,Path("registered-plan.json"))],
        "global-innovation-protected",(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,components.SOURCE,
        protocol_sha=sha(plan))
    # Plaintext remains private on the ephemeral runner.
    import shutil
    shutil.rmtree(out/"checkpoints")
    result=read(out/"result.json");need(result["SharedPortfolioEvaluations"]==7 and result["Orders"]==0,"GLOBAL_RESULT")
    rows=[]
    for b in result["CommonBooks"]:
        es=b["Details"]["Episodes"];groups={}
        for e in es:
            if e["CloseAt"]<result["EvaluationFrom"]:continue
            groups.setdefault(e["Symbol"],[]).append(e)
        by_symbol={s:dict(Closed=len(v),GrossEur=sum((e["GrossEur"] for e in v),Decimal(0)),
            NetEur=sum((e["NetEur"] for e in v),Decimal(0)) if all(e["NetEur"] is not None for e in v) else None)
            for s,v in sorted(groups.items())}
        rows.append(dict(Id=b["Id"],Scope=b["Scope"],Result=b["Result"],Later=b["HeldOutMonetary"],BySymbolLater=by_symbol))
    write(out/"summary.json",dict(Study=STUDY,Cost=cost,Books=rows,SourceSha256=components.SOURCE,
        FullRamLossEconomicRecoveryCertified=False,Orders=0,CloudActivated=False,ResearchOnly=True))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","prepare","evaluate"]);p.add_argument("--work",type=Path,required=True)
    p.add_argument("--cost",type=int,choices=[0,2]);a=p.parse_args()
    if a.stage=="check":check(a.work)
    elif a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work,a.cost)
