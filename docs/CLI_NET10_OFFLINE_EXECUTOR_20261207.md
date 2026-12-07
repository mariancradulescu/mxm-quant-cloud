# Distinct official .NET10 offline compiler executor

Scope: compile and inspect the native observation product in the existing digest-pinned official Spotware 5.10.6 image, as an unprivileged user with a read-only container root, no capabilities, no new privileges, bounded resources, and no network during the compiler controls or product build. Public package restore is a separate credential-free phase. Positive and negative controls test parent-private file, synthetic environment, descriptor path, Unix socket path and loopback visibility from the actual .NET SDK/MSBuild host. Verify product and Core PE target frameworks are .NET10 and preserve source identity and the one technical native product .algo. No authenticated account is associated.

This is compiler/process-container isolation evidence only. It does not execute Robot.OnStart or the algorithm runtime worker, and cannot certify credential isolation in that worker. AUTHENTICATE_ONLY v7 is unchanged and not repeated. The official CLI operation documentation currently states a .NET8 cBot prerequisite; that documentation does not override the distinct actual .NET10 SDK build witnesses or certify .NET10 runtime compatibility. Keep compiler, metadata, runtime framework and actual worker execution evidence separate.

A later real algorithm-worker isolation qualification would need its exact official binary/process closure, .NET10 runtime observation, native IPC, positive fixture controls and denied channels in that worker. No real credentials or cBot execution is authorized by this compiler executor. Zero broker requests, orders or Cloud activation.

Sources: https://help.ctrader.com/ctrader-cli/setup/ ; https://help.ctrader.com/ctrader-cli/cbots/ ; https://help.ctrader.com/ctrader-algo/compiling/ .
