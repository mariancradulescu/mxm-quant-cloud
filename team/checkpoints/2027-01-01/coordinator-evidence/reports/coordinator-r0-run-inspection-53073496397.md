# COORDINATOR: R0 run inspection, run 53073496397 (final §10 of AUDITOR c4bc43f4)

Written 2027-01-01, around 04:30 Europe/Bucharest (UTC+2). Rule #0: OWNER_SUSPEND.lock was ABSENT at every check.

## Verdict: FAIL, STOP. Hard violation at (a)/(c). NO re-run, NO re-dispatch.

## Identifiers (VERIFICAT)
- PR #1310, final head 280d6dae975d9ddc0d648516925cf537ae25cdc7. This is a merge of main 94c166df (#1320, prereg A4) into c6977057.
  - PR CI verify: SUCCESS.
  - Merged 2027-01-01T02:06:07Z (04:06:07 UTC+2).
- Squash merge commit on main: **71de63f6d81a1e01604ef0e050e2389c2872caf5** (parent 94c166dff4510fbd936783138737fdd32278c974).
- Dispatch: exactly one, on ref main (head sha 71de63f6), workflow `mxm-custody-evaluation-and-research.yml`.
  - Inputs: profile=r0_feasibility_aggregates, engine=clean_slate_mhtsr, window=annual_2024_2025, supplemental_dev_collection_run_ids=50680886349,50712703160,50712722422,51848628701,51803493962,51944482603,51944484691.
  - These 7 ids are the preregistered list the workflow enforces. All other inputs were left at their defaults.
- Run **53073496397**, attempt 1, created 2027-01-01T02:06:20Z. Conclusion **failure**.
  - Job technical: success, 02:06:27Z–02:09:04Z.
  - Job evaluate: failure, 02:09:08Z–02:21:47Z (12m39s).
    - Build: 02:09:18Z–02:10:06Z.
    - Prepare (decrypt + pins): 02:10:06Z–02:14:08Z (4m02s), success.
    - Evaluate step: 02:14:08Z–02:21:45Z (7m37s), exit 1.
- The only artifact is `mxm-r0-feasibility-aggregates-FAILED-DIAGNOSTIC`: id 18373914868, 207 B, digest sha256:c4e1da59d66a5af6c03666492835dc43d82ee8a4c944f2f0c4be789c2b0cb814, expires 2027-04-01T02:06:24Z.
  - Its contents (`check-tree-codes.txt`):
    ```
    MXM_R0_TREE_ACCEPTANCE_NOT_PASSED
    evaluateStatus=5
    ```
- There is NO `mxm-unified-custody-evaluation` artifact, because the workflow ran `rm -rf` on the tree when check-tree failed (fail-closed, by design).

## Diagnosis (VERIFICAT from code @71de63f6 + diagnostic)
- `evaluate()` returns 4 if `usableForR0` is false and 5 if `acceptance.pass` is false. So rc=5 means the document was produced, `usableForR0 == true` and `validate(doc)` passed, but at least one check in `acceptance()` (QUANT_REVIEW_PR1310_S7) was false.
- check-tree then raised MXM_R0_TREE_ACCEPTANCE_NOT_PASSED (r0_feasibility_aggregates.py:789-790).
- **Which check failed is NOT recoverable.** The diagnostic keeps only the MXM_R0_* code, the tree was deleted, and the evaluate step writes no check names to the log.
- The candidates are the 14 checks:
  - parityIdentical13, usableForR0 (which also requires usableForR0Reasons == []), oosPrefixZero, symbols38, records228;
  - sourceCoherent, equitiesEnergyPresent, pinNegativeControlPassed, referenceSha, runtimeWithin180Min;
  - sizeWithin40MiB, termsPendingNeverUnknown, zeroSealedFields, gitHeadCommitRecorded.
- runtimeWithin180Min is practically excluded: the evaluate step lasted 7m37s in total. Every other candidate is NEDEMONSTRAT.
- Design gap (engineering finding): the FAILED-DIAGNOSTIC must also carry the names of the false acceptance checks. These are booleans only and contain no values. Without them, one single-dispatch run was spent without identifying its cause. Fixing this needs a follow-up PR plus AUDITOR before any second dispatch, and that second dispatch is a DIRECTOR decision.

## §10 table
| Item | Status | Evidence |
|---|---|---|
| (a) success, attempt 1, exactly 1 artifact mxm-unified-custody-evaluation, 4 files, sha256sum -c | **FAIL (hard)** | conclusion=failure, attempt=1. The only artifact is FAILED-DIAGNOSTIC 18373914868. No tree. |
| (b) revision = gitHeadCommit = merge; diff c6977057→merge on R0/Core/workflow empty | PRE-CHECK PASS / post NOT VERIFIABLE | `git diff c6977057 71de63f6 -- research/R0Aggregates research/r0_feasibility_aggregates.py research/d31_bar_divergence_reference.py src/Mxm.Core .github/workflows/mxm-custody-evaluation-and-research.yml` = empty. The run's head_sha is 71de63f6. revision.txt is not available because the tree was deleted. |
| (c) check-tree rc 0, receipt, acceptance.pass true, all checks incl. zeroSealedFields | **FAIL (hard)** | check-tree: MXM_R0_TREE_ACCEPTANCE_NOT_PASSED. evaluateStatus=5, so acceptance.pass=false. |
| (d) parity IDENTICAL 13, H1/M5 sha Py==Cs | NOT VERIFIABLE | tree deleted |
| (e) oos=prefix=0 (global + 228 records), 38 symbols 13 TICKS + 25 M5, equities/energy | NOT VERIFIABLE | tree deleted |
| (f) referenceSha256 fa251739…, implementation, symbol sets | NOT VERIFIABLE | tree deleted. No MXM_R0_D31_REFERENCE_HASH_MISMATCH was raised, because evaluate reached rc 5. |
| (g) ≤ 40 MiB, totalSeconds ≤ 10800, job duration | size NOT VERIFIABLE; duration OK | evaluate step 7m37s; job evaluate 12m39s; technical 2m37s |
| (h) termsStatus ∈ {CAPTURED, PENDING_BROKER_COLLECTION}; spreadP50Bps finite, H1 nValid > 0 | NOT VERIFIABLE | tree deleted |
| (i) sealed_hits empty; grep over JSON + job log | JSON NOT VERIFIABLE; **log PASS** | `grep -ciE 'swap\|commission\|margin\|leverage\|acct\|account\|minlot\|ddblocaj\|wclmin\|razor\|esma\|retail\|hedged\|netting\|islive'` over `gh run view 53073496397 --log` (1209 lines) = **0**. The diagnostic artifact holds only a code and an rc. |
| (j) low-n gaps, basis ≥ floor | NOT VERIFIABLE | tree deleted |
| (k) D32/ddBlocaj/min-lot/commission/Core variants absent from public | NOT APPLICABLE | no public output was produced |

## Public aggregates (DESCRIPTIVE)
None. The run produced no valid artifact, so there are no spread medians, σ of returns, gap bases or correlations to report. **Economics: NEDEMONSTRAT** (no BRUT/NET/DD/HARD21/equity).
- D31/D06/gaps/weekly/correlations remain NOT PRODUCED.
- D32 stays deferred to the custody consumer.
- This failure is our code/acceptance issue, NOT a broker data issue. Prepare and decrypt passed and the tool reached the acceptance stage.

## Actions NOT taken (per mandate)
No re-run, no second dispatch, no merge, no change to the repo.
