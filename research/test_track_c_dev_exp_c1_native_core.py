#!/usr/bin/env python3
"""Deterministic unit tests for EXP-C1 Dev-only native Mxm.Core aggregator & workflow guardrails."""
from __future__ import annotations

import csv
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path
from unittest import mock

from research import mxm_wave2_custody_eval as custody_eval
from research import track_c_dev_exp_c1_native_core as exp_c1

REPO_ROOT = Path(__file__).resolve().parent.parent
WORKFLOW_PATH = REPO_ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"


def _iso_utc(dt: datetime) -> str:
    return dt.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _make_synthetic_cycles(
    *,
    n_per_quarter: int = 8,
    net_per_cycle: float = 0.80,
    spread_per_cycle: float = 0.10,
    comm_per_cycle: float = 0.01,
    slip_per_cycle: float = 0.02,
    swap_per_cycle: float = 0.03,
    exit_reason: str = "HORIZON",
    quarter_signs: tuple[float, float, float, float] = (1.0, 1.0, 1.0, 1.0),
) -> list[dict[str, object]]:
    q_starts = [
        datetime(2024, 11, 2, 0, 0, tzinfo=timezone.utc),
        datetime(2025, 1, 10, 0, 0, tzinfo=timezone.utc),
        datetime(2025, 4, 10, 0, 0, tzinfo=timezone.utc),
        datetime(2025, 7, 10, 0, 0, tzinfo=timezone.utc),
    ]
    rows: list[dict[str, object]] = []
    cid = 1
    for q_idx, q_start in enumerate(q_starts):
        sign = quarter_signs[q_idx]
        for k in range(n_per_quarter):
            # Spread across distinct 48h blocks (every 3 days)
            entry_dt = q_start + timedelta(days=k * 3)
            exit_dt = entry_dt + timedelta(hours=24)
            net = round(net_per_cycle * sign, 6)
            gross = round(net + spread_per_cycle + comm_per_cycle + slip_per_cycle - swap_per_cycle, 6)
            rows.append(
                {
                    "id": f"c{cid}",
                    "symbol": "ETHUSD" if k % 2 == 0 else "SpotCrude",
                    "horizon": 24,
                    "direction": 1,
                    "units": "0.10",
                    "entry_utc": _iso_utc(entry_dt),
                    "exit_utc": _iso_utc(exit_dt),
                    "entry_exec": "100.0",
                    "exit_exec": "101.0",
                    "entry_mid": "100.0",
                    "exit_mid": "101.0",
                    "exit_reason": exit_reason,
                    "gross_mid_eur": f"{gross:.6f}",
                    "spread_cost_eur": f"{spread_per_cycle:.6f}",
                    "commission_eur": f"{comm_per_cycle:.6f}",
                    "swap_eur": f"{swap_per_cycle:.6f}",
                    "slippage_eur": f"{slip_per_cycle:.6f}",
                    "net_eur": f"{net:.6f}",
                    "score_lb": "0.005",
                    "entry_ms": str(int(entry_dt.timestamp() * 1000)),
                    "exit_ms": str(int(exit_dt.timestamp() * 1000)),
                    "hard21_eligible": "1",
                }
            )
            cid += 1
    return rows


def _write_arm_fixture(
    out_dir: Path,
    ledgers_dir: Path,
    *,
    signal_engine_mode: str,
    macro_micro_arm: str,
    cycles: list[dict[str, object]],
    dd_a: float = 0.05,
    dd_b: float = 0.07,
    profit_factor: float = 1.60,
    weeks_ge_21: int = 2,
    zero_weeks: int = 10,
    eligible_weeks: int = 47,
    status: str = "EVALUATED",
    eligible_net_override: float | None = None,
    all_closed_net_override: float | None = None,
    last_bar_utc: str = "2025-09-30T23:00:00Z",
    end_utc: str = "2025-10-01T00:00:00Z",
    equity_days: list[tuple[str, float, float]] | None = None,
) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    ledgers_dir.mkdir(parents=True, exist_ok=True)

    gross = sum(float(r["gross_mid_eur"]) for r in cycles)
    spread = sum(float(r["spread_cost_eur"]) for r in cycles)
    comm = sum(float(r["commission_eur"]) for r in cycles)
    slip = sum(float(r["slippage_eur"]) for r in cycles)
    swap = sum(float(r["swap_eur"]) for r in cycles)
    net = sum(float(r["net_eur"]) for r in cycles)
    if all_closed_net_override is not None:
        net = all_closed_net_override
    elig_net_from_cycles = sum(float(r["net_eur"]) for r in cycles if str(r.get("hard21_eligible")) == "1")
    elig_net = elig_net_from_cycles if eligible_net_override is None else eligible_net_override

    per_week: dict[str, int] = {}
    for i in range(eligible_weeks):
        wk = f"2025-W{i + 1:02d}"
        if i < weeks_ge_21:
            per_week[wk] = 22
        elif i < weeks_ge_21 + zero_weeks:
            per_week[wk] = 0
        else:
            per_week[wk] = 5

    w2 = {
        "status": status,
        "pnl": {
            "grossMidEur": f"{gross:.6f}",
            "spreadCostEur": f"{spread:.6f}",
            "commissionEur": f"{comm:.6f}",
            "slippageEur": f"{slip:.6f}",
            "swapEur": f"{swap:.6f}",
            "netEur": f"{net:.6f}",
        },
        "capital": {
            "initialEur": "300.0",
            "finalBalanceEur": f"{300.0 + net:.6f}",
            "maxCloseEquityEur": f"{300.0 + max(0.0, net) + 2.0:.6f}",
            "minAdverseEquityEur": f"{300.0 * (1.0 - dd_b):.6f}",
        },
        "drawdown": {
            "dualCertification": {
                "ddExactSimultaneousMax": f"{dd_a:.8f}",
                "ddConservativeEnvelopeMax": f"{dd_b:.8f}",
                "ddCertifiedBelow30Pct": dd_b < 0.30,
                "ddInvariantViolations": 0,
            }
        },
        "hard21": {
            "eligibleWeeks": eligible_weeks,
            "weeksWithAtLeast21ClosedCycles": weeks_ge_21,
            "maxClosedCyclesPerEligibleWeek": max(per_week.values(), default=0),
            "minClosedCyclesPerEligibleWeek": min(per_week.values(), default=0),
            "all_eligible_weeks_ge_21": weeks_ge_21 == eligible_weeks,
            "eligibleWindowUtc": ["2024-10-31T00:00:00Z", end_utc],
            "perWeek": per_week,
        },
        "decisions": {
            "ADMIT": len(cycles),
            "ADMIT_BREAKER_MIN_VOLUME": 4,
            "REJECT_NO_NET_EDGE": 500,
            "REJECT_GRANULARITY_FRONTIER": 120,
        },
        "perSymbol": {
            "ETHUSD": {
                "cycles": len(cycles),
                "hard21EligibleCycles": len(cycles),
                "grossMidEur": f"{gross:.6f}",
                "spreadCostEur": f"{spread:.6f}",
                "commissionEur": f"{comm:.6f}",
                "slippageEur": f"{slip:.6f}",
                "swapEur": f"{swap:.6f}",
                "netEur": f"{net:.6f}",
                "winRate": 0.65,
            }
        },
    }
    ns = {
        "status": status,
        "initialCapitalEur": 300.0,
        "finalBalanceEur": round(300.0 + net, 6),
        "grossMidEur": round(gross, 6),
        "spreadCostEur": round(spread, 6),
        "commissionEur": round(comm, 6),
        "slippageEur": round(slip, 6),
        "swapEur": round(swap, 6),
        "netEur": round(net, 6),
        "lastBarUtc": last_bar_utc,
        "firstBarUtc": "2024-10-01T00:00:00Z",
        "tradeFromUtc": "2024-10-31T00:00:00Z",
        "endUtc": end_utc,
        "trackAPrA2ExecutiveAuthority": {
            "authority": "NativeExecutiveAuthority",
            "signalEngineMode": signal_engine_mode,
            "macroMicroArm": macro_micro_arm,
            "decisionSets": 1000,
            "admittedSignals": 200,
            "notExecutableUniverseRejects": 300,
        },
        "cleanSlateFitness": {
            "allClosedNetProfitEur": round(net, 6),
            "eligibleNetProfitEur": round(elig_net, 6),
            "profitFactor": profit_factor,
            "effectiveMaxDrawdownFraction": dd_b,
            "eligibleWeeksCount": eligible_weeks,
            "eligibleWeeksMeetingHard21": weeks_ge_21,
        },
    }
    (out_dir / "wave2_custody_evaluation.json").write_text(json.dumps(w2, indent=2), encoding="utf-8")
    (out_dir / "native_summary.json").write_text(json.dumps(ns, indent=2), encoding="utf-8")

    fieldnames = [
        "id", "symbol", "horizon", "direction", "units", "entry_utc", "exit_utc",
        "entry_exec", "exit_exec", "entry_mid", "exit_mid", "exit_reason",
        "gross_mid_eur", "spread_cost_eur", "commission_eur", "swap_eur",
        "slippage_eur", "net_eur", "score_lb", "entry_ms", "exit_ms", "hard21_eligible",
    ]
    with (ledgers_dir / "cycles.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=fieldnames)
        w.writeheader()
        for r in cycles:
            w.writerow(r)

    eq_rows = equity_days if equity_days is not None else [
        ("2024-11-01", 300.0, 299.5),
        ("2025-09-30", round(300.0 + net, 4), round(300.0 * (1.0 - dd_b), 4)),
    ]
    with (ledgers_dir / "equity_daily.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["day_utc", "equity_close_eur", "equity_adverse_min_eur"])
        for row in eq_rows:
            w.writerow(row)


def _build_four_arms(root: Path, overrides: dict[str, dict[str, object]] | None = None) -> dict[str, dict[str, object]]:
    overrides = overrides or {}
    defaults: dict[str, dict[str, object]] = {
        "arm0_control": {
            "cycles": _make_synthetic_cycles(n_per_quarter=2, net_per_cycle=-0.20),
            "dd_a": 0.06,
            "dd_b": 0.065,
            "profit_factor": 0.85,
            "weeks_ge_21": 0,
            "zero_weeks": 35,
        },
        "arm1_macro_dir": {
            "cycles": _make_synthetic_cycles(n_per_quarter=8, net_per_cycle=0.80),
            "dd_a": 0.08,
            "dd_b": 0.10,
            "profit_factor": 1.65,
            "weeks_ge_21": 4,
            "zero_weeks": 8,
        },
        "arm2_rv_ratio": {
            "cycles": _make_synthetic_cycles(n_per_quarter=4, net_per_cycle=-0.30),
            "dd_a": 0.09,
            "dd_b": 0.12,
            "profit_factor": 0.75,
            "weeks_ge_21": 0,
            "zero_weeks": 30,
        },
        "arm3_combined": {
            "cycles": _make_synthetic_cycles(n_per_quarter=6, net_per_cycle=0.10, quarter_signs=(1.0, -1.0, 1.0, -1.0)),
            "dd_a": 0.07,
            "dd_b": 0.09,
            "profit_factor": 1.02,
            "weeks_ge_21": 1,
            "zero_weeks": 20,
        },
    }
    arm_inputs: dict[str, dict[str, object]] = {}
    for meta in exp_c1.EXP_C1_ARMS:
        aid = meta["arm_id"]
        cfg = dict(defaults[aid])
        cfg.update(overrides.get(aid, {}))
        out_dir = root / "out" / aid
        led_dir = root / "ledgers" / aid
        _write_arm_fixture(
            out_dir,
            led_dir,
            signal_engine_mode=meta["signal_engine_mode"],
            macro_micro_arm=meta["macro_micro_arm"],
            **cfg,
        )
        arm_inputs[aid] = {"out_dir": out_dir, "ledgers_dir": led_dir, "native_exit_code": 0}
    return arm_inputs


class TestExpC1NativeCoreAggregator(unittest.TestCase):
    def test_01_fail_closed_oos_window_and_timestamps(self):
        with self.assertRaises(exp_c1.OosBoundaryViolationError):
            exp_c1.validate_dev_window("oos_2025_2026_present")
        with self.assertRaises(exp_c1.OosBoundaryViolationError):
            exp_c1.validate_dev_window("")

        # OOS timestamp in cycles.csv (>= 2025-10-01T00:00:00Z)
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            bad_cycles = _make_synthetic_cycles(n_per_quarter=1, net_per_cycle=0.5)
            bad_cycles[0]["exit_utc"] = "2025-10-01T00:05:00Z"
            bad_cycles[0]["exit_ms"] = str(exp_c1.OOS_BOUNDARY_MS + 300_000)
            arm_inputs = _build_four_arms(root, {"arm1_macro_dir": {"cycles": bad_cycles}})
            with self.assertRaises(exp_c1.OosBoundaryViolationError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

        # OOS date in equity_daily.csv (>= 2025-10-01)
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(
                root,
                {"arm2_rv_ratio": {"equity_days": [("2025-09-30", 300.0, 299.0), ("2025-10-02", 301.0, 300.0)]}},
            )
            with self.assertRaises(exp_c1.OosBoundaryViolationError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

        # Unparseable / NaN timestamp in cycles.csv
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            bad_cycles = _make_synthetic_cycles(n_per_quarter=1, net_per_cycle=0.5)
            bad_cycles[0]["entry_utc"] = "NaN"
            arm_inputs = _build_four_arms(root, {"arm3_combined": {"cycles": bad_cycles}})
            with self.assertRaises(exp_c1.OosBoundaryViolationError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

        # lastBarUtc > 2025-10-01T00:00:00Z in native_summary.json
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root, {"arm0_control": {"last_bar_utc": "2025-10-01T01:00:00Z"}})
            with self.assertRaises(exp_c1.OosBoundaryViolationError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

    def test_01b_close_boundary_semantics_match_wave2eval(self):
        B = exp_c1.OOS_BOUNDARY_MS
        def run(overrides):
            with tempfile.TemporaryDirectory() as td:
                root = Path(td)
                arm_inputs = _build_four_arms(root, overrides)
                return exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)
        # lastBarUtc == boundary (close of last Dev H1 bar, Program.cs OpenMs + Hour) -> PASS
        run({"arm0_control": {"last_bar_utc": "2025-10-01T00:00:00Z"}})
        # exit at exactly the boundary (END_OF_WINDOW close) with entry < boundary -> PASS
        c = _make_synthetic_cycles(n_per_quarter=1, net_per_cycle=0.5)
        c[-1]["exit_utc"] = "2025-10-01T00:00:00Z"; c[-1]["exit_ms"] = str(B)
        run({"arm1_macro_dir": {"cycles": c}})
        # exit 5 minutes past the boundary -> FAIL
        c = _make_synthetic_cycles(n_per_quarter=1, net_per_cycle=0.5)
        c[-1]["exit_utc"] = "2025-10-01T00:05:00Z"; c[-1]["exit_ms"] = str(B + 300_000)
        with self.assertRaises(exp_c1.OosBoundaryViolationError):
            run({"arm1_macro_dir": {"cycles": c}})
        # entry at exactly the boundary -> FAIL
        c = _make_synthetic_cycles(n_per_quarter=1, net_per_cycle=0.5)
        c[-1]["entry_utc"] = "2025-10-01T00:00:00Z"; c[-1]["entry_ms"] = str(B)
        c[-1]["exit_utc"] = "2025-10-01T00:00:00Z"; c[-1]["exit_ms"] = str(B)
        with self.assertRaises(exp_c1.OosBoundaryViolationError):
            run({"arm1_macro_dir": {"cycles": c}})
        # day_utc == 2025-10-01 followed by another row (not terminal close mark) -> FAIL
        with self.assertRaises(exp_c1.OosBoundaryViolationError):
            run({"arm2_rv_ratio": {"equity_days": [("2025-09-30", 300.0, 299.0), ("2025-10-01", 301.0, 300.0), ("2025-10-01", 301.0, 300.0)]}})
        # terminal day_utc == 2025-10-01 (MarkEquity at final M5 close == endMs) -> PASS
        run({"arm2_rv_ratio": {"equity_days": [("2025-09-30", 300.0, 299.0), ("2025-10-01", 301.0, 300.0)]}})
        # day_utc > 2025-10-01 -> FAIL
        with self.assertRaises(exp_c1.OosBoundaryViolationError):
            run({"arm2_rv_ratio": {"equity_days": [("2025-09-30", 300.0, 299.0), ("2025-10-02", 301.0, 300.0)]}})
        # lastBarUtc / firstBarUtc / tradeFromUtc semantics directly
        exp_c1._check_json_oos_bounds("a", {}, {"lastBarUtc": "2025-10-01T00:00:00Z", "endUtc": "2025-10-01T00:00:00Z"})
        for k in ("firstBarUtc", "tradeFromUtc"):
            with self.assertRaises(exp_c1.OosBoundaryViolationError):
                exp_c1._check_json_oos_bounds("a", {}, {k: "2025-10-01T00:00:00Z"})

    def test_02_native_parity_invariants_fail_closed(self):
        # DD_A > DD_B must fail closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root, {"arm1_macro_dir": {"dd_a": 0.15, "dd_b": 0.10}})
            with self.assertRaises(exp_c1.NativeParityError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

        # PnL reconciliation mismatch must fail closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root, {"arm1_macro_dir": {"all_closed_net_override": 999.0}})
            with self.assertRaises(exp_c1.NativeParityError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

        # signalEngineMode mismatch must fail closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root)
            ns_path = Path(arm_inputs["arm2_rv_ratio"]["out_dir"]) / "native_summary.json"
            ns = json.loads(ns_path.read_text(encoding="utf-8"))
            ns["trackAPrA2ExecutiveAuthority"]["signalEngineMode"] = "CompactAlpha"
            ns_path.write_text(json.dumps(ns), encoding="utf-8")
            with self.assertRaises(exp_c1.NativeParityError):
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)

    def test_03_bh_fdr_m3_exact_zero_cross_pollination_and_zero_cycles(self):
        q = exp_c1.benjamini_hochberg({"a": 0.01, "b": 0.04, "c": 0.80})
        self.assertAlmostEqual(q["a"], 0.03, places=6)
        self.assertAlmostEqual(q["b"], 0.06, places=6)
        self.assertAlmostEqual(q["c"], 0.80, places=6)

        # Zero cycles arm -> p_emp == 1.0, q_bh_m3 == 1.0, KILL, no NaN/ZeroDivisionError
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(
                root,
                {
                    "arm2_rv_ratio": {
                        "cycles": [],
                        "dd_a": 0.0,
                        "dd_b": 0.0,
                        "profit_factor": 0.0,
                        "weeks_ge_21": 0,
                        "zero_weeks": 47,
                    }
                },
            )
            rep = exp_c1.aggregate_exp_c1(
                window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=500, seed=42
            )
            self.assertEqual(rep["oos_rows_seen"], 0)
            self.assertEqual(rep["verdict_epistemic"], "UNDEMONSTRATED")
            # Arm 1 passes strictly on its own q_bh_m3 <= 0.05
            self.assertEqual(rep["arms"]["arm1_macro_dir"]["gate"]["verdict"], "PROMOTE")
            self.assertLessEqual(rep["arms"]["arm1_macro_dir"]["statistics"]["q_bh_m3"], 0.05)
            # Arm 2 has 0 cycles -> p_emp=1.0, q_bh_m3=1.0, KILL (never inherits Arm 1's q_bh)
            self.assertEqual(rep["arms"]["arm2_rv_ratio"]["statistics"]["p_emp"], 1.0)
            self.assertEqual(rep["arms"]["arm2_rv_ratio"]["statistics"]["q_bh_m3"], 1.0)
            self.assertEqual(rep["arms"]["arm2_rv_ratio"]["gate"]["verdict"], "KILL")
            # Arm 3 fails gate -> KILL
            self.assertEqual(rep["arms"]["arm3_combined"]["gate"]["verdict"], "KILL")
            self.assertEqual(rep["overall_verdict"], "PROMOTE")
            self.assertEqual(rep["promoted_arms"], ["arm1_macro_dir"])

    def test_04_binary_gate_thresholds_individually(self):
        cases = [
            (
                "eligible_net_le_10",
                {
                    "cycles": _make_synthetic_cycles(n_per_quarter=8, net_per_cycle=0.30)
                    + [
                        {
                            **_make_synthetic_cycles(n_per_quarter=1, net_per_cycle=16.0)[0],
                            "id": "c_term_1",
                            "exit_reason": "END_OF_WINDOW",
                            "hard21_eligible": "0",
                        }
                    ],
                },
                "eligible_net_gt_10",
            ),
            ("all_closed_net_le_15", {"cycles": _make_synthetic_cycles(n_per_quarter=5, net_per_cycle=0.70)}, "all_closed_net_gt_15"),
            ("pf_below_1_15", {"profit_factor": 1.14}, "profit_factor_ge_1_15"),
            ("dd_b_ge_25pct", {"dd_a": 0.20, "dd_b": 0.25}, "dd_b_lt_25pct"),
            ("q_positive_lt_3", {"cycles": _make_synthetic_cycles(n_per_quarter=8, net_per_cycle=1.20, quarter_signs=(1.0, 1.0, -0.05, -0.05))}, "q_positive_ge_3_of_4"),
            ("no_hard21_progress", {"weeks_ge_21": 0, "zero_weeks": 35}, "hard21_progress_vs_control"),
            ("forced_trading_nonzero", {"cycles": _make_synthetic_cycles(n_per_quarter=8, net_per_cycle=0.80, exit_reason="FORCED_ENTRY")}, "forced_trading_zero"),
            ("native_status_not_evaluated", {"status": "NO_ADMITTED_ENTRIES"}, "native_status_evaluated"),
        ]
        for name, arm1_ov, expected_fail in cases:
            with self.subTest(case=name), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                arm_inputs = _build_four_arms(root, {"arm1_macro_dir": arm1_ov})
                rep = exp_c1.aggregate_exp_c1(
                    window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=300, seed=7
                )
                g = rep["arms"]["arm1_macro_dir"]["gate"]
                self.assertEqual(g["verdict"], "KILL")
                self.assertIn(expected_fail, g["failed_checks"])
                self.assertEqual(rep["overall_verdict"], "KILL")

        # Explicit q_bh_m3 > 0.05 check on evaluate_arm_binary_gate
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root)
            rep = exp_c1.aggregate_exp_c1(
                window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=300, seed=7
            )
            g_bad_q = exp_c1.evaluate_arm_binary_gate(
                rep["arms"]["arm1_macro_dir"], rep["arms"]["arm0_control"], q_bh_m3=0.051, p_emp=0.01
            )
            self.assertEqual(g_bad_q["verdict"], "KILL")
            self.assertIn("q_bh_m3_le_0_05", g_bad_q["failed_checks"])

    def test_05_sha256sums_and_no_raw_ledgers_in_output_dir(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            out_dir = root / "rep"
            arm_inputs = _build_four_arms(root)
            exp_c1.aggregate_exp_c1(
                window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=out_dir, n_perm=200, seed=11
            )
            sums = (out_dir / "SHA256SUMS").read_text(encoding="utf-8").strip().splitlines()
            self.assertGreaterEqual(len(sums), 2)
            for line in sums:
                digest, rel = line.split("  ", 1)
                self.assertTrue(rel.startswith("./"))
                fpath = out_dir / rel[2:]
                self.assertTrue(fpath.is_file())
                self.assertEqual(hashlib.sha256(fpath.read_bytes()).hexdigest(), digest)
            # Zero raw ledgers in output_dir
            self.assertEqual(list(out_dir.rglob("cycles.csv")), [])
            self.assertEqual(list(out_dir.rglob("equity_daily.csv")), [])
            raw_json = (out_dir / "exp_c1_native_core_report.json").read_text(encoding="utf-8")
            self.assertNotIn("_eligible_cycles_internal", raw_json)

    def test_06_run_native_orchestrator_wiring_and_private_ledger_isolation(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            work_dir = root / "work"
            out_dir = root / "public_out"
            shared_priv = work_dir / "private-ledgers"
            shared_priv.mkdir(parents=True, exist_ok=True)
            seen_cmds: list[list[str]] = []

            def fake_subproc(cmd, check=False):
                seen_cmds.append(list(cmd))
                arm_out = Path(cmd[cmd.index("--out") + 1])
                mode = cmd[cmd.index("--signal-engine-mode") + 1]
                arm_enum = next(m["macro_micro_arm"] for m in exp_c1.EXP_C1_ARMS if m["signal_engine_mode"] == mode)
                _write_arm_fixture(
                    arm_out,
                    shared_priv,
                    signal_engine_mode=mode,
                    macro_micro_arm=arm_enum,
                    cycles=_make_synthetic_cycles(n_per_quarter=4, net_per_cycle=0.50),
                )
                return mock.Mock(returncode=0)

            with mock.patch.object(exp_c1.subprocess, "run", side_effect=fake_subproc):
                rep = exp_c1.run_native_exp_c1(
                    window="annual_2024_2025", work_dir=work_dir, output_dir=out_dir, n_perm=200, seed=19
                )

            self.assertEqual(len(seen_cmds), 4)
            modes = [c[c.index("--signal-engine-mode") + 1] for c in seen_cmds]
            self.assertEqual(
                modes,
                ["CompactAlpha", "MacroMicroArm1MacroDir", "MacroMicroArm2RvRatio", "MacroMicroArm3Combined"],
            )
            self.assertNotIn("--reuse-bars", seen_cmds[0])
            for c in seen_cmds[1:]:
                self.assertIn("--reuse-bars", c)
            # Private ledgers stay inside work_dir, never inside public out_dir
            self.assertEqual(list(out_dir.rglob("cycles.csv")), [])
            self.assertEqual(list(out_dir.rglob("equity_daily.csv")), [])
            for meta in exp_c1.EXP_C1_ARMS:
                self.assertTrue((work_dir / "exp-c1-private-ledgers" / meta["arm_id"] / "cycles.csv").is_file())
            self.assertEqual(rep["authority"]["python_portfolio_simulator_used"], False)

    def test_07_workflow_profile_and_fail_closed_dev_guard(self):
        wf_text = WORKFLOW_PATH.read_text(encoding="utf-8")
        self.assertIn("track_c_dev_exp_c1_native_core", wf_text)
        self.assertIn("research/track_c_dev_exp_c1_native_core.py", wf_text)
        self.assertIn("MXM_RESEARCH_TRACK_C_DEV_ONLY_VIOLATION", wf_text)

        # Verify ALLOWED_SIGNAL_ENGINE_MODES in mxm_wave2_custody_eval
        for meta in exp_c1.EXP_C1_ARMS:
            self.assertIn(meta["signal_engine_mode"], custody_eval.ALLOWED_SIGNAL_ENGINE_MODES)

        # Execute embedded workflow plan validator directly
        from research.test_mxm_unified_workflows import _run_embedded_plan

        proc, out = _run_embedded_plan(
            "mxm-custody-evaluation-and-research.yml",
            "technical",
            "plan",
            {
                "IN_PROFILE": "track_c_dev_exp_c1_native_core",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "annual_2024_2025",
                "IN_RUN_IDS": "",
                "IN_OOS_END": "",
                "IN_STUDY_SCRIPT": "",
            },
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["profile"], "track_c_dev_exp_c1_native_core")
        self.assertEqual(plan["window"], "annual_2024_2025")
        self.assertEqual(plan["engine"], "clean_slate_mhtsr")
        self.assertIs(plan["economicQualification"], False)

        for bad_ov in (
            {"IN_WINDOW": "oos_2025_2026_present"},
            {"IN_ENGINE": "legacy_paired_symmetric"},
            {"IN_RUN_IDS": "12345678"},
            {"IN_OOS_END": "2026-06-01"},
            {"IN_STUDY_SCRIPT": "research/custody.py"},
        ):
            env = {
                "IN_PROFILE": "track_c_dev_exp_c1_native_core",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "annual_2024_2025",
                "IN_RUN_IDS": "",
                "IN_OOS_END": "",
                "IN_STUDY_SCRIPT": "",
            }
            env.update(bad_ov)
            with self.subTest(bad_override=bad_ov):
                p2, _ = _run_embedded_plan("mxm-custody-evaluation-and-research.yml", "technical", "plan", env)
                self.assertNotEqual(p2.returncode, 0)


    def test_08_r1_m2_signal_engine_mode_and_macro_micro_arm_fail_closed(self):
        # Missing trackAPrA2ExecutiveAuthority -> fail-closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root)
            ns_path = Path(arm_inputs["arm1_macro_dir"]["out_dir"]) / "native_summary.json"
            ns = json.loads(ns_path.read_text(encoding="utf-8"))
            ns.pop("trackAPrA2ExecutiveAuthority", None)
            ns_path.write_text(json.dumps(ns), encoding="utf-8")
            with self.assertRaises(exp_c1.NativeParityError) as ctx:
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)
            self.assertIn("MXM_EXP_C1_EXECUTIVE_AUTHORITY_MISSING", str(ctx.exception))

        # signalEngineMode missing / None / empty / wrong -> fail-closed
        for bad_mode in ("__DELETE__", None, "", "   ", "CompactAlpha"):
            with self.subTest(bad_signal_engine_mode=bad_mode), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                arm_inputs = _build_four_arms(root)
                ns_path = Path(arm_inputs["arm1_macro_dir"]["out_dir"]) / "native_summary.json"
                ns = json.loads(ns_path.read_text(encoding="utf-8"))
                if bad_mode == "__DELETE__":
                    ns["trackAPrA2ExecutiveAuthority"].pop("signalEngineMode", None)
                else:
                    ns["trackAPrA2ExecutiveAuthority"]["signalEngineMode"] = bad_mode
                ns_path.write_text(json.dumps(ns), encoding="utf-8")
                with self.assertRaises(exp_c1.NativeParityError) as ctx:
                    exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)
                self.assertIn("MXM_EXP_C1_SIGNAL_MODE_MISMATCH", str(ctx.exception))

        # macroMicroArm missing / None / empty / mismatched (e.g. Arm1 mode + Arm0ControlCompactAlpha arm) -> fail-closed
        for bad_arm in ("__DELETE__", None, "", "   ", "Arm0ControlCompactAlpha"):
            with self.subTest(bad_macro_micro_arm=bad_arm), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                arm_inputs = _build_four_arms(root)
                ns_path = Path(arm_inputs["arm1_macro_dir"]["out_dir"]) / "native_summary.json"
                ns = json.loads(ns_path.read_text(encoding="utf-8"))
                if bad_arm == "__DELETE__":
                    ns["trackAPrA2ExecutiveAuthority"].pop("macroMicroArm", None)
                else:
                    ns["trackAPrA2ExecutiveAuthority"]["macroMicroArm"] = bad_arm
                ns_path.write_text(json.dumps(ns), encoding="utf-8")
                with self.assertRaises(exp_c1.NativeParityError) as ctx:
                    exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)
                self.assertIn("MXM_EXP_C1_MACRO_MICRO_ARM_MISMATCH", str(ctx.exception))

    def test_09_r1_m1_cycles_csv_vs_json_cross_reconciliation_fail_closed(self):
        # W-PY3 adversarial witness: cycles.csv sum(net_eur) == -50.0 EUR next to JSON netEur == +25.0 EUR
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root)
            arm1_out = Path(arm_inputs["arm1_macro_dir"]["out_dir"])
            arm1_led = Path(arm_inputs["arm1_macro_dir"]["ledgers_dir"])

            # Overwrite JSON totals to +25.0 EUR (internally consistent BRUT - costs = +25.0)
            w2 = json.loads((arm1_out / "wave2_custody_evaluation.json").read_text(encoding="utf-8"))
            w2["pnl"] = {
                "grossMidEur": "25.000000",
                "spreadCostEur": "0.000000",
                "commissionEur": "0.000000",
                "slippageEur": "0.000000",
                "swapEur": "0.000000",
                "netEur": "25.000000",
            }
            (arm1_out / "wave2_custody_evaluation.json").write_text(json.dumps(w2), encoding="utf-8")
            ns = json.loads((arm1_out / "native_summary.json").read_text(encoding="utf-8"))
            ns["netEur"] = 25.0
            ns["cleanSlateFitness"]["allClosedNetProfitEur"] = 25.0
            ns["cleanSlateFitness"]["eligibleNetProfitEur"] = 25.0
            (arm1_out / "native_summary.json").write_text(json.dumps(ns), encoding="utf-8")

            # Overwrite cycles.csv so sum(net_eur) == -50.0 EUR
            neg_cycles = _make_synthetic_cycles(n_per_quarter=5, net_per_cycle=-2.50)  # 20 * -2.50 = -50.0 EUR
            fieldnames = list(neg_cycles[0].keys())
            with (arm1_led / "cycles.csv").open("w", newline="", encoding="utf-8") as f:
                w = csv.DictWriter(f, fieldnames=fieldnames)
                w.writeheader()
                for r in neg_cycles:
                    w.writerow(r)

            with self.assertRaises(exp_c1.NativeParityError) as ctx:
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)
            self.assertIn("MXM_EXP_C1_CYCLES_CSV_ALL_CLOSED_NET_MISMATCH", str(ctx.exception))

        # Eligible net mismatch: all_closed matches, but eligibleNetProfitEur diverges from sum(hard21_eligible==1)
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_inputs = _build_four_arms(root, {"arm1_macro_dir": {"eligible_net_override": 1.0}})
            with self.assertRaises(exp_c1.NativeParityError) as ctx:
                exp_c1.aggregate_exp_c1(window="annual_2024_2025", arm_inputs=arm_inputs, output_dir=root / "rep", n_perm=200)
            self.assertIn("MXM_EXP_C1_CYCLES_CSV_ELIGIBLE_NET_MISMATCH", str(ctx.exception))


if __name__ == "__main__":
    unittest.main()
