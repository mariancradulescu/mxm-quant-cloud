"""Merge original known model equity and accepted conditional recoveries in exact time order."""
import argparse,os
from decimal import Decimal as D,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_eq_alternate_monetary_restatement as alt
STUDY="OWNER_EQ_CHRONOLOGICAL_UNION_1"
REG=Path("ops/eq-chronological-union-20261207.json")
OUT=Path("evidence/eq-chronological-union")
def path_stats(rows):
    peak=D(300);peak_at=None;worst=D(0);pair=None;known=0;unknown=0
    with localcontext() as ctx:
        ctx.prec=50
        for t,v in rows:
            if v is None:unknown+=1;continue
            known+=1
            if v>peak:peak=v;peak_at=t
            dd=(peak-v)/peak
            if dd>worst:worst=dd;pair=(peak_at,t)
    return dict(Known=known,Unknown=unknown,KnownSampledPeak=peak,KnownSampledDrawdown=worst,
        PeakAt=peak_at,WorstPeakTroughPair=pair)
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["PriorRun"]==47758195831 and p["OriginalUnknown"]==17830 and
        p["ConditionalRecovered"]==16670 and p["Remaining"]==1160 and p["Orders"]==0 and
        not p["CloudActivated"] and not p["GlobalDrawdownCertified"],"EQ_UNION_REGISTRATION")
    x=path_stats([(1,D(300)),(2,None),(3,D(330)),(4,D(270))])
    need(x["KnownSampledPeak"]==330 and x["Unknown"]==1 and x["WorstPeakTroughPair"]==(3,4) and
        D(".1818")<x["KnownSampledDrawdown"]<D(".1819"),"EQ_UNION_LITERAL")
    return p
def restore(work):
    p=check();work.mkdir(parents=True,exist_ok=False)
    for c in (0,2):original.restore(work/f"S{c}",c)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    d=alt.restore_member(work,"evidence/eq-conversion-dependency",p["PriorCommit"],p["PriorRun"],"OWNER_EQ_CONVERSION_DEPENDENCY_1",
        p["SummaryBlob"],p["ReceiptBlob"],p["ManifestSha256"],p["WitnessSha256"],
        "conditional-equity-witnesses.json","accepted.json",key)
    need(d["PriorPreservationGate"] and d["PriorConditionalMissing"]==d["PriorConditionalChanged"]==0 and
        d["PriorConditionalPreserved"]+d["AdditionalConditionalAccepted"]==p["ConditionalRecovered"] and
        d["RemainingUnknown"]==p["Remaining"],"EQ_UNION_ACCEPTED")
    write(work/"accepted-summary.json",d)
    public,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public)
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EQ_UNION_NO_CREDENTIALS")
    need(sha(work/"accepted.json")==p["WitnessSha256"],"EQ_UNION_WITNESS")
    recovered=read(work/"accepted.json");by={(x["Cost"],x["Id"],x["At"]):x for x in recovered}
    need(len(recovered)==len(by)==p["ConditionalRecovered"],"EQ_UNION_UNIQUE_RECOVERIES")
    prior=read(work/"accepted-summary.json")
    reports=[];used=set();private=[]
    for cost in (0,2):
        root=work/f"S{cost}";ref,resultsha,manifestsha,counts,n=original.PINS[cost]
        need(sha(root/"result.json")==resultsha,"EQ_UNION_ORIGINAL_SHA")
        d=read(root/"result.json")
        need(d["SourceSha256"]==original.SOURCE and d["ProtocolSha256"]==original.PROTOCOL and
            d["Orders"]==0 and not d["CloudActivated"] and d["SharedCapitalEur"]==300,"EQ_UNION_ORIGINAL_SCOPE")
        for book in d["CommonBooks"]:
            name=book["Id"]
            if name not in original.BOOKS:continue
            eq=book["Details"]["EquityPath"]
            need(all(a["At"]<b["At"] for a,b in zip(eq,eq[1:])),"EQ_UNION_ORIGINAL_CLOCK_ORDER")
            old=[(x["At"],x["EquityEur"]) for x in eq]
            merged=[];rows=[]
            for x in eq:
                k=(cost,name,x["At"]);oldv=x["EquityEur"];v=oldv;status="ORIGINAL_KNOWN" if oldv is not None else "UNKNOWN"
                if k in by:
                    w=by[k]
                    need(oldv is None and x["CashEur"]==w["CashEur"] and
                        w["FundingCeilingEur"]>=0 and not w["ExecutionCertified"],"EQ_UNION_CASH_OR_SCOPE")
                    with localcontext() as ctx:
                        ctx.prec=60
                        need(w["RawLiquidationEur"]-w["FundingCeilingEur"]==w["ConditionalEquityEur"],"EQ_UNION_CASH_BRIDGE")
                    v=w["ConditionalEquityEur"];status="RECOVERED_CONDITIONAL";used.add(k)
                merged.append((x["At"],v));rows.append(dict(At=x["At"],CashEur=x["CashEur"],EquityEur=v,Status=status))
            b0=path_stats(old);b1=path_stats(merged);expected=next(x for x in prior["NativeReports"] if x["Cost"]==cost and x["Id"]==name)
            need(b0["Unknown"]==expected["Requested"] and b1["Unknown"]==expected["RemainingUnknown"] and
                b1["Known"]-b0["Known"]==expected["RecoveredConditionalModelEquity"] and b1["KnownSampledPeak"]>=b0["KnownSampledPeak"] and
                b1["KnownSampledDrawdown"]>=b0["KnownSampledDrawdown"],"EQ_UNION_COUNT_OR_MONOTONIC")
            reports.append(dict(Cost=cost,Id=name,Original=b0,Union=b1,Recovered=b1["Known"]-b0["Known"],
                GlobalDrawdownCertified=False,ExecutableLiquidityCertified=False,UnknownPeakUpperBound=None,
                AllValuesAreOriginalOrAcceptedConditional=True))
            private.append(dict(Cost=cost,Id=name,Rows=rows))
    need(len(reports)==4 and used==set(by) and sum(x["Union"]["Unknown"] for x in reports)==p["Remaining"],"EQ_UNION_TOTAL")
    OUT.mkdir(parents=True,exist_ok=True);target=work/"timeline.json";write(target,private)
    m=seal_files([(target,Path("chronological-union.json"))],OUT/"protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    write(OUT/"summary.json",dict(Study=STUDY,Registration=p,Reports=reports,
        ProtectedWitnessSha256=m["Files"][0]["Sha256"],OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,
        CloudActivated=False,GlobalDrawdownCertified=False,IndependentConfirmation=False,
        SampledConditionalDrawdownIsNotGlobalDrawdown=True,NoUnknownValueImputed=True))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore(v.work)
    else:evaluate(v.work)
