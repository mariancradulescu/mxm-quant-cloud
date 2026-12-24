"""PR #1283: opt-in paired Dev measurement N1 vs N1+R1 (workflow + orchestrator wiring), default OFF unchanged.

SYNTHETIC only (fake native evaluator). No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch.
Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_remediation_r1_pair_workflow -v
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


class R1PairFake(ND.NextDevFake):
    def __init__(self, work, leak_flag_into_control=False, leak_d2_into_r1=False, d2_exit_offset_ms=0):
        super().__init__(work)
        self.leak = leak_flag_into_control
        self.leak_d2 = leak_d2_into_r1
        self.d2_exit_offset_ms = d2_exit_offset_ms

    def __call__(self, cmd, check=False):
        r = super().__call__(cmd, check)
        out = Path(cmd[cmd.index("--out") + 1])
        if "--remediation-r1-cycle-feed" in cmd or (self.leak and "R1_N1_control" in str(out)):
            ns = json.loads((out / "native_summary.json").read_text())
            ns["remediationR1"] = {"schema": "mxm.remediation.r1.complete-cycle-calibration-feed.v1", "closesWithPartials": 3}
            (out / "native_summary.json").write_text(json.dumps(ns))
        if "--remediation-d2-rejected-feed" in cmd or (self.leak_d2 and "R1_N1_cycle_feed" in str(out) and "R1D2" not in str(out)):
            ns = json.loads((out / "native_summary.json").read_text())
            ns["remediationD2"] = {"schema": "mxm.remediation.d2.realizable-rejected-candidate-feed.v1", "matured": 5,
                                   "registered": 6, "duplicatePendingSkipped": 1, "invalidSkipped": 0, "capacitySkipped": 0,
                                   "infeasibleAtMinLotExcluded": 3, "maxOutcomeExitUtc": "2025-10-01T00:00:00Z",
                                   "maxOutcomeExitUtcMs": Q.OOS_BOUNDARY_MS + self.d2_exit_offset_ms}
            (out / "native_summary.json").write_text(json.dumps(ns))
        return r


class R1PairArms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = R1PairFake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake, Path(td)

    def test_default_off_unchanged(self):
        rep, fake, _ = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("remediationR1Pair", rep)
        self.assertFalse(any("--remediation-r1-cycle-feed" in c for c in fake.calls))

    def test_opt_in_adds_exactly_the_pair(self):
        rep, fake, td = self.run_arms(r1_pair=True)
        self.assertEqual(len(fake.calls), 8)
        ctl, trt = fake.calls[6], fake.calls[7]
        for c in (ctl, trt):
            self.assertIn("--exp-q1-roster-17", c)
            self.assertIn("--exp-q1-attribution", c)
            self.assertNotIn("--exp-q1-informational-symbols", c)
            self.assertNotIn("--exp-q1-residual-horizon-ablation", c)
            self.assertNotIn("--remediation-d2-rejected-feed", c)
        self.assertNotIn("--remediation-r1-cycle-feed", ctl)
        self.assertIn("--remediation-r1-cycle-feed", trt)
        # the only difference between the two commands is the R1 flag (and the output dir)
        strip = lambda c: [x for x in c if x != "--remediation-r1-cycle-feed" and "R1_N1_" not in x]
        self.assertEqual(strip(ctl), strip(trt))
        pr = rep["remediationR1Pair"]
        self.assertEqual(pr["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertEqual(sorted(pr["deltaR1MinusControl"]), ["deltaClosedCycles", "deltaCostsEur", "deltaGrossEur_BRUT", "deltaNetEur_NET", "deltaSwapEur"])
        self.assertIsNotNone(pr["r1Telemetry"])
        pub = [p.name for p in (td / "out").rglob("*") if p.name.split("__")[-1] in Q.PER_TRADE_FILES]
        self.assertEqual(pub, [])

    def test_d2_default_off_pair_unchanged(self):
        rep, fake, _ = self.run_arms(r1_pair=True)
        self.assertEqual(len(fake.calls), 8)
        self.assertFalse(any("--remediation-d2-rejected-feed" in c for c in fake.calls))
        self.assertNotIn("d2Extension", rep["remediationR1Pair"])

    def test_d2_opt_in_adds_exactly_third_arm(self):
        rep, fake, td = self.run_arms(r1_pair=True, r1_pair_d2=True)
        self.assertEqual(len(fake.calls), 9)
        ctl, trt, d2 = fake.calls[6], fake.calls[7], fake.calls[8]
        self.assertNotIn("--remediation-d2-rejected-feed", ctl)
        self.assertNotIn("--remediation-d2-rejected-feed", trt)
        self.assertIn("--remediation-d2-rejected-feed", d2)
        self.assertIn("--remediation-r1-cycle-feed", d2)
        strip = lambda c: [x for x in c if x not in ("--remediation-d2-rejected-feed",) and "R1_N1_" not in x and "R1D2_" not in x]
        self.assertEqual(strip(trt), strip(d2))  # D2 arm = R1 arm + D2 flag only
        pr = rep["remediationR1Pair"]
        ext = pr["d2Extension"]
        self.assertEqual(sorted(ext), ["d2InfeasibleAtMinLotExcluded", "d2InfeasibleFraction", "d2MaxOutcomeExitUtc",
                                       "d2MaxOutcomeExitWithinDev", "d2Telemetry", "deltaR1D2MinusControl", "deltaR1D2MinusR1"])
        self.assertIsNotNone(ext["d2Telemetry"])
        self.assertIn("R1D2_N1_cycle_feed_rejected_feed", pr["arms"])
        self.assertEqual(pr["verdict_epistemic"], "UNDEMONSTRATED")
        pub = [p.name for p in (td / "out").rglob("*") if p.name.split("__")[-1] in Q.PER_TRADE_FILES]
        self.assertEqual(pub, [])

    def test_d2_max_outcome_exit_at_dev_boundary_allowed_and_reported(self):
        rep, _, _ = self.run_arms(r1_pair=True, r1_pair_d2=True)
        ext = rep["remediationR1Pair"]["d2Extension"]
        self.assertEqual(ext["d2MaxOutcomeExitUtc"], "2025-10-01T00:00:00Z")
        self.assertTrue(ext["d2MaxOutcomeExitWithinDev"])
        self.assertEqual(ext["d2InfeasibleAtMinLotExcluded"], 3)
        self.assertAlmostEqual(ext["d2InfeasibleFraction"], 0.3)

    def test_d2_outcome_after_dev_end_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"d2_exit_offset_ms": 1}, r1_pair=True, r1_pair_d2=True)
        self.assertIn("MXM_R1_PAIR_D2_OUTCOME_AFTER_DEV_END", str(cm.exception))

    def test_d2_requires_r1_pair(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(r1_pair_d2=True)
        self.assertIn("MXM_R1_PAIR_D2_REQUIRES_R1_PAIR", str(cm.exception))

    def test_d2_flag_leak_into_r1_arm_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"leak_d2_into_r1": True}, r1_pair=True, r1_pair_d2=True)
        self.assertIn("MXM_R1_PAIR_D2_FLAG_NOT_ISOLATED", str(cm.exception))

    def test_with_next_dev_control_must_reproduce_n1(self):
        rep, fake, _ = self.run_arms(r1_pair=True, next_dev_arms=True)
        self.assertEqual(len(fake.calls), 12)
        self.assertTrue(rep["remediationR1Pair"]["control"]["controlReproducesN1"])

    def test_flag_leak_into_control_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"leak_flag_into_control": True}, r1_pair=True)
        self.assertIn("MXM_R1_PAIR_FLAG_NOT_ISOLATED", str(cm.exception))


class R1PairWorkflow(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_default_plan_byte_identical(self):
        p0, o0 = self.plan({})
        p1, o1 = self.plan({"IN_REMEDIATION_R1_PAIR": "false"})
        p2, o2 = self.plan({"IN_REMEDIATION_R1_PAIR": ""})
        for p in (p0, p1, p2):
            self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(o0.split("plan=", 1)[1], o1.split("plan=", 1)[1])
        self.assertEqual(o0.split("plan=", 1)[1], o2.split("plan=", 1)[1])
        self.assertNotIn("remediationR1Pair", json.loads(o0.split("plan=", 1)[1].strip()))
        p3, o3 = self.plan({"IN_REMEDIATION_R1_PAIR_D2": "false"})
        self.assertEqual(p3.returncode, 0, p3.stderr)
        self.assertEqual(o0.split("plan=", 1)[1], o3.split("plan=", 1)[1])
        self.assertNotIn("remediationR1PairD2", json.loads(o0.split("plan=", 1)[1].strip()))

    def test_d2_opt_in_sets_plan_flag_only_with_r1_pair(self):
        p, o = self.plan({"IN_REMEDIATION_R1_PAIR": "true", "IN_REMEDIATION_R1_PAIR_D2": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["remediationR1Pair"], True)
        self.assertIs(plan["remediationR1PairD2"], True)
        p2, o2 = self.plan({"IN_REMEDIATION_R1_PAIR": "true"})
        self.assertNotIn("remediationR1PairD2", json.loads(o2.split("plan=", 1)[1].strip()))

    def test_d2_rejected_without_pair_outside_dev_or_invalid(self):
        for over, code in (({"IN_REMEDIATION_R1_PAIR_D2": "true"}, "MXM_RESEARCH_REMEDIATION_R1_PAIR_D2_REQUIRES_R1_PAIR"),
                           ({"IN_REMEDIATION_R1_PAIR_D2": "true", "IN_REMEDIATION_R1_PAIR": "true",
                             "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_REMEDIATION_R1_PAIR_DEV_ONLY"),
                           ({"IN_REMEDIATION_R1_PAIR_D2": "on"}, "MXM_RESEARCH_REMEDIATION_R1_PAIR_D2_INVALID")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr)

    def test_opt_in_sets_plan_flag(self):
        p, o = self.plan({"IN_REMEDIATION_R1_PAIR": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(o.split("plan=", 1)[1].strip())["remediationR1Pair"], True)

    def test_opt_in_rejected_outside_q1_dev_and_invalid(self):
        for over, code in (({"IN_REMEDIATION_R1_PAIR": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"},
                            "MXM_RESEARCH_REMEDIATION_R1_PAIR_DEV_ONLY"),
                           ({"IN_REMEDIATION_R1_PAIR": "1"}, "MXM_RESEARCH_REMEDIATION_R1_PAIR_INVALID")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr)

    def test_workflow_wiring_and_protection_unchanged(self):
        t = DP.WF_PATH.read_text()
        self.assertIn("      remediation_r1_pair:\n", t)
        self.assertIn("        type: boolean\n        default: false\npermissions:", t)
        self.assertIn('+ (["--r1-pair"] if plan.get("remediationR1Pair") is True else [])', t)
        self.assertIn("environment: mxm-r3-custody-v1", t)
        self.assertIn("github.actor == 'mariancradulescu' && github.actor_id == '322088485'", t)
        self.assertIn("      remediation_r1_pair_d2:\n", t)
        self.assertIn('+ (["--r1-pair-d2"] if plan.get("remediationR1Pair") is True and plan.get("remediationR1PairD2") is True else [])', t)
        self.assertNotIn("FeedMidToMidShadowIntoEdgeCalibrator", t)
        self.assertNotIn("FeedMidToMidShadowIntoEdgeCalibrator = true", t)


class CustodyEvalCli(unittest.TestCase):
    def test_flags_default_false(self):
        src = Path(ev.__file__).read_text()
        self.assertIn('cfg_payload["remediationCompleteCycleCalibrationFeed"] = True', src)
        self.assertIn('cfg_payload["remediationRealizableRejectedCandidateFeed"] = True', src)
        self.assertIn('e.add_argument("--remediation-r1-cycle-feed", action="store_true", default=False,', src)
        self.assertIn('e.add_argument("--remediation-d2-rejected-feed", action="store_true", default=False,', src)


if __name__ == "__main__":
    unittest.main()
