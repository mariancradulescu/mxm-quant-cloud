"""Hardening tests for the five mutants that the 103-mutant run at b3746de8 did not kill (MD7, MK1, MK4, MK16 survived;
MK13 only errored). Each test pins the exact behaviour on a controlled input instead of relying on the synthetic panel
happening to contain the boundary case."""
from __future__ import annotations

import copy
import unittest
from unittest import mock

from research.r1_signal import a2_disjoint as A2D
from research.r1_signal import acceptance as AC
from research.r1_signal import catalog as CAT
from research.r1_signal import catalog_signals as CS
from research.r1_signal import constants as K
from research.r1_signal import engine as E
from research.r1_signal.errors import R1Error

HOUR = K.HOUR_MS


class _FakePanel:
    """Minimal causal panel: one symbol, bar k opens at k hours; every lookback complete."""

    def __init__(self, o, h, l, c):
        self.o, self.h, self.l, self.c = {"X": o}, {"X": h}, {"X": l}, {"X": c}
        self.cls = {"X": "FxMajor"}

    def fresh_index(self, s, t):
        k = t // HOUR
        return k if 0 <= k < len(self.c[s]) else None

    def base(self, s, t):
        return {"sig24": 0.001}

    def lookback_ok(self, s, n, N):
        return n - 1 - N >= 0


class CatalogBoundaryTests(unittest.TestCase):
    def test_h18_compression_threshold_is_0_70(self):
        n = 140
        c = [1.0 + 0.001 * k for k in range(n)]
        p = _FakePanel(list(c), list(c), list(c), c)
        t = (n - 1) * HOUR
        for ratio, active in ((0.75, False), (0.79, False), (0.70, False), (0.69, True), (0.5, True)):
            with mock.patch.object(CS.CF, "return_std", lambda cc, nn, N, r=ratio: r if N == 12 else 1.0):
                v = CS.signal(p, "H18.VCB.H4", "X", t)
            self.assertEqual(v != 0.0, active, ratio)

    def test_h20_inside_bar_orientation(self):
        # bar i-2 wide, bar i-1 strictly inside it, bar i closes above bar i-1's high -> +1; below its low -> -1
        h = [10.0, 12.0, 11.0, 13.0]
        l = [9.0, 8.0, 9.0, 8.5]
        for close, want in ((11.5, 1.0), (8.9, -1.0), (10.0, 0.0)):
            c = [9.5, 10.0, 10.0, close]
            p = _FakePanel(list(c), h, l, c)
            self.assertEqual(CS.signal(p, "H20.INSIDE.H4", "X", 3 * HOUR), want, close)
        # bar i-1 is an OUTSIDE bar of i-2 -> no inside-bar signal whatever the close
        h2, l2 = [10.0, 11.0, 12.0, 13.0], [9.0, 9.5, 8.0, 7.0]
        for close in (12.5, 7.5):
            c = [9.5, 10.0, 10.0, close]
            self.assertEqual(CS.signal(_FakePanel(list(c), h2, l2, c), "H20.INSIDE.H4", "X", 3 * HOUR), 0.0)


class H14WindowTests(unittest.TestCase):
    def test_h14_target_must_close_inside_window(self):
        w_from, w_to, H = 100 * HOUR, 200 * HOUR, 4
        leader, followers = A2D.H14_CLUSTERS["C2"]
        f = followers[0][0]
        t_in, t_edge = 150 * HOUR, w_to - H * HOUR            # t_edge: t + H == w_to but the matured bar closes after w_to

        class Ctx:
            times = {H: [t_in, t_edge]}
            panel = type("P", (), {"cls": {leader: "EnergyCfd", f: "FxMajor"}})()

            @staticmethod
            def tgt(sym, t, HH):
                return (0, 0.01, 0, t + (HH + 1) * HOUR, "OK")

        with mock.patch.object(A2D, "leader_x", lambda panel, ld, t: 1.0):
            got = A2D.h14_pairs(Ctx, "C2", H, w_from, w_to)
        self.assertEqual([t for t, _ in got], [t_in])


def _fake_stage1(p_of):
    def evaluate(ctx, cid, stream):
        p = p_of(cid)
        w = CS.stage1_label(cid)
        blk = {"window": w, "status": K.OK, "icMean": 0.02, "icBoot95Low": 0.001, "icBoot95High": 0.04, "pOneSided": p,
               "seBootstrap": 0.01, "nTimestamps": 400, "medianSymbols": 30}
        return {"configId": cid, "family": CS.family_code(cid), "H": cid.rsplit(".", 1)[1], "wave": K.CATALOG_WAVE_OF[cid],
                "status": K.OK, "stage1Window": w, "stage1": blk, "stage2": None, "outcome": None,
                "controls": {"c1PlaceboMean": 0.0, "c1Pass": True, "c2LookaheadPass": True}}
    return evaluate


def _small_p(cid):                 # H20 (uncontaminated) and H18 (contaminated) carry signal; everything else p = 0.6
    return 1e-4 if K.CATALOG_FAMILY_OF[cid] in ("H18", "H20") else 0.6


class _Stage2Spy:
    def __init__(self):
        self.calls = []

    def __call__(self, ctx, survivors, stage1_recs):
        self.calls.append(sorted(survivors))
        blk = {"window": "CONF", "status": K.OK, "icMean": 0.03, "icBoot95Low": 0.002, "icBoot95High": 0.05,
               "pOneSided": 0.001, "seBootstrap": 0.01, "nTimestamps": 400, "medianSymbols": 30}
        return {c: {"block": dict(blk), "p": 0.001, "sameSign": True, "lb95": 0.002, "lb95NetMonetizable": None}
                for c in survivors}


def run_final_catalog(p_of=_small_p):
    spy = _Stage2Spy()
    ids = [c for w in K.CATALOG_IMPLEMENTED_WAVES for c in K.wave_ids(w)]
    with mock.patch.object(CS, "evaluate", _fake_stage1(p_of)), mock.patch.object(CS, "stage2_for_survivors", spy):
        cat = CS.run_catalog(None, ids)
    return cat, spy


def cat_doc(cat):
    return {"configRecords": [], "bh": {"m": K.BH_M_FINAL}, "catalog": cat}


class CatalogFinalTests(unittest.TestCase):
    """QUANT re-review at 5123e919: (a) H17/H22 NOT_IMPLEMENTED p = 1 and the final reached without A4-2/A4-3; (b) the
    final uses the PUBLISHED stage-1 p-values; (c) stage 2 on CONF is wired for the uncontaminated survivors."""

    def test_a_final_without_a4_2_a4_3_and_not_implemented_p1(self):
        cat, _ = run_final_catalog()
        self.assertTrue(cat["final"])
        self.assertEqual(cat["wavesEvaluated"], list(K.CATALOG_IMPLEMENTED_WAVES))
        for r in cat["records"]:
            h = K.CATALOG_FAMILY_OF[r["configId"]]
            if h in K.CATALOG_NOT_IMPLEMENTED:
                self.assertEqual((r["status"], r["stage1"]["pOneSided"], r["stage2"]), (K.NOT_IMPLEMENTED, 1.0, None))
                self.assertEqual(r["outcome"], CAT.DESCRIPTIVE if h == "H17" else CAT.NOT_ADMITTED)
            else:
                self.assertIsNotNone(r["outcome"])
        self.assertTrue(AC.catalog_separate(cat_doc(cat)))
        d = copy.deepcopy(cat)
        next(r for r in d["records"] if r["configId"].startswith("H22"))["stage1"]["pOneSided"] = 0.5
        self.assertFalse(AC.catalog_separate(cat_doc(d)))

    def test_b_final_uses_published_stage1_p(self):
        try:
            cat, _ = run_final_catalog()
        except Exception as e:                                   # noqa: BLE001 - a job exception fails the requirement
            self.fail("catalog final raised %r" % e)
        self.assertLess(cat["familyP"]["H20"], K.CATALOG_Q)
        self.assertIn("H20", cat["admitted"])
        self.assertIn("H18", cat["admitted"])
        for r in cat["records"]:
            if K.CATALOG_FAMILY_OF[r["configId"]] == "H18":
                self.assertEqual(r["outcome"], CAT.SURVIVOR_CONTAMINATED)
        d = copy.deepcopy(cat)                                   # outcomes not derived from the published p -> rejected
        for r in d["records"]:
            if K.CATALOG_FAMILY_OF[r["configId"]] == "H18":
                r["outcome"] = CAT.NOT_ADMITTED
        self.assertFalse(AC.catalog_separate(cat_doc(d)))

    def test_c_stage2_wired_for_uncontaminated_survivors(self):
        cat, spy = run_final_catalog()
        h20 = sorted(c for c in K.CATALOG_IDS if K.CATALOG_FAMILY_OF[c] == "H20")
        self.assertEqual(spy.calls, [h20])
        for r in cat["records"]:
            if r["configId"] in h20:
                self.assertEqual(r["stage2"]["window"], "CONF")
                self.assertEqual(r["stage2"]["monetizationStatus"], K.PENDING)
                self.assertIs(r["stage2"]["icStatisticalPass"], True)
                self.assertEqual(r["outcome"], CAT.STAGE2_IC_PASS_MON_PENDING)
            else:
                self.assertIsNone(r["stage2"])
        self.assertTrue(AC.catalog_separate(cat_doc(cat)))

    def test_interim_catalog_no_final_no_stage2(self):
        spy = _Stage2Spy()
        with mock.patch.object(CS, "evaluate", _fake_stage1(_small_p)), mock.patch.object(CS, "stage2_for_survivors", spy):
            cat = CS.run_catalog(None, list(K.wave_ids("A4-1")))
        self.assertEqual((cat["final"], spy.calls), (False, []))
        self.assertTrue(AC.catalog_separate(cat_doc(cat)))

    def test_monetization_pending_never_pass_fail(self):
        blk = CAT.catalog_block({c: _small_p(c) for c in K.CATALOG_IDS},
                                {c: {"p": 0.001, "sameSign": True, "lb95": 0.002, "lb95NetMonetizable": None}
                                 for c in K.CATALOG_IDS if K.CATALOG_FAMILY_OF[c] == "H20"}, K.CATALOG_IMPLEMENTED_WAVES)
        outs = {blk["outcome"][c] for c in K.CATALOG_IDS if K.CATALOG_FAMILY_OF[c] == "H20"}
        self.assertEqual(outs, {CAT.STAGE2_IC_PASS_MON_PENDING})


class CatalogSeparateFinalTests(unittest.TestCase):
    def test_conf_never_for_contaminated_family_in_final(self):
        cat, _ = run_final_catalog()
        self.assertTrue(AC.catalog_separate(cat_doc(cat)))
        d = copy.deepcopy(cat)
        r = next(x for x in d["records"] if K.CATALOG_FAMILY_OF[x["configId"]] == "H18")   # contaminated survivor
        r["stage2"] = {"window": "CONF", "status": K.SUPPRESSED, "icMean": None, "icBoot95Low": None, "icBoot95High": None,
                       "pOneSided": None, "seBootstrap": None, "nTimestamps": 10, "medianSymbols": 5, "qBh": None,
                       "sameSign": None, "icStatisticalPass": None, "monetizationStatus": K.PENDING}
        self.assertFalse(AC.catalog_separate(cat_doc(d)))


class PendingH15Tests(unittest.TestCase):
    def test_h15_requires_explicit_p1(self):
        recs = []
        for c in K.FINAL_IDS:
            st = K.PENDING if K.WAVE_OF[c] == "A2-3" else K.NOT_EVALUATED
            recs.append({"configId": c, "status": st, "pOneSided": 1.0})
        doc = {"configRecords": recs, "bh": {"wavesEvaluated": ["A2-3"]}}
        by = {r["configId"]: r for r in recs}
        self.assertTrue(AC._configs_all(doc, by))
        by[K.PENDING_A2_IDS[0]]["pOneSided"] = 0.3
        self.assertFalse(AC._configs_all(doc, by))


class NetPartialLabelTests(unittest.TestCase):
    def test_net_partial_label(self):
        m = E._monetizable_null(0)
        self.assertEqual((m["netScope"], m["netMissingComponents"]), ("PARTIAL", ["commission", "swap", "eurConversion"]))


class TargetCoverageTests(unittest.TestCase):
    """R0 run 53094501920: the .US equities have 0 weeks with all horizons valid. In R1 this is a SESSION property of the
    target definition (a bar must close in [t+H, t+H+2h]); it is declared per symbol so it never enters W0 as an artefact."""

    @classmethod
    def setUpClass(cls):
        from research.fixtures import r1_signal_synthetic as SY
        cls.cov = E.target_coverage(E.Panel(SY.bars(seed=5, syms=("AAPL.US", "BTCUSD"))))

    def test_equity_session_limited_crypto_not(self):
        a, b = self.cov["AAPL.US"], self.cov["BTCUSD"]
        self.assertEqual(a["H8"]["targetsOk"], 0)                      # 14..21 UTC session: no close in [t+8h, t+10h]
        self.assertIn("H8", a["sessionLimitedH"])
        self.assertIn("H4", a["sessionLimitedH"])
        self.assertEqual(b["sessionLimitedH"], [])
        self.assertGreater(b["H8"]["targetsOk"], 0.9 * b["H8"]["gridTimes"])

    def test_acceptance_requires_declared_rule(self):
        doc = {"targetCoverage": copy.deepcopy(self.cov), "counters": {"perSymbol": {"AAPL.US": {}, "BTCUSD": {}}}}
        self.assertTrue(AC.target_coverage_declared(doc))
        doc["targetCoverage"]["AAPL.US"]["sessionLimitedH"] = []
        self.assertFalse(AC.target_coverage_declared(doc))


class UnimplementedWaveTests(unittest.TestCase):
    def test_a4_2_a4_3_fail_closed_before_any_computation(self):
        """Exit 20 MXM_R1_INTERNAL_ERROR from the wave gate itself; any other exception is a failure, not an error."""
        sentinel = object()
        for w in ("A4-2", "A4-3"):
            try:
                E.run(sentinel, E.Params(B=40, perms=300), wave=w)      # the gate must fire before the panel is touched
            except R1Error as e:
                self.assertEqual((e.r1_code, e.exit_code), ("MXM_R1_INTERNAL_ERROR", 20), w)
                continue
            except Exception as e:                                     # noqa: BLE001
                self.fail("%s: not the fail-closed wave gate: %r" % (w, e))
            self.fail("%s: evaluated" % w)


if __name__ == "__main__":
    unittest.main()
