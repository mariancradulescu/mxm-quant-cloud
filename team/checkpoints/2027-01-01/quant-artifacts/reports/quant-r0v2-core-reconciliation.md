# R0-v2 — reconcilierea simulatorului de portofoliu cu Mxm.Core (QUANT, 2026-12-31)

**Pe scurt:** simulatorul Python reconciliat reproduce Core decizie cu decizie, în 100% din cazuri: 12.691.127 de decizii de admitere și 1.190.038 de închideri, pe 9 configurații sintetice. Diferențele maxime sunt de 2,3e-10 EUR NET pe ciclu, 7,0e-10 EUR NET pe cale și 6,7e-15 la DD. Simulatorul vechi din R0-v2 (raport e14ab181) **nu** reproducea Core: avea 11 divergențe de reguli, iar două dintre ele schimbă concluziile (frontiera Kelly și dimensionarea peste lotul minim). Frontiera recalculată cu reguli Core arată așa:
- **La lot ×1:** rămâne incompatibilă la IC 0,04 (Core nu admite nimic, blocaj 100%). IC_min scade la 0,08 pe D1 și 0,06 pe MIX.
- **La lot ×0,1:** IC_min = 0,05.
- **La lot ×0,01:** este fezabilă formal la IC 0,04, cu NET median de +47 EUR (D1) și +87 EUR (MIX) și P(DD≥30%) = 0.

Toate rezultatele rămân **condiționate** de agregatele PROXY, de termenii #1307 (deviație declarată) și de micro-loturi, care sunt PENDING_BROKER_COLLECTION (D19/D21).

- Autoritatea Core: \`efcc1a0c\`, adică arhiva \`git archive\` a \`src/\`, nemodificată. Am verificat că între \`efcc1a0c\` și main \`ae91423a\` nu există niciun diff pe \`src/Mxm.Core\`, \`CleanSlateReplayRunner.cs\`, \`CashFlowAdjustedPeakEngine.cs\` și \`CleanSlateSignalCandidateBuilder.cs\`, deci rezultatul e valabil și pe ae91423a.
- Date: \`aggregates_proxy_central2.json\` (PROXY, \`oos_rows_used = 0\`), aceleași ca în R0-v2 central2. Nu s-a folosit niciun rând OOS.
- Ce n-am atins: Core, Replay, Cloud, OWNER_SPEC. N-am făcut commit sau push și n-am rulat niciun workflow.

## 1. Inventarul regulilor și divergențele simulatorului vechi față de Core

| # | Regula | r0v2_sim.py (vechi) | Core / Replay (autoritate) | Stare |
|---|---|---|---|---|
| D1 | Frontiera Kelly | absentă | \`uF = 0,8·edge/(k·σ²)\`, \`k = ln20/(2·room)\`; dacă uF < MinVolume → REJECT_GRANULARITY_FRONTIER (L772–782) | **reparat**, impact major |
| D2 | Dimensionare | volum fix = lotul minim | \`vol = min(uF, uWCL, uFactor, uMargin, Max)\`, rotunjit în jos la pas (L790–791). Legea granularității: fără rotunjire în sus | **reparat**, impact major |
| D3 | Rezerva de gap | g* EVT putea coborî sub floor (și la 0) | \`EffectiveGapFraction = max(declarat, floor pe clasă)\` (L371–376); q99 < 0,001 → REJECT_RESERVE_BELOW_MINIMUM | **reparat** (EVT poate doar *crește* WCL) |
| D4 | WCL | \`N·(stop+gap)+cost\`, fără rezerva de slippage | \`u·(stop+slip)·cv + u·p·cv·gap + close + entry\` (L478–485). Held: preț curent, fără cost de intrare | **reparat** |
| D5 | FloorGuard | absent | \`E − ΣWCL < 0,72·Peak\` → închide întâi pozițiile cu rezervă lipsă, apoi pe cele cu cel mai mare WCL (L817–891); Replay închide la Bid | **reparat** |
| D6 | DD și peak | doar pe realizat | equity = balanță + brut flotant − comision dus-întors (Replay L1989–2009); \`ObserveEquity\` la fiecare marcaj | **reparat** |
| D7 | Stop | clip terminal cu neutralizare a mediei | stop pe fiecare bară; dacă Low ≤ SL → fill la Open (gap-through) sau la SL, minus slippage (Replay L631–671) | **reparat** |
| D8 | Breaker | absent | \`CleanSlateFamilyCircuitBreaker.Evaluate\`: fereastră de 8 săptămâni, HAC Bartlett lag 4, prag −0,02 → doar scor ≥ 0,02 și volum minim. Replay alimentează cu NET/equity (divergență cunoscută, L1143) | **reparat** (a declanșat 2 divergențe, §2) |
| D9 | Ordinea candidaților | permutare aleatoare | deterministă: simbol ordinal, apoi H4 < H8 < D1. O poziție pe (simbol, orizont), ca în calea executivă implicită (L833–846) | **reparat** |
| D10 | Prefiltru static | excludea celulele cu WCL > 0,4·room sau marjă > 150 la start | inexistent; Core respinge dinamic | **eliminat** |
| D11 | Ordinea în bară | închideri, apoi admiteri | BarsHeld++ → stopuri → MTM + Observe → FloorGuard → ieșiri la orizont → admiteri pe equity curent, cu book reconstruit și marjă folosită (StepTimestamp L604–845) | **reparat** |
| D12 | Floor-ul de gap pe clasă | după clasa din agregate | după tokenuri de simbol/factor (\`AssetClassGapFloor\`, L348–364) | transcris; **0 nepotriviri** pe 144 de celule |

**Alegeri declarate ale harness-ului** (identice în Python și în driverul C#, neatribuibile Core):
- direcția e +1 (P&L în direcția semnalului); spread 0 în cotații, iar tot costul dus-întors e pus în Entry/Close cost per unitate (= costRtBps/2 fiecare);
- costRtBps include spread + comision + slippage + **swap PROXY advers** (creditele de swap sunt tăiate la 0). Swap-ul semnat separat = 0, comisionul minim = 0;
- prețul e relativ la intrare (noționalul lotului minim e constant = minLotNotionalEur); AdverseSlippagePrice = 0,5 bp din preț;
- peak-ul MFE intrabar e oprit (barele au doar Open/Close); calendarul e sintetic, cu săptămâni de 30 de pași H4;
- randamentul pe pas e \`σ_H/√h·(√ρ·dW + √(1−ρ)·e)\` plus drift \`0,798·IC·σ_H/h\`, unde e vine din pool-ul empiric al celulei, iar gap-urile EVT pe pas au probabilitatea \`π·ζ/h\`.

**Ce nu e reconciliat (Core nu-l poate primi din exterior sau nu-l are):**
- motorul de semnal (calea de semnal a \`CleanSlateReplayRunner\` nu e injectabilă), de aceea driverul transcrie ordinea Replay și cheamă primitivele Core;
- gate-ul DynamicUniverse, treptele de pârghie dinamică, revalidarea la fill, comisionul minim și swap-ul calendaristic;
- **Val 1C (brațul A)**, care nu există în Core: aici doar mecanica e reconciliată, regula CVaR rămâne ipoteza Python.

## 2. Harness-ul și rezultatul reconcilierii

Fișierele (toate în \`/workspace/mxm-work/r0-feasibility/v2/recon/\`):
- \`model.py\` (sha256 \`4fb33be4…\`): modelul și simulatorul vectorizat \`vec_sim\`.
- \`recon_run.py\` (\`befaf184…\`): comparatorul decizie cu decizie.
- \`CoreDriver/Program.cs\` (\`66b83ef1…\`) + \`CoreDriver.csproj\` (\`cb2fcd31…\`): un proiect scratch în afara \`src/\`, cu referință la \`core-src/src/Mxm.Core\` (efcc1a0c). Apelează **doar API-uri publice Core**: \`NativeContinuousRiskAllocator.Evaluate / FloorGuard / ObserveEquity\`, \`CleanSlateFamilyCircuitBreaker.Evaluate\`, \`CleanSlateFitnessEvaluator.IsHard21EligibleExitReason\`, \`EffectiveWorstCaseLossEur\`. Totul e în decimal.
- Același tape (prețuri Open/Close rotunjite la 12 zecimale, float64) intră în ambele implementări.
- Comenzi: \`dotnet build -c Release -o driver-bin\` (o singură dată), apoi \`python3 recon_run.py NUME HSET LOT IC BRAȚ 24\` pentru fiecare configurație, cu seed = sha256(NUME)[:6].
- Toleranțe: deciziile (motiv + volum) identice, NET pe ciclu ≤ 1e-6 EUR, NET agregat ≤ 0,01 EUR, DD ≤ 1e-6.

| Config (24 căi × 1410 pași) | Celule | Decizii | Identice | Închideri | Identice | max ΔNET/ciclu | max ΔNET/cale | max ΔDD | Pași cu breaker declanșat |
|---|---|---|---|---|---|---|---|---|---|
| BASE D1 ×1, IC 0,10 | 47 | 1.262.240 | 100% | 88.800 | 100% | 3,7e-13 | 4,8e-12 | 1,6e-15 | 0 |
| BASE D1 ×0,1, IC 0,08 | 41 | 733.264 | 100% | 157.104 | 100% | 2,1e-13 | 3,2e-12 | 6,7e-15 | 0 |
| BASE D1 ×0,01, IC 0,04 | 11 | 127.939 | 100% | 60.043 | 100% | 2,2e-14 | 2,0e-12 | 2,2e-15 | 0 |
| BASE MIX ×1, IC 0,15 | 115 | 3.757.314 | 100% | 199.980 | 100% | 4,3e-12 | 2,0e-11 | 1,7e-15 | 0 |
| BASE MIX ×0,1, IC 0,08 | 67 | 1.841.354 | 100% | 260.289 | 100% | 2,0e-13 | 2,5e-12 | 1,8e-15 | 0 |
| BASE MIX ×0,01, IC 0,04 | 19 | 332.155 | 100% | 162.431 | 100% | 2,6e-14 | 1,9e-12 | 2,3e-15 | 0 |
| B1% (EVT) MIX ×1, IC 0,20 | 136 | 3.719.068 | 100% | 154.669 | 100% | 8,7e-12 | 4,9e-11 | 3,4e-15 | 36 |
| BASE H4 ×0,1, IC 0,30 (aproape de blocaj) | 51 | 917.337 | 100% | 106.722 | 100% | 2,3e-10 | 7,0e-10 | 3,8e-15 | 362 |
| BASE MIX ×1, IC 0,04 | 19 | 456 | 100% | 0 | — | 0 | 0 | 0 | 0 |
| **Total** | | **12.691.127** | **100%** | **1.190.038** | **100%** | **2,3e-10** | **7,0e-10** | **6,7e-15** | |

În toate cele 9 configurații se potrivesc și: momentul blocajului, numărul de cicluri, HARD21 pe cale, BRUT și costurile pe cale (max 2,6e-10 EUR). Floor-ul de gap aplicat de Core are 0 nepotriviri, iar după momentul blocajului Core n-a mai admis nimic, deci blocajul e absorbant, cum presupune simulatorul.

**Cauza rădăcină a singurelor divergențe găsite:** în prima rundă, configurațiile B1% MIX și H4 IC 0,30 aveau 80 și 8.438 de decizii diferite. Cauza era breaker-ul Core (D8), absent din Python. Core îl declanșa când volumele mari făceau NET/equity per ciclu suficient de negativ. L-am implementat exact în Python (sume glisante; ordinea de inserare = descrescător după secvența de admitere, pe faze stop/FloorGuard/orizont; equityBefore după semantica \`CashFlowAdjustedPeakEngine.CurrentEquityEur\`), iar a doua rundă a ieșit identică 100%. Reconcilierea anterioară R0-v1 (82 de cazuri, diferență 0 EUR) acoperea doar primitiva de cost pe un singur ciclu. Aceasta o extinde la căi complete de portofoliu.

## 3. Constatări despre Core (documentate; Core nu a fost modificat)

- **C1 — FloorGuard închide forțat pozițiile aflate în profit.** \`ReserveBelowMinimum\` cere \`slip ≥ 0,001·|ref − stop|\`, calculat pe distanța *curentă* până la stop. Când prețul urcă, distanța crește, iar poziția devine „rezervă lipsă” și e închisă obligatoriu (reason FLOOR_GUARD) cu prioritate. Cu slip = 0,5 bp, pragul e o mișcare favorabilă de ≈ 5 % − stop. Efectul funcționează ca un take-profit implicit: în celulele de la IC_min, 25–40 % din închideri vin din această regulă, iar ele contează la HARD21 ca cicluri eligibile. La slip = 1 bp, numărul acestor închideri scade de 9× (pe D1 ×1, IC 0,10: NET median de la 560 la 486 EUR, HARD21 de la 0,995 la 0,986). Probabil e un efect nedorit al MAI-11 M-R6-1, de semnalat la CTRADER/AUDITOR.
- **C2 — Core nu garantează DD < 30 % sub coada EVT a gap-urilor când dimensionează agresiv.** La IC mare, frontiera dimensionează până la bugetul WCL, iar gap-urile (ξ ≈ 0,6, plafonate la 30 %) depășesc floor-urile de 2–5 %. P(DD≥30%) e 0,18 pe MIX la IC 0,20 și 0,53 la IC 0,30. Din acest motiv fezabilitatea nu e monotonă în IC (§4).
- **C3 — Breaker-ul Replay folosește NET/equity, nu NET/σ.** Divergența e cunoscută (L1143–1147). Sub dimensionarea Core se declanșează efectiv în configurațiile cu volum mare.
- **C4 — Un q99 de gap EVT < 0,001 e respins** cu REJECT_RESERVE_BELOW_MINIMUM. Apelantul trebuie să-l ridice la floor.

## 4. Fezabilitatea nu e monotonă în IC, deci căutarea binară nu mai e validă

Sub dimensionarea Core, regiunea fezabilă este un **interval**, nu o semidreaptă. Fezabil înseamnă aceleași criterii preînregistrate: P(HARD21 în toate cele 47 de săptămâni) ≥ 50 %, P(blocaj) ≤ 10 % și E[NET] > 0. La IC mare, frontiera mărește volumul și P(blocaj) și P(DD≥30%) cresc:
- D1 ×1: fezabil pe [0,08; 0,25], pică la 0,30 (blocaj 0,11, DD30 0,08);
- MIX ×1: fezabil pe [0,06; 0,15], pică la 0,20 (blocaj 0,29, DD30 0,19);
- ×0,01 și ×0,1 MIX: aceeași limită superioară, 0,15.

Căutarea binară din \`frontier.py\` pornea de la capătul grilei (IC 0,50), care pică, și întorcea „None” pentru toate brațele BASE, deci e invalidă. Am înlocuit-o cu \`scan.py\`: scanare completă a grilei 0,02–0,30 pe 1000 de căi, apoi confirmare pe 4000 de căi la IC_min, la punctul de grilă de sub IC_min și la IC 0,04. Simulatorul vechi folosea lot fix, unde monotonia era plauzibilă. Cifrele lui erau însă oricum greșite din cauza D1/D2.

## 5. Frontiera corectată (reguli Core; 4000 de căi; seed 20261231; 47 de săptămâni; EUR; agregate PROXY central2)

BRUT și costurile sunt mediane pe cale. Costurile = spread + comision + slippage + swap PROXY advers (inclus în costRtBps). Swap-ul semnat separat = 0. NET = BRUT − costuri, plus marcajul la final pentru pozițiile încă deschise (mediane, deci BRUT − costuri ≠ NET exact).

| H | lot | IC_min (Core) | celule | P(HARD21) | P(blocaj) | P(DD≥30%) | DD p99 | NET med. / medie | NET p05 / p95 | BRUT med. | costuri med. | cicluri/săpt. | sub IC_min (grila inferioară) | **la IC 0,04**: P(HARD21) / P(blocaj) / NET med. / P(DD≥30%) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| D1 | ×1 | **0,08** | 41 | 1,000 | 0,000 | 0,000 | 0,18 | 259,9 / 288,5 | 73,0 / 613,8 | 376,6 | 115,1 | 63,0 | 0,06: HARD21 0,003 (23,7 cicluri/săpt.) | 0,000 / **1,000** / 0 / 0 (nicio celulă nu trece frontiera) |
| D1 | ×0,1 | **0,05** | 16 | 1,000 | 0,000 | 0,000 | 0,11 | 84,7 / 89,0 | 16,1 / 177,9 | 116,0 | 31,7 | 46,1 | 0,04: HARD21 0,000 (21,7 cicluri/săpt.) | 0,000 / 0,000 / 29,0 / 0 |
| D1 | ×0,01 | **0,03** | 6 | 0,694 | 0,000 | 0,000 | 0,04 | 8,4 / 8,3 | −2,6 / 19,1 | 11,4 | 3,1 | 24,7 | 0,02: blocaj 1,0 | **1,000 / 0,000 / 46,8 / 0** (NET medie 50,1; BRUT 66,3; costuri 19,7) |
| MIX | ×1 | **0,06** | 43 | 1,000 | 0,000 | 0,000 | 0,08 | 104,0 / 107,9 | 39,0 / 194,6 | 143,3 | 39,5 | 54,9 | 0,05: HARD21 0,000 (13,1 cicluri/săpt.) | 0,000 / **1,000** / 0 / 0 |
| MIX | ×0,1 | **0,05** | 29 | 1,000 | 0,000 | 0,000 | 0,15 | 141,4 / 150,8 | 33,5 / 299,6 | 202,7 | 61,4 | 92,2 | 0,04: HARD21 0,000 | 0,000 / 0,000 / 29,4 / 0 |
| MIX | ×0,01 | **0,03** | 7 | 0,697 | 0,000 | 0,000 | 0,04 | 8,7 / 8,6 | −2,2 / 19,4 | 11,8 | 3,1 | 24,7 | 0,02: blocaj 1,0 | **1,000 / 0,000 / 86,7 / 0** (NET medie 93,5; BRUT 129,7; costuri 42,7) |
| D1 | ×1 | Val 1C (A) **0,15** | 49 | 0,906 | 0,062 | 0,032 | 0,33 | 709,8 / 871,3 | — | 1128,8 | 412,9 | 107,9 | — | 0,019 / 0,245 / 41,1 / **0,121** |
| MIX | ×1 | Val 1C (A) **0,15** | 115 | 0,954 | 0,037 | 0,019 | 0,31 | 1457,4 / 1648,1 | — | 3143,7 | 1651,7 | 412,4 | — | 0,073 / 0,514 / 59,6 / **0,295** |
| MIX | ×0,1 | Val 1C (A) **0,08** | 67 | 0,950 | 0,043 | 0,032 | 0,32 | 470,2 / 632,9 | — | 813,6 | 331,6 | 473,9 | — | 0,462 / 0,278 / 106,6 / **0,206** |

Echivalența HARD21 ↔ cicluri: la ×1, IC 0,04, P(blocaj) = 1 apare pentru că \`uF < 1\` lot minim pe toate celulele, adică granularitatea frontierei. Nu e o problemă de DD. Val 1C are aceeași mecanică reconciliată, dar regula ei CVaR \`E − R − √(wᵀCw) ≥ 0,70·Peak\` la volum minim rămâne o ipoteză Python, pentru că nu există în Core.

## 6. Atribuirea pe reguli (2000 de căi, același tape; fiecare regulă Core trecută înapoi pe regula veche, pe rând)

| Variantă | D1 ×1, IC 0,10: HARD21 / blocaj / NET med. / BRUT / costuri / DD30 | MIX ×0,1, IC 0,08: HARD21 / blocaj / NET med. / BRUT / costuri / DD30 |
|---|---|---|
| CORE complet | 0,995 / 0,001 / 559,9 / 855,6 / 289,4 / 0,000 | 1,000 / 0,000 / 437,3 / 742,5 / 307,1 / 0,000 |
| fără frontieră (D1) | 0,492 / 0,231 / 175,1 / 371,6 / 195,4 / **0,117** | 0,419 / 0,344 / **−23,9** / 83,5 / 105,1 / **0,102** |
| volum fix = lot minim (D2) | 1,000 / 0,000 / 150,4 / 212,0 / 61,8 / 0,000 | 1,000 / 0,000 / 549,6 / 902,9 / 348,1 / 0,000 |
| fără FloorGuard (D5) | 0,987 / 0,001 / 477,4 / 706,5 / 227,2 / 0,001 | 1,000 / 0,000 / 423,6 / 726,5 / 298,8 / 0,000 |
| DD/peak pe realizat (D6) | 0,996 / 0,000 / 580,2 / 885,0 / 300,6 / 0,000 | 1,000 / 0,000 / 435,6 / 746,5 / 309,7 / 0,000 |
| stop terminal (D7)* | 0,997 / 0,000 / 751,5 / 1073,3 / 308,2 / 0,000 | 1,000 / 0,000 / 600,9 / 946,6 / 337,3 / 0,000 |
| toate pe vechi* | 0,998 / 0,000 / 575,0 / 827,8 / 257,6 / 0,000 | 1,000 / 0,000 / 1174,3 / 1669,5 / 488,5 / 0,000 |

\\* În harness, clip-ul terminal nu mai are neutralizarea mediei din r0v2_sim, așa că D7 și „toate pe vechi” supraestimează NET. Atribuirea e relativă în harness. Nu reproduce numeric r0v2_sim, care avea și un alt model de randament.

Lecții din atribuire:
- Frontiera Kelly e pârghia dominantă: fără ea, rezultatul ar fi blocaje și DD ≥ 30 % (10–12 %).
- Dimensionarea peste lotul minim explică de ce ×0,01 nu mai e „NET nul”.
- FloorGuard, inclusiv C1, *crește* NET-ul cu 14–83 EUR, pentru că închide pozițiile câștigătoare.

## 7. Comparație cu R0-v2 (e14ab181): ce rămâne valabil și ce cade

| Concluzia R0-v2 | După reconcilierea cu Core |
|---|---|
| Lot ×1 incompatibil (IC_min 0,10–0,20 față de 0,040) | **RĂMÂNE la IC 0,04**, chiar mai sever: Core nu admite nicio celulă (blocaj 100%). IC_min scade la 0,08 (D1) / 0,06 (MIX). |
| „D1 nu încape la lot real” | **CADE pentru IC ≥ 0,08** (D1 ×1 fezabil: HARD21 1,000, NET med. +260 EUR, 63 cicluri/săpt.). **RĂMÂNE la IC 0,04.** |
| ×0,1 e singurul braț formal fezabil, cu IC_min 0,08, NET med. +19, P(DD≥30%) = 1,9 % > τ 1 % | **CADE parțial:** IC_min = 0,05, NET med. +85 (D1) / +141 (MIX), P(DD≥30%) = 0,000 (DD p99 0,11–0,15). La IC 0,04 **pică** HARD21 (21,7 cicluri/săpt. median, cel puțin o săptămână sub 21). |
| ×0,01: IC_min 0,03, NET economic nul (+0,3–1,6 EUR) | **CADE:** la IC 0,04, HARD21 = 1,000, blocaj 0, DD30 0, NET median **+47 EUR (D1) / +87 EUR (MIX)**, pentru că Core dimensionează peste lotul minim, până la frontieră. La IC 0,03, HARD21 e doar 0,69 și NET +8. **Depinde integral de micro-loturile reale și de comisionul minim pe micro-lot (D19/D21, PENDING_BROKER_COLLECTION).** Harness-ul are comision minim 0. |
| Val 1C, așa cum e specificat, iese din DD | **RĂMÂNE:** P(DD≥30%) = 0,019–0,032 la IC_min și 0,12–0,30 la IC 0,04, peste τ = 1 %. IC_min 0,15 față de 0,06–0,08 la BASE: Val 1C e mai slab decât Core. |
| EVT nu e o pârghie | **RĂMÂNE și se întărește structural:** în Core, \`EffectiveGapFraction = max(EVT, floor)\`, deci EVT poate doar mări WCL și nu poate reduce IC_min. |
| Termenii broker greșiți explicau ~1/3 din blocaje | Neretestat aici: aceleași agregate central2. Termenii #1307 rămân deviație declarată până la auditul lor. |

**Verdict:** R0-v2 e acum reconciliat cu Core pe mecanica de portofoliu. Verdictul rămâne **condiționat** de ipotezele modelului, deci nu e definitiv. Întrebarea centrală se mută pe IC realizat: la IC 0,04, doar ×0,01 (dacă există pe broker) e fezabil formal. Dacă E598/E618/E623/E640 confirmă IC realizat ≈ 0, toate brațele cad.

## 8. Riscuri reziduale

1. Agregatele sunt PROXY (central2); termenii #1307 sunt deviație declarată până la audit; swap-ul e PROXY (doar advers, creditele = 0).
2. Micro-loturile ×0,1/×0,01 și comisionul minim pe micro-lot sunt **PENDING_BROKER_COLLECTION (D19/D21)**. Harness-ul are comision minim 0, iar la acțiuni minimul poate înmulți costul de 10× (R0-v2 §5).
3. Dimensionarea Kelly folosește μ și σ adevărate. Cu μ estimat cu zgomot, frontiera supradimensionează: P(DD) și blocajul ar crește, iar fezabilitatea ar scădea.
4. C1 depinde de AdverseSlippagePrice (0,5 bp; sensibilitatea la 1 bp e în \`out_slip1bp.json\`). Valoarea reală din Wave2Eval nu e încă confirmată.
5. Driverul transcrie ordinea StepTimestamp și cheamă primitivele Core, dar nu rulează \`CleanSlateReplayRunner\` însuși, pentru că semnalul nu e injectabil. Nemodelate: gate-ul DynamicUniverse, pârghia dinamică pe trepte, revalidarea la fill, peak-ul MFE intrabar, ordinea reală a semnalelor executive.
6. Calendarul e sintetic (30 de pași H4 pe săptămână, 47 de săptămâni), iar randamentul folosește pool-uri empirice pe pas, cu ρ̄ = 0,297 uniform.
7. Val 1C nu există în Core; cifrele lui sunt mecanică reconciliată plus o regulă ipotetică.
8. Breaker-ul Replay (NET/equity) diferă de definiția Core (NET/σ). Dacă se trece pe NET/σ (E452), se schimbă comportamentul la volum mare.

## 9. Artefacte

Toate sunt în \`/workspace/mxm-work/r0-feasibility/v2/recon/\`:
- \`runs/*/recon.json\` — reconcilierea pe fiecare configurație;
- \`out_scan_base.json\` — scanarea completă și confirmările pe 4000 de căi;
- \`out_frontier_recon.json\` — Val 1C (BASE de acolo e invalid din cauza căutării binare, §4);
- \`out_attr_d1_l1_ic10.json\`, \`out_attr_mix_l01_ic08.json\` — atribuirea;
- \`out_slip1bp.json\` — sensibilitatea la slippage;
- \`scan.py\` (\`c77e9a36…\`), \`attribution.py\` (\`64b7fc9a…\`), \`frontier.py\` (\`1562d530…\`).
