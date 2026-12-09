"""New guarded and causal-expert books from exact V3 frozen forecasts, no original replay."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from . import owner_executable_action_compatible_maturity as original
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/v3-causal-expert-20261209.json")
OUT=Path("evidence/v3-causal-expert")
def check():
    p=read(REG);original.check()
    need(p=={"Study":"OWNER_V3_CAUSAL_EXPERT_ACTIVE_PROTECTION_1","OriginalRun":48258241982,"OriginalArtifact":16263578923,"OriginalZipSha256":"954d43d335a4c5e50ba4ab756c73d7761933d7858fdec6742072621cf88a85ec","OriginalSummaryBlob":"9c417a4cf806b8308816820332136acda009425a","OriginalRevision":"aeb389c3ec02444eb4b264fb65492d91efebe058","MinimumRows":24,"MinimumDays":5,"MaximumRows":168,"OriginalPoliciesReplayed":0,"OriginalPredictorsRefitted":0,"OriginalLabelsRegenerated":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"IndependentConfirmation":False},"V3_CAUSAL_EXPERT_REGISTRATION")
    return p
def prepare(work):
    p=check();original.prepare(work)
    frozen=work/"v3-original";verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalZipSha256"],frozen)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=frozen,stdout=subprocess.DEVNULL,check=True)
    raw=(frozen/"summary.json").read_bytes()
    need(hashlib.sha1(b"blob "+str(len(raw)).encode()+bytes([0])+raw).hexdigest()==p["OriginalSummaryBlob"] and
        (frozen/"revision.txt").read_text().strip()==p["OriginalRevision"],"V3_ORIGINAL_GIT_IDENTITY")
    src=read(work/"action-manifest.json");prior=read(frozen/"summary.json")
    need({x["Label"]:x["SourceSha256"] for x in src["Sources"]}=={x["Source"]:x["SourceSha256"] for x in prior["Sources"]},"V3_SOURCE_PARITY")
    write(work/"v3-manifest.json",dict(Sources=src["Sources"],FrozenDirectory=str(frozen.resolve()),Study=p["Study"]))
def evaluate(work):
    p=check();need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"V3_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--v3-causal-expert",str(work/"v3-manifest.json"),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["ManifestSha256"]==sha(work/"v3-manifest.json") and len(s["Sources"])==2 and
        s["OriginalPoliciesReplayed"]==s["OriginalPredictorsRefitted"]==s["OriginalLabelsRegenerated"]==s["Orders"]==s["SourceBrokerRequests"]==0 and
        not s["CloudActivated"] and not s["IndependentConfirmation"],"V3_CAUSAL_EXPERT_RESULT")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
