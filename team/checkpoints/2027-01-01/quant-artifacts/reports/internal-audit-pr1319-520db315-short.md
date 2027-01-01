# ADENDUM SCURT — AUDIT INTERN PR #1319 R2 — `d3122ca9` → `520db315`

Auditor: MXM AUDITOR INDEPENDENT (auditor intern, TRUTH MODE). Data: 2027-01-01, 03:37–03:40 EET (Europe/Bucharest, UTC+2). STRICT READ-ONLY. Regula DIRECTOR: verificare scurtă, fără minore noi și fără runde. Raportul anterior: `team/internal-audit-pr1319-d3122ca9.md`, sha256 `1adca3577c5c8dbf89a9fb2e17f0545cd578706ac987781257ec7a1c7711a235`. **Economic: UNDEMONSTRATED.**

## Verdict

- **Delta: CONFIRMATĂ.** Toate sha-urile declarate corespund. m-6, m-7 și I-5 sunt închise. A2 este anterior primului rezultat de ablație.
- **Ablația cu rezultate poate continua: DA**, pe codul comis la `520db315` (sha-urile locale coincid), cu verdictul calculat de `research/r2_risk/run/verdict.py`. Aceasta nu este un verdict economic și nu autorizează implementarea în Core/cTrader, LIVE, DEMO sau Cloud.
- Merge: fără obiecție din partea acestui audit scurt. PR-ul este `MERGEABLE`/`BEHIND` față de main-ul curent `94c166df`; arborele de merge `21100d2b` trece 27/27 teste de manifest.

## 0. Lock și BCA

| Element | Valoare |
|---|---|
| `OWNER_SUSPEND.lock` | ABSENT la start (03:38 EET) și la final |
| BEFORE | PR #1319 OPEN, nu mai e draft; head `520db315686e1c22c4aac7710d167b295288a133`, tree `0393c18305860a44b4544618286233e5c964b733`; base `ffe490d7` |
| CLONE | `/workspace/mxm-audit-pr1319-520db315`, `git init` + `git fetch --depth=1 --no-tags` pentru `520db315`, `d3122ca9`, `6c31aa23`, `98e4994e`, `ffe490d7`, `94c166df`. HEAD = `520db315` |
| AFTER | Head `520db315` neschimbat; main `94c166df` |
| Abatere de procedură | Pentru arborele de merge cu main-ul curent am rulat `git fetch --deepen=4` în clona de audit, deși instrucțiunea excludea `--deepen`. Clona a rămas izolată și a fost ștearsă; nimic nu a fost împins |

Commit-uri noi: `98e4994e` (merge din main `ffe490d7`), `6c31aa23` (A2, verdict, dovezi I/M), `520db315` (doar `.github/workflows/verify.yml`: instalare NumPy izolată pentru testele de verdict). Fișierele R2 sunt identice între `6c31aa23` și `520db315`.

## 1. Sha-uri declarate

| Obiect | Declarat | Calculat | Rezultat |
|---|---|---|---|
| `team/quant-pr-r2prereg-delta-520db315.md` | `0ba4258b…c7bb50` | `0ba4258b6ff2e4fcba310fb2d6e9a141f3b10a2d8253cc310ec9cb3d3cc7bb50` | OK |
| A2 `research/prereg/quant-r2-minimal-risk-mechanism-prereg.A2.md` | `35df4724…aae321b` | `35df472401cb16861897832377c6f28d3d68b8bb2fee655674fb30b54aae321b` | OK |
| `research/prereg/r2_prereg_commit_manifest.json` | `c723987c…c289e2f1` | `c723987c62070fd68d4f906d5fa0b668909f80eddcbea28194648e17c289e2f1` | OK |
| `research/r2_risk/pre/results.json` | începe cu `05072bd1` | `05072bd1648f53308e6e35a1b221f3ea5f86dd5de9e97893de57b737e8e542b6` | OK |
| `team/quant-r2-invariants-mutants.md` | începe cu `13e7fa71` | `13e7fa717bb700268e0beef56cf85eabb9474afd629299ea18615f0f3c32a00a` | OK |

Neschimbate față de `d3122ca9`: prereg `e4db66ff…`, A1 `3a38e07c…`, `r2_manifest.json` `895fa3c4…`, `r2_params_exante.json` `65bd4dfd…`, `r2_model.py` `8403c6d0…`, scripturile REC.

## 2. m-7 — ÎNCHIS

- `research/r2_risk/run/ablate.py:130-133`: `proxy_feasible` cere `hard21 >= 0.5 and block <= 0.10 and net_mean > 0`, adică §8: P(HARD21) ≥ 0,50 ∧ LK_abs ≤ 0,10 ∧ E[NET] > 0. Vechea condiție `block<0.5` / `net_med` a dispărut. Aceeași definiție este în `verdict.py:93-95`.
- `research/r2_risk/run/verdict.py` (`ac08642f…`) conține bootstrap împerecheat stratificat, 2000 de reeșantionări, seed 20261231 (`:152`), CMH (`:110`), van Elteren (`:133`), BH cu m fix (`:97`), poarta HARD21 (`:252`), admisibilitatea (`:271`) și clasificarea CONFIRMAT/RESPINS/MIXT/NETESTABIL (`:285-291`). Verdictul refuză rularea înainte de `P0-P5.complete` și dacă lipsesc puncte (`:416-437`).
- Este codul folosit: `ablate.py:265` importă `verdict` pentru rapoartele intermediare de lockout; copiile locale `r2-risk/run/ablate.py` și `verdict.py` au aceleași sha-uri ca în PR, iar `ablate.expected.sha256` le fixează.
- CI 53066585151, job 164323956758: pasul 100 „R2 verdict analysis (synthetic fixtures)`, 8/8 OK; pasul 99, 10/10 OK.

## 3. m-6 — ÎNCHIS, A2 anterior ablației

- A2.2 (`:16-30`): poarta HARD21 cere media P(HARD21) ≥ 0,50 pe cele 18 celule PROXY și P(HARD21, braț) ≥ P(HARD21, KEEP) în fiecare celulă. H_R2 CONFIRMAT cere τ-admisibilitatea MM pe cele 18 celule, poarta HARD21 și limitele inferioare > 0,50 pentru A1 și A2; dacă MM pică τ sau HARD21, H_R2 este NETESTABIL. MM ADMIS global cere cele 42 de puncte τ și poarta HARD21.
- Implementare: `verdict.py:252-283`; `analyze` folosește `adm['MM']['admitted_evaluation']` pentru H_R2 (`:443-445`).
- Anterioritate:
  - push A2 `6c31aa23`: **02:48:42 EET** (repository activity);
  - CI 53066585151 pe `520db315`: success, terminat 03:24:44 EET;
  - supervizorul ablației a repornit la 03:25:32 EET; `ablate.py` a pornit la **03:35:44 EET**;
  - primul artefact cu rezultate: `run/paths/dabfa37c0d0d7bf98799.npz` și `ckpt/PL0-unit-dabfa37c….json`, **03:35:45 EET**, punct KEEP PROXY D1 ×1 IC 0,04. Al doilea punct la 03:35:59. La 03:36:19 rularea era în PAUSE pentru R1.
  - Încercarea din 02:37:28–02:38:28 nu a pornit `ablate.py` și nu a lăsat rezultate (auditul anterior).
- A2 precede primul rezultat de ablație cu circa 47 de minute. **Anterioritatea nu este compromisă.**

## 4. I-5 — ÎNCHIS

`results.json`: pornit 02:44:28, terminat 02:44:30 EET; `written_after_prereg = true`; I1–I9 **9/9 PASS**; suplimentare GLOBAL_STOP, BOUNDARY, KELLY_WCL PASS; M1–M7 **7/7 KILLED**; `instrumentation_identical = true`; model înainte și după `8403c6d0…`; `all_pass = true`.

Reproducere: am copiat testul, modelul și intrările într-un director izolat din `/workspace/mxm-audit-pr1319-520db315-notes/iso`, cu căile redirecționate, fără scriere în `/workspace/mxm-work`. Rezultat: I1–I9 9/9 PASS, M1–M7 7/7 KILLED, `ALL_PASS True`. M3 KILLED de BOUNDARY și M7 KILLED de I4, identic cu evidența comisă. Fișierele locale `pre/` au rămas neschimbate (mtime 02:49).

## 5. OOS, devieri, perimetru

- Agregatele `aggregates_proxy_central2.json` (`62328ecd…`) au `window = [2024-10-01, 2025-10-01]` și `oos_rows_used = 0`. I8 raportează `oos_rows_seen = 0` și respingerea unei intrări OOS. În diff nu apar date după graniță.
- Devieri ale runner-ului față de `d3122ca9`, toate declarate în A2: corectura sintaxei LOO (`ablate.py:65`), refuzul variabilelor de mediu `TAU_WEEKS`, `TAU_GAPCORR`, `MQR80_SLIPF` neconforme (`:11-13`), faza PL0 cu aceleași puncte ca P1/P2 (`:70-75`), checkpoint-uri atomice, rapoartele intermediare de lockout (excepție declarată în A2.5, nu verdict).
- OWNER_SPEC `2306b833`, `src/` `d21a4e9b`, `research/guard.py` `b54b394c`: identice pe head, `ffe490d7` și `94c166df`. `on:` și `permissions: contents: read` neschimbate.
- Main a avansat la `94c166df` (R1 A4 în `research/prereg/`). Merge-ul cu head este fără conflicte; testele de manifest trec pe arborele de merge.

## 6. Ce NU am verificat

- Nu am revalidat independent formulele CMH, van Elteren, bootstrap și BH față de definiții externe; m-am bazat pe citirea codului și pe testele sintetice din CI.
- Nu am verificat m-8 în detaliu cu mutanți proprii; am văzut doar că testele m-8 ale autorului trec în CI.
- Nu am inspectat rezultatele PL0 în detaliu și nu am rulat `verdict.py` pe date de ablație.
- Nu pot exclude rulări locale neînregistrate înainte de 02:48:42; dovezile disponibile nu arată niciun rezultat de ablație înainte de 03:35:45.

## 7. Curățenie

Clona `/workspace/mxm-audit-pr1319-520db315` a fost ștearsă. Notele rămân în `/workspace/mxm-audit-pr1319-520db315-notes/`. ZERO push, merge, comentarii, dispatch, decriptare. Singura scriere în `/workspace/mxm-work/` este acest adendum.
