"""Action-conditioned monetary source comparison on the original conserved observer labels.
Reuse the original corrected forecasts; only issue the new research alternative.
No funded portfolio, contemporaneous cost reconstruction, source requests or policy replay.
"""
import argparse,collections,os,subprocess
from decimal import Decimal as D, localcontext
from pathlib import Path
from . import owner_economic_origin_maturity as origin
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/action-conditional-monetary-selection-20261215.json")
OUT=Path("evidence/action-conditional-monetary-selection")
STUDY="OWNER_ACTION_CONDITIONAL_MONETARY_SELECTION_1"
def check():
    p=read(REG);old=origin.check()
    need(p["Study"]==STUDY and p["SourceStudy"]==origin.STUDY and
        p["SourceRun"]==49533198052 and p["SourceArtifact"]==16877286556 and
        p["SourceArtifactSHA256"]=="e5f49a007293ca1fc1862f0bc614f155fcb056260ab952f6cec121ee2d1ca3e3" and
        p["SourceEvidenceCommit"]=="d94af31c709aa81e75b011f4cfa86575bc53211a" and
        p["OriginalObserverRun"]==old["OriginalObserverRun"] and p["OriginalLabels"]==old["OriginalLabels"] and
        p["Matched"]==[9876,9430,8822] and p["PriorNegativeRun"]==47116359499 and
        p["Objective"]=="ACTION_CONDITIONAL_REGRET" and p["Gate"]=="HISTORICAL_NORMALIZED_GROSS_AND_NET_LOWER_POSITIVE_BEFORE_CURRENT_REPRICE" and
        p["Orders"]==p["OriginalPoliciesReplayed"]==p["NewBrokerRequests"]==0 and
        not p["PortfolioEvaluated"] and not p["CloudActivated"] and not p["IndependentConfirmation"],"ACTION_SELECTION_REGISTRATION")
    return p
def prepare(work):
    p=check();origin.prepare(work)
    prior=work/"prior"
    verified_download(p["SourceArtifact"],p["SourceRun"],p["SourceArtifactSHA256"],prior)
    need(read(prior/"summary.json")["Study"]==origin.STUDY and
        read(prior/"binding.json")==read(work/"binding.json"),"ACTION_SELECTION_EXACT_PREVIOUS_INPUT")
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["SourceEvidenceCommit"]],check=True)
    prefix="evidence/economic-origin-maturity/"
    raw=subprocess.check_output(["git","show",p["SourceEvidenceCommit"]+":"+prefix+"SHA256SUMS"],text=True)
    need((prior/"SHA256SUMS").read_text()==raw,"ACTION_SELECTION_PRIOR_MANIFEST")
    hashes={}
    for line in raw.splitlines():
        h,n=line.split("  ",1);n=n.removeprefix("./")
        need(n not in hashes and not Path(n).is_absolute() and ".." not in Path(n).parts,"ACTION_SELECTION_PRIOR_PATH")
        hashes[n]=h
    paths=["summary.json","binding.json","revision.txt","registration.json"]+[f"S{i}/ECONOMIC_ORIGIN_DAY.json.choices.json.gz" for i in range(3)]
    need(all(sha(prior/n)==hashes[n] for n in paths),"ACTION_SELECTION_PRIOR_HASH")
    write(work/"action-binding.json",dict(RegistrationSHA256=sha(REG),PriorHashes={n:hashes[n] for n in paths},
        InputBindingSHA256=sha(work/"binding.json"),PriorRun=p["SourceRun"],PriorArchiveSHA256=p["SourceArtifactSHA256"],Orders=0))
def gate(p):
    return p["GrossLowerEur"]>0 and p["NetLowerEur"]>0
def report(ids,actual,new,control,control_model):
    days=collections.defaultdict(list);counts=collections.Counter()
    for ident in ids:
        a=actual[ident];n=new[ident]["Adaptive"]["Payoff"];c=control[ident][control_model]["Payoff"]
        for x in (n,c):
            need(x["LatestEligibleObservationAt"]<a["DecisionAt"] and x["LatestEconomicOriginAt"]<a["DecisionAt"],"ACTION_SELECTION_CAUSAL")
        gross=a["GrossEur"]/a["RiskEur"];net=a["NetEur"]/a["RiskEur"]
        na,ca=gate(n),gate(c)
        k="BOTH_OPEN" if na and ca else "NEW_ONLY" if na else "CONTROL_ONLY" if ca else "BOTH_WAIT"
        counts[k]+=1
        counts[k+("_POSITIVE_NET" if net>0 else "_NEGATIVE_NET" if net<0 else "_ZERO_NET")]+=1
        delta=D(int(na)-int(ca))*net
        # Same denominator for every arm: equal symbols within economic days.
        values=(gross*int(na),net*int(na),gross*int(ca),net*int(ca),delta,
            net*int(k=="NEW_ONLY"),-net*int(k=="CONTROL_ONLY"),
            max(D(0),-net) if na else max(D(0),net),
            max(D(0),-net) if ca else max(D(0),net),
            min(D(0),net)*int(na),min(D(0),net)*int(ca))
        days[(a["DecisionAt"]//origin.DAY,a["Symbol"])].append(values)
    keys=("NewGrossR","NewNetR","ControlGrossR","ControlNetR","IncrementalNetR","NewOnlyContributionR","ControlOnlyContributionR",
        "NewRegretR","ControlRegretR","NewNegativeContributionR","ControlNegativeContributionR")
    if not days:return dict(Counts=dict(counts),Means=None)
    d=collections.defaultdict(list)
    for (day,symbol),values in days.items():d[day].append(tuple(sum(x[i] for x in values)/len(values) for i in range(len(keys))))
    means=[tuple(sum(x[i] for x in values)/len(values) for i in range(len(keys))) for values in d.values()]
    return dict(Counts=dict(counts),EconomicDays=len(means),Means={k:sum(x[i] for x in means)/len(means) for i,k in enumerate(keys)})
def evaluate(work):
    p=check();binding=read(work/"action-binding.json")
    need(binding["RegistrationSHA256"]==sha(REG) and binding["InputBindingSHA256"]==sha(work/"binding.json") and
        all(sha(work/"prior"/n)==h for n,h in binding["PriorHashes"].items()) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"ACTION_SELECTION_OFFLINE")
    b=read(work/"binding.json")
    need(b["Inputs"]==[sha(work/f"S{i}/same-input.json") for i in range(3)],"ACTION_SELECTION_SOURCE_BINDING")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"binding.json",binding);records=[]
    with localcontext() as ctx:
        ctx.prec=50
        for i in range(3):
            raw=read(work/f"S{i}/same-input.json");actual={x["Id"]:x for x in raw["Labels"]}
            prior=origin.traces(work/"prior"/f"S{i}/ECONOMIC_ORIGIN_DAY.json")
            target=OUT/f"S{i}";target.mkdir()
            inp=work/f"S{i}/action-input.json";out=target/"action.json"
            write(inp,{**raw,"Options":dict(Objective=p["Objective"],UseReleaseDayForLegacyComparison=False)})
            subprocess.run(["dotnet","src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll","--owner-prequential-monetary-sources",str(inp),str(out)],check=True)
            new=origin.traces(out)
            need(set(new)==set(prior) and len(new)==p["Matched"][i],"ACTION_SELECTION_IDENTICAL_SUPPORT")
            for ident,x in new.items():
                y=prior[ident];a=actual[ident]
                need(x["DecisionAt"]==y["DecisionAt"]==a["DecisionAt"] and x["AvailableAt"]==y["AvailableAt"]==a["AvailableAt"] and
                    x["Baseline"]["Payoff"]==y["Baseline"]["Payoff"],"ACTION_SELECTION_BASELINE_PARITY")
                if x["Adaptive"]["Source"]!="FAMILY_ALL":
                    need(gate(x["Adaptive"]["Payoff"])!=gate(x["Baseline"]["Payoff"]) and
                        x["Adaptive"]["PairedDays"]>=3 and x["Adaptive"]["LatestFeedbackAt"]<x["DecisionAt"],"ACTION_SELECTION_DIRECTION_SUPPORT")
            details=[]
            for phase in ("SELECTION","LATER"):
                ids=sorted(x for x in new if (actual[x]["DecisionAt"]<raw["EvaluationFrom"])==(phase=="SELECTION"))
                details.append(dict(Phase=phase,Labels=len(ids),AgainstBaseline=report(ids,actual,new,prior,"Baseline"),
                    AgainstPriorAdaptive=report(ids,actual,new,prior,"Adaptive"),
                    SourceDirectionCounts=dict(collections.Counter(new[x]["Adaptive"]["FeedbackScope"] for x in ids)),
                    NewMeanGateDiagnostic=origin.metric([new[x] for x in ids],actual,"Adaptive")))
            records.append(dict(Scenario=i,Matched=len(new),Details=details,NewInputSHA256=sha(inp),OriginalForecastsReplayed=0))
        write(OUT/"summary.json",dict(Study=STUDY,Comparison=records,OriginalLabels=sum(p["OriginalLabels"]),
            PriorForecastsReused=True,BaselineExact=True,HistoricalNormalizedLowerGateOnly=True,CurrentCostRepricingCertified=False,
            PortfolioEvaluated=False,OriginalPoliciesReplayed=0,NewBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
            NoWinnerPromoted=True))
    print("ACTION_SELECTION_MATCHED",[x["Matched"] for x in records],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
