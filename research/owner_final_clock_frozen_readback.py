"""Exact frozen artifact readback: no source recollection, strategy replay or protected data."""
import argparse,collections,decimal,hashlib,json,os,re,subprocess,tempfile,zipfile
from pathlib import Path
from . import owner_custody_inventory_classification as old
D=decimal.Decimal
decimal.getcontext().prec=60
REPO="mariancradulescu/mxm-quant-cloud"
SOURCES=[
 (48269756569,16266977267,"6a8ae447a7f5fc5759d0d80ea0e33f0be97584a8715a9d82011e218bb1d5df6b"),
 (48265428658,16265780210,"fb7d8257eb286b387d9f8b2b4f12674285285236b492e6bcad4c4a41e720e9e8")]
CLASSIFICATION=(48294568172,16278829434,"ca308ddefe5c5afb8a490bca55025e6e4cc9c31ec5f224016ab5a7b76569b810")
def need(ok,msg):
    if not ok:raise RuntimeError(msg)
def read(data):return json.loads(data,parse_float=D)
def output(path,data):path.write_text(json.dumps(data,default=lambda v:str(v) if isinstance(v,D) else None,sort_keys=True,indent=2)+"\n")
def download(spec,path):
    run,aid,digest=spec
    m=json.loads(subprocess.check_output(["gh","api",f"repos/{REPO}/actions/artifacts/{aid}"]))
    need(m["id"]==aid and m["workflow_run"]["id"]==run and not m["expired"] and m["digest"]=="sha256:"+digest,"ARTIFACT_METADATA")
    with path.open("wb") as f:subprocess.run(["gh","api",f"repos/{REPO}/actions/artifacts/{aid}/zip"],stdout=f,check=True)
    need(path.stat().st_size==m["size_in_bytes"] and old.sha(path)==digest,"ARTIFACT_SHA")
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        need(len(names)==len(set(names)) and all(not Path(n).is_absolute() and ".." not in Path(n).parts for n in names) and z.testzip() is None,"ARTIFACT_CRC_ROSTER")
def index_ids(path,ids):
    # Streaming, no size cutoff. Keep overlap with one preceding/following
    # byte, so a digit run at a chunk edge cannot become a false match.
    pattern=re.compile(rb"(?<!\d)[0-9]{10,12}(?!\d)")
    seen=set();tail=b"";first=True
    with path.open("rb") as f:
        while True:
            chunk=f.read(1024*1024)
            buf=tail+chunk
            if b"\0" in buf:return None
            for match in pattern.finditer(buf):
                if not first and match.start()==0:continue
                if chunk and match.end()==len(buf):continue
                value=int(match.group())
                if value in ids:seen.add(value)
            if not chunk:break
            tail=buf[-32:];first=False
    return seen
def refs_for(ids):
    names=subprocess.check_output(["git","ls-files","-z"]).decode().split("\0")
    refs=collections.defaultdict(list);checked=0;skips=collections.Counter()
    allowed={".md",".txt",".json",".jsonl",".csv",".tsv",".py",".cs",".yml",".yaml",".xml",".toml",".ini",".sh",".ps1",".proto",".props",".targets",".csproj",".sln",".config",".html"}
    for name in names:
        if not name:continue
        p=Path(name);logical=Path(name.removesuffix(".snapshot"))
        if logical.suffix.lower() not in allowed and logical.name not in ("SHA256SUMS","Dockerfile","LICENSE"):
            skips["UNSUPPORTED_FORMAT"]+=1;continue
        if not p.is_file() or p.is_symlink():skips["NOT_REGULAR"]+=1;continue
        found=index_ids(p,ids)
        if found is None:skips["BINARY_OR_NUL"]+=1;continue
        checked+=1
        for aid in found:refs[aid].append(name)
    return refs,checked,dict(skips)
def classification(work):
    path=work/"classification-original.zip";download(CLASSIFICATION,path)
    with zipfile.ZipFile(path) as z:
        need(z.namelist()==["classification.json"],"CLASSIFICATION_ROSTER")
        d=read(z.read("classification.json"))
    need(d["OriginalArtifact"]==old.ARTIFACT and d["OriginalSha256"]==old.DIGEST and d["Rows"]==25284 and d["OriginalCRCVerified"],"CLASSIFICATION_ORIGIN")
    rows=d["Artifacts"];ids={x["Id"] for x in rows}
    need(len(ids)==len(rows),"CLASSIFICATION_IDENTITY")
    refs,checked,skips=refs_for(ids)
    changed=0;new_refs=0;prior_ref=0
    for row in rows:
        prior=set(row["TrackedReferenceCandidates"]);current=set(refs[row["Id"]])
        prior_ref+=bool(prior);new_refs+=bool(current-prior);changed+=len(current-prior)
        row["AdditionalTrackedReferenceCandidates"]=sorted(current-prior)
        row["AllTrackedReferenceCandidates"]=sorted(current|prior)
        row["PriorityReview"]=("REGISTERED_UNIQUE_REVIEW" if row["ExactReferenceVerified"] else
            "REFERENCED_PROTECTED_REVIEW" if current and "PROTECTED" in row["Classification"] else
            "REFERENCED_REVIEW" if current else "UNCLASSIFIED_CONTENT_REVIEW")
    rows.sort(key=lambda x:(x["Expired"],x["ExpiresAt"],not x["ExactReferenceVerified"],
        len(x["IdenticalDigestArtifactIds"])!=1,not bool(x["AllTrackedReferenceCandidates"]),x["Id"]))
    d.update(PreviousClassificationArtifact=CLASSIFICATION[1],PreviousClassificationSha256=CLASSIFICATION[2],
        ExtendedTextFilesChecked=checked,ExplicitSkippedFormatCounts=skips,PriorReferencedRows=prior_ref,
        RowsWithAdditionalReferences=new_refs,AdditionalReferenceAppearances=changed,AllTrackedTextRootsIncluded=True,
        SizeCutoffApplied=False,NoNewMetadataEnumeration=True,ContentUniquenessCertified=False,
        ActualMigrationAuthorized=False)
    output(work/"extended-classification.json",d)
    print("EXTENDED_CLASSIFICATION",json.dumps({k:d[k] for k in ("Rows","ExtendedTextFilesChecked","ExplicitSkippedFormatCounts","PriorReferencedRows","RowsWithAdditionalReferences","AdditionalReferenceAppearances")}))
    path.unlink()
def numeric(v):return D(v)
def risk_book(book):
    # Original books have one full CLOSE_FILL per original position.
    # Do not silently apply the entry-life calculation to partial settlements.
    closes=[x for x in book["Fills"] if x["Kind"]=="CLOSE_FILL"]
    opened=[x for x in book["Fills"] if x["Kind"]=="OPEN_FILL"]
    need(all(x["Kind"] in ("CLOSE_FILL","OPEN_FILL") for x in book["Fills"]),"FROZEN_REDUCTION_SCOPE")
    close={(x["Id"],x["At"]):x for x in closes}
    op={x["Id"]:x for x in opened}
    need(len(close)==len(closes) and len(op)==len(opened),"FROZEN_FILL_IDENTITY")
    debts={x["Id"] for x in book.get("FundingDebts",[])}
    results=[]
    for f in book["Closed"]:
        pid=f["PositionId"];key=(pid,f["ClosedAt"]);x=close.pop(key)
        need(pid in op and f["CompletesRoundTrip"] and op[pid]["Units"]==x["Units"]==f["Units"],"FROZEN_FRAGMENT_VOLUME")
        need(x["ReservedRisk"]==op[pid]["ReservedRisk"],"FROZEN_ENTRY_RESERVE_IDENTITY")
        net=numeric(f["NetEur"]);reserve=numeric(x["ReservedRisk"])
        known=pid not in debts
        # The stored final closed fragment already includes all booked late funding.
        # At-fill net was not separately conserved for unresolved-at-fill rows.
        loss=max(D(0),-net) if known else None
        over=max(D(0),loss-reserve) if known else None
        results.append(dict(PositionId=pid,At=f["ClosedAt"],FinalKnown=known,FundingKnownAtFill=x["FundingReconciled"],
            NetFinal=net if known else None,Reserve=reserve,OverrunFinal=over,
            OverrunAtFill=over if known and x["FundingReconciled"] else None))
    need(not close,"FROZEN_CLOSE_ROSTER")
    peak=D(300);dd=D(0);missing=0
    for x in book["Curve"]:
        e=x["ConditionalEquityEur"]
        if e is None or not x["FundingKnown"]:missing+=1;continue
        e=numeric(e);peak=max(peak,e);dd=max(dd,1-e/peak)
    return dict(Policy=book["Policy"],Cost=book["Cost"],Segments=len(results),
        FinalKnown=sum(x["FinalKnown"] for x in results),FinalUnknown=sum(not x["FinalKnown"] for x in results),
        FinalOverrunCount=sum(x["OverrunFinal"] is not None and x["OverrunFinal"]>0 for x in results),
        FinalOverrunEur=sum((x["OverrunFinal"] for x in results if x["OverrunFinal"] is not None),D(0)),
        AtFillOverrunUnknown=sum(x["OverrunAtFill"] is None for x in results),
        KnownSamplePeakLowerEur=peak,KnownSampleDrawdownLower=dd,UnknownCurveClocks=missing,
        ContinuousPeakUpperEur=None,ContinuousDrawdownCertified=False,
        Results=results)
def risk_readback(work):
    all_books=[]
    for spec in SOURCES:
        path=work/("risk-"+str(spec[1])+".zip");download(spec,path)
        with zipfile.ZipFile(path) as z:
            names=z.namelist();need("SHA256SUMS" in names,"FROZEN_MANIFEST_MISSING")
            manifest={}
            for line in z.read("SHA256SUMS").decode().splitlines():
                digest,name=line.split(None,1);name=name.strip().removeprefix("./")
                need(re.fullmatch(r"[a-f0-9]{64}",digest) and name not in manifest and name in names,"FROZEN_MANIFEST_ENTRY")
                manifest[name]=digest
            for name,digest in manifest.items():
                with z.open(name) as f:need(hashlib.file_digest(f,"sha256").hexdigest()==digest,"FROZEN_MEMBER_SHA")
            books=[n for n in names if re.search(r"(?:^|/)book-[^/]+-S[02]\.json$",n)]
            need(bool(books) and all(n in manifest for n in books),"FROZEN_BOOK_ROSTER")
            for name in books:
                b=risk_book(read(z.read(name)));b.update(Artifact=spec[1],BookFile=name,OriginalZipSha256=spec[2]);all_books.append(b)
        path.unlink()
    output(work/"risk-readback.json",dict(Books=all_books,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,
        GlobalDrawdownCertified=False,FinalKnownPopulationOnly=True))
    for b in all_books:print("FROZEN_RISK",json.dumps({k:v for k,v in b.items() if k!="Results"},default=str,sort_keys=True))
def check():
    import tempfile
    with tempfile.TemporaryDirectory() as d:
        p=Path(d)/"large.txt";p.write_bytes(b"a"*(1024*1024-5)+b" 12345678901  9123456789012 ")
        assert index_ids(p,{12345678901,123456789012})=={12345678901}
    b={"Policy":"TEST","Cost":0,"Fills":[{"Id":"a","Kind":"OPEN_FILL","Units":2,"ReservedRisk":5},
        {"Id":"a","Kind":"CLOSE_FILL","At":2,"Units":2,"ReservedRisk":5,"FundingReconciled":False}],
        "Closed":[{"PositionId":"a","ClosedAt":2,"Units":2,"CompletesRoundTrip":True,"NetEur":-7}],
        "FundingDebts":[],"Curve":[{"ConditionalEquityEur":310,"FundingKnown":True},{"ConditionalEquityEur":None,"FundingKnown":False}]}
    r=risk_book(b);assert r["FinalOverrunEur"]==2 and r["AtFillOverrunUnknown"]==1 and r["ContinuousPeakUpperEur"] is None
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("mode",choices=["check","classification","risk"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.mode=="check":check()
    else:
        need(os.environ.get("GITHUB_REPOSITORY")==REPO,"REPO_SCOPE");v.work.mkdir(parents=True,exist_ok=True)
        (classification if v.mode=="classification" else risk_readback)(v.work)
