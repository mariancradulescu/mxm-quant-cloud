"""Distinct causal NET and common-capital policy study on immutable exposed source."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_information_sufficiency as original
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/joint-net-capital-20261207.json")
OUT=Path("evidence/joint-net-capital")
RECOVERY=Path("ops/joint-net-capital-execution-recovery-20261207.json")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_JOINT_NET_CAPITAL_1" and p["SourceSha256"]==original.check()["SourceSha256"] and
        p["PriorRun"]==47767263752 and p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["TrainingMaturedMax"]==168 and
        p["AllPeriodsAlreadyExposed"] and p["Orders"]==0 and not p["CloudActivated"],"NET_REGISTRATION")
    if RECOVERY.exists():
        r=read(RECOVERY)
        need(r["FailedRun"]==47779220914 and r["SourceSha256"]==p["SourceSha256"] and r["PolicyParametersUnchanged"] and
            r["OriginalCompletedEvaluationsReplayed"]==0 and r["Orders"]==0,"NET_RECOVERY_REGISTRATION")
    return p
def prepare(work):check();original.prepare(work)
def evaluate(work):
    p=check();b=read(work/"binding.json");src=Path(b["Source"]);plan=work/"information-plan.json"
    need(sha(src)==p["SourceSha256"] and sha(plan)==b["PlanSha256"],"NET_INPUT_BINDING")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"NET_NO_CREDENTIALS")
    OUT.mkdir(parents=True,exist_ok=True)
    if RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--joint-net",str(plan),str(src),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==p["Study"] and d["SourceSha256"]==p["SourceSha256"] and d["ProtocolSha256"]==sha(plan) and
        not d["PriorStudyReexecuted"] and not d["RelativeInvestigationReexecuted"] and
        d["Orders"]==d["SourceBrokerRequests"]==d["OriginalPoliciesReplayed"]==0 and not d["CloudActivated"] and
        not d["IndependentConfirmation"] and not d["GlobalDrawdownCertified"],"NET_RESULT_BINDING")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
