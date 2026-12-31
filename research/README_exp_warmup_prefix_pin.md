# Pin de sursă OFF cu două părți (`research/exp_warmup_prefix_off_source_pin.json`)

Testul: `python3 -m unittest research.test_exp_warmup_prefix -v` (rulat în CI de pasul „PR #1305 EXP-DEV warmup-prefix OFF identity, source pin and fail-closed guards” din `.github/workflows/verify.yml`).

## Design

Pinul de conținut al surselor OFF este verificat SEPARAT de comparația comportamentală byte-cu-byte (m-1, audit intern #1305). Din PR #1299 (opțiunea A aprobată de MXM DIRECTOR) pinul are două părți:

| Câmp | Rol | Cine îl verifică |
|---|---|---|
| `sources` | pinul **BASELINE** (arborele `baselineRef`, azi `efcc1a0c`, main după #1300) | partea BASELINE, întotdeauna; partea HEAD pentru căile nedeclarate în `headSources` |
| `headSources` | modificările de sursă declarate de HEAD-ul PR-ului: `cale -> {"sha256": ..., "reason": ...}` | partea HEAD, numai pentru căile declarate |
| `diskOnlySources` | surse care nu apar în `provenance.sources` (azi `research/mxm_wave2_custody_eval.py`), fixate pe disc | ambele părți, față de valoarea baseline |

Reguli fail-closed (`OFF_SOURCE_PIN_CHANGED`):

- baseline-ul se verifică ÎNTOTDEAUNA față de `sources`; `headSources` nu se aplică niciodată baseline-ului;
- head-ul se verifică față de `headSources[cale].sha256` dacă intrarea există, altfel față de `sources[cale]`;
- orice cale din `headSources` trebuie să existe în `sources` (altfel `HEAD:HEAD_SOURCES_PATH_NOT_IN_SOURCES`); `diskOnlySources` nu poate fi declarat în `headSources`;
- fiecare intrare `headSources` are exact cheile `sha256` și `reason`; `reason` gol sau numai spații dă `HEAD:HEAD_SOURCES_REASON_MISSING`;
- un `headSources` diferit de fișierul de pe disc dă FAIL;
- mesajele spun explicit partea: `BASELINE ...` sau `HEAD ...`, plus câmpul folosit (`sources`, `headSources`, `diskOnlySources`).

De ce două părți: cu un singur hash pe fișier, verificat pe ambele părți, un PR care modifică legitim o sursă pinuită fără să schimbe comportamentul OFF nu putea fi re-ancorat: pinul vechi pica pe HEAD, pinul mutat la hash-ul HEAD pica pe BASELINE (constatat pe #1299, b67f12fc).

## PROCEDURA STANDARD pentru orice PR care modifică o sursă pinuită

1. Rulează `python3 -m unittest research.test_exp_warmup_prefix -v`. Dacă pică doar `test_off_source_pin_unchanged` cu `HEAD ... != pin ... (sources)`, iar testele comportamentale OFF (`test_off_evaluation_byte_identical_to_main`, `test_plan_off_identical_to_main`) trec, modificarea e candidată pentru declarare.
2. Calculează `sha256sum <cale>` pe head-ul final al PR-ului (după ultimul merge cu main).
3. Adaugă sau actualizează în `headSources` intrarea `"<cale>": {"sha256": "<sha head>", "reason": "<de ce se schimbă sursa>; OFF byte-identical (<referință audit>)"}`. Reason-ul trebuie să fie nevid.
4. NU modifica `sources`, `diskOnlySources` sau `baselineRef` în PR. Baseline-ul se re-ancorează numai DUPĂ merge, printr-un PR separat care mută baseline-ul (și `BASE_REF` din test) și golește `headSources`.
5. Fă un commit explicit pentru pin. Rulează din nou `research.test_exp_warmup_prefix` și mutanții `research/mutation/pr1305_off_identity/run_mutants.py`.
6. Garanția semantică rămân testele comportamentale OFF byte-identice față de baseline. Pinul doar face explicită și revizuibilă orice schimbare de sursă; el nu dovedește singur identitatea OFF.

Dacă testele comportamentale OFF NU trec, schimbarea nu e o simplă declarare de sursă: nu se declară în `headSources`.

## Mutanți

`TwoSidedHeadSourcesPin` (în `research/test_exp_warmup_prefix.py`):

| Mutant | Descriere | Așteptat |
|---|---|---|
| (i) | Program.cs schimbat pe head fără intrare `headSources` | FAIL `HEAD ... (sources)` |
| (i-b) | REPIN: sursa se schimbă după declarare, `headSources` nu e actualizat | FAIL `HEAD ... (headSources)` |
| (ii) | `reason` gol / spații / lipsă | FAIL la încărcare |
| (iii) | `headSources` ≠ hash-ul de pe disc | FAIL `HEAD ... (headSources)` |
| (iv) | intrare `headSources` pentru o cale care nu e în `sources` | FAIL `HEAD:HEAD_SOURCES_PATH_NOT_IN_SOURCES` |
| baseline | baseline modificat, chiar dacă `headSources` declară calea | FAIL `BASELINE ... (sources)` |

Mutanții #1305 (M6, M7, T1, T1+M7, BASENAME, M4, M6+REPIN) rămân în `research/mutation/pr1305_off_identity/run_mutants.py`.

## Preînregistrări

`research/prereg/` conține preînregistrările A/B Dev combinat Val 1, copiate byte-identic, cu `val1_ab_prereg_manifest.json`. Testul `Val1AbPreregManifest` verifică sha-urile.
