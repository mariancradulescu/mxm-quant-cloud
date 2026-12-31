"""D0/D3c expanded-universe READ-ONLY collector: guard allow/deny, batching, resume, completeness, closed status
enums, OOS terms dating, public allowlist (no prices, no raw errors), whole-tree guard and workflow wiring.
Network-free; synthetic fixtures only; no secret, no broker."""
from __future__ import annotations

import hashlib
import json
import os
import shutil
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

from research import guard, guard_universe as gu, mxm_universe_collect as u
from research import mxm_public_contract_terms as pct
from research import mxm_wave2_readonly_collect as col
from research.ctrader_proto import OpenApiMessages_pb2 as m

ROOT = Path(__file__).resolve().parents[1]
RAW_ERR = "raw server text for account 44556677 Traceback secret-detail"
ACCOUNT_ID = 44556677
T_OOS = 1_767_139_200_000   # 2025-12-31T00:00:00Z
T_DEV = 1_759_190_400_000   # 2025-09-30T00:00:00Z

TRADING_OR_WRITE = ("ProtoOANewOrderReq", "ProtoOAAmendOrderReq", "ProtoOAAmendPositionSLTPReq",
                    "ProtoOACancelOrderReq", "ProtoOAClosePositionReq", "ProtoOAAccountLogoutReq",
                    "ProtoOARefreshTokenReq", "ProtoOAMarginCallUpdateReq", "ProtoOASubscribeSpotsReq",
                    "ProtoOAUnsubscribeSpotsReq", "ProtoOASubscribeLiveTrendbarReq",
                    "ProtoOAUnsubscribeLiveTrendbarReq", "ProtoOASubscribeDepthQuotesReq",
                    "ProtoOAUnsubscribeDepthQuotesReq", "ProtoOAReconcileReq", "ProtoOADealListReq",
                    "ProtoOAOrderListReq", "ProtoOACashFlowHistoryListReq", "ProtoOAGetPositionUnrealizedPnLReq",
                    "ProtoOAOrderDetailsReq", "ProtoOADealOffsetListReq", "ProtoOAMarginCallListReq",
                    "ProtoOAGetCtidProfileByTokenReq", "ProtoOASymbolsForConversionReq", "ProtoOAVersionReq",
                    "ProtoOAOrderListByPositionIdReq", "ProtoOADealListByPositionIdReq")


def _row(sid, *, lev=True, min_volume=None):
    r = {f: None for f in u.TERMS_FIELDS}
    crypto = sid % 3 == 1
    r.update({"symbolId": sid, "digits": 5, "pipPosition": 4, "minVolume": min_volume or (1 if crypto else 1000),
              "stepVolume": 1 if crypto else 1000, "maxVolume": 10 ** 10, "lotSize": 100 if crypto else 10_000_000,
              "commissionType": 1, "preciseTradingCommissionRate": 300000, "preciseMinCommission": 0,
              "minCommissionType": 1, "minCommissionAsset": "USD", "pnlConversionFeeRate": 0, "swapLong": -1.25,
              "swapShort": 0.5, "swapCalculationType": 0, "swapRollover3Days": 3, "swapPeriod": 24, "swapTime": 0,
              "skipSWAPPeriods": 0, "chargeSwapAtWeekends": False, "tradingMode": 0, "enableShortSelling": True,
              "measurementUnits": "EUR", "leverageId": (1 + sid % 3) if lev else None,
              "schedule": [], "holidays": []})
    return r


class FakeBroker:
    def __init__(self, n=120, *, frame_limit=None, transient=0, missing=(), fail_single=(), lev_fail=None,
                 lev_raise=None, trader=None, names=None, reconnect_raises=False):
        self.n, self.frame_limit, self.transient, self.missing = n, frame_limit, transient, set(missing)
        self.fail_single, self.lev_fail, self.lev_raise = set(fail_single), lev_fail, lev_raise
        self.trader = trader if trader is not None else {"leverageInCents": 3000, "maxLeverage": 3000,
                                                         "isLimitedRisk": False, "isLive": True,
                                                         "depositAssetId": 1, "accountType": 0}
        self.names = names or {}
        self.batch_sizes, self.lev_calls, self.margin_calls, self.reconnects = [], [], 0, 0
        self.reconnect_raises = reconnect_raises
        self.closed = False

    def connect(self):
        return ACCOUNT_ID

    def close(self):
        self.closed = True

    def reconnect(self):
        self.reconnects += 1
        if self.reconnect_raises:
            raise OSError("down")

    def forbidden_public_values(self):
        return [ACCOUNT_ID]

    def light_symbols(self):
        return [{"symbolId": i, "symbolName": self.names.get(i, "SYM%d" % i), "enabled": i % 7 != 0,
                 "baseAssetId": 1, "quoteAssetId": 2, "symbolCategoryId": 10 + i % 3 if i % 41 else 99,
                 "description": "free text " + RAW_ERR, "sortingNumber": i} for i in range(1, self.n + 1)]

    def symbol_categories(self):
        return [{"id": 10, "assetClassId": 1, "name": "Forex", "sortingNumber": 1},
                {"id": 11, "assetClassId": 2, "name": "Crypto", "sortingNumber": 2},
                {"id": 12, "assetClassId": 3, "name": "Indices", "sortingNumber": 3}]

    def asset_classes(self):
        return [{"id": 1, "name": "Forex", "sortingNumber": 1}, {"id": 2, "name": "Crypto", "sortingNumber": 2},
                {"id": 3, "name": "Indices", "sortingNumber": 3}]

    def assets(self):
        return {1: "EUR", 2: "USD"}

    def symbol_details_batch(self, ids):
        if len(ids) > u.BATCH_MAX:
            raise AssertionError("BATCH_TOO_LARGE")
        self.batch_sizes.append(len(ids))
        if self.transient > 0:
            self.transient -= 1
            raise TimeoutError("transient")
        if self.frame_limit and len(ids) > self.frame_limit:
            raise u.BatchFailure("FRAME_TOO_LONG")
        if len(ids) == 1 and ids[0] in self.fail_single:
            raise u.BatchFailure("ENTITY_NOT_FOUND")
        if any(i in self.fail_single for i in ids):
            raise u.BatchFailure("INVALID_REQUEST")
        return [_row(i) for i in ids if i not in self.missing]

    def dynamic_leverage(self, lid):
        self.lev_calls.append(lid)
        if self.lev_raise is not None and lid == self.lev_raise:
            raise RuntimeError(RAW_ERR)
        if self.lev_fail is not None and lid == self.lev_fail:
            raise col.DynamicLeverageFailure("ENTITY_NOT_FOUND")
        return {"leverageId": lid, "tiers": [{"volumeWire": 100_000_000, "leverageWire": 3000},
                                              {"volumeWire": 500_000_000, "leverageWire": 1000}]}

    def trader_extended(self):
        return dict(self.trader)

    def expected_margin(self, sid, vol):
        self.margin_calls += 1
        return {"buyMargin": "12.34", "sellMargin": "12.34"}


def _wall(ms):
    return lambda: ms


def _sess(b, **kw):
    return u._Session(b, kw.get("max_reconnects", u.MAX_RECONNECTS), kw.get("deadline"), kw.get("clock", lambda: 0))


def _walk_keys(obj):
    if isinstance(obj, dict):
        for k, v in obj.items():
            yield k
            yield from _walk_keys(v)
    elif isinstance(obj, list):
        for x in obj:
            yield from _walk_keys(x)


# ----------------------------------------------------------------------------- guard
class GuardTests(unittest.TestCase):
    def test_frozen_guard_is_byte_identical_to_registry_pin(self):
        reg = json.loads((ROOT / "research" / "evidence_registry.json").read_text())
        self.assertEqual(hashlib.sha256((ROOT / "research" / "guard.py").read_bytes()).hexdigest(),
                         reg["frozenFileSha256"]["research/guard.py"])

    def test_allowlist_is_frozen_guard_plus_exactly_two_classification_requests(self):
        self.assertEqual(gu.UNIVERSE_ALLOWED - guard.ALLOWED,
                         {"ProtoOASymbolCategoryListReq", "ProtoOAAssetClassListReq"})
        self.assertTrue(guard.ALLOWED <= gu.UNIVERSE_ALLOWED)
        for n in gu.UNIVERSE_EXTRA_ALLOWED:
            self.assertEqual({f.name for f in getattr(m, n).DESCRIPTOR.fields}, {"payloadType", "ctidTraderAccountId"})
        self.assertTrue(all("Order" not in n and "Position" not in n and n.endswith("Req") for n in gu.UNIVERSE_ALLOWED))

    def test_new_requests_pass_expanded_guard_but_not_frozen_guard(self):
        for q in (m.ProtoOASymbolCategoryListReq(ctidTraderAccountId=1), m.ProtoOAAssetClassListReq(ctidTraderAccountId=1)):
            gu.require_universe_read_only_request(q)
            with self.assertRaises(guard.CaptureContractError):
                guard.require_read_only_request(q)
        with self.assertRaises(guard.CaptureContractError) as cm:
            gu.require_universe_read_only_request(m.ProtoOASymbolCategoryListReq())
        self.assertEqual(str(cm.exception), "REQUEST_INCOMPLETE")

    def test_every_trading_or_write_request_is_blocked(self):
        all_req = {n for n in m.DESCRIPTOR.message_types_by_name if n.endswith("Req")}
        denied = all_req - gu.UNIVERSE_ALLOWED
        self.assertTrue(set(TRADING_OR_WRITE) <= denied)
        for n in sorted(denied):
            with self.subTest(n=n), self.assertRaises(guard.CaptureContractError) as cm:
                gu.require_universe_read_only_request(getattr(m, n)())
            self.assertEqual(str(cm.exception), "REQUEST_NOT_ALLOWLISTED")

    def test_spoofed_class_and_payload_type_are_blocked(self):
        Fake = type("ProtoOASymbolCategoryListReq", (), {"payloadType": m.ProtoOASymbolCategoryListReq().payloadType,
                                                         "IsInitialized": lambda self: True})
        with self.assertRaises(guard.CaptureContractError):
            gu.require_universe_read_only_request(Fake())
        q = m.ProtoOAAssetClassListReq(ctidTraderAccountId=1)
        q.payloadType = m.ProtoOANewOrderReq().payloadType
        with self.assertRaises(guard.CaptureContractError):
            gu.require_universe_read_only_request(q)

    def test_extra_request_with_mutation_capable_fields_is_refused(self):
        with mock.patch.object(gu, "UNIVERSE_EXTRA_ALLOWED", frozenset({"ProtoOASymbolByIdReq"})), \
                mock.patch.object(gu, "UNIVERSE_ALLOWED", frozenset({"ProtoOASymbolByIdReq"})):
            with self.assertRaises(guard.CaptureContractError):
                gu.require_universe_read_only_request(m.ProtoOASymbolByIdReq(ctidTraderAccountId=1, symbolId=[1]))

    def test_universe_broker_routes_every_request_through_expanded_guard(self):
        sent = []

        class T:
            def request(self, q):
                sent.append(type(q).__name__)
                if isinstance(q, m.ProtoOASymbolCategoryListReq):
                    r = m.ProtoOASymbolCategoryListRes(ctidTraderAccountId=1)
                    r.symbolCategory.add(id=10, assetClassId=1, name="Forex")
                    return r
                if isinstance(q, m.ProtoOAAssetClassListReq):
                    r = m.ProtoOAAssetClassListRes(ctidTraderAccountId=1)
                    r.assetClass.add(id=1, name="Forex")
                    return r
                if isinstance(q, m.ProtoOASymbolByIdReq):
                    r = m.ProtoOASymbolByIdRes(ctidTraderAccountId=1)
                    s = r.symbol.add(symbolId=q.symbolId[0], digits=5, pipPosition=4)
                    s.minVolume, s.stepVolume, s.lotSize = 1000, 1000, 10_000_000
                    return r
                if isinstance(q, m.ProtoOATraderReq):
                    r = m.ProtoOATraderRes(ctidTraderAccountId=1)
                    r.trader.ctidTraderAccountId, r.trader.balance, r.trader.depositAssetId = 1, 5, 1
                    r.trader.leverageInCents, r.trader.isLimitedRisk = 3000, False
                    return r
                return m.ProtoOAErrorRes(errorCode=RAW_ERR, description=RAW_ERR)

        with mock.patch.object(col, "REQUEST_SPACING_S", 0):
            b = u.UniverseBroker()
            self.assertIs(b.guard, gu.require_universe_read_only_request)
            b.t, b.account = T(), 1
            self.assertEqual(b.symbol_categories()[0]["name"], "Forex")
            self.assertEqual(b.asset_classes()[0]["name"], "Forex")
            rows = b.symbol_details_batch([7])
            self.assertEqual((rows[0]["symbolId"], rows[0]["minVolume"], rows[0]["maxVolume"]), (7, 1000, None))
            acc = b.trader_extended()
            self.assertEqual((acc["leverageInCents"], acc["isLive"], acc["isLimitedRisk"]), (3000, True, False))
            self.assertNotIn("balance", acc)
            self.assertNotIn("ctidTraderAccountId", acc)
            with self.assertRaises(u.BatchFailure) as cm:
                b.symbol_details_batch.__func__(SimpleNamespace(request=lambda q: m.ProtoOAErrorRes(errorCode=RAW_ERR), m=m,
                                                                account=1), [1])
            self.assertEqual(cm.exception.code, "BROKER_ERROR")
            n_before = len(sent)
            with self.assertRaises(guard.CaptureContractError):
                b.request(m.ProtoOANewOrderReq(ctidTraderAccountId=1, symbolId=1, orderType=1, tradeSide=1, volume=100))
            self.assertEqual(len(sent), n_before)  # blocked BEFORE the transport


# ----------------------------------------------------------------------------- batching / resume / completeness
class CaptureTests(unittest.TestCase):
    def test_batches_cover_5339_ids_in_107_batches_of_at_most_50(self):
        ids = list(range(1, 5340))
        bs = u.batches(ids)
        self.assertEqual(len(bs), 107)
        self.assertTrue(all(1 <= len(x) <= 50 for x in bs))
        self.assertEqual([i for x in bs for i in x], ids)
        for bad in (0, 51):
            with self.assertRaises(ValueError):
                u.batches(ids, bad)

    def test_full_capture_sequential_batches_and_statuses(self):
        b = FakeBroker(n=5339)
        rows, st, stats = u.capture_symbol_details(_sess(b), list(range(1, 5340)), _wall(T_OOS))
        self.assertEqual(len(rows), 5339)
        self.assertEqual(set(st.values()), {u.ST_CAPTURED})
        self.assertEqual(stats["batchesSent"], 107)
        self.assertEqual(max(b.batch_sizes), 50)
        self.assertTrue(all(r["capturedAtMs"] == T_OOS for r in rows.values()))

    def test_frame_too_long_bisects_down(self):
        b = FakeBroker(n=100, frame_limit=12)
        rows, st, stats = u.capture_symbol_details(_sess(b), list(range(1, 101)), _wall(T_OOS))
        self.assertEqual(len(rows), 100)
        self.assertGreater(stats["bisections"], 0)
        self.assertTrue(all(s <= 50 for s in b.batch_sizes))

    def test_missing_in_multi_batch_is_reasked_singly_then_provider_no_details(self):
        b = FakeBroker(n=60, missing={5, 55})
        rows, st, stats = u.capture_symbol_details(_sess(b), list(range(1, 61)), _wall(T_OOS))
        self.assertEqual((st[5], st[55]), (u.ST_NO_DETAILS, u.ST_NO_DETAILS))
        self.assertEqual(stats["singleRetries"], 2)
        self.assertEqual(b.batch_sizes.count(1), 2)

    def test_single_id_broker_error_is_closed_failed_status(self):
        b = FakeBroker(n=10, fail_single={4})
        rows, st, _ = u.capture_symbol_details(_sess(b), list(range(1, 11)), _wall(T_OOS))
        self.assertEqual(st[4], "FAILED_ENTITY_NOT_FOUND")
        self.assertEqual(sum(1 for v in st.values() if v == u.ST_CAPTURED), 9)

    def test_transient_error_reconnects_and_resumes_without_loss_or_duplicates(self):
        b = FakeBroker(n=200, transient=2)
        rows, st, _ = u.capture_symbol_details(_sess(b), list(range(1, 201)), _wall(T_OOS))
        self.assertEqual(b.reconnects, 2)
        self.assertEqual(len(rows), 200)
        self.assertEqual(set(st.values()), {u.ST_CAPTURED})
        self.assertEqual(sum(b.batch_sizes), 200 + 2 * 50)

    def test_reconnect_budget_exhausted_fails_closed_for_remaining(self):
        b = FakeBroker(n=120, transient=99)
        rows, st, _ = u.capture_symbol_details(_sess(b, max_reconnects=2), list(range(1, 121)), _wall(T_OOS))
        self.assertEqual(rows, {})
        self.assertEqual(set(st.values()), {"FAILED_RECONNECT_EXHAUSTED"})
        self.assertEqual(len(st), 120)

    def test_deadline_marks_remaining_failed_deadline(self):
        b = FakeBroker(n=120)
        t = iter([0])
        sess = u._Session(b, 5, 5, lambda: next(t, 10))
        rows, st, _ = u.capture_symbol_details(sess, list(range(1, 121)), _wall(T_OOS))
        self.assertEqual(sum(1 for v in st.values() if v == "FAILED_DEADLINE"), 70)

    def test_guard_violation_is_never_downgraded(self):
        b = FakeBroker(n=5)
        b.symbol_details_batch = lambda ids: (_ for _ in ()).throw(guard.CaptureContractError("REQUEST_NOT_ALLOWLISTED"))
        with self.assertRaises(guard.CaptureContractError):
            u.capture_symbol_details(_sess(b), [1, 2], _wall(T_OOS))

    def test_r0_required_field_absent_is_flagged_not_hidden(self):
        b = FakeBroker(n=3)
        orig = b.symbol_details_batch
        b.symbol_details_batch = lambda ids: [dict(r, stepVolume=None) if r["symbolId"] == 2 else r for r in orig(ids)]
        rows, st, _ = u.capture_symbol_details(_sess(b), [1, 2, 3], _wall(T_OOS))
        self.assertEqual(st[2], u.ST_FIELDS_ABSENT)
        self.assertEqual(rows[2]["missingFields"], ["stepVolume"])

    def test_terms_failed_is_closed(self):
        self.assertEqual(u.terms_failed(RAW_ERR), "FAILED_UNKNOWN")
        self.assertEqual(u.terms_failed("DEADLINE"), "FAILED_DEADLINE")
        self.assertTrue(all(s in u.SYMBOL_STATUSES for s in ("FAILED_ENTITY_NOT_FOUND", "FAILED_TIMEOUT")))


class FullTermsTests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-d3c-"))
        self.addCleanup(shutil.rmtree, self.d, True)

    def _run(self, b, **kw):
        return u.run_full_terms(b, self.d, wall_ms=_wall(kw.pop("ms", T_OOS)), clock=lambda: 0, **kw)

    def test_complete_run_publishes_valid_doc_with_one_leverage_request_per_distinct_id(self):
        b = FakeBroker(n=150)
        doc, summary = self._run(b)
        self.assertTrue(summary["complete"])
        self.assertEqual(sorted(b.lev_calls), [1, 2, 3])
        u.validate_public(u.PUBLIC_TERMS_FILE, doc, [ACCOUNT_ID])
        self.assertEqual(doc["rosterCount"], 150)
        self.assertEqual(doc["rosterDeltaVsInventory"], 150 - 5339)
        self.assertTrue(doc["dynamicLeverageComplete"])
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"OK": 150})
        self.assertEqual(doc["account"]["accountClassEvidence"], "RETAIL_ESMA_CONSISTENT")
        self.assertEqual(doc["account"]["accountClassEvidenceStatus"], "NEDEMONSTRAT")
        self.assertEqual(b.margin_calls, 0)  # margin OFF by default
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        self.assertTrue(sealed["complete"])
        self.assertEqual(sealed["account"]["leverageInCents"], 3000)  # sealed only

    def test_every_terms_record_is_dated_and_oos_labelled(self):
        doc, _ = self._run(FakeBroker(n=30))
        self.assertEqual(doc["termsDating"], "OOS_DATED_TERMS")
        self.assertTrue(all(r["termsDating"] == "OOS_DATED_TERMS" and r["capturedAtUtc"] == "2025-12-31T00:00:00Z"
                            for r in doc["symbols"]))
        self.assertTrue(all(t["termsDating"] == "OOS_DATED_TERMS" for t in doc["leverageTiers"]))
        self.assertEqual(doc["account"]["termsDating"], "OOS_DATED_TERMS")
        dev, _ = self._run(FakeBroker(n=30), ms=T_DEV)
        self.assertEqual(dev["termsDating"], "DEV_DATED_TERMS")
        self.assertTrue(all(r["termsDating"] == "DEV_DATED_TERMS" for r in dev["symbols"]))

    def test_oos_dating_boundary(self):
        self.assertEqual(u.terms_dating(u.DEV_END_MS), "OOS_DATED_TERMS")
        self.assertEqual(u.terms_dating(u.DEV_END_MS - 1), "DEV_DATED_TERMS")
        doc, _ = self._run(FakeBroker(n=5))
        bad = json.loads(json.dumps(doc))
        bad["symbols"][0]["termsDating"] = "DEV_DATED_TERMS"
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, bad)
        bad = json.loads(json.dumps(doc))
        bad["symbols"][0]["capturedAtUtc"] = None
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, bad)

    def test_leverage_failure_makes_run_incomplete_with_closed_status_and_no_raw_text(self):
        doc, summary = self._run(FakeBroker(n=40, lev_raise=2))
        self.assertFalse(summary["complete"])
        self.assertEqual(doc["schema"], u.INCOMPLETE_SCHEMA)
        u.validate_public(u.PUBLIC_INCOMPLETE_FILE, doc)
        self.assertEqual(doc["leverageIdStatusCounts"], {"FAILED_UNKNOWN": 1, "OK": 2})
        bad = dict(doc, accountStatus=RAW_ERR)
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_INCOMPLETE_FILE, bad)
        self.assertNotIn("44556677", json.dumps(doc))
        self.assertNotIn("Traceback", json.dumps(doc))
        doc2, _ = self._run(FakeBroker(n=40, lev_fail=3))
        self.assertEqual(doc2["leverageIdStatusCounts"], {"FAILED_ENTITY_NOT_FOUND": 1, "OK": 2})

    def test_symbol_failure_or_account_failure_is_incomplete(self):
        doc, s = self._run(FakeBroker(n=40, fail_single={9}))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["symbolStatusCounts"]["FAILED_ENTITY_NOT_FOUND"], 1)
        b = FakeBroker(n=10)
        b.trader_extended = lambda: (_ for _ in ()).throw(u.BatchFailure("CH_ACCESS_TOKEN_INVALID"))
        doc, s = self._run(b)
        self.assertFalse(s["complete"])
        self.assertEqual(doc["accountStatus"], "FAILED_CH_ACCESS_TOKEN_INVALID")

    def test_provider_no_details_is_complete_and_published(self):
        doc, s = self._run(FakeBroker(n=60, missing={7}))
        self.assertTrue(s["complete"])
        row = next(r for r in doc["symbols"] if r["symbolId"] == 7)
        self.assertEqual(row["status"], "PROVIDER_NO_DETAILS")
        self.assertIsNone(row["minVolume"])
        self.assertEqual(row["dynamicLeverageStatus"], "NOT_REQUESTED")

    def test_margin_flag_is_sealed_only_and_oos_labelled(self):
        b = FakeBroker(n=12)
        doc, s = self._run(b, capture_margin=True)
        self.assertEqual(b.margin_calls, 12)
        self.assertNotIn("12.34", json.dumps(doc))
        self.assertFalse(doc["oosDatedWitnessPublished"])
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        em = sealed["terms"]["1"]["expectedMarginAtMinVolumeOosDated"]
        self.assertEqual(em["termsDating"], "OOS_DATED_TERMS")

    def test_micro_and_min_units_flags_are_contract_unit_only(self):
        self.assertTrue(u.micro_contract(1, 100))
        self.assertTrue(u.micro_contract(100_000, 10_000_000))
        self.assertFalse(u.micro_contract(100_001, 10_000_000))
        self.assertIsNone(u.micro_contract(None, 100))
        self.assertEqual(u.min_units_class(1), "LE_0_01")
        self.assertEqual(u.min_units_class(2), "LE_1")
        self.assertEqual(u.min_units_class(100), "LE_1")
        self.assertEqual(u.min_units_class(101), "LE_10")
        self.assertEqual(u.min_units_class(100_000), "LE_1000")
        self.assertEqual(u.min_units_class(1_000_001), "GT_10000")
        self.assertEqual(u.min_units_class(None), "UNKNOWN")
        doc, _ = self._run(FakeBroker(n=6))
        r1 = next(r for r in doc["symbols"] if r["symbolId"] == 1)   # crypto-like 0.01 unit min, lot 1 unit
        self.assertEqual((r1["minVolumeUnits"], r1["lotUnits"], r1["minLotFractionOfLot"], r1["microContract"]),
                         ("0.01", "1", "0.01", True))
        r2 = next(r for r in doc["symbols"] if r["symbolId"] == 2)
        self.assertEqual((r2["minVolumeUnits"], r2["lotUnits"], r2["minLotFractionOfLot"], r2["microContract"]),
                         ("10", "100000", "0.0001", True))
        self.assertIn("1759276800000", doc["d31UnitFormula"])
        ranking = {x["assetClassName"]: x["symbols"] for x in doc["r0MinUnitsRanking"]}
        self.assertIn("Crypto", ranking)

    def test_account_class_evidence(self):
        self.assertEqual(u.account_class_evidence({"leverageInCents": 3000})[0], "RETAIL_ESMA_CONSISTENT")
        self.assertEqual(u.account_class_evidence({"leverageInCents": 3001})[0], "PRO_CONSISTENT")
        self.assertEqual(u.account_class_evidence({"leverageInCents": 50000})[1], "LEVERAGE_IN_CENTS_GT_3000")
        self.assertEqual(u.account_class_evidence({})[0], "UNKNOWN")
        self.assertEqual(u.account_class_evidence({"leverageInCents": True})[0], "UNKNOWN")


class PublicAllowlistTests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-d3c-pub-"))
        self.addCleanup(shutil.rmtree, self.d, True)
        self.doc, _ = u.run_full_terms(FakeBroker(n=50), self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)

    def test_no_price_margin_or_account_leverage_key_anywhere(self):
        keys = set(_walk_keys(self.doc))
        for spec in (u.TERMS_SPEC, u.ROW_SPEC, u.UNIVERSE_SPEC, u.INCOMPLETE_SPEC):
            for k in spec:
                self.assertIsNone(u._PRICE_KEY.search(k), k)
        for k in keys:
            self.assertNotRegex(k.lower(), r"(bid|ask|price|margin|notional|balance|spread|leverageincents|maxleverage)")
        self.assertNotIn("12.34", json.dumps(self.doc))
        self.assertFalse(self.doc["account"]["accountLeveragePublished"])

    def test_unknown_key_price_value_raw_error_and_identity_are_refused(self):
        def mutated(fn):
            d = json.loads(json.dumps(self.doc))
            fn(d)
            return d
        cases = {
            "unknown_key": lambda d: d["symbols"][0].__setitem__("bid", 1.1),
            "top_price": lambda d: d.__setitem__("lastPrice", "1.1"),
            "raw_error_status": lambda d: d["symbols"][0].__setitem__("status", RAW_ERR),
            "raw_error_lev_status": lambda d: d["symbols"][0].__setitem__("dynamicLeverageStatus", "FAILED_" + RAW_ERR),
            "tokenish_name": lambda d: d["symbols"][0].__setitem__("symbolName", "eyJhbGciOiJIUzI1NiJ9abcdefghijkl1234"),
            "error_word_name": lambda d: d["symbols"][0].__setitem__("symbolName", "Traceback x"),
            "identity_int": lambda d: d["symbols"][0].__setitem__("leverageId", ACCOUNT_ID),
            "identity_in_name": lambda d: d["symbols"][0].__setitem__("symbolName", "X%d" % ACCOUNT_ID),
            "bool_as_int": lambda d: d["symbols"][0].__setitem__("digits", True),
            "nan_swap": lambda d: d["symbols"][0].__setitem__("swapLong", float("nan")),
            "failed_row": lambda d: (d["symbols"][0].__setitem__("status", "FAILED_TIMEOUT"),
                                     d["symbolStatusCounts"].__setitem__("FAILED_TIMEOUT", 1),
                                     d["symbolStatusCounts"].__setitem__("CAPTURED", d["symbolStatusCounts"]["CAPTURED"] - 1)),
            "counts_lie": lambda d: d["symbolStatusCounts"].__setitem__("CAPTURED", 1),
            "complete_false": lambda d: d.__setitem__("complete", False),
            "account_leverage": lambda d: d["account"].__setitem__("leverageInCents", 3000),
            "witness_published": lambda d: d.__setitem__("oosDatedWitnessPublished", True),
            "lev_failed": lambda d: d["leverageTiers"][0].__setitem__("status", "FAILED_TIMEOUT"),
            "lev_flag": lambda d: d.__setitem__("dynamicLeverageComplete", False),
            "roster_lie": lambda d: d.__setitem__("rosterCount", 5339),
            "dec_value": lambda d: d["symbols"][0].__setitem__("minVolumeUnits", "1e3"),
            "units_class_not_in_enum": lambda d: d["symbols"][0].__setitem__("minLotUnitsClass", "HUGE"),
            "dating_not_in_enum": lambda d: d["account"].__setitem__("termsDating", "LIVE_TERMS"),
        }
        for name, fn in cases.items():
            with self.subTest(case=name), self.assertRaises(u.UniverseLeak):
                u.validate_public(u.PUBLIC_TERMS_FILE, mutated(fn), [ACCOUNT_ID])
        with self.assertRaises(u.UniverseLeak):
            u.validate_public("public/other.json", self.doc)

    def test_price_like_keys_are_refused_even_if_allowlisted(self):
        for k in ("bidClose", "marginEur", "lastPrice", "notionalEur", "spreadPoints", "balance", "openMs"):
            with self.subTest(k=k), self.assertRaises(u.UniverseLeak):
                u._check({k: u.INT_}, {k: 1}, "$", set(), set())

    def test_hostile_names_are_withheld_not_published(self):
        d = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, d, True)
        names = {3: "AB<script>", 4: "x" * 60, 5: "token-EURUSD", 6: "deadbeefdeadbeefdeadbeef"}
        doc, _ = u.run_full_terms(FakeBroker(n=8, names=names), d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        u.validate_public(u.PUBLIC_TERMS_FILE, doc)
        for sid in names:
            r = next(x for x in doc["symbols"] if x["symbolId"] == sid)
            self.assertEqual((r["symbolName"], r["nameWithheld"]), (None, True))


class DiscoveryTests(unittest.TestCase):
    def test_discovery_public_has_counts_only_and_seals_full_list(self):
        d = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, d, True)
        doc, summary = u.run_discovery(FakeBroker(n=200), d, _wall(T_OOS))
        u.validate_public(u.PUBLIC_UNIVERSE_FILE, doc, [ACCOUNT_ID])
        txt = json.dumps(doc)
        self.assertNotIn("SYM1", txt)
        self.assertNotIn("free text", txt)
        self.assertNotIn("symbolId", txt)
        self.assertEqual(doc["rosterCount"], 200)
        self.assertEqual(sum(x["symbols"] for x in doc["countsByAssetClass"]), 200)
        self.assertEqual(sum(x["symbols"] for x in doc["countsByCategory"]), 200)
        self.assertEqual(doc["unclassifiedCount"], 4)  # ids 41, 82, 123, 164 -> unknown category, still counted
        self.assertIn("UNCLASSIFIED", {x["assetClassName"] for x in doc["countsByAssetClass"]})
        sealed = json.loads((d / "symbol_universe.json").read_text())
        self.assertEqual(len(sealed["symbols"]), 200)
        self.assertEqual(sealed["symbols"][0]["symbolName"], "SYM1")
        bad = json.loads(txt)
        bad["countsByCategory"][0]["symbolName"] = "SYM1"
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_UNIVERSE_FILE, bad)


# ----------------------------------------------------------------------------- end-to-end collect + check-tree
class CollectAndTreeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from cryptography.hazmat.primitives import serialization
        from cryptography.hazmat.primitives.asymmetric import rsa
        from research.custody_new import derive_recipient
        k = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        pem = k.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())
        cls.pub, cls.fp = derive_recipient(pem)

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="mxm-d3c-e2e-"))
        self.addCleanup(shutil.rmtree, self.tmp, True)
        env = {k: v for k, v in os.environ.items() if k not in ("MXM_UNIFIED_PLAN", "GITHUB_ACTIONS", "GITHUB_RUN_ID")}
        env["RUNNER_TEMP"] = str(self.tmp)
        p = mock.patch.dict(os.environ, env, clear=True)
        p.start()
        self.addCleanup(p.stop)
        p2 = mock.patch.object(pct, "EXPECTED_RECIPIENT", self.fp)
        p2.start()
        self.addCleanup(p2.stop)

    def _seal(self, plain, out, recipient, keep):
        from research.custody import seal_new
        files = {}
        (out / "sealed").mkdir(parents=True, exist_ok=True)
        for p in sorted(plain.rglob("*")):
            if p.is_file():
                blob = seal_new(p.read_bytes(), self.pub, "123456")
                dst = out / "sealed" / (p.name + ".sealed")
                dst.write_bytes(blob)
                files[p.name] = {"plainSha256": col.sha256_file(p), "plainBytes": p.stat().st_size,
                                 "sealed": "sealed/" + dst.name, "sealedSha256": col.sha256_file(dst)}
        return files

    def _collect(self, lane, broker, **kw):
        out = self.tmp / ("out-" + lane)
        out.mkdir()
        (out / "revision.txt").write_text("a" * 40 + "\n")
        args = SimpleNamespace(lane=lane, recipient=str(self.tmp / "rcp"), out=str(out), no_seal=False,
                               capture_expected_margin=False, deadline_s=600)
        rc = u.collect(args, broker_factory=lambda: broker, seal_fn=self._seal, wall_ms=_wall(T_OOS), clock=lambda: 0)
        return rc, out

    def _hashes(self):
        return self.tmp / pct.FORBIDDEN_HASHES_FILE

    def test_terms_lane_end_to_end_passes_check_tree(self):
        b = FakeBroker(n=80)
        rc, out = self._collect(u.LANE_TERMS, b)
        self.assertEqual(rc, 0)
        self.assertTrue(b.closed)
        self.assertTrue((out / u.PUBLIC_TERMS_FILE).is_file())
        self.assertFalse((out / u.PUBLIC_INCOMPLETE_FILE).exists())
        man = json.loads((out / "manifest.json").read_text())
        self.assertTrue(man["complete"])
        self.assertEqual(set(man["files"]), {"full_universe_terms.json"})
        self.assertEqual(u.check_tree(out, self._hashes()), 0)
        self.assertFalse(list(self.tmp.glob("mxm-wave2-plain-*")))  # plaintext wiped
        blob = b"".join(p.read_bytes() for p in out.rglob("*") if p.is_file() and "sealed" not in p.parts)
        self.assertNotIn(str(ACCOUNT_ID).encode(), blob)
        self.assertNotIn(b"free text", blob)

    def test_discovery_lane_end_to_end_passes_check_tree(self):
        rc, out = self._collect(u.LANE_DISCOVERY, FakeBroker(n=60))
        self.assertEqual(rc, 0)
        self.assertEqual(u.check_tree(out, self._hashes()), 0)
        self.assertTrue((out / "sealed" / "symbol_universe.json.sealed").is_file())

    def test_partial_capture_fails_closed_keeps_sealed_partial_and_counts_only(self):
        rc, out = self._collect(u.LANE_TERMS, FakeBroker(n=60, lev_raise=1))
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())
        self.assertTrue((out / u.PUBLIC_INCOMPLETE_FILE).is_file())
        self.assertFalse(json.loads((out / "manifest.json").read_text())["complete"])
        self.assertTrue(list((out / "sealed").glob("*.sealed")))
        self.assertEqual(u.check_tree(out, self._hashes()), 0)

    def test_fatal_failure_wipes_everything_and_writes_closed_receipt(self):
        b = FakeBroker(n=10)
        b.symbol_categories = lambda: (_ for _ in ()).throw(RuntimeError(RAW_ERR))
        rc, out = self._collect(u.LANE_DISCOVERY, b)
        self.assertEqual(rc, 1)
        self.assertFalse((out / "public").exists())
        self.assertFalse((out / "sealed").exists())
        fail = json.loads((out / "collection-failed.json").read_text())
        self.assertNotIn("44556677", json.dumps(fail))
        self.assertNotIn("Traceback", json.dumps(fail))
        self.assertEqual(u.check_tree(out, self._hashes()), 0)

    def test_failure_after_public_write_wipes_public_and_sealed(self):
        def boom(*_a):
            raise RuntimeError(RAW_ERR)
        out = self.tmp / "o-boom"
        out.mkdir()
        args = SimpleNamespace(lane=u.LANE_TERMS, recipient="r", out=str(out), no_seal=False,
                               capture_expected_margin=False, deadline_s=600)
        rc = u.collect(args, broker_factory=lambda: FakeBroker(n=10), seal_fn=boom, wall_ms=_wall(T_OOS), clock=lambda: 0)
        self.assertEqual(rc, 1)
        self.assertFalse((out / "public").exists())
        self.assertFalse((out / "manifest.json").exists())
        self.assertTrue((out / "collection-failed.json").is_file())

    def test_out_dir_must_be_empty_and_ci_refuses_local_options(self):
        out = self.tmp / "o"
        out.mkdir()
        (out / "x").write_text("1")
        args = SimpleNamespace(lane=u.LANE_TERMS, recipient="r", out=str(out), no_seal=False,
                               capture_expected_margin=False, deadline_s=10)
        with self.assertRaises(SystemExit):
            u.collect(args, broker_factory=FakeBroker, seal_fn=self._seal)
        with mock.patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}):
            for opt in ("no_seal", "capture_expected_margin"):
                a = SimpleNamespace(**dict(vars(args), out=str(self.tmp / ("c" + opt)), **{opt: True}))
                with self.subTest(opt=opt), self.assertRaises(SystemExit):
                    u.collect(a, broker_factory=FakeBroker, seal_fn=self._seal)

    def test_unified_plan_mismatch_is_refused(self):
        with mock.patch.dict(os.environ, {"MXM_UNIFIED_PLAN": json.dumps({"lane": u.LANE_DISCOVERY, "mode": "symbol_universe",
                                                                           "readOnly": True, "orderExecutionAllowed": False})}):
            with self.assertRaises(SystemExit):
                u._load_unified_plan(u.LANE_TERMS)
            u._load_unified_plan(u.LANE_DISCOVERY)
        with mock.patch.dict(os.environ, {"MXM_UNIFIED_PLAN": json.dumps({"lane": u.LANE_TERMS, "mode": "full_universe_terms",
                                                                           "readOnly": True, "orderExecutionAllowed": True})}):
            with self.assertRaises(SystemExit):
                u._load_unified_plan(u.LANE_TERMS)

    def test_check_tree_refuses_stray_tampered_and_missing_hashes(self):
        rc, out = self._collect(u.LANE_TERMS, FakeBroker(n=20))
        self.assertEqual(rc, 0)
        good = {p.relative_to(out).as_posix(): p.read_bytes() for p in out.rglob("*") if p.is_file()}

        def reset():
            shutil.rmtree(out)
            for rel, data in good.items():
                (out / rel).parent.mkdir(parents=True, exist_ok=True)
                (out / rel).write_bytes(data)

        def resum():  # re-sign SHA256SUMS so the specific content check (not the digest) must catch the tamper
            with open(out / "SHA256SUMS", "w") as f:
                for p in sorted(out.rglob("*")):
                    if p.is_file() and p.name != "SHA256SUMS":
                        f.write("%s  %s\n" % (col.sha256_file(p), p.relative_to(out).as_posix()))

        (out / "plain.json").write_text("{}")
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())  # clear files deleted on failure
        reset()
        d = json.loads((out / u.PUBLIC_TERMS_FILE).read_text())
        d["symbols"][0]["bid"] = 1.1
        (out / u.PUBLIC_TERMS_FILE).write_text(json.dumps(d))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        self.assertEqual(u.check_tree(out, None), 1)  # public file without forbidden-hash file
        reset()
        (out / "sealed" / "full_universe_terms.json.sealed").write_text('{"ciphertext": "x", "plain": 1}')
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        man = json.loads((out / "manifest.json").read_text())
        man["plainLeak"] = "x"
        (out / "manifest.json").write_text(json.dumps(man))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        d = json.loads((out / u.PUBLIC_TERMS_FILE).read_text())
        d["symbols"][0]["leverageId"] = ACCOUNT_ID  # only the salted-hash scan can know this value
        (out / u.PUBLIC_TERMS_FILE).write_text(json.dumps(d))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        with open(out / "SHA256SUMS", "a") as f:
            f.write("0" * 64 + "  revision.txt\n")
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        self.assertEqual(u.check_tree(out, self._hashes()), 0)


# ----------------------------------------------------------------------------- workflow wiring
class WorkflowWiringTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.wf_text = (ROOT / ".github" / "workflows" / "mxm-broker-readonly-collection.yml").read_text()
        from research import test_mxm_unified_workflows as uw
        cls.uw = uw
        cls.wf = uw.parse_workflow_yaml(cls.wf_text)

    def test_new_lanes_are_choices_and_planned_read_only_without_symbols(self):
        opts = self.wf["on"]["workflow_dispatch"]["inputs"]["lane"]["options"]
        self.assertIn("D0_symbol_universe", opts)
        self.assertIn("D3c_full_universe_terms", opts)
        for lane, mode in u.LANES.items():
            for tl in ("primary_readonly", "manual_view_readonly"):
                with self.subTest(lane=lane, tl=tl):
                    proc, out = self.uw._run_embedded_plan("mxm-broker-readonly-collection.yml", "plan", "plan",
                                                           {"IN_LANE": lane, "IN_SYMBOLS": "../etc/passwd",
                                                            "IN_START": "", "IN_END": "", "IN_MAX_CHUNK_DAYS": "",
                                                            "IN_TOKEN_LANE": tl, "IN_RESUME_RUN_ID": ""})
                    self.assertEqual(proc.returncode, 0, proc.stderr)
                    plan = json.loads(out.split("plan=", 1)[1].splitlines()[0])
                    self.assertEqual((plan["lane"], plan["mode"], plan["symbols"], plan["tokenLane"]), (lane, mode, [], tl))
                    self.assertTrue(plan["readOnly"])
                    self.assertFalse(plan["orderExecutionAllowed"])
            for bad in ({"IN_RESUME_RUN_ID": "123456789"}, {"IN_TOKEN_LANE": "admin_write"}):
                env = {"IN_LANE": lane, "IN_SYMBOLS": "", "IN_START": "", "IN_END": "", "IN_MAX_CHUNK_DAYS": "",
                       "IN_TOKEN_LANE": "manual_view_readonly", "IN_RESUME_RUN_ID": ""}
                env.update(bad)
                with self.subTest(lane=lane, bad=bad):
                    proc, _ = self.uw._run_embedded_plan("mxm-broker-readonly-collection.yml", "plan", "plan", env)
                    self.assertNotEqual(proc.returncode, 0)

    def test_collect_job_routes_new_lanes_to_universe_module_with_same_protections(self):
        job = self.wf["jobs"]["collect_broker"]
        self.assertEqual(job["environment"], "mxm-r3-pepperstone-v1")
        self.assertIn("github.run_attempt == 1", job["if"])
        steps = job["steps"]
        uni = [s for s in steps if "research.mxm_universe_collect collect" in str(s.get("run", ""))]
        self.assertEqual(len(uni), 1)
        s = uni[0]
        self.assertIn("D0_symbol_universe", s["if"])
        self.assertIn("D3c_full_universe_terms", s["if"])
        self.assertNotIn("capture-expected-margin", self.wf_text)
        self.assertNotIn("--no-seal", s["run"])
        self.assertIn('unset MXM_PRIMARY_TOKEN MXM_MANUAL_VIEW_TOKEN', s["run"])
        legacy = next(x for x in steps if "run-resumable-collection" in str(x.get("run", "")))
        self.assertIn("D0_symbol_universe", legacy["if"])
        self.assertIn("!=", legacy["if"])
        guard_steps = [x for x in steps if "check-tree" in str(x.get("run", ""))]
        self.assertEqual(len(guard_steps), 2)
        self.assertTrue(all("always()" in x["if"] for x in guard_steps))
        self.assertTrue(any("research.mxm_universe_collect check-tree" in x["run"] for x in guard_steps))
        self.assertIn("recipient", job["needs"])
        self.assertNotIn("set -x", self.wf_text)
        self.assertEqual(self.wf["permissions"], {"contents": "read", "actions": "read"})

    def test_universe_self_check_in_plan_job_has_no_secret(self):
        steps = self.wf["jobs"]["plan"]["steps"]
        sc = [s for s in steps if "research.test_mxm_universe_collect" in str(s.get("run", ""))]
        self.assertEqual(len(sc), 1)
        self.assertNotIn("secrets.", json.dumps(sc[0]))
        comp = next(s for s in steps if "py_compile" in str(s.get("run", "")))
        self.assertIn("research/mxm_universe_collect.py", comp["run"])
        self.assertIn("research/guard_universe.py", comp["run"])


if __name__ == "__main__":
    unittest.main()
