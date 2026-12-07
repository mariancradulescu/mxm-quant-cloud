"""Registered independent remaining-action labels from existing encrypted source custody."""
import argparse, os, subprocess
from pathlib import Path
from . import owner_executable_action_native_maturity as previous
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/native-remaining-action-labels-20261208.json")
OUT=Path("evidence/native-remaining-action-labels")
FROZEN="c567ee491a321b7c730650254f45aecb0aa03f82"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1" and p["FrozenCommit"]==FROZEN and
         p["Costs"]==[0,2] and p["DiagnosticHorizonsHours"]==[1,2] and
         p["OriginalPoliciesReplayed"]==p["OriginalPredictorsRefitted"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
         not p["CloudActivated"] and not p["IndependentConfirmation"],"REMAINING_LABEL_SCOPE")
    return p
def prepare(work):
    check();previous.prepare(work)
    prior=read(work/"action-manifest.json")
    frozen=work/"frozen-remaining";frozen.mkdir()
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",FROZEN],check=True)
    archive=work/"remaining.tar"
    with archive.open("wb") as stream:
        subprocess.run(["git","archive",FROZEN,"evidence/native-execution-utility"],stdout=stream,check=True)
    subprocess.run(["tar","-xf",str(archive),"-C",str(frozen)],check=True);archive.unlink()
    root=frozen/"evidence/native-execution-utility"
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=root,stdout=subprocess.DEVNULL,check=True)
    old=read(root/"provenance.json")
    need({s["Label"]:s["SourceSha256"] for s in old["Sources"]}==
         {s["Label"]:s["SourceSha256"] for s in prior["Sources"]},"REMAINING_LABEL_IDENTICAL_SOURCE")
    write(work/"remaining-manifest.json",dict(Sources=prior["Sources"],FrozenDirectory=str(root.resolve()),
        Study="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1"))
    write(work/"remaining-provenance.json",dict(Sources=prior["Sources"],FrozenCommit=FROZEN,
        FrozenManifestSha256=sha(root/"SHA256SUMS"),OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
def evaluate(work):
    check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"REMAINING_LABEL_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"remaining-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--remaining-action-source-labels",str(work/"remaining-manifest.json"),str(OUT)],check=True)
    p=read(OUT/"summary.json")
    need(p["Study"]=="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1" and p["ManifestSha256"]==sha(work/"remaining-manifest.json") and
        len(p["Books"])==24 and p["OriginalPoliciesReplayed"]==p["OriginalPredictorsRefitted"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and not p["IndependentConfirmation"],"REMAINING_LABEL_RESULT")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","prepare","evaluate"]);p.add_argument("--work",type=Path);a=p.parse_args()
    if a.stage=="check":check()
    elif a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work)
