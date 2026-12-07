"""Exact frozen-witness causal attribution. No policy execution or broker access."""
import argparse,hashlib,json,statistics,urllib.request
from collections import defaultdict
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .bounded_exact_json import write
REG=Path("ops/joint-net-causal-readback-20261207.json")
OUT=Path("evidence/joint-net-causal-readback")
REPO="mariancradulescu/mxm-quant-cloud"
D=Decimal
def get(url):
    with urllib.request.urlopen(urllib.request.Request(url,headers={"User-Agent":"MXM-exact-frozen-witness-readback"}),timeout=180) as r:return r.read()
def blob(data):return hashlib.sha1(b"blob "+str(len(data)).encode()+b"\0"+data).hexdigest()
def decode(data):return json.loads(data,parse_float=D)
def load_witness(commit,path,expected=None):
    raw=get("https://raw.githubusercontent.com/"+REPO+"/"+commit+"/"+path)
    digest=blob(raw)
    if expected:need(digest==expected,"READBACK_EXPECTED_BLOB")
    return decode(raw),dict(Commit=commit,Path=path,Blob=digest,Sha256=hashlib.sha256(raw).hexdigest())
def origin(t):
    parts=t["PositionId"].split("/")
    return int(parts[2]),parts[3],int(parts[4][1:])
def add(values):return sum(values,D(0))
def group_trades(trades,key):
    groups=defaultdict(list)
    for t in trades:groups[key(t)].append(t)
    return [dict(Key=k,Count=len(a),Gross=add(t["GrossEur"] for t in a),Net=add(t["NetEur"] for t in a),
        Positive=sum(t["NetEur"]>0 for t in a),Negative=sum(t["NetEur"]<0 for t in a)) for k,a in sorted(groups.items())]
def economic_status(meta,book):
    s=meta["Summary"];fund=meta.get("FinalFundingKnown",meta.get("UnknownFundingClocks")==0)
    flat=s["OpenPositions"]==s["PendingIntents"]==0 and not book["Unresolved"]
    return dict(Flat=flat,FundingKnown=fund,ClosedNet=meta["ClosedNet"],TerminalCash=s["CashEur"],
        TerminalEquity=s["LiquidationEquityEur"],
        ConditionalTerminalNet=meta["ClosedNet"] if flat and fund else None,
        UnknownEquityMoments=meta["UnknownEquityClocks"],SampledDD=s["MaximumSampledDrawdown"],
        CapitalTimeDenominatorComplete=meta["CapitalTimeDenominatorComplete"],
        FullCapitalProductivity=meta["NetPerMarginEurHour"],KnownMarginEurHours=meta["MarginEurHours"],
        GlobalDrawdownCertified=False)
def pair_books(left,right):
    a={origin(t):t for t in left["Closed"]};b={origin(t):t for t in right["Closed"]}
    need(len(a)==len(left["Closed"]) and len(b)==len(right["Closed"]),"ONE_COMPLETE_TRADE_PER_ORIGIN_IN_CURRENT_POLICIES")
    common=a.keys()&b.keys();onlya=a.keys()-b.keys();onlyb=b.keys()-a.keys()
    return dict(CommonFundedOrigins=len(common),OnlyLeft=len(onlya),OnlyRight=len(onlyb),
        CommonGrossDifference=add(b[k]["GrossEur"]-a[k]["GrossEur"] for k in common),
        CommonNetDifference=add(b[k]["NetEur"]-a[k]["NetEur"] for k in common),
        OnlyLeftNet=add(a[k]["NetEur"] for k in onlya),OnlyRightNet=add(b[k]["NetEur"] for k in onlyb),
        TotalClosedNetDifference=add(t["NetEur"] for t in right["Closed"])-add(t["NetEur"] for t in left["Closed"]),
        SameOriginDoesNotGuaranteeSameDirectionGeometryOrExecution=True,
        DifferenceIncludesSharedCapitalPropagation=True,CounterfactualOutcomesNotImputed=True)
def main():
    p=decode(REG.read_bytes())
    need(p["Study"]=="OWNER_JOINT_NET_CAUSAL_READBACK_1" and p["SourceBrokerRequests"]==p["PolicyReplays"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["IndependentConfirmation"],"READBACK_SCOPE")
    OUT.mkdir(parents=True,exist_ok=True)
    receipts=[];new,receipt=load_witness(p["AttributionCommit"],"evidence/joint-net-attribution/summary.json",p["AttributionSummaryBlob"]);receipts.append(receipt)
    old,receipt=load_witness(p["FrozenCommit"],"evidence/joint-net-capital/summary.json",p["FrozenSummaryBlob"]);receipts.append(receipt)
    need(new["SourceSha256"]==old["SourceSha256"]==p["SourceSha256"] and new["OriginalCompletedPolicyBooksReplayed"]==0,"READBACK_SOURCE_AND_REPLAY_SCOPE")
    selected,receipt=load_witness(p["AttributionCommit"],"evidence/joint-net-attribution/selected-opportunities.json");receipts.append(receipt)
    sides={(r["Model"],r["At"],r["Symbol"],r["H"]):r["Side"] for r in selected}
    books={};metadata={}
    for source,commit,folder in ((old,p["FrozenCommit"],"joint-net-capital"),(new,p["AttributionCommit"],"joint-net-attribution")):
        for meta in source["CommonBooks"]["Policies"]:
            key=meta["Policy"],meta["Cost"];book,receipt=load_witness(commit,"evidence/"+folder+"/"+meta["DetailsFile"]);receipts.append(receipt)
            need(key not in books,"NO_OVERWRITE_OF_FROZEN_POLICY_WITNESS")
            need(abs(add(t["NetEur"] for t in book["Closed"])-meta["ClosedNet"])<D("1e-18"),"EXACT_CLOSED_NATIVE_BRIDGE")
            books[key]=book;metadata[key]=meta
    cutoff=old["SourceRange"]["EvaluationFrom"]
    metrics=[]
    for (mode,cost),book in sorted(books.items()):
        ts=book["Closed"];alias="ENDPOINT_PRIOR_FUND_SEPARATED" if mode=="ENDPOINT_PRIOR" else mode
        for t in ts:
            k=origin(t);need((alias,*k) in sides,"FROZEN_DIRECTION_BOUND_TO_PREDECISION_WITNESS")
            t["_Side"]=sides[(alias,*k)]
        state=economic_status(metadata[(mode,cost)],book)
        wins=[t["NetEur"] for t in ts if t["NetEur"]>0];losses=[t["NetEur"] for t in ts if t["NetEur"]<0]
        ranked=sorted(ts,key=lambda t:t["NetEur"],reverse=True)
        curve=book["Curve"];unknown_intervals=add(D(curve[i+1]["At"]-c["At"])/D(3600000) for i,c in enumerate(curve[:-1]) if c["ConditionalEquityEur"] is None)
        large_held_gaps=[curve[i+1]["At"]-c["At"] for i,c in enumerate(curve[:-1]) if c["Held"]>0 and curve[i+1]["At"]-c["At"]>300000]
        metrics.append(dict(Policy=mode,Cost=cost,State=state,Trades=len(ts),Winners=len(wins),Losers=len(losses),
            WinRate=D(len(wins))/len(ts) if ts else None,MeanWinner=add(wins)/len(wins) if wins else None,
            MeanLoser=add(losses)/len(losses) if losses else None,ProfitFactor=add(wins)/-add(losses) if losses else None,
            NetPerCompleteTrade=add(t["NetEur"] for t in ts)/len(ts) if ts else None,
            FinancingCredits=add(max(D(0),-t["FinancingEur"]) for t in ts),
            FinancingDebits=add(max(D(0),t["FinancingEur"]) for t in ts),
            FinancingNonzeroTrades=sum(t["FinancingEur"]!=0 for t in ts),
            ByInstrument=group_trades(ts,lambda t:t["Symbol"]),ByDirection=group_trades(ts,lambda t:t["_Side"]),
            ByHorizon=group_trades(ts,lambda t:origin(t)[2]),
            ByInstrumentDirection=group_trades(ts,lambda t:t["Symbol"]+"/"+str(t["_Side"])),
            ByPhase=group_trades(ts,lambda t:"EARLIER_EXPOSED" if t["OpenedAt"]<cutoff else "LATER_EXPOSED"),
            CrossingPhaseTrades=sum(t["OpenedAt"]<cutoff<=t["ClosedAt"] for t in ts),
            ByEntryDay=group_trades(ts,lambda t:t["OpenedAt"]//86400000),
            ByFourHourUtcSession=group_trades(ts,lambda t:(t["OpenedAt"]//3600000%24)//4*4),
            TailAccounting=[dict(K=k,TopNet=add(t["NetEur"] for t in ranked[:k]),RemainingNet=add(t["NetEur"] for t in ranked[k:])) for k in (1,5,10)],
            TailRemovalIsAlternativePolicy=False,UnknownEquityIntervalHours=unknown_intervals,
            HeldClockGapsAboveFiveMinutes=len(large_held_gaps),LargestHeldClockGapMs=max(large_held_gaps,default=0),
            Counts=metadata[(mode,cost)]["Counts"],ObservedAccountingNotOperationalQualification=True))
    factorial=[]
    for cost in (0,2):
        names=["NET_PRIOR","NET_CONTEXT_PRIOR_GRID","NET_PRIOR_CONTEXT_GRID","NET_CONTEXT"]
        states={name:economic_status(metadata[(name,cost)],books[(name,cost)]) for name in names}
        complete=all(s["ConditionalTerminalNet"] is not None for s in states.values())
        n={name:states[name]["ConditionalTerminalNet"] for name in names}
        factorial.append(dict(Cost=cost,Cells=states,AllCellsTerminalReconciled=complete,
            ContextEffectOnPriorGrid=n["NET_CONTEXT_PRIOR_GRID"]-n["NET_PRIOR"] if complete else None,
            ContextEffectOnContextGrid=n["NET_CONTEXT"]-n["NET_PRIOR_CONTEXT_GRID"] if complete else None,
            GridEffectUnderPriorWeights=n["NET_PRIOR_CONTEXT_GRID"]-n["NET_PRIOR"] if complete else None,
            GridEffectUnderContextWeights=n["NET_CONTEXT"]-n["NET_CONTEXT_PRIOR_GRID"] if complete else None,
            Interaction=n["NET_CONTEXT"]-n["NET_PRIOR_CONTEXT_GRID"]-n["NET_CONTEXT_PRIOR_GRID"]+n["NET_PRIOR"] if complete else None,
            ConditionalDeterministicModelInterventions=True,IndependentCausalProfitQualification=False))
    comparisons=[]
    for cost in (0,2):
        for left,right in (("NET_PRIOR","NET_CONTEXT_PRIOR_GRID"),("NET_PRIOR_CONTEXT_GRID","NET_CONTEXT"),
            ("NET_PRIOR","NET_CONTEXT"),("NET_PRIOR_FIXED_PRICE","NET_CONTEXT_FIXED_PRICE"),("ENDPOINT_PRIOR","ENDPOINT_PRIOR_FUND_SEPARATED")):
            comparisons.append(dict(Cost=cost,Left=left,Right=right,PairedFunded=pair_books(books[(left,cost)],books[(right,cost)])))
    target,receipt=load_witness(p["AttributionCommit"],"evidence/joint-net-attribution/frozen-target-bridge.json");receipts.append(receipt)
    supported=[r for r in target if r["Supported"]]
    need(all(abs(r["NetDifference"]-r["EntryEffect"]-r["ExitEffect"]-r["FundingEffect"])<D("1e-18") for r in supported),"ENTRY_EXIT_FUNDING_BRIDGE")
    target_summary=dict(TotalFrozenTrades=len(target),MatchedTargetTrades=len(supported),Unmatched=len(target)-len(supported),
        DiagnosticNet=add(r["DiagnosticNet"] for r in supported),ActualNet=add(r["ActualNet"] for r in supported),
        EntryEffect=add(r["EntryEffect"] for r in supported),ExitEffect=add(r["ExitEffect"] for r in supported),
        FundingEffect=add(r["FundingEffect"] for r in supported),NetDifference=add(r["NetDifference"] for r in supported),
        MedianEntryDelayMs=statistics.median(r["EntryDelayMs"] for r in supported) if supported else None,
        MedianRequestToCloseFillMs=statistics.median(r["RequestToFillMs"] for r in supported if r["RequestToFillMs"] is not None) if any(r["RequestToFillMs"] is not None for r in supported) else None,
        UnmatchedOutcomesNotImputed=True,PositivePortfolioDoesNotCertifyDiagnosticPredictor=True)
    write(OUT/"summary.json",dict(Study=p["Study"],SourceSha256=p["SourceSha256"],Metrics=metrics,NetPriorContextFactorial=factorial,
        PairedCommonBookComparisons=comparisons,FrozenTargetTransfer=target_summary,PolicyReplays=0,
        ParametersOptimizedFromReadback=False,IndependentConfirmation=False,GlobalDrawdownCertified=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    write(OUT/"witness-receipts.json",receipts)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
if __name__=="__main__":
    argparse.ArgumentParser().parse_args()
    with localcontext() as ctx:ctx.prec=60;main()
