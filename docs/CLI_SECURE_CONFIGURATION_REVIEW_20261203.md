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
| `R3_CTRADER_CLI_ACCOUNT` | Exact approved trading account number, not Open API ctidTraderAccountId; the currently registered EUR research profile verifies deposit currency EUR |

**Do not populate these secrets now.** Store only in this environment, never repository/organization scope, variables, chat, source or artifacts. Do not modify the four original OAuth secrets. No dedicated research identity has been created or assumed to exist.

## Required protections versus actual availability

`research/cli-environment-required-v1.json` is the exact desired REST payload, not a receipt that settings have been applied. GitHub documents environment secrets, required reviewers and branch/tag policies for public repositories on current plans. These are technically applicable here without assuming a paid/private plan. Metadata readback remains the authority for actual settings.

Require reviewer `mariancradulescu` (user ID 322088485); restrict deployments to the branch `main`, with no permitted tags; disable administrator bypass. Leave prevent-self-review off because the only existing authorized OWNER identity also initiates execution: enabling it with that sole reviewer would make its own runs unapprovable. This is a declared limitation, not independent code approval. The independent AUDITOR remains in the other chat. OWNER reviews the exact run commit and plan before approving environment access.

Protect main with strict required `verify` status, required PRs (zero additional GitHub reviewers, to avoid inventing another operator), enforced for admins, no force push/deletion. This reduces accidental changes but does not prevent an authorized writer from proposing credential-extracting code. Inspect the complete immutable diff during independent audit and OWNER environment approval.

GitHub environment rules restrict refs, **not workflow filenames**. There is no native per-environment workflow allowlist claimed here. Any permitted-ref workflow could request the environment; reviewer approval is therefore indispensable. The previous automatic credential inventory now enters only its two existing explicitly authorized environments and cannot automatically enter this new scope.

## Executable preparation and residual boundaries

`owner-cli-secure-preparation.yml` never references the secrets context. It separates dummy launcher tests, an empty provisioning job, metadata readback and official-image inspection. The official image is fixed to digest `sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad` (5.10.6). Actions are fixed to full commits. Credential-free help is exercised with no network, read-only root, dropped capabilities, no privilege escalation and ephemeral writable paths. Authenticated compatibility of these mounts remains to be demonstrated after audit; no login probe is performed with dummy credentials.

`cli_secure_research.py` builds only batch historical `backtest` and grid/genetic `optimize`, with `--fitness`, EUR300, genuine automatic commission and precise conversion. Two separately labeled validation probes additionally exercise native multi-criteria statistics and native Monte Carlo; the output explicitly denies that these represent the internal book. Empty native trades cannot be presented as a common-book Monte Carlo result. Closed JSON schema rejects arbitrary arguments/commands. CTID, ACCOUNT and PWD-FILE are forwarded explicitly through documented CLI environment variables; the password is placed outside the checkout in a mode-0600 temporary file, mounted read-only and removed on success/failure/timeout. Each Docker container has a unique research name and receives an explicit removal attempt in the timeout/failure cleanup; killing only the Docker client would be insufficient. Abrupt runner termination still relies on ephemeral runner teardown, not a claim of forensic erasure. Only four child environment names are inherited, excluding OAuth and GitHub tokens. Historical child stdout/stderr are discarded, not printed on errors. The first fixed `accounts` authentication-list command omits ACCOUNT, keeps its response only in the private temporary result directory and seals it before cleanup. It does not publish identities or equate account-number and Open API ID fields. Private raw result directories are removed and never uploaded. The prepared exporter seals result files to the existing public custody recipient and aborts if the password occurs verbatim, URL-encoded or Base64-encoded in a file. The temporary raw files are removed. Encryption/export and complete remote custody readback must pass the independent audit before activation; no authenticated result has yet been produced. Do not confuse a generated command plan with an authenticated research demonstration.

The non-secret repository variable `MXM_CLI_AUDITED_SOURCE_SHA` must name the exact independently audited execution commit before activation; no arbitrary workflow revision/input is accepted. Do not populate it to activate unreviewed code. Actual environment ID 29442408806, exact OWNER reviewer, no admin bypass, main-only branch policy and protected main are re-read before the launcher consumes credentials. Detailed main status/PR/admin rules remain subject to independent administrative audit because the Actions token does not certify hidden admin settings.

The inactive credential-job template under `research/cli-authenticated-research.yml.inactive` is outside `.github/workflows` and cannot be triggered by GitHub Actions while it remains outside that directory. Its compile job is additionally disabled; the prepared graph separates build, public custody recipient, historical execution and ciphertext-only durable conservation. A separately audited activation must freeze source/artifact identities, verify protections and verify encrypted result custody before it becomes active. Compile/check jobs have no credential environment; eventual credential job has read-only GitHub permissions, no arbitrary workflow inputs, no third-party setup/install steps and credentials scoped only to the historical execution step. There is no real-password test in this preparation.

The actual 5.10.6 help explicitly states that Linux has no cBot sandbox: `AccessRights.None` is not a Linux security boundary. The authenticated container process, the cBot running under that same UID and the runner can read the mounted password. A compromised official image, audited script, runner or allowed-ref workflow could misuse/exfiltrate it. Network must be available to official cTrader services during authenticated tests; this is not an egress-security certificate. GitHub masking is secondary and not guaranteed. Environment isolation protects delivery, not the credential's broker authority. `--account` is selection, not a credential scope. Official account sharing grants trading rights and is not a read-only substitute; Investor Access is a view-only statistics link, not documented CLI authentication. No official restricted research-only cTID password has been established from the cited official sources. This is the documented boundary, not a claim that no other future platform mechanism can exist.

## Validation sequence after configuration

1. Independent AUDITOR examines the exact PR/commit, manifest, launcher, tests, official image proof and actual environment/main protection readback. OWNER configures protections; re-read actual settings and reject mismatch before secrets.
2. Resolve identity/account choice and acknowledge its residual authority. Only after independent audit, OWNER supplies the three secrets directly in GitHub environment settings. No value is returned to chat.
3. Audit and activate a source-pinned validation workflow with no arbitrary inputs, protected by OWNER review. First validate authentication/account identity using the official account listing with encrypted output; do not print identities. Do not use `run`, order operations or Cloud.
4. Verify compiled current-product metadata, then a short historical backtest and small grid/genetic study with custom common-book fitness. Preserve original protected outputs durably; validate source/artifact hashes, per-pass parameter changes and the actual GetFitness common-book receipt. A native-statistics multi-criteria probe is separately labeled and cannot rank the internal portfolio.
5. Demonstrate additional-symbol/timeframe history, real tick CSV provenance, precise monetary conversions, commission/cost reconciliation and bounded parallelism. The actual pinned 5.10.6 help exposes `--mc-method`, `--mc-iterations`, `--mc-seed`, `--mc-starting-equity`, `--mc-ruin-floor`, `--mc-block-size` and mandatory `--mc-output`. These operate on the native backtest result; our observation-only cBot does not create native trades, so their existence does not establish Monte Carlo over the internal common book. Plugin-only APIs are not assumed CLI-compatible. None of these authenticated capabilities is certified by this preparation.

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

## Actual preparation readback

Run 47124018580 completed successfully at merge aec07dfa36b13d8356b3141169d8c708be8dfa9f. Exact original artifacts and digest readback are under `secure-cli-preparation-20261203/`. Environment ID 29442408806 exists, has zero protection rules, null branch policy and allows admin bypass. Main remains unprotected. Therefore the environment is **not ready for real credentials**. OWNER administration is still needed for the exact manifest settings; independent audit follows actual protection readback. The image digest matches the pinned official digest; its real version is 5.10.6.0; hardened credential-free help succeeded with network disabled. No actual login was attempted.

The direct environment editor is https://github.com/mariancradulescu/mxm-quant-cloud/settings/environments/29442408806/edit . The original metadata artifacts remain immutable; later readback may add branch-policy detail without rewriting the original receipt. No new platform account, cTID identity, OAuth app or additional private custody key is created.

## Real private-file compatibility check

The credential launcher uses the runner UID/GID explicitly, with a matching private writable home tmpfs. The official image defaults to root; after dropping all capabilities, that root process cannot be assumed able to read a mode-0600 host file owned by the runner. A separate actual-image test mounts a dummy file, disables all network, checks non-root UID, read-only auth/input mounts and writable private results, then executes only `--version`. It never invokes a CLI authentication command. The real test receipt must succeed before this configuration can be considered a candidate for credential audit. This changes neither cTID password authority nor the lack of a Linux cBot sandbox.

The preparation workflow also conserves the already public 30,577,763-byte original research artifact 15737811584 in a dedicated evidence branch, with complete remote ZIP byte/hash readback. Its SHA-256 is `07e4ab8b7246ea19e301bb6f7110906fe4560dcddfb0ec4b446d15d7b0eb3256`. This separate GitHub-only job reads no cTrader secrets or custody keys, adds no release/product and never executes the archived algorithms. Original encrypted custody assets are untouched.

## Final main validation before administrative setup

PR750 merged as `c2612b4d55c8b4da02adac8f20cac701acd1e5c3`. Preparation run47139602252 succeeds: eighteen Python checks, actual non-root private-file/network-disabled container checks, actual environment/main metadata and original-ZIP custody all complete. `final-main/` retains exact small artifact ZIPs and readbacks. Environment still has no protection rules, null branch policy and admin bypass enabled; main is still unprotected. The target policy-list endpoint returns404 while custom policies are unset; both existing configured environments return200 with the expected explicit main/branch schema. No absence of authorized resources or credentials is inferred from that404. Real cTID authentication remains unattempted.

Exact original research ZIP has durable evidence commit `9fd46ba6b954439deb637b4c9306d35ed8626a26`. Both GitHub worker and DIRECTOR performed complete remote byte/hash readback matching the original30,577,763-byte ZIP; no decryption, original-policy advance, private custody key, cTrader password or Cloud activation was involved. Payload restoration and source/model qualifications retain their separately documented scope. All264 native source hashes match main; OWNER_SPEC remains blob `03fee95eb7cf43ebd8232c27c54773b586ea9041`.
