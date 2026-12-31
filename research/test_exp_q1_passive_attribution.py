"""EXP-Q1 passive attribution: passivity + reconciliation witnesses on SYNTHETIC data only.

Run from the repository root (dotnet 10 at /workspace/tools/dotnet or on PATH):
    python3 -m unittest research.test_exp_q1_passive_attribution -v
- Builds the instrumented Wave2Eval and a baseline Wave2Eval from MXM_EXPQ1_BASELINE_REF (default main 5ff3af1f, which contains #1276 E14/E180 ManagementSignals).
- Proves on synthetic data (SYNTHETIC_NOT_BROKER_DATA) that native_summary.json (incl. decisionDigestSha256), cycles.csv
  and equity_daily.csv are byte-identical to the baseline with the recorder OFF and ON.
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

from research import expq1_diff_lint as lint  # noqa: E402
from research import expq1_reconcile as rec  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402

BASE_REF = os.environ.get("MXM_EXPQ1_BASELINE_REF", "5ff3af1fcf9e8582c42beef60fc236439bca7740")  # main after #1276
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
        # Wave 1A (PR #1300, audit M4/M5): copy EVERY tracked file of research/wave2eval at BASE_REF (not a fixed 3-file list),
        # so the baseline can be re-pointed (MXM_EXPQ1_BASELINE_REF) to any later main, e.g. the #1300 merge commit.
        names = subprocess.run(["git", "-C", str(ROOT), "ls-tree", "--name-only", BASE_REF, "research/wave2eval/"],
                               capture_output=True, text=True, check=True).stdout.split()
        for path in names:
            name = path.rsplit("/", 1)[-1]
            if not (name.endswith(".cs") or name.endswith(".csproj")):
                continue
            blob = subprocess.run(["git", "-C", str(ROOT), "show", "%s:%s" % (BASE_REF, path)],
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
                                   "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}))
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
        """IA3-m1: every changed line of Program.cs must be an EXACT permitted form (structural lint, not substring)."""
        self.assertEqual(lint.lint(lint.diff_against(ROOT, BASE_REF)), [])
        self.assertIn("economicVerdict", (ROOT / "research" / "wave2eval" / "ExpQ1PassiveRecorder.cs").read_text())

    def test_lint_negative_controls_reject_non_permitted_lines(self):
        """IA3-m1 negative control: lines that merely contain 'q1' (or hide work in a hook) are rejected."""
        bad_added = [
            '                if (q1 is not null) positions.Clear();',
            '                positions.Clear(); // q1',
            '                q1?.Decision("H1", closeTime, s.Symbol, s.Horizon, s.Direction, positions.RemoveAll(x => true).ToString());',
            '                q1?.Decision("H1", closeTime, s.Symbol, s.Horizon, s.Direction, reason); cash = 0m;',
            '                q1?.Admit("H1", closeTime, s.Symbol, s.Horizon, s.Direction, seq++, positions[^1].Units, positions[^1].EntryMid, pf.Cv);',
            '                q1?.Decision("H1", closeTime, s.Symbol, s.Horizon, s.Direction, reason); // q1',
            '            var q1Hidden = positions.Count; // EXP-Q1',
            '            if (expQ1Arms.AnyEnabled) cash = 0m;',
        ]
        for line in bad_added:
            self.assertNotEqual(lint.lint("@@ -1,0 +1,1 @@\n+" + line + "\n"), [], line)
        guarded = ["            if (q1 is not null)", "                foreach (var q1c in rawCandidates)",
                   '                    q1.Opportunity("H1", closeTime, positions.Count.ToString());']
        self.assertNotEqual(lint.lint("@@ -1,0 +1,3 @@\n" + "".join("+" + g + "\n" for g in guarded)), [])
        guarded_ok = guarded[:2] + ['                    q1.Opportunity("H1", closeTime, q1c.Symbol, q1c.Horizon, q1c.Direction);']
        self.assertEqual(lint.lint("@@ -1,0 +1,3 @@\n" + "".join("+" + g + "\n" for g in guarded_ok)), [])
        # a baseline line altered under cover of an inline hook is rejected; the pure inline hook is accepted
        old = '                if (stopDistance <= 0m) { Count("SKIP_ZERO_STOP"); continue; }'
        hook = ' q1?.Decision("H1", closeTime, s.Symbol, s.Horizon, s.Direction, "SKIP_ZERO_STOP");'
        altered = old.replace('"SKIP_ZERO_STOP"); continue;', '"SKIP_ZERO_STOP_X");' + hook + ' continue;')
        self.assertNotEqual(lint.lint("@@ -1 +1 @@\n-" + old + "\n+" + altered + "\n"), [])
        pure = old.replace('"SKIP_ZERO_STOP"); continue;', '"SKIP_ZERO_STOP");' + hook + ' continue;')
        self.assertEqual(lint.lint("@@ -1 +1 @@\n-" + old + "\n+" + pure + "\n"), [])
        # a removed baseline line with no permitted replacement is rejected
        self.assertNotEqual(lint.lint("@@ -1 +0,0 @@\n-" + old + "\n"), [])


if __name__ == "__main__":
    unittest.main()
