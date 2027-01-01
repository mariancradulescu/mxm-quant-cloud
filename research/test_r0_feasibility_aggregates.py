"""R0 feasibility aggregates (D31+D06+D32) + D31 barDivergence Level 1 witnesses. SYNTHETIC data only, no network.

Run from the repository root with dotnet 10 on PATH, after building research/R0Aggregates (Release):
    python -m unittest research.test_r0_feasibility_aggregates -v
"""
from __future__ import annotations

import copy
import re
import unittest.mock
import csv
import hashlib
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import r0_feasibility_aggregates as r0  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402

# research/fixtures/d31_bar_divergence_expected_synthetic_seed11.json was produced by CTRADER on
# gen_records(days=70, seed=11) -> aggregate_ticks; these are the fixture digests recorded next to it (fixture_meta.json).
FIXTURE_H1_SHA = "5e92730aa442b42d6cee4d3bf460a056f7281ee2a6040dc07d40295cf2f7ed3f"
FIXTURE_M5_SHA = "1ddde2d2b2073e21cc7d7bd0bcb5ebb1a85f06b8c92cefa08a245aa9ef84ae17"
FIXTURE_TERMS_SHA = "ade0ae94e3e46be857c804873621dc65916671dc1922b9544c9ac3f7cc337eef"
FIXTURE_DAYS, FIXTURE_SEED = 70, 11


def sha(p: Path) -> str:
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()


def tool(*args) -> subprocess.CompletedProcess:
    return subprocess.run(["dotnet", str(r0.TOOL_DLL), *args], capture_output=True, text=True, timeout=1800)


def strip_spread(src: Path, dst: Path) -> None:
    with open(src, newline="") as f, open(dst, "w", newline="") as g:
        rd = csv.reader(f)
        hdr = next(rd)
        assert hdr[-2:] == ["spread_mean_bps", "spread_max_bps"], hdr
        g.write(",".join(hdr[:-2]) + "\n")
        for row in rd:
            g.write(",".join(row[:-2]) + "\n")


class SyntheticFixture:
    _dir = None

    @classmethod
    def get(cls) -> Path:
        if cls._dir is None:
            d = Path(tempfile.mkdtemp(prefix="r0-d31-fixture-"))
            T.write_ticks(d / "ticks.bin.gz", T.gen_records(days=FIXTURE_DAYS, seed=FIXTURE_SEED))
            ev.aggregate_ticks([d / "ticks.bin.gz"], T.SY, d / "h1.csv", d / "m5.csv")
            T.norm_file(d / "terms.json", T.custody_terms())
            cls._dir = d
        return cls._dir


class CSharpTool(unittest.TestCase):
    def test_selftest(self):
        p = tool("--selftest")
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIn("R0_SELFTEST_OK", p.stdout)

    def test_bar_parity_identical_and_first_diff_line(self):
        with tempfile.TemporaryDirectory() as td:
            td = Path(td)
            T.write_ticks(td / "t.bin.gz", T.gen_records(days=3, seed=5))
            res = r0.bar_parity(td / "t.bin.gz", list(T.SY), td)
            self.assertEqual(res["status"], "IDENTICAL", res)
            a, b = td / "a.csv", td / "b.csv"
            a.write_text("x\ny\nz\n")
            b.write_text("x\ny\nZ\n")
            self.assertEqual(r0.first_diff_line(a, b), 3)
            b.write_text("x\ny\n")
            self.assertEqual(r0.first_diff_line(a, b), 3)
            self.assertEqual(r0.first_diff_line(a, a), -1)

    def test_bar_parity_mismatch_is_reported(self):
        from unittest import mock
        real = ev.aggregate_ticks

        def skewed(files, syms, h1, m5):
            real(files, syms, h1, m5)
            lines = Path(h1).read_bytes().splitlines(keepends=True)
            lines[5] = lines[5].replace(b",", b";", 1)
            Path(h1).write_bytes(b"".join(lines))
        with tempfile.TemporaryDirectory() as td, mock.patch.object(ev, "aggregate_ticks", skewed):
            td = Path(td)
            T.write_ticks(td / "t.bin.gz", T.gen_records(days=2, seed=3))
            res = r0.bar_parity(td / "t.bin.gz", list(T.SY), td)
            self.assertEqual((res["status"], res["h1FirstDiffLine"], res["m5FirstDiffLine"]), ("MISMATCH", 6, -1), res)

    def test_parity_requires_exactly_13_symbols(self):
        with tempfile.TemporaryDirectory() as td:
            with self.assertRaises(SystemExit):
                r0.bar_parity(Path(td) / "none.bin.gz", list(T.SY)[:12], Path(td))

    def test_unknown_mode_is_usage(self):
        self.assertEqual(tool("nope").returncode, 64)


class D31Reference(unittest.TestCase):
    def test_vendored_reference_hashes(self):
        self.assertEqual(sha(r0.REFERENCE_MODULE), r0.REFERENCE_SHA256)
        self.assertEqual(sha(r0.EXPECTED_SYNTHETIC), r0.EXPECTED_SYNTHETIC_SHA256)

    def test_reference_hash_guard(self):
        from unittest import mock
        with mock.patch.object(r0, "REFERENCE_SHA256", "0" * 64), self.assertRaises(SystemExit):
            r0._reference()

    def test_fixture_is_ctrader_fixture(self):
        d = SyntheticFixture.get()
        self.assertEqual((sha(d / "h1.csv"), sha(d / "m5.csv"), sha(d / "terms.json")), (FIXTURE_H1_SHA, FIXTURE_M5_SHA, FIXTURE_TERMS_SHA))

    def test_core_port_bars_reproduce_expected_synthetic_exactly(self):
        """The job path (Core-port C# aggregation -> DivergenceEmitter -> per-symbol vendored reference -> merge) must equal
        CTRADER's expected_synthetic.json exactly (Decimal strings), with the intrabar tick spread columns removed because the
        expected file was produced without them. Includes one shuffled re-run (shuffle invariance of this section)."""
        d = SyntheticFixture.get()
        with tempfile.TemporaryDirectory() as td:
            td = Path(td)
            emit, stripped = td / "emit", td / "stripped"
            p = tool("divergence-csv", "--ticks", str(d / "ticks.bin.gz"), "--symbols", ",".join(T.SY), "--from", str(r0.DEV_FROM_MS),
                     "--to", str(r0.DEV_UNTIL_MS), "--terms", str(d / "terms.json"), "--out-dir", str(emit))
            self.assertEqual(p.returncode, 0, p.stderr)
            stripped.mkdir()
            for f in emit.glob("*-*.csv"):
                strip_spread(f, stripped / f.name)
            jobs = [(str(stripped / (s + "-H1.csv")), str(stripped / (s + "-M5.csv")), str(d / "terms.json"), None, list(T.SY), i == 0)
                    for i, s in enumerate(sorted(T.SY))]
            import concurrent.futures as cf
            with cf.ProcessPoolExecutor() as ex:
                outs = list(ex.map(r0._ref_one, jobs))
            got = r0.merge_reference_outputs(outs)
            expected = json.loads(r0.EXPECTED_SYNTHETIC.read_text())
            self.assertEqual(json.dumps(got, sort_keys=True, indent=1), json.dumps(expected, sort_keys=True, indent=1))
            # spread columns present -> the full job section (with COORDINATOR suppression) is well-formed and validates
            full = r0.bar_divergence(emit, d / "terms.json", list(T.SY), list(T.SY))
            r0._check_suppression(full, "$.barDivergence")
            self.assertEqual(set(full["symbols"]), set(T.SY))
            some = full["symbols"]["EURUSD"]["tf"]["H1"]
            self.assertEqual(some["intrabarSpreadMeanBps"]["n"], some["spreadCloseBps"]["n"])


class EmitterRows(unittest.TestCase):
    def test_one_sided_rows_and_intrabar_spread(self):
        """Hand-built EURUSD ticks: hour 0 both sides with a varying spread (mean < max), hour 2 BID only (count-only bucket)."""
        o = list(T.SY).index("EURUSD")
        t0 = r0.DEV_FROM_MS
        recs = []
        for m, spr in enumerate((10, 50, 10, 10)):
            at = t0 + m * 60_000 + 500
            recs += [(at, o, 0, 108000), (at + 1, o, 1, 108000 + spr)]
        for m in range(3):
            recs.append((t0 + 2 * 3_600_000 + m * 60_000 + 7, o, 0, 108100 + m))
        recs.sort()
        with tempfile.TemporaryDirectory() as td:
            td = Path(td)
            T.write_ticks(td / "t.bin.gz", recs)
            T.norm_file(td / "terms.json", T.custody_terms())
            p = tool("divergence-csv", "--ticks", str(td / "t.bin.gz"), "--symbols", ",".join(T.SY), "--from", str(r0.DEV_FROM_MS),
                     "--to", str(r0.DEV_UNTIL_MS), "--terms", str(td / "terms.json"), "--out-dir", str(td / "div"))
            self.assertEqual(p.returncode, 0, p.stderr)
            with open(td / "div" / "EURUSD-H1.csv", newline="") as f:
                rows = {int(r["open_ms"]): r for r in csv.DictReader(f)}
            self.assertEqual(sorted(rows), [t0, t0 + 2 * 3_600_000])
            both, bid_only = rows[t0], rows[t0 + 2 * 3_600_000]
            self.assertEqual((bid_only["bid_c"], bid_only["ask_c"], bid_only["bid_ticks"], bid_only["ask_ticks"]), ("1.08102", "", "3", ""))
            self.assertEqual((bid_only["spread_mean_bps"], bid_only["spread_max_bps"]), ("", ""))
            self.assertLess(float(both["spread_mean_bps"]), float(both["spread_max_bps"]))
            self.assertAlmostEqual(float(both["spread_max_bps"]), 50 / 108025 * 1e4, delta=0.05)


class Acceptance(unittest.TestCase):
    @staticmethod
    def doc38():
        names = list(T.SY) + ["NatGas", "AMZN.US"] + ["S%02d" % i for i in range(23)]
        src = {n: ("TICKS" if n in T.SY else "M5_EDGE_SAMPLE") for n in names}
        syms = {n: {"source": src[n], "spreadWeighting": "TIME_WEIGHTED_1MIN_LAST_QUOTE" if src[n] == "TICKS" else "M5_EDGE_SAMPLE",
                    "assetClass": "fx", "factor": "fx", "termsStatus": "CAPTURED"} for n in names}
        recs = [{"symbol": n, "oos_rows_seen": 0, "prefix_rows_used": 0, "source": src[n]} for n in names for _ in range(6)]
        return {"parityStatus": "IDENTICAL", "usableForR0": True, "usableForR0Reasons": [], "oos_rows_seen": 0, "prefix_rows_used": 0,
                "symbols": syms, "records": recs, "runtime": {"totalSeconds": 3600},
                "provenance": {"parity": {"symbols": 13, "h1Sha256Py": "a" * 64, "h1Sha256Cs": "a" * 64, "m5Sha256Py": "b" * 64, "m5Sha256Cs": "b" * 64},
                               "data": {"pinNegativeControl": "PASSED"}, "code": {"gitHeadCommit": "c" * 40}},
                "barDivergence": {"referenceSha256": r0.REFERENCE_SHA256, "implementation": "VENDORED_CTRADER_REFERENCE_ON_CORE_PORT_BARS",
                                  "symbols": {n: {} for n in names}}}

    def test_section7_all_pass_and_each_criterion_breaks(self):
        base = self.doc38()
        self.assertTrue(r0.acceptance(base)["pass"], r0.acceptance(base)["checks"])
        breakers = {
            "parityIdentical13": lambda d: d["provenance"]["parity"].update(symbols=12),
            "usableForR0": lambda d: d.update(usableForR0Reasons=["X"]),
            "oosPrefixZero": lambda d: d["records"][7].update(prefix_rows_used=1),
            "symbols38": lambda d: d["symbols"].pop("S00"),
            "records228": lambda d: d["records"].pop(),
            "sourceCoherent": lambda d: d["symbols"]["EURUSD"].update(spreadWeighting="M5_EDGE_SAMPLE"),
            "equitiesEnergyPresent": lambda d: d["symbols"].update({"Spot2": d["symbols"].pop("SpotBrent")}),
            "pinNegativeControlPassed": lambda d: d["provenance"]["data"].update(pinNegativeControl="NOT_RUN"),
            "referenceSha": lambda d: d["barDivergence"].update(referenceSha256="0" * 64),
            "runtimeWithin180Min": lambda d: d["runtime"].update(totalSeconds=180 * 60 + 1),
            "termsPendingNeverUnknown": lambda d: d["symbols"]["S01"].update(termsStatus="CAPTURED_X"),
            "gitHeadCommitRecorded": lambda d: d["provenance"]["code"].update(gitHeadCommit=""),
            "zeroSealedFields": lambda d: d["records"][3].update(swapPerNight={"long": 0.1}),
        }
        for name, brk in breakers.items():
            d = copy.deepcopy(base)
            brk(d)
            res = r0.acceptance(d)
            self.assertFalse(res["checks"][name], name)
            self.assertFalse(res["pass"], name)
        with unittest.mock.patch.object(r0, "MAX_BYTES", 10):
            self.assertFalse(r0.acceptance(copy.deepcopy(base))["checks"]["sizeWithin40MiB"])


class CloudTierSourcePin(unittest.TestCase):
    def test_replica_matches_cloud_source_text(self):
        """QUANT m-4 (declared honestly): the Cloud resolver is not executable here (cAlgo); its two statements are pinned by text,
        inside the declared line range, and the replica carries the same expression and the same <= 0 rejection."""
        cloud = (ROOT / "src" / "Mxm.Cloud" / "CloudContractTermsResolver.cs").read_text().splitlines()
        rng = re.search(r":(\d+)-(\d+)$", "src/Mxm.Cloud/CloudContractTermsResolver.cs:151-194")
        lo, hi = int(rng.group(1)), int(rng.group(2))
        window = "\n".join(cloud[lo - 1:hi])
        self.assertIn("volThresholdEur = checked(volThresholdUsd * usdToAccountRate);", window)
        self.assertIn("if (volThresholdEur <= 0m)", window)
        replica = (ROOT / "research" / "R0Aggregates" / "R0Engine.cs").read_text()
        self.assertIn('public const string Source = "src/Mxm.Cloud/CloudContractTermsResolver.cs:151-194";', replica)
        self.assertIn("volThresholdEur = checked(volumeUsd * usdToAccountRate);", replica)
        self.assertIn("if (volThresholdEur <= 0m) return null;", replica)


class EndToEnd(unittest.TestCase):
    def test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free(self):
        """Ticks-only synthetic plan through the real aggregate mode + barDivergence, then the strict validator."""
        d = SyntheticFixture.get()
        with tempfile.TemporaryDirectory() as td:
            td = Path(td)
            plan = {"schema": r0.PLAN_SCHEMA, "fromMs": r0.DEV_FROM_MS, "toMs": r0.DEV_UNTIL_MS, "tickFile": str(d / "ticks.bin.gz"),
                    "tickSymbols": list(T.SY), "barSources": [], "terms": str(d / "terms.json"),
                    "parity": {"status": "IDENTICAL", "symbols": len(T.SY), "h1FirstDiffLine": 0, "m5FirstDiffLine": 0,
                               "h1Sha256Py": "0" * 64, "h1Sha256Cs": "0" * 64, "m5Sha256Py": "0" * 64, "m5Sha256Cs": "0" * 64},
                    "slippageBpsPerSide": r0.SLIPPAGE_BPS_PER_SIDE,
                    "dataProvenance": {"tickFileSha256": sha(d / "ticks.bin.gz"), "supplementalManifestSha256": "0" * 64,
                                       "termsSourceSha256": sha(d / "terms.json"), "evidenceBranchCommits": {}, "supplementalArtifacts": {},
                                       "pinNegativeControl": "NOT_RUN", "baseCacheRunId": 1},
                    "codeProvenance": r0.code_provenance(), "exoticExcluded": [], "divergenceDir": str(td / "div")}
            (td / "plan.json").write_text(json.dumps(plan))
            p = tool("aggregate", "--plan", str(td / "plan.json"), "--out", str(td / "agg.json"))
            self.assertEqual(p.returncode, 0, p.stderr)
            doc = json.loads((td / "agg.json").read_text())
            doc["barDivergence"] = r0.bar_divergence(td / "div", d / "terms.json", sorted(doc["symbols"]), list(T.SY))
            full = copy.deepcopy(doc)
            r0.public_projection(doc)
            r0.finalize(doc, {"paritySeconds": 1, "aggregateSeconds": 2, "divergenceSeconds": 3, "totalSeconds": 6})
            r0.validate(doc)
            acc = doc["acceptance"]["checks"]
            # synthetic: 13 tick symbols only, no pins => the single-run acceptance must FAIL on exactly these criteria
            self.assertFalse(doc["acceptance"]["pass"])
            self.assertEqual(sorted(k for k, v in acc.items() if not v),
                             ["equitiesEnergyPresent", "pinNegativeControlPassed", "records228", "symbols38"])
            for s, blk in doc["symbols"].items():
                g = blk["gaps"]
                self.assertIn(g["gapP99Status"], ("OK", "SUPPRESSED_LOW_N", "NO_GAPS"))
                self.assertGreaterEqual(g["wclGapBasisPct"], g["gapFloorPct"])
            # AUDITOR M-A / DIRECTOR M-10: the internal (C#) document does carry the sealed terms, the public one carries none of them.
            self.assertTrue(r0.sealed_hits(full))
            self.assertTrue(any("economics" in h for h in r0.sealed_hits(full)))
            self.assertEqual(r0.sealed_hits(doc), [])
            self.assertTrue(acc["zeroSealedFields"])
            self.assertEqual(doc["correlation"]["universe"], "ALL_SYMBOLS")
            # AUDITOR W3: any sealed key or value, normalized (casefold, strip _ - . space), anywhere in the public JSON is rejected.
            first = next(iter(doc["symbols"]))
            for kind, item in [("key", k) for k in ("SWAP_FREE_ACCT", "AccountSwapFree", "accountSwapFree", "swapLong", "Swap-Short",
                                                    "commissionRtBps", "COMMISSION_floor_eur", "commRtBps", "marginPerUnitEur", "Margin_Per-Unit.Eur",
                                                    "accountPreciseLeverage", "leverage", "tieredMarginMinLotEur", "ddBlocajCore", "ddEffAtMinLot",
                                                    "wclMinEur", "passesMinLot", "crt50Bps", "fracAbsRetGtKxCostRt", "volumesAtMarginPctOf300",
                                                    "economics", "notionalEur", "feeEur", "acctType", "cost")] +                               [("value", v) for v in ("SWAP_FREE_ACCT", "swap-free", "Swap Free", "COMMISSION_PER_SIDE", "MARGIN_LINEAR",
                                                      "LEVERAGE_1_30", "PASSES_MIN_LOT", "DD_BLOCAJ_CORE", "ACCT_HEDGED")]:
                for where in ("coverage", "record", "barDivergence"):
                    bad = copy.deepcopy(doc)
                    node = {"coverage": bad["symbols"][first]["coverage"], "record": bad["records"][0]["gaps"],
                            "barDivergence": bad["barDivergence"]["config"]}[where]
                    if kind == "key":
                        node[item] = 1
                    else:
                        node["note"] = item
                    bad["acceptance"] = r0.acceptance(bad)  # recomputed, so only the walker's sealed scan can fire
                    self.assertFalse(bad["acceptance"]["checks"]["zeroSealedFields"], (kind, item, where))
                    with self.assertRaises(SystemExit, msg=(kind, item, where)) as cm:
                        r0.validate(bad)
                    self.assertIn("SEALED_KEY" if kind == "key" else "SEALED_VALUE", str(cm.exception.code), (kind, item, where))
                    self.assertTrue(r0.sealed_hits(bad), (kind, item, where))
            # the projection is the only thing standing between the internal document and the public one
            leaked = copy.deepcopy(full)
            r0.finalize(leaked, {"paritySeconds": 1, "aggregateSeconds": 2, "divergenceSeconds": 3, "totalSeconds": 6})
            self.assertFalse(leaked["acceptance"]["checks"]["zeroSealedFields"])
            with self.assertRaises(SystemExit):
                r0.validate(leaked)
            for key, val in (("acceptance", {"criteria": "QUANT_REVIEW_PR1310_S7", "checks": {}, "pass": True, "manual": []}),
                             ("runtime", {"totalSeconds": 6})):
                bad = copy.deepcopy(doc)
                bad[key] = val
                with self.assertRaises(SystemExit, msg=key):
                    r0.validate(bad)
            bad = copy.deepcopy(doc)
            g = next(iter(bad["symbols"].values()))["gaps"]
            g["gapP99Status"] = "SUPPRESSED_LOW_N"
            g["gapP99Pct"] = None
            g["wclGapBasisPct"] = g["gapFloorPct"]
            g["gapMaxWithFloor"] = g["gapFloorPct"] + 1.0
            with self.assertRaises(SystemExit):
                r0.validate(bad)
            # AUDITOR m-4 (P10): the WCL gap basis can never sit below the class floor
            bad = copy.deepcopy(doc)
            g = next(iter(bad["symbols"].values()))["gaps"]
            g["wclGapBasisPct"] = g["gapFloorPct"] - 0.01
            bad["acceptance"] = r0.acceptance(bad)
            with self.assertRaises(SystemExit) as cm:
                r0.validate(bad)
            self.assertIn("GAP_BASIS", str(cm.exception.code))
            bad = copy.deepcopy(doc)
            bad["barDivergence"]["suppressionPolicy"]["p99BelowN"] = 30
            with self.assertRaises(SystemExit):
                r0.validate(bad)
            for key, val in (("oos_rows_seen", 1), ("prefix_rows_used", 1), ("usableForR0", not doc["usableForR0"]), ("parityStatus", "MISMATCH")):
                bad = copy.deepcopy(doc)
                bad[key] = val
                with self.assertRaises(SystemExit, msg=key):
                    r0.validate(bad)
            # spec M16: the strict validator rejects an unknown key at top level and inside a record
            for where in ("top", "record"):
                bad = copy.deepcopy(doc)
                (bad if where == "top" else bad["records"][0])["unknownExtraKey"] = 1
                with self.assertRaises(SystemExit, msg=where) as cm:
                    r0.validate(bad)
                self.assertIn("TOP_KEYS" if where == "top" else "RECORD_KEYS", str(cm.exception.code))
            # spec M20 (validator side): usableForR0 must equal (parity IDENTICAL and no reasons); acceptance recomputed so only this rule can fire
            bad = copy.deepcopy(doc)
            bad["usableForR0"] = not doc["usableForR0"]
            bad["acceptance"] = r0.acceptance(bad)
            with self.assertRaises(SystemExit) as cm:
                r0.validate(bad)
            self.assertIn("USABLE_FLAG_INCONSISTENT", str(cm.exception.code))
            # spec M19: an integer above 1e12 (e.g. a disguised ms timestamp) is rejected by the generic int check
            bad = copy.deepcopy(doc)
            stack, hit = [bad], None
            while stack and hit is None:
                node = stack.pop()
                if isinstance(node, dict):
                    if isinstance(node.get("barsM5"), int):
                        hit = node
                    stack.extend(node.values())
                elif isinstance(node, list):
                    stack.extend(node)
            self.assertIsNotNone(hit)
            hit["barsM5"] = 10 ** 12 + 1
            with self.assertRaises(SystemExit) as cm:
                r0.validate(bad)
            self.assertIn("INT_TOO_LARGE", str(cm.exception.code))
            # whole-tree upload allowlist (same layout the workflow writes: revision.txt + sha256sum ./name)
            def tree(extra: bool, d: dict, name: str) -> Path:
                t = td / name
                t.mkdir()
                r0.write_json(t / r0.AGG_NAME, d)
                r0.write_json(t / r0.RECEIPT_NAME, r0.receipt(d, sha(t / r0.AGG_NAME)))
                (t / "revision.txt").write_text("a" * 40 + "\n")
                if extra:
                    (t / "bars.csv").write_text("x\n")
                names = sorted(p.name for p in t.iterdir())
                (t / "SHA256SUMS").write_text("".join("%s  ./%s\n" % (sha(t / n), n) for n in names))
                return t
            # QUANT R-1: the synthetic fixture fails section 7 (38 symbols etc.), so check-tree must refuse it as VALID output.
            self.assertFalse(doc["acceptance"]["pass"])
            self.assertTrue(doc["usableForR0"])
            t = tree(False, doc, "tree-not-accepted")
            with self.assertRaises(SystemExit) as cm:
                r0.check_tree(t)
            # run 53073496397 follow-up: the code names exactly the false checks (names only, fixed list order)
            self.assertEqual(str(cm.exception.code),
                             "MXM_R0_TREE_ACCEPTANCE_NOT_PASSED:FALSE=symbols38,records228,equitiesEnergyPresent,pinNegativeControlPassed")
            self.assertFalse(t.exists())
            # A run whose section 7 checks all pass (acceptance patched to all-true, recomputed consistently by the validator) is VALID.
            real_acceptance = r0.acceptance
            def all_pass(d):
                a = real_acceptance(d)
                return {**a, "checks": {k: True for k in a["checks"]}, "pass": True}
            with unittest.mock.patch.object(r0, "acceptance", all_pass):
                ok = copy.deepcopy(doc)
                ok["acceptance"] = all_pass(ok)
                self.assertEqual(r0.check_tree(tree(False, ok, "tree")), 0)
                # spec M17: an extra file is refused by the per-file allowlist check itself (explicit code), and the tree is deleted
                t = tree(True, ok, "tree-extra")
                with self.assertRaises(SystemExit) as cm:
                    r0.check_tree(t)
                self.assertEqual(str(cm.exception.code), "MXM_R0_TREE_NOT_ALLOWLISTED:bars.csv")
                self.assertFalse(t.exists())
                # usableForR0 == false (parity mismatch) => explicit refusal even when acceptance is (forced) true
                bad = copy.deepcopy(ok)
                bad["parityStatus"] = "MISMATCH"
                bad["usableForR0"] = False
                bad["usableForR0Reasons"] = ["PARITY_MISMATCH"]
                bad["acceptance"] = all_pass(bad)
                t = tree(False, bad, "tree-not-usable")
                with self.assertRaises(SystemExit) as cm:
                    r0.check_tree(t)
                self.assertEqual(str(cm.exception.code), "MXM_R0_TREE_NOT_USABLE_FOR_R0")
                self.assertFalse(t.exists())
                # AUDITOR M-A, section 7/10 "zero sealed fields" enforced by check-tree with its own code (m-1 superseded: the dd
                # fields are sealed, so check-tree no longer reads wclMinEur/ddBlocajCore at all; their presence is itself refused).
                for key, val in (("AccountSwapFree", False), ("wclMinEur", 1.0), ("ddBlocajCore", 0.2), ("note", "SWAP_FREE_ACCT")):
                    bad = copy.deepcopy(ok)
                    bad["symbols"][next(iter(bad["symbols"]))]["coverage"][key] = val
                    t = tree(False, bad, "tree-sealed-" + key)
                    with self.assertRaises(SystemExit) as cm:
                        r0.check_tree(t)
                    self.assertTrue(str(cm.exception.code).startswith("MXM_R0_TREE_SEALED_FIELD:"), cm.exception.code)
                    self.assertFalse(t.exists())


class AcceptanceDiagnostic(unittest.TestCase):
    """Run 53073496397 follow-up: on exit 5 the FAILED-DIAGNOSTIC carries the names of the false checks, and nothing else."""
    def test_names_list_covers_every_check_exactly(self):
        self.assertEqual(set(r0.ACCEPTANCE_CHECK_NAMES), set(r0.acceptance(Acceptance.doc38())["checks"]))
        self.assertEqual(len(r0.ACCEPTANCE_CHECK_NAMES), 14)

    def test_suffix_names_only_no_values(self):
        base = Acceptance.doc38()
        self.assertEqual(r0.acceptance_false_suffix(base), "")
        d = copy.deepcopy(base)
        d["symbols"]["S01"]["assetClass"] = "unknown"
        d["runtime"]["totalSeconds"] = 180 * 60 + 1
        self.assertEqual(r0.acceptance_false_suffix(d), ":FALSE=runtimeWithin180Min,termsPendingNeverUnknown")
        # a sealed or arbitrary value in the document can never reach the suffix
        d["records"][0]["swapPerNight"] = {"SWAP_FREE_ACCT": 1}
        suf = r0.acceptance_false_suffix(d)
        self.assertEqual(suf, ":FALSE=runtimeWithin180Min,termsPendingNeverUnknown,zeroSealedFields")
        self.assertRegex(suf, r"^:FALSE=[A-Za-z0-9]+(,[A-Za-z0-9]+)*$")
        self.assertEqual(r0.sealed_hits({"k": suf}), [])
        line = "SystemExit: MXM_R0_TREE_ACCEPTANCE_NOT_PASSED" + suf
        y = (ROOT / ".github/workflows/mxm-custody-evaluation-and-research.yml").read_text()
        pat = re.search(r"grep -oE '([^']+)'", y[y.index("check-tree --dir evidence/unified-custody-evaluation"):]).group(1)
        out = subprocess.run(["grep", "-oE", pat], input=line, capture_output=True, text=True).stdout.strip()
        self.assertEqual(out, "MXM_R0_TREE_ACCEPTANCE_NOT_PASSED" + suf)


    def test_e2e_synthetic_acceptance_is_a_ci_gate(self):
        """DIRECTOR: no dispatch without the E2E synthetic acceptance run passing in CI on identical code."""
        v = (ROOT / ".github/workflows/verify.yml").read_text()
        blk = v[v.index("python -m unittest research.test_r0_feasibility_aggregates -v"):]
        self.assertIn("python -m unittest research.test_r0_e2e_synthetic_acceptance -v", blk.split("\n      - name:")[0])


class R0UniverseClasses(unittest.TestCase):
    def test_only_unknown_labels_of_mapped_symbols_are_replaced(self):
        self.assertEqual(r0._r0_class({"symbol": "NZDJPY", "assetClass": "unknown", "factor": "UNKNOWN_NZDJPY"}),
                         {"symbol": "NZDJPY", "assetClass": "fx", "factor": "JPY"})
        keep = {"symbol": "NZDJPY", "assetClass": "fx", "factor": "NZD"}
        self.assertEqual(r0._r0_class(dict(keep)), keep)
        other = {"symbol": "ZZZUSD", "assetClass": "unknown", "factor": "UNKNOWN_ZZZUSD"}
        self.assertEqual(r0._r0_class(dict(other)), other)  # the guard stays fatal for anything outside the preregistered map
        self.assertEqual(len(r0.R0_UNIVERSE_CLASSES), 13)


class WorkflowR1(unittest.TestCase):
    """QUANT R-1: the R0 VALID artifact is uploaded only on job success; failure diagnostics have a FAILED-DIAGNOSTIC name."""
    def test_valid_upload_success_only_and_failed_diagnostic_named(self):
        y = (ROOT / ".github/workflows/mxm-custody-evaluation-and-research.yml").read_text()
        steps = y.split("\n      - ")
        valid = [s for s in steps if "profile == 'r0_feasibility_aggregates'" in s and "upload-artifact" in s and "name: mxm-unified-custody-evaluation" in s]
        self.assertEqual(len(valid), 1)
        cond = re.search(r"if: (.+)", valid[0]).group(1).strip()
        # AUDITOR m-4 (P3): the exact condition, nothing appended (no "|| !cancelled()", no always())
        self.assertEqual(cond, "success() && fromJSON(needs.technical.outputs.plan).profile == 'r0_feasibility_aggregates' "
                               "&& hashFiles('evidence/unified-custody-evaluation/SHA256SUMS') != ''")
        generic = [s for s in steps if "upload-artifact" in s and "name: mxm-unified-custody-evaluation" in s and s not in valid]
        self.assertEqual(len(generic), 1)
        self.assertIn("profile != 'r0_feasibility_aggregates'", generic[0])
        diag = [s for s in steps if "upload-artifact" in s and "profile == 'r0_feasibility_aggregates'" in s and s not in valid]
        self.assertEqual(len(diag), 1)
        self.assertRegex(diag[0], r"if: failure\(\) && ")
        self.assertIn("name: mxm-r0-feasibility-aggregates-FAILED-DIAGNOSTIC", diag[0])
        self.assertNotIn("unified-custody-evaluation/", diag[0].split("path:")[1].splitlines()[0])

    def test_failed_diagnostic_keeps_full_code_and_real_evaluate_status(self):
        """AUDITOR m-7: full code (with its suffix) and the evaluate exit code as it was before status=1."""
        y = (ROOT / ".github/workflows/mxm-custody-evaluation-and-research.yml").read_text()
        blk = y[y.index("check-tree --dir evidence/unified-custody-evaluation"):]
        blk = blk[:blk.index("check-tree-codes.txt") + 30]
        self.assertLess(blk.index("evaluate_status=$status"), blk.index("status=1"))
        self.assertIn('echo "evaluateStatus=$evaluate_status"', blk)
        self.assertIn("grep -oE 'MXM_R0_[A-Z0-9_]+(:", blk)
        m = re.search(r"grep -oE '([^']+)'", blk)
        line = "SystemExit: MXM_R0_TREE_SEALED_FIELD:$.symbols.EURUSD.coverage.AccountSwapFree"
        out = subprocess.run(["grep", "-oE", m.group(1)], input=line, capture_output=True, text=True).stdout.strip()
        self.assertEqual(out, "MXM_R0_TREE_SEALED_FIELD:$.symbols.EURUSD.coverage.AccountSwapFree")
        ev_line = [ln for ln in y.splitlines() if '"research.r0_feasibility_aggregates", "evaluate"' in ln]
        self.assertEqual(len(ev_line), 1)
        self.assertNotIn("check=True", ev_line[0])
        self.assertIn(".returncode", ev_line[0])


class Suppression(unittest.TestCase):
    def test_policy(self):
        node = {"a": {"n": 29, "p50": "1", "p90": "2", "p99": "3", "max": "4", "firstOpenMsOnlyFirst": 1},
                "b": {"n": 99, "p90": "2", "p99": "3", "max": "4"}, "c": {"n": 100, "p99": "3", "max": "4"},
                "d": {"n": 0, "max": None}}
        out = r0.apply_suppression(copy.deepcopy(node))
        S = r0.SUPPRESSED
        self.assertEqual(out["a"], {"n": 29, "p50": "1", "p90": S, "p99": S, "max": S, "firstOpenMsOnlyFirst": S})
        self.assertEqual(out["b"], {"n": 99, "p90": "2", "p99": S, "max": "4"})
        self.assertEqual(out["c"], node["c"])
        self.assertEqual(out["d"], {"n": 0, "max": None})
        r0._check_suppression(out, "$")
        for bad in ({"n": 99, "p99": "1"}, {"n": 29, "p90": "1"}, {"n": 5, "max": "1"}, {"n": 5, "firstOpenMsOnlySecond": 7}):
            with self.assertRaises(SystemExit):
                r0._check_suppression({"x": [bad]}, "$")

    def test_merge_rejects_duplicates_and_empty(self):
        o = {"schema": "s", "symbols": {"A": {}}, "errors": [], "inputs": {"H1": {"rows": 1, "symbols": 1, "minOpenMs": 5, "maxOpenMs": 9}}}
        with self.assertRaises(SystemExit):
            r0.merge_reference_outputs([o, copy.deepcopy(o)])
        with self.assertRaises(SystemExit):
            r0.merge_reference_outputs([])
        o2 = copy.deepcopy(o)
        o2["symbols"] = {"B": {}}
        o2["inputs"]["H1"].update(minOpenMs=3, maxOpenMs=7)
        m = r0.merge_reference_outputs([o, o2])
        self.assertEqual(m["inputs"]["H1"], {"rows": 2, "symbols": 2, "minOpenMs": 3, "maxOpenMs": 9})


class PublicProjection(unittest.TestCase):
    """AUDITOR M-A / DIRECTOR M-10: every sealed item of the internal document is removed (or neutralized) by the projection."""
    @staticmethod
    def internal():
        cost_rt = {k: 1.0 for k in ("spreadP50Bps", "spreadP90Bps", "commRtBps", "slipRtBps", "crt50Bps", "crt90Bps", "slipRtBpsCore",
                                    "crt50BpsCore", "crt90BpsCore", "spreadTimeFracGt25Bps", "spreadTimeFracGt50Bps")}
        cost_rt.update(commSource="CORE_NATIVE_BROKER_COSTS_MIN_LOT_ANNUAL_REF", slipSource="S", slipSourceCore="C")
        cell = {"symbols": ["X"], "passesMinLot": {"X": {"default": True}}, "byPeriod": {}, "minPairN": 200}
        return {
            "symbols": {"X": {"termsStatus": "COMMISSION_FLOOR_ONLY", "economics": {"swap": {"status": "SWAP_FREE_ACCT"}, "marginPerUnitEur": 1.0},
                              "passesMinLot": {"default": True}, "passesMinLotByH": {"H1": True}, "tierStatus": "LEVERAGE_TIERS_NOT_COLLECTED",
                              "costThresholds": {"crt50": 1.0}, "costRt": cost_rt, "coverage": {"days": 1}}},
            "records": [{"symbol": "X", "fracAbsRetGtKxCostRt": {}, "swapPerNight": {"long": 0.1}, "volumes": {}, "volumesAtMarginPctOf300": {},
                         "passesMinLot": {"default": True},
                         "costRtBps": {"spread": 1.0, "commission": 2.0, "slippage": 0.5, "total": 3.5, "slippageCore": 0.6, "totalCore": 3.6}}],
            "rules": {"passesMinLot": {"maxMarginEur": 150}, "marginPctOf300": [10], "ddEffFloorFractions": [0.1], "minPairN": 200},
            "provenance": {"coreSources": {"commission": "src/Mxm.Core/A.cs", "swap": "src/Mxm.Core/B.cs", "minLotLimits": "src/Mxm.Core/C.cs",
                                           "tierConversion": "src/Mxm.Cloud/D.cs", "gapFloor": "src/Mxm.Core/E.cs"},
                           "declaredDivergences": ["LEVERAGE_TIERS_NOT_COLLECTED_LINEAR_MARGIN_D13", "PASSES_MIN_LOT_SYMBOL_LEVEL_H1_1SIGMA",
                                                   "DD_BLOCAJ_CORE_A2", "TIER_CONVERSION_REPLICA", "FX_QUARTERLY_REFERENCE_MID_NOT_CAUSAL_BID_ASK"]},
            "correlation": {"universe": "PASSES_MIN_LOT_DEFAULT_OR_EXPC1", "minPairN": 200, "H1": copy.deepcopy(cell)},
            "correlationAllSymbols": {"universe": "ALL_SYMBOLS_LABELLED_SECONDARY", "minPairN": 200, "H1": copy.deepcopy(cell)},
            "gapsToFill": [{"code": "ECONOMICS_UNAVAILABLE_COMMISSION_MISSING", "symbol": "X"}, {"code": "COVERAGE_INCOMPLETE", "symbol": "X"}],
            "barDivergence": {"symbols": {"X": {"tf": {"H1": {"cost": {"core": {"n": 1}}, "counts": {"n": 1}}}}},
                              "errors": [{"code": "COMMISSION_USD_FX_UNAVAILABLE"}, {"code": "BAR_GAP"}]},
        }

    def test_projection_removes_every_sealed_item(self):
        doc = self.internal()
        self.assertTrue(r0.sealed_hits(doc))
        r0.public_projection(doc)
        self.assertEqual(r0.sealed_hits(doc), [])
        blk = doc["symbols"]["X"]
        self.assertEqual(set(blk), {"termsStatus", "costRt", "coverage"})
        self.assertEqual(blk["termsStatus"], "CAPTURED")
        self.assertEqual(set(blk["costRt"]), set(r0.COST_RT_PUBLIC))
        self.assertEqual(doc["records"][0], {"symbol": "X", "costRtBps": {"spread": 1.0, "slippage": 0.5, "slippageCore": 0.6}})
        self.assertEqual(doc["rules"], {"minPairN": 200})
        self.assertEqual(doc["provenance"]["coreSources"], {"gapFloor": "src/Mxm.Core/E.cs"})
        self.assertEqual(doc["provenance"]["declaredDivergences"], ["FX_QUARTERLY_REFERENCE_MID_NOT_CAUSAL_BID_ASK", r0.SEALED_POLICY_LABEL])
        self.assertNotIn("correlationAllSymbols", doc)
        self.assertEqual(doc["correlation"], {"universe": "ALL_SYMBOLS", "minPairN": 200, "H1": {"symbols": ["X"], "byPeriod": {}, "minPairN": 200}})
        self.assertEqual(doc["gapsToFill"], [{"code": "COVERAGE_INCOMPLETE", "symbol": "X"}])
        self.assertEqual(doc["barDivergence"]["symbols"]["X"]["tf"]["H1"], {"counts": {"n": 1}})
        self.assertEqual(doc["barDivergence"]["errors"], [{"code": "BAR_GAP"}])

    def test_evaluate_projects_before_finalize_and_write(self):
        """The projection runs inside evaluate between the barDivergence merge and finalize/validate/write."""
        import inspect
        src = inspect.getsource(r0.evaluate)
        i_bd, i_pp = src.index('doc["barDivergence"] = bar_divergence('), src.index("    public_projection(doc)")
        self.assertLess(i_bd, i_pp)
        self.assertLess(i_pp, src.index("finalize(doc,"))
        self.assertLess(i_pp, src.index("write_json(agg_tmp, doc)"))


class PlanPinsAndManifest(unittest.TestCase):
    @staticmethod
    def metadata():
        heads = dict(r0.EVIDENCE_BRANCH_PINS)
        arts = {rid: [{"id": aid, "name": r0.COLLECTION_ARTIFACT_NAME, "digest": "sha256:" + dg, "expired": False}]
                for rid, (aid, dg) in r0.SUPPLEMENTAL_PINS.items()}
        return heads, arts

    def test_check_plan_fixed_including_window(self):
        """AUDITOR m-4 (P8): every fixed plan key, the window included, is fail-closed."""
        r0.check_plan(r0.expected_plan())
        for k in r0.expected_plan():
            bad = r0.expected_plan()
            bad[k] = "annual_2024_2026" if k == "window" else "X"
            with self.assertRaises(SystemExit, msg=k) as cm:
                r0.check_plan(bad)
            self.assertEqual(str(cm.exception.code), "MXM_R0_PLAN_NOT_FIXED_DEV:" + k)

    def test_pin_negative_control_computed_not_declared(self):
        """AUDITOR m-4 (P14): PASSED only when wrong pins were really fed and rejected."""
        heads, arts = self.metadata()
        rec = r0.pins_record(heads, arts)
        self.assertEqual(rec["negativeControl"], "PASSED")
        self.assertEqual(r0.negative_control(heads, arts), "PASSED")
        fed = []
        def lenient(h, a, branch_pins=None, supp_pins=None):
            fed.append(supp_pins)
            return {}
        with unittest.mock.patch.object(r0, "verify_pins", lenient):
            with self.assertRaises(SystemExit) as cm:
                r0.pins_record(heads, arts)
            self.assertEqual(str(cm.exception.code), "MXM_R0_PIN_NEGATIVE_CONTROL_FAILED")
        self.assertTrue(any(p is not None and p != r0.SUPPLEMENTAL_PINS for p in fed))
        with self.assertRaises(SystemExit):
            r0.pins_record({**heads, next(iter(heads)): "0" * 40}, arts)

    def test_evaluate_requires_zero_oos_supplemental_manifest(self):
        """AUDITOR m-4 (P7): evaluate re-checks oosRowsSeen == 0 on the verified manifest before any work."""
        from research import mxm_wave2_custody_eval as wev
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            (work / "plain").mkdir(parents=True)
            (work / "plain" / "annual-ticks.bin.gz").write_bytes(b"")
            def reached(*a, **k):
                raise SystemExit("REACHED_PARITY")
            with unittest.mock.patch.object(r0, "bar_parity", reached):
                for sm, code in (({"oosRowsSeen": 1}, "MXM_R0_SUPPLEMENTAL_MANIFEST_REQUIRED"), (None, "MXM_R0_SUPPLEMENTAL_MANIFEST_REQUIRED"),
                                 ({"oosRowsSeen": 0}, "REACHED_PARITY")):
                    with unittest.mock.patch.object(wev, "_load_and_verify_supplemental_manifest", lambda p, sm=sm: sm):
                        with self.assertRaises(SystemExit, msg=str(sm)) as cm:
                            r0.evaluate(work, Path(td) / "out", require_isolation=False)
                        self.assertEqual(str(cm.exception.code), code)


class ValidatorNegatives(unittest.TestCase):
    def test_bar_divergence_open_ms_outside_dev_rejected(self):
        for v in (r0.DEV_UNTIL_MS, r0.DEV_FROM_MS - 1):
            with self.assertRaises(SystemExit):
                r0._walk({"firstOpenMsOnlyFirst": v}, "$.barDivergence.symbols.X", "", False)
        r0._walk({"firstOpenMsOnlyFirst": r0.DEV_FROM_MS}, "$.barDivergence.symbols.X", "", False)

    def test_ticks_key_only_as_stats_block(self):
        for bad in ([1, 2, 3], {"n": 3, "open_ms": 1}, 7):
            with self.assertRaises(SystemExit):
                r0._walk({"ticks": bad}, "$.barDivergence.symbols.X", "", False)
        with self.assertRaises(SystemExit):
            r0._walk({"rows": [1, 2]}, "$.barDivergence.symbols.X", "", False)
        with self.assertRaises(SystemExit):
            r0._walk({"ticks": {"n": 3}}, "$.symbols.X", "", False)
        r0._walk({"ticks": {"n": 3, "mean": 1.0}, "rows": 4}, "$.barDivergence.symbols.X", "", False)

    def test_first_affected_open_ms_half_open_dev_window(self):
        """AUDITOR m-4 (P5a): firstAffectedOpenMs must be < DEV_UNTIL (OOS boundary excluded)."""
        for v in (r0.DEV_UNTIL_MS, r0.DEV_FROM_MS - 1):
            with self.assertRaises(SystemExit) as cm:
                r0._walk({"firstAffectedOpenMs": v}, "$.symbols.X.gaps", "", False)
            self.assertIn("OPEN_MS_OUTSIDE_DEV", str(cm.exception.code))
        r0._walk({"firstAffectedOpenMs": r0.DEV_UNTIL_MS - 1}, "$.symbols.X.gaps", "", False)

    def test_float_timestamps_rejected(self):
        """AUDITOR m-6: boundary timestamps are exact ints; a float (even an in-window one) is rejected."""
        for k, v in (("firstAffectedOpenMs", float(r0.DEV_FROM_MS)), ("firstOpenMsOnlyFirst", float(r0.DEV_FROM_MS)),
                     ("minOpenMs", float(r0.DEV_FROM_MS)), ("oosCutoffMs", float(r0.DEV_UNTIL_MS)), ("oosBoundaryUtcMs", float(r0.DEV_UNTIL_MS))):
            with self.assertRaises(SystemExit, msg=k) as cm:
                r0._walk({k: v}, "$.barDivergence.config", "", False)
            self.assertIn("FLOAT_TIMESTAMP", str(cm.exception.code), k)

    def test_code_ref_must_be_hex(self):
        with self.assertRaises(SystemExit):
            r0._walk({"codeRef": "not hex at all"}, "$.barDivergence", "", False)


if __name__ == "__main__":
    unittest.main()
