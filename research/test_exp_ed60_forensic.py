"""ED60 forensic causal telemetry (Ed. 60 E250-E252, DIRECTOR ask-ikywfh; scope DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false):
workflow opt-in default OFF and fail-closed exclusivity with every prior EXP-AB / EXP-UX opt-in; custody evaluator private-ledger
handling; native default-OFF byte identity vs main e1661f70 (PR #1293 merged); A x B decision neutrality of the ED60 telemetry on
V2 / B_pistaA C1 ON / OFF flag sets; FLOOR_GUARD / STOP UNKNOWN family fix (no UNKNOWN family on any leg, fail-closed); exact
admission / fill / close ID reconciliation; the reading on REAL native ledgers of synthetic ticks (pairs reconciled, hypotheses
premises evaluated) and its fail-closed guards.

SYNTHETIC only. No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ed60_forensic -v
"""
from __future__ import annotations

import copy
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

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_ab_c1_v1v2 as V  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, DAYS  # noqa: E402,F401

WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_ED60_BASELINE_REF", "e1661f70a4d0428c2018897d50a4588d85df7b37")  # main after PR #1293 (V4)
ED = "expEd60ForensicTelemetry"
V2_FLAGS = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
            "expAbC1CombinedPassiveTelemetry": True, "expAbC1V1V2PassiveTelemetry": True, "expAbPistaATimeStopMode": "AdverseOnly",
            "expAbC1V3PassiveTelemetry": True}
ARM_FLAGS = {
    "ED60_V2_control": V2_FLAGS,
    "ED60_V2_C1off": {k: v for k, v in V2_FLAGS.items() if k != "expC1CausalConstraintCleanup"},
    "ED60_B_C1on": dict(V2_FLAGS, expAbPistaATimeStopMode="Standard"),
    "ED60_B_C1off": {k: v for k, v in dict(V2_FLAGS, expAbPistaATimeStopMode="Standard").items() if k != "expC1CausalConstraintCleanup"},
    "ED60_V4G": dict(V2_FLAGS, expAbC1V4PassiveTelemetry=True, expAbV4RejectVolCapClippedEntries=True),
}
PRIOR = ("IN_EXP_AB_2X2", "IN_EXP_AB_C1_COMBINED", "IN_EXP_AB_C1_V1V2", "IN_EXP_AB_C1_V3", "IN_EXP_AB_C1_V4", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV")


class Ed60Workflow(unittest.TestCase):
    def test_input_default_false(self):
        block = WF.read_text().split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        m = re.search(r"\n      exp_ed60_forensic:\n(?:        .*\n)*", "\n" + block + "\n")
        self.assertIsNotNone(m)
        self.assertIn("        type: boolean\n", m.group(0))
        self.assertIn("        default: false\n", m.group(0))
        self.assertLessEqual(len(re.findall(r"(?m)^      [a-z0-9_]+:\s*$", block)), 25)

    def test_default_plan_byte_identical(self):
        outs = []
        for over in ({}, {"IN_EXP_ED60_FORENSIC": "false"}, {"IN_EXP_ED60_FORENSIC": ""}):
            p, o = DP._plan(over)
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append(o.split("plan=", 1)[1])
        self.assertEqual(outs[0], outs[1])
        self.assertEqual(outs[0], outs[2])
        self.assertNotIn("expEd60Forensic", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = DP._plan({"IN_EXP_ED60_FORENSIC": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["expEd60Forensic"], True)
        for k in ("expAbC1V4", "expAbC1V3", "expAbC1V1V2", "expAb2x2", "expAbC1Combined", "expUniverseSupplementDev"):
            self.assertNotIn(k, plan)
        ex = "MXM_RESEARCH_EXP_ED60_FORENSIC_EXCLUDES_PRIOR_EXP_AB_AND_EXP_UX_OPT_INS"
        cases = [({"IN_EXP_ED60_FORENSIC": "true", "IN_WINDOW": "annual_2025_2026"}, "MXM_RESEARCH_EXP_ED60_FORENSIC_DEV_ONLY"),
                 ({"IN_EXP_ED60_FORENSIC": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_EXP_ED60_FORENSIC_DEV_ONLY"),
                 ({"IN_EXP_ED60_FORENSIC": "yes"}, "MXM_RESEARCH_EXP_ED60_FORENSIC_INVALID")]
        for env in PRIOR:
            if env == "IN_EXP_UNIVERSE_SUPPLEMENT_DEV":
                cases.append(({"IN_EXP_ED60_FORENSIC": "true", "IN_EXP_AB_C1_V1V2": "true", env: "true"}, None))
            else:
                cases.append(({"IN_EXP_ED60_FORENSIC": "true", env: "true"}, ex))
        for over, code in cases:
            with self.subTest(over=over):
                p, o = DP._plan(over)
                self.assertNotEqual(p.returncode, 0)
                if code:
                    self.assertIn(code, p.stderr + p.stdout + o)

    def test_prior_opt_ins_unchanged_by_ed60_false(self):
        for over in ({"IN_EXP_AB_C1_V4": "true"}, {"IN_EXP_AB_C1_V3": "true"}, {"IN_EXP_AB_C1_V1V2": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true"},
                     {"IN_EXP_AB_2X2": "true"}, {"IN_EXP_AB_C1_COMBINED": "true"}, {"IN_EXP_AB_C1_V1V2": "true"}):
            with self.subTest(over=over):
                a, oa = DP._plan(over)
                b, ob = DP._plan(dict(over, IN_EXP_ED60_FORENSIC="false"))
                self.assertEqual((a.returncode, oa), (b.returncode, ob))
                self.assertNotIn("MXM_RESEARCH_EXP_ED60", a.stderr + a.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("          IN_EXP_ED60_FORENSIC: ${{ inputs.exp_ed60_forensic }}\n", t)
        self.assertIn('+ (["--exp-ed60-forensic"] if plan.get("expEd60Forensic") is True else [])', t)
        self.assertIn("if exp_ed60 and (exp_ab or exp_ab_c1 or exp_ab_v or exp_ab_v3 or exp_ab_v4 or exp_ux):", t)


class Ed60Orchestrator(unittest.TestCase):
    def test_run_native_arms_exclusive_with_every_prior_opt_in(self):
        tmp = Path(tempfile.mkdtemp(prefix="ed60-x-"))
        try:
            for kw in ("exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v1v2", "exp_ab_c1_v3", "exp_ab_c1_v4", "exp_universe_supplement_dev"):
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", exp_ed60_forensic=True, **{kw: True})
                self.assertEqual(str(cm.exception.code), "MXM_EXP_ED60_FORENSIC_EXCLUDES_PRIOR_EXP_AB_AND_EXP_UX_OPT_INS")
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_arms_preregistered(self):
        ids = [a["arm_id"] for a in Q.EXP_ED60_ARMS]
        self.assertEqual(ids, ["ED60_V2_control", "ED60_V2_C1off", "ED60_B_C1on", "ED60_B_C1off", "ED60_V4G"])
        for a in Q.EXP_ED60_ARMS:
            self.assertTrue(a["ed60"] and a["roster17"] and a["aba"] and a["abb"] and a["abv"] and a["abv3"])
            for k in ("v3a", "v3b", "v4p"):  # Factor P falsified in 51944007725: never in an ED60 arm
                self.assertFalse(a.get(k, False))
            self.assertIs(a.get("v4g", False), a["arm_id"] == "ED60_V4G")
            self.assertIs(a.get("abv4", False), a["arm_id"] == "ED60_V4G")
            self.assertEqual(Q._arm_private_files(a), Q.PER_TRADE_FILES + Q.EXP_ED60_PRIVATE_FILES)
        ref = {a["arm_id"]: a["reference"] for a in Q.EXP_ED60_ARMS}
        self.assertEqual(ref["ED60_V2_control"][1], 43.77137882845891)
        self.assertEqual(ref["ED60_B_C1on"][1], 41.02406208064021)
        self.assertEqual(ref["ED60_B_C1off"][1], 14.086392126210303)
        self.assertIsNone(ref["ED60_V2_C1off"])
        self.assertEqual(ref["ED60_V4G"], ("51944007725", 54.14542130392368))
        self.assertIn(("ED60_V2_control", "ED60_V4G"), Q.EXP_ED60_PAIRS)
        self.assertEqual(Q.EXP_ED60_Q, (0.05 / 3 / 2, 1 - 0.05 / 3 / 2))
        self.assertEqual(Q._arm_private_files({"recorder": False}), Q.BASE_PRIVATE_FILES)

    def test_custody_cfg_and_private_files(self):
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        self.assertEqual(ev.EXP_ED60_PRIVATE_FILES, ("exp_ed60_allocator.csv", "exp_ed60_positions.csv"))
        self.assertIn('cfg_payload["expEd60ForensicTelemetry"] = True', src)
        self.assertIn('fail("EXP_ED60_PRIVATE_LEDGER_WHEN_OFF", out)', src)
        self.assertIn("p.name in EXP_Q1_PRIVATE_FILES + EXP_ED60_PRIVATE_FILES", src)


class NativeEd60(unittest.TestCase):
    run_native = V.NativeByteIdentity.run_native
    assert_same = V.NativeByteIdentity.assert_same

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="ed60-"))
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

    def run_q1(self, dll, mode, name, flags):
        """Same as run_native plus the EXP-Q1 recorder (needed by the reading's ID joins)."""
        out = self.tmp / ("out-%s-%s" % (mode, name))
        q1 = self.tmp / ("q1-%s-%s" % (mode, name))
        cfg = self.tmp / ("cfg-%s-%s.json" % (mode, name))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        p = subprocess.run([_dotnet(), str(dll), "--h1", str(self.h1), "--m5", str(self.m5), "--terms", str(self.terms),
                            "--config", str(cfg), "--out", str(out), "--exp-q1-attribution", str(q1)], capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "q1": q1, "log": p.stdout[-1500:] + p.stderr[-1500:]}

    def test_default_off_byte_identical_to_main_e1661f70(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "base", {})
            for name, flags in (("absent", {}), ("false", {ED: False})):
                r = self.run_native(self.dll, mode, name, flags)
                self.assert_same(base, r, (mode, name))
                ns = json.loads((r["out"] / "native_summary.json").read_text())
                self.assertNotIn("expEd60Forensic", ns)
                for f in Q.EXP_ED60_PRIVATE_FILES:
                    self.assertFalse((r["out"] / f).exists(), (mode, name, f))

    def test_arm_flag_sets_identical_to_main_and_ed60_decision_neutral(self):
        for mode in MODES[:1]:
            for aid, flags in ARM_FLAGS.items():
                with self.subTest(arm=aid):
                    base = self.run_native(self.base_dll, mode, "base-" + aid, flags)
                    off = self.run_native(self.dll, mode, "off-" + aid, dict(flags, **{ED: False}))
                    on = self.run_native(self.dll, mode, "on-" + aid, dict(flags, **{ED: True}))
                    for x in (base, off, on):
                        self.assertEqual(x["rc"], 0, x["log"])
                    # the family fix may only replace UNKNOWN rows of the passive family telemetry; decisions are byte-identical
                    for f in ("cycles.csv", "equity_daily.csv"):
                        self.assertEqual((base["out"] / f).read_bytes(), (off["out"] / f).read_bytes(), (aid, f))
                        self.assertEqual((off["out"] / f).read_bytes(), (on["out"] / f).read_bytes(), (aid, f))
                    jb, jo, jn = (json.loads((x["out"] / "native_summary.json").read_text()) for x in (base, off, on))
                    self.assertEqual(Q._find(jb, "decisionDigestSha256"), Q._find(jn, "decisionDigestSha256"))
                    jn.pop("expEd60Forensic")
                    self.assertEqual(json.dumps(jo, sort_keys=True), json.dumps(jn, sort_keys=True), aid)
                    rows_base = jb["expAb"]["symbolMonthExitReasonFamilyHorizon"]["rows"]
                    rows_new = jo["expAb"]["symbolMonthExitReasonFamilyHorizon"]["rows"]
                    unknown_base = [r for r in rows_base if r["family"] == "UNKNOWN"]
                    self.assertFalse(any(r["family"] == "UNKNOWN" for r in rows_new), aid)
                    if not unknown_base:
                        self.assertEqual(json.dumps(jb, sort_keys=True), json.dumps(jo, sort_keys=True), aid)
                    self.assertAlmostEqual(sum(r["netEur_NET"] for r in rows_new), sum(r["netEur_NET"] for r in rows_base), places=9)
                    print("ED60_NATIVE", aid, "cycles", len((on["out"] / "cycles.csv").read_text().splitlines()) - 1,
                          "unknownRowsOnMain", len(unknown_base))

    def test_on_telemetry_reconciles_and_private_ledgers(self):
        r = self.run_native(self.dll, MODES[0], "rec", dict(V2_FLAGS, **{ED: True}))
        self.assertEqual(r["rc"], 0, r["log"])
        ns = json.loads((r["out"] / "native_summary.json").read_text())
        t = ns["expEd60Forensic"]
        self.assertTrue(t["decisionNeutral"])
        self.assertEqual(t["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(t["replayCloudParityClaimed"], False)
        self.assertEqual(t["hookFaults"], 0)
        rc = t["admissionReconciliation"]
        self.assertTrue(rc["admitEqualsOpenedPlusFillSkips"], rc)
        self.assertTrue(rc["idChainClosed"])
        self.assertAlmostEqual(sum(x["netEur_NET"] for x in t["temporalAttribution"]["rows"]), ns["netEur"], places=9)
        gb = ns["expAb"]["givebackExecutedPositions"]
        self.assertEqual(t["positionGeometry"]["reachedMfe20Bps"], gb["reachedMfe20Bps"])
        self.assertEqual(t["positionGeometry"]["reachedMfe20BpsExitedAtOrBelow0"], gb["reachedMfe20BpsExitedAtOrBelow0"])
        for f in Q.EXP_ED60_PRIVATE_FILES:
            self.assertTrue((r["out"] / f).is_file())
        rows = t["allocatorInputDecomposition"]["rows"]
        nne = [x for x in rows if x["allocatorReason"] == "REJECT_NO_NET_EDGE"]
        self.assertTrue(all(x["noNetEdgeCause"] in Q.EXP_ED60_MEMORY_CAUSES + ("RAW_PREDICTION_NOT_ABOVE_COST",) for x in nne))
        self.assertTrue(all(x["noNetEdgeCause"] == "" for x in rows if x["allocatorReason"] != "REJECT_NO_NET_EDGE"))
        weeks = t["weeklyFunnel"]["rows"]
        self.assertEqual(sum(w["positionsOpened"] for w in weeks), rc["positionsOpened"])
        dec = {}
        for w in weeks:
            for k, v in w["decisionsByReason"].items():
                dec[k] = dec.get(k, 0) + v
        self.assertEqual(dec, {k: v for k, v in ns["decisions"].items() if v})
        print("ED60_REC admits", rc["admitDecisions"], "opened", rc["positionsOpened"], "nne", sum(x["evaluations"] for x in nne))

    def test_invalid_flag_fails_closed(self):
        for v in ("true", 1):
            r = self.run_native(self.dll, MODES[0], "bad%s" % v, {ED: v})
            self.assertNotEqual(r["rc"], 0)
            self.assertIn("INPUT_EXP_ED60_FORENSIC_FLAG_INVALID", r["log"])

    def _stage(self):
        stage, out = self.tmp / "stage", self.tmp / "pub"
        shutil.rmtree(stage, ignore_errors=True)
        summaries = {}
        for aid, flags in ARM_FLAGS.items():
            r = self.run_q1(self.dll, MODES[0], "rd-" + aid, dict(flags, **{ED: True}))
            self.assertEqual(r["rc"], 0, r["log"])
            d = stage / aid
            d.mkdir(parents=True)
            for f in ("cycles.csv",) + Q.EXP_ED60_PRIVATE_FILES:
                shutil.copy(r["out"] / f, d / f)
            for f in ("exp_q1_opportunities.csv", "exp_q1_executed.csv"):
                shutil.copy(r["q1"] / f, d / f)
            (out / "arms" / aid).mkdir(parents=True, exist_ok=True)
            (out / "arms" / aid / "wave2_custody_evaluation.json").write_text("{}")
            summaries[aid] = json.loads((r["out"] / "native_summary.json").read_text())
        return stage, out, summaries

    def test_reading_on_real_native_ledgers_and_fail_closed_guards(self):
        stage, out, summ = self._stage()
        rep = Q.exp_ed60_forensic_reading(stage, out, summ)
        self.assertEqual(rep["oos_rows_seen"], 0)
        self.assertEqual(rep["verdict_epistemic"], "UNDEMONSTRATED")
        self.assertFalse(rep["forensicValid"])  # synthetic ticks never reproduce the Dev references (P0 guard is live)
        for p in rep["p5_pairDecomposition"].values():
            self.assertTrue(p["reconciliation"]["reconciled"])
        for aid, ph in rep["phenomena"].items():
            self.assertTrue(ph["p3_hard21Funnel"]["idChain"]["cyclesEqualsEd60"], aid)
            self.assertTrue(ph["p6_geometry"]["reconciledWithExpAbGiveback"], aid)
            self.assertTrue(ph["p6_geometry"]["partialReconciled"], aid)
        h = rep["preregisteredHypotheses"]["hypotheses"]
        self.assertEqual(set(h), {"H_ED60_A_breakEvenGeometry", "H_ED60_B_adaptiveMemory", "H_ED60_C_c1Crowding"})
        txt = json.dumps(rep, default=str)
        self.assertNotRegex(txt, r"FILLED:C\d")  # no per-trade ids in the public reading
        print("ED60_READING", json.dumps({k: v["premiseStatus"] for k, v in h.items()}))

        def bad(mut, code):
            s2 = copy.deepcopy(summ)
            mut(s2)
            with self.assertRaises(SystemExit) as cm:
                Q.exp_ed60_forensic_reading(stage, out, s2)
            self.assertTrue(str(cm.exception.code).startswith(code), (code, cm.exception.code))
        a = "ED60_V2_control"
        bad(lambda s: s[a].pop("expEd60Forensic"), "MXM_EXP_ED60_TELEMETRY_MISSING")
        bad(lambda s: s[a]["expEd60Forensic"].__setitem__("decisionNeutral", False), "MXM_EXP_ED60_TELEMETRY_MISSING")
        bad(lambda s: s[a]["expEd60Forensic"].__setitem__("hookFaults", 1), "MXM_EXP_ED60_HOOK_FAULT")
        bad(lambda s: s[a]["expEd60Forensic"].__setitem__("replayCloudParityClaimed", True), "MXM_EXP_ED60_SCOPE_NOT_DEV_WAVE2EVAL_ONLY")
        bad(lambda s: s[a]["expAb"].__setitem__("softDemotedRelaxed", True), "MXM_EXP_ED60_PROTECTION_CHANGED")
        bad(lambda s: s[a]["expAb"].__setitem__("pistaATimeStopMode", "Standard"), "MXM_EXP_ED60_FLAG_NOT_ISOLATED")
        bad(lambda s: s["ED60_V2_C1off"].__setitem__("expC1ConstraintCleanup", {"enabled": True}), "MXM_EXP_ED60_EXPC1_FLAG_NOT_ISOLATED")
        bad(lambda s: s[a]["expAb"].__setitem__("v4", {"factorG_rejectVolCapClippedEntries": True}), "MXM_EXP_ED60_FOREIGN_FLAG_LEAK")
        bad(lambda s: s["ED60_V4G"]["expAb"]["v4"].__setitem__("factorG_rejectVolCapClippedEntries", False), "MXM_EXP_ED60_FOREIGN_FLAG_LEAK")
        bad(lambda s: s["ED60_V4G"]["expAb"]["v4"].__setitem__("factorP_adapterPersistPostCooldown", True), "MXM_EXP_ED60_FOREIGN_FLAG_LEAK")
        bad(lambda s: s[a]["expEd60Forensic"].__setitem__("windowEndUtcMs", Q.OOS_BOUNDARY_MS + 1), "MXM_EXP_ED60_WINDOW_AFTER_DEV_END")

        def unk(s):
            rows = s[a]["expAb"]["symbolMonthExitReasonFamilyHorizon"]["rows"]
            if rows:
                rows[0]["family"] = "UNKNOWN"
            else:
                s[a]["expEd60Forensic"]["familyIntegrity"]["unknownFamilyLegs"] = 1
        bad(unk, "MXM_EXP_ED60_UNKNOWN_FAMILY")
        bad(lambda s: s[a]["expEd60Forensic"]["temporalAttribution"]["rows"].append({"netEur_NET": 1.0, "grossMidEur_BRUT": 0.0}),
            "MXM_EXP_ED60_TEMPORAL_UNRECONCILED")
        p = stage / a / "exp_ed60_positions.csv"  # broken ID chain: a cycle id without its ED60 position row
        keep = p.read_text()
        lines = keep.splitlines()
        if len(lines) > 1:
            p.write_text("\n".join(lines[:-1]) + "\n")
            with self.assertRaises(SystemExit) as cm:
                Q.exp_ed60_forensic_reading(stage, out, summ)
            self.assertTrue(str(cm.exception.code).startswith(("MXM_EXP_ED60_ID_CHAIN_BROKEN", "MXM_EXP_ED60_PAIR_UNRECONCILED")))
            p.write_text(keep)


class Ed60Units(unittest.TestCase):
    def test_hypothesis_premise_logic(self):
        arms = {"ED60_V2_control": {"p6_geometry": {"gaveBackToLe0": 4, "gaveBackByMfeOverD0Band": {"0.5_1": 2, "LT_0.25": 2}},
                                    "p2_activityAndMemory": {"noNetEdgeMemoryCausedShadow": {"meanShadowNetBpsCI_bonferroni_m3": [0.1, 2.0]}}}}
        pairs = {"ED60_V2_C1off__ED60_V2_control": {"bySegment": {"2025-01..09": {"exclusiveOnNet": -1.0, "sizingEffectOn_nativeMinusCommon": -0.5}}}}
        h = Q._ed60_hypotheses(arms, pairs)["hypotheses"]
        self.assertEqual({v["premiseStatus"] for v in h.values()}, {"SUPPORTED"})
        arms["ED60_V2_control"]["p6_geometry"]["gaveBackByMfeOverD0Band"] = {"0.5_1": 1, "LT_0.25": 3}
        arms["ED60_V2_control"]["p2_activityAndMemory"]["noNetEdgeMemoryCausedShadow"]["meanShadowNetBpsCI_bonferroni_m3"] = [-0.1, 2.0]
        pairs["ED60_V2_C1off__ED60_V2_control"]["bySegment"]["2025-01..09"]["exclusiveOnNet"] = 0.5
        h = Q._ed60_hypotheses(arms, pairs)["hypotheses"]
        self.assertEqual({v["premiseStatus"] for v in h.values()}, {"FALSIFIED"})
        self.assertEqual(Q._ed60_hypotheses({}, {})["hypotheses"]["H_ED60_B_adaptiveMemory"]["premiseStatus"], "UNKNOWN")
        g = Q._ed60_g_diagnostic({"ED60_V2_control__ED60_V4G": {"bySegment": {"2025-01..09": {
            "commonNetOnNative": 1.0, "commonNetOffNative": 0.5, "exclusiveOnNet": 12.73, "exclusiveOffNet": 0.0}}}})["bySegment"]["2025-01..09"]
        self.assertEqual(g["edgeAttribution"], "SLOT_REALLOCATION_OR_MIXED")
        self.assertAlmostEqual(g["slotReallocationDeltaEur"], 12.73)
        hyp = Q._ed60_hypotheses({}, {})
        self.assertTrue(hyp["baseControl"].startswith("ED60_V2_control"))
        self.assertTrue(any("B1" in k for k in hyp["killSwitches"]))


if __name__ == "__main__":
    unittest.main()
