# R2 — Mecanismul minim de risc derivat din constrângerile OWNER și ablația regulilor interne Core (PREÎNREGISTRARE)

**Autor:** MXM QUANT RESEARCHER · **Către:** MXM DIRECTOR · **Scris și înghețat:** 2026-12-31, ~23:15–23:25 EET (ora exactă și sha256 în manifest)
**Mandat:** decizia DIRECTOR din 2026-12-31 23:00 EET (OWNER confirmă că NU a impus regulile interne de risc din Core); τ = 1% plafon FIX (DIRECTOR 22:57).
**Statut economic: UNDEMONSTRATED.** Tot ce urmează e PROXY/sintetic și nu dă un verdict economic.
**Reguli respectate la scriere:** `OWNER_SUSPEND.lock` absent (verificat la 23:13 EET). Repo citit read-only: `main` = `032b95c091821a1cef0c2d2febaa8bd4f7be4ec5` (Core extras cu `git archive` în `r2-risk/core-src-032b95c0/`). Fără commit, push, PR, workflow, mesaje, LIVE/DEMO/Cloud. Fără build .NET. **Nicio simulare pe ținte înainte de înghețare.** Singurele calcule făcute înainte de înghețare sunt aritmetică deterministă pe intrări (agregatele PROXY), pentru parametrii formulelor și predicția analitică de la t = 0 (§3.3); fișier `r2-risk/r2_params_exante.json`. Nimic după 2025-10-01 (`oos_rows_used = 0`).

---

## 0. Pe scurt

- **Întrebarea:** blocajul (lockout-ul) mare din R0 vine în mare parte din cele 4 reguli interne Core (podeaua 0,72·Peak, plafonul de factor 0,40, rezerva fixă de gap pe clasă, ReserveBelowMinimum) sau din limita OWNER?
- **Design:** 11 brațe primare pe simulatorul reconciliat cu Mxm.Core: PĂSTREZ (Core), 4 reguli × {ELIMIN, ÎNLOCUIESC} one-at-a-time, „toate eliminate + mecanism minim” (MM) și „toate eliminate, fără înlocuire” (ALL-ELIM). Plus 7 brațe secundare, exploratorii, prespecificate (frontiera Kelly R5 și leave-one-out din MM).
- **MM** e derivat analitic din DD < 30% și τ ≤ 1%. Fiecare parametru vine dintr-o formulă (§4), cu valorile fixate în manifest înainte de orice rulare.
- **Predicție ex-ante (TRUTH MODE, §3):** la lot ×1 și IC 0,04, blocajul e cauzat de frontiera Kelly (granularitate), care NU e printre cele 4 reguli. Eliminarea podelei 0,72 mărește camera de la 84 la 90 EUR, dar uF maxim urcă doar de la 0,893 la 0,957 loturi, tot sub 1. Deci la celula de referință a R0 prezic **RESPINGEREA** ipotezei. Rezultatul negativ se raportează.
- **MM e ADMIS doar dacă** limita superioară Wilson 95% a P(DD ≥ 30% în 12 luni) ≤ 1% sub STRESS, în fiecare punct din grila τ. Altfel e NEADMIS, oricât NET ar avea.

---

## 1. Constrângerile OWNER (singurele) și ce nu e OWNER

**OWNER (exact, fără relaxare):**
- O1: DD global strict < 30%, continuu, inclusiv flotant: `E_t > 0,70·Peak_t` la orice marcaj (`docs/OWNER_SPEC.md:11`).
- O2: τ = P(max DD ≥ 30% în 12 luni, sub stres) ≤ 1%, plafon FIX. Dinamic e doar multiplicatorul de rezervă WCL m*, din coada estimată ξ.
- O3: HARD21: ≥ 21 de cicluri închise în fiecare din cele 47 de săptămâni eligibile.
- O4: 300 EUR, fără reset. O5: costuri autentice, NET = BRUT − spread − comision − slippage + swap. O6: fără martingale și fără time-exit universal.

**Nu sunt OWNER (deci fără validitate presupusă, conform mandatului):** cele 4 reguli de mai jos (R1–R4), plus alți parametri interni pe care R2 îi ține constanți și îi declară (§2.2).

---

## 2. Inventarul regulilor (Core @032b95c0, read-only)

Fișierul principal: `src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs` (sha256 `a0065989…`; identic cu efcc1a0c, autoritatea reconcilierii; verificat cu `git diff --quiet`, la fel breaker-ul și `CashFlowAdjustedPeakEngine.cs`).

### 2.1 Cele 4 reguli ablate

| # | Regula | Unde (fișier:linie) | Semantica | Parametri |
|---|---|---|---|---|
| **R1** | Podeaua de admitere 0,72·Peak (= 0,70 + 0,02 marjă) | `NativeContinuousRiskAllocator.cs:384` (`FloorFraction = 0.70m`), `:385` (`SafetyBufferFraction = 0.02m`), `:387` (`AdmissionFloorFraction`), `:429` (`FloorEur`), `:448` (`AdmissionFloorEur`), `:454–459` (`AdmissionRiskHeadroomEur`); folosită la admitere `:728, :760–762, :775, :795`, în frontiera Kelly prin `room` `:772`, în FloorGuard `:820, :864–868`. Alte consumatoare: `CleanSlateFillRevalidator.cs:198`, `CausalUnitEconomicsGovernance.cs:82`, `CashFlowAdjustedPeakEngine.cs:287`, `ActiveManagementBudgetEur` `:539–561`; Replay apelează FloorGuard la `src/Mxm.Replay/CleanSlateReplayRunner.cs:696, :751` | Admitere doar dacă `E − ΣWCL − WCL_nou ≥ 0,72·Peak`. FloorGuard închide poziții (întâi cele cu rezervă lipsă, apoi cele cu WCL maxim) până când `E − ΣWCL ≥ 0,72·Peak`. `room = E − 0,72·Peak` intră în `k = ln20/(2·room)` și în plafonul de factor | 0,70 (limita OWNER, `:441` doar măsurare) + 0,02 (marjă internă) |
| **R2** | Plafonul de factor 0,40 | `:388` (`FactorCapFraction = 0.40m`), `:749` (WCL pe factor), `:776` (`uFactor`), `:784` (`REJECT_FACTOR_CAP`), `:795` (invariant la rotunjire); la fill `CleanSlateFillRevalidator.cs:237` | WCL-ul cumulat al pozițiilor din același factor ≤ 0,40·room | 0,40 |
| **R3** | Rezerva fixă de gap pe clasă | `ContinuousRiskConfig`: `:270` (`DefaultMinGapReserveFraction = 0.001m`), `:272–279` (FX 0,020; metal 0,030; indici 0,025; crypto 0,050; acțiuni 0,030; energie 0,030; necunoscut 0,030), `:256–264` (proprietăți), `:300–321` (Validate „never weaker”), `:348–364` (`AssetClassGapFloor`), `:371–376` (`EffectiveGapFraction = max(declarat, floor)`), `:478–485, :488–498` (WCL). Echivalent Wave2Eval: `CleanSlateCausalGapReserve.cs:34–49` | Partea de gap din WCL = `u·P·cv·max(q99 declarat, floor clasă)`. Un q99 EVT poate doar crește rezerva | floor-urile pe clasă de mai sus |
| **R4** | ReserveBelowMinimum | `:587` (`MinAdverseSlippageFractionOfStopDistance = 0.001m`), `:268` (`DefaultMinAdverseSlippageFractionOfPrice = 0.00002m`), `:613–627` (regula), apelată la `:655` (FloorGuard: închidere obligatorie, prin `TryWorstCaseLossForGuard` `:643–665`), `:724–725` (candidat respins), `:741–743` (o poziție din carte cu rezervă lipsă blochează orice admitere) | Rezerva de slippage trebuie să fie ≥ `max(2e-5·ref, 0,001·|ref − stop|)`, iar gap-ul (dacă CanCrossClose) ≥ 0,001. Distanța e cea **curentă**: când prețul urcă, distanța crește și poziția profitabilă devine „rezervă lipsă” și e închisă forțat (constatarea C1 din reconciliere) | 0,001; 2e-5; 0,001 |

### 2.2 Parametri interni ținuți constanți în R2 (declarați, neablați)

| Parametru | Unde | Motiv |
|---|---|---|
| **R5: frontiera Kelly** `FrontierShrink = 0,8`, `Ln20` (α = 5%) | `:390, :392, :772–773, :782` | Nu e pe lista DIRECTOR, dar e cauza blocajului la ×1/IC 0,04 (§3). Ablat **doar** în familia secundară (§5.2), ca DIRECTOR să poată decide |
| Plafonul de marjă 0,50·E | `:389, :465–469, :777–779, :785` | Legat de stop-out-ul brokerului; candidat pentru un R2b |
| Breaker-ul (8 săpt., HAC lag 4, prag −0,02) | `:93–97` și Replay L1143 | Neschimbat; divergența NET/equity vs NET/σ e cunoscută (C3) |
| MaxStopDistance 0,50; ReferencePriceDeviation 0,05 | `:585`, `:281` | Validări de geometrie, neactive în harness |
| `DynamicUniverseEligibilityEngine.MaxMarginFractionPerSymbol = 0.40` | `DynamicUniverseEligibilityEngine.cs:42` | Altă regulă (marjă pe simbol), nemodelată: CoreDriver ocolește gate-ul (spec τ §6) |

---

## 3. Fapte cunoscute ex-ante și predicția analitică (TRUTH MODE)

### 3.1 De unde vine „92%”
Cifra de 92,3% este P(blocaj ≤ 12 luni) la IC 0,04, lot minim ×1, din **R0-v1** (`quant-r0-feasibility-frontier.md` §1.3, sha `d4ad5c19…`). Acel Monte Carlo **nu era reconciliat** cu Core: pragul de blocaj `0,28 − 2,5·WCL_min/P` era citit din cod, nu simulat. Pe simulatorul reconciliat (`quant-r0v2-core-reconciliation.md`, sha `78473362…`, §5), la ×1 și IC 0,04 blocajul e **1,000** (D1 și MIX), iar cauza este `REJECT_GRANULARITY_FRONTIER` (uF < 1 lot minim pe toate celulele). La ×0,1 și ×0,01 cu IC 0,04 blocajul absorbant e 0,000.
**Consecință:** R2 testează ipoteza pe simulatorul reconciliat, nu pe modelul R0-v1. Cifra 92% nu se reproduce și nu e țintă.

### 3.2 Alte fapte publicate folosite
- Atribuirea din reconciliere (§6): fără FloorGuard, NET scade cu 14–83 EUR, pentru că C1 închide câștigătorii (take-profit implicit). Frontiera Kelly e pârghia dominantă pentru DD.
- Spec τ (`quant-core-tau-compliance-spec.md`, sha `41f52e71…`): Core e CONFORM τ la IC 0,04–0,08 în toate scenariile, NEDECIS în două puncte STRESS la IC 0,10 și ÎNCĂLCAT de la IC 0,15 (STRESS/TAIL). Deci brațul PĂSTREZ e deja NEADMIS global sub STRESS.

### 3.3 Predicție analitică la t = 0 (aritmetică pe intrări, fără simulare; `r2_params_exante.json`)
La t = 0, E = Peak = 300 și cartea e goală, deci admiterea depinde doar de frontieră: `uF/lot = 0,8·2·room·(0,798·IC·sd − c)/(ln20·N·sd²·10⁻⁴)/lot`. Cu room = 84 EUR (Core) față de 90 EUR (fără marja de 0,02):

| IC | H | lot | candidați | trec frontiera: PĂSTREZ (room 84) | R1-ELIMIN (room 90) | MM (room 90 + buget τ) |
|---|---|---|---|---|---|---|
| 0,04 | D1 | ×1 | 11 | **0** (uF max 0,893) | **0** (uF max 0,957) | **0** |
| 0,04 | MIX | ×1 | 19 | **0** | **0** | **0** |
| 0,04 | D1 / MIX | ×0,1 | 11 / 19 | 3 / 3 | 3 / 3 | 3 / 3 |
| 0,04 | D1 / MIX | ×0,01 | 11 / 19 | 9 / 14 | 9 / 14 | 9 / 14 |
| 0,06 | D1 / MIX | ×1 | 26 / 43 | 3 / 4 | 3 / 4 | 3 / 4 |
| 0,06 | D1 / MIX | ×0,1 | 26 / 43 | 13 / 18 | 14 / 19 | 14 / 19 |
| 0,08 | D1 / MIX | ×1 | 41 / 67 | 9 / 13 | 9 / 14 | 9 / 14 |
| 0,08 | D1 / MIX | ×0,1 | 41 / 67 | 31 / 47 | 32 / 52 | 32 / 52 |

**Predicții înregistrate (P1–P4):**
- **P1:** la ×1, IC 0,04 (celula R0), blocajul rămâne 1,000 în PĂSTREZ, în toate brațele R1–R4 și în MM, deci partea de blocaj explicată de regulile interne e ≈ 0. Ipoteza se **respinge** acolo. Doar R5-ELIMIN (fără frontieră, braț secundar) poate debloca.
- **P2:** pe ×0,1/×0,01, diferențele dintre brațe vin din dinamică (factor cap, granularitate WCL, închideri C1), nu de la t = 0. Efectul de blocaj absorbant e mic, pentru că Core are deja blocaj 0. Ipoteza e decisă acolo pe LK_opp (§8).
- **P3:** rezerva de gap din MM (q99 EVT pe eveniment, PROXY) e **mai mare** decât floor-ul de clasă pe 125 din 144 de celule. Deci MM va avea WCL mai mare și buget mai strâns decât Core la IC mare.
- **P4:** bugetul τ pentru un singur salt (§4.4) e încălcat de o singură poziție ×1 pe 102 din 144 de celule (cu R = 90 EUR), dar de niciuna la ×0,1 și ×0,01. Toate celulele care trec frontiera la ×1 trec și bugetul τ la t = 0. Deci MM nu adaugă blocaj la t = 0, dar poate limita rotația ulterioară la ×1.

Aceste predicții sunt ipoteze, nu rezultate. Se compară cu rularea și se raportează dacă au fost confirmate sau nu.

---

## 4. Mecanismul minim (MM): derivare și formule

**Principiu:** DD < 30% e garantat determinist dacă, la orice moment, pierderea maximă a cărții când toate pozițiile își ating stopul (plus slippage, costuri de închidere și rezervă de gap) lasă equity peste 0,70·Peak. DD poate fi depășit doar de evenimente pe care rezervele nu le acoperă: (A) un gap individual care trece de toată camera, (B) un șoc comun în care multe gap-uri moderate se adună, (C) mișcarea pieței între declanșarea opririi globale și execuție. MM acoperă fiecare canal cu o singură regulă derivată din τ. Nimic altceva.

**Bugetul τ (O2):** τ = 0,01. Ca verdictul Wilson pe 4000 de căi să poată trece cu probabilitate ≥ 95% (k ≤ 27 căi cu DD ≥ 30%), τ-ul adevărat trebuie să fie ≤ τ_design = **0,004980** (cuantila binomială: P(Bin(4000, p) ≤ 27) ≥ 0,95). Îl împart egal pe cele două canale analitice: **τ_A = τ_lag = 0,002490**. Canalul (B) e acoperit de rezerva WCL prin legea numerelor mari (fără buget separat, vezi 4.3). Anul are T = 52·30 = **1560** de pași H4 sintetici, deci bugetul pe pas este **h* = τ_A/T = 1,5960·10⁻⁶**.

### 4.1 Limita și condiția de admitere
- `L_t = 0,70·Peak_t + B_t` (limita OWNER plus tamponul de execuție din 4.5; fără marja fixă de 0,02).
- Admitere: `E_t − ΣWCL_t − WCL_nou > L_t` (strict, pentru O1).
- `room_t = E_t − L_t`, folosit de frontiera Kelly Core (formula Core neschimbată, `k = ln20/(2·room)`; R5 rămâne Core în MM).

### 4.2 WCL
`WCL_i = u_i·[(s_i + slip_i)·cv_i + m*·ĝ_i·cv_i·P_i] + close_i (+ entry_i dacă e Pending)`, cu aceeași structură ca `WorstCaseLossEur` (`:478–485`).
- `ĝ_i` = q99 EVT **pe eveniment de gap**, estimat pe PROXY (parametrii GPD din agregate): `ĝ = min(0,30; u + β/ξ·(100^ξ − 1))`; pentru ξ < 0 se limitează la capătul suportului `u + β/|ξ|`. **Fără floor de clasă.** Este conceptul Core `GapFractionQ99` (rezerva declarată), fără regula internă care o ridică la floor. Plafonul 0,30 e plafonul generatorului (declarat ca artefact de model).
- Celulele crypto (`FLASH_15M_PROXY`) primesc ĝ din coada lor FLASH, deși generatorul nu produce gap-uri crypto (conservator, declarat).

### 4.3 m* (canalul B: șoc comun cu magnitudini independente)
În STRESS, 50% din gap-uri împart momentul și semnul, dar magnitudinile sunt independente (`tau_model.py:89–94`). Pentru multe poziții, pierderea agregată ≈ `Σ n_k·E_S[G_k]` (legea numerelor mari), iar abaterea e dominată de cel mai mare salt, acoperit de canalul A. Rezerva acoperă media dacă `m*·ĝ_j ≥ E_S[min(G_j, 0,30)]`:

**m* = max(1, max_j E_S[min(G_j; 0,30)]/ĝ_j)**, cu `E_S[min(G, c)] = u + β/(1−ξ_S)·[1 − (1 + ξ_S(c−u)/β)^(1−1/ξ_S)]` (ξ_S = ξ + 0,25; cazurile ξ_S = 1, ξ_S = 0 și ξ_S < 0 în formă închisă, în `r2_params_exante.json`).
**Valoare pe agregatele central2: max_j = 0,7035 ⇒ m* = 1,000.** m* e dinamic: se recalculează cu aceeași formulă dacă se schimbă ξ estimat. Pe datele de acum nu e activ.

### 4.4 Bugetul τ pentru un singur salt (canalul A; înlocuiește plafonul de factor)
O poziție i cu noțional n_i = vol·N_i EUR depășește singură limita dacă un gap advers G_i > R_t/n_i, unde R_t = E_t − 0,70·Peak_t. Hazardul pe pas, sub parametrii STRESS:
`h_i = ½·λ_i^S·S_S,i(R_t/n_i)`, cu `λ_i^S = min(1, π_i·min(1, 2ζ_i))/hs_i` și `S_S(x) = (1 + ξ_S(x−u)/β)^(−1/ξ_S)` pentru u < x < 0,30 (1 sub u, 0 la ≥ 0,30).
**Regula:** admiterea cere `Σ_{i ∈ carte ∪ nou} h_i ≤ h*`. Volumul admis e cel mai mare multiplu de pas care respectă și această condiție (rotunjire în jos, ca legea granularității). Prin inegalitatea lui Boole (validă la orice dependență), P(canal A într-un an) ≤ T·h* = τ_A, cât timp condiția ține la fiecare pas. Codul de respingere nou: `REJECT_TAU_BUDGET`.
**Aproximare declarată (minimalitate):** condiția se verifică doar la admitere, nu forțează închideri când R_t scade. Validarea o face simularea (τ STRESS).

### 4.5 Tamponul de execuție B_t (canalul C; înlocuiește marja fixă de 0,02)
Oprirea globală execută cu cel mult un pas întârziere în realitate (în harness, instantaneu). Tamponul acoperă mișcarea de difuzie a cărții pe un pas la nivelul h*:
**B_t = z·σ_carte,pas**, cu **z = Φ⁻¹(1 − h*) = 4,6581** și `σ_carte,pas = √((1−ρ̄)·Σ_i (n_i·σ_i)² + ρ̄·(Σ_i n_i·σ_i)²)`, unde σ_i = sd_H,i/√hs_i·10⁻⁴ (randamentul pe pas) și **ρ̄ = 0,2968** (`rhoBarC6` din agregate, aceeași corelație ca în generator). La admitere include candidatul. Cu cartea goală, B_t = 0. Gap-ul e deja în WCL (4.2), iar costurile de închidere și slippage-ul la fel, deci nu se dublează.

### 4.6 Oprirea globală (înlocuiește FloorGuard 0,72)
Dacă `E_t − ΣWCL_t ≤ L_t` după marcaj, se închid pozițiile în ordinea Core (Pending, apoi WCL maxim) până la restabilire. **Fără închideri obligatorii pe geometria rezervei** (vezi 4.7). Tamponul e ΣWCL (gap + costuri) + B_t, nu un procent fix.

### 4.7 ReserveBelowMinimum doar la intrare (înlocuiește R4)
Validitatea rezervei de slippage se verifică o singură dată, la admitere, cu distanța **inițială** până la stop: `slip ≥ max(2e-5·ref, 0,001·|ref − stop|)`. Pozițiile deținute nu se mai închid forțat pentru că distanța a crescut. Justificare: costul autentic (O5) cere o rezervă realistă de slippage la intrare. Distanța crescută a unei poziții profitabile nu mărește riscul de DD. Legătură declarată: investigația comună cu CTRADER despre WCL la distanța curentă vs inițială (17 din 24 de lichidări în IntradayC3). R2 o cuantifică doar pe simulator și nu propune un fix.

### 4.8 Ce rămâne Core în MM
Frontiera Kelly (R5, cu room-ul din 4.1), plafonul de marjă 0,50, breaker-ul, rotunjirea în jos, ordinea pașilor din StepTimestamp, stopurile pe bară cu gap-through, DD pe equity cu flotant, peak monoton.

### 4.9 Direcția aproximărilor
Canalul A e conservator: presupune deținere continuă și nicio pernă de la celelalte poziții. Canalul B e aproximativ: legea numerelor mari e slabă la cărți mici, unde însă domină canalul A. Canalul C e conservator în harness (lag 0) și Gaussian (subestimează cozile de difuzie). Verificarea finală e empirică (§9.2), fără ajustări după rulare.

---

## 5. Brațele

### 5.1 Familia primară (11 brațe)

| Braț | R1 podea | R2 factor | R3 gap | R4 RBM | Alte |
|---|---|---|---|---|---|
| **KEEP** (= Core) | 0,72·P | 0,40·room | max(decl, floor clasă) | curent, cu închidere forțată | — |
| R1-ELIM | **0,70·P** (fără tampon) | Core | Core | Core | — |
| R1-REPL | **0,70·P + B_t** (4.5) | Core | Core | Core | — |
| R2-ELIM | Core | **fără plafon** | Core | Core | — |
| R2-REPL | Core | **buget τ** (4.4) | Core | Core | — |
| R3-ELIM | Core | Core | **gap 0 în WCL** | Core | RBM vede q99 declarat, ca în Core |
| R3-REPL | Core | Core | **m*·ĝ_i** (4.2–4.3) | Core | — |
| R4-ELIM | Core | Core | Core | **fără RBM** (doar slip > 0) | — |
| R4-REPL | Core | Core | Core | **doar la intrare, distanța inițială** (4.7) | — |
| **MM** | 0,70·P + B_t | buget τ | m*·ĝ_i | doar la intrare | oprire globală 4.6 |
| **ALL-ELIM** | 0,70·P | fără | 0 | fără | referință: doar limita OWNER, fără protecție derivată |

**Notă:** în harness, slip = 0,5 bp, iar stopul ≤ 2,5%, deci RBM nu respinge niciodată un candidat la intrare (0,001·0,025 = 0,25 bp < 0,5 bp). Efectul R4 în harness e doar închiderea forțată C1. Interacțiunile nu se testează în familia primară.

### 5.2 Familia secundară (7 brațe, exploratorie, prespecificată, fără verdict)
- **R5-ELIM:** fără frontieră Kelly (uF = ∞), restul Core.
- **R5-REPL:** `k = ln(1/τ_A)/(2·room)`, φ = 1 (= 5,9955 în loc de ln20/0,8 = 3,7447). E **mai strict** decât Core: uF cu ≈ 37,5% mai mic.
- **MM+R5-REPL:** MM cu frontiera R5-REPL.
- **LOO-k (k = 1..4):** MM cu regula k readusă la Core. Acestea sunt singurele interacțiuni testate.

---

## 6. Simulatorul și reconcilierea cu Mxm.Core

- **Cod:** `r2-risk/r2_model.py`, derivat din `tau/tau_model.py` (sha `6e1f162f…`), la rândul lui identic cu `recon/model.py` (sha `4fb33be4…`), reconciliat 100% decizie cu decizie cu CoreDriver (efcc1a0c = 032b95c0 pe allocator, breaker și peak engine). Fiecare braț e un set de flag-uri. Valorile implicite = KEEP. Fiecare diferență de cod față de Core e listată într-un tabel de deviații în raport.
- **Diferențele Replay efcc1a0c → 032b95c0** (28 de linii) privesc doar baza de marjă la fill și revalidarea la fill (`CleanSlateReplayRunner.cs:1655–1663, 1706–1744`), care nu sunt modelate în CoreDriver. Ordinea StepTimestamp e neschimbată. Declarat.
- **Pasul 0, obligatoriu înaintea oricărei rulări pe ținte (STOP dacă pică):**
  - **REC-1:** `r2_model` cu toate flag-urile KEEP dă rezultate identice cu `tau_model` (căi, DD, NET, contoare) pe cele 6 configurații din `identity_check.json`.
  - **REC-2:** brațul KEEP reproduce **exact** (același seed) cele 168 de puncte stocate în `tau/out_base_proxy.json` (`b399f044…`) și `tau/out_stress.json` (`6d48fed4…`) pe PROXY/TAIL/STRESS (FREQ2 neinclus) și punctele 4000 din `out_confirm.json` (`40abe686…`).
  - **REC-3:** decizie cu decizie, KEEP față de CoreDriver (`driver-bin/CoreDriver.dll`, sha `f91756fc…`, **rulat, nu compilat**) pe cele 9 configurații din reconciliere, cu `recon_run.py` (`befaf184…`): decizii și închideri 100% identice, ΔNET/ciclu ≤ 1e-6 EUR, ΔNET agregat ≤ 0,01 EUR, ΔDD ≤ 1e-6. Înainte se verifică `pgrep -f dotnet` și se rulează un singur proces.
- **Brațele non-KEEP nu pot fi reconciliate cu Core:** constantele sunt `const` sau validate „never weaker” (`:300–321`). Sunt ipoteze Python cu mecanică reconciliată, ca Val 1C, și nu justifică niciun KILL.
- **Invarianți (unit tests înainte de rulare):** I1: toate flag-urile KEEP ⇒ identitate bit cu bit. I2: R1-ELIM cu 0,72 forțat ⇒ identitate. I3: R2-ELIM ⇒ codul FACTOR_CAP nu apare. I4: R3-ELIM ⇒ termenul de gap din WCL = 0; R3-REPL ⇒ geff = m*·ĝ_i din manifest. I5: R4-ELIM ⇒ 0 închideri FLOOR_GUARD_RESERVE; R4-REPL ⇒ închidere obligatorie doar dacă slip < max(2e-5·Rc, 0,001·|1 − stp|). I6: la fiecare admitere Σh ≤ h*. I7: L_t ≥ 0,70·Peak_t, B_t = 0 când cartea e goală. I8: DD include flotantul, peak-ul e monoton, `oos_rows_seen = 0`. I9: blocajul rămâne absorbant în fiecare braț (100 de căi blocate continuate fără scurtătură ⇒ 0 admiteri). Dacă pică, blocajul se măsoară fără scurtătura absorbantă.
- **Mutanți (trebuie detectați):** M1 buget τ cu parametri PROXY în loc de STRESS; M2 B_t aplicat doar la admitere, nu și la oprirea globală; M3 `>` înlocuit cu `≥`; M4 m* aplicat și costurilor; M5 R4-REPL cu distanța curentă; M6 podeaua 0,72 rămasă în room-ul Kelly din MM; M7 ĝ cu floor de clasă în R3-REPL.

---

## 7. Scenarii, grile, seed-uri, replici, ordine, buget

- **Date:** `aggregates_proxy_central2.json` (sha `62328ecd…`, PROXY categoria 3, `oos_rows_used = 0`). Termenii #1307 rămân deviație declarată.
- **Scenarii de gap (exact ca în spec τ, `tau_scan.py` sha `ab708ea2…`):** PROXY (ξ, frecvență și corelație din central2); TAIL (ξ + 0,25); STRESS (ξ + 0,25, frecvență ×2 prin ζ, corelație 0,5). FREQ2 nu e rulat (nu e cerut; e inclus în STRESS).
- **Grile (reutilizate exact):** frontiera IC folosește grila R0-v2 `scan.py`: {0,02; 0,03; 0,04; 0,05; 0,06; 0,08; 0,10; 0,12; 0,15; 0,20; 0,25; 0,30}. τ folosește grila `tau_scan.py`: {0,04; 0,06; 0,08; 0,10; 0,15; 0,20; 0,25}. H ∈ {D1, MIX = D1 ∪ H8 ∪ H4}; lot ∈ {×1; ×0,1; ×0,01}.
- **Seed:** 20261231 pentru toate brațele (numere aleatoare comune: același tape pentru toate brațele unei configurații ⇒ comparații împerecheate). Reconcilierea folosește seed = sha256(NUME)[:6], ca în R0-v2.
- **Replici:** 1000 de căi pe punct la scanare. Se trece la 4000 de căi la orice punct τ al cărui interval Wilson conține 0,01, la IC_min și la punctul de grilă de sub el, și la toate cele 18 celule de evaluare (§9.1) pentru KEEP, MM și ALL-ELIM. Orizont: 47 de săptămâni × 30 de pași H4. **Pentru verdictul de admisibilitate MM se rulează și 52 de săptămâni (12 luni) sub STRESS** pe grila τ, pentru KEEP și MM.
- **Regula de omitere:** dacă o rulare PROXY are 0 admiteri pe toate căile, punctul STRESS/TAIL corespunzător se înregistrează ca TRIVIAL_NO_TRADE (DD = 0), fără rulare.
- **Ordinea (checkpoint după fiecare punct; un singur proces Python; fără compilare .NET):**
  - P0: reconcilierea (§6);
  - P1: KEEP, MM, ALL-ELIM pe cele 18 celule, PROXY + STRESS;
  - P2: cele 8 brațe one-at-a-time pe cele 18 celule;
  - P3: grilele complete (PROXY pe 12 IC; STRESS pe grila τ plus IC-urile PROXY-fezabile din afara ei);
  - P4: TAIL (KEEP, MM, ALL-ELIM) și STRESS pe 52 de săptămâni (KEEP, MM);
  - P5: confirmările pe 4000 de căi;
  - P6: familia secundară.
  - Estimare: ≈ 15–25 h CPU pentru P0–P5, plus ≈ 10 h pentru P6.
  - **Niciun verdict înainte de terminarea P0–P5.** DIRECTOR primește pe parcurs doar progresul (puncte terminate), nu cifre parțiale.

---

## 8. Metrici (pe cale; raportate pe celulă cu mediană, medie, p05, p95)

- **LK_abs:** P(cale blocată absorbant în 47 de săptămâni). E definiția R0 (cartea goală după faza de admitere ⇒ stare absorbantă, `tau_model.py:274`).
- **LK_time:** fracția de pași petrecuți în blocaj: (T − t_blocaj)/T, cu 0 pentru căile neblocate.
- **LK_opp:** fracția de oportunități respinse pentru motive de risc. O oportunitate = o pereche (celulă, pas) cu edge > 0, fără poziție deschisă pe acel (simbol, orizont), pe o cale neblocată. Motive de risc: EQUITY_AT_FLOOR, GRANULARITY_FRONTIER, GRANULARITY_WCL, FACTOR_CAP, MARGIN_CAP, ROUNDING, TAU_BUDGET (nou), RESERVE_BELOW_MINIMUM. Se raportează **descompunerea pe motive** și, separat, respingerile breaker-ului. Se raportează și închiderile forțate: FLOOR_GUARD, FLOOR_GUARD_RESERVE (C1) și oprirea globală MM.
- **HARD21:** P(≥ 21 de cicluri închise în toate cele 47 de săptămâni), plus ciclurile pe săptămână (mediană) și săptămâna minimă (mediană).
- **Bani (EUR):** BRUT, spread, comision, slippage, swap semnat (= −swap advers PROXY), costuri totale, NET (cu marcajul pozițiilor deschise la final), equity finală, P(NET > 0). Fiecare componentă separat.
- **DD:** mediana, p99 și P(DD ≥ 30%) cu Wilson 95% bilateral (τ), sub PROXY, TAIL și STRESS.
- **Frontiera IC:** pe PROXY, fezabil(IC) ⇔ P(HARD21) ≥ 0,50 ∧ LK_abs ≤ 0,10 ∧ E[NET] > 0 (criteriul R0-v2). **τ-fezabil(IC)** ⇔ fezabil(IC) ∧ limita superioară Wilson a τ sub STRESS ≤ 0,01 în (H, lot, IC). Se raportează IC_min și IC_max (regiunea poate fi un interval, nu o semidreaptă).

---

## 9. Ipoteze și criterii de verdict (fixate acum)

### 9.1 Ipoteza principală H_R2
„Blocajul vine în mare parte (> 50%) din regulile interne, nu din limita OWNER.”
- **Celulele de evaluare (18):** {D1, MIX} × {×1, ×0,1, ×0,01} × IC {0,04; 0,06; 0,08}, PROXY, 4000 de căi.
- **E1 (co-primar):** cota de blocaj absorbant atribuibilă regulilor interne: `A1 = Σ_c (LK_abs,KEEP − LK_abs,MM)/Σ_c LK_abs,KEEP`, pe celulele cu LK_abs,KEEP ≥ 0,05.
- **E2 (co-primar):** `A2 = Σ_c (LK_opp,KEEP − LK_opp,MM)/Σ_c LK_opp,KEEP`, pe toate cele 18 celule.
- **Intervalele de încredere:** bootstrap pe căi, împerecheat (aceeași cale în ambele brațe), stratificat pe celule, 2000 de reeșantionări, seed 20261231, IC 95%.
- **CONFIRMAT** dacă MM e τ-admis pe cele 18 celule (§9.2) **și** limita inferioară a IC 95% e > 0,50 atât pentru A1, cât și pentru A2.
- **RESPINS** dacă limita superioară a IC 95% e < 0,50 pentru A1 și pentru A2.
- **MIXT** în orice alt caz. Se raportează pe fiecare endpoint, fără verdict global.
- **NETESTABIL cu MM-ul derivat** dacă MM e NEADMIS pe celulele de evaluare. În R2 nu se re-derivă MM după rulare. Se raportează A1/A2 și pentru ALL-ELIM (limita superioară a ce pot explica regulile, fără τ) și pentru fiecare braț ELIM.
- Dacă nicio celulă nu are LK_abs,KEEP ≥ 0,05, E1 e nedefinit, iar verdictul se dă doar pe E2. Se declară explicit.
- **Predicție înregistrată (§3.3): RESPINS pe E1 la ×1/IC 0,04.** Verdictul pe ansamblu nu e predeterminat.

### 9.2 Admisibilitatea MM (poarta τ, neocolibilă)
- **Punct:** (H, lot, IC) din grila τ, STRESS, **52 de săptămâni**. ADMIS-punct ⇔ limita superioară Wilson 95% a P(DD ≥ 30%) ≤ 0,01. Pe 1000 de căi, dacă intervalul conține 0,01 ⇒ 4000 de căi. Dacă îl conține și pe 4000 ⇒ NEDECIS ⇒ **nu** e admis.
- **MM ADMIS** ⇔ toate cele 42 de puncte (2 H × 3 loturi × 7 IC) sunt ADMIS-punct. Altfel e **NEADMIS**, oricât NET ar avea. Se raportează și domeniul de puncte admise, dar acesta nu schimbă verdictul global.
- TAIL și PROXY se raportează. Dacă TAIL încalcă unde STRESS trece, se semnalează ca neconcordanță de model.
- Același criteriu se aplică informativ și celorlalte brațe. KEEP e deja cunoscut ca NEADMIS (spec τ).

### 9.3 Efectele pe regulă (familia F3)
Pentru fiecare dintre cele 8 brațe one-at-a-time față de KEEP, pe celulele de evaluare, 5 metrici:
- LK_abs (CMH pe binar);
- LK_opp pe cale (Wilcoxon stratificat van Elteren);
- HARD21 (CMH);
- NET pe cale (van Elteren);
- DD ≥ 30% sub STRESS (CMH).

În total, 40 de teste. **Clasificarea fiecărei reguli** (după BH):
- „cost fără beneficiu OWNER”: ELIM scade blocajul sau crește HARD21/NET semnificativ **și** rămâne τ-admis pe celulele de evaluare;
- „protecție necesară”: ELIM devine NEADMIS τ;
- „neutră”: altfel.

REPL se compară cu ELIM și KEEP descriptiv.

### 9.4 Frontiera IC
Pentru fiecare braț: IC_min/IC_max fezabil și τ-fezabil, cu confirmare pe 4000 de căi. Rezultatul e descriptiv. Se compară cu IC demonstrat (max 0,040, nesemnificativ BH) și cu pragul realist ≤ 0,03.

---

## 10. Controlul comparațiilor multiple
- **F1 (H_R2):** două endpoint-uri co-primare cu regulă de conjuncție (test intersecție-reuniune), fără corecție, IC 95%.
- **F2 (admisibilitatea MM):** test intersecție-reuniune pe 42 de puncte, Wilson 95% pe fiecare, fără corecție (conservator).
- **F3:** 40 de teste, Benjamini–Hochberg q = 0,05.
- **F4 (secundar: R5, MM+R5-REPL, LOO):** BH q = 0,10, doar descriptiv, fără verdict.
- Frontiera IC și predicțiile P1–P4 sunt descriptive. Se raportează **toate** configurațiile rulate, inclusiv cele eșuate sau omise (cu motiv).

---

## 11. Abateri, oprire, ce e interzis
- **STOP:** S1, reconcilierea P0 pică; S2, un invariant pică sau un mutant nu e detectat (se repară doar codul spre semantica declarată, cu amendament înghețat cu sha înainte de re-rulare); S3, OOM (reluare din checkpoint, seed-uri deterministe).
- **Interzis după înghețare:** schimbarea formulelor, a valorilor m*, h*, z, ρ̄, ĝ_i, a grilelor, seed-urilor, celulelor de evaluare sau a criteriilor; căutarea de parametri pe ținte; re-derivarea MM după ce s-a văzut rezultatul. Orice abatere se face doar prin amendament înghețat **înainte** de rulările afectate și se raportează.
- Fără KILL pe baza acestui harness. Fără propunere de modificare Core din R2. CTRADER implementează doar după rezultat, audit și decizia DIRECTOR.

---

## 12. Declarații
- Totul e **PROXY/sintetic**: agregate Yahoo 1h / Binance 15m, scenarii de gap declarate, calendar sintetic, ρ̄ uniform, Kelly cu μ și σ **adevărate** (riscul de μ supraestimat, raport ≈ 0,08, nu e modelat aici; sensibilitatea K4 din R1 e în afara scopului). **Nu există verdict economic.** Statutul economic rămâne **UNDEMONSTRATED**.
- Micro-loturile ×0,1/×0,01 și comisionul minim pe micro-lot sunt **PENDING_BROKER_COLLECTION (D19/D21)**, cu referință la colectarea read-only a COORDINATOR-ului. Finanțabilitatea la 300 EUR se recalculează în raportul FAZEI 2 din termenii disponibili atunci. Harness-ul are comision minim 0 și swap semnat = −swap advers PROXY.
- Gate-ul DynamicUniverse, revalidarea la fill, pârghia pe trepte și peak-ul MFE intrabar nu sunt modelate (modelul Core „reparat”, spec τ §6).
- Plafonul de gap 0,30 e al generatorului. Concluziile despre canalul A depind de el.
- `src/`, Replay, Cloud și OWNER_SPEC rămân neatinse. Nimic după 2025-10-01.

---

## 13. Artefacte (sha256 în manifest)
- Acest document: `team/quant-r2-minimal-risk-mechanism-prereg.md` (copie în `r2-risk/prereg-frozen.md`).
- `r2-risk/r2_params_exante.json`: parametrii pe celulă (ĝ_i, ξ_P, ξ_S, λ_i^S, E_S, m_j, h_i la R = 90), τ_design, τ_A, h*, z, ρ̄, m* și tabelul predicției de la t = 0.
- `r2-risk/manifest.json`: sha-urile tuturor intrărilor (agregate, tau_model, model recon, recon_run, CoreDriver.dll, Program.cs, out_*.json, Core @032b95c0), regulile și timestamp-ul înghețării.
- `r2-risk/core-src-032b95c0/`: extras read-only din `src/Mxm.Core`.
