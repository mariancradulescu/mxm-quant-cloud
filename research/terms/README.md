# research/terms: historical broker tariffs and the OOS_DATED_TERMS gate

**RO (rezumat).** Termenii de contract capturați de la broker (D1, datați dec. 2026) erau proiectați tacit înapoi peste fereastra Dev 2024-10-01..2025-10-01 (`projectCurrentTariffBackward` + rescrierea datei în `Program.cs`). Acum: (1) tabelul istoric `historical_tariffs.v1.json` dă cazul central cu proveniență (pagini oficiale arhivate pe arquivo.pt, sha256); (2) tariful curent capturat este doar scenariul **STRESS_CURRENT_TARIFF**, raportat explicit; (3) orice termen capturat după fereastră poartă eticheta **OOS_DATED_TERMS**, iar proiecția fără etichetă sau fără override istoric eșuează (fail-closed). Statusurile: VERIFIED_ARCHIVED_OFFICIAL, PROXY (caz central => PROXY_CENTRAL), UNKNOWN (refuz).

## Files

| File | Role |
|---|---|
| `historical_tariffs.v1.json` | The table (data). Built ONLY by `build_historical_tariffs.py`; CI checks it byte-for-byte (`--check`). |
| `historical_tariffs.schema.v1.json` | JSON Schema (draft 2020-12). The reference loader enforces the same rules plus interval invariants. |
| `MANIFEST.json` | sha256 of table, schema and parity grid. The loader refuses a table whose sha256 differs. |
| `fixtures/parity_grid.json` | symbol x timestamp x component grid with expected status, entry id, central/stress values or refusal code. Both parsers (this Python reference and CTRADER's C#) must reproduce it exactly. |
| `archive_verification.v1.json` | Receipt of the 2026-12-31 re-fetch of the archived official pages (byte-identical to the D14 custody copies). |
| `historical_tariffs.py` | Reference loader + OOS_DATED_TERMS gate. |
| `oos_dated_terms_inventory.v1.csv` | Inventory: every symbol x field that used the backward projection, with central-vs-current impact in bps (or NECOLECTAT + reason). |

## Data contract (binding, agreed with CTRADER)

* Every number is an exact decimal string (`"0.02"`, `"1727740800000"`): no JSON numbers, no floats, no exponent. The loader rejects bare numbers.
* Intervals are `[effectiveFromUtcMs, effectiveToUtcMs)` in UTC ms; `effectiveToUtcMs = null` = open-ended. Per (symbol, component) the intervals tile `[0, +inf)` with no gap and no overlap; missing stretches are explicit `UNKNOWN` entries. Lookup `(symbol, open_ms, component)` returns exactly one entry.
* Components: `COMMISSION`, `FINANCING`, `MARGIN`. Spread is NOT in the table (it comes from bars).
* COMMISSION block: `commissionRate`, `commissionBasis` in {PER_MILLION_NOTIONAL_USD, PER_LOT, PER_UNIT, PERCENT_NOTIONAL} exactly as the broker publishes it (no conversion), `commissionCurrency`, `lotSizeUnits`, `commissionSide` in {PER_SIDE, ROUND_TURN}, `minCommissionPerSide` = null (no minimum) or {amount, currency, basis}. Core applies `max(rate, min)`; the minimum is never folded into the rate.
* FINANCING block: `swapLong`/`swapShort` separately (null = not provided, never 0), `swapUnit`, `swapCurrency`, `tripleDay`, `cryptoWeekendRule`, `valueSource`, `rolloverLocalTime` + `rolloverTimezone` ("17:00" America/New_York = server midnight; PROXY from the current CMA1 schedule). These two fields only name the calendar source; the instants come from `fixtures/rollover_instants.json` (see below).
* `status` in {VERIFIED_ARCHIVED_OFFICIAL, PROXY, UNKNOWN} + provenance (source URL, archive URL, snapshot date, sha256). VERIFIED requires every central source to be an archived official Pepperstone page. Valued entries carry complete `central` AND `stress` blocks on the same fields.
* **Scenario use: CTRADER's Core uses `stress` for risk decisions (fail-conservative) and `central` for reporting, unless QUANT preregisters otherwise.** `stress` = the current captured broker tariff (post-window capture).

## Python API (reference)

```python
from research.terms.historical_tariffs import load_table, TermsRefused, label_capture, require_central_allowed, central_case_status
t = load_table()                                  # schema + manifest sha256 + interval invariants
r = t.lookup("XAUUSD", open_ms, component="COMMISSION", scenario="central", purpose="DEV_DECISION",
             holding="OVERNIGHT", margin_basis="RETAIL", allow_captured_terms_for_sensitivity=False,
             quant_prereg_id=None, forced_exit_ms=None, exit_margin_ms=None)
r.tariff, r.provenance, r.status, r.scenario, r.entry_id, r.labels   # (tariff, provenance, status, scenario)
central_case_status([r1, r2, ...])                # VERIFIED_CENTRAL or PROXY_CENTRAL
label_capture(observed_ms, window_end_ms, window_from_ms)            # OOS_DATED_TERMS / IN_WINDOW_DATED_TERMS / CAUSAL
require_central_allowed({sym: observed_ms}, window_from_ms, window_end_ms, historical_override=t)
```

Refusals raise `TermsRefused(code, labels)`:
* `TERMS_UNKNOWN:<entry>` (labels TERMS_UNKNOWN, OOS_DATED_TERMS) for an UNKNOWN interval;
* `TERMS_MISSING:<sym>/<component>` (labels TERMS_UNKNOWN, OOS_DATED_TERMS) for a symbol not in the table;
* `TERMS_EFFECTIVE_AFTER_DEV_USED_FOR_DEV:<entry>` when `purpose=DEV_DECISION` and `open_ms >= 1759276800000` or the entry starts at or after it;
* `OOS_DATED_TERMS_CENTRAL_WITHOUT_HISTORICAL_OVERRIDE:<syms>` from `require_central_allowed`.
There is no fallback to the current tariff anywhere.

## Null-field rule (binding, CTRADER 2026-12-31)

The captured (post-window) value IS the contamination, so it is never a default for a null field.
1. **Null margin field → refuse.** A MARGIN lookup refuses with `TERMS_UNKNOWN_NULL_FIELD:<entry>:<fields>` (label TERMS_UNKNOWN) when a field required by `margin_basis` is null: `RETAIL` needs `retailMaxLeverage`, `retailMarginPercent`; `PROFESSIONAL_TIERS` needs `professionalTiers`. ESMA retail central values are non-null, so RETAIL central lookups work wherever they exist.
2. **Null swap → refuse** (`TERMS_UNKNOWN_NULL_FIELD`) for `holding="OVERNIGHT"` (default). `holding="INTRADAY"` is judged on the **maximum possible exposure, not intent**: it needs `forced_exit_ms` (guaranteed forced exit, >= open) and `exit_margin_ms` (> 0, the gap / failed-exit margin, Held+Pending), and is accepted only if `forced_exit_ms + exit_margin_ms < rollover` (strict), where `rollover` is the first instant >= `open_ms` in `fixtures/rollover_instants.json` (so a position opened exactly at rollover is exposed). `open_ms` outside the file's interval refuses with `TERMS_UNKNOWN_ROLLOVER_OUT_OF_RANGE`; a block whose rollover source differs from the file refuses with `TERMS_UNKNOWN_ROLLOVER_SOURCE_MISMATCH`. Otherwise: `TERMS_UNKNOWN_SWAP_NULL_EXPOSURE_UNPROVEN:<entry>` (missing/invalid proof) or `TERMS_UNKNOWN_SWAP_NULL_CROSSES_ROLLOVER:<entry>:<rolloverMs>`. Accepted results carry `SWAP_NOT_REQUIRED_INTRADAY`.
3. **Opt-in exception, never default:** `allow_captured_terms_for_sensitivity=True` (default False) lets a null field be replaced by the captured value only for `purpose` SENSITIVITY or REPORTING; the result has `captured_required=(fields)` and labels PROXY + OOS_DATED_TERMS + CAPTURED_TERMS_REQUIRED. It never feeds a Dev result: with DEV_DECISION or QUALIFICATION it raises `TermsUsageError` (`CAPTURED_TERMS_FORBIDDEN_FOR_DEV_RESULT`) unless a non-blank `quant_prereg_id` is passed AND `scenario="stress"` (label QUANT_PREREG:<id>).
4. Enforced in the loader and in the Wave2Eval / custody-eval gate (`termsPurpose`, `allowCapturedTermsForSensitivity`, `quantPreregId`; CLI `--terms-purpose`, `--allow-captured-terms-for-sensitivity`, `--quant-prereg-id`).

## Rollover calendar (no runtime time zone)

ICU/tzdata is not proven on cTrader Cloud and Windows uses different zone IDs, so NO decision path (Python loader, Core, Replay, Cloud) computes a time zone at runtime. `research/terms/build_rollover_instants.py` (the only place that uses the IANA zone) writes `fixtures/rollover_instants.json`: one instant per calendar day (weekends included, conservative) at 17:00 America/New_York, UTC ms as decimal strings, from the table's first finite boundary widened to a whole year minus 1 year of margin, to `COVERAGE_END_DATE` = 2030-12-31 inclusive (`[fromUtcMs, toExclusiveUtcMs)` = `[1483228800000, 1924984800000)` = 2017-01-01T00:00Z .. 2030-12-31T22:00Z, `toExclusiveUtcMs` = last instant; 5113 instants, `instantsSha256` `b8e1b51270e6af2692e8109da95b62b421f7e56b3f4d17d471d49c9d136fc3ac`, generated with tzdata 2026f), plus `schemaVersion`, `tzdataVersion` of the generating machine, `count` and `instantsSha256` (sha256 of the ASCII ","-joined list). The file is pinned in `MANIFEST.json`; `--check` recomputes it in CI (`tzdataVersion` is informational and not compared, the instants are). Lookup: first instant >= open (binary search), else refuse.

`futureInstantsPolicy`: instants at or after `projectionFromUtcMs` (the generation date, 2026-12-31; 1462 instants) are a PROJECTION of the DST rules in the tzdata that generated them (`tzdataVersion`); they are revalidated at every renewal.

**Annual renewal (mandatory, before the guard fires):** bump `GENERATED_ON` (and `COVERAGE_END_DATE` by one year) in `build_rollover_instants.py`, run `python3 -m research.terms.build_historical_tariffs` (regenerates `rollover_instants.json`, the parity grid and the `MANIFEST.json` pin), update `ROLL_TO`/`ROLL_COUNT`/`ROLL_SHA` in `research/test_historical_tariffs.py`, diff the already-listed instants against the previous file (any change = tzdata changed a past/projected rule: report it), and open a PR.

**Coverage guard (CI, part of `build_rollover_instants --check` in verify):** remaining coverage = `toExclusiveUtcMs` - CI date (override `MXM_ROLLOVER_GUARD_NOW_MS` for tests). Under 365 days: `::warning::ROLLOVER_COVERAGE_WARN` (exit 0). Under 90 days: `ROLLOVER_COVERAGE_FAIL` (exit 2, CI red). Exactly 365 / 90 days left is still OK / WARN. Parity grid `DST_*` cases cover the US transitions (Mar/Nov) and the US/EU misaligned weeks of 2024-2025 with an OK case at R-10 min and a REFUSE case at R+10 min each, so a one-hour shift fails; `ROLLOVER_OUT_OF_RANGE_*` cover both ends.

**FUTURE (not implemented):** the preferred long-term option for null swaps is a documented derived `stress` block = the worse of the captured value and a published or archived bound, status PROXY, usable only under a QUANT preregistration.

## Note for the C# parser (CTRADER)

1. Parse with `JsonDocument`; read every number with `decimal.Parse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)` and reject `JsonValueKind.Number` anywhere.
2. Verify `sha256(file) == MANIFEST.json.files["historical_tariffs.v1.json"]` before use; refuse on mismatch.
3. Rebuild the per-(symbol, component) interval index and refuse on gap/overlap, exactly like `validate()`.
4. `Lookup(symbol, openMs, component, scenario, purpose)` mirrors the Python semantics and refusal codes; pass `fixtures/parity_grid.json` case by case (status, entryId, central, stress, refusalCode).
5. Map `commissionBasis` to Core commission types inside Core (CTRADER owns `NativeBrokerContractCosts`); this table never converts units. `PER_UNIT` US share commission (0.02 USD per share) equals Open API type 2 with `LotUnits=1`.
6. Swap/margin null fields follow the null-field rule above (refuse; captured value only via the opt-in exception). Lookup adds `purpose, holding, marginBasis, allowCapturedTermsForSensitivity, quantPreregId, forcedExitUtcMs, exitMarginMs`; read the rollover from `fixtures/rollover_instants.json` (verify `instantsSha256` and the manifest; never `TimeZoneInfo`) and match the `SWAP_NULL_*`, `DST_*` and `ROLLOVER_OUT_OF_RANGE_*` grid cases exactly (frontier: exit + margin == rollover refuses).

## MARGIN / leverage component

The broker API returns only the CURRENT dynamic leverage tiers, so any tiers captured now are OOS_DATED for Dev. Per symbol:
* `[0, 2018-08-01)` UNKNOWN (before the ESMA retail caps);
* `[2018-08-01, 2024-05-15)` PROXY: retail cap only (30:1 major FX, 20:1 minor FX / major indices / gold, 10:1 other commodities / minor indices, 5:1 shares, 2:1 crypto);
* `[2024-05-15, 2025-07-16)` PROXY: retail cap + CySEC professional tiers "Date May 2024" (4 tiers, USD notional) where the symbol is listed;
* `[2025-07-16, +inf)` PROXY: retail cap; professional tiers null (superseded by "V4 16072025", content unrecoverable).
Central = these public official values; `stress` = `CURRENT_BROKER_DYNAMIC_LEVERAGE_CAPTURE_OOS_DATED` (values null in the table: null required fields refuse; the captured tiers are usable only via the opt-in exception). All PROXY because the retail caps are archive-confirmed only at points from 2025-09-17 and the tier PDF is not archived. `accountCategory` stays UNDETERMINED (retail vs professional).

## Native evaluator gate (research/wave2eval)

`OosDatedTerms.cs`: a contract observed after the first bar is projected ONLY when the config has `"projectCurrentTariffBackward": true` AND `"termsScenario": "STRESS_CURRENT_TARIFF"`; otherwise the run fails (`OOS_DATED_TERMS_PROJECTION_UNLABELLED`, `OOS_DATED_TERMS_WITHOUT_HISTORICAL_OVERRIDE`). Projection additionally requires `termsPurpose` + `allowCapturedTermsForSensitivity: true`; DEV_DECISION / QUALIFICATION also require `quantPreregId` (scenario is then the stress block). Every projection is listed in `native_summary.json.termsDating` and surfaced by `mxm_wave2_custody_eval.py` as `report.termsDating` (native run = STRESS, central commission status from this table).

## Rebuild

```
python3 -m research.terms.build_historical_tariffs          # writes table, rollover calendar, parity grid, manifest
python3 -m research.terms.build_rollover_instants --check  # CI: rollover calendar recomputed
python3 -m research.terms.build_historical_tariffs --check  # CI: byte-identical
python3 -m unittest research.test_historical_tariffs -v
```
