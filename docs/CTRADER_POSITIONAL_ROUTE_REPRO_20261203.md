# Official positional-route reproduction — 3 December 2026

Status: official clarification PREPARED, NOT SENT. The connected GitHub integration returned HTTP 403 (Resource not accessible by integration) when creating an issue in spotware/CLI-references. A direct official GitHub issue-form check required a signed-in session; no authorized session was present and no credentials were requested. This is an executive access limitation, not evidence that the official capability is unavailable. No issue was created, no authentication/security scope was expanded, and no OWNER-PC action is required by this record.

Run 47059746585 and both original public archives were independently downloaded and SHA-256 verified. Windows CLI 5.9.0.38 and macOS CLI 5.9.0.3 both reject documented named and positional routes before compiler execution. Preserve functioning net6; net8 .algo/framework/runtime/common-book parity remain unverified. These negative capability probes remain failures, never migration success.

## Prepared official clarification

The Algo projects section currently documents create/build as unauthenticated commands. On clean GitHub-hosted machines, official package-manager installations stop before scaffolding/compilation with `Missing --ctid in non-interactive mode.`

Observed distributions:

| Environment | Official install | Binary output |
| --- | --- | --- |
| Windows Server 2025 | WinGet Spotware.cTrader.CLI, successful unmodified installer | Version: 5.9.0.38 |
| macOS 15 arm64 | spotware/tap/ctrader-cli from spotware/homebrew-tap | Version: 5.9.0.3 |

Microsoft .NET runtimes/SDKs 6 and 8 were installed. `--version`, `--help` and `--commands` execute successfully. On both distributions, all of these documented routes exit 1 with the same missing-CTID error:

```text
ctrader-cli create --kind=cbot --name=MxmOfficialNet8Probe --language=csharp -q
ctrader-cli create --kind=cbot --name=MxmOfficialNet8Probe --language=csharp
ctrader-cli create cbot MxmOfficialNet8Probe csharp
ctrader-cli build --project-path=<existing.csproj> -q
ctrader-cli build --project-path=<existing.csproj>
ctrader-cli build <existing.csproj>
ctrader-cli build <existing.csproj> -q
```

The independently created minimal csproj targets net8.0 and references cTrader.Automate 1.0.21. Its minimal Robot uses System.TimeProvider as a framework-specific reference probe. The missing-CTID response occurs before compiler execution; we are not interpreting it as evidence that net8 is unsupported. No credentials were supplied, and no account, order, bot run, backtest or Cloud-start command was invoked. Vendor binaries/installers and authentication checks were not modified.

Reproduction and public original stdout/stderr, exact source, SDK/runtime inventory and exit codes:

- Source: https://github.com/mariancradulescu/mxm-quant-cloud/blob/c005fec645504ab59cf25f4cd73651ba40462187/research/ctrader_net8_probe.py
- Run: https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47059746585
- Windows archive: https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47059746585/artifacts/15696292401 — independently downloaded SHA-256 `7850ae734a872f1a4dfd84ed3400910dadc54c89b2a700116fc9c946016bd13c`.
- macOS archive: https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47059746585/artifacts/15695923440 — independently downloaded SHA-256 `00716e0516e9820bf2e949c52422803445fc0e7fad73bc92f16c6aa3c2c3f734`.

Which official build/distribution or documented invocation should be used for unauthenticated create/build? Is there an additional legitimate configuration prerequisite for these versions? Separately, what is the supported machine-side procedure/version for producing a net8 .algo with a compile-time SDK-built net8 Core reference? We will preserve the working net6 implementation until that migration is demonstrated.
