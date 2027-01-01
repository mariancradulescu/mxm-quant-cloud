# AUDIT INTERN INDEPENDENT — PR #1321 (fix R0 după dispatch eșuat 53073496397) — head 18453239

Auditor: MXM AUDITOR INDEPENDENT (READ-ONLY, TRUTH MODE) · 01.01.2027, 06:33–06:58 EET · destinatar: MXM COORDINATOR
Head `184532395b962a5a143d649efbb096ccd9232451` (tree e849f4e8…) · CI `53086385528` SUCCESS · PR OPEN, draft, **BEHIND** main `c58707a3` (ahead 5 / behind 3; merge-base `71de63f6` = main-ul run-ului eșuat) · OWNER_SPEC blob 2306b833 neschimbat.

## Verdict dublu (A4)
- **Cod / siguranță PR #1321: APPROVE WITH RESERVATIONS** — 0B / 0M / 2m / 2I (delta). Rezervele #1310 (m-A1, m-B, m-C) sunt reportate neschimbate; delta nu le atinge.
- **Al doilea dispatch R0: GO condiționat** de §10 final (mai jos), după merge-ul în main și re-verificarea (b) pe commitul de merge (PR-ul e BEHIND 3).
- **Economic: NEDEMONSTRAT.** CI SUCCESS și testele e2e sunt SINTETICE; nu reprezintă o demonstrație economică.

## 1. SHA-uri / scope delta
- Rapoartele coincid cu sha-urile declarate: delta 05ab2b42…, matrix md d5c4213a…, jsonl e72668f4…e488, SHA256SUMS 66ca8714…; `sha256sum -c` OK.
- `git diff d1a22d82..18453239` atinge doar research/audit/pr1321/*. **Confirmat: după d1a22d82 s-au schimbat doar rapoartele.**
- Diff total față de 71de63f6 (8 fișiere, +348/−3):
  - verify.yml: +2, adaugă testul e2e;
  - r0_feasibility_aggregates.py: +37/−2;
  - două fișiere de teste;
  - rapoartele.
- Nu sunt atinse: Core, workflow-ul custody, OWNER_SPEC, allowlist/headSources (m-3), DEV_UNTIL/OOS, public_projection și sealed (grep pe hunks: 0 linii).

## 2. Run-ul eșuat 53073496397 (read-only, API + log)
- **Securitate: run-ul NU a publicat nimic sigilat.**
  - Există un singur artefact: `mxm-r0-feasibility-aggregates-FAILED-DIAGNOSTIC` (207 B, id 18373914868). Artefactul VALID lipsește.
  - Conținutul artefactului: exact `MXM_R0_TREE_ACCEPTANCE_NOT_PASSED` / `evaluateStatus=5`.
  - Log-ul jobului are 1209 linii. Grep-ul extins `swap|commission|margin|leverage|acct|account|minlot|ddblocaj|wclmin|razor|esma|retail|hedged|netting|islive` (case-insensitive) dă **0 potriviri**.
  - Nimic sigilat nu a fost descărcat sau decriptat.
- **Cauza: DEMONSTRATĂ ca suficientă, nedemonstrată ca unică.**
  - Pe main-ul run-ului, `infer_asset_class` dă `unknown` exact pentru cele 13 simboluri suplimentare. Funcția depinde doar de numele simbolului, deci e deterministă. Rosterele reale le-am confirmat în log-urile publice ale run-urilor 51848628701 (NZDUSD, NZDJPY, USDCAD, AUDUSD) și 51944484691 (ADAUSD, DOGEUSD).
  - Am rulat martorul pre-fix cu **fișierul r0 original de la 71de63f6** (nu cu un patch) pe rosterele reale, cu date SINTETICE. Rezultat:
    - rc **5**;
    - outcome `MXM_R0_TREE_ACCEPTANCE_NOT_PASSED`, identic cu diagnosticul real;
    - un singur check fals: `termsPendingNeverUnknown`;
    - unknown = exact cele 13.
  - Diagnosticul real nu numea check-ul. Nu se poate deci exclude că pe datele reale a mai picat și un check care depinde doar de datele reale (parity13, runtime, size). → m-2.

## 3. Clasele celor 13 simboluri vs Core (C#, NativeContinuousRiskAllocator.cs:324-366)
- **FX: AUDUSD, NZDUSD → USD; NZDJPY → JPY; USDCAD → CAD.** `IsFxPair` (valute ISO în FxCurrencies:325) → floor 2%. Convenția e aceeași ca în Wave 2 (EURJPY → JPY, GBPUSD → USD).
- **Indici: AUS200 → index_asia; GER40, NAS100, UK100, US30 → index_eu_us.** Toate sunt în IndexTokens:327 → floor 2,5%. AUS200 e grupat cu JPN225/HK50, consecvent cu Wave 2.
- **Crypto: SOLUSD, XRPUSD, ADAUSD, DOGEUSD → crypto/CRYPTO.** SOL, XRP, ADA și DOGE sunt în CryptoTokens:330 → floor 5%.
- Numele sunt exact cele preregistrate: 4 + 5 + 2 + 2 în rosterele celor 7 run-uri pinned (SUPPLEMENTAL_RUN_IDS). 13 + 25 = 38.
- `_r0_class` înlocuiește eticheta **doar** dacă simbolul e în hartă **și** `assetClass == "unknown"`. O clasă Wave 2 existentă nu e suprascrisă (mutantul X1 e ucis).
- termsPendingNeverUnknown nu e relaxat: un al 14-lea unknown tot pică (mutantul X2 e ucis).

## 4. Diagnosticul numit
- `acceptance_false_suffix` emite `:FALSE=<nume>` doar din lista fixă de 14 (`ACCEPTANCE_CHECK_NAMES`), pe acceptanța **recalculată**, nu pe cea din document. Un nume injectat în doc nu are cum să ajungă în ieșire.
- Nicio valoare nu e emisă:
  - mutantul X5 („emite valori”) e ucis de `test_suffix_names_only_no_values` plus 2 teste;
  - mutantul X6 („fără sufix”) e ucis.
- Niciun nume de check nu conține token-uri din grep-ul extins.
- Regex-ul workflow `MXM_R0_[A-Z0-9_]+(:[^[:space:]]*)?` (custody yml:760) păstrează sufixul, fiindcă acesta nu are spații. Pe run real, diagnosticul va fi deci numit.

## 5. Testul e2e nu e vacuu (reprodus local)
- **Pre-fix, cu fișierul original:** rc 5, FALSE = `termsPendingNeverUnknown`, 13 unknown.
- **Post-fix, head 18453239:** rc 0, **14/14 check-uri true**, 0 unknown.
- **Suita R0 (2 module):**
  - 35/35 OK;
  - `R0_SELFTEST_OK checks=52`;
  - build cu `-m:1`: 0 Warning(s), 0 Error(s).
- **CI 53086385528:** jobul PR rulează testele e2e (PreFixReproduction, 14/14, gap floor vs Core, roster shape). Rezultat: `Ran 92 tests … OK`.
- **Matricea mea de mutanți: 7 din 7 UCIȘI** (pre-fix, X1–X6). Matricea rulează doar pe modulele R0, deci e parțială, nu toată suita CI.
  - X3 (GER40 etichetat fx) și X4 (SOLUSD etichetat index) sunt prinse de `test_r0_universe_classes_match_core_gap_floor`.
  - Acest lucru contează: Core verifică token-ul simbolului înaintea factorului, deci fără acest test o etichetă greșită ar fi trecut neobservată.
- `git status` e curat după fiecare mutant.

## 6. Non-regresie față de #1310
- Martorul meu diferențial (diffwit.py, SINTETIC), re-rulat pe 18453239:
  - variantele account / commission / swap / margin dau **0 diff-uri publice**;
  - diff-urile interne sunt 377 / 8362 / 403 / 959, ceea ce dovedește că martorul nu e vacuu;
  - `sealedHitsPublic` = [];
  - pe documentul gol: zeroSealed = true și accept_pass = false.
- zeroSealedFields, filtrarea înainte de write și non-vacuitatea sunt neschimbate (0 linii modificate în aceste zone).

## 7. Constatări
- **m-1 (proces):** PR-ul e BEHIND main cu 3 commituri. Commitul de merge ≠ head-ul auditat. → §10(b) se aplică pe commitul de merge.
- **m-2 (reziduu cauzal):** lipsa altor check-uri false pe datele REALE nu e demonstrată (vezi §2). Mitigare: la un nou eșec, diagnosticul va numi check-urile.
- **I-1:** fixul e doar de etichetă. gapFloor era deja corect în Core prin token-uri; `assetClass` public se schimbă doar pentru cele 13 simboluri.
- **I-2:** regex-ul FAILED-DIAGNOSTIC acceptă orice sufix `:…` fără spații pentru orice cod MXM_R0_*. Comportamentul e preexistent, în afara delta; acum e limitat de lista fixă doar pentru ACCEPTANCE_NOT_PASSED.
- **Reportate, neschimbate:** m-A1 (scanner denylist incomplet), m-B (D32/WCL/ddBlocaj/min-lot omise), m-C, I-1/I-2 din c6977057.

## 8. §10 FINAL pentru al doilea dispatch (modificat doar unde e cazul)
- **(a)** success, attempt 1, exact un artefact `mxm-unified-custody-evaluation`, fără FAILED-DIAGNOSTIC; artefactul are exact 4 fișiere; `sha256sum -c SHA256SUMS` trece.
- **(b) [MODIFICAT]**
  - revision.txt = gitHeadCommit = **commitul de merge al #1321 în main** (PR-ul e BEHIND 3);
  - diff-ul fișierelor R0 (py, C#, teste), Core și workflow custody față de **18453239** trebuie să fie gol;
  - cele 3 commituri de pe main intrate între timp nu trebuie să atingă aceste fișiere.
- **(c) [MODIFICAT]**
  - check-tree pe copie: rc 0; receipt-ul concordă; acceptance.pass = true cu toate cele 14 check-uri true, inclusiv zeroSealedFields și **termsPendingNeverUnknown**.
  - **La eșec:** FAILED-DIAGNOSTIC trebuie să conțină `MXM_R0_TREE_ACCEPTANCE_NOT_PASSED:FALSE=<nume din lista fixă>` și nimic altceva decât coduri plus evaluateStatus.
  - **Un diagnostic fără nume = defect, STOP.**
- **(d)** parity IDENTICAL pe 13; sha-urile H1 și M5 sunt egale între Py și Cs.
- **(e)** oos/prefix 0, global și în toate cele 228 de înregistrări; 38 de simboluri (13 TICKS, 25 M5); equities și energy prezente.
- **(f)** referenceSha256 fa2517398c55fd11aef0a7a71bb4baee95dceef07fb230c42a6b5de660ec9fab; implementarea e cea declarată; seturile de simboluri sunt egale.
- **(g)** JSON ≤ 40 MiB; totalSeconds ≤ 10800; durata totală a jobului raportată separat, din log.
- **(h) [COMPLETAT]**
  - termsStatus e doar CAPTURED sau PENDING_BROKER_COLLECTION;
  - **niciun simbol cu assetClass "unknown"**;
  - clasele celor 13 sunt exact cele din §3;
  - non-vacuitate: spreadP50Bps finit și returns.H1.nValid > 0 pentru fiecare simbol.
- **(i)** sealed_hits gol; grep-ul extins dă 0 pe JSON, pe job log **și pe FAILED-DIAGNOSTIC, dacă există**; cheile sigilate lipsesc.
- **(j)** la gap-uri low-n: gapP99Pct null și basis = gapMaxWithFloor; peste tot basis ≥ floor, cu floor-ul Core al clasei (FX 2%, index 2,5%, crypto 5%).
- **(k)** D32, DD, min-lot și variantele de cost Core lipsesc și sunt refuzate explicit în public. Evaluarea lor e NEDEMONSTRATĂ, amânată pentru consumatorul custody și nepăstrată de run.

## Ce NU am verificat (A8)
- Datele reale de custody: nu am descărcat și nu am decriptat nimic sigilat.
- Rosterele celor 5 run-uri suplimentare pe care nu le-am deschis: 50680886349, 50712703160, 50712722422, 51803493962, 51944482603. Le-am preluat din testul e2e.
- Suita completă CI local: am rulat doar modulele R0 plus selftest.
- Cele 3 commituri de pe main după 71de63f6.
- Orice efect economic.

## BEFORE / CLONE / AFTER și cleanup
- **BEFORE:** la 06:33 EET, head 18453239, lock absent.
- **CLONE:** HEAD 18453239, git status curat.
- **AFTER:** la 06:54 EET, head 18453239 (OPEN, draft, BEHIND), main c58707a3, lock absent.
- **BEFORE = CLONE = AFTER.**
- Cleanup: am oprit doar PID-ul meu 3499193 (s-a terminat singur). Clona shallow a fost ștearsă la final.
- Dovezile sunt în `/workspace/mxm-audit-pr1321-18453239-notes/`: mut.py/jsonl, prefix.py, prefix.out, postfix.out, diffwit.py/out, diag/.
- Zero push, merge, comentarii, dispatch sau activări.
