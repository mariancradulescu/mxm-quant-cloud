**MXM — OAuth claim protection and credential simplification, 9 December 2026**

This temporary intervention is confined to authentication infrastructure. It does not activate or introduce the previously refused real-refresh orchestrator. No strategy, OWNER_SPEC, prior economic receipt or registered source partition is changed.

**Administrative protection applied**

Ruleset [29076890](https://github.com/mariancradulescu/mxm-quant-cloud/rules/29076890), `mxm-oauth-source-generation-immutable`, is active on exactly `refs/tags/mxm-oauth-source-generation-*`. Its rules are `update`, `deletion` and `non_fast_forward`, with no bypass actors. There is no `creation` rule. The original CLI rulesets and main protection remain in place. OWNER confirmed the GitHub identity check required to save this rule.

Claim reads now verify the exact server ruleset, including enforcement, target, exclusions, bypass and current caller bypass status. A removed, disabled, broadened, incomplete, bypassable or creation-restricting rule fails closed before a claim can be treated as durable. This does not claim that a repository owner cannot administratively change rulesets later.

The new proof workflow creates only a new synthetic protection tag with the job's temporary GITHUB_TOKEN. It challenges update and deletion on that synthetic tag, checks that both are rejected, and re-reads the unchanged ref and policy. It never mutates an old claim or invokes cTrader. Its contents-write job has no environment or secret inputs. The separate public-config job only checks the public App ID variable. The proof is one-time, gated by first addition of the exact request on protected main, OWNER actor, and first run attempt. Its authenticated outcome must be read from Actions; installation of a rule alone is not that outcome.

**Secret inventory and actual current dependencies**

The GitHub administrative inventory contains no repository-level secrets. The existing environments contain six Open API entries, three separate CLI entries and one evidence-custody key. Values were not read. No manual VIEW access secret, real OAuth pair secret or leftover synthetic canary was present at inspection.

| Entry or family | Workflow files referencing the secret after this patch | Treatment |
|---|---:|---|
| R3_CTRADER_CLIENT_ID | 126 | Preserve original; application authentication dependency. |
| R3_CTRADER_CLIENT_SECRET | 126 | Preserve original; application authentication dependency. |
| R3_CTRADER_ACCESS_TOKEN | 124 | Existing consumers remain; prior token rejection is established, not new proof that all dependent paths have migrated. Do not delete while these dependencies remain. |
| R3_CTRADER_REFRESH_TOKEN | 3 | Preserve original; its current validity has not been tested or disproved. The three references are legacy infrastructure/presence paths, not a successful autonomous refresh runtime. |
| R3_GITHUB_OAUTH_WRITER_APP_ID | 0 | Public ID 6116440 is configured as an environment variable under the same name. Eight inputs in two writer workflows now use vars. Remove the old secret only after protected variable injection succeeds and this patch is integrated. |
| R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY | 2 | Preserve validated key; exact App-only custody responsibility. |
| R3_CUSTODY_PRIVATE_KEY_PEM | 378 | Separate evidence decryption/custody role. Preserve; it is not the GitHub App key. |
| R3_CTRADER_CLI_ACCOUNT / CTID / PASSWORD | 3 each | Separate CLI environment; outside Open API migration. Preserve. |
| R3_CTRADER_OAUTH_PAIR_V1 | 1 | Not installed at inspection; pair-only collector requires a completed real rotation and account proof. |
| R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN | 1 | Not installed at inspection; existing temporary VIEW lane cannot collect without an independently supplied valid grant. No new secret is created here. |
| R3_CTRADER_OAUTH_PAIR_CANARY / TRANSACTION_CANARY | 1 each | Not installed; references support the previously completed synthetic proofs. No repetition or new persistent canary is introduced. |

Counts describe unique YAML files containing direct `secrets.NAME` expressions on the integrated tree, including historical one-time workflows. They are dependency counts, not active run counts or demonstrations that a credential is currently valid. They do not prove that a new real-pair reader has been injected successfully.

**Evidence retained and unresolved boundary**

The pair-only collector now requests explicit provider VIEW attestation before original account authentication. TRADE or missing scope stops at the account-list response. Its independent readback requires the pair-specific VIEW receipt and the observed VIEW response, preserving the existing successful-rotation gate and account commitment. Original legacy and manual entry points retain their default behavior. This is a new security qualification with synthetic negative tests; it does not activate collection or assert a real account grant.

Original persistence run [48085543135](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/48085543135) is 5/5 successful. Original operational rehearsal [48120966672](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/48120966672) is 6/6 successful. Neither proof is repeated here. Both are synthetic and do not certify actual provider refresh, VIEW account authentication, current data collection or the nonexistence of a distributed failure window.

The current pair-only collector pins `.github/workflows/owner-openapi-real-rotation.yml`, which is absent. The protected real-pair secret is also absent. The existing Spotware adapter does not by itself provide a production caller. The previous explicit OpenAI safety refusal concerned introduction of that real-refresh orchestration and preservation runtime. This intervention does not retry it, rename or distribute it, switch its transport, or ask OWNER to execute it instead. Its exact granular safety rationale was not supplied; no cTrader limitation or invalid refresh token is inferred from that refusal.

The distinct existing manual VIEW lane is temporary and has no access secret. A new personal authorization is not issued here: reauthorizing can invalidate earlier refresh credentials according to the official cTrader authentication documentation. No existing token is replaced merely to demonstrate temporary success. Autonomous refresh and authenticated collector recovery remain unqualified until an operation permitted by the applicable controls can complete those stages.

Official references: [GitHub rules](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets), [cTrader authentication](https://help.ctrader.com/open-api/account-authentication/), [refresh validity](https://help.ctrader.com/open-api/faq/).
