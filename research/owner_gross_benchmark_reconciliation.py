"""Reconcile preserved original gross diagnostic without refitting or replaying it."""
from collections import defaultdict
from decimal import Decimal as D, getcontext
from pathlib import Path
import argparse, gzip, hashlib, json, urllib.request, zipfile
getcontext().prec=60
DAY=86400000
ROOT="https://raw.githubusercontent.com/mariancradulescu/mxm-quant-cloud/"
EVIDENCE="344511ec634c0d106741b09b1297509e229c4485"
ORIGINAL="179915440e465282818b3926055d46cf5874534c"
ZIP_SHA="15c25f6a58a6497b3ab1039a324f649cdaf6ef1ab255b879f210086ba96be4b9"
INPUTS=("47bb551b8fa88ad0bce71fdfd4de5b19b45947db8fa90e7004bc2de2f7a11e98","bdb65973d28b339445156cc58d924972f11a56fa8cee59b7b021b7c1fead2964","c9751f1d6a79c984d4546146323854be3a0289dd61325b0aab217a9fcd1af158")
def read_url(path,sha):
    with urllib.request.urlopen(ROOT+path,timeout=60) as f:raw=f.read()
    assert hashlib.sha256(raw).hexdigest()==sha
    return raw
def load(raw):return json.loads(raw,parse_float=D)
def mean(xs):
    xs=list(xs);return sum(xs,D(0))/len(xs) if xs else None
def weighted(groups,fn):
    days=defaultdict(list)
    for (day,symbol),rs in groups.items():days[day].append(mean(fn(x) for x in rs))
    return mean(mean(v) for v in days.values())
def run(out):
    raw=read_url(EVIDENCE+"/evidence/gross-distribution-47322040642/original.zip",ZIP_SHA)
    import io
    reports=[]
    with zipfile.ZipFile(io.BytesIO(raw)) as z:
        assert z.testzip() is None
        for line in z.read("SHA256SUMS").decode().splitlines():
            sha,name=line.split();assert hashlib.sha256(z.read(name)).hexdigest()==sha
        for i in range(3):
            source=load(read_url(ORIGINAL+f"/evidence/common-book-reward/indexed-parity/S{i}/original-native-input.json",INPUTS[i]))
            saved=load(z.read(f"S{i}.json"))
            trace=load(gzip.decompress(z.read(f"S{i}.json.forecasts.json.gz")))
            assert saved["InputSha256"]==INPUTS[i] and source["Scenario"]==saved["Scenario"]==i
            labels={x["Id"]:x for x in source["Labels"]};assert len(labels)==len(source["Labels"])
            assert len({x["Outcome"]["Id"] for x in trace})==len(trace)
            ordered=sorted(labels.values(),key=lambda x:(x["AvailableAt"],x["Id"]))
            pool=defaultdict(lambda:[0,0]);cursor=0
            phases=defaultdict(lambda:defaultdict(list))
            for t in sorted(trace,key=lambda x:(x["Outcome"]["DecisionAt"],x["Outcome"]["Id"])):
                p,o=t["Prediction"],t["Outcome"];assert labels[o["Id"]]==o
                at=o["DecisionAt"];assert p["At"]==at and p["Id"]==o["Id"] and p["LatestOutcomeAt"]<at
                while cursor<len(ordered) and ordered[cursor]["AvailableAt"]<at:
                    x=ordered[cursor];cursor+=1
                    cell=pool[x["DecisionAt"]//DAY,x["Symbol"]];cell[0]+=1;cell[1]+=x["GrossEur"]>0
                days=defaultdict(list)
                for (d,s),(n,k) in pool.items():days[d].append(D(k)/n)
                prior=mean(mean(v) for v in days.values())
                assert prior is not None
                phase="SELECTION" if at<source["EvaluationFrom"] else "LATER"
                if phase=="SELECTION":assert o["AvailableAt"]<source["EvaluationFrom"]
                g=D(o["GrossEur"])/D(o["RiskEur"]);n=D(o["NetEur"])/D(o["RiskEur"])
                phases[phase][at//DAY,o["Symbol"]].append(dict(g=g,n=n,y=D(g>0),p=D(p["GrossPositiveProbability"]),m=D(p["GrossMeanR"])>0,q=D(p["GrossPositiveProbability"])>D(".5"),prior=prior))
            for phase,groups in phases.items():
                ref=next(x for x in saved["Reports"] if x["Phase"]==phase)
                report=dict(Scenario=i,Phase=phase,Rows=sum(map(len,groups.values())),Days=len({x[0] for x in groups}),AlwaysNonpositiveSignError=weighted(groups,lambda x:x["y"]),CausalPriorSignError=weighted(groups,lambda x:D((x["prior"]>D(".5"))!=bool(x["y"]))),CausalPriorBrier=weighted(groups,lambda x:(x["prior"]-x["y"])**2),ProbabilityBrier=weighted(groups,lambda x:(x["p"]-x["y"])**2),CASHNetR=D(0))
                assert report["Rows"]==ref["Labels"]
                for key,tag,refkey in (("m","Mean","Mean"),("q","Probability","Majority")):
                    mass=weighted(groups,lambda x:D(x[key]))
                    g=weighted(groups,lambda x:x["g"]*x[key]);n=weighted(groups,lambda x:x["n"]*x[key])
                    count=sum(x[key] for rs in groups.values() for x in rs)
                    err=weighted(groups,lambda x:D(x[key]!=bool(x["y"])))
                    # Matched-activity random expectation: diagnostic, not a causal policy.
                    # Equal probability of choosing each row within its original day/symbol stratum.
                    matched={}
                    for k,rs in groups.items():
                        fraction=D(sum(x[key] for x in rs))/len(rs)
                        matched[k]=[dict(g=x["g"]*fraction,n=x["n"]*fraction) for x in rs]
                    report[tag]=dict(Count=count,WeightedActivity=mass,GrossR=g,NetR=n,ConditionalGrossR=g/mass if mass else None,ConditionalNetR=n/mass if mass else None,SignError=err,MatchedActivityRandomGrossR=weighted(matched,lambda x:x["g"]),MatchedActivityRandomNetR=weighted(matched,lambda x:x["n"]))
                    assert abs(err-ref[f"EqualDaySymbol{refkey}SignError"])<D("1e-20")
                    assert abs(g-ref[f"EqualDaySymbol{refkey}SelectedGrossR"])<D("1e-20")
                    assert abs(n-ref[f"EqualDaySymbol{refkey}SelectedNetR"])<D("1e-20")
                    assert count==ref["MeanPositive" if key=="m" else "ProbabilityMajority"]
                reports.append(report)
    # Assert independent auditor's reported rounded later metrics.
    expected=[("0.2636","0.2727","-0.25886","-0.06946",1701,511),("0.2570","0.2735","-0.35178","-0.14007",1762,470),("0.2688","0.2863","-0.33282","-0.16023",1636,449)]
    for x in reports:
        if x["Phase"]!="LATER":continue
        a,b,c,d,e,f=expected[x["Scenario"]]
        for val,expect,precision in ((x["AlwaysNonpositiveSignError"],a,".0001"),(x["Probability"]["SignError"],b,".0001"),(x["Mean"]["ConditionalNetR"],c,".00001"),(x["Probability"]["ConditionalNetR"],d,".00001")):
            assert val.quantize(D(precision))==D(expect)
        assert x["Mean"]["Count"]==e and x["Probability"]["Count"]==f
    receipt=dict(Study="GROSS_BENCHMARK_RECONCILIATION_1",OriginalZipSha256=ZIP_SHA,OriginalInputs=INPUTS,Reports=reports,AuditorRoundedMetricsReproduced=True,OriginalEvaluationRerun=False,PriorUsesOnlyStrictlyMaturedOutcomes=True,MatchedActivityReferenceIsNotExecutable=True,FundedPortfolioEvaluated=False,IndependentConfirmation=False,Orders=0,CloudActivated=False)
    out.write_text(json.dumps(receipt,default=str,indent=2)+"\n")
    print("GROSS_BENCHMARK_RECONCILIATION",json.dumps(receipt,default=str,separators=(",",":")),flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--out",type=Path,required=True);run(p.parse_args().out)
