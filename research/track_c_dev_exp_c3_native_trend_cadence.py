#!/usr/bin/env python3
"""
EXP-C3 Dev-Only Strict Read-Only Aggregator & Native Orchestrator (Mxm.Core).

Single Economic Authority:
  - Mxm.Core (Wave2Eval native C#) is the SOLE economic authority for order
    execution, live FX conversion, contractual costs, swap, slippage, equity,
    dual continuous drawdown (DD_A <= DD_B), clean PARTIAL_ACTIVE_REDUCE
    economic accounting, and HARD21.
  - ZERO Python portfolio simulation is performed in this module
    (python_portfolio_simulator_used = False).
  - Strictly Dev-only: window == "annual_2024_2025" (open/entry < 2025-10-01T00:00:00Z,
    close/exit/lastBarUtc <= 2025-10-01T00:00:00Z), oos_rows_seen == 0,
    fail-closed on any OOS timestamp or parity violation.
  - Epistemic verdict is always "UNDEMONSTRATED" (Dev research only; never
    certifies OOS and never promotes to LIVE/DEMO/cTrader Cloud).
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import math
import random
import shutil
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

DEV_WINDOW = "annual_2024_2025"
OOS_BOUNDARY_UTC = "2025-10-01T00:00:00Z"
OOS_BOUNDARY_MS = int(datetime(2025, 10, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000)
BLOCK_48H_MS = 48 * 3600 * 1000

EXP_C3_ARMS: tuple[dict[str, Any], ...] = (
    {
        "arm_id": "arm0_control",
        "role": "control",
        "signal_engine_mode": "CompactAlpha",
        "intraday_arm": "Arm0ControlCompactAlpha",
        "expected_sub_hour_cadence_minutes": 60,
        "expected_symbol_cooldown_minutes": 0,
        "label": "Arm 0 Control (CompactAlpha)",
    },
    {
        "arm_id": "arm1_trend_m30",
        "role": "treatment",
        "signal_engine_mode": "IntradayC3TrendM30",
        "intraday_arm": "Arm4C3TrendM30",
        "expected_sub_hour_cadence_minutes": 30,
        "expected_symbol_cooldown_minutes": 0,
        "label": "Arm 1 (IntradayC3TrendM30)",
    },
    {
        "arm_id": "arm2_trend_m15",
        "role": "treatment",
        "signal_engine_mode": "IntradayC3TrendM15",
        "intraday_arm": "Arm5C3TrendM15",
        "expected_sub_hour_cadence_minutes": 15,
        "expected_symbol_cooldown_minutes": 0,
        "label": "Arm 2 (IntradayC3TrendM15)",
    },
    {
        "arm_id": "arm3_trend_m15_cooldown",
        "role": "treatment",
        "signal_engine_mode": "IntradayC3TrendM15Cooldown",
        "intraday_arm": "Arm6C3TrendM15Cooldown",
        "expected_sub_hour_cadence_minutes": 15,
        "expected_symbol_cooldown_minutes": 120,
        "label": "Arm 3 (IntradayC3TrendM15Cooldown)",
    },
)

TREATMENT_ARM_IDS: tuple[str, ...] = (
    "arm1_trend_m30",
    "arm2_trend_m15",
    "arm3_trend_m15_cooldown",
)

# Dev annual_2024_2025 quarters: [start_ms, end_ms)
DEV_QUARTERS: tuple[tuple[str, int, int], ...] = (
    (
        "Q1",
        int(datetime(2024, 10, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
        int(datetime(2025, 1, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
    ),
    (
        "Q2",
        int(datetime(2025, 1, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
        int(datetime(2025, 4, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
    ),
    (
        "Q3",
        int(datetime(2025, 4, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
        int(datetime(2025, 7, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
    ),
    (
        "Q4",
        int(datetime(2025, 7, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000),
        OOS_BOUNDARY_MS,
    ),
)

DEFAULT_N_PERM = 1000
DEFAULT_SEED = 20261221
RECON_TOL_EUR = 1e-3

# Strict binary gate thresholds for EXP-C3 (PROMOTE_TO_DEV_NEXT / KILL)
GATE_MIN_GROSS_MID_EUR = 0.0        # BRUT > 0.0 strictly (eliminates swap-only illusions)
GATE_MIN_ALL_CLOSED_NET_EUR = 15.0  # all_closed_net_eur > +15.0
GATE_MIN_ELIGIBLE_NET_EUR = 10.0    # eligible_net_eur > +10.0
GATE_MIN_PROFIT_FACTOR = 1.15       # PF >= 1.15
GATE_MAX_DD_B_PCT = 25.0            # DD_A <= DD_B < 25.0%
GATE_MIN_POSITIVE_QUARTERS = 3      # Q+ >= 3/4 (on economic_eligible PnL)
GATE_MIN_HARD21_WEEKS = 10          # weeks_ge_21 >= 10 OR (control > 0 and >= 3 * control)
GATE_MAX_ZERO_CYCLE_WEEKS = 10      # zero_cycle_weeks <= 10
GATE_MAX_P_EMP = 0.05               # p_emp <= 0.05
GATE_MAX_Q_BH_M3 = 0.05             # q_bh_m3 <= 0.05


class OosBoundaryViolationError(RuntimeError):
    """Fail-closed exception raised whenever any OOS timestamp or window is detected."""


class NativeParityError(RuntimeError):
    """Fail-closed exception raised on Mxm.Core parity / reconciliation / identity violations."""


def assert_dev_window(window: str) -> None:
    if str(window).strip() != DEV_WINDOW:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C3_DEV_ONLY_VIOLATION: expected window='{DEV_WINDOW}', got {window!r}"
        )


def parse_utc_to_ms(raw: str, field_name: str) -> int:
    s = str(raw or "").strip()
    if not s:
        raise OosBoundaryViolationError(f"MXM_EXP_C3_EMPTY_TIMESTAMP: {field_name}")
    if len(s) == 10 and s[4] == "-" and s[7] == "-":
        dt = datetime.strptime(s, "%Y-%m-%d").replace(tzinfo=timezone.utc)
        return int(dt.timestamp() * 1000)
    if s.endswith("Z"):
        s = s[:-1] + "+00:00"
    dt = datetime.fromisoformat(s)
    if dt.tzinfo is None:
        dt = dt.replace(tzinfo=timezone.utc)
    else:
        dt = dt.astimezone(timezone.utc)
    return int(round(dt.timestamp() * 1000))


def _finite_float(val: Any, name: str) -> float:
    try:
        x = float(val)
    except (TypeError, ValueError) as exc:
        raise NativeParityError(f"MXM_EXP_C3_NON_NUMERIC_FIELD: {name}={val!r}") from exc
    if not math.isfinite(x):
        raise NativeParityError(f"MXM_EXP_C3_NON_FINITE_FIELD: {name}={val!r}")
    return x


def _strict_int(val: Any, name: str) -> int:
    if isinstance(val, bool) or val is None:
        raise NativeParityError(f"MXM_EXP_C3_INVALID_INT_FIELD: {name}={val!r}")
    try:
        f = float(val)
    except (TypeError, ValueError) as exc:
        raise NativeParityError(f"MXM_EXP_C3_INVALID_INT_FIELD: {name}={val!r}") from exc
    if not math.isfinite(f) or int(f) != f:
        raise NativeParityError(f"MXM_EXP_C3_INVALID_INT_FIELD: {name}={val!r}")
    return int(f)


def _parse_bool_flag(raw: Any, field_name: str) -> bool:
    s = str(raw if raw is not None else "").strip().lower()
    if s in ("1", "true"):
        return True
    if s in ("0", "false"):
        return False
    raise NativeParityError(f"MXM_EXP_C3_INVALID_BOOL_FLAG: {field_name}={raw!r}")


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_sha256sums(out_dir: Path) -> Path:
    sums_path = out_dir / "SHA256SUMS"
    lines: list[str] = []
    for p in sorted(out_dir.rglob("*")):
        if p.is_file() and p.name != "SHA256SUMS":
            rel = p.relative_to(out_dir).as_posix()
            lines.append(f"{_sha256_file(p)}  {rel}")
    sums_path.write_text("\n".join(lines) + ("\n" if lines else ""), encoding="utf-8")
    return sums_path


def quarter_for_ms(ts_ms: int) -> str:
    for q_name, start_ms, end_ms in DEV_QUARTERS:
        if start_ms <= ts_ms < end_ms:
            return q_name
    if ts_ms == OOS_BOUNDARY_MS:
        return "Q4"
    raise OosBoundaryViolationError(
        f"MXM_EXP_C3_TIMESTAMP_OUTSIDE_DEV_QUARTERS: ts_ms={ts_ms}"
    )


def _check_json_oos_bounds(arm_id: str, w2: dict[str, Any], ns: dict[str, Any]) -> None:
    """Fail-closed check on Wave2Eval JSON window timestamps.

    Boundary semantics (matching Wave2Eval Program.cs):
      - Open/start timestamps (firstBarUtc, tradeFromUtc) must be strictly < 2025-10-01T00:00:00Z.
      - Close/exclusive-end timestamps (lastBarUtc = OpenMs + Hour, endUtc) must be <= 2025-10-01T00:00:00Z.
    """
    for src_name, obj in (("native_summary", ns), ("wave2_report.window", w2.get("window") or {})):
        if not isinstance(obj, dict):
            continue
        for key in ("firstBarUtc", "tradeFromUtc"):
            val = obj.get(key)
            if val:
                ms = parse_utc_to_ms(str(val), f"{arm_id}.{src_name}.{key}")
                if ms >= OOS_BOUNDARY_MS:
                    raise OosBoundaryViolationError(
                        f"MXM_EXP_C3_OOS_BOUNDARY_VIOLATION: {arm_id}.{src_name}.{key}={val!r} >= {OOS_BOUNDARY_UTC}"
                    )
        for key in ("lastBarUtc", "endUtc"):
            val = obj.get(key)
            if val:
                ms = parse_utc_to_ms(str(val), f"{arm_id}.{src_name}.{key}")
                if ms > OOS_BOUNDARY_MS:
                    raise OosBoundaryViolationError(
                        f"MXM_EXP_C3_OOS_BOUNDARY_VIOLATION: {arm_id}.{src_name}.{key}={val!r} > {OOS_BOUNDARY_UTC}"
                    )


def load_and_validate_cycles_csv(cycles_csv: Path, arm_id: str) -> tuple[list[dict[str, Any]], int]:
    """Read native Wave2Eval cycles.csv (C3 schema with economic_eligible) and fail-closed on violations."""
    if not cycles_csv.is_file():
        raise FileNotFoundError(f"Missing native cycles.csv for {arm_id}: {cycles_csv}")
    cycles: list[dict[str, Any]] = []
    oos_rows = 0
    with cycles_csv.open("r", newline="", encoding="utf-8") as f:
        reader = csv.DictReader(f)
        fieldnames = list(reader.fieldnames or [])
        if "hard21_eligible" not in fieldnames or "economic_eligible" not in fieldnames:
            raise NativeParityError(
                f"MXM_EXP_C3_CYCLES_SCHEMA_MISSING_ELIGIBILITY_COLS: {arm_id} "
                f"columns={fieldnames!r} must include hard21_eligible and economic_eligible"
            )
        for row_idx, row in enumerate(reader, start=1):
            entry_ms = int(row["entry_ms"])
            exit_ms = int(row["exit_ms"])
            entry_utc_ms = parse_utc_to_ms(row["entry_utc"], f"{arm_id}.cycles[{row_idx}].entry_utc")
            exit_utc_ms = parse_utc_to_ms(row["exit_utc"], f"{arm_id}.cycles[{row_idx}].exit_utc")
            if entry_utc_ms != entry_ms:
                raise NativeParityError(
                    f"MXM_EXP_C3_CYCLE_ENTRY_PARITY: {arm_id} row {row_idx} entry_ms={entry_ms} != entry_utc={row['entry_utc']!r}"
                )
            if exit_utc_ms != exit_ms:
                raise NativeParityError(
                    f"MXM_EXP_C3_CYCLE_EXIT_PARITY: {arm_id} row {row_idx} exit_ms={exit_ms} != exit_utc={row['exit_utc']!r}"
                )
            if entry_ms >= OOS_BOUNDARY_MS or exit_ms > OOS_BOUNDARY_MS:
                oos_rows += 1
                raise OosBoundaryViolationError(
                    f"MXM_EXP_C3_OOS_CYCLE_DETECTED: {arm_id} row {row_idx} "
                    f"entry={row['entry_utc']} exit={row['exit_utc']} boundary={OOS_BOUNDARY_UTC}"
                )
            exit_reason = str(row.get("exit_reason") or "").strip()
            hard21_eligible = _parse_bool_flag(row.get("hard21_eligible"), f"{arm_id}.cycles[{row_idx}].hard21_eligible")
            economic_eligible = _parse_bool_flag(row.get("economic_eligible"), f"{arm_id}.cycles[{row_idx}].economic_eligible")

            # Clean accounting invariants (matching Mxm.Core CleanSlateFitnessEvaluator):
            if hard21_eligible and not economic_eligible:
                raise NativeParityError(
                    f"MXM_EXP_C3_ELIGIBILITY_INVARIANT: {arm_id} row {row_idx} "
                    f"hard21_eligible=True but economic_eligible=False (exit_reason={exit_reason!r})"
                )
            if exit_reason.upper() == "PARTIAL_ACTIVE_REDUCE":
                if hard21_eligible or not economic_eligible:
                    raise NativeParityError(
                        f"MXM_EXP_C3_PARTIAL_REDUCE_ELIGIBILITY_VIOLATION: {arm_id} row {row_idx} "
                        f"PARTIAL_ACTIVE_REDUCE must have hard21_eligible=False & economic_eligible=True"
                    )

            net_eur = _finite_float(row["net_eur"], f"{arm_id}.cycles[{row_idx}].net_eur")
            gross_eur = _finite_float(row.get("gross_mid_eur", 0.0), f"{arm_id}.cycles[{row_idx}].gross_mid_eur")
            spread_raw = row["spread_cost_eur"] if "spread_cost_eur" in row and row["spread_cost_eur"] != "" else row.get("spread_eur", 0.0)
            spread_eur = _finite_float(spread_raw, f"{arm_id}.cycles[{row_idx}].spread_cost_eur")
            comm_eur = _finite_float(row.get("commission_eur", 0.0), f"{arm_id}.cycles[{row_idx}].commission_eur")
            swap_eur = _finite_float(row.get("swap_eur", 0.0), f"{arm_id}.cycles[{row_idx}].swap_eur")
            slip_eur = _finite_float(row.get("slippage_eur", 0.0), f"{arm_id}.cycles[{row_idx}].slippage_eur")
            cycles.append(
                {
                    "id": str(row.get("id") or "").strip(),
                    "symbol": str(row["symbol"]).strip(),
                    "direction": str(row.get("direction") or "").strip(),
                    "entry_ms": entry_ms,
                    "exit_ms": exit_ms,
                    "exit_reason": exit_reason,
                    "hard21_eligible": hard21_eligible,
                    "economic_eligible": economic_eligible,
                    "is_partial_reduction": bool(economic_eligible and not hard21_eligible),
                    "gross_mid_eur": gross_eur,
                    "spread_cost_eur": spread_eur,
                    "commission_eur": comm_eur,
                    "swap_eur": swap_eur,
                    "slippage_eur": slip_eur,
                    "net_eur": net_eur,
                    "quarter": quarter_for_ms(exit_ms),
                }
            )
    return cycles, oos_rows


def load_and_validate_equity_csv(equity_csv: Path, arm_id: str) -> tuple[int, int]:
    """Read native Wave2Eval equity_daily.csv and fail-closed on any OOS date.

    Terminal close semantics: Wave2Eval emits a final end-of-window row at
    2025-10-01 (representing close of the last Dev H1 bar 2025-09-30T23:00..2025-10-01T00:00Z).
    That date is accepted ONLY as the unique terminal row of the file.
    """
    if not equity_csv.is_file():
        raise FileNotFoundError(f"Missing native equity_daily.csv for {arm_id}: {equity_csv}")
    with equity_csv.open("r", newline="", encoding="utf-8") as f:
        rows = list(csv.DictReader(f))
    oos_rows = 0
    total_rows = len(rows)
    for row_idx, row in enumerate(rows, start=1):
        day_raw = (row.get("day_utc") or row.get("utc") or row.get("date") or "").strip()
        if not day_raw:
            raise OosBoundaryViolationError(
                f"MXM_EXP_C3_EQUITY_EMPTY_DATE: {arm_id} row {row_idx}"
            )
        day_ms = parse_utc_to_ms(day_raw, f"{arm_id}.equity_daily[{row_idx}].day_utc")
        if day_ms > OOS_BOUNDARY_MS or (day_ms == OOS_BOUNDARY_MS and row_idx != total_rows):
            oos_rows += 1
            raise OosBoundaryViolationError(
                f"MXM_EXP_C3_OOS_EQUITY_DAY_DETECTED: {arm_id} row {row_idx} "
                f"day_utc={day_raw!r} boundary={OOS_BOUNDARY_UTC}"
            )
    return total_rows, oos_rows


def benjamini_hochberg(p_values: list[float]) -> list[float]:
    """Standard monotone Benjamini-Hochberg FDR q-values for m = len(p_values)."""
    m = len(p_values)
    if m == 0:
        return []
    indexed = sorted(enumerate(p_values), key=lambda kv: kv[1])
    q_sorted = [0.0] * m
    running_min = 1.0
    for rank_idx in range(m - 1, -1, -1):
        rank = rank_idx + 1
        p = indexed[rank_idx][1]
        q_val = min(running_min, min(1.0, (p * m) / rank))
        running_min = q_val
        q_sorted[rank_idx] = q_val
    out = [0.0] * m
    for pos, (orig_idx, _) in enumerate(indexed):
        out[orig_idx] = round(q_sorted[pos], 8)
    return out


def block_48h_sign_flip_p_value(
    cycles: list[dict[str, Any]],
    *,
    n_perm: int = DEFAULT_N_PERM,
    seed: int = DEFAULT_SEED,
) -> dict[str, Any]:
    """Deterministic block-48h Rademacher sign-flip permutation test on native economic-eligible cycles."""
    if not cycles:
        return {
            "n_cycles": 0,
            "n_blocks_48h": 0,
            "observed_net_eur": 0.0,
            "n_perm": n_perm,
            "ge_count": n_perm,
            "p_emp": 1.0,
        }
    blocks: dict[int, float] = {}
    for c in cycles:
        bid = int(c["exit_ms"]) // BLOCK_48H_MS
        blocks[bid] = blocks.get(bid, 0.0) + float(c["net_eur"])
    block_vals = [blocks[k] for k in sorted(blocks.keys())]
    obs = sum(block_vals)
    rng = random.Random(seed)
    ge = 0
    for _ in range(n_perm):
        s = 0.0
        for v in block_vals:
            s += v if rng.random() < 0.5 else -v
        if s >= obs - 1e-12:
            ge += 1
    p_val = (ge + 1) / (n_perm + 1)
    return {
        "n_cycles": len(cycles),
        "n_blocks_48h": len(block_vals),
        "observed_net_eur": round(obs, 6),
        "n_perm": n_perm,
        "ge_count": ge,
        "p_emp": round(p_val, 8),
    }


def block_48h_paired_diff_p_value(
    treatment_cycles: list[dict[str, Any]],
    control_cycles: list[dict[str, Any]],
    *,
    n_perm: int = DEFAULT_N_PERM,
    seed: int = DEFAULT_SEED,
) -> dict[str, Any]:
    """Deterministic block-48h paired difference (Treatment - Control) sign-flip test."""
    t_blocks: dict[int, float] = {}
    for c in treatment_cycles:
        bid = int(c["exit_ms"]) // BLOCK_48H_MS
        t_blocks[bid] = t_blocks.get(bid, 0.0) + float(c["net_eur"])
    c_blocks: dict[int, float] = {}
    for c in control_cycles:
        bid = int(c["exit_ms"]) // BLOCK_48H_MS
        c_blocks[bid] = c_blocks.get(bid, 0.0) + float(c["net_eur"])
    all_bids = sorted(set(t_blocks.keys()) | set(c_blocks.keys()))
    if not all_bids or not treatment_cycles:
        return {
            "n_blocks_48h_union": len(all_bids),
            "observed_delta_net_eur": 0.0,
            "n_perm": n_perm,
            "ge_count": n_perm,
            "p_emp_vs_control": 1.0,
        }
    deltas = [t_blocks.get(b, 0.0) - c_blocks.get(b, 0.0) for b in all_bids]
    obs = sum(deltas)
    rng = random.Random(seed)
    ge = 0
    for _ in range(n_perm):
        s = 0.0
        for d in deltas:
            s += d if rng.random() < 0.5 else -d
        if s >= obs - 1e-12:
            ge += 1
    p_val = (ge + 1) / (n_perm + 1)
    return {
        "n_blocks_48h_union": len(all_bids),
        "observed_delta_net_eur": round(obs, 6),
        "n_perm": n_perm,
        "ge_count": ge,
        "p_emp_vs_control": round(p_val, 8),
    }


def extract_arm_metrics(
    arm_meta: dict[str, Any],
    arm_out_dir: Path,
    arm_ledgers_dir: Path,
    *,
    native_exit_code: int = 0,
) -> dict[str, Any]:
    """Read-only extraction of authoritative Mxm.Core metrics from Wave2Eval outputs."""
    arm_id = str(arm_meta["arm_id"])
    expected_mode = str(arm_meta["signal_engine_mode"])
    expected_intraday_arm = str(arm_meta["intraday_arm"])
    expected_cadence_min = int(arm_meta["expected_sub_hour_cadence_minutes"])
    expected_cooldown_min = int(arm_meta["expected_symbol_cooldown_minutes"])

    w2_path = arm_out_dir / "wave2_custody_evaluation.json"
    ns_path = arm_out_dir / "native_summary.json"
    if not w2_path.is_file():
        raise FileNotFoundError(f"Missing wave2_custody_evaluation.json for {arm_id}: {w2_path}")
    if not ns_path.is_file():
        raise FileNotFoundError(f"Missing native_summary.json for {arm_id}: {ns_path}")

    w2 = json.loads(w2_path.read_text(encoding="utf-8"))
    ns = json.loads(ns_path.read_text(encoding="utf-8"))
    _check_json_oos_bounds(arm_id, w2, ns)

    # Fail-closed parity: trackAPrA2ExecutiveAuthority, signalEngineMode, intradayArm & C3 cadence/cooldown telemetry.
    exec_auth = ns.get("trackAPrA2ExecutiveAuthority")
    if not isinstance(exec_auth, dict):
        raise NativeParityError(
            f"MXM_EXP_C3_EXECUTIVE_AUTHORITY_MISSING: {arm_id} missing trackAPrA2ExecutiveAuthority in native_summary.json"
        )
    reported_mode = exec_auth.get("signalEngineMode")
    if not isinstance(reported_mode, str) or not reported_mode.strip() or reported_mode != expected_mode:
        raise NativeParityError(
            f"MXM_EXP_C3_SIGNAL_MODE_MISMATCH: {arm_id} expected signalEngineMode={expected_mode!r}, "
            f"native_summary reported {reported_mode!r}"
        )
    reported_intraday_arm = exec_auth.get("intradayArm")
    if (
        not isinstance(reported_intraday_arm, str)
        or not reported_intraday_arm.strip()
        or reported_intraday_arm != expected_intraday_arm
    ):
        raise NativeParityError(
            f"MXM_EXP_C3_INTRADAY_ARM_MISMATCH: {arm_id} expected intradayArm={expected_intraday_arm!r}, "
            f"native_summary reported {reported_intraday_arm!r}"
        )

    sub_hour_cadence_min = _strict_int(
        exec_auth.get("subHourCadenceMinutes"),
        f"{arm_id}.trackAPrA2ExecutiveAuthority.subHourCadenceMinutes",
    )
    if sub_hour_cadence_min != expected_cadence_min:
        raise NativeParityError(
            f"MXM_EXP_C3_CADENCE_MINUTES_MISMATCH: {arm_id} expected {expected_cadence_min}, got {sub_hour_cadence_min}"
        )
    symbol_cooldown_min = _strict_int(
        exec_auth.get("symbolCooldownMinutes"),
        f"{arm_id}.trackAPrA2ExecutiveAuthority.symbolCooldownMinutes",
    )
    if symbol_cooldown_min != expected_cooldown_min:
        raise NativeParityError(
            f"MXM_EXP_C3_COOLDOWN_MINUTES_MISMATCH: {arm_id} expected {expected_cooldown_min}, got {symbol_cooldown_min}"
        )
    cooldown_suppressed_count = _strict_int(
        exec_auth.get("cooldownSuppressedCount"),
        f"{arm_id}.trackAPrA2ExecutiveAuthority.cooldownSuppressedCount",
    )
    if cooldown_suppressed_count < 0:
        raise NativeParityError(
            f"MXM_EXP_C3_COOLDOWN_SUPPRESSED_NEGATIVE: {arm_id} got {cooldown_suppressed_count}"
        )
    if symbol_cooldown_min == 0 and cooldown_suppressed_count != 0:
        raise NativeParityError(
            f"MXM_EXP_C3_COOLDOWN_SUPPRESSED_WITHOUT_COOLDOWN: {arm_id} "
            f"symbolCooldownMinutes=0 but cooldownSuppressedCount={cooldown_suppressed_count}"
        )

    cycles, oos_cycles = load_and_validate_cycles_csv(arm_ledgers_dir / "cycles.csv", arm_id)
    equity_days, oos_equity = load_and_validate_equity_csv(arm_ledgers_dir / "equity_daily.csv", arm_id)
    oos_rows_seen = oos_cycles + oos_equity

    pnl = w2.get("pnl") or {}
    gross_mid_eur = _finite_float(pnl.get("grossMidEur", ns.get("grossMidEur", 0.0)), f"{arm_id}.grossMidEur")
    spread_cost_eur = _finite_float(pnl.get("spreadCostEur", ns.get("spreadCostEur", 0.0)), f"{arm_id}.spreadCostEur")
    commission_eur = _finite_float(pnl.get("commissionEur", ns.get("commissionEur", 0.0)), f"{arm_id}.commissionEur")
    slippage_eur = _finite_float(pnl.get("slippageEur", ns.get("slippageEur", 0.0)), f"{arm_id}.slippageEur")
    swap_eur = _finite_float(pnl.get("swapEur", ns.get("swapEur", 0.0)), f"{arm_id}.swapEur")
    all_closed_net_eur = _finite_float(pnl.get("netEur", ns.get("netEur", 0.0)), f"{arm_id}.netEur")

    reconciled_net = gross_mid_eur - spread_cost_eur - commission_eur - slippage_eur + swap_eur
    reconciliation_delta = abs(reconciled_net - all_closed_net_eur)
    if reconciliation_delta > RECON_TOL_EUR:
        raise NativeParityError(
            f"MXM_EXP_C3_PNL_RECONCILIATION_VIOLATION: {arm_id} "
            f"BRUT-spread-comm-slip+swap={reconciled_net:.6f} vs netEur={all_closed_net_eur:.6f}"
        )

    csf = ns.get("cleanSlateFitness") or w2.get("cleanSlateFitness") or {}
    for req_key in (
        "eligibleNetProfitEur",
        "eligibleGrossProfitEur",
        "fullExitOnlyNetEur",
        "partialReductionCount",
        "partialReductionNetEur",
    ):
        if req_key not in csf:
            raise NativeParityError(
                f"MXM_EXP_C3_CLEAN_SLATE_FITNESS_FIELD_MISSING: {arm_id} missing cleanSlateFitness.{req_key}"
            )

    eligible_net_eur = _finite_float(csf["eligibleNetProfitEur"], f"{arm_id}.eligibleNetProfitEur")
    eligible_gross_eur = _finite_float(csf["eligibleGrossProfitEur"], f"{arm_id}.eligibleGrossProfitEur")
    full_exit_only_net_eur = _finite_float(csf["fullExitOnlyNetEur"], f"{arm_id}.fullExitOnlyNetEur")
    partial_reduction_count = _strict_int(csf["partialReductionCount"], f"{arm_id}.partialReductionCount")
    partial_reduction_net_eur = _finite_float(csf["partialReductionNetEur"], f"{arm_id}.partialReductionNetEur")

    # Fail-closed cross-reconciliation: cycles.csv vs native_summary.json (tol = 1e-3 EUR).
    cycles_all_closed_net_eur = sum(float(c["net_eur"]) for c in cycles)
    all_closed_csv_delta = abs(cycles_all_closed_net_eur - all_closed_net_eur)
    if all_closed_csv_delta > RECON_TOL_EUR:
        raise NativeParityError(
            f"MXM_EXP_C3_CYCLES_CSV_ALL_CLOSED_NET_MISMATCH: {arm_id} "
            f"sum(cycles.csv net_eur)={cycles_all_closed_net_eur:.6f} vs "
            f"json all_closed_net_eur={all_closed_net_eur:.6f} (delta={all_closed_csv_delta:.6f})"
        )

    economic_eligible_cycles = [c for c in cycles if c["economic_eligible"]]
    hard21_eligible_cycles = [c for c in cycles if c["hard21_eligible"]]
    partial_reduction_cycles = [c for c in cycles if c["is_partial_reduction"]]

    cycles_eligible_net_eur = sum(float(c["net_eur"]) for c in economic_eligible_cycles)
    eligible_csv_delta = abs(cycles_eligible_net_eur - eligible_net_eur)
    if eligible_csv_delta > RECON_TOL_EUR:
        raise NativeParityError(
            f"MXM_EXP_C3_CYCLES_CSV_ELIGIBLE_NET_MISMATCH: {arm_id} "
            f"sum(cycles.csv economic_eligible net_eur)={cycles_eligible_net_eur:.6f} vs "
            f"json eligibleNetProfitEur={eligible_net_eur:.6f} (delta={eligible_csv_delta:.6f})"
        )

    cycles_eligible_gross_eur = sum(float(c["gross_mid_eur"]) for c in economic_eligible_cycles)
    eligible_gross_csv_delta = abs(cycles_eligible_gross_eur - eligible_gross_eur)
    if eligible_gross_csv_delta > RECON_TOL_EUR:
        raise NativeParityError(
            f"MXM_EXP_C3_CYCLES_CSV_ELIGIBLE_GROSS_MISMATCH: {arm_id} "
            f"sum(cycles.csv economic_eligible gross_mid_eur)={cycles_eligible_gross_eur:.6f} vs "
            f"json eligibleGrossProfitEur={eligible_gross_eur:.6f} (delta={eligible_gross_csv_delta:.6f})"
        )

    cycles_full_exit_only_net_eur = sum(float(c["net_eur"]) for c in hard21_eligible_cycles)
    full_exit_csv_delta = abs(cycles_full_exit_only_net_eur - full_exit_only_net_eur)
    if full_exit_csv_delta > RECON_TOL_EUR:
        raise NativeParityError(
            f"MXM_EXP_C3_CYCLES_CSV_FULL_EXIT_ONLY_NET_MISMATCH: {arm_id} "
            f"sum(cycles.csv hard21_eligible net_eur)={cycles_full_exit_only_net_eur:.6f} vs "
            f"json fullExitOnlyNetEur={full_exit_only_net_eur:.6f} (delta={full_exit_csv_delta:.6f})"
        )

    if len(partial_reduction_cycles) != partial_reduction_count:
        raise NativeParityError(
            f"MXM_EXP_C3_PARTIAL_REDUCTION_COUNT_MISMATCH: {arm_id} "
            f"cycles.csv partial_reduction_count={len(partial_reduction_cycles)} vs "
            f"json partialReductionCount={partial_reduction_count}"
        )

    cycles_partial_net_eur = sum(float(c["net_eur"]) for c in partial_reduction_cycles)
    partial_net_csv_delta = abs(cycles_partial_net_eur - partial_reduction_net_eur)
    if partial_net_csv_delta > RECON_TOL_EUR:
        raise NativeParityError(
            f"MXM_EXP_C3_PARTIAL_REDUCTION_NET_MISMATCH: {arm_id} "
            f"sum(cycles.csv partial net_eur)={cycles_partial_net_eur:.6f} vs "
            f"json partialReductionNetEur={partial_reduction_net_eur:.6f} (delta={partial_net_csv_delta:.6f})"
        )

    raw_pf = csf.get("eligibleProfitFactor", csf.get("profitFactor"))
    profit_factor = 0.0 if raw_pf is None else _finite_float(raw_pf, f"{arm_id}.eligibleProfitFactor")

    cap = w2.get("capital") or {}
    initial_equity_eur = _finite_float(cap.get("initialEur", ns.get("initialCapitalEur", 300.0)), f"{arm_id}.initialEur")
    final_balance_eur = _finite_float(cap.get("finalBalanceEur", ns.get("finalBalanceEur", 300.0)), f"{arm_id}.finalBalanceEur")
    max_close_equity_eur = _finite_float(cap.get("maxCloseEquityEur", ns.get("maxCloseEquityEur", initial_equity_eur)), f"{arm_id}.maxCloseEquityEur")
    min_adverse_equity_eur = _finite_float(cap.get("minAdverseEquityEur", ns.get("minAdverseEquityEur", initial_equity_eur)), f"{arm_id}.minAdverseEquityEur")

    dd_dual = (w2.get("drawdown") or {}).get("dualCertification") or ns.get("trackAPrA1") or {}
    dd_a_frac = _finite_float(
        dd_dual.get("ddExactSimultaneousMax", ns.get("maxContinuousDrawdownFraction", 0.0)),
        f"{arm_id}.ddExactSimultaneousMax",
    )
    dd_b_frac = _finite_float(
        dd_dual.get("ddConservativeEnvelopeMax", csf.get("effectiveMaxDrawdownFraction", ns.get("maxContinuousDrawdownFraction", 0.0))),
        f"{arm_id}.ddConservativeEnvelopeMax",
    )
    if dd_a_frac < 0.0 or dd_b_frac < 0.0:
        raise NativeParityError(f"MXM_EXP_C3_DD_NEGATIVE: {arm_id} dd_a={dd_a_frac}, dd_b={dd_b_frac}")
    if dd_a_frac > dd_b_frac + 1e-9:
        raise NativeParityError(
            f"MXM_EXP_C3_DD_INVARIANT_VIOLATION: {arm_id} DD_A={dd_a_frac:.8f} > DD_B={dd_b_frac:.8f}"
        )
    dd_a_pct = round(dd_a_frac * 100.0, 4)
    dd_b_pct = round(dd_b_frac * 100.0, 4)

    h21 = w2.get("hard21") or {}
    per_week = h21.get("perWeek") or {}
    eligible_weeks = int(h21.get("eligibleWeeks", csf.get("eligibleWeeksCount", len(per_week))))
    weeks_ge_21 = int(h21.get("weeksWithAtLeast21ClosedCycles", csf.get("eligibleWeeksMeetingHard21", 0)))
    zero_cycle_weeks = sum(1 for v in per_week.values() if int(v) == 0) if isinstance(per_week, dict) and per_week else max(0, eligible_weeks)
    max_cycles_per_week = int(h21.get("maxClosedCyclesPerEligibleWeek", max((int(v) for v in per_week.values()), default=0)))
    min_cycles_per_week = int(h21.get("minClosedCyclesPerEligibleWeek", min((int(v) for v in per_week.values()), default=0)))

    forced_cycles = sum(1 for c in cycles if "FORCED" in c["exit_reason"].upper())

    q_economic: dict[str, dict[str, Any]] = {q: {"cycles": 0, "net_eur": 0.0} for q, _, _ in DEV_QUARTERS}
    q_hard21: dict[str, dict[str, Any]] = {q: {"cycles": 0, "net_eur": 0.0} for q, _, _ in DEV_QUARTERS}
    q_all: dict[str, dict[str, Any]] = {q: {"cycles": 0, "net_eur": 0.0} for q, _, _ in DEV_QUARTERS}
    for c in cycles:
        q = c["quarter"]
        q_all[q]["cycles"] += 1
        q_all[q]["net_eur"] += c["net_eur"]
        if c["economic_eligible"]:
            q_economic[q]["cycles"] += 1
            q_economic[q]["net_eur"] += c["net_eur"]
        if c["hard21_eligible"]:
            q_hard21[q]["cycles"] += 1
            q_hard21[q]["net_eur"] += c["net_eur"]
    for q in q_economic:
        q_economic[q]["net_eur"] = round(q_economic[q]["net_eur"], 6)
        q_hard21[q]["net_eur"] = round(q_hard21[q]["net_eur"], 6)
        q_all[q]["net_eur"] = round(q_all[q]["net_eur"], 6)
    q_positive = sum(1 for q in q_economic if q_economic[q]["net_eur"] > 0.0)

    decisions = w2.get("decisions") or ns.get("decisions") or {}
    reject_telemetry = {
        "notExecutableUniverseRejects": int(exec_auth.get("notExecutableUniverseRejects", 0)),
        "executiveDecisionSets": int(exec_auth.get("decisionSets", 0)),
        "executiveAdmittedSignals": int(exec_auth.get("admittedSignals", 0)),
        "subHourCadenceSteps": int(exec_auth.get("subHourCadenceSteps", 0)),
        "subHourCadenceMinutes": sub_hour_cadence_min,
        "symbolCooldownMinutes": symbol_cooldown_min,
        "cooldownSuppressedCount": cooldown_suppressed_count,
        "ADMIT": int(decisions.get("ADMIT", 0)),
        "ADMIT_BREAKER_MIN_VOLUME": int(decisions.get("ADMIT_BREAKER_MIN_VOLUME", 0)),
        "REJECT_NO_NET_EDGE": int(decisions.get("REJECT_NO_NET_EDGE", 0)),
        "REJECT_GRANULARITY_FRONTIER": int(decisions.get("REJECT_GRANULARITY_FRONTIER", 0)),
        "REJECT_XIXA_NET_TO_WCL_RATIO": int(decisions.get("REJECT_XIXA_NET_TO_WCL_RATIO", 0)),
        "REJECT_XIXA_UNIT_ECONOMICS_HURDLE": int(decisions.get("REJECT_XIXA_UNIT_ECONOMICS_HURDLE", 0)),
        "REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE": int(decisions.get("REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE", 0)),
        "all_decisions": dict(decisions),
    }

    per_symbol_raw = w2.get("perSymbol") or {}
    per_symbol: dict[str, dict[str, Any]] = {}
    for sym in sorted(per_symbol_raw.keys()):
        s = per_symbol_raw[sym] or {}
        per_symbol[sym] = {
            "cycles": int(s.get("cycles", 0)),
            "hard21_eligible_cycles": int(s.get("hard21EligibleCycles", 0)),
            "gross_mid_eur": round(_finite_float(s.get("grossMidEur", 0.0), f"{arm_id}.perSymbol.{sym}.grossMidEur"), 6),
            "spread_cost_eur": round(_finite_float(s.get("spreadCostEur", 0.0), f"{arm_id}.perSymbol.{sym}.spreadCostEur"), 6),
            "commission_eur": round(_finite_float(s.get("commissionEur", 0.0), f"{arm_id}.perSymbol.{sym}.commissionEur"), 6),
            "slippage_eur": round(_finite_float(s.get("slippageEur", 0.0), f"{arm_id}.perSymbol.{sym}.slippageEur"), 6),
            "swap_eur": round(_finite_float(s.get("swapEur", 0.0), f"{arm_id}.perSymbol.{sym}.swapEur"), 6),
            "net_eur": round(_finite_float(s.get("netEur", 0.0), f"{arm_id}.perSymbol.{sym}.netEur"), 6),
            "win_rate": round(float(s["winRate"]), 6) if s.get("winRate") is not None else None,
        }

    return {
        "arm_id": arm_id,
        "role": str(arm_meta["role"]),
        "label": str(arm_meta["label"]),
        "signal_engine_mode": expected_mode,
        "native_reported_signal_engine_mode": reported_mode,
        "native_reported_intraday_arm": reported_intraday_arm,
        "c3_telemetry": {
            "sub_hour_cadence_minutes": sub_hour_cadence_min,
            "symbol_cooldown_minutes": symbol_cooldown_min,
            "cooldown_suppressed_count": cooldown_suppressed_count,
        },
        "intraday_structure_telemetry": exec_auth.get("intradayStructureTelemetry"),
        "native_status": str(ns.get("status") or w2.get("status") or "UNKNOWN"),
        "native_exit_code": int(native_exit_code),
        "oos_rows_seen": oos_rows_seen,
        "equity_daily_rows": equity_days,
        "pnl": {
            "gross_mid_eur": round(gross_mid_eur, 6),
            "eligible_gross_eur": round(eligible_gross_eur, 6),
            "spread_cost_eur": round(spread_cost_eur, 6),
            "commission_eur": round(commission_eur, 6),
            "slippage_eur": round(slippage_eur, 6),
            "swap_eur": round(swap_eur, 6),
            "all_closed_net_eur": round(all_closed_net_eur, 6),
            "eligible_net_eur": round(eligible_net_eur, 6),
            "full_exit_only_net_eur": round(full_exit_only_net_eur, 6),
            "partial_reduction_count": partial_reduction_count,
            "partial_reduction_net_eur": round(partial_reduction_net_eur, 6),
            "reconciliation_delta_eur": round(reconciliation_delta, 10),
        },
        "profit_factor": round(profit_factor, 6),
        "equity": {
            "initial_eur": round(initial_equity_eur, 6),
            "final_balance_eur": round(final_balance_eur, 6),
            "max_close_eur": round(max_close_equity_eur, 6),
            "min_adverse_eur": round(min_adverse_equity_eur, 6),
        },
        "drawdown": {
            "dd_a_pct": dd_a_pct,
            "dd_b_pct": dd_b_pct,
            "dd_a_le_dd_b": dd_a_frac <= dd_b_frac + 1e-9,
            "dd_certified_below_30pct": dd_b_pct < 30.0,
        },
        "hard21": {
            "eligible_weeks": eligible_weeks,
            "weeks_ge_21": weeks_ge_21,
            "zero_cycle_weeks": zero_cycle_weeks,
            "max_cycles_per_week": max_cycles_per_week,
            "min_cycles_per_week": min_cycles_per_week,
            "all_eligible_weeks_ge_21": bool(h21.get("all_eligible_weeks_ge_21", False)),
            "hard21_eligible_cycles": len(hard21_eligible_cycles),
            "economic_eligible_cycles": len(economic_eligible_cycles),
            "partial_reduction_cycles": len(partial_reduction_cycles),
            "total_closed_cycles": len(cycles),
            "forced_trading": forced_cycles,
        },
        "quarters": {
            "economic_eligible": q_economic,
            "hard21_only": q_hard21,
            "all_closed": q_all,
            "q_positive": q_positive,
        },
        "reject_telemetry": reject_telemetry,
        "per_symbol": per_symbol,
        "_economic_eligible_cycles_internal": economic_eligible_cycles,
    }


def evaluate_arm_binary_gate(
    arm: dict[str, Any],
    control: dict[str, Any],
    *,
    q_bh_m3: float,
    p_emp: float,
) -> dict[str, Any]:
    """Strict binary PROMOTE_TO_DEV_NEXT / KILL gate per treatment arm (zero cross-pollination).

    Explicitly enforces:
      - BRUT (gross_mid_eur) > 0.0 (eliminates swap-only illusions!)
      - Real HARD21 progress (strictly on hard21_eligible, ZERO PARTIAL_ACTIVE_REDUCE!)
        immune to 3 * 0 = 0:
        weeks_ge_21 >= 10 OR (control.weeks_ge_21 > 0 AND weeks_ge_21 >= 3 * control.weeks_ge_21),
        AND zero_cycle_weeks <= 10 AND forced_trading == 0.
    """
    c_h21 = control["hard21"]
    a_h21 = arm["hard21"]
    hard21_weeks_progress = (
        a_h21["weeks_ge_21"] >= GATE_MIN_HARD21_WEEKS
        or (c_h21["weeks_ge_21"] > 0 and a_h21["weeks_ge_21"] >= 3 * c_h21["weeks_ge_21"])
    )
    checks = {
        "native_status_evaluated": arm["native_status"] == "EVALUATED",
        "oos_rows_seen_zero": arm["oos_rows_seen"] == 0,
        "gross_mid_gt_0": arm["pnl"]["gross_mid_eur"] > GATE_MIN_GROSS_MID_EUR,
        "all_closed_net_gt_15": arm["pnl"]["all_closed_net_eur"] > GATE_MIN_ALL_CLOSED_NET_EUR,
        "eligible_net_gt_10": arm["pnl"]["eligible_net_eur"] > GATE_MIN_ELIGIBLE_NET_EUR,
        "profit_factor_ge_1_15": arm["profit_factor"] >= GATE_MIN_PROFIT_FACTOR,
        "dd_b_lt_25pct": arm["drawdown"]["dd_b_pct"] < GATE_MAX_DD_B_PCT,
        "dd_a_le_dd_b": bool(arm["drawdown"]["dd_a_le_dd_b"]),
        "q_positive_ge_3_of_4": arm["quarters"]["q_positive"] >= GATE_MIN_POSITIVE_QUARTERS,
        "hard21_weeks_progress": bool(hard21_weeks_progress),
        "hard21_zero_weeks_le_10": a_h21["zero_cycle_weeks"] <= GATE_MAX_ZERO_CYCLE_WEEKS,
        "forced_trading_zero": a_h21["forced_trading"] == 0,
        "p_emp_le_0_05": p_emp <= GATE_MAX_P_EMP,
        "q_bh_m3_le_0_05": q_bh_m3 <= GATE_MAX_Q_BH_M3,
    }
    failed = [k for k, ok in checks.items() if not ok]
    verdict = "PROMOTE_TO_DEV_NEXT" if not failed else "KILL"
    return {
        "verdict": verdict,
        "checks": checks,
        "failed_checks": failed,
    }


def render_markdown_report(report: dict[str, Any]) -> str:
    lines: list[str] = []
    lines.append("# EXP-C3 Native Mxm.Core Trend Cadence Evaluation Report (Dev annual_2024_2025 Only)")
    lines.append("")
    lines.append(
        f"- **Single Economic Authority:** {report['authority']['economic_authority']} "
        f"(Python portfolio simulator used: {report['authority']['python_portfolio_simulator_used']})"
    )
    lines.append(
        f"- **Window:** {report['window']} "
        f"(OOS boundary open < {OOS_BOUNDARY_UTC}, close <= {OOS_BOUNDARY_UTC}, "
        f"oos_rows_seen = {report['oos_rows_seen']}, fail_closed = True)"
    )
    lines.append(f"- **Universe Symbols:** {report['universe']['symbol_count']} ({', '.join(report['universe']['symbols'])})")
    lines.append(f"- **Overall Gate Verdict:** **{report['overall_verdict']}**")
    lines.append(
        f"- **Epistemic Verdict:** **{report['verdict_epistemic']}** "
        f"(Dev-only research; zero OOS certification; zero LIVE/DEMO/Cloud promotion)"
    )
    lines.append(
        f"- **Permutation Config:** block_48h_sign_flip (economic_eligible), n_perm = {report['statistics']['n_perm']}, "
        f"seed = {report['statistics']['seed']}, BH-FDR m = {report['statistics']['bh_fdr_m']}"
    )
    lines.append("")
    lines.append("## 1. Portfolio Comparison (100% Native Mxm.Core / Wave2Eval, 300 EUR)")
    lines.append("")
    lines.append(
        "| Arm | Mode | IntradayArm | Status | Cycles (H21/Econ/Tot) | BRUT (EUR) | Spread | Comm | Slip | Swap | "
        "AllClosed NET | Eligible NET | FullExit NET | Partial (n / EUR) | PF | DD_A% | DD_B% | HARD21 (>=21 / 0-wk / max) | Q+ | p_emp | q_BH(m=3) | Verdict |"
    )
    lines.append(
        "|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|---:|---:|---:|---|"
    )
    for arm_meta in EXP_C3_ARMS:
        aid = arm_meta["arm_id"]
        a = report["arms"][aid]
        p = a["pnl"]
        h = a["hard21"]
        st = a.get("statistics") or {}
        gt = a.get("gate") or {}
        p_str = f"{st['p_emp']:.4f}" if "p_emp" in st else "CTRL"
        q_str = f"{st['q_bh_m3']:.4f}" if "q_bh_m3" in st else "CTRL"
        v_str = gt.get("verdict", "CONTROL")
        lines.append(
            f"| {aid} | {a['signal_engine_mode']} | {a['native_reported_intraday_arm']} | {a['native_status']} | "
            f"{h['hard21_eligible_cycles']}/{h['economic_eligible_cycles']}/{h['total_closed_cycles']} | "
            f"{p['gross_mid_eur']:+.2f} | {p['spread_cost_eur']:.2f} | {p['commission_eur']:.2f} | "
            f"{p['slippage_eur']:.2f} | {p['swap_eur']:+.2f} | {p['all_closed_net_eur']:+.2f} | "
            f"{p['eligible_net_eur']:+.2f} | {p['full_exit_only_net_eur']:+.2f} | "
            f"{p['partial_reduction_count']} / {p['partial_reduction_net_eur']:+.2f} | {a['profit_factor']:.3f} | "
            f"{a['drawdown']['dd_a_pct']:.2f}% | {a['drawdown']['dd_b_pct']:.2f}% | "
            f"{h['weeks_ge_21']}/{h['eligible_weeks']} / {h['zero_cycle_weeks']} / {h['max_cycles_per_week']} | "
            f"{a['quarters']['q_positive']}/4 | {p_str} | {q_str} | **{v_str}** |"
        )

    lines.append("")
    lines.append("## 2. Quarterly Distribution (Economic-Eligible NET EUR)")
    lines.append("")
    lines.append("| Arm | Q1 (24Q4) | Q2 (25Q1) | Q3 (25Q2) | Q4 (25Q3) | Positive Quarters |")
    lines.append("|---|---:|---:|---:|---:|---:|")
    for arm_meta in EXP_C3_ARMS:
        aid = arm_meta["arm_id"]
        q = report["arms"][aid]["quarters"]["economic_eligible"]
        lines.append(
            f"| {aid} | {q['Q1']['net_eur']:+.2f} ({q['Q1']['cycles']}) | "
            f"{q['Q2']['net_eur']:+.2f} ({q['Q2']['cycles']}) | "
            f"{q['Q3']['net_eur']:+.2f} ({q['Q3']['cycles']}) | "
            f"{q['Q4']['net_eur']:+.2f} ({q['Q4']['cycles']}) | "
            f"{report['arms'][aid]['quarters']['q_positive']}/4 |"
        )

    lines.append("")
    lines.append("## 3. Native Decision, Cadence & Cooldown Telemetry")
    lines.append("")
    lines.append("| Arm | ADMIT | Cadence(m) | Cooldown(m) | CooldownSuppressed | SubHourSteps | NOT_EXEC | NO_NET_EDGE | GRANULARITY | XIXA_WCL | XIXA_HURDLE | SPREAD_SPIKE |")
    lines.append("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|")
    for arm_meta in EXP_C3_ARMS:
        aid = arm_meta["arm_id"]
        rt = report["arms"][aid]["reject_telemetry"]
        lines.append(
            f"| {aid} | {rt['ADMIT']} | {rt['subHourCadenceMinutes']} | {rt['symbolCooldownMinutes']} | "
            f"{rt['cooldownSuppressedCount']} | {rt['subHourCadenceSteps']} | {rt['notExecutableUniverseRejects']} | "
            f"{rt['REJECT_NO_NET_EDGE']} | {rt['REJECT_GRANULARITY_FRONTIER']} | "
            f"{rt['REJECT_XIXA_NET_TO_WCL_RATIO']} | {rt['REJECT_XIXA_UNIT_ECONOMICS_HURDLE']} | "
            f"{rt['REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE']} |"
        )

    lines.append("")
    lines.append("## 4. Binary Gate Details per Treatment Arm")
    lines.append("")
    for aid in TREATMENT_ARM_IDS:
        a = report["arms"][aid]
        gt = a["gate"]
        st = a["statistics"]
        lines.append(
            f"- **{aid} ({a['signal_engine_mode']} / {a['native_reported_intraday_arm']}):** "
            f"**{gt['verdict']}** | BRUT={a['pnl']['gross_mid_eur']:+.2f} EUR | "
            f"EligibleNET={a['pnl']['eligible_net_eur']:+.2f} EUR (FullExit={a['pnl']['full_exit_only_net_eur']:+.2f}, "
            f"Partial={a['pnl']['partial_reduction_count']}/{a['pnl']['partial_reduction_net_eur']:+.2f}) | "
            f"p_emp={st['p_emp']:.4f}, p_emp_vs_control={st['p_emp_vs_control']:.4f}, "
            f"q_BH(m=3)={st['q_bh_m3']:.4f} | failed_checks={gt['failed_checks']}"
        )
    lines.append("")
    return "\n".join(lines)


def aggregate_exp_c3_report(
    arm_dirs: dict[str, tuple[Path, Path]],
    output_dir: Path,
    *,
    window: str = DEV_WINDOW,
    n_perm: int = DEFAULT_N_PERM,
    seed: int = DEFAULT_SEED,
    native_exit_codes: dict[str, int] | None = None,
    universe_meta: dict[str, Any] | None = None,
) -> dict[str, Any]:
    """Aggregate the 4 native Wave2Eval arm outputs into strict read-only EXP-C3 report."""
    assert_dev_window(window)
    output_dir.mkdir(parents=True, exist_ok=True)
    exit_codes = native_exit_codes or {}

    extracted: dict[str, dict[str, Any]] = {}
    for arm_meta in EXP_C3_ARMS:
        aid = arm_meta["arm_id"]
        if aid not in arm_dirs:
            raise ValueError(f"Missing arm directories for {aid}")
        out_d, ledgers_d = arm_dirs[aid]
        extracted[aid] = extract_arm_metrics(
            arm_meta,
            out_d,
            ledgers_d,
            native_exit_code=exit_codes.get(aid, 0),
        )

    control = extracted["arm0_control"]
    control_cycles = control["_economic_eligible_cycles_internal"]

    treatment_p_values: list[float] = []
    treatment_stats: dict[str, dict[str, Any]] = {}
    for idx, aid in enumerate(TREATMENT_ARM_IDS):
        t_cycles = extracted[aid]["_economic_eligible_cycles_internal"]
        s_abs = block_48h_sign_flip_p_value(t_cycles, n_perm=n_perm, seed=seed + idx + 1)
        s_diff = block_48h_paired_diff_p_value(t_cycles, control_cycles, n_perm=n_perm, seed=seed + 100 + idx + 1)
        treatment_stats[aid] = {
            **s_abs,
            "n_blocks_48h_union": s_diff["n_blocks_48h_union"],
            "observed_delta_vs_control_eur": s_diff["observed_delta_net_eur"],
            "p_emp_vs_control": s_diff["p_emp_vs_control"],
        }
        treatment_p_values.append(s_abs["p_emp"])

    q_values = benjamini_hochberg(treatment_p_values)
    promoted_arms: list[str] = []
    for aid, q_val in zip(TREATMENT_ARM_IDS, q_values):
        treatment_stats[aid]["q_bh_m3"] = q_val
        extracted[aid]["statistics"] = treatment_stats[aid]
        gate = evaluate_arm_binary_gate(
            extracted[aid],
            control,
            q_bh_m3=q_val,
            p_emp=treatment_stats[aid]["p_emp"],
        )
        extracted[aid]["gate"] = gate
        if gate["verdict"] == "PROMOTE_TO_DEV_NEXT":
            promoted_arms.append(aid)

    control["statistics"] = {
        "role": "control",
        **block_48h_sign_flip_p_value(control_cycles, n_perm=n_perm, seed=seed),
    }
    control["gate"] = {"verdict": "CONTROL", "checks": {}, "failed_checks": []}

    all_symbols: set[str] = set()
    for a in extracted.values():
        a.pop("_economic_eligible_cycles_internal", None)
        all_symbols.update(a.get("per_symbol", {}).keys())

    if universe_meta and isinstance(universe_meta.get("assembledRoster"), list):
        symbols_list = sorted(set(str(s) for s in universe_meta["assembledRoster"]))
    else:
        symbols_list = sorted(all_symbols)

    total_oos = sum(int(a["oos_rows_seen"]) for a in extracted.values())
    if total_oos != 0:
        raise OosBoundaryViolationError(f"MXM_EXP_C3_OOS_ROWS_NONZERO: {total_oos}")

    overall_verdict = "PROMOTE_TO_DEV_NEXT" if promoted_arms else "KILL"
    report: dict[str, Any] = {
        "schema": "mxm.track_c.exp_c3_native_trend_cadence.v1",
        "experiment": "EXP-C3",
        "window": DEV_WINDOW,
        "oos_boundary_utc": OOS_BOUNDARY_UTC,
        "oos_rows_seen": 0,
        "fail_closed": True,
        "verdict_epistemic": "UNDEMONSTRATED",
        "overall_verdict": overall_verdict,
        "promoted_arms": promoted_arms,
        "universe": {
            "symbol_count": len(symbols_list),
            "symbols": symbols_list,
            "supplemental_runs": (universe_meta or {}).get("runs", []),
        },
        "authority": {
            "economic_authority": "Mxm.Core (Wave2Eval C# native)",
            "python_portfolio_simulator_used": False,
            "python_role": "strict_readonly_aggregator_and_statistics_only",
        },
        "statistics": {
            "method": "block_48h_rademacher_sign_flip",
            "series": "economic_eligible_cycles",
            "n_perm": n_perm,
            "seed": seed,
            "bh_fdr_m": len(TREATMENT_ARM_IDS),
            "cross_pollination": False,
        },
        "gate_thresholds": {
            "gross_mid_eur_gt": GATE_MIN_GROSS_MID_EUR,
            "all_closed_net_eur_gt": GATE_MIN_ALL_CLOSED_NET_EUR,
            "eligible_net_eur_gt": GATE_MIN_ELIGIBLE_NET_EUR,
            "profit_factor_ge": GATE_MIN_PROFIT_FACTOR,
            "dd_b_pct_lt": GATE_MAX_DD_B_PCT,
            "q_positive_ge": GATE_MIN_POSITIVE_QUARTERS,
            "hard21_weeks_ge_or_3x_control": GATE_MIN_HARD21_WEEKS,
            "hard21_zero_weeks_le": GATE_MAX_ZERO_CYCLE_WEEKS,
            "forced_trading_eq": 0,
            "p_emp_le": GATE_MAX_P_EMP,
            "q_bh_m3_le": GATE_MAX_Q_BH_M3,
        },
        "arms": extracted,
    }

    json_path = output_dir / "exp_c3_native_trend_cadence_report.json"
    md_path = output_dir / "exp_c3_native_trend_cadence_report.md"
    json_path.write_text(json.dumps(report, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    md_path.write_text(render_markdown_report(report), encoding="utf-8")
    write_sha256sums(output_dir)
    return report


def run_native_arms(
    work_dir: Path,
    output_dir: Path,
    *,
    window: str = DEV_WINDOW,
    n_perm: int = DEFAULT_N_PERM,
    seed: int = DEFAULT_SEED,
) -> dict[str, Any]:
    """Run all 4 EXP-C3 arms sequentially through native Wave2Eval (Mxm.Core) with isolated private ledgers."""
    assert_dev_window(window)
    work_dir = work_dir.resolve()
    output_dir = output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    arms_out_root = output_dir / "arms"
    arms_out_root.mkdir(parents=True, exist_ok=True)
    private_arms_root = work_dir / "exp-c3-private-ledgers"
    private_arms_root.mkdir(mode=0o700, parents=True, exist_ok=True)

    universe_meta: dict[str, Any] | None = None
    supp_manifest_path = work_dir / "plain" / "supplemental-manifest.json"
    if supp_manifest_path.is_file():
        universe_meta = json.loads(supp_manifest_path.read_text(encoding="utf-8"))

    arm_dirs: dict[str, tuple[Path, Path]] = {}
    exit_codes: dict[str, int] = {}

    for idx, arm_meta in enumerate(EXP_C3_ARMS):
        aid = arm_meta["arm_id"]
        mode = arm_meta["signal_engine_mode"]
        arm_out = arms_out_root / aid
        arm_out.mkdir(parents=True, exist_ok=True)
        cmd = [
            sys.executable,
            "-m",
            "research.mxm_wave2_custody_eval",
            "evaluate",
            "--work",
            str(work_dir),
            "--out",
            str(arm_out),
            "--signal-engine-mode",
            mode,
        ]
        if idx > 0:
            cmd.append("--reuse-bars")
        proc = subprocess.run(cmd, check=False)
        exit_codes[aid] = int(proc.returncode)
        # Wave2Eval returns 0 (EVALUATED), 3 (STOPPED_ON_FLOOR_GUARD), or 4 (INACTIVE);
        # any other return code is a hard infrastructure/fail-closed failure.
        if proc.returncode not in (0, 3, 4):
            raise RuntimeError(
                f"MXM_EXP_C3_NATIVE_ARM_FAILED: {aid} ({mode}) exited with code {proc.returncode}"
            )
        src_ledgers = work_dir / "private-ledgers"
        dst_ledgers = private_arms_root / aid
        if dst_ledgers.exists():
            shutil.rmtree(dst_ledgers)
        dst_ledgers.mkdir(mode=0o700, parents=True, exist_ok=True)
        for fname in ("cycles.csv", "equity_daily.csv", "terms.normalized.json"):
            sp = src_ledgers / fname
            if sp.is_file():
                shutil.copyfile(sp, dst_ledgers / fname)
        arm_dirs[aid] = (arm_out, dst_ledgers)

    # Restore eval-out.json to output_dir so the workflow seal step writes into output_dir/sealed
    (work_dir / "eval-out.json").write_text(
        json.dumps({"out": str(output_dir)}, indent=2) + "\n",
        encoding="utf-8",
    )

    return aggregate_exp_c3_report(
        arm_dirs,
        output_dir,
        window=window,
        n_perm=n_perm,
        seed=seed,
        native_exit_codes=exit_codes,
        universe_meta=universe_meta,
    )


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--window", required=True, help="Must be annual_2024_2025 (Dev-only, fail-closed)")
    ap.add_argument("--output-dir", required=True, help="Directory for aggregate EXP-C3 report & SHA256SUMS")
    ap.add_argument("--run-native", action="store_true", help="Invoke native Wave2Eval for all 4 arms")
    ap.add_argument("--work", help="Custody work directory (required with --run-native)")
    ap.add_argument("--arms-root", help="Precomputed arms output dir (aggregate-only mode)")
    ap.add_argument("--ledgers-root", help="Precomputed private ledgers root dir (aggregate-only mode)")
    ap.add_argument("--n-perm", type=int, default=DEFAULT_N_PERM)
    ap.add_argument("--seed", type=int, default=DEFAULT_SEED)
    args = ap.parse_args(argv)

    assert_dev_window(args.window)
    out_dir = Path(args.output_dir)

    if args.run_native:
        if not args.work:
            ap.error("--work is required with --run-native")
        report = run_native_arms(
            Path(args.work),
            out_dir,
            window=args.window,
            n_perm=args.n_perm,
            seed=args.seed,
        )
    else:
        if not args.arms_root or not args.ledgers_root:
            ap.error("--arms-root and --ledgers-root are required when --run-native is not set")
        arms_root = Path(args.arms_root)
        ledgers_root = Path(args.ledgers_root)
        arm_dirs = {
            m["arm_id"]: (arms_root / m["arm_id"], ledgers_root / m["arm_id"])
            for m in EXP_C3_ARMS
        }
        report = aggregate_exp_c3_report(
            arm_dirs,
            out_dir,
            window=args.window,
            n_perm=args.n_perm,
            seed=args.seed,
        )

    print(
        json.dumps(
            {
                "experiment": report["experiment"],
                "window": report["window"],
                "universe_symbols": report["universe"]["symbol_count"],
                "overall_verdict": report["overall_verdict"],
                "promoted_arms": report["promoted_arms"],
                "verdict_epistemic": report["verdict_epistemic"],
                "oos_rows_seen": report["oos_rows_seen"],
                "python_portfolio_simulator_used": report["authority"]["python_portfolio_simulator_used"],
            },
            indent=2,
        )
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
