#!/usr/bin/env python3
"""MXM Wave 2 - strictly READ-ONLY historical broker data collection hook (MC-12).

Contract (from .github/workflows/mxm-wave2-readonly-data-collection.yml):

    python -m research.mxm_wave2_readonly_collect --recipient wave2-recipient --out wave2-collection
    env: MXM_WAVE2_PLAN = {"mode": ..., "symbols": [...], "startMs": ..., "endMs": ...,
                           "readOnly": true, "lane": "D1(+D4 derived)" | "D2" | "D3"}
         R3_CTRADER_CLIENT_ID, R3_CTRADER_CLIENT_SECRET, R3_CTRADER_ACCESS_TOKEN
         (protected environment mxm-r3-pepperstone-v1; never logged)

Modes (lanes of clean_slate_alpha_architecture.md section 6):
  contract_specs      D3: ProtoOASymbolByIdReq + ProtoOAExpectedMarginReq(minVolume)
  h1_m5_bid_ask       D1: H1 and M5 BID/ASK bars aggregated causally from BID and ASK
                          historical ticks (Open API trendbars carry no quote side, so
                          both sides are rebuilt from ProtoOAGetTickDataReq BID/ASK);
                          D4: close/weekend gaps derived offline from the D1 H1 bars.
  full_session_ticks  D2: raw BID/ASK ticks, '<qq' (unix_ms, price*1e5) records, plus
                          coverage intervals, including JPN225-F full session.

Safety:
  * every outbound request passes research.guard.require_read_only_request (allowlist:
    auth, roster, symbol details, expected margin, trendbars, tick data). No order,
    position, or account mutation message can be sent;
  * authentication reuses research.owner_readonly_auth.authenticate (frozen original
    LIVE account binding, read-only traffic);
  * output is sealed with the run-bound recipient public key (research.custody.seal_new)
    and accompanied by a SHA-256 manifest; plaintext is removed unless --keep-plain;
  * refuses windows ending in the future and plans not marked readOnly;
  * MC-18 R2: the plaintext directory <out>/plain is ALWAYS wiped on any failure
    (try/except BaseException + finally), so the workflow's 'if: always()' upload can
    never publish partial plaintext (B6);
  * MC-18 R3 (N3): plaintext lane files are NEVER written inside --out. They live in a
    private 0700 mkdtemp directory OUTSIDE --out (under $RUNNER_TEMP when set), and
    SIGTERM/SIGINT/SIGHUP handlers wipe it and exit non-zero. Even SIGKILL (which no
    handler can catch) can therefore never leave plaintext in the uploaded --out; incomplete pages, budget exhaustion or a
    symbol missing from the broker roster abort non-zero (M3); exception details are
    redacted through research.guard.redact_text (m15); --keep-plain is refused in CI;
  * every D1/D2 run also captures the D3 contract terms + account fields
    (ProtoOATraderReq / ProtoOAAssetListReq, both in the read-only allowlist) so one
    collection run is self-contained for the offline evaluation;
  * D3b public_contract_terms (Dev): the strict D3 capture sealed exactly like D3 (the D3b-only extra captures
    below land in the sealed contract_specs.json; the sealed collection-status.json carries NO account identifier:
    forbidden public values are kept out of the status in a process-local list), plus ProtoOASymbol
    distance/rollover fields, ProtoOALightSymbol baseAsset and ProtoOAGetDynamicLeverageByIDReq tiers (already
    allowlisted), and ONE clear allowlist-only file public/public_contract_terms.json built and leak-guarded by
    research.mxm_public_contract_terms (fail closed; account identifiers are forbidden values; their salted hashes
    go to $RUNNER_TEMP for the check-tree step, never into --out). That clear file is uploaded inside the artifact
    mxm-broker-readonly-collection.
    The D3/D1/D2 lanes are byte-for-byte unchanged in behaviour;
  * known limits: see research/WAVE2_HOOKS_DISCLOSURES.md (300-minute workflow timeout,
    <= 400-day tick chunks, D1-only OOS evaluation, BTC/ETH swap exclusion).
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import os
import shutil
import signal
import tempfile
import struct
import sys
import time
from collections import deque
from datetime import datetime, timezone
from decimal import Decimal
from pathlib import Path

HOUR = 3_600_000
M5 = 300_000
DAY = 86_400_000
PRICE_SCALE = Decimal(100_000)
QQ = struct.Struct("<qq")
MAX_TICK_PAGES_DEFAULT = 200_000
REQUEST_SPACING_S = 0.25  # historical requests are rate limited by the server
LEAF_MAX_RETRIES = 3
LEAF_RETRY_BACKOFF_BASE_S = 1.0
# A leaf is acceptable only when the provider verified it complete or explicitly had no quotes.
ACCEPTED_LEAVES = ("VERIFIED_COMPLETE_PAGE", "PROVIDER_NO_QUOTES")
TERMS_STATUS_CAPTURED = "TERMS_CAPTURED"
TERMS_STATUS_INCOMPLETE = "TERMS_INCOMPLETE"
TERMS_STATUS_UNAVAILABLE = "TERMS_UNAVAILABLE_AT_CAPTURE"
STRICT_TERMS_MODES = ("contract_specs", "public_contract_terms")
D3B_EXTRA_FIELDS = ["slDistance", "tpDistance", "gslDistance", "gslCharge", "distanceSetIn", "maxExposure",
                    "guaranteedStopLoss", "rolloverCommission", "rolloverCommission3Days", "skipRolloverDays"]
REQUIRED_CONTRACT_FIELDS = (
    "digits",
    "pipPosition",
    "minVolume",
    "stepVolume",
    "maxVolume",
    "lotSize",
    "commissionType",
    "preciseTradingCommissionRate",
    "pnlConversionFeeRate",
)


class CollectionFailure(Exception):
    """Fail-closed collection error carrying a public, non-sensitive code."""


class DynamicLeverageFailure(Exception):
    """Dynamic-leverage capture failure carrying ONLY a closed code (never server or exception text)."""

    def __init__(self, code: str):
        super().__init__(code)
        self.code = code


def dynamic_leverage_failure_status(exc: BaseException) -> str:
    """Exception -> closed FAILED_<code> public status. Raw exception text is never used."""
    from research.mxm_public_contract_terms import dynamic_leverage_failed
    if isinstance(exc, DynamicLeverageFailure):
        return dynamic_leverage_failed(exc.code)
    if isinstance(exc, TimeoutError):
        return dynamic_leverage_failed("TIMEOUT")
    try:
        from research.guard import CaptureContractError  # type: ignore
        if isinstance(exc, CaptureContractError):
            return dynamic_leverage_failed("GUARD")
    except Exception:
        pass
    if isinstance(exc, (ValueError, TypeError, KeyError, AttributeError, IndexError)):
        return dynamic_leverage_failed("PARSE")
    return dynamic_leverage_failed("UNKNOWN")


def dynamic_leverage_capture(lev_fn, leverage_id) -> tuple:
    """One read-only tier capture -> (tiers | None, closed public status)."""
    from research.mxm_public_contract_terms import DYN_LEV_OK, dynamic_leverage_failed, dynamic_leverage_tiers_valid
    if lev_fn is None:
        return None, dynamic_leverage_failed("UNSUPPORTED")
    try:
        res = lev_fn(leverage_id)
        tiers = res.get("tiers") if isinstance(res, dict) else None
        if not isinstance(tiers, list):
            return None, dynamic_leverage_failed("PARSE")
        if not tiers:
            return None, dynamic_leverage_failed("EMPTY")
        if not all(isinstance(t, dict) for t in tiers):
            return None, dynamic_leverage_failed("PARSE")
        tiers = sorted(tiers, key=lambda t: (type(t.get("volumeWire")) is not int, t.get("volumeWire") or 0))
        if not dynamic_leverage_tiers_valid(tiers, wire=True):  # m-1: null/<=0/duplicate tiers are never OK
            return None, dynamic_leverage_failed("PARSE")
        return tiers, DYN_LEV_OK
    except Exception as exc:
        return None, dynamic_leverage_failure_status(exc)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2, sort_keys=True, default=str) + "\n")


def iso(ms) -> str | None:
    if ms is None:
        return None
    return datetime.fromtimestamp(ms / 1000, timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def load_plan(args) -> dict:
    raw = os.environ.get("MXM_WAVE2_PLAN", "").strip()
    if raw:
        plan = json.loads(raw)
    else:
        if not (args.mode and args.symbols and args.start_utc and args.end_utc):
            raise SystemExit("MXM_WAVE2_PLAN_MISSING")
        def ts(v):
            return int(datetime.strptime(v, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)
        plan = {"mode": args.mode, "symbols": [s.strip() for s in args.symbols.split(",") if s.strip()],
                "startMs": ts(args.start_utc), "endMs": ts(args.end_utc), "readOnly": True}
    if plan.get("readOnly") is not True:
        raise SystemExit("MXM_WAVE2_PLAN_NOT_READ_ONLY")
    if plan.get("mode") not in ("contract_specs", "public_contract_terms", "h1_m5_bid_ask", "full_session_ticks"):
        raise SystemExit("MXM_WAVE2_PLAN_MODE_INVALID")
    syms = plan.get("symbols") or []
    if not (1 <= len(syms) <= 25) or len(set(syms)) != len(syms):
        raise SystemExit("MXM_WAVE2_PLAN_SYMBOLS_INVALID")
    now = int(time.time() * 1000)
    if not (1_546_300_800_000 <= int(plan["startMs"]) < int(plan["endMs"]) <= now):
        raise SystemExit("MXM_WAVE2_PLAN_WINDOW_INVALID")
    if plan["mode"] == "full_session_ticks" and plan["endMs"] - plan["startMs"] > 400 * DAY:
        raise SystemExit("MXM_WAVE2_PLAN_TICK_WINDOW_TOO_LONG")
    return plan


# --------------------------------------------------------------------------- broker access
class ReadOnlyBroker:
    """Thin wrapper around the existing read-only transport and auth primitives."""

    def __init__(self):
        from research.ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e  # type: ignore
        from research.decode import decode_side, need  # type: ignore
        from research.guard import require_read_only_request  # type: ignore
        from research.owner_official_eur_source import OfficialEvidenceTransport  # type: ignore
        from research.owner_readonly_auth import authenticate  # type: ignore
        self.m, self.e = m, e
        self.decode_side, self.need = decode_side, need
        self.guard = require_read_only_request
        self.t = OfficialEvidenceTransport()
        self.authenticate = authenticate
        self.requests = 0
        self.account = None
        self.quote_asset_ids = {}
        self.base_asset_ids = {}

    def connect(self):
        self.t.connect() if hasattr(self.t, "connect") and not getattr(self.t, "connected", False) else None
        self.account = self.authenticate(self.t)
        self.t.bind(self.account)
        return self.account

    def close(self):
        try:
            self.t.close()
        except Exception:
            pass

    def reconnect(self):
        """Close and re-establish the read-only transport + authenticated binding."""
        from research.owner_official_eur_source import OfficialEvidenceTransport  # type: ignore
        self.close()
        self.t = OfficialEvidenceTransport()
        return self.connect()

    def request(self, q):
        self.guard(q)
        for attempt in range(6):
            time.sleep(REQUEST_SPACING_S)
            self.requests += 1
            res = self.t.request(q)
            if type(res) is self.m.ProtoOAErrorRes and getattr(res, "errorCode", "") in (
                    "REQUEST_FREQUENCY_EXCEEDED", "SERVER_IS_UNDER_MAINTENANCE"):
                time.sleep(2.0 * (attempt + 1))
                continue
            return res
        return res

    def roster(self) -> dict:
        res = self.request(self.m.ProtoOASymbolsListReq(ctidTraderAccountId=self.account, includeArchivedSymbols=False))
        self.need(type(res) is self.m.ProtoOASymbolsListRes, "ROSTER_UNAVAILABLE")
        self.quote_asset_ids = {s.symbolName: s.quoteAssetId for s in res.symbol if s.HasField("quoteAssetId")}
        self.base_asset_ids = {s.symbolName: s.baseAssetId for s in res.symbol if s.HasField("baseAssetId")}
        return {s.symbolName: s.symbolId for s in res.symbol}

    def assets(self) -> dict:
        res = self.request(self.m.ProtoOAAssetListReq(ctidTraderAccountId=self.account))
        self.need(type(res) is self.m.ProtoOAAssetListRes, "ASSET_LIST_UNAVAILABLE")
        return {a.assetId: a.name for a in res.asset}

    def trader(self) -> dict:
        res = self.request(self.m.ProtoOATraderReq(ctidTraderAccountId=self.account))
        self.need(type(res) is self.m.ProtoOATraderRes, "TRADER_UNAVAILABLE")
        tr = res.trader
        return {"accountType": tr.accountType if tr.HasField("accountType") else None,
                "moneyDigits": tr.moneyDigits if tr.HasField("moneyDigits") else None,
                "swapFree": tr.swapFree if tr.HasField("swapFree") else None,
                "depositAssetId": tr.depositAssetId}

    def dynamic_leverage(self, leverage_id) -> dict:
        """Read-only ProtoOAGetDynamicLeverageByIDReq (D3b only): raw wire tiers for one leverageId."""
        from research.mxm_public_contract_terms import dynamic_leverage_broker_code
        res = self.request(self.m.ProtoOAGetDynamicLeverageByIDReq(ctidTraderAccountId=self.account,
                                                                   leverageId=int(leverage_id)))
        if type(res) is self.m.ProtoOAErrorRes:
            raise DynamicLeverageFailure(dynamic_leverage_broker_code(getattr(res, "errorCode", "")))
        if type(res) is not self.m.ProtoOAGetDynamicLeverageByIDRes:
            raise DynamicLeverageFailure("UNEXPECTED_RESPONSE")
        if res.leverage.leverageId != int(leverage_id):
            raise DynamicLeverageFailure("BINDING")
        return {"leverageId": res.leverage.leverageId,
                "tiers": [{"volumeWire": t.volume, "leverageWire": t.leverage} for t in res.leverage.tiers]}

    def forbidden_public_values(self) -> list:
        """Account identifiers that must never appear in the clear D3b output."""
        return [v for v in (self.account,) if v is not None]

    def symbol_details(self, ids):
        res = self.request(self.m.ProtoOASymbolByIdReq(ctidTraderAccountId=self.account, symbolId=list(ids)))
        self.need(type(res) is self.m.ProtoOASymbolByIdRes, "SYMBOL_DETAILS_UNAVAILABLE")
        return list(res.symbol)

    def expected_margin(self, sid, volume):
        res = self.request(self.m.ProtoOAExpectedMarginReq(ctidTraderAccountId=self.account, symbolId=sid, volume=[volume]))
        if type(res) is not self.m.ProtoOAExpectedMarginRes or not res.HasField("moneyDigits") or len(res.margin) != 1:
            return None
        digits = res.moneyDigits
        return {"buyMargin": str(Decimal(res.margin[0].buyMargin).scaleb(-digits)),
                "sellMargin": str(Decimal(res.margin[0].sellMargin).scaleb(-digits))}

    def tick_window(self, sid, side, lo, hi, budget):
        """BID/ASK ticks in [lo, hi]; verified-complete paging by bisection on hasMore
        with leaf-level retry + reconnect (3x exponential backoff) while keeping
        ACCEPTED_LEAVES strictly fail-closed."""
        try:
            from research.ctrader_transport import TransportError  # type: ignore
            transient_exc = (OSError, TimeoutError, ConnectionError, TransportError)
        except Exception:
            transient_exc = (OSError, TimeoutError, ConnectionError)

        pending = deque([(lo, hi)])
        accepted, leaves = [], []
        while pending:
            a, b = pending.popleft()
            if budget[0] <= 0:
                leaves.append([a, b, "PENDING_BUDGET", 0])
                continue
            res = None
            last_reason = "NO_RESPONSE"
            valid_res = None
            for attempt in range(LEAF_MAX_RETRIES + 1):
                if attempt > 0:
                    if budget[0] <= 0:
                        last_reason = "PENDING_BUDGET"
                        break
                    backoff = LEAF_RETRY_BACKOFF_BASE_S * (2 ** (attempt - 1))
                    if backoff > 0:
                        time.sleep(backoff)
                    try:
                        self.reconnect()
                    except transient_exc:
                        last_reason = "NO_RESPONSE"
                        continue
                budget[0] -= 1
                try:
                    res = self.request(self.m.ProtoOAGetTickDataReq(
                        ctidTraderAccountId=self.account, symbolId=sid,
                        type=side, fromTimestamp=a, toTimestamp=b,
                    ))
                except transient_exc:
                    res = None
                    last_reason = "NO_RESPONSE"
                    continue
                if res is None:
                    last_reason = "NO_RESPONSE"
                    continue
                if isinstance(res, self.m.ProtoOAErrorRes) and res.errorCode == "NO_QUOTES":
                    last_reason = "PROVIDER_NO_QUOTES"
                    valid_res = "NO_QUOTES"
                    break
                if type(res) is self.m.ProtoOAGetTickDataRes and res.IsInitialized() and res.HasField("hasMore"):
                    valid_res = res
                    break
                last_reason = "UNVERIFIED_RESPONSE"

            if valid_res is None:
                leaves.append([a, b, last_reason, 0])
                continue
            if valid_res == "NO_QUOTES":
                leaves.append([a, b, "PROVIDER_NO_QUOTES", 0])
                continue
            if valid_res.hasMore:
                if a == b:
                    leaves.append([a, b, "TRUNCATED_SINGLE_MILLISECOND", 0])
                else:
                    mid = (a + b) // 2
                    pending.appendleft((mid + 1, b))
                    pending.appendleft((a, mid))
                continue
            rows = self.decode_side(valid_res.tickData, a, b)
            accepted.extend(rows)
            leaves.append([a, b, "VERIFIED_COMPLETE_PAGE", len(rows)])
        accepted.sort(key=lambda r: r[0])
        return accepted, leaves


# --------------------------------------------------------------------------- aggregation
class Agg:
    __slots__ = ("o", "h", "l", "c", "n")

    def __init__(self, px):
        self.o = self.h = self.l = self.c = px
        self.n = 1

    def add(self, px):
        self.h = max(self.h, px)
        self.l = min(self.l, px)
        self.c = px
        self.n += 1


def add_ticks_to_bars(store, rows, side_idx, period):
    for at, price in rows:
        if price <= 0:
            continue
        key = at // period
        slot = store.setdefault(key, [None, None])
        px = Decimal(price) / PRICE_SCALE
        if slot[side_idx] is None:
            slot[side_idx] = Agg(px)
        else:
            slot[side_idx].add(px)


def write_bars(path: Path, store: dict, period: int) -> dict:
    rows = one_sided = 0
    with open(path, "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c",
                    "bid_ticks", "ask_ticks"])
        for key in sorted(store):
            bid, ask = store[key]
            if bid is None or ask is None:
                one_sided += 1
                continue
            w.writerow([key * period, bid.o, bid.h, bid.l, bid.c, ask.o, ask.h, ask.l, ask.c, bid.n, ask.n])
            rows += 1
    return {"barsBothSides": rows, "bucketsOneSided": one_sided}


def derive_gaps(h1_path: Path, out_path: Path) -> dict:
    """D4: gaps between consecutive H1 bars separated by more than 1h (session/weekend close)."""
    rows = list(csv.DictReader(open(h1_path)))
    gaps = []
    for prev, cur in zip(rows, rows[1:]):
        prev_close = int(prev["open_ms"]) + HOUR
        cur_open = int(cur["open_ms"])
        if cur_open - int(prev["open_ms"]) > HOUR:
            bid_gap = Decimal(cur["bid_o"]) / Decimal(prev["bid_c"]) - 1
            ask_gap = Decimal(cur["ask_o"]) / Decimal(prev["ask_c"]) - 1
            gaps.append({"prevBarOpenMs": int(prev["open_ms"]), "nextBarOpenMs": cur_open,
                         "closedMs": cur_open - prev_close,
                         "bidGapFraction": str(bid_gap), "askGapFraction": str(ask_gap)})
    abs_gaps = sorted(abs(Decimal(g["bidGapFraction"])) for g in gaps)
    q99 = abs_gaps[min(len(abs_gaps) - 1, int(0.99 * len(abs_gaps)))] if abs_gaps else None
    write_json(out_path, {"gaps": gaps, "count": len(gaps), "bidAbsGapQ99": str(q99) if q99 is not None else None})
    return {"gaps": len(gaps), "bidAbsGapQ99": str(q99) if q99 is not None else None}


# --------------------------------------------------------------------------- collection modes
def collect_contract_specs(b: ReadOnlyBroker, plan, ids, out: Path, *, strict: bool | None = None) -> dict:
    """Capture current contract terms; decoupled from historical bar/tick collection when strict=False.

    Zero fabrication: missing or failed contract fields remain None and are recorded with
    explicit provenance (TERMS_INCOMPLETE / TERMS_UNAVAILABLE_AT_CAPTURE) so downstream
    economic evaluation stays 100% fail-closed.
    """
    if strict is None:
        strict = (plan.get("mode") in STRICT_TERMS_MODES)
    extended = plan.get("mode") == "public_contract_terms"
    capture_errors = []

    def _capture_step(step: str, fn, fallback):
        if strict:
            return fn()
        try:
            return fn()
        except Exception as exc:
            capture_errors.append({"step": step, "symbol": None, "code": public_code(exc)})
            return fallback

    details_list = _capture_step("symbol_details", lambda: b.symbol_details(list(ids.values())), [])
    details = {d.symbolId: d for d in details_list}
    assets = _capture_step("assets", b.assets, {})
    account = _capture_step(
        "trader",
        b.trader,
        {"accountType": None, "moneyDigits": None, "swapFree": None, "depositAssetId": None},
    )
    account["depositAsset"] = assets.get(account.get("depositAssetId")) if assets else None
    account_missing = [] if account.get("depositAsset") else ["depositAsset"]

    now = int(time.time() * 1000)
    specs = {
        "schema": "mxm.wave2.contract-specs.v2",
        "observedAtUtc": iso(now),
        "observedAtMs": now,
        "historicalApplicability": "CURRENT_CAPTURE_CONDITIONAL_NOT_HISTORICAL",
        "account": account,
        "symbols": [],
    }
    fields = ["digits", "pipPosition", "minVolume", "stepVolume", "maxVolume", "lotSize", "commission",
              "commissionType", "preciseTradingCommissionRate", "minCommission", "minCommissionType",
              "swapLong", "swapShort", "swapCalculationType", "swapRollover3Days", "swapPeriod", "swapTime",
              "chargeSwapAtWeekends", "scheduleTimeZone", "tradingMode", "leverageId", "measurementUnits",
              "enableShortSelling", "pnlConversionFeeRate", "preciseMinCommission", "minCommissionAsset",
              "skipSWAPPeriods"]
    if extended:
        fields = fields + D3B_EXTRA_FIELDS
    base_ids = getattr(b, "base_asset_ids", None) or {}
    for name, sid in ids.items():
        d = details.get(sid)
        row = {"symbol": name, "symbolId": sid, "quoteAsset": assets.get(b.quote_asset_ids.get(name))}
        if extended:
            row["baseAsset"] = assets.get(base_ids.get(name)) if base_ids.get(name) is not None else None
        missing_fields = []
        sym_errors = []
        if d is None:
            missing_fields.append("symbolDetails")
            if not row["quoteAsset"]:
                missing_fields.append("quoteAsset")
            missing_fields.append("expectedMarginAtMinVolume")
            row["status"] = TERMS_STATUS_UNAVAILABLE
            row["missingFields"] = missing_fields
        else:
            for f in fields:
                row[f] = getattr(d, f) if d.HasField(f) or f in ("digits",) else None
            row["schedule"] = [{"startSecond": s.startSecond, "endSecond": s.endSecond} for s in d.schedule]
            row["holidays"] = [{"holidayId": h.holidayId, "name": h.name, "scheduleTimeZone": h.scheduleTimeZone,
                                "holidayDate": h.holidayDate, "isRecurring": h.isRecurring} for h in d.holiday]
            # cTrader volumes are in cents of units
            if row.get("minVolume"):
                row["minVolumeUnits"] = str(Decimal(row["minVolume"]) / 100)
                row["stepVolumeUnits"] = str(Decimal(row["stepVolume"]) / 100) if row.get("stepVolume") else None
                row["maxVolumeUnits"] = str(Decimal(row["maxVolume"]) / 100) if row.get("maxVolume") else None
                row["lotUnits"] = str(Decimal(row["lotSize"]) / 100) if row.get("lotSize") else None
                if strict:
                    row["expectedMarginAtMinVolume"] = b.expected_margin(sid, d.minVolume)
                else:
                    try:
                        row["expectedMarginAtMinVolume"] = b.expected_margin(sid, d.minVolume)
                    except Exception as exc:
                        err = {"step": "expected_margin", "symbol": name, "code": public_code(exc)}
                        capture_errors.append(err)
                        sym_errors.append(err)
                        row["expectedMarginAtMinVolume"] = None
            else:
                row["expectedMarginAtMinVolume"] = None
            if not row.get("quoteAsset"):
                missing_fields.append("quoteAsset")
            for req_f in REQUIRED_CONTRACT_FIELDS:
                if row.get(req_f) is None:
                    missing_fields.append(req_f)
            em = row.get("expectedMarginAtMinVolume")
            if not (isinstance(em, dict) and em.get("buyMargin") is not None and em.get("sellMargin") is not None):
                missing_fields.append("expectedMarginAtMinVolume")
            if not missing_fields and not sym_errors:
                row["status"] = "CAPTURED"
            else:
                row["status"] = TERMS_STATUS_INCOMPLETE
                row["missingFields"] = missing_fields
                if sym_errors:
                    row["captureErrors"] = sym_errors
        specs["symbols"].append(row)

    if extended:
        # D3b only: dynamic leverage tiers. termsStatus is unchanged, but every row carries a closed public
        # dynamicLeverageStatus (OK / FAILED_<code> / NOT_REQUESTED) and failures are counted top-level.
        lev_errors, lev_cache = [], {}
        lev_fn = getattr(b, "dynamic_leverage", None)
        for row in specs["symbols"]:
            lid = row.get("leverageId")
            if lid is None:
                row["dynamicLeverageTiersWire"] = None
                row["dynamicLeverageStatus"] = "NOT_REQUESTED"
                continue
            if lid not in lev_cache:
                lev_cache[lid] = dynamic_leverage_capture(lev_fn, lid)
                if lev_cache[lid][1] != "OK":
                    lev_errors.append({"leverageId": lid, "code": lev_cache[lid][1]})
            row["dynamicLeverageTiersWire"], row["dynamicLeverageStatus"] = lev_cache[lid]
        specs["dynamicLeverageCaptureErrors"] = lev_errors

    captured_syms = [r["symbol"] for r in specs["symbols"] if r["status"] == "CAPTURED"]
    incomplete_syms = [r["symbol"] for r in specs["symbols"] if r["status"] != "CAPTURED"]
    if not incomplete_syms and not account_missing and not capture_errors:
        terms_status = TERMS_STATUS_CAPTURED
    elif not captured_syms and (not details or all(r["status"] == TERMS_STATUS_UNAVAILABLE for r in specs["symbols"])):
        terms_status = TERMS_STATUS_UNAVAILABLE
    else:
        terms_status = TERMS_STATUS_INCOMPLETE

    specs["termsStatus"] = terms_status
    specs["termsComplete"] = (terms_status == TERMS_STATUS_CAPTURED)
    specs["capturedSymbols"] = captured_syms
    specs["incompleteSymbols"] = incomplete_syms
    specs["accountMissingFields"] = account_missing
    specs["captureErrors"] = capture_errors

    if strict and terms_status != TERMS_STATUS_CAPTURED:
        raise CollectionFailure("MXM_WAVE2_CONTRACT_SPECS_INCOMPLETE")
    write_json(out / "contract_specs.json", specs)
    return {
        "symbols": len(specs["symbols"]),
        "termsStatus": terms_status,
        "termsComplete": terms_status == TERMS_STATUS_CAPTURED,
        "capturedSymbols": len(captured_syms),
        "incompleteSymbols": incomplete_syms,
        "captureErrors": len(capture_errors),
    }


_FORBIDDEN_PUBLIC_VALUES: list = []


def write_public_terms(plain: Path, out: Path, forbidden) -> dict:
    """D3b: allowlist-only clear contract terms; leak guard runs BEFORE anything is written (fail closed)."""
    from research.mxm_public_contract_terms import (PUBLIC_TERMS_FILE, PublicTermsLeak, build_public_terms,
                                                    default_forbidden_hashes_path, derive_forbidden_values,
                                                    dynamic_leverage_marker, record_forbidden_values,
                                                    validate_public_terms)
    src = plain / "contract_specs.json"
    if not src.is_file():
        raise CollectionFailure("MXM_PUBLIC_TERMS_SOURCE_MISSING")
    specs = json.loads(src.read_text())
    forbidden = sorted({str(x) for x in forbidden} | set(derive_forbidden_values(specs)))
    doc = build_public_terms(specs)
    try:
        validate_public_terms(doc, forbidden)
    except PublicTermsLeak as exc:
        raise CollectionFailure("MXM_PUBLIC_TERMS_LEAK_GUARD:" + str(exc)) from None
    hashes = default_forbidden_hashes_path()
    if hashes is not None:  # salted hashes for the check-tree step; outside --out, never uploaded
        record_forbidden_values(forbidden, hashes)
    dst = out / PUBLIC_TERMS_FILE
    write_json(dst, doc)
    print(dynamic_leverage_marker(doc), file=sys.stderr, flush=True)  # enum-only, visible in the run log
    return {"file": PUBLIC_TERMS_FILE, "sha256": sha256_file(dst), "schema": doc["schema"],
            "symbols": len(doc["symbols"]), "dynamicLeverageComplete": doc.get("dynamicLeverageComplete"),
            "dynamicLeverageStatusCounts": doc.get("dynamicLeverageStatusCounts")}


def split_collection_chunks(start_ms: int, end_ms: int, max_days: int = 60) -> list[tuple[int, int]]:
    """MAI-22: split a long OOS window into exact contiguous [lo, hi) chunks fitting the 300-min single-run budget."""
    if start_ms >= end_ms or max_days < 1:
        raise ValueError("INVALID_CHUNK_WINDOW")
    return list(day_chunks(start_ms, end_ms, max_days))


def day_chunks(start, end, days=1):
    t = start
    while t < end:
        nxt = min(end, (t // DAY + days) * DAY)
        yield t, nxt
        t = nxt


def collect_bars_from_ticks(b: ReadOnlyBroker, plan, ids, out: Path, budget) -> dict:
    (out / "bars").mkdir(parents=True, exist_ok=True)
    (out / "gaps").mkdir(parents=True, exist_ok=True)
    summary = {}
    failed_symbols = []
    for name, sid in ids.items():
        h1, m5 = {}, {}
        coverage = {"BID": [], "ASK": []}
        for lo, hi in day_chunks(plan["startMs"], plan["endMs"], 1):
            for side, label, idx in ((b.e.BID, "BID", 0), (b.e.ASK, "ASK", 1)):
                rows, leaves = b.tick_window(sid, side, lo, hi - 1, budget)
                coverage[label].extend(leaves)
                add_ticks_to_bars(h1, rows, idx, HOUR)
                add_ticks_to_bars(m5, rows, idx, M5)
        incomplete = {lab: sum(1 for l in coverage[lab] if l[2] not in ACCEPTED_LEAVES) for lab in coverage}
        if any(incomplete.values()):
            # M3 + per-symbol isolation: never emit partial bars for a failed symbol,
            # while preserving already-verified completed symbols in multi-symbol runs.
            failed_symbols.append(name)
            summary[name] = {"status": "FAILED_INCOMPLETE_LEAVES", "incompleteLeaves": incomplete}
            print("WAVE2_D1_SYMBOL_FAILED_INCOMPLETE_LEAVES", name, json.dumps(incomplete), flush=True)
            continue
        s1 = write_bars(out / "bars" / (name + "-H1.csv"), h1, HOUR)
        s5 = write_bars(out / "bars" / (name + "-M5.csv"), m5, M5)
        g = derive_gaps(out / "bars" / (name + "-H1.csv"), out / "gaps" / (name + "-D4.json"))
        write_json(out / "bars" / (name + "-coverage.json"), coverage)
        summary[name] = {"status": "COMPLETE", "H1": s1, "M5": s5, "D4": g, "incompleteLeaves": incomplete}
        print("WAVE2_D1_SYMBOL_DONE", name, json.dumps(s1), flush=True)
    if failed_symbols and len(failed_symbols) == len(ids):
        raise CollectionFailure("MXM_WAVE2_COLLECTION_INCOMPLETE_LEAVES")
    return summary


def collect_full_session_ticks(b: ReadOnlyBroker, plan, ids, out: Path, budget) -> dict:
    (out / "ticks").mkdir(parents=True, exist_ok=True)
    summary = {}
    failed_symbols = []
    for name, sid in ids.items():
        digest = hashlib.sha256(name.encode()).hexdigest()
        sym_summary = {}
        sym_files = []
        sym_incomplete = {}
        for side, label in ((b.e.BID, "bid"), (b.e.ASK, "ask")):
            base = out / "ticks" / (digest + "-" + label + "-full-session")
            t_path = base.with_suffix(".ticks")
            c_path = base.with_suffix(".coverage")
            sym_files.extend([t_path, c_path])
            count = 0
            leaves_all = []
            with open(t_path, "wb") as ft:
                for lo, hi in day_chunks(plan["startMs"], plan["endMs"], 1):
                    rows, leaves = b.tick_window(sid, side, lo, hi - 1, budget)
                    leaves_all.extend(leaves)
                    for at, price in rows:
                        ft.write(QQ.pack(int(at), int(price)))
                    count += len(rows)
            with open(c_path, "w") as fc:
                json.dump(leaves_all, fc)
            bad_cnt = sum(1 for l in leaves_all if l[2] not in ACCEPTED_LEAVES)
            if bad_cnt:
                sym_incomplete[label] = bad_cnt
            sym_summary[label] = {"ticks": count,
                                  "incompleteLeaves": sum(1 for l in leaves_all if l[2] != "VERIFIED_COMPLETE_PAGE"),
                                  "providerNoQuotesLeaves": sum(1 for l in leaves_all if l[2] == "PROVIDER_NO_QUOTES")}
        if sym_incomplete:
            for p in sym_files:
                if p.exists():
                    p.unlink()
            failed_symbols.append(name)
            summary[name] = {"status": "FAILED_INCOMPLETE_LEAVES", "incompleteLeaves": sym_incomplete}
            print("WAVE2_D2_SYMBOL_FAILED_INCOMPLETE_LEAVES", name, json.dumps(sym_incomplete), flush=True)
            continue
        sym_summary["status"] = "COMPLETE"
        summary[name] = sym_summary
        print("WAVE2_D2_SYMBOL_DONE", name, json.dumps(summary[name]), flush=True)
    if failed_symbols and len(failed_symbols) == len(ids):
        raise CollectionFailure("MXM_WAVE2_COLLECTION_INCOMPLETE_LEAVES")
    return summary


def seal_outputs(plain: Path, out: Path, recipient: Path, keep_plain: bool) -> dict:
    plain = plain.resolve()
    out_r = out.resolve()
    if plain == out_r or out_r in plain.parents:
        raise CollectionFailure("MXM_WAVE2_PLAINTEXT_INSIDE_OUT_REFUSED")
    from research.custody import seal_new  # type: ignore
    from research.custody_new import checked_public  # type: ignore
    run = os.environ.get("GITHUB_RUN_ID", "")
    public = checked_public(recipient, run)
    sealed_dir = out / "sealed"
    sealed_dir.mkdir(parents=True, exist_ok=True)
    files = {}
    for p in sorted(plain.rglob("*")):
        if p.is_file():
            rel = p.relative_to(plain).as_posix()
            blob = seal_new(p.read_bytes(), public, run)
            dst = sealed_dir / (rel.replace("/", "__") + ".sealed")
            dst.write_bytes(blob)
            files[rel] = {"plainSha256": sha256_file(p), "plainBytes": p.stat().st_size,
                          "sealed": "sealed/" + dst.name, "sealedSha256": sha256_file(dst)}
    if not keep_plain:
        shutil.rmtree(plain)
    return files


def wipe(path: Path) -> None:
    if path.exists():
        shutil.rmtree(path, ignore_errors=True)


def public_code(exc: BaseException) -> str:
    if isinstance(exc, CollectionFailure):
        return str(exc)
    if isinstance(exc, SystemExit) and isinstance(exc.code, str) and exc.code.startswith("MXM_WAVE2_"):
        return exc.code
    try:
        from research.guard import CaptureContractError, redact_text  # type: ignore
        if isinstance(exc, CaptureContractError):
            code = str(exc)
            if code and code.isascii() and code.isupper() and code.replace("_", "").isalnum():
                return "MXM_WAVE2_COLLECTION_FAILED_CaptureContractError:" + code
        detail = redact_text(str(exc))
    except Exception:
        detail = "DETAIL_WITHHELD"
    return "MXM_WAVE2_COLLECTION_FAILED_" + type(exc).__name__ + ":" + detail


def run_collection(args, plan, out: Path, plain: Path) -> dict:
    budget = [args.max_tick_pages]
    status = {"schema": "mxm.wave2.readonly-collection.v2", "plan": plan, "readOnly": True, "orders": 0,
              "windowUtc": [iso(plan["startMs"]), iso(plan["endMs"])], "startedUtc": iso(int(time.time() * 1000)),
              "complete": False}
    broker = ReadOnlyBroker()
    try:
        broker.connect()
        roster = broker.roster()
        missing = [s for s in plan["symbols"] if s not in roster]
        status["symbolsNotInBrokerRoster"] = missing
        if missing:
            raise CollectionFailure("MXM_WAVE2_SYMBOLS_NOT_IN_BROKER_ROSTER:" + ",".join(missing))
        ids = {s: roster[s] for s in plan["symbols"]}
        status["symbolIds"] = ids
        if plan.get("skipContractSpecs") is True and plan["mode"] not in STRICT_TERMS_MODES:
            status["contractSpecs"] = {"skipped": True, "reason": "CAPTURED_ONCE_PER_SESSION"}
        else:
            status["contractSpecs"] = collect_contract_specs(
                broker, plan, ids, plain, strict=(plan["mode"] in STRICT_TERMS_MODES)
            )
        if plan["mode"] == "public_contract_terms":
            # INF-1: identifiers never enter the (sealed) status; kept process-local for the public leak guard only
            _FORBIDDEN_PUBLIC_VALUES[:] = list(getattr(broker, "forbidden_public_values", lambda: [])())
        if plan["mode"] == "h1_m5_bid_ask":
            status["result"] = collect_bars_from_ticks(broker, plan, ids, plain, budget)
        elif plan["mode"] == "full_session_ticks":
            status["result"] = collect_full_session_ticks(broker, plan, ids, plain, budget)
        failed_syms = [
            s for s, info in (status.get("result") or {}).items()
            if isinstance(info, dict) and info.get("status") == "FAILED_INCOMPLETE_LEAVES"
        ]
        if failed_syms:
            status["failedSymbols"] = failed_syms
            status["completedSymbols"] = [s for s in ids if s not in failed_syms]
            status["partialSymbolFailure"] = True
        if budget[0] <= 0 and not failed_syms:
            raise CollectionFailure("MXM_WAVE2_TICK_PAGE_BUDGET_EXHAUSTED")
    finally:
        broker.close()
    status["brokerRequests"] = broker.requests
    status["tickPageBudgetRemaining"] = budget[0]
    status["finishedUtc"] = iso(int(time.time() * 1000))
    status["complete"] = not bool(status.get("failedSymbols"))
    write_json(plain / "collection-status.json", status)
    return status


def make_plain_dir(out: Path) -> Path:
    """N3: private 0700 temporary plaintext directory strictly outside --out."""
    base = os.environ.get("RUNNER_TEMP") or None
    if base is not None and not Path(base).is_dir():
        base = None
    d = Path(tempfile.mkdtemp(prefix="mxm-wave2-plain-", dir=base)).resolve()
    os.chmod(d, 0o700)
    out_r = out.resolve()
    if d == out_r or out_r in d.parents:
        shutil.rmtree(d, ignore_errors=True)
        raise SystemExit("MXM_WAVE2_PLAINTEXT_TEMP_INSIDE_OUT_REFUSED")
    return d


_ACTIVE_PLAIN: list = []


def _signal_cleanup(signum, _frame):
    """N3: cancellation / timeout signals wipe the external plaintext temp dir."""
    for d in list(_ACTIVE_PLAIN):
        shutil.rmtree(d, ignore_errors=True)
    os._exit(128 + int(signum))


def install_signal_handlers() -> None:
    for name in ("SIGTERM", "SIGINT", "SIGHUP"):
        if hasattr(signal, name):
            signal.signal(getattr(signal, name), _signal_cleanup)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--recipient", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--keep-plain", action="store_true", help="keep plaintext lane files (local only; refused in CI)")
    ap.add_argument("--no-seal", action="store_true", help="local dry run only; refused when GITHUB_ACTIONS=true")
    ap.add_argument("--max-tick-pages", type=int, default=MAX_TICK_PAGES_DEFAULT)
    ap.add_argument("--mode")
    ap.add_argument("--symbols")
    ap.add_argument("--start-utc")
    ap.add_argument("--end-utc")
    ap.add_argument("--validate-plan-only", action="store_true")
    args = ap.parse_args(argv)
    plan = load_plan(args)
    if args.validate_plan_only:
        print(json.dumps({"planValid": True, "plan": plan}, indent=1))
        return 0
    if os.environ.get("GITHUB_ACTIONS") == "true" and (args.no_seal or args.keep_plain):
        raise SystemExit("MXM_WAVE2_PLAINTEXT_OPTIONS_REFUSED_IN_CI")
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=False)
    if (out / "plain").exists():  # legacy location must never be part of an upload
        shutil.rmtree(out / "plain", ignore_errors=True)
    plain = make_plain_dir(out)
    _ACTIVE_PLAIN.append(plain)
    install_signal_handlers()
    keep = args.keep_plain or args.no_seal
    _FORBIDDEN_PUBLIC_VALUES.clear()
    try:
        status = run_collection(args, plan, out, plain)
        status.pop("forbiddenPublicValues", None)
        forbidden = list(_FORBIDDEN_PUBLIC_VALUES)
        if plan["mode"] == "public_contract_terms":
            status["publicTerms"] = write_public_terms(plain, out, forbidden)
        if args.no_seal:
            manifest = {p.relative_to(plain).as_posix(): sha256_file(p) for p in sorted(plain.rglob("*")) if p.is_file()}
            write_json(out / "manifest.json", {"sealed": False, "files": manifest})
        else:
            files = seal_outputs(plain, out, Path(args.recipient), args.keep_plain)
            write_json(out / "manifest.json", {"sealed": True, "runId": os.environ.get("GITHUB_RUN_ID"), "files": files,
                                               "status": status})
    except BaseException as exc:  # B6: wipe plaintext on ANY failure, then fail non-zero
        wipe(plain)
        wipe(out / "sealed")  # partial sealed sets are never published as if complete
        wipe(out / "public")  # D3b: never publish clear terms from a failed run
        code = public_code(exc)
        write_json(out / "collection-failed.json", {"status": "FAILED_CLOSED", "code": code, "plaintextWiped": True,
                                                    "readOnly": True, "orders": 0})
        print("WAVE2_READONLY_COLLECTION_FAILED_CLOSED " + code, file=sys.stderr, flush=True)
        if isinstance(exc, KeyboardInterrupt):
            raise
        return 1
    finally:
        if not keep:
            wipe(plain)
        if plain in _ACTIVE_PLAIN:
            _ACTIVE_PLAIN.remove(plain)
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(out.rglob("*")):
            if p.is_file() and p.name != "SHA256SUMS" and "plain" not in p.relative_to(out).parts:
                f.write("%s  %s\n" % (sha256_file(p), p.relative_to(out).as_posix()))
    print("WAVE2_READONLY_COLLECTION_DONE", plan["mode"], len(plan["symbols"]), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
