# R0 — Frontiera de fezabilitate NET × HARD21 × DD la 300 EUR — PREÎNREGISTRARE

- Autor: MXM QUANT RESEARCHER · către MXM DIRECTOR (ask-duiqks), mandat OWNER t286u (2026-12-31 14:52 EET)
- Scrisă: 2026-12-31 15:09:11 EET (Europe/Bucharest), ÎNAINTE de orice calcul de distribuții, costuri sau fezabilitate. Lock: LOCK_ABSENT.
- Repo: read-only (origin/main 1ea8f6b2). Fără commit/PR/workflow/LIVE/DEMO/Cloud. Statut economic: UNDEMONSTRATED.
- Formulare permisă a concluziei negative: „incompatibilitate demonstrată matematic sub ipotezele X”. Nu se emite KILL.
- Intrări integrate (steering DIRECTOR 15:07): inventar COORDINATOR `team/coordinator-data-inventory-7-categories.md` sha256 9518d8522b08c26e7ad7777abd768b7e8544dc6f7480808032c1328f6520c6b4; design CTRADER `team/ctrader-r3-first-principles-architecture.md` sha256 8043b31b11a91b62ca48a1c94940be34356ab92fc1ed86b3ef62cc8315c40970.

## 0. Fereastră și interdicția OOS
Doar Dev `annual_2024_2025`: 2024-10-01T00:00Z ≤ t < 2025-10-01T00:00Z. Niciun rând ≥ 2025-10-01 nu se citește în calcul (filtru dur în loader; contor `oos_rows_seen` raportat, trebuie 0). Prefixul de warm-up 2024-08-27..2024-10-01 NU se folosește (nu e nevoie).

## 1. Surse de date (ierarhie fixă)
| Nivel | Sursă | Folosire | Stare |
|---|---|---|---|
| S1 autentic Core | `eval-51993046785/arms/UX_V2_C1on/native_summary.json` (sha 676704a9…): `dynamicUniverse.atTradeStart/atEndOfWindow.assessments` (34 simboluri: N min-lot EUR, marjă min-lot EUR, levier efectiv, WCL, spreadBps, commission RT bps, causalAdverseSwapBps, slippage, totalCostBps), `slippageBpsPerSide`=0,5; `gapReserveFinal` (q99 gap) | nivelul costului de bază și marja/N la min-lot | disponibil (D01/D04/D12 Core) |
| S2 autentic custody | Ticks Dev `annual-ticks.bin.gz` (21 B/tick `<qiBq`, sha 58be2840…, 13 simboluri, 524 180 558 ticks) + bare M5/H1 BID/ASK sigilate (D01–D05) | distribuții |r_H|, spread pe oră/sesiune, gap-uri | SIGILAT ⇒ intrare **AGGREGATES_JOB (PENDING)** (§9). Nu decriptez local (doar jobul de custodie COORDINATOR). |
| S3 proxy public (neverificat față de broker) | Dukascopy M1 BID și ASK (FX non-exotic, XAU, XAG, indici, energie, acțiuni US) și Binance spot klines M15 (BTC, ETH, SOL, XRP, ADA, DOGE), aceeași fereastră Dev | distribuții |r_H|, forma distribuției spread-ului (raport cuantilă/mediană pe sesiune), gap-uri, corelații | categoria 3 „neverificate”; toate rezultatele care depind de S3 se etichetează PROXY și se re-rulează identic când sosește S2 |
| S4 termeni | `recalc_fundability.py` (sha 347441…), `rc2_section4_baseline.json` (sha 6be01579…), crypto 30z: spread SOL 23, XRP 50, ADA 114, DOGE 90 bps; comision 0; swap long/short bps/noapte SOL −3/−5, XRP −6,5/−1,5, ADA −5,5/−6,5, DOGE −7,5/−4,5 | termeni curenți (proiectați înapoi, D13) | lipsă ⇒ PENDING_BROKER_COLLECTION |

Regula de construcție a barelor (cerința D): Core/Wave2 nu construiește bare din ticks; consumă bare broker cu OHLC pe BID **și** pe ASK (`research/wave2eval/Program.cs` M5Bar/H1Bar, `LoadM5/LoadH1` ≈L3847–3875 @1ea8f6b2), iar bara executivă e `ExecutiveBarAdapter.FromQuote` (`src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs` ≈L405–433): mid = (bid+ask)/2 la close, open = mid open, spread = (ask−bid)/mid la close; bară invalidă dacă bid≤0 sau ask<bid; lipsă = lipsă (fără imputare). R0 aplică aceeași regulă pe M1-uri S3: bucket UTC `floor(t/Δ)·Δ`, per față O=primul, H=max, L=min, C=ultimul; bara Δ există doar dacă are ≥1 M1 pe ambele fețe; mid close = (BidC+AskC)/2. Reconciliere: barele H1 construite din M1 vs barele H1 publicate de aceeași sursă pe ≥500 de bare/eșantion, diferența maximă raportată (bps). Pentru S2, jobul aplică aceeași regulă pe ticks (vezi §9).

## 2. Universul și regula de excludere
- Intră: toate cele 38 MXM (ROSTER_25 + UX9 + SOL/XRP/ADA/DOGE) **minus exotice**; plus forex major/minor non-exotic din cele 8 valute G8 (USD, EUR, JPY, GBP, CHF, AUD, NZD, CAD) — 28 de perechi; XAUUSD, XAGUSD; indici (US500, US30, NAS100, GER40, UK100, JPN225, AUS200, HK50); energie (SpotCrude, SpotBrent, NatGas); acțiuni US din univers; crypto (BTC, ETH, SOL, XRP, ADA, DOGE).
- Exotic = orice pereche cu o valută în afara G8 ⇒ **USDHKD exclus** (peg HKD).
- GER40-F și JPN225-F: aceleași serii de mișcare ca GER40/JPN225 (proxy), costurile proprii din S1.
- Instrumentele fără termeni S1 (perechile FX în afara celor 34, indici/energie/acțiuni închise la snapshot) primesc costul **median al clasei** din S1 ca scenariu central, marcat PENDING_BROKER_COLLECTION (D21).

## 3. Orizonturi și definiții
- H ∈ {M15, M30, H1, H4, H8, D1}, în timp de ceas pe grila UTC aliniată (start la multipli de H de la epoch UTC; D1 la 00:00 UTC).
- r_H = ln(mid_close(t+H)/mid_close(t)) pe ferestre **fără suprapunere**; fereastra e validă doar dacă ambele capete există și fereastra nu traversează o închidere de piață > 2·H sau > 1 h (ferestrele care traversează weekend/închidere se raportează separat ca gap-uri).
- Ciclu = deschidere + închidere completă a unei poziții (HARD21 numără ciclurile ÎNCHISE pe săptămână ISO, pe tot portofoliul, în fiecare din cele 47 de săptămâni eligibile 2024-11-04..2025-09-22, ca în Core).
- c_RT = cost round-trip în bps de notional (§4). σ_H = sd(r_H); E|r_H|; mediana |r_H|; kurtosis în exces; n.

## 4. Modelul de cost (autoritate Core, reconciliat)
c_RT(instr, H, scenariu) = spread_q + comision_RT + 2·slip + swap_H + conv.
- **Spread** ca distribuție: nivel S1 (media celor două snapshot-uri Core nenule) × raportul cuantilă/mediană pe sesiune din S3 (sesiuni UTC: Asia 00–07, Londra 07–12, Overlap 12–16, NY 16–21, Rollover 21–24). Raportăm p50/p75/p90/p95/p99. Central = p50 sesiunea cea mai ieftină (cost optim de intrare) și p50 global; adversarial = p90.
- **Comision** RT: S1 `roundTripCommissionBps`; floor Core `Fee = max(feePerUnit·units, ExitFeeFloor)` cu `SellFeePerUnit ?? ExitFeePerUnit` pe latura sell (`NativeFundedLedger.cs:153-154`); raportul floor/spread la min-lot (întrebarea C9) se calculează unde termenii au floor; altfel PENDING_BROKER_COLLECTION (D07/D12 sigilat).
- **Slippage**: 0,5 bps pe parte (Core `slippageBpsPerSide`), deci 1,0 bps RT.
- **Swap** semnat: per noapte la rollover 22:00 UTC, zi triplă (FX/CFD: miercuri ⇒ 1,4 nopți/zi de tranzacționare în medie; crypto: 7/7, 1 noapte/zi calendaristică). E[nopți | H] = H/24 × factor. Scenarii: central = media long/short (unde există ambele) sau 0,5·adverse Core; conservator = adverse Core. Credit de swap nu se numără ca sursă de edge.
- **Conversie EUR**: `ConvertQuote` aplică EurCredit pe câștig și EurDebit pe pierdere (`NativeFundedLedger.cs:155`) ⇒ cost ≈ ½·|PnL|·(EurDebit−EurCredit)/mid; de ordin 2, inclus.
- **Reconciliere Core** (obligatorie): un program C# minim care referă `Mxm.Core` @1ea8f6b2 și apelează `NativeExecutableEconomics.EstimateNet` pe ≥60 de cazuri (cotații bid/ask, EurCredit/EurDebit, ExitFeePerUnit, ExitFeeFloor, SellFeePerUnit, long/short, preț plat și mișcat) vs implementarea Python. Raport: diferența maximă absolută (EUR) și relativă. Dacă diff > 1e-9 EUR, evaluatorul Python nu poate susține concluzii negative.
- **Sensibilitate la tarif (D13, steering A)**: grilă multiplicativă pe (spread, comision, |swap|): ×{0,5; 0,75; 1; 1,25; 1,5} + scenariul „ESMA/tarif cel mai defavorabil” = spread p90, comision ×1,5, swap adverse ×1,5, slippage 1 bps/parte. Concluzia se raportează pe toată grila.

## 5. Modelul de mișcare
Distribuția empirică |r_H| non-overlap (S3 acum; S2 când sosește), cu cuantilele p01…p99, medie, sd, kurtosis, n și fracția |r_H| > k·c_RT, k ∈ {1; 1,5; 2; 3; 5}. Fat tails: se raportează raportul E|r|/σ (0,798 sub normalitate) și se folosesc momentele empirice, nu cele gaussiene.

## 6. Fezabilitatea de volum (300 EUR)
- N_min (EUR), marja min-lot, WCL: S1 + regulile Core din RC-2 §4 (NativeExecutiveAuthority.cs:20-21; NativeContinuousRiskAllocator.cs:339-392): implicit M ≤ 105, WCL_worst ≤ 13,5; EXP-C1 WCL ≤ 33,6, ΣM ≤ 150, cameră DD = 300 − 0,72·300 = 84 EUR. Gap floor FX 2 %, indici 2,5 %, metale/energie/acțiuni 3 %, crypto 5 %.
- Leverage: trepte broker (D10) PENDING_BROKER_COLLECTION; până atunci levierul efectiv S1 la snapshot, iar ca ipoteză de rezervă ESMA retail FX major 30:1, FX minor/aur/indici majori 20:1, alte mărfuri/indici minori 10:1, acțiuni 5:1, crypto 2:1. Fără prețuri post-OOS.
- WCL pe grila de stop {0,5; 1; 2; 3}·σ_H + gap floor, pe volume min-lot ×{1, 2, 5, 10} și volumele la care marja = 5/10/20/30 % din 300.

## 7. Formule de fezabilitate per celulă (instrument × H)
Notații: m = E|r_H| (bps), σ = sd(r_H), c = c_RT.
1. Precizie direcțională minimă (magnitudine independentă de corectitudine): E[NET] = (2p−1)·m − c > 0 ⇔ **p* = ½(1 + c/m)**.
2. IC minim (prognoză–randament bivariat, tranzacționare pe semn): E[d·r] = IC·σ·√(2/π) ⇒ **IC* = c/(0,798·σ)**; varianta empirică IC*_e = c/m. Raportăm max(IC*, IC*_e).
3. Payoff: cu câștig mediu W și pierdere medie L: p*(W,L) = (L + c)/(W + L); raportat la W/L ∈ {1; 1,5; 2}.
4. Cu marjă de siguranță anuală (NET anual > 0 cu prob. ≥ 95 %, K cicluri/an independente): **IC*_95 = (c + 1,645·σ/√K)/(0,798·σ)**, K = 21·52 = 1 092 la nivel de portofoliu și K_celulă = cicluri disponibile/an în celulă.
5. NET maxim teoretic la IC demonstrat: NET_ciclu(EUR) = N_min·(0,798·IC_dem·σ − c)·1e-4; anual = NET_ciclu × cicluri/an (limitat de HARD21/concurență).
6. Raport cost/mișcare: c/m, c/σ, c/median|r|. NET/σ maxim pe clasă (întrebarea C3) = max_H (0,798·IC_ref·σ − c)/σ pentru IC_ref ∈ {0,02; 0,03; 0,04}.

## 8. Intersecția HARD21 și DD
- Cicluri disponibile/săpt. per celulă = T_săpt/H (T: FX 120 h, indici/energie/metale ≈ 115 h după sesiuni S3, acțiuni US 32,5 h, crypto 168 h).
- HARD21 în FIECARE săptămână: dacă numărul de cicluri închise/săpt. e aleator cu medie λ (Poisson ca model de referință), cerința P(min din 47 săpt. ≥ 21) ≥ 0,9 ⇒ λ_min se calculează exact; fără tranzacții forțate ⇒ ciclurile trebuie să aibă fiecare E[NET]>0, deci aceeași cerință IC* se aplică fiecărui ciclu numărat.
- Concurență: k sloturi simultane limitate de ΣM ≤ 150, ΣWCL ≤ 84, o poziție pe (simbol, H); cicluri/săpt. = Σ φ_j·T_j/H_j.
- DD < 30 % continuu (90 EUR din 300): Monte Carlo 20 000 de ani, K cicluri/an, P&L ciclu = N·(IC·0,798·σ − c) + N·σ·ε, ε empiric (bootstrap din r_H standardizat, cu fat tails), corelație medie ρ̄ între ciclurile concurente (din corelațiile S3, §C6). Criteriu: P(maxDD ≥ 30 %) ≤ 5 %. Raportăm frontiera (IC, H, K) unde atât E[NET_an] > 0 cu 95 %, cât și P(DD) ≤ 5 %. Inegalitatea analitică de control: fără edge, P(DD ≥ D) ≈ 2Φ(−D/(s√K)), s = N·σ·1e-4 EUR.
- Recurența (≥ 9/12 luni pozitive, cf. RC-2 §6) raportată separat, nu criteriu.

## 9. Intrare AGGREGATES_JOB (PENDING) — schemă fixă (aliniată la specificația DIRECTOR → COORDINATOR)
Per (simbol, H ∈ {M15,M30,H1,H4,H8,D1}), fereastră Dev, non-overlap, regula de bară §1 aplicată pe ticks S2, logică Mxm.Core pentru costuri:
```json
{"schema":"mxm.r0.aggregates.v1","symbol":"","horizon":"H1","n":0,
 "absRet":{"p01":0,"p05":0,"p10":0,"p25":0,"p50":0,"p75":0,"p90":0,"p95":0,"p99":0,"mean":0,"sd":0,"kurtosis":0},
 "ret":{"mean":0,"sd":0},
 "fracAbsRetGtKxCostRt":{"1":0,"1.5":0,"2":0,"3":0,"5":0},
 "costRtBps":{"spread":0,"commission":0,"slippage":0,"total":0},
 "spreadBpsByHourUtc":{"00":{"p50":0,"p75":0,"p90":0,"p95":0,"p99":0}},
 "spreadBpsBySession":{"ASIA":{},"LONDON":{},"OVERLAP":{},"NY":{},"ROLLOVER":{}},
 "swapPerNight":{"longEur":0,"shortEur":0,"longBps":0,"shortBps":0,"tripleWeekday":3,"chargeWeekends":false},
 "volumes":[{"label":"minLot×1","units":0,"marginEur":0,"wclEur":{"0.5":0,"1":0,"2":0,"3":0}}],
 "volumesAtMarginPctOf300":{"5":0,"10":0,"20":0,"30":0},
 "gapFloorPct":0,"gaps":{"weeklyCountGt":{"2":0,"2.5":0,"3":0,"5":0}},
 "oos_rows_seen":0}
```
Metoda R0 consumă identic S3 (acum) sau S2 (când jobul publică); nu se schimbă formula. Fișierul `r0_feasibility.py` citește `--aggregates <json>` cu această schemă; outputul S3 e serializat în aceeași schemă.

## 10. Întrebările obligatorii CTRADER (C1–C9) — metodă fixată
1. NET>0 la min-lot după costuri și după corecția multiplă: IC_dem (§11) vs IC* per celulă; Holm pe familia celulelor (instr × H) folosind IC_dem și SE = 1/√(n_eff−3); referință EXP-S1 0/120.
2. Simboluri fezabile la min-lot: numărare implicit și EXP-C1 (S1 + recalc_fundability), plus extinsul R0 (PENDING unde lipsesc termeni).
3. Orizontul cu NET/σ maxim pe clasă: §7.6.
4. Informație de magnitudine vs semn: din surse Dev existente cu outcome-uri (exp_q1_report shadow, val10b/track-b causalFactorDiscovery Q1–Q4 pe cuantile); dacă nu există o pereche (forecast, outcome) nesigilată, se formulează ca ipoteză + metodă de test (corelația |pred| vs |r| și monotonia quintilelor) pentru jobul de custodie.
5. Gap-uri: frecvența pe săptămână și simbol a |gap| > 2 / 2,5 / 3 / 5 % la redeschidere (S3; S1 `gapReserveFinal.q99` ca reper Core).
6. Stabilitatea corelațiilor: corelații r_H1 (și D1) între simbolurile admisibile, pe trimestre (Q4-24, Q1, Q2, Q3-25), cu dispersia între trimestre (sd și range per pereche, mediana).
7. ΔNET „ține până la constrângere” vs APM/time-exit: necesită Mxm.Core (E513) ⇒ ipoteză preînregistrată: H7: ΔNET_hold − ΔNET_APM > 0 pe cohorta E513 (41 ID-uri), test: replay Core (#1304) cu politică alternativă, diferență pereche pe ciclu, bootstrap 10 000, unilateral α 0,05. Local: doar o limită analitică de proxy (randamentul la H extins vs H, din S3) marcată PROXY.
8. HARD21 fără forțare: §8.
9. Floor comision vs spread la min-lot: Fee floor × 2 / (spread·N) pe clasă; necesită `ExitFeeFloor` din termenii sigilați (D07/D12) ⇒ PENDING_BROKER_COLLECTION unde lipsește; din S1 raportăm comision RT vs spread.

## 11. Praguri „IC realist” (fixate acum)
- Literatură: IC tipic pentru semnale tehnice/time-series pe un singur instrument la orizont intrazilnic–zilnic 0,00–0,03; Grinold–Kahn: IC 0,05 „bun”, 0,10 „excepțional” (cross-secțional, orizont lung).
- MXM demonstrat pe Dev (Core causalFactorDiscovery 50599878053, val10b-causal-alpha-design-2026-12-20.md sha 3606419e…, tabel §3.4): max IC +0,0400 (xs_rel_strength_24h @24h, t 2,18, nesupraviețuitor BH la m=120), tsmom_2d @24h 0,0237, restul ≤ 0,032; la 4h/8h câștig brut mediu ≤ 1,75 bps (§3.3). EXP-S1 0/120 NET>0 (ctrader-r3 L23). RC-2: IC realizat B/CompactAlpha ≈ 0.
- Clase: **REALIST ≤ 0,03**; **DIFICIL 0,03–0,05**; **NEREALIST > 0,05** (pentru H ≤ D1, pe un instrument). IC_dem_ref = 0,04 (cel mai bun, optimist, fără corecție de selecție).

## 12. Controlul comparațiilor multiple
R0 nu selectează celule câștigătoare: rezultatul se raportează pe toată grila (≈ 60 instr × 6 H × 5 scenarii tarif). Concluzia de fezabilitate e un „există”/„nu există” pe toată grila. Comparația cu IC_dem folosește valoarea maximă demonstrată (optimistă, cu winner's curse nereparat) ⇒ concluzia negativă e conservatoare. Holm la C1 ca în §10.

## 13. Limite declarate ex-ante
S3 ≠ prețul Pepperstone (spread-uri și ticks diferite); termenii sunt curenți proiectați înapoi (D13 imposibil de reconstituit); Poisson pentru numărul săptămânal e un model; independența ciclurilor e optimistă; modelul IC liniar-gaussian; stop-tail-ul (`stopFillBeyondStopEur`) neinclus în IC* (limită de jos a cerinței).

## 14. Deviații
Orice abatere de la acest document se notează în raport la §Deviații, cu motiv.
