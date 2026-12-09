"""Causal executable action targets in the one native C# product, existing sources only."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from . import owner_monetary_support_audit as audit
from . import owner_executable_action_native_maturity as original
from . import owner_monetary_funding_transfer as funding
from . import owner_native_funding_recovery_2 as recovery
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .merge_eur_scenarios import read,exact_json
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/executable-action-compatible-maturity-20261209.json")
OUT=Path("evidence/executable-action-compatible-maturity")
def check():
    original.check()
    p=read(REG)
    need(p["MaximumCompatibleRows"]==168 and p["FilterBeforeDayWeights"] and
        p["OriginalStudy"]=="OWNER_EXECUTABLE_ACTION_NATIVE_MATURITY_2","ACTION_COMPATIBLE_SCOPE")
    need(p["Study"]=="OWNER_EXECUTABLE_ACTION_COMPATIBLE_MATURITY_3" and p["Models"]==["ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"]
        and p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["Costs"]==[0,2] and
        p["AllPeriodsPreviouslyExposed"] and not p["IndependentConfirmation"] and
        p["Orders"]==p["SourceBrokerRequests"]==0 and not p["CloudActivated"],"ACTION_REGISTERED_SCOPE")
    return p
def prepare(work):
    check();original.prepare(work)
    manifest=read(work/"action-manifest.json")
    need(manifest["Study"]=="OWNER_EXECUTABLE_ACTION_NATIVE_MATURITY_2","ACTION_ORIGINAL_SOURCE_BINDING")
    manifest["Study"]="OWNER_EXECUTABLE_ACTION_COMPATIBLE_MATURITY_3"
    write(work/"action-manifest.json",manifest)
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),
        "ACTION_CREDENTIAL_FREE_EVALUATION")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"action-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--executable-action-study",str(work/"action-manifest.json"),str(OUT/"summary.json")],check=True)
    result=read(OUT/"summary.json")
    need(result["Study"]==p["Study"] and result["ManifestSha256"]==sha(work/"action-manifest.json") and
        len(result["Sources"])==2 and result["Orders"]==result["SourceBrokerRequests"]==0 and
        not result["IndependentConfirmation"] and not result["CloudActivated"],"ACTION_RESULT_SCOPE")
if __name__=="__main__":
    parser=argparse.ArgumentParser();parser.add_argument("stage",choices=["check","prepare","evaluate"])
    parser.add_argument("--work",type=Path);args=parser.parse_args()
    if args.stage=="check":check()
    elif args.stage=="prepare":prepare(args.work)
    else:evaluate(args.work)
