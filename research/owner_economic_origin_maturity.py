"""Use original independent observer outcomes and existing native source model.
Compare the corrected economic day against the preserved release-day control on
identical issued-label identities. No new simulated trades or original policies.
"""
import argparse,collections,gzip,hashlib,json,os,subprocess
from decimal import Decimal as D, localcontext
from pathlib import Path
from zipfile import ZipFile
from .owner_genetic_monetary_context import PINS,SOURCE,RUN
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/economic-origin-maturity-20261215.json")
OUT=Path("evidence/economic-origin-maturity")
STUDY="OWNER_ECONOMIC_ORIGIN_MATURITY_1"
DAY=86400000
MODES=("LEGACY_RELEASE_DAY","ECONOMIC_ORIGIN_DAY")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["OriginalObserverRun"]==RUN and p["SourceSha256"]==SOURCE and
        [(x["Id"],x["Sha256"]) for x in p["Archives"]]==list(PINS) and p["OriginalLabels"]==[10599,10107,9499] and
        p["Comparison"]==list(MODES) and p["Objective"]=="MAGNITUDE_REGRET" and
        p["Orders"]==p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and not p["PortfolioEvaluated"] and not p["IndependentConfirmation"],"ECONOMIC_ORIGIN_REGISTRATION")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    for i,(aid,digest) in enumerate(PINS):
        root=work/f"S{i}";verified_download(aid,RUN,digest,root)
        data=read(root/"result.json");plan=read(root/"registered-plan.json")
        need(data["Study"]=="MONETARY_RESOURCE_FRONTIER_1" and data["SourceSha256"]==SOURCE and
            data["Stress"]==D(i)/2 and data["ProtocolSha256"]==sha(root/"registered-plan.json") and
            data["Orders"]==0 and not data["CloudActivated"] and not data["IndependentConfirmationCertified"] and
            not data["EconomicPromotionCertified"],"ECONOMIC_ORIGIN_AUTHENTIC_OBSERVER")
        rows=[dict(Domain=f"AUTHENTIC_OBSERVER/S{i}",Id=x["PositionId"],
            **{k:x[k] for k in ("Symbol","Family","Side","DecisionAt","ClosedAt","AvailableAt","GrossEur","NetEur","RiskEur")})
            for x in data["ObserverReceipts"][0]["Report"]["Labels"]]
        need(len(rows)==p["OriginalLabels"][i] and len({x["Id"] for x in rows})==len(rows) and
            all(x["DecisionAt"]<x["ClosedAt"]<=x["AvailableAt"]<plan["End"] and x["RiskEur"]>0 for x in rows),
            "ECONOMIC_ORIGIN_EXACT_LABELS")
        write(root/"same-input.json",dict(Study="OWNER_PREQUENTIAL_MONETARY_SOURCES_1",Scenario=i,SourceSha256=SOURCE,
            OriginalArtifactSha256=digest,Labels=rows,**{k:plan[k] for k in ("SelectionFrom","EvaluationFrom","End")}))
    write(work/"binding.json",dict(RegistrationSha256=sha(REG),Inputs=[sha(work/f"S{i}/same-input.json") for i in range(3)],
        OriginalObserverRun=RUN,OriginalArchiveHashes=[x[1] for x in PINS],NewBrokerRequests=0,Orders=0))
def traces(path):
    with gzip.open(str(path)+".choices.json.gz","rt") as f:rows=json.load(f,parse_float=D)
    out={x["Id"]:x for x in rows}
    need(len(out)==len(rows),"ECONOMIC_ORIGIN_UNIQUE_ISSUED")
    return out
def metric(rows,actual,model):
    days=collections.defaultdict(list)
    for x in rows:
        a=actual[x["Id"]];p=x[model]["Payoff"]
        need(x["DecisionAt"]==a["DecisionAt"] and x["AvailableAt"]==a["AvailableAt"] and
            p["LatestEligibleObservationAt"]<a["DecisionAt"] and p["LatestEconomicOriginAt"]<a["DecisionAt"],
            "ECONOMIC_ORIGIN_FORECAST_CAUSALITY")
        gross=a["GrossEur"]/a["RiskEur"];net=a["NetEur"]/a["RiskEur"]
        active=p["GrossMeanEur"]>0 and p["NetMeanEur"]>0
        days[(a["DecisionAt"]//DAY,a["Symbol"])].append((abs(p["GrossMeanEur"]-gross),abs(p["NetMeanEur"]-net),
            max(D(0),-net) if active else max(D(0),net),gross if active else D(0),net if active else D(0)))
    if not rows:return None
    d=collections.defaultdict(list)
    for (day,symbol),v in days.items():d[day].append(tuple(sum(x[i] for x in v)/len(v) for i in range(5)))
    a=[tuple(sum(x[i] for x in v)/len(v) for i in range(5)) for v in d.values()]
    return dict(Labels=len(rows),EconomicDays=len(a),**dict(zip(("GrossMaeR","NetMaeR","RegretR","GrossPerOpportunityR","NetPerOpportunityR"),
        (sum(x[i] for x in a)/len(a) for i in range(5)))))
def evaluate(work):
    p=check();b=read(work/"binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["Inputs"]==[sha(work/f"S{i}/same-input.json") for i in range(3)] and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),
        "ECONOMIC_ORIGIN_OFFLINE_BOUND")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"binding.json",b);records=[]
    with localcontext() as ctx:
        ctx.prec=50
        for i in range(3):
            raw=read(work/f"S{i}/same-input.json");actual={x["Id"]:x for x in raw["Labels"]};arms={}
            target=OUT/f"S{i}";target.mkdir()
            for mode in MODES:
                inp=work/f"S{i}"/(mode+".json");out=target/(mode+".json")
                write(inp,{**raw,"Options":dict(Objective=p["Objective"],UseReleaseDayForLegacyComparison=mode==MODES[0])})
                subprocess.run(["dotnet","src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll","--owner-prequential-monetary-sources",str(inp),str(out)],check=True)
                arms[mode]=traces(out)
            matched=set(arms[MODES[0]])&set(arms[MODES[1]]);details=[]
            for phase in ("SELECTION","LATER"):
                ids=sorted(x for x in matched if (actual[x]["DecisionAt"]<raw["EvaluationFrom"])==(phase=="SELECTION"))
                for model in ("Baseline","Adaptive"):
                    metrics={mode:metric([arms[mode][x] for x in ids],actual,model) for mode in MODES}
                    details.append(dict(Phase=phase,Model=model,**metrics))
            rec=dict(Scenario=i,OriginalLabels=len(actual),
                DifferentOriginAndReleaseDays=sum(x["DecisionAt"]//DAY!=x["AvailableAt"]//DAY for x in actual.values()),
                DistinctOriginDays=len({x["DecisionAt"]//DAY for x in actual.values()}),
                DistinctReleaseDays=len({x["AvailableAt"]//DAY for x in actual.values()}),
                Matched=len(matched),OnlyLegacy=len(arms[MODES[0]])-len(matched),
                OnlyCorrected=len(arms[MODES[1]])-len(matched),Details=details)
            records.append(rec)
        write(OUT/"summary.json",dict(Study=STUDY,OriginalObserverRun=RUN,OriginalLabels=sum(p["OriginalLabels"]),
            Comparison=records,SameMatureOriginalLabels=True,NoWinnerPromoted=True,
            DistinctObserverNotFundedPortfolio=True,PortfolioEvaluated=False,OriginalPoliciesReplayed=0,Orders=0,
            SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False))
    print("ECONOMIC_ORIGIN_MATURITY_MATCHED",[x["Matched"] for x in records],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
