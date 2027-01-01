# R1 — Amendamentul A4 (FINAL): catalog de familii, inclusiv H17 (payoff asimetric contextual)

**Data:** 2027-01-01, înghețat înainte de commit (EET, UTC+2) · **Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR
**Cerere:** OWNER prin DIRECTOR, 2027-01-01 02:45 EET (H17), extinsă la 02:48 EET: A4 devine **un singur amendament-catalog final**, scris înaintea W0; completată la 03:02 EET cu familia (11), indicatori clasici, extinsă la 03:04 EET la „analiză tehnică folosită în practică”. **După A4 nu mai există amendamente R1.**
**Lanț:** bază `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b` → A1 `f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4` → A2 `66d9fcc87e1b8a4aebc78674149b521a0ae7101d8ea6da6875517ac3496da055` → A3 `0f0c3496ac691b54203dd4236abf4647f76e4c268d4da0fefbc8f0b5799f0f1f` → **A4**.
**Config A4 (delta):** `research/prereg/r1_signal_discovery_config.A4.json` sha256 `7fc8f2ae5754df0049e551d424276abe005c8b57e17e1c98d30881074ee26543` (schema `mxm.r1.signal-discovery-config.v1`, extensie declarată în SCHEMA.md §8).
**Bază git:** main `ffe490d7`.
**Lock OWNER:** `OWNER_SUSPEND.lock` ABSENT (verificat 02:46 și 02:49 EET).

**Declarație de expunere:** A4 e scris înainte de orice dispatch W0. PR #1316 (jobul R1) e încă DRAFT la head `5125f673`; nu există nicio rulare de custodie R1. Log-ul de expunere R1 (`r1-signal/exposure_log.jsonl`, ultima intrare 2026-12-31 22:18 EET) conține doar E1 PROXY (H1–H7) și o intrare E3 pe agregate PROXY. **Nu am citit nicio țintă autentică R1 și nimic ≥ 2025-10-01.** Pentru contaminare am citit doar rapoarte deja publicate (rezumate), enumerate în §6. Nu am calculat nimic pe ținte; puterea e aritmetică a priori pe se-urile deja publicate în A1–A3.

---

## 1. Principiu: două straturi, fără amestec

- **Stratul R1-104 (neschimbat):** cele 104 id-uri din bază + A1 + A2 − A3 își păstrează exact designul: **un singur BH final, m = 104, q = 0,10**, valurile W0 60 / A2-1 16 / A2-2 22 / A2-3 6, regula de verdict A1. Condiția de audit #1315 rămâne satisfăcută literal pentru afirmațiile confirmatorii ale celor 104.
- **Stratul A4-catalog (nou):** 25 id-uri noi, cu **procedură ierarhică proprie** (§4), raportate **separat**. Niciun id A4 nu intră în BH-ul celor 104 și niciun id din cele 104 nu intră în procedura A4.

**De ce nu un singur BH pe m = 129.** Ar fi valid, dar ar schimba designul celor 104 după înghețare (pragul z ar crește de la 3,102 la 3,165) și ar încălca „între valuri nu se modifică niciun id fără amendament” într-un mod care atinge verdictele deja preînregistrate. Separarea e validă pentru că **fiecare afirmație confirmatorie aparține unui singur strat**, iar FDR-ul e controlat în interiorul stratului. Costul declarat: FDR-ul pe reuniunea celor două straturi nu e controlat la 0,10; sub independență, limita e 1 − 0,9² ≈ 0,19. De aceea **nicio afirmație comună** („R1 a găsit k semnale”) nu se face pe reuniune; fiecare strat raportează separat. Varianta cu BH comun ar fi preferabilă doar dacă DIRECTOR ar accepta modificarea pragului celor 104; nu o propun.

**Impactul A4 asupra puterii celor 104: zero.** m rămâne 104, z = 3,102, ferestrele și p-urile nu se schimbă. (Pentru comparație, la m = 129 puterea la 0,05 ar rămâne tot 0,633 la H4 full-WF, pentru că pragul efectiv e dominat de LB95 ≥ 0,03; dar nu aplicăm această variantă.)

## 2. Catalogul: ce există deja și ce se adaugă

| # | Familie cerută | Ce acoperă deja R1 | Ce adaugă A4 | n |
|---|---|---|---|---|
| 1 | H17 payoff asimetric contextual | nimic: toate cele 104 au țintă de direcție (sau σ la H10) la orizont fix | H17, 4 contexte | 4 |
| 2 | Breakout și expansiune de volatilitate | H4 (poziția Donchian W24/W72, continuă), H6 (xs condiționat de vreg), H9.DON24 (oglinda), H10 (σ ca țintă) | factorul Core `vol_comp_breakout` (compresie σ12/σ120 < 0,70 × mișcarea pe 4 bare), netestat în R1 | 2 |
| 3 | Revenire la medie pe orizonturi multiple | H9: XS24, TS48, DON24 (orizonturi 24–48 bare) | factorii Core `mr_4h`, `mr_12h` (orizonturi scurte 4 și 12 bare) | 2 |
| 4 | Tipare de preț cauzale | nimic | inside bar (continuare în direcția spargerii), compresie de range NR4 urmată de spargere, gap de redeschidere (umplere) | 3 |
| 5 | Structura spread-ului și a costului | H16 (filtru de admitere după cost), y_net | spread-ul relativ ca **semnal**: lărgirea spread-ului față de mediana lui cauzală, interacționată cu mișcarea pe 4 bare (inversare când lichiditatea e retrasă) | 2 |
| 6 | Cross-sectional pe clase | H1 cu MED_c (9 id-uri), H2 (semn pe clasă) | nimic: dublură | 0 |
| 7 | Intermarket | H5 (ridge pe lideri L4/L24), H14 (5 clustere, lag 1 bară, contaminat) | nimic: dublură | 0 |
| 8 | Sezonalitate | H13.RAN.*, H13.OPEN.*, H13.ROLL.H4 | nimic. TOM și DOW au fost scoase în A3 pentru putere ~0; **nu există un argument nou de putere**, deci nu revin | 0 |
| 9 | Carry | H8 (3), H15 (3), toate PENDING_BROKER_COLLECTION (D13) | nimic: dublură; rămân p = 1 până la D13 | 0 |
| 10 | Combinații multivariate (R3) | H5 e ridge, dar numai pe 4 lideri intermarket | ridge pe cei 18 factori Core fără carry, cu nested walk-forward strict | 2 |
| 11 | Analiză tehnică folosită în practică | H3 (tsmom), H4 (Donchian), H9 (revenire), H18 (breakout), `ema_dev_24h` | H23 oscilatori (2), H24 trend (4), H25 niveluri (3), H26 Ichimoku (1); benzi, Stochastic, Williams %R, SAR, VWAP/volum excluse (§3.7) | 10 |
| | **Total A4** | | | **25** |

**n_A4 = 25** după extinderea familiei (11). Dacă s-ar pune în același BH, m ar fi 129; nu se face (§1).

## 3. Definiții exacte

Notațiile, barele H1 mid, cauzalitatea (doar bare închise ≤ t), grila H4/H8/D1, normalizarea și filtrele de date sunt cele din bază §3. Toate ferestrele de lookback sunt în bare ale simbolului.

### 3.1 H17 — payoff asimetric contextual (ținta NU e direcția)

**Context la t** (numai bare ≤ t), cu direcția contextuală d ∈ {−1, +1}:

| Id | Context (factor Core) | Definiție | d |
|---|---|---|---|
| H17.VCOMP.DX | `vol_comp_breakout` (BreakoutVol) | σ1h(12)/σ1h(120) < 0,70 și r4 ≠ 0 | sign(r4), ca în factorul Core |
| H17.VEXP.DX | regim `CausalVolatilityRegime` (calibrator) / Pista B B2 | σ1h(24)/σ1h(240) > 1,25 (High) și \|donchian_24h\| ≥ 0,8 | sign(donchian_24h) |
| H17.DON.DX | `donchian_24h` (BreakoutVol) | \|donchian_24h\| = 1 (închidere la extremul canalului de 24 bare), fără condiție de volatilitate | sign(donchian_24h) |
| H17.SES.DX | `overlap_momentum` (SessionUtc) | ora UTC ∈ [12, 16] și r4 ≠ 0 | sign(r4), ca în factorul Core |

`donchian_24h` = `ComputeDonchianPosition` din Core. Evenimentele se iau pe grila H4. Un eveniment nou pe același simbol se acceptă doar după închiderea evenimentului anterior pe acel simbol (fără suprapunere).

**Intrare:** la închiderea barei t, în direcția d, la prețul executabil (ASK pentru long, BID pentru short).

**Ieșire dinamică, fixată ex ante:** regulile 1, 2, 3 și 5 din `src/Mxm.Core/CleanSlate/CausalAsymmetricExitPolicy.cs`, cu parametrii `Preregistered`, în modul **`CausalAsymmetricTimeStopMode.Disabled`** (regula 4, time-stop-ul de lipsă de progres, e dezactivată):
1. break-even + costuri: când cel mai bun close executabil ≥ intrare + 1,0·D0, stopul trece la intrare + C (C = distanța de acoperire a costului);
2. chandelier pe close: după (1), stop = max(stop, bestClose − 1,0·D0);
3. stopul nu se relaxează niciodată;
5. reducere parțială de 50% la armarea (1), doar dacă volumul ≥ 2 × lot minim.
D0 = distanța inițială de stop a candidatului Core pentru simbol și orizont, neschimbată. Stopul inițial, FloorGuard, WCL și DD < 30% rămân neatinse.
**Fără R:R fix** (niciun take-profit la multiplu fix; mandatul VII) și **fără time-exit universal**. Singura închidere administrativă e **cenzura de margine**: o poziție încă deschisă la 2025-10-01T00:00Z (sau la marginea ferestrei de verdict) se marchează la ultimul preț executabil dinaintea marginii și se numără ca `CENSORED`. Nu e o regulă de ieșire; proporția de cenzurate se raportează. Stopul inițial rămâne activ pe toată durata.

**Metrici (raportate separat, pe context):**
- MFE și MAE în bps, pe partea executabilă, de la intrare până la ieșire (convenția EXP-S1: pe bara de stop, extremul favorabil e exclus din MFE, cel advers e inclus în MAE);
- **raportul R = E[MFE]/E[MAE]**;
- BRUT (mid-to-mid), spread, comision, slippage, **swap semnat**, **NET** = BRUT − spread − comision − slippage + swap, în bps și EUR la lot minim;
- durata mediană de deținere, proporția `CENSORED`, **cicluri/săptămână**.

**Testul statistic (principal):** statistica θ = media NET pe eveniment (bps), ponderi egale pe evenimente.
- H0: θ ≤ 0, unilateral.
- Bootstrap pe blocuri mobile **de săptămâni calendaristice** (evenimentele din aceeași săptămână, pe toate simbolurile, rămân împreună), bloc = 2 săptămâni, B = 5000, seed 20261231.
- p = proporția mediilor bootstrap centrate (θ* − θ) ≥ θ.
- Raportul R și LB95(θ) se raportează; succesul cere și LB95(θ) > 0.
- R > 1 singur **nu** e succes: un raport mare poate veni din volatilitate, nu din payoff capturabil (constatarea EXP-S1 §1.7).

### 3.2 H18 — breakout din compresie (țintă de direcție, IC ca în bază)

- H18.VCB.H4, H18.VCB.H8: `s = compressed · tanh(r4 / max(2·σ1h(12), 1e-5))`, `compressed = 1[σ1h(12)/σ1h(120) < 0,70]`, exact `raw[12]` din `CausalFactorDiscoveryEngine.cs`.
- Metrică: IC Spearman transversal, ca în baza §6.1.

### 3.3 H19 — revenire la medie pe orizonturi scurte

- H19.MR4.H4: `s = −ret(4)/max(2·σ1h(24), 1e-5)` (`mr_4h`).
- H19.MR12.H8: `s = −ret(12)/max(σ1h(24)·√12, 1e-5)` (`mr_12h`).
- Orizontul de evaluare e potrivit ferestrei semnalului. IC ca în bază.

### 3.4 H20 — tipare de preț cauzale

- **H20.INSIDE.H4:** bara t−1 e inside bar (High_{t−1} < High_{t−2} și Low_{t−1} > Low_{t−2}). s = +1 dacă Close_t > High_{t−1}, −1 dacă Close_t < Low_{t−1}, altfel 0 (continuare în direcția spargerii).
- **H20.NR4.H4:** bara t−1 are cel mai mic range High−Low dintre ultimele 4 bare. s = sign(Close_t − Close_{t−1}) dacă Close_t iese din [Low_{t−1}, High_{t−1}], altfel 0.
- **H20.GAPFILL.D1:** la prima bară după o întrerupere de tranzacționare ≥ 24 h (weekend sau sărbătoare), gap = Open_t − Close_ultim; s = −sign(gap) dacă \|gap\| ≥ 0,25·σ1h(24)·Close (umplere), altfel 0. Doar simboluri cu întreruperi (FX, metale, indici, energie, acțiuni); crypto 24/7 nu are evenimente și se raportează.
- Metrica pentru semnale rare: **IC pooled** (Pearson între s standardizat și y, pe (i,t) cu s ≠ 0 și pe restul secțiunii), ca H13/H14; bootstrap pe blocuri de 5 zile.

### 3.5 H21 — structura spread-ului

- spread_bps(i,t) = 10⁴·(ASK−BID)/mid la închiderea barei t (există pe AUTENTIC; PROXY Yahoo nu are BID/ASK, deci H21 se evaluează doar pe AUTENTIC).
- sr(i,t) = spread_bps(i,t) / mediana spread_bps pe ultimele 120 de bare ale simbolului, mediană calculată **fără** bara t.
- **H21.SPR.H4:** s = −sign(r4) · max(sr − 1, 0) (inversare proporțională cu lărgirea spread-ului).
- **H21.SPR.H8:** aceeași formulă, H8.
- IC Spearman transversal ca în bază. Costul de tranzacționare rămâne cel real: un semnal care apare doar când spread-ul e larg plătește acel spread în NET.

### 3.6 H22 — combinație multivariată (R3), nested walk-forward strict

- Predictori: cei 18 factori Core fără carry (`tsmom_2d/5d/10d/20d`, `mr_4h/12h/24h`, `ema_dev_24h`, `donchian_24h/72h`, `vol_comp_breakout`, `clv_bar_pressure`, `utc_session_sin/cos`, `overlap_momentum`, `xs_rel_strength_24h/120h`, `micro_efficiency_dir`; lista exactă = FactorSpecs fără `carry_net_bps` și `carry_dir_sign`). Carry e exclus pentru că termenii istorici sunt PENDING_BROKER_COLLECTION și proiecția statică e un artefact demonstrat.
- Ținta: y(i,t,H) din bază. H22.RIDGE.H4, H22.RIDGE.H8.
- **Exterior:** descoperire [2024-10-01, 2025-04-01), confirmare [2025-04-01, 2025-10-01) (§4). În fiecare fereastră, walk-forward lunar cu purge și embargo din bază (24 h).
- **Interior (doar în antrenarea exterioară):** λ ∈ {0,01; 0,1; 1; 10}·n_inner. Se alege λ cu cel mai mare IC out-of-fold interior, pe 3 blocuri interioare cronologice, cu același purge/embargo. Standardizarea predictorilor se face pe blocul de antrenare interior respectiv.
- λ ales se refixează pe toată antrenarea exterioară; predicția pe testul exterior folosește doar acest model. **Nicio informație din testul exterior nu intră în alegerea λ.**
- s = predicția ridge. IC ca în bază. Se raportează λ ales pe fiecare fold, IC_train vs IC_real și ρ_obs (OVERFIT_RISK ca în bază §8).

### 3.7 Familia (11) — analiză tehnică folosită în practică, exhaustiv pe spațiul rezonabil

Cerere OWNER prin DIRECTOR, 03:02 și 03:04 EET. Înlocuiește varianta „indicatori clasici” din commit-ul `93e1147c` (3 id-uri), înainte de orice evaluare. Parametrii sunt cei standard, citați, nealeși pe date. Toate semnalele folosesc doar bare H1 închise ≤ t, pe mid. **Cap declarat: cel mult 10 id-uri pentru toată familia (11).** Rezultă 10.

Familia (11) e împărțită în **4 sub-familii**, fiecare tratată ca familie în ierarhia de control (§4): H23 oscilatori, H24 trend, H25 niveluri, H26 Ichimoku. Benzile și volumul nu primesc id-uri (vezi cartografierea).

**Cartografierea suprapunerilor (ce nu se adaugă):**

| Instrument | Decizie | Motiv |
|---|---|---|
| Stochastic(14,3,3) (Lane 1984) | nu se adaugă | %K e transformarea monotonă a poziției în canal; dublura `donchian_24h` (H4) |
| Williams %R(14) (Williams 1973) | nu se adaugă | %R = −100·(1 − %K brut); aceeași mărime ca Stochastic/Donchian |
| Bollinger(20,2) (Bollinger 2001) | nu se adaugă | %B = abatere standardizată față de media 20; revenire de tip `ema_dev_24h`/H9/H19; spargerea benzii = breakout H18 |
| Keltner(20, 2×ATR10) (Keltner 1960; varianta Chester Keltner / Linda Raschke) | nu se adaugă | aceeași construcție ca Bollinger, cu ATR în loc de σ; dublură |
| Donchian | nu se adaugă | deja H4 (W24/W72), H9.DON24, H18 |
| SMA 20/50 | nu se adaugă | dublura tsmom 48/120 (H3) |
| Parabolic SAR(0,02/0,2) (Wilder 1978) | nu se adaugă | trend-following cu stop trailing; direcția e acoperită de Supertrend și MACD; trailing-ul e deja în ieșirea H17 |
| VWAP, ancore de sesiune, OBV, volum | nu se adaugă | **nu există volum real de la broker**: barele H1 (`CausalFactorDiscoveryBar`, `NativeTickBar`) conțin doar OHLC BID/ASK și spread; VWAP/OBV ar cere volum tranzacționat. Numărul de tick-uri ar fi doar un proxy de activitate, nedeclarat ca volum. Stare: nu e PENDING_BROKER_COLLECTION, pentru că brokerul nu furnizează volum real pe CFD-uri; declarat indisponibil |
| Camarilla, Woodie | nu se adaugă | variante ale pivoților; fără argument distinct față de pivotul clasic |
| Fibonacci extensii 127,2 / 161,8 | nu ca semnal de intrare | sunt niveluri-țintă; folosirea lor ca ieșire ar fi un take-profit fix, interzis (fără R:R fix). Raportate doar descriptiv |

**Ce se adaugă (10 id-uri):**

| Sub-familie | Id | Definiție | Sursă standard |
|---|---|---|---|
| H23 oscilatori | H23.RSI14ADX.H4 | s = (50 − RSI14)/50 · 1[ADX14 < 20] | Wilder (1978), *New Concepts in Technical Trading Systems* |
| H23 oscilatori | H23.CCI20.H4 | s = −CCI20/100, CCI = (TP − SMA20(TP))/(0,015·abaterea medie), TP = (H+L+C)/3; revenire | Lambert (1980), *Commodities* |
| H24 trend | H23→H24.MACD.H8 | s = hist/(σ1h(24)·Close), hist = (EMA12 − EMA26) − EMA9(MACD) | Appel (2005), *Technical Analysis: Power Tools for Active Investors* |
| H24 trend | H24.MA50200ATR.D1 | s = sign(SMA50 − SMA200) · 1[ATR14(t) > mediana ATR14 pe 120 bare, fără t] | convenția golden/death cross, Murphy (1999); ATR Wilder (1978) |
| H24 trend | H24.SUPER10x3.H8 | direcția Supertrend: benzi (H+L)/2 ± 3·ATR10, cu regula standard de continuare a benzii; s = +1 trend ascendent, −1 descendent | Supertrend, Olivier Seban; parametri uzuali 10/3 |
| H24 trend | H24.HATREND.H4 | filtru Heikin-Ashi: s = sign(HA_Close − HA_Open), HA_Close = (O+H+L+C)/4, HA_Open = (HA_Open_prev + HA_Close_prev)/2 | Heikin-Ashi, tehnica japoneză standard (Nison, *Beyond Candlesticks*, 1994) |
| H25 niveluri | H25.FIB.H4 | swing-uri cauzale: un swing high e confirmat doar după 3 bare H1 la dreapta cu high mai mic (simetric pentru low); ultimul swing confirmat dă intervalul. s = direcția swing-ului dacă prețul e într-o zonă de retracement 38,2/50/61,8% (±0,25·ATR14), altfel 0 (continuare după retracement) | Fibonacci, niveluri standard 38,2/50/61,8 (și 127,2/161,8 descriptiv); Murphy (1999) |
| H25 niveluri | H25.PIVD.H4 | pivot zilnic clasic din ziua UTC anterioară: P = (H+L+C)/3, R1 = 2P − L, S1 = 2P − H. s = +1 dacă Close > P, −1 dacă Close < P (bias clasic) | pivot clasic, floor trader pivots (Person, *Candlestick and Pivot Point Trading Triggers*, 2007) |
| H25 niveluri | H25.PIVW.D1 | același calcul pe săptămâna anterioară (luni 00:00 – duminică 24:00 UTC) | idem |
| H26 Ichimoku | H26.ICHI.H8 | Tenkan 9, Kijun 26, Senkou B 52; norul de la t e cel calculat cu 26 de bare în urmă (deplasarea standard, cauzală). s = +1 dacă Close > max(SpanA, SpanB), −1 dacă Close < min(SpanA, SpanB), 0 în nor | Hosoda (1969), *Ichimoku Kinko Hyo* |

Notă de numerotare: MACD și MA50200ATR își păstrează definiția, dar trec din H23 în H24 (sub-familia trend). Id-urile devin `H24.MACD.H8` și `H24.MA50200ATR.D1`.

**Metrică:** IC Spearman transversal (baza §6.1); pentru semnalele rare (FIB) IC pooled ca H13/H14.

**Contaminare:** ca la varianta anterioară: nicio analiză a acestor instrumente pe Dev sau PROXY în `r1-signal/` ori `team/`; studiile istorice RSI/Bollinger din `docs/` sunt pe perioade OOS și nu au fost folosite. Aceeași clasă cu trendul și revenirea, iar direcția revenirii vine din PROXY (A1). **Toate cele 4 sub-familii: contaminate, conservator**; descoperire pe DISJ, fără confirmare în Dev.

**Putere a priori (DISJ):** H4 se ≈ 0,0137, H8 ≈ 0,0195, D1 ≈ 0,0394; FIB, semnal rar, se ×1,3 ≈ 0,0178. Puterea la 0,05 / 0,08: H4 0,31 / 0,96; H8 0,18 / 0,73; D1 0,07 / 0,25; FIB 0,17 / 0,80. La efect 0,05 rezultatul așteptat e NECONCLUDENT pentru toate.

**HARD21:** oscilatorii (H4) și HA (H4) au tensiunea orizontului. Supertrend, MACD (H8) și Ichimoku schimbă direcția mai rar, deci deținere mai lungă. MA 50/200 și pivotul săptămânal (D1) au cea mai lungă deținere și cele mai puține cicluri/săptămână. FIB e rar, deci puține cicluri. Se raportează ciclurile/săptămână per id.

## 4. Controlul erorilor pentru catalog (preînregistrat)

**Ferestre în Dev (nimic ≥ 2025-10-01):**
- **DISC** = [2024-10-01, 2025-04-01): descoperire.
- **CONF** = [2025-04-01, 2025-10-01): confirmare.
- Intră doar t cu ținta (sau, la H17, ieșirea sau cenzura) integral în fereastră; embargo 48 h la granița dintre DISC și CONF.
- Pentru familiile contaminate de PROXY (§6), verdictul folosește regula A1: **DISJ** = [2024-10-01, 2025-02-01) în loc de DISC, iar confirmarea nu e posibilă în Dev (vezi mai jos).

**Etapa 1 — descoperire ierarhică pe DISC (sau DISJ):**
- (a) **p pe familie = Simes**: p_F = min_i (n_F · p_(i) / i). **BH între cele 10 familii/sub-familii cu id-uri**, q_F = 0,10.
- (b) În fiecare familie admisă, **BH între id-urile familiei**, q_w = 0,10. Supraviețuitorii trec în etapa 2.
- Pragul cel mai permisiv pentru o singură descoperire: z = 2,326 (poarta de familie 0,10/10), mai mic decât 3,102 al BH-ului plat. Ierarhia câștigă putere doar dacă semnalul se grupează pe familii; dacă nu, BH-ul pe familii nu admite nimic.

**Etapa 2 — confirmare temporală pe CONF, doar pentru supraviețuitori:**
- m_c = numărul de supraviețuitori (mic); BH cu q = 0,10 pe p-urile din CONF.
- **CONFIRMAT (catalog)** dacă trece BH-ul de confirmare, are același semn ca în DISC și LB95 > 0 pe CONF (pentru θ la H17, pentru IC la restul), iar NET monetizabil pe CONF are LB95 > 0.
- Confirmarea e pe date ulterioare și disjuncte, deci selecția din etapa 1 nu umflă eroarea de confirmare.

**Familii contaminate:** dacă familia e contaminată, etapa 1 se face pe DISJ, iar **etapa 2 nu se poate face în Dev**, pentru că orice fereastră ulterioară se suprapune cu PROXY (2025-02-03…2025-09-30). Un supraviețuitor contaminat rămâne **DESCOPERIT_NECONFIRMAT**; confirmarea cere o fereastră viitoare, în afara acestei preînregistrări și cu regula OOS separată. Nu se folosește CONF pentru familii contaminate.

**Regula de verdict** (ca A1): CONFIRMAT / NECONFIRMAT (doar dacă puterea la efectul de referință ≥ 0,80) / NECONCLUDENT. **Niciodată KILL** din evaluatorul Python; KILL doar după reconcilierea cu Mxm.Core (baza §13).

**Rapoarte intermediare:** etichetate INTERIM; fără verdict de catalog înainte de etapa 2.

## 5. Puterea a priori (declarată, nu măsurată)

Metodologia A1/A2. Se-urile de referință full-WF: H4 0,0087, H8 0,0124, D1 0,0253 (test 43,4 săptămâni). Scalare cu √(43,4/săptămâni). DISJ: se-ul A1 (H4 0,0136, H8 0,0194). Prag descoperire = max(z·se; 0,03 + 1,96·se), z = 2,326 (cu 10 familii/sub-familii; pragul efectiv nu se schimbă, pentru că e dominat de LB95 ≥ 0,03).

| Familie | Celulă | Fereastră | se | prag | 0,03 | 0,05 | 0,08 | 0,10 |
|---|---|---|---|---|---|---|---|---|
| H18 | H4 | DISC | 0,0112 | 0,052 | 0,025 | 0,43 | 0,99 | 1,00 |
| H18 | H8 | DISC | 0,0160 | 0,061 | 0,025 | 0,24 | 0,88 | 0,99 |
| H19 | H4 | DISJ | 0,0137 | 0,057 | 0,025 | 0,31 | 0,96 | 1,00 |
| H19 | H8 | DISJ | 0,0195 | 0,068 | 0,025 | 0,18 | 0,73 | 0,95 |
| H20 | H4 (IC pooled, rar; se ×1,3 presupus) | DISC | 0,0146 | 0,059 | 0,025 | 0,28 | 0,93 | 1,00 |
| H21 | H4 | DISC | 0,0112 | 0,052 | 0,025 | 0,43 | 0,99 | 1,00 |
| H21 | H8 | DISC | 0,0160 | 0,061 | 0,025 | 0,24 | 0,88 | 0,99 |
| H22 | H4 | DISC | 0,0112 | 0,052 | 0,025 | 0,43 | 0,99 | 1,00 |
| H22 | H8 | DISC | 0,0160 | 0,061 | 0,025 | 0,24 | 0,88 | 0,99 |

**Confirmarea pe CONF** (putere condiționată de supraviețuire, criteriu p ≤ prag BH cu m_c):

| m_c | H4: 0,03 / 0,05 / 0,08 | H8: 0,03 / 0,05 / 0,08 |
|---|---|---|
| 1 | 0,92 / 1,00 / 1,00 | 0,72 / 0,97 / 1,00 |
| 4 | 0,76 / 0,99 / 1,00 | 0,47 / 0,88 / 1,00 |
| 15 | 0,57 / 0,97 / 0,99 | 0,27 / 0,73 / 0,99 |

**H17:** evenimentele sunt rare și corelate între simboluri. Ipoteză a priori: ~1 eveniment/simbol/săptămână, 38 simboluri, 26 săptămâni, corelație medie 0,3 ⇒ n_eff ≈ 82, se(θ) ≈ 0,111·sd(NET pe eveniment). Puterea la un efect de 0,05·sd e ≈ 0,04, la 0,10·sd ≈ 0,09, la 0,20·sd ≈ 0,34. **H17 are putere mică; rezultatul așteptat e NECONCLUDENT**, iar contaminarea (§6) oricum limitează verdictul la descriptiv.

**Lectură declarată de acum:** la efect 0,05, nicio celulă de catalog nu atinge putere 0,80 în descoperire (maxim 0,43). La 0,08, H4 are ≥ 0,93, H8 între 0,73 și 0,88. Confirmarea e puternică la 0,05 dacă m_c ≤ 4. Un rezultat negativ la efect 0,05 va fi **NECONCLUDENT**, nu NECONFIRMAT.

## 6. Contaminarea (regula A1 pe fiecare familie)

| Familie | Verificare | Verdict contaminare | Fereastra verdictului |
|---|---|---|---|
| H17 | R1 PROXY E1 a calculat doar IC de direcție pentru H1–H7 (cheile `e1_results.json` 7accc5ad…: IC, IC_net, P_fav; niciun MFE/MAE). **Dar** EXP-S1, rulare autentică Dev `51683340035`, a publicat MFE/MAE/giveback pe **toate lunile Dev, inclusiv 2024-10…2025-01** (`quant-51683340035-exp-s1-postmortem-and-next-arch.md` 31fd41b6…, §1.3), pe motiv final (§1.4) și raportul MFE/MAE pe cohortă (§1.7). EXP-AB `51770335371` a publicat MFE și giveback pe luna intrării, inclusiv 2024-10…2025-01 (`quant-51770335371-exp-ab-postmortem.md` 9877c853…). | **CONTAMINAT pe tot Dev-ul autentic**, nu doar pe suprapunerea PROXY. Fereastra disjunctă A1 a fost deja văzută pentru MFE/MAE. | **doar descriptiv**; niciun verdict confirmator pe Dev |
| H18 | H4 (Donchian) și H6 (regim vol) au fost calculate pe PROXY; `vol_comp_breakout` nu apare ca id R1, dar familia breakout/regim a fost explorată | contaminat (conservator) | DISJ, fără confirmare în Dev |
| H19 | H9 (revenire la medie) vine din PROXY (A1) | contaminat | DISJ, fără confirmare în Dev |
| H20 | nicio analiză de inside bar / NR4 / gap fill găsită în `r1-signal/` sau în rapoartele `team/` | necontaminat | DISC → CONF |
| H21 | spread-ul a fost folosit doar ca și cost (R0, y_net, H16), nu ca semnal | necontaminat | DISC → CONF |
| H22 | H5 (ridge pe lideri) a fost calculat pe PROXY; H22 folosește alți predictori, dar e aceeași clasă de model | contaminat (conservator) | DISJ, fără confirmare în Dev |
| H23–H26 | nicio analiză a instrumentelor de analiză tehnică pe Dev sau PROXY; aceeași clasă cu trend/revenire, direcția revenirii din PROXY | contaminat (conservator) | DISJ, fără confirmare în Dev |

Consecință declarată: **H17 nu poate fi confirmat pe Dev.** Rezultatele H17 se raportează pe DISJ, DISC și CONF, toate descriptiv, cu BRUT, costuri, swap, NET, R, durată și cicluri/săptămână.

## 7. Tensiunea cu HARD21

HARD21 cere ≥ 21 de cicluri închise pe săptămână, pe cel puțin 12 luni. Ieșirea dinamică a H17 ține poziția până când trailing-ul e atins, deci **deținerea e mai lungă** decât orizontul fix H4/H8, iar numărul de cicluri pe săptămână **scade**. În plus, evenimentele contextuale sunt rare, iar regula de ne-suprapunere pe simbol limitează și mai mult frecvența.

Pentru fiecare id se raportează: cicluri închise pe săptămână (mediană, p10), săptămâni cu ≥ 21 de cicluri, durata mediană de deținere. Pentru id-urile de direcție, ciclurile/săptămână se calculează ca în baza §6.5. Un id confirmat statistic care nu susține HARD21 pe simulatorul reconciliat **nu** e candidat de portofoliu; HARD21 nu se relaxează. H22 și H18/H19/H21 au orizont fix, deci tensiunea lor e cea a orizontului (D1 produce mai puține cicluri decât H4); H20 depinde de frecvența tiparului.

## 8. Valurile

Valurile fixate rămân neschimbate. Catalogul intră după ele:

| Ordine | Val | Id-uri | n | Dependențe |
|---|---|---|---|---|
| 1 | W0 | baza + H9 | 60 | — |
| 2 | A2-1 | H11, H12, H14 | 16 | — |
| 3 | A2-2 | H10, H13, H16 | 22 | #1310 pentru H16 |
| 4 | A2-3 | H8, H15 | 6 | D13 |
| 5 | **A4-1** | H18 (2), H19 (2), H20 (3), H21 (2) | 9 | BID/ASK pentru H21 |
| 6 | **A4-2** | H17 (4) | 4 | BID/ASK, politica de ieșire Core |
| 7 | **A4-3** | H22 (2) | 2 | nested WF |
| 8 | **A4-4** | H23 (2), H24 (4), H25 (3), H26 (1) | 10 | niciuna nouă |

Checkpoint după fiecare familie și după fiecare fereastră (DISC/DISJ/CONF), cu scriere pe disc. A4-1 e primul pentru că refolosește metricile IC existente.

## 9. Schema și jobul #1316

Schema `mxm.r1.signal-discovery-config.v1` poate lista id-uri explicite, dar nu descrie ținte MFE/MAE, ieșire dinamică sau procedura ierarhică. Extensia e declarată în §8 din SCHEMA.md, **compatibilă înapoi**: niciun fișier existent nu se schimbă ca structură, iar A4 e un fișier delta nou cu aceleași chei de nivel superior ca A3 plus `delta.catalog`.

**Jobul #1316 trebuie adaptat înainte de a rula pe un main care conține A4:** `research/r1_signal/prereg.py` respinge cu exit 10 (`MXM_R1_PREREG_UNREGISTERED_AMENDMENT`) orice fișier din `research/prereg/` care începe cu `quant-r1-` sau `r1_signal_discovery_config` și nu e în lista lui fixată. A4.md și A4.json vor declanșa acest refuz. În plus, pinurile `schema_sha` și `manifest_sha` se schimbă. Adaptarea: înregistrarea A4 ca amendament permis, cu pinurile noi, **fără** a adăuga id-urile A4 în expandarea celor 104 și fără a schimba BH-ul m = 104. Catalogul se evaluează separat, după valurile fixate.

## 10. Ce nu se schimbă

Baza, A1, A2 și A3 rămân valabile integral pentru cele 104: definiții, ținte, ferestre, walk-forward, bootstrap (B = 5000, seed 20261231), BH m = 104, Kelly K1–K4, poarta m*, log-ul de expunere, zero OOS, Python auxiliar și reconcilierea cu Mxm.Core. Nicio modificare în `src/`, `docs/OWNER_SPEC.md`, `src/Mxm.Replay/` sau `src/Mxm.Cloud/`. Statut economic: **UNDEMONSTRATED**.
