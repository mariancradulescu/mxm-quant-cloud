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

## Executed follow-up, run 46984259252

| Actual route | Observed result | Public archive / SHA-256 |
| --- | --- | --- |
| Linux Homebrew + runtimes 6/8 | CLI 5.9.0.28 starts; native net6 template builds and metadata reads; explicit net8 rejected CT0004 | 15660619062 / c979c63f5a99087e8e03f54f4c121ec86dab08d03918442bd203d3166871518a |
| Windows signed Desktop installer | Installer succeeds, signature Valid (SPOTWARE SYSTEMS LTD); bundled CLI 5.10.22.54872 builds net6 template; net8 TimeProvider fails CS0234 | 15659744195 / 2d90216f754c632c632ac20a21a5bfe51dfe76859e89fa2949298097444a64f5 |
| macOS 15 arm64 Homebrew | CLI 5.9.0.3 starts, packaged runtimeconfig net10; create/build stop at missing CTID, compiler not reached | 15658509989 / 9d2179be97240824ee23aa703751196ccce904e30b0ce189ba8421f66cd2a3ab |
| Windows WinGet | Detailed Inno Setup log identifies PrepareToInstall failure in Expand-Archive for embedded Python, before installation | 15661661913 / ce60a2e9fedf2c93b34cf6bc05d7be5981f5679067ee7b7050fe6673b29e6c81 |

All four archive digests were verified locally. Desktop's GUI compiler was not
automated; the observed compiler is its bundled CLI. No new .NET 8 product was
built, authenticated, run or promoted. Docker's previous evidence was reused.

The next Windows prerequisite diagnostic downloads the exact official embedded
Python ZIP named by the installer, validates ZIP/CRC and captures native Windows
PowerShell and pwsh Expand-Archive results without executing its contents. It does
not patch the installer or change security settings. Run 46987026667 reproduced the underlying error with the same official ZIP
(valid ZIP/CRC, SHA-256 0ace3ff385039915005a85b3fb9a3fbefb3b4c9d31e248e4b699d91fdb93e057):
Windows PowerShell 5.1 selects Microsoft.PowerShell.Archive 1.2.7 from the inherited
PowerShell 7 module paths and fails resolving the 3-argument ExtractToDirectory
overload. pwsh 7.6.10 extracts the same 34 files successfully. The public Windows
archive 15663966975 has SHA-256 46e06eca0c70ab13387fa2b0159614a7c40e9bee223f6687113dced0427f2aa2.

Microsoft's official about_PSModulePath documents this intermediate-process
inheritance problem and recommends removing PSModulePath from the child process
environment. The follow-up tests that exact documented remedy on the same ZIP,
then installs the unmodified official WinGet package with only that child-process
environment corrected. No global setting, execution policy or vendor file is
changed. The first remedy run 46987686301 still failed because Windows Python normalizes
environment names to uppercase: popping mixed-case PSModulePath from a copied
plain dict left PSMODULEPATH intact. Archive 15663977826 has SHA-256
d0efbad202fa95b06d2aedf7a342febbd7ed2b757896efc3ba6a3939e6a2768d.
The continuation removes the key case-insensitively and asserts its absence.
Linux, macOS and Desktop results are preserved and are not repeated by this
Windows-only continuation. Run 46988964766 succeeded: Windows PowerShell selects native Archive 1.0.1.0,
extracts 34 files and the unmodified official WinGet installer exits 0. Installed
CLI is **5.9.0.38**. Artifact 15663048236 SHA-256:
8c5e54e3c00186faf7b19020bc1a1d7825bbeebd5cc3d6dd99c362d87234edf2.
The -q create/build route then stops at missing CTID, so no net8 compiler result
is inferred for this distribution. Both documented project-command routes are
checked next without credentials: named options with and without -q. This is
normal public build/scaffold usage; no authentication checks are disabled.
The remaining comparison runs Windows and macOS only; Linux and Desktop evidence
remain preserved.
https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_psmodulepath?view=powershell-7.6

## Procedure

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
version is not the CLI assembly's four-part version. The OWNER-cited 5.9.0.38 was found in the initial official agent instructions,
commit 818548455eca1fae6ed78ec4cc17322d61c38064, as the observed build for an
August 2026 documentation audit. Commit 1a4e9f5df9ec63efa89ff4393b01b6ac8c3b7405
removed that build-specific claim in v0.2.0. It is not a guaranteed current package
version or evidence of .NET 8 support. Current distribution differences are
measured separately above, including the much newer Desktop-bundled CLI.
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
