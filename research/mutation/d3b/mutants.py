"""Mutant definitions for research/mxm_public_contract_terms.py (PR #1303 audit remediation).

Each mutant: (id, finding, old_text, new_text). old_text must occur at least once in the target; every occurrence
is replaced. T7-xx follow internal-audit-pr1303-a94fb7b7.md section 8, N-xx are the remediation mutants added for
61e28e77, A-06 / A-22 are the reservations of internal-audit-pr1303-61e28e77.md.
"""
TARGET = "research/mxm_public_contract_terms.py"
TEST_MODULE = "research.test_mxm_public_contract_terms"

_M = [
 ("T7-01", 'if o >= DEV_END_MS or o + HOUR_MS > DEV_END_MS:\n            _fail("DEV_BARS_OOS_TIMESTAMP")', 'if o > DEV_END_MS:\n            _fail("DEV_BARS_OOS_TIMESTAMP")'),
 ("T7-02", 'if o >= DEV_END_MS or o + HOUR_MS > DEV_END_MS:\n                            _fail("OOS_BAR_IN_SOURCE")', 'if o > DEV_END_MS:\n                            _fail("OOS_BAR_IN_SOURCE")'),
 ("T7-03", 'if o >= DEV_END_MS or o + HOUR_MS > DEV_END_MS:\n                            _fail("OOS_BAR_IN_SOURCE")', 'if False:\n                            _fail("OOS_BAR_IN_SOURCE")'),
 ("T7-04", '_fail("CONFLICTING_DUPLICATE_BAR")', 'pass'),
 ("T7-05", 'if env.get("recipient") != expected_recipient:\n                    _fail("ENVELOPE_RECIPIENT_MISMATCH")', 'pass'),
 ("T7-06", '''        if derive_recipient(key)[1] != expected_recipient:
            _fail("INSTALLED_KEY_RECIPIENT_MISMATCH")
        staged''', '''        staged'''),
 ("T7-07", 'if digest != meta.get("plainSha256"):\n                    _fail("PLAIN_SHA256_MISMATCH")', 'pass'),
 ("T7-08", 'if pinned_plain and digest != pinned_plain:\n                    _fail("PLAIN_SHA256_HARDCODED_MISMATCH")', 'pass'),
 ("T7-09", 'if stray:\n            _fail("UNEXPECTED_FILE_IN_UPLOAD_TREE")', 'pass'),
 ("T7-10", '                p.unlink(missing_ok=True)', '                pass'),
 ("T7-11", '_fail("KEY_NOT_ALLOWLISTED:symbol")', 'pass'),
 ("T7-12", 'if v in forbidden_ints:', 'if False:'),
 ("T7-13", 'if not isinstance(specs, dict) or specs.get("termsStatus") != "TERMS_CAPTURED":', 'if not isinstance(specs, dict):'),
 ("T7-14", 'if r[0] != expected_symbol or r[0] not in DEV_BARS_SYMBOLS:', 'if False:'),
 ("T7-15", 'if o + HOUR_MS < ref_ms:  # closed strictly before ref_date', 'if True:'),
 ("T7-16", '"rawBarsPublished": False,\n               "devBarsSealed"', '"rawBarsPublished": bool(emit_dev_bars),\n               "devBarsSealed"'),
 ("N-01 zip digest pin removed", 'if not _HEX64.fullmatch(str(pin.get("digest", ""))) or _sha256_file(Path(zip_path)) != pin["digest"]:', 'if False:'),
 ("N-02 unpinned id accepted", 'if pin is None:\n        _fail("ARTIFACT_NOT_PINNED")', 'if pin is None:\n        return {"runId": 0}'),
 ("N-03 purpose check removed", 'if pin.get("purpose") != purpose:', 'if False:'),
 ("N-04 API name check removed", '(art.get("name") == pin["name"], "ARTIFACT_NAME"),', '(True, "ARTIFACT_NAME"),'),
 ("N-05 API head_branch check removed", '(wr.get("head_branch") == pin["headBranch"] == "main", "ARTIFACT_HEAD_BRANCH"),', '(True, "ARTIFACT_HEAD_BRANCH"),'),
 ("N-06 run workflow path removed", '(run.get("path") == WORKFLOW_PATH, "RUN_WORKFLOW_PATH"),', '(True, "RUN_WORKFLOW_PATH"),'),
 ("N-07 fork head_repository removed", '((run.get("head_repository") or {}).get("full_name") == repo, "RUN_HEAD_REPOSITORY"),', '(True, "RUN_HEAD_REPOSITORY"),'),
 ("N-08 manifest run pin removed (decrypt)", 'if run_id != str(pin["runId"]):\n                    _fail("MANIFEST_RUN_ID_PIN_MISMATCH")\n                blob', 'blob'),
 ("N-09 check_tree except narrowed (MIN-1)", 'except Exception as exc:  # MIN-1', 'except (PublicTermsLeak, ValueError) as exc:  # MIN-1'),
 ("N-10 derive_forbidden_values empty (MIN-3)", '    return sorted(out)\n\n\ndef record_forbidden_values', '    return []\n\n\ndef record_forbidden_values'),
 ("N-11 hash scan disabled (MIN-3 tree)", '    if not hashes:\n        return\n    stack = [doc]', '    return\n    stack = [doc]'),
 ("N-12 FORBIDDEN_VALUES_UNAVAILABLE removed", 'if hashes is None:\n                    _fail("FORBIDDEN_VALUES_UNAVAILABLE")', 'pass'),
 ("N-13 bid>ask removed (MIN-4)", 'if any(v[i] > v[i + 4] for i in range(4)):', 'if False:'),
 ("N-14 strictly-increasing removed (MIN-4)", 'if prev is not None and o <= prev:', 'if False:'),
 ("N-15 hour alignment removed (MIN-4)", 'if o % HOUR_MS:', 'if False:'),
 ("N-16 OHLC consistency removed (MIN-4)", 'if sh < max(so, sc, sl) or sl > min(so, sc):', 'if False:'),
 ("N-17 unicode-digit int check reverted (P1f)", 'if not all(_ASCII_INT.fullmatch(r[i]) for i in (1, 2, 11, 12)):', 'if not all(r[i].isdigit() for i in (1, 2, 11, 12)):'),
 ("N-18 crossed source quote removed", 'if not (math.isfinite(bc) and math.isfinite(ac) and 0 < bc <= ac):', 'if False:'),
 ("N-19 sealed envelope head check removed", '    if head != b\'{"ciphertext": "\':\n        _fail("SEALED_FILE_NOT_ENVELOPE")', '    pass'),
 ("N-20 strict sealed recipient removed", 'or env.get("recipient") != expected_recipient or not _ASCII_INT', 'or not _ASCII_INT'),
 ("N-21 public-upload allowlist opened", 'r"revision\\.txt", r"SHA256SUMS",', 'r".*", r"SHA256SUMS",'),
 ("N-22 LONG_RUN removed (MIN-6)", 'or _TOKEN_WORDS.search(v) or _LONG_RUN.search(v):', 'or _TOKEN_WORDS.search(v):'),
 ("N-23 NaN NUM check removed (INF-4)", 'if type(v) is float and not math.isfinite(v):\n            _fail("NON_FINITE:" + key)', 'pass'),
 ("N-24 margin decimal finite removed", '    if not d.is_finite():\n        _fail("NON_FINITE:" + key)', '    pass'),
 ("N-25 RAW_BARS flag validator removed", 'if doc.get("rawBarsPublished") is not False:', 'if False:'),
 ("N-26 dev bars written in clear instead of sealed", 'blob = seal_new(pb, public, seal_run)', 'blob = pb'),
 ("A-06 key read before provenance pin (decrypt_existing)", '''    pin = pinned_zip_gate(artifact_id, "contract_specs", zip_path, pins)  # MAJ-1: provenance gate BEFORE any key use
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
''', '''    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
    pin = pinned_zip_gate(artifact_id, "contract_specs", zip_path, pins)  # MAJ-1: provenance gate BEFORE any key use
'''),
 ("A-06b key read before provenance pin (market_summary)", '''    pinmap = {str(a): pinned_zip_gate(a, "market_summary", zp, pins) for a, zp in zips}  # MAJ-1 gate first
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
''', '''    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key:
        _fail("CUSTODY_KEY_MISSING")
    pinmap = {str(a): pinned_zip_gate(a, "market_summary", zp, pins) for a, zp in zips}  # MAJ-1 gate first
'''),
 ("A-22 public-upload SHA256SUMS check skipped", '                _check_sha256sums(p, root)', '                pass'),
]
MUTANTS = [(m[0].split(" ")[0], m[0], m[1], m[2]) for m in _M]


# dynamicLeverageStatus (pre-(d)) mutants; 5th element = target file.
_C = "research/mxm_wave2_readonly_collect.py"
_DL = [
 ("DL-01 status forced to OK (collector rows)", 'row["dynamicLeverageTiersWire"], row["dynamicLeverageStatus"] = lev_cache[lid]', 'row["dynamicLeverageTiersWire"], row["dynamicLeverageStatus"] = lev_cache[lid][0], "OK"', _C),
 ("DL-02 status forced to OK (public build)", '        row["_st"] = st\n', '        row["_st"] = "OK"\n', TARGET),
 ("DL-03 FAILED mapped to OK (closed mapping)", '    return "FAILED_" + (code if isinstance(code, str) and code in DYN_LEV_FAIL_CODES else "UNKNOWN")', '    return "OK"', TARGET),
 ("DL-04 FAILED mapped to OK (capture exception)", '        return None, dynamic_leverage_failure_status(exc)', '        return None, "OK"', _C),
 ("DL-05 empty tiers accepted as OK", '        if not tiers:\n            return None, dynamic_leverage_failed("EMPTY")\n', '', _C),
 ("DL-06 raw error text leaked (exception)", '    return dynamic_leverage_failed("UNKNOWN")\n\n\ndef dynamic_leverage_capture', '    return "FAILED_" + str(exc)\n\n\ndef dynamic_leverage_capture', _C),
 ("DL-07 raw error text leaked (closed mapping removed)", '    return "FAILED_" + (code if isinstance(code, str) and code in DYN_LEV_FAIL_CODES else "UNKNOWN")', '    return "FAILED_" + str(code)', TARGET),
 ("DL-08 raw error text leaked (broker errorCode echoed)", '    return error_code if isinstance(error_code, str) and error_code in DYN_LEV_BROKER_CODES else "BROKER_ERROR"', '    return str(error_code)', TARGET),
 ("DL-09 completeness flag forced true", '        doc["dynamicLeverageComplete"] = complete', '        doc["dynamicLeverageComplete"] = True', TARGET),
 ("DL-10 consistency check removed", '    require_unique_symbols(doc.get("symbols") or [])  # m-6 #1308\n    _check_dynamic_leverage_consistency(doc)', '    require_unique_symbols(doc.get("symbols") or [])  # m-6 #1308', TARGET),
 ("DL-11 status enum check removed", '             "dynamicLeverageStatus": DYN_LEV_STATUSES}', '}', TARGET),
 ("DL-12 binding check removed", '        if res.leverage.leverageId != int(leverage_id):\n            raise DynamicLeverageFailure("BINDING")\n', '', _C),
 ("DL-13 tiers kept on FAILED", '        row.pop("dynamicLeverageTiers", None)\n', '        row["dynamicLeverageTiers"] = src_tiers if isinstance(src_tiers, list) else []\n', TARGET),
 ("DL-14 log marker dropped", '    print(dynamic_leverage_marker(doc), file=sys.stderr, flush=True)', '    pass', _C),
]
MUTANTS = MUTANTS + [(m[0].split(" ")[0], m[0], m[1], m[2], m[3]) for m in _DL]


# N-b1 FX freshness mutants (target: mxm_public_contract_terms.py).
_FX = [
 ("FX-01 staleness ignored", '        elif fx_age > FX_MAX_AGE_MS:\n            fx_status = "STALE"', '        elif False:\n            fx_status = "STALE"'),
 ("FX-02 stale EURUSD price kept", '            for k in FX_PRICE_FIELDS:\n                fx.pop(k, None)', '            pass'),
 ("FX-03 validator freshness check removed", '    _check_fx_freshness(doc)\n', ''),
 ("FX-04 stale only at >= instead of >", '        elif fx_age > FX_MAX_AGE_MS:', '        elif fx_age >= FX_MAX_AGE_MS:'),
]
MUTANTS = MUTANTS + [(m[0].split(" ")[0], m[0], m[1], m[2], TARGET) for m in _FX]


# AUDITOR #1306 (a96977a3) follow-up mutants: A-07/A-09/A-11/A-12 analogues + M-1, m-1, m-2, m-4, I-6, I-1 guards.
_AU = [
 ("AU-07 validator OK<=>tiers check removed", '        if st == DYN_LEV_OK and not src_tiers:\n            st = dynamic_leverage_failed("EMPTY")\n', '', TARGET),
 ("AU-07b validator tier-content check removed", '        elif st == DYN_LEV_OK and not dynamic_leverage_tiers_valid(src_tiers):\n            st = dynamic_leverage_failed("PARSE")  # m-1: degenerate tiers are never OK', '        pass', TARGET),
 ("AU-07c tier validity accepts <=0 values", 'v <= prev or lev <= 0:', 'v < prev or lev < -10**9:', TARGET),
 ("AU-09 STALE accepted with age <= threshold", '    if st != derived:\n        _fail("FX_STATUS_NOT_DERIVED")', '    if st != derived and st != "STALE":\n        _fail("FX_STATUS_NOT_DERIVED")', TARGET),
 ("AU-09b declared fxStatus trusted (not derived)", '    if st != derived:\n        _fail("FX_STATUS_NOT_DERIVED")', '    pass', TARGET),
 ("AU-09c declared fxRefAgeMs trusted", '    if age != true_age:\n        _fail("FX_AGE_MISMATCH")', '    pass', TARGET),
 ("AU-09d negative age accepted", '        if true_age < 0:\n            _fail("FX_REF_BAR_AFTER_REF_DATE")', '        pass', TARGET),
 ("AU-11 FX reference symbol not checked", '    if doc.get("fxReferenceSymbol") != FX_REFERENCE_SYMBOL:\n        _fail("FX_REFERENCE_SYMBOL_MISMATCH")', '    pass', TARGET),
 ("AU-12 counts enum keys not checked", '                if ck not in DYN_LEV_STATUSES:\n                    _fail("ENUM_VALUE:" + k)', '                pass', TARGET),
 ("AU-m2 empty-symbols claim accepted", '        if "dynamicLeverageStatusCounts" in doc or "dynamicLeverageComplete" in doc:\n            _fail("DYNAMIC_LEVERAGE_CLAIM_WITHOUT_SYMBOLS")', '        pass', TARGET),
 ("AU-m4 legacy failure labelled NOT_REQUESTED", '                st = dynamic_leverage_failed(None)  # m-4', '                st = DYN_LEV_NOT_REQUESTED  # m-4', TARGET),
 ("AU-m1b builder keeps degenerate tiers as OK", '        if st is None and src_tiers:\n            st = DYN_LEV_OK', '        if False:\n            st = DYN_LEV_OK', TARGET),
 ("AU-m1c collector accepts degenerate tiers", '        if not dynamic_leverage_tiers_valid(tiers, wire=True):', '        if False:', _C),
 ("AU-m1d collector does not sort tiers", '        tiers = sorted(tiers, key=lambda t: (type(t.get("volumeWire")) is not int, t.get("volumeWire") or 0))\n', '', _C),
 ("AU-I6 counts values skip forbidden ints", '                if cv in forbidden_ints:  # I-6', '                if False:  # I-6', TARGET),
 ("AU-I1 consumer gate ignores FX status", '    if summary_doc.get("fxStatus") != "OK" or summary_doc.get("eurUsdForConversion") is None:', '    if False:', TARGET),
 ("AU-I2 consumer gate ignores contemporaneity", 'abs(obs - ref) > FX_MAX_AGE_MS:', 'False:', TARGET),
 ("AU-m5a refDateUtc vs refDateMs not checked", '    if type(ref_ms) is int and doc.get("refDateUtc") != _iso_utc_ms(ref_ms):\n        _fail("FX_REF_DATE_UTC_MISMATCH")', '    pass', TARGET),
 ("AU-m5b EURUSD refBarOpenMs vs sigma1h_24_lastBarOpenMs not checked", '    if type(bar_ms) is int and fx.get("sigma1h_24_lastBarOpenMs") != bar_ms:\n        _fail("FX_REF_BAR_SIGMA_MISMATCH")', '    pass', TARGET),
 ("AU-X01 m-5 refDateUtc check skipped when refDateUtc missing/null", 'if type(ref_ms) is int and doc.get("refDateUtc") != _iso_utc_ms(ref_ms):', 'if type(ref_ms) is int and doc.get("refDateUtc") is not None and doc.get("refDateUtc") != _iso_utc_ms(ref_ms):', TARGET),
 ("AU-X02 m-5 sigma check skipped when sigma1h_24_lastBarOpenMs missing/null", 'if type(bar_ms) is int and fx.get("sigma1h_24_lastBarOpenMs") != bar_ms:', 'if type(bar_ms) is int and fx.get("sigma1h_24_lastBarOpenMs") is not None and fx.get("sigma1h_24_lastBarOpenMs") != bar_ms:', TARGET),
 ("AU-m6a duplicate EURUSD row accepted", '        _fail("FX_DUPLICATE_ROW")', '        pass', TARGET),
 ("AU-m6b duplicate market-summary row accepted", '    require_unique_symbols(rows, "DUPLICATE_SYMBOL_ROW")\n', '', TARGET),
 ("AU-m6c duplicate public-terms row accepted", '    require_unique_symbols(doc.get("symbols") or [])  # m-6 #1308\n', '', TARGET),
 ("AU-m6d duplicate name not checked", 'if len(set(names)) != len(names) or len(set(ids)) != len(ids):', 'if len(set(ids)) != len(ids):', TARGET),
 ("AU-m6e duplicate id not checked", 'if len(set(names)) != len(names) or len(set(ids)) != len(ids):', 'if len(set(names)) != len(names):', TARGET),
 ("AU-M1a vacuous public terms pass check_tree", 'require_nonvacuous(len(d.get("symbols") or []), "PUBLIC_TERMS_VACUOUS")', 'None', TARGET),
 ("AU-M1b vacuous market summary passes check_tree", 'require_nonvacuous(len(d.get("symbols") or []), "MARKET_SUMMARY_VACUOUS")', 'None', TARGET),
 ("AU-M1c helper accepts zero", 'if type(count) is not int or count <= 0:', 'if type(count) is not int or count < 0:', TARGET),
 ("AU-M1d helper accepts bool", 'if type(count) is not int or count <= 0:', 'if not isinstance(count, int) or count <= 0:', TARGET),
]
MUTANTS = MUTANTS + [(m[0].split(" ")[0], m[0], m[1], m[2], m[3]) for m in _AU]
_FU = [
 ('I9-01 normalization removed (casefold + separators)', '    return str(k).casefold().replace("_", "").replace("-", "").replace(" ", "")', '    return str(k)', TARGET),
 ('I9-02 casefold removed', '    return str(k).casefold().replace', '    return str(k).replace', TARGET),
 ('I9-03 substring patterns removed', '            or any(pat in n for pat in SEALED_KEY_SUBSTRINGS))', '            )', TARGET),
 ('Y05 sealed-key refusal not recursive through dicts', '                _fail("ACCOUNT_FIELD_IN_PUBLIC")\n            refuse_sealed_keys(x, extra_exact)', '                _fail("ACCOUNT_FIELD_IN_PUBLIC")\n            pass', TARGET),
 ('Y05b sealed-key refusal not recursive through lists', '    elif isinstance(v, list):\n        for x in v:\n            refuse_sealed_keys(x, extra_exact)', '    elif isinstance(v, list):\n        pass', TARGET),
 ('M10-01 D3b sealed-terms refusal removed', '    refuse_sealed_keys(doc, D3B_SEALED_TERMS_FIELDS)  # I-9 + m-10 (DIRECTOR): sealed terms never clear', '    pass', TARGET),
 ('M10-02 D3b commission fields re-allowlisted and published', '    "scheduleTimeZone": STR, "leverageId": INT,\n}', '    "scheduleTimeZone": STR, "leverageId": INT,\n    "commissionType": INT, "preciseTradingCommissionRate": INT,\n}', TARGET),
 ('M10-03 D3b swap fields re-allowlisted and published', '    "guaranteedStopLoss": BOOL, "tradingMode": INT,', '    "swapLong": NUM, "swapShort": NUM, "chargeSwapAtWeekends": BOOL, "guaranteedStopLoss": BOOL, "tradingMode": INT,', TARGET),
 ('M10-04 D3b per-symbol dynamicLeverageStatus re-published', '        row.pop("dynamicLeverageStatus", None)\n', '        row["dynamicLeverageStatus"] = st\n', TARGET),
]
MUTANTS = MUTANTS + [(m[0].split(" ")[0], m[0], m[1], m[2], m[3]) for m in _FU]

# m-14 (AUDITOR delta #1317 f2ea3e70): D3b public leverageId is a per-run ordinal 1..k; raw ID SEALED.
# DIRECTOR MC-97: ordinal ordered by the minimum symbolId of each leverage group.
_M14 = [
 ('M14-01 D3b raw leverageId published (ordinal mapping removed)', '        if type(lid) is int:\n            row["leverageId"] = ordinals[lid]\n', '        if False:\n            row["leverageId"] = ordinals[lid]\n', TARGET),
 ('M14-02 D3b validator ordinal check removed', '    _check_leverage_ordinals(doc)  # m-14\n', '    pass  # m-14\n', TARGET),
 ('M14-03 D3b ordinals by first appearance instead of min symbolId of the group', '    order = sorted(mins, key=lambda lid: mins[lid])\n', '    order = list(mins)\n', TARGET),
 ('M14-04 O2 D3b raw leverageId published only when small (<= 1000)', '            row["leverageId"] = ordinals[lid]\n', '            row["leverageId"] = lid if lid <= 1000 else ordinals[lid]\n', TARGET),
 ('M14-05 D3b ordinal check accepts any contiguous ascending range (shifted)', '    if distinct != set(range(1, len(distinct) + 1)):\n        _fail("LEVERAGE_ID_NOT_PER_RUN_ORDINAL")', '    if distinct and distinct != set(range(min(distinct), min(distinct) + len(distinct))):\n        _fail("LEVERAGE_ID_NOT_PER_RUN_ORDINAL")', TARGET),
 ('M14-06 D3b legacy failed_lids compared against ordinals instead of raw ids', '    failed_lids = {e.get("leverageId") for e in specs.get("dynamicLeverageCaptureErrors") or [] if isinstance(e, dict)}\n', '    failed_lids = {leverage_ordinal_map(specs.get("symbols") or []).get(e.get("leverageId"), e.get("leverageId")) for e in specs.get("dynamicLeverageCaptureErrors") or [] if isinstance(e, dict)}\n', TARGET),
 ('M12-5 D3b ordinals ordered by ascending raw leverageId instead of min symbolId', '    order = sorted(mins, key=lambda lid: mins[lid])\n', '    order = sorted(mins)\n', TARGET),
]
MUTANTS = MUTANTS + [(m[0].split(" ")[0], m[0], m[1], m[2], m[3]) for m in _M14]
