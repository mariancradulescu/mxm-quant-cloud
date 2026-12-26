"""EXP-AB+C1 V6 "V6-EPA" (team/quant-v5-postmortem-and-v6-architecture.md section 6.1, sha256 391385824cee374d...; scope
DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false): workflow opt-in default OFF (requires exp_universe_supplement_dev, exclusive
fail-closed with exp_ab_2x2 / exp_ab_c1_combined / exp_ab_c1_v3 / exp_ab_c1_v4 / exp_ed60_forensic (#1294) / exp_ab_c1_v5 (#1297) and
the EXP-DEV warm-up prefix (#1296)), orchestrator arms + fail-closed reading guards (V6_RELAXATION_DETECTED, FACTOR_U_SIZING_RELAXED,
factor leaks, pool configuration), preregistered gates (FX4 anti-cannibalisation >= 62.776014862 EUR, Holm m = 3, kill-switches
KS1..KS7), Program.cs structural lint, native default-OFF byte identity vs main c2fdf9ff (PR #1297 merged), V6 telemetry decision
neutrality on the UX_V2_C1on and V5U flag sets, Factor Q / Factor P native runs with 0 zero-relaxation violations, invalid flags.

SYNTHETIC only. No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_c1_v6 -v
"""
from __future__ import annotations

import copy
import json
import os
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
from research import test_exp_ab_c1_v1v2 as V  # noqa: E402
from research import test_exp_ab_c1_v5 as V5T  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import expq1_diff_lint as LINT  # noqa: E402
from research.test_remediation_r1_cycle_feed import _dotnet, MODES  # noqa: E402

WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_AB_C1_V6_BASELINE_REF", "c2fdf9ff99a96d11a3547022d03de2dcfe82bc22")  # main after PR #1297 (V5)
KQ, KP, KT = "expAbV6HardClassDemotion", "expAbV6HeadroomReservation", "expAbC1V6PassiveTelemetry"
KU, KR = V5T.KU, V5T.KR
UX_FLAGS = V5T.UX_FLAGS
UX_ON = V5T.UX_ON
PRIOR_ENVS = ("IN_EXP_AB_2X2", "IN_EXP_AB_C1_COMBINED", "IN_EXP_AB_C1_V3", "IN_EXP_AB_C1_V4", "IN_EXP_ED60_FORENSIC", "IN_EXP_AB_C1_V5")
PRIOR_KW = ("exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v3", "exp_ab_c1_v4", "exp_ed60_forensic", "exp_ab_c1_v5")
SIZING_OK = {"symbol": "AUDUSD", "sizingAssetClass": "unknown", "gapFloor": 0.030, "gapFloorWave2Eval": 0.030, "expC1AlwaysFloor": True,
             "spreadCapClass": "FxMajor", "spreadCapClassControl": "FxMajor", "identicalToControl": True}


def _has_ref(ref):
    return subprocess.run(["git", "-C", str(ROOT), "rev-parse", "--verify", "-q", ref + "^{commit}"], capture_output=True).returncode == 0


class V6Workflow(unittest.TestCase):
    def test_input_default_false_next_to_v5(self):
        block = WF.read_text().split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        m = re.search(r"\n      exp_ab_c1_v6:\n(?:        .*\n)*", "\n" + block + "\n")
        self.assertIsNotNone(m)
        self.assertIn("        type: boolean\n", m.group(0))
        self.assertIn("        default: false\n", m.group(0))
        names = re.findall(r"(?m)^      ([a-z0-9_]+):\s*$", block)
        self.assertLessEqual(len(names), 25)  # GitHub workflow_dispatch input limit
        # lesson #1296: the new input sits right after exp_ab_c1_v5, the order of every other input is unchanged
        self.assertEqual(names.index("exp_ab_c1_v6"), names.index("exp_ab_c1_v5") + 1)
        self.assertEqual([n for n in names if n != "exp_ab_c1_v6"],
                         ["profile", "engine", "window", "collection_run_ids", "oos_end_utc", "study_script",
                          "supplemental_dev_collection_run_ids", "exp_q1_next_dev_arms", "remediation_r1_pair", "remediation_r1_pair_d2",
                          "exp_s1_passive_attribution", "exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v1v2", "exp_ab_c1_v3", "exp_ab_c1_v4",
                          "exp_ed60_forensic", "exp_ab_c1_v5", "exp_universe_supplement_dev", "exp_dev_warmup_prefix_enabled",
                          "warmup_prefix_dev_collection_run_ids"])

    def test_default_plan_byte_identical(self):
        for base in ({}, UX_ON):
            outs = []
            for over in ({}, {"IN_EXP_AB_C1_V6": "false"}, {"IN_EXP_AB_C1_V6": ""}):
                p, o = DP._plan(dict(base, **over))
                self.assertEqual(p.returncode, 0, p.stderr)
                outs.append(o.split("plan=", 1)[1])
            self.assertEqual(outs[0], outs[1])
            self.assertEqual(outs[0], outs[2])
            self.assertNotIn("expAbC1V6", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = DP._plan(dict(UX_ON, IN_EXP_AB_C1_V6="true"))
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["expAbC1V6"], True)
        self.assertIs(plan["expUniverseSupplementDev"], True)
        for k in ("expAbC1V5", "expAbC1V4", "expAbC1V3", "expAb2x2", "expAbC1Combined", "expEd60Forensic", "expDevWarmupPrefixEnabled"):
            self.assertNotIn(k, plan)
        cases = [(dict(UX_ON, IN_EXP_AB_C1_V6="true", IN_WINDOW="annual_2025_2026"), None),
                 ({"IN_EXP_AB_C1_V6": "true"}, "MXM_RESEARCH_EXP_AB_C1_V6_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV"),
                 ({"IN_EXP_AB_C1_V6": "true", "IN_EXP_AB_C1_V1V2": "true"}, "MXM_RESEARCH_EXP_AB_C1_V6_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV"),
                 (dict(UX_ON, IN_EXP_AB_C1_V6="yes"), "MXM_RESEARCH_EXP_AB_C1_V6_INVALID"),
                 (dict(UX_ON, IN_EXP_AB_C1_V6="true", IN_EXP_AB_C1_V5="true"), "MXM_RESEARCH_EXP_AB_C1_V6_EXCLUDES_PRIOR_EXP_AB_ED60_AND_V5_OPT_INS")]
        for env in PRIOR_ENVS:
            cases.append((dict(UX_ON, IN_EXP_AB_C1_V6="true", **{env: "true"}), None))  # rejected by V6 or an earlier exclusivity check
        for over, code in cases:
            with self.subTest(over=over):
                p, o = DP._plan(over)
                self.assertNotEqual(p.returncode, 0)
                if code:
                    self.assertIn(code, p.stderr + p.stdout + o)

    def test_excludes_warmup_prefix(self):
        p, o = DP._plan(dict(UX_ON, IN_EXP_AB_C1_V6="true", IN_EXP_DEV_WARMUP_PREFIX_ENABLED="true", IN_WARMUP_PREFIX_DEV_RUN_IDS="123"))
        self.assertNotEqual(p.returncode, 0)
        self.assertIn("MXM_RESEARCH_EXP_AB_C1_V6_EXCLUDES_WARMUP_PREFIX", p.stderr + p.stdout + o)
        self.assertIn('raise SystemExit("MXM_EXP_AB_C1_V6_EXCLUDES_WARMUP_PREFIX")', (ROOT / "research" / "track_c_dev_exp_q1_attribution.py").read_text())

    def test_prior_opt_ins_unchanged_by_v6_false(self):
        for over in ({"IN_EXP_AB_C1_V4": "true"}, {"IN_EXP_AB_C1_V3": "true"}, UX_ON, dict(UX_ON, IN_EXP_AB_C1_V5="true"),
                     {"IN_EXP_ED60_FORENSIC": "true"}, {"IN_EXP_AB_2X2": "true"}, {"IN_EXP_AB_C1_COMBINED": "true"}, {"IN_EXP_AB_C1_V1V2": "true"}):
            with self.subTest(over=over):
                a, oa = DP._plan(over)
                b, ob = DP._plan(dict(over, IN_EXP_AB_C1_V6="false"))
                self.assertEqual((a.returncode, oa), (b.returncode, ob))
                self.assertNotIn("MXM_RESEARCH_EXP_AB_C1_V6", a.stderr + a.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("          IN_EXP_AB_C1_V6: ${{ inputs.exp_ab_c1_v6 }}\n", t)
        self.assertIn('+ (["--exp-ab-c1-v6"] if plan.get("expAbC1V6") is True else [])', t)
        self.assertIn("if exp_ab_v6 and (exp_ab or exp_ab_c1 or exp_ab_v3 or exp_ab_v4 or exp_ed60 or exp_ab_v5):", t)
        self.assertIn("if exp_ab_v6 and not exp_ux:", t)
        self.assertIn("if exp_ab_v6 and wp_on:", t)
        self.assertEqual(t.count(DP.PROFILE), 28)


class V6Orchestrator(unittest.TestCase):
    def test_run_native_arms_requirements_and_exclusivity(self):
        tmp = Path(tempfile.mkdtemp(prefix="v6-x-"))
        try:
            for kw in PRIOR_KW:
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", exp_ab_c1_v6=True, exp_universe_supplement_dev=True, exp_ab_c1_v1v2=True, **{kw: True})
                self.assertEqual(str(cm.exception.code), "MXM_EXP_AB_C1_V6_EXCLUDES_PRIOR_EXP_AB_ED60_AND_V5_OPT_INS")
            for kw in ({}, {"exp_ab_c1_v1v2": True}, {"exp_universe_supplement_dev": True}):
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", exp_ab_c1_v6=True, **kw)
                self.assertEqual(str(cm.exception.code), "MXM_EXP_AB_C1_V6_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV")
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_arms_preregistered(self):
        self.assertEqual([a["arm_id"] for a in Q.EXP_AB_C1_V6_ARMS], ["V5U", "V6Q", "V6P", "V6QP", "V6Q0"])
        self.assertEqual(Q.EXP_AB_C1_V6_VARIANTS, ("V6Q", "V6P", "V6QP"))
        self.assertEqual(Q.EXP_AB_C1_V6_INFORMATIONAL, ("V6Q0",))
        ux, v5u = Q.EXP_UX_ARMS[0], Q.EXP_AB_C1_V5_ARMS[0]
        self.assertEqual(Q.EXP_AB_C1_V6_CONTROL, ux["arm_id"])
        strip = ("arm_id", "abv6", "v6q", "v6p", "role")
        for a in Q.EXP_AB_C1_V6_ARMS:
            for k in ("v3a", "v3b", "v4p", "v4g", "abv3", "abv4", "ed60", "v5r"):
                self.assertFalse(a.get(k, False), (a["arm_id"], k))
            base = ux if a["arm_id"] == "V6Q0" else v5u
            self.assertEqual({k: v for k, v in a.items() if k not in strip}, {k: v for k, v in base.items() if k not in ("arm_id", "role")})
            self.assertTrue(a["abv6"])
        self.assertEqual({a["arm_id"]: (bool(a.get("v5u")), a["v6q"], a["v6p"]) for a in Q.EXP_AB_C1_V6_ARMS},
                         {"V5U": (True, False, False), "V6Q": (True, True, False), "V6P": (True, False, True),
                          "V6QP": (True, True, True), "V6Q0": (False, True, False)})
        refs = Q.EXP_AB_C1_V6_REFERENCES
        self.assertEqual((refs["UX_V2_C1on"]["netEur"], refs["UX_V2_C1on"]["closedCycles"], refs["UX_V2_C1on"]["positiveMonths"]),
                         (54.03349045968328, 151, 6))
        self.assertEqual((refs["V5U"]["netEur"], refs["V5U"]["closedCycles"], refs["V5U"]["positiveMonths"]), (25.339899724970596, 160, 8))
        self.assertEqual(Q.EXP_AB_C1_V6_FX4_CONTROL_NET_EUR, 62.776014862)
        self.assertEqual(Q.EXP_AB_C1_V6_FX4, ("EURJPY", "EURUSD", "GBPUSD", "USDJPY"))
        self.assertEqual(Q.EXP_AB_C1_V6_POOL_CONFIG, {"minObservationsForDemote": 10.0, "demoteZ": 1.0, "readmitMinMeanNetBps": 0.0, "demotedCooldownBarsH1": 48})

    def test_cli_and_cfg_wiring(self):
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        for k in (KQ, KP, KT):
            self.assertIn('cfg_payload["%s"] = True' % k, src)
        for flag in ("--exp-ab-c1-v6-passive-telemetry", "--exp-ab-v6-hard-class-demotion", "--exp-ab-v6-headroom-reservation"):
            self.assertIn('"%s"' % flag, src)
        orch = (ROOT / "research" / "track_c_dev_exp_q1_attribution.py").read_text()
        for flag in ("--exp-ab-c1-v6-passive-telemetry", "--exp-ab-v6-hard-class-demotion", "--exp-ab-v6-headroom-reservation", "--exp-ab-c1-v6"):
            self.assertIn('"%s"' % flag, orch)
        cs = (ROOT / "research" / "wave2eval" / "ExpAbV6.cs").read_text()
        for k in (KQ, KP, KT, "REJECT_V6_HARD_CLASS_DEMOTION", "REJECT_V6_HEADROOM_RESERVATION", "EXP_AB_V6_RELAXATION_DETECTED"):
            self.assertIn('"%s"' % k, cs)

    def test_program_cs_lint(self):
        ok = ("@@ -1 +1,2 @@\n+abFlags.ObserveV6MinLotWcl(s.Symbol, s.FamilyId, s.Timeframe, t, minLotWclEur, closeTime); // EXP-AB+C1 V6 Factor P: "
              "causal min-lot WCL of the candidate tuple (identity unless V6 is on)\n")
        self.assertEqual(LINT.lint(ok), [])
        for bad in ("@@ -1 +1,2 @@\n+abFlags.ObserveV6MinLotWcl(s.Symbol, s.FamilyId, s.Timeframe, t, minLotWclEur, closeTime); positions.Clear();\n",
                    "@@ -1 +1,2 @@\n+if (abFlags.RejectV6Headroom(decision, s.Symbol, s.FamilyId, s.Timeframe, t, closeTime)) { decision = decision with { Admitted = true }; }\n"):
            self.assertTrue(LINT.lint(bad))
        if _has_ref(BASE_REF):
            diff = subprocess.run(["git", "-C", str(ROOT), "diff", "-U0", BASE_REF, "--", "research/wave2eval/Program.cs"],
                                  capture_output=True, text=True, check=True).stdout
            self.assertEqual(LINT.lint(diff), [])
            self.assertEqual(len([x for x in diff.splitlines() if x.startswith("+") and not x.startswith("+++")]), 2)
            self.assertEqual(len([x for x in diff.splitlines() if x.startswith("-") and not x.startswith("---")]), 0)

    def test_src_and_owner_spec_untouched(self):
        if not _has_ref(BASE_REF):
            self.skipTest("baseline ref unavailable")
        d = subprocess.run(["git", "-C", str(ROOT), "diff", BASE_REF, "--", "src/", "docs/OWNER_SPEC.md"], capture_output=True, text=True, check=True).stdout
        self.assertEqual(d, "")


def _tel(q=True, p=False, u=True):
    s = V5T.V5ReadingGuards._tel(None, u, False)
    if not u:
        s["expAb"].pop("v5")
    s["expAb"]["v6"] = {
        "scope": "DEV_WAVE2EVAL_ONLY", "replayCloudParityClaimed": False, "passiveTelemetry": True,
        "factorQ_hardClassDemotion": q, "factorP_headroomReservation": p, "factorU_signalOnlyClassBase": u, "factorR_remainderBreakEven": False,
        "poolConfig": {"minObservationsForDemote": 10.0, "demoteZ": 1.0, "readmitMinMeanNetBps": 0.0, "demotedCooldownBarsH1": 48,
                       "decayLambda": 0.975, "preregisteredCoreDefaults": True, "newNumericParameters": 0},
        "factorQ": {"mode": "APPLIED" if q else "COUNTERFACTUAL", "rejectApplied": 5 if q else 0, "unmappedRejectApplied": 0,
                    "wouldRejectCounterfactual": 0 if q else 5, "tuplesEverDemoted": ["CLASS:index_asia|PISTAB_B2_VOLREGIME|H24"],
                    "demotedTuplesAtEnd": 1, "rejectsByTupleMonth": {}},
        "factorP": {"mode": "APPLIED" if p else "COUNTERFACTUAL", "rejectApplied": 3 if p else 0, "wouldRejectCounterfactual": 0 if p else 3,
                    "inactiveNoPriorityTuple": 0, "inactiveNoReserveObserved": 0, "exemptPriorityTuple": 2, "priorityTupleByMonth": {},
                    "rejectsByTupleMonth": {}},
        "zeroRelaxationWitness": {"checks": 100, "violations": 0}, "v6ZeroRelaxationViolations": 0,
        "sizingLayerRelaxed": False, "sizingInvariants": [dict(SIZING_OK)] if u else [], "protectionsChanged": False}
    return s


class V6ReadingGuards(unittest.TestCase):
    """Anti-mutation of the reading's per-arm guards on a well-formed synthetic telemetry block."""
    ARMS = {a["arm_id"]: a for a in Q.EXP_AB_C1_V6_ARMS}

    def test_well_formed_accepted(self):
        for aid, (q, p, u) in {"V5U": (False, False, True), "V6Q": (True, False, True), "V6P": (False, True, True),
                               "V6QP": (True, True, True), "V6Q0": (True, False, False)}.items():
            with self.subTest(aid=aid):
                self.assertIsInstance(Q._v6_check_arm(aid, self.ARMS[aid], _tel(q, p, u), False), dict)
        ctrl = _tel()
        ctrl["expAb"].pop("v5")
        ctrl["expAb"].pop("v6")
        self.assertIsInstance(Q._v6_check_arm("UX_V2_C1on", None, ctrl, False), dict)

    def test_mutations_rejected(self):
        def mut(fn, aid="V6QP", q=True, p=True, u=True, osc=False):
            s = _tel(q, p, u)
            fn(s)
            with self.assertRaises(SystemExit) as cm:
                Q._v6_check_arm(aid, self.ARMS.get(aid), s, osc)
            code = str(cm.exception.code)
            self.assertTrue(code.startswith("MXM_EXP_AB_C1_V6_"), code)
            return code

        v6 = lambda **kw: (lambda s: s["expAb"]["v6"].update(**kw))
        sz = lambda **kw: (lambda s: s["expAb"]["v6"]["sizingInvariants"][0].update(**kw))
        self.assertIn("CONTROL_V6_LEAK", mut(lambda s: s["expAb"].pop("v5"), aid="UX_V2_C1on"))
        self.assertIn("V6_RELAXATION_DETECTED", mut(v6(v6ZeroRelaxationViolations=1)))
        self.assertIn("V6_RELAXATION_DETECTED", mut(lambda s: s["expAb"]["v6"]["zeroRelaxationWitness"].update(violations=2)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(v6(sizingLayerRelaxed=True)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(sz(gapFloor=0.020)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(sz(gapFloorWave2Eval=0.025)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(sz(expC1AlwaysFloor=False)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(sz(spreadCapClass="IndexCfd")))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(sz(sizingAssetClass="fx")))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(sz(identicalToControl=False)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(lambda s: s["expAb"]["v6"]["sizingInvariants"].pop()))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(lambda s: s["expAb"]["v5"]["classMap"]["applied"][0].update(gapFloor=0.020)))  # V5 guard, V6 prefix
        self.assertIn("FACTOR_Q_LEAK", mut(lambda s: s["expAb"]["v6"]["factorQ"].update(rejectApplied=1), aid="V6P", q=False, p=True))
        self.assertIn("FACTOR_Q_LEAK", mut(lambda s: s["expAb"]["v6"]["factorQ"].update(mode="COUNTERFACTUAL")))
        self.assertIn("FACTOR_P_LEAK", mut(lambda s: s["expAb"]["v6"]["factorP"].update(rejectApplied=1), aid="V6Q", q=True, p=False))
        self.assertIn("FACTOR_P_LEAK", mut(lambda s: s["expAb"]["v6"]["factorP"].update(mode="COUNTERFACTUAL")))
        self.assertIn("FACTOR_NOT_ISOLATED", mut(v6(factorR_remainderBreakEven=True)))
        self.assertIn("FACTOR_NOT_ISOLATED", mut(v6(factorU_signalOnlyClassBase=False)))
        self.assertIn("FACTOR_NOT_ISOLATED", mut(v6(factorQ_hardClassDemotion=False)))
        self.assertIn("POOL_CONFIG_NOT_PREREGISTERED", mut(lambda s: s["expAb"]["v6"]["poolConfig"].update(demoteZ=0.5)))
        self.assertIn("POOL_CONFIG_NOT_PREREGISTERED", mut(lambda s: s["expAb"]["v6"]["poolConfig"].update(newNumericParameters=1)))
        self.assertIn("PROTECTION_CHANGED", mut(v6(protectionsChanged=True)))
        self.assertIn("PROTECTION_CHANGED", mut(lambda s: None, osc=True))
        self.assertIn("SCOPE_NOT_DEV_WAVE2EVAL_ONLY", mut(v6(replayCloudParityClaimed=True)))
        self.assertIn("TELEMETRY_MISSING", mut(lambda s: s["expAb"]["v6"].pop("factorP")))
        self.assertIn("V3_V4_FACTOR_LEAK", mut(lambda s: s["expAb"].update(v4={})))
        self.assertIn("FACTOR_R_LEAK", mut(lambda s: s["expAb"]["v5"]["remainderBreakEven"].update(applied=2)))


def _gates(**over):
    """Synthetic aggregates for one variant that pass every preregistered gate; 'over' mutates a single input."""
    months = {"2024-%02d" % m: 3.0 for m in (10, 11, 12)}
    months.update({"2025-%02d" % m: 2.0 for m in range(1, 10)})
    a = {"netEur_NET": 70.0, "grossMidEur_BRUT": 90.0, "costsSpreadCommissionSlippageEur": 20.0, "ddExactA": 0.05, "ddEnvelopeB": 0.06,
         "ddBreachEventsAtOrAbove30Pct": 0, "floorGuardEvents": 0, "inactiveMonths": 0, "closedCycles": 150,
         "hard21": {"weeksWithAtLeast21ClosedCycles": 0, "all_eligible_weeks_ge_21": False}, "stopPlusStopGapNetEur": -60.0}
    c = {"netEur_NET": 54.03349045968328, "ddEnvelopeB": 0.0653704954968994, "floorGuardEvents": 1, "closedCycles": 151,
         "hard21": {"weeksWithAtLeast21ClosedCycles": 0, "all_eligible_weeks_ge_21": False}}
    unc = {"ciValid": True, "ci95BlockBootstrap48h": [0.01, 0.9], "ciBonferroni9833BlockBootstrap48h": [0.005, 1.0], "blocks48h": 60}
    per = {"EURUSD": {"cycles": 10, "netEur_NET": 30.0}, "USDJPY": {"cycles": 10, "netEur_NET": 30.0}, "ETHUSD": {"cycles": 5, "netEur_NET": 10.0}}
    cls = {"fx|PISTAB_B2_VOLREGIME": {"2024-10..12": 5.0, "2025-01..09": 4.0}, "crypto|PISTAB_B1_LEADLAG": {"2024-10..12": 1.0, "2025-01..09": 1.0}}
    kw = dict(vid="V6QP", arm=dict(V6ReadingGuards.ARMS["V6QP"]), a=a, c=c, months=months, c_seg={"2024-10..12": 37.33, "2025-01..09": 16.70},
              unc=unc, holm_rej=True, per_symbol=per, t6=_tel(True, True)["expAb"]["v6"], tel_arm={"protectionMismatches": []},
              fx4_v={"netEur_NET": 63.0, "nieuMinLotWclRejects": 1000}, fx4_c={"netEur_NET": 62.776014862, "nieuMinLotWclRejects": 300},
              fx4_base={"netEur_NET": 22.78, "nieuMinLotWclRejects": 3434}, cls_seg=cls, p0=True, run_valid=True,
              owner_spec_changed=False, oos_rows=0, unknown_family=0)
    for k, v in over.items():
        if callable(v):
            v(kw)
        else:
            kw[k] = v
    return Q._v6_variant_gates(**kw)


def _a(**kw):
    return lambda d: d.update(a=dict(d["a"], **kw))


class V6Gates(unittest.TestCase):
    def test_all_pass_reference(self):
        g, k = _gates()
        self.assertTrue(g["allPreregisteredGatesPassed"], json.dumps(g, default=str)[:2000])
        self.assertFalse(k["variantRejected"])
        self.assertTrue(g["mechanism"]["present"])
        self.assertTrue(g["P8_protections_oos_family"]["passed"])

    def test_fx4_anti_cannibalisation(self):
        g, _ = _gates(fx4_v={"netEur_NET": 62.77, "nieuMinLotWclRejects": 1000})
        self.assertFalse(g["P6_robustness"]["antiCannibalisationFx4AtLeastControl"])
        self.assertFalse(g["allPreregisteredGatesPassed"])
        g2, _ = _gates(fx4_v={"netEur_NET": 62.776014862, "nieuMinLotWclRejects": 1000})
        self.assertTrue(g2["P6_robustness"]["antiCannibalisationFx4AtLeastControl"])
        self.assertTrue(g2["allPreregisteredGatesPassed"])

    def test_gate_mutants(self):
        cases = {
            "P1": _a(netEur_NET=54.0),
            "P1_gross": _a(grossMidEur_BRUT=19.0),
            "P2_ddAboveControl": _a(ddEnvelopeB=0.07, ddExactA=0.06),
            "P2_floorGuard": _a(floorGuardEvents=2),
            "P2_breach": _a(ddBreachEventsAtOrAbove30Pct=1),
            "P3_months": lambda d: d.update(months=dict(d["months"], **{"2025-0%d" % m: -1.0 for m in range(1, 5)})),
            "P3_inactive": _a(inactiveMonths=1),
            "P4_holm": lambda d: d.update(holm_rej=False),
            "P4_ci": lambda d: d.update(unc=dict(d["unc"], ci95BlockBootstrap48h=[-0.1, 0.9])),
            "P4_bonferroni": lambda d: d.update(unc=dict(d["unc"], ciBonferroni9833BlockBootstrap48h=[-0.1, 1.0])),
            "P6_stop": _a(stopPlusStopGapNetEur=-101.0),
            "P7_class": lambda d: d.update(cls_seg={"fx|PISTAB_B2_VOLREGIME": {"2024-10..12": 5.0, "2025-01..09": -1.0},
                                                    "crypto|PISTAB_B1_LEADLAG": {"2024-10..12": 1.0, "2025-01..09": 1.0}}),
            "P8_witness": lambda d: d.update(t6=dict(d["t6"], v6ZeroRelaxationViolations=1)),
            "P8_sizing": lambda d: d.update(t6=dict(d["t6"], sizingLayerRelaxed=True)),
            "P8_oos": lambda d: d.update(oos_rows=1),
            "P8_unknown_family": lambda d: d.update(unknown_family=1),
            "P8_owner_spec": lambda d: d.update(owner_spec_changed=True),
            "run_invalid": lambda d: d.update(run_valid=False),
        }
        for name, fn in cases.items():
            with self.subTest(name=name):
                g, _ = _gates(x=fn)
                self.assertFalse(g["allPreregisteredGatesPassed"], name)

    def test_kill_switches(self):
        t6 = _tel(True, True)["expAb"]["v6"]
        q_off = copy.deepcopy(t6)
        q_off["factorQ"].update(rejectApplied=0, unmappedRejectApplied=0)
        p_off = copy.deepcopy(t6)
        p_off["factorP"].update(rejectApplied=0)
        bad = {
            "variantRejected_KS1_stopPlusStopGapBelowMinus100Eur": _a(stopPlusStopGapNetEur=-100.01),
            "variantRejected_KS2_ddAtOrAbove30PctOrAboveControl": _a(ddEnvelopeB=0.0654, ddExactA=0.06),
            "variantRejected_KS3_belowControl": _a(netEur_NET=54.0),
            "variantRejected_KS4_mechanismAbsent": lambda d: d.update(t6=q_off),
            "variantRejected_KS5_net2025NotAbove0": lambda d: d.update(months=dict(d["months"], **{"2025-0%d" % m: -0.5 for m in range(1, 10)})),
            "variantRejected_KS6_protectionOrWitness": lambda d: d.update(t6=dict(d["t6"], v6ZeroRelaxationViolations=1)),
            "variantRejected_KS7_p0Failed": lambda d: d.update(p0=False),
        }
        for key, fn in bad.items():
            with self.subTest(key=key):
                _, k = _gates(x=fn)
                self.assertTrue(k[key], key)
                self.assertTrue(k["variantRejected"])
        _, kp = _gates(x=lambda d: d.update(t6=p_off))
        self.assertTrue(kp["variantRejected_KS4_mechanismAbsent"])  # P arm with 0 Factor P rejections
        _, kn = _gates(fx4_v={"netEur_NET": 63.0, "nieuMinLotWclRejects": 3434})
        self.assertTrue(kn["variantRejected_KS4_mechanismAbsent"])  # FX4 NIEU not below V5U
        _, k30 = _gates(x=_a(ddEnvelopeB=0.30, ddExactA=0.05))
        self.assertTrue(k30["variantRejected_KS2_ddAtOrAbove30PctOrAboveControl"])

    def test_holm_m3(self):
        h = Q._v3_holm({"V6Q": 0.01, "V6P": 0.02, "V6QP": 0.2}, Q.EXP_AB_C1_V6_ALPHA)
        self.assertEqual(h["m"], 3)
        self.assertEqual(h["rejected"], {"V6Q": True, "V6P": True, "V6QP": False})
        h2 = Q._v3_holm({"V6Q": 0.02, "V6P": 0.02, "V6QP": 0.02}, Q.EXP_AB_C1_V6_ALPHA)
        self.assertEqual(h2["rejected"], {"V6P": False, "V6Q": False, "V6QP": False})  # 0.02 > 0.05/3 at step 1
        h3 = Q._v3_holm({"V6Q": None, "V6P": 0.001, "V6QP": 0.02}, Q.EXP_AB_C1_V6_ALPHA)
        self.assertEqual(h3["rejected"], {"V6P": True, "V6QP": True, "V6Q": False})


class NativeV6(unittest.TestCase):
    assert_same = V.NativeByteIdentity.assert_same
    run_native = V5T.NativeV5.run_native
    ns = staticmethod(V5T.NativeV5.ns)

    @classmethod
    def setUpClass(cls):
        prev = V5T.BASE_REF
        V5T.BASE_REF = BASE_REF  # same synthetic data / renamed dataset as V5; the baseline dll is main c2fdf9ff (V5 merged)
        try:
            V5T.NativeV5.setUpClass.__func__(cls)
        finally:
            V5T.BASE_REF = prev

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def test_default_off_byte_identical_to_main_c2fdf9ff(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "v6base", {})
            for name, flags in (("absent", {}), ("false", {KQ: False, KP: False, KT: False})):
                with self.subTest(mode=mode, name=name):
                    self.assert_same(base, self.run_native(self.dll, mode, "v6" + name, flags), (mode, name))

    def test_ux_and_v5u_flag_sets_identical_to_main_and_v6_telemetry_decision_neutral(self):
        mode = MODES[0]
        for data, flags in (("orig", UX_FLAGS), ("renamed", UX_FLAGS), ("renamed", dict(UX_FLAGS, **{KU: True}))):
            tag = data + ("-u" if KU in flags else "")
            with self.subTest(tag=tag):
                base = self.run_native(self.base_dll, mode, "v6-base-" + tag, flags, data)
                off = self.run_native(self.dll, mode, "v6-off-" + tag, dict(flags, **{KQ: False, KP: False, KT: False}), data)
                tel = self.run_native(self.dll, mode, "v6-tel-" + tag, dict(flags, **{KT: True}), data)
                self.assert_same(base, off, ("v6-ux", tag))
                self.assertNotIn("v6", self.ns(off)["expAb"])
                self.assert_same(off, tel, ("v6-tel", tag), strip=("v6",))
                v6 = self.ns(tel)["expAb"]["v6"]
                self.assertEqual((v6["factorQ"]["mode"], v6["factorP"]["mode"]), ("COUNTERFACTUAL", "COUNTERFACTUAL"))
                self.assertEqual((v6["factorQ"]["rejectApplied"], v6["factorP"]["rejectApplied"]), (0, 0))
                self.assertEqual(v6["v6ZeroRelaxationViolations"], 0)
                self.assertIs(v6["sizingLayerRelaxed"], False)
                self.assertIs(v6["replayCloudParityClaimed"], False)
                self.assertEqual(v6["scope"], "DEV_WAVE2EVAL_ONLY")
                self.assertIs(v6["poolConfig"]["preregisteredCoreDefaults"], True)
                self.assertEqual(v6["poolConfig"]["newNumericParameters"], 0)

    def test_factor_q_p_qp_native_zero_relaxation(self):
        mode = MODES[0]
        base = dict(UX_FLAGS, **{KU: True})
        runs = {name: self.run_native(self.dll, mode, "v6-" + name, dict(base, **f), "renamed")
                for name, f in (("V6Q", {KQ: True}), ("V6P", {KP: True}), ("V6QP", {KQ: True, KP: True}))}
        runs["V6Q0"] = self.run_native(self.dll, mode, "v6-Q0", dict(UX_FLAGS, **{KQ: True}), "orig")
        for name, r in runs.items():
            with self.subTest(arm=name):
                self.assertEqual(r["rc"], 0, r["log"])
                v6 = self.ns(r)["expAb"]["v6"]
                print("V6_NATIVE", name, "Q", v6["factorQ"]["rejectApplied"], v6["factorQ"]["wouldRejectCounterfactual"],
                      "P", v6["factorP"]["rejectApplied"], v6["factorP"]["wouldRejectCounterfactual"],
                      "witnessChecks", v6["zeroRelaxationWitness"]["checks"])
                self.assertEqual(v6["v6ZeroRelaxationViolations"], 0)
                self.assertEqual(v6["zeroRelaxationWitness"]["violations"], 0)
                self.assertIs(v6["sizingLayerRelaxed"], False)
                self.assertIs(v6["protectionsChanged"], False)
                self.assertEqual(v6["factorQ"]["mode"] == "APPLIED", name in ("V6Q", "V6QP", "V6Q0"))
                self.assertEqual(v6["factorP"]["mode"] == "APPLIED", name in ("V6P", "V6QP"))
                if name not in ("V6Q", "V6QP", "V6Q0"):
                    self.assertEqual(v6["factorQ"]["rejectApplied"], 0)
                if name not in ("V6P", "V6QP"):
                    self.assertEqual(v6["factorP"]["rejectApplied"], 0)
                self.assertEqual(len(v6["sizingInvariants"]), 0 if name == "V6Q0" else 1)  # the renamed AUDUSD (Factor U symbol)

    def test_native_selftest_v6_witnesses(self):
        p = subprocess.run([_dotnet(), str(self.dll), "--selftest"], capture_output=True, text=True)
        lines = p.stdout.splitlines()
        self.assertEqual(p.returncode, 0, p.stdout[-2000:] + p.stderr[-1500:])
        self.assertIn("SELFTEST_ALL_PASS", lines)
        self.assertFalse([x for x in lines if x.startswith("FAIL")])
        for name in ("EXPABC1V6_W2E_DEFAULT_OFF_IDENTITY_AND_INVALID_FLAGS_FAIL_CLOSED", "EXPABC1V6_W2E_FACTOR_Q_HARD_DEMOTION_ONLY_ADDS_REJECTIONS",
                     "EXPABC1V6_W2E_FACTOR_Q_USES_SIGNAL_ONLY_CLASS_ON_V5U_BASE", "EXPABC1V6_W2E_FACTOR_P_HEADROOM_RESERVATION_REJECTS_NON_FX_NOT_FX",
                     "EXPABC1V6_W2E_ZERO_RELAXATION_WITNESS_CATCHES_MUTANTS", "EXPABC1V6_W2E_SIZING_LAYER_NOT_RELAXED_ALL_9"):
            self.assertTrue(any(name in x and x.startswith("PASS") for x in lines), name)

    def test_invalid_flags_fail_closed(self):
        cases = [({KQ: "true", "expAbPistaBSignalEngine": True}, "INPUT_EXP_AB_V6_HARD_CLASS_DEMOTION_FLAG_INVALID"),
                 ({KP: 1, "expAbPistaBSignalEngine": True}, "INPUT_EXP_AB_V6_HEADROOM_RESERVATION_FLAG_INVALID"),
                 ({KT: "yes"}, "INPUT_EXP_AB_C1_V6_FLAG_INVALID"),
                 ({KQ: True}, "INPUT_EXP_AB_V6_REQUIRES_PISTA_B"),
                 ({KP: True}, "INPUT_EXP_AB_V6_REQUIRES_PISTA_B"),
                 (dict(UX_FLAGS, **{KQ: True, "expAbV3ClassFamilyHorizonPooling": True}), "INPUT_EXP_AB_V6_EXCLUDES_V3_V4_FACTORS"),
                 (dict(UX_FLAGS, **{KP: True, "expAbV4RejectVolCapClippedEntries": True}), "INPUT_EXP_AB_V6_EXCLUDES_V3_V4_FACTORS"),
                 (dict(UX_FLAGS, **{KQ: True, KR: True}), "INPUT_EXP_AB_V6_EXCLUDES_V5_FACTOR_R")]
        for i, (flags, code) in enumerate(cases):
            with self.subTest(code=code, i=i):
                r = self.run_native(self.dll, MODES[0], "v6bad%d" % i, flags)
                self.assertNotEqual(r["rc"], 0)
                self.assertIn(code, r["log"])


if __name__ == "__main__":
    unittest.main()
