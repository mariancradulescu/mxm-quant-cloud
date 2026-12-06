"""One source-only information and funding coverage evaluation. No portfolio replay."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_estate_staged_recovery as staged
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
STUDY="OWNER_PARTIAL_PRICE_COMPONENTS_1"
REG=Path("ops/partial-price-components-20261206.json")
OUT=Path("evidence/partial-price-components")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4" and p["Orders"]==0 and not p["CloudActivated"],"INFORMATION_REGISTRATION")
    return p
def prepare(work):
    p=check()
    os.environ["MXM_ESTATE_MONETARY_RESUME"]="1"
    root,receipt=staged.restore_source(work)
    need(sha(root/"source.json")==p["SourceSha256"]==receipt["SourceSha256"],"INFORMATION_SOURCE")
    plan=read(root/"plan.json");plan["Study"]=STUDY
    write(work/"partial-price-plan.json",plan)
    write(work/"binding.json",dict(Source=str((root/"source.json").resolve()),PlanSha256=sha(work/"partial-price-plan.json"),SourceSha256=p["SourceSha256"]))
def evaluate(work):
    p=check();b=read(work/"binding.json");source=Path(b["Source"]);plan=work/"partial-price-plan.json"
    need(sha(source)==b["SourceSha256"]==p["SourceSha256"] and sha(plan)==b["PlanSha256"],"INFORMATION_INPUT_HASH")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"INFORMATION_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    subprocess.run(["dotnet",str(Path("src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--owner-partial-price-components",str(plan),str(source),str(OUT/"summary.json")],check=True)
    result=read(OUT/"summary.json")
    need(result["Study"]==STUDY and result["SourceSha256"]==p["SourceSha256"] and result["ProtocolSha256"]==sha(plan) and result["Orders"]==0 and not result["PortfolioEvaluated"] and not result["CloudActivated"],"INFORMATION_RESULT")
    write(OUT/"registered-plan.json",read(plan))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:check()
