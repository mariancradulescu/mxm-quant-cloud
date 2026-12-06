"""Independent arithmetic and event identity readback of frozen model books.
No policy replay, prediction refit, broker query, or mutation of original records.
"""
import argparse,base64,collections,gzip,json,os
from decimal import Decimal as D,getcontext
from pathlib import Path
from .decode import need
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_ordinal_frozen_evidence_reuse import manifest
from .owner_estate_frozen_recovery import decrypt_file
getcontext().prec=60
REG=Path("ops/frozen-monetary-identity-20261206.json")
OUT=Path("evidence/frozen-monetary-identity")
RUN=47577757580
SOURCE="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4"
EPS=D(".00000001")
def number(x):
    return x if isinstance(x,D) else D(str(x))
def same(a,b):
    return abs(number(a)-number(b))<=EPS
def load(raw):
    return json.loads(raw,parse_float=D)
def convert(q,x):
    return x*number(q["EurCredit"] if x>=0 else q["EurDebit"])
def fee(q,u,side):
    rate=q.get("SellFeePerUnit") if side<0 else None
    return max(number(q["ExitFeePerUnit"] if rate is None else rate)*u,number(q["ExitFeeFloor"]))
def projected(q,u,side,slip,exit_slip,target):
    # Same current exit-side anchor as original conditional surface.
    # Frozen current fee amounts are not predicted future settlement.
    x=side*u*(target-number(q["Bid"] if side>0 else q["Ask"]))
    drag=u*(number(q["Ask"])-number(q["Bid"])+slip+exit_slip)
    fees=fee(q,u,side)+fee(q,u,-side)
    old=convert(q,x)-drag*number(q["EurDebit"])-fees
    new=convert(q,x-drag)-fees
    exact=(number(q["EurDebit"])-number(q["EurCredit"]))*min(max(x,D(0)),drag)
    need(same(new-old,exact),"FROZEN_FX_ANALYTIC_IDENTITY")
    return dict(Old=old,Executable=new,Delta=new-old,AsymmetricFx=number(q["EurDebit"])>number(q["EurCredit"]),
                SignFlip=old<=0<new)
def check():
    p=read(REG)
    need(p["OriginalRun"]==RUN and p["SourceSha256"]==SOURCE and [x["Cost"] for x in p["Artifacts"]]==[0,2] and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],
        "FROZEN_MONEY_REGISTRATION")
    return p
def events(state):
    core=load(state["CoreCheckpoint"]) if state.get("CoreCheckpoint") else state["CoreState"]
    compact=state.get("CompactFacts")
    if compact is None:
        yield from core["Events"];return
    need(not core["Events"] and len(compact["Chunks"])*256+len(compact["Tail"])==compact["Count"],
         "FROZEN_COMPACT_EVENT_SHAPE")
    for item in compact["Chunks"]:
        rows=load(gzip.decompress(base64.b64decode(item,validate=True)))
        need(len(rows)==256,"FROZEN_COMPACT_EVENT_CHUNK")
        yield from rows
    yield from compact["Tail"]
def stats(rows):
    x=sorted(r["Delta"] for r in rows);n=len(x)
    return dict(Count=n,AsymmetricFx=sum(r["AsymmetricFx"] for r in rows),
        Changed=sum(abs(d)>EPS for d in x),SignFlipsBeforeFunding=sum(r["SignFlip"] for r in rows),
        Minimum=x[0] if n else None,Median=(x[(n-1)//2]+x[n//2])/2 if n else None,
        P90=x[(n-1)*9//10] if n else None,Maximum=x[-1] if n else None,
        Mean=sum(x,D(0))/n if n else None,SumDiagnosticOnly=sum(x,D(0)))
def audit_book(state,book):
    details=book["Details"];report=book["Result"];episodes={e["PositionId"]:e for e in details["Episodes"]}
    need(len(episodes)==report["Closed"],"FROZEN_EPISODE_POPULATION")
    # Original checkpoints retained admitted offers, not the complete rejected population.
    offers={(o["At"],o["Symbol"],o["Family"],o["Side"],number(o["Units"])):o for o in state["Opportunities"]
            if o["Decision"] in ("LONG_PENDING","SHORT_PENDING")}
    positions={};requests={};quotes={};seen=set();closed=collections.defaultdict(lambda:collections.defaultdict(D))
    financing=collections.defaultdict(D);counts=collections.Counter();by=collections.defaultdict(collections.Counter)
    projections=collections.defaultdict(list);cash=D(300);last=-1
    def add_proj(stage,e,o,q,slip):
        if o is None or o.get("PriceTarget") is None:
            counts[stage+"_TARGET_UNKNOWN"]+=1;return
        if q is None or q["At"]!=e["At"]:
            counts[stage+"_SAME_CLOCK_QUOTE_UNKNOWN"]+=1;return
        exit_slip=number(q["LiquidationSlippagePerSide"]) if q.get("LiquidationSlippagePerSide") is not None else slip
        v=projected(q,number(e["Units"]),e["Side"],slip,exit_slip,number(o["PriceTarget"]))
        v.update(Symbol=e["Symbol"],Family=o["Family"])
        projections[stage].append(v)
    for e in events(state):
        kind=e["Kind"];at=e["At"];pid=e["PositionId"];symbol=e["Symbol"];side=e["Side"];u=number(e["Units"])
        need(at>=last and e["EventId"] not in seen,"FROZEN_EVENT_ORDER_OR_DUPLICATE")
        last=at;seen.add(e["EventId"]);counts["EVENT_"+kind]+=1
        for q in e["Quotes"]:
            need(q["At"]<=at,"FROZEN_FUTURE_QUOTE")
            quotes[q["Symbol"]]=q
        q=quotes.get(symbol)
        if kind=="REQUEST_OPEN":
            # Family is the original model ID component, checked against receipt.
            family=pid.rsplit("/",2)[-2]
            o=offers.get((at,symbol,family,side,u))
            requests[pid]=o
            add_proj("ADMISSION",e,o,q,number(e["SlippagePerSide"]))
        elif kind=="OPEN_FILL":
            need(pid not in positions and q is not None and side in (-1,1),"FROZEN_OPEN_IDENTITY")
            slip=number(e["SlippagePerSide"]);price=number(e["ExecutionPrice"]);paid=number(e["FeeEur"])
            expected=number(q["Ask"] if side>0 else q["Bid"])+side*slip
            counts["OPEN_PRICE_MISMATCH"]+=not same(price,expected)
            counts["OPEN_FEE_MISMATCH"]+=not same(paid,fee(q,u,side))
            positions[pid]=dict(Symbol=symbol,Side=side,Units=u,Entry=price,Quote=q,Slip=slip,Fee=paid)
            cash-=paid;closed[pid]["Fees"]+=paid
            add_proj("FILL",e,requests.get(pid),q,slip)
        elif kind=="CLOSE_FILL":
            need(pid in positions and q is not None,"FROZEN_CLOSE_POSITION_OR_MARK")
            p=positions[pid];s=p["Side"];family=pid.rsplit("/",2)[-2];g=by[(p["Symbol"],family)]
            g["CloseFills"]+=1
            if s!=side:counts["CLOSE_SIDE_MISMATCH"]+=1;g["SideMismatch"]+=1
            if p["Symbol"]!=symbol:counts["CLOSE_SYMBOL_MISMATCH"]+=1;g["SymbolMismatch"]+=1
            # The original monetary ledger used held orientation, not fill side.
            mark=quotes.get(p["Symbol"]);need(mark is not None and 0<u<=p["Units"],"FROZEN_CLOSE_HELD_MARK")
            exit_slip=number(e["ObservedExitSlippagePerSide"]) if e.get("ObservedExitSlippagePerSide") is not None else p["Slip"]
            exit_price=number(e["ExecutionPrice"]);expected=number(mark["Bid"] if s>0 else mark["Ask"])-s*exit_slip
            paid=number(e["FeeEur"]);counts["CLOSE_PRICE_MISMATCH"]+=not same(exit_price,expected)
            counts["CLOSE_FEE_MISMATCH"]+=not same(paid,fee(mark,u,-s))
            converted=convert(mark,s*u*(exit_price-p["Entry"]));cash+=converted-paid
            mid=lambda z:(number(z["Bid"])+number(z["Ask"]))/2
            reference=(number(mark["EurCredit"])+number(mark["EurDebit"]))/2
            gross=s*u*(mid(mark)-mid(p["Quote"]))*reference
            a=closed[pid];a["Gross"]+=gross;a["Converted"]+=converted;a["Fees"]+=paid
            p["Units"]-=u
            if p["Units"]==0:del positions[pid];a["Complete"]=D(1)
        elif kind in ("FINANCING","CLOSED_FUNDING_SETTLEMENT"):
            amount=number(e["SignedFinancingEur"]);cash+=amount;financing[pid]+=amount
        elif kind not in ("MARK","REQUEST_CLOSE","MODEL_NATIVE_STOP_TRIGGER","CONFIRMED_CANCEL",
                          "MODEL_OPEN_INTENT_EXPIRED","MODEL_CLOSE_INTENT_EXPIRED"):
            counts["UNHANDLED_EVENT_KIND"]+=1
    need(not counts["UNHANDLED_EVENT_KIND"],"FROZEN_UNHANDLED_EVENT_KIND")
    known=0
    for pid,e in episodes.items():
        a=closed.get(pid);need(a is not None and a["Complete"]==1,"FROZEN_CLOSED_EPISODE_EVENT_BINDING")
        counts["GROSS_MISMATCH"]+=not same(a["Gross"],e["GrossEur"])
        if e["ExplicitExecutionCostsEur"] is not None:
            counts["EXPLICIT_COST_MISMATCH"]+=not same(a["Gross"]-a["Converted"]+a["Fees"],e["ExplicitExecutionCostsEur"])
        if e["NetEur"] is not None:
            known+=1;counts["NET_MISMATCH"]+=not same(a["Converted"]-a["Fees"]+financing[pid],e["NetEur"])
    ps={}
    for stage,rows in projections.items():
        groups=collections.defaultdict(list)
        for row in rows:groups[(row["Symbol"],row["Family"])].append(row)
        ps[stage]=dict(Summary=stats(rows),Groups=[dict(Symbol=k[0],Family=k[1],**stats(v)) for k,v in sorted(groups.items())])
    return dict(Id=book["Id"],Events=len(seen),Episodes=len(episodes),KnownNetEpisodes=known,
        Counters=dict(counts),CashFromIndependentEventsEur=cash,OriginalCashEur=report["CashEur"],
        CashDifferenceEur=cash-number(report["CashEur"]),CashMatches=same(cash,report["CashEur"]),
        RemainingHeld=len(positions),OriginalHeld=report["OpenPositions"],
        CloseIdentityBySymbolFamily=[dict(Symbol=k[0],Family=k[1],**dict(v)) for k,v in sorted(by.items())],
        TargetProjectionOnly=ps,ArchivedAdmittedReceipts=len(offers),
        Limitation="No original rejected-path sample reconstruction; frozen current fee and FX target projection before funding, not admission payoff or counterfactual portfolio P&L.")
def selftest():
    q=dict(Bid=100,Ask=102,EurCredit=D(".8"),EurDebit=D(".9"),ExitFeePerUnit=D(".1"),ExitFeeFloor=D(".2"))
    p=projected(q,D(1),1,D(".5"),D(".5"),D(105))
    need(p["Old"]==D(".9") and p["Executable"]==D("1.2") and p["Delta"]==D(".3"),"FROZEN_PROJECTION_FIXTURE")
    p=projected(q,D(1),-1,D(".5"),D(".5"),D(97))
    need(p["Delta"]==D(".3"),"FROZEN_PROJECTION_SHORT")
    need(list(events(dict(CoreCheckpoint='{"Events":[{"Kind":"MARK"}]}')))==[{"Kind":"MARK"}],"FROZEN_TRACE_FIXTURE")
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True);key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();items=[]
    for spec in p["Artifacts"]:
        cost=spec["Cost"];folder=work/f"S{cost}"
        verified_download(spec["Id"],RUN,spec["Sha256"],folder)
        reportpath=folder/"evidence/relative-horizon-productivity/result.json";report=read(reportpath)
        need(report["Study"]=="MONETARY_RELATIVE_HORIZON_PRODUCTIVITY_1" and report["SourceSha256"]==SOURCE and
             report["Stress"]==(0 if cost==0 else 1) and len(report["CommonBooks"])==3 and
             report["Orders"]==0 and not report["CloudActivated"],"FROZEN_ORIGINAL_REPORT")
        protected=folder/"relative-horizon-productivity-protected"
        files=manifest(protected,key,RUN,SOURCE,report["ProtocolSha256"])
        for book in report["CommonBooks"]:
            cp=work/f"S{cost}-{book['Id']}.json"
            row=files["checkpoints/TERMINAL/"+book["Id"]+".json"]
            decrypt_file(row,protected,cp,key,str(RUN))
            items.append(dict(Cost=cost,Id=book["Id"],Report=str(reportpath),ReportSha256=sha(reportpath),
                              Checkpoint=str(cp),CheckpointSha256=row["Sha256"]))
    write(work/"plan.json",items)
def evaluate(work):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),
         "FROZEN_AUDIT_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True);results=[]
    for item in read(work/"plan.json"):
        rp=Path(item["Report"]);cp=Path(item["Checkpoint"])
        need(sha(rp)==item["ReportSha256"] and sha(cp)==item["CheckpointSha256"],"FROZEN_AUDIT_INPUT_HASH")
        report=read(rp);book=next(b for b in report["CommonBooks"] if b["Id"]==item["Id"])
        result=audit_book(read(cp),book);result.update(Cost=item["Cost"],OriginalResultSha256=item["ReportSha256"],
            OriginalCheckpointSha256=item["CheckpointSha256"])
        results.append(result);cp.unlink()
        write(OUT/"summary.json",dict(Study="OWNER_FROZEN_MONETARY_IDENTITY_1",Complete=len(results)==6,
            SourceSha256=SOURCE,OriginalRun=RUN,Books=results,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
            Orders=0,CloudActivated=False,HistoricalResultsModified=False))
        print("FROZEN_MONEY_BOOK",result["Cost"],result["Id"],result["Events"],result["Episodes"],result["CashMatches"],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();check();selftest()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
