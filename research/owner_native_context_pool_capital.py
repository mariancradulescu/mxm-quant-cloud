"""New expanding context model, conserved inputs and old books; no original replay."""
import argparse, os, subprocess
from pathlib import Path
from . import owner_native_geometry_pool_capital as geometry
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
from .verified_research_cache import sha
REG=Path("ops/native-context-pool-capital-20261211.json")
OUT=Path("evidence/native-context-pool-capital")
STUDY="OWNER_NATIVE_CONTEXT_POOL_CAPITAL_1"
POLICIES=["CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK"]
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["GeometryArtifact"]==dict(Run=48733954936,Id=16496308960,Sha256="dd8a182e64aa786462a7c08cc7cf18c0418615235ed5b185d4242b4eebf58218",ManifestSha256="7d059c5399adda1960666de8136bde37e8ad24dac736601d227126f8b2560e8c") and
        p["Sources"]==["CURRENT_EXPOSED","EARLIER_13W_EXPOSED"] and p["Identities"]==[16203,22807] and p["Policies"]==POLICIES and p["CapitalPerAlternativeEur"]==300 and p["Costs"]==[0,2] and
        p["OriginalPoliciesReplayed"]==p["OriginalLabelsRegenerated"]==p["OriginalPredictorsRefitted"]==p["Orders"]==p["SourceBrokerRequests"]==0 and not p["CloudActivated"] and not p["IndependentConfirmation"],"CONTEXT_REGISTRATION")
    return p
def geometry_receipt(work,p):
    d=p["GeometryArtifact"];folder=work/"geometry-comparison"
    verified_download(d["Id"],d["Run"],d["Sha256"],folder)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=folder,stdout=subprocess.DEVNULL,check=True)
    s=read(folder/"summary.json")
    need(s["Study"]==geometry.STUDY and s["ManifestSha256"]==d["ManifestSha256"] and [x["Source"] for x in s["Sources"]]==p["Sources"] and
        [x["DistinctIdentities"] for x in s["Sources"]]==p["Identities"] and s["Orders"]==s["SourceBrokerRequests"]==0 and not s["CloudActivated"],"CONTEXT_GEOMETRY_RECEIPT")
    return folder
def prepare(work):
    p=check();geometry.prepare(work)
    folder=geometry_receipt(work,p);m=read(work/"geometry-manifest.json")
    m["Study"]=STUDY;m["GeometryComparisonDirectory"]=str(folder.resolve());write(work/"context-manifest.json",m)
    write(work/"context-receipt.json",dict(ManifestSha256=sha(work/"context-manifest.json"),GeometrySummarySha256=sha(folder/"summary.json"),
        PriorReadbackReceiptSha256=sha(work/"geometry-readback.json"),RegistrationSha256=sha(REG),Artifact=p["GeometryArtifact"]))
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"CONTEXT_CREDENTIAL_FREE")
    r=read(work/"context-receipt.json");need(r["ManifestSha256"]==sha(work/"context-manifest.json") and r["RegistrationSha256"]==sha(REG) and r["Artifact"]==p["GeometryArtifact"],"CONTEXT_BOUND_RECEIPT")
    OUT.mkdir(parents=True,exist_ok=False)
    for name,file in (("registration.json",REG),("readback-receipt.json",work/"context-receipt.json"),("source-provenance.json",work/"action-provenance.json")):
        (OUT/name).write_bytes(file.read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--pooled-action-capital",str(work/"context-manifest.json"),str(OUT)],check=True)
    s=read(OUT/"summary.json");need(s["Study"]==STUDY and s["ManifestSha256"]==r["ManifestSha256"] and s["ContextTransfer"] and
        [x["Source"] for x in s["Sources"]]==p["Sources"] and [x["DistinctIdentities"] for x in s["Sources"]]==p["Identities"] and
        all(x["SameSupportExpandingContextArms"] and x["ContextArmsUseCurrentLiquidationAndActiveHeldProtection"] for x in s["Sources"]) and
        s["OriginalPoliciesReplayed"]==s["OriginalLabelsRegenerated"]==s["OriginalPredictorsRefitted"]==s["Orders"]==s["SourceBrokerRequests"]==0 and
        not s["CloudActivated"] and not s["IndependentConfirmation"] and not s["ContinuousDrawdownCertified"],"CONTEXT_RESULT_SCOPE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
