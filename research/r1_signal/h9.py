"""Amendment A1 (QUANT, DIRECTOR-approved 2026-12-31): H9 mean-reversion family, disjoint confirmatory window,
bootstrap standard error and statistical power. No new signal formula: s_H9 = -s_mirror (A1 1)."""
from __future__ import annotations

import statistics
from statistics import NormalDist

from research.r1_signal import constants as K
from research.r1_signal import engine as E
from research.r1_signal import stats as ST
from research.r1_signal.rng import generator

_ND = NormalDist()
BASE_BY_ID = {c["configId"]: c for c in K.CONFIGS}
H9_BY_ID = {c["configId"]: c for c in K.H9_CONFIGS}
MIRROR_STREAM_OFFSET = 100       # generator streams for the descriptive mirror splits (H9 uses 54..62)


def h9_signals(panel, h9cfg, t, learned=None):
    """A1 1: s_H9(i,t) = -s_mirror(i,t), s_mirror computed by the BASE formula of the mirrored configuration."""
    base = E.signals_at(panel, BASE_BY_ID[h9cfg["mirrorOf"]], t, learned)
    return {s: -v for s, v in base.items()}


def target_inside(t, exit_close_ms, H, w_from, w_to):
    """A1 2: an evaluation time counts only if its target lies ENTIRELY inside [w_from, w_to): t >= from, t + H <= to and
    (stricter, declared) the matured target bar (H+2 h tolerance) also closes <= to."""
    return w_from <= t and t + H * K.HOUR_MS <= w_to and exit_close_ms <= w_to


def window_rows(ctx, sigfn, H, w_from, w_to):
    out = []
    for t in ctx.times[H]:
        if not (w_from <= t < w_to):
            continue
        rows = ctx.section(sigfn(t), t, H)
        if rows is None:
            continue
        rows = [r for r in rows if target_inside(t, r[2][3], H, w_from, w_to)]
        if len(rows) < K.MIN_SECTION:
            continue
        out.append((t, rows))
    return out


def power_t3(se):
    """A1 3 with the FINAL bar (A3 section 2, reserve R3): power = 1 - Phi((max(z*se, 0.03 + 1.96*se) - 0.05) / se),
    z = Phi^-1(1 - 0.10/104) = 3.1019 (derived from the pinned m/q, never the A1 m = 63); returns (power, threshold)."""
    thr = max(K.POWER_Z_BH * se, K.POWER_T3 + K.POWER_Z95 * se)
    if se <= 0:
        return (1.0 if thr <= K.POWER_REFERENCE_IC else 0.0), thr
    return 1.0 - _ND.cdf((thr - K.POWER_REFERENCE_IC) / se), thr


def _month_of(t):
    k = 0
    for i, st in enumerate(K.MONTH_STARTS_MS):
        if t >= st:
            k = i
    return K.MONTH_LABELS[k]


def window_stats(rows, H, gen, params, cost, months, confirmatory):
    r6 = lambda v: E._r(v, 6)
    T = len(rows)
    series = [E._ic(r) for _, r in rows]
    nsym = sorted(len(r) for _, r in rows)
    med_sym = int(statistics.median(nsym)) if nsym else 0
    mon = []
    for lab in months:
        vals = [ic for (t, _), ic in zip(rows, series) if _month_of(t) == lab]
        ok = len(vals) >= K.MIN_N_FOLD_SECTIONS
        mon.append({"month": lab, "ic": r6(sum(vals) / len(vals)) if ok else None, "n": len(vals),
                    "status": K.OK if ok else K.SUPPRESSED})
    blk = {"role": "CONFIRMATORY" if confirmatory else "DESCRIPTIVE", "nTimestamps": T, "medianSymbols": med_sym,
           "months": mon}
    if T < K.MIN_N_FOLD_SECTIONS:
        blk.update({"status": K.SUPPRESSED, "icMean": None, "icBoot95Low": None, "icBoot95High": None, "pOneSided": None,
                    "seBootstrap": None, "icNet": None, "pFavGross": None, "pFavN": 0, "pFavStatus": K.SUPPRESSED})
        if confirmatory:
            blk.update({"power": None, "thresholdIc": None, "minNMet": False})
        return blk
    ic = sum(series) / T
    plan = ST.block_starts(gen, T, K.BLOCK_LEN[H], params.B)
    reps = ST.bootstrap_means(series, plan)
    lo, hi = ST.percentile_ci(reps, 0.025, 0.975)
    se = statistics.stdev(reps) if len(reps) > 1 else 0.0
    icnet = sum(E._ic(r, cost, H) for _, r in rows) / T
    kg = ng = 0
    for _, r in rows:
        for s, v, tg in r:
            if v != 0:
                ng += 1
                kg += 1 if (v > 0) == (tg[0] > 0) and tg[0] != 0 else 0
    pf_ok = ng >= K.MIN_N_CELL_IC
    blk.update({"status": K.OK, "icMean": r6(ic), "icBoot95Low": r6(lo), "icBoot95High": r6(hi),
                "pOneSided": r6(ST.one_sided_p(reps, ic)), "seBootstrap": r6(se), "icNet": r6(icnet),
                "pFavGross": r6(kg / ng) if pf_ok else None, "pFavN": ng, "pFavStatus": K.OK if pf_ok else K.SUPPRESSED})
    if confirmatory:
        pw, thr = power_t3(se)
        blk.update({"power": r6(pw), "thresholdIc": r6(thr),
                    "minNMet": T >= K.MIN_N_DISJOINT[H] and med_sym >= K.MIN_MEDIAN_SYMBOLS_DISJOINT})
    return blk


class KellyFold:
    """A1 2: H9 Kelly calibration split: train 2024-10-01..2024-11-30, test 2024-12-01..2025-01-31, embargo 24 h / 48 h."""

    def __init__(self, H, times):
        emb = K.EMBARGO_H[H] * K.HOUR_MS
        self.k, self.label, self.start, self.end = 0, K.DISJOINT_MONTHS[2], K.H9_KELLY_TRAIN_TO_MS, K.DISJOINT_TO_MS
        self.train = [t for t in times if K.DISJOINT_FROM_MS <= t and t + H * K.HOUR_MS <= self.start - emb]
        self.test = [t for t in times if self.start <= t and t + H * K.HOUR_MS <= self.end]


def _shrink(cal):
    out = {}
    for c, v in sorted(cal.items()):
        b = v["betaHat"]
        if v["n"] < K.MIN_N_CELL_IC:
            out[c] = {"betaHat": None, "seHac": None, "n": v["n"], "status": K.SUPPRESSED}
            for kk in ("K1", "K2", "K3", "K4"):
                out[c][kk] = {"beta": None, "rhoK": None}
            continue
        out[c] = {"betaHat": E._r(b, 6), "seHac": E._r(v["seHac"], 6), "n": v["n"], "status": K.OK}
        for kk in ("K1", "K2", "K3", "K4"):
            out[c][kk] = {"beta": E._r(v[kk], 6), "rhoK": E._r(v[kk] / b, 6) if abs(b) > 1e-12 else None}
    return out


def evaluate_h9(ctx, cfg, stream):
    p, H, params = ctx.panel, cfg["H"], ctx.params
    mirror = BASE_BY_ID[cfg["mirrorOf"]]
    gen = generator(params.seed, stream)
    sigfn = lambda t: h9_signals(p, cfg, t)
    kf = KellyFold(H, ctx.times[H])
    lr = E.learn(ctx, mirror, kf)
    dis_rows = window_rows(ctx, sigfn, H, K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS)
    ov_rows = window_rows(ctx, sigfn, H, K.OVERLAP_FROM_MS, K.OVERLAP_TO_MS)
    dis = window_stats(dis_rows, H, gen, params, lr["cost"], K.DISJOINT_MONTHS, True)
    ov = window_stats(ov_rows, H, gen, params, lr["cost"], K.OVERLAP_MONTHS, False)
    p_bh = dis["pOneSided"] if dis["status"] == K.OK else 1.0      # A1 2: BH input from the DISJOINT window only
    c1 = E.placebo(gen, [(t, r, 0) for t, r in dis_rows], params.perms) if dis_rows else None
    c3v = []
    for t, r in dis_rows:
        prev = h9_signals(p, cfg, t - H * K.HOUR_MS)
        rr = [(s, prev[s], tg) for s, v, tg in r if prev.get(s) is not None]
        if len(rr) >= K.MIN_SECTION:
            c3v.append(E._ic(rr))
    rows_by_t = {t: ctx.section(sigfn(t), t, H) for t in kf.train}
    cal = E.calibrate(ctx, cfg, kf, lr, rows_by_t)
    status = dis["status"]
    rec = {"configId": cfg["configId"], "family": cfg["family"], "H": E.H_LABEL[H], "status": status,
           "mirrorOf": cfg["mirrorOf"], "pSource": "DISJOINT", "pOneSided": p_bh, "qBh": None, "bhPass": False,
           "disjoint": dis, "overlap": ov, "shrinkage": _shrink(cal) if status == K.OK else {},
           "controls": {"c1PlaceboMean": E._r(c1, 6) if status == K.OK else None,
                        "c1Pass": (abs(c1) < 0.005) if (status == K.OK and c1 is not None) else None,
                        "c2LookaheadPass": None,
                        "c3ShiftedIc": E._r(sum(c3v) / len(c3v), 6) if (status == K.OK and c3v) else None}}
    probe = dis_rows[0][0] if dis_rows else None
    return rec, p_bh, probe


def mirror_split(ctx, mid, stream):
    """A1 2: the same disjoint / overlap split reported for the mirrored base configurations (descriptive only)."""
    cfg = BASE_BY_ID[mid]
    H, params = cfg["H"], ctx.params
    gen = generator(params.seed, stream)
    kf = KellyFold(H, ctx.times[H])
    lr = E.learn(ctx, cfg, kf)
    sigfn = lambda t: E.signals_at(ctx.panel, cfg, t)
    out = {}
    for name, (a, b, months) in (("disjoint", (K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS, K.DISJOINT_MONTHS)),
                                 ("overlap", (K.OVERLAP_FROM_MS, K.OVERLAP_TO_MS, K.OVERLAP_MONTHS))):
        out[name] = window_stats(window_rows(ctx, sigfn, H, a, b), H, gen, params, lr["cost"], months, False)
    return out


def run_h9(ctx, ids):
    """-> (records, {configId: p for BH}); C2 on one perturbed panel per probe time."""
    recs, pv, probes = [], {}, {}
    for j, cfg in enumerate(K.H9_CONFIGS):
        if cfg["configId"] not in ids:
            continue
        rec, p_bh, probe = evaluate_h9(ctx, cfg, len(K.CONFIGS) + j)
        recs.append(rec)
        pv[cfg["configId"]] = p_bh
        if probe is not None and rec["status"] == K.OK:
            probes.setdefault(probe, []).append((cfg, rec))
    for t, lst in sorted(probes.items()):
        q = ctx.panel.perturbed_after(t)
        for cfg, rec in lst:
            rec["controls"]["c2LookaheadPass"] = h9_signals(ctx.panel, cfg, t) == h9_signals(q, cfg, t)
        del q
    return recs, pv
