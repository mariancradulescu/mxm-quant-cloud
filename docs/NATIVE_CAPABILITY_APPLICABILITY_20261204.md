# Official capabilities and demonstrated MXM applicability

This table distinguishes documented platform availability, compiled implementation,
executed research and actual Cloud qualification. It does not impose a new platform restriction.

| Capability | Class | Implemented and demonstrated | Remaining qualification |
|---|---|---|---|
| Positions, pending, History, HistoricalOrders, Transactions, linked Deals | A: documented native Cloud APIs | Read-only native acquisition adapter compiles; current account identities and synthetic source acquisition are tested | Actual Cloud access, retention/completeness and authentic restart monetary parity are not executed |
| Deal filled units vs historical order requested/filled units | A | Distinct DTOs; explicit linking and volume reconciliation; official API defines Deal.VolumeInUnits as filled volume | The returned collections do not certify a complete prefix |
| SL/TP, trailing, StopLossBreakEven, absolute/relative multiple TP, expiry, order kind/range/triggers | A | Native readback compiles and Core plan/request/acceptance/readback logic is tested | No broker submission, modification or advanced-protection monetary execution is certified |
| OnStart, OnException, RefreshData, native entity events, Bars.Reloaded/BarClosed, asynchronous history | A | Read-only acquisition/retry/invalidation paths implemented | Actual Cloud liveness and API-history coverage still require evidence |
| Native bars M1/M5/M15/M30/H1/H4/D1 | A | Existing closed-bar contract is used by the shared seven-family geometry on the 61-symbol roster | API resource usage and full-universe predictive/adaptive parity in a real Cloud instance are not measured |
| Legitimate Label/Comment and execution/order/position identifiers | A | Read-only identity reconciliation; no retry from absence; new native executed monetary statistics can use unambiguous opening-family identification | Lost unconfirmed intention and a complete old model are not inferred |
| Server pending while the engine is absent | A, with mechanism qualification open | Native fields and residual Held + Pending margin are observed; absence of an adaptive prefill veto is explicit | A Filled notification is not prefill authorization; a compatible admission/execution mechanism remains to be demonstrated |
| Historical native Trade-stop execution model, shared funding/capital and imposed engine absence | B: C# research | Existing funded engine and authentic quote/tick/protection sources are used in a new preregistered matrix | Conditional modeled fills/terms; process memory retained; not full autonomous recovery or advanced-protection qualification |
| Local-user CLI optimize, Grid/Genetic, criteria/GetFitness, numerical/discrete params, timeframes, optres/pass outputs | B | Official request format implemented and credential-free tests executed | Native optimization passes, raw report interpretation, net10 applicability of that local-user edition and actual algorithm isolation are unproven |
| SDK10.0.404 / target net10.0 / actual .NET10.0.15 proof runtime | B build evidence; C for final Cloud qualification | SDK selected with rollForward disabled; target and application runtime recorded separately; net6 baseline retained | Docker support is not used as a Cloud runtime certificate; a newer stable target needs its own official support and benefit evidence |
| Original adaptive state, non-executed opportunity outcomes, expected remaining value, lifetime floating equity peak | C: reconstructibility of the final mechanism | Unknowns remain explicit; new native sufficient statistics are defined only over matched returned executions | No fabricated risk R, lost decisions, peak reset or complete reconstruction claim |
| MarketDepth, wider indicator/session/calendar and contract mechanisms not invoked by this component | C: MXM mechanism applicability not yet demonstrated here | Existing research heritage preserved | No claim that these official capabilities are absent or incompatible |

A is documented availability for a native Cloud product, not final product qualification.
B remains research/development infrastructure. C concerns the exact MXM use and evidence;
it must not be rewritten as a general platform prohibition.

Cloud operation of these technical components uses no LocalStorage, local file, manual restoration
parameter, previous-process state, GitHub, CLI or mandatory external service. Research archives and
checkpoint tooling remain outside the operational call path. The full adaptive economic product
is not certified merely because the components compile.

The local-user optimization documentation currently specifies net8 and distinguishes its edition
from internal/cloud builds. This is preserved as an edition-specific documented condition; no
duplicate net8 CT0004 build was run, no net10 mandate was revoked and no official mechanism was altered.

Sources:
- https://help.ctrader.com/ctrader-algo/references/
- https://help.ctrader.com/ctrader-algo/references/Trading/Deals/Deal/VolumeInUnits/
- https://help.ctrader.com/ctrader-algo/references/Trading/HistoricalOrders/HistoricalOrder/FilledVolumeInUnits/
- https://help.ctrader.com/ctrader-algo/references/Trading/Positions/Position/
- https://help.ctrader.com/ctrader-algo/references/Trading/Orders/PendingOrder/
- https://help.ctrader.com/ctrader/trading/protections/
- https://help.ctrader.com/ctrader-cli/optimisation/
- https://github.com/spotware/ctrader-console-docker/releases
