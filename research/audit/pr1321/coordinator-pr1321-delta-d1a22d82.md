# PR #1321 delta: run 53073496397 (evaluateStatus=5, MXM_R0_TREE_ACCEPTANCE_NOT_PASSED) - root cause, fix, diagnostic (head d1a22d82)

## Root-cause verdict (DEMONSTRATED on synthetic, same entrypoint as the workflow)
The supplemental terms are labelled with the shared Wave 2 name map (infer_asset_class / infer_factor in mxm_wave2_custody_eval.py). 13 of the 25 preregistered supplemental symbols are absent from that map, so they reached the public aggregate as assetClass "unknown"; acceptance check termsPendingNeverUnknown became false and evaluate exited 5, check-tree emitted MXM_R0_TREE_ACCEPTANCE_NOT_PASSED. Unknown on main 71de63f6 synthetic: ['ADAUSD', 'AUDUSD', 'AUS200', 'DOGEUSD', 'GER40', 'NAS100', 'NZDJPY', 'NZDUSD', 'SOLUSD', 'UK100', 'US30', 'USDCAD', 'XRPUSD'].

Ranked hypotheses: (1) termsPendingNeverUnknown via unmapped supplemental classes - CONFIRMED (only false check, exact 13 symbols); (2) zeroSealedFields false positive after SEAL/D32 - REJECTED (true before and after, 0 sealed hits on the projected public doc); (3) symbols38/records228 counts - REJECTED (38/228); (4) parity/oos-prefix/size/runtime/pin/head - REJECTED (all true). The real run's public log carries no per-check values (diagnostic gap, closed below); the synthetic reproduction matches its exit 5 and code exactly. Whether the real run failed ONLY on this check is not demonstrable from its log; the new named diagnostic makes the next dispatch self-reporting.

## Reproduction path
research/test_r0_e2e_synthetic_acceptance.py stages a realistic work dir (13 tick symbols from the synthetic fixture + 25 supplemental M5 symbols with terms, supplemental manifest, r0-pins) and runs the same sequence as the workflow: r0.evaluate (C# R0Aggregates tool -> public_projection/SEAL -> validate -> acceptance) -> revision.txt + SHA256SUMS -> r0.check_tree. Before = main 71de63f6 worktree, After = 8c37559a (code unchanged at d1a22d82).

| check | before (main 71de63f6) | after (fix) |
|---|---|---|
| equitiesEnergyPresent | true | true |
| gitHeadCommitRecorded | true | true |
| oosPrefixZero | true | true |
| parityIdentical13 | true | true |
| pinNegativeControlPassed | true | true |
| records228 | true | true |
| referenceSha | true | true |
| runtimeWithin180Min | true | true |
| sizeWithin40MiB | true | true |
| sourceCoherent | true | true |
| symbols38 | true | true |
| termsPendingNeverUnknown | false | true |
| usableForR0 | true | true |
| zeroSealedFields | true | true |
| **evaluate rc / check-tree** | **5 OUTCOME MXM_R0_TREE_ACCEPTANCE_NOT_PASSED** | **0 OUTCOME rc=0** |

## Changes
- Fix: R0_UNIVERSE_CLASSES labels exactly the 13 preregistered symbols (FX 4, index 5, crypto 4); only an "unknown" Wave 2 label is replaced; every label matches Core AssetClassGapFloor (gapFloorPct asserted: FX 2%, index 2.5%, crypto 5%). The guard is NOT loosened: any other unknown symbol still fails termsPendingNeverUnknown.
- Diagnostic: check-tree now emits MXM_R0_TREE_ACCEPTANCE_NOT_PASSED:FALSE=<names> - names only from the fixed 14-name list on the recomputed acceptance, no values, no sealed data; the workflow grep pattern carries the suffix into r0-FAILED-DIAGNOSTIC/check-tree-codes.txt (tested against the real YAML pattern).
- CI gate: verify.yml runs python -m unittest research.test_r0_e2e_synthetic_acceptance (all 14 true + check-tree rc 0, pre-fix reproduction rc 5 with named diagnostic, Core-class agreement); a test asserts the step exists.
- Mutation: 16/16 killed, 0 survivors (see matrix).

No src/ change, no docs/OWNER_SPEC.md change, no OOS/real data, no secrets.
