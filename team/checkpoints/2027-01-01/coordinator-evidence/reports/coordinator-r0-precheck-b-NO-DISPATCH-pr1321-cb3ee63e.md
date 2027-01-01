# COORDINATOR: second R0 dispatch, pre-check (b) FAILED, NO DISPATCH

Written 2027-01-01, around 07:30 Europe/Bucharest (UTC+2). Rule #0: OWNER_SUSPEND.lock was ABSENT at every check.

## Verdict
**STOP before dispatch.** Condition (b) of AUDITOR's final §10 (internal-audit-pr1321-18453239.md, sha256 9a6386517efaa1f2d359362d6d29293be36a5c1375ede90a09dac0d35faa0cea) is violated on src/Mxm.Core. No workflow was dispatched. The second authorized dispatch is still UNUSED. No merge, push, or repo change was made.

## Identifiers (VERIFICAT)
- PR #1321 was MERGED at 2027-01-01T05:23:42Z (07:23:42 UTC+2).
  - PR head at merge: f19428e48fc288c248626eedc3f51cf0df721d63. This is NOT the audited 184532395b962a5a143d649efbb096ccd9232451; the head was updated from main.
  - Squash merge commit on main: **cb3ee63e40c6d41f8601b1da5e8bc719d4e3e13e** (parent c58707a3e37c8fa3df2ce523ef71a92cee9acb57).
- 3 commits from main entered between 71de63f6 and the merge (AUDITOR's "behind 3", which the audit explicitly did not verify):
  - c58707a3 (#1312);
  - e614095a (#1319);
  - **e6d6a4a4 (#1314, "fix(core-gate): free margin unică", merged 2027-01-01T02:26:39Z = 04:26:39 UTC+2)**.

## Pre-check (b)
The check was `git diff 18453239 cb3ee63e` on these paths:
- research/R0Aggregates, research/r0_feasibility_aggregates.py, research/d31_bar_divergence_reference.py, research/*r0*, research/test_r0*;
- research/fixtures/d31_bar_divergence_expected_synthetic_seed11.json;
- src/Mxm.Core;
- .github/workflows/mxm-custody-evaluation-and-research.yml.

Result:
- R0 py/C#/tests and the custody workflow: EMPTY (identical to 18453239).
- **src/Mxm.Core: NOT EMPTY.** 3 files changed, +108/−15, all from #1314 (e6d6a4a4):
  - src/Mxm.Core/CleanSlate/CleanSlateGateAccountMargin.cs: +84, new file;
  - src/Mxm.Core/CleanSlate/CleanSlateObservabilityTelemetry.cs: +19/−15. EvaluateCandidateGate gains new broker margin inputs and a GateAccount trace field on DynamicUniverseCandidateGateOutcome;
  - src/Mxm.Core/CleanSlate/DynamicUniverseEligibilityEngine.cs: +4/−1. The account-validity check changes from `Used > E − Free` to `Free > E − Used`.

## Impact assessment (CERCETAT, not DEMONSTRAT)
- research/R0Aggregates/R0Aggregates.csproj has a ProjectReference to src/Mxm.Core/Mxm.Core.csproj. The R0 tool therefore COMPILES the changed files.
- By name, R0Aggregates uses only these Core types:
  - NativeTickBarAggregator (46 occurrences);
  - AssetClassGapFloorReadOnly (14);
  - NativeContinuousRiskAllocator (10);
  - CleanSlateExposure / CleanSlateExposureKind / CleanSlateSignalCandidateBuilder (1 each).
- It has 0 direct references to CleanSlateGateAccountMargin, CleanSlateDynamicUniverseGate or DynamicUniverseEligibilityEngine.
- A likely conclusion is that the delta does not affect R0 outputs. That stays NEDEMONSTRAT: transitive call paths were not traced, and no build or selftest was run on cb3ee63e.
- #1314 adds margin-related Core code. R0 seals margin fields from public output (m-A); the m-A sealing surface is in R0 Python and is unchanged.

## Required to unblock (decision for DIRECTOR / AUDITOR)
1. AUDITOR delta re-audit of 18453239 → cb3ee63e restricted to src/Mxm.Core (#1314). It must confirm that no R0-reachable path changes (transitive use from the 6 types above) and that there is no new public/sealed surface. It should also re-run the R0 selftest and e2e on cb3ee63e.
2. On GO, DIRECTOR re-issues the dispatch instruction with (b) rebased to cb3ee63e (or a later merge). Inputs are unchanged:
   - profile=r0_feasibility_aggregates, engine=clean_slate_mhtsr, window=annual_2024_2025;
   - supplemental_dev_collection_run_ids=50680886349,50712703160,50712722422,51848628701,51803493962,51944482603,51944484691.

## Not done
- No dispatch (the second authorized one is preserved), no run, no artifact.
- Therefore no §10 (a)/(c)–(k) inspection and no DESCRIPTIVE summary. Economics NEDEMONSTRAT.
