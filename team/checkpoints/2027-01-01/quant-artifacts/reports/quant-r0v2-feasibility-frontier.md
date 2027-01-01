# R0-v2: frontiera de fezabilitate pe 4 brațe (Val 1C, rezervă de gap EVT, lot minim mic, orizont × cadență)

**Autor:** QUANT. **Data:** 2026-12-31 17:29 (ora României, UTC+2). **Lock:** LOCK_ABSENT, verificat înainte de fiecare scriere. Repo read-only. Zero commit, PR, LIVE, DEMO sau Cloud. Nimic decriptat. OOS = 0: fereastra Dev e 2024-10-01 → 2025-10-01, `oos_rows_used = 0`.
**Bază de comparație:** R0-v1 PRELIMINAR `team/quant-r0-feasibility-frontier.md` (d4ad5c19…).
**Preînregistrare:** `team/quant-r0v2-prereg.md` sha256 **5dfe081d1b0b92a282d0c0d5c79566b13fa63687140d66ae8072484959b4cd58** (15:31:43, înainte de orice calcul).
**Amendamente:** A1 `…-amendment-A1.md` **673099fc214384ac846c80d649d8031e62a096f3d634a7893b797f2ecb6d9063** (15:52, termeni OOS, XAU), A2 `…-amendment-A2.md` **ca55d09e9cdb0f9cebaf53cf7a94f6a8c97cd8898e6b1c0a70ad93781aae1744** (16:28, tabelul istoric #1307). Ambele au fost declarate înainte de orice rezultat final.
**Autoritate:** primitiva de cost e reconciliată exact cu Mxm.Core în R0-v1 (82/82 cazuri, diferență 0 EUR). Regulile alocatorului sunt re-implementate în Python din `NativeContinuousRiskAllocator.cs` @1ea8f6b2, iar regula Val 1C din R3 v3 §6B.3. Simulatorul de portofoliu **nu** e reconciliat cu un replay Core. Rezultatele sunt deci verdicte **sub ipotezele X**, nu KILL definitiv.

> **Atenție, #1307:** termenii scenariului central vin din PR **draft** #1307 (head ff1633fd), `research/terms/historical_tariffs.v1.json` (a6befc02…) și loader-ul `historical_tariffs.py` (63a4cba8…), extrase read-only. **Datele nu sunt încă revizuite.** Marja și swap-ul din tabel au statusul PROXY. Doar comisioanele sunt VERIFIED_ARCHIVED_OFFICIAL.

## 0. Rezumat (central2 = scenariul central final)

1. **Lot real (×1): incompatibilitate demonstrată sub ipotezele X, pe toate brațele.** IC_min, cu P(HARD21 în toate cele 47 de săptămâni) ≥ 50 % ∧ P(blocaj ≤ 12 luni) ≤ 10 % ∧ E[NET] > 0:
   - BASE: 0,10 (D1), 0,15 (H8), 0,20 (H4), 0,12 (MIX);
   - (a) Val 1C: 0,20 (D1, H8, MIX), 0,30 (H4);
   - (b) gap reserve la 1 %: 0,15 (D1), 0,25 (H8, H4), 0,20 (MIX);
   - (a+b): 0,25 (D1, MIX), 0,30 (H8, H4).

   IC demonstrat maxim: 0,040, care nu trece BH. Toate pragurile sunt **≥ 2,5×** peste el. La IC 0,04, P(HARD21) e 0,000–0,03 pe orice braț cu lot real (D1/MIX).
2. **R0-v1 corectat (47 de săptămâni, poziții concurente, gap-uri):** BASE MIX ×1 scade de la ≈ 0,30 (R0-v1) la 0,20 (central A1, aceiași termeni) și la **0,12** (central2). Scăderea vine din trei surse: termenii (lot de acțiuni 0,1, marjă ESMA), cadența corectă de 47 de săptămâni și universul mai larg. Concluzia R0-v1 nu se schimbă: pragul rămâne de ×3 peste IC demonstrat.
3. **Brațul cel mai promițător: (c), lot minim mic.**
   - **×0,1:** BASE MIX are **IC_min = 0,08**, cu P(HARD21) = 0,799, P(blocaj) = 0,048, NET mediană +19,3 EUR/an, NET medie +99,2 EUR, P(DD ≥ 30 %) = 0,019.
   - **×0,01:** **IC_min = 0,03** pe toate brațele (MIX și D1), cu P(HARD21) = 1,000, P(blocaj) = 0,000 și P(DD ≥ 30 %) = 0,000. **NET-ul e însă economic nul:** mediana e +0,3 EUR/an (+0,1 %) la IC 0,03 și +1,6 EUR/an la IC 0,04. Fezabilitatea formală la ×0,01 depinde integral de date lipsă: lista reală de micro-contracte (D19/D21) și comisionul minim pe ordin la micro-lot, ambele **PENDING_BROKER_COLLECTION**. La acțiuni, minimul de comision transformă 1,8 bps în 18–190 bps (§5).
4. **(a) Val 1C, așa cum e specificat (floor 0,70·P, CVaR sub-aditiv), încalcă DD < 30 %.**
   - P(DD ≥ 30 %): **0,107** la D1 și **0,174** la MIX (IC 0,04, lot 1, central2), respectiv 0,016–0,085 la IC_min. BASE are 0,015–0,025.
   - Cauza: o admitere care consumă tot bugetul aduce E exact la 0,70·P (DD = 30 %, deci nu < 30 %), iar √(wᵀCw) < ΣWCL permite pierderi simultane peste buget.
   - Cu F = 0,72·P (R3 L351), P(DD ≥ 30 %) = 0,061 la IC 0,04 (MIX), tot peste BASE.
   - Val 1C nu reduce IC_min (0,20 vs 0,12 BASE MIX). Verdict: **incompatibil cu DD < 30 % sub ipotezele X** (CVaR = √(wᵀCw), ρ̄ = 0,297).
5. **(b) Rezerva EVT:** la p = 1 %, rezerva scade sub floor-ul fix la FX (D1 0,43 % vs 2 %), metale, indici și crypto. La acțiuni crește (D1 6,9 % vs 3 %) și la energie D1 (2,9 % vs 3 %). Brațul (b) **nu** scade IC_min: 0,15–0,25 vs 0,10–0,20 BASE. Un WCL mai mic admite mai multe poziții corelate, deci crește P(blocaj) la IC mic: la IC 0,04, MIX, 0,249 vs 0,142. (b) e corect ca măsură de risc, dar nu ajută fezabilitatea.
6. **(d) Cadența:** la D1, 36,4 cicluri/săpt. cer **7,3 poziții simultane**. La lot real, ΣM = 190 EUR > 150 și ΣWCL = 103 EUR > 84 (Core); CVaR (ρ̄) = 64,7 ar încăpea doar în Val 1C. Cu 21 de cicluri, 4,2 poziții (ΣM 110, ΣWCL 59,5) încap în Core, dar nu și cu toate pozițiile pe același factor (cap 33,6). H8 (2,4 poziții) și H4 (1,2) încap la lot real, dar IC* e mai mare (costul pe ciclu e mai greu). La ×0,1 și ×0,01 totul încape.
7. **Termeni OOS:** în central2 față de stress, IC_min BASE scade de la 0,15 la 0,10 (D1) și de la 0,20 la 0,12 (MIX). P(blocaj) la IC 0,04 scade de la 0,084 la 0,058 (D1) și de la 0,226 la 0,142 (MIX). La acțiuni, minimul de comision al capturii curente (OOS) face ca **0/18** celule de acțiuni să aibă IC* ≤ 0,04 (stress), față de 1/18 în central2 (PLTR D1, IC* 0,030). XAU: impactul e 0,22 bps, neglijabil. XAU rămâne nefundabil (WCL/P 35–44 %) în ambele scenarii.
8. **Riscul pentru prag:** E598, E618, E623 și E640 (RECUPERATE, nereproduse încă) susțin IC realizat ≈ 0. Dacă se confirmă, chiar și pragul de 0,03 al brațului ×0,01 devine inaccesibil.

## 1. Metodă (rezumat; detaliile sunt în prereg și A1/A2)
- Pipeline în două etape: `r0v2_make_aggregates.py --terms central|central2|stress` produce agregatele (`mxm.r0.feasibility-aggregates.v1`). `r0v2_sim.py --aggregates <json> [--subset stress]` consumă **doar** agregatele, așa că re-rularea pe jobul COORDINATOR folosește aceeași metodă. Loader-ul acceptă și `mxm.r0.aggregates.v1`.
- Monte Carlo: 4000 de ani per evaluare, 47 de săptămâni × 30 de pași de 4 h, seed 20261231. Pozițiile concurente consumă buget (cap 0,40 + floor 0,72 la BASE/b; CVaR + rezervă R = 2·WCL_min* + floor 0,70 la a/a+b). Marja ΣM ≤ 0,5·E. Factor comun Brownian ρ̄ = 0,297 (C6). Stop mean-neutral. Gap-uri GPD ca evenimente (±). Blocaj = carte goală și nimic admisibil, stare absorbantă.
- IC_min: căutare binară pe grila preînregistrată {0,02 … 0,50}, cu verificarea că punctul inferior eșuează. Celulele tranzacționate sunt doar cele cu E[NET ciclu] > 0 la IC-ul respectiv (fără forțare).

## 2. Tabel principal: braț × H × lot (central2)
NET = după toate costurile (spread + comision + slippage + swap PROXY), pe realizat. Coloanele de la IC_min sunt evaluate la IC_min; ultima coloană e la IC 0,04 (maximul demonstrat).

| Braț | H | lot | IC_min | celule | P(HARD21 toate 47 săpt.) | P(blocaj) | NET mediană EUR | NET medie EUR | P(DD ≥ 30 %) | cicluri/săpt. med. | la IC 0,04: P(HARD21) / P(blocaj) / NET med. / P(DD ≥ 30 %) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| BASE | D1 | ×1 | **0.10** | 40 | 0.594 | 0.052 | 63.3 | 134.6 | 0.011 | 59.6 | 0.000 / 0.058 / -19.7 / 0.015 |
| A | D1 | ×1 | **0.20** | 46 | 0.862 | 0.075 | 815.4 | 1003.9 | 0.040 | 84.6 | 0.030 / 0.556 / -38.4 / 0.107 |
| B1% | D1 | ×1 | **0.15** | 43 | 0.520 | 0.053 | 247.7 | 416.5 | 0.017 | 57.6 | 0.008 / 0.141 / -24.2 / 0.006 |
| AB1% | D1 | ×1 | **0.25** | 48 | 0.817 | 0.041 | 2883.3 | 2932.7 | 0.020 | 122.6 | 0.002 / 0.811 / -43.6 / 0.034 |
| BASE | D1 | ×0.1 | **0.05** | 16 | 0.694 | 0.043 | -15.8 | 28.6 | 0.017 | 55.5 | 0.436 / 0.030 / -25.3 / 0.017 |
| A | D1 | ×0.1 | **0.15** | 49 | 0.928 | 0.050 | 456.8 | 436.9 | 0.031 | 224.4 | 0.249 / 0.305 / -33.6 / 0.095 |
| B1% | D1 | ×0.1 | **0.10** | 47 | 0.563 | 0.059 | 49.0 | 143.1 | 0.006 | 140.0 | 0.312 / 0.051 / -27.5 / 0.008 |
| AB1% | D1 | ×0.1 | **0.20** | 52 | 0.895 | 0.042 | 806.9 | 756.0 | 0.017 | 251.5 | 0.216 / 0.524 / -36.8 / 0.053 |
| BASE | D1 | ×0.01 | **0.03** | 6 | 1.000 | 0.000 | 0.4 | 0.4 | 0.000 | 29.9 | 1.000 / 0.000 / 2.8 / 0.000 |
| A | D1 | ×0.01 | **0.03** | 6 | 1.000 | 0.000 | 0.4 | 0.4 | 0.000 | 29.9 | 1.000 / 0.000 / 2.8 / 0.000 |
| B1% | D1 | ×0.01 | **0.03** | 6 | 1.000 | 0.000 | 0.4 | 0.4 | 0.000 | 29.9 | 1.000 / 0.000 / 2.8 / 0.000 |
| AB1% | D1 | ×0.01 | **0.03** | 6 | 1.000 | 0.000 | 0.4 | 0.4 | 0.000 | 29.9 | 1.000 / 0.000 / 2.8 / 0.000 |
| B0.1% | D1 | ×1 | **0.12** | 42 | 0.513 | 0.016 | 92.4 | 185.1 | 0.009 | 44.2 | 0.000 / 0.004 / -15.8 / 0.001 |
| AB0.1% | D1 | ×1 | **0.20** | 46 | 0.723 | 0.023 | 771.2 | 980.0 | 0.013 | 80.1 | 0.020 / 0.233 / -34.2 / 0.010 |
| B5% | D1 | ×1 | **0.20** | 46 | 0.655 | 0.062 | 775.5 | 961.3 | 0.013 | 83.7 | 0.035 / 0.482 / -32.3 / 0.012 |
| AB5% | D1 | ×1 | **0.40** | 49 | 0.924 | 0.060 | 10081.0 | 9582.3 | 0.059 | 182.3 | 0.000 / 0.992 / -49.2 / 0.108 |
| BASE | H8 | ×1 | **0.15** | 27 | 0.962 | 0.037 | 386.1 | 491.6 | 0.010 | 100.8 | 0.000 / 0.952 / -18.2 / 0.000 |
| A | H8 | ×1 | **0.20** | 34 | 0.757 | 0.097 | 1887.5 | 2125.0 | 0.016 | 227.8 | 0.000 / 0.960 / -38.8 / 0.000 |
| B1% | H8 | ×1 | **0.25** | 34 | 0.935 | 0.058 | 3624.4 | 3499.5 | 0.005 | 342.6 | 0.000 / 0.839 / -27.7 / 0.000 |
| AB1% | H8 | ×1 | **0.30** | 36 | 0.978 | 0.015 | 9631.3 | 9511.2 | 0.005 | 414.6 | 0.001 / 0.997 / -39.5 / 0.008 |
| BASE | H8 | ×0.1 | **0.06** | 9 | 0.922 | 0.079 | -6.7 | 50.0 | 0.038 | 77.5 | 0.133 / 0.447 / -36.5 / 0.051 |
| A | H8 | ×0.1 | **0.15** | 34 | 0.874 | 0.064 | 731.4 | 670.1 | 0.037 | 496.3 | 0.130 / 0.776 / -42.1 / 0.101 |
| B1% | H8 | ×0.1 | **0.20** | 39 | 0.953 | 0.046 | 1256.4 | 1210.4 | 0.005 | 575.4 | 0.146 / 0.828 / -38.2 / 0.030 |
| AB1% | H8 | ×0.1 | **0.20** | 39 | 0.944 | 0.054 | 1261.6 | 1212.8 | 0.012 | 575.6 | 0.144 / 0.847 / -43.2 / 0.072 |
| BASE | H8 | ×0.01 | **0.05** | 6 | 1.000 | 0.000 | 5.4 | 5.4 | 0.000 | 89.9 | 1.000 / 0.000 / -0.2 / 0.000 |
| A | H8 | ×0.01 | **0.05** | 6 | 1.000 | 0.000 | 5.4 | 5.4 | 0.000 | 89.9 | 1.000 / 0.000 / -0.2 / 0.000 |
| B1% | H8 | ×0.01 | **0.05** | 6 | 1.000 | 0.000 | 5.4 | 5.4 | 0.000 | 89.9 | 1.000 / 0.000 / -0.2 / 0.000 |
| AB1% | H8 | ×0.01 | **0.05** | 6 | 1.000 | 0.000 | 5.4 | 5.4 | 0.000 | 89.9 | 1.000 / 0.000 / -0.2 / 0.000 |
| B0.1% | H8 | ×1 | **0.20** | 33 | 0.779 | 0.048 | 1409.0 | 1556.3 | 0.011 | 226.5 | 0.000 / 0.916 / -22.9 / 0.000 |
| AB0.1% | H8 | ×1 | **0.25** | 36 | 0.940 | 0.026 | 6395.3 | 6196.0 | 0.008 | 366.1 | 0.000 / 0.961 / -40.5 / 0.002 |
| B5% | H8 | ×1 | **0.30** | 36 | 0.961 | 0.039 | 9799.0 | 9487.0 | 0.005 | 417.4 | 0.000 / 0.996 / -36.9 / 0.003 |
| AB5% | H8 | ×1 | **0.40** | 37 | 0.937 | 0.062 | 18822.7 | 17811.9 | 0.054 | 467.3 | 0.001 / 0.999 / -44.9 / 0.083 |
| BASE | H4 | ×1 | **0.20** | 38 | 0.982 | 0.018 | 2205.5 | 2189.6 | 0.009 | 763.0 | 0.217 / 0.784 / -29.6 / 0.025 |
| A | H4 | ×1 | **0.30** | 47 | 0.915 | 0.085 | 13626.4 | 12695.6 | 0.085 | 1169.2 | 0.068 / 0.933 / -41.6 / 0.104 |
| B1% | H4 | ×1 | **0.25** | 46 | 0.940 | 0.060 | 9122.9 | 8598.6 | 0.006 | 1058.6 | 0.002 / 0.999 / -32.3 / 0.004 |
| AB1% | H4 | ×1 | **0.30** | 48 | 0.900 | 0.100 | 16343.5 | 14981.5 | 0.079 | 1181.2 | 0.004 / 0.997 / -43.4 / 0.042 |
| BASE | H4 | ×0.1 | **0.12** | 24 | 0.931 | 0.070 | 499.3 | 458.2 | 0.023 | 702.8 | 0.988 / 0.013 / -11.2 / 0.000 |
| A | H4 | ×0.1 | **0.15** | 32 | 0.925 | 0.075 | 875.1 | 819.0 | 0.038 | 954.7 | 0.947 / 0.054 / -9.1 / 0.006 |
| B1% | H4 | ×0.1 | **0.20** | 45 | 0.963 | 0.037 | 1523.9 | 1476.4 | 0.005 | 1336.2 | 0.861 / 0.141 / -9.7 / 0.000 |
| AB1% | H4 | ×0.1 | **0.20** | 45 | 0.969 | 0.031 | 1525.9 | 1492.1 | 0.014 | 1337.5 | 0.905 / 0.097 / -8.3 / 0.004 |
| BASE | H4 | ×0.01 | **0.05** | 7 | 1.000 | 0.000 | -0.1 | 0.1 | 0.000 | 209.9 | 1.000 / 0.000 / -0.9 / 0.000 |
| A | H4 | ×0.01 | **0.05** | 7 | 1.000 | 0.000 | -0.1 | 0.1 | 0.000 | 209.9 | 1.000 / 0.000 / -0.9 / 0.000 |
| B1% | H4 | ×0.01 | **0.05** | 7 | 1.000 | 0.000 | -0.1 | 0.1 | 0.000 | 209.9 | 1.000 / 0.000 / -0.9 / 0.000 |
| AB1% | H4 | ×0.01 | **0.05** | 7 | 1.000 | 0.000 | -0.1 | 0.1 | 0.000 | 209.9 | 1.000 / 0.000 / -0.9 / 0.000 |
| B0.1% | H4 | ×1 | **0.20** | 39 | 0.962 | 0.038 | 2164.7 | 2115.6 | 0.009 | 719.5 | 0.003 / 0.997 / -7.2 / 0.000 |
| AB0.1% | H4 | ×1 | **0.25** | 46 | 0.978 | 0.022 | 9159.0 | 8922.9 | 0.009 | 1065.6 | 0.009 / 0.992 / -33.5 / 0.021 |
| B5% | H4 | ×1 | **0.25** | 46 | 0.924 | 0.075 | 9091.8 | 8517.6 | 0.006 | 1058.4 | 0.002 / 0.998 / -35.4 / 0.025 |
| AB5% | H4 | ×1 | **0.40** | 49 | 0.952 | 0.048 | 27211.1 | 26025.0 | 0.046 | 1300.8 | 0.006 / 0.994 / -46.4 / 0.088 |
| BASE | MIX | ×1 | **0.12** | 79 | 0.611 | 0.076 | 165.8 | 270.6 | 0.016 | 200.6 | 0.010 / 0.142 / -25.2 / 0.025 |
| A | MIX | ×1 | **0.20** | 121 | 0.894 | 0.093 | 1306.3 | 1900.0 | 0.052 | 266.0 | 0.004 / 0.766 / -40.3 / 0.174 |
| B1% | MIX | ×1 | **0.20** | 120 | 0.745 | 0.083 | 1187.2 | 1619.6 | 0.015 | 252.3 | 0.004 / 0.249 / -28.5 / 0.013 |
| AB1% | MIX | ×1 | **0.25** | 131 | 0.887 | 0.086 | 6236.4 | 7410.3 | 0.028 | 520.9 | 0.001 / 0.816 / -42.0 / 0.042 |
| BASE | MIX | ×0.1 | **0.08** | 67 | 0.799 | 0.048 | 19.3 | 99.2 | 0.019 | 274.2 | 0.321 / 0.066 / -31.5 / 0.016 |
| A | MIX | ×0.1 | **0.15** | 115 | 0.908 | 0.075 | 872.0 | 1012.2 | 0.050 | 867.2 | 0.087 / 0.603 / -40.1 / 0.194 |
| B1% | MIX | ×0.1 | **0.15** | 115 | 0.743 | 0.093 | 785.9 | 965.5 | 0.008 | 845.7 | 0.076 / 0.161 / -38.9 / 0.006 |
| AB1% | MIX | ×0.1 | **0.20** | 136 | 0.890 | 0.095 | 2557.5 | 2379.7 | 0.022 | 1570.3 | 0.041 / 0.747 / -43.8 / 0.081 |
| BASE | MIX | ×0.01 | **0.03** | 7 | 1.000 | 0.000 | 0.3 | 0.6 | 0.000 | 44.9 | 0.998 / 0.001 / 1.6 / 0.000 |
| A | MIX | ×0.01 | **0.03** | 7 | 1.000 | 0.000 | 0.3 | 0.6 | 0.000 | 44.9 | 0.996 / 0.001 / 0.9 / 0.001 |
| B1% | MIX | ×0.01 | **0.03** | 7 | 1.000 | 0.000 | 0.3 | 0.6 | 0.000 | 44.9 | 0.997 / 0.000 / 1.4 / 0.000 |
| AB1% | MIX | ×0.01 | **0.03** | 7 | 1.000 | 0.000 | 0.3 | 0.6 | 0.000 | 44.9 | 0.994 / 0.001 / 2.4 / 0.001 |
| B0.1% | MIX | ×1 | **0.15** | 96 | 0.766 | 0.061 | 330.0 | 498.9 | 0.010 | 160.6 | 0.011 / 0.029 / -20.0 / 0.001 |
| AB0.1% | MIX | ×1 | **0.20** | 122 | 0.900 | 0.047 | 1271.6 | 1886.2 | 0.019 | 248.8 | 0.002 / 0.347 / -32.8 / 0.010 |
| B5% | MIX | ×1 | **0.25** | 128 | 0.913 | 0.048 | 5395.6 | 6099.9 | 0.007 | 516.2 | 0.001 / 0.827 / -37.3 / 0.018 |
| AB5% | MIX | ×1 | **0.30** | 134 | 0.928 | 0.066 | 18205.5 | 17431.4 | 0.057 | 933.9 | 0.000 / 0.998 / -45.9 / 0.158 |
| A_F072 | MIX | ×1 | **0.25** | 127 | 0.966 | 0.033 | 4695.7 | 5631.1 | 0.020 | 496.2 | 0.006 / 0.790 / -38.1 / 0.061 |
| AB1%_rho0 | MIX | ×1 | **0.15** | 104 | 0.953 | 0.044 | 849.6 | 982.0 | 0.027 | 195.5 | 0.010 / 0.765 / -38.1 / 0.068 |
| AB1%_F072 | MIX | ×1 | **0.30** | 131 | 0.971 | 0.024 | 15807.0 | 15423.6 | 0.012 | 918.3 | 0.000 / 0.826 / -38.0 / 0.018 |

Sensibilități (MIX, lot 1): A cu F = 0,72·P → IC_min 0,25, P(DD ≥ 30 %) 0,020. AB1 % cu ρ = 0 → 0,15. AB1 % cu F = 0,72 → 0,30.

### 2.1 BRUT / costuri / NET (descompunere aproximativă, ponderi egale pe celule, scalată la NET-ul MC)
Pe 47 de săptămâni, EUR, la IC_min:

| Configurație | IC | cicluri/an (mediană) | BRUT | costuri (incl. swap PROXY) | NET MC medie | NET mediană | P(DD ≥ 30 %) |
|---|---|---|---|---|---|---|---|
| BASE MIX ×0,1 | 0,08 | 12 889 | ≈ 209 | ≈ 110 | **99,2** | 19,3 | 0,019 |
| BASE D1 ×1 | 0,10 | 2 800 | ≈ 308 | ≈ 174 | **134,6** | 63,3 | 0,011 |
| BASE MIX ×1 | 0,12 | 9 426 | ≈ 617 | ≈ 346 | **270,6** | 165,8 | 0,016 |
| BASE MIX ×0,01 | 0,03 | 2 108 | ≈ 2,7 | ≈ 2,1 | **0,6** | 0,3 | 0,000 |
| BASE MIX ×0,01 | 0,04 | 9 616 | ≈ 7,3 | ≈ 5,6 | **1,7** | 1,6 | 0,000 |

Costurile consumă 53–78 % din BRUT la IC_min. La IC 0,04 și lot ≥ ×0,1, raportul cost/BRUT e 0,76–0,94. Cifrele de BRUT/cost sunt aproximative; NET-ul MC e cifra de referință.

## 3. Comparație de termeni: central2 vs central A1 vs stress (lot 1)
| Braț | H | lot | IC_min central2 | IC_min central A1 | IC_min stress | P(blocaj)@0,04 central2 / A1 / stress | P(DD≥30)@0,04 central2 / A1 / stress |
|---|---|---|---|---|---|---|---|
| BASE | D1 | ×1 | 0.10 | 0.20 | 0.15 | 0.058 / 0.758 / 0.084 | 0.015 / 0.015 / 0.013 |
| A | D1 | ×1 | 0.20 | 0.25 | 0.25 | 0.556 / 0.896 / 0.596 | 0.107 / 0.222 / 0.054 |
| B1% | D1 | ×1 | 0.15 | 0.25 | 0.25 | 0.141 / 0.298 / 0.071 | 0.006 / 0.006 / 0.009 |
| AB1% | D1 | ×1 | 0.25 | 0.25 | 0.25 | 0.811 / 0.846 / 0.762 | 0.034 / 0.051 / 0.021 |
| BASE | MIX | ×1 | 0.12 | 0.20 | 0.20 | 0.142 / 0.880 / 0.226 | 0.025 / 0.025 / 0.029 |
| A | MIX | ×1 | 0.20 | 0.25 | 0.25 | 0.766 / 0.975 / 0.846 | 0.174 / 0.242 / 0.114 |
| B1% | MIX | ×1 | 0.20 | 0.25 | 0.25 | 0.249 / 0.430 / 0.136 | 0.013 / 0.008 / 0.008 |
| AB1% | MIX | ×1 | 0.25 | 0.25 | 0.30 | 0.816 / 0.884 / 0.811 | 0.042 / 0.061 / 0.035 |

Central A1 = termeni S1 cu XAU comision 0, acțiuni RC-2 EST (lot 1 acțiune), marja S1. Central A1 a rulat cu căutarea liniară (prima versiune), central2 și stress cu căutarea binară. Ambele dau „cel mai mic IC din grilă cu criteriile”. Diferențele de o treaptă de grilă sunt la nivelul zgomotului MC și al neliniarității blocajului în IC.

## 4. (b) Rezerva de gap EVT/POT (central2; mediane pe clasă)
| Clasă | H | floor fix Core | g* mediană la p = 0,1 % | 1 % | 5 % | n celule |
|---|---|---|---|---|---|---|
| CryptoCfd | D1 | 5.0 % | 2.19 % | 1.09 % | 0.60 % | 2 |
| CryptoCfd | H4 | 5.0 % | 2.19 % | 1.09 % | 0.60 % | 2 |
| CryptoCfd | H8 | 5.0 % | 2.19 % | 1.09 % | 0.60 % | 2 |
| EnergyCfd | D1 | 3.0 % | 11.42 % | 2.91 % | 1.01 % | 3 |
| EnergyCfd | H4 | 3.0 % | 3.99 % | 0.82 % | 0.00 % | 3 |
| EnergyCfd | H8 | 3.0 % | 6.04 % | 1.40 % | 0.00 % | 3 |
| EquityCfd | D1 | 3.0 % | 13.34 % | 6.94 % | 3.29 % | 9 |
| EquityCfd | H4 | 3.0 % | 11.80 % | 5.26 % | 2.50 % | 9 |
| FxMajor | D1 | 2.0 % | 1.65 % | 0.42 % | 0.00 % | 7 |
| FxMajor | H4 | 2.0 % | 0.56 % | 0.00 % | 0.00 % | 7 |
| FxMajor | H8 | 2.0 % | 0.85 % | 0.22 % | 0.00 % | 7 |
| FxMinorOrCross | D1 | 2.0 % | 1.67 % | 0.43 % | 0.00 % | 21 |
| FxMinorOrCross | H4 | 2.0 % | 0.58 % | 0.00 % | 0.00 % | 21 |
| FxMinorOrCross | H8 | 2.0 % | 0.87 % | 0.24 % | 0.00 % | 21 |
| IndexCfd | D1 | 2.5 % | 2.12 % | 1.65 % | 0.59 % | 8 |
| IndexCfd | H4 | 2.5 % | 1.82 % | 0.37 % | 0.17 % | 8 |
| IndexCfd | H8 | 2.5 % | 1.83 % | 0.91 % | 0.00 % | 5 |
| MetalCfd | D1 | 3.0 % | 2.80 % | 1.02 % | 0.23 % | 2 |
| MetalCfd | H4 | 3.0 % | 1.28 % | 0.00 % | 0.00 % | 2 |
| MetalCfd | H8 | 3.0 % | 1.75 % | 0.59 % | 0.00 % | 2 |

- Prag u = p80 al |gap| per simbol. ξ(p80) pe simbol: acțiuni −0,02…0,49; HK50 0,47; GER40 0,75; JPN225 −0,46; US500/NAS100 −0,47 (doar 10 excedențe).
- FX și metalele (≈ 1 redeschidere/săpt., < 10 excedențe peste p80) folosesc pooling pe clasă: FX major ξ = 0,61 (56 exc.), FX minor ξ = 0,61 (165), metale ξ = 0,40 (18).
- **Diagnostic de stabilitate:** ξ variază mult între p70/p80/p90 la seriile scurte (ex. AAPL 0,35 / 0,49 / −0,30). La crypto (proxy flash 15m, 7008 exc.) e stabil (0,21–0,27).
- Crypto folosește π = 1 pe o singură bară de 15m, ceea ce e anti-conservator (declarat). FX sub 2 % și HK50/acțiunile peste se confirmă.

## 5. Înainte/după pentru *.US și XAUUSD (v1/A1 → stress curent → central2)
P(blocaj) analitic e calculat pe celulă la IC 0,04 (ruină exp(−2μB/s²), B = 0,28P − 2,5·WCL). Valoarea 1,00 înseamnă μ ≤ 0: celula nu se tranzacționează.

| Simbol | H | cost bps v1/A1 → stress → central | N EUR v1 → min-lot 0,1 | IC* v1 → stress → central | WCL/P v1 → stress → central | fundabil BASE (v1/stress/central) | fundabil Val 1C (v1/stress/central) | P(blocaj) analitic IC 0,04 BASE (v1/stress/central) |
|---|---|---|---|---|---|---|---|---|
| XAUUSD | H4 | 1.55 → 1.77 → 1.55 | 2929 → 2928.6 | 0.049 → 0.056 → 0.049 | 35.33% → 35.35% → 35.33% | NU/NU/NU | NU/NU/NU | 1.00/1.00/1.00 |
| XAUUSD | H8 | 1.55 → 1.77 → 1.55 | 2929 → 2928.6 | 0.034 → 0.039 → 0.034 | 37.43% → 37.45% → 37.43% | NU/NU/NU | NU/NU/NU | 1.00/1.00/1.00 |
| XAUUSD | D1 | 1.55 → 1.77 → 1.55 | 2929 → 2928.6 | 0.018 → 0.021 → 0.018 | 43.65% → 43.67% → 43.65% | NU/NU/NU | NU/NU/NU | 1.00/1.00/1.00 |
| AAPL.US | H4 | 6.22 → 24.66 → 8.07 | 215 → 19.1 | 0.081 → 0.323 → 0.106 | 3.35% → 0.31% → 0.30% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| AAPL.US | D1 | 7.33 → 25.76 → 9.17 | 215 → 19.1 | 0.055 → 0.193 → 0.069 | 3.99% → 0.37% → 0.36% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| AMD.US | H4 | 6.22 → 40.13 → 9.61 | 125 → 10.4 | 0.057 → 0.371 → 0.089 | 2.26% → 0.20% → 0.19% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| AMD.US | D1 | 7.33 → 41.24 → 10.72 | 125 → 10.4 | 0.030 → 0.171 → 0.045 | 2.32% → 0.20% → 0.19% | DA/DA/DA | DA/DA/DA | 0.73/1.00/1.00 |
| AMZN.US | H4 | 6.22 → 24.50 → 8.05 | 190 → 19.3 | 0.078 → 0.307 → 0.101 | 2.95% → 0.31% → 0.30% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| AMZN.US | D1 | 7.33 → 25.61 → 9.16 | 190 → 19.3 | 0.047 → 0.165 → 0.059 | 3.53% → 0.37% → 0.36% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| GOOGL.US | H4 | 6.22 → 28.59 → 8.46 | 165 → 15.7 | 0.082 → 0.375 → 0.111 | 2.59% → 0.26% → 0.25% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| GOOGL.US | D1 | 7.33 → 29.70 → 9.57 | 165 → 15.7 | 0.048 → 0.196 → 0.063 | 3.07% → 0.30% → 0.29% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| INTC.US | H4 | 6.22 → 192.35 → 24.83 | 22 → 1.9 | 0.054 → 1.654 → 0.214 | 0.41% → 0.05% → 0.04% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| INTC.US | D1 | 7.33 → 193.46 → 25.94 | 22 → 1.9 | 0.025 → 0.665 → 0.089 | 0.41% → 0.05% → 0.04% | DA/DA/DA | DA/DA/DA | 0.08/1.00/1.00 |
| JPM.US | H4 | 6.22 → 21.20 → 7.72 | 230 → 23.5 | 0.098 → 0.334 → 0.122 | 3.40% → 0.36% → 0.35% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| JPM.US | D1 | 7.33 → 22.31 → 8.83 | 230 → 23.5 | 0.063 → 0.191 → 0.075 | 4.24% → 0.44% → 0.43% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| NVDA.US | H4 | 6.22 → 34.91 → 9.09 | 125 → 12.3 | 0.057 → 0.321 → 0.084 | 2.20% → 0.23% → 0.22% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| NVDA.US | D1 | 7.33 → 36.02 → 10.20 | 125 → 12.3 | 0.032 → 0.158 → 0.045 | 2.32% → 0.24% → 0.23% | DA/DA/DA | DA/DA/DA | 0.76/1.00/1.00 |
| PLTR.US | H4 | 6.22 → 38.34 → 9.43 | 75 → 11.0 | 0.038 → 0.234 → 0.057 | 1.39% → 0.21% → 0.20% | DA/DA/DA | DA/DA/DA | 0.62/1.00/1.00 |
| PLTR.US | D1 | 7.33 → 39.45 → 10.54 | 75 → 11.0 | 0.021 → 0.113 → 0.030 | 1.39% → 0.22% → 0.20% | DA/DA/DA | DA/DA/DA | 0.51/1.00/0.04 |
| XOM.US | H4 | 6.22 → 42.79 → 9.88 | 105 → 9.6 | 0.099 → 0.683 → 0.158 | 1.54% → 0.15% → 0.14% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |
| XOM.US | D1 | 7.33 → 43.90 → 10.99 | 105 → 9.6 | 0.064 → 0.385 → 0.096 | 1.82% → 0.18% → 0.17% | DA/DA/DA | DA/DA/DA | 1.00/1.00/1.00 |

Sumar: v1/A1 mean P(blk) eq 0.872 n IC*<=0.04 5 fundB 18; stress mean P(blk) eq 1.0 n IC*<=0.04 0 fundB 18; central2 mean P(blk) eq 0.947 n IC*<=0.04 1 fundB 18.
- **Cât din blocajul pe acțiuni era artefact OOS:** în v1 (lot 1 acțiune, RC-2 EST, fără comision), 5/18 celule de acțiuni aveau IC* ≤ 0,04, iar P(blocaj) medie pe celulă era 0,87. Cu captura curentă (stress, lot 0,1 + minim de comision), 0/18 celule sunt tranzacționabile la 0,04. Costul crește de ×2,5–7,5 (INTC: 193 bps). Cu tariful Dev (central2, fără minim), 1/18 celule (PLTR D1, IC* 0,030, P(blocaj) 0,04).
- La nivel de portofoliu, trecerea stress → central2 explică **31 %** din P(blocaj) la IC 0,04 pe D1 (0,084 → 0,058) și **37 %** pe MIX (0,226 → 0,142), plus o treaptă și jumătate de IC_min (0,15 → 0,10; 0,20 → 0,12).
- Lotul de 0,1 acțiuni reduce WCL/P de la 1,4–4,2 % la 0,04–0,44 %, deci acțiunile sunt fundabile la 300 EUR în toate scenariile. Bariera lor e costul pe ciclu, nu blocajul.
- XAU: comisionul OOS (0,22 bps) schimbă IC* cu 0,005–0,007, iar fundabilitatea rămâne NU. Impactul asupra R0-v1 e nul: XAU era deja NU în EXP-C1, iar oferta de cadență (0,040 / 0,0525) nu se schimbă.

## 6. (d) Orizont vs. cadență (analitic, central2; mediane pe celule, ρ̄ = 0,297)
| H | rezervă gap | lot | λ cicluri/săpt. | N_simultan | ΣM EUR (≤150) | ΣWCL aditiv EUR | CVaR(ρ̄) EUR | încape marja | încape Core (ΣWCL≤84 și WCL≤33,6) | încape Core dacă toate pe același factor (ΣWCL≤33,6) | încape Val 1C (CVaR≤90−R) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| D1 | BASE | ×1 | 36.4 | 7.28 | 190.0 | 103.2 | 64.7 | NU | NU | NU | DA |
| D1 | BASE | ×1 | 21.0 | 4.20 | 109.6 | 59.5 | 40.5 | DA | DA | NU | DA |
| D1 | BASE | ×0.1 | 36.4 | 7.28 | 19.0 | 10.3 | 6.5 | DA | DA | DA | DA |
| D1 | BASE | ×0.1 | 21.0 | 4.20 | 11.0 | 6.0 | 4.1 | DA | DA | DA | DA |
| D1 | BASE | ×0.01 | 36.4 | 7.28 | 1.9 | 1.0 | 0.6 | DA | DA | DA | DA |
| D1 | BASE | ×0.01 | 21.0 | 4.20 | 1.1 | 0.6 | 0.4 | DA | DA | DA | DA |
| D1 | B1% | ×1 | 36.4 | 7.28 | 190.0 | 46.0 | 28.8 | NU | DA | NU | DA |
| D1 | B1% | ×1 | 21.0 | 4.20 | 109.6 | 26.5 | 18.1 | DA | DA | DA | DA |
| D1 | B1% | ×0.1 | 36.4 | 7.28 | 19.0 | 4.6 | 2.9 | DA | DA | DA | DA |
| D1 | B1% | ×0.1 | 21.0 | 4.20 | 11.0 | 2.7 | 1.8 | DA | DA | DA | DA |
| D1 | B1% | ×0.01 | 36.4 | 7.28 | 1.9 | 0.5 | 0.3 | DA | DA | DA | DA |
| D1 | B1% | ×0.01 | 21.0 | 4.20 | 1.1 | 0.3 | 0.2 | DA | DA | DA | DA |
| H8 | BASE | ×1 | 36.4 | 2.43 | 63.3 | 32.1 | 24.6 | DA | DA | DA | DA |
| H8 | BASE | ×1 | 21.0 | 1.40 | 36.5 | 18.5 | 16.6 | DA | DA | DA | DA |
| H4 | BASE | ×1 | 36.4 | 1.21 | 31.7 | 14.7 | 13.7 | DA | DA | DA | DA |
| H4 | BASE | ×1 | 21.0 | 0.70 | 18.3 | 8.5 | 9.6 | DA | DA | DA | DA |

## 7. Verdict pe braț (sub ipotezele X: proxy categoria 3, IC constant liniar-gaussian, alocator re-implementat, termeni central2)
| Braț | Verdict |
|---|---|
| BASE (Core actual) | **Incompatibilitate demonstrată** la lot real: IC_min 0,10–0,20 vs IC demonstrat 0,040. La ×0,1: 0,08–0,12. La ×0,01: 0,03, cu NET ≈ 0 |
| (a) Val 1C | **Incompatibil cu DD < 30 %** așa cum e specificat (P(DD ≥ 30 %) 0,02–0,17), plus IC_min 0,15–0,30. Nu e recomandabil fără F ≥ 0,72 și CVaR aditiv sau conservator |
| (b) EVT gap | Nu scade IC_min (0,15–0,25). Reduce WCL pe FX, metale și indici și îl crește corect pe acțiuni și energie. **Incompatibilitate** la lot real |
| (a+b) | Cel mai slab: IC_min 0,25–0,30 la lot real, 0,20 la ×0,1 |
| (c) ×0,1 | Cel mai bun prag non-trivial: **0,08** (BASE MIX). Rămâne **×2 peste IC demonstrat** ⇒ incompatibilitate demonstrată sub X |
| (c) ×0,01 | **Fezabil formal** la IC 0,03 (≤ 0,04), dar **NET ≈ +0,3…+1,6 EUR/an** ⇒ fără avantaj economic. Condiționat de D19/D21 și de comisionul minim la micro-lot (PENDING_BROKER_COLLECTION). IC 0,04 nu trece BH, iar E598/E618/E623/E640 indică IC ≈ 0 |
| (d) | D1 la 36,4 cicluri/săpt. nu încape la lot real (marjă și ΣWCL). H8/H4 încap, dar au cost mai mare pe ciclu. La micro-lot încape totul |

## 8. Clasificarea datelor pe cele 7 categorii (doar ce s-a schimbat)
| Dată | Înainte | Acum | Notă |
|---|---|---|---|
| Comisioane istorice 2024–25 (FX, XAU, indici, crypto, acțiuni) | 1 Necăutate | **3 Neverificate** (VERIFIED_ARCHIVED_OFFICIAL pe arhive, PR #1307 draft, nerevizuit) | XAU 0; acțiuni fără minim |
| Termeni Core S1 (spread, swap, marjă, lot) | presupuși Dev | **OOS_DATED_TERMS** (captură nov.–dec. 2026, proiectată înapoi) | toate 19 simbolurile S1; 71 de celule derivate |
| Swap istoric pe instrument | 2 | **6 Indisponibilitate demonstrată (public)**. Folosit ca SWAP_PROXY + OOS_DATED_TERMS | doar jobul protejat sau brokerul |
| Marja retail istorică | 1 | **3** (ESMA retail, PROXY în #1307) | treptele pro doar 2024-05-15 → 2025-07-16, nefolosite |
| Lista de micro-contracte (D19/D21), comision minim la micro-lot | 2 | 2: **PENDING_BROKER_COLLECTION** | decide brațul (c) |
| Lotul minim al acțiunilor (0,1) | 3 | 3 (inventar COORDINATOR) | schimbă N de ×10 |
| Distribuția gap-urilor C5 (EVT) | 3 | 3, cu GPD și diagnostic de stabilitate | serii scurte la FX și US |
| META/MSFT/TSLA (serii proxy) | — | **2 Necolectate** în proxy | doar prin jobul protejat |
| Spread acțiuni | 3 (RC-2 EST) | 3: PENDING_BROKER_COLLECTION | 5 bps EST |

## 9. PENDING_BROKER_COLLECTION (fără a fi marcate „necunoscute”)
D19/D21 (micro-contracte), comisionul minim pe ordin la micro-lot, spread-urile acțiunilor, ratele swap 2024–25, lotul și pasul istoric, ratele de conversie, metadatele META/MSFT/TSLA. După sigilarea artefactelor, finanțabilitatea la 300 EUR se recalculează din termenii reali prin `--aggregates`.

## 10. Deviații declarate
1. Sursa termenilor centrali s-a schimbat (A2) față de prereg 5dfe081d: tabelul #1307 (draft). Stresul = captura curentă.
2. Central A1 a rulat cu căutarea liniară, iar central2 și stress cu căutarea binară (aceeași definiție de IC_min). Pentru stres am rulat doar subsetul din A1.
3. Stop mean-neutral (prereg: stopul nu schimbă media), adăugat după testul de funcționare: fără el, pierderile depășeau WCL fără sens fizic.
4. Crypto: proxy flash 15m cu π = 1 (anti-conservator). Pooling GPD pe clasă la FX și metale.
5. Descompunerea BRUT/cost din §2.1 e aproximativă (ponderi egale).

## 11. Limite
Proxy categoria 3 (Yahoo 1h, Binance 15m), nu bare Core. Simulatorul de portofoliu nu e reconciliat cu replay-ul Core: verdictele sunt sub ipotezele X, nu KILL. DD e calculat pe equity realizat (fără MTM intra-poziție). Cap-ul de factor e aproximat pe clasă. CVaR e aproximat ca √(wᵀCw) cu ρ̄ unic. Ceasul e comun, 120 h/săpt. IC e constant și liniar-gaussian. Swap PROXY. Datele #1307 nu sunt încă revizuite.

## 12. Dovezi (în `/workspace/mxm-work/r0-feasibility/v2/`, sha256)
- `r0v2_make_aggregates.py` 0e3d1097…; `r0v2_sim.py` 916c1522… (versiunea finală, cu căutare binară);
- agregate: `central2` 62328ecd…, `stress` 5a2bdadc…, `central` (A1) af016e0e…;
- rezultate: `out_aggregates_proxy_central2/r0v2_results.json` b9e0443d…, `…_stress/…` 10a52579…, `…_central/…` d044fa98…;
- tabele: `r0v2_tables.py` 62b3d210…, `r0v2_beforeafter.py` 939e9a9f…, `r0v2_decomp.py` c5505e5c…; tabel istoric #1307: `terms_ff1633fd/`.
- Re-rulare pe datele autentice: `python3 r0v2_sim.py --aggregates <job_COORDINATOR.json> --paths 4000`.
