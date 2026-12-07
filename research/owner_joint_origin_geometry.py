"""One joint path and matched economics study using the existing immutable source."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_information_sufficiency as original
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/joint-origin-geometry-20261207.json")
OUT=Path("evidence/joint-origin-geometry")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_JOINT_ORIGIN_GEOMETRY_1" and p["SourceSha256"]==original.check()["SourceSha256"] and p["PriorRun"]==47760156955 and p["Orders"]==0 and not p["CloudActivated"],"JOINT_REGISTRATION")
    return p
def prepare(work):check();original.prepare(work)
def evaluate(work):
    p=check();b=read(work/"binding.json");src=Path(b["Source"]);plan=work/"information-plan.json"
    need(sha(src)==p["SourceSha256"] and sha(plan)==b["PlanSha256"],"JOINT_BINDING")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"JOINT_CREDENTIALS")
    OUT.mkdir(parents=True,exist_ok=True)
    subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--joint-origin",str(plan),str(src),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==p["Study"] and d["SourceSha256"]==p["SourceSha256"] and d["ProtocolSha256"]==sha(plan) and d["BeforeAdmission"] and d["JointPathAssociationPreserved"] and not d["PortfolioEvaluated"] and d["Orders"]==d["SourceBrokerRequests"]==d["OriginalPoliciesReplayed"]==0 and not d["CloudActivated"],"JOINT_RESULT")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
