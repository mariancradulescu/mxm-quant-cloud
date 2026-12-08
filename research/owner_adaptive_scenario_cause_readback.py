"""Exact original S0/S2 economic attribution. No policy replay or broker access.

Comparison of realised books is descriptive, not a causal counterfactual.
Match conserved score recipes on physical identity excluding cost; reject
ambiguous multiplicities, never count missing evidence as a negative score.
"""
import argparse, hashlib, json, os, subprocess, zipfile
from collections import Counter, defaultdict
from decimal import Decimal as D, localcontext
from pathlib import Path, PurePosixPath
from .bounded_evidence_custody import need, sha, validate_zip

REPO="mariancradulescu/mxm-quant-cloud"
RUN=48015758747
ARTIFACT=16152325331
REV="97c6900a2a2d806caa5d0af6091cbbc3744a5c66"
SIZE=1355250239
DIGEST="2e7d42a97f103adae94eb220c91f944a7579fb1474a4ec3ac92063d792038f8c"
COMPONENTS=("GrossEur","SpreadEur","SlippageEur","ConversionEur","CommissionsEur","FinancingEur","NetEur")
POLICIES=("ADAPTIVE_DOMAIN_MIN_UTILITY_RISK","ADAPTIVE_DOMAIN_VOLUME_UTILITY_RISK")
SOURCES=("CURRENT_EXPOSED","EARLIER_13W_EXPOSED")
TOL=D("0.000000000001")

def parse(b):return json.loads(b,parse_float=D)
def dump(p,v):p.write_text(json.dumps(v,indent=2,sort_keys=True,default=str)+"\n")
def near(a,b):return abs(a-b)<=TOL
def sumfield(rows,k):
    need(all(r[k] is not None for r in rows),"UNKNOWN_COMPONENT_"+k)
    return sum((r[k] for r in rows),D(0))
def totals(rows):
    a={k:sumfield(rows,k) for k in COMPONENTS}
    need(near(a["GrossEur"]-sum(a[k] for k in COMPONENTS[1:-1]),a["NetEur"]),"MONEY_IDENTITY")
    return dict(Fragments=len(rows),RoundTrips=sum(r["CompletesRoundTrip"] for r in rows),**a)
def origin(i):
    mode,cost,at,symbol,h=i.rsplit("/",4)
    need(h.startswith("H") and cost in ("S0","S2"),"POSITION_ID")
    return int(at),symbol,int(h[1:])
def physical(r):
    return (r["Symbol"],r["Origin"],r["H"],r["Side"],r["Units"],r["Stop"],r["Target"])
def score(r):
    e=r["estimate"]
    need(e["LatestAvailableAt"]<e["At"] and r["CostScenario"] in (0,2),"SCORE_CAUSALITY")
    return (bool(r["Selected"]),e["Gross"],e["ConditionalNet"],e["IntentionNet"],e["IntentionDayStandardError"],e["OccupiedMarginEurHours"],e["FillProbability"],e["ObservedWorstLoss"])
def check():
    rows=[dict(GrossEur=D("9"),SpreadEur=D(1),SlippageEur=D(2),ConversionEur=D(0),CommissionsEur=D(1),FinancingEur=D("-1"),NetEur=D(6),CompletesRoundTrip=True)]
    need(totals(rows)["NetEur"]==6 and origin("MODE/S2/123/X/H2")== (123,"X",2),"SELFTEST")
    r=dict(Symbol="X",Origin=123,H=2,Side=1,Units=D(1),Stop=D(5),Target=D(9),CostScenario=0)
    need(physical(r)==physical(dict(r,CostScenario=2)),"MATCH_COST_INDEPENDENCE")

def recover(work,out):
    check();need(os.environ["GITHUB_REPOSITORY"]==REPO,"REPO_SCOPE")
    need(not any(k in os.environ for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"NO_BROKER_CREDENTIALS")
    work.mkdir(parents=True,exist_ok=True);out.mkdir(parents=True,exist_ok=True)
    def api(p):return json.loads(subprocess.check_output(["gh","api","repos/"+REPO+p]))
    run=api("/actions/runs/"+str(RUN));a=api("/actions/artifacts/"+str(ARTIFACT))
    need(run["head_sha"]==REV and run["conclusion"]=="success" and a["workflow_run"]["id"]==RUN and a["size_in_bytes"]==SIZE and a["digest"]=="sha256:"+DIGEST and not a["expired"],"ORIGINAL_IDENTITY")
    archive=work/"original.zip"
    with archive.open("wb") as f:subprocess.run(["gh","api","repos/"+REPO+"/actions/artifacts/"+str(ARTIFACT)+"/zip"],stdout=f,check=True)
    need(archive.stat().st_size==SIZE and sha(archive)==DIGEST,"ZIP_IDENTITY")
    reports=[]
    with zipfile.ZipFile(archive) as z:
        infos=validate_zip(z);need(len(infos)==5995,"MEMBER_ROSTER")
        manifest={}
        for line in z.read("SHA256SUMS").decode().splitlines():
            h,n=line.split(None,1);n=n.lstrip("*").removeprefix("./")
            need(n not in manifest and len(h)==64,"MANIFEST_DUPLICATE")
            manifest[n]=h
        need(set(manifest)==set(infos)-{"SHA256SUMS"},"MANIFEST_ROSTER")
        def read(n):
            data=z.read(n);need(hashlib.sha256(data).hexdigest()==manifest[n],"MEMBER_SHA "+n)
            return data
        need(read("revision.txt").decode().strip()==REV,"REVISION")
        summary=parse(read("summary.json"))
        for source in SOURCES:
            original=next(s for s in summary["Sources"] if s["Source"]==source)
            book_reports=[];comparisons=[]
            for mode in POLICIES:
                books={}
                for cost in (0,2):
                    p=next(p for p in original["Books"]["Policies"] if p["Policy"]==mode and p["Cost"]==cost)
                    book=parse(read(source+"/"+p["DetailsFile"]))
                    rows=book["Closed"];fills=book["Fills"];curve=book["Curve"];decisions=book["Decisions"]
                    t=totals(rows)
                    for k,v in zip(COMPONENTS,("ClosedGross","ClosedSpread","ClosedSlippage","ClosedConversion","ClosedCommission","ClosedFundingDebit","ClosedNet")):need(near(t[k],p[v]),"BOOK_SUMMARY_"+k)
                    need(t["RoundTrips"]==p["Summary"]["CompleteRoundTrips"] and not book["Unresolved"] and not book["FundingDebts"] and near(curve[-1]["CashEur"],D(300)+t["NetEur"]),"BOOK_CAPITAL_IDENTITY")
                    opens={f["Id"]:f for f in fills if f["Kind"]=="OPEN_FILL"}
                    closes={f["Id"]:f for f in fills if f["Kind"]=="CLOSE_FILL"}
                    need(len(opens)==len(closes)==len(rows) and len({r["PositionId"] for r in rows})==len(rows),"FILL_ROSTER")
                    episodes={}
                    overruns=[]
                    for r in rows:
                        i=r["PositionId"];o=opens[i];c=closes[i];key=origin(i)
                        need(key not in episodes and r["OpenedAt"]==o["At"] and r["ClosedAt"]==c["At"] and r["Units"]==o["Units"]==c["Units"],"LIFECYCLE_BINDING")
                        episodes[key]=(r,o,c)
                        excess=-r["NetEur"]-o["ReservedRisk"]
                        if excess>0:overruns.append(dict(Origin=key,Fragment=r,OpenFill=o,CloseFill=c,ReconciledExcessEur=excess))
                    unknown=[]
                    for row in curve:
                        if row["ConditionalEquityEur"] is not None:continue
                        at=row["At"]
                        held=[dict(Id=i,Symbol=origin(i)[1],Side=f["Side"],Units=f["Units"],OpenedAt=f["At"],Stop=f["Stop"]) for i,f in opens.items() if f["At"]<=at<closes[i]["At"]]
                        unknown.append(dict(Clock=row,HeldRoster=held,RosterCountMatches=len(held)==row["Held"]))
                    need(len(unknown)==p["UnknownEquityClocks"],"EQUITY_UNKNOWN_ROSTER")
                    weeks=p["ObservedIsoWeeks"]
                    complete=[w for w in weeks if w["CompleteCalendarSpan"]]
                    passing=[w for w in complete if w["Meets21WithoutForcing"]]
                    book_reports.append(dict(Policy=mode,Cost=cost,Totals=t,
                        CompleteCalendarWeeks=[w["Week"] for w in complete],PassingCompleteCalendarWeeks=[w["Week"] for w in passing],
                        ProspectivelyEligibleWeeksCertified=False,OriginalWeeks=weeks,UnknownEquity=unknown,
                        ReconciledReserveOverruns=overruns,OriginalOverrunCount=p["RiskOverrunCount"],OriginalOverrunEur=p["RiskOverrunEur"],
                        OverrunCountMatches=len(overruns)==p["RiskOverrunCount"],OverrunAmountMatches=near(sum((x["ReconciledExcessEur"] for x in overruns),D(0)),p["RiskOverrunEur"]),
                        DecisionReasons=dict(Counter(r["Reason"] for r in decisions)),OriginalCounts=p["Counts"],
                        PerHeldProjectionUnknownClockIdentityConserved=False))
                    books[cost]=(episodes,t,decisions)
                a,ta,da=books[0];b,tb,db=books[2]
                common=set(a)&set(b)
                exact=set(k for k in common if all(a[k][1][f]==b[k][1][f] for f in ("Side","Units","Stop","Target","At")) and a[k][2]["At"]==b[k][2]["At"])
                def cohort(keys,book):return totals([book[k][0] for k in sorted(keys)])
                ca,cb=cohort(common,a),cohort(common,b)
                onlya,onlyb=cohort(set(a)-common,a),cohort(set(b)-common,b)
                delta={k:tb[k]-ta[k] for k in COMPONENTS}
                for k in COMPONENTS:need(near(cb[k]-ca[k]+onlyb[k]-onlya[k],delta[k]),"COHORT_DELTA")
                # Gross on physically identical fills/exit clocks may still differ
                # by conversion or quote convention; report, don't assume equality.
                per_symbol={}
                for symbol in sorted({k[1] for k in set(a)|set(b)}):
                    per_symbol[symbol]={"S0":cohort([k for k in a if k[1]==symbol],a),"S2":cohort([k for k in b if k[1]==symbol],b)}
                changes=[]
                for k in sorted(common):
                    r,o,c=a[k];rr,oo,cc=b[k]
                    changes.append(dict(Origin=k,SameSide=o["Side"]==oo["Side"],SameUnits=o["Units"]==oo["Units"],
                        SameStop=o["Stop"]==oo["Stop"],SameTarget=o["Target"]==oo["Target"],SameEntryClock=o["At"]==oo["At"],
                        SameExitClock=c["At"]==cc["At"],SameExitReason=r["Reason"]==rr["Reason"],
                        S0Gross=r["GrossEur"],S2Gross=rr["GrossEur"],S0Net=r["NetEur"],S2Net=rr["NetEur"]))
                # Decisions have no side/absolute geometry in the original receipt.
                # Only compare counts and origin coverage, not an invented pairing.
                oa={(r["At"],r["Symbol"],r["H"]) for r in da};ob={(r["At"],r["Symbol"],r["H"]) for r in db}
                comparisons.append(dict(Policy=mode,Delta=delta,
                    CommonOrigins=len(common),SamePhysicalGeometryVolumeEntryExitClock=len(exact),MatchedOriginS0=ca,MatchedOriginS2=cb,
                    S0OnlyOrigins=onlya,S2OnlyOrigins=onlyb,ExactPhysicalS0=cohort(exact,a),ExactPhysicalS2=cohort(exact,b),
                    CommonOriginChanges=changes,PerSymbol=per_symbol,OfferedOriginsS0=len(oa),OfferedOriginsS2=len(ob),
                    CommonOfferedOrigins=len(oa&ob),DecisionGeometryPairingCertified=False,CausalEffectCertified=False))
            # Compare the full conserved forecast support, including nonselected
            # positive/negative estimates, one symbol directory at a time.
            counts=Counter();delta_sum=defaultdict(D);by_symbol={}
            roots=sorted(n for n in infos if n.startswith(source+"/symbols/") and n.endswith("/scores-index.json"))
            for idx in roots:
                directory=str(PurePosixPath(idx).parent);group={}
                local=Counter();ds=defaultdict(D);symbol=None
                for item in parse(read(idx)):
                    n=directory+"/"+item["File"]
                    need(manifest[n]==item["Sha256"],"SHARD_INDEX_HASH")
                    rows=parse(read(n));need(len(rows)==item["Rows"],"SHARD_ROWS")
                    for r in rows:
                        symbol=r["Symbol"];k=physical(r);cost=r["CostScenario"];v=score(r)
                        local["ScoreAppearancesS"+str(cost)]+=1
                        entry=group.setdefault(k,{})
                        if cost in entry:entry[cost]=None
                        else:entry[cost]=v
                for k,pair in group.items():
                    if 0 not in pair or 2 not in pair:
                        cost=0 if 0 in pair else 2
                        local["OnlySupportedS"+str(cost)]+=1
                        if pair[cost] is not None and pair[cost][0]:local["OnlySupportedSelectedS"+str(cost)]+=1
                        continue
                    a,b=pair[0],pair[2]
                    if a is None or b is None:local["AmbiguousPhysicalIdentity"]+=1;continue
                    local["ExactCommonRecipe"]+=1
                    local["Selection_"+str(int(a[0]))+str(int(b[0]))]+=1
                    for i,k2 in enumerate(("Gross","ConditionalNet","IntentionNet","Uncertainty","CapitalHours","FillProbability","ObservedWorstLoss"),1):ds[k2]+=b[i]-a[i]
                    ds["LowerIntention"]+=(b[3]-b[4])-(a[3]-a[4])
                counts.update(local)
                for k,v in ds.items():delta_sum[k]+=v
                if symbol is not None:by_symbol[symbol]=dict(Counts=dict(local),MatchedScoreDeltaSums=dict(ds))
                print("SCORE_CAUSE_SYMBOL_COMPLETE",source,symbol,local["ExactCommonRecipe"],flush=True)
            reports.append(dict(Source=source,Books=book_reports,BookComparisons=comparisons,
                ScoreComparison=dict(Counts=dict(counts),MatchedScoreDeltaSums=dict(delta_sum),BySymbol=by_symbol,
                    ScoresAreConditionalNotFunded=True,AmbiguousNotPaired=True,MissingNotImputed=True)))
            dump(out/(source+".json"),reports[-1])
    dump(out/"summary.json",dict(Study="OWNER_ADAPTIVE_SCENARIO_CAUSE_READBACK_1",OriginalRun=RUN,OriginalArtifact=ARTIFACT,OriginalZipSha256=DIGEST,
        Sources=reports,OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,OriginalLabelsRegenerated=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,HistoricalQualification=False,CausalCounterfactualCertified=False))
    archive.unlink()
if __name__=="__main__":
    with localcontext() as ctx:
        ctx.prec=60
        p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","recover"]);p.add_argument("--work",type=Path);p.add_argument("--out",type=Path);a=p.parse_args()
        if a.stage=="check":check()
        else:recover(a.work,a.out)
