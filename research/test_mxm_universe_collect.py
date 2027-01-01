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
# Synthetic stand-in for the committed 5339-id reference list (M-1 roster coverage, symbol by symbol): fixture
# rosters 1..n are explained as "ids n+1..5339 REMOVED_SINCE_REFERENCE".
REF = frozenset(range(1, u.INVENTORY_REFERENCE_COUNT + 1))
_LOAD_REF = u.load_reference_roster  # the real loader, kept for its own tests
_REF_PATCH = mock.patch.object(u, "load_reference_roster", lambda path=None: REF)


def setUpModule():
    _REF_PATCH.start()


def tearDownModule():
    _REF_PATCH.stop()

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
                 lev_raise=None, trader=None, names=None, reconnect_raises=False, no_lev=False):
        self.n, self.frame_limit, self.transient, self.missing = n, frame_limit, transient, set(missing)
        self.fail_single, self.lev_fail, self.lev_raise = set(fail_single), lev_fail, lev_raise
        self.trader = trader if trader is not None else {"leverageInCents": 3000, "maxLeverage": 3000,
                                                         "isLimitedRisk": False, "isLive": True,
                                                         "depositAssetId": 1, "accountType": 0}
        self.names = names or {}
        self.batch_sizes, self.lev_calls, self.margin_calls, self.reconnects = [], [], 0, 0
        self.reconnect_raises = reconnect_raises
        self.no_lev = no_lev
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
        return [_row(i, lev=not self.no_lev) for i in ids if i not in self.missing]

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
        vols = list(vol) if isinstance(vol, (list, tuple)) else [vol]
        self.margin_volumes = getattr(self, "margin_volumes", [])
        self.margin_volumes.append((sid, vols))
        return [{"volume": v, "buyMargin": 1234, "sellMargin": 1234} for v in vols]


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
        b = FakeBroker(n=5339, frame_limit=12)
        rows, st, stats = u.capture_symbol_details(_sess(b), list(range(1, 101)), _wall(T_OOS))
        self.assertEqual(len(rows), 100)
        self.assertGreater(stats["bisections"], 0)
        self.assertTrue(all(s <= 50 for s in b.batch_sizes))

    def test_missing_in_multi_batch_is_reasked_singly_then_provider_no_details(self):
        b = FakeBroker(n=5339, missing={5, 55})
        rows, st, stats = u.capture_symbol_details(_sess(b), list(range(1, 61)), _wall(T_OOS))
        self.assertEqual((st[5], st[55]), (u.ST_NO_DETAILS, u.ST_NO_DETAILS))
        self.assertEqual(stats["singleRetries"], 2)
        self.assertEqual(b.batch_sizes.count(1), 2)

    def test_single_id_broker_error_is_closed_failed_status(self):
        b = FakeBroker(n=5339, fail_single={4})
        rows, st, _ = u.capture_symbol_details(_sess(b), list(range(1, 11)), _wall(T_OOS))
        self.assertEqual(st[4], "FAILED_ENTITY_NOT_FOUND")
        self.assertEqual(sum(1 for v in st.values() if v == u.ST_CAPTURED), 9)

    def test_transient_error_reconnects_and_resumes_without_loss_or_duplicates(self):
        b = FakeBroker(n=5339, transient=2)
        rows, st, _ = u.capture_symbol_details(_sess(b), list(range(1, 201)), _wall(T_OOS))
        self.assertEqual(b.reconnects, 2)
        self.assertEqual(len(rows), 200)
        self.assertEqual(set(st.values()), {u.ST_CAPTURED})
        self.assertEqual(sum(b.batch_sizes), 200 + 2 * 50)

    def test_reconnect_budget_exhausted_fails_closed_for_remaining(self):
        b = FakeBroker(n=5339, transient=99)
        rows, st, _ = u.capture_symbol_details(_sess(b, max_reconnects=2), list(range(1, 121)), _wall(T_OOS))
        self.assertEqual(rows, {})
        self.assertEqual(set(st.values()), {"FAILED_RECONNECT_EXHAUSTED"})
        self.assertEqual(len(st), 120)

    def test_deadline_marks_remaining_failed_deadline(self):
        b = FakeBroker(n=5339)
        t = iter([0])
        sess = u._Session(b, 5, 5, lambda: next(t, 10))
        rows, st, _ = u.capture_symbol_details(sess, list(range(1, 121)), _wall(T_OOS))
        self.assertEqual(sum(1 for v in st.values() if v == "FAILED_DEADLINE"), 70)

    def test_guard_violation_is_never_downgraded(self):
        b = FakeBroker(n=5339)
        b.symbol_details_batch = lambda ids: (_ for _ in ()).throw(guard.CaptureContractError("REQUEST_NOT_ALLOWLISTED"))
        with self.assertRaises(guard.CaptureContractError):
            u.capture_symbol_details(_sess(b), [1, 2], _wall(T_OOS))

    def test_r0_required_field_absent_is_flagged_not_hidden(self):
        b = FakeBroker(n=5339)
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
        b = FakeBroker(n=5339)
        doc, summary = self._run(b)
        self.assertTrue(summary["complete"])
        self.assertEqual(sorted(b.lev_calls), [1, 2, 3])
        u.validate_public(u.PUBLIC_TERMS_FILE, doc, [ACCOUNT_ID])
        self.assertEqual(doc["rosterCount"], 5339)
        self.assertEqual(doc["rosterDeltaVsInventory"], 0)
        self.assertTrue(doc["dynamicLeverageComplete"])
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"OK": 5339})
        self.assertNotIn("account", doc)
        self.assertFalse(doc["accountSpecificFieldsPublished"])
        self.assertEqual((doc["capturedCount"], doc["exclusionCount"], doc["exclusions"]), (5339, 0, []))
        rec = doc["rosterReconciliation"]
        self.assertEqual((rec["basis"], rec["addedCount"], rec["removedCount"]), ("REFERENCE_LIST", 0, 0))
        self.assertEqual(rec["removed"], [])
        self.assertEqual(b.margin_calls, 0)  # margin OFF by default
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        self.assertTrue(sealed["complete"])
        self.assertEqual(sealed["account"]["leverageInCents"], 3000)  # sealed only
        self.assertEqual(sealed["accountClassEvidence"]["value"], "RETAIL_ESMA_CONSISTENT")
        self.assertEqual(sealed["accountClassEvidence"]["status"], "NEDEMONSTRAT")

    def test_every_terms_record_is_dated_and_oos_labelled(self):
        doc, _ = self._run(FakeBroker(n=5339))
        self.assertEqual(doc["termsDating"], "OOS_DATED_TERMS")
        self.assertTrue(all(r["termsDating"] == "OOS_DATED_TERMS" and r["capturedAtUtc"] == "2025-12-31T00:00:00Z"
                            for r in doc["symbols"]))
        self.assertNotIn("leverageTiers", doc)  # m-10: tiers are sealed
        self.assertEqual(doc["leverageTiersOkCount"], doc["referencedLeverageIdCount"])
        dev, _ = self._run(FakeBroker(n=5339), ms=T_DEV)
        self.assertEqual(dev["termsDating"], "DEV_DATED_TERMS")
        self.assertTrue(all(r["termsDating"] == "DEV_DATED_TERMS" for r in dev["symbols"]))

    def test_oos_dating_boundary(self):
        self.assertEqual(u.terms_dating(u.DEV_END_MS), "OOS_DATED_TERMS")
        self.assertEqual(u.terms_dating(u.DEV_END_MS - 1), "DEV_DATED_TERMS")
        doc, _ = self._run(FakeBroker(n=5339))
        bad = json.loads(json.dumps(doc))
        bad["symbols"][0]["termsDating"] = "DEV_DATED_TERMS"
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, bad)
        bad = json.loads(json.dumps(doc))
        bad["symbols"][0]["capturedAtUtc"] = None
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, bad)

    def test_leverage_failure_makes_run_incomplete_with_closed_status_and_no_raw_text(self):
        doc, summary = self._run(FakeBroker(n=5339, lev_raise=2))
        self.assertFalse(summary["complete"])
        self.assertEqual(doc["schema"], u.INCOMPLETE_SCHEMA)
        u.validate_public(u.PUBLIC_INCOMPLETE_FILE, doc)
        self.assertEqual(doc["leverageIdStatusCounts"], {"FAILED_UNKNOWN": 1, "OK": 2})
        self.assertEqual(doc["incompleteReasons"], ["LEVERAGE_TIERS_MISSING"])
        bad = dict(doc, accountStatus=RAW_ERR)
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_INCOMPLETE_FILE, bad)
        self.assertNotIn("44556677", json.dumps(doc))
        self.assertNotIn("Traceback", json.dumps(doc))
        doc2, _ = self._run(FakeBroker(n=5339, lev_fail=3))
        self.assertEqual(doc2["leverageIdStatusCounts"], {"FAILED_ENTITY_NOT_FOUND": 1, "OK": 2})

    def test_symbol_failure_or_account_failure_is_incomplete(self):
        doc, s = self._run(FakeBroker(n=5339, fail_single={9}))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["symbolStatusCounts"]["FAILED_ENTITY_NOT_FOUND"], 1)
        b = FakeBroker(n=5339)
        b.trader_extended = lambda: (_ for _ in ()).throw(u.BatchFailure("CH_ACCESS_TOKEN_INVALID"))
        doc, s = self._run(b)
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["ACCOUNT_CAPTURE_FAILED"])
        self.assertNotIn("accountStatus", doc)

    def test_provider_no_details_is_complete_and_published(self):
        doc, s = self._run(FakeBroker(n=5339, missing={7}))
        self.assertTrue(s["complete"])
        row = next(r for r in doc["symbols"] if r["symbolId"] == 7)
        self.assertEqual(row["status"], "PROVIDER_NO_DETAILS")
        self.assertIsNone(row["minVolume"])
        self.assertNotIn("dynamicLeverageStatus", row)  # m-10: per-symbol leverage profile sealed
        self.assertEqual((doc["capturedCount"], doc["exclusionCount"]), (5338, 1))
        self.assertEqual(doc["exclusions"], [{"symbolId": 7, "code": "PROVIDER_NO_DETAILS"}])

    def test_margin_flag_is_sealed_only_and_oos_labelled(self):
        b = FakeBroker(n=5339)
        doc, s = self._run(b, capture_margin=True)
        self.assertEqual(b.margin_calls, 5339)
        self.assertNotIn("12.34", json.dumps(doc))
        self.assertFalse(doc["oosDatedWitnessPublished"])
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        em = sealed["terms"]["1"]["expectedMarginLadderOosDated"]
        self.assertEqual(em["termsDating"], "OOS_DATED_TERMS")
        self.assertEqual([pt["multiple"] for pt in em["points"]], [1, 2, 5, 10])
        self.assertEqual(doc["ladderCaptureStatusCounts"], {"OK": 5339})
        self.assertNotIn("buyMargin", json.dumps(doc))
        self.assertNotIn("sellMargin", json.dumps(doc))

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
        doc, _ = self._run(FakeBroker(n=5339))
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
        self.doc, _ = u.run_full_terms(FakeBroker(n=5339), self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)

    def test_no_price_margin_or_account_leverage_key_anywhere(self):
        keys = set(_walk_keys(self.doc))
        for spec in (u.TERMS_SPEC, u.ROW_SPEC, u.UNIVERSE_SPEC, u.INCOMPLETE_SPEC, u.UNIVERSE_INCOMPLETE_SPEC):
            for k in spec:
                self.assertIsNone(u._PRICE_KEY.search(k), k)
        for k in keys:
            self.assertNotRegex(k.lower(), r"(bid|ask|price|margin|notional|balance|spread|leverageincents|maxleverage)")
        self.assertNotIn("12.34", json.dumps(self.doc))
        self.assertFalse(self.doc["accountSpecificFieldsPublished"])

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
            "identity_int": lambda d: d["symbols"][0].__setitem__("maxVolume", ACCOUNT_ID),
            "identity_in_name": lambda d: d["symbols"][0].__setitem__("symbolName", "X%d" % ACCOUNT_ID),
            "bool_as_int": lambda d: d["symbols"][0].__setitem__("digits", True),
            "nan_swap": lambda d: d["symbols"][0].__setitem__("swapLong", float("nan")),
            "failed_row": lambda d: (d["symbols"][0].__setitem__("status", "FAILED_TIMEOUT"),
                                     d["symbolStatusCounts"].__setitem__("FAILED_TIMEOUT", 1),
                                     d["symbolStatusCounts"].__setitem__("CAPTURED", d["symbolStatusCounts"]["CAPTURED"] - 1)),
            "counts_lie": lambda d: d["symbolStatusCounts"].__setitem__("CAPTURED", 1),
            "complete_false": lambda d: d.__setitem__("complete", False),
            "account_leverage": lambda d: d.__setitem__("account", {"leverageInCents": 3000}),
            "witness_published": lambda d: d.__setitem__("oosDatedWitnessPublished", True),
            "lev_failed": lambda d: d.__setitem__("leverageTiersOkCount", 0),
            "lev_flag": lambda d: d.__setitem__("dynamicLeverageComplete", False),
            "roster_lie": lambda d: d.__setitem__("rosterCount", 5338),
            "dec_value": lambda d: d["symbols"][0].__setitem__("minVolumeUnits", "1e3"),
            "units_class_not_in_enum": lambda d: d["symbols"][0].__setitem__("minLotUnitsClass", "HUGE"),
            "dating_not_in_enum": lambda d: d["symbols"][0].__setitem__("termsDating", "LIVE_TERMS"),
        }
        for name, fn in cases.items():
            with self.subTest(case=name), self.assertRaises(u.UniverseLeak):
                u.validate_public(u.PUBLIC_TERMS_FILE, mutated(fn), [ACCOUNT_ID])
        with self.assertRaises(u.UniverseLeak):
            u.validate_public("public/other.json", self.doc)

    def test_failed_row_is_refused_by_its_own_check(self):
        for st in ("FAILED_TIMEOUT", "FAILED_ENTITY_NOT_FOUND"):
            d = json.loads(json.dumps(self.doc))
            d["symbols"][0]["status"] = st
            d["symbolStatusCounts"][st] = 1
            d["symbolStatusCounts"]["CAPTURED"] -= 1
            d["capturedCount"] -= 1
            with self.subTest(st=st), self.assertRaises(u.UniverseLeak) as cm:
                u.validate_public(u.PUBLIC_TERMS_FILE, d, [ACCOUNT_ID])
            self.assertEqual(str(cm.exception), "PUBLIC_TERMS_WITH_FAILED_SYMBOL")

    def test_identity_int_is_refused_by_the_forbidden_value_check(self):
        d = json.loads(json.dumps(self.doc))
        d["symbols"][0]["maxVolume"] = ACCOUNT_ID
        u.validate_public(u.PUBLIC_TERMS_FILE, d)  # without the identity list the value is just an int
        with self.assertRaises(u.UniverseLeak) as cm:
            u.validate_public(u.PUBLIC_TERMS_FILE, d, [ACCOUNT_ID])
        self.assertTrue(str(cm.exception).startswith("FORBIDDEN"), str(cm.exception))

    def test_price_like_keys_are_refused_even_if_allowlisted(self):
        for k in ("bidClose", "marginEur", "lastPrice", "notionalEur", "spreadPoints", "balance", "openMs"):
            with self.subTest(k=k), self.assertRaises(u.UniverseLeak):
                u._check({k: u.INT_}, {k: 1}, "$", set(), set())

    def test_hostile_names_are_withheld_not_published(self):
        d = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, d, True)
        names = {3: "AB<script>", 4: "x" * 60, 5: "token-EURUSD", 6: "deadbeefdeadbeefdeadbeef"}
        doc, _ = u.run_full_terms(FakeBroker(n=5339, names=names), d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        u.validate_public(u.PUBLIC_TERMS_FILE, doc)
        for sid in names:
            r = next(x for x in doc["symbols"] if x["symbolId"] == sid)
            self.assertEqual((r["symbolName"], r["nameWithheld"]), (None, True))


class DiscoveryTests(unittest.TestCase):
    def test_discovery_public_has_counts_only_and_seals_full_list(self):
        d = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, d, True)
        doc, summary = u.run_discovery(FakeBroker(n=5339), d, _wall(T_OOS))
        u.validate_public(u.PUBLIC_UNIVERSE_FILE, doc, [ACCOUNT_ID])
        txt = json.dumps(doc)
        self.assertNotIn("SYM1", txt)
        self.assertNotIn("free text", txt)
        self.assertNotIn("symbolId", txt)
        self.assertEqual(doc["rosterCount"], 5339)
        self.assertEqual(sum(x["symbols"] for x in doc["countsByAssetClass"]), 5339)
        self.assertEqual(sum(x["symbols"] for x in doc["countsByCategory"]), 5339)
        self.assertEqual(doc["unclassifiedCount"], 130)  # ids multiple of 41 -> unknown category, still counted
        self.assertIn("UNCLASSIFIED", {x["assetClassName"] for x in doc["countsByAssetClass"]})
        sealed = json.loads((d / "symbol_universe.json").read_text())
        self.assertEqual(len(sealed["symbols"]), 5339)
        self.assertEqual(sealed["symbols"][0]["symbolName"], "SYM1")
        bad = json.loads(txt)
        bad["countsByCategory"][0]["symbolName"] = "SYM1"
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_UNIVERSE_FILE, bad)


# ----------------------------------------------------------------------------- M-1 non-vacuity (DIRECTOR ask-qrouuf)
class NonVacuityTests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-d3c-nv-"))
        self.addCleanup(shutil.rmtree, self.d, True)

    def _run(self, b, **kw):
        return u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: 0, **kw)

    def test_common_helper_rejects_zero_negative_bool_and_non_int(self):
        for bad in (0, -1, True, None, "1", 1.0):
            with self.subTest(v=bad), self.assertRaises(pct.PublicTermsLeak):
                pct.require_nonvacuous(bad, "X")
        self.assertEqual(pct.require_nonvacuous(1, "X"), 1)
        with self.assertRaises(u.UniverseLeak):
            u._nonvacuous(0, "X")

    def test_C1_empty_roster_is_incomplete_in_both_lanes(self):
        doc, s = self._run(FakeBroker(n=0))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["schema"], u.INCOMPLETE_SCHEMA)
        self.assertTrue({"ROSTER_EMPTY", "NO_CAPTURED_SYMBOLS", "NO_LEVERAGE_IDS"}
                        <= set(doc["incompleteReasons"]))
        u.validate_public(u.PUBLIC_INCOMPLETE_FILE, doc)
        d0, s0 = u.run_discovery(FakeBroker(n=0), self.d, _wall(T_OOS))
        self.assertFalse(s0["complete"])
        self.assertIn("ROSTER_EMPTY", d0["incompleteReasons"])
        u.validate_public(u.PUBLIC_UNIVERSE_INCOMPLETE_FILE, d0)

    def test_C1_forged_vacuous_complete_documents_are_refused(self):
        doc, _ = self._run(FakeBroker(n=5339))
        forged = dict(json.loads(json.dumps(doc)), symbols=[], rosterCount=0, symbolStatusCounts={},
                      dynamicLeverageStatusCounts={}, leverageTiers=[], capturedCount=0, assetClassCounts=[])
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, forged)
        d0, _ = u.run_discovery(FakeBroker(n=5339), self.d, _wall(T_OOS))
        f0 = dict(json.loads(json.dumps(d0)), rosterCount=0, countsByAssetClass=[], countsByCategory=[],
                  enabledCount=0, rosterDeltaVsInventory=-5339)
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_UNIVERSE_FILE, f0)
        doc_i, _ = self._run(FakeBroker(n=0))
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_INCOMPLETE_FILE, dict(doc_i, incompleteReasons=[]))

    def test_C2_all_provider_no_details_is_never_complete(self):
        doc, s = self._run(FakeBroker(n=5339, missing=set(range(1, 5340))))
        self.assertFalse(s["complete"])
        self.assertIn("NO_CAPTURED_SYMBOLS", doc["incompleteReasons"])
        self.assertEqual((doc["capturedCount"], doc["exclusionCount"]), (0, 5339))

    def test_C3_no_leverage_id_referenced_is_never_complete(self):
        doc, s = self._run(FakeBroker(n=5339, no_lev=True))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["NO_LEVERAGE_IDS"])

    def test_C3b_every_referenced_leverage_id_needs_tiers(self):
        b = FakeBroker(n=5339)
        orig = b.dynamic_leverage
        b.dynamic_leverage = lambda lid: dict(orig(lid), tiers=[]) if lid == 2 else orig(lid)
        doc, s = self._run(b)
        self.assertFalse(s["complete"])
        self.assertIn("LEVERAGE_TIERS_MISSING", doc["incompleteReasons"])
        good, _ = self._run(FakeBroker(n=5339))
        forged = json.loads(json.dumps(good))
        forged["leverageTiersOkCount"] = forged["leverageTiersOkCount"] - 1
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, forged)
        extra = json.loads(json.dumps(good))
        extra["leverageTiers"] = []  # m-10: the sealed tier list itself is refused in clear
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_TERMS_FILE, extra)

    def test_no_percentage_tolerance_one_failed_symbol_of_1000(self):
        doc, s = self._run(FakeBroker(n=5339, fail_single={500}))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["SYMBOL_CAPTURE_FAILED"])
        self.assertEqual(u.terms_reasons([1, 2], {1: u.ST_CAPTURED, 2: u.ST_NO_DETAILS}, {1: {"leverageId": 1}},
                                         {1: {"status": "OK", "tiers": [1]}}, {"status": "OK"},
                                         u.roster_coverage([1, 2], frozenset({1, 2}) | frozenset(range(3, 5340)))),
                   ["ROSTER_DELTA_ABOVE_THRESHOLD", "EXCLUSIONS_ABOVE_THRESHOLD"])
        ids = list(range(1, 5340))
        self.assertEqual(u.terms_reasons(ids, {i: (u.ST_NO_DETAILS if i == 2 else u.ST_CAPTURED) for i in ids},
                                         {i: {"leverageId": 1} for i in ids if i != 2},
                                         {1: {"status": "OK", "tiers": [1]}}, {"status": "OK"},
                                         u.roster_coverage(ids, REF)), [])

    def test_exclusions_must_be_enumerated_with_code(self):
        doc, s = self._run(FakeBroker(n=5339, missing={3, 9}))
        self.assertTrue(s["complete"])
        u.validate_public(u.PUBLIC_TERMS_FILE, doc)
        for name, fn in {
            "dropped": lambda d: (d.__setitem__("exclusions", d["exclusions"][:1]), d.__setitem__("exclusionCount", 1)),
            "wrong_code": lambda d: d["exclusions"][0].__setitem__("code", "CAPTURED_FIELDS_ABSENT"),
            "captured_lie": lambda d: d.__setitem__("capturedCount", 40),
            "excluded_counted_captured": lambda d: (d["symbols"][2].__setitem__("status", "CAPTURED"),
                                                    d["symbolStatusCounts"].__setitem__("CAPTURED", 39),
                                                    d["symbolStatusCounts"].__setitem__("PROVIDER_NO_DETAILS", 1)),
        }.items():
            forged = json.loads(json.dumps(doc))
            fn(forged)
            with self.subTest(case=name), self.assertRaises(u.UniverseLeak):
                u.validate_public(u.PUBLIC_TERMS_FILE, forged)

    def test_forged_all_fields_absent_or_no_leverage_documents_are_refused(self):
        good, _ = self._run(FakeBroker(n=5339))
        absent = json.loads(json.dumps(good))
        for r in absent["symbols"]:
            r["status"] = "CAPTURED_FIELDS_ABSENT"
        absent["symbolStatusCounts"] = {"CAPTURED_FIELDS_ABSENT": 5339}
        absent["capturedCount"], absent["exclusionCount"] = 0, 5339
        absent["exclusions"] = [{"symbolId": r["symbolId"], "code": "CAPTURED_FIELDS_ABSENT"} for r in absent["symbols"]]
        with self.assertRaises(u.UniverseLeak) as cm:
            u.validate_public(u.PUBLIC_TERMS_FILE, absent)
        self.assertEqual(str(cm.exception), "NO_CAPTURED_SYMBOLS")
        nolev = json.loads(json.dumps(good))
        for r in nolev["symbols"]:
            r.update(leverageId=None)
        nolev["referencedLeverageIdCount"], nolev["leverageTiersOkCount"] = 0, 0
        nolev["dynamicLeverageStatusCounts"] = {"NOT_REQUESTED": 5339}
        with self.assertRaises(u.UniverseLeak) as cm:
            u.validate_public(u.PUBLIC_TERMS_FILE, nolev)
        self.assertEqual(str(cm.exception), "NO_LEVERAGE_IDS")

    def test_roster_coverage_exact_count_reference_list_or_unexplained(self):
        doc, s = self._run(FakeBroker(n=150), reference=None)
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["ROSTER_DRIFT_UNEXPLAINED"])
        self.assertEqual(doc["rosterReconciliationBasis"], "UNEXPLAINED")
        d0, s0 = u.run_discovery(FakeBroker(n=150), self.d, _wall(T_OOS), reference=None)
        self.assertFalse(s0["complete"])
        self.assertEqual(d0["incompleteReasons"], ["ROSTER_DRIFT_UNEXPLAINED"])
        d0, s0 = u.run_discovery(FakeBroker(n=5339), self.d, _wall(T_OOS), reference=None)
        self.assertTrue(s0["complete"])
        self.assertEqual(d0["rosterReconciliation"], {"basis": "COUNT_EQUALS_INVENTORY", "addedCount": 0, "removedCount": 0})
        u.validate_public(u.PUBLIC_UNIVERSE_FILE, d0)
        d0b = json.loads(json.dumps(d0))
        d0b["rosterReconciliation"]["basis"] = "UNEXPLAINED"
        with self.assertRaises(u.UniverseLeak):
            u.validate_public(u.PUBLIC_UNIVERSE_FILE, d0b)
        ref = frozenset(range(2, 5340)) | frozenset({5340})   # id 1 added, 5340 removed
        doc, s = self._run(FakeBroker(n=5339), reference=ref)
        self.assertTrue(s["complete"])
        rec = doc["rosterReconciliation"]
        self.assertEqual((rec["addedCount"], rec["removedCount"]), (1, 1))
        self.assertEqual(rec["added"], [{"symbolId": 1, "code": "ADDED_SINCE_REFERENCE"}])
        for name, fn in {
            "removed_truncated": lambda r: (r.__setitem__("removed", r["removed"][1:]), r.__setitem__("removedCount", 1)),
            "added_hidden": lambda r: (r.__setitem__("added", []), r.__setitem__("addedCount", 0)),
            "unexplained": lambda r: r.__setitem__("basis", "UNEXPLAINED"),
            "count_basis_with_lists": lambda r: r.__setitem__("basis", "COUNT_EQUALS_INVENTORY"),
            "removed_id_in_roster": lambda r: r["removed"].__setitem__(0, {"symbolId": 5, "code": "REMOVED_SINCE_REFERENCE"}),
        }.items():
            forged = json.loads(json.dumps(doc))
            fn(forged["rosterReconciliation"])
            with self.subTest(case=name), self.assertRaises(u.UniverseLeak):
                u.validate_public(u.PUBLIC_TERMS_FILE, forged)

    def test_reference_roster_loader_is_strict(self):
        f = self.d / "ref.json"
        self.assertIsNone(_LOAD_REF(self.d / "absent.json"))
        for bad in ({"schema": "x", "symbolIds": list(range(1, 5340))},
                    {"schema": u.REFERENCE_ROSTER_SCHEMA, "symbolIds": list(range(1, 5339))},
                    {"schema": u.REFERENCE_ROSTER_SCHEMA, "symbolIds": [1] * 5339},
                    {"schema": u.REFERENCE_ROSTER_SCHEMA, "symbolIds": [True] + list(range(2, 5340))}):
            f.write_text(json.dumps(bad))
            with self.subTest(bad=str(bad)[:40]), self.assertRaises(col.CollectionFailure):
                _LOAD_REF(f)
        f.write_text(json.dumps({"schema": u.REFERENCE_ROSTER_SCHEMA, "symbolIds": list(range(1, 5340))}))
        self.assertEqual(len(_LOAD_REF(f)), 5339)


# ----------------------------------------------------------------------------- m-6 duplicates, account surface
class DuplicateAndSurfaceTests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-d3c-dup-"))
        self.addCleanup(shutil.rmtree, self.d, True)

    def test_duplicate_symbol_in_roster_fails_both_lanes(self):
        for kind in ("id", "name"):
            b = FakeBroker(n=5339)
            light = b.light_symbols()
            dup = dict(light[3]) if kind == "id" else dict(light[3], symbolId=990001)  # V12: name duplicate, id NOT already in the roster
            b.light_symbols = lambda light=light, dup=dup: light + [dup]
            with self.subTest(kind=kind, lane="D3c"), self.assertRaises(col.CollectionFailure) as cm:
                u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)
            self.assertEqual(str(cm.exception), "MXM_UNIVERSE_DUPLICATE_SYMBOL")
            with self.subTest(kind=kind, lane="D0"), self.assertRaises(col.CollectionFailure):
                u.run_discovery(b, self.d, _wall(T_OOS))

    def test_duplicate_symbol_in_public_terms_fails(self):
        doc, _ = u.run_full_terms(FakeBroker(n=5339), self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        dup_name = json.loads(json.dumps(doc))
        dup_name["symbols"][1]["symbolName"] = dup_name["symbols"][0]["symbolName"]
        dup_id = json.loads(json.dumps(doc))
        dup_id["symbols"][1]["symbolId"] = dup_id["symbols"][0]["symbolId"]
        for forged in (dup_name, dup_id):
            with self.assertRaises(u.UniverseLeak) as cm:
                u.validate_public(u.PUBLIC_TERMS_FILE, forged)
            self.assertEqual(str(cm.exception), "DUPLICATE_SYMBOL")

    def test_account_specific_fields_never_public(self):
        full, _ = u.run_full_terms(FakeBroker(n=5339), self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        inc, _ = u.run_full_terms(FakeBroker(n=5339, lev_fail=1), self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        d0, _ = u.run_discovery(FakeBroker(n=5339), self.d, _wall(T_OOS))
        d0i, _ = u.run_discovery(FakeBroker(n=5339), self.d, _wall(T_OOS), reference=None)
        for doc in (full, inc, d0, d0i):
            self.assertFalse(set(_walk_keys(doc)) & u.ACCOUNT_SEALED_KEYS)
            self.assertNotIn("RETAIL_ESMA", json.dumps(doc))
        for spec in u.SPECS.values():
            self.assertFalse(set(_walk_keys(spec)) & u.ACCOUNT_SEALED_KEYS)
        for k in ("isLive", "isLimitedRisk", "accountClassEvidence", "leverageInCents", "balance", "accountId", "account"):
            forged = dict(full, **{k: None})
            with self.subTest(k=k), self.assertRaises(u.UniverseLeak) as cm:
                u.validate_public(u.PUBLIC_TERMS_FILE, forged)
            self.assertEqual(str(cm.exception), "ACCOUNT_FIELD_IN_PUBLIC")
            nested = json.loads(json.dumps(full))
            nested["symbols"][0][k] = None
            with self.assertRaises(u.UniverseLeak):
                u.validate_public(u.PUBLIC_TERMS_FILE, nested)
        self.assertEqual(full["termsDating"], "OOS_DATED_TERMS")  # OOS label kept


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
        out = self.tmp / ("out-" + lane + kw.pop("tag", ""))
        out.mkdir()
        (out / "revision.txt").write_text("a" * 40 + "\n")
        args = SimpleNamespace(lane=lane, recipient=str(self.tmp / "rcp"), out=str(out), no_seal=False,
                               capture_expected_margin=False, deadline_s=600)
        rc = u.collect(args, broker_factory=lambda: broker, seal_fn=self._seal, wall_ms=_wall(T_OOS), clock=lambda: 0)
        return rc, out

    def _hashes(self):
        return self.tmp / pct.FORBIDDEN_HASHES_FILE

    def test_F10_sealed_tier_guard_failure_fails_the_collection(self):
        # F10: if the tier-presence check on the SEALED payload fails, collect() must fail closed.
        b = FakeBroker(n=5339)
        rc, out = self._collect(u.LANE_TERMS, b)
        self.assertEqual(rc, 0)

        def boom(sealed, force=False):
            raise u.UniverseLeak("SEALED_LEVERAGE_TIERS_MISSING")
        with mock.patch.object(u, "check_sealed_terms_tiers", boom):
            rc, out = self._collect(u.LANE_TERMS, FakeBroker(n=5339), tag="-f10")
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())
        receipt = json.loads((out / "collection-failed.json").read_text())
        self.assertIn("MXM_UNIVERSE_SEALED_GUARD", receipt["code"])

    def test_terms_lane_end_to_end_passes_check_tree(self):
        b = FakeBroker(n=5339)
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
        rc, out = self._collect(u.LANE_DISCOVERY, FakeBroker(n=5339))
        self.assertEqual(rc, 0)
        self.assertEqual(u.check_tree(out, self._hashes()), 0)
        self.assertTrue((out / "sealed" / "symbol_universe.json.sealed").is_file())

    def test_partial_capture_fails_closed_keeps_sealed_partial_and_counts_only(self):
        rc, out = self._collect(u.LANE_TERMS, FakeBroker(n=5339, lev_raise=1))
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())
        self.assertTrue((out / u.PUBLIC_INCOMPLETE_FILE).is_file())
        self.assertFalse(json.loads((out / "manifest.json").read_text())["complete"])
        self.assertTrue(list((out / "sealed").glob("*.sealed")))
        self.assertEqual(u.check_tree(out, self._hashes()), 0)

    def test_fatal_failure_wipes_everything_and_writes_closed_receipt(self):
        b = FakeBroker(n=5339)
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
        rc = u.collect(args, broker_factory=lambda: FakeBroker(n=5339), seal_fn=boom, wall_ms=_wall(T_OOS), clock=lambda: 0)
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
            for opt in ("no_seal",):  # D21: the margin flag is a workflow input now; --no-seal stays refused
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
        rc, out = self._collect(u.LANE_TERMS, FakeBroker(n=5339))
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
        d["symbols"][0]["maxVolume"] = ACCOUNT_ID  # only the salted-hash scan can know this value
        (out / u.PUBLIC_TERMS_FILE).write_text(json.dumps(d))
        man = json.loads((out / "manifest.json").read_text())  # keep the manifest binding consistent (m-7 check)
        man["summary"]["publicSha256"] = col.sha256_file(out / u.PUBLIC_TERMS_FILE)
        (out / "manifest.json").write_text(json.dumps(man))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        with open(out / "SHA256SUMS", "a") as f:
            f.write("0" * 64 + "  revision.txt\n")
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        reset()
        self.assertEqual(u.check_tree(out, self._hashes()), 0)

    def test_m7_invalid_manifest_or_receipt_is_removed_and_never_published(self):
        rc, out = self._collect(u.LANE_TERMS, FakeBroker(n=5339))
        self.assertEqual(rc, 0)
        good = {p.relative_to(out).as_posix(): p.read_bytes() for p in out.rglob("*") if p.is_file()}

        def reset():
            shutil.rmtree(out)
            for rel, data in good.items():
                (out / rel).parent.mkdir(parents=True, exist_ok=True)
                (out / rel).write_bytes(data)

        def resum():
            with open(out / "SHA256SUMS", "w") as f:
                for p in sorted(out.rglob("*")):
                    if p.is_file() and p.name != "SHA256SUMS":
                        f.write("%s  %s\n" % (col.sha256_file(p), p.relative_to(out).as_posix()))

        # T1: invalid manifest -> guard fails AND the manifest (and every clear public file) is deleted
        man = json.loads((out / "manifest.json").read_text())
        man["summary"]["balance"] = 1
        (out / "manifest.json").write_text(json.dumps(man))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        self.assertFalse((out / "manifest.json").exists())
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())
        # T2: invalid receipt next to a valid tree -> deleted too
        reset()
        (out / "collection-failed.json").write_text(json.dumps({"status": "FAILED_CLOSED", "code": "x y z"}))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        self.assertFalse((out / "collection-failed.json").exists())
        self.assertFalse((out / "manifest.json").exists())
        # manifest claiming complete=false next to the VALID public file -> refused
        for name, fn in {
            "complete_flip": lambda m: (m.__setitem__("complete", False), m["summary"].__setitem__("complete", False)),
            "public_file_lie": lambda m: m["summary"].__setitem__("publicFile", u.PUBLIC_INCOMPLETE_FILE),
            "public_sha_lie": lambda m: m["summary"].__setitem__("publicSha256", "0" * 64),
            "lane_lie": lambda m: m.__setitem__("lane", u.LANE_DISCOVERY),
        }.items():
            reset()
            m = json.loads((out / "manifest.json").read_text())
            fn(m)
            (out / "manifest.json").write_text(json.dumps(m))
            resum()
            with self.subTest(case=name):
                self.assertEqual(u.check_tree(out, self._hashes()), 1)
                self.assertFalse((out / "manifest.json").exists())
        # neither manifest nor receipt -> ambiguous, refused
        reset()
        (out / "manifest.json").unlink()
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        # a valid receipt never travels with a clear public file
        reset()
        (out / "manifest.json").unlink()
        (out / "collection-failed.json").write_text(json.dumps({"status": "FAILED_CLOSED", "code": "MXM_X",
                                                                 "plaintextWiped": True, "readOnly": True, "orders": 0,
                                                                 "lane": u.LANE_TERMS}))
        resum()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())
        reset()
        self.assertEqual(u.check_tree(out, self._hashes()), 0)

    def test_discovery_incomplete_goes_counts_only_and_exits_1(self):
        with mock.patch.object(u, "load_reference_roster", lambda path=None: None):
            rc, out = self._collect(u.LANE_DISCOVERY, FakeBroker(n=60))
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_UNIVERSE_FILE).exists())
        inc = json.loads((out / u.PUBLIC_UNIVERSE_INCOMPLETE_FILE).read_text())
        self.assertEqual(inc["incompleteReasons"], ["ROSTER_DRIFT_UNEXPLAINED"])
        self.assertFalse(json.loads((out / "manifest.json").read_text())["complete"])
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
        # D21: wired as an input defaulting to OFF, plus the d3c_expected_margin profile.
        self.assertIn("capture_expected_margin", self.wf_text)
        self.assertIn("d3c_expected_margin", self.wf_text)
        self.assertIn("--capture-expected-margin", s["run"])
        self.assertIn('margin_args=()', s["run"])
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
        # m-7: no always() on the VALID path; the failure path is separate and needs an accepted tree
        ups = [x for x in steps if "upload-artifact" in str(x.get("uses", ""))]
        valid = [x for x in ups if "D0_symbol_universe" in x["if"] and "always()" not in x["if"]
                 and x["with"]["name"] == "mxm-broker-readonly-collection"]
        self.assertEqual(len(valid), 1)
        self.assertNotIn("always()", valid[0]["if"])
        self.assertTrue(valid[0]["if"].startswith("success() && "))
        fail = [x for x in ups if x["with"]["name"] == "mxm-broker-readonly-collection-incomplete"]
        self.assertEqual(len(fail), 1)
        self.assertIn("steps.universe_guard.outcome == 'success'", fail[0]["if"])
        self.assertIn("steps.universe_collect.outcome == 'failure'", fail[0]["if"])
        self.assertNotIn("always()", fail[0]["if"])
        legacy_up = [x for x in ups if "always()" in x["if"] and x["with"]["name"] == "mxm-broker-readonly-collection"]
        self.assertEqual(len(legacy_up), 1)
        self.assertIn("inputs.lane != 'D0_symbol_universe' && inputs.lane != 'D3c_full_universe_terms'", legacy_up[0]["if"])
        self.assertEqual(next(x for x in steps if "research.mxm_universe_collect check-tree" in str(x.get("run", "")))["id"],
                         "universe_guard")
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


# ----------------------------------------------------------------------------- follow-up #1308: M-2, m-9, m-11, I-9, m-10
class Followup1308Tests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-d3c-fu-"))
        self.addCleanup(shutil.rmtree, self.d, True)

    def _run(self, b, **kw):
        return u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: 0, **kw)

    def _code(self, rel, doc):
        try:
            u.validate_public(rel, doc)
        except u.UniverseLeak as exc:
            return str(exc)
        return None

    def test_constants_are_named_and_53(self):
        self.assertEqual((u.MAX_EXCLUDED_ABS, u.MAX_EXCLUDED_RATIO_PCT, u.MAX_ROSTER_DELTA_ABS), (53, 1, 53))
        self.assertIn("EXCLUSIONS_ABOVE_THRESHOLD", u.INCOMPLETE_REASONS)
        self.assertIn("ROSTER_DELTA_ABOVE_THRESHOLD", u.INCOMPLETE_REASONS)

    def test_M2_N2_one_captured_5338_excluded_is_incomplete(self):
        doc, s = self._run(FakeBroker(n=5339, missing=set(range(2, 5340))))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["schema"], u.INCOMPLETE_SCHEMA)
        self.assertIn("EXCLUSIONS_ABOVE_THRESHOLD", doc["incompleteReasons"])
        self.assertEqual((doc["capturedCount"], doc["exclusionCount"]), (1, 5338))

    def test_M2_boundary_53_complete_54_incomplete(self):
        doc, s = self._run(FakeBroker(n=5339, missing=set(range(1, 54))))
        self.assertTrue(s["complete"], doc.get("incompleteReasons"))
        self.assertEqual(doc["exclusionCount"], 53)
        u.validate_public(u.PUBLIC_TERMS_FILE, doc)
        doc, s = self._run(FakeBroker(n=5339, missing=set(range(1, 55))))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["EXCLUSIONS_ABOVE_THRESHOLD"])

    def test_M2_ratio_binds_when_roster_is_below_5300(self):
        # roster 5286 = 5339 - 53 removed (within m-9 bound): 53 exclusions pass the absolute bound but not 1%
        doc, s = self._run(FakeBroker(n=5286, missing=set(range(1, 54))))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["EXCLUSIONS_ABOVE_THRESHOLD"])
        doc, s = self._run(FakeBroker(n=5286, missing=set(range(1, 53))))
        self.assertTrue(s["complete"], doc.get("incompleteReasons"))

    def test_M2_validator_and_check_tree_reject_forged_complete_document(self):
        good, _ = self._run(FakeBroker(n=5339))
        forged = json.loads(json.dumps(good))
        for r in forged["symbols"][1:]:
            r["status"] = "PROVIDER_NO_DETAILS"
        forged["symbolStatusCounts"] = {"CAPTURED": 1, "PROVIDER_NO_DETAILS": 5338}
        forged["capturedCount"], forged["exclusionCount"] = 1, 5338
        forged["exclusions"] = [{"symbolId": r["symbolId"], "code": "PROVIDER_NO_DETAILS"} for r in forged["symbols"][1:]]
        self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, forged), "EXCLUSIONS_ABOVE_THRESHOLD")
        edge = json.loads(json.dumps(good))
        for r in edge["symbols"][:54]:
            r["status"] = "PROVIDER_NO_DETAILS"
        edge["symbolStatusCounts"] = {"CAPTURED": 5339 - 54, "PROVIDER_NO_DETAILS": 54}
        edge["capturedCount"], edge["exclusionCount"] = 5339 - 54, 54
        edge["exclusions"] = [{"symbolId": r["symbolId"], "code": "PROVIDER_NO_DETAILS"} for r in edge["symbols"][:54]]
        self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, edge), "EXCLUSIONS_ABOVE_THRESHOLD")

    def test_m9_degenerate_reference_roster_is_incomplete(self):
        for n, removed in ((1, 5338), (150, 5189)):
            doc, s = self._run(FakeBroker(n=n))
            self.assertFalse(s["complete"], n)
            self.assertIn("ROSTER_DELTA_ABOVE_THRESHOLD", doc["incompleteReasons"])
            self.assertEqual(doc["removedCount"], removed)
            d0, s0 = u.run_discovery(FakeBroker(n=n), self.d, _wall(T_OOS))
            self.assertFalse(s0["complete"], n)
            self.assertIn("ROSTER_DELTA_ABOVE_THRESHOLD", d0["incompleteReasons"])

    def test_m9_boundary_53_complete_54_incomplete_and_added_side(self):
        doc, s = self._run(FakeBroker(n=5286))
        self.assertTrue(s["complete"], doc.get("incompleteReasons"))
        doc, s = self._run(FakeBroker(n=5285))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["ROSTER_DELTA_ABOVE_THRESHOLD"])
        doc, s = self._run(FakeBroker(n=5392))
        self.assertTrue(s["complete"], doc.get("incompleteReasons"))
        doc, s = self._run(FakeBroker(n=5393))
        self.assertFalse(s["complete"])
        self.assertEqual(doc["incompleteReasons"], ["ROSTER_DELTA_ABOVE_THRESHOLD"])

    def test_m9_validator_rejects_forged_large_delta(self):
        good, _ = self._run(FakeBroker(n=5339))
        forged = json.loads(json.dumps(good))
        forged["symbols"] = forged["symbols"][:150]
        kept = {r["symbolId"] for r in forged["symbols"]}
        forged["rosterCount"] = 150
        forged["rosterDeltaVsInventory"] = 150 - 5339
        forged["capturedCount"] = 150
        forged["symbolStatusCounts"] = {"CAPTURED": 150}
        forged["dynamicLeverageStatusCounts"] = {"OK": 150}
        forged["assetClassCounts"] = []
        ac = {}
        for r in forged["symbols"]:
            ac[r["assetClassName"]] = ac.get(r["assetClassName"], 0) + 1
        forged["assetClassCounts"] = [{"assetClassName": k, "symbols": v} for k, v in sorted(ac.items())]
        forged["rosterReconciliation"] = {"basis": "REFERENCE_LIST", "addedCount": 0, "removedCount": 5339 - 150,
                                          "added": [],
                                          "removed": [{"symbolId": i, "code": "REMOVED_SINCE_REFERENCE"}
                                                       for i in range(1, 5340) if i not in kept]}
        self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, forged), "ROSTER_DELTA_ABOVE_THRESHOLD")

    def test_m11_duplicate_id_with_different_name_fails_both_lanes(self):
        b = FakeBroker(n=5339)
        light = b.light_symbols()
        dup = dict(light[3], symbolName="OTHERNAME")
        b.light_symbols = lambda: light + [dup]
        for lane, fn in (("D3c", lambda: u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)),
                         ("D0", lambda: u.run_discovery(b, self.d, _wall(T_OOS)))):
            with self.subTest(lane=lane), self.assertRaises(col.CollectionFailure) as cm:
                fn()
            self.assertEqual(str(cm.exception), "MXM_UNIVERSE_DUPLICATE_SYMBOL")

    def test_I9_sealed_keys_matched_after_normalization_and_recursively(self):
        full, _ = self._run(FakeBroker(n=5339))
        for k in ("Balance", "accountBalanceX", "account_id", "Max-Leverage", "BALANCE", "Account Id",
                  "swap_free", "Trader-Login", "is_live", "MoneyDigits"):
            top = dict(full, **{k: 1})
            with self.subTest(k=k, where="top"):
                self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, top), "ACCOUNT_FIELD_IN_PUBLIC")
            nested = json.loads(json.dumps(full))
            nested["symbols"][0][k] = 1
            with self.subTest(k=k, where="row"):
                self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, nested), "ACCOUNT_FIELD_IN_PUBLIC")
        deep = json.loads(json.dumps(full))
        deep["rosterReconciliation"]["nested"] = {"deeper": [{"Balance": 1}]}
        self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, deep), "ACCOUNT_FIELD_IN_PUBLIC")
        deep2 = json.loads(json.dumps(full))
        deep2["assetClassCounts"][0]["x"] = {"account_id": 5}
        self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, deep2), "ACCOUNT_FIELD_IN_PUBLIC")

    def test_I9_no_legitimate_public_key_is_refused(self):
        full, _ = self._run(FakeBroker(n=5339))
        inc, _ = self._run(FakeBroker(n=5339, lev_fail=1))
        d0, _ = u.run_discovery(FakeBroker(n=5339), self.d, _wall(T_OOS))
        d0i, _ = u.run_discovery(FakeBroker(n=150), self.d, _wall(T_OOS), reference=None)
        extra = u.SEALED_TERMS_ROW_FIELDS | u.SEALED_TERMS_DOC_FIELDS
        for doc in (full, inc, d0, d0i):
            for k in set(_walk_keys(doc)):
                self.assertFalse(pct.is_sealed_key(k, extra), k)
        for rel, doc in ((u.PUBLIC_TERMS_FILE, full), (u.PUBLIC_INCOMPLETE_FILE, inc), (u.PUBLIC_UNIVERSE_FILE, d0),
                         (u.PUBLIC_UNIVERSE_INCOMPLETE_FILE, d0i)):
            u.validate_public(rel, doc)

    def test_m10_commission_swap_profile_and_tiers_are_sealed_not_public(self):
        full, _ = self._run(FakeBroker(n=5339))
        keys = set(_walk_keys(full))
        sealed_fields = sorted(u.SEALED_TERMS_ROW_FIELDS | u.SEALED_TERMS_DOC_FIELDS)
        self.assertFalse(keys & set(sealed_fields))
        self.assertIn("leverageId", full["symbols"][0])  # m-12: public as per-run ordinal (raw ID SEALED)
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        row = next(iter(sealed["terms"].values()))
        for f in ("commissionType", "swapLong", "swapShort", "leverageId"):
            self.assertIn(f, row)
        self.assertTrue(sealed["leverage"])
        for f in sealed_fields:
            forged = json.loads(json.dumps(full))
            forged["symbols"][0][f] = 1
            with self.subTest(field=f, where="row"):
                self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, forged), "ACCOUNT_FIELD_IN_PUBLIC")
        for f in ("leverageTiers", "dynamicLeverageTiers"):
            with self.subTest(field=f, where="top"):
                self.assertEqual(self._code(u.PUBLIC_TERMS_FILE, dict(full, **{f: []})), "ACCOUNT_FIELD_IN_PUBLIC")
        self.assertEqual((full["referencedLeverageIdCount"], full["leverageTiersOkCount"]), (3, 3))

    def test_m10_tier_presence_runs_on_sealed_payload(self):
        self._run(FakeBroker(n=5339))
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        u.check_sealed_terms_tiers(sealed)
        lid = next(iter(sealed["leverage"]))
        for mut in (lambda s: s["leverage"].pop(lid),
                    lambda s: s["leverage"][lid].__setitem__("tiers", []),
                    lambda s: s["leverage"][lid].__setitem__("status", "FAILED_TIMEOUT")):
            bad = json.loads(json.dumps(sealed))
            mut(bad)
            with self.assertRaises(u.UniverseLeak):
                u.check_sealed_terms_tiers(bad)
        u.check_sealed_terms_tiers(dict(sealed, complete=False, leverage={}))


# ----------------------------------------------------------------------------- DIRECTOR ask-d22ht4 / ask-6ufjz5
class RosterIncompleteLabelTests(CollectAndTreeTests):
    _seq = 0

    def _absent(self, broker, lane=None):
        RosterIncompleteLabelTests._seq += 1
        with mock.patch.object(u, "load_reference_roster", lambda path=None: None):
            return self._collect(lane or u.LANE_TERMS, broker, tag=str(RosterIncompleteLabelTests._seq))

    def test_reference_absent_small_drift_publishes_labelled_table_not_valid(self):
        rc, out = self._absent(FakeBroker(n=5345))
        self.assertEqual(rc, 1)  # stays INCOMPLETE: never the VALID upload
        self.assertFalse((out / u.PUBLIC_TERMS_FILE).exists())
        self.assertFalse((out / u.PUBLIC_INCOMPLETE_FILE).exists())
        doc = json.loads((out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).read_text())
        self.assertEqual(doc["rosterStatus"], "INCOMPLETE_ROSTER_REFERENCE_ABSENT")
        self.assertIs(doc["complete"], False)
        self.assertEqual(doc["incompleteReasons"], ["ROSTER_DRIFT_UNEXPLAINED"])
        self.assertEqual(len(doc["symbols"]), 5345)
        row = doc["symbols"][0]
        for k in ("minVolumeUnits", "stepVolumeUnits", "maxVolume", "lotSize", "microContract", "minLotUnitsClass"):
            self.assertIn(k, row)
        for k in ("commission", "swapLong", "minCommission", "dynamicLeverageStatus"):
            self.assertNotIn(k, row)
        self.assertFalse(json.loads((out / "manifest.json").read_text())["complete"])
        self.assertEqual(u.check_tree(out, self._hashes()), 0)

    def test_second_reason_keeps_counts_only(self):
        rc, out = self._absent(FakeBroker(n=5345, lev_fail=1))
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).exists())
        inc = json.loads((out / u.PUBLIC_INCOMPLETE_FILE).read_text())
        self.assertNotIn("symbols", inc)
        self.assertGreaterEqual(len(inc["incompleteReasons"]), 2)

    def test_drift_above_53_keeps_counts_only(self):
        rc, out = self._absent(FakeBroker(n=5339 + 54))
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).exists())
        self.assertTrue((out / u.PUBLIC_INCOMPLETE_FILE).exists())

    def test_label_missing_or_other_reason_is_rejected_by_check_tree(self):
        rc, out = self._absent(FakeBroker(n=5345))
        p = out / u.PUBLIC_ROSTER_INCOMPLETE_FILE
        doc = json.loads(p.read_text())
        bad = dict(doc)
        del bad["rosterStatus"]
        p.write_text(json.dumps(bad))
        _rewrite_sums(out)
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        rc, out = self._absent(FakeBroker(n=5345))
        p = out / u.PUBLIC_ROSTER_INCOMPLETE_FILE
        doc = json.loads(p.read_text())
        doc["incompleteReasons"] = ["ROSTER_DRIFT_UNEXPLAINED", "ACCOUNT_CAPTURE_FAILED"]
        p.write_text(json.dumps(doc))
        _rewrite_sums(out)
        self.assertEqual(u.check_tree(out, self._hashes()), 1)
        self.assertFalse((out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).exists())

    def test_labelled_table_under_valid_file_name_is_rejected(self):
        rc, out = self._absent(FakeBroker(n=5345))
        src = out / u.PUBLIC_ROSTER_INCOMPLETE_FILE
        (out / u.PUBLIC_TERMS_FILE).write_text(src.read_text())
        src.unlink()
        self.assertEqual(u.check_tree(out, self._hashes()), 1)

    def test_workflow_uploads_labelled_table_under_distinct_name(self):
        t = (ROOT / ".github" / "workflows" / "mxm-broker-readonly-collection.yml").read_text()
        self.assertIn("name: mxm-broker-readonly-collection-roster-incomplete", t)
        self.assertIn("hashFiles('broker-collection/public/public_full_universe_terms_roster_incomplete.json') != ''", t)
        valid = t.split("D0/D3c upload VALID")[1].split("- name:")[0]
        self.assertNotIn("roster-incomplete", valid)


class MarginLadderTests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-d21-"))
        self.addCleanup(shutil.rmtree, self.d, True)

    def test_ladder_volumes_step_aligned_and_bounded(self):
        self.assertEqual(u.margin_ladder_volumes(1000, 1000, 10**10), [(1, 1000), (2, 2000), (5, 5000), (10, 10000)])
        self.assertEqual(u.margin_ladder_volumes(1000, 1000, 5000), [(1, 1000), (2, 2000), (5, 5000)])
        self.assertEqual(u.margin_ladder_volumes(300, 200, 10**6), [(1, 300), (2, 500), (5, 1500), (10, 2900)])
        self.assertEqual(u.margin_ladder_volumes(None, 1, 10), [])

    def test_one_request_per_symbol_and_values_sealed(self):
        b = FakeBroker(n=5339)
        doc, s = u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: 0, capture_margin=True)
        self.assertEqual(b.margin_calls, 5339)
        self.assertTrue(all(len(v) == 4 for _, v in b.margin_volumes))
        sealed = json.loads((self.d / "full_universe_terms.json").read_text())
        self.assertIn("expectedMarginLadderOosDated", sealed["terms"]["1"])
        self.assertNotIn("buyMargin", json.dumps(doc))
        self.assertEqual(doc["ladderCaptureStatusCounts"], {"OK": 5339})

    def test_budget_exhausted_marks_remaining_not_captured_without_exclusion(self):
        b = FakeBroker(n=5339)
        ticks = iter([0] * 6 + [10**9] * 20000)
        doc, s = u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: next(ticks), capture_margin=True,
                                  deadline_s=100)
        counts = doc.get("ladderCaptureStatusCounts", {})
        self.assertGreater(counts.get("MARGIN_NOT_CAPTURED", 0), 0)
        self.assertNotIn("MARGIN_NOT_CAPTURED", json.dumps(doc.get("exclusions", [])))
        self.assertLessEqual(doc.get("exclusionCount", 0), u.MAX_EXCLUDED_ABS)

    def test_margin_off_counts_not_requested(self):
        b = FakeBroker(n=5339)
        doc, s = u.run_full_terms(b, self.d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        self.assertEqual(b.margin_calls, 0)
        self.assertEqual(doc["ladderCaptureStatusCounts"], {"NOT_REQUESTED": 5339})


class LotDiffTests(unittest.TestCase):
    def test_identical_tables_have_zero_differences_and_change_is_finding(self):
        from research import mxm_universe_lot_diff as ld
        d = Path(tempfile.mkdtemp(prefix="mxm-lotdiff-"))
        self.addCleanup(shutil.rmtree, d, True)
        b = FakeBroker(n=5339)
        doc, _ = u.run_full_terms(b, d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        a = d / "a.json"
        c = d / "b.json"
        a.write_text(json.dumps(doc))
        c.write_text(json.dumps(doc))
        self.assertEqual(ld.main([str(a), str(c)]), 0)
        doc2 = json.loads(json.dumps(doc))
        doc2["symbols"][0]["lotSize"] = (doc2["symbols"][0]["lotSize"] or 0) + 1
        c.write_text(json.dumps(doc2))
        self.assertEqual(ld.main([str(a), str(c)]), 1)


class BrokerEvidenceRuleTests(unittest.TestCase):
    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-evidence-"))
        self.addCleanup(shutil.rmtree, self.d, True)

    def test_client_exception_is_internal_status_not_provider_no_details(self):
        b = FakeBroker(n=5339)
        orig = b.symbol_details_batch

        def boom(ids):
            if 4 in ids:
                raise RuntimeError("client parse failure")
            return orig(ids)
        b.symbol_details_batch = boom
        rows, statuses, stats = u.capture_symbol_details(u._Session(b, 0, None, lambda: 0), list(range(1, 5340)), _wall(T_OOS))
        self.assertTrue(statuses[4].startswith("FAILED_"), statuses[4])
        self.assertNotEqual(statuses[4], "PROVIDER_NO_DETAILS")
        self.assertNotIn(statuses[4], u.EXCLUSION_STATUSES)

    def test_successful_single_response_without_symbol_is_provider_no_details(self):
        b = FakeBroker(n=5339, missing={7})
        rows, statuses, stats = u.capture_symbol_details(u._Session(b, 0, None, lambda: 0), list(range(1, 5340)), _wall(T_OOS))
        self.assertEqual(statuses[7], "PROVIDER_NO_DETAILS")


class ExclusionBoundComponentTests(unittest.TestCase):
    def test_captured_bound_is_independent_of_excluded_count(self):
        # F04: captured < roster - 53 must trip the bound even when excluded itself is small (failed symbols present).
        self.assertTrue(u.exclusions_above_threshold(5200, 10, 5339))
        self.assertFalse(u.exclusions_above_threshold(5286, 10, 5339))
        self.assertFalse(u.exclusions_above_threshold(5286, 53, 5339))


def _rewrite_manifest_sha(out, rel):
    mp = Path(out) / "manifest.json"
    m = json.loads(mp.read_text())
    m["summary"]["publicSha256"] = hashlib.sha256((Path(out) / rel).read_bytes()).hexdigest()
    mp.write_text(json.dumps(m))


def _rewrite_sums(out):
    lines = []
    for f in sorted(Path(out).rglob("*")):
        if f.is_file() and f.name != "SHA256SUMS":
            lines.append("%s  %s" % (hashlib.sha256(f.read_bytes()).hexdigest(), f.relative_to(out).as_posix()))
    (Path(out) / "SHA256SUMS").write_text("\n".join(lines) + "\n")


class RosterIncompleteGuardTests(RosterIncompleteLabelTests):
    def test_Q04_other_reason_rejected_even_with_valid_checksums(self):
        rc, out = self._absent(FakeBroker(n=5345))
        p = out / u.PUBLIC_ROSTER_INCOMPLETE_FILE
        doc = json.loads(p.read_text())
        doc["incompleteReasons"] = ["ROSTER_DRIFT_UNEXPLAINED", "ACCOUNT_CAPTURE_FAILED"]
        p.write_text(json.dumps(doc))
        _rewrite_manifest_sha(out, u.PUBLIC_ROSTER_INCOMPLETE_FILE)
        _rewrite_sums(out)
        self.assertEqual(u.check_tree(out, self._hashes()), 1)

    def test_Q05_labelled_drift_above_53_rejected_by_check_tree(self):
        rc, out = self._absent(FakeBroker(n=5345))
        p = out / u.PUBLIC_ROSTER_INCOMPLETE_FILE
        doc = json.loads(p.read_text())
        # consistent forgery: 5393 rows so rosterCount/delta agree, only the drift bound can reject
        extra = []
        for k in range(5393 - len(doc["symbols"])):
            row = dict(doc["symbols"][0])
            row["symbolId"] = 900000 + k
            row["symbolName"] = "EXTRA%d" % k
            extra.append(row)
        doc["symbols"] = doc["symbols"] + extra
        counts = dict(doc["symbolStatusCounts"])
        for row in extra:
            counts[row["status"]] = counts.get(row["status"], 0) + 1
        doc["symbolStatusCounts"] = counts
        lv = dict(doc["dynamicLeverageStatusCounts"])
        k0 = next(iter(lv))
        lv[k0] += len(extra)
        doc["dynamicLeverageStatusCounts"] = lv
        doc["rosterCount"] = len(doc["symbols"])
        doc["capturedCount"] = sum(1 for row in doc["symbols"] if row["status"] == "CAPTURED")
        doc["rosterDeltaVsInventory"] = doc["rosterCount"] - u.INVENTORY_REFERENCE_COUNT
        p.write_text(json.dumps(doc))
        _rewrite_manifest_sha(out, u.PUBLIC_ROSTER_INCOMPLETE_FILE)
        _rewrite_sums(out)
        self.assertEqual(u.check_tree(out, self._hashes()), 1)

    def test_Q01_account_failure_with_absent_reference_keeps_counts_only(self):
        b = FakeBroker(n=5345)
        b.trader_extended = lambda: (_ for _ in ()).throw(u.BatchFailure("CH_ACCESS_TOKEN_INVALID"))
        rc, out = self._absent(b)
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).exists())
        inc = json.loads((out / u.PUBLIC_INCOMPLETE_FILE).read_text())
        self.assertIn("ACCOUNT_CAPTURE_FAILED", inc["incompleteReasons"])
        self.assertIn("ROSTER_DRIFT_UNEXPLAINED", inc["incompleteReasons"])


# ----------------------------------------------------------------------------- AUDITOR #1317: m-12 (leverageId ordinal) and m-13 (S4)
RAW_LEV_A = {1: 730001, 2: 730002, 3: 730003}
RAW_LEV_B = {1: 990101, 2: 990102, 3: 990103}  # same grouping and order, different raw IDs


class RawLevBroker(FakeBroker):
    """FakeBroker whose raw leverageIds are large broker-like values (never equal to a 1..k ordinal)."""

    def __init__(self, n=5339, *, lev_map=None, **kw):
        super().__init__(n=n, **kw)
        self.lev_map = dict(lev_map or RAW_LEV_A)

    def symbol_details_batch(self, ids):
        rows = super().symbol_details_batch(ids)
        for r in rows:
            if r.get("leverageId") is not None:
                r["leverageId"] = self.lev_map[r["leverageId"]]
        return rows


class LeverageOrdinalM12Tests(unittest.TestCase):
    _seq = 0
    setUpClass = classmethod(CollectAndTreeTests.setUpClass.__func__)
    setUp = CollectAndTreeTests.setUp
    _seal = CollectAndTreeTests._seal
    _collect = CollectAndTreeTests._collect

    def _collect_logged(self, broker, absent=False):
        import contextlib
        import io
        LeverageOrdinalM12Tests._seq += 1
        buf_out, buf_err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(buf_out), contextlib.redirect_stderr(buf_err):
            if absent:
                with mock.patch.object(u, "load_reference_roster", lambda path=None: None):
                    rc, out = self._collect(u.LANE_TERMS, broker, tag="-m12-%d" % LeverageOrdinalM12Tests._seq)
            else:
                rc, out = self._collect(u.LANE_TERMS, broker, tag="-m12-%d" % LeverageOrdinalM12Tests._seq)
        return rc, out, buf_out.getvalue() + buf_err.getvalue()

    @staticmethod
    def _clear_blob(out: Path) -> bytes:
        # everything except the sealed payload (raw IDs legitimately live only there)
        return b"\n".join(p.read_bytes() for p in sorted(out.rglob("*"))
                          if p.is_file() and "sealed" not in p.relative_to(out).parts)

    def _assert_ordinals(self, doc, raw_map):
        vals = [r["leverageId"] for r in doc["symbols"] if r["leverageId"] is not None]
        self.assertTrue(vals)
        self.assertEqual(sorted(set(vals)), list(range(1, len(set(vals)) + 1)))
        self.assertEqual(len(set(vals)), len(raw_map))
        # grouping preserved: symbols sharing a raw ID share an ordinal, distinct raw IDs get distinct ordinals
        by_raw = {}
        for r in doc["symbols"]:
            raw = raw_map[1 + r["symbolId"] % 3]
            by_raw.setdefault(raw, set()).add(r["leverageId"])
        self.assertTrue(all(len(v) == 1 for v in by_raw.values()))
        self.assertEqual(len({next(iter(v)) for v in by_raw.values()}), len(by_raw))
        # DIRECTOR MC-97: ordinal order follows the minimum symbolId of each leverage group, not the raw ID order
        min_sid = {}
        for r in doc["symbols"]:
            raw = raw_map[1 + r["symbolId"] % 3]
            min_sid[raw] = min(min_sid.get(raw, r["symbolId"]), r["symbolId"])
        order = [next(iter(by_raw[k])) for k in sorted(by_raw, key=lambda k: min_sid[k])]
        self.assertEqual(order, list(range(1, len(by_raw) + 1)))  # min symbolId ascending -> ordinal ascending
        by_raw_order = [next(iter(by_raw[k])) for k in sorted(by_raw)]
        self.assertNotEqual(by_raw_order, sorted(by_raw_order))  # fixture: raw-ID order differs from min-symbolId order

    def _check_mode(self, absent):
        rel = u.PUBLIC_ROSTER_INCOMPLETE_FILE if absent else u.PUBLIC_TERMS_FILE
        n = 5345 if absent else 5339
        rc_a, out_a, log_a = self._collect_logged(RawLevBroker(n=n, lev_map=RAW_LEV_A), absent)
        rc_b, out_b, log_b = self._collect_logged(RawLevBroker(n=n, lev_map=RAW_LEV_B), absent)
        self.assertEqual(rc_a, 1 if absent else 0)
        self.assertEqual(rc_b, rc_a)
        doc_a = json.loads((out_a / rel).read_text())
        doc_b = json.loads((out_b / rel).read_text())
        self._assert_ordinals(doc_a, RAW_LEV_A)
        self._assert_ordinals(doc_b, RAW_LEV_B)
        # raw leverageId never in public output, manifest or logs
        for out, log, raw_map in ((out_a, log_a, RAW_LEV_A), (out_b, log_b, RAW_LEV_B)):
            blob = self._clear_blob(out) + log.encode()
            for raw in raw_map.values():
                self.assertNotIn(str(raw).encode(), blob, raw)
            sealed_files = list((out / "sealed").glob("*"))
            self.assertTrue(sealed_files)
        # raw ID is kept in the sealed plaintext (before sealing) -- checked through run_full_terms below
        # differential m-10 extension: changing the raw IDs (same grouping) leaves public + manifest byte-identical
        self.assertEqual((out_a / rel).read_bytes(), (out_b / rel).read_bytes())
        man_a = json.loads((out_a / "manifest.json").read_text())
        man_b = json.loads((out_b / "manifest.json").read_text())
        for man in (man_a, man_b):
            for f in man["files"].values():
                # digests of the SEALED payload (plaintext + ciphertext) legitimately change with the raw IDs;
                # they are not public data. Everything else in the manifest must be byte-identical.
                f.pop("sealedSha256", None)
                f.pop("plainSha256", None)
        self.assertEqual(man_a, man_b)
        self.assertEqual(log_a, log_b)
        # deterministic per run: same input -> same ordinal assignment
        _, out_a2, _ = self._collect_logged(RawLevBroker(n=n, lev_map=RAW_LEV_A), absent)
        self.assertEqual([r["leverageId"] for r in json.loads((out_a2 / rel).read_text())["symbols"]],
                         [r["leverageId"] for r in doc_a["symbols"]])
        # validator refuses a public document carrying raw IDs
        forged = json.loads(json.dumps(doc_a))
        for r in forged["symbols"]:
            if r["leverageId"] is not None:
                r["leverageId"] = RAW_LEV_A[r["leverageId"]]
        with self.assertRaises(u.UniverseLeak) as cm:
            u.validate_public(rel, forged)
        self.assertEqual(str(cm.exception), "LEVERAGE_ID_NOT_PER_RUN_ORDINAL")

    def test_m12_complete_mode_raw_leverage_id_sealed_ordinal_public(self):
        self._check_mode(absent=False)

    def test_m12_labelled_mode_raw_leverage_id_sealed_ordinal_public(self):
        self._check_mode(absent=True)

    def test_m12_sealed_payload_keeps_raw_leverage_id_and_ordinal_map_is_sorted(self):
        d = Path(tempfile.mkdtemp(prefix="mxm-m12-"))
        self.addCleanup(shutil.rmtree, d, True)
        u.run_full_terms(RawLevBroker(n=5339), d, wall_ms=_wall(T_OOS), clock=lambda: 0)
        sealed = json.loads((d / "full_universe_terms.json").read_text())
        raw = {v["leverageId"] for v in sealed["terms"].values() if v.get("leverageId") is not None}
        self.assertEqual(raw, set(RAW_LEV_A.values()))
        # DIRECTOR MC-97: ordered by min symbolId per group (group of 730002 has the smallest symbolId here)
        self.assertEqual(u.leverage_ordinal_map(sealed["terms"]), {730002: 1, 730003: 2, 730001: 3})
        self.assertEqual(u.leverage_ordinal_map({"1": {"symbolId": 1, "leverageId": 9},
                                                 "2": {"symbolId": 2, "leverageId": 4},
                                                 "3": {"symbolId": 3, "leverageId": None}, "4": {}}), {9: 1, 4: 2})
        # deterministic: independent of dict insertion order
        shuffled = dict(reversed(list(sealed["terms"].items())))
        self.assertEqual(u.leverage_ordinal_map(shuffled), u.leverage_ordinal_map(sealed["terms"]))


class LeverageOrdinalO2Tests(LeverageOrdinalM12Tests):
    """O2 (AUDITOR delta #1317 f2ea3e70): small NON-CONTIGUOUS raw leverageIds {7, 11, 13}. A mutant that publishes
    the raw ID directly is indistinguishable from an ordinal when raw IDs are large only if the check is weak; with
    small raw IDs the public values {7, 11, 13} are not 1..k, so both the builder mapping and the validator are pinned."""
    RAW_O2 = {1: 7, 2: 11, 3: 13}

    def _run_o2(self, absent):
        rel = u.PUBLIC_ROSTER_INCOMPLETE_FILE if absent else u.PUBLIC_TERMS_FILE
        n = 5345 if absent else 5339
        rc, out, log = self._collect_logged(RawLevBroker(n=n, lev_map=self.RAW_O2), absent)
        self.assertEqual(rc, 1 if absent else 0)
        doc = json.loads((out / rel).read_text())
        self._assert_ordinals(doc, self.RAW_O2)
        vals = sorted({r["leverageId"] for r in doc["symbols"] if r["leverageId"] is not None})
        self.assertEqual(vals, [1, 2, 3])
        self.assertEqual(len({r["leverageId"] for r in doc["symbols"] if r["leverageId"] is not None}),
                         doc["referencedLeverageIdCount"])
        # same grouping with large raw IDs -> identical public rows (differential)
        rc_b, out_b, _ = self._collect_logged(RawLevBroker(n=n, lev_map=RAW_LEV_A), absent)
        self.assertEqual(rc_b, rc)
        doc_b = json.loads((out_b / rel).read_text())
        self.assertEqual([r["leverageId"] for r in doc["symbols"]], [r["leverageId"] for r in doc_b["symbols"]])
        # validator rejects the raw small IDs written back into the public document
        forged = json.loads(json.dumps(doc))
        for r in forged["symbols"]:
            if r["leverageId"] is not None:
                r["leverageId"] = self.RAW_O2[r["leverageId"]]
        with self.assertRaises(u.UniverseLeak) as cm:
            u.validate_public(rel, forged)
        self.assertEqual(str(cm.exception), "LEVERAGE_ID_NOT_PER_RUN_ORDINAL")
        # and a non-contiguous ordinal set {2, 3, 4} / gap {1, 2, 4}
        for shift in (1,):
            forged = json.loads(json.dumps(doc))
            for r in forged["symbols"]:
                if r["leverageId"] is not None:
                    r["leverageId"] += shift
            with self.assertRaises(u.UniverseLeak) as cm:
                u.validate_public(rel, forged)
            self.assertEqual(str(cm.exception), "LEVERAGE_ID_NOT_PER_RUN_ORDINAL")

    def test_o2_complete_mode_small_noncontiguous_raw_ids(self):
        self._run_o2(absent=False)

    def test_o2_labelled_mode_small_noncontiguous_raw_ids(self):
        self._run_o2(absent=True)

    def test_o2_ordinal_map_small_noncontiguous(self):
        # small non-contiguous raw IDs; ordinal by min symbolId: 11 (sid 1) -> 1, 13 (sid 2) -> 2, 7 (sid 3, 5) -> 3
        self.assertEqual(u.leverage_ordinal_map({"x": {"symbolId": 2, "leverageId": 13},
                                                 "y": {"symbolId": 5, "leverageId": 7},
                                                 "z": {"symbolId": 1, "leverageId": 11},
                                                 "w": {"symbolId": 3, "leverageId": 7}}),
                         {11: 1, 13: 2, 7: 3})


class SealedTiersLabelledM13Tests(unittest.TestCase):
    setUpClass = classmethod(CollectAndTreeTests.setUpClass.__func__)
    setUp = CollectAndTreeTests.setUp
    _seal = CollectAndTreeTests._seal
    _collect = CollectAndTreeTests._collect
    _absent = RosterIncompleteLabelTests._absent

    def test_m13_labelled_mode_sealed_tier_loss_after_build_fails_closed(self):
        # m-13 (S4): in labelled mode the sealed payload has complete=false, so the publication-time tier check in
        # collect() only runs because it is forced. Simulate a sealed payload that loses a tier list after
        # run_full_terms built the labelled table; collect() must fail closed with SEALED_LEVERAGE_TIERS_MISSING.
        orig = u.run_full_terms

        def drop_tiers(b, plain, **kw):
            doc, summary = orig(b, plain, **kw)
            p = Path(plain) / "full_universe_terms.json"
            sealed = json.loads(p.read_text())
            self.assertIs(sealed["complete"], False)
            lid = next(iter(sealed["leverage"]))
            sealed["leverage"][lid]["tiers"] = []
            p.write_text(json.dumps(sealed))
            return doc, summary

        with mock.patch.object(u, "run_full_terms", drop_tiers):
            rc, out = self._absent(FakeBroker(n=5345))
        self.assertEqual(rc, 1)
        self.assertFalse((out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).exists())
        receipt = json.loads((out / "collection-failed.json").read_text())
        self.assertEqual(receipt["code"], "MXM_UNIVERSE_SEALED_GUARD:SEALED_LEVERAGE_TIERS_MISSING")


if __name__ == "__main__":
    unittest.main()
