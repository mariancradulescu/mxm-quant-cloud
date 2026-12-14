"""New pre-request closed-bar relative-pressure information, not recency retuning.
Only the frozen earlier opportunity labels and independently pinned historical
bar source are used. Results are conditional intention diagnostics, not a book.
"""
import bisect,collections,itertools,json,statistics
from decimal import InvalidOperation
from .guard import CaptureContractError
from decimal import Decimal as D,getcontext
from pathlib import Path
from . import owner_risk_allocation_readback as frozen
from .bounded_exact_json import write
from .decode import need
getcontext().prec=60
DAY=86400000
ZERO=D(0)
SOURCE="EARLIER_13W_EXPOSED"
def mean(x):
    v=list(x);return sum(v,ZERO)/len(v)
def sign(x):return (x>0)-(x<0)
def bar_decimal(value):
    # Source JSON serializes prices as decimal strings; accept numeric JSON
    # too, but never boolean, binary float arithmetic, nonfinite or blank.
    if isinstance(value,bool) or not isinstance(value,(str,int,float,D)):
        return None
    try:
        v=D(str(value))
    except (InvalidOperation,ValueError):
        return None
    # The canonical source is emitted from native decimal prices. Reject
    # magnitudes outside that representable domain before doing arithmetic.
    return v if v.is_finite() and D("1e-28")<=v<=D("79228162514264337593543950335") else None

def bar_time(value):
    need(not isinstance(value,bool) and (isinstance(value,int) or
        isinstance(value,str) and value.isascii() and value.isdecimal()),"RELATIVE_PRICE_BAR_TIMESTAMP")
    t=int(value)
    need(0<=t<=253402300799999,"RELATIVE_PRICE_BAR_TIMESTAMP")
    return t

def bar_state(rows,origin,period,n):
    # This function is called with an index of all observed bars, but reads
    # only a contiguous, fully closed prefix. No high/low of a live bar.
    ends,by=rows
    i=bisect.bisect_right(ends,origin)
    if i<n or ends[i-1]!=origin:return None
    s=[by[t] for t in ends[i-n:i]]
    if any(b["CloseAt"]-b["OpenAt"]!=period or
        b["OpenAt"]%period!=0 or any(b[k] is None for k in ("Open","High","Low","Close")) or not (
        ZERO<b["Low"]<=min(b["Open"],b["Close"])<=max(b["Open"],b["Close"])<=b["High"]) for b in s):return None
    if any(a["CloseAt"]!=b["OpenAt"] for a,b in zip(s,s[1:])):return None
    scale=statistics.mean((b["High"]-b["Low"])/b["Open"] for b in s)
    if not scale.is_finite() or scale<=ZERO:return None
    move=(s[-1]["Close"]/s[0]["Open"]-1)/scale
    return move if move.is_finite() else None
def index_bars(rows):
    by={}
    for b in rows:
        normalized={k:bar_decimal(b.get(k)) for k in ("Open","High","Low","Close")}
        normalized.update(OpenAt=bar_time(b.get("OpenAt")),CloseAt=bar_time(b.get("CloseAt")))
        t=normalized["CloseAt"]
        need(normalized["OpenAt"]<t,"RELATIVE_PRICE_BAR_TIMESTAMP_ORDER")
        # Reject conflicting duplicate observations, including an invalid
        # row against a valid one; numerical spelling alone is not conflict.
        need(t not in by or by[t]==normalized,"RELATIVE_PRICE_BAR_CONTRADICTION")
        by[t]=normalized
    return sorted(by),by
def states(markets,origins,symbols):
    roster=[m for m in markets if m["Name"] in symbols]
    need(len({m["Name"] for m in roster})==len(roster),"RELATIVE_PRICE_MARKET_DUPLICATE")
    books={m["Name"]:(index_bars(m["H1"]),index_bars(m["M15"])) for m in roster}
    result={}
    for o in sorted(origins):
        h={k:bar_state(v[0],o,3600000,4) for k,v in books.items()}
        for k,v in books.items():
            peers=[x for q,x in h.items() if q!=k and x is not None]
            local=bar_state(v[1],o,900000,4)
            if h[k] is None or local is None or len(peers)<2:continue
            peer=statistics.median(peers)
            for side in (-1,1):
                result[(o,k,side)]=(sign(side*h[k]),sign(side*local),sign(side*(h[k]-peer)))
    return result
def target_label(x):
    y=frozen.label(x)
    if y is None:return None
    gross,net,occupancy,fill=y
    # Includes signed financing in the realized gross-minus-net bridge.
    return gross,gross-net,occupancy,D(fill),max(ZERO,-net)
def summary(rows):
    # Each day has one mass, each physical origin one mass within its day;
    # all identities at that origin share that mass.
    days=collections.defaultdict(list)
    for o,vs in rows:days[o//DAY].append(tuple(mean(v[i] for v in vs) for i in range(5)))
    return tuple(mean(mean(v[i] for v in day) for day in days.values()) for i in range(5))
def forecast(hist,origin,state):
    eligible=sorted((o,vs) for o,vs in hist.items() if o<origin)[-168:]
    filled=[o for o,vs in eligible if any(y[3] for _,y in vs)]
    if len(eligible)<24 or len({o//DAY for o,_ in eligible})<5 or len(filled)<24 or len({o//DAY for o in filled})<5:return None
    matching=[(o,[y for s,y in vs if s==state]) for o,vs in eligible]
    matching=[(o,vs) for o,vs in matching if vs]
    if len(matching)<12 or len({o//DAY for o,_ in matching})<3:return None
    prior=summary([(o,[y for _,y in vs]) for o,vs in eligible]);local=summary(matching)
    lam=D(len(matching))/(D(len(matching))+24)
    conditioned=tuple(a+(b-a)*lam for a,b in zip(prior,local))
    return prior,conditioned,len(eligible),len(matching)
def money(y):return y[0]-y[1]
def metrics(known,k):
    by=collections.defaultdict(list)
    for x,f,y in known:
        v=f[k] if k>=0 else (ZERO,)*5
        a=(v[0],v[1],money(v),v[2],v[3],v[4]);b=(y[0],y[1],money(y),y[2],y[3],y[4])
        by[(x["Origin"]//DAY,x["Origin"])].append(tuple((p-t)**2 for p,t in zip(a,b)))
    days=collections.defaultdict(list)
    for (d,o),vs in by.items():days[d].append(tuple(mean(v[i] for v in vs) for i in range(6)))
    if not days:return None
    return dict(Origins=len(by),Days=len(days),MSE=dict(zip(("Gross","Friction","Net","Occupancy","FillBrier","Downside"),
        [mean(mean(v[i] for v in vs) for vs in days.values()) for i in range(6)])))
def evaluate(markets,out):
    rows=frozen.load_pool(SOURCE)
    need(len(rows)==22807 and all(x["DecisionAt"]==x["Origin"]+15000 and x["Origin"]%3600000==0 for x in rows),"RELATIVE_PRICE_FROZEN_ROSTER")
    feature=states(markets,{x["Origin"] for x in rows},{x["Symbol"] for x in rows})
    state=lambda x:feature.get((x["Origin"],x["Symbol"],x["Side"]))
    labels={x["Identity"]:target_label(x) for x in rows}
    updates=sorted((x for x in rows if state(x) is not None and labels[x["Identity"]] is not None),
        key=lambda x:(x["AvailableAt"],x["Identity"]))
    hist=collections.defaultdict(lambda:collections.defaultdict(list));j=0;forecasts=[]
    for at,qq in itertools.groupby(sorted(rows,key=lambda x:(x["DecisionAt"],x["Identity"])),key=lambda x:x["DecisionAt"]):
        while j<len(updates) and updates[j]["AvailableAt"]<at:
            z=updates[j];hist[z["Target"]][z["Origin"]].append((state(z),labels[z["Identity"]]));j+=1
        for x in qq:
            s=state(x)
            f=forecast(hist[x["Target"]],x["Origin"],s) if s is not None else None
            forecasts.append((x,f))
    known=[(x,f,labels[x["Identity"]]) for x,f in forecasts if f is not None and labels[x["Identity"]] is not None]
    scopes=[]
    for scope in ("ALL","NEVER_SELECTED","ORIGINALLY_SELECTED"):
        include=lambda x:scope=="ALL" or x["SelectedByAnyOriginalModel"]==(scope=="ORIGINALLY_SELECTED")
        k=[v for v in known if include(v[0])];q=[v for v in forecasts if include(v[0])]
        scopes.append(dict(Scope=scope,Queries=len(q),FeatureSupported=sum(state(x) is not None for x,_ in q),
            Qualified=sum(f is not None for _,f in q),Scored=len(k),Metrics={n:metrics(k,i) for n,i in (("ZERO",-1),("PRIOR",0),("PRICE_STATE",1))}))
    # Cross-instrument pairwise concordance averaged by physical origin, not
    # a claim that individual candidate pairs are independent observations.
    pairs=[]
    for origin,qs in itertools.groupby(known,key=lambda x:x[0]["Origin"]):
        q=list(qs);gross=[[],[]];net=[[],[]]
        for (x,f,y),(z,g,t) in itertools.combinations(q,2):
            if x["Symbol"]==z["Symbol"]:continue
            for k in (0,1):
                for actual,pred,bag in ((y[0]-t[0],f[k][0]-g[k][0],gross[k]),(money(y)-money(t),money(f[k])-money(g[k]),net[k])):
                    if actual:bag.append(D(1) if sign(actual)==sign(pred) else D(".5") if not pred else ZERO)
        if gross[0] and net[0]:pairs.append((origin,len(gross[0]),len(net[0]),*[mean(v) for v in gross+net]))
    selections=[]
    for k,name in ((0,"PRIOR"),(1,"PRICE_STATE")):
        selected=[]
        for at,qs in itertools.groupby(forecasts,key=lambda a:a[0]["DecisionAt"]):
            q=[(x,f[k]) for x,f in qs if f is not None and money(f[k])>0 and f[k][2]>0]
            if q:selected.append(max(q,key=lambda a:(money(a[1])/a[1][2],a[0]["Identity"])))
        scored=[(x,f,labels[x["Identity"]]) for x,f in selected if labels[x["Identity"]] is not None]
        total=lambda i:sum((y[i] for _,_,y in scored),ZERO)
        selections.append(dict(Arm=name,Selected=len(selected),Known=len(scored),Unknown=len(selected)-len(scored),
            Gross=total(0),Friction=total(1),Net=total(0)-total(1),Occupancy=total(2),ModeledExecutions=total(3),
            Downside=total(4),Positive=sum(money(y)>0 for _,_,y in scored),NeverSelectedByOriginal=sum(not x["SelectedByAnyOriginalModel"] for x,_ in selected),
            IdentityRows=[dict(Identity=x["Identity"],Origin=x["Origin"],Symbol=x["Symbol"],Side=x["Side"],
                ExpectedGross=f[0],ExpectedFriction=f[1],ExpectedNet=money(f),ExpectedOccupancy=f[2],
                ExpectedFill=f[3],ExpectedDownside=f[4],MatureLabelKnown=labels[x["Identity"]] is not None) for x,f in selected]))
    coverage=[]
    for symbol in sorted({x["Symbol"] for x in rows}):
        for target in sorted({x["Target"] for x in rows if x["Symbol"]==symbol}):
            q=[(x,f) for x,f in forecasts if x["Symbol"]==symbol and x["Target"]==target]
            coverage.append(dict(Symbol=symbol,Target=target,Queries=len(q),
                Origins=len({x["Origin"] for x,_ in q}),
                FirstOrigin=min(x["Origin"] for x,_ in q),LastOrigin=max(x["Origin"] for x,_ in q),
                FeatureSupported=sum(state(x) is not None for x,_ in q),
                Qualified=sum(f is not None for _,f in q),
                MatureQualified=sum(f is not None and labels[x["Identity"]] is not None for x,f in q)))
    result=dict(Study="RELATIVE_CLOSED_BAR_CAPITAL_INFORMATION_1",SchemaRepair="DECIMAL_OHLC_AND_EXACT_INTEGER_TIMESTAMPS_V1",
        OriginalFailedRun=49227455131,Coverage=coverage,Source=SOURCE,OriginalLabelCommit=frozen.POOL,
        BarSourceSha256="6850a4dc2f41db29430a9e404422a5277100f78b330e6161dab3c057bd6e0616",
        Scopes=scopes,Pairwise=dict(Origins=len(pairs),GrossPairs=sum(v[1] for v in pairs),NetPairs=sum(v[2] for v in pairs),
            OriginMeanConcordance=dict(zip(("GrossPrior","GrossPriceState","NetPrior","NetPriceState"),
                [mean(v[i] for v in pairs) if pairs else None for i in range(3,7)]))),
        Selections=selections,Features="H1_4_RANGE_NORMALIZED_M15_4_SIGN_RELATIVE_TO_PEER_MEDIAN",NoFutureFeatures=True,
        PriceSourceNotClaimedIdenticalToOriginalActionLabelSource=True,IndependentConfirmation=False,
        FundedPortfolioQualified=False,MarginalFundedPortfolioContributionCertified=False,
        OriginalPolicyReplay=0,Orders=0,CloudActivated=False)
    write(out,result)
    print("RELATIVE_PRICE_RESULT",json.dumps({**result,"Selections":[{k:v for k,v in a.items() if k!="IdentityRows"} for a in selections]},default=str),flush=True)
def check():
    bars=[dict(OpenAt=i*3600000,CloseAt=(i+1)*3600000,Open=100,High=102,Low=99,Close=101) for i in range(5)]
    a=index_bars(bars);v=bar_state(a,4*3600000,3600000,4)
    bars[4]["Close"]=99999
    need(bar_state(index_bars(bars),4*3600000,3600000,4)==v and v is not None,"RELATIVE_PRICE_FUTURE_BAR_EXCLUDED")
    need(bar_state(index_bars(bars[:2]+bars[3:]),4*3600000,3600000,4) is None,"RELATIVE_PRICE_GAP_NOT_IMPUTED")
    serialized=[{k:str(x) if k in ("Open","High","Low","Close","OpenAt","CloseAt") else x for k,x in b.items()} for b in bars[:4]]
    need(bar_state(index_bars(serialized),4*3600000,3600000,4)==v,"RELATIVE_PRICE_AUTHENTIC_DECIMAL_STRING_SCHEMA")
    for value in ("NaN","Infinity","-1","bad","1e9999","1e-9999",None,True):
        bad=[dict(b) for b in serialized];bad[0]["Low"]=value
        need(bar_state(index_bars(bad),4*3600000,3600000,4) is None,"RELATIVE_PRICE_INVALID_VALUE_REJECTED")
    bad=[dict(b) for b in serialized];bad[0]["High"]="98"
    need(bar_state(index_bars(bad),4*3600000,3600000,4) is None,"RELATIVE_PRICE_INVALID_GEOMETRY")
    bad=[dict(b) for b in serialized];bad[0]["OpenAt"]="0.5"
    try:index_bars(bad)
    except CaptureContractError:pass
    else:raise AssertionError("RELATIVE_PRICE_INVALID_TIMESTAMP_NOT_REJECTED")
    bad=[dict(b) for b in serialized];bad.append(dict(bad[0],Close="100.5"))
    try:index_bars(bad)
    except CaptureContractError:pass
    else:raise AssertionError("RELATIVE_PRICE_DUPLICATE_NOT_REJECTED")
    frozen.check()
