"""Persist newly integrated canonical SQLite partitions using existing sealed Actions custody.
No new physical storage architecture; immutable per-batch encrypted checkpoints.
Existing source archives are not deleted or transferred to another provider.
Retention remains bounded by GitHub Actions, not permanent storage.
"""
import argparse,hashlib,json,os,re,shutil,sqlite3,tempfile,time
from pathlib import Path
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_source_store as core
from .custody import seal_new,unseal_new
from .custody_new import derive_recipient
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/canonical-source-20261209-03.json")
SCHEMA="MXM_CANONICAL_PARTITION_CHECKPOINT_V1"
CHUNK=32*1024*1024
REPO="mariancradulescu/mxm-quant-cloud"
def file_sha(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def partition_target(root,row):
    name=row["Partition"]
    need(isinstance(name,str) and re.fullmatch(r"[a-f0-9]{64}",name) is not None,"CANONICAL_PARTITION_TARGET_ID")
    return Path(root)/(name+".sqlite3")
def require_partition_target(path,row):
    need(Path(path).name==partition_target(Path(path).parent,row).name,"CANONICAL_PARTITION_TARGET_NAME")
def verify_partition(path,row):
    require_partition_target(path,row)
    need(path.stat().st_size==row["Bytes"] and file_sha(path)==row["SHA256"],
        "CANONICAL_PARTITION_BYTE_IDENTITY")
    # Open read-only, not a reconstruction or a schema rewrite.
    db=sqlite3.connect(path.resolve().as_uri()+"?mode=ro",uri=True)
    try:
        need(db.execute("PRAGMA integrity_check").fetchall()==[("ok",)] and not db.execute("PRAGMA foreign_key_check").fetchall(),
            "CANONICAL_SQLITE_INTEGRITY")
        identity=db.execute("SELECT identity FROM domain").fetchall()
        need(len(identity)==1,"CANONICAL_PARTITION_DOMAIN")
        domain,day=json.loads(identity[0][0])
        need(core.digest(core.canon([domain,day]))==row["Partition"],"CANONICAL_PARTITION_NAME")
        p=core.Partition.__new__(core.Partition);p.db=db;p.domain=domain;p.day=day;p.compact=True
        need(p.restore_compact(row["Version"])==row["ProjectionSHA256"],"CANONICAL_PARTITION_VERSION_RESTORE")
        records=db.execute("SELECT COALESCE(SUM(o.records),0) FROM accessions a JOIN objects o ON o.sha=a.object_sha").fetchone()[0]
        need(records==row["ObservationRecords"],"CANONICAL_PARTITION_RESTORED_RECORDS")
    finally:db.close()
    need(file_sha(path)==row["SHA256"],"CANONICAL_READBACK_MUTATION")
def seal_store(root,summary,folder,key,run,stage,sources,parent,information_authority=None):
    folder.mkdir(mode=0o700,parents=True,exist_ok=False)
    public,fingerprint=derive_recipient(key)
    files=[];number=0
    for part in summary["PartitionReceipts"]:
        name=part["Partition"]
        need(re.fullmatch(r"[a-f0-9]{64}",name) is not None,"CANONICAL_PARTITION_NAME")
        path=root/(name+".sqlite3")
        row=dict(Partition=name,Bytes=path.stat().st_size,SHA256=file_sha(path),
            Version=part["CanonicalVersion"],ProjectionSHA256=part["ValuationProjectionSHA256"],
            ObservationRecords=part["ObservationRecords"])
        need(row["Bytes"]==part["PhysicalPartitionBytes"],"CANONICAL_PHYSICAL_SIZE")
        verify_partition(path,row)
        pieces=[];offset=0
        with path.open("rb") as f:
            while data:=f.read(CHUNK):
                cipher=seal_new(data,public,run);filename=f"part-{number:07}.sealed";number+=1
                (folder/filename).write_bytes(cipher)
                pieces.append(dict(File=filename,Offset=offset,Bytes=len(data),SHA256=core.digest(data),CipherSHA256=core.digest(cipher)))
                offset+=len(data)
        need(offset==row["Bytes"],"CANONICAL_PARTITION_SEAL_SIZE")
        row["Parts"]=pieces;files.append(row)
    need({f.name for f in root.glob("*.sqlite3")}=={x["Partition"]+".sqlite3" for x in files},
        "CANONICAL_SEAL_EXACT_ROSTER")
    manifest=dict(Schema=SCHEMA,RunId=run,Stage=stage,SourceArtifacts=sources,Parent=parent,
        AggregateManifestSHA256=summary["ManifestSHA256"],Partitions=files)
    # Optional encrypted source semantics travel with the existing checkpoint.
    # Old manifests and callers keep their exact previous representation.
    if information_authority is not None:
        manifest["InformationAuthority"]=information_authority
    cipher=seal_new(core.canon(manifest),public,run)
    (folder/"manifest.sealed").write_bytes(cipher)
    receipt=dict(Schema=SCHEMA,RunId=run,Stage=stage,ManifestCipherSHA256=core.digest(cipher),
        RecipientFingerprint=fingerprint,Partitions=len(files),Parts=number,PlainBytes=sum(x["Bytes"] for x in files),
        SourceArtifacts=sources,Parent=parent,SealedOnly=True,DurableCustodyQualified=False,
        PublicContainsRawRecords=False)
    write(folder/"receipt.json",receipt)
    return receipt
def restore_store(folder,dest,key,run,stage,expected_sources):
    public=read(folder/"receipt.json");cipher=(folder/"manifest.sealed").read_bytes()
    need(public["Schema"]==SCHEMA and public["RunId"]==run and public["Stage"]==stage and
        core.digest(cipher)==public["ManifestCipherSHA256"],"CANONICAL_CHECKPOINT_RECEIPT")
    _,fingerprint=derive_recipient(key);need(fingerprint==public["RecipientFingerprint"],"CANONICAL_RECIPIENT")
    manifest=json.loads(unseal_new(cipher,key,run))
    need(manifest["Schema"]==SCHEMA and manifest["RunId"]==run and manifest["Stage"]==stage and
        manifest["SourceArtifacts"]==public["SourceArtifacts"]==expected_sources and
        manifest["Parent"]==public["Parent"] and len(manifest["Partitions"])==public["Partitions"],
        "CANONICAL_CHECKPOINT_MANIFEST")
    rows=manifest["Partitions"];names={x["Partition"] for x in rows}
    need(len(names)==len(rows) and all(re.fullmatch(r"[a-f0-9]{64}",n) for n in names),"CANONICAL_CHECKPOINT_ROSTER")
    parts=[p["File"] for row in rows for p in row["Parts"]]
    need(len(parts)==len(set(parts))==public["Parts"] and all(re.fullmatch(r"part-\d{7}\.sealed",n) for n in parts) and
        {p.name for p in folder.iterdir()}==set(parts)|{"receipt.json","manifest.sealed"} and
        sum(row["Bytes"] for row in rows)==public["PlainBytes"],"CANONICAL_CHECKPOINT_FILE_ROSTER")
    dest.mkdir(mode=0o700,parents=True,exist_ok=False)
    for row in rows:
        path=dest/(row["Partition"]+".sqlite3");offset=0
        with path.open("xb") as f:
            for p in row["Parts"]:
                encrypted=(folder/p["File"]).read_bytes()
                need(core.digest(encrypted)==p["CipherSHA256"] and p["Offset"]==offset,"CANONICAL_CIPHER_PART")
                clear=unseal_new(encrypted,key,run)
                need(len(clear)==p["Bytes"] and core.digest(clear)==p["SHA256"],"CANONICAL_CLEAR_PART")
                f.write(clear);offset+=len(clear)
        verify_partition(path,row)
    return manifest
class IncrementalStore(ingest.Store):
    def __init__(self,root,prior=None,prior_dir=None):
        super().__init__(root,compact=True)
        self.prior={x["Partition"]:x for x in prior["Partitions"]} if prior else {}
        self.prior_dir=prior_dir;self.reused={}
    def add(self,domain,source,lane,lo,hi,available,complete,rows,width):
        for day in range(lo//core.DAY*core.DAY,hi//core.DAY*core.DAY+core.DAY,core.DAY):
            name=core.digest(core.canon([domain,day]))
            if name in self.prior and name not in self.reused:
                old=self.prior[name];target=self.root/(name+".sqlite3")
                need(not target.exists(),"CANONICAL_OVERLAP_PREEXISTING")
                shutil.copyfile(self.prior_dir/target.name,target);verify_partition(target,old)
                self.reused[name]=old
        super().add(domain,source,lane,lo,hi,available,complete,rows,width)
    def finish(self):
        result=super().finish()
        # Verify the exact previous roster/version even after new accessions.
        for name,old in self.reused.items():
            db=sqlite3.connect((self.root/(name+".sqlite3")).resolve().as_uri()+"?mode=ro",uri=True)
            try:
                domain,day=json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])
                p=core.Partition.__new__(core.Partition);p.db=db;p.domain=domain;p.day=day;p.compact=True
                need(p.restore_compact(old["Version"])==old["ProjectionSHA256"],"CANONICAL_PREVIOUS_VERSION_RESTORE")
            finally:db.close()
        result["PriorTouchedPartitions"]=len(self.reused)
        result["PriorTouchedObservations"]=sum(x["ObservationRecords"] for x in self.reused.values())
        return result
def overlay_checkpoints(first,first_dir,delta,delta_dir,dest):
    """Restore a logical union of immutable checkpoints, not just the delta.
    On an overlapping partition prove the older version still exists in the
    newer bytes before allowing it to replace the earlier physical partition.
    """
    base={row["Partition"]:row for row in first["Partitions"]}
    newer={row["Partition"]:row for row in delta["Partitions"]}
    need(len(base)==len(first["Partitions"]) and len(newer)==len(delta["Partitions"]),
        "CANONICAL_CHAIN_DUPLICATE_PARTITION")
    overlap=set(base)&set(newer)
    for name in sorted(overlap):
        old=base[name];new=newer[name];path=delta_dir/(name+".sqlite3")
        db=sqlite3.connect(path.resolve().as_uri()+"?mode=ro",uri=True)
        try:
            domain,day=json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])
            partition=core.Partition.__new__(core.Partition);partition.db=db
            partition.domain=domain;partition.day=day;partition.compact=True
            need(partition.restore_compact(old["Version"])==old["ProjectionSHA256"] and
                new["ObservationRecords"]>=old["ObservationRecords"],"CANONICAL_CHAIN_PARENT_VERSION")
        finally:db.close()
        verify_partition(path,new)
    dest.mkdir(mode=0o700,parents=True,exist_ok=False)
    combined=[]
    for name in sorted(set(base)|set(newer)):
        row=newer[name] if name in newer else base[name]
        directory=delta_dir if name in newer else first_dir
        target=dest/(name+".sqlite3")
        shutil.copyfile(directory/target.name,target);verify_partition(target,row)
        combined.append(row)
    need({x.name for x in dest.glob("*.sqlite3")}=={x["Partition"]+".sqlite3" for x in combined},
        "CANONICAL_CHAIN_LOGICAL_ROSTER")
    return combined,overlap

def chain_registration():
    p=read(Path("ops/canonical-source-20261210-04.json"))
    need(p==dict(Study="OWNER_CANONICAL_CHAIN_RESTORE_1",OriginalRun=48465931815,
        A=[16364340844,48465931815,"092f050f9ef8b784475ad8fc8a6b1288350d895b3cdc111016c5e1195aaa1eb0"],
        B=[16364262735,48465931815,"627eb0dbbdafb16ce20f93e2fabba7e0af24eab7e26669de3fff81eafcafc806"],
        Orders=0,BrokerRequests=0,CloudActivated=False),"CANONICAL_CHAIN_REGISTRATION")
    return p

def restore_chain(p,work,out):
    owner_scope();reg=chain_registration();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    run=str(reg["OriginalRun"]);a_dir=work/"a";b_dir=work/"b"
    for label in ("A","B"):
        ingest.verified_download(*reg[label],work/("sealed-"+label))
    first=restore_store(work/"sealed-A",a_dir,key,run,"A",[x["Protected"][0] for x in p["WeekSources"][:2]])
    delta=restore_store(work/"sealed-B",b_dir,key,run,"B",[x["Protected"][0] for x in p["WeekSources"][2:]])
    a_id,a_run,a_sha=reg["A"]
    need(first["Parent"] is None and delta["Parent"]==dict(Artifact=a_id,Run=a_run,SHA256=a_sha),
        "CANONICAL_CHAIN_PARENT_BINDING")
    combined,overlap=overlay_checkpoints(first,a_dir,delta,b_dir,work/"logical")
    first_records=sum(x["ObservationRecords"] for x in first["Partitions"])
    delta_records=sum(x["ObservationRecords"] for x in delta["Partitions"])
    repeated=sum(x["ObservationRecords"] for x in first["Partitions"] if x["Partition"] in overlap)
    records=sum(x["ObservationRecords"] for x in combined)
    need(records==first_records+delta_records-repeated,"CANONICAL_CHAIN_RECORD_RECONCILIATION")
    # Observation records retain original accessions; do not claim unique ticks.
    identity=[{k:x[k] for k in ("Partition","Bytes","SHA256","Version","ProjectionSHA256","ObservationRecords")} for x in combined]
    write(out/"summary.json",dict(Study=reg["Study"],OriginalRun=reg["OriginalRun"],A=reg["A"],B=reg["B"],
        LogicalManifestSHA256=core.digest(core.canon(identity)),LogicalPartitions=len(combined),
        OverlappingPartitions=len(overlap),PriorVersionProofs=len(overlap),ObservationRecords=records,
        FirstObservationRecords=first_records,DeltaObservationRecords=delta_records,
        AncestorObservationsIncludedInDelta=repeated,PlainBytes=sum(x["Bytes"] for x in combined),
        ExactLogicalUnionRestored=True,PriorSourcesReprocessed=0,GlobalCrossBatchDeduplicationCertified=False,
        DurableCustodyQualified=False,Orders=0,BrokerRequests=0,CloudActivated=False))

def increment_c_registration():
    c=read(Path("ops/canonical-source-20261210-05.json"));prior=read(REG)
    need(c["Study"]=="OWNER_CANONICAL_CHAIN_INCREMENT_C_1" and c["Orders"]==c["BrokerRequests"]==0 and
        not c["CloudActivated"] and c["ParentObservationRecords"]==84035284 and
        c["ParentLogicalManifestSha256"]=="d5b8bfd83516ad2b37c7ac746419f2c58f22376bbe948a0ea40343958985eb2f" and
        [s["Protected"][0] for s in c["WeekSources"]]==[16338407207,16367562633,16369863316,16374896807] and
        not ({s["Protected"][0] for s in prior["WeekSources"]}&{s["Protected"][0] for s in c["WeekSources"]}),
        "CANONICAL_C_REGISTRATION")
    return c

def increment_c(p,work,out):
    owner_scope();reg=increment_c_registration();chain=chain_registration();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    run=os.environ["GITHUB_RUN_ID"];oldrun=str(chain["OriginalRun"])
    work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    ingest.verified_download(*reg["ParentReadback"],work/"parent-proof")
    proof=read(work/"parent-proof"/"summary.json")
    need(proof["ExactLogicalUnionRestored"] and proof["LogicalManifestSHA256"]==reg["ParentLogicalManifestSha256"] and
        proof["ObservationRecords"]==reg["ParentObservationRecords"] and proof["A"]==chain["A"] and proof["B"]==chain["B"],
        "CANONICAL_C_PARENT_PROOF")
    for label in ("A","B"):ingest.verified_download(*chain[label],work/("sealed-"+label))
    first=restore_store(work/"sealed-A",work/"a",key,oldrun,"A",[x["Protected"][0] for x in p["WeekSources"][:2]])
    delta=restore_store(work/"sealed-B",work/"b",key,oldrun,"B",[x["Protected"][0] for x in p["WeekSources"][2:]])
    aid,arun,asha=chain["A"]
    need(first["Parent"] is None and delta["Parent"]==dict(Artifact=aid,Run=arun,SHA256=asha),
        "CANONICAL_C_PARENT_CHAIN")
    combined,overlap=overlay_checkpoints(first,work/"a",delta,work/"b",work/"logical")
    identity=[{k:x[k] for k in ("Partition","Bytes","SHA256","Version","ProjectionSHA256","ObservationRecords")} for x in combined]
    need(core.digest(core.canon(identity))==reg["ParentLogicalManifestSha256"] and
        sum(x["ObservationRecords"] for x in combined)==reg["ParentObservationRecords"],"CANONICAL_C_LOGICAL_PARENT")
    for name in ("sealed-A","sealed-B","a","b"):shutil.rmtree(work/name)
    parent=dict(A=chain["A"],B=chain["B"],LogicalManifestSHA256=reg["ParentLogicalManifestSha256"],
        Proof=reg["ParentReadback"])
    store=IncrementalStore(work/"partitions",dict(Partitions=combined),work/"logical")
    sources=[]
    for s in reg["WeekSources"]:
        a=ingest.week_source(s,store,work,key);sources.append(a)
        print("CANONICAL_C_NEW_ACCESSION",a["Artifact"],a["Ticks"],flush=True)
    summary=store.finish();expected=sum(a["Ticks"] for a in sources)
    actual=sum(v["ObservationRecords"] for k,v in summary["BySemantic"].items() if k.startswith("TICK_"))
    need(expected+summary["PriorTouchedObservations"]==actual,"CANONICAL_C_NEW_RECORD_RECONCILIATION")
    ids=[x["Protected"][0] for x in reg["WeekSources"]]
    receipt=seal_store(store.root,summary,out/"sealed",key,run,"C",ids,parent)
    touched=[{k:x[k] for k in ("Partition","Version","ProjectionSHA256","ObservationRecords")} for x in store.reused.values()]
    summary.update(Study=reg["Study"],Stage="C",Sources=sources,NewAcceptedTicks=expected,
        Parent=parent,ParentTouchedVersions=touched,ParentLogicalRecords=reg["ParentObservationRecords"],
        LogicalRecordsAfter=reg["ParentObservationRecords"]+expected,CheckpointReceipt=receipt,
        PriorSourcesReprocessed=0,GlobalCrossBatchDeduplicationCertified=False,DurableCustodyQualified=False,
        Orders=0,BrokerRequests=0,CloudActivated=False,PublicContainsRawRecords=False)
    write(out/"summary.json",summary)

def restore_c(work,out,artifact,digest,aggregate,aggregate_digest):
    owner_scope();reg=increment_c_registration();run=os.environ["GITHUB_RUN_ID"]
    work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    for i,h in ((artifact,digest),(aggregate,aggregate_digest)):
        need(i.isdecimal() and re.fullmatch(r"[a-f0-9]{64}",h.removeprefix("sha256:")),"CANONICAL_C_ARTIFACT_ID")
    ingest.verified_download(int(artifact),int(run),digest.removeprefix("sha256:"),work/"sealed")
    ingest.verified_download(int(aggregate),int(run),aggregate_digest.removeprefix("sha256:"),work/"aggregate")
    report=read(work/"aggregate"/"summary.json")
    ids=[x["Protected"][0] for x in reg["WeekSources"]]
    m=restore_store(work/"sealed",work/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),run,"C",ids)
    need(m["Parent"]==report["Parent"] and m["Parent"]["LogicalManifestSHA256"]==reg["ParentLogicalManifestSha256"] and
        m["AggregateManifestSHA256"]==report["ManifestSHA256"],"CANONICAL_C_RESTORE_BINDING")
    for row in report["ParentTouchedVersions"]:
        with sqlite3.connect((work/"restored"/(row["Partition"]+".sqlite3")).resolve().as_uri()+"?mode=ro",uri=True) as db:
            domain,day=json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])
            p=core.Partition.__new__(core.Partition);p.db=db;p.domain=domain;p.day=day;p.compact=True
            need(p.restore_compact(row["Version"])==row["ProjectionSHA256"],"CANONICAL_C_RESTORED_ANCESTOR")
    records=sum(x["ObservationRecords"] for x in m["Partitions"]);ancestors=sum(x["ObservationRecords"] for x in report["ParentTouchedVersions"])
    need(records-ancestors==report["NewAcceptedTicks"] and
        report["LogicalRecordsAfter"]==reg["ParentObservationRecords"]+records-ancestors,"CANONICAL_C_RESTORE_RECORDS")
    write(out/"summary.json",dict(Study=reg["Study"],Stage="C",Artifact=int(artifact),SHA256=digest.removeprefix("sha256:"),
        Parent=m["Parent"],Partitions=len(m["Partitions"]),NewAcceptedTicks=records-ancestors,
        ParentLogicalRecords=reg["ParentObservationRecords"],LogicalRecordsAfter=report["LogicalRecordsAfter"],
        ExactPartitionRestore=True,PriorVersionProofs=len(report["ParentTouchedVersions"]),PriorSourcesReprocessed=0,
        GlobalCrossBatchDeduplicationCertified=False,DurableCustodyQualified=False,Orders=0,BrokerRequests=0,CloudActivated=False))

def check():
    p=read(REG);ingest.check()
    need(p["Study"]=="OWNER_CANONICAL_CHECKPOINT_07_10_1" and p["PriorReadbackRun"]==48343267900 and
        [s["Shard"] for s in p["WeekSources"]]==[7,8,9,10] and p["Orders"]==p["BrokerRequests"]==0 and
        not p["CloudActivated"] and len({s["Protected"][0] for s in p["WeekSources"]})==4,"CANONICAL_CHECKPOINT_SCOPE")
    from cryptography.hazmat.primitives.asymmetric import rsa
    from cryptography.hazmat.primitives import serialization
    key=rsa.generate_private_key(public_exponent=65537,key_size=2048).private_bytes(
        serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp);domain=dict(Semantic="SYNTHETIC")
        a=IncrementalStore(root/"a");a.add(domain,dict(Source="a"),"A",1,3,4,True,[(1,10),(1,10),(2,20)],2)
        first=a.finish();seal_store(a.root,first,root/"sealed",key,"1","A",[1],None)
        prior=restore_store(root/"sealed",root/"restored",key,"1","A",[1])
        b=IncrementalStore(root/"b",prior,root/"restored")
        b.add(domain,dict(Source="b"),"B",2,4,5,True,[(2,20),(3,21)],2)
        second=b.finish()
        need(second["PriorTouchedPartitions"]==1 and second["PriorTouchedObservations"]==3 and
            second["BySemantic"]["SYNTHETIC"]["ObservationRecords"]==5,"CANONICAL_INCREMENT_RESTORED_ORACLE")
        original=prior["Partitions"][0];verify_partition(root/"restored"/(original["Partition"]+".sqlite3"),original)
        seal_store(b.root,second,root/"sealed-b",key,"1","B",[2],dict(Artifact=1,Run=1,SHA256="a"*64))
        delta=restore_store(root/"sealed-b",root/"restored-b",key,"1","B",[2])
        union,overlap=overlay_checkpoints(prior,root/"restored",delta,root/"restored-b",root/"logical")
        need(len(union)==len(overlap)==1 and union[0]["ObservationRecords"]==5,
            "CANONICAL_CHAIN_OVERLAP_ORACLE")
        c=IncrementalStore(root/"c");c.add(dict(Semantic="OTHER"),dict(Source="c"),"C",1,3,4,True,[(1,12)],2)
        third=c.finish();seal_store(c.root,third,root/"sealed-c",key,"1","C",[3],None)
        disjoint=restore_store(root/"sealed-c",root/"restored-c",key,"1","C",[3])
        union,overlap=overlay_checkpoints(prior,root/"restored",disjoint,root/"restored-c",root/"logical-disjoint")
        need(len(union)==2 and not overlap and sum(x["ObservationRecords"] for x in union)==4,
            "CANONICAL_CHAIN_DISJOINT_ORACLE")
    return p
def owner_scope():
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and not any(os.environ.get(k) for k in
        ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLIENT_SECRET","R3_CTRADER_CLI_PASSWORD")),
        "CANONICAL_CHECKPOINT_OWNER_SCOPE")
def fetch_prior(work,id,digest):
    run=os.environ["GITHUB_RUN_ID"];digest=digest.removeprefix("sha256:")
    need(id.isdecimal() and re.fullmatch(r"[a-f0-9]{64}",digest) is not None,"CANONICAL_PARENT_ARTIFACT")
    folder=work/"sealed-prior";ingest.verified_download(int(id),int(run),digest,folder)
    return folder,dict(Artifact=int(id),Run=int(run),SHA256=digest)
def run_stage(p,stage,work,out,prior_id=None,prior_sha=None):
    owner_scope();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();run=os.environ["GITHUB_RUN_ID"]
    work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    previous=None;parent=None;prior_dir=work/"restored-prior"
    if stage=="B":
        folder,parent=fetch_prior(work,prior_id,prior_sha)
        previous=restore_store(folder,prior_dir,key,run,"A",[x["Protected"][0] for x in p["WeekSources"][:2]])
        need(previous["Parent"] is None,"CANONICAL_FIRST_CHECKPOINT_PARENT")
        shutil.rmtree(folder)
    specs=p["WeekSources"][:2] if stage=="A" else p["WeekSources"][2:]
    start=time.monotonic();store=IncrementalStore(work/"partitions",previous,prior_dir)
    sources=[ingest.week_source(s,store,work,key) for s in specs]
    result=store.finish();expected=sum(a["Ticks"] for a in sources)
    actual=sum(v["ObservationRecords"] for k,v in result["BySemantic"].items() if k.startswith("TICK_"))
    need(expected+result["PriorTouchedObservations"]==actual,"CANONICAL_INCREMENT_NEW_RECORDS")
    ids=[x["Protected"][0] for x in specs]
    receipt=seal_store(store.root,result,out/"sealed",key,run,stage,ids,parent)
    # Earlier sources remain intact. No old source packet replay.
    result.update(Stage=stage,Study=p["Study"],Sources=sources,NewAcceptedTicks=expected,
        PriorPartitionBytesRestored=previous is not None,PriorPartitionsRestored=len(previous["Partitions"]) if previous else 0,
        PriorPartitionBytesRestoredCount=sum(x["Bytes"] for x in previous["Partitions"]) if previous else 0,
        PriorSourcesReprocessed=0,Parent=parent,CheckpointReceipt=receipt,
        WallSeconds=round(time.monotonic()-start,3),GlobalCrossBatchDeduplicationCertified=False,
        CanonicalStoreLifetime="SEALED_ACTIONS_CHECKPOINT_RETENTION_BOUNDED",DurableCustodyQualified=False,
        OriginalArchivesUnchanged=True,Orders=0,BrokerRequests=0,CloudActivated=False,PublicContainsRawRecords=False)
    write(out/"summary.json",result)
def final_restore(p,work,out,prior_id,prior_sha,first_id,first_sha):
    owner_scope();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();run=os.environ["GITHUB_RUN_ID"]
    work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    folder,artifact=fetch_prior(work,prior_id,prior_sha)
    m=restore_store(folder,work/"restored",key,run,"B",[x["Protected"][0] for x in p["WeekSources"][2:]])
    need(m["Parent"]==dict(Artifact=int(first_id),Run=int(run),SHA256=first_sha.removeprefix("sha256:")),"CANONICAL_FINAL_PARENT")
    write(out/"summary.json",dict(Artifact=artifact,Parent=m["Parent"],ExactPartitionRestore=True,
        Partitions=len(m["Partitions"]),PlainBytes=sum(x["Bytes"] for x in m["Partitions"]),
        ObservationRecords=sum(x["ObservationRecords"] for x in m["Partitions"]),
        PriorSourcesReprocessed=0,DistinctRunnerRestore=True,GlobalCrossBatchDeduplicationCertified=False,
        DurableCustodyQualified=False,Orders=0,BrokerRequests=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","A","B","restore","chain","C","restore-C"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path)
    a.add_argument("--prior-id");a.add_argument("--prior-sha");a.add_argument("--first-id");a.add_argument("--first-sha");v=a.parse_args()
    p=check()
    if v.stage=="restore":final_restore(p,v.work,v.out,v.prior_id,v.prior_sha,v.first_id,v.first_sha)
    elif v.stage=="chain":restore_chain(p,v.work,v.out)
    elif v.stage=="C":increment_c(p,v.work,v.out)
    elif v.stage=="restore-C":restore_c(v.work,v.out,v.prior_id,v.prior_sha,v.first_id,v.first_sha)
    elif v.stage!="check":run_stage(p,v.stage,v.work,v.out,v.prior_id,v.prior_sha)
