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
CONFIG_SCHEMA_NOTE_PATH = "research/prereg/r1_signal_discovery_config.SCHEMA.md"   # QUANT schema note (#1315), pinned
CONFIG_SCHEMA_NOTE_SHA256 = "de01b30d70b98716dc6a2de4de1b80d5a31c7f1b1d95ad955140495f52b79cab"   # + section 8 (A4), #1320 @71ddd170
PREREG_A2_PATH = "research/prereg/quant-r1-signal-discovery-prereg.A2.md"
PREREG_A2_SHA256 = "66d9fcc87e1b8a4aebc78674149b521a0ae7101d8ea6da6875517ac3496da055"
CONFIG_A2_PATH = "research/prereg/r1_signal_discovery_config.A2.json"
CONFIG_A2_SHA256 = "8b74ee13cac0a2919f68bd00738767cfb689ce5d709d52a19fdd1d43ae71f67d"
PREREG_A3_PATH = "research/prereg/quant-r1-signal-discovery-prereg.A3.md"
PREREG_A3_SHA256 = "0f0c3496ac691b54203dd4236abf4647f76e4c268d4da0fefbc8f0b5799f0f1f"
CONFIG_A3_PATH = "research/prereg/r1_signal_discovery_config.A3.json"
CONFIG_A3_SHA256 = "e3b026cc4e0ee643b792c7b892b2ace792ec73398e7cea8c342eb6853b820128"
PREREG_MANIFEST_PATH = "research/prereg/r0_r1_prereg_manifest.json"
PREREG_MANIFEST_SHA256 = "711e9ad4e1dd912b26e2dcd58b303dc59e64e8b8a0d2bbb3374cd5d0bcc0e5f6"   # registers A4, #1320 @71ddd170
PREREG_A4_PATH = "research/prereg/quant-r1-signal-discovery-prereg.A4.md"
PREREG_A4_SHA256 = "aa661a91ebd012a29a2431e5845bcd0c400de295a5ae1e34c250bc7694fd5168"
CONFIG_A4_PATH = "research/prereg/r1_signal_discovery_config.A4.json"
CONFIG_A4_SHA256 = "7fc8f2ae5754df0049e551d424276abe005c8b57e17e1c98d30881074ee26543"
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
NOT_EVALUATED = "NOT_EVALUATED_IN_RUN"      # A2/A3 waves: id outside this run's wave (interim p = 1, no values)
PENDING_COST = "PENDING_AUTHENTIC_COST_INPUT"   # H16: c_auth (#1310 R0, A2 section 3 'nelivrat') is not an input of this job
NOT_IMPLEMENTED = "NOT_IMPLEMENTED"      # A4 H17 / H22 (QUANT decision): explicit p = 1 in stage 1, declared, never stops the job
NOT_TESTABLE = "NOT_TESTABLE_CONSTANT_SIGNAL"   # A2-2 H13.RAN.EU: every pair of the set has the same d -> Pearson undefined
STATUSES = (OK, SUPPRESSED, PENDING, NOT_EVALUATED, PENDING_COST, NOT_TESTABLE, NOT_IMPLEMENTED)
NET_SCOPE = "PARTIAL"                                # netBps = gross - spread - slippage only (QUANT decision: labelled partial)
NET_MISSING_COMPONENTS = ("commission", "swap", "eurConversion")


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

# ------------------------------------------------------------------------------------------------ Amendments A2 + A3
# A2 ids are explicit in r1_signal_discovery_config.A2.json (file order); A3 removes two and fixes each id's wave.
A2_IDS = (
    ("H10", "F7", ("H10.EWMA.H4", "H10.EWMA.H8", "H10.EWMA.D1", "H10.HAR.H4", "H10.HAR.H8", "H10.HAR.D1")),
    ("H11", "F4", ("H11.XS24HV.H4", "H11.XS24HV.H8", "H11.XS24HV.D1")),
    ("H12", "F4", ("H12.TS48ER.H4", "H12.TS48ER.H8", "H12.TS48ER.D1")),
    ("H13", "F8", ("H13.RAN.EU.H4", "H13.RAN.US.H4", "H13.RAN.ASIA.H4", "H13.OPEN.LON.H4", "H13.OPEN.NY.H4",
                   "H13.OPEN.ASIA.H4", "H13.TOM.D1", "H13.DOW.FRI.D1", "H13.ROLL.H4")),
    ("H14", "F3b", ("H14.C1.H4", "H14.C1.H8", "H14.C2.H4", "H14.C2.H8", "H14.C3.H4", "H14.C3.H8", "H14.C4.H4", "H14.C4.H8",
                    "H14.C5.H4", "H14.C5.H8")),
    ("H15", "F5b", ("H15.CDS.H8", "H15.CDS.D1", "H15.CARRYxTS.D1")),
    ("H16", "F9", ("H16.XS24.H4", "H16.XS24.H8", "H16.XS24.D1", "H16.TS48.H4", "H16.TS48.H8", "H16.TS48.D1",
                   "H16.DON24.H4", "H16.DON24.H8", "H16.DON24.D1")),
)
A3_REMOVED_IDS = ("H13.TOM.D1", "H13.DOW.FRI.D1")
A2_FINAL_IDS = tuple(i for _, _, ids in A2_IDS for i in ids if i not in A3_REMOVED_IDS)
A2_FAMILY = {i: fam for _, fam, ids in A2_IDS for i in ids}
FINAL_IDS = BASE_CONFIG_IDS + H9_CONFIG_IDS + A2_FINAL_IDS          # 54 + 9 + 43 - 2 = 104 (SCHEMA.md section 6)
ALL_CONFIG_IDS = FINAL_IDS                                         # every output carries all 104 ids
BH_M_FINAL = 104                                                   # ONE Benjamini-Hochberg family, computed ONCE (final run)
WAVES = ("W0", "A2-1", "A2-2", "A2-3")
WAVE_COUNTS = {"W0": 60, "A2-1": 16, "A2-2": 22, "A2-3": 6}
_A2_WAVE = {"H10": "A2-2", "H11": "A2-1", "H12": "A2-1", "H13": "A2-2", "H14": "A2-1", "H15": "A2-3", "H16": "A2-2"}
WAVE_OF = {**{c: ("A2-3" if c in PENDING_CONFIG_IDS else "W0") for c in BASE_CONFIG_IDS},
           **{c: "W0" for c in H9_CONFIG_IDS},
           **{c: _A2_WAVE[c.split(".")[0]] for c in A2_FINAL_IDS}}
WAVE_INPUTS = WAVES + ("A4-1", "A4-2", "A4-3", "A4-4", "FINAL")                 # FINAL = all waves in one run (the only run allowed to publish BH / verdicts)
A1_DECLARED_BH_M = 63          # content of the A1 file (intermediate m); the job's family is BH_M_FINAL = 104
A2_DECLARED_BH_M = 106         # content of the A2 file (before the A3 removals)
PENDING_A2_IDS = ("H15.CDS.H8", "H15.CDS.D1", "H15.CARRYxTS.D1")   # R2: PENDING_BROKER_COLLECTION (D13), p = 1
PENDING_COST_IDS = ("H16.XS24.H4", "H16.XS24.H8", "H16.XS24.D1", "H16.TS48.H4", "H16.TS48.H8", "H16.TS48.D1",
                    "H16.DON24.H4", "H16.DON24.H8", "H16.DON24.D1")   # A2-2: c_auth = #1310 R0 aggregates, not a job input yet
PENDING_EXTRA_IDS = PENDING_A2_IDS + PENDING_COST_IDS                 # ids held at p = 1 with PENDING fold/cell records
A2_WALKFORWARD_IDS = tuple(c for c in A2_FINAL_IDS if c.split(".")[0] in ("H10", "H13"))   # A2-2 computed (13)
IMPLEMENTED_WAVES = ("W0", "A2-1", "A2-2", "A2-3", "FINAL", "A4-1", "A4-2", "A4-3", "A4-4")   # M-1 (DIRECTOR 2027-01-01): H17 / H22 implemented
CONTAMINATED_HYPOTHESES = ("H9", "H11", "H12", "H14")   # A1 + A2 + A3 (H14 modified): verdict ONLY on the disjoint window
VERDICT_DISJOINT, VERDICT_FULL = "DISJOINT_WINDOW_ONLY", "FULL_WALK_FORWARD"
RUN_INTERIM, RUN_FINAL = "INTERIM", "FINAL"
DETERMINISM_SUBSET_BY_WAVE = {"W0": DETERMINISM_SUBSET, "FINAL": DETERMINISM_SUBSET,       # spec 7.2, per wave (A2/A3)
                              "A2-1": ("H11.XS24HV.H4", "H12.TS48ER.H4", "H14.C1.H4"),
                              "A2-2": ("H10.EWMA.H4", "H13.RAN.US.H4", "H16.XS24.H4"),
                              "A2-3": ("H8.03", "H15.CDS.D1"),
                              "A4-1": ("H18.VCB.H4", "H20.INSIDE.H4", "H21.SPR.H4"),
                              "A4-2": ("H17.VCOMP.DX", "H17.SES.DX"),
                              "A4-3": ("H22.RIDGE.H4",),
                              "A4-4": ("H23.RSI14ADX.H4", "H24.SUPER10x3.H8", "H26.ICHI.H8")}


def determinism_subset(waves) -> tuple:
    w = list(waves or ["W0"])
    return DETERMINISM_SUBSET_BY_WAVE["FINAL" if len(w) > 1 else w[0]]
A2_DISJOINT_IDS = tuple(c for c in A2_FINAL_IDS if WAVE_OF[c] == "A2-1")   # H11, H12, H14 (16)

# ---------------------------------------------------------------- Amendment A4 (FINAL catalog): a SEPARATE layer, never in the 104
CATALOG = (   # SCHEMA.md section 8: concatenation in the order H17..H26 (verified against the pinned A4 file, exit 10 otherwise)
    ("H17", "F10", ("H17.VCOMP.DX", "H17.VEXP.DX", "H17.DON.DX", "H17.SES.DX")),
    ("H18", "F11", ("H18.VCB.H4", "H18.VCB.H8")),
    ("H19", "F12", ("H19.MR4.H4", "H19.MR12.H8")),
    ("H20", "F13", ("H20.INSIDE.H4", "H20.NR4.H4", "H20.GAPFILL.D1")),
    ("H21", "F14", ("H21.SPR.H4", "H21.SPR.H8")),
    ("H22", "F15", ("H22.RIDGE.H4", "H22.RIDGE.H8")),
    ("H23", "F16a", ("H23.RSI14ADX.H4", "H23.CCI20.H4")),
    ("H24", "F16b", ("H24.MACD.H8", "H24.MA50200ATR.D1", "H24.SUPER10x3.H8", "H24.HATREND.H4")),
    ("H25", "F16c", ("H25.FIB.H4", "H25.PIVD.H4", "H25.PIVW.D1")),
    ("H26", "F16d", ("H26.ICHI.H8",)),
)
CATALOG_IDS = tuple(i for _, _, ids in CATALOG for i in ids)                      # 25
CATALOG_FAMILY_OF = {i: h for h, _, ids in CATALOG for i in ids}
_CAT_WAVE = {"H17": "A4-2", "H18": "A4-1", "H19": "A4-1", "H20": "A4-1", "H21": "A4-1", "H22": "A4-3",
             "H23": "A4-4", "H24": "A4-4", "H25": "A4-4", "H26": "A4-4"}
CATALOG_WAVE_OF = {i: _CAT_WAVE[h] for h, _, ids in CATALOG for i in ids}
CATALOG_WAVES = ("A4-1", "A4-2", "A4-3", "A4-4")
CATALOG_WAVE_COUNTS = {"A4-1": 9, "A4-2": 4, "A4-3": 2, "A4-4": 10}
WAVE_ORDER = WAVES + CATALOG_WAVES                 # A4 waves strictly after the fixed waves (A4 delta.waves.order)
CATALOG_N = 25
CATALOG_Q = 0.10                                   # Simes -> BH between families -> BH within, all q = 0.10
CATALOG_CONTAMINATED = ("H17", "H18", "H19", "H22", "H23", "H24", "H25", "H26")
CATALOG_NOT_IMPLEMENTED = ()                      # M-1 (DIRECTOR 2027-01-01, delegated OWNER authority): H17 (h17.py) and H22
                                                   # (h22.py) are implemented; the NOT_IMPLEMENTED (p = 1) path stays for any future
                                                   # id that truly cannot be implemented (declared deviation, never silent)
CATALOG_IMPLEMENTED_WAVES = ("A4-1", "A4-2", "A4-3", "A4-4")   # the catalog final = all four waves (in the FINAL run)
CATALOG_UNCONTAMINATED = ("H20", "H21")            # DISC -> CONF
CATALOG_DESCRIPTIVE_ONLY = ("H17",)                # never a verdict (contaminated on the whole authentic Dev); family gate p = 1
WIN_DISC = (1_727_740_800_000, 1_743_465_600_000)  # [2024-10-01, 2025-04-01)
WIN_CONF = (1_743_465_600_000, 1_759_276_800_000)  # [2025-04-01, 2025-10-01)
WIN_DISJ = (1_727_740_800_000, 1_738_368_000_000)  # [2024-10-01, 2025-02-01)
CATALOG_WINDOW_TEXT = {"DISC": "[2024-10-01, 2025-04-01)", "CONF": "[2025-04-01, 2025-10-01)", "DISJ": "[2024-10-01, 2025-02-01)"}
CATALOG_EMBARGO_HOURS = 48


def hypothesis_of(cid: str) -> str:
    return cid.split(".")[0]


def verdict_window(cid: str) -> str:
    return VERDICT_DISJOINT if hypothesis_of(cid) in CONTAMINATED_HYPOTHESES else VERDICT_FULL


def wave_ids(wave: str) -> tuple:
    if wave in CATALOG_WAVES:                        # A4: catalog ids only, never one of the 104
        return tuple(c for c in CATALOG_IDS if CATALOG_WAVE_OF[c] == wave)
    return FINAL_IDS if wave == "FINAL" else tuple(c for c in FINAL_IDS if WAVE_OF[c] == wave)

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


def bh_bar_z(m: int, q: float) -> float:
    """Single-discovery BH bar, one-sided: z = Phi^-1(1 - q/m). m = 104, q = 0.10 -> 3.1019 (A3 delta.bh.z_bh_single)."""
    from statistics import NormalDist
    return NormalDist().inv_cdf(1.0 - q / m)


POWER_BAR_M = BH_M_FINAL          # R3: power is computed on the bar of the FINAL family (m = 104), never the A1 m = 63
POWER_Z_BH = bh_bar_z(POWER_BAR_M, BH_Q)             # 3.1019; cross-checked against the pinned A3 config (exit 10)
POWER_T3 = 0.03
POWER_Z95 = 1.96
POWER_REFERENCE_IC = 0.05
