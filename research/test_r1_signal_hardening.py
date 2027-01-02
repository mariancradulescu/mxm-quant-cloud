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
from research.r1_signal import h17 as H17
from research.r1_signal import h22 as H22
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


def _fake_h22(p_of):
    base = _fake_stage1(p_of)

    def evaluate(ctx, cid, gen):
        r = base(ctx, cid, 0)
        r["nested"] = {"lambdaMultByFold": [0.1, 1.0, 1.0], "icTrainMean": 0.05, "icRealMean": 0.02, "rhoObs": 0.4,
                       "overfitRisk": True, "foldsWithModel": 3}
        return r
    return evaluate


def _fake_h17(p_of):
    def blk(w, p):
        b = dict.fromkeys(H17.BLOCK_KEYS)
        b.update(window=w, status=K.OK, nEvents=120, nCensored=2, censoredShare=0.016667, thetaNetBps=3.0,
                 thetaBoot95Low=0.5, pOneSided=p, seBootstrap=1.2, ratioR=1.3, mfeMeanBps=40.0, maeMeanBps=30.0,
                 brutMeanBps=5.0, spreadMeanBps=1.0, slippageBps=1.0, holdMedianH=20.0, cyclesPerWeekMedian=6.0,
                 cyclesPerWeekP10=3.0, weeksGe21=0, weeksInWindow=14, commissionStatus=K.PENDING, swapStatus=K.PENDING,
                 netScope=K.NET_SCOPE, netMissingComponents=list(K.NET_MISSING_COMPONENTS))
        return b

    def evaluate(ctx, cid, gen, final):
        return {"configId": cid, "family": CS.family_code(cid), "H": "DX", "wave": "A4-2", "status": K.OK,
                "stage1Window": "DISJ", "stage1": blk("DISJ", p_of(cid)), "stage2": None, "outcome": None,
                "controls": {"c1PlaceboMean": None, "c1Pass": None, "c2LookaheadPass": True},
                "descriptive": {w: blk(w, p_of(cid)) for w in ("DISC", "CONF")} if final else None}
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


def _h17_tiny_p(cid):           # H17 carries a tiny (descriptive) p: it must NEVER open the family gate
    return 1e-6 if K.CATALOG_FAMILY_OF[cid] == "H17" else _small_p(cid)


def run_final_catalog(p_of=_small_p, extra=()):
    spy = _Stage2Spy()
    ids = [c for w in K.CATALOG_IMPLEMENTED_WAVES for c in K.wave_ids(w)]
    with mock.patch.object(CS, "evaluate", _fake_stage1(p_of)), mock.patch.object(CS, "stage2_for_survivors", spy),             mock.patch.object(H17, "evaluate", _fake_h17(_h17_tiny_p)), mock.patch.object(H22, "evaluate", _fake_h22(p_of)):
        for x in extra:
            x.start()
        try:
            cat = CS.run_catalog(None, ids)
        finally:
            for x in extra:
                x.stop()
    return cat, spy


def cat_doc(cat):
    return {"configRecords": [], "bh": {"m": K.BH_M_FINAL}, "catalog": cat}


class CatalogFinalTests(unittest.TestCase):
    """QUANT re-review at 5123e919 + M-1 (DIRECTOR 2027-01-01): (a) the final needs A4-1..A4-4, H17 descriptive (family
    gate p = 1), H22 evaluated; a family declared NOT_IMPLEMENTED keeps p = 1; (b) the final uses the PUBLISHED stage-1
    p-values; (c) stage 2 on CONF is wired for the uncontaminated survivors."""

    def test_a_final_with_h17_descriptive_and_h22_evaluated(self):
        cat, _ = run_final_catalog()
        self.assertTrue(cat["final"])
        self.assertEqual(cat["wavesEvaluated"], ["A4-1", "A4-2", "A4-3", "A4-4"])
        self.assertEqual(cat["familyP"]["H17"], 1.0)              # tiny descriptive p never enters the family gate
        self.assertNotIn("H17", cat["admitted"])
        for r in cat["records"]:
            h = K.CATALOG_FAMILY_OF[r["configId"]]
            self.assertNotEqual(r["status"], K.NOT_IMPLEMENTED)
            self.assertIsNotNone(r["outcome"])
            if h == "H17":
                self.assertEqual((r["outcome"], r["stage2"]), (CAT.DESCRIPTIVE, None))
                self.assertEqual(sorted(r["descriptive"]), ["CONF", "DISC"])
        self.assertTrue(AC.catalog_separate(cat_doc(cat)))
        d = copy.deepcopy(cat)
        next(r for r in d["records"] if r["configId"].startswith("H22"))["stage1"]["pOneSided"] = 1e-5
        self.assertFalse(AC.catalog_separate(cat_doc(d)))
        d2 = copy.deepcopy(cat)
        d2["familyP"]["H17"] = 1e-6                               # producer letting H17 into the gate -> rejected
        self.assertFalse(AC.catalog_separate(cat_doc(d2)))

    def test_a_declared_not_implemented_family_keeps_p1(self):
        with mock.patch.object(K, "CATALOG_NOT_IMPLEMENTED", ("H22",)):
            cat, _ = run_final_catalog()
            for r in cat["records"]:
                if K.CATALOG_FAMILY_OF[r["configId"]] == "H22":
                    self.assertEqual((r["status"], r["stage1"]["pOneSided"], r["stage2"]), (K.NOT_IMPLEMENTED, 1.0, None))
                    self.assertEqual(r["outcome"], CAT.NOT_ADMITTED)
            self.assertTrue(AC.catalog_separate(cat_doc(cat)))

    def test_m1_acceptance_independent_of_producer_extraction(self):
        """AUDITOR m-1 / mutant O5: the producer halves the stage-1 p (or returns all p = 1) -> acceptance (own code)
        must reject the published layer."""
        orig = CS.stage1_pvalues
        for bad in (lambda recs: {c: p * 0.5 for c, p in orig(recs).items()},
                    lambda recs: {r["configId"]: 1.0 for r in recs}):
            cat, _ = run_final_catalog(extra=(mock.patch.object(CS, "stage1_pvalues", bad),))
            self.assertFalse(AC.catalog_separate(cat_doc(cat)))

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
        """Exit 20 MXM_R1_INTERNAL_ERROR from the wave gate itself for a wave outside IMPLEMENTED_WAVES (since M-1 every
        declared wave is implemented: the gate is exercised with an unknown wave); any other exception is a failure."""
        self.assertTrue(set(K.WAVE_INPUTS) <= set(K.IMPLEMENTED_WAVES))
        sentinel = object()
        for w in ("A4-9", "A5-1"):
            try:
                E.run(sentinel, E.Params(B=40, perms=300), wave=w)      # the gate must fire before the panel is touched
            except R1Error as e:
                self.assertEqual((e.r1_code, e.exit_code), ("MXM_R1_INTERNAL_ERROR", 20), w)
                continue
            except Exception as e:                                     # noqa: BLE001
                self.fail("%s: not the fail-closed wave gate: %r" % (w, e))
            self.fail("%s: evaluated" % w)


# ===================================================================================== R1 pre-FINAL (M-1 + AUDITOR m-1..m-9)
import gzip as _gzip
import math as _math
import struct as _struct
import tempfile as _tempfile
from pathlib import Path as _Path


class _BarPanel:
    """Minimal panel with explicit OHLC + spread arrays for one symbol 'X'; bar k closes at (k + 1) hours."""

    def __init__(self, o, h, l, c, spr=None, start=0):
        n = len(c)
        self.symbols = ["X"]
        self.o, self.h, self.l, self.c = {"X": list(o)}, {"X": list(h)}, {"X": list(l)}, {"X": list(c)}
        self.spr = {"X": list(spr or [0.0] * n)}
        self.close_ms = {"X": [start + (k + 1) * HOUR for k in range(n)]}
        self.open = {"X": [start + k * HOUR for k in range(n)]}
        self.idx = {"X": {cm: k for k, cm in enumerate(self.close_ms["X"])}}
        self.cls = {"X": "FxMajor"}

    def fresh_index(self, s, t):
        return self.idx[s].get(t)


class H17ExitPolicyTests(unittest.TestCase):
    """Port of CausalAsymmetricExitPolicy.Step rules 1-3 (TimeStopMode Disabled) and the event simulation."""

    def test_step_rules_long_and_short(self):
        # long: entry 100, D0 = 1, C = 0.1; best close 100.5 -> not armed; 101 -> armed, stop = max(100.1, 100.0) = 100.1
        stop, best, armed = H17.step(1, 100.0, 1.0, 0.1, 99.0, 100.0, False, 100.5)
        self.assertEqual((stop, best, armed), (99.0, 100.5, False))
        stop, best, armed = H17.step(1, 100.0, 1.0, 0.1, stop, best, armed, 101.0)
        self.assertEqual((round(stop, 9), best, armed), (100.1, 101.0, True))
        stop, best, armed = H17.step(1, 100.0, 1.0, 0.1, stop, best, armed, 102.5)    # chandelier best - D0
        self.assertEqual(round(stop, 9), 101.5)
        stop2, _, _ = H17.step(1, 100.0, 1.0, 0.1, stop, best, armed, 101.8)          # never relaxed
        self.assertEqual(round(stop2, 9), 101.5)
        s4, _, _ = H17.step(1, 100.0, 1.0, 0.1, 101.9, 102.5, True, 102.6)              # target 101.6 < stop in force
        self.assertEqual(s4, 101.9)
        # target already crossed by the current close is deferred (no instant exit at an unknown price)
        s3, _, a3 = H17.step(1, 100.0, 1.0, 5.0, 99.0, 100.0, False, 101.0)          # be = 105 > close 101
        self.assertEqual((s3, a3), (99.0, True))
        # short: mirror
        stop, best, armed = H17.step(-1, 100.0, 1.0, 0.1, 101.0, 100.0, False, 99.0)
        self.assertEqual((round(stop, 9), armed), (99.9, True))
        stop, best, armed = H17.step(-1, 100.0, 1.0, 0.1, stop, best, armed, 97.0)
        self.assertEqual(round(stop, 9), 98.0)

    def test_no_time_stop_and_no_take_profit(self):
        self.assertFalse(hasattr(H17, "TIME_STOP_FRACTION"))
        n = 60
        c = [100.0] * n                                              # flat forever: never a stop, never a time exit
        p = _BarPanel(c, [x + 0.01 for x in c], [x - 0.01 for x in c], c)
        with mock.patch.object(H17, "stop_fraction", lambda *a: 0.01):
            ev = H17.simulate(p, "X", 30, 1, p.close_ms["X"][-1])
        self.assertTrue(ev["censored"])
        self.assertEqual(ev["exitMs"], p.close_ms["X"][-1])

    def test_gap_and_stop_fills_mfe_mae_convention(self):
        # entry at close of bar 0 (100), D0 = 1 (1%); bar 1: high 100.6 low 99.5 close 100.2 (no stop);
        # bar 2 opens 98.5 below the stop 99 -> fills at the open (gap); MAE includes bar 2 low, MFE excludes bar 2 high
        o = [100.0, 100.0, 98.5]
        h = [100.0, 100.6, 103.0]
        l = [100.0, 99.5, 98.0]
        c = [100.0, 100.2, 98.8]
        p = _BarPanel(o, h, l, c)
        with mock.patch.object(H17, "stop_fraction", lambda *a: 0.01):
            ev = H17.simulate(p, "X", 0, 1, 10 ** 13)
        self.assertFalse(ev["censored"])
        self.assertAlmostEqual(ev["net"], (98.5 - 100.0) / 100.0 * 1e4 - K.SLIPPAGE_BPS_RT, 6)
        self.assertAlmostEqual(ev["mfe"], 60.0, 6)                   # bar 1 only (bar 2 favourable extreme excluded)
        self.assertAlmostEqual(ev["mae"], 200.0, 6)                  # bar 2 low 98 included
        o2 = [100.0, 100.0, 99.6]                                    # intrabar stop: fills AT the stop (99)
        p2 = _BarPanel(o2, h, l, c)
        with mock.patch.object(H17, "stop_fraction", lambda *a: 0.01):
            ev2 = H17.simulate(p2, "X", 0, 1, 10 ** 13)
        self.assertAlmostEqual(ev2["net"], -100.0 - K.SLIPPAGE_BPS_RT, 6)

    def test_executable_sides_and_cost_cover(self):
        c = [100.0, 100.0, 100.0]
        p = _BarPanel(c, [100.0, 100.0, 100.0], [100.0, 100.0, 90.0], c, spr=[2.0, 2.0, 2.0])
        with mock.patch.object(H17, "stop_fraction", lambda *a: 0.01):
            ev = H17.simulate(p, "X", 0, 1, 10 ** 13)
        entry = 100.0 * (1 + 1e-4)                                    # ASK = mid * (1 + spread / 2)
        self.assertAlmostEqual(ev["net"], ((entry - 0.01 * entry) - entry) / entry * 1e4 - K.SLIPPAGE_BPS_RT, 6)
        # censored exit (no stop touched): the entry price itself is observable -> ASK entry, BID exit
        c2 = [100.0, 100.0, 101.0]
        p2 = _BarPanel(c2, c2, [100.0, 100.0, 100.0], c2, spr=[2.0, 2.0, 2.0])
        with mock.patch.object(H17, "stop_fraction", lambda *a: 0.01):
            ev2 = H17.simulate(p2, "X", 0, 1, 10 ** 13)
        self.assertTrue(ev2["censored"])
        self.assertAlmostEqual(ev2["net"], (101.0 * (1 - 1e-4) - entry) / entry * 1e4 - K.SLIPPAGE_BPS_RT, 6)

    def test_censoring_edge_marks_last_close(self):
        n = 10
        c = [100.0 + 0.01 * k for k in range(n)]
        p = _BarPanel(c, c, c, c)
        edge = p.close_ms["X"][5]
        with mock.patch.object(H17, "stop_fraction", lambda *a: 0.05):
            ev = H17.simulate(p, "X", 2, 1, edge)
        self.assertTrue(ev["censored"])
        self.assertEqual(ev["exitMs"], edge)
        self.assertAlmostEqual(ev["brut"], (c[5] - c[2]) / c[2] * 1e4, 6)

    def test_stop_fraction_matches_core_formula(self):
        n = 40
        o = [1.0 + 0.001 * k for k in range(n)]
        c = [x + 0.0004 for x in o]
        h = [x + 0.002 for x in o]
        l = [x - 0.001 for x in o]
        p = _BarPanel(o, h, l, c)
        i = n - 1
        tr = lambda k: max(h[k] - l[k], abs(h[k] - c[k - 1]), abs(l[k] - c[k - 1]))
        long_atr = sum(tr(k) for k in range(n - 1 - 24, n - 1)) / 24
        sigma = 2.5 * long_atr / c[i] * _math.sqrt(2.0)
        atr = sum(tr(k) for k in range(n - 24, n)) / 24
        exc = sorted(max(max(0.0, h[k] - o[k]) / o[k], max(0.0, o[k] - l[k]) / o[k]) for k in range(n - 24, n))
        want = min(max(max(sigma, 1.5 * atr / c[i], exc[int(0.95 * 23)]), 0.0015), 0.15)
        self.assertAlmostEqual(H17.stop_fraction(p, "X", i), want, 12)

    def test_context_boundaries(self):
        n = 260
        c = [1.0 + 0.0001 * k for k in range(n)]
        p = _BarPanel(c, [x + 0.001 for x in c], [x - 0.001 for x in c], c)
        t = p.close_ms["X"][n - 1]
        for ratio, want in ((0.70, 0), (0.6999, 1)):
            with mock.patch.object(H17.CF, "return_std", lambda cc, nn, N, r=ratio: r if N == 12 else 1.0):
                self.assertEqual(H17.context(p, "H17.VCOMP.DX", "X", t), want, ratio)
        for ratio, don, want in ((1.25, 0.9, 0), (1.2501, 0.9, 1), (1.3, 0.79, 0), (1.3, -0.8, -1)):
            with mock.patch.object(H17.CF, "return_std", lambda cc, nn, N, r=ratio: r if N == 24 else 1.0), \
                    mock.patch.object(H17.CF, "donchian", lambda *a, d=don: d):
                self.assertEqual(H17.context(p, "H17.VEXP.DX", "X", t), want, (ratio, don))
        for don, want in ((1.0, 1), (0.999, 0), (-1.0, -1)):
            with mock.patch.object(H17.CF, "donchian", lambda *a, d=don: d):
                self.assertEqual(H17.context(p, "H17.DON.DX", "X", t), want, don)
        for hour, want in ((11, 0), (12, 1), (16, 1), (17, 0)):
            tt = 10 * K.DAY_MS + hour * HOUR
            pp = _BarPanel(c, c, c, c, start=tt - n * HOUR)
            self.assertEqual(H17.context(pp, "H17.SES.DX", "X", tt), want, hour)

    def test_theta_bootstrap_week_blocks(self):
        lo, hi = H17.effective_window(K.WIN_DISJ)
        evs = [{"entryMs": lo + k * 3 * K.DAY_MS, "net": (1.0 if k % 2 else 3.0)} for k in range(30)]
        gen = __import__("research.r1_signal.rng", fromlist=["generator"]).generator(K.SEED, 1)
        theta, lb, p, se = H17.theta_bootstrap(evs, K.WIN_DISJ, gen, 200)
        self.assertAlmostEqual(theta, sum(e["net"] for e in evs) / 30, 12)
        self.assertTrue(lb <= theta and 0.0 <= p <= 1.0 and se >= 0.0)
        # independent reference: 2-calendar-week moving blocks over every week of the effective window
        from research.r1_signal import stats as ST
        w0, w1 = H17.week_of(lo), H17.week_of(hi - 1)
        T = w1 - w0 + 1
        sums, cnts = [0.0] * T, [0] * T
        for e in evs:
            sums[H17.week_of(e["entryMs"]) - w0] += e["net"]
            cnts[H17.week_of(e["entryMs"]) - w0] += 1
        g2 = __import__("research.r1_signal.rng", fromlist=["generator"]).generator(K.SEED, 1)
        k = -(-T // 2)
        reps = []
        for _ in range(200):
            st = [g2.integer(T - 1) for _ in range(k)]
            idx = [w for j, s in enumerate(st) for w in range(s, s + (2 if j < k - 1 else T - 2 * (k - 1)))]
            n_ = sum(cnts[w] for w in idx)
            if n_:
                reps.append(sum(sums[w] for w in idx) / n_)
        self.assertAlmostEqual(lb, ST.percentile_ci(reps, 0.025, 0.975)[0], 12)
        self.assertAlmostEqual(p, ST.one_sided_p(reps, theta), 12)
        self.assertEqual(H17.week_of(_ms_day("2024-10-07")), H17.week_of(_ms_day("2024-10-13") + 23 * HOUR))
        self.assertNotEqual(H17.week_of(_ms_day("2024-10-06")), H17.week_of(_ms_day("2024-10-07")))

    def test_family_gate_p1_for_descriptive_h17(self):
        st = {c: (1e-9 if K.CATALOG_FAMILY_OF[c] == "H17" else 0.6) for c in K.CATALOG_IDS}
        blk = CAT.catalog_block(st, {}, K.CATALOG_WAVES)
        self.assertEqual(blk["familyP"]["H17"], 1.0)
        self.assertEqual(blk["admitted"], [])


def _ms_day(s):
    import datetime as _dt
    return int(_dt.datetime.strptime(s, "%Y-%m-%d").replace(tzinfo=_dt.timezone.utc).timestamp() * 1000)


class H22NestedTests(unittest.TestCase):
    def test_raw_factors_core_formulas(self):
        n = 500
        c = [1.0 + 0.0005 * _math.sin(k / 7.0) + 0.00002 * k for k in range(n)]
        o = [c[0]] + c[:-1]
        h = [max(a, b) + 0.0003 for a, b in zip(o, c)]
        l = [min(a, b) - 0.0002 for a, b in zip(o, c)]
        p = _BarPanel(o, h, l, c, spr=[1.0] * n, start=13 * HOUR)
        t = p.close_ms["X"][-1]
        f = H22.raw_factors(p, "X", t)
        self.assertEqual(len(f), 18)
        i = n - 1
        CF_ = H22.CF
        self.assertAlmostEqual(f[0], CF_.simple_return(c, n, 48) / max(CF_.return_std(c, n, 48) * _math.sqrt(48), 1e-5), 12)
        self.assertAlmostEqual(f[4], -CF_.simple_return(c, n, 4) / max(2 * CF_.return_std(c, n, 24), 1e-5), 12)
        ema, atr = c[0], max(h[0] - l[0], abs(h[0] - c[0]), abs(l[0] - c[0]))
        for k in range(1, n):
            ema = 2 / 25 * c[k] + (1 - 2 / 25) * ema
            atr = atr / 1.0 * (23 / 24) + max(h[k] - l[k], abs(h[k] - c[k - 1]), abs(l[k] - c[k - 1])) / 24
        self.assertAlmostEqual(f[7], -(c[i] - ema) / max(atr, 1e-8), 9)
        self.assertAlmostEqual(f[11], max(-1, min(1, (2 * c[i] - h[i] - l[i]) / (h[i] - l[i]))), 12)
        hour = (t // HOUR) % 24
        self.assertAlmostEqual(f[12], _math.sin(2 * _math.pi * hour / 24), 12)
        self.assertAlmostEqual(f[13], _math.cos(2 * _math.pi * hour / 24), 12)
        self.assertEqual((f[15], f[16]), (0.0, 0.0))                  # one symbol: xs relative strength = 0
        self.assertEqual(H22.FACTOR_CODES[-1], "micro_efficiency_dir")
        self.assertNotIn("carry_net_bps", H22.FACTOR_CODES)
        self.assertEqual(H22.COMMISSION_BPS_PENDING, 0.0)

    def test_outer_test_never_enters_lambda_choice(self):
        """Nested WF: changing the TARGETS of the outer test month changes nothing in the chosen lambda / model."""
        calls = []
        orig = H22.choose_lambda

        def spy(train, H):
            calls.append(max(t for t, _ in train) if train else None)
            return orig(train, H)
        t_fold = H22.MONTH_MS[1]
        rows = []
        for k in range(200):
            t = H22.MONTH_MS[0] + k * 4 * HOUR
            sec = [("S%d" % j, [float((j * 7 + k) % 5 - 2)] * 18, float((j + k) % 3 - 1), (0, 0, 0, t + 4 * HOUR, "OK"))
                   for j in range(10)]
            rows.append((t, sec))
        train = [(t, s) for t, s in rows if t + 4 * HOUR <= t_fold - 24 * HOUR]
        self.assertTrue(all(t + 4 * HOUR <= t_fold - 24 * HOUR for t, _ in train))
        m1 = orig(train, 4)
        self.assertIn(m1, H22.LAMBDA_MULTS)
        with mock.patch.object(H22, "choose_lambda", spy):
            H22.choose_lambda(train, 4)
        self.assertLess(calls[0], t_fold)

    def test_purge_embargo_inner(self):
        rows = [(k * HOUR, []) for k in range(100)]
        kept = H22._purged(rows, 40 * HOUR, 60 * HOUR, 4)
        ts = [t // HOUR for t, _ in kept]
        self.assertTrue(all(t + 4 <= 40 - 24 or t >= 60 + 24 for t in ts))
        self.assertIn(12, ts)
        self.assertNotIn(13, ts)
        self.assertIn(84, ts)
        self.assertNotIn(83, ts)

    def test_ridge_standardised_on_training_block(self):
        rows = [(k, [("a", [float(k), 1.0] + [0.0] * 16, float(k), None), ("b", [float(-k), 1.0] + [0.0] * 16, float(-k), None)])
                for k in range(40)]
        mu, sd, beta = H22.fit(rows, 0.01)
        self.assertAlmostEqual(mu[0], 0.0, 12)
        self.assertEqual(sd[1], 0.0)                                 # constant predictor contributes nothing
        self.assertGreater(beta[0], 0.0)
        self.assertEqual(beta[1], 0.0)
        # closed form for the single non-constant predictor: beta = sum z (y - ybar) / (sum z^2 + mult * n)
        import math as _m
        xs = [v for k in range(40) for v in (float(k), float(-k))]
        n = len(xs)
        sdx = _m.sqrt(sum(v * v for v in xs) / (n - 1))
        z = [v / sdx for v in xs]
        for mult in (0.01, 10.0):
            _, _, b = H22.fit(rows, mult)
            self.assertAlmostEqual(b[0], sum(a * a * sdx for a in z) / (sum(a * a for a in z) + mult * n), 9)
        self.assertEqual(H22.LAMBDA_MULTS, (0.01, 0.1, 1.0, 10.0))          # preregistered grid
        self.assertEqual(H22.COMMISSION_BPS_PENDING, 0.0)                   # declared deviation

    def test_walk_forward_training_purged_before_each_test_month(self):
        H = 4
        lo, hi = K.WIN_DISJ
        grid = list(range(lo, hi, 4 * HOUR))
        seen = []
        with mock.patch.object(H22, "_rows", lambda ctx, g, h, w: [(t, []) for t in g]),                 mock.patch.object(H22, "choose_lambda", lambda train, h: seen.append([t for t, _ in train]) or None):
            H22.walk_forward(None, H, times=grid)
        self.assertEqual(len(seen), len(H22.OUTER_TEST_MONTHS))
        for (k, _), tr in zip(H22.OUTER_TEST_MONTHS, seen):
            start = H22.MONTH_MS[k]
            self.assertTrue(tr)
            self.assertLessEqual(max(tr) + H * HOUR, start - H22.PURGE_EMBARGO_H * HOUR)
            self.assertEqual(max(tr) + H * HOUR, start - H22.PURGE_EMBARGO_H * HOUR)    # nothing more purged than needed


class AcceptanceIndependenceTests(unittest.TestCase):
    """AUDITOR m-2: the 104 BH is recomputed by acceptance; fabricated q / bhPass rejected."""

    def final_doc(self, ps):
        recs = [{"configId": c, "status": K.OK, "pOneSided": p} for c, p in zip(K.FINAL_IDS, ps)]
        E.bh_block(recs, {r["configId"]: r["pOneSided"] for r in recs}, set(K.WAVES), K.BH_Q)
        return {"bh": {"m": K.BH_M_FINAL, "q": K.BH_Q, "runKind": K.RUN_FINAL, "final": True,
                       "wavesEvaluated": list(K.WAVES)}, "configRecords": recs}

    def test_m2_bh_recomputed(self):
        ps = [0.0002 * (k + 1) if k < 5 else 0.5 for k in range(K.BH_M_FINAL)]
        doc = self.final_doc(ps)
        self.assertTrue(AC._bh_ok(doc))
        d = copy.deepcopy(doc)
        d["configRecords"][50].update(qBh=0.000001, bhPass=True)      # fabricated final values (p = 0.5)
        self.assertFalse(AC._bh_ok(d))
        d = copy.deepcopy(doc)
        d["configRecords"][0]["bhPass"] = not d["configRecords"][0]["bhPass"]
        self.assertFalse(AC._bh_ok(d))
        d = copy.deepcopy(doc)
        d["configRecords"][3]["pOneSided"] = 0.9                       # q no longer derivable from the published p
        self.assertFalse(AC._bh_ok(d))
        self.assertEqual([round(x, 9) for x in AC._bh_q([0.01, 0.04, 0.03, 0.5])],
                         [round(x, 9) for x in __import__("research.r1_signal.stats", fromlist=["x"]).bh_qvalues([0.01, 0.04, 0.03, 0.5])])


class CensoringFilterTests(unittest.TestCase):
    """AUDITOR m-3 / mutant O3: a catalog target exiting after the window end (embargo included) never enters the rows."""

    def test_m3_target_outside_window_excluded(self):
        lo, hi = K.WIN_DISJ
        emb = K.CATALOG_EMBARGO_HOURS * HOUR
        t_in, t_late = lo + 10 * K.DAY_MS, hi - emb - 2 * HOUR           # t_late + H crosses hi - embargo
        syms = ["S%d" % j for j in range(K.MIN_SECTION)]

        class Ctx:
            times = {4: [t_in, t_late]}
            panel = None
            counters = {"sections_skipped_lt8": 0}

            @staticmethod
            def tgt(s, t, H):
                return (0.0, 0.1, 1.0, t + H * HOUR, "OK")

        with mock.patch.object(CS, "signals", lambda panel, cid, t: {s: 1.0 for s in syms}):
            got = CS.window_rows(Ctx, "H18.VCB.H4", "DISJ")
        self.assertEqual([t for t, _ in got], [t_in])


class S1TickFilterTests(unittest.TestCase):
    """AUDITOR m-4: S1 ticks filtered by timestamp BEFORE aggregation; the OOS counter counts ticks."""

    def test_m4_filter_before_aggregation_counts_ticks(self):
        from research import r1_signal_aggregates as CLI
        rec = _struct.Struct("<qiBq")
        dev = [K.DEV_UNTIL_MS - 2 * HOUR, K.DEV_UNTIL_MS - 1]
        oos = [K.DEV_UNTIL_MS, K.DEV_UNTIL_MS + 1, K.DEV_UNTIL_MS + HOUR]
        with _tempfile.TemporaryDirectory() as td:
            src, dst = _Path(td) / "t.bin.gz", _Path(td) / "d.bin.gz"
            with _gzip.open(src, "wb") as g:
                for k, at in enumerate(dev + oos + [dev[0] + 5]):
                    g.write(rec.pack(at, 0, k % 2, 100_000 + k))
                g.write(b"\x01\x02")                                   # trailing partial record kept for the M3 check
            dropped = CLI.s1_dev_ticks(src, dst)
            with _gzip.open(dst, "rb") as g:
                raw = g.read()
        self.assertEqual(dropped, 3)
        self.assertEqual(len(raw) % 21, 2)
        ats = [rec.unpack_from(raw, off)[0] for off in range(0, len(raw) - 2, 21)]
        self.assertEqual(ats, dev + [dev[0] + 5])
        self.assertTrue(all(a < K.DEV_UNTIL_MS for a in ats))

    def test_m4_parity_path_uses_filtered_file(self):
        from research import r1_signal_aggregates as CLI
        seen = []
        with _tempfile.TemporaryDirectory() as td:
            tdp = _Path(td)
            src = tdp / "t.bin.gz"
            with _gzip.open(src, "wb") as g:
                g.write(_struct.pack("<qiBq", K.DEV_UNTIL_MS + 1, 0, 0, 1))
            import research.mxm_wave2_custody_eval as W2
            import research.r0_feasibility_aggregates as R0

            def fake_agg(files, syms, h1, m5):
                seen.append(("py", _Path(files[0]).name))
                h1.write_text("x")
                m5.write_text("y")

            def fake_tool(args, scratch, tool):
                seen.append(("cs", _Path(args[args.index("--ticks") + 1]).name))
                _Path(args[args.index("--h1") + 1]).write_text("x")
                _Path(args[args.index("--m5") + 1]).write_text("y")
            with mock.patch.object(W2, "aggregate_ticks", fake_agg), mock.patch.object(R0, "run_tool", fake_tool):
                h1, parity, n_oos = CLI._s1_h1_with_parity(src, tdp, tdp / "tool.dll")
        self.assertEqual((parity, n_oos), ("IDENTICAL", 1))
        self.assertEqual(seen, [("py", "s1-dev-ticks.bin.gz"), ("cs", "s1-dev-ticks.bin.gz")])


class LeakGuardM5Tests(unittest.TestCase):
    """AUDITOR m-5 (a)-(e): the guard itself rejects each case (not a later acceptance check)."""

    def rejects(self, fn):
        with self.assertRaises(SystemExit) as cm:
            fn()
        return str(cm.exception.code)

    def test_m5_a_value_without_count(self):
        from research.r1_signal import leak_guard as LG
        node = {"window": "DISJ", "status": K.OK, "icMean": 0.02, "pOneSided": 0.1}
        self.assertIn("SUPPRESSION", self.rejects(lambda: LG._suppression(node, "$.x")))
        node17 = {"window": "DISJ", "status": K.OK, "thetaNetBps": 2.0}
        self.assertIn("SUPPRESSION", self.rejects(lambda: LG._suppression(node17, "$.y")))
        low = {"window": "DISJ", "status": K.OK, "thetaNetBps": 2.0, "nEvents": K.MIN_N_TRADES - 1}
        self.assertIn("SUPPRESSION", self.rejects(lambda: LG._suppression(low, "$.z")))

    def test_m5_b_controls_not_exempt(self):
        from research.r1_signal import leak_guard as LG
        rec = {"configId": "H1.01", "status": K.SUPPRESSED, "controls": {"c1PlaceboMean": 0.001, "c1Pass": True}}
        self.assertIn("SUPPRESSION", self.rejects(lambda: LG._suppression(rec, "$.configRecords[0]")))
        self.assertNotIn("controls", LG.COUNT_KEYS)

    def test_m5_c_epoch_numbers(self):
        from research.r1_signal import leak_guard as LG
        for v in (1_727_740_800, 1_727_740_800.0, 10 ** 9):
            self.assertIn("EPOCH_INT", self.rejects(lambda v=v: LG._walk({"nTimestamps": v}, "$", "", False)))
        LG._walk({"nTimestamps": 999_999_999}, "$", "", False)
        LG._walk({"inputs": {"S5": {"artifactIds": [17940033755]}}}, "$", "", False)     # pinned public artifact ids only
        self.assertIn("EPOCH_INT", self.rejects(lambda: LG._walk({"artifactIds": [17940033755]}, "$", "", False)))

    def test_m5_d_commission_in_cost_cells(self):
        from research.r1_signal import leak_guard as LG
        comp = {"p10": None, "p50": None, "p90": None, "n": 0, "status": K.PENDING}
        cell = {"symbol": K.SYMBOLS[0], "H": "H4", "spreadBps": comp, "commissionBps": dict(comp, status=K.OK, p50=3.5),
                "slippageBps": comp, "swapSignedBps": {"long": comp, "short": comp}, "cRoundTripBps": {"p50": None, "n": 0, "status": K.PENDING}}
        doc = {"configRecords": [], "foldRecords": [], "cellRecords": [], "costCells": [cell],
               "catalog": {"records": [{"configId": c} for c in K.CATALOG_IDS], "layer": "X", "wavesEvaluated": []}}
        def where(d):
            try:
                LG._enums(d)
            except R1Error as e:
                return e.message
            return ""
        self.assertIn("costCells[0].commission_swap_pending", where(doc))
        self.assertNotIn("costCells", where({**doc, "costCells": [dict(cell, commissionBps=comp)]}))   # PENDING accepted
        sw = dict(cell, commissionBps=comp, swapSignedBps={"long": comp, "short": dict(comp, status=K.OK, p50=-0.4)})
        self.assertIn("costCells[0].commission_swap_pending", where({**doc, "costCells": [sw]}))

    def test_m5_e_receipt_nested_keys(self):
        from research.r1_signal import leak_guard as LG
        rc = {k: None for k in LG.RECEIPT_KEYS}
        rc.update(schema="x", amendments=[], codeVersion={"gitHeadCommit": "a" * 40, "engineSha256": "b" * 64},
                  leakGuard={"pass": True, "bytes": 1, "records": 1},
                  determinism={"pass": True, "subset": [], "subsetSha256Run1": "c" * 64, "subsetSha256Run2": "c" * 64},
                  inputs={"S1": {"runIds": ["1"], "branchCommits": ["d" * 40], "filesDigest": "e" * 64, "files": 1},
                          "S2S4": {"runIds": [], "artifactIds": [], "pinDigests": [], "filesDigest": "e" * 64, "files": 1},
                          "S5": {"runIds": [], "artifactIds": [], "pinDigests": [], "filesDigest": "e" * 64, "files": 1}})
        LG.guard_receipt(rc)
        for key in ("commission", "leverageId", "margin"):
            bad = copy.deepcopy(rc)
            bad["inputs"]["S1"][key] = 1
            self.assertIn("UNKNOWN_KEY", self.rejects(lambda b=bad: LG.guard_receipt(b)))
        bad = copy.deepcopy(rc)
        bad["codeVersion"]["margin"] = "x"
        self.assertIn("UNKNOWN_KEY", self.rejects(lambda: LG.guard_receipt(bad)))


class CheckTreeRevisionTests(unittest.TestCase):
    """AUDITOR m-7: check-tree binds revision.txt == provenance.gitHeadCommit == receipt.codeVersion.gitHeadCommit."""

    def run_tree(self, rev, head):
        import hashlib as _h
        from research import r1_signal_aggregates as CLI
        from research.r1_signal.errors import R1Error as _E
        with _tempfile.TemporaryDirectory() as td:
            tree = _Path(td) / "t"
            (tree / "public").mkdir(parents=True)
            (tree / "revision.txt").write_text(rev + "\n")
            (tree / CLI.AGG_REL).write_text("{}")
            (tree / CLI.RECEIPT_REL).write_text(json_dumps({"codeVersion": {"gitHeadCommit": head}}))
            sums = "".join("%s  ./%s\n" % (_h.sha256((tree / f).read_bytes()).hexdigest(), f)
                           for f in ("revision.txt", CLI.AGG_REL, CLI.RECEIPT_REL))
            (tree / "SHA256SUMS").write_text(sums)
            doc = {"provenance": {"gitHeadCommit": head}}
            with mock.patch.object(CLI, "validate_file", lambda p: doc), mock.patch.object(CLI.LG, "guard_receipt", lambda rc: 0):
                try:
                    CLI.check_tree(tree)
                except _E as e:
                    return e.r1_code
                except (KeyError, TypeError):
                    return "PAST_REVISION_CHECK"
        return None

    def test_m7_revision_bound(self):
        self.assertEqual(self.run_tree("a" * 40, "b" * 40), "MXM_R1_VALIDATION_REVISION")
        self.assertNotEqual(self.run_tree("a" * 40, "a" * 40), "MXM_R1_VALIDATION_REVISION")


def json_dumps(v):
    import json as _json
    return _json.dumps(v)


class DocsMinorsTests(unittest.TestCase):
    def test_m6_m8_m9_documented(self):
        from research import r1_signal_aggregates as CLI
        from research.r1_signal import leak_guard as LG
        self.assertEqual(len(LG.ACCEPTANCE_CHECKS), 23)
        self.assertIn("23 criteria", AC.__doc__)
        self.assertIn("W0 uniqueness", CLI.__doc__)
        self.assertIn("no interim q-value", CAT.__doc__)


if __name__ == "__main__":
    unittest.main()
