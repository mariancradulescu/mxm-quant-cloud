# Actual algorithm runtime probe for independent review — 4 December 2026

The cumulative compiler test is complete in run 47435408593; every mandatory control passes.
It is not a runtime isolation certificate. The exact observed compiler invocation is the official
`algohost.netcore/linux-x64/algohost.netcore --title=Build --target-id=<synthetic build session>`.
The trace establishes only that build mode and its synthetic file denial.

The new native C# probe executes checks only from Robot.OnStart in official historical modes.
It has no order API, subprocess, shell, arbitrary remote endpoint, credential binding or launcher.
Its result must contain every named check, verified and passing; absence, connection refusal,
unavailable fixture or unexpected exception cannot pass. It never outputs credential values.
Positive fixture controls precede private-file, parent-process, inherited-descriptor, environment,
arguments, Unix IPC and loopback-network checks. The fixed loopback endpoint is synthetic only.

The exact review configuration is `ops/cli-runtime-isolation-review-20261204.json`.
Build outputs pin the probe and its source/configuration. Runtime support, actual official process
transition, minimal filesystem/IPC/network policy and complete external cleanup must still be witnessed.
Compilation does not prove any OnStart execution. No new synthetic authentication attempt is scheduled.

The preserved official container attempt in run 47088509153, already conserved in
`docs/framework-evolution-20261203/run-47088509153/container/receipt.json`, demonstrates that
backtest/Grid/Genetic execution requires a password-file argument before starting the runtime.
The current v7 authorizes authentication alone. Combining any cBot with real credentials remains
disabled until the exact runtime closure and boundary have been independently reviewed.
This scopes the unavailable operation to credentialed algorithm execution; C# monetary research,
optimization through the common ledger, data reuse and autonomous-product development continue.

Official APIs: https://help.ctrader.com/ctrader-algo/references/Application/RunningMode/ ;
https://help.ctrader.com/ctrader-cli/cbots/ . Stable net6 functionality is unchanged;
this new component targets net10 through the official 1.0.21 package without vendor modification.
