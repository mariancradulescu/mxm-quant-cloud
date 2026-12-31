# R1 — Amendamentul A1 la preînregistrare: familia H9 (mean-reversion), fereastra disjunctă și Kelly

**Data:** 2026-12-31 22:23 EET (UTC+2) · **Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR (decizia de la 22:20 EET)
**Bază:** `quant-r1-signal-discovery-prereg.md` sha256 `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b`.
**Config:** bază `r1-signal/r1_signal_discovery_config.json` sha256 `21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2`; delta A1 `r1-signal/r1_signal_discovery_config.A1.json` sha256 `9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061`. În repo, ambele merg sub `research/prereg/` (fără commit în această fază).
**Lock OWNER:** ABSENT (verificat la 22:21 EET).
**Declarație de expunere:** A1 e scris **înainte** de orice dispatch al jobului de custodie și înainte de orice dată autentică. Pentru A1 nu s-a deschis nicio dată nouă și nu s-a calculat nimic nou pe ținte. Singurele intrări sunt rezumatele E1 PROXY deja publicate (`quant-r1-explore-proxy.md` a116a68c…, `explore/e1_results.json` 7accc5ad…), folosite pentru direcție și pentru o estimare a priori a erorii standard.

---

## 1. Familia nouă H9 (F6, mean-reversion)

**Semn fixat dinainte:** `s_H9(i,t) = − s_oglindă(i,t)`, unde s_oglindă e calculat **exact cu formula de bază** a configurației oglindite. Semnalul de momentum negat = long. Nu e nicio formulă nouă.

| Id | Oglinda lui | Semnal | Orizont |
|---|---|---|---|
| H9.XS24.H4 / .H8 / .D1 | H1.L24.U.* | −(z24 − MED_U(z24)) | H4 / H8 / D1 |
| H9.TS48.H4 / .H8 / .D1 | H3.L48.* | −ret(48)/max(σ1h(48)·√48, 1e-5) | H4 / H8 / D1 |
| H9.DON24.H4 / .H8 / .D1 | H4.W24.* | −clamp(2·(C−Low24)/(High24−Low24)−1, −1, 1) | H4 / H8 / D1 |

**Număr de configurații H9: 9. Noul m = 54 + 9 = 63**, într-un **singur BH** (q = 0,10), fără corecție separată.

**Ce vine din PROXY și ce nu (declarat):**
- Din PROXY (contaminat): **direcția** (mean-reversion) și **alegerea celor trei familii** de oglindit (pe PROXY, H1, H3, H4 și H7 au avut intervale de 95% integral sub 0). H7 e exclus pentru că e o variantă filtrată a lui H3.
- **Nu** din PROXY: ferestrele (24, 48 și 24 de bare) sunt cele trei factori canonici deja existenți în Core (`xs_rel_strength_24h`, `tsmom_2d`, `donchian_24h` din `CausalFactorDiscoveryEngine.cs`), adică cea mai scurtă fereastră a fiecărei familii din grila de bază. Ele **nu** sunt ferestrele cele mai negative pe PROXY: acolo L72 și W72 la D1 erau la fel de negative sau mai negative. Toate cele trei orizonturi sunt incluse, fără selecție.
- Observație: IC-ul Spearman al H9 este exact −IC al configurației oglindite. Testele unilaterale ale oglinzii și ale H9 sunt complementare, deci cel mult una dintre ele poate fi semnificativă. Păstrarea ambelor în BH cu m = 63 e conservatoare.

## 2. Contaminarea și fereastra disjunctă

- **Sursa ipotezei:** E1 PROXY, 2025-02-03…2025-09-30 (Yahoo 1h/Binance). Pe datele autentice, fereastra 2025-02-01…2025-09-30 e considerată **contaminată** pentru H9.
- **Fereastra DISJUNCTĂ (confirmatorie pentru H9):** [2024-10-01T00:00Z, 2025-02-01T00:00Z). Intră doar momentele de evaluare t pentru care **ținta e integral în fereastră**: t + H ≤ 2025-02-01T00:00Z. Lookback-ul folosește prefixul S5 (2024-08-27→) doar ca warm-up.
- **Fereastra SUPRAPUSĂ (descriptivă):** [2025-02-01, 2025-10-01). Se raportează **separat** și **nu dă verdict** pentru H9.
- **Fold-urile disjuncte:** H9 nu are parametri estimați, deci IC-ul se calculează pe toate cele 4 luni ca test. Raportarea pe fold-uri lunare (2024-10, 2024-11, 2024-12, 2025-01) e doar descriptivă: din 4 fold-uri nu se trage nicio concluzie despre persistență. Pentru calibrarea Kelly (K1–K4) a H9: antrenare 2024-10-01→2024-11-30, test 2024-12-01→2025-01-31, embargo 24 h (48 h la D1).
- Aceeași împărțire disjunct/suprapus se raportează și pentru oglinzile H1.L24.U.*, H3.L48.* și H4.W24.*.
- **p-ul care intră în BH:** pentru H9, din fereastra disjunctă; pentru cele 54 de bază, din walk-forward-ul complet, conform bazei.

### n minim și puterea statistică așteptată

- **n minim în fereastra disjunctă:** H4 ≥ 400, H8 ≥ 190, D1 ≥ 55 de momente de evaluare cu ≥ 8 simboluri valide, și o mediană ≥ 20 de simboluri pe secțiune transversală. Sub aceste valori, H9 e **NECONCLUDENT**. Valorile așteptate sunt ~510 / ~246 / ~70: 17,6 săptămâni față de 30,4 în testul E1, cu sărbătorile de iarnă și vinerea fără țintă D1.
- **Eroarea standard a priori** a IC-ului, scalată din E1 PROXY pentru aceleași trei familii (se_PROXY × √(n_t,PROXY / n_t,disjunct) × √((n_sim,PROXY − 1)/37), 38 de simboluri autentice): **H4 ≈ 0,0136, H8 ≈ 0,0194, D1 ≈ 0,0394**. E o estimare a priori. Puterea finală se recalculează cu se-ul bootstrap realizat.
- **Criteriul de succes H9 (nivel T3):** q_BH(m=63) ≤ 0,10 **și** limita inferioară 95% ≥ 0,03 **și** IC net > 0 **și** C1–C3 trec. Pentru T2 și T1, pragurile sunt 0,05 și 0,08. Bariera BH e aproximată cu pragul unei singure descoperiri (z = 2,95). Prag efectiv pe IC: max(2,95·se; 0,03 + 1,96·se) = **0,057 (H4), 0,068 (H8), 0,116 (D1)**.
- **Puterea așteptată** P(succes T3 | IC adevărat):

| Orizont | IC = 0,03 | IC = 0,05 | IC = 0,08 | IC = 0,10 |
|---|---|---|---|---|
| H4 | 0,02 | 0,31 | 0,96 | 1,00 |
| H8 | 0,02 | 0,18 | 0,73 | 0,95 |
| D1 | 0,01 | 0,05 | 0,18 | 0,34 |

- **Regula de verdict (fixată acum):** puterea de referință = P(succes T3 | IC = 0,05), calculată cu se-ul realizat.
  - **CONFIRMAT** dacă trece criteriul.
  - **NECONFIRMAT** dacă nu trece **și** puterea(0,05) ≥ 0,80.
  - **NECONCLUDENT** dacă nu trece **și** puterea(0,05) < 0,80, sau dacă n-ul minim nu e atins.
  - **Niciodată KILL pentru H9 pe baza acestui test.** Chiar și NECONFIRMAT rămâne provizoriu până la reconcilierea cu Mxm.Core, conform bazei §13.
- **Consecință declarată de acum:** cu se-ul a priori, puterea(0,05) e sub 0,80 la toate orizonturile, deci **rezultatul așteptat pentru un IC adevărat ≤ 0,05 este NECONCLUDENT**. Fereastra disjunctă are putere rezonabilă doar pentru efecte de ~0,08 la H4 (0,96) și H8 (0,73). La D1 nu are putere practică nici la 0,08 (0,18). Asta nu se poate repara fără date în plus: o fereastră disjunctă mai lungă nu există în Dev, iar OOS e interzis.

## 3. Implementarea în job (prin config, nu prin cod ad-hoc)

- Fișierul `research/prereg/r1_signal_discovery_config.A1.json` (local: `r1-signal/r1_signal_discovery_config.A1.json`) conține doar delta: `add_configurations.H9`, `bh.m = 63`, `windows`, `min_n_disjoint`, `power_rule` și `kelly`, plus sha-ul config-ului de bază.
- **Formula nouă în job:** niciuna pentru semnal (negare). Se cer doar două mecanisme generice, pe care COORDINATOR le primește ca delta:

```
for cfg in base.configurations ∪ A1.H9.items:
    s = base_formula(cfg.mirror_of if cfg ∈ H9 else cfg)
    if cfg ∈ H9: s = −s
    windows = [FULL_DEV] if cfg ∈ base else [DISJOINT, OVERLAP]
    for W in windows:
        T = { t ∈ eval_grid(cfg.H) : W.from ≤ t  ∧  t + H ≤ W.to }      # țintă integral în fereastră
        IC_t = spearman_cs(s[:, t], y[:, t])  pentru t ∈ T cu n_valid(t) ≥ 8
        publică doar agregate: IC, ci95, p, se_bootstrap, n_t, median_n_sym, IC_net, P_fav, IC pe lună
    if cfg ∈ H9:
        p_BH[cfg] = p[DISJOINT]
        thr   = max(2.95·se, 0.03 + 1.96·se)
        power = 1 − Φ((thr − 0.05) / se)
BH(q = 0.10, m = 63) pe p_BH al celor 63
```

- Ieșirea rămâne doar agregată (fără serii de timp), cu `oos_rows_seen == 0`.

## 4. Kelly (acceptat de DIRECTOR)

- **K4** (bayes empiric + limită inferioară 80%) e **direcția de design**. Se **confirmă pe date autentice** față de K1, K2 și K3, cu același protocol (simulatorul μ-nepotrivit, reconciliat cu CoreDriver), înainte de orice propunere.
- **Nicio modificare de Core pe baza PROXY.**
- **Pentru ledger (risc CONFIRMAT, PROXY):** μ supraestimat. Pe E1, la configurațiile cu IC de antrenare > 0,01, raportul median IC realizat / IC estimat ≈ **0,08** (medie 0,011 față de 0,095); cel mai mare la H5 (ridge), 0,01–0,36. Pe simulatorul reconciliat, la IC adevărat 0,08, K1 duce P(DD≥30%) la 0,9–1,4%, NEDECIS față de τ = 1%. QUANT nu editează direct ledger-ul: textul de mai sus e intrarea propusă, pentru DIRECTOR.

## 5. Ce nu schimbă A1

Toate celelalte prevederi ale bazei rămân neschimbate: ținte, metrici, walk-forward pentru cele 54, poarta m*, log-ul de expunere, STOP/KILL, deviațiile, rolul auxiliar al Python și zero OOS.
