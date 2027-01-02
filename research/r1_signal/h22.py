"""Amendment A4 section 3.6: H22 = multivariate combination (R3), strict nested walk-forward (wave A4-3).

Predictors: the 18 Core factors without carry (FactorSpecs minus carry_net_bps / carry_dir_sign), RAW values as computed
by src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs ComputeRawFactors (raw[2..19]); standardisation happens on the
respective training block only (A4 3.6), never with the Core causal EWMA z-score. Target y(i,t,H) of the base.

Window: H22 is contaminated (A4 section 6, conservative) -> stage 1 on DISJ [2024-10-01, 2025-02-01), no stage 2 in Dev.
Outer: monthly walk-forward inside the window (test months 2024-11, 2024-12, 2025-01; training = earlier months of the
window, purge t + H <= test start - 24 h embargo). Inner (outer training only): 3 chronological blocks, out-of-fold IC per
lambda in {0.01, 0.1, 1, 10} * n_inner (same purge / embargo around each validation block); the chosen multiplier is refit
on the whole outer training; the outer test never enters the choice. s = ridge prediction; IC as the base.

Declared deviation (commission PENDING_BROKER_COLLECTION): micro_efficiency_dir uses commissionBps = 0 in its cost/vol
gate (Core raw[19] adds the bar commission); every other predictor is the exact Core formula."""
from __future__ import annotations

import math

from research.r1_signal import catalog as CAT
from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import engine as E
from research.r1_signal.rng import generator

FACTOR_CODES = ("tsmom_2d", "tsmom_5d", "tsmom_10d", "tsmom_20d", "mr_4h", "mr_12h", "mr_24h", "ema_dev_24h",
                "donchian_24h", "donchian_72h", "vol_comp_breakout", "clv_bar_pressure", "utc_session_sin",
                "utc_session_cos", "overlap_momentum", "xs_rel_strength_24h", "xs_rel_strength_120h", "micro_efficiency_dir")
LAMBDA_MULTS = (0.01, 0.1, 1.0, 10.0)
INNER_BLOCKS = 3
PURGE_EMBARGO_H = 24                     # A4 3.6: purge and embargo of the base (24 h)
COMMISSION_BPS_PENDING = 0.0             # declared deviation (see module docstring)
TOD_SIN = tuple(math.sin(2.0 * math.pi * h / 24.0) for h in range(24))   # Core BuildTrigTable
TOD_COS = tuple(math.cos(2.0 * math.pi * h / 24.0) for h in range(24))
MONTH_MS = (1_727_740_800_000, 1_730_419_200_000, 1_733_011_200_000, 1_735_689_600_000, 1_738_368_000_000)
OUTER_TEST_MONTHS = ((1, "2024-11"), (2, "2024-12"), (3, "2025-01"))
NESTED_KEYS = ("lambdaMultByFold", "icTrainMean", "icRealMean", "rhoObs", "overfitRisk", "foldsWithModel")


def _cache(panel):
    return panel.__dict__.setdefault("_h22", {})


def _recursive_state(panel, s):
    """Core L473-493: prior EWMA spread (alpha 1/168) captured BEFORE bar t, EMA24 (alpha 2/25) and ATR24 (alpha 1/24)
    updated WITH bar t, all seeded on the first bar of the symbol's series (causal)."""
    c = _cache(panel)
    key = ("rec", s)
    if key not in c:
        h, l, cl, sp = panel.h[s], panel.l[s], panel.c[s], panel.spr[s]
        N = len(cl)
        prior, ema, atr = [0.0] * N, [0.0] * N, [0.0] * N
        ew = e = a = None
        for k in range(N):
            prior[k] = sp[k] if ew is None else ew
            ew = sp[k] if ew is None else (1.0 - CF.EWMA_ALPHA) * ew + CF.EWMA_ALPHA * sp[k]
            pc = cl[k - 1] if k > 0 else cl[k]
            tr = max(h[k] - l[k], abs(h[k] - pc), abs(l[k] - pc))
            if not math.isfinite(tr) or tr < 0.0:
                tr = 0.0
            e = cl[k] if e is None else (2.0 / 25.0) * cl[k] + (1.0 - 2.0 / 25.0) * e
            a = tr if a is None else (1.0 / 24.0) * tr + (1.0 - 1.0 / 24.0) * a
            ema[k], atr[k] = e, a
        c[key] = (prior, ema, atr)
    return c[key]


def _norm(c, n, L):
    """r_L / max(sigma1h(L) * sqrt(L), 1e-5) when n > L (Core L523 / L525 / L762-776), else NaN."""
    if n <= L:
        return math.nan
    return CF.simple_return(c, n, L) / max(CF.return_std(c, n, L) * math.sqrt(float(L)), 1e-5)


def _xs_medians(panel, t):
    c = _cache(panel)
    key = ("xs", t)
    if key not in c:
        v24, v120 = [], []
        for s in panel.symbols:
            i = panel.fresh_index(s, t)
            if i is None:
                continue
            a, b = _norm(panel.c[s], i + 1, 24), _norm(panel.c[s], i + 1, 120)
            if math.isfinite(a):
                v24.append(a)
            if math.isfinite(b):
                v120.append(b)
        c[key] = (CF.median(v24), CF.median(v120))
    return c[key]


def raw_factors(panel, s, t):
    """The 18 raw Core factors of one symbol at decision time t (bar closing exactly at t), or None when any is not
    finite (the ridge needs every predictor)."""
    i = panel.fresh_index(s, t)
    if i is None:
        return None
    key = ("f", s, t)
    cache = _cache(panel)
    if key in cache:
        return cache[key]
    n = i + 1
    o, h, l, c, sp = panel.o[s], panel.h[s], panel.l[s], panel.c[s], panel.spr[s]
    prior, ema, atr = _recursive_state(panel, s)
    s24 = CF.return_std(c, n, 24)
    sigma24h = s24 * math.sqrt(24.0)
    nan = math.nan
    f = [nan] * 18
    f[0], f[1], f[2], f[3] = _norm(c, n, 48), _norm(c, n, 120), _norm(c, n, 240), _norm(c, n, 480)
    if n > 4:
        f[4] = -CF.simple_return(c, n, 4) / max(s24 * 2.0, 1e-5)
    if n > 12:
        f[5] = -CF.simple_return(c, n, 12) / max(s24 * math.sqrt(12.0), 1e-5)
    if n > 24:
        f[6] = -CF.simple_return(c, n, 24) / max(CF.return_std(c, n, 72) * math.sqrt(24.0), 1e-5)
    if n >= 24:
        f[7] = -(c[i] - ema[i]) / max(atr[i], 1e-8)
        f[8] = CF.donchian(h, l, c, n, 24)
    if n >= 72:
        f[9] = CF.donchian(h, l, c, n, 72)
    if n > 120:
        s12, s120 = CF.return_std(c, n, 12), CF.return_std(c, n, 120)
        comp = 1.0 if (s120 > 1e-6 and s12 / s120 < 0.70) else 0.0
        f[10] = comp * math.tanh(CF.simple_return(c, n, 4) / max(s12 * 2.0, 1e-5))
    rng = h[i] - l[i]
    f[11] = min(1.0, max(-1.0, (2.0 * c[i] - h[i] - l[i]) / rng)) if (math.isfinite(rng) and rng > 1e-8) else 0.0
    hour = (t // K.HOUR_MS) % 24
    f[12], f[13] = TOD_SIN[hour], TOD_COS[hour]
    if n > 4:
        r4 = CF.simple_return(c, n, 4)
        f[14] = (1.0 if 12 <= hour <= 16 else 0.0) * ((r4 > 0) - (r4 < 0)) * min(abs(r4) / max(s24 * 2.0, 1e-5), 3.0)
    m24, m120 = _xs_medians(panel, t)
    a, b = _norm(c, n, 24), _norm(c, n, 120)
    if math.isfinite(a) and math.isfinite(m24):
        f[15] = a - m24
    if math.isfinite(b) and math.isfinite(m120):
        f[16] = b - m120
    body = c[i] - o[i]
    eff = min(1.0, max(0.0, abs(body) / rng)) if (math.isfinite(rng) and rng > 1e-8) else 0.0
    liquid = sp[i] <= 2.0 * max(prior[i], 1e-6)
    cost = sp[i] + COMMISSION_BPS_PENDING + 2.0 * K.SLIPPAGE_BPS_PER_SIDE
    costvol = cost / max(sigma24h * 10_000.0, 1.0) <= 0.25
    f[17] = ((body > 0) - (body < 0)) * eff if (liquid and costvol) else 0.0
    out = f if all(math.isfinite(x) for x in f) else None
    cache[key] = out
    return out


# ------------------------------------------------------------------------------------------------ ridge (pooled)
def _rows(ctx, times, H, win):
    """[(t, [(s, x, y, tg)])] for grid times in 'times' with the target entirely inside the window."""
    out = []
    for t in times:
        sec = []
        for s in ctx.panel.symbols:
            x = raw_factors(ctx.panel, s, t)
            if x is None:
                continue
            tg = ctx.tgt(s, t, H)
            if tg is None or tg[4] != "OK" or not CAT.in_window(t, tg[3], win):
                continue
            sec.append((s, x, tg[1], tg))
        if sec:
            out.append((t, sec))
    return out


def fit(rows_t, mult):
    """Pooled ridge on predictors standardised on THIS training block; lambda = mult * n. Returns (mu, sd, beta) or None."""
    X = [x for _, sec in rows_t for _, x, _, _ in sec]
    Y = [y for _, sec in rows_t for _, _, y, _ in sec]
    n, q = len(Y), len(FACTOR_CODES)
    if n < E.MIN_RIDGE_ROWS:
        return None
    mu = [sum(r[j] for r in X) / n for j in range(q)]
    sd = [math.sqrt(sum((r[j] - mu[j]) ** 2 for r in X) / (n - 1)) for j in range(q)]
    sd = [d if d > 1e-12 else 0.0 for d in sd]          # constant predictor on the block: contributes nothing
    Z = [[(r[j] - mu[j]) / sd[j] if sd[j] > 0 else 0.0 for j in range(q)] for r in X]
    ym = sum(Y) / n
    lam = mult * n
    A = [[sum(z[a] * z[b] for z in Z) + (lam if a == b else 0.0) for b in range(q)] for a in range(q)]
    rhs = [sum(z[a] * (y - ym) for z, y in zip(Z, Y)) for a in range(q)]
    beta = E._solve(A, rhs)
    return None if beta is None else (mu, sd, beta)


def predict(model, x):
    mu, sd, beta = model
    return sum(b * ((v - m) / d if d > 0 else 0.0) for b, v, m, d in zip(beta, x, mu, sd))


def section_ics(model, rows_t):
    out = []
    for t, sec in rows_t:
        if len(sec) < K.MIN_SECTION:
            continue
        out.append((t, E._ic([(s, predict(model, x), tg) for s, x, _, tg in sec])))
    return out


def _purged(rows_t, lo, hi, H):
    """Training rows outside [lo, hi): purge t + H > lo - embargo before the block, embargo after it."""
    emb = PURGE_EMBARGO_H * K.HOUR_MS
    return [(t, sec) for t, sec in rows_t if (t + H * K.HOUR_MS <= lo - emb) or (t >= hi + emb)]


def choose_lambda(train_rows, H):
    """Inner loop (outer training only): 3 chronological blocks, OOF IC per multiplier; ties -> the first (smallest)."""
    times = [t for t, _ in train_rows]
    if len(times) < INNER_BLOCKS:
        return None
    cuts = [times[(len(times) * b) // INNER_BLOCKS] for b in range(INNER_BLOCKS)] + [times[-1] + 1]
    best, best_ic = None, None
    for mult in LAMBDA_MULTS:
        ics = []
        for b in range(INNER_BLOCKS):
            lo, hi = cuts[b], cuts[b + 1]
            val = [(t, sec) for t, sec in train_rows if lo <= t < hi]
            model = fit(_purged(train_rows, lo, hi, H), mult)
            if model is None:
                continue
            ics.extend(v for _, v in section_ics(model, val))
        if not ics:
            continue
        m = sum(ics) / len(ics)
        if best_ic is None or m > best_ic:
            best, best_ic = mult, m
    return best


def walk_forward(ctx, H, win=K.WIN_DISJ, times=None):
    """Outer monthly walk-forward inside the window. Returns (test_rows [(t, rows)], folds [dict], models {t: model})."""
    emb = PURGE_EMBARGO_H * K.HOUR_MS
    grid = [t for t in (times if times is not None else ctx.times[H]) if win[0] <= t < win[1]]
    all_rows = _rows(ctx, grid, H, win)
    test_rows, folds, tr_ics = [], [], []
    for k, label in OUTER_TEST_MONTHS:
        start, end = MONTH_MS[k], MONTH_MS[k + 1]
        train = [(t, sec) for t, sec in all_rows if t < start and t + H * K.HOUR_MS <= start - emb]
        test = [(t, sec) for t, sec in all_rows if start <= t < end]
        mult = choose_lambda(train, H)
        model = fit(train, mult) if mult is not None else None
        fold = {"month": label, "lambdaMult": mult, "icTrain": None, "icReal": None, "n": 0}
        if model is not None:
            tri = [v for _, v in section_ics(model, train)]
            tei = section_ics(model, test)
            fold["icTrain"] = sum(tri) / len(tri) if tri else None
            fold["icReal"] = sum(v for _, v in tei) / len(tei) if tei else None
            fold["n"] = len(tei)
            if tri:
                tr_ics.extend(tri)
            for t, sec in test:
                if len(sec) >= K.MIN_SECTION:
                    test_rows.append((t, [(s, predict(model, x), tg) for s, x, _, tg in sec], model))
        folds.append(fold)
    return test_rows, folds, (sum(tr_ics) / len(tr_ics) if tr_ics else None)


def evaluate(ctx, cid, stream):
    """One H22 id: stage-1 block on DISJ (IC of the nested out-of-sample predictions) + nested-WF report + controls."""
    from research.r1_signal import catalog_signals as CS
    gen = generator(ctx.params.seed, stream)
    H = CS.h_of(cid)
    label = CS.stage1_label(cid)
    test_rows, folds, ic_train = walk_forward(ctx, H, CS.WINDOW_MS[label])
    rows_t = [(t, rows) for t, rows, _ in test_rows]
    blk = CS.window_block(ctx, cid, label, rows_t, gen)
    ok = blk["status"] == K.OK
    c1 = E.placebo(gen, [(t, r, 0) for t, r in rows_t], ctx.params.perms) if ok else None
    c2 = None
    if ok:
        t, rows, model = test_rows[0]
        q = ctx.panel.perturbed_after(t)
        a = {s: predict(model, raw_factors(ctx.panel, s, t)) for s, _, _ in rows}
        b = {}
        for s, _, _ in rows:
            xq = raw_factors(q, s, t)
            b[s] = None if xq is None else predict(model, xq)
        c2 = a == b
    real = blk["icMean"] if ok else None
    rho = (real / ic_train) if (ok and ic_train is not None and abs(ic_train) > 1e-12) else None
    nested = dict.fromkeys(NESTED_KEYS)
    if ok:                                           # below threshold: no value at all (suppression rule 6.5.6)
        nested = {"lambdaMultByFold": [f["lambdaMult"] for f in folds], "icTrainMean": E._r(ic_train, 6),
                  "icRealMean": real, "rhoObs": E._r(rho, 6), "overfitRisk": rho is None or rho < 0.5,
                  "foldsWithModel": sum(1 for f in folds if f["lambdaMult"] is not None)}
    return {"configId": cid, "family": CS.family_code(cid), "H": cid.rsplit(".", 1)[1], "wave": K.CATALOG_WAVE_OF[cid],
            "status": blk["status"], "stage1Window": label, "stage1": blk, "stage2": None, "outcome": None,
            "controls": {"c1PlaceboMean": E._r(c1, 6) if ok else None, "c1Pass": (abs(c1) < 0.005) if ok else None,
                         "c2LookaheadPass": c2},
            "nested": nested}
