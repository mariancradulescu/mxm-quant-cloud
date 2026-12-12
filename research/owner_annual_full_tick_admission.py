"""Join the full accepted annual tick estate to the frozen common-book admission bridge.
Source availability is not monetary eligibility, management profit, or annual qualification.
"""
import argparse,bisect,collections,datetime,gzip,hashlib,json,os,sqlite3,subprocess
from pathlib import Path
from . import owner_annual_ag_quote_decomposition as ag
from . import owner_canonical_annual_quote_information as q
from . import owner_canonical_source_store as core
from . import owner_canonical_annual_increment as inc
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/annual-full-tick-admission-20261212.json")
OUT=Path("evidence/annual-full-tick-admission")
STUDY="OWNER_ANNUAL_FULL_TICK_ADMISSION_1"
DAY=86400000;HOUR=3600000;AGE=30000;OFFSET=15000
def check():
    p=read(REG);a=ag.check()
    need(p["Study"]==STUDY and p["G"]==a["G"] and p["LogicalManifestSha256"]==a["Manifest"] and
        p["TickRecords"]==524180558 and p["PartitionsIncludingBars"]==14235 and
        p["FromMs"]==1727740800000 and p["UntilMs"]==1759276800000 and p["FreshnessMs"]==AGE and
        p["BridgeCommit"]=="239d8902b0b3dc9593a74234c5a225e41690347e" and p["BridgeRun"]==48926269525 and
        p["BridgeSummaryBlob"]=="f3d0952391897f26a31c65c9b45feac2807ea09c" and
        p["BridgePriceIndications"]==151136 and p["SourceBrokerRequests"]==p["Orders"]==0 and
        not any(p[k] for k in ("OriginalForecastsRefitted","OriginalCommonBookReplayed","PortfolioProfitMeasured",
            "HistoricalMonetaryTermsInvented","AnnualEconomicQualification","GlobalTickUniquenessCertified","CloudActivated",
            "IndependentConfirmation")),"ANNUAL_FULL_TICK_REGISTRATION")
    need(q.AGE==AGE,"ANNUAL_POINT_FRESHNESS_UNCHANGED")
    return p
def gitbytes(commit,path,blob=None):
    if blob:need(subprocess.check_output(["git","rev-parse",commit+":"+path],text=True).strip()==blob,"ANNUAL_FULL_BRIDGE_BLOB")
    return subprocess.check_output(["git","show",commit+":"+path])
def point_states(values,clocks,prior):
    bins=[None]*len(clocks)
    for t,v in values:
        need(type(t) is int and type(v) is int and v>0,"ANNUAL_FULL_EXACT_TICK_TYPE")
        i=bisect.bisect_left(clocks,t)
        if i==len(clocks):continue
        old=bins[i]
        if old is None or t>old[0]:bins[i]=(t,v)
        elif t==old[0] and old[1]!=v:bins[i]=(t,None)
    last=prior;result={}
    for i,at in enumerate(clocks):
        if bins[i] is not None:
            current=bins[i]
            if last is None or current[0]>last[0]:last=current
            elif current[0]==last[0] and current[1]!=last[1]:last=(current[0],None)
        result[at]=last
    return result,last
def side(parents,key,work,identifier,which,day,clocks,previous,previous_coverage,metrics):
    domain=q.domain(identifier,which);name=core.digest(core.canon([domain,day]));history=parents.rows.get(name)
    if not history:
        metrics["AbsentSidePartitions"]+=1
        return {at:previous for at in clocks},previous_coverage,previous
    row,folder,run=history[-1];target=work/(name+".sqlite3")
    inc.restore_part(folder,row,key,run,target)
    metrics["RestoredSidePartitions"]+=1;metrics["ObservationRecordsRead"]+=row["ObservationRecords"]
    try:
        with sqlite3.connect(target.resolve().as_uri()+"?mode=ro",uri=True) as db:
            need(json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])==[domain,day],"ANNUAL_FULL_DOMAIN")
            partition=core.Partition.__new__(core.Partition);partition.db=db;partition.domain=domain;partition.day=day;partition.compact=True
            records=db.execute("SELECT id,lo,hi,complete FROM accessions ORDER BY id").fetchall()
            intervals=core.union(previous_coverage+[[a,b] for _,a,b,c in records if c])
            decoded=0
            def values():
                nonlocal decoded
                for accession,_,_,_ in records:
                    for tick in partition.read(accession):
                        decoded+=1
                        yield tick
            states,last=point_states(values(),clocks,previous)
            need(decoded==row["ObservationRecords"],"ANNUAL_FULL_ACTUAL_DECODED_COUNT")
            metrics["DecodedTickRows"]+=decoded
            return states,intervals,last
    finally:target.unlink()
def status(state,at,coverage):
    if state is None:return "NO_OBSERVATION_IN_INTEGRATED_PREFIX"
    stamp,value=state
    if stamp>at:return "FUTURE_OBSERVATION_REFUSED"
    if value is None:return "CONFLICTING_LATEST_TIMESTAMP"
    if not 0<=at-stamp<=AGE:return "STALE_OBSERVATION"
    if not q.covered(coverage,stamp,at):return "SOURCE_COVERAGE_NOT_ESTABLISHED"
    return "SUPPORTED"
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"preparation-status.json",dict(Study=STUDY,Complete=False,DaysCompleted=0))
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["BridgeCommit"]],check=True)
    root="evidence/annual-common-book-admission-bridge"
    summary=json.loads(gitbytes(p["BridgeCommit"],root+"/summary.json",p["BridgeSummaryBlob"]))
    need(summary["Study"]=="OWNER_ANNUAL_COMMON_BOOK_ADMISSION_BRIDGE_1" and summary["PriceIndications"]==p["BridgePriceIndications"] and
        summary["ClockCount"]==8760 and summary["MonthlyRestores"]==11 and summary["FinalCashEur"]==300 and
        not summary["AnnualEconomicQualification"] and summary["FinancialIntents"]==0,"ANNUAL_FULL_BRIDGE_SCOPE")
    index=json.loads(gitbytes(p["BridgeCommit"],root+"/admission-readiness-index.json"));readiness=[]
    for part in index:
        name=part["File"];need(Path(name).name==name,"ANNUAL_FULL_BRIDGE_PATH")
        raw=gitbytes(p["BridgeCommit"],root+"/"+name)
        need(hashlib.sha256(raw).hexdigest()==part["Sha256"],"ANNUAL_FULL_BRIDGE_SHARD_HASH")
        batch=json.loads(raw);need(len(batch)==part["Rows"],"ANNUAL_FULL_BRIDGE_SHARD_ROWS");readiness.extend(batch)
    need(len(readiness)==p["BridgePriceIndications"],"ANNUAL_FULL_BRIDGE_INDICATIONS")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();parents,_=ag.load(work,key,ag.check());roster=q.roster(work,key)
    metrics=collections.Counter();carry={};carry_coverage={};coverage={};calendar=[]
    for number,day in enumerate(range(p["FromMs"],p["UntilMs"],DAY),1):
        clocks=sorted({at+delta for at in range(day+OFFSET,day+DAY,HOUR) for delta in (0,AGE)}|{day+DAY+OFFSET})
        for symbol,identifier in roster.items():
            current={}
            for which in ("BID","ASK"):
                identity=symbol,which
                states,intervals,last=side(parents,key,work,identifier,which,day,clocks,carry.get(identity),
                    carry_coverage.get(identity,[]),metrics)
                carry[identity]=last;carry_coverage[identity]=[[a,b] for a,b in intervals if b>=day+DAY-AGE]
                coverage[identity]=core.union(coverage.get(identity,[])+intervals);current[which]=(states,intervals)
            for at in clocks[:-1]:
                bid,bc=current["BID"];ask,ac=current["ASK"];bs=status(bid[at],at,bc);ass=status(ask[at],at,ac)
                known=bs==ass=="SUPPORTED" and bid[at][1]<=ask[at][1]
                calendar.append(dict(Symbol=symbol,At=at,BidAt=None if bid[at] is None else bid[at][0],
                    AskAt=None if ask[at] is None else ask[at][0],BidStatus=bs,AskStatus=ass,SourcePointKnown=known,
                    CrossedBook=bs==ass=="SUPPORTED" and bid[at][1]>ask[at][1]))
        write(OUT/"preparation-status.json",dict(Study=STUDY,Complete=False,DaysCompleted=number,Metrics=dict(metrics),
            RawPricesPublished=False,Orders=0,SourceBrokerRequests=0))
        if number%30==0:print("ANNUAL_FULL_TICK_DAYS",number,flush=True)
    need(metrics["DecodedTickRows"]==metrics["ObservationRecordsRead"]==p["TickRecords"] and metrics["RestoredSidePartitions"]==9490 and
        not metrics["AbsentSidePartitions"] and len(calendar)==13*365*48,"ANNUAL_FULL_TICK_CENSUS")
    write(work/"point-calendar.json",calendar);write(work/"bridge-readiness.json",readiness)
    write(work/"coverage.json",[dict(Symbol=s,Side=side,Intervals=a) for (s,side),a in coverage.items()])
    files=["point-calendar.json","bridge-readiness.json","coverage.json"]
    write(work/"manifest.json",dict(Study=STUDY,RegistrationSha256=sha(REG),Files={name:sha(work/name) for name in files},
        Metrics=dict(metrics),LogicalManifestSha256=parents.logical(),GlobalUniquenessCertified=False,
        PublicPricesIncluded=False,SourceBrokerRequests=0,Orders=0))
    write(OUT/"preparation-status.json",dict(Study=STUDY,Complete=True,DaysCompleted=365,Metrics=dict(metrics),
        ManifestSha256=sha(work/"manifest.json"),RawPricesPublished=False,Orders=0,SourceBrokerRequests=0))
def write_shards(root,prefix,rows):
    index=[]
    for offset in range(0,len(rows),2048):
        batch=rows[offset:offset+2048];name=prefix+"-"+str(offset//2048).zfill(4)+".json";write(root/name,batch)
        index.append(dict(File=name,Rows=len(batch),Sha256=sha(root/name)))
    write(root/(prefix+"-index.json"),index)
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ANNUAL_FULL_CREDENTIAL_FREE")
    manifest=read(work/"manifest.json")
    need(manifest["RegistrationSha256"]==sha(REG) and manifest["LogicalManifestSha256"]==p["LogicalManifestSha256"] and
        all(sha(work/name)==digest for name,digest in manifest["Files"].items()),"ANNUAL_FULL_INPUT_BINDING")
    calendar=read(work/"point-calendar.json");by={(r["Symbol"],r["At"]):r for r in calendar}
    need(len(by)==len(calendar),"ANNUAL_FULL_POINT_UNIQUE_CLOCKS")
    intervals={(r["Symbol"],r["Side"]):r["Intervals"] for r in read(work/"coverage.json")}
    rows=[];states=collections.Counter();symbols={}
    for original in read(work/"bridge-readiness.json"):
        symbol,at,h=original["Symbol"],original["At"],original["Horizon"]
        current=by[(symbol,at)];later=by.get((symbol,at+AGE));end=at+h*HOUR+AGE;terminal=by.get((symbol,end))
        path=all(q.covered(intervals[(symbol,side)],at,end) for side in ("BID","ASK"))
        later_supported=bool(later and later["SourcePointKnown"] and min(later["BidAt"],later["AskAt"])>at)
        row=dict(Symbol=symbol,At=at,Horizon=h,PriceDirection=original["PriceDirection"],
            SourcePointKnown=current["SourcePointKnown"],BidAt=current["BidAt"],AskAt=current["AskAt"],
            BidStatus=current["BidStatus"],AskStatus=current["AskStatus"],LaterPointObservedAfterRequest=later_supported,
            FullSourceResponseCoverageThroughDiagnosticHorizon=path,TerminalPointKnown=bool(terminal and terminal["SourcePointKnown"]),
            HistoricalMonetaryContractKnown=False,HistoricalMarginKnown=False,HistoricalFinancingAuthorityKnown=False,
            HistoricalDirectionalFxKnown=False,FinancialAdmission=False,Decision="WAIT_MONETARY_AUTHORITY_NOT_INTEGRATED",
            FuturePathInformationUsedForDecision=False,FutureQuoteIsNotFillGuarantee=True)
        rows.append(row);states["Indications"]+=1;states["KnownPricePoints"]+=row["SourcePointKnown"]
        states["CoveredDiagnosticPaths"]+=path;states["LaterObservedPricePoints"]+=later_supported
        cell=symbols.setdefault(symbol,collections.Counter());cell["Indications"]+=1;cell["KnownPricePoints"]+=row["SourcePointKnown"]
        cell["CoveredDiagnosticPaths"]+=path;cell["LaterObservedPricePoints"]+=later_supported
    write_shards(OUT,"annual-admission-source",rows)
    monthly=[]
    for (symbol,month),group in __import__("itertools").groupby(sorted(calendar,key=lambda r:(r["Symbol"],r["At"]//DAY)),
        key=lambda r:(r["Symbol"],datetime.datetime.fromtimestamp(r["At"]/1000,datetime.timezone.utc).strftime("%Y-%m"))):
        values=list(group);monthly.append(dict(Symbol=symbol,Month=month,Requested=len(values),
            Supported=sum(r["SourcePointKnown"] for r in values),Conflicting=sum(r["BidStatus"]=="CONFLICTING_LATEST_TIMESTAMP" or
                r["AskStatus"]=="CONFLICTING_LATEST_TIMESTAMP" for r in values),Crossed=sum(r["CrossedBook"] for r in values)))
    write(OUT/"calendar-months.json",monthly)
    write(OUT/"summary.json",dict(Study=STUDY,Complete=True,From=p["FromMs"],Until=p["UntilMs"],
        BridgeCommit=p["BridgeCommit"],BridgeRun=p["BridgeRun"],BridgePriceIndications=len(rows),SourcePointClocks=len(calendar),
        TickObservationRecordsDecoded=manifest["Metrics"]["DecodedTickRows"],AllAcceptedAnnualTickPartitionsConsumed=True,
        GlobalTickUniquenessCertified=False,SourceMetrics=manifest["Metrics"],Totals=dict(states),
        BySymbol={k:dict(v) for k,v in symbols.items()},NativeContinuousBookReplayed=False,
        FinancialAdmissions=0,QualifiedPortfolioNetEur=None,CommonBookProfitabilityEvaluated=False,
        AnnualEconomicQualification=False,HistoricalMonetaryAuthorityIntegrated=False,SourceBrokerRequests=0,Orders=0,
        CloudActivated=False,IndependentConfirmation=False))
    (OUT/"binding.json").write_bytes((work/"manifest.json").read_bytes())
def literal():
    clocks=[DAY+15000,DAY+45000]
    rows,last=point_states([(DAY-1,10),(DAY+10000,11),(DAY+10000,12)],clocks,(DAY-1000,9))
    need(rows[clocks[0]]==(DAY+10000,None) and status(rows[clocks[0]],clocks[0],[[0,2*DAY]])=="CONFLICTING_LATEST_TIMESTAMP",
        "ANNUAL_FULL_CONFLICT_LITERAL")
    rows,last=point_states([],clocks,(DAY-1,10))
    need(status(rows[clocks[0]],clocks[0],[[DAY-1000,DAY+50000]])=="SUPPORTED" and
        status(rows[clocks[1]],clocks[1],[[DAY-1000,DAY+50000]])=="STALE_OBSERVATION","ANNUAL_FULL_CROSS_DAY_LITERAL")
    print("ANNUAL_FULL_TICK_ASOF_CROSS_DAY_CONFLICT_SCOPE_LITERAL_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
