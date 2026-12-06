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
REG=Path("ops/frozen-lifecycle-attribution-20261206.json")
OUT=Path("evidence/frozen-lifecycle-attribution")
STUDY="OWNER_FROZEN_LIFECYCLE_ATTRIBUTION_1"
RUN=47577757580
SOURCE="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4"
EPS=D(".00000001")
def number(x):
    return x if isinstance(x,D) else D(str(x))
def same(a,b):
    return abs(number(a)-number(b))<=EPS
def load(raw):
    # NativeHistoricalCheckpointJson.CheckpointStringConverter writes an
    # array of consecutive string fragments for large checkpoint text.
    if isinstance(raw,list):
        need(bool(raw) and all(isinstance(s,str) for s in raw),"FROZEN_CHECKPOINT_TEXT_FRAGMENTS")
        raw="".join(raw)
    need(isinstance(raw,(str,bytes,bytearray)),"FROZEN_CHECKPOINT_TEXT_TYPE")
    return json.loads(raw,parse_float=D)
def core_state(state):
    core=load(state["CoreCheckpoint"]) if state.get("CoreCheckpoint") else state["CoreState"]
    need(isinstance(core,dict) and isinstance(core["Events"],list),"FROZEN_CORE_SHAPE")
    return core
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
    need(p["Study"]==STUDY and p["OriginalRun"]==RUN and p["SourceSha256"]==SOURCE and
         [(x["Run"],x["Cost"]) for x in p["Artifacts"]]==[(RUN,0),(RUN,2),(47583449101,0),(47583449101,2)] and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],
        "FROZEN_MONEY_REGISTRATION")
    return p
def events(state):
    core=core_state(state)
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
    financing=collections.defaultdict(D);late=[];fragments=collections.defaultdict(list);counts=collections.Counter();by=collections.defaultdict(collections.Counter)
    projections=collections.defaultdict(list);cash=D(300);last=-1;pending={};used=set()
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
            counts["DUPLICATE_OPEN_ID"]+=pid in used
            used.add(pid);pending[pid]=e
            counts["NONCAUSAL_OPEN_INTENT"]+=not (e["CalibratedThrough"]<=e["AvailableAt"]<=at)
            add_proj("ADMISSION",e,o,q,number(e["SlippagePerSide"]))
        elif kind=="OPEN_FILL":
            need(pid not in positions and q is not None and side in (-1,1),"FROZEN_OPEN_IDENTITY")
            slip=number(e["SlippagePerSide"]);price=number(e["ExecutionPrice"]);paid=number(e["FeeEur"])
            expected=number(q["Ask"] if side>0 else q["Bid"])+side*slip
            counts["OPEN_PRICE_MISMATCH"]+=not same(price,expected)
            counts["OPEN_FEE_MISMATCH"]+=not same(paid,fee(q,u,side))
            req=pending.pop(pid,None)
            counts["OPEN_REQUEST_MISMATCH"]+=req is None or req["Kind"]!="REQUEST_OPEN" or req["Symbol"]!=symbol or req["Side"]!=side or at<req["At"]+req["LatencyMs"]
            positions[pid]=dict(Symbol=symbol,Side=side,Units=u,Entry=price,Quote=q,Slip=slip,Fee=paid,Finance=D(0))
            cash-=paid;closed[pid]["Fees"]+=paid
            add_proj("FILL",e,requests.get(pid),q,slip)
        elif kind in ("REQUEST_CLOSE","MODEL_NATIVE_STOP_TRIGGER"):
            pending[pid]=e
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
            req=pending.get(pid)
            counts["CLOSE_REQUEST_MISMATCH"]+=req is None or req["Kind"] not in ("REQUEST_CLOSE","MODEL_NATIVE_STOP_TRIGGER") or req["Symbol"]!=symbol or at<req["At"]+req["LatencyMs"]
            fraction=u/p["Units"];entry_fee=p["Fee"]*fraction;finance=p["Finance"]*fraction
            p["Fee"]-=entry_fee;p["Finance"]-=finance
            fragments[pid].append(dict(At=at,Units=u,Converted=converted,Fees=entry_fee+paid,Financing=finance))
            a=closed[pid];a["Gross"]+=gross;a["Converted"]+=converted;a["Fees"]+=paid
            p["Units"]-=u
            if p["Units"]==0:
                del positions[pid];a["Complete"]=D(1);pending.pop(pid,None)
            else:
                counts["PARTIAL_CLOSE_FILLS"]+=1
                if req is not None and number(req["Units"])==u:pending.pop(pid,None)
        elif kind in ("FINANCING","CLOSED_FUNDING_SETTLEMENT"):
            amount=number(e["SignedFinancingEur"]);cash+=amount;financing[pid]+=amount
            if kind=="FINANCING":
                need(pid in positions,"FROZEN_FINANCING_WITHOUT_HELD")
                positions[pid]["Finance"]+=amount
            else:
                late.append((pid,e["CalibratedThrough"],u,amount))
        elif kind in ("CONFIRMED_CANCEL","MODEL_OPEN_INTENT_EXPIRED","MODEL_CLOSE_INTENT_EXPIRED"):
            pending.pop(pid,None)
        elif kind!="MARK":
            counts["UNHANDLED_EVENT_KIND"]+=1
    need(not counts["UNHANDLED_EVENT_KIND"],"FROZEN_UNHANDLED_EVENT_KIND")
    # Allocate late cash settlement to reductions and residual exposure by
    # actual units in its canonical window. Do not equate aggregate posted
    # financing with the fully closed population.
    for pid,through,units,amount in late:
        covered=[f for f in fragments[pid] if f["At"]>=through]
        total=sum((f["Units"] for f in covered),D(0))
        need(units>0 and total+positions.get(pid,{}).get("Units",D(0))==units,"FROZEN_LATE_FUNDING_POPULATION")
        for f in covered:f["Financing"]+=amount*f["Units"]/units
        if pid in positions:positions[pid]["Finance"]+=amount*(units-total)/units
    fully_closed=set(episodes)
    partial=[f for pid,rows in fragments.items() if pid not in fully_closed for f in rows]
    completed=[f for pid,rows in fragments.items() if pid in fully_closed for f in rows]
    def fragment_net(rows):return sum((f["Converted"]-f["Fees"]+f["Financing"] for f in rows),D(0))
    def fragment_funding(rows):return sum((f["Financing"] for f in rows),D(0))
    held_fees=sum((p["Fee"] for p in positions.values()),D(0))
    held_funding=sum((p["Finance"] for p in positions.values()),D(0))
    cash_identity=D(300)+fragment_net(completed)+fragment_net(partial)-held_fees+held_funding
    funding_identity=fragment_funding(completed)+fragment_funding(partial)+held_funding
    counts["CASH_FRAGMENT_IDENTITY_MISMATCH"]+=not same(cash_identity,cash)
    counts["FUNDING_POPULATION_IDENTITY_MISMATCH"]+=not same(funding_identity,sum(financing.values(),D(0)))
    counts["HELD_POPULATION_MISMATCH"]+=len(positions)!=report["OpenPositions"]
    counts["PENDING_POPULATION_MISMATCH"]+=len(pending)!=report["PendingIntents"]
    counts["CLOSED_POPULATION_MISMATCH"]+=set(pid for pid,x in closed.items() if x["Complete"]==1)!=fully_closed
    known=0
    for pid,e in episodes.items():
        a=closed.get(pid);need(a is not None and a["Complete"]==1,"FROZEN_CLOSED_EPISODE_EVENT_BINDING")
        counts["GROSS_MISMATCH"]+=not same(a["Gross"],e["GrossEur"])
        if e["ExplicitExecutionCostsEur"] is not None:
            counts["EXPLICIT_COST_MISMATCH"]+=not same(a["Gross"]-a["Converted"]+a["Fees"],e["ExplicitExecutionCostsEur"])
        if e["NetEur"] is not None:
            known+=1;counts["NET_MISMATCH"]+=not same(fragment_net(fragments[pid]),e["NetEur"])
    ps={}
    for stage,rows in projections.items():
        groups=collections.defaultdict(list)
        for row in rows:groups[(row["Symbol"],row["Family"])].append(row)
        ps[stage]=dict(Summary=stats(rows),Groups=[dict(Symbol=k[0],Family=k[1],**stats(v)) for k,v in sorted(groups.items())])
    mismatches={k:v for k,v in counts.items() if v and ("MISMATCH" in k or k in ("DUPLICATE_OPEN_ID","NONCAUSAL_OPEN_INTENT"))}
    identity=[k for k in mismatches if k.startswith(("OPEN_REQUEST","CLOSE_REQUEST","CLOSE_SIDE","CLOSE_SYMBOL","DUPLICATE_OPEN","NONCAUSAL_OPEN"))]
    arithmetic=[k for k in mismatches if k not in identity]
    verdict=dict(PopulationProcessed=True,InputDigestVerified=True,
        EventIdentity="DISCREPANCY" if identity else "NO_DETECTED_DISCREPANCY_ON_TESTED_INVARIANTS",
        Arithmetic="DISCREPANCY" if arithmetic or not same(cash,report["CashEur"]) else "NO_DETECTED_DISCREPANCY_ON_TESTED_INVARIANTS",
        ClosedNetCompleteness="COMPLETE" if known==len(episodes) else "UNKNOWN_EPISODES",
        Cash="MATCH" if same(cash,report["CashEur"]) else "MISMATCH",
        ContinuousEquityAndDrawdownCertified=False,EventChainHashIndependentlyRecomputed=False,
        AllBrokerSettlementCertified=False,HistoricalResultCorrectionAuthorized=False)
    return dict(Id=book["Id"],Events=len(seen),Episodes=len(episodes),KnownNetEpisodes=known,
        Verdict=verdict,Mismatches=mismatches,PopulationCashBridge=dict(CompletedFragmentNetEur=fragment_net(completed),
            PartialFragmentNetEur=fragment_net(partial),RemainingEntryFeesEur=held_fees,
            CompletedFundingEur=fragment_funding(completed),PartialFundingEur=fragment_funding(partial),
            HeldFundingEur=held_funding,TotalPostedFundingEur=sum(financing.values(),D(0)),
            CashFromFragmentIdentityEur=cash_identity,UnreconciledFundingWindows=report["UnknownFundingWindows"],
            UnknownEquityClocks=report["UnknownEquityClocks"],PartialPositionCount=len({pid for pid in fragments if pid not in fully_closed})),
        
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
    need(list(events(dict(CoreCheckpoint=['{"Events":[','{"Kind":"MARK"}]}'])))==[{"Kind":"MARK"}],"FROZEN_FRAGMENTED_TRACE_FIXTURE")
    need(list(events(dict(CoreState={"Events":[{"Kind":"MARK"}]})))==[{"Kind":"MARK"}],"FROZEN_STRUCTURED_TRACE_FIXTURE")
    try:load(["{}",42])
    except Exception:pass
    else:raise ValueError("FROZEN_INVALID_FRAGMENT_ACCEPTED")
    from .owner_frozen_cycle_diagnostics import selftest as cycle_selftest
    cycle_selftest()
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True);key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();items=[]
    for spec in p["Artifacts"]:
        cost=spec["Cost"];run=spec["Run"];folder=work/f"{run}-S{cost}"
        verified_download(spec["Id"],run,spec["Sha256"],folder)
        stem=spec["Stem"];reportpath=folder/f"evidence/{stem}/result.json";report=read(reportpath)
        plan=reportpath.parent/"registered-plan.json"
        need(report["Study"]==spec["Study"] and report["SourceSha256"]==SOURCE and
             report["Stress"]==(0 if cost==0 else 1) and len(report["CommonBooks"])==spec["Books"] and
             report["ProtocolSha256"]==sha(plan) and report["Orders"]==0 and not report["CloudActivated"],"FROZEN_ORIGINAL_REPORT")
        protected=folder/(stem+"-protected")
        files=manifest(protected,key,run,SOURCE,report["ProtocolSha256"])
        for book in report["CommonBooks"]:
            cp=work/f"{run}-S{cost}-{book['Id']}.json"
            row=files["checkpoints/TERMINAL/"+book["Id"]+".json"]
            decrypt_file(row,protected,cp,key,str(run))
            items.append(dict(Cost=cost,Run=run,Id=book["Id"],Report=str(reportpath),ReportSha256=sha(reportpath),
                              Checkpoint=str(cp),CheckpointSha256=row["Sha256"]))
    write(work/"plan.json",items)
def evaluate(work):
    from .owner_frozen_cycle_diagnostics import stage_cycle,contrast
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),
         "FROZEN_AUDIT_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True);results=[];cycles=[];rows={};failures=[]
    for item in read(work/"plan.json"):
        rp=Path(item["Report"]);cp=Path(item["Checkpoint"])
        need(sha(rp)==item["ReportSha256"] and sha(cp)==item["CheckpointSha256"],"FROZEN_AUDIT_INPUT_HASH")
        report=read(rp);book=next(b for b in report["CommonBooks"] if b["Id"]==item["Id"])
        binding=dict(Cost=item["Cost"],OriginalRun=item["Run"],Id=item["Id"],OriginalResultSha256=item["ReportSha256"],
                     OriginalCheckpointSha256=item["CheckpointSha256"])
        state=read(cp);state["CoreState"]=core_state(state);state["CoreCheckpoint"]=None
        # Independently report the two axes; no false success on missing books.
        try:
            result=audit_book(state,book);result.update(binding);results.append(result)
            print("FROZEN_MONEY_BOOK",result["Cost"],result["Id"],result["Events"],result["Episodes"],result["CashMatches"],flush=True)
        except Exception as e:
            failures.append(dict(**binding,Axis="ACCOUNTING",ErrorType=type(e).__name__,ErrorCode=str(e)[:160]))
        try:
            cycle,rr=stage_cycle(state,book,report,events);cycle.update(binding);cycles.append(cycle)
            rows[item["Cost"],item["Id"]]=rr
            print("FROZEN_CYCLE_BOOK",item["Cost"],item["Id"],cycle["Summary"]["Admissions"],cycle["Summary"]["Closed"],flush=True)
        except Exception as e:
            failures.append(dict(**binding,Axis="DECISION_CYCLE",ErrorType=type(e).__name__,ErrorCode=str(e)[:160]))
        del state;cp.unlink()
        write(OUT/"summary.json",dict(Study=STUDY,Complete=False,SourceSha256=SOURCE,Books=results,Cycles=cycles,Failures=failures,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,HistoricalResultsModified=False))
    comparisons=[]
    for cost in (0,2):
        for old,new in (("LEGACY_ASYMMETRIC_BRACKET","RELATIVE_MULTI_BRACKET"),("RELATIVE_MULTI_BRACKET","RELATIVE_MATCHED_HORIZON"),
                        ("RELATIVE_MULTI_BRACKET","RELATIVE_MULTI_PRODUCTIVITY")):
            if (cost,old) in rows and (cost,new) in rows:comparisons.append(dict(Cost=cost,Original=old,New=new,**contrast(rows[cost,old],rows[cost,new])))
    complete=len(results)==len(cycles)==8 and not failures
    write(OUT/"summary.json",dict(Study=STUDY,Complete=complete,SourceSha256=SOURCE,Books=results,Cycles=cycles,Comparisons=comparisons,
        Failures=failures,AccountingDiscrepanciesPresent=any(x["Mismatches"] or not x["CashMatches"] for x in results),
        PriorFailedRun=47625307178,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        HistoricalResultsModified=False,IndependentConfirmationCertified=False,ContinuousEquityCertified=False))
    need(complete,"FROZEN_LIFECYCLE_PARTIAL_POPULATION")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();check();selftest()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
