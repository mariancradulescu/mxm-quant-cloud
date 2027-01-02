"""Spec 6.5 leak guard: whitelist schema, banned keys, sizes, record counts, types, suppression, tree. Exit 16.
Spec 7.3 exit 15 (structural validation) and exit 17 (configuration missing in output) are raised by validate()."""
from __future__ import annotations

import json
import math
import re
from pathlib import Path

from research.r1_signal import constants as K
from research.r1_signal.errors import fail

FORBIDDEN_KEYS = frozenset({"bars", "ticks", "rows", "series", "timeline", "timestamps", "openMs", "closeMs", "time", "ts",
                            "bid", "ask", "prices", "returns", "signals", "icSeries", "pairs", "trades", "min", "max",
                            "p01", "p99"})
MAX_AGG_BYTES = 4 * 1024 * 1024
MAX_RECEIPT_BYTES = 64 * 1024
MAX_TREE_BYTES = 5 * 1024 * 1024
MAX_LIST = 2052
MAX_TIME_LABEL_LIST = 10
# Top-level record lists bounded by the exact RECORD_COUNT rule (folds_max / cells_max = |SYMBOLS| x fold-level ids),
# not by the generic MAX_LIST: a FINAL run over all 38 symbols legitimately has > 2052 cells. Every other list keeps MAX_LIST.
COUNT_GOVERNED_LISTS = ("$.foldRecords", "$.cellRecords")
MAX_INT = 10 ** 12
H_LABELS = ("H4", "H8", "D1")
ALLOWED_DATES = frozenset(K.WINDOW_LABELS + ("2024-08-27",))
TREE_FILES = frozenset({"revision.txt", "SHA256SUMS", "public/r1_signal_aggregates.json", "public/r1_receipt.json"})
_DATE = re.compile(r"\d{4}-\d{2}-\d{2}")
_OPAQUE = re.compile(r"[A-Za-z0-9+/=_\-]{24,}")
_TOKEN_WORDS = re.compile(r"(?i)(token|secret|password|bearer|ctid|login|account|private)")
_HEX = re.compile(r"^(?:[0-9a-f]{40}|[0-9a-f]{64})$")
_SAFE = re.compile(r"^[A-Za-z0-9 ._:+\-]{0,80}$")
_FOLD_LIKE = re.compile(r"^\d{4}-\d{2}")

# ---- whitelist (spec 5.2-5.5 + declared extra keys) ----
COMPONENT = ("p10", "p50", "p90", "n", "status")
COST_KEYS = {"symbol": None, "H": None, "spreadBps": COMPONENT, "commissionBps": COMPONENT, "slippageBps": COMPONENT,
             "swapSignedBps": {"long": COMPONENT, "short": COMPONENT}, "cRoundTripBps": ("p50", "n", "status")}
FOLD_KEYS = ("configId", "fold", "icSpearmanMeanTest", "nSectionsTest", "icTrain", "nSectionsTrain", "icRealized", "status")
CELL_KEYS = ("configId", "symbol", "H", "n", "icPooledSymbol", "status")
MONETIZABLE_KEYS = ("grossBps", "grossEur", "spreadBps", "commissionBps", "slippageBps", "swapSignedBps", "netBps", "netEur",
                    "netEurBoot95Low", "cyclesPerWeek", "weeksGe21", "eligibleWeeks", "sharePositiveWeeks",
                    "sharePositiveMonths", "nTrades", "status", "netBpsBoot95Low", "eurStatus", "commissionStatus", "swapStatus")
MONETIZABLE_SPEC = {**dict.fromkeys(MONETIZABLE_KEYS), "netScope": None, "netMissingComponents": [None]}   # netBps partial
SHRINK_CLASS = {"betaHat": None, "seHac": None, "n": None, "status": None,
                "K1": ("beta", "rhoK"), "K2": ("beta", "rhoK"), "K3": ("beta", "rhoK"), "K4": ("beta", "rhoK")}
CONFIG_KEYS = {k: None for k in (
    "configId", "family", "H", "status", "icRealized", "icBoot95Low", "icBoot95High", "icBoot80Low", "icBoot80High",
    "pOneSided", "qBh", "bhPass", "tNeweyWest", "icNet", "icNetBoot95Low", "icPooled", "pFavGross", "pFavGrossWilson95Low",
    "pFavGrossWilson95High", "pFavNet", "pFavNetWilson95Low", "pFavNetWilson95High", "pFavN", "pFavStatus",
    "foldsPositive", "nSectionsTotal", "icTrainMean", "rhoObs", "rhoObsBoot95Low", "rhoObsBoot95High", "overfitRisk",
    "icCoreEquivalent", "nCoreEquivalent", "wave", "verdictWindow")}
CONFIG_KEYS.update({"shrinkage": {c: SHRINK_CLASS for c in K.CLASSES},
                    "controls": ("c1PlaceboMean", "c1Pass", "c2LookaheadPass", "c3ShiftedIc"),
                    "monetizable": MONETIZABLE_SPEC})
# Amendment A1: H9 records + disjoint/overlap window blocks (descriptive blocks carry NO power / threshold / minN fields)
MONTH = ("month", "ic", "n", "status")
WIN_DESC = {**dict.fromkeys(("role", "status", "icMean", "icBoot95Low", "icBoot95High", "pOneSided", "seBootstrap",
                             "nTimestamps", "medianSymbols", "icNet", "pFavGross", "pFavN", "pFavStatus")), "months": [MONTH]}
WIN_CONF = {**WIN_DESC, "power": None, "thresholdIc": None, "minNMet": None}
CONFIG_KEYS["windowSplit"] = {"disjoint": WIN_DESC, "overlap": WIN_DESC}
H9_KEYS = {**dict.fromkeys(("configId", "family", "H", "status", "mirrorOf", "pSource", "pOneSided", "qBh", "bhPass", "wave",
                            "verdictWindow")),
           "disjoint": WIN_CONF, "overlap": WIN_DESC, "shrinkage": {c: SHRINK_CLASS for c in K.CLASSES},
           "controls": ("c1PlaceboMean", "c1Pass", "c2LookaheadPass", "c3ShiftedIc")}
# A2-1 (H11/H12/H14): computed on the disjoint window; same window blocks as H9, signal basis instead of a mirror
A2D_KEYS = {**dict.fromkeys(("configId", "family", "H", "status", "signalBasis", "pSource", "pOneSided", "qBh", "bhPass",
                             "wave", "verdictWindow")),
            "disjoint": WIN_CONF, "overlap": WIN_DESC, "controls": ("c1PlaceboMean", "c1Pass", "c2LookaheadPass", "c3ShiftedIc")}
A2D_BASIS = {"H11": "H9_XS24_x_VREG", "H12": "H3_L48_x_ER72", "H14": "LEADLAG_POOLED"}
# A2-2 (H10/H13): computed on the full walk-forward test months (10 folds); ONE confirmatory block, no descriptive block
A2W_KEYS = {**dict.fromkeys(("configId", "family", "H", "status", "signalBasis", "pSource", "pOneSided", "qBh", "bhPass",
                             "wave", "verdictWindow")),
            "walkForward": WIN_CONF, "controls": ("c1PlaceboMean", "c1Pass", "c2LookaheadPass", "c3ShiftedIc")}
A2W_BASIS = {"H10.EWMA": "EWMA_VOL_DIC", "H10.HAR": "HAR_VOL_DIC", "H13.RAN": "SESSION_POOLED", "H13.OPEN": "SESSION_POOLED",
             "H13.ROLL": "ROLLOVER_XS"}
# A4 catalog (separate layer): 25 records in SCHEMA section 8 order; stage 2 (CONF) and outcomes only in a catalog-final run
CAT_BLOCK = ("window", "status", "icMean", "icBoot95Low", "icBoot95High", "pOneSided", "seBootstrap", "nTimestamps",
             "medianSymbols")
CAT_KEYS = {**dict.fromkeys(("configId", "family", "H", "wave", "status", "stage1Window", "outcome")),
            "stage1": CAT_BLOCK, "stage2": "CAT_STAGE2_OR_NULL", "controls": ("c1PlaceboMean", "c1Pass", "c2LookaheadPass")}
CAT_STAGE2 = CAT_BLOCK + ("qBh", "sameSign", "icStatisticalPass", "monetizationStatus")
CAT_PLACEHOLDER_KEYS = ("configId", "family", "H", "wave", "status")
# M-1: H17 (descriptive, theta = mean NET per event) and H22 (nested walk-forward report) record variants
H17_BLOCK = {**dict.fromkeys(("window", "status", "nEvents", "nCensored", "censoredShare", "thetaNetBps", "thetaBoot95Low",
                              "pOneSided", "seBootstrap", "ratioR", "mfeMeanBps", "maeMeanBps", "brutMeanBps", "spreadMeanBps",
                              "slippageBps", "holdMedianH", "cyclesPerWeekMedian", "cyclesPerWeekP10", "weeksGe21",
                              "weeksInWindow", "commissionStatus", "swapStatus", "netScope")), "netMissingComponents": [None]}
H17_KEYS = {**dict.fromkeys(("configId", "family", "H", "wave", "status", "stage1Window", "outcome")),
            "stage1": H17_BLOCK, "stage2": "CAT_STAGE2_OR_NULL", "controls": ("c1PlaceboMean", "c1Pass", "c2LookaheadPass"),
            "descriptive": "H17_DESC_OR_NULL"}
H17_DESC = {"DISC": H17_BLOCK, "CONF": H17_BLOCK}
H22_NESTED = {**dict.fromkeys(("icTrainMean", "icRealMean", "rhoObs", "overfitRisk", "foldsWithModel")),
              "lambdaMultByFold": "LIST_OR_NULL"}
CAT_OUTCOMES = ("DESCRIPTIVE_ONLY", "FAMILY_NOT_ADMITTED", "ADMITTED_NOT_SURVIVOR", "SURVIVOR_DISCOVERED_UNCONFIRMED",
                "SURVIVOR_STAGE2_PASS", "SURVIVOR_STAGE2_FAIL", "SURVIVOR_STAGE2_IC_FAIL",
                "SURVIVOR_STAGE2_IC_PASS_MONETIZATION_PENDING")
CAT_FAMILIES = tuple(h for h, _, _ in K.CATALOG)
CATALOG_SPEC = {"layer": None, "n": None, "q": None, "wavesEvaluated": [None], "final": None,
                "familyP": dict.fromkeys(CAT_FAMILIES), "familyQ": dict.fromkeys(CAT_FAMILIES), "admitted": [None],
                "records": ["CATALOG_RECORD"]}
# A2/A3: an id outside this run's wave (interim p = 1, no values, no verdict)
PLACEHOLDER_KEYS = ("configId", "family", "H", "wave", "status", "pOneSided", "qBh", "bhPass", "verdictWindow")
CONFIG_OPTIONAL = frozenset({"icCoreEquivalent", "nCoreEquivalent", "windowSplit"})
ALLOWED_AMENDMENT_PATHS = frozenset(Path(p).name for p in (K.PREREG_A1_PATH, K.PREREG_A2_PATH, K.PREREG_A3_PATH, K.CONFIG_A1_PATH,
                                                            K.CONFIG_A2_PATH, K.CONFIG_A3_PATH, K.CONFIG_SCHEMA_NOTE_PATH,
                                                            K.PREREG_MANIFEST_PATH, K.PREREG_A4_PATH, K.CONFIG_A4_PATH))
COUNTER_KEYS = ("oos_rows_seen", "oos_rows_dropped_at_load", "s5_lookback_rows_used", "s5_targets_evaluated",
                "targets_missing_oos_boundary", "sections_skipped_lt8", "invalid_bars_excluded", "pre_window_rows_dropped")
ACCEPTANCE_CHECKS = ("preregShaMatch", "configShaMatch", "inputPinsVerified", "oosZero", "s5LookbackOnly", "oosRunAbsent",
                     "configsAll", "folds10", "bhInterimNoVerdict", "controlsPass", "leakGuardPass", "determinismPass",
                     "runtimeWithinLimit", "sizeWithinLimit", "pendingNeverUnknown", "gitHeadRecorded",
                     # Amendment A1
                     "a1H9MirrorNegation", "a1VerdictInputsDisjoint", "a1SePowerPublished",
                     # Amendments A2 + A3
                     "wavesFixed", "contaminatedDisjointOnly",
                     # Amendment A4 (catalog, separate layer)
                     "catalogSeparate",
                     # R0 run 53094501920 follow-up: session-limited horizons declared per symbol
                     "targetCoverageDeclared")
TOP = {
    "schema": None, "schemaVersion": None, "preregSha256": None, "configSha256": None,
    "amendments": [("path", "sha256")],
    "window": ("from", "until", "s5LookbackFrom", "untilExclusive"),
    "provenance": {**dict.fromkeys(("coreFormulaSourceSha256", "gitHeadCommit", "codeFilesDigest", "inputsDigest",
                                    "barParityStatus", "pinNegativeControl", "inputsVerified", "oosRunAbsent")),
                   "inputRunIds": [None]},
    "runtime": ("evaluationSeconds", "limitSeconds"),
    "counters": {**{k: None for k in COUNTER_KEYS}, "perSymbol": "SYMBOL_MAP"},
    "bh": {"m": None, "q": None, "runKind": None, "final": None, "wavesEvaluated": [None]},
    "configRecords": ["CONFIG_RECORD"], "foldRecords": [FOLD_KEYS], "cellRecords": [CELL_KEYS], "costCells": [COST_KEYS],
    "catalog": CATALOG_SPEC,
    "targetCoverage": "TARGET_COVERAGE",
    "acceptance": {"checks": ACCEPTANCE_CHECKS, "pass": None},
    "determinism": {"pass": None, "subset": [None], "subsetSha256Run1": None, "subsetSha256Run2": None},
}
PER_SYMBOL = ("barsUsed", "invalidBarsExcluded")
TARGET_COVERAGE_ROW = {**{h: ("gridTimes", "anchors", "targetsOk") for h in H_LABELS}, "sessionLimitedH": [None]}
RECEIPT_KEYS = ("schema", "aggregatesSha256", "preregSha256", "configSha256", "amendments", "inputs", "codeVersion",
                "coreFormulaSourceSha256", "barParityStatus", "oos_rows_seen", "oos_rows_dropped_at_load",
                "s5_targets_evaluated", "configurationsPresent", "leakGuard", "determinism", "exposureLogSha256",
                "acceptancePass")
HEX_KEY = re.compile(r"(Sha256|Digest|Commit|^sha256|^digest|^gitHeadCommit)")
# value-carrying keys that must be null when the record's status is not OK (suppression rule 6.5.6)
COUNT_KEYS = frozenset({"configId", "fold", "symbol", "H", "family", "status", "n", "nSectionsTest", "nSectionsTrain",
                        "nSectionsTotal", "nTrades", "pFavN", "pFavStatus", "eurStatus", "commissionStatus", "swapStatus",
                        "pOneSided", "bhPass", "overfitRisk", "foldsPositive", "shrinkage", "monetizable",
                        "nCoreEquivalent", "role", "months", "minNMet", "medianSymbols", "nTimestamps", "mirrorOf",
                        "pSource", "disjoint", "overlap", "windowSplit", "month", "walkForward",
                        "stage1Window", "window", "layer", "wavesEvaluated", "final", "records", "outcome", "stage2",
                        "wave", "verdictWindow", "signalBasis", "netScope", "netMissingComponents", "monetizationStatus",
                        "familyP", "familyQ", "admitted", "nEvents", "descriptive"})   # fixed labels (enum-checked), never data
# AUDITOR m-5 (a): an OK block carrying a value must carry the count it is conditioned on (else a value could ship
# without its suppression check)
VALUE_NEEDS_COUNT = {"icMean": "nTimestamps", "thetaNetBps": "nEvents", "icPooledSymbol": "n",
                     "icSpearmanMeanTest": "nSectionsTest"}
EPOCH_LIKE = (10 ** 9, MAX_INT)        # m-5 (c): a number in [1e9, 1e12] looks like epoch seconds / old epoch ms


def leak(reason: str, where: str = ""):
    fail("MXM_R1_LEAK_" + reason, 16, where)


def _shape(v, spec, path):
    """Exact-key whitelist walk. spec: None leaf | tuple of leaf keys | dict | [item spec] | 'SYMBOL_MAP'."""
    if spec is None:
        if isinstance(v, (dict, list)):
            leak("UNKNOWN_KEY", path)
        return
    if spec == "CONFIG_RECORD":
        if isinstance(v, dict) and v.get("status") == K.NOT_EVALUATED:
            spec = PLACEHOLDER_KEYS
        else:
            cid = v.get("configId") if isinstance(v, dict) else None
            spec = (H9_KEYS if cid in K.H9_CONFIG_IDS else A2D_KEYS if cid in K.A2_DISJOINT_IDS
                    else A2W_KEYS if cid in K.A2_WALKFORWARD_IDS else CONFIG_KEYS)
    if spec == "CAT_STAGE2_OR_NULL":
        if v is None:
            return
        spec = CAT_STAGE2
    if spec == "CATALOG_RECORD":
        fam = K.CATALOG_FAMILY_OF.get(v.get("configId")) if isinstance(v, dict) else None
        if isinstance(v, dict) and v.get("status") == K.NOT_EVALUATED:
            spec = CAT_PLACEHOLDER_KEYS
        elif fam == "H17" and v.get("status") != K.NOT_IMPLEMENTED:
            spec = H17_KEYS
        elif fam == "H22" and v.get("status") != K.NOT_IMPLEMENTED:
            spec = {**CAT_KEYS, "nested": H22_NESTED}
        else:
            spec = CAT_KEYS
    if spec == "H17_DESC_OR_NULL":
        if v is None:
            return
        spec = H17_DESC
    if spec == "LIST_OR_NULL":
        if v is None:
            return
        spec = [None]
    if spec == "TARGET_COVERAGE":
        if not isinstance(v, dict):
            fail("MXM_R1_VALIDATION_TYPE", 15, path)
        for s, x in v.items():
            if s not in K.SYMBOLS:
                leak("ENUM", path)
            _shape(x, TARGET_COVERAGE_ROW, path + "." + s)
            if any(h not in H_LABELS for h in x.get("sessionLimitedH") or []):
                leak("ENUM", path + "." + s + ".sessionLimitedH")
        return
    if spec == "SYMBOL_MAP":
        if not isinstance(v, dict):
            fail("MXM_R1_VALIDATION_TYPE", 15, path)
        for s, x in v.items():
            if s not in K.SYMBOLS:
                leak("ENUM", path)
            _shape(x, PER_SYMBOL, path + "." + s)
        return
    if isinstance(spec, list):
        if not isinstance(v, list):
            fail("MXM_R1_VALIDATION_TYPE", 15, path)
        for i, x in enumerate(v):
            _shape(x, spec[0], "%s[%d]" % (path, i))
        return
    if not isinstance(v, dict):
        fail("MXM_R1_VALIDATION_TYPE", 15, path)
    allowed = dict.fromkeys(spec) if isinstance(spec, tuple) else spec
    for k in v:
        if k in FORBIDDEN_KEYS:
            leak("FORBIDDEN_KEY", path + "." + str(k))
        if k not in allowed:
            leak("UNKNOWN_KEY", path + "." + str(k))
    for k, x in v.items():
        _shape(x, allowed[k], path + "." + k)


def _pinned_artifact_id(path, key) -> bool:
    """The only integers allowed in [1e9, 1e12]: the pinned GitHub artifact ids of the receipt input layers (public ids,
    e.g. 17940033755), i.e. key 'artifactIds' under $.inputs only."""
    return key == "artifactIds" and path.startswith("$.inputs.")


def _walk(v, path, key, hex_zone):
    if isinstance(v, bool) or v is None:
        return
    if isinstance(v, int):
        if abs(v) > MAX_INT or (EPOCH_LIKE[0] <= abs(v) <= EPOCH_LIKE[1] and not _pinned_artifact_id(path, key)):
            leak("EPOCH_INT", path)
        return
    if isinstance(v, float):
        if not math.isfinite(v):
            leak("NONFINITE", path)
        if EPOCH_LIKE[0] <= abs(v) <= EPOCH_LIKE[1]:
            leak("EPOCH_INT", path)
        return
    if isinstance(v, str):
        if key == "path" and v in ALLOWED_AMENDMENT_PATHS:
            return
        if hex_zone and HEX_KEY.search(key or ""):
            if v and not _HEX.match(v):
                leak("HEX_FIELD", path)
            return
        if not _SAFE.match(v):
            leak("UNSAFE_STRING", path)
        for d in _DATE.findall(v):
            if d not in ALLOWED_DATES or key not in ("from", "until", "s5LookbackFrom"):
                leak("DATE", path)
        if v not in K.STATUSES + CAT_OUTCOMES and _OPAQUE.search(v):   # closed status enum is the only long token allowed
            leak("OPAQUE", path)
        if _TOKEN_WORDS.search(v):
            leak("TOKEN", path)
        return
    if isinstance(v, list):
        if len(v) > MAX_LIST and path not in COUNT_GOVERNED_LISTS:
            leak("ARRAY_TOO_LONG", path)
        if sum(1 for x in v if isinstance(x, str) and _FOLD_LIKE.match(x)) > MAX_TIME_LABEL_LIST:
            leak("ARRAY_TOO_LONG", path)
        for i, x in enumerate(v):
            _walk(x, "%s[%d]" % (path, i), key, hex_zone)
        return
    if isinstance(v, dict):
        for k, x in v.items():
            if not isinstance(k, str):
                leak("KEY", path)
            if k in FORBIDDEN_KEYS:
                leak("FORBIDDEN_KEY", path + "." + k)
            _walk(x, path + "." + k, k, hex_zone or path.startswith("$.provenance") or k in ("amendments", "inputs", "codeVersion")
                  or path.startswith("$.inputs") or path.startswith("$.codeVersion") or path.startswith("$.amendments")
                  or path.startswith("$.determinism") or path.startswith("$.leakGuard") or k in ("preregSha256", "configSha256",
                  "aggregatesSha256", "exposureLogSha256", "coreFormulaSourceSha256", "subsetSha256Run1", "subsetSha256Run2"))
        return
    leak("TYPE", path)


def _enums(doc):
    for i, r in enumerate(doc["configRecords"]):
        if r.get("configId") not in K.ALL_CONFIG_IDS or r.get("H") not in H_LABELS:
            leak("ENUM", "configRecords[%d]" % i)
        if r.get("wave") != K.WAVE_OF[r["configId"]] or r.get("verdictWindow") != K.verdict_window(r["configId"]):
            leak("ENUM", "configRecords[%d].wave" % i)
        if r.get("status") == K.NOT_EVALUATED:
            continue
        if r.get("configId") in K.H9_CONFIG_IDS:
            if r.get("mirrorOf") != dict(zip(K.H9_CONFIG_IDS, K.H9_MIRROR_IDS))[r["configId"]] or r.get("pSource") != "DISJOINT":
                leak("ENUM", "configRecords[%d]" % i)
            blocks = [("disjoint", r.get("disjoint"), "CONFIRMATORY", K.DISJOINT_MONTHS), ("overlap", r.get("overlap"), "DESCRIPTIVE", K.OVERLAP_MONTHS)]
        elif r.get("configId") in K.A2_DISJOINT_IDS:
            if r.get("signalBasis") != A2D_BASIS[K.hypothesis_of(r["configId"])] or r.get("pSource") != "DISJOINT":
                leak("ENUM", "configRecords[%d]" % i)
            blocks = [("disjoint", r.get("disjoint"), "CONFIRMATORY", K.DISJOINT_MONTHS), ("overlap", r.get("overlap"), "DESCRIPTIVE", K.OVERLAP_MONTHS)]
        elif r.get("configId") in K.A2_WALKFORWARD_IDS:
            if r.get("signalBasis") != A2W_BASIS[".".join(r["configId"].split(".")[:2])] or r.get("pSource") != "WALKFORWARD":
                leak("ENUM", "configRecords[%d]" % i)
            blocks = [("walkForward", r.get("walkForward"), "CONFIRMATORY", K.FOLD_LABELS)]
        else:
            ws = r.get("windowSplit") or {}
            blocks = [(n, ws[n], "DESCRIPTIVE", m) for n, m in (("disjoint", K.DISJOINT_MONTHS), ("overlap", K.OVERLAP_MONTHS)) if n in ws]
        for name, b, role, months in blocks:
            if not isinstance(b, dict) or b.get("role") != role or [m.get("month") for m in b.get("months") or []] != list(months):
                leak("ENUM", "configRecords[%d].%s" % (i, name))
    for i, r in enumerate(doc["foldRecords"]):
        if r.get("configId") not in K.CONFIG_IDS + K.PENDING_EXTRA_IDS or r.get("fold") not in K.FOLD_LABELS:
            leak("ENUM", "foldRecords[%d]" % i)
    for i, r in enumerate(doc["cellRecords"]):
        if r.get("configId") not in K.CONFIG_IDS + K.PENDING_EXTRA_IDS or r.get("symbol") not in K.SYMBOLS or r.get("H") not in H_LABELS:
            leak("ENUM", "cellRecords[%d]" % i)
    for i, r in enumerate(doc["costCells"]):
        if r.get("symbol") not in K.SYMBOLS or r.get("H") not in H_LABELS:
            leak("ENUM", "costCells[%d]" % i)
        if (r.get("commissionBps") or {}).get("status") != K.PENDING or any(
                ((r.get("swapSignedBps") or {}).get(sd) or {}).get("status") != K.PENDING for sd in ("long", "short")):
            leak("ENUM", "costCells[%d].commission_swap_pending" % i)   # m-5 (d): D13 not collected -> never a value

    def _pending_cs(node, path):
        if isinstance(node, dict):
            for k in ("commissionStatus", "swapStatus"):
                if k in node and node[k] != K.PENDING:
                    leak("ENUM", path + "." + k)
            for k, x in node.items():
                _pending_cs(x, path + "." + k)
        elif isinstance(node, list):
            for j, x in enumerate(node):
                _pending_cs(x, "%s[%d]" % (path, j))
    _pending_cs({"configRecords": doc["configRecords"], "catalog": doc["catalog"]}, "$")
    cat = doc["catalog"]
    if [r.get("configId") for r in cat["records"]] != list(K.CATALOG_IDS) or cat.get("layer") != "A4_CATALOG_SEPARATE":
        leak("ENUM", "catalog.records")
    if any(w not in K.CATALOG_WAVES for w in cat.get("wavesEvaluated") or []):
        leak("ENUM", "catalog.wavesEvaluated")
    for i, r in enumerate(cat["records"]):
        c = r["configId"]
        fam = next(f for h, f, ids in K.CATALOG if c in ids)
        if r.get("wave") != K.CATALOG_WAVE_OF[c] or r.get("family") != fam or r.get("H") != c.rsplit(".", 1)[1]:
            leak("ENUM", "catalog.records[%d]" % i)
        if r.get("status") == K.NOT_EVALUATED:
            continue
        want = "DISJ" if K.CATALOG_FAMILY_OF[c] in K.CATALOG_CONTAMINATED else "DISC"
        if r.get("stage1Window") != want or (r.get("stage1") or {}).get("window") != want:
            leak("ENUM", "catalog.records[%d].stage1Window" % i)
        if r.get("outcome") is not None and r["outcome"] not in CAT_OUTCOMES:
            leak("ENUM", "catalog.records[%d].outcome" % i)
        if K.CATALOG_FAMILY_OF[c] == "H17" and r.get("status") != K.NOT_IMPLEMENTED:
            dsc = r.get("descriptive")
            if dsc is not None and any((dsc.get(w) or {}).get("window") != w for w in ("DISC", "CONF")):
                leak("ENUM", "catalog.records[%d].descriptive" % i)
            if (r.get("stage1") or {}).get("netScope") != K.NET_SCOPE or (r.get("stage1") or {}).get(
                    "netMissingComponents") != list(K.NET_MISSING_COMPONENTS):
                leak("ENUM", "catalog.records[%d].netScope" % i)
        if r.get("stage2") is not None and (r["stage2"].get("window") != "CONF"
                                            or r["stage2"].get("monetizationStatus") not in (K.PENDING, K.OK)):
            leak("ENUM", "catalog.records[%d].stage2" % i)
    if any(a not in CAT_FAMILIES for a in cat.get("admitted") or []):
        leak("ENUM", "catalog.admitted")
    for i, r in enumerate(doc["configRecords"]):
        m = r.get("monetizable")
        if isinstance(m, dict) and (m.get("netScope") != K.NET_SCOPE
                                    or m.get("netMissingComponents") != list(K.NET_MISSING_COMPONENTS)):
            leak("ENUM", "configRecords[%d].monetizable.netScope" % i)

    def st(v, path):
        if isinstance(v, dict):
            for k, x in v.items():
                if k == "status" and x not in K.STATUSES:
                    leak("ENUM", path + ".status")
                st(x, path + "." + k)
        elif isinstance(v, list):
            for i, x in enumerate(v):
                st(x, "%s[%d]" % (path, i))
    st(doc, "$")


def _nulls(v):
    if isinstance(v, dict):
        return all(_nulls(x) for x in v.values())
    return v is None


def _suppression(node, path):
    """Rule 6: below-threshold => SUPPRESSED_LOW_N with null values; PENDING/SUPPRESSED records carry no values."""
    if isinstance(node, list):
        for i, x in enumerate(node):
            _suppression(x, "%s[%d]" % (path, i))
        return
    if not isinstance(node, dict):
        return
    status = node.get("status")
    if status in (K.SUPPRESSED, K.PENDING, K.PENDING_COST, K.NOT_TESTABLE, K.NOT_IMPLEMENTED):
        for k, x in node.items():
            if k in COUNT_KEYS:
                continue
            if isinstance(x, dict) and "status" in x:
                continue
            if not _nulls(x):
                leak("SUPPRESSION", path + "." + k)
    if status == K.OK:
        for vk, nk in VALUE_NEEDS_COUNT.items():
            if vk in node and nk not in node:
                leak("SUPPRESSION", path + "." + nk)
        need = None
        if "nEvents" in node:
            need = ("nEvents", K.MIN_N_TRADES)
        elif "icPooledSymbol" in node:
            need = ("n", K.MIN_N_CELL_IC)
        elif "nTimestamps" in node:
            need = ("nTimestamps", K.MIN_N_FOLD_SECTIONS)
        elif "month" in node:
            need = ("n", K.MIN_N_FOLD_SECTIONS)
        elif "icSpearmanMeanTest" in node:
            need = ("nSectionsTest", K.MIN_N_FOLD_SECTIONS)
        elif "p10" in node or ("p50" in node and "n" in node):
            need = ("n", K.MIN_N_COST)
        elif "nTrades" in node:
            need = ("nTrades", K.MIN_N_TRADES)
        elif "betaHat" in node:
            need = ("n", K.MIN_N_CELL_IC)
        if need is not None and not (isinstance(node.get(need[0]), int) and node[need[0]] >= need[1]):
            leak("SUPPRESSION", path + "." + need[0])
    if node.get("pFavStatus") is not None:
        if node["pFavStatus"] != K.OK:
            if any(node.get(k) is not None for k in ("pFavGross", "pFavGrossWilson95Low", "pFavGrossWilson95High",
                                                     "pFavNet", "pFavNetWilson95Low", "pFavNetWilson95High")):
                leak("SUPPRESSION", path + ".pFav")
        elif not (isinstance(node.get("pFavN"), int) and node["pFavN"] >= K.MIN_N_CELL_IC):
            leak("SUPPRESSION", path + ".pFavN")
    for k, x in node.items():
        if isinstance(x, (dict, list)):
            _suppression(x, path + "." + k)


def canonical(obj) -> bytes:
    return json.dumps(obj, sort_keys=True, separators=(",", ":"), ensure_ascii=True, allow_nan=False).encode("utf-8")


def validate(doc) -> None:
    """Exit 15 for structural problems, exit 17 when configurations are missing (checked before the leak guard)."""
    if not isinstance(doc, dict):
        fail("MXM_R1_VALIDATION_TOP", 15)
    missing = [k for k in TOP if k not in doc]
    if missing:
        fail("MXM_R1_VALIDATION_TOP_KEYS", 15, missing[0])
    if doc["schema"] != K.SCHEMA or doc["schemaVersion"] != K.SCHEMA_VERSION:
        fail("MXM_R1_VALIDATION_SCHEMA", 15)
    for k in ("configRecords", "foldRecords", "cellRecords", "costCells"):
        if not isinstance(doc[k], list) or not all(isinstance(x, dict) for x in doc[k]):
            fail("MXM_R1_VALIDATION_RECORDS", 15, k)
    ids = [r.get("configId") for r in doc["configRecords"]]
    if sorted(set(ids) & set(K.ALL_CONFIG_IDS)) != sorted(K.ALL_CONFIG_IDS) or len(ids) < len(K.ALL_CONFIG_IDS):
        fail("MXM_R1_CONFIG_MISSING_IN_OUTPUT", 17, str(len(set(ids) & set(K.ALL_CONFIG_IDS))))
    if len(ids) != len(set(ids)):
        fail("MXM_R1_CONFIG_MISSING_IN_OUTPUT", 17, "duplicate")
    bh = doc.get("bh") if isinstance(doc.get("bh"), dict) else {}
    for r in doc["configRecords"]:
        if bh.get("final") is not True and (r.get("qBh") is not None or r.get("bhPass") is not False):
            fail("MXM_R1_VALIDATION_INTERIM_VERDICT", 15, str(r.get("configId")))     # interim: never a q-value / verdict
        if r.get("status") == K.NOT_EVALUATED:
            if set(r) != set(PLACEHOLDER_KEYS) or r.get("pOneSided") != 1.0:
                fail("MXM_R1_VALIDATION_PLACEHOLDER", 15, str(r.get("configId")))
            continue
        if r.get("configId") in K.H9_CONFIG_IDS + K.A2_DISJOINT_IDS:
            for k in (H9_KEYS if r.get("configId") in K.H9_CONFIG_IDS else A2D_KEYS):
                if k not in r:
                    fail("MXM_R1_VALIDATION_H9_KEYS", 15, k)
            if r.get("status") == K.OK and r.get("pOneSided") != r["disjoint"].get("pOneSided"):
                fail("MXM_R1_VALIDATION_DISJOINT_P", 15, str(r.get("configId")))     # verdict input = DISJOINT p only
            for name, spec in (("disjoint", WIN_CONF), ("overlap", WIN_DESC)):     # A1 3: se + power must be published
                if not isinstance(r[name], dict) or any(k not in r[name] for k in spec):
                    fail("MXM_R1_VALIDATION_H9_KEYS", 15, name)
            continue
        if r.get("configId") in K.A2_WALKFORWARD_IDS:
            for k in A2W_KEYS:
                if k not in r:
                    fail("MXM_R1_VALIDATION_WF_KEYS", 15, k)
            if not isinstance(r["walkForward"], dict) or any(k not in r["walkForward"] for k in WIN_CONF):
                fail("MXM_R1_VALIDATION_WF_KEYS", 15, "walkForward")
            want = r["walkForward"].get("pOneSided") if r.get("status") == K.OK else 1.0
            if r.get("pOneSided") != want:
                fail("MXM_R1_VALIDATION_WF_P", 15, str(r.get("configId")))     # verdict input = walk-forward p only
            continue
        for k in CONFIG_KEYS:
            if k not in r and k not in CONFIG_OPTIONAL:
                fail("MXM_R1_VALIDATION_CONFIG_KEYS", 15, k)
        if r.get("configId") in K.H9_MIRROR_IDS and doc.get("bh"):
            ws = r.get("windowSplit")
            if not isinstance(ws, dict) or any(not isinstance(ws.get(n), dict) or any(k not in ws[n] for k in WIN_DESC)
                                               for n in ("disjoint", "overlap")):
                fail("MXM_R1_VALIDATION_H9_KEYS", 15, "windowSplit")


def guard_document(doc, forbidden_values=()) -> dict:
    """Full leak guard on the aggregate document. Returns {bytes, records}."""
    raw = canonical(doc)
    for k in doc:
        if k in FORBIDDEN_KEYS:
            leak("FORBIDDEN_KEY", k)
        if k not in TOP:
            leak("UNKNOWN_KEY", k)
    _shape(doc, TOP, "$")
    _walk(doc, "$", "", False)
    if len(raw) > MAX_AGG_BYTES:
        leak("SIZE", "aggregate")
    counts = {k: len(doc[k]) for k in ("configRecords", "foldRecords", "cellRecords", "costCells")}
    if len(doc["catalog"]["records"]) != K.CATALOG_N:
        leak("RECORD_COUNT", "catalog")
    folds_max = 10 * sum(1 for r in doc["configRecords"] if isinstance(r, dict)
                         and r.get("configId") in K.BASE_CONFIG_IDS + K.PENDING_EXTRA_IDS
                         and r.get("status") != K.NOT_EVALUATED)     # 10 monthly folds per evaluated / pending fold-level id
    cells_max = len(K.SYMBOLS) * folds_max // 10      # one cell per symbol per fold-level id (54 base ids -> 2052)
    if (counts["foldRecords"] > folds_max or counts["cellRecords"] > cells_max or counts["configRecords"] != len(K.ALL_CONFIG_IDS)
            or counts["costCells"] > 114):
        leak("RECORD_COUNT", ",".join("%s=%d" % kv for kv in sorted(counts.items())))
    _enums(doc)
    _suppression(doc, "$")
    text = raw.decode("utf-8")
    for fv in forbidden_values:
        if fv and str(fv) in text:
            leak("FORBIDDEN_VALUE")
    return {"bytes": len(raw), "records": sum(counts.values())}


INPUT_LAYER = ("runIds", "artifactIds", "pinDigests", "filesDigest", "files")
RECEIPT_SPEC = {**dict.fromkeys(RECEIPT_KEYS), "amendments": [("path", "sha256")],
                "inputs": {"S1": {"runIds": [None], "branchCommits": [None], "filesDigest": None, "files": None},
                           "S2S4": {**dict.fromkeys(INPUT_LAYER), "runIds": [None], "artifactIds": [None], "pinDigests": [None]},
                           "S5": {**dict.fromkeys(INPUT_LAYER), "runIds": [None], "artifactIds": [None], "pinDigests": [None]}},
                "codeVersion": "CODE_VERSION", "leakGuard": ("pass", "bytes", "records"),
                "determinism": {"pass": None, "subset": [None], "subsetSha256Run1": None, "subsetSha256Run2": None}}
_CODE_VERSION_KEY = re.compile(r"^(?:[A-Za-z0-9]+Sha256|gitHeadCommit)$")


def _receipt_shape(v, spec, path):
    """AUDITOR m-5 (e): exact nested whitelist of the receipt (guard_receipt used to check the top-level keys only)."""
    if spec == "CODE_VERSION":
        if not isinstance(v, dict):
            fail("MXM_R1_VALIDATION_TYPE", 15, path)
        for k, x in v.items():
            if not _CODE_VERSION_KEY.match(str(k)) or isinstance(x, (dict, list)):
                leak("UNKNOWN_KEY", path + "." + str(k))
        return
    _shape(v, spec, path)


def guard_receipt(rc) -> int:
    raw = canonical(rc)
    if not isinstance(rc, dict) or set(rc) != set(RECEIPT_KEYS):
        leak("UNKNOWN_KEY", "receipt")
    for k, spec in RECEIPT_SPEC.items():
        _receipt_shape(rc[k], spec, "receipt." + k)
    if len(raw) > MAX_RECEIPT_BYTES:
        leak("SIZE", "receipt")
    _walk(rc, "$", "", False)
    return len(raw)


def guard_tree(tree: Path) -> int:
    """Rule 7: exactly the 4 files, no symlinks, no other dirs; total size <= 5 MiB."""
    tree = Path(tree)
    found, total = set(), 0
    for p in tree.rglob("*"):
        rel = p.relative_to(tree).as_posix()
        if p.is_symlink():
            leak("TREE", "symlink")
        if p.is_dir():
            if rel != "public":
                leak("TREE", "dir")
            continue
        if rel not in TREE_FILES:
            leak("TREE", "extra")
        found.add(rel)
        total += p.stat().st_size
    if found != TREE_FILES:
        leak("TREE", "incomplete")
    if total > MAX_TREE_BYTES:
        leak("SIZE", "tree")
    return total
