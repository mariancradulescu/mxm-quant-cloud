# Inspecție rulări PR #1317 — roster-compare și D3c etichetat

Data: 01.01.2027, 10:28–10:58 EET. Repo: mariancradulescu/mxm-quant-cloud.
OWNER_SUSPEND.lock: absent la start, înainte de dispatch compare (10:50:34 EET) și înainte de dispatch D3c (10:52:47 EET).
Fără merge, fără push, fără decriptare locală, fără retry.

## Verdict
- **Roster-compare: PASS pe lista A (+A.7b)**, cu o observație la A.2 (digesturile pin nu sunt tipărite în log; sunt impuse fail-closed de cod și coincid cu API).
- **D3c etichetat: STOP.** Rularea unică a eșuat înainte de colectarea termenilor: `TOKEN_INVALID_OR_EXPIRED` pe lane-ul `primary_readonly`. Artefactul publicat este counts-only `mxm-broker-readonly-collection-incomplete`, nu `mxm-broker-readonly-collection-roster-incomplete`. Lista B nu poate fi satisfăcută. Nicio rerulare.
- Cauza nu este o eroare de cod a colectorului #1317: aplicația s-a autentificat (`APPLICATION_AUTH_VERIFIED`), apoi tokenul de acces a fost respins. **VERIFICAT** din log și din `collection-failed.json`.
- Economie: **NEDEMONSTRAT**. Nicio afirmație economică. Lot/min-lot/step/micro, k ordinali de levier și PROVIDER_NO_DETAILS: **NEDEMONSTRAT** (tabelul etichetat nu există).

## 1. Precondiții
- origin/main = `3b7d374bb53c3ece32027ec9cce18bb73bf2b1e9` (#1317, squash, 10:23 EET). **VERIFICAT**.
- Head-ul final al PR-ului este `be9632d2` (merge main 318f5df3 peste f2ea3e70). Diff be9632d2 vs main: gol.
- Blob-urile colector/workflow sunt identice între f2ea3e70 și origin/main: `mxm_universe_collect.py`, `mxm_universe_roster_compare.py`, `mxm_universe_lot_diff.py`, `mxm_public_contract_terms.py`, testele lor, `mxm-universe-roster-compare.yml`, `mxm-broker-readonly-collection.yml`, `verify.yml`. Diff-ul f2ea3e70..main conține doar fișiere #1309 (src Cloud/Core/Replay, teste, raport audit, pin). **VERIFICAT**.
- CI main `53112597168` (push, attempt 1) = **success**. Job verify: 132 success, 3 skipped, 0 failure. **VERIFICAT**.
- Pin-uri sursă, API: 13375915680 `sealed-source`, digest `sha256:f06e03bb5c4c41c824742c0c778e7530a5ec298df030158ac055cc03b2de8b45`, run 41939175379, neexpirat (expiră 2027-02-03T00:09:12Z = 02:09 EET). 18353278704 `mxm-broker-readonly-collection-incomplete`, digest `sha256:4a1426080b4bbfcfad97972b5a861c6a0ee0d21bf40632738dd8745eeef3a135`, run 53024855816, neexpirat (expiră 2027-03-31T19:24:10Z = 21:24 EET). **VERIFICAT**.

## 2. Roster-compare — run 53115449213
Dispatch unic la 10:50:35 EET. Inputuri: reference_source=actions_artifact, reference_artifact_id=13375915680, d0_artifact_id=18353278704. Terminat 10:51:03 EET, conclusion **success**, attempt 1.
Artefact public unic: **18392600134** `mxm-universe-roster-compare`, digest `sha256:73c08b5684bde4f8e6c0c88f28576464b3aa8ec402e8c7a42db36ad7cfcdd141`, 52504 bytes, expiră 2027-04-01T08:50:36Z (10:50:36 EET), neexpirat.
Copie inspectată: /tmp/mc93-runs/compare/art.

| Punct | Rezultat | Dovadă |
|---|---|---|
| A.1 identitate | PASS | headBranch main, headSha 3b7d374b, event workflow_dispatch, actor și triggering_actor mariancradulescu, attempt 1, conclusion success |
| A.2 inputuri și pin-uri | PASS cu observație | Log: IN_REF_SOURCE=actions_artifact, IN_REF_ID=13375915680, IN_D0_ID=18353278704. Șirurile f06e03bb… / 4a142608… nu apar în log. Codul le verifică fail-closed (`REFERENCE_ZIP_SHA256`, `D0_ZIP_SHA256`, `_open_zip`); rularea a reușit și a publicat 5339/5345. Digesturile API coincid cu pin-urile. |
| A.3 artefact și conținut | PASS | Exact 1 artefact. Fișiere: public/universe_reference_roster.json, public/universe_roster_delta.json, revision.txt, SHA256SUMS. Subdirectorul public/ este layout-ul din cod (PUBLIC_REFERENCE_FILE = "public/universe_reference_roster.json"), nu un fișier în plus. |
| A.4 sume și revizie | PASS | sha256sum -c: cele 3 intrări OK. revision.txt = 3b7d374bb53c3ece32027ec9cce18bb73bf2b1e9 |
| A.5 referință | PASS | sourceArtifactId 13375915680; symbolIds 5339, unice; symbols 5339; fiecare item are exact {symbolId, symbolName, category}; ordinea symbolIds = ordinea symbols |
| A.6 delta | PASS | addedCount 6 = len(added); removedCount 0 = len(removed); observed 5345 − reference 5339 = 6 = added − removed; withinRosterDeltaBound true, consecvent cu ≤ 53 |
| A.7 grep extins | PASS | Artefact: 8 hituri, toate nume/categorii: BIDU.US* (conține „bid”) și categoriile „Spread Betting” / „24 Hour-Spread Betting”. Log: metadate runner cu 2026 și comanda `umask 077` (conține „ask”). Nicio cheie JSON cu termen sigilat (scanare recursivă a cheilor: 0). |
| A.7b leverageId | PASS | grep -rn leverageId pe artefact: 0 |
| A.8 PEM/secrete | PASS | Singura potrivire BEGIN\|PRIVATE este numele env `R3_CUSTODY_PRIVATE_KEY_PEM: ***`. Nicio valoare PEM. |
| A.9 cleanup | PASS | Pasul `rm -rf "$RUNNER_TEMP/roster-dl"` = success. Upload doar pe success. Guard: MXM_ROSTER_COMPARE_GUARD_OK |
| A.10 commit roster | NEEXECUTAT | Pas ulterior, PR separat. Nu face parte din acest dispatch. |

Agregate publice compare (**CERCETAT**, descriptiv):
- Referință 5339 simboluri. D0 observat 5345. Delta +6.
- Adăugate (ADDED_SINCE_REFERENCE): 7466 ANT.US_SB (Spread Betting); 7467 ANT.US (US Equities); 7468 ANT.US-24 (US Equities - 24 Hour); 7469 ANT.US-24_SB (24 Hour-Spread Betting); 7470 ETH-PERP (Default Category); 7471 ETH-PERP_SB (SB).
- Eliminate: 0.
- sha256 universe_reference_roster.json = 0e67d9627b82b0544a2466b591d00b8f3145bf1a47a4db062b955edbce0b80c2
- sha256 universe_roster_delta.json = 5712e7e6c7bb72c7da42878e5951e38867bb0d611fd1fc191965e5230b57f8ee

## 3. D3c etichetat — run 53115682772
Dispatch unic la 10:52:58 EET, după PASS compare. Inputuri confirmate în log: lane D3c_full_universe_terms, IN_TOKEN_LANE=primary_readonly, IN_CAPTURE_MARGIN=false, IN_D3C_PROFILE=standard.
Terminat 10:56:26 EET, conclusion **failure**, attempt 1.
Log colectare:
- APPLICATION_AUTH_VERIFIED
- ACCESS_TOKEN_REJECTED_TOKEN_INVALID_OR_EXPIRED
- MXM_UNIVERSE_COLLECTION_FAILED_CLOSED MXM_WAVE2_COLLECTION_FAILED_CaptureContractError:TOKEN_INVALID_OR_EXPIRED
- MXM_UNIVERSE_COLLECTION_NOT_COMPLETE D3c_full_universe_terms
Leak guard: MXM_UNIVERSE_GUARD_OK files=3.
Upload etichetat roster-incomplete: **skipped**. Upload counts-only incomplete: **success**. Upload VALID: skipped.

Artefacte:
- **18391747215** `mxm-broker-readonly-collection-incomplete`, digest `sha256:43a861c3003d935e6a6fef3d947089c9c69bd6df567f02d2eafd3f4f632c7d4b`, 725 bytes, expiră 2027-04-01T08:52:59Z (10:52:59 EET). Conținut: collection-failed.json, revision.txt, SHA256SUMS. sha256sum -c OK. revision = 3b7d374b.
- collection-failed.json: code MXM_WAVE2_COLLECTION_FAILED_CaptureContractError:TOKEN_INVALID_OR_EXPIRED, lane D3c_full_universe_terms, status FAILED_CLOSED, orders 0, readOnly true, plaintextWiped true.
- **18391343948** `unified-collection-recipient` (partea publică a recipientului de sigilare), digest `sha256:e1a2e2047184ac77a73f9c45c6c06b0b7c327b8675ffdb156109d66f951687dc`, expiră 2027-01-03T08:55:54Z (10:55:54 EET). Nu a fost descărcat și nu a fost decriptat.

| Punct | Rezultat | Dovadă |
|---|---|---|
| B.1 identitate și inputuri | PASS identitate; conclusion failure | main, 3b7d374b, workflow_dispatch, actor și triggering_actor mariancradulescu, attempt 1. Inputuri false/standard confirmate. Failure-ul nu este eticheta m-7, ci respingerea tokenului. |
| B.2 nume artefact | **FAIL / STOP** | Publicat `mxm-broker-readonly-collection-incomplete` (counts-only). Lipsește `mxm-broker-readonly-collection-roster-incomplete`. |
| B.3 conținut etichetat | **FAIL** | Nu există full_universe_terms_roster_incomplete.json. Există collection-failed.json. |
| B.4 etichetă | NEDEMONSTRAT | Tabelul etichetat absent. |
| B.5 plafoane 53 | NEDEMONSTRAT | Fără rânduri. |
| B.6 sigilare | PASS pe ce există | Grep termeni sigilați pe artefactul counts-only: 0. Nu există tabel de termeni. |
| B.6b leverageId mare | NEDEMONSTRAT | Nu există leverageId public. |
| B.7 ordinal 1..k | NEDEMONSTRAT | Nu există leverageId public. k indisponibil. |
| B.8 tiers == referenced | NEDEMONSTRAT | |
| B.9 MARGIN_NOT_CAPTURED | NEDEMONSTRAT | Captura era oprită (false/standard), dar contoarele ladder nu au fost produse. |
| B.10 OOS | NEDEMONSTRAT | Fără termeni. |
| B.11 PEM / cont | PASS pe log | grep BEGIN\|PRIVATE KEY\|ctidTraderAccountId pe log: 0. |
| B.12 nu e univers complet | PASS operațional | Nu există tabel etichetat de folosit. Artefactul counts-only nu este univers. |
| B.13 manifest sigilat | NEDEMONSTRAT | Nu există manifest de termeni. |

Agregate D3c: simboluri capturate, k ordinali, lot/min-lot/step/micro, PROVIDER_NO_DETAILS — **NEDEMONSTRAT**, pentru că brokerul nu a furnizat termeni în această rulare (token respins înainte de colectare).

## 4. Oprire
Nu s-a relansat D3c. Nu s-a schimbat token_lane. Orice nouă rulare D3c cere decizie DIRECTOR, după remedierea tokenului read-only primary (sau o decizie explicită pe lane). Compare rămâne unic și valid.

Unicitate: roster-compare are exact rularea 53115449213. Collection după merge are exact 53115682772.
