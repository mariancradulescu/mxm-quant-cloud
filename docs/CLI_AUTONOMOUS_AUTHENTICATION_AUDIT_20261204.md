# Autonomous AUTHENTICATE_ONLY — executable audit and native secret boundary

OWNER has accepted the authentication-only scope and residual identity risk, entered the three existing secrets and explicitly rejected recurring personal approvals. No new credential, account, application or external gate service is introduced. Existing `OWNER_SPEC`, main protection, OAuth secrets and historical research code remain unchanged.

## Native boundary instead of self-modifiable checks

Removing `required_reviewers` while leaving arbitrary main workflows eligible would let a Contents/workflow writer replace the secret-reading code and bypass a check implemented in that same code. A hash check on mutable main is insufficient. The alternative uses **a separate immutable execution ref inside the same repository**, not a new repository or product.

1. A minimal snapshot branch `security/cli-authenticate-only-v2` contains exactly the seven files declared by `research.cli_autonomous_authentication.TRUSTED`. Its only workflow is `owner-cli-autonomous-executor.yml`. A checked-out tree containing another workflow, Python shadow module, artifact, cBot or other tracked file is rejected. All imported project code is in that snapshot; dependencies are Python standard library, pinned official GitHub actions, GitHub-hosted Ubuntu runner and the already verified official Spotware image digest.
2. The active branch ruleset `mxm-cli-authenticate-only-v2-immutable` blocks **updates, deletion and force pushes**, matches only that exact ref and has an empty bypass list, including no administrator/App exception. Main development is not locked. The ruleset is a native GitHub enforcement boundary against ordinary Contents/workflow writers; it cannot be altered by the job tokens used here.
3. The existing environment `mxm-r3-ctrader-cli-v1` permits **only that exact branch**, no main, wildcard, tag or PR ref. Administrative bypass stays disabled. Only after the immutable-ref protection is installed, read back and challenged is the obsolete required-reviewer rule removed. Secrets remain in the existing environment with the same names/values.
4. GitHub evaluates the environment branch restriction against the actual workflow run's `GITHUB_REF`, before starting the secret job. Dispatching the workflow at another ref, calling a reusable workflow from mutable main, adding a new workflow to main or supplying an alternative checkout cannot gain the environment. The frozen branch has only one entry point and cannot be changed through normal repository writes.

The frozen preflight verifies the actual native environment policy, exact executor ref, active ruleset and effective rules returned by GitHub. The complete administrative no-bypass readback is pinned as the seventh immutable file, `research/cli-autonomous-native-policy.json`. Runtime must match its exact ruleset ID, source, public configuration, created/updated timestamps (UTC normalized) and GitHub-reported `current_user_can_bypass=never`. A visible runtime bypass list must also be empty. An omitted list is explicitly reported as hidden, not converted to an empty list; its accepted state comes from the exact pinned administrative readback. Missing/mismatched version markers or changed public rules fail closed. These timestamps are read-only resource update markers, not a claim to have called the separate administrative ruleset history/version API. Repository-administrator integrity remains the stated trust root. The old `require_protection_metadata` remains unchanged for its original manual architecture. The new, separate `require_autonomous_protection_metadata` requires the alternative boundary; it does not skip the former check in order to call the old real flow.

Official applicability: [GitHub environments](https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments), [ruleset creation/Free public repositories](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/creating-rulesets-for-a-repository), [restrict updates/deletions](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets), [effective branch rules REST](https://docs.github.com/en/rest/repos/rules#get-rules-for-a-branch). Required reviewers are optional. No paid third-party deployment-protection App is assumed or installed.

## Exact executable files and registration

- `.github/workflows/owner-cli-autonomous-router.yml`: tests/package and credential-free main router.
- `.github/workflows/owner-cli-autonomous-executor.yml`: frozen-only admission, separated dummy/real jobs and result conservation.
- `research/cli_autonomous_authentication.py`: native policy, closed tree/request, immutable origin, one-shot reservation, routing and runtime binding.
- `research/test_cli_autonomous_authentication.py`: adversarial policy, source, workflow, hidden-field, version-marker and request tests.
- `research/cli-autonomous-native-policy.json`: the actual complete administrative ruleset readback, preserved verbatim in the immutable code closure; no credential values.
- `ops/cli-autonomous-authentication/executor-ruleset.json`: exact desired native ruleset.
- `ops/cli-autonomous-authentication/environment-required.json`: exact desired environment cutover, preserving secrets.
- `ops/cli-autonomous-authentication/executor.json`: added only after the actual snapshot exists; contains its exact SHA/digest and the reference to OWNER's real scope acceptance. No invented approval or placeholder SHA is deployed.

The SHA-256 closure includes the workflow and every project module imported by the executor. The frozen snapshot SHA identifies its whole tree. An independently audited source can be checked against both, without trusting a mutable main approval flag. Installing a different executor version requires another deliberate audited native-root update; a routine main PR is intentionally unable to replace the approved secret reader. Routine authentication requests do not change this root or require a personal approval.

## GitHub connection → request → Actions → result

The Director uses ordinary connected GitHub file/PR operations to add **one** request file through the protected main PR/check/merge flow:

```json
{
  "Schema": "MXM_CLI_AUTONOMOUS_REQUEST_V1",
  "RequestId": "unique-request-id",
  "Operation": "AUTHENTICATE_ONLY",
  "ExecutorRevision": "EXACT_REGISTERED_FROZEN_COMMIT"
}
```

This example is explanatory, not an actual request. No secret, account override, command, image, model, input path, arbitrary checkout or artifact is accepted. `DUMMY_AUTHENTICATE_ONLY` uses static synthetic values outside the real environment and disables Docker networking; it deliberately does not log in to cTrader.

The main router has no environment and no cTrader secret reference. Its narrowly scoped ephemeral `GITHUB_TOKEN` has Actions write only to call the official `workflow_dispatch` endpoint at the **fixed frozen branch**. This trigger is officially supported with `GITHUB_TOKEN`; no permanent token or new OAuth permission is needed. The connection itself does not need a workflow-dispatch tool. [Official trigger exception](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/trigger-a-workflow), [dispatch REST](https://docs.github.com/en/rest/actions/workflows#create-a-workflow-dispatch-event).

The frozen admission independently reads the request as JSON, verifies the exact signed one-file append commit on main, the OWNER-origin main router run and successful native validation, the immutable tree and the service-enforced protection metadata. It waits only for those exact GitHub validations, never retries a broker authentication. An atomic Git ref reservation refuses duplicate dispatch of the same request commit; a new request is needed after a failed attempt. This reservation is research control state, not final-cBot persistent state. Someone with Contents write could delete its unprotected reservation tag and request another **fixed authentication**; the tag is not represented as a security root or protection against a malicious authorized requester.

Only the separate real job attaches the CLI environment. The authentication step receives the established three secrets. It rechecks immutable binding and request revocation, then invokes the previously audited `execute_authentication` implementation: exactly one `accounts --environment-variables` command, no cBot, no strategy/input mount, no order command and no Cloud instance. The account Number remains host-side validation against unique approved native Number, Pepperstone, EUR and boolean LIVE. No Open API identifier/token substitution is made.

The password stays in a temporary 0600 file outside checkout. The container runs nonroot with read-only root/auth mount, dropped capabilities, no-new-privileges and private temporary CLI state. Private stdout is parsed then destroyed, stderr withheld, command timeout 60 seconds. Forced removal must be followed by a successful exact-name container-absence query; an always-run cleanup step remains. No raw response or credential fingerprint is published.

The result writer has Contents write but no CLI environment/secrets. It conserves only the inherited closed safe receipt to `evidence/cli-authentication-results`, then rereads the exact saved bytes. The GitHub reader needs no local execution or browser to retrieve that JSON. Control/custody artifacts provide source, request, policy and execution provenance.

## Cutover and falsifiable evidence

Until actual administrative cutover, real admission must fail closed and the existing reviewer protection must remain. A credential-free dummy may exercise routing/capsule/custody beforehand, explicitly reporting `NativeAutonomousGateVerified=false`; that is not proof of the new native gate.

Before removing the reviewer: read back the active exact ruleset with no bypass, challenge a harmless same-tree child commit update (must be rejected), select only the frozen environment branch and retain no admin bypass. After cutover: recapture actual policy; run the harmless main-to-environment probe (no secret expressions or external command) and require native branch rejection before its runner/step starts; rerun dummy with the native gate verified. Then submit the real AUTHENTICATE_ONLY request under OWNER's accepted scope. Success requires real CLI exit success, semantic account binding and actual cleanup, not just a prepared command or dummy result. Never claim these tests have run until the original Actions/admin evidence is available.

## Residual authority and client boundary

The cTID password retains the identity's real platform authority, potentially trading authority on linked accounts where permitted. These controls do not make it read-only and do not test trading permission. No cBot is loaded by the first authentication; the official CLI, privileged runner/Docker administrator and same-UID process can potentially read temporary plaintext. Native GitHub protections are not protection against the repository/platform administrator deliberately changing those protections or a compromised trusted GitHub/Spotware component. Administrative account integrity remains a trust root, even with no bypass configured.

Runtime needs only existing GitHub writes for a protected request PR, Actions execution and GitHub result reads. There is no Work API, local executor, agent-browser step or personal deployment approval in that protocol. This does not turn a read-only ChatGPT integration into a writer: the relevant GitHub file/PR mutations must actually be exposed in the client. A successful demonstration through this session's write connection must not be misreported as a test inside another product surface. No new account, App, OAuth rotation, broad Device Flow retry or ChatGPT scheduled task is used to bridge a missing client operation.

The first protected snapshot refused to certify its gate because the Actions token could not see `bypass_actors`; that negative observation is conserved. Its code was never unlocked and no real authentication was attempted through it. The replacement snapshot pins the actually observed administrative baseline instead of adding an administrative token to the runtime. [Official field visibility rule](https://docs.github.com/en/rest/repos/rules#get-a-repository-ruleset). The runtime continues to expose `RuntimeBypassListVisible=false` separately from `PinnedAdministrativePolicyMatched=true`; it does not pretend to reread the hidden list.
