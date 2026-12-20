#!/usr/bin/env python3
"""Track B (Phase 2) Dev-Only M5 Custody Ablation (H2 / H3).

Strictly READ-ONLY on decrypted custody inputs (annual_2024_2025:
2024-10-01T00:00:00Z <= t < 2025-10-01T00:00:00Z).

Fail-closed invariants:
- Rejects any window != "annual_2024_2025" with OosBoundaryViolationError.
- Rejects any bar or cycle timestamp < 2024-10-01T00:00:00Z or >= 2025-10-01T00:00:00Z
  with OosBoundaryViolationError (never truncates silently).
- Strict causality: all H1 volatility, FX conversion, and universe-partition queries
  use EXCLUSIVELY closed H1 bars (open_ms + 1h <= query_ts_ms).
- Never logs or exports raw market bars, ticks, raw cycles.csv rows, or secrets/env.
- Never reintroduces killed proxies (xs_rel_strength_24h, xs_rel_strength_120h).
- Strictly separates GROSS, COSTS (spread + commission + slippage - signed_swap),
  NET, dynamic equity (300 EUR initial), PF, concurrent portfolio dual DD
  (DD_A <= DD_B), HARD21 (all calendar weeks, including inactive weeks), and all
  4 Dev quarters (Q1..Q4).
"""

from __future__ import annotations

import argparse
import bisect
import csv
import datetime as dt
import json
import math
import random
import statistics
import sys
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence, Tuple

# ---------------------------------------------------------------------------
# Fail-closed Dev Window & Governance Constants
# ---------------------------------------------------------------------------

ALLOWED_WINDOW = "annual_2024_2025"
MIN_ALLOWED_UTC_MS = 1_727_740_800_000  # 2024-10-01T00:00:00Z (inclusive)
MAX_ALLOWED_UTC_MS = 1_759_276_800_000  # 2025-10-01T00:00:00Z (exclusive)

MS_PER_MINUTE = 60_000
MS_PER_HOUR = 3_600_000
MS_PER_DAY = 86_400_000

INITIAL_EQUITY_EUR = 300.0
MIN_COMMISSION_EUR_PER_SIDE = 0.10
DEFAULT_SLIPPAGE_BPS_PER_SIDE = 1.0
MAX_MARGIN_EQUITY_RATIO = 0.35   # 105.0 EUR at 300 EUR
MAX_WCL_EQUITY_RATIO = 0.045     # 13.50 EUR at 300 EUR
DEFAULT_PRIOR_SIGMA_1H = 0.002

MC_RANDOM_ENTRY_ITERATIONS = 200
MC_RANDOM_ENTRY_SEED = 20261220

PLACEBO_PERMUTATIONS = 200
PLACEBO_BLOCK_HOURS = 48
PLACEBO_SEED = 20261221

H2_LEAD_WINDOWS_HOURS = (4, 12, 24)
H2_EVAL_HORIZONS_HOURS = (16, 24, 48)

BANNED_KILLED_PROXIES = frozenset({
    "xs_rel_strength_24h",
    "xs_rel_strength_120h",
})

DEV_QUARTERS: Tuple[Tuple[str, int, int], ...] = (
    ("Q1", 1_727_740_800_000, 1_735_689_600_000),  # 2024-10-01 -> 2025-01-01
    ("Q2", 1_735_689_600_000, 1_743_465_600_000),  # 2025-01-01 -> 2025-04-01
    ("Q3", 1_743_465_600_000, 1_751_328_000_000),  # 2025-04-01 -> 2025-07-01
    ("Q4", 1_751_328_000_000, 1_759_276_800_000),  # 2025-07-01 -> 2025-10-01
)


class OosBoundaryViolationError(ValueError):
    """Raised fail-closed when any input crosses the Dev window boundary."""


class BannedProxyViolationError(ValueError):
    """Raised fail-closed if any killed proxy is detected in H2 features."""


# ---------------------------------------------------------------------------
# Timestamp & Boundary Guards
# ---------------------------------------------------------------------------

def ms_to_iso(ts_ms: int) -> str:
    return dt.datetime.fromtimestamp(ts_ms / 1000.0, tz=dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def parse_utc_to_ms(raw: str) -> int:
    s = raw.strip()
    if s.endswith("Z"):
        s = s[:-1] + "+00:00"
    parsed = dt.datetime.fromisoformat(s)
    if parsed.tzinfo is None:
        parsed = parsed.replace(tzinfo=dt.timezone.utc)
    return int(round(parsed.timestamp() * 1000))


def validate_window(window: str) -> None:
    if window != ALLOWED_WINDOW:
        raise OosBoundaryViolationError(
            f"Fail-closed OOS guard: window must be '{ALLOWED_WINDOW}', got '{window}'"
        )


def assert_dev_timestamp_ms(ts_ms: int, context: str = "timestamp") -> None:
    if ts_ms < MIN_ALLOWED_UTC_MS:
        raise OosBoundaryViolationError(
            f"Fail-closed Dev lower-bound violation in {context}: "
            f"{ms_to_iso(ts_ms)} < {ms_to_iso(MIN_ALLOWED_UTC_MS)}"
        )
    if ts_ms >= MAX_ALLOWED_UTC_MS:
        raise OosBoundaryViolationError(
            f"Fail-closed OOS boundary violation in {context}: "
            f"{ms_to_iso(ts_ms)} >= {ms_to_iso(MAX_ALLOWED_UTC_MS)}"
        )


def assert_not_banned_proxy(feature_name: str) -> None:
    if feature_name in BANNED_KILLED_PROXIES:
        raise BannedProxyViolationError(
            f"Killed proxy '{feature_name}' is permanently banned from H2 ablation."
        )


def quarter_for_ms(ts_ms: int) -> str:
    for name, q_start, q_end in DEV_QUARTERS:
        if q_start <= ts_ms < q_end:
            return name
    raise OosBoundaryViolationError(f"Timestamp outside Dev quarters: {ms_to_iso(ts_ms)}")


def all_dev_iso_weeks() -> List[Tuple[int, int]]:
    """Return every calendar ISO week (year, week) intersecting [2024-10-01, 2025-10-01)."""
    weeks: List[Tuple[int, int]] = []
    seen = set()
    cur = dt.datetime.fromtimestamp(MIN_ALLOWED_UTC_MS / 1000.0, tz=dt.timezone.utc).date()
    end = dt.datetime.fromtimestamp(MAX_ALLOWED_UTC_MS / 1000.0, tz=dt.timezone.utc).date()
    while cur < end:
        iso = cur.isocalendar()
        key = (int(iso[0]), int(iso[1]))
        if key not in seen:
            seen.add(key)
            weeks.append(key)
        cur += dt.timedelta(days=1)
    return weeks


# ---------------------------------------------------------------------------
# Data Structures
# ---------------------------------------------------------------------------

@dataclass
class BarSeries:
    symbol: str
    open_ms: List[int]
    bid_o: List[float]
    bid_h: List[float]
    bid_l: List[float]
    bid_c: List[float]
    ask_o: List[float]
    ask_h: List[float]
    ask_l: List[float]
    ask_c: List[float]

    def __len__(self) -> int:
        return len(self.open_ms)

    def mid_o(self, idx: int) -> float:
        return 0.5 * (self.bid_o[idx] + self.ask_o[idx])

    def mid_c(self, idx: int) -> float:
        return 0.5 * (self.bid_c[idx] + self.ask_c[idx])


@dataclass
class ContractTerm:
    symbol: str
    quote_asset: str
    margin_per_unit_eur: float
    min_units: float
    step_units: float
    lot_units: float
    price_digits: int
    pip_position: int
    commission_type: int
    precise_rate_wire: int
    min_commission_eur_per_side: float
    pnl_conversion_fee_bps: float
    swap_calc_type: int
    long_swap: float
    short_swap: float
    swap_period_hours: float
    triple_swap_weekday: int


@dataclass
class BaselineCycle:
    cycle_id: str
    symbol: str
    horizon_hours: int
    direction: int  # +1 LONG, -1 SHORT
    units: float
    entry_ms: int
    exit_ms: int
    entry_exec: float
    exit_exec: float
    entry_mid: float
    exit_mid: float
    exit_reason: str
    gross_mid_eur: float
    spread_cost_eur: float
    commission_eur: float
    swap_eur: float       # signed: + credit, - charge
    slippage_eur: float
    net_eur: float
    hard21_eligible: bool


@dataclass
class SimulatedTrade:
    symbol: str
    horizon_hours: int
    direction: int
    units: float
    entry_ms: int
    exit_ms: int
    entry_mid: float
    exit_mid: float
    entry_exec: float
    exit_exec: float
    exit_reason: str
    gross_eur: float
    spread_cost_eur: float
    commission_eur: float
    slippage_eur: float
    swap_eur: float       # signed: + credit, - charge
    net_eur: float
    worst_mtm_pnl_eur: float  # <= net_eur (worst intrabar M5 adverse excursion net of costs)
    hard21_eligible: bool
    eur_per_price_unit: float = 0.0
    mtm_curve: Optional[List[Tuple[int, float]]] = None  # (m5_open_ms, worst_intrabar_mtm_pnl_eur)


# ---------------------------------------------------------------------------
# Strict Read-Only Loaders (with Fail-Closed OOS Guard)
# ---------------------------------------------------------------------------

def _parse_direction(raw: str) -> int:
    s = str(raw).strip().upper()
    if s in ("LONG", "BUY", "1", "+1"):
        return 1
    if s in ("SHORT", "SELL", "-1"):
        return -1
    raise ValueError(f"Unrecognized cycle direction: {raw!r}")


def _parse_horizon_hours(raw: str) -> int:
    s = str(raw).strip().upper()
    if s.startswith("H"):
        s = s[1:]
    val = int(float(s))
    if val <= 0:
        raise ValueError(f"Invalid horizon hours: {raw!r}")
    return val


def load_bid_ask_csv(path: Path, label: str) -> Dict[str, BarSeries]:
    """Read h1_bid_ask.csv or m5_bid_ask.csv with fail-closed OOS boundary guard."""
    raw_by_sym: Dict[str, List[Tuple[int, float, float, float, float, float, float, float, float]]] = defaultdict(list)
    with open(path, "r", encoding="utf-8", newline="") as f:
        reader = csv.DictReader(f)
        required = {"symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c"}
        if reader.fieldnames is None or not required.issubset(set(reader.fieldnames)):
            raise ValueError(f"{label} missing required columns; got {reader.fieldnames}")
        for row_idx, row in enumerate(reader, start=1):
            ts_ms = int(row["open_ms"])
            assert_dev_timestamp_ms(ts_ms, f"{label}:row={row_idx}")
            sym = row["symbol"].strip()
            raw_by_sym[sym].append((
                ts_ms,
                float(row["bid_o"]),
                float(row["bid_h"]),
                float(row["bid_l"]),
                float(row["bid_c"]),
                float(row["ask_o"]),
                float(row["ask_h"]),
                float(row["ask_l"]),
                float(row["ask_c"]),
            ))

    out: Dict[str, BarSeries] = {}
    for sym, rows in raw_by_sym.items():
        rows.sort(key=lambda r: r[0])
        out[sym] = BarSeries(
            symbol=sym,
            open_ms=[r[0] for r in rows],
            bid_o=[r[1] for r in rows],
            bid_h=[r[2] for r in rows],
            bid_l=[r[3] for r in rows],
            bid_c=[r[4] for r in rows],
            ask_o=[r[5] for r in rows],
            ask_h=[r[6] for r in rows],
            ask_l=[r[7] for r in rows],
            ask_c=[r[8] for r in rows],
        )
    return out


def load_cycles_csv(path: Path) -> List[BaselineCycle]:
    """Read cycles.csv from Wave2Eval with fail-closed OOS boundary guard on entry and exit."""
    cycles: List[BaselineCycle] = []
    with open(path, "r", encoding="utf-8", newline="") as f:
        reader = csv.DictReader(f)
        required = {
            "symbol", "horizon", "direction", "units",
            "entry_exec", "exit_exec", "entry_mid", "exit_mid",
            "exit_reason", "gross_mid_eur", "spread_cost_eur",
            "commission_eur", "swap_eur", "slippage_eur", "net_eur",
            "entry_ms", "exit_ms",
        }
        if reader.fieldnames is None or not required.issubset(set(reader.fieldnames)):
            raise ValueError(f"cycles.csv missing required columns; got {reader.fieldnames}")
        for idx, row in enumerate(reader, start=1):
            entry_ms = int(row["entry_ms"])
            exit_ms = int(row["exit_ms"])
            assert_dev_timestamp_ms(entry_ms, f"cycles.csv:row={idx}:entry_ms")
            assert_dev_timestamp_ms(exit_ms, f"cycles.csv:row={idx}:exit_ms")
            if row.get("entry_utc"):
                assert_dev_timestamp_ms(parse_utc_to_ms(row["entry_utc"]), f"cycles.csv:row={idx}:entry_utc")
            if row.get("exit_utc"):
                assert_dev_timestamp_ms(parse_utc_to_ms(row["exit_utc"]), f"cycles.csv:row={idx}:exit_utc")
            if exit_ms < entry_ms:
                raise ValueError(f"cycles.csv:row={idx}: exit_ms < entry_ms")
            h21_raw = str(row.get("hard21_eligible", "1")).strip().lower()
            hard21_eligible = h21_raw in ("1", "true", "yes")
            cycles.append(BaselineCycle(
                cycle_id=str(row.get("id", idx)),
                symbol=row["symbol"].strip(),
                horizon_hours=_parse_horizon_hours(row["horizon"]),
                direction=_parse_direction(row["direction"]),
                units=float(row["units"]),
                entry_ms=entry_ms,
                exit_ms=exit_ms,
                entry_exec=float(row["entry_exec"]),
                exit_exec=float(row["exit_exec"]),
                entry_mid=float(row["entry_mid"]),
                exit_mid=float(row["exit_mid"]),
                exit_reason=row["exit_reason"].strip(),
                gross_mid_eur=float(row["gross_mid_eur"]),
                spread_cost_eur=float(row["spread_cost_eur"]),
                commission_eur=float(row["commission_eur"]),
                swap_eur=float(row["swap_eur"]),
                slippage_eur=float(row["slippage_eur"]),
                net_eur=float(row["net_eur"]),
                hard21_eligible=hard21_eligible,
            ))
    cycles.sort(key=lambda c: (c.entry_ms, c.symbol, c.cycle_id))
    return cycles


def load_terms_json(path: Path) -> Dict[str, ContractTerm]:
    """Load mxm.wave2.terms.normalized.v2 (or compatible list/dict) strictly read-only."""
    raw = json.loads(path.read_text(encoding="utf-8"))
    if isinstance(raw, dict) and isinstance(raw.get("symbols"), list):
        items = raw["symbols"]
    elif isinstance(raw, list):
        items = raw
    elif isinstance(raw, dict):
        items = [dict(v, symbol=k) for k, v in raw.items() if isinstance(v, dict)]
    else:
        raise ValueError("Unsupported terms.json schema")

    out: Dict[str, ContractTerm] = {}
    for item in items:
        c = item.get("contract") if isinstance(item.get("contract"), dict) else item
        sym = str(item.get("symbol") or c.get("Symbol") or "").strip()
        if not sym:
            continue
        min_units = float(c.get("MinimumUnits") or item.get("minUnits") or 1.0)
        step_units = float(c.get("VolumeStepUnits") or item.get("stepUnits") or min_units)
        lot_units = float(c.get("LotUnits") or item.get("lotUnits") or max(min_units, 1.0))
        margin_per_unit = float(item.get("marginPerUnitEur") or c.get("MarginPerUnitEur") or 0.0)
        price_digits = int(item.get("priceDigits") or c.get("PriceDigits") or 5)
        pip_pos = int(c.get("PipPosition") if c.get("PipPosition") is not None else max(price_digits - 1, 0))
        comm_type = int(c.get("CommissionType") or 0)
        precise_rate = int(c.get("PreciseRateWire") or 0)
        raw_min_wire = float(c.get("PreciseMinimumWire") or 0.0)
        min_comm_side = max(MIN_COMMISSION_EUR_PER_SIDE, raw_min_wire / 1e8) if raw_min_wire > 0 else MIN_COMMISSION_EUR_PER_SIDE
        pnl_conv_bps = float(c.get("PnlConversionFeeBps") or 0.0) / 100.0
        swap_calc = int(c.get("SwapCalculationType") or 0)
        long_swap = float(c.get("LongSwap") or 0.0)
        short_swap = float(c.get("ShortSwap") or 0.0)
        swap_period = float(c.get("SwapPeriodHours") or 24.0)
        if swap_period <= 0:
            swap_period = 24.0
        triple_wd = int(c.get("TripleSwapWeekday") or 0)
        quote_asset = str(c.get("QuoteAsset") or item.get("quoteAsset") or "USD").strip()
        out[sym] = ContractTerm(
            symbol=sym,
            quote_asset=quote_asset,
            margin_per_unit_eur=margin_per_unit,
            min_units=min_units,
            step_units=step_units,
            lot_units=lot_units,
            price_digits=price_digits,
            pip_position=pip_pos,
            commission_type=comm_type,
            precise_rate_wire=precise_rate,
            min_commission_eur_per_side=min_comm_side,
            pnl_conversion_fee_bps=pnl_conv_bps,
            swap_calc_type=swap_calc,
            long_swap=long_swap,
            short_swap=short_swap,
            swap_period_hours=swap_period,
            triple_swap_weekday=triple_wd,
        )
    return out


# ---------------------------------------------------------------------------
# Statistical Primitives (Pure Python Stdlib, Deterministic)
# ---------------------------------------------------------------------------

def pearson_corr(x: Sequence[float], y: Sequence[float]) -> float:
    n = len(x)
    if n != len(y) or n < 2:
        return 0.0
    mx = sum(x) / n
    my = sum(y) / n
    sxx = sum((a - mx) ** 2 for a in x)
    syy = sum((b - my) ** 2 for b in y)
    if sxx <= 1e-18 or syy <= 1e-18:
        return 0.0
    sxy = sum((a - mx) * (b - my) for a, b in zip(x, y))
    return max(-1.0, min(1.0, sxy / math.sqrt(sxx * syy)))


def _average_ranks(vals: Sequence[float]) -> List[float]:
    n = len(vals)
    order = sorted(range(n), key=lambda i: vals[i])
    ranks = [0.0] * n
    i = 0
    while i < n:
        j = i
        while j + 1 < n and vals[order[j + 1]] == vals[order[i]]:
            j += 1
        avg_rank = 0.5 * (i + j) + 1.0
        for k in range(i, j + 1):
            ranks[order[k]] = avg_rank
        i = j + 1
    return ranks


def spearman_corr(x: Sequence[float], y: Sequence[float]) -> float:
    if len(x) != len(y) or len(x) < 2:
        return 0.0
    return pearson_corr(_average_ranks(x), _average_ranks(y))


def normal_one_sided_pvalue(z: float) -> float:
    """Upper-tail P(Z >= z) for standard normal Z."""
    if not math.isfinite(z):
        return 1.0
    return max(0.0, min(1.0, 0.5 * math.erfc(z / math.sqrt(2.0))))


def newey_west_t_stat(series: Sequence[float], max_lag: int) -> Tuple[float, float, float]:
    """Return (mean, t_NW, one_sided_p_NW) using Bartlett kernel up to max_lag.

    Fail-closed (R1-m1): returns (mean, 0.0, 1.0) on degenerate/constant series (lrv <= 1e-18).
    """
    n = len(series)
    if n < 3:
        m = (sum(series) / n) if n else 0.0
        return m, 0.0, 1.0
    mean = sum(series) / n
    centered = [x - mean for x in series]
    gamma0 = sum(c * c for c in centered) / n
    lag = max(0, min(int(max_lag), n - 1))
    lrv = gamma0
    for l in range(1, lag + 1):
        w = 1.0 - (l / (lag + 1.0))
        cov = sum(centered[t] * centered[t - l] for t in range(l, n)) / n
        lrv += 2.0 * w * cov
    if lrv <= 1e-18:
        return mean, 0.0, 1.0
    se = math.sqrt(lrv / n)
    t_nw = mean / se
    return mean, t_nw, normal_one_sided_pvalue(t_nw)


def benjamini_hochberg_fdr(p_values: Sequence[float]) -> List[float]:
    """Compute Benjamini-Hochberg adjusted q-values in [0, 1], monotonic in sorted p."""
    m = len(p_values)
    if m == 0:
        return []
    indexed = sorted(enumerate(p_values), key=lambda kv: kv[1])
    q_sorted = [0.0] * m
    running_min = 1.0
    for rank_idx in range(m - 1, -1, -1):
        rank = rank_idx + 1
        raw_q = indexed[rank_idx][1] * m / rank
        running_min = min(running_min, raw_q, 1.0)
        q_sorted[rank_idx] = max(0.0, running_min)
    out = [0.0] * m
    for rank_idx, (orig_idx, _) in enumerate(indexed):
        out[orig_idx] = q_sorted[rank_idx]
    return out


def block_permutation_placebo(
    signals: Sequence[float],
    target_returns_bps: Sequence[float],
    cost_bps: Sequence[float],
    block_size: int = PLACEBO_BLOCK_HOURS,
    n_perm: int = PLACEBO_PERMUTATIONS,
    seed: int = PLACEBO_SEED,
    long_swap_bps: Optional[Sequence[float]] = None,
    short_swap_bps: Optional[Sequence[float]] = None,
    valid_mask: Optional[Sequence[bool]] = None,
) -> Dict[str, Any]:
    """Run deterministic calendar-block permutation placebo (R1-m2).

    Preserves the full hourly calendar grid (including sig == 0 slots) so block_size=48
    represents 48 calendar hours, and applies sign-dependent swap_bps according to the
    permuted signal direction when long_swap_bps/short_swap_bps are provided.
    """
    n = len(signals)
    if n == 0 or n != len(target_returns_bps) or n != len(cost_bps):
        return {
            "n_permutations": n_perm,
            "block_size": block_size,
            "observed_mean_net_bps": 0.0,
            "placebo_mean_bps": 0.0,
            "placebo_p95_bps": 0.0,
            "p_placebo": 1.0,
        }
    has_signed_swap = (
        long_swap_bps is not None
        and short_swap_bps is not None
        and len(long_swap_bps) == n
        and len(short_swap_bps) == n
    )
    mask = valid_mask if (valid_mask is not None and len(valid_mask) == n) else [True] * n

    def eval_mean(sig_seq: Sequence[float]) -> float:
        total = 0.0
        active = 0
        if has_signed_swap:
            assert long_swap_bps is not None and short_swap_bps is not None
            for idx in range(n):
                if not mask[idx]:
                    continue
                s = sig_seq[idx]
                if s > 0.0:
                    total += target_returns_bps[idx] - cost_bps[idx] + long_swap_bps[idx]
                    active += 1
                elif s < 0.0:
                    total += -target_returns_bps[idx] - cost_bps[idx] + short_swap_bps[idx]
                    active += 1
        else:
            for idx in range(n):
                if not mask[idx]:
                    continue
                s = sig_seq[idx]
                if s > 0.0:
                    total += target_returns_bps[idx] - cost_bps[idx]
                    active += 1
                elif s < 0.0:
                    total += -target_returns_bps[idx] - cost_bps[idx]
                    active += 1
        return (total / active) if active > 0 else 0.0

    obs = eval_mean(signals)
    bsize = max(1, int(block_size))
    blocks = [list(signals[i : i + bsize]) for i in range(0, n, bsize)]
    rng = random.Random(seed)
    perm_means: List[float] = []
    ge_count = 0
    for _ in range(n_perm):
        order = list(range(len(blocks)))
        rng.shuffle(order)
        permuted: List[float] = []
        for bi in order:
            permuted.extend(blocks[bi])
        pm = eval_mean(permuted)
        perm_means.append(pm)
        if pm >= obs:
            ge_count += 1
    perm_sorted = sorted(perm_means)
    p95_idx = min(len(perm_sorted) - 1, int(math.floor(0.95 * (len(perm_sorted) - 1))))
    p_placebo = (1.0 + ge_count) / (n_perm + 1.0)
    return {
        "n_permutations": n_perm,
        "block_size": bsize,
        "observed_mean_net_bps": round(obs, 6),
        "placebo_mean_bps": round(sum(perm_means) / len(perm_means), 6),
        "placebo_p95_bps": round(perm_sorted[p95_idx], 6),
        "p_placebo": round(p_placebo, 6),
    }


def quantile_sorted(sorted_vals: Sequence[float], q: float) -> float:
    if not sorted_vals:
        return 0.0
    if len(sorted_vals) == 1:
        return sorted_vals[0]
    pos = q * (len(sorted_vals) - 1)
    lo = int(math.floor(pos))
    hi = min(len(sorted_vals) - 1, lo + 1)
    frac = pos - lo
    return sorted_vals[lo] * (1.0 - frac) + sorted_vals[hi] * frac


# ---------------------------------------------------------------------------
# Strictly Causal Volatility, FX Conversion & Cost Estimation Helpers (R1-M2)
# ---------------------------------------------------------------------------

def build_causal_h1_sigma_map(h1_bars: Dict[str, BarSeries], lookback_bars: int = 240) -> Dict[str, List[float]]:
    """Precompute strictly causal 1-hour log-return volatility sigma_1h[i] using bars <= i."""
    sigma_map: Dict[str, List[float]] = {}
    for sym, series in h1_bars.items():
        n = len(series)
        sigmas = [DEFAULT_PRIOR_SIGMA_1H] * n
        rets: List[float] = []
        for i in range(n):
            if i > 0:
                prev_m = series.mid_c(i - 1)
                curr_m = series.mid_c(i)
                if prev_m > 0 and curr_m > 0:
                    rets.append(math.log(curr_m / prev_m))
                else:
                    rets.append(0.0)
            if len(rets) >= 12:
                window = rets[-lookback_bars:]
                m = sum(window) / len(window)
                var = sum((r - m) ** 2 for r in window) / max(len(window) - 1, 1)
                sigmas[i] = max(1e-5, math.sqrt(var))
            elif i > 0:
                sigmas[i] = sigmas[i - 1]
        sigma_map[sym] = sigmas
    return sigma_map


def lookup_causal_sigma_h(
    h1_series: Optional[BarSeries],
    sigma_1h: Optional[List[float]],
    ts_ms: int,
    horizon_hours: int,
) -> float:
    """Strictly causal horizon volatility using ONLY closed H1 bars (open_ms + 1h <= ts_ms).

    R1-M2 fix: uses bisect_right(open_ms, ts_ms - MS_PER_HOUR) - 1 and falls back to
    causal prior when no H1 bar has closed at or before ts_ms (never peeks at bar 0
    or an unclosed H1 bar).
    """
    prior = DEFAULT_PRIOR_SIGMA_1H * math.sqrt(max(1, horizon_hours))
    if h1_series is None or sigma_1h is None or len(h1_series) == 0:
        return prior
    idx = bisect.bisect_right(h1_series.open_ms, ts_ms - MS_PER_HOUR) - 1
    if idx < 0:
        return prior
    return max(1e-5, sigma_1h[idx] * math.sqrt(max(1, horizon_hours)))


def estimate_quote_to_eur(
    quote_asset: str,
    h1_bars: Dict[str, BarSeries],
    ts_ms: int,
    fallback_eur_per_unit: Optional[float] = None,
) -> float:
    """Strictly causal quote-currency to EUR conversion using ONLY closed H1 bars (open_ms + 1h <= ts_ms).

    R1-M2 fix: uses bisect_right(open_ms, ts_ms - MS_PER_HOUR) - 1 and falls back to
    static/caller prior if no FX bar has closed at or before ts_ms.
    """
    qa = quote_asset.upper()
    if qa == "EUR":
        return 1.0
    closed_cutoff = ts_ms - MS_PER_HOUR
    direct = f"EUR{qa}"
    if direct in h1_bars and len(h1_bars[direct]) > 0:
        s = h1_bars[direct]
        idx = bisect.bisect_right(s.open_ms, closed_cutoff) - 1
        if idx >= 0:
            px = s.mid_c(idx)
            if px > 0:
                return 1.0 / px
    inverse = f"{qa}EUR"
    if inverse in h1_bars and len(h1_bars[inverse]) > 0:
        s = h1_bars[inverse]
        idx = bisect.bisect_right(s.open_ms, closed_cutoff) - 1
        if idx >= 0:
            px = s.mid_c(idx)
            if px > 0:
                return px
    if fallback_eur_per_unit is not None and fallback_eur_per_unit > 0:
        return fallback_eur_per_unit
    static_fx = {
        "USD": 0.92,
        "GBP": 1.18,
        "JPY": 0.0061,
        "CHF": 1.06,
        "AUD": 0.60,
        "CAD": 0.66,
        "HKD": 0.118,
    }
    return static_fx.get(qa, 0.92)


def infer_eur_per_price_unit(
    term: Optional[ContractTerm],
    units: float,
    h1_bars: Dict[str, BarSeries],
    ts_ms: int,
) -> float:
    """Strictly causal EUR value per 1.0 price move for units at ts_ms (R1-M3: zero exit_mid dependency)."""
    qa = term.quote_asset if term is not None else "USD"
    return units * estimate_quote_to_eur(qa, h1_bars, ts_ms)


def compute_signed_swap_eur(
    term: Optional[ContractTerm],
    direction: int,
    units: float,
    entry_mid: float,
    eur_per_price_unit: float,
    holding_hours: float,
    calibrated_swap_per_hour: Optional[float] = None,
) -> float:
    """Compute exact fractional signed swap in EUR (+ credit, - charge)."""
    if holding_hours <= 0:
        return 0.0
    if calibrated_swap_per_hour is not None:
        return calibrated_swap_per_hour * holding_hours
    if term is None:
        return 0.0
    raw_swap = term.long_swap if direction > 0 else term.short_swap
    if abs(raw_swap) <= 1e-15:
        return 0.0
    periods = holding_hours / max(term.swap_period_hours, 1.0)
    if term.swap_calc_type == 1:
        notional_eur = entry_mid * eur_per_price_unit
        return notional_eur * (raw_swap / 100.0) * (holding_hours / (365.0 * 24.0))
    pip_size = 10.0 ** (-term.pip_position)
    return raw_swap * pip_size * eur_per_price_unit * periods


def compute_commission_eur(
    term: Optional[ContractTerm],
    units: float,
    entry_mid: float,
    eur_per_price_unit: float,
    calibrated_commission: Optional[float] = None,
) -> float:
    """Round-trip broker commission with >= 0.10 EUR/side minimum floor."""
    if calibrated_commission is not None and calibrated_commission > 0:
        return max(2.0 * MIN_COMMISSION_EUR_PER_SIDE, calibrated_commission)
    min_rt = 2.0 * (term.min_commission_eur_per_side if term is not None else MIN_COMMISSION_EUR_PER_SIDE)
    if term is None or term.precise_rate_wire <= 0:
        return min_rt
    rate = term.precise_rate_wire / 1e8
    notional_eur = entry_mid * eur_per_price_unit
    if term.commission_type == 2:
        one_side = notional_eur * (rate / 100.0)
    elif term.commission_type == 1:
        one_side = notional_eur * (rate / 1_000_000.0)
    else:
        lots = units / max(term.lot_units, 1e-9)
        one_side = lots * rate
    return max(min_rt, 2.0 * one_side)


# ---------------------------------------------------------------------------
# M5 Bar Execution Simulator (Bid/Ask + Real Gap-Through + Per-Bar MTM Curve)
# ---------------------------------------------------------------------------

def simulate_m5_trade(
    m5: BarSeries,
    start_idx: int,
    direction: int,
    units: float,
    horizon_hours: int,
    sigma_h: float,
    variant: str,
    eur_per_price_unit: float,
    commission_eur: float,
    slippage_bps_per_side: float,
    term: Optional[ContractTerm],
    calibrated_swap_per_hour: Optional[float] = None,
    equity_ref_eur: float = INITIAL_EQUITY_EUR,
    record_mtm_curve: bool = False,
) -> SimulatedTrade:
    """Simulate a single trade on real M5 BID/ASK bars with gap-through stops.

    R1-M3: Zero post-hoc baseline_stop_dist conditioning on exit_reason == 'STOP'.
    R1-M4: Optionally records per-bar M5 worst-case intrabar MTM curve for concurrent portfolio DD_B.
    """
    entry_ms = m5.open_ms[start_idx]
    entry_bid = m5.bid_o[start_idx]
    entry_ask = m5.ask_o[start_idx]
    entry_mid = 0.5 * (entry_bid + entry_ask)
    entry_exec = entry_ask if direction > 0 else entry_bid

    risk_budget_eur = MAX_WCL_EQUITY_RATIO * max(1.0, equity_ref_eur)
    risk_budget_price = risk_budget_eur / max(eur_per_price_unit, 1e-12)
    sigma_price = max(1e-12, sigma_h * entry_mid)

    sl_dist: Optional[float] = None
    tp_dist: Optional[float] = None
    if variant == "Baseline_Stop":
        sl_dist = min(1.5 * sigma_price, risk_budget_price)
    elif variant == "E1":
        sl_dist = min(3.0 * sigma_price, risk_budget_price)
    elif variant == "E2":
        sl_dist = min(2.0 * sigma_price, risk_budget_price)
        tp_dist = 2.5 * sigma_price
    else:
        raise ValueError(f"Unknown H3 variant: {variant}")

    stop_price = (entry_exec - sl_dist) if direction > 0 else (entry_exec + sl_dist)
    tp_price = None
    if tp_dist is not None:
        tp_price = (entry_exec + tp_dist) if direction > 0 else (entry_exec - tp_dist)

    maturity_ms = min(entry_ms + horizon_hours * MS_PER_HOUR, MAX_ALLOWED_UTC_MS - 1)
    end_idx = bisect.bisect_right(m5.open_ms, maturity_ms) - 1
    if end_idx < start_idx:
        end_idx = start_idx

    notional_eur = entry_mid * eur_per_price_unit
    slippage_eur = 2.0 * (slippage_bps_per_side / 1e4) * notional_eur

    exit_idx = end_idx
    exit_reason = "TIME_EXIT"
    exit_exec = m5.bid_c[end_idx] if direction > 0 else m5.ask_c[end_idx]
    exit_mid = m5.mid_c(end_idx)
    worst_exec_pnl_eur = 0.0
    mtm_curve: Optional[List[Tuple[int, float]]] = [] if record_mtm_curve else None

    for i in range(start_idx, end_idx + 1):
        bar_ms = m5.open_ms[i]
        elapsed_h = max(0.0, (bar_ms - entry_ms) / float(MS_PER_HOUR))
        bar_swap = compute_signed_swap_eur(
            term=term, direction=direction, units=units, entry_mid=entry_mid,
            eur_per_price_unit=eur_per_price_unit, holding_hours=elapsed_h,
            calibrated_swap_per_hour=calibrated_swap_per_hour,
        )
        if direction > 0:
            adv_pnl = (m5.bid_l[i] - entry_exec) * eur_per_price_unit
            if adv_pnl < worst_exec_pnl_eur:
                worst_exec_pnl_eur = adv_pnl
            if mtm_curve is not None:
                mtm_curve.append((bar_ms, adv_pnl - commission_eur - slippage_eur + min(0.0, bar_swap)))
            if m5.bid_l[i] <= stop_price:
                exit_idx = i
                if m5.bid_o[i] <= stop_price:
                    exit_exec = m5.bid_o[i]
                    exit_mid = m5.mid_o(i)
                    exit_reason = "STOP_LOSS_GAP_THROUGH"
                else:
                    exit_exec = stop_price
                    half_sp = 0.5 * max(0.0, m5.ask_c[i] - m5.bid_c[i])
                    exit_mid = stop_price + half_sp
                    exit_reason = "STOP_LOSS"
                break
            if tp_price is not None and m5.bid_h[i] >= tp_price:
                exit_idx = i
                if m5.bid_o[i] >= tp_price:
                    exit_exec = m5.bid_o[i]
                    exit_mid = m5.mid_o(i)
                    exit_reason = "TAKE_PROFIT_GAP"
                else:
                    exit_exec = tp_price
                    half_sp = 0.5 * max(0.0, m5.ask_c[i] - m5.bid_c[i])
                    exit_mid = tp_price + half_sp
                    exit_reason = "TAKE_PROFIT"
                break
        else:
            adv_pnl = (entry_exec - m5.ask_h[i]) * eur_per_price_unit
            if adv_pnl < worst_exec_pnl_eur:
                worst_exec_pnl_eur = adv_pnl
            if mtm_curve is not None:
                mtm_curve.append((bar_ms, adv_pnl - commission_eur - slippage_eur + min(0.0, bar_swap)))
            if m5.ask_h[i] >= stop_price:
                exit_idx = i
                if m5.ask_o[i] >= stop_price:
                    exit_exec = m5.ask_o[i]
                    exit_mid = m5.mid_o(i)
                    exit_reason = "STOP_LOSS_GAP_THROUGH"
                else:
                    exit_exec = stop_price
                    half_sp = 0.5 * max(0.0, m5.ask_c[i] - m5.bid_c[i])
                    exit_mid = stop_price - half_sp
                    exit_reason = "STOP_LOSS"
                break
            if tp_price is not None and m5.ask_l[i] <= tp_price:
                exit_idx = i
                if m5.ask_o[i] <= tp_price:
                    exit_exec = m5.ask_o[i]
                    exit_mid = m5.mid_o(i)
                    exit_reason = "TAKE_PROFIT_GAP"
                else:
                    exit_exec = tp_price
                    half_sp = 0.5 * max(0.0, m5.ask_c[i] - m5.bid_c[i])
                    exit_mid = tp_price - half_sp
                    exit_reason = "TAKE_PROFIT"
                break

    exit_ms = m5.open_ms[exit_idx]
    holding_hours = max(0.0, (exit_ms - entry_ms) / float(MS_PER_HOUR))

    gross_eur = direction * (exit_mid - entry_mid) * eur_per_price_unit
    exec_pnl_eur = direction * (exit_exec - entry_exec) * eur_per_price_unit
    spread_cost_eur = gross_eur - exec_pnl_eur
    if spread_cost_eur < 0.0 and abs(spread_cost_eur) < 1e-12:
        spread_cost_eur = 0.0

    swap_eur = compute_signed_swap_eur(
        term=term,
        direction=direction,
        units=units,
        entry_mid=entry_mid,
        eur_per_price_unit=eur_per_price_unit,
        holding_hours=holding_hours,
        calibrated_swap_per_hour=calibrated_swap_per_hour,
    )

    net_eur = gross_eur - spread_cost_eur - commission_eur - slippage_eur + swap_eur
    worst_mtm_pnl_eur = min(net_eur, worst_exec_pnl_eur - commission_eur - slippage_eur + min(0.0, swap_eur))

    return SimulatedTrade(
        symbol=m5.symbol,
        horizon_hours=horizon_hours,
        direction=direction,
        units=units,
        entry_ms=entry_ms,
        exit_ms=exit_ms,
        entry_mid=entry_mid,
        exit_mid=exit_mid,
        entry_exec=entry_exec,
        exit_exec=exit_exec,
        exit_reason=exit_reason,
        gross_eur=gross_eur,
        spread_cost_eur=spread_cost_eur,
        commission_eur=commission_eur,
        slippage_eur=slippage_eur,
        swap_eur=swap_eur,
        net_eur=net_eur,
        worst_mtm_pnl_eur=worst_mtm_pnl_eur,
        hard21_eligible=(exit_reason != "TERMINAL_RECONCILED"),
        eur_per_price_unit=eur_per_price_unit,
        mtm_curve=mtm_curve,
    )


# ---------------------------------------------------------------------------
# Concurrent Portfolio Dual DD (DD_A <= DD_B) & Metrics (R1-M4, R1-m3)
# ---------------------------------------------------------------------------

def _compute_dual_dd(
    trades: Sequence[SimulatedTrade],
    start_equity_eur: float,
) -> Tuple[float, float, float]:
    """Compute (final_equity_eur, dd_a, dd_b) with concurrent multi-symbol MTM aggregation.

    R1-M4 fix: aggregates unrealized worst-case MTM across ALL simultaneously open
    positions on the M5 timestamp grid (using per-bar mtm_curve when recorded, and
    concurrent interval aggregation when trades are passed without mtm_curve).
    Guarantees DD_A <= DD_B.
    """
    ordered = sorted(trades, key=lambda t: (t.exit_ms, t.entry_ms, t.symbol))
    eq = start_equity_eur
    peak_a = start_equity_eur
    dd_a = 0.0
    for t in ordered:
        eq += t.net_eur
        if eq > peak_a:
            peak_a = eq
        if peak_a > 1e-12:
            dd_a = max(dd_a, max(0.0, (peak_a - eq) / peak_a))
    final_eq = eq

    if not ordered:
        return final_eq, 0.0, 0.0

    # Build event timestamps: all M5 curve points (if present) + all entry_ms and exit_ms
    ts_set = set()
    has_any_curve = False
    for t in ordered:
        ts_set.add(t.entry_ms)
        ts_set.add(t.exit_ms)
        if t.mtm_curve:
            has_any_curve = True
            for bar_ms, _ in t.mtm_curve:
                ts_set.add(bar_ms)
    grid_ts = sorted(ts_set)

    # Pre-index per-trade MTM lookup if mtm_curve is present
    curve_maps: List[Optional[Dict[int, float]]] = []
    for t in ordered:
        if t.mtm_curve:
            curve_maps.append({bm: val for bm, val in t.mtm_curve})
        else:
            curve_maps.append(None)

    # Sweep-line: track realized equity and all concurrently open trades at each timestamp
    exits_by_ts: Dict[int, List[int]] = defaultdict(list)
    entries_by_ts: Dict[int, List[int]] = defaultdict(list)
    for idx, t in enumerate(ordered):
        entries_by_ts[t.entry_ms].append(idx)
        exits_by_ts[t.exit_ms].append(idx)

    realized_eq = start_equity_eur
    peak_b = start_equity_eur
    dd_b = dd_a
    open_indices: set[int] = set()
    last_known_mtm: Dict[int, float] = {}

    for ts in grid_ts:
        for idx in entries_by_ts.get(ts, ()):
            open_indices.add(idx)
            cm = curve_maps[idx]
            if cm is not None and ts in cm:
                last_known_mtm[idx] = cm[ts]
            else:
                last_known_mtm[idx] = ordered[idx].worst_mtm_pnl_eur

        # Update intrabar MTM for open trades at ts (BEFORE closing trades at ts)
        if open_indices:
            unrealized_sum = 0.0
            for idx in open_indices:
                cm = curve_maps[idx]
                if cm is not None and ts in cm:
                    val = cm[ts]
                    last_known_mtm[idx] = val
                elif cm is not None:
                    val = last_known_mtm.get(idx, 0.0)
                else:
                    val = ordered[idx].worst_mtm_pnl_eur
                unrealized_sum += val
            mtm_eq = realized_eq + unrealized_sum
            if peak_b > 1e-12:
                dd_b = max(dd_b, max(0.0, (peak_b - mtm_eq) / peak_b))

        # Now realize trades exiting at ts
        for idx in exits_by_ts.get(ts, ()):
            if idx in open_indices:
                open_indices.remove(idx)
            last_known_mtm.pop(idx, None)
            realized_eq += ordered[idx].net_eur
            if realized_eq > peak_b:
                peak_b = realized_eq
            if peak_b > 1e-12:
                dd_b = max(dd_b, max(0.0, (peak_b - realized_eq) / peak_b))

    if dd_b < dd_a:
        dd_b = dd_a
    return final_eq, dd_a, dd_b


def compute_portfolio_metrics(
    trades: Sequence[SimulatedTrade],
    initial_equity_eur: float = INITIAL_EQUITY_EUR,
) -> Dict[str, Any]:
    """Compute exact accounting metrics, concurrent dual DD (DD_A <= DD_B), HARD21, and dynamic Q1..Q4."""
    ordered = sorted(trades, key=lambda t: (t.exit_ms, t.entry_ms, t.symbol))
    gross = sum(t.gross_eur for t in ordered)
    spread = sum(t.spread_cost_eur for t in ordered)
    commission = sum(t.commission_eur for t in ordered)
    slippage = sum(t.slippage_eur for t in ordered)
    swap_signed = sum(t.swap_eur for t in ordered)
    total_costs = spread + commission + slippage - swap_signed
    net = sum(t.net_eur for t in ordered)

    wins = sum(t.net_eur for t in ordered if t.net_eur > 0.0)
    losses = sum(-t.net_eur for t in ordered if t.net_eur < 0.0)
    if losses > 1e-12:
        pf = wins / losses
    elif wins > 1e-12:
        pf = 999.0
    else:
        pf = 0.0

    final_eq, dd_a, dd_b = _compute_dual_dd(ordered, initial_equity_eur)

    all_weeks = all_dev_iso_weeks()
    weekly_counts: Dict[Tuple[int, int], int] = {wk: 0 for wk in all_weeks}
    active_days = set()
    for t in ordered:
        d = dt.datetime.fromtimestamp(t.exit_ms / 1000.0, tz=dt.timezone.utc).date()
        active_days.add(d)
        if t.hard21_eligible:
            iso = d.isocalendar()
            key = (int(iso[0]), int(iso[1]))
            if key in weekly_counts:
                weekly_counts[key] += 1

    counts_list = list(weekly_counts.values())
    weeks_ge_21 = sum(1 for c in counts_list if c >= 21)
    weeks_zero = sum(1 for c in counts_list if c == 0)
    total_weeks = len(counts_list)

    # Quarter breakdown with dynamic carry-forward equity (R1-m3) and concurrent dual DD (R1-M4)
    quarters_out: Dict[str, Any] = {}
    pos_quarters = 0
    running_q_eq = initial_equity_eur
    for q_name, q_start, q_end in DEV_QUARTERS:
        q_trades = [t for t in ordered if q_start <= t.exit_ms < q_end]
        q_gross = sum(t.gross_eur for t in q_trades)
        q_spread = sum(t.spread_cost_eur for t in q_trades)
        q_comm = sum(t.commission_eur for t in q_trades)
        q_slip = sum(t.slippage_eur for t in q_trades)
        q_swap = sum(t.swap_eur for t in q_trades)
        q_costs = q_spread + q_comm + q_slip - q_swap
        q_net = sum(t.net_eur for t in q_trades)
        if q_net > 0.0:
            pos_quarters += 1
        q_wins = sum(t.net_eur for t in q_trades if t.net_eur > 0.0)
        q_losses = sum(-t.net_eur for t in q_trades if t.net_eur < 0.0)
        q_pf = (q_wins / q_losses) if q_losses > 1e-12 else (999.0 if q_wins > 1e-12 else 0.0)

        q_start_eq = running_q_eq
        q_end_eq, q_dd_a, q_dd_b = _compute_dual_dd(q_trades, q_start_eq)
        running_q_eq = q_end_eq

        q_active_days = {
            dt.datetime.fromtimestamp(t.exit_ms / 1000.0, tz=dt.timezone.utc).date()
            for t in q_trades
        }
        total_q_days = (q_end - q_start) // MS_PER_DAY
        quarters_out[q_name] = {
            "cycles": len(q_trades),
            "start_equity_eur": round(q_start_eq, 6),
            "end_equity_eur": round(q_end_eq, 6),
            "gross_eur": round(q_gross, 6),
            "costs_eur": round(q_costs, 6),
            "net_eur": round(q_net, 6),
            "pf": round(q_pf, 6),
            "dd_a_pct": round(100.0 * q_dd_a, 4),
            "dd_b_pct": round(100.0 * q_dd_b, 4),
            "active_days": len(q_active_days),
            "inactive_days": int(total_q_days - len(q_active_days)),
        }

    total_dev_days = (MAX_ALLOWED_UTC_MS - MIN_ALLOWED_UTC_MS) // MS_PER_DAY
    return {
        "cycles": len(ordered),
        "initial_equity_eur": round(initial_equity_eur, 2),
        "final_equity_eur": round(final_eq, 6),
        "gross_eur": round(gross, 6),
        "costs_breakdown_eur": {
            "spread_eur": round(spread, 6),
            "commission_eur": round(commission, 6),
            "slippage_eur": round(slippage, 6),
            "swap_signed_eur": round(swap_signed, 6),
            "total_costs_eur": round(total_costs, 6),
        },
        "net_eur": round(net, 6),
        "accounting_residual_eur": round(net - (gross - total_costs), 12),
        "pf": round(pf, 6),
        "dd_a_pct": round(100.0 * dd_a, 4),
        "dd_b_pct": round(100.0 * dd_b, 4),
        "dd_invariant_ok": dd_a <= dd_b + 1e-12,
        "hard21": {
            "total_calendar_weeks": total_weeks,
            "weeks_with_zero_cycles": weeks_zero,
            "weeks_ge_21_eligible": weeks_ge_21,
            "pass_rate": round(weeks_ge_21 / total_weeks, 6) if total_weeks else 0.0,
            "min_weekly_cycles": min(counts_list) if counts_list else 0,
            "median_weekly_cycles": round(statistics.median(counts_list), 2) if counts_list else 0.0,
            "max_weekly_cycles": max(counts_list) if counts_list else 0,
            "satisfied": weeks_ge_21 == total_weeks and total_weeks > 0,
        },
        "active_days": len(active_days),
        "inactive_days": int(total_dev_days - len(active_days)),
        "positive_quarters": pos_quarters,
        "quarters": quarters_out,
    }


# ---------------------------------------------------------------------------
# H3 Ablation: Baseline_Stop vs E1 vs E2 vs 200 MC Random-Entry + Shadow_M5
# ---------------------------------------------------------------------------

def run_h3_ablation(
    h1_bars: Dict[str, BarSeries],
    m5_bars: Dict[str, BarSeries],
    cycles: Sequence[BaselineCycle],
    terms: Dict[str, ContractTerm],
    sigma_1h_map: Dict[str, List[float]],
    n_mc: int = MC_RANDOM_ENTRY_ITERATIONS,
    mc_seed: int = MC_RANDOM_ENTRY_SEED,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    """Run H3 exit ablation, 200 MC Random-Entry benchmark, and Shadow_M5 alignment.

    R1-M2/R1-M3/R1-M4/R1-m3 compliant:
    - Causal closed-bar H1 sigma and FX conversion at entry_ms.
    - Zero post-hoc baseline_stop_dist or exit_mid conditioning.
    - MC Random-Entry uses ContractTerm swap for r_dir and causal FX at r_entry_ms.
    - Dynamic equity carry-forward across trades and concurrent M5 MTM DD_B.
    """
    prepared_entries: List[Dict[str, Any]] = []
    for c in cycles:
        if c.symbol not in m5_bars or len(m5_bars[c.symbol]) == 0:
            continue
        m5 = m5_bars[c.symbol]
        start_idx = bisect.bisect_left(m5.open_ms, c.entry_ms)
        if start_idx >= len(m5):
            start_idx = len(m5) - 1
        entry_ms = m5.open_ms[start_idx]
        term = terms.get(c.symbol)
        eur_per_px = infer_eur_per_price_unit(term, c.units, h1_bars, entry_ms)
        comm = compute_commission_eur(term, c.units, m5.mid_o(start_idx), eur_per_px)
        sigma_h = lookup_causal_sigma_h(h1_bars.get(c.symbol), sigma_1h_map.get(c.symbol), entry_ms, c.horizon_hours)
        prepared_entries.append({
            "cycle": c,
            "m5": m5,
            "start_idx": start_idx,
            "term": term,
            "eur_per_px": eur_per_px,
            "commission_eur": comm,
            "sigma_h": sigma_h,
        })

    valid_indices_cache: Dict[Tuple[str, int], List[int]] = {}
    group_counts: Dict[str, int] = defaultdict(int)
    for e in prepared_entries:
        key = (e["cycle"].symbol, e["cycle"].horizon_hours)
        group_counts[f"{key[0]}:H{key[1]}"] += 1
        if key not in valid_indices_cache:
            m5 = e["m5"]
            h_ms = e["cycle"].horizon_hours * MS_PER_HOUR
            last_ms = m5.open_ms[-1]
            cutoff = min(last_ms - h_ms, MAX_ALLOWED_UTC_MS - 1 - h_ms)
            max_idx = bisect.bisect_right(m5.open_ms, cutoff) - 1
            if max_idx < 0:
                max_idx = max(0, len(m5) - 1)
            valid_indices_cache[key] = list(range(0, max_idx + 1))

    variants_out: Dict[str, Any] = {}
    sim_by_variant: Dict[str, List[SimulatedTrade]] = {}

    for v_idx, variant in enumerate(("Baseline_Stop", "E1", "E2")):
        # Propagate dynamic realized equity across entries as prior simulated trades close (R1-m3)
        trades: List[SimulatedTrade] = []
        pending_closes: List[Tuple[int, float]] = []
        running_eq = INITIAL_EQUITY_EUR

        for e in prepared_entries:
            c: BaselineCycle = e["cycle"]
            entry_ms = e["m5"].open_ms[e["start_idx"]]
            still_open: List[Tuple[int, float]] = []
            for x_ms, x_net in pending_closes:
                if x_ms <= entry_ms:
                    running_eq += x_net
                else:
                    still_open.append((x_ms, x_net))
            pending_closes = still_open

            tr = simulate_m5_trade(
                m5=e["m5"],
                start_idx=e["start_idx"],
                direction=c.direction,
                units=c.units,
                horizon_hours=c.horizon_hours,
                sigma_h=e["sigma_h"],
                variant=variant,
                eur_per_price_unit=e["eur_per_px"],
                commission_eur=e["commission_eur"],
                slippage_bps_per_side=slippage_bps_per_side,
                term=e["term"],
                calibrated_swap_per_hour=None,
                equity_ref_eur=max(1.0, running_eq),
                record_mtm_curve=True,
            )
            trades.append(tr)
            pending_closes.append((tr.exit_ms, tr.net_eur))

        sim_by_variant[variant] = trades
        metrics = compute_portfolio_metrics(trades, INITIAL_EQUITY_EUR)

        # 200 MC Random-Entry: direction-aware ContractTerm swap & causal FX at r_entry_ms (R1-M3)
        rng = random.Random(mc_seed + v_idx * 1009)
        mc_nets: List[float] = []
        mc_pfs: List[float] = []
        ge_count = 0
        strat_net = metrics["net_eur"]

        for _ in range(n_mc):
            mc_net_sum = 0.0
            mc_wins = 0.0
            mc_losses = 0.0
            mc_eq = INITIAL_EQUITY_EUR
            for e in prepared_entries:
                c = e["cycle"]
                m5 = e["m5"]
                key = (c.symbol, c.horizon_hours)
                pool = valid_indices_cache[key]
                r_idx = pool[rng.randrange(len(pool))]
                r_dir = 1 if rng.random() < 0.5 else -1
                r_entry_ms = m5.open_ms[r_idx]
                r_sigma = lookup_causal_sigma_h(
                    h1_bars.get(c.symbol), sigma_1h_map.get(c.symbol), r_entry_ms, c.horizon_hours
                )
                r_eur_per_px = infer_eur_per_price_unit(e["term"], c.units, h1_bars, r_entry_ms)
                r_comm = compute_commission_eur(e["term"], c.units, m5.mid_o(r_idx), r_eur_per_px)
                mc_tr = simulate_m5_trade(
                    m5=m5,
                    start_idx=r_idx,
                    direction=r_dir,
                    units=c.units,
                    horizon_hours=c.horizon_hours,
                    sigma_h=r_sigma,
                    variant=variant,
                    eur_per_price_unit=r_eur_per_px,
                    commission_eur=r_comm,
                    slippage_bps_per_side=slippage_bps_per_side,
                    term=e["term"],
                    calibrated_swap_per_hour=None,
                    equity_ref_eur=max(1.0, mc_eq),
                    record_mtm_curve=False,
                )
                mc_net_sum += mc_tr.net_eur
                mc_eq += mc_tr.net_eur
                if mc_tr.net_eur > 0.0:
                    mc_wins += mc_tr.net_eur
                elif mc_tr.net_eur < 0.0:
                    mc_losses += -mc_tr.net_eur
            mc_pf = (mc_wins / mc_losses) if mc_losses > 1e-12 else (999.0 if mc_wins > 1e-12 else 0.0)
            mc_nets.append(mc_net_sum)
            mc_pfs.append(mc_pf)
            if mc_net_sum >= strat_net:
                ge_count += 1

        mc_nets_sorted = sorted(mc_nets)
        mc_pfs_sorted = sorted(mc_pfs)
        p_emp = (1.0 + ge_count) / (n_mc + 1.0)

        promote = (
            metrics["net_eur"] > 0.0
            and metrics["pf"] >= 1.15
            and metrics["dd_b_pct"] < 25.0
            and metrics["positive_quarters"] >= 3
            and p_emp <= 0.05
        )
        variants_out[variant] = {
            "metrics": metrics,
            "vs_cash_net_eur": round(metrics["net_eur"] - 0.0, 6),
            "mc_random_entry": {
                "iterations": n_mc,
                "seed": mc_seed + v_idx * 1009,
                "matched_total_entries": len(prepared_entries),
                "matched_entries_per_symbol_horizon": dict(sorted(group_counts.items())),
                "net_eur_mean": round(sum(mc_nets) / len(mc_nets), 6) if mc_nets else 0.0,
                "net_eur_median": round(quantile_sorted(mc_nets_sorted, 0.50), 6),
                "net_eur_p05": round(quantile_sorted(mc_nets_sorted, 0.05), 6),
                "net_eur_p95": round(quantile_sorted(mc_nets_sorted, 0.95), 6),
                "pf_mean": round(sum(mc_pfs) / len(mc_pfs), 6) if mc_pfs else 0.0,
                "pf_median": round(quantile_sorted(mc_pfs_sorted, 0.50), 6),
                "pf_p95": round(quantile_sorted(mc_pfs_sorted, 0.95), 6),
                "p_emp": round(p_emp, 6),
            },
            "verdict": "PROMOTE" if promote else "KILL",
        }

    realized_vec: List[float] = []
    shadow_m5_vec: List[float] = []
    shadow_mid_vec: List[float] = []
    baseline_sim = sim_by_variant.get("Baseline_Stop", [])
    for e, sim_tr in zip(prepared_entries, baseline_sim):
        c: BaselineCycle = e["cycle"]
        m5: BarSeries = e["m5"]
        realized_vec.append(c.net_eur)
        shadow_m5_vec.append(sim_tr.net_eur)
        maturity_ms = min(c.entry_ms + c.horizon_hours * MS_PER_HOUR, MAX_ALLOWED_UTC_MS - 1)
        end_idx = max(e["start_idx"], bisect.bisect_right(m5.open_ms, maturity_ms) - 1)
        naive_mid_pnl = c.direction * (m5.mid_c(end_idx) - m5.mid_o(e["start_idx"])) * e["eur_per_px"]
        shadow_mid_vec.append(naive_mid_pnl)

    n_cf = len(realized_vec)
    r_m5_p = pearson_corr(shadow_m5_vec, realized_vec)
    r_m5_s = spearman_corr(shadow_m5_vec, realized_vec)
    mae_m5 = (sum(abs(a - b) for a, b in zip(shadow_m5_vec, realized_vec)) / n_cf) if n_cf else 0.0

    r_mid_p = pearson_corr(shadow_mid_vec, realized_vec)
    r_mid_s = spearman_corr(shadow_mid_vec, realized_vec)
    mae_mid = (sum(abs(a - b) for a, b in zip(shadow_mid_vec, realized_vec)) / n_cf) if n_cf else 0.0

    shadow_promote = (r_m5_p >= 0.70) and (mae_mid > 0 and mae_m5 < 0.5 * mae_mid)

    return {
        "cash_benchmark": {
            "initial_equity_eur": INITIAL_EQUITY_EUR,
            "final_equity_eur": INITIAL_EQUITY_EUR,
            "net_eur": 0.0,
            "dd_a_pct": 0.0,
            "dd_b_pct": 0.0,
        },
        "variants": variants_out,
        "counterfactual_alignment": {
            "n_cycles": n_cf,
            "shadow_m5_pearson_r": round(r_m5_p, 6),
            "shadow_m5_spearman_rho": round(r_m5_s, 6),
            "shadow_m5_mae_eur": round(mae_m5, 6),
            "shadow_mid_to_mid_pearson_r": round(r_mid_p, 6),
            "shadow_mid_to_mid_spearman_rho": round(r_mid_s, 6),
            "shadow_mid_to_mid_mae_eur": round(mae_mid, 6),
            "verdict": "PROMOTE" if shadow_promote else "KILL",
        },
    }


# ---------------------------------------------------------------------------
# H2 Ablation: Strictly Causal Universe Partition + F_lead & V_macro (R1-M1, R1-m2)
# ---------------------------------------------------------------------------

def partition_universe_generic(
    h1_bars: Dict[str, BarSeries],
    terms: Dict[str, ContractTerm],
    sigma_1h_map: Dict[str, List[float]],
    equity_eur: float = INITIAL_EQUITY_EUR,
    as_of_ms: Optional[int] = None,
    warmup_bars: int = 48,
) -> Dict[str, Any]:
    """Strictly causal generic monetary feasibility filter (R1-M1, ZERO hardcoded names).

    - Fail-closed if equity_eur <= 0 or non-finite.
    - Uses ONLY closed H1 bars (open_ms + 1h <= effective_as_of_ms). When as_of_ms is
      None, uses the initial causal warmup prefix (first warmup_bars closed bars),
      NEVER the full year or the last bar of the year.
    - Fail-closed: any symbol with margin_min_lot <= 0 or wcl_min_lot <= 0 (or non-finite)
      is marked feasible_300eur=False and excluded from executable_300eur.
    """
    if not math.isfinite(equity_eur) or equity_eur <= 0.0:
        raise ValueError(f"Fail-closed: equity_eur must be > 0, got {equity_eur}")

    executable: List[str] = []
    infeasible_info: List[str] = []
    rejected_invalid: List[str] = []
    details: Dict[str, Any] = {}

    max_margin = MAX_MARGIN_EQUITY_RATIO * equity_eur
    max_wcl = MAX_WCL_EQUITY_RATIO * equity_eur

    for sym in sorted(h1_bars.keys()):
        series = h1_bars[sym]
        if len(series) == 0:
            continue
        term = terms.get(sym)
        if term is None:
            continue

        if as_of_ms is not None:
            # Closed H1 bars satisfy open_ms + MS_PER_HOUR <= as_of_ms
            end_count = bisect.bisect_right(series.open_ms, as_of_ms - MS_PER_HOUR)
            eff_as_of_ms = as_of_ms
        else:
            # Causal initial warmup prefix (never full-year look-ahead)
            end_count = min(len(series), max(1, int(warmup_bars)))
            eff_as_of_ms = series.open_ms[end_count - 1] + MS_PER_HOUR

        if end_count <= 0:
            rejected_invalid.append(sym)
            details[sym] = {
                "margin_min_lot_eur": 0.0,
                "wcl_min_lot_eur": 0.0,
                "feasible_300eur": False,
                "fail_closed_reason": "NO_CLOSED_BARS_AT_AS_OF",
            }
            continue

        mids = [series.mid_c(i) for i in range(end_count)]
        med_px = statistics.median(mids)
        sig_list = sigma_1h_map.get(sym)
        if sig_list and len(sig_list) >= end_count:
            med_sig_1h = statistics.median(sig_list[:end_count])
        else:
            med_sig_1h = DEFAULT_PRIOR_SIGMA_1H
        sigma_24h = med_sig_1h * math.sqrt(24.0)
        q2eur = estimate_quote_to_eur(term.quote_asset, h1_bars, eff_as_of_ms)
        margin_min_lot = term.margin_per_unit_eur * term.min_units
        wcl_min_lot = 2.0 * sigma_24h * med_px * term.min_units * q2eur

        # Fail-closed on non-positive or non-finite margin / WCL
        if (
            not math.isfinite(margin_min_lot)
            or margin_min_lot <= 0.0
            or not math.isfinite(wcl_min_lot)
            or wcl_min_lot <= 0.0
        ):
            rejected_invalid.append(sym)
            details[sym] = {
                "margin_min_lot_eur": round(margin_min_lot, 4) if math.isfinite(margin_min_lot) else 0.0,
                "wcl_min_lot_eur": round(wcl_min_lot, 4) if math.isfinite(wcl_min_lot) else 0.0,
                "feasible_300eur": False,
                "fail_closed_reason": "NON_POSITIVE_MARGIN_OR_WCL",
            }
            continue

        is_feasible = (margin_min_lot <= max_margin) and (wcl_min_lot <= max_wcl)
        if is_feasible:
            executable.append(sym)
        else:
            infeasible_info.append(sym)
        details[sym] = {
            "margin_min_lot_eur": round(margin_min_lot, 4),
            "wcl_min_lot_eur": round(wcl_min_lot, 4),
            "feasible_300eur": is_feasible,
            "causal_bars_used": end_count,
        }

    return {
        "thresholds": {
            "equity_eur": equity_eur,
            "max_margin_eur": round(max_margin, 2),
            "max_wcl_eur": round(max_wcl, 2),
        },
        "causality_mode": "CLOSED_BARS_LE_AS_OF" if as_of_ms is not None else f"INITIAL_WARMUP_PREFIX_{warmup_bars}H",
        "executable_300eur": executable,
        "infeasible_info_sources": infeasible_info,
        "rejected_fail_closed": rejected_invalid,
        "per_symbol": details,
    }


def _build_h1_time_grid(h1_bars: Dict[str, BarSeries], symbols: Sequence[str]) -> List[int]:
    ts_set = set()
    for sym in symbols:
        if sym in h1_bars:
            ts_set.update(h1_bars[sym].open_ms)
    return sorted(ts_set)


def run_h2_ablation(
    h1_bars: Dict[str, BarSeries],
    terms: Dict[str, ContractTerm],
    sigma_1h_map: Dict[str, List[float]],
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
    n_placebo: int = PLACEBO_PERMUTATIONS,
    placebo_seed: int = PLACEBO_SEED,
) -> Dict[str, Any]:
    """Evaluate causal cross-asset F_lead and V_macro with 4-fold WF, 200 calendar-block placebo, BH-FDR."""
    # Causal warmup-prefix partition (ZERO full-year look-ahead, R1-M1)
    partition = partition_universe_generic(h1_bars, terms, sigma_1h_map, INITIAL_EQUITY_EUR)
    exec_syms: List[str] = partition["executable_300eur"]
    info_syms: List[str] = partition["infeasible_info_sources"]

    idx_by_sym: Dict[str, Dict[int, int]] = {}
    for sym, s in h1_bars.items():
        idx_by_sym[sym] = {ts: i for i, ts in enumerate(s.open_ms)}

    grid = _build_h1_time_grid(h1_bars, list(exec_syms) + list(info_syms))
    if not exec_syms or not info_syms or len(grid) < 60:
        return {
            "partition": partition,
            "banned_killed_proxies_checked": sorted(BANNED_KILLED_PROXIES),
            "family_size_m": 0,
            "hypotheses": [],
            "promoted_count": 0,
            "verdict": "KILL",
            "note": "Insufficient executable or infeasible info-source symbols on H1 grid.",
        }

    info_vol_ratio_by_sym: Dict[str, List[float]] = {}
    for sym in info_syms:
        s = h1_bars[sym]
        n = len(s)
        ratios = [1.0] * n
        rets = [0.0] * n
        for i in range(1, n):
            p0, p1 = s.mid_c(i - 1), s.mid_c(i)
            rets[i] = math.log(p1 / p0) if (p0 > 0 and p1 > 0) else 0.0
        for i in range(n):
            if i >= 24:
                w24 = rets[max(1, i - 23) : i + 1]
                m24 = sum(w24) / len(w24)
                sd24 = math.sqrt(sum((r - m24) ** 2 for r in w24) / max(len(w24) - 1, 1))
                w240 = rets[max(1, i - 239) : i + 1]
                m240 = sum(w240) / len(w240)
                sd240 = math.sqrt(sum((r - m240) ** 2 for r in w240) / max(len(w240) - 1, 1))
                ratios[i] = (sd24 / sd240) if sd240 > 1e-12 else 1.0
        info_vol_ratio_by_sym[sym] = ratios

    v_macro_ratio: Dict[int, float] = {}
    for ts in grid:
        vr_vals: List[float] = []
        for sym in info_syms:
            s = h1_bars[sym]
            i = bisect.bisect_right(s.open_ms, ts) - 1
            if i >= 0:
                vr_vals.append(info_vol_ratio_by_sym[sym][i])
        if vr_vals:
            v_macro_ratio[ts] = sum(vr_vals) / len(vr_vals)

    f_lead_series: Dict[str, Dict[int, float]] = {}
    for w in H2_LEAD_WINDOWS_HOURS:
        fname = f"F_lead_{w}h"
        assert_not_banned_proxy(fname)
        fmap: Dict[int, float] = {}
        for ts in grid:
            vals: List[float] = []
            for sym in info_syms:
                s = h1_bars[sym]
                i = bisect.bisect_right(s.open_ms, ts) - 1
                if i >= w:
                    p_now = s.mid_c(i)
                    p_prev = s.mid_c(i - w)
                    sig1h = sigma_1h_map[sym][i]
                    if p_now > 0 and p_prev > 0:
                        vals.append(math.log(p_now / p_prev) / max(1e-6, sig1h * math.sqrt(w)))
            if vals:
                fmap[ts] = sum(vals) / len(vals)
        f_lead_series[fname] = fmap

    assert_not_banned_proxy("V_macro_dir")
    assert_not_banned_proxy("V_macro_regime_F_lead_12h")
    v_macro_dir_map: Dict[int, float] = {}
    v_macro_regime_map: Dict[int, float] = {}
    lead12 = f_lead_series["F_lead_12h"]
    for ts in grid:
        if ts in v_macro_ratio:
            v_macro_dir_map[ts] = v_macro_ratio[ts] - 1.0
            if ts in lead12:
                v_macro_regime_map[ts] = lead12[ts] if v_macro_ratio[ts] >= 1.0 else 0.0

    feature_catalog: List[Tuple[str, Dict[int, float]]] = [
        ("F_lead_4h", f_lead_series["F_lead_4h"]),
        ("F_lead_12h", f_lead_series["F_lead_12h"]),
        ("F_lead_24h", f_lead_series["F_lead_24h"]),
        ("V_macro_dir", v_macro_dir_map),
        ("V_macro_regime_F_lead_12h", v_macro_regime_map),
    ]

    hypotheses_raw: List[Dict[str, Any]] = []
    h_idx_counter = 0

    for fname, fmap in feature_catalog:
        assert_not_banned_proxy(fname)
        for horizon in H2_EVAL_HORIZONS_HOURS:
            h_idx_counter += 1
            # Preserve FULL hourly calendar grid for 48h calendar blocks & sign-aware swap (R1-m2)
            full_sig_list: List[float] = []
            full_gross_ret_list: List[float] = []
            full_base_cost_list: List[float] = []
            full_long_swap_list: List[float] = []
            full_short_swap_list: List[float] = []
            full_valid_mask: List[bool] = []

            active_net_bps_list: List[float] = []
            active_gross_bps_list: List[float] = []
            active_cost_bps_list: List[float] = []
            quarter_net_map: Dict[str, List[float]] = {q[0]: [] for q in DEV_QUARTERS}

            for ts in grid:
                close_ms = ts + MS_PER_HOUR  # H2 evaluates at bar-close of bar ts (R1-M2)
                fval = fmap.get(ts, 0.0)
                sig = 1.0 if fval > 0.0 else (-1.0 if fval < 0.0 else 0.0)

                step_gross: List[float] = []
                step_base_cost: List[float] = []
                step_long_swap: List[float] = []
                step_short_swap: List[float] = []

                for sym in exec_syms:
                    s = h1_bars[sym]
                    pos_map = idx_by_sym[sym]
                    if ts not in pos_map:
                        continue
                    i0 = pos_map[ts]
                    target_ms = ts + horizon * MS_PER_HOUR
                    if target_ms >= MAX_ALLOWED_UTC_MS:
                        continue
                    i1 = bisect.bisect_left(s.open_ms, target_ms)
                    if i1 >= len(s) or s.open_ms[i1] - target_ms > 2 * MS_PER_HOUR:
                        continue
                    m0 = s.mid_c(i0)
                    m1 = s.mid_c(i1)
                    if m0 <= 0 or m1 <= 0:
                        continue
                    gross_bps = ((m1 - m0) / m0) * 1e4
                    sp0 = max(0.0, s.ask_c[i0] - s.bid_c[i0]) / m0 * 1e4
                    sp1 = max(0.0, s.ask_c[i1] - s.bid_c[i1]) / m1 * 1e4
                    spread_bps = 0.5 * (sp0 + sp1)

                    term = terms.get(sym)
                    q2eur = estimate_quote_to_eur(term.quote_asset if term else "USD", h1_bars, close_ms)
                    units = term.min_units if term else 1.0
                    eur_per_px = units * q2eur
                    notional_eur = max(1e-6, m0 * eur_per_px)
                    comm_eur = compute_commission_eur(term, units, m0, eur_per_px)
                    comm_bps = (comm_eur / notional_eur) * 1e4
                    slip_bps = 2.0 * slippage_bps_per_side

                    l_swap_eur = compute_signed_swap_eur(term, 1, units, m0, eur_per_px, float(horizon))
                    s_swap_eur = compute_signed_swap_eur(term, -1, units, m0, eur_per_px, float(horizon))
                    l_swap_bps = (l_swap_eur / notional_eur) * 1e4
                    s_swap_bps = (s_swap_eur / notional_eur) * 1e4

                    step_gross.append(gross_bps)
                    step_base_cost.append(spread_bps + comm_bps + slip_bps)
                    step_long_swap.append(l_swap_bps)
                    step_short_swap.append(s_swap_bps)

                if not step_gross:
                    full_sig_list.append(0.0)
                    full_gross_ret_list.append(0.0)
                    full_base_cost_list.append(0.0)
                    full_long_swap_list.append(0.0)
                    full_short_swap_list.append(0.0)
                    full_valid_mask.append(False)
                    continue

                avg_gross = sum(step_gross) / len(step_gross)
                avg_base_cost = sum(step_base_cost) / len(step_base_cost)
                avg_l_swap = sum(step_long_swap) / len(step_long_swap)
                avg_s_swap = sum(step_short_swap) / len(step_short_swap)

                full_sig_list.append(sig)
                full_gross_ret_list.append(avg_gross)
                full_base_cost_list.append(avg_base_cost)
                full_long_swap_list.append(avg_l_swap)
                full_short_swap_list.append(avg_s_swap)
                full_valid_mask.append(True)

                if sig != 0.0:
                    chosen_swap = avg_l_swap if sig > 0.0 else avg_s_swap
                    eff_cost = avg_base_cost - chosen_swap
                    net_bps = sig * avg_gross - eff_cost
                    active_gross_bps_list.append(sig * avg_gross)
                    active_cost_bps_list.append(eff_cost)
                    active_net_bps_list.append(net_bps)
                    quarter_net_map[quarter_for_ms(ts)].append(net_bps)

            mean_net, t_nw, p_nw = newey_west_t_stat(active_net_bps_list, max_lag=horizon)
            mean_gross = (sum(active_gross_bps_list) / len(active_gross_bps_list)) if active_gross_bps_list else 0.0
            mean_cost = (sum(active_cost_bps_list) / len(active_cost_bps_list)) if active_cost_bps_list else 0.0

            q_summary: Dict[str, Any] = {}
            pos_q = 0
            for q_name, _, _ in DEV_QUARTERS:
                vals = quarter_net_map[q_name]
                qm = (sum(vals) / len(vals)) if vals else 0.0
                if qm > 0.0 and len(vals) > 0:
                    pos_q += 1
                q_summary[q_name] = {
                    "n_obs": len(vals),
                    "mean_net_bps": round(qm, 6),
                }

            placebo = block_permutation_placebo(
                signals=full_sig_list,
                target_returns_bps=full_gross_ret_list,
                cost_bps=full_base_cost_list,
                block_size=PLACEBO_BLOCK_HOURS,
                n_perm=n_placebo,
                seed=placebo_seed + h_idx_counter * 97,
                long_swap_bps=full_long_swap_list,
                short_swap_bps=full_short_swap_list,
                valid_mask=full_valid_mask,
            )

            hypotheses_raw.append({
                "feature": fname,
                "horizon_hours": horizon,
                "n_obs": len(active_net_bps_list),
                "mean_gross_bps": round(mean_gross, 6),
                "mean_cost_bps": round(mean_cost, 6),
                "mean_net_bps": round(mean_net, 6),
                "t_nw": round(t_nw, 6),
                "p_nw": round(p_nw, 8),
                "placebo": placebo,
                "positive_quarters": pos_q,
                "quarters": q_summary,
            })

    p_vec = [h["p_nw"] for h in hypotheses_raw]
    q_vec = benjamini_hochberg_fdr(p_vec)
    promoted = 0
    for h, q_bh in zip(hypotheses_raw, q_vec):
        assert_not_banned_proxy(h["feature"])
        h["q_bh"] = round(q_bh, 8)
        is_promoted = (
            q_bh <= 0.05
            and h["placebo"]["p_placebo"] <= 0.05
            and h["mean_net_bps"] >= 5.0
            and h["positive_quarters"] >= 3
        )
        h["verdict"] = "PROMOTE" if is_promoted else "KILL"
        if is_promoted:
            promoted += 1

    return {
        "partition": partition,
        "banned_killed_proxies_checked": sorted(BANNED_KILLED_PROXIES),
        "family_size_m": len(hypotheses_raw),
        "hypotheses": hypotheses_raw,
        "promoted_count": promoted,
        "verdict": "PROMOTE" if promoted > 0 else "KILL",
    }


# ---------------------------------------------------------------------------
# Report Rendering (JSON + Markdown, Aggregated Only, Zero Raw Data)
# ---------------------------------------------------------------------------

def render_markdown_report(report: Dict[str, Any]) -> str:
    bt = chr(96)
    lines: List[str] = [
        "# Track B (Phase 2) — Dev-Only M5 Custody Ablation (H2 / H3)",
        "",
        f"- **Schema:** {bt}{report['schema']}{bt}",
        f"- **Epistemic Verdict:** {bt}{report['verdict_epistemic']}{bt}",
        f"- **Window:** {bt}{report['window']}{bt} ({bt}{report['dev_boundary_utc']['min_inclusive']}{bt} -> {bt}{report['dev_boundary_utc']['max_exclusive']}{bt}, exclusive)",
        f"- **OOS Fail-Closed Guard:** {bt}fail_closed={report['oos_guard']['fail_closed']}{bt}, {bt}oos_rows_seen={report['oos_guard']['oos_rows_seen']}{bt}",
        f"- **Banned Killed Proxies Verified Absent:** {bt}{', '.join(report['banned_killed_proxies_checked'])}{bt}",
        "",
        "## H3 Ablation — Exit Architecture & 200 MC Random-Entry (Initial Equity = 300.00 EUR)",
        "",
        "| Variant | Cycles | Gross (EUR) | Costs (EUR) | Net (EUR) | PF | DD_A (%) | DD_B (%) | HARD21 (wks >=21 / total) | Q+ | MC Mean Net (EUR) | p_emp | Verdict |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|",
    ]
    h3 = report["h3_ablation"]
    for vname, vdata in h3["variants"].items():
        m = vdata["metrics"]
        mc = vdata["mc_random_entry"]
        h21 = m["hard21"]
        lines.append(
            f"| {vname} | {m['cycles']} | {m['gross_eur']:.2f} | {m['costs_breakdown_eur']['total_costs_eur']:.2f} | "
            f"{m['net_eur']:.2f} | {m['pf']:.3f} | {m['dd_a_pct']:.2f}% | {m['dd_b_pct']:.2f}% | "
            f"{h21['weeks_ge_21_eligible']}/{h21['total_calendar_weeks']} (0-cyc={h21['weeks_with_zero_cycles']}) | "
            f"{m['positive_quarters']}/4 | {mc['net_eur_mean']:.2f} | {mc['p_emp']:.4f} | **{vdata['verdict']}** |"
        )
    cf = h3["counterfactual_alignment"]
    lines.extend([
        "",
        f"- **Counterfactual Alignment (n={cf['n_cycles']}):** "
        f"r(Shadow_M5, Realized)={cf['shadow_m5_pearson_r']:.4f} (Spearman {cf['shadow_m5_spearman_rho']:.4f}, MAE {cf['shadow_m5_mae_eur']:.4f} EUR) vs. "
        f"r(Shadow_MidToMid, Realized)={cf['shadow_mid_to_mid_pearson_r']:.4f} (MAE {cf['shadow_mid_to_mid_mae_eur']:.4f} EUR) -> **{cf['verdict']}**",
        "",
        "### H3 Quarterly Breakdown (All 4 Dev Quarters — Dynamic Equity Carry-Forward)",
        "",
        "| Variant | Quarter | Cycles | Start Eq | End Eq | Gross (EUR) | Costs (EUR) | Net (EUR) | PF | DD_A (%) | DD_B (%) | Inactive Days |",
        "|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
    ])
    for vname, vdata in h3["variants"].items():
        for q_name in ("Q1", "Q2", "Q3", "Q4"):
            qd = vdata["metrics"]["quarters"][q_name]
            lines.append(
                f"| {vname} | {q_name} | {qd['cycles']} | {qd['start_equity_eur']:.2f} | {qd['end_equity_eur']:.2f} | "
                f"{qd['gross_eur']:.2f} | {qd['costs_eur']:.2f} | "
                f"{qd['net_eur']:.2f} | {qd['pf']:.3f} | {qd['dd_a_pct']:.2f}% | {qd['dd_b_pct']:.2f}% | {qd['inactive_days']} |"
            )

    h2 = report["h2_ablation"]
    lines.extend([
        "",
        "## H2 Ablation — Causal Cross-Asset Features (F_lead, V_macro) + 200 Placebo + BH-FDR",
        "",
        f"- **Generic Partition (300 EUR, {h2['partition']['causality_mode']}):** executable_300eur={len(h2['partition']['executable_300eur'])}, infeasible_info_sources={len(h2['partition']['infeasible_info_sources'])}, rejected_fail_closed={len(h2['partition']['rejected_fail_closed'])}",
        f"- **Family Size:** m={h2.get('family_size_m', 0)}, **Promoted:** {h2['promoted_count']}, **Overall H2 Verdict:** **{h2['verdict']}**",
        "",
        "| Feature | H | N | Gross (bps) | Cost (bps) | Net (bps) | t_NW | p_NW | q_BH | p_placebo | Q+ | Verdict |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|",
    ])
    for hyp in h2["hypotheses"]:
        lines.append(
            f"| {hyp['feature']} | {hyp['horizon_hours']}h | {hyp['n_obs']} | "
            f"{hyp['mean_gross_bps']:.2f} | {hyp['mean_cost_bps']:.2f} | {hyp['mean_net_bps']:.2f} | "
            f"{hyp['t_nw']:.3f} | {hyp['p_nw']:.4f} | {hyp['q_bh']:.4f} | "
            f"{hyp['placebo']['p_placebo']:.4f} | {hyp['positive_quarters']}/4 | **{hyp['verdict']}** |"
        )
    lines.append("")
    return "\n".join(lines)


def run_ablation_pipeline(
    window: str,
    h1_path: Path,
    m5_path: Path,
    cycles_path: Path,
    terms_path: Path,
    output_dir: Path,
    n_mc: int = MC_RANDOM_ENTRY_ITERATIONS,
    n_placebo: int = PLACEBO_PERMUTATIONS,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    """Execute full Dev-only read-only H2/H3 ablation pipeline and write JSON + MD."""
    validate_window(window)

    h1_bars = load_bid_ask_csv(h1_path, "h1_bid_ask.csv")
    m5_bars = load_bid_ask_csv(m5_path, "m5_bid_ask.csv")
    cycles = load_cycles_csv(cycles_path)
    terms = load_terms_json(terms_path)

    sigma_1h_map = build_causal_h1_sigma_map(h1_bars)

    h3_res = run_h3_ablation(
        h1_bars=h1_bars,
        m5_bars=m5_bars,
        cycles=cycles,
        terms=terms,
        sigma_1h_map=sigma_1h_map,
        n_mc=n_mc,
        mc_seed=MC_RANDOM_ENTRY_SEED,
        slippage_bps_per_side=slippage_bps_per_side,
    )
    h2_res = run_h2_ablation(
        h1_bars=h1_bars,
        terms=terms,
        sigma_1h_map=sigma_1h_map,
        slippage_bps_per_side=slippage_bps_per_side,
        n_placebo=n_placebo,
        placebo_seed=PLACEBO_SEED,
    )

    h3_promoted = any(v["verdict"] == "PROMOTE" for v in h3_res["variants"].values())

    report: Dict[str, Any] = {
        "schema": "mxm.track_b.dev_ablation_h2_h3.v1",
        "verdict_epistemic": "UNDEMONSTRATED",
        "window": window,
        "dev_boundary_utc": {
            "min_inclusive": ms_to_iso(MIN_ALLOWED_UTC_MS),
            "max_exclusive": ms_to_iso(MAX_ALLOWED_UTC_MS),
        },
        "oos_guard": {
            "fail_closed": True,
            "oos_rows_seen": 0,
        },
        "banned_killed_proxies_checked": sorted(BANNED_KILLED_PROXIES),
        "input_summary": {
            "h1_symbols": len(h1_bars),
            "h1_total_bars": sum(len(s) for s in h1_bars.values()),
            "m5_symbols": len(m5_bars),
            "m5_total_bars": sum(len(s) for s in m5_bars.values()),
            "baseline_cycles_count": len(cycles),
            "terms_symbols": len(terms),
        },
        "accounting_policy": {
            "initial_equity_eur": INITIAL_EQUITY_EUR,
            "min_commission_eur_per_side": MIN_COMMISSION_EUR_PER_SIDE,
            "slippage_bps_per_side": slippage_bps_per_side,
            "net_identity": "net_eur == gross_eur - (spread_eur + commission_eur + slippage_eur - swap_signed_eur)",
            "dd_invariant": "DD_A (realized) <= DD_B (concurrent portfolio intrabar M5 MTM)",
        },
        "h3_ablation": h3_res,
        "h2_ablation": h2_res,
        "overall_verdict": {
            "h3_exit_ablation": "PROMOTE" if h3_promoted else "KILL",
            "h3_shadow_m5_alignment": h3_res["counterfactual_alignment"]["verdict"],
            "h2_cross_asset": h2_res["verdict"],
        },
    }

    output_dir.mkdir(parents=True, exist_ok=True)
    json_path = output_dir / "track_b_h2_h3_ablation.json"
    md_path = output_dir / "track_b_h2_h3_ablation.md"
    json_path.write_text(json.dumps(report, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    md_path.write_text(render_markdown_report(report), encoding="utf-8")
    return report


def parse_args(argv: Optional[Sequence[str]] = None) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Track B Dev-Only M5 Custody Ablation (H2/H3)")
    p.add_argument("--window", required=True, help="Must be annual_2024_2025 (fail-closed)")
    p.add_argument("--h1", required=True, type=Path, help="Path to h1_bid_ask.csv")
    p.add_argument("--m5", required=True, type=Path, help="Path to m5_bid_ask.csv")
    p.add_argument("--cycles", required=True, type=Path, help="Path to baseline cycles.csv")
    p.add_argument("--terms", required=True, type=Path, help="Path to terms.normalized.json")
    p.add_argument("--output-dir", required=True, type=Path, help="Output directory for aggregated JSON/MD")
    p.add_argument("--mc-iterations", type=int, default=MC_RANDOM_ENTRY_ITERATIONS)
    p.add_argument("--placebo-permutations", type=int, default=PLACEBO_PERMUTATIONS)
    p.add_argument("--slippage-bps", type=float, default=DEFAULT_SLIPPAGE_BPS_PER_SIDE)
    return p.parse_args(argv)


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = parse_args(argv)
    report = run_ablation_pipeline(
        window=args.window,
        h1_path=args.h1,
        m5_path=args.m5,
        cycles_path=args.cycles,
        terms_path=args.terms,
        output_dir=args.output_dir,
        n_mc=args.mc_iterations,
        n_placebo=args.placebo_permutations,
        slippage_bps_per_side=args.slippage_bps,
    )
    print(json.dumps({
        "schema": report["schema"],
        "verdict_epistemic": report["verdict_epistemic"],
        "window": report["window"],
        "overall_verdict": report["overall_verdict"],
    }))
    return 0


if __name__ == "__main__":
    sys.exit(main())
