#!/usr/bin/env python3
"""MXM D0 / D3c - expanded-universe, strictly READ-ONLY broker metadata collector (Dev contract metadata only).

Lanes of .github/workflows/mxm-broker-readonly-collection.yml served by this module (protected environment
mxm-r3-pepperstone-v1, run_attempt == 1, read-only token lane, sealed to the run-bound custody recipient):

  D0_symbol_universe       ProtoOASymbolsListReq + ProtoOASymbolCategoryListReq + ProtoOAAssetClassListReq.
                           The FULL list (ids, names, categories, asset classes, descriptions) is sealed;
                           the clear file public/public_symbol_universe_counts.json carries ONLY counts per
                           asset class / category (no symbol name, no id). Discovery is the source, so there is
                           no fail-on-unknown-name: every roster row is classified or counted as UNCLASSIFIED.
  D3c_full_universe_terms  every live roster symbol (~5339): ProtoOASymbolByIdReq in batches of <= 50 ids,
                           ProtoOAGetDynamicLeverageByIDReq once per DISTINCT leverageId (the request carries no
                           price field), ProtoOATraderReq (extended account capture), ProtoOAAssetListReq.
                           ProtoOAExpectedMarginReq is OFF by default (--capture-expected-margin, never wired in
                           the workflow): margin is price dependent at the capture date (after 2025-10-01), so it
                           is sealed only, labelled OOS_DATED_TERMS and never published.

Safety (same protections as research.mxm_wave2_readonly_collect, whose primitives are reused unchanged):
  * every outbound request passes research.guard_universe.require_universe_read_only_request = the frozen
    research.guard allowlist + exactly two read-only classification requests (guard.py stays byte-identical:
    it is pinned in research/evidence_registry.json);
  * authentication = research.owner_readonly_auth.authenticate (frozen original LIVE binding; the binding itself
    REQUIRES ctidTraderAccount.isLive == True, so isLive is evidenced without any extra request);
  * sequential requests, REQUEST_SPACING_S = 0.25 s (4 req/s, below the official Open API limits of 50 req/s
    for non-historical and 5 req/s for historical requests) + the collector's REQUEST_FREQUENCY_EXCEEDED backoff;
  * resumable inside the run: a per-batch checkpoint; transient transport errors reconnect (bounded) and resume
    at the failed batch; broker errors bisect the batch down to one id; ids missing from a multi-id answer are
    re-asked singly; a single-id answer without the symbol = PROVIDER_NO_DETAILS (provider-verified);
  * M-1 (DIRECTOR ask-qrouuf): complete only if roster non-empty, covering the 5339 inventory (exact count, or every
    difference enumerated vs a committed reference id list), captured > 0 and captured == roster - enumerated
    exclusions (PROVIDER_NO_DETAILS / CAPTURED_FIELDS_ABSENT, each with its code; no tolerance), tiers for EVERY
    referenced leverageId; account-specific fields (leverage, class, isLive, isLimitedRisk, balance, id) SEALED only;
  * fail closed on partial capture: any FAILED_* symbol / leverage tier / account capture => complete=false,
    exit 1, the public terms file is NOT written (only a counts-only *_incomplete.json), sealed partial kept;
  * closed status enums only (the #1306 dynamicLeverageStatus pattern); raw server / exception text never
    reaches a clear file or a log line;
  * every terms record carries capturedAtUtc and termsDating = OOS_DATED_TERMS when captured at/after the Dev
    evaluation-window end 2025-10-01T00:00:00Z (prepares the XAUUSD fix: current terms must never be projected
    backward onto Dev without that label);
  * clear output is allowlist-only and validated BEFORE writing and again by check-tree before upload
    (structure, types, closed enums, no price/margin/notional/balance key, token-like strings, account identity
    via salted hashes in $RUNNER_TEMP). Account-level leverage stays sealed (the #1303 rule); only the derived
    accountClassEvidence (NEDEMONSTRAT) is clear.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import sys
import time
from collections import deque
from decimal import Decimal
from pathlib import Path

from research import mxm_wave2_readonly_collect as col
from research.mxm_public_contract_terms import (DYN_LEV_FAIL_CODES, DYN_LEV_NOT_REQUESTED, DYN_LEV_OK,
                                                DYN_LEV_STATUSES, dynamic_leverage_broker_code)

LANE_DISCOVERY = "D0_symbol_universe"
LANE_TERMS = "D3c_full_universe_terms"
LANES = {LANE_DISCOVERY: "symbol_universe", LANE_TERMS: "full_universe_terms"}
DEV_END_MS = 1_759_276_800_000            # 2025-10-01T00:00:00Z, exclusive end of the Dev evaluation window
DEV_END_UTC = "2025-10-01T00:00:00Z"
INVENTORY_REFERENCE_COUNT = 5339          # artifact 13375915680 receipt.public.json fullAccountInstrumentCount
BATCH_MAX = 50
MAX_RECONNECTS = 5
DEADLINE_S_DEFAULT = 240 * 60             # collect job timeout is 330 min
RANKING_TOP_N = 25

PUBLIC_UNIVERSE_FILE = "public/public_symbol_universe_counts.json"
PUBLIC_TERMS_FILE = "public/public_full_universe_terms.json"
PUBLIC_INCOMPLETE_FILE = "public/public_full_universe_terms_incomplete.json"
# DIRECTOR ask-d22ht4: D3c before the reference list exists. The public lot/micro table is published, labelled,
# ONLY when the sole incomplete reason is ROSTER_DRIFT_UNEXPLAINED caused by the absent reference list and the
# count drift is within MAX_ROSTER_DELTA_ABS. Distinct file, distinct artifact name, never the VALID name.
PUBLIC_ROSTER_INCOMPLETE_FILE = "public/public_full_universe_terms_roster_incomplete.json"
ROSTER_STATUS_REFERENCE_ABSENT = "INCOMPLETE_ROSTER_REFERENCE_ABSENT"
UNIVERSE_SCHEMA = "mxm.broker.public-symbol-universe-counts.v1"
TERMS_SCHEMA = "mxm.broker.public-full-universe-terms.v1"
INCOMPLETE_SCHEMA = "mxm.broker.public-full-universe-terms-incomplete.v1"
PUBLIC_UNIVERSE_INCOMPLETE_FILE = "public/public_symbol_universe_counts_incomplete.json"
UNIVERSE_INCOMPLETE_SCHEMA = "mxm.broker.public-symbol-universe-counts-incomplete.v1"
# M-1 (#1308, DIRECTOR ask-qrouuf): the roster must cover the reference inventory (artifact 13375915680, 5339 symbols):
# either exactly 5339, or every difference enumerated symbol by symbol against a committed reference id list.
REFERENCE_ROSTER_FILE = Path(__file__).with_name("universe_reference_roster.json")
REFERENCE_ROSTER_SCHEMA = "mxm.broker.universe-reference-roster.v1"
LADDER_STATUSES = ("OK", "FAILED_EMPTY", "FAILED_UNKNOWN", "MARGIN_NOT_CAPTURED", "NO_MIN_VOLUME", "NOT_REQUESTED")
ROSTER_BASIS = ("COUNT_EQUALS_INVENTORY", "REFERENCE_LIST", "UNEXPLAINED")
RECON_ADDED, RECON_REMOVED = "ADDED_SINCE_REFERENCE", "REMOVED_SINCE_REFERENCE"
INCOMPLETE_REASONS = ("ROSTER_EMPTY", "ROSTER_DRIFT_UNEXPLAINED", "NO_CAPTURED_SYMBOLS", "SYMBOL_CAPTURE_FAILED",
                      "NO_LEVERAGE_IDS", "LEVERAGE_TIERS_MISSING", "ACCOUNT_CAPTURE_FAILED",
                      "EXCLUSIONS_ABOVE_THRESHOLD", "ROSTER_DELTA_ABOVE_THRESHOLD")
# M-2 / m-9 (AUDITOR internal-audit-pr1308-a0044e29; threshold accepted by DIRECTOR): exclusions and roster deltas are
# bounded. 53 ~= 1% of the 5339-symbol inventory reference (artifact 13375915680): a normal broker response (a few
# symbols without details, or a few symbols added/withdrawn since the reference) still counts as complete, while a
# degenerate or partial response (e.g. 1 captured + 5338 exclusions, or a roster of 1 with 5338 REMOVED) is caught.
# Engineering choice, NEDEMONSTRAT: no historical count of PROVIDER_NO_DETAILS / CAPTURED_FIELDS_ABSENT or of
# archived/removed symbols exists in the repository evidence. No hidden tolerance.
MAX_EXCLUDED_ABS = 53            # excluded <= 53
MAX_EXCLUDED_RATIO_PCT = 1       # excluded / roster <= 1% (integer arithmetic: excluded * 100 <= roster * 1)
MAX_ROSTER_DELTA_ABS = 53        # addedCount <= 53 and removedCount <= 53, even when enumerated symbol by symbol


def exclusions_above_threshold(captured: int, excluded: int, roster: int) -> bool:
    """M-2: True when a complete claim is not allowed: excluded > 53, or excluded/roster > 1%, or
    captured < roster - 53."""
    return (excluded > MAX_EXCLUDED_ABS or excluded * 100 > roster * MAX_EXCLUDED_RATIO_PCT
            or captured < roster - MAX_EXCLUDED_ABS)


def roster_delta_above_threshold(cov_or_rec: dict) -> bool:
    """m-9: True when the enumerated roster difference exceeds the bound on either side."""
    return cov_or_rec["addedCount"] > MAX_ROSTER_DELTA_ABS or cov_or_rec["removedCount"] > MAX_ROSTER_DELTA_ABS
# Account-specific (or ambiguous) keys: SEALED only, never in any clear public document.
ACCOUNT_SEALED_KEYS = frozenset({
    "account", "accountClassEvidence", "accountClassEvidenceBasis", "accountClassEvidenceStatus", "accountClassRule",
    "accountLeveragePublished", "accountStatus", "accountType", "accountId", "accountID", "ctidTraderAccountId",
    "isLive", "isLimitedRisk", "leverageInCents", "maxLeverage", "balance", "moneyDigits", "swapFree",
    "depositAssetId", "traderLogin", "brokerName", "managerBonus", "ibBonus", "nonWithdrawableBonus"})

OOS_DATED = "OOS_DATED_TERMS"
DEV_DATED = "DEV_DATED_TERMS"
TERMS_DATING_RULE = "OOS_DATED_TERMS iff capturedAtMs >= 1759276800000 (2025-10-01T00:00:00Z, Dev window end)"

# Symbol terms status: closed enum (same pattern as #1306 dynamicLeverageStatus).
ST_CAPTURED = "CAPTURED"
ST_FIELDS_ABSENT = "CAPTURED_FIELDS_ABSENT"
ST_NO_DETAILS = "PROVIDER_NO_DETAILS"
TERMS_LOCAL_CODES = ("MISSING_IN_RESPONSE", "DEADLINE", "RECONNECT_EXHAUSTED")
TERMS_FAIL_CODES = frozenset(DYN_LEV_FAIL_CODES | set(TERMS_LOCAL_CODES))
SYMBOL_STATUSES = frozenset({ST_CAPTURED, ST_FIELDS_ABSENT, ST_NO_DETAILS} | {"FAILED_" + c for c in TERMS_FAIL_CODES})
ACCEPTED_SYMBOL_STATUSES = frozenset({ST_CAPTURED, ST_FIELDS_ABSENT, ST_NO_DETAILS})
# M-1: captured == roster - enumerated exclusions; an exclusion is never captured and always carries its code.
EXCLUSION_STATUSES = frozenset({ST_FIELDS_ABSENT, ST_NO_DETAILS})
ACCOUNT_STATUSES = frozenset({"OK"} | {"FAILED_" + c for c in TERMS_FAIL_CODES})

R0_REQUIRED_FIELDS = ("digits", "pipPosition", "minVolume", "stepVolume", "lotSize")
TERMS_FIELDS = ["digits", "pipPosition", "minVolume", "stepVolume", "maxVolume", "lotSize", "commission",
                "commissionType", "preciseTradingCommissionRate", "minCommission", "minCommissionType",
                "swapLong", "swapShort", "swapCalculationType", "swapRollover3Days", "swapPeriod", "swapTime",
                "chargeSwapAtWeekends", "scheduleTimeZone", "tradingMode", "leverageId", "measurementUnits",
                "enableShortSelling", "pnlConversionFeeRate", "preciseMinCommission", "minCommissionAsset",
                "skipSWAPPeriods"] + list(col.D3B_EXTRA_FIELDS)
ACCOUNT_FIELDS = ("accountType", "moneyDigits", "swapFree", "depositAssetId", "leverageInCents", "maxLeverage",
                  "isLimitedRisk", "limitedRiskMarginCalculationStrategy", "totalMarginCalculationType",
                  "stopOutStrategy", "fairStopOut", "frenchRisk")

ACCOUNT_CLASS_VALUES = ("RETAIL_ESMA_CONSISTENT", "PRO_CONSISTENT", "UNKNOWN")
ACCOUNT_CLASS_BASIS = ("LEVERAGE_IN_CENTS_LE_3000", "LEVERAGE_IN_CENTS_GT_3000", "LEVERAGE_IN_CENTS_ABSENT")
MIN_UNITS_CLASSES = ("LE_0_01", "LE_1", "LE_10", "LE_100", "LE_1000", "LE_10000", "GT_10000", "UNKNOWN")
_MIN_UNITS_BOUNDS = ((Decimal("0.01"), "LE_0_01"), (Decimal(1), "LE_1"), (Decimal(10), "LE_10"),
                     (Decimal(100), "LE_100"), (Decimal(1000), "LE_1000"), (Decimal(10000), "LE_10000"))
D31_UNIT_FORMULA = ("minLotQuoteValue = minVolumeUnits x devPriceQuote(openMs < 1759276800000); "
                    "minLotEur = minLotQuoteValue x devFxQuoteToEur(openMs < 1759276800000); computed by the D31 "
                    "job only, never from a price dated on or after 2025-10-01")
MICRO_RULE = "microContract = minVolume x 100 <= lotSize (minimum <= 0.01 lot); contract units only, no price"
MIN_UNITS_RULE = "minLotUnitsClass buckets minVolumeUnits (= minVolume / 100, contract units, no price)"
VOLUME_UNITS = "cTrader wire volumes are cents of units; fields ending in Units are converted units"
TIER_SEMANTICS = ("ProtoOADynamicLeverageTier wire values as sent by the server (volume = tier upper bound, "
                  "leverage = applied leverage); not converted")
ACCOUNT_CLASS_RULE = ("Open API has no retail/pro flag: RETAIL_ESMA_CONSISTENT iff leverageInCents <= 3000 (ESMA "
                      "retail cap 30:1), PRO_CONSISTENT iff > 3000, UNKNOWN if absent; NEDEMONSTRAT, not a "
                      "certification")


class UniverseLeak(Exception):
    """Clear-output guard failure (closed code)."""


class BatchFailure(Exception):
    def __init__(self, code: str):
        super().__init__(code)
        self.code = code


def _transient_exceptions() -> tuple:
    try:
        from research.ctrader_transport import TransportError  # type: ignore
        return (OSError, TimeoutError, ConnectionError, TransportError)
    except Exception:
        return (OSError, TimeoutError, ConnectionError)


def terms_failed(code) -> str:
    return "FAILED_" + (code if isinstance(code, str) and code in TERMS_FAIL_CODES else "UNKNOWN")


def terms_dating(captured_ms: int) -> str:
    return OOS_DATED if int(captured_ms) >= DEV_END_MS else DEV_DATED


def dec_str(d: Decimal) -> str:
    s = format(d.normalize(), "f")
    return s


def min_units_class(min_volume) -> str:
    if type(min_volume) is not int or min_volume <= 0:
        return "UNKNOWN"
    u = Decimal(min_volume) / 100
    for bound, name in _MIN_UNITS_BOUNDS:
        if u <= bound:
            return name
    return "GT_10000"


def micro_contract(min_volume, lot_size):
    if type(min_volume) is not int or type(lot_size) is not int or min_volume <= 0 or lot_size <= 0:
        return None
    return min_volume * 100 <= lot_size


def account_class_evidence(account: dict) -> tuple:
    lev = (account or {}).get("leverageInCents")
    if type(lev) is not int or lev <= 0:
        return "UNKNOWN", "LEVERAGE_IN_CENTS_ABSENT"
    if lev <= 3000:
        return "RETAIL_ESMA_CONSISTENT", "LEVERAGE_IN_CENTS_LE_3000"
    return "PRO_CONSISTENT", "LEVERAGE_IN_CENTS_GT_3000"


# --------------------------------------------------------------------------- broker access (read-only)
_LOAD = object()


def load_reference_roster(path=None):
    """Committed public reference id list of the 5339-symbol inventory, or None when not (yet) committed."""
    rp = Path(path) if path else REFERENCE_ROSTER_FILE
    if not rp.is_file():
        return None
    d = json.loads(rp.read_text(encoding="utf-8"))
    ids = d.get("symbolIds") if isinstance(d, dict) else None
    if not isinstance(d, dict) or d.get("schema") != REFERENCE_ROSTER_SCHEMA or not isinstance(ids, list) \
            or any(type(x) is not int or x <= 0 for x in ids) or len(set(ids)) != len(ids) \
            or len(ids) != INVENTORY_REFERENCE_COUNT:
        raise col.CollectionFailure("MXM_UNIVERSE_REFERENCE_ROSTER_INVALID")
    return frozenset(ids)


def roster_coverage(ids, reference=None) -> dict:
    """M-1 roster coverage: exact inventory count, or the difference vs the reference list symbol by symbol."""
    n = len(ids)
    if reference is not None:
        s = set(ids)
        added = [{"symbolId": i, "code": RECON_ADDED} for i in sorted(s - set(reference))]
        removed = [{"symbolId": i, "code": RECON_REMOVED} for i in sorted(set(reference) - s)]
        basis = "REFERENCE_LIST"
    else:
        added, removed = [], []
        basis = "COUNT_EQUALS_INVENTORY" if n == INVENTORY_REFERENCE_COUNT else "UNEXPLAINED"
    explained = basis != "UNEXPLAINED" and n == INVENTORY_REFERENCE_COUNT + len(added) - len(removed)
    # m-9: an enumerated difference is only accepted within MAX_ROSTER_DELTA_ABS on each side.
    within_delta = len(added) <= MAX_ROSTER_DELTA_ABS and len(removed) <= MAX_ROSTER_DELTA_ABS
    return {"basis": basis, "explained": explained, "withinDelta": within_delta, "addedCount": len(added), "removedCount": len(removed),
            "added": added, "removed": removed}


def require_unique_roster(universe: list) -> None:
    """m-6: a duplicate symbol (id or name) in the live roster is a FAIL (fatal, closed receipt)."""
    ids = [u["symbolId"] for u in universe]
    names = [u.get("symbolName") for u in universe if u.get("symbolName") is not None]
    if len(set(ids)) != len(ids) or len(set(names)) != len(names):
        raise col.CollectionFailure("MXM_UNIVERSE_DUPLICATE_SYMBOL")


def discovery_reasons(universe: list, cov: dict) -> list:
    r = []
    if not universe:
        r.append("ROSTER_EMPTY")
    if not cov["explained"]:
        r.append("ROSTER_DRIFT_UNEXPLAINED")
    elif roster_delta_above_threshold(cov):  # m-9
        r.append("ROSTER_DELTA_ABOVE_THRESHOLD")
    return r


def terms_reasons(ids, statuses: dict, rows: dict, lev: dict, account: dict, cov: dict) -> list:
    """M-1 (DIRECTOR): complete only if roster non-empty, covering the inventory, captured > 0 and
    captured == roster - enumerated exclusions (no tolerance), tiers present for EVERY referenced leverageId."""
    r = []
    if not ids:
        r.append("ROSTER_EMPTY")
    if not cov["explained"]:
        r.append("ROSTER_DRIFT_UNEXPLAINED")
    elif roster_delta_above_threshold(cov):  # m-9
        r.append("ROSTER_DELTA_ABOVE_THRESHOLD")
    captured = sum(1 for s in ids if statuses.get(s) == ST_CAPTURED)
    excluded = sum(1 for s in ids if statuses.get(s) in EXCLUSION_STATUSES)
    if captured == 0:
        r.append("NO_CAPTURED_SYMBOLS")
    if captured + excluded != len(ids):
        r.append("SYMBOL_CAPTURE_FAILED")
    if exclusions_above_threshold(captured, excluded, len(ids)):  # M-2
        r.append("EXCLUSIONS_ABOVE_THRESHOLD")
    referenced = {v["leverageId"] for v in rows.values() if v.get("leverageId") is not None}
    if not referenced:
        r.append("NO_LEVERAGE_IDS")
    if any((lev.get(lid) or {}).get("status") != DYN_LEV_OK or not (lev.get(lid) or {}).get("tiers") for lid in referenced):
        r.append("LEVERAGE_TIERS_MISSING")
    if account.get("status") != "OK":
        r.append("ACCOUNT_CAPTURE_FAILED")
    return r


def _recon_public(cov: dict) -> dict:
    return {"basis": cov["basis"], "addedCount": cov["addedCount"], "removedCount": cov["removedCount"],
            "added": list(cov["added"]), "removed": list(cov["removed"])}


def symbol_to_dict(d) -> dict:
    names = d.DESCRIPTOR.fields_by_name
    row = {"symbolId": int(d.symbolId)}
    for f in TERMS_FIELDS:
        row[f] = getattr(d, f) if f in names and d.HasField(f) else None
    row["schedule"] = [{"startSecond": s.startSecond, "endSecond": s.endSecond} for s in d.schedule]
    row["holidays"] = [{"holidayId": h.holidayId, "name": h.name, "scheduleTimeZone": h.scheduleTimeZone,
                        "holidayDate": h.holidayDate, "isRecurring": h.isRecurring} for h in d.holiday]
    return row


class UniverseBroker(col.ReadOnlyBroker):
    """research.mxm_wave2_readonly_collect.ReadOnlyBroker with the expanded read-only guard."""

    def __init__(self):
        super().__init__()
        from research.guard_universe import require_universe_read_only_request
        self.guard = require_universe_read_only_request

    def _opt(self, msg, field):
        return getattr(msg, field) if msg.HasField(field) else None

    def light_symbols(self) -> list:
        res = self.request(self.m.ProtoOASymbolsListReq(ctidTraderAccountId=self.account, includeArchivedSymbols=False))
        if type(res) is not self.m.ProtoOASymbolsListRes:
            raise col.CollectionFailure("MXM_UNIVERSE_ROSTER_UNAVAILABLE")
        return [{"symbolId": int(s.symbolId), "symbolName": self._opt(s, "symbolName"),
                 "enabled": self._opt(s, "enabled"), "baseAssetId": self._opt(s, "baseAssetId"),
                 "quoteAssetId": self._opt(s, "quoteAssetId"), "symbolCategoryId": self._opt(s, "symbolCategoryId"),
                 "description": self._opt(s, "description"), "sortingNumber": self._opt(s, "sortingNumber")}
                for s in res.symbol]

    def symbol_categories(self) -> list:
        res = self.request(self.m.ProtoOASymbolCategoryListReq(ctidTraderAccountId=self.account))
        if type(res) is not self.m.ProtoOASymbolCategoryListRes:
            raise col.CollectionFailure("MXM_UNIVERSE_CATEGORIES_UNAVAILABLE")
        return [{"id": int(c.id), "assetClassId": int(c.assetClassId), "name": c.name,
                 "sortingNumber": self._opt(c, "sortingNumber")} for c in res.symbolCategory]

    def asset_classes(self) -> list:
        res = self.request(self.m.ProtoOAAssetClassListReq(ctidTraderAccountId=self.account))
        if type(res) is not self.m.ProtoOAAssetClassListRes:
            raise col.CollectionFailure("MXM_UNIVERSE_ASSET_CLASSES_UNAVAILABLE")
        return [{"id": int(a.id), "name": self._opt(a, "name"), "sortingNumber": self._opt(a, "sortingNumber")}
                for a in res.assetClass]

    def trader_extended(self) -> dict:
        res = self.request(self.m.ProtoOATraderReq(ctidTraderAccountId=self.account))
        if type(res) is self.m.ProtoOAErrorRes:
            raise BatchFailure(dynamic_leverage_broker_code(getattr(res, "errorCode", "")))
        if type(res) is not self.m.ProtoOATraderRes:
            raise BatchFailure("UNEXPECTED_RESPONSE")
        tr = res.trader
        out = {f: (getattr(tr, f) if tr.HasField(f) else None) for f in ACCOUNT_FIELDS}
        # authenticate() binds ONLY an account whose ctidTraderAccount.isLive is True (ACCOUNT_BINDING_FAILED
        # otherwise), so a bound session evidences isLive without any extra request.
        out["isLive"] = True
        out["isLiveSource"] = "AUTH_BINDING_REQUIRES_ISLIVE_TRUE"
        return out

    def expected_margin(self, sid, volumes) -> list:
        """One read-only ProtoOAExpectedMarginReq per symbol; volumes is the ladder (repeated field)."""
        vols = [int(v) for v in (volumes if isinstance(volumes, (list, tuple)) else [volumes])]
        res = self.request(self.m.ProtoOAExpectedMarginReq(ctidTraderAccountId=self.account, symbolId=int(sid), volume=vols))
        if type(res) is self.m.ProtoOAErrorRes:
            raise BatchFailure(dynamic_leverage_broker_code(getattr(res, "errorCode", "")))
        if type(res) is not self.m.ProtoOAExpectedMarginRes:
            raise BatchFailure("UNEXPECTED_RESPONSE")
        return [{"volume": int(x.volume), "buyMargin": int(x.buyMargin), "sellMargin": int(x.sellMargin)} for x in res.margin]

    def symbol_details_batch(self, ids) -> list:
        res = self.request(self.m.ProtoOASymbolByIdReq(ctidTraderAccountId=self.account, symbolId=list(ids)))
        if type(res) is self.m.ProtoOAErrorRes:
            raise BatchFailure(dynamic_leverage_broker_code(getattr(res, "errorCode", "")))
        if type(res) is not self.m.ProtoOASymbolByIdRes:
            raise BatchFailure("UNEXPECTED_RESPONSE")
        return [symbol_to_dict(d) for d in res.symbol]


# --------------------------------------------------------------------------- capture drivers (network-free logic)
class _Session:
    def __init__(self, b, max_reconnects: int, deadline, clock):
        self.b, self.max_reconnects, self.deadline, self.clock = b, max_reconnects, deadline, clock
        self.reconnects = 0

    def expired(self) -> bool:
        return self.deadline is not None and self.clock() > self.deadline

    def reconnect(self) -> bool:
        """True if a reconnect was attempted within budget (its own transient failure is absorbed)."""
        if self.reconnects >= self.max_reconnects:
            return False
        self.reconnects += 1
        try:
            self.b.reconnect()
        except _transient_exceptions():
            pass
        return True


def batches(ids, size: int = BATCH_MAX) -> list:
    if not 1 <= size <= BATCH_MAX:
        raise ValueError("BATCH_SIZE_OUT_OF_RANGE")
    ids = list(ids)
    return [ids[i:i + size] for i in range(0, len(ids), size)]


def capture_symbol_details(sess: _Session, ids, wall_ms) -> tuple:
    """Sequential, checkpointed capture. Returns (rows_by_id, status_by_id, stats)."""
    transient = _transient_exceptions()
    from research.guard import CaptureContractError
    rows, statuses = {}, {}
    queue = deque(batches(ids))
    stats = {"batchesSent": 0, "maxBatchSize": 0, "bisections": 0, "singleRetries": 0, "unrequestedInResponse": 0}
    while queue:
        batch = queue.popleft()
        if sess.expired():
            for sid in batch + [s for rest in queue for s in rest]:
                statuses[sid] = terms_failed("DEADLINE")
            break
        try:
            stats["batchesSent"] += 1
            stats["maxBatchSize"] = max(stats["maxBatchSize"], len(batch))
            got = sess.b.symbol_details_batch(batch)
        except CaptureContractError:
            raise  # a guard violation is never downgraded: the whole run fails closed
        except transient:
            if sess.reconnect():
                queue.appendleft(batch)  # resume at the failed batch (checkpoint = rows/statuses so far)
                continue
            for sid in batch + [s for rest in queue for s in rest]:
                statuses[sid] = terms_failed("RECONNECT_EXHAUSTED")
            break
        except BatchFailure as exc:
            if len(batch) > 1:
                stats["bisections"] += 1
                half = len(batch) // 2
                queue.appendleft(batch[half:])
                queue.appendleft(batch[:half])
            else:
                statuses[batch[0]] = terms_failed(exc.code)
            continue
        except Exception:
            if len(batch) > 1:
                stats["bisections"] += 1
                half = len(batch) // 2
                queue.appendleft(batch[half:])
                queue.appendleft(batch[:half])
            else:
                statuses[batch[0]] = terms_failed("PARSE")  # our own failure: internal, blocks completeness, not an exclusion
            continue
        now = int(wall_ms())
        wanted = set(batch)
        by_id = {}
        for r in got:
            if isinstance(r, dict) and r.get("symbolId") in wanted:
                by_id[r["symbolId"]] = r
            else:
                stats["unrequestedInResponse"] += 1
        missing = [sid for sid in batch if sid not in by_id]
        for sid, r in by_id.items():
            r = dict(r)
            r["capturedAtMs"] = now
            absent = [f for f in R0_REQUIRED_FIELDS if r.get(f) is None]
            r["missingFields"] = absent
            rows[sid] = r
            # CAPTURED_FIELDS_ABSENT only when the successful response carries the symbol but a required field is unset.
            statuses[sid] = ST_FIELDS_ABSENT if absent else ST_CAPTURED
        if missing:
            if len(batch) > 1:
                stats["singleRetries"] += len(missing)
                for sid in reversed(missing):
                    queue.appendleft([sid])
            else:
                # Permanent collection rule: PROVIDER_NO_DETAILS only from the broker response itself — a successful
                # single-id ProtoOASymbolByIdRes that does not contain the requested symbol. Timeouts, exceptions,
                # parse errors and rate limits are FAILED_* (internal) and never a broker exclusion.
                statuses[missing[0]] = ST_NO_DETAILS
    for sid in ids:  # every id ends with exactly one closed status
        statuses.setdefault(sid, terms_failed("MISSING_IN_RESPONSE"))
    return rows, statuses, stats


def capture_leverage(sess: _Session, lid, wall_ms) -> dict:
    """One distinct leverageId -> {status (closed #1306 enum), tiers, capturedAtMs}."""
    transient = _transient_exceptions()
    for attempt in range(2):
        try:
            res = sess.b.dynamic_leverage(lid)
        except transient as exc:
            if attempt == 0 and sess.reconnect():
                continue
            return {"status": col.dynamic_leverage_failure_status(exc), "tiers": None, "capturedAtMs": int(wall_ms())}
        except Exception as exc:
            return {"status": col.dynamic_leverage_failure_status(exc), "tiers": None, "capturedAtMs": int(wall_ms())}
        tiers, st = col.dynamic_leverage_capture(lambda _lid: res, lid)
        return {"status": st, "tiers": tiers, "capturedAtMs": int(wall_ms())}
    return {"status": "FAILED_UNKNOWN", "tiers": None, "capturedAtMs": int(wall_ms())}


def capture_account(sess: _Session, wall_ms) -> dict:
    transient = _transient_exceptions()
    for attempt in range(2):
        try:
            acc = dict(sess.b.trader_extended())
            acc["status"] = "OK"
            acc["capturedAtMs"] = int(wall_ms())
            return acc
        except transient:
            if attempt == 0 and sess.reconnect():
                continue
            return {"status": terms_failed("TIMEOUT"), "capturedAtMs": int(wall_ms())}
        except BatchFailure as exc:
            return {"status": terms_failed(exc.code), "capturedAtMs": int(wall_ms())}
        except Exception:
            return {"status": terms_failed("PARSE"), "capturedAtMs": int(wall_ms())}
    return {"status": terms_failed("UNKNOWN"), "capturedAtMs": int(wall_ms())}


def classify_universe(light: list, categories: list, classes: list) -> list:
    cat = {c["id"]: c for c in categories}
    cls = {a["id"]: a for a in classes}
    out = []
    for s in light:
        c = cat.get(s.get("symbolCategoryId"))
        a = cls.get(c["assetClassId"]) if c else None
        row = dict(s)
        row["categoryName"] = c["name"] if c else None
        row["assetClassId"] = c["assetClassId"] if c else None
        row["assetClassName"] = a["name"] if a else None
        row["classified"] = bool(c and a)
        out.append(row)
    return out


# --------------------------------------------------------------------------- clear (public) documents
_SAFE_NAME = re.compile(r"^[A-Za-z0-9 ._:/()+&',#\-]{1,48}$")
_LONG_RUN = re.compile(r"[A-Za-z0-9+=_\-]{28,}")
_HEXISH = re.compile(r"[0-9a-fA-F]{20,}")
_TOKEN_WORDS = re.compile(r"(?i)(token|secret|password|bearer|ctid|login|account|traceback|exception|error)")
_DEC = re.compile(r"^-?[0-9]{1,20}(\.[0-9]{1,16})?$")
_ISO = re.compile(r"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$")
_PRICE_KEY = re.compile(r"(?i)(bid|ask|price|margin|notional|balance|equity|spread|ohlc|pnl(?!ConversionFeeRate)"
                        r"|^open|^high|^low|^close|tick)")


def safe_name(v):
    """Allowlisted display name or None (withheld). Never raises on hostile input."""
    if not isinstance(v, str) or not _SAFE_NAME.fullmatch(v) or _LONG_RUN.search(v) or _HEXISH.search(v) \
            or _TOKEN_WORDS.search(v):
        return None
    return v


def class_name(name, prefix: str, ident) -> str:
    return safe_name(name) or ("%s_%s" % (prefix, ident if type(ident) is int else "NONE"))


def build_public_universe(universe: list, captured_ms: int, cov: dict) -> dict:
    by_class, by_cat = {}, {}
    for r in universe:
        if r.get("classified"):
            ac = class_name(r.get("assetClassName"), "ASSET_CLASS", r.get("assetClassId"))
            cn = class_name(r.get("categoryName"), "CATEGORY", r.get("symbolCategoryId"))
        else:
            ac, cn = "UNCLASSIFIED", "UNCLASSIFIED"
        en = 1 if r.get("enabled") is True else 0
        a = by_class.setdefault(ac, [0, 0])
        a[0] += 1
        a[1] += en
        k = by_cat.setdefault((ac, cn), [0, 0])
        k[0] += 1
        k[1] += en
    return {
        "schema": UNIVERSE_SCHEMA, "lane": LANE_DISCOVERY, "readOnly": True, "orders": 0, "complete": True,
        "capturedAtUtc": col.iso(captured_ms), "capturedAtMs": int(captured_ms),
        "rosterCount": len(universe), "enabledCount": sum(1 for r in universe if r.get("enabled") is True),
        "inventoryReferenceCount": INVENTORY_REFERENCE_COUNT,
        "rosterDeltaVsInventory": len(universe) - INVENTORY_REFERENCE_COUNT,
        "rosterReconciliation": {k: cov[k] for k in ("basis", "addedCount", "removedCount")},  # D0: counts only
        "unclassifiedCount": sum(1 for r in universe if not r.get("classified")),
        "assetClassCount": len(by_class), "categoryCount": len(by_cat),
        "countsByAssetClass": [{"assetClassName": k, "symbols": v[0], "enabled": v[1]} for k, v in sorted(by_class.items())],
        "countsByCategory": [{"assetClassName": k[0], "categoryName": k[1], "symbols": v[0], "enabled": v[1]}
                             for k, v in sorted(by_cat.items())],
    }


def build_public_universe_incomplete(universe: list, captured_ms: int, cov: dict, reasons: list) -> dict:
    return {"schema": UNIVERSE_INCOMPLETE_SCHEMA, "lane": LANE_DISCOVERY, "readOnly": True, "orders": 0,
            "complete": False, "capturedAtUtc": col.iso(captured_ms), "rosterCount": len(universe),
            "inventoryReferenceCount": INVENTORY_REFERENCE_COUNT, "rosterReconciliationBasis": cov["basis"],
            "addedCount": cov["addedCount"], "removedCount": cov["removedCount"], "incompleteReasons": list(reasons)}


def _units(v):
    return dec_str(Decimal(v) / 100) if type(v) is int and v > 0 else None


def leverage_ordinal_map(rows: dict) -> dict:
    """m-12 (AUDITOR #1317, DIRECTOR decision): the raw broker leverageId is an account-group fingerprint
    (retail/pro profiles differ at Pepperstone EU). Public rows carry a PER-RUN ordinal 1..k. DIRECTOR decision
    (MC-97, INFO-3): groups are ordered by the MINIMUM symbolId of each leverage group, NOT by ascending raw
    leverageId, so the ordinal order does not reveal the relative order of the raw IDs. The raw ID stays SEALED
    (full_universe_terms.json). Deterministic for a given run content; not comparable across runs."""
    mins = {}
    for key, r in rows.items():
        if not (isinstance(r, dict) and type(r.get("leverageId")) is int):
            continue
        sid = r.get("symbolId")
        if type(sid) is not int:
            try:
                sid = int(key)
            except (TypeError, ValueError):
                sid = float("inf")
        lid = r["leverageId"]
        mins[lid] = min(mins.get(lid, sid), sid)
    order = sorted(mins, key=lambda lid: mins[lid])
    return {lid: i for i, lid in enumerate(order, 1)}


def _public_row(u: dict, row, status: str, lev: dict, assets: dict, ordinals=None) -> dict:
    r = row or {}
    lid = r.get("leverageId")
    lv = lev.get(lid) if lid is not None else None
    tiers = (lv or {}).get("tiers") or []
    mv, lot = r.get("minVolume"), r.get("lotSize")
    name = safe_name(u.get("symbolName"))
    cap_ms = r.get("capturedAtMs")
    out = {
        "symbolId": u["symbolId"], "symbolName": name, "nameWithheld": name is None,
        "enabled": u.get("enabled") if type(u.get("enabled")) is bool else None,
        "assetClassName": class_name(u.get("assetClassName"), "ASSET_CLASS", u.get("assetClassId")) if u.get("classified") else "UNCLASSIFIED",
        "categoryName": class_name(u.get("categoryName"), "CATEGORY", u.get("symbolCategoryId")) if u.get("classified") else "UNCLASSIFIED",
        "baseAsset": safe_name(assets.get(u.get("baseAssetId"))), "quoteAsset": safe_name(assets.get(u.get("quoteAssetId"))),
        "status": status,
        "minVolumeUnits": _units(mv), "stepVolumeUnits": _units(r.get("stepVolume")),
        "maxVolumeUnits": _units(r.get("maxVolume")), "lotUnits": _units(lot),
        "minLotFractionOfLot": dec_str((Decimal(mv) / Decimal(lot)).quantize(Decimal("1e-12"))) if type(mv) is int and type(lot) is int and lot > 0 and mv > 0 else None,
        "microContract": micro_contract(mv, lot), "minLotUnitsClass": min_units_class(mv),
        "measurementUnits": safe_name(r.get("measurementUnits")),
        # m-10 (DIRECTOR): commission, swap and the per-symbol leverage profile (dynamicLeverageStatus, tierCount,
        # firstTierLeverageWire) are SEALED only. m-12: leverageId is replaced below by the per-run ordinal.
        "capturedAtUtc": col.iso(cap_ms) if cap_ms is not None else None,
        "termsDating": terms_dating(cap_ms) if cap_ms is not None else None,
        "missingFields": list(r.get("missingFields") or []),
    }
    for f in _ROW_WIRE_INT + _ROW_WIRE_NUM + _ROW_WIRE_BOOL:
        out[f] = r.get(f)
    # m-12: never publish the raw leverageId; publish its per-run ordinal (None stays None).
    out["leverageId"] = None if lid is None or ordinals is None else ordinals.get(lid)
    return out


_ROW_WIRE_INT = ("digits", "pipPosition", "minVolume", "stepVolume", "maxVolume", "lotSize", "tradingMode", "leverageId")
_ROW_WIRE_NUM = ()
_ROW_WIRE_BOOL = ("enableShortSelling",)
# m-10 (DIRECTOR decision, recorded for the #1308 follow-up): account-group dependent terms are SEALED. Single place
# where the D3c classification lives: every field below is written to the sealed payload and refused in any clear file.
SEALED_TERMS_ROW_FIELDS = frozenset({
    # commission, all of it
    "commission", "commissionType", "preciseTradingCommissionRate", "minCommission", "minCommissionType",
    "preciseMinCommission", "minCommissionAsset", "pnlConversionFeeRate",
    # swap, all fields
    "swapLong", "swapShort", "swapCalculationType", "swapRollover3Days", "swapPeriod", "swapTime",
    "skipSWAPPeriods", "chargeSwapAtWeekends",
    "rolloverCommission", "rolloverCommission3Days", "skipRolloverDays",
    # per-symbol leverage profile
    "dynamicLeverageStatus", "tierCount", "firstTierLeverageWire",
})
SEALED_TERMS_DOC_FIELDS = frozenset({"leverageTiers", "dynamicLeverageTiers"})  # dynamic leverage tiers


def leverage_profile_counts(ids, statuses: dict, rows: dict, lev: dict) -> dict:
    """m-10: counts-only public view of the per-symbol leverage profile and of the tiers (sealed data)."""
    lv_counts = {}
    for sid in ids:
        r = rows.get(sid) or {}
        lid = r.get("leverageId")
        st = ((lev.get(lid) or {}).get("status", DYN_LEV_NOT_REQUESTED) if lid is not None else DYN_LEV_NOT_REQUESTED)
        lv_counts[st] = lv_counts.get(st, 0) + 1
    referenced = {r["leverageId"] for r in rows.values() if r.get("leverageId") is not None}
    ok = sum(1 for lid in referenced if (lev.get(lid) or {}).get("status") == DYN_LEV_OK and (lev.get(lid) or {}).get("tiers"))
    return {"dynamicLeverageStatusCounts": dict(sorted(lv_counts.items())),
            "referencedLeverageIdCount": len(referenced), "leverageTiersOkCount": ok,
            "dynamicLeverageComplete": all(v["status"] == DYN_LEV_OK for v in lev.values())}


def check_sealed_terms_tiers(sealed: dict, *, force: bool = False) -> None:
    """m-10: the tier-presence rule runs on the SEALED payload. For a complete capture every referenced leverageId
    must have an OK, non-empty tier list, and no tier entry may be unreferenced or duplicated."""
    if not sealed.get("complete") and not force:
        return
    terms = sealed.get("terms") or {}
    lev = sealed.get("leverage") or {}
    referenced = {v.get("leverageId") for v in terms.values() if isinstance(v, dict) and v.get("leverageId") is not None}
    if not referenced:
        _fail("SEALED_NO_LEVERAGE_IDS")
    keys = set()
    for k, v in lev.items():
        try:
            keys.add(int(k))
        except (TypeError, ValueError):
            _fail("SEALED_LEVERAGE_TIERS_MISSING")
        if not isinstance(v, dict) or v.get("status") != DYN_LEV_OK or not v.get("tiers"):
            _fail("SEALED_LEVERAGE_TIERS_MISSING")
    if not referenced <= keys:
        _fail("SEALED_LEVERAGE_TIERS_MISSING")


def build_public_terms(universe: list, rows: dict, statuses: dict, lev: dict, assets: dict,
                       captured_ms: int, cov: dict) -> dict:
    ordinals = leverage_ordinal_map(rows)  # m-12
    pub_rows = [_public_row(u, rows.get(u["symbolId"]), statuses[u["symbolId"]], lev, assets, ordinals) for u in universe]
    st_counts, ac_counts, ranking = {}, {}, {}
    for r in pub_rows:
        st_counts[r["status"]] = st_counts.get(r["status"], 0) + 1
        ac_counts[r["assetClassName"]] = ac_counts.get(r["assetClassName"], 0) + 1
        if r["status"] in (ST_CAPTURED,) and r["enabled"] is True and r["symbolName"] and r["minVolumeUnits"]:
            ranking.setdefault(r["assetClassName"], []).append((Decimal(r["minVolumeUnits"]), r["symbolName"]))
    excl = [{"symbolId": r["symbolId"], "code": r["status"]} for r in pub_rows if r["status"] in EXCLUSION_STATUSES]
    return {
        "schema": TERMS_SCHEMA, "lane": LANE_TERMS, "readOnly": True, "orders": 0, "complete": True,
        "capturedAtUtc": col.iso(captured_ms), "capturedAtMs": int(captured_ms),
        "termsDating": terms_dating(captured_ms), "termsDatingRule": TERMS_DATING_RULE,
        "evaluationWindowEndUtc": DEV_END_UTC,
        "rosterCount": len(universe), "inventoryReferenceCount": INVENTORY_REFERENCE_COUNT,
        "rosterDeltaVsInventory": len(universe) - INVENTORY_REFERENCE_COUNT,
        "rosterReconciliation": _recon_public(cov),
        "capturedCount": st_counts.get(ST_CAPTURED, 0), "exclusionCount": len(excl), "exclusions": excl,
        "symbolStatusCounts": dict(sorted(st_counts.items())),
        # m-10: leverage profile and tiers are sealed; public carries counts only.
        **leverage_profile_counts([u["symbolId"] for u in universe], statuses, rows, lev),
        "assetClassCounts": [{"assetClassName": k, "symbols": v} for k, v in sorted(ac_counts.items())],
        "accountSpecificFieldsPublished": False,  # account leverage/class/isLive/isLimitedRisk/balance/id: SEALED only
        "d31UnitFormula": D31_UNIT_FORMULA, "microContractRule": MICRO_RULE, "minLotUnitsClassRule": MIN_UNITS_RULE,
        "volumeUnits": VOLUME_UNITS, "dynamicLeverageTierSemantics": TIER_SEMANTICS,
        "oosDatedWitnessPublished": False,
        "r0MinUnitsRanking": [{"assetClassName": k, "symbols": [n for _, n in sorted(v)[:RANKING_TOP_N]]}
                              for k, v in sorted(ranking.items())],
        "symbols": pub_rows,
    }


def build_public_incomplete(universe: list, statuses: dict, lev: dict, captured_ms: int,
                            stats: dict, reconnects: int, cov: dict, reasons: list) -> dict:
    st, lv = {}, {}
    for u in universe:
        s = statuses.get(u["symbolId"], "FAILED_MISSING_IN_RESPONSE")
        st[s] = st.get(s, 0) + 1
    for v in lev.values():
        lv[v["status"]] = lv.get(v["status"], 0) + 1
    return {"schema": INCOMPLETE_SCHEMA, "lane": LANE_TERMS, "readOnly": True, "orders": 0, "complete": False,
            "capturedAtUtc": col.iso(captured_ms), "termsDating": terms_dating(captured_ms),
            "rosterCount": len(universe), "symbolStatusCounts": dict(sorted(st.items())),
            "leverageIdStatusCounts": dict(sorted(lv.items())), "incompleteReasons": list(reasons),
            "capturedCount": st.get(ST_CAPTURED, 0), "exclusionCount": sum(v for k, v in st.items() if k in EXCLUSION_STATUSES),
            "rosterReconciliationBasis": cov["basis"], "addedCount": cov["addedCount"], "removedCount": cov["removedCount"],
            "batchesSent": stats.get("batchesSent", 0), "reconnects": int(reconnects)}


def roster_reference_absent_eligible(reasons: list, cov: dict, roster_count: int, reference) -> bool:
    """True only for: reference list absent, reasons == [ROSTER_DRIFT_UNEXPLAINED], |roster - 5339| <= 53."""
    return (reference is None and list(reasons) == ["ROSTER_DRIFT_UNEXPLAINED"] and cov.get("basis") == "UNEXPLAINED"
            and abs(roster_count - INVENTORY_REFERENCE_COUNT) <= MAX_ROSTER_DELTA_ABS)


def build_public_terms_roster_incomplete(universe, rows, statuses, lev, assets, captured_ms, cov) -> dict:
    doc = build_public_terms(universe, rows, statuses, lev, assets, captured_ms, cov)
    doc["complete"] = False
    doc["rosterStatus"] = ROSTER_STATUS_REFERENCE_ABSENT
    doc["incompleteReasons"] = ["ROSTER_DRIFT_UNEXPLAINED"]
    return doc


# --------------------------------------------------------------------------- clear-output validation (fail closed)
def _fail(code: str):
    raise UniverseLeak(code)


INT_, NUM_, BOOL_, NAME_, DEC_, ISO_ = "int", "num", "bool", "name", "dec", "iso"


class Opt:
    def __init__(self, spec):
        self.spec = spec


class L:
    def __init__(self, spec, max_len: int = 20000):
        self.spec, self.max_len = spec, max_len


class E:
    def __init__(self, values):
        self.values = frozenset(values)


class C:
    def __init__(self, value):
        self.value = value


class M:
    def __init__(self, keys, spec):
        self.keys, self.spec = frozenset(keys), spec


_COUNT_ROW_C = {"assetClassName": NAME_, "symbols": INT_, "enabled": INT_}
_COUNT_ROW_CAT = {"assetClassName": NAME_, "categoryName": NAME_, "symbols": INT_, "enabled": INT_}
_RECON_ITEM = {"symbolId": INT_, "code": E((RECON_ADDED, RECON_REMOVED))}
RECON_SPEC = {"basis": E(ROSTER_BASIS), "addedCount": INT_, "removedCount": INT_,
              "added": L(_RECON_ITEM, 20000), "removed": L(_RECON_ITEM, 20000)}
RECON_COUNTS_SPEC = {"basis": E(ROSTER_BASIS), "addedCount": INT_, "removedCount": INT_}
_REASONS_SPEC = L(E(INCOMPLETE_REASONS), len(INCOMPLETE_REASONS))
UNIVERSE_SPEC = {
    "schema": C(UNIVERSE_SCHEMA), "lane": C(LANE_DISCOVERY), "readOnly": C(True), "orders": C(0), "complete": C(True),
    "capturedAtUtc": ISO_, "capturedAtMs": INT_, "rosterCount": INT_, "enabledCount": INT_,
    "inventoryReferenceCount": C(INVENTORY_REFERENCE_COUNT), "rosterDeltaVsInventory": INT_,
    "rosterReconciliation": RECON_COUNTS_SPEC,
    "unclassifiedCount": INT_, "assetClassCount": INT_, "categoryCount": INT_,
    "countsByAssetClass": L(_COUNT_ROW_C, 1000), "countsByCategory": L(_COUNT_ROW_CAT, 5000),
}
UNIVERSE_INCOMPLETE_SPEC = {
    "schema": C(UNIVERSE_INCOMPLETE_SCHEMA), "lane": C(LANE_DISCOVERY), "readOnly": C(True), "orders": C(0),
    "complete": C(False), "capturedAtUtc": ISO_, "rosterCount": INT_,
    "inventoryReferenceCount": C(INVENTORY_REFERENCE_COUNT), "rosterReconciliationBasis": E(ROSTER_BASIS),
    "addedCount": INT_, "removedCount": INT_, "incompleteReasons": _REASONS_SPEC,
}
ROW_SPEC = {"symbolId": INT_, "symbolName": Opt(NAME_), "nameWithheld": BOOL_, "enabled": Opt(BOOL_),
            "assetClassName": NAME_, "categoryName": NAME_, "baseAsset": Opt(NAME_), "quoteAsset": Opt(NAME_),
            "status": E(SYMBOL_STATUSES), "minVolumeUnits": Opt(DEC_), "stepVolumeUnits": Opt(DEC_),
            "maxVolumeUnits": Opt(DEC_), "lotUnits": Opt(DEC_), "minLotFractionOfLot": Opt(DEC_),
            "microContract": Opt(BOOL_), "minLotUnitsClass": E(MIN_UNITS_CLASSES), "measurementUnits": Opt(NAME_),
            "capturedAtUtc": Opt(ISO_), "termsDating": Opt(E((OOS_DATED, DEV_DATED))),
            "missingFields": L(E(R0_REQUIRED_FIELDS), len(R0_REQUIRED_FIELDS))}
ROW_SPEC.update({f: Opt(INT_) for f in _ROW_WIRE_INT})
ROW_SPEC.update({f: Opt(NUM_) for f in _ROW_WIRE_NUM})
ROW_SPEC.update({f: Opt(BOOL_) for f in _ROW_WIRE_BOOL})
TERMS_SPEC = {
    "schema": C(TERMS_SCHEMA), "lane": C(LANE_TERMS), "readOnly": C(True), "orders": C(0), "complete": C(True),
    "capturedAtUtc": ISO_, "capturedAtMs": INT_, "termsDating": E((OOS_DATED, DEV_DATED)),
    "termsDatingRule": C(TERMS_DATING_RULE), "evaluationWindowEndUtc": C(DEV_END_UTC),
    "rosterCount": INT_, "inventoryReferenceCount": C(INVENTORY_REFERENCE_COUNT), "rosterDeltaVsInventory": INT_,
    "rosterReconciliation": RECON_SPEC, "capturedCount": INT_, "exclusionCount": INT_,
    "exclusions": L({"symbolId": INT_, "code": E(EXCLUSION_STATUSES)}, 20000),
    "symbolStatusCounts": M(SYMBOL_STATUSES, INT_), "dynamicLeverageStatusCounts": M(DYN_LEV_STATUSES, INT_),
    "dynamicLeverageComplete": BOOL_, "referencedLeverageIdCount": INT_, "leverageTiersOkCount": INT_,
    "ladderCaptureStatusCounts": M(LADDER_STATUSES, INT_),
    "assetClassCounts": L({"assetClassName": NAME_, "symbols": INT_}, 1000),
    "accountSpecificFieldsPublished": C(False),
    "d31UnitFormula": C(D31_UNIT_FORMULA), "microContractRule": C(MICRO_RULE), "minLotUnitsClassRule": C(MIN_UNITS_RULE),
    "volumeUnits": C(VOLUME_UNITS), "dynamicLeverageTierSemantics": C(TIER_SEMANTICS),
    "oosDatedWitnessPublished": C(False),
    "r0MinUnitsRanking": L({"assetClassName": NAME_, "symbols": L(NAME_, RANKING_TOP_N)}, 1000),
    "symbols": L(ROW_SPEC, 20000),
}
INCOMPLETE_SPEC = {
    "schema": C(INCOMPLETE_SCHEMA), "lane": C(LANE_TERMS), "readOnly": C(True), "orders": C(0), "complete": C(False),
    "capturedAtUtc": ISO_, "termsDating": E((OOS_DATED, DEV_DATED)), "rosterCount": INT_,
    "symbolStatusCounts": M(SYMBOL_STATUSES, INT_), "leverageIdStatusCounts": M(DYN_LEV_STATUSES, INT_),
    "incompleteReasons": _REASONS_SPEC, "capturedCount": INT_, "exclusionCount": INT_,
    "rosterReconciliationBasis": E(ROSTER_BASIS), "addedCount": INT_, "removedCount": INT_,
    "batchesSent": INT_, "reconnects": INT_, "ladderCaptureStatusCounts": M(LADDER_STATUSES, INT_),
}
ROSTER_INCOMPLETE_SPEC = dict(TERMS_SPEC, complete=C(False), rosterStatus=C(ROSTER_STATUS_REFERENCE_ABSENT),
                             incompleteReasons=_REASONS_SPEC)
SPECS = {PUBLIC_UNIVERSE_FILE: UNIVERSE_SPEC, PUBLIC_TERMS_FILE: TERMS_SPEC, PUBLIC_INCOMPLETE_FILE: INCOMPLETE_SPEC,
         PUBLIC_UNIVERSE_INCOMPLETE_FILE: UNIVERSE_INCOMPLETE_SPEC,
         PUBLIC_ROSTER_INCOMPLETE_FILE: ROSTER_INCOMPLETE_SPEC}
INCOMPLETE_FILES = (PUBLIC_INCOMPLETE_FILE, PUBLIC_UNIVERSE_INCOMPLETE_FILE)


def _check(spec, v, path: str, forbidden_ints, forbidden_strs):
    if isinstance(spec, Opt):
        if v is None:
            return
        return _check(spec.spec, v, path, forbidden_ints, forbidden_strs)
    if isinstance(spec, C):
        if type(v) is not type(spec.value) or v != spec.value:
            _fail("CONST_MISMATCH:" + path)
        return
    if isinstance(spec, E):
        if not isinstance(v, str) or v not in spec.values:
            _fail("ENUM_VALUE:" + path)
        return
    if isinstance(spec, dict):
        if not isinstance(v, dict) or set(v) != set(spec):
            _fail("KEYS:" + path)
        for k, sub in spec.items():
            if _PRICE_KEY.search(k):
                _fail("PRICE_LIKE_KEY:" + path + "." + k)
            _check(sub, v[k], path + "." + k, forbidden_ints, forbidden_strs)
        return
    if isinstance(spec, L):
        if not isinstance(v, list) or len(v) > spec.max_len:
            _fail("LIST:" + path)
        for x in v:
            _check(spec.spec, x, path + "[]", forbidden_ints, forbidden_strs)
        return
    if isinstance(spec, M):
        if not isinstance(v, dict):
            _fail("MAP:" + path)
        for k, x in v.items():
            if k not in spec.keys:
                _fail("MAP_KEY:" + path)
            _check(spec.spec, x, path + "{}", forbidden_ints, forbidden_strs)
        return
    if spec == INT_:
        if type(v) is not int or not (-(2 ** 63) <= v < 2 ** 63):
            _fail("TYPE_INT:" + path)
        if str(v) in forbidden_ints:
            _fail("FORBIDDEN_IDENTITY_VALUE")
        return
    if spec == NUM_:
        if type(v) not in (int, float) or v != v or v in (float("inf"), float("-inf")):
            _fail("TYPE_NUM:" + path)
        return
    if spec == BOOL_:
        if type(v) is not bool:
            _fail("TYPE_BOOL:" + path)
        return
    if spec in (NAME_, DEC_, ISO_):
        if not isinstance(v, str):
            _fail("TYPE_STR:" + path)
        ok = {NAME_: lambda s: safe_name(s) == s, DEC_: lambda s: bool(_DEC.fullmatch(s)),
              ISO_: lambda s: bool(_ISO.fullmatch(s))}[spec](v)
        if not ok:
            _fail("STRING_VALUE:" + path)
        if any(f and f in v for f in forbidden_strs):
            _fail("FORBIDDEN_IDENTITY_VALUE")
        return
    _fail("SPEC_UNKNOWN:" + path)


def validate_public(rel: str, doc, forbidden_values=()) -> None:
    spec = SPECS.get(rel)
    if spec is None:
        _fail("PUBLIC_FILE_NOT_ALLOWLISTED")
    fv = {str(x).strip() for x in forbidden_values if str(x).strip()}
    _refuse_account_keys(doc)
    _check(spec, doc, "$", fv, fv)
    if rel == PUBLIC_TERMS_FILE:
        _check_terms_consistency(doc)
    elif rel == PUBLIC_ROSTER_INCOMPLETE_FILE:
        # label accepted only with exactly the single reason ROSTER_DRIFT_UNEXPLAINED and drift <= 53
        if doc["incompleteReasons"] != ["ROSTER_DRIFT_UNEXPLAINED"]:
            _fail("ROSTER_INCOMPLETE_LABEL_WITH_OTHER_REASON")
        if abs(doc["rosterDeltaVsInventory"]) > MAX_ROSTER_DELTA_ABS:
            _fail("ROSTER_DELTA_ABOVE_THRESHOLD")
        if doc["rosterReconciliation"]["basis"] != "UNEXPLAINED":
            _fail("ROSTER_INCOMPLETE_LABEL_WITHOUT_ABSENT_REFERENCE")
        _check_terms_consistency(doc, allow_absent_reference=True)
    elif rel == PUBLIC_UNIVERSE_FILE:
        _check_universe_consistency(doc)
    else:  # counts-only failure path: an incomplete document always names why
        _nonvacuous(len(doc["incompleteReasons"]), "INCOMPLETE_WITHOUT_REASON")


def _nonvacuous(n, code: str) -> int:
    from research.mxm_public_contract_terms import PublicTermsLeak, require_nonvacuous
    try:
        return require_nonvacuous(n, code)
    except PublicTermsLeak as exc:
        raise UniverseLeak(str(exc)) from None


def _unique(rows, code: str = "DUPLICATE_SYMBOL") -> None:
    from research.mxm_public_contract_terms import PublicTermsLeak, require_unique_symbols
    try:
        require_unique_symbols(rows, code)
    except PublicTermsLeak as exc:
        raise UniverseLeak(str(exc)) from None


def _refuse_account_keys(v) -> None:
    """Public surface (DIRECTOR): account-specific or ambiguous fields, and (m-10) commission, swap, the per-symbol
    leverage profile and the dynamic tiers, are SEALED, never clear. I-9: keys are normalized (casefold, then '_',
    '-' and spaces removed) and matched exactly or by sealed substring, recursively through dicts and lists."""
    from research.mxm_public_contract_terms import PublicTermsLeak, refuse_sealed_keys
    try:
        refuse_sealed_keys(v, SEALED_TERMS_ROW_FIELDS | SEALED_TERMS_DOC_FIELDS)
    except PublicTermsLeak as exc:
        raise UniverseLeak(str(exc)) from None


def _check_recon(rec: dict, n: int, roster_ids=None) -> None:
    if rec["basis"] == "UNEXPLAINED":
        _fail("ROSTER_DRIFT_UNEXPLAINED")
    if roster_delta_above_threshold(rec):  # m-9
        _fail("ROSTER_DELTA_ABOVE_THRESHOLD")
    if "added" not in rec:  # D0 counts-only form (the symbol-by-symbol lists are sealed)
        if (rec["basis"] == "COUNT_EQUALS_INVENTORY" and (rec["addedCount"] or rec["removedCount"])) \
                or n != INVENTORY_REFERENCE_COUNT + rec["addedCount"] - rec["removedCount"]:
            _fail("ROSTER_NOT_COVERING_INVENTORY")
        return
    added, removed = rec["added"], rec["removed"]
    if rec["addedCount"] != len(added) or rec["removedCount"] != len(removed) \
            or any(x["code"] != RECON_ADDED for x in added) or any(x["code"] != RECON_REMOVED for x in removed):
        _fail("RECONCILIATION_MISMATCH")
    ai, ri = [x["symbolId"] for x in added], [x["symbolId"] for x in removed]
    if len(set(ai)) != len(ai) or len(set(ri)) != len(ri) or set(ai) & set(ri):
        _fail("RECONCILIATION_MISMATCH")
    if rec["basis"] == "COUNT_EQUALS_INVENTORY" and (ai or ri):
        _fail("RECONCILIATION_MISMATCH")
    if n != INVENTORY_REFERENCE_COUNT + len(ai) - len(ri):
        _fail("ROSTER_NOT_COVERING_INVENTORY")
    if roster_ids is not None and (not set(ai) <= roster_ids or set(ri) & roster_ids):
        _fail("RECONCILIATION_MISMATCH")


def _check_universe_consistency(doc) -> None:
    n = _nonvacuous(doc["rosterCount"], "ROSTER_EMPTY")
    if sum(r["symbols"] for r in doc["countsByAssetClass"]) != n or sum(r["symbols"] for r in doc["countsByCategory"]) != n:
        _fail("UNIVERSE_COUNTS_MISMATCH")
    if doc["rosterDeltaVsInventory"] != n - INVENTORY_REFERENCE_COUNT:
        _fail("ROSTER_DELTA_MISMATCH")
    _check_recon(doc["rosterReconciliation"], n)


def _check_terms_consistency(doc, allow_absent_reference: bool = False) -> None:
    rows = doc["symbols"]
    _nonvacuous(len(rows), "ROSTER_EMPTY")
    _unique(rows)  # m-6
    if doc["rosterCount"] != len(rows):
        _fail("ROSTER_COUNT_MISMATCH")
    if doc["rosterDeltaVsInventory"] != len(rows) - INVENTORY_REFERENCE_COUNT:
        _fail("ROSTER_DELTA_MISMATCH")
    counts = {}
    for r in rows:
        counts[r["status"]] = counts.get(r["status"], 0) + 1
        if r["status"] not in ACCEPTED_SYMBOL_STATUSES:
            _fail("PUBLIC_TERMS_WITH_FAILED_SYMBOL")  # a failed capture is never published as complete
        if r["status"] != ST_NO_DETAILS and (r["capturedAtUtc"] is None or r["termsDating"] is None):
            _fail("TERMS_RECORD_UNDATED")
        if r["termsDating"] is not None and r["capturedAtUtc"] is not None and \
                (r["capturedAtUtc"] >= DEV_END_UTC) != (r["termsDating"] == OOS_DATED):
            _fail("TERMS_DATING_INCONSISTENT")
    if counts != doc["symbolStatusCounts"]:
        _fail("STATUS_COUNTS_MISMATCH")
    if (doc["capturedAtUtc"] >= DEV_END_UTC) != (doc["termsDating"] == OOS_DATED):
        _fail("TERMS_DATING_INCONSISTENT")
    if not doc["dynamicLeverageComplete"]:
        _fail("PUBLIC_TERMS_WITH_FAILED_LEVERAGE")
    # M-1 (DIRECTOR): captured > 0 and captured == roster - enumerated exclusions (each with its code), no tolerance.
    captured = [r for r in rows if r["status"] == ST_CAPTURED]
    excl = sorted((r["symbolId"], r["status"]) for r in rows if r["status"] in EXCLUSION_STATUSES)
    _nonvacuous(doc["capturedCount"], "NO_CAPTURED_SYMBOLS")
    if doc["capturedCount"] != len(captured) or doc["exclusionCount"] != len(doc["exclusions"]) \
            or sorted((x["symbolId"], x["code"]) for x in doc["exclusions"]) != excl:
        _fail("EXCLUSIONS_NOT_ENUMERATED")
    if len(captured) + len(excl) != len(rows):
        _fail("CAPTURED_NOT_ROSTER_MINUS_EXCLUSIONS")
    if exclusions_above_threshold(len(captured), len(excl), len(rows)):  # M-2, same bound as the collector
        _fail("EXCLUSIONS_ABOVE_THRESHOLD")
    # m-10: tiers live in the sealed payload (check_sealed_terms_tiers); public carries counts only. A complete
    # document must show at least one referenced leverageId and an OK tier list for every referenced leverageId.
    referenced = {r["leverageId"] for r in rows if r["leverageId"] is not None}
    _nonvacuous(len(referenced), "NO_LEVERAGE_IDS")
    # m-12: public leverageId is a per-run ordinal; the distinct values must be exactly 1..k.
    if referenced != set(range(1, len(referenced) + 1)):
        _fail("LEVERAGE_ID_NOT_PER_RUN_ORDINAL")
    if doc["referencedLeverageIdCount"] != len(referenced) or doc["leverageTiersOkCount"] != len(referenced):
        _fail("LEVERAGE_TIERS_MISSING")
    lv = doc["dynamicLeverageStatusCounts"]
    if sum(lv.values()) != len(rows) or any(k.startswith("FAILED_") for k in lv):
        _fail("PUBLIC_TERMS_WITH_FAILED_LEVERAGE")
    if allow_absent_reference:
        rec = doc["rosterReconciliation"]
        if rec["basis"] != "UNEXPLAINED" or rec["addedCount"] or rec["removedCount"] or rec.get("added") or rec.get("removed"):
            _fail("ROSTER_INCOMPLETE_LABEL_WITHOUT_ABSENT_REFERENCE")
    else:
        _check_recon(doc["rosterReconciliation"], len(rows), {r["symbolId"] for r in rows})


# --------------------------------------------------------------------------- lane runners
def run_discovery(b, plain: Path, wall_ms=None, reference=_LOAD) -> tuple:
    wall_ms = wall_ms or (lambda: int(time.time() * 1000))
    light = b.light_symbols()
    cats = b.symbol_categories()
    classes = b.asset_classes()
    universe = classify_universe(light, cats, classes)
    require_unique_roster(universe)
    cov = roster_coverage([x["symbolId"] for x in universe], load_reference_roster() if reference is _LOAD else reference)
    reasons = discovery_reasons(universe, cov)
    now = int(wall_ms())
    col.write_json(plain / "symbol_universe.json", {
        "schema": "mxm.broker.symbol-universe.sealed.v1", "lane": LANE_DISCOVERY, "complete": not reasons,
        "incompleteReasons": reasons, "rosterReconciliation": cov, "capturedAtUtc": col.iso(now),
        "capturedAtMs": now, "termsDating": terms_dating(now), "symbols": universe, "categories": cats,
        "assetClasses": classes, "readOnly": True, "orders": 0})
    summary = {"lane": LANE_DISCOVERY, "complete": not reasons, "rosterCount": len(universe),
               "unclassifiedCount": sum(1 for x in universe if not x.get("classified")),
               "rosterReconciliationBasis": cov["basis"], "incompleteReasons": ",".join(reasons) or None}
    if reasons:
        return build_public_universe_incomplete(universe, now, cov, reasons), summary
    return build_public_universe(universe, now, cov), summary


MARGIN_LADDER_MULTIPLES = (1, 2, 5, 10)


def margin_ladder_volumes(min_volume, step_volume, max_volume) -> list:
    """(multiple, volume) for minVolume and minVolume*{2,5,10}, step-aligned down onto the minVolume grid and <= maxVolume."""
    if type(min_volume) is not int or min_volume <= 0:
        return []
    out = []
    for k in MARGIN_LADDER_MULTIPLES:
        v = min_volume * k
        if type(step_volume) is int and step_volume > 0 and v > min_volume:
            v = min_volume + ((v - min_volume) // step_volume) * step_volume
        if type(max_volume) is int and max_volume > 0 and v > max_volume:
            continue
        if any(v == x for _, x in out):
            continue
        out.append((k, v))
    return out


def run_full_terms(b, plain: Path, *, capture_margin: bool = False, deadline_s: float = DEADLINE_S_DEFAULT,
                   max_reconnects: int = MAX_RECONNECTS, clock=time.monotonic, wall_ms=None, reference=_LOAD) -> tuple:
    wall_ms = wall_ms or (lambda: int(time.time() * 1000))
    sess = _Session(b, max_reconnects, clock() + deadline_s if deadline_s else None, clock)
    started = int(wall_ms())
    light = b.light_symbols()
    universe = classify_universe(light, b.symbol_categories(), b.asset_classes())
    assets = b.assets()
    ids = [u["symbolId"] for u in universe]
    require_unique_roster(universe)
    cov = roster_coverage(ids, load_reference_roster() if reference is _LOAD else reference)
    rows, statuses, stats = capture_symbol_details(sess, ids, wall_ms)
    lev = {}
    for lid in sorted({r["leverageId"] for r in rows.values() if r.get("leverageId") is not None}):
        if sess.expired():
            lev[lid] = {"status": "FAILED_TIMEOUT", "tiers": None, "capturedAtMs": int(wall_ms())}
            continue
        lev[lid] = capture_leverage(sess, lid, wall_ms)
    account = capture_account(sess, wall_ms)
    margin_status = {}
    if capture_margin:  # OFF by default; price dependent at the capture date => sealed only, OOS_DATED
        # D21 (DIRECTOR ask-6ufjz5): one ProtoOAExpectedMarginReq per symbol carrying minVolume and the
        # step-aligned minVolume x {2, 5, 10} volumes that stay <= maxVolume. Values stay SEALED.
        stopped = False
        for sid in ids:
            r = rows.get(sid)
            if r is None or statuses.get(sid) != ST_CAPTURED:
                continue
            if stopped or sess.expired():
                stopped = True
                margin_status[sid] = "MARGIN_NOT_CAPTURED"
                continue
            vols = margin_ladder_volumes(r.get("minVolume"), r.get("stepVolume"), r.get("maxVolume"))
            if not vols:
                margin_status[sid] = "NO_MIN_VOLUME"
                continue
            try:
                em = b.expected_margin(sid, [v for _, v in vols])
                points = []
                by_vol = {}
                for item in (em or []):
                    if isinstance(item, dict) and type(item.get("volume")) is int:
                        by_vol[item["volume"]] = item
                for mult, v in vols:
                    got = by_vol.get(v)
                    points.append({"multiple": mult, "volume": v,
                                   "buyMargin": None if got is None else got.get("buyMargin"),
                                   "sellMargin": None if got is None else got.get("sellMargin")})
                r["expectedMarginLadderOosDated"] = {"termsDating": terms_dating(int(wall_ms())), "points": points}
                margin_status[sid] = "OK" if em and all(pt["buyMargin"] is not None for pt in points) else "FAILED_EMPTY"
            except Exception:
                margin_status[sid] = "FAILED_UNKNOWN"
    else:
        for sid in ids:
            if statuses.get(sid) == ST_CAPTURED:
                margin_status[sid] = "NOT_REQUESTED"
    ladder_counts = {}
    for stt in margin_status.values():
        ladder_counts[stt] = ladder_counts.get(stt, 0) + 1
    ladder_counts = dict(sorted(ladder_counts.items()))
    reasons = terms_reasons(ids, statuses, rows, lev, account, cov)
    complete = not reasons
    acc_class, acc_basis = account_class_evidence(account)
    col.write_json(plain / "full_universe_terms.json", {
        "schema": "mxm.broker.full-universe-terms.sealed.v1", "lane": LANE_TERMS, "complete": complete,
        "capturedAtUtc": col.iso(started), "capturedAtMs": started, "termsDating": terms_dating(started),
        "termsDatingRule": TERMS_DATING_RULE, "symbols": universe,
        "terms": {str(k): v for k, v in sorted(rows.items())}, "symbolStatus": {str(k): v for k, v in statuses.items()},
        "incompleteReasons": reasons, "rosterReconciliation": cov,
        "accountClassEvidence": {"value": acc_class, "basis": acc_basis, "status": "NEDEMONSTRAT", "rule": ACCOUNT_CLASS_RULE},
        "leverage": {str(k): v for k, v in sorted(lev.items())}, "account": account, "assets": {str(k): v for k, v in assets.items()},
        "expectedMarginCaptured": bool(capture_margin), "expectedMarginStatus": {str(k): v for k, v in margin_status.items()},
        "ladderCaptureStatusCounts": ladder_counts,
        "captureStats": stats, "reconnects": sess.reconnects, "readOnly": True, "orders": 0})
    summary = {"lane": LANE_TERMS, "complete": complete, "rosterCount": len(universe),
               "capturedCount": sum(1 for s in ids if statuses.get(s) == ST_CAPTURED),
               "exclusionCount": sum(1 for s in ids if statuses.get(s) in EXCLUSION_STATUSES),
               "distinctLeverageIds": len(lev), "leverageOk": sum(1 for v in lev.values() if v["status"] == DYN_LEV_OK),
               "batchesSent": stats["batchesSent"], "reconnects": sess.reconnects,
               "expectedMarginCaptured": bool(capture_margin), "rosterReconciliationBasis": cov["basis"],
               "incompleteReasons": ",".join(reasons) or None}
    reference_loaded = load_reference_roster() if reference is _LOAD else reference
    if complete:
        doc = build_public_terms(universe, rows, statuses, lev, assets, started, cov)
        doc["ladderCaptureStatusCounts"] = ladder_counts  # counts only; values stay sealed
        return doc, summary
    if roster_reference_absent_eligible(reasons, cov, len(universe), reference_loaded):
        try:
            check_sealed_terms_tiers(json.loads((plain / "full_universe_terms.json").read_text(encoding="utf-8")), force=True)
        except UniverseLeak:
            pass
        else:
            doc = build_public_terms_roster_incomplete(universe, rows, statuses, lev, assets, started, cov)
            doc["ladderCaptureStatusCounts"] = ladder_counts
            return doc, summary
    doc = build_public_incomplete(universe, statuses, lev, started, stats, sess.reconnects, cov, reasons)
    doc["ladderCaptureStatusCounts"] = ladder_counts
    return doc, summary


# --------------------------------------------------------------------------- whole-tree guard
_TREE_ALLOW = tuple(re.compile(x) for x in (
    r"revision\.txt", r"SHA256SUMS", r"manifest\.json", r"collection-failed\.json",
    r"sealed/[A-Za-z0-9][A-Za-z0-9._+-]{0,200}\.sealed",
    r"public/public_symbol_universe_counts\.json", r"public/public_full_universe_terms\.json",
    r"public/public_full_universe_terms_incomplete\.json", r"public/public_symbol_universe_counts_incomplete\.json",
    r"public/public_full_universe_terms_roster_incomplete\.json"))
_LANE_PUBLIC = {LANE_DISCOVERY: (PUBLIC_UNIVERSE_FILE, PUBLIC_UNIVERSE_INCOMPLETE_FILE),
                LANE_TERMS: (PUBLIC_TERMS_FILE, PUBLIC_INCOMPLETE_FILE)}
_MANIFEST_KEYS = {"sealed", "runId", "lane", "complete", "files", "summary"}
_FILE_META_KEYS = {"plainSha256", "plainBytes", "sealed", "sealedSha256"}
_SUMMARY_KEYS = {"lane", "complete", "rosterCount", "unclassifiedCount", "capturedCount", "exclusionCount",
                 "distinctLeverageIds", "leverageOk", "batchesSent", "reconnects", "expectedMarginCaptured",
                 "rosterReconciliationBasis", "incompleteReasons", "publicFile", "publicSha256"}
_FAILED_KEYS = {"status", "code", "plaintextWiped", "readOnly", "orders", "lane"}
_PUBLIC_CODE = re.compile(r"^[A-Za-z0-9_:,./\-]{1,160}$")


def _validate_manifest(doc) -> None:
    if not isinstance(doc, dict) or set(doc) != _MANIFEST_KEYS or doc["sealed"] is not True \
            or doc["lane"] not in LANES or type(doc["complete"]) is not bool:
        _fail("MANIFEST_SCHEMA")
    if doc["runId"] is not None and not re.fullmatch(r"[0-9]{1,20}", str(doc["runId"])):
        _fail("MANIFEST_SCHEMA")
    if not isinstance(doc["files"], dict) or not isinstance(doc["summary"], dict) \
            or not set(doc["summary"]) <= _SUMMARY_KEYS:
        _fail("MANIFEST_SCHEMA")
    for rel, meta in doc["files"].items():
        if not re.fullmatch(r"[a-z_]{1,64}\.json", rel) or not isinstance(meta, dict) or set(meta) != _FILE_META_KEYS:
            _fail("MANIFEST_FILE_ENTRY")
    for k, v in doc["summary"].items():
        if not (v is None or type(v) in (int, bool) or (isinstance(v, str) and _PUBLIC_CODE.fullmatch(v))):
            _fail("MANIFEST_SUMMARY_VALUE")


def check_tree(root: Path, forbidden_hashes=None) -> int:
    """Whole upload tree: path allowlist, clear files re-validated + identity hash scan, sealed = envelopes.
    Fails closed on ANY exception and then deletes every clear public file and every non-allowlisted file."""
    from research.mxm_public_contract_terms import (PublicTermsLeak, _check_sealed_file, _load_forbidden_hashes,
                                                    _scan_forbidden_hashes)
    root = Path(root)
    files, stray, manifest, receipt, public = [], [], None, None, {}
    try:
        for dirpath, dirnames, filenames in os.walk(root, followlinks=False):
            for n in list(dirnames) + list(filenames):
                if (Path(dirpath) / n).is_symlink():
                    stray.append(Path(dirpath) / n)
            files.extend(Path(dirpath) / n for n in filenames if not (Path(dirpath) / n).is_symlink())
        for p in files:
            rel = p.relative_to(root).as_posix()
            if not p.is_file() or not any(rx.fullmatch(rel) for rx in _TREE_ALLOW):
                stray.append(p)
        if stray:
            _fail("UNEXPECTED_FILE_IN_UPLOAD_TREE")
        hashes = _load_forbidden_hashes(forbidden_hashes)
        for p in sorted(files):
            rel = p.relative_to(root).as_posix()
            if rel.startswith("public/"):
                if hashes is None:
                    _fail("FORBIDDEN_VALUES_UNAVAILABLE")
                d = json.loads(p.read_text(encoding="utf-8"))
                validate_public(rel, d)
                _scan_forbidden_hashes(d, hashes)
                public[rel] = p
            elif rel.startswith("sealed/"):
                _check_sealed_file(p, True)
            elif rel == "manifest.json":
                d = json.loads(p.read_text(encoding="utf-8"))
                _validate_manifest(d)
                _scan_forbidden_hashes(d, hashes)
                manifest = d
            elif rel == "collection-failed.json":
                d = json.loads(p.read_text(encoding="utf-8"))
                if not isinstance(d, dict) or set(d) != _FAILED_KEYS or not _PUBLIC_CODE.fullmatch(str(d["code"])):
                    _fail("FAILED_RECEIPT_SCHEMA")
                receipt = d
            elif rel == "revision.txt":
                if not re.fullmatch(r"[0-9a-f]{40}\n?", p.read_text(encoding="ascii")):
                    _fail("REVISION_MALFORMED")
            elif rel == "SHA256SUMS":
                for line in p.read_text(encoding="utf-8").splitlines():
                    mm = re.fullmatch(r"([0-9a-f]{64})  ([A-Za-z0-9._/+-]{1,300})", line)
                    if not mm or ".." in mm.group(2).split("/") or not (root / mm.group(2)).is_file() \
                            or col.sha256_file(root / mm.group(2)) != mm.group(1):
                        _fail("SHA256SUMS_MISMATCH")
        # m-7: exactly one terminal record; the manifest must name the one public file its lane/complete flag allows.
        if (manifest is None) == (receipt is None):
            _fail("MANIFEST_RECEIPT_AMBIGUOUS")
        if receipt is not None and public:
            _fail("PUBLIC_WITH_FAILURE_RECEIPT")
        if manifest is not None:
            if manifest["lane"] == LANE_TERMS and not manifest["complete"] and set(public) == {PUBLIC_ROSTER_INCOMPLETE_FILE}:
                want = PUBLIC_ROSTER_INCOMPLETE_FILE
            else:
                want = _LANE_PUBLIC[manifest["lane"]][0 if manifest["complete"] else 1]
            if PUBLIC_ROSTER_INCOMPLETE_FILE in public and (manifest["complete"] or manifest["lane"] != LANE_TERMS):
                _fail("ROSTER_INCOMPLETE_LABEL_ON_COMPLETE_MANIFEST")
            sm = manifest["summary"]
            if set(public) != {want} or sm.get("publicFile") != want or sm.get("complete") is not manifest["complete"] \
                    or sm.get("lane") != manifest["lane"] or sm.get("publicSha256") != col.sha256_file(public[want]):
                _fail("MANIFEST_PUBLIC_MISMATCH")
    except Exception as exc:
        # m-7: an invalid tree publishes nothing clear: public files, manifest and receipt are all removed.
        doomed = [p for p in files if p.relative_to(root).as_posix().startswith("public/")
                  or p.relative_to(root).as_posix() in ("manifest.json", "collection-failed.json")] + stray
        for p in doomed:
            try:
                p.unlink(missing_ok=True)
            except Exception:
                pass
        code = str(exc) if isinstance(exc, (UniverseLeak, PublicTermsLeak)) else "EXCEPTION:" + type(exc).__name__
        print("MXM_UNIVERSE_GUARD_FAILED " + code, file=sys.stderr)
        return 1
    print("MXM_UNIVERSE_GUARD_OK files=%d" % len(files))
    return 0


# --------------------------------------------------------------------------- main
def _load_unified_plan(lane: str) -> None:
    raw = os.environ.get("MXM_UNIFIED_PLAN", "").strip()
    if not raw:
        return
    plan = json.loads(raw)
    if plan.get("lane") != lane or plan.get("mode") != LANES[lane] or plan.get("readOnly") is not True \
            or plan.get("orderExecutionAllowed") is not False:
        raise SystemExit("MXM_UNIVERSE_PLAN_MISMATCH")


def collect(args, *, broker_factory=None, seal_fn=None, clock=time.monotonic, wall_ms=None) -> int:
    lane = args.lane
    if lane not in LANES:
        raise SystemExit("MXM_UNIVERSE_LANE_INVALID")
    _load_unified_plan(lane)
    # D21: --capture-expected-margin is now a workflow input (default OFF) and a D3c profile; --no-seal stays refused in CI.
    if os.environ.get("GITHUB_ACTIONS") == "true" and args.no_seal:
        raise SystemExit("MXM_UNIVERSE_OPTION_REFUSED_IN_CI")
    broker_factory = broker_factory or UniverseBroker
    seal_fn = seal_fn or col.seal_outputs
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    if any(p.name != "revision.txt" for p in out.iterdir()):
        raise SystemExit("MXM_UNIVERSE_OUT_NOT_EMPTY")
    plain = col.make_plain_dir(out)
    col._ACTIVE_PLAIN.append(plain)
    col.install_signal_handlers()
    rc = 0
    try:
        b = broker_factory()
        try:
            b.connect()
            forbidden = list(getattr(b, "forbidden_public_values", lambda: [])())
            if lane == LANE_DISCOVERY:
                doc, summary = run_discovery(b, plain, wall_ms)
                rel = PUBLIC_UNIVERSE_FILE if summary["complete"] else PUBLIC_UNIVERSE_INCOMPLETE_FILE
            else:
                doc, summary = run_full_terms(b, plain, capture_margin=bool(args.capture_expected_margin),
                                              deadline_s=args.deadline_s, clock=clock, wall_ms=wall_ms)
                if summary["complete"]:
                    rel = PUBLIC_TERMS_FILE
                elif isinstance(doc, dict) and doc.get("rosterStatus") == ROSTER_STATUS_REFERENCE_ABSENT:
                    rel = PUBLIC_ROSTER_INCOMPLETE_FILE
                else:
                    rel = PUBLIC_INCOMPLETE_FILE
        finally:
            b.close()
        try:
            validate_public(rel, doc, forbidden)
        except UniverseLeak as exc:
            raise col.CollectionFailure("MXM_UNIVERSE_PUBLIC_GUARD:" + str(exc)) from None
        if lane == LANE_TERMS and (summary["complete"] or rel == PUBLIC_ROSTER_INCOMPLETE_FILE):
            # m-10: tier presence for every referenced leverageId is verified on the SEALED payload (plaintext here,
            # before sealing); the clear document carries counts only.
            try:
                check_sealed_terms_tiers(json.loads((plain / "full_universe_terms.json").read_text(encoding="utf-8")),
                                         force=rel == PUBLIC_ROSTER_INCOMPLETE_FILE)
            except UniverseLeak as exc:
                raise col.CollectionFailure("MXM_UNIVERSE_SEALED_GUARD:" + str(exc)) from None
        from research.mxm_public_contract_terms import default_forbidden_hashes_path, record_forbidden_values
        hp = default_forbidden_hashes_path()
        if hp is not None:  # salted hashes for check-tree; $RUNNER_TEMP, never uploaded
            record_forbidden_values(forbidden, hp)
        col.write_json(out / rel, doc)
        summary["publicFile"] = rel
        summary["publicSha256"] = col.sha256_file(out / rel)
        if args.no_seal:
            files = {p.relative_to(plain).as_posix(): {"plainSha256": col.sha256_file(p), "plainBytes": p.stat().st_size,
                                                       "sealed": "", "sealedSha256": ""}
                     for p in sorted(plain.rglob("*")) if p.is_file()}
        else:
            files = seal_fn(plain, out, Path(args.recipient), False)
        col.write_json(out / "manifest.json", {"sealed": not args.no_seal, "runId": os.environ.get("GITHUB_RUN_ID") or None,
                                               "lane": lane, "complete": summary["complete"], "files": files,
                                               "summary": summary})
        if not summary["complete"]:
            print("MXM_UNIVERSE_CAPTURE_INCOMPLETE_FAIL_CLOSED lane=%s" % lane, file=sys.stderr, flush=True)
            rc = 1
    except BaseException as exc:
        col.wipe(plain)
        col.wipe(out / "sealed")
        col.wipe(out / "public")
        (out / "manifest.json").unlink(missing_ok=True)
        code = col.public_code(exc)
        if not _PUBLIC_CODE.fullmatch(code):
            code = "MXM_UNIVERSE_COLLECTION_FAILED"
        col.write_json(out / "collection-failed.json", {"status": "FAILED_CLOSED", "code": code, "plaintextWiped": True,
                                                         "readOnly": True, "orders": 0, "lane": lane})
        print("MXM_UNIVERSE_COLLECTION_FAILED_CLOSED " + code, file=sys.stderr, flush=True)
        if isinstance(exc, KeyboardInterrupt):
            raise
        rc = 1
    finally:
        col.wipe(plain)
        if plain in col._ACTIVE_PLAIN:
            col._ACTIVE_PLAIN.remove(plain)
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(out.rglob("*")):
            if p.is_file() and p.name != "SHA256SUMS":
                f.write("%s  %s\n" % (col.sha256_file(p), p.relative_to(out).as_posix()))
    print("MXM_UNIVERSE_COLLECTION_%s %s" % ("DONE" if rc == 0 else "NOT_COMPLETE", lane), flush=True)
    return rc


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("collect")
    c.add_argument("--lane", required=True, choices=sorted(LANES))
    c.add_argument("--recipient", required=True)
    c.add_argument("--out", required=True)
    c.add_argument("--capture-expected-margin", action="store_true",
                   help="OFF by default; price dependent (OOS dated), sealed only; refused in CI")
    c.add_argument("--no-seal", action="store_true", help="local dry run only; refused when GITHUB_ACTIONS=true")
    c.add_argument("--deadline-s", type=float, default=DEADLINE_S_DEFAULT)
    t = sub.add_parser("check-tree")
    t.add_argument("root")
    t.add_argument("--forbidden-hashes", default="")
    args = ap.parse_args(argv)
    if args.cmd == "collect":
        return collect(args)
    return check_tree(Path(args.root), args.forbidden_hashes or None)


if __name__ == "__main__":
    sys.exit(main())
