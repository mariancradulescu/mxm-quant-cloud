"""Global research triage on immutable public evidence, not a monetary engine.
Archive replay only; no broker requests, orders, capital or price fabrication.
No historical reference membership participates in priority.
"""
import argparse
from collections import Counter, defaultdict
from decimal import Decimal, InvalidOperation
from fractions import Fraction
import hashlib
import json
from pathlib import Path, PurePosixPath
import zipfile

PINS = {
    "inventory": (16493246126, "0e6fa954d969e5a533d1fab990f2bbbfaafb7fd200a79c6c2f0ebb62fd70f833"),
    "quote": (16499229084, "a26f69ed33e57621e63755b6ba29aa68aacb78f2f303ab447c86230b36122ede"),
    "monetary": (15271114536, "aaa6707110af95b5cbdbab4a962ce9d98c18fcea106ac5bdb6aa178acd4be3a4"),
    "adaptive": (15282365392, "88403e9a5ebdf71e66a4378a78716f59c77694ab93dafc797bceed05c79b9ad2"),
    "context": (16964274080, "3a794cdb710687a9524df8eb933603aaf461ec6ce0f3ea273f8f1a2686e4ffcd"),
}
STUDY = "OWNER_GLOBAL_ADAPTIVE_EVIDENCE_FRONTIER_1"
def need(ok, reason):
    if not ok:
        raise ValueError(reason)
def unique(pairs):
    result = {}
    for k,v in pairs:
        need(k not in result, "DUPLICATE_JSON_MEMBER")
        result[k]=v
    return result
def invalid_constant(s):
    raise ValueError("NONFINITE_JSON:"+s)
def decode(raw):
    return json.loads(raw, parse_float=Decimal, object_pairs_hook=unique, parse_constant=invalid_constant)
def inspect_zip(path, pin):
    with path.open("rb") as stream:
        need(hashlib.file_digest(stream, "sha256").hexdigest()==pin[1], "ARCHIVE_IDENTITY")
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        need(len(names)==len(set(names)), "DUPLICATE_ZIP_MEMBER")
        for n in names:
            p=PurePosixPath(n)
            need(not p.is_absolute() and ".." not in p.parts and "\\" not in n, "INVALID_ZIP_MEMBER")
        if "SHA256SUMS" not in names:
            # Older public artifacts have no inner manifest; the exact ZIP pin still binds all bytes.
            need(pin[0] in (15271114536,15282365392),"MISSING_MANIFEST")
            return {n:decode(z.read(n)) for n in names if n.endswith(".json")}
        manifest={}
        for line in z.read("SHA256SUMS").decode().splitlines():
            h,n=line.split("  ",1); n=n.removeprefix("./")
            need(n not in manifest, "DUPLICATE_MANIFEST_MEMBER")
            manifest[n]=h
        need(set(manifest)==set(names)-{"SHA256SUMS"}, "MANIFEST_ROSTER")
        for n,h in manifest.items():
            need(hashlib.sha256(z.read(n)).hexdigest()==h, "MEMBER_IDENTITY")
        return {n:decode(z.read(n)) for n in names if n.endswith(".json")}
def finite(v):
    need(type(v) in (str,int,Decimal), "INVALID_NUMERIC")
    try:
        n=Decimal(v)
    except InvalidOperation as exc:
        raise ValueError("INVALID_NUMERIC") from exc
    need(n.is_finite(), "NONFINITE_NUMERIC")
    return n
def finite_nonnegative_margin(v):
    need(type(v) in (str,int,Decimal), "INVALID_MARGIN_VALUE")
    try:
        n=Decimal(v)
    except InvalidOperation as exc:
        raise ValueError("INVALID_MARGIN_VALUE") from exc
    need(n.is_finite() and n>=0, "INVALID_MARGIN_VALUE")
    return n
def valid_margin_pair(buy, sell, observed_at, as_of, time_reason):
    need(type(observed_at) is int and observed_at<as_of, time_reason)
    return {"Buy":finite_nonnegative_margin(buy),"Sell":finite_nonnegative_margin(sell),"ObservedAt":observed_at}
def unique_by(rows, key):
    result={r[key]:r for r in rows}
    need(len(result)==len(rows) and all(type(k) is str and k for k in result), "ROW_IDENTITY")
    return result
def quote_summary(row):
    need(row["KnownQuoteClocks"]+row["UnknownQuoteClocks"]==row["SampleClocks"], "QUOTE_CLOCKS")
    results={}
    for k,v in row["Policies"].items():
        c=v["Counts"]
        need(all(type(x) is int and x>=0 for x in c.values()), "QUOTE_COUNTS")
        need(c["Candidate"]==sum(c[x] for x in ("UnknownEntry","UnknownFeature","UnknownExit","Known","Wait")) and
             c["PositiveAfterSpread"]<=c["Known"] and c["PositiveGross"]<=c["Known"], "QUOTE_PARTITION")
        operands=[v[n] for n in ("MeanGrossBps","MeanSpreadDebitBps","MeanAfterSpreadBps")]
        need(all(x is None for x in operands) if c["Known"]==0 else all(x is not None for x in operands), "QUOTE_NULL_AUTHORITY")
        if c["Known"]:
            g,d,n=map(finite,operands)
            need(d>=0 and abs(g-d-n)<=Decimal("1e-20"),"QUOTE_COST_IDENTITY")
        results[k]={"Known":c["Known"],"Candidate":c["Candidate"],"MeanGrossBps":operands[0],"MeanSpreadDebitBps":operands[1],"MeanAfterSpreadBps":operands[2]}
    need(len(results)==12, "QUOTE_POLICY_ROSTER")
    positives=sorted(k for k,v in results.items() if v["MeanAfterSpreadBps"] is not None and finite(v["MeanAfterSpreadBps"])>0)
    return dict(Symbol=row["Symbol"],KnownQuoteClocks=row["KnownQuoteClocks"],SampleClocks=row["SampleClocks"],
        MedianSpreadBps=row["SpreadBps"]["Median"],ExposedPositivePolicies=positives,Policies=results,
        DatedMargin=row["CurrentMarginObservation"],Qualified=False)
def plan(inventory,coverage,quotes,as_of,monetary=(),adaptive=()):
    by=unique_by(inventory,"Symbol");q=unique_by(quotes,"Symbol")
    prior=unique_by(adaptive,"Symbol")
    need(not prior or set(prior)==set(by),"ADAPTIVE_ROSTER_MISMATCH")
    money=set(monetary)
    need(len(money)==len(monetary) and money<=set(by),"MONETARY_ROSTER_MISMATCH")
    frames=defaultdict(dict)
    for x in coverage:
        need(x["Timeframe"] not in frames[x["Symbol"]] and x["Rows"]>0 and x["LastClose"]<as_of,"CAUSAL_COVERAGE")
        frames[x["Symbol"]][x["Timeframe"]]=(x["Rows"],x["LastClose"])
    need(set(q)<=set(by),"QUOTE_OUTSIDE_ROSTER")
    cats=Counter(x["CategoryId"] for x in inventory)
    covered=Counter(x["CategoryId"] for x in inventory if x["Symbol"] in frames or x["ExistingClosedBarSeries"])
    rows=[]
    for name,x in by.items():
        need(x["ContractObservedAt"]<as_of,"FUTURE_CONTRACT")
        raw_margin=x["ObservedMinimumMarginEur"]
        at=x["MarginObservedAt"]
        margin=None
        if raw_margin is not None:
            need(isinstance(raw_margin,(list,tuple)) and len(raw_margin)==2,"INVALID_MARGIN_PAIR")
            margin=valid_margin_pair(raw_margin[0],raw_margin[1],at,as_of,"FUTURE_INVENTORY_MARGIN")
        a=prior.get(name)
        if a:
            need(a["Category"]==x["CategoryId"] and a["InventoryObservedAt"]<as_of,"ADAPTIVE_IDENTITY")
            buy_m,sell_m=a["BuyMinimumMarginEur"],a["SellMinimumMarginEur"]
            need((buy_m is None)==(sell_m is None),"INCOMPLETE_ADAPTIVE_MARGIN_PAIR")
            if buy_m is not None:
                cand=valid_margin_pair(buy_m,sell_m,a["MarginObservedAt"],as_of,"FUTURE_ADAPTIVE_MARGIN")
                if margin is None or cand["ObservedAt"]>margin["ObservedAt"]:
                    margin=cand
        quote=q.get(name)
        # Newer dated evidence is not current funding authority.
        if quote:
            m=quote["DatedMargin"]
            need(type(m["ObservedAt"]) is int and m["ObservedAt"]<as_of,"FUTURE_MARGIN")
            minimum=[v for v in m["Values"] if v["VolumeProtocolCents"]==x["MinimumVolumeProtocolCents"]]
            if minimum and (margin is None or m["ObservedAt"]>margin["ObservedAt"]):
                need(len(minimum)==1,"MINIMUM_MARGIN_IDENTITY")
                margin=valid_margin_pair(minimum[0]["BuyEur"],minimum[0]["SellEur"],m["ObservedAt"],as_of,"FUTURE_MARGIN")
        history=bool(frames[name] or x["ExistingClosedBarSeries"])
        actions=[]
        if not history: actions.append("SEARCH_ESTATE_BEFORE_PRELIMINARY_BAR_PROBE")
        else: actions.append("CONTEXT_INCREMENTAL_VALUE_ABLATION")
        if not x["ContractKnown"] or not x["VolumeGridKnown"] or not x["NominalSchedule"]:
            actions.append("COMPLETE_DATED_CONTRACT")
        if margin is None: actions.append("SEARCH_ESTATE_BEFORE_MINIMUM_MARGIN_PROBE")
        if name in money: actions.append("REUSE_EXISTING_MONETARY_SOURCE_AND_CHECK_GAPS")
        if quote is None and name not in money: actions.append("SEARCH_ESTATE_BEFORE_PAIRED_QUOTE_PROBE")
        elif quote is not None:
            actions.append("EVALUATE_INDEPENDENT_MATCHED_POLICY_WINDOWS")
            if quote["KnownQuoteClocks"]<quote["SampleClocks"]: actions.append("RESOLVE_SESSION_OR_QUOTE_GAPS")
        actions.append("ESTABLISH_DATED_FULL_CYCLE_COST_AUTHORITY")
        if x["TradingMode"]!=0: actions.append("RECHECK_DATED_TRADE_MODE_BY_DIRECTION")
        if quote and quote["ExposedPositivePolicies"]: actions.append("TEST_EXPOSED_HYPOTHESES_WITH_ALL_FIXED_CONTROLS")
        rows.append(dict(Symbol=name,CategoryId=x["CategoryId"],ReferenceAnnual=x["InAnnual13"],
            DatedTradingMode=x["TradingMode"],ContractObservedAt=x["ContractObservedAt"],
            InstrumentId=a["SymbolId"] if a else None,AssetClass=a["AssetClass"] if a else None,ExistingMonetarySource=name in money,
            ExistingHistory=history,RecentFrames=sorted(frames[name]),DatedMargin=margin,
            QuoteProbeObserved=quote is not None,ResearchActions=actions,
            HistoricalEconomicPotential="UNESTABLISHED" if quote is None else "EXPOSED_PRICE_PROXY_ONLY",
            CurrentMonetaryFeasibility="UNKNOWN",PortfolioMarginalNet="UNKNOWN",Qualified=False))
    # A queue is a research question, not a promotion or a universal score.
    # Category coverage is a tie/coverage allocator, not a permanent quota.
    def key(r):
        return (Fraction(covered[r["CategoryId"]],cats[r["CategoryId"]]),
                hashlib.sha256(r["Symbol"].encode()).hexdigest())
    actions=defaultdict(list)
    for r in rows:
        for a in r["ResearchActions"]:actions[a].append(r)
    queues={a:[r["Symbol"] for r in sorted(group,key=key)] for a,group in sorted(actions.items())}
    return rows,queues,sorted(set(frames)-set(by))
def run(paths,out,as_of):
    d={k:inspect_zip(paths[k],pin) for k,pin in PINS.items()}
    inventory=d["inventory"]["inventory.json"]
    q=d["quote"]["summary.json"]
    info=d["context"]["information.json"]
    need(len(inventory)==5343 and d["inventory"]["summary.json"]["Inventory"]==len(inventory),"PINNED_INVENTORY")
    need(len(q["Rows"])==12 and not q["FundedEvaluation"] and not q["ExecutionCertified"] and not q["HistoricalTariffsCertified"],"PINNED_QUOTE_SCOPE")
    need(len(info["Coverage"])==709 and info["PriceInformationOnly"] and not info["PortfolioEvaluated"],"PINNED_CONTEXT_SCOPE")
    quotes=[quote_summary(r) for r in q["Rows"]]
    monetary=d["monetary"]["source-receipt.json"]
    need(monetary["SourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4" and monetary["Orders"]==0 and not monetary["CloudActivated"],"MONETARY_SOURCE_IDENTITY")
    money=monetary["Evidence"]["EconomicMarkets"]
    need(len(money)==61,"PINNED_MONETARY_SCOPE")
    rows,queues,aliases=plan(inventory,info["Coverage"],quotes,as_of,money,d["adaptive"]["ranked-inventory.json"])
    summary=dict(Study=STUDY,AsOf=as_of,SourceArchives={k:dict(Artifact=v[0],SHA256=v[1]) for k,v in PINS.items()},
        OfficialInventory=len(rows),CategoryCount=len(set(r["CategoryId"] for r in rows)),
        RecentSeries=len(info["Coverage"]),RecentMarkets=len(set(x["Symbol"] for x in info["Coverage"])),
        RecentBars=sum(x["Rows"] for x in info["Coverage"]),OutsideRosterContext=aliases,
        ExistingMonetarySourceMarkets=len(money),DatedMarginKnown=sum(r["DatedMargin"] is not None for r in rows),
        QuoteProbeOverlapWithMonetary=sorted(set(money)&{x["Symbol"] for x in quotes}),
        AllReferenceAndNonReferenceRetained=True,ResearchActions={k:len(v) for k,v in queues.items()},
        QueueFirstTen={k:v[:10] for k,v in queues.items()},
        NonannualProbeResults=quotes,AllPolicyTotals=quote_summary(dict(q["Totals"],Symbol="ALL_12",CurrentMarginObservation=None)),
        Qualified=0,NoNewBrokerRequests=True,Orders=0,CapitalResets=0,CloudActivated=False,PortfolioEvaluated=False)
    out.mkdir(exist_ok=False)
    for name,data in (("summary",summary),("frontier",rows),("queues",queues)):
        (out/(name+".json")).write_text(json.dumps(data,default=str,ensure_ascii=False,separators=(",",":"))+"\n")
    return summary
def selftest():
    from copy import deepcopy
    x=dict(Symbol="NEW",CategoryId=1,ContractObservedAt=1,ContractKnown=True,VolumeGridKnown=True,NominalSchedule={"WeeklySeconds":100},ObservedMinimumMarginEur=None,MarginObservedAt=None,ExistingClosedBarSeries={},InAnnual13=False,TradingMode=1)
    y=dict(x,Symbol="OLD",InAnnual13=True,TradingMode=0)
    rows,queues,_=plan([x,y],[],[],10)
    need(set(queues["SEARCH_ESTATE_BEFORE_PRELIMINARY_BAR_PROBE"])=={"NEW","OLD"},"NO_REFERENCE_PRIVILEGE")
    need(all(r["CurrentMonetaryFeasibility"]=="UNKNOWN" and not r["Qualified"] for r in rows),"UNKNOWN_NOT_REJECTION")
    changed=[dict(x,InAnnual13=True),dict(y,InAnnual13=False)]
    need(queues==plan(changed,[],[],10)[1],"REFERENCE_TAG_INVARIANCE")
    need("RECHECK_DATED_TRADE_MODE_BY_DIRECTION" in rows[0]["ResearchActions"],"DATED_MODE_RECHECK")
    for bad_margin in ([-5,-3],["not-numeric","??"],[Decimal("NaN"),Decimal("1")],[Decimal("Infinity"),Decimal("1")],[float("nan"),1],[True,1],[1]):
        try: plan([dict(x,ObservedMinimumMarginEur=bad_margin,MarginObservedAt=2)],[],[],10)
        except ValueError: continue
        raise AssertionError("BAD_MARGIN_ACCEPTED:"+repr(bad_margin))
    for bad in ([x,x],[dict(x,ContractObservedAt=11)]):
        try: plan(bad,[],[],10)
        except ValueError: continue
        raise AssertionError("BAD_SOURCE_ACCEPTED")
    print("GLOBAL FRONTIER FIXTURES PASS")
if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--self-test",action="store_true")
    for k in PINS:p.add_argument("--"+k,type=Path)
    p.add_argument("--out",type=Path);p.add_argument("--as-of",type=int)
    a=p.parse_args()
    if a.self_test:selftest()
    else:
        s=run({k:getattr(a,k) for k in PINS},a.out,a.as_of)
        print(json.dumps({k:v for k,v in s.items() if k not in ("NonannualProbeResults","AllPolicyTotals")},default=str))
