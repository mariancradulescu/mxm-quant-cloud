"""Use the immutable authority receipts and actual completed-cycle identities.
No raw tick scan, no new broker collection, no synthetic valuation or fill.
"""
import argparse,collections,hashlib,json,subprocess
from pathlib import Path
from decimal import Decimal as D
AUTH="b3fa493d081f72e3c6471134f553e5d92d47105c"
WIT="acb2658cd428eadd62202a7886561680f39525ed"
ORIG="db2cdaa123a913c2fe0c3eb892513fb44c245ab1"
BOOKS=("MIN_PROXY_PRIOR","JOINT_PRIOR","JOINT_MATCHED_PRIOR","JOINT_CONTEXT","JOINT_CYCLE","JOINT_CYCLE_MANAGEMENT")
def need(x,message):
    if not x:raise ValueError(message)
def git(rev,path):
    return subprocess.check_output(["git","show",rev+":"+path])
def manifest(rev,root,name):
    return {n.removeprefix("./"):h for h,n in (l.split("  ",1) for l in git(rev,root+name).decode().splitlines())}
def bound(rev,root,hashes,name):
    raw=git(rev,root+name)
    need(hashlib.sha256(raw).hexdigest()==hashes[name],"PRIORITY_IMMUTABLE_MEMBER_HASH")
    return json.loads(raw,parse_float=D)
def route(asset,edges):
    if asset is None:return None
    if asset=="EUR":return []
    graph=collections.defaultdict(list)
    for e in edges:
        a=e["Authority"]
        if not a["Causes"] and a["BidValueKnown"] and a["AskValueKnown"] and a["BidCoverage"] and a["AskCoverage"]:
            graph[e["BaseAsset"]].append((e["QuoteAsset"],e["Symbol"]))
            graph[e["QuoteAsset"]].append((e["BaseAsset"],e["Symbol"]))
    seen={asset};queue=collections.deque([(asset,[])])
    while queue:
        node,path=queue.popleft()
        for other,symbol in sorted(graph[node]):
            if other in seen:continue
            nxt=path+[symbol]
            if other=="EUR":return nxt
            seen.add(other);queue.append((other,nxt))
    return None
def check():
    fixture=dict(BidValueKnown=True,AskValueKnown=True,BidCoverage=True,AskCoverage=True,Causes=[])
    edges=[dict(BaseAsset="USD",QuoteAsset="JPY",Symbol="USDJPY",Authority=fixture),
           dict(BaseAsset="EUR",QuoteAsset="JPY",Symbol="EURJPY",Authority=fixture)]
    need(route("USD",edges)==["USDJPY","EURJPY"],"PRIORITY_ROUTE_FIXTURE")
    edges[1]["Authority"]=dict(fixture,Causes=["DIRECT_ASK_STALE"])
    need(route("USD",edges) is None,"PRIORITY_STALE_ROUTE_FIXTURE")
def run(out):
    check();out.mkdir(parents=True,exist_ok=True)
    ar="evidence/exposed-authority-source/";wr="evidence/exposed-monetary-witnesses/";orr="evidence/complete-cycle-joint-capital/"
    ah=manifest(AUTH,ar,"DURABLE_SHA256SUMS");wh=manifest(WIT,wr,"SHA256SUMS");oh=manifest(ORIG,orr,"DURABLE_SHA256SUMS")
    authority=bound(AUTH,ar,ah,"source-authority.json")
    need(len(authority)==5350 and len({(x["Symbol"],x["At"]) for x in authority})==5350,"PRIORITY_SOURCE_ROSTER")
    targets={}
    for x in authority:
        a=x["Authority"];stale=[s for s in ("BID","ASK") if "DIRECT_"+s+"_STALE" in a["Direct"]["Causes"]]
        fx="QUOTE_ASSET_FX_UNAVAILABLE" in a["Causes"]
        if len(stale)==1 or len(stale)==0 and fx:
            targets[(x["Symbol"],x["At"])]=(x,stale,fx)
    need(sum(len(s)==1 for _,s,_ in targets.values())==153 and sum(not s for _,s,_ in targets.values())==7,"PRIORITY_TARGET_COUNT")
    linked=collections.defaultdict(list);counts=collections.Counter();symbol_counts=collections.defaultdict(collections.Counter)
    for book in BOOKS:
        feedback=bound(ORIG,orr,oh,book+"-complete-cycle-feedback.json")
        by={x["Id"]:x for x in feedback}
        need(len(by)==len(feedback),"PRIORITY_UNIQUE_COMPLETED_ID")
        closed=bound(ORIG,orr,oh,book+"-closed.json")
        terminal={x["PositionId"]:x for x in closed if x["CompletesRoundTrip"]}
        need(len(terminal)==sum(x["CompletesRoundTrip"] for x in closed),"PRIORITY_UNIQUE_CLOSED_ID")
        for w in bound(WIT,wr,wh,book+"-exposed-witnesses.json"):
            for p in w["Held"]:
                key=(p["Symbol"],w["At"])
                if key not in targets or p["Id"] not in w["UnknownFloatingPositions"]:continue
                x,stale,fx=targets[key];f=by.get(p["Id"]);c=terminal.get(p["Id"])
                side=None
                if f is not None:
                    need(c is not None and f["Symbol"]==c["Symbol"]==p["Symbol"] and
                        f["OpenedAt"]==c["OpenedAt"] and f["ClosedAt"]==c["ClosedAt"] and
                        f["OpenedAt"]<=w["At"]<=f["ClosedAt"] and f["Side"] in (-1,1) and
                        f["MonetaryComplete"] and f["CurrentPolicy"] and f["PolicySource"]==book,
                        "PRIORITY_ACTUAL_POSITION_FEEDBACK_BINDING")
                    side=f["Side"]
                trade_side=None if side is None else "BID" if side==1 else "ASK"
                direct=x["Authority"]["Direct"]
                trade_fresh=None if trade_side is None else trade_side not in stale and all(
                    direct[k] for k in (("BidValueKnown","BidCoverage","BidResponseAtDecisionCovered") if trade_side=="BID" else
                        ("AskValueKnown","AskCoverage","AskResponseAtDecisionCovered")))
                item=dict(Book=book,Position=p["Id"],Symbol=p["Symbol"],At=w["At"],Side=side,
                    TradeSide=trade_side,TradeSideFreshCandidate=trade_fresh,FxUnknown=fx,
                    PositionSideEvidence="ORIGINAL_COMPLETED_CYCLE_FEEDBACK" if side is not None else "NOT_IN_AVAILABLE_FEEDBACK",
                    ConditionalMonetaryValuationRecovered=False)
                linked[key].append(item);counts["PositionClockWitnesses"]+=1
                counts["DirectionKnown"]+=side is not None
                counts["TradeSideFreshCandidate"]+=trade_fresh is True
                counts["TradeSideFreshWithoutRecordedQuoteFxGap"]+=trade_fresh is True and not fx
                counts["DirectionUnknown"]+=side is None
                symbol_counts[p["Symbol"]]["PositionClockWitnesses"]+=1
                symbol_counts[p["Symbol"]]["DirectionKnown"]+=side is not None
                symbol_counts[p["Symbol"]]["TradeSideFreshWithoutRecordedQuoteFxGap"]+=trade_fresh is True and not fx
    records=[]
    for key,(x,stale,fx) in sorted(targets.items()):
        witnesses=linked[key];need(witnesses and set(w["Book"] for w in witnesses)==set(x["Books"]),"PRIORITY_BOOK_SYMBOL_CLOCK_BINDING")
        a=x["Authority"]
        graph_route=route(a["QuoteAsset"],x["FxDependencies"]) if fx else None
        records.append(dict(Symbol=key[0],At=key[1],StaleSides=stale,QuoteAsset=a["QuoteAsset"],FxUnknown=fx,
            StructuralFreshFxRouteCandidate=graph_route,PositionWitnesses=witnesses,
            ExactMonetaryAuthorityRecovered=False,ExecutableFillCertified=False))
    result=dict(Study="OWNER_PRIORITY_SINGLE_SIDE_AND_FX_AUTHORITY_1",Targets=len(records),SingleSideStale=153,
        FxOnly=7,Counts=dict(counts),DistinctPositionDomains=len({(w["Book"],w["Position"]) for a in records for w in a["PositionWitnesses"]}),
        FxUnknownTargets=sum(a["FxUnknown"] for a in records),
        FxUnknownWithStructuralFreshRoute=sum(a["FxUnknown"] and a["StructuralFreshFxRouteCandidate"] is not None for a in records),
        BySymbol={k:dict(v) for k,v in sorted(symbol_counts.items())},
        OriginalPositionsMissingFeedbackStayUnknown=True,DirectionReadbackRetrospectiveOnly=True,
        PriceAndRateValuesPublished=False,HistoricalEquityRestored=False,ContinuousRiskAuthorityRestored=False,
        SourceTicksScanned=0,SourceBrokerRequests=0,OriginalStrategiesReplayed=0,Orders=0,CloudActivated=False)
    for name,obj in [("summary.json",result),("priority-targets.json",records)]:
        (out/name).write_text(json.dumps(obj,sort_keys=True,separators=(",",":"))+"\n")
    print("PRIORITY_AUTHORITY_SUMMARY",json.dumps(result,sort_keys=True))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("out",nargs="?",type=Path);a=p.parse_args()
    if a.out is None:check()
    else:run(a.out)
