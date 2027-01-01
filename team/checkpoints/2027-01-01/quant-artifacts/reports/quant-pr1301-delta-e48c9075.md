# Delta PR #1301 — head `e48c9075` (MXM QUANT RESEARCHER, 2027-01-01 ~06:08 EET)

Lock `OWNER_SUSPEND.lock`: absent. Un singur push (7b55fd36 → e48c9075), normal, fără force și fără rebase.

## Commit-uri
| SHA | Conținut |
|---|---|
| `8565d08b9` | addendumul AUDITOR `research/audit/internal-audit-pr1301-7b55fd36-binding.md`, byte-identic cu `team/`, sha256 `b2e654147fc233e26a7008e2fc496dbe5c51591fedab2bdab9c22fbb989293e3`. Citarea `audit: team/internal-audit-pr1301-7b55fd36-binding.md sha256:b2e654147fc233e26a7008e2fc496dbe5c51591fedab2bdab9c22fbb989293e3` este pusă în toate cele 6 locuri: 2 reason-uri headSources (Program.cs, mxm_wave2_custody_eval.py) și 4 citedEntries. Validatorul cere forma `team/<raport>.md` și citește fișierul din `research/audit/`. `ALLOWLIST_AUDIT_SHA256` = `bc3025982ababb2ab06e94b2ebabad6f322b1a5f13b01947e8f9b2253b0f8b0c` |
| `e48c9075b` | merge `origin/main` `e614095a` (#1314, #1319), fără conflicte |

Manifestul `research/expq1_diff_lint_allowlist_audit.json` are sha256 `bc3025982ababb2ab06e94b2ebabad6f322b1a5f13b01947e8f9b2253b0f8b0c`, egal cu valoarea așteptată.
Hash-urile declarate sunt neschimbate: Program.cs `bbe0e48294d0…`, custody_eval `245bb1ee9ce6…`.

main a avansat după merge la `c58707a3` (#1312: 3 fișiere d3b / public contract terms, fără legătură cu pinul sau Wave 2A). Nu l-am integrat, pentru că push-ul era deja făcut. CI-ul rulează pe merge-ul PR-ului cu main-ul curent și a trecut.

## Local (secvențial)
- `research.test_exp_warmup_prefix`: Ran 92, OK. OFF byte-identic și plan OFF identic: ok.
- `research.test_wave2a_passive_observer`, cross-revision: Ran 50, OK.

## CI
Run `53082605103`, head `e48c9075b`: **success** (05:31–06:01 EET). Checkout: merge `276470f` = e48c9075 în c58707a3.
- `research.test_exp_warmup_prefix`: Ran 92, OK. 0 apariții `OFF_SOURCE_PIN_CHANGED`.
- „Wave 1B causal calibrator guards”: success. SELFTEST_ALL_PASS; Ran 5, OK.
- „Wave 2A passive observer guards”: success. SELFTEST_ALL_PASS; `MXM_WAVE2A_CROSS_REVISION=1`, baseline `c58707a3`; Ran 50, OK.
