"""Exact arithmetic reference on conserved fragments, no policy rerun."""
import argparse,gzip,json,os
from collections import Counter,defaultdict
from decimal import Decimal as D, localcontext, ROUND_HALF_EVEN
from fractions import Fraction as F
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody import unseal_new
from .custody_new import derive_recipient
from .owner_frozen_risk_decimal_oracle import blob
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_frozen_lifecycle_cause_readback as lifecycle

REG=Path("ops/compact-monetary-reference-20261207.json")
OUT=Path("evidence/compact-monetary-reference")
STUDY="OWNER_COMPACT_MONETARY_REFERENCE_1"
ROOT="evidence/frozen-economic-edge-capture"
MAX=2**96-1
BOUNDARY=1789344000000

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["OriginalRun"]==47706799475 and p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and len(p["Pins"])==4 and sum(x["Residuals"] for x in p["Pins"])==175,"MONEY_REFERENCE_REG")
    # Independent integer coefficient round-to-even, not an arbitrary epsilon.
    need(n(D("0.00000000000000000000000000015"))==D("0.0000000000000000000000000002") and
        n(D("0.00000000000000000000000000025"))==D("0.0000000000000000000000000002"),"MONEY_REFERENCE_ROUND")
    return p

def n(x):
    v=F(x)
    for scale in range(28,-1,-1):
        a,b=(abs(v)*10**scale).as_integer_ratio()
        q,r=divmod(a,b)
        if 2*r>b or 2*r==b and q%2:q+=1
        if q<=MAX:return D(-q if v<0 else q).scaleb(-scale)
    raise OverflowError("DECIMAL96")

def exact(v):
    v=F(v)
    return D(v.numerator)/D(v.denominator)

def restore(work,selected=None):
    p=check();work.mkdir(parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    public,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public)
    for x in p["Pins"]:
        if selected is not None and (x["Cost"],x["Book"])!=selected:continue
        c,b=x["Cost"],x["Book"];ref=x["Commit"];prefix=f"S{c}-B{b}"
        raw=original.get(ROOT+"/summary.json",ref)
        need(blob(raw)==x["SummaryBlob"],"MONEY_REFERENCE_SUMMARY")
        (work/(prefix+"-summary.json")).write_bytes(raw)
        raw=original.get(ROOT+"/protected/checkpoint-receipt.json",ref)
        need(blob(raw)==x["ReceiptBlob"],"MONEY_REFERENCE_RECEIPT")
        receipt=json.loads(raw);cipher=original.get(ROOT+"/protected/manifest.sealed",ref)
        need(original.digest(cipher)==receipt["ManifestCipherSha256"]==x["ManifestSha256"],"MONEY_REFERENCE_MANIFEST_SHA")
        m=json.loads(gzip.decompress(unseal_new(cipher,key,str(p["OriginalRun"]))))
        need(m=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"} and m["Complete"] and
            m["Study"]=="OWNER_FROZEN_ECONOMIC_EDGE_CAPTURE_1" and m["RunId"]==str(p["OriginalRun"]) and
            m["SourceSha256"]==original.SOURCE and m["ProtocolSha256"]==original.PROTOCOL and
            m["Orders"]==0 and not m["CloudActivated"],"MONEY_REFERENCE_MANIFEST")
        row=next(y for y in m["Files"] if y["Path"]=="economic-individual.json")
        need(row["Sha256"]==x["EconomicSha256"],"MONEY_REFERENCE_MEMBER")
        lifecycle.restore_file(lambda name:original.get(ROOT+"/protected/"+name,ref),row,work/(prefix+".json"),key,str(p["OriginalRun"]))

def stats(values):
    a=sorted(values)
    return dict(N=len(a),Positive=sum(x>0 for x in a),Negative=sum(x<0 for x in a),Zero=sum(x==0 for x in a),
        SignedSum=sum(a,D(0)),AbsoluteSum=sum(map(abs,a),D(0)),MaximumAbsolute=max(map(abs,a),default=D(0)),
        Minimum=min(a,default=None),Maximum=max(a,default=None),
        MagnitudeDecades=dict(Counter(str(abs(x).adjusted()) for x in a if x)))

def fee(q,u,side):
    rate=q.get("SellFeePerUnit") if side<0 else None
    if rate is None:rate=q["ExitFeePerUnit"]
    return n(max(n(F(rate)*F(u)),q["ExitFeeFloor"]))

def audit(private,summary,pin):
    rows={r["PositionId"]:r for r in private["Episodes"]}
    fragments=private["FragmentWitnesses"]
    residuals={r["EventId"]:r for r in private["Residuals"]}
    need(len(residuals)==pin["Residuals"] and len(rows)==summary["Economics"]["Closed"] and
        len(fragments)==summary["Accounting"]["OriginalFragments"] and
        all(r["Field"]=="CONVERTED_VS_COMPONENT_BRIDGE" for r in residuals.values()),"MONEY_REFERENCE_ROSTER")
    counts=Counter();classes=defaultdict(list);differences=defaultdict(list);episode_delta=defaultdict(D);detail=[]
    by=defaultdict(list)
    for w in fragments:by[w["PositionId"]].append(w)
    margin_ms=D(0);unit_ms=D(0);clock_delta=defaultdict(D)
    for pid,ws in by.items():
        row=rows[pid];remaining=D(row["Units"]);entry=ws[0]["EntryQuote"];side=row["Side"]
        fee_remaining=fee(entry,remaining,side)
        initial_margin=remaining*entry["MarginPerUnit"]
        clock_delta[row["OpenAt"]]+=initial_margin
        for w in sorted(ws,key=lambda x:x["At"]):
            o=w["Original"];f=w["ExitFill"];q=w["ExitQuote"];e=w["EntryQuote"]
            u=D(o["Units"]);s=D(f["Side"]);es=D(f["SlippagePerSide"]);xs=f.get("ObservedExitSlippagePerSide")
            if xs is None:xs=es
            need(0<u<=remaining and e==entry and s==side and f["Units"]==u and f["At"]==w["At"],"MONEY_REFERENCE_IDENTITY")
            entry_px=F(e["Ask"] if s>0 else e["Bid"])+F(s)*F(es)
            exit_px=F(q["Bid"] if s>0 else q["Ask"])-F(s)*F(xs)
            # Pure rational identity, independent of System.Decimal operation order.
            movement=F(s)*F(u)*(exit_px-entry_px)
            rate=F(q["EurCredit"] if movement>=0 else q["EurDebit"])
            reference=(F(q["EurCredit"])+F(q["EurDebit"]))/2
            gross=F(s)*F(u)*((F(q["Bid"])+F(q["Ask"]))/2-(F(e["Bid"])+F(e["Ask"]))/2)*reference
            spread=F(u)*(F(e["Ask"])-F(e["Bid"])+F(q["Ask"])-F(q["Bid"]))/2*reference
            slip=F(u)*(F(es)+F(xs))*reference
            conv=abs(movement)*(F(q["EurDebit"])-F(q["EurCredit"]))/2
            need(gross-spread-slip-conv==movement*rate and conv>=0,"MONEY_REFERENCE_RATIONAL_IDENTITY")
            # Emulate decimal96 from explicit serialized operands. Record all
            # mismatches; do not make reproduction an acceptance assumption.
            def add(a,b):return n(F(a)+F(b))
            def sub(a,b):return n(F(a)-F(b))
            def mul(a,b):return n(F(a)*F(b))
            def div(a,b):return n(F(a)/F(b))
            ref=div(add(q["EurCredit"],q["EurDebit"]),2)
            emid=div(add(e["Bid"],e["Ask"]),2)
            xmid=div(add(q["Bid"],q["Ask"]),2)
            ng=mul(mul(mul(s,u),sub(xmid,emid)),ref)
            width=add(sub(e["Ask"],e["Bid"]),sub(q["Ask"],q["Bid"]))
            ns=mul(div(mul(u,width),2),ref)
            nl=mul(mul(u,add(es,xs)),ref)
            nm=mul(mul(s,u),sub(f["ExecutionPrice"],n(entry_px)))
            nc=mul(nm,q["EurCredit"] if nm>=0 else q["EurDebit"])
            before_conversion=sub(sub(o["GrossEur"],o["SpreadEur"]),o["SlippageEur"])
            raw=sub(before_conversion,w["Converted"])
            expected_bridge=sub(before_conversion,o["ConversionEur"])
            delta=sub(w["Converted"],expected_bridge)
            allocated=mul(fee_remaining,div(u,remaining))
            exit_fee=fee(q,u,-side)
            comparisons={"ExitPrice":(n(exit_px),f["ExecutionPrice"]),"Gross":(ng,o["GrossEur"]),"Spread":(ns,o["SpreadEur"]),
                "Slippage":(nl,o["SlippageEur"]),"Converted":(nc,w["Converted"]),"ConversionClamp":(max(D(0),raw),o["ConversionEur"]),
                "Bridge":(delta,w["ComponentResidual"]),"EntryFeeAllocation":(allocated,w["EntryFeeAllocated"]),
                "ExitFee":(exit_fee,f["FeeEur"]),"Net":(add(sub(sub(w["Converted"],w["EntryFeeAllocated"]),f["FeeEur"]),w["FinancingAllocated"]),o["NetEur"])}
            for k,(a,b) in comparisons.items():
                counts[k+"/checked"]+=1
                if a!=b:counts[k+"/mismatch"]+=1;differences[k].append(D(a)-D(b))
            for k,a,b in (("Gross",o["GrossEur"],gross),("Spread",o["SpreadEur"],spread),("Slippage",o["SlippageEur"],slip),
                ("Conversion",o["ConversionEur"],conv),("Converted",w["Converted"],movement*rate)):
                differences["ExactRational/"+k].append(exact(F(a)-b))
            if w["ComponentResidual"]!=0:
                need(w["EventId"] in residuals and residuals[w["EventId"]]["Delta"]==w["ComponentResidual"],"MONEY_REFERENCE_RESIDUAL_BINDING")
                classification=("NEGATIVE_RAW_CLAMP" if raw<0 and comparisons["ConversionClamp"][0]==o["ConversionEur"] and delta==w["ComponentResidual"] else
                    "REPRESENTATION_REGROUPING" if raw>=0 and comparisons["ConversionClamp"][0]==o["ConversionEur"] and delta==w["ComponentResidual"] else "UNEXPLAINED")
                classes[classification].append(D(w["ComponentResidual"]));episode_delta[pid]+=D(w["ComponentResidual"])
                detail.append(dict(EventId=w["EventId"],PositionId=pid,RawNativeReference=raw,ConversionExactRational=exact(conv),
                    Recorded=w["ComponentResidual"],Classification=classification,Comparisons={k:[a,b] for k,(a,b) in comparisons.items()}))
            fee_remaining=n(F(fee_remaining)-F(w["EntryFeeAllocated"]))
            remaining-=u
            margin_ms+=u*e["MarginPerUnit"]*(w["At"]-row["OpenAt"]);unit_ms+=u*(w["At"]-row["OpenAt"])
            clock_delta[w["At"]]-=u*e["MarginPerUnit"]
        need(remaining==0,"MONEY_REFERENCE_FINAL_VOLUME")
    need(len(detail)==pin["Residuals"],"MONEY_REFERENCE_RESIDUAL_COUNT")
    held=peak=D(0)
    for at,v in sorted(clock_delta.items()):held+=v;peak=max(peak,held)
    need(held==0,"MONEY_REFERENCE_MARGIN_ROSTER")
    cohorts=defaultdict(list)
    for r in rows.values():
        ad=r["OpenAt"]-r["FillDelay"]
        cohorts["EARLY_DECISION" if ad<BOUNDARY else "LATER_DECISION"].append(r)
        if ad<BOUNDARY<=r["CloseAt"]:cohorts["CROSSES_DECISION_CLOSE_BOUNDARY"].append(r)
    def agg(a):return dict(N=len(a),Gross=sum((r["Gross"] for r in a),D(0)),Net=sum((r["Net"] for r in a if r["Net"] is not None),D(0)))
    # Engine MFE is executable price P/L before exit fee; joint MFE is
    # a different sampled convention. Never present either as realizable NET.
    path=[r for r in rows.values() if r["JointMarkComplete"] and not r["UnknownPath"] and not r["Partial"] and r["JointMfe"] is not None and r["JointMfe"]>0]
    groups={str(q):dict(N=len(a),Gross=sum((r["Gross"] for r in a),D(0)),Mfe=sum((r["JointMfe"] for r in a),D(0)),
        RatioOfSums=sum((r["Gross"] for r in a),D(0))/sum((r["JointMfe"] for r in a),D(0)) if a else None)
        for q in (D(0),D(".01"),D(".1"),D(".5")) for a in [[r for r in path if r["JointMfe"]>q]]}
    labels=private["ManagementRecovered"];need(len(labels)==summary["Management"]["KnownRemaining"],"MONEY_REFERENCE_MANAGEMENT")
    report=dict(Id=summary["Id"],Cost=summary["Cost"],Fragments=len(fragments),Episodes=len(rows),Residuals=stats([D(x["Recorded"]) for x in detail]),
        Classes={k:stats(v) for k,v in classes.items()},ArithmeticComparisons=dict(counts),ArithmeticDifferences={k:stats(v) for k,v in differences.items()},
        HypotheticalComponentOnlyEpisodeNetSignChanges=sum((rows[p]["Net"]>0)!=((rows[p]["Net"]-d)>0) for p,d in episode_delta.items()),
        HypotheticalComponentOnlyRiskOverrunChanges=sum((-rows[p]["Net"]>rows[p]["Risk"])!=(-(rows[p]["Net"]-d)>rows[p]["Risk"]) for p,d in episode_delta.items() if rows[p]["Risk"] is not None),
        NativeCashFormulaUsesConverted=True,AdmissionThresholdImpactCertified=False,HistoricalTariffCertified=False,
        DecisionClockCohorts={k:agg(v) for k,v in cohorts.items()},MixedConventionCaptureSensitivity=groups,ExecutableNetCaptureCertified=False,
        EntryMarginEurHours=margin_ms/D(3600000),EntryMarginPeakSimultaneousEur=peak,UnitHours=unit_ms/D(3600000),
        NetPerEntryMarginEurHour=sum((r["Net"] for r in rows.values() if r["Net"] is not None),D(0))/(margin_ms/D(3600000)) if margin_ms>0 else None,
        ActualReservedCapitalAndOpportunityCostCertified=False,
        RecoveredLabels=len(labels),DistinctLabelEpisodes=len({x["EpisodeId"] for x in labels}),DistinctDecisionDays=len({x["At"]//86400000 for x in labels}),
        DistinctEpisodeDays=len({(x["EpisodeId"],x["At"]//86400000) for x in labels}),OverlappingAfterFirstReceipt=len(labels)-len({x["EpisodeId"] for x in labels}))
    return report,detail

def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"MONEY_REFERENCE_NO_CREDENTIALS")
    reports=[];details=[]
    with localcontext() as c:
        c.prec=140;c.rounding=ROUND_HALF_EVEN
        for x in p["Pins"]:
            prefix=f"S{x['Cost']}-B{x['Book']}";f=work/(prefix+".json")
            need(sha(f)==x["EconomicSha256"],"MONEY_REFERENCE_PRIVATE_SHA")
            report,detail=audit(read(f),read(work/(prefix+"-summary.json")),x)
            reports.append(report);details.append(dict(Cost=x["Cost"],Book=x["Book"],Rows=detail))
    OUT.mkdir(parents=True,exist_ok=True)
    file=work/"residual-reference.json";write(file,details)
    m=seal_files([(file,Path("residual-reference.json"))],OUT/"protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    write(OUT/"summary.json",dict(Study=STUDY,Binding=p,Reports=reports,ProtectedResidualSha256=m["Files"][0]["Sha256"],
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore(v.work)
    else:evaluate(v.work)
