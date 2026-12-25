"""EXP-C1 Causal Constraint Cleanup: default-OFF byte identity + opt-in witnesses on SYNTHETIC data only.

Run from the repository root (dotnet 10 at /workspace/tools/dotnet or on PATH):
    python3 -m unittest research.test_exp_c1_constraint_cleanup -v
- Builds the current Wave2Eval and a baseline Wave2Eval from a FULL git archive of MXM_EXPC1_BASELINE_REF
  (default main 1e67efaf), so the baseline uses the baseline Mxm.Core, not the modified one.
- Flag absent and flag explicitly false: native_summary.json (incl. decisionDigestSha256), cycles.csv and
  equity_daily.csv are byte-identical to the baseline.
- Flag on: run succeeds, DD < 30%, telemetry declares decisionChanging=true / allocatorUnchanged=true / UNDEMONSTRATED.
- An invalid flag value fails closed (non-zero exit).
- Never touches Dev/OOS data, sealed collections, GitHub or any network resource. Economic status stays UNDEMONSTRATED.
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
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402

BASE_REF = os.environ.get("MXM_EXPC1_BASELINE_REF", "1e67efaf5f2816ce8001cd22e22ace9c96354d01")
MODES = ("CompactAlpha", "MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown")
NATIVE_FILES = ("native_summary.json", "cycles.csv", "equity_daily.csv")
FLAG = "expC1CausalConstraintCleanup"
TELEMETRY = "expC1ConstraintCleanup"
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


class ExpC1ConstraintCleanup(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expc1-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-head")
        base_tree = cls.tmp / "baseline-tree"
        base_tree.mkdir()
        tar_path = cls.tmp / "baseline.tar"
        subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", "-o", str(tar_path), BASE_REF], check=True)
        with tarfile.open(tar_path) as tf:
            if sys.version_info >= (3, 12):
                tf.extractall(base_tree, filter="data")
            else:
                tf.extractall(base_tree)
        cls.base_dll = _build(base_tree / "research" / "wave2eval", cls.tmp / "bin-baseline")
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
                "projectCurrentTariffBackward": True, "signalEngineMode": mode}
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
                self.assertNotIn(TELEMETRY, self._summary(r), (mode, variant))

    def test_flag_on_runs_and_declares_scope(self):
        for mode in MODES:
            r = self.runs[(mode, "on")]
            self.assertEqual(r["rc"], 0, (mode, r["stdout"]))
            tel = self._summary(r)[TELEMETRY]
            self.assertTrue(tel["enabled"])
            self.assertTrue(tel["decisionChanging"])
            self.assertFalse(tel["ownerSpecInvariantsChanged"])
            self.assertTrue(tel["allocatorUnchanged"])
            self.assertEqual(tel["economicVerdict"], "UNDEMONSTRATED")
            self.assertGreater(tel["snapshotsWithInputs"], 0, mode)

    def test_flag_on_preserves_risk_certification(self):
        for mode in MODES:
            s = self._summary(self.runs[(mode, "on")])
            self.assertLess(float(s["maxContinuousDrawdownFraction"]), 0.30, mode)
            self.assertEqual(int(s["drawdownBreachEventsAtOrAbove30Pct"]), 0, mode)

    def test_invalid_flag_fails_closed(self):
        self.assertNotEqual(self.runs[("CompactAlpha", "invalid")]["rc"], 0)


if __name__ == "__main__":
    unittest.main()
