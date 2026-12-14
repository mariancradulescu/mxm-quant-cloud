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
    source.scope();selfcheck()
HOUR=3600000
OFFSET=15000
FIELDS=("Gross","Net")
WEIGHTINGS=("DAY_ORIGIN","ORIGIN")
MODELS=("GlobalPrior","GlobalGeometry","LocalPrior","LocalGeometry")
def bind_origin(f,admitted):
    # The frozen source cde782b... constructs states from actual H1 CloseAt,
    # indexes by Origin+EurOffset and records the admitted request identity.
    # This is an observed decision-clock cluster, NOT independent information.
    parts=f["Id"].split("/")
    request=f["RequestedAt"]
    symbol=f["Quote"]["Symbol"]
    if len(parts)<3 or parts[-1] not in ("H1","H2") or parts[-2]!=symbol or parts[-3]!=str(request):
        return None,None
    h=int(parts[-1][1:])
    origin=request-OFFSET
    if origin<=0 or origin%HOUR or (request,symbol,h) not in admitted:return None,h
    return origin,h

def funding_label(f,c,e,segment,late,debt):
    # Distinguish the close-time fragment and final reconciled NET. The
    # latter must not enter the bank before the recorded resolution clock.
    if segment is None:return None,None,"SEGMENT_RECEIPT_UNAVAILABLE"
    at_close=D(segment["FragmentNetAtFillEur"])
    final=D(c["NetEur"])
    if debt:return None,None,"FINAL_FUNDING_DEBT"
    known=e.get("FundingReconciled") is True and segment.get("FundingKnownAtFill") is True
    if known and not late and final==at_close:return final,e["At"],"RECONCILED_AT_CLOSE"
    if not known and len(late)==1:
        rr=late[0]
        if rr["OpenAt"]==f["At"] and rr["ClosedAt"]==e["At"] and rr["ResolvedAt"]>e["At"] and abs(final-at_close-D(rr["PostedDelta"]))<=D("1e-22"):
            return final,rr["ResolvedAt"],"RECONCILED_AFTER_CLOSE"
    return None,None,"FINAL_FUNDING_MATURITY_UNSUPPORTED"

def load(work):
    rows=[];labels={};roster=[]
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
        opens={};closes={};fragments={};segments={};late=collections.defaultdict(list)
        for f in book["Fills"]:
            k=source.norm(f["Id"])
            if f["Kind"]=="OPEN_FILL":
                need(k not in opens,"RISK_GEOMETRY_DUPLICATE_OPEN");opens[k]=f
            elif f["Kind"]=="CLOSE_FILL":
                need(k not in closes,"RISK_GEOMETRY_DUPLICATE_CLOSE");closes[k]=f
            else:need(False,"RISK_GEOMETRY_FULL_ROUND_TRIP_SCOPE")
        for c in book["Closed"]:
            k=source.norm(c["PositionId"])
            need(k not in fragments and c["CompletesRoundTrip"],"RISK_GEOMETRY_FRAGMENT_ROSTER")
            fragments[k]=c
        for s in book.get("ExposureSegments",[]):
            rr=s["Receipt"];k=(source.norm(rr["PositionId"]),rr["Through"],D(rr["ClosedUnits"]))
            need(k not in segments,"RISK_GEOMETRY_SEGMENT_DUPLICATE");segments[k]=rr
        for rr in book.get("FundingReconciliationReceipts",[]):
            late[source.norm(rr["Id"])].append(rr)
        debts={source.norm(rr["Id"]) for rr in book.get("FundingDebts",[])}
        need(set(closes)==set(fragments) and set(closes)<=set(opens),"RISK_GEOMETRY_CLOSE_ROSTER")
        admitted={(rr["At"],rr["Symbol"],rr["H"]) for rr in book["Decisions"] if rr["Admitted"]}
        for k,f in sorted(opens.items()):
            # Construct the query from the OPEN_FILL alone, including cases
            # with no eventual closure/NET label. Never use close as a gate.
            symbol=f["Quote"]["Symbol"]
            need(f["RequestedAt"]<f["At"] and f["Side"] in (-1,1),"RISK_GEOMETRY_OPEN_IDENTITY")
            origin,h=bind_origin(f,admitted)
            s=D(f["Side"]);price=D(f["Price"]);risk=s*(price-D(f["Stop"]));reward=s*(D(f["Target"])-price)
            reserve=D(f["ReservedRisk"]);spread=D(f["Quote"]["Ask"])-D(f["Quote"]["Bid"])
            features=[reward/risk,spread/risk,risk/price] if risk>0 and reward>0 and reserve>0 and spread>=0 and price>0 else None
            key=(row["Source"],row["Cost"],k)
            rows.append(dict(Source=row["Source"],Cost=row["Cost"],Id=k,Symbol=symbol,Side=f["Side"],Horizon=h,
                Origin=origin,RequestedAt=f["RequestedAt"],At=f["At"],Day=None if origin is None else origin//DAY,
                Features=features,Reserve=reserve))
            gross=net=gross_at=net_at=None
            fund_status="NO_COMPLETE_CLOSE"
            if k in fragments:
                c=fragments[k];e=closes[k]
                need(f["At"]==c["OpenedAt"] and e["At"]==c["ClosedAt"] and f["At"]<e["At"] and
                    f["Units"]==e["Units"]==c["Units"] and symbol==c["Symbol"],"RISK_GEOMETRY_FILL_BINDING")
                gross_at=e["At"];gross=D(c["GrossEur"])
                net,net_at,fund_status=funding_label(f,c,e,segments.get((k,e["At"],D(c["Units"]))),late[k],k in debts)
            labels[key]={"Gross":(gross/reserve if gross is not None and reserve>0 else None,gross_at),
                "Net":(net/reserve if net is not None and reserve>0 else None,net_at),"FundingStatus":fund_status}
        roster.append(dict(Source=row["Source"],Cost=row["Cost"],OpenFills=len(opens),CompleteCloses=len(fragments),
            NominalDecisionClockGroups=len(admitted),SourceSha256=row["SourceSha256"]))
    return rows,labels,roster

def key(r):return (r["Source"],r["Cost"],r["Id"])
def mean(weights,values):
    return sum((v*w for v,w in zip(values,weights)),D(0))/sum(weights,D(0))
def mass(rows,mode):
    origins=collections.Counter(r["Origin"] for r in rows)
    perday=collections.Counter(o//DAY for o in origins)
    return [D(1)/origins[r["Origin"]]/(perday[r["Origin"]//DAY] if mode=="DAY_ORIGIN" else 1) for r in rows]
def ess(weights):
    return sum(weights,D(0))**2/sum((w*w for w in weights),D(0))
def estimate(history,target,mode):
    # Both estimates consume exactly the same mature training rows and
    # differ only by a predeclared geometry kernel. Never count multiple
    # horizons, sides or assets at one close clock as independent origins.
    origins={r["Origin"] for r,y,m in history};days={o//DAY for o in origins}
    if len(origins)<24 or len(days)<5:return None
    rr=[r for r,y,m in history];ys=[y for r,y,m in history];base=mass(rr,mode)
    scales=[]
    for j in range(3):
        v=[r["Features"][j] for r in rr];m=mean(base,v)
        scales.append(mean(base,[abs(x-m) for x in v]))
    kernel=[]
    for r,w in zip(rr,base):
        distance=sum((abs(a-b)/s for a,b,s in zip(r["Features"],target["Features"],scales) if s>0),D(0))
        kernel.append(w/(1+distance))
    # Equal day mass remains equal for the day-weighted geometry variant.
    if mode=="DAY_ORIGIN":
        totals=collections.defaultdict(lambda:D(0))
        for r,w in zip(rr,kernel):totals[r["Day"]]+=w
        kernel=[w/totals[r["Day"]] for r,w in zip(rr,kernel)]
    def clustered(w):
        totals=collections.defaultdict(lambda:D(0))
        for r,x in zip(rr,w):totals[r["Origin"]]+=x
        return ess(list(totals.values()))
    return dict(Prior=mean(base,ys),Geometry=mean(kernel,ys),Rows=len(rr),Origins=len(origins),Days=len(days),
        PriorOriginWeightESS=clustered(base),GeometryOriginWeightESS=clustered(kernel),
        LatestMature=max(m for r,y,m in history))

def forecast(rows,labels):
    outputs=[]
    for cost in sorted({r["Cost"] for r in rows}):
        rs=sorted((r for r in rows if r["Cost"]==cost),key=lambda r:(r["At"],r["Source"],r["Id"]))
        need(len({key(r) for r in rs})==len(rs),"RISK_GEOMETRY_QUERY_DUPLICATE")
        for field in FIELDS:
            for r in rs:
                # The target label is never read here. Only past labels with
                # explicit maturity are accessed from the earlier bank.
                history=[]
                if r["Origin"] is not None and r["Features"] is not None:
                    for h in rs:
                        if h["At"]>=r["At"] or h["Origin"] is None or h["Origin"]>=r["Origin"] or h["Features"] is None:continue
                        y,m=labels[key(h)][field]
                        if y is not None and m is not None and m<r["At"]:history.append((h,y,m))
                for weighting in WEIGHTINGS:
                    g=estimate(history,r,weighting) if history else None
                    local=estimate([h for h in history if h[0]["Symbol"]==r["Symbol"] and h[0]["Side"]==r["Side"]],r,weighting) if history else None
                    outputs.append(dict(Source=r["Source"],Cost=cost,Field=field,Weighting=weighting,Day=r["Day"],Origin=r["Origin"],
                        RequestedAt=r["RequestedAt"],Id=r["Id"],Symbol=r["Symbol"],Side=r["Side"],Horizon=r["Horizon"],At=r["At"],
                        GlobalPrior=g["Prior"] if g else None,GlobalGeometry=g["Geometry"] if g else None,
                        LocalPrior=local["Prior"] if local else None,LocalGeometry=local["Geometry"] if local else None,
                        GlobalSupport={k:v for k,v in g.items() if k not in ("Prior","Geometry")} if g else None,
                        LocalSupport={k:v for k,v in local.items() if k not in ("Prior","Geometry")} if local else None,
                        Status="ORIGIN_BINDING_UNSUPPORTED" if r["Origin"] is None else "GEOMETRY_UNSUPPORTED" if r["Features"] is None else "GLOBAL_SUPPORT_INSUFFICIENT" if g is None else "PREDICTED"))
    return outputs

def score(rows,labels,outputs):
    lookup={key(r):r for r in rows};scored=[]
    for p in outputs:
        y,m=labels[key(p)][p["Field"]]
        scored.append(dict(**p,Actual=y,LabelMatureAt=m,FundingStatus=labels[key(p)]["FundingStatus"],
            Reserve=lookup[key(p)]["Reserve"]))
    metrics=[]
    for label in sorted({(x["Source"],x["Cost"],x["Field"],x["Weighting"]) for x in scored}):
        rr=[x for x in scored if (x["Source"],x["Cost"],x["Field"],x["Weighting"])==label]
        for domain,models in (("GLOBAL",("GlobalPrior","GlobalGeometry")),("LOCAL",("LocalPrior","LocalGeometry"))):
            available=[x for x in rr if x[models[0]] is not None]
            subset=[x for x in available if x["Actual"] is not None and x["LabelMatureAt"] is not None]
            receipt=dict(Source=label[0],Cost=label[1],Field=label[2],Weighting=label[3],MatchedDomain=domain,
                Queries=len(rr),Predicted=len(available),UnscorablePredictions=len(available)-len(subset),
                Scored=len(subset),Origins=len({x["Origin"] for x in subset}),Days=len({x["Day"] for x in subset}),
                NoCounterfactualCapitalOrPolicyClaim=True)
            if subset:
                w=mass(subset,label[3]);scores={}
                for model in ("ZERO",)+models:
                    pred=[D(0) if model=="ZERO" else x[model] for x in subset];err=[p-x["Actual"] for p,x in zip(pred,subset)]
                    bias=mean(w,err)
                    bins=[]
                    for name,ids in (("NONPOSITIVE",[i for i,p in enumerate(pred) if p<=0]),("POSITIVE",[i for i,p in enumerate(pred) if p>0])):
                        if ids:
                            ww=[w[i] for i in ids]
                            bins.append(dict(Bin=name,Rows=len(ids),PredictedMeanR=mean(ww,[pred[i] for i in ids]),
                                ActualMeanR=mean(ww,[subset[i]["Actual"] for i in ids])))
                    scores[model]=dict(MSE_R=mean(w,[e*e for e in err]),Bias_R=bias,MAE_R=mean(w,[abs(e) for e in err]),
                        ResidualVariance_R=mean(w,[(e-bias)**2 for e in err]),MinError_R=min(err),MaxError_R=max(err),
                        PredictedPositive=sum(p>0 for p in pred),CalibrationByPredictedSign=bins,
                        ObservedOriginalMoneyOnPositivePredictions=sum((x["Actual"]*x["Reserve"] for x,p in zip(subset,pred) if p>0),D(0)))
                delta=[(x[models[1]]-x["Actual"])**2-(x[models[0]]-x["Actual"])**2 for x in subset]
                # Leave-day-out sensitivity is descriptive dependence
                # diagnostics, not a confidence interval or independence proof.
                leave=[]
                for day in sorted({x["Day"] for x in subset}):
                    ix=[i for i,x in enumerate(subset) if x["Day"]!=day]
                    if ix:leave.append(mean([w[i] for i in ix],[delta[i] for i in ix]))
                receipt.update(Scores=scores,GeometryMinusMatchedPriorMSE=mean(w,delta),
                    LeaveOneDayOutDeltaRange=[min(leave),max(leave)] if leave else None,ConfidenceIntervalCertified=False)
            metrics.append(receipt)
    return scored,metrics

def selfcheck():
    # An unobserved target label cannot influence a forecast. Later
    # availability of a past label is not equivalent to close time.
    rows=[];labels={}
    for i in range(26):
        o=(i+1)*DAY
        r=dict(Source="FIXTURE",Cost=0,Id=str(i),Symbol="X",Side=1,Horizon=1,Origin=o,RequestedAt=o+OFFSET,
            Day=o//DAY,At=o+OFFSET+1,Features=[D(1+i%3),D(".1"),D(".01")],Reserve=D(2))
        rows.append(r);labels[key(r)]={"Gross":(D(i%3),r["At"]+1),"Net":(D(i%3),r["At"]+1),"FundingStatus":"FIXTURE"}
    target=rows[-1];a=forecast(rows,labels)
    labels[key(target)]["Net"]=(None,None)
    need(a==forecast(rows,labels),"RISK_GEOMETRY_TARGET_LABEL_INDEPENDENCE")
    p=[x for x in a if x["Id"]==target["Id"] and x["Field"]=="Net"]
    need(len(p)==2 and all(x["GlobalPrior"] is not None and x["LocalPrior"]==x["GlobalPrior"] for x in p),"RISK_GEOMETRY_MATCHED_LOCAL_GLOBAL")
    labels[key(rows[0])]["Net"]=(D(999),target["At"]+1)
    b=forecast(rows,labels)
    need(all(x["GlobalSupport"]["LatestMature"]<target["At"] for x in b if x["Id"]==target["Id"] and x["Field"]=="Net"),"RISK_GEOMETRY_DELAYED_LABEL")
    ff={"At":10};cc={"NetEur":D(4)};ee={"At":20,"FundingReconciled":False}
    seg={"FragmentNetAtFillEur":D(3),"FundingKnownAtFill":False}
    need(funding_label(ff,cc,ee,seg,[{"OpenAt":10,"ClosedAt":20,"ResolvedAt":30,"PostedDelta":D(1)}],False)==(D(4),30,"RECONCILED_AFTER_CLOSE"),"RISK_GEOMETRY_LATE_FUNDING_CLOCK")

def evaluate(work,out):
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"RISK_GEOMETRY_OFFLINE")
    check();rows,labels,roster=load(work)
    outputs=forecast(rows,labels)
    scored,metrics=score(rows,labels,outputs)
    out.mkdir(parents=True,exist_ok=True)
    write(out/"summary.json",dict(Study="RISK_ENTRY_GEOMETRY_PREQUENTIAL_1",Rows=len(rows),Roster=roster,
        UnsupportedGeometry=sum(r["Features"] is None for r in rows),UnsupportedOrigin=sum(r["Origin"] is None for r in rows),
        KnownNetLabels=sum(v["Net"][0] is not None for v in labels.values()),
        FundingStatus=dict(collections.Counter(v["FundingStatus"] for v in labels.values())),
        Queries=len(outputs),Predictions=sum(x["Status"]=="PREDICTED" for x in outputs),Metrics=metrics,
        OriginBinding="FROZEN_H1_CLOSE_PLUS_15000MS_AND_ADMITTED_REQUEST_ID; SAME_CLOCK_CLUSTER_NOT_INDEPENDENCE",
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,NewPortfolioExecuted=False,
        AllSourcesPreviouslyExposed=True,ForecastsAreAtFillOnly=True,GeneralizationCertified=False))
    write(out/"predictions.json",outputs)
    # No raw prices, contract values or feature vectors are exported.
    write(out/"scoring.json",[dict(Source=x["Source"],Cost=x["Cost"],Id=x["Id"],Field=x["Field"],Weighting=x["Weighting"],
        Actual=x["Actual"],LabelMatureAt=x["LabelMatureAt"],FundingStatus=x["FundingStatus"],Reserve=x["Reserve"]) for x in scored])
    print("RISK_GEOMETRY_PREQUENTIAL",len(rows),len(outputs),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    with localcontext() as c:
        c.prec=80
        if v.stage=="check":check()
        elif v.stage=="prepare":check();source.prepare(v.work)
        else:evaluate(v.work,v.out)
