# R1 — Etapa exploratorie pe PROXY (E1): rezultate · **PROXY / EXPLORATORIU · FĂRĂ VERDICT DE ADMITERE**

**Autor:** MXM QUANT RESEARCHER · **Data:** 2026-12-31, 22:18 EET (UTC+2) · **Destinatar:** MXM DIRECTOR
**Preînregistrare:** `quant-r1-signal-discovery-prereg.md` sha256 `698d099c…4444d7`… (manifest `r1-signal/prereg_manifest.json`). **Lock OWNER:** `OWNER_SUSPEND.lock` ABSENT (verificat 21:44 EET).
**Statut:** etapă **E1 PROXY, exploratorie**. Conform preînregistrării §2/§11: **fără KILL, fără propunere de activare, fără verdict de admitere**. Toate cifrele sunt pe date PROXY (Yahoo 1h futures/cash, Binance spot), nu Pepperstone. Evaluatorul e Python (auxiliar); simulatorul e reconciliat cu Mxm.Core (vezi §4).
**Zero OOS:** `max_ts_used` = 2025-09-30T23:00Z (deschiderea ultimei bare) pe toate sursele; 50 de rânduri OOS/rulare (câte unul per fișier Yahoo 1h) excluse la încărcare, înainte de citirea valorilor; Binance 0.

> **Limită obligatorie (DIRECTOR):** Yahoo 1h acoperă doar ~34 de săptămâni evaluabile (2025-02-03→2025-09-30, după warm-up). **Din acest eșantion nu se trage nicio concluzie despre persistența sau stabilitatea în timp a vreunui semnal.** Numărul de fold-uri cu IC>0 și săptămânile cu ≥21 de cicluri sunt raportate doar descriptiv. Etapa confirmatorie se face pe date autentice, printr-un job protejat de custodie care publică doar agregate.

---

## 0. Pe scurt

1. **Nicio configurație nu trece BH** (q = 0,10, m = 54): q minim = 0,351. Nicio limită inferioară 95% nu atinge pragul T3 (0,03); cea mai mare e 0,011 (H5.L4.D1).
2. **Cel mai bun IC realizat:** H5.L4.D1 (intermarket, lider USDf/US500/XAU/Crude pe 4 bare, D1) = **0,056** [0,011; 0,110], față de **0,157** pe antrenare (ρ_obs = 0,36); IC net 0,005; doar 80 de timestamp-uri (6 fold-uri antrenabile).
3. **Momentum-ul (H1, H3, H4, H7) are IC realizat negativ pe PROXY feb–sep 2025:** 30 configurații au tot intervalul 95% sub 0 (ex. H4.W24.D1 −0,082 [−0,137; −0,042]). Sub preînregistrare orientarea e fixată („+ = long”), deci asta **nu** e o descoperire. O ipoteză de mean-reversion ar cere o preînregistrare nouă, testată pe date autentice.
4. **Sanity check IC 0,040:** H1.L24.U.D1 dă **-0,064** [-0,129; -0,021] pe PROXY, față de +0,040 în Core `50599878053` pe S1. Sursele **nu sunt comparabile**: PROXY față de tick-uri Pepperstone, 56 față de 13 simboluri, feb–sep 2025 față de oct 2024–sep 2025, grilă 21:00 UTC ne-suprapusă față de toate barele.
5. **μ supraestimat (adăugarea DIRECTOR b):** pe configurațiile cu IC de antrenare > 0,01, IC_train mediu ≈ 0,095, iar IC_real mediu ≈ 0,011 (ρ_obs median ≈ 0,08). H5 (ridge) e cel mai supra-ajustat (ρ 0,01–0,36). Pe simulatorul reconciliat, la IC_true 0,08, **K1 (IC in-sample) dă P(DD≥30%) punctual 0,9–1,4%, NEDECIS față de τ la toate cele trei loturi** (Wilson conține 1%; nu e confirmat pe 4000 de căi). K2 e NEDECIS la ×0,1 și ×0,01. **K3 și K4 sunt CONFORME în toate cele 24 de puncte.**
6. **Poarta m\*:** **NEdeclanșată**. Niciun IC realizat punctual pe walk-forward nu e ≥ 0,10 (maximul e 0,056). Notă: 4 configurații au IC **de antrenare** ≥ 0,10 (H5.L4.H8 0,125; H5.L4.D1 0,157; H5.L24.H8 0,150; H5.L24.D1 0,223), dar declanșatorul preînregistrat e IC-ul realizat.
7. **Reconcilierea μ-nepotrivit cu CoreDriver: RECONCILIAT** pe 3 configurații, cu 3 350 545 de decizii identice, 0 nepotriviri, 370 460 de închideri identice și o diferență NET pe cale ≤ 4,8·10⁻¹² EUR. Regresia I1 (IC_est = IC_true ⇒ bit-identic cu simulatorul original): 3/3 identice.

## 1. Ce s-a rulat

- Cod: `r1-signal/code/r1_explore.py` v2 sha256 `b3528a4b…cfde` (v1 `2a4d8e42…`, vezi DEV-1). E0: self-test pe date sintetice (filtrul OOS și C2 look-ahead pe 11 feature-uri), trecut înainte de orice citire.
- Date: 50 de fișiere Yahoo 1h (`r0-feasibility/data/yahoo/*_1h.json`) și Binance 15m → H1 pentru BTC, ETH, SOL, XRP, ADA, DOGE (56 de simboluri, 7 clase). Costuri: `aggregates_proxy_central2.json` (62328ecd…).
- Walk-forward: antrenare inițială 2025-02-03→2025-02-28; test martie…septembrie 2025 (7 fold-uri), cu antrenare expandabilă, purge H și embargo 24 h (48 h la D1).
- IC Spearman transversal pe grila ne-suprapusă (H4: 00/04/…/20; H8: 00/08/16; D1: 21:00 UTC), mediat pe timp. Bootstrap pe blocuri mobile (30/15/5 timestamp-uri), B = 5000, seed 20261231. p unilateral; BH q = 0,10 pe toate cele 54 (H8: p = 1, PENDING_BROKER_COLLECTION).
- Controale: C1 placebo (200 de permutări transversale), |medie| maximă 0,0030 < 0,005 ⇒ **trece**. C2 trece pe sintetic. C3 (semnal decalat cu un orizont): niciun IC decalat nu depășește IC-ul nedecalat într-un mod care să indice scurgere.
- Log de expunere: `r1-signal/exposure_log.jsonl` (435 de linii: 114 PRE_READ, 114 POST_READ, 102 PRE_COMPUTE, 102 POST_COMPUTE, plus CODE_FREEZE; cele două rulări v1 și v2).

## 2. Top-10 configurații după IC realizat (OOF)

| # | Configurație | IC estimat (antrenare) | IC realizat (OOF) | IC 95% bootstrap | p unilateral | q BH | ρ_obs | IC net | P(fav) brut / net | fold-uri IC>0 | n timestamp-uri |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | H5.L4.D1 | 0,157 | **0,056** | [0,011; 0,110] | 0,021 | 0,378 | 0,36 | 0,005 | 0,514 / 0,487 | 4/7 | 80 |
| 2 | H6.k-1.H8 | 0,004 | **0,029** | [0,007; 0,052] | 0,007 | 0,351 | 7,33 | -0,066 | 0,512 / 0,468 | 7/7 | 425 |
| 3 | H6.k-1.D1 | 0,027 | **0,025** | [-0,014; 0,063] | 0,090 | 1,000 | 0,91 | -0,027 | 0,505 / 0,483 | 5/7 | 121 |
| 4 | H6.k-1.H4 | -0,012 | **0,016** | [-0,002; 0,030] | 0,013 | 0,351 | -1,28 | -0,128 | 0,504 / 0,440 | 6/7 | 881 |
| 5 | H5.L24.H8 | 0,150 | **0,011** | [-0,015; 0,049] | 0,395 | 1,000 | 0,07 | -0,073 | 0,506 / 0,463 | 5/7 | 405 |
| 6 | H5.L24.D1 | 0,223 | **0,009** | [-0,059; 0,089] | 0,485 | 1,000 | 0,04 | -0,044 | 0,499 / 0,470 | 3/7 | 80 |
| 7 | H2.L24.D1 | 0,039 | **0,009** | [-0,035; 0,051] | 0,344 | 1,000 | 0,23 | -0,029 | 0,507 / 0,483 | 3/7 | 121 |
| 8 | H5.L4.H4 | 0,093 | **0,007** | [-0,014; 0,031] | 0,272 | 1,000 | 0,08 | -0,130 | 0,497 / 0,432 | 4/7 | 836 |
| 9 | H2.L24.H4 | 0,014 | **0,001** | [-0,017; 0,018] | 0,440 | 1,000 | 0,10 | -0,119 | 0,508 / 0,413 | 4/7 | 881 |
| 10 | H5.L24.H4 | 0,099 | **0,001** | [-0,018; 0,023] | 0,563 | 1,000 | 0,01 | -0,118 | 0,496 / 0,431 | 3/7 | 836 |

ρ_obs = IC_real / IC_train. Când IC_train ≈ 0, raportul nu e informativ (ex. H6.k-1.H8: 7,33).

## 3. Toate cele 54 de configurații

| Configurație | IC_train | IC_real | IC 95% | p | q BH | ρ_obs | IC net | IC pooled | IC decalat (C3) | placebo medie (C1) | P_fav brut | P_fav net | K1/K2/K3/K4 | trades K4 | NET K4 bps |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| H1.L24.U.H4 | -0,024 | -0,030 | [-0,053; -0,011] | 0,996 | 1,000 | 1,27 | -0,166 | -0,012 | -0,027 | 0,0002 | 0,486 | 0,423 | 0,001 / 0,004 / 0,004 / 0,002 | 32 | 139 |
| H1.L24.U.H8 | -0,004 | -0,032 | [-0,068; -0,009] | 0,963 | 1,000 | 7,45 | -0,124 | -0,016 | -0,040 | -0,0010 | 0,486 | 0,445 | 0,016 / 0,001 / 0,000 / 0,000 | 0 | 0 |
| H1.L24.U.D1 | -0,018 | -0,064 | [-0,129; -0,021] | 0,971 | 1,000 | 3,54 | -0,113 | -0,038 | -0,007 | -0,0011 | 0,476 | 0,454 | 0,010 / 0,000 / 0,000 / 0,000 | 0 | 0 |
| H1.L24.C.H4 | -0,021 | -0,028 | [-0,051; -0,011] | 0,996 | 1,000 | 1,35 | -0,172 | -0,016 | -0,027 | 0,0002 | 0,486 | 0,424 | -0,004 / 0,001 / 0,002 / 0,000 | 0 | 0 |
| H1.L24.C.H8 | -0,007 | -0,038 | [-0,071; -0,018] | 0,988 | 1,000 | 5,06 | -0,133 | -0,027 | -0,042 | -0,0009 | 0,486 | 0,444 | 0,010 / 0,004 / 0,004 / 0,001 | 132 | 6321 |
| H1.L24.C.D1 | -0,018 | -0,051 | [-0,111; -0,012] | 0,949 | 1,000 | 2,82 | -0,103 | -0,033 | -0,018 | -0,0015 | 0,482 | 0,461 | -0,002 / 0,003 / 0,005 / 0,001 | 40 | 1164 |
| H1.L72.U.H4 | -0,030 | -0,032 | [-0,049; -0,016] | 1,000 | 1,000 | 1,05 | -0,169 | -0,011 | -0,035 | 0,0001 | 0,483 | 0,419 | -0,006 / -0,001 / 0,000 / 0,000 | 0 | 0 |
| H1.L72.U.H8 | -0,025 | -0,041 | [-0,067; -0,018] | 1,000 | 1,000 | 1,63 | -0,132 | -0,020 | -0,028 | -0,0001 | 0,479 | 0,438 | -0,002 / -0,000 / 0,000 / 0,000 | 0 | 0 |
| H1.L72.U.D1 | -0,062 | -0,064 | [-0,112; -0,020] | 0,996 | 1,000 | 1,02 | -0,115 | -0,042 | -0,001 | -0,0003 | 0,478 | 0,456 | -0,050 / -0,016 / -0,009 / 0,000 | 0 | 0 |
| H1.L72.C.H4 | -0,025 | -0,028 | [-0,046; -0,013] | 0,999 | 1,000 | 1,15 | -0,174 | -0,010 | -0,033 | 0,0001 | 0,487 | 0,423 | -0,004 / -0,001 / -0,000 / 0,000 | 0 | 0 |
| H1.L72.C.H8 | -0,017 | -0,033 | [-0,059; -0,010] | 0,995 | 1,000 | 1,99 | -0,130 | -0,021 | -0,021 | -0,0004 | 0,487 | 0,445 | -0,000 / 0,000 / 0,000 / 0,000 | 0 | 0 |
| H1.L72.C.D1 | -0,049 | -0,049 | [-0,098; -0,005] | 0,975 | 1,000 | 0,99 | -0,102 | -0,035 | -0,002 | -0,0005 | 0,490 | 0,467 | -0,042 / -0,002 / 0,000 / 0,000 | 0 | 0 |
| H1.L120.U.H4 | -0,024 | -0,025 | [-0,045; -0,007] | 0,993 | 1,000 | 1,03 | -0,162 | -0,012 | -0,026 | -0,0003 | 0,487 | 0,423 | -0,005 / -0,000 / 0,000 / 0,000 | 0 | 0 |
| H1.L120.U.H8 | -0,023 | -0,028 | [-0,060; -0,002] | 0,961 | 1,000 | 1,25 | -0,121 | -0,020 | -0,023 | -0,0004 | 0,487 | 0,445 | -0,011 / -0,000 / 0,000 / 0,000 | 0 | 0 |
| H1.L120.U.D1 | -0,049 | -0,032 | [-0,087; 0,016] | 0,865 | 1,000 | 0,65 | -0,084 | -0,023 | -0,012 | 0,0000 | 0,490 | 0,467 | -0,039 / -0,004 / 0,000 / 0,000 | 0 | 0 |
| H1.L120.C.H4 | -0,022 | -0,028 | [-0,048; -0,011] | 0,995 | 1,000 | 1,26 | -0,173 | -0,015 | -0,026 | -0,0001 | 0,488 | 0,424 | -0,005 / -0,000 / 0,000 / 0,000 | 0 | 0 |
| H1.L120.C.H8 | -0,017 | -0,027 | [-0,060; -0,003] | 0,948 | 1,000 | 1,62 | -0,125 | -0,025 | -0,013 | -0,0007 | 0,488 | 0,447 | -0,007 / -0,002 / -0,000 / 0,000 | 0 | 0 |
| H1.L120.C.D1 | -0,042 | -0,032 | [-0,083; 0,015] | 0,870 | 1,000 | 0,75 | -0,085 | -0,020 | -0,012 | -0,0003 | 0,490 | 0,468 | -0,020 / -0,001 / -0,000 / 0,000 | 0 | 0 |
| H2.L24.H4 | 0,014 | 0,001 | [-0,017; 0,018] | 0,440 | 1,000 | 0,10 | -0,119 | -0,007 | 0,018 | -0,0002 | 0,508 | 0,413 | 0,016 / -0,001 / 0,002 / 0,001 | 3 | 7 |
| H2.L24.H8 | 0,020 | -0,001 | [-0,030; 0,022] | 0,490 | 1,000 | -0,06 | -0,058 | -0,002 | -0,023 | 0,0009 | 0,506 | 0,452 | -0,106 / -0,070 / -0,039 / 0,002 | 29 | 639 |
| H2.L24.D1 | 0,039 | 0,009 | [-0,035; 0,051] | 0,344 | 1,000 | 0,23 | -0,029 | 0,015 | -0,009 | -0,0007 | 0,507 | 0,483 | 0,146 / 0,106 / 0,076 / 0,049 | 246 | -31828 |
| H3.L48.H4 | -0,018 | -0,020 | [-0,040; -0,003] | 0,974 | 1,000 | 1,09 | -0,147 | -0,005 | -0,021 | 0,0002 | 0,489 | 0,427 | 0,004 / 0,002 / 0,001 / 0,000 | 29 | -1146 |
| H3.L48.H8 | -0,019 | -0,026 | [-0,057; 0,000] | 0,947 | 1,000 | 1,42 | -0,110 | -0,007 | -0,034 | -0,0001 | 0,488 | 0,447 | 0,006 / 0,001 / 0,000 / 0,000 | 0 | 0 |
| H3.L48.D1 | -0,047 | -0,057 | [-0,112; -0,012] | 0,977 | 1,000 | 1,20 | -0,105 | -0,031 | -0,013 | -0,0020 | 0,469 | 0,448 | -0,030 / -0,001 / 0,000 / 0,000 | 0 | 0 |
| H3.L120.H4 | -0,024 | -0,025 | [-0,045; -0,007] | 0,993 | 1,000 | 1,03 | -0,151 | -0,012 | -0,026 | -0,0003 | 0,488 | 0,424 | -0,005 / -0,000 / 0,000 / 0,000 | 0 | 0 |
| H3.L120.H8 | -0,023 | -0,028 | [-0,060; -0,002] | 0,961 | 1,000 | 1,25 | -0,113 | -0,020 | -0,023 | -0,0004 | 0,486 | 0,446 | -0,011 / -0,000 / 0,000 / 0,000 | 0 | 0 |
| H3.L120.D1 | -0,049 | -0,032 | [-0,087; 0,016] | 0,865 | 1,000 | 0,65 | -0,080 | -0,023 | -0,012 | 0,0000 | 0,486 | 0,464 | -0,039 / -0,004 / 0,000 / 0,000 | 0 | 0 |
| H3.L240.H4 | -0,018 | -0,014 | [-0,037; 0,004] | 0,864 | 1,000 | 0,76 | -0,139 | -0,015 | -0,017 | -0,0000 | 0,494 | 0,432 | -0,015 / -0,002 / -0,001 / 0,000 | 0 | 0 |
| H3.L240.H8 | -0,010 | -0,020 | [-0,054; 0,007] | 0,848 | 1,000 | 1,90 | -0,100 | -0,021 | -0,028 | -0,0001 | 0,495 | 0,454 | -0,008 / -0,002 / -0,001 / 0,000 | 0 | 0 |
| H3.L240.D1 | -0,053 | -0,040 | [-0,098; 0,008] | 0,915 | 1,000 | 0,76 | -0,086 | -0,031 | -0,022 | -0,0005 | 0,484 | 0,462 | -0,049 / -0,026 / -0,020 / 0,000 | 3 | -147 |
| H4.W24.H4 | -0,022 | -0,025 | [-0,045; -0,008] | 0,995 | 1,000 | 1,16 | -0,147 | -0,004 | -0,035 | 0,0003 | 0,485 | 0,423 | 0,002 / 0,001 / 0,000 / 0,000 | 0 | 0 |
| H4.W24.H8 | -0,008 | -0,034 | [-0,063; -0,013] | 0,991 | 1,000 | 4,35 | -0,117 | -0,013 | -0,046 | -0,0001 | 0,485 | 0,444 | 0,013 / 0,006 / 0,004 / 0,003 | 111 | 822 |
| H4.W24.D1 | -0,030 | -0,082 | [-0,137; -0,042] | 1,000 | 1,000 | 2,79 | -0,129 | -0,057 | -0,038 | -0,0005 | 0,466 | 0,444 | -0,009 / 0,001 / 0,000 / 0,000 | 0 | 0 |
| H4.W72.H4 | -0,020 | -0,029 | [-0,047; -0,013] | 0,999 | 1,000 | 1,39 | -0,154 | -0,008 | -0,035 | 0,0003 | 0,488 | 0,425 | 0,006 / 0,001 / -0,001 / 0,000 | 0 | 0 |
| H4.W72.H8 | -0,018 | -0,039 | [-0,066; -0,018] | 1,000 | 1,000 | 2,21 | -0,123 | -0,017 | -0,044 | 0,0000 | 0,485 | 0,443 | 0,009 / 0,004 / 0,003 / 0,003 | 87 | 250 |
| H4.W72.D1 | -0,048 | -0,082 | [-0,137; -0,037] | 0,999 | 1,000 | 1,69 | -0,129 | -0,056 | -0,020 | -0,0013 | 0,468 | 0,447 | -0,027 / 0,000 / 0,000 / 0,000 | 0 | 0 |
| H5.L4.H4 | 0,093 | 0,007 | [-0,014; 0,031] | 0,272 | 1,000 | 0,08 | -0,130 | 0,013 | -0,009 | -0,0004 | 0,497 | 0,432 | 0,107 / 0,089 / 0,093 / 0,067 | 5679 | -12393 |
| H5.L4.H8 | 0,125 | -0,010 | [-0,043; 0,021] | 0,707 | 1,000 | -0,08 | -0,097 | -0,001 | 0,009 | -0,0005 | 0,495 | 0,451 | 0,143 / 0,122 / 0,125 / 0,092 | 6175 | -14315 |
| H5.L4.D1 | 0,157 | 0,056 | [0,011; 0,110] | 0,021 | 0,378 | 0,36 | 0,005 | 0,054 | -0,033 | -0,0009 | 0,514 | 0,487 | 0,148 / 0,121 / 0,123 / 0,081 | 2470 | 5632 |
| H5.L24.H4 | 0,099 | 0,001 | [-0,018; 0,023] | 0,563 | 1,000 | 0,01 | -0,118 | -0,000 | -0,002 | -0,0004 | 0,496 | 0,431 | 0,119 / 0,105 / 0,105 / 0,078 | 7952 | -12499 |
| H5.L24.H8 | 0,150 | 0,011 | [-0,015; 0,049] | 0,395 | 1,000 | 0,07 | -0,073 | 0,004 | -0,003 | -0,0009 | 0,506 | 0,463 | 0,170 / 0,151 / 0,152 / 0,112 | 7760 | -23167 |
| H5.L24.D1 | 0,223 | 0,009 | [-0,059; 0,089] | 0,485 | 1,000 | 0,04 | -0,044 | 0,009 | 0,016 | -0,0030 | 0,499 | 0,470 | 0,169 / 0,143 / 0,148 / 0,105 | 2869 | -11285 |
| H6.k0.H4 | -0,030 | -0,013 | [-0,030; -0,001] | 0,935 | 1,000 | 0,44 | -0,102 | -0,003 | -0,007 | -0,0004 | 0,492 | 0,436 | -0,013 / -0,002 / -0,002 / 0,000 | 39 | -1192 |
| H6.k0.H8 | -0,009 | -0,005 | [-0,029; 0,012] | 0,561 | 1,000 | 0,55 | -0,066 | -0,001 | -0,025 | 0,0000 | 0,499 | 0,459 | 0,009 / 0,004 / 0,002 / 0,000 | 0 | 0 |
| H6.k0.D1 | 0,001 | -0,031 | [-0,081; 0,006] | 0,855 | 1,000 | -25,29 | -0,064 | -0,009 | 0,031 | -0,0003 | 0,479 | 0,461 | 0,018 / 0,004 / 0,002 / 0,000 | 0 | 0 |
| H6.k-1.H4 | -0,012 | 0,016 | [-0,002; 0,030] | 0,013 | 0,351 | -1,28 | -0,128 | 0,010 | 0,017 | -0,0007 | 0,504 | 0,440 | -0,016 / -0,006 / -0,007 / 0,000 | 0 | 0 |
| H6.k-1.H8 | 0,004 | 0,029 | [0,007; 0,052] | 0,007 | 0,351 | 7,33 | -0,066 | 0,017 | 0,014 | 0,0007 | 0,512 | 0,468 | -0,003 / 0,000 / 0,000 / 0,000 | 0 | 0 |
| H6.k-1.D1 | 0,027 | 0,025 | [-0,014; 0,063] | 0,090 | 1,000 | 0,91 | -0,027 | 0,020 | 0,044 | 0,0002 | 0,505 | 0,483 | -0,003 / -0,008 / -0,008 / 0,002 | 67 | 1172 |
| H7.H4 | -0,026 | -0,022 | [-0,038; -0,008] | 0,997 | 1,000 | 0,85 | -0,123 | -0,008 | -0,026 | -0,0001 | 0,481 | 0,420 | -0,004 / 0,000 / 0,000 / 0,000 | 0 | 0 |
| H7.H8 | -0,025 | -0,032 | [-0,057; -0,012] | 0,997 | 1,000 | 1,29 | -0,099 | -0,013 | -0,028 | -0,0004 | 0,478 | 0,439 | -0,003 / 0,000 / 0,000 / 0,000 | 0 | 0 |
| H7.D1 | -0,053 | -0,058 | [-0,100; -0,019] | 0,997 | 1,000 | 1,10 | -0,095 | -0,039 | -0,000 | -0,0009 | 0,463 | 0,443 | -0,043 / -0,013 / -0,006 / 0,000 | 0 | 0 |
| H8.H4 | — | — | — | 1 (p fixat) | 1,000 | — | — | — | — | — | — | — | — | — | PENDING_BROKER_COLLECTION (D13) |
| H8.H8 | — | — | — | 1 (p fixat) | 1,000 | — | — | — | — | — | — | — | — | — | PENDING_BROKER_COLLECTION (D13) |
| H8.D1 | — | — | — | 1 (p fixat) | 1,000 | — | — | — | — | — | — | — | — | — | PENDING_BROKER_COLLECTION (D13) |

**Identități de construcție (observație, nu eroare):** IC-ul Spearman transversal e invariant la scăderea unei constante per timestamp, deci H1.L120.U.* ≡ H3.L120.* (cifre identice). BH a păstrat m = 54 (conservator). Vezi DEV-12.

**Profit monetizabil (regula de admitere Core, K4, pe test):** H5.L4.D1: 2470 de tranzacții, BRUT +19 360 bps, costuri 13 727 bps, NET +5 632 bps; în EUR la lot minim: BRUT +354,7, costuri 368,9, **NET −14,2 EUR**. Diferența de semn bps/EUR vine din ponderarea pe notional (crypto și indici au notional mare). Costurile sunt agregate (spread + comision + slippage + swap advers PROXY, `costRtBps` central2) și nu pot fi separate pe componente pe PROXY (DEV-5).

## 4. Extensia simulatorului (μ estimat ≠ μ adevărat) și reconcilierea cu Core

- Copie în `r1-signal/sim/` (originalul `r0-feasibility/v2/recon/` e neatins). `model.py` sha `acb96ffa…`: `cfg['IC_est']` alimentează admiterea, scorul și edge-ul Kelly (inputul `gmu` al Core), iar `cfg['IC']` alimentează drift-ul tape-ului (μ realizat). `recon_run.py` sha `60568793…` folosește CoreDriver-ul **pre-compilat** din `recon/driver-bin` (Mxm.Core efcc1a0c); nu s-a făcut niciun build .NET.
- **I1 (regresie):** IC_est = IC_true și IC_est absent dau ieșiri identice cu modelul original pe D1×1 IC 0,10, MIX×0,1 IC 0,08 și D1×0,01 IC 0,04, cu 200 de căi (`regression_I1.json`).
- **Reconcilierea decizie-cu-decizie (24 de căi fiecare, Core primește μ estimat, realizarea folosește μ adevărat):**

| Rulare | IC_true | IC_est | celule | decizii identice | nepotriviri | închideri identice | max |ΔNET| pe cale | ΔDD | HARD21 / cicluri nepotrivite |
|---|---|---|---|---|---|---|---|---|---|
| mm1 D1 ×1 | 0,06 | 0,15 | 49 | 1 413 020 / 1 413 020 | 0 | 66 634 / 66 634 | 4,8e-12 | 3,3e-15 | 0 / 0 |
| mm2 MIX ×0,1 | 0,04 | 0,08 | 67 | 1 841 880 / 1 841 880 | 0 | 275 957 / 275 957 | 2,4e-12 | 2,9e-15 | 0 / 0 |
| mm3 D1 ×0,01 | 0,08 | 0,03 | 6 | 95 645 / 95 645 | 0 | 27 869 / 27 869 | 2,9e-12 | 2,9e-15 | 0 / 0 |

**Stare: RECONCILIAT** pentru modul μ-nepotrivit (nu UNRECONCILED_PYTHON). Fișiere: `sim/runs/mm*/recon.json`.

## 5. Simulatorul cu K1–K4 (1000 de căi, seed 20261231, 47 de săptămâni, D1, agregate PROXY central2)

Configurații: (a) **REAL** = H5.L4.D1, singura dintre primele 3 cu μ calibrat pozitiv: IC_true = IC_real 0,056, IC_est = K-urile calibrate pe walk-forward. (b) **H6.k-1.H8 și H6.k-1.D1** (locurile 2–3) au K1–K3 ≤ 0 și K4 ≈ 0, deci **zero celule admisibile** (Core nu tranzacționează) și nu au fost simulate. (c) Pentru că nimic nu e relevant statistic, am rulat și nivelurile **SYN 0,04 / 0,06 / 0,08**, cu K1 = IC/0,36 (ρ_obs al H5.L4.D1) și K2–K4 = K1 × {0,726; 0,522; 0,336} (rapoartele mediane K/K1 din E1); vezi DEV-9. K0 = oracol (IC_est = IC_true).

| Rulare | Lot | K | IC_est | celule | P(DD≥30%) [Wilson 95%] | τ | P(HARD21) | P(blocaj) | BRUT med EUR | costuri med EUR | NET med EUR | NET p05 | DD med |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| REAL:H5.L4.D1 (IC_true 0,056) | ×1 | K0 | 0,056 | 22 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,000 | 0,000 | 64 | 15 | 49 | 15 | 0,03 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×1 | K1 | 0,148 | 49 | 0,0010 [0,0002; 0,0056] | CONFORM | 0,832 | 0,001 | 343 | 190 | 149 | -55 | 0,24 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×1 | K2 | 0,121 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,889 | 0,000 | 427 | 210 | 210 | -34 | 0,23 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×1 | K3 | 0,123 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,883 | 0,000 | 414 | 208 | 206 | -39 | 0,23 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×1 | K4 | 0,081 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,998 | 0,001 | 317 | 109 | 210 | 39 | 0,12 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,1 | K0 | 0,056 | 22 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 192 | 54 | 137 | 30 | 0,09 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,1 | K1 | 0,148 | 49 | 0,0040 [0,0016; 0,0102] | NEDECIS | 0,960 | 0,007 | 245 | 166 | 81 | -68 | 0,27 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,1 | K2 | 0,121 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,983 | 0,001 | 291 | 177 | 111 | -64 | 0,26 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,1 | K3 | 0,123 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,982 | 0,002 | 283 | 177 | 107 | -61 | 0,26 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,1 | K4 | 0,081 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 367 | 171 | 192 | -36 | 0,23 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,01 | K0 | 0,056 | 22 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 288 | 92 | 193 | -1 | 0,17 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,01 | K1 | 0,148 | 49 | 0,0060 [0,0028; 0,0130] | NEDECIS | 0,986 | 0,008 | 201 | 148 | 52 | -71 | 0,27 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,01 | K2 | 0,121 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,989 | 0,006 | 249 | 163 | 89 | -66 | 0,26 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,01 | K3 | 0,123 | 49 | 0,0010 [0,0002; 0,0056] | CONFORM | 0,987 | 0,008 | 245 | 159 | 86 | -67 | 0,26 |
| REAL:H5.L4.D1 (IC_true 0,056) | ×0,01 | K4 | 0,081 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 343 | 169 | 172 | -46 | 0,25 |
| SYN:IC0.04 (IC_true 0,040) | ×1 | K0 | 0,040 | 11 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,000 | 1,000 | 0 | 0 | 0 | 0 | 0,00 |
| SYN:IC0.04 (IC_true 0,040) | ×1 | K1 | 0,111 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,879 | 0,000 | 359 | 191 | 176 | -42 | 0,23 |
| SYN:IC0.04 (IC_true 0,040) | ×1 | K2 | 0,081 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,998 | 0,001 | 268 | 101 | 165 | 17 | 0,13 |
| SYN:IC0.04 (IC_true 0,040) | ×1 | K3 | 0,058 | 24 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,002 | 0,000 | 72 | 18 | 54 | 14 | 0,04 |
| SYN:IC0.04 (IC_true 0,040) | ×1 | K4 | 0,037 | 10 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,000 | 1,000 | 0 | 0 | 0 | 0 | 0,00 |
| SYN:IC0.04 (IC_true 0,040) | ×0,1 | K0 | 0,040 | 11 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,000 | 0,000 | 38 | 8 | 29 | 6 | 0,02 |
| SYN:IC0.04 (IC_true 0,040) | ×0,1 | K1 | 0,111 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,980 | 0,000 | 226 | 156 | 67 | -69 | 0,26 |
| SYN:IC0.04 (IC_true 0,040) | ×0,1 | K2 | 0,081 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 267 | 144 | 123 | -47 | 0,24 |
| SYN:IC0.04 (IC_true 0,040) | ×0,1 | K3 | 0,058 | 24 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 182 | 61 | 121 | 5 | 0,11 |
| SYN:IC0.04 (IC_true 0,040) | ×0,1 | K4 | 0,037 | 10 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,000 | 0,000 | 23 | 5 | 19 | 9 | 0,01 |
| SYN:IC0.04 (IC_true 0,040) | ×0,01 | K0 | 0,040 | 11 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 67 | 20 | 48 | -4 | 0,06 |
| SYN:IC0.04 (IC_true 0,040) | ×0,01 | K1 | 0,111 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,996 | 0,001 | 189 | 138 | 49 | -72 | 0,26 |
| SYN:IC0.04 (IC_true 0,040) | ×0,01 | K2 | 0,081 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 247 | 145 | 102 | -61 | 0,26 |
| SYN:IC0.04 (IC_true 0,040) | ×0,01 | K3 | 0,058 | 24 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 238 | 93 | 147 | -34 | 0,19 |
| SYN:IC0.04 (IC_true 0,040) | ×0,01 | K4 | 0,037 | 10 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 51 | 14 | 37 | 1 | 0,05 |
| SYN:IC0.06 (IC_true 0,060) | ×1 | K0 | 0,060 | 26 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,001 | 0,000 | 91 | 22 | 69 | 26 | 0,04 |
| SYN:IC0.06 (IC_true 0,060) | ×1 | K1 | 0,167 | 50 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,820 | 0,003 | 332 | 189 | 145 | -56 | 0,25 |
| SYN:IC0.06 (IC_true 0,060) | ×1 | K2 | 0,121 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,913 | 0,000 | 450 | 215 | 232 | -30 | 0,23 |
| SYN:IC0.06 (IC_true 0,060) | ×1 | K3 | 0,087 | 43 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,998 | 0,000 | 393 | 143 | 247 | 34 | 0,15 |
| SYN:IC0.06 (IC_true 0,060) | ×1 | K4 | 0,056 | 22 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,000 | 0,000 | 65 | 15 | 50 | 16 | 0,03 |
| SYN:IC0.06 (IC_true 0,060) | ×0,1 | K0 | 0,060 | 26 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 245 | 75 | 168 | 28 | 0,12 |
| SYN:IC0.06 (IC_true 0,060) | ×0,1 | K1 | 0,167 | 50 | 0,0040 [0,0016; 0,0102] | NEDECIS | 0,962 | 0,007 | 258 | 170 | 84 | -68 | 0,27 |
| SYN:IC0.06 (IC_true 0,060) | ×0,1 | K2 | 0,121 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,981 | 0,003 | 305 | 183 | 127 | -60 | 0,26 |
| SYN:IC0.06 (IC_true 0,060) | ×0,1 | K3 | 0,087 | 43 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,999 | 0,001 | 389 | 189 | 201 | -38 | 0,24 |
| SYN:IC0.06 (IC_true 0,060) | ×0,1 | K4 | 0,056 | 22 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 198 | 55 | 143 | 33 | 0,09 |
| SYN:IC0.06 (IC_true 0,060) | ×0,01 | K0 | 0,060 | 26 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 342 | 119 | 222 | -8 | 0,20 |
| SYN:IC0.06 (IC_true 0,060) | ×0,01 | K1 | 0,167 | 50 | 0,0010 [0,0002; 0,0056] | CONFORM | 0,996 | 0,001 | 189 | 150 | 47 | -72 | 0,27 |
| SYN:IC0.06 (IC_true 0,060) | ×0,01 | K2 | 0,121 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,995 | 0,001 | 275 | 166 | 101 | -64 | 0,26 |
| SYN:IC0.06 (IC_true 0,060) | ×0,01 | K3 | 0,087 | 43 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 350 | 175 | 181 | -58 | 0,25 |
| SYN:IC0.06 (IC_true 0,060) | ×0,01 | K4 | 0,056 | 22 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 303 | 94 | 207 | 5 | 0,17 |
| SYN:IC0.08 (IC_true 0,080) | ×1 | K0 | 0,080 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,998 | 0,001 | 379 | 115 | 263 | 72 | 0,12 |
| SYN:IC0.08 (IC_true 0,080) | ×1 | K1 | 0,222 | 52 | 0,0110 [0,0062; 0,0196] | NEDECIS | 0,773 | 0,030 | 412 | 214 | 194 | -53 | 0,26 |
| SYN:IC0.08 (IC_true 0,080) | ×1 | K2 | 0,161 | 49 | 0,0030 [0,0010; 0,0088] | CONFORM | 0,879 | 0,004 | 456 | 226 | 224 | -33 | 0,24 |
| SYN:IC0.08 (IC_true 0,080) | ×1 | K3 | 0,116 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,945 | 0,000 | 619 | 260 | 351 | 13 | 0,22 |
| SYN:IC0.08 (IC_true 0,080) | ×1 | K4 | 0,075 | 37 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,997 | 0,000 | 296 | 83 | 212 | 79 | 0,09 |
| SYN:IC0.08 (IC_true 0,080) | ×0,1 | K0 | 0,080 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 552 | 212 | 343 | -8 | 0,22 |
| SYN:IC0.08 (IC_true 0,080) | ×0,1 | K1 | 0,222 | 52 | 0,0140 [0,0084; 0,0234] | NEDECIS | 0,919 | 0,038 | 287 | 182 | 108 | -66 | 0,27 |
| SYN:IC0.08 (IC_true 0,080) | ×0,1 | K2 | 0,161 | 49 | 0,0060 [0,0028; 0,0130] | NEDECIS | 0,976 | 0,008 | 353 | 204 | 151 | -58 | 0,26 |
| SYN:IC0.08 (IC_true 0,080) | ×0,1 | K3 | 0,116 | 49 | 0,0000 [0,0000; 0,0038] | CONFORM | 0,987 | 0,005 | 460 | 222 | 237 | -42 | 0,25 |
| SYN:IC0.08 (IC_true 0,080) | ×0,1 | K4 | 0,075 | 37 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 528 | 198 | 329 | 7 | 0,21 |
| SYN:IC0.08 (IC_true 0,080) | ×0,01 | K0 | 0,080 | 41 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 505 | 208 | 303 | -27 | 0,24 |
| SYN:IC0.08 (IC_true 0,080) | ×0,01 | K1 | 0,222 | 52 | 0,0090 [0,0047; 0,0170] | NEDECIS | 0,954 | 0,040 | 209 | 154 | 54 | -73 | 0,27 |
| SYN:IC0.08 (IC_true 0,080) | ×0,01 | K2 | 0,161 | 49 | 0,0060 [0,0028; 0,0130] | NEDECIS | 0,987 | 0,010 | 281 | 181 | 102 | -65 | 0,26 |
| SYN:IC0.08 (IC_true 0,080) | ×0,01 | K3 | 0,116 | 49 | 0,0030 [0,0010; 0,0088] | CONFORM | 0,993 | 0,006 | 397 | 198 | 198 | -47 | 0,25 |
| SYN:IC0.08 (IC_true 0,080) | ×0,01 | K4 | 0,075 | 37 | 0,0000 [0,0000; 0,0038] | CONFORM | 1,000 | 0,000 | 524 | 199 | 321 | -24 | 0,24 |

**Confirmare pe 4000 de căi** (punctele unde Wilson conținea τ):

| Punct | căi | P(DD≥30%) [Wilson] | τ | P(HARD21) | P(blocaj) | BRUT | costuri | NET med EUR |
|---|---|---|---|---|---|---|---|---|
| REAL:H5.L4.D1|D1|lot0.1|K1 | 4000 | 0,0037 [0,0023; 0,0062] | CONFORM | 0,961 | 0,007 | 257 | 168 | 91 |
| REAL:H5.L4.D1|D1|lot0.01|K1 | 4000 | 0,0035 [0,0021; 0,0059] | CONFORM | 0,991 | 0,007 | 210 | 148 | 59 |

**Lectura (PROXY, fără verdict):**
- **K1 (IC in-sample) e periculos exact cum prevedea analiza τ:** la IC_true 0,08, K1 dă P(DD≥30%) punctual 0,9–1,4%, NEDECIS la toate loturile (punctual peste τ la ×1 și ×0,1), iar K2 e NEDECIS la ×0,1 și ×0,01. Confirmarea pe 4000 de căi lipsește (DEV-11). **K3 și K4 sunt CONFORME în toate punctele.**
- Supraestimarea lui μ **crește** admiterea (mai multe celule), deci HARD21 și uneori NET median. Plătește însă în coadă: NET p05 negativ, DD median 0,23–0,27 și blocaje 3–4% la K1. K4 are cel mai bun p05 și cel mai mic DD median la aproape toate loturile.
- La IC_true 0,04 cu lot ×1, K0 și K4 duc la **blocaj total** (granularitate); doar K1–K3, adică supraestimarea, „deblochează” tranzacționarea. Asta nu e un argument pentru supraestimare.
- **Candidatul de producție K4 rămâne cel preînregistrat.** Concluzia pentru K-uri e condiționată de PROXY, de termenii #1307 și de micro-loturi (PENDING_BROKER_COLLECTION).

## 6. Deviații (numerotate)

- **DEV-1:** cod v2 (`b3528a4b`). Agregarea IC_train și K e NaN-aware (fold fără fit), clasele cu varianță zero sunt omise din calibrare, iar K pe fold se salvează. Semnalele, țintele și testele sunt neschimbate; IC_real e identic cu v1 (`e1_results.v1-2a4d8e42.json`). Înregistrat CODE_FREEZE în log înainte de rerulare.
- **DEV-2:** prospețimea barei = închidere în (t−1h, t], nu exact la t. Ora de închidere Yahoo = open + 1h (ultima bară de 30 de minute a acțiunilor US e etichetată mai târziu, conservator). Fără asta, acțiunile US (bare :30) ar fi fost excluse integral.
- **DEV-3:** prețul de ieșire al țintei = as-of la t+H (bară închisă în (t+H−1h, t+H]), în loc de „prima bară cu close ≥ t+H în H+2h” (altfel D1 pe acțiunile US ar lipsi complet).
- **DEV-4:** regula „≤10% lipsă în fereastra de lookback” nu e implementată. Lookback-urile sunt în bare native (ca în Core) și Yahoo nu marchează barele lipsă.
- **DEV-5:** c_i e constant, din agregatul central2 pe tot Dev-ul PROXY (nu re-estimat pe antrenare), cu mediana clasei pentru SOL, XRP, ADA și DOGE. Costurile nu se pot separa în spread, comision, slippage și swap.
- **DEV-6:** semnul pe clasă în H2 se calculează ca t_NW al seriei Σ s̃·y din clasă (implementarea „IC-ului de antrenare al clasei”). În H5, z-ul USDf = media z-urilor componentelor semnate.
- **DEV-7:** calibrarea β pe clasă se face pe y standardizat pe antrenare (scară de corelație). Fără clasă calibrabilă, K = 0. IC_est scalar pentru simulator = media ponderată pe clase și fold-uri.
- **DEV-8:** simulatorul folosește IC uniform pe toate celulele D1 din central2, nu doar pe simbolurile configurației. Rulările la limita inferioară a IC-ului nu s-au făcut.
- **DEV-9:** maparea K pentru nivelurile SYN vine din E1 (ρ 0,36; rapoarte 0,726/0,522/0,336) și nu e preînregistrată.
- **DEV-10:** Yahoo 1d nu e folosit (E1 = Y1H + BN15 conform preînregistrării). Pentru H5 D1, fold-ul 1 nu e antrenabil (n<30), deci IC_real acoperă 6 fold-uri.
- **DEV-11:** confirmarea pe 4000 de căi s-a făcut doar pentru cele 2 puncte REAL. Punctele SYN NEDECISE nu sunt confirmate.
- **DEV-12:** configurațiile identice prin construcție (H1.L120.U ≡ H3.L120) sunt o redundanță a preînregistrării; m = 54 a fost păstrat.
- **DEV-13:** citirile agregatelor de către simulator (E3) **nu au fost înregistrate în log înainte de calcul**. Sunt agregate de cost și gap, fără serii de ținte, deja expuse în R0. Am adăugat ulterior o intrare `LATE_ENTRY` în log.

## 7. Ce rămâne pentru etapa confirmatorie (date autentice, job protejat)

- Toate cele 54 de configurații, nu doar cele de mai sus (preînregistrarea §2). Agregatele autentice din #1310 înlocuiesc c_i și gap-urile.
- STOP-RECON: IC-urile H1[24/120,U], H3, H4 față de `SpearmanIc` din Core `causalFactorDiscovery` pe aceleași date.
- Simulatorul μ-nepotrivit e reconciliat cu Core și poate fi folosit direct pentru K1–K4 pe IC-urile autentice.

## 8. Artefacte (sha256)

| Fișier | sha256 |
|---|---|
| explore/e1_results.json | 7accc5ad160d887f8ebddacd4a4ebaa31fc7946522e422dfbda556030c8f4bbc |
| explore/e1_results.v1-2a4d8e42.json | c8dcf8f2d2f7e46435c4cfe628a8c7550a2850d96c436da40130d7b213226f08 |
| code/r1_explore.py (v2) | b3528a4b941b80003150ad5d8dfb45dc6e5a1bd3efe37e6ec0686f78e5ccfcde |
| sim/model.py | acb96ffaf0fe00be79577066609cf1749a5b9f9cc6fbeb149cfaa922478975fa |
| sim/recon_run.py | 60568793dc5b79f1b40eff866508e25e10d43f109cac855a02c9e20f0adc35c9 |
| sim/out_simC.json | b8797ea831caf488d4219657bc1e3d885750821bb990d8a8f9938af35b7ae92f |
| sim/out_confirm4000.json | 4a981a08999ced297b2319677135276384af47f186c2d0b57261d4c6080f7c8b |
| sim/regression_I1.json | 1a32089dd46f948aaf4117604c5b6119a6231d2e23455530d33aa66a9c854327 |
| sim/runs/mm1…/recon.json | c55c9e49dcb3f96e1171f13a199ce5029f09707a6671dc0ccdb4ec7ae47c040b |
| sim/runs/mm2…/recon.json | cb41fa5dd18eb7e4f33095ee0f757ab4572f22623294fc5fe8c433b72b1779bc |
| sim/runs/mm3…/recon.json | cdd72f167b00f243f92e66514d8225e4737c5f3d40d9a52f4f21b6174b40d528 |

Toate căile sunt relative la `/workspace/mxm-work/r1-signal/`. Log-ul de expunere se închide după intrarea LATE_ENTRY (sha în mesajul de raportare).
