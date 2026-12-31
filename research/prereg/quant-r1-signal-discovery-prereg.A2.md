# R1 — Amendamentul A2 la preînregistrare: extinderea spațiului de ipoteze (volatilitate/regim, sezonalitate, lead-lag, carry, selecție după cost)

**Data:** 2026-12-31 23:08 EET (UTC+2) · **Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR
**Bază și amendamente anterioare:** preînregistrarea `698d099c…221e2b`; A1 `f97e9f61…29a4`; config de bază `21a34f3f…`; config A1 `9d0434dc…`.
**Config A2 (delta):** `r1-signal/r1_signal_discovery_config.A2.json` sha256 `8b74ee13cac0a2919f68bd00738767cfb689ce5d709d52a19fdd1d43ae71f67d` (repo: `research/prereg/r1_signal_discovery_config.A2.json`, schema `mxm.r1.signal-discovery-config.v1`, id-uri listate explicit).
**Lock OWNER:** ABSENT (verificat 23:05 EET).
**Declarație de expunere:** A2 e scris înainte de dispatch-ul jobului de custodie și fără date autentice. Nu s-a deschis nicio dată nouă și nu s-a calculat nimic pe ținte. Am verificat log-ul de expunere `bd200d6f…`: E1 PROXY a calculat **doar H1–H7**. Volatilitatea ca țintă, sezonalitatea, lead-lag-ul pe perechi, carry-ul și selecția după cost **nu au fost niciodată calculate** pe nicio dată. Puterea a priori e aritmetică pe se-urile E1 deja publicate și pe ipoteze declarate (§4).

---

## 1. Ce adaugă A2 (43 de configurații, noul m = 106)

| Familie | Id-uri | n | Contaminată (PROXY)? | Fereastra verdictului |
|---|---|---|---|---|
| **H10** prognoza σ (EWMA, HAR) | H10.{EWMA,HAR}.{H4,H8,D1} | 6 | nu | walk-forward complet |
| **H11** regim: selecție trade/no-trade | H11.XS24HV.{H4,H8,D1} | 3 | **DA** | **disjunctă** [2024-10-01, 2025-02-01) |
| **H12** regim: direcție condiționată | H12.TS48ER.{H4,H8,D1} | 3 | **DA** | **disjunctă** |
| **H13** sesiune și calendar | H13.RAN.{EU,US,ASIA}.H4, H13.OPEN.{LON,NY,ASIA}.H4, H13.TOM.D1, H13.DOW.FRI.D1, H13.ROLL.H4 | 9 | nu | walk-forward complet |
| **H14** lead-lag pe clustere | H14.C{1..5}.{H4,H8} | 10 | nu (justificat mai jos) | walk-forward complet |
| **H15** carry/swap | H15.CDS.{H8,D1}, H15.CARRYxTS.D1 | 3 | nu | walk-forward complet; **PENDING_BROKER_COLLECTION (D13), p = 1 până la colectare** |
| **H16** selecție conștientă de cost | H16.{XS24,TS48,DON24}.{H4,H8,D1} | 9 | nu | walk-forward complet |

**m = 54 (bază) + 9 (A1) + 43 (A2) = 106**, într-un singur BH cu q = 0,10. Pragul BH pentru o singură descoperire crește de la z = 2,95 (m = 63) la **z = 3,11** (p ≈ 9,4·10⁻⁴). Asta costă putere și pentru configurațiile de bază. De exemplu, la H4 pe walk-forward complet, pragul efectiv pe IC rămâne dominat de condiția LB95 ≥ 0,03, deci efectul e mic acolo, dar e vizibil la D1.

**Contaminare (regula A1 aplicată exact):**
- **H11** (gate de volatilitate pe H9.XS24) și **H12** (tsmom × ±1 după ER) folosesc oglinda H9 (direcție din PROXY) și seamănă cu H6.k-1, care a ieșit pozitiv pe PROXY. Verdictul confirmator se dă **doar pe fereastra disjunctă**; partea suprapusă e descriptivă.
- **H14 e declarat necontaminat**, cu justificare: perechile și semnele vin din priori economici (risk-on, petrol→CAD, aur→AUD, lead global de equity, BTC→alts), iar lag-ul e minimul cauzal (1 bară). Pe PROXY a fost testat doar ridge-ul H5 (cel mai bun la D1), iar **A2 exclude intenționat D1** (difuzia lead-lag e intraday), deci nu urmează rezultatul PROXY. Dacă DIRECTOR consideră totuși H14 inspirat de H5, regula disjunctă se aplică prin config, fără alt amendament: `H14.contaminated = true`.
- **H16** nu are direcție prespecificată: direcția și magnitudinea se învață pe antrenare (K3 cu semn). Necontaminat.

## 2. Definiții exacte (pseudo-cod pentru jobul COORDINATOR)

Notațiile, grila, țintele, purge/embargo, bootstrap-ul și log-ul de expunere sunt cele din bază, dacă nu e specificat altfel. Toate semnalele folosesc doar bare închise ≤ t.

```
# ---- H10 volatilitate (țintă = vol realizată, nu direcție)
r1h(i,k) = Close_k/Close_{k-1} - 1
v_fwd(i,t,H) = log( sqrt( Σ_{k=1..H} r1h(i,t+k)^2 / H ) / σ1h_i(480) )           # σ1h(480) = Core tsmom_20d
EWMA: σ²_k = 0.94·σ²_{k-1} + 0.06·r1h_k²   (init: var primelor 24 de bare din warm-up; RiskMetrics 1996)
HAR : x = [1, log RV24, log RV120, log RV480], RVn = mean(r1h², ultimele n bare)
      b = OLS(log RV_fwd(H) ~ x) pe clasa c, DOAR pe TRAIN-ul fold-ului (Corsi 2009; ferestre Core 24/120/480)
f(i,t)     = log(σ̂_i(t)/σ1h_i(480));   naive(i,t) = log(σ1h_i(24)/σ1h_i(480))
dIC_t      = Spearman_cs(f, v_fwd) − Spearman_cs(naive, v_fwd);   test unilateral: mean(dIC) > 0

# ---- H11 regim, trade/no-trade (CONTAMINAT -> disjunct)
s = −(z24 − MED_U z24) · 1[vreg ≥ 1];  vreg = σ1h(24)/median(σ1h(24) pe ultimele 480 de bare)   # Nagel (2012)

# ---- H12 regim, direcție condiționată (CONTAMINAT -> disjunct)
s = tsmom48 · ( +1 dacă ER72 ≥ q_c(TRAIN) altfel −1 )                                        # ER72, q_c ca H7

# ---- H13 sesiune și calendar (fără parametri estimați; metrica = IC pooled)
d(i,t) conform tabelului din config (Ranaldo 2009; Gao-Han-Li-Zhou 2018; Ariel 1987; Lakonishok-Smidt 1988; rollover 21-22 UTC)
IC_pool = Pearson( d_std(i,t), y(i,t,H) ) pe toate (i,t) din setul configurației; bootstrap pe blocuri de 5 zile
TOM: Δ = mean y(zi ToM) − mean y(non-ToM);  DOW.FRI: Δ = mean y(vineri) − mean y(alte zile), BILATERAL
ROLL: t = 22:00 UTC, s = −z(r 21→22 UTC), Spearman transversal pe FX+metale, H4

# ---- H14 lead-lag (lag strict = 1 bară H1 închisă)
s(j,t) = sign_j · r_leader(t−1h→t) / max(σ1h_leader(24), 1e-5)
clustere: C1 US500→{AUDUSD+,NZDUSD+,USDJPY+,USDCAD−}; C2 SpotCrude→{USDCAD−}; C3 XAUUSD→{AUDUSD+};
          C4 US500→{JPN225-F,HK50,AUS200,GER40,UK100 +}; C5 BTCUSD→{ETH,SOL,XRP,ADA,DOGE +}
metrica: IC pooled pe cluster (ca H13), grila H4/H8 din bază

# ---- H15 carry (PENDING D13; p = 1 până la colectare)
carry_z(i,t) = (SwapLong_i(t) − SwapShort_i(t))[bps/zi]·(H/24) / max(σ1h(24)·√24·1e4, 1), cu swap-urile DATATE la t (D13), triple-swap din TripleSwapWeekday
H15.CDS:        s = sign(SwapLong − SwapShort), doar FX, IC pooled
H15.CARRYxTS:   s = carry_z · 1[sign(carry_z) == sign(tsmom48)], doar FX, D1 (Menkhoff et al. 2012)
interzis: termenii curenți proiectați înapoi (artefact demonstrat)

# ---- H16 selecție conștientă de cost
for base ∈ {XS24 = H1.L24.U, TS48 = H3.L48, DON24 = H4.W24}:
    β_post,c, sd_post,c = K3 pe TRAIN (cu semn);  μ̂(i,t) = β_post,c · s̃(i,t) · σ_H(i,t)
    admit (i,t) ⇔ |μ̂(i,t)| / c_auth(i,H) ≥ 1            # echivalentul Core gmu > c
    trade în direcția sign(μ̂);  NET(i,t) = sign(μ̂)·r_fwd·1e4 − c_auth(i,H)
metrica principală: mean NET (bps) pe tranzacțiile admise, unilateral > 0, bootstrap pe blocuri în timp;
secundar: IC_net între cele admise; publică per instrument × H: p50/p90 ale |μ̂|/c și numărul de admiteri
c_auth = agregatele R0 autentice din #1310; termenii #1307 = deviație declarată până la audit
```

**Criterii de succes:** ca în bază și A1 (q_BH ≤ 0,10 și LB95 ≥ pragul nivelului T1–T3 pe IC realizat după shrinkage), cu excepțiile:
- H10 nu are nivel T: succes = q_BH ≤ 0,10 și LB95(dIC) > 0. Valoarea economică (σ̂ ca input de dimensionare) se evaluează separat în E3, pe simulatorul reconciliat, fără nicio modificare a Core.
- H16: q_BH ≤ 0,10 pe mean NET, LB95(mean NET) > 0 și IC-ul implicit între cele admise peste pragul nivelului.
- H13.DOW: test bilateral.

## 3. Date în plus cerute de job

| Nevoie | Familii | Sursă | Stare |
|---|---|---|---|
| Ora UTC, ziua săptămânii, luna | H13 | timestamp-urile barelor (există) | disponibil |
| Calendar de tranzacționare și sărbători per simbol (ultima/prima zi de tranzacționare) | H13.TOM | D15 (`schedule[]`, `holidays[]`) | capturat curent; sărbătorile nerecurente din 2024–2025 pot lipsi (declarat) |
| Sesiuni | H13 | ore UTC fixe din config; **DST neajustat** (declarat) | — |
| Serii cross-asset sincronizate | H14 | S1–S4 (toți liderii și urmăritorii sunt în cele 38) | disponibil (sigilat) |
| Costuri autentice per instrument × H | H16 (și y_net general) | agregatele #1310 | **nelivrat** |
| Swap-uri istorice datate | H15 (și H8) | D13 | **PENDING_BROKER_COLLECTION** |
| NOK | H14.C2 | nu e în universul de 38 | exclus, declarat |

## 4. Puterea pe familie (metodologia A1)

Prag efectiv = max(z_BH·se; 0,03 + 1,96·se), cu z_BH = 3,107 (unilateral, m = 106) și 3,307 bilateral; putere = 1 − Φ((prag − δ)/se). H10 nu are nivel T (prag = z_BH·se; δ ∈ {0,02; 0,03; 0,05} pe dIC).

Se-urile a priori, toate declarate și nu măsurate:
- **Secțiune transversală pe walk-forward complet** (test dec–sep ≈ 43 de săptămâni): se E1 scalat cu √(n_t) și √(n_sim − 1): H4 0,0087, H8 0,0124, D1 0,0253.
- **Fereastra disjunctă:** se-ul din A1, ×√2 pentru gate-ul H11 (≈ jumătate din observații).
- **IC pooled** (H13, H14, H15): se ≈ 1/√N_eff, N_eff = N/(1 + (k−1)·ρ), cu corelația medie ρ între instrumentele setului presupusă 0,5–0,7.
- **H10:** se(dIC) ≈ 0,01 presupus (comparație pereche).

| Familie | Celulă | se a priori | prag efectiv | putere la 0,03 | 0,05 | 0,08 |
|---|---|---|---|---|---|---|
| H10_vol(dIC vs naive) | all | 0,01 | 0,031 | 0,13 | 0,46 | 0,97 |
| H11_regime_gate_DISJ | H4 | 0,0192 | 0,068 | 0,02 | 0,18 | 0,74 |
| H11_regime_gate_DISJ | H8 | 0,0274 | 0,085 | 0,02 | 0,10 | 0,43 |
| H11_regime_gate_DISJ | D1 | 0,0557 | 0,173 | 0,01 | 0,01 | 0,05 |
| H12_regime_dir_DISJ | H4 | 0,0136 | 0,057 | 0,02 | 0,31 | 0,96 |
| H12_regime_dir_DISJ | H8 | 0,0194 | 0,068 | 0,02 | 0,18 | 0,73 |
| H12_regime_dir_DISJ | D1 | 0,0394 | 0,122 | 0,01 | 0,03 | 0,14 |
| H13_ranaldo | EU | 0,058 | 0,180 | 0,00 | 0,01 | 0,04 |
| H13_ranaldo | US | 0,052 | 0,162 | 0,01 | 0,02 | 0,06 |
| H13_ranaldo | ASIA | 0,054 | 0,168 | 0,01 | 0,01 | 0,05 |
| H13_open_mom | LON | 0,056 | 0,174 | 0,01 | 0,01 | 0,05 |
| H13_open_mom | NY | 0,05 | 0,155 | 0,01 | 0,02 | 0,07 |
| H13_open_mom | ASIA | 0,056 | 0,174 | 0,01 | 0,01 | 0,05 |
| H13_tom | D1 | 0,12 | 0,373 | 0,00 | 0,00 | 0,01 |
| H13_dow_two_sided | D1 | 0,14 | 0,463 | 0,00 | 0,00 | 0,00 |
| H13_rollover | H4 | 0,026 | 0,081 | 0,02 | 0,12 | 0,49 |
| H14_leadlag | C1.H4 | 0,022 | 0,073 | 0,02 | 0,15 | 0,62 |
| H14_leadlag | C1.H8 | 0,031 | 0,096 | 0,02 | 0,07 | 0,30 |
| H14_leadlag | C2.H4 | 0,028 | 0,087 | 0,02 | 0,09 | 0,40 |
| H14_leadlag | C2.H8 | 0,04 | 0,124 | 0,01 | 0,03 | 0,13 |
| H14_leadlag | C3.H4 | 0,028 | 0,087 | 0,02 | 0,09 | 0,40 |
| H14_leadlag | C3.H8 | 0,04 | 0,124 | 0,01 | 0,03 | 0,13 |
| H14_leadlag | C4.H4 | 0,0216 | 0,072 | 0,02 | 0,15 | 0,64 |
| H14_leadlag | C4.H8 | 0,0305 | 0,095 | 0,02 | 0,07 | 0,31 |
| H14_leadlag | C5.H4 | 0,024 | 0,077 | 0,02 | 0,13 | 0,55 |
| H14_leadlag | C5.H8 | 0,034 | 0,106 | 0,01 | 0,05 | 0,23 |
| H15_carry(when D13) | H8 | 0,036 | 0,112 | 0,01 | 0,04 | 0,19 |
| H15_carry(when D13) | D1 | 0,051 | 0,159 | 0,01 | 0,02 | 0,06 |
| H16_cost_aware_FULLWF | H4 | 0,0087 | 0,047 | 0,02 | 0,63 | 1,00 |
| H16_cost_aware_FULLWF | H8 | 0,0124 | 0,054 | 0,02 | 0,36 | 0,98 |
| H16_cost_aware_FULLWF | D1 | 0,0253 | 0,080 | 0,02 | 0,12 | 0,51 |

**Lectura (declarată de acum):**
- **H16 H4/H8** are cea mai bună putere din A2: 0,63 și 0,36 la efect 0,05; ≥ 0,98 la 0,08.
- **H10** e rezonabil doar pentru o îmbunătățire dIC ≥ 0,05 (0,97).
- **H14** are putere moderată doar la 0,08 și H4 (C1 0,62, C4 0,64, C5 0,55).
- **H11/H12** (disjunct) au putere doar la 0,08 și H4/H8.
- **H13** are putere practic nulă (≤ 0,07 la 0,08), din cauza seturilor mici și puternic corelate. **ToM și DOW au putere ~0.** Rezultatul lor așteptat e NECONCLUDENT.
- **Recomandare către DIRECTOR (fără să schimb A2):** H13.TOM și H13.DOW pot fi scoase printr-un amendament A3 *înainte* de dispatch; ar reduce m la 104 fără pierdere practică de putere. Le-am păstrat pentru că au fost cerute explicit.

**Regula de verdict** (neschimbată față de A1): **CONFIRMAT** / **NECONFIRMAT** (doar dacă puterea(0,05) ≥ 0,80) / **NECONCLUDENT**; **niciodată KILL sub puterea 0,80**. Pentru familiile contaminate, verdictul se dă doar pe fereastra disjunctă.

## 5. Efortul în job și valurile

Estimarea pentru jobul COORDINATOR, în ore, include teste, mutanți și publicarea doar a agregatelor:

| Bloc | Ore |
|---|---|
| Metrica IC pooled + bootstrap pe zile (comună H13, H14, H15) | 2–3 |
| H10 (EWMA, HAR cu OLS pe train, țintă RV, dIC) | 5–6 |
| H11 + H12 (refolosesc gate-urile vreg/ER din bază) | 2–3 |
| H13 (ore/sesiuni fixe, ToM pe calendar D15, DOW, rollover la 22 UTC) | 8–10 |
| H14 (aliniere cross-asset pe bare închise, 5 clustere) | 4–6 |
| H15 (stub p = 1 acum; implementare după D13) | 1 acum + 3–4 după |
| H16 (K3 cu semn, filtru pe c_auth, NET per tranzacție) | 5–6 |
| BH m = 106, putere, raport | 1–2 |
| **Total** | **~28–40 h (3,5–5 zile-agent)** |

**A2 întârzie jobul cu mai mult de o zi dacă intră integral. Propun valuri**, cu preînregistrarea completă și înghețată acum:
- **Val 0 (fără întârziere):** baza 54 + A1 (H9) rulează cum era planificat.
- **Val A2-1 (~1 zi, 8–12 h):** H11, H12, H14 + metrica pooled. Refolosește primitivele existente și nu are dependențe noi de date.
- **Val A2-2 (~2 zile, 14–18 h):** H10, H13, H16. H16 depinde de agregatele autentice #1310, iar H13.TOM de calendarul D15.
- **Val A2-3:** H15 (și H8 din bază), după D13.
- **BH-ul final** pe toate cele 106 se calculează o singură dată, când toate p-urile sunt disponibile. Rapoartele intermediare folosesc p = 1 pentru configurațiile neevaluate (conservator) și sunt etichetate INTERIM, fără verdict confirmator. Între valuri nu se adaugă și nu se modifică nicio configurație fără un amendament nou.

## 6. Ce nu schimbă A2

Baza și A1 rămân valabile integral: ținte, walk-forward, Kelly K1–K4 (K4 direcție de design, confirmare pe date autentice), poarta m*, log-ul de expunere, STOP/KILL, zero OOS, Python auxiliar și reconcilierea cu Mxm.Core. Nicio modificare de Core.
