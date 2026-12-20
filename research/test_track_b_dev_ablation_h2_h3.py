#!/usr/bin/env python3
"""Deterministic synthetic unit tests for research/track_b_dev_ablation_h2_h3.py."""

from __future__ import annotations

import csv
import json
import math
import tempfile
import unittest
from pathlib import Path

from research import track_b_dev_ablation_h2_h3 as mod


def _write_bars_csv(path: Path, rows: list[tuple]) -> None:
    with open(path, "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow([
            "symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c",
            "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks",
        ])
        for r in rows:
            w.writerow(r)


def _write_cycles_csv(path: Path, rows: list[dict]) -> None:
    cols = [
        "id", "symbol", "horizon", "direction", "units", "entry_utc", "exit_utc",
        "entry_exec", "exit_exec", "entry_mid", "exit_mid", "exit_reason",
        "gross_mid_eur", "spread_cost_eur", "commission_eur", "swap_eur",
        "slippage_eur", "net_eur", "score_lb", "entry_ms", "exit_ms", "hard21_eligible",
    ]
    with open(path, "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=cols)
        w.writeheader()
        for r in rows:
            w.writerow(r)


def _build_synthetic_dev_dataset(root: Path) -> tuple[Path, Path, Path, Path]:
    """Generate a fast, deterministic synthetic Dev dataset strictly inside [2024-10-01, 2025-10-01)."""
    h1_rows = []
    m5_rows = []

    # 2 executable symbols (low margin & WCL at 300 EUR) + 1 infeasible info source (high margin)
    # Use generic synthetic names to prove ZERO hardcoded symbol names.
    # Span across all 4 Dev quarters (Q1..Q4) with 60 H1 bars per quarter (240 total H1 bars per symbol)
    # and matching M5 bars around trade windows.
    q_starts = [q[1] for q in mod.DEV_QUARTERS]
    h1_times = []
    for qs in q_starts:
        for h in range(72):
            h1_times.append(qs + h * mod.MS_PER_HOUR)

    for idx, ts in enumerate(h1_times):
        # Info source (infeasible at 300 EUR: margin = 180 EUR > 105 EUR)
        info_mid = 2500.0 + 15.0 * math.sin(idx / 6.0) + 0.25 * idx
        info_sp = 0.50
        h1_rows.append((
            "INFO_MACRO_X", ts,
            round(info_mid - info_sp / 2, 4), round(info_mid + 2.0, 4),
            round(info_mid - 2.0, 4), round(info_mid - info_sp / 2, 4),
            round(info_mid + info_sp / 2, 4), round(info_mid + 2.5, 4),
            round(info_mid - 1.5, 4), round(info_mid + info_sp / 2, 4),
            10, 10,
        ))

        # Executable symbol A (margin = 12 EUR, low WCL)
        exec_a_mid = 1.1000 + 0.0040 * math.sin((idx - 1) / 6.0) + 0.00005 * idx
        sp_a = 0.0002
        h1_rows.append((
            "EXEC_FX_A", ts,
            round(exec_a_mid - sp_a / 2, 5), round(exec_a_mid + 0.0010, 5),
            round(exec_a_mid - 0.0010, 5), round(exec_a_mid - sp_a / 2, 5),
            round(exec_a_mid + sp_a / 2, 5), round(exec_a_mid + 0.0012, 5),
            round(exec_a_mid - 0.0008, 5), round(exec_a_mid + sp_a / 2, 5),
            12, 12,
        ))

        # Executable symbol B (margin = 20 EUR, low WCL)
        exec_b_mid = 150.0 + 0.8 * math.cos(idx / 7.0)
        sp_b = 0.04
        h1_rows.append((
            "EXEC_IDX_B", ts,
            round(exec_b_mid - sp_b / 2, 4), round(exec_b_mid + 0.25, 4),
            round(exec_b_mid - 0.25, 4), round(exec_b_mid - sp_b / 2, 4),
            round(exec_b_mid + sp_b / 2, 4), round(exec_b_mid + 0.29, 4),
            round(exec_b_mid - 0.21, 4), round(exec_b_mid + sp_b / 2, 4),
            12, 12,
        ))

        # Generate 4 M5 bars per H1 bar (compact & fast for unit tests)
        for sub in range(4):
            m5_ts = ts + sub * 15 * mod.MS_PER_MINUTE
            wiggle_a = 0.0006 * math.sin(idx + sub)
            ba = exec_a_mid + wiggle_a
            m5_rows.append((
                "EXEC_FX_A", m5_ts,
                round(ba - sp_a / 2, 5), round(ba + 0.0008, 5),
                round(ba - 0.0015, 5), round(ba - sp_a / 2, 5),
                round(ba + sp_a / 2, 5), round(ba + 0.0015, 5),
                round(ba - 0.0008, 5), round(ba + sp_a / 2, 5),
                4, 4,
            ))
            wiggle_b = 0.10 * math.cos(idx + sub)
            bb = exec_b_mid + wiggle_b
            m5_rows.append((
                "EXEC_IDX_B", m5_ts,
                round(bb - sp_b / 2, 4), round(bb + 0.20, 4),
                round(bb - 0.30, 4), round(bb - sp_b / 2, 4),
                round(bb + sp_b / 2, 4), round(bb + 0.30, 4),
                round(bb - 0.20, 4), round(bb + sp_b / 2, 4),
                4, 4,
            ))

    # Build 12 deterministic baseline cycles spread across Q1..Q4
    cycles = []
    cid = 1
    for q_idx, qs in enumerate(q_starts):
        for offset_h, sym, horizon, direction, units, swap_val in (
            (10, "EXEC_FX_A", 16, "LONG", 1000.0, -0.05),
            (20, "EXEC_FX_A", 24, "SHORT", 1000.0, 0.04),
            (30, "EXEC_IDX_B", 24, "LONG", 1.0, -0.03),
        ):
            e_ms = qs + offset_h * mod.MS_PER_HOUR
            x_ms = e_ms + horizon * mod.MS_PER_HOUR
            e_mid = 1.1000 if sym == "EXEC_FX_A" else 150.0
            x_mid = e_mid + (0.0012 if sym == "EXEC_FX_A" else 0.40) * (1 if direction == "LONG" else -1)
            sp = 0.0002 if sym == "EXEC_FX_A" else 0.04
            e_exec = e_mid + (sp / 2 if direction == "LONG" else -sp / 2)
            x_exec = x_mid + (-sp / 2 if direction == "LONG" else sp / 2)
            gross = (1 if direction == "LONG" else -1) * (x_mid - e_mid) * (units * 0.92)
            spread_cost = sp * (units * 0.92)
            comm = 0.20
            slip = 0.05
            net = gross - spread_cost - comm - slip + swap_val
            cycles.append({
                "id": str(cid),
                "symbol": sym,
                "horizon": str(horizon),
                "direction": direction,
                "units": f"{units:.4f}",
                "entry_utc": mod.ms_to_iso(e_ms),
                "exit_utc": mod.ms_to_iso(x_ms),
                "entry_exec": f"{e_exec:.5f}",
                "exit_exec": f"{x_exec:.5f}",
                "entry_mid": f"{e_mid:.5f}",
                "exit_mid": f"{x_mid:.5f}",
                "exit_reason": "TIME_EXIT",
                "gross_mid_eur": f"{gross:.6f}",
                "spread_cost_eur": f"{spread_cost:.6f}",
                "commission_eur": f"{comm:.6f}",
                "swap_eur": f"{swap_val:.6f}",
                "slippage_eur": f"{slip:.6f}",
                "net_eur": f"{net:.6f}",
                "score_lb": "0.10",
                "entry_ms": str(e_ms),
                "exit_ms": str(x_ms),
                "hard21_eligible": "1",
            })
            cid += 1

    terms = {
        "schema": "mxm.wave2.terms.normalized.v2",
        "symbols": [
            {
                "symbol": "INFO_MACRO_X",
                "marginPerUnitEur": "180.0",
                "priceDigits": 2,
                "contract": {
                    "Symbol": "INFO_MACRO_X", "QuoteAsset": "USD",
                    "MinimumUnits": "1.0", "VolumeStepUnits": "1.0", "LotUnits": "1.0",
                    "CommissionType": 0, "PreciseRateWire": 0, "PreciseMinimumWire": 0,
                    "PnlConversionFeeBps": 0, "SwapCalculationType": 0,
                    "LongSwap": -2.0, "ShortSwap": 0.5, "PipPosition": 2,
                    "SwapPeriodHours": 24, "TripleSwapWeekday": 3,
                },
            },
            {
                "symbol": "EXEC_FX_A",
                "marginPerUnitEur": "0.012",
                "priceDigits": 5,
                "contract": {
                    "Symbol": "EXEC_FX_A", "QuoteAsset": "USD",
                    "MinimumUnits": "1000.0", "VolumeStepUnits": "1000.0", "LotUnits": "100000.0",
                    "CommissionType": 0, "PreciseRateWire": 0, "PreciseMinimumWire": 10000000,
                    "PnlConversionFeeBps": 0, "SwapCalculationType": 0,
                    "LongSwap": -0.5, "ShortSwap": 0.3, "PipPosition": 4,
                    "SwapPeriodHours": 24, "TripleSwapWeekday": 3,
                },
            },
            {
                "symbol": "EXEC_IDX_B",
                "marginPerUnitEur": "20.0",
                "priceDigits": 2,
                "contract": {
                    "Symbol": "EXEC_IDX_B", "QuoteAsset": "EUR",
                    "MinimumUnits": "1.0", "VolumeStepUnits": "1.0", "LotUnits": "1.0",
                    "CommissionType": 0, "PreciseRateWire": 0, "PreciseMinimumWire": 10000000,
                    "PnlConversionFeeBps": 0, "SwapCalculationType": 0,
                    "LongSwap": -0.2, "ShortSwap": 0.1, "PipPosition": 2,
                    "SwapPeriodHours": 24, "TripleSwapWeekday": 3,
                },
            },
        ],
    }

    h1_path = root / "h1_bid_ask.csv"
    m5_path = root / "m5_bid_ask.csv"
    cycles_path = root / "cycles.csv"
    terms_path = root / "terms.normalized.json"

    _write_bars_csv(h1_path, h1_rows)
    _write_bars_csv(m5_path, m5_rows)
    _write_cycles_csv(cycles_path, cycles)
    terms_path.write_text(json.dumps(terms, indent=2), encoding="utf-8")
    return h1_path, m5_path, cycles_path, terms_path


class TestTrackBDevAblationH2H3(unittest.TestCase):
    def test_01_oos_guard_rejects_invalid_window_and_boundary_timestamps(self) -> None:
        # Non-Dev windows must fail closed
        for bad_window in ("oos_2025_2026_present", "annual_2025_2026", "", "dev"):
            with self.assertRaises(mod.OosBoundaryViolationError):
                mod.validate_window(bad_window)
        mod.validate_window("annual_2024_2025")

        # Exact boundary 2025-10-01T00:00:00Z and 2025-10-02T00:00:00Z must fail closed
        with self.assertRaises(mod.OosBoundaryViolationError):
            mod.assert_dev_timestamp_ms(mod.MAX_ALLOWED_UTC_MS, "exact_oos_boundary")
        with self.assertRaises(mod.OosBoundaryViolationError):
            mod.assert_dev_timestamp_ms(mod.MAX_ALLOWED_UTC_MS + mod.MS_PER_DAY, "2025-10-02")
        with self.assertRaises(mod.OosBoundaryViolationError):
            mod.assert_dev_timestamp_ms(mod.MIN_ALLOWED_UTC_MS - 1, "before_dev_start")

        # File-level fail-closed checks for H1, M5, and cycles.csv
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            # H1 bar at 2025-10-01T00:00:00Z
            bad_h1 = root / "bad_h1.csv"
            _write_bars_csv(bad_h1, [
                ("SYM", mod.MAX_ALLOWED_UTC_MS, 1.0, 1.1, 0.9, 1.0, 1.01, 1.11, 0.91, 1.01, 1, 1)
            ])
            with self.assertRaises(mod.OosBoundaryViolationError):
                mod.load_bid_ask_csv(bad_h1, "h1_bid_ask.csv")

            # M5 bar at 2025-10-02T00:00:00Z
            bad_m5 = root / "bad_m5.csv"
            _write_bars_csv(bad_m5, [
                ("SYM", mod.MAX_ALLOWED_UTC_MS + mod.MS_PER_DAY, 1.0, 1.1, 0.9, 1.0, 1.01, 1.11, 0.91, 1.01, 1, 1)
            ])
            with self.assertRaises(mod.OosBoundaryViolationError):
                mod.load_bid_ask_csv(bad_m5, "m5_bid_ask.csv")

            # Cycle with entry in Dev but exit >= 2025-10-01T00:00:00Z
            bad_cycles = root / "bad_cycles.csv"
            _write_cycles_csv(bad_cycles, [{
                "id": "1", "symbol": "SYM", "horizon": "24", "direction": "LONG", "units": "1.0",
                "entry_utc": mod.ms_to_iso(mod.MAX_ALLOWED_UTC_MS - 3600_000),
                "exit_utc": mod.ms_to_iso(mod.MAX_ALLOWED_UTC_MS),
                "entry_exec": "1.0", "exit_exec": "1.01", "entry_mid": "1.0", "exit_mid": "1.01",
                "exit_reason": "TIME_EXIT", "gross_mid_eur": "1.0", "spread_cost_eur": "0.1",
                "commission_eur": "0.2", "swap_eur": "0.0", "slippage_eur": "0.05", "net_eur": "0.65",
                "score_lb": "0.1",
                "entry_ms": str(mod.MAX_ALLOWED_UTC_MS - 3600_000),
                "exit_ms": str(mod.MAX_ALLOWED_UTC_MS),
                "hard21_eligible": "1",
            }])
            with self.assertRaises(mod.OosBoundaryViolationError):
                mod.load_cycles_csv(bad_cycles)

    def test_02_bh_fdr_newey_west_and_200_placebo_identities(self) -> None:
        # Hand-verified BH-FDR on known p-value vector
        p_vals = [0.001, 0.04, 0.03, 0.20, 0.50]
        # Sorted p: (0.001, rank 1)->0.005, (0.03, rank 2)->0.075, (0.04, rank 3)->0.066667,
        #           (0.20, rank 4)->0.25, (0.50, rank 5)->0.50
        # Backward cumulative min => rank 2 becomes 0.066667
        q_vals = mod.benjamini_hochberg_fdr(p_vals)
        self.assertEqual(len(q_vals), 5)
        self.assertAlmostEqual(q_vals[0], 0.005, places=9)
        self.assertAlmostEqual(q_vals[2], 0.04 * 5 / 3, places=9)
        self.assertAlmostEqual(q_vals[1], 0.04 * 5 / 3, places=9)
        self.assertAlmostEqual(q_vals[3], 0.25, places=9)
        self.assertAlmostEqual(q_vals[4], 0.50, places=9)
        for q in q_vals:
            self.assertGreaterEqual(q, 0.0)
            self.assertLessEqual(q, 1.0)
        # Monotonicity in sorted p order
        order = sorted(range(len(p_vals)), key=lambda i: p_vals[i])
        for a, b in zip(order, order[1:]):
            self.assertLessEqual(q_vals[a], q_vals[b] + 1e-12)

        # Newey-West HAC: positively autocorrelated series must have smaller |t_NW| than lag=0
        ar_series = [1.0 + math.sin(i / 4.0) for i in range(400)]
        _, t_lag0, _ = mod.newey_west_t_stat(ar_series, max_lag=0)
        _, t_lag12, p_lag12 = mod.newey_west_t_stat(ar_series, max_lag=12)
        self.assertGreater(t_lag0, t_lag12)
        self.assertGreater(t_lag12, 0.0)
        self.assertGreaterEqual(p_lag12, 0.0)
        self.assertLessEqual(p_lag12, 1.0)

        # 200 block-permutation placebo determinism and signal detection
        n = 480
        sigs = [1.0 if (i // 48) % 2 == 0 else -1.0 for i in range(n)]
        rets = [12.0 * s for s in sigs]
        costs = [2.0] * n
        pl1 = mod.block_permutation_placebo(sigs, rets, costs, block_size=48, n_perm=200, seed=mod.PLACEBO_SEED)
        pl2 = mod.block_permutation_placebo(sigs, rets, costs, block_size=48, n_perm=200, seed=mod.PLACEBO_SEED)
        self.assertEqual(pl1, pl2)
        self.assertEqual(pl1["n_permutations"], 200)
        self.assertGreater(pl1["p_placebo"], 0.0)
        self.assertLessEqual(pl1["p_placebo"], 0.05)

    def test_03_accounting_identity_dual_dd_hard21_and_banned_proxies(self) -> None:
        # Banned killed proxies must raise immediately
        for banned in ("xs_rel_strength_24h", "xs_rel_strength_120h"):
            with self.assertRaises(mod.BannedProxyViolationError):
                mod.assert_not_banned_proxy(banned)

        # Build synthetic M5 series where intrabar dip causes DD_B > DD_A, and test signed swap
        t0 = mod.MIN_ALLOWED_UTC_MS + 10 * mod.MS_PER_HOUR
        m5 = mod.BarSeries(
            symbol="SYNTH",
            open_ms=[t0, t0 + 5 * mod.MS_PER_MINUTE, t0 + 10 * mod.MS_PER_MINUTE],
            bid_o=[100.0, 100.0, 101.0],
            bid_h=[100.5, 101.0, 102.0],
            bid_l=[99.8, 92.0, 100.5],  # Deep intrabar adverse excursion on bar 1!
            bid_c=[100.0, 100.8, 101.5],
            ask_o=[100.2, 100.2, 101.2],
            ask_h=[100.7, 101.2, 102.2],
            ask_l=[100.0, 92.2, 100.7],
            ask_c=[100.2, 101.0, 101.7],
        )
        tr_credit = mod.simulate_m5_trade(
            m5=m5, start_idx=0, direction=1, units=1.0, horizon_hours=1,
            sigma_h=0.05, variant="E1", eur_per_price_unit=1.0,
            commission_eur=0.20, slippage_bps_per_side=1.0, term=None,
            calibrated_swap_per_hour=0.15,  # Positive swap credit
        )
        tr_charge = mod.simulate_m5_trade(
            m5=m5, start_idx=0, direction=1, units=1.0, horizon_hours=1,
            sigma_h=0.05, variant="E1", eur_per_price_unit=1.0,
            commission_eur=0.20, slippage_bps_per_side=1.0, term=None,
            calibrated_swap_per_hour=-0.25,  # Negative swap charge
        )
        for tr in (tr_credit, tr_charge):
            expected_net = tr.gross_eur - (tr.spread_cost_eur + tr.commission_eur + tr.slippage_eur - tr.swap_eur)
            self.assertAlmostEqual(tr.net_eur, expected_net, places=12)

        self.assertGreater(tr_credit.swap_eur, 0.0)
        self.assertLess(tr_charge.swap_eur, 0.0)
        self.assertGreater(tr_credit.net_eur, tr_charge.net_eur)

        metrics = mod.compute_portfolio_metrics([tr_credit, tr_charge], initial_equity_eur=300.0)
        self.assertAlmostEqual(metrics["accounting_residual_eur"], 0.0, places=12)
        self.assertTrue(metrics["dd_invariant_ok"])
        self.assertGreater(metrics["dd_b_pct"], metrics["dd_a_pct"])
        # HARD21 must include ALL calendar weeks in the Dev year (including 0-cycle weeks)
        h21 = metrics["hard21"]
        self.assertGreaterEqual(h21["total_calendar_weeks"], 52)
        self.assertGreater(h21["weeks_with_zero_cycles"], 45)
        self.assertEqual(h21["weeks_ge_21_eligible"], 0)
        self.assertFalse(h21["satisfied"])

    def test_04_end_to_end_synthetic_dev_pipeline_and_200_mc_determinism(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            h1_p, m5_p, cyc_p, terms_p = _build_synthetic_dev_dataset(root)
            out1 = root / "out1"
            out2 = root / "out2"

            rep1 = mod.run_ablation_pipeline(
                window="annual_2024_2025",
                h1_path=h1_p, m5_path=m5_p, cycles_path=cyc_p, terms_path=terms_p,
                output_dir=out1, n_mc=200, n_placebo=200,
            )
            rep2 = mod.run_ablation_pipeline(
                window="annual_2024_2025",
                h1_path=h1_p, m5_path=m5_p, cycles_path=cyc_p, terms_path=terms_p,
                output_dir=out2, n_mc=200, n_placebo=200,
            )

            # Determinism across runs
            self.assertEqual(rep1, rep2)
            self.assertEqual(rep1["verdict_epistemic"], "UNDEMONSTRATED")
            self.assertTrue(rep1["oos_guard"]["fail_closed"])
            self.assertEqual(rep1["oos_guard"]["oos_rows_seen"], 0)

            # 200 MC Random-Entry exact matching & p_emp bounds
            for vname in ("Baseline_Stop", "E1", "E2"):
                v = rep1["h3_ablation"]["variants"][vname]
                mc = v["mc_random_entry"]
                self.assertEqual(mc["iterations"], 200)
                self.assertEqual(mc["matched_total_entries"], 12)
                self.assertEqual(
                    mc["matched_entries_per_symbol_horizon"],
                    {"EXEC_FX_A:H16": 4, "EXEC_FX_A:H24": 4, "EXEC_IDX_B:H24": 4},
                )
                self.assertGreater(mc["p_emp"], 0.0)
                self.assertLessEqual(mc["p_emp"], 1.0)
                self.assertIn(v["verdict"], ("KILL", "PROMOTE"))
                self.assertTrue(v["metrics"]["dd_invariant_ok"])
                self.assertAlmostEqual(v["metrics"]["accounting_residual_eur"], 0.0, places=10)
                self.assertEqual(set(v["metrics"]["quarters"].keys()), {"Q1", "Q2", "Q3", "Q4"})

            # H2 generic partition (zero hardcoded symbol names) & absence of killed proxies
            h2 = rep1["h2_ablation"]
            self.assertEqual(h2["partition"]["infeasible_info_sources"], ["INFO_MACRO_X"])
            self.assertEqual(h2["partition"]["executable_300eur"], ["EXEC_FX_A", "EXEC_IDX_B"])
            self.assertGreater(len(h2["hypotheses"]), 0)
            for hyp in h2["hypotheses"]:
                self.assertNotIn(hyp["feature"], mod.BANNED_KILLED_PROXIES)
                self.assertEqual(hyp["placebo"]["n_permutations"], 200)
                self.assertGreaterEqual(hyp["q_bh"], 0.0)
                self.assertLessEqual(hyp["q_bh"], 1.0)
                self.assertIn(hyp["verdict"], ("KILL", "PROMOTE"))

            # Verify JSON & Markdown files exist and contain zero raw bar/cycle dumps
            json_file = out1 / "track_b_h2_h3_ablation.json"
            md_file = out1 / "track_b_h2_h3_ablation.md"
            self.assertTrue(json_file.is_file())
            self.assertTrue(md_file.is_file())
            json_text = json_file.read_text(encoding="utf-8")
            md_text = md_file.read_text(encoding="utf-8")
            for forbidden in ("bid_ticks", "ask_ticks", "R3_CUSTODY_PRIVATE_KEY_PEM", "entry_exec"):
                self.assertNotIn(forbidden, json_text)
                self.assertNotIn(forbidden, md_text)


    def test_05_workflow_profile_track_b_dev_ablation_fail_closed(self) -> None:
        from research.test_mxm_unified_workflows import _run_embedded_plan

        # Valid Dev-only profile call succeeds
        proc, out = _run_embedded_plan(
            "mxm-custody-evaluation-and-research.yml", "technical", "plan",
            {
                "IN_PROFILE": "track_b_dev_ablation_h2_h3",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "annual_2024_2025",
                "IN_RUN_IDS": "",
                "IN_OOS_END": "",
                "IN_STUDY_SCRIPT": "",
            },
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["profile"], "track_b_dev_ablation_h2_h3")
        self.assertEqual(plan["window"], "annual_2024_2025")
        self.assertEqual(plan["executionMode"], "CUSTODY_EVAL")
        self.assertFalse(plan["economicQualification"])
        self.assertEqual(plan["source"]["startUtc"], "2024-10-01")
        self.assertEqual(plan["source"]["endUtc"], "2025-10-01")

        # Fail-closed rejections: OOS window, collection_run_ids, oos_end_utc, study_script, non-canonical engine
        for bad_overrides in (
            {"IN_WINDOW": "oos_2025_2026_present", "IN_RUN_IDS": "12345678901"},
            {"IN_RUN_IDS": "12345678901"},
            {"IN_OOS_END": "2026-01-01"},
            {"IN_STUDY_SCRIPT": "research/custody.py"},
            {"IN_ENGINE": "legacy_paired_symmetric"},
        ):
            env = {
                "IN_PROFILE": "track_b_dev_ablation_h2_h3",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "annual_2024_2025",
                "IN_RUN_IDS": "",
                "IN_OOS_END": "",
                "IN_STUDY_SCRIPT": "",
            }
            env.update(bad_overrides)
            with self.subTest(bad_overrides=bad_overrides):
                p_bad, _ = _run_embedded_plan(
                    "mxm-custody-evaluation-and-research.yml", "technical", "plan", env
                )
                self.assertNotEqual(p_bad.returncode, 0)


if __name__ == "__main__":
    unittest.main()
