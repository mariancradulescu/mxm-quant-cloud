# Track B (Phase 2) — Dev-Only M5 Custody Ablation (H2 / H3)

- **Schema:** `mxm.track_b.dev_ablation_h2_h3.v1`
- **Epistemic Verdict:** `UNDEMONSTRATED`
- **Window:** `annual_2024_2025` (`2024-10-01T00:00:00Z` -> `2025-10-01T00:00:00Z`, exclusive)
- **OOS Fail-Closed Guard:** `fail_closed=True`, `oos_rows_seen=0`
- **Banned Killed Proxies Verified Absent:** `xs_rel_strength_120h, xs_rel_strength_24h`

## H3 Ablation — Exit Architecture & 200 MC Random-Entry (Initial Equity = 300.00 EUR)

| Variant | Cycles | Gross (EUR) | Costs (EUR) | Net (EUR) | PF | DD_A (%) | DD_B (%) | HARD21 (wks >=21 / total) | Q+ | MC Mean Net (EUR) | p_emp | Verdict |
|---|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|
| Baseline_Stop | 101 | -21.80 | 24.41 | -46.21 | 0.399 | 16.78% | 17.57% | 1/53 (0-cyc=39) | 0/4 | -22.56 | 0.9552 | **KILL** |
| E1 | 101 | -11.69 | 24.49 | -36.18 | 0.459 | 15.07% | 15.84% | 1/53 (0-cyc=39) | 0/4 | -26.39 | 0.7363 | **KILL** |
| E2 | 101 | -18.85 | 24.61 | -43.46 | 0.411 | 14.94% | 15.74% | 1/53 (0-cyc=39) | 0/4 | -24.47 | 0.8756 | **KILL** |

- **Counterfactual Alignment (n=101):** r(Shadow_M5, Realized)=0.7187 (Spearman 0.7644, MAE 0.6353 EUR) vs. r(Shadow_MidToMid, Realized)=0.6726 (MAE 0.5516 EUR) -> **KILL**

### H3 Quarterly Breakdown (All 4 Dev Quarters — Dynamic Equity Carry-Forward)

| Variant | Quarter | Cycles | Start Eq | End Eq | Gross (EUR) | Costs (EUR) | Net (EUR) | PF | DD_A (%) | DD_B (%) | Inactive Days |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Baseline_Stop | Q1 | 92 | 300.00 | 255.26 | -22.46 | 22.28 | -44.74 | 0.397 | 16.30% | 16.36% | 61 |
| Baseline_Stop | Q2 | 1 | 255.26 | 254.98 | -0.07 | 0.21 | -0.28 | 0.000 | 0.11% | 0.23% | 89 |
| Baseline_Stop | Q3 | 8 | 254.98 | 253.79 | 0.74 | 1.92 | -1.19 | 0.515 | 0.47% | 1.41% | 86 |
| Baseline_Stop | Q4 | 0 | 253.79 | 253.79 | 0.00 | 0.00 | 0.00 | 0.000 | 0.00% | 0.00% | 92 |
| E1 | Q1 | 92 | 300.00 | 265.29 | -12.36 | 22.35 | -34.71 | 0.459 | 14.60% | 14.66% | 60 |
| E1 | Q2 | 1 | 265.29 | 265.01 | -0.07 | 0.21 | -0.28 | 0.000 | 0.11% | 0.23% | 89 |
| E1 | Q3 | 8 | 265.01 | 263.82 | 0.74 | 1.92 | -1.19 | 0.515 | 0.45% | 1.35% | 86 |
| E1 | Q4 | 0 | 263.82 | 263.82 | 0.00 | 0.00 | 0.00 | 0.000 | 0.00% | 0.00% | 92 |
| E2 | Q1 | 92 | 300.00 | 258.00 | -19.52 | 22.48 | -42.00 | 0.409 | 14.46% | 14.51% | 60 |
| E2 | Q2 | 1 | 258.00 | 257.72 | -0.07 | 0.21 | -0.28 | 0.000 | 0.11% | 0.23% | 89 |
| E2 | Q3 | 8 | 257.72 | 256.54 | 0.74 | 1.92 | -1.19 | 0.515 | 0.46% | 1.39% | 86 |
| E2 | Q4 | 0 | 256.54 | 256.54 | 0.00 | 0.00 | 0.00 | 0.000 | 0.00% | 0.00% | 92 |

## H2 Ablation — Causal Cross-Asset Features (F_lead, V_macro) + 200 Placebo + BH-FDR

- **Generic Partition (300 EUR, INITIAL_WARMUP_PREFIX_48H):** executable_300eur=7, infeasible_info_sources=6, rejected_fail_closed=0
- **Family Size:** m=15, **Promoted:** 0, **Overall H2 Verdict:** **KILL**

| Feature | H | N | Gross (bps) | Cost (bps) | Net (bps) | t_NW | p_NW | q_BH | p_placebo | Q+ | Verdict |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| F_lead_4h | 16h | 8528 | 8.21 | 188.66 | -180.45 | -31.245 | 1.0000 | 1.0000 | 0.0398 | 0/4 | **KILL** |
| F_lead_4h | 24h | 8517 | 7.98 | 176.64 | -168.66 | -21.530 | 1.0000 | 1.0000 | 0.0846 | 0/4 | **KILL** |
| F_lead_4h | 48h | 8493 | 16.64 | 159.39 | -142.75 | -10.061 | 1.0000 | 1.0000 | 0.0697 | 0/4 | **KILL** |
| F_lead_12h | 16h | 8520 | 6.24 | 188.50 | -182.26 | -27.491 | 1.0000 | 1.0000 | 0.1493 | 0/4 | **KILL** |
| F_lead_12h | 24h | 8509 | 11.56 | 176.45 | -164.88 | -17.306 | 1.0000 | 1.0000 | 0.0746 | 0/4 | **KILL** |
| F_lead_12h | 48h | 8485 | 35.27 | 159.09 | -123.82 | -7.190 | 1.0000 | 1.0000 | 0.0050 | 0/4 | **KILL** |
| F_lead_24h | 16h | 8508 | 5.19 | 188.32 | -183.14 | -26.865 | 1.0000 | 1.0000 | 0.1990 | 0/4 | **KILL** |
| F_lead_24h | 24h | 8497 | 11.97 | 176.23 | -164.26 | -17.110 | 1.0000 | 1.0000 | 0.0647 | 0/4 | **KILL** |
| F_lead_24h | 48h | 8473 | 39.56 | 158.80 | -119.24 | -6.494 | 1.0000 | 1.0000 | 0.0100 | 0/4 | **KILL** |
| V_macro_dir | 16h | 8507 | -11.10 | 188.92 | -200.03 | -29.696 | 1.0000 | 1.0000 | 0.9552 | 0/4 | **KILL** |
| V_macro_dir | 24h | 8496 | -17.69 | 177.03 | -194.73 | -21.075 | 1.0000 | 1.0000 | 0.9751 | 0/4 | **KILL** |
| V_macro_dir | 48h | 8472 | -46.74 | 159.85 | -206.60 | -12.079 | 1.0000 | 1.0000 | 0.9950 | 0/4 | **KILL** |
| V_macro_regime_F_lead_12h | 16h | 2742 | 17.02 | 193.56 | -176.54 | -12.349 | 1.0000 | 1.0000 | 0.1741 | 0/4 | **KILL** |
| V_macro_regime_F_lead_12h | 24h | 2747 | 22.32 | 180.68 | -158.36 | -8.017 | 1.0000 | 1.0000 | 0.0846 | 0/4 | **KILL** |
| V_macro_regime_F_lead_12h | 48h | 2734 | 46.96 | 162.41 | -115.45 | -3.411 | 0.9997 | 1.0000 | 0.0299 | 0/4 | **KILL** |
