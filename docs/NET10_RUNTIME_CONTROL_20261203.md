# Measured net10 runtime control

The newer runtime regressed in the short cold-process workload, so a documented runtime control was investigated before changing any production setting. [Microsoft's compilation configuration](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation) permits `DOTNET_TieredPGO=0`. This is a process-scoped research option, not an OWNER limit, platform requirement or final Cloud dependency.

`research/native_framework_jit_control.py` executes the same already-built native DLL six times in balanced DEFAULT/OFF/OFF/DEFAULT/DEFAULT/OFF order on one local machine. Every process runs actual10.0.15 and3991 checks. All six complete stdout byte streams, including their receipts and hashes, are identical. [Original receipt](framework-evolution-20261203/jit-control/receipt.json).

| Cold-process scope | Default | Tiered PGO off |
| --- | ---: | ---: |
| Median elapsed seconds |10.29094|7.84698|
| Peak resident KiB |413468|405004|

The observed median reduction is23.75%, with a2.05% peak RSS reduction. This isolates an actionable configuration effect in this workload; it is not proof of superior long-running replay throughput, native cBot memory, broker performance or improved forecasts/NET. No code, production project default, cTrader host, broker control or Cloud setting is modified. The authentic frozen-book reconstruction uses the normal runtime configuration and separately validates its financial values. The previous62-group allocation profile remains exploratory and distinct from this control.
