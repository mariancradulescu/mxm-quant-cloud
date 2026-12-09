"""Read the pinned original metadata snapshot; no authentic ZIP transfers, secrets or migrations."""
import argparse,collections,hashlib,json,os,re,subprocess,zipfile
from pathlib import Path
REPO="mariancradulescu/mxm-quant-cloud"
ARTIFACT=16278870307
DIGEST="477f80a81898f407818a54aadebe09ee6ad52150fa8564776b9d4afd0b648a7e"
SOURCE_RUN=48291036069
EXACT={
 14800002000:("ORIGINAL_AUTHENTIC_SOURCE","Original account/contract/market packets; time-specific observations"),
 14799363946:("ORIGINAL_RECEIPT","Original P0/P0.5 aggregate"),
 14920674158:("ORIGINAL_AUTHENTIC_SOURCE","Original monetary/account packets; exact historical observations"),
 14922310335:("ORIGINAL_RECEIPT","Original source history receipt"),
 16269251675:("ANNUAL_HISTORICAL_SOURCE","Annual campaign protected shard 00"),
 16274131306:("ANNUAL_HISTORICAL_SOURCE","Annual campaign protected shard 01"),
 16270315426:("ORIGINAL_RECEIPT","Annual shard 00 public receipt"),
 16273917344:("ORIGINAL_RECEIPT","Annual shard 01 public receipt"),
 16274103976:("ORIGINAL_RESULT","Original official deal readback, zero deals"),
 16262566420:("CONSERVATION_WITNESS","Exact PARAM-01 ZIP preserved in main by PR949")
}
def need(ok,msg):
    if not ok: raise RuntimeError(msg)
def sha(path):
    with path.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def write(path,data):
    path.write_text(json.dumps(data,sort_keys=True,indent=2)+"\n")
def classify(row,refs):
    key=row["Id"];name=row["Name"].lower()
    if key in EXACT:return (*EXACT[key],"EXPLICIT_REGISTERED_ID")
    if re.search(r"sealed|protect|cipher|encrypt",name):kind="PROTECTED_SOURCE_OR_CHECKPOINT_CANDIDATE"
    elif re.search(r"original|receipt|evidence|summary|result|report|proof|economic|scorecard",name):kind="ORIGINAL_RESULT_OR_EVIDENCE_CANDIDATE"
    elif re.search(r"build|binary|\.algo|runtime|replay|net10|net8|net6|compiler|package",name):kind="REPRODUCIBLE_SOFTWARE_CANDIDATE"
    elif re.search(r"synthetic|test|ci-|verify|diagnostic",name):kind="TECHNICAL_OR_DIAGNOSTIC_CANDIDATE"
    elif re.search(r"tick|m15|history|historical|quote|bar|collection",name):kind="HISTORICAL_SOURCE_CANDIDATE"
    else:kind="UNCLASSIFIED"
    return kind,"Name is an index hint, not proof of content or reproducibility","REGISTERED_REFERENCE_AND_NAME" if refs else "NAME_HINT_ONLY"
def refs_for(ids):
    # Only tracked bounded text registration/receipt files; never inspect raw source archives.
    files=subprocess.check_output(["git","ls-files","-z","ops","research","docs","evidence"]).decode().split("\0")
    refs=collections.defaultdict(list);checked=0;skipped=0
    for name in files:
        if not name or not re.search(r"\.(json|md|txt)$",name):continue
        p=Path(name)
        if not p.is_file() or p.stat().st_size>2*1024*1024:
            skipped+=1;continue
        if name.startswith("evidence/") and not re.search(r"(registration|receipt|manifest|provenance|summary|SHA256SUMS|revision)\.",p.name,re.I):continue
        try:data=p.read_text()
        except UnicodeError:skipped+=1;continue
        checked+=1
        found={int(x) for x in re.findall(r"(?<!\d)[0-9]{10,12}(?!\d)",data)}&ids
        for key in found:refs[key].append(name)
    return refs,checked,skipped
def run(work):
    need(os.environ.get("GITHUB_REPOSITORY")==REPO,"REPO_SCOPE")
    work.mkdir(parents=True,exist_ok=True)
    metadata=json.loads(subprocess.check_output(["gh","api",f"repos/{REPO}/actions/artifacts/{ARTIFACT}"]))
    need(metadata["id"]==ARTIFACT and metadata["digest"]=="sha256:"+DIGEST and
         metadata["workflow_run"]["id"]==SOURCE_RUN and not metadata["expired"],"ORIGINAL_IDENTITY")
    archive=work/"original-inventory.zip"
    with archive.open("wb") as f:subprocess.run(["gh","api",f"repos/{REPO}/actions/artifacts/{ARTIFACT}/zip"],stdout=f,check=True)
    need(archive.stat().st_size==metadata["size_in_bytes"] and sha(archive)==DIGEST,"ORIGINAL_SHA")
    with zipfile.ZipFile(archive) as z:
        need(z.namelist()==["metadata-inventory.json"] and z.testzip() is None,"ORIGINAL_CRC_ROSTER")
        data=json.loads(z.read("metadata-inventory.json"))
    need(data["RunId"]==str(SOURCE_RUN) and data["UniqueArtifactIds"]==len(data["Artifacts"])==25284,"SNAPSHOT_ROSTER")
    rows=data["Artifacts"];ids={x["Id"] for x in rows};need(len(ids)==len(rows),"DUPLICATE_ID")
    refs,checked,skipped=refs_for(ids)
    by_digest=collections.defaultdict(list)
    for row in rows:
        if row["Digest"]:by_digest[row["Digest"]].append(row["Id"])
    classified=[];totals=collections.defaultdict(lambda:{"Artifacts":0,"Bytes":0,"Referenced":0})
    for row in rows:
        key=row["Id"];kind,note,basis=classify(row,refs[key]);record=dict(row)
        record.update(Classification=kind,ClassificationBasis=basis,Note=note,TrackedReferenceCandidates=refs[key],
            IdenticalDigestArtifactIds=by_digest[row["Digest"]] if row["Digest"] else [],
            ExactReferenceVerified=key in EXACT,Reproducibility="NOT_CERTIFIED",
            MigrationEligible=False)
        # Exact byte identity is not interchangeable run/receipt identity.
        totals[kind]["Artifacts"]+=1;totals[kind]["Bytes"]+=row["Bytes"];totals[kind]["Referenced"]+=int(bool(refs[key]))
        classified.append(record)
    classified.sort(key=lambda x:(x["Expired"],0 if x["Classification"] in ("ORIGINAL_AUTHENTIC_SOURCE","ORIGINAL_RECEIPT","ORIGINAL_RESULT") else 1 if x["TrackedReferenceCandidates"] else 2,x["ExpiresAt"],x["Id"]))
    write(work/"classification.json",dict(OriginalArtifact=ARTIFACT,OriginalSha256=DIGEST,OriginalCRCVerified=True,
        OriginalMetadataEnumerationComplete=data["MetadataEnumerationComplete"],OriginalInventoryDrift=data["InventoryDrift"],
        Rows=len(classified),Bytes=sum(r["Bytes"] for r in classified),TrackedReferenceFilesChecked=checked,
        OversizedOrNonTextSkipped=skipped,Totals=dict(totals),ExactDigestGroups=sum(len(v)>1 for v in by_digest.values()),
        ActualMigrationAuthorized=False,GlobalEconomicInventoryComplete=False,Artifacts=classified))
    print("CLASSIFICATION",json.dumps(dict(totals),sort_keys=True))
    archive.unlink()
def check():
    assert classify({"Id":14800002000,"Name":"ignored"},[])[0]=="ORIGINAL_AUTHENTIC_SOURCE"
    assert classify({"Id":1,"Name":"protected-original"},[])[0]=="PROTECTED_SOURCE_OR_CHECKPOINT_CANDIDATE"
    assert classify({"Id":1,"Name":"build-replay"},[])[0]=="REPRODUCIBLE_SOFTWARE_CANDIDATE"
    assert classify({"Id":1,"Name":"other"},[])[0]=="UNCLASSIFIED"
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("mode",choices=["check","run"]);p.add_argument("--work",type=Path);a=p.parse_args()
    if a.mode=="check":check()
    else:run(a.work)
