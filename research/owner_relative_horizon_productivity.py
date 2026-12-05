"""Matched legacy barrier control versus relative-price multi-horizon and resource-productivity allocation, exposed source only."""
import argparse,os,subprocess,shutil
from pathlib import Path
from decimal import Decimal
from . import owner_global_innovation as original
from . import owner_common_family_components as components
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
STUDY="MONETARY_RELATIVE_HORIZON_PRODUCTIVITY_1"
REG=Path("ops/relative-horizon-productivity-20261206.json")
OUT=Path("evidence/relative-horizon-productivity")
def recipes():
    inherited=next(x["Profile"] for x in original.recipes() if x["Id"]=="PEER_INNOVATION_ALL")
    # Explicit common-family profile, no learning/legacy fit dependency.
    root=dict(UseAvailableContext=True,DistributionTargetRanges=Decimal("2.5"),
        EconomicMechanism="SCP1_LOCAL_LIFECYCLE",EconomicGeometryTimeframe="H1",
        EconomicStopRanges=Decimal(".75"),EconomicManagement="BRACKET",
        CompeteEconomicFamilies=True,MinimumContractVolumeOnly=True,
        ObserveIntentExecutionOnTicks=True,KeepAdmissionRiskAtFill=True,ResizeWithinAdmissionRiskAtFill=True,
        UseMarketTimeFxValuation=True,ReserveObservedBarGaps=True,ReserveMarginForStopRisk=True,
        UseWitnessedPortfolioDrawdownGuard=True,ReservePreventiveDrawdownHeadroom=True,
        PersistWitnessedPortfolioCloseUntilExecutable=True,ModeledStopLatencyMs=inherited["ModeledStopLatencyMs"],
        StopReserveMultiplier=inherited.get("StopReserveMultiplier",1))
    return [dict(Id=n,Scope="ALL",HistoryBars=72,Profile=dict(root,RealizableSurfaceMode=m,EconomicManagement=mgmt))
        for n,m,mgmt in (("LEGACY_ASYMMETRIC_BRACKET","LEGACY_PATH","BRACKET"),
            ("RELATIVE_MULTI_BRACKET","MULTI_RELATIVE","BRACKET"),("RELATIVE_MULTI_PRODUCTIVITY","MULTI_RELATIVE_ADAPTIVE","BRACKET"))]
def check(work):
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==components.SOURCE and p["Costs"]==[0,2] and
        p["Cases"]==[r["Id"] for r in recipes()] and p["Orders"]==0 and not p["CloudActivated"],"SURFACE_REGISTRATION")
    work.mkdir(parents=True,exist_ok=True)
    file=work/"profiles.json";write(file,[r["Profile"] for r in recipes()])
    subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--profiles",str(file)],check=True)
def prepare(work):
    original.prepare(work)
    plan=read(work/"global-plan.json");plan.update(Study=STUDY,Cases=recipes(),RegistrationSha256=sha(REG))
    write(work/"relative-plan.json",plan)
def evaluate(work,cost):
    paths=read(work/"paths.json");root=Path(paths["Root"]);plan=work/"relative-plan.json"
    need(sha(root/"source.json")==components.SOURCE and sha(Path(paths["Registry"]))==components.REGISTRY,"SURFACE_SOURCE_BINDING")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"SURFACE_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True);write(OUT/"registered-plan.json",read(plan))
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS="1",MXM_ECONOMIC_PAIRED_DISTRIBUTION="1",
        MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_COMPACT_PATH="1",MXM_ECONOMIC_STREAM_REGISTRY="1",
        MXM_ECONOMIC_MAPPED_PROTECTION="1",MXM_ECONOMIC_COMPACT_CLOCK_INDEX="1",MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR="1",
        DOTNET_GCHeapHardLimit="0x280000000")
    with (OUT/"progress.log").open("w") as log:
        proc=subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
            str(plan),str(root/"source.json"),str(OUT),str(root/"verified-protection"),
            str((Decimal(0),Decimal(".5"),Decimal(1))[cost]),paths["Registry"]],env=env,stdout=log,stderr=subprocess.STDOUT)
    need(proc.returncode==0,"SURFACE_EVALUATION")
    files=sorted((OUT/"checkpoints").glob("*/*.json"))+sorted((OUT/"checkpoints").glob("*/*.jsonl"))
    import time
    sealing=time.monotonic()
    seal_files([(f,f.relative_to(OUT)) for f in files]+[(plan,Path("registered-plan.json"))],
        "relative-horizon-productivity-protected",(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,components.SOURCE,protocol_sha=sha(plan))
    write(OUT/"sealing-time.json",dict(Seconds=Decimal(str(time.monotonic()-sealing))))
    shutil.rmtree(OUT/"checkpoints")
    result=read(OUT/"result.json")
    need(result["Study"]==STUDY and result["SharedPortfolioEvaluations"]==3 and result["Orders"]==0,"SURFACE_RESULT")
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
