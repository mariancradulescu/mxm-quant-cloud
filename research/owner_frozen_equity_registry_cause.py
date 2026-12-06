"""Read-only held valuation diagnosis of the exact prior unknown roster."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_authentic_funding_equity_source as base
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files

STUDY="OWNER_FROZEN_EQUITY_REGISTRY_CAUSE_1"
REG=Path("ops/frozen-equity-registry-cause-20261206.json")
OUT=Path("evidence/frozen-equity-registry-cause")

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==base.original.SOURCE and
        p["RegistrySha256"]==base.source.REGISTRY and p["UnknownAppearances"]==17830 and
        p["Modes"]==["SOURCE_PREFIX","VERIFIED_REGISTRY","COMPOSED_OFFICIAL_FX"] and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==p["EquityRestated"]==0 and
        not p["CloudActivated"] and not p["GlobalDrawdownCertified"],"EQ_REGISTRY_REGISTRATION")
    base.check()
    return p

def prepare(work):
    p=check()
    base.prepare(work,query_kinds=("equity",))
    need(sha(work/"frozen-funding-recovery/verified-prefix-registry.json")==p["RegistrySha256"],"EQ_REGISTRY_HASH")

def evaluate(work,dll):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EQ_REGISTRY_NO_CREDENTIALS")
    b=read(work/"binding.json")
    need(b["LifecycleWitnesses"]==base.check()["LifecycleWitnesses"] and sha(work/"original-source.json")==p["SourceSha256"],"EQ_REGISTRY_BINDING")
    for x in b["LifecycleWitnesses"]:
        need(sha(work/"queries"/f"S{x['Cost']}-B{x['Book']}-equity.json")==x["EquitySha256"],"EQ_REGISTRY_QUERY")
    registry=work/"frozen-funding-recovery/verified-prefix-registry.json"
    dest=work/"registry-native.json"
    subprocess.run(["dotnet",str(dll),"--registry-causes",str(work/"original-source.json"),str(work/"source/verified-protection"),
        str(registry),str(work/"queries"),str(dest)],check=True)
    d=read(dest)
    need(d["Study"]==STUDY and d["SourceSha256"]==p["SourceSha256"] and d["RegistrySha256"]==p["RegistrySha256"] and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==d["EquityRestated"]==0 and
        not d["GlobalDrawdownCertified"] and not d["CloudActivated"] and not d["IndependentConfirmation"],"EQ_REGISTRY_RESULT_SCOPE")
    need(len(d["Reports"])==12 and all(sum(x["Requested"] for x in d["Reports"] if x["Mode"]==m)==17830 for m in p["Modes"]),"EQ_REGISTRY_RESULT_ROSTER")
    OUT.mkdir(parents=True,exist_ok=True)
    m=seal_files([(Path(str(dest)+".private"),Path("held-valuation-witnesses.json"))],OUT/"protected",
        (work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,base.original.SOURCE,protocol_sha=base.original.PROTOCOL)
    d.update(Binding=b,ProtectedValuationWitnessSha256=m["Files"][0]["Sha256"])
    write(OUT/"summary.json",d)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work,v.dll)
