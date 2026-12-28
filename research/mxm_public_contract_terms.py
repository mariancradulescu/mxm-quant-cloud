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
import hashlib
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
    files = sorted(p for p in root.rglob("public_contract_terms.json") if p.is_file())
    stray = sorted(p for p in root.rglob("*") if p.is_file() and "public" in p.relative_to(root).parts
                   and p.name != "public_contract_terms.json")
    try:
        if stray:
            _fail("UNEXPECTED_PUBLIC_FILE")
        for p in files:
            validate_public_terms(json.loads(p.read_text(encoding="utf-8")))
    except (PublicTermsLeak, ValueError) as exc:
        for p in files + stray:
            p.unlink(missing_ok=True)
        print("MXM_PUBLIC_TERMS_GUARD_FAILED " + (str(exc) if isinstance(exc, PublicTermsLeak) else "INVALID_JSON"),
              file=sys.stderr)
        return 1
    print("MXM_PUBLIC_TERMS_GUARD_OK files=%d" % len(files))
    return 0


EXPECTED_RECIPIENT = "89ff6cd3fbc150cca22ab29ce69e912685ed708dac2fa1c6216463361a512a99"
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
    args = ap.parse_args(argv)
    if args.cmd == "check-tree":
        return check_tree(Path(args.root))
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
