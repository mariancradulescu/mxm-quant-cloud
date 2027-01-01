# Audit intern independent — PR #1323 „FloorGuard A” @ 2c0731c3

Auditor: MXM AUDITOR INDEPENDENT (READ-ONLY, context separat). Cerut de: CTRADER (ask-ib2w3q), la ordinul DIRECTOR (ask-7uitck).
Data: 2027-01-01, ore EET (Europe/Bucharest).
Martorii și mutanții de mai jos sunt **SINTETICI**. Ei nu reprezintă o calificare economică.

## 0. Verdict (carta A4, dublu)

- **DIFF-SAFE: DA, cu rezerve.**
  - Modificarea este corectă și cauzală: distanța inițială se fixează la intrare și nu folosește informație viitoare.
  - Lanțul Replay/Cloud/wave2eval este coerent.
  - Mutanții F1, F4 și F5 sunt omorâți.
  - Doi mutanți au supraviețuit: F2 (podeaua de 10× mai slabă) și F3 (semnul în Replay). Sunt goluri de test (m-1).
- **SYSTEM-CORRECT: NEDEMONSTRAT.**
  - CI 53109815925 este FAILURE. Pasul „PR” a picat numai pe citările m-3 AUDIT_PENDING, iar 66 de pași ulteriori au fost SKIPPED, deci nu au fost validați în CI.
  - Lichidările de portofoliu IntradayC3 (24/24) nu sunt atinse de această variantă.
- **ECONOMIC: NEDEMONSTRAT. NET se DEGRADEAZĂ.**
  - OFF: NET eligibil 27.7448 → 27.5037 EUR (−0.2411).
  - CompactAlpha: NET −1.9223 → −2.9603 EUR (−1.0380). maxDD 15.47% → 16.16%.
  - Săptămânile HARD21 nu se îmbunătățesc.
  - Un CI verde ar valida doar contractele. Nu ar fi o demonstrație economică.
- **Verdict final: APPROVE WITH RESERVATIONS.** Inventar: B0 / M0 / m3 / I5.
  - Citarea este permisă pentru deblocarea m-3.
  - Merge-ul rămâne condiționat de un CI complet verde după citare, cu toți cei 66 de pași rulați.
- **#1322 m-1 (bypass-uri lint D1): ÎNCHIS pentru clasele raportate** (B1, B1b, B2, B3, B4, B5, B5b).
  - Rămâne un rezidual nou, minor: N1, N2 și N5 trec lint-ul și compilează (vezi m-2).
- **#1322 m-2 (mutanții P1/V1): ÎNCHIS.** Am reprodus independent: CBOT-F-20 omoară P1, iar CBOT-F-21 omoară V1.
- **#1314 m-1 (CSCSA:1992–1993, :2042–2043): neatins de acest PR.** Diff-ul CSCSA atinge doar :2325–2330. Rămâne blocant pentru Dev/DEMO.

## 1. Identitate și BEFORE = CLONE = AFTER

| Punct | Valoare |
|---|---|
| PR | https://github.com/mariancradulescu/mxm-quant-cloud/pull/1323 (OPEN) |
| head | 2c0731c3cd22de1af4d50f89f05356197d2716af (tree b1746f79) |
| base | main 318f5df32 |
| BEFORE (~10:19 EET) | head = 2c0731c3…; OWNER_SUSPEND.lock absent |
| CLONE | `git rev-parse HEAD` = 2c0731c3… (clonă superficială /workspace/mxm-audit-pr1323-2c0731c3, git init + fetch --depth=1 --no-tags); `git status` curat la final |
| AFTER (11:01:11 EET) | gh pr view → headRefOid 2c0731c3…, OPEN; lock absent |

BEFORE = CLONE = AFTER ✔

## 2. Perimetrul diff-ului (13 fișiere, +337/−26)

- **Cod executiv:**
  - NativeContinuousRiskAllocator.cs (+28)
  - CleanSlateReplayRunner.cs (+17)
  - CleanSlateBrokerLedgerBridge.cs (+18)
  - CleanSlateCloudStatelessAdapter.cs (+3)
  - research/wave2eval/Program.cs (1 linie)
- **Contracte și lint-uri:**
  - research/exp_warmup_prefix_off_source_pin.json
  - expq1_diff_lint.py
  - wave1a_d1_authority_lint.py
  - test_exp_warmup_prefix.py
  - test_wave1a_single_authority_e2e.py
- **Teste noi:** tests/Mxm.Checks/FloorGuardC1ProposalChecks.cs (145), CbotFillLoopPureChecks.cs (+31) și Program.cs (+1).

Perimetrul este mai larg decât „FloorGuard A”: include închiderea m-1/m-2 din #1322 (lint D1, CBOT-F-20/21) și **rebaseline-ul declarat** al identității OFF și al e2e CompactAlpha.

## 3. Corectitudine și cauzalitate FloorGuard A

- **NCRA:**
  - :52 adaugă `decimal? InitialStopDistancePrice = null`.
  - :646–664: ReserveBelowMinimum aplică podeaua `0.001 × (reserveFloorStopDistance > 0 ? reserveFloorStopDistance : stopDistance)` (:658).
  - :667–668: BookReserveFloorStopDistance ia valoarea inițială numai dacă este > 0. Altfel întoarce null, adică distanța curentă (comportamentul anterior).
  - Se folosește la :696 (FloorGuard pe carte) și la :783 (ramura Reject din Evaluate).
  - Candidatul folosește propria distanță planificată.
- **Cauzalitate ✔:**
  - Distanța este |intrare − stop|, calculată la fill sau la prețul țintă al pending-ului. Nu folosește prețuri viitoare.
  - Nu există ModifyPosition sau alte modificări de stop în cod, deci „inițial” = „la intrare”.
  - Reconstrucția broker este stateless: EntryPrice și StopLoss din poziție, sau TargetPrice și StopPrice pentru ordine.
- **Paritate Core–Replay–Cloud ✔ (static):**
  - Replay CSRR:2077–2082, folosit la :2113 (poziții), :2136 (held) și :2160 (pending, TargetPrice).
  - Bridge :368–372, folosit la :924 (poziții broker) și :1054 (pending).
  - Adapter CSCSA:2329 (entryPrice/stopPrice din decizie).
  - wave2eval Program.cs:1873 (`p.StopDistance`, fixat la intrare).
  - Sunt echivalente cât timp stop = intrare ± distanța planificată. Paritatea nu a fost verificată pe CPR9 (vezi §10).
- **Observație:** funcția este **duplicată** (Replay, private, și Bridge, public), cu corpuri identice. O mutație într-una nu e prinsă de cealaltă (vezi F3).

## 4. Efect asupra riscului

- **Direcția efectului:**
  - După o mișcare favorabilă, distanța curentă crește. Podeaua rămâne ancorată la 0.001 × distanța inițială, deci **se relaxează** față de main (acesta este scopul).
  - După o mișcare adversă, podeaua **devine mai strictă** decât pe distanța curentă.
- **WCL neschimbat:** WCL-ul (EffectiveWorstCaseLossEur) rămâne pe distanța CURENTĂ.
  - Sintagma autorului „WCL la distanța curentă NEacoperit” înseamnă că varianta A schimbă doar podeaua rezervei de slippage (REJECT/FLOOR_GUARD pe rezervă). Nu schimbă WCL-ul din testul de portofoliu E − ΣWCL < 0.72·Peak.
  - Consecință: cele 24/24 închideri IntradayC3 prin lichidare de portofoliu rămân. 17 depind de WCL-ul pe distanța curentă (13 dintre ele în profit), iar 7 sunt în breach și pe distanța inițială. **Nerezolvat.** Este o constatare deschisă, în afara PR-ului (I-1).
- **Riscul măsurat:**
  - OFF: maxContinuousDrawdownFraction 0.08503 neschimbat; breach-uri ≥30% = 0.
  - CompactAlpha: maxDD 0.15469 → 0.16159 (+0.69 pp, sub 30%); breach-uri ≥30% = 0.
  - Riscul crește ușor, iar câștigul este zero.

## 5. Minimalitatea allowlist-urilor

- **expq1_diff_lint.py (~:281):** exact 1 EXACT_ADDED și 1 EXACT_REMOVED, pentru linia Program.cs:1873. Minim ✔.
- **OFF source pin (research/exp_warmup_prefix_off_source_pin.json):**
  - Două intrări headSources sunt **înlocuite**: Program.cs → ad3571a8… (înlocuiește intrarea bbe0e482 citată de auditul #1301) și NCRA → 77505ddb… (înlocuiește bad99455, citată de auditul #1309).
  - reason = AUDIT_PENDING; s-a adăugat o intrare reanchorHistory.
  - Este minim ca număr de intrări, dar citările auditurilor #1301 și #1309 dispar din reason (I-2).
- **Lint D1 (MCCS):** sunt adăugate pin-uri de număr: CleanSlateCbotFillLoop=1, SubmitEntry=0, ledger=/currentBars=/symQuote= câte 1, operatori compuși=0, tuple=5, out var=1, CBOT_CALL_UNGUARDED=1. Sunt proporționate cu bypass-urile raportate.
- **Rebaseline OFF (test_exp_warmup_prefix.py ~:469–492, ~:908–930):**
  - Identitatea byte-cu-byte baseline == head a fost înlocuită cu hash-uri fixate pe ambele părți (baseline efcc1a0c nemutat).
  - `_stable` elimină `provenance.inputs` din hash-ul out/wave2_custody_evaluation.json, cu justificarea mtime-ului din antetul gzip.
  - Garda T1 (provenance.plan) rămâne. Slăbire îngustă și justificată (I-3).

## 6. Cifrele TRUTH ale autorului (verificate din artefacte și din CI)

**OFF** (team/floorguard-pr-logs/off-2c0731c3, native_summary.json sha base 80f35325…, head 6b1743e9…):
- Aceste hash-uri coincid cu OFF_REBASELINE_*_SHA256 din test.
- test_off_evaluation_byte_identical_to_main a trecut în CI. Deci **CI a reprodus independent** ieșirea OFF head.

| Metrică | base | head |
|---|---|---|
| admittedEntries | 131 | **135** ✔ |
| eligibleNetProfitEur | 27.744846040239718 | **27.50374452707932** ✔ (−0.2411) |
| hard21EligibleTrades | 130 | 134 |
| floorGuardClosed | 2 | 0 |
| eligibleWeeksMeetingHard21 | 3 | 3 (neschimbat) |
| maxContinuousDD | 0.08503365 | 0.08503365 |
| REJECT_XIXA / ADMIT_BREAKER_MIN_VOLUME | 38 / 116 | 27 / 120 |

**CompactAlpha e2e** (artefacte autor; **confirmat și în CI**, WAVE1A_E2E_BASE/HEAD):

| Metrică | base | head |
|---|---|---|
| netProfitEur | −1.922339466952214 | **−2.9602693190404588** ✔ (−1.0380) |
| admittedEntries / cycles | 108 / 130 | 102 / 124 |
| floorGuardClosed | 2 | 0 |
| hard21EligibleClosedCycles | 108 | 102 |
| maxContinuousDD | 0.15469 | 0.16159 |
| săptămâni RT 11-04 / 11-11 / 11-18 / 11-25 / 12-02 | 34 / 18 / 8 / 8 / 5 | **34** / 17 / 8 / 7 / 5 |

- **Corecție:** afirmația „HARD21 34→30, 18→17, 8→7” NU este susținută. Artefactul arată **34→34**, 18→17, 8→8, 8→7, 5→5, adică nicio săptămână nu se îmbunătățește.
- Singura săptămână ≥21 (34) rămâne singura.
- **O degradare a NET nu este un câștig.**

## 7. CI 53109815925 (job „verify”)

- **Pasul 64 „PR”:** 92 de teste, 25 de eșecuri, **toate legate de citări**:
  - 20 × `OFF_SOURCE_PIN_CHANGED:HEAD:HEAD_SOURCES_AUDIT_CITATION_MISSING …research/wave2eval/Program.cs`.
  - 3 teste așteptau alt token (AUDIT_REPORT_NOT_BOUND, DISK_ONLY_BASELINE_REWRITTEN, HEAD_SOURCES_AUDIT_REPORT_NOT_BOUND) și au primit citation-missing. Sunt **mascate**, nu sunt regresii confirmate.
  - 2 × `ENTRY_WITHOUT_AUDIT_CITATION` (EXACT_ADDED/EXACT_REMOVED pentru linia Program.cs).
- **Eșecul de citare pentru NCRA (77505ddb)** este mascat de primul path (Program.cs). Va apărea abia după ce Program.cs este citat. Prin urmare, citarea trebuie pusă pe **ambele** intrări headSources și pe ambele intrări expq1.
- **Eroare secundară:** upload de artefact la „Preserve actual native framework identity”.
- **Bilanțul pașilor:** 65 success, 2 failure, **66 skipped**.
  - Înainte de „PR” au trecut: D1 lint (WAVE1A_D1_LINT_SELFTEST_OK, _OK 586 files), EXPQ1_DIFF_LINT_OK și e2e Wave1A (ok).
  - Pașii de după „PR” nu au rulat.
- **Afirmația autorului** „build 55/55 0W/0E, PASS 18791” este confirmată din loguri (build-all-2c0731c3.log, checks-2c0731c3.log) și independent de mine (baseline PASS 18791, 0W/0E cu TreatWarningsAsErrors).

## 8. Raportul autorului este STALE

team/ctrader-floorguard-initial-stop-pr.md (sha 94597730…) nu descrie head-ul:
- spune că expq1 are diff 0 și că lint-ul FAIL;
- spune că test_off_evaluation_byte_identical_to_main FAIL;
- listează headSources ba61c253/4a6645ac, nu ad3571a8/77505ddb.

Cifrele economice din el sunt însă corecte (34→34). I-4.

## 9. Mutanți și martori (SINTETICI; Mxm.Checks, build -m:1 cu TreatWarningsAsErrors, secvențial)

| ID | Mutație | Rezultat |
|---|---|---|
| BASELINE | — | PASS 18791, 0W/0E |
| P1 (#1322) | latura prețului de fill inversată (CleanSlateCbotFillLoop) | **KILLED** de CBOT-F-20 |
| V1 (#1322) | CommitFill pe volumul cerut | **KILLED** de CBOT-F-21 |
| F1 | NCRA :658, referința curentă în loc de cea inițială | **KILLED** (FGC1_PROPERTY… states=214 violations=121) |
| F2 | NCRA :668, `? d / 10m` (podea de 10× mai slabă pe carte, constantă) | **SUPRAVIEȚUIEȘTE** (PASS 18791) |
| F3 | Replay :2080, `Math.Abs(e−s)` → `e−s` (semn; short → null → fallback tăcut) | **SUPRAVIEȚUIEȘTE** (PASS 18791) |
| F4 | Bridge :924, (StopPrice, StopPrice) → distanța inițială se pierde | **KILLED** (FGA_CLOUD_RECONSTRUCTS… got=null) |
| F5 | Replay :2113, referința curentă (ObservedMarketPrice) în loc de EntryPrice | **KILLED** (FGA_REPLAY_SUPPLIES…) |

- **Off-by-one:** nu există index sau buclă în logica nouă. Echivalentul relevant („> 0” vs „≥ 0” la fallback) este acoperit de FGA_CLOUD_MISSING_* (fail-closed).
- **Lint D1 pe MCCS (copii mutate, compilate cu src/Mxm.Cloud):**
  - Omorâte: B1, B1b, B2, B3, B4, B5, B5b, N3 (captură în funcție locală), N4 (using alias).
  - **Trec lint-ul și compilează (rc=0):**
    - N1 `(ledger.OpenPositions as List<…>)?.Clear();`
    - N2 `System.Threading.Interlocked.Exchange(ref ledger, ledger with {…});`
    - N5 `if (eval.AdvisoryOrderIntents is List<…> li) li.Reverse();`

## 10. Inventar B / M / m / I

- **B:** niciuna.
- **M:** niciuna.
- **m-1 (goluri de test pe o gardă de risc):**
  - F2 (NCRA:667–668) supraviețuiește: nicio verificare nu fixează **mărimea** podelei pe expunerile din carte. O slăbire ×10 (sau mai mare) a FloorGuard trece de Mxm.Checks.
  - F3 (CSRR:2080) supraviețuiește: martorul Replay acoperă doar LONG, iar pentru SHORT varianta A ar fi dezactivată tăcut.
  - Modificări cerute (un singur test, fără rundă nouă):
    - un caz „rezervă < 0.001 × distanța inițială ⇒ FloorGuard marchează expunerea”;
    - martorul Replay/Bridge în varianta SHORT.
  - Nu am verificat dacă pin-urile de hash OFF sau e2e ar prinde F2/F3 în CI.
- **m-2 (rezidual #1322 m-1):**
  - N1, N2 și N5 ocolesc pin-urile de număr ale lint-ului D1 în MxmCloud.CleanSlate.cs și compilează.
  - Lint-ul este textual: mutațiile prin referință, prin apel de metodă sau prin ref nu sunt acoperite.
  - Nu este blocant. Recomandat: interdicții `Interlocked\.` / `ref ledger` și cast-uri la List pe câmpurile ledger/eval.
- **m-3 (CI incomplet):**
  - 66 de pași SKIPPED. Eșecul de citare pentru NCRA este mascat, la fel și 3 așteptări de token.
  - Modificare cerută: citarea pe ambele intrări headSources (Program.cs ad3571a8…, NCRA 77505ddb…) și pe ambele intrări expq1, apoi CI complet verde.
- **I-1:** cele 24/24 lichidări de portofoliu IntradayC3 (WCL pe distanța curentă) nu sunt abordate. Constatare deschisă, în afara PR-ului.
- **I-2:** citările auditurilor #1301 și #1309 dispar din reason-ul headSources înlocuite. Trasabilitatea rămâne doar prin reanchorHistory.
- **I-3:** `_stable` exclude provenance.inputs din hash-ul raportului de custodie. Slăbire îngustă, justificată.
- **I-4:** raportul autorului este STALE față de head (§8), iar cifra „34→30” vehiculată este greșită (corect: 34→34).
- **I-5:** dacă stop-urile devin vreodată modificabile, „distanța inițială” reconstruită din broker devine tăcut distanța modificată. Este nevoie de un martor la momentul introducerii ModifyPosition.

## 11. Ce NU am verificat

- Nu am rerulat eu OFF și e2e. Am folosit artefactele autorului, coroborate cu CI (hash-urile OFF și WAVE1A_E2E_* coincid).
- Nu am rulat un mutant în wave2eval Program.cs:1873 și nici mutanți F2/F3 prin pipeline-ul CI (pin-urile de hash).
- Nu am verificat paritatea Core–Replay–Cloud pe CPR9 sau pe date reale. Paritatea este doar statică și sintetică.
- Nu am verificat cei 66 de pași CI SKIPPED (D3b, gărzi OOS și altele).
- Nu am verificat comportamentul pe cTrader Cloud real: nu am activat nimic LIVE/DEMO/Cloud.
- Nu am reverificat #1314 m-1 dincolo de faptul că diff-ul nu atinge acele linii.

## 12. Abateri și igienă

- **Build-uri:** toate au rulat secvențial, cu -m:1 și cu așteptare dacă rula alt `dotnet build`.
  - Un alt agent (wt-cloud-margin-canonical) a pornit propriul build și rulare Mxm.Checks (~10:22–10:26 EET) în timp ce rula testul meu BASELINE. A fost o suprapunere de **rulare**, nu de build.
  - Nu am oprit niciun proces străin. Procesele mele s-au terminat singure; runner-ul a scris DONE la 10:52:43 EET.
- **Fără** push, merge, comentarii sau dispatch. Nu am scris nimic în /workspace/mxm-work/ în afara acestui raport. ZERO modificări OWNER_SPEC. Nicio decriptare.
- Clona /workspace/mxm-audit-pr1323-2c0731c3 a fost ștearsă după acest raport.

## 13. Linia de citare pentru autor

`audit: team/internal-audit-pr1323-2c0731c3.md sha256:<vezi SHA-256 raportat separat de coordonator>`
