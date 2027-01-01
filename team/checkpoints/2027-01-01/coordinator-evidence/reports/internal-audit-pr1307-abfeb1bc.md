# AUDIT INTERN (COMPLET): PR #1307, tarife istorice (comision, swap, rollover), head abfeb1bc

- **Auditor:** MXM AUDITOR INDEPENDENT, TRUTH MODE, READ-ONLY. Fereastra: 01.01.2027, 03:55–04:10 EET (UTC+2).
- **Lock OWNER_SUSPEND:** ABSENT la start (03:56:04) și la reverificare (04:05:18).
- **PR #1307** „fix(terms): OOS_DATED_TERMS gate + historical tariff table with archived provenance (draft)”, branch `fix/oos-dated-terms`. Head curent `abfeb1bc8b290b112c21f1a30168247bad2cddc1` (tree `9fd89324…`), neschimbat față de head-ul cunoscut. OPEN, **CONFLICTING / DIRTY**.
- **Main:** `94c166dff4510fbd936783138737fdd32278c974` (03:34:30 EET). Baza de merge `efcc1a0c95e3ca34574460cfddaac953f7bd2b9d`. PR-ul e **în urmă cu 8 commit-uri** (ahead 5). `git merge-tree --write-tree --merge-base=efcc1a0c 94c166df abfeb1bc` dă **2 conflicte**: `.github/workflows/verify.yml` (main :613-626, pasul #1305 pentru test_exp_warmup_prefix, față de pasul OOS_DATED_TERMS al PR-ului) și `research/wave2eval/Program.cs` (main :3796-3800, linia Wave 1B `w1bFlags`, față de linia `OosDatedTerms.Telemetry()`). Ambele se rezolvă păstrând ambele laturi.
- **CI `52990095996`**: success, headSha abfeb1bc, 17:24:16 → 17:34:42 EET, 31.12.2026. A rulat pe baza veche, nu pe main 94c166df.
- **Clonă:** shallow `git init` + `fetch --depth=1 --no-tags` pe abfeb1bc, pe main 94c166df și separat pe baza efcc1a0c. Fără full clone, fără `--deepen`. Istoricul adus: 3 commit-uri de adâncime 1.

## Verdict dual (A4)
| Axă | Verdict |
|---|---|
| **Tehnic** | **NO GO pentru integrare** pe abfeb1bc: 0 B / 4 M / 6 m / 4 I. Blocante: conflictele cu main (M-1) și regula m-3 (M-2). M-3 (statusul VERIFIED moștenit de scenariul stress) trebuie reparat înainte ca CTRADER să lege Core de tabel, pentru că grila de paritate îl fixează ca obligatoriu. M-4 (sigilarea) cere o decizie DIRECTOR. |
| **Economic** | **UNDEMONSTRATED**. Tabelul și gate-ul nu evaluează niciun rezultat economic. Cazul central istoric nu e evaluat de rularea nativă (declarat în KNOWN_LIMITS). |

## 1. PROXY / UNKNOWN → VERIFIED
- **Loaderul nu promovează implicit.** Statusul se compară exact și case-sensitive: `"proxy"`, `"Proxy"`, `"Verified_Archived_Official"`, `"VERIFIED"` și `"VERIFIED_ARCHIVED_OFFICIAL "` sunt respinse cu `STATUS_INVALID`. Argumentele `purpose`/`scenario` cu altă capitalizare sunt respinse cu `LOOKUP_ARGUMENT_INVALID`. Nu există fallback la tariful curent: un câmp null refuză (`TERMS_UNKNOWN_NULL_FIELD`), iar opt-in-ul adaugă etichetele PROXY + OOS_DATED_TERMS fără să schimbe `status`. Nu există comparații case-insensitive pe status (singurul `.lower()` e pe exponentul numerelor, historical_tariffs.py:137).
- **Mutant A1** (lookup întoarce VERIFIED pentru orice PROXY), historical_tariffs.py:339: **KILLED** de `proxy_status`, `proxy_central_status`, `margin_tiers_in_window`.
- **Cale de promovare la nivel de date (m-1):** validatorul `validate` (historical_tariffs.py:234-238) cere pentru VERIFIED doar ca sursele centrale să fie `ARCHIVED_OFFICIAL_PAGE` cu archiveUrl și snapshot. Nu verifică dacă pagina chiar numește instrumentul. `COMMISSION/energy/1701830983000` e PROXY tocmai pentru că energia nu e numită, dar citează S1–S5. Dacă îi schimb doar statusul în VERIFIED, `TariffTable` **acceptă**, iar NatGas iese VERIFIED, `is_verified=True`, `central_case_status=VERIFIED_CENTRAL`. Cu manifestul original, `load_table` refuză (`MANIFEST_SHA256_MISMATCH`). Cu manifestul actualizat, `load_table` acceptă. Testul `proxy_promoted_rejected` (test_historical_tariffs.py:96-100) schimbă simultan sursa în CAP_ZERO, deci verifică tipul sursei, nu promovarea. Promovarea e totuși prinsă de `proxy_status` (:92), care fixează NatGas = PROXY. Deci promovarea cere modificarea tabelului, a manifestului și a testului, adică e vizibilă în diff, dar validatorul nu o împiedică.

## 2. Mutantul PROXY-echivalent
- **A2:** un PROXY al cărui bloc central e identic cu blocul central al unei intrări VERIFIED (aceeași componentă) devine VERIFIED. Pe NatGas (comision 0, identic cu index/crypto/silver VERIFIED) rezultatul e VERIFIED, fără eticheta PROXY, iar cazul central devine VERIFIED_CENTRAL. **KILLED** de `proxy_status` și `proxy_central_status`.
- **A4:** `central_case_status` declară VERIFIED_CENTRAL dacă rata e 0, ignorând statusul. **KILLED** de `proxy_central_status`.
- **A7:** PROXY devine VERIFIED doar pe `scenario="stress"`. Oracolul de mutație (`checks()`) **nu îl ucide**, dar suita completă îl ucide: `test_parity_grid_matches_reference_loader` (4 nepotriviri de status) și `test_build_is_deterministic_and_manifest_pinned`. Concluzie: statusul contează, nu doar valoarea, iar testele îl apără. Observație minoră (m-5): harness-ul de mutație al autorului folosește doar `checks()`.

## 3. Comisionul minim pe acțiunile US
- **Central (Dev):** `AAPL.US` COMMISSION central = 0.02 PER_UNIT PER_SIDE, `minCommissionPerSide = null`. Am verificat în copiile locale D14 (`team/d14-sources`) că S1–S5 conțin „US Share and ETF CFDs 0.02 USD per share No minimum commission”. Corect.
- **Stress:** `COMMISSION/equity_us/1701830983000` stress (historical_tariffs.v1.json:834-889) = 0.02 PER_LOT, minim 0.02 USD PER_SIDE_PER_ORDER, din captura CAP_EQ (2026-11-05, după fereastră). README:25 spune că „CTRADER's Core uses `stress` for risk decisions”. Deci minimul capturat **va fi folosit în deciziile de risc din Dev**, ca scenariu stress. Asta e acceptabil doar dacă rămâne etichetat. Problema e statusul: vezi M-3.

## 4. Proiecția rollover și granița OOS
- Proiecția începe la `projectionFromUtcMs = 1798675200000` (2026-12-31T00:00Z), cu 1462 de instanțe proiectate din 5113. Confirmat prin numărare.
- În Dev, `next_at_or_after(open)` pentru ultimul ms Dev (1759276799999) dă 1759352400000 (2025-10-01T21:00Z), care nu e proiecție. Orice deschidere din Dev are rollover-ul următor în cel mult o zi, deci **nicio instanță PROJECTION nu poate fi consumată în evaluarea Dev**.
- Pentru REPORTING/SENSITIVITY după 2026-12-31, instanțele proiectate sunt folosite, iar rezultatul nu poartă nicio etichetă PROJECTION (m-3).
- Granița OOS: `purpose ∈ {DEV_DECISION, QUALIFICATION}` refuză `open_ms >= 1759276800000` sau o intrare care începe la/după graniță (historical_tariffs.py, `TERMS_EFFECTIVE_AFTER_DEV_USED_FOR_DEV`). Verificat la 1759276800000, 1798675199999 și 1893456000000. REPORTING/SENSITIVITY pot citi după graniță, ceea ce e permis doar în afara unei decizii Dev.
- **Poarta nativă** compară `ObservedAtUtcMs > firstMs` (Program.cs:3829), unde `firstMs` e prima bară H1 încărcată (Program.cs:1602), nu granița Dev. E fail-closed și etichetat, dar nu e legat de 2025-10-01 (I-2).

## 5. Fixture-ul de rollover
- sha256 fișier = `208f47fa33cfda1ecf6b8e4545d8cea43a867c52a3cdb7e0a039e8a2d0f2f7b5`, identic cu MANIFEST.json. `instantsSha256` = `b8e1b512…c3ac`. `build_rollover_instants --check` → `ROLLOVER_INSTANTS_OK`, `ROLLOVER_COVERAGE_OK days_left=1460`. `build_historical_tariffs --check` → OK.
- **Verificare independentă pe toate cele 5113 instanțe**, cu zoneinfo America/New_York: toate sunt la 17:00 ora New York, câte una pe fiecare zi calendaristică NY, fără goluri, de la 2017-01-01 la 2030-12-31. Ora UTC e 21:00 (3332 instanțe, EDT) sau 22:00 (1781, EST).
- Eșantion (toate prezente în fișier):

| Data NY | Zi | UTC | Observație |
|---|---|---|---|
| 2024-03-08 | vin | 22:00Z EST | înainte de DST |
| 2024-03-10 | dum | 21:00Z EDT | trecere DST primăvară |
| 2024-11-02 | sâm | 21:00Z EDT | înainte de DST |
| 2024-11-03 | dum | 22:00Z EST | trecere DST toamnă |
| 2025-03-09 | dum | 21:00Z EDT | trecere DST |
| 2025-11-02 | dum | 22:00Z EST | trecere DST |
| 2026-03-08 / 2026-11-01 | dum | 21:00Z / 22:00Z | treceri DST |
| 2027-03-14 / 2027-11-07 | dum | 21:00Z / 22:00Z | treceri DST, PROJECTION |
| 2024-10-02 | mie | 21:00Z | triple swap miercuri (tripleDay WEDNESDAY, v1.json:955) |
| 2024-12-25 | mie | 22:00Z | Crăciun |
| 2025-01-01 | mie | 22:00Z | Anul Nou |
| 2025-04-18 | vin | 21:00Z | Vinerea Mare |
| 2024-10-05 / 2024-10-06 | sâm/dum | 21:00Z | weekend inclus (conservator) |
| 2030-12-31 | mar | 22:00Z | ultima instanță, PROJECTION |

- Zilele de sărbătoare și weekendurile sunt incluse ca rollover-uri. Pentru decizia INTRADAY asta e conservator (refuză mai des), dar nu reproduce calendarul real al brokerului (I-3).

## 6. Sigilarea
- **Swap:** toate valorile `swapLong`/`swapShort` sunt null, în central și în stress. Inventarul spune „captured broker rate (sealed…)”. OK.
- **Levierul capturat per simbol:** stress MARGIN are toate valorile null (`CURRENT_BROKER_DYNAMIC_LEVERAGE_CAPTURE_OOS_DATED`). OK.
- **În clar în PR:**
  - comisioanele centrale și stress: FX 3.00/lot/parte, XAU stress 3.50, acțiuni US 0.02/acțiune și minimul stress 0.02 (v1.json, parity_grid.json, inventory.csv);
  - plafoanele retail ESMA per simbol și **treptele profesionale CySEC per simbol** (de ex. MARGIN/EURUSD/1715731200000, v1.json:1344; XAUUSD:1520);
  - `broker: "… Razor account …"` (v1.json:4).
- **Decizie argumentată:** comisioanele centrale, plafoanele ESMA și treptele profesionale publicate vin din pagini oficiale publice Pepperstone/CySEC, nu din contul autentificat. Totuși, comisionul depinde de grupul de cont (Razor), iar treptele de levier per simbol sunt exact „profilul de levier per simbol”. Regula DIRECTOR (#1308) spune că aceste câmpuri sunt SIGILATE și că cele ambigue sunt sigilate. În plus, #1310 a sigilat D32 (marjă, cost cu comision). Publicarea lor aici e deci **ambiguă** și cere o declarație explicită a DIRECTOR: „publice asumate, pentru că sunt tarife publicate de broker”, sau sigilare. Valorile stress de comision provin din capturi de broker deja comise în clar pe main (`docs/PDR1_…`, `SEM1_…`, `prospective_original_contract_cost_parity_20261108.json`), deci PR-ul nu le expune prima dată. Clasific: **M-4, condiționat de decizia DIRECTOR**.

## 7. Zone interzise
- **OWNER_SPEC:** blob `2306b83383c559279b079d126e54dcf8478a2020` pe abfeb1bc și pe main. Neatins.
- **research/guard.py:** blob `b54b394c…` identic pe abfeb1bc și main. Neatins.
- **Workflow-ul de custodie:** neatins. Singurul workflow modificat e `.github/workflows/verify.yml` (+5, un pas nou).
- **headSources / pin:** `research/exp_warmup_prefix_off_source_pin.json` nu există pe abfeb1bc și nu e atins.
- **Allowlist expq1/lint: ATINS.** `research/expq1_diff_lint.py` adaugă 3 linii în EXACT_ADDED (:63-65) și 1 linie în EXACT_REMOVED (:264). Pe arborele de merge cu main 94c166df, `_allowlist_audit_problems()` dă **4 × `ENTRY_WITHOUT_AUDIT_CITATION`**. Regula m-3 nu e îndeplinită (M-2). Fișierul `expq1_diff_lint_allowlist_audit.json` nu e modificat de PR, dar manifestul e înghețat prin sha, deci citarea cere și actualizarea lui, revizuită în diff.

## 8. Build, teste, paritate
- `dotnet build research/wave2eval` și `tests/Mxm.Checks`, Release, `-m:1`, `TreatWarningsAsErrors=true`: 0 avertismente, 0 erori. Wave2Eval `--selftest` → `SELFTEST_ALL_PASS`. Mxm.Checks → `PASS 18670`.
- `python -m unittest research.test_historical_tariffs`: 26/26 OK, inclusiv e2e nativ pe fixture SINTETIC. Autorul raportează MUTANTS_KILLED 42/42, GEN 6/6, GUARD 8/8. `expq1_diff_lint efcc1a0c` → OK.
- **Paritatea Core–Replay–Cloud:** PR-ul nu modifică `src/`. Singurul cod C# atins e `research/wave2eval` (OosDatedTerms.cs nou și 3 linii în Program.cs). Consumul costului în Core nu e legat de tabel: README spune că legarea o face CTRADER, ulterior. Paritatea parserului C# se va verifica pe `fixtures/parity_grid.json` (113 cazuri) în PR-ul CTRADER. **Neaplicabil acum**, cu rezerva M-3.
- Abatere de procedură: la pornirea build-urilor mele rula un `dotnet build` al altui audit (mxm-audit-pr1309-6d8b34d0-notes). Nu am omorât niciun proces.

## Constatări
**Blocante / majore (4 M)**
- **M-1 Conflicte cu main 94c166df.** PR în urmă cu 8, CONFLICTING: `.github/workflows/verify.yml` și `research/wave2eval/Program.cs:3796-3800` (arborele de merge). Fix: rebase/merge cu main, păstrând ambele laturi, apoi CI pe noul head.
- **M-2 m-3 neîndeplinit.** Cele 4 intrări noi din allowlist (expq1_diff_lint.py:63-65 și :264) nu au citare de audit: 4 × `ENTRY_WITHOUT_AUDIT_CITATION` pe merge. Fix: raportul de audit comis sub `research/audit/`, `citedEntries` cu `audit: team/<raport>.md sha256:<…>`, actualizarea constantei manifestului, revizuită în diff. Acest raport poate servi drept citare după ce e comis acolo de echipă. Eu nu comit nimic.
- **M-3 Scenariul stress moștenește statusul VERIFIED al intrării.** historical_tariffs.py:339 întoarce `e["status"]` indiferent de scenariu. `lookup("AAPL.US", Dev, COMMISSION, "stress")` → `VERIFIED_ARCHIVED_OFFICIAL`, `is_verified=True`, deși tariful e captura OOS_DATED cu minimul de 0.02 (proveniența întoarsă e CAP_EQ). La fel XAUUSD stress 3.50 și EURUSD stress. Grila fixează asta: parity_grid.json:35 (G01-S) și :483 (G09-S, AAPL.US stress) au status VERIFIED. Inventarul pune VERIFIED pe rândul `minCommission` al cărui stress e minimul capturat (oos_dated_terms_inventory.v1.csv:3, :10). Cum README:25 cere Core să folosească stress pentru risc, un consumator care decide după `status`/`is_verified` tratează captura drept verificată. Fix: pentru `scenario="stress"` statusul întors să fie PROXY (sau un câmp separat `scenarioStatus`), etichetele STRESS_CURRENT_TARIFF + OOS_DATED_TERMS obligatorii, grila și inventarul actualizate, plus un test care cere ca stress să nu fie niciodată `is_verified`.
- **M-4 Sigilare ambiguă** (§6). Comisioane, plafoane ESMA și trepte profesionale per simbol în clar. Fix: decizie DIRECTOR consemnată. Dacă sunt sigilate: tabelul cu valori se mută în custodie, iar public rămân statusurile, intervalele și sha-urile.

**Minore (6 m, grupat)**
- m-1 Validatorul nu leagă VERIFIED de conținutul sursei; testul `proxy_promoted_rejected` schimbă și sursa (§1). Prins doar de oracolul pe NatGas.
- m-2 `devResult=true` în telemetrie (OosDatedTerms.cs:95) când purpose e DEV_DECISION/QUALIFICATION cu prereg, deși rularea nativă e stress pe termeni capturați și `centralCase=false`. Denumirea poate fi citită ca rezultat Dev central.
- m-3 Instanțele PROJECTION nu sunt etichetate la consum pentru REPORTING/SENSITIVITY după 2026-12-31.
- m-4 Custody eval (mxm_wave2_custody_eval.py:3905-3906) fixează `projectCurrentTariffBackward: True` și apelează `captured_terms_policy` necondiționat. Orice evaluare custody fără `--allow-captured-terms-for-sensitivity` eșuează, chiar dacă termenii nu sunt proiectați. E fail-closed, dar schimbă comportamentul implicit al tuturor apelanților.
- m-5 Harness-ul de mutație folosește doar `checks()`. A7 supraviețuiește oracolului și e ucis doar de suita completă.
- m-6 Mutantul A5 (validare de status case-insensitive) **SUPRAVIEȚUIEȘTE** suitei complete. Efect: `"proxy"` e acceptat, dar rămâne ne-verificat și pierde eticheta PROXY. A8 (purpose case-insensitive) supraviețuiește, dar e echivalent, pentru că restul comparațiilor sunt exacte. Nu există promovare.

**Informative (4 I)**
- I-1 CI 52990095996 a rulat pe baza veche efcc1a0c. Nu există CI pe main 94c166df.
- I-2 Poarta nativă folosește prima bară încărcată, nu granița Dev (§4).
- I-3 Rollover-urile de weekend și sărbători sunt incluse, conservator (§5).
- I-4 Proveniența: sha256-urile S1–S6, S8, S11, S13 și MARGINREQ coincid cu copiile locale D14. CAP_FX/XAU/EQ/ZERO coincid cu fișierele din repo. CAP_DYNLEV are sha placeholder `000…0`. S5 (2025-12-21, după granița OOS) e folosit ca bracket de continuitate pentru intervalul VERIFIED. Am verificat că S4 (2025-09-17) și S5 au aceleași cotații pentru US shares și că tabul cTrader dă 3.00 USD/lot/parte (MT4/MT5 dă 3.50).

## Ce NU am verificat
- Conținutul paginilor arquivo.pt din rețea. Am verificat doar copiile locale D14 față de sha-urile din tabel.
- Conținutul PDF-urilor S11/S13/KID (swap rules, trepte profesionale) și al sursei MARGINREQ.
- Parserul C# CTRADER și legarea Core de tabel, care nu există în acest PR.
- Rezolvarea efectivă a conflictelor și CI pe main curent.
- Suitele Python complete ale repo-ului în afară de test_historical_tariffs și lint.
- Orice rulare de custodie sau pe date Dev reale. Nimic nu a fost decriptat.
- Logul CI 52990095996 nu a fost descărcat; am citit doar concluzia.

## Igienă
- Zero push, comentarii, merge, dispatch sau scrieri pe GitHub. `gh` doar read-only.
- Nimic modificat în `/workspace/mxm-work/`, cu excepția raportului din `team/`. Fișierele mutate temporar pentru mutanți au fost în clona de audit și restaurate (`git status --porcelain` gol).
