"""EXP-Q1 passive attribution: passivity + reconciliation witnesses on SYNTHETIC data only.

Run from the repository root (dotnet 10 at /workspace/tools/dotnet or on PATH):
    python3 -m unittest research.test_exp_q1_passive_attribution -v
- Builds the instrumented Wave2Eval and a baseline Wave2Eval from MXM_EXPQ1_BASELINE_REF (default main 0e85f67d).
- Proves on synthetic data (SYNTHETIC_NOT_BROKER_DATA) that native_summary.json (incl. decisionDigestSha256), cycles.csv
  and equity_daily.csv are byte-identical to the baseline with the recorder OFF and ON.
- Never touches Dev/OOS data, sealed collections, GitHub or any network resource. Economic status stays UNDEMONSTRATED.
"""
import filecmp
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import expq1_reconcile as rec  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402

BASE_REF = os.environ.get("MXM_EXPQ1_BASELINE_REF", "0e85f67dcac2513d96cd452a557066eab8f87c34")
MODES = ("CompactAlpha", "MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown")
EMPTY_SHA256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
NATIVE_FILES = ("native_summary.json", "cycles.csv", "equity_daily.csv")
DAYS = 70


def _dotnet():
    d = shutil.which("dotnet")
    return d or "/workspace/tools/dotnet/dotnet"


def _build(project_dir: Path, out: Path):
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    p = subprocess.run([_dotnet(), "build", str(project_dir), "-c", "Release", "-p:TreatWarningsAsErrors=true", "-o", str(out), "-nologo"],
                       env=env, capture_output=True, text=True)
    if p.returncode != 0:
        raise RuntimeError("build failed: " + p.stdout[-2000:])
    return out / "Wave2Eval.dll"


class ExpQ1PassiveAttribution(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expq1-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-expq1")
        # Baseline project: a sibling of research/wave2eval so ../../src/Mxm.Core resolves to the SAME product sources.
        cls.base_proj = ROOT / "research" / ("_expq1_baseline_" + next(tempfile._get_candidate_names()))
        cls.base_proj.mkdir()
        for name in ("Wave2Eval.csproj", "GlobalUsings.cs", "Program.cs"):
            blob = subprocess.run(["git", "-C", str(ROOT), "show", "%s:research/wave2eval/%s" % (BASE_REF, name)],
                                  capture_output=True, check=True).stdout
            (cls.base_proj / name).write_bytes(blob)
        try:
            cls.base_dll = _build(cls.base_proj, cls.tmp / "bin-baseline")
        finally:
            shutil.rmtree(cls.base_proj, ignore_errors=True)
        cls.runs = {}
        for mode in MODES:
            for variant, dll, attr in (("base", cls.base_dll, False), ("off", cls.dll, False), ("on", cls.dll, True)):
                cls.runs[(mode, variant)] = cls._run(dll, mode, variant, attr)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def _run(cls, dll, mode, variant, attr):
        out = cls.tmp / ("out-%s-%s" % (mode, variant))
        cfg = cls.tmp / ("cfg-%s.json" % mode)
        cfg.write_text(json.dumps({"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                                   "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY, "dataLabel": "SYNTHETIC_TEST",
                                   "projectCurrentTariffBackward": True, "signalEngineMode": mode}))
        cmd = [_dotnet(), str(dll), "--h1", str(cls.h1), "--m5", str(cls.m5), "--terms", str(cls.terms), "--config", str(cfg), "--out", str(out)]
        adir = cls.tmp / ("attr-%s" % mode)
        if attr:
            cmd += ["--exp-q1-attribution", str(adir)]
        rc = subprocess.run(cmd, capture_output=True).returncode
        return {"rc": rc, "out": out, "attr": adir if attr else None}

    def _digest(self, out):
        return rec._find(json.loads((out / "native_summary.json").read_text()), "decisionDigestSha256")

    def test_native_outputs_and_executive_digest_identical_to_baseline(self):
        for mode in MODES:
            base = self.runs[(mode, "base")]
            self.assertEqual(base["rc"], 0, mode)
            self.assertNotEqual(self._digest(base["out"]), EMPTY_SHA256, mode + ": executive digest must be non-trivial")
            for variant in ("off", "on"):
                r = self.runs[(mode, variant)]
                self.assertEqual(r["rc"], 0, (mode, variant))
                self.assertEqual(self._digest(r["out"]), self._digest(base["out"]), (mode, variant))
                for name in NATIVE_FILES:
                    self.assertTrue(filecmp.cmp(base["out"] / name, r["out"] / name, shallow=False), (mode, variant, name))
                self.assertEqual(sorted(p.name for p in r["out"].iterdir()), sorted(p.name for p in base["out"].iterdir()), (mode, variant))

    def test_registry_reconciles_exactly_with_native_ledger(self):
        for mode in MODES:
            r = self.runs[(mode, "on")]
            errs, info = rec.reconcile(r["out"], r["attr"])
            self.assertEqual(errs, [], mode)
            self.assertGreater(info["positions"], 0, mode)

    def test_recorder_off_writes_nothing(self):
        for mode in MODES:
            off = self.runs[(mode, "off")]["out"]
            self.assertFalse(any(p.name.startswith("exp_q1") for p in off.iterdir()), mode)

    def test_tamper_is_detected(self):
        r = self.runs[(MODES[0], "on")]
        t = self.tmp / "tamper"
        shutil.copytree(r["attr"], t, dirs_exist_ok=True)
        rows = (t / "exp_q1_executed.csv").read_text().splitlines()
        hdr = rows[0].split(",")
        i = hdr.index("net_eur")
        f = rows[1].split(",")
        f[i] = str(float(f[i]) + 1.0)
        rows[1] = ",".join(f)
        (t / "exp_q1_executed.csv").write_text("\n".join(rows) + "\n")
        errs, _ = rec.reconcile(r["out"], t)
        self.assertTrue(any(e.startswith("sha256") for e in errs), errs)
        self.assertTrue(any("sum net_eur" in e for e in errs), errs)

    def test_selftest_still_passes(self):
        p = subprocess.run([_dotnet(), str(self.dll), "--selftest"], capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout[-2000:])
        self.assertIn("SELFTEST_ALL_PASS", p.stdout)

    def test_program_diff_is_hook_only(self):
        """Every changed line of Program.cs vs the baseline must be a q1 hook (or the declared Run/Main plumbing)."""
        diff = subprocess.run(["git", "-C", str(ROOT), "diff", "-U0", BASE_REF, "--", "research/wave2eval/Program.cs"],
                              capture_output=True, text=True, check=True).stdout
        allowed_plain = {
            "        string? expQ1AttributionDir = null)",
            "                opt.GetValueOrDefault(\"exp-q1-attribution\"));",
            "    private static int Run(string h1Path, string m5Path, string termsPath, string configPath, string outDir, string? gapsPath,",
            "            return Run(opt[\"h1\"], opt[\"m5\"], opt[\"terms\"], opt[\"config\"], opt[\"out\"], opt.GetValueOrDefault(\"gaps\"),",
        }
        removed, added = [], []
        for line in diff.splitlines():
            if line.startswith("+++") or line.startswith("---"):
                continue
            if line.startswith("-"):
                removed.append(line[1:])
            elif line.startswith("+"):
                added.append(line[1:])
        for a in added:
            self.assertTrue("q1" in a or a in allowed_plain or a.strip().startswith("//"), "non-hook line added: " + a)
        # every removed baseline line must reappear verbatim once the inline q1 hook call is stripped (or be Run/Main plumbing)
        stripped = {re.sub(r"\s?q1\?\.\w+\([^;]*\);", "", a) for a in added}
        for rline in removed:
            ok = rline in stripped or rline.strip().startswith(("private static int Run(", "return Run("))
            self.assertTrue(ok, "baseline line altered: " + rline)
        self.assertGreater(len(added), 0)
        self.assertIn("economicVerdict", (ROOT / "research" / "wave2eval" / "ExpQ1PassiveRecorder.cs").read_text())


if __name__ == "__main__":
    unittest.main()
