"""R1 custody signal aggregates: frozen constants (spec quant-r1-custody-aggregates-job-spec.md sha256 5111a05b...).

Nothing here is read from dispatch inputs. Computation parameters are additionally read from the frozen, sha-pinned
configuration research/prereg/r1_signal_discovery_config.json and must equal the values below (spec section 3.2).
"""
from __future__ import annotations

HOUR_MS = 3_600_000
DAY_MS = 86_400_000
DEV_FROM_MS = 1_727_740_800_000    # 2024-10-01T00:00:00Z  (spec 1.1)
DEV_UNTIL_MS = 1_759_276_800_000   # 2025-10-01T00:00:00Z  (OOS boundary, exclusive; spec 2.1)
S5_FROM_MS = 1_724_716_800_000     # 2024-08-27T00:00:00Z  (spec 1.1, lookback only)
WINDOW_LABELS = ("2024-10-01", "2025-10-01")   # only calendar dates allowed in any output (spec 6.1)

PROFILE = "r1_signal_aggregates"
SCHEMA = "mxm.r1.signal-aggregates.v1"
RECEIPT_SCHEMA = "mxm.r1.signal-receipt.v1"
CONFIG_SCHEMA = "mxm.r1.signal-config.v1"
SCHEMA_VERSION = 1

# ------------------------------------------------------------------ preregistration + frozen configuration (spec 3)
PREREG_PATH = "research/prereg/quant-r1-signal-discovery-prereg.md"
PREREG_SHA256 = "698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b"
PREREG_DIR = "research/prereg"
CONFIG_PATH = "research/prereg/r1_signal_discovery_config.json"
# Pinned AFTER QUANT's docs PR commits the configuration (spec 3.2 / 11.5). Empty = not pinned = exit 10 (fail-closed).
CONFIG_SHA256 = "21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2"   # QUANT base config (docs PR)
# Amendment A1 (QUANT, approved by DIRECTOR 2026-12-31): H9 mean-reversion, disjoint window, bootstrap se + power.
PREREG_A1_PATH = "research/prereg/quant-r1-signal-discovery-prereg.A1.md"
PREREG_A1_SHA256 = "f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4"
CONFIG_A1_PATH = "research/prereg/r1_signal_discovery_config.A1.json"
CONFIG_SCHEMA_NOTE_PATH = "research/prereg/r1_signal_discovery_config.SCHEMA.md"   # QUANT schema note (#1315), registered, not a config
CONFIG_A1_SHA256 = "9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061"
QUANT_CONFIG_SCHEMA = "mxm.r1.signal-discovery-config.v1"
AMENDMENT_PREFIX = "quant-r1-"

SEED = 20261231
BOOTSTRAP_B = 5000
BH_Q = 0.10
BH_M = 54
PLACEBO_PERMUTATIONS = 200
SLIPPAGE_BPS_PER_SIDE = 0.5
SLIPPAGE_BPS_RT = 2 * SLIPPAGE_BPS_PER_SIDE
EMBARGO_H = {4: 24, 8: 24, 24: 48}
BLOCK_LEN = {4: 30, 8: 15, 24: 5}
EVAL_GRID_UTC = {4: (0, 4, 8, 12, 16, 20), 8: (0, 8, 16), 24: (21,)}
TARGET_TOLERANCE_H = 2
SIGMA_FLOOR = 1e-5
TARGET_SIGMA_FLOOR = 1e-4
MIN_SECTION = 8
MAX_MISSING_FRACTION = 0.10
JUMP_LIMIT = 0.25
Z80 = 0.8416212335729143   # one-sided 80% normal quantile (prereg 8, K4)

# thresholds (spec 6.3)
MIN_N_CELL_IC = 200
MIN_N_COST = 100
MIN_N_FOLD_SECTIONS = 20
MIN_N_TRADES = 30
RUNTIME_LIMIT_SECONDS = 180 * 60

# ------------------------------------------------------------------ fixed universe (spec 1.1)
S1_SYMBOLS = ("AAPL.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F", "SpotBrent", "SpotCrude",
              "US500", "USDJPY", "XAGUSD", "XAUUSD")
S2_SYMBOLS = ("AMD.US", "AMZN.US", "GOOGL.US", "HK50", "INTC.US", "JPM.US", "JPN225-F", "NVDA.US", "NatGas",
              "PLTR.US", "USDHKD", "XOM.US")
S3_SYMBOLS = ("AUDUSD", "AUS200", "GER40", "NAS100", "NZDJPY", "NZDUSD", "UK100", "US30", "USDCAD")
S4_SYMBOLS = ("ADAUSD", "DOGEUSD", "SOLUSD", "XRPUSD")
SYMBOLS = tuple(sorted(S1_SYMBOLS + S2_SYMBOLS + S3_SYMBOLS + S4_SYMBOLS))
# Core PepperstoneSymbolTaxonomy classes (src/Mxm.Core/CleanSlate/PepperstoneSymbolTaxonomy.cs:100-150)
ASSET_CLASS = {
    "EURUSD": "FxMajor", "GBPUSD": "FxMajor", "USDJPY": "FxMajor", "AUDUSD": "FxMajor", "NZDUSD": "FxMajor",
    "USDCAD": "FxMajor", "EURJPY": "FxMinorOrCross", "NZDJPY": "FxMinorOrCross", "USDHKD": "FxMinorOrCross",
    "GER40-F": "IndexCfd", "US500": "IndexCfd", "HK50": "IndexCfd", "JPN225-F": "IndexCfd", "AUS200": "IndexCfd",
    "GER40": "IndexCfd", "NAS100": "IndexCfd", "UK100": "IndexCfd", "US30": "IndexCfd",
    "XAUUSD": "MetalCfd", "XAGUSD": "MetalCfd", "SpotBrent": "EnergyCfd", "SpotCrude": "EnergyCfd",
    "NatGas": "EnergyCfd", "BTCUSD": "CryptoCfd", "ETHUSD": "CryptoCfd", "SOLUSD": "CryptoCfd",
    "XRPUSD": "CryptoCfd", "ADAUSD": "CryptoCfd", "DOGEUSD": "CryptoCfd",
    "AAPL.US": "EquityCfd", "AMD.US": "EquityCfd", "AMZN.US": "EquityCfd", "GOOGL.US": "EquityCfd",
    "INTC.US": "EquityCfd", "JPM.US": "EquityCfd", "NVDA.US": "EquityCfd", "PLTR.US": "EquityCfd",
    "XOM.US": "EquityCfd",
}
CLASSES = ("CryptoCfd", "EnergyCfd", "EquityCfd", "FxMajor", "FxMinorOrCross", "IndexCfd", "MetalCfd")
JUMP_CLASSES = frozenset({"FxMajor", "FxMinorOrCross", "MetalCfd", "IndexCfd"})
H5_LEADERS = ("US500", "XAUUSD", "SpotCrude", "USDf")
USDF_COMPONENTS = (("EURUSD", -1), ("GBPUSD", -1), ("AUDUSD", -1), ("NZDUSD", -1), ("USDJPY", 1), ("USDCAD", 1))

# ------------------------------------------------------------------ fixed run plan + pins (spec 1.1 / 1.2)
SUPPLEMENTAL_RUN_IDS = ("50680886349", "50712703160", "50712722422", "51848628701", "51803493962", "51944482603",
                        "51944484691")
S5_RUN_IDS = ("51980672310", "52003401235")
OOS_RUN_ID = "50521069681"
EXCLUDED_RUN_IDS = frozenset({OOS_RUN_ID, "50533638825", "50558540109", "50712200021"})
COLLECTION_ARTIFACT_NAME = "mxm-broker-readonly-collection"
COLLECTION_WORKFLOW_PATH = ".github/workflows/mxm-broker-readonly-collection.yml"
# S5 pins fixed by COORDINATOR (gh api, read-only, 2026-12-31): run id -> (artifact id, artifact sha256 digest)
S5_PINS = {
    "51980672310": (17940033755, "4c54202b3ff02e1ac7922010fd059be7d53b48c42eae68af19171149e9be84cc"),
    "52003401235": (17943789246, "6090d8f0c162e89bc8d0e78e786983dca423d1db9ecab33880b382012d2323b3"),
}

# ------------------------------------------------------------------ 54 configurations (spec 4.2)
HORIZONS = (4, 8, 24)


def _build_configs():
    out = []

    def add(prefix, family, hyp, params_list):
        for i, p in enumerate(params_list, start=1):
            out.append(dict(p, configId="%s.%02d" % (prefix, i), family=family, hypothesis=hyp))
    add("H1", "F1", "H1", [dict(L=L, med=m, H=h) for L in (24, 72, 120) for m in ("MED_U", "MED_c") for h in HORIZONS])
    add("H2", "F1", "H2", [dict(H=h) for h in HORIZONS])
    add("H3", "F2", "H3", [dict(L=L, H=h) for L in (48, 120, 240) for h in HORIZONS])
    add("H4", "F2", "H4", [dict(W=W, H=h) for W in (24, 72) for h in HORIZONS])
    add("H5", "F3", "H5", [dict(L=L, H=h) for L in (4, 24) for h in HORIZONS])
    add("H6", "F4", "H6", [dict(kappa=k, H=h) for k in (0, -1) for h in HORIZONS])
    add("H7", "F4", "H7", [dict(L=48, H=h) for h in HORIZONS])
    add("H8", "F5", "H8", [dict(H=h) for h in HORIZONS])
    return tuple(out)


CONFIGS = _build_configs()
CONFIG_IDS = tuple(c["configId"] for c in CONFIGS)
PENDING_CONFIG_IDS = frozenset(c["configId"] for c in CONFIGS if c["hypothesis"] == "H8")
# STOP-RECON list (spec 4.4.2): H1[24,U], H1[120,U] x 3 H, H3 x 9, H4 x 6 = 21
CORE_EQUIVALENT_IDS = tuple(c["configId"] for c in CONFIGS if (c["hypothesis"] == "H1" and c["med"] == "MED_U" and c["L"] in (24, 120))
                            or c["hypothesis"] in ("H3", "H4"))
DETERMINISM_SUBSET = ("H1.03", "H3.01", "H5.01", "H6.02")   # spec 7.2

# test folds (spec 4.5): 10 calendar months 2024-12 .. 2025-09; initial train 2024-10-01 .. 2024-11-30
FOLD_LABELS = ("2024-12", "2025-01", "2025-02", "2025-03", "2025-04", "2025-05", "2025-06", "2025-07", "2025-08", "2025-09")
FOLD_STARTS_MS = (1_733_011_200_000, 1_735_689_600_000, 1_738_368_000_000, 1_740_787_200_000, 1_743_465_600_000,
                  1_746_057_600_000, 1_748_736_000_000, 1_751_328_000_000, 1_754_006_400_000, 1_756_684_800_000)
FOLD_ENDS_MS = FOLD_STARTS_MS[1:] + (DEV_UNTIL_MS,)

# status enums
OK = "OK"
SUPPRESSED = "SUPPRESSED_LOW_N"
PENDING = "PENDING_BROKER_COLLECTION"
STATUSES = (OK, SUPPRESSED, PENDING)


# ------------------------------------------------------------------------------------------------ Amendment A1
BASE_CONFIG_IDS = CONFIG_IDS                       # the 54 walk-forward configurations of the base preregistration
H9_MIRRORS = (("XS24", "H1", (("H1.01", 4), ("H1.02", 8), ("H1.03", 24))),     # H1.L24.U.{H4,H8,D1}
              ("TS48", "H3", (("H3.01", 4), ("H3.02", 8), ("H3.03", 24))),     # H3.L48.{H4,H8,D1}
              ("DON24", "H4", (("H4.01", 4), ("H4.02", 8), ("H4.03", 24))))    # H4.W24.{H4,H8,D1}
H9_CONFIGS = tuple({"configId": "H9.%s.%s" % (tag, "D1" if h == 24 else "H%d" % h), "family": "F6", "hypothesis": "H9",
                    "mirrorOf": mid, "H": h}
                   for tag, _, items in H9_MIRRORS for mid, h in items)
H9_CONFIG_IDS = tuple(c["configId"] for c in H9_CONFIGS)
H9_MIRROR_IDS = tuple(c["mirrorOf"] for c in H9_CONFIGS)
ALL_CONFIG_IDS = BASE_CONFIG_IDS + H9_CONFIG_IDS    # m = 63, ONE Benjamini-Hochberg family
BH_M_A1 = 63
DISJOINT_FROM_MS = DEV_FROM_MS                       # 2024-10-01T00:00Z
DISJOINT_TO_MS = 1_738_368_000_000                   # 2025-02-01T00:00Z (exclusive)
OVERLAP_FROM_MS = DISJOINT_TO_MS
OVERLAP_TO_MS = DEV_UNTIL_MS
DISJOINT_MONTHS = ("2024-10", "2024-11", "2024-12", "2025-01")
OVERLAP_MONTHS = ("2025-02", "2025-03", "2025-04", "2025-05", "2025-06", "2025-07", "2025-08", "2025-09")
MONTH_STARTS_MS = (1_727_740_800_000, 1_730_419_200_000, 1_733_011_200_000, 1_735_689_600_000) + FOLD_STARTS_MS[2:]
MONTH_LABELS = DISJOINT_MONTHS + OVERLAP_MONTHS
H9_KELLY_TRAIN_TO_MS = 1_733_011_200_000             # train 2024-10-01..2024-11-30, test 2024-12-01..2025-01-31
MIN_N_DISJOINT = {4: 400, 8: 190, 24: 55}
MIN_MEDIAN_SYMBOLS_DISJOINT = 20
POWER_Z_BH = 2.95                                    # single-discovery BH bar, 0.10/63 one-sided (A1 3)
POWER_T3 = 0.03
POWER_Z95 = 1.96
POWER_REFERENCE_IC = 0.05
