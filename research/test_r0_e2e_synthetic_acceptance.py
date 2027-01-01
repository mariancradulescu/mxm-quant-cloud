"""R0 end-to-end synthetic acceptance run (DIRECTOR condition after custody run 53073496397, rc 5).

Same entrypoint and sequence as the workflow: stage work/plain (annual ticks, shared terms, the 7 pinned supplemental runs with
their REAL symbol rosters as printed in each collection run's public log, M5 bars, contract specs, supplemental manifest) and
work/r0-pins.json (pins_record on pin-consistent metadata), then r0.evaluate -> revision.txt + SHA256SUMS -> r0.check_tree.
Only declared difference from the custody job: require_isolation=False (CI has network; the job asserts its absence).
No custody data, no secrets: every price, term and bar here is synthetic.
"""
from __future__ import annotations

import csv
import json
import random
import shutil
import subprocess
import sys
import tempfile
import unittest
import unittest.mock
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import r0_feasibility_aggregates as r0  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import test_r0_feasibility_aggregates as RT  # noqa: E402

# Public: "SYMBOLS: ..." line of each pinned collection run log (gh run view <id> --log); 25 symbols, 13 + 25 = 38.
SUPP_SYMBOLS = {
    "50680886349": ["AMD.US", "JPN225-F", "NatGas", "HK50"],
    "50712703160": ["USDHKD", "NVDA.US", "AMZN.US", "XOM.US"],
    "50712722422": ["GOOGL.US", "JPM.US", "PLTR.US", "INTC.US"],
    "51848628701": ["NZDUSD", "NZDJPY", "USDCAD", "AUDUSD"],
    "51803493962": ["AUS200", "UK100", "NAS100", "GER40", "US30"],
    "51944482603": ["SOLUSD", "XRPUSD"],
    "51944484691": ["ADAUSD", "DOGEUSD"],
}
QUOTE = {"NZDUSD": "USD", "NZDJPY": "JPY", "USDCAD": "CAD", "AUDUSD": "USD", "AUS200": "AUD", "UK100": "GBP", "NAS100": "USD",
         "GER40": "EUR", "US30": "USD", "SOLUSD": "USD", "XRPUSD": "USD", "ADAUSD": "USD", "DOGEUSD": "USD"}
PRICE = {"AMD.US": 150.0, "JPN225-F": 38000.0, "NatGas": 3.0, "HK50": 18000.0, "USDHKD": 7.8, "NVDA.US": 120.0, "AMZN.US": 180.0,
         "XOM.US": 110.0, "GOOGL.US": 160.0, "JPM.US": 200.0, "PLTR.US": 30.0, "INTC.US": 25.0, "NZDUSD": 0.6, "NZDJPY": 90.0,
         "USDCAD": 1.36, "AUDUSD": 0.66, "AUS200": 8000.0, "UK100": 8200.0, "NAS100": 19000.0, "GER40": 19000.0, "US30": 42000.0,
         "SOLUSD": 150.0, "XRPUSD": 0.6, "ADAUSD": 0.4, "DOGEUSD": 0.12}
BAR_DAYS = 30
ACCEPTANCE_CHECKS = 14


def _terms_row(template: dict, sym: str) -> dict:
    row = json.loads(json.dumps(template, default=str))
    price = PRICE[sym]
    mu = "1" if price > 50 else "1000"
    c = row["Terms"]["Contract"]
    c.update(Symbol=sym, QuoteAsset=ev.QUOTE_ASSET.get(sym, QUOTE.get(sym, "USD")), MinimumUnits=mu, VolumeStepUnits=mu,
             MaximumUnits=str(int(mu) * 100000), LotUnits="1" if price > 50 else "100000")
    unit = round(price / 20, 8)
    row["Terms"]["Margin"] = [{"Units": mu, "BuyMargin": str(unit * int(mu)), "SellMargin": str(unit * int(mu))}]
    row["Symbol"] = sym
    return row


def _bars(path: Path, sym: str, rnd: random.Random) -> None:
    px = PRICE[sym]
    tick = 10 ** (-(4 if px < 20 else 2))
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"])
        for k in range(BAR_DAYS * 288):
            o = px
            px = max(tick * 10, px * (1 + rnd.gauss(0, 0.0008)))
            hi, lo = max(o, px) * (1 + 0.0002), min(o, px) * (1 - 0.0002)
            sp = max(tick, px * 0.0001)
            dp = 5 if px < 20 else 3  # Core PriceScale 1e5: at most 5 decimals
            r = lambda v: ("%." + str(dp) + "f") % v
            w.writerow([T.START + k * T.M5, r(o), r(hi), r(lo), r(px), r(o + sp), r(hi + sp), r(lo + sp), r(px + sp), 5, 5])


def stage(work: Path) -> None:
    plain = work / "plain"
    (plain / "shared").mkdir(parents=True)
    d = RT.SyntheticFixture.get()
    shutil.copyfile(d / "ticks.bin.gz", plain / "annual-ticks.bin.gz")
    base_terms = T.custody_terms()
    (plain / "shared" / "terms.json").write_text(json.dumps(base_terms, default=str))
    template = next(r for r in base_terms if r["Symbol"] == "EURUSD")
    rnd = random.Random(20270101)
    runs, supp = [], []
    for rid, syms in SUPP_SYMBOLS.items():
        rd = plain / "supplemental" / ("run-" + rid)
        (rd / "bars").mkdir(parents=True)
        (rd / "contract_specs.json").write_text(json.dumps([_terms_row(template, s) for s in syms], default=str))
        for s in syms:
            _bars(rd / "bars" / (s + "-M5.csv"), s, rnd)
        runs.append({"runId": rid, "relDir": "supplemental/run-" + rid, "symbols": list(syms), "chunkCount": 13,
                     "windowUtc": ["2024-10-01T00:00:00Z", "2025-10-01T00:00:00Z"]})
        supp += syms
    sm = {"schema": "mxm.wave2.supplemental-dev-manifest.v1", "window": ["2024-10-01T00:00:00Z", "2025-10-01T00:00:00Z"],
          "baseSymbols": list(ev.ANNUAL_SYMBOLS), "supplementalSymbols": sorted(supp),
          "assembledRoster": sorted(list(ev.ANNUAL_SYMBOLS) + supp), "oosRowsSeen": 0, "runs": runs}
    (plain / "supplemental-manifest.json").write_text(json.dumps(sm))
    heads, arts = RT.PlanPinsAndManifest.metadata()
    r0.write_json(work / "r0-pins.json", r0.pins_record(heads, arts))


def run_job(work: Path) -> tuple[int, dict, str]:
    """evaluate -> workflow post-processing (revision.txt, SHA256SUMS) -> check-tree; returns (rc, doc, check-tree outcome)."""
    out = work / "evidence" / "unified-custody-evaluation"
    rc = r0.evaluate(work, out, require_isolation=False)
    doc = json.loads((out / r0.AGG_NAME).read_text())
    head = subprocess.run(["git", "-C", str(ROOT), "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()
    (out / "revision.txt").write_text(head + "\n")
    names = sorted(p.name for p in out.iterdir())
    (out / "SHA256SUMS").write_text("".join("%s  ./%s\n" % (RT.sha(out / n), n) for n in names))
    try:
        outcome = "rc=%d" % r0.check_tree(out)
    except SystemExit as e:
        outcome = str(e.code)
    return rc, doc, outcome


class SyntheticEndToEndAcceptance(unittest.TestCase):
    """No dispatch may happen unless this passes on identical code (CI gate)."""

    @classmethod
    def setUpClass(cls):
        cls._td = tempfile.TemporaryDirectory()
        work = Path(cls._td.name) / "work"
        stage(work)
        cls.rc, cls.doc, cls.outcome = run_job(work)

    @classmethod
    def tearDownClass(cls):
        cls._td.cleanup()

    def test_all_14_acceptance_checks_true_and_check_tree_valid(self):
        checks = self.doc["acceptance"]["checks"]
        self.assertEqual(len(checks), ACCEPTANCE_CHECKS)
        self.assertEqual(sorted(k for k, v in checks.items() if v is not True), [])
        self.assertTrue(self.doc["acceptance"]["pass"])
        self.assertEqual(self.rc, 0)
        self.assertEqual(self.outcome, "rc=0")

    def test_shape_matches_custody_roster(self):
        syms = self.doc["symbols"]
        self.assertEqual(len(syms), 38)
        self.assertEqual(sum(b["source"] == "TICKS" for b in syms.values()), 13)
        self.assertEqual(len(self.doc["records"]), 228)
        self.assertEqual(r0.sealed_hits(self.doc), [])

    def test_r0_universe_classes_match_core_gap_floor(self):
        """The R0 class labels agree with the Core classifier (AssetClassGapFloor) as applied by the tool to the same symbol."""
        floor = {"fx": 2.0, "index_eu_us": 2.5, "index_asia": 2.5, "crypto": 5.0}
        for s, (ac, _f) in r0.R0_UNIVERSE_CLASSES.items():
            blk = self.doc["symbols"][s]
            self.assertEqual(blk["assetClass"], ac, s)
            self.assertAlmostEqual(blk["gaps"]["gapFloorPct"], floor[ac], places=9, msg=s)


class PreFixReproduction(unittest.TestCase):
    """Run 53073496397 root cause: without the R0 universe classes, 13 supplemental symbols keep assetClass 'unknown'."""

    def test_status5_and_named_diagnostic_without_universe_classes(self):
        with tempfile.TemporaryDirectory() as td, unittest.mock.patch.object(r0, "R0_UNIVERSE_CLASSES", {}):
            work = Path(td) / "work"
            stage(work)
            rc, doc, outcome = run_job(work)
        self.assertEqual(rc, 5)
        self.assertTrue(doc["usableForR0"])
        self.assertEqual(sorted(k for k, v in doc["acceptance"]["checks"].items() if not v), ["termsPendingNeverUnknown"])
        self.assertEqual(outcome, "MXM_R0_TREE_ACCEPTANCE_NOT_PASSED:FALSE=termsPendingNeverUnknown")
        self.assertEqual(sorted(s for s, b in doc["symbols"].items() if b["assetClass"] == "unknown"), sorted(r0.R0_UNIVERSE_CLASSES_KEYS))


if __name__ == "__main__":
    unittest.main()
