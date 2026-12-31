"""EXP-AB+C1 V5 2x2 (Ed. 60 causal synthesis of 51965779554 + 51958373101; scope DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false):
workflow opt-in default OFF (requires exp_universe_supplement_dev, exclusive with exp_ab_2x2 / exp_ab_c1_combined / exp_ab_c1_v3 /
exp_ab_c1_v4 / exp_ed60_forensic), orchestrator arms + fail-closed reading guards, Program.cs structural lint, native default-OFF byte
identity vs main 34261d40 (PR #1294 merged), V5 telemetry decision neutrality on the UX_V2_C1on flag set, Factor U root cause (an
unknown-class supplement symbol is silenced by the fail-closed B2 confirmation; the ex-ante class restores exactly the emissions of the
same series under its known class), Factor U fail-closed guards, Factor R counters / identity when it never applies, invalid flags.

SYNTHETIC only. No Dev/OOS market data, no sealed files, no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_c1_v5 -v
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

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_ab_c1_v1v2 as V  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import expq1_diff_lint as LINT  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, DAYS  # noqa: E402

WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_AB_C1_V5_BASELINE_REF", "34261d40b3d9117d8685253b24943560949aef00")  # main after PR #1294 (ED60)
KU, KR, KT = "expAbV5ClassMapCompletion", "expAbV5RemainderBreakEven", "expAbC1V5PassiveTelemetry"
UX_FLAGS = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
            "expAbC1V1V2PassiveTelemetry": True, "expAbPistaATimeStopMode": "AdverseOnly"}
SUPP_UX = "50680886349,50712703160,50712722422,51848628701,51803493962"
UX_ON = {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true", "IN_EXP_AB_C1_V1V2": "true", "IN_SUPP_RUN_IDS": SUPP_UX}
RENAMED_FROM, RENAMED_TO = "GBPUSD", "AUDUSD"
# Audit R1 MAJOR-1 option (a): sizing-layer witness of one Factor U symbol (identical to the "unknown" control)
V5_SIZING_OK = {"symbol": "AUDUSD", "fromAssetClass": "unknown", "toAssetClass": "fx", "signalAssetClass": "fx",
                "sizingAssetClass": "unknown", "gapFloor": 0.030, "gapFloorWave2Eval": 0.030, "expC1AlwaysFloor": True,
                "expC1ClassFloor": 0.030, "spreadCapClass": "FxMajor", "spreadCapClassControl": "FxMajor"}
V5_FACTOR_U_SYMBOLS = ("AUDUSD", "AUS200", "GER40", "NAS100", "NZDJPY", "NZDUSD", "UK100", "US30", "USDCAD")


def _has_ref(ref):
    return subprocess.run(["git", "-C", str(ROOT), "rev-parse", "--verify", "-q", ref + "^{commit}"], capture_output=True).returncode == 0


class V5Workflow(unittest.TestCase):
    def test_input_default_false(self):
        block = WF.read_text().split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        m = re.search(r"\n      exp_ab_c1_v5:\n(?:        .*\n)*", "\n" + block + "\n")
        self.assertIsNotNone(m)
        self.assertIn("        type: boolean\n", m.group(0))
        self.assertIn("        default: false\n", m.group(0))
        self.assertLessEqual(len(re.findall(r"(?m)^      [a-z0-9_]+:\s*$", block)), 25)  # GitHub workflow_dispatch input limit

    def test_default_plan_byte_identical(self):
        for base in ({}, UX_ON):
            outs = []
            for over in ({}, {"IN_EXP_AB_C1_V5": "false"}, {"IN_EXP_AB_C1_V5": ""}):
                p, o = DP._plan(dict(base, **over))
                self.assertEqual(p.returncode, 0, p.stderr)
                outs.append(o.split("plan=", 1)[1])
            self.assertEqual(outs[0], outs[1])
            self.assertEqual(outs[0], outs[2])
            self.assertNotIn("expAbC1V5", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = DP._plan(dict(UX_ON, IN_EXP_AB_C1_V5="true"))
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["expAbC1V5"], True)
        self.assertIs(plan["expUniverseSupplementDev"], True)
        for k in ("expAbC1V4", "expAbC1V3", "expAb2x2", "expAbC1Combined", "expEd60Forensic"):
            self.assertNotIn(k, plan)
        cases = [(dict(UX_ON, IN_EXP_AB_C1_V5="true", IN_WINDOW="annual_2025_2026"), None),
                 ({"IN_EXP_AB_C1_V5": "true"}, "MXM_RESEARCH_EXP_AB_C1_V5_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV"),
                 ({"IN_EXP_AB_C1_V5": "true", "IN_EXP_AB_C1_V1V2": "true"}, "MXM_RESEARCH_EXP_AB_C1_V5_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV"),
                 (dict(UX_ON, IN_EXP_AB_C1_V5="yes"), "MXM_RESEARCH_EXP_AB_C1_V5_INVALID")]
        for env in ("IN_EXP_AB_2X2", "IN_EXP_AB_C1_COMBINED", "IN_EXP_AB_C1_V3", "IN_EXP_AB_C1_V4", "IN_EXP_ED60_FORENSIC"):
            cases.append((dict(UX_ON, IN_EXP_AB_C1_V5="true", **{env: "true"}), None))  # rejected by V5 or an earlier exclusivity check
        for over, code in cases:
            with self.subTest(over=over):
                p, o = DP._plan(over)
                self.assertNotEqual(p.returncode, 0)
                if code:
                    self.assertIn(code, p.stderr + p.stdout + o)

    def test_excludes_warmup_prefix(self):
        p, o = DP._plan(dict(UX_ON, IN_EXP_AB_C1_V5="true", IN_EXP_DEV_WARMUP_PREFIX_ENABLED="true", IN_WARMUP_PREFIX_DEV_RUN_IDS="123"))
        self.assertNotEqual(p.returncode, 0)
        self.assertIn("MXM_RESEARCH_EXP_AB_C1_V5_EXCLUDES_WARMUP_PREFIX", p.stderr + p.stdout + o)
        self.assertIn('raise SystemExit("MXM_EXP_AB_C1_V5_EXCLUDES_WARMUP_PREFIX")', (ROOT / "research" / "track_c_dev_exp_q1_attribution.py").read_text())

    def test_prior_opt_ins_unchanged_by_v5_false(self):
        for over in ({"IN_EXP_AB_C1_V4": "true"}, {"IN_EXP_AB_C1_V3": "true"}, UX_ON, {"IN_EXP_ED60_FORENSIC": "true"},
                     {"IN_EXP_AB_2X2": "true"}, {"IN_EXP_AB_C1_COMBINED": "true"}, {"IN_EXP_AB_C1_V1V2": "true"}):
            with self.subTest(over=over):
                a, oa = DP._plan(over)
                b, ob = DP._plan(dict(over, IN_EXP_AB_C1_V5="false"))
                self.assertEqual((a.returncode, oa), (b.returncode, ob))
                self.assertNotIn("MXM_RESEARCH_EXP_AB_C1_V5", a.stderr + a.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("          IN_EXP_AB_C1_V5: ${{ inputs.exp_ab_c1_v5 }}\n", t)
        self.assertIn('+ (["--exp-ab-c1-v5"] if plan.get("expAbC1V5") is True else [])', t)
        self.assertIn("if exp_ab_v5 and (exp_ab or exp_ab_c1 or exp_ab_v3 or exp_ab_v4 or exp_ed60):", t)
        self.assertIn("if exp_ab_v5 and not exp_ux:", t)
        self.assertEqual(t.count(DP.PROFILE), 27)


class V5Orchestrator(unittest.TestCase):
    def test_run_native_arms_requirements_and_exclusivity(self):
        tmp = Path(tempfile.mkdtemp(prefix="v5-x-"))
        try:
            for kw in ("exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v3", "exp_ab_c1_v4", "exp_ed60_forensic"):
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", exp_ab_c1_v5=True, exp_universe_supplement_dev=True, exp_ab_c1_v1v2=True, **{kw: True})
                self.assertEqual(str(cm.exception.code), "MXM_EXP_AB_C1_V5_EXCLUDES_PRIOR_EXP_AB_AND_ED60_OPT_INS")
            for kw in ({}, {"exp_ab_c1_v1v2": True}, {"exp_universe_supplement_dev": True}):
                with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                    Q.run_native_arms(tmp, tmp / "o", exp_ab_c1_v5=True, **kw)
                self.assertEqual(str(cm.exception.code), "MXM_EXP_AB_C1_V5_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV")
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_arms_preregistered(self):
        self.assertEqual([a["arm_id"] for a in Q.EXP_AB_C1_V5_ARMS], ["V5U", "V5R", "V5UR"])
        self.assertEqual(Q.EXP_AB_C1_V5_VARIANTS, ("V5U", "V5R", "V5UR"))
        ux = Q.EXP_UX_ARMS[0]
        for a in Q.EXP_AB_C1_V5_ARMS:
            self.assertTrue(a["abv5"] and a["universeSupplement"] and a["aba"] and a["abb"] and a["abv"] and a["c1"])
            for k in ("v3a", "v3b", "v4p", "v4g", "abv3", "abv4", "ed60"):
                self.assertFalse(a.get(k, False), (a["arm_id"], k))
            self.assertEqual({k: v for k, v in a.items() if k not in ("arm_id", "abv5", "v5u", "v5r", "role")},
                             {k: v for k, v in ux.items() if k not in ("arm_id", "role")})
            self.assertEqual(Q._arm_private_files(a), Q._arm_private_files(ux))
        self.assertEqual({a["arm_id"]: (a["v5u"], a["v5r"]) for a in Q.EXP_AB_C1_V5_ARMS},
                         {"V5U": (True, False), "V5R": (False, True), "V5UR": (True, True)})
        ref = Q.EXP_AB_C1_V5_CONTROL_REFERENCE
        self.assertEqual((ref["runId"], ref["arm"], ref["netEur"], ref["closedCycles"], ref["positiveMonths"]),
                         ("51958373101", "UX_V2_C1on", 54.03349045968328, 151, 6))
        self.assertEqual(Q.EXP_AB_C1_V5_CONTROL, ux["arm_id"])
        self.assertEqual(len(Q.EXP_AB_C1_V5_CLASS_MAP), 9)
        self.assertEqual(set(Q.EXP_AB_C1_V5_FINANCEABLE_FOCUS) | set(Q.EXP_AB_C1_V5_UNFINANCEABLE), set(Q.EXP_AB_C1_V5_SUPPLEMENT_SYMBOLS))
        # the C# literals and the Python literals are the SAME preregistered map
        cs = (ROOT / "research" / "wave2eval" / "ExpAbV5.cs").read_text()
        body = cs.split("V5ClassMap", 1)[1].split("};", 1)[0]
        lits = re.findall(r'\("([A-Z0-9]+)", "([a-z_]+)", "([A-Z_]+)"\)', body)
        self.assertEqual(tuple(lits), Q.EXP_AB_C1_V5_CLASS_MAP)

    def test_cli_and_cfg_wiring(self):
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        for k in (KU, KR, KT):
            self.assertIn('cfg_payload["%s"] = True' % k, src)
        for flag in ("--exp-ab-c1-v5-passive-telemetry", "--exp-ab-v5-class-map-completion", "--exp-ab-v5-remainder-break-even"):
            self.assertIn('"%s"' % flag, src)
        orch = (ROOT / "research" / "track_c_dev_exp_q1_attribution.py").read_text()
        for flag in ("--exp-ab-c1-v5-passive-telemetry", "--exp-ab-v5-class-map-completion", "--exp-ab-v5-remainder-break-even", "--exp-ab-c1-v5"):
            self.assertIn('"%s"' % flag, orch)

    def test_program_cs_lint(self):
        if _has_ref(BASE_REF):
            self.assertEqual(LINT.lint(LINT.diff_against(ROOT, BASE_REF)), [])
        bad = "@@ -1 +1,2 @@\n+abFlags.ApplyV5ClassMap(terms); positions.Clear();\n"
        self.assertTrue(LINT.lint(bad))
        ok = "@@ -1 +1,2 @@\n+abFlags.ApplyV5ClassMap(terms); // EXP-AB+C1 V5 Factor U: ex-ante class / factor for the unknown-class Dev supplement symbols (identity unless V5 is on)\n"
        self.assertEqual(LINT.lint(ok), [])


class V5ReadingGuards(unittest.TestCase):
    """Anti-mutation of the reading's per-arm guards on a well-formed synthetic telemetry block."""

    def _tel(self, u=True, r=False):
        lits = [{"symbol": s, "assetClass": c, "factor": f} for s, c, f in Q.EXP_AB_C1_V5_CLASS_MAP]
        return {"expAb": {"pistaA": True, "pistaB": True, "passiveTelemetry": True, "combinedPassiveTelemetry": True,
                          "v1v2PassiveTelemetry": True, "pistaATimeStopMode": "AdverseOnly", "scope": "DEV_WAVE2EVAL_ONLY",
                          "replayCloudParityClaimed": False, "riskLimitsChanged": False, "softDemotedRelaxed": False,
                          "xixaBreakerRelaxed": False, "protectionMismatches": [],
                          "pistaAParameters": dict(Q.EXP_AB_PISTA_A_PREREGISTERED),
                          "pistaBParameters": dict(Q.EXP_AB_PISTA_B_PREREGISTERED, preregisteredLiteralsVerified=True),
                          "windowEndUtcMs": Q.OOS_BOUNDARY_MS,
                          "v5": {"scope": "DEV_WAVE2EVAL_ONLY", "replayCloudParityClaimed": False, "passiveTelemetry": True,
                                 "factorU_classMapCompletion": u, "factorR_remainderBreakEven": r,
                                 "classMap": {"literals": lits, "literalsVerified": True, "mode": "APPLIED" if u else "OBSERVED",
                                              "unknownBeforeMap": ["AUDUSD"], "applied": [dict(V5_SIZING_OK)] if u else [],
                                              "unknownAfterMap": 0 if u else 1,
                                              "sizingAssetClassUnchanged": True, "sizingLayerRelaxed": False},
                                 "remainderBreakEven": {"mode": "APPLIED" if r else "COUNTERFACTUAL", "applied": 0}}},
                "expC1ConstraintCleanup": {"enabled": True}}

    def test_well_formed_accepted_and_mutations_rejected(self):
        arm = {"V5U": {"v5u": True, "v5r": False}, "V5R": {"v5u": False, "v5r": True}}
        self.assertIsInstance(Q._v5_check_arm("V5U", arm["V5U"], self._tel(), False), dict)
        self.assertIsInstance(Q._v5_check_arm("V5R", arm["V5R"], self._tel(False, True), False), dict)
        ctrl = self._tel()
        ctrl["expAb"].pop("v5")
        self.assertIsInstance(Q._v5_check_arm("UX_V2_C1on", None, ctrl, False), dict)

        def mut(fn, aid="V5U", u=True, r=False, osc=False):
            s = self._tel(u, r)
            fn(s)
            with self.assertRaises(SystemExit) as cm:
                Q._v5_check_arm(aid, arm.get(aid), s, osc)
            return str(cm.exception.code)

        self.assertIn("CONTROL_V5_LEAK", mut(lambda s: None, aid="UX_V2_C1on"))
        self.assertIn("FACTOR_NOT_ISOLATED", mut(lambda s: s["expAb"]["v5"].update(factorR_remainderBreakEven=True)))
        self.assertIn("CLASS_MAP_NOT_PREREGISTERED", mut(lambda s: s["expAb"]["v5"]["classMap"]["literals"][8].update(factor="USD")))
        self.assertIn("CLASS_MAP_NOT_PREREGISTERED", mut(lambda s: s["expAb"]["v5"]["classMap"].update(literalsVerified=False)))
        self.assertIn("FACTOR_U_NOT_APPLIED", mut(lambda s: s["expAb"]["v5"]["classMap"].update(unknownAfterMap=1)))
        self.assertIn("FACTOR_U_NOT_APPLIED", mut(lambda s: s["expAb"]["v5"]["classMap"].update(applied=[])))
        self.assertIn("FACTOR_U_LEAK", mut(lambda s: s["expAb"]["v5"]["classMap"].update(applied=[{"symbol": "AUDUSD"}]), aid="V5R", u=False, r=True))
        self.assertIn("FACTOR_R_LEAK", mut(lambda s: s["expAb"]["v5"]["remainderBreakEven"].update(applied=3)))
        # Audit R1 MAJOR-1 option (a): any sizing-layer relaxation of a Factor U symbol fails the arm closed
        am = lambda **kw: (lambda s: s["expAb"]["v5"]["classMap"]["applied"][0].update(**kw))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(am(gapFloor=0.020)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(am(gapFloorWave2Eval=0.025)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(am(expC1AlwaysFloor=False)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(am(spreadCapClass="IndexCfd")))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(am(sizingAssetClass="fx")))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(lambda s: s["expAb"]["v5"]["classMap"].update(sizingLayerRelaxed=True)))
        self.assertIn("FACTOR_U_SIZING_RELAXED", mut(lambda s: s["expAb"]["v5"]["classMap"].pop("sizingAssetClassUnchanged")))
        self.assertIn("FACTOR_R_LEAK", mut(lambda s: s["expAb"]["v5"]["remainderBreakEven"].update(mode="COUNTERFACTUAL"), aid="V5R", u=False, r=True))
        self.assertIn("PROTECTION_CHANGED", mut(lambda s: s["expAb"].update(protectionMismatches=["x"])))
        self.assertIn("PROTECTION_CHANGED", mut(lambda s: None, osc=True))
        self.assertIn("PROTECTION_CHANGED", mut(lambda s: s["expAb"].update(xixaBreakerRelaxed=True)))
        self.assertIn("SCOPE_NOT_DEV_WAVE2EVAL_ONLY", mut(lambda s: s["expAb"]["v5"].update(replayCloudParityClaimed=True)))
        self.assertIn("V3_V4_FACTOR_LEAK", mut(lambda s: s["expAb"].update(v4={})))
        self.assertIn("TIME_STOP_MODE_NOT_ISOLATED", mut(lambda s: s["expAb"].update(pistaATimeStopMode="Standard")))
        self.assertIn("EXPC1_FLAG_NOT_ISOLATED", mut(lambda s: s.update(expC1ConstraintCleanup={"enabled": False})))
        self.assertIn("FOREIGN_FLAG_LEAK", mut(lambda s: s.update(expEd60Forensic={})))
        self.assertIn("PARAMETERS_NOT_PREREGISTERED", mut(lambda s: s["expAb"]["pistaAParameters"].update(breakEvenTriggerD0Multiple=0.5)))
        self.assertIn("WINDOW_AFTER_DEV_END", mut(lambda s: s["expAb"].update(windowEndUtcMs=Q.OOS_BOUNDARY_MS + 1)))

    def test_segments_and_emissions_helpers(self):
        seg = Q._v5_segments({"2024-10": 1.0, "2024-11": 2.0, "2024-12": -0.5, "2025-01": 3.0, "2025-09": -1.0})
        self.assertEqual(seg, {"2024-10..12": 2.5, "2025-01..09": 2.0})
        em = Q._v5_emissions({"pistaBCounters": {"bySymbol": [{"symbol": "AUDUSD", "emitted": 4}]}}, ("AUDUSD", "NZDUSD"))
        self.assertEqual(em, {"AUDUSD": 4, "NZDUSD": 0})


class NativeV5(unittest.TestCase):
    assert_same = V.NativeByteIdentity.assert_same

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="v5-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        # renamed dataset: the SAME GBPUSD series under the supplement name AUDUSD with the custody fallback class "unknown"
        # (what infer_asset_class produced for the 9 additional Dev supplement symbols of 51958373101)
        cls.rh1, cls.rm5, cls.rterms = cls.tmp / "r-h1.csv", cls.tmp / "r-m5.csv", cls.tmp / "r-terms.json"
        for src, dst in ((cls.h1, cls.rh1), (cls.m5, cls.rm5)):
            dst.write_text(src.read_text().replace(RENAMED_FROM, RENAMED_TO))
        doc = json.loads(cls.terms.read_text())
        for row in doc["symbols"]:
            if row["symbol"] == RENAMED_FROM:
                row["symbol"] = RENAMED_TO
                row["contract"]["Symbol"] = RENAMED_TO
                row["assetClass"] = "unknown"
                row["factor"] = "UNKNOWN_" + RENAMED_TO
        cls.rterms.write_text(json.dumps(doc))
        # an unknown class outside the preregistered map must fail Factor U closed
        doc2 = json.loads(cls.terms.read_text())
        for row in doc2["symbols"]:
            if row["symbol"] == "XAGUSD":
                row["assetClass"] = "unknown"
        cls.uterms = cls.tmp / "u-terms.json"
        cls.uterms.write_text(json.dumps(doc2))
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

    def run_native(self, dll, mode, name, flags, data="orig"):
        h1, m5, terms = {"orig": (self.h1, self.m5, self.terms), "renamed": (self.rh1, self.rm5, self.rterms),
                         "unmapped": (self.h1, self.m5, self.uterms)}[data]
        out = self.tmp / ("out-%s-%s-%s" % (data, mode, name))
        cfg = self.tmp / ("cfg-%s-%s-%s.json" % (data, mode, name))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        p = subprocess.run([_dotnet(), str(dll), "--h1", str(h1), "--m5", str(m5), "--terms", str(terms),
                            "--config", str(cfg), "--out", str(out)], capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "log": p.stdout[-1500:] + p.stderr[-1500:]}

    @staticmethod
    def ns(r):
        return json.loads((r["out"] / "native_summary.json").read_text())

    @staticmethod
    def emitted(ns, sym):
        return sum(int(x.get("emitted") or 0) for x in ns["expAb"]["pistaBCounters"]["bySymbol"] if x["symbol"] == sym)

    def test_default_off_byte_identical_to_main_34261d40(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "base", {})
            for name, flags in (("absent", {}), ("false", {KU: False, KR: False, KT: False})):
                with self.subTest(mode=mode, name=name):
                    self.assert_same(base, self.run_native(self.dll, mode, name, flags), (mode, name))

    def test_ux_flag_set_identical_to_main_and_v5_telemetry_decision_neutral(self):
        mode = MODES[0]
        for data in ("orig", "renamed"):
            with self.subTest(data=data):
                base = self.run_native(self.base_dll, mode, "ux-base", UX_FLAGS, data)
                off = self.run_native(self.dll, mode, "ux-off", dict(UX_FLAGS, **{KU: False, KR: False, KT: False}), data)
                tel = self.run_native(self.dll, mode, "ux-tel", dict(UX_FLAGS, **{KT: True}), data)
                self.assert_same(base, off, ("ux", data))
                self.assertNotIn("v5", self.ns(off)["expAb"])
                self.assert_same(off, tel, ("ux-tel", data), strip=("v5",))
                v5 = self.ns(tel)["expAb"]["v5"]
                self.assertEqual(v5["classMap"]["mode"], "OBSERVED")
                self.assertEqual(v5["classMap"]["applied"], [])
                self.assertEqual(v5["remainderBreakEven"]["mode"], "COUNTERFACTUAL")
                self.assertEqual(v5["remainderBreakEven"]["applied"], 0)
                self.assertEqual(v5["classMap"]["unknownBeforeMap"], [RENAMED_TO] if data == "renamed" else [])
                self.assertIs(v5["replayCloudParityClaimed"], False)
                self.assertEqual(v5["scope"], "DEV_WAVE2EVAL_ONLY")

    def test_factor_u_root_cause_restores_emissions_of_the_known_class(self):
        mode = MODES[0]
        orig = self.run_native(self.dll, mode, "u-orig", UX_FLAGS, "orig")
        roff = self.run_native(self.dll, mode, "u-roff", UX_FLAGS, "renamed")
        ron = self.run_native(self.dll, mode, "u-ron", dict(UX_FLAGS, **{KU: True}), "renamed")
        for x in (orig, roff, ron):
            self.assertEqual(x["rc"], 0, x["log"])
        no, nf, nn = self.ns(orig), self.ns(roff), self.ns(ron)
        e_orig, e_off, e_on = self.emitted(no, RENAMED_FROM), self.emitted(nf, RENAMED_TO), self.emitted(nn, RENAMED_TO)
        fa_off = nf["expAb"]["pistaBCounters"]["b2RejectedFeedAbsentFailClosed"]
        fa_on = nn["expAb"]["pistaBCounters"]["b2RejectedFeedAbsentFailClosed"]
        cm = nn["expAb"]["v5"]["classMap"]
        print("V5_U_NATIVE emitted orig(GBPUSD fx)", e_orig, "renamed unknown", e_off, "renamed U", e_on,
              "feedAbsent off/on", fa_off, fa_on, "NET orig/off/on", no["netEur"], nf["netEur"], nn["netEur"])
        self.assertEqual(e_off, 0)  # root cause: an unknown class silences B2 (fail-closed confirmation)
        self.assertEqual(e_on, e_orig)  # Factor U restores exactly the emissions of the same series under its known class
        self.assertGreaterEqual(fa_off, fa_on)
        self.assertEqual([a["symbol"] for a in cm["applied"]], [RENAMED_TO])
        self.assertEqual((cm["applied"][0]["toAssetClass"], cm["applied"][0]["toFactor"]), ("fx", "USD"))
        self.assertEqual(cm["unknownAfterMap"], 0)
        self.assertEqual(cm["mode"], "APPLIED")
        # Audit R1 MAJOR-1 option (a): signal-only class; the sizing / WCL / gap layer is EXACTLY the unknown-class control's
        a0 = cm["applied"][0]
        self.assertEqual((a0["signalAssetClass"], a0["sizingAssetClass"]), ("fx", "unknown"))
        self.assertEqual((a0["gapFloor"], a0["gapFloorWave2Eval"], a0["expC1ClassFloor"]), (0.030, 0.030, 0.030))
        self.assertIs(a0["expC1AlwaysFloor"], True)
        self.assertEqual(a0["spreadCapClass"], a0["spreadCapClassControl"])
        self.assertIs(cm["sizingAssetClassUnchanged"], True)
        self.assertIs(cm["sizingLayerRelaxed"], False)
        self.assertEqual(nf["gapReserveFinal"][RENAMED_TO], nn["gapReserveFinal"][RENAMED_TO])  # q99 / CanCross identical to control
        if e_orig == 0:
            self.skipTest("synthetic series produced no B2 event for %s (mechanism covered by the native selftest)" % RENAMED_FROM)

    def test_factor_u_sizing_layer_identical_to_control_all_9_native_selftest(self):
        """Audit R1 MAJOR-1 option (a) witness: for ALL 9 Factor U symbols GapFloor == 0.030, EXP-C1 AlwaysFloor == true and the
        spread-cap class (AUS200 stays FxMinorOrCross) equal the unknown-class control, while Track B Confirm sees the mapped class
        (B2 emits, no FeedAbsent) and the shared factor applies (native Wave2Eval --selftest, same Core functions as the run)."""
        p = subprocess.run([_dotnet(), str(self.dll), "--selftest"], capture_output=True, text=True)
        lines = p.stdout.splitlines()
        self.assertEqual(p.returncode, 0, p.stdout[-2000:] + p.stderr[-1500:])
        self.assertIn("SELFTEST_ALL_PASS", lines)
        self.assertFalse([x for x in lines if x.startswith("FAIL")])
        self.assertIn("PASS EXPABC1V5_W2E_FACTOR_U_SIZING_LAYER_IDENTICAL_TO_CONTROL_ALL_9 ()", lines)
        self.assertEqual(len(V5_FACTOR_U_SYMBOLS), 9)
        self.assertEqual(sorted(V5_FACTOR_U_SYMBOLS), sorted(s for s, _, _ in Q.EXP_AB_C1_V5_CLASS_MAP))

    def test_factor_u_fails_closed_on_unmapped_unknown_class(self):
        r = self.run_native(self.dll, MODES[0], "u-unmapped", dict(UX_FLAGS, **{KU: True}), "unmapped")
        self.assertNotEqual(r["rc"], 0)
        self.assertIn("EXP_AB_V5_UNMAPPED_ASSET_CLASS", r["log"])

    def test_factor_r_counters_and_identity_when_never_applied(self):
        mode = MODES[0]
        off = self.run_native(self.dll, mode, "r-off", UX_FLAGS)
        tel = self.run_native(self.dll, mode, "r-tel", dict(UX_FLAGS, **{KT: True}))
        on = self.run_native(self.dll, mode, "r-on", dict(UX_FLAGS, **{KR: True}))
        for x in (off, tel, on):
            self.assertEqual(x["rc"], 0, x["log"])
        rb_t, rb = self.ns(tel)["expAb"]["v5"]["remainderBreakEven"], self.ns(on)["expAb"]["v5"]["remainderBreakEven"]
        print("V5_R_NATIVE tel", json.dumps(rb_t, sort_keys=True), "on", json.dumps(rb, sort_keys=True),
              "NET off/on", self.ns(off)["netEur"], self.ns(on)["netEur"])
        self.assertEqual(rb["mode"], "APPLIED")
        self.assertEqual(rb_t["applied"], 0)
        self.assertLessEqual(rb["applied"] + rb["alreadyTighter"], rb["positionsWithExecutedNonTrackAPartialNotArmed"])
        self.assertLessEqual(rb_t["wouldArmCounterfactual"] + rb_t["alreadyTighter"], rb_t["positionsWithExecutedNonTrackAPartialNotArmed"])
        if rb["applied"] == 0 and rb["trackAProposalKeptTighterStop"] == 0:
            self.assert_same(off, on, "r-never-applied", strip=("v5",))  # no stop moved -> decisions byte-identical

    def test_invalid_flags_fail_closed(self):
        cases = [({KU: "true", "expAbPistaBSignalEngine": True}, "INPUT_EXP_AB_V5_CLASS_MAP_FLAG_INVALID"),
                 ({KR: 1, "expAbPistaAAsymmetricExit": True}, "INPUT_EXP_AB_V5_REMAINDER_BE_FLAG_INVALID"),
                 ({KT: "yes"}, "INPUT_EXP_AB_C1_V5_FLAG_INVALID"),
                 ({KU: True}, "INPUT_EXP_AB_V5_CLASS_MAP_REQUIRES_PISTA_B"),
                 ({KR: True}, "INPUT_EXP_AB_V5_REMAINDER_BE_REQUIRES_PISTA_A"),
                 (dict(UX_FLAGS, **{KU: True, "expAbV4RejectVolCapClippedEntries": True}), "INPUT_EXP_AB_V5_EXCLUDES_V3_V4_FACTORS"),
                 (dict(UX_FLAGS, **{KR: True, "expAbV3ClassFamilyHorizonPooling": True}), "INPUT_EXP_AB_V5_EXCLUDES_V3_V4_FACTORS")]
        for i, (flags, code) in enumerate(cases):
            with self.subTest(code=code, i=i):
                r = self.run_native(self.dll, MODES[0], "bad%d" % i, flags)
                self.assertNotEqual(r["rc"], 0)
                self.assertIn(code, r["log"])


if __name__ == "__main__":
    unittest.main()
