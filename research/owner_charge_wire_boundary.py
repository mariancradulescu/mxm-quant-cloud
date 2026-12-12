"""Targeted original-wire/canonical/cache boundary parity for one unresolved charge.
No economic replay; read only the 26 necessary symbol/side partitions on one day.
"""
import argparse,collections,hashlib,json,os,shutil,sqlite3,struct,time,zlib
from pathlib import Path
from . import owner_annual_ag_quote_decomposition as ag
from . import owner_canonical_annual_quote_information as q
from . import owner_canonical_annual_increment as inc
from . import owner_canonical_source_store as core
from . import owner_canonical_source_ingest as ingest
from . import owner_annual_complete_monetary_readback as accepted
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/charge-wire-boundary-20261212.json")
OUT=Path("evidence/charge-wire-boundary")
AT=1731448800000
DAY=86400000
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_CHARGE_WIRE_BOUNDARY_1" and p["ChargeAt"]==AT and
        p["SourceCommit"]=="eaa478c5198c36057be7a350845693f7472fc3b0" and
        p["PriorQuoteFreshnessMs"]==30000 and p["ScopeDays"]==1 and p["SidePartitions"]==26 and
        p["StrategiesReplayed"]==p["BrokerRequests"]==p["Orders"]==0 and
        not p["FundingAdjusted"] and not p["HistoricalSessionCertified"],"CHARGE_WIRE_SCOPE")
    return p
def wire_ticks(res,lo,hi):
    need(res.IsInitialized() and res.HasField("hasMore") and not res.hasMore,"CHARGE_WIRE_COMPLETE_RESPONSE")
    rows=[];at=price=0
    for i,t in enumerate(res.tickData):
        at=t.timestamp if i==0 else at+t.timestamp
        price=t.tick if i==0 else price+t.tick
        need(lo<=at<=hi and price>0,"CHARGE_WIRE_SIGNED_DELTA_SCOPE")
        rows.append((at,price))
    need(all(rows[i][0]>=rows[i+1][0] for i in range(len(rows)-1)),"CHARGE_WIRE_NEWEST_FIRST")
    return rows
def packet_for(source,lo,hi,identifier,side,work,key,archives,days):
    aid=int(source["Archive"]);rid=int(source["Run"]);digest=source["ArchiveSHA256"]
    if aid not in archives:
        folder=work/("original-wire-"+str(aid))
        ingest.verified_download(aid,rid,digest,folder);archives[aid]=folder
    folder=archives[aid];member=source["Member"]
    need(member.startswith("day-"),"CHARGE_ORIGINAL_DAY_MEMBER")
    token=member[4:];dkey=(aid,token)
    if dkey not in days:
        receipt=read(folder/"receipt.json")
        matched=[d for d in receipt["Days"] if str(d["Day"])==token]
        need(len(matched)==1 and receipt["RunId"]==str(rid) and receipt["Orders"]==0,"CHARGE_ORIGINAL_DAY_RECEIPT")
        payload=ingest.week.custody.unpack(folder,matched[0]["Sealed"],key,str(rid))
        need(payload["RunId"]==str(rid) and payload["Orders"]==0 and not payload["CloudActivated"],"CHARGE_ORIGINAL_DAY_IDENTITY")
        days[dkey]=payload
    packets=days[dkey]["Packets"];ordinal=int(source["PacketOrdinal"])
    need(0<ordinal<=len(packets),"CHARGE_ORIGINAL_PACKET_ORDINAL")
    packet=packets[ordinal-1]
    req=ingest.week.src.decode(packet["reqType"],packet["req"])
    res=ingest.week.src.decode(packet["resType"],packet["res"])
    need(type(req) is ingest.m.ProtoOAGetTickDataReq and
        ingest.week.src.original_account(req.ctidTraderAccountId) and
        req.symbolId==identifier and ingest.e.ProtoOAQuoteType.Name(req.type)==side and
        req.fromTimestamp<=lo<=hi<=req.toTimestamp,"CHARGE_WIRE_EXACT_REQUEST_BINDING")
    if type(res) is ingest.m.ProtoOAErrorRes:
        need(ingest.week.src.matching(res,ingest.m.ProtoOAErrorRes,req.ctidTraderAccountId) and
            res.errorCode=="NO_QUOTES","CHARGE_WIRE_EXPECTED_COMPLETE_EMPTY_RESPONSE")
        return [],packet,"NO_QUOTES",None
    need(type(res) is ingest.m.ProtoOAGetTickDataRes and res.ctidTraderAccountId==req.ctidTraderAccountId,
        "CHARGE_WIRE_ACCOUNT_RESPONSE")
    return wire_ticks(res,req.fromTimestamp,req.toTimestamp),packet,"TICK_DATA",False
def prepare(work):
    p=check();started=time.monotonic();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    prior=work/"prior"
    accepted.restore_git(p["SourceCommit"],"evidence/existing-charge-authority/",prior,"DURABLE_SHA256SUMS")
    old=read(prior/"charge-authority.json")
    need(len(old)==1 and old[0]["ChargeAt"]==AT,"CHARGE_PRIOR_EXACT_CLOCK")
    witnesses={r["Symbol"]:r["Authority"] for r in old[0]["FxSourceAuthorities"]}
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    symbols=q.roster(work,key);parents,_=ag.load(work,key,ag.check())
    rows=[];archives={};days={};original_packets={};metrics=collections.Counter();day=AT//DAY*DAY
    for symbol,identifier in sorted(symbols.items()):
        for side in ("BID","ASK"):
            domain=q.domain(identifier,side);name=core.digest(core.canon([domain,day]))
            history=parents.rows.get(name);need(history,"CHARGE_BOUNDARY_PARTITION_REQUIRED")
            record,folder,run=history[-1];target=work/(name+".sqlite3")
            inc.restore_part(folder,record,key,run,target);metrics["SidePartitionsRestored"]+=1
            groups=collections.defaultdict(set);ranges=[];sources=[];wire_checked=0
            prefix="Bid" if side=="BID" else "Ask";prior_at=witnesses[symbol][prefix+"At"]
            before=after=None;before_values=set();after_values=set()
            with sqlite3.connect(target.resolve().as_uri()+"?mode=ro",uri=True) as db:
                need(json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])==[domain,day],"CHARGE_BOUNDARY_DOMAIN")
                query="SELECT a.id,a.source,a.lo,a.hi,a.complete,o.sha,o.width,o.records,o.payload FROM accessions a JOIN objects o ON a.object_sha=o.sha ORDER BY a.id"
                for accession,source,lo,hi,complete,obj,width,count,payload in db.execute(query):
                    raw=zlib.decompress(payload)
                    need(width==2 and len(raw)==count*16 and core.digest(core.canon([domain,width])+b"\0"+raw)==obj,"CHARGE_INDEPENDENT_OBJECT_DIGEST")
                    decoded=list(struct.iter_unpack("<qq",raw));metrics["CanonicalRecordsChecked"]+=len(decoded)
                    need(all(lo<=t<=hi and v>0 for t,v in decoded),"CHARGE_CANONICAL_RECORD_WINDOW")
                    if complete:ranges.append([lo,hi])
                    for t,v in decoded:
                        if t<=AT:
                            if before is None or t>before:before=t;before_values={v}
                            elif t==before:before_values.add(v)
                        else:
                            if after is None or t<after:after=t;after_values={v}
                            elif t==after:after_values.add(v)
                        if AT-300000<=t<=AT+300000:groups[t].add(v)
                    if complete and (lo<=AT+300000 and hi>=AT-300000 or lo<=prior_at<=hi):
                        identity=json.loads(source)
                        original,packet,response_kind,has_more=packet_for(identity,lo,hi,identifier,side,work,key,archives,days)
                        selected=[x for x in original if day<=x[0]<day+DAY and lo<=x[0]<=hi]
                        need(collections.Counter(selected)==collections.Counter(decoded),"CHARGE_WIRE_CANONICAL_EXACT_MULTIPLICITY")
                        wire_checked+=1;metrics["OriginalWirePacketsChecked"]+=1
                        original_packets[accession]=dict(Source=identity,Packet=packet)
                        sources.append(dict(Accession=accession,ObjectSha256=obj,Records=len(decoded),WireExact=True,
                            ResponseKind=response_kind,HasMore=has_more,Archive=identity["Archive"],Run=identity["Run"],ArchiveSha256=identity["ArchiveSHA256"]))
            target.unlink()
            need(before==prior_at,"CHARGE_CANONICAL_LAST_CLOCK_MATCHES_PRESERVED_CACHE")
            minute=collections.Counter(t//60000*60000 for t in groups for _ in [0])
            rows.append(dict(Symbol=symbol,Side=side,Day=day,ChargeAt=AT,PriorCacheAt=prior_at,
                CanonicalLastAt=before,FirstAfterAt=after,LastWithinWindowMatchesCache=before is None or before==prior_at,
                LastBeforeOutsideWindow=before is None or before<AT-300000,LastGroupConflicting=len(before_values)!=1,
                PrivateLastGroup=dict(At=before,Values=sorted(before_values)),
                PrivateFirstGroup=dict(At=after,Values=sorted(after_values)),
                OriginalCompletePacketComparisons=wire_checked,OriginalSources=sources,Coverage=core.union(ranges),
                MinuteGroups=[dict(At=t,Groups=n) for t,n in sorted(minute.items())],
                PrivateGroups=[dict(At=t,Values=sorted(v)) for t,v in sorted(groups.items())]))
            write(work/"boundary-input.json",dict(Rows=rows,Prior=old,Metrics=dict(metrics)))
    need(len(rows)==26 and metrics["SidePartitionsRestored"]==26,"CHARGE_EXACT_26_SIDES")
    write(work/"original-wire-packets.json",original_packets)
    public,_=derive_recipient(key)
    seal_files([(work/"boundary-input.json","boundary-input.json"),(work/"original-wire-packets.json","original-wire-packets.json")],
        OUT/"protected-boundary",public,os.environ["GITHUB_RUN_ID"],p["Study"],sha(work/"boundary-input.json"),
        complete=True,protocol_sha=sha(REG))
    write(OUT/"input-binding.json",dict(Study=p["Study"],InputSha256=sha(work/"boundary-input.json"),
        OriginalWireSha256=sha(work/"original-wire-packets.json"),PriorChargeSource=p["SourceCommit"],
        Metrics=dict(metrics),PreparationSeconds=str(time.monotonic()-started),RawPricesPublished=False,
        AllAnnualPartitionsRedecoded=False,KeyDurabilityCertified=False))
    for stage in "ABCDEFG":shutil.rmtree(work/("checkpoint-"+stage))
    for folder in archives.values():shutil.rmtree(folder)
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"CHARGE_BOUNDARY_CREDENTIAL_FREE")
    binding=read(OUT/"input-binding.json")
    need(sha(work/"boundary-input.json")==binding["InputSha256"] and
        sha(work/"original-wire-packets.json")==binding["OriginalWireSha256"],"CHARGE_BOUNDARY_PREFLIGHT")
    data=read(work/"boundary-input.json");rows=[]
    for r in data["Rows"]:
        published={k:v for k,v in r.items() if not k.startswith("Private")}
        published["AtChargeMinuteObservedGroups"]=sum(x["Groups"] for x in r["MinuteGroups"] if x["At"]==AT)
        rows.append(published)
    write(OUT/"boundary-parity.json",rows)
    write(OUT/"summary.json",dict(Study=p["Study"],ChargeAt=AT,SidePartitions=len(rows),Metrics=data["Metrics"],
        OriginalWireAndCanonicalParity=True,PriorCacheClockParity=True,
        EmptyChargeMinuteSides=sum(r["AtChargeMinuteObservedGroups"]==0 for r in rows),
        SourcePauseHypothesis="COMPARE_PER_SYMBOL_SESSION_AND_ROLLOVER_NOT_UNIVERSAL_CAUSE_CERTIFICATION",
        AllAnnualPartitionsRedecoded=False,OriginalStrategiesReplayed=0,SourceBrokerRequests=0,Orders=0,
        FundingAdjusted=False,PortfolioNetAdjusted=False,HistoricalSessionCertified=False,IndependentConfirmation=False))
def literal():
    class Tick:
        def __init__(self,t,v):self.timestamp=t;self.tick=v
    class Res:
        tickData=[Tick(1000,100),Tick(-1,-1),Tick(-2,2)];hasMore=False
        def IsInitialized(self):return True
        def HasField(self,k):return k=="hasMore"
    need(wire_ticks(Res(),900,1100)==[(1000,100),(999,99),(997,101)],"CHARGE_SIGNED_DELTA_LITERAL")
    bad=Res();bad.hasMore=True
    try:wire_ticks(bad,900,1100)
    except Exception:pass
    else:raise AssertionError("CHARGE_INCOMPLETE_WIRE_ACCEPTED")
    print("TARGETED_ORIGINAL_WIRE_SIGNED_DELTA_AND_HASMORE_PREFLIGHT_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
