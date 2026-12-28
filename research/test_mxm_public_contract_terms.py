"""D3b public contract terms: allowlist-only clear output + leak guard (network-free)."""
from __future__ import annotations

import io, json, os, shutil, sys, tempfile, unittest
from contextlib import redirect_stderr
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_public_contract_terms as pct  # noqa: E402
from research import mxm_wave2_readonly_collect as col  # noqa: E402
from research.test_mxm_wave2_hooks import DAY, START, SY, FakeBroker, test_key  # noqa: E402

ACCOUNT_ID = 44556677


class LevBroker(FakeBroker):
    def roster(self):
        r = super().roster()
        self.base_asset_ids = {s: 3 for s in SY}
        return r

    def symbol_details(self, ids):
        out = super().symbol_details(ids)
        for d in out:
            d.leverageId, d.slDistance, d.tpDistance, d.distanceSetIn = 7, 10, 10, 1
        return out

    def dynamic_leverage(self, lid):
        return {"leverageId": lid, "tiers": [{"volumeWire": 1_000_000, "leverageWire": 3000}]}

    def forbidden_public_values(self):
        return [ACCOUNT_ID]


class D3bTest(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-"))

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _run(self, name, fake, mode="public_contract_terms"):
        from research.custody_new import emit_public
        rec = self.tmp / ("rec-" + name)
        emit_public(test_key(), rec, "987654321")
        out = self.tmp / name
        plan = {"mode": mode, "symbols": ["EURUSD", "XAUUSD"], "startMs": START, "endMs": START + DAY, "readOnly": True}
        env = {"MXM_WAVE2_PLAN": json.dumps(plan), "GITHUB_RUN_ID": "987654321", "GITHUB_ACTIONS": "true",
               "RUNNER_TEMP": str(self.tmp)}
        with mock.patch.dict(os.environ, env), mock.patch.object(col, "ReadOnlyBroker", fake), redirect_stderr(io.StringIO()):
            return col.main(["--recipient", str(rec), "--out", str(out)]), out

    def test_d3b_emits_allowlisted_clear_terms_and_keeps_sealed_envelope(self):
        rc, out = self._run("ok", LevBroker)
        self.assertEqual(rc, 0)
        self.assertTrue((out / "sealed" / "contract_specs.json.sealed").is_file())
        doc = json.loads((out / pct.PUBLIC_TERMS_FILE).read_text())
        pct.validate_public_terms(doc, [ACCOUNT_ID])
        row = doc["symbols"][0]
        self.assertEqual(row["slDistance"], 10)
        self.assertEqual(row["baseAsset"], "EUR")
        self.assertEqual(row["dynamicLeverageTiers"], [{"volume": 1_000_000, "leverage": 3000}])
        self.assertEqual(doc["marginAsset"], "EUR")
        self.assertIn(pct.PUBLIC_TERMS_FILE, (out / "SHA256SUMS").read_text())
        self.assertEqual(pct.check_tree(out), 0)

    def test_d3_lane_unchanged_writes_no_clear_file(self):
        rc, out = self._run("d3", LevBroker, mode="contract_specs")
        self.assertEqual(rc, 0)
        self.assertFalse((out / "public").exists())

    def test_guard_rejects_unknown_keys_tokens_and_account_ids(self):
        base = pct.build_public_terms({"symbols": [{"symbol": "EURUSD", "symbolId": 1, "minVolume": 100000}]})
        pct.validate_public_terms(base)
        bad = [dict(base, ctidTraderAccountId=1),
               dict(base, symbols=[dict(base["symbols"][0], balance=5)]),
               dict(base, symbols=[dict(base["symbols"][0], minCommissionAsset="eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijk")]),
               dict(base, symbols=[dict(base["symbols"][0], minCommissionAsset="A1b2C3d4E5f6G7h8I9j0K1l2M3")]),
               dict(base, symbols=[dict(base["symbols"][0], maxExposure=ACCOUNT_ID)])]
        for b in bad:
            with self.assertRaises(pct.PublicTermsLeak):
                pct.validate_public_terms(b, [ACCOUNT_ID])

    def test_check_tree_deletes_leaking_file(self):
        p = self.tmp / "x" / "chunk-000" / pct.PUBLIC_TERMS_FILE
        p.parent.mkdir(parents=True)
        p.write_text(json.dumps({"schema": pct.PUBLIC_TERMS_SCHEMA, "accessToken": "x"}))
        with redirect_stderr(io.StringIO()):
            self.assertEqual(pct.check_tree(self.tmp / "x"), 1)
        self.assertFalse(p.exists())


class DecryptExistingTest(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-dec-"))
        from research.custody import seal_new
        from research.custody_new import derive_recipient
        self.key = test_key()
        public, self.fp = derive_recipient(self.key)
        specs = FakeBroker.specs_for(["EURUSD", "XAUUSD"]) if hasattr(FakeBroker, "specs_for") else None
        if specs is None or not specs.get("symbols"):
            specs = {"schema": "mxm.wave2.contract-specs.v2", "termsStatus": "TERMS_CAPTURED",
                     "account": {"depositAsset": "EUR"}, "symbols": [{"symbol": "EURUSD", "symbolId": 1,
                                                                      "minVolume": 100000}]}
        specs["termsStatus"] = "TERMS_CAPTURED"
        self.plain = json.dumps(specs).encode()
        import hashlib, zipfile
        blob = seal_new(self.plain, public, "51803212634")
        man = {"runId": "51803212634", "sealed": True, "files": {"contract_specs.json": {
            "plainSha256": hashlib.sha256(self.plain).hexdigest(), "sealed": "sealed/contract_specs.json.sealed",
            "sealedSha256": hashlib.sha256(blob).hexdigest()}}}
        self.zip = self.tmp / "a.zip"
        with zipfile.ZipFile(self.zip, "w") as z:
            z.writestr("chunk-000/sealed/contract_specs.json.sealed", blob)
            z.writestr("chunk-000/manifest.json", json.dumps(man))
        self.zip_sha = hashlib.sha256(self.zip.read_bytes()).hexdigest()
        self.digest = hashlib.sha256(self.plain).hexdigest()

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _dec(self, **kw):
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": self.key.decode()}):
            return pct.decrypt_existing(self.zip, kw.pop("aid", "17000000001"), self.tmp / "out", **kw)

    def test_decrypt_publishes_only_allowlisted_terms_and_leaves_archive_untouched(self):
        files = self._dec(expected_recipient=self.fp, expected_plain_prefix=self.digest[:8])
        self.assertEqual(len(files), 1)
        doc = json.loads(files[0].read_text())
        pct.validate_public_terms(doc)
        self.assertEqual(doc["sourceRunId"], 51803212634)
        self.assertEqual(pct.check_tree(self.tmp / "out"), 0)
        import hashlib
        self.assertEqual(hashlib.sha256(self.zip.read_bytes()).hexdigest(), self.zip_sha)
        self.assertNotIn("PRIVATE KEY", files[0].read_text())

    def test_decrypt_fails_closed_on_recipient_or_digest_mismatch(self):
        with self.assertRaises(pct.PublicTermsLeak):
            self._dec(expected_recipient="0" * 64)
        with self.assertRaises(pct.PublicTermsLeak):
            self._dec(expected_recipient=self.fp, expected_plain_prefix="ffffffff" if not self.digest.startswith("ffffffff") else "00000000")
        with self.assertRaises(pct.PublicTermsLeak):  # hardcoded 1e7c3c27... digest for artifact 17854659082
            self._dec(expected_recipient=self.fp, aid="17854659082")
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": ""}):
            with self.assertRaises(pct.PublicTermsLeak):
                pct.decrypt_existing(self.zip, "17854659082", self.tmp / "o2", expected_recipient=self.fp)
        self.assertFalse((self.tmp / "o2").exists())


class MarketSummaryTest(unittest.TestCase):
    def test_market_summary_aggregates_only_and_core_sigma(self):
        import hashlib, zipfile, math
        from research.custody import seal_new
        from research.custody_new import derive_recipient
        tmp = Path(tempfile.mkdtemp(prefix="d3b-ms-"))
        try:
            key = test_key()
            public, fp = derive_recipient(key)
            ref = 1_730_332_800_000  # 2024-10-31T00:00:00Z
            start = 1_727_740_800_000  # 2024-10-01
            lines = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"]
            o = start
            px = 1.0
            while o + 3_600_000 <= ref + 5 * 3_600_000:
                px *= 1.001 if (o // 3_600_000) % 2 else 0.9995
                lines.append("%d,%f,%f,%f,%f,%f,%f,%f,%f,1,1" % (o, px, px, px, px, px + 0.01, px + 0.01, px + 0.01, px + 0.01))
                o += 3_600_000
            plain = ("\n".join(lines) + "\n").encode()
            blob = seal_new(plain, public, "51944482603")
            man = {"runId": "51944482603", "files": {"bars/SOLUSD-H1.csv": {"plainSha256": hashlib.sha256(plain).hexdigest(),
                   "sealedSha256": hashlib.sha256(blob).hexdigest()}}}
            zp = tmp / "z.zip"
            with zipfile.ZipFile(zp, "w") as z:
                z.writestr("chunk-000/sealed/bars__SOLUSD-H1.csv.sealed", blob)
                z.writestr("chunk-000/manifest.json", json.dumps(man))
            with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": key.decode()}):
                dst = pct.market_summary([("17922364931", zp)], tmp / "out", ref, start, expected_recipient=fp,
                                         emit_dev_bars=True)
                with self.assertRaises(pct.PublicTermsLeak):
                    pct.market_summary([("17922364931", zp)], tmp / "o2", 1_760_000_000_000, start, expected_recipient=fp)
            doc = json.loads(dst.read_text())
            pct.validate_market_summary(doc)
            sol = {r["symbolName"]: r for r in doc["symbols"]}["SOLUSD"]
            self.assertLess(sol["refBarOpenMs"] + 3_600_000, ref)
            self.assertEqual(sol["sigma1h_24_barCount"], 25)
            self.assertEqual(sol["coverage"], "WINDOW_COVERED")
            self.assertIsNotNone(sol["sigma1h_24"])
            self.assertGreater(sol["meanSpreadBps30d"], 0)
            self.assertFalse(doc["rawBarsPublished"])
            self.assertEqual({r["symbolName"]: r for r in doc["symbols"]}["EURUSD"]["coverage"],
                             "NO_BARS_BEFORE_REF_IN_INPUT_ARTIFACTS")
            self.assertNotIn("bid_o", dst.read_text())
            bars_csv = tmp / "out" / "public" / "public_dev_bars__SOLUSD-H1.csv"
            self.assertTrue(bars_csv.is_file())
            self.assertGreater(pct.validate_dev_bars_csv(bars_csv.read_text(), "SOLUSD"), 700)
            self.assertFalse((tmp / "out" / "public" / "public_dev_bars__EURUSD-H1.csv").exists())
            self.assertEqual(pct.check_tree(tmp / "out"), 0)
            hdr = ",".join(pct.DEV_BARS_HEADER)
            for badcsv in (hdr + ",accountId\n",
                           hdr + "\nSOLUSD,2083,%d,1,1,1,1,1,1,1,1,1,1\n" % pct.DEV_END_MS,
                           hdr + "\nEURUSD,1,1727740800000,1,1,1,1,1,1,1,1,1,1\n"):
                with self.assertRaises(pct.PublicTermsLeak):
                    pct.validate_dev_bars_csv(badcsv, "SOLUSD")
            bad = dict(doc, rawBars=[1])
            with self.assertRaises(pct.PublicTermsLeak):
                pct.validate_market_summary(bad)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    unittest.main()
