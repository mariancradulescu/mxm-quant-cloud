# ADDENDUM — DELTA AUDIT PR #1317: 5b3a66c9..f2ea3e70 — MXM AUDITOR INDEPENDENT (TRUTH MODE, READ-ONLY)

Data: 01.01.2027, 09:40–09:50 EET. Head f2ea3e70040903bdac78d56a072155b25179ee7a (DRAFT, OPEN, MERGEABLE, BEHIND). CI 53103940012 = success pe f2ea3e70 (CI SUCCESS ≠ demonstrație economică).
Raportul de bază: internal-audit-pr1317-5b3a66c9.md (sha256 143d63c3…bd15). Constatările confirmate acolo NU au fost refăcute.
Metodă: clonă shallow /workspace/mxm-audit-pr1317-f2ea3e70 (depth=1, fetch pe SHA-uri, fără --deepen), martori SINTETICI (FakeBroker al autorului), 6 mutanți rulați în paralel pe copii git-archive. ZERO push/merge/comentarii/dispatch/decriptare. Lock absent la 09:40 și 09:46 EET. Nu am atins build-ul dotnet (PID 3659771) care rula deja pe box.

## 0. Verdict
- **DIFF-SAFE: DA.** **SYSTEM-CORRECT: NEDEMONSTRAT** (încă nu există o rulare reală). **Recomandare: APPROVE WITH RESERVATIONS.** Nu există constatări M.
- **Merge: GO.** Condiție: update branch la main 318f5df3, dacă protecția o cere, plus CI verde pe starea mergiată.
- **Roster-compare: GO** după merge (lista A actualizată în §5).
- **D3c etichetat INCOMPLETE_ROSTER** (`capture_expected_margin=false`, `d3c_profile=standard`): **GO**. Condiția (a) din raportul de bază este îndeplinită prin m-12, iar (b) se aplică prin input-uri. Lista B actualizată (§5) se parcurge integral și orice abatere înseamnă STOP. Rezerva m-14 (D3b) NU blochează D3c, dar blochează orice rulare D3b nouă până la aliniere.

## 1. Sha și diff (cerința 1) ✓
- team/delta-pr1317-f2ea3e70.md: sha256 810b25689822d71a7542b420e6597d7ea29cf38d3bcbd960778affe699ea3691 ✓
- compare 5b3a66c9...f2ea3e70: ahead 8, behind 0. Singurul commit propriu neresultat din merge este 3152c9d60ebca788049b7afd7b6a973665b2a5aa (părinte b69ecfbd), care atinge numai research/mxm_universe_collect.py (+18/−4 efectiv) și research/test_mxm_universe_collect.py, în total +174/−4 ✓. Merge-urile sunt b69ecfbd (main cb3ee63e), 238677f1 (main 9d600193) și f2ea3e70 (main 44165397).
- Merge-uri curate:
  - `git diff 44165397 f2ea3e70` conține exact aceleași 24 de fișiere ale PR-ului. Nu există conținut „evil merge” în afara lor.
  - Cele două fișiere ale commit-ului propriu sunt identice între 3152c9d6 și f2ea3e70.
  - Din 5b3a66c9, pe fișierele PR-ului s-au schimbat doar verify.yml (+17, adică liniile venite din main) și cele 2 fișiere ale lui 3152c9d6.
- verify.yml: față de main 44165397, PR-ul adaugă exact +4 linii, adică 2 pași (roster_compare și e2e_synthetic) inserați după pasul universe_collect. Partea din main e păstrată integral, iar `uniq -d` pe numele pașilor nu găsește niciun pas duplicat ✓.
- main 318f5df3 (#1309) nu e integrat. Fișierele 44165397..318f5df3 (src/ C#, tests/Mxm.Checks, research/audit/pr1309, exp_warmup pin) sunt disjuncte de cele 24 ale PR-ului, iar GitHub raportează mergeable=MERGEABLE.
  - Limită: `git merge-tree` local nu a fost rulat, pentru că o clonă shallow nu are baza de merge. Echivalentul verificat este disjuncția fișierelor plus MERGEABLE.

## 2. m-12 — adversarial (cerința 2)
Cod: leverage_ordinal_map (mxm_universe_collect.py:612-619). _public_row (:651) suprascrie leverageId cu ordinalul. Validatorul (:1060-1062) aruncă LEVERAGE_ID_NOT_PER_RUN_ORDINAL dacă valorile publice distincte nu sunt exact 1..k.
- **Martor SINTETIC** (/tmp/c1317f/w12.py), rulat în modul complet și în modul etichetat:
  - bijecție raw↔ordinal și monotonie: DA, deci gruparea se păstrează;
  - două rulări identice produc public byte-identic, deci ordinalul e determinist;
  - **ID-uri brute deplasate +1 000 000**: public, summary și loguri **byte-identice**, deci ID-ul brut nu ajunge nicăieri în public, manifest/summary sau log;
  - numele fișierelor sunt fixe și nu conțin ID-uri.
- **Scurgere reziduală CONFIRMATĂ:** la ID-uri brute cu ordinea inversată, publicul diferă. Sortarea crescătoare scurge deci ordinea relativă a ID-urilor brute (log2(k!) biți). k scurge numărul de profiluri, iar partiția simbolurilor pe profiluri e vizibilă.
  - Evaluare: partiția și k sunt inerente utilității de grupare și ar rămâne la orice pseudonim. Ordinea ID-urilor brute reflectă cel mai probabil ordinea de creare a profilurilor la broker, nu clasa retail/pro, așa că este acceptabilă (INFO).
  - Legătura cu retail/pro: singură, ordinea nu identifică. Partiția (de exemplu, grupări pe clase de active de tip ESMA 30/20/10/5/2) poate sugera clasa, dar aceasta e o limită a oricărei publicări a grupării.
  - Propunere (INFO-3, nu blochează): ordinalul să fie atribuit după cel mai mic symbolId din grup, nu după ID-ul brut. Aceasta elimină complet scurgerea de ordine la cost zero de utilitate. Necesită inversarea testului M12-5. Hash-ul sărat nu e necesar și ar rupe invariantul 1..k.
- **Mutanți** (suitele universe_collect + e2e_synthetic):
  | Mutant | Rezultat |
  |---|---|
  | M12-1r, ID brut publicat (reproducere) | KILLED |
  | S4r, force=False în modul etichetat (reproducere) | KILLED (m-13 închis) |
  | O1, ordinal = raw mod 97 + 1 | KILLED |
  | O3, sortare descrescătoare | KILLED |
  | O4, ordinal = raw mod k + 1 | KILLED |
  | **O2, ID brut ≤1000 publicat direct, altfel ordinal** | **SURVIVED** |
- **Limita declarată (O2), analiză:** FakeBroker folosește implicit ID-urile brute {1,2,3}, adică exact 1..k; pe acestea ordinalul e funcția identitate și ieșirea e identică. Testele m-12 dedicate folosesc ID-uri mari (>1000). Niciun test nu acoperă ID-uri brute mici care nu formează 1..k (de exemplu {7,11,13}).
  - La rulare, validatorul :1060 ar prinde publicarea (fail-closed), pentru că {7,11,13} ≠ {1,2,3}.
  - Singurul caz nedetectabil este raw = exact 1..k, iar atunci ordinalul coincide cu raw-ul, deci nu există scurgere suplimentară. Cu alte cuvinte, limita declarată e echivalentă ca efect.
  - Clasificare: **INFO / lacună de test**. Recomand un test cu ID-uri brute mici necontigue. Nu este M, pentru că nu există un drum de scurgere care să treacă de validator.

### m-14 (minor, condiție pentru D3b, NU pentru D3c) — D3b publică încă leverageId brut
mxm_public_contract_terms.py:59 (SYMBOL_FIELDS include "leverageId": INT) și :253 („leverageId stays public (opaque identifier)”). Lane-ul D3b (simbolurile preînregistrate) publică deci ID-ul brut. Combinat cu ordinalul D3c ordonat crescător, asta **de-pseudonimizează** profilurile folosite de simbolurile D3b și mărginește ID-urile celorlalte. Decizia DIRECTOR m-12 („raw ID sigilat”) nu este așadar satisfăcută la nivel de sistem.
Remediu:
- același ordinal per-run, sau sigilare, în D3b înainte de orice rulare D3b nouă;
- ordonarea după symbolId (INFO-3) reduce și riscul de corelare.
Nu am verificat dacă artefactele D3b anterioare, deja publicate, conțin ID-uri brute (vezi §6).

## 3. m-10 extins și plainSha256 (cerința 3)
- În ambele moduri, variațiile de commission, de cont (leverageInCents 50000, isLimitedRisk, accountType, swapFree) și de ID brut (+1e6) lasă publicul, summary-ul și logurile **byte-identice** ✓.
- Dintre fișierele plain, doar plainSha256 al full_universe_terms.json se schimbă, iar asta este legitim.
  - Manifestul (:1405-1413) leagă fiecare fișier sigilat prin plainSha256 și sealedSha256, pentru proveniență și restaurare.
  - Plaintext-ul conține 5339 de rânduri cu timestamp-uri capturedAtMs la milisecundă pe batch, commission/swap/rollover, tier-uri și ladder. Nu este un payload cu entropie mică, iar un atac de ghicire sau confirmare este nefezabil, pentru că ar trebui reprodus byte-exact tot documentul.
  - sealedSha256 e hash-ul ciphertext-ului, care depinde de cheia efemeră, deci nu scurge nimic.
- Rezervă INFO-4: dacă în viitor se adaugă un fișier sigilat **mic și separat** (de exemplu doar câmpurile contului), plainSha256 lui ar fi ghicibil, pentru că are puține valori posibile. Regula de păstrat: câmpurile contului rămân înglobate în documentul mare, sau hash-ul se sărează. Astăzi run_full_terms scrie un singur fișier plain (full_universe_terms.json) ✓.

## 4. Rezerve
- m-14 (D3b leverageId brut): condiție pentru D3b.
- INFO-3: ordonarea ordinalului după symbolId.
- INFO-4: regula fișierelor sigilate mici.
- O2: lipsește un test cu ID-uri brute mici necontigue.
- Niciuna nu cere o rundă nouă de audit (regula DIRECTOR). Se verifică pe liste.

## 5. Modificări la listele A §11 și B §12 (din raportul de bază)
**A (roster-compare): neschimbată ca substanță.** Compare nu publică leverageId. Adăugare A.7b: `grep -rn 'leverageId' <dir>` trebuie să dea 0 apariții; orice apariție = STOP.
**B (D3c etichetat)** — punctul B.7 se înlocuiește, iar B.6b și B.13 se adaugă:
- **B.7 (nou):** în publicul etichetat, valorile distincte non-null de leverageId sunt exact {1..k}, contigue, cu k = referencedLeverageIdCount = leverageTiersOkCount. Comandă:
  `python3 -c "import json,sys;d=json.load(open(sys.argv[1]));v=sorted({r['leverageId'] for r in d['symbols'] if r['leverageId'] is not None});k=d['referencedLeverageIdCount'];assert v==list(range(1,k+1)) and d['leverageTiersOkCount']==k and all(type(x) is int for x in v),(v[:5],k);print('B7_OK k=%d'%k)" <fisier_public>`
  Pe orice eroare: STOP.
- **B.6b (nou, grep de numere mari în leverageId):** `grep -oE '"leverageId": ?[0-9]+' -r <dir> | awk -F: '{gsub(/ /,"",$NF); if ($NF+0 > K) print}'` (K = referencedLeverageIdCount) trebuie să dea 0 linii. Se completează cu `grep -rnoE '"leverageId": ?[0-9]{4,}' <dir>`, care trebuie să dea 0. Aceeași grep se rulează pe `gh run view <RUN> --log`: fără `leverageId` urmat de un număr.
- **B.13 (nou):** manifest.json are `files` doar cu full_universe_terms.json, cu sealed != "" și sealedSha256 != plainSha256. Nu apar fișiere plain mici separate (INFO-4); dacă apar: STOP.
- Restul listei B (identitate, artefact unic cu nume etichetat, SHA256SUMS, etichete complete=false/rosterStatus/motiv unic, plafoane 53, grep extins cu termeni sigilați, ladder doar MARGIN_NOT_CAPTURED cu margin=false, OOS, fără PEM sau ID de cont, nefolosirea ca univers complet) rămâne, **cu B.8 acum garantat și de cod** (m-13: S4 KILLED).

## 6. Ce NU am verificat
- `git merge-tree` local cu 318f5df3: clona shallow nu are baza de merge. În loc am folosit disjuncția fișierelor plus MERGEABLE de la GitHub.
- Mutanții M12-3, M12-4 și M12-5 ai autorului (nereproduși; O1/O3/O4 și validatorul acoperă aceleași drumuri).
- Suitele complete de CI în afara universe_collect și e2e_synthetic (mă bazez pe CI 53103940012).
- Dacă artefactele D3b publicate anterior conțin leverageId brut (m-14), ca și maparea reală leverageId ↔ retail/pro.
- Orice rulare reală sau aspect economic.

## 7. BCA / curățenie
- BEFORE (09:40 EET): PR head f2ea3e70, lock absent, main 318f5df3.
- CLONE: f2ea3e70.
- AFTER (09:46 EET): PR head f2ea3e70 (DRAFT, OPEN, MERGEABLE), main 318f5df3, lock absent.
- Concluzie: BEFORE = CLONE = AFTER. `git status` pe clonă este curat.
- Procesele mele s-au terminat singure; nu am oprit niciun proces. Clona și copiile /tmp/c1317f/m*, /tmp/c1317f/w au fost șterse. Am păstrat doar scripturile w12.py și mut12.py, plus log-urile.
