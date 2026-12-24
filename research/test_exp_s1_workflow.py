"""EXP-S1 passive attribution: workflow opt-in + orchestrator wiring, decision-neutrality and Dev-end guard.

SYNTHETIC only (fake native evaluator). No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch.
Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_s1_workflow -v
"""
from __future__ import annotations

import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_q1_oos_guard_next_dev as ND  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402


def _s1_telemetry(mx=Q.OOS_BOUNDARY_MS):
    cell = {"symbol": "ETHUSD", "horizon": 24, "month": "2025-03", "finalReason": "REJECT_NO_NET_EDGE", "count": 250,
            "sumNetExecBps": 1000.0, "sumSqNetExecBps": 90000.0}
    months = []
    for m in ("2024-11", "2024-12", "2025-01", "2025-02", "2025-03", "2025-04", "2025-05", "2025-06", "2025-07", "2025-08"):
        months.append({"symbol": "ETHUSD", "horizon": 24, "month": m, "count": 25, "sumNetExecBps": 100.0 if m != "2025-08" else -10.0,
                       "sumSqNetExecBps": 9000.0})
    return {"schema": "mxm.exp.s1.passive-realizable-attribution.v1", "decisionChanging": False, "maxOutcomeExitUtc": "2025-10-01T00:00:00Z",
            "maxOutcomeExitUtcMs": mx, "windowEndUtcMs": Q.OOS_BOUNDARY_MS, "bySymbolHorizonMonth": months, "cells": [cell]}


class S1Fake(ND.NextDevFake):
    def __init__(self, work, diverge=False, leak_into_control=False, exit_offset_ms=0, missing_max=False, digest_missing=False):
        super().__init__(work)
        self.diverge = diverge
        self.leak = leak_into_control
        self.exit_offset_ms = exit_offset_ms
        self.missing_max = missing_max
        self.digest_missing = digest_missing

    def __call__(self, cmd, check=False):
        r = super().__call__(cmd, check)
        out = Path(cmd[cmd.index("--out") + 1])
        on = "--exp-s1-passive-attribution" in cmd
        if "S1_N1_" in str(out):
            ns = json.loads((out / "native_summary.json").read_text())
            if on or (self.leak and "S1_N1_control" in str(out)):
                t = _s1_telemetry(Q.OOS_BOUNDARY_MS + self.exit_offset_ms)
                if self.missing_max:
                    t.pop("maxOutcomeExitUtcMs")
                ns["expS1"] = t
            if on and self.digest_missing:
                ns.pop("decisionDigestSha256", None)
            (out / "native_summary.json").write_text(json.dumps(ns))
            if on and self.diverge:
                led = self.work / "private-ledgers"
                with open(led / "cycles.csv", "a") as f:
                    f.write("\n")
        return r


class S1Arms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = S1Fake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake, Path(td)

    def test_default_off_unchanged(self):
        rep, fake, _ = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("expS1PassiveAttribution", rep)
        self.assertFalse(any("--exp-s1-passive-attribution" in c for c in fake.calls))

    def test_opt_in_adds_control_and_passive_arm(self):
        rep, fake, td = self.run_arms(exp_s1_passive=True)
        self.assertEqual(len(fake.calls), 8)
        ctl, on = fake.calls[6], fake.calls[7]
        for c in (ctl, on):
            self.assertIn("--exp-q1-roster-17", c)
            self.assertIn("--exp-q1-attribution", c)
            self.assertNotIn("--remediation-r1-cycle-feed", c)
            self.assertNotIn("--remediation-d2-rejected-feed", c)
        self.assertNotIn("--exp-s1-passive-attribution", ctl)
        self.assertIn("--exp-s1-passive-attribution", on)
        strip = lambda c: [x for x in c if x != "--exp-s1-passive-attribution" and "S1_N1_" not in x]
        self.assertEqual(strip(ctl), strip(on))
        s1 = rep["expS1PassiveAttribution"]
        self.assertTrue(s1["decisionNeutral"]["identical"])
        self.assertEqual(s1["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertEqual(s1["hS1"]["economicVerdict"], "UNDEMONSTRATED")
        self.assertEqual(s1["maxOutcomeExitUtc"], "2025-10-01T00:00:00Z")
        pub = [p.name for p in (td / "out").rglob("*") if p.name.split("__")[-1] in Q.PER_TRADE_FILES]
        self.assertEqual(pub, [])

    def test_divergence_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"diverge": True}, exp_s1_passive=True)
        self.assertIn("MXM_EXP_S1_NOT_DECISION_NEUTRAL", str(cm.exception))

    def test_missing_digest_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"digest_missing": True}, exp_s1_passive=True)
        self.assertIn("MXM_EXP_S1_NOT_DECISION_NEUTRAL", str(cm.exception))

    def test_flag_leak_into_control_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"leak_into_control": True}, exp_s1_passive=True)
        self.assertIn("MXM_EXP_S1_FLAG_NOT_ISOLATED", str(cm.exception))

    def test_outcome_at_dev_boundary_allowed_plus_one_ms_fails_closed(self):
        rep, _, _ = self.run_arms(exp_s1_passive=True)
        self.assertTrue(rep["expS1PassiveAttribution"]["maxOutcomeExitWithinDev"])
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"exit_offset_ms": 1}, exp_s1_passive=True)
        self.assertIn("MXM_EXP_S1_OUTCOME_AFTER_DEV_END", str(cm.exception))

    def test_missing_max_outcome_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"missing_max": True}, exp_s1_passive=True)
        self.assertIn("MXM_EXP_S1_MAX_OUTCOME_EXIT_MISSING", str(cm.exception))

    def test_with_next_dev_control_reproduces_n1(self):
        rep, fake, _ = self.run_arms(exp_s1_passive=True, next_dev_arms=True)
        self.assertEqual(len(fake.calls), 12)
        self.assertTrue(rep["expS1PassiveAttribution"]["decisionNeutral"]["controlReproducesN1"])

    def test_dev_window_only(self):
        with self.assertRaises(SystemExit):
            self.run_arms(exp_s1_passive=True, window="annual_2025_2026")


class S1Hs1Math(unittest.TestCase):
    def test_stats_and_bh(self):
        st = Q._s1_stats(4, 8.0, 18.0)  # values 1,2,2,3 -> mean 2, var 2/3
        self.assertAlmostEqual(st["meanNetExecBps"], 2.0)
        self.assertAlmostEqual(st["sdNetExecBps"], (2.0 / 3.0) ** 0.5)
        self.assertAlmostEqual(st["tStat"], 2.0 / ((2.0 / 3.0) ** 0.5 / 2.0))
        self.assertLess(st["pOneSidedNormal"], 0.001)
        q = Q.bh([0.01, 0.04, 0.03, 0.005], m=4)
        for a, b in zip(q, [0.02, 0.04, 0.04, 0.02]):
            self.assertAlmostEqual(a, b)

    def test_hs1_table_from_public_aggregates(self):
        t = _s1_telemetry()
        t["bySymbolHorizonMonth"].append({"symbol": "EURUSD", "horizon": 24, "month": "2025-03", "count": 999,
                                          "sumNetExecBps": 99999.0, "sumSqNetExecBps": 1.0})
        h = Q.exp_s1_hs1_table(t)
        self.assertEqual(h["familySize"], 1)  # EURUSD not feasible at 300 EUR -> not in the a-priori family
        row = h["subsets"][0]
        self.assertEqual(row["n"], 250)
        self.assertAlmostEqual(row["meanNetExecBps"], 890.0 / 250.0)
        self.assertEqual(row["positiveMonths"], 9)
        self.assertEqual(row["deadMonthsPositive"], 4)
        self.assertTrue(row["minObservations200"])
        self.assertTrue(row["allNormalApproxCriteriaMet"])
        self.assertEqual(h["economicVerdict"], "UNDEMONSTRATED")
        self.assertEqual(h["portfolioVerdict"], "NONE_DIAGNOSTIC_ONLY")


class S1Workflow(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_default_plan_byte_identical(self):
        p0, o0 = self.plan({})
        p1, o1 = self.plan({"IN_EXP_S1_PASSIVE_ATTRIBUTION": "false"})
        p2, o2 = self.plan({"IN_EXP_S1_PASSIVE_ATTRIBUTION": ""})
        for p in (p0, p1, p2):
            self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(o0.split("plan=", 1)[1], o1.split("plan=", 1)[1])
        self.assertEqual(o0.split("plan=", 1)[1], o2.split("plan=", 1)[1])
        self.assertNotIn("expS1PassiveAttribution", json.loads(o0.split("plan=", 1)[1].strip()))

    def test_opt_in_sets_plan_flag(self):
        p, o = self.plan({"IN_EXP_S1_PASSIVE_ATTRIBUTION": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(o.split("plan=", 1)[1].strip())["expS1PassiveAttribution"], True)

    def test_opt_in_rejected_outside_q1_dev_and_invalid(self):
        for over, code in (({"IN_EXP_S1_PASSIVE_ATTRIBUTION": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"},
                            "MXM_RESEARCH_EXP_S1_PASSIVE_ATTRIBUTION_DEV_ONLY"),
                           ({"IN_EXP_S1_PASSIVE_ATTRIBUTION": "true", "IN_WINDOW": "annual_2025_2026"},
                            "MXM_RESEARCH_EXP_S1_PASSIVE_ATTRIBUTION_DEV_ONLY"),
                           ({"IN_EXP_S1_PASSIVE_ATTRIBUTION": "on"}, "MXM_RESEARCH_EXP_S1_PASSIVE_ATTRIBUTION_INVALID")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr + p.stdout)

    def test_workflow_wiring_and_protection_unchanged(self):
        t = DP.WF_PATH.read_text()
        self.assertIn("      exp_s1_passive_attribution:\n", t)
        self.assertIn('+ (["--exp-s1-passive"] if plan.get("expS1PassiveAttribution") is True else [])', t)
        self.assertIn("environment: mxm-r3-custody-v1", t)
        self.assertIn("github.actor == 'mariancradulescu' && github.actor_id == '322088485'", t)
        self.assertNotIn("FeedMidToMidShadowIntoEdgeCalibrator = true", t)


class CustodyEvalCli(unittest.TestCase):
    def test_flag_default_false(self):
        src = Path(ev.__file__).read_text()
        self.assertIn('cfg_payload["expS1PassiveRealizableAttribution"] = True', src)
        self.assertIn('e.add_argument("--exp-s1-passive-attribution", action="store_true", default=False,', src)


if __name__ == "__main__":
    unittest.main()
