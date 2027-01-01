# QUANT – re-verificare țintită READ-ONLY PR #1316, head 5123e919

- **PR:** #1316 (DRAFT), head `5123e919bf87683b2d972c4ae97bb4e226446adc`. **Data:** 2027-01-01, ~06:55 EET (UTC+2).
- **Mod:** READ-ONLY, fără commit/push/dispatch/merge/mesaje. Lock OWNER: ABSENT. Nicio dată autentică, nimic OOS. Nu am rerulat testele sau mutanții (CI 53086508921 = success, 105/105 KILLED conform COORDINATOR) și nu am făcut mutanți proprii.
- **Stare economică:** NEDEMONSTRATĂ; nu există BRUT, costuri sau NET de raportat.

## Verdict: **REQUEST_CHANGES** (un singur punct blocant: punctul 5, stratul A4)

Punctele 1–4 sunt conforme. Punctul 5 nu este îndeplinit: H17 și H22 nu primesc p = 1 cu eticheta NOT_IMPLEMENTED, ci valurile lor ies cu exit 20, iar finalul de catalog A4 nu poate fi atins. În plus, chiar dacă A4-2/A4-3 ar fi implementate, jobul nu calculează rezultatele finale ale catalogului.

## 1. Puterea H9 cu z = 3,1019 — CONFORM
- `research/r1_signal/constants.py:282-285`: `bh_bar_z(m, q) = Φ⁻¹(1 − q/m)`.
- `constants.py:288-289`: `POWER_BAR_M = BH_M_FINAL`, `POWER_Z_BH = bh_bar_z(POWER_BAR_M, BH_Q)`; verificat numeric: 3,1019.
- `h9.py:46-49`: pragul folosește `K.POWER_Z_BH`.
- `prereg.py:237`: verifică încrucișat `delta.bh.z_bh_single` din A3 (exit 10 la nepotrivire).

## 2. Valurile A2-1, A2-2, A2-3, FINAL — CONFORM
- Toate sunt implementate: `constants.py:206` `IMPLEMENTED_WAVES = ("W0","A2-1","A2-2","A2-3","FINAL","A4-1","A4-4")`.
- **A2-1 (H11/H12/H14) pe DISJ:** `engine.py:1015-1017` apelează `A2D.run_a2_1`; `a2_disjoint.py:196-206` calculează ferestrele DISJ și overlap; `a2_disjoint.py:216` `p_bh = dis["pOneSided"]` (doar DISJ), `:219` `pSource = "DISJOINT"`; `leak_guard.py:385` impune p = p disjunct.
- **A2-2 (H10/H13) walk-forward:** `engine.py:1020-1022`; `a2_walkforward.py:338` H10 pe fold-urile `E.build_folds`; H13 pe intervalul fold-urilor de test (`h13_times`, :117-119); `:428-430` `pSource = "WALKFORWARD"`.
- **FINAL, un singur BH m = 104:** `engine.py:1048` FINAL = toate cele 4 valuri fixe; `bh_block` `engine.py:967-983`: final doar cu toate valurile, familia = `FINAL_IDS`, m = `len(FINAL_IDS)` = 104.
- **INTERIM p = 1 pentru neevaluați:** `engine.py:959-963` `placeholder_record` p = 1; `engine.py:1045` completează id-urile lipsă.

## 3. H15 și H16 PENDING cu p = 1 — CONFORM, cu o rezervă minoră de validare
- H15: `engine.py:1033-1039` → `_pending_records` (status PENDING_BROKER_COLLECTION, `engine.py:677-689`, `p = 1.0`).
- H16: `engine.py:1024-1030` → `_pending_records(..., K.PENDING_COST)`, p = 1.0; `constants.py:156`, `:201-203`.
- `bh_block` `engine.py:981-982` forțează `pOneSided = 1.0` pentru status PENDING / PENDING_COST în ieșire.
- Acceptanță: H8 verificat la `acceptance.py:71`, H16 la `:73`.
- **Rezervă minoră:** nu am găsit o verificare de acceptanță sau leak-guard care să ceară explicit `pOneSided == 1.0` pentru H15 când e evaluat (PENDING_A2_IDS nu apare în acceptance/leak_guard în afara listelor de fold/cell). Pe calea de calcul nu există o cale spre alt p, dar un artefact H15 cu p ≠ 1 nu ar fi respins explicit de validator. Recomand adăugarea verificării, simetric cu H16.

## 4. A4, strat separat — CONFORM ca procedură și pinuri
- Pinuri: `constants.py:32` SCHEMA de01b30d, `:42` manifest 711e9ad4, `:44` A4.md aa661a91, `:46` A4.json 7fc8f2ae. Verificat: fișierele sunt identice la 71ddd170, pe head și pe main.
- Cele 104 și m neatinse: `constants.py:265-266` valurile A4 conțin doar id-uri de catalog; `acceptance.py:91-97` `catalogSeparate` respinge id-uri de catalog în cele 104 sau m ≠ 104.
- Ordinea: `catalog.py:54` Simes per familie → `:55` BH între familii → `:67` BH în familie; `constants.py:243` q = 0,10.
- Ferestre: `catalog.py:31-32` și `catalog_signals.py:43-44`: DISJ pentru familiile contaminate (`constants.py:246`), DISC pentru H20/H21. CONF doar pentru supraviețuitorii necontaminați: `catalog.py:74`, `catalog_signals.py:475-481`; `acceptance.py:117` respinge CONF pentru o familie contaminată.
- H17 descriptiv: `constants.py:248`, `catalog.py:59-62`.

## 5. NOT_IMPLEMENTED (H17, H22) și netestabile — NECONFORM (blocant)
- **Netestabile: CONFORM.** Semnal constant → `NOT_TESTABLE_CONSTANT_SIGNAL`, p = 1: `a2_walkforward.py:392`, `:406-417`, `:428`; catalog `catalog_signals.py:407-409`; `constants.py:157`.
- **H17/H22: NECONFORM.**
  - `constants.py:206`: A4-2 (H17) și A4-3 (H22) nu sunt în `IMPLEMENTED_WAVES`; `r1_signal_aggregates.py:103-104` și `engine.py:989-990` ies cu exit 20.
  - În rulările A4-1/A4-4, H17 și H22 apar doar ca `placeholder` cu status `NOT_EVALUATED` (`catalog_signals.py:456-457`, `:466-467`), fără eticheta NOT_IMPLEMENTED și fără p = 1 explicit.
  - `catalog.py:50`: finalul de catalog cere toate cele 4 valuri A4, deci nu poate fi atins cât timp A4-2/A4-3 ies cu exit 20. COORDINATOR declară asta în `team/coordinator-r1-job-delta-6daaa654.md:83`.
  - **Defect suplimentar:** `catalog_signals.py:470` apelează `CAT.catalog_block({}, {}, waves, ...)` cu dicționare goale, deci toate p-urile de etapă 1 ar fi 1,0 (`catalog.py:54`, `:67`). `stage2_for_survivors` nu e apelat nicăieri în job (doar în teste), iar rezultatul `lay` nu e scris în înregistrări (`:471-472`). Chiar cu toate valurile implementate, finalul A4 nu ar folosi p-urile calculate.
- **Cerință de remediere:** H17 și H22 primesc p = 1 și eticheta NOT_IMPLEMENTED în raport; finalul A4 se calculează pe celelalte familii (H17 rămâne descriptiv, H22 intră cu p = 1); `catalog_block` primește p-urile de etapă 1 din înregistrări, iar etapa 2 se calculează pentru supraviețuitorii necontaminați. Pentru H17, dacă politica de ieșire Core nu poate fi portată în Python fără reconciliere, eticheta NOT_IMPLEMENTED este soluția compatibilă cu autoritatea Mxm.Core.

## Limite
- Verificare statică, fără rulare de teste sau mutanți (conform regulii de eficiență).
- Rezerva minoră de la punctul 3 nu e blocantă.
