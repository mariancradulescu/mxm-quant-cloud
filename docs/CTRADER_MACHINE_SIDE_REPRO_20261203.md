# Official compiler reproduction — machine-side only

No account authentication, broker command, cBot execution, Cloud activation or
release qualification is part of this probe. Production Core/Cloud remain net6.

## Preserved evidence

Run [46976051239](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/46976051239):

* Official Docker 5.10.6.0: .NET 8 `System.TimeProvider` not resolved;
  SDK-built Core net8 DLL rejected with CS1705; temporary source-linked Core
  rejected with CT0006. These are three distinct compiler inputs, not migrations.
* Homebrew installs CLI 5.9.0.28, but its process cannot start without .NET 6.
* Windows installer hash verified by WinGet; installer exits 7. The old public
  archive contains WinGet stdout but **not** the detailed installer log it names.
  The root cause is therefore still unconfirmed. WinGet's wrapper exit is distinct.

## Follow-up actually configured, not yet a result

The PR workflow installs Microsoft's .NET 6 and 8 SDKs, including both runtimes,
on Linux, Windows and macOS. It records `--list-runtimes`, `--list-sdks`, executable
hash, actual CLI `--version`, available commands and packaged runtimeconfig files.
The runtime required to launch CLI does not establish a compiled cBot's framework.

Compilation uses the official agent documentation's named options:

```text
ctrader-cli create --kind=cbot --name=MxmOfficialNet8Probe --language=csharp -q
ctrader-cli build --project-path=<csproj> -q
ctrader-cli metadata <generated.algo>
```

stdin is closed; stdout, stderr and process exit are recorded separately. A build
requires JSON `success: true`, a newly changed .algo and successful metadata.
The explicit net8 minimal example references `System.TimeProvider.System`.
Product compilation is conditional on successful minimal compilation, uses a
temporary copy only, and is not runtime parity or certification of the .algo TFM.
Missing authentication is recorded, never supplied through Open API credentials.

The Windows route preserves the detailed installer log and WinGet diagnostics.
A separate disposable Windows job downloads the Desktop installer linked at
https://ctrader.com/download, checks Authenticode and the Spotware/cTrader signer,
runs the normal installer with no invented silent flags, and searches for its
bundled CLI. No protection is disabled and no account is signed in.

## Primary sources inspected

| Source | Snapshot |
| --- | --- |
| https://github.com/spotware/ctrader-skills | 51fc3e937fa64884c0d193180ebe6e7a0c2661f8 |
| https://github.com/spotware/CLI-references | edd10f53d812d9e416a5c7205eb3069e88c51c53 |
| https://github.com/spotware/ctrader-console-docker | ea9a6f0bdaa2e504d17907ad36d8d8bcf79c1e68 |
| https://github.com/spotware/homebrew-tap | 2ce4aa71a41f3cedc9330d78e19208d1b72c71f5 |

Relevant agent instructions: CLI SKILL, setup, algo lifecycle, routing/results and
exit codes. Formula version is `5.9.0`, with platform-specific SHA-256 pins; a package
version is not the CLI assembly's four-part version. The OWNER-cited 5.9.0.38 is
a comparison target; it is not inferred to be installed or net8-compatible.
Setup/FAQ/optimisation and Windows installation documentation were also inspected.

Official optimization supports Grid, Genetic, GetFitness, multiple criteria and
timeframe sweeps where the installed build exposes them. `--fitness` and
`--criteria` are alternatives; `optimize` uses `--timeframe` and a params JSON.
No authenticated optimization was executed by this compiler probe.

## Prepared official support clarification (not sent)

Subject: Official CLI .NET 8 compiler reference/package discrepancy

Please identify the official CLI/Desktop build and supported build procedure that
produce a .NET 8 cBot referencing an SDK-built net8 class library. Documentation
requires net8 cBots. The pinned Docker reproduction above resolves System.Runtime
6.0, does not resolve System.TimeProvider, rejects the net8 library with CS1705,
and rejects the source-linked full product with CT0006. No vendor files or
packaging restrictions were altered. Follow-up local/desktop logs must be attached
with their exact version, OS, SDK/runtime inventory, minimal source, stdout/stderr,
exit codes, generated file hashes and metadata before drawing a new conclusion.
Please also clarify which public distribution corresponds to example build
5.9.0.38 versus the installed Homebrew CLI 5.9.0.28.

Official channels: https://github.com/spotware/ctrader-console-docker/issues and
support@ctrader.com. This file prepares evidence; it does not contact anyone.
