"""R1 signal engine (spec 4): panel, Core-identical factors, signals H1..H8, targets, walk-forward, metrics, controls,
shrinkage, monetizable profit and cost cells. Deterministic, single process, stdlib only.

The engine never decides a verdict (spec 4.5): it publishes metrics only.
"""
from __future__ import annotations

import bisect
import math
import time

from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import stats as ST
from research.r1_signal.errors import fail, internal
from research.r1_signal.rng import generator

H_LABEL = {4: "H4", 8: "H8", 24: "D1"}
SESSION_GAP_H = 6                 # hour gaps > 6 h are session closures, not missing bars (declared deviation D-4)
MIN_RIDGE_ROWS = 30
HISTORICAL_SWAP_TERMS_D13 = None  # D13 dated historical swap terms: NOT collected => H8 + swap are PENDING (spec 4.2/5.4)
BASE_WINDOWS = (4, 24, 48, 72, 120, 240)
EVAL_FROM_MS = K.DEV_FROM_MS      # evaluation (targets) starts at Dev start; S5 bars are lookback only (spec 2.2)


class Params:
    """Computation parameters, taken from the verified frozen configuration (prereg.verify_config)."""

    def __init__(self, seed=K.SEED, B=K.BOOTSTRAP_B, q=K.BH_Q, perms=K.PLACEBO_PERMUTATIONS, m=K.BH_M):
        self.seed, self.B, self.q, self.perms, self.m = int(seed), int(B), float(q), int(perms), int(m)


def _r(v, nd):
    return None if v is None else round(float(v), nd)


# ---------------------------------------------------------------------------------------------------------- panel
class Panel:
    """bars: symbol -> time-ordered list of (open_ms, mid_o, mid_h, mid_l, mid_c, spread_bps) VALID bars."""

    def __init__(self, bars: dict):
        self.symbols = sorted(bars)
        self.cls = {s: K.ASSET_CLASS[s] for s in self.symbols}
        self.open, self.close_ms, self.c, self.h, self.l, self.spr, self.idx, self.miss = {}, {}, {}, {}, {}, {}, {}, {}
        self.o = {}
        for s in self.symbols:
            rows = bars[s]
            self.open[s] = [r[0] for r in rows]
            self.close_ms[s] = [r[0] + K.HOUR_MS for r in rows]
            self.o[s] = [r[1] for r in rows]
            self.h[s] = [r[2] for r in rows]
            self.l[s] = [r[3] for r in rows]
            self.c[s] = [r[4] for r in rows]
            self.spr[s] = [r[5] for r in rows]
            self.idx[s] = {cm: i for i, cm in enumerate(self.close_ms[s])}
            pref = [0]
            om = self.open[s]
            for j in range(1, len(om)):
                g = (om[j] - om[j - 1]) // K.HOUR_MS
                pref.append(pref[-1] + (g - 1 if 1 < g <= SESSION_GAP_H else 0))
            self.miss[s] = pref
        self._base, self._sig_all, self._med480, self._usdf = {}, {}, {}, {}
        self.ondemand = False

    # causality (Core L8 / L412): only bars with CloseTimeUtcMs <= t; 'fresh' = a bar closes exactly at t
    def last_le(self, s, t):
        j = bisect.bisect_right(self.close_ms[s], t) - 1
        return j if j >= 0 else None

    def fresh_index(self, s, t):
        return self.idx[s].get(t)

    def lookback_ok(self, s, n, N):
        """N bars of lookback before the current bar, <= 10% missing (fill <= 1 bar, prereg 3)."""
        lo = n - 1 - N
        if lo < 0:
            return False
        missing = self.miss[s][n - 1] - self.miss[s][lo]
        return missing <= K.MAX_MISSING_FRACTION * (N + missing)

    def base(self, s, t):
        key = (s, t)
        if key in self._base:
            return self._base[key]
        i = self.fresh_index(s, t)
        if i is None:
            self._base[key] = None
            return None
        n = i + 1
        c, hi, lo = self.c[s], self.h[s], self.l[s]
        b = {"n": n, "i": i}
        for L in BASE_WINDOWS:
            b["z%d" % L] = CF.norm_return(c, n, L) if self.lookback_ok(s, n, L) else None
        for W in (24, 72):
            b["d%d" % W] = CF.donchian(hi, lo, c, n, W) if self.lookback_ok(s, n, W - 1) else None
        b["sig24"] = CF.return_std(c, n, 24)
        if n > 72 and self.lookback_ok(s, n, 72):
            den = 0.0
            for k in range(1, 73):
                den += abs(c[n - k] - c[n - k - 1])
            b["er72"] = abs(c[n - 1] - c[n - 73]) / den if den > 0 else 0.0
        else:
            b["er72"] = None
        self._base[key] = b
        return b

    def vol_ratio(self, s, t):
        """H6 v = sigma1h(24) / median(sigma1h(24) over the last 480 bars of the symbol)."""
        b = self.base(s, t)
        if b is None:
            return None
        n = b["n"]
        if n < 480 + 25 or not self.lookback_ok(s, n, 504):
            return None
        if self.ondemand:
            win = sorted(CF.return_std(self.c[s], j + 1, 24) for j in range(n - 480, n))
            m = 0.5 * (win[239] + win[240])
            return b["sig24"] / m if m > 0 else None
        if s not in self._med480:
            sig = [CF.return_std(self.c[s], j + 1, 24) for j in range(len(self.c[s]))]
            med = [None] * len(sig)
            win = []
            for j, v in enumerate(sig):
                bisect.insort(win, v)
                if len(win) > 480:
                    win.remove(sig[j - 480])
                if len(win) == 480:
                    med[j] = 0.5 * (win[239] + win[240])
            self._sig_all[s], self._med480[s] = sig, med
        m = self._med480[s][n - 1]
        if m is None or m <= 0:
            return None
        return b["sig24"] / m

    def target(self, s, t, H):
        """r_fwd: first bar with close >= t+H within H+2 h, close strictly < OOS boundary (spec 2.1.5).
        Returns (r, y, spread_rt_bps, exit_close_ms, status, sigma_h) with status OK / MISSING / MISSING_OOS_BOUNDARY."""
        i = self.fresh_index(s, t)
        if i is None:
            return None
        cm = self.close_ms[s]
        due, limit = t + H * K.HOUR_MS, t + (H + K.TARGET_TOLERANCE_H) * K.HOUR_MS
        j = bisect.bisect_left(cm, due, i + 1)
        if j >= len(cm) or cm[j] > limit:
            return (None, None, None, None, "MISSING_OOS_BOUNDARY" if limit >= K.DEV_UNTIL_MS else "MISSING", None)
        if cm[j] >= K.DEV_UNTIL_MS:
            return (None, None, None, None, "MISSING_OOS_BOUNDARY", None)
        r = CF.safe_relative_return(self.c[s][j], self.c[s][i])
        sig = CF.return_std(self.c[s], i + 1, 24)
        y = CF.normalized_target(r, sig, H)
        spr = 0.5 * (self.spr[s][i] + self.spr[s][j])
        return (r, y, spr, cm[j], "OK", max(sig * math.sqrt(float(H)), K.TARGET_SIGMA_FLOOR))

    def usdf_x(self, L, t, excl):
        """H5 USDf leader predictor (prereg 4 F3): composite of signed FX returns over L bars, divided by its own sigma_L."""
        key = (L, t, excl)
        if key in self._usdf:
            return self._usdf[key]
        comps = [(s, sg) for s, sg in K.USDF_COMPONENTS if s != excl and s in self.idx]
        out = None
        if comps:
            rets = []
            ok = True
            for s, sg in comps:
                b = self.base(s, t)
                if b is None or b["n"] <= L or not self.lookback_ok(s, b["n"], L):
                    ok = False
                    break
                rets.append(sg * CF.simple_return(self.c[s], b["n"], L))
            if ok:
                hourly = []
                for k in range(L):
                    tau = t - k * K.HOUR_MS
                    vals = []
                    for s, sg in comps:
                        i = self.fresh_index(s, tau)
                        if i is None or i == 0 or self.close_ms[s][i - 1] != tau - K.HOUR_MS:
                            ok = False
                            break
                        vals.append(sg * CF.safe_relative_return(self.c[s][i], self.c[s][i - 1]))
                    if not ok:
                        break
                    hourly.append(sum(vals) / len(vals))
                if ok:
                    cnt = len(hourly)
                    if cnt < 2:
                        sd = 1e-4
                    else:
                        mu = sum(hourly) / cnt
                        sd = math.sqrt(sum((v - mu) ** 2 for v in hourly) / (cnt - 1))
                        sd = sd if (math.isfinite(sd) and sd > 1e-5) else 1e-5
                    out = (sum(rets) / len(rets)) / max(sd * math.sqrt(float(L)), 1e-5)
        self._usdf[key] = out
        return out

    def perturbed_after(self, t, factor=1.37):
        """C2: clone of the panel where every bar closing after t is perturbed (prices and spreads); time structure shared."""
        q = Panel.__new__(Panel)
        q.symbols, q.cls, q.open, q.close_ms, q.idx, q.miss = self.symbols, self.cls, self.open, self.close_ms, self.idx, self.miss
        q.c, q.h, q.l, q.spr, q.o = {}, {}, {}, {}, {}
        for s in self.symbols:
            j0 = bisect.bisect_right(self.close_ms[s], t)
            q.o[s] = self.o[s][:j0] + [v * factor for v in self.o[s][j0:]]
            q.c[s] = self.c[s][:j0] + [v * factor for v in self.c[s][j0:]]
            q.h[s] = self.h[s][:j0] + [v * factor for v in self.h[s][j0:]]
            q.l[s] = self.l[s][:j0] + [v * factor for v in self.l[s][j0:]]
            q.spr[s] = self.spr[s][:j0] + [v * factor for v in self.spr[s][j0:]]
        q._base, q._sig_all, q._med480, q._usdf = {}, {}, {}, {}
        q.ondemand = True
        return q


H_LAB = {4: "H4", 8: "H8", 24: "D1"}
SESSION_LIMITED_SHARE = 0.5      # declared rule: a horizon is session-limited for a symbol when < 50% of its grid times have a target


def target_coverage(panel) -> dict:
    """Declared per-symbol target coverage on the evaluation grid (COORDINATOR, after R0 run 53094501920: the .US equities
    have 0 R0 weeks with all horizons valid). A target exists only if a bar closes within [t+H, t+H+2h]; for instruments
    with a short cash session (US equities ~6.5 h) most H4 / H8 / D1 grid times cannot have one. This is a SESSION property
    of the preregistered target definition, published so that it never enters W0 as an unexplained artefact."""
    out = {}
    for s in sorted(panel.idx):
        if s not in K.SYMBOLS:
            continue
        row, limited = {}, []
        for H in K.HORIZONS:
            times = grid_times(H)
            anchors = ok = 0
            for t in times:
                v = panel.target(s, t, H)
                if v is None:
                    continue
                anchors += 1
                ok += v[4] == "OK"
            row[H_LAB[H]] = {"gridTimes": len(times), "anchors": anchors, "targetsOk": ok}
            if ok < SESSION_LIMITED_SHARE * len(times):
                limited.append(H_LAB[H])
        row["sessionLimitedH"] = limited
        out[s] = row
    return out


def grid_times(H, start=None, end=K.DEV_UNTIL_MS):
    start = EVAL_FROM_MS if start is None else start
    hours = K.EVAL_GRID_UTC[H]
    t = start - (start % K.DAY_MS)
    out = []
    while t < end:
        for hh in hours:
            x = t + hh * K.HOUR_MS
            if start <= x < end:
                out.append(x)
        t += K.DAY_MS
    return out


# --------------------------------------------------------------------------------------------------- signals
def _xs(panel, t, key, members=None):
    vals = {}
    for s in (members or panel.symbols):
        b = panel.base(s, t)
        if b is not None and b.get(key) is not None:
            vals[s] = b[key]
    return vals


def _xs_relative(panel, t, L, med):
    """H1: s = zL - MED(zL); MED over the symbols FRESH at t (Core L512-530 / L834-838), MED_c = class median
    (fallback MED_U when the class has < 3 valid symbols)."""
    z = _xs(panel, t, "z%d" % L)
    if not z:
        return {}
    mu = CF.median(list(z.values()))
    out = {}
    for s, v in z.items():
        m = mu
        if med == "MED_c":
            cv = [z[x] for x in z if panel.cls[x] == panel.cls[s]]
            if len(cv) >= 3:
                m = CF.median(cv)
        out[s] = v - m
    return out


def signals_at(panel, cfg, t, learned=None):
    """Raw signal per symbol at t ('+' = long). None/absent = symbol not usable at t."""
    hyp = cfg["hypothesis"]
    if hyp == "H1":
        return _xs_relative(panel, t, cfg["L"], cfg["med"])
    if hyp == "H2":
        base = _xs_relative(panel, t, 24, "MED_U")
        sg = (learned or {}).get("classSign", {})
        return {s: sg.get(panel.cls[s], 0) * v for s, v in base.items()}
    if hyp == "H3":
        return _xs(panel, t, "z%d" % cfg["L"])
    if hyp == "H4":
        return _xs(panel, t, "d%d" % cfg["W"])
    if hyp == "H5":
        model = (learned or {}).get("ridge", {})
        out = {}
        for s, (preds, mu, sd, beta) in model.items():
            xs = _h5_predictors(panel, cfg["L"], t, s, preds)
            if xs is None:
                continue
            out[s] = sum(bk * (x - m) / d for bk, x, m, d in zip(beta, xs, mu, sd))
        return out
    if hyp == "H6":
        base = _xs_relative(panel, t, 24, "MED_U")
        out = {}
        for s, v in base.items():
            vr = panel.vol_ratio(s, t)
            if vr is None:
                continue
            out[s] = v if vr >= 1.0 else cfg["kappa"] * v
        return out
    if hyp == "H7":
        qc = (learned or {}).get("erThreshold", {})
        out = {}
        for s, v in _xs(panel, t, "z48").items():
            b = panel.base(s, t)
            q = qc.get(panel.cls[s])
            if b["er72"] is None or q is None:
                continue
            out[s] = v * (1.0 if b["er72"] >= q else 0.0)
        return out
    if hyp == "H8":
        src = HISTORICAL_SWAP_TERMS_D13
        if src is None:
            return {}
        return _carry_signal(panel, t, cfg["H"], src)
    raise ValueError("unknown hypothesis " + hyp)


def _carry_signal(panel, t, H, terms):
    """H8 carry (prereg 4 F5); only reachable once D13 dated historical terms are pinned by amendment."""
    out = {}
    for s in panel.symbols:
        b = panel.base(s, t)
        row = terms.get(s) if isinstance(terms, dict) else None
        if b is None or row is None or panel.cls[s] == "EnergyCfd":
            continue
        diff = float(row.get("LongSwap") or 0) - float(row.get("ShortSwap") or 0)
        out[s] = diff * (H / 24.0) / max(b["sig24"] * math.sqrt(24.0) * 1e4, 1.0)
    return out


def _leader_x(panel, leader, L, t, target_symbol):
    if leader == "USDf":
        excl = target_symbol if any(target_symbol == c for c, _ in K.USDF_COMPONENTS) else None
        return panel.usdf_x(L, t, excl)
    if leader not in panel.idx:
        return None
    b = panel.base(leader, t)
    return None if b is None else b.get("z%d" % L)


def _h5_predictors(panel, L, t, s, preds):
    xs = []
    for k in preds:
        v = _leader_x(panel, k, L, t, s)
        if v is None:
            return None
        xs.append(v)
    return xs


def _solve(A, b):
    n = len(b)
    M = [row[:] + [b[i]] for i, row in enumerate(A)]
    for col in range(n):
        piv = max(range(col, n), key=lambda r: abs(M[r][col]))
        if abs(M[piv][col]) < 1e-15:
            return None
        M[col], M[piv] = M[piv], M[col]
        for r in range(n):
            if r != col:
                f = M[r][col] / M[col][col]
                for cc in range(col, n + 1):
                    M[r][cc] -= f * M[col][cc]
    return [M[i][n] / M[i][i] for i in range(n)]


# ------------------------------------------------------------------------------------------------ walk-forward
class Fold:
    def __init__(self, k, H, all_times):
        self.k, self.label = k, K.FOLD_LABELS[k]
        self.start, self.end = K.FOLD_STARTS_MS[k], K.FOLD_ENDS_MS[k]
        emb = K.EMBARGO_H[H] * K.HOUR_MS
        self.test = [t for t in all_times if self.start <= t < self.end]
        # purge (spec 3.2): drop (i,t) from training if t + H > start_test - embargo
        self.train = [t for t in all_times if EVAL_FROM_MS <= t < self.start and t + H * K.HOUR_MS <= self.start - emb]


def build_folds(H, times):
    return [Fold(k, H, times) for k in range(len(K.FOLD_LABELS))]


class Ctx:
    """Shared per-run state: panel, targets cache, counters."""

    def __init__(self, panel, params, terms_current=None):
        self.panel, self.params = panel, params
        self.terms_current = terms_current or {}
        self.times = {H: grid_times(H) for H in K.HORIZONS}
        self._tg = {}
        self.counters = {"targets_missing_oos_boundary": 0, "sections_skipped_lt8": 0, "s5_targets_evaluated": 0}
        self._boundary_seen = set()

    def tgt(self, s, t, H):
        key = (s, t, H)
        if key not in self._tg:
            v = self.panel.target(s, t, H)
            if v is not None and v[4] == "MISSING_OOS_BOUNDARY" and key not in self._boundary_seen:
                self._boundary_seen.add(key)
                self.counters["targets_missing_oos_boundary"] += 1
            self._tg[key] = v
        return self._tg[key]

    def section(self, sig, t, H):
        """Valid cross-section at t: symbols with a signal and a valid target; >= 8 symbols (prereg 3)."""
        if t < K.DEV_FROM_MS:
            self.counters["s5_targets_evaluated"] += len(sig)
        rows = []
        for s in sorted(sig):
            v = sig[s]
            if v is None or not math.isfinite(v):
                continue
            tg = self.tgt(s, t, H)
            if tg is None or tg[4] != "OK":
                continue
            rows.append((s, v, tg))
        if len(rows) < K.MIN_SECTION:
            self.counters["sections_skipped_lt8"] += 1
            return None
        return rows


def _ic(rows, net_cost=None, H=None):
    xs = [r[1] for r in rows]
    if net_cost is None:
        ys = [r[2][1] for r in rows]
    else:
        ys = []
        for s, v, tg in rows:
            sgn = (v > 0) - (v < 0)
            # prereg 3: y_net = [r_fwd - sign(s) * c_i / 1e4] / (sigma1h(24) * sqrt(H)), same floor as y (Core L671)
            ys.append((tg[0] - sgn * net_cost.get(s, 0.0) / 1e4) / tg[5])
    return CF.spearman(xs, ys)


def learn(ctx, cfg, fold):
    """Parameters estimated on the fold's training window only (prereg 5)."""
    p, H, hyp = ctx.panel, cfg["H"], cfg["hypothesis"]
    out = {}
    if hyp == "H2":
        by_cls = {}
        for t in fold.train:
            base = _xs_relative(p, t, 24, "MED_U")
            rows = ctx.section(base, t, H)
            if rows is None:
                continue
            for c in K.CLASSES:
                cr = [r for r in rows if p.cls[r[0]] == c]
                if len(cr) >= 3:
                    by_cls.setdefault(c, []).append(CF.spearman([r[1] for r in cr], [r[2][1] for r in cr]))
        sign = {}
        for c, ser in by_cls.items():
            tnw = CF.newey_west_tstat(ser, K.BLOCK_LEN[H])
            m = sum(ser) / len(ser)
            sign[c] = ((m > 0) - (m < 0)) if abs(tnw) >= 1.0 else 0
        out["classSign"] = sign
    elif hyp == "H5":
        ridge = {}
        for s in p.symbols:
            preds = [k for k in K.H5_LEADERS if k != s]
            X, Y = [], []
            for t in fold.train:
                tg = ctx.tgt(s, t, H)
                if tg is None or tg[4] != "OK":
                    continue
                xs = _h5_predictors(p, cfg["L"], t, s, preds)
                if xs is None:
                    continue
                X.append(xs)
                Y.append(tg[1])
            n = len(Y)
            if n < MIN_RIDGE_ROWS:
                continue
            q = len(preds)
            mu = [sum(r[j] for r in X) / n for j in range(q)]
            sd = [math.sqrt(sum((r[j] - mu[j]) ** 2 for r in X) / (n - 1)) for j in range(q)]
            if any(d <= 1e-12 for d in sd):
                continue
            Z = [[(r[j] - mu[j]) / sd[j] for j in range(q)] for r in X]
            lam = 0.5 * n
            A = [[sum(z[a] * z[b] for z in Z) + (lam if a == b else 0.0) for b in range(q)] for a in range(q)]
            rhs = [sum(z[a] * y for z, y in zip(Z, Y)) for a in range(q)]
            beta = _solve(A, rhs)
            if beta is not None:
                ridge[s] = (preds, mu, sd, beta)
        out["ridge"] = ridge
    elif hyp == "H7":
        ers = {}
        for t in fold.train:
            sig = _xs(p, t, "z48")
            for s in sig:
                b = p.base(s, t)
                tg = ctx.tgt(s, t, H)
                if b["er72"] is None or tg is None or tg[4] != "OK":
                    continue
                ers.setdefault(p.cls[s], []).append(b["er72"])
        out["erThreshold"] = {c: CF.median(v) for c, v in ers.items() if v}
    # cost c_i (prereg 3): median round-trip cost of the symbol on the fold's training window
    spreads = {}
    for t in fold.train:
        for s in p.symbols:
            tg = ctx.tgt(s, t, H)
            if tg is not None and tg[4] == "OK":
                spreads.setdefault(s, []).append(tg[2])
    out["cost"] = {s: CF.median(v) + K.SLIPPAGE_BPS_RT for s, v in spreads.items()}
    return out


def calibrate(ctx, cfg, fold, learned, rows_by_t=None):
    """Shrinkage K1..K4 per class on the fold's training window (prereg 8)."""
    p, H = ctx.panel, cfg["H"]
    groups = {}
    for t in fold.train:
        rows = rows_by_t.get(t) if rows_by_t is not None else ctx.section(signals_at(p, cfg, t, learned), t, H)
        if rows is None:
            continue
        sc = ST.normal_scores([r[1] for r in rows])
        per = {}
        for (s, v, tg), z in zip(rows, sc):
            per.setdefault(p.cls[s], []).append((z, tg[1]))
        for c, g in per.items():
            groups.setdefault(c, []).append(g)
    est, npairs = {}, {}
    for c in K.CLASSES:
        if c not in groups:
            continue
        beta, se, n = ST.hac_slope(groups[c], K.BLOCK_LEN[H])
        if beta is not None and se is not None and se > 0:
            est[c] = (beta, se)
            npairs[c] = sum(len(g) for g in groups[c])
    if not est:
        return {}
    C = len(est)
    b2 = [b * b for b, _ in est.values()]
    s2 = [s * s for _, s in est.values()]
    tau2 = max(0.0, sum(b2) / C - sum(s2) / C)
    js = None
    if C >= 3 and sum(b2) > 0:
        js = max(0.0, 1.0 - (C - 2) * (sum(s2) / C) / sum(b2))
    out = {}
    for c, (b, s) in est.items():
        post = b * tau2 / (tau2 + s * s) if (tau2 + s * s) > 0 else 0.0
        sdp = math.sqrt(tau2 * s * s / (tau2 + s * s)) if (tau2 + s * s) > 0 else 0.0
        k2 = js * b if js is not None else post
        k4 = max(0.0, post - K.Z80 * sdp)
        out[c] = {"betaHat": b, "seHac": s, "K1": b, "K2": k2, "K3": post, "K4": k4, "n": npairs[c]}
    return out


# ------------------------------------------------------------------------------------------------- per config
def _fold_status(n):
    return K.OK if n >= K.MIN_N_FOLD_SECTIONS else K.SUPPRESSED


def evaluate_config(ctx, cfg, config_index):
    p, H, cid, params = ctx.panel, cfg["H"], cfg["configId"], ctx.params
    hl = H_LABEL[H]
    if cid in K.PENDING_CONFIG_IDS:
        h8_source = HISTORICAL_SWAP_TERMS_D13
        if h8_source is None:
            return _pending_records(p, cfg)
    folds = build_folds(H, ctx.times[H])
    gen = generator(params.seed, config_index)
    fold_recs, test_series, test_rows_all, net_rows, ic_train = [], [], [], [], []
    calib_last, learned_by_fold = {}, []
    for f in folds:
        lr = learn(ctx, cfg, f)
        learned_by_fold.append(lr)
        tr = []
        train_rows = {}
        for t in f.train:
            rows = ctx.section(signals_at(p, cfg, t, lr), t, H)
            train_rows[t] = rows
            if rows is not None:
                tr.append(_ic(rows))
        te = []
        for t in f.test:
            rows = ctx.section(signals_at(p, cfg, t, lr), t, H)
            if rows is None:
                continue
            ic = _ic(rows)
            te.append(ic)
            test_series.append((t, ic, f.k))
            test_rows_all.append((t, rows, f.k))
            net_rows.append((t, _ic(rows, lr["cost"], H)))
        cal = calibrate(ctx, cfg, f, lr, train_rows)
        calib_last = cal
        lr["calibration"] = cal
        icte = sum(te) / len(te) if te else None
        ictr = sum(tr) / len(tr) if tr else None
        st = _fold_status(len(te))
        fold_recs.append({"configId": cid, "fold": f.label,
                          "icSpearmanMeanTest": _r(icte, 6) if st == K.OK else None, "nSectionsTest": len(te),
                          "icTrain": _r(ictr, 6) if (st == K.OK and len(tr) >= K.MIN_N_FOLD_SECTIONS) else None,
                          "nSectionsTrain": len(tr),
                          "icRealized": _r(icte, 6) if st == K.OK else None, "status": st})
        if ictr is not None and len(tr) >= K.MIN_N_FOLD_SECTIONS:
            ic_train.append(ictr)
    series = [x[1] for x in test_series]
    T = len(series)
    rec = {"configId": cid, "family": cfg["family"], "H": hl}
    cells = _cell_records(p, cfg, test_rows_all)
    if T < K.MIN_N_FOLD_SECTIONS:
        rec.update(_null_metrics(cid))
        rec["status"] = K.SUPPRESSED
        rec["nSectionsTotal"] = T
        rec["foldsPositive"] = sum(1 for fr in fold_recs if (fr["icSpearmanMeanTest"] or 0) > 0)
        rec["monetizable"] = _monetizable_null(0)
        rec["controls"] = {"c1PlaceboMean": None, "c1Pass": None, "c2LookaheadPass": None, "c3ShiftedIc": None}
        return {"config": rec, "folds": fold_recs, "cells": cells, "p": 1.0, "c2": (folds, learned_by_fold)}
    ic = sum(series) / T
    plan = ST.block_starts(gen, T, K.BLOCK_LEN[H], params.B)
    reps = ST.bootstrap_means(series, plan)
    lo95, hi95 = ST.percentile_ci(reps, 0.025, 0.975)
    lo80, hi80 = ST.percentile_ci(reps, 0.10, 0.90)
    pval = ST.one_sided_p(reps, ic)
    nets = [x[1] for x in net_rows]
    icnet = sum(nets) / T
    net_lo = ST.percentile_ci(ST.bootstrap_means(nets, plan), 0.025, 0.975)[0]
    tr_mean = sum(ic_train) / len(ic_train) if ic_train else None
    rho = rho_lo = rho_hi = None
    if tr_mean is not None and abs(tr_mean) > 1e-12:
        rho = ic / tr_mean
        rr = [m / tr_mean for m in reps]
        rho_lo, rho_hi = ST.percentile_ci(rr, 0.025, 0.975)
    # pooled IC (Pearson of normal scores vs y) and P(favourable)
    zs, ys = [], []
    kg = ng = kn = nn = 0
    for t, rows, k in test_rows_all:
        sc = ST.normal_scores([r[1] for r in rows])
        cost = learned_by_fold[k]["cost"]
        for (s, v, tg), z in zip(rows, sc):
            zs.append(z)
            ys.append(tg[1])
            if v != 0:
                sgn = 1 if v > 0 else -1
                ng += 1
                kg += 1 if sgn * tg[0] > 0 else 0
                nn += 1
                kn += 1 if sgn * tg[0] > cost.get(s, 0.0) / 1e4 else 0
    pooled = ST.pearson(zs, ys)
    pg = (kg / ng) if ng else None
    pgl, pgh = ST.wilson(kg, ng)
    pn = (kn / nn) if nn else None
    pnl, pnh = ST.wilson(kn, nn)
    pfav_status = K.OK if ng >= K.MIN_N_CELL_IC else K.SUPPRESSED      # spec 6.3: P(favourable) needs n >= 200
    if pfav_status != K.OK:
        pg = pgl = pgh = pn = pnl = pnh = None
    # placebo C1 (200 permutations, generator stream continues after the bootstrap plan)
    c1 = placebo(gen, test_rows_all, params.perms)
    c3 = shifted_ic(ctx, cfg, test_rows_all, learned_by_fold)
    c2 = None   # filled by run() (grouped C2 pass, one perturbed panel per probe time)
    shrink = {}
    for c, v in sorted(calib_last.items()):
        b = v["betaHat"]
        if v["n"] < K.MIN_N_CELL_IC:      # spec 6.3: shrinkage per class needs n >= 200
            shrink[c] = {"betaHat": None, "seHac": None, "n": v["n"], "status": K.SUPPRESSED}
            for kk in ("K1", "K2", "K3", "K4"):
                shrink[c][kk] = {"beta": None, "rhoK": None}
            continue
        shrink[c] = {"betaHat": _r(b, 6), "seHac": _r(v["seHac"], 6), "n": v["n"], "status": K.OK}
        for kk in ("K1", "K2", "K3", "K4"):
            shrink[c][kk] = {"beta": _r(v[kk], 6), "rhoK": _r(v[kk] / b, 6) if abs(b) > 1e-12 else None}
    overfit = (rho is None) or rho < 0.5 or any(
        (v["K4"] / v["betaHat"] if abs(v["betaHat"]) > 1e-12 else 0.0) > rho for v in calib_last.values())
    mon = monetizable(ctx, cfg, test_rows_all, learned_by_fold, plan)
    rec.update({"status": K.OK, "icRealized": _r(ic, 6), "icBoot95Low": _r(lo95, 6), "icBoot95High": _r(hi95, 6),
                "icBoot80Low": _r(lo80, 6), "icBoot80High": _r(hi80, 6), "pOneSided": _r(pval, 6), "qBh": None,
                "bhPass": False, "tNeweyWest": _r(CF.newey_west_tstat(series, K.BLOCK_LEN[H]), 6), "icNet": _r(icnet, 6),
                "icNetBoot95Low": _r(net_lo, 6), "icPooled": _r(pooled, 6), "pFavGross": _r(pg, 6),
                "pFavGrossWilson95Low": _r(pgl, 6), "pFavGrossWilson95High": _r(pgh, 6), "pFavNet": _r(pn, 6),
                "pFavNetWilson95Low": _r(pnl, 6), "pFavNetWilson95High": _r(pnh, 6), "pFavN": ng, "pFavStatus": pfav_status,
                "foldsPositive": sum(1 for fr in fold_recs if fr["icSpearmanMeanTest"] is not None and fr["icSpearmanMeanTest"] > 0),
                "nSectionsTotal": T, "icTrainMean": _r(tr_mean, 6), "rhoObs": _r(rho, 6), "rhoObsBoot95Low": _r(rho_lo, 6),
                "rhoObsBoot95High": _r(rho_hi, 6), "shrinkage": shrink, "overfitRisk": bool(overfit),
                "controls": {"c1PlaceboMean": _r(c1, 6), "c1Pass": abs(c1) < 0.005, "c2LookaheadPass": c2,
                             "c3ShiftedIc": _r(c3, 6)},
                "monetizable": mon})
    return {"config": rec, "folds": fold_recs, "cells": cells, "p": pval, "c2": (folds, learned_by_fold)}


def _null_metrics(cid):
    keys = ("icRealized", "icBoot95Low", "icBoot95High", "icBoot80Low", "icBoot80High", "qBh", "tNeweyWest", "icNet",
            "icNetBoot95Low", "icPooled", "pFavGross", "pFavGrossWilson95Low", "pFavGrossWilson95High", "pFavNet",
            "pFavNetWilson95Low", "pFavNetWilson95High", "icTrainMean", "rhoObs", "rhoObsBoot95Low", "rhoObsBoot95High")
    d = {k: None for k in keys}
    d.update({"pOneSided": 1.0, "bhPass": False, "foldsPositive": 0, "nSectionsTotal": 0, "shrinkage": {},
              "overfitRisk": True, "pFavN": 0, "pFavStatus": K.SUPPRESSED})
    return d


def _pending_records(p, cfg, status=K.PENDING):
    cid, hl = cfg["configId"], H_LABEL[cfg["H"]]
    rec = {"configId": cid, "family": cfg["family"], "H": hl, "status": status}
    rec.update(_null_metrics(cid))
    rec["overfitRisk"] = False
    rec["pFavStatus"] = status
    rec["controls"] = {"c1PlaceboMean": None, "c1Pass": None, "c2LookaheadPass": None, "c3ShiftedIc": None}
    rec["monetizable"] = _monetizable_null(0, pending=True)
    rec["monetizable"]["status"] = status
    folds = [{"configId": cid, "fold": lab, "icSpearmanMeanTest": None, "nSectionsTest": 0, "icTrain": None,
              "nSectionsTrain": 0, "icRealized": None, "status": status} for lab in K.FOLD_LABELS]
    cells = [{"configId": cid, "symbol": s, "H": hl, "n": 0, "icPooledSymbol": None, "status": status} for s in p.symbols]
    return {"config": rec, "folds": folds, "cells": cells, "p": 1.0}


def _cell_records(p, cfg, test_rows_all):
    per = {}
    for t, rows, k in test_rows_all:
        sc = ST.normal_scores([r[1] for r in rows])
        for (s, v, tg), z in zip(rows, sc):
            per.setdefault(s, ([], []))
            per[s][0].append(z)
            per[s][1].append(tg[1])
    out = []
    for s in sorted(per):
        zs, ys = per[s]
        n = len(zs)
        ok = n >= K.MIN_N_CELL_IC
        out.append({"configId": cfg["configId"], "symbol": s, "H": H_LABEL[cfg["H"]], "n": n,
                    "icPooledSymbol": _r(ST.pearson(zs, ys), 6) if ok else None, "status": K.OK if ok else K.SUPPRESSED})
    return out


def placebo(gen, test_rows_all, perms):
    """C1: permute the signal across symbols at every t; mean IC over t, averaged over permutations."""
    prepared = []
    for t, rows, k in test_rows_all:
        rs = CF.average_ranks([r[1] for r in rows])
        ry = CF.average_ranks([r[2][1] for r in rows])
        n = len(rs)
        sx, sy = sum(rs), sum(ry)
        dx = n * sum(a * a for a in rs) - sx * sx
        dy = n * sum(b * b for b in ry) - sy * sy
        prepared.append((rs, ry, n, sx, sy, dx, dy))
    if not prepared:
        return 0.0
    tot = 0.0
    for _ in range(perms):
        acc = 0.0
        for rs, ry, n, sx, sy, dx, dy in prepared:
            perm = list(rs)
            gen.shuffle(perm)
            if n < 3 or dx <= 1e-12 or dy <= 1e-12:
                continue
            sxy = 0.0
            for a, b in zip(perm, ry):
                sxy += a * b
            r = (n * sxy - sx * sy) / math.sqrt(dx * dy)
            acc += max(-1.0, min(1.0, r))
        tot += acc / len(prepared)
    return tot / perms


def shifted_ic(ctx, cfg, test_rows_all, learned_by_fold):
    """C3: IC of s(t - H) against y(t) on the test sections (reported only)."""
    p, H = ctx.panel, cfg["H"]
    vals = []
    for t, rows, k in test_rows_all:
        prev = signals_at(p, cfg, t - H * K.HOUR_MS, learned_by_fold[k])
        rr = [(s, prev[s], tg) for s, v, tg in rows if prev.get(s) is not None]
        if len(rr) >= K.MIN_SECTION:
            vals.append(_ic(rr))
    return sum(vals) / len(vals) if vals else None


def c2_probes(folds):
    """C2 internal sample: the first test time of every fold."""
    return [f.test[0] for f in folds if f.test]


def c2_check(ctx, cfg, folds, learned_by_fold, perturbed=None):
    """C2: the signal at t recomputed after perturbing every bar closing after t must be bit-identical."""
    p = ctx.panel
    for f, lr in zip(folds, learned_by_fold):
        if not f.test:
            continue
        t = f.test[0]
        a = signals_at(p, cfg, t, lr)
        q = perturbed[t] if perturbed is not None else p.perturbed_after(t)
        b = signals_at(q, cfg, t, lr)
        if a != b:
            return False
    return True


def c2_grouped(ctx, pending):
    """Run C2 for many configurations with one perturbed panel per probe time (memory bounded)."""
    probes = sorted({t for cfg, folds, lr, rec in pending for t in c2_probes(folds)})
    res = {cfg["configId"]: True for cfg, folds, lr, rec in pending}
    for t in probes:
        q = ctx.panel.perturbed_after(t)
        for cfg, folds, lr, rec in pending:
            for f, l in zip(folds, lr):
                if f.test and f.test[0] == t:
                    if signals_at(ctx.panel, cfg, t, l) != signals_at(q, cfg, t, l):
                        res[cfg["configId"]] = False
        del q
    for cfg, folds, lr, rec in pending:
        rec["controls"]["c2LookaheadPass"] = res[cfg["configId"]]


def monetizable(ctx, cfg, test_rows_all, learned_by_fold, plan):
    """Prereg 6.5 / spec 5.3: admit (i,t) iff 0.798 * IC_cal(K4, class) * sigma_H > c_i; one position per symbol; min lot.
    BRUT, spread, slippage, commission, swap and NET are reported separately (sums over the test period, bps)."""
    p, H = ctx.panel, cfg["H"]
    open_until = {}
    gross = spread = slip = 0.0
    n = 0
    per_t = {}
    weekly, monthly = {}, {}
    for t, rows, k in test_rows_all:
        cal = learned_by_fold[k].get("calibration", {})
        cost = learned_by_fold[k]["cost"]
        for s, v, tg in rows:
            if v == 0:
                continue
            c = cal.get(p.cls[s])
            if c is None:
                continue
            b = p.base(s, t)
            sig_h = b["sig24"] * math.sqrt(float(H))
            ci = cost.get(s)
            if ci is None or not (0.798 * c["K4"] * sig_h > ci / 1e4):
                continue
            if open_until.get(s, 0) > t:
                continue
            open_until[s] = tg[3]
            sgn = 1 if v > 0 else -1
            g = sgn * tg[0] * 1e4
            net = g - tg[2] - K.SLIPPAGE_BPS_RT
            gross += g
            spread += tg[2]
            slip += K.SLIPPAGE_BPS_RT
            n += 1
            per_t[t] = per_t.get(t, 0.0) + net
            wk = (t - 345_600_000) // (7 * K.DAY_MS)   # ISO week index (Monday 00:00 UTC; epoch day 4 = Monday)
            weekly.setdefault(wk, [0, 0.0])
            weekly[wk][0] += 1
            weekly[wk][1] += net
            monthly[k] = monthly.get(k, 0.0) + net
    first, last = K.FOLD_STARTS_MS[0], K.DEV_UNTIL_MS
    w0 = -(-(first - 345_600_000) // (7 * K.DAY_MS))
    w1 = (last - 345_600_000) // (7 * K.DAY_MS)
    eligible = list(range(w0, w1))
    if n < K.MIN_N_TRADES:
        return _monetizable_null(n)
    net_total = gross - spread - slip
    series = [per_t.get(x[0], 0.0) for x in test_rows_all]
    lo = ST.percentile_ci(ST.bootstrap_sums(series, plan), 0.025, 0.975)[0]
    cyc = sum(weekly.get(w, [0, 0.0])[0] for w in eligible)
    return {"grossBps": _r(gross, 3), "grossEur": None, "spreadBps": _r(spread, 3), "commissionBps": None,
            "slippageBps": _r(slip, 3), "swapSignedBps": None, "netBps": _r(net_total, 3), "netBpsBoot95Low": _r(lo, 3),
            "netEur": None, "netEurBoot95Low": None,
            "cyclesPerWeek": _r(cyc / len(eligible), 6) if eligible else None,
            "weeksGe21": sum(1 for w in eligible if weekly.get(w, [0, 0.0])[0] >= 21), "eligibleWeeks": len(eligible),
            "sharePositiveWeeks": _r(sum(1 for w in eligible if weekly.get(w, [0, 0.0])[1] > 0) / len(eligible), 6) if eligible else None,
            "sharePositiveMonths": _r(sum(1 for k in range(len(K.FOLD_LABELS)) if monthly.get(k, 0.0) > 0) / len(K.FOLD_LABELS), 6),
            "nTrades": n, "status": K.OK, "eurStatus": K.PENDING, "commissionStatus": K.PENDING, "swapStatus": K.PENDING,
            "netScope": K.NET_SCOPE, "netMissingComponents": list(K.NET_MISSING_COMPONENTS)}


def _monetizable_null(n, pending=False):
    return {"grossBps": None, "grossEur": None, "spreadBps": None, "commissionBps": None, "slippageBps": None,
            "swapSignedBps": None, "netBps": None, "netBpsBoot95Low": None, "netEur": None, "netEurBoot95Low": None,
            "cyclesPerWeek": None, "weeksGe21": None, "eligibleWeeks": None, "sharePositiveWeeks": None,
            "sharePositiveMonths": None, "nTrades": n, "status": K.PENDING if pending else K.SUPPRESSED,
            "eurStatus": K.PENDING, "commissionStatus": K.PENDING, "swapStatus": K.PENDING,
            "netScope": K.NET_SCOPE, "netMissingComponents": list(K.NET_MISSING_COMPONENTS)}


# ------------------------------------------------------------------------------------------------- cost cells
def _swap_bps(src, s):
    row = src.get(s) if isinstance(src, dict) else None
    if not row:
        return None
    return float(row.get("LongSwap") or 0), float(row.get("ShortSwap") or 0)


def cost_cells(ctx):
    """Spec 5.4: per (symbol x H) p10/p50/p90 + n over all Dev evaluation moments with a valid target."""
    p = ctx.panel
    out = []
    swap_source = HISTORICAL_SWAP_TERMS_D13
    for H in K.HORIZONS:
        for s in p.symbols:
            spr = []
            for t in ctx.times[H]:
                tg = ctx.tgt(s, t, H)
                if tg is not None and tg[4] == "OK":
                    spr.append(tg[2])
            n = len(spr)
            if n == 0:
                continue
            ok = n >= K.MIN_N_COST
            ss = sorted(spr)

            def q3(vals):
                return {"p10": _r(ST.quantile(vals, 0.10), 3), "p50": _r(ST.quantile(vals, 0.50), 3), "p90": _r(ST.quantile(vals, 0.90), 3)}
            sp = dict(q3(ss) if ok else {"p10": None, "p50": None, "p90": None}, n=n, status=K.OK if ok else K.SUPPRESSED)
            sl = dict({"p10": K.SLIPPAGE_BPS_RT, "p50": K.SLIPPAGE_BPS_RT, "p90": K.SLIPPAGE_BPS_RT} if ok else {"p10": None, "p50": None, "p90": None},
                      n=n, status=K.OK if ok else K.SUPPRESSED)
            sw = _swap_bps(swap_source, s) if swap_source is not None else None
            if sw is None:
                swap = {side: {"p10": None, "p50": None, "p90": None, "n": 0, "status": K.PENDING} for side in ("long", "short")}
            else:
                swap = {side: {"p10": _r(v, 3), "p50": _r(v, 3), "p90": _r(v, 3), "n": n, "status": K.OK}
                        for side, v in (("long", sw[0]), ("short", sw[1]))}
            crt = [v + K.SLIPPAGE_BPS_RT for v in ss]
            out.append({"symbol": s, "H": H_LABEL[H], "spreadBps": sp,
                        "commissionBps": {"p10": None, "p50": None, "p90": None, "n": 0, "status": K.PENDING},
                        "slippageBps": sl, "swapSignedBps": swap,
                        "cRoundTripBps": {"p50": _r(ST.quantile(crt, 0.5), 3) if ok else None, "n": n,
                                          "status": K.OK if ok else K.SUPPRESSED}})
    return out


# ------------------------------------------------------------------------------------------- Core equivalent
CORE_FACTOR_OF = {}
for _c in K.CONFIGS:
    if _c["configId"] in K.CORE_EQUIVALENT_IDS:
        CORE_FACTOR_OF[_c["configId"]] = (("xs%d" % _c["L"]) if _c["hypothesis"] == "H1" else
                                         ("ts%d" % _c["L"]) if _c["hypothesis"] == "H3" else ("dn%d" % _c["W"]), _c["H"])


def core_equivalent(ctx):
    """Spec 4.4.2: raw factor -> causal per-symbol EWMA standardization exactly as Core L628 (at every hourly step) ->
    pooled Spearman on float32 rank buffers with Core's deterministic replacement (L324-354) on the R1 grid/target.
    Remaining declared differences vs native Core: R1 grid (diff 3) and the H+2 h target limit (diff 4)."""
    p = ctx.panel
    factors = ("xs24", "xs120", "ts48", "ts120", "ts240", "dn24", "dn72")
    stats = {(s, f): CF.EwmaStat() for s in p.symbols for f in factors}
    accs = {(f, H): CF.RankAccumulator() for f in factors for H in K.HORIZONS}
    grid = {H: set(ctx.times[H]) for H in K.HORIZONS}
    hours = sorted({cm for s in p.symbols for cm in p.close_ms[s] if cm <= K.DEV_UNTIL_MS})
    for tau in hours:
        fresh = [s for s in p.symbols if tau in p.idx[s]]
        raw = {}
        r24, r120 = {}, {}
        for s in fresh:
            n = p.idx[s][tau] + 1
            c = p.c[s]
            a = CF.norm_return(c, n, 24)
            b = CF.norm_return(c, n, 120)
            if a is not None:
                r24[s] = a
            if b is not None:
                r120[s] = b
            raw[s] = {"ts48": CF.tsmom(c, n, 48), "ts120": b, "ts240": CF.tsmom(c, n, 240),
                      "dn24": CF.donchian(p.h[s], p.l[s], c, n, 24), "dn72": CF.donchian(p.h[s], p.l[s], c, n, 72)}
        m24 = CF.median(list(r24.values())) if r24 else math.nan
        m120 = CF.median(list(r120.values())) if r120 else math.nan
        for s in fresh:
            raw[s]["xs24"] = (r24[s] - m24) if (s in r24 and math.isfinite(m24)) else None
            raw[s]["xs120"] = (r120[s] - m120) if (s in r120 and math.isfinite(m120)) else None
            for f in factors:
                v = raw[s][f]
                if v is None or not math.isfinite(v):
                    continue
                z = CF.standardize_and_update_causal(stats[(s, f)], v)
                if not math.isfinite(z) or tau < K.DEV_FROM_MS:
                    continue
                for H in K.HORIZONS:
                    if tau in grid[H]:
                        tg = ctx.tgt(s, tau, H)
                        if tg is not None and tg[4] == "OK":
                            accs[(f, H)].add(z, tg[1])
    out = {}
    for cid, (f, H) in CORE_FACTOR_OF.items():
        a = accs[(f, H)]
        out[cid] = (CF.spearman(a.zs, a.ys), a.n_obs)
    return out


# ------------------------------------------------------------------------------------------------- run
def placeholder_record(cid):
    """A2/A3 waves: an id NOT evaluated in this run -> interim p = 1, no values, no verdict."""
    fam = K.A2_FAMILY.get(cid) or next((c["family"] for c in K.CONFIGS + K.H9_CONFIGS if c["configId"] == cid), "")
    h = next((c["H"] for c in K.CONFIGS + K.H9_CONFIGS if c["configId"] == cid), None)
    return {"configId": cid, "family": fam, "H": H_LABEL[h] if h else cid.rsplit(".", 1)[1], "wave": K.WAVE_OF[cid],
            "status": K.NOT_EVALUATED, "pOneSided": 1.0, "qBh": None, "bhPass": False, "verdictWindow": K.verdict_window(cid)}


def bh_block(configs, pvals, waves_present, q):
    """A2/A3: ONE BH over all 104 ids, computed ONCE and only when every wave is present (FINAL run). Any other run is
    INTERIM: p = 1 for ids not evaluated, NO q-value / bhPass / verdict is published."""
    final = tuple(sorted(waves_present)) == tuple(sorted(K.WAVES))
    if final:
        fam_ids = list(K.FINAL_IDS)
        family = [pvals.get(c, 1.0) for c in fam_ids]
        qmap = dict(zip(fam_ids, ST.bh_qvalues(family)))
    for rec in configs:
        if final and rec["status"] == K.OK:
            q_ = qmap.get(rec["configId"])
            rec["qBh"], rec["bhPass"] = _r(q_, 6), q_ is not None and q_ <= q
        else:
            rec["qBh"], rec["bhPass"] = None, False
            if rec["status"] in (K.PENDING, K.PENDING_COST):
                rec["pOneSided"] = 1.0
    return {"m": len(K.FINAL_IDS), "q": q, "runKind": K.RUN_FINAL if final else K.RUN_INTERIM, "final": final,
            "wavesEvaluated": [w for w in K.WAVES if w in waves_present]}


def run(panel, params, config_ids=None, terms_current=None, with_core_equivalent=True, with_costs=True, wave="W0"):
    """Compute the configurations of one wave (default W0) or an explicit subset; returns the aggregate building blocks."""
    if config_ids is None and wave not in K.IMPLEMENTED_WAVES:
        internal("wave_not_implemented:" + str(wave))     # job capability, never a statement about the data
    ctx = Ctx(panel, params, terms_current)
    ids = list(config_ids) if config_ids is not None else list(K.wave_ids(wave))
    configs, folds, cells, pvals, c2_pending = [], [], [], {}, []
    for idx, cfg in enumerate(K.CONFIGS):
        if cfg["configId"] not in ids:
            continue
        r = evaluate_config(ctx, cfg, idx)
        if "c2" in r:
            c2_pending.append((cfg, r["c2"][0], r["c2"][1], r["config"]))
        configs.append(r["config"])
        folds.extend(r["folds"])
        cells.extend(r["cells"])
        pvals[cfg["configId"]] = r["p"]
    c2_grouped(ctx, c2_pending)
    from research.r1_signal import h9 as H9     # Amendment A1 (lazy import: h9 builds on this module)
    if any(c in ids for c in K.H9_CONFIG_IDS):
        h9_recs, h9_p = H9.run_h9(ctx, ids)
        configs.extend(h9_recs)
        pvals.update(h9_p)
    for j, mid in enumerate(K.H9_MIRROR_IDS):
        rec = next((r for r in configs if r["configId"] == mid), None)
        if rec is not None:                    # also in the determinism rerun (the split is part of the hashed subset)
            rec["windowSplit"] = H9.mirror_split(ctx, mid, H9.MIRROR_STREAM_OFFSET + j)
    if any(c in ids for c in K.A2_DISJOINT_IDS):     # wave A2-1: H11/H12/H14 computed on the DISJOINT window (reserve R1)
        from research.r1_signal import a2_disjoint as A2D
        a2_recs, a2_p = A2D.run_a2_1(ctx, ids)
        configs.extend(a2_recs)
        pvals.update(a2_p)
    if any(c in ids for c in K.A2_WALKFORWARD_IDS):  # wave A2-2: H10/H13 computed on the full walk-forward test months
        from research.r1_signal import a2_walkforward as A2W
        w_recs, w_p = A2W.run_a2_2(ctx, ids)
        configs.extend(w_recs)
        pvals.update(w_p)
    for cid in K.PENDING_COST_IDS:             # A2-2: H16 held at p = 1 until c_auth (#1310 R0) is a verified job input
        if cid in ids:
            hl = cid.rsplit(".", 1)[1]
            r = _pending_records(ctx.panel, {"configId": cid, "family": K.A2_FAMILY[cid], "H": {"H4": 4, "H8": 8, "D1": 24}[hl]},
                                 K.PENDING_COST)
            configs.append(r["config"])
            folds.extend(r["folds"])
            cells.extend(r["cells"])
            pvals[cid] = 1.0
    for cid in K.PENDING_A2_IDS:               # R2: H15 = PENDING_BROKER_COLLECTION (D13 dated swaps), p = 1
        if cid in ids:
            hl = cid.rsplit(".", 1)[1]
            r = _pending_records(ctx.panel, {"configId": cid, "family": K.A2_FAMILY[cid], "H": {"H8": 8, "D1": 24}[hl]})
            configs.append(r["config"])
            folds.extend(r["folds"])
            cells.extend(r["cells"])
            pvals[cid] = 1.0
    for rec in configs:
        rec["wave"], rec["verdictWindow"] = K.WAVE_OF[rec["configId"]], K.verdict_window(rec["configId"])
    if config_ids is None:
        done = {r["configId"] for r in configs}
        configs.extend(placeholder_record(c) for c in K.FINAL_IDS if c not in done)
        order = {c: i for i, c in enumerate(K.FINAL_IDS)}
        configs.sort(key=lambda r: order[r["configId"]])
        waves = set(K.WAVES) if wave == "FINAL" else {wave}
        bh = bh_block(configs, pvals, waves, params.q)
    else:
        bh = None
    if with_core_equivalent:
        ce = core_equivalent(ctx)
        for rec in configs:
            if rec["configId"] in ce and rec["status"] != K.NOT_EVALUATED:     # placeholders keep their exact key set
                v, n = ce[rec["configId"]]
                rec["icCoreEquivalent"] = _r(v, 6)
                rec["nCoreEquivalent"] = n
    from research.r1_signal import catalog_signals as CS     # Amendment A4: SEPARATE layer, never in the 104 / their BH
    cat_ids = [c for c in ids if c in K.CATALOG_IDS]
    if config_ids is None and wave == "FINAL":      # FINAL = every implemented wave: the 104 AND the catalog waves A4-1 + A4-4
        cat_ids = [c for w in K.CATALOG_IMPLEMENTED_WAVES for c in K.wave_ids(w)]
    catalog = CS.run_catalog(ctx, cat_ids, final_allowed=config_ids is None)
    costs = cost_cells(ctx) if with_costs else []
    return {"configRecords": configs, "foldRecords": folds, "cellRecords": cells, "costCells": costs, "bh": bh,
            "catalog": catalog, "counters": dict(ctx.counters),
            "targetCoverage": target_coverage(panel) if config_ids is None else {}}
