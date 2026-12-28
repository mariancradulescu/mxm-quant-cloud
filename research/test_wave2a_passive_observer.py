"""Wave 2A passive multi-engine / multi-horizon IC observer: native identity + decision-neutrality, workflow, reading, gates.

SYNTHETIC data only. Run from the repository root:
    python3 -m unittest research.test_wave2a_passive_observer -v
- Baseline Wave2Eval from MXM_WAVE2A_BASELINE_REF (default origin/main c2fdf9ff, the Wave 2A base).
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

BASE_REF = os.environ.get("MXM_WAVE2A_BASELINE_REF", "c2fdf9ff99a96d11a3547022d03de2dcfe82bc22")
KEY = R.CONFIG_KEY
SKEY = R.SUMMARY_KEY
WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
GH_EXPR = "$" + "{{ inputs.exp_wave2a_passive_observer }}"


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
        for mode in MODES:
            base = self.runs[(mode, "base")]
            self.assertEqual(base["rc"], 0, (mode, base["stdout"]))
            for variant in ("absent", "false"):
                r = self.runs[(mode, variant)]
                self.assertEqual(r["rc"], 0, (mode, variant, r["stdout"]))
                for name in NATIVE_FILES:
                    self.assertTrue(filecmp.cmp(base["out"] / name, r["out"] / name, shallow=False), (mode, variant, name))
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
            "windowEndUtcMs": 2_000, "maxOutcomeCloseUtcMs": max_close,
            "engines": {e: {"observedHorizonsHours": list(h)} for e, h in R.ENGINE_OBSERVED_HORIZONS.items()},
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

    def test_family_fixed_by_roster_classes_only(self):
        fam = R.preregistered_family(["FxMajor", "IndexCfd", "Unknown", "FxMajor"])
        self.assertEqual(len(fam), 2 * sum(len(h) for h in R.ENGINE_OBSERVED_HORIZONS.values()))
        self.assertEqual(len(R.preregistered_family(list(R.IC_REQ))), 126)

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
        self.assertEqual(rd["gate"]["familySize"], 36)
        self.assertEqual(rd["rc2Reading"], "AT_LEAST_ONE_ENGINE_CELL_ABOVE_BREAK_EVEN_ON_DEV")
        self.assertEqual(rd["economicVerdict"], "UNDEMONSTRATED")
        # missing cells count in the family with p = 1 (never pass)
        self.assertEqual(sum(1 for c in rd["cells"] if c["pOneSided"] == 1.0 and c["nEffNonOverlap"] == 0), 33)

    def test_neff_floor_and_untestable(self):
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
        st = R.crypto_batch3_status(_telemetry([], symbols=(("SOLUSD", "CryptoCfd"),)))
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

    def test_pending_never_fundable_and_holm_unchanged(self):
        cell = self._cell("MULTIFAMILY", "CryptoCfd", 24, 0.30, 0.30, 0.30)
        base_syms = (("EURUSD", "FxMajor"), ("ETHUSD", "CryptoCfd"))
        a = R.gate_reading(_telemetry([cell], symbols=base_syms))
        b = R.gate_reading(_telemetry([cell], symbols=base_syms + (("SOLUSD", "CryptoCfd"), ("XRPUSD", "CryptoCfd"))))
        strip = lambda rd: [{k: v for k, v in c.items() if k != "pendingBrokerCollectionSymbols"} for c in rd["cells"]]
        self.assertEqual(strip(a), strip(b))  # same family, same p, same Holm rejections, same passes
        self.assertEqual(a["gate"]["familySize"], b["gate"]["familySize"])
        cb = next(c for c in b["cells"] if c["engine"] == "MULTIFAMILY" and c["assetClass"] == "CryptoCfd" and c["horizonHours"] == 24)
        self.assertTrue(cb["passes"])
        self.assertEqual(cb["pendingBrokerCollectionSymbols"], ["SOLUSD", "XRPUSD"])
        self.assertFalse(cb["fundabilityDeclaredForPendingSymbols"])
        self.assertTrue(all(c["fundabilityDeclaredForPendingSymbols"] is False for c in b["cells"]))
        pb = b["pendingBrokerCollection"]
        self.assertTrue(pb["noCellDeclaredFundableWhilePending"])
        self.assertTrue(pb["holmFamilyUnchangedByPending"])
        self.assertFalse(pb["finalState"])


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

    def _stage(self, td, diverge=False, leak=False, net_on=None, extra_on=None):
        stage = Path(td)
        for aid in ("C_control_25", "W2A_observer_C25"):
            (stage / aid).mkdir()
            (stage / aid / "cycles.csv").write_text("a,b\n1,2\n" + ("3,4\n" if diverge and aid.startswith("W2A") else ""))
            (stage / aid / "equity_daily.csv").write_text("d,e\n")
        good = self._telemetry_ok()
        ctl = {"executiveAuthority": {"decisionDigestSha256": "d" * 64}}
        on = {"executiveAuthority": {"decisionDigestSha256": "d" * 64}, SKEY: good}
        ctl["netEur"] = 1.25
        on["netEur"] = 1.25 if net_on is None else net_on
        if extra_on:
            on.update(extra_on)
        if leak:
            ctl[SKEY] = good
        return stage, {"C_control_25": ctl, "W2A_observer_C25": on}

    def test_reading_witness(self):
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td)
            rep = Q.wave2a_reading(stage, sm, False)
            self.assertTrue(rep["arms"]["W2A_observer_C25"]["decisionNeutral"]["identical"])
            self.assertEqual(rep["primaryArm"], "W2A_observer_C25")
            self.assertEqual(rep["rc2Reading"], "NO_ENGINE_CELL_ABOVE_BREAK_EVEN_ON_DEV")
            self.assertEqual(rep["verdict_epistemic"], "UNDEMONSTRATED")
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td, diverge=True)
            with self.assertRaises(SystemExit) as e:
                Q.wave2a_reading(stage, sm, False)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_NOT_DECISION_NEUTRAL:W2A_observer_C25")
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td, leak=True)
            with self.assertRaises(SystemExit) as e:
                Q.wave2a_reading(stage, sm, False)
            self.assertEqual(str(e.exception), "MXM_WAVE2A_FLAG_NOT_ISOLATED:W2A_observer_C25")
        # tolerance 0 on NET and on the whole summary minus the observer key
        for kw in ({"net_on": 1.25 + 1e-12}, {"extra_on": {"closedCycles": 1}}):
            with self.subTest(kw=kw):
                with tempfile.TemporaryDirectory() as td:
                    stage, sm = self._stage(td, **kw)
                    with self.assertRaises(SystemExit) as e:
                        Q.wave2a_reading(stage, sm, False)
                    self.assertEqual(str(e.exception), "MXM_WAVE2A_NOT_DECISION_NEUTRAL:W2A_observer_C25")
        with tempfile.TemporaryDirectory() as td:
            stage, sm = self._stage(td)
            dn = Q.wave2a_reading(stage, sm, False)["arms"]["W2A_observer_C25"]["decisionNeutral"]
            self.assertEqual(dn["tolerance"], 0)
            self.assertEqual(dn["netEurReference"], dn["netEurOn"])
            self.assertEqual(dn["summaryMinusObserverShaReference"], dn["summaryMinusObserverShaOn"])

    def test_cli_flag_reaches_native_config(self):
        self.assertIn('cfg_payload["expWave2aPassiveMultiEngineObserver"] = True', (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text())
        self.assertIn('"--exp-wave2a-passive-observer"', (ROOT / "research" / "track_c_dev_exp_q1_attribution.py").read_text())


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
        p1, o1 = _plan({"IN_EXP_WAVE2A_PASSIVE_OBSERVER": "true"})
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
        r = subprocess.run([sys.executable, str(ROOT / "research" / "expq1_diff_lint.py"), BASE_REF], capture_output=True, text=True)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("EXPQ1_DIFF_LINT_OK", r.stdout)


if __name__ == "__main__":
    unittest.main()
