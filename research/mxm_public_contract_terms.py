#!/usr/bin/env python3
"""MXM D3b - PUBLIC broker contract terms + aggregated Dev market summary (allowlist-only clear output).

Lanes of .github/workflows/mxm-broker-readonly-collection.yml served by this module:
  * D3b_public_contract_terms (collector, read-only Open API, already in research.guard.ALLOWED): everything the
    collector captures stays in the sealed envelope; this module only derives ONE clear file,
    public/public_contract_terms.json, built field-by-field from an explicit allowlist. NOTE: in this lane the clear
    file is uploaded inside the artifact mxm-broker-readonly-collection (next to the sealed envelopes), not in
    mxm-public-contract-terms. The repository is public: every artifact is readable by any signed-in GitHub user.
  * D3b_decrypt_existing / D3b_market_summary / D3b_market_summary_dev_bars (custody job): existing sealed
    artifacts are accepted ONLY if they are PINNED below (artifact id -> name, producing run, head branch/sha,
    workflow, zip sha256 digest) AND the GitHub API provenance of the artifact and its run matches the pin
    (verify-provenance, run in the job before anything is decrypted). An envelope that merely decrypts with our key
    proves nothing (the recipient public key is in this public repo); the pinned digest + API provenance are the gate.
  * Raw Dev bars are NEVER published in clear: D3b_market_summary_dev_bars re-seals the linted Dev H1 bars to the
    custody recipient (sealed/dev_bars__SYM-H1.csv.sealed); only the aggregated market summary is clear and it states
    rawBarsPublished=false, devBarsSealed=true/false.

Leak guard (fail closed; used by the producers before writing and as the standalone check-tree CLI before upload):
  1. structural: every key at every path must belong to the allowlisted schema (unknown key -> fail);
  2. type: every leaf has the declared scalar type; numbers must be finite; margins must be finite decimals;
  3. values: strings match a conservative character class/length and must not look like a token/secret
     (JWT-like, opaque alnum/base64 runs, long hex, any >= 28 char unbroken run, secret-ish words);
  4. identity: no value may equal/contain a forbidden value (ctidTraderAccountId, trader login, account ids ...)
     supplied by the producer or derived from identity-like keys of the decrypted source; the values are handed to
     check-tree only as salted SHA-256 hashes in $RUNNER_TEMP (never uploaded, never logged);
  5. tree: check-tree applies a whole-tree path allowlist (profile public-upload: exactly the files that may be
     uploaded; profile collection: sealed custody layout + allowlisted clear terms) and fails closed on ANY exception.
Excluded by construction: ctidTraderAccountId, traderLogin, balance, brokerName, depositAssetId, tokens, client
id/secret, registration timestamps, any account identifier or account-level leverage, raw bars.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import io
import math
import json
import os
import re
import sys
import zipfile
from decimal import Decimal
from pathlib import Path

PUBLIC_TERMS_SCHEMA = "mxm.broker.public-contract-terms.v1"
PUBLIC_TERMS_FILE = "public/public_contract_terms.json"

INT, NUM, STR, BOOL = "int", "num", "str", "bool"

# ProtoOASymbol wire field names (cTrader Open API, OpenApiModelMessages.proto) - per symbol.
SYMBOL_FIELDS = {
    "digits": INT, "pipPosition": INT, "lotSize": INT,
    "minVolume": INT, "maxVolume": INT, "stepVolume": INT, "maxExposure": INT,
    # m-10 (DIRECTOR): commission, swap and rollover-commission fields are SEALED (see D3B_SEALED_TERMS_FIELDS).
    "slDistance": INT, "tpDistance": INT, "gslDistance": INT, "gslCharge": INT, "distanceSetIn": INT,
    "guaranteedStopLoss": BOOL, "tradingMode": INT, "enableShortSelling": BOOL, "measurementUnits": STR,
    "scheduleTimeZone": STR, "leverageId": INT,
}
# Derived / joined per-symbol fields (not raw ProtoOASymbol scalars).
EXTRA_SYMBOL_FIELDS = {
    "symbolName": STR, "symbolId": INT, "baseAsset": STR, "quoteAsset": STR, "status": STR,
    "minVolumeUnits": STR, "stepVolumeUnits": STR, "maxVolumeUnits": STR, "lotUnits": STR,
}  # m-10: dynamicLeverageStatus (per-symbol leverage profile) is SEALED; counts only at document level

# dynamicLeverageStatus: closed enum. OK = tiers captured and non-empty; FAILED_<code> = capture attempted and
# failed (code from the closed sets below, never raw error text); NOT_REQUESTED = no leverageId or capture off.
DYN_LEV_OK = "OK"
DYN_LEV_NOT_REQUESTED = "NOT_REQUESTED"
DYN_LEV_LOCAL_CODES = ("EMPTY", "TIMEOUT", "PARSE", "BINDING", "UNSUPPORTED", "UNEXPECTED_RESPONSE", "GUARD",
                       "BROKER_ERROR", "UNKNOWN")
DYN_LEV_BROKER_CODES = (  # ProtoErrorCode + infrastructure/auth ProtoOAErrorCode names; others -> BROKER_ERROR
    "UNKNOWN_ERROR", "UNSUPPORTED_MESSAGE", "INVALID_REQUEST", "TIMEOUT_ERROR", "ENTITY_NOT_FOUND",
    "CANT_ROUTE_REQUEST", "FRAME_TOO_LONG", "MARKET_CLOSED", "CONCURRENT_MODIFICATION", "BLOCKED_PAYLOAD_TYPE",
    "OA_AUTH_TOKEN_EXPIRED", "ACCOUNT_NOT_AUTHORIZED", "CH_CLIENT_AUTH_FAILURE", "CH_CLIENT_NOT_AUTHENTICATED",
    "CH_ACCESS_TOKEN_INVALID", "CH_SERVER_NOT_REACHABLE", "CH_CTID_TRADER_ACCOUNT_NOT_FOUND",
    "CH_OA_CLIENT_NOT_FOUND", "REQUEST_FREQUENCY_EXCEEDED", "SERVER_IS_UNDER_MAINTENANCE", "CHANNEL_IS_BLOCKED",
    "CONNECTIONS_LIMIT_EXCEEDED")
DYN_LEV_FAIL_CODES = frozenset(DYN_LEV_LOCAL_CODES + DYN_LEV_BROKER_CODES)
DYN_LEV_STATUSES = frozenset({DYN_LEV_OK, DYN_LEV_NOT_REQUESTED} | {"FAILED_" + c for c in DYN_LEV_FAIL_CODES})


def dynamic_leverage_failed(code) -> str:
    """Map any code to a closed FAILED_<code> status; anything outside the closed set becomes FAILED_UNKNOWN."""
    return "FAILED_" + (code if isinstance(code, str) and code in DYN_LEV_FAIL_CODES else "UNKNOWN")


def dynamic_leverage_tiers_valid(tiers, wire: bool = False) -> bool:
    """m-1: a non-empty list of tiers, each with int volume > 0 and int leverage > 0, volumes strictly increasing."""
    vk, lk = ("volumeWire", "leverageWire") if wire else ("volume", "leverage")
    if not isinstance(tiers, list) or not tiers:
        return False
    prev = 0
    for t in tiers:
        if not isinstance(t, dict):
            return False
        v, lev = t.get(vk), t.get(lk)
        if type(v) is not int or type(lev) is not int or v <= prev or lev <= 0:
            return False
        prev = v
    return True


def dynamic_leverage_broker_code(error_code) -> str:
    """ProtoOAErrorRes.errorCode -> closed code (the server string itself is never echoed unless allowlisted)."""
    return error_code if isinstance(error_code, str) and error_code in DYN_LEV_BROKER_CODES else "BROKER_ERROR"

SCHEDULE_FIELDS = {"startSecond": INT, "endSecond": INT}                     # ProtoOAInterval
HOLIDAY_FIELDS = {"holidayId": INT, "name": STR, "scheduleTimeZone": STR,    # ProtoOAHoliday
                  "holidayDate": INT, "isRecurring": BOOL, "startSecond": INT, "endSecond": INT}
TIER_FIELDS = {"volume": INT, "leverage": INT}                               # ProtoOADynamicLeverageTier
MARGIN_FIELDS = {"buyMargin": STR, "sellMargin": STR}                        # ProtoOAExpectedMargin (money-scaled)
LIST_FIELDS = {"schedule": SCHEDULE_FIELDS, "holidays": HOLIDAY_FIELDS}  # m-10: dynamicLeverageTiers SEALED
OBJ_FIELDS = {"expectedMarginAtMinVolume": MARGIN_FIELDS}
TOP_FIELDS = {"schema": STR, "observedAtUtc": STR, "observedAtMs": INT, "termsStatus": STR,
              "marginAsset": STR, "volumeUnits": STR, "dynamicLeverageTierSemantics": STR,
              "readOnly": BOOL, "orders": INT, "symbols": "symbols", "origin": STR,
              "sourceArtifactId": INT, "sourceRunId": INT,
              "dynamicLeverageStatusCounts": "statusCounts", "dynamicLeverageComplete": BOOL}

ALLOWLIST = {"top": sorted(TOP_FIELDS), "symbol": sorted(set(SYMBOL_FIELDS) | set(EXTRA_SYMBOL_FIELDS)
                                                          | set(LIST_FIELDS) | set(OBJ_FIELDS)),
             "schedule[]": sorted(SCHEDULE_FIELDS), "holidays[]": sorted(HOLIDAY_FIELDS),
             "dynamicLeverageTiers[]": sorted(TIER_FIELDS), "expectedMarginAtMinVolume": sorted(MARGIN_FIELDS)}

_SAFE_STR = re.compile(r"^[A-Za-z0-9 ._:_/()+&',\-]{0,96}$")
_DESCRIPTIVE_KEYS = {"volumeUnits", "dynamicLeverageTierSemantics"}
_SAFE_DESC = re.compile(r"^[A-Za-z0-9 ._:;/()=,+\-]{0,400}$")
_TOKENISH = (re.compile(r"[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}"),  # JWT-like
             re.compile(r"(?=[A-Za-z0-9+/=_\-]*[0-9])(?=[A-Za-z0-9+/=_\-]*[A-Za-z])[A-Za-z0-9+/=_\-]{24,}"),  # opaque run
             re.compile(r"\b[0-9a-fA-F]{20,}\b"))                                        # long hex
_TOKEN_WORDS = re.compile(r"(?i)(token|secret|password|bearer|ctid|login|account)")
_LONG_RUN = re.compile(r"[A-Za-z0-9+=_\-]{28,}")  # MIN-6: any long unbroken run (letters-only secrets too)
_ASCII_INT = re.compile(r"[0-9]{1,19}")
_ENUM_STR = {"origin": {"DECRYPTED_EXISTING_SEALED_CONTRACT_SPECS"},
             "coverage": {"NO_BARS_BEFORE_REF_IN_INPUT_ARTIFACTS", "WINDOW_COVERED", "WINDOW_PARTIAL"},
             "dynamicLeverageStatus": DYN_LEV_STATUSES}
VOLUME_UNITS = "cTrader wire volumes are cents of units; fields ending in Units are converted units"
TIER_SEMANTICS = ("ProtoOADynamicLeverageTier wire values as sent by the server (volume = tier upper bound, "
                  "leverage = applied leverage); not converted")


class PublicTermsLeak(Exception):
    """Raised with a public, non-sensitive code; the offending value is never included."""


def _fail(code: str):
    raise PublicTermsLeak(code)


def require_nonvacuous(count, code: str) -> int:
    """Common non-vacuity rule (m-2 of #1306, M-1 of #1308): a completeness/validity claim over zero items is never
    true. Used by the D3b check_tree and by the D0/D3c validators (research.mxm_universe_collect)."""
    if type(count) is not int or count <= 0:
        _fail(code)
    return count


# I-9 (AUDITOR internal-audit-pr1308-a0044e29): sealed account keys are matched after normalization, not by exact,
# case-sensitive name. Exact entries = the account keys sealed by #1308; substring patterns catch variants such as
# "Balance", "accountBalanceX", "account_id" or "Max-Leverage".
SEALED_ACCOUNT_KEYS = frozenset({
    "account", "accountClassEvidence", "accountClassEvidenceBasis", "accountClassEvidenceStatus", "accountClassRule",
    "accountLeveragePublished", "accountStatus", "accountType", "accountId", "accountID", "ctidTraderAccountId",
    "isLive", "isLimitedRisk", "leverageInCents", "maxLeverage", "balance", "moneyDigits", "swapFree",
    "depositAssetId", "traderLogin", "brokerName", "managerBonus", "ibBonus", "nonWithdrawableBonus"})
SEALED_KEY_SUBSTRINGS = ("balance", "accountid", "traderlogin", "leverageincents", "maxleverage", "swapfree",
                         "accountclass", "islive", "limitedrisk", "depositasset", "moneydigits", "bonus",
                         "brokername", "accountstatus", "accounttype")


def normalize_key(k) -> str:
    """casefold, then drop '_', '-' and spaces."""
    return str(k).casefold().replace("_", "").replace("-", "").replace(" ", "")


_SEALED_ACCOUNT_NORM = frozenset(normalize_key(k) for k in SEALED_ACCOUNT_KEYS)


def is_sealed_key(k, extra_exact=()) -> bool:
    n = normalize_key(k)
    return (n in _SEALED_ACCOUNT_NORM or n in {normalize_key(e) for e in extra_exact}
            or any(pat in n for pat in SEALED_KEY_SUBSTRINGS))


def refuse_sealed_keys(v, extra_exact=()) -> None:
    """Recursive through dicts and lists; raises ACCOUNT_FIELD_IN_PUBLIC on any sealed key."""
    if isinstance(v, dict):
        for k, x in v.items():
            if is_sealed_key(k, extra_exact):
                _fail("ACCOUNT_FIELD_IN_PUBLIC")
            refuse_sealed_keys(x, extra_exact)
    elif isinstance(v, list):
        for x in v:
            refuse_sealed_keys(x, extra_exact)


def require_unique_symbols(rows, code: str = "DUPLICATE_SYMBOL") -> None:
    """m-6 (#1308): a duplicate symbol (same symbolName or same symbolId in one document) is always a FAIL."""
    names = [r.get("symbolName") for r in rows if isinstance(r, dict) and r.get("symbolName") is not None]
    ids = [r.get("symbolId") for r in rows if isinstance(r, dict) and r.get("symbolId") is not None]
    if len(set(names)) != len(names) or len(set(ids)) != len(ids):
        _fail(code)


def _check_scalar(kind, v, key, forbidden_ints, forbidden_strs):
    if v is None:
        return
    if kind == BOOL:
        if type(v) is not bool:
            _fail("TYPE:" + key)
    elif kind == INT:
        if type(v) is not int:
            _fail("TYPE:" + key)
        if v in forbidden_ints:
            _fail("FORBIDDEN_IDENTITY_VALUE:" + key)
    elif kind == NUM:
        if type(v) not in (int, float):
            _fail("TYPE:" + key)
        if type(v) is float and not math.isfinite(v):
            _fail("NON_FINITE:" + key)
    elif kind == STR:
        if not isinstance(v, str):
            _fail("TYPE:" + key)
        if key in _ENUM_STR:  # fixed producer constants: exact match instead of free-text heuristics
            if v not in _ENUM_STR[key]:
                _fail("ENUM_VALUE:" + key)
            return
        pat = _SAFE_DESC if key in _DESCRIPTIVE_KEYS else _SAFE_STR
        if not pat.fullmatch(v):
            _fail("UNSAFE_STRING:" + key)
        if key not in _DESCRIPTIVE_KEYS:
            if any(p.search(v) for p in _TOKENISH) or _TOKEN_WORDS.search(v) or _LONG_RUN.search(v):
                _fail("TOKEN_LIKE_STRING:" + key)
        for f in forbidden_strs:
            if f and ((f in v) if len(f) >= 4 else (f == v)):
                _fail("FORBIDDEN_IDENTITY_VALUE:" + key)
    else:
        _fail("SCHEMA:" + key)


def _check_decimal(v, key):
    try:
        d = Decimal(v)
    except Exception:
        _fail("NOT_DECIMAL:" + key)
    if not d.is_finite():
        _fail("NON_FINITE:" + key)


# m-10 (DIRECTOR): commission (all), swap (all fields, incl. rollover commission), the per-symbol leverage profile
# (dynamicLeverageStatus) and the dynamic leverage tiers are SEALED; m-14: the raw leverageId is SEALED too,
# the public leverageId is a per-run ordinal 1..k ordered by the minimum symbolId of each
# leverage group (DIRECTOR decision MC-97), as in D3c.
D3B_SEALED_TERMS_FIELDS = frozenset({
    "commission", "commissionType", "preciseTradingCommissionRate", "minCommission", "minCommissionType",
    "preciseMinCommission", "minCommissionAsset", "pnlConversionFeeRate",
    "swapLong", "swapShort", "swapCalculationType", "swapRollover3Days", "swapPeriod", "swapTime",
    "skipSWAPPeriods", "chargeSwapAtWeekends", "rolloverCommission", "rolloverCommission3Days", "skipRolloverDays",
    "dynamicLeverageStatus", "dynamicLeverageTiers", "leverageTiers", "tierCount", "firstTierLeverageWire"})


def validate_public_terms(doc, forbidden_values=()) -> None:
    """Fail closed (PublicTermsLeak) unless doc strictly matches the allowlisted schema and leak rules."""
    forbidden_ints = {int(x) for x in forbidden_values if _ASCII_INT.fullmatch(str(x))}
    forbidden_strs = {str(x) for x in forbidden_values if str(x)}
    if not isinstance(doc, dict):
        _fail("NOT_OBJECT")
    refuse_sealed_keys(doc, D3B_SEALED_TERMS_FIELDS)  # I-9 + m-10 (DIRECTOR): sealed terms never clear
    for k, v in doc.items():
        if k not in TOP_FIELDS:
            _fail("KEY_NOT_ALLOWLISTED:top")
        if k == "symbols":
            if not isinstance(v, list):
                _fail("TYPE:symbols")
            for row in v:
                if not isinstance(row, dict):
                    _fail("TYPE:symbol")
                for sk, sv in row.items():
                    if sk in SYMBOL_FIELDS:
                        _check_scalar(SYMBOL_FIELDS[sk], sv, sk, forbidden_ints, forbidden_strs)
                    elif sk in EXTRA_SYMBOL_FIELDS:
                        _check_scalar(EXTRA_SYMBOL_FIELDS[sk], sv, sk, forbidden_ints, forbidden_strs)
                    elif sk in LIST_FIELDS:
                        if sv is None:
                            continue
                        if not isinstance(sv, list):
                            _fail("TYPE:" + sk)
                        for item in sv:
                            if not isinstance(item, dict):
                                _fail("TYPE:" + sk)
                            for ik, iv in item.items():
                                if ik not in LIST_FIELDS[sk]:
                                    _fail("KEY_NOT_ALLOWLISTED:" + sk)
                                _check_scalar(LIST_FIELDS[sk][ik], iv, ik, forbidden_ints, forbidden_strs)
                    elif sk in OBJ_FIELDS:
                        if sv is None:
                            continue
                        if not isinstance(sv, dict):
                            _fail("TYPE:" + sk)
                        for ik, iv in sv.items():
                            if ik not in OBJ_FIELDS[sk]:
                                _fail("KEY_NOT_ALLOWLISTED:" + sk)
                            _check_scalar(OBJ_FIELDS[sk][ik], iv, ik, forbidden_ints, forbidden_strs)
                            if iv is not None:
                                _check_decimal(iv, ik)  # margins must be plain finite decimal strings
                    else:
                        _fail("KEY_NOT_ALLOWLISTED:symbol")
        elif k == "dynamicLeverageStatusCounts":
            if not isinstance(v, dict):
                _fail("TYPE:" + k)
            for ck, cv in v.items():
                if ck not in DYN_LEV_STATUSES:
                    _fail("ENUM_VALUE:" + k)
                if type(cv) is not int or cv < 1:
                    _fail("TYPE:" + k)
                if cv in forbidden_ints:  # I-6
                    _fail("FORBIDDEN_IDENTITY_VALUE:" + k)
        else:
            _check_scalar(TOP_FIELDS[k], v, k, forbidden_ints, forbidden_strs)
    require_unique_symbols(doc.get("symbols") or [])  # m-6 #1308
    _check_leverage_ordinals(doc)  # m-14
    _check_dynamic_leverage_consistency(doc)


def _check_leverage_ordinals(doc) -> None:
    """m-14: public leverageId values must be per-run ordinals: distinct non-null values exactly {1..k}."""
    vals = [row.get("leverageId") for row in (doc.get("symbols") or []) if isinstance(row, dict)]
    if any(v is not None and type(v) is not int for v in vals):
        _fail("TYPE:leverageId")
    distinct = {v for v in vals if v is not None}
    if distinct != set(range(1, len(distinct) + 1)):
        _fail("LEVERAGE_ID_NOT_PER_RUN_ORDINAL")


def _check_dynamic_leverage_consistency(doc) -> None:
    """OK <=> non-empty tiers; counts and the completeness flag must match the rows (a FAILED_* row is never hidden)."""
    rows = doc.get("symbols") or []
    if not rows:  # m-2: no rows -> no completeness claim at all
        if "dynamicLeverageStatusCounts" in doc or "dynamicLeverageComplete" in doc:
            _fail("DYNAMIC_LEVERAGE_CLAIM_WITHOUT_SYMBOLS")
        return
    # m-10 (DIRECTOR): the per-symbol status and the tiers are SEALED (the OK <=> tiers rule is applied by
    # build_public_terms on the sealed specs). Public carries counts only: they must cover every row and the
    # completeness flag must agree with them (complete <=> no FAILED_* status counted).
    counts = doc.get("dynamicLeverageStatusCounts")
    if not isinstance(counts, dict) or any(type(v) is not int or v < 1 for v in counts.values()) \
            or sum(counts.values()) != len(rows):
        _fail("DYNAMIC_LEVERAGE_COUNTS_MISMATCH")
    # NOT_REQUESTED on a symbol WITH leverageId is incomplete too, but that distinction is per-symbol (sealed):
    # public consistency is one-directional: a FAILED_* count forces complete == False.
    if any(str(k).startswith("FAILED_") for k in counts) and doc.get("dynamicLeverageComplete") is not False:
        _fail("DYNAMIC_LEVERAGE_COMPLETE_FLAG_MISMATCH")
    # every counted status OK => complete must be True
    if set(counts) == {DYN_LEV_OK} and doc.get("dynamicLeverageComplete") is not True:
        _fail("DYNAMIC_LEVERAGE_COMPLETE_FLAG_MISMATCH")


def leverage_ordinal_map(symbols) -> dict:
    """m-14 (AUDITOR #1317 delta, DIRECTOR decision m-12): the raw broker leverageId is an account-group fingerprint
    (retail/pro profiles differ at Pepperstone EU) and must stay SEALED (contract_specs.json). Public D3b rows carry
    a PER-RUN ordinal 1..k. DIRECTOR decision (MC-97): groups are ordered by the MINIMUM symbolId of each leverage
    group, NOT by the raw leverageId, so the ordinal order cannot be mapped back to the raw-ID order. The raw ID
    stays sealed. Deterministic for a given capture; not comparable across runs."""
    mins = {}
    for r in symbols:
        if not (isinstance(r, dict) and type(r.get("leverageId")) is int):
            continue
        sid = r.get("symbolId")
        key = sid if type(sid) is int else float("inf")
        lid = r["leverageId"]
        mins[lid] = min(mins.get(lid, key), key)
    order = sorted(mins, key=lambda lid: mins[lid])
    return {lid: i for i, lid in enumerate(order, 1)}


def build_public_terms(specs: dict) -> dict:
    """Build the clear document field-by-field from the allowlist (never copies unknown keys)."""
    acct = specs.get("account") or {}
    failed_lids = {e.get("leverageId") for e in specs.get("dynamicLeverageCaptureErrors") or [] if isinstance(e, dict)}
    rows = []
    for r in specs.get("symbols", []):
        row = {"symbolName": r.get("symbol"), "symbolId": r.get("symbolId")}
        for k in sorted(set(SYMBOL_FIELDS) | set(EXTRA_SYMBOL_FIELDS)):
            if k in ("symbolName", "symbolId"):
                continue
            if k in r:
                row[k] = r[k]
        for k, sub in LIST_FIELDS.items():
            src = r.get("dynamicLeverageTiersWire") if k == "dynamicLeverageTiers" else r.get(k)
            if src is None:
                continue
            if k == "dynamicLeverageTiers":
                src = [{"volume": t.get("volumeWire"), "leverage": t.get("leverageWire")} for t in src]
            row[k] = [{ik: it.get(ik) for ik in sub if ik in it} for it in src]
        m = r.get("expectedMarginAtMinVolume")
        if isinstance(m, dict):
            row["expectedMarginAtMinVolume"] = {ik: m.get(ik) for ik in MARGIN_FIELDS}
        st = r.get("dynamicLeverageStatus")
        if st is None:  # legacy specs without a status
            if row.get("dynamicLeverageTiers"):
                st = DYN_LEV_OK
            elif r.get("leverageId") is not None and r.get("leverageId") in failed_lids:
                st = dynamic_leverage_failed(None)  # m-4: capture attempted and failed -> never NOT_REQUESTED
            else:
                st = DYN_LEV_NOT_REQUESTED
        elif st not in DYN_LEV_STATUSES:
            st = dynamic_leverage_failed(None)
        src_tiers = r.get("dynamicLeverageTiersWire")
        if src_tiers is None:
            src_tiers = r.get("dynamicLeverageTiers")
        if isinstance(src_tiers, list):
            src_tiers = [{"volume": t.get("volumeWire", t.get("volume")), "leverage": t.get("leverageWire", t.get("leverage"))}
                         if isinstance(t, dict) else t for t in src_tiers]
        if st is None and src_tiers:
            st = DYN_LEV_OK
        if st == DYN_LEV_OK and not src_tiers:
            st = dynamic_leverage_failed("EMPTY")
        elif st == DYN_LEV_OK and not dynamic_leverage_tiers_valid(src_tiers):
            st = dynamic_leverage_failed("PARSE")  # m-1: degenerate tiers are never OK
        # m-10: status and tiers stay in the sealed specs; the clear row never carries them.
        row.pop("dynamicLeverageTiers", None)
        row.pop("dynamicLeverageStatus", None)
        row["_st"] = st
        rows.append(row)
    counts, complete = {}, True
    for row in rows:
        st = row.pop("_st")
        counts[st] = counts.get(st, 0) + 1
        if st != DYN_LEV_OK and not (st == DYN_LEV_NOT_REQUESTED and row.get("leverageId") is None):
            complete = False
    # m-14: status mapping above used the RAW leverageId (failed_lids); only now replace it by the per-run ordinal.
    ordinals = leverage_ordinal_map(specs.get("symbols", []) if isinstance(specs.get("symbols", []), list) else [])
    for row in rows:
        lid = row.get("leverageId")
        if type(lid) is int:
            row["leverageId"] = ordinals[lid]
    doc = {"schema": PUBLIC_TERMS_SCHEMA, "observedAtUtc": specs.get("observedAtUtc"),
           "observedAtMs": specs.get("observedAtMs"), "termsStatus": specs.get("termsStatus"),
           "marginAsset": acct.get("depositAsset"), "volumeUnits": VOLUME_UNITS,
           "dynamicLeverageTierSemantics": TIER_SEMANTICS, "readOnly": True, "orders": 0, "symbols": rows}
    if rows:
        doc["dynamicLeverageStatusCounts"] = counts
        doc["dynamicLeverageComplete"] = complete
    return doc


def dynamic_leverage_marker(doc) -> str:
    """Public, enum-only log line so a single collection run makes any tier-capture failure obvious."""
    counts = doc.get("dynamicLeverageStatusCounts") or {}
    parts = " ".join("%s=%d" % (k, counts[k]) for k in sorted(counts))
    return "MXM_DYNAMIC_LEVERAGE_STATUS complete=%s %s" % (
        "true" if doc.get("dynamicLeverageComplete") else "false", parts)


# ----------------------------------------------------------------------------- forbidden identity values
FORBIDDEN_HASHES_FILE = "mxm-forbidden-public-hashes.txt"
_FORBIDDEN_SALT = "mxm-forbidden-public-v1:"
_IDENTITY_KEY = re.compile(r"(?i)(ctid|login|account_?id|account_?number|trader_?id|user_?id|email)")
_HEX64 = re.compile(r"[0-9a-f]{64}")


def default_forbidden_hashes_path():
    rt = os.environ.get("RUNNER_TEMP")
    return Path(rt) / FORBIDDEN_HASHES_FILE if rt else None


def _fhash(value) -> str:
    return hashlib.sha256((_FORBIDDEN_SALT + str(value)).encode("utf-8")).hexdigest()


def derive_forbidden_values(obj) -> list:
    """Identity values (ctid/login/account id ...) found under identity-like keys anywhere in a decrypted source,
    plus any explicit forbiddenPublicValues list, plus MXM_FORBIDDEN_PUBLIC_VALUES (comma separated, env only)."""
    out = set()
    stack = [obj]
    while stack:
        cur = stack.pop()
        if isinstance(cur, dict):
            for k, v in cur.items():
                if isinstance(k, str) and type(v) in (int, str) and _IDENTITY_KEY.search(k) and str(v).strip():
                    out.add(str(v).strip())
                if k == "forbiddenPublicValues" and isinstance(v, list):
                    out.update(str(x).strip() for x in v if type(x) in (int, str) and str(x).strip())
                if isinstance(v, (dict, list)):
                    stack.append(v)
        elif isinstance(cur, list):
            stack.extend(x for x in cur if isinstance(x, (dict, list)))
    out.update(x.strip() for x in os.environ.get("MXM_FORBIDDEN_PUBLIC_VALUES", "").split(",") if x.strip())
    return sorted(out)


def record_forbidden_values(values, path: Path) -> None:
    """Append salted hashes of forbidden values (creates the file even when empty). Never uploaded/logged."""
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_APPEND, 0o600)
    with os.fdopen(fd, "a", encoding="utf-8") as f:
        for v in values:
            sv = str(v).strip()
            if sv:
                f.write(_fhash(sv) + "\n")


def _load_forbidden_hashes(path):
    if path is None or not Path(path).is_file():
        return None
    hs = set()
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        if not _HEX64.fullmatch(line):
            _fail("FORBIDDEN_HASHES_MALFORMED")
        hs.add(line)
    return hs


def _scan_forbidden_hashes(doc, hashes) -> None:
    if not hashes:
        return
    stack = [doc]
    while stack:
        cur = stack.pop()
        if isinstance(cur, dict):
            stack.extend(cur.values())
        elif isinstance(cur, list):
            stack.extend(cur)
        elif type(cur) is int:
            if _fhash(cur) in hashes:
                _fail("FORBIDDEN_IDENTITY_VALUE")
        elif type(cur) is float:
            if cur.is_integer() and _fhash(int(cur)) in hashes:
                _fail("FORBIDDEN_IDENTITY_VALUE")
        elif isinstance(cur, str):
            cands = {cur} | set(re.findall(r"[0-9]+", cur)) | set(re.findall(r"[A-Za-z0-9._@-]+", cur))
            if any(_fhash(c) in hashes for c in cands):
                _fail("FORBIDDEN_IDENTITY_VALUE")


# ----------------------------------------------------------------------------- artifact provenance (MAJ-1)
WORKFLOW_PATH = ".github/workflows/mxm-broker-readonly-collection.yml"
WORKFLOW_ID = 459937419
REPOSITORY = "mariancradulescu/mxm-quant-cloud"
_COLLECTION_ARTIFACT = "mxm-broker-readonly-collection"
# Pinned existing artifacts. Values read-only from the GitHub REST API on 2026-12-29 (GET /actions/artifacts/{id},
# GET /actions/runs/{run}): name, workflow_run.{id,head_branch,head_sha}, run.{path,conclusion,event,workflow_id};
# digest = API .digest, independently re-computed as sha256 of the downloaded zip (identical for all five).
# The zip digest transitively pins every manifest.json (and therefore every per-file plainSha256) inside it.
PINNED_ARTIFACTS = {
    "17854659082": {"purpose": "contract_specs", "name": _COLLECTION_ARTIFACT, "runId": 51803212634,
                    "headBranch": "main", "headSha": "ee1c6cec283131aa307cbc475a5e4890e099336e",
                    "digest": "0cc60553af07ba5aada46a3475580a5c6346b7c2b93f0f021b9f0971e62905e1",
                    "plainSha256": "1e7c3c275c193cc007e95ddec9e2728f849d190c4e1cd89729bfa0697b650b6f"},
    "17922364931": {"purpose": "market_summary", "name": _COLLECTION_ARTIFACT, "runId": 51944482603,
                    "headBranch": "main", "headSha": "e1661f70a4d0428c2018897d50a4588d85df7b37",
                    "digest": "d7fb91df8e85f4e05301f7ccdbe8b05485bb83ac6fd614ecf91b751a31803d68"},
    "17933288218": {"purpose": "market_summary", "name": _COLLECTION_ARTIFACT, "runId": 51944484691,
                    "headBranch": "main", "headSha": "e1661f70a4d0428c2018897d50a4588d85df7b37",
                    "digest": "6f27042f19b09fb8be54f67cf12dcb152d4cac062ae1b52cf508372beb46e504"},
    "17943789246": {"purpose": "market_summary", "name": _COLLECTION_ARTIFACT, "runId": 52003401235,
                    "headBranch": "main", "headSha": "c2fdf9ff99a96d11a3547022d03de2dcfe82bc22",
                    "digest": "6090d8f0c162e89bc8d0e78e786983dca423d1db9ecab33880b382012d2323b3"},
    "17940033755": {"purpose": "market_summary", "name": _COLLECTION_ARTIFACT, "runId": 51980672310,
                    "headBranch": "main", "headSha": "841c62f4f42c0389b1d93f8933190e92910987ac",
                    "digest": "4c54202b3ff02e1ac7922010fd059be7d53b48c42eae68af19171149e9be84cc"},
    # Fresh EURUSD D1 (H1+M5 bid/ask) 2024-10-01 -> 2025-10-01 (exclusive), 13/13 chunks, run 52997211427 attempt 1
    # on main ae91423a (post #1306), pinned 2026-12-31 from the REST API; digest re-computed as sha256(zip). N-b1.
    "18348080033": {"purpose": "market_summary", "name": _COLLECTION_ARTIFACT, "runId": 52997211427,
                    "headBranch": "main", "headSha": "ae91423ac64b02d4fd7511e825411f23049cd479",
                    "digest": "c5a66276f97d6be8e083c4fef92efccc09969547dad840686f68436c7365a7dc"},
}


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def pinned_zip_gate(artifact_id: str, purpose: str, zip_path: Path, pins=None) -> dict:
    """Fail closed unless artifact_id is pinned for this purpose and the local zip sha256 equals the pinned digest."""
    pins = PINNED_ARTIFACTS if pins is None else pins
    if not re.fullmatch(r"[0-9]{6,20}", str(artifact_id)):
        _fail("ARTIFACT_ID_INVALID")
    pin = pins.get(str(artifact_id))
    if pin is None:
        _fail("ARTIFACT_NOT_PINNED")
    if pin.get("purpose") != purpose:
        _fail("ARTIFACT_PURPOSE_MISMATCH")
    if not _HEX64.fullmatch(str(pin.get("digest", ""))) or _sha256_file(Path(zip_path)) != pin["digest"]:
        _fail("ARTIFACT_DIGEST_PIN_MISMATCH")
    return pin


def verify_provenance(artifact_id: str, purpose: str, artifact_api: dict, run_api: dict, repo: str,
                      zip_path: Path, pins=None) -> dict:
    """MAJ-1: bind an artifact to its producing run through the GitHub API JSON fetched in the job (never through a
    manifest inside the same zip): name, run id, head branch == main, head sha, workflow path/id, success
    conclusion, workflow_dispatch event, same (non-fork) repository, not expired, API digest == pinned digest ==
    sha256(downloaded zip)."""
    pin = pinned_zip_gate(artifact_id, purpose, zip_path, pins)
    art = artifact_api if isinstance(artifact_api, dict) else {}
    run = run_api if isinstance(run_api, dict) else {}
    wr = art.get("workflow_run") or {}
    checks = (
        (repo == REPOSITORY, "REPOSITORY"),
        (art.get("id") == int(artifact_id), "ARTIFACT_ID"),
        (art.get("name") == pin["name"], "ARTIFACT_NAME"),
        (art.get("expired") is False, "ARTIFACT_EXPIRED"),
        (art.get("digest") == "sha256:" + pin["digest"], "ARTIFACT_API_DIGEST"),
        (wr.get("id") == pin["runId"], "ARTIFACT_RUN_ID"),
        (wr.get("head_branch") == pin["headBranch"] == "main", "ARTIFACT_HEAD_BRANCH"),
        (wr.get("head_sha") == pin["headSha"], "ARTIFACT_HEAD_SHA"),
        (run.get("id") == pin["runId"], "RUN_ID"),
        (run.get("path") == WORKFLOW_PATH, "RUN_WORKFLOW_PATH"),
        (run.get("workflow_id") == WORKFLOW_ID, "RUN_WORKFLOW_ID"),
        (run.get("status") == "completed" and run.get("conclusion") == "success", "RUN_CONCLUSION"),
        (run.get("head_branch") == "main", "RUN_HEAD_BRANCH"),
        (run.get("head_sha") == pin["headSha"], "RUN_HEAD_SHA"),
        (run.get("event") == "workflow_dispatch", "RUN_EVENT"),
        ((run.get("repository") or {}).get("full_name") == repo, "RUN_REPOSITORY"),
        ((run.get("head_repository") or {}).get("full_name") == repo, "RUN_HEAD_REPOSITORY"),
    )
    for ok, code in checks:
        if not ok:
            _fail("PROVENANCE_MISMATCH:" + code)
    return pin


# ----------------------------------------------------------------------------- whole-tree guard (check-tree)
_SEALED_KEYS = {"ciphertext", "namespace", "nonce", "recipient", "version", "workflowRunId", "wrapped"}
_PROFILES = {
    # exactly what the custody job may upload as artifact mxm-public-contract-terms
    "public-upload": tuple(re.compile(x) for x in (
        r"revision\.txt", r"SHA256SUMS", r"public/public_market_summary\.json",
        r"artifact-[0-9]{6,20}/chunk-[0-9]{3}/public/public_contract_terms\.json",
        r"sealed/dev_bars__(SOLUSD|XRPUSD|ADAUSD|DOGEUSD)-H1\.csv\.sealed", r"sealed/dev_bars_manifest\.json")),
    # sealed custody collection layout (validated against the five pinned real artifacts) + allowlisted clear terms
    "collection": tuple(re.compile(x) for x in (
        r"(revision\.txt|SHA256SUMS|chunk-manifest\.json|d4-gap-audit-summary\.json)",
        r"(chunk-[0-9]{3}/)?(manifest\.json|SHA256SUMS|collection-failed\.json)",
        r"(chunk-[0-9]{3}/)?sealed/[A-Za-z0-9][A-Za-z0-9._+-]{0,200}\.sealed",
        r"(chunk-[0-9]{3}/)?public/public_contract_terms\.json")),
}
_CLEAR_PUBLIC = ("public_contract_terms.json", "public_market_summary.json")


def _check_sealed_file(p: Path, strict: bool, expected_recipient: str = None) -> None:
    expected_recipient = expected_recipient or EXPECTED_RECIPIENT
    with open(p, "rb") as f:
        head = f.read(16)
    if head != b'{"ciphertext": "':
        _fail("SEALED_FILE_NOT_ENVELOPE")
    if not strict:
        return
    if p.stat().st_size > 256 * 1024 * 1024:
        _fail("SEALED_FILE_TOO_LARGE")
    env = json.loads(p.read_bytes())
    if not isinstance(env, dict) or set(env) != _SEALED_KEYS or env.get("version") != 2 \
            or env.get("namespace") != "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE" \
            or env.get("recipient") != expected_recipient or not _ASCII_INT.fullmatch(str(env.get("workflowRunId"))):
        _fail("SEALED_ENVELOPE_INVALID")
    import base64
    for k in ("ciphertext", "nonce", "wrapped"):
        base64.b64decode(env[k], validate=True)


def validate_dev_bars_manifest(doc, root: Path = None) -> None:
    if not isinstance(doc, dict) or set(doc) != {"schema", "runId", "recipient", "files"}:
        _fail("DEV_BARS_MANIFEST_SCHEMA")
    if doc["schema"] != SEALED_DEV_BARS_SCHEMA or not _ASCII_INT.fullmatch(str(doc["runId"])) \
            or not _HEX64.fullmatch(str(doc["recipient"])) or not isinstance(doc["files"], dict):
        _fail("DEV_BARS_MANIFEST_SCHEMA")
    for name, meta in doc["files"].items():
        if not _SEALED_DEV_BARS_FILE.fullmatch(str(name)) or not isinstance(meta, dict) \
                or set(meta) != {"sealedSha256", "plainSha256", "rows", "firstOpenMs", "lastOpenMs"}:
            _fail("DEV_BARS_MANIFEST_ENTRY")
        if not (_HEX64.fullmatch(str(meta["sealedSha256"])) and _HEX64.fullmatch(str(meta["plainSha256"]))):
            _fail("DEV_BARS_MANIFEST_ENTRY")
        for k in ("rows", "firstOpenMs", "lastOpenMs"):
            if type(meta[k]) is not int or meta[k] < 0:
                _fail("DEV_BARS_MANIFEST_ENTRY")
        if meta["lastOpenMs"] + HOUR_MS > DEV_END_MS or meta["firstOpenMs"] > meta["lastOpenMs"]:
            _fail("DEV_BARS_MANIFEST_OOS")
        if root is not None and _sha256_file(root / "sealed" / name) != meta["sealedSha256"]:
            _fail("DEV_BARS_MANIFEST_SEALED_SHA256")


def _check_sha256sums(p: Path, root: Path) -> None:
    for line in p.read_text(encoding="utf-8").splitlines():
        m = re.fullmatch(r"([0-9a-f]{64})  \./([A-Za-z0-9._/+-]{1,300})", line)
        if not m or ".." in m.group(2).split("/"):
            _fail("SHA256SUMS_MALFORMED")
        f = root / m.group(2)
        if not f.is_file() or f.is_symlink() or _sha256_file(f) != m.group(1):
            _fail("SHA256SUMS_MISMATCH")


def check_tree(root: Path, profile: str = "collection", forbidden_hashes=None,
               expected_recipient: str = None) -> int:
    """CLI/workflow guard over the WHOLE tree that will be uploaded. Every path must match the profile allowlist;
    clear public files are schema/leak/identity validated; sealed files must be envelopes. Fails closed on ANY
    exception (incl. InvalidOperation, RecursionError, UnicodeDecodeError): profile public-upload deletes every
    file; profile collection deletes the clear public files and every non-allowlisted file."""
    root = Path(root)
    files, stray, current = [], [], None
    try:
        allow = _PROFILES[profile]
        for dirpath, dirnames, filenames in os.walk(root, followlinks=False):
            for n in list(dirnames) + list(filenames):
                p = Path(dirpath) / n
                if p.is_symlink():
                    stray.append(p)
            files.extend(Path(dirpath) / n for n in filenames if not (Path(dirpath) / n).is_symlink())
        for p in files:
            rel = p.relative_to(root).as_posix()
            if not p.is_file() or not any(rx.fullmatch(rel) for rx in allow):
                stray.append(p)
        if stray:
            _fail("UNEXPECTED_FILE_IN_UPLOAD_TREE")
        hashes = _load_forbidden_hashes(forbidden_hashes)
        for p in sorted(files):
            current = p
            rel = p.relative_to(root).as_posix()
            if p.name == "public_contract_terms.json":
                if hashes is None:
                    _fail("FORBIDDEN_VALUES_UNAVAILABLE")
                d = json.loads(p.read_text(encoding="utf-8"))
                validate_public_terms(d)
                require_nonvacuous(len(d.get("symbols") or []), "PUBLIC_TERMS_VACUOUS")  # M-1 #1308
                _scan_forbidden_hashes(d, hashes)
            elif p.name == "public_market_summary.json":
                d = json.loads(p.read_text(encoding="utf-8"))
                validate_market_summary(d)
                require_nonvacuous(len(d.get("symbols") or []), "MARKET_SUMMARY_VACUOUS")  # M-1 #1308
                _scan_forbidden_hashes(d, hashes)
            elif p.name.endswith(".sealed"):
                _check_sealed_file(p, profile == "public-upload", expected_recipient)
            elif rel == SEALED_DEV_BARS_MANIFEST:
                validate_dev_bars_manifest(json.loads(p.read_text(encoding="utf-8")), root)
            elif profile == "public-upload" and rel == "SHA256SUMS":
                _check_sha256sums(p, root)
            elif profile == "public-upload" and rel == "revision.txt":
                if not re.fullmatch(r"[0-9a-f]{40}\n?", p.read_text(encoding="ascii")):
                    _fail("REVISION_MALFORMED")
        if profile == "public-upload":
            sealed = {p.name for p in files if p.name.endswith(".sealed")}
            if sealed:
                man = root / SEALED_DEV_BARS_MANIFEST
                if not man.is_file() or set(json.loads(man.read_text(encoding="utf-8"))["files"]) != sealed:
                    _fail("DEV_BARS_MANIFEST_INCOMPLETE")
    except Exception as exc:  # MIN-1: fail closed on ANY exception
        if profile == "public-upload" or profile not in _PROFILES:
            doomed = files + stray
        else:
            doomed = [p for p in files if p.name in _CLEAR_PUBLIC] + stray + ([current] if current else [])
        for p in doomed:
            try:
                p.unlink(missing_ok=True)
            except Exception:
                pass
        code = str(exc) if isinstance(exc, PublicTermsLeak) else "EXCEPTION:" + type(exc).__name__
        print("MXM_PUBLIC_TERMS_GUARD_FAILED " + code, file=sys.stderr)
        return 1
    print("MXM_PUBLIC_TERMS_GUARD_OK profile=%s files=%d" % (profile, len(files)))
    return 0


EXPECTED_RECIPIENT = "89ff6cd3fbc150cca22ab29ce69e912685ed708dac2fa1c6216463361a512a99"
# Hardcoded expected plaintext digests (fail closed on mismatch). 17854659082 = run 51803212634 contract_specs.json
# (8743 B, SOLUSD/XRPUSD/ADAUSD/DOGEUSD), confirmed read-only by QUANT from the public manifest.
EXPECTED_PLAIN_SHA256 = {"17854659082": "1e7c3c275c193cc007e95ddec9e2728f849d190c4e1cd89729bfa0697b650b6f"}
_SEALED_SPECS = re.compile(r"^((?:chunk-[0-9]{3}/)?)sealed/contract_specs\.json\.sealed$")


def decrypt_existing(zip_path: Path, artifact_id: str, out: Path, expected_recipient: str = EXPECTED_RECIPIENT,
                     expected_plain_prefix: str = "", pins=None, forbidden_hashes=None) -> list:
    """Decrypt ONLY sealed contract_specs.json of a PINNED existing collection artifact (in memory) and publish the
    allowlisted clear terms. Fail closed on: artifact not pinned / wrong purpose / zip sha256 != pinned digest,
    manifest runId != pinned producing run, recipient fingerprint (installed key, then envelope) != expected,
    envelope domain/run binding, sealedSha256 / manifest plainSha256 / pinned plainSha256 / expected prefix
    mismatch, terms not TERMS_CAPTURED, any leak-guard violation incl. identity values derived from the decrypted
    source. Plaintext is never written; the archive is untouched. Forbidden values are handed to check-tree only as
    salted hashes (forbidden_hashes path, under $RUNNER_TEMP in CI)."""
    from research.custody import unseal_new
    from research.custody_new import derive_recipient
    if not re.fullmatch(r"[0-9]{6,20}", str(artifact_id)):
        _fail("ARTIFACT_ID_INVALID")
    if not re.fullmatch(r"[0-9a-f]{64}", expected_recipient):
        _fail("EXPECTED_RECIPIENT_INVALID")
    pin = pinned_zip_gate(artifact_id, "contract_specs", zip_path, pins)  # MAJ-1: provenance gate BEFORE any key use
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
    pinned_plain = pin.get("plainSha256") or EXPECTED_PLAIN_SHA256.get(str(artifact_id))
    try:
        if derive_recipient(key)[1] != expected_recipient:
            _fail("INSTALLED_KEY_RECIPIENT_MISMATCH")
        staged = []
        with zipfile.ZipFile(zip_path) as z:
            names = z.namelist()
            sealed = [(n, _SEALED_SPECS.match(n).group(1)) for n in names if _SEALED_SPECS.match(n)]
            if not sealed:
                _fail("NO_SEALED_CONTRACT_SPECS")
            for name, prefix in sealed:
                manifest = json.loads(z.read(prefix + "manifest.json"))
                meta = (manifest.get("files") or {}).get("contract_specs.json") or {}
                run_id = str(manifest.get("runId") or "")
                if run_id != str(pin["runId"]):
                    _fail("MANIFEST_RUN_ID_PIN_MISMATCH")
                blob = z.read(name)
                if hashlib.sha256(blob).hexdigest() != meta.get("sealedSha256"):
                    _fail("SEALED_SHA256_MISMATCH")
                env = json.loads(blob)
                if env.get("version") != 2 or env.get("namespace") != "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE":
                    _fail("ENVELOPE_DOMAIN_INVALID")
                if env.get("recipient") != expected_recipient:
                    _fail("ENVELOPE_RECIPIENT_MISMATCH")
                if not run_id.isdecimal() or env.get("workflowRunId") != run_id:
                    _fail("ENVELOPE_RUN_BINDING_INVALID")
                plain = unseal_new(blob, key, run_id)
                digest = hashlib.sha256(plain).hexdigest()
                if digest != meta.get("plainSha256"):
                    _fail("PLAIN_SHA256_MISMATCH")
                if expected_plain_prefix and not digest.startswith(expected_plain_prefix):
                    _fail("PLAIN_SHA256_PREFIX_MISMATCH")
                if pinned_plain and digest != pinned_plain:
                    _fail("PLAIN_SHA256_HARDCODED_MISMATCH")
                specs = json.loads(plain)
                del plain
                if not isinstance(specs, dict) or specs.get("termsStatus") != "TERMS_CAPTURED":
                    _fail("TERMS_NOT_CAPTURED")
                forbidden = derive_forbidden_values(specs)  # MIN-3: identity values enforced on the decrypt path
                doc = build_public_terms(specs)
                doc.update({"origin": "DECRYPTED_EXISTING_SEALED_CONTRACT_SPECS",
                            "sourceArtifactId": int(artifact_id), "sourceRunId": int(run_id)})
                validate_public_terms(doc, forbidden)
                _scan_forbidden_hashes(doc, {_fhash(v) for v in forbidden})
                dst = out / ("artifact-" + str(artifact_id)) / (prefix or "chunk-000/") / PUBLIC_TERMS_FILE
                staged.append((dst, json.dumps(doc, indent=2, sort_keys=True) + "\n", forbidden))
        written = []
        for dst, text, forbidden in staged:  # nothing is written unless every chunk passed
            if forbidden_hashes is not None:
                record_forbidden_values(forbidden, Path(forbidden_hashes))
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_text(text, encoding="utf-8")
            written.append(dst)
        return written
    except PublicTermsLeak:
        raise
    except Exception as exc:  # never echo exception details (could carry key material)
        raise PublicTermsLeak("DECRYPT_EXISTING_FAILED:" + type(exc).__name__) from None
    finally:
        key = b""  # INF-5: rebinding only; CPython cannot guarantee wiping the PEM bytes from memory


# ----------------------------------------------------------------------------- (c) market_summary
MARKET_SUMMARY_SCHEMA = "mxm.broker.public-market-summary.v1"
MARKET_SUMMARY_FILE = "public/public_market_summary.json"
MARKET_SUMMARY_SYMBOLS = ("SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD", "EURUSD")
DEV_END_MS = 1_759_276_800_000          # 2025-10-01T00:00:00Z: nothing at/after this instant is ever published;
                                        # a source bar reaching it fails the lane closed (it is decrypted in memory
                                        # up to that bar, never written)
HOUR_MS = 3_600_000
_SEALED_BARS = re.compile(r"^((?:chunk-[0-9]{3}/)?)sealed/bars__([A-Za-z0-9._-]{1,24})-H1\.csv\.sealed$")
DEV_BARS_SYMBOLS = ("SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD")
DEV_BARS_HEADER = ["symbolName", "symbolId", "openTimeMs", "bid_o", "bid_h", "bid_l", "bid_c",
                   "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"]
SEALED_DEV_BARS_SCHEMA = "mxm.broker.sealed-dev-bars.v1"
SEALED_DEV_BARS_MANIFEST = "sealed/dev_bars_manifest.json"
_SEALED_DEV_BARS_FILE = re.compile(r"^dev_bars__(SOLUSD|XRPUSD|ADAUSD|DOGEUSD)-H1\.csv\.sealed$")
_DECIMAL_CELL = re.compile(r"[0-9]{1,15}(\.[0-9]{1,15})?")
_SYMBOL_NAME = re.compile(r"^[A-Za-z0-9._-]{1,24}$")


def validate_dev_bars_csv(text: str, expected_symbol: str) -> int:
    """Lint for Dev H1 bars BEFORE they are sealed (they are never published in clear): exact header, ASCII-typed
    cells, allowed symbol, hour-aligned strictly increasing openTimeMs (no duplicates / reverse order), Dev window
    only, finite positive prices, OHLC consistency per side and bid <= ask for open/high/low/close."""
    rows = list(csv.reader(io.StringIO(text)))
    if not rows or rows[0] != DEV_BARS_HEADER:
        _fail("DEV_BARS_HEADER_NOT_ALLOWLISTED")
    prev = None
    for r in rows[1:]:
        if len(r) != len(DEV_BARS_HEADER):
            _fail("DEV_BARS_ROW_SHAPE")
        if r[0] != expected_symbol or r[0] not in DEV_BARS_SYMBOLS:
            _fail("DEV_BARS_SYMBOL_NOT_ALLOWED")
        if not all(_ASCII_INT.fullmatch(r[i]) for i in (1, 2, 11, 12)):
            _fail("DEV_BARS_INT_FIELD")
        o = int(r[2])
        if o >= DEV_END_MS or o + HOUR_MS > DEV_END_MS:
            _fail("DEV_BARS_OOS_TIMESTAMP")
        if o % HOUR_MS:
            _fail("DEV_BARS_TIMESTAMP_NOT_HOUR_ALIGNED")
        if prev is not None and o <= prev:
            _fail("DEV_BARS_NOT_STRICTLY_INCREASING")  # duplicates and reverse order
        prev = o
        if not all(_DECIMAL_CELL.fullmatch(x) for x in r[3:11]):
            _fail("DEV_BARS_PRICE_FIELD")
        v = [float(x) for x in r[3:11]]
        if not all(math.isfinite(x) and x > 0 for x in v):
            _fail("DEV_BARS_PRICE_FIELD")
        for so, sh, sl, sc in (v[0:4], v[4:8]):
            if sh < max(so, sc, sl) or sl > min(so, sc):
                _fail("DEV_BARS_OHLC_INCONSISTENT")
        if any(v[i] > v[i + 4] for i in range(4)):
            _fail("DEV_BARS_BID_ABOVE_ASK")
    return len(rows) - 1


SUMMARY_TOP = {"schema": STR, "refDateUtc": STR, "refDateMs": INT, "window30dStartUtc": STR, "readOnly": BOOL,
               "orders": INT, "rawBarsPublished": BOOL, "devBarsSealed": BOOL, "devBarsSealedFiles": INT, "closeRule": STR, "sigmaRule": STR, "priceRule": STR,
               "sourceArtifactIds": "ints", "symbols": "summary",
               "fxReferenceSymbol": STR, "fxStatus": STR, "fxStale": BOOL, "fxRefAgeMs": INT, "fxMaxAgeMs": INT,
               "eurUsdForConversion": NUM}
# N-b1: fail-closed FX freshness. The EUR conversion rate is published only when the EURUSD reference bar closes
# at most FX_MAX_AGE_MS before refDate; otherwise fxStatus=STALE (or MISSING) and every EURUSD price is omitted.
FX_REFERENCE_SYMBOL = "EURUSD"
FX_MAX_AGE_MS = 86_400_000
FX_STATUSES = ("OK", "STALE", "MISSING")
FX_PRICE_FIELDS = ("refClose", "refCloseBid", "refCloseAsk")
SUMMARY_SYMBOL = {"symbolName": STR, "quoteCurrency": STR, "refClose": NUM, "refCloseBid": NUM, "refCloseAsk": NUM,
                  "refBarOpenMs": INT, "sigma1h_24": NUM, "sigma1h_24_barCount": INT, "sigma1h_24_firstBarOpenMs": INT,
                  "sigma1h_24_lastBarOpenMs": INT, "sigma1h_30d": NUM, "sigma1h_30d_barCount": INT,
                  "sigma1h_30d_firstBarOpenMs": INT, "sigma1h_30d_lastBarOpenMs": INT, "sigma1h_30d_gapCount": INT,
                  "meanSpreadBps30d": NUM, "coverage": STR, "barsAvailableBeforeRef": INT}


def _sample_sigma(closes):
    """Core-identical: sample stdev (n-1) of bar-to-bar log returns (CausalPistaBSignalEngine.Sigma)."""
    rets = [math.log(b / a) for a, b in zip(closes, closes[1:])]
    n = len(rets)
    if n < 2:
        return None
    s = sum(rets); sq = sum(r * r for r in rets)
    v = (sq - s * s / n) / (n - 1)
    return math.sqrt(v) if v > 0 and math.isfinite(v) else None


def validate_market_summary(doc) -> None:
    if not isinstance(doc, dict):
        _fail("NOT_OBJECT")
    for k, v in doc.items():
        if k not in SUMMARY_TOP:
            _fail("KEY_NOT_ALLOWLISTED:summary-top")
        kind = SUMMARY_TOP[k]
        if kind == "ints":
            if not isinstance(v, list) or any(type(x) is not int for x in v):
                _fail("TYPE:" + k)
        elif kind == "summary":
            if not isinstance(v, list):
                _fail("TYPE:symbols")
            for row in v:
                if not isinstance(row, dict):
                    _fail("TYPE:summary-symbol")
                for sk, sv in row.items():
                    if sk not in SUMMARY_SYMBOL:
                        _fail("KEY_NOT_ALLOWLISTED:summary-symbol")
                    _check_scalar(SUMMARY_SYMBOL[sk], sv, sk, set(), set())
                if row.get("symbolName") not in MARKET_SUMMARY_SYMBOLS:
                    _fail("SYMBOL_NOT_ALLOWED")
                if row.get("meanSpreadBps30d") is not None and row["meanSpreadBps30d"] < 0:
                    _fail("NEGATIVE_SPREAD")
        else:
            if k in ("closeRule", "sigmaRule", "priceRule"):
                if not isinstance(v, str) or not _SAFE_DESC.fullmatch(v):
                    _fail("UNSAFE_STRING:" + k)
            else:
                _check_scalar(kind, v, k, set(), set())
    if doc.get("rawBarsPublished") is not False:
        _fail("RAW_BARS_FLAG_MUST_BE_FALSE")  # clear outputs never contain raw bars (sealed instead)
    rows = [r for r in doc.get("symbols") or [] if isinstance(r, dict)]
    if sum(1 for r in rows if r.get("symbolName") == FX_REFERENCE_SYMBOL) > 1:
        _fail("FX_DUPLICATE_ROW")  # m-6 #1308: a second EURUSD row could shadow the validated one
    require_unique_symbols(rows, "DUPLICATE_SYMBOL_ROW")
    _check_fx_freshness(doc)


def _iso_utc_ms(ms: int) -> str:
    from datetime import datetime, timezone
    return datetime.fromtimestamp(ms / 1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _check_fx_freshness(doc) -> None:
    """N-b1: a stale or missing EURUSD reference can never be published as a usable EUR conversion."""
    st = doc.get("fxStatus")
    if st not in FX_STATUSES:
        _fail("FX_STATUS_MISSING")
    if doc.get("fxReferenceSymbol") != FX_REFERENCE_SYMBOL:
        _fail("FX_REFERENCE_SYMBOL_MISMATCH")
    if doc.get("fxStale") is not (st == "STALE") or doc.get("fxMaxAgeMs") != FX_MAX_AGE_MS:
        _fail("FX_FLAG_MISMATCH")
    fx = {r.get("symbolName"): r for r in doc.get("symbols") or [] if isinstance(r, dict)}.get(FX_REFERENCE_SYMBOL)
    age, eur = doc.get("fxRefAgeMs"), doc.get("eurUsdForConversion")
    # M-1: never trust the declared status/age; recompute both from refDateMs and the EURUSD reference bar.
    ref_ms, bar_ms = doc.get("refDateMs"), (fx or {}).get("refBarOpenMs")
    if type(bar_ms) is not int:
        derived, true_age = "MISSING", None
    else:
        if type(ref_ms) is not int:
            _fail("FX_REF_DATE_MISSING")
        true_age = ref_ms - (bar_ms + HOUR_MS)
        if true_age < 0:
            _fail("FX_REF_BAR_AFTER_REF_DATE")
        derived = "OK" if true_age <= FX_MAX_AGE_MS else "STALE"
    # m-5: the two inputs of the recomputed age must agree with their sibling fields in the same document.
    if type(ref_ms) is int and doc.get("refDateUtc") != _iso_utc_ms(ref_ms):
        _fail("FX_REF_DATE_UTC_MISMATCH")
    if type(bar_ms) is int and fx.get("sigma1h_24_lastBarOpenMs") != bar_ms:
        _fail("FX_REF_BAR_SIGMA_MISMATCH")
    if age != true_age:
        _fail("FX_AGE_MISMATCH")
    if st != derived:
        _fail("FX_STATUS_NOT_DERIVED")
    if st == "OK":
        if (type(age) is not int or age < 0 or age > FX_MAX_AGE_MS or fx is None or eur is None
                or eur != fx.get("refClose")):
            _fail("FX_OK_INCONSISTENT")
    else:
        if eur is not None or (fx is not None and any(k in fx for k in FX_PRICE_FIELDS)):
            _fail("FX_STALE_PRICE_PUBLISHED")
        if st == "STALE" and (type(age) is not int or age <= FX_MAX_AGE_MS):
            _fail("FX_STALE_INCONSISTENT")


def consumer_gate(terms_doc: dict, summary_doc: dict) -> list:
    """I-1/I-2: closed blocking codes any future funding consumer MUST honour (empty list = usable together).
    Contemporaneity: tiers observed more than FX_MAX_AGE_MS away from the price refDate are not contemporaneous."""
    codes = []
    if summary_doc.get("fxStatus") != "OK" or summary_doc.get("eurUsdForConversion") is None:
        codes.append("FX_NOT_OK")
    if terms_doc.get("dynamicLeverageComplete") is not True:
        codes.append("DYNAMIC_LEVERAGE_INCOMPLETE")
    obs, ref = terms_doc.get("observedAtMs"), summary_doc.get("refDateMs")
    if type(obs) is not int or type(ref) is not int or abs(obs - ref) > FX_MAX_AGE_MS:
        codes.append("TERMS_NOT_CONTEMPORANEOUS")
    return codes


def market_summary(zips, out: Path, ref_ms: int, window_start_ms: int, expected_recipient: str = EXPECTED_RECIPIENT,
                   emit_dev_bars: bool = False, pins=None):
    """Decrypt PINNED Dev H1 bars in memory and publish ONLY per-symbol aggregates in clear (never raw bars, never
    anything >= 2025-10-01). With emit_dev_bars the linted Dev bars are RE-SEALED to the custody recipient
    (sealed/dev_bars__SYM-H1.csv.sealed + sealed/dev_bars_manifest.json); rawBarsPublished is always false."""
    from research.custody import seal_new, unseal_new
    from research.custody_new import derive_recipient
    if not (window_start_ms < ref_ms <= DEV_END_MS):
        _fail("REF_DATE_OUTSIDE_DEV")
    ids = [str(a) for a, _ in zips]
    if not ids or len(set(ids)) != len(ids):
        _fail("ARTIFACT_IDS_INVALID")
    pinmap = {str(a): pinned_zip_gate(a, "market_summary", zp, pins) for a, zp in zips}  # MAJ-1 gate first
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
    seal_run = os.environ.get("GITHUB_RUN_ID", "")
    if emit_dev_bars and not _ASCII_INT.fullmatch(seal_run):
        _fail("SEAL_RUN_ID_MISSING")
    bars = {s: {} for s in MARKET_SUMMARY_SYMBOLS}
    raw = {s: {} for s in DEV_BARS_SYMBOLS}
    sym_ids = {}
    try:
        public, fp = derive_recipient(key)
        if fp != expected_recipient:
            _fail("INSTALLED_KEY_RECIPIENT_MISMATCH")
        for artifact_id, zip_path in zips:
            pin = pinmap[str(artifact_id)]
            with zipfile.ZipFile(zip_path) as z:
                for name in z.namelist():
                    m = _SEALED_BARS.match(name)
                    if not m or m.group(2) not in bars:
                        continue
                    prefix, sym = m.group(1), m.group(2)
                    manifest = json.loads(z.read(prefix + "manifest.json"))
                    meta = (manifest.get("files") or {}).get("bars/%s-H1.csv" % sym) or {}
                    run_id = str(manifest.get("runId") or "")
                    if run_id != str(pin["runId"]):
                        _fail("MANIFEST_RUN_ID_PIN_MISMATCH")
                    blob = z.read(name)
                    if hashlib.sha256(blob).hexdigest() != meta.get("sealedSha256"):
                        _fail("SEALED_SHA256_MISMATCH")
                    env = json.loads(blob)
                    if env.get("version") != 2 or env.get("namespace") != "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE" \
                            or env.get("recipient") != expected_recipient or env.get("workflowRunId") != run_id:
                        _fail("ENVELOPE_INVALID")
                    plain = unseal_new(blob, key, run_id)
                    if hashlib.sha256(plain).hexdigest() != meta.get("plainSha256"):
                        _fail("PLAIN_SHA256_MISMATCH")
                    sid = ((manifest.get("status") or {}).get("symbolIds") or {}).get(sym)
                    if sid is not None:
                        sym_ids[sym] = int(sid)
                    for r in csv.DictReader(io.StringIO(plain.decode("utf-8"))):
                        o = int(r["open_ms"])
                        if o >= DEV_END_MS or o + HOUR_MS > DEV_END_MS:
                            _fail("OOS_BAR_IN_SOURCE")  # hard OOS guard: nothing at/after 2025-10-01T00:00:00Z
                        if emit_dev_bars and sym in raw:
                            vals = tuple(r[k] for k in DEV_BARS_HEADER[3:])
                            prev_raw = raw[sym].get(o)
                            if prev_raw is not None and prev_raw != vals:
                                _fail("CONFLICTING_DUPLICATE_BAR")
                            raw[sym][o] = vals
                        if o + HOUR_MS < ref_ms:  # closed strictly before ref_date
                            bc, ac = float(r["bid_c"]), float(r["ask_c"])
                            if not (math.isfinite(bc) and math.isfinite(ac) and 0 < bc <= ac):
                                _fail("SOURCE_BAR_INVALID_OR_CROSSED")  # MIN-4: bid <= ask, finite, positive
                            prev = bars[sym].get(o)
                            if prev is not None and prev != (bc, ac):
                                _fail("CONFLICTING_DUPLICATE_BAR")
                            bars[sym][o] = (bc, ac)
                    del plain
        rows = []
        for sym in MARKET_SUMMARY_SYMBOLS:
            ser = sorted(bars[sym].items())
            row = {"symbolName": sym, "quoteCurrency": sym[-3:], "barsAvailableBeforeRef": len(ser)}
            if not ser:
                row["coverage"] = "NO_BARS_BEFORE_REF_IN_INPUT_ARTIFACTS"
                rows.append(row)
                continue
            mids = [(o, (b + a) / 2.0, b, a) for o, (b, a) in ser]
            last = mids[-1]
            row.update({"refClose": last[1], "refCloseBid": last[2], "refCloseAsk": last[3], "refBarOpenMs": last[0]})
            s24 = mids[-25:]
            sig = _sample_sigma([x[1] for x in s24]) if len(s24) == 25 else None
            row.update({"sigma1h_24": sig, "sigma1h_24_barCount": len(s24), "sigma1h_24_firstBarOpenMs": s24[0][0],
                        "sigma1h_24_lastBarOpenMs": s24[-1][0]})
            w = [x for x in mids if x[0] >= window_start_ms]
            if w:
                gaps = sum(1 for a, b in zip(w, w[1:]) if b[0] - a[0] != HOUR_MS)
                row.update({"sigma1h_30d": _sample_sigma([x[1] for x in w]), "sigma1h_30d_barCount": len(w),
                            "sigma1h_30d_firstBarOpenMs": w[0][0], "sigma1h_30d_lastBarOpenMs": w[-1][0],
                            "sigma1h_30d_gapCount": gaps,
                            "meanSpreadBps30d": sum((x[3] - x[2]) / x[1] * 1e4 for x in w) / len(w)})
            full = w and w[0][0] - window_start_ms < HOUR_MS * 2 and ref_ms - (w[-1][0] + HOUR_MS) <= HOUR_MS * 2
            row["coverage"] = "WINDOW_COVERED" if full else "WINDOW_PARTIAL"
            rows.append(row)
        fx = {r["symbolName"]: r for r in rows}.get(FX_REFERENCE_SYMBOL)
        fx_age = ref_ms - (fx["refBarOpenMs"] + HOUR_MS) if fx is not None and "refBarOpenMs" in fx else None
        if fx_age is None:
            fx_status = "MISSING"
        elif fx_age > FX_MAX_AGE_MS:
            fx_status = "STALE"
        else:
            fx_status = "OK"
        if fx_status != "OK" and fx is not None:  # fail closed: no stale EURUSD price can be used for EUR
            for k in FX_PRICE_FIELDS:
                fx.pop(k, None)
        fx_fields = {"fxReferenceSymbol": FX_REFERENCE_SYMBOL, "fxStatus": fx_status, "fxStale": fx_status == "STALE",
                     "fxRefAgeMs": fx_age, "fxMaxAgeMs": FX_MAX_AGE_MS,
                     "eurUsdForConversion": fx["refClose"] if fx_status == "OK" else None}
        sealed_out = {}
        if emit_dev_bars:  # MAJ-3 / INF-6: Dev bars are re-sealed, never clear
            for sym in DEV_BARS_SYMBOLS:
                if not raw[sym]:
                    continue
                buf = io.StringIO()
                wr = csv.writer(buf, lineterminator="\n")
                wr.writerow(DEV_BARS_HEADER)
                order = sorted(raw[sym])
                for o in order:
                    wr.writerow([sym, sym_ids.get(sym, 0), o, *raw[sym][o]])
                text = buf.getvalue()
                n = validate_dev_bars_csv(text, sym)
                pb = text.encode("utf-8")
                blob = seal_new(pb, public, seal_run)
                sealed_out["dev_bars__%s-H1.csv.sealed" % sym] = (blob, {
                    "sealedSha256": hashlib.sha256(blob).hexdigest(), "plainSha256": hashlib.sha256(pb).hexdigest(),
                    "rows": n, "firstOpenMs": order[0], "lastOpenMs": order[-1]})
                del pb, text
        from datetime import datetime, timezone
        iso = lambda ms: datetime.fromtimestamp(ms / 1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        doc = {"schema": MARKET_SUMMARY_SCHEMA, "refDateUtc": iso(ref_ms), "refDateMs": ref_ms,
               "window30dStartUtc": iso(window_start_ms), "readOnly": True, "orders": 0, "rawBarsPublished": False,
               "devBarsSealed": bool(sealed_out), "devBarsSealedFiles": len(sealed_out),
               "closeRule": "last H1 bar with close time strictly before refDate; mid = (bid_c + ask_c) / 2",
               "sigmaRule": ("sample stdev (n-1) of H1 bar-to-bar log returns of mid close; sigma1h_24 = last 24 "
                             "returns (25 bars), Core CausalPistaBSignalEngine.Sigma B2ShortVolBars = 24; sigma1h_30d "
                             "= all bars from window30dStart closing before refDate"),
               "priceRule": ("Dev window only; the lane fails closed if any source bar closes after "
                             "2025-10-01T00:00:00Z; raw bars are never published in clear"),
               "sourceArtifactIds": [int(a) for a, _ in zips], "symbols": rows, **fx_fields}
        validate_market_summary(doc)
        dst = out / MARKET_SUMMARY_FILE
        if sealed_out:
            man = {"schema": SEALED_DEV_BARS_SCHEMA, "runId": seal_run, "recipient": fp,
                   "files": {k: m for k, (_, m) in sealed_out.items()}}
            validate_dev_bars_manifest(man)
            sdir = out / "sealed"
            sdir.mkdir(parents=True, exist_ok=True)
            for k, (blob, _) in sealed_out.items():
                (sdir / k).write_bytes(blob)
            (out / SEALED_DEV_BARS_MANIFEST).write_text(json.dumps(man, indent=2, sort_keys=True) + "\n",
                                                        encoding="utf-8")
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.write_text(json.dumps(doc, indent=2, sort_keys=True) + "\n", encoding="utf-8")
        return dst
    except PublicTermsLeak:
        raise
    except Exception as exc:
        raise PublicTermsLeak("MARKET_SUMMARY_FAILED:" + type(exc).__name__) from None
    finally:
        key = b""  # INF-5: rebinding only (cosmetic)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("check-tree")
    c.add_argument("root")
    c.add_argument("--profile", choices=sorted(_PROFILES), default="collection")
    c.add_argument("--forbidden-hashes", default="", help="salted identity hashes file (default $RUNNER_TEMP/%s)"
                   % FORBIDDEN_HASHES_FILE)
    d = sub.add_parser("decrypt-existing")
    d.add_argument("--zip", required=True)
    d.add_argument("--artifact-id", required=True)
    d.add_argument("--out", required=True)
    d.add_argument("--expected-recipient", default=EXPECTED_RECIPIENT)
    d.add_argument("--expected-plain-prefix", default="")
    d.add_argument("--forbidden-hashes", default="")
    ms = sub.add_parser("market-summary")
    ms.add_argument("--zip", action="append", required=True, help="artifactId=path, repeatable")
    ms.add_argument("--out", required=True)
    ms.add_argument("--ref-date", default="2024-10-31T00:00:00Z")
    ms.add_argument("--window-start", default="2024-10-01T00:00:00Z")
    ms.add_argument("--emit-dev-bars", action="store_true", help="re-seal Dev bars to the custody recipient")
    vp = sub.add_parser("verify-provenance")
    vp.add_argument("--artifact-id", required=True)
    vp.add_argument("--purpose", required=True, choices=["contract_specs", "market_summary"])
    vp.add_argument("--artifact-json", required=True)
    vp.add_argument("--run-json", required=True)
    vp.add_argument("--zip", required=True)
    vp.add_argument("--repo", required=True)
    args = ap.parse_args(argv)
    fh = lambda v: Path(v) if v else default_forbidden_hashes_path()
    if args.cmd == "check-tree":
        return check_tree(Path(args.root), args.profile, fh(args.forbidden_hashes))
    if args.cmd == "verify-provenance":
        try:
            verify_provenance(args.artifact_id, args.purpose, json.loads(Path(args.artifact_json).read_text()),
                              json.loads(Path(args.run_json).read_text()), args.repo, Path(args.zip))
        except PublicTermsLeak as exc:
            print("MXM_PROVENANCE_FAILED " + str(exc), file=sys.stderr)
            return 1
        except Exception as exc:
            print("MXM_PROVENANCE_FAILED EXCEPTION:" + type(exc).__name__, file=sys.stderr)
            return 1
        print("MXM_PROVENANCE_OK " + args.artifact_id)
        return 0
    if args.cmd == "market-summary":
        from datetime import datetime, timezone
        def ts(v):
            if not re.fullmatch(r"[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z", v):
                raise SystemExit("MXM_MARKET_SUMMARY_TIMESTAMP_INVALID")
            return int(datetime.strptime(v, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)
        zips = []
        for item in args.zip:
            aid, _, path = item.partition("=")
            if not re.fullmatch(r"[0-9]{6,20}", aid):
                raise SystemExit("MXM_MARKET_SUMMARY_ARTIFACT_ID_INVALID")
            zips.append((aid, Path(path)))
        try:
            dst = market_summary(zips, Path(args.out), ts(args.ref_date), ts(args.window_start),
                                 emit_dev_bars=args.emit_dev_bars)
        except PublicTermsLeak as exc:
            print("MXM_MARKET_SUMMARY_FAILED " + str(exc), file=sys.stderr)
            return 1
        print("MXM_MARKET_SUMMARY_OK " + dst.name)
        return 0
    try:
        files = decrypt_existing(Path(args.zip), args.artifact_id, Path(args.out), args.expected_recipient,
                                 args.expected_plain_prefix, forbidden_hashes=fh(args.forbidden_hashes))
    except PublicTermsLeak as exc:
        print("MXM_DECRYPT_EXISTING_FAILED " + str(exc), file=sys.stderr)
        return 1
    print("MXM_DECRYPT_EXISTING_OK files=%d" % len(files))
    return 0


if __name__ == "__main__":
    sys.exit(main())
