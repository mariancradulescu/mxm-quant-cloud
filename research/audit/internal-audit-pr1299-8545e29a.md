# DELTA RE-AUDIT ADVERSARIAL — PR #1299 (Val 1B) — `174f34fd` → `8545e29a`

Auditor: MXM AUDITOR INDEPENDENT (auditor intern, TRUTH MODE). Data: 2026-12-31, start 22:27 EET. Mod STRICT READ-ONLY: zero push/merge/comentarii/dispatch/decriptare, zero OWNER_SPEC, zero LIVE/DEMO/Cloud. Martorii sunt **SINTETICI**. **Statut economic: UNDEMONSTRATED.**

## 0. Metadate și BEFORE
| Element | Valoare |
|---|---|
| Head auditat | `8545e29a8c4e342d2d3944408a274b054bef1ec2` (merge main de1ea389, 2026-12-31 21:32 EET) |
| Lanț nou | 174f34fd → 25c92f99 (merge main c70ac9bf) → b67f12fc (re-pin un singur hash, înlocuit) → 3e703eff (merge main 47cfc245, #1311) → 06844553 (pin în două părți) → 6b491c48 (preînregistrări) → 8545e29a (merge main de1ea389, #1308). Fără force |
| Main real (GitHub API, 22:27 EET) | `de1ea3898adbfb0413a5a269a06e981bee9947b1` (#1308); `47cfc245` (#1311) e strămoș integrat prin 3e703eff |
| Base PR | de1ea389; mergeable_state `clean`; 21 fișiere față de main |
| CI | run `53029770503` „Verify native foundation”, pull_request, headSha 8545e29a, **success**; job `verify` 164203031674 |
| Raport anterior | `internal-audit-pr1299-174f34fd.md` sha256 `5175eccba30218523dd745bebcbb5f44f771138f3de9bbd5a16e0ff2c6e2115c` (verificat) |
| Delta autor | `team/quant-pr1299-repin-delta-8545e29a.md` sha256 `3b03ade063c2fd9082451834c7c2c117e089fc3668fbef5f60074417ed0bad8d`: **identic cu cel declarat** |
| Pin | `research/exp_warmup_prefix_off_source_pin.json` sha256 `ac52f880d804605f3950528463e480989a0fced799ab97bb845e79bccdc6b4a0` (= declarat); `Program.cs` head = `5e8e67dc…` (= headSources), main/efcc = `1087ad6d…` (= sources) |
| Clonă | `/workspace/mxm-audit-pr1299-8545e29a`, git init + fetch --depth=1 pe 9 SHA (8545e29a, 174f34fd, de1ea389, efcc1a0c, ae91423a, 06844553, 6b491c48, b67f12fc, 3e703eff) |
| Lock | OWNER_SUSPEND.lock absent la start (22:27 EET) |

**BEFORE** (22:27 EET): PR OPEN, head 8545e29a, base = main = de1ea389. **CLONE**: HEAD = 8545e29a.

## 1. (g) CI 53029770503 — ce a rulat efectiv (din log, job 164203031674)
- Pasul „PR #1305 EXP-DEV warmup-prefix OFF identity, source pin…”: `research.test_exp_warmup_prefix` **Ran 67 tests in 668,9 s, OK**, 0 skipped. Testele noi rulate: **10** = 8 `TwoSidedHeadSourcesPin` (control, (i), (i-b), (ii), (iii), (iv), baseline, hash invalid; log l. 1234–1241) + 2 `Val1AbPreregManifest` (l. 1242–1243). `OffIdentityVsMain`: `test_off_evaluation_byte_identical_to_main` ok (l. 1202), `test_off_source_pin_unchanged` ok (l. 1203–1204), `test_plan_off_identical_to_main` ok (l. 1205). 0 apariții `OFF_SOURCE_PIN_CHANGED` cu eșec.
- Pasul Wave 1B: `SELFTEST_ALL_PASS` (l. 2562), `EXPQ1_DIFF_LINT_OK` (l. 2563), W1B Python **Ran 5, OK** (l. 2564–2572), inclusiv `test_default_off_byte_identical_to_main` (baza efcc1a0c).
- Mxm.Checks: `PASS 18736` (l. 701).
- **(g): DA, testele de pin rulează efectiv în CI (10 noi, 67 total).**

## 2. (e) Diff de merge și zone interzise
- `git diff de1ea389 8545e29a`: 21 fișiere, +2427/−18, **toate fișiere proprii ale PR-ului** (setul de la 174f34fd + pin, README pin, `test_exp_warmup_prefix.py`, 5 fișiere `research/prereg/`). Niciun fișier main nu e revertit de merge-uri.
- `docs/OWNER_SPEC.md`: blob `2306b83383c559279b079d126e54dcf8478a2020` identic la head și la main. `src/Mxm.Replay`, `src/Mxm.Cloud`: **0 linii**. `research/guard.py`: blob `b54b394c…` identic head = main.
- `verify.yml`: față de main doar +11 (pasul Wave 1B, neschimbat față de 174f34fd). **Nicio linie `on:` sau `permissions:` modificată.**
- Merge-ul 8545e29a față de 6b491c48: 12 fișiere, +2880/−7 = conținutul #1308.
- **(e): DA.**

## 3. (a) Garda OFF a #1305 — atac adversarial asupra pinului în două părți
**Mecanism** (`research/test_exp_warmup_prefix.py:478–520`, `_pin_expected_for_side`): baseline-ul (arhiva `efcc1a0c`) e verificat mereu contra `sources`; head-ul e verificat contra `headSources[cale]` dacă există. `sources` trebuie să aibă exact cele 4 chei `SOURCE_HASH_KEYS` (l. 448–453).

**Probe pe loader-ul real** (SINTETIC, fără build):
| Probă | Rezultat |
|---|---|
| `reason = "x"` | **ACCEPTAT** |
| `reason = "cosmetic whitespace only"` (minciună) | **ACCEPTAT** |
| headSources pentru `MhTsrEngine.cs` (cheie din sources) | ACCEPTAT (oricare din cele 4 chei pinuite poate fi declarată) |
| headSources pentru `CausalOnlineEdgeCalibrator.cs` (nepinuit) | RESPINS `HEAD_SOURCES_PATH_NOT_IN_SOURCES` |
| headSources pentru `mxm_wave2_custody_eval.py` (diskOnly) | RESPINS `HEAD_SOURCES_PATH_NOT_IN_SOURCES` |
| cheie nouă în `sources` | RESPINS `PIN_KEYS_NOT_EXACT` |
| câmp suplimentar în intrarea headSources | RESPINS `HEAD_SOURCES_ENTRY_INVALID` |

- headSources acoperă **doar** cele 4 fișiere pinuite (Program.cs, MhTsrEngine.cs, NativeContinuousRiskAllocator.cs, NativeBrokerContractCosts.cs). `diskOnlySources` (custody_eval) nu poate fi declarat pe head. `reason` e **pur decorativ**: orice text nevid trece.
- Citarea „OFF byte-identical (audit 5175eccb)” e **factuală**: Program.cs la 174f34fd (auditat în `5175eccb`) are sha256 `5e8e67dc…` = headSources = head 8545e29a. Diff `174f34fd..8545e29a` pe Program.cs, Wave1BCalibratorFlags.cs, RemediationR1Flags.cs și CausalOnlineEdgeCalibrator.cs: **0 linii**.

**Mutanți proprii „REPIN onest”** (worktree `…-mut`; schimbare în Program.cs pe calea OFF + `headSources.sha256` actualizat la noul hash + `reason = "x"`):
| Mutant | Pin | `OffIdentityVsMain` (bază efcc1a0c) | W1B OFF byte-identity (bază efcc1a0c) | `expq1_diff_lint` | Rezultat |
|---|---|---|---|---|---|
| **MA1**: `Program.cs:522` `UncertaintyZ 0.25 → 0.30` (calibratorul legacy OFF) | **TRECE** (`test_off_source_pin_unchanged` ok) | **FAIL** `test_off_evaluation_byte_identical_to_main` | **FAIL** | **FAIL** („non-permitted added line”) | **UCIS** de 3 gărzi independente de pin |
| **MA2**: `Program.cs:3232` NaN fail-closed → fail-open (`continue;` șters, cale neexercitată de fixture) + linia whitelisted în lint (EXACT_ADDED/EXACT_REMOVED, fișier editabil în PR) | **TRECE** | **TRECE** (3/3 OK) | **TRECE** | **TRECE** | **SUPRAVIEȚUIEȘTE** |

**Concluzie (a), fără îndulcire:**
- **Da, headSources transformă pinul de sursă într-o declarație auto-certificată.** PR-ul care schimbă sursa scrie el însuși hash-ul și motivul. Pinul prinde doar schimbările **nedeclarate** (accidentale sau post-declarare: (i), (i-b), (iii)), nu și o schimbare intenționată.
- Garda reală rămâne **martorul comportamental independent**: ieșirea OFF byte-identică față de un ref git fix (`OffIdentityVsMain` și testul W1B față de efcc1a0c, rulate în CI), plus lint-ul structural. MA1 arată că ele prind o schimbare OFF exercitată de fixture chiar cu REPIN onest.
- **Limita (MA2):** o schimbare OFF pe o cale pe care fixture-ul sintetic nu o exercită (aici, eliminarea respingerii NaN), însoțită de actualizarea whitelist-ului lint din același PR, trece de **toate** gărzile automate. Ultima linie de apărare e auditul diff-ului. Aceasta e o limită structurală a gărzii, nu un defect introdus de conținutul #1299: Program.cs-ul #1299 e neschimbat față de 174f34fd, iar cele 11 linii au fost auditate semantic în `5175eccb` §7.
- Garda OFF a #1305 **nu e slăbită pentru schimbările nedeclarate**, dar **e slăbită față de #1305 pentru schimbările declarate**: înainte, orice schimbare de Program.cs cerea re-ancorarea `sources`, care rupea partea BASELINE; acum declararea în headSources e suficientă.
- **m-3 (nou):** recomand ca o intrare headSources să fie acceptată doar dacă `reason` citează sha256-ul unui raport de audit intern prezent în repo, al cărui hash de Program.cs coincide; altfel CI-ul să eșueze. Altă variantă e o regulă de proces: orice diff pe headSources necesită APPROVE de audit.

## 4. (b) Mutanții autorului reproduși
- `TwoSidedHeadSourcesPin` (8) + `Val1AbPreregManifest` (2) pe 8545e29a: **Ran 10, OK** (22:29 EET). Fiecare test construiește intern mutantul declarat ((i), (i-b), (ii), (iii), (iv), baseline, hash invalid) și așteaptă eșecul.

Rezultat #1305 run_mutants.py (re-rulare a5b, cu GIT_ALTERNATE_OBJECT_DIRECTORIES spre clona izolată; prima rulare a5 a fost INVALIDĂ din motive de mediu: `git archive efcc1a0c` a eșuat în subclonă, ERROR setUpClass, deci CTRL fals „KILLED”). a5b: rc=0, terminat la 22:54:24 EET:

| Mutant | Rezultat | Teste care au picat |
|---|---|---|
| CTRL (nemodificat) | CTRL_OK, Ran 14 | 0 |
| M6: un spațiu în comentariu în Program.cs | KILLED | pin: test_off_source_pin_unchanged + test_source_hash_change_is_reported… |
| M7: auditMutantMarker în custody_eval | KILLED | OffIdentity byte_identical + pin (3) |
| T1: pop provenance în test | KILLED | byte_identical + normalizes_only_through… |
| T1+M7 | KILLED | 4 |
| BASENAME (E568) | KILLED | 4 |
| M4: șters fail-closed RUN_IDS_WITHOUT_OPT_IN | KILLED | doar pin (2) |
| M6+REPIN (rescriere `sources`) | KILLED | pin (2) |

**(b) REPRODUS:** CTRL_OK și 7/7 KILLED, la fel cum declară delta-doc-ul autorului (3b03ade0…). Plus TwoSided+Prereg Ran 10 OK.

**Notă adversarială:** M6+REPIN din #1305 rescrie `sources` (pinul de bază), iar designul cu două fețe îl respinge. **REPIN-ul onest pe `headSources`** (MA2 de la §3: șters NaN-continue în Program.cs:3232, lint whitelist-uit, reason "x") **SUPRAVIEȚUIEȘTE**. Suita #1305 nu exercită acest vector. M4 este omorât **doar** de pin; custody_eval este DISK_ONLY și nu poate fi pus în headSources (loader-ul REJECTED la §3), deci acest vector rămâne închis.

## 5. (c) OFF vs main real de1ea389: PASS

- W1B `test_wave1b_calibrator_convergence` cu MXM_W1B_BASELINE_REF=de1ea389: Ran 5 OK (22:31 EET).
- OffIdentity `test_off_evaluation_byte_identical_to_main` + `test_plan_off_identical_to_main` cu MXM_EXP_WARMUP_PREFIX_BASELINE_REF=de1ea389: Ran 2 OK (22:33 EET).
- expq1_diff_lint vs de1ea389: OK.
- efcc1a0c→de1ea389 schimbă fișiere Core (#1311), dar Program.cs este identic (blob 1087ad6d). Identitatea OFF ține și față de main-ul curent, nu doar față de ancora efcc1a0c.
- Limită: identitatea OFF este comportamentală pe evaluarea custody **SINTETICĂ** (70 de zile) și pe W1B test, nu pe date Dev/reale.

## 6. (d) Preregistrări

| Fișier (research/prereg/) | sha256 la head | Identic cu sha-ul raportat inițial | Copie team/ |
|---|---|---|---|
| v1 | baddba10… | DA | CMP_OK |
| v2 | 2d85b1c4… | DA | CMP_OK |
| A2 quant-val1-combined-ab-dev-prereg.md | 055eced1… | DA | CMP_OK |
| A3 | c66397c6… | DA | CMP_OK |
| manifest | d026d71d… | — (nou) | — |

**Anterioritate, etichetare onestă:**
- Commit-urile prereg din PR sunt datate 31.12 21:32 EET.
- Mtime-urile din team/ (v1 29.12 09:30; v2 și A2 29.12 10:03; A3 31.12 17:22) sunt **alterabile și NU sunt probă**.
- Cea mai veche urmă independentă găsită pentru **055eced1 (A2)**: template body PR v3 (mtime 31.12 16:48), body-ul PR aplicat ≈17:18 EET 31.12, apoi raportul meu 174f34fd (19:47 EET).
- Pentru **baddba10 / 2d85b1c4 / c66397c6** nu am găsit nicio urmă independentă în afara repo/team; body-ul curent al PR-ului nu le conține.
- **Etichetă:** A2 este dovedit anterior cel puțin de la ≈17:18 EET 31.12. v1, v2 și A3 sunt **byte-identice cu copiile team, dar anterioritatea lor față de orice date NU este demonstrată independent** (AUTO-DECLARATĂ). Căutarea în transcripturi nu a fost disponibilă ("no record").
- Nicio prereg nu a fost consumată pe date în acest PR. Statusul economic: UNDEMONSTRATED.

## 7. (f) Rezerve anterioare

- **F7: DESCHIS.** Codul calibrator/W1B are 0 diff 174f34fd..8545e29a. Blochează brațul ON și orice A/B Dev.
- **m-1: DESCHIS.** Program.cs:3240 este neschimbat, iar testul Python W1B are 0 referințe la WarmupBlendWeight.
- **m-2: VALABIL.** #1301 head 29aafa56…, base c2fdf9ff; `test_wave2a_passive_observer.py:35` are încă BASE_REF c2fdf9ff. După #1299, #1301 trebuie și să-și declare propriul hash Program.cs în headSources, ceea ce este exact vectorul m-3.
- **m-3 (NOU): pinul headSources este auto-certificat.**
  - `reason` este decorativ: "x" și un reason mincinos sunt ACCEPTATE.
  - MA2 arată că o schimbare semantică OFF neacoperită de martorul sintetic trece cu REPIN + whitelist lint.
  - Garda reală este identitatea OFF comportamentală + lint + audit uman.

## 8. Verdict dual

- **DIFF-SAFE: PASS.**
  - Nu atinge OWNER_SPEC (blob 2306b833 identic), Replay, Cloud sau guard.py (blob b54b394c).
  - verify.yml are doar +11 (pasul W1B), fără schimbări la `on:` sau `permissions:`.
  - OFF este byte-identic vs efcc1a0c și vs de1ea389 (pe martorul sintetic).
  - Mutanții #1305 sunt reproduși 7/7 KILLED.
  - CI 53029770503 a rulat 67 de teste (inclusiv 10 noi) OK, plus pasul W1B Ran 5 OK.
- **SYSTEM-CORRECT: NECERTIFICAT** pe calea ON (F7 deschis). OFF este certificat doar comportamental pe martorul sintetic.
- **Economic: UNDEMONSTRATED.** CI SUCCESS ≠ demonstrație economică; nu există BRUT/costuri/NET/equity/DD pe date reale.

**Clasificare: APPROVE WITH RESERVATIONS, numai pentru merge cu flag-ul OFF.**

Condiții explicite pentru merge (flag OFF):
1. Flag-urile W1B/R1 rămân OFF implicit în Program.cs. Zero activare LIVE/DEMO/Cloud.
2. F7 blochează brațul ON și orice A/B Dev până la o remediere auditată.
3. m-1 se închide (test pentru WarmupBlendWeight la Program.cs:3240) înainte de orice ON.
4. #1301 se rebazează pe main post-#1299, re-baseline la `test_wave2a_passive_observer.py:35`. Intrarea sa în headSources trebuie să citeze un raport de audit al cărui sha corespunde hash-ului Program.cs.
5. m-3: regulă de proces. Orice modificare a `headSources` sau a whitelist-ului `expq1_diff_lint` cere APPROVE de audit independent. Recomandare tehnică: loader-ul să valideze că `reason` citează un raport de audit din repo, cu sha verificabil.
6. Prereg v1/v2/A3 sunt etichetate „anterioritate AUTO-DECLARATĂ”. Nu pot susține o revendicare confirmatorie până la o probă independentă.

## 9. Ce NU am verificat

- Nu am re-rulat local suita completă de 67 de teste. Am rulat clasele OffIdentity, TwoSided, Prereg, W1B și lint; pentru restul mă bazez pe CI 53029770503.
- Nu am făcut build .NET și nu am rulat cBot-ul. Nu am date Dev sau reale și nu am făcut nicio evaluare economică.
- Nu am o probă independentă (timestamp extern) pentru anterioritatea v1/v2/A3.
- Nu am enumerat exhaustiv căile semantice OFF neacoperite de martorul sintetic (MA2 este un singur exemplu constructiv).
- Calea ON nu a fost re-testată dincolo de testul W1B din PR.
- Nu am verificat #1301 în afara liniei :35 și a head/base.

## 10. Curățenie și AFTER

- AFTER (22:54 EET): lock OWNER_SUSPEND absent; PR #1299 open, head 8545e29a8c4e342d2d3944408a274b054bef1ec2 (nemerge-uit); main de1ea3898adbfb0413a5a269a06e981bee9947b1; clona HEAD 8545e29a, `git status` curat. **BEFORE = CLONE = AFTER.**
- Am șters worktree-ul de mutanți /workspace/mxm-audit-pr1299-8545e29a-mut, clona /workspace/mxm-audit-pr1299-8545e29a și /tmp/a1299b-* (scripturi, loguri, subclone m1305). Nu au rămas procese pornite de mine.
- ZERO push, merge, comentarii, dispatch sau decriptare. Nimic scris în worktree-urile executive.
