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
from decimal import Decimal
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
    out["S8"] = {"kind": "ARCHIVED_OFFICIAL_PAGE", "sourceUrl": "https://pepperstone.com/en-eu/markets/cryptocurrencies/", "archive": "arquivo.pt",
                 "archiveUrl": "https://arquivo.pt/wayback/20250917033552id_/https://pepperstone.com/en-eu/markets/cryptocurrencies/",
                 "snapshotUtc": "2025-09-17T03:35:52Z", "snapshotUtcMs": S(ms("2025-09-17T03:35:52Z")), "localFile": D14 + "arq_crypto_20250917033552.html",
                 "sha256": "380fb8de38a653d17546c188dc7293aebf865dd24880f0c16424b8c00b1f87de", "refetchedUtc": "2026-12-31", "refetchByteIdentical": True}
    out["MARGINREQ_20250917"] = {"kind": "ARCHIVED_OFFICIAL_PAGE_REFETCH_FAILED", "sourceUrl": "https://pepperstone.com/en-eu/ (margin requirements page, D14 custody)",
                 "archive": "arquivo.pt", "archiveUrl": None, "snapshotUtc": "2025-09-17T02:52:44Z", "snapshotUtcMs": S(ms("2025-09-17T02:52:44Z")),
                 "localFile": D14 + "arq_marginreq_20250917025244.html",
                 "sha256": "59ddafb8efb3b6ced4cd6629c4ed8cd06b67efeffba7e84aaab865d8fae33a12", "refetchedUtc": "2026-12-31", "refetchByteIdentical": False,
                 "note": "D14 arquivo copy; 2026-12-31 re-fetch under the guessed URL returned HTTP 404, so not re-verified"}
    out["S13"] = {"kind": "OFFICIAL_PDF_NOT_ARCHIVE_VERIFIED", "sourceUrl": "https://eu-assets.contentstack.com/v3/assets/bltaec35894448c7261/bltb4da99ac24ae52dd/Tiered%20Margins%20CySEC_Final.pdf",
                  "archive": None, "archiveUrl": None, "snapshotUtc": None, "snapshotUtcMs": None,
                  "localFile": D14 + "cur_legal_Tiered_Margins_CySEC_Final.pdf",
                  "sha256": "580b28bb26a5a3e3e2efbdca6254a5dc4d9bf977868b045a7e39fdd1410f8922", "refetchedUtc": None, "refetchByteIdentical": None,
                  "note": "'Date May 2024', 'applicable from 15th May 2024'; linked from archived legal pages 2024-08-31 and 2025-09-17; arquivo CDX has no copy of the PDF"}
    out["CAP_DYNLEV"] = {"kind": "CURRENT_BROKER_CAPTURE_PUBLIC_RECEIPT_POST_WINDOW", "sourceUrl": "broker Open API ProtoOAGetDynamicLeverageByIDReq (current tiers only)",
                  "archive": None, "archiveUrl": None, "snapshotUtc": None, "snapshotUtcMs": None, "localFile": "sealed broker capture (not in this table)",
                  "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "refetchedUtc": None, "refetchByteIdentical": None,
                  "note": "Current dynamic leverage tiers are OOS_DATED for Dev; usable only as the stress scenario with PROXY + OOS_DATED_TERMS labels. No public sha: placeholder zeros."}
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
ESMA_FROM_MS = ms("2018-08-01T00:00:00Z")     # ESMA retail CFD leverage caps (product intervention, then CySEC national measure)
TIERS_FROM_MS = ms("2024-05-15T00:00:00Z")    # S13: "applicable from 15th May 2024"
TIERS_TO_MS = ms("2025-07-16T00:00:00Z")      # superseded by "Tiered Margins CySEC Horizontal V4 16072025" (content unrecoverable)
_FX4 = [("0", "40000000", "0.20"), ("40000000", "60000000", "0.50"), ("60000000", "200000000", "3.00"), ("200000000", None, "6.00")]
_IDX = [("0", "5000000", "0.25"), ("5000000", "15000000", "0.50"), ("15000000", "30000000", "3.00"), ("30000000", None, "6.00")]
PRO_TIERS_MAY2024 = {  # S13 (Pepperstone EU Ltd, CySEC licence 388/20, "Date May 2024"), Tier 1..4, USD notional, margin %
    "EURUSD": _FX4, "GBPUSD": _FX4, "USDJPY": _FX4, "EURJPY": _FX4,
    "XAUUSD": [("0", "5000000", "0.20"), ("5000000", "20000000", "1.00"), ("20000000", "40000000", "3.00"), ("40000000", None, "6.00")],
    "XAGUSD": [("0", "2000000", "0.70"), ("2000000", "6000000", "1.50"), ("6000000", "12000000", "3.00"), ("12000000", None, "8.00")],
    "HK50": [("0", "2000000", "0.70"), ("2000000", "5000000", "1.00"), ("5000000", "10000000", "2.50"), ("10000000", None, "8.00")],
    "US500": _IDX,
    "BTCUSD": [("0", "1000000", "10"), ("1000000", "2000000", "20"), ("2000000", "4000000", "50"), ("4000000", None, "75")],
    "ETHUSD": [("0", "500000", "1"), ("500000", "1000000", "5"), ("1000000", "2000000", "10"), ("2000000", None, "20")],
    "SpotCrude": [("0", "3000000", "0.70"), ("3000000", "7000000", "2.50"), ("7000000", "15000000", "5.00"), ("15000000", None, "10.00")],
    "SpotBrent": [("0", "3000000", "1.00"), ("3000000", "7000000", "2.50"), ("7000000", "15000000", "5.00"), ("15000000", None, "10.00")],
    "NatGas": [("0", "3000000", "1.00"), ("3000000", "5000000", "2.50"), ("5000000", "10000000", "5.00"), ("10000000", None, "10.00")],
}
RETAIL_CONFIRMATIONS = ["MARGINREQ_20250917: 'In our CySEC jurisdiction, we offer leverage of up to 30:1 for retail clients' (FX)",
                        "S8 2025-09-17: crypto 'leverage of up to 2:1'",
                        "S5 2025-12-21: table 'Major currency pairs 30:1; Major indices, minor currency pairs, gold 20:1; Commodities (excluding gold), minor indices 10:1; Shares 5:1; Cryptocurrencies 2:1' (page text says 'under our FCA licence' although the URL is en-eu)"]


def financing(g, source):
    unit, ccy, triple, weekend = SWAP_RULES[g]
    return {"swapLong": None, "swapShort": None, "swapUnit": unit, "swapCurrency": ccy, "tripleDay": triple,
            "cryptoWeekendRule": weekend, "valueSource": source,
            "rolloverLocalTime": "17:00", "rolloverTimezone": "America/New_York"}  # 17:00 New York (= server midnight); CMA1 swapTimeUtc 22:00 in winter


def financing_entries():
    out = []
    for g, syms in UNIVERSE.items():
        out.append({"id": "FINANCING/%s/0" % g, "component": "FINANCING", "group": g, "symbols": syms,
                    "effectiveFromUtcMs": "0", "effectiveToUtcMs": None, "status": "PROXY",
                    "provenance": {"centralSourceIds": ["S11"], "stressSourceIds": ["S11"],
                                   "note": "Pepperstone publishes only the swap FORMULA (Cost & Charges); per-instrument daily rates for 2024-2025 are NOT published. swapLong/swapShort are null: the loader REFUSES (TERMS_UNKNOWN) any OVERNIGHT-holding lookup; INTRADAY-only decisions do not need swap; the captured rate is usable only via the opt-in allowCapturedTermsForSensitivity for SENSITIVITY / REPORTING (or a QUANT prereg on the stress block). Triple-day / weekend rules are from Cost & Charges (not archive-verified)."},
                    "central": financing(g, "NOT_PUBLISHED_HISTORICALLY"), "stress": financing(g, "CURRENT_BROKER_CAPTURE_OOS_DATED"),
                    "informational": None})
    return out


def margin_block(lev, tiers, source):
    return {"retailMaxLeverage": lev, "retailMarginPercent": S((Decimal(100) / Decimal(lev)).quantize(Decimal("0.01"))) if lev else None,
            "professionalTiers": None if tiers is None else [
                {"fromNotional": a, "toNotional": b, "marginPercent": m} for a, b, m in tiers],
            "tiersNotionalCurrency": "USD", "accountCategory": "UNDETERMINED", "valueSource": source}


def margin_entries():
    """MARGIN/leverage. Central = archived/official public sources (retail caps + CySEC May 2024 professional tiers);
    stress = the CURRENT broker dynamic-leverage capture (OOS_DATED for Dev; values not in this table)."""
    out = []
    stress = margin_block(None, None, "CURRENT_BROKER_DYNAMIC_LEVERAGE_CAPTURE_OOS_DATED")
    for g, syms in UNIVERSE.items():
        for sym in syms:
            lev = LEVERAGE_MINOR.get(sym, LEVERAGE[g])
            tiers = PRO_TIERS_MAY2024.get(sym)
            out.append(unknown("MARGIN", sym, [sym], 0, ESMA_FROM_MS, "Before the ESMA retail leverage caps (2018-08-01) no source."))
            spans = [(ESMA_FROM_MS, TIERS_FROM_MS, None, "retail cap only; professional tiers before 2024-05-15 not recovered"),
                     (TIERS_FROM_MS, TIERS_TO_MS, tiers, "retail cap + CySEC professional tiers 'Date May 2024'" if tiers else
                      "retail cap; symbol absent from the May 2024 professional tier table"),
                     (TIERS_TO_MS, None, None, "retail cap; professional tiers superseded by V4 16072025 whose content is unrecoverable (asset overwritten, served file is Version 06/2026)")]
            for frm, to, tt, why in spans:
                out.append({"id": "MARGIN/%s/%d" % (sym, frm), "component": "MARGIN", "group": g, "symbols": [sym],
                            "effectiveFromUtcMs": S(frm), "effectiveToUtcMs": S(to), "status": "PROXY",
                            "provenance": {"centralSourceIds": ["S14_S16", "MARGINREQ_20250917", "S8", "S5"] + (["S13"] if tt else []),
                                           "stressSourceIds": ["CAP_DYNLEV"],
                                           "archivePointConfirmations": RETAIL_CONFIRMATIONS,
                                           "note": "PROXY: retail caps are point-confirmed on archived official pages only from 2025-09-17 (none before the Dev start); the KIDs (2023) and the tier PDF (S13) are official but not archive-verified; MXM account category (retail/professional) undetermined. " + why},
                            "central": margin_block(lev, tt, "PUBLIC_OFFICIAL_SOURCES"), "stress": dict(stress), "informational": None})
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
    # (symbol, open_ms, component[, purpose]) -- boundaries, every status, every group, refusals; expanded to central/stress rows
    ("EURUSD", DEV_FROM_MS, "COMMISSION"), ("EURUSD", DEV_END_MS - 1, "COMMISSION"), ("GBPUSD", 1735689600000, "COMMISSION"),
    ("XAUUSD", DEV_FROM_MS, "COMMISSION"), ("XAUUSD", 1745000000000, "COMMISSION"), ("XAGUSD", 1745000000000, "COMMISSION"),
    ("US500", 1740000000000, "COMMISSION"), ("BTCUSD", 1740000000000, "COMMISSION"), ("AAPL.US", 1740000000000, "COMMISSION"),
    ("NatGas", 1740000000000, "COMMISSION"), ("XAUUSD", S1_MS, "COMMISSION"), ("XAUUSD", S1_MS - 1, "COMMISSION"),
    ("XAUUSD", S5_MS - 1, "COMMISSION", "REPORTING"), ("XAUUSD", S5_MS, "COMMISSION", "REPORTING"), ("EURUSD", 0, "COMMISSION"),
    ("UNLISTED.SYM", DEV_FROM_MS, "COMMISSION"), ("EURUSD", DEV_FROM_MS, "FINANCING"), ("BTCUSD", DEV_FROM_MS, "FINANCING"),
    ("EURUSD", DEV_FROM_MS, "MARGIN"), ("USDHKD", DEV_FROM_MS, "MARGIN"), ("HK50", DEV_FROM_MS, "MARGIN"),
    ("BTCUSD", TIERS_TO_MS - 1, "MARGIN"), ("BTCUSD", TIERS_TO_MS, "MARGIN"), ("AAPL.US", DEV_FROM_MS, "MARGIN"),
    ("EURUSD", TIERS_FROM_MS - 1, "MARGIN"), ("EURUSD", ESMA_FROM_MS - 1, "MARGIN", "REPORTING"),
    ("EURUSD", DEV_END_MS, "COMMISSION", "REPORTING"), ("EURUSD", DEV_END_MS, "COMMISSION"),
]
PREREG = "QPR-TEST-0001"
ROLL = 1727816400000  # 2024-10-01T21:00:00Z = 17:00 America/New_York (EDT): EURUSD rollover inside Dev
BEHAVIOUR_CASES = [
    # id, symbol, open_ms, component, scenario, purpose, holding, marginBasis, allowCaptured, quantPreregId[, forcedExitMs, exitMarginMs]
    ("NULL_TIERS_REFUSE", "BTCUSD", 1755000000000, "MARGIN", "central", "DEV_DECISION", "OVERNIGHT", "PROFESSIONAL_TIERS", False, None),
    ("NULL_TIERS_STRESS_REFUSE", "EURUSD", DEV_FROM_MS, "MARGIN", "stress", "DEV_DECISION", "OVERNIGHT", "RETAIL", False, None),
    ("TIERS_PRESENT_OK", "BTCUSD", 1745000000000, "MARGIN", "central", "DEV_DECISION", "OVERNIGHT", "PROFESSIONAL_TIERS", False, None),
    ("RETAIL_CENTRAL_OK", "EURUSD", DEV_FROM_MS, "MARGIN", "central", "DEV_DECISION", "OVERNIGHT", "RETAIL", False, None),
    ("NULL_SWAP_OVERNIGHT_REFUSE", "EURUSD", DEV_FROM_MS, "FINANCING", "central", "DEV_DECISION", "OVERNIGHT", "RETAIL", False, None),
    ("NULL_SWAP_INTRADAY_OK", "EURUSD", DEV_FROM_MS, "FINANCING", "central", "DEV_DECISION", "INTRADAY", "RETAIL", False, None,
     DEV_FROM_MS + 3600000, 1800000),
    # exposure frontier (rollover 2024-10-01T21:00:00Z = 17:00 New York): maximum possible exposure, not intent
    ("SWAP_NULL_FRONTIER_CROSSES_ROLLOVER_REFUSE", "EURUSD", ROLL - 600000, "FINANCING", "central", "DEV_DECISION", "INTRADAY", "RETAIL",
     False, None, ROLL - 300000, 600000),
    ("SWAP_NULL_EXIT_PLUS_MARGIN_BEFORE_ROLLOVER_OK", "EURUSD", ROLL - 10800000, "FINANCING", "central", "DEV_DECISION", "INTRADAY",
     "RETAIL", False, None, ROLL - 1800000, 900000),
    ("SWAP_NULL_EXIT_PLUS_MARGIN_AT_ROLLOVER_REFUSE", "EURUSD", ROLL - 10800000, "FINANCING", "central", "DEV_DECISION", "INTRADAY",
     "RETAIL", False, None, ROLL - 900000, 900000),
    ("SWAP_NULL_INTRADAY_WITHOUT_EXIT_PROOF_REFUSE", "EURUSD", DEV_FROM_MS, "FINANCING", "central", "DEV_DECISION", "INTRADAY",
     "RETAIL", False, None, None, None),
    ("SWAP_NULL_INTRADAY_ZERO_MARGIN_REFUSE", "EURUSD", ROLL - 10800000, "FINANCING", "central", "DEV_DECISION", "INTRADAY",
     "RETAIL", False, None, ROLL - 1800000, 0),
    ("SWAP_NULL_OPEN_AT_ROLLOVER_REFUSE", "EURUSD", ROLL, "FINANCING", "central", "DEV_DECISION", "INTRADAY", "RETAIL", False, None,
     ROLL + 60000, 60000),
    ("NO_OPTIN_SENSITIVITY_REFUSE", "EURUSD", DEV_FROM_MS, "FINANCING", "stress", "SENSITIVITY", "OVERNIGHT", "RETAIL", False, None),
    ("OPTIN_SENSITIVITY_PROXY_OOS", "EURUSD", DEV_FROM_MS, "FINANCING", "stress", "SENSITIVITY", "OVERNIGHT", "RETAIL", True, None),
    ("OPTIN_REPORTING_MARGIN_PROXY_OOS", "XAUUSD", DEV_FROM_MS, "MARGIN", "stress", "REPORTING", "OVERNIGHT", "RETAIL", True, None),
    ("OPTIN_DEV_DECISION_ERROR", "EURUSD", DEV_FROM_MS, "FINANCING", "stress", "DEV_DECISION", "OVERNIGHT", "RETAIL", True, None),
    ("OPTIN_QUALIFICATION_ERROR", "XAUUSD", DEV_FROM_MS, "MARGIN", "stress", "QUALIFICATION", "OVERNIGHT", "RETAIL", True, None),
    ("OPTIN_DEV_PREREG_STRESS_OK", "EURUSD", DEV_FROM_MS, "FINANCING", "stress", "DEV_DECISION", "OVERNIGHT", "RETAIL", True, PREREG),
    ("OPTIN_DEV_PREREG_CENTRAL_ERROR", "EURUSD", DEV_FROM_MS, "FINANCING", "central", "DEV_DECISION", "OVERNIGHT", "RETAIL", True, PREREG),
]


# DST frontier days 2024-2025 (expected rollover hour in UTC is an independent oracle, asserted against the calendar file).
# US: 2024-03-10 / 2024-11-03 / 2025-03-09 / 2025-11-02; EU: 2024-03-31 / 2024-10-27 / 2025-03-30 / 2025-10-26.
# US/EU misaligned weeks (NY already/still on EDT while Europe is not): *_US_SPRING_AFTER, *_EU_SPRING_BEFORE,
# *_EU_FALL_AFTER, *_US_FALL_BEFORE.
DST_DAYS = [
    ("2024-03-08", "US_SPRING_BEFORE", 22), ("2024-03-11", "US_SPRING_AFTER", 21),
    ("2024-03-29", "EU_SPRING_BEFORE", 21), ("2024-04-01", "EU_SPRING_AFTER", 21),
    ("2024-10-25", "EU_FALL_BEFORE", 21), ("2024-10-28", "EU_FALL_AFTER", 21),
    ("2024-11-01", "US_FALL_BEFORE", 21), ("2024-11-04", "US_FALL_AFTER", 22),
    ("2025-03-07", "US_SPRING_BEFORE", 22), ("2025-03-10", "US_SPRING_AFTER", 21),
    ("2025-03-28", "EU_SPRING_BEFORE", 21), ("2025-03-31", "EU_SPRING_AFTER", 21),
    ("2025-10-24", "EU_FALL_BEFORE", 21), ("2025-10-27", "EU_FALL_AFTER", 21),
    ("2025-10-31", "US_FALL_BEFORE", 21), ("2025-11-03", "US_FALL_AFTER", 22),
    # coverage extension past the generation date (projection under the generating tzdata): US DST starts 2027-03-14
    ("2027-03-12", "US_SPRING_BEFORE", 22), ("2027-03-15", "US_SPRING_AFTER", 21),
]
HOUR_MS = 3600000


def dst_rollover_ms(day, hour_utc):
    return ms(day + "T%02d:00:00Z" % hour_utc)


def dst_cases(cal):
    """Per DST day: OK (exit + margin = R - 10 min) and REFUSE (exit + margin = R + 10 min); a 1 h shift flips one of them."""
    out = []
    for day, tag, hour in DST_DAYS:
        r = dst_rollover_ms(day, hour)
        if r not in cal.instants:
            raise SystemExit("DST_ORACLE_MISMATCH:%s:%d" % (day, r))
        cid = "DST_%s_%s" % (day.replace("-", ""), tag)
        out.append((cid + "_OK", "EURUSD", r - 3 * HOUR_MS, "FINANCING", "central", "REPORTING", "INTRADAY", "RETAIL", False, None,
                    r - 2400000, 1800000))
        out.append((cid + "_REFUSE", "EURUSD", r - 3 * HOUR_MS, "FINANCING", "central", "REPORTING", "INTRADAY", "RETAIL", False, None,
                    r - 1200000, 1800000))
    out.append(("ROLLOVER_OUT_OF_RANGE_BEFORE_REFUSE", "EURUSD", cal.from_ms - HOUR_MS, "FINANCING", "central", "REPORTING", "INTRADAY",
                "RETAIL", False, None, cal.from_ms - HOUR_MS + 60000, 60000))
    out.append(("ROLLOVER_OUT_OF_RANGE_AFTER_REFUSE", "EURUSD", cal.to_ms, "FINANCING", "central", "REPORTING", "INTRADAY",
                "RETAIL", False, None, cal.to_ms + 60000, 60000))
    return out


def _grid_row(t, cid, sym, at, comp, scenario, purpose, holding="OVERNIGHT", basis="RETAIL", allow=False, prereg=None,
              forced_exit=None, margin=None):
    from research.terms.historical_tariffs import TermsRefused, TermsUsageError
    row = {"id": cid, "symbol": sym, "openUtcMs": S(at), "component": comp, "scenario": scenario, "purpose": purpose,
           "holding": holding, "marginBasis": basis, "allowCapturedTermsForSensitivity": allow, "quantPreregId": prereg,
           "forcedExitUtcMs": S(forced_exit), "exitMarginMs": S(margin)}
    try:
        r = t.lookup(sym, at, comp, scenario, purpose, holding, basis, allow, prereg, forced_exit, margin)
        row.update({"expect": "OK", "status": r.status, "entryId": r.entry_id, "tariff": r.tariff, "labels": list(r.labels),
                    "capturedRequired": list(r.captured_required)})
    except TermsUsageError as ex:
        row.update({"expect": "ERROR", "refusalCode": ex.code, "labels": list(ex.labels)})
    except TermsRefused as ex:
        row.update({"expect": "REFUSED", "refusalCode": ex.code, "labels": list(ex.labels)})
    return row


def build_grid():
    from research.terms.historical_tariffs import TariffTable
    t = TariffTable(json.loads(TABLE.read_text(encoding="utf-8")))
    rows = []
    for n, case in enumerate(GRID_CASES, 1):
        sym, at, comp = case[:3]
        purpose = case[3] if len(case) > 3 else "DEV_DECISION"
        for sc in ("central", "stress"):
            rows.append(_grid_row(t, "G%02d-%s" % (n, sc[0].upper()), sym, at, comp, sc, purpose))
    for case in BEHAVIOUR_CASES + dst_cases(t._roll):
        rows.append(_grid_row(t, *case))
    return {"schemaVersion": "mxm.terms.parity-grid.v2", "table": TABLE.name, "rolloverCalendar": "fixtures/rollover_instants.json",
            "lookupSignature": "lookup(symbol, openUtcMs, component, scenario, purpose, holding, marginBasis, allowCapturedTermsForSensitivity, quantPreregId, forcedExitUtcMs, exitMarginMs)",
            "cases": rows}


def main(argv):
    check = "--check" in argv
    table_text = dumps(build())
    if check:
        if TABLE.read_text(encoding="utf-8") != table_text:
            print("HISTORICAL_TARIFFS_BUILD_DRIFT:table")
            return 1
    else:
        TABLE.write_text(table_text, encoding="utf-8")
    from research.terms import build_rollover_instants as R
    if check:
        drift = R.check()
        if drift:
            print("HISTORICAL_TARIFFS_BUILD_DRIFT:rollover:" + ",".join(drift))
            return 1
    else:
        R.OUT.parent.mkdir(parents=True, exist_ok=True)
        R.OUT.write_text(R.dumps(R.build()), encoding="utf-8")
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
        "fixtures/parity_grid.json": sha256_bytes(GRID.read_bytes()),
        "fixtures/rollover_instants.json": sha256_bytes((HERE / "fixtures" / "rollover_instants.json").read_bytes())}}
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
