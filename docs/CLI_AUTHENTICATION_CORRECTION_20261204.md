# CLI accounts routing correction — 4 December 2026

Continuity starts at main `9c6a86012156dbe58bcac2c487b6c37f048c3019`.
OWNER_SPEC and permanent mandates are unchanged. This intervention is exclusively
AUTHENTICATE_ONLY: zero orders, cBots and Cloud activations. Existing v1/v2
immutable refs, native protections and all secret names/values remain intact.

## Executed, conserved observations

| Probe | Actual observation |
| --- | --- |
| Original 47287569072 | Hyphenated password environment variable rejected; explicit path or underscore variant reached `Algo file is not specified` |
| [47292549766](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47292549766) | Fully explicit batch `accounts --ctid=... --pwd-file=...`, without environment option, also exits 1 with missing-algo usage |
| [47292824936](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47292824936) | Official image has no `/app/ctrader-cli` apphost. Hash-verified official native Linux package starts as 5.9.0.28; its explicit batch accounts call has the same usage failure |
| [47293109396](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47293109396) | Documented `accounts -q --ctid=... --pwd-file=...` passes usage/password validation and reaches login. With Docker networking disabled it reports a connection failure, as expected |

Each probe uses synthetic credentials, no attached CLI environment and no broker
networking during CLI execution. Password removal and exact container absence
were verified. Original JSON reports are append-only under
`evidence/cli-authentication-diagnostics`, paths
`evidence/cli-startup/<run>/diagnostic.json`. They are not real authentication.

The official image's entrypoint is `/usr/local/bin/ctrader-cli-entrypoint`; its
observed script sets XDG documents then executes
`dotnet /app/ctrader-cli.dll "$@"`. Script SHA-256:
`5e54c804ba189f90a98acb4f4e28fd2936549ddf0c8a9a84e1b411a1b1af7b37`.
It forwards arguments. No defect in forwarding was demonstrated. The exact
observed failure is in batch command routing/validation before authentication;
its uninspected internal vendor source-code cause is not certified.

The native alternative was actually downloaded from the Linux x64 URL in
Spotware's [formula at 2ce4aa71](https://github.com/spotware/homebrew-tap/blob/2ce4aa71a41f3cedc9330d78e19208d1b72c71f5/Formula/ctrader-cli.rb).
Expected and observed archive SHA-256 both equal
`da0f5fb0c58980be9143fafca9839de784084b6e323321d9e03e5c3e64bec562`.
It ran without networking in an isolated Linux network namespace as the runner
UID. Temporary installation and password were removed. Native installation is
demonstrated; native batch authentication is not.

## Narrow correction and semantic verification

Use the already pinned official Docker digest, unchanged isolation and an exact
closed command: `accounts -q --ctid=<protected identity> --pwd-file=/auth/ctid.pwd`.
No `--environment-variables`, account override, password argument, arbitrary
command, cBot or user-supplied executable is accepted. CTID appears in private
process arguments; password remains solely in the private mode-0600 file.
Both stdout and stderr stay private. Credentials are not declared read-only.

The official [routing reference](https://github.com/spotware/ctrader-skills/blob/main/skills/ctrader-cli/references/routing-and-output.md)
and [read-command reference](https://github.com/spotware/ctrader-skills/blob/main/skills/ctrader-cli/references/commands.md)
document that `-q` selects shell routing. Its JSON is an `accounts` wrapper with
`traderLogin`, `brokerName`, `depositCurrency` and textual `environment`.
The original batch `Number`/`Broker`/`DepositCurrency`/boolean `Live` validator
remains unchanged for its original users. The new shell validator requires one
unique approved native login, exact Pepperstone and EUR, and exact `live` text.
It never substitutes `traderId`/Open API ID, a connection banner, or exit 0 for
the semantic match. Identical repeated JSON results are supported; conflicting
results, duplicate fields, duplicate logins and missing/mismatched values fail.
Actual response-schema compatibility remains unverified until real execution.

Nonzero exits are classified only into fixed public outcome codes, including
usage and connection failures. Raw response/error text is never published.
No broker login is retried automatically. The preserved one-request reservation,
closed source tree, protected-main request, immutable workflow and separate
credential-free result writer continue to apply.

## Verification and release boundary

The candidate workflow runs security/account tests and exercises the candidate's
actual command builder against the pinned image with synthetic credentials and
`--network=none`. It also runs the private-mount dummy through actual Docker,
the new semantic parser and verified cleanup. None of these receives the CLI
environment or real secrets. Local targeted verification passed 29 tests.
The GitHub workflow result is separate evidence and must be inspected.

This is Director technical verification, not a fabricated independent Auditor
approval. OWNER's accepted authentication scope and current explicit instruction
authorize the verified correction; no broader broker/Cloud scope is introduced.

The existing frozen v2 cannot be edited or replaced through normal repository
writes. A corrected immutable executor must be created and protected as a new
version, with the actual administrative no-bypass readback pinned, and admitted
to the existing environment by an exact branch restriction. Preserve v2 and its
ruleset. No speculative policy anchor or unconfigured executor is approved.
Before a real request: verify closure/digest, exercise native update rejection,
verify branch restrictions and no administrative bypass, run the no-secret
main-denial probe and frozen dummy. Then use the existing protected-main
one-file request/router/result protocol. Routine operation needs no browser.

The present administrative browser is signed out. The connected GitHub tools
support code/PR/merge and read-only ruleset access but expose no environment or
ruleset mutation; the branch-protection administrative read returns 403.
No existing protection is bypassed to compensate. Secure GitHub administrative
sign-in is needed for the one-time version update, not cTrader secret re-entry
or recurring personal execution approval. Real authentication is not yet
complete and no new real-secret request has been submitted by this correction.
