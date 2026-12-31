"""R1 statistics (stdlib only): bootstrap on moving blocks, BH, Wilson, normal scores, HAC slope, quantiles."""
from __future__ import annotations

import math
from statistics import NormalDist

from research.r1_signal.core_formulas import average_ranks

_ND = NormalDist()


def mean(v):
    return sum(v) / len(v) if v else None


def quantile(sorted_vals, q: float):
    """Linear interpolation between order statistics (numpy 'linear' default)."""
    n = len(sorted_vals)
    if n == 0:
        return None
    pos = (n - 1) * q
    lo = int(math.floor(pos))
    hi = min(lo + 1, n - 1)
    frac = pos - lo
    return sorted_vals[lo] + (sorted_vals[hi] - sorted_vals[lo]) * frac


def wilson(k: int, n: int, z: float = 1.959963984540054):
    if n <= 0:
        return None, None
    p = k / n
    den = 1.0 + z * z / n
    c = (p + z * z / (2 * n)) / den
    h = z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / den
    return max(0.0, c - h), min(1.0, c + h)


def normal_scores(values) -> list:
    """Phi^-1 of the cross-sectional average rank mapped to (0,1): u = (rank - 0.5) / n (prereg 6.3 / 8)."""
    n = len(values)
    r = average_ranks(values)
    return [_ND.inv_cdf((x - 0.5) / n) for x in r]


def pearson(xs, ys):
    n = len(xs)
    if n < 3:
        return None
    mx, my = sum(xs) / n, sum(ys) / n
    sxy = sxx = syy = 0.0
    for a, b in zip(xs, ys):
        da, db = a - mx, b - my
        sxy += da * db
        sxx += da * da
        syy += db * db
    if sxx <= 1e-24 or syy <= 1e-24:
        return 0.0
    r = sxy / math.sqrt(sxx * syy)
    return max(-1.0, min(1.0, r))


def block_starts(gen, T: int, block: int, B: int):
    """Moving-block bootstrap index plan: B replicates x ceil(T/l) uniform block starts in [0, T-l] (l clipped to T)."""
    l = max(1, min(block, T))
    k = -(-T // l)
    span = T - l + 1
    return l, k, [[gen.integer(span) for _ in range(k)] for _ in range(B)]


def bootstrap_means(series, plan):
    """Replicate means of the series under a block plan (prefix sums; last block truncated to length T)."""
    l, k, starts = plan
    T = len(series)
    pref = [0.0]
    for v in series:
        pref.append(pref[-1] + v)
    last = T - (k - 1) * l
    out = []
    for row in starts:
        s = 0.0
        for j, st in enumerate(row):
            ln = l if j < k - 1 else last
            s += pref[st + ln] - pref[st]
        out.append(s / T)
    return out


def bootstrap_sums(series, plan):
    T = len(series)
    return [m * T for m in bootstrap_means(series, plan)]


def percentile_ci(reps, lo_q: float, hi_q: float):
    s = sorted(reps)
    return quantile(s, lo_q), quantile(s, hi_q)


def one_sided_p(reps, point: float) -> float:
    """H0: IC <= 0. p = share of centred replicates (IC* - IC) >= IC (prereg 6.1)."""
    if not reps:
        return 1.0
    return sum(1 for r in reps if (r - point) >= point) / len(reps)


def bh_qvalues(pvals):
    """Benjamini-Hochberg adjusted q-values over the FULL family (len(pvals) = m)."""
    m = len(pvals)
    order = sorted(range(m), key=lambda i: (pvals[i], i))
    q = [1.0] * m
    prev = 1.0
    for rank in range(m, 0, -1):
        i = order[rank - 1]
        prev = min(prev, pvals[i] * m / rank)
        q[i] = min(1.0, prev)
    return q


def hac_slope(groups, lag: int):
    """OLS slope of y on x (with intercept) and its Newey-West (Bartlett) standard error, scores aggregated by time.
    groups: time-ordered list of lists of (x, y). Returns (beta, se, n) or (None, None, n)."""
    xs = [x for g in groups for x, _ in g]
    ys = [y for g in groups for _, y in g]
    n = len(xs)
    if n < 30:
        return None, None, n
    mx, my = sum(xs) / n, sum(ys) / n
    sxx = sum((x - mx) ** 2 for x in xs)
    if sxx <= 1e-12:
        return None, None, n
    beta = sum((x - mx) * (y - my) for x, y in zip(xs, ys)) / sxx
    alpha = my - beta * mx
    g = [sum((x - mx) * (y - alpha - beta * x) for x, y in grp) for grp in groups]
    T = len(g)
    omega = sum(v * v for v in g)
    L = min(max(lag, 0), max(T - 1, 0))
    for k in range(1, L + 1):
        w = 1.0 - k / (L + 1.0)
        omega += 2.0 * w * sum(g[i] * g[i - k] for i in range(k, T))
    if omega <= 0:
        return beta, None, n
    return beta, math.sqrt(omega) / sxx, n
