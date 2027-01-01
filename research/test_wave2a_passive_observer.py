"""Wave 2A passive multi-engine / multi-horizon IC observer: native identity + decision-neutrality, workflow, reading, gates.

SYNTHETIC data only. Run from the repository root:
    python3 -m unittest research.test_wave2a_passive_observer -v
- Baseline Wave2Eval from MXM_WAVE2A_BASELINE_REF (default origin/main 032b95c0, main after PR #1299; m-6 re-baseline from c2fdf9ff).
- Flag absent / explicitly false: native_summary.json (incl. decisionDigestSha256), cycles.csv, equity_daily.csv byte-identical.
- Flag on: cycles.csv, equity_daily.csv and native_summary.json minus "expWave2aPassiveObserver" byte-identical (decision-neutral).
- Telemetry: aggregates only, schema/passivity flags, native IC reconciled with the Python reading, outcomes <= window end.
- Workflow: boolean input default false, Dev-only, exclusivity, plan key only when true.
- Reading: preregistered IC_req derivation from RC-2 section 5, Holm step-down, same-sign gate, n_eff floor, fail-closed guards.
No Dev/OOS data, no sealed files, no network. Economic UNDEMONSTRATED.
"""
import filecmp
import json
import math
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
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import wave2a_passive_observer_reading as R  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, NATIVE_FILES, DAYS  # noqa: E402
from research.test_exp_q1_dev_profile import _plan  # noqa: E402
from research.floorguard_a_off_exception import floorguard_a_exception_applies  # noqa: E402

BASE_REF = os.environ.get("MXM_WAVE2A_BASELINE_REF", "032b95c091821a1cef0c2d2febaa8bd4f7be4ec5")  # main after PR #1299 (m-6 re-baseline; was c2fdf9ff)
# CI (verify.yml) sets MXM_WAVE2A_CROSS_REVISION=0 when the change does not touch the observer: the two cross-revision checks
# (default-OFF byte identity vs BASE_REF build, Program.cs diff lint vs BASE_REF) are then skipped EXPLICITLY (reported as skipped).
CROSS_REVISION = os.environ.get("MXM_WAVE2A_CROSS_REVISION", "1") != "0"
CROSS_REVISION_SKIP = "MXM_WAVE2A_CROSS_REVISION=0: change does not touch the Wave 2A observer (cross-revision checks not applicable)"
KEY = R.CONFIG_KEY
SKEY = R.SUMMARY_KEY
WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
GH_EXPR = "$" + "{{ inputs.exp_wave2a_passive_observer }}"


class _SkipBaseline(Exception):
    pass


class Wave2ANative(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="w2a-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-w2a")
        cls.base_proj = ROOT / "research" / ("_w2a_baseline_" + next(tempfile._get_candidate_names()))
        cls.base_proj.mkdir()
        cls.base_dll = None
        try:
            if not CROSS_REVISION:
                raise _SkipBaseline()
            listing = subprocess.run(["git", "-C", str(ROOT), "ls-tree", "--name-only", BASE_REF, "research/wave2eval/"],
                                     capture_output=True, check=True, text=True).stdout.split()
            for path in listing:
                blob = subprocess.run(["git", "-C", str(ROOT), "show", "%s:%s" % (BASE_REF, path)], capture_output=True, check=True).stdout
                (cls.base_proj / Path(path).name).write_bytes(blob)
            cls.base_dll = _build(cls.base_proj, cls.tmp / "bin-baseline")
        except _SkipBaseline:
            pass
        finally:
            shutil.rmtree(cls.base_proj, ignore_errors=True)
        cls.runs = {}
        for mode in MODES:
            if cls.base_dll is not None:
                cls.runs[(mode, "base")] = cls._run(cls.base_dll, mode, "base", {})
            cls.runs[(mode, "absent")] = cls._run(cls.dll, mode, "absent", {})
            cls.runs[(mode, "false")] = cls._run(cls.dll, mode, "false", {KEY: False})
            cls.runs[(mode, "on")] = cls._run(cls.dll, mode, "on", {KEY: True})
        cls.runs[("CompactAlpha", "invalid")] = cls._run(cls.dll, "CompactAlpha", "invalid", {KEY: "yes"})

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def _run(cls, dll, mode, variant, flags):
        out = cls.tmp / ("out-%s-%s" % (mode, variant))
        cfg = cls.tmp / ("cfg-%s-%s.json" % (mode, variant))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        cmd = [_dotnet(), str(dll), "--h1", str(cls.h1), "--m5", str(cls.m5), "--terms", str(cls.terms), "--config", str(cfg), "--out", str(out)]
        p = subprocess.run(cmd, capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "stdout": p.stdout[-1500:] + p.stderr[-1500:], "endMs": body["endMs"]}

    def _summary(self, run):
        return json.loads((run["out"] / "native_summary.json").read_text())

    def test_default_off_byte_identical_to_main(self):
        if not CROSS_REVISION:
            self.skipTest(CROSS_REVISION_SKIP)
        for mode in MODES:
            base = self.runs[(mode, "base")]
            self.assertEqual(base["rc"], 0, (mode, base["stdout"]))
            for variant in ("absent", "false"):
                r = self.runs[(mode, variant)]
                self.assertEqual(r["rc"], 0, (mode, variant, r["stdout"]))
                for name in NATIVE_FILES:
                    if filecmp.cmp(base["out"] / name, r["out"] / name, shallow=False):
                        continue
                    # FloorGuard varianta A: exceptie comuna, doar CompactAlpha, doar diferentele / sha256 declarate exact.
                    self.assertTrue(floorguard_a_exception_applies(
                        mode, name, (base["out"] / name).read_bytes(), (r["out"] / name).read_bytes()), (mode, variant, name))
                self.assertNotIn(SKEY, self._summary(r))

    def test_on_is_decision_neutral(self):
        for mode in MODES:
            off, on = self.runs[(mode, "absent")], self.runs[(mode, "on")]
            self.assertEqual(on["rc"], 0, (mode, on["stdout"]))
            for name in ("cycles.csv", "equity_daily.csv"):
                self.assertTrue(filecmp.cmp(off["out"] / name, on["out"] / name, shallow=False), (mode, name))
            a, b = self._summary(off), self._summary(on)
            self.assertIn(SKEY, b)
            b.pop(SKEY)
            self.assertEqual(json.dumps(a, sort_keys=True), json.dumps(b, sort_keys=True), mode)

    def test_invalid_flag_fails_closed(self):
        r = self.runs[("CompactAlpha", "invalid")]
        self.assertNotEqual(r["rc"], 0)
        self.assertIn("INPUT_WAVE2A_OBSERVER_FLAG_INVALID", r["stdout"])

    def test_telemetry_passive_aggregates_and_reconciled(self):
        for mode in MODES:
            run = self.runs[(mode, "on")]
            t = self._summary(run)[SKEY]
            self.assertFalse(t["decisionChanging"])
            self.assertFalse(t["calibratorFeed"])
            self.assertFalse(t["riskLimitsChanged"])
            self.assertEqual(t["economicVerdict"], "UNDEMONSTRATED")
            self.assertEqual(t["registered"], t["matured"] + t["pendingAtEnd"] + t["staleDropped"])
            self.assertGreater(t["registered"], 0, mode)
            if t["maxOutcomeCloseUtcMs"] is not None:
                self.assertLessEqual(int(t["maxOutcomeCloseUtcMs"]), int(run["endMs"]))
            self.assertEqual(sorted(t["engines"]), sorted(R.ENGINE_OBSERVED_HORIZONS))
            for e in t["engines"].values():
                self.assertEqual(e["runtimeErrors"], 0)
            self.assertIs(t["runValid"], True)
            self.assertEqual(t["invalidReasons"], [])
            matured_all = sum(c["segments"]["ALL"]["nOverlapping"] for c in t["cells"] if "ALL" in c["segments"])
            self.assertEqual(matured_all, t["matured"])
            for c in t["cells"]:
                for seg, s in c["segments"].items():
                    self.assertLessEqual(s["nEffNonOverlap"], s["nOverlapping"])
                    self.assertLessEqual(s["nTimeBlocksNonOverlap"], s["nEffNonOverlap"])
                    self.assertNotIn("symbol", s)  # class-level aggregates only, no per-trade / per-symbol rows
            rd = R.gate_reading(t, run["endMs"])  # validates reconciliation native IC == Python IC from sums
            self.assertEqual(rd["economicVerdict"], "UNDEMONSTRATED")
            self.assertFalse(rd["killVerdictEmitted"])
            for s in R.CRYPTO_BATCH3:
                self.assertEqual(rd["cryptoBatch3"][s]["funding"], "PENDING_BROKER_COLLECTION")
                self.assertFalse(rd["cryptoBatch3"][s]["finalState"])

    def test_engines_actually_connected_on_synthetic(self):
        t = self._summary(self.runs[("CompactAlpha", "on")])[SKEY]
        steps = {e: v["steps"] for e, v in t["engines"].items()}
        self.assertTrue(all(v > 0 for v in steps.values()), steps)


def _seg(ic_target, n, seed):
    """Synthetic native-shaped segment with sums giving IC ~= ic_target (exact sums are what the reading reconciles)."""
    import random
    rnd = random.Random(seed)
    sx = sy = sxx = syy = sxy = 0.0
    for _ in range(n):
        x = rnd.gauss(0, 1)
        y = ic_target * x + math.sqrt(max(0.0, 1 - ic_target ** 2)) * rnd.gauss(0, 1)
        sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y
    sums = {"n": n, "sx": sx, "sy": sy, "sxx": sxx, "syy": syy, "sxy": sxy}
    return {"nOverlapping": n, "nEffNonOverlap": n, "nTimeBlocksNonOverlap": n, "icOverlapping": None,
            "icNonOverlap": R.ic_from_sums(sums), "sumsNonOverlap": sums}


def _telemetry(cells, symbols=(("EURUSD", "FxMajor"), ("US500", "IndexCfd")), max_close=None):
    return {"schema": "mxm.wave2a.passive-multi-engine-observer.v1", "scope": "DEV_WAVE2EVAL_ONLY", "decisionChanging": False,
            "calibratorFeed": False, "riskLimitsChanged": False, "economicVerdict": "UNDEMONSTRATED",
            "windowEndUtcMs": 2_000, "maxOutcomeCloseUtcMs": max_close, "registered": 1000, "runValid": True, "invalidReasons": [],
            "engines": {e: {"observedHorizonsHours": list(h), "runtimeErrors": 0, "disabledAfterError": False, "firstErrorType": None, "recorded": 1}
                        for e, h in R.ENGINE_OBSERVED_HORIZONS.items()},
            "symbolsObserved": [{"symbol": s, "assetClass": c} for s, c in symbols], "cells": cells}


class Wave2AReading(unittest.TestCase):
    def test_ic_req_table_is_rc2_section5_class_median(self):
        self.assertEqual(R.derive_ic_req(), R.IC_REQ)
        self.assertEqual(set(R.IC_REQ), set(R.IC_REQ_MEMBERS))
        for s in R.CRYPTO_BATCH3:
            self.assertNotIn(s, R.RC2_SECTION5_IC_REQ)
        self.assertEqual(R.RC2_REPORT_SHA256, "05569ee70605e539cda8b019a94c33829b328079b2a142d157c53da5d97fa26f")

    def test_holm_matches_definition(self):
        import random
        rnd = random.Random(5)
        for _ in range(200):
            m = rnd.randint(1, 8)
            p = [rnd.choice([rnd.random() * 0.02, rnd.random()]) for _ in range(m)]
            got = R.holm(p, 0.05)
            order = sorted(range(m), key=lambda i: (p[i], i))
            exp = [False] * m
            for k, i in enumerate(order):
                if p[i] <= 0.05 / (m - k):
                    exp[i] = True
                else:
                    break
            self.assertEqual(got, exp)
        self.assertEqual(R.holm([0.001, 0.02, 0.5, 0.01]), [True, True, False, True])
        self.assertEqual(R.holm([0.02, 0.02, 0.02]), [False, False, False])

    def test_family_fixed_126_whatever_the_roster(self):
        fam = R.preregistered_family()
        self.assertEqual(len(fam), 126)
        self.assertEqual(len(fam), 7 * sum(len(h) for h in R.ENGINE_OBSERVED_HORIZONS.values()))
        self.assertEqual(len(set(fam)), 126)
        rd = R.gate_reading(_telemetry([], symbols=(("EURUSD", "FxMajor"),)))
        self.assertEqual(rd["gate"]["familySize"], 126)

    def _cell(self, engine, cls, h, all_ic, q4_ic, y25_ic, n=4000):
        return {"engine": engine, "assetClass": cls, "horizonHours": h,
                "segments": {"ALL": _seg(all_ic, n, 1), "2024Q4": _seg(q4_ic, n // 4, 2), "2025": _seg(y25_ic, 3 * n // 4, 3)}}

    def test_gates(self):
        strong = self._cell("MHTSR", "FxMajor", 24, 0.25, 0.25, 0.25)
        flip = self._cell("ONLINE_RLS", "FxMajor", 24, 0.25, 0.25, -0.2)
        weak = self._cell("PISTAB_B2", "IndexCfd", 24, 0.03, 0.03, 0.03)
        rd = R.gate_reading(_telemetry([strong, flip, weak]))
        by = {(c["engine"], c["assetClass"], c["horizonHours"]): c for c in rd["cells"]}
        self.assertTrue(by[("MHTSR", "FxMajor", 24)]["passes"])
        self.assertFalse(by[("ONLINE_RLS", "FxMajor", 24)]["passes"])
        self.assertFalse(by[("ONLINE_RLS", "FxMajor", 24)]["sameSignBothSegments"])
        self.assertFalse(by[("PISTAB_B2", "IndexCfd", 24)]["passes"])
        self.assertEqual(rd["passingCells"], [{"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24}])
        self.assertEqual(rd["gate"]["familySize"], 126)
        self.assertEqual(rd["rc2Reading"], "AT_LEAST_ONE_ENGINE_CELL_ABOVE_BREAK_EVEN_ON_DEV")
        self.assertEqual(rd["economicVerdict"], "UNDEMONSTRATED")
        # missing cells count in the family with p = 1 (never pass)
        self.assertEqual(sum(1 for c in rd["cells"] if c["pOneSided"] == 1.0 and c["nEffNonOverlap"] == 0), 123)

    def test_neff_floor_and_untestable(self):
        self.assertEqual(R.MIN_NEFF, 30)  # pinned literal (audit mutant M4)
        self.assertEqual(R.one_sided_p(0.9, 29, 0.05), 1.0)
        self.assertLess(R.one_sided_p(0.9, 30, 0.05), 1e-6)
        self.assertEqual(R.one_sided_p(0.9, 4, 0.05), 1.0)
        self.assertEqual(R.one_sided_p(0.9, R.MIN_NEFF - 1, 0.05), 1.0)
        self.assertEqual(R.one_sided_p(None, 10_000, 0.05), 1.0)
        self.assertLess(R.one_sided_p(0.2, 1000, 0.05), 1e-5)
        self.assertGreater(R.one_sided_p(0.05, 1000, 0.05), 0.49)

    def test_fail_closed_guards(self):
        good = self._cell("MHTSR", "FxMajor", 24, 0.25, 0.25, 0.25)
        tampered = json.loads(json.dumps(good))
        tampered["segments"]["ALL"]["icNonOverlap"] += 1e-6
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(_telemetry([tampered]))
        self.assertEqual(str(e.exception), "MXM_WAVE2A_IC_NOT_RECONCILED_WITH_NATIVE")
        bad_h = dict(good, horizonHours=12)
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(_telemetry([bad_h]))
        self.assertEqual(str(e.exception), "MXM_WAVE2A_CELL_HORIZON_NOT_OBSERVED")
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(_telemetry([good], max_close=2_001))
        self.assertEqual(str(e.exception), "MXM_WAVE2A_OUTCOME_AFTER_WINDOW_END")
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(_telemetry([good], max_close=1_500), window_end_ms=1_000)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_OUTCOME_AFTER_DEV_END")
        t = _telemetry([good]); t["decisionChanging"] = True
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_NOT_PASSIVE")
        t = _telemetry([good]); t["engines"].pop("MULTIFAMILY")
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_ENGINE_SET_MISMATCH")

    def test_crypto_batch3_pending_broker_collection(self):
        st = R.crypto_batch3_status(_telemetry([], symbols=(("SOLUSD", R.PENDING_CLASS),)))
        self.assertEqual(sorted(st), sorted(R.CRYPTO_BATCH3))
        self.assertTrue(st["SOLUSD"]["inDevBars"])
        self.assertFalse(st["DOGEUSD"]["inDevBars"])
        for v in st.values():
            self.assertEqual(v["funding"], "PENDING_BROKER_COLLECTION")
            self.assertFalse(v["finalState"])
            self.assertIsNone(v["fundableAt300Eur"])
            self.assertFalse(v["fundabilityDeclarable"])
            self.assertEqual(v["collection"]["runId"], "51803212634")
            self.assertEqual(v["collection"]["lane"], "D3_broker_terms")
            self.assertEqual(v["collection"]["workflow"], ".github/workflows/mxm-broker-readonly-collection.yml")
            self.assertIn("0.35*E", v["recalculationAfterSealing"]["default"])
            self.assertIn("33.6", v["recalculationAfterSealing"]["expC1"])
        src = (ROOT / "research" / "wave2a_passive_observer_reading.py").read_text()
        self.assertNotIn("UNFUNDABILITY_" + "UNKNOWN", src)  # OWNER rule: missing broker terms are never "unknown"


class Wave2AArmsAndWitness(unittest.TestCase):
    def test_observer_arms_are_exact_clones_plus_flag(self):
        c25 = next(a for a in Q.ARMS if a["arm_id"] == "C_control_25")
        a = Q.wave2a_arms(False)
        self.assertEqual(len(a), 1)
        strip = lambda d: {k: v for k, v in d.items() if k not in ("arm_id", "w2a", "w2aReference", "role")}
        self.assertEqual(strip(a[0]), strip(c25))
        b = Q.wave2a_arms(True)
        self.assertEqual(len(b), 2)
        self.assertEqual(strip(b[1]), strip(Q.EXP_UX_ARMS[0]))
        self.assertTrue(all(x["w2a"] for x in b))

    def test_exclusivity_fail_closed(self):
        for kw in ({"exp_s1_passive": True}, {"next_dev_arms": True}, {"r1_pair": True}, {"exp_ab_2x2": True},
                   {"exp_ab_c1_combined": True}, {"exp_ab_c1_v3": True}, {"exp_ab_c1_v4": True}, {"exp_ed60_forensic": True},
                   {"exp_ab_c1_v5": True, "exp_universe_supplement_dev": True, "exp_ab_c1_v1v2": True}):
            with self.subTest(kw=kw):
                with tempfile.TemporaryDirectory() as td:
                    with self.assertRaises(SystemExit) as e:
                        Q.run_native_arms(Path(td) / "w", Path(td) / "o", exp_wave2a_passive_observer=True, **kw)
                    self.assertIn(str(e.exception), ("MXM_WAVE2A_OBSERVER_EXCLUDES_OTHER_OPT_INS",
                                                     "MXM_EXP_AB_C1_V5_EXCLUDES_PRIOR_EXP_AB_AND_ED60_OPT_INS"))

    def _telemetry_ok(self):
        t = _telemetry([{"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24,
                         "segments": {"ALL": _seg(0.01, 500, 7), "2024Q4": _seg(0.01, 100, 8), "2025": _seg(0.01, 400, 9)}}])
        t["windowEndUtcMs"] = Q.OOS_BOUNDARY_MS
        return t

    def _stage(self, td, diverge=False, leak=False, net_on=None, extra_on=None, target="W2A_observer_C25", c25_tel=None):
        stage = Path(td)
        refs = {"W2A_observer_C25": "C_control_25", "W2A_observer_UX": "UX_V2_C1on"}
        sm = {}
        for on_id, ref_id in refs.items():
            hit = on_id == target
            for aid in (ref_id, on_id):
                (stage / aid).mkdir()
                (stage / aid / "cycles.csv").write_text("a,b\n1,2\n" + ("3,4\n" if hit and diverge and aid == on_id else ""))
                (stage / aid / "equity_daily.csv").write_text("d,e\n")
            good = c25_tel if (c25_tel is not None and on_id == "W2A_observer_C25") else self._telemetry_ok()
            ctl = {"executiveAuthority": {"decisionDigestSha256": "d" * 64}, "netEur": 1.25}
            on = {"executiveAuthority": {"decisionDigestSha256": "d" * 64}, SKEY: good, "netEur": 1.25}
            if hit and net_on is not None:
                on["netEur"] = net_on
            if hit and extra_on:
                on.update(extra_on)
            if hit and leak:
                ctl[SKEY] = good
            sm[ref_id], sm[on_id] = ctl, on
        return stage, sm

    def test_primary_arm_not_cherry_picked_after_results(self):
        # N5 / m-N3: the informative C25 arm has a passing cell, the primary UX arm has none => the reading stays on UX
        t = _telemetry([{"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24,
                         "segments": {"ALL": _seg(0.5, 3000, 1), "2024Q4": _seg(0.5, 600, 2), "2025": _seg(0.5, 2400, 3)}}])
        t["windowEndUtcMs"] = Q.OOS_BOUNDARY_MS
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td, c25_tel=t)
            rep = Q.wave2a_reading(stage, sm, True)
            self.assertEqual(len(rep["arms"]["W2A_observer_C25"]["reading"]["passingCells"]), 1)
            self.assertEqual(rep["arms"]["W2A_observer_UX"]["reading"]["passingCells"], [])
            self.assertEqual(rep["passingCells"], [])
            self.assertEqual(rep["outcome"]["code"], "INCONCLUSIVE")
            self.assertEqual(rep["rc2Reading"], "NO_ENGINE_CELL_PASSED_PREREGISTERED_GATE_ON_DEV_INCONCLUSIVE")
            self.assertEqual(rep["attempt"]["attempt"], 1)
            self.assertEqual(rep["preregistrationSha256"], R.PREREGISTRATION_SHA256_PINNED)
            # condition 3: the Track-C reading consults the ledger (a second rerun fails closed before any reading). Swapping the ledger
            # loader is itself a logic change (m-N2), so the pin is recomputed inside the patch only.
            from unittest import mock
            holder = {}
            with mock.patch.object(R, "load_attempt_ledger", lambda path=None: holder["led"]):
                sha = R.preregistration_sha256()
                with mock.patch.object(R, "PREREGISTRATION_SHA256_PINNED", sha):
                    d1 = {"attempt": 1, "runId": "111", "preregistrationSha256": sha, "outcomeCode": "D",
                          "invalidCode": "MXM_WAVE2A_RUN_INVALID:REGISTERED_ZERO", "documentedTechnicalCause": "wiring fixed in PR #N"}
                    holder["led"] = {"schema": R.ATTEMPT_LEDGER_SCHEMA, "attempts": [d1, dict(d1, attempt=2, runId="222")], "amendments": []}
                    with self.assertRaises(SystemExit) as e:
                        Q.wave2a_reading(stage, sm, True)
                    self.assertEqual(str(e.exception), "MXM_WAVE2A_RERUN_BUDGET_EXHAUSTED")
                    holder["led"] = {"schema": R.ATTEMPT_LEDGER_SCHEMA, "attempts": [d1], "amendments": []}
                    self.assertEqual(Q.wave2a_reading(stage, sm, True)["attempt"]["attempt"], 2)

    def test_reading_witness(self):
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td)
            rep = Q.wave2a_reading(stage, sm, True)
            self.assertTrue(rep["arms"]["W2A_observer_C25"]["decisionNeutral"]["identical"])
            self.assertEqual(rep["primaryArm"], "W2A_observer_UX")
            self.assertTrue(rep["arms"]["W2A_observer_UX"]["gatedFamily"])
            self.assertFalse(rep["arms"]["W2A_observer_C25"]["gatedFamily"])
            self.assertEqual(rep["preregistrationSha256"], R.preregistration_sha256())
            self.assertIn(rep["outcome"]["code"], ("A", "B", "INCONCLUSIVE"))
            with self.assertRaises(SystemExit) as e:
                Q.wave2a_reading(stage, sm, False)  # the primary arm cannot be switched to C25 by the EXP-UX input
            self.assertEqual(str(e.exception), "MXM_WAVE2A_PRIMARY_ARM_REQUIRES_EXP_UX")
            self.assertEqual(rep["rc2Reading"], "NO_ENGINE_CELL_PASSED_PREREGISTERED_GATE_ON_DEV_INCONCLUSIVE")
            self.assertEqual(rep["verdict_epistemic"], "UNDEMONSTRATED")
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td, diverge=True)
            with self.assertRaises(SystemExit) as e:
                Q.wave2a_reading(stage, sm, True)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_NOT_DECISION_NEUTRAL:W2A_observer_C25")
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td, leak=True)
            with self.assertRaises(SystemExit) as e:
                Q.wave2a_reading(stage, sm, True)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_FLAG_NOT_ISOLATED:W2A_observer_C25")
        # tolerance 0 on NET and on the whole summary minus the observer key
        # M8: a field that is NOT cycles / equity / decision digest / netEur / closedCycles is caught only by the summary sha
        for kw in ({"net_on": 1.25 + 1e-12}, {"extra_on": {"closedCycles": 1}}, {"extra_on": {"auditOnlyUnrelatedField": {"x": 1}}},
                   {"extra_on": {"auditOnlyUnrelatedField": 0}, "target": "W2A_observer_UX"}):
            with self.subTest(kw=kw):
                with tempfile.TemporaryDirectory() as td:
                    stage, sm = self._stage(td, **kw)
                    with self.assertRaises(SystemExit) as e:
                        Q.wave2a_reading(stage, sm, True)
                    self.assertEqual(str(e.exception), "MXM_WAVE2A_NOT_DECISION_NEUTRAL:" + kw.get("target", "W2A_observer_C25"))
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td)
            dn = Q.wave2a_reading(stage, sm, True)["arms"]["W2A_observer_C25"]["decisionNeutral"]
            self.assertEqual(dn["tolerance"], 0)
            self.assertEqual(dn["netEurReference"], dn["netEurOn"])
            self.assertEqual(dn["summaryMinusObserverShaReference"], dn["summaryMinusObserverShaOn"])

    def test_observer_requires_exp_ux_primary(self):
        with tempfile.TemporaryDirectory() as td:
            with self.assertRaises(SystemExit) as e:
                Q.run_native_arms(Path(td) / "w", Path(td) / "o", exp_wave2a_passive_observer=True)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_PRIMARY_ARM_REQUIRES_EXP_UX")

    def test_cli_flag_reaches_native_config(self):
        self.assertIn('cfg_payload["expWave2aPassiveMultiEngineObserver"] = True', (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text())
        self.assertIn('"--exp-wave2a-passive-observer"', (ROOT / "research" / "track_c_dev_exp_q1_attribution.py").read_text())



def _null_rates(k, rho, staggered, reps, rnd, T=40, H=24, sub=4, phi=0.5, alpha=R.ALPHA):
    """Correlated NULL (X independent of Y): k symbols, cross-sectional correlation rho in BOTH predictions and returns, X AR(1)
    persistent (phi), returns built from sub-steps so that staggered decision offsets create partially OVERLAPPING windows across
    symbols. Non-overlap per symbol (one decision every H). Gate statistic exactly as the reading computes it (cell_p_value on the
    pooled IC with n_eff = distinct floor(decision/H) blocks), at the boundary of H0 (IC_req = 0: worst case for the size).
    Returns (rejection rate with time-block n_eff, rejection rate with the OLD pooled non-overlap n_eff)."""
    g = rnd.gauss
    sr, s1 = math.sqrt(rho), math.sqrt(1.0 - rho)
    sp = math.sqrt(1.0 - phi * phi)
    offs = [(s % sub) if staggered else 0 for s in range(k)]
    rej_tb = rej_pool = 0
    for _ in range(reps):
        nsteps = (T + 1) * sub
        inc = []
        for _t in range(nsteps):
            c = g(0.0, 1.0)
            inc.append([sr * c + s1 * g(0.0, 1.0) for _s in range(k)])
        xs = [g(0.0, 1.0) for _s in range(k)]
        n = 0
        sx = sy = sxx = syy = sxy = 0.0
        blocks = set()
        for j in range(T):
            cx = g(0.0, 1.0)
            for s in range(k):
                xs[s] = phi * xs[s] + sp * (sr * cx + s1 * g(0.0, 1.0))
                start = j * sub + offs[s]
                y = 0.0
                for u in range(start, start + sub):
                    y += inc[u][s]
                decision_h = start * H // sub
                blocks.add(decision_h // H)
                x = xs[s]
                n += 1
                sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y
        sums = {"n": n, "sx": sx, "sy": sy, "sxx": sxx, "syy": syy, "sxy": sxy}
        ic = R.ic_from_sums(sums)
        seg = {"icNonOverlap": ic, "nEffNonOverlap": n, "nTimeBlocksNonOverlap": len(blocks), "sumsNonOverlap": sums}
        if R.cell_p_value(seg, 0.0) <= alpha:
            rej_tb += 1
        if R.one_sided_p(ic, n, 0.0) <= alpha:
            rej_pool += 1
    return rej_tb / reps, rej_pool / reps


class Wave2ACorrelatedNull(unittest.TestCase):
    """Audit M-1: size of the gate under a CORRELATED null. Fixed seed, REPS repetitions per configuration.
    Declared statistical margin: rejection rate <= alpha + 2.326 * sqrt(alpha (1 - alpha) / REPS) (one-sided 99% binomial bound)."""
    REPS = 2000
    SEED = 20261229
    CONFIGS = [(k, rho, st) for k in (3, 6, 9) for rho in (0.5, 0.65, 0.8) for st in (False, True)]

    @classmethod
    def setUpClass(cls):
        import random
        rnd = random.Random(cls.SEED)
        cls.rates = {c: _null_rates(c[0], c[1], c[2], cls.REPS, rnd) for c in cls.CONFIGS}
        cls.bound = R.ALPHA + 2.326 * math.sqrt(R.ALPHA * (1 - R.ALPHA) / cls.REPS)
        print("\nWAVE2A_CORRELATED_NULL reps=%d seed=%d bound=%.4f" % (cls.REPS, cls.SEED, cls.bound))
        for (k, rho, st), (tb, pool) in cls.rates.items():
            print("WAVE2A_CORRELATED_NULL k=%d rho=%.2f staggered=%s rejTimeBlocks=%.4f rejPooledOld=%.4f" % (k, rho, st, tb, pool))

    def test_time_block_gate_size_within_alpha_margin(self):
        for c, (tb, _pool) in self.rates.items():
            self.assertLessEqual(tb, self.bound, c)

    def test_old_pooled_neff_was_anti_conservative(self):
        # documents M-1 and kills a regression of the gate back to nEffNonOverlap
        for (k, rho, st), (_tb, pool) in self.rates.items():
            if k >= 6:
                self.assertGreater(pool, self.bound, (k, rho, st))

    def test_gate_reads_time_blocks_not_pooled_neff(self):
        seg = _seg(0.12, 4000, 21)
        seg["nTimeBlocksNonOverlap"] = 40
        self.assertEqual(R.cell_p_value(seg, 0.05), R.one_sided_p(seg["icNonOverlap"], 40, 0.05))
        self.assertNotEqual(R.cell_p_value(seg, 0.05), R.one_sided_p(seg["icNonOverlap"], 4000, 0.05))
        seg["nTimeBlocksNonOverlap"] = 29
        self.assertEqual(R.cell_p_value(seg, 0.05), 1.0)
        cell = {"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24,
                "segments": {"ALL": dict(seg, nTimeBlocksNonOverlap=40), "2024Q4": _seg(0.12, 1000, 2), "2025": _seg(0.12, 3000, 3)}}
        row = next(c for c in R.gate_reading(_telemetry([cell]))["cells"] if c["engine"] == "MHTSR" and c["assetClass"] == "FxMajor" and c["horizonHours"] == 24)
        self.assertEqual(row["nEffGate"], 40)
        self.assertEqual(row["pOneSided"], R.one_sided_p(seg["icNonOverlap"], 40, 0.0405))


class Wave2AKillSwitchesAndOutcomes(unittest.TestCase):
    def _cell(self, engine, cls, h, all_ic, q4_ic, y25_ic, n=4000):
        return {"engine": engine, "assetClass": cls, "horizonHours": h,
                "segments": {"ALL": _seg(all_ic, n, 1), "2024Q4": _seg(q4_ic, n // 4, 2), "2025": _seg(y25_ic, 3 * n // 4, 3)}}

    def test_p72_registered_zero_and_engine_exception_invalidate(self):
        good = self._cell("MHTSR", "FxMajor", 24, 0.25, 0.25, 0.25)
        t = _telemetry([good]); t["registered"] = 0; t["runValid"] = False; t["invalidReasons"] = ["REGISTERED_ZERO"]
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_RUN_INVALID:REGISTERED_ZERO")
        for eng in ("MHTSR", "MULTIFAMILY", "COMPACT_ALPHA", "PISTAB_B1"):  # ANY connected engine, not only MhTsr / MultiFamily
            t = _telemetry([good])
            t["engines"][eng].update({"runtimeErrors": 1, "disabledAfterError": True, "firstErrorType": "InvalidOperationException"})
            reason = "ENGINE_RUNTIME_ERROR:%s:InvalidOperationException" % eng
            t["runValid"] = False; t["invalidReasons"] = [reason]
            with self.assertRaises(SystemExit) as e:
                R.gate_reading(t)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_RUN_INVALID:" + reason)
        t = _telemetry([good]); t["engines"]["ONLINE_RLS"]["runtimeErrors"] = 2  # native flag says valid: must not be trusted
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_RUN_VALIDITY_NOT_RECONCILED")
        t = _telemetry([good]); t.pop("runValid")
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_RUN_VALIDITY_MISSING")

    def test_pending_symbols_never_in_gated_class(self):
        cell = self._cell("MULTIFAMILY", "CryptoCfd", 24, 0.30, 0.30, 0.30)
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(_telemetry([cell], symbols=(("ETHUSD", "CryptoCfd"), ("SOLUSD", "CryptoCfd"))))
        self.assertEqual(str(e.exception), "MXM_WAVE2A_PENDING_SYMBOL_NOT_ISOLATED:SOLUSD")
        pend = self._cell("MULTIFAMILY", R.PENDING_CLASS, 24, 0.40, 0.40, 0.40)
        base = (("EURUSD", "FxMajor"), ("ETHUSD", "CryptoCfd"))
        a = R.gate_reading(_telemetry([cell], symbols=base))
        b = R.gate_reading(_telemetry([cell, pend], symbols=base + (("SOLUSD", R.PENDING_CLASS), ("DOGEUSD", R.PENDING_CLASS))))
        self.assertEqual(a["cells"], b["cells"])
        self.assertEqual(a["passingCells"], b["passingCells"])
        self.assertNotIn(R.PENDING_CLASS, {c["assetClass"] for c in b["cells"]})
        pb = b["pendingBrokerCollection"]
        self.assertEqual([c["assetClass"] for c in pb["cells"]], [R.PENDING_CLASS])
        self.assertFalse(pb["cells"][0]["gated"])
        self.assertEqual(pb["pendingSymbolsInGatedClasses"], [])
        self.assertIs(pb["noCellDeclaredFundableWhilePending"], True)
        self.assertIs(pb["holmFamilyUnchangedByPending"], True)
        self.assertEqual(b["unknownClassSymbols"], [])
        self.assertEqual(b["ungatedClasses"], {R.PENDING_CLASS: ["DOGEUSD", "SOLUSD"]})

    def test_pending_attestations_are_computed_not_constant(self):
        from unittest import mock
        cell = self._cell("MULTIFAMILY", "CryptoCfd", 24, 0.30, 0.30, 0.30)
        t = _telemetry([cell], symbols=(("ETHUSD", "CryptoCfd"), ("SOLUSD", R.PENDING_CLASS)))
        real = R.crypto_batch3_status
        def leaky(tt):
            d = real(tt); d["SOLUSD"]["fundabilityDeclarable"] = True; return d
        with mock.patch.object(R, "crypto_batch3_status", leaky):  # m-2: the helper is now pinned, so re-pin inside the patch only
            with mock.patch.object(R, "PREREGISTRATION_SHA256_PINNED", R.preregistration_sha256()):
              self.assertIs(R.gate_reading(t)["pendingBrokerCollection"]["noCellDeclaredFundableWhilePending"], False)
        strong = self._cell("MHTSR", "FxMajor", 24, 0.25, 0.25, 0.25)
        def strip_adds(tt):
            u = dict(tt); u["cells"] = list(tt["cells"]) + [strong]; return u
        with mock.patch.object(R, "_strip_pending", strip_adds):  # a logic patch changes the fingerprint (m-N2): re-pin inside the patch only
            with mock.patch.object(R, "PREREGISTRATION_SHA256_PINNED", R.preregistration_sha256()):
                self.assertIs(R.gate_reading(t)["pendingBrokerCollection"]["holmFamilyUnchangedByPending"], False)

    def test_unknown_symbols_reported_explicitly(self):
        unk = self._cell("ONLINE_RLS", "Unknown", 24, 0.3, 0.3, 0.3)
        rd = R.gate_reading(_telemetry([unk], symbols=(("EURUSD", "FxMajor"), ("ZZZ1", "Unknown"))))
        self.assertEqual(rd["unknownClassSymbols"], ["ZZZ1"])
        self.assertEqual(rd["ungatedClasses"], {"Unknown": ["ZZZ1"]})
        self.assertEqual([(c["assetClass"], c["reason"], c["gated"]) for c in rd["ungatedCells"]], [("Unknown", "CLASS_NOT_IN_PREREGISTERED_TABLE", False)])
        self.assertEqual(rd["gate"]["familySize"], 126)
        self.assertEqual(rd["passingCells"], [])

    def test_outcomes_disjoint_and_ic_zero_threshold(self):
        self.assertEqual(R.IC_ZERO_ABS, min(v for d in R.IC_REQ.values() for v in d.values()) / 2)
        self.assertEqual(R.IC_ZERO_ABS, 0.0125)
        a = R.gate_reading(_telemetry([self._cell("MHTSR", "FxMajor", 24, 0.25, 0.25, 0.25)]))["outcome"]
        b = R.gate_reading(_telemetry([self._cell("MHTSR", "FxMajor", 24, 0.03, 0.03, 0.03, n=40000)]))["outcome"]
        c0 = R.gate_reading(_telemetry([self._cell("MHTSR", "FxMajor", 24, 0.0, 0.0, 0.0, n=40000)]))["outcome"]
        c1 = R.gate_reading(_telemetry([self._cell("MHTSR", "FxMajor", 24, 0.03, 0.03, -0.03, n=40000)]))["outcome"]
        c2 = R.gate_reading(_telemetry([]))["outcome"]
        self.assertEqual((a["code"], b["code"], c0["code"], c1["code"], c2["code"]), ("A", "B", "INCONCLUSIVE", "INCONCLUSIVE", "INCONCLUSIVE"))
        self.assertEqual((c0["subtype"], c1["subtype"], c2["subtype"]), ("INCONCLUSIVE_ABS_IC_BELOW_ZERO_BAND", "INCONCLUSIVE_NOT_SIGNIFICANT_OR_SIGN_UNSTABLE", "INCONCLUSIVE_NO_TESTABLE_CELL"))
        self.assertEqual(len(b["bCells"]), 1)
        self.assertLess(b["bCells"][0]["icOverIcReq"], 1.0)
        # the audit's overlap example: IC = 0.001 in both segments is C (not B): no Holm rejection of IC <= 0
        tiny = R.gate_reading(_telemetry([self._cell("MHTSR", "FxMajor", 24, 0.001, 0.001, 0.001, n=4000)]))["outcome"]
        self.assertEqual(tiny["code"], "INCONCLUSIVE")
        # exact-IC cell (IC = +0.01 in ALL / 2024Q4 / 2025, n_eff 400): positive and same sign but NOT significant => C0, never B
        ex = lambda ic, n: {"nOverlapping": n, "nEffNonOverlap": n, "nTimeBlocksNonOverlap": n, "icOverlapping": None, "icNonOverlap": ic,
                            "sumsNonOverlap": {"n": n, "sx": 0.0, "sy": 0.0, "sxx": float(n), "syy": float(n), "sxy": ic * n}}
        pos = {"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24, "segments": {"ALL": ex(0.01, 400), "2024Q4": ex(0.01, 100), "2025": ex(0.01, 300)}}
        rp = R.gate_reading(_telemetry([pos]))
        row = next(c for c in rp["cells"] if c["engine"] == "MHTSR" and c["assetClass"] == "FxMajor" and c["horizonHours"] == 24)
        self.assertTrue(row["sameSignBothSegments"])
        self.assertFalse(row["holmRejectedIcAboveZero"])
        self.assertEqual((rp["outcome"]["code"], rp["outcome"]["subtype"]), ("INCONCLUSIVE", "INCONCLUSIVE_ABS_IC_BELOW_ZERO_BAND"))
        import random
        rnd = random.Random(99)
        for _ in range(60):  # exactly one code for any valid synthetic reading
            cells = [self._cell(rnd.choice(["MHTSR", "ONLINE_RLS"]), "FxMajor", 24, rnd.uniform(-0.1, 0.3), rnd.uniform(-0.1, 0.3),
                                rnd.uniform(-0.1, 0.3), n=rnd.choice([100, 4000, 20000]))]
            cells = list({(c["engine"]): c for c in cells}.values())
            rd = R.gate_reading(_telemetry(cells))
            o = rd["outcome"]
            self.assertIn(o["code"], ("A", "B", "INCONCLUSIVE"))
            self.assertEqual(o["code"] == "A", rd["anyCellPasses"])

    def test_no_cross_horizon_pooling_each_h_needs_own_observations(self):
        # E499 check: a strong H24 cell never makes the same engine's H4 cell testable (own observations per H, no pooling across H)
        strong = self._cell("MHTSR", "FxMajor", 24, 0.25, 0.25, 0.25)
        rd = R.gate_reading(_telemetry([strong]))
        by = {(c["engine"], c["assetClass"], c["horizonHours"]): c for c in rd["cells"]}
        self.assertTrue(by[("MHTSR", "FxMajor", 24)]["passes"])
        h4 = by[("MHTSR", "FxMajor", 4)]
        self.assertEqual((h4["nEffGate"], h4["icNonOverlap"], h4["pOneSided"], h4["passes"]), (0, None, 1.0, False))

    def test_rerun_policy_at_most_one_documented_technical(self):
        ok = R.rerun_decision(1, "MXM_WAVE2A_RUN_INVALID:ENGINE_RUNTIME_ERROR:MHTSR:X", "MhTsr null deref on empty batch, fixed in PR #N")
        self.assertTrue(ok["rerunAllowed"])
        self.assertEqual(ok["preregistrationSha256"], R.preregistration_sha256())
        self.assertFalse(R.rerun_decision(2, "MXM_WAVE2A_RUN_INVALID:REGISTERED_ZERO", "doc")["rerunAllowed"])
        self.assertEqual(R.rerun_decision(2, "MXM_WAVE2A_RUN_INVALID:REGISTERED_ZERO", "doc")["state"], "D_FINAL_RERUN_BUDGET_EXHAUSTED")
        self.assertEqual(R.rerun_decision(1, "MXM_WAVE2A_RUN_INVALID:REGISTERED_ZERO", "  ")["state"], "D_BLOCKED_UNTIL_TECHNICAL_CAUSE_DOCUMENTED")
        self.assertEqual(R.rerun_decision(1, "MXM_EXP_Q1_OOS_ROW_SEEN", "doc")["state"], "D_FINAL_NON_RERUNNABLE_ESCALATE_OWNER")
        self.assertEqual(R.rerun_decision(1, "RESULT_LOOKED_BAD", "doc")["state"], "D_FINAL_CAUSE_NOT_IN_PREREGISTERED_TECHNICAL_LIST")
        self.assertEqual(R.MAX_RERUNS, 1)
        with self.assertRaises(SystemExit):
            R.rerun_decision(0, "MXM_WAVE2A_ARM_MISSING", "doc")

    def test_preregistration_fingerprint_pinned(self):
        self.assertEqual(R.preregistration_sha256(), "011f8c82756c5bc925172f4dce157c113a5e42fa9f3ffd91792a83c8d87ceea1")
        self.assertEqual(R.PREREGISTRATION_SHA256_PINNED, "011f8c82756c5bc925172f4dce157c113a5e42fa9f3ffd91792a83c8d87ceea1")
        self.assertEqual(R.PRIMARY_ARM, "W2A_observer_UX")
        self.assertEqual(R.FAMILY_SIZE, 126)
        self.assertEqual(R.GATE_NEFF_FIELD, "nTimeBlocksNonOverlap")
        cs = (ROOT / "research" / "wave2eval" / "Wave2APassiveObserver.cs").read_text()
        self.assertIn("Seg2024Q4StartMs = 1_727_740_800_000L", cs)
        self.assertIn("Seg2025StartMs = 1_735_689_600_000L", cs)
        self.assertEqual((R.SEG_2024Q4_START_MS, R.SEG_2025_START_MS), (1_727_740_800_000, 1_735_689_600_000))
        self.assertIn('PendingBrokerCollectionClass = "%s"' % R.PENDING_CLASS, cs)


class Wave2AArtifactP74(unittest.TestCase):
    REV = "a" * 40

    def _make(self, td, exit_rc=0, oos=0, primary="W2A_observer_UX", rev=None, drop_arm=None, attempt=1):
        import hashlib
        base = Path(td) / "evidence"
        (base / "arms").mkdir(parents=True)
        for arm in R.ARTIFACT_REQUIRED_ARMS:
            if arm == drop_arm:
                continue
            (base / "arms" / arm).mkdir()
            (base / "arms" / arm / "native_summary.json").write_text("{}")
        (base / "sealed").mkdir()
        (base / "sealed" / "x.envelope.json").write_text("ciphertext")
        rep = {"nativeExitCodes": {"W2A_observer_UX": exit_rc, "UX_V2_C1on": 0}, "oos_rows_seen": oos,
               "expWave2aPassiveObserver": {"primaryArm": primary, "preregistrationSha256": R.PREREGISTRATION_SHA256_PINNED, "outcome": {"code": "INCONCLUSIVE"},
                                            "attempt": {"attempt": attempt, "preregistrationSha256": R.PREREGISTRATION_SHA256_PINNED}}}
        (base / "exp_q1_report.json").write_text(json.dumps(rep))
        (base / "revision.txt").write_text((rev or self.REV) + "\n")
        lines = []
        for f in sorted(p for p in base.rglob("*") if p.is_file()):
            rel = "./" + str(f.relative_to(base))
            digest = hashlib.sha256(f.read_bytes()).hexdigest() if "sealed" not in rel else "0" * 64  # sealed/ never opened by the verifier
            lines.append("%s  %s" % (digest, rel))
        (base / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        return base

    def test_sealed_skip_is_exact_path_component(self):
        # N11: only members UNDER sealed/ are skipped; a non-sealed member whose name merely contains "sealed" is verified
        with tempfile.TemporaryDirectory() as td:
            base = self._make(td)
            (base / "notes").mkdir()
            (base / "notes" / "unsealed_note.json").write_text("tampered")
            with open(base / "SHA256SUMS", "a") as f:
                f.write("%s  ./notes/unsealed_note.json\n" % ("0" * 64))
            with self.assertRaises(SystemExit) as e:
                R.verify_artifact(str(base), self.REV)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_ARTIFACT_SHA256SUMS_MISMATCH:notes/unsealed_note.json")

    def test_artifact_attempt_and_literal_pin(self):
        for att in (0, 3):
            with tempfile.TemporaryDirectory() as td:
                with self.assertRaises(SystemExit) as e:
                    R.verify_artifact(str(self._make(td, attempt=att)), self.REV)
                self.assertEqual(str(e.exception), "MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:attempt")
        with tempfile.TemporaryDirectory() as td:
            self.assertEqual(R.verify_artifact(str(self._make(td, attempt=2)), self.REV)["attempt"], 2)

    def test_verify_artifact(self):
        with tempfile.TemporaryDirectory() as td:
            out = R.verify_artifact(str(self._make(td)), self.REV)
            self.assertEqual(out["sealedMembersNotOpened"], 1)
            self.assertTrue(out["nativeExitCodesAllZero"])
        cases = [({"exit_rc": 1}, "MXM_WAVE2A_ARTIFACT_NATIVE_EXIT_NONZERO"), ({"oos": 3}, "MXM_WAVE2A_ARTIFACT_OOS_ROWS_SEEN"),
                 ({"primary": "W2A_observer_C25"}, "MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:primaryArm"),
                 ({"rev": "b" * 40}, "MXM_WAVE2A_ARTIFACT_REVISION_MISMATCH"),
                 ({"drop_arm": "UX_V2_C1on"}, "MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:UX_V2_C1on")]
        for kw, code in cases:
            with self.subTest(kw=kw):
                with tempfile.TemporaryDirectory() as td:
                    with self.assertRaises(SystemExit) as e:
                        R.verify_artifact(str(self._make(td, **kw)), self.REV)
                    self.assertEqual(str(e.exception), code)
        with tempfile.TemporaryDirectory() as td:
            base = self._make(td)
            (base / "arms" / "UX_V2_C1on" / "native_summary.json").write_text('{"tampered": 1}')
            with self.assertRaises(SystemExit) as e:
                R.verify_artifact(str(base), self.REV)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_ARTIFACT_SHA256SUMS_MISMATCH:arms/UX_V2_C1on/native_summary.json")


class Wave2AWorkflow(unittest.TestCase):
    def test_input_boolean_default_false(self):
        text = WF.read_text()
        block = text.split("      exp_wave2a_passive_observer:\n", 1)[1].split("\npermissions:", 1)[0]
        self.assertIn("type: boolean", block)
        self.assertIn("default: false", block)
        self.assertIn("IN_EXP_WAVE2A_PASSIVE_OBSERVER: " + GH_EXPR, text)

    def test_plan(self):
        p0, o0 = _plan({})
        self.assertEqual(p0.returncode, 0, p0.stderr)
        self.assertNotIn("expWave2aPassiveObserver", o0)
        pf, of = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "false"})
        self.assertEqual(pf.returncode, 0, pf.stderr)
        self.assertEqual(o0.split("plan=", 1)[1].strip(), of.split("plan=", 1)[1].strip())
        pu, _ = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "true"})
        self.assertNotEqual(pu.returncode, 0)
        self.assertIn("MXM_RESEARCH_EXP_WAVE2A_PASSIVE_OBSERVER_REQUIRES_EXP_UX", pu.stderr + pu.stdout)
        p1, o1 = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true", "IN_EXP_AB_C1_V1V2": "true",
                         "IN_SUPP_RUN_IDS": "50680886349,50712703160,50712722422,51848628701,51803493962"})  # P2 inputs
        self.assertEqual(p1.returncode, 0, p1.stderr)
        self.assertIs(json.loads(o1.split("plan=", 1)[1].strip())["expWave2aPassiveObserver"], True)
        pi, _ = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "yes"})
        self.assertNotEqual(pi.returncode, 0)
        self.assertIn("MXM_RESEARCH_EXP_WAVE2A_PASSIVE_OBSERVER_INVALID", pi.stderr + pi.stdout)
        px, _ = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "true", "IN_EXP_S1_PASSIVE_ATTRIBUTION": "true"})
        self.assertNotEqual(px.returncode, 0)
        self.assertIn("MXM_RESEARCH_EXP_WAVE2A_PASSIVE_OBSERVER_EXCLUDES_OTHER_OPT_INS", px.stderr + px.stdout)
        pw, _ = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "true", "IN_PROFILE": "wave2_custody_eval"})
        self.assertNotEqual(pw.returncode, 0)

    def test_diff_lint_ok(self):
        if not CROSS_REVISION:
            self.skipTest(CROSS_REVISION_SKIP)
        r = subprocess.run([sys.executable, str(ROOT / "research" / "expq1_diff_lint.py"), BASE_REF], capture_output=True, text=True)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("EXPQ1_DIFF_LINT_OK", r.stdout)


def _exact(ic, n):
    return {"nOverlapping": n, "nEffNonOverlap": n, "nTimeBlocksNonOverlap": n, "icOverlapping": None, "icNonOverlap": ic,
            "sumsNonOverlap": {"n": n, "sx": 0.0, "sy": 0.0, "sxx": float(n), "syy": float(n), "sxy": ic * n}}


class Wave2APreDevConditions(unittest.TestCase):
    """Internal audit pr1301@dd2edab2, pre-Dev conditions 1-5 (M-3, N4/N5/N9/N10, D <= 1 with state, runtime pin, silent engine)."""

    def test_fisher_z_literal_oracle(self):
        # N4: literal values (df = n_eff - 3), independent of the module's own formula
        self.assertAlmostEqual(R.one_sided_p(0.2, 100, 0.05), 0.0663125438303307, places=12)
        self.assertAlmostEqual(R.one_sided_p(0.1, 40, 0.0), 0.2708262190226942, places=12)
        self.assertAlmostEqual(R.ic_lcb95(0.2, 100), 0.03570778384644205, places=12)
        self.assertEqual(R.one_sided_p(0.9, 29, 0.0), 1.0)  # below MIN_NEFF
        self.assertEqual(R.holm([0.01, 0.04, 0.03, 0.2], 0.05), [True, False, False, False])
        self.assertEqual(R.holm([0.01, 0.02, 0.012, 0.2], 0.05), [True, True, True, False])

    def test_neff_guard_time_blocks_above_pooled_fails_closed(self):
        # N10: nTimeBlocksNonOverlap > nEffNonOverlap is impossible natively => fail closed
        seg = _exact(0.2, 400)
        seg["nTimeBlocksNonOverlap"] = 401
        t = _telemetry([{"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24, "segments": {"ALL": seg}}])
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_NEFF_NOT_RECONCILED_WITH_NATIVE")

    def test_same_sign_requires_strictly_positive_ic(self):
        # N12: IC exactly 0 in one segment is NOT "same sign"
        c = {"engine": "MHTSR", "assetClass": "FxMajor", "horizonHours": 24,
             "segments": {"ALL": _exact(0.5, 3000), "2024Q4": _exact(0.0, 600), "2025": _exact(0.5, 2400)}}
        rd = R.gate_reading(_telemetry([c]))
        row = next(r for r in rd["cells"] if (r["engine"], r["assetClass"], r["horizonHours"]) == ("MHTSR", "FxMajor", 24))
        self.assertTrue(row["holmRejected"])
        self.assertFalse(row["sameSignBothSegments"])
        self.assertFalse(row["passes"])
        self.assertEqual(rd["outcome"]["code"], "INCONCLUSIVE")

    def test_silent_engine_is_invalid_never_ic_zero(self):
        # condition 5 / m-N6: a connected engine with zero recorded predictions => INVALID (native and Python agree)
        t = _telemetry([])
        t["engines"]["PISTAB_B1"]["recorded"] = 0
        self.assertEqual(R.kill_switch_reasons(t), ["ENGINE_ZERO_PREDICTIONS:PISTAB_B1"])
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)  # native flag says valid => not reconciled
        self.assertEqual(str(e.exception), "MXM_WAVE2A_RUN_VALIDITY_NOT_RECONCILED")
        t["runValid"], t["invalidReasons"] = False, ["ENGINE_ZERO_PREDICTIONS:PISTAB_B1"]
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertTrue(str(e.exception).startswith("MXM_WAVE2A_RUN_INVALID"))
        t2 = _telemetry([])
        del t2["engines"]["MHTSR"]["recorded"]  # I-3: a missing counter is a schema error, never an implicit 0
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t2)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_TELEMETRY_SCHEMA:MHTSR.recorded")

    def test_fingerprint_covers_logic_and_is_checked_at_runtime(self):
        # condition 4 / m-N2: a logic change (not only a constant) changes the fingerprint; the runtime pin then fails closed
        self.assertEqual(R.preregistration_sha256(), R.PREREGISTRATION_SHA256_PINNED)
        orig_p, orig_tol = R.one_sided_p, R.IC_RECONCILE_TOL

        def one_sided_p(ic, n_eff, ic_req):  # df n + 30 (audit mutant N4)
            if ic is None or ic_req is None or n_eff < R.MIN_NEFF:
                return 1.0
            return 1.0 - R._phi((math.atanh(ic) - math.atanh(ic_req)) * math.sqrt(n_eff + 30))
        try:
            R.one_sided_p = one_sided_p
            self.assertNotEqual(R.preregistration_sha256(), R.PREREGISTRATION_SHA256_PINNED)
            for call in (lambda: R.gate_reading(_telemetry([])), lambda: R.assert_preregistration(),
                         lambda: R.rerun_decision(1, "MXM_WAVE2A_ARM_MISSING", "doc"),
                         lambda: R.attempt_state(R.load_attempt_ledger(), R.PREREGISTRATION_SHA256_PINNED)):
                with self.assertRaises(SystemExit) as e:
                    call()
                self.assertEqual(str(e.exception), "MXM_WAVE2A_PREREGISTRATION_MISMATCH")
        finally:
            R.one_sided_p = orig_p
        try:
            R.IC_RECONCILE_TOL = 1e-3
            self.assertNotEqual(R.preregistration_sha256(), R.PREREGISTRATION_SHA256_PINNED)
        finally:
            R.IC_RECONCILE_TOL = orig_tol
        doc = R._logic_doc()
        self.assertEqual(doc["trackCOosBoundaryLine"], "OOS_BOUNDARY_MS = int(datetime(2025, 10, 1, tzinfo=timezone.utc).timestamp() * 1000)")
        self.assertEqual(set(doc["functions"]), set(R.LOGIC_FUNCTIONS))
        self.assertEqual(R.preregistration_sha256(), R.PREREGISTRATION_SHA256_PINNED)

    def test_single_engine_error_counter_is_enough(self):
        # N2: ONE runtime error (even without the disabled flag) is a kill-switch, recomputed from the raw counter
        t = _telemetry([])
        t["engines"]["ONLINE_RLS"].update({"runtimeErrors": 1, "disabledAfterError": False, "firstErrorType": "X"})
        self.assertEqual(R.kill_switch_reasons(t), ["ENGINE_RUNTIME_ERROR:ONLINE_RLS:X"])
        t["runValid"], t["invalidReasons"] = False, ["ENGINE_RUNTIME_ERROR:ONLINE_RLS:X"]
        with self.assertRaises(SystemExit) as e:
            R.gate_reading(t)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_RUN_INVALID:ENGINE_RUNTIME_ERROR:ONLINE_RLS:X")

    def _ledger(self, attempts=(), amendments=()):
        return {"schema": R.ATTEMPT_LEDGER_SCHEMA, "attempts": list(attempts), "amendments": list(amendments)}

    def test_rerun_budget_enforced_with_state(self):
        # condition 3 / m-N5: D <= 1 rerun enforced from the committed ledger, tied to the pinned fingerprint
        sha = R.PREREGISTRATION_SHA256_PINNED
        repo = R.load_attempt_ledger()
        self.assertEqual((repo["schema"], repo["attempts"], repo["amendments"]), (R.ATTEMPT_LEDGER_SCHEMA, [], []))
        self.assertEqual(R.attempt_state(repo, sha)["attempt"], 1)
        d1 = {"attempt": 1, "runId": "111", "preregistrationSha256": sha, "outcomeCode": "D",
              "invalidCode": "MXM_WAVE2A_RUN_INVALID:ENGINE_RUNTIME_ERROR:MHTSR:X", "documentedTechnicalCause": "null deref fixed in PR #N"}
        st = R.attempt_state(self._ledger([d1]), sha)
        self.assertEqual((st["attempt"], st["priorRunIds"]), (2, ["111"]))
        d2 = dict(d1, attempt=2, runId="222")
        cases = [(self._ledger([d1, d2]), "MXM_WAVE2A_RERUN_BUDGET_EXHAUSTED"),
                 (self._ledger([dict(d1, outcomeCode="INCONCLUSIVE")]), "MXM_WAVE2A_VALID_OUTCOME_ALREADY_RECORDED"),
                 (self._ledger([dict(d1, invalidCode="MXM_EXP_Q1_OOS_ROW_SEEN")]), "MXM_WAVE2A_RERUN_NOT_AUTHORIZED:D_FINAL_NON_RERUNNABLE_ESCALATE_OWNER"),
                 (self._ledger([dict(d1, documentedTechnicalCause=" ")]), "MXM_WAVE2A_RERUN_NOT_AUTHORIZED:D_BLOCKED_UNTIL_TECHNICAL_CAUSE_DOCUMENTED"),
                 (self._ledger([dict(d1, preregistrationSha256="f" * 64)]), "MXM_WAVE2A_UNDECLARED_PREREGISTRATION_CHANGE"),
                 (self._ledger([dict(d1, attempt=2)]), "MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA"),
                 (self._ledger([dict(d1, runId="")]), "MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA"),
                 ({"schema": "x", "attempts": [], "amendments": []}, "MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA")]
        for led, code in cases:
            with self.assertRaises(SystemExit) as e:
                R.attempt_state(led, sha)
            self.assertEqual(str(e.exception), code)
        amended = self._ledger([dict(d1, preregistrationSha256="f" * 64)],
                               [{"label": "AMENDMENT", "fromSha256": "f" * 64, "toSha256": sha, "rationale": "explicit, reviewed"}])
        self.assertEqual(R.attempt_state(amended, sha)["attempt"], 1)
        with self.assertRaises(SystemExit) as e:
            R.attempt_state(repo, "e" * 64)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_PREREGISTRATION_MISMATCH")

    def test_mde_table_reproduces_audit_and_outcome_is_inconclusive(self):
        # condition 1 / M-3: analytic MDE (80% power, first Holm step alpha/126) reproduces the internal audit's numbers
        a1 = R.ALPHA / R.FAMILY_SIZE
        audit = [(0.1675, 6240, 0.219), (0.0840, 1560, 0.188), (0.0595, 780, 0.207), (0.0405, 260, 0.293), (0.0470, 260, 0.299),
                 (0.0500, 422, 0.250), (0.0370, 211, 0.317), (0.0740, 2190, 0.162), (0.0410, 365, 0.256)]
        for req, n, mde in audit:
            self.assertAlmostEqual(R.mde_ic(req, n, a1), mde, delta=0.0015)
        for req, n, mde in [(0.1675, 6240, 0.198), (0.0840, 1560, 0.146), (0.0595, 780, 0.148), (0.0405, 260, 0.193)]:
            self.assertAlmostEqual(R.mde_ic(req, n, R.ALPHA), mde, delta=0.0015)
        self.assertAlmostEqual(R.power_one_sided(R.mde_ic(0.05, 400, a1), 0.05, 400, a1), 0.80, places=9)
        tab = R.mde_table()
        self.assertEqual(len(tab), 28)
        for m in tab:
            self.assertGreater(m["mde80HolmFirstStep"], m["icReq"])
            self.assertLess(m["powerAt1xIcReqHolm"], 0.001)
        rd = R.gate_reading(_telemetry([]))
        self.assertEqual(rd["mdeTable"], tab)
        self.assertTrue(any(k.startswith("E501_RESIDUAL") and "0.068" in k and "0.179" in k for k in rd["knownLimitations"]))
        o = rd["outcome"]
        self.assertEqual(o["code"], "INCONCLUSIVE")
        self.assertFalse(o["confirmsRc2"])
        self.assertIn("does NOT confirm RC-2", o["interpretation"])
        self.assertNotIn("C", o["rule"])


class Wave2AAudit46f1a99f(unittest.TestCase):
    """Internal audit pr1301@46f1a99f: M-4 (pin + CI gating cover the Program.cs wiring and the workflow jobs), m-2 (helpers in the pin),
    m-1 (AMENDMENT toSha256 validated; empty ledger on a non-initial run fails)."""

    def _copy(self, td):
        import shutil
        root = Path(td) / "repo"
        (root / "research" / "wave2eval").mkdir(parents=True)
        (root / ".github" / "workflows").mkdir(parents=True)
        for rel in ("research/wave2a_passive_observer_reading.py", "research/track_c_dev_exp_q1_attribution.py",
                    "research/wave2eval/Wave2APassiveObserver.cs", "research/wave2eval/Program.cs",
                    ".github/workflows/verify.yml", ".github/workflows/mxm-custody-evaluation-and-research.yml"):
            shutil.copy(ROOT / rel, root / rel)
        return root

    def _fp_in(self, root):
        import importlib.util
        spec = importlib.util.spec_from_file_location("w2a_reading_copy", root / "research" / "wave2a_passive_observer_reading.py")
        mod = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(mod)
        return mod.preregistration_sha256()

    def _mutate(self, rel, old, new):
        import tempfile
        with tempfile.TemporaryDirectory() as td:
            root = self._copy(td)
            base = self._fp_in(root)
            f = root / rel
            s = f.read_text(encoding="utf-8")
            self.assertEqual(s.count(old), 1, (rel, old))
            f.write_text(s.replace(old, new), encoding="utf-8")
            return base, self._fp_in(root)

    def test_m4_program_cs_wiring_is_pinned(self):
        # W5: a change ONLY in the Program.cs wiring changes the fingerprint (each of the 3 wiring sites + the +-2 context)
        self.assertEqual(R.preregistration_sha256(), R.PREREGISTRATION_SHA256_PINNED)
        for old, new in (
            ("w2aObs.OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms);",
             "w2aObs.OnH1Closed(closeTime, rlsBatch, signals, new Dictionary<string, List<M5Bar>>(StringComparer.Ordinal), terms);"),
            ("var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs);", "var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs + 1);"),
            ('if (w2aObs.Enabled) summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs);',
             'if (w2aObs.Enabled) summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs + 1);'),
        ):
            base, got = self._mutate("research/wave2eval/Program.cs", old, new)
            self.assertEqual(base, R.PREREGISTRATION_SHA256_PINNED)
            self.assertNotEqual(got, base, old)
        doc = R._logic_doc()
        wiring = doc["programCsWave2aWiring"]
        for frag in ("var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs);", "w2aObs.OnH1Closed(closeTime, rlsBatch, signals,",
                     'summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs);'):
            self.assertTrue(any(frag in l for l in wiring), frag)
        self.assertFalse(any("Wave2AntiChurn" in l for l in wiring))

    def test_m4_program_cs_wiring_mutant_fails_runtime_pin(self):
        # the mutated copy's fingerprint differs => the literal pin check fails closed (MXM_WAVE2A_PREREGISTRATION_MISMATCH)
        import tempfile, shutil, subprocess
        with tempfile.TemporaryDirectory() as td:
            root = self._copy(td)
            f = root / "research" / "wave2eval" / "Program.cs"
            s = f.read_text(encoding="utf-8")
            f.write_text(s.replace("w2aObs.OnH1Closed(closeTime, rlsBatch, signals,", "w2aObs.OnH1Closed(closeTime, rlsBatch, signals.Take(0).ToList(),"), encoding="utf-8")
            code = ("import importlib.util,sys\n"
                    "spec=importlib.util.spec_from_file_location('m', sys.argv[1])\n"
                    "m=importlib.util.module_from_spec(spec); spec.loader.exec_module(m)\n"
                    "m.assert_preregistration()\n")
            p = subprocess.run([sys.executable, "-c", code, str(root / "research" / "wave2a_passive_observer_reading.py")], capture_output=True, text=True)
            self.assertNotEqual(p.returncode, 0)
            self.assertIn("MXM_WAVE2A_PREREGISTRATION_MISMATCH", p.stderr)

    def test_m4_workflow_jobs_are_pinned(self):
        base, got = self._mutate(".github/workflows/verify.yml", "export MXM_WAVE2A_CROSS_REVISION=0",
                                 "export MXM_WAVE2A_CROSS_REVISION=1")
        # the gating assignment lives in the Wave 2A guard step: changing it changes the pin
        self.assertNotEqual(got, base)
        base, got = self._mutate(".github/workflows/mxm-custody-evaluation-and-research.yml",
                                 'plan["expWave2aPassiveObserver"] = True',
                                 'plan["expWave2aPassiveObserver"] = False')
        self.assertNotEqual(got, base)
        vy = (ROOT / ".github" / "workflows" / "verify.yml").read_text()
        gate = [l for l in vy.splitlines() if "git diff --quiet HEAD^1 HEAD --" in l and "Wave2APassiveObserver.cs" in l]
        self.assertEqual(len(gate), 1)
        for rel in ("research/wave2eval/Program.cs", "research/track_c_dev_exp_q1_attribution.py", "research/wave2a_dev_attempt_ledger.json",
                    ".github/workflows/verify.yml", ".github/workflows/mxm-custody-evaluation-and-research.yml",
                    "research/wave2a_passive_observer_reading.py"):
            self.assertIn(rel, gate[0])

    def test_m2_helpers_are_pinned(self):
        for name in ("_median", "crypto_batch3_status", "_cell_summary"):
            self.assertIn(name, R.LOGIC_FUNCTIONS)
        for rel, old, new in (
            ("research/wave2a_passive_observer_reading.py", "return s[(n - 1) // 2] if n % 2 else 0.5 * (s[n // 2 - 1] + s[n // 2])",
             "return s[n // 2]"),
            ("research/wave2a_passive_observer_reading.py", '"fundabilityDeclarable": False,\n                "collection"', '"fundabilityDeclarable": True,\n                "collection"'),
            ("research/wave2a_passive_observer_reading.py", '"reason": reason, "nOverlapping": a.get("nOverlapping")', '"reason": reason, "nOverlapping": None'),
        ):
            base, got = self._mutate(rel, old, new)
            self.assertEqual(base, R.PREREGISTRATION_SHA256_PINNED)
            self.assertNotEqual(got, base, old)

    def _ledger(self, attempts=(), amendments=()):
        return {"schema": R.ATTEMPT_LEDGER_SCHEMA, "attempts": list(attempts), "amendments": list(amendments)}

    def test_m1_amendment_tosha_validated(self):
        sha = R.PREREGISTRATION_SHA256_PINNED
        old = "f" * 64
        d1 = {"attempt": 1, "runId": "111", "preregistrationSha256": old, "outcomeCode": "INCONCLUSIVE"}
        ok = self._ledger([d1], [{"label": "AMENDMENT", "fromSha256": old, "toSha256": sha, "rationale": "explicit, reviewed"}])
        self.assertEqual(R.attempt_state(ok, sha)["attempt"], 1)
        for to in ("junk", "e" * 64, old, None, sha.upper()):
            led = self._ledger([d1], [{"label": "AMENDMENT", "fromSha256": old, "toSha256": to, "rationale": "arbitrary"}])
            with self.assertRaises(SystemExit) as e:
                R.attempt_state(led, sha)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_AMENDMENT_TARGET_MISMATCH", to)
        # L9 wash: VALID result under the old sha + arbitrary amendment + attempts kept => still FAIL
        led = self._ledger([d1], [{"label": "AMENDMENT", "fromSha256": old, "toSha256": "junk", "rationale": "wash"}])
        with self.assertRaises(SystemExit):
            R.attempt_state(led, sha)
        # amendment from nothing (prior attempts erased) => FAIL
        led = self._ledger([], [{"label": "AMENDMENT", "fromSha256": old, "toSha256": sha, "rationale": "erase"}])
        with self.assertRaises(SystemExit) as e:
            R.attempt_state(led, sha)
        self.assertEqual(str(e.exception), "MXM_WAVE2A_AMENDMENT_WITHOUT_PRIOR_ATTEMPT")
        for bad in ({"label": "NOTE", "fromSha256": old, "toSha256": sha, "rationale": "x"},
                    {"label": "AMENDMENT", "fromSha256": old, "toSha256": sha, "rationale": " "},
                    {"label": "AMENDMENT", "fromSha256": "zz", "toSha256": sha, "rationale": "x"}):
            with self.assertRaises(SystemExit) as e:
                R.attempt_state(self._ledger([d1], [bad]), sha)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_AMENDMENT_INVALID")

    def _git(self, cwd, *args):
        import subprocess
        return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@local", *args], cwd=cwd, capture_output=True, text=True, check=True)

    def test_m1_empty_ledger_on_non_initial_run_fails(self):
        import json, tempfile
        repo_led = R.load_attempt_ledger()
        self.assertEqual(repo_led["attempts"], [])  # initial state of the committed ledger: no Wave 2A Dev run yet
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            (root / "research").mkdir()
            led = root / "research" / "wave2a_dev_attempt_ledger.json"
            empty = json.dumps(self._ledger())
            led.write_text(empty)
            self._git(root, "init", "-q")
            self._git(root, "add", ".")
            self._git(root, "commit", "-q", "-m", "initial empty ledger")
            self.assertEqual(R.load_attempt_ledger(str(led))["attempts"], [])  # initial run: empty ledger accepted
            d1 = {"attempt": 1, "runId": "111", "preregistrationSha256": R.PREREGISTRATION_SHA256_PINNED, "outcomeCode": "INCONCLUSIVE"}
            led.write_text(json.dumps(self._ledger([d1])))
            self._git(root, "commit", "-q", "-am", "record run 111")
            self.assertEqual(R.load_attempt_ledger(str(led))["attempts"], [d1])
            led.write_text(empty)
            self._git(root, "commit", "-q", "-am", "erase ledger")
            with self.assertRaises(SystemExit) as e:
                R.load_attempt_ledger(str(led))
            self.assertEqual(str(e.exception), "MXM_WAVE2A_EMPTY_LEDGER_ON_NON_INITIAL_RUN:LEDGER_HISTORY_HAD_ATTEMPTS")
            # erased two commits earlier, then an unrelated commit: still detected through the full file history
            (root / "other.txt").write_text("x")
            self._git(root, "add", ".")
            self._git(root, "commit", "-q", "-m", "unrelated")
            with self.assertRaises(SystemExit):
                R.load_attempt_ledger(str(led))

    def test_m1_prior_dev_runs_index_fails_closed(self):
        import json, tempfile, time
        from unittest import mock
        with tempfile.TemporaryDirectory() as td:
            self._git(td, "init", "-q")
            (Path(td) / "research").mkdir()
            led = Path(td) / "research" / "wave2a_dev_attempt_ledger.json"
            led.write_text(json.dumps(self._ledger()))
            self._git(td, "add", ".")
            self._git(td, "commit", "-q", "-m", "ledger")
            head = self._git(td, "rev-parse", "HEAD").stdout.strip()
            idx = Path(td) / "research" / "wave2a_prior_dev_runs_index.json"
            with mock.patch.dict(os.environ, {"MXM_WAVE2A_REQUIRE_PRIOR_RUN_INDEX": "1"}):
                with self.assertRaises(SystemExit) as e:
                    R.load_attempt_ledger(str(led))
                self.assertEqual(str(e.exception), "MXM_WAVE2A_PRIOR_RUN_INDEX_MISSING")
                good = {"schema": R.PRIOR_RUN_INDEX_SCHEMA, "complete": True, "generatedAtUnix": int(time.time()), "headSha": head,
                        "currentRunId": "1000", "priorWave2aDevRunIds": []}
                idx.write_text(json.dumps(good))
                self.assertEqual(R.load_attempt_ledger(str(led))["attempts"], [])  # initial run: no prior Wave 2A Dev run (index bound to the temp repo HEAD)
                idx.write_text(json.dumps(dict(good, priorWave2aDevRunIds=["999"])))
                with self.assertRaises(SystemExit) as e:
                    R.load_attempt_ledger(str(led))
                self.assertEqual(str(e.exception), "MXM_WAVE2A_EMPTY_LEDGER_ON_NON_INITIAL_RUN:PRIOR_WAVE2A_DEV_RUNS=999")
                for bad, code in ((dict(good, complete=False), "MXM_WAVE2A_PRIOR_RUN_INDEX_INVALID"),
                                  (dict(good, generatedAtUnix=int(time.time()) - 7 * 3600), "MXM_WAVE2A_PRIOR_RUN_INDEX_STALE")):
                    idx.write_text(json.dumps(bad))
                    with self.assertRaises(SystemExit) as e:
                        R.load_attempt_ledger(str(led))
                    self.assertEqual(str(e.exception), code)
                # revision binding: an index written for another commit is rejected (repo checkout)
                repo_idx = ROOT / "research" / "wave2a_prior_dev_runs_index.json"
                self.assertFalse(repo_idx.exists())
                try:
                    repo_idx.write_text(json.dumps(dict(good, headSha="b" * 40)))
                    with self.assertRaises(SystemExit) as e:
                        R.load_attempt_ledger()
                    self.assertEqual(str(e.exception), "MXM_WAVE2A_PRIOR_RUN_INDEX_REVISION_MISMATCH")
                finally:
                    repo_idx.unlink()
            idx.unlink()
            with mock.patch.dict(os.environ, {"MXM_WAVE2A_REQUIRE_PRIOR_RUN_INDEX": ""}):
                self.assertEqual(R.load_attempt_ledger(str(led))["attempts"], [])  # outside the custody workflow: git history witness only
        with mock.patch.dict(os.environ, {"GITHUB_TOKEN": "", "GH_TOKEN": ""}):
            with self.assertRaises(SystemExit) as e:
                R.build_prior_run_index(str(Path(tempfile.gettempdir()) / "w2a-idx-never.json"))
            self.assertEqual(str(e.exception), "MXM_WAVE2A_PRIOR_RUN_INDEX_UNAVAILABLE:token")
        wf = (ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml").read_text()
        self.assertIn("python -m research.wave2a_passive_observer_reading prior-run-index --out research/wave2a_prior_dev_runs_index.json", wf)
        self.assertLess(wf.index("prior-run-index --out"), wf.index("- name: Evaluate inside isolated network namespace"))
        self.assertIn("MXM_WAVE2A_REQUIRE_PRIOR_RUN_INDEX=1 python - <<", wf)


if __name__ == "__main__":
    unittest.main()
