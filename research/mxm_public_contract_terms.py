#!/usr/bin/env python3
"""MXM D3b - PUBLIC broker contract terms (lanes D3b_public_contract_terms = collect_clear_terms,
D3b_decrypt_existing = decrypt_existing) (Dev, read-only, allowlist-only clear output).

Lane D3b_public_contract_terms of .github/workflows/mxm-broker-readonly-collection.yml reuses the
existing read-only Open API connection (ProtoOASymbolsListReq, ProtoOASymbolByIdReq, ProtoOAAssetListReq,
ProtoOATraderReq, ProtoOAExpectedMarginReq(minVolume), ProtoOAGetDynamicLeverageByIDReq - all already in
research.guard.ALLOWED). Everything the collector captures stays in the unchanged sealed envelope; this
module only derives ONE clear file, public/public_contract_terms.json, built field-by-field from an
explicit allowlist (never by copying/denylisting). Contract terms are broker-wide public contract data.

Leak guard (fail closed, used both by the collector before writing and as a standalone CLI check in the
workflow before upload):
  1. structural: every key at every path must belong to the allowlisted schema below (unknown key -> fail);
  2. type: every leaf must have the declared scalar type (no free-form objects);
  3. values: every string must match a conservative character class and length, and must not look like a
     token/secret (JWT-like, long base64/hex/alnum runs);
  4. identity: no value may equal or contain any runtime-forbidden value (ctidTraderAccountId, trader login,
     account ids) passed by the collector; integers equal to a forbidden id fail.
Excluded by construction: ctidTraderAccountId, traderLogin, balance, brokerName, depositAssetId, tokens,
client id/secret, registration timestamps, any account identifier or account-level leverage.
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
    "commission": INT, "commissionType": INT, "preciseTradingCommissionRate": INT,
    "minCommission": INT, "minCommissionType": INT, "preciseMinCommission": INT, "minCommissionAsset": STR,
    "pnlConversionFeeRate": INT,
    "swapLong": NUM, "swapShort": NUM, "swapCalculationType": INT, "swapRollover3Days": INT,
    "swapPeriod": INT, "swapTime": INT, "skipSWAPPeriods": INT, "chargeSwapAtWeekends": BOOL,
    "rolloverCommission": INT, "rolloverCommission3Days": INT, "skipRolloverDays": INT,
    "slDistance": INT, "tpDistance": INT, "gslDistance": INT, "gslCharge": INT, "distanceSetIn": INT,
    "guaranteedStopLoss": BOOL, "tradingMode": INT, "enableShortSelling": BOOL, "measurementUnits": STR,
    "scheduleTimeZone": STR, "leverageId": INT,
}
# Derived / joined per-symbol fields (not raw ProtoOASymbol scalars).
EXTRA_SYMBOL_FIELDS = {
    "symbolName": STR, "symbolId": INT, "baseAsset": STR, "quoteAsset": STR, "status": STR,
    "minVolumeUnits": STR, "stepVolumeUnits": STR, "maxVolumeUnits": STR, "lotUnits": STR,
}
SCHEDULE_FIELDS = {"startSecond": INT, "endSecond": INT}                     # ProtoOAInterval
HOLIDAY_FIELDS = {"holidayId": INT, "name": STR, "scheduleTimeZone": STR,    # ProtoOAHoliday
                  "holidayDate": INT, "isRecurring": BOOL, "startSecond": INT, "endSecond": INT}
TIER_FIELDS = {"volume": INT, "leverage": INT}                               # ProtoOADynamicLeverageTier
MARGIN_FIELDS = {"buyMargin": STR, "sellMargin": STR}                        # ProtoOAExpectedMargin (money-scaled)
LIST_FIELDS = {"schedule": SCHEDULE_FIELDS, "holidays": HOLIDAY_FIELDS, "dynamicLeverageTiers": TIER_FIELDS}
OBJ_FIELDS = {"expectedMarginAtMinVolume": MARGIN_FIELDS}
TOP_FIELDS = {"schema": STR, "observedAtUtc": STR, "observedAtMs": INT, "termsStatus": STR,
              "marginAsset": STR, "volumeUnits": STR, "dynamicLeverageTierSemantics": STR,
              "readOnly": BOOL, "orders": INT, "symbols": "symbols", "origin": STR,
              "sourceArtifactId": INT, "sourceRunId": INT}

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
VOLUME_UNITS = "cTrader wire volumes are cents of units; fields ending in Units are converted units"
TIER_SEMANTICS = ("ProtoOADynamicLeverageTier wire values as sent by the server (volume = tier upper bound, "
                  "leverage = applied leverage); not converted")


class PublicTermsLeak(Exception):
    """Raised with a public, non-sensitive code; the offending value is never included."""


def _fail(code: str):
    raise PublicTermsLeak(code)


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
    elif kind == STR:
        if not isinstance(v, str):
            _fail("TYPE:" + key)
        pat = _SAFE_DESC if key in _DESCRIPTIVE_KEYS else _SAFE_STR
        if not pat.fullmatch(v):
            _fail("UNSAFE_STRING:" + key)
        if key not in _DESCRIPTIVE_KEYS:
            if any(p.search(v) for p in _TOKENISH) or _TOKEN_WORDS.search(v):
                _fail("TOKEN_LIKE_STRING:" + key)
        for f in forbidden_strs:
            if f and f in v:
                _fail("FORBIDDEN_IDENTITY_VALUE:" + key)
    else:
        _fail("SCHEMA:" + key)


def validate_public_terms(doc, forbidden_values=()) -> None:
    """Fail closed (PublicTermsLeak) unless doc strictly matches the allowlisted schema and leak rules."""
    forbidden_ints = {int(x) for x in forbidden_values if str(x).isdigit()}
    forbidden_strs = {str(x) for x in forbidden_values if str(x)}
    if not isinstance(doc, dict):
        _fail("NOT_OBJECT")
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
                                Decimal(iv)  # margins must be plain decimal strings
                    else:
                        _fail("KEY_NOT_ALLOWLISTED:symbol")
        else:
            _check_scalar(TOP_FIELDS[k], v, k, forbidden_ints, forbidden_strs)


def build_public_terms(specs: dict) -> dict:
    """Build the clear document field-by-field from the allowlist (never copies unknown keys)."""
    acct = specs.get("account") or {}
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
        rows.append(row)
    doc = {"schema": PUBLIC_TERMS_SCHEMA, "observedAtUtc": specs.get("observedAtUtc"),
           "observedAtMs": specs.get("observedAtMs"), "termsStatus": specs.get("termsStatus"),
           "marginAsset": acct.get("depositAsset"), "volumeUnits": VOLUME_UNITS,
           "dynamicLeverageTierSemantics": TIER_SEMANTICS, "readOnly": True, "orders": 0, "symbols": rows}
    return doc


def check_tree(root: Path) -> int:
    """CLI/workflow guard: validate every public terms file under root; on ANY failure delete them all."""
    names = ("public_contract_terms.json", "public_market_summary.json")
    ok = lambda n: n in names or bool(_DEV_BARS_FILE.fullmatch(n))
    files = sorted(p for p in root.rglob("*") if p.is_file() and ok(p.name))
    stray = sorted(p for p in root.rglob("*") if p.is_file() and "public" in p.relative_to(root).parts
                   and not ok(p.name))
    try:
        if stray:
            _fail("UNEXPECTED_PUBLIC_FILE")
        for p in files:
            m = _DEV_BARS_FILE.fullmatch(p.name)
            if m:
                validate_dev_bars_csv(p.read_text(encoding="utf-8"), m.group(1))
                continue
            d = json.loads(p.read_text(encoding="utf-8"))
            (validate_market_summary if p.name == "public_market_summary.json" else validate_public_terms)(d)
    except (PublicTermsLeak, ValueError) as exc:
        for p in files + stray:
            p.unlink(missing_ok=True)
        print("MXM_PUBLIC_TERMS_GUARD_FAILED " + (str(exc) if isinstance(exc, PublicTermsLeak) else "INVALID_JSON"),
              file=sys.stderr)
        return 1
    print("MXM_PUBLIC_TERMS_GUARD_OK files=%d" % len(files))
    return 0


EXPECTED_RECIPIENT = "89ff6cd3fbc150cca22ab29ce69e912685ed708dac2fa1c6216463361a512a99"
# Hardcoded expected plaintext digests (fail closed on mismatch). 17854659082 = run 51803212634 contract_specs.json
# (8743 B, SOLUSD/XRPUSD/ADAUSD/DOGEUSD), confirmed read-only by QUANT from the public manifest.
EXPECTED_PLAIN_SHA256 = {"17854659082": "1e7c3c275c193cc007e95ddec9e2728f849d190c4e1cd89729bfa0697b650b6f"}
_SEALED_SPECS = re.compile(r"^((?:chunk-[0-9]{3}/)?)sealed/contract_specs\.json\.sealed$")


def decrypt_existing(zip_path: Path, artifact_id: str, out: Path, expected_recipient: str = EXPECTED_RECIPIENT,
                     expected_plain_prefix: str = "") -> list:
    """Decrypt ONLY sealed contract_specs.json of an existing collection artifact (in memory) and publish the
    allowlisted clear terms. Fail closed on: recipient fingerprint (envelope AND installed key) != expected,
    envelope domain/run binding, sealedSha256 / plainSha256 mismatch, expected plainSha256 prefix mismatch,
    terms not TERMS_CAPTURED, any leak-guard violation. Plaintext is never written; the archive is untouched."""
    from research.custody import unseal_new
    from research.custody_new import derive_recipient
    if not re.fullmatch(r"[0-9]{6,20}", artifact_id):
        _fail("ARTIFACT_ID_INVALID")
    if not re.fullmatch(r"[0-9a-f]{64}", expected_recipient):
        _fail("EXPECTED_RECIPIENT_INVALID")
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
    try:
        if derive_recipient(key)[1] != expected_recipient:
            _fail("INSTALLED_KEY_RECIPIENT_MISMATCH")
        written = []
        with zipfile.ZipFile(zip_path) as z:
            names = z.namelist()
            sealed = [(n, _SEALED_SPECS.match(n).group(1)) for n in names if _SEALED_SPECS.match(n)]
            if not sealed:
                _fail("NO_SEALED_CONTRACT_SPECS")
            for name, prefix in sealed:
                manifest = json.loads(z.read(prefix + "manifest.json"))
                meta = (manifest.get("files") or {}).get("contract_specs.json") or {}
                blob = z.read(name)
                if hashlib.sha256(blob).hexdigest() != meta.get("sealedSha256"):
                    _fail("SEALED_SHA256_MISMATCH")
                env = json.loads(blob)
                run_id = str(manifest.get("runId") or "")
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
                if artifact_id in EXPECTED_PLAIN_SHA256 and digest != EXPECTED_PLAIN_SHA256[artifact_id]:
                    _fail("PLAIN_SHA256_HARDCODED_MISMATCH")
                specs = json.loads(plain)
                del plain
                if specs.get("termsStatus") != "TERMS_CAPTURED":
                    _fail("TERMS_NOT_CAPTURED")
                doc = build_public_terms(specs)
                doc.update({"origin": "DECRYPTED_EXISTING_SEALED_CONTRACT_SPECS",
                            "sourceArtifactId": int(artifact_id), "sourceRunId": int(run_id)})
                validate_public_terms(doc)
                dst = out / ("artifact-" + artifact_id) / (prefix or "chunk-000/") / PUBLIC_TERMS_FILE
                dst.parent.mkdir(parents=True, exist_ok=True)
                dst.write_text(json.dumps(doc, indent=2, sort_keys=True) + "\n", encoding="utf-8")
                written.append(dst)
        return written
    except PublicTermsLeak:
        raise
    except Exception as exc:  # never echo exception details (could carry key material)
        raise PublicTermsLeak("DECRYPT_EXISTING_FAILED:" + type(exc).__name__) from None
    finally:
        key = b""


# ----------------------------------------------------------------------------- (c) market_summary
MARKET_SUMMARY_SCHEMA = "mxm.broker.public-market-summary.v1"
MARKET_SUMMARY_FILE = "public/public_market_summary.json"
MARKET_SUMMARY_SYMBOLS = ("SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD", "EURUSD")
DEV_END_MS = 1_759_276_800_000          # 2025-10-01T00:00:00Z: nothing at/after this instant is ever read (no OOS)
HOUR_MS = 3_600_000
_SEALED_BARS = re.compile(r"^((?:chunk-[0-9]{3}/)?)sealed/bars__([A-Za-z0-9._-]{1,24})-H1\.csv\.sealed$")
DEV_BARS_SYMBOLS = ("SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD")
DEV_BARS_HEADER = ["symbolName", "symbolId", "openTimeMs", "bid_o", "bid_h", "bid_l", "bid_c",
                   "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"]
_DEV_BARS_FILE = re.compile(r"^public_dev_bars__(SOLUSD|XRPUSD|ADAUSD|DOGEUSD)-H1\.csv$")
_SYMBOL_NAME = re.compile(r"^[A-Za-z0-9._-]{1,24}$")


def validate_dev_bars_csv(text: str, expected_symbol: str) -> int:
    """Allowlist lint for clear Dev bars: exact header, typed cells, allowed symbol, Dev window only."""
    rows = list(csv.reader(io.StringIO(text)))
    if not rows or rows[0] != DEV_BARS_HEADER:
        _fail("DEV_BARS_HEADER_NOT_ALLOWLISTED")
    for r in rows[1:]:
        if len(r) != len(DEV_BARS_HEADER):
            _fail("DEV_BARS_ROW_SHAPE")
        if r[0] != expected_symbol or r[0] not in DEV_BARS_SYMBOLS:
            _fail("DEV_BARS_SYMBOL_NOT_ALLOWED")
        if not (r[1].isdigit() and r[2].isdigit() and r[11].isdigit() and r[12].isdigit()):
            _fail("DEV_BARS_INT_FIELD")
        if int(r[2]) >= DEV_END_MS:
            _fail("DEV_BARS_OOS_TIMESTAMP")
        for x in r[3:11]:
            v = float(x)
            if not math.isfinite(v) or v <= 0:
                _fail("DEV_BARS_PRICE_FIELD")
    return len(rows) - 1


SUMMARY_TOP = {"schema": STR, "refDateUtc": STR, "refDateMs": INT, "window30dStartUtc": STR, "readOnly": BOOL,
               "orders": INT, "rawBarsPublished": BOOL, "closeRule": STR, "sigmaRule": STR, "priceRule": STR,
               "sourceArtifactIds": "ints", "symbols": "summary"}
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
        else:
            if k in ("closeRule", "sigmaRule", "priceRule"):
                if not isinstance(v, str) or not _SAFE_DESC.fullmatch(v):
                    _fail("UNSAFE_STRING:" + k)
            else:
                _check_scalar(kind, v, k, set(), set())


def market_summary(zips, out: Path, ref_ms: int, window_start_ms: int, expected_recipient: str = EXPECTED_RECIPIENT,
                   emit_dev_bars: bool = False):
    """Decrypt Dev H1 bars in memory and publish ONLY per-symbol aggregates (never raw bars, never >= 2025-10-01)."""
    from research.custody import unseal_new
    from research.custody_new import derive_recipient
    if not (window_start_ms < ref_ms <= DEV_END_MS):
        _fail("REF_DATE_OUTSIDE_DEV")
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
    bars = {s: {} for s in MARKET_SUMMARY_SYMBOLS}
    raw = {s: {} for s in DEV_BARS_SYMBOLS}
    sym_ids = {}
    try:
        if derive_recipient(key)[1] != expected_recipient:
            _fail("INSTALLED_KEY_RECIPIENT_MISMATCH")
        for artifact_id, zip_path in zips:
            with zipfile.ZipFile(zip_path) as z:
                for name in z.namelist():
                    m = _SEALED_BARS.match(name)
                    if not m or m.group(2) not in bars:
                        continue
                    prefix, sym = m.group(1), m.group(2)
                    manifest = json.loads(z.read(prefix + "manifest.json"))
                    meta = (manifest.get("files") or {}).get("bars/%s-H1.csv" % sym) or {}
                    blob = z.read(name)
                    if hashlib.sha256(blob).hexdigest() != meta.get("sealedSha256"):
                        _fail("SEALED_SHA256_MISMATCH")
                    env = json.loads(blob)
                    run_id = str(manifest.get("runId") or "")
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
        from datetime import datetime, timezone
        iso = lambda ms: datetime.fromtimestamp(ms / 1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        doc = {"schema": MARKET_SUMMARY_SCHEMA, "refDateUtc": iso(ref_ms), "refDateMs": ref_ms,
               "window30dStartUtc": iso(window_start_ms), "readOnly": True, "orders": 0, "rawBarsPublished": False,
               "closeRule": "last H1 bar with close time strictly before refDate; mid = (bid_c + ask_c) / 2",
               "sigmaRule": ("sample stdev (n-1) of H1 bar-to-bar log returns of mid close; sigma1h_24 = last 24 "
                             "returns (25 bars), Core CausalPistaBSignalEngine.Sigma B2ShortVolBars = 24; sigma1h_30d "
                             "= all bars from window30dStart closing before refDate"),
               "priceRule": "Dev window only; bars closing after 2025-10-01T00:00:00Z are never read",
               "sourceArtifactIds": [int(a) for a, _ in zips], "symbols": rows}
        validate_market_summary(doc)
        dst = out / MARKET_SUMMARY_FILE
        dst.parent.mkdir(parents=True, exist_ok=True)
        if emit_dev_bars:
            for sym in DEV_BARS_SYMBOLS:
                if not raw[sym]:
                    continue
                buf = io.StringIO()
                wr = csv.writer(buf, lineterminator="\n")
                wr.writerow(DEV_BARS_HEADER)
                for o in sorted(raw[sym]):
                    wr.writerow([sym, sym_ids.get(sym, 0), o, *raw[sym][o]])
                text = buf.getvalue()
                validate_dev_bars_csv(text, sym)
                (dst.parent / ("public_dev_bars__%s-H1.csv" % sym)).write_text(text, encoding="utf-8")
        dst.write_text(json.dumps(doc, indent=2, sort_keys=True) + "\n", encoding="utf-8")
        return dst
    except PublicTermsLeak:
        raise
    except Exception as exc:
        raise PublicTermsLeak("MARKET_SUMMARY_FAILED:" + type(exc).__name__) from None
    finally:
        key = b""


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("check-tree")
    c.add_argument("root")
    d = sub.add_parser("decrypt-existing")
    d.add_argument("--zip", required=True)
    d.add_argument("--artifact-id", required=True)
    d.add_argument("--out", required=True)
    d.add_argument("--expected-recipient", default=EXPECTED_RECIPIENT)
    d.add_argument("--expected-plain-prefix", default="")
    ms = sub.add_parser("market-summary")
    ms.add_argument("--zip", action="append", required=True, help="artifactId=path, repeatable")
    ms.add_argument("--out", required=True)
    ms.add_argument("--ref-date", default="2024-10-31T00:00:00Z")
    ms.add_argument("--window-start", default="2024-10-01T00:00:00Z")
    ms.add_argument("--emit-dev-bars", action="store_true")
    args = ap.parse_args(argv)
    if args.cmd == "check-tree":
        return check_tree(Path(args.root))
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
                                 args.expected_plain_prefix)
    except PublicTermsLeak as exc:
        print("MXM_DECRYPT_EXISTING_FAILED " + str(exc), file=sys.stderr)
        return 1
    print("MXM_DECRYPT_EXISTING_OK files=%d" % len(files))
    return 0


if __name__ == "__main__":
    sys.exit(main())
