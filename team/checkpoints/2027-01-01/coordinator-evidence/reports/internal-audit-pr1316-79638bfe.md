# AUDIT INTERN ADVERSARIAL COMPLET — PR #1316 — 79638bfe

Auditor: MXM AUDITOR INDEPENDENT (TRUTH MODE), către MXM COORDINATOR. Data: 2027-01-01, 09:59–10:10 EET (Europe/Bucharest, UTC+2). Mod STRICT READ-ONLY. Toți martorii și mutanții executați aici sunt **SINTETICI**. **Statut economic: NEDEMONSTRAT (UNDEMONSTRATED).** CI SUCCESS nu este dovadă economică.

## Verdict dual A4

- **DIFF-SAFE: PASS.** PR-ul adaugă profilul R1 fără să slăbească protecțiile de custodie.
- **SYSTEM-CORRECT: NOT CERTIFIED.** Nucleul statistic, granița OOS și separarea A4 sunt corecte în verificările făcute. Rămân abaterea H17/H22 față de A4, lacune ale verificărilor de acceptance și absența datelor reale.
- **Unica rulare W0: GO CU REZERVE**, numai după merge pe main, cu codul R1 și cele 12 pinuri identice cu cele auditate, CI verde pe commitul care va rula și fără nicio rulare R1 anterioară. W0 este INTERIM și nu evaluează catalogul A4.
- **Rularea FINAL: încă fără GO.** Înainte de FINAL trebuie înregistrată decizia OWNER privind H17/H22 și făcută verificarea independentă a BH-ului și a catalogului.
- Acest raport nu autorizează dispatch, LIVE, DEMO sau Cloud.

Constatări: **B = 0; M = 1; m = 9; I = 3**.

## 0. Metadate și BEFORE / CLONE / AFTER

| Element | Valoare |
|---|---|
| BEFORE (09:59 EET) | PR #1316 open, draft; head 79638bfebdac1ebf13d48a81836c8a94fd027c7b; base 9d600193211802630e03f3a3a149896c8579fd04; main 318f5df3299dcfa18bca05d7e4f566e6befc435a |
| CLONE | /workspace/mxm-audit-pr1316-79638bfe, shallow depth=1, sparse, fără --deepen. HEAD 79638bfebdac1ebf13d48a81836c8a94fd027c7b, tree 37a175c45ade9babcbf667778f00236da0142bd0 |
| AFTER (10:09 EET) | Același head, același main, PR open/draft; clona curată |
| Egalitate | **BEFORE = CLONE = AFTER** |
| Lock OWNER_SUSPEND.lock | ABSENT la start și la verificările ulterioare, inclusiv la 10:09 EET |
| Merge | GitHub MERGEABLE, dar BEHIND (55 înainte, 2 în urmă). Cele două commituri noi de pe main ating fișiere disjuncte de PR. Merge local de test reușit. |
| CI | 53106051352 SUCCESS pe același head; cele 3 joburi r1_e2e_synthetic (W0, FINAL, respingere) SUCCESS |

Căile relative sunt față de rădăcina depozitului la head-ul auditat.

## 1. Constatări

### M-1 — M — H17/H22 cu p=1 nu sunt declarate în preînregistrare
- A4 de pe main prevede A4-2 pentru H17 și A4-3 pentru H22 (research/prereg/quant-r1-signal-discovery-prereg.A4.md:246-247) și cere raportarea descriptivă H17 pe toate ferestrele (:227). După A4 nu mai există amendamente R1 (:4). În A4, doar H8 și H15 au p=1 până la colectare (:35).
- Jobul marchează 6 din cele 25 de id-uri A4 ca NOT_IMPLEMENTED, cu p=1, și finalizează catalogul numai cu A4-1 + A4-4: research/r1_signal/constants.py:250-252, catalog.py:50-53, catalog_signals.py:464-471,498-501.
- Abaterea este declarată de COORDINATOR și aprobată de QUANT, dar numai în afara preînregistrării. Este conservatoare: cele 6 id-uri rămân în familii, iar catalogul păstrează 10 familii. Nu afectează W0. Înainte de FINAL este necesară o decizie explicită, datată, a OWNER-ului, înregistrată ca abatere, fără a rescrie A4.

### Minore
- **m-1 — Acceptance își verifică propria extragere A4.** research/r1_signal/acceptance.py:113 importă stage1_pvalues, iar :153 apelează același CAT.catalog_block ca producătorul (catalog_signals.py:510-513). QUANT spune că recalcularea este independentă față de catalog_block; codul arată că și această funcție este comună. Mutantul O5 (p × 0,5) a produs familyP H21 = 0,3 în loc de 0,6, iar catalogSeparate a rămas True. La fel când extragerea a returnat toate p = 1. Este **m**, nu M: extragerea actuală este corectă (catalog_signals.py:474-481), valorile p rămân publicate, W0 nu publică rezultate A4, iar post-verificarea poate recalcula independent. De corectat înainte de FINAL.
- **m-2 — BH final al celor 104 nu este recalculat de acceptance.** acceptance.py:81-91 verifică doar m, q și tipul rulării. Un document construit cu valori finale fabricate (p=0,5, q=0,000001, bhPass=True) trece de _bh_ok. Calculul producătorului este corect. W0 nu publică q.
- **m-3 — Cenzura consumată de catalog nu are test direct.** catalog_signals.py:386 elimină ținta care iese din fereastră. Mutantul O3, care șterge acest filtru, supraviețuiește testelor CatalogTests, CatalogBoundaryTests și CatalogFinalTests; testul meu îl omoară. Filtrul actual este corect, iar granița OOS rămâne protejată de loader și de Panel.target.
- **m-4 — Intrări S1: agregarea ticurilor precede filtrul OOS.** research/r1_signal_aggregates.py:129-141 → research/mxm_wave2_custody_eval.py:2147-2163 decodează și agreghează toate ticurile, fără filtrare temporală; același fișier este dat și instrumentului de paritate. Spec 2.1.1 cere citirea timestamp-ului înaintea valorilor și pentru înregistrările binare. Loaderul elimină apoi barele OOS. Sursele S1 sunt fixate și declarate Dev, deci nu am dovadă că s-a citit OOS. Pentru S1, oos_rows_dropped_at_load numără bare, nu ticuri.
- **m-5 — Leak guard nu este uniform.** Cheile noi din agregat și celulele cu n=1 sunt respinse cu exit 16. În SINTETIC, validate + guard_document au acceptat: (a) un bloc de catalog OK din care lipsea nTimestamps, cu icMean prezent; (b) o configurație ne-OK cu valori în controls, exceptate prin leak_guard.py:134-141; (c) un număr egal cu un timestamp epoch în secunde într-un câmp numeric; (d) comision publicat în costCells, respins ulterior de acceptance pendingNeverUnknown cu exit 5; (e) chei noi imbricate în receipt.inputs, inclusiv commission, leverageId, margin, deoarece guard_receipt (leak_guard.py:471-478) verifică doar cheile de nivel superior. Receipt-ul curent este construit din metadate fixe (r1_signal_aggregates.py:202-212, pipeline.py:82-93), deci nu am găsit o scurgere în producția curentă.
- **m-6 — Q interim.** A3 quant-r1-signal-discovery-prereg.A3.md:22 spune că q-ul rapoartelor intermediare se calculează cu p=1 pentru id-urile neevaluate. engine.py:1008-1017 nu publică niciun q interim. Este mai restrictiv și nu favorizează nicio ipoteză.
- **m-7 — Revizia nu este legată în check-tree.** r1_signal_aggregates.py:255-256 verifică doar formatul revision.txt, nu egalitatea cu provenance.gitHeadCommit. Al doilea control al arborelui nu primește valorile sigilate interzise (:242-244); primul control le primește la evaluare.
- **m-8 — Unicitatea W0.** Workflow-ul respinge doar rerularea aceluiași run (github.run_attempt == 1, .github/workflows/mxm-custody-evaluation-and-research.yml:547). Un al doilea dispatch nou W0 nu este blocat tehnic. Unicitatea trebuie verificată operațional înainte și după.
- **m-9 — Numărătoarea criteriilor.** Cele „16 criterii” sunt criteriile de bază (acceptance.py:1, leak_guard.py:99-102). La head există **23**: 16 de bază + 3 A1 + 2 A2/A3 + catalogSeparate + targetCoverageDeclared. Unele coduri de ieșire sunt 4 și 5 (acceptance.py:256-268).

### Informative
- **I-1 — .US.** targetCoverage și sessionLimitedH sunt descriptive (engine.py:217-241). IC-urile agregate și cellRecords nu poartă propria etichetă. Rezerva QUANT se confirmă. Universul are 9 simboluri .US, deși raportul COORDINATOR menționează 10 acțiuni .US.
- **I-2 — Documentație veche.** Docstring-ul catalog.py:9-10 spune că sunt necesare toate cele patru valuri A4; codul nu mai cere asta.
- **I-3 — H16.** Cele 9 id-uri H16 rămân la p=1 până la un cost autentic verificat (engine.py:1057-1065), conform dependenței din A3. H8 și H15 rămân PENDING_BROKER_COLLECTION.

## 2. Sha-uri și fidelitate la preînregistrare

Rapoartele furnizate au sha256 identic cu cel declarat:
- delta be3225a1d3acc58dc9c23cf94c5f112b9e6d5385e86a537889f3b1f209269a34;
- matrice ec661899c7f5bee17634a9bec429aa94a0e735e09d8d79ff2d86abf3d56d543d;
- jsonl 1c032d21268a9a8929a7e4434ca63b1783cdb578ece5ccdfcf0687d7d6e95b34;
- spec 5111a05bf271e2b1718ea2976b598e9dd0a6f0170704f31aff72e5c501a1409e;
- re-review QUANT f19a558ac08640c26a6166c90dad5dc868d6ec40679ff860f0abdb144470f9db.

**12/12 pinuri** coincid cu fișierele de pe head și cu main: preînregistrarea de bază + A1–A4, configurarea de bază + A1–A4, SCHEMA și manifestul r0_r1_prereg_manifest.json. prereg.check a trecut. A4.md: aa661a91ebd012a29a2431e5845bcd0c400de295a5ae1e34c250bc7694fd5168. Jurnalul de mutații are 116 rânduri v2, toate KILLED, iar hash-urile codului și testelor din toate rândurile corespund head-ului.

- **BH 104:** engine.py:1000-1017 construiește o singură listă din K.FINAL_IDS; valorile lipsă intră cu p=1. stats.py:105-115 folosește lungimea întregii liste. Doar rularea FINAL calculează BH; orice val separat este INTERIM, cu m=104, fără q și fără bhPass. Valurile: 60 / 16 / 22 / 6. q=0,10 în constants.py:53,194,248; B=5000, seed=20261231, placebo 200.
- **A4:** 25 de id-uri, 10 familii, intersecție goală cu cele 104. catalog.py:56-100: Simes → BH între familii → BH în familiile admise → BH pe CONF pentru supraviețuitorii necontaminați. DISJ pentru familiile contaminate; H20 și H21 merg pe DISC → CONF. Embargo 48 h (constants.py:255-259).
- Singura abatere materială găsită este M-1; abaterea restrictivă este m-6.

## 3. Anterioritate

- #1315 integrat la 2027-01-01 00:22:14 EET, commit cc332406cfce49d0bf251251591b62f563e69d.
- #1320 integrat la 2027-01-01 03:34:31 EET, commit 94c166dff4510fbd936783138737fdd32278c974. Ambele sunt strămoși ai lui main și ai head-ului #1316.
- Am citit metadatele tuturor celor 36 de run-uri ale workflow-ului de custodie (2026-12-19 19:45 EET → 2027-01-01 07:27 EET) și numele artefactelor lor. Toate sunt workflow_dispatch pe main. Niciun artefact R1. Singurele două run-uri recente sunt R0: 53073496397 (2027-01-01 04:06 EET, eșuat) și 53094501920 (07:27 EET, succes). Cele 32 de run-uri de pe ramura PR sunt verificări pull_request.
- **Nu există indiciu al unei rulări R1 reale înainte de preînregistrare sau A4.**

## 4. OOS și cenzură

- constants.py:11: limita 1759276800000 = 2025-10-01T00:00:00Z. Planul respinge alte ferestre și run-ul OOS 50521069681 (pins.py:36-53; workflow :400-405).
- Loader: loader.py:49-54 elimină timestamp-ul ≥ limită înainte de a citi valorile; :74-79 a doua trecere dă exit 13 dacă a rămas o bară OOS sau o bară care se închide după limită.
- Ultima bară admisă se deschide la 2025-09-30T23:00:00Z și se închide la 2025-10-01T00:00:00Z. Ca țintă, ieșirea trebuie să se închidă strict înainte de limită (engine.py:135-152), conform spec 2.1.5. Țintele lipsă nu sunt completate.
- Cenzura disjunctă W0: h9.py:25-43; catalog: catalog.py:38-47, catalog_signals.py:375-396.
- **SINTETIC:** bara exactă de la limită a fost eliminată; o bară reținută artificial acolo a dat exit 13. Ținta care se închide cu o oră înainte este validă; cea care se închide exact la limită este MISSING_OOS_BOUNDARY.
- **O4, fereastră +1 bară:** loaderul acceptă și bara de deschidere de la limită. Rularea a detectat mutația, dar prin eroare de parsare a valorii santinelă, nu prin aserțiune. Chiar cu acest mutant, a doua trecere oprește bara (loader.py:76-79).
- Rezervă: agregarea ticurilor S1, m-4.


## 5. Leak guard, sigilare și monetizare

SINTETIC, pe un document A2-3 generat prin pipeline:
- Cheie nouă la nivel superior și leverageId nou într-o celulă de cost: MXM_R1_LEAK_UNKNOWN_KEY, exit 16.
- Celulă cu n=1, celulă fără n, bloc de catalog cu nTimestamps=1: MXM_R1_LEAK_SUPPRESSION, exit 16.
- Timestamp epoch în milisecunde: exit 16. Excepțiile acceptate sunt în m-5.
- **Diferențial pe termeni sigilați:** am rulat CLI.main evaluate de trei ori, cu aceleași bare și fără termeni, apoi cu două seturi diferite de comisioane, swap, leverageId, marjă și identificatori. Agregatele și receipt-urile au fost identice după excluderea hash-ului jurnalului de expunere. Nicio valoare sigilată nu a apărut. Un termen interzis care coincide cu un text publicat a dat exit 16 și niciun fișier public. Termeni JSON malformați: exit 20 și niciun fișier public.
- **Diagnostice:** excepție generică, R1Error și SystemExit, fiecare cu o valoare secretă sintetică: stdout, stderr și diagnosticul au conținut numai coduri și numele clasei excepției.
- **Monetizare:** planul fixează economicQualification=False (pins.py:18-21). catalog_signals.py:537 dă NET monetizabil = null; catalog.py:89-96 produce atunci SURVIVOR_STAGE2_IC_PASS_MONETIZATION_PENDING. netBps este PARTIAL, cu lipsă commission, swap, eurConversion (constants.py:160-161); altă etichetă este respinsă (leak_guard.py:311-314). Nu există câmp de verdict economic în schema publică. Un netBps parțial poate fi pozitiv numeric, dar rămâne etichetat. **Economic: NEDEMONSTRAT.**

## 6. Acceptance

20 din 23 de criterii au fost perturbate negativ pe documentul SINTETIC și fiecare a devenit false; ieșirea a fost nenulă. Cele trei criterii A1 nu au putut fi exercitate pe acel document, deoarece A2-3 nu conține H9; le-am citit în acceptance.py:271-291 și nu sunt constante True. Criteriile nu sunt vacue, dar unele verifică numai coerența documentului, nu recalculează statistica (m-1, m-2). gitHeadRecorded verifică doar formatul.

## 7. Mutanți (SINTETIC)

Fiecare mutant a rulat pe o copie separată, cu python -B; testele de bază au trecut înainte de mutație.

| Id | Mutație | Testele autorului | Test propriu |
|---|---|---|---|
| M6 (autor) | > în loc de >= la limita OOS | KILLED, test_oos_boundary_exact | — |
| MC2 (autor) | id-urile A4 intră în BH-ul celor 104 | KILLED, test_catalog_never_in_104 | — |
| MC3 (autor) | omite BH între familii | KILLED, test_catalog_hierarchy | — |
| MQ7 (autor) | monetizare PENDING raportată FAIL | KILLED, test_monetization_pending_never_pass_fail | — |
| O1 (propriu) | BH consumă m=60, dar publică în continuare m=104 (engine.py:1007) | KILLED | KILLED |
| O2 (propriu) | admiterea familiei după BH pe id-uri, nu după Simes → BH între familii (catalog.py:66) | KILLED | KILLED |
| O3 (propriu) | elimină filtrul de cenzură din rândurile catalogului (catalog_signals.py:386) | **SUPRAVIEȚUIEȘTE** în testele rulate | KILLED |
| O4 (propriu) | fereastră OOS +1 bară (loader.py:52) | detectat prin eroare | detectat prin eroare |
| O5 (propriu) | extragerea comună stage1 înmulțește p cu 0,5 (catalog_signals.py:480) | **SUPRAVIEȚUIEȘTE**; acceptance rămâne adevărat | KILLED |

O1 scalează q-urile cu 60/104; plafonarea la 1 face ca rezultatul să fie aproximativ cel al unei familii mai mici, dar schimbă q-urile mici, pe care testul le verifică.

## 8. Zone interzise și regula m-3

- 38 de fișiere față de bază: numai .github/workflows/mxm-custody-evaluation-and-research.yml și .github/workflows/verify.yml sunt modificate; restul sunt adăugiri.
- docs/OWNER_SPEC.md blob 2306b83383c559279b079d126e54dcf8478a2020 și research/guard.py blob b54b394cf395c9376aa2b0cc1b0759316928a435: identice pe bază, main și head.
- mxm-r3-custody-v1 rămâne la .github/workflows/mxm-custody-evaluation-and-research.yml:549; actor OWNER și run_attempt == 1 la :547. Pinurile se verifică înainte de decriptare (r1_signal_aggregates.py:100-118). Evaluarea rămâne fără rețea (workflow:615). Ieșirea validă se încarcă numai la success() (workflow:905-906).
- **Regula m-3, citabil:** nicio modificare headSources. Pinul research/exp_warmup_prefix_off_source_pin.json este identic între bază și head (fb79442f9a); diferă de main doar pentru că main a avansat. research/expq1_diff_lint_allowlist_audit.json identic pe toate trei (bad700c156). REGISTERED_PYTHON_STUDY_ALLOWLIST (workflow:630-638) este neschimbată.
- **Liste extinse, de citat:** ALLOWED_PROFILES adaugă "r1_signal_aggregates" la .github/workflows/mxm-custody-evaluation-and-research.yml:231; același profil apare în opțiunile de intrare la :33. research/r1_signal/wave2_bridge.py:12-15 adaugă la rulare profilul R1 în WARMUP_PREFIX_PROFILES, numai în procesul de pregătire, fără a modifica modulul fixat. Aceste extensii sunt restrânse la noul profil și nu slăbesc profilurile existente.

## 9. Inspecție post-run W0

**STOP la orice abatere:** nu folosi rezultatele, nu porni alt val și nu rerula W0; păstrează artefactul și raportează către MXM COORDINATOR. Dacă există mxm-r1-signal-aggregates-FAILED-DIAGNOSTIC, este STOP; diagnosticul trebuie să conțină doar coduri MXM_R1_* și evaluateStatus.

Script read-only, executabil pe artefact:
/workspace/mxm-audit-pr1316-79638bfe-evidence/post_w0_inspect.py
sha256 110d2a95947cbc5d8836bee97b51d4dd8c69f66b1202abadce7b8602526df3a9.
Nu folosi check-tree pe singura copie a artefactului: la eroare șterge directorul (r1_signal_aggregates.py:279-281).

~~~bash
R=mariancradulescu/mxm-quant-cloud
RUN=<id-ul run-ului W0>
EXP=<commitul merge de pe main pe care s-a lansat W0>
REPO=<checkout read-only al commitului EXP>
A=$(mktemp -d)

# 1. Identitate și revizie
gh api "repos/$R/actions/runs/$RUN" --jq '[.head_sha,.head_branch,.event,.run_attempt,.conclusion,.actor.login] | @tsv'
gh api "repos/$R/actions/runs/$RUN/jobs" --jq '.jobs[] | [.name,.conclusion] | @tsv'
gh api "repos/$R/actions/runs/$RUN/artifacts" --jq '.artifacts[] | [.id,.name,.expired,.digest] | @tsv'
git -C "$REPO" rev-parse HEAD

# 2. Artefacte și SHA256SUMS
gh run download "$RUN" -R "$R" -n mxm-r1-signal-aggregates -D "$A" &&
(cd "$A" && find . \( -type f -o -type l \) | sort && sha256sum -c SHA256SUMS) &&
python3 -B /workspace/mxm-audit-pr1316-79638bfe-evidence/post_w0_inspect.py "$A" "$REPO" "$EXP" || echo STOP

# 3. Leak grep extins: orice potrivire trebuie explicată de excepțiile de mai jos, altfel STOP
grep -RaniE '"(bars|ticks|rows|series|timeline|timestamps?|open_?ms|close_?ms|time|ts|bid|ask|prices?|[a-z_]*price[a-z_]*|returns|signals|icSeries|pairs|trades|leverage[a-z_]*|margin[a-z_]*|marja|ctid|login|account[a-z_]*)"[[:space:]]*:' "$A"
grep -RanioE 'commission|swap|leverage|levier|margin|comision' "$A" | awk -F: '{print tolower($NF)}' | sort | uniq -c
grep -RanE '[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}' "$A"
grep -RanE '"(CONFIRMED|DEMONSTRATED|PROFITABLE|SURVIVOR_STAGE2_PASS|KILL)"' "$A"
~~~

Condiții, în ordine:
1. **Identitate:** head_sha = EXP, head_branch=main, event=workflow_dispatch, run_attempt=1, actor mariancradulescu, concluzie success; jobul evaluate = success. Verifică pe lista run-urilor de custodie că este primul și singurul W0. git -C "$REPO" rev-parse HEAD = EXP. revision.txt, provenance.gitHeadCommit și receipt.codeVersion.gitHeadCommit = EXP. Digest cod 99d554c716f1899fae685aff6a14e0cdea59cc0374c612e1595d884b698f489b. Dacă digestul diferă, codul rulat nu este cel auditat → STOP.
2. **Artefacte:** exact un artefact valid mxm-r1-signal-aggregates și niciun FAILED-DIAGNOSTIC. Exact 4 fișiere: revision.txt, SHA256SUMS, public/r1_signal_aggregates.json, public/r1_receipt.json. sha256sum -c = 3 × OK. Pinurile de prereg includ A4; intrările sunt exact cele 10 run-uri fixate.
3. **Leak grep:** primul, al treilea și al patrulea grep trebuie să nu returneze nimic. Al doilea poate găsi numai nume de câmpuri cunoscute: commissionBps, swapSignedBps, commissionStatus, swapStatus și netMissingComponents. Valorile trebuie să fie null, cu status PENDING_BROKER_COLLECTION. Scriptul verifică recursiv și receipt-ul și agregatele cu n mic.
4. **m=104:** bh = {"m":104,"q":0.10,"runKind":"INTERIM","final":false,"wavesEvaluated":["W0"]}. 104 id-uri unice; 60 W0 evaluate; celelalte 44 NOT_EVALUATED_IN_RUN cu p=1. Toate qBh=null, bhPass=false.
5. **A4 separat:** catalog.layer=A4_CATALOG_SEPARATE, 25 id-uri, q=0,10, fără intersecție cu cele 104; final=false, fără family p/q, fără admitted, fără stage2 și fără outcome. Cele 6 id-uri H17/H22 sunt NOT_IMPLEMENTED, p=1; celelalte 19 sunt neevaluate.
6. **oos=0:** counters.oos_rows_seen și receipt.oos_rows_seen = 0; s5_targets_evaluated = 0 în ambele; fereastra 2024-10-01 → 2025-10-01, untilExclusive=true; run-ul 50521069681 absent. oos_rows_dropped_at_load poate fi > 0: sunt rânduri eliminate.
7. **Acceptance:** cele 16 criterii de bază true **și** toate cele 23 din codul actual true; acceptance.pass și receipt.acceptancePass = true.
8. **.US și ferestre:** pentru fiecare dintre cele 9 simboluri .US și fiecare H4/H8/D1, targetsOk < 0,5 × gridTimes trebuie să corespundă includerii în sessionLimitedH. Scriptul tipărește numărul acestor ferestre din 27 și numărul de IC publicate pe fiecare. Sunt așteptate 10 fold-uri lunare (2024-12…2025-09) pentru fiecare id de bază W0 și 2 ferestre H9 (DISJ 4 luni, overlap 8 luni). În raportul de interpretare, IC-urile care pot include aceste simboluri se marchează manual ca afectate de acoperire redusă; dacă un marcaj din artefact lipsește → STOP.
9. **Economie:** fiecare monetizable are netScope=PARTIAL, componente lipsă commission, swap, eurConversion; netEur null. Nicio afirmație de profit, confirmare economică sau candidat de portofoliu, nici în artefact, nici în raportul care îl rezumă. Statutul rămâne **NEDEMONSTRAT**.

Scriptul a fost rulat pe un artefact SINTETIC A2-3: a trecut de verificările de fișiere, identitate și leak și s-a oprit, corect, la metadatele BH, pentru că valul nu era W0. O cheie adăugată în receipt a produs STOP.

## 10. Ce NU am verificat (A8)

- Nicio dată reală, nicio decriptare, niciun dispatch. Nu am verificat conținutul ticurilor S1 reale, deci nu știu dacă ele conțin ticuri ≥ 2025-10-01.
- Nu am finalizat local E2E complet pe 38 de simboluri: am oprit rularea W0 sintetică după aproximativ un minut, deoarece autorul raportează o durată de aproximativ 10 minute. E2E este confirmat numai prin CI. Nu am rulat bootstrap-ul de producție B=5000.
- Nu am reprodus toți cei 116 mutanți, ci 4 ai autorului plus 5 proprii. Pentru O3 și O5 nu am rulat întreaga suită.
- Nu am reverificat linie cu linie fiecare formulă de semnal din cele 104 și din A4 față de preînregistrare și nici paritatea cu Mxm.Core.
- Anterioritatea se bazează pe metadatele și numele artefactelor Actions încă disponibile; run-urile sau artefactele șterse și execuțiile locale nu pot fi excluse.
- Nu am verificat setările curente ale mediului GitHub mxm-r3-custody-v1.
- Scriptul post-run nu a fost rulat pe un artefact W0 complet.

## 11. Curățenie

Mutanții au rulat pe copii temporare, eliminate. Clona /workspace/mxm-audit-pr1316-79638bfe se șterge după scrierea raportului. Martorii sintetici și scriptul post-run rămân în /workspace/mxm-audit-pr1316-79638bfe-evidence/ (< 1 MB). Nicio modificare în depozitul executiv, niciun comentariu, merge sau dispatch.
