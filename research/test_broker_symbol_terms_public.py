"""MC-83 (Dev/read-only): public broker symbol terms + additive dynamic leverage capture in the D3 lane.

Network-free: reuses the in-memory FakeBroker of research.test_mxm_wave2_hooks. Verifies that
  * the D3 (contract_specs) lane writes <out>/public/broker_symbol_terms.json covered by SHA256SUMS,
    with every symbol term, the new distance/base-asset/leverage fields and NO secret-like key;
  * the sealed contract_specs.json and its TERMS_CAPTURED contract are unchanged;
  * dynamic leverage failures are recorded but never change termsStatus (fail-closed contract intact);
  * non-D3 lanes never write a public terms file; failed runs never leave one;
  * the dynamic leverage request is in the read-only allowlist and order messages are not.
"""
from __future__ import annotations

import io
import json
import os
import shutil
import sys
import tempfile
import unittest
from contextlib import redirect_stderr
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_wave2_readonly_collect as col  # noqa: E402
from research.test_mxm_wave2_hooks import DAY, START, SY, FakeBroker, test_key  # noqa: E402


class LevBroker(FakeBroker):
    """FakeBroker + base assets, trader leverage and dynamic leverage tiers (read-only shapes only)."""
    LEV_FAIL = False

    def roster(self):
        r = super().roster()
        self.base_asset_ids = {s: 3 for s in SY}
        return r

    def trader(self):
        t = super().trader()
        t.update({"leverageInCents": 3000, "maxLeverage": 3000, "totalMarginCalculationType": 1})
        return t

    def symbol_details(self, ids):
        out = super().symbol_details(ids)
        for d in out:
            d.leverageId = 7
            d.slDistance = 10
            d.tpDistance = 10
            d.distanceSetIn = 1
        return out

    def dynamic_leverage(self, leverage_id):
        if self.LEV_FAIL:
            raise RuntimeError("SECRET_DETAIL_FROM_BROKER")
        return {"leverageId": leverage_id, "tiers": [{"volumeWire": 1_000_000, "leverageWire": 3000},
                                                     {"volumeWire": 5_000_000, "leverageWire": 1000}]}


class PublicBrokerTermsTest(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="mc83-"))

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _run(self, name, fake, plan):
        key = test_key()
        rec = self.tmp / ("recipient-" + name)
        from research.custody_new import emit_public
        emit_public(key, rec, "987654321")
        out = self.tmp / name
        env = {"MXM_WAVE2_PLAN": json.dumps(plan), "GITHUB_RUN_ID": "987654321", "GITHUB_ACTIONS": "true",
               "RUNNER_TEMP": str(self.tmp)}
        with mock.patch.dict(os.environ, env), mock.patch.object(col, "ReadOnlyBroker", fake), \
                redirect_stderr(io.StringIO()):
            rc = col.main(["--recipient", str(rec), "--out", str(out)])
        return rc, out

    def _d3(self, symbols):
        return {"mode": "contract_specs", "symbols": symbols, "startMs": START, "endMs": START + DAY, "readOnly": True}

    def test_d3_writes_public_terms_with_new_fields_and_no_secrets(self):
        LevBroker.LEV_FAIL = False
        rc, out = self._run("d3-ok", LevBroker, self._d3(["EURUSD", "XAUUSD"]))
        self.assertEqual(rc, 0)
        pub = out / "public" / "broker_symbol_terms.json"
        self.assertTrue(pub.is_file())
        self.assertTrue((out / "sealed" / "contract_specs.json.sealed").is_file())
        sums = (out / "SHA256SUMS").read_text()
        self.assertIn("public/broker_symbol_terms.json", sums)
        doc = json.loads(pub.read_text())
        self.assertEqual(doc["schema"], col.PUBLIC_TERMS_SCHEMA)
        self.assertEqual(doc["termsStatus"], "TERMS_CAPTURED")
        self.assertIs(doc["secretsIncluded"], False)
        self.assertEqual(doc["account"]["depositAsset"], "EUR")
        self.assertEqual(doc["account"]["leverageInCents"], 3000)
        self.assertNotIn("depositAssetId", doc["account"])
        rows = {r["symbol"]: r for r in doc["symbols"]}
        self.assertEqual(set(rows), {"EURUSD", "XAUUSD"})
        for r in rows.values():
            for f in ("minVolume", "stepVolume", "maxVolume", "lotSize", "digits", "pipPosition", "commissionType",
                      "preciseTradingCommissionRate", "swapLong", "swapShort", "swapRollover3Days", "schedule",
                      "expectedMarginAtMinVolume", "slDistance", "tpDistance", "distanceSetIn", "leverageId"):
                self.assertIn(f, r)
            self.assertEqual(r["baseAsset"], "EUR")
            self.assertEqual(r["slDistance"], 10)
            self.assertEqual(r["dynamicLeverageTiersWire"][1], {"volumeWire": 5_000_000, "leverageWire": 1000})
            self.assertEqual(r["status"], "CAPTURED")
        self.assertEqual(doc["dynamicLeverageCaptureErrors"], [])
        man = json.loads((out / "manifest.json").read_text())
        self.assertEqual(man["status"]["publicTerms"]["file"], "public/broker_symbol_terms.json")
        self.assertNotIn("public/broker_symbol_terms.json", man["files"])  # sealed manifest lists only sealed files
        text = pub.read_text().lower()
        for bad in ("ctidtraderaccountid", "access_token", "accesstoken", "clientsecret", "traderlogin", "\"balance\""):
            self.assertNotIn(bad, text)

    def test_dynamic_leverage_failure_is_recorded_and_terms_stay_captured(self):
        LevBroker.LEV_FAIL = True
        try:
            rc, out = self._run("d3-levfail", LevBroker, self._d3(["EURUSD"]))
        finally:
            LevBroker.LEV_FAIL = False
        self.assertEqual(rc, 0)
        doc = json.loads((out / "public" / "broker_symbol_terms.json").read_text())
        self.assertEqual(doc["termsStatus"], "TERMS_CAPTURED")
        self.assertEqual(len(doc["dynamicLeverageCaptureErrors"]), 1)
        self.assertNotIn("SECRET_DETAIL_FROM_BROKER", json.dumps(doc))
        self.assertIsNone(doc["symbols"][0]["dynamicLeverageTiersWire"])

    def test_legacy_wrapper_without_dynamic_leverage_still_captures(self):
        rc, out = self._run("d3-legacy", FakeBroker, self._d3(["EURUSD"]))
        self.assertEqual(rc, 0)
        doc = json.loads((out / "public" / "broker_symbol_terms.json").read_text())
        self.assertEqual(doc["termsStatus"], "TERMS_CAPTURED")
        self.assertIsNone(doc["symbols"][0]["baseAsset"])

    def test_non_d3_lane_writes_no_public_terms(self):
        self.assertIsNone(col.write_public_terms({"mode": "h1_m5_bid_ask"}, self.tmp, self.tmp))
        self.assertFalse((self.tmp / "public").exists())

    def test_forbidden_keys_fail_closed(self):
        for bad in ({"account": {"ctidTraderAccountId": 1}}, {"symbols": [{"accessToken": "x"}]},
                    {"symbols": [{"nested": {"balance": 1}}]}):
            with self.assertRaises(col.CollectionFailure):
                col._assert_public_safe(bad)
        col._assert_public_safe(col.build_public_terms({"symbols": [{"symbol": "EURUSD", "minVolume": 100000}]}))

    def test_failed_run_leaves_no_public_terms(self):
        class Broken(LevBroker):
            def expected_margin(self, sid, volume):
                raise RuntimeError("boom")

        rc, out = self._run("d3-fail", Broken, self._d3(["EURUSD"]))
        self.assertEqual(rc, 1)
        self.assertFalse((out / "public").exists())
        self.assertFalse((out / "sealed").exists())

    def test_dynamic_leverage_request_is_read_only_allowlisted(self):
        from research.guard import ALLOWED
        self.assertIn("ProtoOAGetDynamicLeverageByIDReq", ALLOWED)
        for order_msg in ("ProtoOANewOrderReq", "ProtoOAClosePositionReq", "ProtoOAAmendPositionSLTPReq",
                          "ProtoOACancelOrderReq", "ProtoOAAmendOrderReq"):
            self.assertNotIn(order_msg, ALLOWED)


if __name__ == "__main__":
    unittest.main()
