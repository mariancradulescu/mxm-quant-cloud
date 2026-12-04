# Cumulative compilation-host isolation criteria — 4 December 2026

OWNER continuation from main `6837cac0d91553b955d0225e561af349fe949538`.
The original CLI v7 authentication executor, secrets, environments and protections are unchanged.

The prior closure returned success using only help/version. The corrected result requires all of:
successful unauthenticated help and version, a successful unconfined compilation control,
loaded AppArmor profile, observed exact official algohost execution, EACCES for the synthetic
source path in the traced compiler, an explicitly failed confined-build JSON payload, removed profile and removed synthetic material.
Missing, mistyped or failed witnesses and probe exceptions fail the job after recording its result.
Artifacts are conserved on both successful and failed probe runs.

This proves only the stated compiler file-denial boundary. The profile still permits broad file,
network, Unix IPC and inherited execution access. It does not isolate an authenticated algorithm runtime,
its same-process memory, credentials, own arguments or session. No runtime-isolation certificate,
backtest, optimization, account authority extension, credential use, order or Cloud activation is asserted.
Exact executable runtime configuration must be independently reviewed before credentials and a cBot are combined.
The regression tests mutate every mandatory criterion; real probe execution is GitHub-side only.

The official CLI may return exit zero for a structured build result. Both build payloads must be uniquely parsed and bound to the exact project; control success and confined failure are required. Generated bin/obj are removed and the canary changes before the negative control, preventing a cached positive compilation from masquerading as denial. The source also has a direct compile-time dependency on the canary.
