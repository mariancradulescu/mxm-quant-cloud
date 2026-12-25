"""EXP-AB 2x2 (Track A asymmetric exit x Track B B1/B2 engine): workflow opt-in, orchestrator arms, fail-closed guards and
preregistered gate evaluation.

SYNTHETIC only (fake native evaluator). No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch.
Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_2x2_workflow -v
"""
from __future__ import annotations

import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_q1_oos_guard_next_dev as ND  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402

FACT_IDS = ("N1_control", "N1_pistaA", "B_legacyExit", "B_pistaA")
AB_IDS = FACT_IDS + ("U25_B_pistaA",)
MONTHS = ("2024-11", "2024-12", "2025-01", "2025-02", "2025-03", "2025-04", "2025-05", "2025-06", "2025-07", "2025-08",
          "2025-09", "2025-10")


def _telemetry(pa: bool, pb: bool, giveback: float, window_end=Q.OOS_BOUNDARY_MS, params=None, dead_tradable=1, b_params=None):
    t = {"schema": "mxm.expab.2x2.v1", "passiveTelemetry": True, "pistaA": pa, "pistaB": pb, "decisionChanging": pa or pb,
         "scope": "DEV_WAVE2EVAL_ONLY", "replayCloudParityClaimed": False,
         "riskLimitsChanged": False, "softDemotedRelaxed": False, "xixaBreakerRelaxed": False, "protectionMismatches": [],
         "economicVerdict": "UNDEMONSTRATED", "windowEndUtcMs": window_end,
         "pistaAParameters": params or {"breakEvenTriggerD0Multiple": 1.0, "chandelierD0Multiple": 1.0, "timeStopHorizonFraction": 0.5,
                                        "timeStopMinProgressD0Multiple": 0.5, "partialReduceFraction": 0.5,
                                        "stopAppliedFrom": "NEXT_BAR_T_PLUS_1"},
         "pistaACounters": {"evaluations": 10 if pa else 0},
         "givebackExecutedPositions": {"positions": 5, "meanGivebackBps": giveback},
         "dynamicMonetaryRoles": {"schema": "mxm.expab.dynamic-monetary-role.v1"}}
    if pb:
        t["pistaBParameters"] = b_params or dict(json.loads(json.dumps(Q.EXP_AB_PISTA_B_PREREGISTERED)), preregisteredLiteralsVerified=True,
                                                 universe="ALL_SYMBOLS_IN_THE_RUN_ROSTER; NO HARDCODED SYMBOL LIST")
        t["pistaBCounters"] = {"byMonth": [{"month": m, "b1Emitted": 1, "b2Emitted": 1, "tradablePassed": dead_tradable,
                                            "informationalOnlyDropped": 0} for m in MONTHS]}
    return t


ECON = {  # arm -> (gross, net, dd, monthly net sign pattern, hard21 weeks, median, giveback)
    "N1_control": (5.3483, 0.9609, 0.07598, [1, -1, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1], 1, 0, 253.7),
    "N1_pistaA": (5.40, 3.0, 0.07, [1] * 8 + [-1] * 4, 1, 0, 120.0),
    "B_legacyExit": (40.0, 12.0, 0.12, [1] * 10 + [-1] * 2, 3, 5, 200.0),
    "B_pistaA": (42.0, 15.0, 0.11, [1] * 11 + [-1], 4, 6, 90.0),
    "U25_B_pistaA": (50.0, 18.0, 0.12, [1] * 11 + [-1], 4, 7, 95.0),
}


class ABFake(ND.NextDevFake):
    def __init__(self, work, leak_a_into_control=False, window_offset_ms=0, tuned=False, control_net=None, protection=False,
                 foreign_leak=False, diverge_control=False, tuned_b=False, scope=None, risk_changed=False):
        super().__init__(work)
        self.tuned_b, self.scope, self.risk_changed = tuned_b, scope, risk_changed
        self.leak, self.window_offset_ms, self.tuned = leak_a_into_control, window_offset_ms, tuned
        self.control_net, self.protection, self.foreign_leak, self.diverge_control = control_net, protection, foreign_leak, diverge_control

    def __call__(self, cmd, check=False):
        r = super().__call__(cmd, check)
        out = Path(cmd[cmd.index("--out") + 1])
        aid = out.name
        if aid in AB_IDS:
            pa, pb = "--exp-ab-pista-a" in cmd, "--exp-ab-pista-b" in cmd
            gross, net, dd, signs, h21, med, gb = ECON[aid]
            if aid == "N1_control" and self.control_net is not None:
                net = self.control_net
            ns = json.loads((out / "native_summary.json").read_text())
            if "--exp-ab-passive-telemetry" in cmd:
                params = dict(_telemetry(False, False, 0)["pistaAParameters"], chandelierD0Multiple=1.5) if self.tuned else None
                t = _telemetry(pa or (self.leak and aid == "N1_control"), pb, gb, Q.OOS_BOUNDARY_MS + self.window_offset_ms, params)
                if self.protection and aid == "B_pistaA":
                    t["xixaBreakerRelaxed"] = True
                if self.risk_changed and aid == "N1_control":
                    t["riskLimitsChanged"] = True
                if self.tuned_b and aid == "B_legacyExit":
                    t["pistaBParameters"]["b2"]["compressionRatio"] = 0.85
                if self.scope is not None and aid == "N1_pistaA":
                    t["scope"] = self.scope
                ns["expAb"] = t
            if self.foreign_leak and aid == "N1_pistaA":
                ns["expS1"] = {}
            if self.diverge_control and aid == "N1_control":
                ns["decisionDigestSha256"] = "e" * 64
            (out / "native_summary.json").write_text(json.dumps(ns))
            ev_json = json.loads((out / "wave2_custody_evaluation.json").read_text())
            costs = round(gross - net, 6)
            ev_json["pnl"] = {"grossMidEur": str(gross), "spreadCostEur": str(costs), "commissionEur": "0", "slippageEur": "0",
                              "swapEur": "0", "netEur": str(net)}
            ev_json["monthly"] = {m: {"cycles": 3, "netEur": str(0.5 * s)} for m, s in zip(MONTHS, signs)}
            ev_json["drawdown"] = {"maxContinuousDrawdownFraction": dd, "dualCertification": {"ddCertifiedBelow30Pct": True}}
            ev_json["consistency"] = {"positiveMonths": sum(1 for s in signs if s > 0), "inactiveMonths": 0 if aid != "N1_control" else 5}
            ev_json["hard21"] = {"eligibleWeeks": 47, "weeksWithAtLeast21ClosedCycles": h21, "medianClosedCyclesPerEligibleWeek": med}
            ev_json["floorGuard"] = {"events": 0}
            ev_json["window"] = {"meets12MonthEffectiveHorizon": False}
            (out / "wave2_custody_evaluation.json").write_text(json.dumps(ev_json))
        return r


class ABArms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = ABFake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake, Path(td)

    def test_default_off_unchanged(self):
        rep, fake, _ = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("expAb2x2", rep)
        self.assertFalse(any(f in c for c in fake.calls for f in ("--exp-ab-passive-telemetry", "--exp-ab-pista-a", "--exp-ab-pista-b")))

    def test_opt_in_adds_pure_2x2_on_roster17_plus_separate_universe_arm(self):
        rep, fake, td = self.run_arms(exp_ab_2x2=True)
        self.assertEqual(len(fake.calls), 11)
        calls = {Path(c[c.index("--out") + 1]).name: c for c in fake.calls[6:]}
        self.assertEqual(sorted(calls), sorted(AB_IDS))
        flags = {aid: ("--exp-ab-pista-a" in c, "--exp-ab-pista-b" in c, "--exp-q1-roster-17" in c) for aid, c in calls.items()}
        # IA-1287-m5: PURE 2x2 - every factorial arm on the SAME roster 17; the universe 25 only in the separate arm
        self.assertEqual(flags, {"N1_control": (False, False, True), "N1_pistaA": (True, False, True),
                                 "B_legacyExit": (False, True, True), "B_pistaA": (True, True, True),
                                 "U25_B_pistaA": (True, True, False)})
        for c in calls.values():
            self.assertIn("--exp-ab-passive-telemetry", c)
            self.assertIn("--exp-q1-attribution", c)
            for f in ("--remediation-r1-cycle-feed", "--remediation-d2-rejected-feed", "--exp-s1-passive-attribution", "--exp-q1-informational-symbols"):
                self.assertNotIn(f, c)
        ab = rep["expAb2x2"]
        self.assertEqual(ab["oos_rows_seen"], 0)
        self.assertEqual(ab["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(ab["replayCloudParityClaimed"], False)
        self.assertEqual(ab["factorial"]["design"], "PURE_2x2_SAME_ROSTER_17_ALL_ARMS")
        self.assertEqual(ab["factorial"]["arms"], list(FACT_IDS))
        self.assertIs(ab["protections"]["ownerSpecChanged"], False)
        ua = ab["universeAttribution"]
        self.assertEqual((ua["arm"], ua["comparedOnlyWith"], ua["partOfFactorial"]), ("U25_B_pistaA", "B_pistaA", False))
        self.assertAlmostEqual(ua["deltaVsRoster17"]["netEur_NET"], 3.0, places=6)
        self.assertIn("netAboveSameDesignRoster17", ua["gates"]["G2_economic"])
        self.assertNotIn("G4_pistaA", ua["gates"])
        self.assertNotIn("U25_B_pistaA", ab["gates"])
        self.assertEqual(ab["window"], "annual_2024_2025")
        self.assertEqual(ab["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertTrue(ab["control"]["reproducesReferenceNet"])
        self.assertTrue(ab["control"]["reproducesReferenceDd"])
        g = ab["gates"]
        self.assertEqual(sorted(g), ["B_legacyExit", "B_pistaA", "N1_pistaA"])
        for aid in g:
            self.assertEqual(g[aid]["economicVerdict"], "UNDEMONSTRATED")
        # N1_pistaA: giveback down and NET up, but < 10 EUR and 8/12 positive months -> fails G2/G3
        self.assertTrue(g["N1_pistaA"]["G4_pistaA"]["givebackBelowPaired"])
        self.assertFalse(g["N1_pistaA"]["G2_economic"]["netAtLeast10Eur"])
        self.assertFalse(g["N1_pistaA"]["allPreregisteredGatesPassed"])
        # B_legacyExit: HARD21 weeks 3 > 1, median 5 > 0, but per-leg CI from fake ledgers is not > 0 -> fails
        self.assertTrue(g["B_legacyExit"]["G5_pistaB"]["grossAboveCosts"])
        self.assertTrue(g["B_legacyExit"]["G5_pistaB"]["candidatesInEveryDeadMonth"])
        self.assertTrue(g["B_legacyExit"]["G3_recurrence"]["hard21WeeksAbove1of47"])
        self.assertFalse(g["B_legacyExit"]["G3_recurrence"]["hard21CompleteAllEligibleWeeks"])
        self.assertIn("perLegNetCi95LowerAbove0", g["B_pistaA"]["G5_pistaB"])
        self.assertEqual(g["B_pistaA"]["G4_pistaA"]["pairedLegacyArm"], "B_legacyExit")
        pub = [p.name for p in (td / "out").rglob("*") if p.name.split("__")[-1] in Q.PER_TRADE_FILES]
        self.assertEqual(pub, [])
        led = sorted(p.name for p in (td / "work" / "private-ledgers").iterdir())
        for aid in AB_IDS:
            self.assertTrue(any(n.startswith(aid + "__") for n in led), aid)

    def test_control_not_reproduced_blocks_every_candidate(self):
        rep, _, _ = self.run_arms(fake_kw={"control_net": 0.5}, exp_ab_2x2=True)
        ab = rep["expAb2x2"]
        self.assertFalse(ab["control"]["reproducesReferenceNet"])
        for aid, g in ab["gates"].items():
            self.assertFalse(g["G1_controlReproducesN1"])
            self.assertFalse(g["allPreregisteredGatesPassed"], aid)

    def test_flag_leak_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"leak_a_into_control": True}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_FLAG_NOT_ISOLATED:N1_control", str(cm.exception))

    def test_foreign_flag_leak_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"foreign_leak": True}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_FOREIGN_FLAG_LEAK:N1_pistaA", str(cm.exception))

    def test_post_hoc_parameter_change_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"tuned": True}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_PARAMETERS_NOT_PREREGISTERED", str(cm.exception))

    def test_protection_change_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"protection": True}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_PROTECTION_CHANGED:B_pistaA", str(cm.exception))
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"risk_changed": True}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_PROTECTION_CHANGED:N1_control", str(cm.exception))

    def test_owner_spec_blob_checked_by_reading(self):
        # the real docs/OWNER_SPEC.md matches the preregistered blob; any other content (or a missing file) is a change
        self.assertFalse(Q._ab_owner_spec_changed())
        td = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, td, True)
        alt = td / "OWNER_SPEC.md"
        alt.write_bytes((ROOT / "docs" / "OWNER_SPEC.md").read_bytes() + b"\n")
        self.assertTrue(Q._ab_owner_spec_changed(alt))
        self.assertTrue(Q._ab_owner_spec_changed(td / "missing.md"))
        with mock.patch.object(Q, "EXP_AB_OWNER_SPEC_BLOB", "0" * 40):
            with self.assertRaises(SystemExit) as cm:
                self.run_arms(exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_PROTECTION_CHANGED", str(cm.exception))

    def test_pista_b_parameter_change_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"tuned_b": True}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_PARAMETERS_NOT_PREREGISTERED:B_legacyExit", str(cm.exception))
        t = _telemetry(False, True, 0.0)
        self.assertTrue(Q._ab_pista_b_params_ok(t, True))
        for path, val in ((("b1", "leaderMinZ"), 0.9), (("b2", "equityConfirm"), "US30"), (("b2", "energyConfirm"), ["SpotBrent"]),
                          (("b2", "confirmMaxStalenessMs"), 1), (("stop", "max"), 0.03)):
            with self.subTest(path=path):
                bad = json.loads(json.dumps(t))
                bad["pistaBParameters"][path[0]][path[1]] = val
                self.assertFalse(Q._ab_pista_b_params_ok(bad, True))
        unverified = json.loads(json.dumps(t))
        unverified["pistaBParameters"]["preregisteredLiteralsVerified"] = False
        self.assertFalse(Q._ab_pista_b_params_ok(unverified, True))
        self.assertFalse(Q._ab_pista_b_params_ok(t, False))  # B parameters in a non-B arm = leak

    def test_scope_must_be_dev_wave2eval_only(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"scope": "CORE_REPLAY_CLOUD"}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:N1_pistaA", str(cm.exception))

    def test_oos_guard_window_end_at_boundary_ok_plus_one_ms_fails_closed(self):
        rep, _, _ = self.run_arms(exp_ab_2x2=True)
        self.assertEqual(rep["expAb2x2"]["oos_rows_seen"], 0)
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"window_offset_ms": 1}, exp_ab_2x2=True)
        self.assertIn("MXM_EXP_AB_WINDOW_AFTER_DEV_END", str(cm.exception))

    def test_oos_rows_in_ledgers_fail_closed(self):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = ABFake(work)
        fake.oos = True
        with mock.patch.object(Q.subprocess, "run", fake):
            with self.assertRaises(SystemExit) as cm:
                Q.run_native_arms(work, Path(td) / "out", exp_ab_2x2=True)
        self.assertIn("MXM_EXP_Q1_OOS_ROW_SEEN", str(cm.exception))

    def test_dev_window_only(self):
        with self.assertRaises(SystemExit):
            self.run_arms(exp_ab_2x2=True, window="annual_2025_2026")

    def test_with_next_dev_control_decision_neutral_vs_n1(self):
        rep, fake, _ = self.run_arms(exp_ab_2x2=True, next_dev_arms=True)
        self.assertEqual(len(fake.calls), 15)
        self.assertTrue(rep["expAb2x2"]["control"]["decisionNeutralVsN1"])
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"diverge_control": True}, exp_ab_2x2=True, next_dev_arms=True)
        self.assertIn("MXM_EXP_AB_CONTROL_NOT_DECISION_NEUTRAL", str(cm.exception))


class ABGateMath(unittest.TestCase):
    def _inputs(self):
        econ, tel, ci, monthly = {}, {}, {}, {}
        for aid, (gross, net, dd, signs, h21, med, gb) in ECON.items():
            econ[aid] = {"grossMidEur_BRUT": gross, "netEur_NET": net, "costsSpreadCommissionSlippageEur": gross - net,
                         "maxContinuousDrawdownFraction": dd, "ddCertifiedBelow30Pct": True, "floorGuardEvents": 0,
                         "inactiveMonths": 0, "hard21WeeksWithAtLeast21": h21, "hard21EligibleWeeks": 47,
                         "hard21MedianClosedCyclesPerEligibleWeek": med}
            arm = next(a for a in Q.EXP_AB_ARMS if a["arm_id"] == aid)
            tel[aid] = _telemetry(bool(arm.get("aba")), bool(arm.get("abb")), gb)
            ci[aid] = {"ci95BlockBootstrap48h": [0.01, 0.5], "ciValid": True, "blocks48h": 150, "minBlocksRequired": 20}
            monthly[aid] = {m: 0.5 * s for m, s in zip(MONTHS, signs)}
        return econ, tel, ci, monthly

    def test_all_gates_pass_only_when_every_preregistered_condition_holds(self):
        econ, tel, ci, monthly = self._inputs()
        g = Q.exp_ab_gates(econ, tel, ci, monthly, True)
        self.assertTrue(g["B_pistaA"]["allPreregisteredGatesPassed"], json.dumps(g["B_pistaA"], indent=1))
        self.assertTrue(g["B_legacyExit"]["allPreregisteredGatesPassed"])
        self.assertFalse(g["N1_pistaA"]["allPreregisteredGatesPassed"])
        for aid in g:
            self.assertEqual(g[aid]["economicVerdict"], "UNDEMONSTRATED")

    def test_each_gate_is_binding(self):
        cases = (
            ("dd", lambda e, t, c, m: e["B_pistaA"].__setitem__("maxContinuousDrawdownFraction", 0.30)),
            ("net10", lambda e, t, c, m: e["B_pistaA"].__setitem__("netEur_NET", 9.99)),
            ("months", lambda e, t, c, m: m["B_pistaA"].update({k: -0.5 for k in list(m["B_pistaA"])[:4]})),
            ("inactive", lambda e, t, c, m: e["B_pistaA"].__setitem__("inactiveMonths", 1)),
            ("hard21", lambda e, t, c, m: e["B_pistaA"].__setitem__("hard21WeeksWithAtLeast21", 1)),
            ("median", lambda e, t, c, m: e["B_pistaA"].__setitem__("hard21MedianClosedCyclesPerEligibleWeek", 0)),
            ("giveback", lambda e, t, c, m: t["B_pistaA"]["givebackExecutedPositions"].__setitem__("meanGivebackBps", 250.0)),
            ("grossBelowPaired", lambda e, t, c, m: e["B_pistaA"].__setitem__("grossMidEur_BRUT", 39.0)),
            ("ci", lambda e, t, c, m: c["B_pistaA"].__setitem__("ci95BlockBootstrap48h", [-0.1, 0.5])),
            ("deadMonth", lambda e, t, c, m: t["B_pistaA"]["pistaBCounters"]["byMonth"][4].__setitem__("tradablePassed", 0)),
            ("floorGuard", lambda e, t, c, m: e["B_pistaA"].__setitem__("floorGuardEvents", 1)),
        )
        for name, mut in cases:
            with self.subTest(gate=name):
                econ, tel, ci, monthly = self._inputs()
                mut(econ, tel, ci, monthly)
                self.assertFalse(Q.exp_ab_gates(econ, tel, ci, monthly, True)["B_pistaA"]["allPreregisteredGatesPassed"], name)
        econ, tel, ci, monthly = self._inputs()
        self.assertFalse(Q.exp_ab_gates(econ, tel, ci, monthly, False)["B_pistaA"]["allPreregisteredGatesPassed"])

    def test_g5_ci_invalid_below_min_blocks_fails_closed(self):
        # IA-1287-m3: 1 block -> CI [mean, mean] would trivially pass; 19 blocks still below the minimum; 20 valid
        H48 = Q.BLOCK_MS
        b0 = (1_700_000_000_000 // H48) * H48
        one = [(b0 + i * 3_600_000, 0.5 + 0.01 * i) for i in range(10)]
        r1 = Q._ab_cycle_net_ci_pairs(one)
        self.assertEqual(r1["blocks48h"], 1)
        self.assertFalse(r1["ciValid"])
        self.assertEqual(r1["ci95BlockBootstrap48h"], [None, None])
        r19 = Q._ab_cycle_net_ci_pairs([(b0 + i * H48, 0.5 + 0.01 * i) for i in range(19)])
        self.assertEqual((r19["blocks48h"], r19["ciValid"], r19["ci95BlockBootstrap48h"]), (19, False, [None, None]))
        r20 = Q._ab_cycle_net_ci_pairs([(b0 + i * H48, 0.5 + 0.01 * i) for i in range(20)])
        self.assertTrue(r20["ciValid"])
        self.assertGreater(r20["ci95BlockBootstrap48h"][0], 0)
        self.assertEqual(Q.EXP_AB_MIN_BOOTSTRAP_BLOCKS, 20)
        # gate: positive mean but invalid CI never passes G5, even if a lower bound were present
        econ, tel, ci, monthly = self._inputs()
        ci["B_pistaA"] = dict(r1)
        g = Q.exp_ab_gates(econ, tel, ci, monthly, True)["B_pistaA"]
        self.assertFalse(g["G5_pistaB"]["perLegNetCi95LowerAbove0"])
        self.assertFalse(g["allPreregisteredGatesPassed"])
        ci["B_pistaA"] = {"ci95BlockBootstrap48h": [0.4, 0.6], "ciValid": False, "blocks48h": 1, "minBlocksRequired": 20}
        self.assertFalse(Q.exp_ab_gates(econ, tel, ci, monthly, True)["B_pistaA"]["G5_pistaB"]["perLegNetCi95LowerAbove0"])
        ci["B_pistaA"] = dict(r20)
        self.assertTrue(Q.exp_ab_gates(econ, tel, ci, monthly, True)["B_pistaA"]["G5_pistaB"]["perLegNetCi95LowerAbove0"])

    def test_universe_attribution_separate_from_factorial(self):
        econ, tel, ci, monthly = self._inputs()
        ua = Q.exp_ab_universe_attribution(econ, tel, ci, monthly, True)
        self.assertFalse(ua["partOfFactorial"])
        self.assertTrue(ua["gates"]["G2_economic"]["netAboveSameDesignRoster17"])
        econ["U25_B_pistaA"]["netEur_NET"] = 14.0
        self.assertFalse(Q.exp_ab_universe_attribution(econ, tel, ci, monthly, True)["gates"]["G2_economic"]["netAboveSameDesignRoster17"])
        self.assertEqual(sorted(Q.exp_ab_gates(econ, tel, ci, monthly, True)), ["B_legacyExit", "B_pistaA", "N1_pistaA"])


class ABWorkflow(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_default_plan_byte_identical(self):
        p0, o0 = self.plan({})
        p1, o1 = self.plan({"IN_EXP_AB_2X2": "false"})
        p2, o2 = self.plan({"IN_EXP_AB_2X2": ""})
        for p in (p0, p1, p2):
            self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(o0.split("plan=", 1)[1], o1.split("plan=", 1)[1])
        self.assertEqual(o0.split("plan=", 1)[1], o2.split("plan=", 1)[1])
        self.assertNotIn("expAb2x2", json.loads(o0.split("plan=", 1)[1].strip()))

    def test_opt_in_sets_plan_flag(self):
        p, o = self.plan({"IN_EXP_AB_2X2": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(o.split("plan=", 1)[1].strip())["expAb2x2"], True)

    def test_opt_in_rejected_outside_q1_dev_and_invalid(self):
        for over, code in (({"IN_EXP_AB_2X2": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_EXP_AB_2X2_DEV_ONLY"),
                           ({"IN_EXP_AB_2X2": "true", "IN_WINDOW": "annual_2025_2026"}, "MXM_RESEARCH_EXP_AB_2X2_DEV_ONLY"),
                           ({"IN_EXP_AB_2X2": "true", "IN_WINDOW": "oos_2025_10_onward"}, ""),
                           ({"IN_EXP_AB_2X2": "yes"}, "MXM_RESEARCH_EXP_AB_2X2_INVALID")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                if code:
                    self.assertIn(code, p.stderr + p.stdout)

    def test_workflow_wiring_and_protection_unchanged(self):
        t = DP.WF_PATH.read_text()
        self.assertIn("      exp_ab_2x2:\n", t)
        self.assertIn("        default: false\n", t)
        self.assertIn('+ (["--exp-ab-2x2"] if plan.get("expAb2x2") is True else [])', t)
        self.assertIn("environment: mxm-r3-custody-v1", t)
        self.assertIn("github.actor == 'mariancradulescu' && github.actor_id == '322088485'", t)
        self.assertNotIn("FeedMidToMidShadowIntoEdgeCalibrator = true", t)


class CustodyEvalCli(unittest.TestCase):
    def test_flags_default_false_and_config_keys(self):
        src = Path(ev.__file__).read_text()
        for key, arg in (("expAbPassiveTelemetry", "--exp-ab-passive-telemetry"), ("expAbPistaAAsymmetricExit", "--exp-ab-pista-a"),
                         ("expAbPistaBSignalEngine", "--exp-ab-pista-b")):
            self.assertIn('cfg_payload["%s"] = True' % key, src)
            self.assertIn('e.add_argument("%s", action="store_true", default=False,' % arg, src)
        flags = (ROOT / "research" / "wave2eval" / "ExpAbFlags.cs").read_text()
        for key in ("expAbPassiveTelemetry", "expAbPistaAAsymmetricExit", "expAbPistaBSignalEngine"):
            self.assertIn('"%s"' % key, flags)


if __name__ == "__main__":
    unittest.main()
