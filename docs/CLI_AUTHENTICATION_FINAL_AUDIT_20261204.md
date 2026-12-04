# Executable CLI authentication audit target — 4 December 2026

This intervention is authentication-only. Existing main/environment administration is accepted, not repeated. The new active workflow is `.github/workflows/owner-cli-authentication.yml`; it has **no real authorization registered initially**. The old historical workflow remains inactive and unchanged. No cTrader credential has been entered or used.

## First operation and residual authority

The only real container command is `accounts --environment-variables` in the previously verified official Spotware image digest ending `742e5ad`. It uses `CTID` and `PWD-FILE`; the approved native account Number stays in the host-side semantic validator, not a command argument or interchangeable Open API ID. Require unique Number, exact Pepperstone, EUR and boolean LIVE. No cBot, .algo, input strategy, optimization, order command or Cloud instance is loaded by this workflow.

The cTID password is **not read-only**. The operation allowlist does not reduce its platform authority. The identity can potentially authorize operations beyond listing, including trading on linked accounts where the actual account permissions allow it; this workflow does not test write permissions. Listing may expose other linked accounts privately. The batch response does not echo the principal, so `PrincipalEchoVerified=false`; successful credentials plus approved account binding are distinct from an independently echoed cTID identity. Open API OAuth scope does not constrain cTID password authority.

Authentication-only removes cBot access to the password from this first probe: no cBot is mounted or started. The official CLI process, Docker/runner administrator and any same-UID process retain potential access to the temporary plaintext file/process environment. Existing nonroot hardening, read-only root/mount, dropped capabilities, no-new-privileges, isolated ephemeral CLI state and exact-source review reduce exposure; they do not scope the password. Subsequent cBot backtesting requires its own audited executable scope and retains the previously disclosed same-UID cBot exposure. [Official CLI setup](https://help.ctrader.com/ctrader-cli/setup/) · [Spotware account schema](https://github.com/spotware/ctrader-skills/blob/main/skills/ctrader-cli/references/commands.md).

## Audited version without recurring administrative variables

The new flow does not use or require `MXM_CLI_AUDITED_SOURCE_SHA`. Its code closure is the exact six files listed by `research.cli_authentication.TRUSTED`: package initializer, controller, existing launcher/contracts, authentication profile and the actual workflow. The credential-free audit package records each SHA-256, their canonical aggregate and the source commit. Source/workflow bytes must match the approved snapshot even when the execution request is a later main commit. Runtime checks out that immutable source, verifies its local code fingerprint and the source commit, and binds GitHub's actual executing workflow revision/ref to the request commit.

After the final independent audit and explicit OWNER acceptance, DIRECTOR can register this nonsecret record by a normal protected PR in `ops/cli-authentication/approved-versions.json`:

```json
{
  "Id": "owner-cli-audit-accepted-1",
  "SourceRevision": "EXACT_AUDITED_40_HEX_COMMIT",
  "CodeSha256": "EXACT_64_HEX_AUDIT_PACKAGE_CODE_DIGEST",
  "Capability": "AUTHENTICATE_ONLY",
  "Decision": "OWNER_ACCEPTS_INDEPENDENT_CLI_AUDIT",
  "AuditReference": "Exact reference to the independent audit and OWNER acceptance"
}
```

This is an explanatory template, not an actual approval. The deployed registry is empty. General development authorization or administrative acceptance cannot be substituted for that final audit acceptance. Registration is nonsecret repository content: no browser-only variable administration, new OAuth grant, account, app, password or token is needed. The record is OWNER's acceptance, not a cryptographic proof that a separate auditor personally submitted it. The native OWNER environment approval remains a separate service-enforced gate.

Revocation means removing/changing the approval record through another protected PR. The real job rereads the latest main registry after the environment approval and refuses a changed or revoked approval, including revocation while the run waited.

## Request, trigger and one-shot execution

Use the existing GitHub write connection to create/merge a PR adding exactly one new file `ops/cli-authentication/requests/REQUEST_ID.json`:

```json
{
  "Schema": "MXM_CLI_AUTHENTICATION_REQUEST_V1",
  "RequestId": "first-real-authentication-1",
  "Operation": "AUTHENTICATE_ONLY",
  "SourceRevision": "EXACT_AUDITED_40_HEX_COMMIT",
  "ApprovalId": "owner-cli-audit-accepted-1"
}
```

No dispatch endpoint is necessary: the protected-main push starts Actions. The source must be a main ancestor with successful main push validations from both the foundation and authentication workflows. Require the exact repository, OWNER actor ID322088485, main branch, actual workflow ref/SHA and first run attempt. The triggering commit must add only that one request file; edits, bundled code/approval changes, repeated attempts, arbitrary images/commands/paths and expanded capabilities are rejected. There are no scheduled tasks, polling service or permanent local files.

`DUMMY_AUTHENTICATE_ONLY` uses `ApprovalId:null`, static synthetic credentials, no attached CLI environment and `--network=none`. It deliberately does not invoke cTrader login. This validates the new control/result plumbing without inventing real audit approval or inserting fake values into secret slots.

## Personal approval and credential entry

The real job still targets `mxm-r3-ctrader-cli-v1`, OWNER reviewer, no admin bypass, main only, zero tags, established `prevent_self_review=false`. Inspect the run's source/manifest/request and choose GitHub **Review deployments → Approve and deploy** only after the independent audit and correct secure secret entry. Current connector tools do not expose this deployment-review mutation. Do not autoapprove it with a bot or add a new reviewer to evade the existing gate. [Official review mechanism](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/review-deployments).

**Do not enter the three real secrets before this executable configuration receives the final independent audit and OWNER acceptance.** After acceptance the only secret location is:

<https://github.com/mariancradulescu/mxm-quant-cloud/settings/environments/29442408806/edit>

| Secret | Exact meaning |
| --- | --- |
| `R3_CTRADER_CLI_CTID` | Existing cTrader ID username/email |
| `R3_CTRADER_CLI_PASSWORD` | That identity's cTID password; never an OAuth client secret, access or refresh token |
| `R3_CTRADER_CLI_ACCOUNT` | Approved native trading login Number, not Open API ctidTraderAccountId |

Only the real authentication step references these three secrets. It forwards no GitHub/OAuth token or ACCOUNT variable into Docker. Password mode0600, private temporary stdout, discarded stderr, a 60-second command timeout, forced removal plus successful exact-name daemon-absence query and an always-run cleanup step are enforced. The response is parsed privately and destroyed, not archived. Do not infer the network-request count from one CLI command; the real receipt leaves that count unknown.

## Results without Work/browser/filesystem dependence

Public output is a closed semantic receipt: real-vs-dummy marker, approved identity match, process outcome, actual cleanup/file removal and immutable code/request/run identities. No account numbers, cTIDs, balances, passwords, tokens, raw responses or secret fingerprints are exported. Failures are not rewritten as successful authentication. Successful listing without correct semantic identity or verified cleanup is insufficient.

The separate contents-write job has no cTrader environment or secrets. It validates the receipt and conserves it in branch `evidence/cli-authentication-results`, path `evidence/cli-authentication/REQUEST_ID/RUN_ID/status.json`; exact bytes are reread from GitHub after publication. The run also provides safe artifacts and a custody receipt. An ordinary permitted GitHub reader can retrieve the conserved JSON directly, without downloading/decrypting a private archive or using a local executor. GitHub Actions executes everything machine-side; none of this is a final-cBot runtime dependency.

## Normal ChatGPT: precise client boundary

The repository protocol itself uses only GitHub PR/file operations, GitHub Actions and native OWNER approval. It has no Work API, agent-browser automation or administrative-variable dependency. It can be driven by any legitimately authorized GitHub client exposing the necessary write operations, including the connector available in this executive session.

OpenAI's official standard GitHub-app documentation currently describes that app as read-only and directs code pushes/PR creation to Codex. Therefore **autonomous approval-record updates and triggers from ordinary high-effort ChatGPT through a read-only connection are not certified or made possible by repository configuration**. Reading results is supported; triggering needs Contents/Pull requests write tools actually exposed in that client. The unchanged native environment approval also requires the personal OWNER review interface unless a legitimate reviewer-authenticated deployment-review tool is available. Model reasoning effort does not grant these provider operations. No read-to-write URL trick, hidden token, broadened OAuth flow, autoapproval or new app is introduced to bypass this boundary. [OpenAI's standard GitHub app](https://help.openai.com/en/articles/11145903-connecting-github-to-chatgpt).

The requested ordinary-chat end-to-end capability remains a client integration condition, separate from a functional Actions backend. Report it explicitly rather than claiming Work-mode tests certify another product surface. No new permission expansion is requested merely to disguise that limitation.
