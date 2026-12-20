# MXM Wave 2 hooks — known limits and disclosures (MC-18 R3)

This document is committed with the hooks `research/mxm_wave2_custody_eval.py`,
`research/mxm_wave2_readonly_collect.py` and `research/wave2eval/`. Both scripts reference it in
their docstrings, and every evaluation report carries the same list in `knownLimits` plus
`disclosuresDocument`.

## Economic status

- `economicStatus` is **always** `UNDEMONSTRATED`. The hooks never stamp a result as demonstrated.
- `unauditedConditionalWindowChecksPassed` is a separate boolean with the raw single-window check
  (REAL label, canonical parameters, complete coverage, NET > 0, continuous DD < 0.30, every eligible
  week >= 21 closed cycles). It is conditional, unaudited, and does **not** demonstrate economic
  profitability.
- Economic value remains **UNDEMONSTRATED** until the real custody runs and an independent audit are
  complete. Passing builds, tests or synthetic runs are not economic evidence.

## Data and OOS contract

- OOS (`oos_2025_2026_present`) evaluation supports **D1** bars only (H1/M5 BID/ASK aggregated from
  BID/ASK ticks, plus D4 gaps). The **D2** raw tick mode is not evaluated in OOS.
- An OOS collection must start at or after 2025-10-01T00:00:00Z and end exactly at the plan end
  (2026-12-17T00:00:00Z unless the plan says otherwise). Collections from the annual in-sample window
  are rejected.
- OOS symbol sets must be exactly equal: planned symbols == symbols with H1 bars == symbols with M5
  bars == symbols with coverage files, and the planned roster must include all 13 annual symbols.

## Costs and terms

- Intraday swap schedules (e.g. BTCUSD and ETHUSD, 4-hour) are priced by the canonical Core swap model (modulo-period phase, exact fractional accrual, explicit ACT/365 percentage day-count); excludedSymbols lists only actual fail-closed exclusions (Track A PR-A1 corrected a false exclusion claim).
  They are excluded from trading and always listed in `excludedSymbols`.
- Current contract terms are projected backward onto historical windows
  (`projectCurrentTariffBackward`); `historicalTermsCertified` is `false`.
- The EUR margin per unit is the currently captured margin and is not rescaled with historical prices.
- If collector contract specs carry a legacy `minCommission` but no `preciseMinCommission` /
  `minCommissionType`, the minimum is treated as zero and the symbol is listed in
  `termsUsed.legacyMinCommissionIgnoredSymbols` with an explicit warning.

## Operations

- The collection workflow has a **300-minute** timeout. Long tick windows must be split into chunks of
  at most 400 days. OOS evaluation accepts a single D1 collection run id.
- Collector plaintext is written only to a private 0700 temporary directory outside `--out`
  (under `$RUNNER_TEMP` when set) and is wiped on exit, error, SIGTERM, SIGINT and SIGHUP. Because it
  is never inside `--out`, the `if: always()` upload cannot publish plaintext even after SIGKILL.
- FloorGuard never liquidates a symbol while its market is closed on a stale bar; the liquidation is
  deferred to the symbol's next bar and filled at that reopening bar's adverse extreme
  (`FLOOR_GUARD_DEFERRED_REOPEN`).
