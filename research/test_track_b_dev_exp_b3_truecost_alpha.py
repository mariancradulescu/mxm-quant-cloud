"""Deterministic unit & adversarial tests for Track B EXP-B3 True-Cost Alpha Ablation."""
from __future__ import annotations

import csv
import json
import math
import tempfile
import unittest
from pathlib import Path

from research import track_b_dev_exp_b3_truecost_alpha as exp_b3


def _make_term(
    symbol: str,
    quote_asset: str = "USD",
    min_units: float = 1.0,
    lot_units: float = 1.0,
    commission_type: int = 1,
    precise_rate_wire: int = 0,
    min_commission_type: int = 1,
    precise_minimum_wire: int = 0,
    min_commission_asset: str | None = None,
    long_swap: float = 0.0,
    short_swap: float = 0.0,
    margin_per_unit_eur: float = 8.0,
    pip_position: int = 2,
) -> exp_b3.NativeContractTerm:
    return exp_b3.NativeContractTerm(
        symbol=symbol,
        quote_asset=quote_asset,
        min_units=min_units,
        step_units=min_units,
        max_units=min_units * 1000.0,
        lot_units=lot_units,
        price_digits=pip_position + 1,
        pip_position=pip_position,
        commission_type=commission_type,
        precise_rate_wire=precise_rate_wire,
        min_commission_type=min_commission_type,
        precise_minimum_wire=precise_minimum_wire,
        min_commission_asset=min_commission_asset,
        pnl_conversion_fee_bps=0,
        swap_calc_type=0,
        long_swap=long_swap,
        short_swap=short_swap,
        swap_period_hours=24,
        triple_swap_weekday=3,
        charge_swap_at_weekends=False,
        margin_per_unit_eur=margin_per_unit_eur,
    )


def _make_bar_series(
    symbol: str,
    start_ms: int,
    step_ms: int,
    count: int,
    base_price: float = 100.0,
    spread: float = 0.04,
    drift: float = 0.0,
    wave_amp: float = 0.3,
) -> exp_b3.BarSeries:
    open_ms, bo, bh, bl, bc, ao, ah, al, ac = [], [], [], [], [], [], [], [], []
    p = base_price
    for i in range(count):
        ts = start_ms + i * step_ms
        delta = drift + wave_amp * math.sin(i * 0.27)
        p_next = max(1.0, p + delta)
        hi = max(p, p_next) + 0.15
        lo = max(0.5, min(p, p_next) - 0.15)
        hs = 0.5 * spread
        open_ms.append(ts)
        bo.append(p - hs)
        bh.append(hi - hs)
        bl.append(lo - hs)
        bc.append(p_next - hs)
        ao.append(p + hs)
        ah.append(hi + hs)
        al.append(lo + hs)
        ac.append(p_next + hs)
        p = p_next
    return exp_b3.BarSeries(symbol, open_ms, bo, bh, bl, bc, ao, ah, al, ac)


class TestExpB3NativeBrokerCostParity(unittest.TestCase):
    """Exact 1-to-1 parity with src/Mxm.Core/NativeBrokerContractCosts.cs."""

    def test_commission_free_cfd_returns_exact_zero_eur(self) -> None:
        # ETHUSD / SpotCrude / SpotBrent / US500 on Pepperstone Razor: rate=0, min=0 -> 0.00 EUR!
        for sym in ("ETHUSD", "SpotCrude", "SpotBrent", "US500"):
            term = _make_term(sym, commission_type=1, precise_rate_wire=0, precise_minimum_wire=0)
            one_side = exp_b3.compute_native_contract_commission_one_side_eur(
                term, units=0.01, executable_price=2500.0, quote_debit_to_eur=0.92, usd_to_eur=0.92
            )
            rt = exp_b3.compute_native_round_trip_commission_eur(
                term, units=0.01, direction=1,
                entry_bid=2499.0, entry_ask=2501.0, exit_bid=2510.0, exit_ask=2512.0,
                quote_debit_to_eur=0.92, usd_to_eur=0.92,
            )
            self.assertEqual(one_side, 0.0, f"{sym} must have exact 0.00 EUR commission")
            self.assertEqual(rt, 0.0, f"{sym} must have exact 0.00 EUR round-trip commission")

    def test_commission_type_1_usd_per_million(self) -> None:
        # 35 USD per million USD notional -> PreciseRateWire = 35 * 1e8
        term = _make_term("EURUSD", quote_asset="USD", min_units=1000.0, lot_units=100_000.0,
                          commission_type=1, precise_rate_wire=3_500_000_000, precise_minimum_wire=0)
        fee = exp_b3.compute_native_contract_commission_one_side_eur(
            term, units=1000.0, executable_price=1.10, quote_debit_to_eur=0.9090909, usd_to_eur=0.9090909
        )
        expected = (35.0 / 1_000_000.0) * 1.10 * 0.9090909 * 1000.0
        self.assertAlmostEqual(fee, expected, places=12)

    def test_commission_type_2_usd_per_lot(self) -> None:
        # 3.5 USD per lot (100_000 units), min lot 1000 units -> 0.035 USD * usd_to_eur
        term = _make_term("GBPUSD", quote_asset="USD", min_units=1000.0, lot_units=100_000.0,
                          commission_type=2, precise_rate_wire=350_000_000, precise_minimum_wire=0)
        fee = exp_b3.compute_native_contract_commission_one_side_eur(
            term, units=1000.0, executable_price=1.30, quote_debit_to_eur=0.92, usd_to_eur=0.92
        )
        expected = (3.5 / 100_000.0) * 0.92 * 1000.0
        self.assertAlmostEqual(fee, expected, places=12)

    def test_commission_type_3_percentage_of_value(self) -> None:
        # NativeBrokerContractCosts.cs:159 -> (PreciseRateWire / 100000 / 100) * price * quoteToEur * units
        term = _make_term("AAPL.US", quote_asset="USD", min_units=0.1, lot_units=1.0,
                          commission_type=3, precise_rate_wire=20_000, precise_minimum_wire=0)
        fee = exp_b3.compute_native_contract_commission_one_side_eur(
            term, units=0.1, executable_price=220.0, quote_debit_to_eur=0.92, usd_to_eur=0.92
        )
        expected = (20_000.0 / 100_000.0 / 100.0) * 220.0 * 0.92 * 0.1
        self.assertAlmostEqual(fee, expected, places=12)

    def test_commission_type_4_quote_ccy_per_lot_and_min_floor(self) -> None:
        # 2.0 EUR per lot, minimum floor 0.02 USD converted via usd_to_eur
        term = _make_term("AAPL.US", quote_asset="USD", min_units=0.01, lot_units=1.0,
                          commission_type=4, precise_rate_wire=200_000_000,
                          min_commission_type=1, precise_minimum_wire=2_000_000, min_commission_asset="USD")
        fee = exp_b3.compute_native_contract_commission_one_side_eur(
            term, units=0.01, executable_price=200.0, quote_debit_to_eur=0.92, usd_to_eur=0.92
        )
        linear = (2.0 / 1.0) * 0.92 * 0.01
        floor = (2_000_000 / 1e8) * 0.92
        self.assertAlmostEqual(fee, max(linear, floor), places=12)

    def test_fail_closed_invalid_commission_type(self) -> None:
        bad = _make_term("BAD", commission_type=9, precise_rate_wire=100)
        with self.assertRaises(ValueError):
            exp_b3.compute_native_contract_commission_one_side_eur(bad, 1.0, 100.0, 0.92, 0.92)


class TestExpB3OosGuardAndCausality(unittest.TestCase):
    """Fail-closed OOS boundary guard + zero look-ahead guarantees (R1-M1, R1-M2, H4 M5)."""

    def test_oos_boundary_fail_closed(self) -> None:
        exp_b3.assert_dev_window_name("annual_2024_2025")
        exp_b3.assert_dev_timestamp_ms(exp_b3.DEV_START_MS)
        exp_b3.assert_dev_timestamp_ms(exp_b3.DEV_END_MS - 1)
        with self.assertRaises(exp_b3.OosBoundaryViolationError):
            exp_b3.assert_dev_window_name("oos_2025_2026_present")
        with self.assertRaises(exp_b3.OosBoundaryViolationError):
            exp_b3.assert_dev_timestamp_ms(exp_b3.DEV_END_MS)
        with self.assertRaises(exp_b3.OosBoundaryViolationError):
            exp_b3.assert_dev_timestamp_ms(exp_b3.DEV_START_MS - 1)

    def test_csv_loader_rejects_oos_row(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "h1.csv"
            with open(p, "w", newline="", encoding="utf-8") as f:
                w = csv.writer(f)
                w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c"])
                w.writerow(["ETHUSD", exp_b3.DEV_END_MS, 2000, 2010, 1990, 2005, 2001, 2011, 1991, 2006])
            with self.assertRaises(exp_b3.OosBoundaryViolationError):
                exp_b3.load_bid_ask_csv(p, "h1")

    def test_zero_lookahead_partition_and_causal_lookup(self) -> None:
        h1_a = {"ETHUSD": _make_bar_series("ETHUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_HOUR, 200, base_price=2000.0)}
        h1_b = {"ETHUSD": _make_bar_series("ETHUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_HOUR, 200, base_price=2000.0)}
        # Mutate bars after warmup (bar 60+) wildly in h1_b
        for i in range(60, 200):
            h1_b["ETHUSD"].bid_c[i] *= 5.0
            h1_b["ETHUSD"].ask_c[i] *= 5.0
        terms = {"ETHUSD": _make_term("ETHUSD", min_units=0.01, margin_per_unit_eur=800.0)}
        sig_a = {"ETHUSD": exp_b3.compute_causal_sigma_1h(h1_a["ETHUSD"])}
        sig_b = {"ETHUSD": exp_b3.compute_causal_sigma_1h(h1_b["ETHUSD"])}
        part_a = exp_b3.partition_universe_generic(h1_a, terms, sig_a, 300.0)
        part_b = exp_b3.partition_universe_generic(h1_b, terms, sig_b, 300.0)
        self.assertEqual(part_a["per_symbol"]["ETHUSD"], part_b["per_symbol"]["ETHUSD"])

        # R1-M2: at bar-open ts = open_ms[60], bar 60 is NOT closed yet -> must match h1_a!
        ts_60 = h1_a["ETHUSD"].open_ms[60]
        self.assertEqual(
            exp_b3.lookup_causal_sigma_h(h1_a["ETHUSD"], sig_a["ETHUSD"], ts_60, 24),
            exp_b3.lookup_causal_sigma_h(h1_b["ETHUSD"], sig_b["ETHUSD"], ts_60, 24),
        )

    def test_zero_lookahead_m5_microstructure_features(self) -> None:
        m5_a = _make_bar_series("ETHUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_M5, 120, base_price=2000.0, spread=1.0)
        m5_b = _make_bar_series("ETHUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_M5, 120, base_price=2000.0, spread=1.0)
        h1 = _make_bar_series("ETHUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_HOUR, 12, base_price=2000.0, spread=1.0)
        sig1 = exp_b3.compute_causal_sigma_1h(h1)
        # Mutate M5 bars >= 51 dramatically in m5_b
        for i in range(51, 120):
            m5_b.bid_c[i] *= 3.0
            m5_b.ask_c[i] *= 3.5
            m5_b.bid_h[i] *= 4.0
        fa = exp_b3.compute_causal_m5_features(m5_a, h1, sig1)
        fb = exp_b3.compute_causal_m5_features(m5_b, h1, sig1)
        for k in ("tick_imbalance_M5", "spread_compression_session", "rv_M5_H1_ratio", "ret_1h_sign"):
            self.assertEqual(fa[k][:51], fb[k][:51], f"Look-ahead leak in {k}!")


class TestExpB3AccountingStatsAndGate(unittest.TestCase):
    """Exact accounting, multi-position DD_A <= DD_B, HAC fail-closed, BH-FDR, binary gate."""

    def test_accounting_and_simultaneous_mtm_dd_b(self) -> None:
        t0 = exp_b3.DEV_START_MS + 10 * exp_b3.MS_PER_HOUR
        t1 = t0 + exp_b3.MS_PER_HOUR
        t2 = t1 + exp_b3.MS_PER_HOUR
        tr1 = exp_b3.SimulatedTrade(
            symbol="ETHUSD", direction=1, units=0.01, entry_ms=t0, exit_ms=t2, horizon_hours=2,
            entry_mid=2000, exit_mid=2010, entry_exec=2001, exit_exec=2009, exit_reason="TIME_EXIT",
            gross_eur=5.0, spread_eur=1.0, commission_eur=0.0, slippage_eur=0.1, swap_eur=0.2,
            net_eur=4.1, notional_eur=20.0, margin_eur=8.0,
            mtm_points=[(t0, -15.0), (t1, -20.0)],
        )
        tr2 = exp_b3.SimulatedTrade(
            symbol="SpotCrude", direction=-1, units=1.0, entry_ms=t0, exit_ms=t2, horizon_hours=2,
            entry_mid=70, exit_mid=69, entry_exec=69.9, exit_exec=69.1, exit_reason="TIME_EXIT",
            gross_eur=6.0, spread_eur=0.5, commission_eur=0.0, slippage_eur=0.1, swap_eur=0.1,
            net_eur=5.5, notional_eur=70.0, margin_eur=8.0,
            mtm_points=[(t0, -10.0), (t1, -25.0)],
        )
        m = exp_b3.compute_portfolio_metrics([tr1, tr2], initial_equity_eur=300.0)
        self.assertAlmostEqual(m["accounting_residual_eur"], 0.0, places=8)
        # Simultaneous worst MTM at t1 is -20 + -25 = -45 EUR -> DD_B = 45/300 = 15% > DD_A = 0%
        self.assertEqual(m["dd_a_pct"], 0.0)
        self.assertAlmostEqual(m["dd_b_pct"], 15.0, places=4)
        self.assertLessEqual(m["dd_a_pct"], m["dd_b_pct"])
        self.assertEqual(m["hard21"]["total_weeks"], 53)
        self.assertEqual(m["hard21"]["zero_cycle_weeks"], 52)

    def test_newey_west_fail_closed_and_bh_fdr_and_banned_proxies(self) -> None:
        mean, t_val, p_val = exp_b3.newey_west_t_stat([1.0, 1.0, 1.0, 1.0, 1.0])
        self.assertEqual((mean, t_val, p_val), (1.0, 0.0, 1.0))
        q = exp_b3.benjamini_hochberg([0.005, 0.02, 0.50, 0.90])
        self.assertAlmostEqual(q[0], 0.02, places=6)
        self.assertAlmostEqual(q[1], 0.04, places=6)
        with self.assertRaises(ValueError):
            exp_b3.assert_no_banned_proxies(["F_lead_12h", "xs_rel_strength_24h"])

    def test_binary_gate_strict_all_six_criteria(self) -> None:
        good_port = {"net_eur": 20.0, "pf": 1.25, "positive_quarters": 3, "dd_b_pct": 12.0}
        good_mc = {"p_emp": 0.02}
        self.assertEqual(exp_b3.evaluate_binary_gate(0.03, good_port, good_mc)["verdict"], "PROMOTE")
        # Violating any single criterion -> KILL
        self.assertEqual(exp_b3.evaluate_binary_gate(0.06, good_port, good_mc)["verdict"], "KILL")
        self.assertEqual(exp_b3.evaluate_binary_gate(0.03, {**good_port, "net_eur": 15.0}, good_mc)["verdict"], "KILL")
        self.assertEqual(exp_b3.evaluate_binary_gate(0.03, {**good_port, "pf": 1.14}, good_mc)["verdict"], "KILL")
        self.assertEqual(exp_b3.evaluate_binary_gate(0.03, {**good_port, "positive_quarters": 2}, good_mc)["verdict"], "KILL")
        self.assertEqual(exp_b3.evaluate_binary_gate(0.03, {**good_port, "dd_b_pct": 25.0}, good_mc)["verdict"], "KILL")
        self.assertEqual(exp_b3.evaluate_binary_gate(0.03, good_port, {"p_emp": 0.06})["verdict"], "KILL")


class TestExpB3EndToEndSynthetic(unittest.TestCase):
    """End-to-end synthetic Dev test covering all 15 H2 + 9 H4 + 4 Ablation #3 variants."""

    def test_end_to_end_run_exp_b3(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            h1_path = root / "h1_bid_ask.csv"
            m5_path = root / "m5_bid_ask.csv"
            terms_path = root / "terms.normalized.json"
            out_dir = root / "out"

            # 1 executable CFD (0 commission) + 1 executable equity CFD + 1 infeasible info leader
            n_h1 = 160
            n_m5 = n_h1 * 12
            syms_cfg = [
                ("ETHUSD", 2000.0, 0.5, 0.01, 800.0, 1, 0, 0, 0.2, -0.5),
                ("SpotCrude", 70.0, 0.02, 1.0, 8.0, 1, 0, 0, 0.5, -0.2),
                ("BTCUSD", 60000.0, 10.0, 0.01, 27000.0, 1, 0, 0, 0.0, 0.0),
            ]
            with open(h1_path, "w", newline="", encoding="utf-8") as fh1, \
                 open(m5_path, "w", newline="", encoding="utf-8") as fm5:
                wh1 = csv.writer(fh1)
                wm5 = csv.writer(fm5)
                hdr = ["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c"]
                wh1.writerow(hdr)
                wm5.writerow(hdr)
                for sym, px, spr, *_ in syms_cfg:
                    s_h1 = _make_bar_series(sym, exp_b3.DEV_START_MS, exp_b3.MS_PER_HOUR, n_h1, base_price=px, spread=spr)
                    for i in range(len(s_h1)):
                        wh1.writerow([sym, s_h1.open_ms[i], s_h1.bid_o[i], s_h1.bid_h[i], s_h1.bid_l[i], s_h1.bid_c[i],
                                      s_h1.ask_o[i], s_h1.ask_h[i], s_h1.ask_l[i], s_h1.ask_c[i]])
                    s_m5 = _make_bar_series(sym, exp_b3.DEV_START_MS, exp_b3.MS_PER_M5, n_m5, base_price=px, spread=spr)
                    for i in range(len(s_m5)):
                        wm5.writerow([sym, s_m5.open_ms[i], s_m5.bid_o[i], s_m5.bid_h[i], s_m5.bid_l[i], s_m5.bid_c[i],
                                      s_m5.ask_o[i], s_m5.ask_h[i], s_m5.ask_l[i], s_m5.ask_c[i]])

            terms_payload = {
                "schema": "mxm.wave2.terms.normalized.v2",
                "symbols": [
                    {
                        "symbol": sym,
                        "marginPerUnitEur": m_eur,
                        "priceDigits": 2,
                        "contract": {
                            "Symbol": sym,
                            "QuoteAsset": "USD",
                            "MinimumUnits": min_u,
                            "VolumeStepUnits": min_u,
                            "MaximumUnits": min_u * 1000,
                            "LotUnits": 1.0,
                            "CommissionType": ct,
                            "PreciseRateWire": rate_w,
                            "MinimumCommissionType": 1,
                            "PreciseMinimumWire": min_w,
                            "MinimumCommissionAsset": None,
                            "PnlConversionFeeBps": 0,
                            "SwapCalculationType": 0,
                            "LongSwap": l_sw,
                            "ShortSwap": s_sw,
                            "PipPosition": 2,
                            "SwapPeriodHours": 24,
                        },
                    }
                    for sym, _, _, min_u, m_eur, ct, rate_w, min_w, l_sw, s_sw in syms_cfg
                ],
            }
            terms_path.write_text(json.dumps(terms_payload), encoding="utf-8")

            rep = exp_b3.run_exp_b3(
                window="annual_2024_2025",
                h1_path=h1_path,
                m5_path=m5_path,
                terms_path=terms_path,
                output_dir=out_dir,
                n_perm=20,
                n_mc=20,
                seed=20261221,
            )
            self.assertEqual(rep["verdict_epistemic"], "UNDEMONSTRATED")
            self.assertEqual(rep["oos_guard"]["oos_rows_seen"], 0)
            self.assertEqual(rep["h2_corrected"]["family_size_m"], 15)
            self.assertEqual(rep["h4_microstructure"]["family_size_m"], 9)
            self.assertEqual(len(rep["ablation3_carry_and_ranking"]["variants"]), 4)
            # Commission-free CFDs MUST have exact 0.0 commission in portfolio!
            self.assertEqual(rep["h2_corrected"]["best_portfolio_300eur"]["commission_eur"], 0.0)
            self.assertTrue((out_dir / "track_b_exp_b3_truecost_alpha.json").is_file())
            self.assertTrue((out_dir / "track_b_exp_b3_truecost_alpha.md").is_file())



class TestExpB3R2AuditRemediations(unittest.TestCase):
    """Dedicated adversarial regression witnesses for R1-M1, R1-M2, R1-m1, R1-m2, R1-I3, R1-I2."""

    def test_r1_m1_no_future_exit_price_leak_in_port_candidates_and_ranking(self) -> None:
        # W2c: CommissionType=1 (USD/1M notional) depends on executable price;
        # mutating future bars (b1/a1 at t + H) MUST NOT leak into port_candidates true_cost_bps!
        m5_a = _make_bar_series("EURUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_M5, 160, base_price=1.10, spread=0.0002, wave_amp=0.002)
        m5_b = _make_bar_series("EURUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_M5, 160, base_price=1.10, spread=0.0002, wave_amp=0.002)
        h1_a = _make_bar_series("EURUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_HOUR, 20, base_price=1.10, spread=0.0002, wave_amp=0.002)
        h1_b = _make_bar_series("EURUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_HOUR, 20, base_price=1.10, spread=0.0002, wave_amp=0.002)
        # Perturb future M5 bars >= 70 by +25% in m5_b (strictly after entry bars < 70)
        t_cut = m5_a.open_ms[70]
        for i in range(70, 160):
            m5_b.bid_o[i] *= 1.25
            m5_b.bid_h[i] *= 1.25
            m5_b.bid_l[i] *= 1.25
            m5_b.bid_c[i] *= 1.25
            m5_b.ask_o[i] *= 1.25
            m5_b.ask_h[i] *= 1.25
            m5_b.ask_l[i] *= 1.25
            m5_b.ask_c[i] *= 1.25

        terms = {
            "EURUSD": _make_term(
                "EURUSD", quote_asset="USD", min_units=1000.0, lot_units=100_000.0,
                commission_type=1, precise_rate_wire=3_500_000_000, margin_per_unit_eur=0.03,
            )
        }
        sig_a = {"EURUSD": exp_b3.compute_causal_sigma_1h(h1_a)}
        sig_b = {"EURUSD": exp_b3.compute_causal_sigma_1h(h1_b)}
        part = {"executable_300eur": ["EURUSD"], "infeasible_info_sources": []}

        res_a = exp_b3.run_h4_microstructure({"EURUSD": h1_a}, {"EURUSD": m5_a}, terms, sig_a, part, n_perm=10, n_mc=5)
        res_b = exp_b3.run_h4_microstructure({"EURUSD": h1_b}, {"EURUSD": m5_b}, terms, sig_b, part, n_perm=10, n_mc=5)
        cands_a = [c for c in res_a["_best_candidates"] if c[0] < t_cut]
        cands_b = [c for c in res_b["_best_candidates"] if c[0] < t_cut]
        self.assertEqual(cands_a, cands_b, "Future b1/a1 leaked into causal port_candidates true_cost_bps!")

    def test_r1_m2_global_24_gate_enforced_and_no_cross_family_polling(self) -> None:
        # W3d: local q_bh <= 0.05 MUST STILL KILL if q_bh_global_24 > 0.05!
        good_port = {"net_eur": 30.0, "pf": 1.40, "positive_quarters": 4, "dd_b_pct": 10.0}
        good_mc = {"p_emp": 0.01}
        g_fail = exp_b3.evaluate_binary_gate(0.0447, good_port, good_mc, q_bh_global_24=0.1194)
        self.assertEqual(g_fail["verdict"], "KILL")
        self.assertFalse(g_fail["checks"]["q_bh_global_24_le_0_05"])
        g_pass = exp_b3.evaluate_binary_gate(0.02, good_port, good_mc, q_bh_global_24=0.0479)
        self.assertEqual(g_pass["verdict"], "PROMOTE")

        # Ablation #3 binds strictly to source_hypothesis & source_q_bh_global_24
        ab3 = exp_b3.run_ablation3_carry_and_ranking(
            candidates=[], best_q_bh=0.04, best_q_bh_global_24=0.12,
            source_hypothesis="F_lead_24h@48h", m5_bars={}, h1_bars={},
            sigma_1h_map={}, terms={}, n_mc=5,
        )
        self.assertEqual(ab3["source_hypothesis"], "F_lead_24h@48h")
        self.assertAlmostEqual(ab3["source_q_bh_global_24"], 0.12, places=6)
        self.assertEqual(ab3["verdict"], "KILL")

    def test_r1_m1_minor_nonfinite_and_zero_lot_units_fail_closed(self) -> None:
        # W1b: NaN/Inf operands & lot_units <= 0 on CommissionType in (2, 4) must raise ValueError
        t1 = _make_term("EURUSD", commission_type=1, precise_rate_wire=3_500_000_000)
        for bad_u in (float("nan"), float("inf"), float("-inf")):
            with self.assertRaises(ValueError):
                exp_b3.compute_native_contract_commission_one_side_eur(t1, bad_u, 1.10, 0.92, 0.92)
        for ct in (2, 4):
            t_zero_lot = _make_term("GBPUSD", lot_units=0.0, commission_type=ct, precise_rate_wire=350_000_000)
            with self.assertRaises(ValueError):
                exp_b3.compute_native_contract_commission_one_side_eur(t_zero_lot, 1000.0, 1.30, 0.92, 0.92)

    def test_r1_m2_minor_swap_calc_type_fail_closed_and_entry_bar_stop(self) -> None:
        bad_swap = exp_b3.NativeContractTerm(
            symbol="BADSWAP", quote_asset="USD", min_units=1.0, step_units=1.0, max_units=100.0,
            lot_units=1.0, price_digits=2, pip_position=2, commission_type=1, precise_rate_wire=0,
            min_commission_type=1, precise_minimum_wire=0, min_commission_asset=None,
            pnl_conversion_fee_bps=0, swap_calc_type=2, long_swap=-1.0, short_swap=1.0,
            swap_period_hours=24, triple_swap_weekday=3, charge_swap_at_weekends=False,
            margin_per_unit_eur=8.0,
        )
        with self.assertRaises(ValueError):
            exp_b3.compute_swap_eur_exact_fractional(bad_swap, 1, 24.0, 100.0, 1.0)
        with self.assertRaises(ValueError):
            exp_b3.compute_swap_bps_per_day(bad_swap, 1, 100.0)

        # Conservative intrabar catastrophe stop on entry bar start_idx
        m5 = _make_bar_series("ETHUSD", exp_b3.DEV_START_MS, exp_b3.MS_PER_M5, 10, base_price=100.0, spread=0.04)
        m5.bid_l[0] = 80.0  # crashes far below 3*sigma catastrophe stop on bar 0
        term = _make_term("ETHUSD", min_units=1.0, commission_type=1, precise_rate_wire=0)
        tr = exp_b3.simulate_m5_trade_truecost(m5, 0, 1, 1.0, 4, 0.01, term, 0.92, 0.92)
        self.assertIsNotNone(tr)
        self.assertEqual(tr.exit_reason, "CATASTROPHE_STOP")
        self.assertEqual(tr.exit_ms, m5.open_ms[0])

    def test_r1_i3_and_i2_default_n_perm_500_and_m5_proxy_label(self) -> None:
        self.assertEqual(exp_b3.DEFAULT_N_PERM, 500)
        self.assertLessEqual(24.0 / (exp_b3.DEFAULT_N_PERM + 1.0), 0.05)

if __name__ == "__main__":
    unittest.main()
