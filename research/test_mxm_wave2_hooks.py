"""MC-18 R2 witnesses for the Wave 2 workflow hooks (no secrets, no network beyond 127.0.0.1).

Run from the repository root with dotnet 10 on PATH:
    python -m unittest research.test_mxm_wave2_hooks -v

All market data here is SYNTHETIC and all RSA keys are throwaway test keys generated in the
test; nothing produced by these tests is broker evidence.
"""
from __future__ import annotations

import base64
import csv
import gzip
import http.server
import io
import json
import math
import os
import pickle
import random
import shutil
import signal
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import unittest
import zipfile
from contextlib import redirect_stderr
from decimal import Decimal
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import mxm_wave2_readonly_collect as col  # noqa: E402

SY = ev.ANNUAL_SYMBOLS
START = 1_727_740_800_000  # 2024-10-01
DAY = 86_400_000
HOUR = 3_600_000
M5 = 300_000
TICK = struct.Struct("<qiBq")
# symbol: (price, min units, lot units, leverage, pip position)
SPEC = {"AAPL.US": (200, "1", "1", 5, 2), "BTCUSD": (60000, "0.01", "1", 2, 1), "ETHUSD": (3000, "0.01", "1", 2, 1),
        "EURJPY": (160, "1000", "100000", 30, 2), "EURUSD": (1.08, "1000", "100000", 30, 4),
        "GBPUSD": (1.27, "1000", "100000", 30, 4), "GER40-F": (18000, "0.1", "1", 20, 1),
        "SpotBrent": (80, "1", "1", 10, 2), "SpotCrude": (76, "1", "1", 10, 2), "US500": (5000, "0.1", "1", 20, 1),
        "USDJPY": (148, "1000", "100000", 30, 2), "XAGUSD": (28, "1", "1", 10, 3), "XAUUSD": (2300, "0.01", "1", 20, 2)}
OBSERVED_NOW = 1_797_465_600_000  # 2026-12-17: current capture (projected backward, declared)
TEST_TOKEN = "ghs_TESTTOKEN_mc18_DO_NOT_LEAK_123"


def to_eur(sym, px):
    q = ev.QUOTE_ASSET[sym]
    return px / {"USD": 1.08, "JPY": 160.0, "EUR": 1.0}[q]


def gen_records(days=70, seed=7, symbols=SY, start=START):
    rnd = random.Random(seed)
    recs = []
    for i, s in enumerate(SY):
        if s not in symbols:
            continue
        px = SPEC[s][0]
        v = 0.003 if s in ("BTCUSD", "ETHUSD") else 0.0008
        crypto = s in ("BTCUSD", "ETHUSD")
        mom = 0.0
        t, end = start, start + days * DAY
        while t < end:
            wd = ((t // DAY) + 3) % 7
            if not crypto and wd >= 5:
                t += M5
                continue
            jump = rnd.gauss(0, 0.01) if (not crypto and wd == 0 and t % DAY == 0) else 0.0
            mom = 0.9 * mom + rnd.gauss(0, v * 0.3)
            px *= math.exp(mom + rnd.gauss(0, v) + jump)
            spr = px * 0.0002
            for k in range(3):
                at = t + k * 90_000 + rnd.randint(0, 1000)
                p = px * math.exp(rnd.gauss(0, v * 0.2))
                recs.append((at, i, 0, int(round(p * 1e5))))
                recs.append((at, i, 1, int(round((p + spr) * 1e5))))
            t += M5
    recs.sort()
    return recs


def write_ticks(path: Path, recs):
    with gzip.open(path, "wb") as g:
        for r in recs:
            g.write(TICK.pack(*r))


def custody_terms(min_wire=0, min_asset="USD", rate_wire=3_500_000_000, fee_bps=0):
    rows = []
    for s in SY:
        price, mu, lot, lev, pip = SPEC[s]
        crypto = s in ("BTCUSD", "ETHUSD")
        unit_margin = Decimal(str(round(to_eur(s, price) / lev, 6)))
        contract = {"Symbol": s, "QuoteAsset": ev.QUOTE_ASSET[s], "ObservedAtUtcMs": OBSERVED_NOW,
                    "MinimumUnits": mu, "VolumeStepUnits": mu, "MaximumUnits": str(Decimal(mu) * 100000),
                    "LotUnits": lot, "CommissionType": 1, "PreciseRateWire": rate_wire, "MinimumCommissionType": 1,
                    "PreciseMinimumWire": min_wire, "MinimumCommissionAsset": min_asset, "PnlConversionFeeBps": fee_bps,
                    "SwapCalculationType": 0, "LongSwap": -1.5, "ShortSwap": -0.5, "PipPosition": pip,
                    "SwapPeriodHours": 4 if crypto else 24, "SwapTimeUtcMinute": 1320, "TripleSwapWeekday": 3,
                    "ChargeSwapAtWeekends": crypto, "SkipSwapPeriods": 0, "OriginalBrokerAuthenticated": True}
        margins = [{"Units": mu, "BuyMargin": str(unit_margin * Decimal(mu)), "SellMargin": str(unit_margin * Decimal(mu) * Decimal("1.01"))},
                   {"Units": str(Decimal(mu) * 10), "BuyMargin": str(unit_margin * Decimal(mu) * 10), "SellMargin": str(unit_margin * Decimal(mu) * 10)}]
        rows.append({"Symbol": s, "SourceProjectedAt": OBSERVED_NOW, "SourceAcquiredAt": OBSERVED_NOW,
                     "Terms": {"Contract": contract, "Margin": margins, "ShortAllowed": True, "TradingMode": 0,
                               "AccountSwapFree": False, "AccountType": 0, "MoneyDigits": 2, "PriceDigits": 5,
                               "Digest": "x", "SourceRun": "1"}})
    return rows


def norm_file(path: Path, raw):
    rows, _ = ev.normalize_terms(raw, SY)
    ev.write_json(path, {"schema": "mxm.wave2.terms.normalized.v2", "symbols": rows})
    return rows


def read_csv(path):
    with open(path) as f:
        return list(csv.DictReader(f))


def test_key():
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    k = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    return k.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())


def dotnet_path_env():
    d = shutil.which("dotnet")
    return str(Path(d).resolve().parent) if d else "/workspace/tools/dotnet"


class Wave2HookWitnesses(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="mc18-w2-"))
        cls.recs = gen_records()
        cls.plain = cls.tmp / "plain"
        cls.plain.mkdir()
        write_ticks(cls.plain / "annual-ticks.bin.gz", cls.recs)
        (cls.plain / "FIXTURE.json").write_text(json.dumps({"label": "SYNTHETIC_NOT_BROKER_DATA"}))
        ev.write_json(cls.plain / "shared" / "terms.json", custody_terms())
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        cls.agg = ev.aggregate_ticks([cls.plain / "annual-ticks.bin.gz"], SY, cls.h1, cls.m5)
        cls.dotnet, cls.dll, cls.env = ev.build_native(cls.tmp / "build")
        cls.terms = cls.tmp / "terms.json"
        norm_file(cls.terms, custody_terms())
        cls.end = START + 70 * DAY
        cls.base_rc, cls.base_sum, cls.base_cyc = cls.run_harness(cls.h1, cls.m5, cls.terms, "base")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def run_harness(cls, h1, m5, terms, name, end=None, **cfg):
        out = cls.tmp / ("out-" + name)
        if out.exists():
            shutil.rmtree(out)
        c = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
             "tradeFromMs": START + 30 * DAY, "endMs": end or cls.end, "dataLabel": "SYNTHETIC_TEST",
             "projectCurrentTariffBackward": True}
        c.update(cfg)
        cp = cls.tmp / ("cfg-" + name + ".json")
        cp.write_text(json.dumps(c))
        rc = subprocess.run([cls.dotnet, str(cls.dll), "--h1", str(h1), "--m5", str(m5), "--terms", str(terms),
                             "--config", str(cp), "--out", str(out)], env=cls.env, capture_output=True).returncode
        summ = json.loads((out / "native_summary.json").read_text()) if (out / "native_summary.json").exists() else None
        cyc = read_csv(out / "cycles.csv") if (out / "cycles.csv").exists() else []
        return rc, summ, cyc

    # ---------------------------------------------------------------- fill rules / B3 unit level
    def test_selftest_fill_rules_and_gap_reserve(self):
        p = subprocess.run([self.dotnet, str(self.dll), "--selftest"], env=self.env, capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stdout)
        self.assertIn("SELFTEST_ALL_PASS", p.stdout)

    # ---------------------------------------------------------------- B3
    def test_b3_baseline_admits_trades_with_causal_gap_reserve(self):
        self.assertEqual(self.base_rc, 0)
        self.assertEqual(self.base_sum["status"], "EVALUATED")
        self.assertGreater(self.base_sum["admittedEntries"], 0)
        self.assertGreater(len(self.base_cyc), 0)
        self.assertEqual(self.base_sum["decisions"].get("REJECT_RESERVE_BELOW_MINIMUM", 0), 0)
        for s, g in self.base_sum["gapReserveFinal"].items():
            self.assertGreaterEqual(Decimal(str(g["q99"])), Decimal("0.001"), s)
        self.assertTrue(self.base_sum["gapReserveFinal"]["EURUSD"]["canCrossCloseAtEnd"])
        self.assertTrue(self.base_sum["gapReserveFinal"]["BTCUSD"]["canCrossCloseAtEnd"])  # MAI-19 RISK-2: crypto always flash-gap protected
        # crypto 4h/22:00 swap schedule is outside the Core model -> declared exclusion, never silent
        self.assertEqual(self.base_sum["excludedSymbols"].get("BTCUSD"), "SWAP_MODEL_UNSUPPORTED_BY_CORE")
        self.assertFalse(any(c["symbol"] in ("BTCUSD", "ETHUSD") for c in self.base_cyc))

    def test_b3_zero_admission_fails_closed(self):
        raw = custody_terms()
        for r in raw:
            for m in r["Terms"]["Margin"]:
                m["BuyMargin"] = m["SellMargin"] = str(Decimal(m["Units"]) * Decimal("1000000000"))
        t = self.tmp / "terms-huge-margin.json"
        norm_file(t, raw)
        rc, summ, cyc = self.run_harness(self.h1, self.m5, t, "zero")
        self.assertEqual(rc, 3)
        self.assertEqual(summ["status"], "INVALID_ZERO_ADMISSION")
        self.assertEqual(summ["admittedEntries"], 0)

    def test_b3_non_canonical_capital_refused(self):
        rc, summ, _ = self.run_harness(self.h1, self.m5, self.terms, "cap50", initialCapitalEur=50)
        self.assertEqual(rc, 4)
        self.assertIsNone(summ)
        st = json.loads((self.tmp / "out-cap50" / "native_status.json").read_text())
        self.assertEqual(st["code"], "NON_CANONICAL_INITIAL_CAPITAL_REFUSED")
        out = self.tmp / "py-cap50"
        rc2 = self._evaluate(out, ["--initial-capital", "50"])
        self.assertEqual(rc2, 4)
        self.assertEqual(json.loads((out / "status.json").read_text())["code"], "NON_CANONICAL_PARAMETERS_REFUSED")

    # ---------------------------------------------------------------- causality
    def _filtered(self, src, dst, cut, perturb=False):
        rnd = random.Random(99)
        with open(src) as f, open(dst, "w") as g:
            for i, line in enumerate(f):
                if i == 0:
                    g.write(line)
                    continue
                parts = line.rstrip("\n").split(",")
                if int(parts[1]) < cut:
                    g.write(line)
                elif perturb:
                    k = Decimal(str(1 + rnd.uniform(-0.03, 0.03)))
                    parts[2:10] = [str(Decimal(x) * k) for x in parts[2:10]]
                    g.write(",".join(parts) + "\n")

    def test_causality_truncation_and_future_perturbation(self):
        cut = START + 52 * DAY
        h1t, m5t, h1p, m5p = (self.tmp / n for n in ("h1t.csv", "m5t.csv", "h1p.csv", "m5p.csv"))
        self._filtered(self.h1, h1t, cut)
        self._filtered(self.m5, m5t, cut)
        self._filtered(self.h1, h1p, cut, True)
        self._filtered(self.m5, m5p, cut, True)
        _, _, ct = self.run_harness(h1t, m5t, self.terms, "trunc", end=cut)
        _, _, cp = self.run_harness(h1p, m5p, self.terms, "pert")
        margin = cut - 2 * HOUR
        def entries(cs):
            return sorted((c["id"], c["symbol"], c["horizon"], c["direction"], c["units"], c["entry_ms"], c["entry_exec"])
                          for c in cs if int(c["entry_ms"]) < margin)
        def exits(cs):
            return sorted((c["id"], c["exit_ms"], c["exit_exec"], c["exit_reason"], c["net_eur"])
                          for c in cs if int(c["exit_ms"]) < margin and c["exit_reason"] != "END_OF_WINDOW")
        base = self.base_cyc
        self.assertGreater(len(entries(base)), 20)
        self.assertEqual(entries(base), entries(ct), "truncation changed past entries")
        self.assertEqual(entries(base), entries(cp), "future perturbation changed past entries")
        self.assertEqual(exits(base), exits(ct), "truncation changed past exits")
        self.assertEqual(exits(base), exits(cp), "future perturbation changed past exits")

    # ---------------------------------------------------------------- M6 / M1 end to end
    def _m5_index(self, path):
        idx = {}
        for r in read_csv(path):
            idx[(r["symbol"], int(r["open_ms"]))] = r
        return idx

    def test_m6_entries_and_horizon_exits_fill_at_next_m5_open(self):
        idx = self._m5_index(self.m5)
        h1 = {(r["symbol"], int(r["open_ms"]) + HOUR): r for r in read_csv(self.h1)}
        checked = horizon = 0
        for c in self.base_cyc:
            bar = idx[(c["symbol"], int(c["entry_ms"]))]
            expect = bar["ask_o"] if int(c["direction"]) > 0 else bar["bid_o"]
            self.assertEqual(Decimal(c["entry_exec"]), Decimal(expect), c["id"])
            decision = (int(c["entry_ms"]) // HOUR) * HOUR
            self.assertIn((c["symbol"], decision), h1)  # a closed H1 decision bar exists at/before the fill
            self.assertGreaterEqual(int(c["entry_ms"]), decision)
            if c["exit_reason"] == "HORIZON":
                xb = idx[(c["symbol"], int(c["exit_ms"]))]
                self.assertEqual(Decimal(c["exit_exec"]), Decimal(xb["bid_o"] if int(c["direction"]) > 0 else xb["ask_o"]))
                horizon += 1
            checked += 1
        self.assertGreater(checked, 20)
        self.assertGreater(horizon, 0)

    def test_m1_intrabar_crash_fills_at_adverse_extreme_not_stop(self):
        idx = self._m5_index(self.m5)
        target = None
        for c in self.base_cyc:
            if int(c["direction"]) > 0 and int(c["exit_ms"]) - int(c["entry_ms"]) >= 4 * M5:
                target = c
                break
        self.assertIsNotNone(target)
        crash_open = int(target["entry_ms"]) + 2 * M5
        key = (target["symbol"], crash_open)
        self.assertIn(key, idx)
        crashed_low = (Decimal(idx[key]["bid_l"]) * Decimal("0.6")).normalize()
        m5c = self.tmp / "m5-crash.csv"
        with open(self.m5) as f, open(m5c, "w") as g:
            for line in f:
                p = line.rstrip("\n").split(",")
                if p[0] == target["symbol"] and p[1] == str(crash_open):
                    p[4] = str(crashed_low)
                    line = ",".join(p) + "\n"
                g.write(line)
        _, _, cyc = self.run_harness(self.h1, m5c, self.terms, "crash")
        hit = [c for c in cyc if c["id"] == target["id"]]
        self.assertEqual(len(hit), 1)
        h = hit[0]
        self.assertIn(h["exit_reason"], ("STOP", "STOP_GAP"))
        self.assertEqual(int(h["exit_ms"]), crash_open + M5)
        self.assertEqual(Decimal(h["exit_exec"]), crashed_low)  # worst case, not the stop price

    # ---------------------------------------------------------------- B4
    def test_b4_custody_margin_list_and_terms_level_fields(self):
        rows, note = ev.normalize_terms(custody_terms(min_wire=123, min_asset="USD", fee_bps=7), SY)
        self.assertEqual(note["schema"], "CUSTODY_ANNUAL_CAPTURED")
        r = {x["symbol"]: x for x in rows}["EURUSD"]
        unit = Decimal(str(round(to_eur("EURUSD", 1.08) / 30, 6)))
        self.assertEqual(Decimal(r["marginPerUnitEur"]), unit * Decimal("1.01"))  # max(buy, sell)/units over Margin[]
        self.assertEqual(r["priceDigits"], 5)
        self.assertEqual(r["contract"]["PreciseMinimumWire"], 123)
        self.assertEqual(r["contract"]["PnlConversionFeeBps"], 7)
        self.assertEqual((r["accountSwapFree"], r["accountType"], r["moneyDigits"]), (False, 0, 2))
        bad = custody_terms()
        del bad[3]["Terms"]["Contract"]["PnlConversionFeeBps"]
        with self.assertRaises(SystemExit) as e:
            ev.normalize_terms(bad, SY)
        self.assertIn("TERMS_FIELD_MISSING", str(e.exception.code))
        bad = custody_terms()
        bad[0]["Terms"]["Margin"] = []
        with self.assertRaises(SystemExit):
            ev.normalize_terms(bad, SY)
        with self.assertRaises(SystemExit):
            ev.normalize_terms(custody_terms()[:12], SY)  # missing symbol: never trade a silent subset

    def test_b4_collector_contract_specs_mapping(self):
        specs = FakeBroker.specs_for(SY)
        rows, note = ev.normalize_terms(specs, SY)
        self.assertEqual(note["schema"], "COLLECTOR_CONTRACT_SPECS_V2")
        r = {x["symbol"]: x for x in rows}["XAUUSD"]
        c = r["contract"]
        self.assertEqual(Decimal(c["MinimumUnits"]), Decimal("0.01"))
        self.assertEqual(Decimal(c["LotUnits"]), Decimal("1"))
        self.assertEqual(c["PreciseMinimumWire"], 250_000_000)
        self.assertEqual(c["MinimumCommissionAsset"], "USD")
        self.assertEqual(c["TripleSwapWeekday"], 3)
        self.assertEqual(r["priceDigits"], 2)
        self.assertEqual(Decimal(r["marginPerUnitEur"]), Decimal("2.2") / Decimal("0.01"))
        for field in ("pnlConversionFeeRate", "quoteAsset", "lotSize"):
            bad = json.loads(json.dumps(specs))
            del bad["symbols"][4][field]
            with self.assertRaises(SystemExit):
                ev.normalize_terms(bad, SY)
        bad = json.loads(json.dumps(specs))
        bad["account"]["depositAsset"] = "USD"
        with self.assertRaises(SystemExit):
            ev.normalize_terms(bad, SY)
        bad = json.loads(json.dumps(specs))
        bad["symbols"][4]["quoteAsset"] = "JPY"
        with self.assertRaises(SystemExit):
            ev.normalize_terms(bad, SY)

    def test_b4_core_minimum_commission_is_applied(self):
        t = self.tmp / "terms-min5.json"
        norm_file(t, custody_terms(min_wire=50_000_000, min_asset="EUR", rate_wire=1))
        rc, summ, cyc = self.run_harness(self.h1, self.m5, t, "min5")
        self.assertIn(rc, (0, 3))
        self.assertGreater(len(cyc), 0)
        for c in cyc:
            self.assertEqual(Decimal(c["commission_eur"]), Decimal("1"), c["id"])  # 2 sides x 0.50 EUR floor (Core)

    def test_b4_reconciliation_identity(self):
        s = self.base_sum
        self.assertLess(abs(Decimal(str(s["fxReconversionDeltaEur"]))), Decimal("1e-12"))
        gross = sum(Decimal(c["gross_mid_eur"]) for c in self.base_cyc)
        costs = sum(Decimal(c["spread_cost_eur"]) + Decimal(c["commission_eur"]) - Decimal(c["swap_eur"]) + Decimal(c["slippage_eur"]) for c in self.base_cyc)
        net = sum(Decimal(c["net_eur"]) for c in self.base_cyc)
        self.assertLess(abs(gross - costs - net), Decimal("1e-6"))  # csv round-trip of doubles
        self.assertNotEqual(Decimal(str(s["swapEur"])), Decimal(0))
        self.assertGreater(Decimal(str(s["commissionEur"])), Decimal(0))

    # ---------------------------------------------------------------- B5 / labels / seal
    def _evaluate(self, out, extra, work=None, plain=None):
        args = ["evaluate", "--out", str(out), "--plain-root", str(plain or self.plain)]
        if work is not None:
            args += ["--work", str(work)]
        with mock.patch.dict(os.environ, {"MXM_WAVE2_PLAN": ""}):
            try:
                return ev.main(args + extra)
            except SystemExit as e:
                return e.code if isinstance(e.code, int) else 1

    def test_b5_public_artifact_has_no_plaintext_ledgers_and_seal_roundtrip(self):
        work, out = self.tmp / "work-b5", self.tmp / "evidence-b5"
        work.mkdir()
        rc = self._evaluate(out, ["--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"], work=work)
        self.assertEqual(rc, 0, (out / "status.json").read_text() if (out / "status.json").exists() else "")
        names = sorted(p.name for p in out.iterdir())
        for forbidden in ("cycles.csv", "equity_daily.csv", "terms.normalized.json"):
            self.assertNotIn(forbidden, names)
        rep = json.loads((out / "wave2_custody_evaluation.json").read_text())
        self.assertEqual(rep["dataLabel"], "SYNTHETIC_FIXTURE_NOT_BROKER_DATA")
        self.assertEqual(rep["economicStatus"], "UNDEMONSTRATED")
        self.assertFalse(rep["canonical"]["canonical"])
        self.assertIn("until_utc", rep["canonical"]["overrides"])
        self.assertIn("all_eligible_weeks_ge_21", rep["hard21"])
        self.assertEqual(rep["hard21"]["eligibleWindowBasis"], "trade window intersected with actual data coverage")
        self.assertLess(abs(Decimal(rep["capital"]["fxReconversionDeltaEur"])), Decimal("1e-12"))
        led = work / "private-ledgers"
        self.assertTrue((led / "cycles.csv").exists())
        # seal fails closed without key
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": "", "GITHUB_RUN_ID": ""}):
            self.assertEqual(ev.main(["seal", "--work", str(work)]), 1)
        self.assertTrue((led / "cycles.csv").exists())
        key = test_key()
        plain_sha = ev.sha256_file(led / "cycles.csv")
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": key.decode(), "GITHUB_RUN_ID": "4242424242"}):
            self.assertEqual(ev.main(["seal", "--work", str(work)]), 0)
        self.assertFalse(led.exists())
        man = json.loads((out / "sealed" / "SEALED_MANIFEST.json").read_text())
        from research.custody import unseal_new
        blob = (out / "sealed" / "cycles.csv.sealed").read_bytes()
        import hashlib
        self.assertEqual(hashlib.sha256(unseal_new(blob, key, "4242424242")).hexdigest(), plain_sha)
        self.assertEqual(man["files"]["cycles.csv"]["plainSha256"], plain_sha)

    def test_m2_labels_require_verified_provenance(self):
        work = self.tmp / "work-m2"
        work.mkdir(exist_ok=True)
        plain = self.tmp / "plain-nofixture"
        plain.mkdir(exist_ok=True)
        inputs = {"annual-ticks.bin.gz": "a" * 64}
        self.assertEqual(ev.determine_label("ticks", self.plain, work, inputs, None), "SYNTHETIC_FIXTURE_NOT_BROKER_DATA")
        self.assertEqual(ev.determine_label("ticks", plain, work, inputs, None), "UNVERIFIED_INPUT_NOT_BROKER_EVIDENCE")
        ev.write_json(work / "prepare-provenance.json", {"verified": True, "files": {"annual-ticks.bin.gz": "b" * 64}})
        self.assertEqual(ev.determine_label("ticks", plain, work, inputs, None), "UNVERIFIED_INPUT_NOT_BROKER_EVIDENCE")
        ev.write_json(work / "prepare-provenance.json", {"verified": False, "files": inputs})
        self.assertEqual(ev.determine_label("ticks", plain, work, inputs, None), "UNVERIFIED_INPUT_NOT_BROKER_EVIDENCE")
        ev.write_json(work / "prepare-provenance.json", {"verified": True, "files": inputs})
        self.assertEqual(ev.determine_label("ticks", plain, work, inputs, None), "REAL_CUSTODIED_BID_ASK_TICKS_VERIFIED")
        with self.assertRaises(SystemExit):
            ev.determine_label("ticks", plain, work, inputs, "REAL_FAKE")

    # ---------------------------------------------------------------- M3
    def test_m3_corrupt_and_partial_ticks_abort(self):
        bad = self.tmp / "bad.bin.gz"
        write_ticks(bad, self.recs[:1000] + [(START + 1, 77, 0, 100000)])
        with self.assertRaises(SystemExit) as e:
            ev.aggregate_ticks([bad], SY, self.tmp / "x1.csv", self.tmp / "x2.csv")
        self.assertIn("INVALID_RECORD", str(e.exception.code))
        part = self.tmp / "part.bin.gz"
        with gzip.open(part, "wb") as g:
            for r in self.recs[:1000]:
                g.write(TICK.pack(*r))
            g.write(b"\x01" * 7)
        with self.assertRaises(SystemExit) as e:
            ev.aggregate_ticks([part], SY, self.tmp / "x1.csv", self.tmp / "x2.csv")
        self.assertIn("TRAILING", str(e.exception.code))

    def test_m3_incomplete_symbol_coverage_aborts(self):
        cov = ev.coverage_check(self.h1, self.m5, SY, START, START + 70 * DAY)
        self.assertTrue(cov["complete"], cov["problems"])
        plain = self.tmp / "plain-12"
        plain.mkdir(exist_ok=True)
        write_ticks(plain / "annual-ticks.bin.gz", [r for r in self.recs if r[1] != SY.index("XAUUSD")])
        (plain / "FIXTURE.json").write_text("{}")
        ev.write_json(plain / "shared" / "terms.json", custody_terms())
        out = self.tmp / "evidence-12"
        rc = self._evaluate(out, ["--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"], plain=plain)
        self.assertEqual(rc, 5)
        st = json.loads((out / "status.json").read_text())
        self.assertEqual(st["code"], "INCOMPLETE_COVERAGE")
        self.assertIn("XAUUSD:NO_H1", st["problems"])

    # ---------------------------------------------------------------- B2
    def test_b2_offline_env_i_build_and_evaluate_in_netns(self):
        if shutil.which("unshare") is None or subprocess.run(["unshare", "-rn", "true"]).returncode != 0:
            self.skipTest("user+net namespaces unavailable")
        work, out = self.tmp / "work-b2", self.tmp / "evidence-b2"
        work.mkdir()
        shutil.copytree(self.plain, work / "plain")
        path = dotnet_path_env() + ":/usr/local/bin:/usr/bin:/bin"
        code = ("import socket,sys;s=socket.socket();s.settimeout(2);"
                "sys.exit(0 if s.connect_ex(('1.1.1.1',443))!=0 else 9)")
        net = subprocess.run(["unshare", "-rn", "env", "-i", "PATH=" + path, sys.executable, "-c", code])
        self.assertEqual(net.returncode, 0, "network reachable inside netns")
        p = subprocess.run(["unshare", "-rn", "env", "-i", "PATH=" + path, "TMPDIR=" + str(self.tmp), "MXM_WAVE2_PLAN=",
                            sys.executable, "-m", "research.mxm_wave2_custody_eval", "evaluate",
                            "--work", str(work), "--out", str(out), "--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"],
                           cwd=str(ROOT), capture_output=True, text=True)
        self.assertEqual(p.returncode, 0, p.stderr[-2000:])
        self.assertTrue((out / "wave2_custody_evaluation.json").exists())
        self.assertFalse((out / "cycles.csv").exists())

    # ---------------------------------------------------------------- B1
    def test_b1_token_only_as_ephemeral_header(self):
        seen = []

        class H(http.server.BaseHTTPRequestHandler):
            def do_GET(self):
                seen.append({k.lower(): v for k, v in self.headers.items()})
                self.send_response(404)
                self.end_headers()

            def log_message(self, *a):
                pass

        srv = http.server.HTTPServer(("127.0.0.1", 0), H)
        threading.Thread(target=srv.serve_forever, daemon=True).start()
        repo = self.tmp / "b1repo"
        subprocess.run(["git", "init", "-q", str(repo)], check=True)
        subprocess.run(["git", "-C", str(repo), "remote", "add", "origin", "http://127.0.0.1:%d/o/r.git" % srv.server_port], check=True)
        argvs = []
        real_run = subprocess.run

        def spy(cmd, *a, **k):
            argvs.append(list(cmd))
            return real_run(cmd, *a, **k)

        err = io.StringIO()
        with mock.patch.dict(os.environ, {"GH_TOKEN": TEST_TOKEN}), mock.patch.object(ev.subprocess, "run", spy), redirect_stderr(err):
            with self.assertRaises(SystemExit) as e:
                ev.resolve_ref(repo, "evidence/annual-monetary-causes-48980810911")
        srv.shutdown()
        srv.server_close()
        self.assertEqual(e.exception.code, "MXM_WAVE2_CUSTODY_FETCH_FAILED:evidence/annual-monetary-causes-48980810911")
        expected = "basic " + base64.b64encode(("x-access-token:" + TEST_TOKEN).encode()).decode()
        self.assertTrue(any(h.get("authorization") == expected for h in seen), seen)
        basic = base64.b64encode(("x-access-token:" + TEST_TOKEN).encode()).decode()
        for a in argvs:
            self.assertFalse(any(TEST_TOKEN in x or basic in x for x in a), a)
        self.assertNotIn(TEST_TOKEN, err.getvalue())
        self.assertNotIn(basic, err.getvalue())
        self.assertNotIn(TEST_TOKEN, (repo / ".git" / "config").read_text())
        self.assertNotIn(TEST_TOKEN, str(e.exception))

    # ---------------------------------------------------------------- B6 / M3 collector
    def _collector(self, out, fake, plan, extra=()):
        key = test_key()
        rec = self.tmp / ("recipient-" + out.name)
        from research.custody_new import emit_public
        emit_public(key, rec, "987654321")
        env = {"MXM_WAVE2_PLAN": json.dumps(plan), "GITHUB_RUN_ID": "987654321", "GITHUB_ACTIONS": "true"}
        with mock.patch.dict(os.environ, env), mock.patch.object(col, "ReadOnlyBroker", fake), redirect_stderr(io.StringIO()):
            rc = col.main(["--recipient", str(rec), "--out", str(out), *extra])
        return rc, key

    def test_b6_collector_wipes_plaintext_on_failure_and_redacts(self):
        plan = {"mode": "h1_m5_bid_ask", "symbols": ["EURUSD", "XAUUSD"], "startMs": START, "endMs": START + 3 * DAY, "readOnly": True}
        out = self.tmp / "coll-fail"

        class Failing(FakeBroker):
            def tick_window(self, sid, side, lo, hi, budget):
                if sid == SY.index("XAUUSD") + 1:
                    raise RuntimeError("SECRET_DETAIL_FROM_BROKER")
                return super().tick_window(sid, side, lo, hi, budget)

        Failing.RECS = self.recs
        rc, _ = self._collector(out, Failing, plan)
        self.assertEqual(rc, 1)
        self.assertFalse((out / "plain").exists())
        self.assertFalse((out / "sealed").exists())
        st = json.loads((out / "collection-failed.json").read_text())
        self.assertTrue(st["plaintextWiped"])
        self.assertNotIn("SECRET_DETAIL", json.dumps(st))
        self.assertIn("DETAIL_WITHHELD", st["code"])

    def test_m3_collector_budget_exhaustion_fails_closed(self):
        plan = {"mode": "h1_m5_bid_ask", "symbols": ["EURUSD"], "startMs": START, "endMs": START + 3 * DAY, "readOnly": True}
        out = self.tmp / "coll-budget"
        FakeBroker.RECS = self.recs
        rc, _ = self._collector(out, FakeBroker, plan, ["--max-tick-pages", "2"])
        self.assertEqual(rc, 1)
        self.assertFalse((out / "plain").exists())
        self.assertIn("INCOMPLETE_LEAVES", json.loads((out / "collection-failed.json").read_text())["code"])

    def test_b6_keep_plain_refused_in_ci(self):
        plan = {"mode": "contract_specs", "symbols": ["EURUSD"], "startMs": START, "endMs": START + DAY, "readOnly": True}
        with self.assertRaises(SystemExit):
            self._collector(self.tmp / "coll-keep", FakeBroker, plan, ["--keep-plain"])

    # ---------------------------------------------------------------- M5 OOS + collector schema e2e
    def test_m5_oos_download_unseal_and_d1_evaluate(self):
        FakeBroker.RECS = self.recs
        plan = {"mode": "h1_m5_bid_ask", "symbols": SY, "startMs": START, "endMs": START + 70 * DAY, "readOnly": True}
        coll = self.tmp / "coll-ok"
        rc, key = self._collector(coll, FakeBroker, plan)
        self.assertEqual(rc, 0)
        self.assertFalse((coll / "plain").exists())
        buf = io.BytesIO()
        with zipfile.ZipFile(buf, "w") as z:
            for p in sorted(coll.rglob("*")):
                if p.is_file():
                    z.write(p, p.relative_to(coll).as_posix())
        blob = buf.getvalue()
        storage_headers = []

        class Api(http.server.BaseHTTPRequestHandler):
            def _json(self, obj):
                b = json.dumps(obj).encode()
                self.send_response(200)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(b)))
                self.end_headers()
                self.wfile.write(b)

            def do_GET(self):
                port = self.server.server_port
                if self.path.startswith("/storage/"):
                    storage_headers.append({k.lower(): v for k, v in self.headers.items()})
                    self.send_response(200)
                    self.send_header("Content-Length", str(len(blob)))
                    self.end_headers()
                    self.wfile.write(blob)
                    return
                if self.headers.get("Authorization") != "Bearer " + TEST_TOKEN:
                    self.send_response(401)
                    self.end_headers()
                    return
                if self.path == "/repos/o/r/actions/runs/987654321":
                    self._json({"path": ev.COLLECTION_WORKFLOW, "status": "completed", "conclusion": "success",
                                "repository": {"full_name": "o/r"}, "head_sha": "f" * 40})
                elif self.path.startswith("/repos/o/r/actions/runs/987654321/artifacts"):
                    self._json({"artifacts": [{"name": ev.COLLECTION_ARTIFACT, "expired": False,
                                               "archive_download_url": "http://127.0.0.1:%d/repos/o/r/actions/artifacts/1/zip" % port}]})
                elif self.path == "/repos/o/r/actions/artifacts/1/zip":
                    self.send_response(302)
                    self.send_header("Location", "http://127.0.0.1:%d/storage/blob?sig=x" % port)
                    self.end_headers()
                else:
                    self.send_response(404)
                    self.end_headers()

            def log_message(self, *a):
                pass

        srv = http.server.HTTPServer(("127.0.0.1", 0), Api)
        threading.Thread(target=srv.serve_forever, daemon=True).start()
        work = self.tmp / "work-oos"
        env = {"MXM_WAVE2_PLAN": json.dumps({"engine": "clean_slate_mhtsr", "window": "oos_2025_2026_present",
                                             "source": {"kind": "NEW_D1_D4_COLLECTION", "collectionRunId": 987654321}}),
               "MXM_WAVE2_GH_API": "http://127.0.0.1:%d" % srv.server_port, "GITHUB_REPOSITORY": "o/r",
               "GH_TOKEN": TEST_TOKEN, "R3_CUSTODY_PRIVATE_KEY_PEM": key.decode()}
        with mock.patch.dict(os.environ, env):
            with self.assertRaises(SystemExit) as e:  # N2: 2024 in-sample collection is not OOS
                ev.main(["prepare", "--work", str(work)])
        self.assertEqual(e.exception.code, "MXM_WAVE2_OOS_COLLECTION_STARTS_BEFORE_OOS_WINDOW")
        srv.shutdown()
        srv.server_close()
        self.assertTrue(storage_headers)
        self.assertTrue(all("authorization" not in h for h in storage_headers), "token forwarded to storage")
        self.assertFalse((work / "plain").exists() and any((work / "plain").iterdir()))

    # ================================================================ MC-18 R3 (MAI-17) N1-N8
    def _prepare_collection_dir(self, name, start, end, symbols=SY, drop=()):
        """Run the collector (fake broker) and stage its sealed artifact as prepare would."""
        from research.custody import unseal_new
        FakeBroker.RECS = [r for r in gen_records(days=int((end - start) // DAY), symbols=symbols, start=start)]
        plan = {"mode": "h1_m5_bid_ask", "symbols": list(symbols), "startMs": start, "endMs": end, "readOnly": True}
        coll = self.tmp / ("coll-" + name)
        rc, key = self._collector(coll, FakeBroker, plan)
        self.assertEqual(rc, 0)
        for rel in drop:
            (coll / rel).unlink()
        work = self.tmp / ("work-" + name)
        work.mkdir()
        return coll, work, key, unseal_new

    @staticmethod
    def _oos_plan(end_utc):
        return {"engine": "clean_slate_mhtsr", "window": "oos_2025_2026_present",
                "source": {"kind": "NEW_D1_D4_COLLECTION", "collectionRunId": 987654321,
                           "startUtc": "2025-10-01", "endUtc": end_utc}}

    def test_n1_economic_status_always_undemonstrated(self):
        work, out = self.tmp / "work-n1", self.tmp / "evidence-n1"
        work.mkdir(exist_ok=True)
        rc = self._evaluate(out, ["--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"], work=work)
        self.assertIn(rc, (0, 3))
        rep = json.loads((out / "wave2_custody_evaluation.json").read_text())
        self.assertEqual(rep["economicStatus"], "UNDEMONSTRATED")
        self.assertIsInstance(rep["unauditedConditionalWindowChecksPassed"], bool)
        self.assertIn("does NOT demonstrate", rep["unauditedConditionalWindowChecksDisclosure"])
        self.assertEqual(json.loads((out / "status.json").read_text())["economicStatus"], "UNDEMONSTRATED")
        self.assertNotIn("DEMONSTRATED_ON_THIS_WINDOW", (out / "wave2_custody_evaluation.json").read_text())
        self.assertNotIn("DEMONSTRATED_ON_THIS_WINDOW", (out / "wave2_custody_evaluation.md").read_text())
        self.assertTrue(rep["knownLimits"])
        self.assertEqual(rep["disclosuresDocument"], "research/WAVE2_HOOKS_DISCLOSURES.md")
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        self.assertNotIn('"DEMONSTRATED_ON_THIS_WINDOW"', src)

    def test_n1_forced_pass_of_window_checks_still_undemonstrated(self):
        # force every window-level condition true: status must still be UNDEMONSTRATED
        summ = {"status": "EVALUATED", "grossMidEur": 10, "netEur": 10, "spreadCostEur": 0, "commissionEur": 0,
                "swapEur": 0, "slippageEur": 0, "initialCapitalEur": 300, "finalBalanceEur": 310,
                "maxContinuousDrawdownFraction": 0.01, "maxContinuousDrawdownAbsEur": 1,
                "maxContinuousDrawdownAtUtc": None, "maxContinuousDrawdownPeakEur": 300, "minAdverseEquityEur": 299,
                "maxCloseEquityEur": 310, "fxReconversionDeltaEur": 0, "drawdownBreachEventsAtOrAbove30Pct": 0,
                "closedCycles": 0, "admittedEntries": 1, "signalsEmitted": 0, "signalsPositiveScore": 0,
                "signalsMature": 0, "decisions": {}, "floorGuardEvents": 0, "floorGuardClosed": 0,
                "monthEndEquityEur": {}, "stopFillBeyondStopEur": 0}
        cov = {"complete": True, "problems": [], "perSymbol": {"EURUSD": {"firstUtc": "2024-10-31T00:00:00Z",
                                                                        "lastUtc": "2024-12-10T00:00:00Z"}}}
        cyc = []
        t = START + 30 * DAY
        while t < START + 70 * DAY:
            for k in range(25):
                cyc.append({"net_eur": "0.4", "gross_mid_eur": "0.5", "spread_cost_eur": "0.05", "commission_eur": "0.05",
                            "swap_eur": "0", "slippage_eur": "0", "exit_ms": str(t + k * 60_000),
                            "exit_utc": ev.iso(t + k * 60_000), "symbol": "EURUSD", "horizon": "4", "exit_reason": "HORIZON"})
            t += DAY
        rep, md = ev.compute_report(summ, cyc, "REAL_CUSTODIED_BID_ASK_TICKS_VERIFIED", {}, {}, {},
                                    START + 30 * DAY, START + 70 * DAY, cov, {"canonical": True, "overrides": {}})
        self.assertTrue(rep["hard21"]["all_eligible_weeks_ge_21"])
        self.assertTrue(rep["unauditedConditionalWindowChecksPassed"])
        self.assertEqual(rep["economicStatus"], "UNDEMONSTRATED")

    def test_n2_oos_contract_window_and_symbols(self):
        oos0, oos1 = 1_759_276_800_000, 1_797_465_600_000
        plan = self._oos_plan("2026-12-17")
        ok = {"startMs": oos0, "endMs": oos1, "symbols": list(SY)}
        self.assertEqual(ev.check_oos_contract(plan, ok, SY, SY, SY)["plannedSymbols"], sorted(SY))
        with self.assertRaises(SystemExit) as e:
            ev.check_oos_contract(plan, {"startMs": START, "endMs": START + 75 * DAY, "symbols": list(SY)})
        self.assertEqual(e.exception.code, "MXM_WAVE2_OOS_COLLECTION_STARTS_BEFORE_OOS_WINDOW")
        with self.assertRaises(SystemExit) as e:
            ev.check_oos_contract(plan, {"startMs": oos0, "endMs": oos0 + 75 * DAY, "symbols": list(SY)})
        self.assertEqual(e.exception.code, "MXM_WAVE2_OOS_COLLECTION_END_DOES_NOT_MATCH_PLAN")
        no_xau = [s for s in SY if s != "XAUUSD"]
        for bars_h1, bars_m5, cov in ((no_xau, SY, SY), (SY, no_xau, SY), (SY, SY, no_xau)):
            with self.assertRaises(SystemExit) as e:
                ev.check_oos_contract(plan, ok, bars_h1, bars_m5, cov)
            self.assertIn("MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH", e.exception.code)
        with self.assertRaises(SystemExit) as e:  # XAUUSD missing from plan AND files
            ev.check_oos_contract(plan, dict(ok, symbols=no_xau), no_xau, no_xau, no_xau)
        self.assertEqual(e.exception.code, "MXM_WAVE2_OOS_PLANNED_ROSTER_INCOMPLETE")
        with self.assertRaises(SystemExit):
            ev.check_oos_contract({"engine": "clean_slate_mhtsr", "window": "annual_2024_2025", "source": {}}, ok)

    def test_n2_stage_collection_rejects_in_sample_and_missing_symbol(self):
        # in-sample 2024-10..2024-12 collection presented as OOS
        coll, work, key, unseal = self._prepare_collection_dir("n2-insample", START, START + 70 * DAY)
        with self.assertRaises(SystemExit) as e:
            ev.stage_collection(coll, work, "987654321", unseal, key, None, self._oos_plan("2024-12-10"))
        self.assertEqual(e.exception.code, "MXM_WAVE2_OOS_COLLECTION_STARTS_BEFORE_OOS_WINDOW")
        # valid OOS dates: 2025-10-01 .. 2025-12-10 (plan end set by the test plan)
        oos0 = 1_759_276_800_000
        end = oos0 + 70 * DAY
        end_utc = ev.iso(end)
        coll, work, key, unseal = self._prepare_collection_dir("n2-ok", oos0, end)
        prov = ev.stage_collection(coll, work, "987654321", unseal, key, None, self._oos_plan(end_utc))
        self.assertTrue(prov["verified"])
        out = self.tmp / "evidence-n2-ok"
        with mock.patch.dict(os.environ, {"MXM_WAVE2_PLAN": json.dumps(self._oos_plan(end_utc))}):
            try:
                rc = ev.main(["evaluate", "--work", str(work), "--out", str(out)])
            except SystemExit as ex:
                rc = ex.code
        self.assertIn(rc, (0, 3), (out / "status.json").read_text())
        rep = json.loads((out / "wave2_custody_evaluation.json").read_text())
        self.assertEqual(rep["economicStatus"], "UNDEMONSTRATED")
        self.assertEqual(rep["aggregation"]["oosContract"]["plannedSymbols"], sorted(SY))
        # XAUUSD bars + coverage deleted from an otherwise valid OOS collection
        coll, work, key, unseal = self._prepare_collection_dir(
            "n2-noxau", oos0, end, drop=("sealed/bars__XAUUSD-H1.csv.sealed",))
        # removal breaks SHA256SUMS first; rebuild the artifact listing without touching sealed content
        lines = [l for l in (coll / "SHA256SUMS").read_text().splitlines() if "XAUUSD-H1" not in l]
        (coll / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        man = json.loads((coll / "manifest.json").read_text())
        man["files"].pop("bars/XAUUSD-H1.csv", None)
        (coll / "manifest.json").write_text(json.dumps(man))
        sums = []
        for q in sorted(coll.rglob("*")):
            if q.is_file() and q.name != "SHA256SUMS":
                sums.append("%s  %s" % (ev.sha256_file(q), q.relative_to(coll).as_posix()))
        (coll / "SHA256SUMS").write_text("\n".join(sums) + "\n")
        with self.assertRaises(SystemExit) as e:
            ev.stage_collection(coll, work, "987654321", unseal, key, None, self._oos_plan(end_utc))
        self.assertEqual(e.exception.code, "MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH_H1_BARS")

    def test_n3_sigterm_leaves_no_plaintext_in_out_and_wipes_temp(self):
        rt = self.tmp / "runner-temp-n3"
        rt.mkdir(exist_ok=True)
        rec = self.tmp / "recipient-n3"
        from research.custody_new import emit_public
        emit_public(test_key(), rec, "987654321")
        driver = self.tmp / "n3_driver.py"
        driver.write_text(
            "import sys, time, json, pickle\n"
            "sys.path.insert(0, %r)\n" % str(ROOT) +
            "import research.mxm_wave2_readonly_collect as rc\n"
            "from research import test_mxm_wave2_hooks as T\n"
            "class Slow(T.FakeBroker):\n"
            "    def tick_window(self, sid, side, lo, hi, budget):\n"
            "        if sid == T.SY.index('XAUUSD') + 1:\n"
            "            print('READY', flush=True); time.sleep(120)\n"
            "        return super().tick_window(sid, side, lo, hi, budget)\n"
            "Slow.RECS = pickle.load(open(sys.argv[3], 'rb'))\n"
            "rc.ReadOnlyBroker = Slow\n"
            "sys.exit(rc.main(['--recipient', sys.argv[1], '--out', sys.argv[2]]))\n")
        for sig in (signal.SIGTERM, signal.SIGINT):
            out = self.tmp / ("coll-n3-%d" % sig)
            plan = {"mode": "h1_m5_bid_ask", "symbols": ["EURUSD", "XAUUSD"], "startMs": START,
                    "endMs": START + 3 * DAY, "readOnly": True}
            env = dict(os.environ, RUNNER_TEMP=str(rt), GITHUB_ACTIONS="true", GITHUB_RUN_ID="987654321",
                       MXM_WAVE2_PLAN=json.dumps(plan))
            env.pop("R3_CUSTODY_PRIVATE_KEY_PEM", None)
            import pickle
            pk = self.tmp / "n3_recs.pkl"
            pk.write_bytes(pickle.dumps(gen_records(days=3, symbols=["EURUSD", "XAUUSD"])))
            proc = subprocess.Popen([sys.executable, str(driver), str(rec), str(out), str(pk)], env=env, cwd=str(ROOT),
                                    stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True)
            ready = proc.stdout.readline().strip()
            while ready and ready != "READY":
                ready = proc.stdout.readline().strip()
            if ready != "READY":
                proc.wait(timeout=30)
                self.fail("driver not ready: %r rc=%s" % (ready, proc.returncode))
            temps = [d for d in rt.iterdir() if d.name.startswith("mxm-wave2-plain-")]
            self.assertEqual(len(temps), 1)
            self.assertTrue(any(temps[0].rglob("*")))
            self.assertEqual(oct(temps[0].stat().st_mode & 0o777), "0o700")
            self.assertFalse((out / "plain").exists())
            proc.send_signal(sig)
            rc_ = proc.wait(timeout=30)
            proc.stdout.close()
            self.assertNotEqual(rc_, 0)
            self.assertEqual([p for p in out.rglob("*") if p.is_file()], [])
            self.assertEqual([d for d in rt.iterdir() if d.name.startswith("mxm-wave2-plain-")], [])
        # success path: plaintext temp outside --out, wiped, nothing plain uploaded
        out = self.tmp / "coll-n3-ok"
        FakeBroker.RECS = self.recs
        with mock.patch.dict(os.environ, {"RUNNER_TEMP": str(rt)}):
            rc_, _ = self._collector(out, FakeBroker, {"mode": "h1_m5_bid_ask", "symbols": ["EURUSD"],
                                                        "startMs": START, "endMs": START + 3 * DAY, "readOnly": True})
        self.assertEqual(rc_, 0)
        self.assertEqual([d for d in rt.iterdir() if d.name.startswith("mxm-wave2-plain-")], [])
        self.assertFalse((out / "plain").exists())
        self.assertTrue((out / "sealed").is_dir())

    def test_n4_floorguard_on_closed_market_defers_to_reopen_and_realizes_gap(self):
        # Synthetic session closure: AAPL.US M5/H1 bars removed for [entry+1h, entry+3h) of a baseline
        # AAPL cycle; the other symbols crash 20% from entry+1.5h, so FloorGuard fires while AAPL is closed.
        target = None
        ncand = 0
        for c in self.base_cyc:
            if c["symbol"] != "AAPL.US":
                continue
            e, x = int(c["entry_ms"]), int(c["exit_ms"])
            if x - e < 3 * HOUR or ((e // DAY) + 3) % 7 in (4, 5):
                continue
            ncand += 1
            if ncand > 12:
                break
            g0, g1 = e + HOUR, e + 3 * HOUR
            for nm, src in (("m5", self.m5), ("h1", self.h1)):
                with open(src) as fi, open(self.tmp / ("n4-%s.csv" % nm), "w") as fo:
                    for line in fi:
                        q = line.rstrip("\n").split(",")
                        if q[0] == "AAPL.US" and q[1] != "open_ms" and g0 <= int(q[1]) < g1:
                            continue
                        if q[0] not in ("symbol", "AAPL.US") and q[1] != "open_ms" and g0 + 30 * 60_000 <= int(q[1]) < g1:
                            q[2:10] = [str(Decimal(v) * Decimal("0.8")) for v in q[2:10]]
                            line = ",".join(q) + "\n"
                        fo.write(line)
            rc, summ, cyc = self.run_harness(self.tmp / "n4-h1.csv", self.tmp / "n4-m5.csv", self.terms, "n4")
            same = [z for z in cyc if z["symbol"] == "AAPL.US" and int(z["entry_ms"]) == e]
            if same and same[0]["exit_reason"] == "FLOOR_GUARD_DEFERRED_REOPEN":
                target = (c, same[0], g0, g1, cyc, summ)
                break
        self.assertIsNotNone(target, "no deferred FloorGuard scenario reached")
        c, z, g0, g1, cyc, summ = target
        self.assertGreaterEqual(summ["floorGuardDeferredClosedMarket"], 1)
        idx = self._m5_index(self.tmp / "n4-m5.csv")
        t = int(z["exit_ms"])
        reopen = idx.get(("AAPL.US", t - M5))
        self.assertIsNotNone(reopen, "deferred exit must be at the close of a real AAPL bar")
        self.assertGreaterEqual(t - M5, g1)  # the reopening bar, never a bar inside the closure
        # no AAPL bar exists between the closure start and the reopening bar
        self.assertFalse(any(s == "AAPL.US" and g0 <= o < t - M5 for (s, o) in idx))
        d = int(z["direction"])
        exp = min(Decimal(reopen["bid_o"]), Decimal(reopen["bid_l"])) if d > 0 else max(Decimal(reopen["ask_o"]), Decimal(reopen["ask_h"]))
        self.assertEqual(Decimal(z["exit_exec"]), exp)
        stale = [o for (s, o) in idx if s == "AAPL.US" and o < g0]
        last = idx[("AAPL.US", max(stale))]
        stale_px = Decimal(last["bid_l"]) if d > 0 else Decimal(last["ask_h"])
        self.assertNotEqual(Decimal(z["exit_exec"]), stale_px, "filled on the stale pre-closure bar")
        # every FloorGuard exit is on a bar of its own symbol that closed at exit_ms
        for y in cyc:
            if y["exit_reason"].startswith("FLOOR_GUARD"):
                self.assertIn((y["symbol"], int(y["exit_ms"]) - M5), idx, y["id"])

    def test_n6_native_out_cleaned_before_each_run(self):
        scratch = self.tmp / "scratch-n6"
        (scratch / "native-out").mkdir(parents=True, exist_ok=True)
        (scratch / "native-out" / "native_summary.json").write_text('{"status": "STALE"}')
        (scratch / "native-out" / "cycles.csv").write_text("stale\n")
        out = self.tmp / "evidence-n6"
        rc = self._evaluate(out, ["--until-utc", "2024-12-10T00:00:00Z", "--non-canonical", "--scratch", str(scratch)])
        self.assertEqual(rc, 0)
        self.assertNotEqual(json.loads((scratch / "native-out" / "native_summary.json").read_text())["status"], "STALE")

    def test_n7_legacy_min_commission_declared(self):
        specs = FakeBroker.specs_for(SY)
        row = specs["symbols"][4]
        row["preciseMinCommission"] = None
        row["minCommissionType"] = None
        row["minCommission"] = 500
        rows, _ = ev.normalize_terms(specs, SY)
        r = {x["symbol"]: x for x in rows}[row["symbol"]]
        self.assertTrue(r["legacyMinCommissionIgnored"])
        self.assertIn("LEGACY_MIN_COMMISSION", r["minCommissionWarning"])
        self.assertEqual(r["contract"]["PreciseMinimumWire"], 0)

    def test_n8_sha256sums_includes_sealed_after_seal(self):
        work, out = self.tmp / "work-n8", self.tmp / "evidence-n8"
        work.mkdir(exist_ok=True)
        self.assertEqual(self._evaluate(out, ["--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"], work=work), 0)
        key = test_key()
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": key.decode(), "GITHUB_RUN_ID": "4242424242"}):
            self.assertEqual(ev.main(["seal", "--work", str(work)]), 0)
        listed = {l.split(None, 1)[1].strip() for l in (out / "SHA256SUMS").read_text().splitlines()}
        for n in ("sealed/cycles.csv.sealed", "sealed/equity_daily.csv.sealed", "sealed/terms.normalized.json.sealed",
                  "sealed/SEALED_MANIFEST.json"):
            self.assertIn("./" + n, listed)
        chk = subprocess.run(["sha256sum", "-c", "SHA256SUMS"], cwd=str(out), capture_output=True)
        self.assertEqual(chk.returncode, 0, chk.stdout)


    # ---------------------------------------------------------------- research.guard compliance
    def test_collector_requests_are_guard_allowlisted(self):
        import re
        from research import guard
        src = (ROOT / "research" / "mxm_wave2_readonly_collect.py").read_text()
        used = set(re.findall(r"ProtoOA[A-Za-z]+Req\b", src))
        self.assertTrue(used)
        self.assertEqual(used - guard.ALLOWED, set())
        self.assertNotRegex(src, r"ProtoOA(New|Amend|Cancel|Close)[A-Za-z]*Req")
        self.assertIn("self.guard(q)", src)
        self.assertNotIn("LocalStorage", src + (ROOT / "research" / "wave2eval" / "Program.cs").read_text())

    # ---------------------------------------------------------------- MAI-19 retrospective audit witnesses (W4a, W4b, W4c, require_mature)
    def test_mai19_w4a_oos_contract_rejects_silent_start_truncation(self):
        """DEFECT-2 BLOCKER (Witness W4a): plan 2025-10-01..2026-12-18 vs collection 2026-12-01..2026-12-18 must fail closed."""
        plan = {
            "engine": "clean_slate_mhtsr",
            "window": "oos_2025_2026_present",
            "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2026-12-18"},
        }
        truncated = {
            "startMs": ev.parse_utc("2026-12-01T00:00:00Z"),
            "endMs": ev.parse_utc("2026-12-18T00:00:00Z"),
            "symbols": list(SY),
        }
        with self.assertRaises(SystemExit) as cm:
            ev.check_oos_contract(plan, truncated, SY, SY, SY)
        self.assertEqual(str(cm.exception), "MXM_WAVE2_OOS_COLLECTION_START_DOES_NOT_MATCH_PLAN")

    def test_mai19_w4b_compute_report_includes_all_zero_cycle_months(self):
        """DEFECT-6 MINOR (Witness W4b): 6-month window Jan-Jun 2025 with 4 inactive months Feb-May reports all 6 months."""
        w_start = ev.parse_utc("2025-01-01T00:00:00Z")
        w_end = ev.parse_utc("2025-07-01T00:00:00Z")
        cycles = [
            {"id": "C1", "symbol": "EURUSD", "horizon": "4", "direction": "1", "units": "1000",
             "entry_utc": "2025-01-10T00:00:00Z", "exit_utc": "2025-01-10T04:00:00Z",
             "entry_exec": "1.08", "exit_exec": "1.09", "entry_mid": "1.08", "exit_mid": "1.09",
             "exit_reason": "HORIZON", "gross_mid_eur": "10", "spread_cost_eur": "1",
             "commission_eur": "0.5", "swap_eur": "0", "slippage_eur": "0.5", "net_eur": "8",
             "score_lb": "0.1", "entry_ms": str(ev.parse_utc("2025-01-10T00:00:00Z")),
             "exit_ms": str(ev.parse_utc("2025-01-10T04:00:00Z"))},
            {"id": "C2", "symbol": "EURUSD", "horizon": "4", "direction": "1", "units": "1000",
             "entry_utc": "2025-06-10T00:00:00Z", "exit_utc": "2025-06-10T04:00:00Z",
             "entry_exec": "1.08", "exit_exec": "1.09", "entry_mid": "1.08", "exit_mid": "1.09",
             "exit_reason": "HORIZON", "gross_mid_eur": "10", "spread_cost_eur": "1",
             "commission_eur": "0.5", "swap_eur": "0", "slippage_eur": "0.5", "net_eur": "8",
             "score_lb": "0.1", "entry_ms": str(ev.parse_utc("2025-06-10T00:00:00Z")),
             "exit_ms": str(ev.parse_utc("2025-06-10T04:00:00Z"))},
        ]
        summ = {
            "status": "EVALUATED", "initialCapitalEur": Decimal("300"), "finalBalanceEur": Decimal("316"),
            "grossMidEur": Decimal("20"), "spreadCostEur": Decimal("2"), "commissionEur": Decimal("1"),
            "swapEur": Decimal("0"), "slippageEur": Decimal("1"), "netEur": Decimal("16"),
            "closedCycles": 2, "admittedEntries": 2, "fxReconversionDeltaEur": Decimal("0"),
            "maxContinuousDrawdownFraction": Decimal("0.01"), "maxContinuousDrawdownAbsEur": Decimal("3"),
            "maxContinuousDrawdownPeakEur": Decimal("300"), "maxContinuousDrawdownEquityEur": Decimal("297"),
            "maxContinuousDrawdownAtUtc": "2025-01-10T02:00:00Z", "drawdownBreachEventsAtOrAbove30Pct": 0,
            "minAdverseEquityEur": Decimal("297"), "maxCloseEquityEur": Decimal("316"), "monthEndEquityEur": {},
            "floorGuardEvents": 0, "floorGuardClosed": 0, "floorGuardDeferred": 0,
            "floorGuardDeferredClosed": 0, "floorGuardPendingAtEnd": 0,
            "stopFillBeyondStopEur": Decimal("0"), "signalsEmitted": 10, "signalsPositiveScore": 2,
            "signalsMature": 2, "decisions": {"ADMIT": 2}, "excludedSymbols": {}, "gapStates": {},
        }
        cov = {"complete": True, "perSymbol": {"EURUSD": {"firstUtc": "2025-01-01T00:00:00Z", "lastUtc": "2025-07-01T00:00:00Z"}}}
        rep, _ = ev.compute_report(summ, cycles, "SYN", {}, {}, {}, w_start, w_end, cov, {"canonical": True, "overrides": {}})
        expected_months = ["2025-01", "2025-02", "2025-03", "2025-04", "2025-05", "2025-06"]
        self.assertEqual(sorted(rep["monthly"].keys()), expected_months)
        self.assertEqual(rep["consistency"]["months"], 6)
        for inactive in ("2025-02", "2025-03", "2025-04", "2025-05"):
            self.assertEqual(rep["monthly"][inactive]["cycles"], 0)
            self.assertEqual(rep["monthly"][inactive]["netEur"], "0")

    def test_mai19_w4c_parse_float_decimal_and_canonical_require_mature(self):
        """DEFECT-6 (Witness W4c) + DEFECT-1: parse_float=Decimal preserves exact monetary decimals and CANONICAL require_mature is True."""
        raw = '{"netEur": 123.45678901234567890123456789}'
        parsed = json.loads(raw, parse_float=Decimal)
        self.assertEqual(parsed["netEur"], Decimal("123.45678901234567890123456789"))
        self.assertEqual(parsed["netEur"] - Decimal("123.45678901234567890123456789"), Decimal("0"))
        self.assertTrue(ev.CANONICAL["require_mature"])


class FakeBroker:
    """In-memory stand-in for ReadOnlyBroker (no network). Symbol id = roster index + 1."""
    RECS: list = []

    class e:
        BID = 1
        ASK = 2

    def __init__(self):
        self.requests = 0
        self.quote_asset_ids = {}
        self._by = None

    def connect(self):
        return 1

    def close(self):
        pass

    def roster(self):
        assets = {"USD": 1, "JPY": 2, "EUR": 3}
        self.quote_asset_ids = {s: assets[ev.QUOTE_ASSET[s]] for s in SY}
        return {s: i + 1 for i, s in enumerate(SY)}

    def assets(self):
        return {1: "USD", 2: "JPY", 3: "EUR"}

    def trader(self):
        return {"accountType": 0, "moneyDigits": 2, "swapFree": False, "depositAssetId": 3}

    def symbol_details(self, ids):
        from research.ctrader_proto import OpenApiModelMessages_pb2 as mm
        out = []
        for sid in ids:
            s = SY[sid - 1]
            price, mu, lot, lev, pip = SPEC[s]
            crypto = s in ("BTCUSD", "ETHUSD")
            out.append(mm.ProtoOASymbol(
                symbolId=sid, digits=2 if s == "XAUUSD" else 5, pipPosition=pip, minVolume=int(Decimal(mu) * 100),
                stepVolume=int(Decimal(mu) * 100), maxVolume=int(Decimal(mu) * 100 * 100000), lotSize=int(Decimal(lot) * 100),
                commissionType=1, preciseTradingCommissionRate=3_500_000_000, minCommissionType=1,
                preciseMinCommission=250_000_000 if s == "XAUUSD" else 0, minCommissionAsset="USD",
                pnlConversionFeeRate=0, swapLong=-1.5, swapShort=-0.5, swapCalculationType=0,
                swapPeriod=4 if crypto else 24, swapTime=1320, swapRollover3Days=3,
                chargeSwapAtWeekends=crypto, skipSWAPPeriods=0))
        return out

    def expected_margin(self, sid, volume):
        s = SY[sid - 1]
        units = Decimal(volume) / 100
        if s == "XAUUSD":
            return {"buyMargin": "2.1", "sellMargin": "2.2"}
        per = Decimal(str(round(to_eur(s, SPEC[s][0]) / SPEC[s][3], 6)))
        return {"buyMargin": str(per * units), "sellMargin": str(per * units)}

    def tick_window(self, sid, side, lo, hi, budget):
        if self._by is None:
            by = {}
            for at, o, sd, px in self.RECS:
                by.setdefault((o + 1, 1 if sd == 0 else 2), []).append((at, px))
            type(self)._cache = by
            self._by = by
        if budget[0] <= 0:
            return [], [[lo, hi, "PENDING_BUDGET", 0]]
        budget[0] -= 1
        rows = [r for r in self._by.get((sid, side), []) if lo <= r[0] <= hi]
        return rows, [[lo, hi, "VERIFIED_COMPLETE_PAGE", len(rows)]]

    @staticmethod
    def specs_for(symbols):
        fb = FakeBroker()
        roster = fb.roster()
        details = {d.symbolId: d for d in fb.symbol_details([roster[s] for s in symbols])}
        out = Path(tempfile.mkdtemp(prefix="mc18-specs-"))
        try:
            col.collect_contract_specs(fb, {}, {s: roster[s] for s in symbols}, out)
            return json.loads((out / "contract_specs.json").read_text())
        finally:
            shutil.rmtree(out, ignore_errors=True)


if __name__ == "__main__":
    unittest.main()
