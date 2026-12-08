"""Generate genuinely new conditional held-action labels for actual adaptive-volume fills.
Reuse the existing native label engine, exact PR906 books and original source
custody. Never replay a policy or treat legal volume as funded REDUCE profit.
"""
import argparse,os,subprocess
from pathlib import Path
from . import owner_executable_action_native_maturity as source
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
STUDY="OWNER_NATIVE_ADAPTIVE_FUNDED_REMAINING_LABELS_1"
RUN=48059905589
ART=16168022150
DIGEST="6707be8f1f7cb28502c16bebe29b9984c33494ac0c376c378c0f8c15730f1120"
REV="1b15c61045d54656821fd8f8b1a9bf2f61329d9d"
POLICY="ADAPTIVE_DOMAIN_VOLUME_REGIME_COMPONENT_UTILITY_RISK"
REG=Path("ops/native-adaptive-funded-remaining-labels-20261208.json")
OUT=Path("evidence/native-adaptive-funded-remaining-labels")
EXPECTED={("CURRENT_EXPOSED",0):676,("CURRENT_EXPOSED",2):191,("EARLIER_13W_EXPOSED",0):412,("EARLIER_13W_EXPOSED",2):51}
def check():
    p=read(REG)
    need(p==dict(Study=STUDY,OriginalRun=RUN,OriginalArtifact=ART,OriginalRevision=REV,OriginalZipSha256=DIGEST,
        Policy=POLICY,Costs=[0,2],DiagnosticHorizonsHours=[1,2],OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,
        Orders=0,SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False),"ADAPTIVE_REMAINING_SCOPE")
    return p
def prepare(work):
    check();work.mkdir(parents=True,exist_ok=False)
    frozen=work/"regime";verified_download(ART,RUN,DIGEST,frozen)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=frozen,stdout=subprocess.DEVNULL,check=True)
    need((frozen/"revision.txt").read_text().strip()==REV,"REGIME_REVISION")
    d=read(frozen/"summary.json")
    need(d["Study"]=="OWNER_NATIVE_REGIME_COMPONENT_CALIBRATION_1" and d["OriginalPoliciesReplayed"]==d["OriginalPredictorsRefitted"]==d["Orders"]==d["SourceBrokerRequests"]==0 and not d["CloudActivated"],"REGIME_SCOPE")
    counts={}
    for s in d["Sources"]:
        for b in s["Books"]["Policies"]:
            if b["Policy"]!=POLICY:continue
            k=(s["Source"],b["Cost"]);need(k not in counts,"BOOK_DUPLICATE")
            book=read(frozen/s["Source"]/b["DetailsFile"])
            need(book["Policy"]==POLICY and book["Cost"]==b["Cost"],"BOOK_IDENTITY")
            counts[k]=sum(x["Kind"]=="OPEN_FILL" for x in book["Fills"])
    need(counts==EXPECTED,"ADAPTIVE_BOOK_FUNDED_ROSTER")
    src=work/"source-private";source.prepare(src)
    p=read(src/"action-manifest.json")
    need({x["Label"]:x["SourceSha256"] for x in p["Sources"]}=={x["Source"]:x["SourceSha256"] for x in d["Sources"]},"ADAPTIVE_ORIGINAL_SOURCE_IDENTITY")
    write(work/"remaining-manifest.json",dict(Study=STUDY,FrozenDirectory=str(frozen.resolve()),FrozenRevision=REV,Sources=p["Sources"]))
    write(work/"remaining-provenance.json",dict(Study=STUDY,OriginalArtifact=ART,OriginalRun=RUN,OriginalRevision=REV,
        OriginalZipSha256=DIGEST,OriginalManifestSha256=sha(frozen/"SHA256SUMS"),Sources=p["Sources"],
        SourceProvenance=read(src/"action-provenance.json"),OriginalPoliciesReplayed=0))
def evaluate(work):
    check();need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"ADAPTIVE_LABEL_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"remaining-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--remaining-action-source-labels",str(work/"remaining-manifest.json"),str(OUT)],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==STUDY and d["ManifestSha256"]==sha(work/"remaining-manifest.json") and
        d["FrozenCommit"]==REV and len(d["Books"])==4 and
        {(b["Source"],b["Cost"]):b["OpenFills"] for b in d["Books"]}==EXPECTED and
        d["OriginalPoliciesReplayed"]==d["OriginalPredictorsRefitted"]==d["Orders"]==d["SourceBrokerRequests"]==0 and
        not d["CloudActivated"] and not d["IndependentConfirmation"],"ADAPTIVE_LABEL_RESULT_SCOPE")
    for b in d["Books"]:
        print("ADAPTIVE_REMAINING_RESULT",b["Source"],b["Cost"],"OPEN_FILLS",b["OpenFills"],"HELD_REVIEWS",b["DistinctReviewStates"],
              "REDUCE_DOMAIN_ROWS",b["ContractReductionVolumeRows"],"FUNDED_LABELS",b["FundedLabels"],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
