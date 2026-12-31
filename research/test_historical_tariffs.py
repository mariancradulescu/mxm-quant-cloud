"""OOS_DATED_TERMS fix: historical tariff table, loader, fail-closed gate, STRESS scenario and mutants.

    python3 -m unittest research.test_historical_tariffs -v
Pure Python except NativeOosGateE2E (builds research/wave2eval and runs it on the SYNTHETIC fixture; skipped without dotnet
locally, fails under CI). No market data, no network, no secrets.
"""
import copy
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import tempfile
import types
import unittest
from pathlib import Path

from research.terms import build_historical_tariffs as B
from research.terms import historical_tariffs as H

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "research" / "terms" / "historical_tariffs.py"
DEV_FROM, DEV_END = 1727740800000, 1759276800000
S1, S5 = 1701830983000, 1766350271000


def _doc():
    return json.loads(H.TABLE_PATH.read_text(encoding="utf-8"))


def checks(mod):
    """Behavioural oracle shared by the unit tests and the mutation harness. Returns the list of failed check names."""
    failed = []

    def ck(name, cond):
        if not cond:
            failed.append(name)

    def refused(fn):
        try:
            fn()
        except mod.TermsRefused as ex:
            return ex
        except Exception:  # noqa: BLE001
            return None
        return None

    def invalid(doc):
        try:
            mod.TariffTable(doc)
        except mod.TableInvalid:
            return True
        except Exception:  # noqa: BLE001
            return False
        return False

    t = mod.TariffTable(_doc())
    # OOS dating
    ck("oos_at_end", mod.label_capture(DEV_END, DEV_END, DEV_FROM) == "OOS_DATED_TERMS")
    ck("oos_after_end", mod.label_capture(1797465600000, DEV_END, DEV_FROM) == "OOS_DATED_TERMS")
    ck("in_window", mod.label_capture(DEV_END - 1, DEV_END, DEV_FROM) == "IN_WINDOW_DATED_TERMS")
    ck("causal_at_from", mod.label_capture(DEV_FROM, DEV_END, DEV_FROM) == "CAUSAL")
    # fail-closed gate
    ex = refused(lambda: mod.require_central_allowed({"XAUUSD": 1797465600000}, DEV_FROM, DEV_END, None))
    ck("gate_refuses_without_override", ex is not None and "OOS_DATED_TERMS" in ex.labels)
    ck("gate_allows_with_table", refused(lambda: mod.require_central_allowed({"XAUUSD": 1797465600000}, DEV_FROM, DEV_END, t)) is None)
    ck("gate_refuses_uncovered", refused(lambda: mod.require_central_allowed({"ZZZ": 1797465600000}, DEV_FROM, DEV_END, t)) is not None)
    ck("gate_causal_ok", refused(lambda: mod.require_central_allowed({"ZZZ": DEV_FROM - 1}, DEV_FROM, DEV_END, None)) is None)
    # lookup date ranges (left-closed, right-open)
    ck("lookup_s1_inclusive", t.lookup("XAUUSD", S1).status == "VERIFIED_ARCHIVED_OFFICIAL")
    ck("lookup_before_s1_refused", refused(lambda: t.lookup("XAUUSD", S1 - 1)) is not None)
    ck("lookup_s5_exclusive", refused(lambda: t.lookup("XAUUSD", S5, purpose="REPORTING")) is not None)
    ck("lookup_s5_minus_1", t.lookup("XAUUSD", S5 - 1, purpose="REPORTING").status == "VERIFIED_ARCHIVED_OFFICIAL")
    ck("lookup_dev_last_ms", t.lookup("EURUSD", DEV_END - 1).tariff["commissionRate"] == "3.00")
    ck("lookup_post_dev_for_dev_refused", refused(lambda: t.lookup("EURUSD", DEV_END)) is not None)
    ex = refused(lambda: t.lookup("UNLISTED", DEV_FROM))
    ck("missing_symbol_refused_labels", ex is not None and "TERMS_UNKNOWN" in ex.labels and "OOS_DATED_TERMS" in ex.labels)
    ex = refused(lambda: t.lookup("EURUSD", 0))
    ck("unknown_refused_labels", ex is not None and "TERMS_UNKNOWN" in ex.labels)
    # values (independent literal oracle from the archived pages)
    ck("xau_central_zero", t.lookup("XAUUSD", DEV_FROM).tariff["commissionRate"] == "0")
    ck("eq_central_no_min", t.lookup("AAPL.US", DEV_FROM).tariff["minCommissionPerSide"] is None)
    ck("eq_central_per_unit", t.lookup("AAPL.US", DEV_FROM).tariff["commissionBasis"] == "PER_UNIT")
    # stress present and distinct where the current tariff differs
    st = t.lookup("XAUUSD", DEV_FROM, scenario="stress")
    ck("stress_xau", st.tariff["commissionRate"] == "3.50" and "STRESS_CURRENT_TARIFF" in st.labels)
    ck("stress_eq_min", (t.lookup("AAPL.US", DEV_FROM, scenario="stress").tariff["minCommissionPerSide"] or {}).get("amount") == "0.02")
    # PROXY never presented as VERIFIED
    px = t.lookup("NatGas", DEV_FROM)
    ck("proxy_status", px.status == "PROXY" and "PROXY" in px.labels and not px.is_verified)
    ck("proxy_central_status", mod.central_case_status([t.lookup("EURUSD", DEV_FROM), px]) == "PROXY_CENTRAL")
    ck("verified_central_status", mod.central_case_status([t.lookup("EURUSD", DEV_FROM), t.lookup("XAUUSD", DEV_FROM)]) == "VERIFIED_CENTRAL")
    d = _doc()
    for e in d["entries"]:
        if e["id"].startswith("COMMISSION/energy/") and e["status"] == "PROXY":
            e["status"] = "VERIFIED_ARCHIVED_OFFICIAL"
            e["provenance"]["centralSourceIds"] = ["CAP_ZERO"]
    ck("proxy_promoted_rejected", invalid(d))
    # interval invariants
    d = _doc()
    nxt = [e for e in d["entries"] if e["id"] == "COMMISSION/fx/%d" % S1][0]
    nxt["effectiveToUtcMs"] = str(S5 + 1)
    ck("overlap_rejected", invalid(d))
    d = _doc()
    [e for e in d["entries"] if e["id"] == "COMMISSION/fx/%d" % S1][0]["effectiveToUtcMs"] = str(S5 - 1)
    ck("gap_rejected", invalid(d))
    d = _doc()
    d["entries"] = [e for e in d["entries"] if e["id"] != "COMMISSION/fx/%d" % S5]
    ck("open_end_required", invalid(d))
    d = _doc()
    [e for e in d["entries"] if e["id"] == "COMMISSION/fx/%d" % S1][0]["central"]["commissionRate"] = "3e0"
    ck("exponent_rejected", invalid(d))
    d = _doc()
    [e for e in d["entries"] if e["id"] == "COMMISSION/fx/%d" % S1][0]["stress"] = None
    ck("stress_required", invalid(d))
    d = _doc()
    u = [e for e in d["entries"] if e["id"] == "COMMISSION/fx/0"][0]
    u["central"] = copy.deepcopy([e for e in d["entries"] if e["id"] == "COMMISSION/fx/%d" % S1][0]["central"])
    ck("unknown_values_rejected", invalid(d))
    # MARGIN / leverage: central = public official sources, stress = current dynamic-leverage capture (OOS_DATED)
    tiers_to = 1752624000000  # 2025-07-16: May 2024 CySEC professional tiers superseded
    m = t.lookup("BTCUSD", tiers_to - 1, "MARGIN")
    ck("margin_tiers_in_window", m.status == "PROXY" and "PROXY" in m.labels and (m.tariff["professionalTiers"] or [{}])[0].get("marginPercent") == "10")
    ck("margin_tiers_superseded", t.lookup("BTCUSD", tiers_to, "MARGIN", purpose="REPORTING").tariff["professionalTiers"] is None)
    ck("margin_retail_cap", t.lookup("EURUSD", DEV_FROM, "MARGIN").tariff["retailMaxLeverage"] == "30")
    ms_ = t.lookup("EURUSD", DEV_FROM, "MARGIN", scenario="stress")
    ck("margin_stress_is_current_capture", ms_.tariff["valueSource"] == "CURRENT_BROKER_DYNAMIC_LEVERAGE_CAPTURE_OOS_DATED"
       and "STRESS_CURRENT_TARIFF" in ms_.labels)
    ck("margin_pre_esma_unknown", refused(lambda: t.lookup("EURUSD", 1533081600000 - 1, "MARGIN", purpose="REPORTING")) is not None)
    d = _doc()
    e = [e for e in d["entries"] if e["id"] == "MARGIN/BTCUSD/1715731200000"][0]
    e["central"]["professionalTiers"][1]["fromNotional"] = "999999"
    ck("tier_gap_rejected", invalid(d))
    return failed


def _load_variant(source, name):
    spec = importlib.util.spec_from_loader(name, loader=None)
    mod = types.ModuleType(name)
    mod.__file__ = str(SRC)
    exec(compile(source, str(SRC), "exec"), mod.__dict__)  # noqa: S102 -- test-only mutant execution
    return mod


MUTANTS = [
    ("label_ge_to_gt", "if observed_ms >= window_end_ms:", "if observed_ms > window_end_ms:"),
    ("in_window_dropped", "    if window_from_ms is not None and observed_ms > window_from_ms:\n        return LABEL_IN_WINDOW\n", ""),
    ("gate_ignores_labels", 'if lab != LABEL_CAUSAL and', 'if False and'),
    ("interval_right_closed", "(t is None or open_ms < t)]", "(t is None or open_ms <= t)]"),
    ("interval_left_open", "if f <= open_ms and", "if f < open_ms and"),
    ("unknown_not_refused", '        if e["status"] == "UNKNOWN":\n            raise TermsRefused("TERMS_UNKNOWN:"', '        if False:\n            raise TermsRefused("TERMS_UNKNOWN:"'),
    ("proxy_label_dropped", 'labels = (LABEL_PROXY,) if e["status"] == "PROXY" else ()', 'labels = ()'),
    ("proxy_counts_as_verified", 'return self.status == "VERIFIED_ARCHIVED_OFFICIAL"', 'return self.status != "UNKNOWN"'),
    ("verified_source_unchecked", 'if s.get("kind") != "ARCHIVED_OFFICIAL_PAGE" or', 'if False and'),
    ("overlap_unchecked", "if t1 is None or t1 > f2:", "if False:"),
    ("gap_unchecked", "            if t1 < f2:\n", "            if False:\n"),
    ("open_end_unchecked", 'if ivs[-1][1] is not None:', 'if False:'),
    ("post_dev_allowed", 'if purpose == "DEV_DECISION" and (open_ms >= DEV_END_MS or frm >= DEV_END_MS):', 'if False:'),
    ("stress_unvalidated", "for sc in SCENARIOS:\n                _validate_block", "for sc in ('central',):\n                _validate_block"),
    ("exponent_allowed", 'or "e" in v.lower()', 'or False'),
    ("unknown_values_allowed", 'if e.get("central") is not None or e.get("stress") is not None:', 'if False:'),
    ("missing_labels_weak", 'raise TermsRefused("TERMS_MISSING:%s/%s" % (symbol, component), (LABEL_UNKNOWN, LABEL_OOS))',
     'raise TermsRefused("TERMS_MISSING:%s/%s" % (symbol, component), ())'),
    ("stress_label_dropped", "labels = labels + (STRESS_SCENARIO_NAME,)", "labels = labels"),
    ("tier_contiguity_unchecked", "                if lo != prev:\n", "                if False:\n"),
]


class HistoricalTariffTable(unittest.TestCase):
    def test_build_is_deterministic_and_manifest_pinned(self):
        p = subprocess.run([sys.executable, "-m", "research.terms.build_historical_tariffs", "--check"], cwd=ROOT,
                           capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout + p.stderr)
        self.assertIn("HISTORICAL_TARIFFS_BUILD_OK", p.stdout)
        H.load_table()  # manifest sha256 + schema + intervals

    def test_no_floats_no_bare_numbers(self):
        def walk(o, path="$"):
            if isinstance(o, bool) or o is None or isinstance(o, str):
                return
            if isinstance(o, (int, float)):
                self.fail("bare number at " + path)
            for k, v in (o.items() if isinstance(o, dict) else enumerate(o)):
                walk(v, "%s.%s" % (path, k))
        walk(_doc())
        bad = H.TABLE_PATH.read_text(encoding="utf-8").replace('"tableVersion": "1"', '"tableVersion": 1')
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / H.TABLE_PATH.name
            p.write_text(bad, encoding="utf-8")
            with self.assertRaises(H.TableInvalid):
                H.load_table(p, verify_manifest=False)

    def test_manifest_mismatch_fails(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / H.TABLE_PATH.name
            p.write_text(H.TABLE_PATH.read_text(encoding="utf-8") + " ", encoding="utf-8")
            with self.assertRaises(H.TableInvalid):
                H.load_table(p, H.MANIFEST_PATH)

    def test_behaviour_oracle(self):
        self.assertEqual(checks(H), [])

    def test_every_verified_entry_is_backed_by_archived_official_pages(self):
        d = _doc()
        for e in d["entries"]:
            if e["status"] == "VERIFIED_ARCHIVED_OFFICIAL":
                for sid in e["provenance"]["centralSourceIds"]:
                    s = d["sources"][sid]
                    self.assertEqual(s["kind"], "ARCHIVED_OFFICIAL_PAGE", e["id"])
                    self.assertTrue(s["archiveUrl"].startswith("https://arquivo.pt/wayback/"), e["id"])
                    self.assertEqual(len(s["sha256"]), 64)
                    self.assertTrue(s["refetchByteIdentical"])

    def test_every_valued_entry_has_complete_central_and_stress(self):
        for e in _doc()["entries"]:
            if e["status"] != "UNKNOWN":
                self.assertEqual(sorted(e["central"]), sorted(e["stress"]), e["id"])

    def test_financing_never_zero_and_proxy(self):
        for e in _doc()["entries"]:
            if e["component"] == "FINANCING":
                self.assertEqual(e["status"], "PROXY")
                for sc in ("central", "stress"):
                    self.assertIsNone(e[sc]["swapLong"])
                    self.assertIsNone(e[sc]["swapShort"])

    def test_parity_grid_matches_reference_loader(self):
        g = json.loads(B.GRID.read_text(encoding="utf-8"))
        t = H.load_table()
        self.assertGreaterEqual(len(g["cases"]), 20)
        seen = set()
        for c in g["cases"]:
            seen.add(c["expect"] if c["expect"] == "REFUSED" else c["status"])
            args = (c["symbol"], int(c["openUtcMs"]), c["component"])
            if c["expect"] == "OK":
                r = t.lookup(*args, scenario="central", purpose=c["purpose"])
                self.assertEqual((r.status, r.entry_id, r.tariff), (c["status"], c["entryId"], c["central"]))
                self.assertEqual(t.lookup(*args, scenario="stress", purpose=c["purpose"]).tariff, c["stress"])
            else:
                with self.assertRaises(H.TermsRefused) as cm:
                    t.lookup(*args, purpose=c["purpose"])
                self.assertEqual(cm.exception.code, c["refusalCode"])
        self.assertEqual(seen, {"VERIFIED_ARCHIVED_OFFICIAL", "PROXY", "REFUSED"})

    def test_terms_dating_report_is_stress_and_central_labelled(self):
        native = {"label": "OOS_DATED_TERMS", "scenario": "STRESS_CURRENT_TARIFF",
                  "projected": [{"symbol": "XAUUSD"}, {"symbol": "NatGas"}]}
        rep = H.terms_dating_report(native, ["XAUUSD", "NatGas"], DEV_FROM, DEV_END)
        self.assertEqual(rep["nativeScenario"], "STRESS_CURRENT_TARIFF")
        self.assertFalse(rep["nativeCentralEvaluated"])
        self.assertEqual(rep["centralCaseCommissionStatus"], "PROXY_CENTRAL")
        rep = H.terms_dating_report(native, ["XAUUSD", "ZZZ"], DEV_FROM, DEV_END)
        self.assertEqual(rep["centralCaseCommissionStatus"], "REFUSED")
        self.assertIn("ZZZ", rep["refusedSymbols"])

    def test_custody_eval_never_projects_silently(self):
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text(encoding="utf-8")
        self.assertIn('"projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF"', src)
        self.assertIn('report["termsDating"] = terms_dating_public(', src)
        prog = (ROOT / "research" / "wave2eval" / "Program.cs").read_text(encoding="utf-8")
        self.assertNotIn("contract = contract with { ObservedAtUtcMs = firstMs }", prog)
        self.assertIn("OosDatedTerms.Project(contract, projectTariff, firstMs)", prog)


class Mutants(unittest.TestCase):
    def test_every_mutant_is_killed(self):
        base = SRC.read_text(encoding="utf-8")
        survivors = []
        for name, old, new in MUTANTS:
            self.assertEqual(base.count(old), 1, "mutant anchor not unique: " + name)
            mod = _load_variant(base.replace(old, new), "mut_" + name)
            try:
                killed = bool(checks(mod))
            except Exception:  # noqa: BLE001  a crash also kills the mutant
                killed = True
            if not killed:
                survivors.append(name)
        self.assertEqual(survivors, [])
        print("MUTANTS_KILLED %d/%d" % (len(MUTANTS) - len(survivors), len(MUTANTS)))


def _dotnet():
    return shutil.which("dotnet") or ("/workspace/tools/dotnet/dotnet" if Path("/workspace/tools/dotnet/dotnet").exists() else None)


@unittest.skipIf(_dotnet() is None and not os.environ.get("CI"), "dotnet not available locally (mandatory under CI)")
class NativeOosGateE2E(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from research import mxm_wave2_custody_eval as ev
        from research import test_mxm_wave2_hooks as T
        from research.test_remediation_r1_cycle_feed import _build
        cls.T = T
        cls.tmp = Path(tempfile.mkdtemp(prefix="oos-terms-"))
        recs = T.gen_records(days=14, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.tmp / "h1.csv", cls.tmp / "m5.csv")
        T.norm_file(cls.tmp / "terms.json", T.custody_terms())  # captured terms dated OBSERVED_NOW (Dec 2026)
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def run_native(self, tag, **extra):
        T = self.T
        cfg = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
               "tradeFromMs": T.START + 4 * T.DAY, "endMs": T.START + 14 * T.DAY, "dataLabel": "SYNTHETIC_TEST"}
        cfg.update(extra)
        c = self.tmp / ("cfg-%s.json" % tag)
        c.write_text(json.dumps(cfg))
        o = self.tmp / ("out-" + tag)
        p = subprocess.run([_dotnet(), str(self.dll), "--h1", str(self.tmp / "h1.csv"), "--m5", str(self.tmp / "m5.csv"),
                            "--terms", str(self.tmp / "terms.json"), "--config", str(c), "--out", str(o)],
                           capture_output=True, text=True)
        status = (o / "native_status.json").read_text() if (o / "native_status.json").exists() else ""
        return p.returncode, p.stdout + p.stderr + status, o

    def test_unlabelled_projection_fails_closed(self):
        rc, text, _ = self.run_native("unlabelled", projectCurrentTariffBackward=True)
        self.assertNotEqual(rc, 0)
        self.assertIn("OOS_DATED_TERMS_PROJECTION_UNLABELLED", text)

    def test_oos_terms_without_projection_fail_closed(self):
        rc, text, _ = self.run_native("noproj")
        self.assertNotEqual(rc, 0)
        self.assertIn("OOS_DATED_TERMS_WITHOUT_HISTORICAL_OVERRIDE", text)

    def test_labelled_stress_projection_is_reported(self):
        rc, text, o = self.run_native("stress", projectCurrentTariffBackward=True, termsScenario="STRESS_CURRENT_TARIFF")
        # the 14-day synthetic window may end INVALID_ZERO_ADMISSION (rc 3); the summary is still written and must label the run
        self.assertIn(rc, (0, 3), text[-1500:])
        self.assertTrue((o / "native_summary.json").is_file(), text[-1500:])
        s = json.loads((o / "native_summary.json").read_text())
        td = s["termsDating"]
        self.assertEqual((td["label"], td["scenario"], td["centralCase"]), ("OOS_DATED_TERMS", "STRESS_CURRENT_TARIFF", False))
        self.assertGreater(td["oosDatedSymbols"], 0)
        self.assertTrue(all(p["label"] == "OOS_DATED_TERMS" and p["observedAtUtcMs"] == self.T.OBSERVED_NOW for p in td["projected"]))


if __name__ == "__main__":
    unittest.main()
