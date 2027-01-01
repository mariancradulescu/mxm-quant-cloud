# QUANT: specificația jobului protejat de custodie R1, agregate de semnal (etapa E2, AUTENTIC confirmatoriu)

**Data:** 2026-12-31, ~22:00 (ora României, UTC+2). **Autor:** MXM QUANT RESEARCHER. **Implementează:** MXM COORDINATOR. **Destinatar:** MXM DIRECTOR (copie la final).
**Mod:** strict READ-ONLY. Fără commit, push, PR, workflow, dispatch sau mesaje. Fără decriptare, fără citirea vreunei valori de preț, fără date OOS, fără .NET, maximum 1 proces Python. Cheia de custodie nu se tipărește și nu se scrie nicăieri.
**Lock OWNER:** `/workspace/mxm-work/OWNER_SUSPEND.lock` verificat la început: **ABSENT** (arhivat la reluarea t261u din 2026-12-29; mandatul t286u din 2026-12-31 confirmă reluarea).
**Stare economică:** NEDEMONSTRAT. Spec-ul nu măsoară nimic; definește cum se măsoară în custodie.

## 0. Surse citite și verificate

| Sursă | sha256 / referință | Stare |
|---|---|---|
| Preînregistrarea R1 `team/quant-r1-signal-discovery-prereg.md` | `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b` (25588 B) | VERIFICAT acum, coincide cu manifestul |
| Manifest `/workspace/mxm-work/r1-signal/prereg_manifest.json` | `committed: false`, înghețat 2026-12-31T21:43:07+02:00 | VERIFICAT |
| Inventar `/workspace/mxm-work/r1-signal/data_inventory.md` | `b326201f9dd4766e543d4c55d602bc418c15dd4f80420f0e1ed2120409ad5da4` | VERIFICAT, coincide cu manifestul |
| `src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs` pe `origin/main` `de1ea389` | `1296c3c9e7343909744b6acc3a7f2f2e5c7c892151caa062fb0d9228c3e9c31c` | VERIFICAT, identic cu pinul din manifest |
| Model: PR #1310 | head la review `00e5469c`; head curent `bbf28777` (după `6a43e843`: R-1 închis, upload VALID doar la `success()`, artefact `-FAILED-DIAGNOSTIC` separat) | citit read-only (`git fetch` + `git show`) |
| Review-uri QUANT #1310 | `team/quant-review-pr1310-06e52647.md`, `team/quant-rereview-pr1310-00e5469c.md` | citite |
| Decizia DIRECTOR | varianta 1 = job protejat care publică doar agregate; varianta 2 doar rezervă tehnică | aplicată |

**Constatare de traseu:** `research/prereg/` **nu există** nici pe `origin/main` (`de1ea389`), nici pe head-ul #1310. Preînregistrarea R1 e doar pe disc. Jobul R1 nu poate fi dispatch-uit înainte ca PR-ul docs să comită preînregistrarea și configurația înghețată (§3).

---

## 1. Intrări

### 1.1 Straturi

| Strat | Run-uri | Simboluri | Rol în R1 |
|---|---|---|---|
| S1 | `49406077996` (artefact `16820515210`) + prefixul `48980810911` (oct–nov 2024, **în Dev**) | 13 bază | H1 BID/ASK în Dev |
| S2 | `50680886349`, `50712703160`, `50712722422` | 12 | H1 BID/ASK în Dev |
| S3 | `51848628701` (reluarea lui `51803373440`), `51803493962` | 9 (UX9) | H1 BID/ASK în Dev |
| S4 | `51944482603` (`17922364931`), `51944484691` (`17933288218`) | 4 crypto | H1 BID/ASK în Dev |
| S5 | `51980672310` (25), `52003401235` (13) | 38 | **DOAR lookback** (warm-up), 2024-08-27 → 2024-10-01 |
| S6 | termeni de contract (captura folosită de #1310) | 38 | doar comision și clasa de activ; swap **nu** se ia din S6 (vezi §5.4) |
| EXCLUS | `50521069681` (OOS JPN225-F), `50533638825`, `50558540109`, `50712200021` | – | refuz explicit (§2.3) |

Total: 38 de simboluri (13 + 12 + 9 + 4). Fereastra Dev = [2024-10-01T00:00:00Z, 2025-10-01T00:00:00Z) = [1727740800000, 1759276800000) ms.

**Diferență față de #1310 (importantă pentru implementare):** în `research/r0_feasibility_aggregates.py:71`, `EXCLUDED_RUN_IDS` conține și `51980672310`, `52003401235` (S5), pentru că R0 nu folosea prefixul. Profilul R1 **trebuie** să accepte S5, dar numai pe calea de lookback. Lista de run-uri a planului R1 e fixă: S2–S4 (cele 7 run-uri din #1310) + cele 2 run-uri S5. Orice altă listă ⇒ `MXM_R1_PLAN_UNIVERSE_NOT_FIXED`.

### 1.2 Verificarea pinurilor înainte de decriptare

1. Înainte de orice decriptare, jobul verifică pinurile: capetele ramurilor evidence (ca `EVIDENCE_BRANCH_PINS` din #1310) și digest-urile artefactelor suplimentare (ca `SUPPLEMENTAL_PINS`), plus pinuri noi pentru cele două run-uri S5 (cap de ramură evidence sau digest de artefact, fixate în PR de COORDINATOR și verificate de AUDITOR).
2. Nepotrivire ⇒ `MXM_R1_PIN_MISMATCH:<sursă>`, exit 11, **înainte** de decriptare.
3. Control negativ obligatoriu, ca în #1310 (`negative_control`): un pin falsificat intenționat trebuie să eșueze; altfel `MXM_R1_PIN_NEGATIVE_CONTROL_FAILED`.
4. După decriptare, fiecare fișier restaurat se verifică prin sha256 față de manifestul lui de custodie (AEAD + sha256 per lună + `PREFIX_TICKS_SHA` pentru S1, manifestul suplimentar pentru S2–S5). Nepotrivire ⇒ `MXM_R1_INPUT_SHA_MISMATCH:<fișier>`, exit 11.
5. Decriptarea se face numai în pasul de pregătire, în mediul protejat `mxm-r3-custody-v1`, în `$RUNNER_TEMP/r1-private` (0700). Cheia e disponibilă doar în acest pas, nu în pasul de evaluare. Directorul privat se șterge cu `if: always()`.

### 1.3 Construcția barelor H1

- S1: bare H1 BID/ASK construite din tick-uri cu regula Core (`NativeTickBarAggregator`), aceeași cale ca în #1310. Dacă #1310 a raportat `parityStatus == IDENTICAL` pe cele 13 simboluri, R1 refolosește aceeași construcție și același pin de cod; dacă #1310 nu a rulat încă pe date reale, R1 rulează aceeași verificare de paritate pe S1 și o publică în receipt (`barParityStatus`).
- S2–S5: bare H1 BID/ASK din colector.
- mid = (BID + ASK)/2 pe close/high/low; spread_bps = 10⁴·(ASK − BID)/mid la close (preînregistrare §3).

---

## 2. Garda OOS și garda S5

### 2.1 Filtrul la încărcare

1. Loaderul citește **întâi doar coloana de timestamp** a fiecărui rând (sau câmpul `at`/`OpenTime` din înregistrarea binară), decide păstrarea, și **abia apoi** parsează valorile (prețuri, spread). Un rând respins nu are valorile citite niciodată.
2. Orice rând cu timestamp ≥ 2025-10-01T00:00:00Z se elimină și se numără în `oos_rows_dropped_at_load`.
3. După filtrare, înainte de orice calcul, se face o a doua trecere doar pe timestamp-uri: `oos_rows_seen` = numărul de rânduri rămase cu timestamp ≥ 2025-10-01T00:00:00Z. **Valoarea așteptată și impusă: 0.** Dacă ≠ 0 ⇒ `MXM_R1_OOS_ROW_SEEN`, exit 13, fără scriere în ieșire.
4. Pentru bare, o bară H1 e admisă în Dev doar dacă `close ≤ 2025-10-01T00:00:00Z`; o bară care se închide după limită e OOS chiar dacă se deschide înainte.
5. **Ținte:** o țintă `r_fwd(i,t,H)` e validă doar dacă bara de ieșire are `close < 2025-10-01T00:00:00Z`. Țintele de la finalul lui septembrie 2025 care ar ieși după limită sunt **lipsă** și se numără (`targets_missing_oos_boundary`, agregat). Nu se completează din nimic.
6. Receipt-ul și agregatul publică `oos_rows_seen` (0) și `oos_rows_dropped_at_load` (contor).

### 2.2 Garda S5 (lookback, nu evaluare)

- Barele S5 (timestamp < 2024-10-01T00:00:00Z) intră **numai** în istoricul de lookback: `ret(L)`, `σ1h(N)`, Donchian, ER, mediana de 480 de bare pentru v (H6).
- **Nicio** observație (i,t) cu t < 2024-10-01T00:00:00Z nu primește țintă, nu intră în antrenare, în test, în IC, în costuri sau în calibrarea μ. Contorul `s5_targets_evaluated` trebuie să fie 0; altfel `MXM_R1_S5_USED_AS_TARGET`, exit 14.
- `s5_lookback_rows_used` se raportează (contor). Evaluarea începe la 2024-10-01T00:00:00Z (preînregistrare §3).

### 2.3 Excluderea rulării OOS 50521069681

- Jobul nu referă, nu descarcă și nu restaurează `50521069681` sau artefactele ei.
- Refuz explicit, cu `MXM_R1_OOS_RUN_FORBIDDEN`, exit 12, dacă: planul, lista de run-uri, un manifest de staging, un nume de ramură evidence sau un nume de artefact conține `50521069681`; sau dacă vreun input declară fereastra `oos`/`oos_end_utc`.
- Verificarea se face în jobul `technical` (fără secrete) și se repetă în `prepare`.

---

## 3. Verificarea preînregistrării și configurația înghețată

### 3.1 Preînregistrarea

1. Fișierul: `research/prereg/quant-r1-signal-discovery-prereg.md`, comis byte-identic de PR-ul docs (conținutul de pe disc, 25588 B).
2. Jobul calculează sha256 pe fișierul din checkout și îl compară cu `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b`, constantă în cod.
3. Fișier lipsă ⇒ `MXM_R1_PREREG_MISSING`, exit 10. Nepotrivire ⇒ `MXM_R1_PREREG_SHA_MISMATCH`, exit 10. În ambele cazuri, înainte de pregătirea datelor.
4. Amendamentele (A1, A2, …) sunt fișiere separate în `research/prereg/`, fiecare cu sha propriu, listate în configurație. Jobul le verifică la fel. Un amendament neînregistrat în configurație ⇒ exit 10.

### 3.2 Configurația înghețată

Fișier: `research/prereg/r1_signal_discovery_config.json`, schema `mxm.r1.signal-config.v1`. Conține **numai** parametri din preînregistrare:

| Cheie | Valoare (din preînregistrare) |
|---|---|
| `preregSha256` | `698d099c…2e2b` |
| `amendments` | [] (sau lista sha) |
| `window` | `annual_2024_2025`, [1727740800000, 1759276800000) |
| `s5LookbackFrom` | 2024-08-27 |
| `bar` | H1 mid = (BID+ASK)/2 |
| `evalGridUtc` | H4 {0,4,8,12,16,20}; H8 {0,8,16}; D1 {21} |
| `target` | prima bară cu close ≥ t+H, în cel mult H+2 ore; `y = r_fwd / max(σ1h(24)·√H, 1e-4)` |
| `sigmaFloor` | 1e-5 |
| `missing` | umplere ≤ 1 bară; ≤ 10% lipsă în fereastra de lookback; secțiune validă ≥ 8 simboluri |
| `invalidBars` | high<low, close ≤ 0, salt > 25% la FX/metal/indice |
| `configurations` | lista exactă a celor 54 de id-uri din §4.2, cu parametrii fiecăreia |
| `bh` | m = 54, q = 0,10, H8 cu p = 1 |
| `walkForward` | antrenare inițială 2024-10-01→2024-11-30; teste = lunile dec. 2024 … sept. 2025 (10 fold-uri) |
| `purge` | elimină (i,t) din antrenare dacă t + H > start_test − embargo |
| `embargo` | 24 h; 48 h pentru D1 |
| `bootstrap` | blocuri mobile, lungime = t din 5 zile (H4: 30, H8: 15, D1: 5), B = 5000, seed 20261231, percentile 95% bilateral și 80% |
| `placebo` | C1: 200 permutări, seed 20261231 |
| `cost` | slippage 2 × 0,5 bps; c_i fixat pe antrenarea fold-ului |
| `minN` | pragurile din §6.3 |
| `shrinkage` | K1–K4, candidatul de producție K4, z₀,₈₀ |

Reguli:
- Configurația se verifică prin sha256 față de un pin din codul jobului, fixat în PR după ce configurația e comisă. Nepotrivire ⇒ `MXM_R1_CONFIG_SHA_MISMATCH`, exit 10.
- Jobul verifică și coerența semantică: `preregSha256` din configurație = sha-ul calculat al preînregistrării; 54 de id-uri distincte; m = 54; seed 20261231; B = 5000; q = 0,10. Orice abatere ⇒ exit 10.
- Parametrii **nu** se citesc din inputuri de dispatch. Dispatch-ul nu are parametri de calcul.

---

## 4. Calculul

### 4.1 Implementarea de referință

- Modul Python determinist `research/r1_signal_aggregates.py` + pachet `research/r1_signal/` (loader, bare, semnale, ținte, walk-forward, metrici, bootstrap, BH, costuri, leak-guard, acceptance). Stdlib + numpy; fără dependențe noi.
- Un singur proces. Scriere incrementală în directorul privat după fiecare fold.
- Determinism: sortare stabilă (simbol ordinal, apoi timp), fără `random` global (doar `numpy.random.Generator(PCG64(seed))` cu seed din configurație, fluxuri derivate per configurație prin `SeedSequence(seed, spawn_key=(config_index,))`), fără ora curentă în rezultate, JSON canonic (chei sortate, separatori ficși, rotunjire fixă §6.4).
- Teste pe date sintetice (§8). Nicio dată reală în CI.

### 4.2 Cele 54 de configurații (id-uri fixe)

| Familie | Id-uri | Definiție | Nr. |
|---|---|---|---|
| F1 | `H1.01`…`H1.18` | L ∈ {24,72,120} × MED ∈ {MED_U, MED_c} × H ∈ {H4,H8,D1}, în această ordine (L exterior, apoi MED, apoi H) | 18 |
| F1 | `H2.01`…`H2.03` | semn pe clasă învățat, H ∈ {H4,H8,D1} | 3 |
| F2 | `H3.01`…`H3.09` | tsmom L ∈ {48,120,240} × H | 9 |
| F2 | `H4.01`…`H4.06` | Donchian W ∈ {24,72} × H | 6 |
| F3 | `H5.01`…`H5.06` | lead-lag ridge L ∈ {4,24} × H, λ = 0,5·n_train | 6 |
| F4 | `H6.01`…`H6.06` | κ ∈ {0, −1} × H | 6 |
| F4 | `H7.01`…`H7.03` | tsmom L=48 filtrat de ER, H | 3 |
| F5 | `H8.01`…`H8.03` | carry, H ∈ {H4,H8,D1} | 3 |

`H1.03` = H1[L=24, MED_U, D1] = reproducerea IC_dem 0,040.

**H8:** fără termeni istorici datați D13, H8 **nu se calculează**. Termenii curenți proiectați înapoi sunt interziși (preînregistrare §4, F5). Cele 3 configurații apar în ieșire cu `status = "PENDING_BROKER_COLLECTION"`, `p = 1`, `qBh = null`, toate metricile `null`. Ele rămân în familia BH cu p = 1 (conservator). Dacă D13 devine disponibil, se adaugă prin amendament, cu pin propriu.

### 4.3 Formule identice cu Core

Pentru configurațiile identice cu factori Core, formulele se reproduc exact din `CausalFactorDiscoveryEngine.cs` (sha `1296c3c9…`):

| Element | Core | Linie |
|---|---|---|
| cauzalitate | doar bare cu `CloseTimeUtcMs <= decisionTimeUtcMs` | L8, L412 |
| `ret(L)` | `SafeRelativeReturn(Close[n−1], Close[n−1−L])`, 0 dacă n ≤ L | L1222–1237 |
| `σ1h(N)` | abatere standard (n−1) a randamentelor simple pe ultimele min(N, n−1) bare; podea 1e-5; 1e-4 dacă count < 2 | L1239–1261 |
| tsmom L=48/120/240 | `ret(L)/max(σ1h(L)·√L, 1e-5)`, cerut n > L | L765–775 |
| Donchian W=24/72 | `clamp(2·(Close−LowL)/(HighL−LowL) − 1, −1, 1)`, 0 dacă span ≤ 1e-8, cerut n ≥ W | L1264–1281 |
| xs_rel_strength 24h/120h | `rN − median(rN pe simbolurile fresh)`; r24Norm = ret(24)/max(σ1h(24)·√24, 1e-5) | L516–528, L834–838 |
| mediană | sortare; mijloc sau media celor două centrale | L1284–1291 |
| țintă normalizată | `normRet = retFrac / max(σ1h(24)·√H, 1e-4)` | L664–672 |
| bară invalidă | preț ≤ 0, high < low etc. | L415–426 |

**Diferențe declarate între IC-ul R1 și `SpearmanIc` Core** (contează la reconciliere):
1. Core standardizează fiecare factor cu EWMA cauzal **per simbol** (`StandardizeAndUpdateCausal`, L628, α = 1/168, minim 24 de eșantioane, clip ±4) înainte de IC. R1 folosește semnalul brut `s`.
2. Core calculează `SpearmanIc` **pooled** pe toate (simbol, pas) ale perechii (factor, orizont), cu ranguri pe valori stocate ca `float` și subeșantionare deterministă peste 100 000 de eșantioane. R1 calculează Spearman **transversal la fiecare t**, apoi media pe t.
3. Core evaluează la fiecare pas disponibil; R1 folosește grila ne-suprapusă per orizont (H4/H8/D1 la orele fixate).
4. Core maturizează ținta pe prima bară cu `CloseTimeUtcMs ≥ t + H`; R1 adaugă limita de H+2 ore.

### 4.4 Reconcilierea cu Core: necesară, și cum

**Da, e necesară** înainte de orice KILL definitiv sau propunere de activare (preînregistrare §13, STOP-RECON). Nu e necesară pentru ca jobul să publice agregatele, dar jobul trebuie să producă materialul de reconciliere.

Procedura:
1. **E0, pe sintetic (în PR, CI):** vectori de referință pentru `ret`, `σ1h`, tsmom, Donchian, xs median, ținta normalizată, calculați din formulele Core de mai sus și fixați în test. Toleranță 1e-12.
2. **În jobul de custodie:** pentru configurațiile identice cu factori Core din lista STOP-RECON (H1[24,U] și H1[120,U] la 4/8/24 h = 6; H3 L=48/120/240 la H4/H8/D1 = 9; H4 W=24/72 la H4/H8/D1 = 6; total 21 de configurații R1), jobul calculează suplimentar **IC-ul în definiția Core**: semnal brut → standardizare EWMA per simbol exact ca L628 → Spearman pooled. Publică doar acest agregat per configurație (`icCoreEquivalent`, `nCoreEquivalent`).
3. **E4, rulare nativă Mxm.Core** pe aceleași date S1–S5, în custodie, prin profilul de custodie existent, publicând doar `SpearmanIc` per (factor, orizont). Comparația: `|icCoreEquivalent − SpearmanIc_Core| ≤ 0,005`. Peste ⇒ STOP-RECON, niciun verdict. Dacă grila de pași a rulării native diferă de cea R1, diferența se declară și comparația se face pe rularea nativă configurată cu aceeași grilă; altfel rezultatul e NEDEMONSTRAT, nu PASS.
4. Python rămâne evaluator auxiliar. Jobul nu rulează .NET; reconcilierea nativă e o rulare separată, decisă de DIRECTOR.

### 4.5 Walk-forward, metrici, controale

Exact ca în preînregistrare §5–§8:
- 10 fold-uri lunare de test (dec. 2024 … sept. 2025), antrenare expandabilă de la 2024-10-01, purge și embargo (24 h; 48 h la D1).
- Parametrii învățați (H2 semn pe clasă, H5 ridge + standardizare, H7 q_c, c_i, calibrarea μ) doar pe antrenarea fiecărui fold.
- IC principal = media pe t a Spearman transversal; bootstrap pe blocuri mobile, B = 5000, seed 20261231; p unilateral; t Newey–West.
- IC net cu `y_net`; IC pooled per simbol; P(favorabil) brut și net cu Wilson 95%.
- BH q = 0,10 pe toate cele 54, cu H8 p = 1.
- Shrinkage: β̂_c, se_c, K1–K4 per configurație (K4 = candidat de producție); ρ_obs = IC_real/IC_train.
- Controale C1 (placebo, 200 permutări), C2 (look-ahead, pe sintetic și pe un eșantion intern), C3 (semnal decalat cu +1 orizont).
- Jobul **nu** dă verdicte (SUCCES-Tk, RETIRE etc.). Publică metrici; verdictul îl dă QUANT după reconciliere (§10).

---

## 5. Ieșiri permise (exclusiv agregate)

### 5.1 Arborele de upload VALID

Profil nou `r1-signal-public-upload`, exact 4 fișiere:
`revision.txt`, `SHA256SUMS`, `public/r1_signal_aggregates.json`, `public/r1_receipt.json`.
Orice alt fișier, director sau symlink ⇒ arborele se șterge integral și jobul eșuează.

### 5.2 `r1_signal_aggregates.json`, schema `mxm.r1.signal-aggregates.v1`

**Per (configurație, fold)**, 54 × 10 = 540 de înregistrări:
`configId`, `fold` (etichetă lunară din enumerarea închisă `2024-12`…`2025-09`), `icSpearmanMeanTest`, `nSectionsTest`, `icTrain`, `nSectionsTrain`, `icRealized` (= `icSpearmanMeanTest`), `status`.

**Per (configurație, celulă simbol)**, cel mult 54 × 38 = 2052 de înregistrări (orizontul e fixat de configurație; câmpul `H` e totuși prezent):
`configId`, `symbol`, `H`, `n`, `icPooledSymbol`, `status` ∈ {`OK`, `SUPPRESSED_LOW_N`, `PENDING_BROKER_COLLECTION`}. Sub prag (§6.3): `icPooledSymbol = null`, `status = SUPPRESSED_LOW_N`; `n` se publică.

**Per configurație**, exact 54 de înregistrări:
`configId`, `family`, `H`, `status`, `icRealized`, `icBoot95Low`, `icBoot95High`, `icBoot80Low`, `icBoot80High`, `pOneSided`, `qBh`, `bhPass`, `tNeweyWest`, `icNet`, `icNetBoot95Low`, `icPooled`, `pFavGross`, `pFavGrossWilson95Low/High`, `pFavNet`, `pFavNetWilson95Low/High`, `foldsPositive`, `nSectionsTotal`, `icTrainMean`, `rhoObs`, `rhoObsBoot95Low/High`, `shrinkage` {per clasă: `betaHat`, `seHac`; per variantă K1–K4: `beta` și `rhoK`}, `overfitRisk`, `controls` {`c1PlaceboMean`, `c1Pass`, `c2LookaheadPass`, `c3ShiftedIc`}, `icCoreEquivalent`, `nCoreEquivalent` (doar pentru configurațiile din §4.4), `monetizable` {§5.4}.

**Costuri agregate per celulă (simbol × H)**, cel mult 38 × 3 = 114 înregistrări: §5.4.

**Contoare globale:** `oos_rows_seen`, `oos_rows_dropped_at_load`, `s5_lookback_rows_used`, `s5_targets_evaluated`, `targets_missing_oos_boundary`, `sections_skipped_lt8`, `invalid_bars_excluded`, per simbol doar contoare (fără timestamp-uri).

**Blocuri:** `schema`, `schemaVersion`, `preregSha256`, `configSha256`, `amendments`, `window`, `provenance`, `runtime`, `acceptance`, `determinism`.

### 5.3 Profit monetizabil (preînregistrare §6.5), per configurație, agregat
Regula de admitere Core: (i,t) tranzacționat doar dacă `0,798·IC_cal·σ_H > c_i`, IC_cal = IC calibrat pe antrenare (K4), direcția sign(s), o poziție per (simbol, H), lot minim.
Câmpuri: `grossBps`, `grossEur`, `spreadBps`, `commissionBps`, `slippageBps`, `swapSignedBps`, `netBps`, `netEur`, `netEurBoot95Low`, `cyclesPerWeek`, `weeksGe21`, `eligibleWeeks`, `sharePositiveWeeks`, `sharePositiveMonths`, `nTrades`, `status`.
BRUT, componentele de cost, NET, recurența și HARD21 se raportează **separat**, niciodată doar NET.
Conversia în EUR folosește `minLotNotionalEur` din agregatele #1310, dacă sunt disponibile și acceptate; altfel câmpurile EUR au `status = PENDING_BROKER_COLLECTION`. Micro-loturile și comisionul minim: `PENDING_BROKER_COLLECTION` (D19/D21), niciodată „unknown”.

### 5.4 Componentele de cost agregate, per celulă (simbol × H)
Pentru fiecare componentă: `p10`, `p50`, `p90`, `n`, `status`. Fără min, max, medie pe ferestre scurte, fără serie.
- `spreadBps`: spread-ul round-trip observat pe barele BID/ASK la momentele de evaluare.
- `commissionBps`: comision RT din termeni (S6), cu podeaua minimă; dacă lipsește ⇒ `PENDING_BROKER_COLLECTION`.
- `slippageBps`: 2 × 0,5 bps (canonic), constant; publicat ca atare.
- `swapSignedBps` {long, short}: **numai** din termeni istorici datați D13. Fără D13 ⇒ `PENDING_BROKER_COLLECTION`, valori `null`. Termenii curenți proiectați înapoi sunt interziși.
- `cRoundTripBps`: costul median folosit în `y_net`; se publică mediana pe toată fereastra Dev și `n`, nu pe fold.

### 5.5 `r1_receipt.json`, schema `mxm.r1.signal-receipt.v1`
`schema`, `aggregatesSha256`, `preregSha256`, `configSha256`, `amendments`, `inputs` {per strat: run id, artefact/ramură, pin, sha256 al fișierelor restaurate}, `codeVersion` {`gitHeadCommit`, sha256 per fișier al modulului R1}, `coreFormulaSourceSha256` (`1296c3c9…`), `barParityStatus`, `oos_rows_seen`, `oos_rows_dropped_at_load`, `s5_targets_evaluated`, `configurationsPresent`, `leakGuard` {`pass`, `bytes`, `records`}, `determinism` {`pass`, `subsetSha256Run1`, `subsetSha256Run2`}, `exposureLogSha256`, `acceptancePass`.

### 5.6 Log-ul de expunere
Formatul din preînregistrare §10, scris în directorul privat. Conține doar metadate. **Nu se încarcă**; se publică doar `exposureLogSha256` în receipt. Prima linie citează sha-ul preînregistrării.

---

## 6. Interzis și leak-guard

### 6.1 Interzis în orice ieșire
- Serii brute: bare, tick-uri, randamente pe bară, semnale pe bară, ținte pe bară, `IC_t`, timestamp-uri individuale, liste de tranzacții.
- Statistici care permit reconstituirea: cuantile fine (p01, p99, min, max) pe celule mici; momente pe ferestre mai scurte decât fold-ul lunar; perechi semnal–randament; valori per zi sau per săptămână; prețuri de referință; extreme.
- Orice granularitate temporală mai fină decât **fold-ul lunar**. Singurele etichete de timp permise sunt cele 10 luni de test și limitele ferestrei (constante).
- Identificatori de broker, token-uri, secrete (scanarea `_TOKEN_WORDS`, `_LONG_RUN`, `derive_forbidden_values` din #1310).

### 6.2 Granularitate
- Timp: cel mult fold lunar.
- Secțiune transversală: celulă = configurație × simbol (× H fixat). Fără celule simbol × zi, simbol × săptămână sau clasă × zi.

### 6.3 Praguri minime pe n
| Publicație | Prag | Sub prag |
|---|---|---|
| IC pe celulă (configurație × simbol) | n ≥ 200 observații (i,t) out-of-fold (ca `MinPairN = 200` din #1310) | `SUPPRESSED_LOW_N`, valoarea `null` |
| Costuri pe celulă (simbol × H), p10/p50/p90 | n ≥ 100 | `SUPPRESSED_LOW_N` |
| IC pe (configurație, fold) | n ≥ 20 secțiuni valide | `SUPPRESSED_LOW_N` |
| P(favorabil), shrinkage per clasă | n ≥ 200 | `SUPPRESSED_LOW_N` |
| Monetizabil per configurație | nTrades ≥ 30 | `SUPPRESSED_LOW_N` |

Numărătorile `n` se publică și sub prag (sunt contoare, nu valori).

### 6.4 Rotunjire
IC, ρ, p, q: 6 zecimale. Costuri în bps: 3 zecimale. EUR: 4 zecimale. Fără valori brute în dublă precizie completă.

### 6.5 `leak-guard` automat
Rulează după scrierea ieșirii și înainte de `SHA256SUMS`; e repetat independent în `check-tree`. Orice violare ⇒ `MXM_R1_LEAK_<MOTIV>`, exit 16, arborele șters.
1. **Schemă whitelist:** la fiecare nivel, lista exactă de chei permise; cheie necunoscută ⇒ violare. Enumerări închise pentru `configId`, `fold`, `symbol`, `H`, `status`.
2. **Chei interzise:** `bars`, `ticks`, `rows`, `series`, `timeline`, `timestamps`, `openMs`, `closeMs`, `time`, `ts`, `bid`, `ask`, `prices`, `returns`, `signals`, `icSeries`, `pairs`, `trades`, `min`, `max`, `p01`, `p99`.
3. **Dimensiune:** agregat ≤ 4 MiB; receipt ≤ 64 KiB; arbore total ≤ 5 MiB.
4. **Număr de rânduri:** `foldRecords ≤ 540`, `cellRecords ≤ 2052`, `configRecords == 54`, `costCells ≤ 114`; orice listă ≤ 2052; orice listă de etichete de timp ≤ 10.
5. **Tipuri:** niciun întreg cu |v| > 10¹² (epoch-ms); niciun float ne-finit; niciun șir care se potrivește cu `\d{4}-\d{2}-\d{2}` în afara enumerării permise de fold/fereastră; niciun șir opac ≥ 24 de caractere în afara câmpurilor hex din proveniență.
6. **Suprimare:** orice celulă sub prag cu valoare nenulă ⇒ violare.
7. **Arbore:** exact cele 4 fișiere; fără symlink-uri.

---

## 7. Acceptance, coduri de exit, regula de consum

### 7.1 Criterii automate (`acceptance.checks`)
| Cheie | Condiție |
|---|---|
| `preregShaMatch` | sha256 preînregistrare = `698d099c…2e2b` |
| `configShaMatch` | sha256 configurație = pinul din cod; coerență semantică §3.2 |
| `inputPinsVerified` | toate pinurile și sha-urile de intrare verificate; control negativ PASSED |
| `oosZero` | `oos_rows_seen == 0` în agregat și receipt |
| `s5LookbackOnly` | `s5_targets_evaluated == 0` |
| `oosRunAbsent` | niciun input din `50521069681` |
| `configs54` | exact 54 de configurații, id-urile din §4.2; H8 prezent cu `PENDING_BROKER_COLLECTION` și p = 1 |
| `folds10` | 10 fold-uri de test per configurație |
| `bhFamily54` | BH calculat pe m = 54 |
| `controlsPass` | C1 și C2 trec (C3 raportat) |
| `leakGuardPass` | leak-guard PASS |
| `determinismPass` | re-rulare pe subeșantion (§7.2) byte-identică |
| `runtimeWithinLimit` | durata totală a evaluării ≤ 180 min |
| `sizeWithinLimit` | §6.5 pct. 3 |
| `pendingNeverUnknown` | termenii lipsă = `PENDING_BROKER_COLLECTION` |
| `gitHeadRecorded` | `gitHeadCommit` prezent (comparat manual cu commit-ul auditat) |

`acceptance.pass = toate true`. Validatorul recalculează `acceptance` și cere egalitate.

### 7.2 Determinism
În aceeași rulare, jobul recalculează un subeșantion fix (configurațiile `H1.03`, `H3.01`, `H5.01`, `H6.02`, toate fold-urile) de la zero și compară sha256 al JSON-ului canonic al subeșantionului cu cel din rularea principală. Diferit ⇒ `determinismPass = false`.

### 7.3 Coduri de exit
| Exit | Cod | Semnificație |
|---|---|---|
| 0 | – | succes, acceptance PASS |
| 10 | `MXM_R1_PREREG_*`, `MXM_R1_CONFIG_*` | preînregistrare/configurație lipsă, sha greșit, incoerență |
| 11 | `MXM_R1_PIN_MISMATCH`, `MXM_R1_INPUT_SHA_MISMATCH`, `MXM_R1_PIN_NEGATIVE_CONTROL_FAILED` | intrări neverificate |
| 12 | `MXM_R1_OOS_RUN_FORBIDDEN`, `MXM_R1_PLAN_*` | input din rularea OOS sau plan nefixat |
| 13 | `MXM_R1_OOS_ROW_SEEN` | rând OOS rămas după filtru |
| 14 | `MXM_R1_S5_USED_AS_TARGET` | S5 folosit ca țintă/evaluare |
| 15 | `MXM_R1_VALIDATION_*` | schemă invalidă (altfel decât scurgere) |
| 16 | `MXM_R1_LEAK_*` | leak-guard |
| 17 | `MXM_R1_CONFIG_MISSING_IN_OUTPUT` | configurație lipsă din ieșire |
| 18 | `MXM_R1_DETERMINISM_FAILED` | re-rulare diferită |
| 19 | `MXM_R1_NETWORK_AVAILABLE_DURING_EVALUATION` | izolare |
| 5 | `MXM_R1_ACCEPTANCE_FAILED` | alt criteriu de acceptance picat |
| 4 | `MXM_R1_NOT_USABLE` | ieșire inutilizabilă (ex. controale C1/C2 picate) |

### 7.4 Upload
- Arborele VALID `mxm-r1-signal-aggregates` se încarcă **doar** cu `if: success()` (niciodată `always()`), după `check-tree`.
- `check-tree` cere `acceptance.pass == true` și `receipt.acceptancePass == true`; altfel șterge arborele.
- La eșec: arborele VALID se șterge; se încarcă separat `mxm-r1-signal-aggregates-FAILED-DIAGNOSTIC`, care conține doar coduri de eroare `MXM_R1_*` și `evaluateStatus`, fără date, fără sha-uri de date, fără contoare.

### 7.5 Regula de consum (obligatorie pentru AUDITOR și QUANT)
Un artefact R1 e valid **numai dacă toate trei** sunt adevărate:
1. rularea GitHub are concluzia `success`;
2. `acceptance.pass == true` în agregat;
3. `receipt.acceptancePass == true`.

Artefactul `-FAILED-DIAGNOSTIC` nu e niciodată rezultat. `run_attempt == 1`; o a doua rulare doar cu decizia DIRECTOR.

---

## 8. Teste și mutanți propuși

Toate testele rulează pe date sintetice (în CI) sau pe fixture-uri sintetice în formatul de custodie. Kill prin eroare de compilare/import nu se numără.

| # | Mutant | Testul care îl ucide | Exit așteptat |
|---|---|---|---|
| M1 | sha preînregistrare greșit (un octet schimbat) | `test_prereg_sha_mismatch_exits_10` | 10 |
| M2 | configurație cu seed 20261230 | `test_config_seed_change_detected` (sha + coerență) | 10 |
| M3 | configurație cu B = 1000 sau q = 0,20 | `test_config_params_coherence` | 10 |
| M4 | rând OOS strecurat: filtrul sare rândul, dar nu-l elimină | `test_oos_row_after_filter_exits_13` | 13 |
| M5 | filtru OOS aplicat **după** parsarea valorilor | `test_oos_values_never_parsed` (valori OOS = santinelă care aruncă dacă e citită) | test pică |
| M6 | `>` în loc de `>=` la limita 2025-10-01T00:00:00Z | `test_oos_boundary_exact` | 13 |
| M7 | țintă care iese după 2025-10-01 completată din bara următoare | `test_target_crossing_oos_is_missing` | test pică |
| M8 | S5 folosit ca țintă (evaluare de la 2024-08-27) | `test_s5_target_exits_14` | 14 |
| M9 | S5 exclus complet (lookback lipsă) | `test_s5_lookback_used_for_first_dev_day` (semnal la 2024-10-01 identic cu referința) | test pică |
| M10 | input din `50521069681` în plan | `test_oos_run_forbidden_exits_12` | 12 |
| M11 | pin de ramură/artefact greșit | `test_pin_mismatch_before_decrypt` | 11 |
| M12 | cheie neautorizată în artefact (`icSeries`) | `test_leak_unknown_key` | 16 |
| M13 | listă `IC_t` publicată per fold | `test_leak_array_too_long` / cheie interzisă | 16 |
| M14 | celulă sub prag nesuprimată | `test_cell_low_n_suppressed` | 16 |
| M15 | cuantile p01/p99 de cost publicate | `test_cost_quantiles_only_p10_p50_p90` | 16 |
| M16 | etichetă zilnică în `fold` | `test_fold_enum_monthly_only` | 16 |
| M17 | configurație lipsă (53 în ieșire) | `test_missing_config_exits_17` | 17 |
| M18 | H8 calculat cu termeni curenți | `test_h8_pending_not_computed` | test pică |
| M19 | H8 exclus din BH (m = 51) | `test_bh_family_54` | 5 |
| M20 | upload VALID cu `if: always()` | `test_workflow_valid_upload_success_only` (lint pe YAML) | test pică |
| M21 | `check-tree` nu cere `acceptance.pass` | `test_check_tree_rejects_acceptance_false` | test pică |
| M22 | FAILED-DIAGNOSTIC conține date | `test_failed_diagnostic_codes_only` | test pică |
| M23 | embargo 0 sau purge omis | `test_purge_embargo_boundaries` | test pică |
| M24 | fold de test inclus în antrenare (IC_train = IC_real) | `test_train_excludes_test_month` | test pică |
| M25 | Spearman fără ranguri medii la egalități | `test_spearman_ties_average_ranks` | test pică |
| M26 | σ1h cu n în loc de n−1, sau fără podea 1e-5 | `test_sigma_matches_core_reference` | test pică |
| M27 | Donchian fără clamp sau cu span ≤ 1e-8 netratat | `test_donchian_matches_core_reference` | test pică |
| M28 | mediană transversală pe simboluri fără bară proaspătă | `test_xs_median_fresh_only` | test pică |
| M29 | C2 look-ahead: semnal dependent de bara t+1 | `test_c2_lookahead_perturbation_future` | test pică |
| M30 | bootstrap cu seed diferit per rulare | `test_determinism_rerun_identical` | 18 |
| M31 | swap din S6 curent | `test_swap_pending_without_d13` | test pică |
| M32 | termen lipsă marcat „unknown” | `test_pending_never_unknown` | 5 |

Minim cerut: 10. Propuse: 32. Criteriu de merge: toți mutanții KILLED de testul indicat, CI verde, audit AUDITOR intern.

---

## 9. Traseul

1. **Precondiții:** #1310 merged (mecanismul VALID/FAILED-DIAGNOSTIC și `check-tree` R-1 sunt refolosite); PR-ul docs comite `research/prereg/quant-r1-signal-discovery-prereg.md` (byte-identic, sha `698d099c…`) și `research/prereg/r1_signal_discovery_config.json`.
2. COORDINATOR implementează profilul `r1_signal_aggregates` în `.github/workflows/mxm-custody-evaluation-and-research.yml` (fără workflow nou), după acest spec, și deschide PR.
3. Review QUANT (conformitate cu spec-ul și preînregistrarea), apoi AUDITOR intern.
4. Merge, decis de DIRECTOR.
5. Un singur dispatch (`run_attempt == 1`), apoi STOP pentru inspecție. Consum doar după regula §7.5.
6. **Varianta 2** (decriptarea H1 prin jobul de custodie COORDINATOR, copie în clar doar efemeră) rămâne **doar rezervă tehnică**, dacă jobul protejat se blochează tehnic; nu e scurtătură și cere decizia DIRECTOR.

Pașii jobului (ca #1310): checkout fără credențiale persistente → validare plan fără secrete → verificare preînregistrare și configurație → pinuri + control negativ → restaurare S1–S5 + termeni în director privat → evaluare în `unshare --net` + `env -i`, `ulimit -c 0` → validator schemă → leak-guard → acceptance → `check-tree` → `SHA256SUMS` → upload VALID doar la succes → ștergere director privat `if: always()`.

---

## 10. Ce face QUANT cu ieșirile

1. **Verificare de consum:** regula §7.5, sha-urile din receipt, `preregSha256`, `configSha256`, `oos_rows_seen == 0`.
2. **Etapa E2 confirmatorie:** pe toate cele 54 de configurații, verdict după preînregistrare §7: BH q = 0,10; limita inferioară 95% a IC realizat (după shrinkage) față de T1 ≥ 0,08 (D1, lot real), T2 ≥ 0,05 (×0,1), T3 ≥ 0,03 (×0,01), ultimele două condiționate `PENDING_BROKER_COLLECTION`; IC net > 0 și NET monetizabil > 0 cu limita inferioară > 0; ≥ 6/10 fold-uri pozitive; C1–C3.
3. **K1–K4 (μ zgomotos):** din `shrinkage` și `rhoObs`, compară ρ_K cu ρ_obs; `OVERFIT_RISK` dacă ρ_obs < 0,5 sau ρ_K > ρ_obs. Candidatul de producție rămâne K4.
4. **E3, simulatorul reconciliat cu Core:** IC uniform = IC realizat (punctual) și limita inferioară 95%, pe celulele acoperite; D1/MIX × lot {×1, ×0,1, ×0,01}; Kelly alimentat de μ estimat (K4 și K1); P(DD≥30%) cu Wilson față de τ = 1%, P(HARD21), P(blocaj), NET median. Costurile vin din agregatele autentice #1310 când sunt acceptate.
5. **Poarta m*:** dacă orice configurație are IC realizat punctual ≥ 0,10, se calculează obligatoriu m*(τ) înainte de orice propunere de activare.
6. **E4 reconciliere Core:** §4.4. Fără ea, niciun KILL definitiv și nicio propunere de activare. RETIRE-PROVIZORIU rămâne permis pe E2.

---

## 11. Puncte deschise pentru COORDINATOR / DIRECTOR
1. Pinurile S5 (`51980672310`, `52003401235`) trebuie fixate în PR; în #1310 aceste run-uri sunt în lista de excluderi.
2. Sursa barelor H1 pentru S1 (tick-uri vs `shared/h1/source.json`) trebuie să fie aceeași ca în #1310; paritatea se reia dacă #1310 nu a rulat pe date reale.
3. Calea exactă a preînregistrării în `research/prereg/` depinde de PR-ul docs; spec-ul presupune `research/prereg/quant-r1-signal-discovery-prereg.md`.
4. Swap-ul semnat și H8 rămân `PENDING_BROKER_COLLECTION` până la D13.
5. Configurația înghețată `r1_signal_discovery_config.json` nu există încă; sha-ul ei se fixează la commit și se pinează în codul jobului.
