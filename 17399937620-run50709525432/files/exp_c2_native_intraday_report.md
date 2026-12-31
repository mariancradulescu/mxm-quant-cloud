# EXP-C2 Native Mxm.Core Intraday Evaluation Report (Dev annual_2024_2025 Only)

- **Single Economic Authority:** Mxm.Core (Wave2Eval C# native) (Python portfolio simulator used: False)
- **Window:** annual_2024_2025 (OOS boundary open < 2025-10-01T00:00:00Z, close <= 2025-10-01T00:00:00Z, oos_rows_seen = 0, fail_closed = True)
- **Universe Symbols:** 17 (AAPL.US, AMD.US, BTCUSD, ETHUSD, EURJPY, EURUSD, GBPUSD, GER40-F, HK50, JPN225-F, NatGas, SpotBrent, SpotCrude, US500, USDJPY, XAGUSD, XAUUSD)
- **Overall Gate Verdict:** **KILL**
- **Epistemic Verdict:** **UNDEMONSTRATED** (Dev-only research; zero OOS certification; zero LIVE/DEMO/Cloud promotion)
- **Permutation Config:** block_48h_sign_flip, n_perm = 1000, seed = 20261221, BH-FDR m = 3

## 1. Portfolio Comparison (100% Native Mxm.Core / Wave2Eval, 300 EUR)

| Arm | Mode | IntradayArm | Status | Cycles (Elig/Tot) | BRUT (EUR) | Spread | Comm | Slip | Swap | AllClosed NET | Eligible NET | PF | DD_A% | DD_B% | HARD21 (>=21 / 0-wk / max) | Q+ | p_emp | q_BH(m=3) | Verdict |
|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|
| arm0_control | CompactAlpha | Arm0ControlCompactAlpha | EVALUATED | 72/99 | +5.35 | 4.09 | 0.17 | 0.49 | +0.36 | +0.96 | -9.58 | 0.765 | 7.53% | 7.60% | 1/47 / 35 / 21 | 2/4 | 0.6563 | CTRL | **CONTROL** |
| arm1_breakout | IntradayArm1Breakout | Arm1IntradayBreakout | EVALUATED | 46/81 | +14.04 | 5.28 | 0.62 | 0.99 | +0.61 | +7.76 | -12.64 | 0.684 | 8.62% | 8.70% | 0/47 / 26 / 9 | 2/4 | 0.7003 | 0.9760 | **KILL** |
| arm2_regime_switch | IntradayArm2RegimeSwitch | Arm2IntradayRegimeSwitch | EVALUATED | 72/102 | +3.10 | 4.03 | 0.85 | 0.88 | +1.67 | -1.00 | -20.28 | 0.440 | 5.32% | 5.39% | 0/47 / 27 / 17 | 0/4 | 0.9760 | 0.9760 | **KILL** |
| arm3_m5_cadence | IntradayArm3FullM5Cadence | Arm3IntradayFullM5Cadence | EVALUATED | 555/560 | -8.23 | 15.03 | 0.40 | 3.48 | +4.76 | -22.38 | -26.77 | 0.779 | 10.61% | 10.69% | 9/47 / 7 / 52 | 1/4 | 0.9281 | 0.9760 | **KILL** |

## 2. Quarterly Distribution (HARD21-Eligible NET EUR)

| Arm | Q1 (24Q4) | Q2 (25Q1) | Q3 (25Q2) | Q4 (25Q3) | Positive Quarters |
|---|---:|---:|---:|---:|---:|
| arm0_control | -10.23 (60) | +1.67 (8) | +1.08 (3) | -2.09 (1) | 2/4 |
| arm1_breakout | -9.99 (14) | -13.31 (8) | +9.34 (20) | +1.33 (4) | 2/4 |
| arm2_regime_switch | -5.15 (40) | -13.45 (15) | -1.23 (12) | -0.46 (5) | 0/4 |
| arm3_m5_cadence | -19.53 (152) | +5.64 (224) | -12.58 (158) | -0.30 (21) | 1/4 |

## 3. Native Decision & Sub-Hour Cadence Telemetry

| Arm | ADMIT | SubHourSteps | NOT_EXEC | NO_NET_EDGE | GRANULARITY | XIXA_WCL | XIXA_HURDLE | SPREAD_SPIKE |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| arm0_control | 25 | 0 | 57091 | 7745 | 2595 | 58 | 6 | 9 |
| arm1_breakout | 31 | 0 | 761 | 184 | 22 | 42 | 30 | 6 |
| arm2_regime_switch | 28 | 0 | 7523 | 2607 | 104 | 56 | 25 | 29 |
| arm3_m5_cadence | 11 | 25723 | 11744 | 1558 | 68 | 58 | 2 | 3 |

## 4. Binary Gate Details per Treatment Arm

- **arm1_breakout (IntradayArm1Breakout / Arm1IntradayBreakout):** **KILL** | BRUT=+14.04 EUR | p_emp=0.7003, p_emp_vs_control=0.5465, q_BH(m=3)=0.9760 | failed_checks=['all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
- **arm2_regime_switch (IntradayArm2RegimeSwitch / Arm2IntradayRegimeSwitch):** **KILL** | BRUT=+3.10 EUR | p_emp=0.9760, p_emp_vs_control=0.7253, q_BH(m=3)=0.9760 | failed_checks=['all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
- **arm3_m5_cadence (IntradayArm3FullM5Cadence / Arm3IntradayFullM5Cadence):** **KILL** | BRUT=-8.23 EUR | p_emp=0.9281, p_emp_vs_control=0.7522, q_BH(m=3)=0.9760 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
