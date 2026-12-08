"""New joint allocation policies from immutable score evidence, not original study rerun."""
import argparse, hashlib, json, os, subprocess, zipfile
from pathlib import Path, PurePosixPath
from . import owner_executable_action_native_maturity as source
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
from .bounded_evidence_custody import validate_zip, sha
REG=Path("ops/native-combined-frozen-capital-20261208.json")
OUT=Path("evidence/native-adaptive-combined-frozen")
REPO="mariancradulescu/mxm-quant-cloud"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_ADAPTIVE_COMBINED_FROZEN_1" and p["OriginalRun"]==48015758747 and p["OriginalArtifact"]==16152325331 and p["OriginalRevision"]=="97c6900a2a2d806caa5d0af6091cbbc3744a5c66" and p["OriginalZipSha256"]=="2e7d42a97f103adae94eb220c91f944a7579fb1474a4ec3ac92063d792038f8c" and p["OriginalMemberCount"]==5995 and p["SearchWidth"]>0 and p["CapitalPerAlternativeEur"]==300 and p["Costs"]==[0,2] and p["OriginalPoliciesReplayed"]==p["OriginalPredictorsRefitted"]==p["OriginalLabelsRegenerated"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],"COMBINED_REGISTRATION")
    return p
def prepare(work,keep_archive=False):
    p=check();work.mkdir(parents=True,exist_ok=True)
    need(os.environ["GITHUB_REPOSITORY"]==REPO,"COMBINED_REPO")
    def api(path):return json.loads(subprocess.check_output(["gh","api","repos/"+REPO+path]))
    run=api("/actions/runs/"+str(p["OriginalRun"]))
    need(run["head_sha"]==p["OriginalRevision"] and run["conclusion"]=="success","COMBINED_ORIGINAL_RUN")
    art=api("/actions/artifacts/"+str(p["OriginalArtifact"]))
    need(art["workflow_run"]["id"]==p["OriginalRun"] and art["size_in_bytes"]==p["OriginalZipBytes"] and art["digest"]=="sha256:"+p["OriginalZipSha256"] and not art["expired"],"COMBINED_ARTIFACT")
    archive=work/"original-adaptive.zip"
    with archive.open("wb") as f:subprocess.run(["gh","api","repos/"+REPO+"/actions/artifacts/"+str(p["OriginalArtifact"])+"/zip"],stdout=f,check=True)
    need(archive.stat().st_size==p["OriginalZipBytes"] and sha(archive)==p["OriginalZipSha256"],"COMBINED_ZIP")
    frozen=work/"frozen-adaptive";frozen.mkdir()
    with zipfile.ZipFile(archive) as z:
        infos=validate_zip(z);need(len(infos)==p["OriginalMemberCount"],"COMBINED_ZIP_ROSTER")
        need(z.read("revision.txt").decode().strip()==p["OriginalRevision"],"COMBINED_REVISION")
        listed={}
        for line in z.read("SHA256SUMS").decode().splitlines():
            h,n=line.split(None,1);n=n.lstrip("*").removeprefix("./")
            need(n not in listed and len(h)==64,"COMBINED_HASH_ROSTER")
            listed[n]=h
        need(set(listed)==set(infos)-{"SHA256SUMS"},"COMBINED_HASH_COMPLETE_ROSTER")
        selected=[n for n in infos if n=="summary.json" or
            (PurePosixPath(n).name.startswith(("scores-","stop-witnesses-")) and n.endswith(".json"))]
        for n in selected:
            out=frozen/n;out.parent.mkdir(parents=True,exist_ok=True)
            data=z.read(n)
            need(hashlib.sha256(data).hexdigest()==listed[n],"COMBINED_MEMBER_SHA "+n)
            out.write_bytes(data)
        print("COMBINED_ORIGINAL_SCORE_AND_STOP_SHARDS_VERIFIED",len(selected),flush=True)
    if not keep_archive:archive.unlink()
    source_work=work/"source-private"
    need(not source_work.exists(),"COMBINED_SOURCE_DIRECTORY_NOT_FRESH")
    source.prepare(source_work)
    manifest=read(source_work/"action-manifest.json")
    write(work/"combined-manifest.json",dict(Sources=manifest["Sources"],FrozenDirectory=str(frozen.resolve()),Study=p["Study"],SearchWidth=p["SearchWidth"]))
    write(work/"combined-provenance.json",dict(OriginalRun=p["OriginalRun"],OriginalArtifact=p["OriginalArtifact"],OriginalZipSha256=p["OriginalZipSha256"],OriginalMemberCount=p["OriginalMemberCount"],ExtractedVerifiedMembers=len(selected),SourceProvenance=read(source_work/"action-provenance.json"),OriginalPoliciesReplayed=0,OriginalLabelsRegenerated=0))
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"COMBINED_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"source-provenance.json").write_bytes((work/"combined-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--adaptive-combined-frozen",str(work/"combined-manifest.json"),str(OUT)],check=True)
    r=read(OUT/"summary.json")
    need(r["Study"]==p["Study"] and all(s["FrozenSelectionRosterMatched"] and s["FrozenEstimatesReused"] for s in r["Sources"]) and r["OriginalPoliciesReplayed"]==r["OriginalLabelsRegenerated"]==r["OriginalPredictorsRefitted"]==r["SourceBrokerRequests"]==r["Orders"]==0 and not r["CloudActivated"],"COMBINED_RESULT_SCOPE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:(prepare if v.stage=="prepare" else evaluate)(v.work)
