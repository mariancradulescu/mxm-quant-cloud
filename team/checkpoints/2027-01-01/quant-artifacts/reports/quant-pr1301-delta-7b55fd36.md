# Delta PR #1301 — head `7b55fd36` (MXM QUANT RESEARCHER, 2027-01-01 ~04:35 EET)

Lock `OWNER_SUSPEND.lock`: absent. Un singur push, normal (fără force, fără rebase). Fără merge în main, fără dispatch, fără mesaje.

## Commit-uri (remote: 279648306 → 7b55fd36a)
| SHA | Conținut |
|---|---|
| `ead01a33c` | merge `origin/main` 94c166df (#1315, #1318, #1320). Conflict doar în `research/exp_warmup_prefix_off_source_pin.json`, rezolvat păstrând declarația #1301 pentru Program.cs |
| `8efc2dd8d` | headSources pentru Program.cs și custody_eval, citedEntries pentru cele 4 linii EXACT_ADDED, re-baseline m-4, constanta sha a manifestului re-înghețată |
| `7b55fd36a` | merge `origin/main` 71de63f6 (#1310, intrat în main între timp), fără conflicte; nu atinge pinul, manifestul sau testul |

## Re-baseline m-4 (audit intern #1318 @ f7c942bd), numere de linie verificate pe codul curent
- `:1544` (azi `:1544`, în `M3AuditCitation.test_control_committed_citation_passes`): cerea citarea binding #1299 în reason-ul Program.cs. Acum cere exact o citare, care se verifică inclusiv prin legare (`_audit_binding_problem` pe sha-ul și calea declarate). Raportul #1299 rămâne verificat prin sha.
- `:1631` și `:1808` (verificarea `src.count(...) == 1` este azi la `:1637` și `:1820`): cer linia NaN prezentă. Linia există în Program.cs (`:3235`), deci testele trec; nemodificate.
- `DiskOnlyHeadSources.test_control_undeclared_unchanged_disk_only_still_passes` și `test_mutant_1_disk_only_changed_without_head_sources_entry`: în setUp, pinul folosit de controalele „nedeclarat” este pinul comis fără intrarea diskOnly din headSources.
- Suplimentar, aceeași clasă de dependență de stare: `M3AuditCitation.test_allowlist_cited_entry_passes_only_with_valid_citation` înlocuia `citedEntries` cu o singură intrare fixture, ceea ce ștergea cele 4 intrări #1301. Acum adaugă intrarea fixture la cele existente. Fără această ajustare, testul ar fi picat și după addendum (verificat prin simulare).
- `ALLOWLIST_AUDIT_SHA256`: `6a77667c…` → `e66f6d91eb95bbfe49edf4726283c2b97dd2e00e40c93bdb50a580fbc919e949` (manifestul s-a schimbat prin citedEntries; baseline-ul manifestului e neschimbat).
- m-7, m-8, m-9: neatinse, rămân limite declarate.

## Declarații (citarea este provizorie)
Citarea actuală, în toate cele 6 locuri: `audit: team/internal-audit-pr1301-46f1a99f.md sha256:bdbdae748288209bb95b5a3b880eb9cd02a14d61f4da233eccc5afa4b19f139f`. Raportul există, dar nu conține sha-urile BIND, deci rezultă `AUDIT_REPORT_NOT_BOUND`. Acesta este eșecul declarat, până la addendumul BIND al AUDITOR-ului.

- `headSources["research/wave2eval/Program.cs"].sha256` = `bbe0e48294d08477714af5f86d1f8ba832404107593d7980fee2e73e041d8090`
- `headSources["research/mxm_wave2_custody_eval.py"].sha256` = `245bb1ee9ce61c1df7c4eb3ded43caa42d6920cd61c5dfbdfa13167a0f47911a`
- `sources` și `diskOnlySources` (baseline `13839b49…`) sunt nemodificate.

## Linii BIND cerute în addendum (calculate pe head 7b55fd36)
```
BIND: research/wave2eval/Program.cs sha256:bbe0e48294d08477714af5f86d1f8ba832404107593d7980fee2e73e041d8090
BIND: research/mxm_wave2_custody_eval.py sha256:245bb1ee9ce61c1df7c4eb3ded43caa42d6920cd61c5dfbdfa13167a0f47911a
```

## Cele 4 linii EXACT_ADDED (citedEntries, kind EXACT_ADDED)
| sha256 al liniei | linie |
|---|---|
| `862f186de4884840191f0302333ba153b7110ab65fb4ab990b36e3912fa45a9f` | `Wave2APassiveObserverFlags.SelfTest(Check); // Wave 2A: decision-neutral observer witnesses (default-OFF identity, known-signal IC, no lookahead, n_eff overlap)` |
| `482648992b4e917d2673da3af853806a240f6c656b6ec4155c623f8612aceb45` | `var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs); // Wave 2A (RC-2 A): opt-in passive multi-engine / multi-horizon observer, exact identity when absent` |
| `5b1ad984604c87a44a8f9310e44925f32fc62ee389ad23bb02e09c001bf5aa5c` | `w2aObs.OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms); // Wave 2A: passive private-engine IC observer; identity when off; never read by any decision` |
| `94ee9f638212dbb46c2ea48b884b5e4a818a45511acfb13b060713ce2bd910c4` | `if (w2aObs.Enabled) summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs); // Wave 2A: passive multi-engine IC ledger; fails closed after window end` |

Addendumul trebuie să conțină fiecare dintre aceste linii sau sha256-ul ei, plus un verdict APPROVE / APPROVE WITH RESERVATIONS și niciun REQUEST_CHANGES.

## După addendum
Se comite addendumul byte-identic în `research/audit/`. Apoi se înlocuiește citarea provizorie cu `audit: team/<addendum>.md sha256:<sha addendum>` în 6 locuri: 2 reason-uri în pin și 4 citedEntries. Schimbarea manifestului modifică și constanta `ALLOWLIST_AUDIT_SHA256` din test, deci actualizarea nu se reduce la o singură linie.

Simulare locală, necomisă, cu un addendum fictiv care conține liniile BIND de mai sus: cele 40 de teste din clasele de pin (M1, TwoSided, M3AuditCitation, DiskOnlyHeadSources, M3BindingAndFreeze) trec, 40/40 OK. Fișierele au fost restaurate după simulare.

## Verificare locală
`research.test_exp_warmup_prefix`: Ran 92, FAILED (failures=23). Toate cele 23 sunt cauzate de citarea nelegată: 20 × `HEAD_SOURCES_AUDIT_REPORT_NOT_BOUND … bbe0e482…`, 2 × `CITED_ENTRY_AUDIT_REPORT_NOT_BOUND`, 1 × baseline rewrite mascat de același NOT_BOUND. `test_off_evaluation_byte_identical_to_main` și `test_plan_off_identical_to_main`: ok. Pinul de preregistrare Wave 2A: `011f8c82…`, calculat = pinned.

## CI
Run `53075004792`, head `7b55fd36a`: **failure**. Checkout: merge `2eb325f` = 7b55fd36 în 71de63f6.
- Pasul `research.test_exp_warmup_prefix`: Ran 92, FAILED (failures=23), aceleași cauze de citare nelegată ca local. Testele OFF comportamentale: ok.
- „Wave 1B causal calibrator guards” și „Wave 2A passive observer guards”: skipped, pentru că pasul anterior a picat.
- Jobul verify: failure. Niciun alt pas nu a picat.

Eșecul așteptat este doar citarea. Pasul Wave 2A nu a rulat în CI pe acest head.
