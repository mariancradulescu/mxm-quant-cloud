"""Read conserved regime books: realised money, reserve events, unknown marks and funded geometry.
No replay, refit, new labels, causal counterfactual or broker access.
"""
import argparse,json,os,subprocess
from collections import Counter,defaultdict
from decimal import Decimal as D,localcontext,ROUND_CEILING
from datetime import datetime,timezone
from pathlib import Path
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_adaptive_scenario_cause_readback import totals,near,origin
from .decode import need
def load(p):return json.loads(Path(p).read_bytes(),parse_float=D)
def out(p,obj):p.write_text(json.dumps(obj,default=str,indent=2,sort_keys=True)+"\n")
def group(rows,key):
    result=defaultdict(list)
    for r in rows:result[key(r)].append(r)
    return {str(k):totals(v) for k,v in sorted(result.items())}
def legal(n,m,s):
    need(m>0 and s>0 and n>=m and n%s==0,"CONTRACT_GRID")
    return n>=2*(m/s).to_integral_value(rounding=ROUND_CEILING)*s
def contract_roster(root):
    grids=defaultdict(set)
    for source in ("CURRENT_EXPOSED","EARLIER_13W_EXPOSED"):
        for model in ("ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"):
            for variant in ("RISK","UTILITY_RISK"):
                for cost in (0,2):
                    for a in load(root/f"{source}-{model}_{variant}-S{cost}.json"):
                        need(a["Source"]==source and a["Cost"]==cost,"CONTRACT_SOURCE_BINDING")
                        if a["Status"]=="ACTION_DOMAIN_EVALUATED":
                            grids[(source,a["Symbol"],cost)].add((D(a["MinimumUnits"]),D(a["UnitStep"])))
    return grids
def analyze(source,p,book,grids):
    rows=book["Closed"];fills=book["Fills"];decisions=book["Decisions"];curve=book["Curve"]
    money=totals(rows)
    for a,b in zip(("GrossEur","SpreadEur","SlippageEur","ConversionEur","CommissionsEur","FinancingEur","NetEur"),("ClosedGross","ClosedSpread","ClosedSlippage","ClosedConversion","ClosedCommission","ClosedFundingDebit","ClosedNet")):
        need(near(money[a],p[b]),"MONETARY_IDENTITY_"+a)
    opens={f["Id"]:f for f in fills if f["Kind"]=="OPEN_FILL"}
    closes={f["Id"]:f for f in fills if f["Kind"]=="CLOSE_FILL"}
    need(len(opens)==len(closes)==len(rows)==len({r["PositionId"] for r in rows}),"FILL_ROSTER")
    events=[];geom=Counter();supported=[];seen=set()
    for r in rows:
        k=r["PositionId"];o=opens[k];c=closes[k];at,symbol,h=origin(k)
        need(o["At"]==r["OpenedAt"] and c["At"]==r["ClosedAt"] and o["Units"]==c["Units"]==r["Units"],"LIFECYCLE")
        need(k not in seen,"DUPLICATE_POSITION");seen.add(k)
        # Match only to dated-source contractual observations; no borrowing across sources.
        g=grids.get((source,symbol,p["Cost"]),set())
        if len(g)!=1:geom["GRID_UNPROVEN"]+=1
        else:
            m,s=next(iter(g));n=D(o["Units"])
            geom["AT_MINIMUM" if n==m else "ABOVE_MINIMUM"]+=1
            if legal(n,m,s):
                geom["LEGAL_SPLIT_CANDIDATE"]+=1
                supported.append(dict(PositionId=k,Symbol=symbol,Origin=at,H=h,OpenFill=o,CloseFill=c,MinimumUnits=m,UnitStep=s))
            else:geom["NO_LEGAL_SPLIT"]+=1
        excess=-r["NetEur"]-c["ReservedRisk"]
        if excess>0:events.append(dict(PositionId=k,Excess=excess,OpenFill=o,CloseFill=c,Closed=r,NativeProtection=[x for x in book["NativeProtectionReceipts"] if x["Id"]==k]))
    unknown=[]
    for row in curve:
        if row["ConditionalEquityEur"] is not None:continue
        at=row["At"]
        held=[dict(Id=k,OpenFill=o,CloseFill=closes[k]) for k,o in opens.items() if o["At"]<=at<closes[k]["At"]]
        unknown.append(dict(Clock=row,Held=held,RosterCountMatches=len(held)==row["Held"],FundingKnown=row["FundingKnown"]))
    need(len(unknown)==p["UnknownEquityClocks"],"EQUITY_UNKNOWN_COUNT")
    # Date attribution follows the book's actual closure clock (Unix ms).
    def week(r):
        t=datetime.fromtimestamp(r["ClosedAt"]/1000,tz=timezone.utc).isocalendar()
        return f"{t.year}-W{t.week:02d}"
    def wk_symbol(r):return week(r)+"/"+r["Symbol"]
    def wk_volume(r):return week(r)+"/"+str(r["Units"])
    result=dict(Source=source,Policy=p["Policy"],Cost=p["Cost"],Totals=money,
        ByWeek=group(rows,week),ByWeekSymbol=group(rows,wk_symbol),ByWeekUnits=group(rows,wk_volume),BySymbol=group(rows,lambda r:r["Symbol"]),
        FundedGeometry=dict(geom),LegalSplitCandidates=supported,
        DecisionCounts=dict(Counter(r["Reason"] for r in decisions)),Offered=len(decisions),Admitted=sum(r["Admitted"] for r in decisions),Fills=len(opens),
        ReserveOverruns=events,ReportedReserveOverruns=p["RiskOverrunCount"],ReportedReserveOverrunEur=p["RiskOverrunEur"],
        ReserveCountReconciled=len(events)==p["RiskOverrunCount"],ReserveValueReconciled=near(sum((x["Excess"] for x in events),D(0)),p["RiskOverrunEur"]),
        UnknownEquity=unknown,UnknownFundingClocks=p["UnknownFundingClocks"],OriginalWeeks=p["ObservedIsoWeeks"],
        GeometryUsesConservedSourceContractNotIndependentBrokerCertification=True,LegalSplitNotFundedReduce=True,DescriptiveNotCausal=True)
    return result
def run(root,work):
    need(os.environ.get("GITHUB_REPOSITORY")=="mariancradulescu/mxm-quant-cloud","REPO")
    work.mkdir(parents=True,exist_ok=False)
    verified_download(16168022150,48059905589,"6707be8f1f7cb28502c16bebe29b9984c33494ac0c376c378c0f8c15730f1120",work/"regime")
    for d in (root,work/"regime"):subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=d,stdout=subprocess.DEVNULL,check=True)
    grids=contract_roster(root);summary=load(work/"regime"/"summary.json")
    need(summary["Study"]=="OWNER_NATIVE_REGIME_COMPONENT_CALIBRATION_1" and all(summary[k]==0 for k in ("OriginalPoliciesReplayed","OriginalLabelsRegenerated","OriginalPredictorsRefitted","SourceBrokerRequests","Orders")) and not summary["CloudActivated"],"SCOPE")
    dest=work/"receipt";dest.mkdir();reports=[]
    for source in summary["Sources"]:
        for p in source["Books"]["Policies"]:
            if "_VOLUME_" not in p["Policy"]:continue
            result=analyze(source["Source"],p,load(work/"regime"/source["Source"]/p["DetailsFile"]),grids)
            out(dest/(source["Source"]+"-S"+str(p["Cost"])+".json"),result)
            compact={k:v for k,v in result.items() if k not in ("LegalSplitCandidates","ReserveOverruns","UnknownEquity","ByWeekUnits","ByWeekSymbol","OriginalWeeks")}
            print("FUNDED_VOLUME_BRIDGE",json.dumps(compact,default=str),flush=True);reports.append(compact)
    need(len(reports)==4,"BOOK_ROSTER")
    out(dest/"summary.json",dict(Study="OWNER_REGIME_FUNDED_VOLUME_BRIDGE_1",Reports=reports,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,GlobalRiskCertified=False,ManagementIntegrated=False))
if __name__=="__main__":
    with localcontext() as ctx:
        ctx.prec=60
        a=argparse.ArgumentParser();a.add_argument("root",type=Path);a.add_argument("work",type=Path);v=a.parse_args();run(v.root,v.work)
