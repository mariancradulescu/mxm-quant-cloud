# Original decision memory and native stage feedback

## Problem and implemented behavior

The accepted diagnostic in PR #720 reconstructs experimental estimates because
the original forecasts are absent from that estate. Its lower monetary MAE does
not establish profitable selection. The new native opt-in records forecasts when
the engine actually makes the decision, before an outcome exists, and can learn
from that exact book's reconciled original forecast errors at admission and fill.

`CaptureOriginalDecisionMemory` requires a registered `OriginalDecisionEpochId`
and preserves an immutable JSON receipt chain inside
the existing Core checkpoint. Each receipt records the book/profile/cost domain,
original opportunity and episode identities, stage, clock, decision, units, risk
basis, known costs, funding ceiling, geometric reward (distinct from expected
reward), actual payoff/context and a hash of the supplied market/relational frame.
Unknown fields stay unknown. The source estate retains the underlying raw bars;
the receipt does not duplicate that history or certify source completeness.
The original payoff JSON includes its model/cohort/support/evidence fields.
Each actual receipt also binds the financial ledger prefix known at its stage.
A later replay is a separately identified evaluation; it cannot relabel its
forecasts as those of an old historical execution.

* Admission records the actual final choice or WAIT, including rejected volume
  alternatives and the common equity/Held/Pending state. WAIT has no funded
  episode ID. Different volume/side opportunities keep distinct keys.
* Successful fill records revalidated units/risk/cost/funding, the actual fill
  context and the forecasts actually computed by transition, dual-horizon,
  activity, family-barrier and competitive gates. Expired/rejected intents retain
  an explicitly unfilled admission reserve, without a fabricated fill forecast.
* Management records HOLD/REDUCE/CLOSE **intent**, not assumed execution.
  Asymmetric, multihorizon and continuation estimates use a remaining-reward
  target. Missing estimates remain null; some management branches do not produce
  a probabilistic forecast. An intent is reconciled with the original ledger for
  execution. Remaining-reward feedback is not yet a certified scoring lane.

The chain rejects modified payloads, missing/reordered receipts, foreign domains,
future decisions and non-original forecast origins on restoration. Context arrays
are serialized immediately, so later caller mutations do not alter the memory.
The observation-only Cloud parity adapter exposes the same Core receipts; its
existing scenario-domain restriction remains intact. No Cloud instance is started.

## Learning and accounting

`OriginalDecisionFeedback` is a separate, optional research ablation in the native
competitive funded book. It does not stack the previous funded-admission or
realized-feedback experiments. The original memory is required. Each financed
episode supplies at most one label per stage, bound to its exact profile and
funding/cost scenario. No capital or results from alternative books are summed.

An admission with resized execution is retained and marked not directly comparable
in EUR. It is not scaled into a fictional same-volume outcome. Fill errors require
matching actual units, fill risk and clock, complete native monetary reconciliation
and no crossed unknown path. Management is never labeled with the whole
entry-to-close outcome. WAIT/observer opportunities are not automatic feasible
funded counterfactuals. Incomplete and unsupported rows stay in memory.
Pure transition/activity/barrier price proxies keep a PRICE_PROXY target and are
not scored or recalibrated with whole financed-episode rewards. A primary funded
lifecycle forecast corroborated by a price proxy remains a lifecycle forecast.

Feedback uses only original mature errors with `AvailableAt < decisionAt`, balanced
by maturity day, for the same symbol/family/side/stage/book. Gross, net and
probability corrections are independently configurable. Positive as well as
negative reward errors can change estimates. Probability adjustment defaults off,
because the accepted exposed experiment worsened Brier; this is a comparator,
not a permanent prohibition on probability learning.

Lookback, minimum support and regularization are explicit research parameters;
lookback zero permits all available history. Context can require the same observed
regime. Unsupported context retains the raw forecast, without a payoff-based
fallback to another pool. This is initial information matching, not a demonstration
of robust regime anticipation or a permanent limit on contextual learning.

The original means/probability, shifts, support, latest mature feedback and options
are retained in `OriginalFeedback` evidence. Corrected lower scores are not
certified distribution quantiles. Cost coherence is enforced, tail protection can
only stay unchanged or worsen, and the original common-capital, Held+Pending,
fill, volume, margin and DD gates still apply.

## Validation and precise remaining scope

Native checks exercise immutable original information; tampering and missing-chain
rejection; stage/cost/book separation; strict maturity; resized/incomplete paths;
proper probability error; independent BRUT/NET/probability axes; favorable reward
correction; variable memory/support; and native common-book allocation/fill/HOLD
parity with exact Core restart and observation-only Cloud-adapter parity.
These are explicitly synthetic technical fixtures, not economic results.

The feature defaults off. Original historical policies and their source identities
are unchanged, and no identical past policy is replayed to label reconstructed
forecasts as originals. A future registered authentic common-book comparison must
capture both control and candidate predictions prospectively, retain all trials,
score temporal/context sensitivity, test favorable omissions and adverse acceptances
with feasible alternatives, and demonstrate incremental BRUT/NET after costs.
No authentic portfolio profit or independent confirmation is claimed by this PR.
Remaining-reward labels, long-running storage behavior and real Cloud recovery
also require their own verification. Twelve independent months remain mandatory
before economic promotion.

## Accepted native input consumed, not rerun

Run 46977272201 / archive 15658159221:
SHA-256 `18e0ba6ddcadb7f9c2465309d91de4e2912b22687e7b0d209b7c8992b0695913`;
`feedback.json` SHA-256
`0e9675a0cc8ccf73c3b0b253a6be1cb7cde638800f5f3853be5bcd1786ce8cbb`.
Both were verified. Its 16,975 distinct observer labels, nine alternative books,
4,895 complete and 853 incomplete funded episodes remain separate from this new
original-forecast lane. The 828 later exposed episodes include S0/S1 only.
