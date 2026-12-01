# Adaptive source selection and official platform parity — 1 December 2026

This is an experimental development extension of the existing EUR300 system. It does not change the active OWNER specification, any fixed RANGE/NORM_RISK/V33/PAV1/Ridge/INTERMARKET control, admission or position management. It uses only the original project-exposed development source, not the protected confirmation source.

## Existing RANGE evidence: W46 and concentration

The [concentration receipt](../research/range_source_geometry_concentration_20261201.json) provides the following peer-amplitude rows. The gross-minus-net column is the observed aggregate difference, not an attribution to individual commission, spread or slippage components.

| Scenario | W46 round trips | W46 gross EUR | W46 NET EUR | Gross minus NET EUR | All-period NET without best five EUR |
|---|---:|---:|---:|---:|---:|
| S0 | 38 | -0.773851 | -2.769007 | 1.995156 | 3.182522 |
| S1 | 29 | -0.689014 | -3.645319 | 2.956305 | -1.439079 |
| S2 | 28 | 0.212569 | -3.769024 | 3.981593 | -7.525376 |

W46 fails economically even with HARD21 satisfied. S0/S1 are already gross-negative; S2 is slightly gross-positive but gross-minus-NET dominates. Top five closures contribute 11.963703 / 11.682177 / 11.400651 EUR across all-period S0/S1/S2, respectively. These are sensitivity measures, never a rule for retrospectively excluding trades. The negative selection lower scores and conditional equity gaps remain binding. The aggregates do not identify the individual causal source or cost component.

## Implemented information experiment

[Registration](../research/adaptive_source_selection_1.json) pins the original exposed source and parent protocol. The new native selector compares all eight previously registered masks on the same mature chronological validation days and the same forecast horizon. A richer mask must improve paired day-balanced loss over the local control by more than one day-cluster standard error; ties prefer fewer source blocks, then lower rank. This is a conservative experimental heuristic with two calibration days, not a significance claim, a universal eligibility threshold or an economic admission rule. Fixed forecasts retain their original numerical calculation.

For each subsequent common observation, score the selected forecast, fixed local and fixed peer model on identical outcomes; report squared loss, Brier and directional price-proxy differences across predecision activity/range regimes, days, symbols and horizons. Keep the existing selection/later split. The regime compares completed H1 activity and range against their previous six bars; it does not inspect the outcome. Neither price proxy nor its improvement certifies funded monetary performance.

The dedicated workflow restores the existing authenticated source, checks its SHA-256, runs the native information-only analysis and binds its report to the registration and plan. It does not repeat funded controls, send broker requests, score protected confirmation data, activate Cloud or place orders. Only after prospective information evidence is measured can an opt-in funded alternative be designed against the same common EUR300 controls, including lifecycle and opportunity cost. No such economic comparison is claimed by this PR.

## Official platform capabilities and parity scope

Consulted official Spotware documentation: [Algo](https://help.ctrader.com/ctrader-algo/), [Algo API references](https://help.ctrader.com/ctrader-algo/references/), [Open API](https://help.ctrader.com/open-api/), [CLI](https://help.ctrader.com/ctrader-cli/), [changelog](https://help.ctrader.com/ctrader-algo/documentation/changelog/), [Cloud requirements](https://help.ctrader.com/ctrader-algo/documentation/cbots/cloud-requirements/).

- Native price context: [MarketData](https://help.ctrader.com/ctrader-algo/references/MarketData/MarketData/) supplies per-symbol bars and ticks. [Bars](https://help.ctrader.com/ctrader-algo/references/MarketData/Bars/Bars/) exposes completed-bar events and tick volumes. H1 timestamp alignment, gaps and availability must still be checked in our research/Cloud adapters.
- Monetary geometry: [Symbol](https://help.ctrader.com/ctrader-algo/references/MarketData/Symbols/Symbol/) includes volume normalization, estimated margin, commission and swap metadata. The documentation states that PipValue and TickValue are initialized once, not refreshed in real time. They must not be substituted for timestamped EUR conversion evidence. The official plugin [BacktestingSettings](https://help.ctrader.com/ctrader-algo/references/Plugin/Backtesting/BacktestingSettings/) documents automatic symbol commission and precise historical conversion. These settings are relevant to platform parity; their presence does not establish that the currently installed CLI exposes equivalent flags.
- Source completeness: [Open API symbol data](https://help.ctrader.com/open-api/symbol-data/) and [messages](https://help.ctrader.com/open-api/messages/) describe side-specific historical tick requests and hasMore. A completed response must be bound to the exact symbol, side and requested interval; a truncated packet is not complete coverage. Historical H1 context is not two-sided executable quote evidence.
- Comparison route: [native backtesting](https://help.ctrader.com/ctrader-algo/documentation/cbots/backtest-a-cbot/), [CLI cBot operations](https://help.ctrader.com/ctrader-cli/cbots/), [CLI optimization](https://help.ctrader.com/ctrader-cli/optimisation/) and [GetFitness](https://help.ctrader.com/ctrader-algo/references/General/Robot/GetFitness/) provide historical tests and grid/genetic optimization. Capture the effective build, deposit currency, date range, initial balance, symbol, timeframe, data mode, fees, spread, conversion and full per-pass reports. Compare round trips, commissions, cash, equity, execution prices and timing on comparable configurations; separate platform discrepancy from differences in data and assumptions.
- [Custom backtesting sources](https://help.ctrader.com/plugins/developers/desktop/backtesting-custom-data-sources/) allow controlled data ingestion through a desktop plugin. This is a possible exact-feed comparison route, not a Cloud runtime dependency. [Plugin MarketData](https://help.ctrader.com/ctrader-algo/references/General/Plugin/MarketData/) explicitly distinguishes plugins from CLI cBot operation. No new platform authentication or native backtest execution occurred in this development step.
- Cloud is Linux-based; the documented HTTP limitations and run-scoped LocalStorage mean that Cloud recovery must reconstruct from platform and account state, not assume persistent local storage. No Cloud run or actual recovery certification is claimed.

The permanent OWNER priorities remain active. WAIT remains an economic decision, not a declaration that all research is finished.
