"""Amendment A4 catalog signals (waves A4-1 and A4-4), evaluated on the A4 section 4 windows, as a SEPARATE layer from
the 104 (never in their BH). All signals use H1 mid bars closing <= t only; recursive indicators (Wilder, EMA,
Supertrend, Heikin-Ashi) are computed causally from the first bar of the symbol's series, so values at t never depend on
bars after t (checked by C2 on a panel perturbed after t).

Stage-1 window: DISJ [2024-10-01, 2025-02-01) for contaminated families (H18, H19, H23..H26), DISC [2024-10-01,
2025-04-01) for H20/H21; targets entirely inside the window, 48 h embargo at internal boundaries (catalog.in_window).
CONF [2025-04-01, 2025-10-01) is computed ONLY for survivors of uncontaminated families, i.e. only by the catalog-final
step (stage2_for_survivors); a per-wave INTERIM run never publishes a CONF number. Nothing >= 2025-10-01 is read.
Metrics: cross-sectional Spearman IC as the base (H18, H19, H21, H23..H26); pooled IC with 5-day block bootstrap for the
rare-event patterns of H20 (A4 section 3.4). A4-2 (H17: Core asymmetric exit policy, MFE/MAE, NET, descriptive only) is in
h17.py and A4-3 (H22: nested ridge on the 18 Core factors) in h22.py (M-1, DIRECTOR 2027-01-01)."""
from __future__ import annotations

import math
import statistics

from research.r1_signal import a2_disjoint as A2D
from research.r1_signal import catalog as CAT
from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import engine as E
from research.r1_signal import stats as ST
from research.r1_signal.rng import generator

CAT_IMPLEMENTED_WAVES = K.CATALOG_IMPLEMENTED_WAVES
POOLED_IDS = ("H20.INSIDE.H4", "H20.NR4.H4", "H20.GAPFILL.D1")
WINDOW_MS = {"DISC": K.WIN_DISC, "CONF": K.WIN_CONF, "DISJ": K.WIN_DISJ}
_H = {"H4": 4, "H8": 8, "D1": 24}
GAP_MS = 24 * K.HOUR_MS
WEEK_OFFSET_DAYS = 3                                 # 1970-01-01 is a Thursday -> Monday-based week index


def h_of(cid):
    return _H[cid.rsplit(".", 1)[1]]


def family_code(cid):
    h = K.CATALOG_FAMILY_OF[cid]
    return next(f for hh, f, _ in K.CATALOG if hh == h)


def stage1_label(cid):
    return "DISJ" if K.CATALOG_FAMILY_OF[cid] in K.CATALOG_CONTAMINATED else "DISC"


# ----------------------------------------------------------------------------------------- causal indicator series
def _cache(panel, name, s, fn):
    c = panel.__dict__.setdefault("_cat_series", {})
    key = (name, s)
    if key not in c:
        c[key] = fn()
    return c[key]


def _tr(h, l, c, k):
    return max(h[k] - l[k], abs(h[k] - c[k - 1]), abs(l[k] - c[k - 1]))


def wilder_atr(panel, s, n):
    def f():
        h, l, c = panel.h[s], panel.l[s], panel.c[s]
        out = [None] * len(c)
        if len(c) <= n:
            return out
        a = sum(_tr(h, l, c, k) for k in range(1, n + 1)) / n
        out[n] = a
        for k in range(n + 1, len(c)):
            a = (a * (n - 1) + _tr(h, l, c, k)) / n
            out[k] = a
        return out
    return _cache(panel, "atr%d" % n, s, f)


def rsi(panel, s, n=14):
    def f():
        c = panel.c[s]
        out = [None] * len(c)
        if len(c) <= n:
            return out
        g = [max(c[k] - c[k - 1], 0.0) for k in range(1, len(c))]
        d = [max(c[k - 1] - c[k], 0.0) for k in range(1, len(c))]
        ag, al = sum(g[:n]) / n, sum(d[:n]) / n
        for k in range(n, len(c)):
            if k > n:
                ag = (ag * (n - 1) + g[k - 1]) / n
                al = (al * (n - 1) + d[k - 1]) / n
            out[k] = 100.0 if al == 0 else 100.0 - 100.0 / (1.0 + ag / al)
        return out
    return _cache(panel, "rsi%d" % n, s, f)


def adx(panel, s, n=14):
    def f():
        h, l, c = panel.h[s], panel.l[s], panel.c[s]
        N = len(c)
        out = [None] * N
        if N <= 2 * n:
            return out
        tr, pdm, mdm = [0.0] * N, [0.0] * N, [0.0] * N
        for k in range(1, N):
            up, dn = h[k] - h[k - 1], l[k - 1] - l[k]
            pdm[k] = up if (up > dn and up > 0) else 0.0
            mdm[k] = dn if (dn > up and dn > 0) else 0.0
            tr[k] = _tr(h, l, c, k)
        st, sp, sm = sum(tr[1:n + 1]), sum(pdm[1:n + 1]), sum(mdm[1:n + 1])
        dx = [None] * N
        for k in range(n, N):
            if k > n:
                st, sp, sm = st - st / n + tr[k], sp - sp / n + pdm[k], sm - sm / n + mdm[k]
            pdi, mdi = (100.0 * sp / st, 100.0 * sm / st) if st > 0 else (0.0, 0.0)
            dx[k] = 100.0 * abs(pdi - mdi) / (pdi + mdi) if (pdi + mdi) > 0 else 0.0
        a = sum(dx[n:2 * n]) / n
        out[2 * n - 1] = a
        for k in range(2 * n, N):
            a = (a * (n - 1) + dx[k]) / n
            out[k] = a
        return out
    return _cache(panel, "adx%d" % n, s, f)


def _ema(vals, n, start):
    """EMA with alpha = 2/(n+1), seeded with the SMA of the first n values from index start."""
    out = [None] * len(vals)
    if len(vals) < start + n:
        return out
    e = sum(vals[start:start + n]) / n
    out[start + n - 1] = e
    a = 2.0 / (n + 1)
    for k in range(start + n, len(vals)):
        e = a * vals[k] + (1 - a) * e
        out[k] = e
    return out


def macd_hist(panel, s):
    def f():
        c = panel.c[s]
        e12, e26 = _ema(c, 12, 0), _ema(c, 26, 0)
        m = [(a - b) if (a is not None and b is not None) else None for a, b in zip(e12, e26)]
        first = next((k for k, v in enumerate(m) if v is not None), None)
        out = [None] * len(c)
        if first is None:
            return out
        sig = _ema([v if v is not None else 0.0 for v in m], 9, first)
        for k in range(len(c)):
            if m[k] is not None and sig[k] is not None:
                out[k] = m[k] - sig[k]
        return out
    return _cache(panel, "macd", s, f)


def supertrend(panel, s, n=10, mult=3.0):
    def f():
        h, l, c = panel.h[s], panel.l[s], panel.c[s]
        atr = wilder_atr(panel, s, n)
        out = [None] * len(c)
        fu = fl = None
        d = 1
        for k in range(len(c)):
            if atr[k] is None:
                continue
            hl2 = (h[k] + l[k]) / 2.0
            bu, bl = hl2 + mult * atr[k], hl2 - mult * atr[k]
            if fu is None:
                fu, fl = bu, bl
                d = 1 if c[k] >= hl2 else -1
            else:
                pfu, pfl = fu, fl
                fu = bu if (bu < pfu or c[k - 1] > pfu) else pfu
                fl = bl if (bl > pfl or c[k - 1] < pfl) else pfl
                if d == 1 and c[k] < fl:
                    d = -1
                elif d == -1 and c[k] > fu:
                    d = 1
            out[k] = d
        return out
    return _cache(panel, "super", s, f)


def heikin_ashi(panel, s):
    def f():
        o, h, l, c = panel.o[s], panel.h[s], panel.l[s], panel.c[s]
        out = [None] * len(c)
        if not c:
            return out
        hc = [(o[k] + h[k] + l[k] + c[k]) / 4.0 for k in range(len(c))]
        ho = (o[0] + c[0]) / 2.0
        out[0] = (hc[0], ho)
        for k in range(1, len(c)):
            ho = (ho + hc[k - 1]) / 2.0
            out[k] = (hc[k], ho)
        return out
    return _cache(panel, "ha", s, f)


def _sign(x):
    return (x > 0) - (x < 0)


def _hh(a, lo, hi):
    return max(a[lo:hi])


def _ll(a, lo, hi):
    return min(a[lo:hi])


def _day_bars(panel, s, i, key):
    """(H, L, C) of the previous COMPLETED UTC day / Monday-based week relative to the bar closing at t (its end <= t)."""
    t = panel.close_ms[s][i]
    if key == "D":
        p_lo = (t // K.DAY_MS - 1) * K.DAY_MS
        p_hi = p_lo + K.DAY_MS
    else:
        w = (t // K.DAY_MS + WEEK_OFFSET_DAYS) // 7
        p_lo = ((w - 1) * 7 - WEEK_OFFSET_DAYS) * K.DAY_MS
        p_hi = p_lo + 7 * K.DAY_MS
    hs, ls, last = [], [], None
    k = i
    while k >= 0 and panel.open[s][k] >= p_lo:
        if panel.open[s][k] < p_hi:
            hs.append(panel.h[s][k])
            ls.append(panel.l[s][k])
            if last is None:
                last = panel.c[s][k]
        k -= 1
    if not hs:
        return None
    return max(hs), min(ls), last


# ------------------------------------------------------------------------------------------------- signals
def signal(panel, cid, s, t):
    """Raw catalog signal of one symbol at t (None = not usable)."""
    i = panel.fresh_index(s, t)
    if i is None:
        return None
    b = panel.base(s, t)
    n = i + 1
    o, h, l, c = panel.o[s], panel.h[s], panel.l[s], panel.c[s]
    if cid.startswith("H18.VCB"):
        if n <= 121 or not panel.lookback_ok(s, n, 120):
            return None
        s12, s120 = CF.return_std(c, n, 12), CF.return_std(c, n, 120)
        comp = 1.0 if (s120 > 0 and s12 / s120 < 0.70) else 0.0
        return comp * math.tanh(CF.simple_return(c, n, 4) / max(2.0 * s12, 1e-5))
    if cid == "H19.MR4.H4":
        if n <= 25 or not panel.lookback_ok(s, n, 24):
            return None
        return -CF.simple_return(c, n, 4) / max(2.0 * b["sig24"], 1e-5)
    if cid == "H19.MR12.H8":
        if n <= 25 or not panel.lookback_ok(s, n, 24):
            return None
        return -CF.simple_return(c, n, 12) / max(b["sig24"] * math.sqrt(12.0), 1e-5)
    if cid == "H20.INSIDE.H4":
        if i < 2:
            return None
        if h[i - 1] < h[i - 2] and l[i - 1] > l[i - 2]:
            return 1.0 if c[i] > h[i - 1] else (-1.0 if c[i] < l[i - 1] else 0.0)
        return 0.0
    if cid == "H20.NR4.H4":
        if i < 4:
            return None
        rg = [h[k] - l[k] for k in range(i - 4, i)]
        if rg[-1] <= min(rg) and (c[i] > h[i - 1] or c[i] < l[i - 1]):
            return float(_sign(c[i] - c[i - 1]))
        return 0.0
    if cid == "H20.GAPFILL.D1":
        if K.ASSET_CLASS[s] == "CryptoCfd":
            return None                              # 24/7: no trading break, no event (reported by the count)
        lo = panel.open[s]
        k = i
        while k >= 1 and lo[k] > t - GAP_MS:      # first bar after a break >= 24 h inside the last 24 h (event day)
            if lo[k] - panel.close_ms[s][k - 1] >= GAP_MS:
                gap = o[k] - c[k - 1]
                sig = CF.return_std(c, k, 24)
                return float(-_sign(gap)) if abs(gap) >= 0.25 * sig * c[k - 1] else 0.0
            k -= 1
        return 0.0
    if cid.startswith("H21.SPR"):
        if n <= 121:
            return None
        sp = panel.spr[s]
        med = statistics.median(sp[i - 120:i])       # median over the last 120 bars WITHOUT bar t
        if med <= 0:
            return None
        return -_sign(CF.simple_return(c, n, 4)) * max(sp[i] / med - 1.0, 0.0)
    if cid == "H23.RSI14ADX.H4":
        r, a = rsi(panel, s)[i], adx(panel, s)[i]
        if r is None or a is None:
            return None
        return (50.0 - r) / 50.0 * (1.0 if a < 20.0 else 0.0)
    if cid == "H23.CCI20.H4":
        if i < 19:
            return None
        tp = [(h[k] + l[k] + c[k]) / 3.0 for k in range(i - 19, i + 1)]
        sma = sum(tp) / 20.0
        md = sum(abs(x - sma) for x in tp) / 20.0
        return None if md <= 0 else -((tp[-1] - sma) / (0.015 * md)) / 100.0
    if cid == "H24.MACD.H8":
        hv = macd_hist(panel, s)[i]
        return None if hv is None else hv / (max(b["sig24"], 1e-5) * c[i])
    if cid == "H24.MA50200ATR.D1":
        atr = wilder_atr(panel, s, 14)
        if i < 200 or atr[i] is None or atr[i - 120] is None:
            return None
        med = statistics.median(atr[i - 120:i])
        ma = _sign(sum(c[i - 49:i + 1]) / 50.0 - sum(c[i - 199:i + 1]) / 200.0)
        return float(ma) if atr[i] > med else 0.0
    if cid == "H24.SUPER10x3.H8":
        d = supertrend(panel, s)[i]
        return None if d is None else float(d)
    if cid == "H24.HATREND.H4":
        hc, ho = heikin_ashi(panel, s)[i]
        return float(_sign(hc - ho))
    if cid == "H25.FIB.H4":
        return fib_signal(panel, s, i)
    if cid in ("H25.PIVD.H4", "H25.PIVW.D1"):
        x = _day_bars(panel, s, i, "D" if cid == "H25.PIVD.H4" else "W")
        if x is None:
            return None
        return float(_sign(c[i] - (x[0] + x[1] + x[2]) / 3.0))
    if cid == "H26.ICHI.H8":
        j = i - 26
        if j < 51:
            return None
        ten = (_hh(h, j - 8, j + 1) + _ll(l, j - 8, j + 1)) / 2.0
        kij = (_hh(h, j - 25, j + 1) + _ll(l, j - 25, j + 1)) / 2.0
        sa, sb = (ten + kij) / 2.0, (_hh(h, j - 51, j + 1) + _ll(l, j - 51, j + 1)) / 2.0
        return 1.0 if c[i] > max(sa, sb) else (-1.0 if c[i] < min(sa, sb) else 0.0)
    raise ValueError("catalog signal not implemented: " + cid)


FIB_LEVELS = (0.382, 0.5, 0.618)
FIB_CONFIRM = 3


def fib_signal(panel, s, i):
    """Last CONFIRMED swing high / low (3 H1 bars to the right with a lower high / higher low, all <= t); up-leg (low
    before high) -> +1 if Close is within 0.25 ATR14 of a 38.2/50/61.8% retracement, down-leg -> -1; else 0."""
    h, l, c = panel.h[s], panel.l[s], panel.c[s]
    atr = wilder_atr(panel, s, 14)[i]
    if atr is None:
        return None
    sh = sl = None
    for j in range(i - FIB_CONFIRM, max(i - 480, 0), -1):
        if sh is None and all(h[j + k] < h[j] for k in range(1, FIB_CONFIRM + 1)):
            sh = j
        if sl is None and all(l[j + k] > l[j] for k in range(1, FIB_CONFIRM + 1)):
            sl = j
        if sh is not None and sl is not None:
            break
    if sh is None or sl is None or h[sh] <= l[sl]:
        return 0.0
    rng = h[sh] - l[sl]
    up = sl < sh
    for f in FIB_LEVELS:
        lvl = h[sh] - f * rng if up else l[sl] + f * rng
        if abs(c[i] - lvl) <= 0.25 * atr:
            return 1.0 if up else -1.0
    return 0.0


def signals(panel, cid, t):
    out = {}
    for s in panel.symbols:
        v = signal(panel, cid, s, t)
        if v is not None and math.isfinite(v):
            out[s] = v
    return out


# ------------------------------------------------------------------------------------------------- statistics
def window_rows(ctx, cid, win_label):
    """[(t, rows)] with every target entirely inside the window (48 h embargo at internal boundaries)."""
    H = h_of(cid)
    win = WINDOW_MS[win_label]
    out = []
    for t in ctx.times[H]:
        if not (win[0] <= t < win[1]):
            continue
        rows = []
        for s, v in sorted(signals(ctx.panel, cid, t).items()):
            tg = ctx.tgt(s, t, H)
            if tg is None or tg[4] != "OK" or not CAT.in_window(t, tg[3], win):
                continue
            rows.append((s, v, tg))
        if cid in POOLED_IDS:
            if rows:
                out.append((t, rows))
        elif len(rows) >= K.MIN_SECTION:
            out.append((t, rows))
        else:
            ctx.counters["sections_skipped_lt8"] += 1
    return out


def _null_block(label, T=0, med=0):
    return {"window": label, "status": K.SUPPRESSED, "icMean": None, "icBoot95Low": None, "icBoot95High": None,
            "pOneSided": None, "seBootstrap": None, "nTimestamps": T, "medianSymbols": med}


def window_block(ctx, cid, label, rows_t, gen):
    r6 = lambda v: E._r(v, 6)
    H = h_of(cid)
    T = len(rows_t)
    med = int(statistics.median([len(r) for _, r in rows_t])) if rows_t else 0
    if cid in POOLED_IDS:
        if len({v for _, rows in rows_t for _, v, _ in rows}) <= 1:      # s never varies: pooled IC undefined (stricter
            b = _null_block(label, T, med)                                # than publishing Pearson = 0) -> p = 1
            b["status"] = K.NOT_TESTABLE
            return b
        blk = A2D.pooled_stats(rows_t, H, gen, ctx.params, None, (), False)
        if blk["status"] != K.OK:
            return _null_block(label, T, med)
        return {"window": label, "status": K.OK, "icMean": blk["icMean"], "icBoot95Low": blk["icBoot95Low"],
                "icBoot95High": blk["icBoot95High"], "pOneSided": blk["pOneSided"], "seBootstrap": blk["seBootstrap"],
                "nTimestamps": T, "medianSymbols": med}
    if T < K.MIN_N_FOLD_SECTIONS:
        return _null_block(label, T, med)
    series = [E._ic(rows) for _, rows in rows_t]
    m = sum(series) / T
    plan = ST.block_starts(gen, T, K.BLOCK_LEN[H], ctx.params.B)
    reps = ST.bootstrap_means(series, plan)
    lo, hi = ST.percentile_ci(reps, 0.025, 0.975)
    se = statistics.stdev(reps) if len(reps) > 1 else 0.0
    return {"window": label, "status": K.OK, "icMean": r6(m), "icBoot95Low": r6(lo), "icBoot95High": r6(hi),
            "pOneSided": r6(ST.one_sided_p(reps, m)), "seBootstrap": r6(se), "nTimestamps": T, "medianSymbols": med}


def _c1(gen, cid, rows_t, perms):
    if cid in POOLED_IDS:
        return A2D.pooled_placebo(gen, rows_t, perms)
    return E.placebo(gen, [(t, r, 0) for t, r in rows_t], perms)


def evaluate(ctx, cid, stream):
    gen = generator(ctx.params.seed, stream)
    label = stage1_label(cid)
    rows_t = window_rows(ctx, cid, label)
    blk = window_block(ctx, cid, label, rows_t, gen)
    ok = blk["status"] == K.OK
    c1 = _c1(gen, cid, rows_t, ctx.params.perms) if ok else None
    c2 = None
    if ok:
        t = rows_t[0][0]
        q = ctx.panel.perturbed_after(t)
        c2 = signals(ctx.panel, cid, t) == signals(q, cid, t)
    return {"configId": cid, "family": family_code(cid), "H": cid.rsplit(".", 1)[1], "wave": K.CATALOG_WAVE_OF[cid],
            "status": blk["status"], "stage1Window": label, "stage1": blk, "stage2": None, "outcome": None,
            "controls": {"c1PlaceboMean": E._r(c1, 6) if ok else None, "c1Pass": (abs(c1) < 0.005) if ok else None,
                         "c2LookaheadPass": c2}}


def placeholder(cid):
    return {"configId": cid, "family": family_code(cid), "H": cid.rsplit(".", 1)[1], "wave": K.CATALOG_WAVE_OF[cid],
            "status": K.NOT_EVALUATED}


STREAM_OFFSET = 10_000                               # catalog generator streams: disjoint from the 104 (< 200 streams)


def not_implemented(cid):
    """A family declared NOT_IMPLEMENTED gets an explicit stage-1 p = 1 (declared deviation; never stops the job)."""
    label = stage1_label(cid)
    blk = _null_block(label)
    blk["status"], blk["pOneSided"] = K.NOT_IMPLEMENTED, 1.0
    return {"configId": cid, "family": family_code(cid), "H": cid.rsplit(".", 1)[1], "wave": K.CATALOG_WAVE_OF[cid],
            "status": K.NOT_IMPLEMENTED, "stage1Window": label, "stage1": blk, "stage2": None, "outcome": None,
            "controls": {"c1PlaceboMean": None, "c1Pass": None, "c2LookaheadPass": None}}


def stage1_pvalues(recs) -> dict:
    """id -> the stage-1 one-sided p published in the records (1.0 unless the block is OK with a p)."""
    out = {}
    for r in recs:
        b = r.get("stage1") or {}
        ok = r.get("status") == K.OK and b.get("status") == K.OK and b.get("pOneSided") is not None
        out[r["configId"]] = float(b["pOneSided"]) if ok else 1.0
    return out


def stage2_record(s2, detail):
    blk = dict(s2["block"])
    ok = blk["status"] == K.OK
    blk["qBh"] = detail["qBh"] if ok else None
    blk["sameSign"] = s2["sameSign"] if ok else None
    blk["icStatisticalPass"] = detail["icStatisticalPass"] if ok else None
    blk["monetizationStatus"] = K.PENDING if s2.get("lb95NetMonetizable") is None else K.OK
    return blk


def run_catalog(ctx, ids, final_allowed=True):
    """Catalog records (all 25: evaluated / placeholders; NOT_IMPLEMENTED only for a family declared in
    K.CATALOG_NOT_IMPLEMENTED) + the INTERIM/FINAL layer block. Final (A4-1..A4-4 in one run, i.e. the FINAL run): Simes/BH on the PUBLISHED stage-1 p-values, then stage 2 on CONF
    for the uncontaminated survivors. final_allowed=False for the determinism rerun of a subset."""
    from research.r1_signal import h17 as H17, h22 as H22
    waves = sorted({K.CATALOG_WAVE_OF[c] for c in ids if K.CATALOG_WAVE_OF.get(c) in K.CATALOG_IMPLEMENTED_WAVES},
                   key=K.CATALOG_WAVES.index)
    final_run = bool(final_allowed and CAT.is_final(waves))
    recs = []
    for j, cid in enumerate(K.CATALOG_IDS):
        fam = K.CATALOG_FAMILY_OF[cid]
        if fam in K.CATALOG_NOT_IMPLEMENTED:
            recs.append(not_implemented(cid))
        elif cid not in ids:
            recs.append(placeholder(cid))
        elif fam == "H17":
            recs.append(H17.evaluate(ctx, cid, STREAM_OFFSET + j, final_run))
        elif fam == "H22":
            recs.append(H22.evaluate(ctx, cid, STREAM_OFFSET + j))
        else:
            recs.append(evaluate(ctx, cid, STREAM_OFFSET + j))
    out = {"layer": "A4_CATALOG_SEPARATE", "n": K.CATALOG_N, "q": K.CATALOG_Q, "wavesEvaluated": waves, "final": False,
           "familyP": {}, "familyQ": {}, "admitted": [], "records": recs}
    if not final_run:
        return out
    p1 = stage1_pvalues(recs)
    lay1 = CAT.catalog_block(p1, {}, waves, K.CATALOG_Q)
    s2 = stage2_for_survivors(ctx, lay1["conf"], {r["configId"]: r for r in recs})
    lay = CAT.catalog_block(p1, s2, waves, K.CATALOG_Q)
    for r in recs:
        c = r["configId"]
        r["outcome"] = lay["outcome"][c]
        if c in s2:
            r["stage2"] = stage2_record(s2[c], lay["stage2"][c])
    out.update(final=True, familyP=lay["familyP"], familyQ=lay["familyQ"], admitted=lay["admitted"])
    return out


def stage2_for_survivors(ctx, survivors, stage1_recs):
    """Catalog-final step only: CONF blocks for the survivors of UNCONTAMINATED families (never for contaminated ones)."""
    out = {}
    for j, cid in enumerate(K.CATALOG_IDS):
        if cid not in survivors:
            continue
        if K.CATALOG_FAMILY_OF[cid] not in K.CATALOG_UNCONTAMINATED:
            continue
        gen = generator(ctx.params.seed, STREAM_OFFSET + 100 + j)
        blk = window_block(ctx, cid, "CONF", window_rows(ctx, cid, "CONF"), gen)
        d = (stage1_recs.get(cid) or {}).get("stage1") or {}
        same = (blk["icMean"] is not None and d.get("icMean") is not None
                and _sign(blk["icMean"]) == _sign(d["icMean"]) != 0)
        out[cid] = {"block": blk, "p": blk["pOneSided"] if blk["status"] == K.OK else 1.0, "sameSign": same,
                    "lb95": blk["icBoot95Low"], "lb95NetMonetizable": None}   # monetizable NET: commission PENDING
    return out
