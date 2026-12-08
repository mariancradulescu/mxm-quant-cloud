"""Conserve exact original combined result and compute instrument attribution, no replay."""
import argparse,hashlib,json,os,subprocess,zipfile
from collections import Counter,defaultdict
from decimal import Decimal as D,localcontext
from pathlib import Path
from .bounded_evidence_custody import need,sha,validate_zip,git,stage,publish,branch_head,canonical
REPO="mariancradulescu/mxm-quant-cloud"
RUN=48041578897
ART=16160460271
REV="f39352f79eb91ace5b2fa1595cfc1ac948f52fae"
SIZE=4780192
DIGEST="22cb08bad7ff20784e65eb0337e3b34df9b058b9621c468bb61715a23ce47e1f"
ROOT="evidence/adaptive-scenario-causal-factors"
BRANCH="evidence/adaptive-scenario-causal-factors-48041578897"
COMP=("GrossEur","SpreadEur","SlippageEur","ConversionEur","CommissionsEur","FinancingEur","NetEur")
def parse(b):return json.loads(b,parse_float=D)
def near(a,b):return abs(a-b)<=D("0.000000000001")
def totals(rows):
    need(all(r[k] is not None for r in rows for k in COMP),"UNKNOWN_MONETARY_COMPONENT")
    t={k:sum((r[k] for r in rows),D(0)) for k in COMP}
    need(near(t["GrossEur"]-sum(t[k] for k in COMP[1:-1]),t["NetEur"]),"MONEY_IDENTITY")
    return dict(RoundTrips=sum(r["CompletesRoundTrip"] for r in rows),Fragments=len(rows),**t)
def check():
    x=dict(GrossEur=D(10),SpreadEur=D(1),SlippageEur=D(2),ConversionEur=D(0),CommissionsEur=D(1),FinancingEur=D(-1),NetEur=D(7),CompletesRoundTrip=True)
    need(totals([x])["NetEur"]==7 and totals([])["NetEur"]==0,"SELFTEST")
def run(work):
    check();need(os.environ["GITHUB_REPOSITORY"]==REPO,"REPO_SCOPE")
    need(not any(k in os.environ for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"NO_BROKER_CREDENTIALS")
    work.mkdir(parents=True,exist_ok=True)
    def api(p):return json.loads(subprocess.check_output(["gh","api","repos/"+REPO+p]))
    r=api("/actions/runs/"+str(RUN));a=api("/actions/artifacts/"+str(ART))
    need(r["head_sha"]==REV and r["conclusion"]=="success" and a["workflow_run"]["id"]==RUN and a["size_in_bytes"]==SIZE and a["digest"]=="sha256:"+DIGEST and not a["expired"],"ORIGINAL_IDENTITY")
    path=work/"original.zip"
    with path.open("wb") as f:subprocess.run(["gh","api","repos/"+REPO+"/actions/artifacts/"+str(ART)+"/zip"],stdout=f,check=True)
    need(path.stat().st_size==SIZE and sha(path)==DIGEST,"ZIP_SHA")
    records=[];reports=[]
    base=git("rev-parse","HEAD");need(not branch_head(BRANCH),"CUSTODY_BRANCH_EXISTS")
    git("config","user.name","github-actions[bot]");git("config","user.email","41898282+github-actions[bot]@users.noreply.github.com")
    git("switch","-c",BRANCH)
    with zipfile.ZipFile(path) as z:
        infos=validate_zip(z);need(len(infos)==31,"MEMBER_COUNT")
        listed={}
        for line in z.read("SHA256SUMS").decode().splitlines():
            h,n=line.split(None,1);n=n.lstrip("*").removeprefix("./")
            need(n not in listed and len(h)==64,"MANIFEST_DUPLICATE");listed[n]=h
        need(set(listed)==set(infos)-{"SHA256SUMS"},"MANIFEST_ROSTER")
        for n in sorted(infos):
            data=z.read(n)
            need(n=="SHA256SUMS" or hashlib.sha256(data).hexdigest()==listed[n],"MEMBER_SHA "+n)
            records.append(stage(ROOT+"/"+n,data))
        need(z.read("revision.txt").decode().strip()==REV,"REVISION")
        summary=parse(z.read("summary.json"))
        need(summary["Study"]=="OWNER_ADAPTIVE_SCENARIO_CAUSAL_FACTORS_1" and summary["OriginalPoliciesReplayed"]==summary["OriginalPredictorsRefitted"]==summary["OriginalLabelsRegenerated"]==summary["Orders"]==summary["SourceBrokerRequests"]==0 and not summary["CloudActivated"],"RESULT_SCOPE")
        for s in summary["Sources"]:
            source=s["Source"]
            for p in s["Books"]["Policies"]:
                mode=p["Policy"];cost=p["Cost"]
                old=next(x for x in s["OriginalBooks"]["Policies"] if x["Cost"]==cost and x["Policy"]==mode.replace("_GATE_ONLY_S0_","_").replace("_RANK_ONLY_S0_","_").replace("_GATE_AND_RANK_S0_","_"))
                book=parse(z.read(source+"/"+p["DetailsFile"]))
                rows=book["Closed"];fills=book["Fills"];decisions=book["Decisions"]
                total=totals(rows)
                for k,v in zip(COMP,("ClosedGross","ClosedSpread","ClosedSlippage","ClosedConversion","ClosedCommission","ClosedFundingDebit","ClosedNet")):need(near(total[k],p[v]),"BOOK_SUMMARY_"+k)
                need(total["RoundTrips"]==p["Summary"]["CompleteRoundTrips"],"ROUND_TRIPS")
                syms=sorted({r["Symbol"] for r in decisions+rows})
                by={}
                for sym in syms:
                    d=[r for r in decisions if r["Symbol"]==sym];closed=[r for r in rows if r["Symbol"]==sym]
                    open_fills=[f for f in fills if f["Kind"]=="OPEN_FILL" and f["Id"].rsplit("/",2)[-2]==sym]
                    by[sym]=dict(Totals=totals(closed),OfferedAppearances=len(d),OfferedOrigins=len({(r["At"],r["H"]) for r in d}),
                        AdmittedAppearances=sum(r["Admitted"] for r in d),OpenFills=len(open_fills),
                        DecisionReasons=dict(Counter(r["Reason"] for r in d)),
                        ExpectedNetOfferedSumNotPortfolioProfit=sum((r["ExpectedNet"] for r in d),D(0)),
                        ExpectedNetAdmittedSumNotPortfolioProfit=sum((r["ExpectedNet"] for r in d if r["Admitted"]),D(0)))
                non=totals([r for r in rows if r["Symbol"]!="XAUUSD"]);gold=totals([r for r in rows if r["Symbol"]=="XAUUSD"])
                need(near(non["NetEur"]+gold["NetEur"],total["NetEur"]),"SYMBOL_RECONCILIATION")
                weeks=p["ObservedIsoWeeks"];complete=[w for w in weeks if w["CompleteCalendarSpan"]]
                reports.append(dict(Source=source,Policy=mode,Cost=cost,Totals=total,OriginalNet=old["ClosedNet"],DeltaNet=total["NetEur"]-old["ClosedNet"],
                    OriginalGross=old["ClosedGross"],DeltaGross=total["GrossEur"]-old["ClosedGross"],
                    DD=p["Summary"]["MaximumSampledDrawdown"],OriginalDD=old["Summary"]["MaximumSampledDrawdown"],
                    RiskOverruns=p["RiskOverrunCount"],OriginalRiskOverruns=old["RiskOverrunCount"],RiskOverrunEur=p["RiskOverrunEur"],
                    UnknownEquity=p["UnknownEquityClocks"],UnknownFunding=p["UnknownFundingClocks"],Counts=p["Counts"],
                    Gold=gold,NonGold=non,BySymbol=by,CompleteWeeks=len(complete),PassingCompleteWeeks=sum(w["Meets21WithoutForcing"] for w in complete),
                    OfficialProspectiveEligibilityCertified=False,OriginalWeekRoster=weeks,Unresolved=book["Unresolved"],
                    ManagementIntegrated=False))
        need(len(reports)==12,"BOOK_ROSTER")
    records.append(stage(ROOT+"/original-archive.zip",path.read_bytes()))
    report=dict(Study="OWNER_SCENARIO_FACTOR_INSTRUMENT_READBACK_1",OriginalRun=RUN,OriginalArtifact=ART,OriginalRevision=REV,
        Books=reports,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ConditionalSelectionNotCausalAttribution=True)
    factorial=[]
    for source in sorted({b["Source"] for b in reports}):
        for size in ("MIN","VOLUME"):
            group=[b for b in reports if b["Source"]==source and ("DOMAIN_"+size+"_") in b["Policy"]]
            need(len(group)==3 and all(b["Cost"]==0 and b["OriginalNet"]==group[0]["OriginalNet"] for b in group),"FACTORIAL_ROSTER")
            gate=next(b for b in group if "_GATE_ONLY_" in b["Policy"])
            rank=next(b for b in group if "_RANK_ONLY_" in b["Policy"])
            both=next(b for b in group if "_GATE_AND_RANK_" in b["Policy"])
            factorial.append(dict(Source=source,Volume=size,BaselineNet=group[0]["OriginalNet"],
                GateDeltaNet=gate["DeltaNet"],RankDeltaNet=rank["DeltaNet"],BothDeltaNet=both["DeltaNet"],
                InteractionNet=both["DeltaNet"]-gate["DeltaNet"]-rank["DeltaNet"],
                OnlyRegisteredInterventionsAttributed=True,NotFullScenarioCausalExplanation=True))
    report["Factorial"]=factorial
    records.append(stage(ROOT+"/instrument-readback.json",(json.dumps(report,indent=2,sort_keys=True,default=str)+"\n").encode()))
    first=publish(BRANCH,records,base,"Conserve all exact combined allocation original evidence and instrument readback")
    receipt=dict(OriginalRun=RUN,OriginalArtifact=ART,OriginalRevision=REV,OriginalZipBytes=SIZE,OriginalZipSha256=DIGEST,
        OriginalMembers=31,ManifestMembers=30,AllMemberCrcVerified=True,AllMemberSha256Verified=True,AllRemoteBlobSha256Verified=True,
        Files=records,Batch=first,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False)
    rec=stage(ROOT+"/custody-receipt.json",canonical(receipt))
    final=publish(BRANCH,[rec],base,"Conserve verified complete combined allocation receipt")
    (work/"receipt.json").write_bytes(canonical(dict(receipt,Final=final,Branch=BRANCH)))
    print("CUSTODY_COMPLETE",BRANCH,final["Commit"],flush=True)
if __name__=="__main__":
    with localcontext() as ctx:
        ctx.prec=60
        p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","recover"]);p.add_argument("--work",type=Path);a=p.parse_args()
        if a.stage=="check":check()
        else:run(a.work)
