"""EXP-AB+C1 combined Dev run (B_pistaA + EXP-C1): workflow opt-in, 4 clean arms on roster 17, fail-closed guards,
preregistered gates, passive symbol x exit-month x exit-reason telemetry reconciliation, and IA-1287R-m4 (P04, P17).

SYNTHETIC only (fake native evaluator). No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch.
Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_c1_combined -v
"""
from __future__ import annotations

import csv
import json
import shutil
import sys
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_ab_2x2_workflow as AB  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

IDS = ("N1_control", "B_pistaA_C1off", "B_pistaA_C1on", "B_legacyExit_C1on")
MONTHS = ("2024-10",) + AB.MONTHS[:11]  # 2024-10 .. 2025-09 (Dev only, before 2025-10-01)
CYC_H = DP.CYC_H.split(",") if isinstance(DP.CYC_H, str) else list(DP.CYC_H)


def _ms(y, m, d):
    return int(datetime(y, m, d, 12, tzinfo=timezone.utc).timestamp() * 1000)


def _ledger(led: Path, aid: str):
    """Deterministic synthetic ledger per arm. B_pistaA_C1off reproduces the preregistered reference numbers."""
    led.mkdir(parents=True, exist_ok=True)
    spec = {  # aid -> (net total, positive months count, cycles)
        "N1_control": (0.9609, 4, 72), "B_pistaA_C1off": (14.0863921262, 6, 95),
        "B_pistaA_C1on": (16.0, 9, 120), "B_legacyExit_C1on": (5.0, 9, 110)}[aid]
    total, npos, n = spec
    rows = []
    syms = ("ETHUSD", "AMD.US", "EURUSD", "US500")
    reasons = ("STOP", "HORIZON", "PISTAA_NO_PROGRESS_TIME_STOP")
    per = total / n
    for i in range(n):
        m = MONTHS[i % 12]
        y, mo = int(m[:4]), int(m[5:])
        ex = _ms(y, mo, 15)
        sign = 1 if (i % 12) < npos else -1
        net = per * sign * (1.0 + 0.01 * (i % 3))
        rows.append({"id": "P%d" % (i // 2), "symbol": syms[i % 4], "exit_reason": reasons[i % 3], "gross_mid_eur": net + 0.05,
                     "spread_cost_eur": 0.03, "commission_eur": 0.01, "slippage_eur": 0.01, "swap_eur": 0.0, "net_eur": net,
                     "entry_ms": ex - 7_200_000, "exit_ms": ex})
    drift = total - sum(r["net_eur"] for r in rows)
    rows[0]["net_eur"] += drift
    rows[0]["gross_mid_eur"] += drift
    DP._write_csv(led / "cycles.csv", CYC_H, rows)
    opps = [{"opp_key": "k%d" % i, "path": "H1", "decision_ms": r["entry_ms"], "symbol": r["symbol"], "position_id": "",
             "final_reason": "REJECT_NO_NET_EDGE" if i % 2 else "REJECT_GRANULARITY_FRONTIER"} for i, r in enumerate(rows)]
    DP._write_csv(led / "exp_q1_opportunities.csv", DP.OPP_H.split(",") if isinstance(DP.OPP_H, str) else DP.OPP_H, opps)
    DP._write_csv(led / "exp_q1_executed.csv", ["position_id", "opp_key", "net_eur"], [])
    (led / "equity_daily.csv").write_text("date,equity_eur\n2024-10-27,300\n")
    (led / "terms.normalized.json").write_text("{}\n")
    (led / "exp_q1_manifest.json").write_text(json.dumps({"schema": "mxm.expq1.passive_attribution.v1"}))
    return rows


def _telemetry_rows(rows):
    agg = {}
    for r in rows:
        k = (r["symbol"], Q._c1_month(r["exit_ms"]), r["exit_reason"])
        a = agg.setdefault(k, {"legs": 0, "gross": 0.0, "spread": 0.0, "commission": 0.0, "slippage": 0.0, "swap": 0.0, "net": 0.0})
        a["legs"] += 1
        for key, col in (("gross", "gross_mid_eur"), ("spread", "spread_cost_eur"), ("commission", "commission_eur"),
                         ("slippage", "slippage_eur"), ("swap", "swap_eur"), ("net", "net_eur")):
            a[key] += r[col]
    return [{"symbol": k[0], "month": k[1], "exitReason": k[2], "legs": a["legs"], "positions": a["legs"],
             "grossMidEur_BRUT": a["gross"], "spreadCostEur": a["spread"], "commissionEur": a["commission"],
             "slippageEur": a["slippage"], "swapEur": a["swap"], "costsSpreadCommissionSlippageEur": a["spread"] + a["commission"] + a["slippage"],
             "netEur_NET": a["net"]} for k, a in sorted(agg.items())]


class C1Fake(AB.ABFake):
    def __init__(self, work, **kw):
        self.c1kw = {k: kw.pop(k) for k in list(kw) if k.startswith("c1_")}
        super().__init__(work, **kw)

    def __call__(self, cmd, check=False):
        out = Path(cmd[cmd.index("--out") + 1])
        aid = out.name
        if aid not in IDS or "--exp-ab-c1-combined-passive-telemetry" not in cmd:
            return super().__call__(cmd, check)
        self.calls.append(cmd)
        rows = _ledger(self.work / "private-ledgers", aid)
        arm = next(a for a in Q.EXP_AB_C1_ARMS if a["arm_id"] == aid)
        t = AB._telemetry(arm["pistaA"], arm["pistaB"], 100.0)
        t["combinedPassiveTelemetry"] = True
        t["symbolMonthExitReason"] = {"schema": "mxm.expab-c1.symbol-month-exit-reason.v1", "decisionNeutral": True,
                                      "monthBasis": "EXIT_MONTH_UTC", "rows": _telemetry_rows(rows)}
        t["dynamicMonetaryRoles"] = {"perSymbol": {s: {"finalRole": "INFORMATIONAL_ONLY" if s in Q.EXP_AB_C1_FOCUS else "TRADABLE_AT_CURRENT_EQUITY",
                                                       "decisionStepsTradable": 0, "decisionStepsInformationalOnly": 10,
                                                       "informationalReasons": {}, "promotions": 0, "demotions": 0} for s in Q.ROSTER_17}}
        kw = self.c1kw
        if kw.get("c1_parity") is not None and aid == "B_pistaA_C1on":
            if kw["c1_parity"] == "absent":
                t.pop("replayCloudParityClaimed")
            else:
                t["replayCloudParityClaimed"] = kw["c1_parity"]
        if kw.get("c1_scope") and aid == "N1_control":
            t["scope"] = kw["c1_scope"]
        if kw.get("c1_tamper_telemetry") and aid == "B_pistaA_C1on":
            t["symbolMonthExitReason"]["rows"][0]["netEur_NET"] += 1.0
        ns = {"decisionDigestSha256": "d" * 64, "expAb": t}
        c1_flag = "--exp-c1-causal-constraint-cleanup" in cmd
        if kw.get("c1_leak") and aid == "B_pistaA_C1off":
            c1_flag = True
        if c1_flag:
            ns["expC1ConstraintCleanup"] = {"enabled": True, "schema": "mxm.exp-c1.causal-constraint-cleanup.v2"}
        out.mkdir(parents=True, exist_ok=True)
        (out / "native_summary.json").write_text(json.dumps(ns))
        net = sum(r["net_eur"] for r in rows)
        gross = sum(r["gross_mid_eur"] for r in rows)
        months = {}
        for r in rows:
            m = Q._c1_month(r["exit_ms"])
            months.setdefault(m, 0.0)
            months[m] += r["net_eur"]
        dd = {"N1_control": 0.0759828354216, "B_pistaA_C1off": 0.0727601235294, "B_pistaA_C1on": 0.08, "B_legacyExit_C1on": 0.07}[aid]
        per = {}
        for r in rows:
            p = per.setdefault(r["symbol"], {"cycles": 0, "grossMidEur": 0.0, "spreadCostEur": 0.0, "commissionEur": 0.0,
                                             "slippageEur": 0.0, "swapEur": 0.0, "netEur": 0.0})
            p["cycles"] += 1
            for k, c in (("grossMidEur", "gross_mid_eur"), ("spreadCostEur", "spread_cost_eur"), ("commissionEur", "commission_eur"),
                         ("slippageEur", "slippage_eur"), ("swapEur", "swap_eur"), ("netEur", "net_eur")):
                p[k] += r[c]
        (out / "wave2_custody_evaluation.json").write_text(json.dumps({
            "status": "EVALUATED", "provenance": {"prepare": {"roster": list(Q.ROSTER_25)}},
            "aggregation": {"symbols": list(Q.ROSTER_17)}, "expQ1": {"reconciled": True},
            "pnl": {"grossMidEur": str(gross), "spreadCostEur": "1", "commissionEur": "0", "slippageEur": "0", "swapEur": "0", "netEur": repr(net)},
            "monthly": {m: {"cycles": 1, "netEur": repr(v)} for m, v in months.items()},
            "drawdown": {"maxContinuousDrawdownFraction": dd, "breachEventsAtOrAbove30Pct": 0,
                         "dualCertification": {"ddCertifiedBelow30Pct": True, "ddExactSimultaneousMax": str(dd - 0.0001)}},
            "consistency": {"positiveMonths": sum(1 for v in months.values() if v > 0), "inactiveMonths": 0},
            "hard21": {"eligibleWeeks": 47, "weeksWithAtLeast21ClosedCycles": 0, "medianClosedCyclesPerEligibleWeek": 1,
                       "maxClosedCyclesPerEligibleWeek": 12, "all_eligible_weeks_ge_21": False},
            "floorGuard": {"events": 0}, "cycles": {"closed": len({r["id"] for r in rows}) if aid != "B_pistaA_C1off" else 95},
            "perSymbol": per}))
        return mock.Mock(returncode=0)


class CombinedArms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = C1Fake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake, Path(td)

    def test_default_off_unchanged(self):
        rep, fake, _ = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("expAbC1Combined", rep)
        self.assertFalse(any("--exp-ab-c1-combined-passive-telemetry" in c or "--exp-c1-causal-constraint-cleanup" in c for c in fake.calls))

    def test_four_clean_arms_roster17_no_u25(self):
        rep, fake, _ = self.run_arms(exp_ab_c1_combined=True)
        self.assertEqual(len(fake.calls), 10)
        calls = {Path(c[c.index("--out") + 1]).name: c for c in fake.calls[6:]}
        self.assertEqual(sorted(calls), sorted(IDS))
        self.assertNotIn("U25_B_pistaA", calls)
        flags = {a: ("--exp-ab-pista-a" in c, "--exp-ab-pista-b" in c, "--exp-c1-causal-constraint-cleanup" in c,
                     "--exp-ab-c1-combined-passive-telemetry" in c, "--exp-q1-roster-17" in c) for a, c in calls.items()}
        self.assertEqual(flags, {"N1_control": (False, False, False, True, True), "B_pistaA_C1off": (True, True, False, True, True),
                                 "B_pistaA_C1on": (True, True, True, True, True), "B_legacyExit_C1on": (False, True, True, True, True)})
        r = rep["expAbC1Combined"]
        self.assertEqual(r["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(r["replayCloudParityClaimed"], False)
        self.assertEqual(r["oos_rows_seen"], 0)
        self.assertEqual(r["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertTrue(r["reproduction"]["P0_reproductionPassed"], json.dumps(r["reproduction"]))
        for aid in IDS:
            self.assertTrue(r["passiveTelemetryReconciliation"][aid]["reconciled"], aid)
            ps = r["dynamicMonetaryRoleAndSymbolAttribution"][aid]["perSymbol"]
            for s in ("EURUSD", "GBPUSD", "USDJPY", "EURJPY"):
                self.assertEqual(ps[s]["focusGroup"], "FX4")
            self.assertEqual(ps["US500"]["focusGroup"], "US500")
            self.assertIn("rejectionsByFinalReason", ps["EURUSD"])
        self.assertTrue(r["gates"]["P3_recurrence"]["positiveMonthsAtLeast9of12"])

    def test_exclusive_with_exp_ab_2x2(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(exp_ab_c1_combined=True, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_C1_COMBINED_EXCLUDES_EXP_AB_2X2", str(cm.exception))

    def test_exp_c1_flag_leak_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"c1_leak": True}, exp_ab_c1_combined=True)
        self.assertIn("MXM_EXP_AB_C1_EXPC1_FLAG_NOT_ISOLATED:B_pistaA_C1off", str(cm.exception))

    def test_tampered_passive_telemetry_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"c1_tamper_telemetry": True}, exp_ab_c1_combined=True)
        self.assertIn("MXM_EXP_AB_C1_PASSIVE_TELEMETRY_NOT_RECONCILED:B_pistaA_C1on", str(cm.exception))

    def test_scope_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"c1_scope": "CORE_REPLAY_CLOUD"}, exp_ab_c1_combined=True)
        self.assertIn("MXM_EXP_AB_C1_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:N1_control", str(cm.exception))

    def test_p04_replay_cloud_parity_claimed_fails_closed_combined(self):
        # IA-1287R-m4 / P04: replayCloudParityClaimed true OR absent -> fail-closed
        for v in (True, "absent"):
            with self.subTest(v=v):
                with self.assertRaises(SystemExit) as cm:
                    self.run_arms(fake_kw={"c1_parity": v}, exp_ab_c1_combined=True)
                self.assertIn("MXM_EXP_AB_C1_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:B_pistaA_C1on", str(cm.exception))

    def test_dev_window_only(self):
        with self.assertRaises(SystemExit):
            self.run_arms(exp_ab_c1_combined=True, window="annual_2025_2026")


class P04AndP17ExistingReading(unittest.TestCase):
    def run_ab(self, mutate):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = AB.ABFake(work)
        orig = fake.__call__

        def wrapped(cmd, check=False):
            r = orig(cmd, check)
            out = Path(cmd[cmd.index("--out") + 1])
            if out.name in AB.AB_IDS:
                ns = json.loads((out / "native_summary.json").read_text())
                if "expAb" in ns:
                    mutate(out.name, ns["expAb"])
                    (out / "native_summary.json").write_text(json.dumps(ns))
            return r
        with mock.patch.object(Q.subprocess, "run", wrapped):
            return Q.run_native_arms(work, Path(td) / "out", exp_ab_2x2=True)

    def test_p04_replay_cloud_parity_claimed_true_or_absent_fails_closed(self):
        self.run_ab(lambda aid, t: None)
        for v in (True, "absent"):
            def mut(aid, t, v=v):
                if aid == "B_pistaA":
                    if v == "absent":
                        t.pop("replayCloudParityClaimed", None)
                    else:
                        t["replayCloudParityClaimed"] = True
            with self.subTest(v=v):
                with self.assertRaises(SystemExit) as cm:
                    self.run_ab(mut)
                self.assertIn("MXM_EXP_AB_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:B_pistaA", str(cm.exception))

    def test_p17_positive_months_boundary_8_fail_9_pass(self):
        for npos, expect in ((8, False), (9, True), (10, True)):
            econ, tel, ci, monthly = AB.ABGateMath._inputs(AB.ABGateMath("test_each_gate_is_binding"))
            monthly["B_pistaA"] = {m: (0.5 if i < npos else -0.5) for i, m in enumerate(MONTHS)}
            g = Q.exp_ab_gates(econ, tel, ci, monthly, True)["B_pistaA"]["G3_recurrence"]
            with self.subTest(positiveMonths=npos):
                self.assertEqual(g["positiveMonths"], npos)
                self.assertIs(g["positiveMonthsAtLeast9of12"], expect)


class CombinedWorkflow(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_default_plan_byte_identical(self):
        p0, o0 = self.plan({})
        p1, o1 = self.plan({"IN_EXP_AB_C1_COMBINED": "false"})
        p2, o2 = self.plan({"IN_EXP_AB_C1_COMBINED": ""})
        for p in (p0, p1, p2):
            self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(o0.split("plan=", 1)[1], o1.split("plan=", 1)[1])
        self.assertEqual(o0.split("plan=", 1)[1], o2.split("plan=", 1)[1])
        self.assertNotIn("expAbC1Combined", json.loads(o0.split("plan=", 1)[1].strip()))

    def test_opt_in_sets_plan_flag(self):
        p, o = self.plan({"IN_EXP_AB_C1_COMBINED": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(o.split("plan=", 1)[1].strip())["expAbC1Combined"], True)

    def test_opt_in_rejected_outside_dev_invalid_or_with_2x2(self):
        for over, code in (({"IN_EXP_AB_C1_COMBINED": "true", "IN_WINDOW": "annual_2025_2026"}, "MXM_RESEARCH_EXP_AB_C1_COMBINED_DEV_ONLY"),
                           ({"IN_EXP_AB_C1_COMBINED": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_EXP_AB_C1_COMBINED_DEV_ONLY"),
                           ({"IN_EXP_AB_C1_COMBINED": "yes"}, "MXM_RESEARCH_EXP_AB_C1_COMBINED_INVALID"),
                           ({"IN_EXP_AB_C1_COMBINED": "true", "IN_EXP_AB_2X2": "true"}, "MXM_RESEARCH_EXP_AB_C1_COMBINED_EXCLUDES_EXP_AB_2X2")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr + p.stdout)

    def test_workflow_wiring(self):
        t = DP.WF_PATH.read_text()
        self.assertIn("      exp_ab_c1_combined:\n", t)
        self.assertIn('+ (["--exp-ab-c1-combined"] if plan.get("expAbC1Combined") is True else [])', t)




# ---- native Wave2Eval (synthetic data): default-OFF byte identity vs main 40ab3c12 and decision-neutrality of the combined
# passive telemetry (including on B_pistaA = B_pistaA_C1off design).
import filecmp  # noqa: E402
import io  # noqa: E402
import os  # noqa: E402
import tarfile  # noqa: E402

from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, NATIVE_FILES, DAYS  # noqa: E402

BASE_REF = os.environ.get("MXM_EXP_AB_C1_BASELINE_REF", "40ab3c12b8e5055586eb3ed19415cc8aed27ea7b")
COMB = "expAbC1CombinedPassiveTelemetry"


class NativeByteIdentity(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expabc1-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-head")
        tree = cls.tmp / "main-tree"
        tree.mkdir()
        blob = subprocess_archive()
        with tarfile.open(fileobj=io.BytesIO(blob)) as tf:
            tf.extractall(tree, filter="data")
        cls.base_dll = _build(tree / "research" / "wave2eval", cls.tmp / "bin-main")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def run_native(self, dll, mode, name, flags):
        out = self.tmp / ("out-%s-%s" % (mode, name))
        cfg = self.tmp / ("cfg-%s-%s.json" % (mode, name))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        import subprocess
        p = subprocess.run([_dotnet(), str(dll), "--h1", str(self.h1), "--m5", str(self.m5), "--terms", str(self.terms),
                            "--config", str(cfg), "--out", str(out)], capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "log": p.stdout[-1500:] + p.stderr[-1500:]}

    def test_default_off_byte_identical_to_main_40ab3c12(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "base", {})
            self.assertEqual(base["rc"], 0, base["log"])
            for name, flags in (("absent", {}), ("false", {COMB: False, "expAbPassiveTelemetry": False,
                                                       "expC1CausalConstraintCleanup": False})):
                r = self.run_native(self.dll, mode, name, flags)
                self.assertEqual(r["rc"], 0, r["log"])
                for f in NATIVE_FILES:
                    self.assertTrue(filecmp.cmp(base["out"] / f, r["out"] / f, shallow=False), (mode, name, f))
                self.assertNotIn("expAb", json.loads((r["out"] / "native_summary.json").read_text()))

    def test_combined_passive_telemetry_decision_neutral_including_b_pista_a(self):
        designs = {"passive": {"expAbPassiveTelemetry": True},
                   "B_pistaA_C1off": {"expAbPassiveTelemetry": True, "expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True},
                   "B_pistaA_C1on": {"expAbPassiveTelemetry": True, "expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True,
                                     "expC1CausalConstraintCleanup": True}}
        for name, flags in designs.items():
            off = self.run_native(self.dll, "CompactAlpha", name + "-off", flags)
            on = self.run_native(self.dll, "CompactAlpha", name + "-on", dict(flags, **{COMB: True}))
            self.assertEqual(off["rc"], 0, off["log"])
            self.assertEqual(on["rc"], 0, on["log"])
            for f in ("cycles.csv", "equity_daily.csv"):
                self.assertTrue(filecmp.cmp(off["out"] / f, on["out"] / f, shallow=False), (name, f))
            a = json.loads((off["out"] / "native_summary.json").read_text())
            ta_saved = a.pop("expAb")
            b = json.loads((on["out"] / "native_summary.json").read_text())
            self.assertEqual(Q._find(a, "decisionDigestSha256"), Q._find(b, "decisionDigestSha256"), name)
            ta, tb = ta_saved, b.pop("expAb")
            self.assertNotIn("symbolMonthExitReason", ta)
            blk = tb.pop("symbolMonthExitReason")
            self.assertIs(tb.pop("combinedPassiveTelemetry"), True)
            self.assertEqual(json.dumps(ta, sort_keys=True), json.dumps(tb, sort_keys=True), name)
            self.assertEqual(json.dumps(a, sort_keys=True), json.dumps(b, sort_keys=True), name)
            self.assertIs(blk["decisionNeutral"], True)
            legs = sum(r["legs"] for r in blk["rows"])
            with open(on["out"] / "cycles.csv", newline="") as fh:
                cyc = list(csv.DictReader(fh))
            self.assertEqual(legs, len(cyc), name)
            self.assertAlmostEqual(sum(r["netEur_NET"] for r in blk["rows"]), sum(float(c["net_eur"]) for c in cyc), places=6)
            print("EXPABC1_NATIVE", name, "legs", legs, "rows", len(blk["rows"]))

    def test_combined_flag_invalid_fails_closed(self):
        r = self.run_native(self.dll, "CompactAlpha", "invalid", {COMB: "true"})
        self.assertNotEqual(r["rc"], 0)
        self.assertIn("INPUT_EXP_AB_C1_COMBINED_FLAG_INVALID", r["log"])


def subprocess_archive():
    import subprocess
    return subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF, "src", "research/wave2eval",
                           "Directory.Build.props", "Directory.Build.targets", "global.json"], capture_output=True, check=True).stdout


if __name__ == "__main__":
    unittest.main()
