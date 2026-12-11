"""Verify conserved original/candidate books and their actual risk authority.
No source restore, forecast training, policy execution or rewrite of originals.
"""
import argparse,collections,os,subprocess
from decimal import Decimal as D
from pathlib import Path
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/context-peak-result-readback-20261211.json")
OUT=Path("evidence/context-peak-result-readback")
POLICY="CONTEXT_EXPANDING_REGIME_UTILITY_RISK"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_CONTEXT_PEAK_RESULT_READBACK_1" and
        [p[k]["Id"] for k in ("Original","Candidate")]==[16501091206,16506328329] and
        p["ExpectedMatchedScores"]==[21456,41290] and p["Sources"]==["CURRENT_EXPOSED","EARLIER_13W_EXPOSED"] and
        p["Costs"]==[0,2] and p["PolicyEvaluations"]==p["NewBrokerRequests"]==p["Orders"]==0 and
        not any(p[k] for k in ("OriginalResultsRewritten","CloudActivated","ContinuousDrawdownCertified","IndependentConfirmation")),
        "PEAK_READBACK_REGISTRATION")
    return p
def close(a,b):return abs(a-b)<D(".000000000001")
def money(book):
    fills={x["Id"]:x for x in book["Fills"] if x["Kind"]=="OPEN_FILL"}
    values=collections.defaultdict(lambda:D(0));by_symbol=collections.defaultdict(lambda:D(0))
    for row in book["Closed"]:
        f=fills[row["PositionId"]];parts=f["Id"].split("/");h=parts[-1]
        need(len(parts)==5 and h in ("H1","H2") and parts[-2]==row["Symbol"] and
            int(parts[2])==f["RequestedAt"] and f["Side"] in (-1,1),"PEAK_READBACK_PHYSICAL_ORIGIN")
        key=(f["RequestedAt"],row["Symbol"],h,f["Side"])
        values[key]+=row["NetEur"];by_symbol[row["Symbol"]]+=row["NetEur"]
    return dict(values),dict(by_symbol)
def risk_authority(book):
    missing=bounded_missing=incomplete_supported=known=admitted=0;last_observed=D(300);historical_gap=False
    for row in book["Curve"]:
        e=row["PeakEvidence"];peak=row["RiskBudgetPeakEur"];eq=row["ConditionalEquityEur"]
        need(not historical_gap or e["MissingSampledHistory"],"PEAK_READBACK_MISSING_HISTORY_CLEARED")
        historical_gap |= e["MissingSampledHistory"]
        need(e["ObservedFinalizedPeakEur"]>=last_observed,"PEAK_READBACK_OBSERVED_PEAK_RESET")
        last_observed=e["ObservedFinalizedPeakEur"]
        if eq is None:
            missing+=1
            need(peak is None and e["MissingSampledHistory"],"PEAK_READBACK_UNKNOWN_NEVER_ZERO")
            if not e["UnboundedExposedInterval"] and row["ConditionalIntervalPeak"] is not None:bounded_missing+=1
        else:
            upper=e["DemonstrableContinuousUpperEur"]
            expected=max(upper,row.get("RetainedUnderwritingPeakFloorEur") or D(0)) if upper is not None else None
            need(peak==expected,"PEAK_READBACK_ACTUAL_CURVE_UPPER_AUTHORITY")
            if peak is not None:
                need(peak>=max(eq,last_observed),"PEAK_READBACK_CONSERVATIVE_CURVE_UPPER")
                known+=1;incomplete_supported+=int(e["MissingSampledHistory"])
    for d in book["Decisions"]:
        e=d["PeakEvidenceBefore"];peak=d["RiskBudgetPeakBefore"];eq=d["ConditionalEquityBefore"]
        if peak is not None:
            need(e["DemonstrableContinuousUpperEur"] is not None and peak>=e["DemonstrableContinuousUpperEur"] and
                peak>=e["ObservedFinalizedPeakEur"],"PEAK_READBACK_ACTUAL_ADMISSION_UPPER_AUTHORITY")
        if d["Admitted"]:
            need(eq is not None and peak is not None and d["RiskHeadroomBefore"] is not None and
                close(d["RiskHeadroomBefore"],eq-D(".70")*peak) and
                d["RiskBefore"]+d["ReservedRisk"]<d["RiskHeadroomBefore"],"PEAK_READBACK_ADMISSION_RESERVE_GATE")
            admitted+=1
    return dict(CurveRiskPeaksVerified=known,AdmittedRiskBudgetsVerified=admitted,UnknownEquityClocks=missing,
        MissingPointsWithCoveredInterval=bounded_missing,IncompleteSampledHistoryWithSupportedPeak=incomplete_supported,
        MissingSampledHistoryNeverCleared=True,ObservedPeakNeverReset=True,ActualConditionalUpperAuthorityVerified=True)
def verify(work):
    p=check();need(os.environ.get("GITHUB_REF")=="refs/heads/main" and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and not any(os.environ.get(k) for k in
        ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),
        "PEAK_READBACK_NO_CREDENTIAL_OR_BROKER")
    work.mkdir(parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False);summaries={};receipts=[]
    for key in ("Original","Candidate"):
        pin=p[key];folder=work/key;verified_download(pin["Id"],pin["Run"],pin["Sha256"],folder)
        members=(folder/"SHA256SUMS").read_text().splitlines()
        need(len(members)==p["OriginalMembersPerArchive"],"PEAK_READBACK_MANIFEST_ROSTER")
        subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=folder,stdout=subprocess.DEVNULL,check=True)
        summaries[key]=read(folder/"summary.json")
        need(summaries[key]["ManifestSha256"]==pin["ManifestSha256"],"PEAK_READBACK_MANIFEST_IDENTITY")
        receipts.append(dict(Role=key,**pin,MembersVerified=len(members),SummarySha256=sha(folder/"summary.json")))
    need([s["FrozenContextScoresMatched"] for s in summaries["Candidate"]["Sources"]]==p["ExpectedMatchedScores"] and
        all(s["FrozenContextForecastsExact"] for s in summaries["Candidate"]["Sources"]),"PEAK_READBACK_FROZEN_SCORES")
    rows=[]
    for label in p["Sources"]:
        before_source=next(s for s in summaries["Original"]["Sources"] if s["Source"]==label)
        after_source=next(s for s in summaries["Candidate"]["Sources"] if s["Source"]==label)
        for policy in ("CONTEXT_EXPANDING_FLAT_UTILITY_RISK",POLICY):
            for cost in p["Costs"]:
                name="book-"+policy+"-S"+str(cost)+".json"
                b=read(work/"Original"/label/name);a=read(work/"Candidate"/label/name)
                need(a["ConditionalObservedPeakBoundEnabled"] and a["Policy"]==b["Policy"]==policy and
                    a["Cost"]==b["Cost"]==cost,"PEAK_READBACK_BOOK_SCOPE")
                bp=next(x for x in before_source["Books"]["Policies"] if x["Policy"]==policy and x["Cost"]==cost)
                ap=next(x for x in after_source["Books"]["Policies"] if x["Policy"]==policy and x["Cost"]==cost)
                old,symbol_old=money(b);new,symbol_new=money(a);common=set(old)&set(new)
                delta=sum((new[x]-old[x] for x in common),D(0))
                removed=sum((old[x] for x in set(old)-set(new)),D(0))
                added=sum((new[x] for x in set(new)-set(old)),D(0))
                need(close(sum(old.values()),bp["ClosedNet"]) and close(sum(new.values()),ap["ClosedNet"]) and
                    close(ap["ClosedNet"]-bp["ClosedNet"],delta-removed+added),"PEAK_READBACK_EXACT_ECONOMIC_RECONCILIATION")
                evidence=risk_authority(a);original_refusals=[];counts=collections.Counter();gap=None
                if label=="CURRENT_EXPOSED" and policy==POLICY:
                    original_refusals=[d for d in b["Decisions"] if d["Reason"]=="COMMON_SAMPLED_DRAWDOWN_OR_EMPIRICAL_RISK_BUFFER"]
                    need(len(original_refusals)==41,"PEAK_READBACK_ORIGINAL_REFUSAL_ROSTER")
                    decisions={(d["At"],d["Symbol"],d["H"]):d for d in a["Decisions"]}
                    for d in original_refusals:
                        current=decisions.get((d["At"],d["Symbol"],d["H"]))
                        counts["NO_MATCHING_DECISION" if current is None else current["Reason"]]+=1
                    gap=next(x for x in a["Curve"] if x["At"]==p["WitnessAt"])
                    need(gap["ConditionalEquityEur"] is None and gap["PeakEvidence"]["MissingSampledHistory"] and
                        not gap["PeakEvidence"]["UnboundedExposedInterval"] and gap["ConditionalIntervalPeak"] is not None,
                        "PEAK_READBACK_ORIGINAL_GAP_NOT_IMPUTED")
                    gap={k:gap[k] for k in ("At","ConditionalEquityEur","PeakEvidence","ConditionalIntervalPeak","RiskBudgetPeakEur")}
                rows.append(dict(Source=label,Policy=policy,Cost=cost,OriginalBookSha256=sha(work/"Original"/label/name),
                    CandidateBookSha256=sha(work/"Candidate"/label/name),OriginalNet=bp["ClosedNet"],CandidateNet=ap["ClosedNet"],
                    OriginalCompleteTrips=bp["Summary"]["CompleteRoundTrips"],CandidateCompleteTrips=ap["Summary"]["CompleteRoundTrips"],
                    OriginalSampledDrawdown=bp["Summary"]["MaximumSampledDrawdown"],CandidateSampledDrawdown=ap["Summary"]["MaximumSampledDrawdown"],
                    CommonOrigins=len(common),OriginalOnlyOrigins=len(set(old)-set(new)),NewOnlyOrigins=len(set(new)-set(old)),
                    CommonNetDelta=delta,RemovedNet=removed,AdditionalNet=added,OriginalSymbolNet=symbol_old,CandidateSymbolNet=symbol_new,
                    CandidateRiskAuthority=evidence,OriginalRefusalOutcomes=dict(counts),OriginalUnknownClock=gap,
                    CompleteCalendarWeeks=sum(w["CompleteCalendarSpan"] for w in ap["ObservedIsoWeeks"]),
                    CompleteCalendarWeeksMeetingHard21=sum(w["CompleteCalendarSpan"] and w["Meets21WithoutForcing"] for w in ap["ObservedIsoWeeks"]),
                    OriginalReceiptObservedPeakOnlyLabelIncorrect=ap["CurrentLiquidationReserveUsesObservedPeakOnly"],
                    CorrectedAuthority="CONDITIONAL_SOURCE_OBSERVED_QUOTE_UPPER_MODEL_ONLY"))
    write(OUT/"summary.json",dict(Study=p["Study"],Run=os.environ["GITHUB_RUN_ID"],Revision=os.environ["GITHUB_SHA"],
        RegistrationSha256=sha(REG),OriginalArchives=receipts,Rows=rows,
        MetadataCorrection="Original candidate observed-peak-only boolean is stale; actual curve and admission upper authority verified. Original bytes remain unchanged.",
        PolicyEvaluations=0,OriginalResultsRewritten=False,NewBrokerRequests=0,Orders=0,CloudActivated=False,
        ContinuousDrawdownCertified=False,IndependentConfirmation=False))
    print("CONTEXT_PEAK_RESULT_READBACK",len(rows),"books",flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","verify"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:verify(v.work)
