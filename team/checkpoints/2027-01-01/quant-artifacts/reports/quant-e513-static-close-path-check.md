# QUANT — E513: verificare statică a căilor de închidere (producție vs AnnualMonetaryBook)

- Autor: MXM QUANT RESEARCHER · 2026-12-29 ~09:20 EET (ora Europe/Bucharest) · decizie DIRECTOR după acceptarea analizei E513 (`quant-e513-forecast-vs-realized-cause.md`, sha256 `6cd74cef…8879`) · TRUTH MODE
- Mod: strict READ-ONLY, doar `git show` / `git grep` pe obiecte git. Niciun worktree al altcuiva nu a fost atins. Zero commit/push/PR/dispatch/mesaje. `docs/OWNER_SPEC.md`, `src/Mxm.Replay`, `src/Mxm.Cloud`: doar citite.
- Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la început și înainte de scriere.
- Referințe: `origin/main` = `c2fdf9ff99a96d11a3547022d03de2dcfe82bc22`; #1300 = `747f421f`. Verificare de markeri și pe #1299 `329feaae`, #1301 `5b5e0d11`, #1303 `a94fb7b7`: aceleași rezultate.
- Motorul de referință (research): `research/AnnualMonetaryBook` la `970d6477cee09a6c3076ec4e825cb99e7531f753`.
- **Nu am reparat nimic.** Orice fix s-ar ruta la CTRADER; aici nu e necesar un fix (vezi verdictele).

## 1. Căile din AnnualMonetaryBook (referința)

**(i) Închidere la sursă monetară necunoscută.** `Program.cs@970d6477`:
- L599: `known = env.Quote(p.Symbol, at) is not null`. `Quote` (L187) = `DiagnoseQuote(...).Quote`.
- L600: `if(!known && currentlyUnknown.Add(p.Symbol))` — doar la prima trecere în necunoscut.
- L603–609: cu `DirectionalHeldAuthority`, înregistrează `HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY` și închide cu `CURRENT_MONETARY_SOURCE_UNKNOWN` (sau stop observat).
- L611: altfel `Close(at,p,p.Units,"CURRENT_MONETARY_SOURCE_UNKNOWN")`.
- `DiagnoseQuote` (`AuthorityDiagnosis.cs@970d6477` L36–69) întoarce `Quote = null` nu doar pentru cotație stale, ci și pentru FX/cost indisponibil:
  - L26–27: `DIRECT_BID_STALE` / `DIRECT_ASK_STALE` dacă vârsta > `Age` = 30000 ms (`Program.cs` L9);
  - L49: `QUOTE_ASSET_FX_UNAVAILABLE`;
  - L57–62: `COST_CONTRACT_ARGUMENT_REFUSED`, `COMMISSION_USD_FX_UNAVAILABLE`, `MINIMUM_COMMISSION_ASSET_FX_UNAVAILABLE`, plus mesajul erorii (de ex. `NATIVE_COST_USD_COMMISSION_ROUTE_UNKNOWN`).
- Declanșatorul este deci **„sursa monetară compozită necunoscută”** (cotație directă SAU FX/rută de comision), nu doar „stale quote”.

**(ii) Închidere economică la ceas orar.**
- `Program.cs@970d6477` L482: `if(at%Hour!=15000)return;` — gestiunea rulează doar la ceasul orar :00:15.
- L491–492: cu `ExecutableManagementCompetition && ManagementEnabled` se apelează `ManageJointCapital`.
- `JointCycleCapital.cs@970d6477` L476: `if(hold<=0){Close(...,"ECONOMIC_CONTINUATION")}`; L519: închidere completă pentru o alternativă mai bună.
- `Program.cs` L417–418: `ECONOMIC_CONTINUATION` se înregistrează ca `MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE`.

## 2. Căutări în producție

```bash
git grep -n -E 'CURRENT_MONETARY_SOURCE_UNKNOWN|DIRECT_BID_STALE|DIRECT_ASK_STALE|currentlyUnknown' <ref> -- src/Mxm.Core src/Mxm.Replay src/Mxm.Cloud
git grep -n -E 'ECONOMIC_CONTINUATION|ManageJointCapital|at%Hour!=15000' <ref> -- src/Mxm.Core src/Mxm.Replay src/Mxm.Cloud
git grep -n -i stale <ref> -- src/Mxm.Core src/Mxm.Replay src/Mxm.Cloud
```
- `CURRENT_MONETARY_SOURCE_UNKNOWN` apare în `src/` doar în `src/Mxm.Core/NativeProtectiveIntentPriority.cs` L10 și L14, ca **nume de motiv** folosit la prioritatea de supersedare a intențiilor locale. Nu există niciun declanșator de închidere.
- `DIRECT_BID_STALE` / `DIRECT_ASK_STALE` / `currentlyUnknown`: **0 apariții** în `src/`.
- `ECONOMIC_CONTINUATION` / `ManageJointCapital` / `at%Hour!=15000`: **0 apariții** în `src/`.
- Aceleași rezultate pe `c2fdf9ff`, `747f421f`, `329feaae`, `5b5e0d11`, `a94fb7b7`.

## 3. (i) Sursă monetară necunoscută / cotație stale ⇒ închidere

### src/Mxm.Core — RESEARCH_ONLY
- `NativeFundedLedger.cs` L156–160: o cotație lipsă, viitoare sau mai veche decât `maximumStalenessMs` (implicit 1000 ms, L129) produce `throw ... "NATIVE_LEDGER_HELD_MARK_UNKNOWN"`. Comentariul L167–168: „The existing unknown-mark path preserves the held book, known margin and protective obligations without fabricating equity.” Deci marcajul necunoscut **păstrează** poziția.
- `NativeUnifiedPortfolioEngine.Protection.cs` L71–72: „A missing valuation cannot become a proven breach.” Protecția de portofoliu nu se declanșează pe valuare lipsă.
- `NativeUnifiedPortfolioEngine.EurGeneral.cs` L490–492: referință executabilă necunoscută ⇒ `Count("EUR_MANAGEMENT_EXECUTABLE_REFERENCE_UNKNOWN"); return null;` — nicio decizie de gestiune, deci nicio închidere.
- `NativeProtectiveIntentPriority.cs` L8–16: doar clasifică motivul; nu îl generează.
- Liniile sunt identice pe `747f421f`.

### src/Mxm.Replay — RESEARCH_ONLY
- `CleanSlateReplayRunner.cs` (calea CleanSlate, rulată de `CleanSlateReplayCli.cs` L143):
  - L625–626: stop — bară lipsă pentru simbol ⇒ `continue` (poziția rămâne);
  - L707–708: ieșire la orizont — bară lipsă ⇒ `continue`;
  - L1189: gestiune activă — bară lipsă sau Ask < Bid ⇒ `continue`.
  - Pe #1300 `747f421f`: L629–630, L711–712, L1189 (decalaj de linii, aceeași logică).
- `IntegratedEconomicReplay.JointNetBook.cs` L511–512: marcaj de ieșire indisponibil ⇒ nu execută reducerea (continuă); L581: fără marcaj ⇒ `continue`. Nu închide pe lipsă de cotație.

### src/Mxm.Cloud — RESEARCH_ONLY
- `CleanSlateCloudStatelessAdapter.cs` L1407: dacă `TryManagementBar` eșuează sau Ask < Bid ⇒ `continue` (nicio intenție de gestiune).
- L1475–1483: `TryManagementBar` folosește bara curentă sau ultima bară cunoscută și cere `EurPerUnitPerPrice > 0`; dacă FX lipsește, întoarce false, iar apelantul sare peste poziție (HOLD implicit).
- L1410–1413 și L1426–1429: stare nereconstruită ⇒ intenție `HOLD` cu `MANAGEMENT_STATE_UNRECONSTRUCTED_FAIL_CLOSED`.
- Pe #1300 `747f421f`: L1411, L1415–1416, L1431–1432, `TryManagementBar` L1477. Diff-ul Cloud din #1300 atinge costuri/marjă, nu introduce închideri pe sursă necunoscută.

**Verdict (i): RESEARCH_ONLY** în Core, Replay și Cloud, pe main și pe #1300. Producția CleanSlate/Cloud **ține** poziția când bara/FX lipsește; AnnualMonetaryBook o **închide**.

## 4. (ii) Închidere economică la ceas orar

### src/Mxm.Core — RESEARCH_ONLY (cu mecanism înrudit, diferit)
- Nu există `ECONOMIC_CONTINUATION` / `ManageJointCapital`.
- Există helper-ul `NativeRemainingCloseExecution` (`NativeRemainingJointEvidence.cs` L206–208, motiv `MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE`) și validarea lui în `NativeFundedLedger.cs` L361–366, L436–437. Helper-ul execută o intenție; nu decide la ceas orar.
- Alt mecanism economic: `NativeUnifiedPortfolioEngine.Integrated.cs` L584–599, `INTEGRATED_OBSERVED_HOLD_VALUE_EXIT` la un checkpoint M15 când media de hold prezisă ≤ 0. Nu este ceasul orar :00:15 și nu este comparația JointPath `hold<=0` / alternativă.
- Gestiunea CleanSlate `CleanSlateActivePositionManager.cs` L114–121: motive `ACTIVE_SIGNAL_REVERSAL`, `ACTIVE_EDGE_DEGRADATION`, `ACTIVE_OPPORTUNITY_ROTATION`, `ACTIVE_EMERGENCY_VOLATILITY_CLOSE`, etc. Alt set de reguli.

### src/Mxm.Replay — RESEARCH_ONLY (cu mecanism înrudit)
- `CleanSlateReplayRunner.cs` L1226: gestiunea activă CleanSlate (`CleanSlateCausalActiveManagement.EvaluatePosition`), pe barele pasului de replay. L701–710: `HORIZON_EXIT` când `BarsHeld >= HorizonBars` (L250, L705). Nu este închiderea economică JointPath la :00:15.
- `IntegratedEconomicReplay.JointNetBook.cs` L646: `if(executionControl&&onGrid)`; L685–691: dacă `action.Action=="CLOSE"` și superioritate pe subset comparabil, cere `NativeRemainingCloseExecution.Request`. **Înrudit** (același motiv de registru), dar: grila = ceasurile cotațiilor din tape (`clocks` L118–120), nu ceasul orar :00:15; regula = autoritatea de acțiune rămasă, nu `ManageJointCapital`; activ doar cu `remainingProposalSource` (L659, L667, L686), în studiile JointNet/Adaptive (`AdaptiveCombinedFrozen.cs` L216–277, `AdaptiveVolumeDomain.cs` L210). Nu este calea CleanSlate canonică.

### src/Mxm.Cloud — RESEARCH_ONLY
- `MxmCloud.CleanSlate.cs` L103 etc. instanțiază `CleanSlateCloudStatelessAdapter`.
- Adapter L1463: `CleanSlateCausalActiveManagement.EvaluatePosition` (aceleași motive CleanSlate). L1525–1536: `HORIZON_EXIT` la `barsHeld >= parsed.HorizonBars`.
- Perioada implicită a barei este 3 600 000 ms (`CleanSlateCloudConfig.BarPeriodMs`, L38), deci gestiunea poate rula la cadență orară, dar **regulile sunt altele** (reversal / degradare edge / rotație / orizont), nu `hold<=0` JointPath.
- Pe #1300: adapter L1466, L1527–1538.

**Verdict (ii): RESEARCH_ONLY** în Core, Replay și Cloud pentru calea AnnualMonetaryBook (ceas orar :00:15 + `ManageJointCapital`). Există mecanisme economice înrudite (Core Integrated hold-value la M15; Replay JointNetBook remaining-action pe grila de cotații; CleanSlate edge degradation/rotation), care nu sunt aceeași cale.

## 5. Cele 4 cazuri cu `DirectCauses` gol

Înregistrările `HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY` din `ANNUAL_PATH_CALIBRATED-management-*.json`:

| ID | Simbol/sens | Moment (UTC) | RequiredSideKnown | Vârsta laturii cerute | DirectCauses | CompositeCauses |
|---|---|---|---|---|---|---|
| P19951 | EURJPY +1 | 2024-10-14 16:17:58.713 | true | 4216 ms | [] | COST_CONTRACT_ARGUMENT_REFUSED, COMMISSION_USD_FX_UNAVAILABLE, MINIMUM_COMMISSION_ASSET_FX_UNAVAILABLE, NATIVE_COST_USD_COMMISSION_ROUTE_UNKNOWN |
| P20296 | EURJPY +1 | 2024-10-14 20:07:17.572 | true | 2026 ms | [] | aceleași 4 cauze de rută comision/FX |
| P20365 | GBPUSD −1 | 2024-10-14 20:07:17.572 | true | 4244 ms | [] | QUOTE_ASSET_FX_UNAVAILABLE |
| P22188 | EURJPY −1 | 2024-10-15 23:12:07.437 | true | 1208 ms | [] | aceleași 4 cauze de rută comision/FX |

**De ce e goală lista:** `DirectCauses` conține doar cauzele cotației directe (`AuthorityDiagnosis.cs` L21–32). În aceste 4 cazuri latura cerută era cunoscută și proaspătă (1,2–4,2 s < 30 s), deci nicio cauză directă. Sursa monetară a devenit necunoscută din **FX / ruta de comision**: pentru EURJPY, conversia comisionului în USD și activul comisionului minim nu aveau rută FX; pentru GBPUSD, FX-ul activului de cotare (USD) era indisponibil. `Quote` a devenit null, iar `Program.cs` L600–609 a cerut închiderea `CURRENT_MONETARY_SOURCE_UNKNOWN`.

**Calea de cod:** aceeași cale (i), ramura `DirectionalHeldAuthority` (L603–609). Nu este o cale separată.

Pe tot brațul Calibrated există 8 înregistrări cu `DirectCauses` gol (4 în cohortă + P26842, P34854, P535305, P536847), toate cu cauze FX/comision. În braț: 105/392 cicluri închise `CURRENT_MONETARY_SOURCE_UNKNOWN`, 92/392 `MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE`.

**Consecință pentru E513:** grupul „sursă necunoscută” (18) conține 14 închideri pe cotație stale și 4 pe FX/comision indisponibil. Eticheta „stale quote ⇒ close” acoperă doar 14/18.

## 6. Impact și test minimal
- În producție (Core/Replay/Cloud, main și #1300) căile (i) și (ii) din AnnualMonetaryBook **nu există**, deci nu există impact de producție de demonstrat și nu se rutează fix la CTRADER pe această bază.
- Diferența de comportament contează pentru transferul concluziei E513: pierderea localizată pe cele 18 închideri (+37,37 EUR față de prognoză) este specifică politicii research AnnualMonetaryBook. Nu se poate extrapola la CleanSlate/Cloud, unde poziția este păstrată când bara sau FX lipsesc.
- Test minimal de confirmare a absenței (opțional, pentru CTRADER, fără modificare de cod): fixture cu o poziție deschisă și (a) bară lipsă pentru simbol la pasul următor, (b) `EurPerUnitPerPrice = 0`. Așteptat: nicio închidere în `CleanSlateReplayRunner` și nicio intenție de închidere în `CleanSlateCloudStatelessAdapter`; poziția rămâne deschisă până la stop/orizont/gestiune pe o bară validă. Un rezultat contrar ar schimba verdictul în PRODUCTION_DEFECT_CANDIDATE.

## 7. Limite
- Verificare statică. Nu am rulat fixture-ul de mai sus.
- Nu am urmărit toate căile de research din `src/Mxm.Replay/IntegratedEconomicReplay.*` linie cu linie; am verificat marcajele de motiv/declanșator și căile CleanSlate canonice și JointNetBook.
