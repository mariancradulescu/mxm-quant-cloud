"""R1 Dev remediation (complete-cycle calibration feed): default-OFF identity + opt-in witnesses on SYNTHETIC data only.

Run from the repository root (dotnet 10 at /workspace/tools/dotnet or on PATH):
    python3 -m unittest research.test_remediation_r1_cycle_feed -v
- Builds the current Wave2Eval and a baseline Wave2Eval from MXM_R1_BASELINE_REF (default main eb0e2368).
- Proves that, with the flag absent and with the flag explicitly false, native_summary.json (incl. decisionDigestSha256),
  cycles.csv and equity_daily.csv are byte-identical to the baseline (historical N1 cannot change silently).
- With the flag on: run succeeds, telemetry declares decisionChanging=true / riskLimitsChanged=false / UNDEMONSTRATED.
- An invalid flag value fails closed (non-zero exit).
- Never touches Dev/OOS data, sealed collections, GitHub or any network resource. Economic status stays UNDEMONSTRATED.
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

BASE_REF = os.environ.get("MXM_R1_BASELINE_REF", "eb0e23689915e873d3425d0fd1dcbbf1ce0833b1")  # main after #1282
MODES = ("CompactAlpha", "MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown")
NATIVE_FILES = ("native_summary.json", "cycles.csv", "equity_daily.csv")
FLAG = "remediationCompleteCycleCalibrationFeed"
DAYS = 70


def _dotnet():
    return shutil.which("dotnet") or "/workspace/tools/dotnet/dotnet"


def _build(project_dir: Path, out: Path):
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    p = subprocess.run([_dotnet(), "build", str(project_dir), "-c", "Release", "-p:TreatWarningsAsErrors=true", "-o", str(out), "-nologo"],
                       env=env, capture_output=True, text=True)
    if p.returncode != 0:
        raise RuntimeError("build failed: " + p.stdout[-2000:])
    return out / "Wave2Eval.dll"


class RemediationR1CycleFeed(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="r1feed-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-r1")
        cls.base_proj = ROOT / "research" / ("_r1_baseline_" + next(tempfile._get_candidate_names()))
        cls.base_proj.mkdir()
        try:
            listing = subprocess.run(["git", "-C", str(ROOT), "ls-tree", "--name-only", BASE_REF, "research/wave2eval/"],
                                     capture_output=True, check=True, text=True).stdout.split()
            for path in listing:
                name = Path(path).name
                blob = subprocess.run(["git", "-C", str(ROOT), "show", "%s:%s" % (BASE_REF, path)], capture_output=True, check=True).stdout
                (cls.base_proj / name).write_bytes(blob)
            cls.base_dll = _build(cls.base_proj, cls.tmp / "bin-baseline")
        finally:
            shutil.rmtree(cls.base_proj, ignore_errors=True)
        cls.runs = {}
        for mode in MODES:
            cls.runs[(mode, "base")] = cls._run(cls.base_dll, mode, "base", None)
            cls.runs[(mode, "absent")] = cls._run(cls.dll, mode, "absent", None)
            cls.runs[(mode, "false")] = cls._run(cls.dll, mode, "false", False)
            cls.runs[(mode, "on")] = cls._run(cls.dll, mode, "on", True)
        cls.runs[("CompactAlpha", "invalid")] = cls._run(cls.dll, "CompactAlpha", "invalid", "yes")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def _run(cls, dll, mode, variant, flag):
        out = cls.tmp / ("out-%s-%s" % (mode, variant))
        cfg = cls.tmp / ("cfg-%s-%s.json" % (mode, variant))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY, "dataLabel": "SYNTHETIC_TEST",
                "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        if flag is not None:
            body[FLAG] = flag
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
                self.assertNotIn("remediationR1", self._summary(r), (mode, variant))

    def test_flag_on_runs_and_declares_scope(self):
        for mode in MODES:
            r = self.runs[(mode, "on")]
            self.assertEqual(r["rc"], 0, (mode, r["stdout"]))
            tel = self._summary(r)["remediationR1"]
            self.assertTrue(tel["enabled"])
            self.assertTrue(tel["decisionChanging"])
            self.assertFalse(tel["riskLimitsChanged"])
            self.assertEqual(tel["economicVerdict"], "UNDEMONSTRATED")
            self.assertGreaterEqual(tel["closesObserved"], tel["closesWithPartials"])
            self.assertEqual(tel["invalidObservationsKeptLegacy"], 0, mode)

    def test_flag_on_preserves_risk_certification(self):
        for mode in MODES:
            s = self._summary(self.runs[(mode, "on")])
            self.assertLess(float(s["maxContinuousDrawdownFraction"]), 0.30, mode)
            self.assertEqual(int(s["drawdownBreachEventsAtOrAbove30Pct"]), 0, mode)

    def test_invalid_flag_fails_closed(self):
        self.assertNotEqual(self.runs[("CompactAlpha", "invalid")]["rc"], 0)


if __name__ == "__main__":
    unittest.main()
