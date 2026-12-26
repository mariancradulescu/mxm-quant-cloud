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
BASE_REF = os.environ.get("MXM_EXP_WARMUP_PREFIX_BASELINE_REF", "e1661f70a4d0428c2018897d50a4588d85df7b37")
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


class OffIdentityVsMain(unittest.TestCase):
    """Flag OFF (absent): plan and native evaluation outputs byte-identical to main e1661f70."""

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
        files = {}
        for q in list(out.rglob("*")) + list((work / "private-ledgers").rglob("*")):
            if q.is_file() and q.name not in ("wave2_custody_evaluation.md", "SHA256SUMS"):
                files[q.name] = q.read_bytes().replace(str(self.tmp).encode(), b"<TMP>")
        rep = json.loads(files["wave2_custody_evaluation.json"])
        rep.pop("elapsedSeconds", None)
        if isinstance(rep.get("provenance"), dict):
            rep["provenance"].pop("plainRoot", None)  # fixture directory name
        src = (rep.get("provenance") or {}).get("sources") or {}
        for k in ("headCommit", "workingTreeCleanForSources"):
            src.pop(k, None)  # git metadata of the checkout, not evaluation behaviour
        files["wave2_custody_evaluation.json"] = json.dumps(rep, sort_keys=True).encode()
        return files

    def test_off_evaluation_byte_identical_to_main(self):
        a = self._eval(self.tmp, "base")
        b = self._eval(ROOT, "head")
        self.assertEqual(sorted(a), sorted(b))
        for k in a:
            if a[k] != b[k] and k.endswith(".json"):
                import difflib
                print("DIFF", k, "\n".join(list(difflib.unified_diff(json.dumps(json.loads(a[k]), indent=1, sort_keys=True).splitlines(), json.dumps(json.loads(b[k]), indent=1, sort_keys=True).splitlines(), lineterm=""))[:80]))
            self.assertEqual(a[k], b[k], k)
        self.assertIn("exp_q1_opportunities.csv", a)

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


if __name__ == "__main__":
    unittest.main()
