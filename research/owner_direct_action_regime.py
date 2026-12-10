"""New direct monetary information test on preserved authentic conditional targets."""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
REG=Path("ops/direct-action-regime-20261211.json")
OUT=Path("evidence/direct-action-regime")
HOST=Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_DIRECT_EXECUTABLE_ACTION_GEOMETRY_REGIME_1" and
         p["OriginalRun"]==48258241982 and p["OriginalArtifact"]==16263578923 and
         p["OriginalZipSha256"]=="954d43d335a4c5e50ba4ab756c73d7761933d7858fdec6742072621cf88a85ec" and
         p["OriginalRevision"]=="aeb389c3ec02444eb4b264fb65492d91efebe058" and
         p["Sources"]==["CURRENT_EXPOSED","EARLIER_13W_EXPOSED"] and p["Cost"]==2 and
         p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["OriginalPoliciesReplayed"]==
         p["OriginalPredictorsRefitted"]==p["OriginalLabelsRegenerated"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
         not p["CloudActivated"] and not p["PortfolioEvaluated"] and not p["IndependentConfirmation"],"DIRECT_REGISTRATION")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    root=work/"original"
    verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalZipSha256"],root)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=root,stdout=subprocess.DEVNULL,check=True)
    need((root/"revision.txt").read_text().strip()==p["OriginalRevision"],"DIRECT_ORIGINAL_REVISION")
    write(work/"receipt.json",dict(OriginalArtifact=p["OriginalArtifact"],OriginalRun=p["OriginalRun"],
        OriginalZipSha256=p["OriginalZipSha256"],SummarySha256=sha(root/"summary.json"),RegistrationSha256=sha(REG)))
def evaluate(work):
    p=check();root=work/"original";receipt=read(work/"receipt.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"DIRECT_CREDENTIAL_FREE")
    need(receipt["SummarySha256"]==sha(root/"summary.json") and receipt["RegistrationSha256"]==sha(REG),"DIRECT_BOUND_RECEIPT")
    OUT.mkdir(parents=True,exist_ok=False)
    subprocess.run(["dotnet",str(HOST),"--direct-action-regime",str(root),str(OUT/"summary.json")],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==p["Study"] and [x["Source"] for x in s["Reports"]]==p["Sources"] and
        s["OriginalPoliciesReplayed"]==s["OriginalPredictorsRefitted"]==s["OriginalLabelsRegenerated"]==
        s["SourceBrokerRequests"]==s["Orders"]==0 and not s["PortfolioEvaluated"] and not s["CloudActivated"] and
        not s["IndependentConfirmation"],"DIRECT_RESULT_SCOPE")
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"receipt.json").write_bytes((work/"receipt.json").read_bytes())
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
