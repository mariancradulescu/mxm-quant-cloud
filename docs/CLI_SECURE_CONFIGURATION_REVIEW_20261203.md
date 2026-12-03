# Concrete configuration for independent audit before credentials

Baseline: main `275a3952a5c6c63137a04e85c164b2e1a4fee05c`, public repository. Existing GitHub connector reports OWNER admin permission but exposes no environment/protection mutation endpoint. The runner's existing token can read environment metadata, not administer secrets/protections. No new administrative token, app or account is requested. The no-credential provisioning job creates the dedicated empty environment through GitHub's documented environment creation mechanism. Its actual metadata is exported separately. Creation alone does not configure protection.

## OWNER configuration location and exact names

- [Environment settings](https://github.com/mariancradulescu/mxm-quant-cloud/settings/environments): `mxm-r3-ctrader-cli-v1`.
- [Branch protection](https://github.com/mariancradulescu/mxm-quant-cloud/settings/branches): protect `main` before real secrets.
- Final environment secret names (our convention, not a Spotware requirement):

| Name | Required information after independent audit |
| --- | --- |
| `R3_CTRADER_CLI_CTID` | Existing cTrader ID username/email for the approved identity |
| `R3_CTRADER_CLI_PASSWORD` | That identity's cTrader ID password; never OAuth client secret, access or refresh token |
| `R3_CTRADER_CLI_ACCOUNT` | Exact approved trading account number, not Open API ctidTraderAccountId |

**Do not populate these secrets now.** Store only in this environment, never repository/organization scope, variables, chat, source or artifacts. Do not modify the four original OAuth secrets. No dedicated research identity has been created or assumed to exist.

## Required protections versus actual availability

`research/cli-environment-required-v1.json` is the exact desired REST payload, not a receipt that settings have been applied. GitHub documents environment secrets, required reviewers and branch/tag policies for public repositories on current plans. These are technically applicable here without assuming a paid/private plan. Metadata readback remains the authority for actual settings.

Require reviewer `mariancradulescu` (user ID 322088485); restrict deployments to the branch `main`, with no permitted tags; disable administrator bypass. Leave prevent-self-review off because the only existing authorized OWNER identity also initiates execution: enabling it with that sole reviewer would make its own runs unapprovable. This is a declared limitation, not independent code approval. The independent AUDITOR remains in the other chat. OWNER reviews the exact run commit and plan before approving environment access.

Protect main with strict required `verify` status, required PRs (zero additional GitHub reviewers, to avoid inventing another operator), enforced for admins, no force push/deletion. This reduces accidental changes but does not prevent an authorized writer from proposing credential-extracting code. Inspect the complete immutable diff during independent audit and OWNER environment approval.

GitHub environment rules restrict refs, **not workflow filenames**. There is no native per-environment workflow allowlist claimed here. Any permitted-ref workflow could request the environment; reviewer approval is therefore indispensable. The previous automatic credential inventory now enters only its two existing explicitly authorized environments and cannot automatically enter this new scope.

## Executable preparation and residual boundaries

`owner-cli-secure-preparation.yml` never references the secrets context. It separates dummy launcher tests, an empty provisioning job, metadata readback and official-image inspection. The official image is fixed to digest `sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad` (5.10.6). Actions are fixed to full commits. Credential-free help is exercised with no network, read-only root, dropped capabilities, no privilege escalation and ephemeral writable paths. Authenticated compatibility of these mounts remains to be demonstrated after audit; no login probe is performed with dummy credentials.

`cli_secure_research.py` builds only batch historical `backtest` and grid/genetic `optimize`, with `--fitness`, EUR300, genuine automatic commission and precise conversion. Closed JSON schema rejects arbitrary arguments/commands. CTID, ACCOUNT and PWD-FILE are forwarded explicitly through documented CLI environment variables; the password is placed outside the checkout in a mode-0600 temporary file, mounted read-only and removed on success/failure/timeout. Only four child environment names are inherited, excluding OAuth and GitHub tokens. Child stdout/stderr are discarded, not printed on errors. Private raw result directories are removed and never uploaded. Consequently this first prepared launcher **does not yet export authenticated results**: encrypted durable result export and sanitized numeric readback must pass audit before activation. Do not confuse a generated command plan with an authenticated research demonstration.

The inactive credential-job template under `research/cli-authenticated-research.yml.inactive` is outside `.github/workflows` and contains no executable access path. A separately audited commit must freeze source/artifact identities, verify protections and connect encrypted result custody before it becomes active. Compile/check jobs have no credential environment; eventual credential job has read-only GitHub permissions, no arbitrary workflow inputs, no third-party setup/install steps and credentials scoped only to the historical execution step. There is no real-password test in this preparation.

A root container process and the runner can read a mounted password. A compromised official image, audited script, runner or allowed-ref workflow could misuse/exfiltrate it. Network must be available to official cTrader services during authenticated tests; this is not an egress-security certificate. GitHub masking is secondary and not guaranteed. Environment isolation protects delivery, not the credential's broker authority. `--account` is selection, not a credential scope. Official account sharing grants trading rights and is not a read-only substitute; Investor Access is a view-only statistics link, not documented CLI authentication. No official restricted research-only cTID password has been established from the cited official sources. This is the documented boundary, not a claim that no other future platform mechanism can exist.

## Validation sequence after configuration

1. Independent AUDITOR examines the exact PR/commit, manifest, launcher, tests, official image proof and actual environment/main protection readback. OWNER configures protections; re-read actual settings and reject mismatch before secrets.
2. Resolve identity/account choice and acknowledge its residual authority. Only after independent audit, OWNER supplies the three secrets directly in GitHub environment settings. No value is returned to chat.
3. Audit and activate a source-pinned validation workflow with no arbitrary inputs, protected by OWNER review. First validate authentication/account identity using the official account listing with encrypted output; do not print identities. Do not use `run`, order operations or Cloud.
4. Verify compiled current-product metadata, then a short historical backtest and small grid/genetic study with custom common-book fitness. Preserve original protected outputs durably; validate source/artifact hashes, per-pass parameter changes and the actual GetFitness common-book receipt. A native-statistics multi-criteria probe is separately labeled and cannot rank the internal portfolio.
5. Demonstrate additional-symbol/timeframe history, real tick CSV provenance, precise monetary conversions, commission/cost reconciliation and bounded parallelism. Monte Carlo must use the installed version's verified official command/API; plugin-only APIs are not assumed CLI-compatible. None of these authenticated capabilities is certified by this preparation.

## Official sources

- https://help.ctrader.com/ctrader-cli/setup/
- https://help.ctrader.com/ctrader-cli/use-commands/
- https://help.ctrader.com/ctrader-cli/cbots/
- https://help.ctrader.com/ctrader-cli/optimisation/
- https://help.ctrader.com/ctrader-cli/faq/
- https://github.com/spotware/CLI-references
- https://github.com/spotware/ctrader-console-docker
- https://help.ctrader.com/ctrader-mobile/sharing/account-access-rights/
- https://help.ctrader.com/knowledge-base/glossary/ui-and-features/
- https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments
- https://docs.github.com/en/actions/reference/security/secure-use
- https://docs.github.com/en/actions/how-tos/write-workflows/choose-what-workflows-do/use-secrets
