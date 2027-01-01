# R2 — invarianți I1–I9 și mutanți M1–M7

Către: MXM DIRECTOR. Autor: MXM QUANT RESEARCHER.
Rulare finală: 2027-01-01 02:44:28 EET – 2027-01-01 02:44:30 EET. Rezultat: **I1–I9 9/9 PASS; M1–M7 7/7 KILLED**.

Codul de test este nou și a fost scris **după** preînregistrarea e4db66ff și A1 3a38e07c. Aplică definițiile din prereg §6. Nu modifică modelul, parametrii, grilele, seed-urile sau analiza preînregistrată. Modelul are același SHA înainte și după teste.

| Test | Rezultat | Detalii |
|---|---|---|
| I1 | PASS | {"paths": 8, "weeks": 1, "admits": 110, "compared_fields": 24} |
| I2 | PASS | {"paths": 8, "weeks": 1, "identical_fields": 25, "unforced_r1_elim_differs": true} |
| I3 | PASS | {"keep_factor_cap": 162, "r2_elim_factor_cap": 0, "r2_elim_admits": 90} |
| I4 | PASS | {"R3-ELIM": {"admission_checks": 95, "guard_checks": 29}, "R3-REPL": {"admission_checks": 95, "guard_checks": 29}} |
| I5 | PASS | {"R4-ELIM": {"default_reserve_closes": 0}, "R4-REPL": {"default_reserve_closes": 0}, "repl_position_checks": 522, "mandatory": 350, "nonmandatory": 172, "keep_control_reserve_closes": 1} |
| I6 | PASS | {"admissions_checked": 133, "positive_hazard_checks": 2, "max_sum_h_over_hstar": 0.9058203195732528, "tau_rejections": 6, "scope": "R2-REPL și MM; celelalte brațe nu folosesc bugetul τ"} |
| I7 | PASS | {"admission_state_checks": 240, "global_stop_checks": 58, "empty_book_checks": 1, "initial_empty_book": {"open": 0, "buffer": 0.0}} |
| I8 | PASS | {"floating_dd": 0.0315319405623129, "final_net": -2.2979108434691398, "observations": 60, "oos_rows_seen": 0, "oos_input_rejected": true} |
| I9 | PASS | 18 brațe × 100 căi blocate; 12300 evaluări după blocaj fără scurtătură; 0 admiteri după blocaj. |
| GLOBAL_STOP (suplimentar) | PASS | {"exact": {"boundary_checks": 6}, "checks": 0, "states_distinguishing_buffer": 0} |
| BOUNDARY (suplimentar) | PASS | {"-1.0": "reject", "0.0": "reject", "1.0": "admit"} |
| KELLY_WCL (suplimentar) | PASS | {"kelly_and_wcl_checks": 40} |

| Mutant | Definiție | Rezultat | Detectat de |
|---|---|---|---|
| M1 | buget τ cu parametri PROXY în loc de STRESS | KILLED | I6 |
| M2 | B_t aplicat doar la admitere, nu și la oprirea globală | KILLED | GLOBAL_STOP |
| M3 | > înlocuit cu ≥ la condiția strictă de admitere (prereg 4.1) | KILLED | BOUNDARY |
| M4 | m* aplicat și la costuri | KILLED | KELLY_WCL |
| M5 | R4-REPL cu distanța curentă | KILLED | I5 |
| M6 | podeaua 0,72 rămasă în room-ul Kelly din MM | KILLED | KELLY_WCL |
| M7 | ĝ cu floor de clasă în R3-REPL | KILLED | I4 |

Doar o eroare de aserțiune este considerată detectare; o eroare de execuție nu omoară mutantul. Instrumentarea nu schimbă rezultatul modelului.

Rulările preliminare sunt păstrate în `results.initial.json`, `output.initial.txt`, `results.second.json`, `output.second.txt`. Au existat erori în codul de test: predicția WCL omitea înmulțirea costului cu volumul; recorderul I8 nu captura variabilele apelantului; fixture-ul I8 nu admitea poziția. Fixture-urile I4 și I6 au fost extinse pentru a distinge M7 și pentru a verifica un pericol τ pozitiv. Nu a fost modificat niciun cod al modelului.

Reconcilierea KEEP cu Mxm.Core (C#) rămâne REC-1, REC-2, REC-3 PASS (`team/quant-r2-reconciliation-v2.md`). Testele acestea sunt fixture-uri scurte; brațele non-KEEP nu sunt implementate în Core și nu permit KILL.

## Evidență

- `/workspace/mxm-work/r2-risk/pre/test_invariants.py`: `9a142802f54ee77d5d63a7aadffe4e85fb6bdcb9990783691b7c149e388d8511`
- `/workspace/mxm-work/r2-risk/pre/results.json`: `05072bd1648f53308e6e35a1b221f3ea5f86dd5de9e97893de57b737e8e542b6`
- `/workspace/mxm-work/r2-risk/pre/output.txt`: `2c50330f0c3f6d48c935e341e0c4671ae123cb02ef53754528a8f97549767db6`
- `/workspace/mxm-work/r2-risk/pre/results.initial.json`: `cab290f6ba7a9cd8f68479faaeae913575068e88df4a3b2bdd7a4b22156f839a`
- `/workspace/mxm-work/r2-risk/pre/output.initial.txt`: `8cd6f2ff677b8dfa65892ca9507380fd528e182671a2b2a11690383fa0d127cd`
- `/workspace/mxm-work/r2-risk/pre/results.second.json`: `f6683217cbaa19605f78e49f28161f2da4062d3af652eeeb6484d58682931e11`
- `/workspace/mxm-work/r2-risk/pre/output.second.txt`: `6bf706275946f103c00e7bfd44b2367f1f79c70140713b43d432a47b69d800ff`
- model `r2_model.py`: `8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7`
- Copii comise în PR #1319, head `6c31aa2353bc08781605bf2f5389db9fa5f5c62d`, director `research/r2_risk/pre/`.

BRUT, costuri, NET, equity, DD, HARD21, recurență: nu este un rezultat economic și nu este o rulare de ablație. Economic: **UNDEMONSTRATED**. Micro-loturi: `PENDING_BROKER_COLLECTION (D19/D21)`, colectare read-only COORDINATOR.
