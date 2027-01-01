"""R1 evaluation pipeline on loaded bars: engine -> S5 guard -> determinism -> document -> validation -> leak guard
-> acceptance. Pure (no network, no secrets); the CLI wraps it with custody I/O."""
from __future__ import annotations

import hashlib
import time

from research.r1_signal import acceptance as AC
from research.r1_signal import constants as K
from research.r1_signal import engine as E
from research.r1_signal import leak_guard as LG
from research.r1_signal.core_formulas import CORE_FORMULA_SHA256
from research.r1_signal.errors import fail

DETERMINISM_EXCLUDED = ("qBh", "bhPass", "icCoreEquivalent", "nCoreEquivalent")   # family-level / core-only fields
CATALOG_FAMILY_LEVEL = ("outcome", "stage2")     # catalog-final (family-level) fields: not computed by a subset rerun
ENGINE_COUNTERS = ("s5_targets_evaluated", "targets_missing_oos_boundary", "sections_skipped_lt8")


def subset_sha(res, ids=K.DETERMINISM_SUBSET) -> str:
    ids = set(ids)
    proj = {"configRecords": [{k: v for k, v in r.items() if k not in DETERMINISM_EXCLUDED}
                              for r in res["configRecords"] if r["configId"] in ids],
            "foldRecords": [r for r in res["foldRecords"] if r["configId"] in ids],
            "cellRecords": [r for r in res["cellRecords"] if r["configId"] in ids],
            "catalogRecords": [{k: v for k, v in r.items() if k not in CATALOG_FAMILY_LEVEL}
                               for r in res["catalog"]["records"] if r["configId"] in ids]}
    return hashlib.sha256(LG.canonical(proj)).hexdigest()


def build_document(res, meta, counters, per_symbol, det, runtime_s) -> dict:
    cnt = {k: int(counters.get(k, 0)) for k in LG.COUNTER_KEYS}
    cnt["perSymbol"] = {s: dict(v) for s, v in sorted(per_symbol.items()) if s in K.SYMBOLS}
    return {
        "schema": K.SCHEMA, "schemaVersion": K.SCHEMA_VERSION,
        "preregSha256": meta["preregSha256"], "configSha256": meta["configSha256"],
        "amendments": list(meta.get("amendments") or []),
        "window": {"from": K.WINDOW_LABELS[0], "until": K.WINDOW_LABELS[1], "s5LookbackFrom": "2024-08-27",
                   "untilExclusive": True},
        "provenance": {"coreFormulaSourceSha256": CORE_FORMULA_SHA256, "gitHeadCommit": meta.get("gitHeadCommit", ""),
                       "codeFilesDigest": meta.get("codeFilesDigest", ""), "inputsDigest": meta.get("inputsDigest", ""),
                       "barParityStatus": meta.get("barParityStatus", "NOT_RUN"),
                       "pinNegativeControl": meta.get("pinNegativeControl", "NOT_RUN"),
                       "inputsVerified": meta.get("inputsVerified") is True,
                       "inputRunIds": list(meta.get("inputRunIds") or []),
                       "oosRunAbsent": K.OOS_RUN_ID not in (meta.get("inputRunIds") or [])},
        "runtime": {"evaluationSeconds": int(runtime_s), "limitSeconds": K.RUNTIME_LIMIT_SECONDS},
        "counters": cnt,
        "bh": dict(res["bh"] or {"m": 0, "q": 0.0}),
        "configRecords": res["configRecords"], "foldRecords": res["foldRecords"], "cellRecords": res["cellRecords"],
        "costCells": res["costCells"], "catalog": res["catalog"], "targetCoverage": res["targetCoverage"],
        "acceptance": {"checks": {k: False for k in LG.ACCEPTANCE_CHECKS}, "pass": False},
        "determinism": det,
    }


def evaluate_bars(bars, counters, per_symbol, meta, params=None, prereg_sha=K.PREREG_SHA256, config_sha=K.CONFIG_SHA256,
                  forbidden_values=(), clock=time.monotonic, wave="W0"):
    """Returns (exit_code, r1_code, doc). Raises R1Error for 14/15/16/17 (20 for a wave this job cannot evaluate)."""
    params = params or E.Params()
    t0 = clock()
    res = E.run(E.Panel(bars), params, wave=wave)
    counters = dict(counters)
    for k in ENGINE_COUNTERS:
        counters[k] = int(res["counters"].get(k, 0))
    if counters["s5_targets_evaluated"] != 0:
        fail("MXM_R1_S5_USED_AS_TARGET", 14, str(counters["s5_targets_evaluated"]))
    # spec 7.2: recompute the fixed subset from scratch (new panel, new generators) and compare canonical sha256
    subset = K.determinism_subset(res["bh"]["wavesEvaluated"] + res["catalog"]["wavesEvaluated"])
    res2 = E.run(E.Panel(bars), params, config_ids=subset, with_core_equivalent=False, with_costs=False)
    s1, s2 = subset_sha(res, subset), subset_sha(res2, subset)
    det = {"pass": s1 == s2, "subset": list(subset), "subsetSha256Run1": s1, "subsetSha256Run2": s2}
    doc = build_document(res, meta, counters, per_symbol, det, clock() - t0)
    LG.validate(doc)
    LG.guard_document(doc, forbidden_values)
    doc["acceptance"] = AC.compute(doc, prereg_sha, config_sha, leak_ok=True)
    LG.guard_document(doc, forbidden_values)
    code, r1 = AC.exit_for(doc["acceptance"])
    return code, r1, doc


def receipt(doc, agg_sha, inputs, code_version, exposure_sha, leak_info) -> dict:
    return {"schema": K.RECEIPT_SCHEMA, "aggregatesSha256": agg_sha, "preregSha256": doc["preregSha256"],
            "configSha256": doc["configSha256"], "amendments": doc["amendments"], "inputs": inputs,
            "codeVersion": code_version, "coreFormulaSourceSha256": CORE_FORMULA_SHA256,
            "barParityStatus": doc["provenance"]["barParityStatus"],
            "oos_rows_seen": doc["counters"]["oos_rows_seen"],
            "oos_rows_dropped_at_load": doc["counters"]["oos_rows_dropped_at_load"],
            "s5_targets_evaluated": doc["counters"]["s5_targets_evaluated"],
            "configurationsPresent": len(doc["configRecords"]),
            "leakGuard": {"pass": True, "bytes": leak_info["bytes"], "records": leak_info["records"]},
            "determinism": dict(doc["determinism"]), "exposureLogSha256": exposure_sha,
            "acceptancePass": doc["acceptance"]["pass"] is True}
