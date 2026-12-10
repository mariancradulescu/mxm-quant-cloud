"""Extend the existing exact encrypted-ZIP release custody to canonical A/B/C.
No decryption, source processing, broker key, semantic rerun or publication.
"""
import argparse,hashlib,json,os,re,shutil,tempfile,zipfile
from pathlib import Path
from . import owner_terminal_ciphertext_custody as custody

REG=Path("ops/canonical-source-20261210-06.json")
OUT=Path("evidence/canonical-durable-custody")
TAG="research-custody-canonical-checkpoints-20261210"
TITLE="Encrypted canonical research custody; unpublished, no product release"
BODY="MXM_CANONICAL_CIPHERTEXT_CUSTODY_ONLY_1\nExact previously sealed canonical A/B/C ZIP bytes. Unpublished research draft only. No private keys, plaintext sources, .algo, promotion or Cloud dependency."

def check():
    p=json.loads(REG.read_text())
    custody.need(p["Study"]=="OWNER_CANONICAL_DURABLE_CIPHERTEXT_1" and
        [r[1] for r in p["Checkpoints"]]==[16364340844,16364262735,16379551366] and
        [r[0] for r in p["Checkpoints"]]==["A","B","C"] and
        all(0<r[3]<custody.PART_BYTES and re.fullmatch(r"[a-f0-9]{64}",r[4]) for r in p["Checkpoints"]) and
        p["AcceptedLogicalObservationRecords"]==178313012 and p["PriorSemanticRestoreWitnesses"]==[16368498823,16380081307] and
        not p["RepeatSemanticRestore"] and p["Orders"]==p["BrokerRequests"]==0 and not p["CloudActivated"],
        "CANONICAL_DURABLE_SCOPE")
    prior=json.loads(Path("ops/canonical-source-20261210-04.json").read_text())
    custody.need([r[1:3]+[r[4]] for r in p["Checkpoints"][:2]]==[prior["A"],prior["B"]],"CANONICAL_DURABLE_PARENT_PINS")
    return p

def owner_scope():
    custody.need(os.environ.get("GITHUB_REPOSITORY")==custody.REPO and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_EVENT_NAME")=="push" and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and
        os.environ.get("GITHUB_ACTOR_ID")=="322088485" and os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and
        not any(os.environ.get(k) for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLIENT_SECRET","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),
        "CANONICAL_DURABLE_NO_CREDENTIAL_OR_BROKER_SCOPE")

def validate_release(r):
    custody.need(r["tag_name"]==TAG and r["name"]==TITLE and r["body"]==BODY and
        r["draft"] is True and r["published_at"] is None,"CANONICAL_DURABLE_UNPUBLISHED_DESTINATION")
    return r

def archive_name(row):return "canonical-"+row[0]+"-artifact-"+str(row[1])+".zip"

def validate_archive(path,row):
    custody.need(path.stat().st_size==row[3] and custody.sha(path)==row[4],"CANONICAL_DURABLE_WHOLE_ZIP")
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        custody.need(len(names)==len(set(names)) and all(n in ("receipt.json","manifest.sealed") or
            re.fullmatch(r"part-\d{7}\.sealed",n) for n in names) and z.testzip() is None,
            "CANONICAL_DURABLE_SEALED_ROSTER_AND_CRC")
        r=json.loads(z.read("receipt.json"))
        custody.need(r["Schema"]=="MXM_CANONICAL_PARTITION_CHECKPOINT_V1" and r["Stage"]==row[0] and
            r["RunId"]==str(row[2]) and r["SealedOnly"] is True and r["PublicContainsRawRecords"] is False and
            r["Parts"]==len(names)-2 and hashlib.sha256(z.read("manifest.sealed")).hexdigest()==r["ManifestCipherSHA256"],
            "CANONICAL_DURABLE_ENCRYPTED_CHECKPOINT_IDENTITY")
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
        manifest["RegistrationSha256"]==custody.sha(REG) and len(manifest["Archives"])==3 and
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
