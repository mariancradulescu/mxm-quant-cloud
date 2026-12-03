# Official .NET 10 implementation and applicability evidence

Starting main: `96285fe5c9dd09c67e9a11ade5720b50b4bea3a8`. Follow the current [direct framework-evolution mandate](OWNER_FRAMEWORK_EVOLUTION_NET10_MANDATE_20261203.md). Original OWNER_SPEC and all existing addenda remain unchanged. Preserve both the interrupted intervention's useful evidence and PR #718: [exact four-file blob reconciliation](framework-evolution-20261203/PR718-preserved-files.json). The old workflow is archived as text, so preserving it does not repeat unchanged Windows/macOS failures. No external contact is attempted or required.

## Actual official SDK path

Microsoft SDK10.0.404 / MSBuild18.9.15 / runtime10.0.15 and unmodified Spotware cTrader.Automate1.0.21 build a minimal net10 cBot, a net10 cBot with a referenced net10 library, and the complete native product. Core, Replay and Cloud select the same requested framework through the standard MSBuild property `MxmTargetFramework`. The existing default Core/Cloud net6 and Replay/checks net8 graphs remain intact as historical functioning paths. A framework value is not a permanent version ceiling; later stable compatible values require their own official support and validation.

```text
dotnet build src/Mxm.Cloud/Mxm.Cloud.csproj -c Release -p:MxmTargetFramework=net10.0 -p:AlgoPublish=false
dotnet build src/Mxm.Replay/Mxm.Replay.csproj -c Release -p:MxmTargetFramework=net10.0
```

No production C# source is changed by the migration. The SDK validation compares all258 Core/Replay/Cloud C# source hashes before and after the temporary build. Actual PE metadata, not the csproj spelling, identifies both product assemblies as `.NETCoreApp,Version=v10.0`; their BCL references include version10.0.0.0. Official packaging remains enabled. Actual generated `.algo` files and hashes, robot metadata, package hash and full source manifest are recorded in [the local SDK receipt](framework-evolution-20261203/local-sdk10-receipt.json) and [actual assembly inspection](framework-evolution-20261203/local-actual-frameworks.json). Those are local build measurements, not Cloud runtime qualification or an authenticated economic backtest.

The recorded package SHA-256 is `571bb550d5b81e9efaf6ae8381bfddba2209ed308c209a4fff770ae88dd96b37`. Its untouched targets automatically select tools/net10.0 under MSBuild18+, versus tools/net6.0 under older Core MSBuild. The paired interrupted net8 probes reached both actual task implementations and still received CT0004; they are preserved, not repeated or relabelled successes. The earlier Core8/Cloud10 full-product build also succeeded and remains useful component evidence; the current target proceeds directly to Core10/Cloud10.

## Distribution, format and framework distinctions

The official [Console Docker5.10.1 release](https://github.com/spotware/ctrader-console-docker/releases/tag/5.10.1), published18September2026, documents net6/net10 compile/run, the image's .NET10 migration and optimization/MonteCarlo/tick-csv capabilities. The [5.9.10 release](https://github.com/spotware/ctrader-console-docker/releases/tag/5.9.10) separately records the unauthenticated build fix. Version tags, image digest, actual executable version, SDK/reference packs and architecture must be measured independently; do not infer them from the package-manager version or from another distribution.

The old public Linux Homebrew package, verified SHA-256 `da0f5fb0c58980be9143fafca9839de784084b6e323321d9e03e5c3e64bec562`, reports CLI5.9.0.28. It rejects the newly SDK-built net10 product metadata with a TargetFramework format exception. This is evidence about that older reader, not Cloud incompatibility or a reason to patch its vendor files. The new validation uses the correctly scoped official5.10.1 image and records its resolved digest and actual reader outcome.

Microsoft's [support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) lists active .NET10 LTS and .NET11 STS. The official SDK package's public framework parser recognizes net6/net8/net10, but does not recognize net11 in the observed build. Parser recognition does not itself prove packaging: net8 is the counterexample. There is no demonstrated whole-cTrader net11 compatibility here, and no permanent ban on later versions.

## Native parity and compute measurements

`research/native_framework_parity.py` runs the same native C# under actual net6 and net10 runtimes, not two target labels on the same runtime. It records exact runtime/assembly frameworks, complete native checks, repeated output stability, detailed common-book lifecycle/restart traces, predictions/learning represented in those traces, financial events, accounting, capital, risk and checkpoint differences. Optional diagnostic output changes only tests; the original fixture receipt remains unchanged when disabled. A test benchmark's Order calls use the identical identity OrderBy operation so the same test source can compile on the historical net6 baseline.

Three repeated processes provide initial time/RSS measurements. These are synthetic-check process measurements, not a single final cBot footprint, an authentic complete-portfolio migration, a stable performance guarantee, or proof of better forecasts/profit. Record differences as findings; do not suppress them or silently rewrite original economic outputs. Default net6 preservation and final qualification remain independent gates.

## Official operations and access

The SDK probe compiles a minimal GetFitness override, not the integrated portfolio's optimizer objective. It does not claim the official optimizer invoked it. Container validation separates create/build/metadata from backtest/Grid/Genetic/GetFitness execution. Credential-free, network-disabled invocations can establish an access prerequisite but cannot constitute successful backtesting or optimization. No credentials are invented or supplied; Open API authorization is not substituted for CLI cTraderID authentication.

Cloud requirements document Linux and compile-time cross-platform dependencies: https://help.ctrader.com/ctrader-algo/documentation/cbots/cloud-requirements/ . The product retains a compile-time Core project reference and no Windows-only dependency. The diagnostic PE inspector's reflection is a machine-side tool, never a production runtime dependency. Static conformity and Docker metadata do not certify actual Cloud execution, full loss-of-local-state reconstruction or Pepperstone-specific runtime compatibility. No Cloud instance is activated. Pepperstone's official Automate material confirms C# backtesting/optimization generally, not a net10 Cloud runtime attestation: https://pepperstone.com/en-gb/platforms/tools/ctrader-automate .

Official sources also consulted: cTrader compiler/CLI setup/optimization/FAQ, cTrader API5.10 changelog, published Spotware CLI references and source examples, official forum replies (dated platform replies are not a current-version guarantee), Microsoft SDK/MSBuild versioning and current NuGet owner/version information. No forum opinion or old reply overrides current applicable official release evidence.

All technical artifacts remain explicitly unqualified. Zero live/demo orders, broker calls by these probes, Cloud activations, external messages, OWNER-PC activity or ChatGPT schedules. New large economic evaluations are not launched before the relevant official tool prerequisites. Source recovery, economic interpretation and other useful independent work remain authorized.
