"""Increment G: persist the accepted earlier runner-only accessions, extending A-F.
The original packets are read once to create the missing physical checkpoint;
existing A-F source packets are never reprocessed. Only intersecting old
partitions are restored. Counts distinguish ticks and original official bars.
"""
import argparse,collections,hashlib,json,os,resource,shutil,time
from pathlib import Path
from . import owner_canonical_annual_quote_information as quote
from . import owner_canonical_annual_increment as inc
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_partition_checkpoint as cp
from . import owner_canonical_source_store as core
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
from .guard import CaptureContractError
from .verified_research_cache import sha

REG=Path("ops/canonical-earlier-union-20261211.json")
STUDY="OWNER_CANONICAL_EARLIER_UNION_1"
def check():
    p=read(REG)
    need(p=={"Study":"OWNER_CANONICAL_EARLIER_UNION_1","AccountingArtifact":[16488334343,48716639342,"f1530e1d1b09027c3f61f15c4dd0e9a7bfe2b68bd6146c29429b3c3c8be5c49a"],"ParentRecords":381932539,"ParentPartitions":6510,"ParentManifest":"fd83c87761bd035e73e7bb29145ab742dd5b2b948f12eba96bc43d3395721fda","EarlierRecords":142248019,"EarlierTickPartitions":3120,"SharedTickPartitions":140,"EarlierSharedRecords":8008309,"ParentSharedRecords":13379,"UnionTickRecords":524180558,"UnionTickPartitions":9490,"EarlierSourceCount":11,"EarlierAggregatePins":[["EARLY",16295164575,48324831169,"db59ee5eb03276248ae56a9925437ab447e4a6516f08455afc6474ee0fb3027f",93758890],["EARLY_04_06",16302904721,48343267900,"e0cb08e02de3425794d5ccd04bb0ce411276bd37584899c26df6b729a81f620d",48489129]],"ParentSourcesReprocessed":0,"BrokerRequests":0,"Orders":0,"CloudActivated":False,"GlobalDistinctTickEventsCertified":False,"AnnualEconomicQualification":False},"EARLIER_UNION_REGISTRATION")
    q=quote.check();s=quote.registered_sources()
    need(q["CanonicalRecords"]==p["ParentRecords"] and q["CanonicalPartitions"]==p["ParentPartitions"] and
        q["FinalManifest"]==p["ParentManifest"] and q["AggregatePins"][:2]==p["EarlierAggregatePins"] and
        len(s["EARLY"])+len(s["EARLY_04_06"])==p["EarlierSourceCount"],"EARLIER_UNION_ACCEPTED_PINS")
    ids=[x["Protected"][0] for x in s["EARLY"]+s["EARLY_04_06"]]
    other=[x["Protected"][0] for k,v in s.items() if not k.startswith("EARLY") for x in v]
    need(len(ids)==len(set(ids)) and not set(ids)&set(other),"EARLIER_UNION_SOURCE_DISJOINT")
    return p
def source_ids():
    s=quote.registered_sources()
    return [x["Protected"][0] for x in s["EARLY"]+s["EARLY_04_06"]]
def accepted(work,p):
    d=work/"accounting"
    ingest.verified_download(*p["AccountingArtifact"],d)
    proof=read(d/"summary.json")
    need(proof["Study"]==quote.STUDY and proof["CanonicalABCDEF"]==p["ParentRecords"] and
        proof["CanonicalPartitions"]==p["ParentPartitions"] and proof["EarlierAcceptedRunnerOnlyRecords"]==p["EarlierRecords"] and
        proof["EarlierPartitionIds"]==p["EarlierTickPartitions"] and proof["SharedPartitionIds"]==p["SharedTickPartitions"] and
        proof["EarlierRecordsInSharedPartitions"]==p["EarlierSharedRecords"] and
        proof["CanonicalRecordsInSharedPartitions"]==p["ParentSharedRecords"] and proof["UnexplainedAccountingRecords"]==0 and
        proof["EarlierOriginalPacketsReprocessed"]==proof["ProtectedArchivesRestored"]==proof["SourceBrokerRequests"]==proof["Orders"]==0 and
        not proof["FullPhysicalUnionCertified"] and not proof["IdenticalMarketEventsCertified"] and not proof["CloudActivated"],
        "EARLIER_UNION_ACCOUNTING_RECEIPT")
    expected={};semantics={};sources=[]
    for label,artifact,run,digest,count in p["EarlierAggregatePins"]:
        folder=work/label;ingest.verified_download(artifact,run,digest,folder);a=read(folder/"summary.json")
        need(sum(x["Ticks"] for x in a["Sources"])==count,"EARLIER_UNION_AGGREGATE_TICKS")
        sources.extend(a["Sources"])
        for x in a["PartitionReceipts"]:
            name=x["Partition"]
            need(name not in semantics or semantics[name]==x["Semantic"],"EARLIER_UNION_SEMANTIC")
            semantics[name]=x["Semantic"];expected[name]=expected.get(name,0)+x["ObservationRecords"]
        shutil.rmtree(folder)
    need([x["Artifact"] for x in sources]==source_ids() and sum(x["Ticks"] for x in sources)==p["EarlierRecords"] and
        sum(v for n,v in expected.items() if semantics[n].startswith("TICK_"))==p["EarlierRecords"] and
        sum(s.startswith("TICK_") for s in semantics.values())==p["EarlierTickPartitions"],
        "EARLIER_UNION_EXPECTED_ROSTER")
    return expected,semantics,sources
def reconcile_delta(summary,parents,expected,semantics,p):
    rows={x["Partition"]:x for x in summary["PartitionReceipts"]}
    need(len(rows)==len(summary["PartitionReceipts"]) and set(rows)==set(expected),"EARLIER_UNION_CHANGED_ROSTER")
    tick=set(n for n,v in semantics.items() if v.startswith("TICK_"))
    shared=set(parents.rows)&set(rows)
    need(shared<=tick and len(shared)==p["SharedTickPartitions"] and sum(expected[n] for n in shared)==p["EarlierSharedRecords"] and
        sum(parents.rows[n][-1][0]["ObservationRecords"] for n in shared)==p["ParentSharedRecords"],"EARLIER_UNION_SHARED_PARTITIONS")
    for n,row in rows.items():
        prior=parents.rows[n][-1][0]["ObservationRecords"] if n in shared else 0
        need(row["Semantic"]==semantics[n] and row["ObservationRecords"]==prior+expected[n],"EARLIER_UNION_EXACT_PARTITION_DELTA")
    need(summary["PriorTouchedPartitions"]==len(shared) and summary["PriorTouchedObservations"]==p["ParentSharedRecords"],
        "EARLIER_UNION_SELECTIVE_RESTORE")
    return shared
def integrate(work,out):
    cp.owner_scope();p=check();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();run=os.environ["GITHUB_RUN_ID"]
    start=time.monotonic();work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    expected,semantics,original=accepted(work,p)
    parents=quote.load_chain(quote.check(),work,key)
    store=inc.SelectiveStore(work/"partitions",parents,key)
    old=read(ingest.REG);later=read(ingest.INCREMENT)
    sources=[ingest.first_day(old,store,work,key)]
    for s in old["WeekSources"]+later["WeekSources"]:
        a=ingest.week_source(s,store,work,key);sources.append(a)
        print("EARLIER_UNION_SOURCE",a["Artifact"],a["Ticks"],flush=True)
    need(sources==original,"EARLIER_UNION_ORIGINAL_SOURCE_RECEIPTS")
    summary=store.finish();shared=reconcile_delta(summary,parents,expected,semantics,p)
    parent=dict(PriorCheckpoints=parents.pins,LogicalManifestSHA256=parents.logical(),LogicalRecords=parents.records())
    receipt=cp.seal_store(store.root,summary,out/"sealed",key,run,"G",source_ids(),parent)
    m=inc.read_manifest(out/"sealed",key,run,"G",source_ids())
    need(m["Parent"]==parent and m["AggregateManifestSHA256"]==summary["ManifestSHA256"],"EARLIER_UNION_NEW_SEALED_MANIFEST")
    logical={r["Partition"]:r for r in parents.latest()};logical.update({r["Partition"]:r for r in m["Partitions"]})
    bars=sum(v for n,v in expected.items() if not semantics[n].startswith("TICK_"))
    non_tick=set(n for n,s in semantics.items() if not s.startswith("TICK_"))
    need(bars==sum(x.get("Bars",0) for x in sources) and len(logical)==p["UnionTickPartitions"]+len(non_tick) and
        sum(x["ObservationRecords"] for x in logical.values())==p["UnionTickRecords"]+bars,"EARLIER_UNION_LOGICAL_TOTAL")
    # Report equal-value multiplicity candidates and conflicts for the shared
    # partitions only; these are not asserted to be duplicate market events.
    sr=[r for r in summary["PartitionReceipts"] if r["Partition"] in shared]
    outpub=out/"public";outpub.mkdir()
    report=dict(Study=STUDY,Stage="G",Run=run,Revision=os.environ["GITHUB_SHA"],Parent=parent,Sources=sources,
        AcceptedEarlierTickRecords=p["EarlierRecords"],EarlierTickPartitions=p["EarlierTickPartitions"],
        SharedTickPartitions=len(shared),EarlierOnlyTickPartitions=p["EarlierTickPartitions"]-len(shared),
        LogicalTickRecords=p["UnionTickRecords"],LogicalTickPartitions=p["UnionTickPartitions"],
        SeparateOfficialBarRecords=bars,SeparateOfficialBarPartitions=len(non_tick),
        LogicalRecordsIncludingBars=sum(x["ObservationRecords"] for x in logical.values()),LogicalPartitionsIncludingBars=len(logical),
        LogicalManifestSHA256=inc.identity(logical.values()),CheckpointReceipt=receipt,ChangedPartitionSummary=summary,
        SharedPartitionCrossLaneEqualValueMultiplicityCandidates=sum(r["CrossLaneEqualValueMultiplicityCandidates"] for r in sr),
        SharedPartitionConflictingValueTimestamps=sum(r["ConflictingValueTimestamps"] for r in sr),
        SharedPartitionRepeatedExactSequenceAccessions=sum(r["RepeatedExactSequenceAccessions"] for r in sr),
        PriorRestoredBytes=summary["PriorRestoredBytes"],ParentSourcesReprocessed=0,EarlierSourcesMaterialized=len(sources),
        DistinctRunnerFullRestoreCertified=False,DurableCustodyQualified=False,
        AllAcceptedAnnualCampaignAccessionsPersisted=True,GlobalDistinctTickEventsCertified=False,
        AnnualEconomicQualification=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        WallSeconds=round(time.monotonic()-start,3),MaximumProcessRSSKiB=resource.getrusage(resource.RUSAGE_SELF).ru_maxrss)
    write(outpub/"summary.json",report)
    print("EARLIER_UNION_RESULT",json.dumps({k:v for k,v in report.items() if k not in ("ChangedPartitionSummary","CheckpointReceipt","Sources","Parent")}),flush=True)
def load_g(work,key,p,artifact,zipsha,public,publicsha):
    run=int(os.environ["GITHUB_RUN_ID"]);parents=quote.load_chain(quote.check(),work,key)
    pin=[artifact,run,zipsha];folder=work/"checkpoint-G";ingest.verified_download(*pin,folder)
    pub=work/"checkpoint-G-public";ingest.verified_download(public,run,publicsha,pub)
    report=read(pub/"summary.json");m=inc.read_manifest(folder,key,str(run),"G",source_ids())
    need(report["Study"]==STUDY and report["Stage"]=="G" and report["Run"]==str(run) and
        report["Revision"]==os.environ["GITHUB_SHA"] and report["LogicalTickRecords"]==p["UnionTickRecords"] and
        report["LogicalTickPartitions"]==p["UnionTickPartitions"] and report["AllAcceptedAnnualCampaignAccessionsPersisted"] and
        not report["GlobalDistinctTickEventsCertified"] and not report["AnnualEconomicQualification"] and
        m["Parent"]==dict(PriorCheckpoints=parents.pins,LogicalManifestSHA256=parents.logical(),LogicalRecords=parents.records()) and
        m["AggregateManifestSHA256"]==report["ChangedPartitionSummary"]["ManifestSHA256"],"EARLIER_UNION_G_BINDING")
    parents.add(folder,m,pin)
    need(parents.records()==report["LogicalRecordsIncludingBars"] and len(parents.rows)==report["LogicalPartitionsIncludingBars"] and
        parents.logical()==report["LogicalManifestSHA256"],"EARLIER_UNION_G_LOGICAL_MANIFEST")
    return parents,report
def literal():
    check()
    # Pure count fixture, including a non-tick side partition. A byte identity
    # is not an event identity, and a shared partition must retain both counts.
    parents=inc.Parents();parents.rows={"a":[({"ObservationRecords":2},None,"1")],"old":[({"ObservationRecords":10},None,"1")]}
    summary=dict(PartitionReceipts=[dict(Partition="a",Semantic="TICK_BID",ObservationRecords=5),
        dict(Partition="b",Semantic="TICK_ASK",ObservationRecords=4),dict(Partition="bar",Semantic="OFFICIAL_BAR_M15",ObservationRecords=8)],
        PriorTouchedPartitions=1,PriorTouchedObservations=2)
    expected={"a":3,"b":4,"bar":8};semantics={"a":"TICK_BID","b":"TICK_ASK","bar":"OFFICIAL_BAR_M15"}
    p=dict(SharedTickPartitions=1,EarlierSharedRecords=3,ParentSharedRecords=2)
    need(reconcile_delta(summary,parents,expected,semantics,p)=={"a"},"EARLIER_UNION_LITERAL")
    summary["PartitionReceipts"][0]["ObservationRecords"]=3
    try:reconcile_delta(summary,parents,expected,semantics,p)
    except CaptureContractError:pass
    else:raise ValueError("EARLIER_UNION_OVERWRITE_NOT_REJECTED")
    print("EARLIER_UNION_LITERAL_SUCCESS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","integrate"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    else:integrate(v.work,v.out)
