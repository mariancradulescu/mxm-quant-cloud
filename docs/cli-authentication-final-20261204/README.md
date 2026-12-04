# Final executable CLI authentication audit package — 4 December 2026

This evidence branch preserves the original, nonsecret GitHub Actions artifacts. It does not change main, register audit acceptance, enable real authentication or use a cTrader credential.

## Exact candidate

- Main / candidate source: `f72649eddbbd5e20dc49b5e4ae0a3f0d5a13bf6c`.
- Merged implementation PRs: [754](https://github.com/mariancradulescu/mxm-quant-cloud/pull/754), [755](https://github.com/mariancradulescu/mxm-quant-cloud/pull/755), [756](https://github.com/mariancradulescu/mxm-quant-cloud/pull/756).
- Workflow: [owner-cli-authentication.yml at the candidate](https://github.com/mariancradulescu/mxm-quant-cloud/blob/f72649eddbbd5e20dc49b5e4ae0a3f0d5a13bf6c/.github/workflows/owner-cli-authentication.yml).
- Full executable protocol, credential meanings and residual authority: [final audit document at the candidate](https://github.com/mariancradulescu/mxm-quant-cloud/blob/f72649eddbbd5e20dc49b5e4ae0a3f0d5a13bf6c/docs/CLI_AUTHENTICATION_FINAL_AUDIT_20261204.md).
- Audited code-closure SHA-256: `a793f4ded2b08209909b2b25a6b144d76be6aaca34cd621c307f6eb08ea363d5`.
- `audit-package.json` lists the exact six file digests, pinned official image, fixed operation and empty approval registry.

## Actual Actions execution

[Authentication workflow run 47269991472](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47269991472) and [foundation run 47269991397](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47269991397) both completed successfully at the candidate. The authentication workflow executed its 12 focused control/cleanup tests.

The single append-only dummy request passed admission, used the pinned official container with networking disabled, verified synthetic account semantics, removed the temporary password, verified container absence, conserved a closed receipt to GitHub and reread the saved bytes. The real environment/credential job was **skipped**. This dummy does **not** invoke the actual CLI login and does not prove real authentication.

The request checked out source `694a58590370f4f55296025154cbae40959383fd`; the executing main/workflow revision was `f72649eddbbd5e20dc49b5e4ae0a3f0d5a13bf6c`. Their six trusted files have the same aggregate digest. This exercises the intended separation of immutable audited code from the later request commit. The candidate itself now has both required successful main-push validations.

The real GitHub environment/main metadata captured during admission is in `actual-protections.json`. Required OWNER reviewer, no administrative bypass, main-only deployment branch and the protected main flag are retained. The already accepted prior administrative audit remains the source of the detailed main branch rule configuration; this package does not claim to repeat that independent audit.

| Original artifact | ZIP bytes | Original SHA-256 |
| --- | ---: | --- |
| `artifact-15811010641-original.zip` — control | 2900 | `cb7e39ee751d25b817227f75040821f0161967486971f5b63782f29c27d6668a` |
| `artifact-15810767938-original.zip` — result | 608 | `1854a41aec4a284778788b86553338e4cb32629f28e6e5e4ae046d06219c1c6b` |
| `artifact-15810357347-original.zip` — custody | 340 | `9f0a6bb61df66a47c4a2ae1e192fc1bcd4ec295165d1a5cceb8bc648a306188c` |

All three downloaded original ZIPs were verified against those SHA-256 values before conservation. Extracted JSON alongside them is for convenient inspection. These artifacts contain no real cTrader credentials, raw account response or secret fingerprint.

The result was also retrieved through the existing GitHub connection at immutable custody commit [bbd67e0a286a5b293083b46a5d416bd3509b8e86](https://github.com/mariancradulescu/mxm-quant-cloud/blob/bbd67e0a286a5b293083b46a5d416bd3509b8e86/evidence/cli-authentication/dummy-authentication-e2e-20261204-1/47269991472/status.json). Its exact bytes have SHA-256 `5ab7494efb95ca23831b1e756c155f33db94b89843f54ee081767a53ee52c907`. `custody.json` records the successful remote readback.

## Remaining gates before real credentials

**Do not enter the three real secrets yet.** The new executable candidate requires the independent final audit and explicit OWNER acceptance. The registry remains empty. General development authorization and acceptance of the previous administrative audit do not stand in for acceptance of this new executable candidate.

After that acceptance DIRECTOR registers the nonsecret exact-source/code-digest approval through a protected PR. OWNER then fills only the three established secrets in [environment mxm-r3-ctrader-cli-v1](https://github.com/mariancradulescu/mxm-quant-cloud/settings/environments/29442408806/edit). DIRECTOR submits the fixed authentication-only request through another protected PR; OWNER personally releases that run through the existing required environment review. No repository administrative variable is needed. A real semantic account match and verified cleanup remain necessary before real CLI authentication can be called functional.

The first command loads no cBot. The cTID password still has the identity's actual platform authority, potentially including trading on linked accounts where permitted. Environment review and command restriction do not make that password read-only. The official CLI process and privileged runner/container administrators can potentially access its temporary plaintext material. No new identity, account, OAuth grant, permanent token or permission expansion is introduced.

## Client portability: demonstrated backend and explicit open condition

Code approval registration, request submission and result retrieval use only existing GitHub file/PR operations and Actions. This intervention demonstrated all three through the connected GitHub tools without browser automation. GitHub Actions is the executor, and result access needs no local machine or Work filesystem.

This session's installed GitHub plugin exposes write operations; plugin discovery reports it installed globally. That metadata and this successful execution do **not** prove those write tools are exposed in ordinary high-effort ChatGPT. [OpenAI's standard GitHub-app documentation](https://help.openai.com/en/articles/11145903-connecting-github-to-chatgpt) describes its standard app as read-only and directs pushes/PR creation to Codex. Ordinary-chat result reading and ordinary-chat autonomous write/trigger capability must therefore be distinguished. The latter remains **uncertified** until that client actually exposes authorized Contents/Pull requests write operations. Reasoning effort cannot supply missing operations. No read-only restriction is bypassed.

The unchanged required OWNER review is an indispensable personal approval. This connection has no deployment-review mutation; [GitHub's official review interface](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/review-deployments) remains the legitimate route. No automated reviewer, broadened credential or removed security gate is used to claim portability. Browser/Work independence of the backend is demonstrated; complete execution from an ordinary-chat read-only connection is not certified.
