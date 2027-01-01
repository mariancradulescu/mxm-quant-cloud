# QUANT – review cantitativ READ-ONLY PR #1316 (job de custodie R1), head 5125f673

- **PR:** #1316 (DRAFT), head `5125f673841c14d9db7b13d6f9c06d9bd984a740`, bază main `cc332406` (merge-base identic).
- **Data:** 2027-01-01, ~03:10 EET (ora României, UTC+2). **Autor:** MXM QUANT RESEARCHER. **Destinatar:** MXM DIRECTOR.
- **Mod:** READ-ONLY. Fără commit, push, dispatch, merge sau mesaje către alți agenți. Nicio dată țintă autentică R1 și nimic OOS nu a fost citit; testele sunt sintetice. Lock OWNER: ABSENT.
- **Stare economică:** NEDEMONSTRATĂ. Nu s-a rulat nicio evaluare de custodie, deci nu există BRUT, costuri, NET, equity, DD sau HARD21 de raportat.

## Verdict: **APPROVE WITH RESERVATIONS**

Pentru rularea W0 (INTERIM), jobul respectă m = 104, un singur BH final, valurile, p = 1 pentru id-urile neevaluate, fereastra disjunctă pentru H9 și gărzile Dev/OOS. Nu există puncte blocante pentru W0. Rezervele privesc valurile neimplementate (A2-1/A2-2/A2-3/FINAL) și trebuie închise **înainte** de rularea acelor valuri și înainte de BH-ul final.

## Integritatea surselor

| Fișier | sha256 | Rezultat |
|---|---|---|
| team/coordinator-r1-job-delta-eb8643aa.md | 5992483930f310f93c0e51df7e3c009ef877e8b5ba8ff15515f3244417e99e02 | coincide |
| team/coordinator-r1-job-mutation-matrix-5125f673.md | 4549b26dc54a02bbcd23753c30e0e6c8163ae41fb4ff5f266251e5ff427624cb | coincide |
| team/quant-r1-custody-aggregates-job-spec.md (spec) | 5111a05bf271e2b1718ea2976b598e9dd0a6f0170704f31aff72e5c501a1409e | găsit după sha |
| prereg R1 bază / A1 / A2 / A3 | 698d099c / f97e9f61 / 66d9fcc8 / 0f0c3496 | identice pe main și pe head |
| manifest r0_r1_prereg_manifest.json | 22f555b7 | identic pe main și pe head |
| SCHEMA.md | **2e88b5d9**105ffa461cb3b996f807ecbdcfcd495b13ccd1bd99585aa7cb126352 | identic pe main și pe head |

**Discrepanța SCHEMA.md (4d4f40c7 vs 2e88b5d9):** pe main `cc332406`, SCHEMA.md are sha **2e88b5d9**, iar jobul fixează tot **2e88b5d9** (`research/r1_signal/constants.py:32`). Valoarea 4d4f40c7 este versiunea anterioară a aceluiași fișier, de la commit-ul `64ff2062` (adăugarea A3, 2026-12-31 23:12 EET). Commit-ul `88c6494e` (închiderea rezervelor de audit m-1..m-4 pe #1315, 23:53 EET) a schimbat SCHEMA.md în 2e88b5d9, adăugând doar „Regula BH final (obligatorie pentru orice consumator)” (m = 104, un singur pas final, q = 0,10; m = 54/63/106 sunt istorice) și textul din §7. Conținutul squash-uit pe main este cel din 88c6494e. Deci 4d4f40c7 nu e o eroare, ci versiunea dinaintea închiderii rezervelor; pinul corect este 2e88b5d9.

## Tabel de conformitate

| # | Cerință | Dovadă (fișier:linie la 5125f673) | Rezultat |
|---|---|---|---|
| 1a | m = 104, q = 0,10, un singur BH final | constants.py:185 `BH_M_FINAL = 104`; constants.py:49 `BH_Q = 0.10`; engine.py:963-979 `bh_block`: familia = toate `FINAL_IDS`, q calculat doar dacă `final`; stats.py:105-115 BH pe lungimea familiei; acceptance.py:71-80 `_bh_ok` cere m = 104 | CONFORM |
| 1b | Valuri W0 60 / A2-1 16 / A2-2 22 / A2-3 6 | constants.py:186-191 `WAVES`, `WAVE_COUNTS`, `WAVE_OF`; H8 mutat în A2-3 (constants.py:189); prereg.py:278 verifică counts și m din A3 | CONFORM |
| 1c | INTERIM: p = 1 pentru id-urile neevaluate, fără q/verdict | engine.py:955-960 `placeholder_record` (p = 1, qBh None); engine.py:972-976 q doar dacă final și status OK; leak_guard.py:312-313 INTERIM cu q ⇒ exit 15; acceptance.py:52-66 | CONFORM |
| 1d | Nimic nu se schimbă între valuri | pinurile prereg/config/amendamente sunt fixe (constants.py:21-43); prereg.py:339 `check()` | CONFORM |
| 1e | Niciun verdict cu m = 63 | constants.py:193 `A1_DECLARED_BH_M = 63` e doar conținutul declarat al fișierului A1 (verificat ca atare); constants.py:223 `POWER_Z_BH = 2.95` (z pentru m = 63) e folosit doar în puterea H9 (h9.py:46-51), nu în BH. Jobul nu emite verdicte (engine.py:4). Vezi rezerva R3 | CONFORM pentru BH; rezervă R3 pentru putere |
| 2a | H9: verdict doar pe [2024-10-01, 2025-02-01) | h9.py:141,153: p_BH = p din fereastra disjunctă, `pSource = "DISJOINT"`; overlap cu rol DESCRIPTIVE; constants.py:212-213 limitele ferestrei; acceptance.py:159-178 | CONFORM |
| 2b | H11, H12, H14: verdict doar pe fereastra disjunctă | constants.py:196 `CONTAMINATED_HYPOTHESES = ("H9","H11","H12","H14")`; constants.py:205-206 eticheta `verdictWindow`; acceptance.py:87-96 verifică doar eticheta. Formulele A2 nu sunt implementate (constants.py:195 `IMPLEMENTED_WAVES = ("W0",)`) | CONFORM ca etichetă; calculul lipsește (rezerva R1) |
| 2c | SE bootstrap și putere publicate | h9.py:88-101 (se = stdev bootstrap, power, thresholdIc, minNMet); acceptance.py:176-177 | CONFORM pentru H9 |
| 3 | Regula de verdict CONFIRMED/UNCONFIRMED doar cu putere(0,05) ≥ 0,80, altfel INCONCLUSIVE; niciodată KILL sub 0,80; seed 20261231, B = 5000 | Jobul nu emite verdicte (engine.py:4; grep KILL/CONFIRMED/INCONCLUSIVE în research/r1_signal: 0 rezultate), conform spec §4.5:194. constants.py:47-48 `SEED = 20261231`, `BOOTSTRAP_B = 5000`; prereg.py:86-87 verifică seed și B din config | CONFORM (verdictul rămâne la QUANT, după reconciliere) |
| 4 | H8 și H15 PENDING_BROKER_COLLECTION, p = 1 dacă lipsesc; fără TOM/DOW | H8: engine.py:541-543 și :677-683 (PENDING, p = 1); acceptance.py:65. În W0, H8 și H15 sunt în A2-3, deci apar ca placeholder `NOT_EVALUATED_IN_RUN` cu p = 1 (engine.py:955-960). H15 PENDING va fi necesar în A2-3 (neimplementat). TOM/DOW: constants.py:180 `A3_REMOVED_IDS`, scoase din `FINAL_IDS` (constants.py:181-183) | CONFORM pentru W0; rezervă R2 pentru H15 |
| 5 | Dev annual_2024_2025, oos_rows_seen == 0, nimic după 2025-10-01 | pins.py:19 plan fix `window: annual_2024_2025`; workflow mxm-custody-evaluation-and-research.yml:379-384 (alt window ⇒ `MXM_RESEARCH_R1_DEV_ONLY_VIOLATION`); constants.py:10-11 DEV [2024-10-01, 2025-10-01); loader.py: timestamp citit primul, rândurile ≥ 2025-10-01 eliminate înainte de parsarea valorilor; loader.py `second_pass` ⇒ exit 13; engine.py:145 ținta care trece granița = MISSING_OOS_BOUNDARY; acceptance.py:119 `oosZero` | CONFORM |
| 6 | NET = BRUT − spread − comision − slippage + swap | engine.py:812, :829 `net = g − spread − slippage`; comision, swap și EUR sunt null cu status PENDING_BROKER_COLLECTION (engine.py:833-840). NET publicat e parțial (fără comision și swap), declarat prin statusuri | CONFORM cu rezervă: netBps nu e NET complet până la D13/termeni |
| 7 | Schema `mxm.r1.signal-discovery-config.v1`; pinuri din repo | constants.py:44; prereg.py:19-22 căile `research/prereg/...`; r1_signal_aggregates.py:28 `ROOT` = rădăcina repo-ului; fișierele prereg de pe head sunt byte-identice cu main | CONFORM |
| 10 | CI | run 53059811608 „Verify native foundation”, head 5125f673: **success** (job verify success; restul skipped), terminat 2027-01-01 02:35 EET | CONFORM |

Teste locale: `python3 -m unittest research.test_r1_signal_aggregates` → **51 teste, OK** (198 s), pe worktree-ul `team/wt-review-1316` la 5125f673.

## Deviațiile declarate de COORDINATOR (delta 59924839)

| # | Deviație | Evaluare |
|---|---|---|
| 1 | Cheile configs54/bhFamily54 → configsAll/bhInterimNoVerdict + wavesFixed + contaminatedDisjointOnly | **Acceptabilă**: reflectă setul final de 104 și BH final doar cu toate valurile |
| 2 | Exit 20 INTERNAL_ERROR pentru erorile jobului | **Acceptabilă**: separă erorile noastre de verdictele despre date (regula OWNER 2026-12-31) |
| 3 | A2-1/A2-2/A2-3/FINAL neimplementate ⇒ exit 20 înainte de decriptare | **Acceptabilă cu rezervă (R1)**: fail-closed pentru W0; BH final și calculul disjunct H11/H12/H14 nu pot fi produse încă |
| 4 | Pinuri SCHEMA.md 2e88b5d9 și manifest 22f555b7 din main | **Acceptabilă**: sunt versiunile reale de pe main (vezi discrepanța de mai sus) |
| 5 | Limita foldRecords = 10 × id-urile de bază evaluate | **Acceptabilă cu rezervă**: în W0 sunt evaluate 51 de id-uri de bază (H8 e în A2-3), deci limita e 510, nu 540; nu afectează statistica |
| 6 | Schema bază/A1 verificată înaintea lanțului A2/A3 | **Acceptabilă**: ambele dau exit 10 |
| 7 | mxm_wave2_custody_eval.py byte-identic, profil R1 adăugat la runtime | **Acceptabilă** (nu am re-verificat pinul 13839b49 separat; acoperit de testul test_wave2_source_untouched_r1_profile_runtime_only și de CI) |

## Rezerve

- **R1 (înainte de A2-1 și de FINAL):** A2-1/A2-2/A2-3/FINAL nu sunt implementate (constants.py:195; r1_signal_aggregates.py:103-104). Pentru H11/H12/H14 există doar eticheta `verdictWindow = DISJOINT_WINDOW_ONLY`; calculul p-ului pe fereastra disjunctă, SE și puterea pentru ele nu există încă. La implementare trebuie cerut ca p-ul lor să vină din fereastra disjunctă, ca la H9 (h9.py:141).
- **R2 (înainte de A2-3):** H15 trebuie să iasă PENDING_BROKER_COLLECTION cu p = 1 când A2-3 rulează fără D13. `PENDING_CONFIG_IDS` conține acum doar H8 (constants.py:135).
- **R3 (putere):** puterea H9 folosește z = 2,95 (constants.py:223, h9.py:48), bara BH pentru m = 63 din A1. A3 §2 folosește z = 3,102 pentru m = 104. Efectul e mic: când domină 0,03 + 1,96·se, pragul nu se schimbă; unde domină bara BH, puterea e oricum mult sub 0,80. Pragul de 0,80 pentru putere cere se ≲ 0,007, zonă în care domină 0,03 + 1,96·se, deci clasificarea CONFIRMED/UNCONFIRMED/INCONCLUSIVE nu se schimbă. Totuși, puterea publicată pentru BH-ul final trebuie recalculată cu z = 3,102 sau declarată ca fiind pe bara A1.
- **R4 (economic):** `netBps` exclude comisionul și swap-ul (PENDING). Nu se interpretează ca NET complet; reconcilierea cu Mxm.Core (E4) rămâne obligatorie înainte de orice KILL definitiv.
- **Observație de scop:** PR-ul adaugă și fișierele R0 (#1310, încă OPEN, nemerge-uit) și `src/Mxm.Core/NativeTickBarAggregator.cs`. Nu atinge `src/Mxm.Replay/`, `src/Mxm.Cloud/` sau `docs/OWNER_SPEC.md`. Ruta declarată (merge după #1310) trebuie respectată.

## Mutanți proprii (3, doar critici)

Harness propriu: aplicare exact o dată, compilare verificată, restaurare cu verificare sha256, `git status` curat la final.

| Mutant | Modificare | Teste | Rezultat |
|---|---|---|---|
| Q1 | engine.py `bh_block`: m publicat = 63 în loc de 104 | test_bh_family_104 | **KILLED** (FAILED failures=1) |
| Q2 | engine.py `bh_block`: `final = True` mereu (BH intermediar tratat ca final) | test_w0_run_interim_only_its_60_ids, test_final_bh_requires_all_waves, test_bh_family_104 | **KILLED** de toate trei (assertion) |
| Q3 | engine.py `bh_block`: BH final doar pe cele 63 de id-uri bază+A1, restul p = 1 | test_bh_family_104, test_bh_family_54 | **KILLED** de ambele (assertion) |

**Supraviețuitori: 0/3.** Mutanții COORDINATOR 47/47 nu au fost rerulați integral (constrângere de usage); testele lor trec local (51/51) și CI e verde.

## Limite

- Review static plus teste sintetice; nicio rulare de custodie, nicio dată autentică, nimic OOS.
- Punctele 6, 7 și 9 din cererea inițială au fost verificate sumar, conform constrângerii de usage din 02:38.
- Nu am verificat separat pinul wave2 13839b49 și nici identitatea fișierelor R0 cu #1310.
