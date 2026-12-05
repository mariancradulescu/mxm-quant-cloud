"""Read the pinned completed productivity study; no policy rerun, source request or custody."""
import argparse
from collections import Counter, defaultdict
from decimal import Decimal
import os
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download

REG = Path("ops/reusable-valuation-controls-20261204.json")
OUT = Path("evidence/productivity-degradation")
DAY = 86400000
ZERO = Decimal(0)
EPS = Decimal("0.00000001")

def day(at):
    return int(at) // DAY * DAY

def describe(book):
    r, d = book["Result"], book["Details"]
    episodes, admissions = d["Episodes"], d["Admissions"]
    equity, activity = d["EquityPath"], d["Activity"]
    need(r["InitialCapitalEur"] == 300 and len(episodes) == r["Closed"], "DEGRADATION_BOOK_BINDING")
    gross = sum((e["GrossEur"] for e in episodes), ZERO)
    known_net = sum((e["NetEur"] for e in episodes if e["NetEur"] is not None), ZERO)
    missing_net = sum(e["NetEur"] is None for e in episodes)
    need(abs(gross-r["ClosedGrossEur"]) < EPS and
         ((missing_net > 0 and r["ClosedNetEur"] is None) or
          (missing_net == 0 and r["ClosedNetEur"] is not None and abs(known_net-r["ClosedNetEur"]) < EPS)),
         "DEGRADATION_EPISODE_RECONCILIATION")
    need(all(a["At"] <= b["At"] for a,b in zip(equity, equity[1:])), "DEGRADATION_EQUITY_CLOCK")
    daily = defaultdict(lambda: {"Closed": 0, "ClosedGrossEur": ZERO, "NetMatured": 0,
        "MaturedNetEur": ZERO, "Requests": 0, "Fills": 0, "ActivityRows": 0,
        "ObservedOpportunities": 0, "ActivityAdmitted": 0, "CandidateDecisions": Counter(),
        "KnownMarks": 0, "UnknownMarks": 0, "SampledMaxDrawdown": None})
    for e in episodes:
        row = daily[day(e["CloseAt"])]
        row["Closed"] += 1
        row["ClosedGrossEur"] += e["GrossEur"]
        if e["NetEur"] is not None:
            need(e["ReconciledAt"] is not None and e["ReconciledAt"] >= e["CloseAt"], "DEGRADATION_NET_AVAILABLE_CLOCK")
            row = daily[day(e["ReconciledAt"])]
            row["NetMatured"] += 1
            row["MaturedNetEur"] += e["NetEur"]
    for a in admissions:
        daily[day(a["DecisionAt"])]["Requests"] += 1
        if a["FillAt"] is not None:
            need(a["FillAt"] >= a["DecisionAt"], "DEGRADATION_FILL_CLOCK")
            daily[day(a["FillAt"])]["Fills"] += 1
    for a in activity:
        row = daily[day(a["At"])]
        row["ActivityRows"] += 1
        row["ObservedOpportunities"] += a["Opportunities"]
        row["ActivityAdmitted"] += a["Admitted"]
        row["CandidateDecisions"].update(a["CandidateDecisions"])
    maxima = [q["Drawdown"] for q in equity if q["Drawdown"] is not None]
    maximum = max(maxima, default=None)
    first_max = next((q["At"] for q in equity if maximum is not None and q["Drawdown"] == maximum), None)
    for q in equity:
        row = daily[day(q["At"])]
        row["KnownMarks" if q["EquityEur"] is not None else "UnknownMarks"] += 1
        if q["Drawdown"] is not None:
            old = row["SampledMaxDrawdown"]
            row["SampledMaxDrawdown"] = q["Drawdown"] if old is None else max(old, q["Drawdown"])
    running_gross = running_net = ZERO
    rows = []
    for at, row in sorted(daily.items()):
        running_gross += row["ClosedGrossEur"]
        running_net += row["MaturedNetEur"]
        row["CandidateDecisions"] = dict(sorted(row["CandidateDecisions"].items()))
        rows.append(dict(UtcDayStart=at, **row, CumulativeClosedGrossEur=running_gross,
            CumulativeAvailableNetSubtotalEur=running_net))
    need(abs(running_gross-gross) < EPS and abs(running_net-known_net) < EPS and
        sum(row["UnknownMarks"] for row in rows) == r["UnknownEquityClocks"], "DEGRADATION_DAILY_RECONCILIATION")
    def segment(before):
        if first_max is None:
            return None
        contains = lambda at: (at < first_max) if before else (at >= first_max)
        group = [e for e in episodes if contains(e["CloseAt"])]
        group_known = [e for e in episodes if e["NetEur"] is not None and contains(e["ReconciledAt"])]
        acts = [a for a in activity if contains(a["At"])]
        decisions = Counter()
        for a in acts:
            decisions.update(a["CandidateDecisions"])
        return dict(Closed=len(group), GrossClosedEur=sum((e["GrossEur"] for e in group),ZERO),
            MaturedNetSubtotalEur=sum((e["NetEur"] for e in group_known),ZERO),
            MaturedNetEpisodes=len(group_known), Requests=sum(contains(a["DecisionAt"]) for a in admissions),
            Fills=sum(a["FillAt"] is not None and contains(a["FillAt"]) for a in admissions),
            ActivityRows=len(acts), ObservedOpportunities=sum(a["Opportunities"] for a in acts),
            ActivityAdmitted=sum(a["Admitted"] for a in acts), CandidateDecisions=dict(sorted(decisions.items())))
    return dict(Id=book["Id"], Closed=len(episodes), GrossEur=gross, NetEur=r["ClosedNetEur"],
        MissingNetEpisodes=missing_net, UnknownEquityClocks=r["UnknownEquityClocks"],
        SampledDrawdown=r["SampledDrawdown"], ExportedPathMaximumDrawdown=maximum,
        FirstObservedFinalPathMaximumAt=first_max,
        BeforeFinalMaximum=segment(True), AtOrAfterFinalMaximum=segment(False),
        ActivityRows=len(activity), AggregateNativeDecisions=r["NativeDecisions"],
        Weeks=r["Weeks"], Daily=rows)

def main(work):
    p = read(REG)
    need(p["CompletedProductivityRun"] == 47437508066 and p["Costs"] == [0,2] and
        p["SourceSha256"] == "8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4",
        "DEGRADATION_PINNED_SCOPE")
    need(not any(k in os.environ for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),
         "DEGRADATION_NO_CUSTODY_OR_BROKER_CREDENTIALS")
    work.mkdir(parents=True,exist_ok=True)
    OUT.mkdir(parents=True,exist_ok=True)
    books = []
    for s in p["CompletedProductivity"]:
        folder = work / ("S"+str(s["Cost"]))
        verified_download(s["Artifact"],p["CompletedProductivityRun"],s["Sha256"],folder)
        path = folder / "evidence/economic-productivity/result.json"
        report = read(path)
        need(report["Study"]=="MONETARY_ECONOMIC_PRODUCTIVITY_2" and report["SourceSha256"]==p["SourceSha256"] and
            report["Orders"]==0 and not report["CloudActivated"] and len(report["CommonBooks"])==10,
            "DEGRADATION_REPORT_BINDING")
        for book in report["CommonBooks"]:
            item=describe(book)
            item.update(Cost=s["Cost"], OriginalResultSha256=sha(path))
            books.append(item)
            compact={k:v for k,v in item.items() if k not in ("Daily","Weeks","AggregateNativeDecisions")}
            print(exact_json(compact),flush=True)
    need(len(books)==20 and len({(b["Cost"],b["Id"]) for b in books})==20,"DEGRADATION_BOOK_COUNT")
    write(OUT/"chronological-diagnostic.json",dict(Study="EXPOSED_PRODUCTIVITY_DEGRADATION_READBACK_1",
        SourceSha256=p["SourceSha256"],Books=books,EvaluationsRead=20,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,IndependentConfirmationCertified=False,
        Note="NET allocated at reconciliation clock; closed gross at closure. Final path maximum split is retrospective descriptive attribution only, not a causal policy or proof of effect. Absent activity is not a rejected admission."))
if __name__=="__main__":
    a=argparse.ArgumentParser()
    a.add_argument("--work",type=Path,required=True)
    main(a.parse_args().work)
