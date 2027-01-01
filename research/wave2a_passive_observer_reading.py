#!/usr/bin/env python3
"""Wave 2A (RC-2 proposal A): preregistered reading + gates of the PASSIVE multi-engine / multi-horizon observer.

The native observer (research/wave2eval/Wave2APassiveObserver.cs, config "expWave2aPassiveMultiEngineObserver") publishes
class-level aggregates per (engine, asset class, native horizon H in {1,4,8,24}, segment). This module only READS them:
no portfolio simulation, no EUR figure, no decision. Economic status is ALWAYS UNDEMONSTRATED.

Preregistered gate (fixed BEFORE any Dev observation, no tuning on data):
  a cell (engine, class, H) of the PRIMARY observer arm passes iff
    1. Holm step-down (alpha = 0.05, FIXED family = every connected (engine, observed H) x all 7 preregistered classes = 126;
       absent cells carry p = 1) rejects H0: IC <= IC_req(class, H), one-sided Fisher-z test on the pooled NON-OVERLAP sample
       with the CONSERVATIVE cross-symbol n_eff = nTimeBlocksNonOverlap (distinct floor(decision/H) blocks; audit M-1: the
       per-symbol non-overlap count is anti-conservative under cross-sectional correlation); p = 1 when n_eff < MIN_NEFF or IC undefined;
    2. IC_nonOverlap > IC_req(class, H);
    3. IC_nonOverlap > 0 in BOTH segments 2024Q4 and 2025 (same sign, disjoint segments).
IC_req(class, H): median over the class's symbols of IC_req = cost_H / (0.8 * sigma_H) in RC-2 section 5
(team/quant-rc2-signal-magnitude-hard21.md, sha256 05569ee7...), excluding SOLUSD/XRPUSD/ADAUSD/DOGEUSD (broker terms
PENDING_BROKER_COLLECTION: collected read-only by MXM COORDINATOR, see CRYPTO_BATCH3_COLLECTION; not readable in Dev until the
artefacts are sealed/released); natively they are aggregated in their own class PendingBrokerCollection (never gated,
reported separately). USDHKD (peg) is kept in FxMinorOrCross. Unknown class => not gated, reported in unknownClassSymbols / ungatedCells.
Primary arm fixed in code (PRIMARY_ARM); outcomes A/B/C/D and the rerun policy are in classify_outcome / rerun_decision; P7.2 and P7.4
kill-switches are in validate_telemetry / verify_artifact. Differences vs Mxm.Core: none economic (no EUR, no ledger); IC is reconciled
with the native C# sums (IC_RECONCILE_TOL).
OWNER permanent rule (2026-12-29): missing broker terms are never "unknown", only "not yet collected/readable":
PENDING_BROKER_COLLECTION is NOT a final state. While PENDING no cell may be declared fundable for those symbols; the
statistical gate (family, Holm, IC_req table) is unchanged by the PENDING state. After sealing, fundability at 300 EUR is
recomputed from the real terms with FUNDABILITY_RECALC_RULE (same default / EXP-C1 rule as RC-2 section 4).
"""
from __future__ import annotations

import math
from typing import Any

SCHEMA = "mxm.wave2a.passive-observer.reading.v1"
SUMMARY_KEY = "expWave2aPassiveObserver"
CONFIG_KEY = "expWave2aPassiveMultiEngineObserver"
RC2_REPORT = "team/quant-rc2-signal-magnitude-hard21.md"
RC2_REPORT_SHA256 = "05569ee70605e539cda8b019a94c33829b328079b2a142d157c53da5d97fa26f"
ALPHA = 0.05
MIN_NEFF = 30
HORIZONS = (1, 4, 8, 24)
# Preregistered break-even IC table: class -> {H: median IC_req of RC-2 section 5}. Members used for each median:
IC_REQ_MEMBERS = {
    "FxMajor": ("EURUSD", "GBPUSD", "USDJPY", "AUDUSD", "NZDUSD", "USDCAD"),
    "FxMinorOrCross": ("EURJPY", "NZDJPY", "USDHKD"),
    "IndexCfd": ("US500", "US30", "NAS100", "GER40", "GER40-F", "UK100", "JPN225-F", "AUS200", "HK50"),
    "EnergyCfd": ("SpotCrude", "SpotBrent", "NatGas"),
    "MetalCfd": ("XAUUSD", "XAGUSD"),
    "CryptoCfd": ("BTCUSD", "ETHUSD"),
    "EquityCfd": ("AAPL.US", "AMD.US", "AMZN.US", "GOOGL.US", "INTC.US", "JPM.US", "NVDA.US", "PLTR.US", "XOM.US"),
}
IC_REQ = {
    "FxMajor": {1: 0.1675, 4: 0.0840, 8: 0.0595, 24: 0.0405},
    "FxMinorOrCross": {1: 0.2410, 4: 0.1200, 8: 0.0850, 24: 0.0490},
    "IndexCfd": {1: 0.1750, 4: 0.0920, 8: 0.0650, 24: 0.0470},
    "EnergyCfd": {1: 0.1250, 4: 0.0750, 8: 0.0650, 24: 0.0660},
    "MetalCfd": {1: 0.1400, 4: 0.0730, 8: 0.0545, 24: 0.0380},
    "CryptoCfd": {1: 0.1395, 4: 0.0740, 8: 0.0560, 24: 0.0410},
    "EquityCfd": {1: 0.0960, 4: 0.0500, 8: 0.0370, 24: 0.0250},
}
# Per-symbol RC-2 section 5 IC_req (H1/H4/H8/H24) the medians above are derived from (kept to make the derivation checkable).
RC2_SECTION5_IC_REQ = {
    "EURUSD": (0.139, 0.069, 0.049, 0.028), "GBPUSD": (0.157, 0.079, 0.056, 0.032), "USDJPY": (0.126, 0.069, 0.055, 0.045),
    "AUDUSD": (0.178, 0.089, 0.063, 0.036), "NZDUSD": (0.226, 0.113, 0.080, 0.046), "USDCAD": (0.262, 0.131, 0.093, 0.053),
    "EURJPY": (0.159, 0.080, 0.056, 0.033), "NZDJPY": (0.241, 0.120, 0.085, 0.049), "USDHKD": (2.136, 1.093, 0.796, 0.513),
    "US500": (0.072, 0.042, 0.036, 0.034), "US30": (0.089, 0.052, 0.043, 0.041), "NAS100": (0.058, 0.034, 0.029, 0.027),
    "GER40": (0.175, 0.094, 0.072, 0.056), "GER40-F": (0.308, 0.154, 0.109, 0.063), "UK100": (0.229, 0.123, 0.095, 0.073),
    "JPN225-F": (0.185, 0.092, 0.065, 0.038), "AUS200": (0.134, 0.076, 0.063, 0.057), "HK50": (0.179, 0.093, 0.069, 0.047),
    "SpotCrude": (0.110, 0.067, 0.059, 0.060), "SpotBrent": (0.125, 0.075, 0.065, 0.066), "NatGas": (0.365, 0.236, 0.217, 0.242),
    "XAUUSD": (0.088, 0.044, 0.031, 0.018), "XAGUSD": (0.192, 0.102, 0.078, 0.058),
    "BTCUSD": (0.080, 0.046, 0.038, 0.034), "ETHUSD": (0.199, 0.102, 0.074, 0.048),
    "AAPL.US": (0.103, 0.053, 0.040, 0.027), "AMD.US": (0.062, 0.032, 0.024, 0.016), "AMZN.US": (0.096, 0.050, 0.037, 0.025),
    "GOOGL.US": (0.096, 0.050, 0.037, 0.025), "INTC.US": (0.056, 0.029, 0.022, 0.015), "JPM.US": (0.123, 0.064, 0.047, 0.033),
    "NVDA.US": (0.056, 0.029, 0.022, 0.015), "PLTR.US": (0.041, 0.021, 0.016, 0.011), "XOM.US": (0.140, 0.073, 0.054, 0.037),
}
CRYPTO_BATCH3 = ("SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD")
CRYPTO_BATCH3_STATUS = "PENDING_BROKER_COLLECTION"
CRYPTO_BATCH3_TERMS_SOURCE = ("PENDING_BROKER_COLLECTION: broker terms collected read-only by MXM COORDINATOR (D3_broker_terms, run 51803212634, "
                              "TERMS_CAPTURED, sealed artefact); not readable in Dev until sealed/released; sealed/ not read by this module")
# Exact citation of the read-only collection (custody register team/coordinator-convergence-custody-register.md, lines 68/221/269/343).
CRYPTO_BATCH3_COLLECTION = {
    "collector": "MXM COORDINATOR (read-only broker collection)",
    "workflow": ".github/workflows/mxm-broker-readonly-collection.yml",
    "lane": "D3_broker_terms", "mode": "contract_specs", "batch": "Batch 0b",
    "symbols": ["SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD"], "capture": "TERMS_CAPTURED, complete=true, 4/4, 8 requests, 0 orders",
    "runId": "51803212634", "runCreatedUtc": "2026-12-25T14:56:54Z", "runHeadSha": "ee1c6cec283131aa307cbc475a5e4890e099336e",
    "artifactId": "17854659082", "artifactName": "mxm-broker-readonly-collection", "artifactSizeBytes": 13304,
    "artifactDigest": "sha256:0cc60553af07ba5aada46a3475580a5c6346b7c2b93f0f021b9f0971e62905e1", "artifactExpiresUtc": "2027-03-25T14:56:55Z",
    "zipMembers": 7, "sealedMembers": 2,
    "evidenceBranch": "evidence/wave2-readonly-collection-51803212634", "evidenceCommit": "45b31b78f8f4b47e91083afbd48ecf40748ea33b",
    "custodyRegister": "team/coordinator-convergence-custody-register.md",
}
# Recalculation after sealing (RC-2 section 4, team/quant-rc2-signal-magnitude-hard21.md; same rule for every symbol, no tuning).
FUNDABILITY_RECALC_RULE = {
    "equityEur": 300.0,
    "default": "NativeExecutiveAuthority.cs:20-21 partition: min-lot margin <= 0.35*E (105 EUR) AND min-lot worst WCL (stop 2.5% + gap floor) <= 0.045*E (13.5 EUR)",
    "expC1": "MinimumLotFeasibility / NativeContinuousRiskAllocator.cs:375-378: floor 0.72*Peak (room 84 EUR at E = Peak = 300); factor cap 0.40*84 = 33.6 EUR "
             "on WCL at the real B stop (1.35*sigma*sqrt(H), clamped) + gap floor; min-lot margin <= 105 EUR; total margin <= 0.50*E = 150 EUR",
    "inputsFromRealTerms": ["minVolume", "lotSize/contractSize", "marginRate (leverage)", "spread", "commission", "swapLong/swapShort", "digits/pipPosition"],
    "icReq": "recompute IC_req(H) = cost_H / (0.8 * sigma_H) per symbol from the real round-trip cost (RC-2 section 5); the preregistered class table "
             "IC_REQ is NOT changed retroactively (the family and Holm stay as preregistered)",
    "state": "PENDING_BROKER_COLLECTION until sealing; then FUNDABLE_DEFAULT | FUNDABLE_EXP_C1_ONLY | NOT_FUNDABLE_AT_300",
}
# Connected engines and the native horizons they are observed at (must equal the native telemetry; fail closed otherwise).
ENGINE_OBSERVED_HORIZONS = {
    "COMPACT_ALPHA": (24,), "MACROMICRO_ARM1": (24,), "MACROMICRO_ARM3": (24,), "INTRADAY_ARM1": (4, 8), "INTRADAY_ARM2": (4, 8),
    "ONLINE_RLS": (4, 8, 24), "MHTSR": (4, 24), "PISTAB_B1": (8,), "PISTAB_B2": (24,), "MULTIFAMILY": (1, 4, 8, 24),
}
IC_RECONCILE_TOL = 1e-9


def _median(xs):
    s = sorted(xs)
    n = len(s)
    return s[(n - 1) // 2] if n % 2 else 0.5 * (s[n // 2 - 1] + s[n // 2])


def derive_ic_req() -> dict[str, dict[int, float]]:
    """Re-derives the preregistered table from the RC-2 section 5 values (used by the tests to pin IC_REQ)."""
    return {c: {h: round(_median([RC2_SECTION5_IC_REQ[s][i] for s in mem]), 6) for i, h in enumerate(HORIZONS)}
            for c, mem in IC_REQ_MEMBERS.items()}


def _phi(z: float) -> float:
    return 0.5 * math.erfc(-z / math.sqrt(2.0))


def ic_from_sums(s: dict[str, Any]) -> float | None:
    n = int(s.get("n") or 0)
    if n < 3:
        return None
    mx, my = s["sx"] / n, s["sy"] / n
    cov = s["sxy"] / n - mx * my
    vx, vy = s["sxx"] / n - mx * mx, s["syy"] / n - my * my
    if not (vx > 1e-18 and vy > 1e-18):
        return None
    return max(-1.0, min(1.0, cov / math.sqrt(vx * vy)))


def one_sided_p(ic: float | None, n_eff: int, ic_req: float | None) -> float:
    """H0: IC <= IC_req vs H1: IC > IC_req, Fisher z with n_eff - 3 degrees; p = 1 when not testable."""
    if ic is None or ic_req is None or n_eff < MIN_NEFF:
        return 1.0
    ic = max(-0.999999, min(0.999999, ic))
    z = (math.atanh(ic) - math.atanh(ic_req)) * math.sqrt(n_eff - 3)
    return 1.0 - _phi(z)


def ic_lcb95(ic: float | None, n_eff: int) -> float | None:
    if ic is None or n_eff < 4:
        return None
    ic = max(-0.999999, min(0.999999, ic))
    return math.tanh(math.atanh(ic) - 1.6448536269514722 / math.sqrt(n_eff - 3))


def holm(pvals: list[float], alpha: float = ALPHA) -> list[bool]:
    """Holm step-down on the WHOLE family (every listed test, untestable ones carry p = 1)."""
    m = len(pvals)
    order = sorted(range(m), key=lambda i: (pvals[i], i))
    rej = [False] * m
    for k, i in enumerate(order):
        if pvals[i] <= alpha / (m - k):
            rej[i] = True
        else:
            break
    return rej


# ---- M-3 (internal audit pr1301@dd2edab2): preregistered power / minimum detectable effect, per (class, H) cell ----------------------
MDE_POWER = 0.80
# Dev window 2024-10-01 .. 2025-10-01 (OOS never read). (trading days, tradable hours/day) per class. UPPER-BOUND n_eff assumption: one
# non-overlap decision in EVERY floor(decision/H) time block of the session (an engine that emits less has a smaller n_eff and less power).
DEV_SESSION_ASSUMPTION = {"FxMajor": (260, 24.0), "FxMinorOrCross": (260, 24.0), "IndexCfd": (260, 24.0), "EnergyCfd": (260, 24.0),
                          "MetalCfd": (260, 24.0), "CryptoCfd": (365, 24.0), "EquityCfd": (252, 6.5)}


def _z(q: float) -> float:
    import statistics
    return statistics.NormalDist().inv_cdf(q)


def expected_n_eff(cls: str, h: int) -> int:
    """Upper-bound gate n_eff (time blocks) on Dev: days x max(1, session hours / H)."""
    days, hours = DEV_SESSION_ASSUMPTION[cls]
    return int(days * max(1.0, hours / h))


def mde_ic(ic_req: float, n_eff: int, alpha_eff: float, power: float = MDE_POWER) -> float | None:
    """Smallest true IC detected with probability >= power by the one-sided Fisher-z test of H0: IC <= IC_req at level alpha_eff."""
    if n_eff <= 3:
        return None
    return math.tanh(math.atanh(ic_req) + (_z(1.0 - alpha_eff) + _z(power)) / math.sqrt(n_eff - 3))


def power_one_sided(ic_true: float, ic_req: float, n_eff: int, alpha_eff: float) -> float:
    """Analytic power of the same test when the true IC is ic_true (Fisher-z normal approximation, independent time blocks)."""
    if n_eff <= 3:
        return 0.0
    ic_true = max(-0.999999, min(0.999999, ic_true))
    return 1.0 - _phi(_z(1.0 - alpha_eff) - (math.atanh(ic_true) - math.atanh(ic_req)) * math.sqrt(n_eff - 3))


def mde_table() -> list[dict[str, Any]]:
    """Preregistered MDE table: every (class, H) of the fixed family (the same row applies to each engine observing that H)."""
    a1 = ALPHA / FAMILY_SIZE  # first Holm step = the most favourable Holm threshold for a single true effect
    out = []
    for cls in sorted(IC_REQ):
        for h in HORIZONS:
            engines = sorted(e for e, hs in ENGINE_OBSERVED_HORIZONS.items() if h in hs)
            if not engines:
                continue
            n, req = expected_n_eff(cls, h), IC_REQ[cls][h]
            m1, m0 = mde_ic(req, n, a1), mde_ic(req, n, ALPHA)
            out.append({"assetClass": cls, "horizonHours": h, "engines": engines, "nEffExpectedUpperBound": n, "icReq": req,
                        "alphaHolmFirstStep": a1, "mde80HolmFirstStep": m1, "mde80OverIcReq": m1 / req, "mde80NominalAlpha": m0,
                        "powerAt1xIcReqHolm": power_one_sided(req, req, n, a1), "powerAt2xIcReqHolm": power_one_sided(2 * req, req, n, a1),
                        "powerAt3xIcReqHolm": power_one_sided(3 * req, req, n, a1),
                        "powerAt3xIcReqNominalAlpha": power_one_sided(3 * req, req, n, ALPHA)})
    return out


KNOWN_LIMITATIONS = (
    "E501_RESIDUAL (audit m-N1): the Fisher-z gate assumes independent consecutive time blocks. Under common slow persistence in X and Y "
    "(phiX = 0.999, AR(0.999) drift = 10% of the H24 variance) its size at alpha = 0.05 is 0.068 [0.054-0.085] with 6 symbols and "
    "0.179 [0.156-0.204] with 1 effective symbol (5% drift: 0.030 / 0.124). Not mitigated (no HAC / block bootstrap): outcome B "
    "(H0: IC <= 0) and single-symbol cells are the most exposed; a B or A on such a cell needs an independent robustness check.",
    "UNDERPOWERED_DEV (audit M-3): with ~12 Dev months the 80%-power MDE at the first Holm step (alpha/126) is far above IC_req in "
    "most cells (mdeTable). A non-A/B result is INCONCLUSIVE: it neither confirms RC-2 nor shows IC = 0.",
)

PRIMARY_ARM = "W2A_observer_UX"  # fixed in code (P1); the reading fails closed if this arm is absent (never chosen by an input)
GATE_NEFF_FIELD = "nTimeBlocksNonOverlap"  # M-1: conservative cross-symbol n_eff = distinct floor(decision/H) blocks of the pooled non-overlap sample
PENDING_CLASS = "PendingBrokerCollection"  # native class of SOL/XRP/ADA/DOGE (never gated, reported separately)
SEG_2024Q4_START_MS = 1_727_740_800_000  # 2024-10-01T00:00:00Z (= Wave2APassiveObserver.Seg2024Q4StartMs)
SEG_2025_START_MS = 1_735_689_600_000  # 2025-01-01T00:00:00Z (= Wave2APassiveObserver.Seg2025StartMs)
FAMILY_SIZE = 126  # 18 (engine, H) pairs x 7 classes, FIXED (absent classes / cells carry p = 1)
# Outcome B vs C (P8, disjoint by construction): B needs a Holm rejection (same family, alpha) of H0: IC <= 0 on the time-block n_eff plus
# IC > 0 in both segments. "IC ~ 0" (subtype C0) = every testable cell has |IC| < IC_ZERO_ABS = half of the SMALLEST break-even IC_req of
# the preregistered table (min IC_REQ = 0.025, EquityCfd H24): such an IC cannot reach break-even even if the round-trip cost were halved.
IC_ZERO_ABS = 0.0125
MAX_RERUNS = 1  # outcome D: at most ONE rerun, only for a documented technical cause listed below, with the SAME preregistration sha256
RERUNNABLE_TECHNICAL_CODES = (
    "MXM_WAVE2A_RUN_INVALID", "MXM_WAVE2A_RUN_VALIDITY_MISSING", "MXM_WAVE2A_RUN_VALIDITY_NOT_RECONCILED", "MXM_WAVE2A_ARM_MISSING",
    "MXM_WAVE2A_FLAG_NOT_ISOLATED", "MXM_WAVE2A_ENGINE_SET_MISMATCH", "MXM_WAVE2A_ENGINE_HORIZONS_MISMATCH", "MXM_WAVE2A_NOT_DECISION_NEUTRAL",
    "MXM_WAVE2A_IC_NOT_RECONCILED_WITH_NATIVE", "MXM_WAVE2A_NEFF_NOT_RECONCILED_WITH_NATIVE", "MXM_WAVE2A_TELEMETRY_SCHEMA",
    "MXM_WAVE2A_PENDING_SYMBOL_NOT_ISOLATED", "MXM_WAVE2A_ARTIFACT_SHA256SUMS_MISMATCH", "MXM_WAVE2A_ARTIFACT_MEMBER_MISSING",
    "MXM_WAVE2A_ARTIFACT_REVISION_MISMATCH", "MXM_WAVE2A_ARTIFACT_NATIVE_EXIT_NONZERO", "MXM_WAVE2A_INFRA_FAILURE")
NON_RERUNNABLE_CODES = ("MXM_EXP_Q1_OOS_ROW_SEEN", "MXM_WAVE2A_OUTCOME_AFTER_DEV_END", "MXM_WAVE2A_OUTCOME_AFTER_WINDOW_END",
                        "MXM_WAVE2A_ARTIFACT_OOS_ROWS_SEEN", "MXM_WAVE2A_NOT_PASSIVE", "MXM_WAVE2A_SCOPE_OR_VERDICT")
ALLOWED_REPAIRS = ("fix of the documented technical defect only (engine exception, wiring, artefact/infra failure), in a reviewed PR",)
FORBIDDEN_CHANGES = ("ALPHA", "MIN_NEFF", "GATE_NEFF_FIELD", "IC_REQ", "family / FAMILY_SIZE", "ENGINE_OBSERVED_HORIZONS", "PRIMARY_ARM",
                     "workflow inputs / window / segments", "IC_ZERO_ABS / outcome rules", "MAX_RERUNS", "any threshold after seeing Dev data")


# Literal pin of the preregistration fingerprint, checked AT RUNTIME by gate_reading / rerun_decision / attempt_state / verify_artifact
# (mismatch => MXM_WAVE2A_PREREGISTRATION_MISMATCH, run INVALID). Changing any preregistered constant OR any gate logic below changes it.
PREREGISTRATION_SHA256_PINNED = "011f8c82756c5bc925172f4dce157c113a5e42fa9f3ffd91792a83c8d87ceea1"
ATTEMPT_LEDGER_PATH = "research/wave2a_dev_attempt_ledger.json"
ATTEMPT_LEDGER_SCHEMA = "mxm.wave2a.dev-attempt-ledger.v1"
LOGIC_FUNCTIONS = ("_phi", "ic_from_sums", "one_sided_p", "ic_lcb95", "holm", "_z", "expected_n_eff", "mde_ic", "power_one_sided", "mde_table",
                   "preregistration_sha256", "_logic_doc", "assert_preregistration", "gate_n_eff", "cell_p_value", "preregistered_family",
                   "kill_switch_reasons", "validate_telemetry", "pending_symbols_by_class", "_rows_and_rejections", "_strip_pending",
                   "gate_reading", "classify_outcome", "rerun_decision", "load_attempt_ledger", "attempt_state", "verify_artifact",
                   "_median", "crypto_batch3_status", "_cell_summary",  # m-2 (audit 46f1a99f): IC_req median + ungated/pending summaries
                   "ledger_history_attempts", "prior_run_index")  # m-1: non-initial-run detection


def _logic_doc() -> dict[str, Any]:
    """m-N2: sha256 of the SOURCE of every gate function (resolved at call time), of the Track-C wave2a wiring and of the native observer."""
    import hashlib
    import inspect
    import re
    from pathlib import Path
    here = Path(__file__).resolve().parent
    g = globals()
    funcs = {name: hashlib.sha256(inspect.getsource(g[name]).encode()).hexdigest() for name in LOGIC_FUNCTIONS}
    try:
        tc = (here / "track_c_dev_exp_q1_attribution.py").read_text(encoding="utf-8")
        cs = (here / "wave2eval" / "Wave2APassiveObserver.cs").read_bytes()
    except OSError:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING")
    m = re.search(r"^def wave2a_reading\(.*?(?=^def |\Z)", tc, re.S | re.M)
    oos = re.search(r"^OOS_BOUNDARY_MS = .*$", tc, re.M)
    if not m or not oos:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING")
    wiring = program_cs_wave2a_wiring(here / "wave2eval" / "Program.cs")
    jobs = workflow_wave2a_sources(here.parent / ".github" / "workflows")
    return {"functions": funcs, "trackCWave2aReading": hashlib.sha256(m.group(0).encode()).hexdigest(), "trackCOosBoundaryLine": oos.group(0),
            "nativeObserverCs": hashlib.sha256(cs).hexdigest(),
            "programCsWave2aWiring": wiring, "workflowWave2aSources": jobs,
            "constants": {"icReconcileTol": IC_RECONCILE_TOL, "allowedRepairs": list(ALLOWED_REPAIRS), "forbiddenChanges": list(FORBIDDEN_CHANGES),
                          "artifactRequiredArms": list(ARTIFACT_REQUIRED_ARMS), "schema": SCHEMA, "summaryKey": SUMMARY_KEY, "configKey": CONFIG_KEY,
                          "mdePower": MDE_POWER, "devSession": {k: list(v) for k, v in DEV_SESSION_ASSUMPTION.items()},
                          "knownLimitations": list(KNOWN_LIMITATIONS), "attemptLedger": [ATTEMPT_LEDGER_PATH, ATTEMPT_LEDGER_SCHEMA],
                          "logicFunctions": list(LOGIC_FUNCTIONS)}}


PROGRAM_CS_WIRING_CONTEXT = 2  # M-4: each Wave 2A wiring line in Program.cs is pinned with +-2 neighbouring lines
PROGRAM_CS_WIRING_EXPECTED_SITES = 4  # SelfTest registration, Parse, OnH1Closed hook, Telemetry publication


def program_cs_wave2a_wiring(path) -> list[str]:
    """M-4: the observer wiring in research/wave2eval/Program.cs (the path that produces the measured data): every line mentioning
    w2aObs / Wave2APassiveObserver / expWave2a / wave2a, with PROGRAM_CS_WIRING_CONTEXT lines on each side. Fail-closed if a site is missing."""
    from pathlib import Path
    try:
        lines = Path(path).read_text(encoding="utf-8").split("\n")
    except OSError:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING:Program.cs")
    idx = [i for i, l in enumerate(lines) if any(k in l for k in ("w2aObs", "Wave2APassiveObserver", "expWave2a", "Wave2A:"))]  # NOT bare Wave2A: Wave2AntiChurnApmConfig
    if len(idx) < PROGRAM_CS_WIRING_EXPECTED_SITES:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING:Program.cs wiring sites=%d" % len(idx))
    keep = sorted({j for i in idx for j in range(max(0, i - PROGRAM_CS_WIRING_CONTEXT), min(len(lines), i + PROGRAM_CS_WIRING_CONTEXT + 1))})
    return [lines[j] for j in keep]


def workflow_wave2a_sources(wf_dir) -> dict[str, Any]:
    """M-4: the CI guard step of verify.yml (build, selftest, cross-revision gating, observer tests) and every Wave 2A line of the
    custody research workflow (dispatch input, plan flag, native CLI flag). Fail-closed if missing."""
    import hashlib
    from pathlib import Path
    wf_dir = Path(wf_dir)
    try:
        v = wf_dir.joinpath("verify.yml").read_text(encoding="utf-8").split("\n")
        c = wf_dir.joinpath("mxm-custody-evaluation-and-research.yml").read_text(encoding="utf-8").split("\n")
    except OSError:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING:workflow")
    starts = [i for i, l in enumerate(v) if l.startswith("      - name: Wave 2A passive observer guards")]
    if len(starts) != 1:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING:verify.yml Wave 2A step")
    i = starts[0]
    j = i + 1
    while j < len(v) and not v[j].startswith("      - "):
        j += 1
    custody = [l for l in c if "wave2a" in l.lower()]
    if not custody:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_SOURCE_MISSING:custody workflow Wave 2A lines")
    return {"verifyWave2aGuardStep": hashlib.sha256("\n".join(v[i:j]).encode()).hexdigest(),
            "custodyWave2aLines": hashlib.sha256("\n".join(custody).encode()).hexdigest()}


def assert_preregistration() -> str:
    got = preregistration_sha256()
    if got != PREREGISTRATION_SHA256_PINNED:
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_MISMATCH")
    return got


def preregistration_sha256() -> str:
    """Fingerprint of every preregistered constant AND of the gate logic (m-N2); a rerun (outcome D) must reproduce it exactly."""
    import hashlib
    import json
    doc = {"alpha": ALPHA, "minNeff": MIN_NEFF, "gateNeffField": GATE_NEFF_FIELD, "horizons": list(HORIZONS),
           "icReq": {c: {str(h): v for h, v in d.items()} for c, d in IC_REQ.items()},
           "engines": {e: list(h) for e, h in ENGINE_OBSERVED_HORIZONS.items()}, "familySize": FAMILY_SIZE, "primaryArm": PRIMARY_ARM,
           "segments": [SEG_2024Q4_START_MS, SEG_2025_START_MS], "icZeroAbs": IC_ZERO_ABS, "maxReruns": MAX_RERUNS,
           "rerunnable": list(RERUNNABLE_TECHNICAL_CODES), "nonRerunnable": list(NON_RERUNNABLE_CODES),
           "pending": [list(CRYPTO_BATCH3), PENDING_CLASS], "rc2Sha256": RC2_REPORT_SHA256, "logic": _logic_doc()}
    return hashlib.sha256(json.dumps(doc, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


def gate_n_eff(seg: dict[str, Any]) -> int:
    """M-1: the gate's n_eff is the cross-symbol time-block count, NOT the pooled per-symbol non-overlap count."""
    return int((seg or {}).get(GATE_NEFF_FIELD) or 0)


def cell_p_value(seg: dict[str, Any], ic_req: float | None) -> float:
    return one_sided_p((seg or {}).get("icNonOverlap"), gate_n_eff(seg), ic_req)


def preregistered_family() -> list[tuple[str, str, int]]:
    """FIXED family: every connected (engine, observed H) x all 7 preregistered classes = 126 tests (absent ones carry p = 1)."""
    return [(e, c, h) for e in sorted(ENGINE_OBSERVED_HORIZONS) for h in ENGINE_OBSERVED_HORIZONS[e] for c in sorted(IC_REQ)]


def kill_switch_reasons(t: dict[str, Any]) -> list[str]:
    """P7.2 recomputed from the raw telemetry (independent of the native runValid flag)."""
    reasons = []
    registered = int(t.get("registered") or 0)
    if registered <= 0:
        reasons.append("REGISTERED_ZERO")
    for e, v in (t.get("engines") or {}).items():
        v = v or {}
        if int(v.get("runtimeErrors") or 0) > 0 or v.get("disabledAfterError") is True:
            reasons.append("ENGINE_RUNTIME_ERROR:%s:%s" % (e, v.get("firstErrorType") or "?"))
        elif registered > 0 and int(v.get("recorded") or 0) <= 0:
            reasons.append("ENGINE_ZERO_PREDICTIONS:%s" % e)  # m-N6: a silent connected engine is INVALID, never a silent IC = 0
    return reasons


def validate_telemetry(t: dict[str, Any], window_end_ms: int | None = None) -> None:
    if not isinstance(t, dict) or t.get("schema") != "mxm.wave2a.passive-multi-engine-observer.v1":
        raise SystemExit("MXM_WAVE2A_TELEMETRY_SCHEMA")
    if t.get("decisionChanging") is not False or t.get("calibratorFeed") is not False or t.get("riskLimitsChanged") is not False:
        raise SystemExit("MXM_WAVE2A_NOT_PASSIVE")
    if t.get("economicVerdict") != "UNDEMONSTRATED" or t.get("scope") != "DEV_WAVE2EVAL_ONLY":
        raise SystemExit("MXM_WAVE2A_SCOPE_OR_VERDICT")
    mx = t.get("maxOutcomeCloseUtcMs")
    if mx is not None and window_end_ms is not None and int(mx) > int(window_end_ms):
        raise SystemExit("MXM_WAVE2A_OUTCOME_AFTER_DEV_END")
    if mx is not None and int(mx) > int(t.get("windowEndUtcMs")):
        raise SystemExit("MXM_WAVE2A_OUTCOME_AFTER_WINDOW_END")
    eng = t.get("engines") or {}
    if sorted(eng) != sorted(ENGINE_OBSERVED_HORIZONS):
        raise SystemExit("MXM_WAVE2A_ENGINE_SET_MISMATCH")
    for e, hs in ENGINE_OBSERVED_HORIZONS.items():
        if tuple(eng[e].get("observedHorizonsHours") or ()) != hs:
            raise SystemExit("MXM_WAVE2A_ENGINE_HORIZONS_MISMATCH:" + e)
        for k in ("recorded", "runtimeErrors"):
            if type(eng[e].get(k)) is not int:  # I-3: missing counters are a schema error, never an implicit 0
                raise SystemExit("MXM_WAVE2A_TELEMETRY_SCHEMA:%s.%s" % (e, k))
    if type(t.get("registered")) is not int:
        raise SystemExit("MXM_WAVE2A_TELEMETRY_SCHEMA:registered")
    # P7.2 kill-switches, in code: registered == 0 or any engine exception => INVALID (native flag must agree with the recomputation)
    reasons = kill_switch_reasons(t)
    if "runValid" not in t or "invalidReasons" not in t:
        raise SystemExit("MXM_WAVE2A_RUN_VALIDITY_MISSING")
    if t["runValid"] is not (not reasons) or sorted(t["invalidReasons"] or []) != sorted(reasons):
        raise SystemExit("MXM_WAVE2A_RUN_VALIDITY_NOT_RECONCILED")
    if reasons:
        raise SystemExit("MXM_WAVE2A_RUN_INVALID:" + ";".join(reasons))
    for r in (t.get("symbolsObserved") or []):
        if r.get("symbol") in CRYPTO_BATCH3 and r.get("assetClass") != PENDING_CLASS:
            raise SystemExit("MXM_WAVE2A_PENDING_SYMBOL_NOT_ISOLATED:" + str(r.get("symbol")))
    for c in t.get("cells") or []:
        if c.get("horizonHours") not in ENGINE_OBSERVED_HORIZONS.get(c.get("engine"), ()):
            raise SystemExit("MXM_WAVE2A_CELL_HORIZON_NOT_OBSERVED")
        for seg, s in (c.get("segments") or {}).items():
            ic_native, ic_py = s.get("icNonOverlap"), ic_from_sums(s.get("sumsNonOverlap") or {})
            if (ic_native is None) != (ic_py is None) or (ic_py is not None and abs(ic_native - ic_py) > IC_RECONCILE_TOL):
                raise SystemExit("MXM_WAVE2A_IC_NOT_RECONCILED_WITH_NATIVE")
            if int((s.get("sumsNonOverlap") or {}).get("n") or 0) != int(s.get("nEffNonOverlap") or 0):
                raise SystemExit("MXM_WAVE2A_NEFF_NOT_RECONCILED_WITH_NATIVE")
            if int(s.get(GATE_NEFF_FIELD) or 0) > int(s.get("nEffNonOverlap") or 0):
                raise SystemExit("MXM_WAVE2A_NEFF_NOT_RECONCILED_WITH_NATIVE")


def crypto_batch3_status(t: dict[str, Any]) -> dict[str, Any]:
    seen = {r["symbol"]: r.get("assetClass") for r in (t.get("symbolsObserved") or [])}
    return {s: {"inDevBars": s in seen, "observedClass": seen.get(s), "brokerTerms": CRYPTO_BATCH3_TERMS_SOURCE, "funding": CRYPTO_BATCH3_STATUS,
                "finalState": False, "fundableAt300Eur": None, "fundabilityDeclarable": False,
                "collection": dict(CRYPTO_BATCH3_COLLECTION), "recalculationAfterSealing": dict(FUNDABILITY_RECALC_RULE),
                "excludedFromIcReqDerivation": True, "excludedFromGatedFamily": True} for s in CRYPTO_BATCH3}


def pending_symbols_by_class(t: dict[str, Any]) -> dict[str, list[str]]:
    out: dict[str, list[str]] = {}
    for r in (t.get("symbolsObserved") or []):
        if r.get("symbol") in CRYPTO_BATCH3 and CRYPTO_BATCH3_STATUS == "PENDING_BROKER_COLLECTION":
            out.setdefault(r.get("assetClass"), []).append(r["symbol"])
    return {k: sorted(v) for k, v in out.items()}


def _cell_summary(c: dict[str, Any], reason: str) -> dict[str, Any]:
    a = (c.get("segments") or {}).get("ALL") or {}
    return {"engine": c.get("engine"), "assetClass": c.get("assetClass"), "horizonHours": c.get("horizonHours"), "gated": False,
            "reason": reason, "nOverlapping": a.get("nOverlapping"), "nEffNonOverlap": a.get("nEffNonOverlap"),
            "nTimeBlocks": a.get(GATE_NEFF_FIELD), "icNonOverlap": a.get("icNonOverlap"),
            "ic2024Q4": ((c.get("segments") or {}).get("2024Q4") or {}).get("icNonOverlap"),
            "ic2025": ((c.get("segments") or {}).get("2025") or {}).get("icNonOverlap"), "meanSignTradeNetBps": a.get("meanSignTradeNetBps")}


def _rows_and_rejections(t: dict[str, Any]) -> tuple[list[dict[str, Any]], list[bool], list[bool]]:
    family = preregistered_family()
    cells = {(c["engine"], c["assetClass"], int(c["horizonHours"])): c for c in (t.get("cells") or [])}
    rows, pvals, p0 = [], [], []
    for key in family:
        e, cls, h = key
        req = IC_REQ[cls][h]
        segs = (cells.get(key) or {}).get("segments") or {}
        a = segs.get("ALL") or {}
        ic, n, tb = a.get("icNonOverlap"), int(a.get("nEffNonOverlap") or 0), gate_n_eff(a)
        ic_q4, ic_25 = (segs.get("2024Q4") or {}).get("icNonOverlap"), (segs.get("2025") or {}).get("icNonOverlap")
        p = cell_p_value(a, req)
        pz = cell_p_value(a, 0.0)
        pvals.append(p)
        p0.append(pz)
        rows.append({"engine": e, "assetClass": cls, "horizonHours": h, "icReq": req, "icNonOverlap": ic, "nEffNonOverlap": n,
                     "nTimeBlocks": tb, "nEffGate": tb, "icLcb95TimeBlocks": ic_lcb95(ic, tb),
                     "icLcb95PooledNonOverlapInformative": ic_lcb95(ic, n),
                     "icOverlapping": a.get("icOverlapping"), "nOverlapping": a.get("nOverlapping"),
                     "calibrationSlope": a.get("calibrationSlopeNonOverlap"), "hitRate": a.get("hitRate"),
                     "meanSignTradeNetBps": a.get("meanSignTradeNetBps"), "meanCostBps": a.get("meanCostBps"),
                     "quintiles": a.get("quintiles"), "ic2024Q4": ic_q4, "ic2025": ic_25, "pOneSided": p, "pOneSidedIcAboveZero": pz})
    return rows, holm(pvals), holm(p0)


def _strip_pending(t: dict[str, Any]) -> dict[str, Any]:
    u = dict(t)
    u["symbolsObserved"] = [r for r in (t.get("symbolsObserved") or []) if r.get("symbol") not in CRYPTO_BATCH3]
    u["cells"] = [c for c in (t.get("cells") or []) if c.get("assetClass") != PENDING_CLASS]
    return u


def gate_reading(t: dict[str, Any], window_end_ms: int | None = None) -> dict[str, Any]:
    prereg = assert_preregistration()  # m-N2: runtime pin, mismatch => INVALID before any reading
    validate_telemetry(t, window_end_ms)
    family = preregistered_family()
    if len(family) != FAMILY_SIZE:
        raise SystemExit("MXM_WAVE2A_FAMILY_SIZE")
    rows, rej, rej0 = _rows_and_rejections(t)  # Holm over the FIXED family, independent of PENDING / unknown symbols
    pending = pending_symbols_by_class(t)
    passing = []
    mde = {(m["assetClass"], m["horizonHours"]): m for m in mde_table()}
    for r, hr, h0 in zip(rows, rej, rej0):
        m = mde[(r["assetClass"], r["horizonHours"])]
        r["mde80HolmFirstStepExpected"], r["powerAt3xIcReqHolmExpected"] = m["mde80HolmFirstStep"], m["powerAt3xIcReqHolm"]
        r["mde80HolmFirstStepObservedNeff"] = mde_ic(r["icReq"], r["nEffGate"], ALPHA / FAMILY_SIZE)
        same = r["ic2024Q4"] is not None and r["ic2025"] is not None and r["ic2024Q4"] > 0 and r["ic2025"] > 0
        r["holmRejected"] = hr
        r["holmRejectedIcAboveZero"] = h0
        r["sameSignBothSegments"] = same
        r["passes"] = bool(hr and r["icNonOverlap"] is not None and r["icNonOverlap"] > r["icReq"] and same)
        r["passesConservativeTimeBlockBound"] = r["passes"]  # the time-block bound IS the gate since M-1 (kept for schema continuity)
        r["pendingBrokerCollectionSymbols"] = pending.get(r["assetClass"], [])  # always [] since PENDING symbols have their own class
        r["fundabilityDeclaredForPendingSymbols"] = False
        if r["passes"]:
            passing.append({k: r[k] for k in ("engine", "assetClass", "horizonHours")})
    observed = [(r.get("symbol"), r.get("assetClass")) for r in (t.get("symbolsObserved") or [])]
    unknown = sorted(s for s, c in observed if c not in IC_REQ and c != PENDING_CLASS)
    ungated_classes: dict[str, list[str]] = {}
    for s, c in observed:
        if c not in IC_REQ:
            ungated_classes.setdefault(str(c), []).append(s)
    ungated_cells = [_cell_summary(c, "PENDING_BROKER_COLLECTION" if c.get("assetClass") == PENDING_CLASS else "CLASS_NOT_IN_PREREGISTERED_TABLE")
                     for c in (t.get("cells") or []) if c.get("assetClass") not in IC_REQ]
    cb = crypto_batch3_status(t)
    pend_in_gated = sorted(s for s, c in observed if s in CRYPTO_BATCH3 and c in IC_REQ)
    no_fundable = (all(r["fundabilityDeclaredForPendingSymbols"] is False for r in rows)
                   and all(v["fundabilityDeclarable"] is False and v["fundableAt300Eur"] is None for v in cb.values())
                   and not pend_in_gated and not any(p["assetClass"] == PENDING_CLASS for p in passing))
    ref = _rows_and_rejections(_strip_pending(t))
    holm_unchanged = ([(r["engine"], r["assetClass"], r["horizonHours"], r["pOneSided"]) for r in rows] ==
                      [(r["engine"], r["assetClass"], r["horizonHours"], r["pOneSided"]) for r in ref[0]] and rej == ref[1] and rej0 == ref[2])
    out = {"schema": SCHEMA, "gate": {"alpha": ALPHA, "minNeff": MIN_NEFF,
                                       "test": "one-sided Fisher z, H0: IC <= IC_req, n_eff = nTimeBlocksNonOverlap (cross-symbol non-overlap time blocks)",
                                       "nEffField": GATE_NEFF_FIELD, "multiplicity": "Holm step-down over the whole FIXED preregistered family",
                                       "familySize": len(family), "familyFixed": True,
                                       "sameSign": "IC > 0 in 2024Q4 AND in 2025", "icReqSource": RC2_REPORT, "icReqSourceSha256": RC2_REPORT_SHA256,
                                       "icReqDerivation": "median per class of RC-2 section 5 IC_req = cost_H / (0.8 sigma_H); SOL/XRP/ADA/DOGE excluded",
                                       "preregistrationSha256": prereg, "preregistrationPinned": PREREGISTRATION_SHA256_PINNED},
           "mdeTable": mde_table(), "knownLimitations": list(KNOWN_LIMITATIONS),
           "icReq": {c: {str(h): v for h, v in d.items()} for c, d in IC_REQ.items()},
           "cells": rows, "passingCells": passing, "anyCellPasses": bool(passing),
           "rc2Reading": "AT_LEAST_ONE_ENGINE_CELL_ABOVE_BREAK_EVEN_ON_DEV" if passing else "NO_ENGINE_CELL_PASSED_PREREGISTERED_GATE_ON_DEV_INCONCLUSIVE",
           "unknownClassSymbols": unknown, "ungatedClasses": {k: sorted(v) for k, v in sorted(ungated_classes.items())},
           "ungatedCells": ungated_cells,
           "cryptoBatch3": cb,
           "pendingBrokerCollection": {"status": CRYPTO_BATCH3_STATUS, "symbols": list(CRYPTO_BATCH3), "finalState": False,
                                       "nativeClass": PENDING_CLASS, "pendingSymbolsInGatedClasses": pend_in_gated,
                                       "cells": [c for c in ungated_cells if c["reason"] == "PENDING_BROKER_COLLECTION"],
                                       "noCellDeclaredFundableWhilePending": no_fundable, "holmFamilyUnchangedByPending": holm_unchanged,
                                       "collection": dict(CRYPTO_BATCH3_COLLECTION), "recalculationAfterSealing": dict(FUNDABILITY_RECALC_RULE)},
           "notConnected": t.get("notConnected"),
           "economicVerdict": "UNDEMONSTRATED", "verdict_epistemic": "UNDEMONSTRATED", "killVerdictEmitted": False}
    out["outcome"] = classify_outcome(out)
    return out


def classify_outcome(reading: dict[str, Any]) -> dict[str, Any]:
    """P8 outcomes A / B / C, disjoint and exhaustive for a VALID run (D = any kill-switch, raised before any reading)."""
    cells = reading["cells"]
    b_cells = [c for c in cells if c.get("holmRejectedIcAboveZero") and c.get("sameSignBothSegments")]
    testable = [c for c in cells if c["icNonOverlap"] is not None and c["nEffGate"] >= MIN_NEFF]
    if reading["anyCellPasses"]:
        code, sub = "A", None
    elif b_cells:
        code, sub = "B", None
    else:
        code = "INCONCLUSIVE"  # M-3: NOT "RC-2 confirmed": the Dev family is underpowered (mdeTable), absence of evidence only
        if not testable:
            sub = "INCONCLUSIVE_NO_TESTABLE_CELL"
        elif all(abs(c["icNonOverlap"]) < IC_ZERO_ABS for c in testable):
            sub = "INCONCLUSIVE_ABS_IC_BELOW_ZERO_BAND"
        else:
            sub = "INCONCLUSIVE_NOT_SIGNIFICANT_OR_SIGN_UNSTABLE"
    interp = {"A": "AT_LEAST_ONE_CELL_PASSED_THE_PREREGISTERED_GATE_ON_DEV (Dev only, economic UNDEMONSTRATED)",
              "B": "POSITIVE_IC_BELOW_BREAK_EVEN_ON_DEV (Dev only, economic UNDEMONSTRATED; E501 residual risk applies)",
              "INCONCLUSIVE": "INCONCLUSIVE_AT_PREREGISTERED_POWER: does NOT confirm RC-2 and does NOT show IC = 0 (see mdeTable)"}[code]
    return {"code": code, "subtype": sub, "icZeroAbs": IC_ZERO_ABS, "interpretation": interp, "confirmsRc2": False,
            "rule": {"A": "anyCellPasses (Holm vs IC_req + IC > IC_req + same sign)",
                     "B": "not A AND >= 1 cell with Holm rejection of H0: IC <= 0 (same family, alpha, time-block n_eff) AND IC > 0 in 2024Q4 and 2025",
                     "INCONCLUSIVE": "not A AND not B (formerly C); subtype ABS_IC_BELOW_ZERO_BAND if every testable cell has |IC| < icZeroAbs, NO_TESTABLE_CELL if no cell has n_eff >= minNeff, else NOT_SIGNIFICANT_OR_SIGN_UNSTABLE; never read as RC-2 confirmation",
                     "D": "any kill-switch (raised, no reading); at most MAX_RERUNS rerun for a listed technical cause"},
            "bCells": [{"engine": c["engine"], "assetClass": c["assetClass"], "horizonHours": c["horizonHours"], "icNonOverlap": c["icNonOverlap"],
                        "icReq": c["icReq"], "icOverIcReq": (c["icNonOverlap"] / c["icReq"]) if c["icNonOverlap"] is not None else None}
                       for c in b_cells] if code == "B" else [],
            "nTestableCells": len(testable), "maxAbsIcTestable": max((abs(c["icNonOverlap"]) for c in testable), default=None)}


def rerun_decision(attempt: int, invalid_code: str, documented_technical_cause: str | None) -> dict[str, Any]:
    """Outcome D policy: attempt 1 = the preregistered run; at most MAX_RERUNS rerun, only for a listed technical cause, documented."""
    if not isinstance(attempt, int) or attempt < 1:
        raise SystemExit("MXM_WAVE2A_RERUN_ATTEMPT_INVALID")
    base = str(invalid_code or "").split(":", 1)[0]
    out = {"attempt": attempt, "invalidCode": invalid_code, "maxReruns": MAX_RERUNS, "preregistrationSha256": assert_preregistration(),
           "allowedRepairs": list(ALLOWED_REPAIRS), "forbiddenChanges": list(FORBIDDEN_CHANGES), "rerunAllowed": False}
    if attempt > MAX_RERUNS:
        out["state"] = "D_FINAL_RERUN_BUDGET_EXHAUSTED"
    elif base in NON_RERUNNABLE_CODES:
        out["state"] = "D_FINAL_NON_RERUNNABLE_ESCALATE_OWNER"
    elif base not in RERUNNABLE_TECHNICAL_CODES:
        out["state"] = "D_FINAL_CAUSE_NOT_IN_PREREGISTERED_TECHNICAL_LIST"
    elif not (documented_technical_cause or "").strip():
        out["state"] = "D_BLOCKED_UNTIL_TECHNICAL_CAUSE_DOCUMENTED"
    else:
        out["state"] = "D_ONE_RERUN_ALLOWED_SAME_PREREGISTRATION"
        out["rerunAllowed"] = True
        out["documentedTechnicalCause"] = documented_technical_cause.strip()
    return out


def load_attempt_ledger(path: str | None = None) -> dict[str, Any]:
    """The committed Dev attempt ledger (one entry appended by a reviewed PR after EVERY Wave 2A Dev run, valid or not).
    m-1: an EMPTY ledger is accepted only for the initial run; if the ledger ever held attempts in git history, or a previous Wave 2A Dev
    dispatch exists, the empty ledger means a run was not recorded (or was erased) => FAIL."""
    import json
    from pathlib import Path
    f = Path(path) if path else Path(__file__).resolve().parent.parent / ATTEMPT_LEDGER_PATH
    try:
        doc = json.loads(f.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        raise SystemExit("MXM_WAVE2A_ATTEMPT_LEDGER_MISSING")
    if isinstance(doc, dict) and doc.get("attempts") == []:
        if ledger_history_attempts(f):
            raise SystemExit("MXM_WAVE2A_EMPTY_LEDGER_ON_NON_INITIAL_RUN:LEDGER_HISTORY_HAD_ATTEMPTS")
        prior = prior_run_index(f)
        if prior:
            raise SystemExit("MXM_WAVE2A_EMPTY_LEDGER_ON_NON_INITIAL_RUN:PRIOR_WAVE2A_DEV_RUNS=" + ",".join(prior))
    return doc


def ledger_history_attempts(f) -> bool:
    """True iff any git version of the ledger file reachable from HEAD (full history, or the depth-2 CI checkout) has non-empty attempts."""
    import json
    import subprocess
    from pathlib import Path
    f = Path(f).resolve()
    try:
        top = subprocess.run(["git", "-C", str(f.parent), "rev-parse", "--show-toplevel"], capture_output=True, text=True, timeout=60)
        if top.returncode != 0:
            return False  # not a git checkout: history unavailable (the Actions run index below is the second witness)
        root = Path(top.stdout.strip())
        rel = f.relative_to(root).as_posix()
        revs = subprocess.run(["git", "-C", str(root), "log", "--format=%H", "HEAD", "--", rel], capture_output=True, text=True, timeout=120)
        for h in revs.stdout.split():
            b = subprocess.run(["git", "-C", str(root), "show", h + ":" + rel], capture_output=True, text=True, timeout=60)
            if b.returncode != 0:
                continue
            try:
                d = json.loads(b.stdout)
            except ValueError:
                return True  # unreadable historical ledger: fail closed
            if isinstance(d, dict) and d.get("attempts"):
                return True
    except (OSError, subprocess.SubprocessError, ValueError):
        return False
    return False


PRIOR_RUN_INDEX_PATH = "research/wave2a_prior_dev_runs_index.json"
PRIOR_RUN_INDEX_SCHEMA = "mxm.wave2a.prior-dev-runs-index.v1"
PRIOR_RUN_INDEX_MAX_AGE_S = 6 * 3600


def prior_run_index(ledger_file) -> list[str]:
    """m-1: prior Wave 2A Dev runs witnessed OUTSIDE the ledger. The custody workflow writes PRIOR_RUN_INDEX_PATH in a step WITH
    network + actions:read BEFORE the isolated evaluation (which runs with env -i and no network); the reading requires it whenever
    MXM_WAVE2A_REQUIRE_PRIOR_RUN_INDEX=1 (set by that workflow). Missing / malformed / stale / written for another commit => FAIL."""
    import json
    import os
    import time
    from pathlib import Path
    f = Path(ledger_file).resolve().parent / Path(PRIOR_RUN_INDEX_PATH).name
    required = os.environ.get("MXM_WAVE2A_REQUIRE_PRIOR_RUN_INDEX") == "1"
    if not f.is_file():
        if required:
            raise SystemExit("MXM_WAVE2A_PRIOR_RUN_INDEX_MISSING")
        return []
    try:
        d = json.loads(f.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        raise SystemExit("MXM_WAVE2A_PRIOR_RUN_INDEX_INVALID")
    if not isinstance(d, dict) or d.get("schema") != PRIOR_RUN_INDEX_SCHEMA or d.get("complete") is not True \
            or not isinstance(d.get("priorWave2aDevRunIds"), list) or type(d.get("generatedAtUnix")) not in (int, float):
        raise SystemExit("MXM_WAVE2A_PRIOR_RUN_INDEX_INVALID")
    if abs(time.time() - float(d["generatedAtUnix"])) > PRIOR_RUN_INDEX_MAX_AGE_S:
        raise SystemExit("MXM_WAVE2A_PRIOR_RUN_INDEX_STALE")
    # Revision = HEAD of the checkout that holds the ledger (NOT GITHUB_SHA: on pull_request GITHUB_SHA is the PR head, while the
    # checkout is the merge commit; the isolated evaluation runs with env -i anyway).
    import subprocess
    try:
        sha = subprocess.run(["git", "-C", str(f.parent), "rev-parse", "HEAD"], capture_output=True, text=True, timeout=60).stdout.strip()
    except (OSError, subprocess.SubprocessError):
        sha = ""
    if required and (not sha or d.get("headSha") != sha):
        raise SystemExit("MXM_WAVE2A_PRIOR_RUN_INDEX_REVISION_MISMATCH")
    return [str(x) for x in d["priorWave2aDevRunIds"]]


def build_prior_run_index(out_path: str) -> dict[str, Any]:
    """Network step (custody workflow, before isolation): lists workflow_dispatch runs of the custody research workflow, keeps those
    whose commit contains the Wave 2A dispatch input and whose log shows the Wave 2A plan flag enabled, excluding the current run.
    Any API failure => non-zero exit (fail closed)."""
    import base64
    import io
    import json
    import os
    import subprocess
    import time
    import urllib.error
    import urllib.request
    import zipfile
    repo = os.environ.get("GITHUB_REPOSITORY", "")
    token = os.environ.get("GITHUB_TOKEN") or os.environ.get("GH_TOKEN") or ""
    cur = os.environ.get("GITHUB_RUN_ID", "")
    api = os.environ.get("GITHUB_API_URL", "https://api.github.com")
    if not repo or not token:
        raise SystemExit("MXM_WAVE2A_PRIOR_RUN_INDEX_UNAVAILABLE:token")

    def get(url: str) -> bytes:
        req = urllib.request.Request(url, headers={"Authorization": "Bearer " + token, "Accept": "application/vnd.github+json",
                                                   "X-GitHub-Api-Version": "2022-11-28"})
        with urllib.request.urlopen(req, timeout=120) as r:
            return r.read()
    prior, checked, page = [], 0, 1
    wf_cache: dict[str, bool] = {}
    while True:
        runs = json.loads(get(api + "/repos/" + repo + "/actions/workflows/mxm-custody-evaluation-and-research.yml/runs?event=workflow_dispatch&per_page=100&page=" + str(page)))
        batch = runs.get("workflow_runs") or []
        for run in batch:
            rid = str(run.get("id"))
            if rid == cur or run.get("status") != "completed":
                continue
            hs = str(run.get("head_sha"))
            if hs not in wf_cache:
                try:
                    wf = json.loads(get(api + "/repos/" + repo + "/contents/.github/workflows/mxm-custody-evaluation-and-research.yml?ref=" + hs))
                    wf_cache[hs] = b"exp_wave2a_passive_observer" in base64.b64decode(wf.get("content", ""))
                except urllib.error.HTTPError as e:
                    if e.code != 404:
                        raise
                    wf_cache[hs] = False  # commit predates the Wave 2A input: cannot be a Wave 2A Dev run
            if not wf_cache[hs]:
                continue
            checked += 1
            z = zipfile.ZipFile(io.BytesIO(get(api + "/repos/" + repo + "/actions/runs/" + rid + "/logs")))
            txt = "\n".join(z.read(n).decode("utf-8", "replace") for n in z.namelist())
            if '"expWave2aPassiveObserver":true' in txt or '"expWave2aPassiveObserver": true' in txt:
                prior.append(rid)
        if len(batch) < 100:
            break
        page += 1
    doc = {"schema": PRIOR_RUN_INDEX_SCHEMA, "complete": True, "generatedAtUnix": int(time.time()), "headSha": subprocess.run(["git", "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip(),
           "currentRunId": cur, "runsCheckedWithWave2aInput": checked, "priorWave2aDevRunIds": prior}
    from pathlib import Path
    Path(out_path).write_text(json.dumps(doc, indent=1, sort_keys=True) + "\n", encoding="utf-8")
    return doc


def attempt_state(ledger: dict[str, Any], prereg_sha: str) -> dict[str, Any]:
    """m-N5: D <= 1 enforced in code, with state. attempt = 1 + prior ledger entries under the same preregistration sha256.
    attempt 2 only after a recorded D whose cause is a documented, listed technical cause; attempt >= 3 (second rerun) => INVALID.
    A recorded VALID outcome (A / B / INCONCLUSIVE) closes the preregistration. A ledger entry under another sha256 must be covered by an
    explicit AMENDMENT record (no silent re-preregistration to reset the budget)."""
    import hashlib
    import json
    if prereg_sha != assert_preregistration():
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_MISMATCH")
    if not isinstance(ledger, dict) or ledger.get("schema") != ATTEMPT_LEDGER_SCHEMA or not isinstance(ledger.get("attempts"), list) \
            or not isinstance(ledger.get("amendments"), list):
        raise SystemExit("MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA")
    # m-1: an AMENDMENT is valid only if it is labelled, justified, has a sha256 fromSha256 and its toSha256 IS the current pinned
    # preregistration; and it must cover a preregistration that actually has recorded attempts (no amendment "from nothing").
    amended = set()
    recorded_shas = {a.get("preregistrationSha256") for a in ledger["attempts"] if isinstance(a, dict)}
    for am in ledger["amendments"]:
        if not isinstance(am, dict) or am.get("label") != "AMENDMENT" or not str(am.get("rationale") or "").strip():
            raise SystemExit("MXM_WAVE2A_AMENDMENT_INVALID")
        frm, to = am.get("fromSha256"), am.get("toSha256")
        if not (isinstance(frm, str) and len(frm) == 64 and all(ch in "0123456789abcdef" for ch in frm)) or frm == prereg_sha:
            raise SystemExit("MXM_WAVE2A_AMENDMENT_INVALID")
        if to != prereg_sha:  # the amendment must target the CURRENT preregistration (attempt_state requires prereg_sha == pin)
            raise SystemExit("MXM_WAVE2A_AMENDMENT_TARGET_MISMATCH")
        if frm not in recorded_shas:
            raise SystemExit("MXM_WAVE2A_AMENDMENT_WITHOUT_PRIOR_ATTEMPT")
        amended.add(frm)
    prior = []
    for a in ledger["attempts"]:
        if not isinstance(a, dict) or not str(a.get("runId") or "").strip() or a.get("outcomeCode") not in ("A", "B", "INCONCLUSIVE", "D"):
            raise SystemExit("MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA")
        if a.get("preregistrationSha256") == prereg_sha:
            prior.append(a)
        elif a.get("preregistrationSha256") not in amended:
            raise SystemExit("MXM_WAVE2A_UNDECLARED_PREREGISTRATION_CHANGE")
    if [a.get("attempt") for a in prior] != list(range(1, len(prior) + 1)):
        raise SystemExit("MXM_WAVE2A_ATTEMPT_LEDGER_SCHEMA")
    attempt = len(prior) + 1
    if any(a["outcomeCode"] != "D" for a in prior):
        raise SystemExit("MXM_WAVE2A_VALID_OUTCOME_ALREADY_RECORDED")
    if attempt > 1 + MAX_RERUNS:
        raise SystemExit("MXM_WAVE2A_RERUN_BUDGET_EXHAUSTED")
    if attempt == 2:
        d = rerun_decision(1, prior[0].get("invalidCode"), prior[0].get("documentedTechnicalCause"))
        if not d["rerunAllowed"]:
            raise SystemExit("MXM_WAVE2A_RERUN_NOT_AUTHORIZED:" + d["state"])
    return {"attempt": attempt, "maxAttempts": 1 + MAX_RERUNS, "priorRunIds": [a["runId"] for a in prior], "preregistrationSha256": prereg_sha,
            "ledgerPath": ATTEMPT_LEDGER_PATH,
            "ledgerSha256": hashlib.sha256(json.dumps(ledger, sort_keys=True, separators=(",", ":")).encode()).hexdigest()}


ARTIFACT_REQUIRED_ARMS = ("W2A_observer_UX", "UX_V2_C1on", "W2A_observer_C25", "C_control_25")


def verify_artifact(root: str, expected_revision: str) -> dict[str, Any]:
    """P7.4 in code, on a locally downloaded artefact directory: SHA256SUMS (members under sealed/ are NOT opened; they are covered by
    the Actions artefact digest), revision.txt == merge commit, nativeExitCodes all 0, oos_rows_seen == 0, primary arm fixed."""
    import hashlib
    import json
    from pathlib import Path
    base = Path(root)
    sums = base / "SHA256SUMS"
    if not sums.is_file() or not (base / "revision.txt").is_file():
        raise SystemExit("MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:SHA256SUMS_OR_REVISION")
    checked = skipped_sealed = 0
    listed = set()
    for line in sums.read_text().splitlines():
        if not line.strip():
            continue
        digest, name = line.split(None, 1)
        name = name.strip().lstrip("*")
        rel = name[2:] if name.startswith("./") else name
        listed.add(rel)
        if rel.split("/")[0] == "sealed" or "/sealed/" in "/" + rel:
            skipped_sealed += 1
            continue
        f = base / rel
        if not f.is_file() or hashlib.sha256(f.read_bytes()).hexdigest() != digest.lower():
            raise SystemExit("MXM_WAVE2A_ARTIFACT_SHA256SUMS_MISMATCH:" + rel)
        checked += 1
    if (base / "revision.txt").read_text().strip() != expected_revision.strip():
        raise SystemExit("MXM_WAVE2A_ARTIFACT_REVISION_MISMATCH")
    reports = sorted(p for p in base.rglob("exp_q1_report.json") if "sealed" not in p.relative_to(base).parts)
    if len(reports) != 1 or str(reports[0].relative_to(base)) not in listed:
        raise SystemExit("MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:exp_q1_report.json")
    rep = json.loads(reports[0].read_text())
    for arm in ARTIFACT_REQUIRED_ARMS:
        hits = [p for p in base.rglob("native_summary.json") if p.parent.name == arm and "sealed" not in p.relative_to(base).parts]
        if len(hits) != 1 or str(hits[0].relative_to(base)) not in listed:
            raise SystemExit("MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:" + arm)
    codes = rep.get("nativeExitCodes") or {}
    if not codes or any(int(v) != 0 for v in codes.values()):
        raise SystemExit("MXM_WAVE2A_ARTIFACT_NATIVE_EXIT_NONZERO")
    if rep.get("oos_rows_seen") != 0:
        raise SystemExit("MXM_WAVE2A_ARTIFACT_OOS_ROWS_SEEN")
    w = rep.get("expWave2aPassiveObserver") or {}
    if w.get("primaryArm") != PRIMARY_ARM:
        raise SystemExit("MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:primaryArm")
    if w.get("preregistrationSha256") != PREREGISTRATION_SHA256_PINNED:  # literal pin, not the (possibly edited) current code
        raise SystemExit("MXM_WAVE2A_PREREGISTRATION_MISMATCH")
    assert_preregistration()
    att = w.get("attempt") or {}
    if type(att.get("attempt")) is not int or not 1 <= att["attempt"] <= 1 + MAX_RERUNS or att.get("preregistrationSha256") != PREREGISTRATION_SHA256_PINNED:
        raise SystemExit("MXM_WAVE2A_ARTIFACT_MEMBER_MISSING:attempt")
    return {"sha256sumsChecked": checked, "sealedMembersNotOpened": skipped_sealed, "revision": expected_revision.strip(),
            "nativeExitCodesAllZero": True, "oos_rows_seen": 0, "primaryArm": PRIMARY_ARM, "outcome": w.get("outcome"),
            "attempt": att["attempt"], "preregistrationSha256": PREREGISTRATION_SHA256_PINNED}


if __name__ == "__main__":
    import argparse
    import json as _json
    ap = argparse.ArgumentParser(description="Wave 2A P7.4 artefact verification (local, read-only; sealed/ never opened)")
    ap.add_argument("command", choices=["verify-artifact", "prior-run-index"])
    ap.add_argument("--out", default=PRIOR_RUN_INDEX_PATH)
    ap.add_argument("dir", nargs="?")
    ap.add_argument("--revision", required=False)
    a = ap.parse_args()
    if a.command == "prior-run-index":
        print(_json.dumps(build_prior_run_index(a.out), indent=1, sort_keys=True))
    else:
        print(_json.dumps(verify_artifact(a.dir, a.revision), indent=1, sort_keys=True))
