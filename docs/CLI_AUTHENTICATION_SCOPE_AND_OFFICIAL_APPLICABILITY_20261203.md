# Existing authentication evidence and official CLI applicability

Protected run [47111665638](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47111665638)
at main `14bae2d917284b24de7bd6da02856b0497b2a515` actually listed all repository
Environments through the existing GitHub token: exactly `mxm-r3-custody-v1` and
`mxm-r3-pepperstone-v1`, each retaining its existing custom branch policy.
The four original OAuth references are non-empty in the Pepperstone environment,
including Refresh Token. The tested explicit CLI credential names and variables
are empty/unavailable there and in the other tested scopes. These presence facts
do not establish credential validity or prove absence under untested names.

The existing token receives HTTP403 from repository/environment secret-metadata
listing. The GitHub connector does not expose those sensitive endpoint families;
the auxiliary browser has no authenticated GitHub settings session. No permission
was expanded and no browser authentication became a prerequisite. Therefore full
secret-name enumeration and absolute absence of a CLI password remain unverified.
Exact original public receipt ZIPs and extracted metadata are conserved alongside
this document. A later narrow probe checks actual Open API application/account
authentication and authorized live/demo account counts, encrypting original
responses with the existing custody key; it does not select arbitrary demo accounts.

| Official mechanism | Required information | Actual evidence and scope |
| --- | --- | --- |
| Open API application authentication | Client ID and Client Secret | Existing named credentials present; official application-auth message is distinct from account authentication |
| Open API account/history access | Access Token and authorized API account ID | Existing Access Token present; original identity binding and read-only allowlist preserved |
| Open API token renewal | Client credentials and Refresh Token | Existing Refresh Token present; not consumed by these probes; renewal must conserve the replacement token pair securely |
| CLI batch authentication | cTrader ID and `--pwd-file`, then UI account number | Tested credential names empty/unavailable; no documented OAuth-to-password equivalence found in the cited current official sources |
| CLI environment parameters | `--environment-variables`; long option names with hyphens retained | `CTID`, `PWD-FILE`, `ACCOUNT` are parameter sources, not another authentication mechanism; `PWD_FILE` is not the documented `PWD-FILE` option |
| Demo/Sandbox | Applicable official endpoint, authorized account and actual credentials | Open API live/demo connections are separate; an unspecified Sandbox is not silently equated to CLI authentication or a newly created account |

Official references: [CLI setup](https://help.ctrader.com/ctrader-cli/setup/),
[command authentication](https://help.ctrader.com/ctrader-cli/use-commands/),
[Spotware CLI references](https://github.com/spotware/CLI-references),
[official CLI skill setup](https://github.com/spotware/ctrader-skills/blob/main/skills/ctrader-cli/references/setup.md),
[Open API authentication](https://help.ctrader.com/open-api/account-authentication/),
[Open API FAQ](https://help.ctrader.com/open-api/faq/),
[separate endpoints](https://help.ctrader.com/open-api/proxies-endpoints/).
The Open API account ID is not the account login number used in UI/CLI.

## Optimization, conversion and common portfolio

[Official optimization](https://help.ctrader.com/ctrader-cli/optimisation/) describes
Grid/Genetic, `--cores`, custom `--fitness`, multiple `--criteria`, documented
main-timeframe sweeps, `tick-csv`, `.optres` and per-pass exports. `--fitness` and
`--criteria` are mutually exclusive. Optimization uses `--timeframe`; backtest
uses `--period`. The documented local edition must be distinguished from internal
or cloud builds. Existing 5.10.1/5.10.6 command/compilation evidence is retained;
known unauthenticated probes are no longer rerun.

`--precise-conversion` is documented for backtest and optimize. The official
[settings reference](https://help.ctrader.com/ctrader-algo/references/Plugin/Backtesting/BacktestingSettings/)
explains that precise conversion retrieves additional historical symbol data for
profit/margin conversion into deposit currency, rather than approximate rates.
This does not certify our separate EUR ledger's quote-side costs or missing FX
marks. An authenticated comparison with native monetary conversions is still
required. Generic Desktop/CLI/Cloud badges on plugin types are insufficient:
the same reference explicitly says plugin-only settings cannot be driven from
a CLI or Cloud plugin. Use the actual documented CLI options for machine-side work.

The [5.10 changelog](https://help.ctrader.com/ctrader-algo/documentation/changelog/)
also documents Monte Carlo, reproducible simulation settings, CSV data export,
fresh downloads and additional symbol/timeframe data. Documented functionality
and our authenticated product execution remain different evidence. Do not invent
flags absent from the actual installed build.

The current cBot uses a native modeled common book while sending zero broker
orders. Therefore platform NetProfit/TotalTrades/Drawdown cannot automatically
represent that book. Official optimizer results must be bound to the exact native
common-book evaluation and its source/configuration, including Held+Pending,
fill revalidation, costs, unknown equity and weekly financed round trips. Custom
GetFitness needs an explicit common-book bridge; a single-symbol platform result
or a list of symbol parameters is not proof of shared-capital portfolio parity.
That authenticated bridge and official economic optimization are still unfinished.

The specific technical credential dependency does not withdraw OWNER permission
or stop native development. Neither OAuth Refresh Token nor Client Secret is
used as a CLI password; no credential is requested through chat, no unsupported
login route is invented, and no existing token pair is rotated without secure
continuity. Zero live/demo orders, Cloud activation and external contact.

## Actual bounded Open API execution

[Run47116359441](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47116359441)
at main `a6e5ed1c4e9657b7c8d55233255487095eb39a1e` completed successfully.
Application authentication and Access Token account-list retrieval succeeded on
both official endpoints. The existing token's returned account list contained
one explicitly LIVE account and zero DEMO accounts in both responses. The
original committed LIVE identity authenticated successfully and the read-only
trader response confirmed Pepperstone. No arbitrary DEMO account was selected
or authenticated. These are facts about this token's authorized list; they do
not prove that OWNER has no other Sandbox application/account/resource.

Six original response packets were encrypted to the pre-existing custody
recipient. The exact public artifact ZIP is preserved, including all public
boolean/count fields, with no account identity or token values. No market data
request, token refresh, account creation, order or Cloud activation occurred.
The original protected ZIP is separately pinned for byte-exact preservation and
remote readback in the existing unpublished draft research release; no private
key or plaintext is needed for that conservation.

The original inventory receipt's PasswordNamedCandidates field listed tested
password references even when their availability was false. Its availability
booleans are authoritative; no non-empty password was shown by those references.
The later implementation filters that list to non-empty candidates, preserving
the original receipts unchanged. Complete secret metadata enumeration remains
HTTP403, and actual CLI authentication/backtesting/optimization remain unexecuted.

The new native Core/Replay/check assemblies were separately inspected as actual
.NETCoreApp,Version=v10.0 PE metadata; compiler installation is not substituted
for artifact-framework evidence. The assembly hashes describe that new local
build and do not rewrite the identities of prior original executions.

## Completed conservation and current-product SDK build

[Custody run47118103130](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47118103130)
completed. Asset827366108 (`auth-47116359441-encrypted-original.zip`) in existing
release467685775 is exactly the original1,494-byte encrypted ZIP, SHA-256
`dd02d341956c317948e3858a24064b6b233435fcbbbccfadf506c029835bafc1`.
The entire uploaded ZIP was downloaded again and verified; the draft stayed
unpublished and the nine original terminal fragments were untouched. Neither
private-key access nor decryption/semantic restoration was performed by custody.
[Original readback receipt](authorized-cli-infrastructure-20261203/auth-ciphertext-durable-readback.json).

The updated current source was also rebuilt machine-side using the already
functioning official cTrader.Automate1.0.21 package (exact prior pinned package
SHA-256) with SDK10.0.404. Minimal, library and current-product builds, actual
.algo generation, Replay and PE-framework inspection all succeeded. The current
product technical .algo is1,375,354 bytes, SHA-256
`21dba464334ac303ccb00976eb3b6585448f565c360eb0172da40fad36a4abbc`.
Its260 native source files were identical to the GitHub source before this
conservation commit. This is a local machine-side build, not an invented Actions
run: the original receipt's ActualRun/ActualRevision remain null, with source
binding recorded separately. The complete original proof ZIP conserves all build
outputs, technical controls, metadata, source manifest and raw logs. The artifact
remains technically unqualified; it is not the final product delivery, actual
CLI authentication, optimizer invocation, funded economic result or Cloud test.
