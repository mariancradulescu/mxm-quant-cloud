# D3b mutation check (PR #1303 + dynamicLeverageStatus / fxStatus)

Reproducible mutation testing of the guards in `research/mxm_public_contract_terms.py` against
`research.test_mxm_public_contract_terms`.

Exact command, run from the repository root (Python 3.12+ with `pip install -r research/requirements.txt`):

```
python research/mutation/d3b/run_mutants.py --out /tmp/d3b-mutants.json
```

- `mutants.py` holds the definitions: T7-01..T7-16 (from audit a94fb7b7, section 8), N-01..N-26 (remediation
  mutants for 61e28e77) and A-06, A-06b, A-22 (reservations of audit 61e28e77). DL-01..DL-14 (dynamicLeverageStatus: status forced to OK, FAILED mapped to OK, raw error text leaked, empty
  tiers, completeness flag, consistency/enum checks, binding, log marker) and FX-01..FX-04 (N-b1 fxStatus: staleness
  ignored, stale EURUSD price kept, validator check removed, boundary). AU-07..AU-I2 (17, AUDITOR #1306 follow-up: A-07/A-09/A-11/A-12 analogues, M-1 FX recompute, m-1 tier validity, m-2 empty symbols, m-4 legacy failure, I-6, consumer gate) and AU-m5a/AU-m5b (m-5 of audit 10af98d1: refDateUtc == iso(refDateMs); EURUSD refBarOpenMs == sigma1h_24_lastBarOpenMs). AU-X01/AU-X02 (m-8 of audit 7464a34b: m-5 checks must not be skipped on a missing/null sibling field), AU-m6a..AU-m6e (m-6: duplicate EURUSD row FX_DUPLICATE_ROW, duplicate summary row, duplicate terms row, name/id halves of the common require_unique_symbols) and AU-M1a..AU-M1d (M-1, DIRECTOR ask-qrouuf: vacuous public terms / market summary refused by check_tree through the common require_nonvacuous helper; helper rejects 0 and bool). In total that's 93 mutants. DL mutants may target
  research/mxm_wave2_readonly_collect.py (5th tuple element); every target is restored and sha256-checked.
- Exit code 0 means the baseline is green and every mutant is applied and KILLED. 1 means at least one mutant
  SURVIVED or was NOT_APPLIED. 2 means the baseline is red. 3 means the restore failed.
- The target file is restored byte-for-byte after every run, and its sha256 is checked. Nothing is committed.
- Network-free: only synthetic fixtures and a per-process test RSA key. No custody key and no broker data.
- T7-16 (rawBarsPublished = emit flag) is a defect under the DIRECTOR decision: clear output never contains raw
  bars.
