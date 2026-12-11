"""Exact matched score/physical identity economic attribution; no new policy replay."""
import argparse, collections, subprocess
from decimal import Decimal as D, localcontext
from pathlib import Path
from . import owner_native_context_pool_capital as context
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
DAY=86400000
MODES=("GEOMETRY_FLAT_UTILITY_RISK","GEOMETRY_KERNEL_UTILITY_RISK")
OUT=Path("evidence/geometry-economic-attribution")
ROOT=Path("evidence/native-pooled-action-capital")
TOL=D("0.000000000001")
def shards(root,prefix):
    seen=set()
    for x in read(root/(prefix+"-index.json")):
        f=root/x["File"]
        need(f.parent==root and f.name not in seen and sha(f)==x["Sha256"],"ATTR_SHARD")
        seen.add(f.name);rows=read(f);need(len(rows)==x["Rows"],"ATTR_ROWS")
        yield from rows
def category(e):
    if e["LowerIntention"]>0:return "POSITIVE_LOWER"
    if e["IntentionNet"]>0:return "POSITIVE_INTENTION_UNCERTAINTY"
    if e["ConditionalNet"]<=0:return "NONPOSITIVE_NET_POSITIVE_GROSS" if e["Gross"]>0 else "NONPOSITIVE_NET_NONPOSITIVE_GROSS"
    return "OTHER"
def mean(values):return sum(values,D(0))/len(values) if values else None
def aggregate(rows):
    estimates=[x["estimate"] for x in rows]
    fills=[x for x in rows if x["Actual"] is not None]
    known=[x for x in rows if x["Actual"] is not None or x["SupportedRefusal"] is True]
    def outcome(x):return x["Actual"] if x["Actual"] is not None else D(0)
    cat=collections.Counter(category(x["estimate"]) for x in rows)
    by={}
    for k in sorted(cat):
        rr=[x for x in known if category(x["estimate"])==k]
        by[k]=dict(Known=len(rr),ActualPositiveNet=sum(outcome(x)>0 for x in rr),ActualMeanIntentionNet=mean([outcome(x) for x in rr]))
    return dict(Scores=len(rows),PredictedComponents={k:mean([e[k] for e in estimates]) for k in (
        "Gross","Spread","Slippage","Conversion","Commission","SignedFunding","ConditionalNet","FillProbability","IntentionNet","IntentionDayStandardError","LowerIntention","OccupiedMarginEurHours")},
        DecisionPartition=dict(cat),KnownExecutions=len(fills),KnownRefusals=len(known)-len(fills),Unknown=len(rows)-len(known),
        ActualConditionalGross=mean([x["ActualGross"] for x in fills]),ActualConditionalNet=mean([x["Actual"] for x in fills]),
        ActualAggregateDebit=mean([x["ActualGross"]-x["Actual"] for x in fills]),ActualMeanIntentionNet=mean([outcome(x) for x in known]),
        ConditionalGrossMSE=mean([(x["estimate"]["Gross"]-x["ActualGross"])**2 for x in fills]),
        ConditionalNetMSE=mean([(x["estimate"]["ConditionalNet"]-x["Actual"])**2 for x in fills]),
        IntentionMSE=mean([(x["estimate"]["IntentionNet"]-outcome(x))**2 for x in known]),
        FillBrier=mean([(x["estimate"]["FillProbability"]-int(x["Actual"] is not None))**2 for x in known]),
        ByDecisionPartition=by,IsolatedNotPortfolio=True)
def score_check(row,identity):
    e=row["estimate"]
    need(row["Symbol"]==identity["Symbol"] and row["Side"]==identity["Side"] and row["DecisionAt"]==identity["DecisionAt"]==e["At"] and
        row["Actual"]==identity["ConditionalNet"] and row["ActualGross"]==identity["ConditionalGross"] and
        row["ActualAvailableAt"]==identity["AvailableAt"] and row["SupportedRefusal"]==identity["ModeledRefusal"] and
        e["LatestAvailableAt"]<row["DecisionAt"]//DAY*DAY and 0<=e["FillProbability"]<=1 and e["IntentionDayStandardError"]>=0 and
        abs(e["Gross"]-e["Spread"]-e["Slippage"]-e["Conversion"]-e["Commission"]+e["SignedFunding"]-e["ConditionalNet"])<=TOL and
        abs(e["FillProbability"]*e["ConditionalNet"]-e["IntentionNet"])<=TOL and
        abs(e["IntentionNet"]-e["IntentionDayStandardError"]-e["LowerIntention"])<=TOL,"ATTR_SCORE_IDENTITY")
def run(work):
    p=context.check();work.mkdir(parents=True,exist_ok=False);source=context.geometry_receipt(work,p);OUT.mkdir(parents=True,exist_ok=False)
    reports=[]
    for label,expected in zip(p["Sources"],p["Identities"]):
        identities={}
        for x in shards(ROOT/label,"identities"):
            need(x["Identity"] not in identities,"ATTR_PHYSICAL_DUPLICATE");identities[x["Identity"]]=x
        need(len(identities)==expected,"ATTR_PHYSICAL_ROSTER")
        modes={m:{} for m in MODES}
        for row in shards(source/label,"scores"):
            mode=row["Mode"];identity=row["Identity"]
            need(mode in modes and identity in identities and identity not in modes[mode],"ATTR_SCORE_DUPLICATE")
            score_check(row,identities[identity]);modes[mode][identity]=row
        need(modes[MODES[0]].keys()==modes[MODES[1]].keys(),"ATTR_MATCHED_SUPPORT")
        matched=set(modes[MODES[0]]);by=collections.defaultdict(list)
        for identity in identities.values():by[identity["Symbol"]].append(identity)
        support=[dict(Symbol=s,Physical=len(v),Supported=sum(x["Identity"] in matched for x in v),
            Unsupported=sum(x["Identity"] not in matched for x in v),KnownExecutions=sum(x["ConditionalNet"] is not None for x in v),
            KnownRefusals=sum(x["ModeledRefusal"] is True for x in v),Unknown=sum(x["ConditionalNet"] is None and x["ModeledRefusal"] is not True for x in v),
            UnsupportedPositiveNet=sum(x["Identity"] not in matched and x["ConditionalNet"] is not None and x["ConditionalNet"]>0 for x in v)) for s,v in sorted(by.items())]
        details=[]
        for mode,bank in modes.items():
            groups=collections.defaultdict(list)
            for x in bank.values():
                groups[(x["Symbol"],None,None)].append(x)
                groups[(x["Symbol"],x["H"],x["Side"])].append(x)
            for (symbol,h,side),rr in groups.items():details.append(dict(Mode=mode,Symbol=symbol,H=h,Side=side,**aggregate(rr)))
        report=dict(Source=label,Physical=len(identities),MatchedPerMode=len(matched),Support=support,Groups=details,
            PositiveLowerSymbols={mode:sorted({r["Symbol"] for r in bank.values() if r["estimate"]["LowerIntention"]>0}) for mode,bank in modes.items()},
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,NotCausalAttributionOfMissingOpportunities=True)
        write(OUT/(label+".json"),report);reports.append({k:report[k] for k in ("Source","Physical","MatchedPerMode","PositiveLowerSymbols","Support")})
    need(sum(x["MatchedPerMode"] for x in reports)==31373,"ATTR_MATCHED_TOTAL")
    write(OUT/"summary.json",dict(Study="OWNER_GEOMETRY_ECONOMIC_ATTRIBUTION_1",Artifact=p["GeometryArtifact"],Sources=reports,
        Physical=39010,MatchedPerMode=31373,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    subprocess.run(["sha256sum","summary.json",*[x["Source"]+".json" for x in reports]],cwd=OUT,stdout=(OUT/"SHA256SUMS").open("w"),check=True)
    print("GEOMETRY_ATTRIBUTION_MATCHED",sum(x["MatchedPerMode"] for x in reports),flush=True)
def check():
    context.check()
    need(category(dict(LowerIntention=D(0),IntentionNet=D(1),ConditionalNet=D(2),Gross=D(3)))=="POSITIVE_INTENTION_UNCERTAINTY" and
        category(dict(LowerIntention=D(-2),IntentionNet=D(-1),ConditionalNet=D(-2),Gross=D(1)))=="NONPOSITIVE_NET_POSITIVE_GROSS","ATTR_CATEGORY_ORACLE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","run"]);a.add_argument("--work",type=Path);v=a.parse_args()
    with localcontext() as c:
        c.prec=50;check()
        if v.stage=="run":run(v.work)
