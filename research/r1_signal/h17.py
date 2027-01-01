"""Amendment A4 section 3.1: H17 = contextual asymmetric payoff (wave A4-2), DESCRIPTIVE ONLY on every window (A4 section 6:
contaminated on the whole authentic Dev -> never a stage outcome; its family enters the catalog family gate with p = 1).

Contexts at t (H1 mid bars closing <= t, H4 grid, one open event per symbol at a time):
  H17.VCOMP.DX  sigma1h(12)/sigma1h(120) < 0.70 and r4 != 0 (Core vol_comp_breakout gate), d = sign(r4)
  H17.VEXP.DX   sigma1h(24)/sigma1h(240) > 1.25 and |donchian_24h| >= 0.8, d = sign(donchian_24h)
  H17.DON.DX    |donchian_24h| = 1, d = sign(donchian_24h)
  H17.SES.DX    UTC hour of t in [12, 16] and r4 != 0 (Core overlap_momentum gate), d = sign(r4)
Entry at the close of the bar closing at t, executable side (ASK long / BID short = mid * (1 +/- spread/2)).
Exit: port of src/Mxm.Core/CleanSlate/CausalAsymmetricExitPolicy.cs Step, rules 1, 2, 3 (Preregistered: break-even trigger
1.0*D0 -> stop = entry + C; chandelier on the executable close, bestClose - 1.0*D0; never relaxed; a target already crossed
by the current close is deferred), TimeStopMode Disabled (rule 4 off). Rule 5 (50% partial) needs volume >= 2 * min lot:
the A4 metrics are at min lot, so it never applies. Intrabar the stop in force BEFORE the close is checked first (gap at
the open fills at the open). No take-profit, no time exit: a position still open at the window edge is marked at the last
executable close <= edge and counted CENSORED.

Declared deviations (DIRECTOR M-1, 2027-01-01; to be registered): D0 = Core MultiFamilyCausalSignalEngine breakout candidate
stop (ComputeRealizedTailCalibratedStopFraction: lookback 24, sigma stop 2.5 * ATR24/close * sqrt(4/2), clamp
[0.0015, 0.15]) * entry, because the R1 job has no Core candidate stream; C = entry * (entry spread + slippage RT) / 1e4
(commission PENDING); executable intrabar extremes = mid extremes +/- half the bar's close spread; NET = BRUT - spread -
slippage (commission, swap, EUR conversion PENDING: netScope PARTIAL); EUR at min lot not published (eurConversion PENDING).

Statistic (descriptive): theta = mean NET per event (bps, equal weights); moving-block bootstrap of CALENDAR WEEKS (events of
the same entry week, all symbols, stay together), block = 2 weeks, B and seed of the frozen config; p = share of
(theta* - theta) >= theta; LB95(theta) published. R = E[MFE]/E[MAE] is reported, never a success criterion."""
from __future__ import annotations

import math
import statistics

from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import stats as ST
from research.r1_signal.rng import generator

CONTEXT_IDS = ("H17.VCOMP.DX", "H17.VEXP.DX", "H17.DON.DX", "H17.SES.DX")
BE_TRIGGER_D0 = 1.0                  # CausalAsymmetricExitConfig.Preregistered.BreakEvenTriggerD0Multiple
CHANDELIER_D0 = 1.0                  # .ChandelierD0Multiple
BLOCK_WEEKS = 2
STOP_VOL_MULT = 2.5                  # MultiFamilySignalConfig.StopVolatilityMultiple
STOP_LOOKBACK = 24                   # .BreakoutLongAtrBars
STOP_HORIZON_BARS = 4                # H4 event grid (A4 3.1: 'for the symbol and horizon')
MIN_STOP_FRAC, MAX_STOP_FRAC = 0.0015, 0.15
WEEK_OFFSET_DAYS = 3                 # 1970-01-01 is a Thursday -> Monday-based week index
HARD21 = 21
BLOCK_KEYS = ("window", "status", "nEvents", "nCensored", "censoredShare", "thetaNetBps", "thetaBoot95Low", "pOneSided",
              "seBootstrap", "ratioR", "mfeMeanBps", "maeMeanBps", "brutMeanBps", "spreadMeanBps", "slippageBps",
              "holdMedianH", "cyclesPerWeekMedian", "cyclesPerWeekP10", "weeksGe21", "weeksInWindow",
              "commissionStatus", "swapStatus", "netScope", "netMissingComponents")
WINDOWS_FINAL = ("DISC", "CONF")     # published (descriptive) only by the catalog-final run; stage-1 window = DISJ


def week_of(ms: int) -> int:
    return (ms // K.DAY_MS + WEEK_OFFSET_DAYS) // 7


def effective_window(win):
    """catalog.in_window bounds: 48 h embargo at internal boundaries; 2025-10-01 is the hard edge."""
    lo, hi = win
    emb = K.CATALOG_EMBARGO_HOURS * K.HOUR_MS
    return (lo + emb if lo > K.DEV_FROM_MS else lo), (hi - emb if hi < K.DEV_UNTIL_MS else hi)


def _atr(h, l, c, start, end):
    """Core MultiFamilyCausalSignalEngine.ComputeAverageTrueRange over [max(1, start), end]."""
    s, n = 0.0, 0
    for k in range(max(1, start), end + 1):
        tr = max(h[k] - l[k], abs(h[k] - c[k - 1]), abs(l[k] - c[k - 1]))
        if math.isfinite(tr) and tr >= 0.0:
            s += tr
            n += 1
    return s / n if n else 0.0


def stop_fraction(panel, s, i):
    """D0 / entry (declared deviation): Core breakout-candidate stop on the bars closing <= t (None when Core would not
    build the candidate's volatility: long ATR <= 1e-8)."""
    o, h, l, c = panel.o[s], panel.h[s], panel.l[s], panel.c[s]
    n = i + 1
    if n < STOP_LOOKBACK + 2:
        return None
    long_atr = _atr(h, l, c, n - 1 - STOP_LOOKBACK, n - 2)
    last = c[i]
    if not (math.isfinite(long_atr) and long_atr > 1e-8 and last > 0):
        return None
    sigma = STOP_VOL_MULT * (long_atr / last) * math.sqrt(STOP_HORIZON_BARS / 2.0)
    start = max(0, n - max(2, STOP_LOOKBACK))
    atr = _atr(h, l, c, start, n - 1)
    floor = 1.5 * (atr / last) if atr > 0 else 0.0
    exc = []
    for k in range(start, n):
        ref = o[k] if o[k] > 0 else last
        exc.append(max(max(0.0, h[k] - ref) / ref, max(0.0, ref - l[k]) / ref))
    exc.sort()
    q95 = exc[min(max(int(math.floor(0.95 * (len(exc) - 1))), 0), len(exc) - 1)]
    return min(max(max(sigma, floor, q95), MIN_STOP_FRAC), MAX_STOP_FRAC)


def context(panel, cid, s, t):
    """Direction d in {-1, +1} of the context at t, or 0 (no event) / None (not computable)."""
    i = panel.fresh_index(s, t)
    if i is None:
        return None
    c, h, l = panel.c[s], panel.h[s], panel.l[s]
    n = i + 1
    r4 = CF.simple_return(c, n, 4)
    sg = (r4 > 0) - (r4 < 0)
    if cid == "H17.VCOMP.DX":
        if n <= 120:
            return None
        s12, s120 = CF.return_std(c, n, 12), CF.return_std(c, n, 120)
        return sg if (s120 > 1e-6 and s12 / s120 < 0.70 and sg != 0) else 0
    if cid == "H17.SES.DX":
        if n <= 4:
            return None
        return sg if 12 <= (t // K.HOUR_MS) % 24 <= 16 else 0
    d24 = CF.donchian(h, l, c, n, 24)
    if d24 is None:
        return None
    dd = (d24 > 0) - (d24 < 0)
    if cid == "H17.DON.DX":
        return dd if abs(d24) == 1.0 else 0
    if cid == "H17.VEXP.DX":
        if n <= 240:
            return None
        s24, s240 = CF.return_std(c, n, 24), CF.return_std(c, n, 240)
        return dd if (s240 > 0 and s24 / s240 > 1.25 and abs(d24) >= 0.8) else 0
    raise ValueError("H17 context not implemented: " + cid)


def step(d, entry, d0, cost_cover, stop, best, armed, close):
    """CausalAsymmetricExitPolicy.Step rules 1-3, TimeStopMode Disabled. Returns (stop, best, armed)."""
    best = max(best, close) if d > 0 else min(best, close)
    if not armed and d * (best - entry) >= BE_TRIGGER_D0 * d0:
        armed = True
    if armed:
        be = entry + d * cost_cover
        ch = best - d * CHANDELIER_D0 * d0
        target = max(be, ch) if d > 0 else min(be, ch)
        tighter = target > stop if d > 0 else target < stop
        if tighter and d * (close - target) > 0:   # a target already crossed by the current close is deferred
            stop = target
    return stop, best, armed


def simulate(panel, s, i, d, edge):
    """One event from the close of bar i. Returns a dict of per-event values (never published individually) or None."""
    frac = stop_fraction(panel, s, i)
    if frac is None:
        return None
    o, h, l, c, sp, cm = panel.o[s], panel.h[s], panel.l[s], panel.c[s], panel.spr[s], panel.close_ms[s]
    entry = c[i] * (1.0 + d * sp[i] / 2e4)
    d0 = frac * entry
    cover = entry * (sp[i] + K.SLIPPAGE_BPS_RT) / 1e4
    stop, best, armed = entry - d * d0, entry, False
    mfe = mae = 0.0
    k = i + 1
    exit_px = exit_half = None
    exit_ms, censored = None, False
    while True:
        if k >= len(c) or cm[k] > edge:
            j = k - 1                                    # censoring at the edge: last executable close <= edge
            exit_half = sp[j] / 2e4
            exit_px = c[j] * (1.0 - d * exit_half)
            exit_ms, censored = cm[j], True
            break
        half = sp[k] / 2e4
        f = 1.0 - d * half                               # exit side: BID for a long, ASK for a short
        xo, xh, xl, xc = o[k] * f, h[k] * f, l[k] * f, c[k] * f
        fav, adv = (xh, xl) if d > 0 else (xl, xh)
        if d * (xo - stop) <= 0 or d * (adv - stop) <= 0:
            mae = max(mae, d * (entry - adv) / entry * 1e4)   # stop bar: adverse extreme included, favourable excluded
            exit_px = xo if d * (xo - stop) <= 0 else stop
            exit_half, exit_ms = half, cm[k]
            break
        mfe = max(mfe, d * (fav - entry) / entry * 1e4)
        mae = max(mae, d * (entry - adv) / entry * 1e4)
        stop, best, armed = step(d, entry, d0, cover, stop, best, armed, xc)
        k += 1
    gross_exec = d * (exit_px - entry) / entry * 1e4
    mid_exit = exit_px / (1.0 - d * exit_half)
    brut = d * (mid_exit - c[i]) / c[i] * 1e4
    return {"exitMs": exit_ms, "censored": censored, "mfe": mfe, "mae": mae, "brut": brut, "spread": brut - gross_exec,
            "net": gross_exec - K.SLIPPAGE_BPS_RT, "holdH": (exit_ms - cm[i]) / K.HOUR_MS}


def events(ctx, cid, win):
    """Non-overlapping events per symbol with entries in the effective window; edge = effective window end."""
    lo, hi = effective_window(win)
    out = []
    for s in ctx.panel.symbols:
        busy_until = None
        for t in ctx.times[4]:
            if not (lo <= t < hi):
                continue
            if busy_until is not None and t < busy_until:
                continue
            d = context(ctx.panel, cid, s, t)
            if not d:
                continue
            ev = simulate(ctx.panel, s, ctx.panel.fresh_index(s, t), d, hi)
            if ev is None:
                continue
            ev["entryMs"], ev["symbol"] = t, s
            out.append(ev)
            busy_until = ev["exitMs"] if not ev["censored"] else hi
    return out


def _null(label):
    b = dict.fromkeys(BLOCK_KEYS)
    b.update(window=label, status=K.SUPPRESSED, commissionStatus=K.PENDING, swapStatus=K.PENDING,
             netScope=K.NET_SCOPE, netMissingComponents=list(K.NET_MISSING_COMPONENTS))
    return b


def theta_bootstrap(evs, win, gen, B):
    """(theta, LB95, p, se) with calendar-week blocks (all weeks of the effective window, empty weeks included)."""
    lo, hi = effective_window(win)
    w0, w1 = week_of(lo), week_of(hi - 1)
    sums, cnts = [0.0] * (w1 - w0 + 1), [0] * (w1 - w0 + 1)
    for e in evs:
        w = week_of(e["entryMs"]) - w0
        sums[w] += e["net"]
        cnts[w] += 1
    T = len(sums)
    theta = sum(sums) / sum(cnts)
    l, k, starts = ST.block_starts(gen, T, BLOCK_WEEKS, B)
    ps, pc = [0.0], [0]
    for a, b in zip(sums, cnts):
        ps.append(ps[-1] + a)
        pc.append(pc[-1] + b)
    last = T - (k - 1) * l
    reps = []
    for row in starts:
        s_ = n_ = 0
        for j, st in enumerate(row):
            ln = l if j < k - 1 else last
            s_ += ps[st + ln] - ps[st]
            n_ += pc[st + ln] - pc[st]
        if n_ > 0:
            reps.append(s_ / n_)
    lo95, _ = ST.percentile_ci(reps, 0.025, 0.975)
    se = statistics.stdev(reps) if len(reps) > 1 else 0.0
    return theta, lo95, ST.one_sided_p(reps, theta), se


def window_block(ctx, cid, label, gen):
    from research.r1_signal.engine import _r
    win = {"DISJ": K.WIN_DISJ, "DISC": K.WIN_DISC, "CONF": K.WIN_CONF}[label]
    evs = events(ctx, cid, win)
    n = len(evs)
    if n < K.MIN_N_TRADES:
        b = _null(label)
        b["nEvents"] = n
        return b, evs
    lo, hi = effective_window(win)
    weeks = week_of(hi - 1) - week_of(lo) + 1
    per_week = [0] * weeks
    for e in evs:
        if not e["censored"]:
            per_week[week_of(min(e["exitMs"], hi - 1)) - week_of(lo)] += 1
    theta, lb, p, se = theta_bootstrap(evs, win, gen, ctx.params.B)
    mfe = sum(e["mfe"] for e in evs) / n
    mae = sum(e["mae"] for e in evs) / n
    ncens = sum(1 for e in evs if e["censored"])
    srt = sorted(per_week)
    b = _null(label)
    b.update(status=K.OK, nEvents=n, nCensored=ncens, censoredShare=_r(ncens / n, 6), thetaNetBps=_r(theta, 4),
             thetaBoot95Low=_r(lb, 4), pOneSided=_r(p, 6), seBootstrap=_r(se, 4),
             ratioR=_r(mfe / mae, 6) if mae > 0 else None, mfeMeanBps=_r(mfe, 4), maeMeanBps=_r(mae, 4),
             brutMeanBps=_r(sum(e["brut"] for e in evs) / n, 4), spreadMeanBps=_r(sum(e["spread"] for e in evs) / n, 4),
             slippageBps=K.SLIPPAGE_BPS_RT, holdMedianH=_r(statistics.median(e["holdH"] for e in evs), 3),
             cyclesPerWeekMedian=_r(statistics.median(srt), 3), cyclesPerWeekP10=_r(ST.quantile(srt, 0.10), 3),
             weeksGe21=sum(1 for v in per_week if v >= HARD21), weeksInWindow=weeks)
    return b, evs


def c2_check(ctx, cid, evs):
    """Look-ahead control: every context at the first event time is identical on the panel perturbed after t."""
    t = min(e["entryMs"] for e in evs)
    q = ctx.panel.perturbed_after(t)
    return all(context(ctx.panel, cid, s, t) == context(q, cid, s, t) for s in ctx.panel.symbols)


def evaluate(ctx, cid, stream, final):
    """One H17 id: stage-1 (DISJ) descriptive block; DISC / CONF descriptive blocks only in the catalog-final run."""
    from research.r1_signal import catalog_signals as CS
    stream_gen = generator(ctx.params.seed, stream)
    label = CS.stage1_label(cid)
    blk, evs = window_block(ctx, cid, label, stream_gen)
    ok = blk["status"] == K.OK
    desc = None
    if final:
        desc = {w: window_block(ctx, cid, w, stream_gen)[0] for w in WINDOWS_FINAL}
    return {"configId": cid, "family": CS.family_code(cid), "H": cid.rsplit(".", 1)[1], "wave": K.CATALOG_WAVE_OF[cid],
            "status": blk["status"], "stage1Window": label, "stage1": blk, "stage2": None, "outcome": None,
            "controls": {"c1PlaceboMean": None, "c1Pass": None, "c2LookaheadPass": c2_check(ctx, cid, evs) if ok else None},
            "descriptive": desc}
