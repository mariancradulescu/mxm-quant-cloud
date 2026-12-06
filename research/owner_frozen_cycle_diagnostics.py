"""Frozen selected-population diagnostics; no re-admission, policy replay or future features."""
import collections
from decimal import Decimal as D
from .decode import need
HOUR=3600000
DAY=24*HOUR
def num(x):return x if isinstance(x,D) else D(str(x))
def mid(q):return (num(q["Bid"])+num(q["Ask"]))/2
def bps(a,b,side):return side*(b-a)/a*10000
def net_sum(rows):
    return sum((num(e["NetEur"]) for e in rows),D(0)) if all(e["NetEur"] is not None for e in rows) else None
def distribution(xs):
    xs=sorted(num(x) for x in xs if x is not None);n=len(xs)
    return dict(Count=n,Mean=sum(xs,D(0))/n if n else None,Median=(xs[(n-1)//2]+xs[n//2])/2 if n else None,
        P10=xs[(n-1)//10] if n else None,P90=xs[(n-1)*9//10] if n else None,
        Minimum=xs[0] if n else None,Maximum=xs[-1] if n else None,Positive=sum(x>0 for x in xs))
def stage_cycle(state,book,report,events):
    core=state["CoreState"];trips={x["PositionId"]:x for x in core["Trips"]}
    details=book["Details"];episodes={x["PositionId"]:x for x in details["Episodes"]}
    need(set(trips)==set(episodes),"CYCLE_TRIP_POPULATION")
    ads={a["PositionId"]:a for a in details["Admissions"]};need(len(ads)==len(details["Admissions"]),"CYCLE_ADMISSION_ID")
    offers={(o["At"],o["Symbol"],o["Family"],o["Side"]):o for o in state["Opportunities"] if o["Decision"] in ("LONG_PENDING","SHORT_PENDING")}
    # Exact-clock quote witnesses only; a mark after close is an informational label,
    # never an executed hypothetical position. No carry-forward.
    wanted=collections.defaultdict(set)
    for a in ads.values():
        for h in (0,HOUR,4*HOUR):
            if a["DecisionAt"]+h<report["End"]:wanted[a["DecisionAt"]+h].add(a["Symbol"])
        if a["FillAt"] is not None:wanted[a["FillAt"]].add(a["Symbol"])
    for e in episodes.values():wanted[e["CloseAt"]].add(e["Symbol"])
    marks={};ambiguous=set();active={};paths={};last=-1
    for ev in events(state):
        at=ev["At"];kind=ev["Kind"];pid=ev["PositionId"];need(at>=last,"CYCLE_EVENT_CLOCK");last=at
        for q in ev["Quotes"]:
            if q["At"]!=at:continue
            sym=q["Symbol"];key=(at,sym);v=mid(q)
            if sym in wanted.get(at,()):
                if key in marks and marks[key]!=v:ambiguous.add(key)
                marks[key]=v
            for held in active.get(sym,()):
                row=paths[held];x=bps(row["EntryMid"],v,row["Side"])
                row["Samples"]+=1
                if x>row["Max"]:row["Max"]=x;row["MaxAt"]=at
                if x<row["Min"]:row["Min"]=x;row["MinAt"]=at
        if kind=="OPEN_FILL":
            need(pid in ads,"CYCLE_FILL_WITHOUT_ADMISSION")
            sym=ev["Symbol"];key=(at,sym)
            if key in marks and key not in ambiguous:
                paths[pid]=dict(EntryMid=marks[key],Side=ev["Side"],Samples=1,Max=D(0),Min=D(0),MaxAt=at,MinAt=at,
                    Units=num(ev["Units"]))
                active.setdefault(sym,set()).add(pid)
        elif kind=="CLOSE_FILL" and pid in paths:
            p=paths[pid];p["Units"]-=num(ev["Units"])
            if p["Units"]==0:active.get(ev["Symbol"],set()).discard(pid)
    def mark(at,symbol):
        return None if (at,symbol) in ambiguous else marks.get((at,symbol))
    rows=[]
    for pid,a in ads.items():
        sym=a["Symbol"];side=a["Side"];at=a["DecisionAt"];family=pid.rsplit("/",2)[-2];o=offers.get((at,sym,family,side))
        begin=mark(at,sym);fill=mark(a["FillAt"],sym) if a["FillAt"] is not None else None
        e=episodes.get(pid);t=trips.get(pid);path=paths.get(pid)
        p=o.get("Payoff") if o else None
        rec=(p or {}).get("OpportunitySurface") or {}
        row=dict(Symbol=sym,Family=family,Side=side,DecisionAt=at,FillAt=a["FillAt"],Units=a["Units"],
            Phase="LATER" if at>=report["EvaluationFrom"] else "EARLIER",
            Filled=a["FillAt"] is not None,Closed=e is not None,
            Resolution=rec.get("Resolution"),ForecastNetLowerEur=(p or {}).get("NetLowerEur"),
            Stop=o.get("ProtectiveStop") if o else None,Target=o.get("PriceTarget") if o else None,
            AdmissionMidKnown=begin is not None,FillMidKnown=fill is not None,
            PreFillDirectionalBps=bps(begin,fill,side) if begin is not None and fill is not None else None,
            FillDelayMs=a["FillAt"]-at if a["FillAt"] is not None else None)
        for h in (1,4):
            end=mark(at+h*HOUR,sym)
            row[f"H{h}DirectionalBps"]=bps(begin,end,side) if begin is not None and end is not None else None
        if e is not None:
            row.update(NetEur=e["NetEur"],GrossEur=e["GrossEur"],CloseAt=e["CloseAt"],ExitReason=e["ExitReason"],
                CrossedUnknownHistory=e["CrossedUnknownHistory"],SampledMfeEur=t["SampledMfeEur"],
                SampledMaeEur=t["SampledMaeEur"],RiskOverrunEur=e.get("LossBeyondReserveEur"),
                DurationMs=e["CloseAt"]-e["OpenAt"])
            stop=e.get("StopExecution")
            if stop:
                row.update(StopDelayMs=stop["FillAt"]-stop["Trigger"]["At"],QuotedDistanceBeyondStop=stop["QuotedDistanceBeyondStop"],
                    StopTriggerComplete=stop["CompleteSinceTrigger"],StopTickFill=stop["TickFillQuote"])
            if path:
                terminal=mark(e["CloseAt"],sym)
                row.update(SampledMidMfeBps=path["Max"],SampledMidMaeBps=path["Min"],SampledPathMarks=path["Samples"],
                    SampledExtremaOrder=("TIED_OR_SAME_CLOCK" if path["MaxAt"]==path["MinAt"] else "FAVORABLE_FIRST" if path["MaxAt"]<path["MinAt"] else "ADVERSE_FIRST"),
                    SampledMidGivebackBps=path["Max"]-bps(path["EntryMid"],terminal,side) if terminal is not None else None)
        rows.append(row)
    need(sum(x["Closed"] for x in rows)==len(episodes),"CYCLE_STAGE_POPULATION")
    def summarize(rs):
        filled=[x for x in rs if x["Filled"]];closed=[x for x in rs if x["Closed"]]
        stopped=[x for x in closed if "STOP" in x["ExitReason"]]
        out=dict(Admissions=len(rs),Fills=len(filled),Closed=len(closed),Stops=len(stopped),
            GrossEur=sum((x["GrossEur"] for x in closed),D(0)),NetEur=net_sum(closed),
            ForecastNetLowerEur=distribution([x["ForecastNetLowerEur"] for x in rs]),
            PreFillDirectionalBps=distribution([x["PreFillDirectionalBps"] for x in filled]),
            FillDelayMs=distribution([x["FillDelayMs"] for x in filled]),
            SampledMfeEur=distribution([x["SampledMfeEur"] for x in closed]),
            SampledMaeEur=distribution([x["SampledMaeEur"] for x in closed]),
            LossAfterPositiveSampledMfe=sum(x["NetEur"] is not None and x["NetEur"]<0 and x["SampledMfeEur"]>0 for x in closed),
            SampledMidGivebackBps=distribution([x.get("SampledMidGivebackBps") for x in closed]),
            SampledExtremaOrder=dict(collections.Counter(x.get("SampledExtremaOrder","UNKNOWN") for x in closed)),
            RiskOverruns=sum((x.get("RiskOverrunEur") or 0)>0 for x in closed),
            RiskOverrunEur=distribution([x.get("RiskOverrunEur") for x in closed if (x.get("RiskOverrunEur") or 0)>0]),
            StopDelayMs=distribution([x.get("StopDelayMs") for x in stopped]),
            StopQuotedDistanceBeyondStop=distribution([x.get("QuotedDistanceBeyondStop") for x in stopped]),
            UnknownPathEpisodes=sum(x["CrossedUnknownHistory"] for x in closed))
        for h in (1,4):
            k=f"H{h}DirectionalBps";known=[x for x in rs if x[k] is not None];byday=collections.defaultdict(list)
            for x in known:byday[x["DecisionAt"]//DAY].append(x[k])
            means=[sum(v,D(0))/len(v) for v in byday.values()]
            out[f"H{h}Direction"]=dict(SignedBps=distribution([x[k] for x in known]),DayBalancedMeanBps=sum(means,D(0))/len(means) if means else None,
                Days=len(means),Unknown=len(rs)-len(known),ReverseDirectionPairedMeanBps=-sum(means,D(0))/len(means) if means else None,
                ZeroMoveBaselineBps=0)
        return out
    groups=collections.defaultdict(list)
    for row in rows:
        for key in (("FAMILY",row["Family"]),("SYMBOL",row["Symbol"]),("PHASE",row["Phase"]),
                    ("SELECTED_RESOLUTION",row["Resolution"] or "UNKNOWN"),("FILL_STATUS","FILLED" if row["Filled"] else "NOT_FILLED")):
            groups[key].append(row)
    result=dict(Id=book["Id"],Summary=summarize(rows),Groups=[dict(Axis=k[0],Value=k[1],**summarize(v)) for k,v in sorted(groups.items())],
        QuoteAmbiguities=len(ambiguous),ObservedAdmissionIdentities=len({(x["DecisionAt"],x["Symbol"],x["Side"]) for x in rows}),
        RejectedFullPopulationAvailable=False,FillHorizonSelectionReconstructed=False,ContinuousIntrabarPathCertified=False,
        InformationalLabelsAreNotTradeReturns=True,CounterfactualActionsEvaluated=0)
    return result,rows

def contrast(a,b):
    # Compare thesis clock/direction -> terms (volume, geometry) -> execution clock
    # -> family; never key the old offer by the new horizon.
    def key(x):return (x["DecisionAt"],x["Symbol"],x["Side"])
    def group(rows):
        out=collections.defaultdict(list)
        for row in rows:out[key(row)].append(row)
        return out
    aa,bb=group(a),group(b);common=aa.keys()&bb.keys()
    ambiguous=[k for k in common if len(aa[k])!=1 or len(bb[k])!=1]
    matched=[(aa[k][0],bb[k][0]) for k in common if len(aa[k])==len(bb[k])==1]
    def terms(x):return (x["Units"],x["Stop"],x["Target"])
    same_terms=[(x,y) for x,y in matched if terms(x)==terms(y) and x["Stop"] is not None and x["Target"] is not None]
    exact=[(x,y) for x,y in same_terms if x["Filled"] and y["Filled"] and x["FillAt"]==y["FillAt"] and x["Closed"] and y["Closed"]]
    ax=[x for k in aa.keys()-bb.keys() for x in aa[k] if x["Closed"]]
    bx=[x for k in bb.keys()-aa.keys() for x in bb[k] if x["Closed"]]
    xn=net_sum([x for x,y in exact]);yn=net_sum([y for x,y in exact])
    return dict(OriginalIdentities=len(aa),NewIdentities=len(bb),CommonIdentities=len(common),
        AmbiguousCommonIdentities=len(ambiguous),OriginalOnlyIdentities=len(aa.keys()-bb.keys()),NewOnlyIdentities=len(bb.keys()-aa.keys()),
        SameTerms=len(same_terms),ExactSharedClosedEntry=len(exact),FamilyReassignment=sum(x["Family"]!=y["Family"] for x,y in matched),
        HorizonChanged=sum(x["Resolution"]!=y["Resolution"] for x,y in matched),
        SharedClosedEntryNetDeltaEur=None if xn is None or yn is None else yn-xn,
        OriginalOnlyClosed=len(ax),NewOnlyClosed=len(bx),OriginalOnlyClosedNetEur=net_sum(ax),NewOnlyClosedNetEur=net_sum(bx),
        DescriptiveMatchedPopulationsNotCausalCounterfactual=True)

def selftest():
    need(bps(D(100),D(101),1)==100 and bps(D(100),D(101),-1)==-100,"CYCLE_DIRECTION")
    need(net_sum([{"NetEur":D(1)},{"NetEur":None}]) is None,"CYCLE_UNKNOWN_NET")
    a=dict(DecisionAt=100,Symbol="X",Side=1,Units=1,Stop=90,Target=110,Filled=True,FillAt=101,Closed=True,
        Family="A",Resolution="H1x1",NetEur=D(2))
    b=dict(a,Family="B",Resolution="H1x4",NetEur=D(3))
    c=contrast([a],[b])
    need(c["CommonIdentities"]==c["SameTerms"]==c["ExactSharedClosedEntry"]==c["FamilyReassignment"]==c["HorizonChanged"]==1 and
         c["SharedClosedEntryNetDeltaEur"]==1,"CYCLE_IDENTITY_FIXTURE")
    need(contrast([a,a],[b])["AmbiguousCommonIdentities"]==1,"CYCLE_AMBIGUITY_FIXTURE")
