"""Canonical accession integration of pinned official sources. Protected runner only.
Original archives are not modified; public receipt contains counts and digests, no prices.
The store is scratch until durable custody is qualified.
"""
import argparse,array,base64,collections,hashlib,json,os,re,resource,shutil,struct,subprocess,sys,time,zlib
from pathlib import Path
from . import owner_canonical_source_store as core
from . import owner_annual_view_tick_week as week
from . import owner_annual_view_tick_resume as resume
from . import owner_annual_context_m15_tick_extension as first
from . import owner_annual_view_campaign as campaign
from . import owner_monetary_support_audit as audit
from . import owner_information_sufficiency as current
from . import owner_financing_preflight_calendar_2 as earlier
from .owner_pav1_market_time import restore_checkpoint
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha
from .decode import need,decode_side
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
DAY=core.DAY
REPO="mariancradulescu/mxm-quant-cloud"
REG=Path("ops/canonical-source-20261209-01.json")
INCREMENT=Path("ops/canonical-source-20261209-02.json")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_CANONICAL_SOURCE_ACCESSIONS_1" and p["Orders"]==p["BrokerRequests"]==0 and
         not p["CloudActivated"] and not p["DurableCustodyQualified"] and len(p["WeekSources"])==7 and
         len({x["Protected"][0] for x in p["WeekSources"]})==7,"CANONICAL_REGISTRATION")
    core.check()
    return p
def download(spec,folder):
    verified_download(*spec,folder)
    return folder
class Store:
    def __init__(self,root,compact=False):
        self.root=root;root.mkdir(mode=0o700,parents=True,exist_ok=True)
        self.domains={};self.active={};self.compact=compact;self.cross_day_sources=0
    def add(self,domain,source,lane,lo,hi,available,complete,rows,width):
        # Split by UTC day; no global file or monolithic ZIP rewriting.
        groups=collections.defaultdict(list)
        ordinals=collections.defaultdict(list)
        for ordinal,row in enumerate(rows):
            day=row[0]//DAY*DAY
            groups[day].append(row);ordinals[day].append(ordinal)
        need(all(lo<=r[0]<=hi for r in rows),"CANONICAL_WINDOW_SCOPE")
        cross_day=self.compact and lo//DAY!=hi//DAY
        parts=[]
        for day in range(lo//DAY*DAY,hi//DAY*DAY+DAY,DAY):
            identity=core.digest(core.canon([domain,day]));self.domains[identity]=(domain,day)
            if identity not in self.active:
                if len(self.active)>=32:
                    self.active.pop(next(iter(self.active))).close()
                self.active[identity]=core.Partition(self.root,domain,day,compact=self.compact)
            order=ordinals.get(day,[])
            if not order or order[-1]-order[0]+1==len(order):
                mapping=dict(Start=order[0] if order else 0,Count=len(order))
            else:
                a=array.array("I",order)
                if sys.byteorder!="little":a.byteswap()
                mapping=dict(LE32Zlib=base64.b64encode(zlib.compress(a.tobytes(),3)).decode("ascii"))
            meta=dict(source,Day=day,SourceRecordCount=len(rows),SourceOrdinals=mapping)
            self.active[identity].add(meta,lane,max(day,lo),min(day+DAY-1,hi),available,complete,groups.get(day,[]),width)
            if cross_day:parts.append((day,identity,core.digest(core.canon(dict(source,Day=day)))))
        if cross_day:
            # Read back persisted accessions and actual ordinal metadata across
            # all touched partitions. A hole or duplicate ordinal is fatal.
            restored=[None]*len(rows)
            for day,identity,sid in parts:
                with __import__("sqlite3").connect(self.root/(identity+".sqlite3")) as db:
                    record=db.execute("SELECT source FROM accessions WHERE id=?",(sid,)).fetchone()
                need(record is not None,"CROSS_DAY_ACCESSION")
                meta=json.loads(record[0]);o=meta["SourceOrdinals"]
                if "Start" in o:order=range(o["Start"],o["Start"]+o["Count"])
                else:
                    indices=array.array("I");indices.frombytes(zlib.decompress(base64.b64decode(o["LE32Zlib"])))
                    if sys.byteorder!="little":indices.byteswap()
                    order=indices
                p=core.Partition(self.root,domain,day,compact=True)
                try:values=p.read(sid)
                finally:p.close()
                need(len(order)==len(values) and meta["SourceRecordCount"]==len(rows),"CROSS_DAY_COUNT")
                for i,v in zip(order,values):
                    need(0<=i<len(restored) and restored[i] is None,"CROSS_DAY_ORDINAL")
                    restored[i]=v
            need(all(v is not None for v in restored) and core.digest(core.encode(restored,width))==core.digest(core.encode(rows,width)),
                "CROSS_DAY_EXACT_ORDER_RESTORE")
            self.cross_day_sources+=1
    def finish(self):
        for p in self.active.values():p.close()
        self.active={}
        result=[]
        for key,(domain,day) in sorted(self.domains.items()):
            p=core.Partition(self.root,domain,day,compact=self.compact)
            s=p.summarize();p.close()
            s['PhysicalPartitionBytes']=p.path.stat().st_size
            # Do not publish partition contents, prices, account ids or raw event sequences.
            s["Semantic"]=domain["Semantic"];result.append(s)
        numeric=["Accessions","ObservationRecords","UniqueOrderedPayloadObjects","RepeatedExactSequenceAccessions",
            "UncompressedInputBytes","UniqueSequenceBytes","CompressedObjectBytes","ValueGroups",
            "WithinLaneRepeatedValueOccurrences","CrossLaneEqualValueMultiplicityCandidates",
            "ConflictingValueTimestamps","CoveredMillisUnion","CrossLaneCoverageMultiplicityMillis","UnknownAvailabilityAccessions",
            "DictionaryAndSequenceBytes","PhysicalPartitionBytes"]
        if self.compact:numeric.append("VersionManifestAndRosterBytes")
        by={}
        for semantic in sorted({s["Semantic"] for s in result}):
            rs=[s for s in result if s["Semantic"]==semantic]
            by[semantic]=dict(Partitions=len(rs),**{k:sum(s[k] for s in rs) for k in numeric})
        return dict(Partitions=len(result),BySemantic=by,ManifestSHA256=core.digest(core.canon(result)),
            PartitionStoreBytes=sum(x.stat().st_size for x in self.root.glob("*.sqlite3")),
            AllAccessionsRestored=True,EventUniquenessCertified=False,CrossDaySourcesRestored=self.cross_day_sources,PartitionReceipts=result)
class Journal(week.src.ReadbackJournal):
    def __init__(self,packets,store,spec,member):
        super().__init__(packets);self.store=store;self.spec=spec;self.member=member;self.ticks=0;self.bars=0
    def source(self):
        return dict(Archive=self.spec[0],Run=self.spec[1],ArchiveSHA256=self.spec[2],Member=self.member,PacketOrdinal=self.index)
    def domain(self,q,semantic):
        need(week.src.original_account(q.ctidTraderAccountId),"CANONICAL_ORIGINAL_ACCOUNT")
        return dict(Provider="CTRADER_OPEN_API_PEPPERSTONE_ORIGINAL_ACCOUNT",
            AccountCommitment=week.src.HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT,InstrumentId=int(q.symbolId),
            Semantic=semantic,WirePriceScale=100000,Decoder="MXM_SIGNED_DELTA_V1")
    def query(self,q):
        res,at,status=super().query(q)
        if type(q) is m.ProtoOAGetTickDataReq:
            accepted=type(res) is m.ProtoOAGetTickDataRes and res.IsInitialized() and res.ctidTraderAccountId==q.ctidTraderAccountId and res.HasField("hasMore") and not res.hasMore
            empty=type(res) is m.ProtoOAErrorRes and week.src.matching(res,m.ProtoOAErrorRes,q.ctidTraderAccountId) and res.errorCode=="NO_QUOTES"
            if accepted or empty:
                rows=decode_side(res.tickData,q.fromTimestamp,q.toTimestamp) if accepted else []
                semantic="TICK_BID" if q.type==e.BID else "TICK_ASK" if q.type==e.ASK else None
                need(semantic is not None,"CANONICAL_TICK_SIDE")
                self.store.add(self.domain(q,semantic),self.source(),str(self.spec[0]),q.fromTimestamp,q.toTimestamp,at,True,rows,2)
                self.ticks+=len(rows)
        return res,at,status
    def bars_witness(self,q,rows,at,closed_through):
        semantic="OFFICIAL_BAR_"+e.ProtoOATrendbarPeriod.Name(q.period)
        # Closed-row availability remains actual response receipt time.
        self.store.add(self.domain(q,semantic),self.source(),str(self.spec[0]),q.fromTimestamp,q.toTimestamp,at,True,rows,7)
        self.bars+=len(rows)
def first_day(p,store,work,key):
    s=p["Initial"];root=download(s["Protected"],work/"initial-protected")
    pub=read(download(s["Public"],work/"initial-public")/"summary.json")
    reg=first.check();all_rows=[];ticks=bars=packets=0
    for i in range(reg["PartitionCount"]):
        folder=root/f"annual-extension-part-{i}";rec=read(folder/f"receipt-{i}.json")
        payload=week.custody.unpack(folder,rec["Sealed"],key,str(s["Protected"][1]))
        need(rec["CaptureCompleted"] and payload["RunId"]==rec["RunId"]==str(s["Protected"][1]) and
            rec["RegistrationSha256"]==payload["RegistrationSha256"]==sha(first.REG) and payload["Partition"]==i and
            payload["LocalFailureClass"] is None and payload["Orders"]==0 and not payload["CloudActivated"],"CANONICAL_INITIAL_SOURCE")
        account=week.src.decode(payload["Packets"][0]["reqType"],payload["Packets"][0]["req"]).ctidTraderAccountId
        j=Journal(payload["Packets"],store,s["Protected"],f"part-{i}")
        original=first.history.inspect_bars
        def observed(q,r,at,closed_through=None):
            desc,rows=original(q,r,at,closed_through=closed_through)
            if desc["status"] in ("CLOSED_ROWS_VERIFIED","NO_CLOSED_ROWS_WITHIN_WINDOW","EXPECTED_RESPONSE_WITH_EMPTY_SERIES"):
                j.bars_witness(q,rows,at,closed_through)
            return desc,rows
        first.history.inspect_bars=observed
        try:report=first.collect(j,account,reg,i)
        finally:first.history.inspect_bars=original
        need(report==payload["Rows"] and j.index==rec["Requests"]==len(payload["Packets"]),"CANONICAL_INITIAL_PACKET_PARITY")
        all_rows.extend(report);ticks+=j.ticks;bars+=j.bars;packets+=j.index
    need(sorted(all_rows,key=lambda x:x["Symbol"])==sorted(pub["Symbols"],key=lambda x:x["Symbol"]) and
        ticks==pub["NewTickRecords"] and bars==pub["NewClosedM15Bars"] and packets==pub["VerifiedPackets"],"CANONICAL_INITIAL_PUBLIC_PARITY")
    shutil.rmtree(root);shutil.rmtree(work/"initial-public")
    return dict(Artifact=s["Protected"][0],Run=s["Protected"][1],Ticks=ticks,Bars=bars,Packets=packets)
def dynamic_week_plan(s,pub,receipt,plan,work,planned):
    # Old static shard and direct plan formats stay supported.
    static=plan/f"shard-{s['Shard']:02}.json" if "Shard" in s else plan/"plan.json"
    if static.is_file() and sha(static)==receipt["PlanSha256"]:
        need(read(static)["Rows"]==planned,"CANONICAL_STATIC_PLAN_ROWS")
        return static
    need(s["Study"]==campaign.STUDY and "Shard" in s,"CANONICAL_DYNAMIC_PLAN_SCOPE")
    index=s["Shard"];rid=str(s["Protected"][1]);manifest=read(plan/"manifest.json")
    need(manifest["Study"]==campaign.STUDY and manifest["RunId"]==rid and
        sha(plan/"manifest.json")==pub["CampaignManifestSha256"] and
        manifest["RegistrationSha256"]==pub["RegistrationSha256"] and pub["Shard"]==index,
        "CANONICAL_DYNAMIC_MANIFEST")
    actual=work/"public"/"actual-plan.json"
    if actual.is_file():
        value=read(actual)
        need(sha(actual)==receipt["PlanSha256"] and value["Study"]==campaign.STUDY and
            value["RunId"]==rid and value["Shard"]==index and
            value["RegistrationSha256"]==manifest["RegistrationSha256"] and
            value["Rows"]==planned and value["Orders"]==0 and not value["CloudActivated"],
            "CANONICAL_ACTUAL_PLAN_BINDING")
        return actual
    # Current in-flight revision predates explicit actual-plan publication.
    # Recover its exact input from the original manifest and pinned checkpoint;
    # neither public report rows nor a newly guessed plan alone are authority.
    initial=[]
    for i,part in enumerate(manifest["Shards"]):
        f=plan/f"shard-{i:02}.json";row=read(f)
        need(part["Index"]==i and sha(f)==part["Sha256"] and row["Shard"]==i and
            row["RunId"]==rid and row["RegistrationSha256"]==manifest["RegistrationSha256"],
            "CANONICAL_DYNAMIC_INITIAL_PLAN")
        initial.extend(row["Rows"])
    need(len(initial)==len({resume.key(x) for x in initial})==manifest["RemainingSymbolSideDays"],
        "CANONICAL_DYNAMIC_INITIAL_ROSTER")
    parent=None;queue=initial
    if index:
        spec=s.get("PreviousCheckpoint")
        need(isinstance(spec,list) and len(spec)==3 and spec[1]==int(rid),
            "CANONICAL_DYNAMIC_PARENT_ARTIFACT_REQUIRED")
        folder=download(spec,work/"previous-checkpoint");c=read(folder/"checkpoint.json");parent=sha(folder/"checkpoint.json")
        need(c["Study"]==campaign.STUDY and c["RunId"]==rid and c["Shard"]==index-1 and
            c["RegistrationSha256"]==manifest["RegistrationSha256"] and
            c["ManifestSha256"]==pub["CampaignManifestSha256"] and c["ContinuationAllowed"] is True and
            c["Orders"]==0 and not c["CloudActivated"],"CANONICAL_DYNAMIC_PARENT_BINDING")
        queue=c["RemainingRows"];allowed={resume.key(x):x["Windows"] for x in initial}
        need(len(queue)==len({resume.key(x) for x in queue}) and all(resume.key(x) in allowed and
            x["Windows"] and all(any(a<=lo<=hi<=b for a,b in allowed[resume.key(x)]) for lo,hi in x["Windows"])
            for x in queue),"CANONICAL_DYNAMIC_PARENT_SCOPE")
        shutil.rmtree(folder)
    need(bool(queue) and campaign.shards(queue,14)[0]==planned,"CANONICAL_DYNAMIC_EXACT_QUEUE")
    reconstructed=plan/"actual-plan-reconstructed.json"
    write(reconstructed,dict(Study=campaign.STUDY,RunId=rid,RegistrationSha256=manifest["RegistrationSha256"],
        PriorPublicSha256=pub["PriorPublicSha256"],Rows=planned,Shard=index,PriorProbeWindowsExcluded=True,
        GlobalSourceInventoryComplete=False,Orders=0,CloudActivated=False,ParentCheckpointSha256=parent))
    need(sha(reconstructed)==receipt["PlanSha256"],"CANONICAL_DYNAMIC_CAPTURE_HASH")
    return reconstructed

def week_source(s,store,work,key):
    root=download(s["Protected"],work/"protected")
    pub=read(download(s["Public"],work/"public")/"summary.json")
    receipt=read(root/"receipt.json");rid=str(s["Protected"][1])
    need(receipt["RunId"]==pub["RunId"]==rid and receipt["Study"]==pub["Study"]==s["Study"] and
        receipt["PlanSha256"]==pub["PlanSha256"] and receipt["AccountAuthenticated"] and
        receipt["ProviderViewScopeVerified"] and not receipt["RefreshAttempted"] and receipt["Orders"]==0 and not receipt["CloudActivated"],
        "CANONICAL_WEEK_RECEIPT")
    resume.inspect_summary(dict(Study=s["Study"],Run=int(rid),Artifact=s["Public"][0],Sha256=s["Public"][2]),pub,first.check())
    planned=week.check()[1] if s["Study"]=="OWNER_ANNUAL_VIEW_TICK_WEEK_CONTINUATION_1" else pub["PlannedRows"]
    plan=download(s["Plan"],work/"plan")
    plan_file=dynamic_week_plan(s,pub,receipt,plan,work,planned)
    need(sha(plan_file)==receipt["PlanSha256"] and read(plan_file)["Rows"]==planned,"CANONICAL_WEEK_PLAN")
    rows=[];ticks=packets=0;unverified=0
    for d in receipt["Days"]:
        q=week.custody.unpack(root,d["Sealed"],key,rid)
        need(q["RunId"]==rid and q["Study"]==s["Study"] and q["PlanSha256"]==receipt["PlanSha256"] and
            q["Day"]==d["Day"] and q["FailureType"]==d["FailureType"] and len(q["Packets"])==d["Requests"] and
            q["Orders"]==0 and not q["CloudActivated"],"CANONICAL_DAY_SOURCE")
        if q["FailureType"] or not q["Packets"]:
            unverified+=d["Requests"];continue
        account=week.src.decode(q["Packets"][0]["reqType"],q["Packets"][0]["req"]).ctidTraderAccountId
        j=Journal(q["Packets"],store,s["Protected"],f"day-{d['Day']}")
        report=week.collect(j,account,read(campaign.SEED),[r for r in planned if r["Day"]==d["Day"]])
        need(report==q["Rows"] and j.index==d["Requests"],"CANONICAL_DAY_PACKET_PARITY")
        rows.extend(report);ticks+=j.ticks;packets+=j.index
    need(rows==pub["Rows"] and ticks==pub["NewAcceptedTickRecords"] and packets==pub["VerifiedPackets"] and
        unverified==pub["UnverifiedPackets"] and packets+unverified==receipt["HistoricalRequests"],"CANONICAL_WEEK_PUBLIC_PARITY")
    for f in ("protected","public","plan"):shutil.rmtree(work/f)
    return dict(Artifact=s["Protected"][0],Run=int(rid),Ticks=ticks,Packets=packets,UnverifiedPackets=unverified)
def annual(p,work):
    store=Store(work/"partitions");key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    sources=[first_day(p,store,work,key)]
    for s in p["WeekSources"]:
        a=week_source(s,store,work,key);sources.append(a);print("CANONICAL_INGEST",a["Artifact"],a["Ticks"],flush=True)
    result=store.finish()
    expected=sum(a["Ticks"] for a in sources)
    actual=sum(v["ObservationRecords"] for k,v in result["BySemantic"].items() if k.startswith("TICK_"))
    need(expected==actual,"CANONICAL_ANNUAL_TOTAL")
    return dict(Sources=sources,ExpectedAcceptedTicks=expected,IntegratedTickObservations=actual,
        Scope="INITIAL_M15_TICK_DAY_PRIOR_THREE_WEEK_SOURCES_AND_CAMPAIGN_00_03",
        AnnualGlobalCoverageCertified=False,PriorExcludedProbesNotIntegrated=True,**result)
def incremental(p,work):
    q=read(INCREMENT)
    prior={p["Initial"]["Protected"][0]}|{x["Protected"][0] for x in p["WeekSources"]}
    need(q["Study"]=="OWNER_CANONICAL_INCREMENT_04_06_1" and q["PriorReadbackRun"]==48324831169 and
        q["Orders"]==q["BrokerRequests"]==0 and not q["CloudActivated"] and
        [s["Shard"] for s in q["WeekSources"]]==[4,5,6] and
        len({s["Protected"][0] for s in q["WeekSources"]})==3 and
        not any(s["Protected"][0] in prior for s in q["WeekSources"]),"CANONICAL_INCREMENT_SCOPE")
    start=time.monotonic();store=Store(work/"partitions",compact=True)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();sources=[]
    for s in q["WeekSources"]:
        a=week_source(s,store,work,key);sources.append(a)
        print("CANONICAL_INCREMENT_INGEST",a["Artifact"],a["Ticks"],flush=True)
    result=store.finish()
    expected=sum(a["Ticks"] for a in sources)
    actual=sum(v["ObservationRecords"] for k,v in result["BySemantic"].items() if k.startswith("TICK_"))
    need(expected==actual,"CANONICAL_INCREMENT_TOTAL")
    return dict(Sources=sources,ExpectedAcceptedTicks=expected,IntegratedTickObservations=actual,
        Scope="CAMPAIGN_04_06_ONLY",PriorReadbackRun=q["PriorReadbackRun"],PriorSourcesReprocessed=0,
        PriorPartitionBytesRestored=False,GlobalCrossBatchDeduplicationCertified=False,
        IncrementRegistrationSHA256=sha(INCREMENT),WallSeconds=round(time.monotonic()-start,3),
        MaximumProcessRSSKiB=resource.getrusage(resource.RUSAGE_SELF).ru_maxrss,
        DurableCustodyQualified=False,AnnualGlobalCoverageCertified=False,**result)
def pairs(path):
    with path.open("rb") as f:
        while chunk:=f.read(16*65536):
            need(len(chunk)%16==0,"CANONICAL_BINARY_WIDTH")
            yield from struct.iter_unpack("<qq",chunk)
def historical(p,work):
    current.prepare(work/"current")
    b=read(work/"current/binding.json");now=Path(b["Source"])
    old=work/"earlier";cipher=download(list(earlier.CACHE),work/"earlier-cipher")
    restore_checkpoint(cipher,old,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(earlier.CACHE[1]),audit.EARLIER_SHA,source_only=True)
    need(sha(now)==current.check()["SourceSha256"] and sha(old/"source.json")==audit.EARLIER_SHA,"CANONICAL_HISTORICAL_SOURCE")
    store=Store(work/"partitions");files=[]
    # These derived cache lanes lack full per-packet availability/roster
    # metadata. Keep source SHA and lane scope distinct from annual packets.
    for source in (now,old/"source.json"):
        source_sha=sha(source);folder=source.parent/"verified-protection"
        for file in sorted(folder.glob("*.ticks")):
            match=re.fullmatch(r"([0-9a-f]{64})-(bid|ask)-(full-session|eer1)\.ticks",file.name)
            need(match is not None,"CANONICAL_HISTORICAL_FILE")
            sym,side,lane=match.groups();coverage=file.with_suffix(".coverage")
            need(coverage.is_file(),"CANONICAL_HISTORICAL_COVERAGE")
            fd=sha(file);cd=sha(coverage);domain=dict(Provider="VERIFIED_PROTECTION_CACHE_SOURCE_SCOPED",
                SourceSHA256=source_sha,InstrumentNameSHA256=sym,Semantic="TICK_"+side.upper(),WirePriceScale=100000,
                Decoder="MXM_VERIFIED_PROTECTION_PAIR_V1")
            # Bounded batches preserve exact source file ordinal and order;
            # only coverage accession records assert complete intervals.
            n=0;chunk=[]
            def ingest(chunk,start):
                for at,raw in chunk:need(at>0 and raw>0,"CANONICAL_HISTORICAL_PAIR")
                # The exact per-chunk source order is retained across the day
                # split via the accession ordinal map. Scope of these data
                # accessions is not a coverage claim.
                lo=min(x[0] for x in chunk);hi=max(x[0] for x in chunk)
                store.add(domain,dict(Source=source_sha,File=file.name,SHA256=fd,Ordinal=start),lane,
                    lo,hi,None,False,chunk,2)
            for pair in pairs(file):
                chunk.append(pair);n+=1
                if len(chunk)==65536:ingest(chunk,n-len(chunk));chunk=[]
            if chunk:ingest(chunk,n-len(chunk))
            for idx,(lo,hi) in enumerate(pairs(coverage)):
                store.add(domain,dict(Source=source_sha,File=coverage.name,SHA256=cd,Ordinal=idx),lane,lo,hi,None,True,[],2)
            files.append(dict(SourceSHA256=source_sha,FileSHA256=fd,CoverageSHA256=cd,Records=n,Lane=lane))
            print("CANONICAL_CACHE_FILE",lane,n,flush=True)
    result=store.finish();need(sum(f["Records"] for f in files)==sum(v["ObservationRecords"] for v in result["BySemantic"].values()),"CANONICAL_CACHE_TOTAL")
    return dict(Sources=files,Scope="CURRENT_AND_EARLIER_VERIFIED_PROTECTION_CACHE_LANES",
        CrossSourceAccountInstrumentIdentityNotCertified=True,**result)
def main():
    a=argparse.ArgumentParser();a.add_argument("mode",choices=["check","annual","historical","incremental"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    p=check()
    if v.mode=="check":
        if INCREMENT.exists():
            import tempfile
            with tempfile.TemporaryDirectory() as tmp:
                store=Store(Path(tmp),compact=True)
                domain=dict(Semantic="SYNTHETIC")
                store.add(domain,dict(Source="cross-day"),"A",DAY-2,DAY+2,DAY+3,True,
                    [(DAY+1,7),(DAY-1,8),(DAY+1,7),(DAY-2,9)],2)
                result=store.finish()
                need(result["CrossDaySourcesRestored"]==1 and result["BySemantic"]["SYNTHETIC"]["ObservationRecords"]==4,
                    "CROSS_DAY_ORACLE")
        return
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and not any(os.environ.get(k) for k in
        ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLIENT_SECRET","R3_CTRADER_CLI_PASSWORD")),
        "CANONICAL_READBACK_SCOPE")
    v.work.mkdir(mode=0o700,parents=True);v.out.parent.mkdir(parents=True,exist_ok=True)
    result={"annual":annual,"historical":historical,"incremental":incremental}[v.mode](p,v.work)
    result.update(Study=p["Study"],Mode=v.mode,RegistrationSHA256=sha(REG),OriginalArchivesUnchanged=True,
        Orders=0,BrokerRequests=0,CloudActivated=False,DurableCustodyQualified=False,
        PublicContainsRawRecords=False,CanonicalStoreLifetime="PROTECTED_RUNNER_ONLY",OriginalSourceAccessionIdentityPreserved=True)
    write(v.out,result)
    print("CANONICAL_RESULT",json.dumps(result["BySemantic"],sort_keys=True),flush=True)
if __name__=="__main__":main()
