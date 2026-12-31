# D0/D3c expanded-universe collector — mutation suite

Target files: `research/guard_universe.py`, `research/mxm_universe_collect.py`,
`.github/workflows/mxm-broker-readonly-collection.yml` (D0/D3c wiring only).
Test module: `research.test_mxm_universe_collect` (network-free, synthetic fixtures, no secret).

Run from the repository root:

    python research/mutation/d3c/run_mutants.py --out /tmp/d3c-mutants.json

Exit 0 only when the baseline is green and every mutant is applied exactly once and KILLED; every target is
restored byte-for-byte (sha256 checked). Sibling of `research/mutation/d3b` (left unchanged so that PR #1306
does not conflict).

Coverage (83 mutants): expanded guard allow/deny (G01–G06), batching ≤ 50 and bisection (C01–C05), in-run
resume / reconnect budget / guard violations never downgraded (C06–C08), completeness fail-closed (C09–C11,
C31–C33, C39), closed status enums (C12, C20), OOS terms dating (C13–C15, C40), margin off by default and never
public (C16, C17, C41), public allowlist / price keys / identity / names (C18–C25, C35), whole-tree guard
(C26–C30), distinct leverageId requests (C34), account-class evidence and contract-unit flags (C36–C38),
plan/out-dir checks (C42–C43) and workflow wiring (W01–W04).

#1308 audit remediation (AUDITOR 7464a34b + DIRECTOR ask-qrouuf, 30 mutants): M-1 strict non-vacuity — empty
roster, captured == 0, 0.99 tolerance, exclusions counted as captured, no referenced leverageId, roster drift
(D3c/D0), any count accepted as the inventory, D0 empty roster (N01–N09); validator — captured > 0, tiers for every
referenced leverageId, no leverageId, exclusions enumerated by id+code, UNEXPLAINED basis, inventory arithmetic,
removed id still in roster (V02–V08); public surface — account keys refused, isLive re-published (V09, V10, C35);
m-6 duplicates — roster id/name (X04, V12), public row (V13); m-7 — invalid manifest/receipt not deleted,
manifest/public mismatch, no/both terminal records, receipt with public file (T01–T04); incomplete without reason
(T05); D0 incomplete under the VALID name (T06); workflow — VALID upload always(), failure upload without accepted
guard, legacy always() upload covering the universe lanes (W05–W07). C09/C10 retargeted to the new reasons.
