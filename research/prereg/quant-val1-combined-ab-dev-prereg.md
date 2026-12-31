# Preînregistrare A/B Dev combinat Val 1 (1A + 1B): A = main `c2fdf9ff` vs B = #1300 + #1299 (FĂRĂ RULARE)

**Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR · **Data:** 2026-12-29 (EET, UTC+2)
**Statut:** preînregistrare scrisă **înainte** de orice rulare. Zero `workflow_dispatch`, zero date atinse, zero commit/push/PR/merge. `OWNER_SUSPEND.lock` lipsește (verificat la start). `sealed/` neatins, `docs/OWNER_SPEC.md`, `src/Mxm.Replay`, `src/Mxm.Cloud` neatinse.
**Statut economic:** **UNDEMONSTRATED**. Autoritatea economică unică este Mxm.Core (C#), prin ieșirile native Wave2Eval. Orice citire Python e doar agregare reconciliată numeric cu Core (§7).
**Etichete:** **[DEM]** = demonstrat (citit din artefacte native sau cod, cu sha). **[IP]** = ipoteză sau predicție, nedemonstrată.

---

## 0. Rezumat

| Element | Valoare fixată |
|---|---|
| Brațe | **A** = `c2fdf9ff` (rularea existentă 51993046785, `revision.txt` = `c2fdf9ff…`). **B_on** = main după merge #1300 + #1299 (rebase), cu `remediationWave1bCalibratorConvergence = true`. **B_off** = același main post-merge, flag OFF (placebo/atribuire). |
| Configurații (perechi) | `UX`: UX_V2_C1on. `ED60`: V2_timeStopAdverseOnly (= ED60_V2_control). |
| Date | Dev `annual_2024_2025` (2024-10-01 → 2025-10-01). Fereastra eligibilă HARD21/RC-2: 2024-10-31 → 2025-10-01, **47 săptămâni** (2024-11-04 … 2025-09-22). `oos_rows_seen == 0` obligatoriu. |
| Metrica primară | ΔNET EUR = NET(B_on) − NET(A), ajustat pe cash-flow, cu identitatea NET = BRUT − spread − comision − slippage + swap. |
| Test | Bootstrap pe blocuri de **1 săptămână**, pereche (aceleași săptămâni pentru A și B), N = **10.000**, seed **20261224**. p unilateral. **Holm m = 2** (UX, ED60), α = **0,05**. |
| Prag economic | **δ = +30 EUR / an pe 300 EUR (10 %)**, derivat în §3. |
| Gate-uri dure | DD_B < 30 % continuu (envelope conservator); DD_B ≤ DD_A; `oos_rows_seen = 0`; mecanism Val 1B prezent; identitate cash-flow ≤ 0,01 EUR. |
| HARD21 | Numărul de săptămâni cu ≥ 21 cicluri, din 47. PASS doar la **47/47**. |
| Finanțabilitate 300 EUR | `recalc_fundability.py` (sha `347441202d52…6a52a82`). Azi: **13/38** (default), **24/38** (EXP-C1). 4 crypto: `PENDING_BROKER_COLLECTION`. |
| Predicția RC-2 | **„Val 1 nu poate atinge HARD21 cu NET > 0”** (calcul în §8). |

---

## 1. Surse fixate (sha256)

| Sursă | sha256 |
|---|---|
| `team/patches-wave1b-ab/0001-Wave-1B-A-B-Dev-profile-preregistered-not-run-remedi.patch` | `50b862ddadbfaf94c44359977911cb89797a2d579c9f9452e0ec8fc706b4eba1` |
| `team/quant-rc2-signal-magnitude-hard21.md` | `05569ee70605e539cda8b019a94c33829b328079b2a142d157c53da5d97fa26f` |
| `team/quant-broker-terms-51803212634/recalc_fundability.py` | `347441202d521d9e1e193ada5914dca63b9711fe34ec9ec345fcddd7a6e52a82` |
| `eval-51993046785/revision.txt` (= `c2fdf9ff99a96d11a3547022d03de2dcfe82bc22`) | `a8702cd77c494fc0fa6012e1bc1217390167ccb8f8c0e332cf6d837f902aa452` |
| `eval-51993046785/arms/UX_V2_C1on/native_summary.json` | `676704a930f7a8811a4567537544a90d371ebcf4083ae1bc5a54d28e2617a2a7` |
| `eval-51993046785/arms/V2_timeStopAdverseOnly/native_summary.json` | `902ec129e33f417f02c58e97e7b95975b86e5847d44204c02e6e0d3e23345ff3` |
| #1299 head | `329feaae86a853ea6b219221aa6ff92d3286ea03` (CI 52405295351 SUCCESS) |
| #1300 head (citit doar cu `git show` / `git diff`) | `747f421f71c8c536fce3ede2c5ad1b881c9afcd8`. Mesajul commit-ului: „WIP (OWNER SUSPEND t256u) … NU MERGE”. |

### 1.1 Valorile A [DEM], din Mxm.Core (rularea 51993046785 pe `c2fdf9ff`)

| Mărime | UX_V2_C1on | V2_timeStopAdverseOnly (ED60) |
|---|---:|---:|
| Cicluri închise | 151 | 141 |
| BRUT (grossMid) EUR | 65,6850 | 54,7035 |
| Spread EUR | 9,8163 | 10,0751 |
| Comision EUR | 3,0053 | 2,5928 |
| Slippage EUR | 5,2313 | 4,8591 |
| Costuri totale EUR | 18,0530 | 17,5270 |
| Swap EUR (semnat, + = credit) | +6,4014 | +6,5949 |
| **NET EUR** | **54,03349045968328** | **43,77137882845891** |
| Equity finală EUR | 354,0335 | 343,7714 |
| DD envelope conservator (`maxContinuousDrawdownFraction`) | 6,537 % | 6,916 % |
| DD simultan exact (`ddExactSimultaneousMax`) | 6,097 % | 6,873 % |
| Săptămâni ≥ 21 / 47 | **0** | **0** |
| Max cicluri pe săptămână / Σ cicluri în cele 47 de săptămâni | 17 / 145 | 17 / 137 |
| Luni pozitive | 6/12 | 7/12 |

- Identitatea cash-flow este verificată la cent: 65,6850 − 9,8163 − 3,0053 − 5,2313 + 6,4014 = 54,0335.
- Cifrele din brief (BRUT 65,69, costuri 18,05, swap +6,40, NET +54,03, DD 6,10 % / 6,54 %, HARD21 0/47) corespund cu Core. 6,10 % este DD-ul simultan exact, iar 6,54 % este envelope-ul conservator. Tabelul RC-2 §3.1 afișează costuri 18,06; e o diferență de rotunjire, iar valoarea exactă este 18,0530.
- Pentru A există per braț, sigilate în `eval-51993046785/sealed/`, fișierele `<arm>__cycles.csv.sealed` și `<arm>__equity_daily.csv.sealed`. Din ele se reconstruiesc NET-urile săptămânale ale lui A (§7), cu decriptare la evaluare conform regulii OWNER. Cheia nu se tipărește niciodată.

---

## 2. Brațe, cod și profilul de workflow

### 2.1 Definiții
- **A**: nu se rerulează. Codul `c2fdf9ff` nu mai poate rula în workflow-ul post-merge, așa că A = artefactele native ale rulării **51993046785** (revision `c2fdf9ff`), pinate prin sha-urile din §1. Reproducerea e verificată în §7 (PL-3).
- **B_on**: main după merge-ul #1300, apoi #1299 rebazat non-destructiv, cu `remediationWave1bCalibratorConvergence = true` și cele două configurații UX și ED60. n0 = 20, λ = 0,96, z = 0,25 **neschimbați**. Zero parametri noi, zero relaxări.
- **B_off**: același cod B, cu flag-ul OFF. Servește la placebo (PL-1) și la atribuire (1A = B_off − A; 1B = B_on − B_off).
- **Înghețare:** B se definește prin **sha-ul de merge final** al #1300 și #1299, nu prin `747f421f`. `747f421f` e marcat WIP / NU MERGE: mutanții T7 și finalizarea nu sunt făcute. Orice diferență între `747f421f` și merge-ul final se declară într-un amendament **înainte** de rulare, cu diff.

### 2.2 Ce aduce #1300 care contează aici [DEM, din `git diff c2fdf9ff 747f421f`]
- 33 de fișiere, +1055/−161. Autoritate Core unică pentru WCL efectiv (include comisionul și slippage-ul de ieșire), podeaua DD, comisionul minim, rotația APM (deducere unică) și bugetul APM (`ActiveManagementBudgetEur`), plus oracle T2.
- Wave2Eval: `Program.cs` (29 linii) și `ExpAbFlags.cs`. Cheia de telemetrie `sumWclBookEur_publicBase` devine `sumWclBookEur_effective`. Patch-ul A/B **nu** o citește (0 apariții). Cititorul Python `track_c_dev_exp_q1_attribution.py` nu o folosește nici el.
- #1300 **nu atinge** `research/track_c_dev_exp_q1_attribution.py`, `research/mxm_wave2_custody_eval.py` sau `.github/workflows/mxm-custody-evaluation-and-research.yml` (0 linii). Atinge `verify.yml`.
- #1300 atinge `src/Mxm.Replay` și `src/Mxm.Cloud`, deci schimbă și calea cBot/Replay. #1299 nu le atinge.

### 2.3 Alinierea patch-ului A/B salvat (sha `50b862dd…`) [DEM: `git apply --check` OK pe arborele `747f421f` și pe `329feaae`]
Patch-ul se aplică curat. Workflow-ul de custodie are 21 de input-uri, deci 22 cu patch-ul, sub limita de 25. Pentru designul combinat sunt totuși necesare **patru ajustări**. Le scriu aici; nu sunt implementate.
1. **P0 de reproducere.** `W1B_AB_CONTROL_REFERENCES` cere ca brațele de control să reproducă NET-ul `c2fdf9ff` (54,03349… și 43,77137…) la 1e-6 EUR. După #1300, controlul rulat în workflow este **B_off** (1A inclus), deci nu va reproduce A. Fără ajustare, profilul ar pica fail-closed (corect, dar inutil).
   - **Fix preînregistrat:** referința P0 devine (i) A reconstruit din `sealed` 51993046785, care trebuie să reproducă NET-ul stocat la 1e-6 (PL-3), și (ii) B_off, care trebuie să fie byte-identic cu baseline-ul post-#1300 justificat (PL-1).
2. **Contrastul primar.** În patch, contrastul primar e treatment − control în aceeași rulare, adică B_on − B_off (doar 1B). Contrastul combinat cerut aici e **B_on − A**.
   - **Fix:** contrastul primar devine B_on − A. B_on − B_off și B_off − A rămân contraste secundare, de atribuire.
3. **Blocurile de bootstrap.** Patch-ul folosește blocuri de 48 h, cu minimum 20. Aici se fixează **blocuri săptămânale** (§4).
4. **Gate-urile.** Se adaugă HARD21 X/47, finanțabilitatea (§6), reconcilierea (§7) și pragul δ (§3).

Aceste ajustări intră într-un PR separat din main, după ce #1300 și #1299 sunt în main. Acel PR trece prin audit intern înainte de orice dispatch.

---

## 3. Pragul economic δ (justificare)

**δ = +30 EUR pe fereastra Dev de 12 luni, la 300 EUR capital inițial (10 %/an).** Am fixat pragul ca maximul a trei limite [DEM, din artefacte native]:
1. **Factura anuală de costuri a brațului A:** 18,05 EUR (UX) și 17,53 EUR (ED60). O modificare care nu aduce cel puțin încă o factură de costuri nu schimbă calitativ economia brațului.
2. **Zgomotul de configurație pe aceleași date și semnale:** |NET(UX_V2_C1on) − NET(V5U)| = |54,03 − 25,34| = **28,69 EUR**. GBPUSD trece de la +17,2 la −14,7 doar prin sizing sau mapare. Un ΔNET sub ~29 EUR nu se poate distinge de remaparea fără conținut informațional.
3. **Rotunjirea în sus la 10 % din capital:** 30 EUR.

**Obiectivul OWNER**, un avantaj NET masiv și recurent, cere mult mai mult decât δ. δ este pragul **minim** sub care un efect nu contează economic, nu ținta. Un ΔNET ≥ δ nu implică atingerea HARD21 sau a recurenței (§8).

**Puterea, onest [IP, aritmetică pe datele A]:**
- Din NET-ul lunar al lui A (UX), σ_lună = 10,65 EUR, deci σ_săpt. ≈ 5,12 EUR.
- MDE-ul unilateral (α = 0,05, putere 80 %, 47 de săptămâni) pentru ΔNET depinde de corelația ρ dintre brațe pe săptămână: **123 EUR** (ρ = 0), **87** (0,5), **55** (0,8), **39** (0,9).
- Deci la ρ < 0,9 A/B-ul **nu are putere** să confirme statistic un efect de 30 EUR. Această limită e preînregistrată. Un rezultat nesemnificativ se citește ca „efect < MDE”, nu ca „efect zero demonstrat”.

---

## 4. Ipoteze, test și criteriu de decizie (toate fixate numeric)

### 4.1 Statistica
- **Bloc:** săptămâna ISO (luni 00:00 UTC). P&L-ul se atribuie săptămânii de **ieșire** a ciclului (realizat la exit), la fel ca `eligibleWeekRoundTrips` din Core.
- **Universul de blocuri:** toate săptămânile ferestrei Dev 2024-10-01 → 2025-10-01. Săptămânile fără cicluri intră cu 0, ca perechea să rămână completă. Minimum **40** de blocuri; sub 40 CI-ul e invalid și se aplică fail-closed. ΔNET pe întreaga fereastră este suma pe blocuri, egală cu ΔNET-ul nativ la ≤ 0,01 EUR.
- **Bootstrap pe perechi:** se extrag aceiași indici de săptămână pentru A și B, cu `N_BOOT = 10000` și `seed = 20261224` (= `SEED` din `track_c_dev_exp_q1_attribution.py`). Bootstrap iid pe blocuri săptămânale.
- **p unilateral:** p = (1 + #{D* ≤ 0}) / (N + 1).
- **Sensibilitate** (raportată, nu decide): blocuri de 2 săptămâni, plus 48 h ca în patch.

### 4.2 Familia primară: Holm m = 2, α = 0,05
Pentru fiecare pereche k ∈ {UX, ED60}:
- **H0_k:** ΔNET_k = NET(B_on,k) − NET(A,k) ≤ 0 EUR.
- **H1_k:** ΔNET_k ≥ δ = +30 EUR.
- **Holm step-down:** p ordonate față de pragurile 0,025, apoi 0,05. CI Bonferroni bilateral 97,5 % (α/m).

### 4.3 Ierarhie fixă (fiecare pas se evaluează doar dacă trec gate-urile §5)
1. **Gate-uri dure (§5).** Orice eșec înseamnă **VAL1_KILL** pentru perechea respectivă, indiferent de NET.
2. **Primar (Holm).** Verdictul se stabilește pe pereche:
   - **VAL1_ECON_SUPERIOR:** H0 respinsă după Holm **și** ΔNET̂ ≥ +30 EUR **și** limita inferioară a CI 97,5 % > 0 **și** PL-2 confirmă (§7).
   - **VAL1_NONINFERIOR_NO_EDGE:** H0 nerespinsă, dar limita inferioară a CI 97,5 % > −30 EUR. Val 1 se păstrează ca **reparație de corectitudine**; câștigul economic rămâne UNDEMONSTRATED.
   - **VAL1_ECON_HARMFUL:** limita superioară a CI 97,5 % < 0 **sau** ΔNET̂ ≤ −30 EUR.
   - **INCONCLUSIVE:** orice alt caz, de exemplu CI care cuprinde atât −30, cât și +30.
3. **HARD21** (determinist, fără test). Se raportează X_B/47 și X_A/47, unde X = numărul de săptămâni eligibile cu ≥ 21 cicluri eligibile HARD21 (Core: `eligibleWeeksMeetingHard21`).
   - **PASS OWNER** doar la X = 47/47.
   - Ca diagnostic se raportează test McNemar exact pe săptămâni pereche (B ≥ 21 și A < 21 față de invers); nu decide.
4. **Finanțabilitate** (determinist, §6).
5. **Recurență** (raportată): luni pozitive /12 și `positiveWeekRecurrence`. Ținta OWNER e ≥ 9/12; nu decide pentru A/B.

---

## 5. Gate-uri dure și kill-switch-uri (pe fiecare B_on și B_off)

| # | Condiție | Sursă Core |
|---|---|---|
| G1 | DD_B **< 30 %** continuu. Se folosește envelope-ul conservator `maxContinuousDrawdownFraction`. În plus `drawdownBreachEventsAtOrAbove30Pct = 0`, `ddInvariantViolations = 0`, `ddCertifiedBelow30Pct = true`. | native_summary |
| G2 | **DD_B ≤ DD_A**, pe envelope conservator, toleranță 0. Pragurile A: UX 0,0653704954968994, ED60 0,0691563888101643. | native_summary |
| G3 | `oos_rows_seen == 0`. Fereastra se termină la 2025-10-01. Nicio linie după finalul Dev. | report |
| G4 | **Mecanismul Val 1B e prezent în B_on:** `closesAligned > 0`, `clockAdvances == decisionsCalibrated > 0`, `idleDecayApplications > 0`, `calibratorTotalObserved == closes − vetoed`. Lipsa lui înseamnă KILL „mechanism absent”. Aceleași contoare sunt **0/absente** în B_off. | telemetria `wave1b` |
| G5 | **Exclusivitate fail-closed:** niciun flag incompatibil activ (regulile patch-ului). `OWNER_SPEC` neschimbat. Zero parametri noi. | profil |
| G6 | Identitatea cash-flow pe fiecare braț: `|NET − (BRUT − spread − comision − slippage + swap)| ≤ 0,01 EUR`. | native_summary |

**Notă de interpretare:** în brief e scris „DD_A <= DD_B < 30 %”. Citit literal, ar cere ca B să aibă DD mai **mare** decât A. Am preînregistrat interpretarea conservatoare și consistentă cu kill-switch-ul anterior („DD_B > control ⇒ KILL”): **DD_B ≤ DD_A și DD_B < 30 %**. Dacă DIRECTOR a vrut altceva, trebuie amendament **înainte** de rulare.

---

## 6. Finanțabilitate la 300 EUR

- **Regulile RC-2 §4**, exact cum sunt implementate în `recalc_fundability.py` (sha `347441…`):
  - **default:** M ≤ 105 EUR, WCL worst = N·(2,5 % + 5 %) ≤ 13,5 EUR, cost ≤ 35 bps;
  - **EXP-C1:** WCL_B = N·(clamp(1,35·σ1h·√8; 0,25 %; 2,5 %) + 5 %) ≤ 33,6 EUR, M ≤ 105 EUR, M ≤ 150 EUR, cost ≤ 35 bps.
- **Situația curentă [DEM, din 10/10 teste pe valorile RC-2]:** **13/38** default și **24/38** EXP-C1.
  - SOLUSD, XRPUSD, ADAUSD și DOGEUSD au statusul **`PENDING_BROKER_COLLECTION`**, cu referință la colectarea read-only a COORDINATOR-ului (run 51803212634).
  - Barele Dev crypto sigilate lipsă dau `PENDING_DEV_MARKET`.
- **Ce se raportează pentru B_on** (ambele perechi rulează cu C1on, deci se aplică regula **EXP-C1**):
  - pentru fiecare simbol tranzacționat: cicluri, BRUT, costuri, swap, NET și verdictul DA / NU / `PENDING_BROKER_COLLECTION`;
  - **NET_fundable** = NET pe simbolurile DA;
  - NET-ul simbolurilor NU sau PENDING, separat, **fără** să conteze ca trecere.
- **Gate:** zero cicluri pe simboluri NU. Ciclurile pe simboluri PENDING se marchează și se **recalculează din termenii reali** după colectarea COORDINATOR (`extract` + `recalc`), apoi X/38 și Y/38 se reemit în raport.

---

## 7. Placebo, controale negative și reconciliere

| Cod | Ce | Criteriu fixat | La eșec |
|---|---|---|---|
| **PL-1** | B_off byte-identic cu main-ul post-#1300 | `test_default_off_byte_identical_to_main` pe baseline-ul nou, justificat (rebase după #1300), în 3 moduri: identitate pe octeți. Pe Dev: rulările B_off au `calibrator` mode legacy, iar contoarele `wave1b` sunt 0. | Rularea e invalidă, fără verdict. |
| **PL-2** | Permutare de etichete pe săptămâni (sign-flip pe ΔNET_w pereche) | 10.000 de permutări, seed **20261225**. Dacă bootstrap-ul respinge H0, dar p_perm > 0,10, rezultatul e **FRAGILE** și nu se poate emite VAL1_ECON_SUPERIOR. | Verdictul se degradează. |
| **PL-3** | Control negativ A vs A (reproducere) | A reconstruit din `sealed/<arm>__cycles.csv` 51993046785: Σ NET săptămânal = NET stocat la **≤ 1e-6 EUR**; ultima equity din `equity_daily` = 300 + NET la ≤ 0,01 EUR; Σ cicluri în cele 47 de săptămâni = 145 (UX) și 137 (ED60); ΔNET(A − A) = 0, iar p bootstrap = 1. | Analiza e invalidă. |
| **PL-4** | Simetrie | Inversarea etichetelor A ↔ B dă p' = 1 − p ± 1/(N + 1). | Se raportează un bug de agregare. |
| **R-1** | Reconciliere Python ↔ Mxm.Core | Orice sumă Python (săptămânală sau pe simbol) = câmpurile native la ≤ 1e-6 EUR. Diferențele se declară explicit. Fără reconciliere nu există verdict (regula Mxm.Core). | Fără verdict. |
| **R-2** | Reconciliere Core ↔ Replay | Pe secvența de fill-uri executate a lui B_on: `|NET_Replay − NET_Core| ≤ 0,01 EUR` pe braț și ≤ 0,01 EUR pe fiecare ciclu. **Limită TRUTH MODE:** Replay **nu** folosește calibratorul (verificat pe #1299), deci nu poate reproduce deciziile B, doar contabilitatea fill-urilor date. Dacă Replay nu poate ingera secvența, statusul este `REPLAY_PARITY_NOT_APPLICABLE_DECISION_PATH`, raportat ca **neverificat**, nu ca trecut. | Status explicit. |
| **R-3** | Verificare de simultaneitate falsă | Paritatea nu este adevăr monetar (mandat OWNER: „Core–Replay–Cloud parity is not inferred from component checks”). OHLC nu certifică simultaneitatea extremelor. Gate-ul DD folosește **numai** envelope-ul conservator, iar DD-ul „simultan exact” e doar raportat. Invariant: `ddExactSimultaneousMax ≤ maxContinuousDrawdownFraction` (A: 0,0610 ≤ 0,0654 și 0,0687 ≤ 0,0692). O inversare înseamnă bug și **fără verdict**. Niciun NET sau DD nu se agregă presupunând că extremele intrabar ale pozițiilor concurente au fost simultane. | Fără verdict. |

---

## 8. Predicția RC-2, scrisă ÎNAINTE de rulare [IP]

### 8.1 Premise [DEM]
- **Cadența A:** 145 (UX) și 137 (ED60) cicluri în 47 de săptămâni, adică ≈ 3,1/săptămână. Maximum **17**/săptămână, **0/47** săptămâni ≥ 21. 22 din 47 de săptămâni UX au ≤ 1 ciclu.
- **Ce blochează calibratorul** (auditul §1.2, ED60_V2_control): 1.295 de episoade, cu NET shadow mediu **−5,24 bps** și rată > 0 de 47,7 %. Toate cele 5 brațe ED60 au medie negativă (−0,61 … −10,78 bps). Media tuturor episoadelor B mature din UX este **−3,90 bps**, cu 47,0 % pozitive. Conversie din audit: −5,24 bps ≈ −0,52 EUR pe oportunitate FX min-lot, adică ≈ 0,10 EUR/bps.
- **Structura NET-ului A (UX):** reducerile parțiale aduc +40,95 EUR, iar ieșirile complete +13,08. Buzunarul B2 FX-major H24 face +55,87 EUR din 28 de poziții (nov. 2024 – feb. 2025).
- **Magnitudinea B2** e degenerată: SLB ≡ 0,125. Deci calibratorul nu poate selecta tranzacții, cel mult bucket-uri (RC-2 §2.2).

### 8.2 Calculul „Val 1 nu poate atinge HARD21 cu NET > 0”
1. HARD21 pe toate cele 47 de săptămâni cere ≥ 21 × 47 = **987** cicluri eligibile, cu minimum 21 în **fiecare** săptămână. A are 145, adică un deficit de **842** cicluri (×6,8). Săptămâna maximă (17) e sub 21.
2. Val 1 **nu adaugă semnal**. 1B schimbă doar shrink-ul (c în loc de c²), alinierea regimului, decay-ul și feed-ul. 1A schimbă doar contabilitatea WCL/APM. Ciclurile suplimentare pot veni doar din oportunități azi refuzate. Media lor măsurată e negativă: −3,90 … −5,24 bps NET.
3. Chiar dacă B ar admite **toate** cele 842 de cicluri lipsă din acest set, NET-ul așteptat ar fi:
   - **ΔNET ≈ −842 × (0,39 … 0,52) EUR ≈ −330 … −440 EUR**;
   - **NET_B ≈ 54 − 330 … 440 < 0**, adică o pierdere mai mare decât capitalul de 300 EUR, deci G1 (DD < 30 %) ar fi încălcat cu mult înainte.
4. Pe orizontul dominant H24, capacitatea face HARD21 posibil doar cu ocupare φ ≥ 0,52 (RC-2 §6). Ocuparea observată e φ ≈ 0,08. La H4–H8, unde cadența ar fi posibilă, IC_req (0,036–0,13) depășește IC-ul realizat (≈ 0 sau negativ).
5. **Direcția efectului 1B asupra cadenței:** un calibrator care converge corect învață media bucket-ului B2 ≈ −4 bps, deci **reduce** admiterile, nu le crește. Efectul 1A (WCL efectiv ≥ WCL public, cu comision și slippage incluse) reduce sau păstrează capacitatea.

**Concluzie [IP]: Val 1 nu poate atinge HARD21 cu NET > 0, indiferent de rezultatul A/B.** A/B-ul poate decide doar dacă Val 1 e economic neutru, benefic sau dăunător pe NET, nu dacă atinge HARD21.

### 8.3 Predicții numerice fixate (pe pereche, B_on vs A)

| Mărime | Predicție UX | Predicție ED60 |
|---|---|---|
| Săptămâni ≥ 21 / 47 | **0** (interval 0–1) | **0** (0–1) |
| Cicluri eligibile în cele 47 de săptămâni | 100–160 (A: 145) | 95–150 (A: 137) |
| Max cicluri pe săptămână | ≤ 20 | ≤ 20 |
| ΔNET EUR | **−30 … +15**, central ≈ −5 | −30 … +15, central ≈ −5 |
| NET_B EUR | +24 … +69 | +14 … +59 |
| DD_B (envelope) | 5 % … 11 %, < 30 % | 5 % … 11 % |
| Verdict primar așteptat | VAL1_NONINFERIOR_NO_EDGE sau INCONCLUSIVE | idem |
| Contoare B_on − B_off (1B) | admiteri B2 ↓ sau egale | admiteri B2 ↓ sau egale |

### 8.4 Ce ar falsifica predicția (fixat)
- **F-HARD (falsificare puternică):** B_on are **47/47** săptămâni ≥ 21 **și** NET_B > 0 **și** G1–G6 trec, pe oricare pereche. Atunci predicția „Val 1 nu poate atinge HARD21 cu NET > 0” e **falsă**.
- **F-MECH (falsifică modelul de mecanism):** B_on are ≥ **10/47** săptămâni ≥ 21 **sau** ≥ **400** de cicluri eligibile, cu NET_B > 0. Asta ar arăta că setul refuzat nu e în medie pierzător, adică premisa 8.1 e greșită.
- **F-VALUE (falsifică valoarea ≈ 0 EUR a calibratorului):** VAL1_ECON_SUPERIOR pe oricare pereche (ΔNET̂ ≥ +30, Holm), confirmat de PL-2. Sau ΔNET(B_on − B_off) ≥ +30 cu limita inferioară a CI 97,5 % > 0.
- **F-DIR (falsifică direcția cadenței):** B_on are cu ≥ 20 % **mai multe** cicluri decât B_off pe aceeași pereche.

Dacă apare oricare F-*, RC-2 se redeschide integral. Rezultatul se tratează ca descoperire de verificat pe un segment disjunct, nu ca edge.

---

## 9. Raportare obligatorie (per braț A, B_off, B_on × UX, ED60)
- **BRUT**; spread, comision și slippage, fiecare separat; **swap semnat**; **NET**; equity finală și equity la sfârșit de lună.
- DD envelope și DD simultan exact.
- Săptămâni ≥ 21 / 47, cicluri pe săptămână (min, mediană, max) și luni pozitive / 12.
- NET_fundable și NET pe simboluri NU sau `PENDING_BROKER_COLLECTION`.
- ΔNET (B_on − A, B_off − A, B_on − B_off) cu CI 95 %, CI 97,5 % (Bonferroni), p bootstrap, p Holm și p_perm.
- PL-1..4, R-1..3 și contoarele `wave1b`.
- **Statut economic:** rămâne UNDEMONSTRATED dacă nu se obține VAL1_ECON_SUPERIOR **și** HARD21 47/47 **și** recurență ≥ 9/12. Conform §8, mă aștept să rămână UNDEMONSTRATED.

---

## 10. Dependențe rămase (înainte de orice rulare)
1. **#1300:** head-ul `747f421f` e WIP („NU MERGE”, mutanți T7 nefăcuți). Trebuie finalizat, auditat și făcut merge în main. B se îngheață la sha-ul final, iar orice diferență se declară în amendament.
2. **#1299:** rebase non-destructiv pe main-ul post-#1300. Apoi baseline nou, justificat, pentru `test_default_off_byte_identical_to_main`, și re-verificarea golden-ului legacy, a lint-ului și a celor 11 mutanți. CI verde. Apoi merge.
3. **Profilul de workflow:** un PR separat din main, care aplică patch-ul `50b862dd…` plus cele 4 ajustări din §2.3 (P0 pe A sigilat și B_off, contrast primar B_on − A, blocuri săptămânale cu N = 10.000 și seed 20261224, gate-uri HARD21, finanțabilitate și reconciliere). Trece prin audit intern. Abia apoi dispatch, autorizat de DIRECTOR.
4. **Termenii broker:** colectarea read-only COORDINATOR (51803212634), `extract` + `recalc`, X/38 și Y/38 din termenii reali. Până atunci crypto rămâne `PENDING_BROKER_COLLECTION`.
5. **Datele A sigilate:** decriptarea la evaluare a `eval-51993046785/sealed/{UX_V2_C1on,V2_timeStopAdverseOnly}__cycles.csv.sealed` și `__equity_daily.csv.sealed`, conform regulii OWNER. Cheia nu se tipărește.
6. **R-2:** trebuie verificat dacă `Mxm.Replay` poate ingera secvența de fill-uri a unui braț Wave2Eval. Altfel statusul rămâne `REPLAY_PARITY_NOT_APPLICABLE_DECISION_PATH`.
7. **Sursa „OWNER_PRINCIPLES”:** în repo, la `c2fdf9ff` și `747f421f`, nu există un fișier cu acest nume. Principiul „paritatea nu este adevăr monetar” e ancorat în `docs/OWNER_MATHEMATICAL_ECONOMIC_ATTRIBUTION_MANDATE_20261206.md:15` și în regula M5-W2b despre simultaneitatea OHLC.

**Stare:** 0 rulări, 0 dispatch, 0 commit/push/PR/merge, 0 modificări de cod. Statut economic: **UNDEMONSTRATED**.


---

## AMENDAMENT A1 (2026-12-29, ~09:35 EET), înainte de orice rulare

**Statut:** v1 (sha256 `baddba1066b05a0bec610c089166ddd2c30020c6fcfa6dfe4ea8a6d93733890a`) rămâne **prefix neschimbat** al acestui fișier. Copia separată e în `team/quant-val1-combined-ab-dev-prereg.v1-baddba10.md`, cu același sha. A1 e cerut de MXM DIRECTOR și e scris fără nicio rulare, niciun dispatch și nicio dată atinsă. Unde A1 contrazice v1, prevalează A1. Restul v1 rămâne neschimbat.

### A1.0 Corecție TRUTH MODE privind notația DD (corectează nota de interpretare din v1 §5)
- **„DD_A ≤ DD_B < 30 %” NU este o formulare OWNER.** `docs/OWNER_SPEC.md` (origin/main, blob `2306b83383c559279b079d126e54dcf8478a2020`) și celelalte `docs/OWNER_*` nu conțin nici „DD_A”, nici „DD_B”. Cerința OWNER e `docs/OWNER_SPEC.md:11`: „Maximum portfolio drawdown is 30% including floating equity and costs.”
- **În notația MXM, DD_A și DD_B NU sunt brațe A/B.** Sunt cele două căi ale certificatorului DD dual (Track A PR-A1, #1266, 2026-12-20):
  - **DD_A** = DD exact-simultan, adică calea de închidere care poartă peak-ul (`trackAPrA1.ddExactSimultaneousMax`);
  - **DD_B** = envelope-ul conservator adverse BID/ASK (`maxContinuousDrawdownFraction` = `ddConservativeEnvelopeMax`).
  - `DD_A ≤ DD_B` este un **invariant** al certificatorului. `< 30 %` este limita OWNER aplicată pe DD_B.
  - Surse: `research/mxm_wave2_custody_eval.py:3405, 3469` și `research/track_b_dev_ablation_h2_h3.py:17, 965, 1953` pe origin/main; `/workspace/mxm-work/track-a-architectural-remediation-plan-2026-12-20.md:166`.
- **Formularea de poartă „DD_A <= DD_B < 30%” e o notație QUANT** (P2 din gate-urile EXP-AB + EXP-C1 / Pista A, 2026-12-25):
  - `team/expabc1-pr-body.md:26`, `team/quant-exp-ab-c1-combined-pr.md:47`;
  - pe main în `research/track_c_dev_exp_q1_attribution.py:3275` (#1294);
  - o variantă mai veche, cu 25 %, în `/workspace/mxm-work/exp-c4-pivot-design-2026-12-21.md:101`.
- **Ce a greșit v1:** nota din v1 §5 („citit literal, ar cere ca B să aibă DD mai mare decât A”) a citit DD_A/DD_B drept brațe. E o **interpretare greșită a notației**: citirea corectă e „invariant exact ≤ envelope, iar envelope < 30 %”. Conținutul invariantului era deja preînregistrat în v1, ca R-3 (`ddExactSimultaneousMax ≤ maxContinuousDrawdownFraction`) și ca G1.
- **Notație folosită de aici înainte,** ca să evit coliziunea: `DDenv(X)` și `DDexact(X)` pentru brațul X ∈ {A, B_off, B_on}.

### A1.1 Gate-uri DD (înlocuiesc G2 din v1 §5 și rândul „Gate-uri dure” din v1 §0)
| # | Tip | Condiție fixată | La eșec |
|---|---|---|---|
| **G1** (neschimbat, explicitat) | **OWNER, dur** | `DDenv(X) < 0,30` continuu, pe envelope-ul conservator, pentru X ∈ {B_off, B_on}. În plus: `drawdownBreachEventsAtOrAbove30Pct = 0`, `ddInvariantViolations = 0`, `ddCertifiedBelow30Pct = true`, invariantul `DDexact(X) ≤ DDenv(X)`. | VAL1_KILL (pereche) |
| **G2′** (înlocuiește G2 „DD_B ≤ DD_A”) | **Echipă, non-inferioritate** | `DDenv(X) ≤ DDenv(A) + 0,010` (1,0 pp absolut). Praguri numerice: **UX ≤ 0,0753704954968994** (A = 0,0653704954968994); **ED60 ≤ 0,0791563888101643** (A = 0,0691563888101643). | VAL1_KILL (pereche) |
| **G2′-R** | **Raportare obligatorie** | Dacă `DDenv(X) > DDenv(A)`, se raportează explicit `DD_INCREASE_REPORTED`: DDenv(X), DDenv(A), Δ în pp cu 4 zecimale și EUR-ul absolut (`maxContinuousDrawdownAbsEur`). Același lucru pentru DDexact. Nu e kill dacă Δ ≤ +1,0 pp. | doar raport |

G3–G6 rămân neschimbate.

### A1.2 Unde se ajustează verdictele (exact)
1. **v1 §4.3 pasul 1:** neschimbat ca regulă („orice eșec G1–G6 ⇒ VAL1_KILL”). G2 se citește de acum ca G2′.
2. **v1 §4.3 pasul 2:** definițiile VAL1_ECON_SUPERIOR, VAL1_NONINFERIOR_NO_EDGE, VAL1_ECON_HARMFUL și INCONCLUSIVE rămân neschimbate. **Se adaugă un sufix obligatoriu:** dacă `DDenv(B_on) > DDenv(A)` (0 < Δ ≤ 1,0 pp), verdictul se emite ca `<VERDICT>+DD_INCREASE(<Δ pp>)`. Exemplu: `VAL1_NONINFERIOR_NO_EDGE+DD_INCREASE(+0,42 pp)`. VAL1_ECON_SUPERIOR **nu** se degradează din cauza unui Δ ≤ 1 pp, dar sufixul e obligatoriu.
3. **v1 §2.3 ajustarea 4 (profilul de workflow):** kill-switch-ul moștenit din patch-ul `50b862dd…` („DD_B above its control”) devine G2′ (+1,0 pp față de A). Se adaugă și raportul G2′-R. Asta intră în PR-ul separat de profil, la dependența 3 din v1 §10.
4. **v1 §8.3 (predicția):** rămâne **neschimbată**, pentru că e fixată înainte de rulare. Observație A1: intervalul prezis pentru DD_B (5–11 %) depășește pragul G2′ (UX 7,54 %, ED60 7,92 %). Deci predicția admite o probabilitate nenulă de VAL1_KILL pe G2′. Nu e o nouă predicție, doar o consecință aritmetică.
5. **v1 §9:** raportarea include G2′-R pentru B_off și B_on, față de A.

Restul v1 rămâne neschimbat: brațe, date, metrica primară, δ = +30 EUR, bootstrap săptămânal N = 10.000 / seed 20261224, Holm m = 2, HARD21 47/47, finanțabilitate, PL-1..4, R-1..3, predicția RC-2, falsificatori și dependențe.


---

## AMENDAMENT A2 (2026-12-29, ~10:30 EET), înainte de orice rulare: F7 devine precondiție blocantă a A/B-ului

**Statut:** prefixul v1+A1 (sha256 `2d85b1c470a2d43f7aac23114cdd0db2f69f41fa93c00cdde4799a6ffe4ccb08`) rămâne **neschimbat**. Copia separată e în `team/quant-val1-combined-ab-dev-prereg.v2-2d85b1c4.md`, cu același sha. A2 vine din decizia MXM DIRECTOR pe re-auditul `team/internal-audit-pr1299-329feaae.md` (sha256 `1a7e61ce38e477bb1080b80a1df619383f2fcc568581b3c0a9b5868887727465`, §5 și §8.4). Fără rulare, dispatch sau date.

### A2.0 Motiv [DEM: simulare sintetică a auditorului, Core real]
- **Ce presupune Kish:** `nK = W²/ΣW²` tratează observațiile ca independente.
- **De unde vine corelația:** clustere de m observații corelate (ρ) din aceeași celulă familie × timeframe × regim:
  - poziții concurente pe simboluri diferite din aceeași familie;
  - suprapunerea observațiilor reale cu cele D2.
- **Efectul pe nK:** e supraestimat cu factorul DEFF ≈ 1 + (m−1)ρ.
- **Impact sintetic** la m = 8, ρ = 0,9:
  - rata de admitere falsă pentru o celulă cu μ = −5 bps crește de la 2,3 % la 21,6 % (×9,5);
  - Val 1B dublează aproximativ expunerea față de legacy (17,5 % → 21,6 %; 14,5 % → 28,8 %).
- **Concluzie:** F7 nu blochează merge-ul #1299 (flag default OFF, byte-identic). **Blochează însă orice A/B Dev și orice citire economică a brațului B_on.**

### A2.1 Ce trebuie să conțină PR-ul profilului A/B (v1 §2.3 / §10 dependența 3). A/B-ul NU rulează fără TOATE trei
| # | Cerință | Criteriu de acceptare fixat (verificat în CI și în auditul intern al PR-ului de profil) |
|---|---|---|
| **F7-1** | **Telemetria clusterelor** din aceeași celulă (poziții concurente). Decision-neutral, raportată per celulă (familie × timeframe × regim). | Per celulă: numărul de observații, numărul de clustere, distribuția m (min / mediană / max), ρ empiric intra-cluster (ANOVA pe clustere cu ≥ 2 observații) și **DEFF estimat** = 1 + (m̄−1)ρ̂. **Cluster** = observații ale aceleiași celule cu intervale de deținere [intrare, închidere] suprapuse (componente conexe ale grafului de suprapunere). Observațiile D2 intră în cluster dacă intervalul lor se suprapune cu al unei poziții reale. Fixture sintetic cu clustere cunoscute: m și ρ̂ reproduse în toleranța declarată în PR. Martor OFF: byte-identic. |
| **F7-2** | **Kish n_eff pe clustere.** Un cluster intră în calibrator ca **o singură unitate EWMA**, cu media clusterului. Ponderea W din `c = W/(n0+W)` și `nK` se calculează pe clustere, nu pe observații. | Oracle cu formulă închisă: pentru m observații identice în același cluster, W și nK egale cu cele ale unei singure observații. Pentru clustere disjuncte, identitate cu Kish actual. Mutanți: (a) agregarea scoasă, (b) nK calculat pe observații, (c) W calculat pe observații. Toți trebuie uciși. n0 = 20, λ = 0,96, z = 0,25 neschimbate. **Zero parametri numerici noi:** regula de cluster e pur temporală, fără prag. |
| **F7-3** | **Regula de interacțiune D2 + Val 1B.** | Implicit: **fail-closed**. Configurația cu `remediationWave1bCalibratorConvergence` și feed-ul D2 activ simultan e **respinsă** (`Wave2Failure`, ieșire ≠ 0), dacă F7-2 nu e activ. Cu F7-2 activ, observațiile D2 intră doar prin agregarea pe clustere, iar regula e documentată și testată: o observație D2 suprapusă cu o poziție reală din aceeași celulă nu adaugă o unitate EWMA separată. Test de exclusivitate în profil, după modelul G5. |

### A2.2 Efect asupra v1/A1
1. **Gate nou G7 (dur, înaintea oricărei rulări):** F7-1, F7-2 și F7-3 sunt implementate, testate în CI și acceptate la auditul intern al PR-ului de profil. Lipsa oricăruia înseamnă **fără dispatch**. G1–G6 și G2′ rămân neschimbate.
2. **Brațul B_on** din v1 §2.1 se definește cu Kish pe clustere activ (F7-2). Asta e o schimbare de cod față de #1299 și se îngheață prin sha-ul PR-ului de profil. **Nu e un parametru nou.** v1 §2.1 („zero parametri noi”) rămâne adevărat.
3. **Raportare suplimentară (v1 §9):** telemetria F7-1 per celulă pentru B_on, plus diferența de admiteri între nK pe observații (diagnostic, decision-neutral) și nK pe clustere.
4. **Predicția RC-2 (v1 §8)** rămâne **neschimbată**. F7-2 poate doar să reducă admiterile false în celulele corelate, deci direcția prezisă (cadență B2 în scădere sau egală, ΔNET ≈ 0) se păstrează.
5. **Ordine:** implementarea F7-1..3 vine în PR-ul separat de profil, din main, **după** merge-urile #1300 și #1299. Nu se implementează în #1299.
