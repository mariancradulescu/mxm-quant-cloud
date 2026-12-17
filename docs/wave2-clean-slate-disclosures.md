# Wave 2 clean-slate (MH-TSR + continuous DD allocator) — disclosures

Status: local branch `exec/wave2-clean-slate-mhtsr`, not pushed, no PR yet. Written after the
independent audit MAI-10 (Round 5, `BLOCKED_WITH_FINDINGS`) to put the disclosures in `docs/`
instead of only in a commit message (MAI-10 m6).

## 1. Economic value: UNDEMONSTRATED

- All Wave 2 checks in `tests/Mxm.Checks` are deterministic **synthetic** checks. They prove
  implementation properties (causality, fail-closed behaviour, floor arithmetic), **not** profitability.
- A green build, a `PASS` count or green CI is **not** an economic demonstration.
- BRUT, costs, NET, equity, continuous drawdown, HARD21, recurrence and temporal distribution on real
  tick data have **not** been measured for these engines yet.

## 2. Scope split (MAI-10 R5-B1(a)): live flexible capital and cash flows deferred

- Wave 2 is limited to the canonical `docs/OWNER_SPEC.md` historical qualification profile: one common
  EUR300 initial book, no deposits or resets (OWNER_SPEC:8 / :11).
- The un-wired live cash-flow API (`ApplyVerifiedBrokerCashFlow`, `BrokerCashFlowRecord`,
  `BrokerCashFlowResult`, `ContinuousRiskConfig.LiveOperation`, the `HistoricalQualificationMode`
  toggle) was **removed** from this Wave 2 change. It verified only that caller-supplied numbers were
  consistent with each other, not that money moved at the broker (MAI-10 R5-B1).
- Live flexible capital (any positive starting balance) and broker-verified deposit/withdrawal peak
  adjustment are **deferred** to the subsequent `Mxm.Cloud` integration, where they will be wired
  directly to `Algo.Transactions` with real broker provenance (transaction id, type
  Deposit/Withdrawal, timestamp, balance continuity).
- In Wave 2, `ReconstructedPeakState.FreshAccount` returns Known only for a starting capital of exactly
  300 EUR; any other starting capital is Unknown (fail-closed) (MAI-10 R5-B2).

## 3. Caller-supplied peak flags

- The peak anchored/reconciled flags, the fresh-account deal/transaction counts and the provenance
  string are still **caller-supplied contract inputs**. They are not yet reconstructed from broker
  history inside `Mxm.Cloud`. The allocator has no production caller yet; Core–Replay–Cloud parity for
  the allocator is undemonstrated.

## 4. Reserve floors (MAI-10 R5-M1)

- Minimum reserve floors are instrument-relative engineering thresholds, **not** OWNER limits:
  adverse slippage reserve >= `0.00002` x reference price (0.2 bp), and, since the Round 6 audit
  (MAI-11 M-R6-1), also >= `0.001` x stop distance (0.1% of the stop), i.e. adverse slippage reserve >=
  `max(0.00002 x referencePrice, 0.001 x stopDistance)`; and, when the instrument can cross
  the close, q99 gap reserve >= `0.001` (10 bp of notional). Configuration may make them stricter,
  never weaker.
- These values are not calibrated on real data yet; calibration belongs to the real-data evaluation.

## 5. Check-count pins (MAI-10 m5)

- The pinned minimum check counts in `tests/Mxm.Checks/Program.cs` detect accidental removal of the
  Wave 2 suite. They do not prove the content of the checks (a suite replaced by trivial passing
  checks could still satisfy a count). Content is covered by mutation testing and independent audit.

## 6. OWNER_SPEC

- `docs/OWNER_SPEC.md` is untouched (`git diff main -- docs/OWNER_SPEC.md` is empty).
- OWNER authorizations reported in agent messages ([t25u], [t30u], [t31u], [t34u]) about flexible live
  capital are not independently verified by the auditor; with the scope split above they concern only
  the deferred `Mxm.Cloud` live integration, not this historical qualification profile.

## 7. Still open

- Wave 1 one-line fix (N1) is not on `main`.
- No LIVE/DEMO/cTrader Cloud activation is implied or authorized by this work.

## 8. Round 6 audit (MAI-11) follow-up

- **R6-B1 — canonical 300 EUR on every peak constructor.** In the Wave 2 canonical OWNER_SPEC
  historical profile, `ReconstructedPeakState.Known(peak)` returns Unknown for any positive peak below
  300 EUR (non-positive still throws), and `ReconstructedPeakState.FromEquityHistory(...)` returns
  Unknown unless the first (anchored) mark is exactly 300 EUR and the reconstructed peak is at least
  300 EUR. `FreshAccount` already required exactly 300 EUR. The allocator constructor additionally
  treats a known peak below 300 EUR as unknown (fail-closed). The earlier test that accepted
  `Known(250)` / `[280,290]` has been corrected. Flexible live capital is unchanged: deferred to the
  `Mxm.Cloud` integration (section 2).
- **M-R6-1 — reference price vs stop distance.** `ReferencePrice` is **caller-supplied** until it is
  wired to `Mxm.Cloud` broker quotes. To stop a forged reference price from voiding the relative
  reserve floors, `Evaluate` refuses (`REJECT_INVALID_CANDIDATE`) and `FloorGuard` mandatory-closes an
  exposure when the stop distance is <= 0, >= the reference price, or > 0.50 x reference price, and the
  adverse slippage reserve must be at least
  `max(MinAdverseSlippageFractionOfPrice x referencePrice, 0.001 x stopDistance)`.
  These are engineering thresholds, not OWNER limits.
- **m-R6-2 / m-R6-3.** A non-positive adverse slippage reserve is always a missing reserve, even when
  the reference price is so small that `0.00002 x referencePrice` rounds to 0. `Evaluate` refuses
  (`REJECT_INVALID_CANDIDATE`) a volume step below 1e-18 and returns a fail-closed rejection instead of
  throwing `InvalidOperationException` if the post-rounding invariant is breached.
- **D-R6-1 — gap floor is anti-epsilon only.** `MinGapReserveFraction = 0.001` (10 bp of notional) is
  **only an anti-epsilon lower bound**; it is not a realistic q99 gap reserve for metals, indices,
  energy or crypto. The per-asset-class real gap reserves (q99) will be calibrated empirically on the
  real 2024-2026 broker data in the custody evaluation phase, not assumed from synthetic tests.
  `CanCrossClose` is also **caller-supplied** until wired to `Mxm.Cloud` broker metadata/quotes.
- **R6A02.** The reflection test now uses a strict allowlist of the public surface (methods, public
  setters, writable fields, events, public constructors) of `NativeContinuousRiskAllocator` and
  `ReconstructedPeakState`.
- Economic value remains **UNDEMONSTRATED**.
