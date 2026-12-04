# Verified CLI v3 snapshot and native release boundary

This continues PR764's demonstrated routing correction within OWNER's existing
AUTHENTICATE_ONLY authorization. No broker order, cBot or Cloud operation is
added. The independent Auditor remains in the separate chat; these are Director
technical checks, not a purported independent approval.

| Item | Observed value |
| --- | --- |
| Frozen branch | `security/cli-authenticate-only-v3` |
| Exact snapshot | `2ab57db1ca7b4e6b9d8e74fd06102ed50b38d2a3` |
| Closed tree | `c2284a42e7499451c3e7b0855bf11743b9a46a97` |
| Trusted files | Exactly the seven existing declared executable/policy files |
| SHA-256 closure | `ae2567b920be4422fcec74b79dd0b199e7167b0279d388bb16c8ec376646940b` |
| Native ruleset | `28730125`, active, exact v3 branch, no bypass |
| Native rules | Updates, deletions and non-fast-forward pushes blocked |
| Same-tree update challenge | Refused by GitHub; exact snapshot SHA unchanged |
| Administrative sign-in | Restored through the OWNER-authorized Google sign-in to GitHub |
| CLI environment | Existing `29442408806` / `mxm-r3-ctrader-cli-v1` |
| Observed branch restriction after update | Exactly v3, one branch and zero tags |
| Required reviewer / wait timer | Both remain disabled |
| Administrative bypass | Remains disabled |
| Existing secret names / updates | All three preserved, no value read or changed |

The ruleset was created and read back before the snapshot branch was created.
Its complete actual administrative readback is pinned as
`research/cli-autonomous-native-policy.json`, including the empty bypass list,
resource update markers, ID, exact conditions and source. Runtime comparisons
continue to distinguish a hidden runtime bypass list from the pinned complete
administrative baseline. Old v1/v2 snapshots and rulesets remain unchanged.

The authorized environment branch was updated in place from exact v2 to exact
v3, without a wildcard, additional branch, tag or administrative bypass. The
GitHub UI confirmed: deployment branch rule v3 updated successfully. Secrets
were not accessed or edited. The one-time administrative browser work is
separate from ordinary request routing, execution and result retrieval, which
continue entirely through available GitHub file/PR/merge/read operations.

The command and parser were demonstrated before this cutover:
[candidate push 47293711727](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47293711727)
and [PR execution 47293740091](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47293740091)
both succeeded with 29 tests, real offline Docker execution of the actual
candidate command builder, synthetic semantic validation and verified cleanup.
The full existing native CI for PR764 also succeeded. Local combined focused
checks passed 49 tests after the v3 pin/branch substitutions. The native update
denial is conserved in `ops/cli-autonomous-authentication/v3-native-update-denial.json`.

The current change registers this exact frozen executor but submits no real
request. Before real execution, inspect a fresh no-secret main-to-environment
denial and a frozen v3 dummy with `NativeAutonomousGateVerified=true`, then
submit one protected-main AUTHENTICATE_ONLY request. Authenticate the approved
native trading login, Pepperstone, EUR and textual live environment jointly;
prove process/container/password cleanup and conserve only the closed receipt.
Real authentication and actual response-schema compatibility are not certified
by this registration or by synthetic/network-disabled evidence.
