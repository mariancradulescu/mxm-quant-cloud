"""EXP-AB 2x2 native Wave2Eval: default-OFF byte identity vs main, passive telemetry decision-neutral, Track A / Track B
decision-changing only when enabled, fail-closed flags, aggregates-only telemetry.

SYNTHETIC data only. Run from the repository root:
    python3 -m unittest research.test_exp_ab_2x2 -v
- Baseline = the FULL main tree at MXM_EXP_AB_BASELINE_REF (default main 1e67efaf, the EXP-AB base): src/ + research/wave2eval
  extracted with git archive and built separately (Mxm.Core of main, not of this branch).
- Flags absent / explicitly false: native_summary.json (incl. decisionDigestSha256), cycles.csv, equity_daily.csv byte-identical.
- Passive telemetry ON: cycles.csv, equity_daily.csv and native_summary.json minus "expAb" byte-identical to OFF.
- Track A / Track B / both ON: run succeeds, telemetry declares the arm, protections unchanged, parameters preregistered.
No Dev/OOS data, no sealed files, no network. Economic UNDEMONSTRATED.
"""
import filecmp
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
import io
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, NATIVE_FILES, DAYS  # noqa: E402

BASE_REF = os.environ.get("MXM_EXP_AB_BASELINE_REF", "1e67efaf5f2816ce8001cd22e22ace9c96354d01")
P, A, B = "expAbPassiveTelemetry", "expAbPistaAAsymmetricExit", "expAbPistaBSignalEngine"
PREREG_A = {"breakEvenTriggerD0Multiple": 1.0, "chandelierD0Multiple": 1.0, "timeStopHorizonFraction": 0.5,
            "timeStopMinProgressD0Multiple": 0.5, "partialReduceFraction": 0.5}


def _extract_main_tree(dest: Path) -> None:
    blob = subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF, "src", "research/wave2eval",
                           "Directory.Build.props", "Directory.Build.targets", "global.json"], capture_output=True, check=True).stdout
    with tarfile.open(fileobj=io.BytesIO(blob)) as tf:
        tf.extractall(dest, filter="data")


class ExpAb2x2Native(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expab-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-ab")
        tree = cls.tmp / "main-tree"
        tree.mkdir()
        _extract_main_tree(tree)
        cls.base_dll = _build(tree / "research" / "wave2eval", cls.tmp / "bin-main")
        cls.runs = {}
        for mode in MODES:
            cls.runs[(mode, "base")] = cls._run(cls.base_dll, mode, "base", {})
            cls.runs[(mode, "absent")] = cls._run(cls.dll, mode, "absent", {})
            cls.runs[(mode, "false")] = cls._run(cls.dll, mode, "false", {P: False, A: False, B: False})
            cls.runs[(mode, "passive")] = cls._run(cls.dll, mode, "passive", {P: True})
        for variant, flags in (("a", {P: True, A: True}), ("b", {P: True, B: True}), ("ab", {P: True, A: True, B: True}),
                               ("a_only", {A: True})):
            cls.runs[("CompactAlpha", variant)] = cls._run(cls.dll, "CompactAlpha", variant, flags)
        for key in (P, A, B):
            cls.runs[("CompactAlpha", "invalid-" + key)] = cls._run(cls.dll, "CompactAlpha", "invalid-" + key, {key: "true"})

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def _run(cls, dll, mode, variant, flags):
        out = cls.tmp / ("out-%s-%s" % (mode, variant))
        cfg = cls.tmp / ("cfg-%s-%s.json" % (mode, variant))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        cmd = [_dotnet(), str(dll), "--h1", str(cls.h1), "--m5", str(cls.m5), "--terms", str(cls.terms), "--config", str(cfg), "--out", str(out)]
        p = subprocess.run(cmd, capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "stdout": p.stdout[-1500:] + p.stderr[-1500:]}

    def _summary(self, run):
        return json.loads((run["out"] / "native_summary.json").read_text())

    def test_default_off_byte_identical_to_main_1e67efaf(self):
        for mode in MODES:
            base = self.runs[(mode, "base")]
            self.assertEqual(base["rc"], 0, (mode, base["stdout"]))
            for variant in ("absent", "false"):
                r = self.runs[(mode, variant)]
                self.assertEqual(r["rc"], 0, (mode, variant, r["stdout"]))
                for name in NATIVE_FILES:
                    self.assertTrue(filecmp.cmp(base["out"] / name, r["out"] / name, shallow=False), (mode, variant, name))
                self.assertNotIn("expAb", self._summary(r))

    def test_passive_telemetry_is_decision_neutral(self):
        for mode in MODES:
            off, on = self.runs[(mode, "absent")], self.runs[(mode, "passive")]
            self.assertEqual(on["rc"], 0, (mode, on["stdout"]))
            for name in ("cycles.csv", "equity_daily.csv"):
                self.assertTrue(filecmp.cmp(off["out"] / name, on["out"] / name, shallow=False), (mode, name))
            a, b = self._summary(off), self._summary(on)
            self.assertIn("expAb", b)
            t = b.pop("expAb")
            self.assertEqual(json.dumps(a, sort_keys=True), json.dumps(b, sort_keys=True), mode)
            self.assertFalse(t["decisionChanging"])
            self.assertFalse(t["pistaA"])
            self.assertFalse(t["pistaB"])

    def test_track_a_and_b_arms_run_and_declare_themselves(self):
        expect = {"a": (True, False), "b": (False, True), "ab": (True, True), "a_only": (True, False)}
        for variant, (pa, pb) in expect.items():
            r = self.runs[("CompactAlpha", variant)]
            self.assertEqual(r["rc"], 0, (variant, r["stdout"]))
            t = self._summary(r)["expAb"]
            self.assertIs(t["pistaA"], pa)
            self.assertIs(t["pistaB"], pb)
            self.assertTrue(t["decisionChanging"])
            # IA-1287-m4: flags observed from the runtime configuration of this canonical run (not literals)
            for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed"):
                self.assertIs(t[k], False, (variant, k))
            self.assertEqual(t["protectionMismatches"], [])
            self.assertNotIn("ownerSpecChanged", t)  # verified by the attribution reading (git blob), never self-declared
            self.assertEqual(t["scope"], "DEV_WAVE2EVAL_ONLY")
            self.assertIs(t["replayCloudParityClaimed"], False)
            self.assertEqual(t["economicVerdict"], "UNDEMONSTRATED")
            self.assertEqual({k: float(v) for k, v in t["pistaAParameters"].items() if k in PREREG_A}, PREREG_A)
            self.assertEqual(t["pistaAParameters"]["stopAppliedFrom"], "NEXT_BAR_T_PLUS_1")
            if pb:
                c = t["pistaBCounters"]
                self.assertGreater(c["steps"], 0)
                self.assertEqual(c["ignoredFutureBars"], 0)
                self.assertEqual(c["tradableSignalsPassedToPipeline"] + c["informationalOnlySignalsNeverOrdered"] + c["excludedSymbolSignalsDropped"],
                                 c["b1Emitted"] + c["b2Emitted"])
                self.assertIn("NO HARDCODED SYMBOL LIST", t["pistaBParameters"]["universe"])
                self.assertIn("b2RejectedFeedAbsentFailClosed", c)
                self.assertNotIn("b2UnconfirmedFeedAbsent", c)
                # the native telemetry carries exactly the preregistered Track B literals the reading validates
                from research import track_c_dev_exp_q1_attribution as Q
                self.assertTrue(Q._ab_pista_b_params_ok(t, True), json.dumps(t["pistaBParameters"]))
            else:
                self.assertNotIn("pistaBCounters", t)
            self.assertIn("perSymbol", t["dynamicMonetaryRoles"])
            for k in ("positions", "meanGivebackBps", "byEntryMonth"):
                self.assertIn(k, t["givebackExecutedPositions"])
            blob = json.dumps(t)
            for leak in ("entryExec", "exitExec", "positionId", "\"Id\""):
                self.assertNotIn(leak, blob, (variant, leak))
            print("EXPAB_SYNTHETIC", variant, json.dumps({"pistaA": t.get("pistaACounters"), "giveback": t["givebackExecutedPositions"]["meanGivebackBps"],
                                                          "b": {k: t.get("pistaBCounters", {}).get(k) for k in ("b1Emitted", "b2Emitted", "tradableSignalsPassedToPipeline")}}))

    def test_track_a_evaluates_open_positions(self):
        t = self._summary(self.runs[("CompactAlpha", "a")])["expAb"]
        self.assertGreater(t["pistaACounters"]["evaluations"], 0)

    def test_track_b_replaces_compactalpha_entries(self):
        off, b = self.runs[("CompactAlpha", "passive")], self.runs[("CompactAlpha", "b")]
        self.assertFalse(filecmp.cmp(off["out"] / "cycles.csv", b["out"] / "cycles.csv", shallow=False))
        a = self.runs[("CompactAlpha", "a")]
        self.assertFalse(filecmp.cmp(off["out"] / "cycles.csv", a["out"] / "cycles.csv", shallow=False))
        # passive-only telemetry flag does not change Track A decisions: A with and without passive telemetry are identical
        a_only = self.runs[("CompactAlpha", "a_only")]
        for name in ("cycles.csv", "equity_daily.csv"):
            self.assertTrue(filecmp.cmp(a["out"] / name, a_only["out"] / name, shallow=False), name)

    def test_invalid_flags_fail_closed(self):
        for key in (P, A, B):
            self.assertNotEqual(self.runs[("CompactAlpha", "invalid-" + key)]["rc"], 0, key)

    def test_window_end_and_stop_relaxation_guards_behavioural(self):
        """IA-1287-m6: behavioural (replaces the former source-string test). Runs the built Wave2Eval --selftest, which drives the
        REAL ExpAbFlags paths: an exit after the Dev end through Telemetry fails closed (END_OF_WINDOW / boundary allowed), a
        Track A proposal looser than the stop in force on the position is refused and leaves the stop untouched (long and
        short), default OFF is an exact identity, altered Track A/B parameters fail closed, protection flags follow the runtime
        configuration."""
        p = subprocess.run([_dotnet(), str(self.dll), "--selftest"], capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout[-3000:] + p.stderr[-1500:])
        self.assertIn("SELFTEST_ALL_PASS", p.stdout)
        for name in ("EXPAB_W2E_DEFAULT_OFF_EXACT_IDENTITY", "EXPAB_W2E_EXIT_AFTER_WINDOW_END_FAILS_CLOSED_BOUNDARY_ALLOWED",
                     "EXPAB_W2E_STOP_RELAXATION_REFUSED_BEHAVIOURAL", "EXPAB_W2E_STOP_RELAXATION_REFUSED_SHORT",
                     "EXPAB_W2E_PARAMETERS_NOT_PREREGISTERED_FAIL_CLOSED", "EXPAB_W2E_PROTECTION_FLAGS_OBSERVED_FROM_RUNTIME_CONFIG",
                     "EXPAB_W2E_PROTECTIONS_REQUIRED"):
            self.assertIn("PASS " + name + "\n", p.stdout, name)
            self.assertNotIn("FAIL " + name, p.stdout, name)

if __name__ == "__main__":
    unittest.main()
