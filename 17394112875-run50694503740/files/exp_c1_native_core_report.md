# EXP-C1 Native Mxm.Core Evaluation Report (Dev annual_2024_2025 Only)

- **Single Economic Authority:** Mxm.Core (Wave2Eval native C#) (Python portfolio simulator used: False)
- **Window:** annual_2024_2025 (OOS boundary < 2025-10-01T00:00:00Z, oos_rows_seen = 0, fail_closed = True)
- **Overall Gate Verdict:** **KILL**
- **Epistemic Verdict:** **UNDEMONSTRATED** (Dev-only research; zero OOS certification; zero LIVE/DEMO/Cloud promotion)
- **Permutation Config:** block_48h_sign_flip, n_perm = 1000, seed = 20261220, BH-FDR m = 3

## 1. Portfolio Comparison (100% Native Mxm.Core / Wave2Eval, 300 EUR)

| Arm | Mode | Status | Cycles (Elig/Tot) | BRUT (EUR) | Spread | Comm | Slip | Swap | AllClosed NET | Eligible NET | PF | DD_A% | DD_B% | HARD21 (>=21 / 0-wk / max) | Q+ | p_emp | q_BH(m=3) | Verdict |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|
| arm0_control | CompactAlpha | EVALUATED | 86/101 | +2.29 | 3.29 | 0.04 | 0.47 | +1.72 | +0.21 | -5.97 | 0.858 | 6.41% | 6.49% | 0/47 (35 zero, max 20) | 1/4 | CTRL | CTRL | **CONTROL** |
| arm1_macro_dir | MacroMicroArm1MacroDir | EVALUATED | 70/78 | -10.68 | 2.10 | 0.00 | 0.36 | +6.47 | -6.66 | -9.74 | 0.742 | 5.84% | 5.85% | 0/47 (32 zero, max 11) | 1/4 | 0.7652 | 0.8372 | **KILL** |
| arm2_rv_ratio | MacroMicroArm2RvRatio | EVALUATED | 4/5 | -0.31 | 0.14 | 0.00 | 0.02 | -0.01 | -0.47 | -0.83 | 0.527 | 0.78% | 0.78% | 0/47 (46 zero, max 4) | 0/4 | 0.7443 | 0.8372 | **KILL** |
| arm3_combined | MacroMicroArm3Combined | EVALUATED | 34/39 | -5.58 | 1.07 | 0.00 | 0.17 | +2.02 | -4.80 | -7.81 | 0.623 | 3.01% | 3.02% | 0/47 (35 zero, max 6) | 1/4 | 0.8372 | 0.8372 | **KILL** |

## 2. Quarterly Eligible NET Breakdown (EUR)

| Arm | Q1 (2024Q4) | Q2 (2025Q1) | Q3 (2025Q2) | Q4 (2025Q3) | Q+ |
|---|---:|---:|---:|---:|---:|
| arm0_control | -7.42 (77) | -0.57 (1) | +2.02 (8) | +0.00 (0) | 1/4 |
| arm1_macro_dir | -3.56 (35) | +0.00 (0) | +0.04 (25) | -6.22 (10) | 1/4 |
| arm2_rv_ratio | -0.83 (4) | +0.00 (0) | +0.00 (0) | +0.00 (0) | 0/4 |
| arm3_combined | -5.96 (13) | +0.84 (2) | -1.12 (12) | -1.57 (7) | 1/4 |

## 3. Native Rejection Telemetry & Paired Control Delta

| Arm | ADMIT | ADMIT_MIN_VOL | NotExecUniv | REJECT_NO_NET_EDGE | REJECT_GRANULARITY | Delta vs Ctrl (EUR) | p_emp_vs_ctrl | q_BH_vs_ctrl |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| arm0_control | 21 | 65 | 57714 | 8031 | 1927 | 0.00 | CTRL | CTRL |
| arm1_macro_dir | 39 | 36 | 21932 | 11513 | 2592 | -3.76 | 0.5584 | 0.5584 |
| arm2_rv_ratio | 5 | 0 | 176 | 2 | 43 | +5.15 | 0.3586 | 0.5584 |
| arm3_combined | 26 | 9 | 7107 | 3457 | 745 | -1.84 | 0.5415 | 0.5584 |

## 4. Binary Gate Audit per Treatment Arm

- **arm1_macro_dir -> KILL** (failed checks: all_closed_net_gt_15, eligible_net_gt_10, profit_factor_ge_1_15, q_positive_ge_3_of_4, hard21_progress_vs_control, p_emp_le_0_05, q_bh_m3_le_0_05)
- **arm2_rv_ratio -> KILL** (failed checks: all_closed_net_gt_15, eligible_net_gt_10, profit_factor_ge_1_15, q_positive_ge_3_of_4, hard21_progress_vs_control, p_emp_le_0_05, q_bh_m3_le_0_05)
- **arm3_combined -> KILL** (failed checks: all_closed_net_gt_15, eligible_net_gt_10, profit_factor_ge_1_15, q_positive_ge_3_of_4, hard21_progress_vs_control, p_emp_le_0_05, q_bh_m3_le_0_05)

