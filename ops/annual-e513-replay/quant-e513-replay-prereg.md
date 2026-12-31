# QUANT — Preregistrare: replay nativ E513 pe cele 41 de ID-uri (ieșire de scenariu vs traiectorie gestionată)

- Autor: MXM QUANT RESEARCHER · 2026-12-29 ~09:25 EET (ora Europe/Bucharest) · TRUTH MODE
- Stare: **PREREGISTRAT, NERULAT.** DIRECTOR deblochează rularea abia după push-ul #1301. Orice abatere ulterioară se raportează ca abatere, nu se rescrie preregistrarea.
- Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la scriere.
- Bază: `team/quant-e513-forecast-vs-realized-cause.md` (sha256 `6cd74cefcfcf64bc1cc21be79e3efd43e4cde6b71f5b9b04efa2a48b26058879`) și `team/quant-e513-static-close-path-check.md`.
- Motor: AnnualMonetaryBook (research, `DECLARED_CURRENT_TERMS_MODEL_REPLAY`), nu motorul de portofoliu Mxm.Core. Rezultatul nu califică și nu descalifică produsul. **Niciun verdict KILL.**

## 1. Populația (fixată)
- Brațul ANNUAL_PATH_CALIBRATED, rularea 49748176630. Feedback blob `12d6725dead5caa9aee1235d9c1afd39e7be5eb3`, închideri blob `ac4479dc20cbe76891afcdf9b7863d3f9555863a`.
- Cohorta: `OpenedAt < 2024-10-16T00:00:00Z` ⇒ 41 ID-uri. Zero OOS (nimic după 2025-10-01; fereastra folosită este 14–15 oct 2024, iar contrafactualul poate citi cotații doar până la ieșirea contrafactuală, oricum în oct 2024).
- Grupuri după motivul terminal (fragmentul `CompletesRoundTrip`):
  - G_UNK: CURRENT_MONETARY_SOURCE_UNKNOWN, n=18 (14 pe cotație stale + 4 pe FX/comision indisponibil: P19951, P20296, P20365, P22188);
  - G_ECO: MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE, n=6;
  - G_TGT: FORECAST_MONETARY_TARGET_REACHED, n=16;
  - G_PROT: PROJECTED_GLOBAL_HELD_PENDING_PROTECTION, n=1 (P20507), raportat separat, nu intră în testul primar.
- Valori de referință deja reproduse: prognoză NET la revalidare 60,991239; BRUT 17,025785; costuri 9,758737; swap 0; NET 7,267048. Decalaj prognoză − NET = 53,724192. Pe G_UNK + G_ECO: decalaj 59,371967.

## 2. Contrafactualul (regula de ieșire a scenariului)
Pentru fiecare ID, de la fill-ul real (același preț de intrare, aceleași Units, aceiași termeni declarați):
- se urmărește traseul executabil real ulterior;
- ieșire la **STOP** (stopul inițial al ofertei, cu precedență nefavorabilă în aceeași bară), la **TARGET** (ținta inițială, doar dacă e permisă economic, ca în `JointPathOpportunity.PathDistribution` L107–109) sau **TERMINAL** la `AuthorityEnd` (sfârșitul orizontului de 1 h);
- semantica de rezolvare = `NativeJointPathOpportunity.Resolve` (`src/Mxm.Core/NativeJointPathOpportunity.cs@970d6477` L35–64), aplicată pe datele reale, nu pe scenariile analoge;
- gestiunea realizată (închideri pe sursă necunoscută, închideri economice, reduceri parțiale, reînnoiri de succesor) este **dezactivată** în contrafactual;
- protecțiile globale de portofoliu (DD) rămân active: nu se relaxează nicio protecție. Dacă o protecție globală ar închide contrafactualul, ciclul se marchează și se raportează separat.
- Rezoluția datelor: dacă traseul real e disponibil doar pe bare M15, ordinea stop/țintă în aceeași bară urmează regula nefavorabilă din `Resolve`. Se raportează câte cicluri sunt ambigue intrabar.

## 3. Ipoteze
- **H0 (politica de ieșire nu explică decalajul):** pe G_UNK ∪ G_ECO, aplicarea regulii de ieșire a scenariului nu schimbă material NET-ul față de traiectoria gestionată. Formal: limita inferioară a IC 95% pentru ΣΔ ≤ 0 **sau** R < 0,50 (definiții în §4).
- **H1 (politica de ieșire explică partea principală):** pe G_UNK ∪ G_ECO, ΣΔ > 0 cu limita inferioară IC 95% > 0 **și** R ≥ 0,50.
- Rezultat intermediar (0 < R < 0,50 cu IC > 0): contribuție parțială; cauza principală rămâne mixtă.

## 4. Metrici
- Per ciclu: **Δ_i = NET_i(regulă scenariu) − NET_i(gestionat)**, în EUR, cu NET calculat identic (aceleași costuri de intrare/ieșire, swap semnat).
- Primară: **ΣΔ pe G_UNK ∪ G_ECO** (n=24) și fracția recuperată
  **R = ΣΔ(G_UNK ∪ G_ECO) / [Σ prognoză revalidare − Σ NET gestionat](G_UNK ∪ G_ECO) = ΣΔ / 59,371967.**
- Secundare, raportate separat, fără rol în decizie:
  - ΣΔ pe G_UNK (n=18), cu subîmpărțirea 14 stale / 4 FX;
  - ΣΔ pe G_ECO (n=6);
  - ΣΔ pe toată cohorta (n=41);
  - descompunerea fiecărui Δ în BRUT, spread, comision, slippage, conversie, swap;
  - cauza de ieșire contrafactuală (STOP/TARGET/TERMINAL) per ciclu.
- IC: **bootstrap pe cicluri**, 10 000 de reeșantionări cu revenire, seed 513, interval percentil 95%. Sensibilitate: bootstrap pe clustere (ora cererii `RequestedAt`, 31 de clustere), pentru că ciclurile din aceeași oră sunt dependente.

## 5. Criteriu de respingere (fixat numeric)
H0 se respinge în favoarea H1 numai dacă **toate** condițiile sunt îndeplinite:
1. limita inferioară a IC 95% bootstrap pe cicluri pentru ΣΔ(G_UNK ∪ G_ECO) > 0;
2. R ≥ 0,50, adică ΣΔ(G_UNK ∪ G_ECO) ≥ 29,685984 EUR;
3. placebo-ul (§6) trece;
4. reconcilierea (§7) trece.

H0 nu se respinge dacă limita inferioară ≤ 0 sau R < 0,50. Dacă placebo-ul sau reconcilierea eșuează, rezultatul este **NEINTERPRETABIL** (implementare contrafactuală invalidă), nu confirmare și nu infirmare.

## 6. Controale
- **Placebo principal:** ciclurile din G_TGT închise pe țintă **înainte sau la** `AuthorityEnd`, fără reducere parțială: **n=6** (P20661, P20876, P21010, P21277, P21672, P21998). Pentru ele, regula scenariului și traiectoria gestionată ies la aceeași țintă, deci Δ trebuie să fie ≈ 0.
  - Trece dacă |Δ_i| ≤ 0,01 EUR pentru fiecare dintre cele 6 și |ΣΔ| ≤ 0,05 EUR.
- **Placebo secundar, descriptiv:** celelalte 10 cicluri G_TGT, închise pe țintă după `AuthorityEnd` (orizont reînnoit prin succesor) sau cu reducere parțială (P19542, P19681). Aici Δ nu trebuie să fie 0, pentru că regula scenariului închide la TERMINAL la 1 h. Se raportează, nu decide.
- **Control de reproducere:** traiectoria gestionată recalculată trebuie să reproducă NET-ul din feedback pentru toate cele 41 (toleranța §7).
- **Control de volum:** Units contrafactual = Units la fill, pentru toate cele 41.

## 7. Reconcilierea cu Mxm.Core
- Pentru fiecare ciclu, în ambele brațe: **NET = BRUT − spread − comision − slippage − conversie + swap**, unde BRUT este mișcarea mid-to-mid, iar conversia este reziduul FX (`NativeExecutableEconomics.ClosedPriceMoney`, L104–122; `NativeFundedLedger.cs` L449–455).
- Toleranță declarată: **1e−6 EUR** per ciclu și pe sume.
- Brațul gestionat trebuie să reproducă feedback-ul: BRUT 17,025785, costuri 9,758737, swap 0, NET 7,267048, toleranță 1e−6 EUR.
- Orice script auxiliar Python declară diferențele față de Mxm.Core și le reconciliază numeric. Calculul monetar se face cu primitivele Mxm.Core (ledger/economics), nu cu o reimplementare Python.
- Diferențe declarate față de Mxm.Core ca motor: decizia de intrare, prognoza JointPath, calibrarea și gestiunea sunt AnnualMonetaryBook research.

## 8. Cum se face concret replay-ul (când DIRECTOR îl deblochează)
1. **Cod/harness:** un harness separat, în afara repo-ului de lucru al altora, de ex. `/workspace/mxm-work/mqr75-e513/replay/`, care compilează `research/AnnualMonetaryBook` din `970d6477` (sau din main, dacă fișierele relevante sunt identice; se verifică blob-urile) împreună cu `src/Mxm.Core` ca referință de proiect. Contrafactualul se implementează ca **post-procesare read-only** peste traseul real al fiecărui ID, folosind `NativeJointPathOpportunity.Resolve` și decontarea ledger-ului. Nu se modifică `src/Mxm.Replay` și `src/Mxm.Cloud`.
2. **Unde rulează:** local pe box, cu `/workspace/tools/dotnet` (SDK 10.0.405). Fără GitHub Actions, fără `workflow_dispatch`, fără push.
3. **Intrări:** fișierele asamblate ale rulării anuale, cu hash-urile din `030ae7d0:evidence/annual-donor-consolidation/input-binding.json` (`annual-ticks.bin.gz` `58be2840…d306`, `m15.json` `10729a56…5cdc`, `terms.json` `737eaea2…a661`, `currency-graph.json` `2e91dff0…3652`, `cycle-bank.json` `8e4e6efd…acef`). Dacă nu sunt disponibile în clar local, restaurarea se face numai prin job-ul de custodie al COORDINATOR-ului, la decizia DIRECTOR. Eu nu decriptez și nu construiesc o cale paralelă. Verificare făcută acum: copiile `annual-ticks.bin.gz` găsite în `/tmp` au alt hash (`e4b65b48…50b1`), deci **nu** sunt intrarea anuală.
4. **Interdicții:** zero OOS, zero LIVE/DEMO/cTrader Cloud, zero ordine, zero dispatch, zero costuri suplimentare.
5. **Ieșiri:** tabel per ID (NET gestionat, NET scenariu, Δ, cauză contrafactuală, componente BRUT/costuri/swap), sume pe grupuri, IC bootstrap, verdict conform §5, sha256 ale ieșirilor.

## 9. Raportare
Separat: BRUT, costuri (spread/comision/slippage/conversie), swap semnat, NET, pentru brațul gestionat și pentru contrafactual; equity/DD doar ca informație de cohortă. Etichete: DEMONSTRAT / IPOTETIZAT / NEINTERPRETABIL.
---

## 10. Amendament A1 — braț secundar PRODUCTION_LIKE (2026-12-29 ~09:35 EET)

- Cerere: DIRECTOR, după acceptarea verificării statice `team/quant-e513-static-close-path-check.md` (sha256 `e41c80dca118ac98c8991c5821866cdb21bd31e7f1ee74bd7d46c08861161768`).
- Stare: **PREREGISTRAT, NERULAT.** Amendamentul este scris înainte de orice rulare. §1–§9 rămân neschimbate. Brațul primar (regula de ieșire a scenariului), H0/H1, criteriul din §5, placebo-ul din §6 și toleranța din §7 **nu se modifică**.
- Brațul PRODUCTION_LIKE este **SECUNDAR și DESCRIPTIV**. Se raportează separat și **nu intră** în criteriul H0.

### 10.1 Definiție pe grupuri

Reguli comune pentru toate grupurile, de la fill-ul real (același preț de intrare, aceleași Units, aceiași termeni declarați):
- **Sursă necunoscută / cotație stale / FX lipsă:** poziția **nu** se închide. Se aplică `continue` / HOLD, ca în producție:
  - Core: `NativeFundedLedger.cs@c2fdf9ff` L156–160 și L167–168 (marcaj necunoscut ⇒ poziția păstrată); `NativeUnifiedPortfolioEngine.Protection.cs` L71; `EurGeneral.cs` L490–492;
  - Replay: `CleanSlateReplayRunner.cs@c2fdf9ff` L625–626, L707–708, L1189 (`continue` la bară lipsă);
  - Cloud: `CleanSlateCloudStatelessAdapter.cs@c2fdf9ff` L1407 (`continue`), L1475–1483 (`TryManagementBar` revine la ultima bară cunoscută și cere `EurPerUnitPerPrice > 0`), L1410–1413 și L1426–1429 (HOLD la stare nereconstruită).
  - Valuarea pe durata necunoscutului folosește **ultima cotație validă**; nu se fabrică prețuri.
- **Ceas orar AnnualMonetaryBook:** închiderea economică `ManageJointCapital` / `ECONOMIC_CONTINUATION` (`Program.cs@970d6477` L482; `JointCycleCapital.cs@970d6477` L476, L519) este **dezactivată**.
- **Stop:** `STOP_LOSS` din `CleanSlateReplayRunner.cs` L637–658. Long: stop atins dacă `bidLow <= StopPrice`; short: dacă `askHigh >= StopPrice`. Fill la stop, cu gap-through la open și slippage advers (L643–657). Stopul folosit este stopul inițial al ofertei AnnualMonetaryBook pentru acel ID.
- **Țintă:** CleanSlate **nu are** ieșire pe țintă de model. În `CleanSlateReplayRunner.cs` motivele de ieșire sunt `STOP_LOSS` (L249), `HORIZON_EXIT` (L250), `FLOOR_GUARD` (L251) și motivele gestiunii active. `TakeProfit` apare în Cloud doar ca protecție broker raportată (`MxmCloud.OperationalRecovery.cs` L70–73). În PRODUCTION_LIKE **nu** se aplică ieșire pe țintă.
- **Orizont:** `HORIZON_EXIT` când `BarsHeld >= HorizonBars` (Replay L701–710, L705; Cloud L1525–1536). Bara de decizie este H1: `DecisionBarPeriodMs = 3_600_000L` (Replay L402); Cloud `BarPeriodMs = 3_600_000L` (L38). `HorizonBars` = 1, pentru că oferta AnnualMonetaryBook are H=1 (1 oră). `BarsHeld` se numără pe bare H1 închise de la intrare. Ieșirea la orizont are prioritate față de un ordin activ în așteptare (Replay L1054).
- **Gestiune activă:** `CleanSlateCausalActiveManagement.EvaluatePosition` (Replay L1226; Cloud L1463), cu configurația implicită `Wave2AntiChurnConfig` (`CleanSlateCausalActiveManagement.cs@c2fdf9ff` L66–78, L132):
  - `SignalReversalMinConfidence = 0.55`, `StrongReversalOverrideConfidence = 0.80`;
  - `MinHoldingBarsBeforeEdgeClose = 2`, `MinHoldingBarsBeforeRotation = 3`;
  - `RequireNegativeResidualForEdgeClose = true`, `DegradationCloseThresholdEur = 0`, `DegradationCloseFrictionMultiple = 1.50`;
  - `MinOpportunityAdvantageEur = 0.15`, `MinOpportunityAdvantageBps = 8.0`, `MinOpportunityFrictionMultiple = 2.00`;
  - valorile implicite neînlocuite din `ActivePositionManagementConfig` (`CleanSlateActivePositionManager.cs` L68–86): `VolatilityExpansionRatio = 1.50`, `EmergencyVolatilityRatio = 3.00`, `EdgeCaptureReduceThreshold = 0.65`, `MinUnrealizedProfitForEdgeCaptureEur = 0.25`, `VolatilityReduceFraction = 0.50`, `EdgeCaptureReduceFraction = 0.50`, `EscalateDustReduceToClose = false`.
  - Ordinea regulilor în `CleanSlateActivePositionManager.Evaluate`:
    1. `ACTIVE_SIGNAL_REVERSAL` (L143–165): semnal opus, confidence ≥ 0,55 și (`HoldingBars >= 2` sau confidence ≥ 0,80);
    2. `ACTIVE_EDGE_DEGRADATION` (L169–190): `HoldingBars >= 2` și `ExpectedResidualEdgeEur < −1,50 × CloseCostEur`;
    3. `ACTIVE_OPPORTUNITY_ROTATION` (L204–278): `HoldingBars >= 3`, candidatul nu poate fi finanțat din resursele libere, dar poate fi finanțat după închidere, avantaj > 0,15 EUR, ≥ 2,00 × costul total de rotație și > 8,0 bps;
    4. reducere parțială `PARTIAL_ACTIVE_REDUCE` (L281–333) la expansiune de volatilitate ≥ 1,50 sau captură de edge (profit nerealizat ≥ 0,25 EUR și fracție ≥ 0,65), cu 50% cuantizat la pasul de volum;
    5. `ACTIVE_EMERGENCY_VOLATILITY_CLOSE` (L336–353) dacă reducerea nu respectă volumul minim și raportul de volatilitate ≥ 3,00;
    6. altfel HOLD (L374–395).
  - Edge-ul rezidual: fără semnal de gestiune, `InitialExpectedEdgeEur × max(0, HorizonBars − BarsHeld) / max(1, HorizonBars)` (CAM L143–145); cu semnal, `ComputeCausalResidualEdge` (CAM L81–103) și selecția `SelectBestManagementSignal` (CAM L106–120).
  - Execuția ordinelor active: decizie la închiderea barei H1, fill la **open-ul barei următoare**, în fereastra `[closeTime, closeTime + H1)`, altfel ordin neexecutat (Replay L1044–1052, L1066–1072). Long iese la BidO, short la AskO, cu slippage separat.
- **Protecție globală:** `FLOOR_GUARD` (Replay L678–693, L736–748; DD < 30%, L11) rămâne activ. Nu se relaxează nicio protecție.

Pe grupuri:
- **G_UNK (18):** la momentul în care traiectoria gestionată a închis pe `CURRENT_MONETARY_SOURCE_UNKNOWN`, PRODUCTION_LIKE păstrează poziția (HOLD pe ultima cotație validă). Apoi poziția iese după regulile CleanSlate de mai sus: stop, HORIZON_EXIT la 1 bară H1, reversal, degradarea edge-ului, rotație, reduceri, FLOOR_GUARD.
- **Cele 4 cazuri FX/comision (P19951, P20296, P20365, P22188):** cotația directă era validă, dar lipsea valuarea în EUR (FX sau ruta de comision). PRODUCTION_LIKE face HOLD, fără decizie de gestiune cât timp `EurPerUnitPerPrice` nu e valid (Cloud L1407, L1480). Stopul se verifică pe cotația directă dacă aceasta există. Valuarea și eventuala decontare se fac la **prima sursă validă** ulterioară, la prețul executabil de atunci. Momentul primei surse valide se raportează per ID.
- **G_ECO (6):** fără închidere economică la ceas. Aceleași reguli CleanSlate: stop, HORIZON_EXIT, reversal, degradare, rotație, reduceri, FLOOR_GUARD.
- **G_TGT (16):** comportament declarat: PRODUCTION_LIKE **nu** închide pe țintă, pentru că CleanSlate nu are această ieșire. Poziția continuă până la prima regulă CleanSlate aplicabilă. Pentru cele 6 cicluri placebo din §6, Δ_prod nu trebuie să fie ≈ 0 și nu se interpretează ca placebo.
- **G_PROT (1, P20507):** comportament declarat: închiderea vine din protecția globală de portofoliu, care rămâne activă. PRODUCTION_LIKE păstrează închiderea realizată dacă declanșatorul global este atins la același moment. Dacă protecția globală CleanSlate (FLOOR_GUARD) nu s-ar declanșa la același moment, se aplică regulile CleanSlate și diferența se raportează.

### 10.2 Metrici (descriptive)
- Per ciclu: **Δ_prod_i = NET_i(PRODUCTION_LIKE) − NET_i(gestionat)**.
- Per ciclu: **decalaj_prod_i = prognoză_i (MeanEur la revalidare) − NET_i(PRODUCTION_LIKE)**.
- Raportate pe G_UNK (cu 14 stale / 4 FX separat), G_ECO, G_UNK ∪ G_ECO, G_TGT, G_PROT și pe toată cohorta (41).
- IC: bootstrap pe cicluri, 10 000 reeșantionări, **seed 513**, percentil 95%; sensibilitate pe clustere `RequestedAt`, ca în §4.
- Descompunere BRUT / spread / comision / slippage / conversie / swap pentru PRODUCTION_LIKE.
- Motivul și momentul ieșirii PRODUCTION_LIKE per ID.
- **Niciun prag de decizie.** Rezultatele PRODUCTION_LIKE nu confirmă și nu infirmă H0.

### 10.3 Limite declarate și aproximări
- **Semnalele de gestiune CleanSlate** (`ManagementSignals`, CAM L11–12) provin din setul executiv CleanSlate/MhTsr. AnnualMonetaryBook nu le produce. Aproximare preregistrată: fără semnal de gestiune, edge-ul rezidual este decay-ul orizontului (CAM L143–145), iar `CurrentSignalDirection` rămâne direcția poziției (CAM L141), deci reversal-ul nu se declanșează. Se raportează ca aproximare, nu ca paritate.
- **Candidații de rotație** sunt construiți de suprafața CleanSlate (CAM L14–16, L192–196) și depind de marja/riscul liber al portofoliului CleanSlate. Aproximare: rotația se evaluează numai dacă se pot reconstrui candidații și resursele libere din evidența anuală la același ceas; altfel rotația este **dezactivată** și se raportează ca nereprodusă.
- **`InitialExpectedEdgeEur`** nu există în AnnualMonetaryBook. Aproximare: prognoza NET la revalidare a ID-ului (MeanEur), declarată ca proxy.
- **Volatilitatea** pentru reduceri: `CurrentVolatilityBps` aproximat din intervalul barelor H1 disponibile, aceeași formulă pentru toate ID-urile; dacă nu se poate calcula, reducerile pe volatilitate sunt dezactivate și se raportează.
- **Stopul** folosește nivelul de stop al ofertei AnnualMonetaryBook; CleanSlate își calculează propriul stop la intrare. Diferență declarată.
- **Bare H1 vs tick-uri:** AnnualMonetaryBook rulează pe tick-uri. Barele H1 pentru HORIZON_EXIT și gestiune se construiesc din intrările anuale verificate; regula de construcție se raportează.
- **Portofoliul:** PRODUCTION_LIKE este un contrafactual **per ciclu**, nu o resimulare a portofoliului CleanSlate. Interacțiunile de capital dintre cicluri nu sunt reproduse.
- Orice regulă care nu poate fi reprodusă se raportează ca atare; nu se înlocuiește cu o regulă favorabilă.

### 10.4 Reconciliere
- Aceeași identitate și toleranță ca în §7: NET = BRUT − spread − comision − slippage − conversie + swap, **1e−6 EUR** per ciclu și pe sume, cu primitivele Mxm.Core.
- Dacă reconcilierea PRODUCTION_LIKE eșuează, brațul secundar se marchează NEINTERPRETABIL, fără efect asupra brațului primar.

### 10.5 Intrări
- COORDINATOR restaurează intrările anuale prin job-ul de custodie; `annual-ticks.bin.gz` trebuie să aibă sha256 `58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306`, iar celelalte fișiere hash-urile din `030ae7d0:evidence/annual-donor-consolidation/input-binding.json` (§8).
- **La primire, înainte de orice rulare**, se verifică sha256 pentru fiecare fișier față de `input-binding.json`. **Orice nepotrivire înseamnă STOP**, fără rulare.
- Copiile `annual-ticks.bin.gz` din `/tmp` cu sha256 `e4b65b48…50b1` **nu se folosesc**.
- Eu nu decriptez și nu construiesc o cale paralelă.

## Istoric amendamente
| Versiune | sha256 | Conținut |
|---|---|---|
| v1 | `b59848f2bb30700ad21b29001968a7ab283bae4a99d55c7fb8bd7700333d3f4e` | Preregistrarea inițială, §1–§9. Copie păstrată la `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v1-b59848f2.md`. |
| v2 (A1) | sha256-ul acestui fișier, raportat separat | Adaugă §10 (braț secundar PRODUCTION_LIKE, descriptiv), §10.5 (verificarea hash-ului intrărilor la primire, nepotrivire ⇒ STOP) și acest istoric. §1–§9 neschimbate. |

---

## 11. Amendament A2 — execuție în jobul de custodie COORDINATOR (2026-12-29 ~09:16 EET)

- Cerere: DIRECTOR, după acceptarea preregistrării v2 (sha256 `f8281a2d038e599c809368085b84ac254afc6f06f744eac090468ddbf8581ff4`).
- Stare: **PREREGISTRAT, NERULAT.** Scris înainte de orice rulare. Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la scriere.
- v2 este păstrată ca prefix neschimbat al acestui fișier (primii octeți, identici cu `f8281a2d…`) și ca copie la `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v2-f8281a2d.md`.

### 11.1 Deviere de la §8.2
- §8.2 spunea: „local pe box … Fără GitHub Actions, fără workflow_dispatch, fără push.”
- Devine: **replay-ul rulează în jobul de custodie COORDINATOR, profil `annual_e513_replay`, printr-un PR construit de COORDINATOR.**
- Motiv: intrările anuale nu pot fi exportate din custodie fără ca plaintext-ul să iasă din jobul protejat.
- Devierea privește numai locul execuției. Eu nu fac commit, push, PR sau dispatch și nu rulez replay-ul.

### 11.2 Ce rămâne neschimbat
H0/H1 (§3), metricile (§4), brațele (SCENARIO primar; PRODUCTION_LIKE secundar descriptiv, A1 §10), placebo-ul (§6), toleranța de reconciliere 1e−6 EUR (§7, §10.4), bootstrap-ul (10 000, seed 513) și criteriul numeric din §5 **rămân NESCHIMBATE**.

### 11.3 Corecția de hash a intrărilor
- `58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306` este hash-ul fișierului `annual-ticks.bin.gz`, nu al binding-ului complet. Formulările din §8.3 și §10.5 care îl leagă de „intrările” se citesc astfel.
- Binding-ul complet este `input-binding.json` (`030ae7d0:evidence/annual-donor-consolidation/input-binding.json`), sha256 `4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89`, cu 8 fișiere în `AssembledFiles`:

| Fișier | sha256 |
|---|---|
| terms.json | `737eaea2f5c4b2d4a8a3e0ca0368d9ae796001f1c1d0ef6c9b8684592d490661` |
| currency-graph.json | `2e91dff05dd97ee5be03ac03b31cf17489f81343546a4962b712df925e103652` |
| frozen.json | `b69d72d5e54745a58e7e6fd44c0a9007174f53972038b6384d8ab331b85e1178` |
| h1/source.json | `9fdf6f26e25810630f3d078ec4c92453cb6b4f31d1543056158ba4e4c8f4f6b9` |
| m15.json | `10729a56343547b663a6cc5a1564a66e593002f4794bb53fa1431146bf765cdc` |
| annual-ticks.bin.gz | `58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306` |
| coverage.json | `9a0afd891405c28035f3bb0fc6c13a952daa76d6dd75cc3c822e269f9054e567` |
| cycle-bank.json | `8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef` |

- Jobul verifică sha256 al binding-ului și **toate cele 8 hash-uri** înainte de rulare. Orice nepotrivire sau fișier lipsă ⇒ **STOP / INVALID**, fără calcul.
- Copiile `annual-ticks.bin.gz` din `/tmp` (`e4b65b48…`) rămân excluse.

### 11.4 Artefacte de ieșire
- Numai agregate și rezultate per ID: Δ, motiv de ieșire, momente, BRUT / spread / comision / slippage / conversie / swap / NET pe fiecare braț.
- **Fără** tick-uri, cotații sau alt plaintext de intrare.
- Output-ul emite: sha256 al preregistrării, sha256 al manifestului harness-ului, sha256 al fișierului de replay-input și hash-urile celor 8 intrări plus binding.

### 11.5 Harness
- `/workspace/mxm-work/mqr75-e513/replay/`, manifest `MANIFEST.sha256` (sha256 `565d9750e839d9eb85139f9f463b2da79f9f48cbb42750ec0184afb9799b2b6a`).
- Harness-ul consumă un fișier `e513-replay-input.json` construit în interiorul jobului de custodie de un extractor COORDINATOR (schema în README). Fidelitatea extractorului se verifică în PR-ul COORDINATOR.
- Limite de fidelitate declarate în README: gestiunea activă CleanSlate nu este reprodusă în PRODUCTION_LIKE; valuarea STOP/TARGET la prima cotație validă a barei; swap contrafactual 0; ambiguitatea intrabar nu este numărată separat.

## Istoric amendamente (continuare)
| Versiune | sha256 | Conținut |
|---|---|---|
| v2 (A1) | `f8281a2d038e599c809368085b84ac254afc6f06f744eac090468ddbf8581ff4` | §10 PRODUCTION_LIKE. Copie: `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v2-f8281a2d.md`. |
| v3 (A2) | sha256-ul acestui fișier, raportat separat | §11: execuție în jobul de custodie, corecția hash 4f82585d / 8 fișiere, cerințe artefacte. v2 prefix neschimbat. |

---

## 12. Amendament A3 — eticheta PRODUCTION_LIKE, ambiguitate intrabar, rollover (2026-12-29 ~09:25 EET)

- Cerere: DIRECTOR, după acceptarea v3 (sha256 `684c8af51965daa7bf3aba00bfdcfb9b107a9240f412385b3114229eddc0b42a`) și a harness-ului (manifest `565d9750e839d9eb85139f9f463b2da79f9f48cbb42750ec0184afb9799b2b6a`).
- Stare: **PREREGISTRAT, NERULAT.** Scris înainte de orice rulare. Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la scriere.
- v3 este păstrată ca prefix neschimbat al acestui fișier și ca copie la `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v3-684c8af5.md`.
- H0/H1, metrica primară, criteriul §5, placebo-ul, toleranța 1e−6 EUR, bootstrap-ul (10 000, seed 513), locul execuției (A2) și regulile de hash ale intrărilor (A2) rămân neschimbate.

### 12.1 PRODUCTION_LIKE
- PRODUCTION_LIKE rămâne restrâns: STOP_LOSS + HORIZON_EXIT + HOLD pe sursă necunoscută + FLOOR_GUARD doar pe G_PROT. Fără gestiune activă aproximată.
- Etichetă obligatorie, în această preregistrare și în output-ul harness-ului (`productionLikeSecondaryDescriptive.label`): **„limită inferioară de fidelitate, nu replică CleanSlate”**.
- Această etichetă înlocuiește descrierea `CleanSlateCausalActiveManagement.EvaluatePosition` din §10 (v2). Regulile de gestiune activă citate acolo nu se aplică și nu se aproximează.

### 12.2 Ambiguitate intrabar
- Ciclu ambiguu: STOP și TARGET atinse în aceeași bară M15 (`NativePathExit.Ambiguous`).
- Regula primară: conservatoare, **stop-first** (ca în `NativeJointPathOpportunity.Resolve`). Intră în H0.
- **Target-first** se raportează ca sensibilitate, în afara H0.
- Harness-ul raportează numărul de cicluri ambigue și lista ID-urilor, plus ΣΔ și R pe G_UNK ∪ G_ECO pentru ambele reguli.
- Precizare de fidelitate: STOP/TARGET se valuează la nivelul de ieșire returnat de `Resolve`, ca în `PathDistribution`. În harness-ul acceptat (565d9750) valuarea era la prima cotație validă a barei, ceea ce ar fi făcut sensibilitatea target-first identică cu stop-first. TERMINAL rămâne la cotația de la `AuthorityEnd`.

### 12.3 Rollover
- Pentru fiecare ID, harness-ul verifică dacă intervalul dintre închiderea gestionată și ieșirea contrafactuală trece de rollover: intervalul (min, max] conține un rollover zilnic.
- Ora rollover-ului folosită implicit: **22:00 UTC** (`SwapTimeUtcMinute = 1320`). Sursa: `docs/CMR1_AUTHENTIC_PUBLIC_RECEIPT_20261111.json` L29 și `docs/ESD1_AUTHENTIC_PUBLIC_RECEIPT_20261112.json` L958 @c2fdf9ff. `terms.json` din custodie nu a fost citit local. Dacă extractorul furnizează `SwapTimeUtcMinute` din `terms.json`, se folosește acea valoare, iar dacă diferă de 1320 se raportează ca abatere de sursă. Rollover-ul se consideră zilnic, inclusiv în weekend (conservator).
- Dacă intervalul trece de rollover, ID-ul este marcat **SWAP_UNRESOLVED**.
- Se raportează numărul acestor cazuri și lista ID-urilor, plus ΣΔ și R pe G_UNK ∪ G_ECO cu ele și fără ele.
- Swap-ul nu se presupune 0 în tăcere: pe ID-urile marcate, Δ este raportat ca „fără swap, SWAP_UNRESOLVED”.

### 12.4 Harness
- Noul manifest: `/workspace/mxm-work/mqr75-e513/replay/MANIFEST.sha256`, sha256 `862c0764c6eecfd917aeccc40e4a436cb8295739228a936b28e62b602ada9110`. Înlocuiește referința la `565d9750…` din §11.5.

## Istoric amendamente (continuare)
| Versiune | sha256 | Conținut |
|---|---|---|
| v3 (A2) | `684c8af51965daa7bf3aba00bfdcfb9b107a9240f412385b3114229eddc0b42a` | §11: execuție în custodie, hash 4f82585d / 8 fișiere, artefacte. Copie: `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v3-684c8af5.md`. |
| v4 (A3) | sha256-ul acestui fișier, raportat separat | §12: eticheta PRODUCTION_LIKE, ambiguitate intrabar stop-first/target-first, rollover SWAP_UNRESOLVED, noul manifest. v3 prefix neschimbat. |


---

## 13. Amendament A4 — sursa operanzilor: hook read-only de re-rulare AnnualMonetaryBook; dimensiunea înregistrării de tick (2026-12-29 ~10:20 EET)

- Cerere: DIRECTOR (ask-rvknnd), pentru pregătirea review-ului PR #1304 (DRAFT, head `dd8150fd`).
- Stare: **PREREGISTRAT, NERULAT.** Scris înainte de orice rulare. Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la scriere.
- v4 este păstrată ca prefix neschimbat al acestui fișier și ca copie la `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v4-a699fcbd.md`.
- H0/H1, metricile, brațele, criteriul §5, placebo-ul, toleranța 1e−6 EUR, bootstrap-ul (10 000, seed 513), A2 (custodie, binding `4f82585d…`, 8 hash-uri) și A3 (eticheta PRODUCTION_LIKE, stop-first/target-first, SWAP_UNRESOLVED) rămân neschimbate.
- Harness-ul nu se schimbă: manifestul rămâne `862c0764c6eecfd917aeccc40e4a436cb8295739228a936b28e62b602ada9110`.

### 13.1 De ce este necesar amendamentul
- §11.5 (A2) spune că `e513-replay-input.json` este construit de un **extractor** COORDINATOR din cele 8 intrări și din evidența rulării 49748176630.
- #1304 la `dd8150fd` arată că trei grupuri de operanzi nu au sursă conservată accesibilă extractorului: G1 (Stop, MonetaryRiskStop, Target, TargetAllowed ex-ante), G2 (fill real EntryPrice/EntryQuote, în `events.json` sigilat), G3 (operanzii EUR / FxValid după închiderea gestionată). Extractorul se oprește cu exit 5.
- Varianta aprobată: decriptarea `events.json` și **re-rularea deterministă** AnnualMonetaryBook în job, cu un **hook read-only** care exportă operanzii. Sursa operanzilor se schimbă, deci se consemnează înainte de rulare.

### 13.2 Condiții pentru operanzii produși de hook
1. **Cod:** re-rularea folosește `research/AnnualMonetaryBook` de la commit-ul rulării 49748176630 (sau un blob identic, dovedit prin blob id). Hook-ul este opt-in și doar citește starea; nu modifică decizii, ledger sau ordine.
2. **Reproducere exactă înainte de folosire:** cu hook ON, re-rularea reproduce byte-identic evidența publică a rulării pentru cohortă: feedback (blob `12d6725d`), închideri (blob `ac4479dc`), fragmentele gestionate ale celor 41 de ID-uri și evenimentele de management. În plus, `events.json` decriptat trebuie să corespundă hash-ului declarat în manifestul sigilat al rulării. Orice diferență ⇒ STOP, operanzii nu se folosesc.
3. **Hook ON/OFF byte-identic:** ieșirile re-rulării cu hook ON sunt byte-identice cu cele cu hook OFF (cu excepția fișierului de export al hook-ului). Orice diferență ⇒ STOP.
4. **Ex-ante:** G1 se capturează la momentul cererii/fill-ului fiecărui ID, din aceeași ofertă folosită de `PathDistribution`/`Resolve`. Nu se reconstruiește din rezultate ulterioare.
5. **G2:** EntryPrice și EntryQuote vin din evenimentul OPEN_FILL al ID-ului din `events.json` decriptat sau din hook și trebuie să coincidă între cele două surse dacă ambele există.
6. **G3:** operanzii EUR și FxValid după închiderea gestionată se calculează cu aceeași logică `env.Quote` (currency graph + terms) ca AnnualMonetaryBook. Nu se completează cu valori implicite.
7. **Proveniență:** raportul jobului declară sursa fiecărui grup (extractor / events.json / hook), commit-ul și blob-urile AnnualMonetaryBook re-rulate, rezultatul verificărilor 2 și 3.
8. Exportul hook-ului rămâne în directorul privat al jobului și nu intră în artefact.

### 13.3 Dimensiunea înregistrării de tick
- Înregistrarea de tick are **21 de octeți**, little-endian: `At` int64 (offset 0), `Symbol` int32 (offset 8), `Side` byte (offset 12; 0=bid, 1=ask), `Value` int64 (offset 13; preț × 100000). Dovadă: `research/AnnualMonetaryBook/Program.cs@c2fdf9ff` L853–860 (`stackalloc byte[21]`; la `970d6477` L815–822), `record Tick(long At,int Symbol,byte Side,long Value)` L27; `struct.calcsize('<qiBq') = 21`.
- Preregistrarea v4 și harness-ul **nu** conțin afirmația „22 B”. Ea a apărut doar în checklist-ul de review trimis anterior de QUANT (punctul 7). Se corectează aici: **21 B**.

## Istoric amendamente (continuare)
| Versiune | sha256 | Conținut |
|---|---|---|
| v4 (A3) | `a699fcbd3c470cbbcb6527f3e77baec062a6497f58d64fbe0df8aa3d3e38b8b1` | §12. Copie: `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v4-a699fcbd.md`. |
| v5 (A4) | sha256-ul acestui fișier, raportat separat | §13: operanzi din hook-ul de re-rulare, condiții de reproducere și ON/OFF; corecția 21 B. v4 prefix neschimbat. |


---

## 14. Amendament A5 — marcajul protecției globale în brațul SCENARIO (m4); regula M1 (2026-12-29 ~11:15 EET)

- Cerere: DIRECTOR, prin COORDINATOR (ask-sdqvag). m4 este remediat de QUANT în harness.
- Stare: **PREREGISTRAT, NERULAT.** Scris înainte de orice rulare. Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la scriere.
- v5 (A4, sha256 `21e92af756d6432a77289580385575a7f06577ccac48b37ece24379efcdab05b`) este păstrată ca prefix neschimbat și ca copie la `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v5-21e92af7.md`.
- H0/H1, metrica primară, criteriul §5, placebo-ul, toleranța, bootstrap-ul, brațele și A2/A3 rămân neschimbate.

### 14.1 Marcajul protecției globale (§2)
- §2 cere: „Dacă o protecție globală ar închide contrafactualul, ciclul se marchează și se raportează separat.”
- Input nou, la rădăcina `e513-replay-input.json`: `GlobalProtectionEvents`, listă de `{At: long ms UTC, Reason: string, ThresholdPct: decimal|null, DrawdownPct: decimal|null}`. Conține evenimentele de protecție globală de portofoliu din rularea 49748176630 (FLOOR_GUARD sau protecția DD globală care a închis G_PROT), în fereastra cohortei. Lista goală = niciun eveniment declarat. Câmp absent = informație indisponibilă.
- Marcaj per ID: `globalProtectionWouldClose`, cu momentul, motivul și pragul. Este true dacă există un eveniment cu `OpenedAt < At <=` ieșirea SCENARIO stop-first.
- Bloc `globalProtection`: numărul de cicluri marcate, ID-urile, ΣΔ și R pe G_UNK ∪ G_ECO cu și fără ciclurile marcate. **Sensibilitate în afara H0.** Marcajul nu modifică NET-ul SCENARIO și nu intră în criteriul H0.
- Fail-closed explicit: dacă `GlobalProtectionEvents` lipsește, status `GLOBAL_PROTECTION_MARK_UNAVAILABLE`, `wouldClose = null`. Fără marcaj tăcut și fără deducție din `GlobalProtectionAt`.
- `GlobalProtectionAt` per ciclu rămâne folosit doar de PRODUCTION_LIKE, pentru G_PROT.

### 14.2 Manifest
- Noul manifest: `/workspace/mxm-work/mqr75-e513/replay/MANIFEST.sha256`, sha256 `4e6d4193bcf7e156ba336816d3e2f458d613086e49837b926e8bc621a699ea69`. Înlocuiește `862c0764…`.

### 14.3 Regula M1 decisă de DIRECTOR
- A4 §13.2 pct. 2 cerea reproducere **byte-identică** a evidenței publice.
- Decizia DIRECTOR: reproducerea este impusă cu **exit 6** pe ID-uri, fill-uri și sume la 1e−6, **fără identitate byte**. Această regulă înlocuiește cerința de identitate byte din A4 §13.2 pct. 2. Comparația byte poate rămâne raportată descriptiv.
- Celelalte condiții A4 (hook ON/OFF byte-identic, ex-ante, G2, G3, proveniență, export privat) rămân neschimbate.

## Istoric amendamente (continuare)
| Versiune | sha256 | Conținut |
|---|---|---|
| v5 (A4) | `21e92af756d6432a77289580385575a7f06577ccac48b37ece24379efcdab05b` | §13. Copie: `/workspace/mxm-work/mqr75-e513/quant-e513-replay-prereg.v5-21e92af7.md`. |
| v6 (A5) | sha256-ul acestui fișier, raportat separat | §14: marcaj protecție globală, manifest nou, regula M1. v5 prefix neschimbat. |

---

## 15. Amendament A6 — comisionul pe latura sell, SellFeePerUnit (m5) (2026-12-31 ~15:05 EET)

- Origine: review QUANT PR #1304 ab5885bc, minor m5: `to_q` mapează `FeePerUnit = ExitFeePerUnit`, iar harness-ul nu transmitea `SellFeePerUnit`. m5 este remediat de QUANT în harness.
- Stare: **PREREGISTRAT, NERULAT.** Scris înainte de orice rulare pe date reale. Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la scriere (reluare OWNER t286u, 2026-12-31 14:52 EET).
- v6 (A5, sha256 `8686c3556fccb090197aa51f030ab6975863859fcc7b7c0c6cd5793cbae98365`) este păstrată ca prefix neschimbat și ca copie la `/workspace/mxm-work/mqr75-e513/m5-resume/quant-e513-replay-prereg.v6-8686c355.md`.
- H0/H1, metrica primară, criteriul §5, placebo-ul, toleranța, bootstrap-ul, brațele și A2/A3/A4/A5 rămân neschimbate.

### 15.1 Regula Core
- `NativeFundedLedger.Fee` (NativeFundedLedger.cs L153–154): pe latura sell (`executionSide < 0`) se aplică `SellFeePerUnit ?? ExitFeePerUnit`; pe latura buy se aplică `ExitFeePerUnit`. `max(..., ExitFeeFloor)` se aplică pe ambele laturi.
- `LedgerQuote.HasExecutableMonetaryOperands` (L20): `SellFeePerUnit < 0` face cotația invalidă.
- Execuții pe latura sell: ieșirea unui long și intrarea unui short.

### 15.2 Input și comportament harness
- Câmp nou, opțional, pe fiecare cotație (EntryQuote, Quotes[]): `SellFeePerUnit` (decimal sau null).
- Absent/null ⇒ fallback `ExitFeePerUnit` (= FeePerUnit), identic cu Core. Un input fără câmp trebuie să dea rezultate bit-identice cu harness-ul m4 (manifest `4e6d4193…`), cu excepția blocului nou de telemetrie.
- `SellFeePerUnit < 0` ⇒ cotație invalidă (aceleași consecințe ca orice cotație invalidă: sărită de FirstValid/LastValid sau ieșire nevaluată). Zero este valid.
- `Engine.ToLedger` transmite câmpul către `LedgerQuote`; copia lq din SCENARIO (STOP/TARGET la nivelul de ieșire) îl păstrează.
- Telemetrie `sellFeeInput` în output: PRESENT/ABSENT, numărul de cotații cu câmpul prezent și cu valoare negativă, lista ID-urilor cu latura sell (LONG_EXIT / SHORT_ENTRY) și cotația de ieșire folosită de fiecare braț contrafactual pentru long. Telemetrie de input; nu modifică NET-ul, verdictul primar sau H0. Absența câmpului nu este eroare.
- Dacă extractorul din custodie nu emite `SellFeePerUnit`, rezultatul este cel m4 și telemetria raportează ABSENT. Numărul `sellFeeDiffersFromExitFee` din job rămâne de verificat în custodie; dacă este > 0 și câmpul lipsește, costul pe latura sell poate diferi de Core, iar acest lucru se raportează.

### 15.3 Verificare (sintetică)
- Build Release: 0 warning, 0 erori.
- Self-test: 69 PASS, 0 FAIL (45 anterioare + 24 noi SELLFEE_*), inclusiv bit-identitatea cu m4 (eae13b0f… fără GP, 29fd9910… cu GP).
- Mutanți manuali: (A) ToLedger nu transmite SellFeePerUnit ⇒ 7 FAIL; (B) copia lq din SCENARIO pierde SellFeePerUnit ⇒ 1 FAIL. Ambii uciși.

### 15.4 Manifest
- Noul manifest: `/workspace/mxm-work/mqr75-e513/replay/MANIFEST.sha256`, sha256 `2e045accb8a9488b3d580862e059efc87ba8e95f999a5511f7dd44a9603dd87b`. Înlocuiește `4e6d4193…`.

## Istoric amendamente (continuare)
| Versiune | sha256 | Conținut |
|---|---|---|
| v6 (A5) | `8686c3556fccb090197aa51f030ab6975863859fcc7b7c0c6cd5793cbae98365` | §14: marcaj protecție globală, manifest nou, regula M1. Copie: `/workspace/mxm-work/mqr75-e513/m5-resume/quant-e513-replay-prereg.v6-8686c355.md`. |
| v7 (A6) | sha256-ul acestui fișier, raportat separat | §15: SellFeePerUnit pe latura sell (m5), manifest nou. v6 prefix neschimbat. |
