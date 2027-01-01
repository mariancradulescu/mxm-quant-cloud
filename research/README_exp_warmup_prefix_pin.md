# Pin de sursă OFF cu două părți (`research/exp_warmup_prefix_off_source_pin.json`)

Testul: `python3 -m unittest research.test_exp_warmup_prefix -v` (rulat în CI de pasul „PR #1305 EXP-DEV warmup-prefix OFF identity, source pin and fail-closed guards” din `.github/workflows/verify.yml`).

## Design

Pinul de conținut al surselor OFF este verificat SEPARAT de comparația comportamentală byte-cu-byte (m-1, audit intern #1305). Din PR #1299 (opțiunea A aprobată de MXM DIRECTOR) pinul are două părți:

| Câmp | Rol | Cine îl verifică |
|---|---|---|
| `sources` | pinul **BASELINE** (arborele `baselineRef`, azi `efcc1a0c`, main după #1300) | partea BASELINE, întotdeauna; partea HEAD pentru căile nedeclarate în `headSources` |
| `headSources` | modificările de sursă declarate de HEAD-ul PR-ului: `cale -> {"sha256": ..., "reason": ...}` | partea HEAD, numai pentru căile declarate |
| `diskOnlySources` | surse care nu apar în `provenance.sources` (azi `research/mxm_wave2_custody_eval.py`), fixate pe disc | BASELINE, față de valoarea baseline; HEAD la fel, dacă nu e declarat în `headSources` |

Reguli fail-closed (`OFF_SOURCE_PIN_CHANGED`):

- baseline-ul se verifică ÎNTOTDEAUNA față de `sources`; `headSources` nu se aplică niciodată baseline-ului;
- head-ul se verifică față de `headSources[cale].sha256` dacă intrarea există, altfel față de `sources[cale]`;
- orice cale din `headSources` trebuie să fie pinuită în `sources` sau în `diskOnlySources` (altfel `HEAD:HEAD_SOURCES_PATH_NOT_PINNED`); vezi secțiunea «diskOnly în headSources»;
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

## m-3 (audit intern PR #1299, `team/internal-audit-pr1299-8545e29a.md`): citarea obligatorie a unui raport de audit

Rezerva m-3: `headSources` se auto-certifica, iar `reason` era decorativ (orice text nevid trecea). Din acest PR:

- fiecare intrare `headSources` trebuie să aibă în `reason` citarea exactă `audit: team/<raport>.md sha256:<64 hex>`;
- raportul citat se comite **byte-identic** sub `research/audit/<raport>.md`. Alegerea: directorul `team/` nu există pe runner-ul CI, deci testul verifică raportul în `research/audit/`, după numele din citare;
- testul (`_load_off_source_pin`, rulat de `research.test_exp_warmup_prefix` în CI) verifică formatul, existența `research/audit/<raport>.md` și că sha256-ul lui este egal cu cel citat. Lipsa citării dă `HEAD_SOURCES_AUDIT_CITATION_MISSING`, fișierul lipsă `HEAD_SOURCES_AUDIT_REPORT_MISSING`, sha diferit `HEAD_SOURCES_AUDIT_REPORT_SHA_MISMATCH`;
- allowlist-ul lint `research/expq1_diff_lint.py` (`EXACT_ADDED`, `EXACT_REMOVED`): manifestul `research/expq1_diff_lint_allowlist_audit.json` îngheață intrările existente la main `032b95c0` (după #1299), prin sha256 pe fiecare linie. Orice intrare nouă trebuie declarată în `citedEntries` ca `{"kind": "EXACT_ADDED"|"EXACT_REMOVED", "line": "<linia exactă>", "citation": "audit: team/<raport>.md sha256:<64 hex>"}`, cu aceeași verificare. O intrare nouă fără citare dă `LINT_ALLOWLIST_ENTRY_WITHOUT_AUDIT_CITATION`. Allowlist-ul este citit static (AST), fără execuție;
- intrarea #1299 citează addendumul de legare `team/internal-audit-pr1299-8545e29a-binding.md`, sha256 `666912699793d0622bd68d1ea5389f0bcea9ee2bc40aa5366db35434969855bd`, care trimite la raportul de bază `internal-audit-pr1299-8545e29a.md` (sha256 `222367d9…`).

### Legare, verdict și înghețare (audit intern PR #1318 @ 57ebe0ca, REQUEST_CHANGES; ultima rundă de întărire)

- **Legare:** raportul citat de o intrare `headSources` trebuie să conțină textual sha256-ul declarat și calea declarată. Formatul recomandat pentru rapoartele viitoare este `BIND: <cale> sha256:<64 hex>`. Pentru `citedEntries`, raportul trebuie să conțină linia citată sau sha256-ul ei. Altfel: `AUDIT_REPORT_NOT_BOUND`.
- **Verdict:** raportul trebuie să conțină `APPROVE` sau `APPROVE WITH RESERVATIONS` și să nu conțină `REQUEST_CHANGES`. Altfel: `AUDIT_VERDICT_NOT_APPROVE` sau `AUDIT_VERDICT_REQUEST_CHANGES`.
- **Manifest înghețat:** sha256-ul `research/expq1_diff_lint_allowlist_audit.json` este fixat ca o constantă în test (`6a77667c…`), la fel ca `baselineRef` (`032b95c0`) și valorile de baseline din `diskOnlySources`. Orice modificare a manifestului comis dă `MANIFEST_SHA_CHANGED`. O intrare nouă legitimă cere actualizarea constantei, revizuită în diff.
- **AST:** în `research/expq1_diff_lint.py`, `EXACT_ADDED` și `EXACT_REMOVED` pot fi doar atribuiri literale sau `|=` literale la nivel de modul. Citirea e permisă doar în teste de apartenență. Orice altă utilizare (.update, .add, reasignare, alias, del, numele dat ca string) dă `ALLOWLIST_MUTATION_OUTSIDE_DECLARED_BLOCKS`.
- **Symlink (m-6):** un raport citat care e symlink e respins (`AUDIT_REPORT_SYMLINK`).
- **Limite:** un raport fabricat integral, cu verdict APPROVE și linia BIND, nu poate fi detectat mecanic; rămâne acoperit de auditul uman al diff-ului. m-4 (teste dependente de starea curentă) nu a fost modificat; controalele pozitive pentru schimbări declarate noi folosesc rapoarte fixture temporare, necomise.

### PROCEDURA pentru orice schimbare în `headSources` sau în allowlist-ul lint

1. Orice schimbare în `headSources` (intrare nouă, sha sau reason modificat) și orice intrare nouă în `EXACT_ADDED` / `EXACT_REMOVED` cere un raport de audit intern independent, comis byte-identic sub `research/audit/<raport>.md`.
2. `reason` din `headSources` include `audit: team/<raport>.md sha256:<sha256 al raportului comis>`.
3. Fiecare intrare nouă de allowlist se declară în `citedEntries` cu aceeași citare.
4. Nu se modifică baseline-ul înghețat al allowlist-ului și nici `sources`.
5. Se rulează `python3 -m unittest research.test_exp_warmup_prefix -v` și testele comportamentale OFF.

Limită declarată: citarea leagă declarația de un raport comis, identificat prin sha256. Ea nu dovedește automat că raportul aprobă exact acea schimbare; verdictul din raport și testele comportamentale OFF byte-identice rămân verificarea de fond, iar auditul uman al diff-ului rămâne necesar.

Mutanți m-3 (`M3AuditCitation`): control (trece); reason fără citare; sha greșit; raport lipsă; citare validă, dar a altui fișier decât cel comis; intrare allowlist fără citare; mutantul auditorului MA2 (schimbare OFF + REPIN + allowlist, reason "x").

## diskOnly în headSources (extensie aprobată de MXM DIRECTOR, #1318)

Blocaj structural: #1301 modifică legitim `research/mxm_wave2_custody_eval.py` (4 linii opt-in). Fișierul e pinuit prin `diskOnlySources`, care cerea același hash pe baseline și pe head, iar loader-ul refuza declararea lui în `headSources` (CI #1301 53045143081: `OFF_SOURCE_PIN_CHANGED`).

Regula nouă, un singur mecanism pentru toate sursele pinuite:

- `headSources` acceptă orice cale pinuită, din `sources` **sau** din `diskOnlySources`, cu aceeași citare de audit obligatorie (`audit: team/<raport>.md sha256:<64 hex>`, raport comis byte-identic sub `research/audit/` și verificat);
- pentru o cale `diskOnlySources` declarată în `headSources`, baseline-ul rămâne verificat față de `diskOnlySources[cale]`, iar head-ul față de `headSources[cale].sha256`, simetric cu `sources`;
- o cale `diskOnlySources` nedeclarată rămâne verificată pe head față de `diskOnlySources`;
- o cale care nu e pinuită nicăieri e respinsă cu `HEAD:HEAD_SOURCES_PATH_NOT_PINNED`;
- un PR nu modifică `sources`, `diskOnlySources` sau `baselineRef`; declară schimbarea de head în `headSources`;
- mesajul `OFF_SOURCE_PIN_CHANGED` spune acum că o schimbare legitimă de HEAD, pe o cale din `sources` sau din `diskOnlySources`, se declară în `headSources` cu citare de audit.

Intrarea #1301 nu este adăugată în acest PR; ea vine în #1301, după merge, cu citarea auditului său.

Mutanți `DiskOnlyHeadSources`: (1) diskOnly schimbat fără intrare headSources; (2) intrare headSources pe cale diskOnly fără citare sau cu citare invalidă (sha greșit, raport lipsă); (3) hash headSources diferit de disc pentru o cale diskOnly; baseline diskOnly modificat cu intrarea declarată; cale nepinuită respinsă; controale: schimbare diskOnly declarată cu citare, și diskOnly neschimbat nedeclarat.
