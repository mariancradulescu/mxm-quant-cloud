<!-- 2026-12-31 | source sha256: c91d7aba8b45194c9a72e889e1276c615910f53b5d2f04c1001a647d3c3b6dfa -->
# MXM — Registru executiv (draft local)

> **DRAFT LOCAL — nepublicat.** Nu a fost făcut niciun commit, push sau PR. Destinația propusă: `docs/MXM_EXECUTIVE_LEDGER.md` în `mariancradulescu/mxm-quant-cloud`, numai după decizia DIRECTOR.
> Redactat de: MXM COORDINATOR · 2026-12-31 15:15 EET (Europe/Bucharest) · TRUTH MODE.
> Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` verificat ABSENT înainte de redactare (2026-12-31 15:13 EET).

## 1. Antet și limite OWNER

- **Limitele dure OWNER** sunt exclusiv cele din `docs/OWNER_SPEC.md` și sunt citate aici **numai prin referință**, fără a fi reproduse: blob git `2306b83383c559279b079d126e54dcf8478a2020` pe `main` `1ea8f6b212c1927a9f9c7644c5ffae492470d7f2` (VERIFICAT: `git rev-parse origin/main:docs/OWNER_SPEC.md`, 2026-12-31 ~15:11 EET). Conținutul OWNER_SPEC nu este copiat și nu este modificat aici.
- **Mandat de reluare:** OWNER t286u, 2026-12-31 14:52 EET — reluare completă și reconstrucție fundamentală; program R0–R5 (`resume-2026-12-31/RESUME-2026-12-31-t286u.md`, sha256 `a44025ccdcb91c53f5ec216795742296bb22ae5ab4ff2584f4254b8730ec8e5c`).
- **Autoritate economică unică:** `Mxm.Core` (C#). Orice cifră din harness-ul de research `AnnualMonetaryBook` este declarată ca atare și nu închide definitiv o ipoteză economică (verificare E517–E640 §1, punctul (e)).
- **Fără OOS:** nicio dată ≥ 2025-10-01 nu este folosită ca evaluare. Evidența anuală folosită se termină la 2025-09-30 22:44Z (verificare E517–E640, antet).
- **Lanțul registrului:** fiecare element este urmărit pe DATA → COLLECTION → VERIFICATION → RESEARCH → HYPOTHESIS → EXPERIMENT → AUDIT → DECISION → IMPLEMENTATION → RESULT → FEEDBACK.
- **Etichete:** RECUPERAT (citit din surse anterioare, nereprodus) · CERCETAT (analizat din sursă/cod, fără rulare) · VERIFICAT (reverificat pe cod, hash, API sau cifre) · DEMONSTRAT (dovedit complet și independent) · NEDEMONSTRAT (nedovedit).

### 1.1 Surse citite (sha256 recalculate 2026-12-31 ~15:11 EET)

| Sursă | sha256 | Rol |
|---|---|---|
| `resume-2026-12-31/RESUME-2026-12-31-t286u.md` | `a44025ccdcb91c53f5ec216795742296bb22ae5ab4ff2584f4254b8730ec8e5c` | mandat OWNER, diagnostic, program R0–R5 |
| `team/e253-e640-master-traceability.md` | `305a5377af3ea908b272a15774a01e712f0c046e1b4414e6ba636ee35729f33d` | registru master 388 rânduri E253–E640 |
| `team/coordinator-e517-e640-verification.md` | `a1728375a01969dc5fc8672475158d36fb33822f7015d2be1ff5bf0b53166b7f` | verificare independentă E517–E640 |
| `team/coordinator-data-inventory-7-categories.md` | `9518d8522b08c26e7ad7777abd768b7e8544dc6f7480808032c1328f6520c6b4` | inventar date D01–D38 pe 7 categorii |
| `team/coordinator-d3b-step-b-market-summary.md` | `e1c93c11feff5cb5244ca0195fc83ba76dfcff0e20e10be04c2c5730c743314b` | D3b pasul (b), comparație levier |
| `team/internal-audit-pr1303-postmerge-run52482629015.md` | `b1122c46a1231172965746c69eb6ee8a071dfba39088d0bdebd1e9dbfc9b2a7a` | audit pasul (a) |
| `team/internal-audit-pr1303-postmerge-run52483433438.md` | `fce0fdd6e7c1fac41ca4f15bd781ace01ff5316dd85b68ce16ee1df69f318f0c` | audit pasul (b), GO pentru (c) |
| `team/quant-review-pr1304-ab5885bc.md` | `24aa791f928474c33ee50b51e8b694ae47d5755be72d4207fc12d5109e06817c` | review QUANT #1304 @ ab5885bc |
| `team/coordinator-d3b-step-d-plan.md` | `aabffa915559fa1d684c385165d514159ba9d20a3f3798435fbd9e183a846c62` | plan pasul (d), lane-uri nerulate |
| `docs/OWNER_SPEC.md` @ main | blob `2306b833` | numai referință, necopiat |

Metadate PR citite read-only cu `gh pr view` / `gh pr list` la 2026-12-31 ~15:12 EET (vezi §3.7).

## 2. Starea curentă a adevărului economic

**Profitabilitatea MXM este NEDEMONSTRATĂ.** Niciun rezultat nu demonstrează NET recurent, DD < 30% sau HARD21; singura rulare anuală este negativă și cade la HARD21 (verificare E517–E640 §1).

| # | Fapt | Valoare | Etichetă | Sursă / ID |
|---|---|---|---|---|
| 2.1 | HARD21 în singura rulare anuală | pe 51 de săptămâni complete, 368 cicluri: **5/51 săptămâni cu ≥ 21 cicluri**, 45 cu zero, 1 cu 1; deficit Σmax(0, 21−n) = 965 | VERIFICAT | E555; verificare E517–E640 §2, §5 pct. 1 |
| 2.2 | Semnul celor 5 săptămâni HARD21 | toate 5 închid negativ; maxime intra-săptămână 20,919923 / 1,733381 / 3,777849 / 5,224983 / 1,754109 EUR | VERIFICAT | E565 |
| 2.3 | Eligibilitatea prospectivă | `ProspectivelyEligibleSystemWeekCertified=false` în toate cele 53 de săptămâni | VERIFICAT | E562 |
| 2.4 | Blocarea totală (lockout) | **318,698769 zile** (≈ 318,7), de la P67170 14.11.2024 05:14:01.398Z la P533765 28.09.2025 22:00:15Z; 7648 ceasuri plate consecutive; 41087 oferte refuzate (JOINT_WAIT_NO_LEGAL_VOLUME); 4547 ceasuri cu oferte | VERIFICAT | E557; rulare 49748176630 |
| 2.5 | Cauza blocării | după −62,906077 EUR (367 cicluri în 2024): E = 237,0939230428; vârf de subscriere P = 325,1836047152; buget B = E − 0,701·P = 9,1402161374 EUR; DD față de P 27,09%; riscul rămas sub minimul unui lot | VERIFICAT | E558; `research/AnnualMonetaryBook/JointCycleCapital.cs` L150–156 pe main |
| 2.6 | NET total | **−64,899795 EUR pe 392 cicluri** (= ReconciledClosedNetEur) | VERIFICAT | E560; feedback Calibrated `12d6725d`; trasabilitate, antet extensie E517–E640 |
| 2.7 | Asimetria câștig/pierdere | 181 câștiguri (medie 0,973531) / 211 pierderi (medie 1,142696); raport 0,851960; prag de echilibru 53,997% vs rată realizată 46,173% | VERIFICAT | E560 |
| 2.8 | Defect E527 | Wave2Eval `Program.cs` L2440–2447 calculează comisionul minim la q = min(qMax, 10·qMin), iar Core (CleanSlateObservabilityTelemetry L302–308) folosește qMin; catch Wave2Failure → commBps = 0 (fail-open). Divergență nedeclarată față de Mxm.Core | DEMONSTRAT (cod, static); incidența NEDEMONSTRATĂ | E527; PR #1300 / R3 / CTRADER |
| 2.9 | Defect E528 | în `CausalOnlineEdgeCalibrator` @bbd3920d (#1299): blended = c·(α·x + (1−α)·mean) + (1−c)·μ0, α = clamp(slope); la α = 1 media realizată nu intră, deci un bias constant de nivel nu este învățat | DEMONSTRAT (algebră pe cod); efectul NEDEMONSTRAT | E528; PR #1299 / R1 / QUANT; blocant pentru merge până la decizie |
| 2.10 | Clasificarea E517–E640 | 124 intrări (nu 123: E526 are doar antet de ediție): DEMONSTRATED_DEFECT 2 · REAL_RISK 29 · HYPOTHESIS_NEEDS_NATIVE 73 · GOVERNANCE 20 · REFUTED 0; 62 RECUPERATE, E627 neverificată | VERIFICAT (numărătoare) | verificare E517–E640 §0, §3 |
| 2.11 | Cumulat E253–E640 | 388 rânduri: DEMONSTRATED_DEFECT 55 · REAL_RISK 58 · HYPOTHESIS_NEEDS_NATIVE 218 · GOVERNANCE 54 · REFUTED 3 · REMEDIATED 0 | RECUPERAT | trasabilitate, distribuție finală |
| 2.12 | Diagnostic DIRECTOR | RC-2: nicio sursă de predicție nu a demonstrat magnitudine > cost la 300 EUR; E513: valoarea pierdută în management/ieșire (−59 EUR din 54 de decalaj) în motorul de research; compatibilitatea HARD21 × cost × 300 EUR nu a fost calculată niciodată de la principii | RECUPERAT | RESUME t286u, diagnostic pct. 1–4 |

Notă: cifrele 2.1–2.7 provin din harness-ul de research `AnnualMonetaryBook` (Calibrated), nu dintr-o rulare de producție Mxm.Core (verificare E517–E640 §1 (e)).

## 3. Registru înlănțuit pe track-urile R0–R5

Coloane: veriga din lanț, elementul, eticheta, titularul, pasul următor, ID-urile verificabile. Starea PR-urilor este cea de la 2026-12-31 ~15:12 EET.

### 3.1 R0 — Frontiera de fezabilitate (QUANT)

| Verigă | Element | Etichetă | Titular | Pas următor | ID-uri |
|---|---|---|---|---|---|
| DATA | Bare Dev 38 simboluri (D01–D03) există; distribuția mișcării × cost × marjă la min-lot (D31) și spread pe oră/sesiune (D06) necalculate | VERIFICAT (existență bare); NEDEMONSTRAT (D31) | QUANT + COORDINATOR | job protejat de agregate, doar agregate | inventar D01–D03, D06, D31 |
| DATA | Trepte de levier dinamic (D10) necolectate; crypto SOL/XRP/ADA/DOGE = UNFUNDABILITY_UNKNOWN | VERIFICAT (absență) | COORDINATOR | (d) după #1306 | inventar D10, D11; pas (b) §2 |
| COLLECTION | (a) decrypt_existing: run 52482629015, artefact 18128841508, digest `sha256:d83e5baa…` | VERIFICAT | COORDINATOR | — | audit (a) |
| COLLECTION | (b) market summary: run 52483433438, artefact 18129530981, digest `sha256:a9cc4504…`; `devBarsSealed=false`, `rawBarsPublished=false` | VERIFICAT | COORDINATOR | — | pas (b) §1; audit (b) |
| VERIFICATION | Levier efectiv crypto NEDEMONSTRAT: marje din 2026-12-25 vs close din 2024-10-30; EURUSD WINDOW_PARTIAL (N-b1) | NEDEMONSTRAT | COORDINATOR / AUDITOR | levier doar din trepte, fără preț | pas (b) §2; audit (b); plan (d) §2 |
| RESEARCH | HARD21 eșuează structural; lockout 318,7 zile; frontiera de capital ≈ 249,64 EUR (E563, diferență 12,541224 EUR, risc minim implicit ≈ 21,68 EUR) | VERIFICAT (E555, E557, E558); CERCETAT (E563) | QUANT | frontiera de la principii | verificare §5 pct. 1–3 |
| HYPOTHESIS | HARD21 × cost × 300 EUR: compatibilitate necalculată; dacă frontiera e goală ⇒ demonstrație de incompatibilitate către OWNER, fără schimbarea constrângerilor | NEDEMONSTRAT | QUANT | prereg R0 | RESUME t286u R0 |
| EXPERIMENT | Job de agregate R0 (parametri QUANT: orizonturi M15…D1, praguri de cost, spread, swap, marjă/WCL, gap-uri, corelații, densitate; `oos_rows_seen==0`) | NEDEMONSTRAT | QUANT (spec) + COORDINATOR (workflow) | draft spec → aliniere QUANT | inventar D06, D31 |
| AUDIT | GO pentru (c) de la AUDITOR, cu condiții (zero bare în clar, EURUSD stale marcat, crypto UNKNOWN) | VERIFICAT | AUDITOR | — | audit (b), verdict |
| DECISION | Ordinea DIRECTOR: PR status/fxStale (#1306) → (c) → PR colector extins → (d) | CERCETAT | DIRECTOR | — | plan (d), antet |
| IMPLEMENTATION | — | — | — | — | — |
| RESULT | — | NEDEMONSTRAT | — | — | — |
| FEEDBACK | Termenii istorici 2024–2025 nereconstituibili (D13): orice NET e condiționat de tarifele curente; sensibilitate ±50% swap/comision în R0 | CERCETAT | QUANT | — | inventar D13 |

### 3.2 R1 — Descoperirea semnalului pe tot universul (QUANT)

| Verigă | Element | Etichetă | Titular | Pas următor | ID-uri |
|---|---|---|---|---|---|
| DATA | Univers extins R0 (D20–D22) necolectat; colectorul unificat nu are cererile de categorii/clase | VERIFICAT (absență) | COORDINATOR | colector extins (d-2) | inventar D20–D22; plan (d) §5 |
| RESEARCH | Prognoza la fill supraestimează: Mean fill +272,89 vs NET −70,173125 pe 326 cicluri | VERIFICAT (NET); RECUPERAT (Mean fill) | QUANT | — | E539, E522, E535 |
| HYPOTHESIS | 55 de intrări E517–E640 rutate pe R1 | RECUPERAT / parțial VERIFICAT | QUANT | reproducere nativă | verificare §3 |
| EXPERIMENT | #1301 Wave 2A observer pasiv IC, head `46f1a99f`, OPEN; re-audit pre-Dev cerut | NEDEMONSTRAT (economic) | QUANT / AUDITOR | re-audit pre-Dev | gh #1301 |
| AUDIT | #1299 Wave 1B calibrator, head `bbd3920d`: defect E528 blocant | DEMONSTRAT (cod) | QUANT | decizie DIRECTOR/QUANT | E528 |
| DECISION | R1 pornește după merge #1301 | RECUPERAT | DIRECTOR | — | RESUME t286u R1 |
| RESULT | Asimetria E560: NET −64,899795 pe 392 cicluri | VERIFICAT | QUANT | — | E560 |

### 3.3 R2 — E513 replay, managementul ca sursă de pierdere (COORDINATOR + QUANT)

| Verigă | Element | Etichetă | Titular | Pas următor | ID-uri |
|---|---|---|---|---|---|
| DATA | G2 `events.json` sigilat în artefactul 16977099714 (run 49748176630), ramura `evidence/annual-donor-consolidation-49748176630` (`030ae7d0`) | RECUPERAT | COORDINATOR | decriptare în job | inventar D28 |
| COLLECTION | G1, G3, GlobalProtectionEvents: colector doar în #1304 (draft) | NEDEMONSTRAT | COORDINATOR | — | inventar D27, D29, D30 |
| VERIFICATION | Protecția globală consumă profitul țintelor: 93 cicluri țintă NET +104,715800; 67 cicluri protecție NET −108,211134 | VERIFICAT | QUANT | — | E531 |
| HYPOTHESIS | E513: pierderea în management/ieșire | NEDEMONSTRAT | QUANT | replay | RESUME t286u pct. 2 |
| EXPERIMENT | #1304 DRAFT: head la review QUANT `ab5885bc` → `1e5084a2` (2026-12-29 11:17 EET) → **`63061f95`** (2026-12-31 15:07 EET, „m5 delta … prereg v7”) | VERIFICAT (metadate) | COORDINATOR | re-review delta QUANT, apoi AUDITOR | gh #1304; verificare E517–E640 antet |
| AUDIT | QUANT @ ab5885bc: REQUEST_CHANGES — M1 reproducere byte nefail-closed (exit 6), M2 prereg v4 în loc de v5/A4 | VERIFICAT | QUANT | verdict pe `63061f95` încă neînregistrat în sursele citite | quant-review-pr1304 |
| DECISION | O singură rulare după merge, cu exit 6 la abatere | RECUPERAT | DIRECTOR | — | inventar D27 |
| RESULT | — | NEDEMONSTRAT | — | — | — |

### 3.4 R3 — Arhitectura de la principii a autorității economice unice (CTRADER)

| Verigă | Element | Etichetă | Titular | Pas următor | ID-uri |
|---|---|---|---|---|---|
| VERIFICATION | E527: divergență Wave2Eval vs Core la comisionul minim + fail-open | DEMONSTRAT (cod); incidență NEDEMONSTRATĂ | CTRADER | declarare/reconciliere sau eliminare | E527; #1300 |
| VERIFICATION | E549 admitere pe LowerExpectedLog vs management pe LowerMean; E579 ceasuri diferite etichetă/ieșire | VERIFICAT | CTRADER / QUANT | — | E549, E579 |
| IMPLEMENTATION | #1300 Wave 1A autoritate unică, head `51247c3b`, OPEN; re-audit delta neterminat | NEDEMONSTRAT | CTRADER / AUDITOR | re-audit delta | gh #1300 |
| HYPOTHESIS | Design comparativ: utilitate marginală NET pe portofoliu, acțiuni LONG/SHORT/WAIT/HOLD/REDUCE/CLOSE | NEDEMONSTRAT | CTRADER | — | RESUME t286u R3 |
| AUDIT | Conflict `research/expq1_diff_lint.py` între #1299 și #1300 | VERIFICAT | COORDINATOR | ordine de integrare | E570 |

### 3.5 R4 — Colectare date, inventar, verificare E517–E640, registru executiv (COORDINATOR)

| Verigă | Element | Etichetă | Titular | Pas următor | ID-uri |
|---|---|---|---|---|---|
| DATA | Inventar pe 7 categorii: 38 clase; necăutate 1, necolectate 10, neverificate 11, colector lipsă 6, temporar inaccesibile 3, indisponibilitate demonstrată 1, imposibil de reconstituit 3; disponibile și verificate 3 | VERIFICAT | COORDINATOR | — | inventar §0 |
| COLLECTION | PR #1306 `dynamicLeverageStatus` + `fxStale`, head `a96977a3`, OPEN (creat 2026-12-31 15:06 EET) | VERIFICAT (metadate) | COORDINATOR | audit, merge | gh #1306 |
| COLLECTION | (c) bare Dev resigilate (`devBarsSealed=true`, `rawBarsPublished=false`), o singură rulare, apoi STOP pentru inspecție | NEDEMONSTRAT (nerulat) | COORDINATOR | după merge #1306 | RESUME t286u; audit (b) |
| COLLECTION | (d-1) termeni 38 simboluri în 2 loturi (25+13); (d-2) univers extins după colectorul extins; (d-3) D4_gap_audit, D2_full_session_ticks nerulate | CERCETAT | COORDINATOR | aprobare și GO AUDITOR | plan (d) §3 |
| COLLECTION | Fereastra EURUSD: alternativa minimă = run D1 EURUSD 2024-10-01→2025-10-01 + PR mic de pin | CERCETAT | COORDINATOR | decizie DIRECTOR | plan (d) §4; inventar D16 |
| VERIFICATION | E517–E640: 124/124 clasificate; nicio cifră verificată nu contrazice registrul; E621 partiție nereprodusă | VERIFICAT | COORDINATOR | — | verificare §1 |
| IMPLEMENTATION | Registrul executiv comun durabil în repo = acest draft | — | COORDINATOR | decizie DIRECTOR pentru PR docs-only | RESUME t286u R4 |
| FEEDBACK | D14 documentația publică Pepperstone 2024–25: „necăutată” la data inventarului; directorul `team/d14-sources/` conține descărcări din 2026-12-31 15:06–15:09 EET, fără raport de clasificare găsit | RECUPERAT | COORDINATOR | raport D14 | inventar D14 |

### 3.6 R5 — Coada de audit (AUDITOR INTERN)

| Verigă | Element | Etichetă | Titular | Pas următor | ID-uri |
|---|---|---|---|---|---|
| AUDIT | Ordinea cozii: #1300 → PR fxStale (#1306) → #1305 → #1301 → #1299 → #1304 | RECUPERAT | AUDITOR | — | RESUME t286u R5 |
| AUDIT | #1305 head `06bf54a9`: raportul `internal-audit-pr1305-06bf54a9.md` este „DRAFT ÎN LUCRU”, fără verdict | NEDEMONSTRAT | AUDITOR | finalizare audit | fișier audit #1305 |
| VERIFICATION | E628: verify.yml (blob `c358a008`) invocă explicit doar `test_mxm_public_contract_terms` | VERIFICAT | COORDINATOR | — | E628 |
| VERIFICATION | E568: coliziune de basename în proveniența #1305 | VERIFICAT (parțial); NEDEMONSTRAT (coliziune reală) | CTRADER | — | E568 |

### 3.7 Metadate PR (gh, 2026-12-31 ~15:12 EET)

| PR | Stare | Head | Observație |
|---|---|---|---|
| #1299 | OPEN | `bbd3920d` | Wave 1B calibrator; E528 blocant |
| #1300 | OPEN | `51247c3b` | Wave 1A autoritate unică |
| #1301 | OPEN | `46f1a99f` | Wave 2A observer |
| #1303 | MERGED 2026-12-29 10:33 EET | `0bf925c4` → merge `1ea8f6b2` | termeni broker în clar, allowlist |
| #1304 | OPEN, DRAFT | `63061f95` | E513 replay; actualizat 2026-12-31 15:07 EET |
| #1305 | OPEN | `06bf54a9` | warmup-prefix OffIdentity |
| #1306 | OPEN | `a96977a3` | dynamicLeverageStatus + fxStale |

Alte PR-uri deschise: #1298 `38625965` (HOLD), #1235 `292bae9f`, #440 `54029aa0` (draft). `origin/main` = `1ea8f6b2`.

## 4. Custodia datelor — artefacte care expiră până la 2027-03-31

Sursă: listare read-only `gh api repos/mariancradulescu/mxm-quant-cloud/actions/artifacts` la 2026-12-31 ~15:12 EET, salvată în `team/mc88-ledger/artifacts.tsv` (sha256 `aeb68c7e95e2b591f4a36a23c2fe4f8ddb0fb823cbbb66ce5998ae8861a9df08`); ramuri `evidence/*` din `git ls-remote` (`team/mc88-ledger/evidence-branches.txt`, sha256 `fde356206e98a31dc24bcb5e2ce26b87a459f4c657a38022a9bad6ec1ba3846f`). Orele de expirare sunt convertite din UTC în EET.

- **Total artefacte listate: 28262**, toate `expired=false`, **toate expiră până la 2027-03-31**, volum total ≈ 239,52 GB, 2162 nume distincte. VERIFICAT.
- Pe luna expirării: 2026-12: 54 · 2027-01: 3532 · 2027-02: 13865 · 2027-03: 10811.
- **Urgent:** 54 de artefacte expiră chiar azi, 2026-12-31, între 15:44 și 23:39 EET (27 `owner-native-bayes-synthetic-parity`, 27 `original-archive-public-identity-only`); 288 expiră în următoarele 24 h.
- Ramuri `evidence/*` pe origin: **463** (inventarul D01–D38 menționează 464; diferența de 1 nu este reconciliată).
- Potrivire euristică: un artefact este „cu ramură” dacă ID-ul rulării lui apare în numele unei ramuri `evidence/*`. Rezultat: 565 artefacte potrivite, 27697 nepotrivite. Euristica **nu** dovedește custodia conținutului (ramuri fără ID de rulare în nume nu sunt prinse) ⇒ statut pentru toate: **pending sealing / pending audit**.

| Artefact | Nume | Rulare | Expiră (EET) | Ramură evidence | Stare |
|---|---|---|---|---|---|
| 13375915680 | sealed-source (roster 5339 simboluri, 2 390 530 B, digest `sha256:f06e03bb…`) | 41939175379 | 2027-02-03 02:09 | niciuna `evidence/*`; există `director/full-account-symbol-inventory-20261105` (`08507384`), conținut neverificat ca copie a artefactului | **pending sealing** înainte de 2027-02-03 · ramură evidence: `<PLACEHOLDER>` |
| 13375915761 | full-account-inventory-public-only | 41939175379 | 2027-02-03 02:09 | niciuna `evidence/*` | pending sealing · `<PLACEHOLDER>` |
| 16977099714 | annual-donor-consolidation (900 616 946 B, `events.json` E513 G2) | 49748176630 | 2027-03-16 09:55 | `evidence/annual-donor-consolidation-49748176630` (`030ae7d0`) — conținut RECUPERAT, nereverificat | pending audit de conținut |
| 16820515210 | annual-prepared-monetary-cache (2 642 920 840 B) | 49406077996 | 2027-03-15 00:13 | 11 ramuri `evidence/annual-prepared-monetary-cache-49406077996-*` (inventar D01) | pending audit de conținut |
| 16994596048 | recent-estate-abc (OOS contaminat, nu se consumă) | 49786186754 | 2027-03-16 13:29 | `evidence/recent-estate-abc-49786186754` (`2add0c55`) | pending audit de conținut |
| 18128841508 | mxm-public-contract-terms (a) | 52482629015 | 2027-03-29 10:33 | niciuna după euristică | pending sealing · `<PLACEHOLDER>` |
| 18129530981 | mxm-public-contract-terms (b) | 52483433438 | 2027-03-29 10:38 | niciuna după euristică | pending sealing · `<PLACEHOLDER>` |
| 17922364931, 17933288218, 17940033755, 17943789246, 17854659082 | mxm-broker-readonly-collection | 51944482603, 51944484691, 51980672310, 52003401235, 51803212634 | 2027-03-25…26 | `evidence/wave2-readonly-collection-<run>` | pending audit de conținut |
| restul (≈ 28 250) | 2162 nume | — | până la 2027-03-31 | de stabilit | pending audit · `<PLACEHOLDER>` |

Nicio sigilare nu a fost efectuată în cadrul acestui draft.

## 5. Decizii deschise și jurnal de feedback

### 5.1 Decizii deschise (DIRECTOR / QUANT)

| # | Decizie | Cine | Sursă |
|---|---|---|---|
| O1 | E528 în #1299: remediere sau acceptare declarată înainte de merge | DIRECTOR + QUANT | verificare §5 pct. 9 |
| O2 | E527 în #1300: declarare și reconciliere cu Mxm.Core sau eliminare | DIRECTOR + CTRADER | verificare §5 pct. 8 |
| O3 | Lockout: mecanism de recuperare compatibil cu DD < 30% sau instrumente cu risc minim mai mic | DIRECTOR + QUANT (R0) | verificare §5 pct. 2 |
| O4 | #1304: reproducere exactă byte (M1) vs semantică; verdict pe head `63061f95` | QUANT, apoi AUDITOR | quant-review M1/M2; gh #1304 |
| O5 | Fereastra EURUSD: run D1 EURUSD + PR de pin vs citirea bazei 49406077996 | DIRECTOR | plan (d) §4 |
| O6 | Specificația jobului de agregate R0 (D06, D31) | QUANT | inventar D06, D31 |
| O7 | Colectare OOS sigilată fără consum (D24, D26) | DIRECTOR / OWNER | inventar D24, D26 |
| O8 | Extinderi read-only ale colectorului (D17 conversie, D20 categorii, D32 volume multiple, D33 cash-flow) | DIRECTOR | inventar §3 pct. 7 |
| O9 | Prioritatea custodiei: 54 artefacte expiră azi (de la 15:44 EET); 13375915680 înainte de 2027-02-03 | DIRECTOR | §4 |
| O10 | Publicarea acestui registru ca PR docs-only | DIRECTOR | RESUME t286u R4 |

### 5.2 Jurnal de feedback (append-only)

| Data (EET) | Intrare | Surse |
|---|---|---|
| 2026-12-29 10:34 | (a) GO pentru (b), cu 3 condiții | audit run 52482629015 |
| 2026-12-29 10:50 | (b) GO pentru (c); N-b1 EURUSD stale; crypto UNKNOWN | audit run 52483433438 |
| 2026-12-29 ~10:55 | #1304 @ ab5885bc: REQUEST_CHANGES (M1, M2) | quant-review-pr1304 |
| 2026-12-31 14:52 | OWNER t286u: reluare și reconstrucție R0–R5 | RESUME t286u |
| 2026-12-31 15:07 | #1304 avansat la `63061f95` (m5 delta, prereg v7) | gh #1304 |
| 2026-12-31 15:15 | Draft inițial al registrului executiv (local) | acest fișier |

## 6. Protocol de actualizare

1. **Append-only:** intrările existente nu se rescriu și nu se șterg. O corecție se face printr-o intrare nouă care citează intrarea corectată.
2. **Fiecare actualizare** poartă data și ora în EET (Europe/Bucharest) și ID-urile sursă: commit, PR + head, run, artefact + digest, sha256 al fișierului-sursă.
3. **Regula #0** se verifică înainte de fiecare scriere; dacă `OWNER_SUSPEND.lock` există, nu se scrie nimic.
4. **Etichete:** o etichetă se schimbă doar cu o dovadă nouă citată; DEMONSTRAT cere dovadă completă și independentă; CI verde, teste sau merge nu schimbă statutul economic.
5. **Fără OOS ca evaluare:** nicio cifră datată ≥ 2025-10-01 nu se înregistrează ca evaluare Dev.
6. **Fără secrete** și fără copierea `docs/OWNER_SPEC.md`; limitele OWNER se citează doar prin blob.
7. **Custodie:** coloana „ramură evidence” din §4 se completează numai cu numele și commit-ul ramurii verificate prin `git ls-remote`.

- 2026-12-31 15:48 EET · R5 · DECIZIE→IMPLEMENTARE: PR #1300 MERGED de DIRECTOR; main nou `efcc1a0c95e3ca34574460cfddaac953f7bd2b9d`. Sursa: DIRECTOR ask-yybhd7. #1306 și #1304 se actualizează pe noua bază (merge din main, fără force-push).
- 2026-12-31 18:09 EET · R5 · DECIZIE→IMPLEMENTARE: PR #1306 (feat(d3b): dynamicLeverageStatus + fxStale) SQUASH-MERGED de DIRECTOR la 18:09:10 EET; head PR `08a79b0bcd4b176912a1bd076dc67af39e07667c` (CI verify 52979635366 SUCCESS); main nou `ae91423ac64b02d4fd7511e825411f23049cd479`; blob OWNER_SPEC `2306b83383c559279b079d126e54dcf8478a2020` neschimbat față de efcc1a0c. Audit: `internal-audit-pr1306-08a79b0b.md` sha256 `10af98d1354066316c04d645b997abbd0004cc4a1618b72149a9998ad762e04f`, APPROVE WITH RESERVATIONS 0B/0M/1m/3I. Delta COORDINATOR: `coordinator-pr1306-delta-08a79b0b.md` sha256 `9708a9af…76a7`; mutanți 80/80 KILLED. Rezerve deschise: (1) N-b1 PARȚIAL — lipsește EURUSD proaspăt pentru refDate 2024-10-31 (D1 EURUSD aprobat post-merge); (2) treptele de levier dinamic NU sunt capturate (crypto rămâne UNFUNDABILITY_UNKNOWN); (3) consumer_gate fără apelant (I-8, I-1/I-2 parțiale); (4) m-5 (consecvența refDateUtc/refDateMs și refBarOpenMs/sigma1h_24_lastBarOpenMs) amânat în #1308; I-7 cod mort, I-9 leverageId string — informaționale.
