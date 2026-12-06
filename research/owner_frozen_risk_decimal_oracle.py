"""Native decimal reproduction of the failed immutable readback; protected operands never leave custody in plaintext."""
import argparse,hashlib,json,os,subprocess
from collections import Counter
from decimal import Decimal as D, localcontext, ROUND_HALF_EVEN
from pathlib import Path
from .decode import need
from . import owner_frozen_risk_equity_stage_readback as original
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import seal_files
from .custody_new import derive_recipient

STUDY="OWNER_FROZEN_RISK_DECIMAL_ORACLE_2"
REV="c3479505d58a8c1cd849a5d480f84a28924c802b"
GENERATOR="e7c26b34617466efc06eb3b937630a03ea17e5cd"
GENERATOR_PATH="src/Mxm.Replay/IntegratedEconomicReplay.EurStudyEvidence.cs"
OUT=Path("evidence/frozen-risk-decimal-oracle")
def decimal_value(v):return None if v is None else D(v)
def blob(raw):return hashlib.sha1(("blob "+str(len(raw))+"\0").encode()+raw).hexdigest()
def restore(work,cost):
    original.restore(work,cost)
    ref=original.PINS[cost][0]
    root=f"evidence/independent-net-component-S{cost}"
    revision=original.get(root+"/revision.txt",ref)
    need(revision.decode().strip()==REV,"RISK_ORIGINAL_GENERATOR_REVISION")
    raw=original.get(GENERATOR_PATH,REV)
    need(blob(raw)==GENERATOR and b"Math.Max(0m,-n-entry.ReservedRiskEur)" in raw,"RISK_ORIGINAL_GENERATOR_BINDING")
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    (work/"recipient.pem").write_bytes(public)
def exact_overrun(net,risk):
    return None if net is None or risk is None else max(D(0),-D(net)-D(risk))
def check():
    n=D("-7.1234567890123456789012345678");r=D(1)
    with localcontext() as c:
        c.prec=28;c.rounding=ROUND_HALF_EVEN
        old=original.overrun(dict(NetEur=n,ReservedRiskAtFillEur=r))
    with localcontext() as c:
        c.prec=100
        expected=D("6.1234567890123456789012345678")
        need(exact_overrun(n,r)==expected and old!=expected,"RISK_DECIMAL_CONTEXT_REGRESSION")
        need(exact_overrun(None,r) is None and exact_overrun(-3,4)==0,"RISK_NULL_ZERO_REGRESSION")
def evaluate(work,cost,dll):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"RISK_ORACLE_NO_CREDENTIALS")
    ref,resultsha,manifestsha,counts,n=original.PINS[cost]
    path=work/"result.json"
    need(original.digest(path.read_bytes())==resultsha,"RISK_ORACLE_RESULT_SHA")
    d=read(path);summary=read(work/"summary.json");stage=read(work/"component-stage-evidence.json")
    need(d["Study"]==summary["Study"]==stage["Study"]==original.STUDY and summary["Cost"]==cost and
         d["SourceSha256"]==original.SOURCE and d["ProtocolSha256"]==original.PROTOCOL and d["SharedCapitalEur"]==300 and
         d["Stress"]==D(cost)/2 and d["Orders"]==stage["Orders"]==0 and not d["CloudActivated"] and
         not stage["CloudActivated"],"RISK_ORACLE_SCOPE")
    native=work/"native-oracle.json"
    subprocess.run(["dotnet",str(dll),str(path),str(native)],check=True)
    records=read(native)
    by={(x["Book"],x["Index"]):x for x in records}
    need(len(by)==len(records),"RISK_ORACLE_DUPLICATE")
    reports=[];private=[];first=None;identities={};classification=Counter();seen=0
    with localcontext() as c:
        c.prec=100;c.rounding=ROUND_HALF_EVEN
        for book in d["CommonBooks"]:
            name=book["Id"]
            if name not in original.BOOKS:continue
            details=book["Details"]
            ads={a["PositionId"]:a for a in details["Admissions"]}
            rows=details["Episodes"]
            need(len(ads)==len(details["Admissions"]) and len({e["PositionId"] for e in rows})==len(rows),"RISK_ORACLE_IDENTITIES")
            losses=[];reasons=Counter()
            for index,e in enumerate(rows):
                o=by[name,index];seen+=1
                need(o["PositionId"]==e["PositionId"],"RISK_ORACLE_EPISODE_ORDER")
                net,risk,stored=(e[k] for k in ("NetEur","ReservedRiskAtFillEur","LossBeyondReserveEur"))
                with localcontext() as old_context:
                    old_context.prec=28;old_context.rounding=ROUND_HALF_EVEN
                    old=original.overrun(e)
                exact=exact_overrun(net,risk);actual=decimal_value(o["Native"])
                parsed=all(decimal_value(o[k])==v for k,v in (("Net",net),("Reserve",risk),("Stored",stored)))
                if not parsed:reason="NATIVE_PARSE_MISMATCH"
                elif actual!=stored or not o["NativeMatches"]:reason="NATIVE_ORIGINAL_MISMATCH"
                elif old!=stored and exact==stored:reason="PYTHON_CONTEXT_28_ONLY"
                elif old!=stored and exact!=stored:reason="NATIVE_DECIMAL_REPRESENTATION_AND_PYTHON_CONTEXT"
                elif exact!=stored:reason="NATIVE_DECIMAL_REPRESENTATION"
                else:reason="EXACT_MATCH"
                reasons[reason]+=1;classification[reason]+=1
                if old!=stored or not parsed or actual!=stored:
                    witness=dict(Oracle=o,PythonContext28=old,ExactArithmetic100=exact,Classification=reason)
                    if first is None:first=witness
                    private.append(witness)
                if stored is None or stored<=0:continue
                a=ads[e["PositionId"]]
                need(a["Symbol"]==e["Symbol"] and a["Side"]==e["Side"] and a["FillAt"]==e["OpenAt"] and
                     a["DecisionAt"]<=e["OpenAt"]<=e["CloseAt"]<=e["ReconciledAt"],"RISK_ORACLE_ADMISSION_BINDING")
                base=-D(e["GrossEur"])-D(risk)
                costs=decimal_value(e["ExplicitExecutionCostsEur"])
                fin=decimal_value(e["ReconciledFinancingEur"])
                total=base+costs-fin if costs is not None and fin is not None else None
                loss=dict(Episode=e,Admission=a,Oracle=o,Classification=reason,
                    AdmissionRiskEur=e["ReservedRiskAtAdmissionEur"],FillRiskEur=risk,
                    AdmissionUnits=a["Units"],FillUnits=e["Units"],VolumeChange=e["Units"]-a["Units"],
                    GrossLossLessFillReserveEur=base,ExplicitCostsEur=costs,FinancingDebitArithmeticResidualEur=-fin if fin is not None else None,
                    SignedOverrunArithmeticEur=total,StoredOverrunEur=stored,
                    ArithmeticRepresentationResidualEur=stored-total if total is not None else None,
                    StopEvidence=e.get("StopExecution"),GapSlippageConversionEurSeparatelyKnown=False,
                    CausalAttributionCertified=False)
                losses.append(loss)
                identity=(e["Symbol"],e["Family"],e["Side"],a["DecisionAt"],e["OpenAt"],e["CloseAt"],e["Units"])
                identities.setdefault(identity,[]).append(name)
            unknown=[x for x in details["EquityPath"] if x["EquityEur"] is None]
            funding_unknown=sum((x.get("FundingWindowsWithoutCeiling") or 0)>0 for x in unknown)
            expected=counts[original.BOOKS.index(name)]
            def aggregate(key):
                vals=[x[key] for x in losses if x[key] is not None]
                return dict(Known=len(vals),Sum=sum(vals,D(0)))
            reports.append(dict(Id=name,EpisodeCount=len(rows),LossOccurrences=len(losses),ExpectedOccurrences=expected,
                OriginalSummaryOccurrences=summary["Books"][name]["Result"]["BeyondFillRisk"],
                ParityClasses=dict(reasons),UnknownNetOrRisk=sum(e["NetEur"] is None or e["ReservedRiskAtFillEur"] is None for e in rows),
                Aggregates={k:aggregate(k) for k in ("AdmissionRiskEur","FillRiskEur","GrossLossLessFillReserveEur","ExplicitCostsEur","FinancingDebitArithmeticResidualEur","StoredOverrunEur","ArithmeticRepresentationResidualEur")},
                StopsPresent=sum(x["StopEvidence"] is not None for x in losses),
                UnknownEquityRows=len(unknown),UnknownEquityWithUnboundedFunding=funding_unknown,
                UnknownEquityOtherOrUnspecified=len(unknown)-funding_unknown,EquityRecovered=0,GlobalDrawdownCertified=False,
                PrivateLosses=losses))
    need(len(reports)==2 and seen==len(records),"RISK_ORACLE_ROSTER")
    OUT.mkdir(parents=True,exist_ok=True)
    p=work/"protected-witness.json"
    write(p,dict(Study=STUDY,OriginalResultSha256=resultsha,FirstFailedOriginalPythonComparison=first,
        Mismatches=private,Books=reports))
    sealed=seal_files([(p,Path("witness.json"))],OUT/f"S{cost}-protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    count_ok=all(b["LossOccurrences"]==b["ExpectedOccurrences"]==b["OriginalSummaryOccurrences"] for b in reports)
    parity_ok=not(classification["NATIVE_PARSE_MISMATCH"] or classification["NATIVE_ORIGINAL_MISMATCH"])
    write(OUT/f"S{cost}.json",dict(Study=STUDY,OriginalRun=original.RUN,OriginalGeneratorRevision=REV,OriginalGeneratorBlob=GENERATOR,
        OriginalResultSha256=resultsha,NativeOracleAllOriginalValuesMatch=parity_ok,OriginalCountMatches=count_ok,
        FirstOriginalPythonMismatchPreserved=first is not None,ProtectedWitnessSha256=sealed["Files"][0]["Sha256"],
        PythonContextPrecision=28,PythonExactDiagnosticPrecision=100,PythonRounding="ROUND_HALF_EVEN",
        ParityClasses=dict(classification),Books=[{k:v for k,v in b.items() if k!="PrivateLosses"} for b in reports],
        Occurrences=sum(b["LossOccurrences"] for b in reports),DistinctExactDescriptiveKeys=len(identities),
        MatchedAcrossBooks=sum(len(x)>1 for x in identities.values()),StageEvidence=original.stages(stage),
        CausalRiskAttributionCertified=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
def verify():
    rows=[read(OUT/f"S{cost}.json") for cost in (0,2)]
    need(all(x["NativeOracleAllOriginalValuesMatch"] and x["OriginalCountMatches"] for x in rows) and
         sum(x["Occurrences"] for x in rows)==17,"RISK_AUTHENTIC_NATIVE_PARITY_OR_COUNT")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","restore","evaluate","verify"]);p.add_argument("--work",type=Path);p.add_argument("--cost",type=int,choices=[0,2]);p.add_argument("--dll",type=Path);a=p.parse_args()
    check()
    if a.stage=="restore":restore(a.work,a.cost)
    elif a.stage=="evaluate":evaluate(a.work,a.cost,a.dll)
    elif a.stage=="verify":verify()
