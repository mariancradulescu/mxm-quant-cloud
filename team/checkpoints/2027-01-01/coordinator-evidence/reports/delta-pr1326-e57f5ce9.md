# Delta PR #1326 — m-14: leverageId brut sigilat în D3b; ordinal per rulare ordonat după symbolId minim (D3b + D3c)

Data: 2027-01-01 (ora României). Repo-ul `mariancradulescu/mxm-quant-cloud` este **PUBLIC**.

## Identificare
- PR: **#1326** (DRAFT, OPEN), branch `fix/d3b-leverageid-sealed`, bază `main` 7974dbd0 (include #1317 și #1316).
- Head: **e57f5ce96b617133883a12ebed31e81f857a5c2d** (un singur commit peste 7974dbd0). Worktree `/tmp/mc97-d3b` curat; head-ul remote identic.
- CI: run **53127742211** („Verify native foundation”, pull_request) pe e57f5ce96 — **completed / success** (job `verify` success; `r1_e2e_synthetic` ×3 success; pașii D3b, D0/D3c, roster-compare și E2E D3c 73–76 success).
- Rule #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la verificări.

## Fișiere schimbate (7974dbd0..e57f5ce96): 6 fișiere, +363/−11
| Fișier | +/- |
|---|---|
| research/mxm_public_contract_terms.py | 39 +++++- |
| research/mxm_universe_collect.py | 22 ++- |
| research/test_mxm_public_contract_terms.py | 215 +++++ |
| research/test_mxm_universe_collect.py | 77 +++++- |
| research/mutation/d3b/mutants.py | 13 ++ |
| research/mutation/d3c/mutants.py | 8 ++ |

Neatinse: docs/OWNER_SPEC.md, src/Mxm.Core/NativeBrokerContractCosts.cs, checkpoint-*, /workspace/mxm-audit-reports/, external-audit/, artefactele publicate, branch-urile de evidență.

## Schimbarea
- D3b: `build_public_terms` publică leverageId ca ordinal per rulare 1..k; ID-ul brut rămâne doar în `contract_specs.json` sigilat. Maparea `failed_lids` (inclusiv legacy m-4) se face pe ID-urile brute înainte de înlocuire.
- D3b validator/check-tree: valorile distincte non-null trebuie să fie exact {1..k}, altfel `LEVERAGE_ID_NOT_PER_RUN_ORDINAL`; check-tree șterge fișierul clar.
- Decizie DIRECTOR (MC-97): în D3b și D3c ordinalul este ordonat după **symbolId-ul minim** al fiecărui grup de leverage, nu după ID-ul brut crescător (INFO-3).

## Teste (locale)
- `research.test_mxm_public_contract_terms`: 74 OK (include O2 {7,11,13}, diferențial, determinism/ordine după symbolId minim, check-tree, E2E sintetic D3b pe calea collector → write_public_terms → check-tree, cu verificare public/manifest/loguri și diferențial E2E).
- `research.test_mxm_universe_collect`: 130 OK (include O2 {7,11,13} în modul complet și etichetat; testele m-12 actualizate la ordinea după symbolId minim).
- `research.test_mxm_universe_e2e_synthetic`: 3 OK.

## Mutanți țintiți
| Mutant | Înainte | După |
|---|---|---|
| M14-01 D3b ID brut publicat | KILLED | KILLED |
| M14-02 D3b verificare ordinal eliminată | SURVIVED | KILLED |
| M14-03 D3b ordine după prima apariție | KILLED | KILLED |
| M14-04 D3b ID brut publicat doar dacă ≤1000 (O2) | KILLED | KILLED |
| M14-05 D3b verificare acceptă interval deplasat | SURVIVED | KILLED |
| M14-06 D3b failed_lids pe ordinale | KILLED | KILLED |
| M12-5 D3b ordine după ID brut în loc de symbolId minim | — (nou) | KILLED |
| O2-1 D3c ID brut publicat | KILLED | KILLED |
| O2-2 D3c ID brut publicat doar dacă ≤1000 | SURVIVED | KILLED |
| O2-3 D3c verificare ordinal eliminată | KILLED | KILLED |
| M12-5 D3c ordine după ID brut în loc de symbolId minim | — (inversat) | KILLED |

„Înainte” = testele de pe main, măsurate înainte de reordonarea după symbolId minim. După reordonare, toate cele 11 sunt KILLED pe codul final.

Suita completă de mutanți D3b **nu a fost rerulată** (oprită la cerere; mutanții țintiți sunt suficienți pentru acest delta). În logul parțial au apărut supraviețuitori preexistenți declarați: **AU-m1b SURVIVED**, **DL-10 NOT_APPLIED**, **DL-11 SURVIVED** — în afara scopului acestui delta, nemenționați ca rezolvați.

## Inventar (read-only)
`team/mc97-leverageid-inventory.md`, sha256 `e53e24876bddd8ac917a8187017308d646ab5c29d4461680ad88361ccb2549de`. leverageId brut este public în artefactele 18128841508 și 14994706621 și în copiile lor de pe branch-urile de evidență custody-batch-E-small-021 și custody-batch-E-small-001. Conform deciziei DIRECTOR (1), acestea se păstrează neschimbate. Valorile brute nu sunt reproduse aici.

## Riscuri deschise
- Expunerea deja publicată rămâne (decizie DIRECTOR (1)); fix-ul acoperă doar publicările viitoare.
- Ordinea după symbolId minim ascunde ordinea ID-urilor brute, dar gruparea (ce simboluri împart un profil) rămâne vizibilă prin ordinal, ca în schema m-12.
- Consumatorii care ar interpreta leverageId-ul public D3b ca ID brut vor vedea ordinale; nu s-a găsit un consumator care să depindă de valoarea brută (CERCETAT, nu demonstrat exhaustiv).
- Suita completă de mutanți D3b nerulată pe acest head.
- Economic: **NEDEMONSTRAT** (schimbare de confidențialitate a publicării). Fără dispatch, fără merge, fără decriptare.
