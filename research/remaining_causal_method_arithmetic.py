"""Arithmetic and causal-choice readback from publishable scalar operands.
This is executive verification, not independent auditor confirmation or certification
of protected source authority, feature affinities, or historical broker money.
"""
import argparse,hashlib
from collections import defaultdict,Counter
from decimal import Decimal,localcontext
from pathlib import Path
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
TOL=Decimal("1e-18")
SELECTABLE={"UNCONDITIONAL_PRIOR","GEOMETRY","CONTEXT_Local","CONTEXT_Relational"}
KEY=("Policy","Cost","Symbol","Horizon","Method")
def mean(a):
    a=list(a);need(bool(a),"READBACK_EMPTY_MEAN")
    return sum(a,Decimal(0))/len(a)
def groups(rows,key):
    result=defaultdict(list)
    for r in rows:result[key(r)].append(r)
    return result
def same(a,b):
    if isinstance(a,(Decimal,int)) and not isinstance(a,bool) and isinstance(b,(Decimal,int)) and not isinstance(b,bool):
        need(abs(a-b)<=TOL*max(Decimal(1),abs(a),abs(b)),"READBACK_ARITHMETIC")
    else:need(a==b,"READBACK_VALUE")
def shards(root,prefix):
    index=read(root/(prefix+"-index.json"));rows=[]
    for part in index:
        path=root/part["File"];need(path.parent==root and path.name==part["File"],"READBACK_SHARD_PATH")
        need(hashlib.sha256(path.read_bytes()).hexdigest()==part["Sha256"],"READBACK_SHARD_HASH")
        batch=read(path);need(len(batch)==part["Rows"],"READBACK_SHARD_ROWS");rows.extend(batch)
    return rows
def metrics(rows):
    loss=lambda r:(r["MeanAdvantage"]-r["ActualAdvantage"])**2
    benefit=lambda r:r["ActualAdvantage"] if r["MeanAdvantage"]>0 else Decimal(0)
    def grouped(key,value):return mean(mean(value(r) for r in g) for g in groups(rows,key).values())
    def day(value):return mean(mean(mean(value(r) for r in o) for o in groups(d,lambda r:r["Origin"]).values())
        for d in groups(rows,lambda r:r["Origin"]//86400000).values())
    return dict(Rows=len(rows),PositionEpisodes=len({r["Position"] for r in rows}),
        Origins=len({r["Origin"] for r in rows}),Days=len({r["Origin"]//86400000 for r in rows}),
        RowMse=mean(loss(r) for r in rows),EpisodeMse=grouped(lambda r:r["Position"],loss),
        OriginMse=grouped(lambda r:r["Origin"],loss),DayMse=day(loss),
        RowConditionalBenefit=mean(benefit(r) for r in rows),EpisodeConditionalBenefit=grouped(lambda r:r["Position"],benefit),
        OriginConditionalBenefit=grouped(lambda r:r["Origin"],benefit),DayConditionalBenefit=day(benefit),
        NotPortfolioProfit=True,StatisticalIndependenceCertified=False)
def compare_metrics(rows,expected):
    actual=metrics(rows);need(set(actual)==set(expected),"READBACK_METRICS_FIELDS")
    for k,v in actual.items():same(v,expected[k])
def verify(root):
    root=root.resolve();summary=read(root/"summary.json");rows=shards(root,"forecasts")
    need(summary["Study"]=="OWNER_REMAINING_CAUSAL_METHOD_HISTORY_VALUE_2" and summary["Completed"] and
        not summary["CommonCapitalOpportunityPriced"] and not summary["PortfolioProfitMeasured"] and not summary["IndependentConfirmation"],
        "READBACK_SCOPE")
    need(len({(r["Policy"],r["Cost"],r["Identity"],r["Method"]) for r in rows})==len(rows),"READBACK_FORECAST_DUPLICATE")
    for r in rows:
        need(r["LatestAvailableAt"]<r["At"]<r["AvailableAt"] and r["SupportOrigins"]>=24 and r["SupportDays"]>=5,
            "READBACK_DECLARED_FORECAST_MATURITY")
        same(r["MeanHoldNet"]-r["MeanCloseNet"],r["MeanAdvantage"])
        need(0<=r["ProbabilityPositiveAdvantage"]<=1 and r["AdvantageQ10"]<=r["AdvantageQ50"]<=r["AdvantageQ90"],
            "READBACK_DISTRIBUTION_ORDER")
    cohorts=groups(rows,lambda r:tuple(r[k] for k in KEY))
    need(len(cohorts)==len(summary["Results"]),"READBACK_COHORT_ROSTER")
    for result in summary["Results"]:compare_metrics(cohorts[tuple(result[k] for k in KEY)],result["Metrics"])
    for result in read(root/"day-blocks.json"):
        a=[r for r in cohorts[tuple(result[k] for k in KEY)] if r["Origin"]//86400000==result["Day"]]
        compare_metrics(a,result["Metrics"])
    paired=0
    for result in summary["PairedComparisons"]:
        key=tuple(result[k] for k in KEY);baseline=cohorts[key[:-1]+("OLD_PRIOR_Relational",)]
        by_id={r["Identity"]:r for r in baseline};candidate=[r for r in cohorts[key] if r["Identity"] in by_id]
        same(len(candidate),result["MatchedRows"]);compare_metrics(candidate,result["Candidate"])
        compare_metrics([by_id[r["Identity"]] for r in candidate],result["FrozenPrior"]);paired+=1
    choices=0;learned=0;history_rows=0;choice_methods=Counter()
    for i,book in enumerate(summary["Books"]):
        history=shards(root,"method-history-"+str(i));history_rows+=len(history)
        need(len({(r["Identity"],r["Method"]) for r in history})==len(history),"READBACK_HISTORY_DEDUP")
        for r in history:
            need(r["LatestTrainingAvailableAt"]<r["At"]<r["AvailableAt"] and r["SupportOrigins"]>=24 and r["SupportDays"]>=5,
                "READBACK_HISTORICAL_DECLARED_MATURITY")
        current=[r for r in rows if r["Policy"]==book["Policy"] and r["Cost"]==book["Cost"]]
        for physical in groups(current,lambda r:r["Identity"]).values():
            selected=[r for r in physical if r["Chosen"]]
            available={r["Method"]:r for r in physical if r["Method"] in SELECTABLE}
            if not available:need(not selected,"READBACK_NO_CURRENT_SUPPORT");continue
            need(len(selected)==1,"READBACK_ONE_CHOICE");r=selected[0];choice=r["Choice"];methods=sorted(available)
            eligible=[p for p in history if p["SourceIdentity"]==r["Source"] and p["Key"]==r["Key"] and
                p["Origin"]<r["Origin"] and p["At"]<p["AvailableAt"]<r["At"] and p["Method"] in available]
            common=[g for g in groups(eligible,lambda p:(p["Identity"],p["At"])).values()
                if len(g)==len(methods) and len({p["Method"] for p in g})==len(methods)]
            past=[p for g in common for p in g];origins=len({g[0]["Origin"] for g in common})
            days=len({g[0]["Origin"]//86400000 for g in common})
            same(origins,choice["Origins"]);same(days,choice["Days"])
            same(max((p["AvailableAt"] for p in past),default=None),choice["LatestAvailableAt"])
            if origins<24 or days<5:
                expected="UNCONDITIONAL_PRIOR" if "UNCONDITIONAL_PRIOR" in available else methods[0]
                same("DECLARED_RESEARCH_FALLBACK_INSUFFICIENT_PAIRED_METHOD_HISTORY",choice["Reason"])
                need(not choice["PastRealizedBenefit"],"READBACK_FALLBACK_HAS_NO_FIT")
            else:
                values={}
                for method in methods:
                    support=[p for p in past if p["Method"]==method]
                    values[method]=mean(mean(mean(p["ActualAdvantage"] if p["PredictedAdvantage"]>0 else Decimal(0) for p in o)
                        for o in groups(d,lambda p:p["Origin"]).values()) for d in groups(support,lambda p:p["Origin"]//86400000).values())
                need(set(values)==set(choice["PastRealizedBenefit"]),"READBACK_PAIRED_METHODS")
                for name,value in values.items():same(value,choice["PastRealizedBenefit"][name])
                expected=sorted(values,key=lambda name:(-values[name],name))[0]
                same("MATURE_PAIRED_MONETARY_BENEFIT",choice["Reason"]);learned+=1
            same(expected,choice["Method"]);same(choice["Reason"],r["ChoiceReason"])
            for name in ("MeanCloseNet","MeanHoldNet","MeanAdvantage","ProbabilityPositiveAdvantage","AdvantageQ10","AdvantageQ50","AdvantageQ90"):
                same(r[name],available[expected][name])
            choice_methods[expected]+=1;choices+=1
    need(Counter(r["ChoiceReason"] for r in rows if r["Chosen"])==summary["ChoiceReasons"],"READBACK_CHOICE_ROSTER")
    receipt=dict(Study=summary["Study"],Schema="MXM_REMAINING_CAUSAL_METHOD_ARITHMETIC_READBACK_V1",ForecastRows=len(rows),
        HistoricalMethodForecastRows=history_rows,Cohorts=len(cohorts),PairedComparisons=paired,Choices=choices,MatureLearnedChoices=learned,
        ChoiceMethods=dict(choice_methods),MetricsRecalculated=True,CausalChoiceRecalculated=True,
        PublishedOperandsAreProtectedSourceCertification=False,FeatureKernelWeightsIndependentlyCertified=False,
        HistoricalBrokerAuthorityCertified=False,PortfolioProfitCertified=False,IndependentAuditorConfirmation=False,
        SummarySha256=hashlib.sha256((root/"summary.json").read_bytes()).hexdigest())
    write(root/"arithmetic-readback.json",receipt);return receipt
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("root",type=Path);v=a.parse_args()
    with localcontext() as c:c.prec=50;verify(v.root)
