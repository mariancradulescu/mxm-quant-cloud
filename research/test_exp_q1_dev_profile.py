"""EXP-Q1 Dev profile: workflow allowlist/plan gating + module (arms, flattening for seal, public aggregates, stats).

No network, no GitHub, no decryption, no OOS. The native evaluate subprocess is faked with synthetic files
(SYNTHETIC_NOT_BROKER_DATA); the authentic existing public C3 25-symbol report (if present on this box) is used
read-only to check that the module parses the real report structure (roster, native_summary keys).
"""
from __future__ import annotations

import csv
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import test_mxm_unified_workflows as WF  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

PROFILE = "track_c_dev_exp_q1_attribution"
WF_PATH = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
SUPP = "50680886349,50712703160,50712722422"
AUTH = Path("/workspace/mxm-realdata-eval/track-c-dev-exp-c3/run-50725210267-25sym/mxm-unified-custody-evaluation/arms/arm0_control")
OPP_H = ("opp_key,path,decision_ms,symbol,horizon,direction,family,timeframe,pred_gross_bps,score_lb,executive_action,executive_reason,"
         "executive_edge_lcb_bps,final_reason,reason_trail,position_id,executed_net_bps,shadow_enqueued,shadow_matured,shadow_gross_bps,"
         "shadow_cost_bps,shadow_net_bps,shadow_horizon_bars").split(",")
CYC_H = ("id,symbol,horizon,direction,units,entry_utc,exit_utc,entry_exec,exit_exec,entry_mid,exit_mid,exit_reason,gross_mid_eur,"
         "spread_cost_eur,commission_eur,swap_eur,slippage_eur,net_eur,score_lb,entry_ms,exit_ms,hard21_eligible,economic_eligible").split(",")
T0 = 1_730_000_000_000  # 2024-10-27, inside Dev


def _plan(env_over):
    env = {"IN_PROFILE": PROFILE, "IN_ENGINE": "clean_slate_mhtsr", "IN_WINDOW": "annual_2024_2025", "IN_RUN_IDS": "",
           "IN_OOS_END": "", "IN_STUDY_SCRIPT": "", "IN_SUPP_RUN_IDS": SUPP}
    env.update(env_over)
    return WF._run_embedded_plan(WF_PATH.name, "technical", "plan", env)


def _write_csv(p, header, rows):
    with open(p, "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=header)
        w.writeheader()
        for r in rows:
            w.writerow({k: r.get(k, "") for k in header})


def fake_ledgers(led: Path, arm_idx: int, oos: bool = False):
    led.mkdir(parents=True, exist_ok=True)
    opps, cyc, ex = [], [], []
    for i in range(60):
        ms = T0 + i * 6 * 3_600_000
        sym = Q.NEW_8[i % 8] if i % 3 == 0 else Q.ROSTER_17[i % 17]
        executed = (i % 2 == 0) and not (arm_idx in (2, 3) and sym in Q.NEW_8)
        pid = "P%d" % i if executed else ""
        net_bps = (-3.0 + (i % 5)) if executed else None
        opps.append({"opp_key": "%d|%s|24|1" % (ms, sym), "path": "H1", "decision_ms": ms, "symbol": sym, "position_id": pid,
                     "executed_net_bps": "" if net_bps is None else net_bps, "shadow_matured": "1",
                     "shadow_net_bps": 4.0 + (i % 7) - arm_idx * 0.1})
        if executed:
            ex.append({"position_id": pid, "net_eur": net_bps * 0.1})
            cyc.append({"id": pid, "symbol": sym, "net_eur": net_bps * 0.1, "gross_mid_eur": 0.5, "swap_eur": -0.01,
                        "entry_ms": ms, "exit_ms": (Q.OOS_BOUNDARY_MS + 1) if (oos and i == 0) else ms + 3_600_000})
    _write_csv(led / "exp_q1_opportunities.csv", OPP_H, opps)
    _write_csv(led / "cycles.csv", CYC_H, cyc)
    _write_csv(led / "exp_q1_executed.csv", ["position_id", "opp_key", "net_eur"], ex)
    (led / "equity_daily.csv").write_text("date,equity_eur\n2024-10-27,300\n")
    (led / "terms.normalized.json").write_text("{}\n")
    (led / "exp_q1_manifest.json").write_text(json.dumps({"schema": "mxm.expq1.passive_attribution.v1"}))


class FakeEvaluate:
    def __init__(self, work: Path, roster=Q.ROSTER_25, reconciled=True, oos=False, tamper_off=False):
        self.work, self.roster, self.reconciled, self.oos, self.calls = work, roster, reconciled, oos, []
        self.tamper_off = tamper_off

    def __call__(self, cmd, check=False):
        self.calls.append(cmd)
        out = Path(cmd[cmd.index("--out") + 1])
        idx = len(self.calls) - 1
        led = self.work / "private-ledgers"
        fake_ledgers(led, {0: 0, 1: 1, 2: 1, 3: 2, 4: 3, 5: 4}[idx], self.oos)
        if "--exp-q1-attribution" not in cmd:
            for n in ("exp_q1_opportunities.csv", "exp_q1_executed.csv", "exp_q1_manifest.json"):
                (led / n).unlink()
            if self.tamper_off:
                with open(led / "cycles.csv", "a") as f:
                    f.write("tampered\n")
        (out / "wave2_custody_evaluation.json").write_text(json.dumps({
            "status": "EVALUATED", "economicStatus": "UNDEMONSTRATED",
            "provenance": {"prepare": {"roster": list(self.roster)}}, "expQ1": {"reconciled": self.reconciled}}))
        (out / "native_summary.json").write_text(json.dumps({"activePositionManagement": {"executedOpportunityRotations": 0},
                                                             "maxContinuousDrawdownFraction": 0.1,
                                                             "executiveAuthority": {"decisionDigestSha256": "d" * 64}}))
        return mock.Mock(returncode=0)


class ExpQ1Workflow(unittest.TestCase):
    def test_profile_wired_in_every_gate(self):
        t = WF_PATH.read_text()
        self.assertEqual(t.count(PROFILE), 28)  # +1: opt-in remediation_wave1b_calibrator_ab (Wave 1B A/B DEV-only profile gate), +1: opt-in exp_ab_c1_v5 (EXP-AB+C1 V5), +1: opt-in exp_ed60_forensic (ED60), +2: opt-in exp_dev_warmup_prefix_enabled (description + DEV-only profile gate), +1: opt-in exp_ab_c1_v4 (EXP-AB+C1 V4), +1: opt-in exp_ab_c1_v3 (EXP-AB+C1 V3), +1: opt-in exp_q1_next_dev_arms, +1: opt-in remediation_r1_pair (PR #1283), +1: opt-in exp_s1_passive_attribution (EXP-S1), +1: opt-in exp_ab_2x2 (EXP-AB), +1: opt-in exp_ab_c1_combined (EXP-AB+C1), all restricted to this profile
        self.assertIn("- track_c_dev_exp_q1_attribution\n", t)
        self.assertIn('"-m", "research.track_c_dev_exp_q1_attribution"', t)
        self.assertIn("research/track_c_dev_exp_q1_attribution.py research/expq1_reconcile.py", t)

    def test_plan_accepts_only_preregistered_dev_universe(self):
        proc, out = _plan({})
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["executionMode"], "CUSTODY_EVAL")
        self.assertEqual(plan["supplementalDevCollectionRunIds"], SUPP.split(","))
        self.assertIs(plan["economicQualification"], False)
        for over, code in (({"IN_SUPP_RUN_IDS": ""}, "MXM_RESEARCH_EXP_Q1_UNIVERSE_NOT_PREREGISTERED"),
                           ({"IN_SUPP_RUN_IDS": "50680886349"}, "MXM_RESEARCH_EXP_Q1_UNIVERSE_NOT_PREREGISTERED"),
                           ({"IN_WINDOW": "oos_2025_10_onward"}, ""),
                           ({"IN_OOS_END": "2026-01-01T00:00:00Z"}, "MXM_RESEARCH_EXP_Q1_DEV_ONLY_VIOLATION"),
                           ({"IN_RUN_IDS": "123"}, "MXM_RESEARCH_EXP_Q1_DEV_ONLY_VIOLATION"),
                           ({"IN_STUDY_SCRIPT": "research/x.py"}, "")):
            with self.subTest(over=over):
                proc, _ = _plan(over)
                self.assertNotEqual(proc.returncode, 0)
                if code:
                    self.assertIn(code, proc.stderr)


class ExpQ1Module(unittest.TestCase):
    def test_dev_only_and_stats_helpers(self):
        with self.assertRaises(SystemExit):
            Q.assert_dev_window("oos_2025_10_onward")
        pairs = [(T0 + i * 3_600_000, float(i % 5)) for i in range(200)]
        self.assertEqual(Q.block_bootstrap(pairs, Q._mean), Q.block_bootstrap(pairs, Q._mean))
        self.assertEqual(len(Q.block_bootstrap(pairs, Q._mean)), Q.N_BOOT)
        self.assertEqual(Q.bh([0.01, 0.04, None]), [0.03, 0.06, None])

    def test_end_to_end_flatten_seal_ready_public_aggregates_only(self):
        with tempfile.TemporaryDirectory() as td:
            work, out = Path(td) / "work", Path(td) / "out"
            work.mkdir()
            fake = FakeEvaluate(work)
            with mock.patch.object(Q.subprocess, "run", fake):
                rep = Q.run_native_arms(work, out)
            self.assertEqual(len(fake.calls), 6)
            self.assertEqual([("--exp-q1-attribution" in c) for c in fake.calls], [True, True, False, True, True, True])
            self.assertTrue(rep["recorderPassivityOnDev"]["identical"])
            self.assertNotIn("--reuse-bars", fake.calls[0])
            self.assertTrue(all("--reuse-bars" in c for c in fake.calls[1:]))
            cp = fake.calls[4]
            self.assertEqual(cp[cp.index("--exp-q1-informational-symbols") + 1:cp.index("--exp-q1-informational-symbols") + 9], list(Q.NEW_8))
            self.assertIn("--exp-q1-residual-horizon-ablation", fake.calls[5])
            self.assertEqual(rep["verdict_epistemic"], "UNDEMONSTRATED")
            self.assertFalse(rep["authority"]["python_portfolio_simulator_used"])
            self.assertEqual(rep["idDecomposition"]["C_vs_Cp"]["added"], 0)
            self.assertGreater(rep["idDecomposition"]["C_vs_Cp"]["removed"], 0)
            self.assertIsNotNone(rep["arms"]["C_control_25"]["S_E_ci95"][0])
            led = work / "private-ledgers"
            self.assertEqual(len(list(led.iterdir())), 5 * len(Q.PER_TRADE_FILES) + len(Q.BASE_PRIVATE_FILES))
            self.assertEqual(json.loads((work / "eval-out.json").read_text())["out"], str(out.resolve()))
            public = [p for p in out.rglob("*") if p.is_file()]
            self.assertFalse([p for p in public if p.name.split("__")[-1] in Q.PER_TRADE_FILES])
            self.assertNotIn("opp_key", (out / "exp_q1_report.json").read_text().replace('"opp_key"', ""))
            # workflow seal step seals EVERY arm's per-trade file; plaintext removed; never unsealed here
            key = T.test_key()
            with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": key.decode(), "GITHUB_RUN_ID": "4242424242"}):
                self.assertEqual(ev.main(["seal", "--work", str(work)]), 0)
            self.assertFalse(led.exists())
            sealed = sorted(p.name for p in (out / "sealed").glob("*.sealed"))
            self.assertEqual(len(sealed), 5 * len(Q.PER_TRADE_FILES) + len(Q.BASE_PRIVATE_FILES))
            self.assertIn("Cp_info_new8__exp_q1_opportunities.csv.sealed", sealed)

    def test_fail_closed_universe_reconcile_oos(self):
        for kw, code in (({"roster": Q.ROSTER_17}, "MXM_EXP_Q1_UNIVERSE_NOT_PREREGISTERED"),
                         ({"reconciled": False}, "MXM_EXP_Q1_REGISTRY_NOT_RECONCILED"),
                         ({"oos": True}, "MXM_EXP_Q1_OOS_ROW_SEEN"),
                         ({"tamper_off": True}, "MXM_EXP_Q1_PASSIVITY_VIOLATION_ON_DEV")):
            with self.subTest(kw=kw), tempfile.TemporaryDirectory() as td:
                work = Path(td) / "work"
                work.mkdir()
                with mock.patch.object(Q.subprocess, "run", FakeEvaluate(work, **kw)), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(work, Path(td) / "out")
                self.assertIn(code, str(cm.exception))

    @unittest.skipUnless((AUTH / "wave2_custody_evaluation.json").is_file(), "authentic public C3 report not on this box")
    def test_parses_authentic_public_c3_25sym_report_structure(self):
        rep = json.loads((AUTH / "wave2_custody_evaluation.json").read_text())
        ns = json.loads((AUTH / "native_summary.json").read_text())
        self.assertEqual(tuple(sorted(Q._find(rep, "roster"))), Q.ROSTER_25)
        self.assertIsNotNone(Q._find(ns, "executedOpportunityRotations"))
        self.assertIsNotNone(Q._find(ns, "maxContinuousDrawdownFraction"))


if __name__ == "__main__":
    unittest.main()
