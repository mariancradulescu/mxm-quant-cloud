# AUDIT INTERN PR #1326 @e57f5ce9 — m-14 (D3b leverageId brut) — MXM AUDITOR INDEPENDENT (TRUTH MODE, READ-ONLY)

Data: 01.01.2027, 13:36–14:08 EET. Repo public: mariancradulescu/mxm-quant-cloud. PR #1326 este DRAFT, OPEN, nemergiat.
- Head e57f5ce96b617133883a12ebed31e81f857a5c2d, bază main 7974dbd0b8cb3378ec9871cda999c16576ed17a6.
- CI 53127742211 = success (CI SUCCESS ≠ demonstrație economică).
- Cerere: COORDINATOR (ask-d2xtda), pe baza deciziei DIRECTOR (1) de la 12:19.

Metodă:
- Clonă shallow /workspace/mxm-audit-pr1326-e57f5ce9 (git init + fetch --depth=1 --no-tags, fără --deepen).
- Suite și mutanți pe copii git-archive.
- Pentru expunere: doar gh GET, adică metadate și listări de artefacte și arbori de branch-uri. Am descărcat NUMAI artefacte fără fișiere sigilate; niciun fișier .sealed nu a fost citit sau decriptat.
- ZERO scrieri pe GitHub, ZERO dispatch, ZERO decriptare, ZERO LIVE/DEMO/Cloud.
- Lock absent la 13:36 și la 14:05.

## 0. Verdict
- **DIFF-SAFE: DA.**
  - Diff-ul are 6 fișiere, +363/−11, numai în research/ (2 module, 2 teste, 2 fișiere de mutanți).
  - Nu atinge workflow-uri, guard, headSources, allowlist-ul m-3, OWNER_SPEC sau src/.
  - Pe cod, ID-ul brut nu mai ajunge în publicul D3b și nici în D3c.
- **SYSTEM-CORRECT: NU (parțial).**
  - Inventarul expunerii pe care se sprijină decizia DIRECTOR (1) este **incomplet**: 7 artefacte publice suplimentare conțin leverageId brut (M-1).
  - Trei module dormante ar emite din nou ID-ul brut în clar dacă ar fi rulate (m-2).
  - m-14 este închis pentru D3b/D3c, dar nu la nivel de sistem.
- **Economic:** nu se aplică (schimbare de publicare/confidențialitate).
- **Recomandare: APPROVE WITH RESERVATIONS** pentru codul PR-ului. Constatările M-1 și m-2 nu țin de codul din diff, ci de inventar și de alte lane-uri.
- **Merge: GO.** Condițiile sunt în §9.
- **Următoarea rulare D3b: GO CONDIȚIONAT** de condițiile C2–C4 din §9.

## 1. m-14 pe cod (cerințele 1–3)
- **D3b** (mxm_public_contract_terms.py):
  - leverage_ordinal_map (:360-375) construiește ordinalul după min symbolId al grupului;
  - build_public_terms (:433-438) face înlocuirea DUPĂ maparea statusurilor pe ID-urile brute (failed_lids :381, M14-06 KILLED);
  - validatorul _check_leverage_ordinals (:327-334), apelat la :323, impune ca valorile distincte să fie exact {1..k}.
  - dynamicLeverageCaptureErrors (care conține ID-ul brut, produs la mxm_wave2_readonly_collect.py:562) nu este publicat; se folosește doar la :381.
  - Logul D3b este doar enum (wave2:619), iar public_contract_terms.py:766 tipărește doar numărul de fișiere.
- **D3c** (mxm_universe_collect.py:612-631): aceeași ordonare după min symbolId, cu fallback pe cheia rândului. Validatorul de la #1317 rămâne.
- **Căi indirecte:**
  - Nu există hash sau fingerprint al ID-ului brut în public.
  - plainSha256 din manifest acoperă payload-ul mare sigilat, care are entropie mare (vezi addendum #1317 §3).
  - Hash-urile „forbidden” sunt sărate și stau doar în $RUNNER_TEMP.
  - Ordinalul nu mai derivă din ordinea ID-urilor brute: M12-5 este KILLED în D3b și în D3c.
  - k (numărul de profiluri) era deja public în D3c, prin referencedLeverageIdCount.
  - Partiția simbolurilor pe profiluri rămâne vizibilă; vezi §6.
- **Determinism și stabilitate:**
  - Ordinalul este o funcție pură de {(symbolId, rawId)}.
  - Testele autorului acoperă ordinea de inserare inversată și ID-urile brute cu magnitudinea inversată.
  - Între rulări nu este comparabil, prin design.
- **Cazuri-limită:**
  - Egalități de min symbolId între grupuri sunt imposibile, pentru că un simbol are un singur leverageId, iar duplicatele sunt refuzate de m-6.
  - Grupuri goale nu există, pentru că grupurile se construiesc din rânduri.
  - Un symbolId non-int primește cheia inf; mai multe grupuri cu cheia inf se ordonează după ordinea de inserare. Cazul este neatins practic (I-3).
  - D3b și D3c numerotează independent: ordinalele nu sunt comparabile între lane-uri și nu permit reconstrucția ID-ului brut.
- **Reconstrucția ID-ului brut din ordinal:** nu este posibilă din publicul nou.
  - **ATENȚIE (I-2):** run-ul D3c etichetat 53126373191 (artefact 18396388401, creat 01.01.2027 12:34 EET pe 7974dbd0, expiră 01.04.2027) a fost produs cu codul #1317, care ordona crescător după ID-ul brut.
  - Cum mulțimea celor 27 de ID-uri brute este deja publică (§5), ordinalele din acel artefact se pot mapa pe ID-uri brute. Este o expunere derivată care trebuie adăugată în inventar.
  - Logul acelui run: 0 apariții de leverageId urmat de cifre.
- **Validatorul față de ID-uri brute (cerința 3):**
  - {7, 11, 13} este respins (LEVERAGE_ID_NOT_PER_RUN_ORDINAL), demonstrat de testele O2 ale autorului și de mutanții M14-04/O2-2 KILLED.
  - **ID-uri brute care sunt exact 1..k: nedetectabile** de un validator care vede doar publicul, prin construcție. Cu ordonarea după min symbolId, publicarea lor directă ar trece validatorul, dar ar diferi de ordinalul corect.
  - Singura detecție posibilă este o verificare în run, înainte de sigilare: fiecare ordinal public trebuie să fie egal cu maparea recalculată din plaintext (I-1).
  - Risc practic neglijabil: toate cele 27 de ID-uri brute observate public sunt ≥1001.

## 2. Teste și mutanți (cerința 4)
- **Suite:**
  - test_mxm_public_contract_terms: **74 OK**;
  - test_mxm_universe_collect: **130 OK**;
  - test_mxm_universe_e2e_synthetic: **3 OK**.
- **Suita completă D3b** (research/mutation/d3b/run_mutants.py, nerulată de autor): **103/109 KILLED**.
  - Cei 7 țintiți (M14-01..06 și M12-5 D3b) sunt toți KILLED.
  - Supraviețuitorii sunt doar cei preexistenți: DL-11, AU-m1b, I9-01..03, plus DL-10 NOT_APPLIED. I9-01..03 sunt prinși de universe_collect, conform #1317.
  - Niciun supraviețuitor nou.
- **Mutanții D3c ai autorului**, reproduși: O2-1, O2-2, O2-3 și M12-5 D3c, toți KILLED.
- **Mutanți proprii (6):**
  | Mutant | Descriere | Rezultat |
  |---|---|---|
  | P2 | D3b max symbolId în loc de min | KILLED |
  | P4 | D3b ordinal = raw mod k + 1 | KILLED |
  | P6 | D3c max symbolId în loc de min | KILLED |
  | P8 | D3b ordine descrescătoare | KILLED |
  | P1 | D3b verificarea de tip din _check_leverage_ordinals eliminată | SURVIVED, **echivalent**: _check_scalar INT de la :282 respinge float-urile înainte |
  | P7 | D3c fallback symbolId din cheia rândului ignorat | SURVIVED, **echivalent**: rândurile capturate au mereu symbolId int, iar by_id se construiește după r["symbolId"] |

## 3. Consumatori din aval (cerința 5)
- Documentul public D3b (public_contract_terms.json / schema v1) este citit numai de producător (mxm_wave2_readonly_collect.py, mxm_public_contract_terms.py).
- Pe main nu există niciun consumator care să depindă de valoarea brută publică.
- Celelalte apariții ale leverageId citesc ID-ul brut direct din răspunsul broker-ului, nu din publicul D3b, deci **nimic nu se rupe**:
  - Replay: src/Mxm.Replay/OwnerOfficialEur.cs:12;
  - research: economic_source.py:33, flow_net.py:53-58, intraday_net.py:71-73, neighbour_net.py:70-75, owner_eer1_source.py:234, owner_official_eur_source.py:266/449, portfolio_economic_source.py:116/189, sequence_portfolio_source.py:74/129, owner_contract_schedule_inventory.py:21 (doar numele câmpului în acoperire), owner_universe_dated_source.py:28, owner_adaptive_contract_enrichment.py:37.
- Core și Cloud: 0 apariții.

### m-2 — lane-uri dormante care ar emite din nou ID-ul brut în clar
- owner_universe_dated_source.py:28/123/178: scrie PUBLIC/observations.json cu Fields.leverageId.
- owner_adaptive_contract_enrichment.py:37/88: scrie ranked-inventory.json cu LeverageId.
- owner_official_eur_source.py:660: scrie universe-evidence-matrix.json.
Pe main niciun workflow nu mai invocă aceste module (grep în .github/workflows: 0). Calea este deci latentă, dar neînchisă. Remediu: sigilare, ordinal sau un guard de refuz înainte de orice redispatch, ori o regulă de lint „leverageId brut interzis în fișiere publice”.

## 4. CI 53127742211 (cerința 9) ✓
- Job-ul verify este success. Pașii non-success sunt doar 3, toți skipped și irelevanți pentru acest diff: „Recover original SQP1 ciphertext…”, „Verify original source hash…”, „Preserve original bound ciphertext…”.
- r1_e2e_synthetic ×3: success.
- Celelalte joburi sunt skipped: sunt joburi doar de dispatch, pe alte lane-uri.

## 5. Expunerea deja publicată (cerința 6) — **M-1: inventarul mc97 este incomplet**
- Metodă: am listat toate cele 28 763 de artefacte ale repo-ului (toate neexpirate). Pentru fiecare dintre cele 1054 de nume candidate am descărcat cea mai recentă instanță, cu condiția să fie ≤3 MB, fără fișiere .sealed și să nu facă parte din familiile replay/cli/protected/custody/recipient. Am căutat regex `leverage_?id` urmat de cifre. Arborii celor 489 de branch-uri evidence/* au fost listați prin API.
- Inventarul autorului (18128841508, 14994706621, plus branch-urile E-small-021/-001) este confirmat, dar **lipsesc 7 artefacte publice neexpirate cu leverageId brut**:
  | Artefact | Nume | Fișier (apariții / distincte) | Creat → expiră (EET) |
  |---|---|---|---|
  | 15282365392 | adaptive-contract-enrichment-public (branch owner-adaptive-contract-enrichment-20261128) | ranked-inventory.json + next-evidence-batch.json (5373 / 27, 1001…53614) | 28.11.2026 23:27 → 26.02.2027 23:26 |
  | 15281676876 | adaptive-contract-enrichment-public (main) | idem | 28.11 → 26.02.2027 |
  | 15283264884 | evidence-feasibility-public | ranked-inventory.json (5343 / 27) | 29.11 00:39 → 27.02.2027 |
  | 15313839677 | evidence-spread-review-public | ranked-inventory.json (5343 / 27) | 29.11 16:09 → 27.02.2027 |
  | 14991111687 | owner-eur-chronological-coverage-updated | integrated-coverage-matrix.json (5343 / 27) | 25.11 06:13 → 23.02.2027 |
  | 14961998593 | official-eur-coverage-matrix | universe-evidence-matrix.json (5343 / 27) | 24.11 22:37 → 22.02.2027 |
  | 16499273770 | universe-dated-source-receipt | observations.json (12 / 5, 53588…53592) | 11.12 10:09 → 11.03.2027 |
- Plus expunerea derivată I-2: 18396388401, ordinal ascendent pe ID brut, mapabil.
- Fals pozitiv exclus: 16493246126 dated-contract-schedule-inventory, unde 5343 este un număr de acoperire, nu un ID.
- **Consecință:** maparea completă simbol → leverageId brut (~5343 de simboluri, 27 de profiluri) este deja publică, în mai multe copii. m-12/m-14 protejează doar publicările viitoare. Amprenta grupului de cont pentru contul actual este deja expusă retroactiv.
- Branch-uri de evidență: prin potrivire pe prefix de ID de artefact și pe nume+mărime de fișier am găsit doar copiile cunoscute (E-small-021: 18128841508; E-small-001: 14994706621). Celelalte 7 nu au copii identificate.
- **Măsură recomandată** (decizie DIRECTOR/OWNER; nu am șters nimic):
  1. Decizia DIRECTOR (1) trebuie **reluată**, pentru că s-a bazat pe o listă de 2 artefacte în loc de 9 (+1 derivat).
  2. Opțiunea minimă este ștergerea artefactelor de workflow cu ID brut: cele 9 directe, plus 18396388401 dacă ordinalul ascendent este considerat expunere. Toate expiră oricum între 22.02 și 01.04.2027, așa că ștergerea doar scurtează expunerea. Repo-ul este public, iar copiile pot fi deja preluate de terți, deci ștergerea nu anulează expunerea.
  3. Branch-urile de evidență E-small-021/-001: dacă trebuie păstrate pentru custodie, se mută într-un repo privat de custodie (de ex. mxm-custody-data), iar în repo-ul public se șterg ref-urile. Rescrierea istoriei nu este necesară, pentru că sunt branch-uri separate și nemergiate.
  4. Se acceptă explicit expunerea retroactivă ca risc rezidual, iar dacă profilul contului contează se evaluează schimbarea contului sau a grupului.

## 6. Regula #1308 și gruparea publică pe profil (cerința 7) — DECIZIE
Partiția simbolurilor pe profiluri de leverage (care simboluri au același ordinal) este o valoare **derivată dintr-un câmp specific grupului de cont**: retail și pro pot avea partiții diferite. Conform regulii #1308 („specifice contului, inclusiv ambigue, se sigilează”), **gruparea se sigilează**, cu excepția unei excepții DIRECTOR scrise și explicite. MC-97 a acceptat-o doar implicit.
Argumente pentru sigilare:
- nu există niciun consumator public al grupării (§3);
- valorile de leverage sunt oricum sigilate, deci gruparea publică are utilitate de cercetare aproape nulă;
- costul este zero: public rămâne doar k (numărătorile existente), iar leverageId devine null sau dispare din rândul public.
Observație: după M-1, expunerea retroactivă face ca beneficiul sigilării să fie doar pentru viitor (de exemplu dacă se schimbă contul sau grupul). Regula însă nu depinde de asta.
**Clasificare m-1:** nu blochează merge-ul, pentru că PR-ul reduce strict expunerea. Este condiție pentru următoarea rulare D3b/D3c: fie sigilarea grupării, fie o excepție DIRECTOR scrisă.

## 7. Zone interzise (cerința 8) ✓
Diff-ul nu atinge headSources și nici allowlist-ul m-3: grep pe +/- dă 0 apariții, iar nu există fișiere în .github/, guard*, OWNER_SPEC sau src/. Regula m-3 nu este activată.

## 8. Constatări
- **B:** niciuna.
- **M-1:** inventarul de expunere este incomplet; 7 artefacte publice cu ID brut (plus 1 derivat) lipsesc din mc97 și din corpul PR-ului (§5). Decizia DIRECTOR (1) trebuie reluată.
- **m-1:** gruparea pe profil cade sub #1308, deci se sigilează sau primește excepție scrisă (§6).
- **m-2:** lane-urile dormante owner_universe_dated_source.py:28/123/178, owner_adaptive_contract_enrichment.py:37/88 și owner_official_eur_source.py:660 emit ID-ul brut în public dacă sunt rerulate (§3).
- **I-1:** ID-uri brute egale cu 1..k sunt nedetectabile de validatorul public. Recomand o verificare pre-sigilare: ordinal public == maparea din plaintext.
- **I-2:** artefactul 18396388401 (D3c etichetat, ordinal ascendent #1317) este mapabil pe ID-uri brute; trebuie adăugat în inventar.
- **I-3:** egalitatea inf la symbolId non-int se rezolvă după ordinea de inserare; practic neatins.
- **I-4:** P1 și P7 sunt echivalenți. Supraviețuitorii D3b preexistenți (DL-11, AU-m1b, I9-01..03, DL-10 NOT_APPLIED) sunt neschimbați.

## 9. Condiții
- **Merge (GO):**
  - C1a. Corpul PR-ului și mc97 se corectează cu lista completă din §5. Este documentație, fără cod.
  - C1b. Main a avansat la cb3532b7 (#1324), cu fișiere disjuncte de PR, iar GitHub raportează MERGEABLE. Dacă protecția cere branch la zi, se face update și se obține CI verde.
- **Următoarea rulare D3b:**
  - C2. DIRECTOR reia decizia (1) asupra celor 9+1 artefacte și a branch-urilor E-small-021/-001 (§5).
  - C3. Decizia m-1 asupra grupării: sigilare, sau excepție scrisă.
  - C4. Inspecție post-run pe D3b, cu aceleași verificări ca lista B §12 (addendum #1317 §5) aplicate pe public_contract_terms.json:
    - leverageId ∈ {1..k}, contiguu;
    - 0 valori ≥1000 (`grep -oE '"leverageId": ?[0-9]{4,}'` = 0);
    - ordinalul corespunde ordinii după min symbolId, verificabilă din public: primul rând al fiecărui ordinal, sortat după symbolId, dă ordinalele 1, 2, … k;
    - 0 apariții de ID brut în log;
    - în artefact există doar fișierele permise.
  - C5 (recomandat, nu blocant). Guard sau lint pentru m-2 înainte de orice redispatch al lane-urilor dormante.

## 10. Ce NU am verificat
- Instanțele mai vechi ale aceluiași nume de artefact: am scanat doar cea mai recentă instanță per nume, cu excepția numelor cu ID brut, unde am listat toate instanțele.
- Artefactele >3 MB și familiile excluse (replay/net10/cli/protected/sealed/custody/recipient/observation-only/frozen-public-only/bayes/identity). O eventuală expunere în ele nu este exclusă.
- Fișierele comise pe cele 489 de branch-uri evidence/*: am comparat doar nume+mărime cu fișierele cu hit și prefixele de artefact, nu conținutul tuturor blob-urilor. Nici restul de ~1355 de branch-uri non-evidence.
- Conținutul public al artefactului 18396388401: conține fișiere sigilate, deci nu l-am descărcat. I-2 este o deducție din codul #1317 și din metadate.
- Maparea reală a ID-urilor pe retail/pro și orice aspect economic.
- git merge-tree local cu cb3532b7, pentru că o clonă shallow nu are bază de merge; am verificat disjuncția fișierelor și MERGEABLE.

## 11. BCA / curățenie
- BEFORE (13:36 EET): PR head e57f5ce9, main 7974dbd0, lock absent.
- CLONE: e57f5ce9, iar git status pe clonă este curat (0 linii, la început și la final).
- AFTER (14:05 EET): PR head e57f5ce9 (DRAFT, OPEN, MERGEABLE, nemergiat), lock absent. Main a avansat la cb3532b7 (#1324), fără acțiunea mea.
- ⇒ BEFORE = CLONE = AFTER pentru PR.
- Procesele mele s-au încheiat singure; nu am oprit niciun PID. Am șters clona, copiile /tmp/c1326/m*, /tmp/c1326/full și zip-urile descărcate. Am păstrat doar listările, log-urile și scripturile mici din /tmp/c1326.
