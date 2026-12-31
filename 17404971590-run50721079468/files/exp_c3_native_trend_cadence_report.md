# EXP-C3 Native Mxm.Core Trend Cadence Evaluation Report (Dev annual_2024_2025 Only)

- **Single Economic Authority:** Mxm.Core (Wave2Eval C# native) (Python portfolio simulator used: False)
- **Window:** annual_2024_2025 (OOS boundary open < 2025-10-01T00:00:00Z, close <= 2025-10-01T00:00:00Z, oos_rows_seen = 0, fail_closed = True)
- **Universe Symbols:** 17 (AAPL.US, AMD.US, BTCUSD, ETHUSD, EURJPY, EURUSD, GBPUSD, GER40-F, HK50, JPN225-F, NatGas, SpotBrent, SpotCrude, US500, USDJPY, XAGUSD, XAUUSD)
- **Overall Gate Verdict:** **KILL**
- **Epistemic Verdict:** **UNDEMONSTRATED** (Dev-only research; zero OOS certification; zero LIVE/DEMO/Cloud promotion)
- **Permutation Config:** block_48h_sign_flip (economic_eligible), n_perm = 1000, seed = 20261221, BH-FDR m = 3

## 1. Portfolio Comparison (100% Native Mxm.Core / Wave2Eval, 300 EUR)

| Arm | Mode | IntradayArm | Status | Cycles (H21/Econ/Tot) | BRUT (EUR) | Spread | Comm | Slip | Swap | AllClosed NET | Eligible NET | FullExit NET | Partial (n / EUR) | PF | DD_A% | DD_B% | HARD21 (>=21 / 0-wk / max) | Q+ | p_emp | q_BH(m=3) | Verdict |
|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|---:|---:|---:|---|
| arm0_control | CompactAlpha | Arm0ControlCompactAlpha | EVALUATED | 72/99/99 | +5.35 | 4.09 | 0.17 | 0.49 | +0.36 | +0.96 | +0.96 | -9.58 | 27 / +10.54 | 1.026 | 7.53% | 7.60% | 1/47 / 35 / 21 | 2/4 | 0.4955 | CTRL | **CONTROL** |
| arm1_trend_m30 | IntradayC3TrendM30 | Arm4C3TrendM30 | EVALUATED | 160/195/195 | -1.79 | 9.22 | 0.39 | 1.58 | +3.87 | -9.12 | -9.12 | -29.92 | 35 / +20.80 | 0.873 | 11.15% | 11.16% | 0/47 / 11 / 12 | 1/4 | 0.6404 | 0.7962 | **KILL** |
| arm2_trend_m15 | IntradayC3TrendM15 | Arm5C3TrendM15 | EVALUATED | 142/152/152 | -5.41 | 4.90 | 0.04 | 1.17 | +0.11 | -11.41 | -11.41 | -21.68 | 10 / +10.27 | 0.748 | 6.03% | 6.23% | 0/47 / 15 / 16 | 1/4 | 0.7962 | 0.7962 | **KILL** |
| arm3_trend_m15_cooldown | IntradayC3TrendM15Cooldown | Arm6C3TrendM15Cooldown | EVALUATED | 122/137/137 | -0.17 | 5.12 | 0.04 | 1.15 | +0.11 | -6.38 | -6.38 | -20.42 | 15 / +14.03 | 0.844 | 5.90% | 5.98% | 0/47 / 16 / 13 | 1/4 | 0.7113 | 0.7962 | **KILL** |

## 2. Quarterly Distribution (Economic-Eligible NET EUR)

| Arm | Q1 (24Q4) | Q2 (25Q1) | Q3 (25Q2) | Q4 (25Q3) | Positive Quarters |
|---|---:|---:|---:|---:|---:|
| arm0_control | -0.08 (84) | +2.06 (11) | +1.08 (3) | -2.09 (1) | 2/4 |
| arm1_trend_m30 | -21.03 (29) | -9.73 (66) | +21.80 (87) | -0.16 (13) | 1/4 |
| arm2_trend_m15 | -1.39 (20) | -5.74 (64) | -7.41 (52) | +3.13 (16) | 1/4 |
| arm3_trend_m15_cooldown | -1.16 (20) | -2.43 (55) | -11.44 (43) | +8.65 (19) | 1/4 |

## 3. Native Decision, Cadence & Cooldown Telemetry

| Arm | ADMIT | Cadence(m) | Cooldown(m) | CooldownSuppressed | SubHourSteps | NOT_EXEC | NO_NET_EDGE | GRANULARITY | XIXA_WCL | XIXA_HURDLE | SPREAD_SPIKE |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| arm0_control | 25 | 60 | 0 | 0 | 0 | 57091 | 7745 | 2595 | 58 | 6 | 9 |
| arm1_trend_m30 | 28 | 30 | 0 | 0 | 8573 | 995 | 109 | 18 | 44 | 2 | 4 |
| arm2_trend_m15 | 9 | 15 | 0 | 0 | 25723 | 1045 | 32 | 1 | 4 | 0 | 1 |
| arm3_trend_m15_cooldown | 12 | 15 | 120 | 844 | 25723 | 454 | 29 | 2 | 4 | 0 | 1 |

## 4. Binary Gate Details per Treatment Arm

- **arm1_trend_m30 (IntradayC3TrendM30 / Arm4C3TrendM30):** **KILL** | BRUT=-1.79 EUR | EligibleNET=-9.12 EUR (FullExit=-29.92, Partial=35/+20.80) | p_emp=0.6404, p_emp_vs_control=0.6274, q_BH(m=3)=0.7962 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
- **arm2_trend_m15 (IntradayC3TrendM15 / Arm5C3TrendM15):** **KILL** | BRUT=-5.41 EUR | EligibleNET=-11.41 EUR (FullExit=-21.68, Partial=10/+10.27) | p_emp=0.7962, p_emp_vs_control=0.6913, q_BH(m=3)=0.7962 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
- **arm3_trend_m15_cooldown (IntradayC3TrendM15Cooldown / Arm6C3TrendM15Cooldown):** **KILL** | BRUT=-0.17 EUR | EligibleNET=-6.38 EUR (FullExit=-20.42, Partial=15/+14.03) | p_emp=0.7113, p_emp_vs_control=0.5954, q_BH(m=3)=0.7962 | failed_checks=['gross_mid_gt_0', 'all_closed_net_gt_15', 'eligible_net_gt_10', 'profit_factor_ge_1_15', 'q_positive_ge_3_of_4', 'hard21_weeks_progress', 'hard21_zero_weeks_le_10', 'p_emp_le_0_05', 'q_bh_m3_le_0_05']
