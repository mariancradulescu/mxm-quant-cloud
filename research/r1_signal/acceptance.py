"""Spec 7.1 acceptance: 23 criteria (16 base + 3 A1 + 2 A2/A3 + catalogSeparate + targetCoverageDeclared; AUDITOR m-9),
recomputed independently by the validator and check-tree; spec 7.3 exit mapping.

Independence (AUDITOR m-1 / m-2, QUANT res (1)): the A4 catalog layer (Simes -> BH between families -> BH within -> stage 2)
and the single BH of the 104 are RECOMPUTED here from the published p-values with this module's own code; nothing is
imported from the producer (catalog.catalog_block, catalog_signals.stage1_pvalues, stats.bh_qvalues, engine.bh_block)."""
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


def _bh_q(ps) -> list:
    """Benjamini-Hochberg q-values (step-up, monotone, capped at 1), acceptance's own implementation (m-1 / m-2)."""
    m = len(ps)
    order = sorted(range(m), key=lambda i: (ps[i], i))
    q = [1.0] * m
    run = 1.0
    for rank in range(m, 0, -1):
        i = order[rank - 1]
        run = min(run, ps[i] * m / rank)
        q[i] = min(run, 1.0)
    return q


def _simes(ps) -> float:
    s = sorted(1.0 if p is None else float(p) for p in ps)
    return min(1.0, min(len(s) * p / (i + 1) for i, p in enumerate(s))) if s else 1.0


def _bh_ok(doc) -> bool:
    """ONE family m = 104, q = 0.10. INTERIM unless all waves are present; an interim run publishes NO q-value / bhPass.
    FINAL (AUDITOR m-2): the 104 q-values are RECOMPUTED here from the published p (status OK -> pOneSided, else 1) and
    every published qBh / bhPass must match (a fabricated q or bhPass is rejected)."""
    bh = doc["bh"]
    if bh.get("m") != K.BH_M_FINAL or bh.get("q") != K.BH_Q:
        return False
    all_waves = sorted(_evaluated_waves(doc)) == sorted(K.WAVES)
    if bh.get("final") is True:
        recs = doc["configRecords"]
        if not (all_waves and bh.get("runKind") == K.RUN_FINAL and len(recs) == K.BH_M_FINAL
                and all(r["status"] != K.NOT_EVALUATED for r in recs)):
            return False
        ps = []
        for r in recs:
            p = r.get("pOneSided")
            ps.append(float(p) if (r["status"] == K.OK and isinstance(p, (int, float))) else 1.0)
        for r, qv in zip(recs, _bh_q(ps)):
            if r["status"] == K.OK:
                if not isinstance(r.get("qBh"), (int, float)) or abs(r["qBh"] - qv) > 1e-6 or r.get("bhPass") is not (qv <= K.BH_Q):
                    return False
            elif r.get("qBh") is not None or r.get("bhPass") is not False:
                return False
        return True
    return (bh.get("final") is False and bh.get("runKind") == K.RUN_INTERIM and not all_waves
            and all(r.get("qBh") is None and r.get("bhPass") is False for r in doc["configRecords"]))


def _stage1_p(r) -> float:
    """Published stage-1 p of a catalog record (own extraction, m-1): the block p when record AND block are OK, else 1;
    a descriptive-only family never carries a p into the family gate (p_F = 1)."""
    if K.CATALOG_FAMILY_OF[r["configId"]] in K.CATALOG_DESCRIPTIVE_ONLY:
        return 1.0
    b = r.get("stage1") or {}
    if r.get("status") == K.OK and b.get("status") == K.OK and isinstance(b.get("pOneSided"), (int, float)):
        return float(b["pOneSided"])
    return 1.0


def _catalog_recompute(records) -> dict:
    """Own implementation of A4 section 4 (m-1): Simes per family, BH between the 10 families, BH within each admitted
    non-descriptive family, stage 2 (CONF) only for survivors of uncontaminated families."""
    p1 = {r["configId"]: _stage1_p(r) for r in records}
    byid = {r["configId"]: r for r in records}
    fams = [(h, ids) for h, _, ids in K.CATALOG]
    fam_p = {h: (1.0 if h in K.CATALOG_DESCRIPTIVE_ONLY else _simes([p1[c] for c in ids])) for h, ids in fams}
    fam_q = dict(zip([h for h, _ in fams], _bh_q([fam_p[h] for h, _ in fams])))
    admitted = [h for h, _ in fams if fam_q[h] <= K.CATALOG_Q and h not in K.CATALOG_DESCRIPTIVE_ONLY]
    outcome, conf = {}, []
    for h, ids in fams:
        if h in K.CATALOG_DESCRIPTIVE_ONLY:
            outcome.update({c: "DESCRIPTIVE_ONLY" for c in ids})
            continue
        if h not in admitted:
            outcome.update({c: "FAMILY_NOT_ADMITTED" for c in ids})
            continue
        for c, qq in zip(ids, _bh_q([p1[c] for c in ids])):
            if qq > K.CATALOG_Q:
                outcome[c] = "ADMITTED_NOT_SURVIVOR"
            elif h in K.CATALOG_CONTAMINATED:
                outcome[c] = "SURVIVOR_DISCOVERED_UNCONFIRMED"
            else:
                conf.append(c)
    s2p = []
    for c in conf:
        b = byid[c].get("stage2") or {}
        s2p.append(float(b["pOneSided"]) if (b.get("status") == K.OK and isinstance(b.get("pOneSided"), (int, float))) else 1.0)
    detail = {}
    for c, qq in zip(conf, _bh_q(s2p) if conf else []):
        b = byid[c].get("stage2") or {}
        ok = qq <= K.CATALOG_Q and b.get("sameSign") is True and (b.get("icBoot95Low") or 0.0) > 0
        mon = None if b.get("monetizationStatus") == K.PENDING else 0.0
        outcome[c] = ("SURVIVOR_STAGE2_IC_FAIL" if not ok else "SURVIVOR_STAGE2_IC_PASS_MONETIZATION_PENDING" if mon is None
                      else "SURVIVOR_STAGE2_FAIL")
        detail[c] = {"qBh": round(qq, 6), "icStatisticalPass": ok}
    return {"familyP": {h: round(p, 6) for h, p in fam_p.items()}, "familyQ": {h: round(v, 6) for h, v in fam_q.items()},
            "admitted": admitted, "outcome": outcome, "conf": conf, "stage2": detail}


def catalog_separate(doc) -> bool:
    """A4: the catalog is a separate layer: none of its ids in the 104 (m stays 104), 25 records in SCHEMA order, q = 0.10,
    evaluated ids == ids of the implemented catalog waves run; a family declared NOT_IMPLEMENTED carries p = 1 in every run;
    stage-1 window DISJ (contaminated) / DISC; no CONF block and no outcome unless A4-1..A4-4 are all in the run (catalog
    final); in the final every outcome / family p / CONF set is RECOMPUTED by _catalog_recompute (own code, m-1); CONF
    never for a contaminated family; monetization PENDING => never SURVIVOR_STAGE2_PASS / FAIL; H17 descriptive only (no
    stage 2, no placebo claim, DISC / CONF descriptive blocks only in the final); H22 carries its nested-WF report."""
    cat = doc["catalog"]
    if any(r["configId"] in K.CATALOG_IDS for r in doc["configRecords"]) or doc["bh"].get("m") != K.BH_M_FINAL:
        return False
    if cat.get("n") != K.CATALOG_N or cat.get("q") != K.CATALOG_Q or tuple(r["configId"] for r in cat["records"]) != K.CATALOG_IDS:
        return False
    waves = list(cat.get("wavesEvaluated") or [])
    if waves != [w for w in K.CATALOG_IMPLEMENTED_WAVES if w in waves]:
        return False
    final = set(K.CATALOG_IMPLEMENTED_WAVES) <= set(waves)    # own check (m-1), not catalog.is_final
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
        if h in K.CATALOG_DESCRIPTIVE_ONLY:
            ctl = r.get("controls") or {}
            dsc = r.get("descriptive")
            if r.get("stage2") is not None or ctl.get("c1Pass") is not None or ctl.get("c1PlaceboMean") is not None:
                return False
            if (dsc is not None) != final or (dsc is not None and sorted(dsc) != ["CONF", "DISC"]):
                return False
        elif "descriptive" in r:
            return False
        if (h == "H22") != ("nested" in r):
            return False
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
    lay = _catalog_recompute(cat["records"])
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
    cat_ok = [r for r in doc["catalog"]["records"] if r["status"] == K.OK]
    cat_active = [r for r in cat_ok if K.CATALOG_FAMILY_OF[r["configId"]] not in K.CATALOG_DESCRIPTIVE_ONLY]
    cat_desc = [r for r in cat_ok if K.CATALOG_FAMILY_OF[r["configId"]] in K.CATALOG_DESCRIPTIVE_ONLY]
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
        "controlsPass": (bool(active) or _only_pending(recs) or bool(cat_ok)) and all(
            r["controls"]["c1Pass"] is True and r["controls"]["c2LookaheadPass"] is True for r in active + cat_active) and all(
            r["controls"]["c2LookaheadPass"] is True for r in cat_desc),     # H17: theta has no IC placebo; look-ahead only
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
