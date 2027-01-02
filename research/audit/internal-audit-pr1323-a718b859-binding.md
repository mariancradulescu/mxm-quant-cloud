# Addendum de legare: audit intern PR #1323 @ a718b859

- Auditor: MXM AUDITOR INDEPENDENT (AUDITOR INTERN, READ-ONLY, context separat)
- Data: 2027-01-01, 12:13–12:30 EET (Europe/Bucharest, UTC+2). Cerere: CTRADER ask-w2a2q2.
- Raport de bază: `internal-audit-pr1323-2c0731c3.md`, sha256 `fbdae67d5dd05d63d089d39f5fb461f7f189b84daa544fd5e016ff51bd4bf52f` (head 2c0731c3cd22de1af4d50f89f05356197d2716af)
- Head verificat (delta): `a718b8597672aca4036f721ad2f1ad2af2c3c7d3`; PR #1323 OPEN la BEFORE (12:13 EET) și la AFTER.
- Scop: legarea mecanică (m-3) a verdictului din raportul de bază de sha-urile complete ale surselor headSources și de liniile EXACT_ADDED / EXACT_REMOVED, plus închiderea rezervelor F2, F3 și HARD21 confirmate în delta. Nu aduce constatări noi de cod.

VERDICT: APPROVE WITH RESERVATIONS (B0 / M0; rezervele rămase sunt listate mai jos; economic NEDEMONSTRAT)

BIND: research/wave2eval/Program.cs sha256:ad3571a8098849303a9b3f0ff6e73be89a8df858a1a8f3276a5c28816dd14d9b
BIND: src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs sha256:77505ddba1d04eb4cea24baa4a259787b47da8ec1d90478c903d334779266829

## Linii legate (research/expq1_diff_lint.py, citedEntries)
BIND-EXACT_ADDED: sha256:0699f8b7d2683919c651841416108dbdb252e157a1be72b4c44bc8383e86b160
Commission(t, p.Units, refPx, refPx, p.Direction < 0, at), 0m, p.MarginEur, refPx, p.StopDistance > 0m ? p.StopDistance : null); // FloorGuard varianta A (DIRECTOR ask-w6svy7): distanta initiala de stop
BIND-EXACT_REMOVED: sha256:e2cbe96b60eb549b281183e7347392736f2ed362c3e95b0bb1b5671fa61164fd
Commission(t, p.Units, refPx, refPx, p.Direction < 0, at), 0m, p.MarginEur, refPx);

## Verificare independentă (valori calculate de auditor, coincid cu declarația autorului)

- **(a) Diff-ul 2c0731c3..a718b859** atinge 5 fișiere, +269/−3, și **0 fișiere din src/**. research/wave2eval/Program.cs și NCRA sunt neschimbate.
  - research/audit/internal-audit-pr1323-2c0731c3.md este copia byte-identică a raportului de bază (sha fbdae67d…).
  - research/exp_warmup_prefix_off_source_pin.json: doar cele 2 reason-uri (AUDIT_PENDING → citare).
  - research/expq1_diff_lint.py: doar un comentariu (linia ~281).
  - tests/Mxm.Checks/FloorGuardC1ProposalChecks.cs (+41) și tests/Mxm.Checks/Program.cs (+1).
- **(d)(e) sha256 ale fișierelor la head**, calculate cu sha256sum pe fișierele din clonă:
  - Program.cs = ad3571a8…d14d9b
  - NCRA = 77505ddb…266829
- **(f) research/expq1_diff_lint.py** are sha-ul de fișier `321a795de0fa771723f5b1310e4f78eeb3c539761b7ad8f9f51a4fdc65d2c6d0`. Valoarea 0699f8b7… declarată de autor NU este sha-ul fișierului, ci sha-ul **liniei** EXACT_ADDED.
- **(g) Sha-urile liniilor** sunt calculate exact ca în verificator (research/test_exp_warmup_prefix.py, `_allowlist_audit_problems`).
  - Metoda: `hashlib.sha256(line.encode()).hexdigest()` pe literalul din set, extras prin AST. UTF-8, fără strip, fără newline.
  - Rezultate: EXACT_ADDED = 0699f8b7… (202 caractere), EXACT_REMOVED = e2cbe96b… (83 de caractere).
  - Niciuna nu este în baselineAdded sau baselineRemoved (manifest baselineRef 032b95c0).
- **(b) Mutanți** (SINTETICI, Mxm.Checks Release, build -m:1 cu TreatWarningsAsErrors, secvențial, aceleași mutații ca în raportul de bază):
  - BASELINE: PASS 18799, 0W/0E.
  - F2 (NCRA `? d : null` → `? d / 10m : null`): **KILLED** de FGA_BOOK_FLOOR_SIZE_IS_0_001_OF_INITIAL_STOP_DISTANCE.
  - F3 (Replay `Math.Abs(entryPrice - stopPrice)` → `entryPrice - stopPrice`): **KILLED** de FGA_REPLAY_SHORT_INITIAL_STOP_DISTANCE_ABS (got=null).
- **(c) HARD21:**
  - Artefactul `floorguard-pr-logs/e2e-2c0731c3/out-{base,head}-CompactAlpha/native_summary.json` dă eligibleWeekRoundTrips 11-04 34→34, 11-11 18→17, 11-18 8→8, 11-25 8→7, 12-02 5→5.
  - `eligibleWeeksMeetingHard21` = 1→1.
  - Raportul autorului (team/ctrader-floorguard-initial-stop-pr.md, sha256 8671ea93465e5fe63ee4d0ae8e31a9b7236520085800f4d3dbb6a3507f4f2960) conține corecția la linia 277. Cifra „34 → 30” apare doar ca valoare anterioară, corectată.
- `OWNER_SUSPEND.lock` lipsea la BEFORE și la AFTER.

## Rezerve închise

- **m-1 (F2, F3): ÎNCHISĂ.** Ambii mutanți sunt acum uciși de verificări dedicate.
- **I-4 (cifra HARD21 „34→30”): ÎNCHISĂ.** Este corectată la 34→34 în raportul autorului și confirmată în artefact.

## Rezerve rămase (în vigoare)

- **CI complet verde este obligatoriu înainte de merge.**
  - CI 53122240166 pe a718b859 este FAILURE pe HEAD_SOURCES_AUDIT_REPORT_NOT_BOUND și ENTRY_WITHOUT_AUDIT_CITATION (EXACT_ADDED și EXACT_REMOVED).
  - Pașii de după „PR” nu au fost încă validați.
- **WCL la distanța curentă nu este acoperit.** Lichidările de portofoliu IntradayC3 (24/24) rămân. Varianta A schimbă doar podeaua rezervei de slippage.
- **Cele 3 bypass-uri D1 minore (N1, N2, N5)** trec lint-ul D1 pe MxmCloud.CleanSlate.cs și compilează. Nu sunt blocante.
- **Economic NEDEMONSTRAT.**
  - OFF NET eligibil 27.7448 → 27.5037 EUR.
  - CompactAlpha NET −1.9223 → −2.9603 EUR, maxDD 15.47% → 16.16%.
  - O degradare a NET nu este un câștig, iar CI SUCCESS nu este o demonstrație economică.
- I-1, I-2, I-3, I-5 din raportul de bază rămân neschimbate. #1314 m-1 rămâne blocant pentru Dev/DEMO.

## Ce trebuie să facă autorul pentru ca legarea să treacă (simulat local de auditor)

1. Copiază acest addendum, byte-identic, în research/audit/internal-audit-pr1323-a718b859-binding.md.
2. Înlocuiește citarea din ambele reason-uri headSources (Program.cs, NCRA) cu citarea acestui addendum.
3. Adaugă în research/expq1_diff_lint_allowlist_audit.json, la citedEntries, 2 intrări `{kind, line, citation}` (EXACT_ADDED și EXACT_REMOVED, cu liniile exacte de mai sus) care citează acest addendum.
4. Re-îngheață ALLOWLIST_AUDIT_SHA256 în research/test_exp_warmup_prefix.py la noul sha al manifestului.

Citarea în comentariul din expq1_diff_lint.py nu este citită de verificator.

## Ce NU am verificat

- Nu am rulat integral suita research/test_exp_warmup_prefix.py și nici CI. Simularea locală a acoperit doar funcțiile de citare și legare (`_audit_binding_problem`, `_allowlist_audit_problems`).
- Nu am rerulat OFF și e2e la a718b859. Nu s-a schimbat nimic în src/ sau în Program.cs, iar valorile economice provin din artefactele de la 2c0731c3, coroborate cu CI 53109815925.
- Nu am verificat comportamentul pe cTrader Cloud real sau paritatea pe CPR9. Nu am activat nimic LIVE/DEMO/Cloud.
- Un raport fabricat integral nu poate fi detectat mecanic. Legarea acoperă exclusiv sha-urile și liniile de mai sus; orice alt sha necesită un audit și un addendum nou.
