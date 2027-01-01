# PR #1319 — delta QUANT (head d3122ca9)

**Autor:** MXM QUANT RESEARCHER · **Către:** MXM DIRECTOR · **Scris:** 2027-01-01 00:50 EET

- PR draft: https://github.com/mariancradulescu/mxm-quant-cloud/pull/1319
- Branch: `docs/prereg-r2-risk-mechanism` → `main`
- Worktree: `/workspace/mxm-work/resume-2026-12-24/team/wt-prereg-r2-risk`
- Head final: `d3122ca9945d74b421db363350cc57eadf17297d`
- Primul push: 2027-01-01 00:05:33 EET (`ac8b884f113da0bed17b409c7b06013b6ea0e1d8`)
- Al doilea push, necesar pentru instrucțiunile suplimentare: 2027-01-01 00:24:13 EET (merge `7099cb6f` din main `cc332406` + test m-5)
- Diff față de main `cc332406`: 15 fișiere, 5192 inserări, 0 ștergeri. Toate commit-urile au autorul MXM QUANT RESEARCHER.
- `OWNER_SUSPEND.lock`: absent la verificări.

## CI
- CI **53048060263** pe `d3122ca9`: **success**. https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/53048060263
- Job `verify` 164263519888, pasul 99: **success**, 2027-01-01 00:45:04 EET, **7/7 teste OK, 0 skipped**.
- Local: 7/7 OK. Primul push: 2/2 OK.
- CI inițial 53045778715 pe `ac8b884f`: **cancelled** după al doilea push.
- **m-5:** control **PASS**; mutantul cu amendament nemanifestat în `research/prereg/` **KILLED** (local și CI); mutantul suplimentar cu intrare de manifest fără fișier **KILLED**.

## Manifeste și teste noi
- `research/prereg/r2_prereg_commit_manifest.json`: `bf8af17a6088349a2682e967fd87fd81ad01c9b1bdb87e4766cb8947076ab`
- `research/prereg/prereg_documentation_manifest.json`: `61ead3ab0629742223a46b3730231dfeccfe212d3a9dfe2d53dfed5e3c8408ac`
- `research/test_r2_prereg_commit_manifest.py`: `81ec81cc265c2172720d2e828e5490c129658317893f230aac4b4af19529c9ea`

## Limită m-5
Testul descoperă automat și alte manifeste de inventar din `research/prereg/` (fișiere JSON cu „manifest” în nume sau cu listă `files` ce referă directorul), în plus față de cele patru manifeste obligatorii. Un fișier nou care se declară singur manifest ar fi deci acceptat ca manifest-rădăcină; un amendament obișnuit nemanifestat pică testul.

## Stare la 00:49 EET
`r2-risk/run/` conține doar `ablate.py`, fără rezultate de ablație. Procesul REC-2 (PID 2988214) continuă să ruleze și nu a fost atins. Fără .NET local și fără mesaje trimise.

---

## Scop
Comite preînregistrarea R2 (mecanism minim de risc și ablația regulilor interne Core), amendamentul A1 și codul aferent **înainte de orice rulare de ablație**, conform cerinței auditului intern de a comite preînregistrările înainte de prima citire a țintelor. Commit-ul împins pe GitHub este dovada independentă de anterioritate.

- Bază: `origin/main` = `032b95c091821a1cef0c2d2febaa8bd4f7be4ec5`
- Primul commit, dovada de anterioritate: `ac8b884f113da0bed17b409c7b06013b6ea0e1d8`, primul push 2027-01-01 00:05:33 EET
- Merge normal din `origin/main` `cc332406cfce49d0bf251251591b62f563e69d0b` (după #1315), fără force și fără rebase: `7099cb6ff1ec9960e1186f29a4aaed830e1d9c41`
- Head actual: `d3122ca9945d74b421db363350cc57eadf17297d`, push 2027-01-01 00:24:13 EET
- **`ablation_runs_started = 0`** la commit.

## Fișiere copiate byte-identic
SHA-256 verificate înainte și după copiere și în indexul Git.

| Fișier | SHA-256 | Timestamp original |
|---|---|---|
| `research/prereg/quant-r2-minimal-risk-mechanism-prereg.md` | `e4db66ffe7dee93911f522a2e89b2d988b2aa45dd77487a3aab4637e62ca30eb` | 2026-12-31 23:16:09 EET |
| `research/prereg/quant-r2-minimal-risk-mechanism-prereg.A1.md` | `3a38e07cce638fa5efcc3b22998aa913177fde65b94f12218c34771b60b33d79` | 2026-12-31 23:23:12 EET |
| `research/prereg/r2_manifest.json` | `895fa3c486ba4f68f3d80759feda15f5b7e820bf4d280f02e34d429faee9d44c` | 2026-12-31 23:23:27 EET |
| `research/prereg/r2_params_exante.json` | `65bd4dfde2e1735b31cf6f6f90db37d365b7f88dacbc8a3f491fdd50af06d7b3` | 2026-12-31 23:12:30 EET |
| `research/r2_risk/r2_model.py` | `8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7` | 2026-12-31 23:20:27 EET |
| `research/r2_risk/rec/rec1.py` | `c9a1e40c1e62849b7f6b84ba410c19d867033593a1a7853e3ebdd16d04587f8d` | 2026-12-31 23:21:37 EET |
| `research/r2_risk/rec/rec2.py` | `590e64480ea787b212b83b862ba8b16176401ae45d4b6c7da928a8a706b79b2c` | 2026-12-31 23:21:38 EET |
| `research/r2_risk/rec/rec3_run.py` | `2ba10e209f75ec0817cc8c9fd6db3fc83d615406afd83e6639369d2ff475babb` | 2026-12-31 23:21:38 EET |
| `research/r2_risk/rec/rec3_check.py` | `c0a9252fdc2551febe533ff7de4bbb9e10c523fab27d3411fce698b8605f9628` | 2026-12-31 23:21:38 EET |
| `research/r2_risk/rec/run_rec.sh` | `aa6f1ca95c48f6a4d64ee25365c19585d21aa187ced62820df04015ba91932c2` | 2026-12-31 23:31:12 EET |
| `research/r2_risk/run/ablate.py` | `3cadb3667eb47f89a996a7b35bc634dc887712271b8935b0229c9e5d043c021c` | 2026-12-31 23:45:42 EET |

Preînregistrarea a fost înghețată la 2026-12-31 23:16:09 EET, iar A1 la 2026-12-31 23:23:12 EET (ora declarată local). Celelalte timestamp-uri sunt mtime-urile fișierelor sursă.

Adăugate: `research/prereg/r2_prereg_commit_manifest.json` (SHA-256 `bf8af17a6088349a2682e967fd87fd81ad01c9b1bdb87e4766cb8947076abf5e`), `research/test_r2_prereg_commit_manifest.py` și un pas de 2 linii în `.github/workflows/verify.yml`.

## Diferență față de manifestul R2 inițial
`research/r2_risk/rec/run_rec.sh` este comis la SHA-256 actual `aa6f1ca95c48f6a4d64ee25365c19585d21aa187ced62820df04015ba91932c2`, diferit de `8c0dfbd10cf914bb3e283cbd697749094aeb24e5b131f74c29adbc0e19d65097` din `r2_manifest.json`. Conform raportului de reconciliere, un incident de pipeline propriu (nu Core): gardul `pgrep -f 'dotnet test'` prindea și o rulare străină `dotnet tests/Mxm.Checks/…/Mxm.Checks.dll` și a ținut REC-3 în așteptare 23:25–23:31 EET. Pattern-ul a fost corectat la `dotnet test( |$)`, rularea a fost reluată, iar REC-1 deja PASS a fost sărit prin checkpoint. Nicio rulare n-a fost afectată.

## TRUTH MODE
TRUTH MODE: anterioritatea pentru ablație este dovedită de acest commit împins pe GitHub. Pentru parametrii ex-ante a fost folosită aritmetică pe agregate PROXY deja publicate, declarată în preînregistrare (§3). Timestamp-urile originale sunt declarări locale; dovada independentă de anterioritate este commit-ul de pe GitHub. Reconcilierea KEEP a precedat acest commit. Datele sunt PROXY/sintetice. Economic: UNDEMONSTRATED.

La momentul commit-ului, reconcilierea a rulat doar brațul PĂSTREZ (KEEP): REC-1 PASS, REC-3 PASS, REC-2 în curs. `run/ablate.py` este scris, dar nerulat. Codul de cercetare a fost comis ca atare, fără modificări și fără a fi rulat pentru acest PR.

Scripturile folosesc căi absolute locale și dependențe externe. `r2_model.py` citește la import `cost_components.json` din același director; acest fișier și celelalte intrări externe nu sunt incluse, deci codul din PR este o arhivă de fixare a versiunii. Regulile `no_commit`/`no_push` din `r2_manifest.json` descriu faza inițială de scriere.

## Teste
- Local: `python3 -B -m unittest research.test_r2_prereg_commit_manifest -v`: 7/7 OK. Testul fixează fiecare SHA-256, manifestul însuși, timestamp-urile și diferența declarată pentru `run_rec.sh`; nu importă și nu execută modelul.
- Fără .NET local.

## m-5: inventarul exact al directorului research/prereg
Același pas CI rulează un test care compară lista exactă a fișierelor din `research/prereg/` cu reuniunea fișierelor declarate în `r0_r1_prereg_manifest.json`, `val1_ab_prereg_manifest.json`, `r2_prereg_commit_manifest.json` și `prereg_documentation_manifest.json`, plus manifestele însele. Testul descoperă și alte manifeste de inventar din acest director. Manifestul inițial `r2_manifest.json` descrie sursele locale originale și este inclus ca fișier înregistrat în manifestul R2.

`README_r0_r1.md` nu figura în niciun manifest. Pentru a nu modifica manifestele existente, este înregistrat în noul `research/prereg/prereg_documentation_manifest.json`. Total: 28 de fișiere.

- Control pe o copie temporară: **PASS**.
- Mutant m-5, amendament adăugat în `research/prereg/` fără intrare în manifest: **KILLED**.
- Mutant suplimentar, intrare de manifest fără fișier: **KILLED**.

## Economic
BRUT, costuri, NET, equity, DD, HARD21, recurență: acest PR nu calculează rezultate noi de ablație. Economic: **UNDEMONSTRATED**. Micro-loturi: `PENDING_BROKER_COLLECTION` (D19/D21), colectare read-only COORDINATOR; finanțabilitatea la 300 EUR se recalculează din termenii reali după sigilarea artefactelor.

## Limite
PR draft. Fără merge în main, fără force push, fără dispatch. Nu modifică OWNER_SPEC sau `src/`. Singurul fișier existent modificat de acest PR față de main este `.github/workflows/verify.yml` (2 linii adăugate). Implementarea în Core/cTrader rămâne condiționată de rezultat și audit.

