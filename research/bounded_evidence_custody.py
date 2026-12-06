"""Bounded append-only Git evidence conservation. No economic replay or secrets.
Original ZIP SHA, CRC on every member, exact manifest parts, compact results first,
measured pack before each push, remote raw-blob readback. Never force-push.
"""
import argparse,hashlib,json,os,re,stat,subprocess,tempfile,time,zipfile
from pathlib import Path,PurePosixPath
REPO="mariancradulescu/mxm-quant-cloud"
LIMIT=512*1024**2
BLOB_LIMIT=90*1024**2
REG=Path("ops/independent-net-component-custody-20261206.json")
def need(ok,msg):
    if not ok:raise RuntimeError(msg)
def cmd(*args,**kw):return subprocess.check_output(args,**kw)
def git(*args,**kw):return cmd("git",*args,**kw).decode().strip()
def sha(path):
    with open(path,"rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def canonical(value):return (json.dumps(value,indent=2,sort_keys=True)+"\n").encode()
def group(items,limit=LIMIT):
    result=[];batch=[];size=0
    for name,n in items:
        need(0<=n<=BLOB_LIMIT,"CUSTODY_BLOB_BOUND "+name)
        if batch and size+n>limit:result.append(batch);batch=[];size=0
        batch.append(name);size+=n
    if batch:result.append(batch)
    return result
def validate_zip(z):
    infos=z.infolist();names=[i.filename for i in infos]
    need(len(names)==len(set(names)),"DUPLICATE_ZIP_MEMBER")
    for i in infos:
        p=PurePosixPath(i.filename)
        need(not p.is_absolute() and ".." not in p.parts and "\\" not in i.filename and not stat.S_ISLNK(i.external_attr>>16),"UNSAFE_ZIP_MEMBER")
    return {i.filename:i for i in infos if not i.is_dir()}
def check():
    p=json.loads(REG.read_text())
    need(p["OriginalRun"]==47651152113 and [x["Artifact"] for x in p["Scenarios"]]==[15988713846,15989326106] and p["Orders"]==0 and not p["CloudActivated"],"CUSTODY_REGISTRATION")
    need(group([("a",BLOB_LIMIT),("b",BLOB_LIMIT)],BLOB_LIMIT)==[["a"],["b"]],"BATCH_BOUNDARY")
    with tempfile.TemporaryFile() as f:
        with zipfile.ZipFile(f,"w") as z:z.writestr("safe/a",b"known")
        with zipfile.ZipFile(f) as z:need(z.read("safe/a")==b"known" and len(validate_zip(z))==1,"ZIP_SELFTEST")
    return p
def pack_bytes(head,parent):
    # No delta or reused compressed objects. This is a conservative measured
    # pack for the exact object frontier, not a reconstruction of old wire bytes.
    p=subprocess.Popen(["git","pack-objects","--revs","--stdout","--window=0","--depth=0","--no-reuse-delta","--no-reuse-object"],stdin=subprocess.PIPE,stdout=subprocess.PIPE)
    p.stdin.write((head+"\n^"+parent+"\n").encode());p.stdin.close()
    n=sum(len(b) for b in iter(lambda:p.stdout.read(1024*1024),b""))
    need(p.wait()==0,"PACK_MEASUREMENT");return n
def branch_head(branch):
    return git("ls-remote","--heads","origin","refs/heads/"+branch).split("\t")[0]
def remote_blob(blob,expected,expected_bytes,path=None,head=None):
    urls=[(f"repos/{REPO}/git/blobs/{blob}","application/vnd.github.raw+json")]
    if path and head:urls.append((f"repos/{REPO}/contents/{path}?ref={head}","application/vnd.github.raw+json"))
    for url,media in urls:
        for attempt in range(3):
            p=subprocess.Popen(["gh","api","-H","Accept: "+media,url],stdout=subprocess.PIPE)
            h=hashlib.sha256();n=0
            for chunk in iter(lambda:p.stdout.read(1024*1024),b""):h.update(chunk);n+=len(chunk)
            code=p.wait()
            if code==0:
                need(n==expected_bytes and h.hexdigest()==expected,"REMOTE_BLOB_INTEGRITY "+blob)
                return
            print("REMOTE_BLOB_TRANSPORT_RETRY",blob,attempt+1,code,flush=True)
            time.sleep(2**attempt)
    raise RuntimeError("REMOTE_BLOB_READBACK "+blob)
def stage(path,data):
    digest=hashlib.sha256(data).hexdigest()
    blob=git("hash-object","-w","--stdin",input=data)
    git("update-index","--add","--cacheinfo","100644,"+blob+","+path)
    return dict(Path=path,Bytes=len(data),Sha256=digest,GitBlob=blob)
def publish(branch,records,base,message):
    parent=git("rev-parse","HEAD")
    git("commit","-m",message)
    head=git("rev-parse","HEAD");n=pack_bytes(head,parent)
    need(n<2**31 and n<LIMIT+64*1024**2,"PACK_BOUND "+str(n))
    need(branch_head(branch) in ("",parent),"REMOTE_BRANCH_ADVANCED")
    git("-c","pack.window=0","-c","pack.depth=0","push","origin",f"{head}:refs/heads/{branch}")
    need(branch_head(branch)==head,"REMOTE_REF_READBACK")
    for rec in records:remote_blob(rec["GitBlob"],rec["Sha256"],rec["Bytes"],rec["Path"],head)
    print("CUSTODY_BATCH_VERIFIED",head,n,len(records),flush=True)
    return dict(Commit=head,Parent=parent,MeasuredPackBytes=n,Files=len(records))
def run(cost,work,resume=False):
    p=check();pin=next(x for x in p["Scenarios"] if x["Cost"]==cost)
    need(os.environ["GITHUB_REPOSITORY"]==REPO,"REPO_SCOPE")
    work.mkdir(parents=True,exist_ok=True)
    dest=work/"original.zip"
    meta=json.loads(cmd("gh","api",f"repos/{REPO}/actions/artifacts/{pin['Artifact']}"))
    need(meta["workflow_run"]["id"]==p["OriginalRun"] and meta["size_in_bytes"]==pin["Bytes"] and meta["digest"]=="sha256:"+pin["Sha256"] and not meta["expired"],"ORIGINAL_METADATA")
    with dest.open("wb") as out:subprocess.run(["gh","api",f"repos/{REPO}/actions/artifacts/{pin['Artifact']}/zip"],stdout=out,check=True)
    need(dest.stat().st_size==pin["Bytes"] and sha(dest)==pin["Sha256"],"ORIGINAL_ZIP_SHA")
    branch=f"evidence/independent-net-component-S{cost}-{p['OriginalRun']}"
    target=f"evidence/independent-net-component-S{cost}"
    compact_prefix="evidence/independent-net-component/"
    protected_prefix="independent-net-component-protected/"
    base=git("rev-parse","HEAD")
    existing=branch_head(branch)
    need(not existing or resume,"EXISTING_BRANCH_REQUIRES_READBACK_NOT_OVERWRITE")
    git("config","user.name","github-actions[bot]");git("config","user.email","41898282+github-actions[bot]@users.noreply.github.com")
    git("switch","-c",branch)
    previous={}
    if existing:
        # Keep the existing branch and append only missing original bytes.
        # Fetch shallow metadata, then update the index without materializing
        # multi-GB evidence in the worktree.
        git("fetch","--depth=50","--filter=blob:none","origin","refs/heads/"+branch)
        need(git("rev-parse","FETCH_HEAD")==existing and branch_head(branch)==existing,"RESUME_FRONTIER")
        git("reset","--soft",existing);git("read-tree",existing)
        for row in git("ls-tree","-r",existing,"--",target).splitlines():
            if not row:continue
            meta,path=row.split("\t",1);mode,kind,blob=meta.split()
            need(mode=="100644" and kind=="blob","RESUME_TREE_TYPE")
            previous[path]=blob
        base="0614fe2ac29835ac1f0a5ad44d4ae33d38a1a91b"
        need(subprocess.run(["git","merge-base","--is-ancestor",base,existing]).returncode==0,"RESUME_BASE")
    all_records=[];batches=[]
    with zipfile.ZipFile(dest) as z:
        infos=validate_zip(z)
        compact=sorted(n for n in infos if n.startswith(compact_prefix))
        protected=sorted(n for n in infos if n.startswith(protected_prefix))
        need(len(compact)+len(protected)==len(infos),"UNREGISTERED_ARCHIVE_MEMBER")
        need(all(compact_prefix+n in infos for n in ("summary.json","component-stage-evidence.json","registered-plan.json","source-receipt.json","SHA256SUMS","revision.txt")),"COMPACT_REQUIRED")
        need(z.read(compact_prefix+"revision.txt").decode().strip()==p["OriginalRevision"],"ORIGINAL_REVISION")
        listed={}
        for line in z.read(compact_prefix+"SHA256SUMS").decode().splitlines():
            digest,name=line.split(None,1);name=name.lstrip("*")
            need(re.fullmatch(r"[a-f0-9]{64}",digest) and "/" not in name and name not in listed,"COMPACT_HASH_FORMAT")
            listed[name]=digest
        need(set(listed)=={n[len(compact_prefix):] for n in compact if not n.endswith("/SHA256SUMS")},"COMPACT_HASH_ROSTER")
        for name,digest in listed.items():need(hashlib.sha256(z.read(compact_prefix+name)).hexdigest()==digest,"COMPACT_ORIGINAL_SHA "+name)
        manifest=json.loads(z.read(protected_prefix+"checkpoint-receipt.json"))
        source=json.loads(z.read(compact_prefix+"source-receipt.json"))
        summary=json.loads(z.read(compact_prefix+"summary.json"))
        need(summary["Study"]==manifest["Study"]==source["Study"]=="MONETARY_INDEPENDENT_NET_COMPONENT_1" and summary["Cost"]==cost and manifest["RunId"]==str(p["OriginalRun"]) and manifest["SourceSha256"]==source["SourceSha256"] and manifest["ProtocolSha256"]==source["ProtocolSha256"] and manifest["Complete"] is True,"PROTECTED_MANIFEST_BINDING")
        parts={part["File"]:part["CipherSha256"] for entry in manifest["Files"] for part in entry["Parts"]}
        need(len(parts)==sum(len(entry["Parts"]) for entry in manifest["Files"]) and set(protected)=={protected_prefix+n for n in [*parts,"manifest.sealed","checkpoint-receipt.json"]},"PROTECTED_PART_ROSTER")
        parts["manifest.sealed"]=manifest["ManifestCipherSha256"]
        def add(names,prefix,dst):
            rec=[]
            for n in names:
                need(infos[n].file_size<=BLOB_LIMIT,"BLOB_TOO_LARGE")
                data=z.read(n) # zipfile verifies CRC for every original member
                leaf=n[len(prefix):]
                if leaf in parts:need(hashlib.sha256(data).hexdigest()==parts[leaf],"ORIGINAL_CIPHERTEXT_SHA")
                path=dst+"/"+leaf
                if path in previous:
                    blob=git("hash-object","--stdin",input=data);digest=hashlib.sha256(data).hexdigest()
                    need(blob==previous.pop(path),"RESUME_ORIGINAL_BLOB_MISMATCH")
                    remote_blob(blob,digest,len(data),path,existing)
                    all_records.append(dict(Path=path,Bytes=len(data),Sha256=digest,GitBlob=blob,PriorFrontier=existing))
                else:rec.append(stage(path,data))
            all_records.extend(rec)
            if rec:batches.append(publish(branch,rec,base,"Conserve verified original evidence batch"))
            (work/"progress.json").write_bytes(canonical(dict(Cost=cost,OriginalArtifact=pin["Artifact"],Branch=branch,VerifiedFiles=all_records,Batches=batches,CurrentHead=git("rev-parse","HEAD"),Complete=False)))
        # Compact results are a durable independent frontier before large bytes.
        for batch in group([(n,infos[n].file_size) for n in compact]):add(batch,compact_prefix,target)
        print("CUSTODY_COMPACT_READY",branch,git("rev-parse","HEAD"),flush=True)
        for batch in group([(n,infos[n].file_size) for n in protected]):add(batch,protected_prefix,target+"/protected")
        need(len(all_records)==len(infos) and not previous,"ALL_ORIGINAL_MEMBERS_CONSERVED")
    # Full object frontier measurement estimates the size of an equivalent
    # single push under explicit Git packing settings. Old runner pack is lost.
    full=pack_bytes(git("rev-parse","HEAD"),base)
    receipt=dict(OriginalRun=p["OriginalRun"],OriginalArtifact=pin["Artifact"],OriginalZipSha256=pin["Sha256"],OriginalZipBytes=pin["Bytes"],Cost=cost,Files=all_records,Batches=batches,EquivalentWholeFrontierPackBytes=full,OriginalFailedWirePackKnown=False,AllMemberCrcVerified=True,AllRemoteBlobSha256Verified=True,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False)
    rec=stage(target+"/bounded-custody-receipt.json",canonical(receipt))
    final=publish(branch,[rec],base,"Conserve complete verified custody receipt")
    (work/"receipt.json").write_bytes(canonical(dict(receipt,Final=final,Branch=branch)))
    dest.unlink()
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","recover"]);a.add_argument("--cost",type=int,choices=[0,2]);a.add_argument("--work",type=Path);a.add_argument("--resume",action="store_true");v=a.parse_args()
    if v.stage=="check":check()
    else:run(v.cost,v.work,v.resume)
