#!/usr/bin/env python3
"""Wave 2A (RC-2 proposal A): preregistered reading + gates of the PASSIVE multi-engine / multi-horizon observer.

The native observer (research/wave2eval/Wave2APassiveObserver.cs, config "expWave2aPassiveMultiEngineObserver") publishes
class-level aggregates per (engine, asset class, native horizon H in {1,4,8,24}, segment). This module only READS them:
no portfolio simulation, no EUR figure, no decision. Economic status is ALWAYS UNDEMONSTRATED.

Preregistered gate (fixed BEFORE any Dev observation, no tuning on data):
  a cell (engine, class, H) of the PRIMARY observer arm passes iff
    1. Holm step-down (alpha = 0.05, family = every connected (engine, observed H) x every asset class present in the
       observed roster, fixed by roster/classes only) rejects H0: IC <= IC_req(class, H), one-sided Fisher-z test on the
       NON-OVERLAP sample (n_eff = nEffNonOverlap; p = 1 when n_eff < MIN_NEFF or IC undefined);
    2. IC_nonOverlap > IC_req(class, H);
    3. IC_nonOverlap > 0 in BOTH segments 2024Q4 and 2025 (same sign, disjoint segments).
IC_req(class, H): median over the class's symbols of IC_req = cost_H / (0.8 * sigma_H) in RC-2 section 5
(team/quant-rc2-signal-magnitude-hard21.md, sha256 05569ee7...), excluding SOLUSD/XRPUSD/ADAUSD/DOGEUSD (broker terms
PENDING_BROKER_COLLECTION: collected read-only by MXM COORDINATOR, see CRYPTO_BATCH3_COLLECTION; not readable in Dev until the
artefacts are sealed/released). USDHKD (peg) is kept in FxMinorOrCross. Unknown class => not gateable (p = 1).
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


def preregistered_family(classes: list[str]) -> list[tuple[str, str, int]]:
    cls = sorted(c for c in set(classes) if c in IC_REQ)
    return [(e, c, h) for e in sorted(ENGINE_OBSERVED_HORIZONS) for h in ENGINE_OBSERVED_HORIZONS[e] for c in cls]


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
    for c in t.get("cells") or []:
        if c.get("horizonHours") not in ENGINE_OBSERVED_HORIZONS.get(c.get("engine"), ()):
            raise SystemExit("MXM_WAVE2A_CELL_HORIZON_NOT_OBSERVED")
        for seg, s in (c.get("segments") or {}).items():
            ic_native, ic_py = s.get("icNonOverlap"), ic_from_sums(s.get("sumsNonOverlap") or {})
            if (ic_native is None) != (ic_py is None) or (ic_py is not None and abs(ic_native - ic_py) > IC_RECONCILE_TOL):
                raise SystemExit("MXM_WAVE2A_IC_NOT_RECONCILED_WITH_NATIVE")
            if int((s.get("sumsNonOverlap") or {}).get("n") or 0) != int(s.get("nEffNonOverlap") or 0):
                raise SystemExit("MXM_WAVE2A_NEFF_NOT_RECONCILED_WITH_NATIVE")


def crypto_batch3_status(t: dict[str, Any]) -> dict[str, Any]:
    seen = {r["symbol"]: r.get("assetClass") for r in (t.get("symbolsObserved") or [])}
    return {s: {"inDevBars": s in seen, "brokerTerms": CRYPTO_BATCH3_TERMS_SOURCE, "funding": CRYPTO_BATCH3_STATUS,
                "finalState": False, "fundableAt300Eur": None, "fundabilityDeclarable": False,
                "collection": dict(CRYPTO_BATCH3_COLLECTION), "recalculationAfterSealing": dict(FUNDABILITY_RECALC_RULE),
                "excludedFromIcReqDerivation": True} for s in CRYPTO_BATCH3}


def pending_symbols_by_class(t: dict[str, Any]) -> dict[str, list[str]]:
    out: dict[str, list[str]] = {}
    for r in (t.get("symbolsObserved") or []):
        if r.get("symbol") in CRYPTO_BATCH3 and CRYPTO_BATCH3_STATUS == "PENDING_BROKER_COLLECTION":
            out.setdefault(r.get("assetClass"), []).append(r["symbol"])
    return {k: sorted(v) for k, v in out.items()}


def gate_reading(t: dict[str, Any], window_end_ms: int | None = None) -> dict[str, Any]:
    validate_telemetry(t, window_end_ms)
    classes = [r.get("assetClass") for r in (t.get("symbolsObserved") or [])]
    family = preregistered_family(classes)
    cells = {(c["engine"], c["assetClass"], int(c["horizonHours"])): c for c in (t.get("cells") or [])}
    rows, pvals = [], []
    for key in family:
        e, cls, h = key
        req = IC_REQ[cls][h]
        segs = (cells.get(key) or {}).get("segments") or {}
        a = segs.get("ALL") or {}
        ic, n = a.get("icNonOverlap"), int(a.get("nEffNonOverlap") or 0)
        ic_q4, ic_25 = (segs.get("2024Q4") or {}).get("icNonOverlap"), (segs.get("2025") or {}).get("icNonOverlap")
        p = one_sided_p(ic, n, req)
        pvals.append(p)
        tb = int(a.get("nTimeBlocksNonOverlap") or 0)
        rows.append({"engine": e, "assetClass": cls, "horizonHours": h, "icReq": req, "icNonOverlap": ic, "nEffNonOverlap": n,
                     "icLcb95": ic_lcb95(ic, n), "icOverlapping": a.get("icOverlapping"), "nOverlapping": a.get("nOverlapping"),
                     "nTimeBlocks": tb, "icLcb95TimeBlocks": ic_lcb95(ic, tb),
                     "calibrationSlope": a.get("calibrationSlopeNonOverlap"), "hitRate": a.get("hitRate"),
                     "meanSignTradeNetBps": a.get("meanSignTradeNetBps"), "meanCostBps": a.get("meanCostBps"),
                     "quintiles": a.get("quintiles"), "ic2024Q4": ic_q4, "ic2025": ic_25, "pOneSided": p})
    rej = holm(pvals)  # Holm is computed BEFORE and independently of the PENDING_BROKER_COLLECTION annotation (unchanged family)
    pending = pending_symbols_by_class(t)
    passing = []
    for r, hr in zip(rows, rej):
        same = r["ic2024Q4"] is not None and r["ic2025"] is not None and r["ic2024Q4"] > 0 and r["ic2025"] > 0
        r["holmRejected"] = hr
        r["sameSignBothSegments"] = same
        r["passes"] = bool(hr and r["icNonOverlap"] is not None and r["icNonOverlap"] > r["icReq"] and same)
        r["passesConservativeTimeBlockBound"] = bool(r["passes"] and r["icLcb95TimeBlocks"] is not None and r["icLcb95TimeBlocks"] > r["icReq"])
        # Statistical pass != fundable. Symbols PENDING_BROKER_COLLECTION in this class can never be declared fundable here.
        r["pendingBrokerCollectionSymbols"] = pending.get(r["assetClass"], [])
        r["fundabilityDeclaredForPendingSymbols"] = False
        if r["passes"]:
            passing.append({k: r[k] for k in ("engine", "assetClass", "horizonHours")})
    return {"schema": SCHEMA, "gate": {"alpha": ALPHA, "minNeff": MIN_NEFF, "test": "one-sided Fisher z, H0: IC <= IC_req, non-overlap n_eff",
                                       "multiplicity": "Holm step-down over the whole preregistered family", "familySize": len(family),
                                       "sameSign": "IC > 0 in 2024Q4 AND in 2025", "icReqSource": RC2_REPORT, "icReqSourceSha256": RC2_REPORT_SHA256,
                                       "icReqDerivation": "median per class of RC-2 section 5 IC_req = cost_H / (0.8 sigma_H); SOL/XRP/ADA/DOGE excluded"},
            "icReq": {c: {str(h): v for h, v in d.items()} for c, d in IC_REQ.items()},
            "cells": rows, "passingCells": passing, "anyCellPasses": bool(passing),
            "rc2Reading": "AT_LEAST_ONE_ENGINE_CELL_ABOVE_BREAK_EVEN_ON_DEV" if passing else "NO_ENGINE_CELL_ABOVE_BREAK_EVEN_ON_DEV",
            "cryptoBatch3": crypto_batch3_status(t),
            "pendingBrokerCollection": {"status": CRYPTO_BATCH3_STATUS, "symbols": list(CRYPTO_BATCH3), "finalState": False,
                                        "noCellDeclaredFundableWhilePending": True, "holmFamilyUnchangedByPending": True,
                                        "collection": dict(CRYPTO_BATCH3_COLLECTION), "recalculationAfterSealing": dict(FUNDABILITY_RECALC_RULE)},
            "notConnected": t.get("notConnected"),
            "economicVerdict": "UNDEMONSTRATED", "verdict_epistemic": "UNDEMONSTRATED", "killVerdictEmitted": False}
