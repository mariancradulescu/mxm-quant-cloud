# Official native acquisition and operational build boundary — 4 December 2026

This adds an explicit MxmOperationalRecovery=true .NET10 build profile to the same Mxm.Cloud project. One MxmCloud Robot and one .algo; no instance start or trade permission. The existing net6/default research adapter and all checkpoint mechanisms remain preserved. The operational candidate structurally excludes the four legacy MxmCloud partials and research parity adapters. It has no restoration parameters or LocalStorage/file/checkpoint/network dependency. This is a recovery component profile, not a fully migrated or qualified economic product.

The same Core acquisition interface obtains two fresh source reads with an official RefreshData between them. The real cTrader adapter reads Account, Positions, PendingOrders, HistoricalOrders, History, Transactions and the deal graph via both Closing and ClosedBy, preserving IDs, volumes, labels, comments and protection facts. Contradictory duplicate identity is rejected; exact duplicates are removed. A missing historical FilledVolume remains unknown. Pending margin is an estimate, never a proven reservation or risk bound. Current account identities, current inventory and observed cash arithmetic are distinct from lifetime history completeness, equity peak and original intents. No request may be retried on mere absence.

OnStart, OnTimer, OnException, position/pending events and Bars.Reloaded drive reacquisition. MarketData.GetBars and LoadMoreHistoryAsync retrieve the defined 97-bar rolling observable-price estimator without fitted parameters from the old instance. Missing history is retried and does not erase current exposure monitoring. This estimator uses matured closed-price returns; it does not restore prior forecasts, reserved-risk labels, frozen research policies or remaining monetary rewards. Prior memory, model prefixes and snapshots are not inputs.

Official sources inspected on 4 December 2026:
- https://help.ctrader.com/ctrader-algo/documentation/cbots/cloud-requirements/
- https://help.ctrader.com/ctrader-algo/references/General/Algo/RefreshData/
- https://help.ctrader.com/ctrader-algo/references/Trading/Positions/Position/
- https://help.ctrader.com/ctrader-algo/references/Trading/Orders/PendingOrder/
- https://help.ctrader.com/ctrader-algo/references/Trading/HistoricalOrders/HistoricalOrder/
- https://help.ctrader.com/ctrader-algo/references/Trading/Deals/Deal/
- https://help.ctrader.com/ctrader-algo/references/Account/Transactions/Transactions/
- https://help.ctrader.com/ctrader-algo/references/MarketData/Bars/Bars/

These pages mark the used APIs Cloud-capable; actual Cloud history depth, chronology, interruption economics and the full policy remain unexecuted and uncertified. Deals is not assumed to be a global complete collection; it is traversed from officially exposed position/history roots. Enumeration and matching cash arithmetic do not attest missing offsetting events. No Account.Balance substitution for equity or inferred lifetime peak. No artificial orders or metadata storage.

GitHub tests exercise acquisition through a synthetic source, state loss, changing inventory, duplicates/conflicts, missing source and later recovery, current monetary identity and deterministic closed-price reconstruction. Their zero monetary difference refers to current observed facts, not strategy profit or missing floating trajectories. The real cTrader adapter is compiled, not invoked against a real account. Complete product recovery and economic parity remain open. No credentials, orders, activation or promotion.

.NET11 is a stable Microsoft framework according to https://learn.microsoft.com/en-us/dotnet/core/releases-and-support and https://learn.microsoft.com/en-us/lifecycle/products/microsoft-net-and-net-core . Spotware's inspected release 5.10.1 explicitly supports net6/net10; this does not establish net11 compilation/Cloud support. Net10 remains the demonstrated immediate route; no vendor controls are patched.

## Order creation identities

The Core now derives a legitimate order-creation identity from account, policy definition, full causal source identity, symbol/timeframe/clock/direction and exact units/order kind/price/protections. These inputs must themselves be reconstructible; their hash does not restore lost inputs. Broker labels correlate exposed orders, positions and opening deals. Inherited labels may also correlate later closing orders, so multiple correlated orders require action reconciliation and are not automatically duplicate requests. A missing broker effect remains unknown, never permission to repeat. The operational observer connects this reconciliation without order authority. Synthetic tests include pre-confirmation absence, witnessed complete and partial opening fills; this remains distinct from an actual Cloud/backtest execution.
