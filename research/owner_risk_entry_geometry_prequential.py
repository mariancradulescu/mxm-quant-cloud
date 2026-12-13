"""Predeclared causal prediction on the recovered RISK executed-fill estate.
Not a portfolio counterfactual: missing unexecuted labels remain missing.
All monetary labels are normalized by the original positive as-of fill reserve.
"""
import argparse,collections,hashlib,json,os,zipfile
from decimal import Decimal as D,localcontext
from pathlib import Path
from . import owner_economic_estate_attribution as source
from .bounded_evidence_custody import validate_zip
from .bounded_exact_json import write
from .decode import need
from .verified_research_cache import sha
DAY=86400000
REG=Path("ops/risk-entry-geometry-prequential-20261213.json")
def check():
    from .merge_eur_scenarios import read
    p=read(REG)
    need(p["MinimumMatureOrigins"]==24 and p["MinimumMatureDays"]==5 and p["NoPortfolioClaim"] and
        p["OriginalPoliciesReplayed"]==p["Orders"]==0 and not p["CloudActivated"],"RISK_GEOMETRY_SCOPE")
    source.scope()
def load(work):
    rows=[];missing=[]
    for row in source.scope()["Reports"]:
        path=work/(row["Source"]+"-S"+str(row["Cost"])+".zip")
        need(sha(path)==row["RawArchiveSha256"],"RISK_GEOMETRY_ARCHIVE_HASH")
        with zipfile.ZipFile(path) as z:
            names=validate_zip(z);need("summary.json" in names,"RISK_GEOMETRY_SUMMARY")
            meta=json.loads(z.read("summary.json"),parse_float=D)
            need(meta["Study"]=="OWNER_V3_MATURE_STOP_SUPPORT_COMMON_BOOK_1" and meta["Source"]==row["Source"] and meta["Cost"]==row["Cost"],"RISK_GEOMETRY_DOMAIN")
            raw=z.read(meta["Books"]["Policies"][0]["DetailsFile"])
            need(hashlib.sha256(raw).hexdigest()==row["Comparison"]["New"]["BookSha256"],"RISK_GEOMETRY_BOOK_HASH")
            book=json.loads(raw,parse_float=D)
        opens={};closes={}
        for f in book["Fills"]:
            k=source.norm(f["Id"])
            if f["Kind"]=="OPEN_FILL":
                need(k not in opens,"RISK_GEOMETRY_DUPLICATE_OPEN");opens[k]=f
            elif f["Kind"]=="CLOSE_FILL":
                need(k not in closes,"RISK_GEOMETRY_DUPLICATE_CLOSE");closes[k]=f
        for c in book["Closed"]:
            k=source.norm(c["PositionId"]);f=opens[k];e=closes[k]
            need(c["CompletesRoundTrip"] and f["At"]==c["OpenedAt"] and e["At"]==c["ClosedAt"] and
                f["At"]<e["At"] and f["RequestedAt"]<f["At"] and f["Side"] in (-1,1) and f["Units"]==c["Units"] and
                f["Quote"]["Symbol"]==c["Symbol"],"RISK_GEOMETRY_FILL_BINDING")
            # Entry geometry observed at fill. Do not use exit time, close reason or P&L as features.
            s=D(f["Side"]);price=D(f["Price"]);risk=s*(price-D(f["Stop"]));reward=s*(D(f["Target"])-price)
            reserve=D(f["ReservedRisk"]);spread=D(f["Quote"]["Ask"])-D(f["Quote"]["Bid"])
            if risk<=0 or reward<=0 or reserve<=0 or spread<0:
                missing.append(dict(Source=row["Source"],Cost=row["Cost"],Reason="UNSUPPORTED_ENTRY_GEOMETRY"));continue
            # A NET label matures at close only when original funding is already reconciled.
            net=D(c["NetEur"]) if e.get("FundingReconciled") is True else None
            rows.append(dict(Source=row["Source"],Cost=row["Cost"],Id=k,Symbol=c["Symbol"],Side=f["Side"],
                Origin=f["RequestedAt"],At=f["At"],Mature=e["At"],Day=f["RequestedAt"]//DAY,
                Features=[reward/risk,spread/risk,risk/price],Reserve=reserve,
                Gross=D(c["GrossEur"])/reserve,Net=None if net is None else net/reserve))
    return rows,missing
def mean(rows,values):
    return sum((v*w for v,w in zip(values,rows)),D(0))/sum(rows,D(0))
def estimate(history,target,field,context):
    byday=collections.defaultdict(list)
    for r in history:byday[r["Day"]].append(r)
    if len({r["Origin"] for r in history})<24 or len(byday)<5:return None
    # Matched physical origins and equal day mass for all alternatives.
    if context=="local":
        history=[r for r in history if r["Symbol"]==target["Symbol"] and r["Side"]==target["Side"]]
        byday=collections.defaultdict(list)
        for r in history:byday[r["Day"]].append(r)
        if len({r["Origin"] for r in history})<24 or len(byday)<5:return None
    scales=[]
    for j in range(3):
        m=sum((r["Features"][j] for r in history),D(0))/D(len(history))
        scales.append(sum((abs(r["Features"][j]-m) for r in history),D(0))/D(len(history)))
    weights=[];values=[]
    for day,rs in sorted(byday.items()):
        origins=collections.Counter(r["Origin"] for r in rs);mass=[]
        for r in rs:
            weight=D(1)/origins[r["Origin"]]
            if context=="geometry":
                distance=sum((abs(a-b)/s for a,b,s in zip(r["Features"],target["Features"],scales) if s>0),D(0))
                weight/=1+distance
            mass.append(weight)
        total=sum(mass,D(0))
        weights.extend(w/total for w in mass);values.extend(r[field] for r in rs)
    return mean(weights,values)
def evaluate(work,out):
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"RISK_GEOMETRY_OFFLINE")
    check();rows,missing=load(work)
    outputs=[]
    for cost in (0,2):
        rs=sorted((r for r in rows if r["Cost"]==cost),key=lambda r:(r["At"],r["Id"],r["Source"]))
        # Cost variants never train one another; no chronological transfer without matured timestamps.
        keys=[(r["Symbol"],r["Side"],r["Origin"],r["At"]) for r in rs]
        need(len(keys)==len(set(keys)),"RISK_GEOMETRY_PHYSICAL_DUPLICATE")
        for field in ("Gross","Net"):
            for r in rs:
                if r[field] is None:continue
                history=[h for h in rs if h[field] is not None and h["Mature"]<r["At"] and h["Origin"]<r["Origin"]]
                if not history:continue
                need(max(h["Mature"] for h in history)<r["At"],"RISK_GEOMETRY_MATURITY")
                prior=estimate(history,r,field,"prior")
                if prior is None:continue
                geom=estimate(history,r,field,"geometry")
                local=estimate(history,r,field,"local")
                need(geom is not None,"RISK_GEOMETRY_MATCHED_SUPPORT")
                outputs.append(dict(Source=r["Source"],Cost=cost,Field=field,Day=r["Day"],Origin=r["Origin"],
                    Id=r["Id"],Actual=r[field],Reserve=r["Reserve"],Prior=prior,Geometry=geom,Local=local,
                    MatureOrigins=len({h["Origin"] for h in history}),MatureDays=len({h["Day"] for h in history}),
                    LatestMature=max(h["Mature"] for h in history),At=r["At"]))
    metrics=[]
    for label in sorted({(x["Source"],x["Cost"],x["Field"]) for x in outputs}):
        rr=[x for x in outputs if (x["Source"],x["Cost"],x["Field"])==label]
        for pair,subset in (("MATCHED_GLOBAL_GEOMETRY",rr),("MATCHED_LOCAL",[x for x in rr if x["Local"] is not None])):
            if not subset:continue
            days=collections.Counter(x["Day"] for x in subset);weights=[D(1)/days[x["Day"]] for x in subset]
            scores={}
            for model in ("ZERO","Prior","Geometry")+(("Local",) if pair=="MATCHED_LOCAL" else ()):
                preds=[D(0) if model=="ZERO" else x[model] for x in subset]
                mse=mean(weights,[(p-x["Actual"])**2 for p,x in zip(preds,subset)])
                actual_selected=sum((x["Actual"]*x["Reserve"] for x,p in zip(subset,preds) if p>0),D(0))
                scores[model]=dict(MSE_R=mse,PredictedPositive=sum(p>0 for p in preds),ObservedOriginalMoneyOnPositivePredictions=actual_selected)
            metrics.append(dict(Source=label[0],Cost=label[1],Field=label[2],MatchedDomain=pair,Rows=len(subset),Days=len(days),
                Scores=scores,NoCounterfactualCapitalOrPolicyClaim=True))
    out.mkdir(parents=True,exist_ok=True)
    write(out/"summary.json",dict(Study="RISK_ENTRY_GEOMETRY_PREQUENTIAL_1",Rows=len(rows),UnsupportedGeometry=len(missing),
        KnownNetLabels=sum(r["Net"] is not None for r in rows),Evaluations=len(outputs),Metrics=metrics,
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,NewPortfolioExecuted=False,
        AllSourcesPreviouslyExposed=True,ForecastsAreAtFillOnly=True,GeneralizationCertified=False))
    write(out/"predictions.json",outputs)
    print("RISK_GEOMETRY_PREQUENTIAL",len(rows),len(outputs),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    with localcontext() as c:
        c.prec=80
        if v.stage=="check":check()
        elif v.stage=="prepare":check();source.prepare(v.work)
        else:evaluate(v.work,v.out)
