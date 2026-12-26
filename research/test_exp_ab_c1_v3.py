"""EXP-AB+C1 V3 2x2 on top of V2 (Factor A = XIX-A OR class x family x horizon causal pooling, Factor B = B2 at H {8, 12, 24}):
workflow opt-in default OFF, 4 clean arms on roster 17 (no U25), fail-closed guards, P0 reproduction of V2 (51817011817),
preregistered gates P0..P8, Holm-Bonferroni over 3 variants (CI 98.33%), ex-best-symbol, kill-switches (STOP+STOP_GAP,
DD / NET < V2, Factor B new horizons, Factor A FX over-degradation), OOS fail-closed, native default-OFF byte identity vs
main 8f0fba3c (after PR #1291 EXP-UX) and V3 passive telemetry decision neutrality on every factor combination.

SYNTHETIC only (fake native evaluator) plus native Wave2Eval on synthetic ticks. No Dev/OOS market data, no sealed files,
no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_c1_v3 -v
"""
from __future__ import annotations

import io
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_ab_2x2_workflow as AB  # noqa: E402
from research import test_exp_ab_c1_combined as C1  # noqa: E402
from research import test_exp_ab_c1_v1v2 as V  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

IDS = ("V2_control", "V3A", "V3B", "V3AB")
MONTHS = C1.MONTHS
WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_AB_C1_V3_BASELINE_REF", "8f0fba3c9677b787e5f2cd0d1e4a501ee540dbcc")  # main after PR #1291 (EXP-UX)
V3_PASSIVE_KEYS = ("v3", "rule4MidCounterfactual", "entrySessionBucket", "d0AndStopLoss", "b2ConfirmationAtEntry",
                   "adapterClassState", "shadowByClass")
SPEC = {  # arm -> (NET, positive months, legs, DD_B)
    "V2_control": (43.77137882845891, 7, 282, 0.0691563888101643),
    "V3A": (50.0, 10, 240, 0.065), "V3B": (48.0, 10, 260, 0.068), "V3AB": (52.0, 11, 250, 0.066)}


def _ledger(led: Path, aid: str, kw: dict) -> list[dict]:
    led.mkdir(parents=True, exist_ok=True)
    total, npos, n, _ = SPEC[aid]
    total = kw.get("net", {}).get(aid, total)
    npos = kw.get("npos", {}).get(aid, npos)
    rows = []
    syms = ("ETHUSD", "AMD.US", "EURUSD", "US500")
    reasons = ("STOP", "HORIZON", "PISTAA_NO_PROGRESS_TIME_STOP", "STOP_GAP")
    per = total / n
    v3b = aid in ("V3B", "V3AB")
    for i in range(n):
        m = MONTHS[i % 12]
        ex = C1._ms(int(m[:4]), int(m[5:]), 2 + (i // 12) % 26)
        sign = 1 if (i % 12) < npos else -1
        net = per * sign * (1.0 + 0.01 * (i % 3))
        sym = syms[i % 4]
        fam, hz = "PISTAB_B2_VOLREGIME", 24
        if sym == "ETHUSD" and i % 3 == 0:
            fam, hz = "PISTAB_B1_LEADLAG", 8
        elif v3b and sym == "US500" and i % 5 == 0:
            hz = 12
        elif v3b and sym == "AMD.US" and i % 5 == 0:
            hz = 8
        rows.append({"id": "P%d" % (i // 2), "symbol": sym, "horizon": hz, "family": fam,
                     "exit_reason": reasons[i % 4], "gross_mid_eur": net + 0.05,
                     "spread_cost_eur": 0.03, "commission_eur": 0.01, "slippage_eur": 0.01, "swap_eur": 0.0, "net_eur": net,
                     "entry_ms": ex - 7_200_000, "exit_ms": ex})
    drift = total - sum(r["net_eur"] for r in rows)
    rows[1]["net_eur"] += drift
    rows[1]["gross_mid_eur"] += drift
    if kw.get("oos") == aid:
        rows[-1]["exit_ms"] = Q.OOS_BOUNDARY_MS + 3_600_000
    DP._write_csv(led / "cycles.csv", C1.CYC_H, rows)
    opps = [{"opp_key": "k%d" % i, "path": "H1", "decision_ms": r["entry_ms"], "symbol": r["symbol"], "position_id": "",
             "final_reason": "REJECT_NO_NET_EDGE" if i % 2 else "REJECT_GRANULARITY_FRONTIER"} for i, r in enumerate(rows)]
    DP._write_csv(led / "exp_q1_opportunities.csv", DP.OPP_H.split(",") if isinstance(DP.OPP_H, str) else DP.OPP_H, opps)
    DP._write_csv(led / "exp_q1_executed.csv", ["position_id", "opp_key", "net_eur"], [])
    (led / "equity_daily.csv").write_text("date,equity_eur\n2024-10-27,300\n")
    (led / "terms.normalized.json").write_text("{}\n")
    (led / "exp_q1_manifest.json").write_text(json.dumps({"schema": "mxm.expq1.passive_attribution.v1"}))
    return rows


def _fh_rows(rows):
    agg = {}
    for r in rows:
        k = (r["symbol"], Q._c1_month(r["exit_ms"]), r["exit_reason"], r["family"], int(r["horizon"]))
        a = agg.setdefault(k, {"legs": 0, "gross": 0.0, "net": 0.0, "costs": 0.0})
        a["legs"] += 1
        a["gross"] += r["gross_mid_eur"]
        a["net"] += r["net_eur"]
        a["costs"] += r["spread_cost_eur"] + r["commission_eur"] + r["slippage_eur"]
    return [{"symbol": k[0], "month": k[1], "exitReason": k[2], "family": k[3], "horizonBars": k[4], "legs": a["legs"],
             "positions": a["legs"], "grossMidEur_BRUT": a["gross"], "spreadCostEur": 0.0, "commissionEur": 0.0, "slippageEur": 0.0,
             "swapEur": 0.0, "costsSpreadCommissionSlippageEur": a["costs"], "netEur_NET": a["net"]} for k, a in sorted(agg.items())]


class V3Fake(AB.ABFake):
    def __init__(self, work, **kw):
        self.vkw = kw
        super().__init__(work)

    def __call__(self, cmd, check=False):
        out = Path(cmd[cmd.index("--out") + 1])
        aid = out.name
        if aid not in IDS or "--exp-ab-c1-v3-passive-telemetry" not in cmd:
            return super().__call__(cmd, check)
        self.calls.append(cmd)
        kw = self.vkw
        rows = _ledger(self.work / "private-ledgers", aid, kw)
        v3a, v3b = "--exp-ab-v3-class-family-horizon-pooling" in cmd, "--exp-ab-v3-b2-multi-horizon" in cmd
        t = AB._telemetry("--exp-ab-pista-a" in cmd, "--exp-ab-pista-b" in cmd, 100.0)
        t["combinedPassiveTelemetry"] = True
        t["v1v2PassiveTelemetry"] = "--exp-ab-c1-v1v2-passive-telemetry" in cmd
        t["symbolMonthExitReason"] = {"schema": "mxm.expab-c1.symbol-month-exit-reason.v1", "decisionNeutral": True,
                                      "monthBasis": "EXIT_MONTH_UTC", "rows": C1._telemetry_rows(rows)}
        t["symbolMonthExitReasonFamilyHorizon"] = {"schema": "x", "decisionNeutral": True, "rows": _fh_rows(rows)}
        t["pistaATimeStopMode"] = cmd[cmd.index("--exp-ab-pista-a-time-stop-mode") + 1] if "--exp-ab-pista-a-time-stop-mode" in cmd else "Standard"
        if v3b and not kw.get("drop_b2_params"):
            t["pistaBParameters"]["b2"]["additionalHorizonsHours"] = [8, 12]
        if kw.get("factor_leak") and aid == "V3B":
            v3a = True
        demoted = ["CLASS:fx|PISTAB_B2_VOLREGIME|H1"] if (v3a and kw.get("fx_demoted")) else []
        t["v3"] = {"schema": "mxm.expab-c1-v3.flags.v1", "factorA_classFamilyHorizonPooling": v3a, "factorB_b2MultiHorizon": v3b,
                   "passiveTelemetry": True, "b2EmissionHorizonsHours": [8, 12, 24] if v3b else [24],
                   "b2MultiHorizonLiteralsVerified": True, "b2EmittedEvents": 30, "classPoolPresent": True,
                   "classPoolAdapterConfigEqualsCoreDefault": True, "classPoolIgnoredFutureObservations": 0,
                   "classRejectsApplied": 3 if v3a else 0, "economicVerdict": "UNDEMONSTRATED"}
        t["b2ConfirmationAtEntry"] = {"executedB2Positions": 20, "executedB2IndependentEvents": 12, "rows": []}
        t["adapterClassState"] = {"factorAApplied": v3a, "classTuplesEverDemoted": demoted, "transitions": [], "countersByClassTuple": {}}
        if kw.get("parity") and aid == "V3AB":
            t["replayCloudParityClaimed"] = True
        if kw.get("tamper") and aid == "V3A":
            t["symbolMonthExitReasonFamilyHorizon"]["rows"][0]["netEur_NET"] += 1.0
        ns = {"decisionDigestSha256": "d" * 64, "expAb": t}
        if "--exp-c1-causal-constraint-cleanup" in cmd:
            ns["expC1ConstraintCleanup"] = {"enabled": True}
        out.mkdir(parents=True, exist_ok=True)
        (out / "native_summary.json").write_text(json.dumps(ns))
        net = sum(r["net_eur"] for r in rows)
        gross = sum(r["gross_mid_eur"] for r in rows)
        costs = sum(r["spread_cost_eur"] + r["commission_eur"] + r["slippage_eur"] for r in rows)
        months = {}
        for r in rows:
            m = Q._c1_month(r["exit_ms"])
            months[m] = months.get(m, 0.0) + r["net_eur"]
        dd = kw.get("dd", {}).get(aid, SPEC[aid][3])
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
            "pnl": {"grossMidEur": repr(gross), "spreadCostEur": repr(costs), "commissionEur": "0", "slippageEur": "0", "swapEur": "0",
                    "netEur": repr(net)},
            "monthly": {m: {"cycles": 1, "netEur": repr(v)} for m, v in months.items()},
            "drawdown": {"maxContinuousDrawdownFraction": dd, "breachEventsAtOrAbove30Pct": 0,
                         "dualCertification": {"ddCertifiedBelow30Pct": True, "ddExactSimultaneousMax": str(dd - 0.0001)}},
            "consistency": {"positiveMonths": sum(1 for v in months.values() if v > 0), "inactiveMonths": 0},
            "hard21": {"eligibleWeeks": 47, "weeksWithAtLeast21ClosedCycles": 0, "medianClosedCyclesPerEligibleWeek": 3,
                       "maxClosedCyclesPerEligibleWeek": 12, "all_eligible_weeks_ge_21": False},
            "floorGuard": {"events": 1},
            "cycles": {"closed": len({r["id"] for r in rows})},
            "perSymbol": per}))
        return mock.Mock(returncode=0)


class V3Arms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = V3Fake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake

    def test_default_off_unchanged(self):
        rep, fake = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("expAbC1V3", rep)
        self.assertFalse(any(f in c for c in fake.calls for f in ("--exp-ab-c1-v3-passive-telemetry", "--exp-ab-v3-class-family-horizon-pooling",
                                                                   "--exp-ab-v3-b2-multi-horizon")))

    def test_four_clean_arms_factors_and_p0(self):
        rep, fake = self.run_arms(exp_ab_c1_v3=True)
        self.assertEqual(len(fake.calls), 10)
        calls = {Path(c[c.index("--out") + 1]).name: c for c in fake.calls[6:]}
        self.assertEqual(sorted(calls), sorted(IDS))
        self.assertNotIn("U25_B_pistaA", calls)
        flags = {a: ("--exp-ab-pista-a" in c, "--exp-ab-pista-b" in c, "--exp-c1-causal-constraint-cleanup" in c,
                     "--exp-ab-c1-v1v2-passive-telemetry" in c, "--exp-ab-c1-v3-passive-telemetry" in c, "--exp-q1-roster-17" in c,
                     c[c.index("--exp-ab-pista-a-time-stop-mode") + 1],
                     "--exp-ab-v3-class-family-horizon-pooling" in c, "--exp-ab-v3-b2-multi-horizon" in c)
                 for a, c in calls.items()}
        base = (True, True, True, True, True, True, "AdverseOnly")
        self.assertEqual(flags, {"V2_control": base + (False, False), "V3A": base + (True, False),
                                 "V3B": base + (False, True), "V3AB": base + (True, True)})
        r = rep["expAbC1V3"]
        self.assertEqual(r["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(r["replayCloudParityClaimed"], False)
        self.assertEqual(r["oos_rows_seen"], 0)
        self.assertEqual(r["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertTrue(r["reproduction"]["P0_reproductionPassed"], json.dumps(r["reproduction"]))
        rc = r["reproduction"]["V2_control"]
        self.assertAlmostEqual(rc["netEur"], 43.7713788285, delta=1e-6)
        self.assertEqual((rc["closedCycles"], rc["positiveMonths"]), (141, 7))
        self.assertEqual(rc["bReferenceDocumentedOnly"]["netEur"], 41.0240620806)
        for aid in IDS:
            self.assertTrue(r["passiveTelemetryReconciliation"][aid]["reconciled"], aid)
            self.assertTrue(r["familyHorizonReconciliation"][aid]["reconciled"], aid)
        for v in Q.EXP_AB_C1_V3_VARIANTS:
            g = r["gates"][v]
            self.assertTrue(g["P1_economic"]["netNotBelowV2Control"], v)
            self.assertTrue(g["P3_recurrence"]["positiveMonthsAtLeast9of12"], v)
            self.assertTrue(g["P4_uncertainty"]["ciValid"], v)
            self.assertEqual(g["P5_hard21_reported"]["executedB2IndependentEvents"], 12)
            self.assertEqual(g["P7_protections"]["timeStopMode"], "AdverseOnly")
            self.assertEqual(g["P8_oos"]["oos_rows_seen"], 0)
            self.assertFalse(r["killSwitch"][v]["variantRejected"], (v, r["killSwitch"][v]))
        self.assertIn("factorB_b2NewHorizons", r["killSwitch"]["V3B"])
        self.assertIn("factorB_b2NewHorizons", r["killSwitch"]["V3AB"])
        self.assertNotIn("factorB_b2NewHorizons", r["killSwitch"]["V3A"])
        self.assertIn("variantRejected_factorA_overDegradationFx", r["killSwitch"]["V3A"])
        nb = r["killSwitch"]["V3B"]["factorB_b2NewHorizons"]
        self.assertGreater(nb["legs"], 0)
        self.assertEqual(sorted(nb["byHorizon"]), ["12", "8"])
        u = r["perLegNetUncertainty"]["V3A"]
        self.assertLessEqual(u["ciBonferroni9833BlockBootstrap48h"][0], u["ci95BlockBootstrap48h"][0])
        self.assertGreaterEqual(u["ciBonferroni9833BlockBootstrap48h"][1], u["ci95BlockBootstrap48h"][1])
        self.assertEqual(r["holmBonferroni"]["m"], 3)
        p6c = r["gates"]["V3A"]["P6_robustness"]["v2ControlExBestSymbol"]
        self.assertAlmostEqual(p6c["netWithoutBestSymbolEur"], rc["netEur"] - p6c["bestSymbolNetEur"], places=9)

    def test_p0_failure_invalidates_run(self):
        rep, _ = self.run_arms(fake_kw={"net": {"V2_control": 43.7713788285 + 1e-4}}, exp_ab_c1_v3=True)
        r = rep["expAbC1V3"]
        self.assertFalse(r["reproduction"]["P0_reproductionPassed"])
        self.assertTrue(r["killSwitch"]["runInvalid_P0Failed"])
        self.assertEqual(r["variantsPassingAllGatesHolmAndKillSwitches"], [])
        for v in Q.EXP_AB_C1_V3_VARIANTS:
            self.assertFalse(r["gates"][v]["allPreregisteredGatesPassed"])

    def test_below_v2_and_dd_kill_switches(self):
        rep, _ = self.run_arms(fake_kw={"net": {"V3B": 43.0}, "dd": {"V3AB": 0.30}}, exp_ab_c1_v3=True)
        k = rep["expAbC1V3"]["killSwitch"]
        self.assertTrue(k["V3B"]["variantRejected_belowV2Control"])
        self.assertTrue(k["V3B"]["variantRejected"])
        self.assertTrue(k["V3AB"]["variantRejected_ddAtOrAbove30Pct"])
        self.assertFalse(rep["expAbC1V3"]["gates"]["V3B"]["P1_economic"]["netNotBelowV2Control"])

    def test_factor_a_fx_over_degradation(self):
        rep, _ = self.run_arms(fake_kw={"net": {"V3A": 40.0}, "fx_demoted": True}, exp_ab_c1_v3=True)
        k = rep["expAbC1V3"]["killSwitch"]
        self.assertEqual(k["V3A"]["factorA_fxClassTuplesEverDemoted"], ["CLASS:fx|PISTAB_B2_VOLREGIME|H1"])
        self.assertTrue(k["V3A"]["variantRejected_factorA_overDegradationFx"])
        self.assertFalse(k["V3AB"]["informational_factorA_overDegradationFx"])  # V3AB NET >= V2: informational only

    def test_exclusive(self):
        for kw in ({"exp_ab_2x2": True}, {"exp_ab_c1_combined": True}, {"exp_ab_c1_v1v2": True}):
            with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                self.run_arms(exp_ab_c1_v3=True, **kw)
            self.assertIn("MXM_EXP_AB_C1_V3_EXCLUDES_EXP_AB_2X2_COMBINED_AND_V1V2", str(cm.exception))

    def test_exclusive_with_exp_universe_supplement_dev(self):
        for kw in ({"exp_universe_supplement_dev": True}, {"exp_universe_supplement_dev": True, "exp_ab_c1_v1v2": True}):
            with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                self.run_arms(exp_ab_c1_v3=True, **kw)
            self.assertIn("MXM_EXP_AB_C1_V3_EXCLUDES_EXP_UNIVERSE_SUPPLEMENT_DEV", str(cm.exception))

    def test_fail_closed_guards(self):
        for fk, code in (({"factor_leak": True}, "MXM_EXP_AB_C1_V3_FACTOR_NOT_ISOLATED:V3B"),
                         ({"drop_b2_params": True}, "MXM_EXP_AB_C1_V3_PARAMETERS_NOT_PREREGISTERED:V3B"),
                         ({"parity": True}, "MXM_EXP_AB_C1_V3_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:V3AB"),
                         ({"tamper": True}, "MXM_EXP_AB_C1_V3_PASSIVE_TELEMETRY_NOT_RECONCILED:V3A"),
                         ({"oos": "V3AB"}, "MXM_EXP_Q1_OOS_ROW_SEEN")):
            with self.subTest(fk=fk), self.assertRaises(SystemExit) as cm:
                self.run_arms(fake_kw=fk, exp_ab_c1_v3=True)
            self.assertIn(code, str(cm.exception))

    def test_p3_boundary_8_fail_9_pass(self):
        for npos, expect in ((8, False), (9, True)):
            rep, _ = self.run_arms(fake_kw={"npos": {"V3A": npos}}, exp_ab_c1_v3=True)
            g = rep["expAbC1V3"]["gates"]["V3A"]["P3_recurrence"]
            with self.subTest(positiveMonths=npos):
                self.assertEqual(g["positiveMonths"], npos)
                self.assertIs(g["positiveMonthsAtLeast9of12"], expect)


class V3Units(unittest.TestCase):
    def test_holm_step_down(self):
        h = Q._v3_holm({"V3A": 0.001, "V3B": 0.02, "V3AB": 0.04})
        self.assertEqual(h["rejected"], {"V3A": True, "V3B": True, "V3AB": True})
        h = Q._v3_holm({"V3A": 0.001, "V3B": 0.03, "V3AB": 0.04})
        self.assertEqual(h["rejected"], {"V3A": True, "V3B": False, "V3AB": False})
        self.assertAlmostEqual(h["steps"][0]["threshold"], 0.05 / 3)
        h = Q._v3_holm({"V3A": None, "V3B": 0.01, "V3AB": 0.5})
        self.assertEqual(h["rejected"], {"V3A": False, "V3B": True, "V3AB": False})

    def test_bonferroni_percentiles_and_min_blocks(self):
        self.assertAlmostEqual(Q.EXP_AB_C1_V3_BONFERRONI_Q[0], 0.05 / 6)
        self.assertAlmostEqual(Q.EXP_AB_C1_V3_BONFERRONI_Q[1], 1 - 0.05 / 6)
        few = Q._v3_uncertainty([(i * Q.BLOCK_MS, 1.0) for i in range(19)])
        self.assertFalse(few["ciValid"])
        self.assertIsNone(few["ciBonferroni9833BlockBootstrap48h"][0])
        self.assertIsNone(few["bootstrapOneSidedPValue"])
        ok = Q._v3_uncertainty([(i * Q.BLOCK_MS, 1.0 + (i % 3)) for i in range(40)])
        self.assertTrue(ok["ciValid"])
        self.assertGreater(ok["ciBonferroni9833BlockBootstrap48h"][0], 0)
        self.assertAlmostEqual(ok["bootstrapOneSidedPValue"], 1 / (Q.N_BOOT + 1))

    def test_factor_b_kill_rules(self):
        def t(rows):
            return {"symbolMonthExitReasonFamilyHorizon": {"rows": rows}}

        def row(h, gross, costs, net, fam="PISTAB_B2_VOLREGIME"):
            return {"family": fam, "horizonBars": h, "legs": 1, "grossMidEur_BRUT": gross, "costsSpreadCommissionSlippageEur": costs,
                    "swapEur": 0.0, "netEur_NET": net}
        nb = Q._v3_b2_new_horizons(t([row(8, 2.0, 1.2, 0.8), row(24, 9.0, 9.0, -50.0), row(8, 9.0, 9.0, -50.0, "PISTAB_B1_LEADLAG")]))
        self.assertEqual(nb["legs"], 1)
        self.assertAlmostEqual(nb["costToBrut"], 0.6)
        nb = Q._v3_b2_new_horizons(t([row(12, -1.0, 0.5, -1.5)]))
        self.assertIsNone(nb["costToBrut"])
        self.assertLess(nb["netEur_NET"], 0)

    def test_pista_b_params_v3(self):
        base = dict(json.loads(json.dumps(Q.EXP_AB_PISTA_B_PREREGISTERED)), preregisteredLiteralsVerified=True)
        self.assertTrue(Q._v3_pista_b_params_ok({"pistaBParameters": base}, False))
        self.assertFalse(Q._v3_pista_b_params_ok({"pistaBParameters": base}, True))
        on = json.loads(json.dumps(base))
        on["b2"]["additionalHorizonsHours"] = [8, 12]
        self.assertTrue(Q._v3_pista_b_params_ok({"pistaBParameters": on}, True))
        self.assertFalse(Q._v3_pista_b_params_ok({"pistaBParameters": on}, False))
        on["b2"]["additionalHorizonsHours"] = [8, 12, 4]
        self.assertFalse(Q._v3_pista_b_params_ok({"pistaBParameters": on}, True))


class V3Workflow(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_input_default_false(self):
        block = WF.read_text().split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        m = re.search(r"\n      exp_ab_c1_v3:\n(?:        .*\n)*", "\n" + block + "\n")
        self.assertIsNotNone(m)
        self.assertIn("        type: boolean\n", m.group(0))
        self.assertIn("        default: false\n", m.group(0))
        self.assertLessEqual(len(re.findall(r"(?m)^      [a-z0-9_]+:\s*$", block)), 25)

    def test_default_plan_byte_identical(self):
        outs = []
        for over in ({}, {"IN_EXP_AB_C1_V3": "false"}, {"IN_EXP_AB_C1_V3": ""}):
            p, o = self.plan(over)
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append(o.split("plan=", 1)[1])
        self.assertEqual(outs[0], outs[1])
        self.assertEqual(outs[0], outs[2])
        self.assertNotIn("expAbC1V3", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = self.plan({"IN_EXP_AB_C1_V3": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(o.split("plan=", 1)[1].strip())["expAbC1V3"], True)
        ex = "MXM_RESEARCH_EXP_AB_C1_V3_EXCLUDES_EXP_AB_2X2_COMBINED_AND_V1V2"
        for over, code in (({"IN_EXP_AB_C1_V3": "true", "IN_WINDOW": "annual_2025_2026"}, "MXM_RESEARCH_EXP_AB_C1_V3_DEV_ONLY"),
                           ({"IN_EXP_AB_C1_V3": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_EXP_AB_C1_V3_DEV_ONLY"),
                           ({"IN_EXP_AB_C1_V3": "yes"}, "MXM_RESEARCH_EXP_AB_C1_V3_INVALID"),
                           ({"IN_EXP_AB_C1_V3": "true", "IN_EXP_AB_2X2": "true"}, ex),
                           ({"IN_EXP_AB_C1_V3": "true", "IN_EXP_AB_C1_COMBINED": "true"}, ex),
                           ({"IN_EXP_AB_C1_V3": "true", "IN_EXP_AB_C1_V1V2": "true"}, ex),
                           ({"IN_EXP_AB_C1_V3": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true"},
                            "MXM_RESEARCH_EXP_AB_C1_V3_EXCLUDES_EXP_UNIVERSE_SUPPLEMENT_DEV")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr + p.stdout)

    def test_exp_universe_supplement_dev_alone_unchanged_by_v3(self):
        # EXP-UX behaviour of PR #1291 kept intact: v3 false/absent does not change the UX plan or its own guards
        for over in ({"IN_EXP_AB_C1_V1V2": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true"},
                     {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true"}):
            a, oa = self.plan(over)
            b, ob = self.plan(dict(over, IN_EXP_AB_C1_V3="false"))
            self.assertEqual((a.returncode, oa, a.stderr[-300:]), (b.returncode, ob, b.stderr[-300:]))
            self.assertNotIn("MXM_RESEARCH_EXP_AB_C1_V3", a.stderr + a.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("          IN_EXP_AB_C1_V3: ${{ inputs.exp_ab_c1_v3 }}\n", t)
        self.assertIn('+ (["--exp-ab-c1-v3"] if plan.get("expAbC1V3") is True else [])', t)


from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, DAYS  # noqa: E402

V2_FLAGS = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
            "expAbC1CombinedPassiveTelemetry": True, "expAbC1V1V2PassiveTelemetry": True, "expAbPistaATimeStopMode": "AdverseOnly"}
FA, FB, FT = "expAbV3ClassFamilyHorizonPooling", "expAbV3B2MultiHorizon", "expAbC1V3PassiveTelemetry"


class NativeV3(unittest.TestCase):
    run_native = V.NativeByteIdentity.run_native
    assert_same = V.NativeByteIdentity.assert_same
    assert_same_modulo_d3 = V.NativeByteIdentity.assert_same_modulo_d3

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expabv3-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-head")
        tree = cls.tmp / "main-tree"
        tree.mkdir()
        blob = subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF, "src", "research/wave2eval",
                               "Directory.Build.props", "Directory.Build.targets", "global.json"], capture_output=True, check=True).stdout
        with tarfile.open(fileobj=io.BytesIO(blob)) as tf:
            tf.extractall(tree, filter="data")
        cls.base_dll = _build(tree / "research" / "wave2eval", cls.tmp / "bin-main")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def test_default_off_byte_identical_to_main_8f0fba3c(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "base", {})
            for name, flags in (("absent", {}), ("false", {FA: False, FB: False, FT: False})):
                r = self.run_native(self.dll, mode, name, flags)
                self.assert_same(base, r, (mode, name))
                self.assertNotIn("expAb", json.loads((r["out"] / "native_summary.json").read_text()))

    def test_v2_flags_identical_to_main_8f0fba3c_without_stripping(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "baseV2", V2_FLAGS)
            r = self.run_native(self.dll, mode, "v2-v3false", dict(V2_FLAGS, **{FA: False, FB: False, FT: False}))
            self.assert_same_modulo_d3(base, r, (mode, "V2"))  # ED60 D3 family fix: decisions identical, UNKNOWN rows only
            self.assertNotIn("v3", json.loads((r["out"] / "native_summary.json").read_text())["expAb"])

    def test_v3_passive_telemetry_decision_neutral_on_every_factor_combination(self):
        for mode in MODES:
            for fa in (False, True):
                for fb in (False, True):
                    flags = dict(V2_FLAGS, **{FA: fa, FB: fb})
                    tag = "A%dB%d" % (fa, fb)
                    off = self.run_native(self.dll, mode, "tel0-" + tag, flags)
                    on = self.run_native(self.dll, mode, "tel1-" + tag, dict(flags, **{FT: True}))
                    self.assert_same(off, on, (mode, tag), strip=V3_PASSIVE_KEYS)
                    tb = json.loads((on["out"] / "native_summary.json").read_text())["expAb"]
                    v3 = tb["v3"]
                    self.assertIs(v3["factorA_classFamilyHorizonPooling"], fa)
                    self.assertIs(v3["factorB_b2MultiHorizon"], fb)
                    self.assertEqual(v3["b2EmissionHorizonsHours"], [8, 12, 24] if fb else [24])
                    self.assertIs(v3["b2MultiHorizonLiteralsVerified"], True)
                    self.assertIs(v3["classPoolAdapterConfigEqualsCoreDefault"], True)
                    for k in V3_PASSIVE_KEYS[1:]:
                        self.assertIn(k, tb, (mode, tag, k))
                    if not fa:
                        self.assertEqual(v3["classRejectsApplied"], 0)
                    print("EXPABV3_NATIVE", mode, tag, "cycles", len((on["out"] / "cycles.csv").read_text().splitlines()) - 1,
                          "b2Events", v3["b2EmittedEvents"], "classRejectsApplied", v3["classRejectsApplied"],
                          "classEverDemoted", len(tb["adapterClassState"]["classTuplesEverDemoted"]))

    def test_invalid_flags_fail_closed(self):
        mode = MODES[0]
        for name, flags, code in (("badA", {FA: "true"}, "INPUT_EXP_AB_V3_CLASS_POOLING_FLAG_INVALID"),
                                  ("badB", {FB: 1}, "INPUT_EXP_AB_V3_B2_MULTI_HORIZON_FLAG_INVALID"),
                                  ("badT", {FT: "yes"}, "INPUT_EXP_AB_C1_V3_FLAG_INVALID"),
                                  ("aNoB", {FA: True}, "INPUT_EXP_AB_V3_CLASS_POOLING_REQUIRES_PISTA_B"),
                                  ("bNoB", {FB: True}, "INPUT_EXP_AB_V3_B2_MULTI_HORIZON_REQUIRES_PISTA_B")):
            with self.subTest(name=name):
                r = self.run_native(self.dll, mode, name, flags)
                self.assertNotEqual(r["rc"], 0)
                self.assertIn(code, r["log"])


if __name__ == "__main__":
    unittest.main()
