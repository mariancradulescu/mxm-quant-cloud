# D0/D3c expanded-universe collector — mutation suite

Target files: `research/guard_universe.py`, `research/mxm_universe_collect.py`,
`.github/workflows/mxm-broker-readonly-collection.yml` (D0/D3c wiring only).
Test module: `research.test_mxm_universe_collect` (network-free, synthetic fixtures, no secret).

Run from the repository root:

    python research/mutation/d3c/run_mutants.py --out /tmp/d3c-mutants.json

Exit 0 only when the baseline is green and every mutant is applied exactly once and KILLED; every target is
restored byte-for-byte (sha256 checked). Sibling of `research/mutation/d3b` (left unchanged so that PR #1306
does not conflict).

Coverage (53 mutants): expanded guard allow/deny (G01–G06), batching ≤ 50 and bisection (C01–C05), in-run
resume / reconnect budget / guard violations never downgraded (C06–C08), completeness fail-closed (C09–C11,
C31–C33, C39), closed status enums (C12, C20), OOS terms dating (C13–C15, C40), margin off by default and never
public (C16, C17, C41), public allowlist / price keys / identity / names (C18–C25, C35), whole-tree guard
(C26–C30), distinct leverageId requests (C34), account-class evidence and contract-unit flags (C36–C38),
plan/out-dir checks (C42–C43) and workflow wiring (W01–W04).
