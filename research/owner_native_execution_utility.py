"""Native risk/utility intervention on conserved official sources and V2 forecasts."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_executable_action_native_maturity as previous
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/native-execution-utility-20261207.json")
OUT=Path("evidence/native-execution-utility")
FROZEN="57dd8ca7f1be35a3801573f6fbb0428b465e495d"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_EXECUTION_UTILITY_1" and p["FrozenCommit"]==FROZEN and
        p["Models"]==["ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"] and p["Policies"]==["RISK","UTILITY_RISK"] and
        p["Costs"]==[0,2] and p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["MaximumFeedbackOrigins"]==168 and
        p["OriginalMonetaryPredictorsRefitted"]==p["OriginalPoliciesReplayed"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        p["AllPeriodsPreviouslyExposed"] and not p["IndependentConfirmation"] and not p["CloudActivated"],"CONTROL_SCOPE")
    return p
def prepare(work):
    check();previous.prepare(work)
    manifest=read(work/"action-manifest.json")
    frozen=work/"frozen-v2";frozen.mkdir()
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",FROZEN],check=True)
    archive=work/"frozen.tar"
    with archive.open("wb") as stream:subprocess.run(["git","archive",FROZEN,"evidence/executable-action-native-maturity"],stdout=stream,check=True)
    subprocess.run(["tar","-xf",str(archive),"-C",str(frozen)],check=True);archive.unlink()
    root=frozen/"evidence/executable-action-native-maturity"
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=root,stdout=subprocess.DEVNULL,check=True)
    need(read(root/"summary.json")["Study"]=="OWNER_EXECUTABLE_ACTION_NATIVE_MATURITY_2","CONTROL_FROZEN_STUDY")
    partial=None
    recovery=Path("ops/native-execution-stop-intent-recovery-20261207.json")
    if recovery.exists():
        r=read(recovery)
        need(r["PriorPartialCommit"]=="21786479c9b6f47a19b0252c0fae2d6a6dfc8f46" and r["OriginalPoliciesReplayed"]==0 and
             r["PriorCompletedPolicies"]==0 and not r["ChangesEconomicProtocol"],"CONTROL_RECOVERY_SCOPE")
        subprocess.run(["git","fetch","--no-tags","--depth=1","origin",r["PriorPartialCommit"]],check=True)
        recovered=work/"prior-native-partial";recovered.mkdir()
        archive=work/"partial.tar"
        with archive.open("wb") as stream:subprocess.run(["git","archive",r["PriorPartialCommit"],"evidence/native-execution-utility"],stdout=stream,check=True)
        subprocess.run(["tar","-xf",str(archive),"-C",str(recovered)],check=True);archive.unlink()
        partial=recovered/"evidence/native-execution-utility"
        subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=partial,stdout=subprocess.DEVNULL,check=True)
        need((partial/"registration.json").read_bytes()==REG.read_bytes(),"CONTROL_RECOVERY_PROTOCOL_IDENTICAL")
        old_sources=read(partial/"provenance.json")["Sources"]
        need({s["Label"]:s["SourceSha256"] for s in old_sources}==
             {s["Label"]:s["SourceSha256"] for s in manifest["Sources"]},"CONTROL_RECOVERY_SOURCE_IDENTICAL")
        need(not list(partial.rglob("book-*.json")) and not list(partial.rglob("policy-complete-*.json")),
             "CONTROL_RECOVERY_COMPLETED_POLICIES_MUST_NOT_REPLAY")
    write(work/"control-manifest.json",dict(Sources=manifest["Sources"],FrozenDirectory=str(root.resolve()),
        Study="OWNER_NATIVE_EXECUTION_UTILITY_1",PriorPartialDirectory=None if partial is None else str(partial.resolve())))
    write(work/"control-provenance.json",dict(Sources=manifest["Sources"],OriginalSource=read(work/"action-provenance.json"),
        FrozenCommit=FROZEN,FrozenManifestSha256=sha(root/"SHA256SUMS"),PriorPartialCommit=None if partial is None else "21786479c9b6f47a19b0252c0fae2d6a6dfc8f46",OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
def evaluate(work):
    check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"CONTROL_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"control-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--native-execution-utility-study",str(work/"control-manifest.json"),str(OUT/"summary.json")],check=True)
    p=read(OUT/"summary.json")
    need(p["Study"]=="OWNER_NATIVE_EXECUTION_UTILITY_1" and p["ManifestSha256"]==sha(work/"control-manifest.json") and
        p["OriginalPoliciesReplayed"]==p["OriginalMonetaryPredictorsRefitted"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and not p["IndependentConfirmation"],"CONTROL_RESULT")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","prepare","evaluate"]);p.add_argument("--work",type=Path);a=p.parse_args()
    if a.stage=="check":check()
    elif a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work)
