"""OOS_DATED_TERMS fix: historical tariff table, loader, fail-closed gate, STRESS scenario and mutants.

    python3 -m unittest research.test_historical_tariffs -v
Pure Python except NativeOosGateE2E (builds research/wave2eval and runs it on the SYNTHETIC fixture; skipped without dotnet
locally, fails under CI). No market data, no network, no secrets.
"""
import copy
import hashlib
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
    ms_ = t.lookup("EURUSD", DEV_FROM, "MARGIN", scenario="stress", purpose="REPORTING", allow_captured_terms_for_sensitivity=True)
    ck("margin_stress_is_current_capture", ms_.tariff["valueSource"] == "CURRENT_BROKER_DYNAMIC_LEVERAGE_CAPTURE_OOS_DATED"
       and "STRESS_CURRENT_TARIFF" in ms_.labels)
    # CTRADER rule: null = refuse (no relabelled capture); opt-in only for SENSITIVITY / REPORTING; Dev result only via prereg+stress
    def err(fn):
        try:
            fn()
        except mod.TermsUsageError as ex:
            return ex
        except Exception:  # noqa: BLE001
            return None
        return None
    ex = refused(lambda: t.lookup("BTCUSD", 1755000000000, "MARGIN", margin_basis="PROFESSIONAL_TIERS"))
    ck("null_tiers_refuse", ex is not None and "TERMS_UNKNOWN" in ex.labels and not isinstance(ex, mod.TermsUsageError))
    ck("tiers_present_ok", t.lookup("BTCUSD", 1745000000000, "MARGIN", margin_basis="PROFESSIONAL_TIERS").tariff["professionalTiers"] is not None)
    ex = refused(lambda: t.lookup("EURUSD", DEV_FROM, "MARGIN", scenario="stress"))
    ck("null_margin_stress_refuse", ex is not None and "TERMS_UNKNOWN" in ex.labels)
    for sc in ("central", "stress"):
        for pur in ("DEV_DECISION", "QUALIFICATION", "SENSITIVITY", "REPORTING"):
            ex = refused(lambda: t.lookup("EURUSD", DEV_FROM, "FINANCING", sc, pur, "OVERNIGHT"))
            ck("null_swap_overnight_refuse_%s_%s" % (sc, pur), ex is not None and "TERMS_UNKNOWN" in ex.labels)
    r = t.lookup("EURUSD", DEV_FROM, "FINANCING", holding="INTRADAY", forced_exit_ms=DEV_FROM + 3600000, exit_margin_ms=1800000)
    ck("null_swap_intraday_ok", "SWAP_NOT_REQUIRED_INTRADAY" in r.labels and r.captured_required == ())
    # exposure frontier: rollover 2024-10-01T21:00Z (17:00 New York, EDT); maximum possible exposure incl. Held+Pending margin
    roll = 1727816400000
    cal = mod.load_rollover()
    ck("rollover_from_file", cal.next_at_or_after(DEV_FROM) == roll and cal.next_at_or_after(roll) == roll
       and cal.next_at_or_after(roll + 1) == roll + 86400000 and cal.next_at_or_after(1735689600000) == 1735768800000)
    ck("rollover_out_of_range_none", cal.next_at_or_after(cal.from_ms - 1) is None and cal.next_at_or_after(cal.to_ms) is None)
    rep_ = lambda tb, o, x, mg: tb.lookup("EURUSD", o, "FINANCING", "central", "REPORTING", "INTRADAY",  # noqa: E731
                                          forced_exit_ms=x, exit_margin_ms=mg)

    def intraday_ok(fn):
        try:
            return "SWAP_NOT_REQUIRED_INTRADAY" in fn().labels
        except Exception:  # noqa: BLE001
            return False
    # DST frontiers 2024-2025 (hour oracle independent of the file): OK at R-10min, REFUSE at R+10min; a 1 h shift flips one
    for day, tag, hour in B.DST_DAYS:
        rr = B.dst_rollover_ms(day, hour)
        ck("dst_ok_%s_%s" % (day, tag), intraday_ok(lambda: rep_(t, rr - 10800000, rr - 2400000, 1800000)))
        ex = refused(lambda: rep_(t, rr - 10800000, rr - 1200000, 1800000))
        ck("dst_refuse_%s_%s" % (day, tag), ex is not None and ex.code.startswith("TERMS_UNKNOWN_SWAP_NULL_CROSSES_ROLLOVER"))
    for o in (cal.from_ms - 3600000, cal.to_ms):
        ex = refused(lambda: rep_(t, o, o + 60000, 60000))
        ck("out_of_range_refuse_%d" % o, ex is not None and ex.code.startswith("TERMS_UNKNOWN_ROLLOVER_OUT_OF_RANGE")
           and "TERMS_UNKNOWN" in ex.labels)
    # the decision reads ONLY the file: a tampered (re-hashed) calendar must change the decision
    rdoc = json.loads(mod.ROLLOVER_PATH.read_text(encoding="utf-8"))
    base_inst = [int(x) for x in rdoc["instantsUtcMs"]]

    def cal_from(inst, frm):
        d = copy.deepcopy(rdoc)
        raw = [str(x) for x in inst]
        d["instantsUtcMs"], d["count"] = raw, str(len(raw))
        d["interval"]["fromUtcMs"], d["interval"]["toExclusiveUtcMs"] = str(frm), raw[-1]
        d["instantsSha256"] = hashlib.sha256(",".join(raw).encode("ascii")).hexdigest()
        return mod.RolloverCalendar(d)
    shifted = mod.TariffTable(_doc(), cal_from([x + 3600000 for x in base_inst], cal.from_ms))
    ck("decision_reads_file_shifted", intraday_ok(lambda: rep_(shifted, roll - 10800000, roll - 1200000, 1800000)))
    i0 = base_inst.index(roll)
    narrow = mod.TariffTable(_doc(), cal_from(base_inst[i0:i0 + 10], roll - 3600000))
    ex = refused(lambda: rep_(narrow, roll - 10800000, roll - 2400000, 1800000))
    ck("decision_reads_file_narrow_out_of_range", ex is not None and ex.code.startswith("TERMS_UNKNOWN_ROLLOVER_OUT_OF_RANGE"))
    bad = copy.deepcopy(rdoc)
    bad["source"]["timezone"] = "Europe/London"
    ex = refused(lambda: rep_(mod.TariffTable(_doc(), mod.RolloverCalendar(bad)), roll - 10800000, roll - 2400000, 1800000))
    ck("rollover_source_mismatch_refuse", ex is not None and ex.code.startswith("TERMS_UNKNOWN_ROLLOVER_SOURCE_MISMATCH"))
    tam = copy.deepcopy(rdoc)
    tam["instantsUtcMs"][5] = str(int(tam["instantsUtcMs"][5]) + 3600000)
    try:
        mod.RolloverCalendar(tam)
        ck("rollover_sha_tamper_rejected", False)
    except mod.TableInvalid:
        pass
    intr = lambda o, x, mg: t.lookup("EURUSD", o, "FINANCING", holding="INTRADAY", forced_exit_ms=x, exit_margin_ms=mg)  # noqa: E731
    ck("frontier_refuse", refused(lambda: intr(roll - 600000, roll - 300000, 600000)) is not None)
    ck("mirror_ok", "SWAP_NOT_REQUIRED_INTRADAY" in intr(roll - 10800000, roll - 1800000, 900000).labels)
    ck("exit_plus_margin_at_rollover_refuse", refused(lambda: intr(roll - 10800000, roll - 900000, 900000)) is not None)
    ck("exit_plus_margin_1ms_before_ok", "SWAP_NOT_REQUIRED_INTRADAY" in intr(roll - 10800000, roll - 900001, 900000).labels)
    ck("zero_margin_refuse", refused(lambda: intr(roll - 10800000, roll - 1800000, 0)) is not None)
    ck("no_proof_refuse", refused(lambda: t.lookup("EURUSD", DEV_FROM, "FINANCING", holding="INTRADAY")) is not None)
    ck("open_at_rollover_refuse", refused(lambda: intr(roll, roll + 60000, 60000)) is not None)
    ck("exit_before_open_refuse", refused(lambda: intr(roll - 10800000, roll - 10800001, 1000)) is not None)
    for pur in ("SENSITIVITY", "REPORTING"):
        r = t.lookup("EURUSD", DEV_FROM, "FINANCING", "stress", pur, allow_captured_terms_for_sensitivity=True)
        ck("optin_%s_labels" % pur, {"PROXY", "OOS_DATED_TERMS", "CAPTURED_TERMS_FOR_SENSITIVITY"} <= set(r.labels)
           and r.captured_required == ("swapLong", "swapShort"))
    for pur in ("DEV_DECISION", "QUALIFICATION"):
        for sc in ("central", "stress"):
            ex = err(lambda: t.lookup("EURUSD", DEV_FROM, "FINANCING", sc, pur, allow_captured_terms_for_sensitivity=True))
            ck("optin_%s_%s_error" % (pur, sc), ex is not None and "OOS_DATED_TERMS" in ex.labels)
        ex = err(lambda: t.lookup("EURUSD", DEV_FROM, "COMMISSION", "central", pur, allow_captured_terms_for_sensitivity=True))
        ck("optin_%s_error_even_without_null" % pur, ex is not None)
    r = t.lookup("EURUSD", DEV_FROM, "FINANCING", "stress", "DEV_DECISION", allow_captured_terms_for_sensitivity=True,
                 quant_prereg_id="QPR-TEST-0001")
    ck("prereg_stress_ok", "QUANT_PREREG:QPR-TEST-0001" in r.labels and "OOS_DATED_TERMS" in r.labels)
    ck("prereg_central_error", err(lambda: t.lookup("EURUSD", DEV_FROM, "FINANCING", "central", "DEV_DECISION",
                                                     allow_captured_terms_for_sensitivity=True, quant_prereg_id="QPR-TEST-0001")) is not None)
    ck("prereg_blank_error", err(lambda: t.lookup("EURUSD", DEV_FROM, "FINANCING", "stress", "DEV_DECISION",
                                                   allow_captured_terms_for_sensitivity=True, quant_prereg_id="  ")) is not None)
    ck("prereg_without_optin_refuse", refused(lambda: t.lookup("EURUSD", DEV_FROM, "FINANCING", "stress", "DEV_DECISION",
                                                                 quant_prereg_id="QPR-TEST-0001")) is not None)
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
    ("post_dev_allowed", 'if purpose in DEV_RESULT_PURPOSES and (open_ms >= DEV_END_MS or frm >= DEV_END_MS):', 'if False:'),
    ("stress_unvalidated", "for sc in SCENARIOS:\n                _validate_block", "for sc in ('central',):\n                _validate_block"),
    ("exponent_allowed", 'or "e" in v.lower()', 'or False'),
    ("unknown_values_allowed", 'if e.get("central") is not None or e.get("stress") is not None:', 'if False:'),
    ("missing_labels_weak", 'raise TermsRefused("TERMS_MISSING:%s/%s" % (symbol, component), (LABEL_UNKNOWN, LABEL_OOS))',
     'raise TermsRefused("TERMS_MISSING:%s/%s" % (symbol, component), ())'),
    ("stress_label_dropped", "labels = labels + (STRESS_SCENARIO_NAME,)", "labels = labels"),
    ("null_field_not_refused", "            if not allow_captured_terms_for_sensitivity:\n                raise TermsRefused(\"TERMS_UNKNOWN_NULL_FIELD",
     "            if False:\n                raise TermsRefused(\"TERMS_UNKNOWN_NULL_FIELD"),
    ("swap_required_intraday_dropped", '"FINANCING": {"OVERNIGHT": ("swapLong", "swapShort"), "INTRADAY": ()}', '"FINANCING": {"OVERNIGHT": (), "INTRADAY": ()}'),
    ("swap_required_even_intraday", '"FINANCING": {"OVERNIGHT": ("swapLong", "swapShort"), "INTRADAY": ()}',
     '"FINANCING": {"OVERNIGHT": ("swapLong", "swapShort"), "INTRADAY": ("swapLong",)}'),
    ("tiers_not_required", '"PROFESSIONAL_TIERS": ("professionalTiers",)}', '"PROFESSIONAL_TIERS": ()}'),
    ("retail_not_required", '"MARGIN": {"RETAIL": ("retailMaxLeverage", "retailMarginPercent"),', '"MARGIN": {"RETAIL": (),'),
    ("optin_dev_allowed", "            if prereg is None:\n                raise TermsUsageError(\"CAPTURED_TERMS_FORBIDDEN_FOR_DEV_RESULT",
     "            if False:\n                raise TermsUsageError(\"CAPTURED_TERMS_FORBIDDEN_FOR_DEV_RESULT"),
    ("prereg_central_allowed", '            if scenario != "stress":\n                raise TermsUsageError', '            if False:\n                raise TermsUsageError'),
    ("qualification_not_dev", 'DEV_RESULT_PURPOSES = ("DEV_DECISION", "QUALIFICATION")', 'DEV_RESULT_PURPOSES = ("DEV_DECISION",)'),
    ("optin_oos_label_dropped", "            for lab in (LABEL_PROXY, LABEL_OOS, LABEL_CAPTURED):", "            for lab in (LABEL_PROXY, LABEL_CAPTURED):"),
    ("prereg_blank_accepted", "prereg = quant_prereg_id if isinstance(quant_prereg_id, str) and quant_prereg_id.strip() else None",
     "prereg = quant_prereg_id if isinstance(quant_prereg_id, str) else None"),
    ("null_refusal_unlabelled", 'raise TermsRefused("TERMS_UNKNOWN_NULL_FIELD:%s:%s" % (e["id"], ",".join(missing)), (LABEL_UNKNOWN,))',
     'raise TermsRefused("TERMS_UNKNOWN_NULL_FIELD:%s:%s" % (e["id"], ",".join(missing)), ())'),
    ("rollover_lt_to_le", "if not forced_exit_ms + exit_margin_ms < rollover:", "if not forced_exit_ms + exit_margin_ms <= rollover:"),
    ("rollover_margin_dropped", "if not forced_exit_ms + exit_margin_ms < rollover:", "if not forced_exit_ms < rollover:"),
    ("rollover_margin_halved", "if not forced_exit_ms + exit_margin_ms < rollover:", "if not forced_exit_ms + exit_margin_ms // 2 < rollover:"),
    ("rollover_check_removed", "if not forced_exit_ms + exit_margin_ms < rollover:", "if False:"),
    ("zero_margin_accepted", "or forced_exit_ms < open_ms or exit_margin_ms <= 0:", "or forced_exit_ms < open_ms or exit_margin_ms < 0:"),
    ("exit_before_open_accepted", "or forced_exit_ms < open_ms or exit_margin_ms <= 0:", "or exit_margin_ms <= 0:"),
    ("first_instant_gt", "return self.instants[bisect_left(self.instants, open_ms)]", "return self.instants[min(__import__('bisect').bisect_right(self.instants, open_ms), len(self.instants) - 1)]"),
    ("rollover_out_of_range_accepted", "if not (self.from_ms <= open_ms < self.to_ms):", "if open_ms >= self.to_ms:"),
    ("rollover_out_of_range_refusal_dropped", "            if rollover is None:", "            if rollover is None and False:"),
    ("rollover_file_ignored_runtime", "rollover = self._roll.next_at_or_after(open_ms)",
     "rollover = __import__('research.terms.build_rollover_instants', fromlist=['x']).instants_between(open_ms, open_ms + 172800000)[0]"),
    ("rollover_source_unchecked", "!= (self._roll.timezone, self._roll.local_time):", "!= (blk['rolloverTimezone'], blk['rolloverLocalTime']):"),
    ("rollover_sha_unchecked", 'raise TableInvalid("ROLLOVER_SHA256_MISMATCH")', 'pass'),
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

    def test_financing_never_zero_and_proxy(self):  # null swap = refuse (no captured default)
        for e in _doc()["entries"]:
            if e["component"] == "FINANCING":
                self.assertEqual(e["status"], "PROXY")
                for sc in ("central", "stress"):
                    self.assertIsNone(e[sc]["swapLong"])
                    self.assertIsNone(e[sc]["swapShort"])

    def test_parity_grid_matches_reference_loader(self):
        g = json.loads(B.GRID.read_text(encoding="utf-8"))
        t = H.load_table()
        ids = [c["id"] for c in g["cases"]]
        self.assertEqual(len(ids), len(set(ids)))
        self.assertGreaterEqual(len(ids), 60)
        for want in ("NULL_TIERS_REFUSE", "NULL_SWAP_OVERNIGHT_REFUSE", "NULL_SWAP_INTRADAY_OK", "OPTIN_SENSITIVITY_PROXY_OOS",
                     "OPTIN_DEV_DECISION_ERROR", "SWAP_NULL_FRONTIER_CROSSES_ROLLOVER_REFUSE",
                     "SWAP_NULL_EXIT_PLUS_MARGIN_BEFORE_ROLLOVER_OK"):
            self.assertIn(want, ids)
        seen = set()
        for c in g["cases"]:
            ix = lambda v: None if v is None else int(v)  # noqa: E731
            args = (c["symbol"], int(c["openUtcMs"]), c["component"], c["scenario"], c["purpose"], c["holding"], c["marginBasis"],
                    c["allowCapturedTermsForSensitivity"], c["quantPreregId"], ix(c["forcedExitUtcMs"]), ix(c["exitMarginMs"]))
            seen.add(c["expect"] if c["expect"] != "OK" else c["status"])
            if c["expect"] == "OK":
                r = t.lookup(*args)
                self.assertEqual((r.status, r.entry_id, r.tariff, list(r.labels), list(r.captured_required)),
                                 (c["status"], c["entryId"], c["tariff"], c["labels"], c["capturedRequired"]), c["id"])
            else:
                with self.assertRaises(H.TermsRefused) as cm:
                    t.lookup(*args)
                self.assertEqual(cm.exception.code, c["refusalCode"], c["id"])
                self.assertEqual(isinstance(cm.exception, H.TermsUsageError), c["expect"] == "ERROR", c["id"])
        self.assertEqual(seen, {"VERIFIED_ARCHIVED_OFFICIAL", "PROXY", "REFUSED", "ERROR"})
        by = {c["id"]: c for c in g["cases"]}
        self.assertEqual(by["NULL_TIERS_REFUSE"]["expect"], "REFUSED")
        self.assertEqual(by["NULL_SWAP_OVERNIGHT_REFUSE"]["expect"], "REFUSED")
        self.assertEqual(by["NULL_SWAP_INTRADAY_OK"]["expect"], "OK")
        self.assertTrue({"PROXY", "OOS_DATED_TERMS"} <= set(by["OPTIN_SENSITIVITY_PROXY_OOS"]["labels"]))
        self.assertEqual(by["OPTIN_DEV_DECISION_ERROR"]["expect"], "ERROR")
        self.assertEqual(by["SWAP_NULL_FRONTIER_CROSSES_ROLLOVER_REFUSE"]["expect"], "REFUSED")
        self.assertTrue(by["SWAP_NULL_FRONTIER_CROSSES_ROLLOVER_REFUSE"]["refusalCode"].startswith("TERMS_UNKNOWN_SWAP_NULL_CROSSES_ROLLOVER"))
        self.assertEqual(by["SWAP_NULL_EXIT_PLUS_MARGIN_BEFORE_ROLLOVER_OK"]["expect"], "OK")
        self.assertEqual(by["SWAP_NULL_EXIT_PLUS_MARGIN_AT_ROLLOVER_REFUSE"]["expect"], "REFUSED")

    def test_custody_eval_captured_terms_policy(self):
        from types import SimpleNamespace as NS
        from research import mxm_wave2_custody_eval as ev
        for args, code in ((NS(), "OOS_DATED_TERMS_CAPTURED_REQUIRES_OPT_IN"),
                           (NS(quant_prereg_id="QPR-1"), "OOS_DATED_TERMS_CAPTURED_REQUIRES_OPT_IN"),
                           (NS(allow_captured_terms_for_sensitivity=True, terms_purpose="DEV_DECISION"), "OOS_DATED_TERMS_CAPTURED_FORBIDDEN_FOR_DEV_RESULT"),
                           (NS(allow_captured_terms_for_sensitivity=True, terms_purpose="QUALIFICATION"), "OOS_DATED_TERMS_CAPTURED_FORBIDDEN_FOR_DEV_RESULT")):
            with self.assertRaises(SystemExit):
                ev.captured_terms_policy(args)
        self.assertEqual(ev.captured_terms_policy(NS(allow_captured_terms_for_sensitivity=True)),
                         {"termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True})
        self.assertEqual(ev.captured_terms_policy(NS(allow_captured_terms_for_sensitivity=True, quant_prereg_id="QPR-1")),
                         {"termsPurpose": "DEV_DECISION", "allowCapturedTermsForSensitivity": True, "quantPreregId": "QPR-1"})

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


GEN_SRC = ROOT / "research" / "terms" / "build_rollover_instants.py"
GEN_MUTANTS = [
    ("gen_wrong_timezone", 'ROLLOVER_TIMEZONE = "America/New_York"', 'ROLLOVER_TIMEZONE = "Europe/London"'),
    ("gen_fixed_offset_no_dst", 'ROLLOVER_TIMEZONE = "America/New_York"', 'ROLLOVER_TIMEZONE = "Etc/GMT+5"'),
    ("gen_minus_1h_local", 'ROLLOVER_LOCAL_TIME = "17:00"', 'ROLLOVER_LOCAL_TIME = "16:00"'),
    ("gen_minus_1h_offset", "ms = int(datetime(d.year, d.month, d.day, h, m, tzinfo=z).timestamp()) * 1000",
     "ms = int(datetime(d.year, d.month, d.day, h, m, tzinfo=z).timestamp()) * 1000 - 3600000"),
    ("gen_weekends_dropped", "        if ms >= from_ms:", "        if ms >= from_ms and d.weekday() < 5:"),
    ("gen_margin_dropped", "MARGIN_YEARS = 1", "MARGIN_YEARS = 0"),
]


from research.terms import build_rollover_instants as G  # noqa: E402

DAY = 86400000
ROLL_FROM, ROLL_TO = 1483228800000, 1924984800000
ROLL_COUNT = "5113"
ROLL_SHA = "b8e1b51270e6af2692e8109da95b62b421f7e56b3f4d17d471d49c9d136fc3ac"
GUARD_MUTANTS = [
    ("guard_removed_from_check", "        level, left = coverage_guard(guard_now_ms())", "        level, left = 'OK', 9999"),
    ("guard_always_ok", '        return "FAIL", left_ms // DAY_MS', '        return "OK", left_ms // DAY_MS'),
    ("guard_fail_threshold_changed", "GUARD_FAIL_DAYS = 90", "GUARD_FAIL_DAYS = 60"),
    ("guard_warn_threshold_changed", "GUARD_WARN_DAYS = 365", "GUARD_WARN_DAYS = 180"),
    ("guard_fail_lt_to_le", "if left_ms < GUARD_FAIL_DAYS * DAY_MS:", "if left_ms <= GUARD_FAIL_DAYS * DAY_MS:"),
    ("guard_warn_lt_to_le", "if left_ms < GUARD_WARN_DAYS * DAY_MS:", "if left_ms <= GUARD_WARN_DAYS * DAY_MS:"),
    ("guard_warn_dropped", '        return "WARN", left_ms // DAY_MS', '        return "OK", left_ms // DAY_MS'),
    ("guard_fail_exit_zero", "            return 2", "            return 0"),
]


def guard_failures(gen):
    """Coverage guard oracle with injected dates (exact thresholds) + the --check exit codes. Returns failed check names."""
    failed = []
    path = H.ROLLOVER_PATH
    to = json.loads(path.read_text(encoding="utf-8"))["interval"]["toExclusiveUtcMs"]
    to = int(to)
    for name, now, want in (("ok_far", to - 2000 * DAY, "OK"), ("ok_365", to - 365 * DAY, "OK"),
                            ("warn_365_minus_1ms", to - 365 * DAY + 1, "WARN"), ("warn_90", to - 90 * DAY, "WARN"),
                            ("fail_90_minus_1ms", to - 90 * DAY + 1, "FAIL"), ("fail_expired", to + DAY, "FAIL")):
        if gen.coverage_guard(now, path)[0] != want:
            failed.append(name)
    old = os.environ.get("MXM_ROLLOVER_GUARD_NOW_MS")
    try:
        for name, now, rc in (("cli_fail_rc", to - 30 * DAY, 2), ("cli_warn_rc", to - 200 * DAY, 0), ("cli_ok_rc", to - 400 * DAY, 0)):
            os.environ["MXM_ROLLOVER_GUARD_NOW_MS"] = str(now)
            gen.check = lambda path=None: []  # noqa: E731 -- isolate the guard from the (slow) recomputation
            if gen.main(["--check"]) != rc:
                failed.append(name)
    finally:
        if old is None:
            os.environ.pop("MXM_ROLLOVER_GUARD_NOW_MS", None)
        else:
            os.environ["MXM_ROLLOVER_GUARD_NOW_MS"] = old
    return failed


class RolloverCalendarFile(unittest.TestCase):
    def test_generator_check_passes(self):
        p = subprocess.run([sys.executable, "-m", "research.terms.build_rollover_instants", "--check"], cwd=ROOT,
                           capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout + p.stderr)
        self.assertIn("ROLLOVER_INSTANTS_OK", p.stdout)

    def test_file_metadata(self):
        d = json.loads(H.ROLLOVER_PATH.read_text(encoding="utf-8"))
        self.assertEqual(d["schemaVersion"], "mxm.terms.rollover-instants.v1")
        self.assertEqual((d["source"]["timezone"], d["source"]["localTime"]), ("America/New_York", "17:00"))
        self.assertTrue(d["tzdataVersion"] and d["tzdataVersion"] != "UNKNOWN")
        cal = H.load_rollover(verify_manifest=True)
        self.assertLessEqual(cal.from_ms, 1533081600000 - 365 * 86400000)   # margin before the first finite table boundary
        self.assertGreaterEqual(cal.to_ms, 1766350271000 + 365 * 86400000)  # and after the last one
        self.assertEqual(len(cal.instants), int(d["count"]))
        self.assertEqual((cal.from_ms, cal.to_ms), (ROLL_FROM, ROLL_TO))         # 2017-01-01T00:00Z .. 2030-12-31T22:00Z
        self.assertEqual((d["count"], d["instantsSha256"]), (ROLL_COUNT, ROLL_SHA))
        pol = d["futureInstantsPolicy"]
        self.assertEqual(pol["generatedOnUtcDate"], "2026-12-31")
        self.assertIn("PROJECTION", pol["rule"])
        self.assertEqual(int(pol["projectedCount"]), sum(1 for x in cal.instants if x >= int(pol["projectionFromUtcMs"])))

    def test_coverage_guard_thresholds_injected_date(self):
        self.assertEqual(guard_failures(G), [])

    def test_check_cli_guard_injected_date(self):
        env = dict(os.environ)
        for now, rc, tag in ((ROLL_TO - 400 * DAY, 0, "ROLLOVER_COVERAGE_OK"), (ROLL_TO - 200 * DAY, 0, "::warning::ROLLOVER_COVERAGE_WARN"),
                             (ROLL_TO - 30 * DAY, 2, "ROLLOVER_COVERAGE_FAIL")):
            env["MXM_ROLLOVER_GUARD_NOW_MS"] = str(now)
            p = subprocess.run([sys.executable, "-m", "research.terms.build_rollover_instants", "--check"], cwd=ROOT, env=env,
                               capture_output=True, text=True)
            self.assertEqual(p.returncode, rc, p.stdout + p.stderr)
            self.assertIn(tag, p.stdout)

    def test_every_guard_mutant_is_killed(self):
        base = GEN_SRC.read_text(encoding="utf-8")
        survivors = []
        for name, old, new in GUARD_MUTANTS:
            self.assertEqual(base.count(old), 1, "guard mutant anchor not unique: " + name)
            mod = types.ModuleType("guard_" + name)
            mod.__file__ = str(GEN_SRC)
            exec(compile(base.replace(old, new), str(GEN_SRC), "exec"), mod.__dict__)  # noqa: S102 -- test-only mutant
            try:
                killed = bool(guard_failures(mod))
            except Exception:  # noqa: BLE001
                killed = True
            if not killed:
                survivors.append(name)
        self.assertEqual(survivors, [])
        print("GUARD_MUTANTS_KILLED %d/%d" % (len(GUARD_MUTANTS) - len(survivors), len(GUARD_MUTANTS)))

    def test_decision_path_has_no_runtime_timezone(self):
        src = SRC.read_text(encoding="utf-8")
        for bad in ("zoneinfo", "ZoneInfo", "datetime", "tzinfo", "pytz", "dateutil"):
            self.assertNotIn(bad, src)

    def test_manifest_pins_rollover_file(self):
        with tempfile.TemporaryDirectory() as d:
            man = json.loads(H.MANIFEST_PATH.read_text(encoding="utf-8"))
            man["files"]["fixtures/rollover_instants.json"] = "0" * 64
            mp = Path(d) / "MANIFEST.json"
            mp.write_text(json.dumps(man), encoding="utf-8")
            with self.assertRaises(H.TableInvalid):
                H.load_rollover(manifest_path=mp, verify_manifest=True)

    def test_every_generator_mutant_is_caught_by_check(self):
        base = GEN_SRC.read_text(encoding="utf-8")
        survivors = []
        for name, old, new in GEN_MUTANTS:
            self.assertEqual(base.count(old), 1, "generator mutant anchor not unique: " + name)
            mod = types.ModuleType("gen_" + name)
            mod.__file__ = str(GEN_SRC)
            exec(compile(base.replace(old, new), str(GEN_SRC), "exec"), mod.__dict__)  # noqa: S102 -- test-only mutant
            try:
                caught = bool(mod.check(H.ROLLOVER_PATH))
            except Exception:  # noqa: BLE001
                caught = True
            if not caught:
                survivors.append(name)
        self.assertEqual(survivors, [])
        print("GEN_MUTANTS_CAUGHT %d/%d" % (len(GEN_MUTANTS) - len(survivors), len(GEN_MUTANTS)))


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
        rc, text, _ = self.run_native("unlabelled", projectCurrentTariffBackward=True, termsPurpose="SENSITIVITY",
                                      allowCapturedTermsForSensitivity=True)
        self.assertNotEqual(rc, 0)
        self.assertIn("OOS_DATED_TERMS_PROJECTION_UNLABELLED", text)

    def test_oos_terms_without_projection_fail_closed(self):
        rc, text, _ = self.run_native("noproj")
        self.assertNotEqual(rc, 0)
        self.assertIn("OOS_DATED_TERMS_WITHOUT_HISTORICAL_OVERRIDE", text)

    def stress(self, tag, **extra):
        return self.run_native(tag, projectCurrentTariffBackward=True, termsScenario="STRESS_CURRENT_TARIFF", **extra)

    def test_captured_without_opt_in_fails(self):
        for tag, extra in (("noopt", {"termsPurpose": "SENSITIVITY"}), ("nopurpose", {"allowCapturedTermsForSensitivity": True}),
                           ("devnoopt", {"termsPurpose": "DEV_DECISION", "quantPreregId": "QPR-1"})):
            rc, text, _ = self.stress(tag, **extra)
            self.assertNotEqual(rc, 0, tag)
            self.assertTrue("OOS_DATED_TERMS_CAPTURED_REQUIRES_OPT_IN" in text or "OOS_DATED_TERMS_PURPOSE_MISSING" in text, tag)

    def test_captured_for_dev_result_without_prereg_fails(self):
        for pur in ("DEV_DECISION", "QUALIFICATION"):
            rc, text, _ = self.stress("dev-" + pur, termsPurpose=pur, allowCapturedTermsForSensitivity=True)
            self.assertNotEqual(rc, 0)
            self.assertIn("OOS_DATED_TERMS_CAPTURED_FORBIDDEN_FOR_DEV_RESULT", text)

    def test_captured_for_dev_with_prereg_is_stress_and_labelled(self):
        rc, text, o = self.stress("prereg", termsPurpose="DEV_DECISION", allowCapturedTermsForSensitivity=True, quantPreregId="QPR-TEST-0001")
        self.assertIn(rc, (0, 3), text[-1500:])
        td = json.loads((o / "native_summary.json").read_text())["termsDating"]
        self.assertEqual((td["purpose"], td["quantPreregId"], td["devResult"]), ("DEV_DECISION", "QPR-TEST-0001", True))

    def test_labelled_stress_projection_is_reported(self):
        rc, text, o = self.stress("stress", termsPurpose="SENSITIVITY", allowCapturedTermsForSensitivity=True)
        # the 14-day synthetic window may end INVALID_ZERO_ADMISSION (rc 3); the summary is still written and must label the run
        self.assertIn(rc, (0, 3), text[-1500:])
        self.assertTrue((o / "native_summary.json").is_file(), text[-1500:])
        s = json.loads((o / "native_summary.json").read_text())
        td = s["termsDating"]
        self.assertEqual((td["label"], td["scenario"], td["centralCase"]), ("OOS_DATED_TERMS", "STRESS_CURRENT_TARIFF", False))
        self.assertGreater(td["oosDatedSymbols"], 0)
        self.assertEqual((td["purpose"], td["devResult"]), ("SENSITIVITY", False))
        self.assertTrue({"PROXY", "OOS_DATED_TERMS"} <= set(td["labels"]))
        self.assertTrue(all(p["label"] == "OOS_DATED_TERMS" and p["observedAtUtcMs"] == self.T.OBSERVED_NOW for p in td["projected"]))


if __name__ == "__main__":
    unittest.main()
