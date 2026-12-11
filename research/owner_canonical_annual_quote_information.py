"""Annual accession accounting and a new endpoint quote-economic information test.

The sample is calendar-fixed, including absent partitions. Neither spread-adjusted
endpoint movement nor a supported quote certifies a fill, path, funding or EUR NET.
No original policy replay or complete checkpoint restore is performed.
"""
import argparse,bisect,collections,datetime,math,os,shutil,sqlite3,statistics,tempfile
from pathlib import Path
from . import owner_canonical_annual_increment as inc
from . import owner_canonical_partition_checkpoint as cp
from . import owner_canonical_source_store as core
from . import owner_canonical_source_ingest as ingest
from . import owner_annual_h1_adaptive_prediction as h1
from . import owner_annual_context_m15_tick_extension as annual
from . import source_history_universe as src
from . import owner_eer1_source as custody
from .ctrader_proto import OpenApiMessages_pb2 as m
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
import json

REG=Path("ops/canonical-annual-quote-information-20261211.json")
STUDY="OWNER_CANONICAL_ANNUAL_QUOTE_INFORMATION_1"
DAY=core.DAY
STEP=900000
AGE=30000
STAGES=("EARLY","EARLY_04_06","A","B","C","D","E","F")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and [x[0] for x in p["AggregatePins"]]==list(STAGES) and
        [x[0] for x in p["LaterCheckpoints"]]==["D","E","F"] and
        p["CanonicalRecords"]==381932539 and p["CanonicalPartitions"]==6510 and
        p["FinalManifest"]=="fd83c87761bd035e73e7bb29145ab742dd5b2b948f12eba96bc43d3395721fda" and
        p["ReportedCampaignRecords"]==524143829 and p["SupplementRecords"]==36729 and
        sum(x[4] for x in p["AggregatePins"])==p["ReportedCampaignRecords"]+p["SupplementRecords"] and
        sum(x[4] for x in p["AggregatePins"][2:])==p["CanonicalRecords"] and
        p["Sample"]=="ALL_WEDNESDAYS_UTC_WITHIN_REGISTERED_YEAR" and p["GridMinutes"]==15 and
        p["HorizonsMinutes"]==[15,60] and p["QuoteAgeMs"]==p["LaterObservationLagMs"]==AGE and
        p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["PortfolioEvaluated"] and not p["IndependentConfirmation"],"ANNUAL_QUOTE_REGISTRATION")
    inc.registered()
    return p

def registered_sources():
    a=read(ingest.REG);b=read(ingest.INCREMENT);c=read(cp.REG);d=cp.increment_c_registration();q=inc.registered()
    return dict(EARLY=[a["Initial"],*a["WeekSources"]],EARLY_04_06=b["WeekSources"],A=c["WeekSources"][:2],
        B=c["WeekSources"][2:],C=d["WeekSources"],**{x["Stage"]:x["WeekSources"] for x in q["Stages"]})

def reconcile(work,out):
    p=check();specs=registered_sources()
    campaign=read(Path("ops/annual-view-campaign-20261210-04.json"));probe=read(Path("ops/annual-probe-reconciliation-20261210.json"))
    public=[(campaign["InitialFullDayPublicArtifact"],campaign["InitialFullDayRun"],campaign["InitialFullDayPublicSha256"])]
    public += [(x["Artifact"],x["Run"],x["Sha256"]) for x in campaign["Prior"]+probe["CampaignSummaries"]]
    all_specs=[x for label in STAGES for x in specs[label]]
    need(len(public)==len(set(public))==len(all_specs) and set(public)=={tuple(x["Public"]) for x in all_specs} and
        len({x["Protected"][0] for x in all_specs})==len(all_specs),"ANNUAL_EXACT_CAMPAIGN_SOURCE_ROSTER")
    work.mkdir(parents=True,mode=0o700,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    logical={};early={};source_counts=[];stages=[]
    for label,artifact,run,digest,expected in p["AggregatePins"]:
        folder=work/label;ingest.verified_download(artifact,run,digest,folder);a=read(folder/"summary.json")
        s=a["ChangedPartitionSummary"] if label in ("D","E","F") else a
        rows=s["PartitionReceipts"]
        need(len(rows)==s["Partitions"]==len({x["Partition"] for x in rows}),"ANNUAL_AGGREGATE_PARTITION_ROSTER")
        need([x["Artifact"] for x in a["Sources"]]==[x["Protected"][0] for x in specs[label]] and
            [x["Run"] for x in a["Sources"]]==[x["Protected"][1] for x in specs[label]],"ANNUAL_STAGE_SOURCE_BINDING")
        counts=[]
        for x,spec in zip(a["Sources"],specs[label]):
            q=work/("source-"+str(x["Artifact"]));ingest.verified_download(*spec["Public"],q)
            y=read(q/"summary.json")
            n=y["NewTickRecords"] if label=="EARLY" and spec==specs["EARLY"][0] else y["NewAcceptedTickRecords"]
            need(str(y["RunId"])==str(x["Run"]) and n==x["Ticks"] and y["VerifiedPackets"]==x["Packets"],
                "ANNUAL_ACCEPTED_SOURCE_COUNT")
            counts.append(dict(Protected=spec["Protected"],Public=spec["Public"],Ticks=n,VerifiedPackets=x["Packets"],
                Bars=x.get("Bars",0),UnverifiedPackets=x.get("UnverifiedPackets",0)))
            shutil.rmtree(q)
        source_counts.extend(counts)
        supplement=a["Supplement"]["NewRecords"] if label=="D" else 0
        need(supplement==(p["SupplementRecords"] if label=="D" else 0) and sum(x["Ticks"] for x in counts)+supplement==expected,
            "ANNUAL_STAGE_NEW_ACCESSION_COUNT")
        tickrows=[x for x in rows if x["Semantic"] in ("TICK_BID","TICK_ASK")]
        need(sum(x["ObservationRecords"] for x in tickrows)==sum(v["ObservationRecords"] for k,v in s["BySemantic"].items() if k.startswith("TICK_")),
            "ANNUAL_STAGE_TICK_SUM")
        dest=early if label.startswith("EARLY") else logical
        overlaps=set(dest)&{x["Partition"] for x in tickrows}
        if label.startswith("EARLY"):
            # Earlier protected-runner-only batches are separate accessions,
            # even if some partition IDs overlap.
            for x in tickrows:
                dest[x["Partition"]]=dest.get(x["Partition"],0)+x["ObservationRecords"]
        else:
            prior_total=sum(x["ObservationRecords"] for x in dest.values())
            for x in tickrows:
                old=dest.get(x["Partition"])
                need(old is None or old["Semantic"]==x["Semantic"] and x["ObservationRecords"]>=old["ObservationRecords"],"ANNUAL_STAGE_MONOTONE")
                dest[x["Partition"]]=x
            total=sum(x["ObservationRecords"] for x in dest.values())
            need(total==prior_total+expected,"ANNUAL_STAGE_LOGICAL_UNION_COUNT")
            if label in ("D","E","F"):
                need(a["LogicalRecordsAfter"]==total and a["LogicalPartitions"]==len(dest),"ANNUAL_STAGE_PUBLIC_LOGICAL_IDENTITY")
        stages.append(dict(Stage=label,Artifact=artifact,Run=run,ArchiveSha256=digest,NewRecords=expected,
            TickPartitions=len(tickrows),OverlappingPriorPartitionIds=len(overlaps),NonTickRecords=sum(x["ObservationRecords"] for x in rows if x not in tickrows),
            SummarySha256=sha(folder/"summary.json"),AggregateManifest=s["ManifestSHA256"]))
        if label=="F":need(a["LogicalManifestSHA256"]==p["FinalManifest"] and a["AllLaterCampaignShardsIntegrated"],"ANNUAL_FINAL_MANIFEST")
        shutil.rmtree(folder)
    earlier=sum(early.values());final=sum(x["ObservationRecords"] for x in logical.values())
    need(final==p["CanonicalRecords"] and len(logical)==p["CanonicalPartitions"] and
        sum(x["Ticks"] for x in source_counts)==p["ReportedCampaignRecords"] and
        earlier==p["ReportedCampaignRecords"]-final+p["SupplementRecords"],"ANNUAL_FINAL_ACCOUNTING")
    overlap=set(early)&set(logical)
    write(out/"summary.json",dict(Study=STUDY,ReportedCampaignRecords=p["ReportedCampaignRecords"],CanonicalABCDEF=final,
        CanonicalPartitions=len(logical),EarlierAcceptedRunnerOnlyRecords=earlier,SupplementOutsideCampaign=p["SupplementRecords"],
        ArithmeticDifference=p["ReportedCampaignRecords"]-final,UnexplainedAccountingRecords=0,
        EarlierPartitionIds=len(early),EarlierOnlyPartitionIds=len(set(early)-set(logical)),SharedPartitionIds=len(overlap),
        EarlierRecordsInSharedPartitions=sum(early[x] for x in overlap),
        CanonicalRecordsInSharedPartitions=sum(logical[x]["ObservationRecords"] for x in overlap),
        EarlierRecordsInEarlierOnlyPartitions=sum(early[x] for x in set(early)-set(logical)),Stages=stages,Sources=source_counts,
        OriginalH1BarsSeparate=78605,OriginalM15BarsSeparate=sum(x["Bars"] for x in source_counts),
        FullPhysicalUnionCertified=False,IdenticalMarketEventsCertified=False,SharedPartitionIsNotDuplicateEvent=True,
        EarlierOriginalPacketsReprocessed=0,ProtectedArchivesRestored=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        PortfolioEvaluated=False,IndependentConfirmation=False))
    print("ANNUAL_ACCESSION_ACCOUNTING",final,earlier,len(overlap),flush=True)

def load_chain(p,work,key):
    specs=registered_sources();q=inc.registered();parents=inc.Parents()
    old=read(Path("ops/canonical-source-20261210-06.json"))
    chain=cp.chain_registration();c=cp.increment_c_registration()
    pins=[[x[0],x[1],x[2],x[4]] for x in old["Checkpoints"]]+p["LaterCheckpoints"]
    for stage,artifact,run,digest in pins:
        pin=[artifact,run,digest];folder=work/("checkpoint-"+stage);ingest.verified_download(*pin,folder)
        ids=[x["Protected"][0] for x in specs[stage]]
        if stage=="D":ids.insert(0,q["Supplement"][0])
        manifest=inc.read_manifest(folder,key,str(run),stage,ids)
        parent=manifest["Parent"]
        if stage=="A":need(parent is None,"QUOTE_PARENT_A")
        elif stage=="B":
            aid,arun,asha=chain["A"];need(parent==dict(Artifact=aid,Run=arun,SHA256=asha),"QUOTE_PARENT_B")
        elif stage=="C":
            need(parents.records()==c["ParentObservationRecords"] and parents.logical()==c["ParentLogicalManifestSha256"] and
                parent==dict(A=chain["A"],B=chain["B"],LogicalManifestSHA256=c["ParentLogicalManifestSha256"],Proof=c["ParentReadback"]),"QUOTE_PARENT_C")
        else:need(parent==dict(PriorCheckpoints=parents.pins,LogicalManifestSHA256=parents.logical(),LogicalRecords=parents.records()),"QUOTE_PARENT_DEF")
        parents.add(folder,manifest,pin)
    need(parents.records()==p["CanonicalRecords"] and len(parents.rows)==p["CanonicalPartitions"] and parents.logical()==p["FinalManifest"],"QUOTE_EXACT_FINAL_CHAIN")
    return parents

def roster(work,key):
    # Reuse the authenticated original roster only; no H1 forecast or label replay.
    p=h1.check();folder=work/"original-roster";ingest.verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalZipSha256"],folder)
    receipt=read(folder/"receipt.json");run=str(p["OriginalRun"])
    payload=custody.unpack(folder,receipt["Sealed"],key,run)
    need(receipt["RunId"]==payload["RunId"]==run and receipt["Sealed"]["plainSha256"]==p["OriginalPlainSha256"] and
        receipt["CaptureComplete"] and payload["CaptureComplete"] and payload["Orders"]==0 and not payload["CloudActivated"],"QUOTE_ROSTER_SOURCE")
    packets=payload["Packets"];need(len(packets)==receipt["Requests"]==469,"QUOTE_ROSTER_PACKET_COUNT")
    account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    response=src.decode(packets[0]["resType"],packets[0]["res"])
    need(src.original_account(account) and src.matching(response,m.ProtoOASymbolsListRes,account),"QUOTE_ROSTER_ACCOUNT_BINDING")
    symbols=annual.check()["Symbols"];result={}
    for symbol in symbols:
        rows=[x for x in response.symbol if x.symbolName==symbol]
        need(len(rows)==1,"QUOTE_SYMBOL_IDENTITY")
        result[symbol]=int(rows[0].symbolId)
    need(len(set(result.values()))==len(result)==13,"QUOTE_ROSTER_13")
    shutil.rmtree(folder)
    return result

def domain(identifier,side):
    return dict(Provider="CTRADER_OPEN_API_PEPPERSTONE_ORIGINAL_ACCOUNT",AccountCommitment=src.HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT,
        InstrumentId=identifier,Semantic="TICK_"+side,WirePriceScale=100000,Decoder="MXM_SIGNED_DELTA_V1")
def covered(intervals,a,b):
    if a>b:return False
    i=bisect.bisect_right(intervals,[a,10**18])-1
    return i>=0 and intervals[i][0]<=a<=b<=intervals[i][1]
def project(values,clocks,coverage):
    # Last price observed at or before each clock. Exact duplicate values
    # do not change a quote; conflicting prices at one latest clock do.
    # No tick-event multiplicity or cross-side order is inferred.
    bins=[None]*len(clocks)
    for t,v in values:
        i=bisect.bisect_left(clocks,t)
        if i==len(clocks):continue
        old=bins[i]
        if old is None or t>old[0]:bins[i]=(t,v)
        elif t==old[0] and old[1]!=v:bins[i]=(t,None)
    last=None;result={}
    for i,at in enumerate(clocks):
        if bins[i] is not None:last=bins[i]
        if last is not None and last[1] is not None and last[1]>0 and 0<=at-last[0]<=AGE and covered(coverage,last[0],at):
            result[at]=last
    return result
def read_side(parents,key,work,identifier,side,day,clocks,metrics):
    d=domain(identifier,side);name=core.digest(core.canon([d,day]));history=parents.rows.get(name)
    if not history:
        metrics["AbsentSidePartitions"]+=1;return {},[]
    row,folder,run=history[-1];target=work/(name+".sqlite3")
    inc.restore_part(folder,row,key,run,target)
    metrics["RestoredSidePartitions"]+=1;metrics["RestoredBytes"]+=row["Bytes"];metrics["ObservationRecordsRead"]+=row["ObservationRecords"]
    try:
        with sqlite3.connect(target.resolve().as_uri()+"?mode=ro",uri=True) as db:
            need(json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])==[d,day],"QUOTE_PARTITION_DOMAIN")
            p=core.Partition.__new__(core.Partition);p.db=db;p.domain=d;p.day=day;p.compact=True
            records=db.execute("SELECT id,lo,hi,complete FROM accessions ORDER BY id").fetchall()
            intervals=core.union([[a,b] for _,a,b,c in records if c])
            def values():
                for sid,_,_,_ in records:yield from p.read(sid)
            return project(values(),clocks,intervals),intervals
    finally:target.unlink()

def sample_days():
    a=annual.check()
    return [day for day in range(a["FromMs"],a["UntilMs"],DAY)
        if datetime.datetime.fromtimestamp(day/1000,datetime.timezone.utc).weekday()==2]
def prepare(work):
    cp.owner_scope();p=check();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    work.mkdir(parents=True,mode=0o700,exist_ok=False)
    symbols=roster(work,key);parents=load_chain(p,work,key)
    metrics=collections.Counter();coverage=[];rows=[]
    for day in sample_days():
        # No cross-day carry or lookahead. Both horizons share decision grid.
        origins=list(range(day+STEP+15000,day+DAY-3600000-AGE,STEP))
        clocks=sorted({t+offset for t in origins for offset in (-STEP,0,AGE,STEP,STEP+AGE,3600000,3600000+AGE)})
        for symbol,identifier in symbols.items():
            b,bc=read_side(parents,key,work,identifier,"BID",day,clocks,metrics)
            a,ac=read_side(parents,key,work,identifier,"ASK",day,clocks,metrics)
            count=collections.Counter()
            def quote(t):
                if t not in b or t not in a or b[t][1]>a[t][1]:return None
                return b[t][0],a[t][0],b[t][1],a[t][1]
            for at in origins:
                previous,current=quote(at-STEP),quote(at)
                for minutes in (15,60):
                    count["Requested"]+=1
                    if previous is None or current is None:count["FeatureUnknown"]+=1;continue
                    mid=(current[2]+current[3])/2
                    move=(current[2]+current[3]-previous[2]-previous[3])/2
                    sign=(move>0)-(move<0);wide=current[3]-current[2]>abs(move)
                    entry=quote(at+AGE);end=at+minutes*60000;exit=quote(end+AGE)
                    y=None
                    if entry and exit and max(entry[:2])>at and max(exit[:2])>end and covered(bc,at,end+AGE) and covered(ac,at,end+AGE):
                        y=[10000*(exit[2]-entry[3])/mid,10000*(entry[2]-exit[3])/mid]
                        count["EndpointKnown"]+=1
                    else:count["EndpointUnknown"]+=1
                    rows.append(dict(Symbol=symbol,At=at,AvailableAt=end+AGE,H=minutes,Sign=sign,Wide=wide,Y=y))
            coverage.append(dict(Symbol=symbol,Day=day,**count))
        print("ANNUAL_QUOTE_SAMPLE_DAY",day,flush=True)
    # Private derived feature/label input only. Never upload source or row-level prices.
    write(work/"features.json",rows)
    write(work/"coverage.json",dict(Metrics=dict(metrics),Coverage=coverage,Days=len(sample_days()),Symbols=len(symbols),
        DerivedInputSha256=sha(work/"features.json"),CanonicalManifest=p["FinalManifest"]))
    for stage in ("A","B","C","D","E","F"):shutil.rmtree(work/("checkpoint-"+stage))

def fit(history,side,cutoff):
    if len(history)<24:return None
    days=collections.defaultdict(list)
    for x in history:
        need(x["AvailableAt"]<cutoff and x["Y"] is not None,"QUOTE_STRICT_MATURE_FIT")
        days[x["AvailableAt"]//DAY].append(x["Y"][side])
    if len(days)<5:return None
    means=[statistics.mean(v) for v in days.values()]
    mean=statistics.mean(means);prob=statistics.mean(sum(y>0 for y in v)/len(v) for v in days.values())
    loss=statistics.mean(statistics.mean(max(0,-y) for y in v) for v in days.values())
    values=sorted((y,1/len(days)/len(v)) for v in days.values() for y in v)
    total=0.;q10=values[-1][0]
    for value,weight in values:
        total+=weight
        if total>=.1:q10=value;break
    return dict(Mean=mean,Probability=prob,Loss=loss,Q10=q10,DayScoreSE=statistics.stdev(means)/math.sqrt(len(means)),
        Rows=len(history),Days=len(days),Latest=max(x["AvailableAt"] for x in history))
def evaluate(work,out):
    p=check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"QUOTE_CREDENTIAL_FREE")
    coverage=read(work/"coverage.json");need(coverage["DerivedInputSha256"]==sha(work/"features.json") and coverage["CanonicalManifest"]==p["FinalManifest"],"QUOTE_FEATURE_BINDING")
    rows=json.loads((work/"features.json").read_text());groups=collections.defaultdict(list)
    need(len({(x["Symbol"],x["At"],x["H"]) for x in rows})==len(rows),"QUOTE_UNIQUE_DECISION")
    for x in rows:groups[x["Symbol"],x["H"]].append(x)
    scores=collections.defaultdict(collections.Counter);choices=collections.defaultdict(collections.Counter);population=collections.Counter()
    split=1743465600000 # 2025-04-01 UTC, not an unexposed holdout.
    for (symbol,h),group in sorted(groups.items()):
        group.sort(key=lambda x:x["At"]);history=[];known=sorted((x for x in group if x["Y"] is not None),key=lambda x:x["AvailableAt"]);k=0;last=None;cache={}
        for x in group:
            cutoff=x["At"]//DAY*DAY;phase="FIRST_HALF_EXPOSED" if x["At"]<split else "SECOND_HALF_EXPOSED"
            population[(h,phase,"FeatureKnown")]+=1
            if cutoff!=last:
                last=cutoff;cache={}
                while k<len(known) and known[k]["AvailableAt"]<cutoff:history.append(known[k]);k+=1
            fkey=x["Sign"],x["Wide"]
            if fkey not in cache:
                local=[z for z in history if z["Sign"]==x["Sign"]];context=[z for z in local if z["Wide"]==x["Wide"]]
                fits={name:[fit(s,side,cutoff) for side in (0,1)] for name,s in (("PRIOR",history),("LOCAL",local),("SPREAD",context))}
                cache[fkey]=fits if all(a is not None for pair in fits.values() for a in pair) else None
            fits=cache[fkey]
            if fits is None:population[(h,phase,"InsufficientMatchedSupport")]+=1;continue
            population[(h,phase,"ForecastSupported")]+=1
            # Decide all methods without current realized Y.
            selected={}
            for name,pair in fits.items():
                scores_lower=[z["Mean"]-z["DayScoreSE"] for z in pair]
                side=max(range(2),key=lambda i:(scores_lower[i],-i))
                selected[name]=side if scores_lower[side]>0 else None
            y=x["Y"]
            for name,side in selected.items():
                s=choices[h,phase,name];s["Clocks"]+=1
                if side is None:s["Wait"]+=1
                elif y is None:s["UnknownSelected"]+=1
                else:s["KnownSelected"]+=1;s["SelectedBps"]+=y[side];s["PositiveSelected"]+=int(y[side]>0)
            if y is None:population[(h,phase,"UnknownSupportedTarget")]+=1;continue
            population[(h,phase,"KnownSupportedTarget")]+=1
            for side,value in enumerate(y):
                for name,pair in [*fits.items(),("ZERO",None)]:
                    f=pair[side] if pair is not None else dict(Mean=0.,Probability=.5)
                    s=scores[h,phase,side,name];s["N"]+=1;s["MseSum"]+=(f["Mean"]-value)**2
                    s["BrierSum"]+=(f["Probability"]-int(value>0))**2
                    if pair is not None:
                        s["LossMaeSum"]+=abs(f["Loss"]-max(0,-value));s["BelowQ10"]+=int(value<f["Q10"])
    def metric(k,s):
        n=s["N"];return dict(H=k[0],Phase=k[1],Side=("LONG","SHORT")[k[2]],Method=k[3],N=n,
            MseBpsSquared=s["MseSum"]/n,Brier=s["BrierSum"]/n,
            LossMaeBps=s["LossMaeSum"]/n if k[3]!="ZERO" else None,
            BelowQ10Fraction=s["BelowQ10"]/n if k[3]!="ZERO" else None)
    for h,phase,side,_ in scores:
        need(len({scores[h,phase,side,z]["N"] for z in ("PRIOR","LOCAL","SPREAD","ZERO")})==1,"QUOTE_MATCHED_EVALUATION")
    out.mkdir(parents=True,exist_ok=False)
    report=dict(Study=STUDY,Source=coverage,Population=[dict(H=k[0],Phase=k[1],Status=k[2],Count=n) for k,n in sorted(population.items())],
        Scores=[metric(k,s) for k,s in sorted(scores.items())],
        Choices=[dict(H=k[0],Phase=k[1],Method=k[2],Clocks=s["Clocks"],Wait=s["Wait"],KnownSelected=s["KnownSelected"],
            UnknownSelected=s["UnknownSelected"],PositiveSelected=s["PositiveSelected"],MeanSelectedBps=s["SelectedBps"]/s["KnownSelected"] if s["KnownSelected"] else None)
            for k,s in sorted(choices.items())],
        QuoteEndpointOnly=True,SpreadIncluded=True,CommissionFundingSlippageAndEurConversionNotModeled=True,
        ActualFillCertified=False,PathRiskCertified=False,SampleNotWholeYear=True,HistoricalReceiptArrivalNotLiveWitness=True,
        DayScoreSEIsSensitivityNotConfidence=True,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        PortfolioEvaluated=False,IndependentConfirmation=False)
    write(out/"summary.json",report)
    for row in report["Scores"]:print("ANNUAL_QUOTE_SCORE",row,flush=True)
    for row in report["Choices"]:print("ANNUAL_QUOTE_CHOICE",row,flush=True)

def literal():
    check()
    c=[100,200,300,400]
    need(project([(90,10),(90,10),(190,11),(190,12),(290,13),(401,14)],c,[[0,300]])==
        {100:(90,10),300:(290,13)},"QUOTE_CONFLICT_FUTURE_COVERAGE_LITERAL")
    need(project([(90,10)],c,[[90,99],[101,300]])=={},"QUOTE_COVERAGE_GAP_LITERAL")
    rows=[dict(AvailableAt=(d+1)*DAY-1,Y=[float(d),-float(d)]) for d in range(5) for _ in range(5)]
    a=fit(rows,0,6*DAY)
    need(a is not None and a["Mean"]==2 and a["Rows"]==25 and a["Days"]==5 and a["Latest"]<6*DAY,"QUOTE_DAY_BALANCE_LITERAL")
    need(fit(rows[:20],0,6*DAY) is None,"QUOTE_INSUFFICIENT_LITERAL")
    need(len(sample_days())==52,"QUOTE_FIXED_SAMPLE_DAYS")
    print("ANNUAL_QUOTE_LITERAL_SUCCESS",flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","reconcile","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="reconcile":reconcile(v.work,v.out)
    else:evaluate(v.work,v.out)
