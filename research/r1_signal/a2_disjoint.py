"""Wave A2-1 (QUANT A2 + A3, reserve R1): the contaminated A2 hypotheses H11, H12 and H14, COMPUTED on the disjoint window.

A2/A3 section 1: their verdict input (one-sided p, bootstrap se, power on the final BH bar m = 104) comes ONLY from the disjoint
window [2024-10-01, 2025-02-01) with the target entirely inside it; [2025-02-01, 2025-10-01) is published as a descriptive block
with no power. Signals (A2 delta.add_configurations, no new parameter):
  H11  s = s_H9.XS24 * 1[vreg >= 1], vreg = sigma1h(24) / median(sigma1h(24), last 480 bars)   (base H6 definition)
  H12  s = s_H3.L48 * (+1 if ER72 >= q_c(train) else -1), q_c per class learned on the A1 Kelly train split (as base H7)
  H14  s(j,t) = sign_j * r_leader(t-1h -> t) / max(sigma1h_leader(24), 1e-5), pooled IC per cluster (Pearson over all
       (j,t)), moving-block bootstrap over days (block = 5 days)
Nothing >= 2025-10-01 is read (the loader drops it); the targets of both windows are checked with h9.target_inside."""
from __future__ import annotations

import statistics

from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import engine as E
from research.r1_signal import h9 as H9
from research.r1_signal import stats as ST
from research.r1_signal.rng import generator

H14_CLUSTERS = {   # A2 delta.add_configurations.H14.clusters (verified against the pinned A2 file by the tests)
    "C1": ("US500", (("AUDUSD", 1), ("NZDUSD", 1), ("USDJPY", 1), ("USDCAD", -1))),
    "C2": ("SpotCrude", (("USDCAD", -1),)),
    "C3": ("XAUUSD", (("AUDUSD", 1),)),
    "C4": ("US500", (("JPN225-F", 1), ("HK50", 1), ("AUS200", 1), ("GER40", 1), ("UK100", 1))),
    "C5": ("BTCUSD", (("ETHUSD", 1), ("SOLUSD", 1), ("XRPUSD", 1), ("ADAUSD", 1), ("DOGEUSD", 1))),
}
DAY_MS = 86_400_000
POOLED_BLOCK_DAYS = 5
A2_1_IDS = tuple(c for c in K.FINAL_IDS if K.WAVE_OF.get(c) == "A2-1")
BASIS = {"H11": "H9_XS24_x_VREG", "H12": "H3_L48_x_ER72", "H14": "LEADLAG_POOLED"}
_H = {"H4": 4, "H8": 8, "D1": 24}


def _h_of(cid):
    return _H[cid.rsplit(".", 1)[1]]


def h11_signals(panel, H, t):
    h9cfg = H9.H9_BY_ID["H9.XS24." + ("D1" if H == 24 else "H%d" % H)]
    out = {}
    for s, v in H9.h9_signals(panel, h9cfg, t).items():
        vr = panel.vol_ratio(s, t)
        if vr is not None and vr >= 1.0:
            out[s] = v
    return out


def h12_signals(panel, t, qc):
    out = {}
    for s, v in E._xs(panel, t, "z48").items():
        b = panel.base(s, t)
        q = qc.get(panel.cls[s])
        if b is None or b["er72"] is None or q is None:
            continue
        out[s] = v * (1.0 if b["er72"] >= q else -1.0)
    return out


def leader_x(panel, leader, t):
    if leader not in panel.cls:
        return None
    b = panel.base(leader, t)
    if b is None or b["n"] < 2:
        return None
    c = panel.c[leader]
    return CF.simple_return(c, b["n"], 1) / max(b["sig24"], 1e-5)


def h14_pairs(ctx, cluster, H, w_from, w_to, cost=None):
    """[(t, [(follower, d, tg)])] with the target entirely inside [w_from, w_to)."""
    leader, followers = H14_CLUSTERS[cluster]
    out = []
    for t in ctx.times[H]:
        if not (w_from <= t < w_to):
            continue
        x = leader_x(ctx.panel, leader, t)
        if x is None:
            continue
        rows = []
        for f, sg in followers:
            if f not in ctx.panel.cls:
                continue
            tg = ctx.tgt(f, t, H)
            if tg is None or tg[4] != "OK" or not H9.target_inside(t, tg[3], H, w_from, w_to):
                continue
            rows.append((f, sg * x, tg))
        if rows:
            out.append((t, rows))
    return out


def _pooled(pairs, cost=None):
    xs, ys = [], []
    for _, rows in pairs:
        for s, d, tg in rows:
            xs.append(d)
            if cost is None:
                ys.append(tg[1])
            else:
                sgn = (d > 0) - (d < 0)
                ys.append((tg[0] - sgn * cost.get(s, 0.0) / 1e4) / tg[5])
    return ST.pearson(xs, ys) if len(xs) >= 3 else None


def pooled_stats(pairs, H, gen, params, cost, months, confirmatory):
    r6 = lambda v: E._r(v, 6)
    T = len(pairs)
    nsym = sorted(len(r) for _, r in pairs)
    med_sym = int(statistics.median(nsym)) if nsym else 0
    mon = []
    for lab in months:
        sel = [pr for pr in pairs if H9._month_of(pr[0]) == lab]
        v = _pooled(sel) if len(sel) >= K.MIN_N_FOLD_SECTIONS else None
        mon.append({"month": lab, "ic": r6(v) if v is not None else None, "n": len(sel),
                    "status": K.OK if v is not None else K.SUPPRESSED})
    blk = {"role": "CONFIRMATORY" if confirmatory else "DESCRIPTIVE", "nTimestamps": T, "medianSymbols": med_sym,
           "months": mon}
    ic = _pooled(pairs) if T >= K.MIN_N_FOLD_SECTIONS else None
    if ic is None:
        blk.update({"status": K.SUPPRESSED, "icMean": None, "icBoot95Low": None, "icBoot95High": None, "pOneSided": None,
                    "seBootstrap": None, "icNet": None, "pFavGross": None, "pFavN": 0, "pFavStatus": K.SUPPRESSED})
        if confirmatory:
            blk.update({"power": None, "thresholdIc": None, "minNMet": False})
        return blk
    days = {}
    for pr in pairs:
        days.setdefault(pr[0] // DAY_MS, []).append(pr)
    dl = [days[k] for k in sorted(days)]
    l, k, starts = ST.block_starts(gen, len(dl), POOLED_BLOCK_DAYS, params.B)
    last = len(dl) - (k - 1) * l
    reps = []
    for row in starts:
        sel = []
        for j, st in enumerate(row):
            for dd in dl[st:st + (l if j < k - 1 else last)]:
                sel.extend(dd)
        v = _pooled(sel)
        if v is not None:
            reps.append(v)
    lo, hi = ST.percentile_ci(reps, 0.025, 0.975) if reps else (None, None)
    se = statistics.stdev(reps) if len(reps) > 1 else 0.0
    kg = ng = 0
    for _, rows in pairs:
        for s, d, tg in rows:
            if d != 0:
                ng += 1
                kg += 1 if (d > 0) == (tg[0] > 0) and tg[0] != 0 else 0
    pf_ok = ng >= K.MIN_N_CELL_IC
    net = _pooled(pairs, cost)
    blk.update({"status": K.OK, "icMean": r6(ic), "icBoot95Low": r6(lo), "icBoot95High": r6(hi),
                "pOneSided": r6(ST.one_sided_p(reps, ic)), "seBootstrap": r6(se), "icNet": r6(net) if net is not None else None,
                "pFavGross": r6(kg / ng) if pf_ok else None, "pFavN": ng, "pFavStatus": K.OK if pf_ok else K.SUPPRESSED})
    if confirmatory:
        pw, thr = H9.power_t3(se)
        blk.update({"power": r6(pw), "thresholdIc": r6(thr),
                    "minNMet": T >= K.MIN_N_DISJOINT[H] and ng >= K.MIN_N_CELL_IC})
    return blk


def pooled_placebo(gen, pairs, perms):
    """C1 for pooled IC: flip the signal sign per UTC day at random; mean pooled IC over permutations (should be ~0)."""
    if not pairs:
        return 0.0
    days = sorted({t // DAY_MS for t, _ in pairs})
    tot = 0.0
    for _ in range(perms):
        flip = {d: (1 if gen.next_uint64() & 1 else -1) for d in days}
        sel = [(t, [(s, flip[t // DAY_MS] * d, tg) for s, d, tg in rows]) for t, rows in pairs]
        tot += _pooled(sel) or 0.0
    return tot / perms


def _learn_h12(ctx, H, kf):
    h7 = next(c for c in K.CONFIGS if c["hypothesis"] == "H7" and c["H"] == H)
    return E.learn(ctx, h7, kf)


def evaluate(ctx, cid, stream):
    """One A2-1 id -> (record, p for the 104 BH from the DISJOINT window only, probe time for C2)."""
    hyp, H, params, p = K.hypothesis_of(cid), _h_of(cid), ctx.params, ctx.panel
    gen = generator(params.seed, stream)
    kf = H9.KellyFold(H, ctx.times[H])
    base_cfg = next(c for c in K.CONFIGS if c["hypothesis"] == "H1" and c["H"] == H)
    if hyp == "H12":
        lr = _learn_h12(ctx, H, kf)
        qc = lr.get("erThreshold", {})
        sigfn = lambda t, pn=None: h12_signals(pn or p, t, qc)
    else:
        lr = E.learn(ctx, base_cfg, kf)
        sigfn = lambda t, pn=None: h11_signals(pn or p, H, t)
    cost = lr["cost"]
    if hyp == "H14":
        cl = cid.split(".")[1]
        dis_rows = h14_pairs(ctx, cl, H, K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS)
        ov_rows = h14_pairs(ctx, cl, H, K.OVERLAP_FROM_MS, K.OVERLAP_TO_MS)
        dis = pooled_stats(dis_rows, H, gen, params, cost, K.DISJOINT_MONTHS, True)
        ov = pooled_stats(ov_rows, H, gen, params, cost, K.OVERLAP_MONTHS, False)
        c1 = pooled_placebo(gen, dis_rows, params.perms) if dis["status"] == K.OK else None
        c3 = None
    else:
        dis_rows = H9.window_rows(ctx, sigfn, H, K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS)
        ov_rows = H9.window_rows(ctx, sigfn, H, K.OVERLAP_FROM_MS, K.OVERLAP_TO_MS)
        dis = H9.window_stats(dis_rows, H, gen, params, cost, K.DISJOINT_MONTHS, True)
        ov = H9.window_stats(ov_rows, H, gen, params, cost, K.OVERLAP_MONTHS, False)
        c1 = E.placebo(gen, [(t, r, 0) for t, r in dis_rows], params.perms) if dis_rows else None
        c3v = []
        for t, r in dis_rows:
            prev = sigfn(t - H * K.HOUR_MS)
            rr = [(s, prev[s], tg) for s, v, tg in r if prev.get(s) is not None]
            if len(rr) >= K.MIN_SECTION:
                c3v.append(E._ic(rr))
        c3 = sum(c3v) / len(c3v) if c3v else None
    status = dis["status"]
    p_bh = dis["pOneSided"] if status == K.OK else 1.0           # verdict input: DISJOINT window only
    fam = K.A2_FAMILY[cid]
    rec = {"configId": cid, "family": fam, "H": E.H_LABEL[H], "status": status, "signalBasis": BASIS[hyp],
           "pSource": "DISJOINT", "pOneSided": p_bh, "qBh": None, "bhPass": False, "disjoint": dis, "overlap": ov,
           "controls": {"c1PlaceboMean": E._r(c1, 6) if (status == K.OK and c1 is not None) else None,
                        "c1Pass": (abs(c1) < 0.005) if (status == K.OK and c1 is not None) else None,
                        "c2LookaheadPass": None,
                        "c3ShiftedIc": E._r(c3, 6) if (status == K.OK and c3 is not None) else None}}
    probe = dis_rows[0][0] if dis_rows else None
    return rec, p_bh, probe, sigfn


def signals_for(ctx, cid, sigfn, t, panel):
    if K.hypothesis_of(cid) == "H14":
        leader, followers = H14_CLUSTERS[cid.split(".")[1]]
        x = leader_x(panel, leader, t)
        return None if x is None else {f: sg * x for f, sg in followers if f in panel.cls}
    return sigfn(t, panel)


def run_a2_1(ctx, ids):
    recs, pv, probes = [], {}, {}
    for j, cid in enumerate(A2_1_IDS):
        if cid not in ids:
            continue
        rec, p_bh, probe, sigfn = evaluate(ctx, cid, len(K.CONFIGS) + len(K.H9_CONFIGS) + j)
        recs.append(rec)
        pv[cid] = p_bh
        if probe is not None and rec["status"] == K.OK:
            probes.setdefault(probe, []).append((cid, sigfn, rec))
    for t, lst in sorted(probes.items()):
        q = ctx.panel.perturbed_after(t)
        for cid, sigfn, rec in lst:
            rec["controls"]["c2LookaheadPass"] = signals_for(ctx, cid, sigfn, t, ctx.panel) == signals_for(ctx, cid, sigfn, t, q)
        del q
    return recs, pv
