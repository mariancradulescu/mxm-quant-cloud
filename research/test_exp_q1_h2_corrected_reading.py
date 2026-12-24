"""EXP-Q1: lint/passivity reference re-anchored to 5ff3af1f + separation of original H2 vs corrected Q-U/Q-BRK reading.

Synthetic inputs only (SYNTHETIC_NOT_BROKER_DATA), plus the existing PUBLIC authentic C3 aggregates read-only.
No network, no GitHub, no decryption, no OOS. Economic status stays UNDEMONSTRATED.
"""
from __future__ import annotations

import json
import os
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import expq1_diff_lint as lint  # noqa: E402
from research import test_exp_q1_passive_attribution as PA  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

NEW_BASE = "5ff3af1fcf9e8582c42beef60fc236439bca7740"
OLD_BASE = "0e85f67dcac2513d96cd452a557066eab8f87c34"
C3 = Path("/workspace/mxm-realdata-eval/track-c-dev-exp-c3")
C3_17 = C3 / "run-50721079468/mxm-unified-custody-evaluation/arms/arm0_control/wave2_custody_evaluation.json"
C3_25 = C3 / "run-50725210267-25sym/mxm-unified-custody-evaluation/arms/arm0_control/wave2_custody_evaluation.json"


def _legacy_h2(m, dec):
    """Verbatim copy of the H2 expression at 77d82998 (the rule executed by run 51615752833)."""
    c, cp, bp = m["C_control_25"], m["Cp_info_new8"], m["Bp_info_new8_hk50"]
    d_old = dec["C_vs_Bp"]
    return (abs(cp["nativeNetEur"] - bp["nativeNetEur"]) <= 2.0 and c["nativeNetEur"] - cp["nativeNetEur"] <= -10.0
            and d_old["removedNetRefEur"] - d_old["addedNetAltEur"] != 0.0
            and abs(d_old["commonNetAltEur"] - d_old["commonNetRefEur"]) >= 0.5 * abs(c["nativeNetEur"] - bp["nativeNetEur"]))


def _m(c, cp, bp):
    base = {"S_E_ci95": [None, None], "S_E_bps": None, "X_E_bps": None, "p_S_E_ge_2": None, "p_execution_ge_0": None,
            "executedOpportunityRotations": 0}
    return {"C_control_25": dict(base, nativeNetEur=c), "Cp_info_new8": dict(base, nativeNetEur=cp),
            "Bp_info_new8_hk50": dict(base, nativeNetEur=bp), "D_residual_horizon": dict(base, nativeNetEur=c)}


def _dec(common_ref, common_alt, removed, added):
    return {"C_vs_Bp": {"commonNetRefEur": common_ref, "commonNetAltEur": common_alt,
                        "removedNetRefEur": removed, "addedNetAltEur": added}}


def _pub(per_c, per_cp, per_bp, brk, eth):
    def one(per, b, e):
        return {"perSymbolNetEur": per, "breakerMinVolumeShare": b, "ethPartials": e}
    return {"C_control_25": one(per_c, *brk[2:3], *eth[2:3]), "Cp_info_new8": one(per_cp, brk[1], eth[1]),
            "Bp_info_new8_hk50": one(per_bp, brk[0], eth[0])}


class ReferenceReanchor(unittest.TestCase):
    def test_defaults_are_5ff3af1f(self):
        self.assertEqual(lint.DEFAULT_BASE_REF, NEW_BASE)
        if "MXM_EXPQ1_BASELINE_REF" not in os.environ:
            self.assertEqual(PA.BASE_REF, NEW_BASE)

    def test_lint_passes_against_5ff3af1f_and_old_base_flags_1276(self):
        self.assertEqual(lint.lint(lint.diff_against(ROOT, NEW_BASE)), [])
        old = lint.lint(lint.diff_against(ROOT, OLD_BASE))
        self.assertEqual(len(old), 5, old)
        self.assertTrue(all("compactManagementSignals" in v or "ManagementSignals" in v or "activeApmSignals" in v
                            or "E14/E180" in v for v in old), old)


class H2Separation(unittest.TestCase):
    # C3-like synthetic case: B' ~ +0.96, C' ~ -22.18 (HK50 -23.14), C ~ -38.85
    M = _m(-38.85, -22.18, 0.96)
    D = _dec(common_ref=5.0, common_alt=-15.0, removed=6.6, added=-1.0)
    # perSymbol sums equal the arm NETs (-38.85, -22.18, +0.96) so the Q-U4 perSymbol cross-check is meaningful
    PUB = _pub({"ETHUSD": 2.45, "AMD.US": -1.03, "HK50": -23.14, "XAUUSD": -17.13},
               {"ETHUSD": 3.0, "AMD.US": 0.5, "HK50": -23.14, "XAUUSD": -2.54},
               {"ETHUSD": 8.9, "AMD.US": 2.6, "HK50": 0.0, "XAUUSD": -10.54}, brk=(0.65, 0.75, 0.80), eth=(24, 15, 13))

    def test_original_h2_unchanged_and_false_by_construction_when_hk50_material(self):
        out = Q.preregistered_decisions(self.M, self.D, self.PUB)
        self.assertEqual(out["H2_universe_displacement"], _legacy_h2(self.M, self.D))
        self.assertIs(out["H2_universe_displacement"], False)
        self.assertIs(out["H2_original"]["value"], False)
        self.assertEqual(out["H2_original"]["run"], "51615752833")

    def test_original_h2_true_case_still_matches_legacy(self):
        m = _m(-20.0, -8.0, -7.0)  # |C'-B'| = 1 <= 2, C-C' = -12 <= -10
        d = _dec(common_ref=4.0, common_alt=-4.0, removed=3.0, added=0.0)
        out = Q.preregistered_decisions(m, d)
        self.assertIs(_legacy_h2(m, d), True)
        self.assertIs(out["H2_universe_displacement"], True)

    def test_corrected_reading_judges_displacement_when_original_h2_false(self):
        out = Q.preregistered_decisions(self.M, self.D, self.PUB)
        hc = out["H2_corrected"]
        self.assertIs(hc["Q_U2"]["hk50Material"], True)
        self.assertIs(hc["Q_U1"]["monetaryDegradationReplicated"], True)
        self.assertIs(hc["Q_U1"]["oldSymbolsMaterial"], True)
        self.assertIs(hc["Q_U1"]["displacementIdentified"], True)
        self.assertIs(hc["Q_U4"]["exactToCent"], True)
        self.assertIs(hc["Q_BRK"]["supportsBreakerChannel"], True)
        self.assertEqual(hc["displacementVerdict"], "DISPLACEMENT_IDENTIFIED")
        self.assertIsNone(hc["retroactiveToRun"])
        self.assertIsNone(hc["pValue"])

    def test_corrected_reading_without_public_persymbol_is_undetermined_not_absent(self):
        d = _dec(common_ref=5.0, common_alt=-15.0, removed=6.6, added=-1.0)  # ID condition true, perSymbol missing
        hc = Q.preregistered_decisions(self.M, d)["H2_corrected"]
        self.assertIsNone(hc["Q_U1"]["displacementIdentified"])
        self.assertEqual(hc["displacementVerdict"], "DISPLACEMENT_UNDETERMINED_PUBLIC_PERSYMBOL_MISSING")

    def test_qu4_additivity_failure_stops(self):
        d = {"C_vs_Bp": dict(self.D["C_vs_Bp"], deltaNetEur=-30.0)}  # per-ID delta inconsistent with arm NETs (-39.81)
        hc = Q.displacement_reading_corrected(self.M, d, self.PUB)
        self.assertIs(hc["Q_U4"]["exactToCent"], False)
        self.assertEqual(hc["displacementVerdict"], "QU4_ADDITIVITY_FAILED_STOP")

    @unittest.skipUnless(C3_17.is_file() and C3_25.is_file(), "authentic public C3 reports not on this box")
    def test_public_aggregates_reproduce_authentic_c3_eth_partials_and_breaker_share(self):
        a17 = Q.public_arm_aggregates(json.loads(C3_17.read_text()), {})
        a25 = Q.public_arm_aggregates(json.loads(C3_25.read_text()), {})
        self.assertEqual((a17["ethPartials"], a25["ethPartials"]), (24, 13))
        self.assertAlmostEqual(a17["breakerMinVolumeShare"], 47 / 72, places=9)
        self.assertAlmostEqual(a25["breakerMinVolumeShare"], 68 / 85, places=9)
        self.assertAlmostEqual(a25["perSymbolNetEur"]["HK50"] - a17["perSymbolNetEur"].get("HK50", 0.0), -23.14, places=2)


class QU4IdDecompositionSign(unittest.TestCase):
    """Regression for the Q-U4 sign error: id_decomposition(C, alt).deltaNetEur = NET(alt) - NET(C).

    The decompositions are produced by the REAL id_decomposition on synthetic ledgers (SYNTHETIC_NOT_BROKER_DATA),
    so the sign convention is the production one, not a hand-written fixture.
    """
    M = H2Separation.M
    PUB = H2Separation.PUB
    BASE = H2Separation.D["C_vs_Bp"]
    # per-ID native NET EUR by opp_key; sums equal the arm NETs C = -38.85, C' = -22.18, B' = +0.96
    C = {"k1": 5.0, "k2": -15.0, "k3": -28.85, "k4": 0.0}
    CP = {"k1": -10.0, "k2": -5.0, "k3": -7.18}
    BP = {"k1": -15.0, "k2": 5.0, "k5": 6.6, "k6": 4.36}

    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        root = Path(self._tmp.name)
        self.dirs = {}
        for name, nets in (("C", self.C), ("Cp", self.CP), ("Bp", self.BP)):
            d = root / name
            d.mkdir()
            opp = ["opp_key,position_id"] + [f"{k},p_{k}" for k in nets] + ["k_not_executed,"]
            ex = ["position_id,net_eur"] + [f"p_{k},{v!r}" for k, v in nets.items()]
            (d / "exp_q1_opportunities.csv").write_text("\n".join(opp) + "\n")
            (d / "exp_q1_executed.csv").write_text("\n".join(ex) + "\n")
            self.dirs[name] = d

    def tearDown(self):
        self._tmp.cleanup()

    def _dec_real(self):
        return {"C_vs_Bp": dict(self.BASE, **Q.id_decomposition(self.dirs["C"], self.dirs["Bp"])),
                "C_vs_Cp": dict(self.BASE, **Q.id_decomposition(self.dirs["C"], self.dirs["Cp"]))}

    def test_real_id_decomposition_sign_is_alt_minus_ref(self):
        d = self._dec_real()
        self.assertAlmostEqual(d["C_vs_Bp"]["deltaNetEur"], 0.96 - (-38.85), places=9)   # NET(B') - NET(C) = +39.81
        self.assertAlmostEqual(d["C_vs_Cp"]["deltaNetEur"], -22.18 - (-38.85), places=9)  # NET(C') - NET(C) = +16.67

    def test_qu4_passes_with_real_id_decomposition_sign(self):
        hc = Q.displacement_reading_corrected(self.M, self._dec_real(), self.PUB)
        self.assertIs(hc["Q_U4"]["checks"]["idDecomposition_C_vs_Bp"], True)
        self.assertIs(hc["Q_U4"]["checks"]["idDecomposition_C_vs_Cp"], True)
        self.assertIs(hc["Q_U4"]["exactToCent"], True)
        self.assertNotEqual(hc["displacementVerdict"], "QU4_ADDITIVITY_FAILED_STOP")
        self.assertEqual(hc["displacementVerdict"], "DISPLACEMENT_IDENTIFIED")

    def test_qu4_still_stops_when_real_decomposition_is_inconsistent(self):
        d = self._dec_real()
        d["C_vs_Bp"]["deltaNetEur"] = -d["C_vs_Bp"]["deltaNetEur"]  # wrong sign = inconsistent with arm NETs
        hc = Q.displacement_reading_corrected(self.M, d, self.PUB)
        self.assertIs(hc["Q_U4"]["checks"]["idDecomposition_C_vs_Bp"], False)
        self.assertEqual(hc["displacementVerdict"], "QU4_ADDITIVITY_FAILED_STOP")
        d = self._dec_real()
        d["C_vs_Cp"]["deltaNetEur"] += 1.0
        hc = Q.displacement_reading_corrected(self.M, d, self.PUB)
        self.assertIs(hc["Q_U4"]["checks"]["idDecomposition_C_vs_Cp"], False)
        self.assertEqual(hc["displacementVerdict"], "QU4_ADDITIVITY_FAILED_STOP")


if __name__ == "__main__":
    unittest.main()
