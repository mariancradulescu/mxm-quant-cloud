"""EXP-DEV warm-up prefix (opt-in, default OFF, scope DEV_WAVE2EVAL_ONLY): accept authentic pre-2024-10-01 warm-up
prefix collections so tradeFromMs = 2024-10-01T00:00:00Z and active trading covers the 365 days
[2024-10-01, 2025-10-01) = 12 full calendar months.

Covers: workflow defaults and plan validation, OFF identity with main e1661f70 (plan + staged evaluation outputs),
fail-closed OOS / completeness / terms / coverage / seam checks, and an end-to-end synthetic run through the real
native Wave2Eval (prefix staged from sealed multi-chunk artifacts, annual custody ticks, evaluate ON vs OFF).

SYNTHETIC only. No Dev/OOS market data, no sealed custody, no GitHub, no network, no dispatch.
Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_warmup_prefix -v
"""
from __future__ import annotations

import csv
import hashlib
import io
import json
import os
import ast
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_mxm_wave2_hooks as H  # noqa: E402
from research import test_track_c_dev_exp_c3_native_trend_cadence as C3  # noqa: E402

WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_WARMUP_PREFIX_BASELINE_REF", "efcc1a0c95e3ca34574460cfddaac953f7bd2b9d")  # origin/main after PR #1300 (re-anchored: #1300 legitimately changes OFF outputs)
DAY, HOUR, M5 = ev.DAY, ev.HOUR, ev.M5
AF, AU = ev.ANNUAL_FROM, ev.ANNUAL_UNTIL
PS = AF - 35 * DAY  # 2024-08-27T00:00:00Z
SY = list(ev.ANNUAL_SYMBOLS)
PREFIX_RID = "60000000001"


def _identity_unseal(blob: bytes, key: bytes, run_id: str) -> bytes:
    return blob


def _bar_rows(sym, start, end, period):
    crypto = sym in ("BTCUSD", "ETHUSD")
    px = H.SPEC.get(sym, (0.6,))[0]
    out = []
    t = start
    while t < end:
        wd = ((t // DAY) + 3) % 7
        if not crypto and wd >= 5:
            t += period
            continue
        k = (t // period) % 97
        p = px * (1.0 + 0.01 * ((k - 48) / 48.0))
        spr = p * 0.0002
        out.append([t, p, p * 1.002, p * 0.998, p * 1.0005, p + spr, p * 1.002 + spr, p * 0.998 + spr, p * 1.0005 + spr])
        t += period
    return out


def _csv_bytes(rows):
    buf = io.StringIO()
    w = csv.writer(buf, lineterminator="\n")
    w.writerow(["open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c"])
    for r in rows:
        w.writerow(r)
    return buf.getvalue().encode()


def build_prefix_artifact(art: Path, run_id: str, symbols, *, start=PS, end=AF, chunks=None, complete=True,
                          terms_status="TERMS_CAPTURED", mode="h1_m5_bid_ask", oos_rows=None, inject=None,
                          drop_symbol_bars=None, late_first=None, seam_gap_days=None, read_only=True):
    """Sealed unified multi-chunk prefix artifact (identity sealing). inject = (symbol, period, open_ms) extra bar."""
    art.mkdir(parents=True, exist_ok=True)
    if chunks is None:
        mid = start + 30 * DAY
        chunks = [(start, mid), (mid, end)] if end - start > 30 * DAY else [(start, end)]
    specs = C3._make_contract_specs_v2(list(symbols))
    for row in specs["symbols"]:
        row["quoteAsset"] = ev.QUOTE_ASSET.get(row["symbol"], "USD")
    specs["termsStatus"] = terms_status
    specs_bytes = json.dumps(specs, indent=2).encode()
    cm_chunks = []
    for idx, (c_start, c_end) in enumerate(chunks):
        dname = "chunk-%03d" % idx
        cdir = art / dname
        cdir.mkdir(parents=True, exist_ok=True)
        files_meta = {}

        def add(rel, data):
            sealed_rel = "sealed/" + rel + ".enc"
            dst = cdir / sealed_rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_bytes(data)
            h = hashlib.sha256(data).hexdigest()
            files_meta[rel] = {"sealed": sealed_rel, "sealedSha256": h, "plainSha256": h}

        for sym in symbols:
            if drop_symbol_bars == sym:
                continue
            for period, name in ((HOUR, "H1"), (M5, "M5")):
                s0 = late_first if (late_first is not None and idx == 0) else c_start
                e0 = c_end - seam_gap_days * DAY if (seam_gap_days is not None and idx == len(chunks) - 1) else c_end
                rows = _bar_rows(sym, s0, e0, period)
                if inject is not None and inject[0] == sym and inject[1] == name and idx == len(chunks) - 1:
                    rows.append([inject[2]] + rows[-1][1:])
                add("bars/%s-%s.csv" % (sym, name), _csv_bytes(rows))
            add("bars/%s-coverage.json" % sym, json.dumps({"bid": [[c_start, c_end, "VERIFIED_COMPLETE_PAGE"]],
                                                           "ask": [[c_start, c_end, "VERIFIED_COMPLETE_PAGE"]]}).encode())
        add("contract_specs.json", specs_bytes)
        st = {"complete": True, "readOnly": read_only, "orderExecutionAllowed": False,
              "plan": {"mode": mode, "symbols": sorted(symbols), "startMs": c_start, "endMs": c_end}}
        if oos_rows is not None:
            st["oos_rows_seen"] = oos_rows
        (cdir / "manifest.json").write_text(json.dumps({"sealed": True, "runId": run_id, "status": st, "files": files_meta}, indent=2))
        C3._write_sha256sums(cdir)
        cm_chunks.append({"chunkIndex": idx, "dir": dname, "startUtc": ev.iso(c_start), "endUtc": ev.iso(c_end), "complete": True})
    root = {"runId": run_id, "readOnly": read_only, "orderExecutionAllowed": False, "mode": mode, "symbols": sorted(symbols),
            "startUtc": ev.iso(chunks[0][0]), "endUtc": ev.iso(chunks[-1][1]), "complete": complete,
            "incompleteChunks": [] if complete else [0], "chunks": cm_chunks}
    (art / "chunk-manifest.json").write_text(json.dumps(root, indent=2))
    C3._write_sha256sums(art)


def _stage(tmp: Path, roster=None, **kw):
    art = tmp / "art"
    build_prefix_artifact(art, PREFIX_RID, kw.pop("symbols", SY), **kw)
    work = tmp / "work"
    (work / "plain").mkdir(parents=True, exist_ok=True)
    return ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, _identity_unseal, b"k" * 32, list(roster or SY)), work


def _plan(**over):
    p = {"profile": "wave2_custody_eval", "engine": "clean_slate_mhtsr", "window": "annual_2024_2025",
         "economicQualification": False}
    p.update(over)
    return p


class WorkflowPlan(unittest.TestCase):
    def plan(self, over):
        proc, _ = DP._plan(over)
        return proc

    def test_defaults_false_and_empty(self):
        text = WF.read_text()
        i = text.index("      exp_dev_warmup_prefix_enabled:\n")
        j = text.index("      warmup_prefix_dev_collection_run_ids:\n")
        k = text.index("\npermissions:\n", j)
        self.assertIn("type: boolean\n        default: false\n", text[i:j])
        self.assertIn("type: string\n        default: ''", text[j:k])
        self.assertIn("IN_EXP_DEV_WARMUP_PREFIX_ENABLED: ${{ inputs.exp_dev_warmup_prefix_enabled }}", text)
        self.assertIn("IN_WARMUP_PREFIX_DEV_RUN_IDS: ${{ inputs.warmup_prefix_dev_collection_run_ids }}", text)

    def test_off_plan_identical_and_rejects_ids(self):
        base = json.loads(self.plan({}).stdout)
        off = json.loads(self.plan({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "false"}).stdout)
        self.assertEqual(base, off)
        self.assertNotIn("expDevWarmupPrefixEnabled", base)
        p = self.plan({"IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID})
        self.assertNotEqual(p.returncode, 0)
        self.assertIn("MXM_RESEARCH_WARMUP_PREFIX_RUN_IDS_WITHOUT_OPT_IN", p.stderr)

    def test_on_plan_and_rejections(self):
        p = self.plan({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID})
        self.assertEqual(p.returncode, 0, p.stderr)
        j = json.loads(p.stdout)
        self.assertIs(j["expDevWarmupPrefixEnabled"], True)
        self.assertEqual(j["warmupPrefixDevCollectionRunIds"], [PREFIX_RID])
        cases = [
            ({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true"}, "RUN_IDS_REQUIRED"),
            ({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": "1,1"}, "RUN_IDS_DUPLICATE"),
            ({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": "1;2"}, "RUN_IDS_INVALID"),
            ({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "yes"}, "INVALID"),
            ({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID,
              "IN_PROFILE": "wave2_custody_eval", "IN_SUPP_RUN_IDS": "", "IN_WINDOW": "oos_2025_2026_present",
              "IN_RUN_IDS": "123456789"}, "DEV_ONLY"),
            ({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID,
              "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "DEV_ONLY"),
        ]
        for over, code in cases:
            with self.subTest(over=over):
                p = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn("MXM_RESEARCH_WARMUP_PREFIX_" + code, p.stderr)

    def test_on_composes_with_v1v2_and_ux(self):
        p = self.plan({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID,
                       "IN_EXP_AB_C1_V1V2": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        p = self.plan({"IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true", "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID,
                       "IN_EXP_AB_C1_V1V2": "true", "IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true",
                       "IN_SUPP_RUN_IDS": "50680886349,50712703160,50712722422,51848628701"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(p.stdout)["expDevWarmupPrefixEnabled"], True)


class RequestFailClosed(unittest.TestCase):
    def test_request(self):
        self.assertIsNone(ev.warmup_prefix_request(_plan()))
        self.assertIsNone(ev.warmup_prefix_request(_plan(expDevWarmupPrefixEnabled=False)))
        self.assertEqual(ev.warmup_prefix_request(_plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID])), [PREFIX_RID])
        bad = [
            _plan(warmupPrefixDevCollectionRunIds=[PREFIX_RID]),
            _plan(expDevWarmupPrefixEnabled=False, warmupPrefixDevCollectionRunIds=[PREFIX_RID]),
            _plan(expDevWarmupPrefixEnabled="true", warmupPrefixDevCollectionRunIds=[PREFIX_RID]),
            _plan(expDevWarmupPrefixEnabled=1, warmupPrefixDevCollectionRunIds=[PREFIX_RID]),
            _plan(expDevWarmupPrefixEnabled=True),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[]),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID, PREFIX_RID]),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=["abc"]),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[ev.CACHE_RUN]),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID], window="oos_2025_2026_present"),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID], profile="track_b_dev_ablation_h2_h3"),
            _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID], economicQualification=True),
        ]
        for p in bad:
            with self.subTest(p=p):
                with self.assertRaises(SystemExit) as cm:
                    ev.warmup_prefix_request(p)
                self.assertTrue(str(cm.exception.code).startswith("MXM_WAVE2_WARMUP_PREFIX_"), cm.exception.code)


class Staging(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-stage-"))

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_valid_prefix(self):
        m, work = _stage(self.tmp)
        self.assertEqual(m["warmupPrefixRunIds"], [PREFIX_RID])
        self.assertEqual(m["tradeFromUtc"], "2024-10-01T00:00:00Z")
        self.assertEqual(m["activeTradingDays"], 365)
        self.assertEqual(m["prefixWindowUtc"], ["2024-08-27T00:00:00Z", "2024-10-01T00:00:00Z"])
        self.assertEqual(m["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(m["replayCloudParityClaimed"], False)
        self.assertEqual(m["runs"][0]["chunkCount"], 2)
        ev.load_warmup_prefix_manifest(work / "plain", SY)

    def _fails(self, code, **kw):
        roster = kw.pop("roster", None)
        with self.assertRaises(SystemExit) as cm:
            _stage(self.tmp, roster=roster, **kw)
        self.assertIn(code, str(cm.exception.code))

    def test_incomplete_fails(self):
        self._fails("INCOMPLETE", complete=False)

    def test_terms_not_captured_fails(self):
        self._fails("TERMS", terms_status="TERMS_PARTIAL")

    def test_terms_missing_status_fails(self):
        self._fails("TERMS_NOT_CAPTURED", terms_status=None)

    def test_oos_bar_fails(self):
        self._fails("OOS_BOUNDARY_VIOLATION", inject=("EURUSD", "H1", AU))

    def test_bar_at_annual_from_fails(self):
        self._fails("BAR_NOT_BEFORE_ANNUAL_FROM", inject=("EURUSD", "H1", AF))

    def test_oos_rows_seen_nonzero_or_bool_fails(self):
        for v in (1, False, True, "0", 0.0):
            with self.subTest(v=v):
                shutil.rmtree(self.tmp, ignore_errors=True)
                self.tmp.mkdir()
                self._fails("OOS_ROWS_SEEN", oos_rows=v)

    def test_oos_rows_seen_int_zero_ok(self):
        m, _ = _stage(self.tmp, oos_rows=0)
        self.assertEqual(m["oosRowsSeen"], 0)

    def test_window_reaching_into_annual_fails(self):
        self._fails("WINDOW_NOT_BEFORE_ANNUAL_FROM", end=AF + DAY, chunks=[(PS, AF + DAY)])

    def test_window_in_oos_fails(self):
        self._fails("OOS_BOUNDARY_VIOLATION", start=AU, end=AU + 35 * DAY, chunks=[(AU, AU + 35 * DAY)])

    def test_seam_not_contiguous_fails(self):
        self._fails("SEAM_NOT_CONTIGUOUS", end=AF - DAY, chunks=[(PS, AF - DAY)])

    def test_insufficient_window_fails(self):
        self._fails("INSUFFICIENT_WARMUP_COVERAGE", start=AF - 20 * DAY, chunks=[(AF - 20 * DAY, AF)])

    def test_late_first_bar_fails(self):
        self._fails("INSUFFICIENT_WARMUP_COVERAGE", late_first=AF - 20 * DAY)

    def test_seam_gap_fails(self):
        self._fails("SEAM_GAP", seam_gap_days=7, chunks=[(PS, AF - 10 * DAY), (AF - 10 * DAY, AF)])

    def test_missing_symbol_fails(self):
        self._fails("SYMBOL_MISSING", symbols=SY[:-1])

    def test_missing_symbol_files_fails(self):
        self._fails("CHUNK_FILES_MISSING", drop_symbol_bars="XAUUSD")

    def test_extra_symbol_fails(self):
        self._fails("SYMBOL_NOT_IN_EVALUATED_UNIVERSE", symbols=SY + ["NZDUSD"])

    def test_wrong_mode_fails(self):
        self._fails("UNSUPPORTED_MODE", mode="full_session_ticks")

    def test_readonly_violation_fails(self):
        self._fails("READONLY", read_only=False)


class Prepend(unittest.TestCase):
    def test_prepend_orders_and_rejects(self):
        tmp = Path(tempfile.mkdtemp())
        try:
            annual = tmp / "a.csv"
            with open(annual, "w", newline="") as f:
                w = csv.writer(f)
                w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"])
                for s in ("EURUSD", "BTCUSD"):
                    for t in (AF, AF + HOUR):
                        w.writerow([s, t, 1, 1, 1, 1, 1, 1, 1, 1, 3, 3])
            pre = []
            for s in ("EURUSD", "BTCUSD"):
                for r in _bar_rows(s, PS, AF, HOUR):
                    pre.append([s] + r)
            st = ev.prepend_warmup_prefix_bars(annual, pre, HOUR, tmp / "o.csv", ["EURUSD", "BTCUSD"])
            self.assertEqual(st["prefixRows"], len(pre))
            rows = list(csv.reader(open(tmp / "o.csv")))[1:]
            keys = [(int(r[1]), r[0]) for r in rows]
            self.assertEqual(keys, sorted(keys))
            self.assertEqual(len(rows[0]), 12)
            with self.assertRaises(SystemExit):
                ev.prepend_warmup_prefix_bars(annual, pre + [["EURUSD", AF] + pre[0][2:]], HOUR, tmp / "o2.csv", ["EURUSD", "BTCUSD"])
            with self.assertRaises(SystemExit):
                ev.prepend_warmup_prefix_bars(annual, [r for r in pre if r[0] == "EURUSD"], HOUR, tmp / "o3.csv", ["EURUSD", "BTCUSD"])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


class EndToEndNative(unittest.TestCase):
    """Real native Wave2Eval on SYNTHETIC annual ticks (full Dev year) + sealed synthetic prefix artifacts."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="wp-e2e-"))
        cls.recs = H.gen_records(days=365)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def _work(self, name, prefix=True):
        work = self.tmp / name
        plain = work / "plain"
        plain.mkdir(parents=True)
        H.write_ticks(plain / "annual-ticks.bin.gz", self.recs)
        (plain / "FIXTURE.json").write_text(json.dumps({"label": "SYNTHETIC_NOT_BROKER_DATA"}))
        ev.write_json(plain / "shared" / "terms.json", H.custody_terms())
        if prefix:
            art = self.tmp / (name + "-art")
            build_prefix_artifact(art, PREFIX_RID, SY)
            ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, _identity_unseal, b"k" * 32, SY)
        return work

    def _eval(self, work, out, plan, extra=()):
        env = dict(os.environ, MXM_WAVE2_PLAN=json.dumps(plan), PATH=H.dotnet_path_env() + os.pathsep + os.environ.get("PATH", ""))
        p = subprocess.run([sys.executable, "-m", "research.mxm_wave2_custody_eval", "evaluate", "--work", str(work),
                            "--out", str(out), "--exp-q1-attribution", *extra], cwd=str(ROOT), env=env,
                           capture_output=True, text=True)
        return p

    def test_on_starts_exactly_2024_10_01_and_off_is_2024_10_31(self):
        on_plan = _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID])
        won = self._work("on")
        p = self._eval(won, self.tmp / "out-on", on_plan)
        self.assertIn(p.returncode, (0, 3), p.stdout[-2000:] + p.stderr[-2000:])
        rep = json.loads((self.tmp / "out-on" / "wave2_custody_evaluation.json").read_text())
        ns = json.loads((self.tmp / "out-on" / "native_summary.json").read_text())
        self.assertEqual(rep["window"]["tradeFromUtc"], "2024-10-01T00:00:00Z")
        self.assertEqual(ns["tradeFromUtc"], "2024-10-01T00:00:00Z")
        self.assertLess(ns["firstBarUtc"], "2024-10-01T00:00:00Z")
        self.assertGreaterEqual(ns["firstBarUtc"], "2024-08-27T00:00:00Z")
        wp = rep["warmupPrefix"]
        self.assertEqual(wp["activeTradingDays"], 365)
        self.assertEqual(wp["warmupPrefixRunIds"], [PREFIX_RID])
        self.assertEqual(wp["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(wp["replayCloudParityClaimed"], False)
        self.assertEqual(rep["window"]["endUtc"], "2025-10-01T00:00:00Z")
        self.assertGreaterEqual(rep["window"]["effectiveCalendarDays"], 364)
        opp = won / "private-ledgers" / "exp_q1_opportunities.csv"
        self.assertTrue(opp.is_file())
        with open(opp) as fh:
            orows = list(csv.DictReader(fh))
        # Entry decisions happen only after `if (closeTime < tradeFromMs) continue;` (Wave2Eval); the passive recorder also
        # logs raw candidates and executive universe snapshots observed during warm-up, which never open positions.
        dec = [int(r["decision_ms"]) for r in orows if r["position_id"]]
        self.assertTrue(dec)
        self.assertGreaterEqual(min(dec), AF)
        self.assertLess(max(dec), AU)
        cyc = list(csv.DictReader(open(won / "private-ledgers" / "cycles.csv")))
        for c in cyc:
            self.assertGreaterEqual(int(c["entry_ms"]), AF)
        h1 = list(csv.DictReader(open(won / "eval-scratch" / "h1_bid_ask.csv")))
        pre = [int(r["open_ms"]) for r in h1 if int(r["open_ms"]) < AF]
        self.assertTrue(pre)
        self.assertGreaterEqual(min(pre), PS)
        self.assertEqual({r["symbol"] for r in h1 if int(r["open_ms"]) < AF}, set(SY))

        woff = self._work("off", prefix=False)
        p = self._eval(woff, self.tmp / "out-off", _plan())
        self.assertIn(p.returncode, (0, 3), p.stdout[-2000:] + p.stderr[-2000:])
        rep_off = json.loads((self.tmp / "out-off" / "wave2_custody_evaluation.json").read_text())
        self.assertEqual(rep_off["window"]["tradeFromUtc"], "2024-10-31T00:00:00Z")
        self.assertNotIn("warmupPrefix", rep_off)
        self.assertEqual(round((AU - (AF + 30 * DAY)) / DAY), 335)

    def test_off_with_staged_prefix_fails_closed(self):
        w = self._work("off-staged")
        p = self._eval(w, self.tmp / "out-off-staged", _plan())
        self.assertNotEqual(p.returncode, 0)
        st = (self.tmp / "out-off-staged" / "status.json")
        txt = p.stdout + p.stderr + (st.read_text() if st.exists() else "")
        txt += "".join(q.read_text() for q in (self.tmp / "out-off-staged").glob("*.json"))
        self.assertIn("WARMUP_PREFIX_STAGED_WITHOUT_OPT_IN", txt)

    def test_off_rejects_prefix_run_ids(self):
        w = self._work("off-ids", prefix=False)
        p = self._eval(w, self.tmp / "out-off-ids", _plan(warmupPrefixDevCollectionRunIds=[PREFIX_RID]))
        self.assertNotEqual(p.returncode, 0)
        txt = p.stdout + p.stderr + "".join(q.read_text() for q in (self.tmp / "out-off-ids").glob("*.json"))
        self.assertIn("WARMUP_PREFIX_RUN_IDS_WITHOUT_OPT_IN", txt)

    def test_on_without_staged_prefix_fails_closed(self):
        w = self._work("on-missing", prefix=False)
        p = self._eval(w, self.tmp / "out-on-missing", _plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID]))
        self.assertNotEqual(p.returncode, 0)
        txt = p.stdout + p.stderr + "".join(q.read_text() for q in (self.tmp / "out-on-missing").glob("*.json"))
        self.assertIn("WARMUP_PREFIX_MANIFEST_MISSING", txt)


# E568: provenance.sources keys are FULL relative paths (mxm_wave2_custody_eval.source_provenance), never basenames.
# Only these exact source-file hash fields are excluded from the OFF identity comparison.
SOURCE_HASH_KEYS = (
    "src/Mxm.Core/CleanSlate/MhTsrEngine.cs",
    "src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs",
    "src/Mxm.Core/NativeBrokerContractCosts.cs",
    "research/wave2eval/Program.cs",
)


# m-1 (audit intern PR #1305, decizia DIRECTOR): pin-ul pe conținutul surselor rămâne verificat, SEPARAT de comparația
# comportamentală byte-cu-byte. Re-ancorarea cere un commit explicit care actualizează fișierul de pin ȘI motivul.
OFF_SOURCE_PIN_PATH = ROOT / "research" / "exp_warmup_prefix_off_source_pin.json"
OFF_SOURCE_PIN_CHANGED = "OFF_SOURCE_PIN_CHANGED"
# M4 (audit intern PR #1305): research/mxm_wave2_custody_eval.py is not recorded in provenance.sources, so it is pinned
# by its on-disk sha256 only (pin field "diskOnlySources"), on both the baseline tree and the head tree.
DISK_ONLY_PIN_KEYS = (
    "research/mxm_wave2_custody_eval.py",
)
# Toate ieșirile OFF produse de fixture (70 zile, --until-utc 2024-12-10, --exp-q1-attribution), fără cele două excluse
# preexistent (out/wave2_custody_evaluation.md, out/SHA256SUMS). O ieșire lipsă sau nouă face testul să pice.
# FloorGuard varianta A (DIRECTOR ask-w6svy7): rebaseline declarat. Valorile vechi (identitate byte-cu-byte) nu sunt sterse:
# baseline-ul ramane efcc1a0c, iar hash-urile baseline de mai jos sunt cele ale iesirilor OFF neschimbate.
OFF_REBASELINE_BASELINE_SHA256 = {
    "out/native_summary.json": "80f3532564a5b63a8bb5a7906a7f60e1004f95f60f0698880835344f2105fec3",
    "out/status.json": "04c98eeee7344ec2625527d3f85604c806b10c20cf070a2578e1e85cafa99fa7",
    "out/wave2_custody_evaluation.json": "569c55026fa37b386538155f7d669ff68d59347d1dc636d424ca18fe2bcba234",
    "private-ledgers/cycles.csv": "dbbe90facab8da289deb5eeaefb43300fbe87654928b700f3e9d209ab9e205d0",
    "private-ledgers/equity_daily.csv": "95873b460b073c247e99a00a38594ae6372a44bc63ddf7def38ae735cb616f82",
    "private-ledgers/exp_q1_executed.csv": "e1c92f65fd7eac0a812722ed6351b8ab041be1a1778070870bfe9c74afd36d19",
    "private-ledgers/exp_q1_manifest.json": "7af838cf344e4f3346909cad694ffae93a7638d20afba5012929c0bbab99dd69",
    "private-ledgers/exp_q1_opportunities.csv": "ea8412a433112a7a5cd66d59e99e9c2cf6eef16a1cc37fd2f82d4e936dc9f578",
    "private-ledgers/terms.normalized.json": "ade0ae94e3e46be857c804873621dc65916671dc1922b9544c9ac3f7cc337eef",
}
OFF_REBASELINE_HEAD_SHA256 = {
    "out/native_summary.json": "6b1743e9179e599d0236e81e4bc32291d4b9d1e909f8aec802371ae744433a78",
    "out/status.json": "04c98eeee7344ec2625527d3f85604c806b10c20cf070a2578e1e85cafa99fa7",
    "out/wave2_custody_evaluation.json": "bbd0d24f1370acab036859a01a059a7b11f9c59939b423a37ec50984615d1a68",
    "private-ledgers/cycles.csv": "d9c4c3f64154065d27a18cfae31104238c37493357bc1c2a2fd41f92a226556f",
    "private-ledgers/equity_daily.csv": "bee03354c837e128be3d79857181d666a9e5f33e1daa12c99e97d66e7a06f97a",
    "private-ledgers/exp_q1_executed.csv": "f9eb2b7d970ff6ed2a03f1024ed810b1a843fcb90da878b482757cd864847cc6",
    "private-ledgers/exp_q1_manifest.json": "8c8e492b0584441e58fb1681211ab1f624eb5ba85b9a45d17ad91bd46ad4dfba",
    "private-ledgers/exp_q1_opportunities.csv": "946272fbf506dda68a9767ac001f610b8af27fa86dc9278dcf5a343a045df6e9",
    "private-ledgers/terms.normalized.json": "ade0ae94e3e46be857c804873621dc65916671dc1922b9544c9ac3f7cc337eef",
}

OFF_EXPECTED_OUTPUT_KEYS = (
    "out/native_summary.json",
    "out/status.json",
    "out/wave2_custody_evaluation.json",
    "private-ledgers/cycles.csv",
    "private-ledgers/equity_daily.csv",
    "private-ledgers/exp_q1_executed.csv",
    "private-ledgers/exp_q1_manifest.json",
    "private-ledgers/exp_q1_opportunities.csv",
    "private-ledgers/terms.normalized.json",
)


def _load_off_source_pin(path=OFF_SOURCE_PIN_PATH):
    """Load and validate the OFF source pin. Missing file, empty reason or wrong key set => OFF_SOURCE_PIN_CHANGED."""
    if not Path(path).is_file():
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":PIN_FILE_MISSING:" + str(path))
    pin = json.loads(Path(path).read_text())
    reason = pin.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":REASON_MISSING (re-anchoring requires a non-empty reason)")
    if pin.get("baselineRef") != BASE_REF:
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":BASELINE_REF_MISMATCH pin=%r test=%r" % (pin.get("baselineRef"), BASE_REF))
    srcs = pin.get("sources")
    if not isinstance(srcs, dict) or sorted(srcs) != sorted(SOURCE_HASH_KEYS):
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":PIN_KEYS_NOT_EXACT:" + repr(sorted(srcs) if isinstance(srcs, dict) else srcs))
    for k, v in srcs.items():
        if not (isinstance(v, str) and len(v) == 64 and all(c in "0123456789abcdef" for c in v)):
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":PIN_HASH_INVALID:" + k)
    extra = pin.get("diskOnlySources")
    if not isinstance(extra, dict) or sorted(extra) != sorted(DISK_ONLY_PIN_KEYS):
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":PIN_DISK_ONLY_KEYS_NOT_EXACT:" + repr(sorted(extra) if isinstance(extra, dict) else extra))
    for k, v in extra.items():
        if not (isinstance(v, str) and len(v) == 64 and all(c in "0123456789abcdef" for c in v)):
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":PIN_HASH_INVALID:" + k)
    # Two-sided pin (DIRECTOR option A, PR #1299): "sources" stays the BASELINE pin. A PR that legitimately changes a
    # pinned source declares the head hash in "headSources" (path -> {"sha256", "reason"}); the baseline is never
    # re-anchored by the PR itself. See research/README_exp_warmup_prefix_pin.md.
    head = pin.get("headSources", {})
    if not isinstance(head, dict):
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":HEAD:HEAD_SOURCES_NOT_OBJECT")
    for k, v in head.items():
        # Single mechanism (DIRECTOR, extension of #1318): headSources may declare any pinned path, from "sources"
        # or from "diskOnlySources" (e.g. research/mxm_wave2_custody_eval.py, changed legitimately by #1301).
        if k not in srcs and k not in extra:
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":HEAD:HEAD_SOURCES_PATH_NOT_PINNED:" + k
                                 + " (headSources may declare only paths pinned in sources or diskOnlySources)")
        if not isinstance(v, dict) or sorted(v) != ["reason", "sha256"]:
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":HEAD:HEAD_SOURCES_ENTRY_INVALID:" + k)
        h = v["sha256"]
        if not (isinstance(h, str) and len(h) == 64 and all(c in "0123456789abcdef" for c in h)):
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":HEAD:HEAD_SOURCES_HASH_INVALID:" + k)
        if not isinstance(v["reason"], str) or not v["reason"].strip():
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":HEAD:HEAD_SOURCES_REASON_MISSING:" + k
                                 + " (declaring a head source change requires a non-empty reason)")
        # m-3 (audit intern PR #1299, 8545e29a): reason must cite a committed internal audit report.
        # Binding (audit intern PR #1318, M-1): the cited report must contain the declared head sha and the path.
        cite_problem = _audit_binding_problem(v["reason"], (v["sha256"], k))
        if cite_problem:
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":HEAD:HEAD_SOURCES_" + cite_problem + ":" + k)
    for k, want in DISK_ONLY_BASELINE_SHA256.items():
        if extra.get(k) != want:
            raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":BASELINE:DISK_ONLY_BASELINE_REWRITTEN:" + k)
    for problem in _allowlist_audit_problems():
        raise AssertionError(OFF_SOURCE_PIN_CHANGED + ":LINT_ALLOWLIST_" + problem)
    return pin


# m-3: exact citation format inside reason: "audit: team/<raport>.md sha256:<64 hex>".
# The team/ directory is not on the CI runner, so the cited report is committed byte-identically under
# research/audit/<raport>.md and the citation is verified against that committed copy.
AUDIT_CITATION_RE = re.compile(r"audit: team/([A-Za-z0-9][A-Za-z0-9._-]*\.md) sha256:([0-9a-f]{64})(?![0-9A-Za-z])")
AUDIT_REPORT_DIR = ROOT / "research" / "audit"
ALLOWLIST_AUDIT_PATH = ROOT / "research" / "expq1_diff_lint_allowlist_audit.json"
# M-3a: the frozen allowlist manifest is itself pinned by sha256 (constant here).
ALLOWLIST_AUDIT_SHA256 = "730402180fabf8b53efe18099c9820e371aea4bf15a6b3a48ed6666bd95cfb58"  # re-frozen: #1323 declares its FloorGuard EXACT_ADDED / EXACT_REMOVED lines in citedEntries (baseline unchanged)
ALLOWLIST_BASELINE_REF = "032b95c091821a1cef0c2d2febaa8bd4f7be4ec5"
def _fixture_audit_dir(tmp, bindings):
    """Test fixture (temporary, never committed): copy of research/audit plus one APPROVE report per binding
    (path, sha) so that positive controls of declared changes can carry a citation bound to that change.
    Returns (audit_dir, {binding: citation})."""
    d = Path(tmp) / "fixture-audit"
    if not d.exists():
        shutil.copytree(AUDIT_REPORT_DIR, d)
    out = {}
    for i, (path, sha) in enumerate(bindings):
        name = "fixture-binding-%d.md" % i
        f = d / name
        f.write_text("VERDICT: APPROVE WITH RESERVATIONS\nBIND: %s sha256:%s\n" % (path, sha))
        out[(path, sha)] = "audit: team/%s sha256:%s" % (name, hashlib.sha256(f.read_bytes()).hexdigest())
    return d, out


# Baseline diskOnlySources values, pinned as constants (cannot be rewritten by a PR).
DISK_ONLY_BASELINE_SHA256 = {
    "research/mxm_wave2_custody_eval.py": "13839b49e48f7c9642a4e21734ed288ac2b294248d453cb77339d0c9d072214d",
}


def _audit_citation_problem(reason, audit_dir=None):
    """None if reason cites exactly one committed audit report whose sha256 matches; else a problem code."""
    if not isinstance(reason, str):
        return "AUDIT_CITATION_MISSING"
    found = AUDIT_CITATION_RE.findall(reason)
    if not found:
        return "AUDIT_CITATION_MISSING (reason must contain 'audit: team/<raport>.md sha256:<64 hex>')"
    if len(set(found)) != 1:
        return "AUDIT_CITATION_AMBIGUOUS"
    name, want = found[0]
    d = Path(audit_dir or AUDIT_REPORT_DIR)
    f = d / name
    # m-6: a committed report must be a regular file inside research/audit, never a symlink.
    if f.is_symlink() or d.is_symlink():
        return "AUDIT_REPORT_SYMLINK:research/audit/" + name
    if not f.is_file():
        return "AUDIT_REPORT_MISSING:research/audit/" + name
    data = f.read_bytes()
    got = hashlib.sha256(data).hexdigest()
    if got != want:
        return "AUDIT_REPORT_SHA_MISMATCH:research/audit/%s cited %s actual %s" % (name, want[:12], got[:12])
    return _audit_report_content_problem(data.decode("utf-8", errors="replace"), name)


def _audit_report_content_problem(text, name, must_contain=()):
    """Verdict and binding checks on the cited report text.

    The report must carry an approving verdict (APPROVE or APPROVE WITH RESERVATIONS, e.g. 'Clasificare: APPROVE ...')
    and no REQUEST_CHANGES verdict. It must textually contain every string in must_contain (declared sha, path,
    cited allowlist line or its sha256).
    """
    if re.search(r"REQUEST_CHANGES", text):
        return "AUDIT_VERDICT_REQUEST_CHANGES:research/audit/" + name
    if not re.search(r"\bAPPROVE(?:D)?\b(?:\s+WITH\s+RESERVATIONS\b)?", text):
        return "AUDIT_VERDICT_NOT_APPROVE:research/audit/" + name
    for needle in must_contain:
        if needle not in text:
            return "AUDIT_REPORT_NOT_BOUND:%s missing %r" % (name, needle[:80])
    return None


def _audit_binding_problem(reason, must_contain, audit_dir=None):
    """Citation check plus binding: the cited report must contain each string in must_contain."""
    cp = _audit_citation_problem(reason, audit_dir)
    if cp:
        return cp
    name = AUDIT_CITATION_RE.findall(reason)[0][0]
    text = (Path(audit_dir or AUDIT_REPORT_DIR) / name).read_text(encoding="utf-8", errors="replace")
    return _audit_report_content_problem(text, name, must_contain)


def _allowlist_audit_problems(lint_path=None, manifest_path=None, audit_dir=None):
    """m-3: every expq1_diff_lint allowlist entry is either in the frozen baseline (main 032b95c0) or declared in
    citedEntries with a verified audit citation. Returns a list of problems ([] == OK)."""
    import ast
    problems = []
    lp = Path(lint_path or (ROOT / "research" / "expq1_diff_lint.py"))
    mp = Path(manifest_path or ALLOWLIST_AUDIT_PATH)
    if not mp.is_file():
        return ["MANIFEST_MISSING:" + str(mp)]
    if manifest_path is None and hashlib.sha256(mp.read_bytes()).hexdigest() != ALLOWLIST_AUDIT_SHA256:
        problems.append("MANIFEST_SHA_CHANGED:" + hashlib.sha256(mp.read_bytes()).hexdigest()[:12])
    try:
        man = json.loads(mp.read_text())
    except ValueError:
        return ["MANIFEST_INVALID_JSON"]
    base = {}
    for key in ("baselineAdded", "baselineRemoved"):
        v = man.get(key)
        if not isinstance(v, list) or not all(isinstance(x, str) and len(x) == 64 for x in v):
            return ["MANIFEST_INVALID:" + key]
        base[key] = set(v)
    cited = man.get("citedEntries")
    if not isinstance(cited, list):
        return ["MANIFEST_INVALID:citedEntries"]
    if man.get("baselineRef") != ALLOWLIST_BASELINE_REF:
        problems.append("MANIFEST_BASELINE_REF_MISMATCH:%r" % (man.get("baselineRef"),))
    cited_ok = {"EXACT_ADDED": set(), "EXACT_REMOVED": set()}
    for e in cited:
        if not isinstance(e, dict) or sorted(e) != ["citation", "kind", "line"] or e["kind"] not in cited_ok \
                or not isinstance(e["line"], str):
            problems.append("CITED_ENTRY_INVALID:" + repr(e)[:120])
            continue
        lh = hashlib.sha256(e["line"].encode()).hexdigest()
        cp = _audit_citation_problem(e["citation"], audit_dir)
        if not cp:
            name = AUDIT_CITATION_RE.findall(e["citation"])[0][0]
            text = (Path(audit_dir or AUDIT_REPORT_DIR) / name).read_text(encoding="utf-8", errors="replace")
            cp = _audit_report_content_problem(text, name)
            if not cp and e["line"].strip() not in text and lh not in text:
                cp = "AUDIT_REPORT_NOT_BOUND:%s missing cited line or its sha256" % name
        if cp:
            problems.append("CITED_ENTRY_" + cp + ":" + e["kind"] + ":" + e["line"][:80])
            continue
        cited_ok[e["kind"]].add(hashlib.sha256(e["line"].encode()).hexdigest())
    # Read the allowlist statically (AST literal evaluation), without importing or executing the lint module.
    try:
        tree = ast.parse(lp.read_text())
    except (OSError, SyntaxError) as ex:
        return problems + ["LINT_SOURCE_UNREADABLE:" + str(ex)]
    current = {"EXACT_ADDED": set(), "EXACT_REMOVED": set()}
    seen = set()
    for node in tree.body:
        targets = []
        if isinstance(node, ast.Assign):
            targets = [t.id for t in node.targets if isinstance(t, ast.Name)]
            value = node.value
        elif isinstance(node, ast.AugAssign) and isinstance(node.target, ast.Name) and isinstance(node.op, ast.BitOr):
            targets = [node.target.id]
            value = node.value
        else:
            continue
        for t in targets:
            if t in current:
                try:
                    vals = ast.literal_eval(value)
                except ValueError:
                    problems.append("ALLOWLIST_NOT_LITERAL:" + t)
                    continue
                if not all(isinstance(x, str) for x in vals):
                    problems.append("ALLOWLIST_NOT_LITERAL:" + t)
                    continue
                current[t].update(vals)
                seen.add(t)
    for t in current:
        if t not in seen:
            problems.append("ALLOWLIST_NOT_FOUND:" + t)
    problems.extend(_allowlist_mutation_problems(tree))
    for kind, bkey in (("EXACT_ADDED", "baselineAdded"), ("EXACT_REMOVED", "baselineRemoved")):
        for line in sorted(current[kind]):
            hh = hashlib.sha256(line.encode()).hexdigest()
            if hh in base[bkey] or hh in cited_ok[kind]:
                continue
            problems.append("ENTRY_WITHOUT_AUDIT_CITATION:" + kind + ":" + line.strip()[:120])
    return problems


ALLOWLIST_NAMES = ("EXACT_ADDED", "EXACT_REMOVED")


def _allowlist_mutation_problems(tree):
    """M-3b: EXACT_ADDED / EXACT_REMOVED may only be bound by module-level literal assignments
    (EXACT_X = {...}) or literal updates (EXACT_X |= {...}). Any other use (.add, .update, other augmented
    assignment, rebinding through another name, setattr, del, aliasing) is rejected."""
    problems = []
    allowed = set()
    for node in tree.body:
        if isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name)                 and node.targets[0].id in ALLOWLIST_NAMES and isinstance(node.value, (ast.Set, ast.Dict)):
            allowed.add(id(node.targets[0]))
        elif isinstance(node, ast.AugAssign) and isinstance(node.target, ast.Name) and node.target.id in ALLOWLIST_NAMES                 and isinstance(node.op, ast.BitOr) and isinstance(node.value, (ast.Set, ast.Dict)):
            allowed.add(id(node.target))
    parents = {}
    for par in ast.walk(tree):
        for ch in ast.iter_child_nodes(par):
            parents[id(ch)] = par

    def read_only_membership(n):
        par = parents.get(id(n))
        return isinstance(par, ast.Compare) and n in par.comparators and all(isinstance(o, (ast.In, ast.NotIn)) for o in par.ops)

    for node in ast.walk(tree):
        if isinstance(node, ast.Name) and node.id in ALLOWLIST_NAMES and id(node) not in allowed \
                and not (isinstance(node.ctx, ast.Load) and read_only_membership(node)):
            problems.append("ALLOWLIST_MUTATION_OUTSIDE_DECLARED_BLOCKS:%s line %d" % (node.id, node.lineno))
        elif isinstance(node, ast.Attribute) and isinstance(node.value, ast.Name) and node.value.id in ALLOWLIST_NAMES:
            problems.append("ALLOWLIST_MUTATION_OUTSIDE_DECLARED_BLOCKS:%s.%s line %d" % (node.value.id, node.attr, node.lineno))
        elif isinstance(node, ast.Constant) and node.value in ALLOWLIST_NAMES:
            problems.append("ALLOWLIST_NAME_AS_STRING line %d" % node.lineno)
    return problems


def _pin_expected_for_side(pin, side, k):
    """Expected sha256 of pinned source k on a side: baseline always the baseline pin (sources[k] or
    diskOnlySources[k]); head headSources[k] if declared."""
    if side != "baseline":
        entry = (pin.get("headSources") or {}).get(k)
        if entry is not None:
            return entry["sha256"], "headSources"
    if k in pin["sources"]:
        return pin["sources"][k], "sources"
    return pin["diskOnlySources"][k], "diskOnlySources"


def _off_source_pin_problems(pin, recorded_by_side, tree_by_side):
    """Compare recorded provenance.sources hashes and on-disk file hashes with the pin, per side."""
    problems = []
    for side in sorted(recorded_by_side):
        label = "BASELINE" if side == "baseline" else ("HEAD" if side == "head" else "SIDE=" + side)
        rec = recorded_by_side[side]
        for k in SOURCE_HASH_KEYS:
            want, field = _pin_expected_for_side(pin, side, k)
            if k not in rec:
                problems.append("%s recorded %s MISSING" % (label, k))
            elif rec[k] != want:
                problems.append("%s recorded %s %s != pin %s (%s)" % (label, k, rec[k][:12], want[:12], field))
            f = Path(tree_by_side[side]) / k
            if not f.is_file():
                problems.append("%s file %s MISSING" % (label, k))
            else:
                disk = hashlib.sha256(f.read_bytes()).hexdigest()
                if disk != want:
                    problems.append("%s file %s %s != pin %s (%s)" % (label, k, disk[:12], want[:12], field))
        for k in DISK_ONLY_PIN_KEYS:
            want, field = _pin_expected_for_side(pin, side, k)
            f = Path(tree_by_side[side]) / k
            if not f.is_file():
                problems.append("%s file %s MISSING" % (label, k))
            else:
                disk = hashlib.sha256(f.read_bytes()).hexdigest()
                if disk != want:
                    problems.append("%s file %s %s != pin %s (%s)" % (label, k, disk[:12], want[:12], field))
    return problems


def _normalize_off_report(rep):
    """Behavioural normalization of the OFF report. Returns (report, recorded source hashes).

    Only pre-existing metadata is removed: elapsedSeconds, provenance.plainRoot, provenance.sources.headCommit and
    provenance.sources.workingTreeCleanForSources. The four provenance.sources file hashes (SOURCE_HASH_KEYS) are taken
    out of the behavioural comparison and returned so they are verified separately against the pin file (m-1).
    Everything else, including provenance.plan, stays in the byte-for-byte comparison.
    """
    rep.pop("elapsedSeconds", None)
    if isinstance(rep.get("provenance"), dict):
        rep["provenance"].pop("plainRoot", None)  # fixture directory name
    src = (rep.get("provenance") or {}).get("sources") or {}
    for k in ("headCommit", "workingTreeCleanForSources"):
        src.pop(k, None)  # git metadata of the checkout, not evaluation behaviour
    # m-1 (audit PR #1305): provenance.sources sha256 of the pinned source files are NOT dropped silently. They are
    # removed from the BEHAVIOURAL byte comparison only and verified SEPARATELY against the re-anchorable pin file
    # (research/exp_warmup_prefix_off_source_pin.json); a mismatch fails with OFF_SOURCE_PIN_CHANGED.
    recorded = {k: src[k] for k in SOURCE_HASH_KEYS if k in src}
    for k in SOURCE_HASH_KEYS:
        src.pop(k, None)
    return rep, recorded


def _collect_outputs(out, ledgers, tmp_bytes):
    """Collect evaluation outputs keyed by ROOT-QUALIFIED relative path ("out/..." / "private-ledgers/...").

    Keying by basename would let two outputs with the same basename in different directories overwrite each other and
    could mask a behavioural difference. A duplicate key fails explicitly.
    """
    files = {}
    for root, label in ((out, "out"), (ledgers, "private-ledgers")):
        for q in sorted(root.rglob("*")):
            if q.is_file() and q.name not in ("wave2_custody_evaluation.md", "SHA256SUMS"):
                key = label + "/" + q.relative_to(root).as_posix()
                if key in files:
                    raise AssertionError("E568_DUPLICATE_OUTPUT_KEY:" + key)
                files[key] = q.read_bytes().replace(tmp_bytes, b"<TMP>")
    if "out/wave2_custody_evaluation.json" not in files:
        raise AssertionError("E568_REPORT_MISSING")
    return files


class OffIdentityVsMain(unittest.TestCase):
    """Flag OFF (absent): plan and native evaluation outputs byte-identical to main efcc1a0c (PR #1300 merged)."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="wp-base-"))
        blob = subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF, "research", "docs", "src"],
                              capture_output=True, check=True).stdout
        with tarfile.open(fileobj=io.BytesIO(blob)) as tf:
            tf.extractall(cls.tmp, filter="data")
        cls.recs = H.gen_records(days=70)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def _eval(self, tree, name):
        work = self.tmp / name
        plain = work / "plain"
        plain.mkdir(parents=True)
        ticks = self.tmp / "fixture-annual-ticks.bin.gz"
        if not ticks.exists():
            H.write_ticks(ticks, self.recs)  # gzip header carries mtime: write once, copy bytes
        shutil.copyfile(ticks, plain / "annual-ticks.bin.gz")
        (plain / "FIXTURE.json").write_text(json.dumps({"label": "SYNTHETIC_NOT_BROKER_DATA"}))
        ev.write_json(plain / "shared" / "terms.json", H.custody_terms())
        out = self.tmp / (name + "-out")
        env = dict(os.environ, MXM_WAVE2_PLAN="", PATH=H.dotnet_path_env() + os.pathsep + os.environ.get("PATH", ""))
        p = subprocess.run([sys.executable, "-m", "research.mxm_wave2_custody_eval", "evaluate", "--work", str(work),
                            "--out", str(out), "--until-utc", "2024-12-10T00:00:00Z", "--non-canonical", "--exp-q1-attribution"],
                           cwd=str(tree), env=env, capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout[-1500:] + p.stderr[-1500:])
        files = _collect_outputs(out, work / "private-ledgers", str(self.tmp).encode())
        rep = json.loads(files["out/wave2_custody_evaluation.json"])
        rep, recorded = _normalize_off_report(rep)
        files["out/wave2_custody_evaluation.json"] = json.dumps(rep, sort_keys=True).encode()
        return files, recorded

    def _sides(self):
        """Evaluate baseline and head once per class (the pin test and the behavioural test share the same runs)."""
        cls = type(self)
        if not hasattr(cls, "_sides_cache"):
            cls._sides_cache = (self._eval(self.tmp, "base"), self._eval(ROOT, "head"))
        return cls._sides_cache

    def test_off_source_pin_unchanged(self):
        """Separate source-content pin (m-1): recorded provenance.sources hashes and the files on disk must equal the pin."""
        pin = _load_off_source_pin()
        (_, base_src), (_, head_src) = self._sides()
        problems = _off_source_pin_problems(pin, {"baseline": base_src, "head": head_src},
                                            {"baseline": self.tmp, "head": ROOT})
        if problems:
            self.fail(OFF_SOURCE_PIN_CHANGED + ": " + "; ".join(problems)
                      + " -- if this HEAD source change (sources or diskOnlySources path) is legitimate, declare it in"
                      + " headSources of " + OFF_SOURCE_PIN_PATH.name + " (sha256 + reason citing a committed audit:"
                      + " 'audit: team/<raport>.md sha256:<64 hex>') in an explicit commit; sources and diskOnlySources"
                      + " stay the BASELINE pin (see research/README_exp_warmup_prefix_pin.md)")

    def test_off_evaluation_byte_identical_to_main(self):
        (a, _), (b, _) = self._sides()
        self.assertEqual(sorted(a), sorted(b))
        self.assertEqual(sorted(a), sorted(OFF_EXPECTED_OUTPUT_KEYS), "OFF fixture output set changed")
        # FloorGuard varianta A (DIRECTOR ask-w6svy7): rebaseline declarat al identitatii OFF.
        # Contractul vechi era egalitatea byte-cu-byte baseline efcc1a0c == head; el ramane mai jos, in comentariu.
        # admittedEntries 131 -> 135, cicluri 144 -> 148. Baseline-ul efcc1a0c nu este mutat: hash-urile lui sunt fixate separat.
        def _stable(key, blob):
            # provenance.inputs hashes annual-ticks.bin.gz, whose gzip header carries mtime, so the report hash
            # is not stable across runs. Drop only that fixture metadata before hashing the report.
            if key == "out/wave2_custody_evaluation.json":
                rep = json.loads(blob)
                if isinstance(rep.get("provenance"), dict):
                    rep["provenance"].pop("inputs", None)
                blob = json.dumps(rep, sort_keys=True).encode()
            return hashlib.sha256(blob).hexdigest()
        for k in a:
            self.assertEqual(_stable(k, a[k]), OFF_REBASELINE_BASELINE_SHA256[k], ("baseline", k))
            self.assertEqual(_stable(k, b[k]), OFF_REBASELINE_HEAD_SHA256[k], ("head", k))
        # for k in a:
        #     if a[k] != b[k] and k.endswith(".json"):
        #         import difflib
        #         print("DIFF", k, "\n".join(list(difflib.unified_diff(json.dumps(json.loads(a[k]), indent=1, sort_keys=True).splitlines(), json.dumps(json.loads(b[k]), indent=1, sort_keys=True).splitlines(), lineterm=""))[:80]))
        #     self.assertEqual(a[k], b[k], k)
        self.assertIn("private-ledgers/exp_q1_opportunities.csv", a)
        # T1 guard, behavioural: the bytes actually compared must still carry provenance.plan, so widening the
        # exclusion to the whole provenance block (T1) fails here even when every compared output is identical.
        for side in (a, b):
            cmp_prov = json.loads(side["out/wave2_custody_evaluation.json"]).get("provenance")
            self.assertIsInstance(cmp_prov, dict, "OFF_PROVENANCE_EXCLUDED_FROM_COMPARISON")
            self.assertIsInstance(cmp_prov.get("plan"), dict, "OFF_PROVENANCE_PLAN_EXCLUDED_FROM_COMPARISON")

    def test_plan_off_identical_to_main(self):
        base_wf = subprocess.run(["git", "-C", str(ROOT), "show", BASE_REF + ":.github/workflows/mxm-custody-evaluation-and-research.yml"],
                                 capture_output=True, check=True, text=True).stdout

        def extract(text):
            lines = text.splitlines()
            start = next(i for i, l in enumerate(lines) if l.strip() == "python - <<'PY'")
            body = []
            for l in lines[start + 1:]:
                if l.strip() == "PY":
                    break
                body.append(l)
            ind = min(len(l) - len(l.lstrip()) for l in body if l.strip())
            return "\n".join(l[ind:] for l in body) + "\n"
        outs = []
        for text in (base_wf, WF.read_text()):
            td = Path(tempfile.mkdtemp())
            env = dict(os.environ, IN_PROFILE="track_c_dev_exp_q1_attribution", IN_ENGINE="clean_slate_mhtsr",
                       IN_WINDOW="annual_2024_2025", IN_RUN_IDS="", IN_OOS_END="", IN_STUDY_SCRIPT="",
                       IN_SUPP_RUN_IDS="50680886349,50712703160,50712722422", GITHUB_OUTPUT=str(td / "out"),
                       GITHUB_STEP_SUMMARY=str(td / "sum"))
            p = subprocess.run([sys.executable, "-c", extract(text)], capture_output=True, text=True, env=env, cwd=str(ROOT))
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append((p.stdout, (td / "out").read_text()))
            shutil.rmtree(td)
        self.assertEqual(outs[0], outs[1])


# --------------------------------------------------------------------------- delta audit PR #1296 (MINOR-1, MINOR-2, ED60 exclusivity)
import base64  # noqa: E402
from research import test_custody_resumed_chunks as RC  # noqa: E402

PRIOR_RID = "60000000000"
FOREIGN_RID = "60000000777"


def _utc(s):
    return int(datetime.strptime(s, "%Y-%m-%d").replace(tzinfo=timezone.utc).timestamp() * 1000)


def _drop_internal_range(art: Path, lo: int, hi: int, symbols=None):
    """Remove authentic bars with lo <= open_ms < hi from every chunk (identity sealing), then re-hash chunk + root SUMS."""
    for cdir in sorted(d for d in art.glob("chunk-*") if d.is_dir()):
        man = json.loads((cdir / "manifest.json").read_text())
        for rel, meta in man["files"].items():
            if not (rel.endswith("-H1.csv") or rel.endswith("-M5.csv")):
                continue
            if symbols is not None and rel.split("/")[-1].rsplit("-", 1)[0] not in symbols:
                continue
            sp = cdir / meta["sealed"]
            rows = list(csv.reader(io.StringIO(sp.read_bytes().decode())))
            kept = [rows[0]] + [r for r in rows[1:] if r and not (lo <= int(r[0]) < hi)]
            data = _csv_bytes(kept[1:])
            sp.write_bytes(data)
            h = hashlib.sha256(data).hexdigest()
            meta["sealedSha256"] = h
            meta["plainSha256"] = h
        (cdir / "manifest.json").write_text(json.dumps(man, indent=2))
        C3._write_sha256sums(cdir)
    C3._write_sha256sums(art)


def _max_gap(rows_opens):
    o = sorted(rows_opens)
    return max((b - a for a, b in zip(o, o[1:])), default=0)


class InternalContinuity(unittest.TestCase):
    """MINOR-1: internal continuity of the warm-up prefix (per symbol, H1 and M5)."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-cont-"))

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_threshold_is_five_days(self):
        self.assertEqual(ev.WARMUP_PREFIX_MAX_INTERNAL_GAP_MS, 5 * DAY)
        self.assertEqual(ev.WARMUP_PREFIX_MAX_INTERNAL_GAP_MS, ev.COVERAGE_MAX_SILENCE_MS)

    def test_normal_weekend_gaps_accepted(self):
        m, work = _stage(self.tmp)
        worst = 0
        for sym in SY:
            with open(work / "plain" / "warmup-prefix" / ("run-" + PREFIX_RID) / "bars" / (sym + "-H1.csv")) as fh:
                rows = list(csv.reader(fh))
            worst = max(worst, _max_gap([int(r[0]) for r in rows[1:] if r]))
            self.assertLessEqual(m["runs"][0]["perSymbol"][sym]["maxInternalGapH1Hours"], 120.0)
        # non-crypto FX/indices: the weekend closure is a real internal gap of roughly 48-72h and is accepted
        self.assertGreaterEqual(worst, 47 * HOUR)
        self.assertLessEqual(worst, 72 * HOUR)

    def test_19_day_internal_gap_rejected_fail_closed(self):
        # audit witness test_OBS_internal_gap_accepted: 2024-09-06 -> 2024-09-25 (19 days) on all symbols, H1 and M5
        art = self.tmp / "art"
        build_prefix_artifact(art, PREFIX_RID, SY)
        _drop_internal_range(art, _utc("2024-09-06"), _utc("2024-09-25"))
        work = self.tmp / "work"
        (work / "plain").mkdir(parents=True)
        with self.assertRaises(SystemExit) as cm:
            ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, _identity_unseal, b"k" * 32, list(SY))
        self.assertIn("MXM_WAVE2_WARMUP_PREFIX_INTERNAL_GAP:", str(cm.exception.code))
        self.assertFalse((work / "plain" / ev.WARMUP_PREFIX_MANIFEST).exists())

    def test_19_day_internal_gap_single_symbol_rejected(self):
        art = self.tmp / "art"
        build_prefix_artifact(art, PREFIX_RID, SY)
        _drop_internal_range(art, _utc("2024-09-06"), _utc("2024-09-25"), symbols={"EURUSD"})
        work = self.tmp / "work"
        (work / "plain").mkdir(parents=True)
        with self.assertRaises(SystemExit) as cm:
            ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, _identity_unseal, b"k" * 32, list(SY))
        self.assertIn("INTERNAL_GAP:EURUSD", str(cm.exception.code))

    def test_gap_just_above_five_days_rejected_and_at_five_days_accepted(self):
        sym = "BTCUSD"  # trades every day: exact gap control
        base = _utc("2024-09-10")
        for gap, ok in ((5 * DAY, True), (5 * DAY + HOUR, False)):
            with self.subTest(gap_hours=gap / HOUR):
                tmp = Path(tempfile.mkdtemp(dir=self.tmp))
                art = tmp / "art"
                build_prefix_artifact(art, PREFIX_RID, SY)
                # drop H1 opens strictly inside (base, base + gap) and the M5 opens likewise -> open-to-open gap == gap
                for cdir in sorted(d for d in art.glob("chunk-*") if d.is_dir()):
                    man = json.loads((cdir / "manifest.json").read_text())
                    for rel, meta in man["files"].items():
                        if rel in ("bars/BTCUSD-H1.csv", "bars/BTCUSD-M5.csv"):
                            sp = cdir / meta["sealed"]
                            rows = list(csv.reader(io.StringIO(sp.read_bytes().decode())))
                            kept = [r for r in rows[1:] if r and not (base < int(r[0]) < base + gap)]
                            data = _csv_bytes(kept)
                            sp.write_bytes(data)
                            meta["sealedSha256"] = meta["plainSha256"] = hashlib.sha256(data).hexdigest()
                    (cdir / "manifest.json").write_text(json.dumps(man, indent=2))
                    C3._write_sha256sums(cdir)
                C3._write_sha256sums(art)
                work = tmp / "work"
                (work / "plain").mkdir(parents=True)
                if ok:
                    ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, _identity_unseal, b"k" * 32, list(SY))
                else:
                    with self.assertRaises(SystemExit) as cm:
                        ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, _identity_unseal, b"k" * 32, list(SY))
                    self.assertIn("INTERNAL_GAP:BTCUSD", str(cm.exception.code))

    def test_prepend_rejects_internal_gap_second_defence(self):
        rows = []
        for sym in SY:
            for r in _bar_rows(sym, PS, AF, HOUR):
                if sym == "EURUSD" and _utc("2024-09-06") <= r[0] < _utc("2024-09-25"):
                    continue
                rows.append([sym] + [str(x) for x in r])
        annual = self.tmp / "annual.csv"
        annual.write_bytes(_csv_bytes([]).replace(b"open_ms,", b"symbol,open_ms,", 1))
        # build annual csv with symbol column
        buf = io.StringIO()
        w = csv.writer(buf, lineterminator="\n")
        w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c"])
        for sym in SY:
            for r in _bar_rows(sym, AF, AF + 2 * DAY, HOUR):
                w.writerow([sym] + r)
        annual.write_text(buf.getvalue())
        with self.assertRaises(SystemExit) as cm:
            ev.prepend_warmup_prefix_bars(annual, rows, HOUR, self.tmp / "out.csv", list(SY))
        self.assertIn("INTERNAL_GAP:EURUSD", str(cm.exception.code))


def _resumed_prefix_artifact(art: Path, dispatched: str, *, resumed=(0,), prior=PRIOR_RID, mark=True,
                             top_flag=True, chunk_run=None, prior_decl=True, drop_root_coverage=False):
    """Prefix artifact whose `resumed` chunks are byte copies sealed by `prior` (run-bound envelope header)."""
    build_prefix_artifact(art, dispatched, SY)
    cm = json.loads((art / "chunk-manifest.json").read_text())
    for e in cm["chunks"]:
        idx = e["chunkIndex"]
        cdir = art / e["dir"]
        is_res = idx in resumed
        seal_run = (chunk_run or prior) if is_res else dispatched
        man = json.loads((cdir / "manifest.json").read_text())
        man["runId"] = seal_run
        for rel, meta in man["files"].items():
            sp = cdir / meta["sealed"]
            env = RC.envelope(sp.read_bytes(), seal_run)
            sp.write_bytes(env)
            meta["sealedSha256"] = hashlib.sha256(env).hexdigest()
        (cdir / "manifest.json").write_text(json.dumps(man, indent=2))
        C3._write_sha256sums(cdir)
        e["resumed"] = bool(is_res and mark)
    cm["resumedFromPriorArtifact"] = top_flag
    if prior_decl:
        cm["priorRunId"] = prior
    (art / "chunk-manifest.json").write_text(json.dumps(cm, indent=2))
    C3._write_sha256sums(art)
    if drop_root_coverage:
        lines = [l for l in (art / "SHA256SUMS").read_text().splitlines() if not l.endswith("chunk-000/manifest.json")]
        (art / "SHA256SUMS").write_text("\n".join(lines) + "\n")


class ResumedPrefixChunks(unittest.TestCase):
    """MINOR-2: warm-up prefix staging honours PR #1295 resumed-chunk authorization and seal run id."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-resume-"))

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _stage(self, art, fake):
        work = self.tmp / "work"
        (work / "plain").mkdir(parents=True, exist_ok=True)
        return ev.stage_warmup_prefix_collections([(art, PREFIX_RID, None)], work, fake, b"k" * 32, list(SY)), work

    def test_resumed_prefix_chunk_verified_and_staged(self):
        art = self.tmp / "art"
        _resumed_prefix_artifact(art, PREFIX_RID, resumed=(0,))
        fake = RC.FakeUnseal()
        m, work = self._stage(art, fake)
        self.assertEqual(m["warmupPrefixRunIds"], [PREFIX_RID])
        self.assertEqual(m["runs"][0]["chunkCount"], 2)
        self.assertEqual(m["tradeFromUtc"], "2024-10-01T00:00:00Z")
        self.assertIn(PRIOR_RID, fake.calls)
        self.assertIn(PREFIX_RID, fake.calls)
        self.assertEqual(set(fake.calls), {PRIOR_RID, PREFIX_RID})
        ev.load_warmup_prefix_manifest(work / "plain", SY)
        self.assertTrue((work / "plain" / "warmup-prefix" / ("run-" + PREFIX_RID) / "bars" / "EURUSD-H1.csv").is_file())

    def test_foreign_run_id_not_marked_resumed_rejected(self):
        art = self.tmp / "art"
        _resumed_prefix_artifact(art, PREFIX_RID, resumed=(0,), mark=False, top_flag=False, prior_decl=False)
        with self.assertRaises(SystemExit) as cm:
            self._stage(art, RC.FakeUnseal())
        self.assertIn("MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN", str(cm.exception.code))

    def test_foreign_third_run_rejected_even_if_declared_prior_differs(self):
        art = self.tmp / "art"
        _resumed_prefix_artifact(art, PREFIX_RID, resumed=(0,), chunk_run=FOREIGN_RID)
        with self.assertRaises(SystemExit) as cm:
            self._stage(art, RC.FakeUnseal())
        self.assertIn("MXM_WAVE2_RESUMED_CHUNK_RUN_ID_NOT_DECLARED_PRIOR", str(cm.exception.code))

    def test_resumed_chunk_not_covered_by_root_sums_rejected(self):
        art = self.tmp / "art"
        _resumed_prefix_artifact(art, PREFIX_RID, resumed=(0,), drop_root_coverage=True)
        with self.assertRaises(SystemExit) as cm:
            self._stage(art, RC.FakeUnseal())
        self.assertIn("SHA256SUMS", str(cm.exception.code))


class Ed60Exclusive(unittest.TestCase):
    """exp_ed60_forensic and exp_dev_warmup_prefix_enabled are mutually exclusive, fail-closed."""

    def plan(self, over):
        proc, _ = DP._plan(over)
        return proc

    def test_workflow_both_true_rejected(self):
        p = self.plan({"IN_EXP_ED60_FORENSIC": "true", "IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true",
                       "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID})
        self.assertNotEqual(p.returncode, 0)
        self.assertIn("MXM_RESEARCH_EXP_ED60_FORENSIC_EXCLUDES_WARMUP_PREFIX", p.stderr)

    def test_workflow_each_alone_accepted(self):
        p = self.plan({"IN_EXP_ED60_FORENSIC": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertNotIn("expDevWarmupPrefixEnabled", json.loads(p.stdout))
        p = self.plan({"IN_EXP_ED60_FORENSIC": "false", "IN_EXP_DEV_WARMUP_PREFIX_ENABLED": "true",
                       "IN_WARMUP_PREFIX_DEV_RUN_IDS": PREFIX_RID})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertNotIn("expEd60Forensic", json.loads(p.stdout))

    def test_orchestrator_plan_both_rejected(self):
        with self.assertRaises(SystemExit) as cm:
            ev.warmup_prefix_request(_plan(expDevWarmupPrefixEnabled=True, warmupPrefixDevCollectionRunIds=[PREFIX_RID],
                                          expEd60Forensic=True))
        self.assertEqual(str(cm.exception.code), "MXM_WAVE2_WARMUP_PREFIX_EXCLUDES_EXP_ED60_FORENSIC")
        # ED60 alone (prefix OFF) is untouched
        self.assertIsNone(ev.warmup_prefix_request(_plan(expEd60Forensic=True)))

    def test_track_c_both_rejected(self):
        from research import track_c_dev_exp_q1_attribution as T
        old = os.environ.get("MXM_WAVE2_PLAN")
        os.environ["MXM_WAVE2_PLAN"] = json.dumps(_plan(profile="track_c_dev_exp_q1_attribution",
                                                     expDevWarmupPrefixEnabled=True,
                                                     warmupPrefixDevCollectionRunIds=[PREFIX_RID], expEd60Forensic=True))
        try:
            with self.assertRaises(SystemExit) as cm:
                T.run_native_arms(self.tmp if hasattr(self, "tmp") else Path(tempfile.mkdtemp()), Path(tempfile.mkdtemp()),
                                  exp_ed60_forensic=True)
            self.assertEqual(str(cm.exception.code), "MXM_EXP_ED60_FORENSIC_EXCLUDES_WARMUP_PREFIX")
        finally:
            if old is None:
                os.environ.pop("MXM_WAVE2_PLAN", None)
            else:
                os.environ["MXM_WAVE2_PLAN"] = old


class E568ProvenanceAndOutputKeys(unittest.TestCase):
    """E568: provenance.sources keys are full relative paths; output collection must not collapse equal basenames."""

    def test_source_provenance_keys_are_full_relative_paths(self):
        src = ev.source_provenance(None)
        file_keys = [k for k in src if k not in ("headCommit", "workingTreeCleanForSources")]
        self.assertTrue(file_keys)
        for k in file_keys:
            self.assertIn("/", k, k)
            self.assertTrue((ROOT / k).is_file(), k)
        self.assertEqual(len({Path(k).name for k in file_keys}), len(file_keys))
        self.assertTrue(set(file_keys) <= set(SOURCE_HASH_KEYS), file_keys)

    def test_same_basename_in_two_directories_is_kept_apart(self):
        with tempfile.TemporaryDirectory() as td:
            t = Path(td)
            out, led = t / "out", t / "ledgers"
            (out / "sub").mkdir(parents=True)
            led.mkdir()
            (out / "wave2_custody_evaluation.json").write_text("{}")
            (out / "cycles.csv").write_text("base-out")
            (out / "sub" / "status.json").write_text("nested")
            (led / "cycles.csv").write_text("private-ledgers")
            (led / "status.json").write_text("ledger-status")
            files = _collect_outputs(out, led, b"<none>")
            self.assertEqual(files["out/cycles.csv"], b"base-out")
            self.assertEqual(files["private-ledgers/cycles.csv"], b"private-ledgers")
            self.assertEqual(files["out/sub/status.json"], b"nested")
            self.assertEqual(files["private-ledgers/status.json"], b"ledger-status")
            # a behavioural difference in one of the colliding basenames stays visible
            (led / "cycles.csv").write_text("private-ledgers-CHANGED")
            files2 = _collect_outputs(out, led, b"<none>")
            self.assertNotEqual(files["private-ledgers/cycles.csv"], files2["private-ledgers/cycles.csv"])
            self.assertEqual(files["out/cycles.csv"], files2["out/cycles.csv"])

    def test_basename_mutant_would_mask_the_difference(self):
        # Witness for the old collector: keying by basename lets the later file overwrite the earlier one.
        with tempfile.TemporaryDirectory() as td:
            t = Path(td)
            out, led = t / "out", t / "ledgers"
            out.mkdir()
            led.mkdir()
            (out / "wave2_custody_evaluation.json").write_text("{}")
            (led / "wave2_custody_evaluation.json").write_text("{\"x\": 1}")
            old = {}
            for q in list(out.rglob("*")) + list(led.rglob("*")):
                if q.is_file():
                    old[q.name] = q.read_bytes()
            self.assertEqual(len(old), 1)  # collision: one entry survives
            new = _collect_outputs(out, led, b"<none>")
            self.assertEqual(len([k for k in new if k.endswith("wave2_custody_evaluation.json")]), 2)

    def test_exclusion_is_strict_to_source_hash_fields(self):
        src = {"research/wave2eval/Program.cs": "a", "research/other/Behavioral.json": "b", "src/x/Behavioral.csv": "c",
               "headCommit": "d"}
        for k in SOURCE_HASH_KEYS:
            src.pop(k, None)
        self.assertIn("research/other/Behavioral.json", src)
        self.assertIn("src/x/Behavioral.csv", src)


class M1OffSourcePinSeparated(unittest.TestCase):
    """m-1: source hashes are pinned separately; provenance (incl. provenance.plan) stays in the behavioural comparison."""

    @staticmethod
    def _report():
        return {"elapsedSeconds": 1.0, "finalBalance": "300",
                "provenance": {"plainRoot": "/tmp/x", "plan": {"engine": "clean_slate_mhtsr"},
                               "sources": dict({k: "a" * 64 for k in SOURCE_HASH_KEYS},
                                               headCommit="c" * 40, workingTreeCleanForSources=True)}}

    def test_pin_file_valid_with_reason_and_matches_baseline_ref(self):
        pin = _load_off_source_pin()
        self.assertTrue(pin["reason"].strip())
        self.assertEqual(pin["baselineRef"], BASE_REF)
        self.assertEqual(sorted(pin["sources"]), sorted(SOURCE_HASH_KEYS))

    def test_pin_without_reason_or_missing_fails_closed(self):
        pin = json.loads(OFF_SOURCE_PIN_PATH.read_text())
        with tempfile.TemporaryDirectory() as td:
            q = Path(td) / "pin.json"
            for bad in (dict(pin, reason=""), dict(pin, reason="   "), {k: v for k, v in pin.items() if k != "reason"}):
                q.write_text(json.dumps(bad))
                with self.assertRaises(AssertionError) as cm:
                    _load_off_source_pin(q)
                self.assertIn("REASON_MISSING", str(cm.exception))
            q.write_text(json.dumps(dict(pin, sources=dict(pin["sources"], **{"research/other.py": "b" * 64}))))
            with self.assertRaises(AssertionError) as cm:
                _load_off_source_pin(q)
            self.assertIn(OFF_SOURCE_PIN_CHANGED, str(cm.exception))
            with self.assertRaises(AssertionError) as cm:
                _load_off_source_pin(Path(td) / "absent.json")
            self.assertIn("PIN_FILE_MISSING", str(cm.exception))

    def test_source_hash_change_is_reported_as_pin_change_not_silently_ignored(self):
        pin = _load_off_source_pin()
        rep = self._report()
        rep["provenance"]["sources"].update(pin["sources"])
        _, rec = _normalize_off_report(json.loads(json.dumps(rep)))
        head_expected = {k: _pin_expected_for_side(pin, "head", k)[0] for k in SOURCE_HASH_KEYS}
        probs = _off_source_pin_problems(pin, {"head": dict(head_expected)}, {"head": ROOT})
        self.assertEqual(probs, [])
        changed = dict(head_expected)
        changed["research/wave2eval/Program.cs"] = "0" * 64
        probs = _off_source_pin_problems(pin, {"head": changed}, {"head": ROOT})
        self.assertTrue(any("recorded research/wave2eval/Program.cs" in x for x in probs), probs)
        probs = _off_source_pin_problems(pin, {"head": {}}, {"head": ROOT})
        self.assertTrue(any("MISSING" in x for x in probs), probs)

    def test_source_hashes_separated_from_behavioural_comparison(self):
        a = self._report()
        b = self._report()
        b["provenance"]["sources"]["research/wave2eval/Program.cs"] = "f" * 64
        na, ra = _normalize_off_report(a)
        nb, rb = _normalize_off_report(b)
        self.assertEqual(json.dumps(na, sort_keys=True), json.dumps(nb, sort_keys=True))
        self.assertNotEqual(ra, rb)  # still captured for the separate pin check

    def test_provenance_plan_marker_m7_stays_in_behavioural_comparison(self):
        # M7: provenance.plan gains auditMutantMarker. It must remain visible after normalization (kills T1+M7).
        a = self._report()
        b = self._report()
        b["provenance"]["plan"]["auditMutantMarker"] = "M7"
        na, _ = _normalize_off_report(a)
        nb, _ = _normalize_off_report(b)
        self.assertIn("provenance", na)
        self.assertNotEqual(json.dumps(na, sort_keys=True), json.dumps(nb, sort_keys=True))

    def test_behavioural_field_change_stays_visible(self):
        a = self._report()
        b = self._report()
        b["finalBalance"] = "301"
        na, _ = _normalize_off_report(a)
        nb, _ = _normalize_off_report(b)
        self.assertNotEqual(json.dumps(na, sort_keys=True), json.dumps(nb, sort_keys=True))

    def test_eval_path_normalizes_only_through_normalize_off_report(self):
        # T1 widens the exclusion with rep.pop("provenance", None). Wherever it is inserted in the OFF comparison path,
        # provenance must not be removed: _eval delegates to _normalize_off_report and neither drops provenance.
        import inspect
        ev_src = inspect.getsource(OffIdentityVsMain._eval)
        nm_src = inspect.getsource(_normalize_off_report)
        self.assertIn("_normalize_off_report(rep)", ev_src)
        for src in (ev_src, nm_src):
            self.assertNotIn('pop("provenance"', src)
            self.assertNotIn("pop('provenance'", src)
            self.assertNotIn('del rep["provenance"]', src)


class TwoSidedHeadSourcesPin(unittest.TestCase):
    """Two-sided OFF source pin (DIRECTOR option A): sources = BASELINE pin, headSources = declared HEAD changes.

    Mutants, each killed by the loader or by the side-aware comparison:
      (i)   Program.cs changed on the head without a headSources entry;
      (ii)  headSources entry with an empty / missing reason;
      (iii) headSources sha256 different from the file on disk;
      (iv)  headSources entry for a path that is not in sources (masking an unpinned path).
    Also: the baseline side is always checked against sources, even when headSources declares the path.
    """

    PROG = "research/wave2eval/Program.cs"

    def setUp(self):
        self.pin = _load_off_source_pin()
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-twosided-"))
        self.base = self.tmp / "baseline"
        self.head = self.tmp / "head"
        for tree in (self.base, self.head):
            for k in tuple(SOURCE_HASH_KEYS) + tuple(DISK_ONLY_PIN_KEYS):
                (tree / k).parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(ROOT / k, tree / k)
        # baseline tree = the pinned baseline content: sources must match it exactly (checked below).
        for k in SOURCE_HASH_KEYS:
            if hashlib.sha256((self.base / k).read_bytes()).hexdigest() != self.pin["sources"][k]:
                blob = subprocess.run(["git", "-C", str(ROOT), "show", BASE_REF + ":" + k],
                                      capture_output=True, check=True).stdout
                (self.base / k).write_bytes(blob)
        for k in DISK_ONLY_PIN_KEYS:
            if hashlib.sha256((self.base / k).read_bytes()).hexdigest() != self.pin["diskOnlySources"][k]:
                blob = subprocess.run(["git", "-C", str(ROOT), "show", BASE_REF + ":" + k],
                                      capture_output=True, check=True).stdout
                (self.base / k).write_bytes(blob)

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    @staticmethod
    def _disk(tree, keys):
        return {k: hashlib.sha256((tree / k).read_bytes()).hexdigest() for k in keys}

    def _problems(self, pin):
        rec_b = self._disk(self.base, SOURCE_HASH_KEYS)
        rec_h = self._disk(self.head, SOURCE_HASH_KEYS)
        return _off_source_pin_problems(pin, {"baseline": rec_b, "head": rec_h},
                                        {"baseline": self.base, "head": self.head})

    def _load(self, pin):
        q = self.tmp / "pin.json"
        q.write_text(json.dumps(pin, indent=2))
        return _load_off_source_pin(q)

    def _without_head_entry(self):
        pin = json.loads(json.dumps(self.pin))
        pin.setdefault("headSources", {}).pop(self.PROG, None)
        return pin

    def test_control_two_sided_pin_passes_on_both_sides(self):
        self.assertIn(self.PROG, self.pin.get("headSources", {}), "PR #1299 declares its Program.cs change in headSources")
        self.assertEqual(self._problems(self.pin), [])

    def test_baseline_is_always_checked_against_sources(self):
        # headSources declares the head hash; the baseline must still equal sources (baseline pin), not headSources.
        (self.base / self.PROG).write_bytes((self.base / self.PROG).read_bytes() + b"\n// baseline drift\n")
        probs = self._problems(self.pin)
        self.assertTrue(any(x.startswith("BASELINE file " + self.PROG) and "(sources)" in x for x in probs), probs)
        self.assertFalse(any(x.startswith("HEAD") for x in probs), probs)

    def test_mutant_i_head_source_changed_without_head_sources_entry(self):
        pin = self._without_head_entry()
        probs = self._problems(pin)
        self.assertTrue(any(x.startswith("HEAD file " + self.PROG) and "(sources)" in x for x in probs), probs)
        self.assertTrue(any(x.startswith("HEAD recorded " + self.PROG) for x in probs), probs)

    def test_mutant_i_b_declared_head_changed_again_without_updating_head_sources(self):
        # REPIN-type: source changes after the headSources declaration, headSources not updated.
        (self.head / self.PROG).write_bytes((self.head / self.PROG).read_bytes() + b"\n// REPIN mutant\n")
        probs = self._problems(self.pin)
        self.assertTrue(any(x.startswith("HEAD file " + self.PROG) and "(headSources)" in x for x in probs), probs)

    def test_mutant_ii_head_sources_reason_empty_or_missing(self):
        for bad_reason in ("", "   "):
            pin = json.loads(json.dumps(self.pin))
            pin["headSources"][self.PROG]["reason"] = bad_reason
            with self.assertRaises(AssertionError) as cm:
                self._load(pin)
            self.assertIn("HEAD:HEAD_SOURCES_REASON_MISSING", str(cm.exception))
        pin = json.loads(json.dumps(self.pin))
        del pin["headSources"][self.PROG]["reason"]
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD:HEAD_SOURCES_ENTRY_INVALID", str(cm.exception))

    def test_mutant_iii_head_sources_differs_from_disk(self):
        pin = json.loads(json.dumps(self.pin))
        pin["headSources"][self.PROG]["sha256"] = "0" * 64
        import sys
        mod = sys.modules[__name__]
        fd, cites = _fixture_audit_dir(self.tmp, [(self.PROG, "0" * 64)])
        pin["headSources"][self.PROG]["reason"] = "declared sha differs; " + cites[(self.PROG, "0" * 64)]
        saved = mod.AUDIT_REPORT_DIR
        mod.AUDIT_REPORT_DIR = fd
        try:
            probs = self._problems(self._load(pin))
        finally:
            mod.AUDIT_REPORT_DIR = saved
        self.assertTrue(any(x.startswith("HEAD file " + self.PROG) and "(headSources)" in x for x in probs), probs)
        self.assertFalse(any(x.startswith("BASELINE") for x in probs), probs)

    def test_mutant_iv_head_sources_path_not_in_sources(self):
        pin = json.loads(json.dumps(self.pin))
        # Since the diskOnly extension, a diskOnlySources path IS declarable in headSources, but only with a valid
        # audit citation: "mask" has none, so the entry is still rejected (see DiskOnlyHeadSources).
        pin["headSources"]["research/mxm_wave2_custody_eval.py"] = {"sha256": "1" * 64, "reason": "mask"}
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD:HEAD_SOURCES_AUDIT_CITATION_MISSING", str(cm.exception))
        self.assertIn("research/mxm_wave2_custody_eval.py", str(cm.exception))
        pin = json.loads(json.dumps(self.pin))
        pin["headSources"]["research/not_pinned.py"] = {"sha256": "1" * 64, "reason": "mask"}
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD:HEAD_SOURCES_PATH_NOT_PINNED", str(cm.exception))

    def test_head_sources_entry_invalid_hash_fails_closed(self):
        pin = json.loads(json.dumps(self.pin))
        pin["headSources"][self.PROG]["sha256"] = "XYZ"
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD:HEAD_SOURCES_HASH_INVALID", str(cm.exception))


class Val1AbPreregManifest(unittest.TestCase):
    """Byte identity of the committed Val 1 A/B preregistrations (research/prereg/) against their manifest sha256."""

    MANIFEST = ROOT / "research" / "prereg" / "val1_ab_prereg_manifest.json"
    EXPECTED = {
        "research/prereg/quant-val1-combined-ab-dev-prereg.v1-baddba10.md":
            ("baddba1066b05a0bec610c089166ddd2c30020c6fcfa6dfe4ea8a6d93733890a", "v1"),
        "research/prereg/quant-val1-combined-ab-dev-prereg.v2-2d85b1c4.md":
            ("2d85b1c470a2d43f7aac23114cdd0db2f69f41fa93c00cdde4799a6ffe4ccb08", "v2"),
        "research/prereg/quant-val1-combined-ab-dev-prereg.md":
            ("055eced1eb9d8e9f23570f99749273d39ae058452cc63a17cc142b79be5a56c7", "A2"),
        "research/prereg/quant-val1-combined-ab-dev-prereg.A3.md":
            ("c66397c65f36645bf856a5626f277e398a60e0bed83c1fcec9b32d07f83c09de", "A3"),
    }

    def test_manifest_hashes_match_files_and_frozen_values(self):
        m = json.loads(self.MANIFEST.read_text())
        self.assertEqual(m["truthMode"], "commit date is later than creation; proof of anteriority is the sha256 "
                                         "reported to MXM DIRECTOR at creation time (agent messages), not the git date")
        got = {f["path"]: (f["sha256"], f["role"]) for f in m["files"]}
        self.assertEqual(got, self.EXPECTED)
        for path, (sha, _) in self.EXPECTED.items():
            self.assertEqual(hashlib.sha256((ROOT / path).read_bytes()).hexdigest(), sha, path)

    def test_chain_prefixes_are_unchanged(self):
        a2 = (ROOT / "research/prereg/quant-val1-combined-ab-dev-prereg.md").read_bytes()
        v1 = (ROOT / "research/prereg/quant-val1-combined-ab-dev-prereg.v1-baddba10.md").read_bytes()
        v2 = (ROOT / "research/prereg/quant-val1-combined-ab-dev-prereg.v2-2d85b1c4.md").read_bytes()
        self.assertEqual(a2[:len(v1)], v1)
        self.assertEqual(a2[:len(v2)], v2)


class M3AuditCitation(unittest.TestCase):
    """m-3 (audit intern PR #1299, 8545e29a): headSources and lint allowlist entries must cite a committed audit report.

    Citation format inside reason: "audit: team/<raport>.md sha256:<64 hex>". The report is committed byte-identically
    under research/audit/<raport>.md because team/ is not present on the CI runner.
    """

    REPORT = "internal-audit-pr1299-8545e29a-binding.md"
    REPORT_SHA = "666912699793d0622bd68d1ea5389f0bcea9ee2bc40aa5366db35434969855bd"
    PROG = "research/wave2eval/Program.cs"
    NAN_LINE = 'if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); continue; }'

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-m3-"))
        self.audit = self.tmp / "audit"
        shutil.copytree(AUDIT_REPORT_DIR, self.audit)
        self.pin = json.loads(OFF_SOURCE_PIN_PATH.read_text())

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _load(self, pin):
        q = self.tmp / "pin.json"
        q.write_text(json.dumps(pin, indent=2))
        return _load_off_source_pin(q)

    def _with_reason(self, reason):
        pin = json.loads(json.dumps(self.pin))
        pin["headSources"][self.PROG]["reason"] = reason
        return pin

    def _citation_problem_with_local_audit(self, reason):
        return _audit_citation_problem(reason, self.audit)

    def test_control_committed_citation_passes(self):
        pin = _load_off_source_pin()
        reason = pin["headSources"][self.PROG]["reason"]
        # m-4 re-baseline (audit intern PR #1318 @ f7c942bd): the committed Program.cs reason is no longer pinned to the
        # #1299 binding citation; any later legitimate declaration (e.g. #1301) cites its own audit report. The reason must
        # still carry exactly one citation that verifies (committed report, sha256, approving verdict, binding).
        found = AUDIT_CITATION_RE.findall(reason)
        self.assertEqual(len(set(found)), 1, reason)
        self.assertIsNone(_audit_binding_problem(reason, (pin["headSources"][self.PROG]["sha256"], self.PROG)))
        self.assertEqual(hashlib.sha256((AUDIT_REPORT_DIR / self.REPORT).read_bytes()).hexdigest(), self.REPORT_SHA)
        self.assertIsNone(_audit_citation_problem(reason))
        self.assertEqual(_allowlist_audit_problems(), [])

    def test_mutant_reason_without_citation(self):
        for reason in ("x", "PR #1299 Val 1B wiring in Program.cs; OFF byte-identical (audit 5175eccb)",
                       "audit: team/internal-audit-pr1299-8545e29a.md sha256:222367d9"):
            with self.assertRaises(AssertionError) as cm:
                self._load(self._with_reason(reason))
            self.assertIn("HEAD_SOURCES_AUDIT_CITATION_MISSING", str(cm.exception), reason)

    def test_mutant_wrong_sha(self):
        bad = "0" * 64
        with self.assertRaises(AssertionError) as cm:
            self._load(self._with_reason("wiring; audit: team/%s sha256:%s" % (self.REPORT, bad)))
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_SHA_MISMATCH", str(cm.exception))

    def test_mutant_cited_report_missing(self):
        with self.assertRaises(AssertionError) as cm:
            self._load(self._with_reason("wiring; audit: team/internal-audit-pr1299-does-not-exist.md sha256:%s" % self.REPORT_SHA))
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_MISSING:research/audit/internal-audit-pr1299-does-not-exist.md", str(cm.exception))

    def test_mutant_valid_citation_of_another_file_than_committed(self):
        # The citation is well formed and its sha256 is the real sha256 of another committed file (the prereg A2),
        # but the report committed under the cited name is the audit report: sha mismatch => FAIL.
        other = ROOT / "research" / "prereg" / "quant-val1-combined-ab-dev-prereg.md"
        other_sha = hashlib.sha256(other.read_bytes()).hexdigest()
        self.assertNotEqual(other_sha, self.REPORT_SHA)
        with self.assertRaises(AssertionError) as cm:
            self._load(self._with_reason("wiring; audit: team/%s sha256:%s" % (self.REPORT, other_sha)))
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_SHA_MISMATCH", str(cm.exception))
        # Same sha, but the cited name is a different report that is not the committed one.
        with self.assertRaises(AssertionError) as cm:
            self._load(self._with_reason("wiring; audit: team/quant-val1-combined-ab-dev-prereg.md sha256:%s" % other_sha))
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_MISSING", str(cm.exception))

    def _lint_copy(self, extra_removed=None, extra_added=None):
        lp = self.tmp / "expq1_diff_lint.py"
        text = (ROOT / "research" / "expq1_diff_lint.py").read_text()
        if extra_removed is not None:
            anchor = "EXACT_REMOVED = {\n"
            self.assertEqual(text.count(anchor), 1)
            text = text.replace(anchor, anchor + "    " + repr(extra_removed) + ",\n", 1)
        if extra_added is not None:
            anchor = "EXACT_ADDED = {\n"
            self.assertEqual(text.count(anchor), 1)
            text = text.replace(anchor, anchor + "    " + repr(extra_added) + ",\n", 1)
        lp.write_text(text)
        return lp

    def test_mutant_allowlist_entry_without_citation(self):
        lp = self._lint_copy(extra_removed=self.NAN_LINE)
        probs = _allowlist_audit_problems(lint_path=lp)
        self.assertTrue(any(x.startswith("ENTRY_WITHOUT_AUDIT_CITATION:EXACT_REMOVED") for x in probs), probs)
        lp2 = self._lint_copy(extra_added="if (!double.IsFinite(rawGrossBps)) { Count(\"REJECT_NON_FINITE_GROSS_PREDICTION\"); }")
        probs = _allowlist_audit_problems(lint_path=lp2)
        self.assertTrue(any(x.startswith("ENTRY_WITHOUT_AUDIT_CITATION:EXACT_ADDED") for x in probs), probs)

    def test_allowlist_cited_entry_passes_only_with_valid_citation(self):
        new_line = "if (!double.IsFinite(rawGrossBps)) { Count(\"REJECT_NON_FINITE_GROSS_PREDICTION\"); }"
        lp = self._lint_copy(extra_added=new_line)
        man = json.loads(ALLOWLIST_AUDIT_PATH.read_text())
        mp = self.tmp / "allow.json"
        # m-4 re-baseline: keep citedEntries already declared by the committed manifest (e.g. #1301) and add the fixture entry.
        man["citedEntries"] = list(man.get("citedEntries") or []) + [{"kind": "EXACT_ADDED", "line": new_line, "citation": "x"}]
        mp.write_text(json.dumps(man))
        probs = _allowlist_audit_problems(lint_path=lp, manifest_path=mp)
        self.assertTrue(any("CITED_ENTRY_AUDIT_CITATION_MISSING" in x for x in probs), probs)
        # The #1299 reports do not mention this line, so a bound citation needs a report that contains it (fixture).
        man["citedEntries"][-1]["citation"] = "audit: team/%s sha256:%s" % (self.REPORT, self.REPORT_SHA)
        mp.write_text(json.dumps(man))
        probs = _allowlist_audit_problems(lint_path=lp, manifest_path=mp)
        self.assertTrue(any("CITED_ENTRY_AUDIT_REPORT_NOT_BOUND" in x for x in probs), probs)
        fd = self.tmp / "cited-audit"
        shutil.copytree(AUDIT_REPORT_DIR, fd)
        (fd / "fixture-cited.md").write_text("VERDICT: APPROVE WITH RESERVATIONS\n" + new_line + "\n")
        man["citedEntries"][-1]["citation"] = "audit: team/fixture-cited.md sha256:%s" % hashlib.sha256(
            (fd / "fixture-cited.md").read_bytes()).hexdigest()
        mp.write_text(json.dumps(man))
        self.assertEqual(_allowlist_audit_problems(lint_path=lp, manifest_path=mp, audit_dir=fd), [])

    def test_mutant_auditor_ma2_off_change_plus_repin_plus_allowlist(self):
        # Auditor MA2: delete the NaN fail-closed continue (OFF path not exercised by the synthetic fixture),
        # re-pin headSources to the mutated Program.cs hash with reason "x", and whitelist the removed line in the lint.
        prog = self.tmp / "Program.cs"
        src = (ROOT / self.PROG).read_text()
        old = 'if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); continue; }'
        self.assertEqual(src.count(old), 1)
        prog.write_text(src.replace(old, 'if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); }', 1))
        mutated_sha = hashlib.sha256(prog.read_bytes()).hexdigest()
        pin = json.loads(json.dumps(self.pin))
        pin["headSources"][self.PROG]["sha256"] = mutated_sha  # REPIN
        pin["headSources"][self.PROG]["reason"] = "x"
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD_SOURCES_AUDIT_CITATION_MISSING", str(cm.exception))
        lp = self._lint_copy(extra_removed=old,
                             extra_added='if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); }')
        probs = _allowlist_audit_problems(lint_path=lp)
        self.assertTrue(any(x.startswith("ENTRY_WITHOUT_AUDIT_CITATION:EXACT_REMOVED") for x in probs), probs)
        self.assertTrue(any(x.startswith("ENTRY_WITHOUT_AUDIT_CITATION:EXACT_ADDED") for x in probs), probs)
        # Even with the honest citation copied from #1299, the lint entries still need their own citedEntries declaration:
        # copying the citation into reason alone does not whitelist new allowlist lines.
        pin["headSources"][self.PROG]["reason"] = self.pin["headSources"][self.PROG]["reason"]
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_NOT_BOUND", str(cm.exception))
        self.assertTrue(_allowlist_audit_problems(lint_path=lp))


class DiskOnlyHeadSources(unittest.TestCase):
    """Single mechanism: headSources may declare diskOnlySources paths (e.g. research/mxm_wave2_custody_eval.py).

    Baseline diskOnly stays checked against diskOnlySources; head diskOnly is checked against headSources when declared.
    The declaration requires the same verified audit citation as any headSources entry.
    """

    DISK = "research/mxm_wave2_custody_eval.py"
    CITE = "audit: team/internal-audit-pr1299-8545e29a.md sha256:222367d917bb44b7a30a2aa6c1ac967121c75de22b4ca9a1ad90d5f8d4dd2337"

    def setUp(self):
        self.pin = _load_off_source_pin()
        # m-4 re-baseline (audit intern PR #1318 @ f7c942bd): the committed pin may legitimately declare the diskOnly
        # path in headSources (e.g. #1301). The undeclared-state controls below start from the committed pin WITHOUT that
        # declaration, so they keep testing the undeclared diskOnly behaviour whatever the committed state is.
        self.committed_pin = self.pin
        self.pin = json.loads(json.dumps(self.pin))
        self.pin.get("headSources", {}).pop(self.DISK, None)
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-diskonly-"))
        import sys
        self.mod = sys.modules[__name__]
        self.base = self.tmp / "baseline"
        self.head = self.tmp / "head"
        for tree in (self.base, self.head):
            for k in tuple(SOURCE_HASH_KEYS) + tuple(DISK_ONLY_PIN_KEYS):
                (tree / k).parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(ROOT / k, tree / k)
        for k in tuple(SOURCE_HASH_KEYS):
            if hashlib.sha256((self.base / k).read_bytes()).hexdigest() != self.pin["sources"][k]:
                (self.base / k).write_bytes(subprocess.run(["git", "-C", str(ROOT), "show", BASE_REF + ":" + k],
                                                          capture_output=True, check=True).stdout)
        for k in DISK_ONLY_PIN_KEYS:
            if hashlib.sha256((self.base / k).read_bytes()).hexdigest() != self.pin["diskOnlySources"][k]:
                (self.base / k).write_bytes(subprocess.run(["git", "-C", str(ROOT), "show", BASE_REF + ":" + k],
                                                          capture_output=True, check=True).stdout)
        # Simulated legitimate head change of the diskOnly file (as #1301 will do), only inside this temp tree.
        (self.head / self.DISK).write_bytes((self.head / self.DISK).read_bytes() + b"\n# simulated opt-in diskOnly change\n")
        self.head_sha = hashlib.sha256((self.head / self.DISK).read_bytes()).hexdigest()
        # The #1299 reports bind only Program.cs; a diskOnly declaration needs its own bound report (fixture here).
        fd, cites = _fixture_audit_dir(self.tmp, [(self.DISK, self.head_sha), (self.DISK, "0" * 64)])
        self.CITE = cites[(self.DISK, self.head_sha)]
        self.CITE0 = cites[(self.DISK, "0" * 64)]
        self.saved_audit = self.mod.AUDIT_REPORT_DIR
        self.mod.AUDIT_REPORT_DIR = fd

    def tearDown(self):
        self.mod.AUDIT_REPORT_DIR = self.saved_audit
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _problems(self, pin):
        rec = lambda tree: {k: hashlib.sha256((tree / k).read_bytes()).hexdigest() for k in SOURCE_HASH_KEYS}
        return _off_source_pin_problems(pin, {"baseline": rec(self.base), "head": rec(self.head)},
                                        {"baseline": self.base, "head": self.head})

    def _load(self, pin):
        q = self.tmp / "pin.json"
        q.write_text(json.dumps(pin, indent=2))
        return _load_off_source_pin(q)

    def _declared(self, sha=None, reason=None):
        pin = json.loads(json.dumps(self.pin))
        pin.setdefault("headSources", {})[self.DISK] = {
            "sha256": sha or self.head_sha,
            "reason": reason if reason is not None else "simulated diskOnly opt-in change; " + self.CITE}
        return pin

    def test_control_declared_disk_only_change_with_citation_passes(self):
        self.assertNotEqual(self.head_sha, self.pin["diskOnlySources"][self.DISK])
        self.assertEqual(self._problems(self._load(self._declared())), [])

    def test_control_undeclared_unchanged_disk_only_still_passes(self):
        shutil.copyfile(self.base / self.DISK, self.head / self.DISK)
        self.assertEqual(self._problems(self.pin), [])

    def test_mutant_1_disk_only_changed_without_head_sources_entry(self):
        probs = self._problems(self.pin)
        self.assertTrue(any(x.startswith("HEAD file " + self.DISK) and "(diskOnlySources)" in x for x in probs), probs)

    def test_mutant_2_disk_only_head_sources_without_or_invalid_citation(self):
        for reason in ("x", "diskOnly change without citation"):
            with self.assertRaises(AssertionError) as cm:
                self._load(self._declared(reason=reason))
            self.assertIn("HEAD_SOURCES_AUDIT_CITATION_MISSING", str(cm.exception), reason)
        with self.assertRaises(AssertionError) as cm:
            self._load(self._declared(reason="change; audit: team/internal-audit-pr1299-8545e29a.md sha256:" + "0" * 64))
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_SHA_MISMATCH", str(cm.exception))
        with self.assertRaises(AssertionError) as cm:
            self._load(self._declared(reason="change; audit: team/no-such-audit.md sha256:"
                                      + "222367d917bb44b7a30a2aa6c1ac967121c75de22b4ca9a1ad90d5f8d4dd2337"))
        self.assertIn("HEAD_SOURCES_AUDIT_REPORT_MISSING", str(cm.exception))

    def test_mutant_3_disk_only_head_sources_differs_from_disk(self):
        probs = self._problems(self._load(self._declared(sha="0" * 64, reason="differs; " + self.CITE0)))
        self.assertTrue(any(x.startswith("HEAD file " + self.DISK) and "(headSources)" in x for x in probs), probs)
        self.assertFalse(any(x.startswith("BASELINE") for x in probs), probs)

    def test_mutant_baseline_disk_only_modified_with_declared_entry(self):
        (self.base / self.DISK).write_bytes((self.base / self.DISK).read_bytes() + b"\n# baseline drift\n")
        probs = self._problems(self._load(self._declared()))
        self.assertTrue(any(x.startswith("BASELINE file " + self.DISK) and "(diskOnlySources)" in x for x in probs), probs)

    def test_unpinned_path_still_rejected(self):
        pin = json.loads(json.dumps(self.pin))
        pin.setdefault("headSources", {})["research/not_pinned.py"] = {"sha256": "1" * 64, "reason": "x; " + self.CITE}
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("HEAD:HEAD_SOURCES_PATH_NOT_PINNED:research/not_pinned.py", str(cm.exception))


class M3BindingAndFreeze(unittest.TestCase):
    """Audit intern PR #1318 (REQUEST_CHANGES): citation bound to the declared change, verdict, frozen manifest,
    AST allowlist mutations, symlink. Mutants are built on temporary copies (fixtures), not on the repo state."""

    PROG = "research/wave2eval/Program.cs"
    DISK = "research/mxm_wave2_custody_eval.py"
    NAN_OLD = 'if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); continue; }'
    NAN_NEW = 'if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); }'

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="wp-m3b-"))
        self.audit = self.tmp / "audit"
        self.audit.mkdir()
        self.pin = json.loads(OFF_SOURCE_PIN_PATH.read_text())
        self.sha = self.pin["headSources"][self.PROG]["sha256"]

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _report(self, name, text):
        f = self.audit / name
        f.write_text(text)
        return "audit: team/%s sha256:%s" % (name, hashlib.sha256(f.read_bytes()).hexdigest())

    def _bound_report(self, name="audit-fixture.md", verdict="Clasificare: APPROVE WITH RESERVATIONS", extra=""):
        return self._report(name, "# fixture\n%s\n%s\n%s\n%s\n%s\n" % (verdict, self.PROG, self.sha, self.NAN_OLD, self.NAN_NEW) + extra)

    def _pin_with(self, citation, sha=None, path=None):
        pin = json.loads(json.dumps(self.pin))
        path = path or self.PROG
        pin["headSources"][path] = {"sha256": sha or self.sha, "reason": "fixture; " + citation}
        return pin

    def _load(self, pin):
        q = self.tmp / "pin.json"
        q.write_text(json.dumps(pin, indent=2))
        return _load_off_source_pin(q)

    def _bind(self, citation, sha=None, path=None):
        path = path or self.PROG
        return _audit_binding_problem(citation, (sha or self.sha, path), self.audit)

    def test_control_fixture_report_bound_and_approved_passes(self):
        self.assertIsNone(self._bind(self._bound_report()))
        self.assertEqual(_allowlist_audit_problems(), [])

    def test_control_committed_pin_loads(self):
        _load_off_source_pin()

    def test_auditor_ma2_with_copied_1299_citation_killed(self):
        src = (ROOT / self.PROG).read_text()
        self.assertEqual(src.count(self.NAN_OLD), 1)
        mut_sha = hashlib.sha256(src.replace(self.NAN_OLD, self.NAN_NEW, 1).encode()).hexdigest()
        copied = self.pin["headSources"][self.PROG]["reason"]
        problem = _audit_binding_problem(copied, (mut_sha, self.PROG))
        self.assertIsNotNone(problem)
        self.assertIn("AUDIT_REPORT_NOT_BOUND", problem)

    def test_auditor_fabricated_or_empty_report_killed(self):
        empty = self._report("empty.md", "")
        self.assertIn("AUDIT_VERDICT_NOT_APPROVE", self._bind(empty))
        fabricated = self._report("fabricated.md", "# raport inventat\nVerdict: looks fine\n")
        self.assertIn("AUDIT_VERDICT_NOT_APPROVE", self._bind(fabricated))

    def test_auditor_request_changes_report_killed(self):
        rc = self._report("rc.md", "Clasificare: APPROVE WITH RESERVATIONS\nVerdict final: REQUEST_CHANGES\n%s\n%s\n" % (self.PROG, self.sha))
        self.assertIn("AUDIT_VERDICT_REQUEST_CHANGES", self._bind(rc))

    def test_report_bound_to_other_sha_or_path_killed(self):
        cit = self._bound_report()
        self.assertIn("AUDIT_REPORT_NOT_BOUND", self._bind(cit, sha="1" * 64))
        self.assertIn("AUDIT_REPORT_NOT_BOUND", self._bind(cit, path=self.DISK))

    def test_auditor_baseline_injection_killed(self):
        man = json.loads(ALLOWLIST_AUDIT_PATH.read_text())
        man["baselineAdded"].append(hashlib.sha256(self.NAN_NEW.encode()).hexdigest())
        mp = self.tmp / "allow.json"
        mp.write_text(json.dumps(man, indent=2, ensure_ascii=False) + "\n")
        self.assertNotEqual(hashlib.sha256(mp.read_bytes()).hexdigest(), ALLOWLIST_AUDIT_SHA256)
        # the committed manifest path is pinned; a copy is checked by pointing the constant check at the real path only,
        # so verify the constant itself detects any change of the committed file content.
        self.assertEqual(hashlib.sha256(ALLOWLIST_AUDIT_PATH.read_bytes()).hexdigest(), ALLOWLIST_AUDIT_SHA256)
        import research.test_exp_warmup_prefix as mod
        saved = mod.ALLOWLIST_AUDIT_PATH
        try:
            mod.ALLOWLIST_AUDIT_PATH = mp
            probs = _allowlist_audit_problems()
        finally:
            mod.ALLOWLIST_AUDIT_PATH = saved
        self.assertTrue(any(x.startswith("MANIFEST_SHA_CHANGED") for x in probs), probs)

    def test_auditor_runtime_update_killed(self):
        lp = self.tmp / "lint.py"
        t = (ROOT / "research" / "expq1_diff_lint.py").read_text()
        anchor = 'if __name__ == "__main__":'
        self.assertEqual(t.count(anchor), 1)
        t = t.replace(anchor, "EXACT_ADDED.update({%r})\nEXACT_REMOVED.update({%r})\n\n" % (self.NAN_NEW, self.NAN_OLD) + anchor, 1)
        lp.write_text(t)
        probs = _allowlist_audit_problems(lint_path=lp)
        self.assertTrue(any(x.startswith("ALLOWLIST_MUTATION_OUTSIDE_DECLARED_BLOCKS") for x in probs), probs)

    def test_auditor_symlink_report_killed(self):
        real = self.tmp / "outside.md"
        real.write_text("Clasificare: APPROVE\n%s\n%s\n" % (self.PROG, self.sha))
        link = self.audit / "link.md"
        link.symlink_to(real)
        cit = "audit: team/link.md sha256:%s" % hashlib.sha256(real.read_bytes()).hexdigest()
        self.assertIn("AUDIT_REPORT_SYMLINK", self._bind(cit))

    def test_disk_only_baseline_rewrite_killed(self):
        pin = json.loads(json.dumps(self.pin))
        pin["diskOnlySources"][self.DISK] = "2" * 64
        with self.assertRaises(AssertionError) as cm:
            self._load(pin)
        self.assertIn("DISK_ONLY_BASELINE_REWRITTEN", str(cm.exception))


if __name__ == "__main__":
    unittest.main()
