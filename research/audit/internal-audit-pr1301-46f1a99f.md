# Re-audit delta #2 — PR #1301 (Val 2A) @ `46f1a99f` vs `dd2edab2` — ÎN LUCRU (scris incremental)

Auditor: MXM AUDITOR INDEPENDENT (AUDITOR INTERN, TRUTH MODE, Carta `0dc6b5db…`). Start: 2026-12-31 16:09 EET. Mod: strict READ-ONLY. Clona shallow e în `/workspace/mxm-audit-pr1301-46f1a99f`. Build-urile rulează secvențial. Martorii sunt SINTETICI.

## 1. BEFORE (16:10 EET)
- OWNER_SUSPEND.lock: **absent**.
- #1301 head: `46f1a99f2cb9ba9c405ea1a46d69d6fa5735b52b`, OPEN, MERGEABLE, base `c2fdf9ff` (ne-rebazat), 5 commit-uri.
- main: `efcc1a0c95e3ca34574460cfddaac953f7bd2b9d`.
- #1299 head: `bbd3920d5700bcb74c91625a74a5d4eeda58321b` (base `c2fdf9ff`).
- CI `52488358541`: „Verify native foundation”, pull_request, completed/success, headSha `46f1a99f`, creat 2026-12-29 11:10:27 EET.
- Raportul autorului: sha256 `93b19a43d5728356d3c738266cd30a916ef9f19320efe248f221f77c920521a3`, egal cu valoarea declarată.
- Raportul meu anterior: `3043e4e3…`.
- Delta `dd2edab2→46f1a99f`: 1 commit („pre-Dev conditions”), 5 fișiere, +458/−32:
  - `test_wave2a_passive_observer.py` +223/−15;
  - `track_c` +3/−1;
  - `wave2a_dev_attempt_ledger.json` +6 (nou);
  - `reading.py` +193/−15;
  - `Wave2APassiveObserver.cs` +33/−1.
- Linii în `src/`, `docs/`, `tests/`, `.github/`: **0**.

## 1. Verificări de bază pe head 46f1a99f (clonă shallow curată)
- Build Release -p:TreatWarningsAsErrors=true --no-incremental, secvențial: tests/Mxm.Checks → 0 W / 0 E; research/wave2eval → 0 W / 0 E.
- Mxm.Checks: PASS 18635, 0 FAIL (rc=0).
- Wave2Eval --selftest: SELFTEST_ALL_PASS, 149 PASS (149 nume distincte), 0 FAIL, 28 WAVE2A_* distincte.
- expq1_diff_lint vs c2fdf9ff: EXPQ1_DIFF_LINT_OK.
- Fingerprint recalculat independent: preregistration_sha256() = d5b4995a2f84631b11720dda060f602880c0f8251e5721d2eb4f7577232df52d = PREREGISTRATION_SHA256_PINNED.
- python -m unittest research.test_wave2a_passive_observer, MXM_WAVE2A_CROSS_REVISION=1, baseline implicit c2fdf9ff: Ran 43, OK (791 s). Worktree curat după rulare.
→ Cifrele autorului (18635 / 149 / 43/43 / lint OK) sunt REPRODUSE.

## 2. Martori SINTETICI (copie git archive 46f1a99f privată; nimic din repo modificat)
### 2.1 Acoperirea pinului d5b4995a (condiția 4)
| Martor SINTETIC | Fingerprint |
|---|---|
| W1 whitespace în semnătura holm() | SCHIMBAT (fail-closed, inclusiv la reformatare) |
| W6 comentariu adăugat în Wave2APassiveObserver.cs | SCHIMBAT |
| W2 _median modificat | NESCHIMBAT (gap) |
| W3 crypto_batch3_status modificat (apelat în gate_reading l.478) | NESCHIMBAT (gap) |
| W4 _cell_summary modificat (apelat în gate_reading l.476) | NESCHIMBAT (gap) |
| W5 research/wave2eval/Program.cs (cablează observatorul: l.1607 Parse, l.2653 OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms), l.3786 Telemetry) | NESCHIMBAT (gap) |
| W8 workflow mxm-custody-evaluation-and-research.yml / verify.yml | NESCHIMBAT (gap) |
| W9 src/.../MhTsrEngine.cs (motor Core observat) | NESCHIMBAT (gap) |
| W7 conținutul ledger-ului de încercări | NESCHIMBAT (by design; ledgerSha256 doar raportat) |

### 2.2 Ledger D ≤ 1 (condiția 3), attempt_state()
- L1 ledger gol → attempt 1
- L2 D listat + documentat → 2
- L3 D nedocumentat → MXM_WAVE2A_RERUN_NOT_AUTHORIZED:D_BLOCKED_UNTIL_TECHNICAL_CAUSE_DOCUMENTED
- L4 D, D → MXM_WAVE2A_RERUN_BUDGET_EXHAUSTED
- L5 INCONCLUSIVE înregistrat → MXM_WAVE2A_VALID_OUTCOME_ALREADY_RECORDED
- L6 intrare sub alt sha fără AMENDMENT → MXM_WAVE2A_UNDECLARED_PREREGISTRATION_CHANGE
- L7 alt sha + AMENDMENT → 1
- L8 numerotare cu gol → MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA
- L9 AMENDMENT cu toSha256 arbitrar ("junk" ≠ pinul curent) → 1 (toSha256 nevalidat; un rezultat VALID anterior poate fi "spălat" printr-un AMENDMENT)
- Workflow-urile nu scriu ledger-ul (grep ledger/attempt în .github/workflows: 0 potriviri Wave2A) → append manual prin PR; o rulare neînregistrată este invizibilă pentru cod.

### 2.3 ENGINE_ZERO_PREDICTIONS (condiția 5)
- K1 motor cu recorded=0 → ['ENGINE_ZERO_PREDICTIONS:E2']
- K2 cheie recorded lipsă → tot ENGINE_ZERO_PREDICTIONS
- K3 validate_telemetry fără recorded → MXM_WAVE2A_TELEMETRY_SCHEMA
- Nativ: InvalidReasons l.436 "else if (Registered > 0 && s.Recorded <= 0)"; selftest WAVE2A_ENGINE_ZERO_PREDICTIONS_INVALIDATES_RUN PASS.

### 2.4 Tabel MDE (condiția 1), recalculat din mde_table() (n_eff = limită SUPERIOARĂ)
| Clasă | H | n_eff UB | IC_req | MDE80 Holm α/126 | MDE/IC_req | putere 1×/2×/3× IC_req |
|---|---|---|---|---|---|---|
| FxMajor | 1 | 6240 | 0.1675 | 0.2186 | 1.31 | 0.000/1.000/1.000 |
| FxMajor | 4 | 1560 | 0.0840 | 0.1883 | 2.24 | 0.000/0.506/1.000 |
| FxMajor | 8 | 780 | 0.0595 | 0.2071 | 3.48 | 0.000/0.046/0.506 |
| FxMajor | 24 | 260 | 0.0405 | 0.2934 | 7.24 | 0.000/0.003/0.020 |
| EnergyCfd | 24 | 260 | 0.066 | 0.3166 | 4.80 | 0.000/0.011/0.115 |
| EquityCfd | 24 | 252 | 0.025 | 0.2830 | 11.32 | 0.000/0.002/0.005 |
| CryptoCfd | 24 | 365 | 0.041 | 0.2558 | 6.24 | 0.000/0.005/0.037 |

- Puterea la 1× IC_req = 0 prin construcție (H0: IC ≤ IC_req).
- Obiecția autorului la cifra mea anterioară (260 blocuri pentru toate H) este CORECTĂ pentru H1/H4, la limita superioară de blocuri. Pentru H24, MDE/IC_req de 4.8–11.3× confirmă că celulele H24 sunt neinformative.
- classify_outcome: C → INCONCLUSIVE, confirmsRc2=False mereu, cu subtipuri. A rămâne condiționat doar de semnificația Holm; e corect, fiindcă puterea mică nu invalidează o respingere cu α controlat.

## 3. Teste de integrare (worktree-uri locale în clona shallow, commit-uri LOCALE, zero push)
- Fișiere comune: main(c2fdf9ff..efcc1a0c) ∩ #1301 = .github/workflows/verify.yml, research/expq1_diff_lint.py, research/wave2eval/Program.cs; aceleași 3 pentru #1299 ∩ #1301; main ∩ #1299 = aceleași + tests/Mxm.Checks/Program.cs.
- 3.1 efcc1a0c + diff(c2fdf9ff..46f1a99f), git apply --3way: CURAT, 0 conflicte, 12 fișiere, +2458/−5 (commit local fe454ef0).
- 3.2 (ordinea nouă) + diff(c2fdf9ff..bbd3920d) #1299: CONFLICT în research/expq1_diff_lint.py (1 hunk, l.223–282: blocul EXACT_ADDED/EXACT_REMOVED Wave 1A din #1300 vs blocul #1299). Rezolvat local prin uniune (ambele blocuri), AST OK (commit local 70675c54). Program.cs, verify.yml, tests/Mxm.Checks/Program.cs se aplică curat.
  - Mutarea conflictului: înainte era #1300↔#1299; după noua ordine, autorul #1299 (al 4-lea în ordine) îl rezolvă la rebase. #1301 NU are conflict la rebase pe main.
- 3.3 Pin după rebase: preregistration_sha256() = d5b4995a… pe AMBELE arbori (efcc1a0c+#1301 și +#1299). #1299 nu atinge reading.py / track_c / Wave2APassiveObserver.cs → pinul rămâne stabil.
  - #1299 modifică însă research/wave2eval/Program.cs și src/Mxm.Core/CleanSlate/CausalOnlineEdgeCalibrator.cs (Wave 1B, opt-in, default OFF) — ambele în afara pinului (vezi 2.1).
- 3.4 d490e579: fingerprint-ul vechi (doar constante) este SUPERSEDAT de pinul literal d5b4995a; nu mai e referit de cod. Raportul autorului îl menționează ca înlocuit.

## 4. Mutanți (rulați 31.12.2026 16:37–16:58 EET, secvențial, pe copie git archive 46f1a99f privată)
- Harness: copie a team/wave2a-remediation/r2/mutants_r2.py (definițiile autorului neschimbate, + mutants_defs_r1.py). Bin dir propriu /tmp/audit-pr1301-46f1a99f/mutbin. Plus 5 mutanți ai mei (AN8, AN9, AN2C, AZ1, AZ2).
- Mod normal (pin activ) + mod repinned (atacatorul actualizează și pinul → doar testele comportamentale pot ucide). C#: judecat de --selftest nativ.
- **Control de mediu (important):** pe arborele NEmutat (fără .git) test_diff_lint_ok PICĂ mereu (1 failure / 35). Criteriul "rc≠0" al harness-ului ar număra deci orice mutant ca ucis. L-am rejudecat: ucis comportamental = ≥ 1 eșec în afară de test_diff_lint_ok (nFailing ≥ 2) în modul repinned.
- **Rezultat pentru cei 53 ai autorului:** 52/53 uciși comportamental + P3 ucis DOAR de pin (repinned: singurul eșec e lint-ul de mediu). Asta coincide exact cu afirmația autorului "53/53; 52/53 comportamental, P3 doar pin". → REPRODUS.
  - N1–N12 (definițiile autorului ale mutanților mei): 12/12 uciși comportamental. Exemple: N4 → test_fisher_z_literal_oracle; N5 → test_primary_arm_not_cherry_picked_after_results; N8 → WAVE2A_ANY_ENGINE_EXCEPTION_INVALIDATES_RUN; N9 → WAVE2A_TIME_BLOCKS_CROSS_SYMBOL_2SYM_20_TO_10; N11 → test_sealed_skip_is_exact_path_component.
- **Mutanții mei suplimentari (formularea originală din auditul dd2edab2):**

| ID | Mutație | Rezultat | Analiză |
|---|---|---|---|
| AN8 | C# InvalidReasons: erori ignorate pentru MHTSR | UCIS (WAVE2A_ANY_ENGINE_EXCEPTION_INVALIDATES_RUN) | – |
| AZ1 | Python ENGINE_ZERO_PREDICTIONS cu "< 0" | UCIS comportamental | – |
| AN9 | C# blocuri cheiate per simbol prin Symbol[0]<<48 + Symbol[1]<<40 (varianta mea originală N9) | **SUPRAVIEȚUIEȘTE** | Simbolurile din selftest, "SYA"/"SYB" (l.579–580), au primele 2 caractere identice, deci mutantul e echivalent pe datele de test. Varianta autorului (GetHashCode) e ucisă. Slăbiciune de date de test (m). |
| AN2C | C# s.Errors > 1 | SUPRAVIEȚUIEȘTE | ECHIVALENT: Fail() (l.273–278) setează mereu Disabled=true odată cu Errors++ (I). |
| AZ2 | C# ENGINE_ZERO_PREDICTIONS exclus pentru MHTSR | **SUPRAVIEȚUIEȘTE** | Selftest-ul tace doar EPistaBB1 (l.650), deci acoperirea e per-motor, nu "orice motor". Apărare în adâncime: Python recalculează kill_switch_reasons din contorul brut recorded (K1/K2). (m) |

## 5. Verdict PROVIZORIU (scris 31.12.2026 ~17:05 EET, înainte de build-urile pe arborii merge-uiți)
APPROVE WITH RESERVATIONS (provizoriu). Cele 5 condiții: 1 DA, 2 DA (cu 2 supraviețuitori minori ai mei), 3 PARȚIAL, 4 PARȚIAL, 5 DA.

## 6. Build-uri și teste pe arborii combinați (secvențial)
| Arbore | Build Release -warnaserror | Mxm.Checks | Wave2Eval --selftest | expq1_diff_lint | test_wave2a_passive_observer (CROSS_REVISION=1) |
|---|---|---|---|---|---|
| 46f1a99f (PR curat) | 0W/0E | PASS 18635, 0 FAIL | 149/149 ALL_PASS | OK vs c2fdf9ff | 43/43 OK (BASE c2fdf9ff) |
| efcc1a0c + #1301 (local fe454ef0) | 0W/0E | PASS 18670, 0 FAIL | 151/151 ALL_PASS | OK vs efcc1a0c | 43/43 OK (BASE=efcc1a0c, 601 s) |
| + #1299 bbd3920d, uniune lint (local 70675c54) | 0W/0E | PASS 18721, 0 FAIL | 171/171 ALL_PASS | OK vs fe454ef0 și vs efcc1a0c | 43/43 OK (BASE=fe454ef0, 312 s) |

- **Baseline l.35:** default-ul BASE_REF=c2fdf9ff din test devine învechit după rebase.
  - Local trebuie setat MXM_WAVE2A_BASELINE_REF la părintele merge-ului; am folosit efcc1a0c, respectiv fe454ef0, și testele trec.
  - În CI, verify.yml l.686–687 îl setează la HEAD^1, dar DOAR dacă diff-ul HEAD^1..HEAD atinge Wave2APassiveObserver.cs sau reading.py. Altfel CROSS_REVISION=0 și testele de identitate default-OFF sunt sărite.
- **#1299:** în arborele combinat, verify.yml l.665 are MXM_W1B_BASELINE_REF=c2fdf9ff hard-codat. Cu #1300 și #1301 deja în main, baseline-ul W1B devine învechit și trebuie mutat la rebase-ul #1299. Testul W1B nu l-am rulat.
- **Pinul d5b4995a e stabil** în ambii arbori combinați.

## 7. AFTER (31.12.2026 17:34 EET)
- OWNER_SUSPEND.lock: absent.
- #1301: 46f1a99f, NESCHIMBAT.
- main: efcc1a0c, NESCHIMBAT.
- **#1299 S-A MUTAT** bbd3920d → 174f34fd (52 fișiere, +3577/−220 față de bbd3920d, inclusiv Wave1aCrossAuthorityChecks; probabil rebase sau merge cu main). Nu atinge fișierele pinului Wave2A (grep wave2a/Wave2A/track_c_dev: 0). Testul de ordine din §3/§6 a fost făcut pe bbd3920d și NU a fost refăcut pe 174f34fd.
- #1305: 0b3e9cfd; #1306: 08a79b0b. Neauditate.

## 8. Inventar constatări (B / M / m / I) = 0 / 1 / 7 / 8
**Blocker:** niciunul.

**Major**
- **M-4 (NOU): pinul acoperă logica gate-ului, dar NU calea care produce datele măsurate.**
  - Neacoperite: research/wave2eval/Program.cs (l.1607 Parse, l.2653 OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms), l.3786 Telemetry), workflow-ul, motoarele Core (W5/W8/W9: fingerprint NESCHIMBAT).
  - În plus, CI rulează identitatea default-OFF Wave2A doar când se schimbă cele 2 fișiere ale observatorului (verify.yml l.686).
  - Consecință: o modificare post-preînregistrare a intrărilor observatorului în Program.cs (de exemplu de la #1299, care modifică Program.cs) nu schimbă pinul și nu declanșează verificările cross-revision.
  - Remediu propus: hash peste liniile w2aObs din Program.cs (sau peste un fișier de cablaj extras), plus jobul workflow Wave2A în _logic_doc; Program.cs adăugat în condiția CROSS_REVISION.
- M-3 (putere, din auditul anterior): REZOLVAT ca guvernanță (C→INCONCLUSIVE, confirmsRc2=False, tabel MDE în fingerprint). Limita de putere H24 rămâne inerentă datelor (I-3).

**minor**
- m-1: ledger-ul D ≤ 1 e corect ca logică, dar starea lui e manuală:
  - workflow-ul nu scrie ledger-ul, deci o rulare neînregistrată sau un ledger gol înseamnă mereu attempt 1 (L1);
  - toSha256 din AMENDMENT nu e validat față de pinul curent (L9), deci un rezultat VALID anterior poate fi deschis din nou cu un AMENDMENT arbitrar;
  - conținutul ledger-ului nu e în fingerprint (W7).
- m-2: helperii _median, crypto_batch3_status (gate_reading l.478) și _cell_summary (l.476) nu sunt în LOGIC_FUNCTIONS (W2–W4). Afectează doar ieșirea ungated/pending, nu celulele gate.
- m-3: mutantul meu AN9 (blocuri per simbol prin prefixul Symbol[0..1]) supraviețuiește, pentru că selftest-ul folosește simbolurile "SYA"/"SYB" cu prefix comun. Varianta autorului e ucisă. Remediu: simboluri distincte în primul caracter.
- m-4: mutantul meu AZ2 (ENGINE_ZERO_PREDICTIONS exclus nativ pentru MHTSR) supraviețuiește, fiindcă selftest-ul tace doar EPistaBB1 (l.650). Python acoperă, recalculând din contorul recorded.
- m-5 (fost m-N1): reziduul E501 rămâne și e documentat în KNOWN_LIMITATIONS.
- m-6: baseline-ul default din test (l.35, c2fdf9ff) e învechit după rebase. Local trebuie setat env-ul; CI e OK prin HEAD^1, dar condiționat ca la M-4.
- m-7: #1299 are MXM_W1B_BASELINE_REF=c2fdf9ff hard-codat în verify.yml, deci trebuie actualizat în noua ordine (problema ține de #1299).

**Info**
- I-1: AN2C (C# Errors>1) e un mutant echivalent, pentru că Fail() setează mereu Disabled.
- I-2: P3 (Track-C fără pin) e ucis doar de pin; apărarea e redundantă, iar autorul o declară corect.
- I-3: H24 are MDE/IC_req de 4.8–11.3× și putere la 3× ≤ 0.115, deci e neinformativ. Obiecția autorului pentru H1/H4 la limita superioară de blocuri e corectă; cifra mea anterioară (260 de blocuri pentru toate H) era conservatoare.
- I-4: d490e579 e supersedat de pinul literal d5b4995a, care rămâne neschimbat după rebase.
- I-5: inspect.getsource face pinul sensibil la reformatare (W1). E fail-closed, deci acceptabil.
- I-6: harness-ul de mutanți al autorului judecă după rc≠0. Într-un arbore fără .git, test_diff_lint_ok pică mereu, deci criteriul ar supra-număra. Am rejudecat după eșecurile non-lint.
- I-7: A nu e condiționat de putere, și e corect așa (α controlat de Holm).
- I-8: m-7 din auditul anterior (σ EST) nu a fost reverificat.

## 9. Cele 5 condiții pre-Dev
| # | Condiție | Stare | Dovadă |
|---|---|---|---|
| 1 | Tabel MDE în fingerprint + C→INCONCLUSIVE efectiv | **DA** | mde_table/mde_ic/power_one_sided/expected_n_eff în LOGIC_FUNCTIONS; mdePower/devSession în constants; classify_outcome l.521 cu confirmsRc2=False; mutanții C1, MDE1, MDE2 uciși |
| 2 | N2, N4, N5, N8–N12 uciși | **DA** (cu rezervă m-3/m-4) | definițiile autorului N1–N12: 12/12 comportamental; variantele mele originale: AN8 și AZ1 uciși, AN9 supraviețuiește (date de test), AN2C echivalent |
| 3 | Ledger D ≤ 1 stateful | **PARȚIAL** | attempt_state aplică corect L2–L8 (mutanții L1–L6 uciși), dar starea e un fișier menținut manual (m-1) |
| 4 | Pin runtime d5b4995a acoperă logica | **PARȚIAL** | DA pentru logica gate-ului (27 funcții + track_c wave2a_reading + .cs, verificat la runtime în 5 puncte, P1/P2 uciși); NU pentru Program.cs, workflow și Core (M-4), nici pentru 3 helperi (m-2) |
| 5 | ENGINE_ZERO_PREDICTIONS → INVALID | **DA** | C# l.436 + selftest; Python l.337 + validate_telemetry (K1–K3); Z1–Z3 uciși (AZ2 parțial, m-4) |

## 10. VERDICT FINAL (dual)
- **Tehnic (cod, gate, preînregistrare): APPROVE WITH RESERVATIONS.** 0 B / 1 M / 7 m / 8 I.
  - Delta răspunde efectiv la constatările dd2edab2. Cifrele autorului sunt REPRODUSE: 18635 checks, selftest 149, 43/43, mutanți 53/53 (52 comportamental + P3 doar pin).
  - Rebase-ul pe efcc1a0c e curat și pinul e stabil.
  - **Recomandare înainte de prima rulare Dev:** închiderea M-4, adică extinderea pinului și a gating-ului CROSS_REVISION la cablajul din Program.cs și la jobul workflow, plus m-1 (validarea toSha256 și o înregistrare automată sau verificabilă a rulărilor).
- **Economic: NEDEMONSTRAT.** Wave 2A e un observator pasiv. Nu există rulare Dev, BRUT/costuri/NET/equity/DD sau HARD21. CI SUCCESS nu demonstrează nimic economic. Pe Dev, celulele H24 sunt neinformative (I-3).
- **Ordinea de merge #1306 → #1305 → #1301 → #1299 → #1304:** #1301 nu are conflicte cu main. #1299, care vine după, moștenește conflictul de uniune din expq1_diff_lint.py și baseline-ul W1B învechit (m-7). #1299 s-a mutat între timp la 174f34fd, iar ordinea nu a fost retestată pe noul head.

## 11. Ce NU am verificat
- Ordinea pe head-ul nou #1299 174f34fd (am testat doar bbd3920d), precum și #1306/#1305/#1304.
- Testul W1B (research.test_wave1b_calibrator_convergence) și suitele exp_ab pe arborii combinați; NativeV5.
- Rularea Wave2A cu BASE_REF default c2fdf9ff pe arborii combinați (eșecul e așteptat, dar nu l-am demonstrat).
- Logurile complete ale run-ului CI 52488358541 (doar statusul și headSha); power_sim.py și amend_power.py ale autorului.
- Revizia semantică a modificărilor #1299 în Program.cs și în CausalOnlineEdgeCalibrator.cs (Wave 1B, default OFF).
- Orice rulare Dev sau date reale, economia, m-7 vechi (σ EST).
- Constatările mele s-au bazat pe martori SINTETICI (W1–W9, L1–L9, K1–K3) și pe mutanți. Nicio dată de piață.

## 12. Cleanup
Am șters clona /workspace/mxm-audit-pr1301-46f1a99f (cu worktree-urile m1/m2 și commit-urile locale fe454ef0/70675c54, niciodată împinse), plus /tmp/audit-pr1301-46f1a99f și /tmp/w2a_rd.diff. Am oprit doar PID-urile proprii (harness 2325290, terminat natural); fără pkill. Zero push, merge, comentarii sau dispatch.
