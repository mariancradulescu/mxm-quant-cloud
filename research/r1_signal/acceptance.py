"""Spec 7.1 acceptance (16 checks), recomputed independently by the validator and check-tree; spec 7.3 exit mapping."""
from __future__ import annotations

import re

from research.r1_signal import constants as K
from research.r1_signal import leak_guard as LG

STATUS_KEY = re.compile(r"(^status$|Status$)")


def _pending_never_unknown(doc) -> bool:
    ok = True

    def walk(v, key):
        nonlocal ok
        if isinstance(v, dict):
            for k, x in v.items():
                walk(x, k)
        elif isinstance(v, list):
            for x in v:
                walk(x, key)
        elif isinstance(v, str):
            if "unknown" in v.lower():
                ok = False
            if STATUS_KEY.search(key or "") and key != "barParityStatus" and v not in K.STATUSES:
                ok = False
    walk({k: doc[k] for k in ("configRecords", "foldRecords", "cellRecords", "costCells")}, "")
    for r in doc["configRecords"]:
        if r.get("configId") in K.H9_CONFIG_IDS + K.A2_DISJOINT_IDS:     # disjoint-window records: no monetizable block
            continue
        if r.get("status") == K.NOT_EVALUATED:        # placeholder (outside this run's wave): schema-enforced key set
            continue
        m = r.get("monetizable") or {}
        if m.get("commissionStatus") != K.PENDING or m.get("swapStatus") != K.PENDING:
            ok = False
        if r.get("configId") in K.PENDING_CONFIG_IDS and r.get("status") not in (K.PENDING, K.NOT_EVALUATED):
            ok = False
    for c in doc["costCells"]:
        if c["commissionBps"].get("status") != K.PENDING:
            ok = False
        for side in ("long", "short"):
            if c["swapSignedBps"][side].get("status") != K.PENDING:
                ok = False
    return ok


def _evaluated_waves(doc):
    bh = doc.get("bh") or {}
    return list(bh.get("wavesEvaluated") or [])


def _only_pending(recs) -> bool:
    """A2-3 run: every evaluated id is PENDING_BROKER_COLLECTION (H8 + H15, p = 1) -> no control to run, none claimed."""
    ev = [r for r in recs.values() if r["status"] != K.NOT_EVALUATED]
    return bool(ev) and all(r["status"] == K.PENDING and r["pOneSided"] == 1.0 for r in ev)


def _configs_all(doc, recs) -> bool:
    """All 104 ids exactly once in SCHEMA order; evaluated ids == the ids of the evaluated waves; every other id is an
    interim placeholder with p = 1."""
    if tuple(r["configId"] for r in doc["configRecords"]) != K.FINAL_IDS:
        return False
    waves = set(_evaluated_waves(doc))
    for c, r in recs.items():
        evaluated = r["status"] != K.NOT_EVALUATED
        if evaluated != (K.WAVE_OF[c] in waves):
            return False
        if not evaluated and r.get("pOneSided") != 1.0:
            return False
        if c in K.PENDING_CONFIG_IDS and evaluated and not (r["status"] == K.PENDING and r["pOneSided"] == 1.0):
            return False
    return True


def _bh_ok(doc) -> bool:
    """ONE family m = 104, q = 0.10. INTERIM unless all waves are present; an interim run publishes NO q-value / bhPass."""
    bh = doc["bh"]
    if bh.get("m") != K.BH_M_FINAL or bh.get("q") != K.BH_Q:
        return False
    all_waves = sorted(_evaluated_waves(doc)) == sorted(K.WAVES)
    if bh.get("final") is True:
        return all_waves and bh.get("runKind") == K.RUN_FINAL and all(
            r["status"] != K.NOT_EVALUATED for r in doc["configRecords"])
    return (bh.get("final") is False and bh.get("runKind") == K.RUN_INTERIM and not all_waves
            and all(r.get("qBh") is None and r.get("bhPass") is False for r in doc["configRecords"]))


def final_bh_allowed(waves_present) -> bool:
    return sorted(set(waves_present)) == sorted(K.WAVES)


def a2a3_checks(doc, recs) -> dict:
    counts = {}
    for c in K.FINAL_IDS:
        counts[K.WAVE_OF[c]] = counts.get(K.WAVE_OF[c], 0) + 1
    waves_ok = counts == K.WAVE_COUNTS and all(r.get("wave") == K.WAVE_OF[c] for c, r in recs.items())
    cont_ok = True
    for c, r in recs.items():
        want = K.VERDICT_DISJOINT if K.hypothesis_of(c) in K.CONTAMINATED_HYPOTHESES else K.VERDICT_FULL
        if r.get("verdictWindow") != want:
            cont_ok = False
        if K.hypothesis_of(c) in K.CONTAMINATED_HYPOTHESES and r["status"] != K.NOT_EVALUATED:
            dis = r.get("disjoint") or {}
            if r.get("pSource") != "DISJOINT" or (r["status"] == K.OK and r.get("pOneSided") != dis.get("pOneSided")):
                cont_ok = False                     # verdict input of every contaminated id = DISJOINT window p only
    return {"wavesFixed": waves_ok, "contaminatedDisjointOnly": cont_ok}


def compute(doc, prereg_sha=K.PREREG_SHA256, config_sha=K.CONFIG_SHA256, leak_ok=None) -> dict:
    prov, cnt = doc["provenance"], doc["counters"]
    recs = {r["configId"]: r for r in doc["configRecords"]}
    folds = {}
    for f in doc["foldRecords"]:
        folds.setdefault(f["configId"], []).append(f["fold"])
    if leak_ok is None:
        try:
            LG.guard_document(doc)
            leak_ok = True
        except SystemExit:
            leak_ok = False
    active = [r for r in doc["configRecords"] if r["status"] == K.OK]
    checks = {
        "preregShaMatch": bool(prereg_sha) and doc["preregSha256"] == prereg_sha,
        "configShaMatch": bool(config_sha) and doc["configSha256"] == config_sha,
        "inputPinsVerified": prov.get("pinNegativeControl") == "PASSED" and prov.get("inputsVerified") is True,
        "oosZero": cnt.get("oos_rows_seen") == 0,
        "s5LookbackOnly": cnt.get("s5_targets_evaluated") == 0,
        "oosRunAbsent": prov.get("oosRunAbsent") is True and K.OOS_RUN_ID not in (prov.get("inputRunIds") or []),
        "configsAll": _configs_all(doc, recs),
        "folds10": (set(folds) == {c for c in K.BASE_CONFIG_IDS + K.PENDING_A2_IDS
                                   if c in recs and recs[c]["status"] != K.NOT_EVALUATED}
                    and all(tuple(v) == K.FOLD_LABELS for v in folds.values())),
        "bhInterimNoVerdict": _bh_ok(doc),
        "controlsPass": (bool(active) or _only_pending(recs)) and all(r["controls"]["c1Pass"] is True and r["controls"]["c2LookaheadPass"] is True
                                             for r in active),
        "leakGuardPass": bool(leak_ok),
        "determinismPass": (doc["determinism"].get("pass") is True
                            and doc["determinism"].get("subsetSha256Run1") == doc["determinism"].get("subsetSha256Run2")
                            and tuple(doc["determinism"].get("subset") or ()) == K.determinism_subset((doc.get("bh") or {}).get("wavesEvaluated"))),
        "runtimeWithinLimit": isinstance(doc["runtime"].get("evaluationSeconds"), int)
                              and doc["runtime"]["evaluationSeconds"] <= K.RUNTIME_LIMIT_SECONDS,
        "sizeWithinLimit": len(LG.canonical(doc)) <= LG.MAX_AGG_BYTES,
        "pendingNeverUnknown": _pending_never_unknown(doc),
        "gitHeadRecorded": bool(re.fullmatch(r"[0-9a-f]{40}", prov.get("gitHeadCommit") or "")),
    }
    checks.update(a1_checks(doc, recs))
    checks.update(a2a3_checks(doc, recs))
    return {"checks": checks, "pass": all(checks.values())}


def exit_for(acc) -> tuple[int, str]:
    c = acc["checks"]
    if acc["pass"]:
        return 0, ""
    if not c["configsAll"]:
        return 17, "MXM_R1_CONFIG_MISSING_IN_OUTPUT"
    if not c["leakGuardPass"]:
        return 16, "MXM_R1_LEAK_GUARD_FAILED"
    if not c["determinismPass"]:
        return 18, "MXM_R1_DETERMINISM_FAILED"
    if not c["controlsPass"]:
        return 4, "MXM_R1_NOT_USABLE"
    return 5, "MXM_R1_ACCEPTANCE_FAILED"


def a1_checks(doc, recs) -> dict:
    """Amendment A1: H9 = exact negation of its mirror; BH input / power from the DISJOINT window only (descriptive window
    carries no power); bootstrap se and power published. (BH family: see bhInterimNoVerdict, m = 104.)"""
    h9 = [recs[c] for c in K.H9_CONFIG_IDS if c in recs and recs[c]["status"] != K.NOT_EVALUATED]
    neg = sel = sep = len(h9) in (0, len(K.H9_CONFIG_IDS))
    for r in h9:
        d, o = r["disjoint"], r["overlap"]
        ws = (recs.get(r["mirrorOf"]) or {}).get("windowSplit") or {}
        md = (ws.get("disjoint") or {})
        if d.get("status") == K.OK and md.get("status") == K.OK:
            if d.get("icMean") is None or md.get("icMean") is None or abs(d["icMean"] + md["icMean"]) > 2e-6:
                neg = False
        elif d.get("status") != md.get("status"):
            neg = False
        expected_p = d.get("pOneSided") if d.get("status") == K.OK else 1.0
        if r.get("pSource") != "DISJOINT" or r.get("pOneSided") != expected_p or o.get("role") != "DESCRIPTIVE" \
                or any(k in o for k in ("power", "thresholdIc", "minNMet")) or d.get("role") != "CONFIRMATORY":
            sel = False
        if d.get("status") == K.OK and (d.get("seBootstrap") is None or d.get("power") is None or d.get("thresholdIc") is None):
            sep = False
    return {"a1H9MirrorNegation": neg, "a1VerdictInputsDisjoint": sel, "a1SePowerPublished": sep}
