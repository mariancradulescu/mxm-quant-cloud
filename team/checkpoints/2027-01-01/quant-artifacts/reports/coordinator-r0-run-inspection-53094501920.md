# COORDINATOR: R0 run inspection, run 53094501920 (second and last authorized dispatch)

Written 2027-01-01, around 08:00 Europe/Bucharest (UTC+2). Rule #0: OWNER_SUSPEND.lock was ABSENT at every check, including right before the dispatch.

Checks come from AUDITOR's final §10:
- base list: internal-audit-pr1310-c6977057.md, sha256 c4bc43f4…;
- modifications: internal-audit-pr1321-18453239.md, sha256 9a6386517efaa1f2d359362d6d29293be36a5c1375ede90a09dac0d35faa0cea;
- DIRECTOR decision 07:27: the (b) baseline is cb3ee63e.

## Verdict: §10 PASS on all items (a)–(k). No violations. Economics NEDEMONSTRAT.

## Identifiers (VERIFICAT)
- main = merge of #1321 = **cb3ee63e40c6d41f8601b1da5e8bc719d4e3e13e** at dispatch time.
  - Diff cb3ee63e..origin/main on the R0 files, research/*r0*, the d31 reference and fixture, src/Mxm.Core and the custody workflow: EMPTY (main == cb3ee63e).
- Exactly ONE dispatch: workflow `mxm-custody-evaluation-and-research.yml`, ref main.
  - Inputs: profile=r0_feasibility_aggregates, engine=clean_slate_mhtsr, window=annual_2024_2025, supplemental_dev_collection_run_ids=50680886349,50712703160,50712722422,51848628701,51803493962,51944482603,51944484691. All other inputs were left at their defaults.
- Run **53094501920**, attempt 1, head_sha cb3ee63e40c6d41f8601b1da5e8bc719d4e3e13e. Conclusion **success**.
  - Created 2027-01-01T05:27:44Z (07:27:44 UTC+2), finished 05:42:41Z (07:42:41 UTC+2).
- Jobs:
  - technical: 05:27:48–05:30:10Z (2m22s).
  - evaluate: 05:30:14–05:42:40Z (12m26s).
    - build: 44s;
    - prepare (decrypt + pins): 05:31:11–05:35:17Z (4m06s);
    - evaluate step in the isolated netns: 05:35:17–05:42:35Z (7m18s);
    - upload VALID: 1s.
- Artifact **mxm-unified-custody-evaluation**: id **18384551295**, 668,915 B (zip), digest **sha256:ed170d51846f194408d71d5cd598feaa0518b0f6656c8fddd3ea49c7b62f47c6**, expires 2027-04-01T05:27:45Z (08:27:45 Europe/Bucharest, UTC+3).
  - It is the only artifact. There is no FAILED-DIAGNOSTIC.
- File sha256:
  - r0_feasibility_aggregates.json: 1407e806526f5ab7b795300f3d2c86aa3a7df2c40bfd9c8b3080ac7194edfc6c (4,093,854 B);
  - r0_receipt.json: 881d3f4be7c91e182749edd4be46cad78fa533bfcb9e4cf88c4220bb79e446ef;
  - revision.txt: 5734083d80a0161bcfe86e42a805fb8a328923a1514d6c8edc6094ce95ee423f;
  - SHA256SUMS: 298d827ae7574f21057058b7a4ab0ceb2b1a2959867e106afa251c3fbb6bd5d0.
- The inspection ran on copies (/tmp/mc90-run-53094501920/COPY, COPY2) using the code from a sparse worktree at cb3ee63e. The original download in A/ is byte-identical to COPY.

## §10 table (VERIFICAT)
| Item | Result | Evidence |
|---|---|---|
| (a) | **PASS** | conclusion=success, attempt=1, a single dispatch. Exactly 1 artifact, mxm-unified-custody-evaluation, and 0 FAILED-DIAGNOSTIC. Files = {SHA256SUMS, r0_feasibility_aggregates.json, r0_receipt.json, revision.txt}. `sha256sum -c SHA256SUMS`: 3/3 OK. |
| (b) | **PASS** | revision.txt = provenance.code.gitHeadCommit = run head_sha = cb3ee63e40c6d41f8601b1da5e8bc719d4e3e13e. The R0, Core and workflow diff against cb3ee63e is empty. |
| (c) | **PASS** | `check-tree` on COPY2: rc 0. `validate`: MXM_R0_VALID. The receipt equals r0.receipt(doc, sha) exactly. acceptance.pass=true with **14/14** checks true, including termsPendingNeverUnknown and zeroSealedFields. Acceptance recomputed with r0.acceptance(doc) is identical. No diagnostic exists, so the :FALSE= rule does not apply. |
| (d) | **PASS** | parityStatus=IDENTICAL, parity.symbols=13. h1 Py=Cs=1f3680aa…e60a; m5 Py=Cs=5a846847…6a60; first-diff lines 0. |
| (e) | **PASS** | oos_rows_seen=0 and prefix_rows_used=0 globally; records=228 with 0 bad. 38 symbols = 13 TICKS + 25 M5_EDGE_SAMPLE. Equities: AAPL, AMD, AMZN, GOOGL, INTC, JPM, NVDA, PLTR, XOM (.US). Energy: SpotBrent, SpotCrude, NatGas. |
| (f) | **PASS** | referenceSha256 = fa2517398c55fd11aef0a7a71bb4baee95dceef07fb230c42a6b5de660ec9fab. implementation = VENDORED_CTRADER_REFERENCE_ON_CORE_PORT_BARS. set(barDivergence.symbols) == set(symbols). errors [] |
| (g) | **PASS** | JSON 4,093,854 B = 3.904 MiB (≤ 40 MiB). runtime.totalSeconds=436 ≤ 10800 (parity 321, aggregate 54, divergence 61). Evaluate job 12m26s total. |
| (h) | **PASS** | termsStatus is CAPTURED for 38/38. assetClass/factor "unknown": 0. The 13 symbols have the expected classes: AUDUSD/NZDUSD fx USD; NZDJPY fx JPY; USDCAD fx CAD; AUS200 index_asia; GER40/NAS100/UK100/US30 index_eu_us; SOLUSD/XRPUSD/ADAUSD/DOGEUSD crypto. spreadP50Bps is finite and returns.H1.nValid > 0 for 38/38. EURUSD spreadP50Bps = 0, which is finite; see the notes. |
| (i) | **PASS** | r0.sealed_hits(doc) == []. The case-insensitive grep for the 15 terms returns **0** in the JSON, receipt, revision.txt and SHA256SUMS, and **0** in the job log (`gh run view --log`, 1207 lines). No FAILED-DIAGNOSTIC exists. |
| (j) | **PASS** | 0 SUPPRESSED_LOW_N symbols (gapP99Status OK for 38/38), so the low-n sub-check is vacuous for this run. wclGapBasisPct ≥ gapFloorPct for 38/38, rule MAX_P99_CLASS_FLOOR. gapFloorPct equals the Core class floor for 38/38 (NativeContinuousRiskAllocator.cs:272-279 and :346-366): fx 2, index 2.5, crypto 5, metal/energy/equity 3. |
| (k) | **PASS** | The recursive key walk finds 0 keys matching economics, passesMinLot, volumes, swapPerNight, fracAbsRetGtKxCostRt, ddBlocaj(Core), wclMinEur, tierStatus, costThresholds, coreMarginCapped, coreCost, D32, minLot or commission. Explicit refusal was checked with a negative control on a throwaway copy: injecting `symbols.EURUSD.ddBlocajCore` and recomputing the sums gives check-tree rc 1 `MXM_R0_TREE_SEALED_FIELD:$.symbols.EURUSD.ddBlocajCore`, and check-tree deleted that copy. COPY stayed intact. D32, WCL in EUR, DD<30%, min-lot, commission cost and the Core variants are NOT produced by this run and stay NEDEMONSTRAT until the custody consumer. |

## Descriptive summary of the public aggregates (DESCRIPTIVE / CERCETAT)
**Economics: NEDEMONSTRAT.** No BRUT/NET/equity/DD/HARD21 claims are made. Cost here means spread + slippage only, with no commission, swap or margin. The window is Dev 2024-10-01 → 2025-10-01 (exclusive), and no OOS data was used.

**Coverage**
- 38 symbols: 13 from ticks, 25 from the M5 edge sample.
- gapsToFill: HK50 COVERAGE_INCOMPLETE (it remains INCLUDED).
- USDHKD has universeStatus EXCLUDED_EXOTIC_PREREG_S2.
- H1 weekly stats have 53 ISO weeks with valid>0 for 38/38 symbols.
- weeksAllHValid, meaning all horizons valid in the same week:
  - 53 for most symbols;
  - 50–52 for GER40, GER40-F, HK50, AUS200 and UK100;
  - 0 for the 9 M5-sample .US equities. The field is as emitted; the cause is not investigated (CERCETAT).

**Spread, time-weighted median in bps**
- Tightest: EURUSD 0 (p90 0.097), GBPUSD 0.154, AUDUSD 0.155, USDJPY 0.190, USDCAD 0.218.
- Widest: NatGas 13.8, SOLUSD 22.4, XRPUSD 25.5, DOGEUSD 55.1, ADAUSD 57.5.

**Movement vs cost**
- The measure is H1 median |return| ÷ (spread + slippage).
  - Canonical slippage is 0.5 bps per side.
  - Core slippage is the Core adverse-slippage model.
- Lowest, canonical: USDHKD 0.24, ADAUSD 0.87, DOGEUSD 0.93, XRPUSD 1.55, SOLUSD 1.97, NatGas 2.05.
- Lowest, Core: USDHKD 0.21, ADAUSD 0.30, DOGEUSD 0.32, XRPUSD 0.55, NatGas 0.69, SOLUSD 0.71.
- Highest, canonical: NVDA 16.2, PLTR 13.1, AMD 8.8, GOOGL 7.9, AAPL 7.5.
- This is a ratio of medians at one horizon. It is NOT an edge and NOT a cost feasibility verdict.

**Gap basis**
- 25 of 38 symbols sit at the class floor.
- 13 are above it:
  - .US equities 5.0–9.9%;
  - NatGas 8.07%, SpotCrude 4.29%, SpotBrent 3.33%;
  - NAS100 2.81%, GER40-F 2.58%.

**Correlation, H1, period ALL**
- 703/703 pairs have n ≥ 200. Median |ρ| = 0.291; 24.5% of pairs have |ρ| > 0.5.
- Top pairs:
  - GER40/GER40-F 0.998, SpotBrent/SpotCrude 0.992, NAS100/US500 0.963, US30/US500 0.923, AUDUSD/NZDUSD 0.894;
  - AMZN/NAS100 0.851, AMZN/US500 0.833, JPM/US30 0.823, NAS100/US30 0.817, NAS100/NVDA 0.813.
- Highly redundant pairs (index CFD vs future, Brent vs Crude) are a descriptive diversification caveat only.

### Per-symbol table (DESCRIPTIVE; σ = sd of H-horizon log returns in bps from records.ret.sd; cost at H1)
| Symbol | Class | Src | spreadP50 bps | spreadP90 bps | σ M15 bps | σ H1 bps | σ D1 bps | H1 nValid | H1 |r| p50 bps | p50/(spread+slip) canon | …Core | frac |r|>10bps H1 | floor % | gap max % | gap p99 % (status) | basis % (rule) | H1 weeks valid / allH | coverage / universe |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| AAPL.US | equity | TICKS | 1.94 | 4.05 | 28.2 | 53.6 | 234 | 1194 | 22 | 7.47 | 4.01 | 0.748 | 3 | 7.74 | 5.61 (OK) | 5.61 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| ADAUSD | crypto | M5_ED | 57.5 | 108 | 58.5 | 119 | 565 | 8572 | 50.9 | 0.87 | 0.3 | 0.897 | 5 | 4.48 | 4.15 (OK) | 5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| AMD.US | equity | M5_ED | 3.13 | 5.69 | 42.2 | 73.9 | 381 | 1191 | 36.4 | 8.81 | 3.88 | 0.83 | 3 | 10 | 6.8 (OK) | 6.8 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| AMZN.US | equity | M5_ED | 2.6 | 4.45 | 29.9 | 53.2 | 246 | 1193 | 25 | 6.93 | 3.43 | 0.776 | 3 | 8.67 | 6.66 (OK) | 6.66 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| AUDUSD | fx | M5_ED | 0.155 | 0.322 | 6.54 | 13 | 60.1 | 6102 | 6.05 | 5.24 | 10.9 | 0.302 | 2 | 0.877 | 0.827 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| AUS200 | index_asia | M5_ED | 2.11 | 2.24 | 9.25 | 17.8 | 91.1 | 5224 | 8.27 | 2.66 | 1.29 | 0.42 | 2.5 | 2.12 | 0.935 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 52 | COMPLETE / INCLUDED |
| BTCUSD | crypto | TICKS | 2.92 | 3.79 | 24.6 | 49.8 | 229 | 8573 | 21.1 | 5.38 | 2.46 | 0.738 | 5 | 0.964 | 0.921 (OK) | 5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| DOGEUSD | crypto | M5_ED | 55.1 | 75.9 | 57.6 | 114 | 526 | 8573 | 52.1 | 0.93 | 0.32 | 0.889 | 5 | 3.7 | 3.34 (OK) | 5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| ETHUSD | crypto | TICKS | 11 | 16.3 | 38 | 77.5 | 387 | 8573 | 34.7 | 2.88 | 1.05 | 0.836 | 5 | 3.39 | 1.87 (OK) | 5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| EURJPY | fx | TICKS | 0.581 | 0.85 | 5.86 | 11.2 | 54.2 | 6103 | 5.38 | 3.4 | 2.98 | 0.268 | 2 | 1.53 | 1.44 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| EURUSD | fx | TICKS | 0 | 0.0972 | 5.49 | 10.7 | 55 | 6105 | 4.46 | 4.46 | 11.2 | 0.213 | 2 | 1.09 | 0.836 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| GBPUSD | fx | TICKS | 0.154 | 0.314 | 4.92 | 9.75 | 46.4 | 6105 | 4.39 | 3.8 | 7.92 | 0.195 | 2 | 0.742 | 0.608 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| GER40 | index_eu_us | M5_ED | 0.632 | 1.02 | 12.2 | 25.3 | 129 | 4614 | 9.47 | 5.8 | 4.83 | 0.483 | 2.5 | 3.4 | 1.31 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 50 | COMPLETE / INCLUDED |
| GER40-F | index_eu_us | TICKS | 1.83 | 4.32 | 12.1 | 24.2 | 129 | 5569 | 8.69 | 3.07 | 1.62 | 0.45 | 2.5 | 4.23 | 2.58 (OK) | 2.58 (MAX_P99_CLASS_FLOOR) | 53 / 50 | COMPLETE / INCLUDED |
| GOOGL.US | equity | M5_ED | 2.08 | 3.75 | 28.9 | 50.8 | 234 | 1196 | 24.3 | 7.88 | 3.66 | 0.768 | 3 | 7.41 | 5.59 (OK) | 5.59 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| HK50 | index_asia | M5_ED | 2.19 | 2.69 | 19.3 | 33.6 | 136 | 3619 | 13.3 | 4.17 | 2.04 | 0.599 | 2.5 | 7.21 | 1.93 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 50 | INCOMPLETE / INCLUDED |
| INTC.US | equity | M5_ED | 4.64 | 5.24 | 50.7 | 89.2 | 442 | 1193 | 39.2 | 6.95 | 2.86 | 0.858 | 3 | 25.8 | 8.78 (OK) | 8.78 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| JPM.US | equity | M5_ED | 4.91 | 10.5 | 25.6 | 42.3 | 206 | 1191 | 19.2 | 3.25 | 1.28 | 0.734 | 3 | 6.23 | 5.02 (OK) | 5.02 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| JPN225-F | index_asia | M5_ED | 4.27 | 6.96 | 14.8 | 29.7 | 138 | 5770 | 12.2 | 2.31 | 0.97 | 0.575 | 2.5 | 2.02 | 1.82 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| NAS100 | index_eu_us | M5_ED | 0.621 | 0.739 | 14.9 | 29.2 | 161 | 5775 | 8.87 | 5.47 | 4.83 | 0.454 | 2.5 | 3.26 | 2.81 (OK) | 2.81 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| NVDA.US | equity | M5_ED | 1.01 | 2.11 | 44.2 | 76 | 324 | 1191 | 32.5 | 16.1 | 13.3 | 0.819 | 3 | 12.4 | 6.49 (OK) | 6.49 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| NZDJPY | fx | M5_ED | 1.25 | 1.82 | 7.12 | 13.9 | 66.7 | 6101 | 6.49 | 2.89 | 1.72 | 0.329 | 2 | 1.26 | 1.17 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| NZDUSD | fx | M5_ED | 0.352 | 0.54 | 6.46 | 12.8 | 62.1 | 6102 | 6.21 | 4.59 | 6.02 | 0.311 | 2 | 0.84 | 0.749 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| NatGas | energy | M5_ED | 13.8 | 17.9 | 35.9 | 72.9 | 347 | 5792 | 30.4 | 2.05 | 0.69 | 0.8 | 3 | 8.14 | 8.07 (OK) | 8.07 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| PLTR.US | equity | M5_ED | 2.73 | 5.21 | 62.9 | 105 | 391 | 1194 | 49 | 13.1 | 5.49 | 0.871 | 3 | 20.4 | 9.88 (OK) | 9.88 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| SOLUSD | crypto | M5_ED | 22.4 | 26.9 | 46.7 | 94.5 | 445 | 8572 | 46.2 | 1.97 | 0.71 | 0.885 | 5 | 3.65 | 2.44 (OK) | 5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| SpotBrent | energy | TICKS | 2.99 | 4.45 | 19.9 | 39.7 | 174 | 5185 | 17.1 | 4.29 | 1.99 | 0.672 | 3 | 4.22 | 3.33 (OK) | 3.33 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| SpotCrude | energy | TICKS | 3.08 | 4.53 | 21.2 | 42.6 | 189 | 5792 | 17.4 | 4.26 | 1.94 | 0.672 | 3 | 4.38 | 4.29 (OK) | 4.29 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| UK100 | index_eu_us | M5_ED | 2.03 | 2.42 | 9.23 | 18.7 | 78.8 | 4691 | 7.41 | 2.44 | 1.2 | 0.399 | 2.5 | 2.89 | 1.14 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 51 | COMPLETE / INCLUDED |
| US30 | index_eu_us | M5_ED | 0.613 | 0.806 | 11.2 | 21.6 | 116 | 5772 | 6.28 | 3.89 | 3.46 | 0.34 | 2.5 | 2.63 | 1.76 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| US500 | index_eu_us | TICKS | 0.681 | 0.845 | 12.3 | 23.6 | 129 | 5772 | 6.76 | 4.02 | 3.35 | 0.36 | 2.5 | 3.19 | 2.29 (OK) | 2.5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| USDCAD | fx | M5_ED | 0.218 | 0.358 | 4.09 | 8.03 | 35.9 | 6101 | 3.48 | 2.85 | 5.34 | 0.127 | 2 | 1.35 | 0.859 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| USDHKD | fx | M5_ED | 0.603 | 0.631 | 0.583 | 1.16 | 5.55 | 6099 | 0.385 | 0.24 | 0.21 | 0.00082 | 2 | 0.0299 | 0.0256 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / EXCLUDED_EXOTIC_PREREG_S2 |
| USDJPY | fx | TICKS | 0.19 | 0.338 | 6.37 | 12.7 | 67.7 | 6102 | 6.21 | 5.22 | 10.5 | 0.307 | 2 | 0.92 | 0.755 (OK) | 2 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| XAGUSD | metal | TICKS | 5.52 | 6.63 | 17.3 | 34.5 | 151 | 5793 | 16 | 2.45 | 0.97 | 0.658 | 3 | 1.87 | 1.69 (OK) | 3 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| XAUUSD | metal | TICKS | 0.576 | 0.807 | 10.3 | 21 | 100 | 5794 | 9.8 | 6.22 | 5.82 | 0.494 | 3 | 1.06 | 0.87 (OK) | 3 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |
| XOM.US | equity | M5_ED | 2.73 | 5.07 | 23.4 | 40.2 | 146 | 1193 | 20.9 | 5.59 | 2.56 | 0.719 | 3 | 3.69 | 2.6 (OK) | 3 (MAX_P99_CLASS_FLOOR) | 53 / 0 | COMPLETE / INCLUDED |
| XRPUSD | crypto | M5_ED | 25.5 | 47.6 | 55.1 | 109 | 498 | 8574 | 41.1 | 1.55 | 0.55 | 0.863 | 5 | 6.38 | 4.22 (OK) | 5 (MAX_P99_CLASS_FLOOR) | 53 / 53 | COMPLETE / INCLUDED |

## Notes (CERCETAT)
- EURUSD spreadP50Bps = 0 is a real property of the time-weighted median of raw Razor ticks (p90 0.097 bps). It is not a missing value. Any cost frontier for EURUSD is therefore driven by slippage plus commission, and commission is NEDEMONSTRAT here.
- The low-n gap rule of (j) was not exercised in this run, because no symbol is low-n.
- Open AUDITOR reservations (m-A1, m-B, m-C, and m-2 of #1321) are unchanged by this run. m-2 is now moot in practice because 14/14 checks passed on real data.

## Actions NOT taken
No re-run, no third dispatch, no merge, no repo change.
