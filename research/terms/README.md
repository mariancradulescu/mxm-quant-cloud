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
* FINANCING block: `swapLong`/`swapShort` separately (null = not provided, never 0), `swapUnit`, `swapCurrency`, `tripleDay`, `cryptoWeekendRule`, `valueSource`.
* `status` in {VERIFIED_ARCHIVED_OFFICIAL, PROXY, UNKNOWN} + provenance (source URL, archive URL, snapshot date, sha256). VERIFIED requires every central source to be an archived official Pepperstone page. Valued entries carry complete `central` AND `stress` blocks on the same fields.
* **Scenario use: CTRADER's Core uses `stress` for risk decisions (fail-conservative) and `central` for reporting, unless QUANT preregisters otherwise.** `stress` = the current captured broker tariff (post-window capture).

## Python API (reference)

```python
from research.terms.historical_tariffs import load_table, TermsRefused, label_capture, require_central_allowed, central_case_status
t = load_table()                                  # schema + manifest sha256 + interval invariants
r = t.lookup("XAUUSD", open_ms, component="COMMISSION", scenario="central", purpose="DEV_DECISION")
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

## Note for the C# parser (CTRADER)

1. Parse with `JsonDocument`; read every number with `decimal.Parse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)` and reject `JsonValueKind.Number` anywhere.
2. Verify `sha256(file) == MANIFEST.json.files["historical_tariffs.v1.json"]` before use; refuse on mismatch.
3. Rebuild the per-(symbol, component) interval index and refuse on gap/overlap, exactly like `validate()`.
4. `Lookup(symbol, openMs, component, scenario, purpose)` mirrors the Python semantics and refusal codes; pass `fixtures/parity_grid.json` case by case (status, entryId, central, stress, refusalCode).
5. Map `commissionBasis` to Core commission types inside Core (CTRADER owns `NativeBrokerContractCosts`); this table never converts units. `PER_UNIT` US share commission (0.02 USD per share) equals Open API type 2 with `LotUnits=1`.
6. Swap fields null mean "not provided by the table": a consumer that prices swaps on Dev must take the captured rate and carry the PROXY and OOS_DATED_TERMS labels (no historical per-instrument swap rates were published).

## MARGIN / leverage component

The broker API returns only the CURRENT dynamic leverage tiers, so any tiers captured now are OOS_DATED for Dev. Per symbol:
* `[0, 2018-08-01)` UNKNOWN (before the ESMA retail caps);
* `[2018-08-01, 2024-05-15)` PROXY: retail cap only (30:1 major FX, 20:1 minor FX / major indices / gold, 10:1 other commodities / minor indices, 5:1 shares, 2:1 crypto);
* `[2024-05-15, 2025-07-16)` PROXY: retail cap + CySEC professional tiers "Date May 2024" (4 tiers, USD notional) where the symbol is listed;
* `[2025-07-16, +inf)` PROXY: retail cap; professional tiers null (superseded by "V4 16072025", content unrecoverable).
Central = these public official values; `stress` = `CURRENT_BROKER_DYNAMIC_LEVERAGE_CAPTURE_OOS_DATED` (values null in the table: the consumer takes the captured tiers and carries PROXY + OOS_DATED_TERMS). All PROXY because the retail caps are archive-confirmed only at points from 2025-09-17 and the tier PDF is not archived. `accountCategory` stays UNDETERMINED (retail vs professional).

## Native evaluator gate (research/wave2eval)

`OosDatedTerms.cs`: a contract observed after the first bar is projected ONLY when the config has `"projectCurrentTariffBackward": true` AND `"termsScenario": "STRESS_CURRENT_TARIFF"`; otherwise the run fails (`OOS_DATED_TERMS_PROJECTION_UNLABELLED`, `OOS_DATED_TERMS_WITHOUT_HISTORICAL_OVERRIDE`). Every projection is listed in `native_summary.json.termsDating` and surfaced by `mxm_wave2_custody_eval.py` as `report.termsDating` (native run = STRESS, central commission status from this table).

## Rebuild

```
python3 -m research.terms.build_historical_tariffs          # writes table, parity grid, manifest
python3 -m research.terms.build_historical_tariffs --check  # CI: byte-identical
python3 -m unittest research.test_historical_tariffs -v
```
