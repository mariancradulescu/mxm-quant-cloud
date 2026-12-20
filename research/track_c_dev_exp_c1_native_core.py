#!/usr/bin/env python3
"""
EXP-C1 Dev-Only Strict Read-Only Aggregator & Native Orchestrator (Mxm.Core).

Single Economic Authority:
  - Mxm.Core (Wave2Eval native C#) is the SOLE economic authority for order
    execution, live FX conversion, contractual costs, swap, slippage, equity,
    dual continuous drawdown (DD_A <= DD_B), and HARD21.
  - ZERO Python portfolio simulation is performed in this module.
  - Strictly Dev-only: window == "annual_2024_2025" (< 2025-10-01T00:00:00Z),
    oos_rows_seen == 0, fail-closed on any OOS timestamp or parity violation.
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

EXP_C1_ARMS: tuple[dict[str, str], ...] = (
    {
        "arm_id": "arm0_control",
        "role": "control",
        "signal_engine_mode": "CompactAlpha",
        "macro_micro_arm": "Arm0ControlCompactAlpha",
        "label": "Arm 0 Control (CompactAlpha)",
    },
    {
        "arm_id": "arm1_macro_dir",
        "role": "treatment",
        "signal_engine_mode": "MacroMicroArm1MacroDir",
        "macro_micro_arm": "Arm1MacroDir",
        "label": "Arm 1 (MacroMicroArm1MacroDir)",
    },
    {
        "arm_id": "arm2_rv_ratio",
        "role": "treatment",
        "signal_engine_mode": "MacroMicroArm2RvRatio",
        "macro_micro_arm": "Arm2RvM5H1Ratio",
        "label": "Arm 2 (MacroMicroArm2RvRatio)",
    },
    {
        "arm_id": "arm3_combined",
        "role": "treatment",
        "signal_engine_mode": "MacroMicroArm3Combined",
        "macro_micro_arm": "Arm3Combined",
        "label": "Arm 3 (MacroMicroArm3Combined)",
    },
)

TREATMENT_ARM_IDS: tuple[str, ...] = (
    "arm1_macro_dir",
    "arm2_rv_ratio",
    "arm3_combined",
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

# Binary gate thresholds (strict)
GATE_MIN_ALL_CLOSED_NET_EUR = 15.0
GATE_MIN_ELIGIBLE_NET_EUR = 10.0
GATE_MIN_PROFIT_FACTOR = 1.15
GATE_MAX_DD_B_PCT = 25.0
GATE_MIN_POSITIVE_QUARTERS = 3
GATE_MAX_Q_BH_M3 = 0.05
GATE_MAX_P_EMP = 0.05


class OosBoundaryViolationError(RuntimeError):
    """Raised fail-closed whenever OOS data or non-Dev window is encountered."""


class NativeParityError(RuntimeError):
    """Raised fail-closed whenever native Mxm.Core invariants are violated."""


def validate_dev_window(window: str) -> None:
    if window != DEV_WINDOW:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_DEV_ONLY_VIOLATION: expected window={DEV_WINDOW!r}, got {window!r}"
        )


def _finite_float(val: Any, field_name: str) -> float:
    if val is None or isinstance(val, bool):
        raise NativeParityError(f"Non-numeric field {field_name!r}: {val!r}")
    try:
        out = float(val)
    except (TypeError, ValueError) as exc:
        raise NativeParityError(f"Invalid float for {field_name!r}: {val!r}") from exc
    if not math.isfinite(out):
        raise NativeParityError(f"Non-finite float for {field_name!r}: {val!r}")
    return out


def parse_utc_timestamp_ms(raw: Any, field_name: str, *, allow_date_only: bool = False) -> int:
    if not isinstance(raw, str):
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: {field_name} is not a string ({raw!r})"
        )
    s = raw.strip()
    if not s or s.lower() in ("nan", "none", "null"):
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: empty/NaN {field_name} ({raw!r})"
        )
    if allow_date_only and len(s) == 10 and s[4] == "-" and s[7] == "-":
        try:
            dt = datetime.strptime(s, "%Y-%m-%d").replace(tzinfo=timezone.utc)
        except ValueError as exc:
            raise OosBoundaryViolationError(
                f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: bad date {field_name}={s!r}"
            ) from exc
        return int(dt.timestamp() * 1000)
    if s.endswith("Z"):
        iso = s[:-1] + "+00:00"
    elif s.endswith("+00:00") or s.endswith("-00:00"):
        iso = s
    else:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: missing UTC offset in {field_name}={s!r}"
        )
    try:
        dt = datetime.fromisoformat(iso)
    except ValueError as exc:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: unparseable {field_name}={s!r}"
        ) from exc
    if dt.tzinfo is None:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: naive datetime in {field_name}={s!r}"
        )
    return int(round(dt.astimezone(timezone.utc).timestamp() * 1000))


def _parse_strict_int_ms(raw: Any, field_name: str) -> int:
    if raw is None or isinstance(raw, bool):
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: missing integer ms in {field_name}={raw!r}"
        )
    s = str(raw).strip()
    if not s or s.lower() in ("nan", "none", "null"):
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: invalid integer ms in {field_name}={raw!r}"
        )
    try:
        val = int(s)
    except ValueError as exc:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_INVALID_TIMESTAMP: non-int ms in {field_name}={raw!r}"
        ) from exc
    return val


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_sha256sums(root: Path) -> Path:
    sums_path = root / "SHA256SUMS"
    entries: list[str] = []
    for p in sorted(root.rglob("*")):
        if not p.is_file():
            continue
        if p == sums_path:
            continue
        rel = p.relative_to(root).as_posix()
        entries.append(f"{sha256_file(p)}  ./{rel}")
    sums_path.write_text("\n".join(entries) + ("\n" if entries else ""), encoding="utf-8")
    return sums_path


def _quarter_for_ms(ts_ms: int) -> str:
    for q_name, start_ms, end_ms in DEV_QUARTERS:
        if start_ms <= ts_ms < end_ms:
            return q_name
    raise OosBoundaryViolationError(
        f"MXM_EXP_C1_OOS_OUT_OF_DEV_QUARTERS: timestamp_ms={ts_ms} outside [2024-10-01, 2025-10-01)"
    )


def _check_json_oos_bounds(arm_id: str, w2: dict[str, Any], ns: dict[str, Any]) -> None:
    # Open/start timestamps: strictly < boundary.
    for key in ("firstBarUtc", "tradeFromUtc"):
        v = ns.get(key)
        if v is not None:
            ms = parse_utc_timestamp_ms(v, f"{arm_id}.native_summary.{key}")
            if ms >= OOS_BOUNDARY_MS:
                raise OosBoundaryViolationError(
                    f"MXM_EXP_C1_OOS_BOUNDARY_VIOLATION: {arm_id}.native_summary.{key}={v!r} >= {OOS_BOUNDARY_UTC}"
                )
    # lastBarUtc is a CLOSE timestamp in Wave2Eval (Program.cs: Iso(h1.Max(b => b.OpenMs) + Hour)):
    # the last Dev H1 bar [2025-09-30T23:00Z, 2025-10-01T00:00Z) closes exactly at the boundary -> accept <=, reject >.
    v = ns.get("lastBarUtc")
    if v is not None:
        ms = parse_utc_timestamp_ms(v, f"{arm_id}.native_summary.lastBarUtc")
        if ms > OOS_BOUNDARY_MS:
            raise OosBoundaryViolationError(
                f"MXM_EXP_C1_OOS_BOUNDARY_VIOLATION: {arm_id}.native_summary.lastBarUtc={v!r} > {OOS_BOUNDARY_UTC}"
            )
    end_v = ns.get("endUtc")
    if end_v is not None:
        ms = parse_utc_timestamp_ms(end_v, f"{arm_id}.native_summary.endUtc")
        if ms > OOS_BOUNDARY_MS:
            raise OosBoundaryViolationError(
                f"MXM_EXP_C1_OOS_BOUNDARY_VIOLATION: {arm_id}.native_summary.endUtc={end_v!r} > {OOS_BOUNDARY_UTC}"
            )
    ew = (w2.get("hard21") or {}).get("eligibleWindowUtc")
    if isinstance(ew, list) and len(ew) == 2:
        s_ms = parse_utc_timestamp_ms(ew[0], f"{arm_id}.hard21.eligibleWindowUtc[0]")
        e_ms = parse_utc_timestamp_ms(ew[1], f"{arm_id}.hard21.eligibleWindowUtc[1]")
        if s_ms >= OOS_BOUNDARY_MS or e_ms > OOS_BOUNDARY_MS:
            raise OosBoundaryViolationError(
                f"MXM_EXP_C1_OOS_BOUNDARY_VIOLATION: {arm_id}.hard21.eligibleWindowUtc={ew!r} crosses {OOS_BOUNDARY_UTC}"
            )


def load_and_validate_cycles_csv(cycles_path: Path, arm_id: str) -> tuple[list[dict[str, Any]], int]:
    if not cycles_path.is_file():
        raise FileNotFoundError(f"Missing native cycles.csv for {arm_id}: {cycles_path}")
    rows: list[dict[str, Any]] = []
    oos_rows = 0
    with cycles_path.open("r", newline="", encoding="utf-8") as f:
        reader = csv.DictReader(f)
        for idx, raw in enumerate(reader, start=1):
            entry_utc_ms = parse_utc_timestamp_ms(raw.get("entry_utc"), f"{arm_id}.cycles[{idx}].entry_utc")
            exit_utc_ms = parse_utc_timestamp_ms(raw.get("exit_utc"), f"{arm_id}.cycles[{idx}].exit_utc")
            entry_ms = _parse_strict_int_ms(raw.get("entry_ms"), f"{arm_id}.cycles[{idx}].entry_ms")
            exit_ms = _parse_strict_int_ms(raw.get("exit_ms"), f"{arm_id}.cycles[{idx}].exit_ms")
            if (
                # Entries strictly < boundary; exits are bar-CLOSE times (Close(..., c / OpenMs+M5 / OpenMs+Hour))
                # and END_OF_WINDOW may legitimately exit exactly at endUtc == boundary -> accept <=, reject >.
                entry_utc_ms >= OOS_BOUNDARY_MS
                or entry_ms >= OOS_BOUNDARY_MS
                or exit_utc_ms > OOS_BOUNDARY_MS
                or exit_ms > OOS_BOUNDARY_MS
                or entry_utc_ms != entry_ms
                or exit_utc_ms != exit_ms
            ):
                oos_rows += 1
                raise OosBoundaryViolationError(
                    f"MXM_EXP_C1_OOS_ROW_IN_CYCLES: {arm_id} row {idx} "
                    f"(entry_utc={raw.get('entry_utc')!r}, exit_utc={raw.get('exit_utc')!r}, "
                    f"entry_ms={entry_ms}, exit_ms={exit_ms}) outside Dev [entry < , exit <=] {OOS_BOUNDARY_UTC} or utc/ms mismatch"
                )
            net_eur = _finite_float(raw.get("net_eur"), f"{arm_id}.cycles[{idx}].net_eur")
            gross_mid_eur = _finite_float(raw.get("gross_mid_eur"), f"{arm_id}.cycles[{idx}].gross_mid_eur")
            spread_cost_eur = _finite_float(raw.get("spread_cost_eur"), f"{arm_id}.cycles[{idx}].spread_cost_eur")
            commission_eur = _finite_float(raw.get("commission_eur"), f"{arm_id}.cycles[{idx}].commission_eur")
            swap_eur = _finite_float(raw.get("swap_eur"), f"{arm_id}.cycles[{idx}].swap_eur")
            slippage_eur = _finite_float(raw.get("slippage_eur"), f"{arm_id}.cycles[{idx}].slippage_eur")
            exit_reason = str(raw.get("exit_reason") or "").strip()
            h21_flag = str(raw.get("hard21_eligible") or "0").strip()
            rows.append(
                {
                    "id": str(raw.get("id") or ""),
                    "symbol": str(raw.get("symbol") or ""),
                    "horizon": int(raw.get("horizon") or 0),
                    "direction": int(raw.get("direction") or 0),
                    "entry_ms": entry_ms,
                    "exit_ms": exit_ms,
                    "exit_reason": exit_reason,
                    "gross_mid_eur": gross_mid_eur,
                    "spread_cost_eur": spread_cost_eur,
                    "commission_eur": commission_eur,
                    "swap_eur": swap_eur,
                    "slippage_eur": slippage_eur,
                    "net_eur": net_eur,
                    "hard21_eligible": h21_flag == "1",
                    "quarter": _quarter_for_ms(exit_ms - 1 if exit_ms == OOS_BOUNDARY_MS else exit_ms),
                }
            )
    return rows, oos_rows


def load_and_validate_equity_csv(equity_path: Path, arm_id: str) -> tuple[int, int]:
    if not equity_path.is_file():
        raise FileNotFoundError(f"Missing native equity_daily.csv for {arm_id}: {equity_path}")
    count = 0
    oos_rows = 0
    pending_boundary_row: int | None = None
    with equity_path.open("r", newline="", encoding="utf-8") as f:
        reader = csv.DictReader(f)
        for idx, raw in enumerate(reader, start=1):
            day_ms = parse_utc_timestamp_ms(
                raw.get("day_utc"), f"{arm_id}.equity_daily[{idx}].day_utc", allow_date_only=True
            )
            # Wave2Eval MarkEquity(c) runs for M5 closes c <= endMs (ProcessM5Window toInclusive=min(endMs, ...)),
            # so the final close mark at exactly 2025-10-01T00:00Z can create a terminal day_utc=2025-10-01 row.
            # Fail-closed: any day > 2025-10-01, or a 2025-10-01 row that is not the single terminal row, is OOS.
            if day_ms == OOS_BOUNDARY_MS and pending_boundary_row is None:
                pending_boundary_row = idx
            elif day_ms >= OOS_BOUNDARY_MS or pending_boundary_row is not None:
                oos_rows += 1
                raise OosBoundaryViolationError(
                    f"MXM_EXP_C1_OOS_ROW_IN_EQUITY: {arm_id} row {idx} day_utc={raw.get('day_utc')!r} >= 2025-10-01"
                )
            _finite_float(raw.get("equity_close_eur"), f"{arm_id}.equity_daily[{idx}].equity_close_eur")
            _finite_float(raw.get("equity_adverse_min_eur"), f"{arm_id}.equity_daily[{idx}].equity_adverse_min_eur")
            count += 1
    return count, oos_rows


def benjamini_hochberg(p_values: dict[str, float]) -> dict[str, float]:
    """Exact step-up Benjamini-Hochberg FDR adjustment (zero cross-pollination)."""
    m = len(p_values)
    if m == 0:
        return {}
    ordered = sorted(p_values.items(), key=lambda kv: (kv[1], kv[0]))
    raw_q: list[tuple[str, float]] = []
    for rank, (k, p) in enumerate(ordered, start=1):
        p_clamped = min(1.0, max(0.0, float(p)))
        raw_q.append((k, min(1.0, (m / rank) * p_clamped)))
    out: dict[str, float] = {}
    running_min = 1.0
    for k, q in reversed(raw_q):
        running_min = min(running_min, q)
        out[k] = round(running_min, 8)
    return out


def compute_block48h_signflip_p_emp(
    eligible_cycles: list[dict[str, Any]],
    *,
    n_perm: int = 1000,
    seed: int = 20261220,
) -> dict[str, Any]:
    """One-sided block-48h Rademacher sign-flip permutation test on native Mxm.Core eligible cycles."""
    if n_perm < 100:
        raise ValueError(f"n_perm must be >= 100, got {n_perm}")
    if not eligible_cycles:
        return {
            "eligible_cycles": 0,
            "n_blocks_48h": 0,
            "observed_net_eur": 0.0,
            "n_perm": n_perm,
            "ge_count": n_perm,
            "p_emp": 1.0,
        }
    blocks: dict[int, float] = {}
    for c in eligible_cycles:
        bid = int(c["exit_ms"]) // BLOCK_48H_MS
        blocks[bid] = blocks.get(bid, 0.0) + float(c["net_eur"])
    vals = [blocks[k] for k in sorted(blocks.keys())]
    obs = sum(vals)
    rng = random.Random(seed)
    ge = 0
    for _ in range(n_perm):
        s = 0.0
        for v in vals:
            s += v if rng.random() < 0.5 else -v
        if s >= obs - 1e-12:
            ge += 1
    p_emp = (ge + 1) / (n_perm + 1)
    return {
        "eligible_cycles": len(eligible_cycles),
        "n_blocks_48h": len(vals),
        "observed_net_eur": round(obs, 6),
        "n_perm": n_perm,
        "ge_count": ge,
        "p_emp": round(p_emp, 8),
    }


def compute_paired_block48h_vs_control(
    treat_cycles: list[dict[str, Any]],
    ctrl_cycles: list[dict[str, Any]],
    *,
    n_perm: int = 1000,
    seed: int = 20261220,
) -> dict[str, Any]:
    """One-sided paired 48h calendar-block sign-flip test of (treatment - control) net EUR."""
    if n_perm < 100:
        raise ValueError(f"n_perm must be >= 100, got {n_perm}")
    t_blocks: dict[int, float] = {}
    for c in treat_cycles:
        bid = int(c["exit_ms"]) // BLOCK_48H_MS
        t_blocks[bid] = t_blocks.get(bid, 0.0) + float(c["net_eur"])
    c_blocks: dict[int, float] = {}
    for c in ctrl_cycles:
        bid = int(c["exit_ms"]) // BLOCK_48H_MS
        c_blocks[bid] = c_blocks.get(bid, 0.0) + float(c["net_eur"])
    all_bids = sorted(set(t_blocks.keys()) | set(c_blocks.keys()))
    if not all_bids or not treat_cycles:
        return {
            "n_blocks_48h_union": len(all_bids),
            "observed_delta_net_eur": round(sum(t_blocks.values()) - sum(c_blocks.values()), 6),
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
    arm_meta: dict[str, str],
    arm_out_dir: Path,
    arm_ledgers_dir: Path,
    *,
    native_exit_code: int = 0,
) -> dict[str, Any]:
    """Read-only extraction of authoritative Mxm.Core metrics from Wave2Eval outputs."""
    arm_id = arm_meta["arm_id"]
    expected_mode = arm_meta["signal_engine_mode"]
    expected_macro_micro_arm = arm_meta["macro_micro_arm"]
    w2_path = arm_out_dir / "wave2_custody_evaluation.json"
    ns_path = arm_out_dir / "native_summary.json"
    if not w2_path.is_file():
        raise FileNotFoundError(f"Missing wave2_custody_evaluation.json for {arm_id}: {w2_path}")
    if not ns_path.is_file():
        raise FileNotFoundError(f"Missing native_summary.json for {arm_id}: {ns_path}")

    w2 = json.loads(w2_path.read_text(encoding="utf-8"))
    ns = json.loads(ns_path.read_text(encoding="utf-8"))
    _check_json_oos_bounds(arm_id, w2, ns)

    # R1-M2 (fail-closed): both signalEngineMode and macroMicroArm must be present, non-empty strings
    # matching the expected arm identity; missing / None / mismatched values fail closed.
    exec_auth = ns.get("trackAPrA2ExecutiveAuthority")
    if not isinstance(exec_auth, dict):
        raise NativeParityError(
            f"MXM_EXP_C1_EXECUTIVE_AUTHORITY_MISSING: {arm_id} missing trackAPrA2ExecutiveAuthority in native_summary.json"
        )
    reported_mode = exec_auth.get("signalEngineMode")
    if not isinstance(reported_mode, str) or not reported_mode.strip() or reported_mode != expected_mode:
        raise NativeParityError(
            f"MXM_EXP_C1_SIGNAL_MODE_MISMATCH: {arm_id} expected signalEngineMode={expected_mode!r}, "
            f"native_summary reported {reported_mode!r}"
        )
    reported_arm = exec_auth.get("macroMicroArm")
    if not isinstance(reported_arm, str) or not reported_arm.strip() or reported_arm != expected_macro_micro_arm:
        raise NativeParityError(
            f"MXM_EXP_C1_MACRO_MICRO_ARM_MISMATCH: {arm_id} expected macroMicroArm={expected_macro_micro_arm!r}, "
            f"native_summary reported {reported_arm!r}"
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
    if reconciliation_delta > 1e-3:
        raise NativeParityError(
            f"MXM_EXP_C1_PNL_RECONCILIATION_VIOLATION: {arm_id} "
            f"BRUT-spread-comm-slip+swap={reconciled_net:.6f} vs netEur={all_closed_net_eur:.6f}"
        )

    csf = ns.get("cleanSlateFitness") or w2.get("cleanSlateFitness") or {}
    eligible_net_eur = _finite_float(csf.get("eligibleNetProfitEur", 0.0), f"{arm_id}.eligibleNetProfitEur")

    # R1-m1 (fail-closed): cross-reconcile cycles.csv net_eur sums against native JSON totals (1e-3 EUR tolerance).
    cycles_all_closed_net_eur = sum(float(c["net_eur"]) for c in cycles)
    all_closed_csv_delta = abs(cycles_all_closed_net_eur - all_closed_net_eur)
    if all_closed_csv_delta > 1e-3:
        raise NativeParityError(
            f"MXM_EXP_C1_CYCLES_CSV_ALL_CLOSED_NET_MISMATCH: {arm_id} "
            f"sum(cycles.csv net_eur)={cycles_all_closed_net_eur:.6f} vs "
            f"json all_closed_net_eur={all_closed_net_eur:.6f} (delta={all_closed_csv_delta:.6f})"
        )
    cycles_eligible_net_eur = sum(float(c["net_eur"]) for c in cycles if c["hard21_eligible"])
    eligible_csv_delta = abs(cycles_eligible_net_eur - eligible_net_eur)
    if eligible_csv_delta > 1e-3:
        raise NativeParityError(
            f"MXM_EXP_C1_CYCLES_CSV_ELIGIBLE_NET_MISMATCH: {arm_id} "
            f"sum(cycles.csv eligible net_eur)={cycles_eligible_net_eur:.6f} vs "
            f"json eligible_net_eur={eligible_net_eur:.6f} (delta={eligible_csv_delta:.6f})"
        )
    raw_pf = csf.get("profitFactor")
    profit_factor = 0.0 if raw_pf is None else _finite_float(raw_pf, f"{arm_id}.profitFactor")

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
        raise NativeParityError(f"MXM_EXP_C1_DD_NEGATIVE: {arm_id} dd_a={dd_a_frac}, dd_b={dd_b_frac}")
    if dd_a_frac > dd_b_frac + 1e-9:
        raise NativeParityError(
            f"MXM_EXP_C1_DD_INVARIANT_VIOLATION: {arm_id} DD_A={dd_a_frac:.8f} > DD_B={dd_b_frac:.8f}"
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
    eligible_cycles = [c for c in cycles if c["hard21_eligible"]]

    q_eligible: dict[str, dict[str, Any]] = {q: {"cycles": 0, "net_eur": 0.0} for q, _, _ in DEV_QUARTERS}
    q_all: dict[str, dict[str, Any]] = {q: {"cycles": 0, "net_eur": 0.0} for q, _, _ in DEV_QUARTERS}
    for c in cycles:
        q = c["quarter"]
        q_all[q]["cycles"] += 1
        q_all[q]["net_eur"] += c["net_eur"]
        if c["hard21_eligible"]:
            q_eligible[q]["cycles"] += 1
            q_eligible[q]["net_eur"] += c["net_eur"]
    for q in q_eligible:
        q_eligible[q]["net_eur"] = round(q_eligible[q]["net_eur"], 6)
        q_all[q]["net_eur"] = round(q_all[q]["net_eur"], 6)
    q_positive = sum(1 for q in q_eligible if q_eligible[q]["net_eur"] > 0.0)

    decisions = w2.get("decisions") or ns.get("decisions") or {}
    reject_telemetry = {
        "notExecutableUniverseRejects": int(exec_auth.get("notExecutableUniverseRejects", 0)),
        "executiveDecisionSets": int(exec_auth.get("decisionSets", 0)),
        "executiveAdmittedSignals": int(exec_auth.get("admittedSignals", 0)),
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
        "role": arm_meta["role"],
        "label": arm_meta["label"],
        "signal_engine_mode": expected_mode,
        "native_reported_signal_engine_mode": reported_mode,
        "native_reported_macro_micro_arm": reported_arm,
        "native_status": str(ns.get("status") or w2.get("status") or "UNKNOWN"),
        "native_exit_code": int(native_exit_code),
        "oos_rows_seen": oos_rows_seen,
        "equity_daily_rows": equity_days,
        "pnl": {
            "gross_mid_eur": round(gross_mid_eur, 6),
            "spread_cost_eur": round(spread_cost_eur, 6),
            "commission_eur": round(commission_eur, 6),
            "slippage_eur": round(slippage_eur, 6),
            "swap_eur": round(swap_eur, 6),
            "all_closed_net_eur": round(all_closed_net_eur, 6),
            "eligible_net_eur": round(eligible_net_eur, 6),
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
            "eligible_closed_cycles": len(eligible_cycles),
            "total_closed_cycles": len(cycles),
            "forced_trading": forced_cycles,
        },
        "quarters": {
            "eligible": q_eligible,
            "all_closed": q_all,
            "q_positive": q_positive,
        },
        "reject_telemetry": reject_telemetry,
        "per_symbol": per_symbol,
        "_eligible_cycles_internal": eligible_cycles,
    }


def evaluate_arm_binary_gate(
    arm: dict[str, Any],
    control: dict[str, Any],
    *,
    q_bh_m3: float,
    p_emp: float,
) -> dict[str, Any]:
    """Strict binary PROMOTE / KILL gate per treatment arm (zero cross-pollination)."""
    c_h21 = control["hard21"]
    a_h21 = arm["hard21"]
    hard21_progress = (
        (a_h21["weeks_ge_21"] > c_h21["weeks_ge_21"])
        or (
            a_h21["weeks_ge_21"] == c_h21["weeks_ge_21"]
            and a_h21["zero_cycle_weeks"] < c_h21["zero_cycle_weeks"]
            and a_h21["eligible_closed_cycles"] > c_h21["eligible_closed_cycles"]
        )
    )
    checks = {
        "native_status_evaluated": arm["native_status"] == "EVALUATED",
        "oos_rows_seen_zero": arm["oos_rows_seen"] == 0,
        "all_closed_net_gt_15": arm["pnl"]["all_closed_net_eur"] > GATE_MIN_ALL_CLOSED_NET_EUR,
        "eligible_net_gt_10": arm["pnl"]["eligible_net_eur"] > GATE_MIN_ELIGIBLE_NET_EUR,
        "profit_factor_ge_1_15": arm["profit_factor"] >= GATE_MIN_PROFIT_FACTOR,
        "dd_b_lt_25pct": arm["drawdown"]["dd_b_pct"] < GATE_MAX_DD_B_PCT,
        "dd_a_le_dd_b": bool(arm["drawdown"]["dd_a_le_dd_b"]),
        "q_positive_ge_3_of_4": arm["quarters"]["q_positive"] >= GATE_MIN_POSITIVE_QUARTERS,
        "hard21_progress_vs_control": bool(hard21_progress),
        "forced_trading_zero": a_h21["forced_trading"] == 0,
        "p_emp_le_0_05": p_emp <= GATE_MAX_P_EMP,
        "q_bh_m3_le_0_05": q_bh_m3 <= GATE_MAX_Q_BH_M3,
    }
    failed = [k for k, ok in checks.items() if not ok]
    verdict = "PROMOTE" if not failed else "KILL"
    return {
        "verdict": verdict,
        "checks": checks,
        "failed_checks": failed,
    }


def render_markdown_report(report: dict[str, Any]) -> str:
    lines: list[str] = []
    lines.append("# EXP-C1 Native Mxm.Core Evaluation Report (Dev annual_2024_2025 Only)")
    lines.append("")
    lines.append(
        f"- **Single Economic Authority:** {report['authority']['economic_authority']} "
        f"(Python portfolio simulator used: {report['authority']['python_portfolio_simulator_used']})"
    )
    lines.append(
        f"- **Window:** {report['window']} "
        f"(OOS boundary < {OOS_BOUNDARY_UTC}, oos_rows_seen = {report['oos_rows_seen']}, fail_closed = True)"
    )
    lines.append(f"- **Overall Gate Verdict:** **{report['overall_verdict']}**")
    lines.append(
        f"- **Epistemic Verdict:** **{report['verdict_epistemic']}** "
        f"(Dev-only research; zero OOS certification; zero LIVE/DEMO/Cloud promotion)"
    )
    lines.append(
        f"- **Permutation Config:** block_48h_sign_flip, n_perm = {report['statistics']['n_perm']}, "
        f"seed = {report['statistics']['seed']}, BH-FDR m = {report['statistics']['bh_fdr_m']}"
    )
    lines.append("")
    lines.append("## 1. Portfolio Comparison (100% Native Mxm.Core / Wave2Eval, 300 EUR)")
    lines.append("")
    lines.append(
        "| Arm | Mode | Status | Cycles (Elig/Tot) | BRUT (EUR) | Spread | Comm | Slip | Swap | "
        "AllClosed NET | Eligible NET | PF | DD_A% | DD_B% | HARD21 (>=21 / 0-wk / max) | Q+ | p_emp | q_BH(m=3) | Verdict |"
    )
    lines.append(
        "|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|"
    )
    for arm_meta in EXP_C1_ARMS:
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
            f"| {aid} | {a['signal_engine_mode']} | {a['native_status']} | "
            f"{h['eligible_closed_cycles']}/{h['total_closed_cycles']} | "
            f"{p['gross_mid_eur']:+.2f} | {p['spread_cost_eur']:.2f} | {p['commission_eur']:.2f} | "
            f"{p['slippage_eur']:.2f} | {p['swap_eur']:+.2f} | {p['all_closed_net_eur']:+.2f} | "
            f"{p['eligible_net_eur']:+.2f} | {a['profit_factor']:.3f} | "
            f"{a['drawdown']['dd_a_pct']:.2f}% | {a['drawdown']['dd_b_pct']:.2f}% | "
            f"{h['weeks_ge_21']}/{h['eligible_weeks']} ({h['zero_cycle_weeks']} zero, max {h['max_cycles_per_week']}) | "
            f"{a['quarters']['q_positive']}/4 | {p_str} | {q_str} | **{v_str}** |"
        )
    lines.append("")
    lines.append("## 2. Quarterly Eligible NET Breakdown (EUR)")
    lines.append("")
    lines.append("| Arm | Q1 (2024Q4) | Q2 (2025Q1) | Q3 (2025Q2) | Q4 (2025Q3) | Q+ |")
    lines.append("|---|---:|---:|---:|---:|---:|")
    for arm_meta in EXP_C1_ARMS:
        aid = arm_meta["arm_id"]
        qe = report["arms"][aid]["quarters"]["eligible"]
        qp = report["arms"][aid]["quarters"]["q_positive"]
        lines.append(
            f"| {aid} | {qe['Q1']['net_eur']:+.2f} ({qe['Q1']['cycles']}) | "
            f"{qe['Q2']['net_eur']:+.2f} ({qe['Q2']['cycles']}) | "
            f"{qe['Q3']['net_eur']:+.2f} ({qe['Q3']['cycles']}) | "
            f"{qe['Q4']['net_eur']:+.2f} ({qe['Q4']['cycles']}) | {qp}/4 |"
        )
    lines.append("")
    lines.append("## 3. Native Rejection Telemetry & Paired Control Delta")
    lines.append("")
    lines.append(
        "| Arm | ADMIT | ADMIT_MIN_VOL | NotExecUniv | REJECT_NO_NET_EDGE | "
        "REJECT_GRANULARITY | Delta vs Ctrl (EUR) | p_emp_vs_ctrl | q_BH_vs_ctrl |"
    )
    lines.append("|---|---:|---:|---:|---:|---:|---:|---:|---:|")
    for arm_meta in EXP_C1_ARMS:
        aid = arm_meta["arm_id"]
        rt = report["arms"][aid]["reject_telemetry"]
        st = report["arms"][aid].get("statistics") or {}
        d_str = f"{st['observed_delta_net_eur']:+.2f}" if "observed_delta_net_eur" in st else "0.00"
        pc_str = f"{st['p_emp_vs_control']:.4f}" if "p_emp_vs_control" in st else "CTRL"
        qc_str = f"{st['q_bh_vs_control_m3']:.4f}" if "q_bh_vs_control_m3" in st else "CTRL"
        lines.append(
            f"| {aid} | {rt['ADMIT']} | {rt['ADMIT_BREAKER_MIN_VOLUME']} | "
            f"{rt['notExecutableUniverseRejects']} | {rt['REJECT_NO_NET_EDGE']} | "
            f"{rt['REJECT_GRANULARITY_FRONTIER']} | {d_str} | {pc_str} | {qc_str} |"
        )
    lines.append("")
    lines.append("## 4. Binary Gate Audit per Treatment Arm")
    lines.append("")
    for aid in TREATMENT_ARM_IDS:
        g = report["arms"][aid]["gate"]
        failed = ", ".join(g["failed_checks"]) if g["failed_checks"] else "NONE"
        lines.append(f"- **{aid} -> {g['verdict']}** (failed checks: {failed})")
    lines.append("")
    return "\n".join(lines) + "\n"


def aggregate_exp_c1(
    *,
    window: str,
    arm_inputs: dict[str, dict[str, Any]],
    output_dir: Path,
    n_perm: int = 1000,
    seed: int = 20261220,
) -> dict[str, Any]:
    """Read-only aggregation of all 4 native Wave2Eval arms + BH-FDR (m=3) + binary gate + SHA256SUMS."""
    validate_dev_window(window)
    output_dir.mkdir(parents=True, exist_ok=True)

    arms_data: dict[str, dict[str, Any]] = {}
    total_oos_rows = 0
    for arm_meta in EXP_C1_ARMS:
        aid = arm_meta["arm_id"]
        if aid not in arm_inputs:
            raise KeyError(f"Missing arm_inputs entry for {aid}")
        inp = arm_inputs[aid]
        extracted = extract_arm_metrics(
            arm_meta,
            Path(inp["out_dir"]),
            Path(inp["ledgers_dir"]),
            native_exit_code=int(inp.get("native_exit_code", 0)),
        )
        total_oos_rows += extracted["oos_rows_seen"]
        arms_data[aid] = extracted

    if total_oos_rows != 0:
        raise OosBoundaryViolationError(
            f"MXM_EXP_C1_OOS_ROWS_NONZERO: total_oos_rows={total_oos_rows}"
        )

    ctrl = arms_data["arm0_control"]
    ctrl_cycles = ctrl["_eligible_cycles_internal"]

    p_self_map: dict[str, float] = {}
    p_vs_ctrl_map: dict[str, float] = {}
    raw_stats: dict[str, dict[str, Any]] = {}
    for idx, aid in enumerate(TREATMENT_ARM_IDS, start=1):
        treat_cycles = arms_data[aid]["_eligible_cycles_internal"]
        s_self = compute_block48h_signflip_p_emp(treat_cycles, n_perm=n_perm, seed=seed + idx * 1009)
        s_ctrl = compute_paired_block48h_vs_control(
            treat_cycles, ctrl_cycles, n_perm=n_perm, seed=seed + idx * 2027
        )
        p_self_map[aid] = s_self["p_emp"]
        p_vs_ctrl_map[aid] = s_ctrl["p_emp_vs_control"]
        raw_stats[aid] = {**s_self, **s_ctrl}

    q_bh_self = benjamini_hochberg(p_self_map)
    q_bh_vs_ctrl = benjamini_hochberg(p_vs_ctrl_map)

    promoted_arms: list[str] = []
    for aid in TREATMENT_ARM_IDS:
        q_self = q_bh_self[aid]
        q_ctrl = q_bh_vs_ctrl[aid]
        p_self = p_self_map[aid]
        arms_data[aid]["statistics"] = {
            **raw_stats[aid],
            "q_bh_m3": q_self,
            "q_bh_vs_control_m3": q_ctrl,
        }
        gate_res = evaluate_arm_binary_gate(
            arms_data[aid], ctrl, q_bh_m3=q_self, p_emp=p_self
        )
        arms_data[aid]["gate"] = gate_res
        if gate_res["verdict"] == "PROMOTE":
            promoted_arms.append(aid)

    for aid in arms_data:
        arms_data[aid].pop("_eligible_cycles_internal", None)

    overall_verdict = "PROMOTE" if (total_oos_rows == 0 and len(promoted_arms) > 0) else "KILL"
    report: dict[str, Any] = {
        "schema": "mxm.track_c.exp_c1_native_core.v1",
        "experiment": "EXP-C1",
        "window": window,
        "oos_boundary_utc": OOS_BOUNDARY_UTC,
        "oos_rows_seen": total_oos_rows,
        "fail_closed": True,
        "authority": {
            "economic_authority": "Mxm.Core (Wave2Eval native C#)",
            "python_portfolio_simulator_used": False,
            "python_role": "READ_ONLY_AGGREGATION_STATISTICS_AND_BINARY_GATE",
        },
        "statistics": {
            "method": "block_48h_rademacher_sign_flip",
            "n_perm": n_perm,
            "seed": seed,
            "bh_fdr_m": len(TREATMENT_ARM_IDS),
            "treatment_arms": list(TREATMENT_ARM_IDS),
        },
        "gate_thresholds": {
            "all_closed_net_eur_gt": GATE_MIN_ALL_CLOSED_NET_EUR,
            "eligible_net_eur_gt": GATE_MIN_ELIGIBLE_NET_EUR,
            "profit_factor_ge": GATE_MIN_PROFIT_FACTOR,
            "dd_b_pct_lt": GATE_MAX_DD_B_PCT,
            "dd_a_le_dd_b": True,
            "q_positive_ge": GATE_MIN_POSITIVE_QUARTERS,
            "hard21_progress_vs_control": True,
            "forced_trading": 0,
            "p_emp_le": GATE_MAX_P_EMP,
            "q_bh_m3_le": GATE_MAX_Q_BH_M3,
            "oos_rows_seen": 0,
        },
        "overall_verdict": overall_verdict,
        "promoted_arms": promoted_arms,
        "verdict_epistemic": "UNDEMONSTRATED",
        "arms": arms_data,
    }

    report_json_path = output_dir / "exp_c1_native_core_report.json"
    report_md_path = output_dir / "exp_c1_native_core_report.md"
    report_json_path.write_text(json.dumps(report, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    report_md_path.write_text(render_markdown_report(report), encoding="utf-8")
    write_sha256sums(output_dir)
    return report


def run_native_exp_c1(
    *,
    window: str,
    work_dir: Path,
    output_dir: Path,
    n_perm: int = 1000,
    seed: int = 20261220,
) -> dict[str, Any]:
    """Run all 4 native Wave2Eval arms sequentially on Dev custody work_dir and aggregate read-only."""
    validate_dev_window(window)
    output_dir.mkdir(parents=True, exist_ok=True)
    arms_out_root = output_dir / "arms"
    arms_out_root.mkdir(parents=True, exist_ok=True)
    priv_arms_root = work_dir / "exp-c1-private-ledgers"
    priv_arms_root.mkdir(parents=True, exist_ok=True)
    shared_priv = work_dir / "private-ledgers"

    arm_inputs: dict[str, dict[str, Any]] = {}
    for idx, arm_meta in enumerate(EXP_C1_ARMS):
        aid = arm_meta["arm_id"]
        mode = arm_meta["signal_engine_mode"]
        arm_out = arms_out_root / aid
        arm_out.mkdir(parents=True, exist_ok=True)
        arm_priv = priv_arms_root / aid
        arm_priv.mkdir(parents=True, exist_ok=True)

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
        if proc.returncode not in (0, 3):
            raise RuntimeError(
                f"MXM_EXP_C1_NATIVE_ARM_FAILED: arm={aid} mode={mode} exit={proc.returncode}"
            )
        for req in ("wave2_custody_evaluation.json", "native_summary.json"):
            if not (arm_out / req).is_file():
                raise RuntimeError(
                    f"MXM_EXP_C1_NATIVE_OUTPUT_MISSING: arm={aid} missing {arm_out / req}"
                )
        for ledger in ("cycles.csv", "equity_daily.csv"):
            src = shared_priv / ledger
            if not src.is_file():
                raise RuntimeError(
                    f"MXM_EXP_C1_PRIVATE_LEDGER_MISSING: arm={aid} missing {src}"
                )
            shutil.copy2(src, arm_priv / ledger)

        arm_inputs[aid] = {
            "out_dir": arm_out,
            "ledgers_dir": arm_priv,
            "native_exit_code": proc.returncode,
        }

    return aggregate_exp_c1(
        window=window,
        arm_inputs=arm_inputs,
        output_dir=output_dir,
        n_perm=n_perm,
        seed=seed,
    )


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="EXP-C1 Dev-only native Mxm.Core orchestrator & read-only aggregator")
    ap.add_argument("--window", required=True, help="Must be annual_2024_2025 (fail-closed)")
    ap.add_argument("--output-dir", required=True, help="Output directory for aggregate report & SHA256SUMS")
    ap.add_argument("--run-native", action="store_true", help="Invoke Wave2Eval via mxm_wave2_custody_eval for all 4 arms")
    ap.add_argument("--work", help="Custody work directory (required with --run-native)")
    ap.add_argument("--arms-out-root", help="Pre-existing arms output root containing arm0_control..arm3_combined")
    ap.add_argument("--arms-ledgers-root", help="Pre-existing private ledgers root containing arm0_control..arm3_combined")
    ap.add_argument("--n-perm", type=int, default=1000, help="Number of block-48h sign-flip permutations (default 1000)")
    ap.add_argument("--seed", type=int, default=20261220, help="Deterministic PRNG seed")
    args = ap.parse_args(argv)

    validate_dev_window(args.window)
    out_dir = Path(args.output_dir).resolve()

    if args.run_native:
        if not args.work:
            raise SystemExit("MXM_EXP_C1_WORK_DIR_REQUIRED")
        report = run_native_exp_c1(
            window=args.window,
            work_dir=Path(args.work).resolve(),
            output_dir=out_dir,
            n_perm=args.n_perm,
            seed=args.seed,
        )
    else:
        if not args.arms_out_root or not args.arms_ledgers_root:
            raise SystemExit("MXM_EXP_C1_ARMS_ROOTS_REQUIRED")
        out_root = Path(args.arms_out_root).resolve()
        led_root = Path(args.arms_ledgers_root).resolve()
        arm_inputs = {
            m["arm_id"]: {
                "out_dir": out_root / m["arm_id"],
                "ledgers_dir": led_root / m["arm_id"],
                "native_exit_code": 0,
            }
            for m in EXP_C1_ARMS
        }
        report = aggregate_exp_c1(
            window=args.window,
            arm_inputs=arm_inputs,
            output_dir=out_dir,
            n_perm=args.n_perm,
            seed=args.seed,
        )

    print(
        json.dumps(
            {
                "experiment": report["experiment"],
                "window": report["window"],
                "oos_rows_seen": report["oos_rows_seen"],
                "overall_verdict": report["overall_verdict"],
                "promoted_arms": report["promoted_arms"],
                "verdict_epistemic": report["verdict_epistemic"],
            },
            indent=2,
        )
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
