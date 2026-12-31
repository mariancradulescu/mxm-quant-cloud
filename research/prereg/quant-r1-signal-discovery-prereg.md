# R1 — Descoperire de semnal: PREÎNREGISTRARE (QUANT)

**Data:** 2026-12-31, 21:43 EET (UTC+2) · **Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR
**Statut:** ÎNGHEȚAT la scrierea manifestului (`/workspace/mxm-work/r1-signal/prereg_manifest.json`). Orice schimbare ulterioară = amendament numerotat (A1, A2, …) cu sha propriu, scris **înainte** de orice citire de date pe care o afectează.
**Lock OWNER:** `OWNER_SUSPEND.lock` ABSENT la 21:34 EET.
**Declarație de expunere:** până la fixarea sha-ului acestui document **nu s-a calculat niciun IC, nicio corelație și nicio statistică pe ținte** (randamente viitoare). Singurele citiri de date au fost coloanele de timestamp ale fișierelor PROXY, pentru inventar (`/workspace/mxm-work/r1-signal/data_inventory.md`). Definițiile de semnal care reproduc factori Core au fost luate din cod (`src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs`, sha256 `1296c3c9…c31c`, main local `0e85f67d`), nu din date.
**Zero OOS:** nicio valoare cu timestamp ≥ 2025-10-01T00:00Z nu se folosește în nicio etapă. Rularea `50521069681` (OOS JPN225-F) e exclusă explicit.

Referințe: frontiera reconciliată `quant-r0v2-core-reconciliation.md` (78473362…), τ `quant-core-tau-compliance-spec.md` (41f52e71…), E517–E640 `quant-e517-e640-recovered-reproduction.md` (88e2cd54…), inventar COORDINATOR `coordinator-data-inventory-7-categories.md` (9518d852…), spec agregate `coordinator-r0-aggregates-job-spec.md` (08a39692…), agregate PROXY `aggregates_proxy_central2.json` (62328ecd…).

---

## 1. Obiectiv și ținte DIRECTOR

Găsirea unui semnal cu **IC realizat out-of-fold** suficient pentru fezabilitatea economică la 300 EUR sub regulile Core actuale (DD continuu < 30%, P(DD≥30%) ≤ τ = 1%, HARD21 pe 47 de săptămâni eligibile, NET > 0):

| Nivel | Lot | Prag pe **limita inferioară 95%** a IC realizat (după shrinkage) | Condiție |
|---|---|---|---|
| T1 | real (×1) | ≥ 0,08 (D1); MIX ≥ 0,06 raportat informativ | — |
| T2 | ×0,1 | ≥ 0,05 | micro-loturi PENDING_BROKER_COLLECTION |
| T3 | ×0,01 | ≥ 0,03 | micro-loturi + comision minim real PENDING_BROKER_COLLECTION |

Referința de pornire: IC_dem = 0,040 (xs_rel_strength_24h @24h, Core `50599878053`, t_NW 2,18, nesemnificativ BH la m = 120). AnnualMonetaryBook: RETIRE (IC −0,119 [−0,236; +0,003]).

## 2. Date și etape

| Etapă | Date | Rol | Verdict permis |
|---|---|---|---|
| **E0** | niciuna (doar date sintetice) | implementare cod, teste anti-look-ahead, filtru OOS, paritate de formulă cu Core pe sintetic; **cod înghețat cu sha** | — |
| **E1 — PROXY exploratoriu** | PROXY-Y1H (Yahoo 1h, 50 tickere, 2025-01-02→2025-09-30) + PROXY-BN15 (Binance 15m → H1, 6 crypto) | estimare preliminară, putere, test de pipeline | **doar** etichetă PROXY; fără KILL, fără propunere de activare; poate declanșa poarta m* (§9) informativ |
| **E2 — AUTENTIC confirmatoriu** | S1–S4 (38 simboluri Pepperstone, H1 BID/ASK, Dev 2024-10-01→2025-10-01), S5 doar warm-up; prin **job protejat de custodie** (preferat: publică doar agregatele din §6) sau decriptare prin jobul de custodie COORDINATOR (cheia nu se tipărește; copie în clar doar efemeră) | testul confirmatoriu, **toate cele 54 de configurații** (nu doar cele bune pe PROXY) | verdict de semnal (supus §11) |
| **E3 — portofoliu** | simulatorul reconciliat `/workspace/mxm-work/r0-feasibility/v2/recon/` + agregate autentice #1310 (sau central2 PROXY, etichetat) | contribuție marginală, τ, HARD21, NET; tratamentul μ (§8) | fezabilitate condiționată |
| **E4 — reconciliere Core** | rulare nativă Mxm.Core | confirmă IC-urile pentru factorii existenți în Core și pentru orice supraviețuitor | singurul loc unde se poate da KILL definitiv sau propune activare |

Termenul „Dev” = [2024-10-01T00:00Z, 2025-10-01T00:00Z). Simbolurile și clasele urmează `AssetClass` Core (FxMajor, FxMinorOrCross, IndexCfd, MetalCfd, EnergyCfd, EquityCfd, CryptoCfd). Pe PROXY, maparea tickerelor e cea din `dl_yahoo.py` (ex. US500←ES=F, SpotCrude←CL=F); simbolurile fără PROXY (GER40-F, JPN225-F ca atare, USDHKD) lipsesc din E1.

## 3. Construcția seriilor (comună tuturor ipotezelor)

- **Bara:** H1 mid. Pe AUTENTIC: mid = (BID+ASK)/2 pe close/high/low, spread_bps = 10⁴·(ASK−BID)/mid la close. Pe PROXY Yahoo: mid := close, high/low Yahoo; spread din agregatele central2 (median pe simbol). Binance 15m → H1 prin agregare la ora UTC închisă (open=primul, high=max, low=min, close=ultimul).
- **Cauzalitate:** la momentul de decizie t (închidere de bară H1, oră UTC întreagă), se folosesc doar bare cu `CloseTimeUtc ≤ t` (ca în Core, L8). Medianele transversale la t folosesc doar simbolurile cu bară proaspătă la t (închisă exact la t).
- **Lookback în bare** ale simbolului (ca în Core): `ret(L) = Close_t / Close_{t−L bare} − 1`; `σ1h(N)` = abaterea standard (n−1) a randamentelor simple H1 pe ultimele N bare; `σ_L = σ1h(L)·√L`; podea 1e-5.
- **Grila de evaluare:** H4: t ∈ {00,04,08,12,16,20} UTC; H8: {00,08,16}; D1 (24 h): 21:00 UTC. Grilă ne-suprapusă per orizont.
- **Ținta brută:** `r_fwd(i,t,H)` = randamentul simplu mid de la t la prima bară cu close ≥ t+H (în maximum H+2 ore; altfel lipsă). **Semn:** pozitiv = prețul a crescut; o poziție long câștigă la r_fwd > 0. **Normalizare** (ca în Core `MatureObservation`): `y(i,t,H) = r_fwd / max(σ1h(24)·√H, 1e-4)`.
- **Ținta netă de spread** (cerută): `y_net(i,t,H) = [r_fwd − sign(s)·c_i/10⁴] / (σ1h(24)·√H)`, unde `c_i` = costul round-trip median (bps) al simbolului (spread median + comision + slippage 2×0,5 bp; din agregatele #1310 pe AUTENTIC, din central2 pe PROXY), fixat **pe fereastra de antrenare** a fold-ului. Astfel `sign(s)·y_net` este payoff-ul net al unei poziții în direcția semnalului.
- **Date lipsă:** nicio umplere înainte de mai mult de 1 bară; un simbol intră în secțiunea transversală la t doar dacă are bară proaspătă la t, lookback-ul complet (N bare valide, maximum 10% lipsă în fereastră, altfel exclus la t) și țintă validă. Secțiune transversală validă: ≥ 8 simboluri (altfel timestamp-ul se omite și se numără). Bare invalide (high<low, close ≤ 0, salt >25% la FX/metal/indice) se exclud și se numără.
- **Warm-up:** pe PROXY, evaluarea începe la **2025-02-03T00:00Z** pentru toate configurațiile (cel mai lung lookback = 480 bare la FX ≈ 4 săptămâni); simbolurile fără lookback complet sunt excluse la t și raportate. Pe AUTENTIC, prefixul S5 (2024-08-27→2024-10-01) e folosit **doar** pentru lookback; evaluarea începe la 2024-10-01T00:00Z.

## 4. Ipoteze, definiții exacte și numărul de configurații

Notații: `z24(i,t) = ret_i(24)/max(σ1h_i(24)·√24, 1e-5)`; `MED_U` = mediana transversală pe toate simbolurile valide; `MED_c` = mediana în clasa c (fallback la `MED_U` dacă clasa are < 3 simboluri valide la t). Toate semnalele sunt orientate „+ = long”.

### Familia F1 — CrossMarket (xs_rel_strength)
- **H1** (momentum relativ transversal, semn + fixat a priori): `s = zL(i,t) − MED(zL)`, `zL = ret(L)/max(σ1h(L)·√L, 1e-5)`, L ∈ {24, 72, 120} bare, MED ∈ {MED_U (identic Core pentru L=24/120), MED_c}, H ∈ {H4, H8, D1}. **18 configurații.** Configurația H1[L=24, MED_U, D1] = reproducerea IC_dem 0,040.
- **H2** (semn pe clasă învățat): `s = σ̂_c · (z24 − MED_U(z24))`, `σ̂_c ∈ {−1, 0, +1}` = semnul IC-ului Spearman de antrenare al clasei c dacă |t_NW| ≥ 1, altfel 0 (clasa e redusă la zero). Fixat doar pe antrenare. H ∈ {H4, H8, D1}. **3 configurații.** (Motivație: val12 — trend pe crypto/energie/metal/indici, contrarian pe FX/acțiuni.)

### Familia F2 — Trend (time-series), clasa „regim de trend” a candidatelor
- **H3** (tsmom, definiție Core): `s = ret(L)/max(σ1h(L)·√L, 1e-5)`, L ∈ {48, 120, 240} bare (= tsmom_2d/5d/10d Core), H ∈ {H4, H8, D1}. **9 configurații.**
- **H4** (Donchian, definiție Core `ComputeDonchianPosition`): `s = clamp(2·(Close−LowL)/(HighL−LowL) − 1, −1, 1)` pe ultimele W bare (high/low mid), 0 dacă intervalul ≤ 1e-8; W ∈ {24, 72}, H ∈ {H4, H8, D1}. **6 configurații.**

### Familia F3 — Intermarket (lead-lag între clase)
- **H5**: lideri K = {US500, XAUUSD, SpotCrude, USDf}, unde `USDf(t) = mean(−ret(EURUSD), −ret(GBPUSD), −ret(AUDUSD), −ret(NZDUSD), +ret(USDJPY), +ret(USDCAD))` pe L bare. Predictori `x_k = z(ret_k(L))` (z = împărțire la σ_L al liderului). Pentru fiecare simbol i, regresie ridge pe antrenare a lui `y(i,t,H)` pe `x_k` (k ≠ i; dacă i e component al USDf, USDf se recalculează fără i), cu predictori standardizați pe antrenare, fără interceptor, `λ = 0,5·n_train` (fixat acum). `s = ŷ(i,t)`. L ∈ {4, 24} bare, H ∈ {H4, H8, D1}. **6 configurații.** Liderii sunt evaluați și ei (fără propriul predictor).

### Familia F4 — Regim (volatilitate / eficiență)
- **H6** (momentum relativ condiționat de volatilitate): `v = σ1h(24)/median(σ1h(24) pe ultimele 480 bare ale simbolului)`; `s = s_H1[L=24, MED_U]` dacă v ≥ 1, altfel `κ·s_H1` cu κ ∈ {0 (tăcere), −1 (inversare)}. H ∈ {H4, H8, D1}. **6 configurații.** (Motivație: val10b — xs_rel +7,95 bps în HighVol vs +0,70 în LowVol.)
- **H7** (tsmom filtrat de eficiență): `ER = |Close_t − Close_{t−72}| / Σ_{k=1..72}|Close_{t−k+1} − Close_{t−k}|`; `s = s_H3[L=48] · 1[ER ≥ q_c]`, q_c = mediana ER pe antrenare în clasa c. H ∈ {H4, H8, D1}. **3 configurații.**

### Familia F5 — Carry / swap
- **H8**: `s = (SwapLong_i − SwapShort_i)[bps/zi]·(H/24) / max(σ1h(24)·√24·10⁴, 1)`, cu ajustarea triplă din `TripleSwapWeekday`, rang transversal **excluzând EnergyCfd** (artefactul de rollover SpotCrude/SpotBrent, val10b §2). Necesită **termeni istorici datați D13** (2024-10→2025-10). Termenii curenți proiectați înapoi sunt **interziși** (artefact demonstrat). H ∈ {H4, H8, D1}. **3 configurații.** Stare: **PENDING_BROKER_COLLECTION** (D13). Până la date, p = 1 în BH (conservator); nu se testează pe PROXY.

### Total
**m = 18 + 3 + 9 + 6 + 6 + 6 + 3 + 3 = 54 de configurații** (8 ipoteze, 5 familii). Familia BH = toate cele 54, în fiecare etapă (E1 și E2 separat). Nicio configurație nu se adaugă fără amendament și recalcularea lui m.

### Controale (în afara BH, obligatorii)
- **C1 placebo transversal:** permutarea aleatoare a semnalului între simboluri la fiecare t (200 de permutări, seed 20261231); distribuția IC trebuie centrată pe 0 (|medie| < 0,005), altfel STOP (bug).
- **C2 test de look-ahead:** semnalul la t recalculat după perturbarea tuturor barelor cu close > t trebuie să fie bit-identic.
- **C3 deplasare:** IC cu semnal decalat cu +1 orizont (s la t−H) raportat; un IC mult mai mare decât cel nedecalat semnalează scurgere.

## 5. Walk-forward strict

- **Fold-uri (test lunar, antrenare expandabilă):**
  - E1 PROXY: antrenare inițială 2025-02-03→2025-02-28; teste = lunile calendaristice martie…septembrie 2025 (7 fold-uri; septembrie se termină la 2025-09-30T23:59Z, < OOS).
  - E2 AUTENTIC: antrenare inițială 2024-10-01→2024-11-30; teste = decembrie 2024…septembrie 2025 (10 fold-uri).
- **Purge:** din antrenare se elimină orice observație (i,t) cu `t + H > start_test − embargo`.
- **Embargo:** 24 h între ultima țintă din antrenare și primul t din test (acoperă suprapunerea lookback-urilor de 24 h); pentru D1, 48 h.
- **Ce se estimează doar pe antrenare:** semnul pe clasă (H2), coeficienții ridge și standardizarea (H5), pragul q_c (H7), costul c_i, calibrarea μ (β, se, τ² — §8). Nimic nu se re-estimează în interiorul fold-ului de test. H1/H3/H4/H6 nu au parametri estimați (semn și ferestre fixate aici).
- **IC estimat vs IC realizat:** pentru fiecare fold, `IC_train` = IC-ul aceleiași configurații pe fereastra sa de antrenare (in-sample pentru parametrii învățați); `IC_real` = IC pe fold-ul de test (out-of-fold). Toate verdictele folosesc **doar IC_real** concatenat pe fold-uri.

## 6. Metrici (calculate pe fold-urile de test concatenate)

1. **IC principal:** `IC_t` = Spearman transversal între `s(·,t)` și `y(·,t,H)` la fiecare t de evaluare; **IC = media pe t** (ponderi egale). Interval: **bootstrap pe blocuri mobile** al seriei `IC_t`, lungimea blocului = numărul de t din 5 zile calendaristice (H4: 30, H8: 15, D1: 5), B = 5000, seed 20261231, percentilă 95% bilateral. **p-valoare unilaterală** (H0: IC ≤ 0) = proporția mediilor bootstrap centrate (`IC* − IC`) ≥ IC. Raportat și t Newey–West cu lag = lungimea blocului.
2. **IC net:** același calcul cu `y_net`.
3. **IC pooled per simbol** (corelația forecast–randament pe celulă, definiția folosită de simulator `gmu = 0,798·IC·σ`): Pearson între `Φ⁻¹(rang_t(s))` și `y`, pe toate (i,t). Dacă diferă de IC principal cu > 0,02, se semnalează și pragurile T1–T3 trebuie atinse de **ambele**.
4. **P(mișcare favorabilă):** pe (i,t) cu s ≠ 0: `P_gross = P(sign(s)·r_fwd > 0)`, `P_net = P(sign(s)·r_fwd > c_i/10⁴)`, cu intervale Wilson 95%.
5. **Profit monetizabil (regula de admitere Core):** se tranzacționează (i,t) doar dacă `0,798·IC_cal·σ_H > c_i` (§8, IC calibrat pe antrenare), direcția sign(s), o poziție per (simbol, H), lot minim. Raportat **separat**: BRUT (bps și EUR la lot minim), spread, comision, slippage, **swap semnat** (credit/debit; pe PROXY doar advers, ca în central2), **NET** (bps, EUR), număr de cicluri/săptămână, săptămâni cu ≥ 21 de cicluri, proporția de săptămâni și luni pozitive. Conversie EUR prin agregate (`minLotNotionalEur`).
6. **Contribuția la portofoliu (E3):** simulatorul reconciliat cu Core, IC uniform = IC_real (punctual) și = limita inferioară 95%, pe celulele (simbol × H) acoperite de configurație; D1 și MIX × lot {×1, ×0,1, ×0,01}; 1000 de căi, 4000 la punctele unde Wilson conține pragul; seed 20261231; 47 de săptămâni. Raportat: NET median și p10 EUR, equity final, P(HARD21), P(blocaj), P(DD≥30%) cu Wilson, DD median/p90. **Marginal** = diferența față de baseline-ul IC 0,040.
7. **Coerență:** IC pe fold (stabilitate: număr de fold-uri cu IC > 0), IC pe clasă, IC LowVol/HighVol.

## 7. Comparații multiple și praguri de succes

- **BH (Benjamini–Hochberg) cu q = 0,10 pe toate cele 54 de configurații**, pe p-valorile unilaterale din §6.1, separat în E1 și E2. H8 are p = 1 până la date D13.
- **Succes de semnal (E2, nivel Tk):** configurația (a) trece BH, (b) **limita inferioară 95% a IC_real** (după shrinkage, §8) ≥ pragul Tk, (c) IC net > 0 și NET monetizabil > 0 cu limita inferioară bootstrap > 0, (d) ≥ 6/10 fold-uri cu IC_real > 0, (e) C1–C3 trec.
- **Succes de portofoliu (E3):** la IC = limita inferioară: P(DD≥30%) Wilson-superior ≤ τ = 1%, P(HARD21) ≥ 0,50, P(blocaj) ≤ 0,10, NET median > 0; cu Kelly alimentat de μ estimat (§8), nu de μ adevărat.
- Estimările punctuale nu decid nimic; sunt raportate.
- T2/T3 se raportează doar condiționat (PENDING_BROKER_COLLECTION), fără propunere de activare până la termenii reali.

## 8. μ zgomotos: shrinkage și propagarea incertitudinii în Kelly

Core dimensionează cu `uF = 0,8·edge/(k·σ²)`, cu edge ∝ μ. Dacă μ e supraestimat, Kelly supradimensionează exact în regimul în care τ e încălcat (analiza τ, §4).

- **Calibrare (pe antrenare):** `s̃ = Φ⁻¹(rang transversal(s))`; `β̂_c` = coeficientul OLS al lui `y` pe `s̃` în clasa c (≈ IC pooled), cu `se_c` HAC (Newey–West, lag = bloc). `μ̂(i,t) = β̂·s̃(i,t)·σ1h(24)·√H`.
- **Variante (pre-declarate):**
  - K0 *oracol*: μ cu IC adevărat (doar în simulator, referință).
  - K1 *naiv*: β̂ (IC de antrenare, fără shrinkage).
  - K2 *James–Stein (parte pozitivă), spre 0*: `β_JS,c = (1 − (C−2)·mean(se_c²)/Σβ̂_c²)₊·β̂_c`, C = numărul de clase cu date (dacă C < 3, se folosește K3).
  - K3 *bayesian empiric*: prior N(0, τ_β²), `τ_β² = max(0, mean(β̂_c²) − mean(se_c²))`; `β_post = β̂·τ_β²/(τ_β² + se²)`, `sd_post = √(τ_β²·se²/(τ_β²+se²))`.
  - K4 *Kelly fracționar din interval*: `μ_used = max(0, β_post − z₀,₈₀·sd_post)·s̃·σ_H` (limita inferioară unilaterală 80%), echivalent cu `φ_eff = 0,8·max(0, 1 − z₀,₈₀·sd_post/β_post)`.
  - **Candidatul de producție fixat acum: K4** (K3 + limită inferioară 80%). K1–K3 sunt raportate pentru comparație.
- **Riscul μ supraestimat (adăugare DIRECTOR, obligatoriu):**
  1. Pentru fiecare configurație: IC_train (estimat) vs IC_real (out-of-fold), pe fold și agregat; **raportul de shrinkage observat** `ρ_obs = IC_real / IC_train` (bootstrap pe blocuri, 95%); și `ρ_K = β_K/β̂` implicat de fiecare variantă K. Semnal `OVERFIT_RISK` dacă ρ_obs < 0,5 sau dacă ρ_K > ρ_obs (varianta nu micșorează destul).
  2. **Simulator cu μ estimat ≠ μ adevărat:** extensie a harness-ului reconciliat: tape-ul folosește `IC_true` (= IC_real punctual și limita inferioară), iar admiterea și Kelly folosesc `IC_est` ∈ {IC_train (K1), K2, K3, K4}. Raportat P(DD≥30%) (Wilson), P(HARD21), NET median, P(blocaj), față de K0. Invariante: (i) `IC_est = IC_true` ⇒ ieșiri bit-identice cu simulatorul actual pe 3 configurații de referință; (ii) reconcilierea decizie-cu-decizie cu CoreDriver pe modul nepotrivit pe ≥ 3 configurații, ca în MQR-80. Dacă CoreDriver nu poate primi edge separat de tape, extensia e etichetată `UNRECONCILED_PYTHON` și nu poate susține activare sau KILL.
  3. **Criteriul de succes se aplică pe IC-ul REALIZAT, după shrinkage** (forecast-ul K4, out-of-fold), iar fezabilitatea de portofoliu se judecă cu Kelly alimentat de μ estimat (K4), nu de K0.

## 9. Poarta m* (adăugare DIRECTOR, declanșator obligatoriu)

- **Declanșator:** imediat ce **orice** configurație atinge **IC ≥ 0,10 ca estimare punctuală pe walk-forward** (IC_real, orice orizont, în E1 sau E2), se calculează **obligatoriu** multiplicatorul de rezervă WCL `m*(τ)` conform `quant-core-tau-compliance-spec.md` §5.2: grila m ∈ {1,0; 1,25; 1,5; 2,0; 2,5; 3,0} (și φ ∈ {0,8; 0,6; 0,4} ca alternativă), D1/MIX × lot {×1, ×0,1, ×0,01}, scenariile {PROXY, TAIL, FREQ2, STRESS}, 1000 de căi, apoi 4000 unde Wilson conține τ; `m*` = cel mai mic m cu limita superioară Wilson P(DD≥30%) ≤ τ în toate scenariile la IC ≤ 0,25 **și** P(HARD21) ≥ baseline − 0,02 și NET median ≥ 0,95 × baseline la IC 0,04–0,08.
- Calculul se face cu IC_true = IC-ul realizat al configurației și cu Kelly alimentat de K4 **și** de K1 (cazul pesimist de supraestimare).
- **Motiv:** la IC 0,10 există deja cazuri NEDECISE în STRESS (D1 ×0,01: P = 0,0090 [0,0065; 0,0124]; MIX ×1: P = 0,0100 [0,0074; 0,0136]).
- **Nicio propunere de activare** a vreunei configurații cu IC punctual ≥ 0,10 înainte de raportarea lui m*. Dacă niciun m nu satisface condițiile: STOP și raport la DIRECTOR (§5.6 S1 din spec-ul τ).
- La E1 (PROXY), declanșatorul produce un m* **informativ**, etichetat PROXY.

## 10. Log-ul de expunere a datelor

- **Fișier:** `/workspace/mxm-work/r1-signal/exposure_log.jsonl` (append-only; o linie JSON per eveniment; `fsync` după fiecare linie). Pe AUTENTIC, jobul protejat scrie același format în artefactul său și publică sha-ul log-ului.
- **Câmpuri:** `seq`, `ts_eet`, `event` ∈ {PRE_READ, POST_READ, PRE_COMPUTE, POST_COMPUTE}, `prereg_sha256`, `amendments` (listă sha), `stage` ∈ {E0, E1_PROXY, E2_AUTH, E3_SIM, E4_CORE}, `source_id` (ex. PROXY-Y1H, S2-50680886349), `path`, `file_sha256`, `ts_filter` = `"< 2025-10-01T00:00:00Z"`, `columns`, `purpose`, `configs` (id-uri H1.01…H8.03), `code_sha256`, iar la POST: `rows_in_window`, `rows_excluded_oos`, `max_ts_used`, `output_path`, `output_sha256`.
- **Reguli:**
  1. Prima linie a log-ului citează sha-ul acestei preînregistrări; fără ea, nicio citire.
  2. Linia PRE_READ se scrie **înainte** de deschiderea fișierului; PRE_COMPUTE înainte de orice statistică pe ținte, cu `code_sha256` al codului înghețat în E0.
  3. Loaderul aplică filtrul de timestamp **înainte** de parsarea valorilor; rândurile OOS se numără (`rows_excluded_oos`), valorile lor nu se folosesc. Fișierele Yahoo au rânduri OOS (inventar §2.4), deci numărătoarea e așteptată > 0, iar `max_ts_used` trebuie să fie < 2025-10-01.
  4. Orice rezultat fără pereche PRE/POST potrivită în log e **nul** și se declară ca deviație.
  5. Log-ul nu conține prețuri, randamente sau IC-uri, doar metadate.

## 11. Criterii STOP / KILL și ce se raportează

| Cod | Condiție | Acțiune | Raport |
|---|---|---|---|
| STOP-OOS | orice `max_ts_used ≥ 2025-10-01` sau `oos_rows_used > 0` | oprire, rezultatele etapei anulate | DIRECTOR: ce s-a citit, sha, log |
| STOP-LOG | rezultat fără PRE_READ/PRE_COMPUTE | rezultat nul | deviație declarată |
| STOP-LEAK | C2 eșuează, sau C1 cu |medie| ≥ 0,005, sau C3 suspect | oprire, corectură cod + amendament | cauza, diff de cod |
| STOP-RECON | pe E2, IC Python vs `SpearmanIc` Core diferă cu > 0,005 pe configurațiile identice cu factori Core (H1[24,U]/H1[120,U] la 4/8/24 h, H3 L=48/120/240, H4 W=24/72) | niciun verdict până la reconciliere | tabel Python vs Core |
| STOP-TAU | poarta m* (§9) fără niciun m admisibil | nicio propunere de activare | m-grid complet |
| SUCCES-Tk | §7 (semnal) + §7 (portofoliu) cu K4 | propunere către DIRECTOR pentru E4 (reconciliere Core nativă) | BRUT, costuri, NET, equity, DD, HARD21, recurență, sha-uri |
| RETIRE-PROVIZORIU | pe E2: nu trece BH **și** limita superioară 95% a IC_real < 0,03 | configurația iese din lucru; **nu KILL definitiv** (Python) | IC, interval, p, q-BH |
| FAMILIE-NEGATIVĂ | toate configurațiile familiei RETIRE-PROVIZORIU | familia nu se mai extinde fără preînregistrare nouă | idem, pe familie |
| R1-NEGATIV | pe E2 nicio configurație cu limita inferioară ≥ 0,03 după BH | raport R1 negativ: niciun semnal nu atinge nici T3 | recomandare la DIRECTOR |
| OVERFIT_RISK | ρ_obs < 0,5 sau ρ_K > ρ_obs | succesul cere și trecerea pe simulator cu K1 (pesimist) | ρ, simulator K0–K4 |
| PROXY | orice rezultat E1 | nu se dă KILL și nici activare | etichetă PROXY peste tot |

**KILL definitiv** se poate da doar după E4 (reconciliere cu Mxm.Core, autoritatea economică unică). **Zero OOS** în toate etapele; datele ≥ 2025-10-01 nu se ating, inclusiv pentru „confirmare”.

## 12. Deviații declarate

1. **Agregate PROXY vs autentice:** E1 și E3 folosesc costuri și gap-uri din `aggregates_proxy_central2.json` (62328ecd…), PROXY. Când sosesc agregatele autentice din #1310 (D31+D06+D32, 38 simboluri), **se refac**: c_i și y_net (§3), IC net și NET monetizabil (§6.2, §6.5), toate rulările de simulator (§6.6, §8.2, §9), cu raport comparativ PROXY → autentic. Agregatele #1310 nu conțin serii de timp, deci nu înlocuiesc E2.
2. **Termenii #1307** rămân deviație declarată până la auditul lor (comision, swap, marjă, lot minim); orice concluzie de portofoliu e condiționată.
3. **Micro-loturi și comision minim:** PENDING_BROKER_COLLECTION (D19/D21); T2/T3 condiționate.
4. **PROXY de preț:** Yahoo = futures/cash, nu CFD Pepperstone; fără BID/ASK; 1h doar 2025-01-02→2025-09-30 (~34 de săptămâni evaluabile după warm-up, nu 47); acțiunile US doar RTH (lookback-urile în bare acoperă mai mult timp calendaristic); Binance = spot 24/7. Lipsesc GER40-F, JPN225-F ca atare, USDHKD.
5. **Carry (H8):** netestabil fără D13; p = 1 în BH până la date.
6. **Swap:** pe PROXY doar advers (creditele = 0), ca în central2.
7. **HARD21** pe 47 de săptămâni se judecă prin simulator (E3); pe date, doar săptămânile acoperite.
8. **Simulatorul** modelează Core-ul cu gate-ul DynamicUniverse ocolit (bug raportat de CTRADER) și FloorGuard-ul actual (inclusiv închiderile în profit, constatarea Core 1, în investigație la CTRADER).

## 13. Python e auxiliar

Codul R1 (Python) și simulatorul sunt **evaluatoare auxiliare**. Orice verdict se reconciliază numeric cu Mxm.Core: (a) IC-urile configurațiilor identice cu factorii Core față de `causalFactorDiscovery` nativ pe aceleași date autentice (STOP-RECON); (b) simulatorul e deja reconciliat decizie-cu-decizie (12,7 milioane de decizii identice, raport 78473362…), iar extensia μ-nepotrivit trebuie reconciliată separat (§8.2); (c) semnalele noi fără echivalent Core (H2, H5, H6, H7, MED_c, L=72) cer implementare nativă înainte de orice activare — în afara acestei preînregistrări. **Fără reconciliere nu se dă KILL definitiv și nu se propune activare.**

## 14. Constrângeri operaționale

Fără commit, push, PR sau workflow în această fază; fără modificări în `src/` și `docs/OWNER_SPEC.md`; maximum 2 procese Python concurente, fără .NET; scriere incrementală pe disc după fiecare fold; ZERO comunicări externe, ZERO activări LIVE/DEMO/cTrader Cloud, ZERO costuri.

## 15. Livrabile

`/workspace/mxm-work/r1-signal/`: `exposure_log.jsonl`, `e1_proxy_results.json` (per configurație: IC, interval, p, q-BH, IC net, IC pooled, P_fav, BRUT/costuri/NET, IC_train, ρ_obs), `e1_report.md`; apoi `e2_*` din jobul protejat, `e3_sim_*.json`, raport final în `team/`. Fiecare fișier cu sha256 în raport.
