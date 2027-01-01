# Delta PR #1317 — head de conținut 36e0e49d3

Branch: `fix/universe-d3c-exclusion-bounds` (draft). Baza: merge normal `origin/main` `c58707a3e`. Fără rebase, fără force-push.

Rule #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la commit/push.

## Ce este pe branch

- M-2 / m-9 / m-11 / I-9 / m-10, job roster-compare, mod `INCOMPLETE_ROSTER_REFERENCE_ABSENT`, ladder marjă sigilată, unealta lot-diff, regula broker-evidence.
- Teste care omoară supraviețuitorii Q01/Q04/Q05 și majoritatea supraviețuitorilor roster/d3b.
- Acceptanță E2E sintetică în CI (`verify.yml`): `research.test_mxm_universe_e2e_synthetic`.

## Mutanți (ultimul rezultat per id)

| Suită | Total | KILLED | Supraviețuitori |
|---|---:|---:|---|
| d3c | 124 | 123 | Q02 |
| d3b | 102 | 100 | DL-11, AU-m1b |
| roster | 25 | 23 | R04, R13 |
| total | 251 | 246 | 5 echivalenți |

Supraviețuitori, toți echivalenți (nu schimbă rezultatul observabil):

- **Q02** `reference is None and ...`: `basis == "UNEXPLAINED"` apare numai când lista de referință lipsește, deci condiția `reference is None` este redundantă.
- **DL-11** scoate enum-ul `dynamicLeverageStatus` din `_ENUM_STR`. Câmpul este sigilat și refuzat de `refuse_sealed_keys` înainte de verificarea enum, deci ramura enum nu este atinsă pe documentul public.
- **AU-m1b** scoate `if st is None and src_tiers: st = OK`. Blocul anterior, când `dynamicLeverageStatus` lipsește, atribuie deja OK / FAILED / NOT_REQUESTED, deci `st` nu mai poate fi `None` la această linie.
- **R04** scoate verificarea numărului de rânduri ale referinței. Un număr diferit de 5339 este respins ulterior de `PUBLIC_REFERENCE_IDS_INVALID` (R14), care cere exact 5339 id-uri publicate.
- **R13** scoate `refuse_sealed_keys` din validarea output-ului roster. Schema este închisă, iar niciuna dintre cheile permise nu este cheie sigilată, deci o cheie sigilată este respinsă oricum de schemă / allowlist.

I9-01, I9-02, I9-03 rămân SURVIVED pe suita d3b, dar sunt KILLED de `research.test_mxm_universe_collect`.

## E2E sintetic (regula DIRECTOR)

Testul rulează aceleași entrypoint-uri ca workflow-ul:

- `research.mxm_universe_collect` `main()` pentru `collect` și `check-tree`
- `research.mxm_universe_roster_compare` `main()` pentru `compare` și `check-tree`

Date sintetice, fără rețea, fără dispatch. Driverul înlocuiește brokerul cu `FakeBroker`. Pentru roster-compare, pin-urile și recipientul sunt înlocuite în proces cu digesturile și amprenta fixture-ului sintetic, astfel încât verificările de pin să ruleze; constantele de producție nu sunt schimbate pe disc. Pașii de download GitHub nu sunt executați.

Rezultat local pe 36e0e49d3: 3/3 OK.

### D3c mod complet (referință sintetică 5339, marjă ON)

- collect_exit_0: true
- valid_public_terms_present: true
- labelled_table_absent: true
- manifest_complete: true
- roster_5339: true
- lot_fields_public: true
- commission_not_public: true
- check_tree_exit_0: true
- check_tree_guard_ok: true

### D3c mod INCOMPLETE_ROSTER_REFERENCE_ABSENT (5345, referință absentă)

- collect_exit_nonzero_not_valid: true
- labelled_table_present: true
- valid_public_terms_absent: true
- label INCOMPLETE_ROSTER_REFERENCE_ABSENT: true
- single_reason ROSTER_DRIFT_UNEXPLAINED: true
- complete_false: true
- lot_fields_public: true
- check_tree_accepts_labelled_tree: true

### Roster-compare

- compare_exit_0: true
- check_tree_exit_0: true
- guard_ok: true
- reference_count_5339: true
- published_fields_only (symbolId, symbolName, category): true
- delta_added_removed (8 / 2): true
- no_margin_or_account_leak: true

## Suite locale pe arborele 278daa4c7 (după merge main)

- d3b `research.test_mxm_public_contract_terms`: 66 OK
- d3c `research.test_mxm_universe_collect`: 120 OK
- roster + E2E: 25 OK
- unified + P05: 48 OK
- verified artifact retry: 14 OK

## Lot-diff și broker-evidence

Prezente: `research/mxm_universe_lot_diff.py` și testul `LotDiffTests`; regula în `research/mutation/d3c/README.md` și în cod (`PROVIDER_NO_DETAILS` numai din răspunsul brokerului; erorile proprii sunt `FAILED_*`).

## Ordine cerută

AUDITOR → merge → UN singur dispatch de comparație (run_attempt 1) → PR mic separat care comite lista de referință → D3c.

QUANT poate folosi tabelul lot/micro și marjele dintr-o rulare etichetată `rosterStatus: INCOMPLETE_ROSTER_REFERENCE_ABSENT` numai cu această etichetă. Rularea completă ulterioară, după lista de referință, trebuie să raporteze diff-ul per simbol pe câmpurile lot (așteptat 0).

Pragul 53 este o alegere de inginerie, NEDEMONSTRAT.

## Rezerve

- PR rămâne draft. Nu s-a făcut merge și nu s-a făcut dispatch.
- Lista `research/universe_reference_roster.json` nu este comisă.
- CI pe head-ul final trebuie confirmat după acest raport.
