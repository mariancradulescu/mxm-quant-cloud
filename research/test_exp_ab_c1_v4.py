"""EXP-AB+C1 V4 2x2 on top of V2 (Factor P = persistent-evidence cooldown probe on the per-symbol XIX-A adapter and the V3A class
pool, Factor G = reject Track B entries whose requested stop 1.35*sigma1h*sqrt(H) exceeds the 2.5% cap): workflow opt-in default
OFF, 4 clean arms on roster 17 (no U25, B2 H24 only), fail-closed exclusivity with every prior EXP-AB / EXP-UX opt-in, P0
reproduction of V2 (+43.7713788285 +- 1e-6), preregistered gates P0..P8, Holm-Bonferroni over 3 variants (CI 98.33%),
ex-best-symbol, kill-switches (STOP+STOP_GAP, DD / NET < V2, K-P FX over-degradation, K-G shadow positive / > 50% B2 blocked),
unknown-family invalidation, OOS fail-closed, native default-OFF byte identity vs main 908b30c3 and V4 passive telemetry decision
neutrality on every factor combination.

SYNTHETIC only (fake native evaluator) plus native Wave2Eval on synthetic ticks. No Dev/OOS market data, no sealed files,
no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_c1_v4 -v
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

IDS = ("V2_control", "V4P", "V4G", "V4PG")
MONTHS = C1.MONTHS
WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_AB_C1_V4_BASELINE_REF", "908b30c3d53fd85ed3a440a924971a13d028cf9c")  # main after PR #1292 (V3)
V4_PASSIVE_KEYS = ("v4", "symbolAdapterState", "volCapRejectedTelemetry")
PRIOR = ("exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v1v2", "exp_ab_c1_v3", "exp_universe_supplement_dev")
SPEC = {  # arm -> (NET, positive months, legs, DD_B)
    "V2_control": (43.77137882845891, 7, 282, 0.0691563888101643),
    "V4P": (50.0, 10, 240, 0.065), "V4G": (48.0, 10, 260, 0.068), "V4PG": (52.0, 11, 250, 0.066)}


def _ledger(led: Path, aid: str, kw: dict) -> list[dict]:
    led.mkdir(parents=True, exist_ok=True)
    total, npos, n, _ = SPEC[aid]
    total = kw.get("net", {}).get(aid, total)
    npos = kw.get("npos", {}).get(aid, npos)
    rows = []
    syms = ("ETHUSD", "AMD.US", "EURUSD", "US500")
    reasons = ("STOP", "HORIZON", "PISTAA_NO_PROGRESS_TIME_STOP", "STOP_GAP")
    per = total / n
    for i in range(n):
        m = MONTHS[i % 12]
        ex = C1._ms(int(m[:4]), int(m[5:]), 2 + (i // 12) % 26)
        sign = 1 if (i % 12) < npos else -1
        net = per * sign * (1.0 + 0.01 * (i % 3))
        sym = syms[i % 4]
        fam, hz = "PISTAB_B2_VOLREGIME", 24
        if sym == "ETHUSD" and i % 3 == 0:
            fam, hz = "PISTAB_B1_LEADLAG", 8
        rows.append({"id": "P%d" % (i // 2), "symbol": sym, "horizon": hz, "family": fam,
                     "exit_reason": reasons[i % 4], "gross_mid_eur": net + 0.05,
                     "spread_cost_eur": 0.03, "commission_eur": 0.01, "slippage_eur": 0.01, "swap_eur": 0.0, "net_eur": net,
                     "entry_ms": ex - 7_200_000, "exit_ms": ex})
    drift = total - sum(r["net_eur"] for r in rows)
    rows[1]["net_eur"] += drift
    rows[1]["gross_mid_eur"] += drift
    if aid in kw.get("stop_loss", {}):  # move NET from a HORIZON leg (i=1) to a STOP leg (i=0): total NET unchanged
        x = kw["stop_loss"][aid]
        for j, sgn in ((0, 1.0), (1, -1.0)):
            rows[j]["net_eur"] += sgn * x
            rows[j]["gross_mid_eur"] += sgn * x
    if aid in kw.get("concentrate", {}):  # one symbol carries the whole NET: total passes, ex-best-symbol fails
        x = kw["concentrate"][aid]
        eth = [r for r in rows if r["symbol"] == "ETHUSD"]
        other = [r for r in rows if r["symbol"] != "ETHUSD"]
        for grp, amt in ((eth, x), (other, -x)):
            for r in grp:
                r["net_eur"] += amt / len(grp)
                r["gross_mid_eur"] += amt / len(grp)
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


def _fh_rows(rows, unknown=False):
    agg = {}
    for r in rows:
        fam = "UNKNOWN" if unknown and r["symbol"] == "US500" else r["family"]
        k = (r["symbol"], Q._c1_month(r["exit_ms"]), r["exit_reason"], fam, int(r["horizon"]))
        a = agg.setdefault(k, {"legs": 0, "gross": 0.0, "net": 0.0, "costs": 0.0})
        a["legs"] += 1
        a["gross"] += r["gross_mid_eur"]
        a["net"] += r["net_eur"]
        a["costs"] += r["spread_cost_eur"] + r["commission_eur"] + r["slippage_eur"]
    return [{"symbol": k[0], "month": k[1], "exitReason": k[2], "family": k[3], "horizonBars": k[4], "legs": a["legs"],
             "positions": a["legs"], "grossMidEur_BRUT": a["gross"], "spreadCostEur": 0.0, "commissionEur": 0.0, "slippageEur": 0.0,
             "swapEur": 0.0, "costsSpreadCommissionSlippageEur": a["costs"], "netEur_NET": a["net"]} for k, a in sorted(agg.items())]


class V4Fake(AB.ABFake):
    def __init__(self, work, **kw):
        self.vkw = kw
        super().__init__(work)

    def __call__(self, cmd, check=False):
        out = Path(cmd[cmd.index("--out") + 1])
        aid = out.name
        if aid not in IDS or "--exp-ab-c1-v4-passive-telemetry" not in cmd:
            return super().__call__(cmd, check)
        self.calls.append(cmd)
        kw = self.vkw
        rows = _ledger(self.work / "private-ledgers", aid, kw)
        v3a = "--exp-ab-v3-class-family-horizon-pooling" in cmd
        v4p, v4g = "--exp-ab-v4-adapter-persist-post-cooldown" in cmd, "--exp-ab-v4-reject-vol-cap-clipped-entries" in cmd
        t = AB._telemetry("--exp-ab-pista-a" in cmd, "--exp-ab-pista-b" in cmd, 100.0)
        t["combinedPassiveTelemetry"] = True
        t["v1v2PassiveTelemetry"] = "--exp-ab-c1-v1v2-passive-telemetry" in cmd
        t["symbolMonthExitReason"] = {"schema": "mxm.expab-c1.symbol-month-exit-reason.v1", "decisionNeutral": True,
                                      "monthBasis": "EXIT_MONTH_UTC", "rows": C1._telemetry_rows(rows)}
        t["symbolMonthExitReasonFamilyHorizon"] = {"schema": "x", "decisionNeutral": True,
                                                   "rows": _fh_rows(rows, kw.get("unknown_family") == aid)}
        t["pistaATimeStopMode"] = cmd[cmd.index("--exp-ab-pista-a-time-stop-mode") + 1] if "--exp-ab-pista-a-time-stop-mode" in cmd else "Standard"
        if kw.get("factor_leak") == aid:
            v4g = not v4g
        t["v3"] = {"schema": "mxm.expab-c1-v3.flags.v1", "factorA_classFamilyHorizonPooling": v3a, "factorB_b2MultiHorizon": False,
                   "passiveTelemetry": "--exp-ab-c1-v3-passive-telemetry" in cmd, "b2EmissionHorizonsHours": [24],
                   "b2MultiHorizonLiteralsVerified": True, "b2EmittedEvents": 30, "classPoolPresent": True,
                   "classPoolAdapterConfigEqualsCoreDefault": True, "classPoolIgnoredFutureObservations": 0,
                   "classRejectsApplied": 3 if v3a else 0, "economicVerdict": "UNDEMONSTRATED"}
        if kw.get("b2h12") == aid:
            t["v3"]["b2EmissionHorizonsHours"] = [12, 24]
        t["b2ConfirmationAtEntry"] = {"executedB2Positions": kw.get("b2_exec", {}).get(aid, 20), "executedB2IndependentEvents": 12, "rows": []}
        t["adapterClassState"] = {"factorAApplied": v3a, "classTuplesEverDemoted": [], "transitions": [], "countersByClassTuple": {}}
        t["v4"] = {"schema": "mxm.expab-c1-v4.flags.v1", "factorP_adapterPersistPostCooldown": v4p, "factorG_rejectVolCapClippedEntries": v4g,
                   "passiveTelemetry": True, "factorA_classFamilyHorizonPooling": v3a, "decisionChanging": v4p or v4g,
                   "scope": "DEV_WAVE2EVAL_ONLY", "replayCloudParityClaimed": False, "symbolAdapterAttached": True,
                   "symbolAdapterPersistEvidenceAfterCooldown": v4p, "classPoolPersistEvidenceAfterCooldown": v4p,
                   "symbolAdapterConfigEqualsCoreDefault": True, "classPoolAdapterConfigEqualsCoreDefault": True,
                   "b2EmissionHorizonsHours": [24], "pistaBLiteralsVerified": True, "stopSigmaMultiple": 1.35, "maxStopFraction": 0.025,
                   "volCapRejectsApplied": 7 if v4g else 0, "economicVerdict": "UNDEMONSTRATED"}
        if kw.get("g_leak") == aid:
            t["v4"]["volCapRejectsApplied"] = 1
        fxd = {"fxSymbolTuplesEverDemoted": [], "fxSymbolSoftDemotedRejectsApplied": kw.get("fx_sym", {}).get(aid, 2),
               "fxClassTuplesEverDemoted": [], "fxClassRejectsApplied": kw.get("fx_cls", {}).get(aid, 0)}
        final = [{"symbol": "EURUSD", "familyId": "PISTAB_B2_VOLREGIME", "horizon": "H24", "obsCount": 9.8, "assetClass": "fx",
                  "persistentCooldownProbeAdmits": (2 if v4p else 0) + (1 if kw.get("p_leak") == aid else 0)}]
        t["symbolAdapterState"] = {"schema": "mxm.expab-c1-v4.symbol-adapter-state.v1", "decisionNeutral": True, "final": final,
                                   "classFinal": [], "monthEndSnapshots": [], "fxDegradation": fxd}
        sh = kw.get("shadow", {}).get(aid, (12.0, -3.5))
        t["volCapRejectedTelemetry"] = {"schema": "mxm.expab-c1-v4.vol-cap-rejected.v1", "decisionNeutral": True,
                                        "mode": "APPLIED" if v4g else "COUNTERFACTUAL", "b2CandidatesTotal": 400,
                                        "b2RejectsApplied": 40 if v4g else 0, "b2BlockRateAtGate": kw.get("b2_rate", {}).get(aid, 0.1),
                                        "shadowEpisodes": 300, "shadowEffectiveObservations": sh[0], "shadowWeightedMeanNetBps": sh[1],
                                        "shadowMeanNetBps": sh[1], "shadowSumNetBps": sh[1] * 300, "rows": []}
        if kw.get("parity") == aid:
            t["replayCloudParityClaimed"] = True
        if kw.get("tamper") == aid:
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


class V4Arms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = V4Fake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake

    def test_default_off_unchanged(self):
        rep, fake = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("expAbC1V4", rep)
        self.assertFalse(any(f in c for c in fake.calls for f in ("--exp-ab-c1-v4-passive-telemetry", "--exp-ab-v4-adapter-persist-post-cooldown",
                                                                   "--exp-ab-v4-reject-vol-cap-clipped-entries")))

    def test_four_clean_arms_factors_and_p0(self):
        rep, fake = self.run_arms(exp_ab_c1_v4=True)
        self.assertEqual(len(fake.calls), 10)
        calls = {Path(c[c.index("--out") + 1]).name: c for c in fake.calls[6:]}
        self.assertEqual(sorted(calls), sorted(IDS))
        flags = {a: ("--exp-ab-pista-a" in c, "--exp-ab-pista-b" in c, "--exp-c1-causal-constraint-cleanup" in c,
                     "--exp-ab-c1-v1v2-passive-telemetry" in c, "--exp-ab-c1-v3-passive-telemetry" in c,
                     "--exp-ab-c1-v4-passive-telemetry" in c, "--exp-q1-roster-17" in c,
                     c[c.index("--exp-ab-pista-a-time-stop-mode") + 1], "--exp-ab-v3-b2-multi-horizon" in c,
                     "--exp-ab-v3-class-family-horizon-pooling" in c, "--exp-ab-v4-adapter-persist-post-cooldown" in c,
                     "--exp-ab-v4-reject-vol-cap-clipped-entries" in c)
                 for a, c in calls.items()}
        base = (True, True, True, True, True, True, True, "AdverseOnly", False)
        self.assertEqual(flags, {"V2_control": base + (False, False, False), "V4P": base + (True, True, False),
                                 "V4G": base + (False, False, True), "V4PG": base + (True, True, True)})
        r = rep["expAbC1V4"]
        self.assertEqual(r["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(r["replayCloudParityClaimed"], False)
        self.assertEqual(r["oos_rows_seen"], 0)
        self.assertEqual(r["b2HorizonsHours"], [24])
        self.assertEqual(r["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertTrue(r["reproduction"]["P0_reproductionPassed"], json.dumps(r["reproduction"]))
        rc = r["reproduction"]["V2_control"]
        self.assertAlmostEqual(rc["netEur"], 43.7713788285, delta=1e-6)
        self.assertEqual((rc["closedCycles"], rc["positiveMonths"]), (141, 7))
        self.assertTrue(r["killSwitch"]["runValid"])
        self.assertEqual(r["holmBonferroni"]["m"], 3)
        for v in Q.EXP_AB_C1_V4_VARIANTS:
            g = r["gates"][v]
            self.assertTrue(g["roster17WinnerGates_P0_P1_P2_P3_P6_P7_P8"], (v, g))
            self.assertFalse(r["killSwitch"][v]["variantRejected"], (v, r["killSwitch"][v]))
            self.assertEqual(g["P7_protections"]["timeStopMode"], "AdverseOnly")
        self.assertEqual(r["roster17Winners_P4DecidedOnUX"], ["V4P", "V4G", "V4PG"])
        ks = r["killSwitch"]
        self.assertIn("variantRejected_factorP_fxOverDegradation", ks["V4P"])
        self.assertNotIn("variantRejected_factorG_shadowPositive", ks["V4P"])
        self.assertIn("variantRejected_factorG_shadowPositive", ks["V4G"])
        self.assertNotIn("variantRejected_factorP_fxOverDegradation", ks["V4G"])
        self.assertIn("variantRejected_factorP_fxOverDegradation", ks["V4PG"])
        self.assertIn("variantRejected_factorG_b2BlockedAbove50Pct", ks["V4PG"])
        for aid in IDS:
            self.assertEqual(sorted(r["v4PassiveTelemetry"][aid]), sorted(V4_PASSIVE_KEYS))
            self.assertTrue(r["passiveTelemetryReconciliation"][aid]["reconciled"], aid)
            self.assertTrue(r["familyHorizonReconciliation"][aid]["reconciled"], aid)

    def test_p0_tolerance_1e6(self):
        for delta, ok in ((5e-7, True), (2e-6, False)):
            with self.subTest(delta=delta):
                rep, _ = self.run_arms(fake_kw={"net": {"V2_control": 43.77137882845891 + delta}}, exp_ab_c1_v4=True)
                r = rep["expAbC1V4"]
                self.assertIs(r["reproduction"]["P0_reproductionPassed"], ok)
                self.assertIs(r["killSwitch"]["runInvalid_P0Failed"], not ok)
                if not ok:
                    self.assertEqual(r["roster17Winners_P4DecidedOnUX"], [])
                    self.assertEqual(r["variantsPassingAllGatesHolmAndKillSwitches"], [])

    def test_stop_plus_stop_gap_kill(self):
        for x, rejected in ((-200.0, True), (-20.0, False)):
            with self.subTest(x=x):
                rep, _ = self.run_arms(fake_kw={"stop_loss": {"V4G": x}}, exp_ab_c1_v4=True)
                k = rep["expAbC1V4"]["killSwitch"]["V4G"]
                self.assertIs(k["variantRejected_stopPlusStopGapBelowMinus100Eur"], rejected)
                self.assertIs(k["variantRejected"], rejected)
                self.assertIs(rep["expAbC1V4"]["gates"]["V4G"]["P6_robustness"]["stopPlusStopGapAtLeastMinus100Eur"], not rejected)

    def test_below_v2_and_dd_kill_switches(self):
        rep, _ = self.run_arms(fake_kw={"net": {"V4G": 43.0}, "dd": {"V4PG": 0.30}}, exp_ab_c1_v4=True)
        k = rep["expAbC1V4"]["killSwitch"]
        self.assertTrue(k["V4G"]["variantRejected_belowV2Control"])
        self.assertTrue(k["V4PG"]["variantRejected_ddAtOrAbove30Pct"])
        self.assertFalse(k["V4P"]["variantRejected"])
        self.assertEqual(rep["expAbC1V4"]["roster17Winners_P4DecidedOnUX"], ["V4P"])

    def test_factor_p_fx_kill(self):
        for fk, rejected in (({"fx_cls": {"V4P": 1}}, True), ({"fx_sym": {"V4P": 3, "V2_control": 2}}, True),
                             ({"fx_sym": {"V4P": 2, "V2_control": 2}}, False), ({"fx_cls": {"V4G": 5}}, False)):
            with self.subTest(fk=fk):
                rep, _ = self.run_arms(fake_kw=fk, exp_ab_c1_v4=True)
                k = rep["expAbC1V4"]["killSwitch"]
                self.assertIs(k["V4P"]["variantRejected_factorP_fxOverDegradation"], rejected)
                self.assertIs(k["V4P"]["variantRejected"], rejected)
                self.assertFalse(k["V4G"]["variantRejected"])  # K-P only applies to the arms with Factor P

    def test_factor_g_shadow_positive_kill(self):
        for sh, rejected in (((12.0, 0.8), True), ((9.9, 5.0), False), ((12.0, -0.1), False), ((10.0, 1e-9), True), ((12.0, 0.0), False)):
            with self.subTest(sh=sh):
                rep, _ = self.run_arms(fake_kw={"shadow": {"V4G": sh}}, exp_ab_c1_v4=True)
                k = rep["expAbC1V4"]["killSwitch"]["V4G"]
                self.assertIs(k["variantRejected_factorG_shadowPositive"], rejected)
                self.assertIs(k["variantRejected"], rejected)

    def test_factor_g_b2_block_kill(self):
        for fk, rejected in (({"b2_exec": {"V4G": 9, "V2_control": 20}}, True), ({"b2_exec": {"V4G": 10, "V2_control": 20}}, False),
                             ({"b2_rate": {"V4G": 0.51}}, True), ({"b2_rate": {"V4G": 0.5}}, False)):
            with self.subTest(fk=fk):
                rep, _ = self.run_arms(fake_kw=fk, exp_ab_c1_v4=True)
                k = rep["expAbC1V4"]["killSwitch"]["V4G"]
                self.assertIs(k["variantRejected_factorG_b2BlockedAbove50Pct"], rejected)
                self.assertIs(k["variantRejected"], rejected)

    def test_unknown_family_invalidates_run(self):
        rep, _ = self.run_arms(fake_kw={"unknown_family": "V4PG"}, exp_ab_c1_v4=True)
        r = rep["expAbC1V4"]
        self.assertTrue(r["killSwitch"]["runInvalid_legsWithUnknownFamily"])
        self.assertFalse(r["killSwitch"]["runValid"])
        self.assertGreater(r["killSwitch"]["legsWithUnknownFamily"]["V4PG"], 0)
        self.assertEqual(r["killSwitch"]["legsWithUnknownFamily"]["V4P"], 0)
        self.assertEqual(r["roster17Winners_P4DecidedOnUX"], [])
        for v in Q.EXP_AB_C1_V4_VARIANTS:
            self.assertFalse(r["gates"][v]["roster17WinnerGates_P0_P1_P2_P3_P6_P7_P8"])

    def test_p6_ex_best_symbol(self):
        rep, _ = self.run_arms(fake_kw={"concentrate": {"V4P": 80.0}}, exp_ab_c1_v4=True)
        g = rep["expAbC1V4"]["gates"]["V4P"]
        self.assertTrue(g["P1_economic"]["netAtLeast10Eur"] and g["P1_economic"]["netNotBelowV2Control"])
        self.assertEqual(g["P6_robustness"]["bestSymbol"], "ETHUSD")
        self.assertFalse(g["P6_robustness"]["exBestSymbolNetAbove0"])
        self.assertLess(g["P6_robustness"]["netWithoutBestSymbolEur"], 0)
        self.assertFalse(g["roster17WinnerGates_P0_P1_P2_P3_P6_P7_P8"])
        self.assertNotIn("V4P", rep["expAbC1V4"]["roster17Winners_P4DecidedOnUX"])
        self.assertTrue(rep["expAbC1V4"]["gates"]["V4G"]["P6_robustness"]["exBestSymbolNetAbove0"])

    def test_p3_boundary_8_fail_9_pass(self):
        for npos, expect in ((8, False), (9, True)):
            rep, _ = self.run_arms(fake_kw={"npos": {"V4G": npos}}, exp_ab_c1_v4=True)
            g = rep["expAbC1V4"]["gates"]["V4G"]["P3_recurrence"]
            with self.subTest(positiveMonths=npos):
                self.assertEqual(g["positiveMonths"], npos)
                self.assertIs(g["positiveMonthsAtLeast9of12"], expect)

    def test_exclusive_with_every_prior_opt_in(self):
        for f in PRIOR:
            for extra in ({}, {"exp_ab_c1_v1v2": True}):
                kw = dict(extra, **{f: True})
                with self.subTest(flag=f, extra=extra), self.assertRaises(SystemExit) as cm:
                    self.run_arms(exp_ab_c1_v4=True, **kw)
                self.assertIn("MXM_EXP_AB_C1_V4_EXCLUDES_PRIOR_EXP_AB_AND_EXP_UX_OPT_INS", str(cm.exception))

    def test_fail_closed_guards(self):
        for fk, code in (({"factor_leak": "V4P"}, "MXM_EXP_AB_C1_V4_FACTOR_NOT_ISOLATED:V4P"),
                         ({"g_leak": "V4P"}, "MXM_EXP_AB_C1_V4_FACTOR_G_LEAK:V4P"),
                         ({"p_leak": "V4G"}, "MXM_EXP_AB_C1_V4_FACTOR_P_LEAK:V4G"),
                         ({"b2h12": "V4G"}, "MXM_EXP_AB_C1_V4_FACTOR_PARAMETERS_NOT_PREREGISTERED:V4G"),
                         ({"parity": "V4PG"}, "MXM_EXP_AB_C1_V4_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:V4PG"),
                         ({"tamper": "V4P"}, "MXM_EXP_AB_C1_V4_PASSIVE_TELEMETRY_NOT_RECONCILED:V4P"),
                         ({"oos": "V4PG"}, "MXM_EXP_Q1_OOS_ROW_SEEN")):
            with self.subTest(fk=fk), self.assertRaises(SystemExit) as cm:
                self.run_arms(fake_kw=fk, exp_ab_c1_v4=True)
            self.assertIn(code, str(cm.exception))


class V4Units(unittest.TestCase):
    def test_bonferroni_percentiles_m3(self):
        self.assertAlmostEqual(Q.EXP_AB_C1_V4_BONFERRONI_Q[0], 0.05 / 6)
        self.assertAlmostEqual(Q.EXP_AB_C1_V4_BONFERRONI_Q[1], 1 - 0.05 / 6)
        self.assertEqual(len(Q.EXP_AB_C1_V4_VARIANTS), 3)

    def test_p4_passes_95_but_fails_9833(self):
        u = {"ciValid": True, "blocks48h": 40, "ci95BlockBootstrap48h": [0.05, 0.9], "ciBonferroni9833BlockBootstrap48h": [-0.01, 1.0]}
        p = Q._v4_p4(u, True)
        self.assertTrue(p["perLegNetCi95LowerAbove0"])
        self.assertFalse(p["perLegNetCiBonferroni9833LowerAbove0"])
        self.assertFalse(p["passed"])
        u2 = dict(u, ciBonferroni9833BlockBootstrap48h=[0.001, 1.0])
        self.assertTrue(Q._v4_p4(u2, True)["passed"])
        self.assertFalse(Q._v4_p4(u2, False)["passed"])  # Holm null not rejected
        self.assertFalse(Q._v4_p4(dict(u2, ciValid=False), True)["passed"])  # < 20 blocks

    def test_p4_real_bootstrap(self):
        few = Q._v3_uncertainty([(i * Q.BLOCK_MS, 1.0) for i in range(19)])
        self.assertFalse(Q._v4_p4(few, True)["passed"])
        ok = Q._v3_uncertainty([(i * Q.BLOCK_MS, 1.0 + (i % 3)) for i in range(40)])
        self.assertTrue(ok["ciValid"])
        self.assertLessEqual(ok["ciBonferroni9833BlockBootstrap48h"][0], ok["ci95BlockBootstrap48h"][0])
        self.assertTrue(Q._v4_p4(ok, True)["passed"])

    def test_ex_best_symbol_unit(self):
        per = {"A": {"netEur_NET": 30.0}, "B": {"netEur_NET": 5.0}, "C": {"netEur_NET": -10.0}}
        x = Q._v4_ex_best_symbol(per, 25.0)
        self.assertEqual((x["bestSymbol"], x["netWithoutBestSymbolEur"], x["exBestSymbolNetAbove0"]), ("A", -5.0, False))
        self.assertTrue(Q._v4_ex_best_symbol({"A": {"netEur_NET": 10.0}, "B": {"netEur_NET": 5.0}}, 15.0)["exBestSymbolNetAbove0"])
        self.assertFalse(Q._v4_ex_best_symbol({}, 15.0)["exBestSymbolNetAbove0"])

    def test_kill_g_fail_closed_without_cadence_measure(self):
        k = Q._v4_kill_factor_g({"volCapRejectedTelemetry": {}}, {"b2ConfirmationAtEntry": {"executedB2Positions": 20}})
        self.assertTrue(k["variantRejected_factorG_b2BlockedAbove50Pct"])
        self.assertFalse(k["variantRejected_factorG_shadowPositive"])

    def test_unknown_family_unit(self):
        rows = [{"family": "UNKNOWN", "legs": 2}, {"family": "", "legs": 1}, {"family": "PISTAB_B2_VOLREGIME", "legs": 9}]
        self.assertEqual(Q._v4_unknown_family_legs({"symbolMonthExitReasonFamilyHorizon": {"rows": rows}}), 3)


class V4Workflow(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_input_default_false(self):
        block = WF.read_text().split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        m = re.search(r"\n      exp_ab_c1_v4:\n(?:        .*\n)*", "\n" + block + "\n")
        self.assertIsNotNone(m)
        self.assertIn("        type: boolean\n", m.group(0))
        self.assertIn("        default: false\n", m.group(0))
        self.assertLessEqual(len(re.findall(r"(?m)^      [a-z0-9_]+:\s*$", block)), 25)

    def test_default_plan_byte_identical(self):
        outs = []
        for over in ({}, {"IN_EXP_AB_C1_V4": "false"}, {"IN_EXP_AB_C1_V4": ""}):
            p, o = self.plan(over)
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append(o.split("plan=", 1)[1])
        self.assertEqual(outs[0], outs[1])
        self.assertEqual(outs[0], outs[2])
        self.assertNotIn("expAbC1V4", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = self.plan({"IN_EXP_AB_C1_V4": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["expAbC1V4"], True)
        self.assertNotIn("expAbC1V3", plan)
        ex = "MXM_RESEARCH_EXP_AB_C1_V4_EXCLUDES_PRIOR_EXP_AB_AND_EXP_UX_OPT_INS"
        cases = [({"IN_EXP_AB_C1_V4": "true", "IN_WINDOW": "annual_2025_2026"}, "MXM_RESEARCH_EXP_AB_C1_V4_DEV_ONLY"),
                 ({"IN_EXP_AB_C1_V4": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_EXP_AB_C1_V4_DEV_ONLY"),
                 ({"IN_EXP_AB_C1_V4": "yes"}, "MXM_RESEARCH_EXP_AB_C1_V4_INVALID")]
        for env in ("IN_EXP_AB_2X2", "IN_EXP_AB_C1_COMBINED", "IN_EXP_AB_C1_V1V2", "IN_EXP_AB_C1_V3", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV"):
            cases.append(({"IN_EXP_AB_C1_V4": "true", env: "true"}, ex))
        cases.append(({"IN_EXP_AB_C1_V4": "true", "IN_EXP_AB_C1_V1V2": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true"}, ex))
        for over, code in cases:
            with self.subTest(over=over):
                p, o = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr + p.stdout + o)

    def test_prior_opt_ins_unchanged_by_v4_false(self):
        for over in ({"IN_EXP_AB_C1_V3": "true"}, {"IN_EXP_AB_C1_V1V2": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true"},
                     {"IN_EXP_AB_2X2": "true"}, {"IN_EXP_AB_C1_COMBINED": "true"}, {"IN_EXP_AB_C1_V1V2": "true"}):
            with self.subTest(over=over):
                a, oa = self.plan(over)
                b, ob = self.plan(dict(over, IN_EXP_AB_C1_V4="false"))
                self.assertEqual((a.returncode, oa), (b.returncode, ob))
                self.assertNotIn("MXM_RESEARCH_EXP_AB_C1_V4", a.stderr + a.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("          IN_EXP_AB_C1_V4: ${{ inputs.exp_ab_c1_v4 }}\n", t)
        self.assertIn('+ (["--exp-ab-c1-v4"] if plan.get("expAbC1V4") is True else [])', t)
        self.assertIn("if exp_ab_v4 and (exp_ab or exp_ab_c1 or exp_ab_v or exp_ab_v3 or exp_ux):", t)


from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, DAYS  # noqa: E402,F401

V2_FLAGS = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
            "expAbC1CombinedPassiveTelemetry": True, "expAbC1V1V2PassiveTelemetry": True, "expAbPistaATimeStopMode": "AdverseOnly",
            "expAbC1V3PassiveTelemetry": True}
FA, FP, FG, FT = "expAbV3ClassFamilyHorizonPooling", "expAbV4AdapterPersistPostCooldown", "expAbV4RejectVolCapClippedEntries", "expAbC1V4PassiveTelemetry"


class NativeV4(unittest.TestCase):
    run_native = V.NativeByteIdentity.run_native
    assert_same = V.NativeByteIdentity.assert_same
    assert_same_modulo_d3 = V.NativeByteIdentity.assert_same_modulo_d3

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expabv4-"))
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

    def test_default_off_byte_identical_to_main_908b30c3(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "base", {})
            for name, flags in (("absent", {}), ("false", {FP: False, FG: False, FT: False})):
                r = self.run_native(self.dll, mode, name, flags)
                self.assert_same(base, r, (mode, name))
                self.assertNotIn("expAb", json.loads((r["out"] / "native_summary.json").read_text()))

    def test_v2_and_v3a_flags_identical_to_main_908b30c3_without_stripping(self):
        for mode in MODES:
            for tag, flags in (("V2", V2_FLAGS), ("V3A", dict(V2_FLAGS, **{FA: True}))):
                base = self.run_native(self.base_dll, mode, "base" + tag, flags)
                r = self.run_native(self.dll, mode, tag + "-v4false", dict(flags, **{FP: False, FG: False, FT: False}))
                self.assert_same_modulo_d3(base, r, (mode, tag))  # ED60 D3 family fix: decisions identical, UNKNOWN rows only
                self.assertNotIn("v4", json.loads((r["out"] / "native_summary.json").read_text())["expAb"])

    def test_v4_passive_telemetry_decision_neutral_on_every_factor_combination(self):
        for mode in MODES:
            for fp in (False, True):
                for fg in (False, True):
                    flags = dict(V2_FLAGS, **{FA: fp, FP: fp, FG: fg})
                    tag = "P%dG%d" % (fp, fg)
                    off = self.run_native(self.dll, mode, "tel0-" + tag, flags)
                    on = self.run_native(self.dll, mode, "tel1-" + tag, dict(flags, **{FT: True}))
                    self.assert_same(off, on, (mode, tag), strip=V4_PASSIVE_KEYS)
                    tb = json.loads((on["out"] / "native_summary.json").read_text())["expAb"]
                    v4 = tb["v4"]
                    self.assertIs(v4["factorP_adapterPersistPostCooldown"], fp)
                    self.assertIs(v4["factorG_rejectVolCapClippedEntries"], fg)
                    self.assertIs(v4["symbolAdapterPersistEvidenceAfterCooldown"], fp)
                    self.assertIs(v4["classPoolPersistEvidenceAfterCooldown"], fp)
                    self.assertIs(v4["symbolAdapterConfigEqualsCoreDefault"], True)
                    self.assertIs(v4["pistaBLiteralsVerified"], True)
                    self.assertEqual(v4["b2EmissionHorizonsHours"], [24])
                    self.assertEqual(tb["v3"]["b2EmissionHorizonsHours"], [24])
                    for k in V4_PASSIVE_KEYS[1:]:
                        self.assertIn(k, tb, (mode, tag, k))
                    vt = tb["volCapRejectedTelemetry"]
                    self.assertEqual(vt["mode"], "APPLIED" if fg else "COUNTERFACTUAL")
                    for k in ("shadowEpisodes", "shadowMeanNetBps", "shadowSumNetBps", "b2CandidatesTotal"):
                        self.assertIn(k, vt, (mode, tag, k))
                    if not fg:
                        self.assertEqual(v4["volCapRejectsApplied"], 0)
                    if not fp:
                        self.assertTrue(all(int(r.get("persistentCooldownProbeAdmits") or 0) == 0 for r in tb["symbolAdapterState"]["final"]))
                    print("EXPABV4_NATIVE", mode, tag, "cycles", len((on["out"] / "cycles.csv").read_text().splitlines()) - 1,
                          "b2Candidates", vt["b2CandidatesTotal"], "volCapRejectsApplied", v4["volCapRejectsApplied"],
                          "shadowEpisodes", vt["shadowEpisodes"], "symTuples", len(tb["symbolAdapterState"]["final"]))

    def test_v4_telemetry_only_identical_to_v3_counterparts(self):
        for mode in MODES:
            for tag, flags in (("V2", V2_FLAGS), ("V3A", dict(V2_FLAGS, **{FA: True}))):
                a = self.run_native(self.dll, mode, "v3-" + tag, flags)
                b = self.run_native(self.dll, mode, "v4tel-" + tag, dict(flags, **{FT: True}))
                self.assert_same(a, b, (mode, tag), strip=V4_PASSIVE_KEYS)

    def test_invalid_flags_fail_closed(self):
        mode = MODES[0]
        for name, flags, code in (("badP", dict(V2_FLAGS, **{FA: True, FP: "true"}), "INPUT_EXP_AB_V4_PERSIST_FLAG_INVALID"),
                                  ("badG", dict(V2_FLAGS, **{FG: 1}), "INPUT_EXP_AB_V4_VOL_CAP_GATE_FLAG_INVALID"),
                                  ("badT", {FT: "yes"}, "INPUT_EXP_AB_C1_V4_FLAG_INVALID"),
                                  ("pNoB", {FP: True}, "INPUT_EXP_AB_V4_REQUIRES_PISTA_B"),
                                  ("gNoB", {FG: True}, "INPUT_EXP_AB_V4_REQUIRES_PISTA_B"),
                                  ("pNoA", dict(V2_FLAGS, **{FP: True}), "INPUT_EXP_AB_V4_PERSIST_REQUIRES_CLASS_POOLING"),
                                  ("gB2Multi", dict(V2_FLAGS, **{FG: True, "expAbV3B2MultiHorizon": True}), "INPUT_EXP_AB_V4_EXCLUDES_B2_MULTI_HORIZON")):
            with self.subTest(name=name):
                r = self.run_native(self.dll, mode, name, flags)
                self.assertNotEqual(r["rc"], 0)
                self.assertIn(code, r["log"])


if __name__ == "__main__":
    unittest.main()
