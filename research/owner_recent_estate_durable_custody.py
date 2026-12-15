"""Exact retention-independent research custody for existing estate archives.
No market requests, no decryption, no original economic policy execution.
"""
import argparse,hashlib,json,os,re,zipfile
from pathlib import Path
from . import owner_terminal_ciphertext_custody as custody
from . import owner_canonical_durable_custody as prior
from . import owner_authentic_estate_overlay_benchmark as parent
from . import owner_estate_incremental_context as overlay
REG=Path("ops/recent-estate-durable-custody-20261215.json")
OUT=Path("evidence/recent-estate-durable-custody")
TAG="research-custody-recent-common-estate-20261215"
TITLE="Encrypted recent common estate research custody; unpublished"
BODY="MXM_RECENT_ESTATE_CIPHERTEXT_CUSTODY_1\nExisting authenticated estate base, overlay and their original public proof archives. Unpublished research only; no .algo, keys, plaintext sources or runtime dependency."
STUDY="OWNER_RECENT_ESTATE_DURABLE_CUSTODY_1"
need=custody.need
MANIFEST_NAME="estate-custody-manifest.json"
INCREMENT=False
GAP_TAIL=False

def configure_increment():
    global REG,OUT,STUDY,MANIFEST_NAME,INCREMENT
    REG=Path("ops/recent-estate-delta-durable-custody-20261215.json")
    OUT=Path("evidence/recent-estate-delta-durable-custody")
    STUDY="OWNER_RECENT_ESTATE_DELTA_DURABLE_CUSTODY_1"
    MANIFEST_NAME="estate-custody-manifest-recent-49521113373.json"
    INCREMENT=True


def configure_gap_tail():
    global REG,OUT,STUDY,MANIFEST_NAME,GAP_TAIL
    REG=Path("ops/recent-estate-gap-tail-durable-custody-20261215.json");OUT=Path("evidence/recent-estate-gap-tail-durable-custody")
    STUDY="OWNER_RECENT_ESTATE_GAP_TAIL_DURABLE_CUSTODY_2"
    MANIFEST_NAME="estate-custody-manifest-recent-49550488889.json"
    GAP_TAIL=True

def check():
    p=json.loads(REG.read_text())
    if GAP_TAIL:
        need(p==json.loads("{\"Study\":\"OWNER_RECENT_ESTATE_GAP_TAIL_DURABLE_CUSTODY_2\",\"DraftTag\":\"research-custody-recent-common-estate-20261215\",\"Archives\":[{\"Role\":\"RECENT_SOURCE\",\"Artifact\":16884013427,\"Run\":49550488889,\"Bytes\":4029820,\"Sha256\":\"51f0d040119984a0bf6dabed02fc05a5b28235f69ec1e142b2cdbe9cf03e650c\",\"Format\":\"RECENT_SOURCE\"},{\"Role\":\"RECENT_CANONICAL\",\"Artifact\":16884798104,\"Run\":49550488889,\"Bytes\":202959297,\"Sha256\":\"447e049c54d7d34945a7968bc94cd4a7f800a669d0c34c67c7bbae3725fee381\",\"Format\":\"CANONICAL_PARTITIONS\"},{\"Role\":\"RECENT_DELTA\",\"Artifact\":16884948126,\"Run\":49550488889,\"Bytes\":3267949,\"Sha256\":\"e09e142a235fd49eff01a4b91056d9530e7ea21fb508ad505b928b258e892be5\",\"CheckpointStudy\":\"OWNER_RECENT_ESTATE_GAP_TAIL_2\"},{\"Role\":\"RECENT_RECEIPT\",\"Artifact\":16884833096,\"Run\":49550488889,\"Bytes\":42653,\"Sha256\":\"808c3caff684d4aae9ea8446aa3f3bcd40193275cbb8dffd6267a0f7aabdc235\",\"Required\":[\"summary.json\",\"manifest.json\",\"auth-receipt.json\"]},{\"Role\":\"RECENT_PLAN\",\"Artifact\":16883947501,\"Run\":49550488889,\"Bytes\":13587,\"Sha256\":\"7e32cea0a0b40602b1b36802e0a2cf9a360e576e343ac5400539f8952dc5fdd1\",\"Required\":[\"plan.json\"]}],\"Orders\":0,\"NewBrokerRequests\":0,\"Published\":false,\"CloudActivated\":false,\"NativeRuntimeInput\":false}"),"ESTATE_GAP_TAIL_DURABLE_EXACT_SCOPE")
        return p
    if INCREMENT:
        recovery=Path("ops/recent-estate-delta-custody-public-proof-recovery-20261215.json")
        if recovery.exists():
            q=json.loads(recovery.read_text())
            need(q==json.loads("{\"Study\":\"OWNER_RECENT_ESTATE_DELTA_DURABLE_CUSTODY_1\",\"RecoveryOf\":49535829035,\"FailedJob\":152512076358,\"Cause\":\"ORIGINAL_PUBLIC_RECEIPT_EXTENSIONLESS_SHA256SUMS_REQUIRES_EXACT_MEMBER_VALIDATION\",\"OriginalReceiptArtifact\":16868423249,\"OriginalReceiptSHA256\":\"9b07d408d6f7d93973bc7ba1d2546948eb5f20bd7499788d958afb322f5e131e\",\"ExistingArchiveCopiesReused\":true,\"Orders\":0,\"NewBrokerRequests\":0,\"Published\":false}"),"ESTATE_DELTA_PUBLIC_PROOF_RECOVERY_SCOPE")
        need(p["Study"]==STUDY and p["DraftTag"]==TAG and
            p["Archives"]==json.loads("[{\"Role\":\"RECENT_SOURCE\",\"Artifact\":16869890893,\"Run\":49521113373,\"Bytes\":1451145,\"Sha256\":\"d6ac7e85c2a34457f335e81c8e19675a12c5bdbe72ff87d4f5b6f5af3c119f0a\",\"Format\":\"RECENT_SOURCE\"},{\"Role\":\"RECENT_CANONICAL\",\"Artifact\":16869276994,\"Run\":49521113373,\"Bytes\":67513826,\"Sha256\":\"92217b9748fdbbdabcff24244ce9c4bfce9ae5e60715833ddf3b10dddc20d214\",\"Format\":\"CANONICAL_PARTITIONS\"},{\"Role\":\"RECENT_DELTA\",\"Artifact\":16867923980,\"Run\":49521113373,\"Bytes\":1251105,\"Sha256\":\"5cfaf5c06db0d854ee27303a3b181c41c81dbc29affcbff58efea45f4daf490c\",\"CheckpointStudy\":\"OWNER_RECENT_ESTATE_INCREMENT_1\"},{\"Role\":\"RECENT_RECEIPT\",\"Artifact\":16868423249,\"Run\":49521113373,\"Bytes\":34971,\"Sha256\":\"9b07d408d6f7d93973bc7ba1d2546948eb5f20bd7499788d958afb322f5e131e\",\"Required\":[\"summary.json\",\"manifest.json\",\"auth-receipt.json\"]},{\"Role\":\"RECENT_PLAN\",\"Artifact\":16867939468,\"Run\":49521113373,\"Bytes\":10436,\"Sha256\":\"c242ccfcd86f343326862a4fab8dba8966b4dfb780963c83970d51cc9ba36fb7\",\"Required\":[\"plan.json\"]}]") and
            p["Orders"]==p["NewBrokerRequests"]==0 and not p["Published"] and
            not p["CloudActivated"] and not p["NativeRuntimeInput"],
            "ESTATE_DELTA_DURABLE_PINNED_SCOPE")
        return p
    q=parent.check();b=q["Base"]
    pins=p["Archives"]
    need(p["Study"]==STUDY and p["DraftTag"]==TAG and
        [x["Role"] for x in pins]==["BASE_SEALED","OVERLAY_SEALED","BASE_PUBLIC","OVERLAY_PUBLIC"] and
        [x["Artifact"] for x in pins]==[15271737592,15276973849,15271114536,15276929133] and
        [pins[0]["Artifact"],pins[0]["Run"],pins[0]["Sha256"]]==[b["Artifact"],b["Run"],b["Sha256"]] and
        pins[0]["SourceSha256"]==b["SourceSha256"] and
        [pins[1]["Artifact"],pins[1]["Run"],pins[1]["Sha256"]]==[overlay.OVERLAY["Id"],overlay.OVERLAY["RunId"],overlay.OVERLAY["Sha256"]] and
        [pins[2]["Artifact"],pins[2]["Run"],pins[2]["Sha256"]]==[b["Public"],b["Run"],b["PublicSha256"]] and
        tuple([pins[3]["Artifact"],pins[3]["Run"],pins[3]["Sha256"]])==overlay.PUBLIC and
        all(0<x["Bytes"]<custody.PART_BYTES and re.fullmatch(r"[a-f0-9]{64}",x["Sha256"]) for x in pins) and
        p["Orders"]==p["NewBrokerRequests"]==0 and not p["Published"] and not p["CloudActivated"] and
        not p["NativeRuntimeInput"],"ESTATE_DURABLE_PINNED_SCOPE")
    return p

def validate_release(r):
    need(r["tag_name"]==TAG and r["name"]==TITLE and r["body"]==BODY and
        r["draft"] is True and r["published_at"] is None,"ESTATE_DURABLE_UNPUBLISHED")
    return r

def archive_name(row):
    return "estate-"+row["Role"].lower().replace("_","-")+"-"+str(row["Artifact"])+".zip"

def member_sha(z,name):
    with z.open(name) as stream:return hashlib.file_digest(stream,"sha256").hexdigest()

def validate_archive(path,row):
    need(path.stat().st_size==row["Bytes"] and custody.sha(path)==row["Sha256"],"ESTATE_DURABLE_WHOLE_ZIP")
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        need(len(names)==len(set(names)) and all(not Path(n).is_absolute() and ".." not in Path(n).parts for n in names),
            "ESTATE_DURABLE_SAFE_ROSTER")
        if row.get("Format")=="RECENT_SOURCE":
            need(set(names)=={"source.sealed","receipt.json"},"ESTATE_DELTA_SOURCE_CIPHERTEXT_ONLY")
            rec=json.loads(z.read("receipt.json"))
            need(rec["Study"]==("OWNER_RECENT_ESTATE_GAP_TAIL_2" if GAP_TAIL else "OWNER_RECENT_ESTATE_INCREMENT_1") and rec["RunId"]==str(row["Run"]) and
                rec["AccountAuthenticated"] and rec["ProviderViewScopeVerified"] and not rec["RefreshAttempted"] and
                rec["Orders"]==0 and not rec["CloudActivated"] and rec["SourceRequests"]==(465 if GAP_TAIL else 223) and
                rec["Sealed"]["file"]=="source.sealed" and member_sha(z,"source.sealed")==rec["Sealed"]["cipherSha256"] and
                z.testzip() is None,"ESTATE_DELTA_SOURCE_RECEIPT")
            return dict(Members=len(names),EncryptedParts=1,SourceReceiptVerified=True)
        if row.get("Format")=="CANONICAL_PARTITIONS":
            rec=json.loads(z.read("receipt.json"))
            parts=[n for n in names if re.fullmatch(r"part-\d{7}\.sealed",n)]
            need(rec["Schema"]=="MXM_CANONICAL_PARTITION_CHECKPOINT_V1" and rec["RunId"]==str(row["Run"]) and
                rec["Stage"]==("RECENT_ESTATE_GAP_TAIL_20261215" if GAP_TAIL else "RECENT_ESTATE_20261215") and rec["Partitions"]==(4006 if GAP_TAIL else 1332) and
                rec["SourceArtifacts"]==([16884013427] if GAP_TAIL else [16869890893]) and rec["SealedOnly"] and not rec["PublicContainsRawRecords"] and
                len(parts)==rec["Parts"] and set(names)==set(parts)|{"receipt.json","manifest.sealed"} and
                member_sha(z,"manifest.sealed")==rec["ManifestCipherSHA256"] and z.testzip() is None,
                "ESTATE_DELTA_CANONICAL_CIPHERTEXT_RECEIPT")
            return dict(Members=len(names),EncryptedParts=len(parts),Partitions=rec["Partitions"],
                EncryptedManifestHashVerified=True,SemanticRestoreRepeated=False)
        if "CheckpointStudy" in row:
            need(all(n in ("checkpoint-receipt.json","manifest.sealed") or re.fullmatch(r"part-\d{6}\.sealed",n) for n in names),
                "ESTATE_DURABLE_CIPHERTEXT_ONLY")
            rec=json.loads(z.read("checkpoint-receipt.json"))
            need(rec["Schema"]=="MXM_BOUNDED_FILE_CHECKPOINT_V1" and rec["Study"]==row["CheckpointStudy"] and
                rec["RunId"]==str(row["Run"]) and rec["Complete"] is True and rec["Orders"]==0 and not rec["CloudActivated"] and
                rec["ExpectedFiles"]==len(rec["Files"]) and ("SourceSha256" not in row or rec["SourceSha256"]==row["SourceSha256"]),
                "ESTATE_DURABLE_CHECKPOINT_IDENTITY")
            parts=[p for f in rec["Files"] for p in f["Parts"]]
            need(len(parts)==len({p["File"] for p in parts}) and
                set(names)=={"checkpoint-receipt.json","manifest.sealed"}|{p["File"] for p in parts} and
                member_sha(z,"manifest.sealed")==rec["ManifestCipherSha256"],"ESTATE_DURABLE_CHECKPOINT_ROSTER")
            for part in parts:
                need(member_sha(z,part["File"])==part["CipherSha256"],"ESTATE_DURABLE_CIPHER_MEMBER")
            return dict(Members=len(names),EncryptedParts=len(parts),SourceSHA256=rec["SourceSha256"],CheckpointStudy=rec["Study"])
        if row.get("Role")=="RECENT_RECEIPT":
            required={"summary.json","manifest.json","auth-receipt.json"}
            need(set(names)==required|{"SHA256SUMS"} and z.testzip() is None,"ESTATE_DELTA_PUBLIC_RECEIPT_ROSTER")
            hashes={}
            for line in z.read("SHA256SUMS").decode("utf-8").splitlines():
                h,n=line.split("  ",1);n=n.removeprefix("./")
                need(n not in hashes and re.fullmatch(r"[a-f0-9]{64}",h),"ESTATE_DELTA_PUBLIC_MANIFEST_IDENTITY")
                hashes[n]=h
            need(set(hashes)==required and all(member_sha(z,n)==h for n,h in hashes.items()),"ESTATE_DELTA_PUBLIC_MANIFEST_HASH")
            rec=json.loads(z.read("summary.json"))
            need(rec["Study"]==("OWNER_RECENT_ESTATE_GAP_TAIL_2" if GAP_TAIL else "OWNER_RECENT_ESTATE_INCREMENT_1") and str(rec["Run"])==str(row["Run"]) and
                rec["SourceArtifact"]==(16884013427 if GAP_TAIL else 16869890893) and rec["SourceSHA256"]==("51f0d040119984a0bf6dabed02fc05a5b28235f69ec1e142b2cdbe9cf03e650c" if GAP_TAIL else "d6ac7e85c2a34457f335e81c8e19675a12c5bdbe72ff87d4f5b6f5af3c119f0a"),
                "ESTATE_DELTA_PUBLIC_RECEIPT_BINDING")
            return dict(Members=len(names),PublicProof=True,InternalManifestVerified=True)
        need(set(row["Required"])<=set(names) and all(n.endswith(".json") or n.endswith(".txt") or n.endswith("/") for n in names)
            and z.testzip() is None,"ESTATE_DURABLE_PUBLIC_PROOF")
        return dict(Members=len(names),PublicProof=True)

def preserve(work):
    p=check();prior.owner_scope();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    pages=json.loads(custody.gh(["api","--paginate","--slurp",f"repos/{custody.REPO}/releases?per_page=100"]))
    found=[r for page in pages for r in page if r["tag_name"]==TAG]
    need(len(found)<=1,"ESTATE_DURABLE_UNIQUE_DRAFT")
    if found:r=found[0]
    else:
        req=work/"request.json";custody.write(req,dict(tag_name=TAG,target_commitish=os.environ["GITHUB_SHA"],name=TITLE,
            body=BODY,draft=True,prerelease=True,make_latest="false"))
        r=json.loads(custody.gh(["api","--method","POST",f"repos/{custody.REPO}/releases","--input",str(req)]))
    release=validate_release(r)["id"];records=[]
    for row in p["Archives"]:
        name=archive_name(row);existing=[a for a in custody.assets(release) if a["name"]==name]
        need(len(existing)<=1,"ESTATE_DURABLE_UNIQUE_ASSET")
        if existing:
            a=existing[0];need(a["size"]==row["Bytes"] and a["digest"]=="sha256:"+row["Sha256"] and a["state"]=="uploaded",
                "ESTATE_DURABLE_EXISTING_ASSET")
            asset=dict(Name=name,AssetId=a["id"],Bytes=a["size"],Sha256=row["Sha256"])
        else:
            meta=custody.api(f'actions/artifacts/{row["Artifact"]}')
            need(meta["workflow_run"]["id"]==row["Run"] and meta["size_in_bytes"]==row["Bytes"] and
                meta["digest"]=="sha256:"+row["Sha256"] and not meta["expired"],"ESTATE_DURABLE_ORIGINAL_METADATA")
            file=work/name
            with file.open("wb") as stream:custody.read_api(f'actions/artifacts/{row["Artifact"]}/zip',stream)
            validate_archive(file,row);asset=custody.upload(file,release,tag=TAG);file.unlink()
        records.append(dict(Pin=row,Asset=asset))
        print("ESTATE_ARCHIVE_COPIED",row["Role"],row["Bytes"],flush=True)
    validate_release(custody.api(f"releases/{release}"))
    manifest=work/MANIFEST_NAME
    custody.write(manifest,dict(Study=STUDY,Tag=TAG,ReleaseId=release,RegistrationSHA256=custody.sha(REG),Archives=records,
        SourceDecrypted=False,Published=False,Orders=0,NewBrokerRequests=0,CloudActivated=False,NativeRuntimeInput=False))
    existing=[a for a in custody.assets(release) if a["name"]==MANIFEST_NAME]
    need(len(existing)<=1,"ESTATE_DURABLE_UNIQUE_MANIFEST")
    if existing:
        a=existing[0];need(a["digest"]=="sha256:"+custody.sha(manifest) and a["size"]==manifest.stat().st_size,
            "ESTATE_DURABLE_EXISTING_MANIFEST")
        result=dict(AssetId=a["id"],Sha256=custody.sha(manifest))
    else:result=custody.upload(manifest,release,tag=TAG)
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:
        out.write(f"release_id={release}\nmanifest_id={result['AssetId']}\nmanifest_sha={result['Sha256']}\n")

def remote(work,release,manifest_id,manifest_sha):
    p=check();prior.owner_scope();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True)
    validate_release(custody.api(f"releases/{release}"))
    raw=custody.read_api(f"releases/assets/{manifest_id}",binary=True)
    need(hashlib.sha256(raw).hexdigest()==manifest_sha,"ESTATE_DURABLE_MANIFEST_HASH")
    manifest=json.loads(raw)
    need(manifest["Study"]==STUDY and manifest["Tag"]==TAG and manifest["ReleaseId"]==release and
        manifest["RegistrationSHA256"]==custody.sha(REG) and [x["Pin"] for x in manifest["Archives"]]==p["Archives"],
        "ESTATE_DURABLE_MANIFEST_BINDING")
    inventory=custody.assets(release);records=[]
    for entry in manifest["Archives"]:
        row,a=entry["Pin"],entry["Asset"]
        need(a["Name"]==archive_name(row) and a["Bytes"]==row["Bytes"] and a["Sha256"]==row["Sha256"] and
            sum(x["id"]==a["AssetId"] and x["name"]==a["Name"] and x["size"]==a["Bytes"] and
                x["digest"]=="sha256:"+a["Sha256"] for x in inventory)==1,"ESTATE_DURABLE_REMOTE_ASSET")
        path=work/a["Name"]
        with path.open("wb") as stream:custody.read_api(f'releases/assets/{a["AssetId"]}',stream,binary=True)
        proof=validate_archive(path,row);path.unlink()
        records.append(dict(Pin=row,Asset=a,Proof=proof,ExactZIP=True,AllMemberCRCVerified=True))
    validate_release(custody.api(f"releases/{release}"))
    (OUT/"manifest.json").write_bytes(raw)
    custody.write(OUT/"readback.json",dict(Study=STUDY,Run=os.environ["GITHUB_RUN_ID"],Revision=os.environ["GITHUB_SHA"],
        ReleaseId=release,Archives=records,ExactZIPBytes=sum(x["Bytes"] for x in p["Archives"]),
        DistinctRunnerReadback=True,ActionsRetentionIndependent=True,SemanticRestoreRepeated=False,
        SourceDecrypted=False,Published=False,NativeRuntimeInput=False,Orders=0,NewBrokerRequests=0,CloudActivated=False))
    print("ESTATE_DURABLE_EXACT_REMOTE_READBACK",len(records),sum(x["Bytes"] for x in p["Archives"]),flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","preserve","remote"])
    a.add_argument("--work",type=Path);a.add_argument("--release-id",type=int);a.add_argument("--manifest-id",type=int);a.add_argument("--manifest-sha")
    modes=a.add_mutually_exclusive_group()
    modes.add_argument("--increment",action="store_true")
    modes.add_argument("--gap-tail",action="store_true")
    v=a.parse_args()
    if v.increment:configure_increment()
    if v.gap_tail:configure_gap_tail()
    if v.stage=="check":check()
    elif v.stage=="preserve":preserve(v.work)
    else:remote(v.work,v.release_id,v.manifest_id,v.manifest_sha)
