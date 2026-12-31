# MXM Track B — EXP-B3 True-Cost Alpha Ablation (Dev-Only 2024-10-01 -> 2025-10-01)

- **Overall Verdict:** `KILL` (epistemic: `UNDEMONSTRATED`)
- **OOS Guard:** `oos_rows_seen=0`, `fail_closed=True`
- **Cost Model:** Exact 1-to-1 NativeBrokerContractCosts.cs (zero artificial floor)
- **Inputs:** H1=78609 bars (13 syms), M5=939295 bars (13 syms)

## 1. H2-Corrected (15 Cross-Asset Hypotheses, True NativeBrokerContractCosts)

| Hypothesis | N | Gross (bps) | Cost (bps) | Net (bps) | p_gross | p_net | q_BH | Q+ |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `F_lead_4h@16h` | 39907 | +4.48 | 6.64 | -2.17 | 0.0559 | 0.0359 | 1.0000 | 1/4 |
| `F_lead_4h@24h` | 39851 | +2.31 | 6.74 | -4.42 | 0.2655 | 0.1996 | 1.0000 | 0/4 |
| `F_lead_4h@48h` | 39683 | +6.75 | 7.03 | -0.28 | 0.1377 | 0.1078 | 1.0000 | 1/4 |
| `F_lead_12h@16h` | 39859 | +3.30 | 6.52 | -3.22 | 0.2096 | 0.1677 | 1.0000 | 1/4 |
| `F_lead_12h@24h` | 39803 | +1.73 | 6.55 | -4.82 | 0.4232 | 0.3693 | 1.0000 | 0/4 |
| `F_lead_12h@48h` | 39635 | +10.98 | 6.66 | +4.32 | 0.1058 | 0.0858 | 0.2754 | 3/4 |
| `F_lead_24h@16h` | 39785 | +0.98 | 6.43 | -5.46 | 0.4910 | 0.4072 | 1.0000 | 0/4 |
| `F_lead_24h@24h` | 39729 | +2.43 | 6.42 | -3.99 | 0.3553 | 0.3054 | 1.0000 | 0/4 |
| `F_lead_24h@48h` | 39561 | +13.14 | 6.41 | +6.74 | 0.1078 | 0.0918 | 0.2754 | 3/4 |
| `V_macro_dir@16h` | 39779 | +11.77 | 6.19 | +5.58 | 0.0120 | 0.0060 | 0.0449 | 3/4 |
| `V_macro_dir@24h` | 39723 | +18.12 | 6.05 | +12.07 | 0.0040 | 0.0020 | 0.0299 | 3/4 |
| `V_macro_dir@48h` | 39555 | +25.28 | 5.62 | +19.66 | 0.0160 | 0.0140 | 0.0699 | 3/4 |
| `V_macro_regime_F_lead_12h@16h` | 7742 | -4.88 | 6.71 | -11.59 | 0.6547 | 0.6148 | 1.0000 | 1/4 |
| `V_macro_regime_F_lead_12h@24h` | 7733 | -10.54 | 6.85 | -17.39 | 0.7964 | 0.7784 | 1.0000 | 1/4 |
| `V_macro_regime_F_lead_12h@48h` | 7687 | +4.77 | 7.34 | -2.57 | 0.4192 | 0.3912 | 1.0000 | 1/4 |

- **Best H2 Portfolio (`V_macro_dir@48h`, 300 EUR):** Cycles=865, GROSS=-34.19 EUR, Comm=17.6478 EUR, Spread=94.09 EUR, Swap=+7.63 EUR, NET=-197.15 EUR, PF=0.818, DD_A/DD_B=73.58%/74.24%, HARD21=11/53 (zero_wks=0), MC p_emp=0.7015, Gate=`KILL`.

## 2. H4-Microstructure (9 M5 Hypotheses, Zero Look-Ahead; tick_imbalance_M5 = m5_ohlc_causal_proxy)

| Hypothesis | N | Gross (bps) | Cost (bps) | Net (bps) | p_gross | p_net | q_BH | Q+ |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `tick_imbalance_M5@4h` | 20876 | +0.61 | 6.41 | -5.80 | 0.2216 | 0.0359 | 1.0000 | 0/4 |
| `tick_imbalance_M5@12h` | 20845 | +1.28 | 6.58 | -5.31 | 0.1517 | 0.0699 | 1.0000 | 0/4 |
| `tick_imbalance_M5@24h` | 20810 | +0.80 | 6.84 | -6.04 | 0.3693 | 0.2475 | 1.0000 | 0/4 |
| `spread_compression_session@4h` | 14095 | -0.38 | 4.01 | -4.40 | 0.7545 | 0.7006 | 1.0000 | 0/4 |
| `spread_compression_session@12h` | 14074 | -1.42 | 4.00 | -5.42 | 0.9381 | 0.9261 | 1.0000 | 0/4 |
| `spread_compression_session@24h` | 14044 | -2.36 | 3.97 | -6.33 | 0.9681 | 0.9581 | 1.0000 | 0/4 |
| `rv_M5_H1_ratio@4h` | 6827 | +3.17 | 6.33 | -3.16 | 0.0379 | 0.0180 | 1.0000 | 1/4 |
| `rv_M5_H1_ratio@12h` | 6807 | +5.88 | 6.59 | -0.71 | 0.0200 | 0.0100 | 1.0000 | 2/4 |
| `rv_M5_H1_ratio@24h` | 6797 | +0.12 | 6.96 | -6.84 | 0.4371 | 0.3493 | 1.0000 | 0/4 |

- **Best H4 Portfolio (`rv_M5_H1_ratio@12h`, 300 EUR):** Cycles=1968, GROSS=+242.40 EUR, Comm=37.4809 EUR, NET=-54.92 EUR, PF=0.968, DD_A/DD_B=54.83%/56.83%, HARD21=51/53, MC p_emp=0.0348, Gate=`KILL`.

## 3. Ablation #3: Swap Carry Alignment & Cost-Efficiency Ranking (300 EUR)

| Variant | Cycles | Gross (EUR) | Comm (EUR) | Swap (EUR) | Net (EUR) | PF | DD_B (%) | HARD21 | MC p_emp | Gate |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `Unranked_Base` | 865 | -34.19 | 17.6478 | +7.63 | -197.15 | 0.818 | 74.24% | 11/53 | 0.6667 | `KILL` |
| `SwapCarry_Aligned` | 440 | -189.70 | 8.1614 | +46.57 | -214.19 | 0.634 | 78.53% | 0/53 | 0.9851 | `KILL` |
| `CostEfficiency_Ranked` | 977 | +55.29 | 19.5205 | +1.17 | -157.44 | 0.887 | 72.28% | 26/53 | 0.4378 | `KILL` |
| `SwapCarry_Plus_Ranked` | 448 | -188.09 | 8.2345 | +46.44 | -215.01 | 0.658 | 78.34% | 0/53 | 0.9851 | `KILL` |
