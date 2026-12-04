# CLI V5 account semantics release — 4 December 2026

V4 real run [47301170295](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47301170295) recorded CLI exit 0 and SIGNED_IN_OBSERVED, but did not verify the approved account. No retrospective raw-response cause is asserted. Credentials remain untouched.

V5 uses the unchanged fixed `accounts -q` command, approved native login filter, exact Pepperstone filter, explicit password file and pinned official image. It accepts both documented account shapes and formatting variations while requiring unique native login, Pepperstone, EUR and LIVE. It publishes only a closed set of semantic match/type/presence categories. Arbitrary raw account output, account numbers, credentials and balances remain private and are destroyed.

## Verified source and isolation

- Frozen ref: `security/cli-authenticate-only-v5`
- Snapshot: `b113cbf8c171c5aa4937b80e0d11e29380980b90`
- Closed seven-file tree: `edff2d3a5cb883ed94fe183b6cba8bc709db94fe`
- Code SHA-256: `a58d71b3675c726b976610c9016f423e09f5cf50eeeab671a179719da2a699a8`
- Active exact-ref native ruleset: 28734236; update, deletion and non-fast-forward restricted; empty bypass list.
- A real child update to `50fe158da049cfdab1081c71694b4fd59dc134f6` was refused by GitHub. Ref remained unchanged. All seven remote source files matched the inspected bytes.
- Environment 29442408806 was updated in place to exactly the V5 branch, one branch and zero tags. Reviewers, timer and admin bypass remain disabled. All three existing secret records and update timestamps were preserved.
- 59 focused local tests passed. Candidate run [47303001371](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47303001371) passed 39 targeted tests and actual pinned-container offline route and dummy identity checks. Network none, no environment, no real credentials, zero broker requests/orders/Cloud.
- Previous immutable roots V1–V4 and all positive/negative receipts are preserved.

## Required execution sequence

After this registration merges through protected main, collect a fresh native denial of main before runner allocation, then execute a one-shot frozen V5 dummy request. Only after its actual protection gate, closed semantic receipt and both cleanup checks pass may a separate reviewed one-shot real request run.

The real job may issue the single fixed accounts query only. CLI success alone does not establish account identity. Success requires the actual V3 receipt to verify the approved native login, broker, currency and LIVE environment, with temporary password and container absence proved. No cBot, order or Cloud execution is authorized by this release.
