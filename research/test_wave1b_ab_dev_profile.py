"""Wave 1B RC-1 preregistered A/B Dev profile (scope DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false): workflow opt-in
remediation_wave1b_calibrator_ab default OFF (requires exp_universe_supplement_dev, exclusive with exp_ab_2x2 / exp_ab_c1_combined /
exp_ab_c1_v3 / exp_ab_c1_v4 / exp_ed60_forensic / exp_ab_c1_v5 / warm-up prefix), orchestrator arms (= control arm dict + w1b only),
CLI / cfg wiring, fail-closed reading guards on real native telemetry, paired primary statistic + Holm m=2.

SYNTHETIC only. No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_wave1b_ab_dev_profile -v
"""
from __future__ import annotations

import csv
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, DAYS  # noqa: E402

WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
KEY = "remediationWave1bCalibratorConvergence"
UX_FLAGS = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
            "expAbC1V1V2PassiveTelemetry": True, "expAbPistaATimeStopMode": "AdverseOnly"}
SUPP_UX = "50680886349,50712703160,50712722422,51848628701,51803493962"
UX_ON = {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true", "IN_EXP_AB_C1_V1V2": "true", "IN_SUPP_RUN_IDS": SUPP_UX}
ON = dict(UX_ON, IN_REMEDIATION_WAVE1B_AB="true")


class W1BWorkflow(unittest.TestCase):
    def test_input_default_false_and_position(self):
        block = WF.read_text().split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        m = re.search(r"\n      remediation_wave1b_calibrator_ab:\n(?:        .*\n)*", "\n" + block + "\n")
        self.assertIsNotNone(m)
        self.assertIn("        type: boolean\n", m.group(0))
        self.assertIn("        default: false\n", m.group(0))
        names = re.findall(r"(?m)^      ([a-z0-9_]+):\s*$", block)
        self.assertLessEqual(len(names), 25)  # GitHub workflow_dispatch input limit
        i = names.index("remediation_wave1b_calibrator_ab")
        self.assertEqual(names[i - 1:i + 2], ["exp_ab_c1_v5", "remediation_wave1b_calibrator_ab", "exp_universe_supplement_dev"])

    def test_default_plan_byte_identical(self):
        for base in ({}, UX_ON, dict(UX_ON, IN_EXP_AB_C1_V5="true")):
            outs = []
            for over in ({}, {"IN_REMEDIATION_WAVE1B_AB": "false"}, {"IN_REMEDIATION_WAVE1B_AB": ""}):
                p, o = DP._plan(dict(base, **over))
                self.assertEqual(p.returncode, 0, p.stderr)
                outs.append(o.split("plan=", 1)[1])
            self.assertEqual(outs[0], outs[1])
            self.assertEqual(outs[0], outs[2])
            self.assertNotIn("remediationWave1bAb", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = DP._plan(ON)
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["remediationWave1bAb"], True)
        self.assertIs(plan["expUniverseSupplementDev"], True)
        for k in ("expAbC1V5", "expAbC1V4", "expAbC1V3", "expAb2x2", "expAbC1Combined", "expEd60Forensic"):
            self.assertNotIn(k, plan)
        cases = [(dict(ON, IN_WINDOW="annual_2025_2026"), None),
                 ({"IN_REMEDIATION_WAVE1B_AB": "true"}, "MXM_RESEARCH_REMEDIATION_WAVE1B_AB_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV"),
                 ({"IN_REMEDIATION_WAVE1B_AB": "true", "IN_EXP_AB_C1_V1V2": "true"}, "MXM_RESEARCH_REMEDIATION_WAVE1B_AB_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV"),
                 (dict(UX_ON, IN_REMEDIATION_WAVE1B_AB="yes"), "MXM_RESEARCH_REMEDIATION_WAVE1B_AB_INVALID"),
                 (dict(ON, IN_EXP_AB_C1_V5="true"), "MXM_RESEARCH_REMEDIATION_WAVE1B_AB_EXCLUDES_PRIOR_EXP_AB_ED60_AND_V5_OPT_INS"),
                 (dict(ON, IN_EXP_DEV_WARMUP_PREFIX_ENABLED="true", IN_WARMUP_PREFIX_DEV_RUN_IDS="123"),
                  "MXM_RESEARCH_REMEDIATION_WAVE1B_AB_EXCLUDES_WARMUP_PREFIX")]
        for env in ("IN_EXP_AB_2X2", "IN_EXP_AB_C1_COMBINED", "IN_EXP_AB_C1_V3", "IN_EXP_AB_C1_V4", "IN_EXP_ED60_FORENSIC"):
            cases.append((dict(ON, **{env: "true"}), None))  # rejected by Wave 1B or an earlier exclusivity check
        for over, code in cases:
            with self.subTest(over=over):
                p, o = DP._plan(over)
                self.assertNotEqual(p.returncode, 0)
                if code:
                    self.assertIn(code, p.stderr + p.stdout + o)

    def test_prior_opt_ins_unchanged_by_false(self):
        for over in ({"IN_EXP_AB_C1_V4": "true"}, {"IN_EXP_AB_C1_V3": "true"}, UX_ON, dict(UX_ON, IN_EXP_AB_C1_V5="true"),
                     {"IN_EXP_ED60_FORENSIC": "true"}, {"IN_EXP_AB_2X2": "true"}, {"IN_EXP_AB_C1_COMBINED": "true"}, {"IN_EXP_AB_C1_V1V2": "true"}):
            with self.subTest(over=over):
                a, oa = DP._plan(over)
                b, ob = DP._plan(dict(over, IN_REMEDIATION_WAVE1B_AB="false"))
                self.assertEqual((a.returncode, oa), (b.returncode, ob))
                self.assertNotIn("MXM_RESEARCH_REMEDIATION_WAVE1B_AB", a.stderr + a.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("          IN_REMEDIATION_WAVE1B_AB: $" "{{ inputs.remediation_wave1b_calibrator_ab }}\n", t)
        self.assertIn('+ (["--remediation-wave1b-ab"] if plan.get("remediationWave1bAb") is True else [])', t)
        self.assertIn("if w1b_ab and (exp_ab or exp_ab_c1 or exp_ab_v3 or exp_ab_v4 or exp_ed60 or exp_ab_v5):", t)
        self.assertIn("if w1b_ab and not exp_ux:", t)
        self.assertIn("if w1b_ab and wp_on:", t)


class W1BOrchestrator(unittest.TestCase):
    def test_run_native_arms_requirements_and_exclusivity(self):
        tmp = Path(tempfile.mkdtemp(prefix="w1b-x-"))
        try:
            for kw in ("exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v3", "exp_ab_c1_v4", "exp_ed60_forensic", "exp_ab_c1_v5"):
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", remediation_wave1b_ab=True, exp_universe_supplement_dev=True, exp_ab_c1_v1v2=True,
                                      **{kw: True})
                code = str(cm.exception.code)  # an earlier fail-closed exclusivity check (EXP-UX / V5) may fire first
                self.assertTrue(code.startswith("MXM_") and "EXCLUDES" in code, code)
                if kw == "exp_ab_c1_v5":
                    self.assertEqual(code, "MXM_REMEDIATION_WAVE1B_AB_EXCLUDES_PRIOR_EXP_AB_ED60_AND_V5_OPT_INS")
            for kw in ({}, {"exp_ab_c1_v1v2": True}, {"exp_universe_supplement_dev": True}):
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", remediation_wave1b_ab=True, **kw)
                self.assertTrue(str(cm.exception.code).startswith("MXM_"), cm.exception.code)
            src = Path(Q.__file__).read_text()
            self.assertIn('raise SystemExit("MXM_REMEDIATION_WAVE1B_AB_EXCLUDES_WARMUP_PREFIX")', src)
            self.assertIn('raise SystemExit("MXM_REMEDIATION_WAVE1B_AB_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV")', src)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_arms_preregistered_equal_control_plus_w1b_only(self):
        self.assertEqual([a["arm_id"] for a in Q.W1B_AB_ARMS], ["W1B_ED60_V2", "W1B_UX_V2_C1on"])
        self.assertEqual(Q.W1B_AB_PAIRS, (("ED60_V2", "V2_timeStopAdverseOnly", "W1B_ED60_V2"), ("UX", "UX_V2_C1on", "W1B_UX_V2_C1on")))
        ctrl = {a["arm_id"]: a for a in Q.EXP_AB_C1_V1V2_ARMS + Q.EXP_UX_ARMS}
        strip = lambda d: {k: v for k, v in d.items() if k not in ("arm_id", "role", "w1b")}
        for _, c, t in Q.W1B_AB_PAIRS:
            arm = next(a for a in Q.W1B_AB_ARMS if a["arm_id"] == t)
            self.assertIs(arm["w1b"], True)
            self.assertNotIn("w1b", ctrl[c])
            self.assertEqual(strip(arm), strip(ctrl[c]))
            self.assertEqual(Q._arm_private_files(arm), Q._arm_private_files(ctrl[c]))
            for k in ("v3a", "v3b", "v4p", "v4g", "abv3", "abv4", "abv5", "ed60", "r1"):
                self.assertFalse(arm.get(k, False), (t, k))
        refs = Q.W1B_AB_CONTROL_REFERENCES
        self.assertEqual(refs["V2_timeStopAdverseOnly"]["netEur"], 43.77137882845891)
        self.assertEqual(refs["UX_V2_C1on"]["netEur"], Q.EXP_AB_C1_V5_CONTROL_REFERENCE["netEur"])
        self.assertEqual(refs["UX_V2_C1on"]["closedCycles"], Q.EXP_AB_C1_V5_CONTROL_REFERENCE["closedCycles"])
        self.assertEqual(Q.W1B_AB_PRESERVED, {"shrinkMode": "SingleShrinkKish", "idleDecayMode": "PerCellHorizon", "decayLambda": 0.96,
                                              "priorPseudoCount": 20.0, "uncertaintyZ": 0.25})
        self.assertEqual(Q.W1B_AB_BONFERRONI_Q, (0.0125, 0.9875))
        self.assertEqual(Q.W1B_AB_ALPHA, 0.05)

    def test_cli_and_cfg_wiring(self):
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        self.assertIn('cfg_payload["%s"] = True' % KEY, src)
        self.assertIn('"--remediation-wave1b-calibrator"', src)
        orch = Path(Q.__file__).read_text()
        for flag in ("--remediation-wave1b-calibrator", "--remediation-wave1b-ab"):
            self.assertIn('"%s"' % flag, orch)
        cs = (ROOT / "research" / "wave2eval" / "Wave1BCalibratorFlags.cs").read_text()
        self.assertIn('"%s"' % KEY, cs)
        self.assertIn('"%s"' % Q.W1B_AB_SCHEMA, cs)


def _write_cycles(p: Path, rows: list[tuple[int, float]]) -> None:
    with open(p, "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["entry_ms", "exit_ms", "net_eur"])
        for ms, v in rows:
            w.writerow([ms - 3_600_000, ms, repr(v)])


class W1BPairedStatistic(unittest.TestCase):
    def test_paired_difference_ci_and_holm(self):
        tmp = Path(tempfile.mkdtemp(prefix="w1b-p-"))
        try:
            base = 1_727_740_800_000  # 2024-10-01
            ctrl = [(base + i * Q.BLOCK_MS + 1000, (-1.0) ** i) for i in range(40)]
            trt = [(ms, v + 0.5) for ms, v in ctrl]
            _write_cycles(tmp / "c.csv", ctrl)
            _write_cycles(tmp / "t.csv", trt)
            nc, nt = sum(v for _, v in ctrl), sum(v for _, v in trt)
            r = Q._w1b_paired(tmp / "c.csv", tmp / "t.csv", nc, nt)
            self.assertAlmostEqual(r["netDiffEur_treatmentMinusControl"], 20.0)
            self.assertTrue(r["ledgerReconciled"] and r["ciValid"])
            self.assertEqual(r["blocks48h"], 40)
            self.assertGreater(r["ciBonferroni975BlockBootstrap48h"][0], 0)  # constant +0.5 per block -> degenerate CI at 20
            self.assertLess(r["bootstrapOneSidedPValue"], 0.025)
            flat = Q._w1b_paired(tmp / "c.csv", tmp / "c.csv", nc, nc)
            self.assertEqual(flat["netDiffEur_treatmentMinusControl"], 0.0)
            self.assertEqual(flat["bootstrapOneSidedPValue"], 1.0)
            off = Q._w1b_paired(tmp / "c.csv", tmp / "t.csv", nc, nt + 1.0)
            self.assertFalse(off["ledgerReconciled"])
            _write_cycles(tmp / "s.csv", ctrl[:5])
            short = Q._w1b_paired(tmp / "s.csv", tmp / "s.csv", 0.0, 0.0)
            self.assertFalse(short["ciValid"])
            self.assertIsNone(short["bootstrapOneSidedPValue"])
            h = Q._v3_holm({"ED60_V2": r["bootstrapOneSidedPValue"], "UX": flat["bootstrapOneSidedPValue"]}, Q.W1B_AB_ALPHA)
            self.assertEqual(h["m"], 2)
            self.assertEqual(h["rejected"], {"ED60_V2": True, "UX": False})
            self.assertEqual([s["threshold"] for s in h["steps"]], [0.025, 0.05])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


class NativeW1BTelemetry(unittest.TestCase):
    """The treatment flag set (UX / V2 flags + Wave 1B) runs natively, carries the preregistered telemetry and passes the reading
    guards; the control flag set carries no Wave 1B / R1 key; mutations fail closed."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="w1b-n-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-head")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def run_native(self, name, flags):
        out, cfg = self.tmp / ("out-" + name), self.tmp / ("cfg-%s.json" % name)
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "signalEngineMode": MODES[0]}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        p = subprocess.run([_dotnet(), str(self.dll), "--h1", str(self.h1), "--m5", str(self.m5), "--terms", str(self.terms),
                            "--config", str(cfg), "--out", str(out)], capture_output=True, text=True)
        self.assertIn(p.returncode, (0, 3, 4), p.stdout[-1500:] + p.stderr[-1500:])
        return json.loads((out / "native_summary.json").read_text())

    def test_treatment_telemetry_and_reading_guards(self):
        ctrl = self.run_native("ctrl", UX_FLAGS)
        trt = self.run_native("trt", dict(UX_FLAGS, **{KEY: True}))
        self.assertNotIn("remediationWave1bCalibrator", ctrl)
        self.assertNotIn("remediationR1", ctrl)
        w = trt["remediationWave1bCalibrator"]
        self.assertIs(w["enabled"], True)
        self.assertIs(trt["remediationR1"]["enabled"], True)
        for k, v in Q.W1B_AB_PRESERVED.items():
            self.assertEqual(w[k], v, k)
        if int(ctrl["expAb"].get("windowEndUtcMs") or 0) > Q.OOS_BOUNDARY_MS:
            self.skipTest("synthetic window after the Dev boundary")
        self.assertIsNone(Q._w1b_check_arm("c", False, ctrl, False)["wave1b"])
        self.assertEqual(Q._w1b_check_arm("t", True, trt, False)["wave1b"], w)
        bad = [("CONTROL_WAVE1B_LEAK", False, dict(ctrl, remediationWave1bCalibrator=w)),
               ("CONTROL_WAVE1B_LEAK", False, dict(ctrl, remediationR1=trt["remediationR1"])),
               ("TELEMETRY_MISSING", True, {k: v for k, v in trt.items() if k != "remediationWave1bCalibrator"}),
               ("TELEMETRY_MISSING", True, dict(trt, remediationR1=dict(trt["remediationR1"], enabled=False))),
               ("PARAMETER_CHANGED", True, dict(trt, remediationWave1bCalibrator=dict(w, priorPseudoCount=10.0))),
               ("PARAMETER_CHANGED", True, dict(trt, remediationWave1bCalibrator=dict(w, decayLambda=0.97))),
               ("PARAMETER_CHANGED", True, dict(trt, remediationWave1bCalibrator=dict(w, shrinkMode="LegacySquared"))),
               ("WAVE1B_TELEMETRY_INVALID", True, dict(trt, remediationWave1bCalibrator=dict(w, riskLimitsChanged=True))),
               ("TIME_STOP_MODE_NOT_ISOLATED", True, dict(trt, expAb=dict(trt["expAb"], pistaATimeStopMode="Standard"))),
               ("VARIANT_FACTOR_LEAK", True, dict(trt, expAb=dict(trt["expAb"], v5={}))),
               ("FOREIGN_FLAG_LEAK", True, dict(trt, remediationD2={})),
               ("EXPC1_FLAG_NOT_ISOLATED", False, {k: v for k, v in ctrl.items() if k != "expC1ConstraintCleanup"})]
        for code, treat, s in bad:
            with self.subTest(code=code), self.assertRaises(SystemExit) as cm:
                Q._w1b_check_arm("a", treat, s, False)
            self.assertTrue(str(cm.exception.code).startswith("MXM_REMEDIATION_WAVE1B_AB_" + code), str(cm.exception.code))
        with self.assertRaises(SystemExit) as cm:
            Q._w1b_check_arm("a", True, trt, True)
        self.assertIn("PROTECTION_CHANGED", str(cm.exception.code))

    def test_reading_end_to_end_synthetic(self):
        """remediation_wave1b_ab_reading on synthetic public evaluations + real native telemetry: P0, primary, kill-switches."""
        ctrl = self.run_native("e2e-ctrl", UX_FLAGS)
        trt = self.run_native("e2e-trt", dict(UX_FLAGS, **{KEY: True}))
        if int(ctrl["expAb"].get("windowEndUtcMs") or 0) > Q.OOS_BOUNDARY_MS:
            self.skipTest("synthetic window after the Dev boundary")
        tmp = Path(tempfile.mkdtemp(prefix="w1b-e2e-"))
        try:
            stage, out = tmp / "stage", tmp / "out"
            ux = {"assembledRoster": ["AAA", "BBB"]}
            base = 1_727_740_800_000
            months = ["2024-%02d" % m for m in (10, 11, 12)] + ["2025-%02d" % m for m in range(1, 10)]
            spec = {}
            for _, c, t in Q.W1B_AB_PAIRS:
                ref = Q.W1B_AB_CONTROL_REFERENCES[c]
                spec[c] = (ref["netEur"], ref["maxContinuousDrawdownFraction"], ref["closedCycles"], ref["positiveMonths"], 0.0)
                spec[t] = (ref["netEur"] + 12.0, ref["maxContinuousDrawdownFraction"] - 0.001, ref["closedCycles"], ref["positiveMonths"], 0.3)
            for aid, (net, dd, ncyc, pos, bump) in spec.items():
                d = stage / aid
                d.mkdir(parents=True)
                per = net / ncyc
                rows = [(base + i * Q.BLOCK_MS + 5000, per + (bump if i < 40 else 0.0)) for i in range(ncyc)]
                tot = sum(v for _, v in rows)
                rows[-1] = (rows[-1][0], rows[-1][1] + (net - tot))
                _write_cycles(d / "cycles.csv", rows)
                with open(d / "exp_q1_opportunities.csv", "w", newline="") as f:
                    w = csv.writer(f)
                    w.writerow(["decision_ms", "path", "position_id", "final_reason"])
                    for ms, _ in rows:
                        w.writerow([ms - 7_200_000, "H1", "p", "FILLED"])
                roster = sorted(Q.ROSTER_17) if aid in ("V2_timeStopAdverseOnly", "W1B_ED60_V2") else ux["assembledRoster"]
                mon = {m: {"netEur": (1.0 if i < pos else -1.0), "cycles": 1} for i, m in enumerate(months)}
                ev_ = {"pnl": {"grossMidEur": net + 10, "spreadCostEur": 5, "commissionEur": 3, "slippageEur": 2, "swapEur": 0, "netEur": net},
                       "drawdown": {"maxContinuousDrawdownFraction": dd, "dualCertification": {"ddExactSimultaneousMax": dd - 0.001},
                                    "breachEventsAtOrAbove30Pct": 0},
                       "hard21": {"weeksWithAtLeast21ClosedCycles": 0, "eligibleWeeks": 52, "all_eligible_weeks_ge_21": False},
                       "cycles": {"closed": ncyc}, "monthly": mon, "aggregation": {"symbols": roster}}
                (out / "arms" / aid).mkdir(parents=True)
                (out / "arms" / aid / "wave2_custody_evaluation.json").write_text(json.dumps(ev_))
            summ = {"V2_timeStopAdverseOnly": ctrl, "UX_V2_C1on": ctrl,
                    "W1B_ED60_V2": dict(trt, decisionDigestSha256="t1"), "W1B_UX_V2_C1on": dict(trt, decisionDigestSha256="t2")}
            summ["V2_timeStopAdverseOnly"] = dict(ctrl, decisionDigestSha256="c1")
            summ["UX_V2_C1on"] = dict(ctrl, decisionDigestSha256="c2")
            real_guard = Q.oos_boundary_guard
            Q.oos_boundary_guard = lambda ops, cyc: {"offending": []}
            try:
                r = Q.remediation_wave1b_ab_reading(stage, out, summ, ux, owner_spec_path=ROOT / "docs" / "OWNER_SPEC.md")
            finally:
                Q.oos_boundary_guard = real_guard
            self.assertEqual(r["verdict_epistemic"], "UNDEMONSTRATED")
            self.assertIs(r["reproduction"]["P0_reproductionPassed"], True)
            self.assertEqual(r["oos_rows_seen"], 0)
            self.assertEqual(r["holmBonferroni"]["m"], 2)
            for name, c, t in Q.W1B_AB_PAIRS:
                g, k = r["gates"][name], r["killSwitch"][name]
                self.assertAlmostEqual(g["primary"]["netDiffEur"], 12.0, places=6)
                self.assertTrue(g["primary"]["ledgerReconciled"])
                self.assertFalse(k["treatmentRejected_netBelowControl"])
                self.assertFalse(k["treatmentRejected_ddAboveControl"])
                self.assertIn("cadence2025MarSep", g["secondary"]["treatment"])
                self.assertEqual(sorted(g["secondary"]["treatment"]["cadence2025MarSep"]), list(Q.W1B_AB_CADENCE_MONTHS))
            # same decision digest as the control = mechanism absent -> kill-switch
            summ["W1B_UX_V2_C1on"] = dict(trt, decisionDigestSha256="c2")
            Q.oos_boundary_guard = lambda ops, cyc: {"offending": []}
            try:
                r2 = Q.remediation_wave1b_ab_reading(stage, out, summ, ux, owner_spec_path=ROOT / "docs" / "OWNER_SPEC.md")
            finally:
                Q.oos_boundary_guard = real_guard
            self.assertTrue(r2["killSwitch"]["UX"]["treatmentRejected_mechanismAbsent"])
            self.assertNotIn("UX", r2["pairsPassingPrimaryHolmAndKillSwitches"])
            json.dumps(r, default=str)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    unittest.main()
