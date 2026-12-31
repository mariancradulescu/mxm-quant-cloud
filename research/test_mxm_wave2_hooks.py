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
             "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True}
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
        # Track A PR-A1 (A3/IV.4): the crypto 4h/22:00 swap schedule is priced by the canonical Core model
        # (modulo-period phase, exact fractional accrual) -> no swap-model exclusion; excludedSymbols lists only real exclusions.
        for sym in ("BTCUSD", "ETHUSD"):
            self.assertNotEqual(self.base_sum["excludedSymbols"].get(sym), "SWAP_MODEL_UNSUPPORTED_BY_CORE")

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
        self.assertGreaterEqual(len(entries(base)), 10)  # Val 10B {16h,24h,48h} excludes 4h-8h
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
        self.assertGreaterEqual(checked, 10)  # Val 10B {16h,24h,48h} excludes 4h-8h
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
        t = self.tmp / "terms-min10.json"
        # Val 8 R2: under strict SinglePositionWclCap = min(0.20*(E-F), 0.04*E) (12 EUR at 300 EUR),
        # use 0.10 EUR/side min commission (0.20 EUR round-trip, >1000x rate_wire=1) so positions are economically admissible.
        norm_file(t, custody_terms(min_wire=10_000_000, min_asset="EUR", rate_wire=1))
        rc, summ, cyc = self.run_harness(self.h1, self.m5, t, "min10")
        self.assertIn(rc, (0, 3))
        self.assertGreater(len(cyc), 0)
        full_cycles = [c for c in cyc if c["exit_reason"] != "PARTIAL_ACTIVE_REDUCE"]
        self.assertGreater(len(full_cycles), 0)
        for c in cyc:
            if c["exit_reason"] == "PARTIAL_ACTIVE_REDUCE":
                self.assertGreater(Decimal(c["commission_eur"]), Decimal("0.1"), c["id"])  # proportional entry + 0.10 EUR exit floor
            else:
                self.assertGreaterEqual(Decimal(c["commission_eur"]), Decimal("0.1"), c["id"])
        by_pos = {}
        for c in cyc:
            by_pos[c["id"]] = by_pos.get(c["id"], Decimal("0")) + Decimal(c["commission_eur"])
        self.assertTrue(all(tot >= Decimal("0.2") for tot in by_pos.values()))  # >= 2 sides x 0.10 EUR floor (Core, incl. partial reduces)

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
        args = ["evaluate", "--allow-captured-terms-for-sensitivity", "--out", str(out), "--plain-root", str(plain or self.plain)]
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
        self.assertEqual(ev.hashlib.sha256(unseal_new(blob, key, "4242424242")).hexdigest(), plain_sha)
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
                            sys.executable, "-m", "research.mxm_wave2_custody_eval", "evaluate", "--allow-captured-terms-for-sensitivity",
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
        # Track A PR-A1 (A3/IV.4): no known limit may claim a BTC/ETH exclusion that excludedSymbols does not carry.
        for lim in rep["knownLimits"]:
            self.assertNotIn("are excluded", lim)
        self.assertEqual(rep["disclosuresDocument"], "research/WAVE2_HOOKS_DISCLOSURES.md")
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        self.assertNotIn('"DEMONSTRATED_ON_THIS_WINDOW"', src)

    def test_track_a_pr_a1_known_limits_do_not_claim_false_crypto_exclusion(self):
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        self.assertNotIn("outside the canonical Core swap model and are excluded", src)
        self.assertNotIn("declared exclusion, always in excludedSymbols", src)
        import importlib
        mod = importlib.import_module("research.mxm_wave2_custody_eval")
        self.assertFalse(any("are excluded" in lim for lim in mod.KNOWN_LIMITS))
        self.assertTrue(any("excludedSymbols reports only" in lim for lim in mod.KNOWN_LIMITS))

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
                rc = ev.main(["evaluate", "--allow-captured-terms-for-sensitivity", "--work", str(work), "--out", str(out)])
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
        # Synthetic session closure: a non-crypto baseline cycle has its M5/H1 bars removed for [entry+1h, entry+3h);
        # the other symbols crash 50% from entry+1.5h, so FloorGuard fires while that symbol is closed.
        # (Val 8 R2: AAPL.US 1-share allocator WCL > 12 EUR is rightly excluded by strict 0.04*E_t cap at 300 EUR.)
        target = None
        ncand = 0
        for c in self.base_cyc:
            sym = c["symbol"]
            if sym in ("BTCUSD", "ETHUSD"):
                continue
            e, x = int(c["entry_ms"]), int(c["exit_ms"])
            if x - e < 3 * HOUR or ((e // DAY) + 3) % 7 in (4, 5):
                continue
            ncand += 1
            # Val 12: H12..H48 horizons change the synthetic baseline cycle mix; search bound widened 12 -> 40
            # (scenario search only, all FloorGuard deferral assertions below are unchanged).
            if ncand > 40:
                break
            g0, g1 = e + HOUR, e + 3 * HOUR
            for nm, src in (("m5", self.m5), ("h1", self.h1)):
                with open(src) as fi, open(self.tmp / ("n4-%s.csv" % nm), "w") as fo:
                    for line in fi:
                        q = line.rstrip("\n").split(",")
                        if q[0] == sym and q[1] != "open_ms" and g0 <= int(q[1]) < g1:
                            continue
                        if q[0] not in ("symbol", sym) and q[1] != "open_ms" and g0 + 30 * 60_000 <= int(q[1]) < g1:
                            q[2:10] = [str(Decimal(v) * Decimal("0.5")) for v in q[2:10]]
                            line = ",".join(q) + "\n"
                        fo.write(line)
            rc, summ, cyc = self.run_harness(self.tmp / "n4-h1.csv", self.tmp / "n4-m5.csv", self.terms, "n4")
            same = [z for z in cyc if z["symbol"] == sym and int(z["entry_ms"]) == e]
            if same and same[0]["exit_reason"] == "FLOOR_GUARD_DEFERRED_REOPEN":
                target = (sym, c, same[0], g0, g1, cyc, summ)
                break
        self.assertIsNotNone(target, "no deferred FloorGuard scenario reached")
        sym, c, z, g0, g1, cyc, summ = target
        self.assertGreaterEqual(summ["floorGuardDeferredClosedMarket"], 1)
        idx = self._m5_index(self.tmp / "n4-m5.csv")
        t = int(z["exit_ms"])
        reopen = idx.get((sym, t - M5))
        self.assertIsNotNone(reopen, "deferred exit must be at the close of a real reopening bar")
        self.assertGreaterEqual(t - M5, g1)  # the reopening bar, never a bar inside the closure
        # no bar of sym exists between the closure start and the reopening bar
        self.assertFalse(any(s == sym and g0 <= o < t - M5 for (s, o) in idx))
        d = int(z["direction"])
        exp = min(Decimal(reopen["bid_o"]), Decimal(reopen["bid_l"])) if d > 0 else max(Decimal(reopen["ask_o"]), Decimal(reopen["ask_h"]))
        self.assertEqual(Decimal(z["exit_exec"]), exp)
        stale = [o for (s, o) in idx if s == sym and o < g0]
        last = idx[(sym, max(stale))]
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

    def test_mai22_hard21_excludes_synthetic_terminal_exits(self):
        """MAI-22: END_OF_WINDOW and FLOOR_GUARD_PENDING_AT_END must NOT count toward HARD21 closed cycles."""
        w_start = ev.parse_utc("2025-01-06T00:00:00Z")  # Monday 2025-W02
        w_end = ev.parse_utc("2025-01-20T00:00:00Z")    # Monday 2025-W04 (2 full weeks: W02, W03)

        def mk_cycle(cid, exit_utc, reason, net="1"):
            ems = ev.parse_utc(exit_utc)
            return {
                "id": cid, "symbol": "EURUSD", "horizon": "4", "direction": "1", "units": "1000",
                "entry_utc": "2025-01-06T00:00:00Z", "exit_utc": exit_utc,
                "entry_exec": "1.08", "exit_exec": "1.09", "entry_mid": "1.08", "exit_mid": "1.09",
                "exit_reason": reason, "gross_mid_eur": "2", "spread_cost_eur": "0.5",
                "commission_eur": "0.5", "swap_eur": "0", "slippage_eur": "0", "net_eur": net,
                "score_lb": "0.1", "entry_ms": str(w_start), "exit_ms": str(ems),
            }

        cycles = [mk_cycle(f"W2-{i}", "2025-01-08T12:00:00Z", "HORIZON") for i in range(21)]
        cycles += [mk_cycle(f"W3-{i}", "2025-01-15T12:00:00Z", "HORIZON") for i in range(20)]
        cycles += [
            mk_cycle("T1", "2025-01-19T23:55:00Z", "END_OF_WINDOW"),
            mk_cycle("T2", "2025-01-19T23:55:00Z", "END_OF_WINDOW"),
            mk_cycle("T3", "2025-01-19T23:55:00Z", "FLOOR_GUARD_PENDING_AT_END"),
        ]
        summ = {
            "status": "EVALUATED", "initialCapitalEur": Decimal("300"), "finalBalanceEur": Decimal("344"),
            "grossMidEur": Decimal("88"), "spreadCostEur": Decimal("22"), "commissionEur": Decimal("22"),
            "swapEur": Decimal("0"), "slippageEur": Decimal("0"), "netEur": Decimal("44"),
            "closedCycles": 41, "admittedEntries": 44, "fxReconversionDeltaEur": Decimal("0"),
            "maxContinuousDrawdownFraction": Decimal("0.01"), "maxContinuousDrawdownAbsEur": Decimal("3"),
            "maxContinuousDrawdownPeakEur": Decimal("300"), "maxContinuousDrawdownEquityEur": Decimal("297"),
            "maxContinuousDrawdownAtUtc": "2025-01-08T12:00:00Z", "drawdownBreachEventsAtOrAbove30Pct": 0,
            "minAdverseEquityEur": Decimal("297"), "maxCloseEquityEur": Decimal("344"), "monthEndEquityEur": {},
            "floorGuardEvents": 1, "floorGuardClosed": 0, "floorGuardDeferredClosedMarket": 1,
            "floorGuardDeferredClosedAtReopen": 0, "floorGuardPendingUnresolvedAtEnd": 1,
            "stopFillBeyondStopEur": Decimal("0"), "signalsEmitted": 50, "signalsPositiveScore": 44,
            "signalsMature": 44, "decisions": {"ADMIT": 44}, "excludedSymbols": {}, "gapReserveFinal": {},
        }
        cov = {"complete": True, "perSymbol": {"EURUSD": {"firstUtc": "2025-01-06T00:00:00Z", "lastUtc": "2025-01-20T00:00:00Z"}}}
        rep, _ = ev.compute_report(summ, cycles, "SYN", {}, {}, {}, w_start, w_end, cov, {"canonical": True, "overrides": {}})
        self.assertEqual(rep["hard21"]["perWeek"]["2025-W02"], 21)
        self.assertEqual(rep["hard21"]["perWeek"]["2025-W03"], 20)
        self.assertFalse(rep["hard21"]["all_eligible_weeks_ge_21"])
        self.assertEqual(rep["hard21"]["excludedTerminalPositionsCount"], 3)
        self.assertEqual(rep["cycles"]["hard21EligibleClosed"], 41)
        self.assertEqual(rep["cycles"]["terminalReconciledPositions"], 3)
        self.assertEqual(rep["cycles"]["totalReconciled"], 44)
        self.assertEqual(rep["weekly"]["2025-W03"]["hard21EligibleCycles"], 20)
        self.assertEqual(rep["weekly"]["2025-W03"]["terminalReconciledPositions"], 3)

    def test_mai22_partial_month_weekly_pnl_and_non_positive_streak(self):
        """MAI-22: partial warm-up month flagged, weekly PnL exported incl. 0-cycle weeks, and inactive month does not hide negative streak."""
        w_start = ev.parse_utc("2024-10-15T00:00:00Z")
        w_end = ev.parse_utc("2025-01-15T00:00:00Z")

        def mk_c(cid, exit_utc, net):
            ems = ev.parse_utc(exit_utc)
            return {
                "id": cid, "symbol": "EURUSD", "horizon": "4", "direction": "1", "units": "1000",
                "entry_utc": exit_utc, "exit_utc": exit_utc,
                "entry_exec": "1.08", "exit_exec": "1.08", "entry_mid": "1.08", "exit_mid": "1.08",
                "exit_reason": "HORIZON", "gross_mid_eur": net, "spread_cost_eur": "0",
                "commission_eur": "0", "swap_eur": "0", "slippage_eur": "0", "net_eur": net,
                "score_lb": "0.1", "entry_ms": str(ems), "exit_ms": str(ems),
            }

        # 2024-10: -10, 2024-11: inactive (0 cycles, net 0), 2024-12: -5, 2025-01: +20
        cycles = [
            mk_c("C1", "2024-10-20T12:00:00Z", "-10"),
            mk_c("C2", "2024-12-10T12:00:00Z", "-5"),
            mk_c("C3", "2025-01-05T12:00:00Z", "20"),
        ]
        summ = {
            "status": "EVALUATED", "initialCapitalEur": Decimal("300"), "finalBalanceEur": Decimal("305"),
            "grossMidEur": Decimal("5"), "spreadCostEur": Decimal("0"), "commissionEur": Decimal("0"),
            "swapEur": Decimal("0"), "slippageEur": Decimal("0"), "netEur": Decimal("5"),
            "closedCycles": 3, "admittedEntries": 3, "fxReconversionDeltaEur": Decimal("0"),
            "maxContinuousDrawdownFraction": Decimal("0.05"), "maxContinuousDrawdownAbsEur": Decimal("15"),
            "maxContinuousDrawdownPeakEur": Decimal("300"), "maxContinuousDrawdownEquityEur": Decimal("285"),
            "maxContinuousDrawdownAtUtc": "2024-12-10T12:00:00Z", "drawdownBreachEventsAtOrAbove30Pct": 0,
            "minAdverseEquityEur": Decimal("285"), "maxCloseEquityEur": Decimal("305"), "monthEndEquityEur": {},
            "floorGuardEvents": 0, "floorGuardClosed": 0, "floorGuardDeferredClosedMarket": 0,
            "floorGuardDeferredClosedAtReopen": 0, "floorGuardPendingUnresolvedAtEnd": 0,
            "stopFillBeyondStopEur": Decimal("0"), "signalsEmitted": 10, "signalsPositiveScore": 3,
            "signalsMature": 3, "decisions": {"ADMIT": 3}, "excludedSymbols": {}, "gapReserveFinal": {},
        }
        cov = {"complete": True, "perSymbol": {"EURUSD": {"firstUtc": "2024-10-15T00:00:00Z", "lastUtc": "2025-01-15T00:00:00Z"}}}
        # Supply observed active trading days missing 2024-12-25 (Christmas holiday)
        active = set()
        t = w_start
        while t < w_end:
            ds = ev.datetime.fromtimestamp(t / 1000, ev.timezone.utc).strftime("%Y-%m-%d")
            if ds != "2024-12-25":
                active.add(ds)
            t += ev.DAY
        rep, _ = ev.compute_report(summ, cycles, "SYN", {}, {}, {}, w_start, w_end, cov,
                                   {"canonical": True, "overrides": {}}, active_days=active)
        self.assertTrue(rep["monthly"]["2024-10"]["isPartialMonth"])
        self.assertEqual(rep["monthly"]["2024-10"]["daysInWindow"], 17)
        self.assertFalse(rep["monthly"]["2024-11"]["isPartialMonth"])
        self.assertTrue(rep["monthly"]["2025-01"]["isPartialMonth"])
        self.assertEqual(rep["consistency"]["longestNegativeMonthStreak"], 1)
        self.assertEqual(rep["consistency"]["longestNonPositiveMonthStreak"], 3)
        self.assertEqual(rep["consistency"]["inactiveMonths"], 1)
        self.assertIn("2024-W42", rep["weekly"])
        self.assertTrue(rep["weekly"]["2024-W42"]["isPartialWeek"])
        self.assertIn("2024-W46", rep["weekly"])
        self.assertEqual(rep["weekly"]["2024-W46"]["totalCycles"], 0)
        self.assertTrue(rep["weekly"]["2024-W52"]["isHolidayOrShortenedWeek"])
        self.assertEqual(rep["hard21"]["calendarAttestation"]["holidayOrShortenedFullWeeks"], 1)

    def test_mai22_legacy_paired_symmetric_and_no_offer_census_end_to_end(self):
        """MAI-22: declared engines legacy_paired_symmetric and no_offer_census execute end-to-end without ENGINE_NOT_IMPLEMENTED."""
        d = Path(tempfile.mkdtemp(prefix="mxm-mai22-")); self.addCleanup(shutil.rmtree, d, True)
        plain = d / "plain"
        plain.mkdir()
        start_ms = ev.parse_utc("2025-01-06T00:00:00Z")
        end_ms = start_ms + 3 * ev.DAY
        # Write minimal valid ticks.bin.gz (2 days of 13-symbol ticks) + Captured[] terms.json
        with gzip.open(plain / "annual-ticks.bin.gz", "wb") as gz:
            for h in range(72):
                at = start_ms + h * ev.HOUR + 1000
                for idx, s in enumerate(SY):
                    px = int(Decimal(SPEC[s][0]) * ev.PRICE_SCALE)
                    gz.write(ev.TICK.pack(at, idx, 0, px))
                    gz.write(ev.TICK.pack(at, idx, 1, px + 10))
        (plain / "terms.json").write_text(json.dumps(custody_terms()))
        (plain / "h1").mkdir(exist_ok=True)
        (plain / "h1" / "source.json").write_text(json.dumps({"Series": []}))
        (plain / "frozen.json").write_text(json.dumps([]))
        (plain / "coverage.json").write_text(json.dumps(
            [{"Symbol": s, "Side": side, "Day": start_ms, "Intervals": [[start_ms, end_ms - 1]]}
             for s in SY for side in ("BID", "ASK")]))
        for engine in ("legacy_paired_symmetric", "no_offer_census"):
            out = d / ("out-" + engine)
            work = d / ("work-" + engine)
            work.mkdir()
            plan = {"engine": engine, "window": "annual_2024_2025", "source": {"kind": "EXISTING_CUSTODY"}}
            (work / "plan.json").write_text(json.dumps(plan))
            old = os.environ.get("MXM_WAVE2_PLAN")
            os.environ["MXM_WAVE2_PLAN"] = json.dumps(plan)
            try:
                rc = ev.main(["evaluate", "--allow-captured-terms-for-sensitivity", "--work", str(work), "--plain-root", str(plain),
                              "--out", str(out), "--data-label", "SYNTHETIC_MAI22",
                              "--from-utc", "2025-01-06T00:00:00Z", "--until-utc", "2025-01-09T00:00:00Z",
                              "--warmup-days", "0", "--non-canonical"])
            finally:
                if old is None:
                    os.environ.pop("MXM_WAVE2_PLAN", None)
                else:
                    os.environ["MXM_WAVE2_PLAN"] = old
            self.assertEqual(rc, 0, f"{engine} failed with rc={rc}")
            rep = json.loads((out / "wave2_custody_evaluation.json").read_text())
            self.assertEqual(rep["engine"], engine)
            self.assertEqual(rep["status"], "EVALUATED")
            self.assertEqual(rep["economicStatus"], "UNDEMONSTRATED")
            if engine == "legacy_paired_symmetric":
                self.assertIn("byBook", rep["pairedComparison"])
                self.assertTrue(rep["pairedComparison"]["identicalInputProvenance"])
            else:
                self.assertGreater(rep["census"]["scheduledClocks"], 0)
                self.assertGreater(rep["census"]["isoWeeksCovered"], 0)
                self.assertIn("2025-W02", rep["census"]["perIsoWeek"])

    def test_mai22_multichunk_oos_aggregation_and_d2_lane(self):
        """MAI-22: multi-chunk comma-separated collection_run_id (contiguous PASS, gap FAIL, overlap FAIL) + D2 full_session_ticks lane."""
        from research.custody import seal_new, unseal_new
        from research.custody_new import derive_recipient
        self.assertEqual(ev.parse_collection_run_ids("11111111, 22222222 ,33333333"), ["11111111", "22222222", "33333333"])
        with self.assertRaises(SystemExit):
            ev.parse_collection_run_ids("11111111,11111111")
        chunks_442 = col.split_collection_chunks(ev.OOS_START_MS, ev.OOS_START_MS + 442 * ev.DAY, 60)
        self.assertEqual(chunks_442[0][0], ev.OOS_START_MS)
        self.assertEqual(chunks_442[-1][1], ev.OOS_START_MS + 442 * ev.DAY)
        self.assertTrue(all(a[1] == b[0] for a, b in zip(chunks_442, chunks_442[1:])))

        key = test_key()
        pub, _ = derive_recipient(key)
        d = Path(tempfile.mkdtemp(prefix="mxm-mai22-")); self.addCleanup(shutil.rmtree, d, True)
        s0 = ev.OOS_START_MS
        s1 = s0 + 5 * ev.DAY
        s2 = s0 + 10 * ev.DAY
        oos_plan = {"engine": "clean_slate_mhtsr", "window": "oos_2025_2026_present",
                    "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2025-10-11"}}

        def make_sealed_chunk(name, rid, mode, c_start, c_end):
            art = d / name
            sealed_dir = art / "sealed"
            sealed_dir.mkdir(parents=True)
            files_meta = {}
            def add_file(rel, data: bytes):
                blob = seal_new(data, pub, rid)
                sname = rel.replace("/", "__") + ".sealed"
                (sealed_dir / sname).write_bytes(blob)
                files_meta[rel] = {"plainSha256": ev.hashlib.sha256(data).hexdigest(), "plainBytes": len(data),
                                   "sealed": "sealed/" + sname, "sealedSha256": ev.hashlib.sha256(blob).hexdigest()}
            cplan = {"mode": mode, "symbols": list(SY), "startMs": c_start, "endMs": c_end, "readOnly": True}
            st = {"complete": True, "plan": cplan, "windowUtc": [ev.iso(c_start), ev.iso(c_end)]}
            add_file("collection-status.json", json.dumps(st).encode())
            add_file("contract_specs.json", json.dumps({"schema": "mxm.wave2.contract-specs.v1", "symbols": []}).encode())
            for sym in SY:
                px = Decimal(SPEC[sym][0])
                if mode == "h1_m5_bid_ask":
                    h1_txt = f"open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n{c_start},{px},{px},{px},{px},{px},{px},{px},{px},1,1\n"
                    add_file(f"bars/{sym}-H1.csv", h1_txt.encode())
                    add_file(f"bars/{sym}-M5.csv", h1_txt.encode())
                    add_file(f"bars/{sym}-coverage.json", json.dumps({"bid": [[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]}).encode())
                else:
                    dig = ev.hashlib.sha256(sym.encode()).hexdigest()
                    pxi = int(px * ev.PRICE_SCALE)
                    add_file(f"ticks/{dig}-bid-full-session.ticks", ev.D2_TICK.pack(c_start + 1000, pxi))
                    add_file(f"ticks/{dig}-ask-full-session.ticks", ev.D2_TICK.pack(c_start + 1000, pxi + 10))
                    add_file(f"ticks/{dig}-bid-full-session.coverage", json.dumps([[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]).encode())
                    add_file(f"ticks/{dig}-ask-full-session.coverage", json.dumps([[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]).encode())
            (art / "manifest.json").write_text(json.dumps({"sealed": True, "runId": rid, "files": files_meta, "status": st}))
            with open(art / "SHA256SUMS", "w") as f:
                for p in sorted(art.rglob("*")):
                    if p.is_file() and p.name != "SHA256SUMS":
                        f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(art).as_posix()}\n")
            return art

        # 1) D1 contiguous 2-chunk PASS
        a1 = make_sealed_chunk("d1-c1", "20000001", "h1_m5_bid_ask", s0, s1)
        a2 = make_sealed_chunk("d1-c2", "20000002", "h1_m5_bid_ask", s1, s2)
        w_ok = d / "w-d1-ok"
        w_ok.mkdir()
        prov = ev.stage_collections([(a2, "20000002", None), (a1, "20000001", None)], w_ok, unseal_new, key, oos_plan)
        self.assertEqual(prov["chunkCount"], 2)
        self.assertEqual(prov["collectionRunIds"], ["20000001", "20000002"])
        # Verify merged H1 CSV has 2 data rows per symbol
        eur_lines = (w_ok / "plain" / "bars" / "EURUSD-H1.csv").read_text().strip().splitlines()
        self.assertEqual(len(eur_lines), 3)

        # 2) Gap FAIL
        a_gap = make_sealed_chunk("d1-gap", "20000003", "h1_m5_bid_ask", s0, s1 - ev.DAY)
        with self.assertRaises(SystemExit) as cm_gap:
            ev.stage_collections([(a_gap, "20000003", None), (a2, "20000002", None)], d / "w-gap", unseal_new, key, oos_plan)
        self.assertEqual(str(cm_gap.exception), "MXM_WAVE2_OOS_CHUNK_GAP")

        # 3) Overlap FAIL
        a_ov = make_sealed_chunk("d1-ov", "20000004", "h1_m5_bid_ask", s0, s1 + ev.DAY)
        with self.assertRaises(SystemExit) as cm_ov:
            ev.stage_collections([(a_ov, "20000004", None), (a2, "20000002", None)], d / "w-ov", unseal_new, key, oos_plan)
        self.assertEqual(str(cm_ov.exception), "MXM_WAVE2_OOS_CHUNK_OVERLAP")

        # 4) D2 full_session_ticks 2-chunk PASS + causal aggregation
        d2_1 = make_sealed_chunk("d2-c1", "30000001", "full_session_ticks", s0, s1)
        d2_2 = make_sealed_chunk("d2-c2", "30000002", "full_session_ticks", s1, s2)
        w_d2 = d / "w-d2-ok"
        w_d2.mkdir()
        prov_d2 = ev.stage_collections([(d2_1, "30000001", None), (d2_2, "30000002", None)], w_d2, unseal_new, key, oos_plan)
        self.assertEqual(prov_d2["mode"], "full_session_ticks")
        self.assertEqual(prov_d2["chunkCount"], 2)
        agg_d2 = ev.aggregate_d2_ticks(w_d2 / "plain" / "ticks", list(SY), d / "d2-h1.csv", d / "d2-m5.csv")
        self.assertEqual(agg_d2["h1BarsBothSides"], 2 * len(SY))
        self.assertEqual(agg_d2["m5BarsBothSides"], 2 * len(SY))

    def test_mai23_b1_w_a1_legacy_paired_symmetric_exact_amb_schema(self):
        """MAI-23 B1 (W-A1): compare_amb_paired_summaries reads exact AnnualMonetaryBook Book.Finish schema and fails closed on missing fields."""
        asym = {"Books": [{
            "Name": "ECONOMIC_MANAGEMENT", "CompleteEpisodes": 150, "ModelClosedNetEur": Decimal("-42.50"),
            "MaximumSampledDrawdown": Decimal("0.2415"), "ModelCashEur": Decimal("257.50"),
            "ModelLiquidationEquityEur": Decimal("257.50"), "PartialCloseFills": 12,
            "OpenPositions": 1, "PendingIntents": 0,
            "ByInstrument": [{"Symbol": "EURUSD", "NetEur": Decimal("-12.50"), "Episodes": 50, "PartialFragments": 2}],
        }]}
        sym = {"Books": [{
            "Name": "ECONOMIC_MANAGEMENT", "CompleteEpisodes": 210, "ModelClosedNetEur": Decimal("118.75"),
            "MaximumSampledDrawdown": Decimal("0.1930"), "ModelCashEur": Decimal("418.75"),
            "ModelLiquidationEquityEur": Decimal("418.75"), "PartialCloseFills": 15,
            "OpenPositions": 0, "PendingIntents": 0,
            "ByInstrument": [{"Symbol": "EURUSD", "NetEur": Decimal("40.00"), "Episodes": 70, "PartialFragments": 1}],
        }]}
        diff = ev.compare_amb_paired_summaries(asym, sym)
        em = diff["ECONOMIC_MANAGEMENT"]
        self.assertEqual(em["asymmetric"]["completeEpisodes"], 150)
        self.assertEqual(em["symmetric"]["completeEpisodes"], 210)
        self.assertEqual(em["deltaSymmetricMinusAsymmetric"]["completeEpisodes"], 60)
        self.assertEqual(em["deltaSymmetricMinusAsymmetric"]["modelClosedNetEur"], "161.25")
        self.assertEqual(em["deltaSymmetricMinusAsymmetric"]["maximumSampledDrawdown"], "-0.0485")
        self.assertIsNone(em["asymmetric"]["grossMidEur"])
        self.assertEqual(em["byInstrument"]["EURUSD"]["deltaSymmetricMinusAsymmetric"]["netEur"], "52.50")
        # Fail closed when a required schema key is absent
        bad = {"Books": [{"Name": "ECONOMIC_MANAGEMENT", "CompleteEpisodes": 10}]}
        with self.assertRaises(SystemExit) as cm:
            ev.compare_amb_paired_summaries(bad, sym)
        self.assertIn("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_MISSING", str(cm.exception))

    def test_mai23_b4_w_a2_amb_engines_refuse_d1_without_ticks_or_inputs(self):
        """MAI-23 B4 (W-A2): legacy_paired_symmetric and no_offer_census must fail closed on D1-only OOS input (never fabricate empty ticks or REAL_* EVALUATED)."""
        d = Path(tempfile.mkdtemp(prefix="mxm-mai23-wa2-")); self.addCleanup(shutil.rmtree, d, True)
        plain = d / "plain"
        (plain / "bars").mkdir(parents=True)
        s0 = ev.OOS_START_MS
        s1 = s0 + 2 * ev.DAY
        cplan = {"mode": "h1_m5_bid_ask", "symbols": list(SY), "startMs": s0, "endMs": s1, "readOnly": True}
        (plain / "collection-status.json").write_text(json.dumps({"complete": True, "plan": cplan}))
        (plain / "contract_specs.json").write_text(json.dumps({"schema": "mxm.wave2.contract-specs.v1", "symbols": []}))
        for sym in SY:
            px = Decimal(SPEC[sym][0])
            row = f"open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n{s0},{px},{px},{px},{px},{px},{px},{px},{px},1,1\n"
            (plain / "bars" / f"{sym}-H1.csv").write_text(row)
            (plain / "bars" / f"{sym}-M5.csv").write_text(row)
            (plain / "bars" / f"{sym}-coverage.json").write_text(json.dumps({"bid": [[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]]}))
        for engine in ("legacy_paired_symmetric", "no_offer_census"):
            out = d / ("out-" + engine)
            work = d / ("work-" + engine); work.mkdir()
            plan = {"engine": engine, "window": "oos_2025_2026_present",
                    "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2025-10-03"}}
            old = os.environ.get("MXM_WAVE2_PLAN")
            os.environ["MXM_WAVE2_PLAN"] = json.dumps(plan)
            try:
                with self.assertRaises(SystemExit) as cm:
                    ev.main(["evaluate", "--allow-captured-terms-for-sensitivity", "--work", str(work), "--plain-root", str(plain),
                             "--out", str(out), "--non-canonical"])
                self.assertNotEqual(cm.exception.code, 0)
            finally:
                if old is None: os.environ.pop("MXM_WAVE2_PLAN", None)
                else: os.environ["MXM_WAVE2_PLAN"] = old
            st = json.loads((out / "status.json").read_text())
            self.assertEqual(st["status"], "FAILED_CLOSED")
            self.assertEqual(st["code"], "AMB_INPUT_MISSING_TICKS")

    def test_mai23_b2_b3_m1_m2_witnesses_w_a3_a4_a7(self):
        """MAI-23 B2/B3/M1/M2 (W-A3a/b/f, W-A4b/c, W-A7a/b/c): collection-status unification, D1 list coverage merge, per-chunk symbol/bounds & D2 unsorted/empty-leaves fail-closed."""
        from research.custody import seal_new, unseal_new
        from research.custody_new import derive_recipient
        key = test_key()
        pub, _ = derive_recipient(key)
        d = Path(tempfile.mkdtemp(prefix="mxm-mai23-chk-")); self.addCleanup(shutil.rmtree, d, True)
        s0, s1, s2 = ev.OOS_START_MS, ev.OOS_START_MS + 5 * ev.DAY, ev.OOS_START_MS + 10 * ev.DAY
        oos_plan = {"engine": "clean_slate_mhtsr", "window": "oos_2025_2026_present",
                    "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2025-10-11"}}

        def mk_chunk(name, rid, mode, cs, ce, omit_sym=None, leaf_status="VERIFIED_COMPLETE_PAGE",
                     bar_ms=None, tick_pairs=None):
            art = d / name
            sdir = art / "sealed"; sdir.mkdir(parents=True)
            fmeta = {}
            def add(rel, data: bytes):
                blob = seal_new(data, pub, rid)
                sn = rel.replace("/", "__") + ".sealed"
                (sdir / sn).write_bytes(blob)
                fmeta[rel] = {"plainSha256": ev.hashlib.sha256(data).hexdigest(), "plainBytes": len(data),
                              "sealed": "sealed/" + sn, "sealedSha256": ev.hashlib.sha256(blob).hexdigest()}
            cplan = {"mode": mode, "symbols": list(SY), "startMs": cs, "endMs": ce, "readOnly": True}
            st = {"complete": True, "plan": cplan, "windowUtc": [ev.iso(cs), ev.iso(ce)]}
            add("collection-status.json", json.dumps(st).encode())
            add("contract_specs.json", json.dumps({"schema": "mxm.wave2.contract-specs.v1", "symbols": []}).encode())
            for sym in SY:
                if sym == omit_sym:
                    continue
                px = Decimal(SPEC[sym][0])
                if mode == "h1_m5_bid_ask":
                    bms = cs if bar_ms is None else bar_ms
                    txt = f"open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n{bms},{px},{px},{px},{px},{px},{px},{px},{px},1,1\n"
                    add(f"bars/{sym}-H1.csv", txt.encode())
                    add(f"bars/{sym}-M5.csv", txt.encode())
                    add(f"bars/{sym}-coverage.json", json.dumps({"bid": [[cs, ce - 1, leaf_status]], "ask": [[cs, ce - 1, leaf_status]]}).encode())
                else:
                    dig = ev.hashlib.sha256(sym.encode()).hexdigest()
                    pxi = int(px * ev.PRICE_SCALE)
                    pairs = [(cs + 1000, pxi)] if tick_pairs is None else tick_pairs
                    b_raw = b"".join(ev.D2_TICK.pack(t, p) for t, p in pairs)
                    a_raw = b"".join(ev.D2_TICK.pack(t, p + 10) for t, p in pairs)
                    add(f"ticks/{dig}-bid-full-session.ticks", b_raw)
                    add(f"ticks/{dig}-ask-full-session.ticks", a_raw)
                    cov_l = [] if leaf_status is None else [[cs, ce - 1, leaf_status]]
                    add(f"ticks/{dig}-bid-full-session.coverage", json.dumps(cov_l).encode())
                    add(f"ticks/{dig}-ask-full-session.coverage", json.dumps(cov_l).encode())
            (art / "manifest.json").write_text(json.dumps({"sealed": True, "runId": rid, "files": fmeta, "status": st}))
            with open(art / "SHA256SUMS", "w") as f:
                for p in sorted(art.rglob("*")):
                    if p.is_file() and p.name != "SHA256SUMS":
                        f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(art).as_posix()}\n")
            return art

        # W-A7a: D1 2-chunk writes merged collection-status.json -> d1_completeness + check_oos_contract PASS
        c1 = mk_chunk("wa7a-1", "40000001", "h1_m5_bid_ask", s0, s1)
        c2 = mk_chunk("wa7a-2", "40000002", "h1_m5_bid_ask", s1, s2)
        w7a = d / "w-7a"; w7a.mkdir()
        ev.stage_collections([(c1, "40000001", None), (c2, "40000002", None)], w7a, unseal_new, key, oos_plan)
        self.assertTrue((w7a / "plain" / "collection-status.json").is_file())
        comp = ev.d1_completeness(w7a / "plain", list(SY))
        self.assertEqual(comp["plan"]["endMs"], s2)

        # W-A7b (B3): chunk 2 INCOMPLETE_BUDGET_EXHAUSTED MUST be preserved and fail d1_completeness
        c2_bad = mk_chunk("wa7b-2", "40000003", "h1_m5_bid_ask", s1, s2, leaf_status="INCOMPLETE_BUDGET_EXHAUSTED")
        w7b = d / "w-7b"; w7b.mkdir()
        ev.stage_collections([(c1, "40000001", None), (c2_bad, "40000003", None)], w7b, unseal_new, key, oos_plan)
        with self.assertRaises(SystemExit) as cm_7b:
            ev.d1_completeness(w7b / "plain", list(SY))
        self.assertEqual(str(cm_7b.exception), "MXM_WAVE2_D1_UNVERIFIED_LEAVES")

        # W-A7c (B2): D2 single-chunk with collection-status.json stages cleanly (no D2_STATUS_MISSING)
        d2_1 = mk_chunk("wa7c-1", "40000004", "full_session_ticks", s0, s2)
        w7c = d / "w-7c"; w7c.mkdir()
        ev.stage_collections([(d2_1, "40000004", None)], w7c, unseal_new, key, oos_plan)
        self.assertTrue((w7c / "plain" / "collection-status.json").is_file())

        # W-A3a (M1a): symbol omitted from chunk 2 fails closed
        c2_omit = mk_chunk("wa3a-2", "40000005", "h1_m5_bid_ask", s1, s2, omit_sym="EURUSD")
        with self.assertRaises(SystemExit) as cm_3a:
            ev.stage_collections([(c1, "40000001", None), (c2_omit, "40000005", None)], d / "w-3a", unseal_new, key, oos_plan)
        self.assertEqual(str(cm_3a.exception), "MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH_H1_BARS")

        # W-A3b/f (M1b): D2 tick outside chunk [startMs, endMs) fails closed
        d2_oob = mk_chunk("wa3b-1", "40000006", "full_session_ticks", s0, s1, tick_pairs=[(s1 + 5000, 108000)])
        d2_ok2 = mk_chunk("wa3b-2", "40000007", "full_session_ticks", s1, s2)
        with self.assertRaises(SystemExit) as cm_3b:
            ev.stage_collections([(d2_oob, "40000006", None), (d2_ok2, "40000007", None)], d / "w-3b", unseal_new, key, oos_plan)
        self.assertEqual(str(cm_3b.exception), "MXM_WAVE2_OOS_CHUNK_TICK_OUT_OF_BOUNDS")

        # W-A4b (M2a): unsorted ticks in aggregate_d2_ticks fail closed
        tdir_u = d / "d2-unsorted"; tdir_u.mkdir()
        dig = ev.hashlib.sha256(b"EURUSD").hexdigest()
        (tdir_u / f"{dig}-bid-full-session.ticks").write_bytes(ev.D2_TICK.pack(s0 + 5000, 120000) + ev.D2_TICK.pack(s0 + 1000, 110000))
        (tdir_u / f"{dig}-ask-full-session.ticks").write_bytes(ev.D2_TICK.pack(s0 + 1000, 110010))
        (tdir_u / f"{dig}-bid-full-session.coverage").write_text(json.dumps([[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]]))
        (tdir_u / f"{dig}-ask-full-session.coverage").write_text(json.dumps([[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]]))
        with self.assertRaises(SystemExit) as cm_4b:
            ev.aggregate_d2_ticks(tdir_u, ["EURUSD"], d / "u-h1.csv", d / "u-m5.csv")
        self.assertIn("MXM_WAVE2_D2_TICKS_UNSORTED", str(cm_4b.exception))

        # W-A4c (M2b): empty leaves [] in aggregate_d2_ticks fail closed
        (tdir_u / f"{dig}-bid-full-session.ticks").write_bytes(ev.D2_TICK.pack(s0 + 1000, 110000))
        (tdir_u / f"{dig}-bid-full-session.coverage").write_text(json.dumps([]))
        with self.assertRaises(SystemExit) as cm_4c:
            ev.aggregate_d2_ticks(tdir_u, ["EURUSD"], d / "e-h1.csv", d / "e-m5.csv")
        self.assertIn("MXM_WAVE2_D2_EMPTY_COVERAGE_LEAVES", str(cm_4c.exception))

    def test_mai23_m1_m2_m3_witnesses_w_a5_a6b(self):
        """MAI-23 m1/m2/m3 (W-A5b/c/d, W-A6b): exact ms clipping for partial week/month, empty exit_reason excluded from HARD21, and EvaluateNoOfferCensus fails closed on missing ticks."""
        # W-A5b: Monday 01:00:00Z -> eligibleForHard21=False AND isPartialWeek=True
        w_s = ev.parse_utc("2025-01-06T01:00:00Z")
        w_e = ev.parse_utc("2025-01-13T00:00:00Z")
        wk_meta = ev._intersecting_iso_weeks(w_s, w_e)
        self.assertEqual(len(wk_meta), 1)
        self.assertTrue(wk_meta[0]["isPartialWeek"])
        self.assertEqual(ev.eligible_weeks(w_s, w_e), [])

        # W-A5c: month starting day 1 at 12:00:00Z -> isPartialMonth=True
        m_att = ev._month_calendar_attestation("2025-01", ev.parse_utc("2025-01-01T12:00:00Z"), ev.parse_utc("2025-02-01T00:00:00Z"))
        self.assertTrue(m_att["isPartialMonth"])

        # W-A5d: empty exit_reason == "" excluded from HARD21 (matching Wave2Eval C#)
        c_empty = [{
            "id": "E1", "symbol": "EURUSD", "horizon": "4", "direction": "1", "units": "1000",
            "entry_utc": "2025-01-06T00:00:00Z", "exit_utc": "2025-01-07T00:00:00Z",
            "entry_exec": "1.08", "exit_exec": "1.09", "entry_mid": "1.08", "exit_mid": "1.09",
            "exit_reason": "", "gross_mid_eur": "1", "spread_cost_eur": "0",
            "commission_eur": "0", "swap_eur": "0", "slippage_eur": "0", "net_eur": "1",
            "score_lb": "0.1", "entry_ms": str(ev.parse_utc("2025-01-06T00:00:00Z")),
            "exit_ms": str(ev.parse_utc("2025-01-07T00:00:00Z")), "hard21_eligible": "0",
        }]
        summ = {
            "status": "EVALUATED", "initialCapitalEur": Decimal("300"), "finalBalanceEur": Decimal("301"),
            "grossMidEur": Decimal("1"), "spreadCostEur": Decimal("0"), "commissionEur": Decimal("0"),
            "swapEur": Decimal("0"), "slippageEur": Decimal("0"), "netEur": Decimal("1"),
            "closedCycles": 0, "admittedEntries": 1, "fxReconversionDeltaEur": Decimal("0"),
            "maxContinuousDrawdownFraction": Decimal("0"), "maxContinuousDrawdownAbsEur": Decimal("0"),
            "maxContinuousDrawdownPeakEur": Decimal("300"), "maxContinuousDrawdownEquityEur": Decimal("300"),
            "maxContinuousDrawdownAtUtc": None, "drawdownBreachEventsAtOrAbove30Pct": 0,
            "minAdverseEquityEur": Decimal("300"), "maxCloseEquityEur": Decimal("301"), "monthEndEquityEur": {},
            "floorGuardEvents": 0, "floorGuardClosed": 0, "floorGuardDeferredClosedMarket": 0,
            "floorGuardDeferredClosedAtReopen": 0, "floorGuardPendingUnresolvedAtEnd": 0,
            "stopFillBeyondStopEur": Decimal("0"), "signalsEmitted": 1, "signalsPositiveScore": 1,
            "signalsMature": 1, "decisions": {"ADMIT": 1}, "excludedSymbols": {}, "gapReserveFinal": {},
        }
        cov = {"complete": True, "perSymbol": {"EURUSD": {"firstUtc": "2025-01-06T00:00:00Z", "lastUtc": "2025-01-13T00:00:00Z"}}}
        rep, _ = ev.compute_report(summ, c_empty, "SYN", {}, {}, {}, ev.parse_utc("2025-01-06T00:00:00Z"),
                                   ev.parse_utc("2025-01-13T00:00:00Z"), cov, {"canonical": True, "overrides": {}})
        self.assertEqual(rep["cycles"]["hard21EligibleClosed"], 0)
        self.assertEqual(rep["cycles"]["terminalReconciledPositions"], 1)

        # W-A6b (m3): AnnualMonetaryBook --no-offer-census fails closed when ticks.bin.gz is missing
        d = Path(tempfile.mkdtemp(prefix="mxm-mai23-wa6b-")); self.addCleanup(shutil.rmtree, d, True)
        mwork = d / "model-input"; (mwork / "h1").mkdir(parents=True)
        (mwork / "terms.json").write_text(json.dumps(custody_terms()))
        (mwork / "h1" / "source.json").write_text(json.dumps({"Series": []}))
        (mwork / "frozen.json").write_text(json.dumps([]))
        (mwork / "coverage.json").write_text(json.dumps([]))
        t0_ms = ev.parse_utc("2025-01-06T00:00:00Z")
        (mwork / "manifest.json").write_text(json.dumps({
            "Study": "OWNER_ANNUAL_CONDITIONAL_MONETARY_PREFIX_1",
            "From": t0_ms, "Until": t0_ms + ev.DAY, "DeclaredAt": t0_ms + ev.DAY,
            "SourceSha256": "a" * 64, "RegistrationSha256": "b" * 64,
            "H1": "h1/source.json", "H1Sha256": ev.sha256_file(mwork / "h1" / "source.json"),
            "Symbols": list(SY), "Ticks": "missing-ticks.bin.gz",
        }))
        dotnet, dll, env = ev.build_amb(d / "build")
        p = subprocess.run([dotnet, str(dll), "--no-offer-census", str(d), str(d / "out")],
                           env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        self.assertNotEqual(p.returncode, 0)
        self.assertIn("NO_OFFER_CENSUS_TICKS_FILE_MISSING", p.stdout.decode(errors="replace"))

    def test_mai25_r3_b1_and_minors_witnesses(self):
        """MAI-25 R3-B1/R3-m1/R3-m2/R3-m3: real UPPERCASE collector coverage schema merged across all chunks, NaN/Inf ints, invalid/empty CSV timestamps, nested list/counters."""
        d = Path(tempfile.mkdtemp(prefix="mxm-mai25-r3-")); self.addCleanup(shutil.rmtree, d, True)
        def wj(name, obj):
            q = d / name; q.parent.mkdir(parents=True, exist_ok=True); q.write_text(json.dumps(obj)); return q
        # [R3-B1] W-R3-B1: exact collector schema {"BID": [...], "ASK": [...]}
        ch1 = {"BID": [[1759276800000, 1759363199999, "VERIFIED_COMPLETE_PAGE"]], "ASK": [[1759276800000, 1759363199999, "VERIFIED_COMPLETE_PAGE"]]}
        ch2 = {"BID": [[1759363200000, 1759449599999, "INCOMPLETE_BUDGET_EXHAUSTED"]], "ASK": [[1759363200000, 1759449599999, "INCOMPLETE_BUDGET_EXHAUSTED"]]}
        plain = d / "plain"
        dst = plain / "bars" / "EURUSD-coverage.json"
        ev._merge_coverage_json_files([wj("c1.json", ch1), wj("c2.json", ch2)], dst)
        m = json.loads(dst.read_text())
        self.assertEqual(set(m.keys()), {"BID", "ASK"})
        self.assertEqual(len(m["BID"]), 2); self.assertEqual(len(m["ASK"]), 2)
        self.assertEqual(m["BID"][1][2], "INCOMPLETE_BUDGET_EXHAUSTED")
        (plain / "collection-status.json").write_text(json.dumps({"complete": True}))
        with self.assertRaises(SystemExit) as cm:
            ev.d1_completeness(plain, ["EURUSD"])
        self.assertEqual(str(cm.exception), "MXM_WAVE2_D1_UNVERIFIED_LEAVES")
        # all-verified UPPERCASE merge passes d1_completeness
        ch2ok = {"BID": [[1759363200000, 1759449599999, "VERIFIED_COMPLETE_PAGE"]], "ASK": [[1759363200000, 1759449599999, "PROVIDER_NO_QUOTES"]]}
        ev._merge_coverage_json_files([wj("c1.json", ch1), wj("c2ok.json", ch2ok)], dst)
        self.assertTrue(ev.d1_completeness(plain, ["EURUSD"])["complete"])
        # d1_completeness rejects missing side
        dst.write_text(json.dumps({"BID": ch1["BID"]}))
        with self.assertRaises(SystemExit) as cm:
            ev.d1_completeness(plain, ["EURUSD"])
        self.assertEqual(str(cm.exception), "MXM_WAVE2_D1_COVERAGE_SCHEMA_INVALID:EURUSD")
        # unknown list key differing across chunks fails closed
        with self.assertRaises(SystemExit) as cm:
            ev._merge_coverage_json_files([wj("u1.json", dict(ch1, extra=[1])), wj("u2.json", dict(ch2ok, extra=[2]))], d / "u.json")
        self.assertEqual(str(cm.exception), "MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
        # [R3-m3] nested side dict: lists concatenated, counters validated
        n1 = {"BID": {"leaves": [[1, 2, "VERIFIED_COMPLETE_PAGE"]], "ticks": 3}, "ASK": {"leaves": [[1, 2, "VERIFIED_COMPLETE_PAGE"]], "ticks": 4}}
        n2 = {"BID": {"leaves": [[3, 4, "INCOMPLETE_BUDGET_EXHAUSTED"]], "ticks": 5}, "ASK": {"leaves": [[3, 4, "VERIFIED_COMPLETE_PAGE"]], "ticks": 6}}
        ev._merge_coverage_json_files([wj("n1.json", n1), wj("n2.json", n2)], d / "n.json")
        nm = json.loads((d / "n.json").read_text())
        self.assertEqual(len(nm["BID"]["leaves"]), 2); self.assertEqual(nm["BID"]["ticks"], 8); self.assertEqual(nm["ASK"]["ticks"], 10)
        for bad in (True, "7"):
            nb1 = json.loads(json.dumps(n1)); nb2 = json.loads(json.dumps(n2))
            nb1["BID"]["ticks"] = bad; nb2["BID"]["ticks"] = bad
            with self.assertRaises(SystemExit) as cm:
                ev._merge_coverage_json_files([wj("nb1.json", nb1), wj("nb2.json", nb2)], d / "nb.json")
            self.assertEqual(str(cm.exception), "MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
        with self.assertRaises(SystemExit) as cm:
            ev._merge_coverage_json_files([wj("t1.json", {"BID": ch1["BID"], "ASK": ch1["ASK"], "ticks": True}), wj("t2.json", {"BID": ch2ok["BID"], "ASK": ch2ok["ASK"], "ticks": True})], d / "t.json")
        self.assertEqual(str(cm.exception), "MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
        # [R3-m1] _req_int rejects NaN/Inf floats fail-closed
        base_book = {
            "Name": "ECONOMIC_MANAGEMENT", "CompleteEpisodes": 10, "ModelClosedNetEur": "5.00",
            "MaximumSampledDrawdown": "0.05", "ModelCashEur": "305.00",
            "ModelLiquidationEquityEur": "305.00", "PartialCloseFills": 0,
            "OpenPositions": 0, "PendingIntents": 0, "ByInstrument": [],
        }
        for badv in (float("nan"), float("inf"), float("-inf")):
            with self.assertRaises(SystemExit) as cm:
                ev.compare_amb_paired_summaries({"Books": [dict(base_book, CompleteEpisodes=badv)]}, {"Books": [base_book]})
            self.assertIn("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID", str(cm.exception))
            self.assertIn("CompleteEpisodes", str(cm.exception))
        # [R3-m2] CSV: non-numeric timestamp and empty CSV fail closed
        c = d / "bad.csv"
        c.write_text("open_ms,o\nabc,1\n")
        with self.assertRaises(SystemExit) as cm:
            ev._validate_csv_bar_bounds(c, 0, 10**15)
        self.assertTrue(str(cm.exception).startswith("MXM_WAVE2_OOS_CHUNK_BAR_TIMESTAMP_INVALID:"))
        c.write_text("open_ms,o\n")
        with self.assertRaises(SystemExit) as cm:
            ev._validate_csv_bar_bounds(c, 0, 10**15)
        self.assertTrue(str(cm.exception).startswith("MXM_WAVE2_OOS_CHUNK_BAR_CSV_EMPTY:"))

    def test_mai24_r2_m1_m2_and_minors_witnesses(self):
        """MAI-24 R2-M1/R2-M2/R2-m1/R2-m2: D2 incomplete leaf in AMB fails closed, _merge_coverage_json_files enforces strict schema homogeneity, bool/non-numeric AMB fields fail closed, and single-chunk D1 bar bounds enforced."""
        from research.custody import seal_new, unseal_new
        from research.custody_new import derive_recipient
        d = Path(tempfile.mkdtemp(prefix="mxm-mai24-r2-")); self.addCleanup(shutil.rmtree, d, True)
        s0, s1 = ev.OOS_START_MS, ev.OOS_START_MS + 5 * ev.DAY

        # [R2-M1] B4-R2-ATTACK-d2-incomplete-leaf-in-amb: D2 collection with 1 valid leaf + 1 INCOMPLETE_BUDGET_EXHAUSTED leaf MUST fail closed in prepare_amb_work_dir
        plain_d2 = d / "plain-d2"
        (plain_d2 / "ticks").mkdir(parents=True)
        (plain_d2 / "h1").mkdir(parents=True)
        (plain_d2 / "h1" / "source.json").write_text(json.dumps({"Series": []}))
        (plain_d2 / "frozen.json").write_text(json.dumps([]))
        (plain_d2 / "terms.json").write_text(json.dumps(custody_terms()))
        for sym in SY:
            dig = ev.hashlib.sha256(sym.encode()).hexdigest()
            pxi = int(Decimal(SPEC[sym][0]) * ev.PRICE_SCALE)
            (plain_d2 / "ticks" / f"{dig}-bid-full-session.ticks").write_bytes(ev.D2_TICK.pack(s0 + 1000, pxi))
            (plain_d2 / "ticks" / f"{dig}-ask-full-session.ticks").write_bytes(ev.D2_TICK.pack(s0 + 1000, pxi + 10))
            leaves = [[s0, s0 + ev.DAY - 1, "VERIFIED_COMPLETE_PAGE"],
                      [s0 + ev.DAY, s1 - 1, "INCOMPLETE_BUDGET_EXHAUSTED" if sym == "EURUSD" else "VERIFIED_COMPLETE_PAGE"]]
            (plain_d2 / "ticks" / f"{dig}-bid-full-session.coverage").write_text(json.dumps(leaves))
            (plain_d2 / "ticks" / f"{dig}-ask-full-session.coverage").write_text(json.dumps([[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]]))
        with self.assertRaises(SystemExit) as cm_r2m1:
            ev.prepare_amb_work_dir(plain_d2, d / "amb-w", s0, s1, list(SY))
        self.assertEqual(str(cm_r2m1.exception), "MXM_WAVE2_D2_INCOMPLETE_COVERAGE_LEAVES:EURUSD")

        # [R2-M2] _merge_coverage_json_files strict schema homogeneity attacks
        def write_cov(name, obj):
            p = d / name
            p.write_text(json.dumps(obj))
            return p
        # B3-ATTACK-missing-ask-in-ch2
        p1 = write_cov("c1.json", {"bid": [[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]]})
        p2 = write_cov("c2_missing_ask.json", {"bid": [[s1, s1 + ev.DAY - 1, "VERIFIED_COMPLETE_PAGE"]]})
        with self.assertRaises(SystemExit) as cm_a1:
            ev._merge_coverage_json_files([p1, p2], d / "m1.json")
        self.assertEqual(str(cm_a1.exception), "MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
        # B3-ATTACK-mixed-side-type (list vs dict)
        p3 = write_cov("c2_mixed.json", {"bid": [[s1, s1 + ev.DAY - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": {"ticks": 1}})
        with self.assertRaises(SystemExit) as cm_a2:
            ev._merge_coverage_json_files([p1, p3], d / "m2.json")
        self.assertEqual(str(cm_a2.exception), "MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
        # B3-ATTACK-extra-leaves-in-ch2
        p4 = write_cov("c2_extra.json", {"bid": [[s1, s1 + ev.DAY - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[s1, s1 + ev.DAY - 1, "VERIFIED_COMPLETE_PAGE"]], "leaves": [[s1, s1 + ev.DAY - 1, "INCOMPLETE_BUDGET_EXHAUSTED"]]})
        with self.assertRaises(SystemExit) as cm_a3:
            ev._merge_coverage_json_files([p1, p4], d / "m3.json")
        self.assertEqual(str(cm_a3.exception), "MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")

        # [R2-m1] compare_amb_paired_summaries rejects bool & non-numeric values fail-closed (SystemExit)
        base_book = {
            "Name": "ECONOMIC_MANAGEMENT", "CompleteEpisodes": 10, "ModelClosedNetEur": "5.00",
            "MaximumSampledDrawdown": "0.05", "ModelCashEur": "305.00",
            "ModelLiquidationEquityEur": "305.00", "PartialCloseFills": 0,
            "OpenPositions": 0, "PendingIntents": 0, "ByInstrument": [],
        }
        bool_book = dict(base_book, CompleteEpisodes=True)
        with self.assertRaises(SystemExit) as cm_b:
            ev.compare_amb_paired_summaries({"Books": [bool_book]}, {"Books": [base_book]})
        self.assertIn("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID", str(cm_b.exception))
        nan_book = dict(base_book, ModelClosedNetEur="not-a-number")
        with self.assertRaises(SystemExit) as cm_n:
            ev.compare_amb_paired_summaries({"Books": [nan_book]}, {"Books": [base_book]})
        self.assertIn("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID", str(cm_n.exception))

        # [R2-m2] Single-chunk D1 bar with open_ms == endMs fails closed
        key = test_key()
        pub, _ = derive_recipient(key)
        art = d / "single-d1-oob"
        sdir = art / "sealed"; sdir.mkdir(parents=True)
        fmeta = {}
        rid = "50000001"
        def add(rel, data: bytes):
            blob = seal_new(data, pub, rid)
            sn = rel.replace("/", "__") + ".sealed"
            (sdir / sn).write_bytes(blob)
            fmeta[rel] = {"plainSha256": ev.hashlib.sha256(data).hexdigest(), "plainBytes": len(data),
                          "sealed": "sealed/" + sn, "sealedSha256": ev.hashlib.sha256(blob).hexdigest()}
        cplan = {"mode": "h1_m5_bid_ask", "symbols": list(SY), "startMs": s0, "endMs": s1, "readOnly": True}
        st = {"complete": True, "plan": cplan, "windowUtc": [ev.iso(s0), ev.iso(s1)]}
        add("collection-status.json", json.dumps(st).encode())
        add("contract_specs.json", json.dumps({"schema": "mxm.wave2.contract-specs.v1", "symbols": []}).encode())
        for sym in SY:
            px = Decimal(SPEC[sym][0])
            bms = s1 if sym == "EURUSD" else s0  # open_ms == endMs (out of [startMs, endMs)!)
            txt = f"open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n{bms},{px},{px},{px},{px},{px},{px},{px},{px},1,1\n"
            add(f"bars/{sym}-H1.csv", txt.encode())
            add(f"bars/{sym}-M5.csv", txt.encode())
            add(f"bars/{sym}-coverage.json", json.dumps({"bid": [[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[s0, s1 - 1, "VERIFIED_COMPLETE_PAGE"]]}).encode())
        (art / "manifest.json").write_text(json.dumps({"sealed": True, "runId": rid, "files": fmeta, "status": st}))
        with open(art / "SHA256SUMS", "w") as f:
            for p in sorted(art.rglob("*")):
                if p.is_file() and p.name != "SHA256SUMS":
                    f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(art).as_posix()}\n")
        oos_plan = {"engine": "clean_slate_mhtsr", "window": "oos_2025_2026_present",
                    "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2025-10-06"}}
        with self.assertRaises(SystemExit) as cm_oob:
            ev.stage_collections([(art, rid, None)], d / "w-oob", unseal_new, key, oos_plan)
        self.assertEqual(str(cm_oob.exception), "MXM_WAVE2_OOS_CHUNK_BAR_OUT_OF_BOUNDS")


    def test_mc25_unified_multi_chunk_artifact_compat_and_fail_closed(self):
        """R1-B1: unified mxm-broker-readonly-collection multi-chunk layout (chunk-000/, chunk-001/, chunk-manifest.json) is verified & staged end-to-end."""
        from research.custody import seal_new, unseal_new
        from research.custody_new import derive_recipient

        key = test_key()
        pub, _ = derive_recipient(key)
        d = Path(tempfile.mkdtemp(prefix="mc25-unified-"))
        self.addCleanup(shutil.rmtree, d, True)
        s0 = ev.OOS_START_MS
        s1 = s0 + 5 * ev.DAY
        s2 = s0 + 10 * ev.DAY
        oos_plan = {
            "engine": "clean_slate_mhtsr",
            "window": "oos_2025_2026_present",
            "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2025-10-11"},
        }

        def build_unified(name: str, rid: str, mode: str, windows: list[tuple[int, int]]):
            art = d / name
            art.mkdir(parents=True)
            chunk_entries = []
            for idx, (c_start, c_end) in enumerate(windows):
                dname = f"chunk-{idx:03d}"
                cdir = art / dname
                sdir = cdir / "cipher"
                sdir.mkdir(parents=True)
                files_meta = {}
                def add_file(rel: str, data: bytes):
                    blob = seal_new(data, pub, rid)
                    sname = rel.replace("/", "__") + ".sealed"
                    (sdir / sname).write_bytes(blob)
                    files_meta[rel] = {
                        "plainSha256": ev.hashlib.sha256(data).hexdigest(),
                        "plainBytes": len(data),
                        "sealed": "cipher/" + sname,
                        "sealedSha256": ev.hashlib.sha256(blob).hexdigest(),
                    }
                cplan = {"mode": mode, "symbols": list(SY), "startMs": c_start, "endMs": c_end, "readOnly": True}
                st = {"complete": True, "plan": cplan, "windowUtc": [ev.iso(c_start), ev.iso(c_end)]}
                add_file("collection-status.json", json.dumps(st).encode())
                add_file("contract_specs.json", json.dumps({"schema": "mxm.wave2.contract-specs.v1", "symbols": []}).encode())
                for sym in SY:
                    px = Decimal(SPEC[sym][0])
                    if mode == "h1_m5_bid_ask":
                        h1_txt = f"open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n{c_start},{px},{px},{px},{px},{px},{px},{px},{px},1,1\n"
                        add_file(f"bars/{sym}-H1.csv", h1_txt.encode())
                        add_file(f"bars/{sym}-M5.csv", h1_txt.encode())
                        add_file(f"bars/{sym}-coverage.json", json.dumps({"bid": [[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]}).encode())
                    else:
                        dig = ev.hashlib.sha256(sym.encode()).hexdigest()
                        pxi = int(px * ev.PRICE_SCALE)
                        add_file(f"ticks/{dig}-bid-full-session.ticks", ev.D2_TICK.pack(c_start + 1000, pxi))
                        add_file(f"ticks/{dig}-ask-full-session.ticks", ev.D2_TICK.pack(c_start + 1000, pxi + 10))
                        add_file(f"ticks/{dig}-bid-full-session.coverage", json.dumps([[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]).encode())
                        add_file(f"ticks/{dig}-ask-full-session.coverage", json.dumps([[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]).encode())
                (cdir / "manifest.json").write_text(json.dumps({"sealed": True, "runId": rid, "files": files_meta, "status": st}))
                with open(cdir / "SHA256SUMS", "w") as f:
                    for p in sorted(cdir.rglob("*")):
                        if p.is_file() and p.name != "SHA256SUMS":
                            f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(cdir).as_posix()}\n")
                chunk_entries.append({"chunkIndex": idx, "startUtc": ev.iso(c_start), "endUtc": ev.iso(c_end), "dir": dname})
            cm = {
                "lane": "D1_bars_H1_M5" if mode == "h1_m5_bid_ask" else "D2_full_session_ticks",
                "mode": mode, "symbols": list(SY), "tokenLane": "primary_readonly",
                "readOnly": True, "orderExecutionAllowed": False, "chunks": chunk_entries,
            }
            (art / "chunk-manifest.json").write_text(json.dumps(cm, indent=2) + "\n")
            with open(art / "SHA256SUMS", "w") as f:
                for p in sorted(art.rglob("*")):
                    if p.is_file() and p.relative_to(art).as_posix() != "SHA256SUMS":
                        f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(art).as_posix()}\n")
            return art

        # D1 unified 2-chunk PASS
        a_d1 = build_unified("u-d1", "50000001", "h1_m5_bid_ask", [(s0, s1), (s1, s2)])
        w_d1 = d / "w-d1"
        w_d1.mkdir()
        prov_d1 = ev.stage_collection(a_d1, w_d1, "50000001", unseal_new, key, plan=oos_plan)
        self.assertEqual(prov_d1["chunkCount"], 2)
        self.assertEqual(len((w_d1 / "plain" / "bars" / "EURUSD-H1.csv").read_text().strip().splitlines()), 3)

        # D2 unified 2-chunk PASS
        a_d2 = build_unified("u-d2", "50000002", "full_session_ticks", [(s0, s1), (s1, s2)])
        w_d2 = d / "w-d2"
        w_d2.mkdir()
        prov_d2 = ev.stage_collection(a_d2, w_d2, "50000002", unseal_new, key, plan=oos_plan)
        self.assertEqual(prov_d2["chunkCount"], 2)

        # Gap inside unified multi-chunk FAIL
        a_gap = build_unified("u-gap", "50000003", "h1_m5_bid_ask", [(s0, s1 - ev.DAY), (s1, s2)])
        with self.assertRaises(SystemExit) as cm_gap:
            ev.stage_collection(a_gap, d / "w-gap", "50000003", unseal_new, key, plan=oos_plan)
        self.assertEqual(str(cm_gap.exception), "MXM_WAVE2_OOS_CHUNK_GAP")


    def test_val5_custody_eval_emits_full_mc30_mc31_w4a_w4b_telemetry(self):
        """Val 5 R2: verify Wave2Eval + mxm_wave2_custody_eval emit MFE DD, R1-B1 CleanSlateFitness, R1-M2 honest gates, R1-M3 DynamicUniverse, ShadowReplay, CrossMarket, R1-m2 MD/horizon."""
        out = self.tmp / "out-val5"
        work = self.tmp / "work-val5"
        work.mkdir(exist_ok=True)
        rc = self._evaluate(out, ["--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"], work=work)
        self.assertEqual(rc, 0)
        rep = json.loads((out / "wave2_custody_evaluation.json").read_text())
        md = (out / "wave2_custody_evaluation.md").read_text()
        self.assertEqual(rep["status"], "EVALUATED")
        self.assertEqual(rep["economicStatus"], "UNDEMONSTRATED")
        # Track A PR-A1 (A4): peak exclusively on the exact simultaneous path; non-simultaneous MFE no longer inflates it.
        self.assertFalse(rep["drawdown"]["intrabarMfePeakObserved"])
        self.assertIsNotNone(rep["drawdown"]["maxFavorableEquityEur"])
        self.assertGreaterEqual(Decimal(str(rep["drawdown"]["maxFavorableEquityEur"])),
                                Decimal(str(rep["capital"]["maxCloseEquityEur"])))
        self.assertIn("DD_A exact simultaneous", rep["drawdown"]["basis"])
        dual = rep["drawdown"]["dualCertification"]
        self.assertEqual(dual["ddInvariantViolations"], 0)
        self.assertLessEqual(Decimal(str(dual["ddExactSimultaneousMax"])), Decimal(str(dual["ddConservativeEnvelopeMax"])))
        self.assertFalse(dual["shadowCalibratorFeedEnabled"])
        self.assertEqual(dual["shadowRlsRejectedUpdates"], 0)
        self.assertIn("Max continuous DD (M5 dual: DD_B envelope, peak on DD_A exact path)", md)
        self.assertIn("Effective horizon (trading days / meets >=12m OWNER)", md)
        self.assertIn("effectiveTradingDays", rep["window"])
        self.assertIn("meets12MonthEffectiveHorizon", rep["window"])
        self.assertFalse(rep["window"]["meets12MonthEffectiveHorizon"])  # short synthetic window < 12m
        # R1-B1 CleanSlateFitnessEvaluator excludes synthetic terminal exits & aligns with OWNER weekly HARD21 gate
        fit = rep["cleanSlateFitness"]
        self.assertIsInstance(fit, dict)
        self.assertTrue(fit["excludesSyntheticTerminalExits"])
        self.assertEqual(fit["hard21EligibleTrades"], rep["cycles"]["hard21EligibleClosed"])
        self.assertEqual(fit["ownerHard21WeeklyGatePassed"], rep["hard21"]["all_eligible_weeks_ge_21"])
        self.assertEqual(fit["effectiveSearchEligible"], bool(fit["searchEligible"]) and bool(rep["hard21"]["all_eligible_weeks_ge_21"]))
        # SEM-B2: canonical CleanSlateFitnessReceipt weekly HARD21 fields present, obsolete gap/window fields removed
        for k in ("completeRoundTrips", "excludedNonCompleteEntries", "eligibleWeeksCount",
                  "ineligibleWeeksCount", "eligibleWeeksMeetingHard21", "minEligibleWeekRoundTrips",
                  "hard21AllEligibleWeeksMet", "positiveWeekRecurrence"):
            self.assertIn(k, fit)
        for obsolete in ("maxInterTradeGapDays", "activeWindowRecurrence", "positiveWindowRecurrence"):
            self.assertNotIn(obsolete, fit)
        md_txt = (out / "wave2_custody_evaluation.md").read_text()
        self.assertIn("hard21Weeks / minWeekTrips / posWeekRec", md_txt)
        # R1-M3 DynamicUniverseEligibilityEngine
        dyn = rep["dynamicUniverse"]
        self.assertIsInstance(dyn, dict)
        self.assertIsInstance(dyn["atTradeStart"], dict)
        self.assertIsInstance(dyn["atEndOfWindow"], dict)
        self.assertTrue(dyn["atTradeStart"]["accountStateValid"])
        self.assertGreater(dyn["atTradeStart"]["totalAssessed"], 0)
        self.assertGreater(dyn["atEndOfWindow"]["totalAssessed"], 0)
        # MC-31 ShadowCounterfactualReplay & CrossMarketIntelligenceEngine
        sh = rep["shadowReplay"]
        self.assertIsInstance(sh, dict)
        self.assertGreater(sh["enqueuedEpisodes"], 0)
        self.assertGreater(sh["maturedEpisodes"], 0)
        self.assertLessEqual(sh["pendingEpisodes"], sh["maxPendingEpisodes"])
        self.assertTrue(sh["weightsFinite"])
        cm = rep["crossMarket"]
        self.assertIsInstance(cm, dict)
        self.assertTrue(cm["isActive"])
        self.assertGreater(cm["activeSymbols"], 0)
        # R1-M2: honest separation activeDecisionGates vs passiveTelemetryObservers (no misleading coreFeaturesActive)
        self.assertNotIn("coreFeaturesActive", rep)
        adg = rep["activeDecisionGates"]
        pto = rep["passiveTelemetryObservers"]
        self.assertIsInstance(adg, dict)
        self.assertIsInstance(pto, dict)
        for k in ("observeIntrabarFloatingPeak", "minimumCommissionPerSide", "useCalendarRolloverSwap",
                  "includeCausalSwapInSignalCostBps", "usePortfolioCandidateRanking", "crossMarketCorrelationInRanking"):
            self.assertTrue(adg[k], f"activeDecisionGates[{k}] must be True")
        self.assertEqual(pto["dynamicUniverseEligibilityEngine"], "DIAGNOSTIC_SNAPSHOT_ONLY")
        self.assertEqual(pto["shadowCounterfactualReplay"], "PASSIVE_COUNTERFACTUAL_TELEMETRY")

    def test_val5_r1_m1_no_pre_entry_or_stale_bar_mfe_phantom_peak(self):
        """R1-M1 (Witness W-M1): a position entered at +15m must NEVER be marked on a pre-entry/stale M5 bar."""
        d = self.tmp / "r1-m1-wm1"
        d.mkdir(exist_ok=True)
        h1_p, m5_p, terms_p, cfg_p, out_p = d / "h1.csv", d / "m5.csv", d / "terms.json", d / "cfg.json", d / "out"
        # Minimal 2-symbol fixture (EURUSD + USDJPY) with 150 H1 bars trending smoothly up on EURUSD,
        # a huge pre-entry spike on EURUSD's 05:55 M5 bar before EURUSD's first post-decision M5 bar at 06:15,
        # while USDJPY ticks at 06:05 (triggering ProcessM5Window at c=06:05 <= EntryMs=06:15).
        base = 1_735_689_600_000  # 2025-01-01T00:00:00Z
        H, M5 = 3_600_000, 300_000
        trade_from = base + 140 * H
        end_ms = base + 145 * H
        h1_rows = ["symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"]
        m5_rows = ["symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"]
        for i in range(145):
            t = base + i * H
            px = Decimal("1.1000") + Decimal("0.0002") * i
            h1_rows.append(f"EURUSD,{t},{px},{px+Decimal('0.0002')},{px-Decimal('0.0001')},{px},{px+Decimal('0.0001')},{px+Decimal('0.0003')},{px},{px+Decimal('0.0001')}")
            h1_rows.append(f"USDJPY,{t},150.00,150.02,149.98,150.00,150.01,150.03,149.99,150.01")
            if i == 139:
                # 05:55 pre-entry M5 bar on EURUSD with huge BidH spike (1.4000)
                t5 = t + 11 * M5
                m5_rows.append(f"EURUSD,{t5},{px},1.4000,{px-Decimal('0.0001')},{px},{px+Decimal('0.0001')},1.4001,{px},{px+Decimal('0.0001')}")
                m5_rows.append(f"USDJPY,{t5},150.00,150.01,149.99,150.00,150.01,150.02,150.00,150.01")
            elif i == 140:
                # USDJPY ticks at 06:00 (c=06:05) while EURUSD doesn't open until 06:15 (EntryMs=06:15)
                m5_rows.append(f"USDJPY,{t},150.00,150.01,149.99,150.00,150.01,150.02,150.00,150.01")
                t_eur = t + 3 * M5  # 06:15
                m5_rows.append(f"EURUSD,{t_eur},{px},{px+Decimal('0.0001')},{px-Decimal('0.0001')},{px},{px+Decimal('0.0001')},{px+Decimal('0.0002')},{px},{px+Decimal('0.0001')}")
                m5_rows.append(f"EURUSD,{t_eur+M5},{px},{px+Decimal('0.0001')},{px-Decimal('0.0001')},{px},{px+Decimal('0.0001')},{px+Decimal('0.0002')},{px},{px+Decimal('0.0001')}")
            elif i > 140:
                m5_rows.append(f"EURUSD,{t},{px},{px+Decimal('0.0001')},{px-Decimal('0.0001')},{px},{px+Decimal('0.0001')},{px+Decimal('0.0002')},{px},{px+Decimal('0.0001')}")
                m5_rows.append(f"USDJPY,{t},150.00,150.01,149.99,150.00,150.01,150.02,150.00,150.01")
        h1_p.write_text("\n".join(h1_rows) + "\n")
        m5_p.write_text("\n".join(m5_rows) + "\n")
        # Reuse normalized terms from setUpClass self.terms for EURUSD and USDJPY
        base_terms = json.loads(self.terms.read_text())
        sub_terms = {"schema": base_terms["schema"], "symbols": [s for s in base_terms["symbols"] if s["symbol"] in ("EURUSD", "USDJPY")]}
        terms_p.write_text(json.dumps(sub_terms))
        cfg_p.write_text(json.dumps({
            "initialCapitalEur": 300.0, "nonCanonical": True, "slippageBpsPerSide": 0.5,
            "requireMature": False, "tradeFromMs": trade_from, "endMs": end_ms,
            "dataLabel": "SYNTHETIC_WM1_WITNESS", "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True,
        }))
        p = subprocess.run([self.dotnet, str(self.dll), "--h1", str(h1_p), "--m5", str(m5_p),
                            "--terms", str(terms_p), "--config", str(cfg_p), "--out", str(out_p)],
                           env=self.env, capture_output=True, text=True)
        self.assertIn(p.returncode, (0, 3), p.stdout + p.stderr)
        summ = json.loads((out_p / "native_summary.json").read_text())
        # Witness W-M1 assertion: ZERO phantom 561 EUR peak from 05:55 stale bar, ZERO false FloorGuard!
        self.assertLess(Decimal(str(summ["maxFavorableEquityEur"])), Decimal("350"))
        self.assertEqual(summ["floorGuardEvents"], 0)
        self.assertLess(Decimal(str(summ["maxContinuousDrawdownFraction"])), Decimal("0.10"))

    def test_decouple_readonly_collector_contract_terms_and_eval_fail_closed(self):
        from research.custody import unseal_new
        from research.guard import CaptureContractError

        # 1) D1 partial terms (expected_margin returns None for XAUUSD): historical collection succeeds, zero fabrication
        class PartialMarginBroker(FakeBroker):
            def expected_margin(self, sid, volume):
                if SY[sid - 1] == "XAUUSD":
                    return None
                return super().expected_margin(sid, volume)

        s0 = ev.OOS_START_MS
        synth_recs = gen_records(days=3, symbols=SY, start=s0)
        PartialMarginBroker.RECS = synth_recs
        plan_d1 = {"mode": "h1_m5_bid_ask", "symbols": list(SY),
                   "startMs": s0, "endMs": s0 + 3 * DAY, "readOnly": True}
        out_partial = self.tmp / "coll-decouple-d1-partial"
        rc, key = self._collector(out_partial, PartialMarginBroker, plan_d1)
        self.assertEqual(rc, 0)
        self.assertFalse((out_partial / "plain").exists())
        chk = subprocess.run(["sha256sum", "-c", "SHA256SUMS"], cwd=str(out_partial), capture_output=True)
        self.assertEqual(chk.returncode, 0, chk.stdout)

        def unseal_bundle(coll_dir, priv_key):
            man = json.loads((coll_dir / "manifest.json").read_text())
            plain = coll_dir / "_unsealed_check"
            plain.mkdir(parents=True, exist_ok=True)
            for rel, meta in man["files"].items():
                dst = plain / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                dst.write_bytes(unseal_new((coll_dir / meta["sealed"]).read_bytes(), priv_key, "987654321"))
            return plain

        plain_partial = unseal_bundle(out_partial, key)
        specs_partial = json.loads((plain_partial / "contract_specs.json").read_text())
        st_partial = json.loads((plain_partial / "collection-status.json").read_text())
        self.assertTrue(st_partial["complete"])
        self.assertEqual(specs_partial["termsStatus"], "TERMS_INCOMPLETE")
        self.assertFalse(specs_partial["termsComplete"])
        self.assertEqual(specs_partial["capturedSymbols"], [s for s in SY if s != "XAUUSD"])
        self.assertEqual(specs_partial["incompleteSymbols"], ["XAUUSD"])
        self.assertEqual(st_partial["contractSpecs"]["termsStatus"], "TERMS_INCOMPLETE")
        by_sym = {r["symbol"]: r for r in specs_partial["symbols"]}
        self.assertEqual(by_sym["EURUSD"]["status"], "CAPTURED")
        self.assertEqual(by_sym["XAUUSD"]["status"], "TERMS_INCOMPLETE")
        self.assertIsNone(by_sym["XAUUSD"]["expectedMarginAtMinVolume"])  # zero fabricated margin
        self.assertIn("expectedMarginAtMinVolume", by_sym["XAUUSD"]["missingFields"])
        for sym in ("EURUSD", "XAUUSD"):
            self.assertTrue((plain_partial / "bars" / f"{sym}-H1.csv").is_file())
            self.assertTrue((plain_partial / "bars" / f"{sym}-M5.csv").is_file())
            self.assertTrue((plain_partial / "gaps" / f"{sym}-D4.json").is_file())
            self.assertTrue((plain_partial / "bars" / f"{sym}-coverage.json").is_file())

        # Evaluator MUST remain 100% fail-closed on TERMS_INCOMPLETE
        with self.assertRaises(SystemExit) as cm_inc:
            ev.normalize_terms(specs_partial, list(SY))
        self.assertEqual(str(cm_inc.exception), "MXM_WAVE2_TERMS_NOT_VERIFIED:TERMS_INCOMPLETE")

        eval_out = self.tmp / "eval-decouple-partial-fail-closed"
        eval_plan = {
            "engine": "clean_slate_mhtsr",
            "window": "oos_2025_2026_present",
            "source": {
                "kind": "NEW_D1_D4_COLLECTION",
                "startUtc": col.iso(s0),
                "endUtc": col.iso(s0 + 3 * DAY),
            },
        }
        with mock.patch.dict(os.environ, {"MXM_WAVE2_PLAN": json.dumps(eval_plan)}):
            with self.assertRaises(SystemExit) as cm_eval:
                ev.main(["evaluate", "--allow-captured-terms-for-sensitivity", "--plain", str(plain_partial), "--out", str(eval_out),
                         "--warmup-days", "1", "--non-canonical"])
        self.assertNotEqual(cm_eval.exception.code, 0)
        eval_st = json.loads((eval_out / "status.json").read_text())
        self.assertEqual(eval_st["status"], "FAILED_CLOSED")
        self.assertEqual(eval_st["code"], "TERMS_NOT_VERIFIED:TERMS_INCOMPLETE")

        # 2) D2 full_session_ticks with expected_margin raising CaptureContractError: ticks still collected cleanly
        class MarginErrBroker(FakeBroker):
            def expected_margin(self, sid, volume):
                raise CaptureContractError("EXPECTED_MARGIN_UNAVAILABLE")

        MarginErrBroker.RECS = synth_recs
        plan_d2 = {"mode": "full_session_ticks", "symbols": ["EURUSD"],
                   "startMs": s0, "endMs": s0 + 2 * DAY, "readOnly": True}
        out_d2 = self.tmp / "coll-decouple-d2-margin-err"
        rc_d2, key_d2 = self._collector(out_d2, MarginErrBroker, plan_d2)
        self.assertEqual(rc_d2, 0)
        plain_d2 = unseal_bundle(out_d2, key_d2)
        specs_d2 = json.loads((plain_d2 / "contract_specs.json").read_text())
        self.assertEqual(specs_d2["termsStatus"], "TERMS_INCOMPLETE")
        self.assertFalse(specs_d2["termsComplete"])
        self.assertIsNone(specs_d2["symbols"][0]["expectedMarginAtMinVolume"])
        self.assertTrue(any("EXPECTED_MARGIN_UNAVAILABLE" in e["code"] for e in specs_d2["captureErrors"]))
        self.assertTrue(any((plain_d2 / "ticks").glob("*-bid-full-session.ticks")))
        self.assertTrue(any((plain_d2 / "ticks").glob("*-ask-full-session.ticks")))

        # 3) D1 total contract-terms RPC failure (CaptureContractError on symbol_details/assets/trader):
        #    historical bars STILL collected cleanly, zero fabricated terms, TERMS_UNAVAILABLE_AT_CAPTURE recorded
        class TotalTermsFailBroker(FakeBroker):
            def symbol_details(self, ids):
                raise CaptureContractError("SYMBOL_DETAILS_UNAVAILABLE")
            def assets(self):
                raise CaptureContractError("ASSET_LIST_UNAVAILABLE")
            def trader(self):
                raise CaptureContractError("TRADER_UNAVAILABLE")

        TotalTermsFailBroker.RECS = synth_recs
        out_unavail = self.tmp / "coll-decouple-d1-unavail"
        rc_u, key_u = self._collector(out_unavail, TotalTermsFailBroker, plan_d1)
        self.assertEqual(rc_u, 0)
        plain_u = unseal_bundle(out_unavail, key_u)
        specs_u = json.loads((plain_u / "contract_specs.json").read_text())
        self.assertEqual(specs_u["termsStatus"], "TERMS_UNAVAILABLE_AT_CAPTURE")
        self.assertFalse(specs_u["termsComplete"])
        self.assertIsNone(specs_u["account"]["depositAsset"])  # zero fabricated account currency
        self.assertEqual(specs_u["accountMissingFields"], ["depositAsset"])
        self.assertEqual(len(specs_u["captureErrors"]), 3)
        for row in specs_u["symbols"]:
            self.assertEqual(row["status"], "TERMS_UNAVAILABLE_AT_CAPTURE")
            self.assertIsNone(row["quoteAsset"])
        for sym in ("EURUSD", "XAUUSD"):
            self.assertTrue((plain_u / "bars" / f"{sym}-H1.csv").is_file())
            self.assertTrue((plain_u / "bars" / f"{sym}-M5.csv").is_file())

        with self.assertRaises(SystemExit) as cm_unavail:
            ev.normalize_terms(specs_u, list(SY))
        self.assertEqual(str(cm_unavail.exception), "MXM_WAVE2_TERMS_NOT_VERIFIED:TERMS_UNAVAILABLE_AT_CAPTURE")

        # 4) Strict D3 mode (contract_specs) MUST still fail closed when contract terms are incomplete
        plan_d3 = {"mode": "contract_specs", "symbols": ["EURUSD", "XAUUSD"],
                   "startMs": START, "endMs": START + DAY, "readOnly": True}
        out_d3 = self.tmp / "coll-d3-strict-fail"
        rc_d3, _ = self._collector(out_d3, PartialMarginBroker, plan_d3)
        self.assertEqual(rc_d3, 1)
        self.assertEqual(json.loads((out_d3 / "collection-failed.json").read_text())["code"],
                         "MXM_WAVE2_CONTRACT_SPECS_INCOMPLETE")

        # 5) public_code preserves static uppercase CaptureContractError codes and redacts everything else
        self.assertEqual(
            col.public_code(CaptureContractError("TOKEN_INVALID_OR_EXPIRED")),
            "MXM_WAVE2_COLLECTION_FAILED_CaptureContractError:TOKEN_INVALID_OR_EXPIRED",
        )
        self.assertEqual(
            col.public_code(CaptureContractError("secret lowercase broker message")),
            "MXM_WAVE2_COLLECTION_FAILED_CaptureContractError:DETAIL_WITHHELD",
        )
        self.assertEqual(
            col.public_code(RuntimeError("SECRET_TOKEN")),
            "MXM_WAVE2_COLLECTION_FAILED_RuntimeError:DETAIL_WITHHELD",
        )


    def test_leaf_retry_reconnect_per_symbol_isolation_and_auth_code(self):
        from research.ctrader_proto import OpenApiMessages_pb2 as om, OpenApiModelMessages_pb2 as omm
        from research.custody import unseal_new
        from research.guard import CaptureContractError
        from research import owner_readonly_auth

        # 1) Leaf-level retry + reconnect (3x backoff): 2 transient failures then valid page -> succeeds
        class RetryProbeBroker(col.ReadOnlyBroker):
            def __init__(self):
                self.m, self.e = om, omm
                self.decode_side = lambda ticks, a, b: [[a, 110000]]
                self.account = 1
                self.requests = 0
                self.reconnects = 0
                self.calls = 0

            def reconnect(self):
                self.reconnects += 1
                return self.account

            def request(self, q):
                self.calls += 1
                if self.calls == 1:
                    raise OSError("transient_socket_reset")
                if self.calls == 2:
                    return None
                res = om.ProtoOAGetTickDataRes(ctidTraderAccountId=1, hasMore=False)
                res.tickData.add(timestamp=q.fromTimestamp, tick=110000)
                return res

        with mock.patch.object(col, "LEAF_RETRY_BACKOFF_BASE_S", 0.0):
            rb = RetryProbeBroker()
            budget = [10]
            rows, leaves = rb.tick_window(1, omm.BID, START, START + 1000, budget)
            self.assertEqual(rb.reconnects, 2)
            self.assertEqual(rb.calls, 3)
            self.assertEqual(len(rows), 1)
            self.assertEqual(leaves[0][2], "VERIFIED_COMPLETE_PAGE")

            # Exhausting all 3 retries stays strictly fail-closed (NO_RESPONSE not in ACCEPTED_LEAVES)
            class AlwaysFailBroker(RetryProbeBroker):
                def request(self, q):
                    self.calls += 1
                    return None

            afb = AlwaysFailBroker()
            rows_f, leaves_f = afb.tick_window(1, omm.BID, START, START + 1000, [10])
            self.assertEqual(afb.reconnects, col.LEAF_MAX_RETRIES)
            self.assertEqual(afb.calls, col.LEAF_MAX_RETRIES + 1)
            self.assertEqual(rows_f, [])
            self.assertEqual(leaves_f[0][2], "NO_RESPONSE")
            self.assertNotIn(leaves_f[0][2], col.ACCEPTED_LEAVES)

        # 2) Per-symbol failure isolation: EURUSD completes cleanly, XAUUSD fails -> EURUSD preserved, XAUUSD no partial bars
        class PartialSymbolFailBroker(FakeBroker):
            def tick_window(self, sid, side, lo, hi, budget):
                if SY[sid - 1] == "XAUUSD":
                    return [], [[lo, hi, "NO_RESPONSE", 0]]
                return super().tick_window(sid, side, lo, hi, budget)

        PartialSymbolFailBroker.RECS = self.recs
        out_iso = self.tmp / "coll-per-sym-isolation"
        plan_iso = {"mode": "h1_m5_bid_ask", "symbols": ["EURUSD", "XAUUSD"],
                    "startMs": START, "endMs": START + 2 * DAY, "readOnly": True}
        rc_iso, key_iso = self._collector(out_iso, PartialSymbolFailBroker, plan_iso)
        self.assertEqual(rc_iso, 0)
        man_iso = json.loads((out_iso / "manifest.json").read_text())
        self.assertIn("bars/EURUSD-H1.csv", man_iso["files"])
        self.assertNotIn("bars/XAUUSD-H1.csv", man_iso["files"])
        self.assertFalse(man_iso["status"]["complete"])
        self.assertTrue(man_iso["status"]["partialSymbolFailure"])
        self.assertEqual(man_iso["status"]["completedSymbols"], ["EURUSD"])
        self.assertEqual(man_iso["status"]["failedSymbols"], ["XAUUSD"])

        # 3) skipContractSpecs=True skips redundant D3 RPCs on subsequent chunks
        class NoSpecsCallBroker(FakeBroker):
            def symbol_details(self, ids):
                raise AssertionError("symbol_details must not be called when skipContractSpecs=True")

        NoSpecsCallBroker.RECS = self.recs
        out_skip = self.tmp / "coll-skip-specs"
        plan_skip = {"mode": "h1_m5_bid_ask", "symbols": ["EURUSD"],
                     "startMs": START, "endMs": START + 2 * DAY, "readOnly": True, "skipContractSpecs": True}
        rc_skip, _ = self._collector(out_skip, NoSpecsCallBroker, plan_skip)
        self.assertEqual(rc_skip, 0)
        man_skip = json.loads((out_skip / "manifest.json").read_text())
        self.assertTrue(man_skip["status"]["contractSpecs"]["skipped"])
        self.assertNotIn("contract_specs.json", man_skip["files"])

        # 4) Auth: expired token raises safe static CaptureContractError("TOKEN_INVALID_OR_EXPIRED")
        err_res = om.ProtoOAErrorRes(errorCode="CH_ACCESS_TOKEN_INVALID", description="expired")
        with self.assertRaises(CaptureContractError) as cm_auth:
            owner_readonly_auth.read_only_scope_attestation(err_res)
        self.assertEqual(str(cm_auth.exception), "TOKEN_INVALID_OR_EXPIRED")
        self.assertEqual(
            col.public_code(cm_auth.exception),
            "MXM_WAVE2_COLLECTION_FAILED_CaptureContractError:TOKEN_INVALID_OR_EXPIRED",
        )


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
