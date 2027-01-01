"""Hardening tests for the five mutants that the 103-mutant run at b3746de8 did not kill (MD7, MK1, MK4, MK16 survived;
MK13 only errored). Each test pins the exact behaviour on a controlled input instead of relying on the synthetic panel
happening to contain the boundary case."""
from __future__ import annotations

import unittest
from unittest import mock

from research.r1_signal import a2_disjoint as A2D
from research.r1_signal import acceptance as AC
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


class CatalogSeparateFinalTests(unittest.TestCase):
    @staticmethod
    def _final_doc():
        recs = [{"configId": c, "status": K.OK, "stage2": None, "outcome": None,
                 "stage1Window": "DISJ" if K.CATALOG_FAMILY_OF[c] in K.CATALOG_CONTAMINATED else "DISC"}
                for c in K.CATALOG_IDS]
        return {"configRecords": [], "bh": {"m": K.BH_M_FINAL},
                "catalog": {"n": K.CATALOG_N, "q": K.CATALOG_Q, "wavesEvaluated": list(K.CATALOG_WAVES), "final": True,
                            "records": recs}}

    def test_conf_never_for_contaminated_family_in_final(self):
        self.assertTrue(AC.catalog_separate(self._final_doc()))
        clean = next(c for c in K.CATALOG_IDS if K.CATALOG_FAMILY_OF[c] not in K.CATALOG_CONTAMINATED
                     and K.CATALOG_FAMILY_OF[c] not in K.CATALOG_DESCRIPTIVE_ONLY)
        dirty = next(c for c in K.CATALOG_IDS if K.CATALOG_FAMILY_OF[c] in K.CATALOG_CONTAMINATED)
        d = self._final_doc()
        next(r for r in d["catalog"]["records"] if r["configId"] == clean)["stage2"] = {"window": "CONF"}
        self.assertTrue(AC.catalog_separate(d))                    # uncontaminated survivor: CONF allowed in the final
        d = self._final_doc()
        next(r for r in d["catalog"]["records"] if r["configId"] == dirty)["stage2"] = {"window": "CONF"}
        self.assertFalse(AC.catalog_separate(d))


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
