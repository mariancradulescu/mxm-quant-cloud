"""Exact Python ports of the Core formulas used by R1 (spec 4.3).

Source: src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs, sha256
1296c3c9e7343909744b6acc3a7f2f2e5c7c892151caa062fb0d9228c3e9c31c (verified on origin/main de1ea389 and on the
#1310 head bbf28777). Every function cites the Core lines it reproduces. 'closes'/'highs'/'lows' are the mid series of
ONE symbol in time order; 'n' is the number of bars with CloseTimeUtcMs <= decision time (causality, L8 / L412).
"""
from __future__ import annotations

import math
import struct

CORE_FORMULA_SOURCE = "src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs"
CORE_FORMULA_SHA256 = "1296c3c9e7343909744b6acc3a7f2f2e5c7c892151caa062fb0d9228c3e9c31c"
EWMA_ALPHA = 1.0 / 168.0          # L37
MIN_STANDARDIZATION_SAMPLES = 24  # L38
Z_CLIP = 4.0                      # L40
MAX_RANK_SAMPLES = 100_000        # L42


def safe_relative_return(cur: float, prev: float) -> float:
    """L1222-1230 SafeRelativeReturn."""
    p0, p1 = float(prev), float(cur)
    if not math.isfinite(p0) or not math.isfinite(p1) or p0 <= 0.0:
        return 0.0
    r = (p1 - p0) / p0
    return r if math.isfinite(r) else 0.0


def simple_return(closes, n: int, lag: int) -> float:
    """L1232-1237 ComputeSimpleReturn: 0 when n <= lag."""
    if n <= lag:
        return 0.0
    return safe_relative_return(closes[n - 1], closes[n - 1 - lag])


def return_std(closes, n: int, window: int) -> float:
    """L1239-1262 ComputeReturnStd: sample std (n-1) of the last min(window, n-1) simple returns; 1e-4 if count < 2;
    floor 1e-5."""
    count = min(window, n - 1)
    if count < 2:
        return 1e-4
    start = n - count
    rets = [safe_relative_return(closes[start + i], closes[start + i - 1]) for i in range(count)]
    s = 0.0
    for r in rets:
        s += r
    mean = s / count
    sq = 0.0
    for r in rets:
        d = r - mean
        sq += d * d
    std = math.sqrt(sq / (count - 1))
    return std if (math.isfinite(std) and std > 1e-5) else 1e-5


def norm_return(closes, n: int, L: int):
    """zL = ret(L) / max(sigma1h(L) * sqrt(L), 1e-5), defined only when n > L (L523/L525, L765-775)."""
    if n <= L:
        return None
    return simple_return(closes, n, L) / max(return_std(closes, n, L) * math.sqrt(float(L)), 1e-5)


def tsmom(closes, n: int, L: int):
    """L762-776 tsmom_2d/5d/10d: ret(L)/max(std(L)*sqrt(L), 1e-5), requires n > L."""
    return norm_return(closes, n, L)


def donchian(highs, lows, closes, n: int, window: int):
    """L1264-1281 ComputeDonchianPosition; Core only computes it when n >= W (L800-803)."""
    if n < window:
        return None
    start = max(0, n - window)
    high, low = -math.inf, math.inf
    for i in range(start, n):
        h, lo = float(highs[i]), float(lows[i])
        if h > high:
            high = h
        if lo < low:
            low = lo
    close = float(closes[n - 1])
    span = high - low
    if not math.isfinite(span) or span <= 1e-8:
        return 0.0
    return min(1.0, max(-1.0, 2.0 * (close - low) / span - 1.0))


def median(values) -> float:
    """L1284-1291 ComputeMedian (sort; middle or mean of the two central values; NaN when empty)."""
    v = sorted(values)
    if not v:
        return math.nan
    mid = len(v) // 2
    return v[mid] if (len(v) & 1) == 1 else 0.5 * (v[mid - 1] + v[mid])


def normalized_target(ret_frac: float, sigma1h: float, horizon_h: int) -> float:
    """L664-672 MatureObservation: normRet = retFrac / max(Sigma1h * sqrt(H), 1e-4)."""
    return ret_frac / max(sigma1h * math.sqrt(float(horizon_h)), 1e-4)


def bar_invalid(o: float, h: float, lo: float, c: float, spread_bps: float) -> bool:
    """L417-426 (price <= 0, high < low, non-finite / negative spread)."""
    if not all(math.isfinite(x) for x in (o, h, lo, c)):
        return True
    if o <= 0.0 or h <= 0.0 or lo <= 0.0 or c <= 0.0 or h < lo:
        return True
    return not math.isfinite(spread_bps) or spread_bps < 0.0


class EwmaStat:
    __slots__ = ("mean", "var", "count")

    def __init__(self):
        self.mean, self.var, self.count = 0.0, 0.0, 0


def standardize_and_update_causal(stat: EwmaStat, raw: float) -> float:
    """L628-662 StandardizeAndUpdateCausal: z from PRIOR mean/var (NaN before 24 samples), clip +-4, then EWMA update."""
    if stat.count >= MIN_STANDARDIZATION_SAMPLES:
        std = math.sqrt(max(stat.var, 1e-12))
        z = min(Z_CLIP, max(-Z_CLIP, (raw - stat.mean) / std)) if std > 1e-6 else 0.0
    else:
        z = math.nan
    if stat.count == 0:
        stat.mean, stat.var, stat.count = raw, 1.0, 1
    else:
        delta = raw - stat.mean
        stat.mean += EWMA_ALPHA * delta
        stat.var = (1.0 - EWMA_ALPHA) * (stat.var + EWMA_ALPHA * delta * delta)
        if not math.isfinite(stat.var) or stat.var < 1e-12:
            stat.var = 1e-12
        stat.count += 1
    return z


def to_float32(x: float) -> float:
    return struct.unpack("<f", struct.pack("<f", x))[0]


class RankAccumulator:
    """L324-354 AddIcSample rank buffers: float32 storage, deterministic stride replacement beyond 100 000 samples."""

    def __init__(self, max_samples: int = MAX_RANK_SAMPLES):
        self.max = max_samples
        self.n_obs = 0
        self.zs, self.ys = [], []

    def add(self, z: float, y: float) -> None:
        self.n_obs += 1
        if len(self.zs) < self.max:
            self.zs.append(to_float32(z))
            self.ys.append(to_float32(y))
        else:
            idx = (self.n_obs * 2654435761) % self.max
            self.zs[idx] = to_float32(z)
            self.ys[idx] = to_float32(y)


def core_pearson(n: int, sx: float, sy: float, sxx: float, syy: float, sxy: float) -> float:
    """L1146-1155 ComputePearson."""
    if n < 3:
        return 0.0
    num = n * sxy - sx * sy
    dx = n * sxx - sx * sx
    dy = n * syy - sy * sy
    if dx <= 1e-12 or dy <= 1e-12:
        return 0.0
    r = num / math.sqrt(dx * dy)
    return min(1.0, max(-1.0, r)) if math.isfinite(r) else 0.0


def average_ranks(values) -> list:
    """L1179-1198 ComputeAverageRanks (ties share the average 1-based rank)."""
    n = len(values)
    idx = sorted(range(n), key=lambda i: values[i])
    ranks = [0.0] * n
    i = 0
    while i < n:
        j = i + 1
        v = values[idx[i]]
        while j < n and values[idx[j]] == v:
            j += 1
        avg = 0.5 * (i + j - 1) + 1.0
        for k in range(i, j):
            ranks[idx[k]] = avg
        i = j
    return ranks


def spearman(xs, ys) -> float:
    """L1157-1177 ComputeSpearman = Pearson of average ranks (0 when n < 3 or degenerate)."""
    n = min(len(xs), len(ys))
    if n < 3:
        return 0.0
    rx, ry = average_ranks(xs[:n]), average_ranks(ys[:n])
    sx = sy = sxx = syy = sxy = 0.0
    for a, b in zip(rx, ry):
        sx += a
        sy += b
        sxx += a * a
        syy += b * b
        sxy += a * b
    return core_pearson(n, sx, sy, sxx, syy, sxy)


def newey_west_tstat(series, max_lag: int) -> float:
    """L1100-1143 ComputeNeweyWestTstat on an ordered series (Bartlett weights, lag clamped to [0, t-2], clip +-100)."""
    t = len(series)
    if t < 3:
        return 0.0
    mean = sum(series) / t
    lag = min(max(max_lag, 0), t - 2)
    gamma0 = sum((v - mean) ** 2 for v in series) / t
    v_nw = gamma0
    for k in range(1, lag + 1):
        w = 1.0 - k / (lag + 1.0)
        g = 0.0
        for i in range(k, t):
            g += (series[i] - mean) * (series[i - k] - mean)
        v_nw += 2.0 * w * (g / t)
    if not math.isfinite(v_nw) or v_nw <= 1e-12:
        v_nw = max(gamma0, 1e-12)
    se = math.sqrt(v_nw / t)
    if not math.isfinite(se) or se <= 1e-12:
        return 0.0
    ts = mean / se
    return min(100.0, max(-100.0, ts)) if math.isfinite(ts) else 0.0
