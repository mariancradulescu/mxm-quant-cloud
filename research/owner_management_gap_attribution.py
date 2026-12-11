"""Exact first-day quote/path attribution for conserved failed management domains.
Only the original roster and relevant day shards are decrypted. No replay,
held-action label regeneration, funding assumption, or position decision.
"""
import argparse,bisect,collections,gzip,json,os,shutil,subprocess,time
from pathlib import Path
from . import funded_history_economic_development as source
from . import owner_common_remaining_population as original
from . import integrated_market_readback as marks
from . import integrated_market_source as scope
from . import owner_canonical_partition_checkpoint as cp
from .custody import unseal_new
from .decode import need
from .guard import CaptureContractError
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/management-gap-attribution-20261211.json")
STUDY="OWNER_MANAGEMENT_ORIGINAL_DAY_GAP_ATTRIBUTION_1"
def check():
    p=json.loads(REG.read_text())
    need(p=={"Study":"OWNER_MANAGEMENT_ORIGINAL_DAY_GAP_ATTRIBUTION_1","OriginalSource":[14681352119,44824462289,"5f6b232d2e8b892da3e9488399f65c72fe1bb2ff8c908dfff3e9f2661d81dec8"],"OriginalPublic":[14681397091,44824462289,"06c0181ba732c8fcf70ffe554d532522daa2e5af6e83336baad665028aeae5ed"],"OriginalRecovery":[14709905618,44910122403,"de2b998117180e9e364be5d9e7d81851449db4ab0a8dc8dee3e94244fa885f64"],"ConservedReadback":"evidence/remaining-incremental/48656552289/native-state-readback.json","ConservedReadbackBlob":"980968442d0715b1b4094579adc8d19de21c0e37","SourceDay":1785110400000,"DecisionClocks":[1785124815000,1785128415000],"Through":1785137535000,"GridMs":30000,"OffsetMs":15000,"MaxSideAgeMs":30000,"OriginalDomains":12,"BranchStatesRestored":0,"BranchStatesRecomputed":0,"BrokerRequests":0,"Orders":0,"CloudActivated":False,"ManagementQualified":False},"MANAGEMENT_GAP_REGISTRATION")
    need(all(p[k]==v for k,v in original.PINS.items()) and p["SourceDay"]==scope.FUNDED_HISTORY.start and
        p["MaxSideAgeMs"]==marks.MAX_SIDE_AGE and p["OffsetMs"]==marks.FRAME_OFFSET,"MANAGEMENT_GAP_SOURCE_SCOPE")
    path=Path(p["ConservedReadback"])
    need(subprocess.check_output(["git","hash-object",str(path)],text=True).strip()==p["ConservedReadbackBlob"],"MANAGEMENT_GAP_CONSERVED_READBACK_BLOB")
    report=json.loads(path.read_text())
    rows=report["Domains"]
    need(len(rows)==p["OriginalDomains"] and sorted({x["DecisionAt"] for x in rows})==p["DecisionClocks"] and
        max(w["LastAt"] for x in rows for w in x["EndpointWitnesses"])==p["Through"] and
        all(x["NativeCauseFlags"]["GapChunks"]==1 for x in rows) and report["NativeStatesRecomputed"]==0 and
        not report["PortfolioQualified"] and report["Orders"]==0 and not report["CloudActivated"],"MANAGEMENT_GAP_DOMAIN_BINDING")
    return p
def classify(at,bid,ask,stamps,age=30000,interval=30000):
    sides=(bid,ask);names=("BID","ASK")
    now=[bisect.bisect_right(ts,at)-1 for ts in stamps]
    current=[];interior=[];all_conflicts=[]
    for name,i,ts,rows in zip(names,now,stamps,sides):
        if i<0:current.append(name+"_NO_PRIOR_OBSERVATION");continue
        if at-ts[i]>age:current.append(name+"_LATEST_STALE")
    if not current:
        latest=[r[i][1] for r,i in zip(sides,now)]
        if latest[0]<=0 or latest[1]<latest[0]:current.append("CROSSED_OR_NONPOSITIVE")
        for name,i,ts,rows in zip(names,now,stamps,sides):
            if i>0 and ts[i-1]==ts[i] and rows[i-1][1]!=rows[i][1]:current.append(name+"_ADJACENT_SAME_TIMESTAMP_CONFLICT")
            lo=bisect.bisect_left(ts,ts[i])
            if any(rows[j][1]!=rows[i][1] for j in range(lo,i)):all_conflicts.append(name+"_ANY_SAME_TIMESTAMP_CONFLICT")
    if not current:
        for name,i,ts,rows in zip(names,now,stamps,sides):
            start=bisect.bisect_right(ts,at-interval)-1
            if start<0:interior.append(name+"_PATH_START_NO_OBSERVATION")
            elif at-interval-ts[start]>age:interior.append(name+"_PATH_START_STALE")
            if any(ts[j+1]-ts[j]>age for j in range(max(0,start),i)):interior.append(name+"_PATH_INTERIOR_STALE_GAP")
    return current,interior,all_conflicts
def run(work,out):
    cp.owner_scope();p=check();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();start=time.monotonic()
    work.mkdir(parents=True,mode=0o700,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    for k,d in (("OriginalSource","cipher"),("OriginalPublic","public"),("OriginalRecovery","recovery")):
        verified_download(*p[k],work/d)
    original_receipt,manifest,selected=source.verify_recovery_binding((work/"public"/"source.json").read_bytes(),
        (work/"recovery"/"recovery-receipt.json").read_bytes(),(work/"recovery"/"coverage-manifest.json").read_bytes(),
        (work/"recovery"/"gap-requests.json").read_bytes())
    shard_rows={x["File"]:x for x in original_receipt["Shards"]}
    need(len(shard_rows)==len(original_receipt["Shards"]) and {f.name for f in (work/"cipher").glob("*.enc")}==set(shard_rows),
        "MANAGEMENT_GAP_ORIGINAL_ROSTER")
    opened=[]
    def shard(name):
        row=shard_rows[name];cipher=(work/"cipher"/name).read_bytes()
        need(scope.digest(cipher)==row["CipherSha256"],"MANAGEMENT_GAP_CIPHER_SHA")
        plain=unseal_new(cipher,key,str(p["OriginalSource"][1]))
        need(scope.digest(plain)==row["CompressedPlainSha256"],"MANAGEMENT_GAP_PLAIN_SHA")
        opened.append(dict(File=name,CipherBytes=len(cipher),CipherSha256=row["CipherSha256"]))
        return json.loads(gzip.decompress(plain))
    identity=shard("account-contracts.enc")
    pairs=[scope.unpack(x) for x in identity["Identity"]]
    account=pairs[0][0].ctidTraderAccountId
    need(all(q.ctidTraderAccountId==account for q,_ in pairs),"MANAGEMENT_GAP_ACCOUNT_BINDING")
    trader,assets,roster=(r for _,r in pairs[:3])
    need("pepperstone" in trader.trader.brokerName.casefold() and
        {x.assetId:x.name for x in assets.asset}[trader.trader.depositAssetId]=="EUR","MANAGEMENT_GAP_ORIGINAL_BROKER")
    names={x.symbolName:x.symbolId for x in roster.symbol}
    need(set(selected)<={x["Name"] for x in identity["Markets"]} and set(selected)<=set(names),"MANAGEMENT_GAP_SELECTED_ROSTER")
    day=p["SourceDay"];hour=scope.HOUR
    per_market=[];gap_rows=[]
    coverage={ (h["Market"],h["HourUtcMs"]):h for h in manifest["ActiveHourCoverage"] if h["Market"] in selected and day<=h["HourUtcMs"]<day+scope.DAY}
    for market in selected:
        active={t for n,t in coverage if n==market}
        need(all(coverage[market,t]["ResponseCoverage"]=="COMPLETE" for t in active),"MANAGEMENT_GAP_SELECTED_RESPONSE_COVERAGE")
        windows=list(scope.tick_windows(day,active));name=f"{market}-{day}-ticks.enc"
        if windows:
            data=shard(name);need(data["Name"]==market and data["Day"]==day,"MANAGEMENT_GAP_SHARD_IDENTITY")
            ticks,stats=marks.reconcile_tick_pages(data["Raw"],account,names[market],windows)
            need(all(v["TerminalMilliseconds"]==sum(b-a+1 for a,b in windows) for v in stats.values()),"MANAGEMENT_GAP_TERMINAL_COVERAGE")
            del data
        else:
            need(name not in shard_rows,"MANAGEMENT_GAP_UNPLANNED_SHARD")
            ticks={e.BID:[],e.ASK:[]}
        bid,ask=ticks[e.BID],ticks[e.ASK];stamps=([r[0] for r in bid],[r[0] for r in ask])
        observed={q["At"]:q for q in marks.minute_marks(day,bid,ask,interval=p["GridMs"])}
        complete=collections.Counter(q["At"]//hour*hour for q in observed.values() if q["Path"]["Complete"] and q["At"]//hour*hour in active)
        for t in active:
            h=coverage[market,t]
            for side,ts in zip(("BID","ASK"),stamps):
                n=bisect.bisect_left(ts,t+hour)-bisect.bisect_left(ts,t)
                need(n==h["SideEvidence"][side]["ObservedTicks"],"MANAGEMENT_GAP_HOUR_TICK_PARITY")
            need(complete[t]==h["ReplayUsableMarks"],"MANAGEMENT_GAP_ORIGINAL_PATH_MARK_PARITY")
        count=collections.Counter();causes=collections.Counter()
        for at in range(day+p["OffsetMs"],p["Through"]+1,p["GridMs"]):
            count["RequestedClocks"]+=1
            if at//hour*hour not in active:
                count["OutsideOriginalActiveHours"]+=1;continue
            count["CompleteResponseClocks"]+=1
            current,path,all_conflicts=classify(at,bid,ask,stamps,p["MaxSideAgeMs"],p["GridMs"])
            q=observed.get(at)
            need((q is None)==bool(current) and (q is None or q["Path"]["Complete"]==(not path)),"MANAGEMENT_GAP_ORIGINAL_RECIPE_PARITY")
            if current:status="CURRENT_QUOTE_UNAVAILABLE"
            elif path:status="CURRENT_QUOTE_PATH_INCOMPLETE"
            else:status="COMPLETE_NORMALIZED_PATH"
            count[status]+=1
            flags=current+path+all_conflicts
            causes.update(flags)
            if flags:
                gap_rows.append(dict(Market=market,At=at,Status=status,Reasons=flags,
                    AdditionalSameTimestampConflictNotRejectedByOriginal=bool(all_conflicts and not any("SAME_TIMESTAMP_CONFLICT" in f for f in current))))
        per_market.append(dict(Market=market,OriginalActiveHours=len(active),OriginalDayBidRecords=len(bid),OriginalDayAskRecords=len(ask),
            Counts=dict(count),CauseFlags=dict(causes),DayCompletePathMarks=sum(complete.values())))
        print("MANAGEMENT_GAP_MARKET",market,dict(count),dict(causes),flush=True)
    totals=collections.Counter()
    for x in per_market:totals.update(x["Counts"])
    need(totals["CompleteResponseClocks"]==totals["CURRENT_QUOTE_UNAVAILABLE"]+totals["CURRENT_QUOTE_PATH_INCOMPLETE"]+totals["COMPLETE_NORMALIZED_PATH"],
        "MANAGEMENT_GAP_COMPLETE_RESPONSE_CLASSIFICATION")
    write(out/"summary.json",dict(Study=STUDY,SourceDay=day,DecisionClocks=p["DecisionClocks"],Through=p["Through"],
        OriginalDomains=p["OriginalDomains"],Markets=per_market,TotalCounts=dict(totals),GapClockRows=len(gap_rows),OriginalHourMarkParity=True,
        OpenedOriginalShards=opened,OriginalEncryptedShardsInArchive=len(shard_rows),OriginalOtherDaysDecrypted=0,
        BranchStatesRestored=0,BranchStatesRecomputed=0,OriginalPoliciesReplayed=0,NewManagementLabels=0,
        PerClockMarketQuoteCauseRecovered=True,BranchSpecificCausalAttributionCertified=False,HistoricalFundingChargesCertified=False,
        CurrentMarkDoesNotCertifyContinuousPath=True,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ManagementQualified=False,
        IndependentConfirmation=False,WallSeconds=round(time.monotonic()-start,3)))
    write(out/"gap-clocks.json",gap_rows)
    print("MANAGEMENT_GAP_TOTAL",dict(totals),flush=True)
def literal():
    check()
    def f(t,b,a):return classify(t,b,a,([x[0] for x in b],[x[0] for x in a]),30,30)
    need(f(100,[(80,10)],[(80,11)])==([],["BID_PATH_START_NO_OBSERVATION","ASK_PATH_START_NO_OBSERVATION"],[]),"MANAGEMENT_GAP_START_ORACLE")
    need(f(100,[(50,10)],[(90,11)])[0]==["BID_LATEST_STALE"],"MANAGEMENT_GAP_STALE_ORACLE")
    need(f(100,[(70,10),(100,10),(100,12),(100,12)],[(70,13),(100,13)])[2]==["BID_ANY_SAME_TIMESTAMP_CONFLICT"],"MANAGEMENT_GAP_CONFLICT_ORACLE")
    need(f(100,[(60,10),(100,10)],[(70,11),(100,11)])[1]==["BID_PATH_INTERIOR_STALE_GAP"],"MANAGEMENT_GAP_INTERIOR_ORACLE")
    print("MANAGEMENT_GAP_LITERAL_SUCCESS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","run"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    else:run(v.work,v.out)
