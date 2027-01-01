# R2 — Amendamentul A2 la preînregistrare (înainte de orice braț de ablație)

**Autor:** MXM QUANT RESEARCHER · **Către:** MXM DIRECTOR · **Scris:** 2027-01-01 02:48:33 EET.
**Se aplică peste:** preînregistrarea `e4db66ffe7dee93911f522a2e89b2d988b2aa45dd77487a3aab4637e62ca30eb` și A1 `3a38e07cce638fa5efcc3b22998aa913177fde65b94f12218c34771b60b33d79`. Ambele rămân neschimbate.
**Stare:** OWNER_SUSPEND.lock absent la scriere. Niciun braț de ablație nu a fost rulat. Au fost rulate doar reconcilierea KEEP, testele de invarianți și mutanți pe fixture-uri scurte și un test tehnic de reluare numai pe KEEP. Statut economic: **UNDEMONSTRATED**; date PROXY/sintetice.
Tot ce nu este modificat aici rămâne ca în preînregistrare și A1. Ablația pornește numai după ce acest amendament, evidența I/M și codul de verdict sunt comise, împinse și au `verify` verde.

## A2.1 Alinierea frontierei IC (m-7)

Runnerul anterior selecta pentru P5 punctele cu `block < 0,5` și `net_med > 0`. Conform §8, acum un punct este PROXY-fezabil dacă și numai dacă:

`P(HARD21) ≥ 0,50 ∧ LK_abs ≤ 0,10 ∧ E[NET] > 0`.

P5 confirmă pe 4000 de căi IC_min și punctul de grilă de sub el, iar pentru §9.4 confirmă și IC_max, pentru frontiera PROXY și frontiera τ-fezabilă. Selecțiile se derivă din punctele de scanare de 1000 de căi. Se confirmă și punctele τ STRESS/TAIL al căror interval Wilson conține 0,01. Confirmările suplimentare pentru IC_max și pentru frontiera τ cresc timpul de calcul; nu schimbă grilele.

## A2.2 HARD21 în admisibilitate și în H_R2 (m-6)

HARD21 se raportează pentru fiecare braț, fiecare punct, cele 18 celule de evaluare și separat pe straturile ×1 și micro-loturi. O cale respectă HARD21 numai dacă are cel puțin 21 de cicluri închise în fiecare dintre cele 47 de săptămâni eligibile.

Poarta HARD21 este trecută numai dacă, pe cele 18 celule de evaluare PROXY:
1. media P(HARD21) a brațului este ≥ 0,50 (pragul deja folosit în §8);
2. în **fiecare** celulă, P(HARD21) al brațului este ≥ P(HARD21) al KEEP.

Pragurile sunt fixate acum, înainte de orice rezultat de ablație. Cel de-al doilea este exemplul din audit. Dacă media este sub 0,50 sau o celulă scade sub KEEP, brațul nu trece poarta.

- H_R2 CONFIRMAT cere τ-admisibilitatea MM pe cele 18 celule, poarta HARD21 și limitele inferioare > 0,50 pentru A1 și A2.
- Dacă MM nu trece τ sau HARD21 pe celulele de evaluare, H_R2 este **NETESTABIL**. A1 și A2 se raportează în continuare.
- MM ADMIS global cere toate cele 42 de puncte τ (STRESS, 52 de săptămâni) **și** poarta HARD21. HARD21 nu poate compensa o încălcare τ.
- Pe straturi, poarta se aplică celulelor stratului. Verdictul primar rămâne pe 18 celule și este declarat condiționat de micro-loturi dacă straturile diferă.
- Pentru clasificarea F3 a regulilor, criteriul τ rămâne cel din §9.3. Poarta HARD21 se raportează separat pentru celelalte brațe.

## A2.3 Codul de verdict

`research/r2_risk/run/verdict.py` implementează analiza:
- A1 din §9.1, pe celulele cu LK_abs,KEEP ≥ 0,05; A2 = `Σ_c (LK_opp,KEEP − LK_opp,MM) / Σ_c LK_opp,KEEP`, cu LK_opp calculat pe fiecare celulă ca suma respingerilor / suma oportunităților. Dacă o celulă nu are oportunități, LK_opp = 0.
- Bootstrap percentile 95%, 2000 de reeșantionări, împerecheat pe căi și stratificat pe celule, seed 20261231. Celulele selectate pentru A1 se fixează din eșantionul inițial. Reeșantionările în care un raport este nedefinit sunt excluse numai pentru acel raport și se numără cele rămase.
- τ: Wilson 95% bilateral. Se folosește rezultatul de 4000 de căi dacă există, altfel cel de 1000. Intervalul care conține 0,01 este NEDECIS și nu este admis. Pentru cele 18 celule de evaluare, τ pentru KEEP și MM se citește din punctele STRESS corespunzătoare de 52 de săptămâni; pentru celelalte brațe, din STRESS de 47 de săptămâni.
- LK_abs, HARD21 și DD ≥ 30% sub STRESS: CMH bilateral, fără corecție de continuitate. LK_opp pe cale și NET: Wilcoxon stratificat van Elteren, ranguri medii, greutăți 1/(N+1), corecție pentru egalități. Căile fără oportunități au LK_opp = 0. Testele folosesc două grupuri pe strat conform §9.3, deși simularea folosește numere aleatoare comune; dependența este tratată direct în bootstrap.
- F3: 10 brațe × 5 metrici, BH cu m = 50 și q = 0,05. F4: 5 LOO × 5 metrici față de MM, BH cu m = 25 și q = 0,10, numai descriptiv. Testele lipsă intră cu p = 1, fără reducerea lui m.
- Pentru comparațiile F3/F4 se folosesc 4000 de căi dacă ambele brațe le au, altfel 1000. Celelalte raportări folosesc 4000 de căi dacă există.
- Punctele TRIVIAL_NO_TRADE sunt păstrate cu motivul omisiunii. Au DD = 0 și HARD21 = 0; oportunitățile și descompunerea respingerilor se preiau din punctul PROXY corespunzător.
- Verdictul final refuză să ruleze înainte de terminarea P0–P5 sau dacă lipsesc puncte obligatorii.

Modelul `r2_model.py` este neschimbat și reconciliat pentru KEEP cu Mxm.Core (REC-1, REC-2, REC-3 PASS). Brațele non-KEEP rămân ipoteze Python. Diferențele numerice față de autoritatea economică Mxm.Core se raportează separat; acest harness nu emite KILL.

## A2.4 Invarianți și mutanți, scriși după preînregistrare

Codul `research/r2_risk/pre/test_invariants.py` a fost scris pe 2027-01-01, **după** înghețarea preînregistrării și a A1. Testează definițiile I1–I9 și M1–M7 din §6 pe copii instrumentate ale modelului. Nu modifică modelul, parametrii, grilele, seed-urile sau analiza.
Rezultat final: I1–I9 PASS și M1–M7 KILLED. Rulările inițiale au avut erori în fixture-urile testului (costul WCL din test nu era înmulțit cu volumul, starea locală a observerului nu era capturată, o poziție I8 nu era admisă) și fixture-uri care nu distingeau unii mutanți. Au fost corectate numai testele; modelul a rămas identic. Evidența finală este `research/r2_risk/pre/results.json`.
Numele din simulator pentru "oos_rows_seen = 0" este `oos_rows_used = 0`; I8 verifică și respingerea unei intrări cu valoare diferită de zero.

## A2.5 Corecții de execuție, ordine și checkpoint-uri

- Runnerul inițial nu putea fi importat: construcția dicționarului LOO folosea de două ori același argument. Este corectată numai sintaxa, păstrând brațele LOO definite în A1. Runnerul inițial nu a fost rulat și este păstrat ca `research/r2_risk/pre/ablate.original.py`.
- Runnerul refuză abateri ale variabilelor de mediu `TAU_WEEKS`, `TAU_GAPCORR` și `MQR80_SLIPF` de la valorile preînregistrate. `R2_RUN_DIR` schimbă numai directorul rezultatelor, pentru testul izolat; reluarea normală îl elimină.
- Ordinea începe cu PL0: cele 18 celule de evaluare PROXY, 1000 de căi, pentru KEEP, MM, ALL-ELIM, apoi R1–R5 ELIM și R1–R5 REPL. Acestea sunt aceleași puncte ca în P1 și P2 și sunt sărite ulterior. Urmează restul P1–P6.
- La cererea DIRECTOR, runnerul scrie două rezultate intermediare ale descompunerii A1: după primele 54 de puncte și după toate cele 234. Aceasta este o excepție limitată la regula de a comunica doar progresul din §7. Raportul intermediar nu este verdict și nu permite schimbarea planului.
- Fiecare unitate terminată se scrie atomic (tmp, fsync, rename, fsync director) în `run/ckpt/`, după scrierea atomică a datelor pe căi. Checkpoint-ul este marca de terminare; jurnalul JSONL se reconstruiește din el. În plus, un checkpoint durabil de progres se scrie la 120 de secunde. Acesta nu permite reluarea din interiorul unei unități: unitatea întreruptă se recalculează cu același seed. `resume.sh` verifică hash-urile și reia.
- Testul de reluare pe 3 puncte KEEP mici a trecut după SIGKILL: rezultatul este identic cu rularea neîntreruptă, iar punctele terminate nu se recalculează.

## A2.6 Inventarul preînregistrărilor (m-8)

Testul de inventar acceptă numai cele patru manifeste de inventar fixate explicit, verifică sha256 pentru fiecare intrare și respinge amendamentele R2 nedeclarate, inclusiv cu același prefix de nume în afara `research/prereg/`. Modificarea simultană a manifestului și a pinurilor din test rămâne posibilă pentru autor și cere auditul diff-ului.

## A2.7 SHA-256

| Fișier | SHA-256 |
|---|---|
| `research/r2_risk/r2_model.py` | `8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7` |
| `research/r2_risk/pre/ablate.original.py` | `3cadb3667eb47f89a996a7b35bc634dc887712271b8935b0229c9e5d043c021c` |
| `research/r2_risk/run/ablate.py` | `a71a5f038c91e8faa4d6e34188e66965d59a381a2d9c52f1508e6bcb2de7f7ed` |
| `research/r2_risk/run/verdict.py` | `ac08642f61d4916e470fbdd4b6c0d8ff3a88840b3a3619e7bac66f18ac1b2ff3` |
| `research/r2_risk/run/resume.sh` | `3f5d4bf5e280eea284288fd54f46da96e9197acf05cd74c3c9ee1fc2b5841e05` |
| `research/test_r2_verdict.py` | `a951a262504f36de3dab308079803e9b638e80e4a1ca2cffd14be512b103645c` |
| `research/r2_risk/pre/test_invariants.py` | `9a142802f54ee77d5d63a7aadffe4e85fb6bdcb9990783691b7c149e388d8511` |
| `research/r2_risk/pre/results.json` | `05072bd1648f53308e6e35a1b221f3ea5f86dd5de9e97893de57b737e8e542b6` |
| `research/r2_risk/pre/output.txt` | `2c50330f0c3f6d48c935e341e0c4671ae123cb02ef53754528a8f97549767db6` |
| `research/r2_risk/pre/test_resume.py` | `d804c12663cd7d81c2926e04fe60487f07c662efa638c0fd53a9ec78c53042f8` |
| `research/r2_risk/pre/resume_test.json` | `e1a1db3f590cbba89ca8d5c6ceafcb02a9f62558839f2b26bd5ed92dffc6d08c` |

Micro-loturile ×0,1/×0,01 rămân **PENDING_BROKER_COLLECTION (D19/D21)**, colectare read-only COORDINATOR. Nimic după 2025-10-01. Fără modificări `src/`, OWNER_SPEC, LIVE, DEMO sau Cloud.
