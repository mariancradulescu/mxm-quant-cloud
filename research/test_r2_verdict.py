"""Teste sintetice pentru codul de verdict R2 (A2). Nu rulează ablația."""
import importlib.util
import os
import tempfile
import unittest
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("r2_verdict", ROOT / "research/r2_risk/run/verdict.py")
V = importlib.util.module_from_spec(spec)
spec.loader.exec_module(V)


def point(arm, cell, n=8, scn="PROXY", weeks=47, h=1.0, block=0.0, k30=0):
    hh, lot, ic = cell
    return dict(arm=arm, scn=scn, hn=hh, lot=lot, ic=ic, n=n, weeks=weeks,
                hard21=h, block=block, net_mean=1.0, k30=k30, admits=n)


def arrays(n, block_count, rejected, h=1):
    blk = np.full(n, -1)
    blk[:block_count] = 0
    return dict(dd=np.zeros(n), net=np.ones(n), ev=np.full(n, 10.0),
                rj=np.full(n, float(rejected)), blk_t=blk, h21=np.full(n, h),
                gross=np.ones(n), cost=np.zeros(n))


class VerdictTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.d = V.Data(self.tmp.name)

    def tearDown(self):
        self.tmp.cleanup()

    def test_frontier_boundary(self):
        c = V.CELLS[0]
        self.assertTrue(V.feasible(point("MM", c, block=.10)))
        self.assertFalse(V.feasible(point("MM", c, block=.100001)))
        self.assertFalse(V.feasible(point("MM", c, h=.499)))
        x = point("MM", c); x["net_mean"] = 0
        self.assertFalse(V.feasible(x))

    def test_bh(self):
        r = V.bh([.01, .04, .03, .20], .05)
        np.testing.assert_allclose([x["q"] for x in r], [.04, .053333333333, .053333333333, .20])
        self.assertEqual([x["reject"] for x in r], [True, False, False, False])
        r = V.bh([.01, None], .05, m=50)
        self.assertAlmostEqual(r[0]["q"], .5)
        self.assertFalse(r[1]["reject"])

    def test_cmh_and_van_elteren(self):
        # Un tabel echilibrat: CMH = 4 * (n - 1) / n.
        r = V.cmh([(8, 10, 2, 10)])
        self.assertAlmostEqual(r["statistic"], 9 / (100 * 10 * 10 / (400 * 19)))
        self.assertAlmostEqual(V.cmh([(5, 10, 5, 10)])["p"], 1.0)
        self.assertEqual(V.van_elteren([([1, 2], [1, 2])])["p"], 1.0)
        r = V.van_elteren([(range(10, 20), range(10))])
        self.assertLess(r["p"], .001)
        self.assertGreater(r["z"], 0)
        ranks, _ = V.midrank([3, 1, 3, 2])
        np.testing.assert_allclose(ranks, [3.5, 1, 3.5, 2])

    def test_paired_bootstrap_exact_definitions(self):
        cells = V.CELLS[:2]
        n = 20
        for j, c in enumerate(cells):
            for arm, b, rj in (("KEEP", 10, 8), ("MM", 2, 2 + j)):
                self.d.add(point(arm, c, n=n), arrays(n, b, rj))
        r = V.bootstrap(self.d, "MM", cells=cells, B=40, n_paths=n)
        self.assertAlmostEqual(r["E1"]["value"], .8)
        self.assertAlmostEqual(r["E2"]["value"], (1.6 - (.2 + .3)) / 1.6)
        self.assertEqual(r, V.bootstrap(self.d, "MM", cells=cells, B=40, n_paths=n))
        d2 = V.Data(self.tmp.name)
        for c in cells:
            d2.add(point("KEEP", c, n=n), arrays(n, 0, 8))
            d2.add(point("MM", c, n=n), arrays(n, 0, 2))
        r2 = V.bootstrap(d2, "MM", cells=cells, B=10, n_paths=n)
        self.assertIsNone(r2["E1"]["value"])
        self.assertFalse(r2["e1_defined"])

    def populate(self, mm_h=1.0, mm_k30=0):
        for arm in ("KEEP", "MM"):
            for h in V.HN:
                for l in V.LOTS:
                    for ic in V.IC_TAU:
                        self.d.add(point(arm, (h, l, ic), n=1000, scn="STRESS", weeks=52,
                                         k30=mm_k30 if arm == "MM" else 0))
            for c in V.CELLS:
                self.d.add(point(arm, c, n=4000, h=mm_h if arm == "MM" else .6))

    def test_hard21_and_tau_admissibility(self):
        self.populate()
        self.assertTrue(V.admissibility(self.d, "MM")["admitted"])
        c = V.CELLS[0]
        self.d.get("MM", "PROXY", c, 4000)["hard21"] = .59
        a = V.admissibility(self.d, "MM")
        self.assertTrue(a["tau_admitted"])
        self.assertFalse(a["admitted"])
        self.d.get("MM", "PROXY", c, 4000)["hard21"] = 1.0
        for c in V.CELLS:
            self.d.get("MM", "PROXY", c, 4000)["hard21"] = .4
            self.d.get("KEEP", "PROXY", c, 4000)["hard21"] = .4
        self.assertFalse(V.admissibility(self.d, "MM")["admitted"])

    def test_tau_undecided(self):
        c = V.CELLS[0]
        self.d.add(point("MM", c, n=1000, scn="STRESS", weeks=52, k30=10))
        self.assertEqual(V.tau_point(self.d, "MM", c)["status"], "NEDECIS")
        self.assertFalse(V.tau_point(self.d, "MM", c)["admitted"])
        self.d.add(point("MM", c, n=4000, scn="STRESS", weeks=52, k30=15))
        self.assertTrue(V.tau_point(self.d, "MM", c)["admitted"])

    def test_classification_and_early_verdict(self):
        hi = dict(value=.8, ci95=[.7, .9])
        lo = dict(value=.2, ci95=[.1, .3])
        undefined = dict(value=None, ci95=None)
        self.assertEqual(V.classify(hi, hi, True), "CONFIRMAT")
        self.assertEqual(V.classify(lo, lo, True), "RESPINS")
        self.assertEqual(V.classify(hi, lo, True), "MIXT")
        self.assertEqual(V.classify(hi, hi, False), "NETESTABIL")
        self.assertEqual(V.classify(undefined, hi, True), "CONFIRMAT")
        with self.assertRaises(ValueError):
            V.analyze(self.d)

    def test_full_synthetic_analysis(self):
        d = self.d
        cache = {}
        for arm in V.PRIMARY:
            for scn in ("PROXY", "STRESS"):
                for c in V.CELLS:
                    ns = (1000, 4000) if arm in V.BASE_FOR_CHECK else (1000,)
                    for n in ns:
                        r = point(arm, c, n=n, scn=scn, h=.6)
                        r["r2"] = dict(lk_opp_pooled=.5, lk_time_mean=0,
                            rej_decomp=dict(gran_only=1, rules_only=1, gran_and_rules=1,
                                            other=0, evals=8 * n, rejects=3),
                            blk_class=dict(gran=0, rules=0, mixed=0))
                        marker_key = ("test", arm == "KEEP", n)
                        if marker_key not in cache:
                            cache[marker_key] = arrays(n, n // 4 if arm == "KEEP" else 0, 5)
                        d.add(r, cache[marker_key])
        for arm in ("KEEP", "MM"):
            for h in V.HN:
                for l in V.LOTS:
                    for ic in V.IC_TAU:
                        r = point(arm, (h, l, ic), n=1000, scn="STRESS", weeks=52, h=.6)
                        r["r2"] = d.get(arm, "PROXY", V.CELLS[0], 1000)["r2"]
                        d.add(r)
                        d.get(arm, "STRESS", (h, l, ic), 1000, 52)["_arrays"] = arrays(1000, 0, 5)
        Path(self.tmp.name, "P0-P5.complete").write_text("{}")
        out = V.analyze(d, B=3)
        self.assertEqual(out["F3"]["m"], 50)
        self.assertEqual(len(out["F3"]["tests"]), 50)
        self.assertEqual(out["H_R2"]["main"]["E1"]["value"], 1.0)
        self.assertEqual(out["economic"], "UNDEMONSTRATED")
        path = os.path.join(self.tmp.name, "out.json")
        V.save(path, out)
        self.assertTrue(os.path.isfile(path))


if __name__ == "__main__":
    unittest.main()
