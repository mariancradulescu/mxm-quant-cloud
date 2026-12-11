"""Exact ciphertext custody of D–G, no A–C republish or semantic replay."""
import argparse,hashlib,json,os,re,shutil
from pathlib import Path
from . import owner_terminal_ciphertext_custody as custody
from .owner_canonical_durable_custody import owner_scope,archive_name,validate_archive
REG=Path("ops/canonical-later-custody-20261211.json")
OUT=Path("evidence/canonical-later-custody")
TAG="research-custody-canonical-later-20261211"
TITLE="Encrypted canonical D–G research custody; unpublished, no product release"
BODY="MXM_CANONICAL_LATER_CIPHERTEXT_CUSTODY_1\nOriginal D–G sealed ZIP bytes only; no plaintext or product."
def check():
    p=json.loads(REG.read_text())
    custody.need(p=={"Study":"OWNER_CANONICAL_LATER_CIPHERTEXT_1","Checkpoints":[["D",16467793778,48672834848,497630237,"cc04ce002a9a0461e0b720e00433a27c7cb860c0bb49e05fa22623bea96506b9"],["E",16469088679,48672834848,450728171,"2a5c3851257a48eca1ddc7bd8ff1ea74271734332626d3062c1c5f92804c1d08"],["F",16469693328,48672834848,415315980,"f6d3b2a715236bff9feec8f3823f184a4c43714de184d5b5d88294a2163ed6ba"],["G",16490239909,48720700226,1091204585,"006480b59431b5848298a68c85ea4207edb7b331775fe4f0ff66848e2b5f4cbd"]],"ParentABCRelease":476437795,"AcceptedLogicalObservationRecords":524494151,"Manifest":"7964e11e3caca4a391901669ff2b8e429b2a3e09348a6eace4b971ec7e97d534","RepeatSemanticRestore":False,"Orders":0,"BrokerRequests":0,"CloudActivated":False},"LATER_CUSTODY_REGISTRATION")
    q=json.loads(Path("ops/canonical-annual-quote-information-20261211.json").read_text())
    custody.need([[x[0],x[1],x[2],x[4]] for x in p["Checkpoints"][:3]]==q["LaterCheckpoints"] and
        all(0<x[3]<custody.PART_BYTES for x in p["Checkpoints"]),"LATER_CUSTODY_PIN_BINDING")
    return p
def validate_release(r):
    custody.need(r["tag_name"]==TAG and r["name"]==TITLE and r["body"]==BODY and
        r["draft"] is True and r["published_at"] is None,"LATER_CUSTODY_DRAFT_ONLY")
    return r
def publish(work):
    p=check();owner_scope();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    pages=json.loads(custody.gh(["api","--paginate","--slurp",f"repos/{custody.REPO}/releases?per_page=100"]))
    found=[r for page in pages for r in page if r["tag_name"]==TAG]
    custody.need(len(found)<=1,"CANONICAL_DURABLE_UNIQUE_DRAFT")
    if found:r=found[0]
    else:
        request=work/"request.json"
        custody.write(request,dict(tag_name=TAG,target_commitish=os.environ["GITHUB_SHA"],name=TITLE,body=BODY,
            draft=True,prerelease=True,make_latest="false"))
        r=json.loads(custody.gh(["api","--method","POST",f"repos/{custody.REPO}/releases","--input",str(request)]))
    r=validate_release(r);release_id=r["id"];records=[]
    for row in p["Checkpoints"]:
        name=archive_name(row);existing=[a for a in custody.assets(release_id) if a["name"]==name]
        custody.need(len(existing)<=1,"CANONICAL_DURABLE_UNIQUE_ASSET")
        if existing:
            a=existing[0]
            custody.need(a["size"]==row[3] and a["digest"]=="sha256:"+row[4] and a["state"]=="uploaded",
                "CANONICAL_DURABLE_EXISTING_ASSET")
            asset=dict(Name=name,AssetId=a["id"],Bytes=a["size"],Sha256=row[4])
        else:
            meta=custody.api(f"actions/artifacts/{row[1]}")
            custody.need(meta["workflow_run"]["id"]==row[2] and meta["size_in_bytes"]==row[3] and
                meta["digest"]=="sha256:"+row[4] and not meta["expired"],"CANONICAL_DURABLE_SOURCE_METADATA")
            file=work/name
            with file.open("wb") as stream:custody.gh(["api",f"repos/{custody.REPO}/actions/artifacts/{row[1]}/zip"],stream)
            validate_archive(file,row);asset=custody.upload(file,release_id,tag=TAG);file.unlink()
        records.append(dict(Stage=row[0],OriginalArtifact=row[1],OriginalRun=row[2],Asset=asset))
        print("CANONICAL_ENCRYPTED_ARCHIVE_PRESERVED",row[0],row[1],row[3],flush=True)
    validate_release(custody.api(f"releases/{release_id}"))
    manifest=OUT/"canonical-custody-manifest.json"
    custody.write(manifest,dict(Study=p["Study"],ReleaseId=release_id,Tag=TAG,Archives=records,
        RegistrationSha256=custody.sha(REG),SourceDecrypted=False,Published=False,
        CompleteRemoteReadbackVerified=False,Orders=0,BrokerRequests=0,CloudActivated=False))
    asset=custody.upload(manifest,release_id,tag=TAG)
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:
        out.write(f"release_id={release_id}\nmanifest_id={asset['AssetId']}\nmanifest_sha={asset['Sha256']}\n")
    shutil.rmtree(work)

def readback(work,release_id,manifest_id,manifest_sha):
    p=check();owner_scope();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    validate_release(custody.api(f"releases/{release_id}"))
    data=custody.gh(["api","-H","Accept: application/octet-stream",f"repos/{custody.REPO}/releases/assets/{manifest_id}"])
    custody.need(hashlib.sha256(data).hexdigest()==manifest_sha,"CANONICAL_DURABLE_REMOTE_MANIFEST_HASH")
    manifest=json.loads(data)
    custody.need(manifest["Study"]==p["Study"] and manifest["ReleaseId"]==release_id and manifest["Tag"]==TAG and
        manifest["RegistrationSha256"]==custody.sha(REG) and len(manifest["Archives"])==len(p["Checkpoints"]) and
        not manifest["SourceDecrypted"] and not manifest["Published"],"CANONICAL_DURABLE_REMOTE_MANIFEST_BINDING")
    inventory=custody.assets(release_id);receipts=[]
    for row,record in zip(p["Checkpoints"],manifest["Archives"]):
        a=record["Asset"];name=archive_name(row)
        custody.need(record["Stage"]==row[0] and record["OriginalArtifact"]==row[1] and record["OriginalRun"]==row[2] and
            a["Name"]==name and a["Bytes"]==row[3] and a["Sha256"]==row[4] and
            sum(x["id"]==a["AssetId"] and x["name"]==name and x["size"]==row[3] and
                x["digest"]=="sha256:"+row[4] for x in inventory)==1,"CANONICAL_DURABLE_REMOTE_ASSET_BINDING")
        # Previously qualified official release-download route, distinct runner.
        # Failed transport gets a fresh file; a full-size wrong hash is fatal.
        file=None
        for attempt in range(1,4):
            dest=work/(row[0]+"-"+str(attempt));dest.mkdir()
            try:custody.gh(["release","download",TAG,"--repo",custody.REPO,"--pattern",name,"--dir",str(dest)])
            except RuntimeError:
                shutil.rmtree(dest);continue
            candidate=dest/name
            if candidate.exists() and candidate.stat().st_size==row[3]:
                custody.need(custody.sha(candidate)==row[4],"CANONICAL_DURABLE_REMOTE_FULL_SIZE_HASH_MISMATCH")
                file=candidate;break
            shutil.rmtree(dest)
        custody.need(file is not None,"CANONICAL_DURABLE_REMOTE_COMPLETE_DOWNLOAD")
        receipt=validate_archive(file,row);file.unlink()
        receipts.append(dict(Stage=row[0],OriginalArtifact=row[1],OriginalRun=row[2],Asset=a,
            Partitions=receipt["Partitions"],ArchiveSHA256Verified=True,AllMemberCRCVerified=True,SealedRosterVerified=True))
    validate_release(custody.api(f"releases/{release_id}"))
    (OUT/"canonical-custody-manifest.json").write_bytes(data)
    custody.write(OUT/"readback.json",dict(Study=p["Study"],Run=os.environ["GITHUB_RUN_ID"],Revision=os.environ["GITHUB_SHA"],
        ReleaseId=release_id,Tag=TAG,Archives=receipts,OriginalZipBytes=sum(r[3] for r in p["Checkpoints"]),
        DistinctRunnerRemoteReadback=True,CompleteRemoteReadbackVerified=True,DurableCiphertextCopiesQualified=True,
        NoActionsRetentionDependencyForTheseCiphertextCopies=True,WholeEstateDurableCustodyQualified=False,
        PreviousSemanticRestoresRepeated=0,GlobalCrossBatchDeduplicationCertified=False,
        SourceDecrypted=False,Published=False,Orders=0,BrokerRequests=0,CloudActivated=False))
    shutil.rmtree(work)

def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","publish","readback"]);a.add_argument("--work",type=Path)
    a.add_argument("--release-id",type=int);a.add_argument("--manifest-id",type=int);a.add_argument("--manifest-sha");v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="publish":publish(v.work)
    else:readback(v.work,v.release_id,v.manifest_id,v.manifest_sha)
if __name__=="__main__":main()
