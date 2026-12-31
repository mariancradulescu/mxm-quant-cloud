# EXP-C3 Native Mxm.Core Trend Cadence Evaluation Report (Dev annual_2024_2025 Only)

- **Single Economic Authority:** Mxm.Core (Wave2Eval C# native) (Python portfolio simulator used: False)
- **Window:** annual_2024_2025 (OOS boundary open < 2025-10-01T00:00:00Z, close <= 2025-10-01T00:00:00Z, oos_rows_seen = 0, fail_closed = True)
- **Universe Symbols:** 25 (AAPL.US, AMD.US, AMZN.US, BTCUSD, ETHUSD, EURJPY, EURUSD, GBPUSD, GER40-F, GOOGL.US, HK50, INTC.US, JPM.US, JPN225-F, NVDA.US, NatGas, PLTR.US, SpotBrent, SpotCrude, US500, USDHKD, USDJPY, XAGUSD, XAUUSD, XOM.US)
- **Overall Gate Verdict:** **KILL**
- **Epistemic Verdict:** **UNDEMONSTRATED** (Dev-only research; zero OOS certification; zero LIVE/DEMO/Cloud promotion)
- **Permutation Config:** block_48h_sign_flip (economic_eligible), n_perm = 1000, seed = 20261221, BH-FDR m = 3

## 1. Portfolio Comparison (100% Native Mxm.Core / Wave2Eval, 300 EUR)

| Arm | Mode | IntradayArm | Status | Cycles (H21/Econ/Tot) | BRUT (EUR) | Spread | Comm | Slip | Swap | AllClosed NET | Eligible NET | FullExit NET | Partial (n / EUR) | PF | DD_A% | DD_B% | HARD21 (>=21 / 0-wk / max) | Q+ | p_emp | q_BH(m=3) | Verdict |
|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|---:|---:|---:|---|
| arm0_control | CompactAlpha | Arm0ControlCompactAlpha | EVALUATED | 84/97/97 | -34.29 | 3.63 | 0.57 | 0.52 | +0.16 | -38.85 | -38.85 | -42.64 | 13 / +3.79 | 0.457 | 13.23% | 13.23% | 1/47 / 38 / 25 | 0/4 | 0.9191 | CTRL | **CONTROL** |
| arm1_trend_m30 | IntradayC3TrendM30 | Arm4C3TrendM30 | EVALUATED | 188/192/192 | -21.71 | 5.74 | 1.51 | 1.08 | +0.59 | -29.44 | -29.44 | -30.47 | 4 / +1.03 | 0.567 | 12.82% | 12.83% | 0/47 / 9 / 20 | 2/4 | 0.9351 | 0.9700 | **KILL** |
| arm2_trend_m15 | IntradayC3TrendM15 | Arm5C3TrendM15 | EVALUATED | 186/194/194 | -17.50 | 4.76 | 1.72 | 1.18 | +0.10 | -25.07 | -25.07 | -31.52 | 8 / +6.45 | 0.557 | 9.20% | 9.21% | 1/47 / 12 / 27 | 0/4 | 0.9700 | 0.9700 | **KILL** |
| arm3_trend_m15_cooldown | IntradayC3TrendM15Cooldown | Arm6C3TrendM15Cooldown | EVALUATED | 154/170/170 | -7.38 | 4.96 | 1.28 | 1.16 | +0.10 | -14.68 | -14.68 | -28.10 | 16 / +13.42 | 0.700 | 8.16% | 8.25% | 1/47 / 15 / 21 | 1/4 | 0.8741 | 0.9700 | **KILL** |

## 2. Quarterly Distribution (Economic-Eligible NET EUR)

| Arm | Q1 (24Q4) | Q2 (25Q1) | Q3 (25Q2) | Q4 (25Q3) | Positive Quarters |
|---|---:|---:|---:|---:|---:|
| arm0_control | -30.10 (87) | -1.09 (5) | -7.66 (5) | +0.00 (0) | 0/4 |
| arm1_trend_m30 | -26.49 (24) | -9.23 (70) | +5.22 (83) | +1.06 (15) | 2/4 |
| arm2_trend_m15 | -2.62 (24) | -6.77 (80) | -13.62 (72) | -2.06 (18) | 0/4 |
| arm3_trend_m15_cooldown | -2.39 (24) | -4.26 (68) | -15.21 (57) | +7.19 (21) | 1/4 |

## 3. Native Decision, Cadence & Cooldown Telemetry

| Arm | ADMIT | Cadence(m) | Cooldown(m) | CooldownSuppressed | SubHourSteps | NOT_EXEC | NO_NET_EDGE | GRANULARITY | XIXA_WCL | XIXA_HURDLE | SPREAD_SPIKE |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| arm0_control | 17 | 60 | 0 | 0 | 0 | 56066 | 10653 | 5605 | 20 | 5 | 249 |
| arm1_trend_m30 | 9 | 30 | 0 | 0 | 8573 | 1123 | 252 | 42 | 39 | 0 | 17 |
| arm2_trend_m15 | 9 | 15 | 0 | 0 | 25723 | 1193 | 133 | 6 | 4 | 0 | 27 |
| arm3_trend_m15_cooldown | 13 | 15 | 120 | 1041 | 25723 | 507 | 120 | 4 | 4 | 0 | 22 |

## 4. Binary Gate Details per Treatment Arm

- **arm1_trend_m30 (IntradayC3TrendM30 / Arm4C3TrendM30):** **KILL** | BRUT=-21.71 EUR | EligibleNET=-29.44 EUR (FullExit=-30.47, Partial=4/+1.03) | p_emp=0.9351, p_emp_vs_control=0.3936, q_BH(m=3)=0.9700 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
- **arm2_trend_m15 (IntradayC3TrendM15 / Arm5C3TrendM15):** **KILL** | BRUT=-17.50 EUR | EligibleNET=-25.07 EUR (FullExit=-31.52, Partial=8/+6.45) | p_emp=0.9700, p_emp_vs_control=0.3217, q_BH(m=3)=0.9700 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
- **arm3_trend_m15_cooldown (IntradayC3TrendM15Cooldown / Arm6C3TrendM15Cooldown):** **KILL** | BRUT=-7.38 EUR | EligibleNET=-14.68 EUR (FullExit=-28.10, Partial=16/+13.42) | p_emp=0.8741, p_emp_vs_control=0.2148, q_BH(m=3)=0.9700 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
