"""Spec 7.1 acceptance (16 checks), recomputed independently by the validator and check-tree; spec 7.3 exit mapping."""
from __future__ import annotations

import re

from research.r1_signal import catalog as CAT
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
        if r.get("configId") in K.H9_CONFIG_IDS + K.A2_DISJOINT_IDS + K.A2_WALKFORWARD_IDS:     # no monetizable block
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
    return bool(ev) and all(r["status"] in (K.PENDING, K.PENDING_COST) and r["pOneSided"] == 1.0 for r in ev)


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
        if c in K.PENDING_A2_IDS and evaluated and not (r["status"] == K.PENDING and r["pOneSided"] == 1.0):
            return False                    # H15: PENDING_BROKER_COLLECTION, explicit p = 1 (like H8 / H16)
        if c in K.PENDING_COST_IDS and evaluated and not (r["status"] == K.PENDING_COST and r["pOneSided"] == 1.0):
            return False                    # H16: held at p = 1 until c_auth (#1310 R0) is a verified job input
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


def _stage2_inputs(recs) -> dict:
    out = {}
    for r in recs:
        b = r.get("stage2")
        if b is None:
            continue
        ok = b.get("status") == K.OK
        out[r["configId"]] = {"p": b["pOneSided"] if ok and b.get("pOneSided") is not None else 1.0,
                              "sameSign": b.get("sameSign") is True, "lb95": b.get("icBoot95Low"),
                              "lb95NetMonetizable": None if b.get("monetizationStatus") == K.PENDING else 0.0}
    return out


def catalog_separate(doc) -> bool:
    """A4: the catalog is a separate layer: none of its ids in the 104 (m stays 104), 25 records in SCHEMA order, q = 0.10,
    evaluated ids == ids of the implemented catalog waves run; H17 / H22 NOT_IMPLEMENTED with p = 1 in every run; stage-1
    window DISJ (contaminated) / DISC; no CONF block and no outcome unless A4-1 + A4-4 are both in the run (catalog final);
    in the final every outcome / family p / CONF set is RECOMPUTED from the published stage-1 / stage-2 p-values; CONF never
    for a contaminated family; monetization PENDING => never SURVIVOR_STAGE2_PASS / FAIL; H17 descriptive only."""
    from research.r1_signal.catalog_signals import stage1_pvalues
    cat = doc["catalog"]
    if any(r["configId"] in K.CATALOG_IDS for r in doc["configRecords"]) or doc["bh"].get("m") != K.BH_M_FINAL:
        return False
    if cat.get("n") != K.CATALOG_N or cat.get("q") != K.CATALOG_Q or tuple(r["configId"] for r in cat["records"]) != K.CATALOG_IDS:
        return False
    waves = list(cat.get("wavesEvaluated") or [])
    if waves != [w for w in K.CATALOG_IMPLEMENTED_WAVES if w in waves]:
        return False
    final = CAT.is_final(waves)
    if cat.get("final") is not final:
        return False
    for r in cat["records"]:
        c = r["configId"]
        h = K.CATALOG_FAMILY_OF[c]
        if h in K.CATALOG_NOT_IMPLEMENTED:
            if (r["status"] != K.NOT_IMPLEMENTED or (r.get("stage1") or {}).get("pOneSided") != 1.0
                    or r.get("stage2") is not None):
                return False
            want = (CAT.DESCRIPTIVE if h in K.CATALOG_DESCRIPTIVE_ONLY else CAT.NOT_ADMITTED) if final else None
            if r.get("outcome") != want:
                return False
            continue
        if r["status"] == K.NOT_IMPLEMENTED:
            return False
        if (r["status"] != K.NOT_EVALUATED) != (K.CATALOG_WAVE_OF[c] in waves):
            return False
        if r["status"] == K.NOT_EVALUATED:
            continue
        if r.get("stage1Window") != ("DISJ" if h in K.CATALOG_CONTAMINATED else "DISC"):
            return False
        if not final and (r.get("stage2") is not None or r.get("outcome") is not None):
            return False
        if h in K.CATALOG_DESCRIPTIVE_ONLY and r.get("outcome") not in (None, "DESCRIPTIVE_ONLY"):
            return False
        s2 = r.get("stage2")
        if s2 is not None and s2.get("monetizationStatus") == K.PENDING and r.get("outcome") in (CAT.STAGE2_PASS, CAT.STAGE2_FAIL):
            return False
    if not final:
        return not cat.get("familyP") and not cat.get("familyQ") and not cat.get("admitted")
    lay = CAT.catalog_block(stage1_pvalues(cat["records"]), _stage2_inputs(cat["records"]), waves, K.CATALOG_Q)
    if {r["configId"]: r.get("outcome") for r in cat["records"]} != lay["outcome"]:
        return False
    if sorted(r["configId"] for r in cat["records"] if r.get("stage2") is not None) != sorted(lay["conf"]):
        return False
    for r in cat["records"]:                   # (the CONF set check above also excludes every contaminated family)
        d = lay["stage2"].get(r["configId"]) or {}
        if r.get("stage2") is not None and r["stage2"].get("status") == K.OK and (
                r["stage2"].get("qBh") != d.get("qBh") or r["stage2"].get("icStatisticalPass") != d.get("icStatisticalPass")):
            return False
    return (cat.get("familyP") == lay["familyP"] and cat.get("familyQ") == lay["familyQ"]
            and cat.get("admitted") == lay["admitted"])


def target_coverage_declared(doc) -> bool:
    """Every loaded symbol has a coverage row for H4 / H8 / D1 with targetsOk <= anchors <= gridTimes (gridTimes > 0) and
    sessionLimitedH exactly the declared rule (targetsOk < 50% of the grid times)."""
    from research.r1_signal.engine import SESSION_LIMITED_SHARE
    cov = doc.get("targetCoverage")
    loaded = set((doc.get("counters") or {}).get("perSymbol") or {})
    if not isinstance(cov, dict) or not cov or set(cov) != loaded:
        return False
    for row in cov.values():
        lim = []
        for h in LG.H_LABELS:
            c = row.get(h) or {}
            g, a, o = c.get("gridTimes"), c.get("anchors"), c.get("targetsOk")
            if not all(isinstance(x, int) for x in (g, a, o)) or not (0 <= o <= a <= g) or g <= 0:
                return False
            if o < SESSION_LIMITED_SHARE * g:
                lim.append(h)
        if row.get("sessionLimitedH") != lim:
            return False
    return True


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
    cat_active = [r for r in doc["catalog"]["records"] if r["status"] == K.OK]
    checks = {
        "preregShaMatch": bool(prereg_sha) and doc["preregSha256"] == prereg_sha,
        "configShaMatch": bool(config_sha) and doc["configSha256"] == config_sha,
        "inputPinsVerified": prov.get("pinNegativeControl") == "PASSED" and prov.get("inputsVerified") is True,
        "oosZero": cnt.get("oos_rows_seen") == 0,
        "s5LookbackOnly": cnt.get("s5_targets_evaluated") == 0,
        "oosRunAbsent": prov.get("oosRunAbsent") is True and K.OOS_RUN_ID not in (prov.get("inputRunIds") or []),
        "configsAll": _configs_all(doc, recs),
        "folds10": (set(folds) == {c for c in K.BASE_CONFIG_IDS + K.PENDING_EXTRA_IDS
                                   if c in recs and recs[c]["status"] != K.NOT_EVALUATED}
                    and all(tuple(v) == K.FOLD_LABELS for v in folds.values())),
        "bhInterimNoVerdict": _bh_ok(doc),
        "controlsPass": (bool(active) or _only_pending(recs) or bool(cat_active)) and all(
            r["controls"]["c1Pass"] is True and r["controls"]["c2LookaheadPass"] is True for r in active + cat_active),
        "leakGuardPass": bool(leak_ok),
        "determinismPass": (doc["determinism"].get("pass") is True
                            and doc["determinism"].get("subsetSha256Run1") == doc["determinism"].get("subsetSha256Run2")
                            and tuple(doc["determinism"].get("subset") or ()) == K.determinism_subset(
                                list((doc.get("bh") or {}).get("wavesEvaluated") or []) + list(doc["catalog"].get("wavesEvaluated") or []))),
        "runtimeWithinLimit": isinstance(doc["runtime"].get("evaluationSeconds"), int)
                              and doc["runtime"]["evaluationSeconds"] <= K.RUNTIME_LIMIT_SECONDS,
        "sizeWithinLimit": len(LG.canonical(doc)) <= LG.MAX_AGG_BYTES,
        "pendingNeverUnknown": _pending_never_unknown(doc),
        "gitHeadRecorded": bool(re.fullmatch(r"[0-9a-f]{40}", prov.get("gitHeadCommit") or "")),
    }
    checks.update(a1_checks(doc, recs))
    checks.update(a2a3_checks(doc, recs))
    checks["catalogSeparate"] = catalog_separate(doc)
    checks["targetCoverageDeclared"] = target_coverage_declared(doc)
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
