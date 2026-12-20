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


    def test_06_r1_m1_partition_causality_and_fail_closed_w2a(self) -> None:
        # W2a witness: future shock at i >= 100 MUST NOT flip partition for i < 100
        t0 = mod.MIN_ALLOWED_UTC_MS
        n_bars = 140
        open_ms = [t0 + i * mod.MS_PER_HOUR for i in range(n_bars)]

        def make_series(shock: bool) -> dict[str, mod.BarSeries]:
            mids = [100.0 + 0.05 * math.sin(i / 5.0) for i in range(n_bars)]
            if shock:
                for i in range(100, n_bars):
                    mids[i] = 100.0 + (250.0 if i % 2 == 0 else -50.0)
            s = mod.BarSeries(
                symbol="TESTSYM",
                open_ms=open_ms,
                bid_o=[m - 0.01 for m in mids], bid_h=[m + 0.05 for m in mids],
                bid_l=[m - 0.05 for m in mids], bid_c=[m - 0.01 for m in mids],
                ask_o=[m + 0.01 for m in mids], ask_h=[m + 0.07 for m in mids],
                ask_l=[m - 0.03 for m in mids], ask_c=[m + 0.01 for m in mids],
            )
            zero_s = mod.BarSeries(
                symbol="ZERO_MARGIN_SYM",
                open_ms=open_ms,
                bid_o=[1.1] * n_bars, bid_h=[1.11] * n_bars, bid_l=[1.09] * n_bars, bid_c=[1.1] * n_bars,
                ask_o=[1.1002] * n_bars, ask_h=[1.1102] * n_bars, ask_l=[1.0902] * n_bars, ask_c=[1.1002] * n_bars,
            )
            return {"TESTSYM": s, "ZERO_MARGIN_SYM": zero_s}

        terms = {
            "TESTSYM": mod.ContractTerm(
                symbol="TESTSYM", quote_asset="EUR", margin_per_unit_eur=10.0,
                min_units=1.0, step_units=1.0, lot_units=1.0, price_digits=2, pip_position=2,
                commission_type=0, precise_rate_wire=0, min_commission_eur_per_side=0.10,
                pnl_conversion_fee_bps=0.0, swap_calc_type=0, long_swap=0.0, short_swap=0.0,
                swap_period_hours=24.0, triple_swap_weekday=0,
            ),
            "ZERO_MARGIN_SYM": mod.ContractTerm(
                symbol="ZERO_MARGIN_SYM", quote_asset="USD", margin_per_unit_eur=0.0,
                min_units=1000.0, step_units=1000.0, lot_units=100000.0, price_digits=5, pip_position=4,
                commission_type=0, precise_rate_wire=0, min_commission_eur_per_side=0.10,
                pnl_conversion_fee_bps=0.0, swap_calc_type=0, long_swap=0.0, short_swap=0.0,
                swap_period_hours=24.0, triple_swap_weekday=0,
            ),
        }

        h1_clean = make_series(shock=False)
        h1_shock = make_series(shock=True)
        sig_clean = mod.build_causal_h1_sigma_map(h1_clean)
        sig_shock = mod.build_causal_h1_sigma_map(h1_shock)

        # Default warmup prefix AND explicit as_of_ms before shock (i=80) must be bit-identical
        p_clean_def = mod.partition_universe_generic(h1_clean, terms, sig_clean, equity_eur=300.0)
        p_shock_def = mod.partition_universe_generic(h1_shock, terms, sig_shock, equity_eur=300.0)
        self.assertEqual(p_clean_def, p_shock_def)
        self.assertIn("TESTSYM", p_clean_def["executable_300eur"])

        as_of_80 = open_ms[80] + mod.MS_PER_HOUR
        p_clean_80 = mod.partition_universe_generic(h1_clean, terms, sig_clean, equity_eur=300.0, as_of_ms=as_of_80)
        p_shock_80 = mod.partition_universe_generic(h1_shock, terms, sig_shock, equity_eur=300.0, as_of_ms=as_of_80)
        self.assertEqual(p_clean_80, p_shock_80)

        # Fail-closed on margin_min_lot == 0.0
        self.assertFalse(p_clean_def["per_symbol"]["ZERO_MARGIN_SYM"]["feasible_300eur"])
        self.assertIn("ZERO_MARGIN_SYM", p_clean_def["rejected_fail_closed"])
        self.assertNotIn("ZERO_MARGIN_SYM", p_clean_def["executable_300eur"])

        # Fail-closed on equity_eur <= 0
        with self.assertRaises(ValueError):
            mod.partition_universe_generic(h1_clean, terms, sig_clean, equity_eur=0.0)
        with self.assertRaises(ValueError):
            mod.partition_universe_generic(h1_clean, terms, sig_clean, equity_eur=-100.0)

    def test_07_r1_m2_no_1h_close_lookahead_w2b(self) -> None:
        # W2b witness: perturbing the unclosed H1 bar at entry_ms MUST NOT affect sigma_h or quote_to_eur
        t0 = mod.MIN_ALLOWED_UTC_MS
        n = 60
        open_ms = [t0 + i * mod.MS_PER_HOUR for i in range(n)]
        query_idx = 50
        entry_ms = open_ms[query_idx]  # Bar 50 is OPEN (closes at open_ms[50] + 1h)

        def build_fx(perturb_unclosed: bool) -> dict[str, mod.BarSeries]:
            mids = [1.1000 + 0.001 * math.sin(i / 3.0) for i in range(n)]
            if perturb_unclosed:
                mids[query_idx] = 1.8500  # Massive perturbation inside unclosed bar 50
            s = mod.BarSeries(
                symbol="EURUSD", open_ms=open_ms,
                bid_o=[m - 0.0001 for m in mids], bid_h=[m + 0.001 for m in mids],
                bid_l=[m - 0.001 for m in mids], bid_c=[m - 0.0001 for m in mids],
                ask_o=[m + 0.0001 for m in mids], ask_h=[m + 0.0012 for m in mids],
                ask_l=[m - 0.0008 for m in mids], ask_c=[m + 0.0001 for m in mids],
            )
            return {"EURUSD": s}

        h1_a = build_fx(False)
        h1_b = build_fx(True)
        sig_a = mod.build_causal_h1_sigma_map(h1_a)
        sig_b = mod.build_causal_h1_sigma_map(h1_b)

        s_a = mod.lookup_causal_sigma_h(h1_a["EURUSD"], sig_a["EURUSD"], entry_ms, 24)
        s_b = mod.lookup_causal_sigma_h(h1_b["EURUSD"], sig_b["EURUSD"], entry_ms, 24)
        self.assertEqual(s_a, s_b)

        fx_a = mod.estimate_quote_to_eur("USD", h1_a, entry_ms)
        fx_b = mod.estimate_quote_to_eur("USD", h1_b, entry_ms)
        self.assertEqual(fx_a, fx_b)

        # Querying before bar 0 has closed returns causal prior (never peeks at bar 0)
        prior_sig = mod.lookup_causal_sigma_h(h1_a["EURUSD"], sig_a["EURUSD"], open_ms[0], 24)
        self.assertAlmostEqual(prior_sig, mod.DEFAULT_PRIOR_SIGMA_1H * math.sqrt(24), places=12)

    def test_08_r1_m3_mc_direction_swap_and_zero_posthoc_conditioning_w2c(self) -> None:
        # W2c witness: SHORT trade must receive ContractTerm short_swap (+1.0 EUR), NEVER baseline LONG swap (-10.0 EUR)
        t0 = mod.MIN_ALLOWED_UTC_MS + 48 * mod.MS_PER_HOUR
        n_m5 = 400
        m5 = mod.BarSeries(
            symbol="SWAPSYM",
            open_ms=[t0 + i * 5 * mod.MS_PER_MINUTE for i in range(n_m5)],
            bid_o=[100.0] * n_m5, bid_h=[100.1] * n_m5, bid_l=[99.9] * n_m5, bid_c=[100.0] * n_m5,
            ask_o=[100.02] * n_m5, ask_h=[100.12] * n_m5, ask_l=[99.92] * n_m5, ask_c=[100.02] * n_m5,
        )
        term = mod.ContractTerm(
            symbol="SWAPSYM", quote_asset="EUR", margin_per_unit_eur=10.0,
            min_units=1.0, step_units=1.0, lot_units=1.0, price_digits=2, pip_position=0,
            commission_type=0, precise_rate_wire=0, min_commission_eur_per_side=0.10,
            pnl_conversion_fee_bps=0.0, swap_calc_type=0,
            long_swap=-10.0, short_swap=1.0, swap_period_hours=24.0, triple_swap_weekday=0,
        )
        # Direct simulation: LONG gets -10 EUR over 24h, SHORT gets +1 EUR over 24h
        tr_long = mod.simulate_m5_trade(
            m5=m5, start_idx=0, direction=1, units=1.0, horizon_hours=24,
            sigma_h=0.02, variant="Baseline_Stop", eur_per_price_unit=1.0,
            commission_eur=0.20, slippage_bps_per_side=0.0, term=term,
        )
        tr_short = mod.simulate_m5_trade(
            m5=m5, start_idx=0, direction=-1, units=1.0, horizon_hours=24,
            sigma_h=0.02, variant="Baseline_Stop", eur_per_price_unit=1.0,
            commission_eur=0.20, slippage_bps_per_side=0.0, term=term,
        )
        self.assertAlmostEqual(tr_long.swap_eur, -10.0, places=6)
        self.assertAlmostEqual(tr_short.swap_eur, 1.0, places=6)

        # Invariance to baseline exit_reason="STOP_LOSS" & exit_mid mutation (zero post-hoc conditioning)
        h1_bars = {"SWAPSYM": mod.BarSeries(
            symbol="SWAPSYM",
            open_ms=[mod.MIN_ALLOWED_UTC_MS + i * mod.MS_PER_HOUR for i in range(100)],
            bid_o=[100.0] * 100, bid_h=[100.2] * 100, bid_l=[99.8] * 100, bid_c=[100.0] * 100,
            ask_o=[100.02] * 100, ask_h=[100.22] * 100, ask_l=[99.82] * 100, ask_c=[100.02] * 100,
        )}
        sig_map = mod.build_causal_h1_sigma_map(h1_bars)
        cyc_time = mod.BaselineCycle(
            cycle_id="1", symbol="SWAPSYM", horizon_hours=24, direction=1, units=1.0,
            entry_ms=t0, exit_ms=t0 + 24 * mod.MS_PER_HOUR,
            entry_exec=100.02, exit_exec=100.0, entry_mid=100.01, exit_mid=100.01,
            exit_reason="TIME_EXIT", gross_mid_eur=0.0, spread_cost_eur=0.02,
            commission_eur=0.20, swap_eur=-10.0, slippage_eur=0.0, net_eur=-10.22, hard21_eligible=True,
        )
        cyc_stop = mod.BaselineCycle(
            cycle_id="1", symbol="SWAPSYM", horizon_hours=24, direction=1, units=1.0,
            entry_ms=t0, exit_ms=t0 + 24 * mod.MS_PER_HOUR,
            entry_exec=100.02, exit_exec=99.50, entry_mid=100.01, exit_mid=99.51,
            exit_reason="STOP_LOSS", gross_mid_eur=-0.50, spread_cost_eur=0.02,
            commission_eur=0.20, swap_eur=-10.0, slippage_eur=0.0, net_eur=-10.72, hard21_eligible=True,
        )
        res_a = mod.run_h3_ablation(h1_bars, {"SWAPSYM": m5}, [cyc_time], {"SWAPSYM": term}, sig_map, n_mc=40)
        res_b = mod.run_h3_ablation(h1_bars, {"SWAPSYM": m5}, [cyc_stop], {"SWAPSYM": term}, sig_map, n_mc=40)
        self.assertEqual(res_a["variants"]["Baseline_Stop"]["metrics"]["net_eur"],
                         res_b["variants"]["Baseline_Stop"]["metrics"]["net_eur"])
        # MC mean net must reflect ~50/50 mix of LONG (-10 swap) and SHORT (+1 swap), NOT all -10 swap
        mc_mean = res_a["variants"]["Baseline_Stop"]["mc_random_entry"]["net_eur_mean"]
        self.assertGreater(mc_mean, -8.0)

    def test_09_r1_m4_concurrent_multi_symbol_mtm_dd_b_w3c(self) -> None:
        # W3c witness: 2 concurrent open positions each with -40 EUR MTM on 300 EUR equity -> DD_B = 26.67% (> 25%)
        t0 = mod.MIN_ALLOWED_UTC_MS + 10 * mod.MS_PER_HOUR
        t1 = t0 + 4 * mod.MS_PER_HOUR
        tr1 = mod.SimulatedTrade(
            symbol="EURUSD", horizon_hours=4, direction=1, units=1000.0,
            entry_ms=t0, exit_ms=t1, entry_mid=1.10, exit_mid=1.103,
            entry_exec=1.1001, exit_exec=1.1029, exit_reason="TIME_EXIT",
            gross_eur=2.5, spread_cost_eur=0.2, commission_eur=0.2, slippage_eur=0.1,
            swap_eur=0.0, net_eur=2.0, worst_mtm_pnl_eur=-40.0, hard21_eligible=True,
        )
        tr2 = mod.SimulatedTrade(
            symbol="GBPUSD", horizon_hours=4, direction=1, units=1000.0,
            entry_ms=t0, exit_ms=t1, entry_mid=1.30, exit_mid=1.303,
            entry_exec=1.3001, exit_exec=1.3029, exit_reason="TIME_EXIT",
            gross_eur=2.5, spread_cost_eur=0.2, commission_eur=0.2, slippage_eur=0.1,
            swap_eur=0.0, net_eur=2.0, worst_mtm_pnl_eur=-40.0, hard21_eligible=True,
        )
        m = mod.compute_portfolio_metrics([tr1, tr2], initial_equity_eur=300.0)
        self.assertEqual(m["dd_a_pct"], 0.0)
        self.assertAlmostEqual(m["dd_b_pct"], 80.0 / 300.0 * 100.0, places=3)
        self.assertGreater(m["dd_b_pct"], 25.0)
        self.assertTrue(m["dd_invariant_ok"])

    def test_10_r1_minor_fixes_nw_constant_calendar_blocks_and_dynamic_equity_w4a(self) -> None:
        # W4a / R1-m1: constant degenerate series returns fail-closed (mean, 0.0, 1.0)
        mean_c, t_c, p_c = mod.newey_west_t_stat([0.01, 0.01, 0.01, 0.01], max_lag=1)
        self.assertAlmostEqual(mean_c, 0.01, places=12)
        self.assertEqual(t_c, 0.0)
        self.assertEqual(p_c, 1.0)

        # R1-m2: sign-dependent swap in block_permutation_placebo with sparse sig==0 calendar grid
        n = 96
        sigs = [1.0 if i < 24 else (0.0 if i < 48 else -1.0) for i in range(n)]
        rets = [0.0] * n
        base_c = [1.0] * n
        l_sw = [-5.0] * n
        s_sw = [3.0] * n
        pl = mod.block_permutation_placebo(
            sigs, rets, base_c, block_size=48, n_perm=50, seed=123,
            long_swap_bps=l_sw, short_swap_bps=s_sw,
        )
        # Active count = 24 LONG (-6 bps each) + 48 SHORT (+2 bps each) => mean = (-144 + 96) / 72 = -0.666667
        self.assertAlmostEqual(pl["observed_mean_net_bps"], (-144.0 + 96.0) / 72.0, places=5)

        # R1-m3: dynamic quarterly equity carry-forward & workflow evaluate defense-in-depth
        q1_ms = mod.DEV_QUARTERS[0][1] + 5 * mod.MS_PER_HOUR
        q2_ms = mod.DEV_QUARTERS[1][1] + 5 * mod.MS_PER_HOUR
        t_q1 = mod.SimulatedTrade(
            symbol="A", horizon_hours=1, direction=1, units=1.0,
            entry_ms=q1_ms, exit_ms=q1_ms + mod.MS_PER_HOUR,
            entry_mid=10.0, exit_mid=20.0, entry_exec=10.0, exit_exec=20.0,
            exit_reason="TIME_EXIT", gross_eur=10.0, spread_cost_eur=0.0,
            commission_eur=0.0, slippage_eur=0.0, swap_eur=0.0, net_eur=10.0,
            worst_mtm_pnl_eur=0.0, hard21_eligible=True,
        )
        t_q2 = mod.SimulatedTrade(
            symbol="A", horizon_hours=1, direction=1, units=1.0,
            entry_ms=q2_ms, exit_ms=q2_ms + mod.MS_PER_HOUR,
            entry_mid=10.0, exit_mid=15.0, entry_exec=10.0, exit_exec=15.0,
            exit_reason="TIME_EXIT", gross_eur=5.0, spread_cost_eur=0.0,
            commission_eur=0.0, slippage_eur=0.0, swap_eur=0.0, net_eur=5.0,
            worst_mtm_pnl_eur=0.0, hard21_eligible=True,
        )
        pm = mod.compute_portfolio_metrics([t_q1, t_q2], initial_equity_eur=300.0)
        self.assertAlmostEqual(pm["quarters"]["Q1"]["start_equity_eur"], 300.0, places=6)
        self.assertAlmostEqual(pm["quarters"]["Q1"]["end_equity_eur"], 310.0, places=6)
        self.assertAlmostEqual(pm["quarters"]["Q2"]["start_equity_eur"], 310.0, places=6)
        self.assertAlmostEqual(pm["quarters"]["Q2"]["end_equity_eur"], 315.0, places=6)

        wf_src = (Path(__file__).resolve().parent.parent / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml").read_text(encoding="utf-8")
        self.assertIn('plan.get("engine") != "clean_slate_mhtsr"', wf_src)
        self.assertIn('plan.get("studyScript", "") != ""', wf_src)
        self.assertIn('plan.get("economicQualification") is not False', wf_src)


if __name__ == "__main__":
    unittest.main()
