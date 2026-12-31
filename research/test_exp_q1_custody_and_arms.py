"""EXP-Q1 custody integration (exp_q1_* sealed, never public) + opt-in arms C'/D (digest identical when OFF).

SYNTHETIC data only (repo fixtures). No Dev/OOS data, no GitHub, no network. Nothing is ever unsealed/decrypted:
sealing is verified through SEALED_MANIFEST plain hashes, plaintext deletion and SHA256SUMS. Economic: UNDEMONSTRATED.
    python3 -m unittest research.test_exp_q1_custody_and_arms -v
"""
import csv
import filecmp
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import expq1_reconcile as rec  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import test_exp_q1_passive_attribution as P  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402

Q1 = ev.EXP_Q1_PRIVATE_FILES
INFO = ["AAPL.US", "ETHUSD"]


class ExpQ1CustodyIntegration(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expq1-custody-"))
        cls.plain = cls.tmp / "plain"
        cls.plain.mkdir()
        T.write_ticks(cls.plain / "annual-ticks.bin.gz", T.gen_records())
        (cls.plain / "FIXTURE.json").write_text(json.dumps({"label": "SYNTHETIC_NOT_BROKER_DATA"}))
        ev.write_json(cls.plain / "shared" / "terms.json", T.custody_terms())
        os.environ.setdefault("PATH", "")
        if shutil.which("dotnet") is None:
            os.environ["PATH"] = "/workspace/tools/dotnet:" + os.environ["PATH"]

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def _evaluate(self, name, extra):
        work, out = self.tmp / ("work-" + name), self.tmp / ("out-" + name)
        work.mkdir(exist_ok=True)
        args = ["evaluate", "--allow-captured-terms-for-sensitivity", "--out", str(out), "--plain-root", str(self.plain), "--work", str(work),
                "--scratch", str(self.tmp / ("scratch-" + name)), "--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"] + extra
        with mock.patch.dict(os.environ, {"MXM_WAVE2_PLAN": ""}):
            try:
                rc = ev.main(args)
            except SystemExit as e:
                rc = e.code if isinstance(e.code, int) else 1
        return rc, work, out

    def test_off_is_unchanged_and_on_is_reconciled_private_and_sealed(self):
        rc0, w0, o0 = self._evaluate("off", [])
        rc1, w1, o1 = self._evaluate("on", ["--exp-q1-attribution"])
        self.assertEqual((rc0, rc1), (0, 0))
        led0, led1 = w0 / "private-ledgers", w1 / "private-ledgers"
        self.assertFalse(any((led0 / n).exists() for n in Q1))
        for n in ("cycles.csv", "equity_daily.csv"):
            self.assertTrue(filecmp.cmp(led0 / n, led1 / n, shallow=False), n)
        self.assertTrue(filecmp.cmp(o0 / "native_summary.json", o1 / "native_summary.json", shallow=False))
        r0 = json.loads((o0 / "wave2_custody_evaluation.json").read_text())
        r1 = json.loads((o1 / "wave2_custody_evaluation.json").read_text())
        self.assertFalse(r0["expQ1"]["enabled"])
        self.assertTrue(r1["expQ1"]["enabled"] and r1["expQ1"]["reconciled"])
        self.assertFalse(r1["expQ1"]["arms"]["decisionChanging"])
        self.assertEqual(r1["expQ1"]["economicVerdict"], "UNDEMONSTRATED")
        for o in (o0, o1):
            self.assertFalse([p for p in o.rglob("*") if p.name in Q1 or p.name in ("cycles.csv", "equity_daily.csv")])
        pre = {n: ev.sha256_file(led1 / n) for n in Q1}
        self.assertEqual(pre, r1["expQ1"]["privateFiles"])
        self.assertEqual({n: r1["privateLedgers"][n] for n in Q1}, pre)
        # seal fails closed without key: plaintext kept, nothing sealed
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": "", "GITHUB_RUN_ID": ""}):
            self.assertEqual(ev.main(["seal", "--work", str(w1)]), 1)
        self.assertTrue(all((led1 / n).exists() for n in Q1))
        key = T.test_key()
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": key.decode(), "GITHUB_RUN_ID": "4242424242"}):
            self.assertEqual(ev.main(["seal", "--work", str(w1)]), 0)
        self.assertFalse(led1.exists())
        man = json.loads((o1 / "sealed" / "SEALED_MANIFEST.json").read_text())
        listed = {l.split(None, 1)[1].strip() for l in (o1 / "SHA256SUMS").read_text().splitlines()}
        for n in Q1:
            self.assertEqual(man["files"][n]["plainSha256"], pre[n])
            sealed = o1 / "sealed" / (n + ".sealed")
            self.assertTrue(sealed.is_file())
            self.assertNotEqual(ev.sha256_file(sealed), pre[n])
            self.assertIn("./sealed/%s.sealed" % n, listed)
        self.assertFalse([p for p in o1.rglob("*") if p.name in Q1])
        chk = subprocess.run(["sha256sum", "-c", "SHA256SUMS"], cwd=str(o1), capture_output=True)
        self.assertEqual(chk.returncode, 0, chk.stdout)

    def test_reconcile_failure_fails_closed_before_ledgers_move(self):
        with mock.patch.object(rec, "reconcile", return_value=(["forced"], {})):
            rc, w, o = self._evaluate("recfail", ["--exp-q1-attribution"])
        self.assertNotEqual(rc, 0)
        self.assertEqual(json.loads((o / "status.json").read_text())["code"], "EXP_Q1_RECONCILE_FAILED")
        self.assertFalse(any((w / "private-ledgers" / n).exists() for n in Q1))
        self.assertFalse((o / "wave2_custody_evaluation.json").exists())

    def test_arm_symbols_must_be_in_roster(self):
        rc, _, o = self._evaluate("badarm", ["--exp-q1-informational-symbols", "NOT_A_SYMBOL"])
        self.assertNotEqual(rc, 0)
        self.assertEqual(json.loads((o / "status.json").read_text())["code"], "EXP_Q1_INFORMATIONAL_SYMBOL_NOT_IN_ROSTER")

    def test_arms_pass_through_and_are_declared_decision_changing(self):
        rc, w, o = self._evaluate("arms", ["--exp-q1-attribution", "--exp-q1-informational-symbols", *INFO,
                                           "--exp-q1-residual-horizon-ablation"])
        self.assertEqual(rc, 0)
        rep = json.loads((o / "wave2_custody_evaluation.json").read_text())
        self.assertEqual(rep["expQ1"]["arms"]["informationalOnlySymbols"], sorted(INFO))
        self.assertTrue(rep["expQ1"]["arms"]["residualHorizonAblation"] and rep["expQ1"]["arms"]["decisionChanging"])
        tel = json.loads((o / "native_summary.json").read_text())["expQ1Arms"]
        self.assertEqual(tel["informationalOnlySymbols"], sorted(INFO))
        self.assertTrue(tel["residualHorizonAblation"])


class ExpQ1ArmsNative(unittest.TestCase):
    """Native arms on the instrumented Wave2Eval vs a baseline built from main (reuses the passive test fixture)."""
    MODES = ("CompactAlpha", "MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown")

    @classmethod
    def setUpClass(cls):
        P.ExpQ1PassiveAttribution.setUpClass.__func__(cls)  # builds baseline + instrumented, runs base/off/on

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)


    @classmethod
    def _run2(cls, dll, mode, name, extra, attr):
        out = cls.tmp / ("arm-%s-%s" % (mode, name))
        cfg = cls.tmp / ("cfg-arm-%s-%s.json" % (mode, name))
        c = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
             "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + P.DAYS * T.DAY, "dataLabel": "SYNTHETIC_TEST",
             "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        c.update(extra)
        cfg.write_text(json.dumps(c))
        cmd = [P._dotnet(), str(dll), "--h1", str(cls.h1), "--m5", str(cls.m5), "--terms", str(cls.terms), "--config", str(cfg), "--out", str(out)]
        adir = cls.tmp / ("arm-attr-%s-%s" % (mode, name))
        if attr:
            cmd += ["--exp-q1-attribution", str(adir)]
        p = subprocess.run(cmd, capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "attr": adir, "stderr": p.stderr}

    _run = classmethod(P.ExpQ1PassiveAttribution._run.__func__)

    def test_flags_off_or_explicit_false_are_byte_identical_to_baseline(self):
        for mode in self.MODES:
            base = self.runs[(mode, "base")]["out"]
            r = self._run2(self.dll, mode, "explicit-false", {"expQ1ResidualHorizonAblation": False}, False)
            self.assertEqual(r["rc"], 0)
            for name in P.NATIVE_FILES:
                self.assertTrue(filecmp.cmp(base / name, r["out"] / name, shallow=False), (mode, name))
            for v in ("off", "on"):  # absent flags (recorder off / on)
                for name in P.NATIVE_FILES:
                    self.assertTrue(filecmp.cmp(base / name, self.runs[(mode, v)]["out"] / name, shallow=False), (mode, v, name))

    def test_cprime_blocks_monetary_admission_only(self):
        r = self._run2(self.dll, "CompactAlpha", "cprime", {"expQ1InformationalOnlySymbols": INFO}, True)
        self.assertEqual(r["rc"], 0, r["stderr"])
        cyc = list(csv.DictReader((r["out"] / "cycles.csv").read_text().splitlines()))
        self.assertFalse([c for c in cyc if c["symbol"] in INFO])
        tel = json.loads((r["out"] / "native_summary.json").read_text())["expQ1Arms"]
        self.assertGreater(tel["informationalOnlyRejects"], 0)
        self.assertTrue(tel["decisionChanging"])
        errs, _ = rec.reconcile(r["out"], r["attr"])
        self.assertEqual(errs, [])
        ops = list(csv.DictReader((r["attr"] / "exp_q1_opportunities.csv").read_text().splitlines()))
        self.assertTrue(any(o["symbol"] in INFO and o["final_reason"] == "REJECT_EXPQ1_INFORMATIONAL_ONLY" for o in ops))
        self.assertFalse(any(o["symbol"] in INFO and o["position_id"] for o in ops))

    def test_d_scales_aligned_residual_and_reports_telemetry(self):
        r = self._run2(self.dll, "CompactAlpha", "d", {"expQ1ResidualHorizonAblation": True}, True)
        self.assertEqual(r["rc"], 0, r["stderr"])
        tel = json.loads((r["out"] / "native_summary.json").read_text())["expQ1Arms"]
        self.assertGreater(tel["residualHorizonAlignedEvaluations"], 0)
        self.assertGreater(tel["residualHorizonScaledEvaluations"], 0)
        self.assertTrue(0.0 < tel["residualHorizonMeanFactor"] <= 1.0)
        self.assertEqual(rec.reconcile(r["out"], r["attr"])[0], [])

    def test_invalid_arm_config_fails_closed(self):
        for extra, code in (({"expQ1InformationalOnlySymbols": ["NOPE"]}, "INPUT_EXPQ1_INFORMATIONAL_SYMBOL_UNKNOWN"),
                            ({"expQ1InformationalOnlySymbols": []}, "INPUT_EXPQ1_INFORMATIONAL_SYMBOLS_EMPTY"),
                            ({"expQ1ResidualHorizonAblation": "yes"}, "INPUT_EXPQ1_RESIDUAL_HORIZON_INVALID")):
            r = self._run2(self.dll, "CompactAlpha", "bad", extra, False)
            self.assertNotEqual(r["rc"], 0)
            self.assertIn(code, r["stderr"])
            self.assertFalse((r["out"] / "native_summary.json").exists())


if __name__ == "__main__":
    unittest.main()
