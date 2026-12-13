"""Exact full-year monetary readback; no tick decode, decision replay or strategy selection."""
import argparse,collections,datetime,hashlib,itertools,json,os,subprocess
from decimal import Decimal,localcontext
from pathlib import Path
from . import decimal96_monetary as d96
from . import owner_annual_monetary_arithmetic_readback as prefix
from . import bounded_result_restore as bounded
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/annual-complete-monetary-readback-20261212.json")
OUT=Path("evidence/annual-complete-monetary-readback")
BOOKS=prefix.BOOKS

def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ANNUAL_COMPLETE_MONETARY_READBACK_1" and p["PrefixRun"]==48939897628 and
        p["PrefixCommit"]=="b4f654944f6d03e36ebcfd75db121a575cd107bf" and p["From"]==1727740800000 and
        p["SegmentFrom"]==1728950400000 and p["Until"]==1759276800000 and p["InitialCapitalEur"]==300 and
        p["TicksDecoded"]==p["StrategyReplays"]==p["CapitalResets"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        p["NumericContract"]==d96.VERSION and p["SourceRun"]==48945955063 and
        p["SourceCommit"]=="57375b2c8bfb3cc3ccb7f5b3452e7db7a1aaf9ff" and not p["HistoricalBrokerAuthorityCertified"],"ANNUAL_FULL_READBACK_SCOPE")
    return p

def restore_git(commit,root,target,manifest,required_prefixes=None):
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
    lines=prefix.gitbytes(commit,root+manifest).decode().splitlines();members={}
    for line in lines:
        digest,name=line.split("  ",1);name=name.removeprefix("./");bounded.safe_name(name)
        need(name not in members,"ANNUAL_FULL_DUPLICATE_GIT_MEMBER");members[name]=digest
    if required_prefixes is not None:
        need(all(any(n.startswith(p) for n in members) for p in required_prefixes),"ANNUAL_SELECTED_GIT_PREFIX_PRESENT")
        members={n:h for n,h in members.items() if any(n.startswith(p) for p in required_prefixes)}
    for name,digest in members.items():
        data=prefix.gitbytes(commit,root+name);need(hashlib.sha256(data).hexdigest()==digest,"ANNUAL_FULL_GIT_MEMBER_SHA")
        path=target/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(data)
    return members

def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    # Accepted prefix restoration is reused; its economics and models are not rerun.
    prior=work/"prefix";prefix.prepare(prior)
    year=work/"year";members=restore_git(p["SourceCommit"],"evidence/annual-monetary-continuation/",year,"DURABLE_SHA256SUMS")
    m=read(year/"input-binding.json");s=read(year/"summary.json")
    need(m["PrefixRun"]==p["PrefixRun"] and s["From"]==p["From"] and s["Until"]==p["Until"] and
        s["CapitalResets"]==0 and s["PrefixNotReplayed"] and sha(year/"revision.txt")==p["RevisionFileSha256"],
        "ANNUAL_FULL_SOURCE_BINDING")
    protected=bounded.restore(year/"protected-cipher",year/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        p["SourceRun"],"OWNER_ANNUAL_MONETARY_CONTINUATION_1",sha(year/"input-binding.json"),m["RegistrationSha256"])
    required={n+"-"+suffix+".json" for n in BOOKS for suffix in ("checkpoint","continuation","events","status")}|{"market-continuation.json"}
    need(set(protected)==required,"ANNUAL_FULL_PROTECTED_CONSUMER_INVENTORY")
    write(work/"binding.json",dict(SourceCommit=p["SourceCommit"],Run=p["SourceRun"],Files=members,ProtectedFiles=protected,
        PrefixFiles=read(prior/"restore-binding.json")["Files"],NoOriginalActionsArchive=True))
    write(OUT/"durable-restoration.json",read(work/"binding.json"))

def array(path):
    # A single record is bounded; the entire annual event array need not fit memory.
    decoder=json.JSONDecoder(parse_float=Decimal)
    with Path(path).open("r") as stream:
        buffer="";offset=0;eof=False
        def more():
            nonlocal buffer,offset,eof
            buffer=buffer[offset:];offset=0;chunk=stream.read(1048576);buffer+=chunk;eof=not chunk
            need(len(buffer)<=67108864,"ANNUAL_FULL_SINGLE_RECORD_BOUND")
        def char():
            nonlocal offset
            while True:
                while offset<len(buffer) and buffer[offset].isspace():offset+=1
                if offset<len(buffer):return buffer[offset]
                if eof:return ""
                more()
        need(char()=="[","ANNUAL_FULL_ARRAY_START");offset+=1
        if char()=="]":offset+=1
        else:
            while True:
                char()
                while True:
                    try:value,end=decoder.raw_decode(buffer,offset);break
                    except json.JSONDecodeError:
                        need(not eof,"ANNUAL_FULL_ARRAY_TRUNCATED");more()
                offset=end;yield value
                c=char()
                if c=="]":offset+=1;break
                need(c==",","ANNUAL_FULL_ARRAY_SEPARATOR");offset+=1
                need(char() not in ("","]",","),"ANNUAL_FULL_ARRAY_VALUE")
        need(char()=="","ANNUAL_FULL_ARRAY_TRAILING_DATA")

def money(work,name):
    yield from array(work/"prefix"/(name+"-money.json"))
    root=work/"year";index=read(root/(name+"-money-index.json"));seen=set()
    for row in index:
        bounded.safe_name(row["File"]);need(row["File"] not in seen and sha(root/row["File"])==row["Sha256"],"ANNUAL_FULL_SHARD_IDENTITY")
        seen.add(row["File"]);count=0
        for r in array(root/row["File"]):count+=1;yield r
        need(count==row["Rows"],"ANNUAL_FULL_SHARD_ROWS")

def events(work,name):
    for segment in ("prefix","year"):yield from array(work/segment/"restored"/(name+"-events.json"))

def verify_book(work,name,p):
    root=work/"year";summary=read(root/(name+"-summary.json"));cash=Decimal(300);peak=Decimal(300);dd=Decimal(0)
    positions={};quotes={};pending={};kinds=collections.Counter();n=0;unknown=0;partial=0;financing_events=0;financing_cash=Decimal(0)
    closed=iter(array(root/(name+"-closed.json")));last=-1;lastHash=None;expired=0;max_wait=0;reduction_requests=0
    def fee(q,units,side):
        rate=q.get("SellFeePerUnit") if side<0 and q.get("SellFeePerUnit") is not None else q["ExitFeePerUnit"]
        return max(d96.mul(rate,units),q["ExitFeeFloor"])
    def converted(q,v):return d96.mul(v,q["EurCredit"] if v>=0 else q["EurDebit"])
    sentinel=object()
    for e,r in itertools.zip_longest(events(work,name),money(work,name),fillvalue=sentinel):
        need(e is not sentinel and r is not sentinel,"ANNUAL_FULL_PROJECTION_ROWS")
        need(e["At"]==r["At"] and e["At"]>=last and e["Kind"]==r["Kind"] and r["CashBefore"]==cash,"ANNUAL_FULL_EVENT_ORDER_AND_CASH")
        last=e["At"];n+=1
        for symbol in e.get("UnavailableQuoteSymbols") or []:quotes.pop(symbol,None)
        for q in e["Quotes"]:quotes[q["Symbol"]]=q
        kind=e["Kind"];kinds[kind]+=1;pid=e["PositionId"]
        if kind=="REQUEST_OPEN":
            need(pid not in positions and pid not in pending,"ANNUAL_FULL_OPEN_INTENT_IDENTITY")
            pending[pid]=dict(Kind=kind,Units=e["Units"],At=e["At"],Reason=e["Reason"])
        elif kind=="REQUEST_CLOSE":
            need(pid in positions and pid not in pending and 0<e["Units"]<=positions[pid]["Units"],"ANNUAL_FULL_CLOSE_INTENT_IDENTITY")
            pending[pid]=dict(Kind=kind,Units=e["Units"],At=e["At"],Reason=e["Reason"])
            reduction_requests+=e["Units"]<positions[pid]["Units"]
        elif kind=="MODEL_OPEN_INTENT_EXPIRED":
            need(pid in pending and pid not in positions and pending[pid]["Kind"]=="REQUEST_OPEN","ANNUAL_FULL_LOCAL_EXPIRY")
            pending.pop(pid);expired+=1
        elif kind=="OPEN_FILL":
            q=quotes[e["Symbol"]];request=pending.pop(pid)
            need(request["Kind"]=="REQUEST_OPEN" and e["At"]>request["At"] and e["ExecutionPrice"]==(q["Ask"] if e["Side"]>0 else q["Bid"]) and
                e["FeeEur"]==fee(q,e["Units"],e["Side"]),"ANNUAL_FULL_PROTECTED_ENTRY")
            positions[pid]=dict(Symbol=e["Symbol"],Side=e["Side"],Units=e["Units"],Entry=e["ExecutionPrice"],
                EntryFee=e["FeeEur"],Finance=Decimal(0),OpenedAt=e["At"],Margin=e["MarginPerUnit"],EntryQuote=q,Slippage=e["SlippagePerSide"])
            cash=d96.sub(cash,e["FeeEur"])
        elif kind=="CLOSE_FILL":
            pos=positions[pid];q=quotes[pos["Symbol"]];request=pending.pop(pid)
            need(request["Kind"]=="REQUEST_CLOSE" and e["At"]>request["At"] and request["Units"]==e["Units"] and
                e["ExecutionPrice"]==(q["Bid"] if pos["Side"]>0 else q["Ask"]) and e["FeeEur"]==fee(q,e["Units"],-pos["Side"]),
                "ANNUAL_FULL_PROTECTED_EXIT")
            max_wait=max(max_wait,e["At"]-request["At"])
            movement=d96.mul(d96.mul(pos["Side"],e["Units"]),d96.sub(e["ExecutionPrice"],pos["Entry"]))
            price=converted(q,movement);fraction=d96.div(e["Units"],pos["Units"])
            allocation=d96.mul(pos["EntryFee"],fraction);finance=d96.mul(pos["Finance"],fraction)
            net=d96.add(d96.sub(d96.sub(price,allocation),e["FeeEur"]),finance)
            eq=pos["EntryQuote"];reference=d96.div(d96.add(q["EurCredit"],q["EurDebit"]),2)
            midpoint=d96.sub(d96.div(d96.add(q["Bid"],q["Ask"]),2),d96.div(d96.add(eq["Bid"],eq["Ask"]),2))
            gross=d96.mul(d96.mul(d96.mul(pos["Side"],e["Units"]),midpoint),reference)
            spread=d96.mul(d96.div(d96.mul(e["Units"],d96.add(d96.sub(eq["Ask"],eq["Bid"]),d96.sub(q["Ask"],q["Bid"]))),2),reference)
            slippage=d96.mul(d96.mul(e["Units"],d96.add(pos["Slippage"],e.get("ObservedExitSlippagePerSide",pos["Slippage"]))),reference)
            conversion=max(Decimal(0),d96.sub(d96.sub(d96.sub(gross,spread),slippage),price))
            row=next(closed,sentinel);complete=e["Units"]==pos["Units"]
            need(row is not sentinel and row["PositionId"]==pid and row["Symbol"]==pos["Symbol"] and row["OpenedAt"]==pos["OpenedAt"] and
                row["ClosedAt"]==e["At"] and row["Units"]==e["Units"] and row["NetEur"]==net and
                row["CommissionsEur"]==d96.add(allocation,e["FeeEur"]) and row["FinancingEur"]==d96.sub(0,finance) and
                row["GrossEur"]==gross and row["SpreadEur"]==spread and row["SlippageEur"]==slippage and row["ConversionEur"]==conversion and
                row["CompletesRoundTrip"]==complete,"ANNUAL_FULL_PARTIAL_NET_AND_COST_ALLOCATION")
            cash=d96.sub(d96.add(cash,price),e["FeeEur"])
            if complete:positions.pop(pid)
            else:
                partial+=1;pos["Units"]=d96.sub(pos["Units"],e["Units"])
                pos["EntryFee"]=d96.sub(pos["EntryFee"],allocation);pos["Finance"]=d96.sub(pos["Finance"],finance)
        elif kind=="FINANCING":
            positions[pid]["Finance"]=d96.add(positions[pid]["Finance"],e["SignedFinancingEur"])
            cash=d96.add(cash,e["SignedFinancingEur"]);financing_cash=d96.add(financing_cash,e["SignedFinancingEur"]);financing_events+=1
        else:need(kind=="MARK","ANNUAL_FULL_EVENT_KIND")
        need(d96.add(r["CashBefore"],r["CashDelta"])==r["CashAfter"]==cash,"ANNUAL_FULL_EXACT_PUBLIC_PROTECTED_CASH")
        need(r["Held"]==len(positions) and r["Pending"]==len(pending),"ANNUAL_FULL_HELD_PENDING_COUNTS")
        if r["Equity"] is None:unknown+=1
        else:
            floating=[]
            for pos in positions.values():
                q=quotes[pos["Symbol"]]
                movement=d96.mul(d96.mul(pos["Side"],pos["Units"]),d96.sub(q["Bid"] if pos["Side"]>0 else q["Ask"],pos["Entry"]))
                floating.append(d96.sub(converted(q,movement),fee(q,pos["Units"],-pos["Side"])))
            margin=d96.total(d96.mul(pos["Units"],max(pos["Margin"],quotes[pos["Symbol"]]["MarginPerUnit"])) for pos in positions.values())
            need(margin==r["UsedMargin"],"ANNUAL_FULL_USED_MARGIN_RECONCILIATION")
            public=d96.add(cash,d96.total(x["FloatingLiquidationEur"] for x in r["HeldOperands"]))
            need(d96.add(cash,d96.total(floating))==public==r["Equity"],"ANNUAL_FULL_EXACT_PUBLIC_PROTECTED_EQUITY")
            if kind in ("MARK","OPEN_FILL","CLOSE_FILL","FINANCING","CLOSED_FUNDING_SETTLEMENT"):
                peak=max(peak,r["Equity"]);dd=max(dd,d96.sub(1,d96.div(r["Equity"],peak)))
        need(peak==r["Peak"] and dd==r["SampledDrawdown"],"ANNUAL_FULL_CONTINUOUS_PEAK_SAMPLED_DD")
        lastHash=r["EventChainHash"]
    need(next(closed,sentinel) is sentinel and cash==summary["CashEur"] and peak==summary["ObservedPeakEur"] and dd==summary["MaximumSampledDrawdown"] and
        len(positions)==summary["OpenPositions"] and len(pending)==summary["PendingIntents"] and lastHash==summary["EventChainHash"],
        "ANNUAL_FULL_FINAL_NATIVE_RECONCILIATION")
    closed_rows=read(root/(name+"-closed.json"));prior=read(work/"prefix"/(name+"-closed.json"))
    need(closed_rows[:len(prior)]==prior,"ANNUAL_FULL_PREFIX_CLOSED_FACTS_IMMUTABLE")
    weeks={day:0 for day in range(p["From"],p["Until"],86400000) if
        datetime.datetime.fromtimestamp(day/1000,datetime.timezone.utc).weekday()==0 and day+7*86400000<=p["Until"]}
    for r in closed_rows:
        if not r["CompletesRoundTrip"]:continue
        dt=datetime.datetime.fromtimestamp(r["ClosedAt"]/1000,datetime.timezone.utc)
        monday=int((dt-datetime.timedelta(days=dt.weekday())).replace(hour=0,minute=0,second=0,microsecond=0).timestamp()*1000)
        if monday in weeks:weeks[monday]+=1
    write(OUT/(name+"-weeks.json"),[dict(From=k,Until=k+7*86400000,CompleteEpisodes=v) for k,v in sorted(weeks.items())])
    months=collections.defaultdict(list)
    for r in closed_rows:
        months[datetime.datetime.fromtimestamp(r["ClosedAt"]/1000,datetime.timezone.utc).strftime("%Y-%m")].append(r)
    write(OUT/(name+"-months.json"),[dict(Month=month,CompleteEpisodes=sum(r["CompletesRoundTrip"] for r in rows),
        ClosedNetEur=d96.total(r["NetEur"] for r in rows)) for month,rows in sorted(months.items())])
    write(OUT/(name+"-close-reasons.json"),[dict(Reason=reason,Fragments=len(rows),ClosedNetEur=d96.total(r["NetEur"] for r in rows))
        for reason in sorted({r["Reason"] for r in closed_rows}) for rows in [[r for r in closed_rows if r["Reason"]==reason]]])
    net=d96.total(r["NetEur"] for r in closed_rows)
    need(net==summary["ClosedNetEur"] and sum(r["CompletesRoundTrip"] for r in closed_rows)==summary["CompleteRoundTrips"] and
        partial==sum(not r["CompletesRoundTrip"] for r in closed_rows),"ANNUAL_FULL_ALL_CLOSED_FRAGMENTS")
    return dict(Book=name,MonetaryRows=n,CashEur=cash,LiquidationEquityEur=summary["LiquidationEquityEur"],UsedMarginEur=summary["UsedMarginEur"],
        FreeMarginEur=summary["FreeMarginEur"],PeakEur=peak,SampledDrawdown=dd,UnknownEquityRows=unknown,
        HistoryEvidenceIncomplete=summary["HistoryEvidenceIncomplete"],ClosedNetEur=net,OpenPositions=len(positions),PendingIntents=len(pending),
        CompleteEpisodes=summary["CompleteRoundTrips"],PartialFillFragments=partial,PartialRequests=reduction_requests,
        FirstEntryAt=min((r["OpenedAt"] for r in closed_rows),default=None),LastEntryAt=max((r["OpenedAt"] for r in closed_rows),default=None),
        LastClosedAt=max((r["ClosedAt"] for r in closed_rows),default=None),
        GrossEur=d96.total(r["GrossEur"] for r in closed_rows),SpreadEur=d96.total(r["SpreadEur"] for r in closed_rows),
        CommissionsEur=d96.total(r["CommissionsEur"] for r in closed_rows),SlippageEur=d96.total(r["SlippageEur"] for r in closed_rows),
        ConversionEur=d96.total(r["ConversionEur"] for r in closed_rows),FinancingCostEur=d96.total(r["FinancingEur"] for r in closed_rows),
        FinancingEvents=financing_events,FinancingCashEur=financing_cash,ExpiredUnfilledRequests=expired,MaximumCloseRequestToModelFillMs=max_wait,
        CompleteIsoWeeks=len(weeks),WeeksWithAtLeast21Episodes=sum(v>=21 for v in weeks.values()),WeeklyEpisodes=list(weeks.values()),
        ByKind=dict(kinds),ExactPublicArithmetic=True,ProtectedQuoteOperandsReconciled=True,HistoricalBrokerAuthorityCertified=False,
        ByInstrument=[dict(Symbol=s,NetEur=d96.total(r["NetEur"] for r in closed_rows if r["Symbol"]==s),
            Episodes=sum(r["CompletesRoundTrip"] for r in closed_rows if r["Symbol"]==s),
            PartialFragments=sum(not r["CompletesRoundTrip"] for r in closed_rows if r["Symbol"]==s)) for s in sorted({r["Symbol"] for r in closed_rows})])

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ANNUAL_FULL_CREDENTIAL_FREE")
    b=read(work/"binding.json")
    need(all(sha(work/"year"/n)==digest for n,digest in b["Files"].items()) and
        all(sha(work/"year/restored"/n)==digest for n,digest in b["ProtectedFiles"].items()) and
        all(sha(work/"prefix"/n)==digest for n,digest in b["PrefixFiles"].items()),"ANNUAL_FULL_RESTORED_INPUTS")
    result=[]
    for name in BOOKS:
        r=verify_book(work,name,p);result.append(r);write(OUT/(name+"-result.json"),r);print("ANNUAL_FULL_MONETARY_BOOK_RECONCILED",name,r["MonetaryRows"],flush=True)
    with localcontext() as c:c.prec=100;delta=result[1]["ClosedNetEur"]-result[0]["ClosedNetEur"]
    write(OUT/"summary.json",dict(Study=p["Study"],SourceRun=p["SourceRun"],Books=result,ManagementDeltaClosedNetEur=delta,
        PrefixPreserved=True,CapitalResets=0,StrategiesReplayed=0,TicksDecoded=0,IndependentAuditorConfirmation=False,
        HistoricalBrokerAuthorityCertified=False,ContinuousDrawdownCertified=False,AnnualQualification=False,Orders=0,CloudActivated=False))

def literal():
    import tempfile
    from .guard import CaptureContractError
    with tempfile.TemporaryDirectory() as d:
        path=Path(d)/"array.json";path.write_text('[{"X":0.1234567890123456789012345678},'+(' '*1048576)+'{"X":2}]')
        need(list(array(path))==[{"X":Decimal("0.1234567890123456789012345678")},{"X":2}],"ANNUAL_FULL_STREAM_EXACT_DECIMAL")
        path.write_text('[{},]');rejected=False
        try:list(array(path))
        except CaptureContractError:rejected=True
        need(rejected,"ANNUAL_FULL_STREAM_TRAILING_COMMA_REFUSED")
        for value in ("../escape","/absolute","a"+chr(92)+"b"):
            try:bounded.safe_name(value)
            except CaptureContractError:pass
            else:raise AssertionError("ANNUAL_FULL_UNSAFE_RESTORE_PATH")
    print("ANNUAL_FULL_STREAM_BOUNDARY_DECIMAL_AND_UNSAFE_PATH_LITERAL_PASS")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
