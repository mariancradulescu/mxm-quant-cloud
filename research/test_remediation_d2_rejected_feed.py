"""D2 Dev remediation (realizable REJECT_NO_NET_EDGE candidate calibration feed): default-OFF identity + opt-in witnesses.

SYNTHETIC data only. Run from the repository root:
    python3 -m unittest research.test_remediation_d2_rejected_feed -v
- Baseline Wave2Eval from MXM_D2_BASELINE_REF (default main 8657a767, the base merged into PR #1283).
- Flag absent / explicitly false: native_summary.json (incl. decisionDigestSha256), cycles.csv, equity_daily.csv byte-identical.
- Flag on: run succeeds, telemetry declares calibrator-only impact, mid-to-mid shadow feed still disabled, risk limits unchanged,
  every matured observation dated at its outcome (accepted by the causal calibrator gate), DD < 30%.
- R1 + D2 together run. Invalid flag fails closed. No Dev/OOS data, no sealed files, no network. Economic UNDEMONSTRATED.
"""
import filecmp
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, NATIVE_FILES, DAYS  # noqa: E402

BASE_REF = os.environ.get("MXM_D2_BASELINE_REF", "8657a76739a5ef3cf6f6d0ac5622ac069861cd50")
D2 = "remediationRealizableRejectedCandidateFeed"
R1 = "remediationCompleteCycleCalibrationFeed"


class RemediationD2RejectedFeed(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="d2feed-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-d2")
        cls.base_proj = ROOT / "research" / ("_d2_baseline_" + next(tempfile._get_candidate_names()))
        cls.base_proj.mkdir()
        try:
            listing = subprocess.run(["git", "-C", str(ROOT), "ls-tree", "--name-only", BASE_REF, "research/wave2eval/"],
                                     capture_output=True, check=True, text=True).stdout.split()
            for path in listing:
                blob = subprocess.run(["git", "-C", str(ROOT), "show", "%s:%s" % (BASE_REF, path)], capture_output=True, check=True).stdout
                (cls.base_proj / Path(path).name).write_bytes(blob)
            cls.base_dll = _build(cls.base_proj, cls.tmp / "bin-baseline")
        finally:
            shutil.rmtree(cls.base_proj, ignore_errors=True)
        cls.runs = {}
        for mode in MODES:
            cls.runs[(mode, "base")] = cls._run(cls.base_dll, mode, "base", {})
            cls.runs[(mode, "absent")] = cls._run(cls.dll, mode, "absent", {})
            cls.runs[(mode, "false")] = cls._run(cls.dll, mode, "false", {D2: False})
            cls.runs[(mode, "on")] = cls._run(cls.dll, mode, "on", {D2: True})
        cls.runs[("CompactAlpha", "r1d2")] = cls._run(cls.dll, "CompactAlpha", "r1d2", {D2: True, R1: True})
        cls.runs[("CompactAlpha", "invalid")] = cls._run(cls.dll, "CompactAlpha", "invalid", {D2: 1})

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def _run(cls, dll, mode, variant, flags):
        out = cls.tmp / ("out-%s-%s" % (mode, variant))
        cfg = cls.tmp / ("cfg-%s-%s.json" % (mode, variant))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY, "dataLabel": "SYNTHETIC_TEST",
                "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        cmd = [_dotnet(), str(dll), "--h1", str(cls.h1), "--m5", str(cls.m5), "--terms", str(cls.terms), "--config", str(cfg), "--out", str(out)]
        p = subprocess.run(cmd, capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "stdout": p.stdout[-1500:] + p.stderr[-1500:]}

    def _summary(self, run):
        return json.loads((run["out"] / "native_summary.json").read_text())

    def test_default_off_byte_identical_to_main(self):
        for mode in MODES:
            base = self.runs[(mode, "base")]
            self.assertEqual(base["rc"], 0, (mode, base["stdout"]))
            for variant in ("absent", "false"):
                r = self.runs[(mode, variant)]
                self.assertEqual(r["rc"], 0, (mode, variant, r["stdout"]))
                for name in NATIVE_FILES:
                    self.assertTrue(filecmp.cmp(base["out"] / name, r["out"] / name, shallow=False), (mode, variant, name))
                s = self._summary(r)
                self.assertNotIn("remediationD2", s)
                self.assertNotIn("remediationR1", s)

    def test_flag_on_scope_and_causality(self):
        for mode in MODES:
            r = self.runs[(mode, "on")]
            self.assertEqual(r["rc"], 0, (mode, r["stdout"]))
            s = self._summary(r)
            tel = s["remediationD2"]
            self.assertEqual(tel["ledgerImpact"], "NONE_CALIBRATOR_ONLY")
            self.assertFalse(tel["riskLimitsChanged"])
            self.assertFalse(tel["midToMidShadowFeedEnabled"])
            self.assertEqual(tel["economicVerdict"], "UNDEMONSTRATED")
            self.assertEqual(tel["matured"], tel["stopExits"] + tel["stopGapExits"] + tel["horizonExits"])
            self.assertEqual(tel["registered"], tel["matured"] + tel["pendingAtEnd"])
            self.assertEqual(tel["calibratorAccepted"] + tel["calibratorRefused"], tel["matured"])
            self.assertEqual(tel["calibratorRefused"], 0, mode)  # every observation dated <= now (causal gate)
            # IA-1283-m2: min-lot feasibility filter present, exclusions counted separately
            self.assertEqual(tel["feasibilityFilter"], "MIN_LOT_WCL_FACTOR_MARGIN_NATIVE")
            self.assertEqual(tel["infeasibleAtMinLotExcluded"], sum(tel["infeasibleAtMinLotByReason"].values()))
            # IA-1283-m4 wiring identities: every eligible candidate is either excluded or passed; only passed ones reach the observer
            self.assertEqual(tel["eligibleNoNetEdgeSeen"], tel["feasiblePassedToObserver"] + tel["infeasibleAtMinLotExcluded"], mode)
            self.assertEqual(tel["registered"] + tel["duplicatePendingSkipped"] + tel["invalidSkipped"] + tel["capacitySkipped"],
                             tel["feasiblePassedToObserver"], mode)
            self.assertEqual(tel["stopSpreadConvention"], "MAX_OPEN_CLOSE_SPREAD_OF_TRIGGER_BAR_SAME_AS_EXECUTED_CYCLES")
            # IA-1283-i1: latest outcome exit within the evaluation window
            if tel["matured"] > 0:
                self.assertIsNotNone(tel["maxOutcomeExitUtcMs"])
                self.assertLessEqual(int(tel["maxOutcomeExitUtcMs"]), int(tel["windowEndUtcMs"]))
            self.assertEqual(int(tel["windowEndUtcMs"]), T.START + DAYS * T.DAY)
            self.assertLess(float(s["maxContinuousDrawdownFraction"]), 0.30, mode)
            self.assertEqual(int(s["drawdownBreachEventsAtOrAbove30Pct"]), 0, mode)
            print("D2_SYNTHETIC", mode, json.dumps({k: tel[k] for k in ("registered", "infeasibleAtMinLotExcluded", "matured", "stopExits", "stopGapExits", "horizonExits", "pendingAtEnd", "maxOutcomeExitUtc")}))

    def test_min_lot_feasibility_filter_is_wired_and_excludes(self):
        # IA-1283-m4 integration test: fails if the D2 minimum-lot feasibility filter is disabled or bypassed.
        # The CompactAlpha synthetic fixture produces REJECT_NO_NET_EDGE candidates whose minimum lot breaks the caps.
        tel = self._summary(self.runs[("CompactAlpha", "on")])["remediationD2"]
        self.assertGreater(tel["eligibleNoNetEdgeSeen"], 0)
        self.assertGreater(tel["infeasibleAtMinLotExcluded"], 0, "D2 min-lot feasibility filter is not excluding anything")
        self.assertTrue(set(tel["infeasibleAtMinLotByReason"]) <= {"REJECT_GRANULARITY_WCL", "REJECT_FACTOR_CAP", "REJECT_MARGIN_CAP",
                                                                   "REJECT_ROUNDING_INVARIANT_FAIL_CLOSED", "REJECT_EQUITY_AT_OR_BELOW_FLOOR",
                                                                   "REJECT_INVALID_CANDIDATE", "REJECT_DEGRADED_BOOK_FAIL_CLOSED",
                                                                   "REJECT_PEAK_UNBOUNDED_FAIL_CLOSED"}, tel["infeasibleAtMinLotByReason"])
        self.assertEqual(tel["registered"] + tel["duplicatePendingSkipped"] + tel["invalidSkipped"] + tel["capacitySkipped"],
                         tel["eligibleNoNetEdgeSeen"] - tel["infeasibleAtMinLotExcluded"])

    def test_r1_and_d2_together(self):
        r = self.runs[("CompactAlpha", "r1d2")]
        self.assertEqual(r["rc"], 0, r["stdout"])
        s = self._summary(r)
        self.assertIn("remediationD2", s)
        self.assertIn("remediationR1", s)
        self.assertLess(float(s["maxContinuousDrawdownFraction"]), 0.30)

    def test_invalid_flag_fails_closed(self):
        self.assertNotEqual(self.runs[("CompactAlpha", "invalid")]["rc"], 0)


if __name__ == "__main__":
    unittest.main()
