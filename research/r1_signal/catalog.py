"""Amendment A4 (FINAL) catalog layer: 25 ids, a SEPARATE family from the 104 (whose BH stays m = 104, q = 0.10).

A4 section 4 / SCHEMA.md section 8, all at q = 0.10:
  stage 1  Simes p per family (min_i n_F * p_(i) / i), BH between the 10 families / sub-families, BH within each admitted
           family. Window: DISJ [2024-10-01, 2025-02-01) for contaminated families, DISC [2024-10-01, 2025-04-01) otherwise.
  stage 2  only survivors of UNcontaminated families, on CONF [2025-04-01, 2025-10-01): BH over the m_c survivors, plus
           same sign as in DISC, LB95 > 0 and LB95 of monetizable NET > 0.
  H17 is descriptive on every window: it never receives a stage outcome and its family enters the family gate with
  p_F = 1 (a descriptive-only family never influences the admission of another family). Nothing >= 2025-10-01 is used.
The job publishes stage outcomes only; CONFIRMED / UNCONFIRMED / INCONCLUSIVE verdicts (power rule) stay with QUANT, and no
outcome is ever published by an INTERIM run (catalog waves A4-1..A4-4 all present is required). Interim q (A3 line 22,
AUDITOR m-6): no interim q-value is published at all, which is stricter than 'q with p = 1 for the ids not evaluated' and
favours no hypothesis."""
from __future__ import annotations

from research.r1_signal import constants as K
from research.r1_signal import stats as ST

DESCRIPTIVE = "DESCRIPTIVE_ONLY"
NOT_ADMITTED = "FAMILY_NOT_ADMITTED"
NOT_SURVIVOR = "ADMITTED_NOT_SURVIVOR"
SURVIVOR_CONTAMINATED = "SURVIVOR_DISCOVERED_UNCONFIRMED"      # contaminated: stage 2 impossible inside Dev
STAGE2_PASS = "SURVIVOR_STAGE2_PASS"                          # only once a monetizable NET LB95 exists
STAGE2_FAIL = "SURVIVOR_STAGE2_FAIL"
STAGE2_IC_FAIL = "SURVIVOR_STAGE2_IC_FAIL"                    # statistical IC verdict on CONF failed
STAGE2_IC_PASS_MON_PENDING = "SURVIVOR_STAGE2_IC_PASS_MONETIZATION_PENDING"   # QUANT: monetization PENDING_BROKER_COLLECTION
STAGE2_OUTCOMES = (STAGE2_PASS, STAGE2_FAIL, STAGE2_IC_FAIL, STAGE2_IC_PASS_MON_PENDING)
HOUR_MS = 3_600_000


def simes(ps) -> float:
    ps = sorted(1.0 if p is None else float(p) for p in ps)
    n = len(ps)
    return min(1.0, min(n * p / (i + 1) for i, p in enumerate(ps))) if n else 1.0


def stage1_window(hyp: str) -> tuple:
    return K.WIN_DISJ if hyp in K.CATALOG_CONTAMINATED else K.WIN_DISC


def in_window(t_entry: int, t_exit: int, win: tuple, embargo_h: int = K.CATALOG_EMBARGO_HOURS) -> bool:
    """Target fully inside [from, to); a 48 h embargo applies at every INTERNAL boundary (2025-02-01, 2025-04-01); the Dev
    start has no data before it to leak and 2025-10-01 is a hard stop (OOS never used)."""
    lo, hi = win
    emb = embargo_h * HOUR_MS
    if hi < K.DEV_UNTIL_MS:
        hi -= emb
    if lo > K.DEV_FROM_MS:
        lo += emb
    return lo <= t_entry and t_exit <= hi and t_exit <= K.DEV_UNTIL_MS and t_entry < t_exit


def is_final(waves_present) -> bool:
    """The catalog final needs every implemented catalog wave (A4-1..A4-4 since M-1, i.e. the FINAL run)."""
    return set(K.CATALOG_IMPLEMENTED_WAVES) <= set(waves_present)


def catalog_block(stage1: dict, stage2: dict, waves_present, q: float = K.CATALOG_Q) -> dict:
    """stage1: id -> one-sided p on the stage-1 window; stage2: id -> {p, sameSign, lb95, lb95NetMonetizable} on CONF.
    Returns {final, q, familyP, familyQ, admitted, outcome}; an INTERIM run returns no outcome at all."""
    final = is_final(waves_present)
    if not final:
        return {"final": False, "q": q, "familyP": {}, "familyQ": {}, "admitted": [], "outcome": {}, "conf": [],
                "stage2": {}}
    fams = [(h, ids) for h, _, ids in K.CATALOG]
    fam_p = {h: (1.0 if h in K.CATALOG_DESCRIPTIVE_ONLY else simes([stage1.get(c, 1.0) for c in ids]))
             for h, ids in fams}                                                        # step 1: Simes per family
    fq = dict(zip([h for h, _ in fams], ST.bh_qvalues([fam_p[h] for h, _ in fams])))  # step 2: BH between the 10
    admitted = [h for h, _ in fams if fq[h] <= q and h not in K.CATALOG_DESCRIPTIVE_ONLY]
    outcome, survivors = {}, []
    for h, ids in fams:
        if h in K.CATALOG_DESCRIPTIVE_ONLY:
            for c in ids:
                outcome[c] = DESCRIPTIVE
            continue
        if h not in admitted:
            for c in ids:
                outcome[c] = NOT_ADMITTED
            continue
        wq = ST.bh_qvalues([stage1.get(c, 1.0) for c in ids])                          # step 3: BH within the family
        for c, qq in zip(ids, wq):
            if qq <= q:
                survivors.append(c)
                outcome[c] = SURVIVOR_CONTAMINATED if h in K.CATALOG_CONTAMINATED else None
            else:
                outcome[c] = NOT_SURVIVOR
    conf = [c for c in survivors if outcome[c] is None]                                # stage 2: CONF, m_c survivors
    cq = dict(zip(conf, ST.bh_qvalues([(stage2.get(c) or {}).get("p", 1.0) for c in conf]))) if conf else {}
    detail = {}
    for c in conf:
        s2 = stage2.get(c) or {}
        ic_ok = cq[c] <= q and s2.get("sameSign") is True and (s2.get("lb95") or 0.0) > 0   # statistical verdict, separate
        mon = s2.get("lb95NetMonetizable")
        if not ic_ok:
            outcome[c] = STAGE2_IC_FAIL
        elif mon is None:                                                   # commission pending: never PASS / FAIL
            outcome[c] = STAGE2_IC_PASS_MON_PENDING
        else:
            outcome[c] = STAGE2_PASS if mon > 0 else STAGE2_FAIL
        detail[c] = {"qBh": round(cq[c], 6), "icStatisticalPass": ic_ok}
    return {"final": True, "q": q, "familyP": {h: round(p, 6) for h, p in fam_p.items()},
            "familyQ": {h: round(v, 6) for h, v in fq.items()}, "admitted": admitted, "outcome": outcome, "conf": conf,
            "stage2": detail}
