"""Wave A2-2 (QUANT A2 + A3): the UNCONTAMINATED A2 hypotheses H10 and H13, COMPUTED on the full walk-forward test
months 2024-12..2025-09 (the 10 folds of the base preregistration); H16 is held at p = 1 (see PENDING_COST_IDS).

A2 section 2 (no new parameter; DST not adjusted, declared in A2 section 3):
  H10  target v_fwd(i,t,H) = log( sqrt(mean of the H forward hourly r1h^2) / sigma1h_i(480) )
       EWMA sig2_k = 0.94 sig2_{k-1} + 0.06 r1h_k^2 (init = var of the first 24 hourly returns of the series)
       HAR  log RV_fwd(H) ~ [1, log RV24, log RV120, log RV480], OLS per asset class on the fold's TRAIN window only
       f = log(sigma_hat/sigma1h(480)), naive = log(sigma1h(24)/sigma1h(480)); dIC_t = Spearman(f,v) - Spearman(naive,v)
       metric: mean dIC over the test sections, one-sided; block bootstrap as the base (BLOCK_LEN[H])
  H13  RAN / OPEN: pooled IC = Pearson(d(i,t), y(i,t,H)) over all (i,t) of the configuration set at the fixed UTC hour,
       moving-block bootstrap over days (block = 5 days); ROLL: cross-sectional Spearman as the base, s = -z(r 21->22 UTC)
Only bars closing <= t feed a signal; every target closes before 2025-10-01 (panel.target), so nothing OOS is read."""
from __future__ import annotations

import math
import statistics

from research.r1_signal import a2_disjoint as A2D
from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import engine as E
from research.r1_signal import h9 as H9
from research.r1_signal import stats as ST
from research.r1_signal.rng import generator

A2_2_IDS = tuple(c for c in K.FINAL_IDS if K.WAVE_OF.get(c) == "A2-2")
WF_IDS = K.A2_WALKFORWARD_IDS                      # H10 (6) + H13 (7)
EWMA_LAMBDA = 0.94
EWMA_INIT_BARS = 24
HAR_WINDOWS = (24, 120, 480)
SIGMA_LONG = 480
MIN_FWD_FRACTION = 0.9                             # >= 90% of the H forward hourly bars present (prereg 3: <= 10% missing)
FX_CLASSES = ("FxMajor", "FxMinorOrCross")
BASIS = {"H10.EWMA": "EWMA_VOL_DIC", "H10.HAR": "HAR_VOL_DIC", "H13.RAN": "SESSION_POOLED", "H13.OPEN": "SESSION_POOLED",
         "H13.ROLL": "ROLLOVER_XS"}


def basis_of(cid):
    return BASIS[".".join(cid.split(".")[:2])]


def _fx(panel):
    return [s for s in panel.symbols if panel.cls[s] in FX_CLASSES]


def _one_of(s, ccys):
    b, q = s[:3], s[3:6]
    hit = [c for c in (b, q) if c in ccys]
    if len(hit) != 1:
        return None
    return -1.0 if hit[0] == b else 1.0           # A2: -1 if the home currency is the base, +1 if it is the quote


def h13_set(panel, cid):
    """{symbol: fixed d or None (d from returns)} for one H13 id, derived from the A2 config rules."""
    kind = cid.split(".")[1]
    if kind == "RAN":
        reg = cid.split(".")[2]
        if reg == "US":
            out = {}
            for s in _fx(panel):
                if s == "USDHKD":
                    continue                       # A2: excl. USDHKD peg
                d = _one_of(s, ("USD",))
                if d is not None:
                    out[s] = d
            return out
        ccys = {"EU": ("EUR", "GBP", "CHF"), "ASIA": ("JPY", "AUD", "NZD")}[reg]
        return {s: d for s in _fx(panel) for d in [_one_of(s, ccys)] if d is not None}
    if kind == "OPEN":
        reg = cid.split(".")[2]
        if reg == "LON":
            mem = ("GER40", "GER40-F", "UK100", "EURUSD", "GBPUSD")
        elif reg == "NY":
            mem = tuple(s for s in panel.symbols if s in ("US500", "NAS100", "US30") or s.endswith(".US"))
        else:
            mem = ("JPN225-F", "HK50", "AUS200")
        return {s: None for s in mem if s in panel.cls}
    return {s: None for s in panel.symbols if panel.cls[s] in FX_CLASSES + ("MetalCfd",)}      # ROLL: FX + metals


H13_HOUR = {"RAN.EU": 8, "RAN.US": 16, "RAN.ASIA": 0, "OPEN.LON": 8, "OPEN.NY": 15, "OPEN.ASIA": 1, "ROLL": 22}
H13_LAG = {"OPEN.LON": 1, "OPEN.NY": 2, "OPEN.ASIA": 1, "ROLL": 1}


def _h13_key(cid):
    parts = cid.split(".")
    return "ROLL" if parts[1] == "ROLL" else parts[1] + "." + parts[2]


def z_ret(panel, s, t, lag):
    """z(r over the last lag hourly bars closing at t) = r / (sigma1h(24) * sqrt(lag)); the lag bars must be contiguous."""
    i = panel.fresh_index(s, t)
    if i is None or i < lag or panel.close_ms[s][i - lag] != t - lag * K.HOUR_MS:
        return None
    b = panel.base(s, t)
    if b is None:
        return None
    return CF.simple_return(panel.c[s], b["n"], lag) / (max(b["sig24"], 1e-5) * math.sqrt(float(lag)))


def h13_signals(panel, cid, t):
    key = _h13_key(cid)
    out = {}
    for s, d in h13_set(panel, cid).items():
        if panel.fresh_index(s, t) is None:
            continue
        if d is not None:
            out[s] = d
            continue
        z = z_ret(panel, s, t, H13_LAG[key])
        if z is not None:
            out[s] = -z if key == "ROLL" else z
    return out


def h13_times(cid):
    hh = H13_HOUR[_h13_key(cid)]
    start, end = K.FOLD_STARTS_MS[0], K.DEV_UNTIL_MS
    t = start - (start % K.DAY_MS) + hh * K.HOUR_MS
    out = []
    while t < end:
        if t >= start:
            out.append(t)
        t += K.DAY_MS
    return out


# ------------------------------------------------------------------------------------------------------- H10
def _r1h(c, k):
    return CF.safe_relative_return(c[k], c[k - 1])


def ewma_var(panel, s):
    cache = panel.__dict__.setdefault("_a2w_ewma", {})
    if s not in cache:
        c = panel.c[s]
        out = [None] * len(c)
        if len(c) > EWMA_INIT_BARS + 1:
            init = [_r1h(c, k) for k in range(1, EWMA_INIT_BARS + 1)]
            v = statistics.pvariance(init)
            out[EWMA_INIT_BARS] = v
            for k in range(EWMA_INIT_BARS + 1, len(c)):
                v = EWMA_LAMBDA * v + (1.0 - EWMA_LAMBDA) * _r1h(c, k) ** 2
                out[k] = v
        cache[s] = out
    return cache[s]


def _rv(c, n, w):
    return sum(_r1h(c, n - 1 - j) ** 2 for j in range(w)) / w


def har_x(panel, s, t):
    b = panel.base(s, t)
    if b is None or b["n"] <= SIGMA_LONG + 1 or not panel.lookback_ok(s, b["n"], SIGMA_LONG):
        return None
    c, n = panel.c[s], b["n"]
    xs = [1.0]
    for w in HAR_WINDOWS:
        rv = _rv(c, n, w)
        if rv <= 0:
            return None
        xs.append(math.log(rv))
    return xs


def sigma_long(panel, s, t):
    b = panel.base(s, t)
    if b is None or b["n"] <= SIGMA_LONG + 1 or not panel.lookback_ok(s, b["n"], SIGMA_LONG):
        return None
    return CF.return_std(panel.c[s], b["n"], SIGMA_LONG)


def v_fwd(ctx, s, t, H):
    """(log RV_fwd, v_fwd) from the hourly bars after t up to the matured target bar; None if > 10% are missing."""
    tg = ctx.tgt(s, t, H)
    if tg is None or tg[4] != "OK":
        return None
    p = ctx.panel
    i = p.fresh_index(s, t)
    j = p.idx[s][tg[3]]
    rs = [_r1h(p.c[s], k) for k in range(i + 1, j + 1) if p.close_ms[s][k] <= t + H * K.HOUR_MS + K.HOUR_MS * K.TARGET_TOLERANCE_H]
    if len(rs) < MIN_FWD_FRACTION * H:
        return None
    rv = sum(r * r for r in rs) / len(rs)
    sl = sigma_long(p, s, t)
    if rv <= 0 or sl is None or sl <= 0:
        return None
    return math.log(rv), math.log(math.sqrt(rv) / sl)


def har_learn(ctx, H, fold):
    """OLS per asset class on the fold's TRAIN window only (purged/embargoed as the base folds)."""
    p = ctx.panel
    acc = {}
    for t in fold.train:
        for s in p.symbols:
            x = har_x(p, s, t)
            if x is None:
                continue
            f = v_fwd(ctx, s, t, H)
            if f is None:
                continue
            A, b, n = acc.setdefault(p.cls[s], ([[0.0] * 4 for _ in range(4)], [0.0] * 4, [0]))
            for a in range(4):
                b[a] += x[a] * f[0]
                for q in range(4):
                    A[a][q] += x[a] * x[q]
            n[0] += 1
    out = {}
    for c, (A, b, n) in acc.items():
        if n[0] >= K.MIN_N_CELL_IC:
            beta = E._solve([row[:] for row in A], b[:])
            if beta is not None:
                out[c] = beta
    return out


def h10_signals(panel, kind, t, beta=None):
    """f(i,t) = log(sigma_hat/sigma1h(480)) per symbol (causal: bars closing <= t)."""
    out = {}
    for s in panel.symbols:
        i = panel.fresh_index(s, t)
        if i is None:
            continue
        sl = sigma_long(panel, s, t)
        if sl is None or sl <= 0:
            continue
        if kind == "EWMA":
            v = ewma_var(panel, s)[i]
            if v is None or v <= 0:
                continue
            out[s] = math.log(math.sqrt(v) / sl)
        else:
            bb = (beta or {}).get(panel.cls[s])
            x = har_x(panel, s, t) if bb is not None else None
            if x is None:
                continue
            out[s] = math.log(math.sqrt(math.exp(sum(a * z for a, z in zip(bb, x)))) / sl)
    return out


def naive_signals(panel, t):
    out = {}
    for s in panel.symbols:
        b = panel.base(s, t)
        sl = sigma_long(panel, s, t) if b is not None else None
        if sl is None or sl <= 0:
            continue
        out[s] = math.log(max(b["sig24"], 1e-5) / sl)
    return out


def dic(rows):
    """dIC_t = Spearman_cs(f, v_fwd) - Spearman_cs(naive, v_fwd) over one section of (s, f, naive, v_fwd)."""
    v = [r[3] for r in rows]
    return CF.spearman([r[1] for r in rows], v) - CF.spearman([r[2] for r in rows], v)


def h10_section(ctx, f, nv, t, H):
    rows = []
    for s in sorted(f):
        if s not in nv:
            continue
        v = v_fwd(ctx, s, t, H)
        if v is not None:
            rows.append((s, f[s], nv[s], v[1]))
    return rows if len(rows) >= K.MIN_SECTION else None


# ------------------------------------------------------------------------------------------------- statistics
def _months(series):
    mon = []
    for lab in K.FOLD_LABELS:
        sel = [v for t, v in series if H9._month_of(t) == lab]
        ok = len(sel) >= K.MIN_N_FOLD_SECTIONS
        mon.append({"month": lab, "ic": E._r(sum(sel) / len(sel), 6) if ok else None, "n": len(sel),
                    "status": K.OK if ok else K.SUPPRESSED})
    return mon


def series_block(series, H, gen, params, power_fn, net=None, fav=(0, 0), med_sym=0):
    """Confirmatory walk-forward block for a per-section series [(t, value)] (base bootstrap: BLOCK_LEN[H])."""
    r6 = lambda v: E._r(v, 6)
    T = len(series)
    blk = {"role": "CONFIRMATORY", "nTimestamps": T, "medianSymbols": med_sym, "months": _months(series)}
    if T < K.MIN_N_FOLD_SECTIONS:
        blk.update({"status": K.SUPPRESSED, "icMean": None, "icBoot95Low": None, "icBoot95High": None, "pOneSided": None,
                    "seBootstrap": None, "icNet": None, "pFavGross": None, "pFavN": 0, "pFavStatus": K.SUPPRESSED,
                    "power": None, "thresholdIc": None, "minNMet": False})
        return blk
    vals = [v for _, v in series]
    m = sum(vals) / T
    plan = ST.block_starts(gen, T, K.BLOCK_LEN[H], params.B)
    reps = ST.bootstrap_means(vals, plan)
    lo, hi = ST.percentile_ci(reps, 0.025, 0.975)
    se = statistics.stdev(reps) if len(reps) > 1 else 0.0
    pw, thr = power_fn(se)
    kg, ng = fav
    pf_ok = ng >= K.MIN_N_CELL_IC
    blk.update({"status": K.OK, "icMean": r6(m), "icBoot95Low": r6(lo), "icBoot95High": r6(hi),
                "pOneSided": r6(ST.one_sided_p(reps, m)), "seBootstrap": r6(se),
                "icNet": r6(sum(net) / len(net)) if net else None,
                "pFavGross": r6(kg / ng) if pf_ok else None, "pFavN": ng, "pFavStatus": K.OK if pf_ok else K.SUPPRESSED,
                "power": r6(pw), "thresholdIc": r6(thr), "minNMet": T >= WF_MIN_SECTIONS})
    return blk


WF_MIN_SECTIONS = 10 * K.MIN_N_FOLD_SECTIONS        # >= 20 sections per test month on average (declared, A2 has no minN)


def power_h10(se):
    """A2 section 4: H10 has no tier T -> threshold = z_BH * se (z_BH of the FINAL family m = 104), reference dIC 0.05."""
    thr = K.POWER_Z_BH * se
    if se <= 0:
        return (1.0 if thr <= K.POWER_REFERENCE_IC else 0.0), thr
    return 1.0 - H9._ND.cdf((thr - K.POWER_REFERENCE_IC) / se), thr


# ------------------------------------------------------------------------------------------------ evaluation
def _cost(ctx, H):
    base_cfg = next(c for c in K.CONFIGS if c["hypothesis"] == "H1" and c["H"] == H)
    return E.learn(ctx, base_cfg, E.build_folds(H, ctx.times[H])[0])["cost"]     # first fold's TRAIN window only


def _controls(c1, c2=None):
    ok = c1 is not None
    return {"c1PlaceboMean": E._r(c1, 6) if ok else None, "c1Pass": (abs(c1) < 0.005) if ok else None,
            "c2LookaheadPass": c2, "c3ShiftedIc": None}


def eval_h10(ctx, cid, gen):
    kind, H = cid.split(".")[1], A2D._h_of(cid)
    p = ctx.panel
    series, placebo_rows, probe = [], [], None
    syms = []
    for f in E.build_folds(H, ctx.times[H]):
        beta = har_learn(ctx, H, f) if kind == "HAR" else None
        for t in f.test:
            fs = h10_signals(p, kind, t, beta)
            rows = h10_section(ctx, fs, naive_signals(p, t), t, H)
            if rows is None:
                continue
            series.append((t, dic(rows)))
            syms.append(len(rows))
            placebo_rows.append((t, [(s, fv, (None, vv)) for s, fv, nv, vv in rows], 0))
            if probe is None:
                probe = (t, beta)
    blk = series_block(series, H, gen, ctx.params, power_h10, med_sym=int(statistics.median(syms)) if syms else 0)
    c1 = E.placebo(gen, placebo_rows, ctx.params.perms) if blk["status"] == K.OK else None
    c2 = None
    if probe is not None and blk["status"] == K.OK:
        q = p.perturbed_after(probe[0])
        c2 = h10_signals(p, kind, probe[0], probe[1]) == h10_signals(q, kind, probe[0], probe[1])
    return blk, c1, c2


def eval_h13(ctx, cid, gen, cost):
    H = 4
    p = ctx.panel
    times = h13_times(cid)
    if _h13_key(cid) == "ROLL":
        series, rows_all, net, syms = [], [], [], []
        kg = ng = 0
        for t in times:
            rows = ctx.section(h13_signals(p, cid, t), t, H)
            if rows is None:
                continue
            series.append((t, E._ic(rows)))
            net.append(E._ic(rows, cost, H))
            rows_all.append((t, rows, 0))
            syms.append(len(rows))
            for s, v, tg in rows:
                if v != 0:
                    ng += 1
                    kg += 1 if (v > 0) == (tg[0] > 0) and tg[0] != 0 else 0
        blk = series_block(series, H, gen, ctx.params, H9.power_t3, net=net, fav=(kg, ng),
                           med_sym=int(statistics.median(syms)) if syms else 0)
        c1 = E.placebo(gen, rows_all, ctx.params.perms) if blk["status"] == K.OK else None
        probe = series[0][0] if series else None
    else:
        pairs = []
        for t in times:
            rows = []
            for s, d in sorted(h13_signals(p, cid, t).items()):
                tg = ctx.tgt(s, t, H)
                if tg is not None and tg[4] == "OK":
                    rows.append((s, d, tg))
            if rows:
                pairs.append((t, rows))
        if len({d for _, rows in pairs for _, d, _ in rows}) == 1:
            return not_testable_block(pairs), None, None
        blk = A2D.pooled_stats(pairs, H, gen, ctx.params, cost, K.FOLD_LABELS, True)
        if blk["status"] == K.OK:
            blk["minNMet"] = blk["pFavN"] >= K.MIN_N_CELL_IC      # walk-forward pooled: >= 200 (i,t) pairs (declared)
        c1 = A2D.pooled_placebo(gen, pairs, ctx.params.perms) if blk["status"] == K.OK else None
        probe = pairs[0][0] if pairs else None
    c2 = None
    if probe is not None and blk["status"] == K.OK:
        q = p.perturbed_after(probe)
        c2 = h13_signals(p, cid, probe) == h13_signals(q, cid, probe)
    return blk, c1, c2


def not_testable_block(pairs):
    """Stricter than publishing Pearson = 0: a set whose d never varies (e.g. RAN.EU in this universe: EURJPY, EURUSD,
    GBPUSD, all -1) has no defined pooled IC -> NOT_TESTABLE, no values, p = 1 (declared deviation, flagged to QUANT)."""
    nsym = sorted(len(r) for _, r in pairs)
    blk = {"role": "CONFIRMATORY", "status": K.NOT_TESTABLE, "nTimestamps": len(pairs),
           "medianSymbols": int(statistics.median(nsym)) if nsym else 0,
           "months": [{"month": lab, "ic": None, "n": sum(1 for t, _ in pairs if H9._month_of(t) == lab),
                       "status": K.NOT_TESTABLE} for lab in K.FOLD_LABELS]}
    for k in ("icMean", "icBoot95Low", "icBoot95High", "pOneSided", "seBootstrap", "icNet", "pFavGross", "power",
              "thresholdIc", "minNMet"):
        blk[k] = None
    blk.update({"pFavN": 0, "pFavStatus": K.NOT_TESTABLE})
    return blk


def evaluate(ctx, cid, stream, costs):
    gen = generator(ctx.params.seed, stream)
    if K.hypothesis_of(cid) == "H10":
        blk, c1, c2 = eval_h10(ctx, cid, gen)
    else:
        blk, c1, c2 = eval_h13(ctx, cid, gen, costs.setdefault(4, _cost(ctx, 4)))
    status = blk["status"]
    p_bh = blk["pOneSided"] if status == K.OK else 1.0            # verdict input: full walk-forward test months
    rec = {"configId": cid, "family": K.A2_FAMILY[cid], "H": E.H_LABEL[A2D._h_of(cid)], "status": status,
           "signalBasis": basis_of(cid), "pSource": "WALKFORWARD", "pOneSided": p_bh, "qBh": None, "bhPass": False,
           "walkForward": blk, "controls": _controls(c1 if status == K.OK else None, c2)}
    return rec, p_bh


def run_a2_2(ctx, ids):
    recs, pv, costs = [], {}, {}
    off = len(K.CONFIGS) + len(K.H9_CONFIGS) + len(A2D.A2_1_IDS)
    for j, cid in enumerate(A2_2_IDS):
        if cid in ids and cid in WF_IDS:
            rec, p_bh = evaluate(ctx, cid, off + j, costs)
            recs.append(rec)
            pv[cid] = p_bh
    return recs, pv
