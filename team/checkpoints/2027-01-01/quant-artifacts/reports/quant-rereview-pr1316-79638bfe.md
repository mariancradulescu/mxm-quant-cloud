# QUANT – re-verificare țintită READ-ONLY a corecturilor A4 din PR #1316, head 79638bfe

- **PR:** #1316 (DRAFT), head `79638bfebdac1ebf13d48a81836c8a94fd027c7b`. **Data:** 2027-01-01, ~10:05 EET (UTC+2).
- **Mod:** READ-ONLY, fără commit/push/dispatch/merge/mesaje. Lock OWNER: ABSENT. Nicio dată autentică, nimic OOS. Nu am rerulat suita sau mutanții COORDINATOR (CI 53106051352 = SUCCESS, 116/116 KILLED, conform COORDINATOR). Un singur mutant propriu.
- **Stare economică:** NEDEMONSTRATĂ; nu există BRUT, costuri sau NET de raportat.

## Verdict: **APPROVE WITH RESERVATIONS**

Corecturile (a)–(e) sunt implementate. Nu există puncte blocante. Rezervele sunt minore și privesc independența recalculării din acceptance și domeniul declarării acoperirii.

## (a) H17/H22 NOT_IMPLEMENTED, final A4 pe A4-1 + A4-4 — CONFORM
- `constants.py:157` `NOT_IMPLEMENTED`; `constants.py:250` `CATALOG_NOT_IMPLEMENTED = ("H17","H22")`; `constants.py:252` `CATALOG_IMPLEMENTED_WAVES = ("A4-1","A4-4")`.
- `catalog_signals.py:464-471` `not_implemented`: status NOT_IMPLEMENTED, `stage1.pOneSided = 1.0`; aplicat la `:498-501` în fiecare rulare.
- `catalog.py:50-53` `is_final`: final dacă A4-1 și A4-4 sunt prezente; A4-2/A4-3 nu mai sunt cerute.
- `engine.py:1093-1096`: rularea FINAL include id-urile A4-1 + A4-4 în catalog.
- Cele 104 și m = 104: `acceptance.py:107+` `catalog_separate` respinge id-uri de catalog în `configRecords` sau m ≠ `BH_M_FINAL`.
- Acceptance: `acceptance.py:128-136` cere NOT_IMPLEMENTED cu p = 1 și fără stage2 pentru H17/H22 și interzice NOT_IMPLEMENTED pentru celelalte.

## (b) p-urile reale de etapa 1 și recalcularea — CONFORM, cu rezervă
- `catalog_signals.py:474-479` `stage1_pvalues` citește p-ul publicat; `:510-513` `p1 = stage1_pvalues(recs)`, apoi `catalog_block(p1, {}, ...)` și `catalog_block(p1, s2, ...)`. Dicționarele goale de la vechiul :470 nu mai există.
- Acceptance recalculează: `acceptance.py:153` `CAT.catalog_block(stage1_pvalues(cat["records"]), _stage2_inputs(...), ...)`, apoi compară outcome, setul CONF, qBh/icStatisticalPass, familyP/familyQ/admitted (`:154-165`).
- **Rezervă:** acceptance refolosește `stage1_pvalues` din `catalog_signals` (`acceptance.py:113`), deci recalcularea e independentă față de `catalog_block`, dar nu față de extragerea p-urilor. Un defect în `stage1_pvalues` ar fi comun ambelor.

## (c) stage 2 pe CONF — CONFORM
- `catalog_signals.py:512` apelează `stage2_for_survivors(ctx, lay1["conf"], ...)` doar în finalul de catalog.
- `catalog_signals.py:523-529`: doar supraviețuitorii, doar familiile necontaminate (H20/H21), fereastra CONF.
- Verdict IC separat: `catalog.py:89-96` `ic_ok` → `SURVIVOR_STAGE2_IC_FAIL`, iar dacă monetizarea lipsește → `SURVIVOR_STAGE2_IC_PASS_MONETIZATION_PENDING`.
- Monetizare PENDING: `catalog_signals.py:537` `lb95NetMonetizable = None`; `:490` `monetizationStatus = PENDING`. Acceptance respinge PASS/FAIL când monetizarea e PENDING.

## (d) H15 p = 1 și netBps PARTIAL — CONFORM
- `acceptance.py:74-75`: H15 evaluat trebuie să fie PENDING_BROKER_COLLECTION cu `pOneSided == 1.0`.
- `constants.py:160-161` `NET_SCOPE = "PARTIAL"`, componente lipsă commission, swap, eurConversion.
- `engine.py:876` și `:885` publică `netScope` și `netMissingComponents`; `leak_guard.py:309-312` respinge altă etichetă.

## (e) Equities .US: targetCoverage și sessionLimitedH — CONFORM, cu rezervă
- `engine.py:214` regula declarată: orizont session-limited dacă targetsOk < 50% din momentele grilei; `engine.py:217-241` rând per simbol cu gridTimes/anchors/targetsOk pentru H4/H8/D1 și `sessionLimitedH`; publicat la `engine.py:1100` și `pipeline.py:51`.
- Acceptance: `acceptance.py:167-186` cere câte un rând pentru fiecare simbol încărcat (`counters.perSymbol`), 0 ≤ targetsOk ≤ anchors ≤ gridTimes și `sessionLimitedH` exact după regulă; `:252` în checks.
- Simbol cu acoperire zero: targetsOk = 0 < 50%, deci apare în `sessionLimitedH`; testul `test_equity_session_limited_crypto_not` verifică AAPL.US cu targetsOk H8 = 0.
- **Rezervă:** declararea e doar descriptivă; nu am verificat dacă simbolurile session-limited sunt tratate explicit și în metricile IC/pooled (de exemplu dacă lipsa lor din secțiuni e numărată). În plus, acoperirea se publică doar când `config_ids is None` (`engine.py:1100`), deci nu în recalculările pe subset, ceea ce e corect pentru ieșire.

## Mutant propriu
- Modificare: `catalog_signals.py:511` și `:513`, `catalog_block(p1, ...)` → `catalog_block({}, ...)` (dicționare goale, ca defectul anterior).
- Rezultat: **KILLED** prin aserțiune de `test_b_final_uses_published_stage1_p`, `test_a_final_without_a4_2_a4_3_and_not_implemented_p1` și `test_c_stage2_wired_for_uncontaminated_survivors` (toate FAILED failures=1). Compilare OK, fișier restaurat (sha identic), `git status` curat.

## Limite
- Verificare statică plus un mutant; fără date autentice.
