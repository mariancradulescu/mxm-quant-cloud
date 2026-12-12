"""Incrementally incorporate the later official annual campaign and accepted probe checkpoint.
Only intersecting parent partitions are decrypted and restored. All original accession
identities, multiplicities and prior versions survive. This is not a market event-uniqueness claim.
"""
import argparse,json,os,re,shutil,sqlite3,tempfile,time
from pathlib import Path
from . import owner_canonical_partition_checkpoint as cp
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_source_store as core
from .custody import unseal_new
from .custody_new import derive_recipient
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write

REG=Path("ops/canonical-source-20261211-07.json")
STUDY="OWNER_CANONICAL_SELECTIVE_ANNUAL_CONTINUATION_1"
STAGES=("D","E","F")
def registered():
    p=read(REG)
    old=read(Path("ops/canonical-source-20261210-06.json"))
    probe=read(Path("ops/annual-probe-reconciliation-20261210.json"))
    rows=[s for stage in p["Stages"] for s in stage["WeekSources"]]
    need(p["Study"]==STUDY and p["ParentLogicalRecords"]==old["AcceptedLogicalObservationRecords"]==178313012 and
        p["ParentStages"]==["A","B","C"] and p["Supplement"]==[16437815231,48612667405,
        "c6a3775da5c9e64caaa53b96fbf2800030aa2d4be7163bc5821ec8e9bb3b160e"] and
        p["SupplementPublic"]==[16436952894,48612667405,"0d72b1a74c98d4d3fee9b1bc4516fb3b1fa5bbb764de5bf2e63559108ee30aac"] and
        p["SupplementRecords"]==36729 and p["SupplementAccessions"]==348 and
        [s["Stage"] for s in p["Stages"]]==list(STAGES) and [len(s["WeekSources"]) for s in p["Stages"]]==[4,4,4] and
        [s["Shard"] for s in rows]==list(range(12)) and len({s["Protected"][0] for s in rows})==12 and
        all(s["Study"]=="OWNER_ANNUAL_VIEW_CAMPAIGN_1" and all(s[k][1]==48492022124 for k in ("Protected","Public","Plan")) for s in rows) and
        [s["Public"] for s in rows]==[[s["Artifact"],s["Run"],s["Sha256"]] for s in probe["CampaignSummaries"]] and
        p["OriginalSourcesReprocessed"]==p["BrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["GlobalDistinctTickEventsCertified"] and not p["AnnualEconomicQualification"],
        "ANNUAL_SELECTIVE_REGISTRATION")
    return p

def read_manifest(folder,key,run,stage,expected_sources):
    public=read(folder/"receipt.json");cipher=(folder/"manifest.sealed").read_bytes()
    need(public["Schema"]==cp.SCHEMA and public["RunId"]==run and public["Stage"]==stage and
        core.digest(cipher)==public["ManifestCipherSHA256"],"ANNUAL_SELECTIVE_RECEIPT")
    _,fingerprint=derive_recipient(key);need(fingerprint==public["RecipientFingerprint"],"ANNUAL_SELECTIVE_RECIPIENT")
    m=json.loads(unseal_new(cipher,key,run));rows=m["Partitions"]
    need(m["Schema"]==cp.SCHEMA and m["RunId"]==run and m["Stage"]==stage and
        m["SourceArtifacts"]==public["SourceArtifacts"]==expected_sources and m["Parent"]==public["Parent"] and
        len(rows)==public["Partitions"],"ANNUAL_SELECTIVE_MANIFEST")
    names={r["Partition"] for r in rows}
    pieces=[x["File"] for r in rows for x in r["Parts"]]
    need(len(names)==len(rows) and all(re.fullmatch(r"[a-f0-9]{64}",n) for n in names) and
        len(pieces)==len(set(pieces))==public["Parts"] and all(re.fullmatch(r"part-\d{7}\.sealed",n) for n in pieces) and
        {x.name for x in folder.iterdir()}==set(pieces)|{"receipt.json","manifest.sealed"} and
        sum(x["Bytes"] for x in rows)==public["PlainBytes"],"ANNUAL_SELECTIVE_ROSTER")
    return m

def restore_part(folder,row,key,run,target):
    cp.require_partition_target(target,row)
    offset=0
    with target.open("xb") as f:
        for p in row["Parts"]:
            encrypted=(folder/p["File"]).read_bytes()
            need(core.digest(encrypted)==p["CipherSHA256"] and p["Offset"]==offset,"ANNUAL_SELECTIVE_CIPHER_PART")
            clear=unseal_new(encrypted,key,run)
            need(len(clear)==p["Bytes"] and core.digest(clear)==p["SHA256"],"ANNUAL_SELECTIVE_CLEAR_PART")
            f.write(clear);offset+=len(clear)
    need(offset==row["Bytes"],"ANNUAL_SELECTIVE_PART_SIZE")
    cp.verify_partition(target,row)

def verify_ancestors(path,rows):
    with sqlite3.connect(path.resolve().as_uri()+"?mode=ro",uri=True) as db:
        domain,day=json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])
        part=core.Partition.__new__(core.Partition);part.db=db;part.domain=domain;part.day=day;part.compact=True
        for row in rows:
            need(part.restore_compact(row["Version"])==row["ProjectionSHA256"],"ANNUAL_SELECTIVE_ANCESTOR_VERSION")

def identity(rows):
    return core.digest(core.canon([{k:r[k] for k in ("Partition","Bytes","SHA256","Version","ProjectionSHA256","ObservationRecords")}
        for r in sorted(rows,key=lambda x:x["Partition"])]))

class Parents:
    def __init__(self):self.rows={};self.pins=[]
    def add(self,folder,manifest,pin):
        self.pins.append(pin)
        for row in manifest["Partitions"]:
            history=self.rows.setdefault(row["Partition"],[])
            need(not history or row["ObservationRecords"]>=history[-1][0]["ObservationRecords"],
                "ANNUAL_SELECTIVE_MONOTONIC_ACCESSIONS")
            history.append((row,folder,manifest["RunId"]))
    def latest(self):return [h[-1][0] for h in self.rows.values()]
    def logical(self):return identity(self.latest())
    def records(self):return sum(r["ObservationRecords"] for r in self.latest())

class SelectiveStore(ingest.Store):
    def __init__(self,root,parents,key):
        super().__init__(root,compact=True);self.parents=parents;self.key=key;self.reused={}
    def ensure(self,domain,day):
        name=core.digest(core.canon([domain,day]));history=self.parents.rows.get(name)
        if history and name not in self.reused:
            row,folder,run=history[-1];target=self.root/(name+".sqlite3")
            need(not target.exists(),"ANNUAL_SELECTIVE_OVERLAP_PREEXISTING")
            restore_part(folder,row,self.key,run,target)
            verify_ancestors(target,[x[0] for x in history[:-1]])
            self.reused[name]=row
        return name
    def add(self,domain,source,lane,lo,hi,available,complete,rows,width):
        for day in range(lo//core.DAY*core.DAY,hi//core.DAY*core.DAY+core.DAY,core.DAY):
            self.ensure(domain,day)
        super().add(domain,source,lane,lo,hi,available,complete,rows,width)
    def append_partition(self,path,row):
        # The supplement is an already verified native checkpoint. Transfer
        # exact accessions, including source ordinal maps; do not re-collect
        # or re-decode original broker packets.
        with sqlite3.connect(path.resolve().as_uri()+"?mode=ro",uri=True) as db:
            domain,day=json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])
            name=self.ensure(domain,day);need(name==row["Partition"],"ANNUAL_SUPPLEMENT_PARTITION_IDENTITY")
            self.domains[name]=(domain,day)
            src=core.Partition.__new__(core.Partition);src.db=db;src.domain=domain;src.day=day;src.compact=True
            dest=core.Partition(self.root,domain,day,compact=True)
            count=new=records=added=0
            try:
                for sid,source,lane,lo,hi,av,complete,width,n in db.execute(
                    "SELECT a.id,a.source,a.lane,a.lo,a.hi,a.available,a.complete,o.width,o.records FROM accessions a JOIN objects o ON a.object_sha=o.sha ORDER BY a.id"):
                    values=src.read(sid);need(len(values)==n,"ANNUAL_SUPPLEMENT_COUNT")
                    inserted=dest.add(json.loads(source),lane,lo,hi,av,bool(complete),values,width)
                    need(dest.read(sid)==values,"ANNUAL_SUPPLEMENT_EXACT_ORDER")
                    count+=1;records+=n;new+=int(inserted);added+=n if inserted else 0
            finally:dest.close()
        need(records==row["ObservationRecords"],"ANNUAL_SUPPLEMENT_RECORDS")
        return count,new,records,added
    def finish(self):
        result=super().finish()
        for name in self.reused:
            verify_ancestors(self.root/(name+".sqlite3"),[x[0] for x in self.parents.rows[name]])
        result["PriorTouchedPartitions"]=len(self.reused)
        result["PriorTouchedObservations"]=sum(x["ObservationRecords"] for x in self.reused.values())
        result["PriorRestoredBytes"]=sum(x["Bytes"] for x in self.reused.values())
        return result

def source_ids(p,stage):
    rows=next(x["WeekSources"] for x in p["Stages"] if x["Stage"]==stage)
    return ([p["Supplement"][0]] if stage=="D" else [])+[x["Protected"][0] for x in rows]

def load_parents(p,work,key,previous):
    parents=Parents();chain=cp.chain_registration();c=cp.increment_c_registration();ab=read(cp.REG)
    durable=read(Path("ops/canonical-source-20261210-06.json"))
    for label,artifact,run,size,digest in durable["Checkpoints"]:
        pin=[artifact,run,digest];folder=work/("parent-"+label);ingest.verified_download(*pin,folder)
        ids=[x["Protected"][0] for x in (ab["WeekSources"][:2] if label=="A" else ab["WeekSources"][2:] if label=="B" else c["WeekSources"])]
        m=read_manifest(folder,key,str(run),label,ids)
        if label=="A":need(m["Parent"] is None,"ANNUAL_PARENT_A")
        if label=="B":
            aid,arun,asha=chain["A"];need(m["Parent"]==dict(Artifact=aid,Run=arun,SHA256=asha),"ANNUAL_PARENT_B")
        if label=="C":
            need(parents.records()==c["ParentObservationRecords"] and parents.logical()==c["ParentLogicalManifestSha256"] and
                m["Parent"]==dict(A=chain["A"],B=chain["B"],LogicalManifestSHA256=c["ParentLogicalManifestSha256"],
                Proof=c["ParentReadback"]),"ANNUAL_PARENT_C")
        parents.add(folder,m,pin)
    need(parents.records()==p["ParentLogicalRecords"],"ANNUAL_ACCEPTED_ABC_RECORDS")
    for label,artifact,digest in previous:
        run=int(os.environ["GITHUB_RUN_ID"]);pin=[artifact,run,digest]
        folder=work/("parent-"+label);ingest.verified_download(*pin,folder)
        m=read_manifest(folder,key,str(run),label,source_ids(p,label))
        need(m["Parent"]==dict(PriorCheckpoints=parents.pins,LogicalManifestSHA256=parents.logical(),
            LogicalRecords=parents.records()),"ANNUAL_CONTINUATION_CHAIN")
        parents.add(folder,m,pin)
    return parents

def integrate(stage,work,out,previous):
    cp.owner_scope();p=registered();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();run=os.environ["GITHUB_RUN_ID"]
    need([x[0] for x in previous]==list(STAGES[:STAGES.index(stage)]),"ANNUAL_REQUIRED_PREDECESSORS")
    work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    start=time.monotonic();parents=load_parents(p,work,key,previous)
    store=SelectiveStore(work/"partitions",parents,key)
    supp=dict(Accessions=0,NewAccessions=0,Records=0,NewRecords=0)
    if stage=="D":
        probe=read(Path("ops/annual-probe-reconciliation-20261210.json"))
        ingest.verified_download(*p["Supplement"],work/"supplement")
        ingest.verified_download(*p["SupplementPublic"],work/"supplement-public")
        proof=read(work/"supplement-public"/"raw-integration.json")
        need(proof["AnnualOriginalTerminalAccessions"]==p["SupplementAccessions"] and proof["ExistingPacketCanonicalIntegrationComplete"] and
            proof["SourceBrokerRequests"]==proof["Orders"]==0 and not proof["CloudActivated"],"ANNUAL_SUPPLEMENT_ORIGINAL_PROOF")
        m=cp.restore_store(work/"supplement",work/"supplement-clear",key,str(p["Supplement"][1]),"ANNUAL_PROBES",
            [x["Protected"][0] for x in probe["ProbeSources"]])
        need(m["AggregateManifestSHA256"]==proof["Canonical"]["ManifestSHA256"],"ANNUAL_SUPPLEMENT_ORIGINAL_MANIFEST")
        for row in m["Partitions"]:
            for name,value in zip(supp,store.append_partition(work/"supplement-clear"/(row["Partition"]+".sqlite3"),row)):
                supp[name]+=value
        need(supp["Records"]==p["SupplementRecords"] and supp["Accessions"]==p["SupplementAccessions"],"ANNUAL_SUPPLEMENT_EXACT_POPULATION")
        shutil.rmtree(work/"supplement");shutil.rmtree(work/"supplement-clear");shutil.rmtree(work/"supplement-public")
    rows=next(x["WeekSources"] for x in p["Stages"] if x["Stage"]==stage)
    sources=[]
    for spec in rows:
        result=ingest.week_source(spec,store,work,key);sources.append(result)
        print("ANNUAL_SELECTIVE_NEW_SOURCE",stage,result["Artifact"],result["Ticks"],flush=True)
    s=store.finish();new=sum(x["Ticks"] for x in sources)+supp["NewRecords"]
    actual=sum(v["ObservationRecords"] for k,v in s["BySemantic"].items() if k.startswith("TICK_"))
    need(actual==s["PriorTouchedObservations"]+new,"ANNUAL_SELECTIVE_NEW_RECORD_RECONCILIATION")
    parent=dict(PriorCheckpoints=parents.pins,LogicalManifestSHA256=parents.logical(),LogicalRecords=parents.records())
    receipt=cp.seal_store(store.root,s,out/"sealed",key,run,stage,source_ids(p,stage),parent)
    m=read_manifest(out/"sealed",key,run,stage,source_ids(p,stage))
    need(m["AggregateManifestSHA256"]==s["ManifestSHA256"],"ANNUAL_NEW_SEALED_MANIFEST")
    logical={r["Partition"]:r for r in parents.latest()};logical.update({r["Partition"]:r for r in m["Partitions"]})
    need(sum(r["ObservationRecords"] for r in logical.values())==parents.records()+new,"ANNUAL_LOGICAL_NEW_RECORD_RECONCILIATION")
    write(out/"summary.json",dict(Study=STUDY,Stage=stage,Run=run,Revision=os.environ["GITHUB_SHA"],Sources=sources,
        Supplement=supp,Parent=parent,NewAcceptedRecords=new,LogicalRecordsAfter=parents.records()+new,
        LogicalManifestSHA256=identity(logical.values()),LogicalPartitions=len(logical),ChangedPartitionSummary=s,
        CheckpointReceipt=receipt,PriorPartitionsAvailable=len(parents.rows),PriorPartitionsRestored=len(store.reused),
        PriorRestoredBytes=s["PriorRestoredBytes"],PriorSourcesReprocessed=0,UntouchedPriorPartitionsNotDecrypted=True,
        ObservedWallSeconds=round(time.monotonic()-start,3),DistinctRunnerFullRestoreCertified=False,
        AllLaterCampaignShardsIntegrated=stage=="F",EntireAnnualEstateUnionCertified=False,
        GlobalDistinctTickEventsCertified=False,AnnualEconomicQualification=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))

def check():
    registered()
    from cryptography.hazmat.primitives.asymmetric import rsa
    from cryptography.hazmat.primitives import serialization
    key=rsa.generate_private_key(public_exponent=65537,key_size=2048).private_bytes(
        serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp);a=dict(Semantic="TICK_BID");b=dict(Semantic="TICK_ASK")
        original=ingest.Store(root/"original",compact=True)
        original.add(a,dict(Source="a"),"A",1,3,4,True,[(1,10),(1,10),(2,20)],2)
        original.add(b,dict(Source="b"),"A",1,3,4,True,[(1,12)],2)
        summary=original.finish();cp.seal_store(original.root,summary,root/"sealed",key,"1","A",[1],None)
        m=read_manifest(root/"sealed",key,"1","A",[1]);parents=Parents();parents.add(root/"sealed",m,[1,1,"a"*64])
        store=SelectiveStore(root/"delta",parents,key)
        store.add(a,dict(Source="c"),"B",2,4,5,True,[(2,20),(3,21)],2)
        s=store.finish()
        need(parents.records()==4 and s["PriorTouchedPartitions"]==1 and s["PriorTouchedObservations"]==3 and
            s["BySemantic"]["TICK_BID"]["ObservationRecords"]==5 and len(list(store.root.glob("*.sqlite3")))==1,
            "ANNUAL_SELECTIVE_LAZY_OVERLAP_ORACLE")
        supplement=ingest.Store(root/"probe",compact=True)
        supplement.add(a,dict(Source="p"),"P",2,4,5,True,[(2,20),(4,22)],2)
        sp=supplement.finish()["PartitionReceipts"][0]
        other=SelectiveStore(root/"with-supplement",parents,key)
        # Exact identity replay is idempotent and preserves source metadata.
        path=supplement.root/(sp["Partition"]+".sqlite3")
        row=dict(Partition=sp["Partition"],ObservationRecords=sp["ObservationRecords"])
        need(other.append_partition(path,row)==(1,1,2,2) and other.append_partition(path,row)==(1,0,2,0),
            "ANNUAL_SELECTIVE_SUPPLEMENT_IDENTITY_ORACLE")
        need(other.finish()["BySemantic"]["TICK_BID"]["ObservationRecords"]==5,"ANNUAL_SELECTIVE_SUPPLEMENT_UNION_ORACLE")
    print("ANNUAL_SELECTIVE_SYNTHETIC_LAZY_RESTORE_AND_SUPPLEMENT_SUCCESS",flush=True)
def parse_previous(s):
    label,artifact,digest=s.split(",");need(label in STAGES and artifact.isdecimal() and
        re.fullmatch(r"[a-f0-9]{64}",digest.removeprefix("sha256:")) is not None,"ANNUAL_PRIOR_PIN")
    return label,int(artifact),digest.removeprefix("sha256:")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check",*STAGES]);a.add_argument("--work",type=Path)
    a.add_argument("--out",type=Path);a.add_argument("--previous",action="append",default=[]);v=a.parse_args()
    if v.stage=="check":check()
    else:integrate(v.stage,v.work,v.out,[parse_previous(x) for x in v.previous])
