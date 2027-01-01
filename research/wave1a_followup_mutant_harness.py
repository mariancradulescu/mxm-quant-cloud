#!/usr/bin/env python3
"""Wave 1A follow-up mutant harness (re-audit PR #1300 @ 51247c3b: M-N1 mutants A1/A2/A3, A5 / T2-34, m-N2 E488 in Cloud).

Re-applies the auditor's survivors at their CURRENT sites (the fill sites now consume the Core fill-book authority
CleanSlateFillBookRisk; post-sizing and the cBot fill margin consume CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur) plus the
new E488-in-Cloud mutants and lint-invisible semantic variants, each in an ISOLATED copy of the tracked tree (git ls-files | tar, never
the worktree, no rsync), then runs the detectors of research/wave1a_t7_mutant_harness (d1 = research/wave1a_d1_authority_lint on the
mutated file / whole tree for the control; checks = Release build of tests/Mxm.Checks with warnings as errors + run, first failing
check name). A mutant is KILLED when at least one detector fails; the control M0 must pass every detector.
SYNTHETIC only, economically UNDEMONSTRATED; no market data, no network, no dispatch. Local reproducible proof (several Release builds),
NOT a CI step (its detectors - lint D1 and Mxm.Checks - run in CI verify).
    python3 -m research.wave1a_followup_mutant_harness [--only A1,A5] [--jobs 2] [--json out.json]
Exit 0 iff the control passes and every mutant is killed.
"""
import argparse
import concurrent.futures as cf
import json
import shutil
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from research import wave1a_t7_mutant_harness as T7  # noqa: E402

RR = "src/Mxm.Replay/CleanSlateReplayRunner.cs"
CA = "src/Mxm.Cloud/CleanSlateCloudStatelessAdapter.cs"
MC = "src/Mxm.Cloud/MxmCloud.CleanSlate.cs"
FB = "src/Mxm.Core/CleanSlate/CleanSlateFillBookRisk.cs"
FILL_ARG = "CleanSlateFillBookRisk.ExistingFactorWorstCaseEur(_config.RiskConfig, openExposures, bar.Factor)"
# (System.Linq fully qualified: the Replay / Cloud adapter files import no System.Linq, a mutant must still COMPILE.)
# Base WCL through the RAW additive kernel with the DECLARED gap (0 when the exposure cannot cross a close): the auditor's A1-A3 form.
RAW = ("System.Linq.Enumerable.Sum(System.Linq.Enumerable.Where(openExposures, e => e.Factor == bar.Factor), e => NativeContinuousRiskAllocator.WorstCaseLossEur(e.VolumeUnits, "
       "Math.Abs(e.ReferencePrice - e.StopPrice), e.AdverseSlippagePrice, e.ReferencePrice, e.EurPerUnitPerPrice, "
       "e.CanCrossClose ? e.GapFractionQ99 : 0m, e.CloseCostEur, e.Kind == CleanSlateExposureKind.Pending ? e.EntryCostEur : 0m))")
# The same base WCL written as plain arithmetic (no kernel call: invisible to every line rule of lint D1).
ARITH = ("System.Linq.Enumerable.Sum(System.Linq.Enumerable.Where(openExposures, e => e.Factor == bar.Factor), e => e.VolumeUnits * (Math.Abs(e.ReferencePrice - e.StopPrice) + "
         "e.AdverseSlippagePrice) * e.EurPerUnitPerPrice + e.CloseCostEur)")
MC_RAW = ("ExistingFactorWorstCaseEur: liveBookExposures.Where(e => e.Factor == intentClass.Factor).Sum(e => "
          "NativeContinuousRiskAllocator.WorstCaseLossEur(e.VolumeUnits, Math.Abs(e.ReferencePrice - e.StopPrice), e.AdverseSlippagePrice, "
          "e.ReferencePrice, e.EurPerUnitPerPrice, e.CanCrossClose ? e.GapFractionQ99 : 0m, e.CloseCostEur, 0m)),")
MUTANTS = [
    ("M0", "control (no mutation)", None, None, None, ("d1", "checks")),
    ("A1", "Replay fill revalidation (CSRR fill site) existing factor WCL -> base WCL via the raw kernel (auditor A1)", RR, FILL_ARG, RAW, ("d1", "checks")),
    ("A1s", "A1 written as plain arithmetic (lint-invisible): only the consumed-value oracle can kill it", RR, FILL_ARG, ARITH, ("checks",)),
    ("A2", "Cloud adapter fill revalidation (CSCSA fill site) existing factor WCL -> base WCL via the raw kernel (auditor A2)", CA, FILL_ARG, RAW, ("d1", "checks")),
    ("A2s", "A2 written as plain arithmetic (lint-invisible)", CA, FILL_ARG, ARITH, ("checks",)),
    ("A3", "cBot pure fill loop (CleanSlateCbotFillLoop.cs, called once by MxmCloud.CleanSlate.cs) existing factor WCL -> base WCL via the raw kernel (auditor A3)", "src/Mxm.Cloud/CleanSlateCbotFillLoop.cs",
     "ExistingFactorWorstCaseEur: fillBook.ExistingFactorWorstCaseEur(intentClass.Factor),", MC_RAW, ("d1",)),
    ("A3h", "cBot fill-book authority (CleanSlateFillBookRisk.FromBook, consumed by MxmCloud.CleanSlate.cs) -> base WCL as plain arithmetic (lint-invisible)", FB,
     "var w = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(config, e);",
     "var w = e.VolumeUnits * (Math.Abs(e.ReferencePrice - e.StopPrice) + e.AdverseSlippagePrice) * e.EurPerUnitPerPrice + e.CloseCostEur;",
     ("d1", "checks")),
    ("A5", "Replay post-sizing receives 0 as existing same-symbol notional while the trace keeps the true value (auditor A5 / T2-34)", RR,
     "bar.AccountPreciseLeverage, existingSymNotionalEur,\n                    brokerEstimatedMarginEur: null",
     "bar.AccountPreciseLeverage, 0m,\n                    brokerEstimatedMarginEur: null", ("d1", "checks")),
    ("E488C", "Cloud adapter post-sizing back on a basis WITHOUT the existing same-symbol notional (m-N2, pre-follow-up semantics)", CA,
     "bar.AccountPreciseLeverage, postExistingSymNotionalEur,", "bar.AccountPreciseLeverage, 0m,", ("d1", "checks")),
    ("E488M", "cBot fill margin back on a basis WITHOUT the existing same-symbol notional (CleanSlateCbotFillLoop.cs)", "src/Mxm.Cloud/CleanSlateCbotFillLoop.cs",
     "fillBook.ExistingSymbolNotionalEur(intent.Symbol),", "0m,", ("d1",)),
    ("F09H", "F-09 root-cause reintroduced in the TEST HARNESS: Cloud session fed bars without the observed intrabar range (pre-fix harness)",
     "tests/Mxm.Checks/CtraderParityUnexecutedActiveCloseChecks.cs", "var cloud = RunCloud(fx, intrabarRangeObserved: true, brokerHistoryFields: true);",
     "var cloud = RunCloud(fx, brokerHistoryFields: true);", ("checks",)),
    ("F09P", "F-09 class in PRODUCTION: the Cloud adapter keeps the intrabar floating peak as a witness only (never applied) -> Cloud peak < Replay peak",
     CA, "witnessOnly: _restartParityShadowEnabled", "witnessOnly: true", ("checks",)),
    ("FM1", "Free margin unică reverted in REPLAY (ask DIRECTOR 23:18): Replay feeds its OWN legacy free margin max(0, E − Committed) to the gate (the only remaining injection point after the Replay Free/Used computation was removed)", RR,
     "brokerFreeMarginEur: null,", "brokerFreeMarginEur: Math.Max(0m, currentEquity - committedMarginForGate),", ("checks",)),
    ("FM1b", "Free margin unică reverted in REPLAY, legacy semantics via the broker input: committed margin passed as the broker Margin (=> Free = E − Committed)", RR,
     "brokerMarginEur: brokerMarginForGate,", "brokerMarginEur: committedMarginForGate,", ("checks",)),
    ("FM1S", "Free margin unică: a second Free/Used computation path in REPLAY (direct CleanSlateGateAccountMargin.Compute next to the gate call)", RR,
     "            _gateAccountTrace.Add(gateOutcome.GateAccount);", "            _gateAccountTrace.Add(gateOutcome.GateAccount);\n            _ = CleanSlateGateAccountMargin.Compute(currentEquity, brokerMarginForGate, currentEquity - brokerMarginForGate, committedMarginForGate);", ("checks",)),
    ("FM2", "Free margin unică reverted in the CLOUD adapter: the adapter feeds its OWN legacy free margin ledger.Free − max(0, Committed − ledger.Margin) to the gate", CA,
     "brokerFreeMarginEur: currentLedger.FreeMarginEur,", "brokerFreeMarginEur: Math.Max(0m, currentLedger.FreeMarginEur - Math.Max(0m, usedMargin + pendingMargin - currentLedger.MarginEur)),", ("checks",)),
    ("FMD", "Free margin unică, Core: consistent-broker branch reverted to the double-rounded (E − Margin) − reservations (audit m-1 counter-example)", "src/Mxm.Core/CleanSlate/CleanSlateGateAccountMargin.cs",
     "            ? equityEur - used\n", "            ? (equityEur - brokerMarginEur) - reservedBeyondBroker\n", ("checks",)),
    ("FMS", "Free margin unică: Replay sums the committed gate margins in BOOK order instead of the Core canonical sum (audit m-2)", RR,
     "            var committedMarginForGate = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);", "            var committedMarginForGate = usedMargin; if (pendingOrders is not null) for (var po2 = 0; po2 < pendingOrders.Count; po2++) committedMarginForGate += pendingOrders[po2].MarginEur;", ("checks",)),
    ("FM2n", "Free margin unică in the CLOUD adapter: broker FreeMargin ignored (null => E − Margin)", CA,
     "brokerFreeMarginEur: currentLedger.FreeMarginEur,", "brokerFreeMarginEur: null,", ("checks",)),
    ("M1R", "Audit @94f19393 M-1 reverted: Used = committed only (broker Margin above committed counted as free) — the 94f19393 formula", "src/Mxm.Core/CleanSlate/CleanSlateGateAccountMargin.cs",
     "        var used = Math.Max(Math.Max(0m, committedMarginEur), brokerMarginEur);\n", "        var used = Math.Max(0m, committedMarginEur);\n", ("checks",)),
    ("FMP", "Audit @94f19393 M-2 (X2): the Cloud adapter drops the broker pending-order margin from the committed gate margin", CA,
     "                gateMargins.Add(currentLedger.PendingOrders[i].MarginEur);\n", "", ("checks",)),
    ("FME", "Free margin unică: engine identity back to the 28-digit reconstruction Used > E − (E − Used) (DynamicUniverseEligibilityEngine)",
     "src/Mxm.Core/CleanSlate/DynamicUniverseEligibilityEngine.cs", "account.FreeMarginEur > account.EquityEur - account.UsedMarginEur ||",
     "account.UsedMarginEur > account.EquityEur - account.FreeMarginEur ||", ("checks",)),
    ("H501P", "#501 (a) reverted in PRODUCTION: the Cloud adapter keeps evaluating a symbol whose entry is withheld by a planned active CLOSE", CA,
     "if (HasHeldEntryIntentForSymbol(sym))", "if (HasHeldEntryIntentForSymbol(sym) && sym.Length < 0)", ("checks",)),
    ("H501H", "#501 (b) reverted in the TEST HARNESS: CPR9 Cloud ledger deals without the broker History fields (bar-close ClosingTime, side, volume, prices)",
     "tests/Mxm.Checks/CtraderParityUnexecutedActiveCloseChecks.cs", "intrabarRangeObserved: true, brokerHistoryFields: true);",
     "intrabarRangeObserved: true, brokerHistoryFields: false);", ("checks",)),
]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="")
    ap.add_argument("--jobs", type=int, default=2)
    ap.add_argument("--json", default="")
    a = ap.parse_args()
    only = set(x for x in a.only.split(",") if x)
    muts = [m for m in MUTANTS if not only or m[0] in only]
    work = Path(tempfile.mkdtemp(prefix="w1a-followup-"))
    try:
        with cf.ThreadPoolExecutor(max_workers=a.jobs) as ex:
            results = list(ex.map(lambda m: T7.run_one(m, work, None), muts))
    finally:
        shutil.rmtree(work, ignore_errors=True)
    ok = True
    for r in results:
        if r["id"] == "M0":
            verdict = "CONTROL_PASS" if not r["killed"] else "CONTROL_FAIL"
            ok &= not r["killed"]
        else:
            verdict = "KILLED" if r["killed"] else "SURVIVED"
            ok &= r["killed"]
        print("WAVE1A_FOLLOWUP %s %s  (%s)" % (r["id"], verdict, r["definition"]))
        for k, v in r["detectors"].items():
            print("    %-8s %s  %s" % (k, "FAIL" if v["fails"] else "pass", v["detail"]))
    if a.json:
        Path(a.json).write_text(json.dumps(results, indent=1, sort_keys=True))
    print("WAVE1A_FOLLOWUP_ALL_KILLED" if ok else "WAVE1A_FOLLOWUP_INCOMPLETE")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
