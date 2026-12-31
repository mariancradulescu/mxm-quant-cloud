#!/usr/bin/env python3
"""Deterministic builder of research/terms/historical_tariffs.v1.json (Pepperstone EU Razor, cTrader, EUR account).

The table is DATA with provenance; this script is its single source so CI can prove the committed JSON is exactly what
the declared evidence produces (research/test_historical_tariffs.py rebuilds it byte-for-byte).

Evidence policy (DIRECTOR, 2026-12-31):
  * VERIFIED_ARCHIVED_OFFICIAL only when the value was re-confirmed against an ARCHIVED official Pepperstone page
    (arquivo.pt or Wayback, URL + snapshot timestamp). Re-fetch receipt: research/terms/archive_verification.v1.json.
  * Everything else is PROXY (explicit central AND stress blocks) or UNKNOWN (lookup refuses, TERMS_UNKNOWN).
  * The current captured broker tariff (captures dated Nov-Dec 2026, i.e. AFTER the Dev window) is ONLY a STRESS
    scenario. It is never the central case of a Dev evaluation.
All numbers are exact decimal strings (CTRADER interface, binding). Intervals are [from, to) in UTC ms; to=null = open.
Usage: python3 -m research.terms.build_historical_tariffs [--check]
"""
import hashlib
import json
import sys
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
TABLE = HERE / "historical_tariffs.v1.json"
MANIFEST = HERE / "MANIFEST.json"
SCHEMA = HERE / "historical_tariffs.schema.v1.json"
GRID = HERE / "fixtures" / "parity_grid.json"
SCHEMA_VERSION = "mxm.terms.historical-tariffs.v1"

DEV_FROM_MS = 1727740800000  # 2024-10-01T00:00:00Z
DEV_END_MS = 1759276800000   # 2025-10-01T00:00:00Z (exclusive)


def ms(iso):
    return int(datetime.strptime(iso, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)


S = lambda v: None if v is None else str(v)  # noqa: E731  exact decimal / integer strings only

PRICING = "https://pepperstone.com/en-eu/ways-to-trade/pricing/"
D14 = "team/d14-sources/"  # local custody: /workspace/mxm-work/resume-2026-12-24/team/d14-sources/
ARCHIVED = [
    # id, page url, arquivo timestamp, local file, sha256 (local == re-fetched 2026-12-31, byte-identical)
    ("S1", "https://pepperstone.com/en-eu/trading/spreads-swaps-commissions/", "20231206024943", "arq_ssc_20231206024943.html",
     "bfad954786d98a5f52c4629bee905f773349b2151d1ef696d2ac6aab3a63dcc3"),
    ("S2", PRICING, "20240831034321", "arq_pricing_20240831034321.html",
     "4f920e605d6e3aac993a597fe4f6fc5f3957d9e2459a15c11453122b5b7feb41"),
    ("S3", PRICING, "20241020090157", "arq_pricing_20241020090157.html",
     "c2bb528829d11d4b2461e4405f271aa4af1ae47247ae83064406cade0aad4f1f"),
    ("S4", PRICING, "20250917031357", "arq_pricing_20250917031357.html",
     "26bd3b610986da4fcbef3222fa0b50b8e9b58fef7bb272a74b396c930f2a6a8f"),
    ("S5", PRICING, "20251221205111", "arq_pricing_20251221205111.html",
     "0dc2f26e49c0fc58cc0180c4fef3015e0eee2ed2cde7f39052e121344a49460e"),
]
S1_MS = ms("2023-12-06T02:49:43Z")
S5_MS = ms("2025-12-21T20:51:11Z")


def sources():
    out = {}
    for sid, url, ts, local, sha in ARCHIVED:
        iso = "%s-%s-%sT%s:%s:%sZ" % (ts[:4], ts[4:6], ts[6:8], ts[8:10], ts[10:12], ts[12:14])
        out[sid] = {"kind": "ARCHIVED_OFFICIAL_PAGE", "sourceUrl": url, "archive": "arquivo.pt",
                    "archiveUrl": "https://arquivo.pt/wayback/%sid_/%s" % (ts, url),
                    "snapshotUtc": iso, "snapshotUtcMs": S(ms(iso)), "localFile": D14 + local, "sha256": sha,
                    "refetchedUtc": "2026-12-31", "refetchByteIdentical": True}
    out["S6"] = {"kind": "LIVE_OFFICIAL_PAGE_NOT_ARCHIVED", "sourceUrl": PRICING, "archive": None, "archiveUrl": None,
                 "snapshotUtc": "2026-12-31T00:00:00Z", "snapshotUtcMs": S(ms("2026-12-31T00:00:00Z")),
                 "localFile": D14 + "live_ways-to-trade_pricing.html",
                 "sha256": "9882ec77de808fd1f1db10be6691baa357869d447ed5a5521af78b8d8d975481",
                 "refetchedUtc": None, "refetchByteIdentical": None}
    out["S11"] = {"kind": "OFFICIAL_PDF_NOT_ARCHIVE_VERIFIED", "sourceUrl": "https://eu-assets.contentstack.com/v3/assets/bltaec35894448c7261/blte28195566b68f02b/Pepperstone%20EU%20Limited_%20Cost%20and%20Charges",
                  "archive": None, "archiveUrl": None, "snapshotUtc": None, "snapshotUtcMs": None,
                  "localFile": D14 + "eu_Cost_and_Charges_blt_e2819_latest.pdf",
                  "sha256": "9fda0d55d4b9124ab927f649845d6c0773e4bafde51e6e7797746f64babb9fd2",
                  "refetchedUtc": None, "refetchByteIdentical": None}
    out["S14_S16"] = {"kind": "OFFICIAL_KID_PDFS_NOT_ARCHIVE_VERIFIED", "sourceUrl": "https://pepperstone.com/en-eu/legal-documents/ (KIDs linked 2024-08-31)",
                      "archive": None, "archiveUrl": None, "snapshotUtc": None, "snapshotUtcMs": None,
                      "localFile": D14 + "hist2024_KID_FX.pdf, hist2024_KID_precious_metal.pdf, hist2024_KID_stock_index.pdf, hist2024_KID_commodity.pdf",
                      "sha256": "4ac6ce3f17f66b7cdbf74b4588a82014bcf11bc68e05a0c3cca3db5f80a0f0cd",
                      "refetchedUtc": None, "refetchByteIdentical": None}
    caps = [
        ("CAP_FX", "docs/PDR1_AUTHENTIC_PUBLIC_RECEIPT_20261112.json", "13c3a9733b663662efd1e9fd239ed951e63a940dd669761a536fc9c28d956125", "2026-11-12T00:00:00Z",
         "EURUSD CommissionType=2 (USD per lot) PreciseRateWire=300000000 (scale 1e8 -> 3.00 per side) LotUnits=100000 PreciseMinimumWire=0"),
        ("CAP_XAU", "docs/SEM1_AUTHENTIC_PUBLIC_RECEIPT_20261112.json", "afe44d2c795b8d6b17f3af5d006d24ceaffeb00b3573b61e4d02ea7a48495455", "2026-11-12T00:00:00Z",
         "XAUUSD CommissionType=2 PreciseRateWire=350000000 (3.50 per side = USD 7 round turn) LotUnits=100 PreciseMinimumWire=0"),
        ("CAP_EQ", "research/fixtures/prospective_original_contract_cost_parity_20261108.json", "326dac6d65fc218ee0873c4e9f86e655d440698a8dd21594152922d991e4cc37", "2026-11-05T00:00:00Z",
         "AMD.US CommissionType=2 PreciseRateWire=2000000 (0.02 per side) LotUnits=1 PreciseMinimumWire=2000000 (0.02 USD minimum per side)"),
        ("CAP_ZERO", "docs/evidence/cpe1-funding-source-audit-14911512496.json", "a7d351f3838f88773097bf52c407fa5b10802ea68bfa17b23cd6e2d1aeb8764d", "2026-11-17T00:00:00Z",
         "US500 / XPDUSD / crypto / energy rows: CommissionType=2 PreciseRateWire=0 PreciseMinimumWire=0"),
    ]
    for cid, path, sha, iso, note in caps:
        out[cid] = {"kind": "CURRENT_BROKER_CAPTURE_PUBLIC_RECEIPT_POST_WINDOW", "sourceUrl": "repo:" + path, "archive": None,
                    "archiveUrl": None, "snapshotUtc": iso, "snapshotUtcMs": S(ms(iso)), "localFile": path, "sha256": sha,
                    "refetchedUtc": None, "refetchByteIdentical": None, "note": note}
    return out


UNIVERSE = {
    "fx": ["EURJPY", "EURUSD", "GBPUSD", "USDJPY", "USDHKD", "EURHKD"],
    "metal_gold": ["XAUUSD"], "metal_silver": ["XAGUSD"],
    "index": ["GER40-F", "US500", "HK50", "JPN225-F"],
    "crypto": ["BTCUSD", "ETHUSD"],
    "energy": ["NatGas", "SpotBrent", "SpotCrude"],
    "equity_us": ["AAPL.US", "AMD.US", "NVDA.US", "AMZN.US", "GOOGL.US", "XOM.US", "JPM.US", "PLTR.US", "INTC.US",
                  "TSLA.US", "MSFT.US", "META.US"],
}


def comm(rate, basis, ccy, lot, side, min_amt=None, min_ccy=None, min_basis=None):
    return {"commissionRate": S(rate), "commissionBasis": basis, "commissionCurrency": ccy, "lotSizeUnits": S(lot),
            "commissionSide": side,
            "minCommissionPerSide": None if min_amt is None else {"amount": S(min_amt), "currency": min_ccy, "basis": min_basis}}


ZERO = comm("0", "PER_LOT", "USD", None, "PER_SIDE")
QUOTES = {
    "FX": ["cTrader tab: 'Commission per 1 standard FX lot per side $3.00' (S1, S2, S3, S4)",
           "'cTrader commissions are charged as $6 USD round-trip ... USD $3 to open ... USD $3 to close' (S5)"],
    "NON_FX": ["'Commissions are only charged on Razor accounts when trading CFDs on Forex.' (S1, S2, S3, S4, S5)"],
    "EQ": ["Shares tab: 'US Share and ETF CFDs 0.02 USD per share No minimum commission' (S1, S2, S3, S4, S5)"],
}
VERIFIED_SNAPSHOTS = ["S1", "S2", "S3", "S4", "S5"]


def commission_entries():
    groups = [
        ("fx", "VERIFIED_ARCHIVED_OFFICIAL", comm("3.00", "PER_LOT", "USD", "100000", "PER_SIDE"),
         comm("3.00", "PER_LOT", "USD", "100000", "PER_SIDE"), ["CAP_FX"], QUOTES["FX"], None),
        ("metal_gold", "VERIFIED_ARCHIVED_OFFICIAL", ZERO, comm("3.50", "PER_LOT", "USD", "100", "PER_SIDE"), ["CAP_XAU", "S6"],
         QUOTES["NON_FX"], "XAU/USD Razor commission (USD 7 round turn on cTrader) introduced AFTER 2025-12-21 (absent on S5, present on live S6)."),
        ("metal_silver", "VERIFIED_ARCHIVED_OFFICIAL", ZERO, ZERO, ["S6"], QUOTES["NON_FX"],
         "Live S6 (2026-12-31) charges Razor commission only on FX and XAU/USD; stress keeps 0."),
        ("index", "VERIFIED_ARCHIVED_OFFICIAL", ZERO, ZERO, ["CAP_ZERO"], QUOTES["NON_FX"], None),
        ("crypto", "VERIFIED_ARCHIVED_OFFICIAL", ZERO, ZERO, ["CAP_ZERO"], QUOTES["NON_FX"], None),
        ("energy", "PROXY", ZERO, ZERO, ["CAP_ZERO"], QUOTES["NON_FX"],
         "PROXY: the archived page excludes non-FX CFDs generically, but energy is not named on any archived page or in Cost & Charges (index/metal/crypto/soft only)."),
        ("equity_us", "VERIFIED_ARCHIVED_OFFICIAL", comm("0.02", "PER_UNIT", "USD", "1", "PER_SIDE"),
         comm("0.02", "PER_LOT", "USD", "1", "PER_SIDE", "0.02", "USD", "PER_SIDE_PER_ORDER"), ["CAP_EQ"], QUOTES["EQ"],
         "Current capture adds a USD 0.02 minimum per side that the archived Dev-window tariff did NOT have ('No minimum commission')."),
    ]
    out = []
    for g, status, central, stress, stress_src, quotes, note in groups:
        syms = UNIVERSE[g]
        out.append(unknown("COMMISSION", g, syms, 0, S1_MS, "No archived official snapshot before S1 (2023-12-06) re-verified."))
        out.append({
            "id": "COMMISSION/%s/%d" % (g, S1_MS), "component": "COMMISSION", "group": g, "symbols": syms,
            "effectiveFromUtcMs": S(S1_MS), "effectiveToUtcMs": S(S5_MS), "status": status,
            "provenance": {"centralSourceIds": VERIFIED_SNAPSHOTS, "stressSourceIds": stress_src,
                           "continuityBasis": "IDENTICAL_VALUE_ON_EVERY_ARCHIVED_SNAPSHOT_S1_S2_S3_S4_S5",
                           "largestUnobservedGapDays": "332",
                           "evidenceQuotes": quotes, "note": note},
            "central": central, "stress": stress,
            "informational": {"spreadNotUsedForDecisions": True}})
        out.append(unknown("COMMISSION", g, syms, S5_MS, None,
                           "After S5 (2025-12-21) the change date of the XAU/USD commission is not located; post-Dev, never valid for a Dev decision."))
    return out


def unknown(component, g, syms, frm, to, why):
    return {"id": "%s/%s/%d" % (component, g, frm), "component": component, "group": g, "symbols": syms,
            "effectiveFromUtcMs": S(frm), "effectiveToUtcMs": S(to), "status": "UNKNOWN",
            "provenance": {"centralSourceIds": [], "stressSourceIds": [], "note": why}, "central": None, "stress": None,
            "informational": None}


SWAP_RULES = {
    "fx": ("POINTS", None, "WEDNESDAY", "NOT_APPLICABLE"), "metal_gold": ("POINTS", None, "WEDNESDAY", "NOT_APPLICABLE"),
    "metal_silver": ("POINTS", None, "WEDNESDAY", "NOT_APPLICABLE"), "index": ("POINTS", None, "FRIDAY", "NOT_APPLICABLE"),
    "crypto": ("ANNUAL_PERCENT", None, "NONE", "CHARGED_DAILY_INCLUDING_WEEKENDS"),
    "energy": ("POINTS", None, None, "NOT_APPLICABLE"), "equity_us": ("POINTS", None, None, "NOT_APPLICABLE"),
}
LEVERAGE = {"fx": "30", "metal_gold": "20", "metal_silver": "10", "index": "20", "crypto": "2", "energy": "10", "equity_us": "5"}
LEVERAGE_MINOR = {"USDHKD": "20", "EURHKD": "20", "HK50": "10"}


def financing(g):
    unit, ccy, triple, weekend = SWAP_RULES[g]
    return {"swapLong": None, "swapShort": None, "swapUnit": unit, "swapCurrency": ccy, "tripleDay": triple,
            "cryptoWeekendRule": weekend, "valueSource": "CURRENT_CAPTURE_PROJECTED_BACKWARD_LABELLED"}


def financing_entries():
    out = []
    for g, syms in UNIVERSE.items():
        block = financing(g)
        out.append({"id": "FINANCING/%s/0" % g, "component": "FINANCING", "group": g, "symbols": syms,
                    "effectiveFromUtcMs": "0", "effectiveToUtcMs": None, "status": "PROXY",
                    "provenance": {"centralSourceIds": ["S11"], "stressSourceIds": ["S11"],
                                   "note": "Pepperstone publishes only the swap FORMULA (Cost & Charges); per-instrument daily rates for 2024-2025 are NOT published. swapLong/swapShort are null = not provided by this table: a consumer that prices swaps must take the captured broker rate and carry the PROXY and OOS_DATED_TERMS labels. Triple-day / weekend rules are from Cost & Charges (not archive-verified)."},
                    "central": block, "stress": dict(block), "informational": None})
    return out


def margin_entries():
    out = []
    for g, syms in UNIVERSE.items():
        groups = {}
        for s in syms:
            groups.setdefault(LEVERAGE_MINOR.get(s, LEVERAGE[g]), []).append(s)
        for lev, ss in sorted(groups.items()):
            blk = {"retailMaxLeverage": lev, "accountCategory": "RETAIL_ASSUMED_UNVERIFIED"}
            out.append({"id": "MARGIN/%s/%s/0" % (g, lev), "component": "MARGIN", "group": g, "symbols": ss,
                        "effectiveFromUtcMs": "0", "effectiveToUtcMs": None, "status": "PROXY",
                        "provenance": {"centralSourceIds": ["S14_S16"], "stressSourceIds": ["S14_S16"],
                                       "note": "ESMA/CySEC retail caps from 2023 KIDs linked from the 2024 legal page; not re-verified against an archived page; MXM account category (retail/professional) undetermined."},
                        "central": blk, "stress": dict(blk), "informational": None})
    return out


def build():
    symbols = {s: g for g, ss in UNIVERSE.items() for s in ss}
    return {
        "schemaVersion": SCHEMA_VERSION,
        "tableVersion": "1",
        "broker": "Pepperstone EU Limited (CySEC), Razor account, cTrader, EUR deposit",
        "devWindowUtcMs": {"from": S(DEV_FROM_MS), "toExclusive": S(DEV_END_MS)},
        "intervalSemantics": "[effectiveFromUtcMs, effectiveToUtcMs) UTC ms; effectiveToUtcMs=null means open-ended",
        "statusSemantics": {
            "VERIFIED_ARCHIVED_OFFICIAL": "central re-confirmed on archived official Pepperstone pages (arquivo.pt), snapshots bracket the Dev window",
            "PROXY": "not archive-verified; central and stress both complete; any central case using it is PROXY_CENTRAL",
            "UNKNOWN": "lookup refuses (TERMS_UNKNOWN / OOS_DATED_TERMS); no fallback"},
        "scenarioSemantics": {"central": "historical tariff in force at open_ms (reporting)",
                              "stress": "current captured broker tariff (post-window capture), fail-conservative (risk decisions)"},
        "symbols": {s: symbols[s] for s in sorted(symbols)},
        "sources": sources(),
        "entries": commission_entries() + financing_entries() + margin_entries(),
    }


def dumps(obj):
    return json.dumps(obj, indent=1, ensure_ascii=True) + "\n"


def sha256_bytes(b):
    return hashlib.sha256(b).hexdigest()


GRID_CASES = [
    # (symbol, open_ms, component) -- boundaries, every status, every group, refusals
    ("EURUSD", DEV_FROM_MS, "COMMISSION"), ("EURUSD", DEV_END_MS - 1, "COMMISSION"), ("GBPUSD", 1735689600000, "COMMISSION"),
    ("XAUUSD", DEV_FROM_MS, "COMMISSION"), ("XAUUSD", 1745000000000, "COMMISSION"), ("XAGUSD", 1745000000000, "COMMISSION"),
    ("US500", 1740000000000, "COMMISSION"), ("BTCUSD", 1740000000000, "COMMISSION"), ("AAPL.US", 1740000000000, "COMMISSION"),
    ("NatGas", 1740000000000, "COMMISSION"), ("XAUUSD", S1_MS, "COMMISSION"), ("XAUUSD", S1_MS - 1, "COMMISSION"),
    ("XAUUSD", S5_MS - 1, "COMMISSION"), ("XAUUSD", S5_MS, "COMMISSION"), ("EURUSD", 0, "COMMISSION"),
    ("UNLISTED.SYM", DEV_FROM_MS, "COMMISSION"), ("EURUSD", DEV_FROM_MS, "FINANCING"), ("BTCUSD", DEV_FROM_MS, "FINANCING"),
    ("EURUSD", DEV_FROM_MS, "MARGIN"), ("USDHKD", DEV_FROM_MS, "MARGIN"), ("HK50", DEV_FROM_MS, "MARGIN"),
    ("EURUSD", DEV_END_MS, "COMMISSION", "REPORTING"), ("EURUSD", DEV_END_MS, "COMMISSION"),
]


def build_grid():
    from research.terms.historical_tariffs import TariffTable, TermsRefused
    t = TariffTable(json.loads(TABLE.read_text(encoding="utf-8")))
    rows = []
    for case in GRID_CASES:
        sym, at, comp = case[:3]
        purpose = case[3] if len(case) > 3 else "DEV_DECISION"
        row = {"symbol": sym, "openUtcMs": S(at), "component": comp, "purpose": purpose}
        try:
            c = t.lookup(sym, at, comp, "central", purpose)
            s = t.lookup(sym, at, comp, "stress", purpose)
            row.update({"expect": "OK", "status": c.status, "entryId": c.entry_id, "central": c.tariff, "stress": s.tariff,
                        "centralLabels": list(c.labels), "stressLabels": list(s.labels)})
        except TermsRefused as ex:
            row.update({"expect": "REFUSED", "refusalCode": ex.code, "labels": list(ex.labels)})
        rows.append(row)
    return {"schemaVersion": "mxm.terms.parity-grid.v1", "table": TABLE.name, "cases": rows}


def main(argv):
    check = "--check" in argv
    table_text = dumps(build())
    if check:
        if TABLE.read_text(encoding="utf-8") != table_text:
            print("HISTORICAL_TARIFFS_BUILD_DRIFT:table")
            return 1
    else:
        TABLE.write_text(table_text, encoding="utf-8")
    grid_text = dumps(build_grid())
    if check:
        if GRID.read_text(encoding="utf-8") != grid_text:
            print("HISTORICAL_TARIFFS_BUILD_DRIFT:grid")
            return 1
    else:
        GRID.parent.mkdir(parents=True, exist_ok=True)
        GRID.write_text(grid_text, encoding="utf-8")
    man = {"schemaVersion": "mxm.terms.manifest.v1", "files": {
        TABLE.name: sha256_bytes(TABLE.read_bytes()), SCHEMA.name: sha256_bytes(SCHEMA.read_bytes()),
        "fixtures/parity_grid.json": sha256_bytes(GRID.read_bytes())}}
    man_text = dumps(man)
    if check:
        ok = MANIFEST.read_text(encoding="utf-8") == man_text
        print("HISTORICAL_TARIFFS_BUILD_" + ("OK" if ok else "DRIFT:manifest"))
        return 0 if ok else 1
    MANIFEST.write_text(man_text, encoding="utf-8")
    print("HISTORICAL_TARIFFS_BUILT")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
