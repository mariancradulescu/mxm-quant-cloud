"""Causal quote opportunity analysis on the exact conserved universe tranche.
No account connection, historical tariff inference, fill or funded NET claim.
"""
import argparse,json,os
from collections import Counter
from decimal import Decimal
from pathlib import Path
from . import owner_universe_dated_source as source
from . import source_history_universe as src
from . import owner_eer1_source as custody
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
from .verified_research_cache import sha
REG=Path("ops/universe-quote-economics-20261211.json")
EXPECTED={"Study":"OWNER_UNIVERSE_DATED_QUOTE_ECONOMICS_1","SourceRun":48741942948,"SourceRevision":"79d93e8f9369b9c95207ff3a97353bfaa53fb06b","Artifacts":{"Public":{"Id":16499273770,"Sha256":"877a979d7abf37d8e8d17cbdf4178ea323955d4808d1b5a97a50cc8dc7c64472"},"Protected":{"Id":16499727292,"Sha256":"31f6da8245bb817e4a6ebee28ce7af71f1ffa68dc1293f6e6353658b64250d60"},"Plan":{"Id":16499146930,"Sha256":"4207ad35d1ec31532985e9bb4f0e54ef4536d10cacbe32868e0bde55cd936453"}},"SourceCounts":{"Selected":12,"CurrentContracts":12,"CurrentMarginSymbols":12,"CompleteTwoSidedWindows":72,"RequestedWindows":72,"TickRecords":113245,"SpreadSamplesKnown":226,"SpreadSamplesUnknown":134,"VerifiedSourceRequests":171},"SampleMinutes":1,"FeatureMinutes":5,"HorizonsMinutes":[1,5,10],"FreshnessMs":30000,"Policies":["LONG_REFERENCE","SHORT_REFERENCE","MOMENTUM","REVERSAL"],"NewBrokerRequests":0,"Orders":0,"CloudActivated":False,"PortfolioEligibleCertified":False,"FundedEvaluation":False}
OUT=Path("universe-quote-economics-public")
D=Decimal
M=60000
def config():
    p=source.read(REG)
    need(p==EXPECTED,"UNIVERSE_QUOTE_ECONOMICS_REGISTRATION")
    return p
def mid(q):return (D(q[0])+D(q[1]))/2
def quote_at(rows,t,age):
    b=source.quote_clock(rows["BID"],t,age);a=source.quote_clock(rows["ASK"],t,age)
    return (b,a) if b is not None and a is not None and a>=b>0 else None
def signed_result(q0,q1,side):
    base=mid(q0);gross=D(10000)*side*(mid(q1)-base)/base
    debit=D(10000)*(D(q0[1]-q0[0])+D(q1[1]-q1[0]))/(2*base)
    residual=gross-debit
    direct=D(10000)*(D(q1[0]-q0[1]) if side==1 else D(q0[0]-q1[1]))/base
    need(abs(residual-direct)<D("0.000000000000000001"),"UNIVERSE_QUOTE_IDENTITY")
    return gross,debit,residual
def report(window,p):
    lo,hi,complete,data=window
    rows={s:sorted(v) for s,v in data.items()}
    quotes={t:quote_at(rows,t,p["FreshnessMs"]) if complete else None for t in range(lo+M,hi+1,M)}
    spread=[D(10000)*(q[1]-q[0])/mid(q) for q in quotes.values() if q]
    counters={}
    results={}
    for h in p["HorizonsMinutes"]:
        for policy in p["Policies"]:
            key=f"{h}m/{policy}";c=Counter();triples=[]
            for t,q in quotes.items():
                if t+h*M>hi:continue
                c["Candidate"]+=1
                if q is None:c["UnknownEntry"]+=1;continue
                if policy in ("MOMENTUM","REVERSAL"):
                    prior=quotes.get(t-p["FeatureMinutes"]*M)
                    if prior is None:c["UnknownFeature"]+=1;continue
                    delta=mid(q)-mid(prior)
                    if delta==0:c["Wait"]+=1;continue
                    side=(1 if delta>0 else -1)*(1 if policy=="MOMENTUM" else -1)
                else:side=1 if policy=="LONG_REFERENCE" else -1
                q1=quotes.get(t+h*M)
                if q1 is None:c["UnknownExit"]+=1;continue
                c["Known"]+=1;g,d,z=signed_result(q,q1,side)
                c["PositiveGross"]+=int(g>0);c["PositiveAfterSpread"]+=int(z>0)
                triples.append((g,d,z))
            need(c["Candidate"]==sum(c[x] for x in ("UnknownEntry","UnknownFeature","Wait","UnknownExit","Known")),"UNIVERSE_QUOTE_PARTITION")
            counters[key]=c;results[key]=triples
    return spread,len(quotes),counters,results
def quantile(values,numerator,denominator):
    v=sorted(values)
    return str(v[(len(v)-1)*numerator//denominator]) if v else None
def aggregate(windows,p):
    spreads=[];clocks=0;counts={};values={}
    for w in windows:
        s,n,c,v=report(w,p);spreads+=s;clocks+=n
        for k,x in c.items():counts.setdefault(k,Counter()).update(x)
        for k,x in v.items():values.setdefault(k,[]).extend(x)
    result={}
    for k,c in sorted(counts.items()):
        z=values[k];n=len(z);need(n==c["Known"],"UNIVERSE_QUOTE_COUNT")
        avg=[str(sum((x[i] for x in z),D(0))/n) if n else None for i in range(3)]
        result[k]=dict(Counts={name:c[name] for name in ("Candidate","UnknownEntry","UnknownFeature","Wait","UnknownExit","Known","PositiveGross","PositiveAfterSpread")},MeanGrossBps=avg[0],MeanSpreadDebitBps=avg[1],MeanAfterSpreadBps=avg[2])
    return dict(SampleClocks=clocks,KnownQuoteClocks=len(spreads),UnknownQuoteClocks=clocks-len(spreads),SpreadBps=dict(Median=quantile(spreads,1,2),P90=quantile(spreads,9,10),Maximum=quantile(spreads,1,1)),Policies=result)
def restore_observations(root,journal_factory=None):
    """Restore the conserved source once for compatible research consumers.
    No economics, new provider call, or inference of historical contract terms.
    The optional journal adds canonical accession storage during exact readback.
    """
    p=config();root.mkdir(mode=0o700,parents=True,exist_ok=False)
    for k,a in p["Artifacts"].items():verified_download(a["Id"],p["SourceRun"],a["Sha256"],root/k)
    public=root/"Public";protected=root/"Protected";plan=root/"Plan"/"plan.json"
    summary=source.read(public/"summary.json");receipt=source.read(protected/"receipt.json");v=source.read(plan)
    need(all(summary[k]==n for k,n in p["SourceCounts"].items()) and summary["RunId"]==receipt["RunId"]==v["RunId"]==str(p["SourceRun"]),"UNIVERSE_QUOTE_SOURCE_COUNTS")
    need(summary["PlanSha256"]==receipt["PlanSha256"]==sha(plan) and v["RegistrationSha256"]==sha(source.REG),"UNIVERSE_QUOTE_PLAN")
    need(receipt==source.read(public/"auth-receipt.json") and receipt["AccountAuthenticated"] and receipt["ProviderViewScopeVerified"] and not receipt["RefreshAttempted"] and receipt["Orders"]==0 and not receipt["CloudActivated"],"UNIVERSE_QUOTE_SCOPE")
    raw=custody.unpack(protected,receipt["Sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(p["SourceRun"]))
    need(raw["RunId"]==receipt["RunId"] and raw["PlanSha256"]==receipt["PlanSha256"] and len(raw["Packets"])==receipt["SourceRequests"]==171,"UNIVERSE_QUOTE_RAW_BIND")
    account=src.decode(raw["Packets"][0]["reqType"],raw["Packets"][0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"UNIVERSE_QUOTE_ACCOUNT")
    windows={}
    def receive(name,lo,hi,complete,rows):
        windows.setdefault(name,[]).append((lo,hi,complete,rows))
    j=(journal_factory or src.ReadbackJournal)(raw["Packets"])
    # Exact original receipt reconstruction uses its historical quote semantics.
    # Current consumers independently use the full timestamp conflict gate.
    replayed=source.collect(j,account,source.check(),v,on_ticks=receive,historical_single_predecessor=True)
    need(j.index==len(raw["Packets"]) and replayed==raw["Result"] and replayed["Symbols"]==source.read(public/"observations.json") and replayed["AccountEurPepperstone"],"UNIVERSE_QUOTE_READBACK")
    need(sum(len(w) for w in windows.values())==72 and sum(len(side) for w in windows.values() for _,_,_,data in w for side in data.values())==113245,"UNIVERSE_QUOTE_WINDOW_COUNTS")
    roster=src.decode(raw["Packets"][2]["resType"],raw["Packets"][2]["res"])
    assets=src.decode(raw["Packets"][1]["resType"],raw["Packets"][1]["res"])
    need(src.matching(roster,source.m.ProtoOASymbolsListRes,account) and
        src.matching(assets,source.m.ProtoOAAssetListRes,account),"UNIVERSE_QUOTE_SYMBOL_IDENTITY")
    names={x.assetId:x.name for x in assets.asset}
    selected={x["Symbol"] for x in replayed["Symbols"]}
    identities=[dict(Symbol=x.symbolName,InstrumentId=int(x.symbolId),
        BaseAsset=names.get(src.field(x,"baseAssetId")),QuoteAsset=names.get(src.field(x,"quoteAssetId")),
        CategoryId=src.field(x,"symbolCategoryId"),Enabled=src.field(x,"enabled"),
        MetadataAvailableAt=raw["Packets"][2]["availableAt"]) for x in roster.symbol if x.symbolName in selected]
    need(len(identities)==len(selected)==len({x["InstrumentId"] for x in identities}),"UNIVERSE_QUOTE_SYMBOL_ROSTER")
    return p,replayed,windows,identities
def verify():
    p,replayed,windows,_=restore_observations(Path(os.environ["RUNNER_TEMP"])/"universe-quote-economics")
    rows=[]
    for symbol in replayed["Symbols"]:
        name=symbol["Symbol"];a=aggregate(windows[name],p)
        a.update(Symbol=name,CurrentMarginObservation=symbol["Margin"],HistoricalTariffsCertified=False,PortfolioEligibleCertified=False)
        rows.append(a)
    report=dict(Study=p["Study"],SourceRun=p["SourceRun"],RegistrationSha256=sha(REG),Rows=rows,Totals=aggregate([w for ws in windows.values() for w in ws],p),NewBrokerRequests=0,Orders=0,CloudActivated=False,FundedEvaluation=False,ExecutionCertified=False,HistoricalTariffsCertified=False,PortfolioEligibleCertified=0,DependenceAndSelectionExposed=True,NotNativeWorkerInput=True)
    OUT.mkdir(exist_ok=False);source.write(OUT/"summary.json",report)
    print("UNIVERSE_QUOTE_ECONOMICS",json.dumps(dict(Symbols=len(rows),Totals=report["Totals"],SymbolsAndMargins=[dict(Symbol=x["Symbol"],Known=x["KnownQuoteClocks"],Spread=x["SpreadBps"],Margin=x["CurrentMarginObservation"]) for x in rows])),flush=True)
def selftest():
    p=config();g,d,z=signed_result((99,101),(102,104),1)
    need(g==300 and d==200 and z==100 and signed_result((99,101),(102,104),-1)[2]==-500,"UNIVERSE_QUOTE_ORACLE")
    q=aggregate([(0,599999,True,{"BID":[[M,99],[2*M,102]],"ASK":[[M,101],[2*M,104]]})],p)
    need(q["KnownQuoteClocks"]==2 and q["UnknownQuoteClocks"]==7 and q["Policies"]["1m/LONG_REFERENCE"]["Counts"]["Known"]==1,"UNIVERSE_QUOTE_UNKNOWN_ORACLE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","verify"]);x=a.parse_args().stage
    {"check":selftest,"verify":verify}[x]()
