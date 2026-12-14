"""New causal allocation information experiment; no policy rerun, broker or order.
Frozen original #1153 scoring is used only for the descriptive factor identity.
The separate conserved pooled opportunity roster includes originally rejected actions.
No choice of weighting or parameters on future labels, no portfolio P&L claim.
"""
import argparse, collections, hashlib, json, subprocess
from decimal import Decimal as D, getcontext
from pathlib import Path
getcontext().prec=90
PRED="019e2a196c301d0cd3b2fc95f7aed9230b0dbd26"
POOL="f567b5089f5520a544b436ae8ad0ddead0ab304b"
PREDROOT="evidence/risk-entry-geometry-prequential/"
POOLROOT="evidence/native-pooled-action-capital/"
SOURCES=("CURRENT_EXPOSED","EARLIER_13W_EXPOSED")
DAY=86400000
ZERO=D(0)
def need(x,msg):
    if not x: raise ValueError(msg)
def git(rev,path):
    return subprocess.check_output(["git","show",rev+":"+path])
def parse(raw):
    return json.loads(raw,parse_float=D)
def sha(raw):
    return hashlib.sha256(raw).hexdigest()
def mean(v):
    v=list(v); return sum(v,ZERO)/len(v)
def close(a,b):
    return abs(a-b)<D("1e-70")
def dump(path,obj):
    # Decimal strings preserve source precision rather than binary rounding.
    path.write_text(json.dumps(obj,default=str,sort_keys=True,separators=(",",":"))+"\n")
def moments(rows):
    n=len(rows); r=mean(x[0] for x in rows); y=mean(x[1] for x in rows)
    m=mean(a*b for a,b in rows); cov=mean((a-r)*(b-y) for a,b in rows)
    need(close(m,r*y+cov),"RISK_COVARIANCE_IDENTITY")
    return dict(N=n,MeanReserve=r,MeanNormalized=y,MeanMoney=m,MeanProduct=r*y,Covariance=cov,Total=m*n)
def decomposition():
    manifest={n.removeprefix("./"):h for h,n in (line.split("  ",1) for line in git(PRED,PREDROOT+"SHA256SUMS").decode().splitlines())}
    def read(name):
        raw=git(PRED,PREDROOT+name)
        need(sha(raw)==manifest[name],"RISK_SOURCE_DIGEST")
        return parse(raw)
    pred=read("predictions.json");scoring=read("scoring.json");summary=read("summary.json")
    key=lambda x:(x["Source"],x["Cost"],x["Id"],x["Field"],x["Weighting"])
    index={key(x):x for x in pred}
    need(len(index)==len(pred)==len(scoring)==2192 and len({key(x) for x in scoring})==2192,"RISK_ROSTER")
    groups=collections.defaultdict(list);strata=collections.defaultdict(list)
    for x in scoring:
        p=index[key(x)]
        if x["Weighting"]!="ORIGIN":continue
        need(x["Actual"] is not None and x["Reserve"]>0 and x["LabelMatureAt"]>p["At"] and
             x["FundingStatus"]=="RECONCILED_AT_CLOSE","RISK_ORIGINAL_MONEY")
        group=(x["Source"],x["Cost"],x["Field"])
        row=(D(x["Reserve"]),D(x["Actual"]))
        groups[group].append(row)
        strata[group+(p["Symbol"],p["Side"],p["Horizon"])].append(row)
    expected={(s,c):n for s,c,n in [("CURRENT_EXPOSED",0,196),("CURRENT_EXPOSED",2,194),("EARLIER_13W_EXPOSED",0,81),("EARLIER_13W_EXPOSED",2,77)]}
    results={g:moments(rows) for g,rows in groups.items()}
    detailed=[]
    for g,v in sorted(results.items()):
        need(v["N"]==expected[g[:2]],"RISK_COUNT")
        cells=[(k[3:],moments(rows)) for k,rows in strata.items() if k[:3]==g]
        within=sum((D(x["N"])/v["N"]*x["Covariance"] for _,x in cells),ZERO)
        between=sum((D(x["N"])/v["N"]*(x["MeanReserve"]-v["MeanReserve"])*(x["MeanNormalized"]-v["MeanNormalized"]) for _,x in cells),ZERO)
        need(close(v["Covariance"],within+between),"RISK_TOTAL_COVARIANCE")
        detailed.append(dict(Source=g[0],Cost=g[1],Field=g[2],**v,WithinStrataCovariance=within,BetweenStrataCovariance=between,
            Strata=[dict(Symbol=k[0],Side=k[1],Horizon=k[2],**x) for k,x in cells]))
    differences=[]
    for cost in (0,2):
        for field in ("Gross","Net"):
            c=results[(SOURCES[0],cost,field)];e=results[(SOURCES[1],cost,field)]
            quality=(c["MeanNormalized"]-e["MeanNormalized"])*(c["MeanReserve"]+e["MeanReserve"])/2
            reserve=(c["MeanReserve"]-e["MeanReserve"])*(c["MeanNormalized"]+e["MeanNormalized"])/2
            cov=c["Covariance"]-e["Covariance"];delta=c["MeanMoney"]-e["MeanMoney"]
            need(close(quality+reserve+cov,delta),"RISK_SYMMETRIC_DECOMPOSITION")
            # Symmetric mix vs within-stratum contributions only for common strata;
            # unmatched terms remain explicit, never filled by zero counterfactual.
            cs={k[3:]:moments(v) for k,v in strata.items() if k[:3]==(SOURCES[0],cost,field)}
            es={k[3:]:moments(v) for k,v in strata.items() if k[:3]==(SOURCES[1],cost,field)}
            shared=cs.keys()&es.keys();mix=change=ZERO
            for k in shared:
                a,b=cs[k],es[k];pa=D(a["N"])/c["N"];pb=D(b["N"])/e["N"]
                mix+=(pa-pb)*(a["MeanMoney"]+b["MeanMoney"])/2
                change+=(a["MeanMoney"]-b["MeanMoney"])*(pa+pb)/2
            unmatched=sum((D(cs[k]["N"])/c["N"]*cs[k]["MeanMoney"] for k in cs.keys()-es.keys()),ZERO)-sum((D(es[k]["N"])/e["N"]*es[k]["MeanMoney"] for k in es.keys()-cs.keys()),ZERO)
            need(close(delta,mix+change+unmatched),"RISK_MIX_IDENTITY")
            differences.append(dict(Cost=cost,Field=field,DeltaMeanMoney=delta,Quality=quality,ReserveMean=reserve,
                Covariance=cov,SharedStrata=len(shared),SharedMix=mix,SharedWithinChange=change,UnmatchedContribution=unmatched))
    corrected=next(x["Scores"]["ZERO"]["MSE_R"] for x in summary["Metrics"] if
        x["Source"]==SOURCES[1] and x["Cost"]==2 and x["Field"]=="Net" and x["Weighting"]=="DAY_ORIGIN" and x["MatchedDomain"]=="GLOBAL")
    return dict(OriginalFills=548,Rows=detailed,Differences=differences,CorrectedEarlierS2NetZeroMse=corrected,
        RiskReserveNotRealizedLossOrVolume=True,CausalSizingEffectCertified=False,SourceCommit=PRED)
def load_pool(source):
    root=POOLROOT+source+"/";idx=parse(git(POOL,root+"identities-index.json"));rows=[]
    for shard in idx:
        raw=git(POOL,root+shard["File"]);need(sha(raw)==shard["Sha256"],"POOL_SOURCE_SHA")
        part=parse(raw);need(len(part)==shard["Rows"],"POOL_SHARD_COUNT");rows+=part
    need(len({x["Identity"] for x in rows})==len(rows),"POOL_UNIQUE_IDENTITY")
    return rows
def label(x):
    st=x["Status"];a=x["AvailableAt"]
    if st=="EXACT_SOURCE_EXECUTION_AND_FUNDING_READBACK":
        need(x["ModeledRefusal"] is False and x["ConditionalNet"] is not None and x["ConditionalGross"] is not None and x["ConditionalOccupancy"]>0 and a>x["DecisionAt"],"POOL_EXECUTED_LABEL")
        return (D(x["ConditionalGross"]),D(x["ConditionalNet"]),D(x["ConditionalOccupancy"]),1)
    if st=="CONSERVED_SUPPORTED_REFUSAL":
        need(x["ModeledRefusal"] is True and x["ConditionalNet"] is None and x["ConditionalGross"] is None and x["ConditionalOccupancy"]>0 and a>x["DecisionAt"],"POOL_REFUSAL_LABEL")
        return (ZERO,ZERO,D(x["ConditionalOccupancy"]),0)
    need(a is None and x["ConditionalNet"] is None and x["ConditionalGross"] is None and x["ModeledRefusal"] is None,"POOL_UNKNOWN_NOT_ZERO")
    return None
def forecast(hist,at,origin):
    # Same exact target, previous origins only; cap at last 168 origins,
    # same cap in BOTH arms. Day mass then equal origin mass inside each day.
    mature=[(o,v) for o,v in hist.items() if o<origin]
    mature=sorted(mature)[-168:]
    ds=collections.defaultdict(list);filldays=set();fillorigins=0
    for o,vs in mature:
        d=o//DAY;ds[d].append(tuple(mean(v[i] for v in vs) for i in range(3)))
        if any(v[3] for v in vs):filldays.add(d);fillorigins+=1
    if len(mature)<24 or len(ds)<5 or len(filldays)<5 or fillorigins<24:return None
    dmeans={d:tuple(mean(v[i] for v in vs) for i in range(3)) for d,vs in ds.items()}
    recent=sorted(dmeans)[-5:]
    # Fixed local-time mixture, not optimized from either historical population.
    # Require >= 12 distinct recent origins, >= 12 filled recent origins.
    if sum(len(ds[d]) for d in recent)<12 or sum(any(v[3] for v in vs) for o,vs in mature if o//DAY in recent)<12:return None
    prior=tuple(mean(v[i] for v in dmeans.values()) for i in range(3))
    fast=tuple(mean(dmeans[d][i] for d in recent) for i in range(3))
    adaptive=tuple((a+b)/2 for a,b in zip(prior,fast))
    return prior,adaptive,len(mature),len(ds)
def opportunity(source):
    rows=load_pool(source)
    need(all(x["Origin"]%3600000==0 and x["DecisionAt"]==x["Origin"]+15000 for x in rows),"POOL_PHYSICAL_CLOCK")
    labels={x["Identity"]:label(x) for x in rows}
    updates=sorted((x for x in rows if labels[x["Identity"]] is not None),key=lambda x:(x["AvailableAt"],x["Identity"]))
    hist=collections.defaultdict(lambda:collections.defaultdict(list));j=0;forecasts=[]
    for at,qq in __import__("itertools").groupby(sorted(rows,key=lambda x:(x["DecisionAt"],x["Identity"])),key=lambda x:x["DecisionAt"]):
        while j<len(updates) and updates[j]["AvailableAt"]<at:
            z=updates[j];hist[z["Target"]][z["Origin"]].append(labels[z["Identity"]]);j+=1
        for x in qq:
            f=forecast(hist[x["Target"]],at,x["Origin"])
            forecasts.append((x,f))
    # Future label read only after predictions have been constructed for every query.
    known=[(x,f,labels[x["Identity"]]) for x,f in forecasts if f is not None and labels[x["Identity"]] is not None]
    def weighted(rows,field,arm):
        by=collections.defaultdict(list)
        for x,f,y in rows:
            p=ZERO if arm=="ZERO" else f[0 if arm=="PRIOR" else 1][field]
            by[(x["Origin"]//DAY,x["Origin"])].append(((p-y[field])**2,p-y[field],abs(p-y[field])))
        byday=collections.defaultdict(list)
        for (d,o),vs in by.items():byday[d].append(tuple(mean(v[i] for v in vs) for i in range(3)))
        return dict(MSE=mean(mean(v[0] for v in vs) for vs in byday.values()),
            Bias=mean(mean(v[1] for v in vs) for vs in byday.values()),
            MAE=mean(mean(v[2] for v in vs) for vs in byday.values()),Origins=len(by),Days=len(byday)) if byday else None
    result=[]
    for scope in ("ALL","NEVER_SELECTED_BY_ORIGINAL","ORIGINALLY_SELECTED"):
        filt=lambda x:scope=="ALL" or x["SelectedByAnyOriginalModel"]==(scope=="ORIGINALLY_SELECTED")
        eligible=[(x,f,y) for x,f,y in known if filt(x)]
        qq=[(x,f) for x,f in forecasts if filt(x)]
        result.append(dict(Scope=scope,Queries=len(qq),Qualified=sum(f is not None for _,f in qq),Scored=len(eligible),
            PositiveRealized=sum(y[1]>0 for _,_,y in eligible),
            Metrics={name:{arm:weighted(eligible,i,arm) for arm in ("ZERO","PRIOR","RECENT_MIXTURE")} for i,name in enumerate(("Gross","Net"))}))
    # Rank by expected net per expected occupied margin-hour; exactly one
    # positive prediction per physical decision clock, or WAIT. No label use
    # in ranking, no replacement of missing outcome with the next candidate.
    allocation=[]
    for arm,k in (("PRIOR",0),("RECENT_MIXTURE",1)):
        selected=[]
        for at,qs in __import__("itertools").groupby(forecasts,key=lambda a:a[0]["DecisionAt"]):
            candidates=[(x,f[k]) for x,f in qs if f is not None and f[k][1]>0 and f[k][2]>0]
            if candidates:selected.append(max(candidates,key=lambda v:(v[1][1]/v[1][2],v[0]["Identity"]))[0])
        scored=[labels[x["Identity"]] for x in selected if labels[x["Identity"]] is not None]
        allocation.append(dict(Arm=arm,Selected=len(selected),Known=len(scored),Unknown=len(selected)-len(scored),
            NeverSelectedByOriginal=sum(not x["SelectedByAnyOriginalModel"] for x in selected),
            Positive=sum(y[1]>0 for y in scored),ObservedConditionalGross=sum((y[0] for y in scored),ZERO),
            ObservedConditionalNet=sum((y[1] for y in scored),ZERO),ObservedOccupancy=sum((y[2] for y in scored),ZERO),
            PortfolioCounterfactualCertified=False))
    return dict(Source=source,Rows=len(rows),LabelStates=dict(collections.Counter(x["Status"] for x in rows)),
        Results=result,Allocation=allocation,AllSourcesExposed=True,ForecastsBeforeRequestFromFrozenActionIdentity=True,
        NewCapitalAllocationExecuted=False,NoLabelConditioningOfQueries=True)
def check():
    x=moments([(D(1),D(-1)),(D(3),D(1))]);need(x["MeanMoney"]==1 and x["Covariance"]==1,"FIXTURE_COVARIANCE")
    h={d*DAY+i*3600000:[(D(1),D(1),D(2),1)] for d in range(1,7) for i in range(6)}
    f=forecast(h,10*DAY,10*DAY);need(f is not None and f[0]==f[1]==(D(1),D(1),D(2)),"FIXTURE_FIXED_MIXTURE")
    h[10*DAY]=[(D(100),D(100),D(100),1)]
    need(forecast(h,10*DAY,10*DAY)==f,"FIXTURE_SAME_ORIGIN_EXCLUDED")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--out",type=Path);a=p.parse_args();check()
    if a.out:
        a.out.mkdir(parents=True,exist_ok=False)
        d=decomposition();dump(a.out/"risk-decomposition.json",d)
        o=[opportunity(s) for s in SOURCES]
        dump(a.out/"opportunity-allocation.json",dict(Study="MATURE_RECENCY_ALLOCATION_1",SourceCommit=POOL,
            Sources=o,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,PortfolioQualified=False))
        print("RISK_FACTOR_SUMMARY",json.dumps({k:v for k,v in d.items() if k!="Rows"},default=str))
        print("MATURE_OPPORTUNITY_SUMMARY",json.dumps(o,default=str))
