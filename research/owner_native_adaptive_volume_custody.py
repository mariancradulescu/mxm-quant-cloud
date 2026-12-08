"""Recover the exact completed adaptive-domain artifact; never run the study.
Durable original ZIP in bounded byte-identical parts; compact summaries first.
No broker credentials, source collection, economic replay, or activation.
"""
import argparse, hashlib, json, os, re, subprocess, time, zipfile
from pathlib import Path, PurePosixPath
from .bounded_evidence_custody import need, git, sha, canonical, validate_zip, branch_head, remote_blob, stage, publish
REPO="mariancradulescu/mxm-quant-cloud"
RUN=48015758747
ARTIFACT=16152325331
REV="97c6900a2a2d806caa5d0af6091cbbc3744a5c66"
SIZE=1355250239
DIGEST="2e7d42a97f103adae94eb220c91f944a7579fb1474a4ec3ac92063d792038f8c"
STUDY="OWNER_NATIVE_ADAPTIVE_VOLUME_DOMAIN_1"
BRANCH="evidence/native-adaptive-volume-domain-48015758747"
ROOT="evidence/native-adaptive-volume-domain"
PART=64*1024**2
def api(path):
    return json.loads(subprocess.check_output(["gh","api","repos/"+REPO+path]))
def hashes(data):
    result={}
    for line in data.decode("utf-8").splitlines():
        m=re.fullmatch(r"([0-9a-f]{64}) [ *]\./([A-Za-z0-9_./-]+)",line)
        need(m and m[2] not in result,"INVALID_MANIFEST")
        p=PurePosixPath(m[2])
        need(not p.is_absolute() and ".." not in p.parts,"INVALID_PATH")
        result[m[2]]=m[1]
    return result
def check():
    import io
    d=b"abc"
    h=hashlib.sha256(d).hexdigest()
    need(hashes((h+"  ./summary.json\n").encode())=={"summary.json":h},"MANIFEST_TEST")
    try:
        hashes((h+"  ./../bad\n").encode())
    except RuntimeError:
        pass
    else:
        raise RuntimeError("TRAVERSAL_TEST")
    f=io.BytesIO()
    with zipfile.ZipFile(f,"w") as z:z.writestr("summary.json",d)
    with zipfile.ZipFile(f) as z:need(set(validate_zip(z))=={"summary.json"} and z.read("summary.json")==d,"ZIP_TEST")
def recover(work):
    check()
    need(os.environ["GITHUB_REPOSITORY"]==REPO,"REPO_SCOPE")
    need(not any(k in os.environ for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"NO_BROKER_CREDENTIALS")
    work.mkdir(parents=True,exist_ok=True)
    t=time.monotonic()
    run=api("/actions/runs/"+str(RUN))
    need(run["head_sha"]==REV and run["conclusion"]=="success" and run["event"]=="push","RUN_IDENTITY")
    meta=api("/actions/artifacts/"+str(ARTIFACT))
    need(meta["workflow_run"]["id"]==RUN and meta["name"]=="native-adaptive-volume-domain" and meta["size_in_bytes"]==SIZE and meta["digest"]=="sha256:"+DIGEST and not meta["expired"],"ARTIFACT_IDENTITY")
    dest=work/"original.zip"
    with dest.open("wb") as out:subprocess.run(["gh","api","repos/"+REPO+"/actions/artifacts/"+str(ARTIFACT)+"/zip"],stdout=out,check=True)
    need(dest.stat().st_size==SIZE and sha(dest)==DIGEST,"ZIP_IDENTITY")
    print("CUSTODY_ARCHIVE_VERIFIED",SIZE,round(time.monotonic()-t,3),flush=True)
    base=git("rev-parse","HEAD")
    need(not branch_head(BRANCH),"EXISTING_BRANCH_REQUIRES_RESUME_REVIEW")
    git("config","user.name","github-actions[bot]")
    git("config","user.email","41898282+github-actions[bot]@users.noreply.github.com")
    git("switch","-c",BRANCH)
    batches=[]; records=[]
    def save(name,data):
        r=stage(ROOT+"/"+name,data);records.append(r);return r
    with zipfile.ZipFile(dest) as z:
        infos=validate_zip(z)
        need(len(infos)==5995,"MEMBER_COUNT")
        required={"summary.json","registration.json","revision.txt","SHA256SUMS","source-provenance.json"}
        need(required<=set(infos),"COMPACT_REQUIRED")
        manifest=z.read("SHA256SUMS")
        listed=hashes(manifest)
        need(set(listed)==set(infos)-{"SHA256SUMS"},"MANIFEST_ROSTER")
        need(z.read("revision.txt").decode().strip()==REV,"REVISION")
        summary=json.loads(z.read("summary.json"))
        need(summary["Study"]==STUDY and summary["OriginalPoliciesReplayed"]==summary["OriginalPredictorsRefitted"]==summary["Orders"]==summary["SourceBrokerRequests"]==0 and not summary["CloudActivated"],"RESULT_SCOPE")
        registration=json.loads(z.read("registration.json"))
        need(registration["Study"]==STUDY and registration["Orders"]==registration["SourceBrokerRequests"]==0 and not registration["CloudActivated"],"REGISTRATION_SCOPE")
        compact=sorted(n for n in infos if n in required or n.endswith("/summary.json") or PurePosixPath(n).name.startswith("policy-complete-"))
        rec=[]
        for n in compact:
            need(infos[n].file_size<=32*1024**2,"COMPACT_SIZE")
            data=z.read(n)
            need(n=="SHA256SUMS" or hashlib.sha256(data).hexdigest()==listed[n],"COMPACT_HASH")
            rec.append(save(n,data))
        batches.append(publish(BRANCH,rec,base,"Conserve compact verified original adaptive volume results"))
        print("CUSTODY_COMPACT_READY",BRANCH,git("rev-parse","HEAD"),len(rec),flush=True)
        started=time.monotonic()
        stats={}
        for n,i in infos.items():
            h=hashlib.sha256()
            with z.open(i) as f:
                for chunk in iter(lambda:f.read(1024*1024),b""):h.update(chunk)
            need(n=="SHA256SUMS" or h.hexdigest()==listed[n],"MEMBER_SHA "+n)
            leaf=PurePosixPath(n).name
            family=leaf.split("-")[0] if "-" in leaf else leaf
            row=stats.setdefault(family,{"Files":0,"UncompressedBytes":0,"CompressedBytes":0})
            row["Files"]+=1;row["UncompressedBytes"]+=i.file_size;row["CompressedBytes"]+=i.compress_size
        seconds=time.monotonic()-started
        print("CUSTODY_ALL_MEMBER_CRC_SHA_VERIFIED",len(infos),round(seconds,3),flush=True)
    # Exact original archive, never recompressed or truncated; retain byte order.
    parts=[];pending=[]
    with dest.open("rb") as f:
        for i in range((SIZE+PART-1)//PART):
            data=f.read(PART)
            need(bool(data),"EMPTY_PART")
            name="original-zip-parts/part-%04d.bin"%i
            r=save(name,data);parts.append(r);pending.append(r)
            if len(pending)==4 or i==(SIZE+PART-1)//PART-1:
                batches.append(publish(BRANCH,pending,base,"Conserve exact original ZIP part batch"))
                pending=[]
        need(not f.read(1) and sum(r["Bytes"] for r in parts)==SIZE,"PART_LENGTH")
    receipt={"SourceRun":RUN,"OriginalArtifact":ARTIFACT,"SourceRevision":REV,"OriginalZipBytes":SIZE,"OriginalZipSha256":DIGEST,"OriginalMembers":len(infos),"AllMemberCrcVerified":True,"AllMemberSha256Verified":True,"AllPartRemoteSha256Verified":True,"PartOrder":parts,"CompactFiles":[r for r in records if r not in parts],"Batches":batches,"MemberStorageFamilies":stats,"MemberVerificationSeconds":seconds,"OriginalPoliciesReplayed":0,"Orders":0,"CloudActivated":False}
    rec=save("custody-receipt.json",canonical(receipt))
    final=publish(BRANCH,[rec],base,"Conserve complete original ZIP custody receipt")
    (work/"receipt.json").write_bytes(canonical(dict(receipt,Final=final,Branch=BRANCH)))
    print("CUSTODY_COMPLETE",BRANCH,final["Commit"],flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("stage",choices=["check","recover"])
    p.add_argument("--work",type=Path)
    a=p.parse_args()
    if a.stage=="check":check()
    else:recover(a.work)
