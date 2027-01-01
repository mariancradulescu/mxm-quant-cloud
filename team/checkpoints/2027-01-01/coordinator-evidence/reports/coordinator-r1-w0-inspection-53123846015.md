# Inspecție W0 — R1 custody signal aggregates — run 53123846015

Coordonator: MXM COORDINATOR. Data: 01.01.2027, 12:11–12:45 EET (Europe/Bucharest). Repo: mariancradulescu/mxm-quant-cloud.
Mod: READ-ONLY pe copie a artefactului public (/tmp/w0d3c/w0/art, copie /tmp/w0d3c/w0/art_copy). Fără decriptare locală, fără merge/push, fără rerulare.
**Statut: INTERIM, descriptiv. Valoare economică NEDEMONSTRATĂ.** W0 nu evaluează catalogul A4 și nu produce verdict BH.

## Verdict
**Lista §9 (AUDIT intern PR #1316 @79638bfe, sha256 3a64e63a…2be6): toate punctele 1–9 PASS.** Scriptul auditorului post_w0_inspect.py (sha256 110d2a95…f3a9) a ieșit cu rc=0: „PASS identitate, artefacte, leak, BH, A4, OOS, acceptance 16/16 de baza si 23/23 total”.

## 0. Precondiții (înainte de dispatch)
- OWNER_SUSPEND.lock: absent la start (11:14), la reluare (12:04) și imediat înainte de dispatch (12:11).
- main = 7974dbd0b8cb3378ec9871cda999c16576ed17a6 (#1316). tree(ac360cb8, head PR la merge) == tree(7974dbd0): DA.
- Cod R1 identic între head-ul auditat 79638bfe și 7974dbd0: diff gol pe research/r1_signal/, research/r1_signal_aggregates.py, research/test_r1_signal_*.py, research/fixtures/r1_signal_*, research/mutation/r1_signal/, .github/workflows/mxm-custody-evaluation-and-research.yml. Blob-urile research/prereg/ identice (cele 12 pinuri: prereg de bază + A1–A4, config de bază + A1–A4, SCHEMA, manifest). codeFilesDigest calculat local: 79638bfe = 7974dbd0 = 99d554c716f1899fae685aff6a14e0cdea59cc0374c612e1595d884b698f489b (egal cu cel din audit).
- Diferențe 79638bfe..7974dbd0 provenite din merge-urile main #1322, #1309, #1317 aduse în branch-ul PR: .github/workflows/mxm-broker-readonly-collection.yml, mxm-universe-roster-compare.yml, verify.yml (+4 linii, teste roster/e2e D3c), research/audit/** (rapoarte), research/mutation/{d3b,d3c,roster}, research/mxm_universe_*.py și testele lor, research/mxm_public_contract_terms.py, research/wave1a_d1_authority_lint.py (+test), research/wave1a_followup_mutant_harness.py, research/exp_warmup_prefix_off_source_pin.json (o intrare adăugată, folosită doar de test), src/Mxm.{Cloud,Core,Replay}, tests/Mxm.Checks. Dependențe comune R1: r0_feasibility_aggregates.py și mxm_wave2_custody_eval.py neschimbate; din mxm_public_contract_terms.py, R1 importă doar derive_forbidden_values, al cărei corp și _IDENTITY_KEY sunt identice.
- CI pe 7974dbd0: push run 53117777345, attempt 1, **success** (verify: 133 pași success, 3 skipped; r1_e2e_synthetic w0/final/rejects: success). Terminat ~12:10 EET.
- Nicio rulare R1 anterioară: ultimul run al workflow-ului de custodie înainte de W0 = 53094501920 (R0).

## 1. Dispatch
Un singur dispatch, 12:11:05 EET (10:11:05Z): `gh workflow run mxm-custody-evaluation-and-research.yml --ref main -f profile=r1_signal_aggregates -f engine=clean_slate_mhtsr -f window=annual_2024_2025 -f r1_wave=W0`. Restul inputurilor implicite. Intenția a fost înregistrată în checkpoint înainte de dispatch.
Log: IN_PROFILE=r1_signal_aggregates, IN_R1_WAVE=W0, IN_ENGINE=clean_slate_mhtsr, IN_WINDOW=annual_2024_2025, toate opt-in-urile false, IN_SUPP_RUN_IDS gol (universul e fixat în cod).
Terminat 12:33:39 EET, conclusion **success**; technical success, evaluate success.

## 2. Lista §9

| Punct | Rezultat | Dovadă |
|---|---|---|
| 1 Identitate | PASS | head_sha 7974dbd0b8cb3378ec9871cda999c16576ed17a6, head_branch main, event workflow_dispatch, run_attempt 1, actor și triggering_actor mariancradulescu, conclusion success; evaluate success. Primul și singurul run de custodie după 53094501920. revision.txt = provenance.gitHeadCommit = receipt.codeVersion.gitHeadCommit = 7974dbd0…. codeFilesDigest 99d554c7…489b = cel auditat. |
| 2 Artefacte | PASS | Exact 1 artefact: **18396417075** `mxm-r1-signal-aggregates`, digest `sha256:b9c425a69ba80897e2d7cdd272df3d9888b1deb0ddbd98a00ee816933900bc40`, 54773 bytes, neexpirat, expiră 2027-04-01T10:11:07Z (12:11:07 EET). Niciun FAILED-DIAGNOSTIC. 4 fișiere: revision.txt, SHA256SUMS, public/r1_signal_aggregates.json, public/r1_receipt.json. sha256sum -c: 3 × OK. Pinuri prereg cu A4 (aa661a91…). Intrări exact 10: 49406077996, 50680886349, 50712703160, 50712722422, 51848628701, 51803493962, 51944482603, 51944484691, 51980672310, 52003401235. inputsVerified true, pinNegativeControl PASSED, barParity IDENTICAL. |
| 3 Leak grep | PASS | grep 1 (chei bars/ticks/price/bid/ask/leverage/margin/account…): 0. grep 2: doar commission (257) și swap (257); recursiv: configRecords[].monetizable.commissionBps=null (51), commissionStatus=PENDING_BROKER_COLLECTION (51), swapSignedBps=null (51), swapStatus=PENDING_BROKER_COLLECTION (51); costCells[].commissionBps {n:0, p10/p50/p90 null, PENDING_BROKER_COLLECTION} (104); swapSignedBps long/short la fel (104); plus „commission”/„swap” ca elemente ale netMissingComponents (51+51). Receipt: nicio cheie sensibilă. grep 3 (timestamp fin): 0. grep 4 (verdicte economice): 0. Log: commission/swap/leverage/margin 0; PEM/ctid 0. |
| 4 m=104 | PASS | bh = {m:104, q:0.10, runKind:INTERIM, final:false, wavesEvaluated:[W0]}. 104 id-uri; 60 W0 evaluate, toate status OK; 44 NOT_EVALUATED_IN_RUN cu p=1. Toate qBh=null, bhPass=false. |
| 5 A4 separat | PASS | catalog.layer=A4_CATALOG_SEPARATE, n=25, q=0.10, final=false, wavesEvaluated=[], familyP={}, familyQ={}, admitted=[]. Fără intersecție cu cele 104. 6 NOT_IMPLEMENTED (H17.VCOMP/VEXP/DON/SES.DX, H22.RIDGE.H4/H8), 19 NOT_EVALUATED_IN_RUN. Fără stage2/outcome nenul. |
| 6 OOS | PASS | counters.oos_rows_seen=0, receipt.oos_rows_seen=0; s5_targets_evaluated=0 în ambele; oos_rows_dropped_at_load=0. window {from 2024-10-01, until 2025-10-01, untilExclusive true, s5LookbackFrom 2024-08-27}. 50521069681 absent din artefact și log; oosRunAbsent true. |
| 7 Acceptance | PASS | 23/23 true (a1H9MirrorNegation, a1SePowerPublished, a1VerdictInputsDisjoint, bhInterimNoVerdict, catalogSeparate, configShaMatch, configsAll, contaminatedDisjointOnly, controlsPass, determinismPass, folds10, gitHeadRecorded, inputPinsVerified, leakGuardPass, oosRunAbsent, oosZero, pendingNeverUnknown, preregShaMatch, runtimeWithinLimit, s5LookbackOnly, sizeWithinLimit, targetCoverageDeclared, wavesFixed). acceptance.pass=true, receipt.acceptancePass=true; recalcularea din script coincide. Determinism: subsetSha256Run1 = Run2. |
| 8 .US și ferestre | PASS | Cele 9 equities .US (AAPL, AMD, AMZN, GOOGL, INTC, JPM, NVDA, PLTR, XOM) au sessionLimitedH = [H4, H8, D1]: H4 targetsOk 247/2190 (11,3%), H8 0/1095 (0%), D1 60/365 (16,4%). 27/27 ferestre .US sub 50%, marcate. Alte simboluri session-limited: AUS200 D1, GER40 H8/D1, GER40-F D1, HK50 H4/H8/D1, SpotBrent H8, UK100 H8/D1 (37 ferestre în total). Scriptul: 51 id-uri × 10 fold-uri lunare; 9 id-uri H9 × 2 ferestre. Marcaj manual (rezerva QUANT): vezi §4. |
| 9 Economie | PASS | Toate cele 51 monetizable: netScope=PARTIAL, netMissingComponents=[commission, swap, eurConversion], netEur=null, grossEur=null. Status monetizable: 35 SUPPRESSED_LOW_N, 16 OK (doar cost parțial spread+slippage). Nicio afirmație economică. |

Fișiere (sha256): revision.txt f5f47cb9…b5b1, SHA256SUMS 8d449cc2…eb4f, public/r1_receipt.json 90e0050f…95b1, public/r1_signal_aggregates.json da81ab03…6439.

## 3. Agregate descriptive (CERCETAT, INTERIM; nimic confirmat)
- 60 id-uri evaluate: 51 de bază (17 H4, 17 H8, 17 D1) + 9 H9.
- icPooled (51): min −0,0245, p25 −0,0057, mediană 0,0008, p75 0,0075, max 0,0295; 30 pozitive.
- icRealized (51): mediană −0,0092; 6 pozitive.
- icNet (51, cost parțial spread+slippage, fără comision/swap): min −0,1503, mediană −0,0937, max −0,0162; **0 pozitive**.
- p unilateral (60): min 0,0034, mediană 0,7603; p≤0,01: 1; p≤0,05: 1; p≤0,10: 3. Fără corecție de multiplicitate (BH doar la FINAL), deci aceste p nu sunt verdicte.
- Controale c1 placebo și c2 lookahead: 60/60 true. overfitRisk: 40 true, 11 false, 9 null (H9).
- H9.DON24.H4 (oglinda H4.01): DISJ icMean 0,0248, boot95 [−0,0009, 0,0424], p 0,0034, n 502; putere 0,451, prag IC 0,0513 — IC observat sub pragul de putere; icNet DISJ −0,0974. OVL p 0,048. Descriptiv; intervalul boot95 include 0.

| Grup | n id-uri | mediană icPooled | mediană icRealized | mediană p | p minim |
|---|---|---|---|---|---|
| H4 | 17 | 0.0015 | -0.0096 | 0.9194 | 0.487 |
| H8 | 17 | 0.0003 | -0.0077 | 0.7716 | 0.3116 |
| D1 | 17 | -0.0008 | -0.0105 | 0.6210 | 0.1514 |
| F1 | 21 | 0.0027 | -0.0092 | 0.8194 | 0.1996 |
| F2 | 15 | 0.0030 | -0.0102 | 0.8266 | 0.3372 |
| F3 | 6 | 0.0000 | -0.0015 | 0.5346 | 0.1514 |
| F4 | 9 | -0.0031 | -0.0092 | 0.9026 | 0.606 |

Top 10 după |icPooled| (51 id-uri de bază W0):

| id | familie | H | icPooled | icRealized | icNet | IC boot95 | p unilateral | fold-uri pozitive | overfitRisk | include .US session-limited |
|---|---|---|---|---|---|---|---|---|---|---|
| H5.03 | F3 | D1 | 0.0295 | 0.0266 | -0.0352 | [-0.0135, 0.0754] | 0.1514 | 0 | True | DA (marcat) |
| H7.03 | F4 | D1 | -0.0245 | -0.0322 | -0.0644 | [-0.0778, 0.0105] | 0.9132 | 0 | True | DA (marcat) |
| H1.06 | F1 | D1 | 0.0212 | 0.0130 | -0.0479 | [-0.0311, 0.0484] | 0.1996 | 0 | False | DA (marcat) |
| H4.03 | F2 | D1 | -0.0205 | -0.0348 | -0.0781 | [-0.0803, 0.0018] | 0.9322 | 0 | False | DA (marcat) |
| H5.02 | F3 | H8 | -0.0169 | 0.0022 | -0.0771 | [-0.0244, 0.0269] | 0.3734 | 5 | True | nu |
| H3.09 | F2 | D1 | -0.0148 | -0.0237 | -0.0672 | [-0.0736, 0.0208] | 0.8272 | 0 | True | DA (marcat) |
| H2.01 | F1 | H4 | -0.0147 | -0.0098 | -0.0832 | [-0.0230, 0.0005] | 0.921 | 2 | True | DA (marcat) |
| H6.05 | F4 | H8 | -0.0134 | -0.0066 | -0.1028 | [-0.0234, 0.0132] | 0.8096 | 4 | False | nu |
| H1.02 | F1 | H8 | 0.0127 | -0.0092 | -0.1037 | [-0.0334, 0.0113] | 0.7232 | 1 | False | nu |
| H1.05 | F1 | H8 | 0.0115 | -0.0019 | -0.1044 | [-0.0235, 0.0151] | 0.4804 | 5 | True | nu |

Top 10 după p unilateral (toate cele 60 evaluate în W0):

| id | familie | H | IC (icPooled sau icMean DISJ pentru H9) | p unilateral | IC boot95 | include .US session-limited |
|---|---|---|---|---|---|---|
| H9.DON24.H4 | F6 | H4 | 0.0248 (DISJ) | 0.0034 | [-0.0009, 0.0424] | posibil (agregat cross-section; vezi §5) |
| H9.XS24.H4 | F6 | H4 | 0.0147 (DISJ) | 0.0538 | [-0.0102, 0.0331] | posibil (agregat cross-section; vezi §5) |
| H9.XS24.H8 | F6 | H8 | 0.0152 (DISJ) | 0.077 | [-0.0189, 0.0379] | posibil (agregat cross-section; vezi §5) |
| H5.03 | F3 | D1 | 0.0295 | 0.1514 | [-0.0135, 0.0754] | DA (marcat) |
| H1.06 | F1 | D1 | 0.0212 | 0.1996 | [-0.0311, 0.0484] | DA (marcat) |
| H9.DON24.H8 | F6 | H8 | 0.0028 (DISJ) | 0.2006 | [-0.0327, 0.0189] | posibil (agregat cross-section; vezi §5) |
| H2.02 | F1 | H8 | 0.0046 | 0.3116 | [-0.0082, 0.0184] | nu |
| H3.06 | F2 | D1 | 0.0068 | 0.3372 | [-0.0368, 0.0550] | DA (marcat) |
| H1.15 | F1 | D1 | 0.0068 | 0.348 | [-0.0386, 0.0566] | DA (marcat) |
| H5.02 | F3 | H8 | -0.0169 | 0.3734 | [-0.0244, 0.0269] | nu |

Cele 9 id-uri H9 (fereastră disjunctă = sursa p; overlap = descriptiv):

| id | oglindă | DISJ icMean | DISJ boot95 | DISJ n | DISJ p | DISJ icNet | putere | prag IC | OVL icMean | OVL boot95 | OVL p |
|---|---|---|---|---|---|---|---|---|---|---|---|
| H9.XS24.H4 | H1.01 | 0.0147 | [-0.0102, 0.0331] | 502 | 0.0538 | -0.1266 | 0.4422 | 0.0516 | 0.0118 | [-0.0047, 0.0302] | 0.1086 |
| H9.XS24.H8 | H1.02 | 0.0152 | [-0.0189, 0.0379] | 241 | 0.077 | -0.0943 | 0.2804 | 0.0584 | 0.0074 | [-0.0142, 0.0351] | 0.3614 |
| H9.XS24.D1 | H1.03 | -0.0268 | [-0.0953, 0.0496] | 65 | 0.803 | -0.0796 | 0.0405 | 0.1143 | 0.0263 | [-0.0166, 0.0814] | 0.194 |
| H9.TS48.H4 | H3.01 | -0.0072 | [-0.0303, 0.0093] | 502 | 0.703 | -0.1187 | 0.5013 | 0.0500 | 0.0033 | [-0.0132, 0.0222] | 0.4048 |
| H9.TS48.H8 | H3.02 | -0.0094 | [-0.0454, 0.0221] | 241 | 0.706 | -0.0996 | 0.2115 | 0.0638 | 0.0002 | [-0.0224, 0.0267] | 0.5624 |
| H9.TS48.D1 | H3.03 | -0.0672 | [-0.1298, 0.0132] | 65 | 0.9806 | -0.1083 | 0.0435 | 0.1115 | 0.0321 | [-0.0208, 0.0873] | 0.1372 |
| H9.DON24.H4 | H4.01 | 0.0248 | [-0.0009, 0.0424] | 502 | 0.0034 | -0.0974 | 0.4508 | 0.0513 | 0.0153 | [-0.0025, 0.0331] | 0.048 |
| H9.DON24.H8 | H4.02 | 0.0028 | [-0.0327, 0.0189] | 241 | 0.2006 | -0.0898 | 0.3251 | 0.0560 | 0.0087 | [-0.0144, 0.0349] | 0.272 |
| H9.DON24.D1 | H4.03 | 0.0050 | [-0.0585, 0.0697] | 65 | 0.4314 | -0.0392 | 0.0612 | 0.0996 | 0.0452 | [0.0052, 0.0963] | 0.0454 |

Celule per simbol pentru cele 9 equities .US (cellRecords):

| id | H | celule .US | status | n per celulă |
|---|---|---|---|---|
| H1.01 | H4 | 9 | OK=9 | 205 |
| H1.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H1.04 | H4 | 9 | OK=9 | 205 |
| H1.06 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H1.07 | H4 | 9 | OK=9 | 205 |
| H1.09 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H1.10 | H4 | 9 | OK=9 | 205 |
| H1.12 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H1.13 | H4 | 9 | OK=9 | 205 |
| H1.15 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H1.16 | H4 | 9 | OK=9 | 205 |
| H1.18 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H2.01 | H4 | 9 | OK=9 | 205 |
| H2.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H3.01 | H4 | 9 | OK=9 | 205 |
| H3.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H3.04 | H4 | 9 | OK=9 | 205 |
| H3.06 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H3.07 | H4 | 9 | OK=9 | 205 |
| H3.09 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H4.01 | H4 | 9 | OK=9 | 205 |
| H4.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H4.04 | H4 | 9 | OK=9 | 205 |
| H4.06 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |
| H5.01 | H4 | 9 | OK=9 | 205 |
| H5.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 19 |
| H5.04 | H4 | 9 | SUPPRESSED_LOW_N=9 | 158 |
| H5.06 | D1 | 9 | SUPPRESSED_LOW_N=9 | 3 |
| H6.01 | H4 | 9 | SUPPRESSED_LOW_N=9 | 199 |
| H6.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 42 |
| H6.04 | H4 | 9 | SUPPRESSED_LOW_N=9 | 199 |
| H6.06 | D1 | 9 | SUPPRESSED_LOW_N=9 | 42 |
| H7.01 | H4 | 9 | OK=9 | 205 |
| H7.03 | D1 | 9 | SUPPRESSED_LOW_N=9 | 46 |

## 4. Rezerva QUANT — equities .US cu acoperire < 50%
- Marcajul există în artefact la nivel de simbol: targetCoverage[<simbol>].sessionLimitedH. Celulele per simbol .US: H4 — 126 OK (n=205) și 27 SUPPRESSED_LOW_N (n=158 sau 199); D1 — 153 SUPPRESSED_LOW_N (n între 3 și 46); H8 — nicio celulă .US publicată (targetsOk H8 = 0).
- IC-urile agregate (configRecords) nu poartă etichetă per simbol. Marchez manual ca **afectate de acoperire redusă .US** toate id-urile de bază care au celule .US: H1.01, H1.03, H1.04, H1.06, H1.07, H1.09, H1.10, H1.12, H1.13, H1.15, H1.16, H1.18, H2.01, H2.03, H3.01, H3.03, H3.04, H3.06, H3.07, H3.09, H4.01, H4.03, H4.04, H4.06, H5.01, H5.03, H5.04, H5.06, H6.01, H6.03, H6.04, H6.06, H7.01, H7.03 (34 id-uri). Pentru D1, celulele .US sunt toate suprimate (n mic), deci contribuția .US la IC-ul agregat D1 este limitată; pentru H4, celulele .US OK au n=205.
- Id-urile H9 sunt agregate cross-section pe universul de 38 de simboluri (medianSymbols 26); le marchez ca **posibil afectate** de acoperirea redusă .US.
- Niciun IC .US nu este prezentat drept confirmat. Numărul efectiv de observații e dat în tabelul de celule de mai sus.
- Observație (nu e violare): lipsa completă a țintelor H8 pe .US (0/1095) este consecventă cu sesiunea de tranzacționare a acțiunilor US pe bare H1 (nicio pereche de ancore H8 în aceeași sesiune), nu cu o eroare de cod evidentă; rămâne de confirmat de QUANT dacă e relevant pentru interpretare.

## 5. Limite
- Inspecția folosește doar artefactul public și logul; datele de custodie nu au fost decriptate local.
- W0 este INTERIM: fără BH, fără catalog A4 evaluat. H17/H22 rămân NOT_IMPLEMENTED (decizie DIRECTOR 2027-01-01: se implementează înainte de FINAL).
- Valoare economică: **NEDEMONSTRAT**. icNet este pe cost parțial (spread+slippage), fără comision, swap și conversie EUR.
