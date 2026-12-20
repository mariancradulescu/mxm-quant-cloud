"""MXM Track B (Dev-Only) — EXP-B3: True-Cost Cross-Asset (H2-Corrected),
M5 Microstructure (H4-Microstructure), and Swap-Carry + Cost-Efficiency Ranking.

Strictly READ-ONLY on custody-decrypted inputs from run 49406077996
(annual_2024_2025: 2024-10-01T00:00:00Z .. 2025-10-01T00:00:00Z).

Non-negotiable invariants (inheriting 100% of R2 APPROVED_FOR_PR guarantees):
1. Fail-closed OOS boundary guard: any timestamp < 2024-10-01T00:00:00Z or
   >= 2025-10-01T00:00:00Z (or window != "annual_2024_2025") raises
   OosBoundaryViolationError immediately.
2. Exact 1-to-1 broker commission parity with src/Mxm.Core/NativeBrokerContractCosts.cs:
   - Commission == 0 & PreciseMinimumWire == 0 => 0.00 EUR exact (NO artificial 0.10 EUR floor!).
   - Exact CommissionType 1..4 branches (USD/million, USD/lot, % value, quote/lot).
   - Exact MinimumCommissionType 1..2 & MinimumCommissionAsset FX conversion.
   - Round-trip commission enforced per side (entry at ASK/BID, exit at BID/ASK).
3. Zero look-ahead (R1-M1, R1-M2):
   - Generic 300 EUR universe partitioning uses only initial closed H1 warmup prefix
     (<= 48h), with fail-closed rejection on <= 0 equity/margin/WCL.
   - All H1/FX/sigma lookups at bar-open ts_ms use strictly closed H1 bars
     (open_ms + MS_PER_HOUR <= ts_ms).
   - All M5 microstructure features at ts_close_ms use strictly closed M5 bars
     (open_ms + MS_PER_M5 <= ts_close_ms).
4. Exact accounting & risk (R1-M3, R1-M4, R1-m1, R1-m2):
   - NET == GROSS - (spread + commission + slippage - signed_swap).
   - Dual drawdown DD_A <= DD_B via simultaneous multi-position M5 MTM sweep-line.
   - HARD21 reported across all 53 weeks including 0-cycle weeks + Q1..Q4 + inactive days.
   - 200 calendar-48h block placebo permutations with signed swap recomputed on permuted
     direction + fail-closed Newey-West HAC + Benjamini-Hochberg FDR (q_BH <= 0.05).
   - 200 causal Monte Carlo Random-Entry benchmarks matching entry count, holding
     distribution, and exact contract costs/swap for the random direction.
5. Explicit banned-proxy guard: BANNED_KILLED_PROXIES = {"xs_rel_strength_24h", "xs_rel_strength_120h"}.
6. Strict binary gate PROMOTE / KILL:
   q_BH <= 0.05 AND NET > +15.0 EUR AND PF >= 1.15 AND Q+ >= 3/4 AND DD_B < 25.0%
   AND p_emp <= 0.05 vs 200 MC Random-Entry.
7. Zero raw market bars, ticks, or secrets exported in JSON/Markdown outputs.
"""
from __future__ import annotations

import argparse
import bisect
import csv
import json
import math
import random
from collections import defaultdict
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, Iterable, List, Optional, Sequence, Tuple

# ---------------------------------------------------------------------------
# Constants & Strict Dev Boundary (2024-10-01T00:00:00Z .. 2025-10-01T00:00:00Z)
# ---------------------------------------------------------------------------

DEV_WINDOW_NAME = "annual_2024_2025"
DEV_START_MS = 1_727_740_800_000  # 2024-10-01T00:00:00Z inclusive
DEV_END_MS = 1_759_276_800_000    # 2025-10-01T00:00:00Z exclusive (STRICT OOS GUARD)

MS_PER_M5 = 300_000
MS_PER_HOUR = 3_600_000
MS_PER_DAY = 86_400_000

WIRE_SCALE = 100_000_000.0        # NativeBrokerContractCosts.cs:123 (1e8)
MILLION_SCALE = 1_000_000.0       # NativeBrokerContractCosts.cs:122 (1e6)

INITIAL_EQUITY_EUR = 300.0
DEFAULT_SLIPPAGE_BPS_PER_SIDE = 1.0
DEFAULT_N_PERM = 500              # R1-I3: 24 / (500 + 1) = 0.0479 <= 0.05
DEFAULT_N_MC = 200
MAX_MARGIN_EQUITY_RATIO = 0.35    # 105.0 EUR at 300 EUR
MAX_WCL_EQUITY_RATIO = 0.045      # 13.50 EUR at 300 EUR
MAX_PORTFOLIO_MARGIN_RATIO = 0.70 # 210.0 EUR concurrent margin cap at 300 EUR

# Strict Binary Gate (EXP-B3)
GATE_Q_BH_MAX = 0.05
GATE_NET_EUR_MIN = 15.0
GATE_PF_MIN = 1.15
GATE_POSITIVE_QUARTERS_MIN = 3
GATE_DD_B_PCT_MAX = 25.0
GATE_P_EMP_MC_MAX = 0.05

BANNED_KILLED_PROXIES = frozenset({"xs_rel_strength_24h", "xs_rel_strength_120h"})

H2_SIGNALS = (
    "F_lead_4h",
    "F_lead_12h",
    "F_lead_24h",
    "V_macro_dir",
    "V_macro_regime_F_lead_12h",
)
H2_HORIZONS = (16, 24, 48)

H4_SIGNALS = (
    "tick_imbalance_M5",
    "spread_compression_session",
    "rv_M5_H1_ratio",
)
H4_HORIZONS = (4, 12, 24)

DEV_QUARTERS: Tuple[Tuple[str, int, int], ...] = (
    ("Q1_2024Q4", 1_727_740_800_000, 1_735_689_600_000),  # 2024-10-01 .. 2025-01-01
    ("Q2_2025Q1", 1_735_689_600_000, 1_743_465_600_000),  # 2025-01-01 .. 2025-04-01
    ("Q3_2025Q2", 1_743_465_600_000, 1_751_328_000_000),  # 2025-04-01 .. 2025-07-01
    ("Q4_2025Q3", 1_751_328_000_000, 1_759_276_800_000),  # 2025-07-01 .. 2025-10-01
)


class OosBoundaryViolationError(RuntimeError):
    """Raised fail-closed whenever any timestamp or window crosses into OOS."""


def assert_dev_window_name(window: str) -> None:
    if window != DEV_WINDOW_NAME:
        raise OosBoundaryViolationError(
            f"OOS_BOUNDARY_VIOLATION: expected window='{DEV_WINDOW_NAME}', got '{window}'"
        )


def assert_dev_timestamp_ms(ts_ms: int, context: str = "") -> None:
    if ts_ms >= DEV_END_MS:
        iso = datetime.fromtimestamp(ts_ms / 1000.0, tz=timezone.utc).isoformat()
        raise OosBoundaryViolationError(
            f"OOS_BOUNDARY_VIOLATION ({context}): timestamp {ts_ms} ({iso}) >= 2025-10-01T00:00:00Z"
        )
    if ts_ms < DEV_START_MS:
        iso = datetime.fromtimestamp(ts_ms / 1000.0, tz=timezone.utc).isoformat()
        raise OosBoundaryViolationError(
            f"PRE_DEV_BOUNDARY_VIOLATION ({context}): timestamp {ts_ms} ({iso}) < 2024-10-01T00:00:00Z"
        )


def assert_no_banned_proxies(names: Iterable[str]) -> None:
    bad = sorted(set(names).intersection(BANNED_KILLED_PROXIES))
    if bad:
        raise ValueError(f"BANNED_KILLED_PROXY_DETECTED: {bad}")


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

    def mid_o(self, i: int) -> float:
        return 0.5 * (self.bid_o[i] + self.ask_o[i])

    def mid_c(self, i: int) -> float:
        return 0.5 * (self.bid_c[i] + self.ask_c[i])

    def mid_h(self, i: int) -> float:
        return 0.5 * (self.bid_h[i] + self.ask_h[i])

    def mid_l(self, i: int) -> float:
        return 0.5 * (self.bid_l[i] + self.ask_l[i])


@dataclass(frozen=True)
class NativeContractTerm:
    symbol: str
    quote_asset: str
    min_units: float
    step_units: float
    max_units: float
    lot_units: float
    price_digits: int
    pip_position: int
    commission_type: int
    precise_rate_wire: int
    min_commission_type: int
    precise_minimum_wire: int
    min_commission_asset: Optional[str]
    pnl_conversion_fee_bps: int
    swap_calc_type: int
    long_swap: float
    short_swap: float
    swap_period_hours: int
    triple_swap_weekday: int
    charge_swap_at_weekends: bool
    margin_per_unit_eur: float


@dataclass
class SimulatedTrade:
    symbol: str
    direction: int
    units: float
    entry_ms: int
    exit_ms: int
    horizon_hours: int
    entry_mid: float
    exit_mid: float
    entry_exec: float
    exit_exec: float
    exit_reason: str
    gross_eur: float
    spread_eur: float
    commission_eur: float
    slippage_eur: float
    swap_eur: float
    net_eur: float
    notional_eur: float
    margin_eur: float
    mtm_points: List[Tuple[int, float]]  # (m5_ts_ms, worst_unrealized_eur)


# ---------------------------------------------------------------------------
# Strict Read-Only Loaders
# ---------------------------------------------------------------------------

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


def load_native_terms(path: Path) -> Dict[str, NativeContractTerm]:
    """Read terms.normalized.json with exact NativeObservedContractTerms C# fields."""
    raw = json.loads(path.read_text(encoding="utf-8"))
    items = raw.get("symbols", raw) if isinstance(raw, dict) else raw
    out: Dict[str, NativeContractTerm] = {}
    for item in items:
        sym = str(item.get("symbol") or item.get("Symbol") or "").strip()
        if not sym:
            continue
        c = item.get("contract") or item.get("Contract") or item
        min_units = float(c.get("MinimumUnits") or item.get("minUnits") or 1.0)
        step_units = float(c.get("VolumeStepUnits") or min_units)
        max_units = float(c.get("MaximumUnits") or max(min_units * 1000.0, 1.0))
        lot_units = float(c.get("LotUnits") or 100_000.0)
        price_digits = int(item.get("priceDigits") or c.get("PriceDigits") or 5)
        pip_pos = int(c.get("PipPosition") if c.get("PipPosition") is not None else max(price_digits - 1, 0))
        comm_type = int(c.get("CommissionType") if c.get("CommissionType") is not None else 1)
        precise_rate = int(c.get("PreciseRateWire") or 0)
        min_comm_type = int(c.get("MinimumCommissionType") if c.get("MinimumCommissionType") is not None else 1)
        precise_min_wire = int(c.get("PreciseMinimumWire") or 0)
        min_comm_asset_raw = c.get("MinimumCommissionAsset")
        min_comm_asset = str(min_comm_asset_raw).strip() if min_comm_asset_raw else None
        pnl_conv_bps = int(c.get("PnlConversionFeeBps") or 0)
        swap_calc = int(c.get("SwapCalculationType") or 0)
        long_swap = float(c.get("LongSwap") or 0.0)
        short_swap = float(c.get("ShortSwap") or 0.0)
        swap_period_h = int(c.get("SwapPeriodHours") or 24)
        triple_wd = int(c.get("TripleSwapWeekday") if c.get("TripleSwapWeekday") is not None else 3)
        charge_wknd = bool(c.get("ChargeSwapAtWeekends") or False)
        margin_per_unit = float(item.get("marginPerUnitEur") or c.get("MarginPerUnitEur") or 0.0)
        quote_asset = str(c.get("QuoteAsset") or "USD").strip()
        out[sym] = NativeContractTerm(
            symbol=sym,
            quote_asset=quote_asset,
            min_units=min_units,
            step_units=step_units,
            max_units=max_units,
            lot_units=lot_units,
            price_digits=price_digits,
            pip_position=pip_pos,
            commission_type=comm_type,
            precise_rate_wire=precise_rate,
            min_commission_type=min_comm_type,
            precise_minimum_wire=precise_min_wire,
            min_commission_asset=min_comm_asset,
            pnl_conversion_fee_bps=pnl_conv_bps,
            swap_calc_type=swap_calc,
            long_swap=long_swap,
            short_swap=short_swap,
            swap_period_hours=max(swap_period_h, 1),
            triple_swap_weekday=triple_wd,
            charge_swap_at_weekends=charge_wknd,
            margin_per_unit_eur=margin_per_unit,
        )
    return out


# ---------------------------------------------------------------------------
# Exact 1-to-1 Parity with src/Mxm.Core/NativeBrokerContractCosts.cs
# ---------------------------------------------------------------------------

def compute_native_contract_commission_one_side_eur(
    term: NativeContractTerm,
    units: float,
    executable_price: float,
    quote_debit_to_eur: float,
    usd_to_eur: float,
    min_fee_asset_to_eur: Optional[float] = None,
) -> float:
    """Exact 1-to-1 port of NativeBrokerContractCosts.cs:151-163 & 231-246.

    - When PreciseRateWire == 0 AND PreciseMinimumWire == 0: returns 0.0 EUR exact!
    - CommissionType 1: (rate / 1_000_000) * executable_price * quote_debit_to_eur * units
    - CommissionType 2: (rate / LotUnits) * usd_to_eur * units
    - CommissionType 3: (PreciseRateWire / 100_000 / 100) * executable_price * quote_debit_to_eur * units
    - CommissionType 4: (rate / LotUnits) * quote_debit_to_eur * units
    - Minimum floor: (PreciseMinimumWire / 1e8) * fee_asset_to_eur (0.0 when PreciseMinimumWire == 0).
    """
    if not all(math.isfinite(x) for x in (units, executable_price, quote_debit_to_eur, usd_to_eur)):
        raise ValueError("NATIVE_COST_NONFINITE_OPERAND")
    if min_fee_asset_to_eur is not None and not math.isfinite(min_fee_asset_to_eur):
        raise ValueError("NATIVE_COST_NONFINITE_MIN_FEE_FX")
    if units <= 0.0 or executable_price <= 0.0 or quote_debit_to_eur <= 0.0:
        raise ValueError("NATIVE_COST_INVALID_OPERANDS")
    if term.commission_type not in (1, 2, 3, 4):
        raise ValueError(f"NATIVE_COST_UNKNOWN_COMMISSION_TYPE:{term.commission_type}")
    if term.min_commission_type not in (1, 2):
        raise ValueError(f"NATIVE_COST_UNKNOWN_MIN_COMMISSION_TYPE:{term.min_commission_type}")
    if term.precise_rate_wire < 0 or term.precise_minimum_wire < 0:
        raise ValueError("NATIVE_COST_NEGATIVE_TARIFF_WIRE")

    if term.precise_rate_wire == 0:
        per_unit = 0.0
    else:
        rate = term.precise_rate_wire / WIRE_SCALE
        if term.commission_type == 1:
            per_unit = (rate / MILLION_SCALE) * executable_price * quote_debit_to_eur
        elif term.commission_type == 2:
            if not math.isfinite(term.lot_units) or term.lot_units <= 0.0:
                raise ValueError("NATIVE_COST_LOT_UNITS_INVALID")
            if usd_to_eur <= 0.0:
                raise ValueError("NATIVE_COST_USD_COMMISSION_ROUTE_UNKNOWN")
            per_unit = (rate / term.lot_units) * usd_to_eur
        elif term.commission_type == 3:
            per_unit = (term.precise_rate_wire / 100_000.0 / 100.0) * executable_price * quote_debit_to_eur
        else:  # CommissionType == 4
            if not math.isfinite(term.lot_units) or term.lot_units <= 0.0:
                raise ValueError("NATIVE_COST_LOT_UNITS_INVALID")
            per_unit = (rate / term.lot_units) * quote_debit_to_eur

    if term.precise_minimum_wire == 0:
        floor = 0.0
    else:
        if term.min_commission_type == 2:
            fee_asset_to_eur = quote_debit_to_eur
        elif term.min_commission_asset == "EUR":
            fee_asset_to_eur = 1.0
        elif term.min_commission_asset == term.quote_asset:
            fee_asset_to_eur = quote_debit_to_eur
        elif term.min_commission_asset == "USD":
            if usd_to_eur <= 0.0:
                raise ValueError("NATIVE_COST_USD_MIN_COMMISSION_ROUTE_UNKNOWN")
            fee_asset_to_eur = usd_to_eur
        elif min_fee_asset_to_eur is not None and min_fee_asset_to_eur > 0.0:
            fee_asset_to_eur = min_fee_asset_to_eur
        else:
            raise ValueError(
                f"NATIVE_COST_MINIMUM_FX_ROUTE_UNKNOWN:{term.min_commission_asset}"
            )
        floor = (term.precise_minimum_wire / WIRE_SCALE) * fee_asset_to_eur

    return max(per_unit * units, floor)


def compute_native_round_trip_commission_eur(
    term: NativeContractTerm,
    units: float,
    direction: int,
    entry_bid: float,
    entry_ask: float,
    exit_bid: float,
    exit_ask: float,
    quote_debit_to_eur: float,
    usd_to_eur: float,
    min_fee_asset_to_eur: Optional[float] = None,
) -> float:
    """Round-trip commission matching CleanSlateReplayRunner.cs:1375-1379 (per-side floor)."""
    entry_exec = entry_ask if direction > 0 else entry_bid
    exit_exec = exit_bid if direction > 0 else exit_ask
    entry_fee = compute_native_contract_commission_one_side_eur(
        term, units, entry_exec, quote_debit_to_eur, usd_to_eur, min_fee_asset_to_eur
    )
    exit_fee = compute_native_contract_commission_one_side_eur(
        term, units, exit_exec, quote_debit_to_eur, usd_to_eur, min_fee_asset_to_eur
    )
    return entry_fee + exit_fee


# ---------------------------------------------------------------------------
# Causal FX, Volatility, Swap, and Universe Partitioning (R1-M1 & R1-M2)
# ---------------------------------------------------------------------------

def estimate_quote_to_eur(
    quote_asset: str,
    h1_bars: Dict[str, BarSeries],
    as_of_ms: int,
) -> float:
    """Strictly causal quote->EUR conversion using last CLOSED H1 bar (open_ms + 1h <= as_of_ms)."""
    qa = quote_asset.upper()
    if qa == "EUR":
        return 1.0
    closed_cutoff = as_of_ms - MS_PER_HOUR

    def _last_closed_mid(sym: str) -> Optional[float]:
        s = h1_bars.get(sym)
        if s is None or len(s) == 0:
            return None
        idx = bisect.bisect_right(s.open_ms, closed_cutoff) - 1
        if idx < 0:
            return None
        m = s.mid_c(idx)
        return m if m > 0.0 else None

    if qa == "USD":
        eu = _last_closed_mid("EURUSD")
        return (1.0 / eu) if eu else (1.0 / 1.08)
    if qa == "JPY":
        ej = _last_closed_mid("EURJPY")
        if ej:
            return 1.0 / ej
        eu = _last_closed_mid("EURUSD")
        uj = _last_closed_mid("USDJPY")
        if eu and uj:
            return 1.0 / (eu * uj)
        return 1.0 / 162.0
    if qa == "GBP":
        eg = _last_closed_mid("EURGBP")
        if eg:
            return 1.0 / eg
        eu = _last_closed_mid("EURUSD")
        gu = _last_closed_mid("GBPUSD")
        if eu and gu:
            return gu / eu
        return 1.18
    return 1.0 / 1.08


def compute_causal_sigma_1h(series: BarSeries, lookback: int = 120) -> List[float]:
    """Causal rolling std of H1 log returns up to and including bar i."""
    n = len(series)
    sigmas = [0.002] * n
    rets = [0.0] * n
    for i in range(1, n):
        p0 = series.mid_c(i - 1)
        p1 = series.mid_c(i)
        rets[i] = math.log(p1 / p0) if (p0 > 0.0 and p1 > 0.0) else 0.0
    for i in range(1, n):
        lo = max(1, i - lookback + 1)
        cnt = i - lo + 1
        if cnt < 4:
            sigmas[i] = max(abs(rets[i]), 0.001)
            continue
        w = rets[lo : i + 1]
        mean = sum(w) / cnt
        var = sum((x - mean) ** 2 for x in w) / max(cnt - 1, 1)
        sigmas[i] = max(math.sqrt(max(var, 0.0)), 1e-4)
    return sigmas


def lookup_causal_sigma_h(
    h1_series: Optional[BarSeries],
    sigma_1h: Optional[List[float]],
    ts_ms: int,
    horizon_hours: int,
) -> float:
    """Strictly causal H-hour volatility from last CLOSED H1 bar (open_ms + 1h <= ts_ms)."""
    if h1_series is None or sigma_1h is None or len(h1_series) == 0:
        return 0.002 * math.sqrt(max(horizon_hours, 1))
    idx = bisect.bisect_right(h1_series.open_ms, ts_ms - MS_PER_HOUR) - 1
    s1 = sigma_1h[idx] if idx >= 0 else 0.002
    return s1 * math.sqrt(max(horizon_hours, 1))


def compute_swap_eur_exact_fractional(
    term: NativeContractTerm,
    direction: int,
    holding_hours: float,
    entry_mid: float,
    eur_per_price_unit: float,
) -> float:
    """Signed swap credit/debit in EUR using ExactFractional scaling (units embedded in eur_per_price_unit)."""
    if term.swap_calc_type not in (0, 1):
        raise ValueError(f"NATIVE_SWAP_UNKNOWN_CALC_TYPE:{term.swap_calc_type}")
    if holding_hours <= 0.0:
        return 0.0
    raw_swap = term.long_swap if direction > 0 else term.short_swap
    if raw_swap == 0.0:
        return 0.0
    periods = holding_hours / float(max(term.swap_period_hours, 1))
    if term.swap_calc_type == 1:
        notional_eur = entry_mid * eur_per_price_unit
        return notional_eur * (raw_swap / 100.0) * (holding_hours / (365.0 * 24.0))
    pip_size = 10.0 ** (-term.pip_position)
    return raw_swap * pip_size * eur_per_price_unit * periods


def compute_swap_bps_per_day(
    term: NativeContractTerm,
    direction: int,
    entry_mid: float,
) -> float:
    """Signed swap rate in bps per 24h for causal carry alignment."""
    if term.swap_calc_type not in (0, 1):
        raise ValueError(f"NATIVE_SWAP_UNKNOWN_CALC_TYPE:{term.swap_calc_type}")
    if entry_mid <= 0.0:
        return 0.0
    raw_swap = term.long_swap if direction > 0 else term.short_swap
    if raw_swap == 0.0:
        return 0.0
    if term.swap_calc_type == 1:
        return (raw_swap / 100.0) * (1.0 / 365.0) * 1e4
    pip_size = 10.0 ** (-term.pip_position)
    periods_per_day = 24.0 / float(max(term.swap_period_hours, 1))
    return (raw_swap * pip_size * periods_per_day / entry_mid) * 1e4


def partition_universe_generic(
    h1_bars: Dict[str, BarSeries],
    terms: Dict[str, NativeContractTerm],
    sigma_1h_map: Dict[str, List[float]],
    equity_eur: float = INITIAL_EQUITY_EUR,
    warmup_hours: int = 48,
) -> Dict[str, Any]:
    """Generic causal 300 EUR partitioning (R1-M1: ZERO look-ahead, ZERO symbol hardcoding)."""
    if equity_eur <= 0.0:
        raise ValueError(f"FAIL_CLOSED_INVALID_EQUITY: {equity_eur}")
    max_margin = MAX_MARGIN_EQUITY_RATIO * equity_eur
    max_wcl = MAX_WCL_EQUITY_RATIO * equity_eur
    executable: List[str] = []
    infeasible: List[str] = []
    rejected: List[str] = []
    details: Dict[str, Any] = {}

    for sym in sorted(h1_bars.keys()):
        s = h1_bars[sym]
        term = terms.get(sym)
        if term is None or len(s) < 2:
            rejected.append(sym)
            details[sym] = {"feasible_300eur": False, "reason": "MISSING_TERMS_OR_BARS"}
            continue
        k = min(len(s), max(2, warmup_hours))
        idx_last = k - 1
        as_of_ms = s.open_ms[idx_last] + MS_PER_HOUR
        mid = s.mid_c(idx_last)
        q2eur = estimate_quote_to_eur(term.quote_asset, h1_bars, as_of_ms)
        margin_min_lot = term.margin_per_unit_eur * term.min_units
        sig_list = sigma_1h_map.get(sym)
        s1 = sig_list[idx_last] if (sig_list and idx_last < len(sig_list)) else 0.002
        sigma_24h = s1 * math.sqrt(24.0)
        notional_min_eur = mid * term.min_units * q2eur
        wcl_min_lot = notional_min_eur * (2.5 * sigma_24h)
        if margin_min_lot <= 0.0 or wcl_min_lot <= 0.0:
            rejected.append(sym)
            details[sym] = {
                "feasible_300eur": False,
                "reason": "FAIL_CLOSED_NONPOSITIVE_MARGIN_OR_WCL",
                "margin_min_lot_eur": round(margin_min_lot, 4),
                "wcl_min_lot_eur": round(wcl_min_lot, 4),
            }
            continue
        is_feas = (margin_min_lot <= max_margin) and (wcl_min_lot <= max_wcl)
        if is_feas:
            executable.append(sym)
        else:
            infeasible.append(sym)
        details[sym] = {
            "feasible_300eur": is_feas,
            "causal_bars_used": k,
            "margin_min_lot_eur": round(margin_min_lot, 4),
            "wcl_min_lot_eur": round(wcl_min_lot, 4),
            "notional_min_lot_eur": round(notional_min_eur, 4),
            "commission_type": term.commission_type,
            "precise_rate_wire": term.precise_rate_wire,
            "precise_minimum_wire": term.precise_minimum_wire,
        }

    return {
        "causality_mode": f"INITIAL_WARMUP_PREFIX_{warmup_hours}H",
        "thresholds": {
            "equity_eur": equity_eur,
            "max_margin_eur": round(max_margin, 4),
            "max_wcl_eur": round(max_wcl, 4),
        },
        "executable_300eur": executable,
        "infeasible_info_sources": infeasible,
        "rejected_fail_closed": rejected,
        "per_symbol": details,
    }


# ---------------------------------------------------------------------------
# Statistics: Fail-Closed Newey-West HAC, BH-FDR, Block Placebo (R1-m1, R1-m2)
# ---------------------------------------------------------------------------

def _normal_two_sided_p(z: float) -> float:
    return math.erfc(abs(z) / math.sqrt(2.0))


def newey_west_t_stat(series: Sequence[float], max_lag: int = 8) -> Tuple[float, float, float]:
    """Fail-closed Newey-West HAC (mean, t_stat, two_sided_p). Returns (mean, 0.0, 1.0) if LRV <= 1e-18."""
    n = len(series)
    if n < 3:
        m = (sum(series) / n) if n > 0 else 0.0
        return (m, 0.0, 1.0)
    mean = sum(series) / n
    centered = [x - mean for x in series]
    gamma0 = sum(x * x for x in centered) / n
    lrv = gamma0
    lag_cap = min(max_lag, n - 1)
    for lag in range(1, lag_cap + 1):
        w = 1.0 - lag / (lag_cap + 1.0)
        cov = sum(centered[t] * centered[t - lag] for t in range(lag, n)) / n
        lrv += 2.0 * w * cov
    if lrv <= 1e-18:
        return (mean, 0.0, 1.0)
    se = math.sqrt(lrv / n)
    if se <= 1e-18:
        return (mean, 0.0, 1.0)
    t_val = mean / se
    return (mean, t_val, _normal_two_sided_p(t_val))


def benjamini_hochberg(p_values: Sequence[float]) -> List[float]:
    """Exact Benjamini-Hochberg step-up adjusted q-values in [0, 1]."""
    m = len(p_values)
    if m == 0:
        return []
    indexed = sorted(enumerate(p_values), key=lambda x: x[1])
    q_vals = [1.0] * m
    running_min = 1.0
    for rank in range(m, 0, -1):
        orig_idx, p = indexed[rank - 1]
        p_clamped = min(max(p, 0.0), 1.0)
        val = min(running_min, (p_clamped * m) / rank)
        running_min = val
        q_vals[orig_idx] = min(val, 1.0)
    return q_vals


def run_calendar_block_placebo(
    block_obs: Dict[int, List[Tuple[int, float, float, float, float]]],
    n_perm: int = DEFAULT_N_PERM,
    seed: int = 20261221,
) -> Dict[str, Any]:
    """Calendar-48h block placebo permutation (R1-m2):
    block_obs[block_id] = list of (direction, raw_ret_bps, base_cost_bps, swap_long_bps, swap_short_bps).
    Permutes calendar blocks of signals across calendar blocks of returns, recomputing
    signed swap on the permuted direction.
    """
    block_ids = sorted(block_obs.keys())
    if not block_ids:
        return {"n_perm": n_perm, "n_blocks": 0, "p_emp_gross": 1.0, "p_emp_net": 1.0}

    obs_gross_sum = 0.0
    obs_net_sum = 0.0
    obs_count = 0
    dir_blocks: List[List[int]] = []
    ret_blocks: List[List[Tuple[float, float, float, float]]] = []
    for bid in block_ids:
        rows = block_obs[bid]
        d_list: List[int] = []
        r_list: List[Tuple[float, float, float, float]] = []
        for d, raw_ret, base_cost, sw_l, sw_s in rows:
            g = d * raw_ret
            sw = sw_l if d > 0 else sw_s
            obs_gross_sum += g
            obs_net_sum += (g - base_cost + sw)
            obs_count += 1
            d_list.append(d)
            r_list.append((raw_ret, base_cost, sw_l, sw_s))
        dir_blocks.append(d_list)
        ret_blocks.append(r_list)

    if obs_count == 0:
        return {"n_perm": n_perm, "n_blocks": len(block_ids), "p_emp_gross": 1.0, "p_emp_net": 1.0}

    obs_mean_gross = obs_gross_sum / obs_count
    obs_mean_net = obs_net_sum / obs_count

    rng = random.Random(seed)
    n_blocks = len(block_ids)
    perm_indices = list(range(n_blocks))
    ge_gross = 0
    ge_net = 0
    perm_net_means: List[float] = []
    perm_gross_means: List[float] = []

    for _ in range(n_perm):
        rng.shuffle(perm_indices)
        pg_sum = 0.0
        pn_sum = 0.0
        p_cnt = 0
        for b_i in range(n_blocks):
            d_list = dir_blocks[perm_indices[b_i]]
            r_list = ret_blocks[b_i]
            m_len = min(len(d_list), len(r_list))
            for k in range(m_len):
                d = d_list[k]
                raw_ret, base_cost, sw_l, sw_s = r_list[k]
                g = d * raw_ret
                sw = sw_l if d > 0 else sw_s
                pg_sum += g
                pn_sum += (g - base_cost + sw)
                p_cnt += 1
        if p_cnt > 0:
            mg = pg_sum / p_cnt
            mn = pn_sum / p_cnt
            perm_gross_means.append(mg)
            perm_net_means.append(mn)
            if mg >= obs_mean_gross:
                ge_gross += 1
            if mn >= obs_mean_net:
                ge_net += 1

    p_emp_gross = (ge_gross + 1.0) / (n_perm + 1.0)
    p_emp_net = (ge_net + 1.0) / (n_perm + 1.0)
    return {
        "n_perm": n_perm,
        "n_blocks": n_blocks,
        "p_emp_gross": round(p_emp_gross, 6),
        "p_emp_net": round(p_emp_net, 6),
        "placebo_mean_gross_bps": round(sum(perm_gross_means) / max(len(perm_gross_means), 1), 4),
        "placebo_mean_net_bps": round(sum(perm_net_means) / max(len(perm_net_means), 1), 4),
    }


# ---------------------------------------------------------------------------
# M5 Execution Simulator & Portfolio Metrics (DD_A <= DD_B Sweep-Line R1-M4)
# ---------------------------------------------------------------------------

def simulate_m5_trade_truecost(
    m5: BarSeries,
    start_idx: int,
    direction: int,
    units: float,
    horizon_hours: int,
    sigma_h: float,
    term: NativeContractTerm,
    quote_debit_to_eur: float,
    usd_to_eur: float,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
    catastrophe_stop_mult: float = 3.0,
) -> Optional[SimulatedTrade]:
    """Simulate a single M5 trade with real BID/ASK, gap-through catastrophe stop,
    ExactFractional swap, and exact 1-to-1 NativeBrokerContractCosts commission.
    """
    n = len(m5)
    if start_idx < 0 or start_idx >= n - 1 or direction not in (1, -1) or units <= 0.0:
        return None
    entry_ms = m5.open_ms[start_idx]
    target_exit_ms = entry_ms + horizon_hours * MS_PER_HOUR
    entry_bid = m5.bid_o[start_idx]
    entry_ask = m5.ask_o[start_idx]
    entry_mid = 0.5 * (entry_bid + entry_ask)
    if entry_mid <= 0.0:
        return None

    eur_per_px = units * quote_debit_to_eur
    notional_eur = entry_mid * eur_per_px
    margin_eur = term.margin_per_unit_eur * units
    stop_dist = entry_mid * max(catastrophe_stop_mult * sigma_h, 0.004)
    stop_price = (entry_mid - stop_dist) if direction > 0 else (entry_mid + stop_dist)

    entry_exec = entry_ask if direction > 0 else entry_bid
    exit_idx = start_idx + 1
    exit_reason = "TIME_EXIT"
    exit_exec = m5.bid_c[exit_idx] if direction > 0 else m5.ask_c[exit_idx]
    mtm_points: List[Tuple[int, float]] = []

    for i in range(start_idx, n):
        ts = m5.open_ms[i]
        worst_exec = m5.bid_l[i] if direction > 0 else m5.ask_h[i]
        mtm_unreal = direction * (worst_exec - entry_exec) * eur_per_px
        mtm_points.append((ts, mtm_unreal))

        # R1-m2: check catastrophe stop from i == start_idx onward (conservative intrabar stop on entry bar)
        if direction > 0 and m5.bid_l[i] <= stop_price:
            exit_idx = i
            exit_exec = min(m5.bid_o[i], stop_price) if m5.bid_o[i] <= stop_price else stop_price
            exit_reason = "CATASTROPHE_STOP"
            break
        if direction < 0 and m5.ask_h[i] >= stop_price:
            exit_idx = i
            exit_exec = max(m5.ask_o[i], stop_price) if m5.ask_o[i] >= stop_price else stop_price
            exit_reason = "CATASTROPHE_STOP"
            break

        if ts >= target_exit_ms or i == n - 1:
            exit_idx = i
            exit_exec = m5.bid_c[i] if direction > 0 else m5.ask_c[i]
            exit_reason = "TIME_EXIT" if ts >= target_exit_ms else "END_OF_DEV"
            break

    exit_ms = m5.open_ms[exit_idx]
    exit_bid = m5.bid_c[exit_idx]
    exit_ask = m5.ask_c[exit_idx]
    exit_mid = 0.5 * (exit_bid + exit_ask)
    holding_hours = max((exit_ms - entry_ms) / float(MS_PER_HOUR), 0.0)

    gross_eur = direction * (exit_mid - entry_mid) * eur_per_px
    exec_pnl_eur = direction * (exit_exec - entry_exec) * eur_per_px
    spread_eur = gross_eur - exec_pnl_eur
    commission_eur = compute_native_round_trip_commission_eur(
        term=term,
        units=units,
        direction=direction,
        entry_bid=entry_bid,
        entry_ask=entry_ask,
        exit_bid=exit_bid,
        exit_ask=exit_ask,
        quote_debit_to_eur=quote_debit_to_eur,
        usd_to_eur=usd_to_eur,
    )
    slippage_eur = notional_eur * (2.0 * slippage_bps_per_side / 1e4)
    swap_eur = compute_swap_eur_exact_fractional(
        term=term,
        direction=direction,
        holding_hours=holding_hours,
        entry_mid=entry_mid,
        eur_per_price_unit=eur_per_px,
    )
    net_eur = gross_eur - spread_eur - commission_eur - slippage_eur + swap_eur

    return SimulatedTrade(
        symbol=m5.symbol,
        direction=direction,
        units=units,
        entry_ms=entry_ms,
        exit_ms=exit_ms,
        horizon_hours=horizon_hours,
        entry_mid=entry_mid,
        exit_mid=exit_mid,
        entry_exec=entry_exec,
        exit_exec=exit_exec,
        exit_reason=exit_reason,
        gross_eur=gross_eur,
        spread_eur=spread_eur,
        commission_eur=commission_eur,
        slippage_eur=slippage_eur,
        swap_eur=swap_eur,
        net_eur=net_eur,
        notional_eur=notional_eur,
        margin_eur=margin_eur,
        mtm_points=mtm_points,
    )


def compute_portfolio_metrics(
    trades: Sequence[SimulatedTrade],
    initial_equity_eur: float = INITIAL_EQUITY_EUR,
) -> Dict[str, Any]:
    """Full portfolio metrics with simultaneous multi-position MTM sweep-line DD_B (R1-M4)."""
    sorted_tr = sorted(trades, key=lambda t: (t.exit_ms, t.entry_ms, t.symbol))
    gross = sum(t.gross_eur for t in sorted_tr)
    spread = sum(t.spread_eur for t in sorted_tr)
    comm = sum(t.commission_eur for t in sorted_tr)
    slip = sum(t.slippage_eur for t in sorted_tr)
    swap = sum(t.swap_eur for t in sorted_tr)
    net = sum(t.net_eur for t in sorted_tr)
    total_costs = spread + comm + slip - swap
    residual = abs((gross - total_costs) - net)

    wins = sum(t.net_eur for t in sorted_tr if t.net_eur > 0.0)
    losses = sum(-t.net_eur for t in sorted_tr if t.net_eur < 0.0)
    pf = (wins / losses) if losses > 1e-12 else (99.0 if wins > 0.0 else 0.0)
    win_rate = (sum(1 for t in sorted_tr if t.net_eur > 0.0) / len(sorted_tr)) if sorted_tr else 0.0

    eq = initial_equity_eur
    peak_a = initial_equity_eur
    max_dd_a = 0.0
    for t in sorted_tr:
        eq += t.net_eur
        if eq > peak_a:
            peak_a = eq
        if peak_a > 0.0:
            dd = (peak_a - eq) / peak_a
            if dd > max_dd_a:
                max_dd_a = dd

    mtm_deltas: Dict[int, float] = defaultdict(float)
    realized_at: Dict[int, float] = defaultdict(float)
    for t in sorted_tr:
        realized_at[t.exit_ms] += t.net_eur
        prev_u = 0.0
        for ts, u in t.mtm_points:
            if ts < t.exit_ms:
                mtm_deltas[ts] += (u - prev_u)
                prev_u = u
        if prev_u != 0.0:
            mtm_deltas[t.exit_ms] -= prev_u

    all_ts = sorted(set(mtm_deltas.keys()) | set(realized_at.keys()))
    cur_realized = initial_equity_eur
    cur_unreal = 0.0
    peak_b = initial_equity_eur
    max_dd_b = max_dd_a
    for ts in all_ts:
        if ts in realized_at:
            cur_realized += realized_at[ts]
        if ts in mtm_deltas:
            cur_unreal += mtm_deltas[ts]
        eq_mtm = cur_realized + cur_unreal
        if cur_realized > peak_b:
            peak_b = cur_realized
        if eq_mtm > peak_b:
            peak_b = eq_mtm
        if peak_b > 0.0:
            dd_b = (peak_b - eq_mtm) / peak_b
            if dd_b > max_dd_b:
                max_dd_b = dd_b
    max_dd_b = max(max_dd_b, max_dd_a)

    n_weeks = 53
    week_counts = [0] * n_weeks
    active_days = set()
    for t in sorted_tr:
        w = int((t.exit_ms - DEV_START_MS) // (7 * MS_PER_DAY))
        if 0 <= w < n_weeks:
            week_counts[w] += 1
        d = int((t.entry_ms - DEV_START_MS) // MS_PER_DAY)
        if 0 <= d < 365:
            active_days.add(d)
    hard21_weeks = sum(1 for c in week_counts if c >= 21)
    zero_weeks = sum(1 for c in week_counts if c == 0)
    sorted_wc = sorted(week_counts)
    median_wk = sorted_wc[n_weeks // 2]

    quarters: Dict[str, Any] = {}
    pos_quarters = 0
    for q_name, q_start, q_end in DEV_QUARTERS:
        q_tr = [t for t in sorted_tr if q_start <= t.exit_ms < q_end]
        q_net = sum(t.net_eur for t in q_tr)
        q_gross = sum(t.gross_eur for t in q_tr)
        if q_net > 0.0:
            pos_quarters += 1
        quarters[q_name] = {
            "cycles": len(q_tr),
            "gross_eur": round(q_gross, 4),
            "net_eur": round(q_net, 4),
        }

    return {
        "cycles": len(sorted_tr),
        "gross_eur": round(gross, 4),
        "spread_eur": round(spread, 4),
        "commission_eur": round(comm, 4),
        "slippage_eur": round(slip, 4),
        "swap_eur": round(swap, 4),
        "total_costs_eur": round(total_costs, 4),
        "net_eur": round(net, 4),
        "accounting_residual_eur": round(residual, 9),
        "final_equity_eur": round(initial_equity_eur + net, 4),
        "pf": round(pf, 4),
        "win_rate": round(win_rate, 4),
        "dd_a_pct": round(max_dd_a * 100.0, 4),
        "dd_b_pct": round(max_dd_b * 100.0, 4),
        "hard21": {
            "weeks_ge_21": hard21_weeks,
            "total_weeks": n_weeks,
            "zero_cycle_weeks": zero_weeks,
            "median_cycles_per_week": median_wk,
            "max_cycles_per_week": max(week_counts) if week_counts else 0,
        },
        "inactive_days_of_365": 365 - len(active_days),
        "positive_quarters": pos_quarters,
        "quarters": quarters,
        "vs_cash_eur": round(net, 4),
    }


def run_mc_random_entry_benchmark(
    trades: Sequence[SimulatedTrade],
    m5_bars: Dict[str, BarSeries],
    h1_bars: Dict[str, BarSeries],
    sigma_1h_map: Dict[str, List[float]],
    terms: Dict[str, NativeContractTerm],
    n_mc: int = 200,
    seed: int = 20261221,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    """200 causal Monte Carlo Random-Entry benchmarks (R1-M3)."""
    if not trades:
        return {
            "n_mc": n_mc,
            "strategy_net_eur": 0.0,
            "mc_mean_net_eur": 0.0,
            "mc_median_net_eur": 0.0,
            "p_emp": 1.0,
        }
    strategy_net = sum(t.net_eur for t in trades)
    rng = random.Random(seed)
    mc_nets: List[float] = []
    ge_count = 0
    for _ in range(n_mc):
        tot = 0.0
        for t in trades:
            m5 = m5_bars.get(t.symbol)
            term = terms.get(t.symbol)
            if m5 is None or term is None or len(m5) < 20:
                continue
            max_start = max(1, len(m5) - max(t.horizon_hours * 12, 12) - 1)
            r_idx = rng.randint(0, max_start)
            r_dir = 1 if rng.random() < 0.5 else -1
            r_ms = m5.open_ms[r_idx]
            q2eur = estimate_quote_to_eur(term.quote_asset, h1_bars, r_ms)
            usd2eur = estimate_quote_to_eur("USD", h1_bars, r_ms)
            sig_h = lookup_causal_sigma_h(h1_bars.get(t.symbol), sigma_1h_map.get(t.symbol), r_ms, t.horizon_hours)
            tr = simulate_m5_trade_truecost(
                m5=m5,
                start_idx=r_idx,
                direction=r_dir,
                units=t.units,
                horizon_hours=t.horizon_hours,
                sigma_h=sig_h,
                term=term,
                quote_debit_to_eur=q2eur,
                usd_to_eur=usd2eur,
                slippage_bps_per_side=slippage_bps_per_side,
            )
            if tr is not None:
                tot += tr.net_eur
        mc_nets.append(tot)
        if tot >= strategy_net:
            ge_count += 1

    mc_nets.sort()
    p_emp = (ge_count + 1.0) / (n_mc + 1.0)
    return {
        "n_mc": n_mc,
        "strategy_net_eur": round(strategy_net, 4),
        "mc_mean_net_eur": round(sum(mc_nets) / max(len(mc_nets), 1), 4),
        "mc_median_net_eur": round(mc_nets[len(mc_nets) // 2], 4),
        "mc_p95_net_eur": round(mc_nets[min(len(mc_nets) - 1, int(0.95 * len(mc_nets)))], 4),
        "p_emp": round(p_emp, 6),
    }


def evaluate_binary_gate(
    q_bh: float,
    portfolio: Dict[str, Any],
    mc_bench: Dict[str, Any],
    q_bh_global_24: Optional[float] = None,
) -> Dict[str, Any]:
    """Strict binary gate PROMOTE / KILL (EXP-B3, enforcing global m=24 BH-FDR per R1-M2)."""
    eff_q_global = q_bh_global_24 if q_bh_global_24 is not None else q_bh
    checks = {
        "q_bh_le_0_05": q_bh <= GATE_Q_BH_MAX,
        "q_bh_global_24_le_0_05": eff_q_global <= GATE_Q_BH_MAX,
        "net_gt_15_eur": portfolio["net_eur"] > GATE_NET_EUR_MIN,
        "pf_ge_1_15": portfolio["pf"] >= GATE_PF_MIN,
        "positive_quarters_ge_3": portfolio["positive_quarters"] >= GATE_POSITIVE_QUARTERS_MIN,
        "dd_b_lt_25_pct": portfolio["dd_b_pct"] < GATE_DD_B_PCT_MAX,
        "p_emp_mc_le_0_05": mc_bench["p_emp"] <= GATE_P_EMP_MC_MAX,
    }
    passed = all(checks.values())
    return {
        "verdict": "PROMOTE" if passed else "KILL",
        "all_passed": passed,
        "q_bh_used": round(q_bh, 6),
        "q_bh_global_24_used": round(eff_q_global, 6),
        "checks": checks,
    }


# ---------------------------------------------------------------------------
# Module #1: H2-Corrected (15 Hypotheses, True NativeBrokerContractCosts)
# ---------------------------------------------------------------------------

def _build_h1_time_grid(h1_bars: Dict[str, BarSeries], symbols: Sequence[str]) -> List[int]:
    ts_set = set()
    for sym in symbols:
        s = h1_bars.get(sym)
        if s is not None:
            ts_set.update(s.open_ms)
    return sorted(ts_set)


def run_h2_corrected(
    h1_bars: Dict[str, BarSeries],
    m5_bars: Dict[str, BarSeries],
    terms: Dict[str, NativeContractTerm],
    sigma_1h_map: Dict[str, List[float]],
    partition: Dict[str, Any],
    n_perm: int = DEFAULT_N_PERM,
    n_mc: int = DEFAULT_N_MC,
    seed: int = 20261221,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    """H2-Corrected: all 15 F_lead/V_macro hypotheses with exact NativeBrokerContractCosts."""
    assert_no_banned_proxies(H2_SIGNALS)
    exec_syms: List[str] = partition["executable_300eur"]
    info_syms: List[str] = partition["infeasible_info_sources"]

    grid = _build_h1_time_grid(h1_bars, list(exec_syms) + list(info_syms))
    if not exec_syms or not info_syms or len(grid) < 60:
        return {
            "family_size_m": 0,
            "hypotheses": [],
            "promoted_count": 0,
            "verdict": "KILL",
            "note": "Insufficient executable or info-source symbols.",
        }

    info_vol_ratio: Dict[str, List[float]] = {}
    for sym in info_syms:
        s = h1_bars[sym]
        n = len(s)
        ratios = [1.0] * n
        rets = [0.0] * n
        for i in range(1, n):
            p0, p1 = s.mid_c(i - 1), s.mid_c(i)
            rets[i] = math.log(p1 / p0) if (p0 > 0.0 and p1 > 0.0) else 0.0
        for i in range(24, n):
            w24 = rets[max(1, i - 23) : i + 1]
            m24 = sum(w24) / len(w24)
            sd24 = math.sqrt(sum((r - m24) ** 2 for r in w24) / max(len(w24) - 1, 1))
            w240 = rets[max(1, i - 239) : i + 1]
            m240 = sum(w240) / len(w240)
            sd240 = math.sqrt(sum((r - m240) ** 2 for r in w240) / max(len(w240) - 1, 1))
            ratios[i] = (sd24 / sd240) if sd240 > 1e-12 else 1.0
        info_vol_ratio[sym] = ratios

    idx_by_sym = {sym: {ts: i for i, ts in enumerate(h1_bars[sym].open_ms)} for sym in h1_bars}

    def _leader_ret(sym: str, ts: int, lb: int) -> Optional[float]:
        s = h1_bars[sym]
        i = bisect.bisect_right(s.open_ms, ts) - 1
        if i < lb:
            return None
        p0, p1 = s.mid_c(i - lb), s.mid_c(i)
        if p0 <= 0.0 or p1 <= 0.0:
            return None
        return math.log(p1 / p0)

    signal_series: Dict[str, Dict[int, int]] = {name: {} for name in H2_SIGNALS}
    for ts in grid:
        vr_vals: List[float] = []
        for sym in info_syms:
            s = h1_bars[sym]
            i = bisect.bisect_right(s.open_ms, ts) - 1
            if i >= 24:
                vr_vals.append(info_vol_ratio[sym][i])
        v_macro = (sum(vr_vals) / len(vr_vals)) if vr_vals else 1.0

        f_means: Dict[int, float] = {}
        for lb in (4, 12, 24):
            vals = [r for sym in info_syms if (r := _leader_ret(sym, ts, lb)) is not None]
            if vals:
                f_means[lb] = sum(vals) / len(vals)

        for lb, name in ((4, "F_lead_4h"), (12, "F_lead_12h"), (24, "F_lead_24h")):
            if lb in f_means and abs(f_means[lb]) > 1e-9:
                signal_series[name][ts] = 1 if f_means[lb] > 0.0 else -1
        if abs(v_macro - 1.0) > 1e-9:
            signal_series["V_macro_dir"][ts] = -1 if v_macro > 1.0 else 1
        if v_macro > 1.10 and 12 in f_means and abs(f_means[12]) > 1e-9:
            signal_series["V_macro_regime_F_lead_12h"][ts] = 1 if f_means[12] > 0.0 else -1

    hyp_results: List[Dict[str, Any]] = []
    per_sym_by_hyp: Dict[str, Dict[str, Any]] = {}
    candidate_signals_by_hyp: Dict[str, List[Tuple[int, str, int, int, float, float]]] = {}

    for sig_name in H2_SIGNALS:
        sig_map = signal_series[sig_name]
        for h_hours in H2_HORIZONS:
            hyp_key = f"{sig_name}@{h_hours}h"
            net_bps_list: List[float] = []
            gross_bps_list: List[float] = []
            cost_bps_list: List[float] = []
            block_obs: Dict[int, List[Tuple[int, float, float, float, float]]] = defaultdict(list)
            q_nets: Dict[str, List[float]] = {q[0]: [] for q in DEV_QUARTERS}
            sym_accum: Dict[str, Dict[str, float]] = defaultdict(lambda: defaultdict(float))
            port_candidates: List[Tuple[int, str, int, int, float, float]] = []

            for sym in exec_syms:
                s = h1_bars[sym]
                term = terms[sym]
                s_idx_map = idx_by_sym[sym]
                for ts, d in sig_map.items():
                    i0 = s_idx_map.get(ts)
                    if i0 is None:
                        continue
                    i1 = i0 + h_hours
                    if i1 >= len(s):
                        continue
                    as_of_ms = ts + MS_PER_HOUR
                    if as_of_ms >= DEV_END_MS:
                        continue
                    m0 = s.mid_c(i0)
                    m1 = s.mid_c(i1)
                    if m0 <= 0.0 or m1 <= 0.0:
                        continue
                    b0, a0 = s.bid_c[i0], s.ask_c[i0]
                    b1, a1 = s.bid_c[i1], s.ask_c[i1]
                    q2eur = estimate_quote_to_eur(term.quote_asset, h1_bars, as_of_ms)
                    usd2eur = estimate_quote_to_eur("USD", h1_bars, as_of_ms)
                    units = term.min_units
                    eur_per_px = units * q2eur
                    notional_eur = max(1e-9, m0 * eur_per_px)

                    raw_ret_bps = ((m1 - m0) / m0) * 1e4
                    gross_bps = d * raw_ret_bps
                    spread_bps = ((a0 - b0) / m0) * 1e4
                    # Ex-post realized RT commission (uses exit b1/a1 strictly for ex-post PnL)
                    comm_eur = compute_native_round_trip_commission_eur(
                        term=term, units=units, direction=d,
                        entry_bid=b0, entry_ask=a0, exit_bid=b1, exit_ask=a1,
                        quote_debit_to_eur=q2eur, usd_to_eur=usd2eur,
                    )
                    # R1-M1: strictly causal RT commission estimate at entry (uses ONLY b0/a0, ZERO b1/a1)
                    causal_comm_eur = compute_native_round_trip_commission_eur(
                        term=term, units=units, direction=d,
                        entry_bid=b0, entry_ask=a0, exit_bid=b0, exit_ask=a0,
                        quote_debit_to_eur=q2eur, usd_to_eur=usd2eur,
                    )
                    comm_bps = (comm_eur / notional_eur) * 1e4
                    causal_comm_bps = (causal_comm_eur / notional_eur) * 1e4
                    slip_bps = 2.0 * slippage_bps_per_side
                    sw_l_eur = compute_swap_eur_exact_fractional(term, 1, float(h_hours), m0, eur_per_px)
                    sw_s_eur = compute_swap_eur_exact_fractional(term, -1, float(h_hours), m0, eur_per_px)
                    sw_l_bps = (sw_l_eur / notional_eur) * 1e4
                    sw_s_bps = (sw_s_eur / notional_eur) * 1e4
                    sw_bps = sw_l_bps if d > 0 else sw_s_bps
                    base_cost_bps = spread_bps + comm_bps + slip_bps
                    causal_base_cost_bps = spread_bps + causal_comm_bps + slip_bps
                    total_cost_bps = base_cost_bps - sw_bps
                    net_bps = gross_bps - total_cost_bps

                    gross_bps_list.append(gross_bps)
                    cost_bps_list.append(total_cost_bps)
                    net_bps_list.append(net_bps)

                    bid = int((ts - DEV_START_MS) // (48 * MS_PER_HOUR))
                    block_obs[bid].append((d, raw_ret_bps, base_cost_bps, sw_l_bps, sw_s_bps))

                    for q_name, q_s, q_e in DEV_QUARTERS:
                        if q_s <= ts < q_e:
                            q_nets[q_name].append(net_bps)
                            break

                    acc = sym_accum[sym]
                    acc["n"] += 1.0
                    acc["gross"] += gross_bps
                    acc["spread"] += spread_bps
                    acc["comm"] += comm_bps
                    acc["slip"] += slip_bps
                    acc["swap"] += sw_bps
                    acc["cost"] += total_cost_bps
                    acc["net"] += net_bps

                    sig_h = lookup_causal_sigma_h(s, sigma_1h_map.get(sym), as_of_ms, h_hours)
                    port_candidates.append((as_of_ms, sym, d, h_hours, sig_h * 1e4, max(causal_base_cost_bps, 1.0)))

            n_obs = len(net_bps_list)
            mean_net, t_nw, p_nw = newey_west_t_stat(net_bps_list, max_lag=min(h_hours, 24))
            mean_gross = (sum(gross_bps_list) / n_obs) if n_obs else 0.0
            mean_cost = (sum(cost_bps_list) / n_obs) if n_obs else 0.0
            placebo = run_calendar_block_placebo(block_obs, n_perm=n_perm, seed=seed + len(hyp_results))
            q_summary = {}
            pos_q = 0
            for q_name, _, _ in DEV_QUARTERS:
                arr = q_nets[q_name]
                qm = (sum(arr) / len(arr)) if arr else 0.0
                if len(arr) > 0 and qm > 0.0:
                    pos_q += 1
                q_summary[q_name] = {"n": len(arr), "mean_net_bps": round(qm, 4)}

            p_for_fdr = placebo["p_emp_net"] if mean_net > 0.0 else 1.0
            hyp_results.append({
                "hypothesis": hyp_key,
                "feature": sig_name,
                "horizon_hours": h_hours,
                "n_obs": n_obs,
                "mean_gross_bps": round(mean_gross, 4),
                "mean_cost_bps": round(mean_cost, 4),
                "mean_net_bps": round(mean_net, 4),
                "t_nw": round(t_nw, 4),
                "p_nw": round(p_nw, 6),
                "placebo": placebo,
                "p_for_fdr": p_for_fdr,
                "positive_quarters": pos_q,
                "quarters": q_summary,
            })

            sym_table = {}
            for sym, acc in sorted(sym_accum.items()):
                cnt = max(acc["n"], 1.0)
                sym_table[sym] = {
                    "n_obs": int(acc["n"]),
                    "mean_gross_bps": round(acc["gross"] / cnt, 4),
                    "mean_spread_bps": round(acc["spread"] / cnt, 4),
                    "mean_comm_bps": round(acc["comm"] / cnt, 4),
                    "mean_slip_bps": round(acc["slip"] / cnt, 4),
                    "mean_swap_bps": round(acc["swap"] / cnt, 4),
                    "mean_cost_bps": round(acc["cost"] / cnt, 4),
                    "mean_net_bps": round(acc["net"] / cnt, 4),
                }
            per_sym_by_hyp[hyp_key] = sym_table
            candidate_signals_by_hyp[hyp_key] = port_candidates

    q_vals = benjamini_hochberg([h["p_for_fdr"] for h in hyp_results])
    for h, q in zip(hyp_results, q_vals):
        h["q_bh"] = round(q, 6)
        h["fdr_pass"] = (q <= GATE_Q_BH_MAX) and (h["mean_net_bps"] > 0.0)
        del h["p_for_fdr"]

    best_hyp = max(hyp_results, key=lambda h: (h["mean_net_bps"], -h["q_bh"]))
    best_key = best_hyp["hypothesis"]
    best_trades = simulate_portfolio_from_candidates(
        candidates=candidate_signals_by_hyp[best_key],
        m5_bars=m5_bars,
        h1_bars=h1_bars,
        sigma_1h_map=sigma_1h_map,
        terms=terms,
        slippage_bps_per_side=slippage_bps_per_side,
        swap_carry_filter=False,
        rank_by_efficiency=False,
    )
    best_port = compute_portfolio_metrics(best_trades, INITIAL_EQUITY_EUR)
    best_mc = run_mc_random_entry_benchmark(
        best_trades, m5_bars, h1_bars, sigma_1h_map, terms,
        n_mc=n_mc, seed=seed + 101, slippage_bps_per_side=slippage_bps_per_side,
    )
    best_gate = evaluate_binary_gate(best_hyp["q_bh"], best_port, best_mc)

    return {
        "family_size_m": len(hyp_results),
        "banned_killed_proxies_checked": sorted(BANNED_KILLED_PROXIES),
        "hypotheses": hyp_results,
        "fdr_survivors": sum(1 for h in hyp_results if h["fdr_pass"]),
        "best_hypothesis": best_key,
        "best_per_symbol_table": per_sym_by_hyp[best_key],
        "best_portfolio_300eur": best_port,
        "best_mc_random_entry": best_mc,
        "binary_gate": best_gate,
        "verdict": best_gate["verdict"],
        "_best_candidates": candidate_signals_by_hyp[best_key],
    }


# ---------------------------------------------------------------------------
# Module #2: H4-Microstructure (9 Hypotheses on M5 BID/ASK, Zero Look-Ahead)
# ---------------------------------------------------------------------------

def compute_causal_m5_features(
    m5: BarSeries,
    h1_series: Optional[BarSeries],
    sigma_1h: Optional[List[float]],
) -> Dict[str, List[float]]:
    """O(N) strictly causal M5 microstructure features at each bar i (uses only <= i):
    - tick_imbalance_M5: m5_ohlc_causal_proxy — 12-bar (1h) range-weighted M5 OHLC bar-sign imbalance in [-1, 1] (NOT raw tick-by-tick order-flow)
    - spread_compression_session: current M5 rel-spread / rolling 288-bar (24h) mean rel-spread
    - rv_M5_H1_ratio: 12-bar (1h) realized M5 vol / causal closed-H1 rolling sigma_1h
    - ret_1h_sign: sign of causal 12-bar (1h) M5 return
    """
    n = len(m5)
    tick_imb = [0.0] * n
    spread_comp = [1.0] * n
    rv_ratio = [1.0] * n
    ret_1h_sign = [0] * n

    num_imb = [0.0] * (n + 1)
    den_imb = [0.0] * (n + 1)
    rel_spr_ps = [0.0] * (n + 1)
    r2_ps = [0.0] * (n + 1)
    mids = [0.0] * n

    for i in range(n):
        mc = m5.mid_c(i)
        mo = m5.mid_o(i)
        mh = m5.mid_h(i)
        ml = m5.mid_l(i)
        mids[i] = mc
        rng = max(mh - ml, 1e-12)
        sgn = 1.0 if mc > mo else (-1.0 if mc < mo else 0.0)
        num_imb[i + 1] = num_imb[i] + sgn * rng
        den_imb[i + 1] = den_imb[i] + rng
        rel_spr = ((m5.ask_c[i] - m5.bid_c[i]) / mc) if mc > 0.0 else 0.0
        rel_spr_ps[i + 1] = rel_spr_ps[i] + rel_spr
        if i > 0 and mids[i - 1] > 0.0 and mc > 0.0:
            lr = math.log(mc / mids[i - 1])
        else:
            lr = 0.0
        r2_ps[i + 1] = r2_ps[i] + lr * lr

        if i >= 12:
            w_num = num_imb[i + 1] - num_imb[i + 1 - 12]
            w_den = den_imb[i + 1] - den_imb[i + 1 - 12]
            tick_imb[i] = (w_num / w_den) if w_den > 1e-12 else 0.0
            diff = mc - mids[i - 12]
            ret_1h_sign[i] = 1 if diff > 0.0 else (-1 if diff < 0.0 else 0)

            w_r2 = max(0.0, r2_ps[i + 1] - r2_ps[i + 1 - 12])
            rv_1h = math.sqrt(w_r2)
            s1_h1 = lookup_causal_sigma_h(h1_series, sigma_1h, m5.open_ms[i] + MS_PER_M5, 1)
            rv_ratio[i] = (rv_1h / s1_h1) if s1_h1 > 1e-9 else 1.0

        if i >= 24:
            lb = min(i + 1, 288)
            mean_spr = (rel_spr_ps[i + 1] - rel_spr_ps[i + 1 - lb]) / lb
            spread_comp[i] = (rel_spr / mean_spr) if mean_spr > 1e-12 else 1.0

    return {
        "tick_imbalance_M5": tick_imb,
        "spread_compression_session": spread_comp,
        "rv_M5_H1_ratio": rv_ratio,
        "ret_1h_sign": ret_1h_sign,
    }


def run_h4_microstructure(
    h1_bars: Dict[str, BarSeries],
    m5_bars: Dict[str, BarSeries],
    terms: Dict[str, NativeContractTerm],
    sigma_1h_map: Dict[str, List[float]],
    partition: Dict[str, Any],
    n_perm: int = DEFAULT_N_PERM,
    n_mc: int = DEFAULT_N_MC,
    seed: int = 20261221,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    """H4-Microstructure: 3 causal M5 features x 3 horizons {4h, 12h, 24h} = 9 hypotheses."""
    assert_no_banned_proxies(H4_SIGNALS)
    exec_syms: List[str] = partition["executable_300eur"]
    if not exec_syms:
        return {"family_size_m": 0, "hypotheses": [], "verdict": "KILL"}

    m5_feats: Dict[str, Dict[str, List[Any]]] = {}
    for sym in exec_syms:
        m5 = m5_bars.get(sym)
        if m5 is None or len(m5) < 40:
            continue
        m5_feats[sym] = compute_causal_m5_features(m5, h1_bars.get(sym), sigma_1h_map.get(sym))

    hyp_results: List[Dict[str, Any]] = []
    candidate_signals_by_hyp: Dict[str, List[Tuple[int, str, int, int, float, float]]] = {}

    for sig_name in H4_SIGNALS:
        for h_hours in H4_HORIZONS:
            hyp_key = f"{sig_name}@{h_hours}h"
            step_m5 = h_hours * 12
            net_bps_list: List[float] = []
            gross_bps_list: List[float] = []
            cost_bps_list: List[float] = []
            block_obs: Dict[int, List[Tuple[int, float, float, float, float]]] = defaultdict(list)
            q_nets: Dict[str, List[float]] = {q[0]: [] for q in DEV_QUARTERS}
            port_candidates: List[Tuple[int, str, int, int, float, float]] = []

            for sym in exec_syms:
                m5 = m5_bars.get(sym)
                feats = m5_feats.get(sym)
                term = terms.get(sym)
                if m5 is None or feats is None or term is None:
                    continue
                n = len(m5)
                ti = feats["tick_imbalance_M5"]
                sc = feats["spread_compression_session"]
                rv = feats["rv_M5_H1_ratio"]
                rs = feats["ret_1h_sign"]

                for i in range(24, n - step_m5 - 1, 12):
                    if sig_name == "tick_imbalance_M5":
                        v = ti[i]
                        d = 1 if v > 0.20 else (-1 if v < -0.20 else 0)
                    elif sig_name == "spread_compression_session":
                        d = rs[i] if (sc[i] < 0.85 and rs[i] != 0) else 0
                    else:
                        d = rs[i] if (rv[i] > 1.25 and rs[i] != 0) else 0
                    if d == 0:
                        continue

                    entry_idx = i + 1
                    exit_idx = entry_idx + step_m5
                    if exit_idx >= n:
                        continue
                    entry_ms = m5.open_ms[entry_idx]
                    if entry_ms >= DEV_END_MS:
                        continue
                    m0 = m5.mid_o(entry_idx)
                    m1 = m5.mid_c(exit_idx)
                    if m0 <= 0.0 or m1 <= 0.0:
                        continue
                    b0, a0 = m5.bid_o[entry_idx], m5.ask_o[entry_idx]
                    b1, a1 = m5.bid_c[exit_idx], m5.ask_c[exit_idx]
                    q2eur = estimate_quote_to_eur(term.quote_asset, h1_bars, entry_ms)
                    usd2eur = estimate_quote_to_eur("USD", h1_bars, entry_ms)
                    units = term.min_units
                    eur_per_px = units * q2eur
                    notional_eur = max(1e-9, m0 * eur_per_px)

                    raw_ret_bps = ((m1 - m0) / m0) * 1e4
                    gross_bps = d * raw_ret_bps
                    spread_bps = ((a0 - b0) / m0) * 1e4
                    # Ex-post realized RT commission (uses exit b1/a1 strictly for ex-post PnL)
                    comm_eur = compute_native_round_trip_commission_eur(
                        term=term, units=units, direction=d,
                        entry_bid=b0, entry_ask=a0, exit_bid=b1, exit_ask=a1,
                        quote_debit_to_eur=q2eur, usd_to_eur=usd2eur,
                    )
                    # R1-M1: strictly causal RT commission estimate at entry (uses ONLY b0/a0, ZERO b1/a1)
                    causal_comm_eur = compute_native_round_trip_commission_eur(
                        term=term, units=units, direction=d,
                        entry_bid=b0, entry_ask=a0, exit_bid=b0, exit_ask=a0,
                        quote_debit_to_eur=q2eur, usd_to_eur=usd2eur,
                    )
                    comm_bps = (comm_eur / notional_eur) * 1e4
                    causal_comm_bps = (causal_comm_eur / notional_eur) * 1e4
                    slip_bps = 2.0 * slippage_bps_per_side
                    sw_l_eur = compute_swap_eur_exact_fractional(term, 1, float(h_hours), m0, eur_per_px)
                    sw_s_eur = compute_swap_eur_exact_fractional(term, -1, float(h_hours), m0, eur_per_px)
                    sw_l_bps = (sw_l_eur / notional_eur) * 1e4
                    sw_s_bps = (sw_s_eur / notional_eur) * 1e4
                    sw_bps = sw_l_bps if d > 0 else sw_s_bps
                    base_cost_bps = spread_bps + comm_bps + slip_bps
                    causal_base_cost_bps = spread_bps + causal_comm_bps + slip_bps
                    total_cost_bps = base_cost_bps - sw_bps
                    net_bps = gross_bps - total_cost_bps

                    gross_bps_list.append(gross_bps)
                    cost_bps_list.append(total_cost_bps)
                    net_bps_list.append(net_bps)

                    bid = int((entry_ms - DEV_START_MS) // (48 * MS_PER_HOUR))
                    block_obs[bid].append((d, raw_ret_bps, base_cost_bps, sw_l_bps, sw_s_bps))

                    for q_name, q_s, q_e in DEV_QUARTERS:
                        if q_s <= entry_ms < q_e:
                            q_nets[q_name].append(net_bps)
                            break

                    sig_h = lookup_causal_sigma_h(h1_bars.get(sym), sigma_1h_map.get(sym), entry_ms, h_hours)
                    port_candidates.append((entry_ms, sym, d, h_hours, sig_h * 1e4, max(causal_base_cost_bps, 1.0)))

            n_obs = len(net_bps_list)
            mean_net, t_nw, p_nw = newey_west_t_stat(net_bps_list, max_lag=min(h_hours, 24))
            mean_gross = (sum(gross_bps_list) / n_obs) if n_obs else 0.0
            mean_cost = (sum(cost_bps_list) / n_obs) if n_obs else 0.0
            placebo = run_calendar_block_placebo(block_obs, n_perm=n_perm, seed=seed + 500 + len(hyp_results))
            q_summary = {}
            pos_q = 0
            for q_name, _, _ in DEV_QUARTERS:
                arr = q_nets[q_name]
                qm = (sum(arr) / len(arr)) if arr else 0.0
                if len(arr) > 0 and qm > 0.0:
                    pos_q += 1
                q_summary[q_name] = {"n": len(arr), "mean_net_bps": round(qm, 4)}

            p_for_fdr = placebo["p_emp_net"] if mean_net > 0.0 else 1.0
            hyp_results.append({
                "hypothesis": hyp_key,
                "feature": sig_name,
                "horizon_hours": h_hours,
                "n_obs": n_obs,
                "mean_gross_bps": round(mean_gross, 4),
                "mean_cost_bps": round(mean_cost, 4),
                "mean_net_bps": round(mean_net, 4),
                "t_nw": round(t_nw, 4),
                "p_nw": round(p_nw, 6),
                "placebo": placebo,
                "p_for_fdr": p_for_fdr,
                "positive_quarters": pos_q,
                "quarters": q_summary,
            })
            candidate_signals_by_hyp[hyp_key] = port_candidates

    q_vals = benjamini_hochberg([h["p_for_fdr"] for h in hyp_results])
    for h, q in zip(hyp_results, q_vals):
        h["q_bh"] = round(q, 6)
        h["fdr_pass"] = (q <= GATE_Q_BH_MAX) and (h["mean_net_bps"] > 0.0)
        del h["p_for_fdr"]

    best_hyp = max(hyp_results, key=lambda h: (h["mean_net_bps"], -h["q_bh"]))
    best_key = best_hyp["hypothesis"]
    best_trades = simulate_portfolio_from_candidates(
        candidates=candidate_signals_by_hyp[best_key],
        m5_bars=m5_bars,
        h1_bars=h1_bars,
        sigma_1h_map=sigma_1h_map,
        terms=terms,
        slippage_bps_per_side=slippage_bps_per_side,
        swap_carry_filter=False,
        rank_by_efficiency=False,
    )
    best_port = compute_portfolio_metrics(best_trades, INITIAL_EQUITY_EUR)
    best_mc = run_mc_random_entry_benchmark(
        best_trades, m5_bars, h1_bars, sigma_1h_map, terms,
        n_mc=n_mc, seed=seed + 601, slippage_bps_per_side=slippage_bps_per_side,
    )
    best_gate = evaluate_binary_gate(best_hyp["q_bh"], best_port, best_mc)

    return {
        "family_size_m": len(hyp_results),
        "banned_killed_proxies_checked": sorted(BANNED_KILLED_PROXIES),
        "hypotheses": hyp_results,
        "fdr_survivors": sum(1 for h in hyp_results if h["fdr_pass"]),
        "best_hypothesis": best_key,
        "best_portfolio_300eur": best_port,
        "best_mc_random_entry": best_mc,
        "binary_gate": best_gate,
        "verdict": best_gate["verdict"],
        "_best_candidates": candidate_signals_by_hyp[best_key],
    }


# ---------------------------------------------------------------------------
# Portfolio Allocator + Module #3: Swap Carry Alignment & Efficiency Ranking
# ---------------------------------------------------------------------------

def simulate_portfolio_from_candidates(
    candidates: Sequence[Tuple[int, str, int, int, float, float]],
    m5_bars: Dict[str, BarSeries],
    h1_bars: Dict[str, BarSeries],
    sigma_1h_map: Dict[str, List[float]],
    terms: Dict[str, NativeContractTerm],
    initial_equity_eur: float = INITIAL_EQUITY_EUR,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
    swap_carry_filter: bool = False,
    rank_by_efficiency: bool = False,
) -> List[SimulatedTrade]:
    """Causal 300 EUR pooled portfolio simulator over candidate entries."""
    by_ts: Dict[int, List[Tuple[int, str, int, int, float, float]]] = defaultdict(list)
    for c in candidates:
        by_ts[c[0]].append(c)

    open_positions: List[SimulatedTrade] = []
    closed_trades: List[SimulatedTrade] = []
    realized_equity = initial_equity_eur

    for ts in sorted(by_ts.keys()):
        still_open: List[SimulatedTrade] = []
        for pos in open_positions:
            if pos.exit_ms <= ts:
                realized_equity += pos.net_eur
                closed_trades.append(pos)
            else:
                still_open.append(pos)
        open_positions = still_open
        if realized_equity <= 50.0:
            break

        open_syms = {p.symbol for p in open_positions}
        used_margin = sum(p.margin_eur for p in open_positions)
        batch = list(by_ts[ts])
        if rank_by_efficiency:
            batch.sort(key=lambda x: (-(x[4] / max(x[5], 1.0)), x[1]))
        else:
            batch.sort(key=lambda x: x[1])

        for entry_ms, sym, direction, h_hours, exp_gross_bps, true_cost_bps in batch:
            if sym in open_syms:
                continue
            m5 = m5_bars.get(sym)
            term = terms.get(sym)
            if m5 is None or term is None or len(m5) < 2:
                continue
            idx = bisect.bisect_left(m5.open_ms, entry_ms)
            if idx >= len(m5) - 1:
                continue
            actual_entry_ms = m5.open_ms[idx]
            if actual_entry_ms >= DEV_END_MS:
                continue
            entry_mid = m5.mid_o(idx)
            if entry_mid <= 0.0:
                continue

            if swap_carry_filter:
                sw_day_bps = compute_swap_bps_per_day(term, direction, entry_mid)
                if sw_day_bps < 0.0:
                    continue

            units = term.min_units
            req_margin = term.margin_per_unit_eur * units
            if req_margin <= 0.0:
                continue
            if req_margin > MAX_MARGIN_EQUITY_RATIO * realized_equity:
                continue
            if used_margin + req_margin > MAX_PORTFOLIO_MARGIN_RATIO * realized_equity:
                continue

            q2eur = estimate_quote_to_eur(term.quote_asset, h1_bars, actual_entry_ms)
            usd2eur = estimate_quote_to_eur("USD", h1_bars, actual_entry_ms)
            sig_h = lookup_causal_sigma_h(h1_bars.get(sym), sigma_1h_map.get(sym), actual_entry_ms, h_hours)
            tr = simulate_m5_trade_truecost(
                m5=m5,
                start_idx=idx,
                direction=direction,
                units=units,
                horizon_hours=h_hours,
                sigma_h=sig_h,
                term=term,
                quote_debit_to_eur=q2eur,
                usd_to_eur=usd2eur,
                slippage_bps_per_side=slippage_bps_per_side,
            )
            if tr is not None:
                open_positions.append(tr)
                open_syms.add(sym)
                used_margin += tr.margin_eur

    for pos in open_positions:
        closed_trades.append(pos)
    closed_trades.sort(key=lambda t: (t.exit_ms, t.entry_ms, t.symbol))
    return closed_trades


def run_ablation3_carry_and_ranking(
    candidates: Sequence[Tuple[int, str, int, int, float, float]],
    best_q_bh: float,
    best_q_bh_global_24: float,
    source_hypothesis: str,
    m5_bars: Dict[str, BarSeries],
    h1_bars: Dict[str, BarSeries],
    sigma_1h_map: Dict[str, List[float]],
    terms: Dict[str, NativeContractTerm],
    n_mc: int = DEFAULT_N_MC,
    seed: int = 20261221,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    """Ablation #3: Swap Carry Positive Alignment + ExpectedGrossBps / TrueCostBps Ranking."""
    configs = (
        ("Unranked_Base", False, False),
        ("SwapCarry_Aligned", True, False),
        ("CostEfficiency_Ranked", False, True),
        ("SwapCarry_Plus_Ranked", True, True),
    )
    variants: Dict[str, Any] = {}
    for idx, (v_name, sw_f, rk_e) in enumerate(configs):
        trs = simulate_portfolio_from_candidates(
            candidates=candidates,
            m5_bars=m5_bars,
            h1_bars=h1_bars,
            sigma_1h_map=sigma_1h_map,
            terms=terms,
            slippage_bps_per_side=slippage_bps_per_side,
            swap_carry_filter=sw_f,
            rank_by_efficiency=rk_e,
        )
        port = compute_portfolio_metrics(trs, INITIAL_EQUITY_EUR)
        mc = run_mc_random_entry_benchmark(
            trs, m5_bars, h1_bars, sigma_1h_map, terms,
            n_mc=n_mc, seed=seed + 900 + idx, slippage_bps_per_side=slippage_bps_per_side,
        )
        gate = evaluate_binary_gate(best_q_bh, port, mc, q_bh_global_24=best_q_bh_global_24)
        variants[v_name] = {
            "swap_carry_filter": sw_f,
            "rank_by_efficiency": rk_e,
            "portfolio": port,
            "mc_random_entry": mc,
            "binary_gate": gate,
        }
    any_promote = any(v["binary_gate"]["all_passed"] for v in variants.values())
    return {
        "source_hypothesis": source_hypothesis,
        "source_q_bh": round(best_q_bh, 6),
        "source_q_bh_global_24": round(best_q_bh_global_24, 6),
        "variants": variants,
        "verdict": "PROMOTE" if any_promote else "KILL",
    }


# ---------------------------------------------------------------------------
# End-to-End Runner & Aggregated Report Writers (ZERO Raw Data Export)
# ---------------------------------------------------------------------------

def run_exp_b3(
    window: str,
    h1_path: Path,
    m5_path: Path,
    terms_path: Path,
    output_dir: Path,
    n_perm: int = DEFAULT_N_PERM,
    n_mc: int = DEFAULT_N_MC,
    seed: int = 20261221,
    slippage_bps_per_side: float = DEFAULT_SLIPPAGE_BPS_PER_SIDE,
) -> Dict[str, Any]:
    assert_dev_window_name(window)
    h1_bars = load_bid_ask_csv(h1_path, "h1_bid_ask.csv")
    m5_bars = load_bid_ask_csv(m5_path, "m5_bid_ask.csv")
    terms = load_native_terms(terms_path)

    sigma_1h_map = {sym: compute_causal_sigma_1h(s) for sym, s in h1_bars.items()}
    partition = partition_universe_generic(h1_bars, terms, sigma_1h_map, INITIAL_EQUITY_EUR)

    h2_res = run_h2_corrected(
        h1_bars=h1_bars, m5_bars=m5_bars, terms=terms, sigma_1h_map=sigma_1h_map,
        partition=partition, n_perm=n_perm, n_mc=n_mc, seed=seed,
        slippage_bps_per_side=slippage_bps_per_side,
    )
    h4_res = run_h4_microstructure(
        h1_bars=h1_bars, m5_bars=m5_bars, terms=terms, sigma_1h_map=sigma_1h_map,
        partition=partition, n_perm=n_perm, n_mc=n_mc, seed=seed,
        slippage_bps_per_side=slippage_bps_per_side,
    )

    h2_cands = h2_res.pop("_best_candidates", [])
    h4_cands = h4_res.pop("_best_candidates", [])
    all_hyps = list(h2_res.get("hypotheses", [])) + list(h4_res.get("hypotheses", []))
    global_p = [
        (h["placebo"]["p_emp_net"] if h["mean_net_bps"] > 0.0 else 1.0)
        for h in all_hyps
    ]
    global_q = benjamini_hochberg(global_p)
    hyp_by_key: Dict[str, Dict[str, Any]] = {}
    for h, gq in zip(all_hyps, global_q):
        h["q_bh_global_24"] = round(gq, 6)
        hyp_by_key[h["hypothesis"]] = h

    # R1-M2: re-evaluate H2 and H4 binary gates with their OWN q_bh_global_24 (m=24)
    if h2_res.get("best_hypothesis") in hyp_by_key:
        h2_best = hyp_by_key[h2_res["best_hypothesis"]]
        h2_gate = evaluate_binary_gate(
            h2_best["q_bh"], h2_res["best_portfolio_300eur"], h2_res["best_mc_random_entry"],
            q_bh_global_24=h2_best["q_bh_global_24"],
        )
        h2_res["binary_gate"] = h2_gate
        h2_res["verdict"] = h2_gate["verdict"]

    if h4_res.get("best_hypothesis") in hyp_by_key:
        h4_best = hyp_by_key[h4_res["best_hypothesis"]]
        h4_gate = evaluate_binary_gate(
            h4_best["q_bh"], h4_res["best_portfolio_300eur"], h4_res["best_mc_random_entry"],
            q_bh_global_24=h4_best["q_bh_global_24"],
        )
        h4_res["binary_gate"] = h4_gate
        h4_res["verdict"] = h4_gate["verdict"]

    # R1-M2: bind Ablation #3 strictly to ONE selected hypothesis and its OWN (q_bh, q_bh_global_24)
    # ZERO cross-family min(q_bh) polling!
    h2_key = h2_res.get("best_hypothesis")
    h4_key = h4_res.get("best_hypothesis")
    h2_meta = hyp_by_key.get(h2_key) if h2_key else None
    h4_meta = hyp_by_key.get(h4_key) if h4_key else None
    if h2_meta is not None and (
        h4_meta is None or (h2_meta["mean_net_bps"], -h2_meta["q_bh_global_24"]) >= (h4_meta["mean_net_bps"], -h4_meta["q_bh_global_24"])
    ):
        sel_key = h2_key or "NONE"
        sel_cands = h2_cands
        sel_q = h2_meta["q_bh"]
        sel_q_global = h2_meta["q_bh_global_24"]
    elif h4_meta is not None:
        sel_key = h4_key or "NONE"
        sel_cands = h4_cands
        sel_q = h4_meta["q_bh"]
        sel_q_global = h4_meta["q_bh_global_24"]
    else:
        sel_key, sel_cands, sel_q, sel_q_global = "NONE", [], 1.0, 1.0

    ablation3_res = run_ablation3_carry_and_ranking(
        candidates=sel_cands,
        best_q_bh=sel_q,
        best_q_bh_global_24=sel_q_global,
        source_hypothesis=sel_key,
        m5_bars=m5_bars,
        h1_bars=h1_bars,
        sigma_1h_map=sigma_1h_map,
        terms=terms,
        n_mc=n_mc,
        seed=seed,
        slippage_bps_per_side=slippage_bps_per_side,
    )

    overall_promote = (
        h2_res.get("verdict") == "PROMOTE"
        or h4_res.get("verdict") == "PROMOTE"
        or ablation3_res.get("verdict") == "PROMOTE"
    )
    report: Dict[str, Any] = {
        "schema": "mxm.track_b.exp_b3.truecost_alpha.v1",
        "window": window,
        "dev_boundary_utc": {
            "start_inclusive": "2024-10-01T00:00:00Z",
            "end_exclusive": "2025-10-01T00:00:00Z",
        },
        "oos_guard": {"oos_rows_seen": 0, "fail_closed": True},
        "verdict_epistemic": "UNDEMONSTRATED",
        "overall_verdict": "PROMOTE" if overall_promote else "KILL",
        "cost_model": "Exact 1-to-1 NativeBrokerContractCosts.cs (zero artificial floor)",
        "statistical_config": {
            "n_perm": n_perm,
            "n_mc": n_mc,
            "min_possible_p_emp": round(1.0 / (n_perm + 1.0), 6),
            "min_possible_q_bh_global_24": round(24.0 / (n_perm + 1.0), 6),
        },
        "h4_feature_definitions": {
            "tick_imbalance_M5": "m5_ohlc_causal_proxy (12-bar range-weighted M5 OHLC bar-sign imbalance; not raw tick-by-tick order-flow)",
            "spread_compression_session": "causal M5 relative spread / rolling 288-bar (24h) mean relative spread",
            "rv_M5_H1_ratio": "causal 12-bar (1h) realized M5 vol / causal closed-H1 sigma_1h",
        },
        "binary_gate_thresholds": {
            "q_bh_max": GATE_Q_BH_MAX,
            "net_eur_min": GATE_NET_EUR_MIN,
            "pf_min": GATE_PF_MIN,
            "positive_quarters_min": GATE_POSITIVE_QUARTERS_MIN,
            "dd_b_pct_max": GATE_DD_B_PCT_MAX,
            "p_emp_mc_max": GATE_P_EMP_MC_MAX,
        },
        "banned_killed_proxies_checked": sorted(BANNED_KILLED_PROXIES),
        "input_summary": {
            "h1_symbols": len(h1_bars),
            "h1_bars_total": sum(len(s) for s in h1_bars.values()),
            "m5_symbols": len(m5_bars),
            "m5_bars_total": sum(len(s) for s in m5_bars.values()),
            "terms_symbols": len(terms),
        },
        "universe_partition": partition,
        "h2_corrected": h2_res,
        "h4_microstructure": h4_res,
        "ablation3_carry_and_ranking": ablation3_res,
    }

    output_dir.mkdir(parents=True, exist_ok=True)
    json_path = output_dir / "track_b_exp_b3_truecost_alpha.json"
    md_path = output_dir / "track_b_exp_b3_truecost_alpha.md"
    json_path.write_text(json.dumps(report, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    md_path.write_text(render_markdown_summary(report), encoding="utf-8")
    return report


def render_markdown_summary(report: Dict[str, Any]) -> str:
    bt = chr(96)
    lines: List[str] = [
        "# MXM Track B — EXP-B3 True-Cost Alpha Ablation (Dev-Only 2024-10-01 -> 2025-10-01)",
        "",
        f"- **Overall Verdict:** {bt}{report['overall_verdict']}{bt} (epistemic: {bt}{report['verdict_epistemic']}{bt})",
        f"- **OOS Guard:** {bt}oos_rows_seen={report['oos_guard']['oos_rows_seen']}{bt}, {bt}fail_closed=True{bt}",
        f"- **Cost Model:** {report['cost_model']}",
        f"- **Inputs:** H1={report['input_summary']['h1_bars_total']} bars ({report['input_summary']['h1_symbols']} syms), M5={report['input_summary']['m5_bars_total']} bars ({report['input_summary']['m5_symbols']} syms)",
        "",
        "## 1. H2-Corrected (15 Cross-Asset Hypotheses, True NativeBrokerContractCosts)",
        "",
        "| Hypothesis | N | Gross (bps) | Cost (bps) | Net (bps) | p_gross | p_net | q_BH | Q+ |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    for h in report["h2_corrected"].get("hypotheses", []):
        pl = h["placebo"]
        lines.append(
            f"| {bt}{h['hypothesis']}{bt} | {h['n_obs']} | {h['mean_gross_bps']:+.2f} | {h['mean_cost_bps']:.2f} | "
            f"{h['mean_net_bps']:+.2f} | {pl['p_emp_gross']:.4f} | {pl['p_emp_net']:.4f} | {h['q_bh']:.4f} | {h['positive_quarters']}/4 |"
        )
    bp = report["h2_corrected"].get("best_portfolio_300eur", {})
    bm = report["h2_corrected"].get("best_mc_random_entry", {})
    bg = report["h2_corrected"].get("binary_gate", {})
    if bp:
        lines += [
            "",
            f"- **Best H2 Portfolio ({bt}{report['h2_corrected'].get('best_hypothesis')}{bt}, 300 EUR):** "
            f"Cycles={bp['cycles']}, GROSS={bp['gross_eur']:+.2f} EUR, Comm={bp['commission_eur']:.4f} EUR, "
            f"Spread={bp['spread_eur']:.2f} EUR, Swap={bp['swap_eur']:+.2f} EUR, NET={bp['net_eur']:+.2f} EUR, "
            f"PF={bp['pf']:.3f}, DD_A/DD_B={bp['dd_a_pct']:.2f}%/{bp['dd_b_pct']:.2f}%, "
            f"HARD21={bp['hard21']['weeks_ge_21']}/53 (zero_wks={bp['hard21']['zero_cycle_weeks']}), "
            f"MC p_emp={bm.get('p_emp', 1.0):.4f}, Gate={bt}{bg.get('verdict', 'KILL')}{bt}.",
        ]

    lines += [
        "",
        "## 2. H4-Microstructure (9 M5 Hypotheses, Zero Look-Ahead; tick_imbalance_M5 = m5_ohlc_causal_proxy)",
        "",
        "| Hypothesis | N | Gross (bps) | Cost (bps) | Net (bps) | p_gross | p_net | q_BH | Q+ |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    for h in report["h4_microstructure"].get("hypotheses", []):
        pl = h["placebo"]
        lines.append(
            f"| {bt}{h['hypothesis']}{bt} | {h['n_obs']} | {h['mean_gross_bps']:+.2f} | {h['mean_cost_bps']:.2f} | "
            f"{h['mean_net_bps']:+.2f} | {pl['p_emp_gross']:.4f} | {pl['p_emp_net']:.4f} | {h['q_bh']:.4f} | {h['positive_quarters']}/4 |"
        )
    hp = report["h4_microstructure"].get("best_portfolio_300eur", {})
    hm = report["h4_microstructure"].get("best_mc_random_entry", {})
    hg = report["h4_microstructure"].get("binary_gate", {})
    if hp:
        lines += [
            "",
            f"- **Best H4 Portfolio ({bt}{report['h4_microstructure'].get('best_hypothesis')}{bt}, 300 EUR):** "
            f"Cycles={hp['cycles']}, GROSS={hp['gross_eur']:+.2f} EUR, Comm={hp['commission_eur']:.4f} EUR, "
            f"NET={hp['net_eur']:+.2f} EUR, PF={hp['pf']:.3f}, DD_A/DD_B={hp['dd_a_pct']:.2f}%/{hp['dd_b_pct']:.2f}%, "
            f"HARD21={hp['hard21']['weeks_ge_21']}/53, MC p_emp={hm.get('p_emp', 1.0):.4f}, Gate={bt}{hg.get('verdict', 'KILL')}{bt}.",
        ]

    lines += [
        "",
        "## 3. Ablation #3: Swap Carry Alignment & Cost-Efficiency Ranking (300 EUR)",
        "",
        "| Variant | Cycles | Gross (EUR) | Comm (EUR) | Swap (EUR) | Net (EUR) | PF | DD_B (%) | HARD21 | MC p_emp | Gate |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|",
    ]
    for v_name, v in report["ablation3_carry_and_ranking"].get("variants", {}).items():
        p = v["portfolio"]
        m = v["mc_random_entry"]
        g = v["binary_gate"]
        lines.append(
            f"| {bt}{v_name}{bt} | {p['cycles']} | {p['gross_eur']:+.2f} | {p['commission_eur']:.4f} | {p['swap_eur']:+.2f} | "
            f"{p['net_eur']:+.2f} | {p['pf']:.3f} | {p['dd_b_pct']:.2f}% | {p['hard21']['weeks_ge_21']}/53 | "
            f"{m['p_emp']:.4f} | {bt}{g['verdict']}{bt} |"
        )
    lines.append("")
    return "\n".join(lines)


def main(argv: Optional[Sequence[str]] = None) -> int:
    p = argparse.ArgumentParser(description="MXM Track B EXP-B3 True-Cost Alpha Ablation (Dev-Only)")
    p.add_argument("--window", required=True, help="Must be 'annual_2024_2025' (fail-closed)")
    p.add_argument("--h1", required=True, type=Path, help="Path to h1_bid_ask.csv")
    p.add_argument("--m5", required=True, type=Path, help="Path to m5_bid_ask.csv")
    p.add_argument("--terms", required=True, type=Path, help="Path to terms.normalized.json")
    p.add_argument("--output-dir", required=True, type=Path, help="Directory for aggregated JSON/MD outputs")
    p.add_argument("--n-perm", type=int, default=DEFAULT_N_PERM, help="Number of 48h calendar block placebo permutations (default 500)")
    p.add_argument("--n-mc", type=int, default=DEFAULT_N_MC, help="Number of MC Random-Entry benchmarks (default 200)")
    p.add_argument("--seed", type=int, default=20261221, help="Deterministic RNG seed")
    p.add_argument("--slippage-bps", type=float, default=DEFAULT_SLIPPAGE_BPS_PER_SIDE, help="Slippage bps/side")
    args = p.parse_args(argv)

    run_exp_b3(
        window=args.window,
        h1_path=args.h1,
        m5_path=args.m5,
        terms_path=args.terms,
        output_dir=args.output_dir,
        n_perm=args.n_perm,
        n_mc=args.n_mc,
        seed=args.seed,
        slippage_bps_per_side=args.slippage_bps,
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
