# Inspecție D3c etichetat INCOMPLETE_ROSTER — run 53126373191

Coordonator: MXM COORDINATOR. Data: 01.01.2027, 12:34–12:55 EET (Europe/Bucharest). Repo: mariancradulescu/mxm-quant-cloud.
Mod: READ-ONLY pe copie (/tmp/w0d3c/d3c/art_copy). Fișierul sigilat NU a fost decriptat. Fără rerulare, fără merge/push.

## Verdict
**STOP.** Rularea unică s-a încheiat cu conclusion **failure** (prin construcție, pentru modul etichetat: codul iese cu rc=1 și `MXM_UNIVERSE_CAPTURE_INCOMPLETE_FAIL_CLOSED` când captura nu e completă). Artefactul etichetat a fost publicat și garda de leak a trecut (`MXM_UNIVERSE_GUARD_OK files=5`).
Lista B: **B.9 FAIL** în litera listei auditorului (cere ca toate contoarele ladder să fie `MARGIN_NOT_CAPTURED`; publicat este `{"NOT_REQUESTED": 5345}`). **B.4 observație** (manifestul nu conține șirul „INCOMPLETE”, dar conține complete=false și motivul). Restul punctelor PASS. Conform regulii „orice violare = STOP”, rezultatul nu se consumă până la o decizie DIRECTOR/AUDITOR asupra B.9. Nicio rerulare.

Interpretare (nu schimbă verdictul literal): în cod (mxm_universe_collect.py:1140-1175) `MARGIN_NOT_CAPTURED` se atribuie doar când captura de marjă este PORNITĂ și se oprește (timeout/buget). Când captura este OPRITĂ, codul atribuie `NOT_REQUESTED`; testul `test_margin_off_counts_not_requested` verifică exact `{"NOT_REQUESTED": 5339}`. Deci cu capture_expected_margin=false, `NOT_REQUESTED` este starea proiectată pentru „marjă necapturată”, iar manifestul publică `expectedMarginCaptured: false`. Cerința din brief „MARGIN_NOT_CAPTURED must be visible” nu este îndeplinită literal.

## 0. Precondiții
- OWNER_SUSPEND.lock absent înainte de dispatch.
- Partea 1 (W0) încheiată și inspectată: §9 toate PASS.
- main = 7974dbd0b8cb3378ec9871cda999c16576ed17a6. research/mxm_universe_collect.py, research/mxm_public_contract_terms.py și .github/workflows/mxm-broker-readonly-collection.yml identice cu 3b7d374b. Diferența 3b7d374b..7974dbd0 = doar #1316 (R1).
- Nicio rulare de colectare după 53115682772 înainte de dispatch.

## 1. Dispatch
Un singur dispatch, 12:34:55 EET (10:34:55Z). Inputuri din log: IN_LANE=D3c_full_universe_terms, IN_TOKEN_LANE=manual_view_readonly, IN_CAPTURE_MARGIN=false, IN_D3C_PROFILE=standard, IN_SYMBOLS=JPN225-F, IN_START=2025-10-01T00:00:00Z, IN_END gol, IN_MAX_CHUNK_DAYS=30, IN_RESUME_RUN_ID gol — identice cu 53115682772, cu excepția token_lane (primary_readonly → manual_view_readonly).
Log: APPLICATION_AUTH_VERIFIED, ACCESS_TOKEN_SCOPE_VIEW_OWNER_READ_ONLY, BOUND_LIVE_ACCOUNT_AUTH_VERIFIED_OWNER_READ_ONLY. Terminat 12:40:56 EET.
Pași: collect failure (exit 1, incomplet etichetat), leak guard success, upload roster-incomplete success, upload VALID skipped, upload counts-only incomplete skipped.

## 2. Artefacte
- **18396388401** `mxm-broker-readonly-collection-roster-incomplete`, digest `sha256:e7436a6c9113ff1ee50b4d8d8b0fea0dc77c8ff5cfdcbde7c47282c4eb741c2f`, 13918806 bytes, neexpirat, expiră 2027-04-01T10:34:56Z (12:34:56 EET).
- 18396841397 `unified-collection-recipient` (cheia publică a recipientului), digest `sha256:b41e40b082c608b04d4f69070d2abd4b8ba709caf3ed8a13239a37b2a7dbf55c`, expiră 2027-01-03T10:39:31Z (12:39:31 EET). Nedescărcat.
- Nu există artefact VALID și nici counts-only `mxm-broker-readonly-collection-incomplete`.
- Conținut: manifest.json, public/public_full_universe_terms_roster_incomplete.json, revision.txt, SHA256SUMS, sealed/full_universe_terms.json.sealed (ciphertext). sha256sum -c: 4 × OK. revision.txt = 7974dbd0b8cb3378ec9871cda999c16576ed17a6.
- sha256 fișiere: manifest.json fb658ba8…e942; public 94b84d56…f4fd; revision.txt f5f47cb9…b5b1; sealed 1be32ad7…e688; SHA256SUMS 7c0df09c…5154.

## 3. Lista B (cu modificările din addendum f2ea3e70)

| Punct | Rezultat | Dovadă |
|---|---|---|
| B.1 identitate și inputuri | PASS cu observație | main, head 7974dbd0, workflow_dispatch, actor și triggering_actor mariancradulescu, attempt 1. Inputuri confirmate în log: manual_view_readonly, false, standard. Observație: conclusion=failure, care este ieșirea proiectată a modului etichetat (rc=1 la captură incompletă); A.1 cerea success pentru compare. |
| B.2 nume artefact | PASS | Exact artefactul etichetat `mxm-broker-readonly-collection-roster-incomplete`; fără VALID, fără counts-only. |
| B.3 conținut | PASS cu observație | Fișierul public etichetat (sub public/, cu prefix public_: numele din cod PUBLIC_ROSTER_INCOMPLETE_FILE), manifest, revision, SHA256SUMS, plus ciphertext-ul sigilat cerut de B.13. sha256sum -c OK; revision = headSha. |
| B.4 etichetă | PASS cu observație | Doc: complete=false, rosterStatus="INCOMPLETE_ROSTER_REFERENCE_ABSENT", incompleteReasons=["ROSTER_DRIFT_UNEXPLAINED"]. Manifest: complete=false, summary.complete=false, summary.incompleteReasons="ROSTER_DRIFT_UNEXPLAINED". `"complete": true`: 0. Observație: grep case-sensitive 'INCOMPLETE' = 1 în doc, 0 în manifest (manifestul folosește cheia `incompleteReasons` și valoarea motivului). |
| B.5 plafoane 53 | PASS | rosterDeltaVsInventory=6 (\|6\| ≤ 53); exclusionCount=0 (≤ 53 și ≤ 1% din 5345 = 53,45); capturedCount=5345 ≥ 5345 − 53. Recalculat din rânduri: 5345 CAPTURED, 0 PROVIDER_NO_DETAILS, 0 FAILED_*, 0 excluderi = contoarele publicate. |
| B.6 sigilare | PASS | Toate rândurile au exact 29 de chei (assetClassName, baseAsset, capturedAtUtc, categoryName, digits, enableShortSelling, enabled, leverageId, lotSize, lotUnits, maxVolume, maxVolumeUnits, measurementUnits, microContract, minLotFractionOfLot, minLotUnitsClass, minVolume, minVolumeUnits, missingFields, nameWithheld, pipPosition, quoteAsset, status, stepVolume, stepVolumeUnits, symbolId, symbolName, termsDating, tradingMode). Pe JSON public + manifest + revision: swap/commission/margin/acct/razor/esma/retail/hedged/netting/islive = 0, cu excepția `expectedMarginCaptured: false` din manifest (indicator boolean, nu valoare de marjă). Potrivirile din fișierul .sealed sunt subșiruri aleatorii din ciphertext base64. „leverage”: leverageId per rând, referencedLeverageIdCount, leverageTiersOkCount, dynamicLeverageStatusCounts, dynamicLeverageComplete, plus distinctLeverageIds/leverageOk (manifest) și textele ProtoOADynamicLeverageTier/„applied leverage”. „account”: doar accountSpecificFieldsPublished=false. Log: doar nume de teste, nume de variabile de mediu și mesaje de stare; nicio valoare. |
| B.6b leverageId mare | PASS | leverageId > k=27: 0; leverageId cu ≥4 cifre: 0; log: niciun `leverageId` urmat de număr. |
| B.7 ordinal 1..k | PASS | Comanda auditorului: `B7_OK k=27`. Valori distincte = {1..27}, întregi, 0 null. k = referencedLeverageIdCount 27 = leverageTiersOkCount 27 (= distinctLeverageIds 27, leverageOk 27). |
| B.8 tiers == referenced | PASS | leverageTiersOkCount 27 == referencedLeverageIdCount 27; dynamicLeverageStatusCounts {OK: 5345}, dynamicLeverageComplete true. |
| B.9 ladder / marjă | **FAIL (literal)** | ladderCaptureStatusCounts = {"NOT_REQUESTED": 5345}, nu {"MARGIN_NOT_CAPTURED": 5345}. Doar numărători. manifest.summary.expectedMarginCaptured=false. Vezi interpretarea din Verdict. |
| B.10 OOS | PASS | termsDating = OOS_DATED_TERMS pe doc și pe toate cele 5345 rânduri; capturedAtUtc 2027-01-01T10:39:58Z (data rulării, termeni curenți); capturedAtUtc pe rânduri 2027-01-01. Fără serii de prețuri; oosDatedWitnessPublished=false; orders=0; readOnly=true. |
| B.11 PEM / cont | PASS | BEGIN…PRIVATE KEY / ctidTraderAccountId: 0 în log și 0 în artefact. |
| B.12 nu e univers complet | PASS operațional | complete=false și rosterStatus etichetat; fișierul nu se folosește ca univers complet; orice consumator trebuie să verifice rosterStatus. Nu a fost consumat. |
| B.13 manifest sigilat | PASS | files = doar full_universe_terms.json; sealed="sealed/full_universe_terms.json.sealed" ≠ ""; sealedSha256 1be32ad7… ≠ plainSha256 449b2627…; sealed=true. Niciun fișier plain separat. |

## 4. Agregate descriptive (CERCETAT; economic NEDEMONSTRAT)
- Simboluri: rosterCount 5345, capturedCount 5345, inventoryReferenceCount 5339, rosterDeltaVsInventory +6 — concordant cu compare 53115449213 (5339 → 5345, +6). Cele 6 adăugate sunt prezente: 7466 ANT.US_SB, 7467 ANT.US, 7468 ANT.US-24, 7469 ANT.US-24_SB, 7470 ETH-PERP, 7471 ETH-PERP_SB. (Există și 7381 ANT.US-PERP, 7388 ANT.US-PERP_SB, care nu erau în delta compare.)
- rosterReconciliation: basis UNEXPLAINED, added/removed goale — referința de roster nu era disponibilă în rulare; de aceea eticheta INCOMPLETE_ROSTER_REFERENCE_ABSENT.
- k ordinali de levier = 27.
- PROVIDER_NO_DETAILS: 0. FAILED_*: 0. missingFields nevid: 0. symbolId și symbolName unice: 5345.
- microContract (minVolume × 100 ≤ lotSize): 208 true, 5137 false; dintre cele true, 134 enabled.
- enabled: 1711 true, 3634 false; clasa TEST = 445 simboluri, toate enabled=false. Non-TEST: 4900, dintre care 1711 enabled.
- minLotFractionOfLot: 0.1 → 2868; 1 → 2224; 0.01 → 190; 0.5 → 17; 0.0001 → 10; 100 → 8; 10 → 7; 0.001 → 6; 5 → 6; 1000 → 4; altele.
- minLotUnitsClass: LE_1 4833, LE_1000 267, LE_10 97, LE_100 89, LE_0_01 55, LE_10000 4.
- stepVolume > minVolume: 0.
- Forex (Spot): 193 simboluri, 99 micro; lotUnits 100000 → 98, 10000 → 69, 100 → 21.

| Clasă | Simboluri | enabled | microContract | minLotFractionOfLot (top) | lotUnits (distincte) | minVolumeUnits (top) | stepVolumeUnits (top) |
|---|---|---|---|---|---|---|---|
| US Equities | 2094 | 761 | 0 | 0.1:2091, 1:2, 0.5:1 | 1 | 0.1:2091, 1:2 | 0.1:2092, 1:2 |
| AU Equities | 525 | 171 | 0 | 1:525 | 1 | 1:525 | 0.1:525 |
| GB Equities | 478 | 163 | 0 | 1:473, 0.1:5 | 1 | 1:473, 0.1:5 | 0.1:478 |
| TEST | 445 | 0 | 11 | 1:274, 0.1:143, 0.01:9 | 7 | 1:251, 0.1:132 | 0.1:286, 1:127 |
| ETFs | 281 | 94 | 0 | 0.1:281 | 1 | 0.1:281 | 0.1:281 |
| DE Equities | 234 | 74 | 0 | 1:234 | 1 | 1:234 | 1:234 |
| Forex (Spot) | 193 | 93 | 99 | 0.01:98, 0.1:93, 0.001:1 | 6 | 1000:167, 10:22 | 1000:98, 100:69 |
| HK Equities | 179 | 68 | 0 | 1:179 | 1 | 1:179 | 1:179 |
| Spread Betting EUR | 166 | 0 | 17 | 0.1:122, 1:16, 0.01:13 | 6 | 1000:67, 10:26 | 100:69, 0.1:36 |
| FR Equities | 123 | 41 | 0 | 1:123 | 1 | 1:123 | 1:123 |
| Crypto Currency (Spot) | 104 | 52 | 24 | 0.1:50, 1:25, 0.01:24 | 4 | 100:26, 1:24 | 1:30, 100:22 |
| CH Equities | 56 | 19 | 0 | 1:56 | 1 | 1:56 | 1:56 |
| Indices (Spot) | 45 | 22 | 6 | 0.1:37, 0.01:6, 0.2:2 | 2 | 0.1:36, 0.01:6 | 0.1:38, 0.01:6 |
| ES Equities | 42 | 14 | 0 | 1:42 | 1 | 1:42 | 1:42 |
| SE Equities | 36 | 11 | 0 | 1:36 | 1 | 1:36 | 1:36 |
| Forwards - Indices | 33 | 11 | 3 | 1:30, 0.01:3 | 2 | 1:33 | 1:33 |
| BE Equities | 33 | 11 | 0 | 1:33 | 1 | 1:33 | 1:33 |
| Perpetual Stock | 32 | 16 | 2 | 0.1:18, 1:12, 0.01:2 | 1 | 0.1:18, 1:12 | 0.1:18, 1:12 |
| Metals (Spot) | 30 | 15 | 13 | 0.01:13, 1:11, 0.1:6 | 3 | 1:17, 10:6 | 1:13, 0.1:8 |
| Commodities (Cash) | 28 | 14 | 1 | 1:15, 0.1:5, 0.5:4 | 6 | 1:12, 50:5 | 1:12, 10:6 |
| DK Equities | 27 | 9 | 0 | 1:27 | 1 | 1:27 | 1:27 |
| PT Equities | 21 | 7 | 0 | 1:21 | 1 | 1:21 | 1:21 |
| NO Equities | 21 | 7 | 0 | 1:21 | 1 | 1:21 | 1:21 |
| FI Equities | 21 | 7 | 0 | 1:21 | 1 | 1:21 | 1:21 |
| Forwards - Treasuries | 14 | 7 | 7 | 1:7, 0.0001:7 | 2 | 1:7, 0.01:7 | 1:7, 0.01:7 |
| Forwards - Commodities | 12 | 4 | 3 | 1:9, 0.01:3 | 3 | 100:7, 1:4 | 1:11, 50:1 |
| Treasuries | 10 | 0 | 0 | 1:10 | 1 | 1:10 | 1:10 |
| Perpetual Commodity | 10 | 4 | 8 | 0.01:8, 1:2 | 3 | 1:6, 0.01:2 | 1:6, 0.01:2 |
| Perpetual Index | 10 | 3 | 0 | 0.1:10 | 1 | 0.1:10 | 0.1:10 |
| AT Equities | 9 | 3 | 0 | 1:9 | 1 | 1:9 | 1:9 |
| IE Equities | 9 | 3 | 0 | 1:9 | 1 | 1:9 | 1:9 |
| Energies (Spot) | 8 | 4 | 6 | 0.01:6, 0.5:1, 1:1 | 3 | 1:4, 100:1 | 1:4, 100:2 |
| Currency Index (Spot) | 6 | 3 | 2 | 0.1:3, 0.001:2, 0.5:1 | 1 | 10:3, 0.1:2 | 10:4, 0.1:2 |
| Spread Betting | 4 | 0 | 0 | 0.1:4 | 1 | 0.1:4 | 0.1:4 |
| Perpetual Cryptocurrency | 4 | 0 | 4 | 0.01:4 | 1 | 0.01:4 | 0.01:4 |
| Commodities Indices (Spot) | 2 | 0 | 2 | 0.0001:2 | 1 | 0.01:2 | 0.01:2 |

## 5. Oprire
D3c nu se rerulează. Artefactul etichetat se păstrează, dar nu se consumă ca sursă de cercetare până la decizia DIRECTOR/AUDITOR privind B.9 (NOT_REQUESTED vs MARGIN_NOT_CAPTURED) și observațiile B.1/B.4. m-14 (ID brut de levier în D3b) rămâne condiție separată pentru orice rulare D3b.
