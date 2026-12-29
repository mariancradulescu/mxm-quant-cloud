#!/usr/bin/env python3
"""Wave 1A (PR #1300, audit M6) single-factor ablation of the declared synthetic decision delta (Wave2Eval, IntradayC3TrendM15Cooldown).

Each ablation re-introduces ONE retired base-main rule on top of the PR head, in an isolated copy of the tracked tree, rebuilds
Wave2Eval and measures the same synthetic end-to-end fixture as research/test_wave1a_single_authority_e2e.py. A count that moves back
towards the base value attributes (part of) the delta to that rule. Single-factor ablations are not additive (the rules interact);
the joint ablation of all five is reported too. SYNTHETIC only, economically UNDEMONSTRATED; local proof, not a CI step.
    python3 -m research.wave1a_decision_delta_ablation [--jobs 3]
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
from research import wave1a_t7_mutant_harness as H  # noqa: E402
from research import test_wave1a_single_authority_e2e as E  # noqa: E402

APM = "src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs"
DUAL = "src/Mxm.Core/CleanSlate/CashFlowAdjustedPeakEngine.cs"
W2 = H.W2
EDITS = {
    "X1_E329_double_deduction": [
        (APM, "var advantageEur = cand.ExpectedNetEdgeEur - pos.ExpectedResidualEdgeEur - pos.CloseCostEur;",
              "var advantageEur = cand.ExpectedNetEdgeEur - pos.ExpectedResidualEdgeEur - totalRotationCostEur;"),
        (APM, "var advantageBps = cand.ExpectedNetEdgeBps - pos.CurrentExpectedResidualEdgeBps - pos.CloseCostBps;",
              "var advantageBps = cand.ExpectedNetEdgeBps - pos.CurrentExpectedResidualEdgeBps - pos.CloseCostBps - cand.EntryCostBps;"),
    ],
    "X2_E461_broker_free_margin": [
        (W2, "var freeMarginForApm = apmBudget.FreeMarginEur;", "var freeMarginForApm = Math.Max(0m, equityAtClose - apmBudget.UsedMarginEur);"),
    ],
    "X3_apm_headroom_070": [
        (W2, "var freeRiskForApm = usedRiskAtClose == apmBudget.UsedRiskEur ? apmBudget.FreeRiskBudgetEur : 0m;",
             "var freeRiskForApm = usedRiskAtClose == apmBudget.UsedRiskEur ? Math.Max(0m, Math.Max(0m, equityAtClose - 0.70m * Math.Max(peakEquity, equityAtClose)) - apmBudget.UsedRiskEur) : 0m;"),
    ],
    "X4_E258_candidate_max_wcl": [
        (W2, H.MUTANTS[1][3], H.MUTANTS[1][4]),
    ],
    "X5_E474_round_trip_minimum_at_admission": [
        (DUAL, "var effectiveCommission = TrackACostAccounting.EffectiveRoundTripCommissionEur(\n                    checked(vol * c.EntryCostPerUnitEur), checked(vol * c.CloseCostPerUnitEur), minimumCommissionEur);",
               "var effectiveCommission = minimumCommissionEur > linearRoundTripCost ? minimumCommissionEur : linearRoundTripCost;"),
    ],
}
EDITS["X12345_all"] = [e for k in list(EDITS) for e in EDITS[k]]


def run(name, edits, work, fx):
    tree = work / ("tree-" + name)
    if name != "HEAD":
        H.copy_tree(tree)
        for path, old, new in edits:
            H.apply(tree, path, old, new)
    else:
        H.copy_tree(tree)
    st, dll = H.det_selftest(tree, work / ("bin-" + name))
    got = E.measure(dll, fx, name) if dll and dll.exists() else None
    shutil.rmtree(tree, ignore_errors=True)
    return name, got


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--jobs", type=int, default=3)
    ap.add_argument("--json", default="")
    a = ap.parse_args()
    work = Path(tempfile.mkdtemp(prefix="w1a-abl-"))
    try:
        fx = work / "fixture"
        fx.mkdir()
        E.fixture(fx)
        todo = [("HEAD", [])] + list(EDITS.items())
        with cf.ThreadPoolExecutor(max_workers=a.jobs) as ex:
            res = dict(ex.map(lambda kv: run(kv[0], kv[1], work, fx), todo))
    finally:
        shutil.rmtree(work, ignore_errors=True)
    base = E.EXPECTED_BASE["IntradayC3TrendM15Cooldown"]
    keys = ("admittedEntries", "executedOpportunityRotations", "executedActiveCloses", "executedPartialReductions", "cycles")
    print("WAVE1A_ABLATION base(c2fdf9ff) IntradayC3: " + json.dumps({k: base[k] for k in keys}))
    for name, got in res.items():
        if got is None:
            print("WAVE1A_ABLATION %s BUILD_FAILED" % name)
            continue
        i = got["IntradayC3TrendM15Cooldown"]
        others = all(got[m][k] == E.EXPECTED_HEAD[m][k] for m in ("CompactAlpha", "MacroMicroArm1MacroDir") for k in E.EXPECTED_HEAD[m])
        print("WAVE1A_ABLATION %s IntradayC3: %s otherModesUnchanged=%s" % (name, json.dumps({k: i[k] for k in keys}), others))
    if a.json:
        Path(a.json).write_text(json.dumps(res, indent=1, sort_keys=True, default=str))
    return 0


if __name__ == "__main__":
    sys.exit(main())
