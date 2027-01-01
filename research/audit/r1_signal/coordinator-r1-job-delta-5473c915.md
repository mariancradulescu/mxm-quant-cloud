# Delta R1 pentru QUANT – re-review A4 (PR #1316) @ 5473c915

Stare: DRAFT. Niciun dispatch, nicio dată reală. **Valoarea economică este NEDEMONSTRATĂ.** BRUT, costurile și NET rămân separate și nu există încă.
Referință: re-review QUANT team/quant-rereview-pr1316-5123e919.md (sha256 16db9b72a15e8bf98704edcc4faf906eb0a0e48b663c4d03ecb0c4345aade629) și deciziile ask-7b7rng.
Head: cod 5473c9155a176e809e38ec0b77573cef8cafed94 (rapoartele sunt adăugate în commitul următor, fără modificări de cod). Include main 9d600193 (#1313) și cb3ee63e (#1321), integrate prin merge, fără rebase și fără force-push.
Commituri: 2b048042 (a/b/c/H15), d7f94b9e (MQ1–MQ8), 4ed4edcd (targetCoverage, harness v2, MS1–MS3), 9daef5d7 și 5473c915 (merge-uri main).

## (a) H17/H22 = NOT_IMPLEMENTED, p=1; finalul A4 fără A4-2/A4-3 – VERIFICAT
- Statusul `NOT_IMPLEMENTED` a fost adăugat în constants.STATUSES, iar `CATALOG_NOT_IMPLEMENTED = (H17, H22)`.
  - În orice rulare, toate id-urile H17/H22 au un bloc stage1 nul cu `pOneSided = 1.0` și `stage2 = null`.
  - Job-ul nu se oprește pe aceste id-uri (fără exit 20).
- `catalog.is_final(waves)` cere acum doar valurile implementate: `CATALOG_IMPLEMENTED_WAVES = (A4-1, A4-4)`.
  - Finalul catalogului se calculează în rularea FINAL pe familiile implementate.
  - Rezultatul este DESCRIPTIVE pentru H17 și NOT_ADMITTED pentru H22, conform p=1.
- A4-2/A4-3 rămân nedispatchabile: exit 20 (MXM_R1_INTERNAL_ERROR), declarat.
- Teste: CatalogFinalTests.test_a_final_without_a4_2_a4_3_and_not_implemented_p1.
- Mutanți: MQ1 (is_final cere toate cele 4 valuri) și MQ2 (p NOT_IMPLEMENTED = None). Ambii KILLED.

## (b) Finalul folosește p-valorile stage-1 publicate – VERIFICAT
- Defectul era în catalog_signals.py:470, unde `catalog_block({}, {}, …)` dădea toate p = 1.0.
  - Acum: `p1 = stage1_pvalues(records)` (p-ul publicat în înregistrări), apoi `catalog_block(p1, …)`.
- acceptance.catalogSeparate recalculează în FINAL `catalog_block` din p-urile PUBLICATE. Cere să fie identice:
  - outcome-urile;
  - setul CONF;
  - qBh și icStatisticalPass;
  - familyP, familyQ și admitted.
- Test: test_b_final_uses_published_stage1_p.
- Mutanți: MQ3 (`catalog_block({}, s2 …)`) și MQ4 (recalcularea din acceptance eliminată). Ambii KILLED.

## (c) Stage 2 (CONF) conectat pentru supraviețuitorii necontaminați – VERIFICAT
- Rularea se face în două treceri:
  1. `catalog_block(p1, {})` dă `conf` (supraviețuitorii necontaminați);
  2. `stage2_for_survivors(ctx, conf, …)`, apoi `catalog_block(p1, s2)`.
- Familiile contaminate nu primesc niciodată stage 2. Acceptance respinge orice stage2 în afara setului CONF recalculat.
- Teste:
  - test_c_stage2_wired_for_uncontaminated_survivors;
  - CatalogSeparateFinalTests (H18 contaminat cu stage2, rezultat False).
- Mutant: MQ5 (`s2 = {}`), KILLED.

## Minor H15 – VERIFICAT
- Validatorul (acceptance.configsAll) cere H15 = PENDING cu `p = 1.0` explicit.
- Test: PendingH15Tests. Mutant: MQ6, KILLED.

## Decizii ask-7b7rng – implementate
- Monetizarea din stage 2 are status `PENDING_BROKER_COLLECTION` cât timp comisionul lipsește (`lb95NetMonetizable = null`).
  - Outcome: `SURVIVOR_STAGE2_IC_PASS_MONETIZATION_PENDING` sau `SURVIVOR_STAGE2_IC_FAIL`. Niciodată PASS/FAIL economic cât timp valoarea e PENDING.
  - Verdictul statistic IC (`icStatisticalPass`, `qBh`, `sameSign`) este separat.
  - Test: test_monetization_pending_never_pass_fail. Mutant: MQ7, KILLED.
- netBps este etichetat `netScope = PARTIAL`, cu `netMissingComponents = [commission, swap, eurConversion]`.
  - Test: NetPartialLabelTests. Mutant: MQ8, KILLED.
- Pe date reale, id-urile constante devin NOT_TESTABLE cu p=1 (declarat). Regula de suprimare din leak_guard acoperă și NOT_IMPLEMENTED.
- Alte mutanți re-țintiți: MK16 (setul CONF din acceptance) și MC10 (`final = is_final(...)`). Ambii KILLED.

## Acțiunile .US „session-limited” (DIRECTOR, R0 run 53094501920, artefact 18384551295)
- **VERIFICAT**, din agregatele publice COPY (r0_feasibility_aggregates.json, fără decriptare locală):
  - AAPL.US, nValid / nClosureExcluded:
    - M15: 6163 / 296;
    - H1: 1194 / 545;
    - H4: 1 / 579;
    - H8: 0 / 499;
    - D1: 93 / 156;
    - weeksAllHValid = 0.
  - NVDA.US are același tipar.
  - Pentru comparație, weeksAllHValid = 53 la US500 (H4 1431, H8 665) și la EURUSD (H8 668).
  - Efectul privește toate cele 10 acțiuni .US (AAPL.US e sursă TICKS), nu doar cele 9 din eșantionul M5.
- **CERCETAT (cauza):**
  - R0 (C#, R0Engine.Returns) exclude fereastra [open bar k-1, open bar k + H] dacă se suprapune cu o tăcere > max(2H, 1h).
  - Sesiunea cash US are ~6,5 h, iar noaptea are ~17,5 h de tăcere. De aceea:
    - H8 nu poate exista intra-sesiune: proprietate reală de sesiune;
    - H4 ≈ 0 și excluderile suplimentare de la H1 vin din ancorarea ferestrei pe OPEN-ul barei anterioare: artefact definițional R0, de semnalat separat ca R0.
- **R1 nu folosește acest cod.** Ținta R1 (engine.Panel.target) este primul close ≥ t+H în [t+H, t+H+2h], altfel MISSING.
  - La acțiuni, H8 este mereu MISSING (nu există preț 8–10 h mai târziu până la sesiunea următoare). Este o proprietate de sesiune, nu un defect.
- **Declarat explicit în output/schemă:**
  - câmpul nou `targetCoverage[simbol] = {H4|H8|D1: {gridTimes, anchors, targetsOk}, sessionLimitedH: [...]}`;
  - regula declarată: un orizont este session-limited dacă targetsOk < 50% din gridTimes;
  - verificare nouă în acceptance, `targetCoverageDeclared` (totalul de verificări trece de la 22 la 23): fiecare simbol încărcat are un rând, 0 ≤ targetsOk ≤ anchors ≤ gridTimes, iar sessionLimitedH este exact regula recalculată;
  - leak_guard: spec TARGET_COVERAGE (simboluri ⊂ univers, enum H).
  - Astfel acțiunile nu intră în W0 ca artefact neexplicat.
- Test: TargetCoverageTests (pe sintetic, AAPL.US are H8 targetsOk = 0, H4/H8 session-limited; BTCUSD are []).
- Mutanți: MS1 (pragul 0), MS2 (MISSING numărat ca OK), MS3 (acceptance nu recalculează regula). Toți KILLED.

## Harness de mutație v2: defectul cache .pyc (auto-audit) – VERIFICAT
- Python validează un .pyc doar după mtime-ul sursei (rezoluție 1 s) și dimensiune.
  - Dacă un mutant de aceeași lungime (ex. `p1` → `{}`) era compilat și restaurat în aceeași secundă, byte-code-ul MUTANT rămânea activ în rulările următoare, deși sursa era restaurată și sha256 verificat.
  - S-a observat concret: după MQ3, testele locale rulau codul mutant.
- Reparat în run_mutants.py (HARNESS_VERSION = 2):
  - `PYTHONDONTWRITEBYTECODE=1` și `python -B` pentru teste și pentru verificarea de importabilitate;
  - `compile()` în loc de py_compile;
  - ștergerea `__pycache__` la start;
  - rândurile v1 nu mai sunt reutilizate.
- Consecință: matricele anterioare (105/105 @6daaa654 și rularea parțială @d7f94b9e) sunt considerate neconcludente. Rularea completă v2 de mai jos le înlocuiește.

## Verificare
- E2E sintetic local @5473c915 (head):
  - W0: 23/23 true;
  - FINAL: 23/23 true, inclusiv targetCoverageDeclared și catalogSeparate;
  - negative control: exit 20.
  - FINAL: stage-1 p nu sunt toate 1.0 (familyP H20 0.075, H25 0.075, H26 0.05 …).
  - Stage 2 a fost invocat exact o dată, cu setul CONF gol: datele sintetice sunt nule și admitted = []. Calea cu CONF nevid este acoperită de test_c, declarat.
- Mutanți (harness v2, felii ≤ 10, 3 workeri): **KILLED 116/116, 0 supraviețuitori** la 5473c915 (matrice research/audit/r1_signal/coordinator-r1-job-mutation-matrix-5473c915.md, sha256 ec661899c7f5bee17634a9bec429aa94a0e735e09d8d79ff2d86abf3d56d543d; jsonl research/audit/r1_signal/mutation-5473c915-v2.jsonl, sha256 1c032d21268a9a8929a7e4434ca63b1783cdb578ece5ccdfcf0687d7d6e95b34).
- CI: Verify native foundation 53101122201 @5473c915: r1_e2e_synthetic (w0, final, rejects_broken_acceptance) success; rezultatul final pe head-ul cu rapoarte este raportat în PR.
- Pinuri: 12/12 identice la 71ddd170, origin/main și HEAD (prereg R1 + A1–A4, config + A1–A4, SCHEMA, manifest).
