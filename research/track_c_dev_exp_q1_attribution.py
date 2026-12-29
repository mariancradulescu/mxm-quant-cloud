#!/usr/bin/env python3
"""EXP-Q1 (Dev-only, annual_2024_2025): per-ID attribution selection vs execution vs universe, native Mxm.Core only.

Runs inside the protected workflow job (custody decrypted there only, network namespace isolated). For every arm it
invokes research.mxm_wave2_custody_eval evaluate --exp-q1-attribution (native Wave2Eval), then:
  * per-trade files (cycles/equity/terms + exp_q1_*) of EVERY arm are flattened into <work>/private-ledgers as
    "<arm>__<file>" so the workflow 'seal' step seals all of them (nothing per-trade is public);
  * only aggregate, preregistered statistics are written to the public output directory.
Arms (preregistered, 25-symbol Dev universe 49406077996 + 50680886349 + 50712703160 + 50712722422):
  A  = MacroMicroArm1MacroDir (C1 Arm1)          C  = CompactAlpha control, 25 symbols monetary
  B' = CompactAlpha, NEW_8 + HK50 informational only (in-run emulation of the 17-symbol monetary universe)
  C' = CompactAlpha, NEW_8 informational only     D  = CompactAlpha + E180 residual-horizon ablation
No Python portfolio simulator: every EUR value is the native ledger value. verdict_epistemic = UNDEMONSTRATED.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import math
import random
import re
import shutil
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

DEV_WINDOW = "annual_2024_2025"
OOS_BOUNDARY_MS = int(datetime(2025, 10, 1, tzinfo=timezone.utc).timestamp() * 1000)
ROSTER_17 = ("AAPL.US", "AMD.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F", "HK50", "JPN225-F",
             "NatGas", "SpotBrent", "SpotCrude", "US500", "USDJPY", "XAGUSD", "XAUUSD")
NEW_8 = ("AMZN.US", "GOOGL.US", "INTC.US", "JPM.US", "NVDA.US", "PLTR.US", "USDHKD", "XOM.US")
ROSTER_25 = tuple(sorted(ROSTER_17 + NEW_8))
ARMS = (
    {"arm_id": "A_c1_macro", "mode": "MacroMicroArm1MacroDir", "info": (), "residual": False},
    {"arm_id": "C_control_25", "mode": "CompactAlpha", "info": (), "residual": False},
    # IA3-i1: same Dev data, same job, recorder OFF -> must equal C (decision digest + cycles.csv sha), else fail closed
    {"arm_id": "C0_recorder_off", "mode": "CompactAlpha", "info": (), "residual": False, "recorder": False},
    {"arm_id": "Bp_info_new8_hk50", "mode": "CompactAlpha", "info": tuple(sorted(NEW_8 + ("HK50",))), "residual": False},
    {"arm_id": "Cp_info_new8", "mode": "CompactAlpha", "info": NEW_8, "residual": False},
    {"arm_id": "D_residual_horizon", "mode": "CompactAlpha", "info": (), "residual": True},
)
# Next Dev experiment (opt-in, --next-dev-arms). Same authentic Dev window and same custodied 25-symbol data.
# D / E180 is NOT repeated (D was identical to C in run 51615752833).
NEXT_DEV_ARMS = (
    {"arm_id": "N0_C_control_25", "mode": "CompactAlpha", "info": (), "roster17": False,
     "role": "control: must reproduce C_control_25 (decision digest + cycles.csv sha)"},
    {"arm_id": "N1_roster17_real", "mode": "CompactAlpha", "info": (), "roster17": True,
     "role": "real 17-symbol roster: NEW_8 absent from bars (not the B' informational proxy)"},
    {"arm_id": "N2_C_hk50_info", "mode": "CompactAlpha", "info": ("HK50",), "roster17": False,
     "role": "C with HK50 informational only"},
    {"arm_id": "N3_C_hk50_pltr_info", "mode": "CompactAlpha", "info": ("HK50", "PLTR.US"), "roster17": False,
     "role": "C with HK50 and PLTR.US informational only"},
)
# PR #1283 paired R1 measurement (opt-in, --r1-pair). Same authentic Dev window, same custodied data, real roster 17.
# The control must equal N1 (flag absent); the only difference of the second arm is the R1 complete-cycle feed.
R1_PAIR_ARMS = (
    {"arm_id": "R1_N1_control", "mode": "CompactAlpha", "info": (), "roster17": True,
     "role": "control: N1 real roster 17, R1 flag absent (must reproduce N1 when N1 also runs)"},
    {"arm_id": "R1_N1_cycle_feed", "mode": "CompactAlpha", "info": (), "roster17": True, "r1": True,
     "role": "N1 + R1 complete-cycle calibration feed (decision-changing, opt-in)"},
)
# PR #1283 D2 extension (opt-in, --r1-pair-d2, requires --r1-pair): third arm N1 + R1 + D2 realizable rejected-candidate feed.
R1_PAIR_D2_ARMS = (
    {"arm_id": "R1D2_N1_cycle_feed_rejected_feed", "mode": "CompactAlpha", "info": (), "roster17": True, "r1": True, "d2": True,
     "role": "N1 + R1 + D2 realizable REJECT_NO_NET_EDGE calibration feed (decision-changing, opt-in)"},
)
# EXP-S1 passive diagnostic (opt-in, --exp-s1-passive). Two arms on the real roster 17: control (flag absent) and the
# passive EXP-S1 observer ON. EXP-S1 is decision-neutral: cycles.csv, equity_daily.csv and decisionDigestSha256 of the ON
# arm must be byte-identical to the control, else fail closed.
EXP_S1_ARMS = (
    {"arm_id": "S1_N1_control", "mode": "CompactAlpha", "info": (), "roster17": True,
     "role": "control: N1 real roster 17, EXP-S1 flag absent (must reproduce N1 when N1 also runs)"},
    {"arm_id": "S1_N1_passive_attribution", "mode": "CompactAlpha", "info": (), "roster17": True, "s1": True,
     "role": "N1 + EXP-S1 passive realizable attribution and MFE/MAE (decision-neutral, opt-in)"},
)
EXP_S1_FEASIBLE_SYMBOLS = ("AMD.US", "ETHUSD", "JPN225-F", "SpotBrent", "SpotCrude")
EXP_S1_DEAD_MONTHS = ("2025-03", "2025-04", "2025-05", "2025-07", "2025-08", "2025-09")
# EXP-AB 2x2 factorial (opt-in, --exp-ab-2x2). SCOPE: DEV_WAVE2EVAL_ONLY (IA-1287-M1/M2/M3): Track A and Track B are
# measured only in the Dev evaluator (research/wave2eval); Mxm.Replay / Mxm.Cloud are untouched and no Replay/Cloud parity is
# claimed. A port is made later, only for a mechanism that passes these Dev gates.
# Factor A = Track A causal asymmetric exit (Mxm.Core CausalAsymmetricExitPolicy); factor B = Track B B1 lead-lag + B2
# vol-regime entry engine with the dynamic monetary role (tradable = UniversePartition(E_t), everything else INFORMATIONAL_ONLY;
# no hardcoded symbol list). IA-1287-m5: the 2x2 is PURE - all four factorial arms run on the SAME real roster 17 (the N1
# universe), so factor B is never confounded with a universe change. The universe question (17 vs whole custodied 25) is a
# SEPARATE, non-factorial attribution arm U25_B_pistaA, compared ONLY with B_pistaA (identical except the universe).
# Every arm carries the decision-neutral passive telemetry. Parameters are preregistered and fixed in Mxm.Core.
EXP_AB_FACTORIAL_ARMS = (
    {"arm_id": "N1_control", "mode": "CompactAlpha", "info": (), "roster17": True, "abp": True,
     "role": "control: CompactAlpha H1 + legacy exit, real roster 17, EXP-AB passive telemetry only (decision-neutral)"},
    {"arm_id": "N1_pistaA", "mode": "CompactAlpha", "info": (), "roster17": True, "abp": True, "aba": True,
     "role": "CompactAlpha H1 + Track A asymmetric exit, real roster 17 (decision-changing, opt-in)"},
    {"arm_id": "B_legacyExit", "mode": "CompactAlpha", "info": (), "roster17": True, "abp": True, "abb": True,
     "role": "Track B B1+B2 entries + legacy exit, real roster 17 (same universe as N1), dynamic monetary role (decision-changing, opt-in)"},
    {"arm_id": "B_pistaA", "mode": "CompactAlpha", "info": (), "roster17": True, "abp": True, "aba": True, "abb": True,
     "role": "Track B B1+B2 entries + Track A asymmetric exit, real roster 17 (same universe as N1), dynamic monetary role (decision-changing, opt-in)"},
)
EXP_AB_UNIVERSE_ARM = {"arm_id": "U25_B_pistaA", "mode": "CompactAlpha", "info": (), "roster17": False, "abp": True, "aba": True, "abb": True,
                       "universeAttribution": True,
                       "role": "NOT part of the 2x2: B_pistaA on the whole custodied universe 25 (dynamic monetary role); compared ONLY with B_pistaA (universe effect 25 vs 17)"}
EXP_AB_ARMS = EXP_AB_FACTORIAL_ARMS + (EXP_AB_UNIVERSE_ARM,)
EXP_AB_N1_REFERENCE = {"runId": "51683340035", "netEur": 0.9609, "maxContinuousDrawdownFraction": 0.07598, "hard21": [1, 47]}
EXP_AB_PISTA_A_PREREGISTERED = {"breakEvenTriggerD0Multiple": 1.0, "chandelierD0Multiple": 1.0, "timeStopHorizonFraction": 0.5,
                                "timeStopMinProgressD0Multiple": 0.5, "partialReduceFraction": 0.5}
# IA-1287-m4: every Track B parameter is validated against the preregistered literals (fail-closed on any change).
EXP_AB_PISTA_B_PREREGISTERED = {
    "b1": {"leader": "BTCUSD", "follower": "ETHUSD", "lookbackBars": 4, "volWindowBars": 120, "leaderMinZ": 1.0,
           "followerMaxReplicationRatio": 0.5, "horizonHours": 8, "catchUpFraction": 0.5},
    "b2": {"shortVolBars": 24, "longVolBars": 240, "compressionRatio": 0.8, "expansionRatio": 1.25, "channelBars": 24,
           "horizonHours": 24, "driftSigmaFraction": 0.25, "equityConfirm": "US500", "energyConfirm": ["SpotBrent", "SpotCrude"],
           "confirmLookbackBars": 24, "confirmMaxStalenessMs": 259200000},
    "stop": {"sigmaMultiple": 1.35, "min": 0.0025, "max": 0.025},
}
# OWNER_SPEC is verified by the reading itself (git blob of docs/OWNER_SPEC.md at preregistration, main 1e67efaf).
EXP_AB_OWNER_SPEC_BLOB = "2306b83383c559279b079d126e54dcf8478a2020"
# IA-1287-m3: the 48h block bootstrap CI is only valid with at least this many distinct 48h blocks (12 months ~ 182 blocks);
# below it the CI is null and G5 fails closed (1 block would give CI = [mean, mean], 2 blocks [min, max]).
EXP_AB_MIN_BOOTSTRAP_BLOCKS = 20
EXP_AB_SCOPE = "DEV_WAVE2EVAL_ONLY"
EXP_AB_MATERIALITY_EUR = 10.0
BASE_PRIVATE_FILES = ("cycles.csv", "equity_daily.csv", "terms.normalized.json")
PER_TRADE_FILES = ("cycles.csv", "equity_daily.csv", "terms.normalized.json",
                   "exp_q1_opportunities.csv", "exp_q1_executed.csv", "exp_q1_manifest.json")
N_BOOT = 1000
SEED = 20261224
BLOCK_MS = 48 * 3_600_000


def assert_dev_window(window: str) -> None:
    if window != DEV_WINDOW:
        raise SystemExit("MXM_EXP_Q1_DEV_ONLY_VIOLATION")


def _rows(p: Path) -> list[dict[str, str]]:
    with open(p, newline="") as f:
        return list(csv.DictReader(f))


def _mean(xs):
    return sum(xs) / len(xs) if xs else None


def block_bootstrap(pairs: list[tuple[int, float]], stat, n_boot: int = N_BOOT, seed: int = SEED) -> list[float]:
    """48h block bootstrap on (decision_ms, value) observations; returns the resampled statistic list."""
    if not pairs:
        return []
    blocks: dict[int, list[float]] = {}
    for ms, v in pairs:
        blocks.setdefault(ms // BLOCK_MS, []).append(v)
    keys = sorted(blocks)
    rnd = random.Random(seed)
    out = []
    for _ in range(n_boot):
        sample: list[float] = []
        for _k in keys:
            sample.extend(blocks[keys[rnd.randrange(len(keys))]])
        out.append(stat(sample))
    return out


def _ci(boot: list[float]):
    if not boot:
        return [None, None]
    s = sorted(boot)
    return [s[int(0.025 * (len(s) - 1))], s[int(0.975 * (len(s) - 1))]]


def bh(pvals: list[float | None], m: int = 3) -> list[float | None]:
    """Benjamini-Hochberg with a fixed family size m (missing p-values count as 1.0 in the family)."""
    ps = [1.0 if p is None else p for p in pvals] + [1.0] * max(0, m - len(pvals))
    order = sorted(range(len(ps)), key=lambda i: ps[i])
    q = [0.0] * len(ps)
    prev = 1.0
    for rank in range(len(ps), 0, -1):
        i = order[rank - 1]
        prev = min(prev, ps[i] * len(ps) / rank)
        q[i] = prev
    return [None if pvals[i] is None else q[i] for i in range(len(pvals))]


H1_MS = 3_600_000
M5_MS = 300_000
OOS_BOUNDARY_UTC = "2025-10-01T00:00:00Z"


class OosRowSeen(SystemExit):
    """Fail-closed stop. The message keeps the historical code; `diagnostic` is aggregate-only (no sealed row)."""

    def __init__(self, diagnostic: dict[str, Any]):
        super().__init__("MXM_EXP_Q1_OOS_ROW_SEEN")
        self.diagnostic = diagnostic


def _classify(ms: int) -> str:
    if ms > OOS_BOUNDARY_MS:
        return "AFTER_BOUNDARY"
    if ms == OOS_BOUNDARY_MS:
        return "EQUAL_BOUNDARY"
    return "BEFORE_BOUNDARY"


def oos_boundary_guard(ops: list[dict[str, str]], cyc: list[dict[str, str]]) -> dict[str, Any]:
    """EXP-C3 boundary semantics: open/entry < boundary, close/exit <= boundary.

    * decision_ms is a bar CLOSE stamp (Program.cs records H1 opportunities with decision_ms = closeTime, and
      closeTime = OpenMs + Hour; the loop keeps `closeTime <= endMs`). A decision with decision_ms == boundary is the
      close of the last Dev H1 bar only if it is on the H1 path (path == "H1") and hour-aligned. Such rows are Dev.
    * a decision == boundary on path "SUB" is the close of the last Dev sub-hour bar (an M5 close <= endMs) -> accepted.
    * a decision == boundary on any other/unknown path, or not aligned to its bar grid, is NOT accepted -> offending.
    * exit_ms == boundary is a close at the boundary (e.g. END_OF_WINDOW) -> allowed, as in EXP-C3.
    * entry_ms == boundary is an open AT the boundary -> offending (EXP-C3 requires open < boundary).
    * anything strictly after the boundary is offending (AFTER_BOUNDARY).
    The returned diagnostic contains only counts and relation labels, never row contents.
    """
    d = {"schema": "mxm.expq1.oos_boundary_guard.v1", "boundaryUtc": OOS_BOUNDARY_UTC,
         "rule": "EXP-C3: open/entry < boundary, close/exit/decision-close <= boundary; decision == boundary accepted as H1 close of the last Dev bar or SUB close of the last Dev sub-hour (M5) bar",
         "decisionsEqualBoundaryAcceptedH1Close": 0, "decisionsEqualBoundaryAcceptedSubClose": 0, "decisionsEqualBoundaryRejectedNonH1": 0, "decisionsAfterBoundary": 0,
         "exitsEqualBoundaryAccepted": 0, "exitsAfterBoundary": 0,
         "entriesEqualBoundary": 0, "entriesAfterBoundary": 0, "unparsableRows": 0}
    relations: dict[str, set[str]] = {}

    def flag(kind: str, rel: str) -> None:
        relations.setdefault(kind, set()).add(rel)

    for o in ops:
        try:
            ms = int(o["decision_ms"])
        except (KeyError, TypeError, ValueError):
            d["unparsableRows"] += 1
            flag("decision", "UNPARSABLE")
            continue
        rel = _classify(ms)
        if rel == "AFTER_BOUNDARY":
            d["decisionsAfterBoundary"] += 1
            flag("decision", rel)
        elif rel == "EQUAL_BOUNDARY":
            path = (o.get("path") or "").strip()
            # H1 close: closeTime = OpenMs + Hour (hour-aligned).
            # SUB close: ProcessM5Window iterates `for (var c = firstClose; c <= toInclusive; c += M5)` and the final window is
            # capped at Math.Min(endMs, ...), so a SUB stamp is an M5 close (5-minute aligned) and can be at most endMs.
            if path == "H1" and ms % H1_MS == 0:
                d["decisionsEqualBoundaryAcceptedH1Close"] += 1
            elif path == "SUB" and ms % M5_MS == 0:
                d["decisionsEqualBoundaryAcceptedSubClose"] += 1
            else:
                d["decisionsEqualBoundaryRejectedNonH1"] += 1
                flag("decision", "EQUAL_BOUNDARY_NOT_DEV_BAR_CLOSE")
    for c in cyc:
        try:
            xm = int(c["exit_ms"])
        except (KeyError, TypeError, ValueError):
            d["unparsableRows"] += 1
            flag("exit", "UNPARSABLE")
            xm = None
        if xm is not None:
            rel = _classify(xm)
            if rel == "AFTER_BOUNDARY":
                d["exitsAfterBoundary"] += 1
                flag("exit", rel)
            elif rel == "EQUAL_BOUNDARY":
                d["exitsEqualBoundaryAccepted"] += 1
        raw_entry = c.get("entry_ms")
        # PR1282-m1: a missing, empty or blank entry_ms cannot prove entry < boundary -> fail closed (UNPARSABLE).
        if raw_entry is None or (isinstance(raw_entry, str) and raw_entry.strip() == ""):
            d["unparsableRows"] += 1
            flag("entry", "UNPARSABLE")
            continue
        try:
            em = int(raw_entry)
        except (TypeError, ValueError):
            d["unparsableRows"] += 1
            flag("entry", "UNPARSABLE")
            continue
        rel = _classify(em)
        if rel == "AFTER_BOUNDARY":
            d["entriesAfterBoundary"] += 1
            flag("entry", rel)
        elif rel == "EQUAL_BOUNDARY":
            d["entriesEqualBoundary"] += 1
            flag("entry", rel)
    d["offending"] = bool(relations)
    d["offendingByKind"] = {k: sorted(v) for k, v in sorted(relations.items())}
    allrel = set().union(*relations.values()) if relations else set()
    eq = bool(allrel & {"EQUAL_BOUNDARY", "EQUAL_BOUNDARY_NOT_DEV_BAR_CLOSE"})
    after = "AFTER_BOUNDARY" in allrel
    d["relation"] = ("NONE" if not allrel else "EQUAL_AND_AFTER_BOUNDARY" if (eq and after) else "AFTER_BOUNDARY" if after
                     else "EQUAL_BOUNDARY" if eq else "UNPARSABLE")
    d["sealedRowsPublished"] = False
    return d


_FILLED_ID = re.compile(r"FILLED:[^|:\s]+")


def _public_reason(value: str) -> str:
    """PR1282-M1: the native recorder writes FILLED:<positionId> (ExpQ1PassiveRecorder.Admit). Public aggregate counters
    keep only the FILLED marker, never the per-trade position id. Applied to every published reason/path key."""
    return _FILLED_ID.sub("FILLED", value)


def monthly_decision_counters(ops: list[dict[str, str]], cyc: list[dict[str, str]]) -> dict[str, Any]:
    """PASSIVE aggregate: per calendar month (UTC) counts of recorded opportunity outcomes. Reads the already written
    private recorder ledger after the native run; feeds nothing back. Publishes counts only (no per-trade rows).
    Months are keyed by the decision month for opportunities and by the exit month for closed cycles."""
    out: dict[str, Any] = {}

    def month(ms: int) -> str:
        return datetime.fromtimestamp(ms / 1000, timezone.utc).strftime("%Y-%m")

    def bucket(m: str) -> dict[str, Any]:
        return out.setdefault(m, {"opportunities": 0, "byPath": {}, "filled": 0, "finalReason": {}, "executiveReason": {},
                                  "reasonTrail": {}, "closedCyclesByExitMonth": 0, "entriesByEntryMonth": 0})

    for o in ops:
        try:
            ms = int(o["decision_ms"])
        except (KeyError, TypeError, ValueError):
            continue
        b = bucket(month(ms))
        b["opportunities"] += 1
        pth = _public_reason((o.get("path") or "").strip() or "UNKNOWN")
        b["byPath"][pth] = b["byPath"].get(pth, 0) + 1
        if (o.get("position_id") or "").strip():
            b["filled"] += 1
        fr = _public_reason((o.get("final_reason") or "").strip() or "NO_FINAL_REASON")
        b["finalReason"][fr] = b["finalReason"].get(fr, 0) + 1
        er = (o.get("executive_reason") or "").strip()
        if er:
            key = _public_reason(((o.get("executive_action") or "").strip() + ":" + er).strip(":"))
            b["executiveReason"][key] = b["executiveReason"].get(key, 0) + 1
        for r in (o.get("reason_trail") or "").split("|"):
            r = r.strip()
            r = _public_reason(r)  # PR1282-M1: FILLED:<id> -> FILLED (count the fill, drop the position id)
            if r:
                b["reasonTrail"][r] = b["reasonTrail"].get(r, 0) + 1
    for c in cyc:
        try:
            bucket(month(int(c["exit_ms"])))["closedCyclesByExitMonth"] += 1
        except (KeyError, TypeError, ValueError):
            pass
        try:
            bucket(month(int(c["entry_ms"])))["entriesByEntryMonth"] += 1
        except (KeyError, TypeError, ValueError):
            pass
    for b in out.values():
        for k in ("byPath", "finalReason", "executiveReason", "reasonTrail"):
            b[k] = dict(sorted(b[k].items()))
    return {"schema": "mxm.expq1.monthly_decision_counters.v1", "passive": True, "decisionChanging": False,
            "note": "aggregate counts only; a FILLED marker carrying a position id is normalized to FILLED in byPath, finalReason, executiveReason and reasonTrail (per-trade ids never public)",
            "months": dict(sorted(out.items()))}


def arm_metrics(ledgers: Path, native_summary: dict) -> dict[str, Any]:
    ops = _rows(ledgers / "exp_q1_opportunities.csv")
    cyc = _rows(ledgers / "cycles.csv")
    ex = _rows(ledgers / "exp_q1_executed.csv")
    guard = oos_boundary_guard(ops, cyc)
    if guard["offending"]:
        raise OosRowSeen(guard)
    matured = [(int(o["decision_ms"]), float(o["shadow_net_bps"])) for o in ops if o["shadow_matured"] == "1"]
    executed = [o for o in ops if o["position_id"]]
    s_e = [(int(o["decision_ms"]), float(o["shadow_net_bps"])) for o in executed if o["shadow_matured"] == "1"]
    x_e = [(int(o["decision_ms"]), float(o["executed_net_bps"])) for o in executed if o["executed_net_bps"]]
    paired = [(int(o["decision_ms"]), float(o["executed_net_bps"]) - float(o["shadow_net_bps"]))
              for o in executed if o["shadow_matured"] == "1" and o["executed_net_bps"]]
    b_se = block_bootstrap(s_e, _mean)
    b_xe = block_bootstrap(x_e, _mean)
    b_pair = block_bootstrap(paired, _mean)
    s_all, se, xe = _mean([v for _, v in matured]), _mean([v for _, v in s_e]), _mean([v for _, v in x_e])
    net_eur = sum(float(c["net_eur"]) for c in cyc)
    gross_eur = sum(float(c["gross_mid_eur"]) for c in cyc)
    swap_eur = sum(float(c["swap_eur"]) for c in cyc)
    return {
        "opportunities": len(ops), "shadowMatured": len(matured), "executedPositions": len(executed), "closedLegs": len(cyc),
        "S_all_bps": s_all, "S_E_bps": se, "X_E_bps": xe,
        "selection_bps": None if se is None or s_all is None else se - s_all,
        "execution_bps": _mean([v for _, v in paired]),
        "S_E_ci95": _ci(b_se), "X_E_ci95": _ci(b_xe), "execution_ci95": _ci(b_pair),
        "p_S_E_ge_2": None if not b_se else sum(1 for v in b_se if v >= 2.0) / len(b_se),
        "p_execution_ge_0": None if not b_pair else sum(1 for v in b_pair if v >= 0.0) / len(b_pair),
        "nativeNetEur": net_eur, "nativeGrossEur": gross_eur, "nativeSwapEur": swap_eur,
        "executedOpportunityRotations": _find(native_summary, "executedOpportunityRotations"),
        "maxContinuousDrawdownFraction": _find(native_summary, "maxContinuousDrawdownFraction"),
        "expQ1Arms": native_summary.get("expQ1Arms"),
        "oosBoundaryGuard": {k: v for k, v in guard.items() if k != "offending"},
        "monthlyDecisionCounters": monthly_decision_counters(ops, cyc),
    }


def id_decomposition(ref: Path, alt: Path) -> dict[str, Any]:
    """Per-ID universe displacement alt vs ref on executed opportunity keys (native NET EUR per ID)."""
    def net_by_key(d: Path):
        ex = {r["position_id"]: float(r["net_eur"]) for r in _rows(d / "exp_q1_executed.csv")}
        return {o["opp_key"]: ex.get(o["position_id"], 0.0) for o in _rows(d / "exp_q1_opportunities.csv") if o["position_id"]}
    a, b = net_by_key(ref), net_by_key(alt)
    common, removed, added = a.keys() & b.keys(), a.keys() - b.keys(), b.keys() - a.keys()
    return {"common": len(common), "removed": len(removed), "added": len(added),
            "commonNetRefEur": sum(a[k] for k in common), "commonNetAltEur": sum(b[k] for k in common),
            "removedNetRefEur": sum(a[k] for k in removed), "addedNetAltEur": sum(b[k] for k in added),
            "deltaNetEur": sum(b.values()) - sum(a.values())}


MATERIAL_EUR = 2.0
DEGRADATION_EUR = -10.0
CENT_EUR = 0.005
OLD_SYMBOLS_EX_HK50 = tuple(s for s in ROSTER_17 if s != "HK50")
H2_ORIGINAL_RUN = "51615752833"


def public_arm_aggregates(arm_eval: dict[str, Any], native_summary: dict[str, Any]) -> dict[str, Any]:
    """PUBLIC aggregate inputs for the corrected displacement reading (Q-U1 old symbols, Q-BRK). Never per-trade."""
    per = arm_eval.get("perSymbol") or {}
    per_net = {k: float(v["netEur"]) for k, v in per.items() if isinstance(v, dict) and v.get("netEur") is not None}
    eth = per.get("ETHUSD") or {}
    eth_partials = None
    if eth.get("cycles") is not None and eth.get("hard21EligibleCycles") is not None:
        # partial reductions are excluded from HARD21 (partialReductionsExcludedFromHard21 = true)
        eth_partials = int(eth["cycles"]) - int(eth["hard21EligibleCycles"])
    dec = arm_eval.get("decisions") if isinstance(arm_eval.get("decisions"), dict) else None
    if dec is None or "ADMIT_BREAKER_MIN_VOLUME" not in dec:
        dec = native_summary.get("decisions") if isinstance(native_summary.get("decisions"), dict) else {}
    admit, brk = dec.get("ADMIT"), dec.get("ADMIT_BREAKER_MIN_VOLUME")
    share = None
    if admit is not None and brk is not None and (int(admit) + int(brk)) > 0:
        share = int(brk) / (int(admit) + int(brk))
    return {"perSymbolNetEur": per_net, "ethPartials": eth_partials, "breakerMinVolumeShare": share,
            "admit": admit, "admitBreakerMinVolume": brk}


def h2_original_rule(m: dict[str, dict], dec: dict[str, dict]) -> bool:
    """The ORIGINAL preregistered H2 exactly as coded at 77d82998 (run 51615752833). Never changed."""
    c, cp, bp = m["C_control_25"], m["Cp_info_new8"], m["Bp_info_new8_hk50"]
    d_old = dec["C_vs_Bp"]
    return (abs(cp["nativeNetEur"] - bp["nativeNetEur"]) <= 2.0 and c["nativeNetEur"] - cp["nativeNetEur"] <= -10.0
            and d_old["removedNetRefEur"] - d_old["addedNetAltEur"] != 0.0
            and abs(d_old["commonNetAltEur"] - d_old["commonNetRefEur"]) >= 0.5 * abs(c["nativeNetEur"] - bp["nativeNetEur"]))


def _tri_and(*xs):
    if any(x is False for x in xs):
        return False
    return None if any(x is None for x in xs) else True


def displacement_reading_corrected(m: dict[str, dict], dec: dict[str, dict],
                                  pub: dict[str, dict[str, Any]] | None) -> dict[str, Any]:
    """Corrected H2 reading for FUTURE runs: displacement judged by Q-U1..Q-U4 and Q-BRK (protocol section 5.3).

    Descriptive only (no p-value, not in the BH family). Native EUR. H2_original = false is never read as
    absence of displacement. Does not apply retroactively to run 51615752833.
    """
    c, cp, bp = m["C_control_25"]["nativeNetEur"], m["Cp_info_new8"]["nativeNetEur"], m["Bp_info_new8_hk50"]["nativeNetEur"]
    d = dec["C_vs_Bp"]
    pub = pub or {}
    pc, pcp, pbp = (pub.get(k) or {} for k in ("C_control_25", "Cp_info_new8", "Bp_info_new8_hk50"))
    # Q-U1: C - B'
    d_u1 = c - bp
    id_share = abs(d["commonNetAltEur"] - d["commonNetRefEur"]) + abs(d["removedNetRefEur"])
    id_cond = id_share >= 0.5 * abs(d_u1)
    old_delta = None
    if pc.get("perSymbolNetEur") and pbp.get("perSymbolNetEur"):
        old_delta = {s: pc["perSymbolNetEur"].get(s, 0.0) - pbp["perSymbolNetEur"].get(s, 0.0) for s in OLD_SYMBOLS_EX_HK50}
    old_material = None if old_delta is None else any(abs(v) >= MATERIAL_EUR for v in old_delta.values())
    qu1 = {"deltaNetEur_C_minus_Bp": d_u1, "monetaryDegradationReplicated": d_u1 <= DEGRADATION_EUR,
           "idDisplacementShareEur": id_share, "idDisplacementAtLeastHalf": id_cond,
           "oldSymbolsDeltaNetEur_C_minus_Bp": old_delta, "oldSymbolsMaterial": old_material,
           "displacementIdentified": _tri_and(id_cond, old_material)}
    # Q-U2: C' - B' (HK50 monetary effect incl. induced displacement)
    d_u2 = cp - bp
    qu2 = {"deltaNetEur_Cp_minus_Bp": d_u2, "hk50Material": abs(d_u2) > MATERIAL_EUR,
           "hk50PerSymbolNetEur_Cp": (pcp.get("perSymbolNetEur") or {}).get("HK50")}
    # Q-U3: C - C' (7 new stocks + USDHKD)
    d_u3 = c - cp
    qu3 = {"deltaNetEur_C_minus_Cp": d_u3, "new7Material": abs(d_u3) > MATERIAL_EUR}
    # Q-U4: additivity, exact to the cent
    resid = (d_u3 + d_u2) - d_u1  # identically 0 from the three arm NETs; kept as an explicit record
    checks = {"armNetIdentity": abs(resid) < CENT_EUR}
    # non-tautological cross-checks: per-ID decomposition and public perSymbol sums must reproduce the arm-NET contrasts
    for key, want in (("C_vs_Bp", d_u1), ("C_vs_Cp", d_u3)):
        if key in dec and dec[key].get("deltaNetEur") is not None:
            # Sign convention: id_decomposition(C, alt).deltaNetEur = sum(alt) - sum(C) = NET(alt) - NET(C).
            # want is the arm-NET contrast C - alt, so compare like with like: -(alt - C) == C - alt.
            checks["idDecomposition_" + key] = abs(-dec[key]["deltaNetEur"] - want) < CENT_EUR
    def _psum(x):
        return sum(x["perSymbolNetEur"].values()) if x.get("perSymbolNetEur") else None
    sc, scp, sbp = _psum(pc), _psum(pcp), _psum(pbp)
    if None not in (sc, scp, sbp):
        checks["perSymbolSum_C_vs_Bp"] = abs((sc - sbp) - d_u1) < CENT_EUR
        checks["perSymbolSum_Cp_vs_Bp"] = abs((scp - sbp) - d_u2) < CENT_EUR
        checks["perSymbolSum_C_vs_Cp"] = abs((sc - scp) - d_u3) < CENT_EUR
    qu4_ok = all(checks.values())
    qu4 = {"residualEur": resid, "checks": checks, "exactToCent": qu4_ok}
    # Q-BRK: breaker min-volume share monotone B' < C' <= C and ETH partials inverse
    sh = [x.get("breakerMinVolumeShare") for x in (pbp, pcp, pc)]
    ep = [x.get("ethPartials") for x in (pbp, pcp, pc)]
    mono = None if None in sh else (sh[0] < sh[1] <= sh[2])
    inv = None if None in ep else (ep[0] > ep[1] >= ep[2])
    qubrk = {"breakerMinVolumeShare": {"Bp": sh[0], "Cp": sh[1], "C": sh[2]},
             "ethPartials": {"Bp": ep[0], "Cp": ep[1], "C": ep[2]},
             "shareMonotone": mono, "ethPartialsInverse": inv, "supportsBreakerChannel": _tri_and(mono, inv),
             "confirmsAtTransactionLevel": False,
             "note": "support only; per-ID sealed and attribution key lacks path/family (IA3-i3)"}
    if not qu4_ok:
        verdict = "QU4_ADDITIVITY_FAILED_STOP"
    elif qu1["displacementIdentified"] is True:
        verdict = "DISPLACEMENT_IDENTIFIED"
    elif qu1["displacementIdentified"] is None:
        verdict = "DISPLACEMENT_UNDETERMINED_PUBLIC_PERSYMBOL_MISSING"
    elif qu1["monetaryDegradationReplicated"]:
        verdict = "MONETARY_DEGRADATION_REPLICATED_DISPLACEMENT_NOT_IDENTIFIED_BY_QU1"
    else:
        verdict = "NO_REPLICATED_MONETARY_DEGRADATION_AT_PREREGISTERED_THRESHOLD"
    return {"rule": "H2_CORRECTED_QU1_QU4_QBRK", "appliesTo": "future EXP-Q1 evaluations only",
            "retroactiveToRun": None, "descriptive": True, "pValue": None,
            "Q_U1": qu1, "Q_U2": qu2, "Q_U3": qu3, "Q_U4": qu4, "Q_BRK": qubrk,
            "displacementVerdict": verdict,
            "components": {"hk50Material_QU2": qu2["hk50Material"], "new7Material_QU3": qu3["new7Material"]},
            "reading": "H2_original = false does NOT mean absence of displacement; displacement is judged by Q-U1..Q-U4 and Q-BRK",
            "economicStatus": "UNDEMONSTRATED"}


def preregistered_decisions(m: dict[str, dict], dec: dict[str, dict],
                            pub: dict[str, dict[str, Any]] | None = None) -> dict[str, Any]:
    c, cp, bp, d = m["C_control_25"], m["Cp_info_new8"], m["Bp_info_new8_hk50"], m["D_residual_horizon"]
    q = bh([c["p_S_E_ge_2"], c["p_execution_ge_0"], None])
    h0 = c["S_E_ci95"][1] is not None and c["S_E_ci95"][1] < 2.0
    h1 = (c["S_E_bps"] is not None and c["S_E_bps"] > 5.0 and c["S_E_ci95"][0] is not None and c["S_E_ci95"][0] > 0.0
          and c["X_E_bps"] is not None and c["X_E_bps"] < 0.0 and q[1] is not None and q[1] <= 0.05)
    h2 = h2_original_rule(m, dec)  # UNCHANGED original rule (run 51615752833)
    rot_c, rot_d = c.get("executedOpportunityRotations") or 0, d.get("executedOpportunityRotations") or 0
    return {"bh_m3_q": {"H0": q[0], "H1": q[1], "H2": q[2]},
            "H0_no_executable_alpha": h0, "H1_execution_destroys_alpha": h1, "H2_universe_displacement": h2,
            "D_rotations_zero_both": rot_c == 0 and rot_d == 0,
            "D_material": (rot_c > 0 or rot_d > 0) and abs(d["nativeNetEur"] - c["nativeNetEur"]) > 2.0,
            "note": "H2 uses B' (25-symbol run, NEW_8+HK50 informational) as in-run 17-symbol monetary proxy; deterministic thresholds, no p-value",
            # separation: original preregistered H2 (as run by 51615752833) vs corrected reading for future runs
            "H2_original": {"rule": "H2_ORIGINAL_PREREGISTERED_77d82998", "value": h2,
                            "run": H2_ORIGINAL_RUN,
                            "reading": "H2_original = false does NOT mean absence of displacement"},
            "H2_corrected": displacement_reading_corrected(m, dec, pub)}


def _econ(arm_eval: dict[str, Any]) -> dict[str, Any]:
    """Public native aggregates of one arm, kept separate: BRUT, costs, swap, NET, equity, DD, HARD21, recurrence."""
    pnl = arm_eval.get("pnl") or {}
    f = lambda k: None if pnl.get(k) is None else float(pnl[k])
    costs = None
    if all(f(k) is not None for k in ("spreadCostEur", "commissionEur", "slippageEur")):
        costs = f("spreadCostEur") + f("commissionEur") + f("slippageEur")
    per = arm_eval.get("perSymbol") or {}
    monthly = arm_eval.get("monthly") or {}
    dd = ((arm_eval.get("drawdown") or {}).get("dualCertification") or {})
    cons = arm_eval.get("consistency") or {}
    h21 = arm_eval.get("hard21") or {}
    cap = arm_eval.get("capital") or {}
    return {
        "grossMidEur_BRUT": f("grossMidEur"), "costsSpreadCommissionSlippageEur": costs, "swapEur": f("swapEur"),
        "netEur_NET": f("netEur"),
        "finalBalanceEur": None if cap.get("finalBalanceEur") is None else float(cap["finalBalanceEur"]),
        "maxContinuousDrawdownFraction": (arm_eval.get("drawdown") or {}).get("maxContinuousDrawdownFraction"),
        "ddCertifiedBelow30Pct": dd.get("ddCertifiedBelow30Pct"),
        "hard21WeeksWithAtLeast21": h21.get("weeksWithAtLeast21ClosedCycles"), "hard21EligibleWeeks": h21.get("eligibleWeeks"),
        "inactiveMonths": cons.get("inactiveMonths"), "positiveMonths": cons.get("positiveMonths"),
        "weeksPositiveNet": cons.get("weeksPositiveNet"),
        "closedCycles": (arm_eval.get("cycles") or {}).get("closed"),
        "monthlyClosedCycles": {m: v.get("cycles") for m, v in monthly.items()},
        "perSymbol": {k: {"cycles": v.get("cycles"), "grossMidEur": float(v["grossMidEur"]), "netEur": float(v["netEur"]),
                          "winRate": v.get("winRate")} for k, v in per.items() if isinstance(v, dict)},
        "evaluatedSymbols": sorted((arm_eval.get("aggregation") or {}).get("symbols") or []),
    }


def next_dev_reading(stage: Path, out: Path, summaries: dict[str, Any]) -> dict[str, Any]:
    """Descriptive contrasts of the opt-in next Dev arms vs C. No verdict, no promotion. Economic UNDEMONSTRATED."""
    ev = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text())
          for aid in ["C_control_25"] + [a["arm_id"] for a in NEXT_DEV_ARMS]}
    econ = {aid: _econ(e) for aid, e in ev.items()}
    sha = lambda aid: hashlib.sha256((stage / aid / "cycles.csv").read_bytes()).hexdigest()
    control = {"decisionDigestC": _find(summaries["C_control_25"], "decisionDigestSha256"),
               "decisionDigestN0": _find(summaries["N0_C_control_25"], "decisionDigestSha256"),
               "cyclesShaC": sha("C_control_25"), "cyclesShaN0": sha("N0_C_control_25")}
    control["identical"] = (control["decisionDigestC"] == control["decisionDigestN0"] and control["cyclesShaC"] == control["cyclesShaN0"])
    if not control["identical"]:
        raise SystemExit("MXM_EXP_Q1_NEXT_DEV_CONTROL_NOT_REPRODUCED")

    def delta(aid: str) -> dict[str, Any]:
        a, c = econ[aid], econ["C_control_25"]
        g = lambda k: None if a[k] is None or c[k] is None else a[k] - c[k]
        return {"deltaGrossEur_BRUT": g("grossMidEur_BRUT"), "deltaCostsEur": g("costsSpreadCommissionSlippageEur"),
                "deltaSwapEur": g("swapEur"), "deltaNetEur_NET": g("netEur_NET")}

    contrasts = {aid: delta(aid) for aid in ("N1_roster17_real", "N2_C_hk50_info", "N3_C_hk50_pltr_info")}
    n2, n3 = econ["N2_C_hk50_info"], econ["N3_C_hk50_pltr_info"]
    contrasts["N3_minus_N2_pltr_given_hk50_info"] = {
        k.replace("delta", "delta"): (None if n3[k] is None or n2[k] is None else n3[k] - n2[k])
        for k in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur", "netEur_NET")}
    return {"schema": "mxm.expq1.next_dev.v1", "optIn": True, "window": DEV_WINDOW,
            "arms": {a["arm_id"]: a["role"] for a in NEXT_DEV_ARMS},
            "residualHorizonAblationRepeated": False,
            "controlReproduction": control, "economics": econ, "contrastsVsC": contrasts,
            "reference": {"C3_17_digest": "c5d6d004 (run 50721079468 arm0_control)",
                          "note": "N1 is compared with the authentic C3-17 reference only descriptively"},
            "reading": "descriptive only; no KILL verdict; economic UNDEMONSTRATED",
            "verdict_epistemic": "UNDEMONSTRATED"}


def _d2_infeasible_fraction(t: dict[str, Any]) -> float | None:
    keys = ("infeasibleAtMinLotExcluded", "registered", "duplicatePendingSkipped", "invalidSkipped", "capacitySkipped")
    if any(t.get(k) is None for k in keys):
        return None
    tot = sum(int(t[k]) for k in keys)
    return None if tot == 0 else int(t["infeasibleAtMinLotExcluded"]) / tot


def r1_pair_reading(stage: Path, out: Path, summaries: dict[str, Any], with_d2: bool = False) -> dict[str, Any]:
    """Paired descriptive reading N1 vs N1+R1 (and N1+R1+D2 on opt-in). No verdict, no promotion. Economic UNDEMONSTRATED."""
    ids = [a["arm_id"] for a in R1_PAIR_ARMS] + ([a["arm_id"] for a in R1_PAIR_D2_ARMS] if with_d2 else [])
    ev = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    econ = {aid: _econ(e) for aid, e in ev.items()}
    ctl, trt = summaries["R1_N1_control"], summaries["R1_N1_cycle_feed"]
    if "remediationR1" in ctl or "remediationR1" not in trt:
        raise SystemExit("MXM_R1_PAIR_FLAG_NOT_ISOLATED")
    if "remediationD2" in ctl or "remediationD2" in trt:
        raise SystemExit("MXM_R1_PAIR_D2_FLAG_NOT_ISOLATED")
    sha = lambda aid: hashlib.sha256((stage / aid / "cycles.csv").read_bytes()).hexdigest()
    control = {"decisionDigestControl": _find(ctl, "decisionDigestSha256"), "cyclesShaControl": sha("R1_N1_control"),
               "decisionDigestR1": _find(trt, "decisionDigestSha256"), "cyclesShaR1": sha("R1_N1_cycle_feed")}
    if "N1_roster17_real" in summaries:
        control["decisionDigestN1"] = _find(summaries["N1_roster17_real"], "decisionDigestSha256")
        control["cyclesShaN1"] = sha("N1_roster17_real")
        control["controlReproducesN1"] = (control["decisionDigestN1"] == control["decisionDigestControl"]
                                          and control["cyclesShaN1"] == control["cyclesShaControl"])
        if not control["controlReproducesN1"]:
            raise SystemExit("MXM_R1_PAIR_CONTROL_NOT_REPRODUCED")
    def dlt(x: str, y: str) -> dict[str, Any]:
        a, c = econ[x], econ[y]
        g = lambda k: None if a[k] is None or c[k] is None else a[k] - c[k]
        return {"deltaGrossEur_BRUT": g("grossMidEur_BRUT"), "deltaCostsEur": g("costsSpreadCommissionSlippageEur"),
                "deltaSwapEur": g("swapEur"), "deltaNetEur_NET": g("netEur_NET"), "deltaClosedCycles": g("closedCycles")}
    extra: dict[str, Any] = {}
    if with_d2:
        d2id = R1_PAIR_D2_ARMS[0]["arm_id"]
        d2s = summaries[d2id]
        if "remediationR1" not in d2s or "remediationD2" not in d2s:
            raise SystemExit("MXM_R1_PAIR_D2_FLAG_NOT_ISOLATED")
        # IA-1283-i1: D2 counterfactual outcomes are not cycles.csv rows, so the per-trade OOS guard cannot see them.
        # Their latest exit must be at or before the Dev end (exit exactly at the boundary is allowed; later is OOS).
        d2t = d2s.get("remediationD2") or {}
        mx = d2t.get("maxOutcomeExitUtcMs")
        if mx is not None and int(mx) > OOS_BOUNDARY_MS:
            raise SystemExit("MXM_R1_PAIR_D2_OUTCOME_AFTER_DEV_END")
        if "maxOutcomeExitUtcMs" not in d2t:
            raise SystemExit("MXM_R1_PAIR_D2_MAX_OUTCOME_EXIT_MISSING")
        control["decisionDigestR1D2"] = _find(d2s, "decisionDigestSha256")
        control["cyclesShaR1D2"] = sha(d2id)
        extra = {"deltaR1D2MinusControl": dlt(d2id, "R1_N1_control"), "deltaR1D2MinusR1": dlt(d2id, "R1_N1_cycle_feed"),
                 "d2Telemetry": d2s.get("remediationD2"),
                 "d2MaxOutcomeExitUtc": d2t.get("maxOutcomeExitUtc"), "d2MaxOutcomeExitWithinDev": True,
                 "d2InfeasibleAtMinLotExcluded": d2t.get("infeasibleAtMinLotExcluded"),
                 "d2InfeasibleFraction": _d2_infeasible_fraction(d2t)}
    rep = {"schema": "mxm.remediation.r1.pair.v1", "optIn": True, "window": DEV_WINDOW,
            "arms": {x["arm_id"]: x["role"] for x in R1_PAIR_ARMS + (R1_PAIR_D2_ARMS if with_d2 else ())},
            "control": control, "economics": econ,
            "deltaR1MinusControl": dlt("R1_N1_cycle_feed", "R1_N1_control"),
            "r1Telemetry": trt.get("remediationR1"),
            "reading": "descriptive only; single paired Dev measurement; no KILL/promotion verdict; economic UNDEMONSTRATED",
            "verdict_epistemic": "UNDEMONSTRATED"}
    if with_d2:
        rep["d2Extension"] = extra
    return rep


def run_native_arms(work: Path, out: Path, window: str = DEV_WINDOW, next_dev_arms: bool = False,
                    r1_pair: bool = False, r1_pair_d2: bool = False,
                    exp_s1_passive: bool = False, exp_ab_2x2: bool = False,
                    exp_ab_c1_combined: bool = False, exp_ab_c1_v1v2: bool = False,
                    exp_universe_supplement_dev: bool = False, exp_ab_c1_v3: bool = False,
                    exp_ab_c1_v4: bool = False, exp_ed60_forensic: bool = False, exp_ab_c1_v5: bool = False,
                    exp_ab_c1_v6: bool = False) -> dict[str, Any]:
    assert_dev_window(window)
    # EXP-AB+C1 V6: requires EXP-UX (+ V1/V2) and is exclusive with every other EXP-AB / ED60 / V5 opt-in (checked first, fail-closed)
    if exp_ab_c1_v6 and (exp_ab_2x2 or exp_ab_c1_combined or exp_ab_c1_v3 or exp_ab_c1_v4 or exp_ed60_forensic or exp_ab_c1_v5):
        raise SystemExit("MXM_EXP_AB_C1_V6_EXCLUDES_PRIOR_EXP_AB_ED60_AND_V5_OPT_INS")
    if exp_ab_c1_v6 and not (exp_universe_supplement_dev and exp_ab_c1_v1v2):
        raise SystemExit("MXM_EXP_AB_C1_V6_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV")
    # EXP-AB+C1 V5: requires EXP-UX (+ V1/V2) and is exclusive with every other EXP-AB / ED60 opt-in (checked first, fail-closed)
    if exp_ab_c1_v5 and (exp_ab_2x2 or exp_ab_c1_combined or exp_ab_c1_v3 or exp_ab_c1_v4 or exp_ed60_forensic):
        raise SystemExit("MXM_EXP_AB_C1_V5_EXCLUDES_PRIOR_EXP_AB_AND_ED60_OPT_INS")
    if exp_ab_c1_v5 and not (exp_universe_supplement_dev and exp_ab_c1_v1v2):
        raise SystemExit("MXM_EXP_AB_C1_V5_REQUIRES_EXP_UNIVERSE_SUPPLEMENT_DEV")
    # ED60 forensic: exclusive with EVERY prior EXP-AB / EXP-UX opt-in (checked first, fail-closed)
    if exp_ed60_forensic and (exp_ab_2x2 or exp_ab_c1_combined or exp_ab_c1_v1v2 or exp_ab_c1_v3 or exp_ab_c1_v4 or exp_universe_supplement_dev):
        raise SystemExit("MXM_EXP_ED60_FORENSIC_EXCLUDES_PRIOR_EXP_AB_AND_EXP_UX_OPT_INS")
    # EXP-AB+C1 V4: exclusive with EVERY prior EXP-AB / EXP-UX opt-in (checked first, fail-closed)
    if exp_ab_c1_v4 and (exp_ab_2x2 or exp_ab_c1_combined or exp_ab_c1_v1v2 or exp_ab_c1_v3 or exp_universe_supplement_dev):
        raise SystemExit("MXM_EXP_AB_C1_V4_EXCLUDES_PRIOR_EXP_AB_AND_EXP_UX_OPT_INS")
    if exp_ab_c1_v3 and exp_universe_supplement_dev:
        raise SystemExit("MXM_EXP_AB_C1_V3_EXCLUDES_EXP_UNIVERSE_SUPPLEMENT_DEV")
    if exp_universe_supplement_dev and not exp_ab_c1_v1v2:
        raise SystemExit("MXM_EXP_UX_UNIVERSE_SUPPLEMENT_REQUIRES_EXP_AB_C1_V1V2")
    if exp_universe_supplement_dev and (next_dev_arms or r1_pair or r1_pair_d2 or exp_s1_passive or exp_ab_2x2 or exp_ab_c1_combined):
        raise SystemExit("MXM_EXP_UX_UNIVERSE_SUPPLEMENT_EXCLUDES_OTHER_OPT_INS")
    ux_universe = _exp_ux_validate_staged_universe(work) if exp_universe_supplement_dev else None
    # EXP-DEV warm-up prefix (opt-in via the workflow plan, default OFF): inert unless the plan enables it.
    from research import mxm_wave2_custody_eval as _w2e
    # ED60 forensic and the EXP-DEV warm-up prefix are MUTUALLY EXCLUSIVE (not composable): both enabled = fail-closed.
    if exp_ed60_forensic and _w2e.load_plan().get("expDevWarmupPrefixEnabled", False) is not False:
        raise SystemExit("MXM_EXP_ED60_FORENSIC_EXCLUDES_WARMUP_PREFIX")
    wp_ids = _w2e.warmup_prefix_request(_w2e.load_plan())
    if wp_ids is not None and window != DEV_WINDOW:
        raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_DEV_ONLY_VIOLATION")
    if wp_ids is not None and exp_ab_c1_v5:  # the V5 P0 control reference (51958373101) has no warm-up prefix
        raise SystemExit("MXM_EXP_AB_C1_V5_EXCLUDES_WARMUP_PREFIX")
    if wp_ids is not None and exp_ab_c1_v6:  # the V6 P0 references (51993046785) have no warm-up prefix
        raise SystemExit("MXM_EXP_AB_C1_V6_EXCLUDES_WARMUP_PREFIX")
    wp_arms: dict[str, Any] = {}
    if exp_ab_c1_combined and exp_ab_2x2:
        raise SystemExit("MXM_EXP_AB_C1_COMBINED_EXCLUDES_EXP_AB_2X2")
    if exp_ab_c1_v1v2 and (exp_ab_2x2 or exp_ab_c1_combined):
        raise SystemExit("MXM_EXP_AB_C1_V1V2_EXCLUDES_EXP_AB_2X2_AND_COMBINED")
    if exp_ab_c1_v3 and (exp_ab_2x2 or exp_ab_c1_combined or exp_ab_c1_v1v2):
        raise SystemExit("MXM_EXP_AB_C1_V3_EXCLUDES_EXP_AB_2X2_COMBINED_AND_V1V2")
    if r1_pair_d2 and not r1_pair:
        raise SystemExit("MXM_R1_PAIR_D2_REQUIRES_R1_PAIR")
    work, out = work.resolve(), out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    stage = work / "exp-q1-arm-ledgers"
    stage.mkdir(mode=0o700, parents=True, exist_ok=True)
    exit_codes, summaries = {}, {}
    arms = tuple(ARMS) + (NEXT_DEV_ARMS if next_dev_arms else ()) + (R1_PAIR_ARMS if r1_pair else ()) + (R1_PAIR_D2_ARMS if r1_pair_d2 else ()) + (EXP_S1_ARMS if exp_s1_passive else ()) + (EXP_AB_ARMS if exp_ab_2x2 else ()) + (EXP_AB_C1_ARMS if exp_ab_c1_combined else ()) + (EXP_AB_C1_V1V2_ARMS if exp_ab_c1_v1v2 else ()) + (EXP_UX_ARMS if exp_universe_supplement_dev else ()) + (EXP_AB_C1_V3_ARMS if exp_ab_c1_v3 else ()) + (EXP_AB_C1_V4_ARMS if exp_ab_c1_v4 else ()) + (EXP_ED60_ARMS if exp_ed60_forensic else ()) + (EXP_AB_C1_V5_ARMS if exp_ab_c1_v5 else ()) + (EXP_AB_C1_V6_ARMS if exp_ab_c1_v6 else ())
    for idx, arm in enumerate(arms):
        aid = arm["arm_id"]
        arm_out = out / "arms" / aid
        arm_out.mkdir(parents=True, exist_ok=True)
        cmd = [sys.executable, "-m", "research.mxm_wave2_custody_eval", "evaluate", "--work", str(work), "--out", str(arm_out),
               "--signal-engine-mode", arm["mode"]]
        recorder = arm.get("recorder", True)
        if recorder:
            cmd.append("--exp-q1-attribution")
        if arm["info"]:
            cmd += ["--exp-q1-informational-symbols", *arm["info"]]
        if arm.get("residual"):
            cmd.append("--exp-q1-residual-horizon-ablation")
        if arm.get("roster17"):
            cmd.append("--exp-q1-roster-17")
        if arm.get("r1"):
            cmd.append("--remediation-r1-cycle-feed")
        if arm.get("d2"):
            cmd.append("--remediation-d2-rejected-feed")
        if arm.get("s1"):
            cmd.append("--exp-s1-passive-attribution")
        if arm.get("abp"):
            cmd.append("--exp-ab-passive-telemetry")
        if arm.get("aba"):
            cmd.append("--exp-ab-pista-a")
        if arm.get("abb"):
            cmd.append("--exp-ab-pista-b")
        if arm.get("abc"):
            cmd.append("--exp-ab-c1-combined-passive-telemetry")
        if arm.get("abv"):
            cmd.append("--exp-ab-c1-v1v2-passive-telemetry")
        if arm.get("abv3"):
            cmd.append("--exp-ab-c1-v3-passive-telemetry")
        if arm.get("v3a"):
            cmd.append("--exp-ab-v3-class-family-horizon-pooling")
        if arm.get("v3b"):
            cmd.append("--exp-ab-v3-b2-multi-horizon")
        if arm.get("abv4"):
            cmd.append("--exp-ab-c1-v4-passive-telemetry")
        if arm.get("v4p"):
            cmd.append("--exp-ab-v4-adapter-persist-post-cooldown")
        if arm.get("v4g"):
            cmd.append("--exp-ab-v4-reject-vol-cap-clipped-entries")
        if arm.get("ed60"):
            cmd.append("--exp-ed60-forensic-telemetry")
        if arm.get("abv5"):
            cmd.append("--exp-ab-c1-v5-passive-telemetry")
        if arm.get("v5u"):
            cmd.append("--exp-ab-v5-class-map-completion")
        if arm.get("v5r"):
            cmd.append("--exp-ab-v5-remainder-break-even")
        if arm.get("abv6"):
            cmd.append("--exp-ab-c1-v6-passive-telemetry")
        if arm.get("v6q"):
            cmd.append("--exp-ab-v6-hard-class-demotion")
        if arm.get("v6p"):
            cmd.append("--exp-ab-v6-headroom-reservation")
        if arm.get("tsm", "Standard") != "Standard":
            cmd += ["--exp-ab-pista-a-time-stop-mode", arm["tsm"]]
        if arm.get("c1"):
            cmd.append("--exp-c1-causal-constraint-cleanup")
        if exp_universe_supplement_dev and not arm.get("roster17") and not arm.get("universeSupplement"):
            cmd.append("--exp-ux-restrict-roster-25")
        if idx > 0:
            cmd.append("--reuse-bars")
        rc = subprocess.run(cmd, check=False).returncode
        exit_codes[aid] = rc
        if rc not in (0, 3, 4):
            raise SystemExit("MXM_EXP_Q1_NATIVE_ARM_FAILED:%s:%d" % (aid, rc))
        rep = json.loads((arm_out / "wave2_custody_evaluation.json").read_text())
        if wp_ids is not None:
            wpr = rep.get("warmupPrefix")
            if (not isinstance(wpr, dict) or wpr.get("warmupPrefixEnabled") is not True
                    or list(wpr.get("warmupPrefixRunIds") or []) != list(wp_ids)
                    or wpr.get("tradeFromUtc") != "2024-10-01T00:00:00Z" or (rep.get("window") or {}).get("tradeFromUtc") != "2024-10-01T00:00:00Z"
                    or wpr.get("scope") != "DEV_WAVE2EVAL_ONLY" or wpr.get("replayCloudParityClaimed") is not False):
                raise SystemExit("MXM_EXP_Q1_WARMUP_PREFIX_NOT_APPLIED:" + aid)
            wp_arms[aid] = wpr
        elif "warmupPrefix" in rep:
            raise SystemExit("MXM_EXP_Q1_WARMUP_PREFIX_UNEXPECTED:" + aid)
        roster = sorted(_find(rep, "roster") or [])
        if not exp_universe_supplement_dev:
            if tuple(roster) != ROSTER_25:
                raise SystemExit("MXM_EXP_Q1_UNIVERSE_NOT_PREREGISTERED")
        elif tuple(roster) != tuple(ux_universe["assembledRoster"]):
            raise SystemExit("MXM_EXP_UX_UNIVERSE_ROSTER_MISMATCH:" + aid)
        if arm.get("roster17"):
            evaluated = sorted(((rep.get("aggregation") or {}).get("symbols")) or [])
            if tuple(evaluated) != tuple(sorted(ROSTER_17)):
                raise SystemExit("MXM_EXP_Q1_ROSTER17_NOT_EVALUATED:" + aid)
        if recorder and not (rep.get("expQ1") or {}).get("reconciled"):
            raise SystemExit("MXM_EXP_Q1_REGISTRY_NOT_RECONCILED:" + aid)
        dst = stage / aid
        if dst.exists():
            shutil.rmtree(dst)
        dst.mkdir(mode=0o700)
        for n in _arm_private_files(arm):
            src = work / "private-ledgers" / n
            if not src.is_file():
                raise SystemExit("MXM_EXP_Q1_PRIVATE_FILE_MISSING:%s:%s" % (aid, n))
            shutil.move(str(src), str(dst / n))
        summaries[aid] = json.loads((arm_out / "native_summary.json").read_text())
    on, off = summaries["C_control_25"], summaries["C0_recorder_off"]
    passivity = {"decisionDigestOn": _find(on, "decisionDigestSha256"), "decisionDigestOff": _find(off, "decisionDigestSha256"),
                 "cyclesShaOn": hashlib.sha256((stage / "C_control_25" / "cycles.csv").read_bytes()).hexdigest(),
                 "cyclesShaOff": hashlib.sha256((stage / "C0_recorder_off" / "cycles.csv").read_bytes()).hexdigest()}
    passivity["identical"] = (passivity["decisionDigestOn"] == passivity["decisionDigestOff"]
                              and passivity["cyclesShaOn"] == passivity["cyclesShaOff"])
    if not passivity["identical"]:
        raise SystemExit("MXM_EXP_Q1_PASSIVITY_VIOLATION_ON_DEV")
    try:
        metrics = {a["arm_id"]: arm_metrics(stage / a["arm_id"], summaries[a["arm_id"]]) for a in arms if a.get("recorder", True)}
    except OosRowSeen as stop:
        # publish ONLY the aggregate relation (equal to / after the boundary), never sealed rows
        diag = dict(stop.diagnostic)
        diag.update({"code": "MXM_EXP_Q1_OOS_ROW_SEEN", "window": window, "verdict_epistemic": "UNDEMONSTRATED"})
        (out / "exp_q1_oos_guard_diagnostic.json").write_text(json.dumps(diag, indent=1) + "\n")
        print("MXM_EXP_Q1_OOS_ROW_SEEN relation=%s offending=%s" % (diag["relation"], json.dumps(diag["offendingByKind"], sort_keys=True)))
        # keep custody: move every staged per-trade file into private-ledgers so the workflow 'seal' step seals them
        led = work / "private-ledgers"
        led.mkdir(mode=0o700, parents=True, exist_ok=True)
        for a in arms:
            for n in _arm_private_files(a):
                src = stage / a["arm_id"] / n
                if src.is_file():
                    shutil.move(str(src), str(led / ("%s__%s" % (a["arm_id"], n))))
        raise SystemExit("MXM_EXP_Q1_OOS_ROW_SEEN")
    public_agg = {a["arm_id"]: public_arm_aggregates(
        json.loads((out / "arms" / a["arm_id"] / "wave2_custody_evaluation.json").read_text()), summaries[a["arm_id"]])
        for a in ARMS if a.get("recorder", True)}
    next_dev = None
    if next_dev_arms:
        next_dev = next_dev_reading(stage, out, summaries)
    r1_pair_rep = r1_pair_reading(stage, out, summaries, with_d2=r1_pair_d2) if r1_pair else None
    exp_s1_rep = exp_s1_reading(stage, summaries, n1_present=next_dev_arms) if exp_s1_passive else None
    exp_ab_rep = exp_ab_reading(stage, out, summaries, n1_present=next_dev_arms) if exp_ab_2x2 else None
    exp_ab_c1_rep = exp_ab_c1_reading(stage, out, summaries) if exp_ab_c1_combined else None
    exp_ab_c1_v1v2_rep = exp_ab_c1_v1v2_reading(stage, out, summaries) if exp_ab_c1_v1v2 else None
    exp_ux_rep = exp_ux_reading(stage, out, summaries, ux_universe) if exp_universe_supplement_dev else None
    exp_ab_c1_v3_rep = exp_ab_c1_v3_reading(stage, out, summaries) if exp_ab_c1_v3 else None
    exp_ab_c1_v4_rep = exp_ab_c1_v4_reading(stage, out, summaries) if exp_ab_c1_v4 else None
    exp_ed60_rep = exp_ed60_forensic_reading(stage, out, summaries) if exp_ed60_forensic else None
    exp_ab_c1_v5_rep = exp_ab_c1_v5_reading(stage, out, summaries, ux_universe) if exp_ab_c1_v5 else None
    exp_ab_c1_v6_rep = exp_ab_c1_v6_reading(stage, out, summaries, ux_universe) if exp_ab_c1_v6 else None
    decomp = {"C_vs_Cp": id_decomposition(stage / "C_control_25", stage / "Cp_info_new8"),
              "C_vs_Bp": id_decomposition(stage / "C_control_25", stage / "Bp_info_new8_hk50"),
              "C_vs_D": id_decomposition(stage / "C_control_25", stage / "D_residual_horizon")}
    report = {
        "experiment": "EXP-Q1", "window": window, "oos_rows_seen": 0, "universe": list(ROSTER_25),
        "authority": {"economic": "Mxm.Core native Wave2Eval", "python_portfolio_simulator_used": False},
        "verdict_epistemic": "UNDEMONSTRATED", "nativeExitCodes": exit_codes, "recorderPassivityOnDev": passivity, "arms": metrics, "idDecomposition": decomp,
        "decisions": preregistered_decisions(metrics, decomp, public_agg),
        "publicArmAggregates": public_agg,
    }
    if next_dev is not None:
        report["nextDevExperiment"] = next_dev
    if r1_pair_rep is not None:
        report["remediationR1Pair"] = r1_pair_rep
    if exp_s1_rep is not None:
        report["expS1PassiveAttribution"] = exp_s1_rep
    if exp_ab_rep is not None:
        report["expAb2x2"] = exp_ab_rep
    if exp_ab_c1_rep is not None:
        report["expAbC1Combined"] = exp_ab_c1_rep
    if exp_ab_c1_v1v2_rep is not None:
        report["expAbC1V1V2"] = exp_ab_c1_v1v2_rep
    if exp_ux_rep is not None:
        report["expUxUniverseSupplement"] = exp_ux_rep
    if exp_ab_c1_v3_rep is not None:
        report["expAbC1V3"] = exp_ab_c1_v3_rep
    if exp_ab_c1_v4_rep is not None:
        report["expAbC1V4"] = exp_ab_c1_v4_rep
    if exp_ed60_rep is not None:
        report["expEd60Forensic"] = exp_ed60_rep
    if wp_ids is not None:
        first = wp_arms[arms[0]["arm_id"]]
        report["warmupPrefix"] = {
            "warmupPrefixEnabled": True, "warmupPrefixRunIds": list(wp_ids),
            "prefixWindowUtc": first.get("prefixWindowUtc"), "tradeFromUtc": "2024-10-01T00:00:00Z",
            "endUtc": first.get("endUtc"), "activeTradingDays": first.get("activeTradingDays"),
            "activeCalendarMonths": 12, "armsApplied": sorted(wp_arms),
            "scope": "DEV_WAVE2EVAL_ONLY", "replayCloudParityClaimed": False, "oos_rows_seen": 0,
            "economicVerdict": "UNDEMONSTRATED",
        }
    if exp_ab_c1_v5_rep is not None:
        report["expAbC1V5"] = exp_ab_c1_v5_rep
    if exp_ab_c1_v6_rep is not None:
        report["expAbC1V6"] = exp_ab_c1_v6_rep
    # flatten every arm's per-trade files into private-ledgers so the workflow 'seal' step seals ALL of them
    led = work / "private-ledgers"
    led.mkdir(mode=0o700, parents=True, exist_ok=True)
    for a in arms:
        for n in _arm_private_files(a):
            shutil.move(str(stage / a["arm_id"] / n), str(led / ("%s__%s" % (a["arm_id"], n))))
    shutil.rmtree(stage)
    (work / "eval-out.json").write_text(json.dumps({"out": str(out)}, indent=2) + "\n")
    leaked = sorted(p.relative_to(out).as_posix() for p in out.rglob("*") if p.is_file() and p.name.split("__")[-1] in PER_TRADE_FILES + EXP_ED60_PRIVATE_FILES)
    if leaked:
        raise SystemExit("MXM_EXP_Q1_PER_TRADE_IN_PUBLIC_OUTPUT:" + ",".join(leaked[:5]))
    (out / "exp_q1_report.json").write_text(json.dumps(report, indent=1, default=str) + "\n")
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(x for x in out.rglob("*") if x.is_file() and x.name != "SHA256SUMS"):
            f.write("%s  ./%s\n" % (hashlib.sha256(p.read_bytes()).hexdigest(), p.relative_to(out).as_posix()))
    return report




def _s1_norm_cdf(x: float) -> float:
    return 0.5 * (1.0 + math.erf(x / math.sqrt(2.0)))


def _s1_stats(n: int, s: float, sq: float) -> dict[str, Any]:
    """Normal-approximation one-sided test of mean NET exec bps > 0 from public (n, sum, sum of squares)."""
    if n <= 0:
        return {"n": n, "meanNetExecBps": None, "sdNetExecBps": None, "seNetExecBps": None, "tStat": None,
                "pOneSidedNormal": None, "ic95Normal": [None, None]}
    mean = s / n
    if n < 2:
        return {"n": n, "meanNetExecBps": mean, "sdNetExecBps": None, "seNetExecBps": None, "tStat": None,
                "pOneSidedNormal": None, "ic95Normal": [None, None]}
    var = max(0.0, (sq - s * s / n) / (n - 1))
    sd = math.sqrt(var)
    se = sd / math.sqrt(n)
    if se > 0:
        t = mean / se
        p = 1.0 - _s1_norm_cdf(t)
    else:
        t = None
        p = 0.0 if mean > 0 else 1.0
    return {"n": n, "meanNetExecBps": mean, "sdNetExecBps": sd, "seNetExecBps": se, "tStat": t, "pOneSidedNormal": p,
            "ic95Normal": [mean - 1.959963984540054 * se, mean + 1.959963984540054 * se]}


def exp_s1_hs1_table(t: dict[str, Any]) -> dict[str, Any]:
    """H-S1 falsification inputs computed ONLY from native public aggregates. No economic KILL or promotion verdict.
    Subsets declared a priori: feasible symbol (AMD.US, ETHUSD, JPN225-F, SpotBrent, SpotCrude) x horizon, all final reasons
    pooled via bySymbolHorizonMonth. Limitations declared: observations are non-overlapping per (symbol, horizon, direction)
    but not across directions; the preregistered 48h block bootstrap needs per-observation times, which are not public, so the
    IC95 and p-values are the normal approximation from (count, sumNetExecBps, sumSqNetExecBps); monthly positivity uses the
    monthly mean of each month that has observations."""
    months_rows = t.get("bySymbolHorizonMonth") or []
    subsets: dict[tuple[str, int], dict[str, dict[str, float]]] = {}
    for r in months_rows:
        sym, hz, m = str(r["symbol"]), int(r["horizon"]), str(r["month"])
        if sym not in EXP_S1_FEASIBLE_SYMBOLS:
            continue
        d = subsets.setdefault((sym, hz), {})
        acc = d.setdefault(m, {"n": 0, "s": 0.0, "sq": 0.0})
        acc["n"] += int(r["count"])
        acc["s"] += float(r["sumNetExecBps"])
        acc["sq"] += float(r["sumSqNetExecBps"])
    keys = sorted(subsets)
    rows = []
    for k in keys:
        by_m = subsets[k]
        n = sum(v["n"] for v in by_m.values())
        s = sum(v["s"] for v in by_m.values())
        sq = sum(v["sq"] for v in by_m.values())
        st = _s1_stats(int(n), s, sq)
        pos_months = sorted(m for m, v in by_m.items() if v["n"] > 0 and v["s"] / v["n"] > 0)
        dead_pos = [m for m in EXP_S1_DEAD_MONTHS if m in pos_months]
        rows.append({"symbol": k[0], "horizon": k[1], **st, "monthsWithObservations": len(by_m),
                     "positiveMonths": len(pos_months), "positiveMonthList": pos_months,
                     "deadMonthsPositive": len(dead_pos), "deadMonthListPositive": dead_pos,
                     "minObservations200": n >= 200})
    qs = bh([r["pOneSidedNormal"] for r in rows], m=max(1, len(rows)))
    for r, q in zip(rows, qs):
        r["bhAdjustedP"] = q
        lo = r["ic95Normal"][0]
        r["criteria"] = {
            "meanNetExecAbove2Bps": r["meanNetExecBps"] is not None and r["meanNetExecBps"] > 2.0,
            "positiveIn8Months": r["positiveMonths"] >= 8,
            "deadMonthsPositiveAtLeast3": r["deadMonthsPositive"] >= 3,
            "minObservations200": r["minObservations200"],
            "bhNormalLowerBoundAbove0": lo is not None and lo > 0 and q is not None and q <= 0.05,
        }
        r["allNormalApproxCriteriaMet"] = all(r["criteria"].values())
    return {"hypothesis": "H-S1", "familySize": len(rows), "feasibleSymbols": list(EXP_S1_FEASIBLE_SYMBOLS),
            "deadMonths": list(EXP_S1_DEAD_MONTHS), "subsets": rows,
            "subsetsMeetingAllNormalApproxCriteria": [("%s|%s" % (r["symbol"], r["horizon"])) for r in rows if r["allNormalApproxCriteriaMet"]],
            "inference": "NORMAL_APPROXIMATION_FROM_PUBLIC_SUMS_NOT_48H_BLOCK_BOOTSTRAP",
            "economicVerdict": "UNDEMONSTRATED", "portfolioVerdict": "NONE_DIAGNOSTIC_ONLY"}


def exp_s1_reading(stage: Path, summaries: dict[str, Any], n1_present: bool = False) -> dict[str, Any]:
    """EXP-S1 paired passivity reading: S1 ON must equal S1 control byte for byte. Fail closed otherwise."""
    ctl_id, on_id = EXP_S1_ARMS[0]["arm_id"], EXP_S1_ARMS[1]["arm_id"]
    ctl, on = summaries[ctl_id], summaries[on_id]
    if "expS1" in ctl or "expS1" not in on:
        raise SystemExit("MXM_EXP_S1_FLAG_NOT_ISOLATED")
    for aid in (ctl_id, on_id):
        s = summaries[aid]
        if "remediationR1" in s or "remediationD2" in s:
            raise SystemExit("MXM_EXP_S1_REMEDIATION_FLAG_LEAK:" + aid)
    t = on.get("expS1") or {}
    if "maxOutcomeExitUtcMs" not in t:
        raise SystemExit("MXM_EXP_S1_MAX_OUTCOME_EXIT_MISSING")
    mx = t.get("maxOutcomeExitUtcMs")
    if mx is not None and int(mx) > OOS_BOUNDARY_MS:
        raise SystemExit("MXM_EXP_S1_OUTCOME_AFTER_DEV_END")
    sha = lambda aid, n: hashlib.sha256((stage / aid / n).read_bytes()).hexdigest()
    ident = {
        "decisionDigestControl": _find(ctl, "decisionDigestSha256"), "decisionDigestOn": _find(on, "decisionDigestSha256"),
        "cyclesShaControl": sha(ctl_id, "cycles.csv"), "cyclesShaOn": sha(on_id, "cycles.csv"),
        "equityShaControl": sha(ctl_id, "equity_daily.csv"), "equityShaOn": sha(on_id, "equity_daily.csv"),
    }
    ident["identical"] = (ident["decisionDigestControl"] == ident["decisionDigestOn"] and ident["decisionDigestOn"] is not None
                          and ident["cyclesShaControl"] == ident["cyclesShaOn"] and ident["equityShaControl"] == ident["equityShaOn"])
    if not ident["identical"]:
        raise SystemExit("MXM_EXP_S1_NOT_DECISION_NEUTRAL")
    if n1_present and "N1_roster17_real" in summaries:
        ident["controlReproducesN1"] = (ident["decisionDigestControl"] == _find(summaries["N1_roster17_real"], "decisionDigestSha256")
                                        and ident["cyclesShaControl"] == sha("N1_roster17_real", "cycles.csv"))
        if not ident["controlReproducesN1"]:
            raise SystemExit("MXM_EXP_S1_CONTROL_NOT_REPRODUCED")
    public = {k: v for k, v in t.items()}
    return {"schema": "mxm.exp.s1.passive-attribution.reading.v1", "decisionNeutral": ident,
            "arms": {a["arm_id"]: a["role"] for a in EXP_S1_ARMS},
            "maxOutcomeExitUtc": t.get("maxOutcomeExitUtc"), "maxOutcomeExitWithinDev": True,
            "telemetry": public, "hS1": exp_s1_hs1_table(t),
            "verdict_epistemic": "UNDEMONSTRATED"}


def _ab_arm_flags(arm: dict[str, Any]) -> tuple[bool, bool]:
    return bool(arm.get("aba")), bool(arm.get("abb"))


def _ab_monthly_net(arm_eval: dict[str, Any]) -> dict[str, float]:
    return {m: float(v.get("netEur", 0) or 0) for m, v in sorted((arm_eval.get("monthly") or {}).items()) if isinstance(v, dict)}


def _ab_cycle_net_ci_pairs(pairs: list[tuple[int, float]]) -> dict[str, Any]:
    """IA-1287-m3: 48h block bootstrap CI only with >= EXP_AB_MIN_BOOTSTRAP_BLOCKS distinct blocks, else null (fail-closed)."""
    blocks = len({ms // BLOCK_MS for ms, _ in pairs})
    valid = blocks >= EXP_AB_MIN_BOOTSTRAP_BLOCKS
    ci = _ci(block_bootstrap(pairs, _mean)) if valid else [None, None]
    return {"closedLegs": len(pairs), "meanNetEurPerLeg": _mean([v for _, v in pairs]), "blocks48h": blocks,
            "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": valid, "ci95BlockBootstrap48h": ci}


def _ab_cycle_net_ci(cycles_csv: Path) -> dict[str, Any]:
    """Per-closed-leg NET EUR mean with the preregistered 48h block bootstrap (entry time blocks). Aggregates only."""
    pairs = []
    for c in _rows(cycles_csv):
        try:
            pairs.append((int(c["entry_ms"]), float(c["net_eur"])))
        except (KeyError, TypeError, ValueError):
            continue
    return _ab_cycle_net_ci_pairs(pairs)


def _ab_owner_spec_changed(path: Path | None = None) -> bool:
    """True unless docs/OWNER_SPEC.md exists and its git blob id equals the preregistered one (fail-closed)."""
    p = path or (Path(__file__).resolve().parents[1] / "docs" / "OWNER_SPEC.md")
    try:
        data = p.read_bytes()
    except OSError:
        return True
    return hashlib.sha1(b"blob %d\0" % len(data) + data).hexdigest() != EXP_AB_OWNER_SPEC_BLOB


def _ab_norm(v: Any) -> Any:
    if isinstance(v, bool) or v is None or isinstance(v, str):
        return v
    if isinstance(v, (int, float)):
        return float(v)
    if isinstance(v, (list, tuple)):
        return [_ab_norm(x) for x in v]
    if isinstance(v, dict):
        return {k: _ab_norm(x) for k, x in v.items()}
    return v


def _ab_pista_b_params_ok(t: dict[str, Any], is_b: bool) -> bool:
    prm = t.get("pistaBParameters")
    if not is_b:
        return prm is None
    if not isinstance(prm, dict) or prm.get("preregisteredLiteralsVerified") is not True:
        return False
    got = {k: _ab_norm(prm.get(k)) for k in EXP_AB_PISTA_B_PREREGISTERED}
    return got == _ab_norm(EXP_AB_PISTA_B_PREREGISTERED)


def _ab_arm_gates(aid: str, econ: dict[str, dict[str, Any]], tel: dict[str, dict[str, Any]], ci: dict[str, dict[str, Any]],
                  monthly: dict[str, dict[str, float]], control_ok: bool, net_ref: str, pair_of: dict[str, str]) -> dict[str, Any]:
    arm = next(x for x in EXP_AB_ARMS if x["arm_id"] == aid)
    a, t = econ[aid], tel[aid]
    is_a, is_b = _ab_arm_flags(arm)
    net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
    dd = a["maxContinuousDrawdownFraction"]
    g: dict[str, Any] = {}
    g["G1_controlReproducesN1"] = bool(control_ok)
    ref_key = "netAboveControl" if net_ref == "N1_control" else "netAboveSameDesignRoster17"
    g["G2_economic"] = {
        ref_key: net is not None and econ[net_ref]["netEur_NET"] is not None and net > econ[net_ref]["netEur_NET"],
        "netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
        "ddBelow30Pct": dd is not None and float(dd) < 0.30 and a.get("ddCertifiedBelow30Pct") is not False,
        "floorGuardEvents0": a.get("floorGuardEvents") == 0,
    }
    months = monthly[aid]
    pos = sum(1 for v in months.values() if v > 0)
    h21w, h21e = a.get("hard21WeeksWithAtLeast21"), a.get("hard21EligibleWeeks")
    med = a.get("hard21MedianClosedCyclesPerEligibleWeek")
    g["G3_recurrence"] = {
        "positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
        "inactiveMonths0": a.get("inactiveMonths") == 0,
        "hard21WeeksAbove1of47": h21w is not None and h21w > EXP_AB_N1_REFERENCE["hard21"][0],
        "hard21MedianWeeklyAbove0": med is not None and med > 0,
        "hard21CompleteAllEligibleWeeks": h21w is not None and h21e is not None and h21e > 0 and h21w == h21e,
    }
    if is_a and aid in pair_of:
        ref = pair_of[aid]
        gb, gbr = (t.get("givebackExecutedPositions") or {}).get("meanGivebackBps"), (tel[ref].get("givebackExecutedPositions") or {}).get("meanGivebackBps")
        g["G4_pistaA"] = {"pairedLegacyArm": ref,
                          "givebackBelowPaired": gb is not None and gbr is not None and gb < gbr,
                          "grossNotBelowPaired": gross is not None and econ[ref]["grossMidEur_BRUT"] is not None and gross >= econ[ref]["grossMidEur_BRUT"],
                          "netAbovePaired": net is not None and econ[ref]["netEur_NET"] is not None and net > econ[ref]["netEur_NET"],
                          "meanGivebackBps": gb, "pairedMeanGivebackBps": gbr}
    if is_b:
        bm = {r["month"]: r for r in ((t.get("pistaBCounters") or {}).get("byMonth") or [])}
        dead_ok = {m: int((bm.get(m) or {}).get("tradablePassed", 0)) > 0 for m in EXP_S1_DEAD_MONTHS}
        cia = ci[aid]
        lo = (cia.get("ci95BlockBootstrap48h") or [None, None])[0]
        g["G5_pistaB"] = {"grossAboveCosts": gross is not None and costs is not None and gross > costs,
                          "candidatesInEveryDeadMonth": all(dead_ok.values()), "deadMonthCandidates": dead_ok,
                          "netPositive": net is not None and net > 0,
                          # IA-1287-m3: an invalid CI (too few 48h blocks) can never pass
                          "perLegNetCi95LowerAbove0": cia.get("ciValid", True) is not False and lo is not None and lo > 0,
                          "ciBlocks48h": cia.get("blocks48h"), "ciMinBlocksRequired": cia.get("minBlocksRequired")}
    flat = [v for k, v in g.items() if isinstance(v, bool)]
    for k, v in g.items():
        if isinstance(v, dict):
            flat += [vv for kk, vv in v.items() if isinstance(vv, bool) and kk != "hard21CompleteAllEligibleWeeks"]
    g["allPreregisteredGatesPassed"] = all(flat)
    g["economicVerdict"] = "UNDEMONSTRATED"
    return g


def exp_ab_gates(econ: dict[str, dict[str, Any]], tel: dict[str, dict[str, Any]], ci: dict[str, dict[str, Any]],
                 monthly: dict[str, dict[str, float]], control_ok: bool) -> dict[str, Any]:
    """Preregistered EXP-AB gates (postmortem 51683340035, section 3) for the PURE 2x2 (all arms on roster 17). Pure function of
    public native aggregates. No gate relaxes DD < 30%, HARD21, costs or OWNER_SPEC; no parameter is tuned. UNDEMONSTRATED."""
    pair_of = {"N1_pistaA": "N1_control", "B_pistaA": "B_legacyExit"}
    return {aid: _ab_arm_gates(aid, econ, tel, ci, monthly, control_ok, "N1_control", pair_of)
            for aid in ("N1_pistaA", "B_legacyExit", "B_pistaA")}


def exp_ab_universe_attribution(econ: dict[str, dict[str, Any]], tel: dict[str, dict[str, Any]], ci: dict[str, dict[str, Any]],
                                monthly: dict[str, dict[str, float]], control_ok: bool) -> dict[str, Any]:
    """IA-1287-m5: SEPARATE (non-factorial) attribution of the universe: U25_B_pistaA vs B_pistaA differ ONLY by universe."""
    u, b = econ["U25_B_pistaA"], econ["B_pistaA"]
    d = lambda k: (u[k] - b[k]) if u.get(k) is not None and b.get(k) is not None else None
    return {"arm": "U25_B_pistaA", "comparedOnlyWith": "B_pistaA", "onlyDifference": "universe: whole custodied 25 vs real roster 17",
            "partOfFactorial": False,
            "deltaVsRoster17": {"grossMidEur_BRUT": d("grossMidEur_BRUT"), "costsSpreadCommissionSlippageEur": d("costsSpreadCommissionSlippageEur"),
                                "netEur_NET": d("netEur_NET")},
            "gates": _ab_arm_gates("U25_B_pistaA", econ, tel, ci, monthly, control_ok, "B_pistaA", {})}


def exp_ab_reading(stage: Path, out: Path, summaries: dict[str, Any], n1_present: bool = False,
                   owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB 2x2 reading (scope DEV_WAVE2EVAL_ONLY). Fails closed on flag leaks, scope not declared, protection changes
    (observed, not literal), non-preregistered Track A/B parameters, any outcome after the Dev end or any OOS ledger row."""
    ids = [a["arm_id"] for a in EXP_AB_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel: dict[str, dict[str, Any]] = {}
    for arm in EXP_AB_ARMS:
        aid = arm["arm_id"]
        s = summaries[aid]
        t = s.get("expAb")
        if not isinstance(t, dict):
            raise SystemExit("MXM_EXP_AB_TELEMETRY_MISSING:" + aid)
        is_a, is_b = _ab_arm_flags(arm)
        if t.get("pistaA") is not is_a or t.get("pistaB") is not is_b or t.get("passiveTelemetry") is not True:
            raise SystemExit("MXM_EXP_AB_FLAG_NOT_ISOLATED:" + aid)
        if "remediationR1" in s or "remediationD2" in s or "expS1" in s:
            raise SystemExit("MXM_EXP_AB_FOREIGN_FLAG_LEAK:" + aid)
        if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False:
            raise SystemExit("MXM_EXP_AB_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
        if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")):
            raise SystemExit("MXM_EXP_AB_PROTECTION_CHANGED:" + aid)
        prm = {k: float(v) for k, v in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
        if prm != EXP_AB_PISTA_A_PREREGISTERED or not _ab_pista_b_params_ok(t, is_b):
            raise SystemExit("MXM_EXP_AB_PARAMETERS_NOT_PREREGISTERED:" + aid)
        we = t.get("windowEndUtcMs")
        if we is None or int(we) > OOS_BOUNDARY_MS:
            raise SystemExit("MXM_EXP_AB_WINDOW_AFTER_DEV_END:" + aid)
        tel[aid] = t
    # IA-1287-m4: oos_rows_seen is COUNTED on every EXP-AB arm's staged ledgers (same EXP-C3 boundary rule), never a literal
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        raise SystemExit("MXM_EXP_AB_OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        x["hard21MedianClosedCyclesPerEligibleWeek"] = (e.get("hard21") or {}).get("medianClosedCyclesPerEligibleWeek")
        x["meets12MonthEffectiveHorizon"] = (e.get("window") or {}).get("meets12MonthEffectiveHorizon")
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    ci = {aid: _ab_cycle_net_ci(stage / aid / "cycles.csv") for aid in ids}
    c = econ["N1_control"]
    control = {"reference": EXP_AB_N1_REFERENCE, "netEur": c["netEur_NET"], "maxContinuousDrawdownFraction": c["maxContinuousDrawdownFraction"]}
    control["reproducesReferenceNet"] = c["netEur_NET"] is not None and abs(c["netEur_NET"] - EXP_AB_N1_REFERENCE["netEur"]) < 5e-5
    control["reproducesReferenceDd"] = (c["maxContinuousDrawdownFraction"] is not None
                                        and abs(float(c["maxContinuousDrawdownFraction"]) - EXP_AB_N1_REFERENCE["maxContinuousDrawdownFraction"]) < 5e-5)
    if n1_present and "N1_roster17_real" in summaries:
        sha = lambda aid: hashlib.sha256((stage / aid / "cycles.csv").read_bytes()).hexdigest()
        control["decisionNeutralVsN1"] = (_find(summaries["N1_control"], "decisionDigestSha256") == _find(summaries["N1_roster17_real"], "decisionDigestSha256")
                                          and sha("N1_control") == sha("N1_roster17_real"))
        if not control["decisionNeutralVsN1"]:
            raise SystemExit("MXM_EXP_AB_CONTROL_NOT_DECISION_NEUTRAL")
    control_ok = bool(control["reproducesReferenceNet"] and control["reproducesReferenceDd"])
    pub = lambda t: {k: t.get(k) for k in ("schema", "scope", "pistaA", "pistaB", "decisionChanging", "pistaAParameters", "pistaACounters",
                                           "pistaBParameters", "pistaBCounters", "givebackExecutedPositions", "dynamicMonetaryRoles",
                                           "riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed", "protectionMismatches")}
    return {"schema": "mxm.expab.2x2.reading.v2", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "oos_rows_seen": oos_rows,
            "arms": {a["arm_id"]: a["role"] for a in EXP_AB_ARMS},
            "factorial": {"design": "PURE_2x2_SAME_ROSTER_17_ALL_ARMS", "arms": [a["arm_id"] for a in EXP_AB_FACTORIAL_ARMS],
                          "A": "Track A causal asymmetric exit", "B": "Track B B1+B2 entry engine with dynamic monetary role (roster 17, same as N1)"},
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                            "source": "runtime configuration (Wave2Eval ExpAbProtectionObserver) + OWNER_SPEC git blob"},
            "control": control, "econ": econ, "monthlyNetEur": monthly, "perLegNet": ci,
            "telemetry": {aid: pub(t) for aid, t in tel.items()},
            "gates": exp_ab_gates(econ, tel, ci, monthly, control_ok),
            "universeAttribution": exp_ab_universe_attribution(econ, tel, ci, monthly, control_ok),
            "noPostHocTuning": "PREREGISTERED_PARAMETERS_FIXED_IN_CODE",
            "verdict_epistemic": "UNDEMONSTRATED"}



# EXP-AB+C1 combined Dev run (opt-in, --exp-ab-c1-combined). SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false.
# Preregistered in team/quant-51770335371-exp-ab-postmortem.md (sha256 9877c853...): 4 clean arms on the real roster 17 (NO U25),
# annual_2024_2025 only, OOS guard fail-closed. Every arm carries the decision-neutral combined passive telemetry
# (symbol x exit-month x exit-reason aggregates). No Pista A tuning.
EXP_AB_C1_ARMS = (
    {"arm_id": "N1_control", "mode": "CompactAlpha", "info": (), "roster17": True, "abc": True,
     "pistaA": False, "pistaB": False, "c1": False,
     "role": "control: CompactAlpha H1 + legacy exit, roster 17, passive telemetry only (must reproduce N1)"},
    {"arm_id": "B_pistaA_C1off", "mode": "CompactAlpha", "info": (), "roster17": True, "abc": True, "aba": True, "abb": True,
     "pistaA": True, "pistaB": True, "c1": False,
     "role": "baseline: Track B + Track A, EXP-C1 OFF, roster 17 (must reproduce B_pistaA of 51770335371 exactly)"},
    {"arm_id": "B_pistaA_C1on", "mode": "CompactAlpha", "info": (), "roster17": True, "abc": True, "aba": True, "abb": True, "c1": True,
     "pistaA": True, "pistaB": True,
     "role": "candidate: Track B + Track A + EXP-C1 ON, roster 17 (one variable vs B_pistaA_C1off)"},
    {"arm_id": "B_legacyExit_C1on", "mode": "CompactAlpha", "info": (), "roster17": True, "abc": True, "abb": True, "c1": True,
     "pistaA": False, "pistaB": True,
     "role": "recurrence reference: Track B + legacy exit + EXP-C1 ON, roster 17 (one variable vs B_pistaA_C1on)"},
)
EXP_AB_C1_B_PISTAA_REFERENCE = {"runId": "51770335371", "netEur": 14.0863921262, "maxContinuousDrawdownFraction": 0.072760,
                               "closedCycles": 95, "positiveMonths": 6}
EXP_AB_C1_REPRO_TOL_EUR = 1e-6
EXP_AB_C1_REPRO_TOL_DD = 1e-6
EXP_AB_C1_FX4 = ("EURUSD", "GBPUSD", "USDJPY", "EURJPY")
EXP_AB_C1_FOCUS = EXP_AB_C1_FX4 + ("US500",)


def _c1_month(ms: int) -> str:
    return datetime.fromtimestamp(ms / 1000, tz=timezone.utc).strftime("%Y-%m")


def _c1_ledger_symbol_month_reason(cycles_csv: Path) -> dict[tuple[str, str, str], dict[str, float]]:
    """Descriptive aggregate of the native ledger per (symbol, exit month, exit reason); used only to reconcile the native
    passive telemetry (never an economic authority)."""
    agg: dict[tuple[str, str, str], dict[str, float]] = {}
    for c in _rows(cycles_csv):
        k = (c["symbol"], _c1_month(int(c["exit_ms"])), (c.get("exit_reason") or "").strip())
        r = agg.setdefault(k, {"legs": 0, "gross": 0.0, "spread": 0.0, "commission": 0.0, "slippage": 0.0, "swap": 0.0, "net": 0.0})
        r["legs"] += 1
        for key, col in (("gross", "gross_mid_eur"), ("spread", "spread_cost_eur"), ("commission", "commission_eur"),
                         ("slippage", "slippage_eur"), ("swap", "swap_eur"), ("net", "net_eur")):
            r[key] += float(c[col])
    return agg


def _c1_reconcile_telemetry(t: dict[str, Any], cycles_csv: Path, net_arm: float | None) -> dict[str, Any]:
    blk = t.get("symbolMonthExitReason")
    if not isinstance(blk, dict) or blk.get("decisionNeutral") is not True or not isinstance(blk.get("rows"), list):
        return {"present": False, "reconciled": False}
    led = _c1_ledger_symbol_month_reason(cycles_csv)
    rows = {(r["symbol"], r["month"], r["exitReason"]): r for r in blk["rows"]}
    ok = set(rows) == set(led)
    worst = 0.0
    for k, l in led.items():
        r = rows.get(k)
        if r is None:
            continue
        if int(r["legs"]) != int(l["legs"]):
            ok = False
        for key, col in (("gross", "grossMidEur_BRUT"), ("spread", "spreadCostEur"), ("commission", "commissionEur"),
                         ("slippage", "slippageEur"), ("swap", "swapEur"), ("net", "netEur_NET")):
            worst = max(worst, abs(float(r[col]) - l[key]))
    sum_net = sum(float(r["netEur_NET"]) for r in blk["rows"])
    if worst > 1e-6 or net_arm is None or abs(sum_net - net_arm) > 1e-6:
        ok = False
    return {"present": True, "reconciled": bool(ok), "rows": len(blk["rows"]), "maxAbsDiffVsLedger": worst,
            "sumNetEur": sum_net, "armNetEur": net_arm}


def _c1_rejections_by_symbol(opp_csv: Path) -> dict[str, dict[str, int]]:
    out: dict[str, dict[str, int]] = {}
    for o in _rows(opp_csv):
        reason = (o.get("final_reason") or "").strip() or "UNRESOLVED"
        if reason.startswith("ADMIT") or reason == "FILLED":
            continue
        d = out.setdefault(o["symbol"], {})
        d[reason] = d.get(reason, 0) + 1
    return {s: dict(sorted(v.items())) for s, v in sorted(out.items())}


def _c1_symbol_report(aid: str, arm_eval: dict[str, Any], t: dict[str, Any], opp_csv: Path) -> dict[str, Any]:
    per = arm_eval.get("perSymbol") or {}
    roles = ((t.get("dynamicMonetaryRoles") or {}).get("perSymbol") or {})
    bsym = {r["symbol"]: r for r in ((t.get("pistaBCounters") or {}).get("bySymbol") or [])}
    rej = _c1_rejections_by_symbol(opp_csv)
    syms = sorted(set(ROSTER_17) | set(per) | set(roles))
    rep = {}
    for s in syms:
        p = per.get(s) or {}
        f = lambda k: float(p[k]) if p.get(k) not in (None, "") else 0.0
        spread, comm, slip = f("spreadCostEur"), f("commissionEur"), f("slippageEur")
        ro = roles.get(s) or {}
        b = bsym.get(s) or {}
        rep[s] = {
            "focusGroup": "FX4" if s in EXP_AB_C1_FX4 else ("US500" if s == "US500" else None),
            "finalDynamicMonetaryRole": ro.get("finalRole"),
            "decisionStepsTradable": ro.get("decisionStepsTradable"),
            "decisionStepsInformationalOnly": ro.get("decisionStepsInformationalOnly"),
            "informationalReasons": ro.get("informationalReasons"),
            "promotions": ro.get("promotions"), "demotions": ro.get("demotions"),
            "pistaBSignalsEmitted": b.get("emitted"), "pistaBTradablePassed": b.get("tradablePassed"),
            "pistaBInformationalOnlyDropped": b.get("informationalOnlyDropped"),
            "legs": p.get("cycles", 0),
            "grossMidEur_BRUT": f("grossMidEur"), "spreadCostEur": spread, "commissionEur": comm, "slippageEur": slip,
            "costsSpreadCommissionSlippageEur": spread + comm + slip, "swapEur": f("swapEur"), "netEur_NET": f("netEur"),
            "rejectionsByFinalReason": rej.get(s, {}),
            "rejectionsTotal": sum(rej.get(s, {}).values()),
        }
    fx4_legs = sum(int(rep[s]["legs"] or 0) for s in EXP_AB_C1_FX4 if s in rep)
    fx4_net = sum(rep[s]["netEur_NET"] for s in EXP_AB_C1_FX4 if s in rep)
    return {"perSymbol": rep, "fx4": {"legs": fx4_legs, "netEur_NET": fx4_net,
                                      "finalRoles": {s: rep[s]["finalDynamicMonetaryRole"] for s in EXP_AB_C1_FX4 if s in rep}},
            "us500": {k: rep["US500"][k] for k in ("finalDynamicMonetaryRole", "legs", "netEur_NET")} if "US500" in rep else None}


def exp_ab_c1_reading(stage: Path, out: Path, summaries: dict[str, Any], owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB+C1 combined reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag leaks, scope / parity claim, protection
    changes, non-preregistered parameters, window after the Dev end, OOS rows, missing combined telemetry."""
    ids = [a["arm_id"] for a in EXP_AB_C1_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel: dict[str, dict[str, Any]] = {}
    c1_on: dict[str, bool] = {}
    for arm in EXP_AB_C1_ARMS:
        aid = arm["arm_id"]
        s = summaries[aid]
        t = s.get("expAb")
        if not isinstance(t, dict):
            raise SystemExit("MXM_EXP_AB_C1_TELEMETRY_MISSING:" + aid)
        if (t.get("pistaA") is not arm["pistaA"] or t.get("pistaB") is not arm["pistaB"] or t.get("passiveTelemetry") is not True
                or t.get("combinedPassiveTelemetry") is not True):
            raise SystemExit("MXM_EXP_AB_C1_FLAG_NOT_ISOLATED:" + aid)
        c1 = s.get("expC1ConstraintCleanup")
        c1_on[aid] = isinstance(c1, dict) and c1.get("enabled") is True
        if c1_on[aid] is not bool(arm["c1"]):
            raise SystemExit("MXM_EXP_AB_C1_EXPC1_FLAG_NOT_ISOLATED:" + aid)
        if "remediationR1" in s or "remediationD2" in s or "expS1" in s:
            raise SystemExit("MXM_EXP_AB_C1_FOREIGN_FLAG_LEAK:" + aid)
        if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False:
            raise SystemExit("MXM_EXP_AB_C1_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
        if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
                or (t.get("protectionMismatches") or []) != []:
            raise SystemExit("MXM_EXP_AB_C1_PROTECTION_CHANGED:" + aid)
        prm = {k: float(v) for k, v in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
        if prm != EXP_AB_PISTA_A_PREREGISTERED or not _ab_pista_b_params_ok(t, arm["pistaB"]):
            raise SystemExit("MXM_EXP_AB_C1_PARAMETERS_NOT_PREREGISTERED:" + aid)
        we = t.get("windowEndUtcMs")
        if we is None or int(we) > OOS_BOUNDARY_MS:
            raise SystemExit("MXM_EXP_AB_C1_WINDOW_AFTER_DEV_END:" + aid)
        tel[aid] = t
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        raise SystemExit("MXM_EXP_AB_C1_OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    for aid, e in evals.items():
        evaluated = sorted(((e.get("aggregation") or {}).get("symbols")) or [])
        if evaluated and tuple(evaluated) != tuple(sorted(ROSTER_17)):
            raise SystemExit("MXM_EXP_AB_C1_UNIVERSE_NOT_ROSTER17:" + aid)
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek",
                                             "all_eligible_weeks_ge_21")}
        x["closedCycles"] = (e.get("cycles") or {}).get("closed")
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    ci = {aid: _ab_cycle_net_ci(stage / aid / "cycles.csv") for aid in ids}
    recon = {aid: _c1_reconcile_telemetry(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    for aid in ids:
        if not recon[aid]["reconciled"]:
            raise SystemExit("MXM_EXP_AB_C1_PASSIVE_TELEMETRY_NOT_RECONCILED:" + aid)
    symbols = {aid: _c1_symbol_report(aid, evals[aid], tel[aid], stage / aid / "exp_q1_opportunities.csv") for aid in ids}

    c, b = econ["N1_control"], econ["B_pistaA_C1off"]
    ref = EXP_AB_C1_B_PISTAA_REFERENCE
    repro = {
        "N1_control": {"reference": EXP_AB_N1_REFERENCE, "netEur": c["netEur_NET"], "ddEnvelopeB": c["ddEnvelopeB"],
                       "netOk": c["netEur_NET"] is not None and abs(c["netEur_NET"] - EXP_AB_N1_REFERENCE["netEur"]) <= 5e-5,
                       "ddOk": c["ddEnvelopeB"] is not None and abs(c["ddEnvelopeB"] - EXP_AB_N1_REFERENCE["maxContinuousDrawdownFraction"]) <= 5e-5},
        "B_pistaA_C1off": {"reference": ref, "netEur": b["netEur_NET"], "ddEnvelopeB": b["ddEnvelopeB"], "closedCycles": b["closedCycles"],
                           "positiveMonths": sum(1 for v in monthly["B_pistaA_C1off"].values() if v > 0)},
    }
    rb = repro["B_pistaA_C1off"]
    rb["netOk"] = rb["netEur"] is not None and abs(rb["netEur"] - ref["netEur"]) <= EXP_AB_C1_REPRO_TOL_EUR
    rb["ddOk"] = rb["ddEnvelopeB"] is not None and abs(rb["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_REPRO_TOL_DD
    rb["cyclesOk"] = rb["closedCycles"] == ref["closedCycles"]
    rb["positiveMonthsOk"] = rb["positiveMonths"] == ref["positiveMonths"]
    p0 = bool(repro["N1_control"]["netOk"] and repro["N1_control"]["ddOk"] and rb["netOk"] and rb["ddOk"] and rb["cyclesOk"] and rb["positiveMonthsOk"])
    repro["P0_reproductionPassed"] = p0

    cand, base, leg = "B_pistaA_C1on", "B_pistaA_C1off", "B_legacyExit_C1on"
    a = econ[cand]
    net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
    months = monthly[cand]
    pos = sum(1 for v in months.values() if v > 0)
    ddA, ddB = a["ddExactA"], a["ddEnvelopeB"]
    cir = ci[cand]
    lo = (cir.get("ci95BlockBootstrap48h") or [None, None])[0]
    best_month = max(months.values()) if months else None
    per_sym_net = {s: v["netEur_NET"] for s, v in symbols[cand]["perSymbol"].items()}
    top_sym = max(per_sym_net, key=lambda s: per_sym_net[s]) if per_sym_net else None
    gates = {
        "P0_reproduction": p0,
        "P1_economic": {"netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
                        "netAboveBaseline_B_pistaA_C1off": net is not None and b["netEur_NET"] is not None and net > b["netEur_NET"],
                        "grossAboveCosts": gross is not None and costs is not None and gross > costs},
        "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < 0.30,
                    "breachEvents0": a["ddBreachEventsAtOrAbove30Pct"] == 0, "floorGuardEvents0": a["floorGuardEvents"] == 0},
        "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                          "inactiveMonths0": a.get("inactiveMonths") == 0},
        "P4_uncertainty": {"perLegNetCi95LowerAbove0": bool(cir.get("ciValid")) and lo is not None and lo > 0,
                           "blocks48h": cir.get("blocks48h"), "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": cir.get("ciValid")},
        "P5_hard21_reported": dict(a["hard21"], closedCycles=a["closedCycles"],
                                   ownerHard21Met=a["hard21"].get("all_eligible_weeks_ge_21") is True,
                                   baseline=dict(b["hard21"], closedCycles=b["closedCycles"])),
        "P6_robustness_reported": {"netWithoutBestMonthEur": None if net is None or best_month is None else net - best_month,
                                   "bestMonthNetEur": best_month, "topSymbol": top_sym,
                                   "topSymbolNetEur": per_sym_net.get(top_sym) if top_sym else None},
        "P7_protections": {"ownerSpecChanged": owner_spec_changed, "protectionMismatches": tel[cand].get("protectionMismatches"),
                           "expC1DeclaredRelaxations": "see expC1ConstraintCleanup telemetry (margin 0.40E->0.50E, per-position WCL -> single cap)"},
        "P8_oos": {"window": DEV_WINDOW, "oos_rows_seen": oos_rows},
    }
    all_pass = bool(p0 and all(gates["P1_economic"].values()) and all(gates["P2_risk"].values())
                    and gates["P3_recurrence"]["positiveMonthsAtLeast9of12"] and gates["P3_recurrence"]["inactiveMonths0"]
                    and gates["P4_uncertainty"]["perLegNetCi95LowerAbove0"])
    gates["allPreregisteredGatesPassed"] = all_pass
    fx4 = symbols[cand]["fx4"]
    kill = {
        "runInvalid_P0Failed": not p0,
        "expC1NotPromoted": bool((net is not None and b["netEur_NET"] is not None and net <= b["netEur_NET"]) or pos < 6
                                 or (ddB is not None and ddB >= 0.30) or owner_spec_changed),
        "fx4StaysInformational": bool(fx4["legs"] > 0 and fx4["netEur_NET"] < 0),
    }
    d = lambda x, y, k: None if x.get(k) is None or y.get(k) is None else x[k] - y[k]
    comparisons = {
        "effectC1_candidateMinusBaseline": {k: d(a, b, k) for k in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur", "netEur_NET")},
        "effectAUnderC1_candidateMinusLegacyC1on": {k: d(a, econ[leg], k) for k in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur", "netEur_NET")},
    }
    return {"schema": "mxm.expab-c1.combined.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "universe": "ROSTER_17", "oos_rows_seen": oos_rows,
            "arms": {x["arm_id"]: x["role"] for x in EXP_AB_C1_ARMS}, "expC1On": c1_on,
            "preregistration": "team/quant-51770335371-exp-ab-postmortem.md sha256 9877c8538e70ccd0f8c0a07e43581b605efd24cb13cb3e567dda34bf60af20d8",
            "reproduction": repro, "econ": econ, "monthlyNetEur": monthly, "perLegNet": ci,
            "passiveTelemetryReconciliation": recon,
            "symbolMonthExitReason": {aid: tel[aid].get("symbolMonthExitReason") for aid in ids},
            "dynamicMonetaryRoleAndSymbolAttribution": symbols,
            "comparisons_preregistered": comparisons, "gates": gates, "killSwitch": kill,
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "PREREGISTERED_PARAMETERS_FIXED_IN_CODE; NO PISTA A TUNING",
            "verdict_epistemic": "UNDEMONSTRATED"}



# EXP-AB+C1 V1/V2 time-stop ablation Dev run (opt-in, --exp-ab-c1-v1v2). SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false.
# Preregistered in team/quant-51799411516-combined-postmortem.md (sha256 2bda271f...cc30, section 3): 4 clean arms on the real
# roster 17 (NO U25), annual_2024_2025 only, OOS guard fail-closed. Rule 4 (PISTAA_NO_PROGRESS_TIME_STOP) ablation only:
# V1 = Disabled, V2 = AdverseOnly. Every other Track A rule, the initial stop, FloorGuard, WCL and DD < 30% are untouched.
EXP_AB_C1_V1V2_ARMS = (
    {"arm_id": "N1_control", "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True,
     "pistaA": False, "pistaB": False, "c1": False, "tsm": "Standard",
     "role": "control: CompactAlpha H1 + legacy exit, roster 17, passive telemetry only (must reproduce N1)"},
    {"arm_id": "B_pistaA_C1on", "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True, "aba": True, "abb": True, "c1": True,
     "pistaA": True, "pistaB": True, "tsm": "Standard",
     "role": "baseline: Track B + Track A (rule 4 Standard) + EXP-C1 ON, roster 17 (must reproduce B_pistaA_C1on of 51799411516 exactly)"},
    {"arm_id": "V1_noTimeStop", "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True, "aba": True, "abb": True, "c1": True,
     "pistaA": True, "pistaB": True, "tsm": "Disabled",
     "role": "V1: baseline with rule 4 NO_PROGRESS_TIME_STOP disabled only (BE, chandelier, partial, initial stop, FloorGuard kept)"},
    {"arm_id": "V2_timeStopAdverseOnly", "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True, "aba": True, "abb": True, "c1": True,
     "pistaA": True, "pistaB": True, "tsm": "AdverseOnly",
     "role": "V2: baseline with rule 4 applied only when the current executable close is adverse to entry (dir*(close-entry) < 0)"},
)
EXP_AB_C1_V1V2_BASELINE_REFERENCE = {"runId": "51799411516", "netEur": 41.0240620806, "maxContinuousDrawdownFraction": 0.0890097789,
                                    "closedCycles": 144, "positiveMonths": 5}
EXP_AB_C1_V1V2_STOP_KILL_EUR = -100.0
EXP_AB_C1_V1V2_VARIANTS = ("V1_noTimeStop", "V2_timeStopAdverseOnly")


def _v1v2_ledger_reason_net(cycles_csv: Path) -> dict[str, float]:
    out: dict[str, float] = {}
    for c in _rows(cycles_csv):
        k = (c.get("exit_reason") or "").strip()
        out[k] = out.get(k, 0.0) + float(c["net_eur"])
    return out


def _v1v2_reconcile_family_horizon(t: dict[str, Any], cycles_csv: Path, net_arm: float | None) -> dict[str, Any]:
    """Reconcile the passive symbol x month x reason x family/horizon rows with the ledger aggregated over family
    (family is not a ledger column) and with the arm NET."""
    blk = t.get("symbolMonthExitReasonFamilyHorizon")
    if not isinstance(blk, dict) or blk.get("decisionNeutral") is not True or not isinstance(blk.get("rows"), list):
        return {"present": False, "reconciled": False}
    led: dict[tuple[str, str, str, int], dict[str, float]] = {}
    for c in _rows(cycles_csv):
        k = (c["symbol"], _c1_month(int(c["exit_ms"])), (c.get("exit_reason") or "").strip(), int(c["horizon"]))
        r = led.setdefault(k, {"legs": 0, "net": 0.0, "gross": 0.0})
        r["legs"] += 1
        r["net"] += float(c["net_eur"])
        r["gross"] += float(c["gross_mid_eur"])
    agg: dict[tuple[str, str, str, int], dict[str, float]] = {}
    for r in blk["rows"]:
        k = (r["symbol"], r["month"], r["exitReason"], int(r["horizonBars"]))
        a = agg.setdefault(k, {"legs": 0, "net": 0.0, "gross": 0.0})
        a["legs"] += int(r["legs"])
        a["net"] += float(r["netEur_NET"])
        a["gross"] += float(r["grossMidEur_BRUT"])
    ok = set(agg) == set(led)
    worst = 0.0
    for k, l in led.items():
        a = agg.get(k)
        if a is None:
            continue
        if a["legs"] != l["legs"]:
            ok = False
        worst = max(worst, abs(a["net"] - l["net"]), abs(a["gross"] - l["gross"]))
    sum_net = sum(float(r["netEur_NET"]) for r in blk["rows"])
    if worst > 1e-6 or net_arm is None or abs(sum_net - net_arm) > 1e-6:
        ok = False
    unknown = sum(int(r["legs"]) for r in blk["rows"] if r.get("family") == "UNKNOWN")
    return {"present": True, "reconciled": bool(ok), "rows": len(blk["rows"]), "maxAbsDiffVsLedger": worst,
            "sumNetEur": sum_net, "armNetEur": net_arm, "legsWithUnknownFamily": unknown}


def exp_ab_c1_v1v2_reading(stage: Path, out: Path, summaries: dict[str, Any], owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB+C1 V1/V2 reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag / mode leaks, scope / parity claim, protection
    changes, non-preregistered parameters, window after the Dev end, OOS rows, missing or unreconciled passive telemetry."""
    ids = [a["arm_id"] for a in EXP_AB_C1_V1V2_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel: dict[str, dict[str, Any]] = {}
    c1_on: dict[str, bool] = {}
    for arm in EXP_AB_C1_V1V2_ARMS:
        aid = arm["arm_id"]
        s = summaries[aid]
        t = s.get("expAb")
        if not isinstance(t, dict):
            raise SystemExit("MXM_EXP_AB_C1_V1V2_TELEMETRY_MISSING:" + aid)
        if (t.get("pistaA") is not arm["pistaA"] or t.get("pistaB") is not arm["pistaB"] or t.get("passiveTelemetry") is not True
                or t.get("combinedPassiveTelemetry") is not True or t.get("v1v2PassiveTelemetry") is not True):
            raise SystemExit("MXM_EXP_AB_C1_V1V2_FLAG_NOT_ISOLATED:" + aid)
        mode = t.get("pistaATimeStopMode", "Standard")
        if mode != arm["tsm"]:
            raise SystemExit("MXM_EXP_AB_C1_V1V2_TIME_STOP_MODE_NOT_ISOLATED:" + aid)
        c1 = s.get("expC1ConstraintCleanup")
        c1_on[aid] = isinstance(c1, dict) and c1.get("enabled") is True
        if c1_on[aid] is not bool(arm["c1"]):
            raise SystemExit("MXM_EXP_AB_C1_V1V2_EXPC1_FLAG_NOT_ISOLATED:" + aid)
        if "remediationR1" in s or "remediationD2" in s or "expS1" in s:
            raise SystemExit("MXM_EXP_AB_C1_V1V2_FOREIGN_FLAG_LEAK:" + aid)
        if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False:
            raise SystemExit("MXM_EXP_AB_C1_V1V2_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
        if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
                or (t.get("protectionMismatches") or []) != []:
            raise SystemExit("MXM_EXP_AB_C1_V1V2_PROTECTION_CHANGED:" + aid)
        prm = {k: float(v) for k, v in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
        if prm != EXP_AB_PISTA_A_PREREGISTERED or not _ab_pista_b_params_ok(t, arm["pistaB"]):
            raise SystemExit("MXM_EXP_AB_C1_V1V2_PARAMETERS_NOT_PREREGISTERED:" + aid)
        we = t.get("windowEndUtcMs")
        if we is None or int(we) > OOS_BOUNDARY_MS:
            raise SystemExit("MXM_EXP_AB_C1_V1V2_WINDOW_AFTER_DEV_END:" + aid)
        tel[aid] = t
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        raise SystemExit("MXM_EXP_AB_C1_V1V2_OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    for aid, e in evals.items():
        evaluated = sorted(((e.get("aggregation") or {}).get("symbols")) or [])
        if evaluated and tuple(evaluated) != tuple(sorted(ROSTER_17)):
            raise SystemExit("MXM_EXP_AB_C1_V1V2_UNIVERSE_NOT_ROSTER17:" + aid)
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek",
                                             "all_eligible_weeks_ge_21")}
        x["closedCycles"] = (e.get("cycles") or {}).get("closed")
        rn = _v1v2_ledger_reason_net(stage / aid / "cycles.csv")
        x["netByExitReason"] = dict(sorted(rn.items()))
        x["stopPlusStopGapNetEur"] = rn.get("STOP", 0.0) + rn.get("STOP_GAP", 0.0)
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    ci = {aid: _ab_cycle_net_ci(stage / aid / "cycles.csv") for aid in ids}
    recon = {aid: _c1_reconcile_telemetry(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    recon_fh = {aid: _v1v2_reconcile_family_horizon(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    for aid in ids:
        if not recon[aid]["reconciled"] or not recon_fh[aid]["reconciled"]:
            raise SystemExit("MXM_EXP_AB_C1_V1V2_PASSIVE_TELEMETRY_NOT_RECONCILED:" + aid)
    symbols = {aid: _c1_symbol_report(aid, evals[aid], tel[aid], stage / aid / "exp_q1_opportunities.csv") for aid in ids}

    c, b = econ["N1_control"], econ["B_pistaA_C1on"]
    ref = EXP_AB_C1_V1V2_BASELINE_REFERENCE
    repro = {
        "N1_control": {"reference": EXP_AB_N1_REFERENCE, "netEur": c["netEur_NET"], "ddEnvelopeB": c["ddEnvelopeB"],
                       "netOk": c["netEur_NET"] is not None and abs(c["netEur_NET"] - EXP_AB_N1_REFERENCE["netEur"]) <= 5e-5,
                       "ddOk": c["ddEnvelopeB"] is not None and abs(c["ddEnvelopeB"] - EXP_AB_N1_REFERENCE["maxContinuousDrawdownFraction"]) <= 5e-5},
        "B_pistaA_C1on": {"reference": ref, "netEur": b["netEur_NET"], "ddEnvelopeB": b["ddEnvelopeB"], "closedCycles": b["closedCycles"],
                          "positiveMonths": sum(1 for v in monthly["B_pistaA_C1on"].values() if v > 0)},
    }
    rb = repro["B_pistaA_C1on"]
    rb["netOk"] = rb["netEur"] is not None and abs(rb["netEur"] - ref["netEur"]) <= EXP_AB_C1_REPRO_TOL_EUR
    rb["ddOk"] = rb["ddEnvelopeB"] is not None and abs(rb["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_REPRO_TOL_DD
    rb["cyclesOk"] = rb["closedCycles"] == ref["closedCycles"]
    rb["positiveMonthsOk"] = rb["positiveMonths"] == ref["positiveMonths"]
    p0 = bool(repro["N1_control"]["netOk"] and repro["N1_control"]["ddOk"] and rb["netOk"] and rb["ddOk"] and rb["cyclesOk"] and rb["positiveMonthsOk"])
    repro["P0_reproductionPassed"] = p0

    gates: dict[str, Any] = {}
    kill: dict[str, Any] = {"runInvalid_P0Failed": not p0, "runInvalid_protectionChanged": owner_spec_changed}
    for vid in EXP_AB_C1_V1V2_VARIANTS:
        a = econ[vid]
        net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
        months = monthly[vid]
        pos = sum(1 for v in months.values() if v > 0)
        ddA, ddB = a["ddExactA"], a["ddEnvelopeB"]
        cir = ci[vid]
        lo = (cir.get("ci95BlockBootstrap48h") or [None, None])[0]
        best_month = max(months.values()) if months else None
        ex_best = None if net is None or best_month is None else net - best_month
        stop_net = a["stopPlusStopGapNetEur"]
        g = {
            "P0_reproduction": p0,
            "P1_economic": {"netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
                            "netNotBelowBaseline_B_pistaA_C1on": net is not None and b["netEur_NET"] is not None and net >= b["netEur_NET"],
                            "grossAboveCosts": gross is not None and costs is not None and gross > costs},
            "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < 0.30,
                        "breachEvents0": a["ddBreachEventsAtOrAbove30Pct"] == 0,
                        "floorGuardEvents": a["floorGuardEvents"], "baselineFloorGuardEvents": b["floorGuardEvents"],
                        "floorGuardNotIncreasedVsBaseline": a["floorGuardEvents"] is not None and b["floorGuardEvents"] is not None
                        and a["floorGuardEvents"] <= b["floorGuardEvents"]},
            "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                              "inactiveMonths0": a.get("inactiveMonths") == 0},
            "P4_uncertainty": {"perLegNetCi95LowerAbove0": bool(cir.get("ciValid")) and lo is not None and lo > 0,
                               "blocks48h": cir.get("blocks48h"), "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": cir.get("ciValid")},
            "P5_hard21_reported": dict(a["hard21"], closedCycles=a["closedCycles"],
                                       ownerHard21Met=a["hard21"].get("all_eligible_weeks_ge_21") is True,
                                       baseline=dict(b["hard21"], closedCycles=b["closedCycles"])),
            "P6_robustness": {"exBestMonthNetAbove0": ex_best is not None and ex_best > 0, "netWithoutBestMonthEur": ex_best,
                              "bestMonthNetEur": best_month, "stopPlusStopGapNetEur": stop_net,
                              "stopPlusStopGapAtLeastMinus100Eur": stop_net >= EXP_AB_C1_V1V2_STOP_KILL_EUR,
                              "baselineStopPlusStopGapNetEur": b["stopPlusStopGapNetEur"]},
            "P7_protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                               "protectionMismatches": tel[vid].get("protectionMismatches"), "timeStopMode": tel[vid].get("pistaATimeStopMode")},
            "P8_oos": {"window": DEV_WINDOW, "oos_rows_seen": oos_rows},
        }
        p2 = g["P2_risk"]
        g["allPreregisteredGatesPassed"] = bool(
            p0 and all(g["P1_economic"].values()) and p2["ddALeDdBBelow30Pct"] and p2["breachEvents0"] and p2["floorGuardNotIncreasedVsBaseline"]
            and g["P3_recurrence"]["positiveMonthsAtLeast9of12"] and g["P3_recurrence"]["inactiveMonths0"]
            and g["P4_uncertainty"]["perLegNetCi95LowerAbove0"] and g["P6_robustness"]["exBestMonthNetAbove0"]
            and g["P6_robustness"]["stopPlusStopGapAtLeastMinus100Eur"] and not owner_spec_changed and oos_rows == 0)
        gates[vid] = g
        kill[vid] = {
            "variantRejected_stopPlusStopGapBelowMinus100Eur": stop_net < EXP_AB_C1_V1V2_STOP_KILL_EUR,
            "variantRejected_ddAtOrAbove30Pct": ddB is None or ddB >= 0.30,
            "variantRejected_belowBaseline": net is None or b["netEur_NET"] is None or net < b["netEur_NET"],
        }
    d = lambda x, y, k: None if x.get(k) is None or y.get(k) is None else x[k] - y[k]
    comparisons = {vid + "_minus_baseline": {k: d(econ[vid], b, k) for k in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur",
                                                                            "netEur_NET", "stopPlusStopGapNetEur")}
                   for vid in EXP_AB_C1_V1V2_VARIANTS}
    return {"schema": "mxm.expab-c1.v1v2.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "universe": "ROSTER_17", "oos_rows_seen": oos_rows,
            "arms": {x["arm_id"]: x["role"] for x in EXP_AB_C1_V1V2_ARMS}, "expC1On": c1_on,
            "timeStopMode": {aid: tel[aid].get("pistaATimeStopMode", "Standard") for aid in ids},
            "preregistration": "team/quant-51799411516-combined-postmortem.md sha256 2bda271f94106d53496df941ec249ba5bbf91e5eda500303bccd97624f70cc30",
            "reproduction": repro, "econ": econ, "monthlyNetEur": monthly, "perLegNet": ci,
            "passiveTelemetryReconciliation": recon, "familyHorizonReconciliation": recon_fh,
            "symbolMonthExitReason": {aid: tel[aid].get("symbolMonthExitReason") for aid in ids},
            "symbolMonthExitReasonFamilyHorizon": {aid: tel[aid].get("symbolMonthExitReasonFamilyHorizon") for aid in ids},
            "rule4TimeStopState": {aid: tel[aid].get("rule4TimeStopState") for aid in ids},
            "floorGuardContext": {aid: tel[aid].get("floorGuardContext") for aid in ids},
            "dynamicMonetaryRoleAndSymbolAttribution": symbols,
            "comparisons_preregistered": comparisons, "gates": gates, "killSwitch": kill,
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "PREREGISTERED_RULE4_ABLATION_ONLY; NO SYMBOL SELECTION; NO PISTA A PARAMETER TUNING",
            "verdict_epistemic": "UNDEMONSTRATED"}


# EXP-AB+C1 V3 2x2 Dev run on top of V2 (opt-in, --exp-ab-c1-v3). SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false.
# Preregistered in team/quant-51817011817-v2-postmortem.md (sha256 a6d4ffda...160e, section 7) and validated by MXM DIRECTOR
# (ask-5w77ua): 4 arms on the real roster 17 (NO U25), annual_2024_2025 only, OOS guard fail-closed. Every arm = V2 (Track B +
# Track A rule 4 AdverseOnly + EXP-C1 ON). Factor A = XIX-A OR rule with causal class x family x horizon pooling (same Core
# adapter config, strictly more restrictive); Factor B = B2 emits at H {8, 12, 24} (same event, same frozen formulas).
# DD < 30%, HARD21, real costs, SOFT_DEMOTED, the XIX-A breaker, the initial stop, FloorGuard and WCL are untouched. NO SYMBOL LIST.
EXP_AB_C1_V3_ARMS = tuple(
    {"arm_id": aid, "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True, "abv3": True, "aba": True, "abb": True, "c1": True,
     "pistaA": True, "pistaB": True, "tsm": "AdverseOnly", "v3a": v3a, "v3b": v3b, "role": role}
    for aid, v3a, v3b, role in (
        ("V2_control", False, False, "control: V2 = Track B + Track A rule 4 AdverseOnly + EXP-C1 ON, A off, B off (must reproduce V2 of 51817011817 exactly)"),
        ("V3A", True, False, "V3A: V2 + Factor A (XIX-A OR class x family x horizon causal pooling, strictly more restrictive)"),
        ("V3B", False, True, "V3B: V2 + Factor B (B2 emits at H {8, 12, 24} on the same event and frozen formulas)"),
        ("V3AB", True, True, "V3AB: V2 + Factor A + Factor B"),
    ))
EXP_AB_C1_V3_CONTROL_REFERENCE = {"runId": "51817011817", "arm": "V2_timeStopAdverseOnly", "netEur": 43.77137882845891,
                                  "maxContinuousDrawdownFraction": 0.0691563888101643, "closedCycles": 141, "positiveMonths": 7,
                                  "bestSymbol": "USDJPY", "bestSymbolNetEur": 27.20, "netWithoutBestSymbolEur": 16.57}
EXP_AB_C1_V3_B_REFERENCE = {"runId": "51799411516", "arm": "B_pistaA_C1on", "netEur": 41.0240620806, "documentedOnly": True}
EXP_AB_C1_V3_REPRO_TOL_EUR = 1e-6
EXP_AB_C1_V3_REPRO_TOL_DD = 1e-6
EXP_AB_C1_V3_STOP_KILL_EUR = -100.0
EXP_AB_C1_V3_VARIANTS = ("V3A", "V3B", "V3AB")
EXP_AB_C1_V3_ALPHA = 0.05
EXP_AB_C1_V3_BONFERRONI_Q = (EXP_AB_C1_V3_ALPHA / len(EXP_AB_C1_V3_VARIANTS) / 2, 1 - EXP_AB_C1_V3_ALPHA / len(EXP_AB_C1_V3_VARIANTS) / 2)
EXP_AB_C1_V3_B2_NEW_HORIZONS = (8, 12)
EXP_AB_C1_V3_B2_COST_TO_BRUT_KILL = 0.5
EXP_AB_C1_V3_B2_FAMILY = "PISTAB_B2_VOLREGIME"
EXP_AB_C1_V3_PREREGISTRATION = ("team/quant-51817011817-v2-postmortem.md sha256 a6d4ffdab03062d3524a539f5c0cb3cbac25858850c76d1515bf00068848160e"
                                " section 7; DIRECTOR ask-5w77ua")


def _v3_pista_b_params_ok(t: dict[str, Any], v3b: bool) -> bool:
    """Frozen Track B literals plus, only when Factor B is ON, b2.additionalHorizonsHours == [8, 12] (absent otherwise)."""
    prm = t.get("pistaBParameters")
    if not isinstance(prm, dict) or not isinstance(prm.get("b2"), dict):
        return False
    b2 = dict(prm["b2"])
    extra = b2.pop("additionalHorizonsHours", None)
    if (v3b and _ab_norm(extra) != _ab_norm(list(EXP_AB_C1_V3_B2_NEW_HORIZONS))) or (not v3b and extra is not None):
        return False
    return _ab_pista_b_params_ok({"pistaBParameters": dict(prm, b2=b2)}, True)


def _v3_cycle_pairs(cycles_csv: Path) -> list[tuple[int, float]]:
    pairs = []
    for c in _rows(cycles_csv):
        try:
            pairs.append((int(c["entry_ms"]), float(c["net_eur"])))
        except (KeyError, TypeError, ValueError):
            continue
    return pairs


def _v3_uncertainty(pairs: list[tuple[int, float]]) -> dict[str, Any]:
    """Same 48h block bootstrap (N_BOOT, SEED) as every EXP-AB reading; CI95 plus the Bonferroni alpha/3 CI (98.33%) and a
    one-sided bootstrap p-value p = (1 + #{mean* <= 0}) / (N + 1) used for the Holm step-down over the 3 variants."""
    blocks = len({ms // BLOCK_MS for ms, _ in pairs})
    valid = blocks >= EXP_AB_MIN_BOOTSTRAP_BLOCKS
    boot = sorted(block_bootstrap(pairs, _mean)) if valid else []
    pick = lambda q: boot[int(q * (len(boot) - 1))] if boot else None
    p = (1 + sum(1 for v in boot if v <= 0)) / (len(boot) + 1) if boot else None
    return {"closedLegs": len(pairs), "meanNetEurPerLeg": _mean([v for _, v in pairs]), "blocks48h": blocks,
            "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": valid, "nBoot": N_BOOT, "seed": SEED,
            "ci95BlockBootstrap48h": [pick(0.025), pick(0.975)],
            "ciBonferroni9833BlockBootstrap48h": [pick(EXP_AB_C1_V3_BONFERRONI_Q[0]), pick(EXP_AB_C1_V3_BONFERRONI_Q[1])],
            "bonferroniPercentiles": list(EXP_AB_C1_V3_BONFERRONI_Q), "bootstrapOneSidedPValue": p}


def _v3_holm(pvals: dict[str, float | None], alpha: float = EXP_AB_C1_V3_ALPHA) -> dict[str, Any]:
    """Holm-Bonferroni step-down over the 3 preregistered variants (a missing p-value counts as 1.0 = not rejected)."""
    order = sorted(pvals, key=lambda k: (1.0 if pvals[k] is None else pvals[k], k))
    m, steps, stop = len(order), [], False
    for i, k in enumerate(order):
        thr = alpha / (m - i)
        p = 1.0 if pvals[k] is None else float(pvals[k])
        rej = (not stop) and p <= thr
        stop = stop or not rej
        steps.append({"step": i + 1, "variant": k, "pValue": pvals[k], "threshold": thr, "nullRejected": rej})
    return {"alpha": alpha, "m": m, "method": "HOLM_STEP_DOWN_ONE_SIDED_BLOCK_BOOTSTRAP_48H", "steps": steps,
            "rejected": {s["variant"]: s["nullRejected"] for s in steps}}


def _v3_b2_new_horizons(t: dict[str, Any]) -> dict[str, Any]:
    rows = ((t.get("symbolMonthExitReasonFamilyHorizon") or {}).get("rows")) or []
    out = {"family": EXP_AB_C1_V3_B2_FAMILY, "horizonsBars": list(EXP_AB_C1_V3_B2_NEW_HORIZONS), "legs": 0,
           "grossMidEur_BRUT": 0.0, "costsSpreadCommissionSlippageEur": 0.0, "swapEur": 0.0, "netEur_NET": 0.0, "byHorizon": {}}
    for r in rows:
        if r.get("family") != EXP_AB_C1_V3_B2_FAMILY or int(r.get("horizonBars") or 0) not in EXP_AB_C1_V3_B2_NEW_HORIZONS:
            continue
        h = out["byHorizon"].setdefault(str(int(r["horizonBars"])), {"legs": 0, "grossMidEur_BRUT": 0.0, "costsSpreadCommissionSlippageEur": 0.0,
                                                                    "swapEur": 0.0, "netEur_NET": 0.0})
        for d in (out, h):
            d["legs"] += int(r.get("legs") or 0)
            for k in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur", "netEur_NET"):
                d[k] += float(r.get(k) or 0.0)
    g, c = out["grossMidEur_BRUT"], out["costsSpreadCommissionSlippageEur"]
    out["costToBrut"] = c / g if g > 0 else None
    return out


def exp_ab_c1_v3_reading(stage: Path, out: Path, summaries: dict[str, Any], owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB+C1 V3 2x2 reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag / factor / mode leaks, scope / parity claim,
    protection changes, non-preregistered parameters, window after the Dev end, OOS rows, missing or unreconciled telemetry."""
    ids = [a["arm_id"] for a in EXP_AB_C1_V3_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel: dict[str, dict[str, Any]] = {}
    for arm in EXP_AB_C1_V3_ARMS:
        aid = arm["arm_id"]
        s = summaries[aid]
        t = s.get("expAb")
        if not isinstance(t, dict) or not isinstance(t.get("v3"), dict):
            raise SystemExit("MXM_EXP_AB_C1_V3_TELEMETRY_MISSING:" + aid)
        v = t["v3"]
        if (t.get("pistaA") is not True or t.get("pistaB") is not True or t.get("passiveTelemetry") is not True
                or t.get("combinedPassiveTelemetry") is not True or t.get("v1v2PassiveTelemetry") is not True
                or v.get("passiveTelemetry") is not True):
            raise SystemExit("MXM_EXP_AB_C1_V3_FLAG_NOT_ISOLATED:" + aid)
        if v.get("factorA_classFamilyHorizonPooling") is not arm["v3a"] or v.get("factorB_b2MultiHorizon") is not arm["v3b"]:
            raise SystemExit("MXM_EXP_AB_C1_V3_FACTOR_NOT_ISOLATED:" + aid)
        horizons = [24] if not arm["v3b"] else sorted(EXP_AB_C1_V3_B2_NEW_HORIZONS + (24,))
        if (v.get("b2EmissionHorizonsHours") != horizons or v.get("b2MultiHorizonLiteralsVerified") is not True
                or v.get("classPoolAdapterConfigEqualsCoreDefault") is not True):
            raise SystemExit("MXM_EXP_AB_C1_V3_FACTOR_PARAMETERS_NOT_PREREGISTERED:" + aid)
        if not arm["v3a"] and int(v.get("classRejectsApplied") or 0) != 0:
            raise SystemExit("MXM_EXP_AB_C1_V3_FACTOR_A_LEAK:" + aid)
        if t.get("pistaATimeStopMode", "Standard") != arm["tsm"]:
            raise SystemExit("MXM_EXP_AB_C1_V3_TIME_STOP_MODE_NOT_ISOLATED:" + aid)
        c1 = s.get("expC1ConstraintCleanup")
        if not (isinstance(c1, dict) and c1.get("enabled") is True):
            raise SystemExit("MXM_EXP_AB_C1_V3_EXPC1_FLAG_NOT_ISOLATED:" + aid)
        if "remediationR1" in s or "remediationD2" in s or "expS1" in s:
            raise SystemExit("MXM_EXP_AB_C1_V3_FOREIGN_FLAG_LEAK:" + aid)
        if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False:
            raise SystemExit("MXM_EXP_AB_C1_V3_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
        if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
                or (t.get("protectionMismatches") or []) != []:
            raise SystemExit("MXM_EXP_AB_C1_V3_PROTECTION_CHANGED:" + aid)
        prm = {k: float(x) for k, x in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
        if prm != EXP_AB_PISTA_A_PREREGISTERED or not _v3_pista_b_params_ok(t, arm["v3b"]):
            raise SystemExit("MXM_EXP_AB_C1_V3_PARAMETERS_NOT_PREREGISTERED:" + aid)
        we = t.get("windowEndUtcMs")
        if we is None or int(we) > OOS_BOUNDARY_MS:
            raise SystemExit("MXM_EXP_AB_C1_V3_WINDOW_AFTER_DEV_END:" + aid)
        tel[aid] = t
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        raise SystemExit("MXM_EXP_AB_C1_V3_OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    for aid, e in evals.items():
        evaluated = sorted(((e.get("aggregation") or {}).get("symbols")) or [])
        if evaluated and tuple(evaluated) != tuple(sorted(ROSTER_17)):
            raise SystemExit("MXM_EXP_AB_C1_V3_UNIVERSE_NOT_ROSTER17:" + aid)
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek",
                                             "all_eligible_weeks_ge_21")}
        x["closedCycles"] = (e.get("cycles") or {}).get("closed")
        rn = _v1v2_ledger_reason_net(stage / aid / "cycles.csv")
        x["netByExitReason"] = dict(sorted(rn.items()))
        x["stopPlusStopGapNetEur"] = rn.get("STOP", 0.0) + rn.get("STOP_GAP", 0.0)
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    unc = {aid: _v3_uncertainty(_v3_cycle_pairs(stage / aid / "cycles.csv")) for aid in ids}
    recon = {aid: _c1_reconcile_telemetry(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    recon_fh = {aid: _v1v2_reconcile_family_horizon(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    for aid in ids:
        if not recon[aid]["reconciled"] or not recon_fh[aid]["reconciled"]:
            raise SystemExit("MXM_EXP_AB_C1_V3_PASSIVE_TELEMETRY_NOT_RECONCILED:" + aid)
    symbols = {aid: _c1_symbol_report(aid, evals[aid], tel[aid], stage / aid / "exp_q1_opportunities.csv") for aid in ids}

    def ex_best_symbol(aid: str) -> dict[str, Any]:
        per = symbols[aid]["perSymbol"]
        if not per:
            return {"bestSymbol": None, "bestSymbolNetEur": None, "netWithoutBestSymbolEur": None}
        best = max(sorted(per), key=lambda k: per[k]["netEur_NET"])
        net = econ[aid]["netEur_NET"]
        return {"bestSymbol": best, "bestSymbolNetEur": per[best]["netEur_NET"],
                "netWithoutBestSymbolEur": None if net is None else net - per[best]["netEur_NET"]}

    c = econ["V2_control"]
    ref = EXP_AB_C1_V3_CONTROL_REFERENCE
    rc = {"reference": ref, "bReferenceDocumentedOnly": EXP_AB_C1_V3_B_REFERENCE, "netEur": c["netEur_NET"], "ddEnvelopeB": c["ddEnvelopeB"],
          "closedCycles": c["closedCycles"], "positiveMonths": sum(1 for v in monthly["V2_control"].values() if v > 0)}
    rc["netOk"] = rc["netEur"] is not None and abs(rc["netEur"] - ref["netEur"]) <= EXP_AB_C1_V3_REPRO_TOL_EUR
    rc["ddOk"] = rc["ddEnvelopeB"] is not None and abs(rc["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_V3_REPRO_TOL_DD
    rc["cyclesOk"] = rc["closedCycles"] == ref["closedCycles"]
    rc["positiveMonthsOk"] = rc["positiveMonths"] == ref["positiveMonths"]
    p0 = bool(rc["netOk"] and rc["ddOk"] and rc["cyclesOk"] and rc["positiveMonthsOk"])
    repro = {"V2_control": rc, "P0_reproductionPassed": p0}
    holm = _v3_holm({vid: unc[vid]["bootstrapOneSidedPValue"] for vid in EXP_AB_C1_V3_VARIANTS})
    v3tel = {aid: {k: tel[aid].get(k) for k in ("v3", "rule4MidCounterfactual", "entrySessionBucket", "d0AndStopLoss",
                                                 "b2ConfirmationAtEntry", "adapterClassState", "shadowByClass")} for aid in ids}

    gates: dict[str, Any] = {}
    kill: dict[str, Any] = {"runInvalid_P0Failed": not p0, "runInvalid_protectionChanged": owner_spec_changed}
    arm_by_id = {x["arm_id"]: x for x in EXP_AB_C1_V3_ARMS}
    for vid in EXP_AB_C1_V3_VARIANTS:
        a, arm = econ[vid], arm_by_id[vid]
        net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
        months = monthly[vid]
        pos = sum(1 for x in months.values() if x > 0)
        ddA, ddB = a["ddExactA"], a["ddEnvelopeB"]
        u = unc[vid]
        lo95, lo983 = u["ci95BlockBootstrap48h"][0], u["ciBonferroni9833BlockBootstrap48h"][0]
        best_month = max(months.values()) if months else None
        ex_best = None if net is None or best_month is None else net - best_month
        exs = ex_best_symbol(vid)
        stop_net = a["stopPlusStopGapNetEur"]
        v3 = tel[vid]["v3"]
        conf = tel[vid].get("b2ConfirmationAtEntry") or {}
        cls = tel[vid].get("adapterClassState") or {}
        g = {
            "P0_reproduction": p0,
            "P1_economic": {"netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
                            "netNotBelowV2Control": net is not None and c["netEur_NET"] is not None and net >= c["netEur_NET"],
                            "grossAboveCosts": gross is not None and costs is not None and gross > costs},
            "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < 0.30,
                        "breachEvents0": a["ddBreachEventsAtOrAbove30Pct"] == 0,
                        "floorGuardEvents": a["floorGuardEvents"], "v2ControlFloorGuardEvents": c["floorGuardEvents"],
                        "floorGuardNotIncreasedVsV2": a["floorGuardEvents"] is not None and c["floorGuardEvents"] is not None
                        and a["floorGuardEvents"] <= c["floorGuardEvents"]},
            "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                              "inactiveMonths0": a.get("inactiveMonths") == 0},
            "P4_uncertainty": {"perLegNetCi95LowerAbove0": bool(u["ciValid"]) and lo95 is not None and lo95 > 0,
                               "perLegNetCiBonferroni9833LowerAbove0": bool(u["ciValid"]) and lo983 is not None and lo983 > 0,
                               "holmNullRejected": holm["rejected"][vid],
                               "blocks48h": u["blocks48h"], "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": u["ciValid"]},
            "P5_hard21_reported": dict(a["hard21"], closedCycles=a["closedCycles"],
                                       ownerHard21Met=a["hard21"].get("all_eligible_weeks_ge_21") is True,
                                       v2Control=dict(c["hard21"], closedCycles=c["closedCycles"]),
                                       b2EmittedEvents=v3.get("b2EmittedEvents"),
                                       executedB2Positions=conf.get("executedB2Positions"),
                                       executedB2IndependentEvents=conf.get("executedB2IndependentEvents")),
            "P6_robustness": {"exBestMonthNetAbove0": ex_best is not None and ex_best > 0, "netWithoutBestMonthEur": ex_best,
                              "bestMonthNetEur": best_month,
                              "exBestSymbolNetAbove0": exs["netWithoutBestSymbolEur"] is not None and exs["netWithoutBestSymbolEur"] > 0,
                              **exs, "v2ControlExBestSymbol": ex_best_symbol("V2_control"),
                              "stopPlusStopGapNetEur": stop_net,
                              "stopPlusStopGapAtLeastMinus100Eur": stop_net >= EXP_AB_C1_V3_STOP_KILL_EUR,
                              "v2ControlStopPlusStopGapNetEur": c["stopPlusStopGapNetEur"]},
            "P7_protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                               "protectionMismatches": tel[vid].get("protectionMismatches"), "timeStopMode": tel[vid].get("pistaATimeStopMode"),
                               "classPoolAdapterConfigEqualsCoreDefault": v3.get("classPoolAdapterConfigEqualsCoreDefault")},
            "P8_oos": {"window": DEV_WINDOW, "oos_rows_seen": oos_rows},
        }
        p2, p4, p6 = g["P2_risk"], g["P4_uncertainty"], g["P6_robustness"]
        g["allPreregisteredGatesPassed"] = bool(
            p0 and all(g["P1_economic"].values()) and p2["ddALeDdBBelow30Pct"] and p2["breachEvents0"] and p2["floorGuardNotIncreasedVsV2"]
            and g["P3_recurrence"]["positiveMonthsAtLeast9of12"] and g["P3_recurrence"]["inactiveMonths0"]
            and p4["perLegNetCi95LowerAbove0"] and p4["perLegNetCiBonferroni9833LowerAbove0"]
            and p6["exBestMonthNetAbove0"] and p6["exBestSymbolNetAbove0"] and p6["stopPlusStopGapAtLeastMinus100Eur"]
            and not owner_spec_changed and oos_rows == 0)
        gates[vid] = g
        k = {"variantRejected_stopPlusStopGapBelowMinus100Eur": stop_net < EXP_AB_C1_V3_STOP_KILL_EUR,
             "variantRejected_ddAtOrAbove30Pct": ddB is None or ddB >= 0.30,
             "variantRejected_belowV2Control": net is None or c["netEur_NET"] is None or net < c["netEur_NET"]}
        if arm["v3b"]:
            nb = _v3_b2_new_horizons(tel[vid])
            ctb = nb["costToBrut"]
            k["factorB_b2NewHorizons"] = nb
            k["variantRejected_factorB_newHorizonsNetBelow0"] = nb["netEur_NET"] < 0
            k["variantRejected_factorB_costToBrutAbove0_5"] = ctb is not None and ctb > EXP_AB_C1_V3_B2_COST_TO_BRUT_KILL
            k["variantRejected_factorB_brutLe0WithCosts"] = nb["grossMidEur_BRUT"] <= 0 and nb["costsSpreadCommissionSlippageEur"] > 0
        if arm["v3a"]:
            fx = sorted(x for x in (cls.get("classTuplesEverDemoted") or []) if str(x).upper().startswith("CLASS:FX|"))
            k["factorA_fxClassTuplesEverDemoted"] = fx
            over = bool(fx) and (net is None or c["netEur_NET"] is None or net < c["netEur_NET"])
            if vid == "V3A":
                k["variantRejected_factorA_overDegradationFx"] = over
            else:
                k["informational_factorA_overDegradationFx"] = over
        k["variantRejected"] = any(v for kk, v in k.items() if kk.startswith("variantRejected_"))
        kill[vid] = k
    d = lambda x, y, kk: None if x.get(kk) is None or y.get(kk) is None else x[kk] - y[kk]
    comparisons = {vid + "_minus_V2_control": {kk: d(econ[vid], c, kk) for kk in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur",
                                                                               "netEur_NET", "stopPlusStopGapNetEur")}
                   for vid in EXP_AB_C1_V3_VARIANTS}
    eligible = [vid for vid in EXP_AB_C1_V3_VARIANTS if p0 and gates[vid]["allPreregisteredGatesPassed"]
                and holm["rejected"][vid] and not kill[vid]["variantRejected"]]
    return {"schema": "mxm.expab-c1.v3.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "universe": "ROSTER_17", "oos_rows_seen": oos_rows,
            "arms": {x["arm_id"]: x["role"] for x in EXP_AB_C1_V3_ARMS},
            "factors": {x["arm_id"]: {"A_classFamilyHorizonPooling": x["v3a"], "B_b2MultiHorizon": x["v3b"]} for x in EXP_AB_C1_V3_ARMS},
            "timeStopMode": {aid: tel[aid].get("pistaATimeStopMode", "Standard") for aid in ids},
            "preregistration": EXP_AB_C1_V3_PREREGISTRATION,
            "reproduction": repro, "econ": econ, "monthlyNetEur": monthly, "perLegNetUncertainty": unc, "holmBonferroni": holm,
            "passiveTelemetryReconciliation": recon, "familyHorizonReconciliation": recon_fh,
            "v3PassiveTelemetry": v3tel,
            "symbolMonthExitReasonFamilyHorizon": {aid: tel[aid].get("symbolMonthExitReasonFamilyHorizon") for aid in ids},
            "rule4TimeStopState": {aid: tel[aid].get("rule4TimeStopState") for aid in ids},
            "floorGuardContext": {aid: tel[aid].get("floorGuardContext") for aid in ids},
            "dynamicMonetaryRoleAndSymbolAttribution": symbols,
            "comparisons_preregistered": comparisons, "gates": gates, "killSwitch": kill,
            "variantsPassingAllGatesHolmAndKillSwitches": eligible,
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "PREREGISTERED_2X2_FACTOR_A_CLASS_POOLING_FACTOR_B_B2_HORIZONS_8_12_24; NO SYMBOL SELECTION; NO CORE / PISTA A / PISTA B PARAMETER TUNING",
            "verdict_epistemic": "UNDEMONSTRATED"}


# EXP-AB+C1 V4 2x2 Dev run on top of V2 (opt-in, --exp-ab-c1-v4). SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false.
# Preregistered in team/quant-51841546755-v3-postmortem.md (sha256 ca86b2f8...6f86, section 5) and approved by MXM DIRECTOR
# (ask-ymo44q): 4 arms on the real roster 17 (NO U25), annual_2024_2025 only, OOS guard fail-closed. Every arm = V2 (Track B +
# Track A rule 4 AdverseOnly + EXP-C1 ON) with the V3 and V4 passive telemetry. Factor P = persistent-evidence cooldown probe on
# the per-symbol XIX-A adapter AND the V3A class x family x horizon pool (P = V3 Factor A + persistence, one intervention);
# Factor G = reject a Track B candidate whose requested stop 1.35*sigma1h*sqrt(H) exceeds the existing 2.5% cap. ZERO new
# parameter, ZERO symbol list, B2 strictly at H24 (no H8/H12). DD < 30%, HARD21, real costs, SOFT_DEMOTED, the XIX-A breaker,
# FloorGuard and WCL are untouched.
EXP_AB_C1_V4_ARMS = tuple(
    {"arm_id": aid, "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True, "abv3": True, "abv4": True, "aba": True, "abb": True,
     "c1": True, "pistaA": True, "pistaB": True, "tsm": "AdverseOnly", "v3a": p, "v3b": False, "v4p": p, "v4g": g, "role": role}
    for aid, p, g, role in (
        ("V2_control", False, False, "control: V2 = Track B + Track A rule 4 AdverseOnly + EXP-C1 ON, P off, G off (must reproduce V2_control of 51817011817 / 51841546755 exactly)"),
        ("V4P", True, False, "V4P: V2 + Factor P (persistent-evidence cooldown probe on the per-symbol adapter and the V3A class pool; strictly more restrictive)"),
        ("V4G", False, True, "V4G: V2 + Factor G (reject Track B candidates whose requested stop 1.35*sigma1h*sqrt(H) > 2.5%, instead of clamping)"),
        ("V4PG", True, True, "V4PG: V2 + Factor P + Factor G"),
    ))
EXP_AB_C1_V4_CONTROL_REFERENCE = dict(EXP_AB_C1_V3_CONTROL_REFERENCE, reproducedByRun="51841546755", reproducedByArm="V2_control")
EXP_AB_C1_V4_REPRO_TOL_EUR = 1e-6
EXP_AB_C1_V4_REPRO_TOL_DD = 1e-6
EXP_AB_C1_V4_STOP_KILL_EUR = -100.0
EXP_AB_C1_V4_VARIANTS = ("V4P", "V4G", "V4PG")
EXP_AB_C1_V4_ALPHA = 0.05
EXP_AB_C1_V4_BONFERRONI_Q = (EXP_AB_C1_V4_ALPHA / len(EXP_AB_C1_V4_VARIANTS) / 2, 1 - EXP_AB_C1_V4_ALPHA / len(EXP_AB_C1_V4_VARIANTS) / 2)
EXP_AB_C1_V4_KG_MIN_EFFECTIVE_OBS = 10.0  # same MinObservationsForDemote as the XIX-A adapter (existing literal)
EXP_AB_C1_V4_KG_B2_BLOCK_MAX = 0.5
EXP_AB_C1_V4_STOP_SIGMA_MULTIPLE = 1.35
EXP_AB_C1_V4_MAX_STOP_FRACTION = 0.025
EXP_AB_C1_V4_PREREGISTRATION = ("team/quant-51841546755-v3-postmortem.md sha256 ca86b2f8e4db86c22c26572f339851f7f2e7c5bbf4752fb33f4dbd8c55266f86"
                                " section 5; DIRECTOR ask-ymo44q")


def _v4_unknown_family_legs(t: dict[str, Any]) -> int:
    """Legs whose family is UNKNOWN or empty in the passive symbol x month x reason x family/horizon rows (V3B lacuna, fail-closed)."""
    rows = ((t.get("symbolMonthExitReasonFamilyHorizon") or {}).get("rows")) or []
    return sum(int(r.get("legs") or 0) for r in rows if str(r.get("family") or "").strip() in ("", "UNKNOWN"))


def _v4_p4(u: dict[str, Any], holm_rejected: bool) -> dict[str, Any]:
    """P4: CI95 lower > 0 AND Bonferroni alpha/3 (98.33%) lower > 0 (both on the same valid 48h block bootstrap) AND Holm."""
    lo95, lo983 = (u.get("ci95BlockBootstrap48h") or [None])[0], (u.get("ciBonferroni9833BlockBootstrap48h") or [None])[0]
    valid = bool(u.get("ciValid"))
    out = {"perLegNetCi95LowerAbove0": valid and lo95 is not None and lo95 > 0,
           "perLegNetCiBonferroni9833LowerAbove0": valid and lo983 is not None and lo983 > 0,
           "holmNullRejected": bool(holm_rejected), "ci95Lower": lo95, "ciBonferroni9833Lower": lo983,
           "blocks48h": u.get("blocks48h"), "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": valid}
    out["passed"] = bool(out["perLegNetCi95LowerAbove0"] and out["perLegNetCiBonferroni9833LowerAbove0"] and out["holmNullRejected"])
    return out


def _v4_ex_best_symbol(per: dict[str, dict[str, Any]], net: float | None) -> dict[str, Any]:
    if not per or net is None:
        return {"bestSymbol": None, "bestSymbolNetEur": None, "netWithoutBestSymbolEur": None, "exBestSymbolNetAbove0": False}
    best = max(sorted(per), key=lambda k: per[k]["netEur_NET"])
    ex = net - per[best]["netEur_NET"]
    return {"bestSymbol": best, "bestSymbolNetEur": per[best]["netEur_NET"], "netWithoutBestSymbolEur": ex, "exBestSymbolNetAbove0": ex > 0}


def _v4_kill_factor_p(arm_tel: dict[str, Any], ctrl_tel: dict[str, Any]) -> dict[str, Any]:
    """K-P (over-degradation of the positive FX class, decision-changing in V4): reject P when a CLASS:fx|* tuple produced >= 1
    applied class rejection, or when the fx per-symbol tuples produced MORE applied soft-demote rejections than in V2_control
    (the increment is attributable to the persistent probe; asset class from the ex-ante terms map, no symbol list)."""
    fa = (arm_tel.get("symbolAdapterState") or {}).get("fxDegradation") or {}
    fc = (ctrl_tel.get("symbolAdapterState") or {}).get("fxDegradation") or {}
    cls = int(fa.get("fxClassRejectsApplied") or 0)
    sym, sym_c = int(fa.get("fxSymbolSoftDemotedRejectsApplied") or 0), int(fc.get("fxSymbolSoftDemotedRejectsApplied") or 0)
    return {"fxClassTuplesEverDemoted": list(fa.get("fxClassTuplesEverDemoted") or []), "fxClassRejectsApplied": cls,
            "fxSymbolTuplesEverDemoted": list(fa.get("fxSymbolTuplesEverDemoted") or []),
            "fxSymbolSoftDemotedRejectsApplied": sym, "v2ControlFxSymbolSoftDemotedRejectsApplied": sym_c,
            "variantRejected_factorP_fxOverDegradation": cls >= 1 or sym > sym_c}


def _v4_kill_factor_g(arm_tel: dict[str, Any], ctrl_tel: dict[str, Any]) -> dict[str, Any]:
    """K-G (blocking of a real edge): reject G when the matured shadow episodes of the G-rejected candidates have a positive
    (Newey-West weighted) mean NET bps with >= 10 effective observations, or when G removes > 50% of the B2 entries executed in
    V2_control (executed B2 positions) or blocks > 50% of the B2 candidates at the gate (b2CandidatesTotal)."""
    v = arm_tel.get("volCapRejectedTelemetry") or {}
    eff = float(v.get("shadowEffectiveObservations") or 0.0)
    wmean = v.get("shadowWeightedMeanNetBps")
    shadow_pos = eff >= EXP_AB_C1_V4_KG_MIN_EFFECTIVE_OBS and wmean is not None and float(wmean) > 0
    ea = ((arm_tel.get("b2ConfirmationAtEntry") or {}).get("executedB2Positions"))
    ec = ((ctrl_tel.get("b2ConfirmationAtEntry") or {}).get("executedB2Positions"))
    drop = None if ea is None or not ec else 1.0 - float(ea) / float(ec)
    rate = v.get("b2BlockRateAtGate")
    blocked = (drop is not None and drop > EXP_AB_C1_V4_KG_B2_BLOCK_MAX) or (rate is not None and float(rate) > EXP_AB_C1_V4_KG_B2_BLOCK_MAX)
    if ea is None or ec is None:
        blocked = True  # fail-closed: the cadence measure must exist
    return {"shadowEpisodes": v.get("shadowEpisodes"), "shadowEffectiveObservations": eff, "shadowWeightedMeanNetBps": wmean,
            "shadowMeanNetBps": v.get("shadowMeanNetBps"), "shadowSumNetBps": v.get("shadowSumNetBps"),
            "minEffectiveObservations": EXP_AB_C1_V4_KG_MIN_EFFECTIVE_OBS,
            "executedB2Positions": ea, "v2ControlExecutedB2Positions": ec, "executedB2DropVsV2Control": drop,
            "b2CandidatesTotal": v.get("b2CandidatesTotal"), "b2RejectsApplied": v.get("b2RejectsApplied"), "b2BlockRateAtGate": rate,
            "maxB2BlockFraction": EXP_AB_C1_V4_KG_B2_BLOCK_MAX,
            "variantRejected_factorG_shadowPositive": shadow_pos,
            "variantRejected_factorG_b2BlockedAbove50Pct": blocked}


def exp_ab_c1_v4_reading(stage: Path, out: Path, summaries: dict[str, Any], owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB+C1 V4 2x2 reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag / factor / mode leaks, scope / parity claim,
    protection changes, non-preregistered parameters, window after the Dev end, OOS rows, missing or unreconciled telemetry;
    legs with an unknown family invalidate the run."""
    ids = [a["arm_id"] for a in EXP_AB_C1_V4_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel: dict[str, dict[str, Any]] = {}
    for arm in EXP_AB_C1_V4_ARMS:
        aid = arm["arm_id"]
        s = summaries[aid]
        t = s.get("expAb")
        if not isinstance(t, dict) or not isinstance(t.get("v3"), dict) or not isinstance(t.get("v4"), dict):
            raise SystemExit("MXM_EXP_AB_C1_V4_TELEMETRY_MISSING:" + aid)
        v3, v4 = t["v3"], t["v4"]
        for k in ("symbolAdapterState", "volCapRejectedTelemetry"):
            if not isinstance(t.get(k), dict) or t[k].get("decisionNeutral") is not True:
                raise SystemExit("MXM_EXP_AB_C1_V4_TELEMETRY_MISSING:" + aid + ":" + k)
        if (t.get("pistaA") is not True or t.get("pistaB") is not True or t.get("passiveTelemetry") is not True
                or t.get("combinedPassiveTelemetry") is not True or t.get("v1v2PassiveTelemetry") is not True
                or v3.get("passiveTelemetry") is not True or v4.get("passiveTelemetry") is not True):
            raise SystemExit("MXM_EXP_AB_C1_V4_FLAG_NOT_ISOLATED:" + aid)
        if (v3.get("factorA_classFamilyHorizonPooling") is not arm["v3a"] or v3.get("factorB_b2MultiHorizon") is not False
                or v4.get("factorP_adapterPersistPostCooldown") is not arm["v4p"] or v4.get("factorG_rejectVolCapClippedEntries") is not arm["v4g"]):
            raise SystemExit("MXM_EXP_AB_C1_V4_FACTOR_NOT_ISOLATED:" + aid)
        if (v3.get("b2EmissionHorizonsHours") != [24] or v4.get("b2EmissionHorizonsHours") != [24]
                or v3.get("b2MultiHorizonLiteralsVerified") is not True or v4.get("pistaBLiteralsVerified") is not True
                or v3.get("classPoolAdapterConfigEqualsCoreDefault") is not True or v4.get("classPoolAdapterConfigEqualsCoreDefault") is not True
                or v4.get("symbolAdapterConfigEqualsCoreDefault") is not True
                or v4.get("symbolAdapterPersistEvidenceAfterCooldown") is not arm["v4p"] or v4.get("classPoolPersistEvidenceAfterCooldown") is not arm["v4p"]
                or v4.get("stopSigmaMultiple") != EXP_AB_C1_V4_STOP_SIGMA_MULTIPLE or v4.get("maxStopFraction") != EXP_AB_C1_V4_MAX_STOP_FRACTION):
            raise SystemExit("MXM_EXP_AB_C1_V4_FACTOR_PARAMETERS_NOT_PREREGISTERED:" + aid)
        if not arm["v3a"] and int(v3.get("classRejectsApplied") or 0) != 0:
            raise SystemExit("MXM_EXP_AB_C1_V4_FACTOR_A_LEAK:" + aid)
        if not arm["v4g"] and (int(v4.get("volCapRejectsApplied") or 0) != 0 or t["volCapRejectedTelemetry"].get("mode") != "COUNTERFACTUAL"):
            raise SystemExit("MXM_EXP_AB_C1_V4_FACTOR_G_LEAK:" + aid)
        if arm["v4g"] and t["volCapRejectedTelemetry"].get("mode") != "APPLIED":
            raise SystemExit("MXM_EXP_AB_C1_V4_FACTOR_NOT_ISOLATED:" + aid)
        if not arm["v4p"] and any(int(r.get("persistentCooldownProbeAdmits") or 0) != 0 for r in (t["symbolAdapterState"].get("final") or [])):
            raise SystemExit("MXM_EXP_AB_C1_V4_FACTOR_P_LEAK:" + aid)
        if t.get("pistaATimeStopMode", "Standard") != arm["tsm"]:
            raise SystemExit("MXM_EXP_AB_C1_V4_TIME_STOP_MODE_NOT_ISOLATED:" + aid)
        c1 = s.get("expC1ConstraintCleanup")
        if not (isinstance(c1, dict) and c1.get("enabled") is True):
            raise SystemExit("MXM_EXP_AB_C1_V4_EXPC1_FLAG_NOT_ISOLATED:" + aid)
        if "remediationR1" in s or "remediationD2" in s or "expS1" in s:
            raise SystemExit("MXM_EXP_AB_C1_V4_FOREIGN_FLAG_LEAK:" + aid)
        if (t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False
                or v4.get("scope") != EXP_AB_SCOPE or v4.get("replayCloudParityClaimed") is not False):
            raise SystemExit("MXM_EXP_AB_C1_V4_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
        if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
                or (t.get("protectionMismatches") or []) != []:
            raise SystemExit("MXM_EXP_AB_C1_V4_PROTECTION_CHANGED:" + aid)
        prm = {k: float(x) for k, x in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
        if prm != EXP_AB_PISTA_A_PREREGISTERED or not _v3_pista_b_params_ok(t, False):
            raise SystemExit("MXM_EXP_AB_C1_V4_PARAMETERS_NOT_PREREGISTERED:" + aid)
        we = t.get("windowEndUtcMs")
        if we is None or int(we) > OOS_BOUNDARY_MS:
            raise SystemExit("MXM_EXP_AB_C1_V4_WINDOW_AFTER_DEV_END:" + aid)
        tel[aid] = t
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        raise SystemExit("MXM_EXP_AB_C1_V4_OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    for aid, e in evals.items():
        evaluated = sorted(((e.get("aggregation") or {}).get("symbols")) or [])
        if evaluated and tuple(evaluated) != tuple(sorted(ROSTER_17)):
            raise SystemExit("MXM_EXP_AB_C1_V4_UNIVERSE_NOT_ROSTER17:" + aid)
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek",
                                             "all_eligible_weeks_ge_21")}
        x["closedCycles"] = (e.get("cycles") or {}).get("closed")
        rn = _v1v2_ledger_reason_net(stage / aid / "cycles.csv")
        x["netByExitReason"] = dict(sorted(rn.items()))
        x["stopPlusStopGapNetEur"] = rn.get("STOP", 0.0) + rn.get("STOP_GAP", 0.0)
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    unc = {aid: _v3_uncertainty(_v3_cycle_pairs(stage / aid / "cycles.csv")) for aid in ids}
    recon = {aid: _c1_reconcile_telemetry(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    recon_fh = {aid: _v1v2_reconcile_family_horizon(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    for aid in ids:
        if not recon[aid]["reconciled"] or not recon_fh[aid]["reconciled"]:
            raise SystemExit("MXM_EXP_AB_C1_V4_PASSIVE_TELEMETRY_NOT_RECONCILED:" + aid)
    unknown_family = {aid: max(_v4_unknown_family_legs(tel[aid]), int(recon_fh[aid].get("legsWithUnknownFamily") or 0)) for aid in ids}
    run_invalid_unknown = any(v > 0 for v in unknown_family.values())
    symbols = {aid: _c1_symbol_report(aid, evals[aid], tel[aid], stage / aid / "exp_q1_opportunities.csv") for aid in ids}

    c = econ["V2_control"]
    ref = EXP_AB_C1_V4_CONTROL_REFERENCE
    rc = {"reference": ref, "netEur": c["netEur_NET"], "ddEnvelopeB": c["ddEnvelopeB"], "closedCycles": c["closedCycles"],
          "positiveMonths": sum(1 for v in monthly["V2_control"].values() if v > 0)}
    rc["netOk"] = rc["netEur"] is not None and abs(rc["netEur"] - ref["netEur"]) <= EXP_AB_C1_V4_REPRO_TOL_EUR
    rc["ddOk"] = rc["ddEnvelopeB"] is not None and abs(rc["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_V4_REPRO_TOL_DD
    rc["cyclesOk"] = rc["closedCycles"] == ref["closedCycles"]
    rc["positiveMonthsOk"] = rc["positiveMonths"] == ref["positiveMonths"]
    p0 = bool(rc["netOk"] and rc["ddOk"] and rc["cyclesOk"] and rc["positiveMonthsOk"])
    run_valid = bool(p0 and not owner_spec_changed and oos_rows == 0 and not run_invalid_unknown)
    holm = _v3_holm({vid: unc[vid]["bootstrapOneSidedPValue"] for vid in EXP_AB_C1_V4_VARIANTS}, EXP_AB_C1_V4_ALPHA)
    v4tel = {aid: {k: tel[aid].get(k) for k in ("v4", "symbolAdapterState", "volCapRejectedTelemetry")} for aid in ids}
    v3tel = {aid: {k: tel[aid].get(k) for k in ("v3", "rule4MidCounterfactual", "entrySessionBucket", "d0AndStopLoss",
                                                 "b2ConfirmationAtEntry", "adapterClassState", "shadowByClass")} for aid in ids}

    gates: dict[str, Any] = {}
    kill: dict[str, Any] = {"runInvalid_P0Failed": not p0, "runInvalid_protectionChanged": owner_spec_changed,
                            "runInvalid_oosRowsSeen": oos_rows != 0, "runInvalid_legsWithUnknownFamily": run_invalid_unknown,
                            "legsWithUnknownFamily": unknown_family, "runValid": run_valid}
    arm_by_id = {x["arm_id"]: x for x in EXP_AB_C1_V4_ARMS}
    winners, eligible = [], []
    for vid in EXP_AB_C1_V4_VARIANTS:
        a, arm = econ[vid], arm_by_id[vid]
        net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
        months = monthly[vid]
        pos = sum(1 for x in months.values() if x > 0)
        ddA, ddB = a["ddExactA"], a["ddEnvelopeB"]
        best_month = max(months.values()) if months else None
        ex_best = None if net is None or best_month is None else net - best_month
        exs = _v4_ex_best_symbol(symbols[vid]["perSymbol"], net)
        stop_net = a["stopPlusStopGapNetEur"]
        v3 = tel[vid]["v3"]
        conf = tel[vid].get("b2ConfirmationAtEntry") or {}
        g = {
            "P0_reproduction": p0,
            "P1_economic": {"netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
                            "netNotBelowV2Control": net is not None and c["netEur_NET"] is not None and net >= c["netEur_NET"],
                            "grossAboveCosts": gross is not None and costs is not None and gross > costs},
            "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < 0.30,
                        "breachEvents0": a["ddBreachEventsAtOrAbove30Pct"] == 0,
                        "floorGuardEvents": a["floorGuardEvents"], "v2ControlFloorGuardEvents": c["floorGuardEvents"],
                        "floorGuardNotIncreasedVsV2": a["floorGuardEvents"] is not None and c["floorGuardEvents"] is not None
                        and a["floorGuardEvents"] <= c["floorGuardEvents"]},
            "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                              "inactiveMonths0": a.get("inactiveMonths") == 0},
            "P4_uncertainty": _v4_p4(unc[vid], holm["rejected"][vid]),
            "P5_hard21_reported": dict(a["hard21"], closedCycles=a["closedCycles"],
                                       ownerHard21Met=a["hard21"].get("all_eligible_weeks_ge_21") is True,
                                       v2Control=dict(c["hard21"], closedCycles=c["closedCycles"]),
                                       b2EmittedEvents=v3.get("b2EmittedEvents"),
                                       executedB2Positions=conf.get("executedB2Positions"),
                                       executedB2IndependentEvents=conf.get("executedB2IndependentEvents")),
            "P6_robustness": {"exBestMonthNetAbove0": ex_best is not None and ex_best > 0, "netWithoutBestMonthEur": ex_best,
                              "bestMonthNetEur": best_month, **exs,
                              "v2ControlExBestSymbol": _v4_ex_best_symbol(symbols["V2_control"]["perSymbol"], c["netEur_NET"]),
                              "stopPlusStopGapNetEur": stop_net,
                              "stopPlusStopGapAtLeastMinus100Eur": stop_net >= EXP_AB_C1_V4_STOP_KILL_EUR,
                              "v2ControlStopPlusStopGapNetEur": c["stopPlusStopGapNetEur"]},
            "P7_protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                               "protectionMismatches": tel[vid].get("protectionMismatches"), "timeStopMode": tel[vid].get("pistaATimeStopMode"),
                               "classPoolAdapterConfigEqualsCoreDefault": v3.get("classPoolAdapterConfigEqualsCoreDefault"),
                               "symbolAdapterConfigEqualsCoreDefault": tel[vid]["v4"].get("symbolAdapterConfigEqualsCoreDefault"),
                               "passed": not owner_spec_changed and (tel[vid].get("protectionMismatches") or []) == []},
            "P8_oos": {"window": DEV_WINDOW, "oos_rows_seen": oos_rows, "passed": oos_rows == 0},
        }
        p2, p6 = g["P2_risk"], g["P6_robustness"]
        roster17 = bool(run_valid and all(g["P1_economic"].values()) and p2["ddALeDdBBelow30Pct"] and p2["breachEvents0"]
                        and p2["floorGuardNotIncreasedVsV2"] and g["P3_recurrence"]["positiveMonthsAtLeast9of12"]
                        and g["P3_recurrence"]["inactiveMonths0"] and p6["exBestMonthNetAbove0"] and p6["exBestSymbolNetAbove0"]
                        and p6["stopPlusStopGapAtLeastMinus100Eur"] and g["P7_protections"]["passed"] and g["P8_oos"]["passed"])
        g["roster17WinnerGates_P0_P1_P2_P3_P6_P7_P8"] = roster17
        g["allPreregisteredGatesPassed"] = bool(roster17 and g["P4_uncertainty"]["perLegNetCi95LowerAbove0"]
                                                and g["P4_uncertainty"]["perLegNetCiBonferroni9833LowerAbove0"])
        gates[vid] = g
        k = {"variantRejected_stopPlusStopGapBelowMinus100Eur": stop_net < EXP_AB_C1_V4_STOP_KILL_EUR,
             "variantRejected_ddAtOrAbove30Pct": ddB is None or ddB >= 0.30,
             "variantRejected_belowV2Control": net is None or c["netEur_NET"] is None or net < c["netEur_NET"]}
        if arm["v4p"]:
            k.update(_v4_kill_factor_p(tel[vid], tel["V2_control"]))
        if arm["v4g"]:
            k.update(_v4_kill_factor_g(tel[vid], tel["V2_control"]))
        k["variantRejected"] = any(v for kk, v in k.items() if kk.startswith("variantRejected_"))
        kill[vid] = k
        if roster17 and not k["variantRejected"]:
            winners.append(vid)
            if g["P4_uncertainty"]["passed"]:
                eligible.append(vid)
    d = lambda x, y, kk: None if x.get(kk) is None or y.get(kk) is None else x[kk] - y[kk]
    comparisons = {vid + "_minus_V2_control": {kk: d(econ[vid], c, kk) for kk in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur",
                                                                               "netEur_NET", "stopPlusStopGapNetEur")}
                   for vid in EXP_AB_C1_V4_VARIANTS}
    return {"schema": "mxm.expab-c1.v4.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "universe": "ROSTER_17", "oos_rows_seen": oos_rows,
            "arms": {x["arm_id"]: x["role"] for x in EXP_AB_C1_V4_ARMS},
            "factors": {x["arm_id"]: {"P_persistentEvidenceProbe": x["v4p"], "G_rejectVolCapClippedEntries": x["v4g"],
                                      "V3A_classPoolingImpliedByP": x["v3a"]} for x in EXP_AB_C1_V4_ARMS},
            "b2HorizonsHours": [24],
            "timeStopMode": {aid: tel[aid].get("pistaATimeStopMode", "Standard") for aid in ids},
            "preregistration": EXP_AB_C1_V4_PREREGISTRATION,
            "reproduction": {"V2_control": rc, "P0_reproductionPassed": p0},
            "econ": econ, "monthlyNetEur": monthly, "perLegNetUncertainty": unc, "holmBonferroni": holm,
            "passiveTelemetryReconciliation": recon, "familyHorizonReconciliation": recon_fh,
            "v4PassiveTelemetry": v4tel, "v3PassiveTelemetry": v3tel,
            "symbolMonthExitReasonFamilyHorizon": {aid: tel[aid].get("symbolMonthExitReasonFamilyHorizon") for aid in ids},
            "rule4TimeStopState": {aid: tel[aid].get("rule4TimeStopState") for aid in ids},
            "floorGuardContext": {aid: tel[aid].get("floorGuardContext") for aid in ids},
            "dynamicMonetaryRoleAndSymbolAttribution": symbols,
            "comparisons_preregistered": comparisons, "gates": gates, "killSwitch": kill,
            "winnerCriterion": "roster 17: P0, P1, P2, P3, P6, P7, P8 + kill-switches (P4 decided only on the UX_<V4 winner> arm, postmortem section 5.3)",
            "roster17Winners_P4DecidedOnUX": winners,
            "variantsPassingAllGatesHolmAndKillSwitches": eligible,
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "PREREGISTERED_2X2_FACTOR_P_PERSISTENT_PROBE_FACTOR_G_STOP_GEOMETRY; NO NEW PARAMETER; NO SYMBOL SELECTION; B2 H24 ONLY",
            "verdict_epistemic": "UNDEMONSTRATED"}



# EXP-UX Dev universe supplement (opt-in, --exp-universe-supplement-dev, requires --exp-ab-c1-v1v2).
# SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false. annual_2024_2025 only, OOS guard fail-closed.
# The 3 preregistered supplemental Dev runs stay the prefix; additional validated Dev supplements extend the universe.
# UX_V2_C1on = V2_timeStopAdverseOnly + EXP-C1 on the WHOLE assembled Dev universe (no roster17 filter); it is compared
# with the roster17 reference arms V2_timeStopAdverseOnly and B_pistaA_C1on of the same run. The preregistered EXP-Q1 base
# arms are restricted to ROSTER_25 (--exp-ux-restrict-roster-25) and every roster17 arm stays filtered to EXP_Q1_ROSTER_17.
EXP_UX_PREREGISTERED_SUPPLEMENTAL_RUN_IDS = ("50680886349", "50712703160", "50712722422")
EXP_UX_ARMS = (
    {"arm_id": "UX_V2_C1on", "mode": "CompactAlpha", "info": (), "roster17": False, "abv": True, "aba": True, "abb": True, "c1": True,
     "pistaA": True, "pistaB": True, "tsm": "AdverseOnly", "universeSupplement": True,
     "role": "NOT part of the V1/V2 ablation: V2_timeStopAdverseOnly + EXP-C1 ON on the whole assembled Dev universe (ROSTER_25 + validated additional Dev supplements), dynamic monetary role; compared with V2_timeStopAdverseOnly and B_pistaA_C1on on roster 17"},
)
EXP_UX_REFERENCES = ("V2_timeStopAdverseOnly", "B_pistaA_C1on")


def _exp_ux_fail(code: str) -> None:
    raise SystemExit("MXM_EXP_UX_" + code)


def _exp_ux_staged_complete(run_dir: Path) -> bool:
    """complete == true on the staged supplemental run: collection-status.json (merged multi-chunk) or, for a single-chunk
    run, every staged chunk manifest / status. Missing evidence fails closed."""
    cs = run_dir / "collection-status.json"
    if cs.is_file():
        try:
            return json.loads(cs.read_text(encoding="utf-8")).get("complete") is True
        except (ValueError, AttributeError):
            return False
    seen = False
    for name in ("chunk-manifest.json", "status.json", "manifest.json"):
        p = run_dir / name
        if not p.is_file():
            continue
        try:
            j = json.loads(p.read_text(encoding="utf-8"))
        except ValueError:
            return False
        if not isinstance(j, dict):
            return False
        if "complete" in j:
            seen = True
            if j.get("complete") is not True:
                return False
        st = j.get("status")
        if isinstance(st, dict) and "complete" in st:
            seen = True
            if st.get("complete") is not True:
                return False
    return seen


def _exp_ux_validate_staged_universe(work: Path) -> dict[str, Any]:
    """Fail-closed validation of the staged Dev supplements for EXP-UX. Requires the staged supplemental manifest with the
    3 preregistered run ids as prefix and >= 1 additional run; every run: annual_2024_2025 window, complete == true,
    contract_specs termsStatus == TERMS_CAPTURED; oosRowsSeen == 0; zero symbol overlap across base + all supplements;
    ROSTER_25 subset of the assembled roster; assembled roster \\ ROSTER_25 == symbols of the additional runs."""
    work = Path(work).resolve()
    plain = work / "plain"
    mp = plain / "supplemental-manifest.json"
    if not mp.is_file():
        _exp_ux_fail("SUPPLEMENTAL_MANIFEST_MISSING")
    try:
        sm = json.loads(mp.read_text(encoding="utf-8"))
    except ValueError:
        _exp_ux_fail("SUPPLEMENTAL_MANIFEST_INVALID")
    if not isinstance(sm, dict) or sm.get("schema") != "mxm.wave2.supplemental-dev-manifest.v1":
        _exp_ux_fail("SUPPLEMENTAL_MANIFEST_INVALID")
    if sm.get("oosRowsSeen") != 0:
        _exp_ux_fail("OOS_ROWS_SEEN")
    win = sm.get("window")
    if not (isinstance(win, list) and len(win) == 2 and str(win[0]).startswith("2024-10-01") and str(win[1]).startswith("2025-10-01")):
        _exp_ux_fail("WINDOW_NOT_ANNUAL_2024_2025")
    runs = sm.get("runs")
    if not isinstance(runs, list) or not runs or not all(isinstance(r, dict) for r in runs):
        _exp_ux_fail("SUPPLEMENTAL_MANIFEST_INVALID")
    ids = [str(r.get("runId")) for r in runs]
    if len(set(ids)) != len(ids):
        _exp_ux_fail("SUPPLEMENTAL_RUN_ID_DUPLICATE")
    pre = list(EXP_UX_PREREGISTERED_SUPPLEMENTAL_RUN_IDS)
    if ids[:3] != pre or len(ids) < 4:
        _exp_ux_fail("PREREGISTERED_PREFIX_REQUIRED")
    base = list(sm.get("baseSymbols") or [])
    if sorted(base) != sorted(_EXP_UX_BASE_13):
        _exp_ux_fail("BASE_SYMBOLS_NOT_PREREGISTERED")
    seen = set(base)
    prereg_syms: list[str] = []
    new_syms: list[str] = []
    run_report = []
    for i, r in enumerate(runs):
        rid = ids[i]
        syms = list(r.get("symbols") or [])
        if not syms or len(set(syms)) != len(syms):
            _exp_ux_fail("SUPPLEMENTAL_SYMBOLS_INVALID:" + rid)
        overlap = sorted(set(syms) & seen)
        if overlap:
            _exp_ux_fail("SYMBOL_OVERLAP:" + rid + ":" + ",".join(overlap))
        seen.update(syms)
        rel = str(r.get("relDir") or "")
        if not rel or rel.startswith("/") or ".." in rel.split("/"):
            _exp_ux_fail("SUPPLEMENTAL_DIR_INVALID:" + rid)
        rdir = plain / rel
        if not rdir.is_dir():
            _exp_ux_fail("SUPPLEMENTAL_DIR_MISSING:" + rid)
        if not _exp_ux_staged_complete(rdir):
            _exp_ux_fail("SUPPLEMENTAL_NOT_COMPLETE:" + rid)
        sp = rdir / "contract_specs.json"
        if not sp.is_file():
            _exp_ux_fail("TERMS_MISSING:" + rid)
        try:
            specs = json.loads(sp.read_text(encoding="utf-8"))
        except ValueError:
            _exp_ux_fail("TERMS_INVALID:" + rid)
        if not isinstance(specs, dict) or specs.get("termsStatus") != "TERMS_CAPTURED" or specs.get("termsComplete") is False:
            _exp_ux_fail("TERMS_NOT_CAPTURED:" + rid)
        w = r.get("windowUtc")
        try:
            w_ok = (isinstance(w, list) and len(w) == 2
                    and datetime(2024, 10, 1, tzinfo=timezone.utc) <= datetime.strptime(str(w[0]), "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                    and datetime.strptime(str(w[0]), "%Y-%m-%dT%H:%M:%SZ") < datetime.strptime(str(w[1]), "%Y-%m-%dT%H:%M:%SZ")
                    and datetime.strptime(str(w[1]), "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc) <= datetime(2025, 10, 1, tzinfo=timezone.utc))
        except ValueError:
            w_ok = False
        if not w_ok:
            _exp_ux_fail("RUN_WINDOW_NOT_ANNUAL_2024_2025:" + rid)
        (prereg_syms if i < 3 else new_syms).extend(syms)
        run_report.append({"runId": rid, "preregistered": i < 3, "symbols": sorted(syms), "complete": True,
                           "termsStatus": "TERMS_CAPTURED", "windowUtc": w})
    assembled = sorted(sm.get("assembledRoster") or [])
    if assembled != sorted(seen):
        _exp_ux_fail("ASSEMBLED_ROSTER_MISMATCH")
    if sorted(base + prereg_syms) != sorted(ROSTER_25):
        _exp_ux_fail("PREREGISTERED_UNIVERSE_NOT_ROSTER_25")
    if not set(ROSTER_25) <= set(assembled):
        _exp_ux_fail("ROSTER_25_NOT_SUBSET")
    extra = sorted(set(assembled) - set(ROSTER_25))
    if not extra or extra != sorted(new_syms):
        _exp_ux_fail("EXTENDED_SYMBOLS_MISMATCH")
    return {"assembledRoster": assembled, "additionalSupplementalRunIds": ids[3:], "additionalSymbols": extra,
            "preregisteredSupplementalRunIds": pre, "runs": run_report, "oosRowsSeen": 0}


_EXP_UX_BASE_13 = ("AAPL.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F",
                   "SpotBrent", "SpotCrude", "US500", "USDJPY", "XAGUSD", "XAUUSD")


def _exp_ux_symbol_report(arm_eval: dict[str, Any], t: dict[str, Any], universe: list[str], opp_csv: Path) -> dict[str, Any]:
    """Per-symbol descriptive report over the whole arm universe: dynamic monetary role, NET, WR, cycles (legs)."""
    per = arm_eval.get("perSymbol") or {}
    roles = ((t.get("dynamicMonetaryRoles") or {}).get("perSymbol") or {})
    rej = _c1_rejections_by_symbol(opp_csv)
    rep = {}
    for s in sorted(set(universe) | set(per) | set(roles)):
        p = per.get(s) or {}
        ro = roles.get(s) or {}
        rep[s] = {
            "inRoster17": s in ROSTER_17,
            "inRoster25": s in ROSTER_25,
            "additionalDevSupplement": s not in ROSTER_25,
            "finalDynamicMonetaryRole": ro.get("finalRole"),
            "decisionStepsTradable": ro.get("decisionStepsTradable"),
            "decisionStepsInformationalOnly": ro.get("decisionStepsInformationalOnly"),
            "cycles": p.get("cycles", 0),
            "winRate": p.get("winRate"),
            "netEur_NET": float(p["netEur"]) if p.get("netEur") not in (None, "") else 0.0,
            "grossMidEur_BRUT": float(p["grossMidEur"]) if p.get("grossMidEur") not in (None, "") else 0.0,
            "rejectionsByFinalReason": rej.get(s, {}),
        }
    add = [s for s in rep if rep[s]["additionalDevSupplement"]]
    return {"perSymbol": rep,
            "additionalSymbols": {"symbols": add, "cycles": sum(int(rep[s]["cycles"] or 0) for s in add),
                                  "netEur_NET": sum(rep[s]["netEur_NET"] for s in add)}}


def exp_ux_reading(stage: Path, out: Path, summaries: dict[str, Any], ux: dict[str, Any],
                   owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-UX reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag leaks, scope / parity claim, protection changes,
    non-preregistered parameters, window after the Dev end, OOS rows, unreconciled telemetry, roster17 reference arms not
    evaluated on exactly roster 17, UX arm not evaluated on exactly the assembled extended universe."""
    aid = "UX_V2_C1on"
    arm = EXP_UX_ARMS[0]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    s = summaries[aid]
    t = s.get("expAb")
    if not isinstance(t, dict):
        _exp_ux_fail("TELEMETRY_MISSING:" + aid)
    if (t.get("pistaA") is not True or t.get("pistaB") is not True or t.get("passiveTelemetry") is not True
            or t.get("combinedPassiveTelemetry") is not True or t.get("v1v2PassiveTelemetry") is not True):
        _exp_ux_fail("FLAG_NOT_ISOLATED:" + aid)
    if t.get("pistaATimeStopMode", "Standard") != arm["tsm"]:
        _exp_ux_fail("TIME_STOP_MODE_NOT_ISOLATED:" + aid)
    c1 = s.get("expC1ConstraintCleanup")
    if not (isinstance(c1, dict) and c1.get("enabled") is True):
        _exp_ux_fail("EXPC1_FLAG_NOT_ISOLATED:" + aid)
    if "remediationR1" in s or "remediationD2" in s or "expS1" in s:
        _exp_ux_fail("FOREIGN_FLAG_LEAK:" + aid)
    if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False:
        _exp_ux_fail("SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
    if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
            or (t.get("protectionMismatches") or []) != []:
        _exp_ux_fail("PROTECTION_CHANGED:" + aid)
    prm = {k: float(v) for k, v in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
    if prm != EXP_AB_PISTA_A_PREREGISTERED or not _ab_pista_b_params_ok(t, True):
        _exp_ux_fail("PARAMETERS_NOT_PREREGISTERED:" + aid)
    we = t.get("windowEndUtcMs")
    if we is None or int(we) > OOS_BOUNDARY_MS:
        _exp_ux_fail("WINDOW_AFTER_DEV_END:" + aid)
    ids = [aid] + list(EXP_UX_REFERENCES)
    oos_rows = 0
    for a in ids:
        guard = oos_boundary_guard(_rows(stage / a / "exp_q1_opportunities.csv"), _rows(stage / a / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        _exp_ux_fail("OOS_ROWS_SEEN")
    evals = {a: json.loads((out / "arms" / a / "wave2_custody_evaluation.json").read_text()) for a in ids}
    ux_eval_syms = sorted(((evals[aid].get("aggregation") or {}).get("symbols")) or [])
    if tuple(ux_eval_syms) != tuple(ux["assembledRoster"]):
        _exp_ux_fail("EXTENDED_UNIVERSE_NOT_EVALUATED:" + aid)
    for a in EXP_UX_REFERENCES:
        evaluated = sorted(((evals[a].get("aggregation") or {}).get("symbols")) or [])
        if tuple(evaluated) != tuple(sorted(ROSTER_17)):
            _exp_ux_fail("REFERENCE_NOT_ROSTER17:" + a)
    econ = {}
    for a, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek",
                                             "all_eligible_weeks_ge_21")}
        rn = _v1v2_ledger_reason_net(stage / a / "cycles.csv")
        x["netByExitReason"] = dict(sorted(rn.items()))
        x["stopPlusStopGapNetEur"] = rn.get("STOP", 0.0) + rn.get("STOP_GAP", 0.0)
        econ[a] = x
    monthly = {a: _ab_monthly_net(e) for a, e in evals.items()}
    ci = {a: _ab_cycle_net_ci(stage / a / "cycles.csv") for a in ids}
    recon = {a: _c1_reconcile_telemetry(summaries[a]["expAb"], stage / a / "cycles.csv", econ[a]["netEur_NET"]) for a in ids}
    for a in ids:
        if not recon[a]["reconciled"]:
            _exp_ux_fail("PASSIVE_TELEMETRY_NOT_RECONCILED:" + a)
    symbols = {a: _exp_ux_symbol_report(evals[a], summaries[a]["expAb"],
                                        ux["assembledRoster"] if a == aid else sorted(ROSTER_17),
                                        stage / a / "exp_q1_opportunities.csv") for a in ids}

    # P0: the roster17 reference arms of the same run must reproduce their preregistered references.
    c = _econ(json.loads((out / "arms" / "N1_control" / "wave2_custody_evaluation.json").read_text()))
    cdd = (json.loads((out / "arms" / "N1_control" / "wave2_custody_evaluation.json").read_text()).get("drawdown") or {}).get("maxContinuousDrawdownFraction")
    b = econ["B_pistaA_C1on"]
    ref = EXP_AB_C1_V1V2_BASELINE_REFERENCE
    bm = sum(1 for v in monthly["B_pistaA_C1on"].values() if v > 0)
    p0 = bool(c["netEur_NET"] is not None and abs(c["netEur_NET"] - EXP_AB_N1_REFERENCE["netEur"]) <= 5e-5
              and cdd is not None and abs(float(cdd) - EXP_AB_N1_REFERENCE["maxContinuousDrawdownFraction"]) <= 5e-5
              and b["netEur_NET"] is not None and abs(b["netEur_NET"] - ref["netEur"]) <= EXP_AB_C1_REPRO_TOL_EUR
              and b["ddEnvelopeB"] is not None and abs(b["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_REPRO_TOL_DD
              and b["closedCycles"] == ref["closedCycles"] and bm == ref["positiveMonths"])

    a_ = econ[aid]
    v2 = econ["V2_timeStopAdverseOnly"]
    net, gross, costs = a_["netEur_NET"], a_["grossMidEur_BRUT"], a_["costsSpreadCommissionSlippageEur"]
    months = monthly[aid]
    pos = sum(1 for v in months.values() if v > 0)
    ddA, ddB = a_["ddExactA"], a_["ddEnvelopeB"]
    cir = ci[aid]
    lo = (cir.get("ci95BlockBootstrap48h") or [None, None])[0]
    best_month = max(months.values()) if months else None
    ex_best = None if net is None or best_month is None else net - best_month
    stop_net = a_["stopPlusStopGapNetEur"]
    g = {
        "P0_reproduction": p0,
        "P1_economic": {"netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
                        "netNotBelowReference_V2_timeStopAdverseOnly": net is not None and v2["netEur_NET"] is not None and net >= v2["netEur_NET"],
                        "grossAboveCosts": gross is not None and costs is not None and gross > costs},
        "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < 0.30,
                    "breachEvents0": a_["ddBreachEventsAtOrAbove30Pct"] == 0,
                    "floorGuardEvents": a_["floorGuardEvents"], "referenceFloorGuardEvents": v2["floorGuardEvents"],
                    "floorGuardNotIncreasedVsReference": a_["floorGuardEvents"] is not None and v2["floorGuardEvents"] is not None
                    and a_["floorGuardEvents"] <= v2["floorGuardEvents"]},
        "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                          "inactiveMonths0": a_.get("inactiveMonths") == 0},
        "P4_uncertainty": {"perLegNetCi95LowerAbove0": bool(cir.get("ciValid")) and lo is not None and lo > 0,
                           "blocks48h": cir.get("blocks48h"), "minBlocksRequired": EXP_AB_MIN_BOOTSTRAP_BLOCKS, "ciValid": cir.get("ciValid")},
        "P5_hard21_reported": dict(a_["hard21"], closedCycles=a_["closedCycles"],
                                   ownerHard21Met=a_["hard21"].get("all_eligible_weeks_ge_21") is True,
                                   reference=dict(v2["hard21"], closedCycles=v2["closedCycles"])),
        "P6_robustness": {"exBestMonthNetAbove0": ex_best is not None and ex_best > 0, "netWithoutBestMonthEur": ex_best,
                          "bestMonthNetEur": best_month, "stopPlusStopGapNetEur": stop_net,
                          "stopPlusStopGapAtLeastMinus100Eur": stop_net >= EXP_AB_C1_V1V2_STOP_KILL_EUR},
        "P7_protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                           "protectionMismatches": t.get("protectionMismatches"), "timeStopMode": t.get("pistaATimeStopMode")},
        "P8_oos": {"window": DEV_WINDOW, "oos_rows_seen": oos_rows},
    }
    p2 = g["P2_risk"]
    g["allPreregisteredGatesPassed"] = bool(
        p0 and all(g["P1_economic"].values()) and p2["ddALeDdBBelow30Pct"] and p2["breachEvents0"] and p2["floorGuardNotIncreasedVsReference"]
        and g["P3_recurrence"]["positiveMonthsAtLeast9of12"] and g["P3_recurrence"]["inactiveMonths0"]
        and g["P4_uncertainty"]["perLegNetCi95LowerAbove0"] and g["P6_robustness"]["exBestMonthNetAbove0"]
        and g["P6_robustness"]["stopPlusStopGapAtLeastMinus100Eur"] and not owner_spec_changed and oos_rows == 0)
    d = lambda x, y, k: None if x.get(k) is None or y.get(k) is None else x[k] - y[k]
    keys = ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur", "netEur_NET", "closedCycles", "stopPlusStopGapNetEur")
    attribution = {aid + "_minus_" + r: dict({k: d(a_, econ[r], k) for k in keys},
                                             hard21WeeksDelta=d(a_["hard21"], econ[r]["hard21"], "weeksWithAtLeast21ClosedCycles"),
                                             referenceUniverse="ROSTER_17")
                   for r in EXP_UX_REFERENCES}
    return {"schema": "mxm.expux.universe-supplement.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE,
            "replayCloudParityClaimed": False, "window": DEV_WINDOW, "oos_rows_seen": oos_rows,
            "universe": {"assembledRoster": ux["assembledRoster"], "assembledCount": len(ux["assembledRoster"]),
                         "preregisteredSupplementalRunIds": ux["preregisteredSupplementalRunIds"],
                         "additionalSupplementalRunIds": ux["additionalSupplementalRunIds"],
                         "additionalSymbols": ux["additionalSymbols"], "runs": ux["runs"], "referenceUniverse": "ROSTER_17"},
            "arm": {aid: arm["role"]}, "references": {r: "roster17 reference arm of the same run" for r in EXP_UX_REFERENCES},
            "econ": econ, "monthlyNetEur": monthly, "perLegNet": ci, "passiveTelemetryReconciliation": recon,
            "perSymbolDynamicMonetaryRoleNetWinRateCycles": symbols,
            "attributionDelta": attribution, "gates": {aid: g},
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "UNIVERSE ATTRIBUTION ONLY; NO SYMBOL SELECTION; NO PARAMETER TUNING",
            "verdict_epistemic": "UNDEMONSTRATED"}


# EXP-AB+C1 V5 (opt-in, --exp-ab-c1-v5, requires --exp-universe-supplement-dev and --exp-ab-c1-v1v2; exclusive with
# --exp-ab-2x2 / --exp-ab-c1-combined / --exp-ab-c1-v3 / --exp-ab-c1-v4 / --exp-ed60-forensic). SCOPE: DEV_WAVE2EVAL_ONLY,
# replayCloudParityClaimed = false, annual_2024_2025 only, OOS guard fail-closed. 2x2 on the SAME assembled Dev universe as
# UX_V2_C1on (which is the control and must reproduce 51958373101 exactly):
#  - Factor U (class map completion): root-cause fix of the 9 unknown-class Dev supplement symbols (B2 confirmation FeedAbsent
#    -> 0 Track B emissions -> 0 cycles in 51958373101). Ex-ante class / factor only; no threshold / cap / stop change.
#  - Factor R (remainder break-even): after an executed non-Track-A partial with Track A break-even not armed, the remainder stop
#    moves to entry +/- Track A rule-1 cost cover (no new number); stop only tightened.
# Preregistered in team/quant-ed60-causal-synthesis-and-v5-design.md section 5. Holm step-down m = 3 (alpha 0.05).
EXP_AB_C1_V5_CONTROL = "UX_V2_C1on"
EXP_AB_C1_V5_ARMS = tuple(
    dict(EXP_UX_ARMS[0], arm_id=aid, abv5=True, v5u=u, v5r=r, role=role) for aid, u, r, role in (
        ("V5U", True, False, "V5U: UX_V2_C1on + Factor U (ex-ante class / factor for the 9 unknown-class Dev supplement symbols; root-cause fix, no threshold change)"),
        ("V5R", False, True, "V5R: UX_V2_C1on + Factor R (break-even on the remainder after a non-Track-A partial; Track A rule-1 cost cover; stop only tightened)"),
        ("V5UR", True, True, "V5UR: UX_V2_C1on + Factor U + Factor R"),
    ))
EXP_AB_C1_V5_CONTROL_REFERENCE = {"runId": "51958373101", "arm": "UX_V2_C1on", "netEur": 54.03349045968328,
                                  "maxContinuousDrawdownFraction": 0.0653704954968993912455639001, "closedCycles": 151, "positiveMonths": 6}
EXP_AB_C1_V5_REPRO_TOL_EUR = 1e-6
EXP_AB_C1_V5_REPRO_TOL_DD = 1e-6
EXP_AB_C1_V5_STOP_KILL_EUR = -100.0
EXP_AB_C1_V5_VARIANTS = ("V5U", "V5R", "V5UR")
EXP_AB_C1_V5_ALPHA = 0.05
EXP_AB_C1_V5_CLASS_MAP = (("AUDUSD", "fx", "USD"), ("AUS200", "index_asia", "INDEX_ASIA"), ("GER40", "index_eu_us", "INDEX_EU_US"),
                          ("NAS100", "index_eu_us", "INDEX_EU_US"), ("NZDJPY", "fx", "JPY"), ("NZDUSD", "fx", "USD"),
                          ("UK100", "index_eu_us", "INDEX_EU_US"), ("US30", "index_eu_us", "INDEX_EU_US"), ("USDCAD", "fx", "CAD"))
EXP_AB_C1_V5_SUPPLEMENT_SYMBOLS = tuple(x[0] for x in EXP_AB_C1_V5_CLASS_MAP)
EXP_AB_C1_V5_FINANCEABLE_FOCUS = ("AUDUSD", "AUS200", "NZDJPY", "NZDUSD", "USDCAD")  # admitted by the unchanged caps in 51958373101
EXP_AB_C1_V5_UNFINANCEABLE = ("GER40", "NAS100", "UK100", "US30")  # WCL / margin caps at 300 EUR (unchanged; never relaxed)
EXP_AB_C1_V5_SEGMENTS = (("2024-10..12", "0000-00", "2024-12"), ("2025-01..09", "2025-01", "9999-99"))
EXP_AB_C1_V5_PREREGISTRATION = "team/quant-ed60-causal-synthesis-and-v5-design.md section 5; DIRECTOR Ed. 60 mandate (51965779554 + 51958373101)"


def _v5_fail(code: str) -> None:
    raise SystemExit("MXM_EXP_AB_C1_V5_" + code)


def _v5_emissions(t: dict[str, Any], symbols: tuple[str, ...]) -> dict[str, int]:
    rows = ((t.get("pistaBCounters") or {}).get("bySymbol")) or []
    em = {str(r.get("symbol")): int(r.get("emitted") or 0) for r in rows if isinstance(r, dict)}
    return {s: em.get(s, 0) for s in symbols}


def _v5_segments(months: dict[str, float]) -> dict[str, float]:
    return {name: sum(v for m, v in months.items() if lo <= m <= hi) for name, lo, hi in EXP_AB_C1_V5_SEGMENTS}


def _v5_check_arm(aid: str, arm: dict[str, Any] | None, s: dict[str, Any], owner_spec_changed: bool) -> dict[str, Any]:
    t = s.get("expAb")
    if not isinstance(t, dict):
        _v5_fail("TELEMETRY_MISSING:" + aid)
    if (t.get("pistaA") is not True or t.get("pistaB") is not True or t.get("passiveTelemetry") is not True
            or t.get("combinedPassiveTelemetry") is not True or t.get("v1v2PassiveTelemetry") is not True):
        _v5_fail("FLAG_NOT_ISOLATED:" + aid)
    if t.get("pistaATimeStopMode", "Standard") != "AdverseOnly":
        _v5_fail("TIME_STOP_MODE_NOT_ISOLATED:" + aid)
    if "v3" in t or "v4" in t:
        _v5_fail("V3_V4_FACTOR_LEAK:" + aid)
    c1 = s.get("expC1ConstraintCleanup")
    if not (isinstance(c1, dict) and c1.get("enabled") is True):
        _v5_fail("EXPC1_FLAG_NOT_ISOLATED:" + aid)
    if "remediationR1" in s or "remediationD2" in s or "expS1" in s or "expEd60Forensic" in s:
        _v5_fail("FOREIGN_FLAG_LEAK:" + aid)
    if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False:
        _v5_fail("SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
    if owner_spec_changed or any(t.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
            or (t.get("protectionMismatches") or []) != []:
        _v5_fail("PROTECTION_CHANGED:" + aid)
    prm = {k: float(v) for k, v in (t.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
    if prm != EXP_AB_PISTA_A_PREREGISTERED or not _ab_pista_b_params_ok(t, True):
        _v5_fail("PARAMETERS_NOT_PREREGISTERED:" + aid)
    we = t.get("windowEndUtcMs")
    if we is None or int(we) > OOS_BOUNDARY_MS:
        _v5_fail("WINDOW_AFTER_DEV_END:" + aid)
    if arm is None:  # control: byte-identical UX_V2_C1on, no V5 key at all
        if "v5" in t:
            _v5_fail("CONTROL_V5_LEAK:" + aid)
        return t
    v5 = t.get("v5")
    if not isinstance(v5, dict) or not isinstance(v5.get("classMap"), dict) or not isinstance(v5.get("remainderBreakEven"), dict):
        _v5_fail("TELEMETRY_MISSING:" + aid + ":v5")
    cm, rb = v5["classMap"], v5["remainderBreakEven"]
    if v5.get("scope") != EXP_AB_SCOPE or v5.get("replayCloudParityClaimed") is not False or v5.get("passiveTelemetry") is not True:
        _v5_fail("SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
    if v5.get("factorU_classMapCompletion") is not arm["v5u"] or v5.get("factorR_remainderBreakEven") is not arm["v5r"]:
        _v5_fail("FACTOR_NOT_ISOLATED:" + aid)
    lit = tuple((x.get("symbol"), x.get("assetClass"), x.get("factor")) for x in (cm.get("literals") or []))
    if cm.get("literalsVerified") is not True or lit != EXP_AB_C1_V5_CLASS_MAP:
        _v5_fail("CLASS_MAP_NOT_PREREGISTERED:" + aid)
    applied = sorted(str(x.get("symbol")) for x in (cm.get("applied") or []))
    if arm["v5u"]:
        if cm.get("mode") != "APPLIED" or int(cm.get("unknownAfterMap", -1)) != 0 or applied != sorted(cm.get("unknownBeforeMap") or []):
            _v5_fail("FACTOR_U_NOT_APPLIED:" + aid)
        # Audit R1 MAJOR-1 option (a): Factor U is SIGNAL-ONLY (+ shared factor); the sizing / WCL / gap layer of every mapped
        # symbol must stay EXACTLY the control's (GapFloor 0.030, EXP-C1 AlwaysFloor true, spread-cap class unchanged).
        if cm.get("sizingAssetClassUnchanged") is not True or cm.get("sizingLayerRelaxed") is not False:
            _v5_fail("FACTOR_U_SIZING_RELAXED:" + aid)
        for x in cm.get("applied") or []:
            if (x.get("sizingAssetClass") != x.get("fromAssetClass") or str(x.get("sizingAssetClass") or "").strip().lower() not in ("", "unknown")
                    or float(x.get("gapFloor", -1)) != 0.030 or float(x.get("gapFloorWave2Eval", -1)) != 0.030
                    or x.get("expC1AlwaysFloor") is not True or not x.get("spreadCapClass")
                    or x.get("spreadCapClass") != x.get("spreadCapClassControl")):
                _v5_fail("FACTOR_U_SIZING_RELAXED:" + aid + ":" + str(x.get("symbol")))
    elif cm.get("mode") != "OBSERVED" or applied:
        _v5_fail("FACTOR_U_LEAK:" + aid)
    if arm["v5r"] != (rb.get("mode") == "APPLIED") or (not arm["v5r"] and int(rb.get("applied") or 0) != 0):
        _v5_fail("FACTOR_R_LEAK:" + aid)
    return t


def exp_ab_c1_v5_reading(stage: Path, out: Path, summaries: dict[str, Any], ux: dict[str, Any],
                         owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB+C1 V5 2x2 reading on the assembled Dev universe (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag / factor leaks,
    scope / parity claim, protection changes, non-preregistered parameters or class map, window after the Dev end, OOS rows,
    unreconciled telemetry; legs with an unknown family invalidate the run; P0 = UX_V2_C1on reproduces 51958373101."""
    ctrl = EXP_AB_C1_V5_CONTROL
    ids = [ctrl] + list(EXP_AB_C1_V5_VARIANTS)
    arm_by_id = {x["arm_id"]: x for x in EXP_AB_C1_V5_ARMS}
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel = {aid: _v5_check_arm(aid, arm_by_id.get(aid), summaries[aid], owner_spec_changed) for aid in ids}
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        _v5_fail("OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    for aid, e in evals.items():
        evaluated = sorted(((e.get("aggregation") or {}).get("symbols")) or [])
        if tuple(evaluated) != tuple(ux["assembledRoster"]):
            _v5_fail("EXTENDED_UNIVERSE_NOT_EVALUATED:" + aid)
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek",
                                             "all_eligible_weeks_ge_21")}
        x["closedCycles"] = (e.get("cycles") or {}).get("closed")
        rn = _v1v2_ledger_reason_net(stage / aid / "cycles.csv")
        x["netByExitReason"] = dict(sorted(rn.items()))
        x["stopPlusStopGapNetEur"] = rn.get("STOP", 0.0) + rn.get("STOP_GAP", 0.0)
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    unc = {aid: _v3_uncertainty(_v3_cycle_pairs(stage / aid / "cycles.csv")) for aid in ids}
    recon = {aid: _c1_reconcile_telemetry(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    recon_fh = {aid: _v1v2_reconcile_family_horizon(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    for aid in ids:
        if not recon[aid]["reconciled"] or not recon_fh[aid]["reconciled"]:
            _v5_fail("PASSIVE_TELEMETRY_NOT_RECONCILED:" + aid)
    unknown_family = {aid: max(_v4_unknown_family_legs(tel[aid]), int(recon_fh[aid].get("legsWithUnknownFamily") or 0)) for aid in ids}
    run_invalid_unknown = any(v > 0 for v in unknown_family.values())
    symbols = {aid: _exp_ux_symbol_report(evals[aid], tel[aid], ux["assembledRoster"], stage / aid / "exp_q1_opportunities.csv") for aid in ids}
    emissions = {aid: _v5_emissions(tel[aid], EXP_AB_C1_V5_SUPPLEMENT_SYMBOLS) for aid in ids}

    c = econ[ctrl]
    ref = EXP_AB_C1_V5_CONTROL_REFERENCE
    rc = {"reference": ref, "netEur": c["netEur_NET"], "ddEnvelopeB": c["ddEnvelopeB"], "closedCycles": c["closedCycles"],
          "positiveMonths": sum(1 for v in monthly[ctrl].values() if v > 0)}
    rc["netOk"] = rc["netEur"] is not None and abs(rc["netEur"] - ref["netEur"]) <= EXP_AB_C1_V5_REPRO_TOL_EUR
    rc["ddOk"] = rc["ddEnvelopeB"] is not None and abs(rc["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_V5_REPRO_TOL_DD
    rc["cyclesOk"] = rc["closedCycles"] == ref["closedCycles"]
    rc["positiveMonthsOk"] = rc["positiveMonths"] == ref["positiveMonths"]
    p0 = bool(rc["netOk"] and rc["ddOk"] and rc["cyclesOk"] and rc["positiveMonthsOk"])
    run_valid = bool(p0 and not owner_spec_changed and oos_rows == 0 and not run_invalid_unknown)
    holm = _v3_holm({vid: unc[vid]["bootstrapOneSidedPValue"] for vid in EXP_AB_C1_V5_VARIANTS}, EXP_AB_C1_V5_ALPHA)

    gates: dict[str, Any] = {}
    kill: dict[str, Any] = {"runInvalid_P0Failed": not p0, "runInvalid_protectionChanged": owner_spec_changed,
                            "runInvalid_oosRowsSeen": oos_rows != 0, "runInvalid_legsWithUnknownFamily": run_invalid_unknown,
                            "legsWithUnknownFamily": unknown_family, "runValid": run_valid}
    eligible = []
    c_seg = _v5_segments(monthly[ctrl])
    for vid in EXP_AB_C1_V5_VARIANTS:
        a, arm, t5 = econ[vid], arm_by_id[vid], tel[vid]["v5"]
        net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
        months = monthly[vid]
        pos = sum(1 for x in months.values() if x > 0)
        ddA, ddB = a["ddExactA"], a["ddEnvelopeB"]
        best_month = max(months.values()) if months else None
        ex_best = None if net is None or best_month is None else net - best_month
        exs = _v4_ex_best_symbol({k: v for k, v in symbols[vid]["perSymbol"].items() if v["cycles"]}, net)
        stop_net = a["stopPlusStopGapNetEur"]
        seg = _v5_segments(months)
        sup = symbols[vid]["perSymbol"]
        sup_net = sum(sup[s]["netEur_NET"] for s in EXP_AB_C1_V5_SUPPLEMENT_SYMBOLS if s in sup)
        sup_cycles = sum(int(sup[s]["cycles"] or 0) for s in EXP_AB_C1_V5_SUPPLEMENT_SYMBOLS if s in sup)
        unfin_cycles = sum(int(sup[s]["cycles"] or 0) for s in EXP_AB_C1_V5_UNFINANCEABLE if s in sup)
        g = {
            "P0_reproduction": p0,
            "P1_economic": {"netAtLeast10Eur": net is not None and net >= EXP_AB_MATERIALITY_EUR,
                            "netNotBelowControl": net is not None and c["netEur_NET"] is not None and net >= c["netEur_NET"],
                            "grossAboveCosts": gross is not None and costs is not None and gross > costs},
            "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < 0.30,
                        "breachEvents0": a["ddBreachEventsAtOrAbove30Pct"] == 0,
                        "floorGuardEvents": a["floorGuardEvents"], "controlFloorGuardEvents": c["floorGuardEvents"],
                        "floorGuardNotIncreasedVsControl": a["floorGuardEvents"] is not None and c["floorGuardEvents"] is not None
                        and a["floorGuardEvents"] <= c["floorGuardEvents"]},
            "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                              "inactiveMonths0": a.get("inactiveMonths") == 0},
            "P4_uncertainty": _v4_p4(unc[vid], holm["rejected"][vid]),
            "P5_hard21": dict(a["hard21"], closedCycles=a["closedCycles"], ownerHard21Met=a["hard21"].get("all_eligible_weeks_ge_21") is True,
                              control=dict(c["hard21"], closedCycles=c["closedCycles"]),
                              weeksMeeting21NotBelowControl=int(a["hard21"].get("weeksWithAtLeast21ClosedCycles") or 0)
                              >= int(c["hard21"].get("weeksWithAtLeast21ClosedCycles") or 0)),
            "P6_robustness": {"exBestMonthNetAbove0": ex_best is not None and ex_best > 0, "netWithoutBestMonthEur": ex_best,
                              "bestMonthNetEur": best_month, **exs, "stopPlusStopGapNetEur": stop_net,
                              "stopPlusStopGapAtLeastMinus100Eur": stop_net >= EXP_AB_C1_V5_STOP_KILL_EUR,
                              "controlStopPlusStopGapNetEur": c["stopPlusStopGapNetEur"]},
            "P7_generalisation": {"segmentNetEur": seg, "controlSegmentNetEur": c_seg,
                                  "netAbove0InEverySegment": all(v > 0 for v in seg.values())},
            "P8_protections_oos_family": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                                          "protectionMismatches": tel[vid].get("protectionMismatches"), "oos_rows_seen": oos_rows,
                                          "legsWithUnknownFamily": unknown_family[vid],
                                          "passed": not owner_spec_changed and (tel[vid].get("protectionMismatches") or []) == []
                                          and oos_rows == 0 and unknown_family[vid] == 0},
            "mechanism": {"supplementSymbolsTrackBEmissions": emissions[vid], "supplementSymbolsCycles": sup_cycles,
                          "supplementSymbolsNetEur_NET": sup_net, "unfinanceableIndicesCycles": unfin_cycles,
                          "classMapApplied": t5["classMap"].get("applied"), "remainderBreakEven": t5["remainderBreakEven"]},
        }
        p2, p6 = g["P2_risk"], g["P6_robustness"]
        g["allPreregisteredGatesPassed"] = bool(
            run_valid and all(g["P1_economic"].values()) and p2["ddALeDdBBelow30Pct"] and p2["breachEvents0"]
            and p2["floorGuardNotIncreasedVsControl"] and g["P3_recurrence"]["positiveMonthsAtLeast9of12"]
            and g["P3_recurrence"]["inactiveMonths0"] and g["P4_uncertainty"]["passed"] and g["P5_hard21"]["weeksMeeting21NotBelowControl"]
            and p6["exBestMonthNetAbove0"] and p6["exBestSymbolNetAbove0"] and p6["stopPlusStopGapAtLeastMinus100Eur"]
            and g["P7_generalisation"]["netAbove0InEverySegment"] and g["P8_protections_oos_family"]["passed"])
        gates[vid] = g
        k = {"variantRejected_stopPlusStopGapBelowMinus100Eur": stop_net < EXP_AB_C1_V5_STOP_KILL_EUR,
             "variantRejected_ddAtOrAbove30Pct": ddB is None or ddB >= 0.30,
             "variantRejected_belowControl": net is None or c["netEur_NET"] is None or net < c["netEur_NET"],
             "variantRejected_exBestSymbolNotAbove0": not exs["exBestSymbolNetAbove0"]}
        if arm["v5u"]:
            focus_em = sum(emissions[vid].get(s, 0) for s in EXP_AB_C1_V5_FINANCEABLE_FOCUS)
            k["variantRejected_U_mechanismAbsent_noTrackBEmissionOnFinanceableFocus"] = focus_em == 0
            k["variantRejected_U_supplementSymbolsNetNotAbove0"] = not sup_net > 0
        if arm["v5r"]:
            k["variantRejected_R_mechanismAbsent_noRemainderStopApplied"] = int(t5["remainderBreakEven"].get("applied") or 0) == 0
            k["variantRejected_R_ddEnvelopeAboveControl"] = ddB is None or c["ddEnvelopeB"] is None or ddB > c["ddEnvelopeB"] + 1e-12
        k["variantRejected"] = any(v for kk, v in k.items() if kk.startswith("variantRejected_"))
        kill[vid] = k
        if g["allPreregisteredGatesPassed"] and not k["variantRejected"]:
            eligible.append(vid)
    d = lambda x, y, kk: None if x.get(kk) is None or y.get(kk) is None else x[kk] - y[kk]
    comparisons = {vid + "_minus_" + ctrl: {kk: d(econ[vid], c, kk) for kk in ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur",
                                                                                "netEur_NET", "closedCycles", "stopPlusStopGapNetEur")}
                   for vid in EXP_AB_C1_V5_VARIANTS}
    inter = None
    if all(econ[x]["netEur_NET"] is not None for x in ids):
        inter = econ["V5UR"]["netEur_NET"] - econ["V5U"]["netEur_NET"] - econ["V5R"]["netEur_NET"] + c["netEur_NET"]
    return {"schema": "mxm.expab-c1.v5.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "universe": {"assembledRoster": ux["assembledRoster"], "assembledCount": len(ux["assembledRoster"])},
            "oos_rows_seen": oos_rows, "control": ctrl,
            "arms": dict({ctrl: "control: UX_V2_C1on (must reproduce 51958373101 exactly)"}, **{x["arm_id"]: x["role"] for x in EXP_AB_C1_V5_ARMS}),
            "factors": {x["arm_id"]: {"U_classMapCompletion": x["v5u"], "R_remainderBreakEven": x["v5r"]} for x in EXP_AB_C1_V5_ARMS},
            "preregistration": EXP_AB_C1_V5_PREREGISTRATION,
            "reproduction": {ctrl: rc, "P0_reproductionPassed": p0},
            "econ": econ, "monthlyNetEur": monthly, "perLegNetUncertainty": unc, "holmBonferroni": holm,
            "passiveTelemetryReconciliation": recon, "familyHorizonReconciliation": recon_fh,
            "v5Telemetry": {aid: tel[aid].get("v5") for aid in ids},
            "supplementSymbolsTrackBEmissions": emissions,
            "perSymbolDynamicMonetaryRoleNetWinRateCycles": symbols,
            "comparisons_preregistered": comparisons, "interactionNetEur_UR_minus_U_minus_R_plus_control": inter,
            "gates": gates, "killSwitch": kill, "variantsPassingAllGatesHolmAndKillSwitches": eligible,
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "PREREGISTERED_2X2_FACTOR_U_CLASS_MAP_FACTOR_R_REMAINDER_BREAK_EVEN; NO NEW NUMERIC PARAMETER; NO SYMBOL SELECTION; NO PROTECTION RELAXED",
            "verdict_epistemic": "UNDEMONSTRATED"}


# EXP-AB+C1 V6 "V6-EPA" (opt-in, --exp-ab-c1-v6, requires --exp-universe-supplement-dev and --exp-ab-c1-v1v2; exclusive with
# --exp-ab-2x2 / --exp-ab-c1-combined / --exp-ab-c1-v3 / --exp-ab-c1-v4 / --exp-ed60-forensic / --exp-ab-c1-v5 and with the EXP-DEV
# warm-up prefix). SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false, annual_2024_2025 only, OOS guard fail-closed.
# Preregistered in team/quant-v5-postmortem-and-v6-architecture.md section 6.1 (sha256 391385824cee374d25bf639dfa216f9b4180f9ed17bf6a8c5272903d041c4225).
# Factorial on the V5U base (Factor U signal-only class, Factor R OFF): Factor Q = hard class x family x horizon demotion (Core
# CausalClassPooledAdapterDemotion, Core defaults 10 / 1.0 / 0 / 48, ZERO new parameter); Factor P = headroom reservation for the
# priority tuple (max causal LCB) at its own min-lot WCL. Both only ADD rejections (runtime zero-relaxation witness). Arms: control
# UX_V2_C1on (P0 = 54.03349046), reference V5U (P0 = 25.33989972, run 51993046785), V6Q / V6P / V6QP (Holm m = 3, Bonferroni 98.33%),
# V6Q0 = UX_V2_C1on + Q (informational, excluded from Holm).
EXP_AB_C1_V6_CONTROL = "UX_V2_C1on"
EXP_AB_C1_V6_BASE = "V5U"
EXP_AB_C1_V6_ARMS = tuple(
    dict(base, arm_id=aid, abv6=True, v6q=q, v6p=p, role=role) for aid, base, q, p, role in (
        ("V5U", EXP_AB_C1_V5_ARMS[0], False, False, "V5U reference (C1): UX_V2_C1on + Factor U signal-only class; V6 passive telemetry only (must reproduce 51993046785 V5U)"),
        ("V6Q", EXP_AB_C1_V5_ARMS[0], True, False, "V6Q: V5U + Factor Q (hard class x family x horizon demotion, Core defaults, only adds rejections)"),
        ("V6P", EXP_AB_C1_V5_ARMS[0], False, True, "V6P: V5U + Factor P (headroom reservation for the priority tuple at its min-lot WCL, only adds rejections)"),
        ("V6QP", EXP_AB_C1_V5_ARMS[0], True, True, "V6QP: V5U + Factor Q + Factor P"),
        ("V6Q0", EXP_UX_ARMS[0], True, False, "V6Q0 (informational, excluded from Holm): UX_V2_C1on + Factor Q, no Factor U"),
    ))
EXP_AB_C1_V6_REFERENCES = {
    "UX_V2_C1on": {"runId": "51993046785", "arm": "UX_V2_C1on", "netEur": 54.03349045968328,
                   "maxContinuousDrawdownFraction": 0.0653704954968994, "closedCycles": 151, "positiveMonths": 6},
    "V5U": {"runId": "51993046785", "arm": "V5U", "netEur": 25.339899724970596,
            "maxContinuousDrawdownFraction": 0.0897242140102976, "closedCycles": 160, "positiveMonths": 8},
}
EXP_AB_C1_V6_REPRO_TOL_EUR = 1e-6
EXP_AB_C1_V6_REPRO_TOL_DD = 1e-6
EXP_AB_C1_V6_STOP_KILL_EUR = -100.0
EXP_AB_C1_V6_DD_LIMIT = 0.30
EXP_AB_C1_V6_VARIANTS = ("V6Q", "V6P", "V6QP")
EXP_AB_C1_V6_INFORMATIONAL = ("V6Q0",)
EXP_AB_C1_V6_ALPHA = 0.05
EXP_AB_C1_V6_FX4 = ("EURJPY", "EURUSD", "GBPUSD", "USDJPY")
EXP_AB_C1_V6_FX4_CONTROL_NET_EUR = 62.776014862  # NET FX4 of UX_V2_C1on in 51993046785 (anti-cannibalisation witness, preregistered)
EXP_AB_C1_V6_NIEU_WCL_REASON = "EXEC:REJECT:REJECT_NOT_IN_EXECUTABLE_UNIVERSE:REJECT_EXPC1_CANDIDATE_MIN_LOT_WCL_OVER_UNIFIED_POSITION_CAP"
EXP_AB_C1_V6_FX4_NIEU_V5U_REFERENCE = 3434  # 1784 + 810 + 530 + 310 in V5U of 51993046785
EXP_AB_C1_V6_POOL_CONFIG = {"minObservationsForDemote": 10.0, "demoteZ": 1.0, "readmitMinMeanNetBps": 0.0, "demotedCooldownBarsH1": 48}
EXP_AB_C1_V6_PREREGISTRATION = ("team/quant-v5-postmortem-and-v6-architecture.md sha256 391385824cee374d25bf639dfa216f9b4180f9ed17bf6a8c5272903d041c4225 "
                                "section 6.1 (Option 1 V6-EPA); DIRECTOR GO Option 1")


def _v6_fail(code: str) -> None:
    raise SystemExit("MXM_EXP_AB_C1_V6_" + code)


def _v6_symbol_class(sym: str) -> str:
    from research import mxm_wave2_custody_eval as _w2e
    m = {s: c for s, c, _ in EXP_AB_C1_V5_CLASS_MAP}
    return m.get(sym) or _w2e.infer_asset_class(sym)


def _v6_class_family_segments(t: dict[str, Any]) -> dict[str, dict[str, float]]:
    """NET by segment for FX x B2 and crypto x B1 from the reconciled passive symbol x month x reason x family rows."""
    rows = ((t.get("symbolMonthExitReasonFamilyHorizon") or {}).get("rows")) or []
    out = {"fx|PISTAB_B2_VOLREGIME": {n: 0.0 for n, _, _ in EXP_AB_C1_V5_SEGMENTS},
           "crypto|PISTAB_B1_LEADLAG": {n: 0.0 for n, _, _ in EXP_AB_C1_V5_SEGMENTS}}
    for r in rows:
        key = _v6_symbol_class(str(r.get("symbol"))) + "|" + str(r.get("family"))
        if key not in out:
            continue
        m = str(r.get("month"))
        for name, lo, hi in EXP_AB_C1_V5_SEGMENTS:
            if lo <= m <= hi:
                out[key][name] += float(r.get("netEur_NET") or 0.0)
    return out


def _v6_check_arm(aid: str, arm: dict[str, Any] | None, s: dict[str, Any], owner_spec_changed: bool) -> dict[str, Any]:
    v5arm = None if arm is None or not arm.get("v5u") else {"v5u": True, "v5r": False}
    try:
        t = _v5_check_arm(aid, v5arm, s, owner_spec_changed)
    except SystemExit as e:  # same per-arm guards as V5, reported with the V6 prefix
        _v6_fail(str(e.code).replace("MXM_EXP_AB_C1_V5_", ""))
    if arm is None:  # control: byte-identical UX_V2_C1on, no V6 key at all
        if "v6" in t:
            _v6_fail("CONTROL_V6_LEAK:" + aid)
        return t
    v6 = t.get("v6")
    if not isinstance(v6, dict) or not all(isinstance(v6.get(k), dict) for k in ("factorQ", "factorP", "poolConfig", "zeroRelaxationWitness")):
        _v6_fail("TELEMETRY_MISSING:" + aid + ":v6")
    if v6.get("scope") != EXP_AB_SCOPE or v6.get("replayCloudParityClaimed") is not False or v6.get("passiveTelemetry") is not True:
        _v6_fail("SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
    if (v6.get("factorQ_hardClassDemotion") is not arm["v6q"] or v6.get("factorP_headroomReservation") is not arm["v6p"]
            or v6.get("factorU_signalOnlyClassBase") is not bool(arm.get("v5u")) or v6.get("factorR_remainderBreakEven") is not False):
        _v6_fail("FACTOR_NOT_ISOLATED:" + aid)
    pc = v6["poolConfig"]
    if (pc.get("preregisteredCoreDefaults") is not True or int(pc.get("newNumericParameters", -1)) != 0
            or any(float(pc.get(k, -1)) != float(v) for k, v in EXP_AB_C1_V6_POOL_CONFIG.items())):
        _v6_fail("POOL_CONFIG_NOT_PREREGISTERED:" + aid)
    w = v6["zeroRelaxationWitness"]
    if int(v6.get("v6ZeroRelaxationViolations", -1)) != 0 or int(w.get("violations", -1)) != 0:
        _v6_fail("V6_RELAXATION_DETECTED:" + aid)
    if v6.get("protectionsChanged") is not False:
        _v6_fail("PROTECTION_CHANGED:" + aid)
    rows = v6.get("sizingInvariants") or []
    applied_u = (((t.get("v5") or {}).get("classMap") or {}).get("applied")) or []  # one witness row per Factor U symbol applied in this run
    if v6.get("sizingLayerRelaxed") is not False or (arm.get("v5u") and (not rows or len(rows) != len(applied_u))):
        _v6_fail("FACTOR_U_SIZING_RELAXED:" + aid)
    for x in rows:
        if (x.get("identicalToControl") is not True or float(x.get("gapFloor", -1)) != 0.030 or float(x.get("gapFloorWave2Eval", -1)) != 0.030
                or x.get("expC1AlwaysFloor") is not True or not x.get("spreadCapClass") or x.get("spreadCapClass") != x.get("spreadCapClassControl")
                or str(x.get("sizingAssetClass") or "").strip().lower() not in ("", "unknown")):
            _v6_fail("FACTOR_U_SIZING_RELAXED:" + aid + ":" + str(x.get("symbol")))
    q, p = v6["factorQ"], v6["factorP"]
    if arm["v6q"] != (q.get("mode") == "APPLIED") or (not arm["v6q"] and (int(q.get("rejectApplied") or 0) + int(q.get("unmappedRejectApplied") or 0)) != 0):
        _v6_fail("FACTOR_Q_LEAK:" + aid)
    if arm["v6p"] != (p.get("mode") == "APPLIED") or (not arm["v6p"] and int(p.get("rejectApplied") or 0) != 0):
        _v6_fail("FACTOR_P_LEAK:" + aid)
    return t


def _v6_fx4(per: dict[str, dict[str, Any]]) -> dict[str, Any]:
    net = {s: float((per.get(s) or {}).get("netEur_NET") or 0.0) for s in EXP_AB_C1_V6_FX4}
    nieu = {s: int(((per.get(s) or {}).get("rejectionsByFinalReason") or {}).get(EXP_AB_C1_V6_NIEU_WCL_REASON, 0)) for s in EXP_AB_C1_V6_FX4}
    return {"netEur_NET": sum(net.values()), "perSymbolNetEur": net, "nieuMinLotWclRejects": sum(nieu.values()), "perSymbolNieu": nieu}


def _v6_variant_gates(vid: str, arm: dict[str, Any], a: dict[str, Any], c: dict[str, Any], months: dict[str, float], c_seg: dict[str, float],
                      unc: dict[str, Any], holm_rej: bool, per_symbol: dict[str, Any], t6: dict[str, Any], tel_arm: dict[str, Any],
                      fx4_v: dict[str, Any], fx4_c: dict[str, Any], fx4_base: dict[str, Any], cls_seg: dict[str, Any],
                      p0: bool, run_valid: bool, owner_spec_changed: bool, oos_rows: int, unknown_family: int) -> tuple[dict[str, Any], dict[str, Any]]:
    """Preregistered P0..P8 + mechanism + kill-switches KS1..KS7 of one V6 variant (pure function of the measured aggregates)."""
    net, gross, costs = a["netEur_NET"], a["grossMidEur_BRUT"], a["costsSpreadCommissionSlippageEur"]
    pos = sum(1 for x in months.values() if x > 0)
    ddA, ddB = a["ddExactA"], a["ddEnvelopeB"]
    best_month = max(months.values()) if months else None
    ex_best = None if net is None or best_month is None else net - best_month
    exs = _v4_ex_best_symbol({k: v for k, v in per_symbol.items() if v["cycles"]}, net)
    stop_net = a["stopPlusStopGapNetEur"]
    seg = _v5_segments(months)
    q_rej = int(t6["factorQ"].get("rejectApplied") or 0) + int(t6["factorQ"].get("unmappedRejectApplied") or 0)
    q_dem = len(t6["factorQ"].get("tuplesEverDemoted") or [])
    p_rej = int(t6["factorP"].get("rejectApplied") or 0)
    p8_ok = (not owner_spec_changed and (tel_arm.get("protectionMismatches") or []) == [] and oos_rows == 0 and unknown_family == 0
             and t6.get("sizingLayerRelaxed") is False and int(t6.get("v6ZeroRelaxationViolations") or 0) == 0)
    g = {
        "P0_reproduction": p0,
        "P1_economic": {"netAboveControl": net is not None and c["netEur_NET"] is not None and net > c["netEur_NET"],
                        "grossAboveCosts": gross is not None and costs is not None and gross > costs},
        "P2_risk": {"ddALeDdBBelow30Pct": ddA is not None and ddB is not None and ddA <= ddB + 1e-12 and ddB < EXP_AB_C1_V6_DD_LIMIT,
                    "breachEvents0": a["ddBreachEventsAtOrAbove30Pct"] == 0,
                    "ddBNotAboveControl": ddB is not None and c["ddEnvelopeB"] is not None and ddB <= c["ddEnvelopeB"] + 1e-12,
                    "controlDdEnvelopeB": c["ddEnvelopeB"], "floorGuardEvents": a["floorGuardEvents"],
                    "controlFloorGuardEvents": c["floorGuardEvents"],
                    "floorGuardAtMost1": a["floorGuardEvents"] is not None and int(a["floorGuardEvents"]) <= 1},
        "P3_recurrence": {"positiveMonthsAtLeast9of12": pos >= 9 and len(months) >= 12, "positiveMonths": pos, "months": len(months),
                          "net2024Q4Above0": seg.get("2024-10..12", 0.0) > 0, "net2025Above0": seg.get("2025-01..09", 0.0) > 0,
                          "inactiveMonths0": a.get("inactiveMonths") == 0},
        "P4_uncertainty": _v4_p4(unc, holm_rej),
        "P5_hard21": dict(a["hard21"], closedCycles=a["closedCycles"], ownerHard21Met=a["hard21"].get("all_eligible_weeks_ge_21") is True,
                          control=dict(c["hard21"], closedCycles=c["closedCycles"]),
                          weeksMeeting21NotBelowControl=int(a["hard21"].get("weeksWithAtLeast21ClosedCycles") or 0)
                          >= int(c["hard21"].get("weeksWithAtLeast21ClosedCycles") or 0)),
        "P6_robustness": {"exBestMonthNetAbove0": ex_best is not None and ex_best > 0, "netWithoutBestMonthEur": ex_best,
                          "bestMonthNetEur": best_month, **exs, "stopPlusStopGapNetEur": stop_net,
                          "stopPlusStopGapAtLeastMinus100Eur": stop_net >= EXP_AB_C1_V6_STOP_KILL_EUR,
                          "fx4NetEur": fx4_v["netEur_NET"], "fx4ControlPreregisteredNetEur": EXP_AB_C1_V6_FX4_CONTROL_NET_EUR,
                          "fx4ControlMeasuredNetEur": fx4_c["netEur_NET"],
                          "antiCannibalisationFx4AtLeastControl": fx4_v["netEur_NET"] >= EXP_AB_C1_V6_FX4_CONTROL_NET_EUR - 1e-9},
        "P7_generalisation": {"segmentNetEur": seg, "controlSegmentNetEur": c_seg, "netAbove0InEverySegment": all(v > 0 for v in seg.values()),
                              "classFamilySegmentNetEur": cls_seg,
                              "fxB2AndCryptoB1Above0InEverySegment": bool(cls_seg) and all(v > 0 for d in cls_seg.values() for v in d.values())},
        "P8_protections_oos_family": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB,
                                      "protectionMismatches": tel_arm.get("protectionMismatches"), "oos_rows_seen": oos_rows,
                                      "legsWithUnknownFamily": unknown_family, "sizingLayerRelaxed": t6.get("sizingLayerRelaxed"),
                                      "v6ZeroRelaxationViolations": t6.get("v6ZeroRelaxationViolations"), "passed": p8_ok},
        "mechanism": {"factorQ": {k: t6["factorQ"].get(k) for k in ("mode", "rejectApplied", "unmappedRejectApplied", "wouldRejectCounterfactual",
                                                                   "tuplesEverDemoted", "demotedTuplesAtEnd", "rejectsByTupleMonth")},
                      "factorP": {k: t6["factorP"].get(k) for k in ("mode", "rejectApplied", "wouldRejectCounterfactual", "inactiveNoPriorityTuple",
                                                                   "inactiveNoReserveObserved", "exemptPriorityTuple", "priorityTupleByMonth",
                                                                   "rejectsByTupleMonth")},
                      "fx4NieuMinLotWclRejects": fx4_v["nieuMinLotWclRejects"], "fx4NieuV5UInRun": fx4_base["nieuMinLotWclRejects"],
                      "fx4NieuV5UPreregistered": EXP_AB_C1_V6_FX4_NIEU_V5U_REFERENCE,
                      "fx4NieuBelowV5U": fx4_v["nieuMinLotWclRejects"] < fx4_base["nieuMinLotWclRejects"]},
        "informationalOnly": vid in EXP_AB_C1_V6_INFORMATIONAL,
    }
    mech_ok = bool((not arm["v6q"] or (q_rej > 0 and q_dem >= 1)) and (not arm["v6p"] or p_rej > 0) and g["mechanism"]["fx4NieuBelowV5U"])
    g["mechanism"]["present"] = mech_ok
    p1, p2, p3, p6 = g["P1_economic"], g["P2_risk"], g["P3_recurrence"], g["P6_robustness"]
    g["allPreregisteredGatesPassed"] = bool(
        run_valid and all(p1.values()) and p2["ddALeDdBBelow30Pct"] and p2["breachEvents0"] and p2["ddBNotAboveControl"]
        and p2["floorGuardAtMost1"] and p3["positiveMonthsAtLeast9of12"] and p3["net2024Q4Above0"] and p3["net2025Above0"]
        and p3["inactiveMonths0"] and g["P4_uncertainty"]["passed"] and g["P5_hard21"]["weeksMeeting21NotBelowControl"]
        and p6["exBestMonthNetAbove0"] and p6["exBestSymbolNetAbove0"] and p6["stopPlusStopGapAtLeastMinus100Eur"]
        and p6["antiCannibalisationFx4AtLeastControl"] and g["P7_generalisation"]["netAbove0InEverySegment"]
        and g["P7_generalisation"]["fxB2AndCryptoB1Above0InEverySegment"] and p8_ok and mech_ok)
    k = {"variantRejected_KS1_stopPlusStopGapBelowMinus100Eur": stop_net < EXP_AB_C1_V6_STOP_KILL_EUR,
         "variantRejected_KS2_ddAtOrAbove30PctOrAboveControl": ddB is None or ddB >= EXP_AB_C1_V6_DD_LIMIT
         or c["ddEnvelopeB"] is None or ddB > c["ddEnvelopeB"] + 1e-12,
         "variantRejected_KS3_belowControl": net is None or c["netEur_NET"] is None or net < c["netEur_NET"],
         "variantRejected_KS4_mechanismAbsent": not mech_ok,
         "variantRejected_KS5_net2025NotAbove0": not seg.get("2025-01..09", 0.0) > 0,
         "variantRejected_KS6_protectionOrWitness": not p8_ok,
         "variantRejected_KS7_p0Failed": not p0}
    k["variantRejected"] = any(v for kk, v in k.items() if kk.startswith("variantRejected_"))
    return g, k


def exp_ab_c1_v6_reading(stage: Path, out: Path, summaries: dict[str, Any], ux: dict[str, Any],
                         owner_spec_path: Path | None = None) -> dict[str, Any]:
    """EXP-AB+C1 V6 reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on flag / factor leaks, scope / parity claim, protection
    changes, Factor U sizing relaxation, V6 zero-relaxation witness violations, non-preregistered pool configuration, window after
    the Dev end, OOS rows, unreconciled telemetry; legs with an unknown family invalidate the run; P0 = UX_V2_C1on and V5U both
    reproduce 51993046785 exactly. Preregistered gates P0..P8 + kill-switches KS1..KS7; Holm m = 3 over V6Q / V6P / V6QP."""
    ctrl, base = EXP_AB_C1_V6_CONTROL, EXP_AB_C1_V6_BASE
    arm_by_id = {x["arm_id"]: x for x in EXP_AB_C1_V6_ARMS}
    ids = [ctrl] + [x["arm_id"] for x in EXP_AB_C1_V6_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    tel = {aid: _v6_check_arm(aid, arm_by_id.get(aid), summaries[aid], owner_spec_changed) for aid in ids}
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        _v6_fail("OOS_ROWS_SEEN")
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    for aid, e in evals.items():
        if tuple(sorted(((e.get("aggregation") or {}).get("symbols")) or [])) != tuple(ux["assembledRoster"]):
            _v6_fail("EXTENDED_UNIVERSE_NOT_EVALUATED:" + aid)
    econ = {}
    for aid, e in evals.items():
        x = _econ(e)
        dd = e.get("drawdown") or {}
        dual = dd.get("dualCertification") or {}
        x["ddExactA"] = None if dual.get("ddExactSimultaneousMax") is None else float(dual["ddExactSimultaneousMax"])
        x["ddEnvelopeB"] = None if dd.get("maxContinuousDrawdownFraction") is None else float(dd["maxContinuousDrawdownFraction"])
        x["ddBreachEventsAtOrAbove30Pct"] = dd.get("breachEventsAtOrAbove30Pct")
        x["floorGuardEvents"] = (e.get("floorGuard") or {}).get("events")
        h = e.get("hard21") or {}
        x["hard21"] = {k: h.get(k) for k in ("weeksWithAtLeast21ClosedCycles", "eligibleWeeks", "maxClosedCyclesPerEligibleWeek",
                                             "medianClosedCyclesPerEligibleWeek", "minClosedCyclesPerEligibleWeek", "all_eligible_weeks_ge_21")}
        x["closedCycles"] = (e.get("cycles") or {}).get("closed")
        rn = _v1v2_ledger_reason_net(stage / aid / "cycles.csv")
        x["netByExitReason"] = dict(sorted(rn.items()))
        x["stopPlusStopGapNetEur"] = rn.get("STOP", 0.0) + rn.get("STOP_GAP", 0.0)
        econ[aid] = x
    monthly = {aid: _ab_monthly_net(e) for aid, e in evals.items()}
    unc = {aid: _v3_uncertainty(_v3_cycle_pairs(stage / aid / "cycles.csv")) for aid in ids}
    recon = {aid: _c1_reconcile_telemetry(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    recon_fh = {aid: _v1v2_reconcile_family_horizon(tel[aid], stage / aid / "cycles.csv", econ[aid]["netEur_NET"]) for aid in ids}
    for aid in ids:
        if not recon[aid]["reconciled"] or not recon_fh[aid]["reconciled"]:
            _v6_fail("PASSIVE_TELEMETRY_NOT_RECONCILED:" + aid)
    unknown_family = {aid: max(_v4_unknown_family_legs(tel[aid]), int(recon_fh[aid].get("legsWithUnknownFamily") or 0)) for aid in ids}
    run_invalid_unknown = any(v > 0 for v in unknown_family.values())
    symbols = {aid: _exp_ux_symbol_report(evals[aid], tel[aid], ux["assembledRoster"], stage / aid / "exp_q1_opportunities.csv") for aid in ids}
    fx4 = {aid: _v6_fx4(symbols[aid]["perSymbol"]) for aid in ids}
    cls_seg = {aid: _v6_class_family_segments(tel[aid]) for aid in ids}
    repro = {}
    for aid in (ctrl, base):
        ref, a = EXP_AB_C1_V6_REFERENCES[aid], econ[aid]
        rc = {"reference": ref, "netEur": a["netEur_NET"], "ddEnvelopeB": a["ddEnvelopeB"], "closedCycles": a["closedCycles"],
              "positiveMonths": sum(1 for v in monthly[aid].values() if v > 0)}
        rc["netOk"] = rc["netEur"] is not None and abs(rc["netEur"] - ref["netEur"]) <= EXP_AB_C1_V6_REPRO_TOL_EUR
        rc["ddOk"] = rc["ddEnvelopeB"] is not None and abs(rc["ddEnvelopeB"] - ref["maxContinuousDrawdownFraction"]) <= EXP_AB_C1_V6_REPRO_TOL_DD
        rc["cyclesOk"] = rc["closedCycles"] == ref["closedCycles"]
        rc["positiveMonthsOk"] = rc["positiveMonths"] == ref["positiveMonths"]
        rc["passed"] = bool(rc["netOk"] and rc["ddOk"] and rc["cyclesOk"] and rc["positiveMonthsOk"])
        repro[aid] = rc
    p0 = all(r["passed"] for r in repro.values())
    witness_total = sum(int((tel[aid].get("v6") or {}).get("v6ZeroRelaxationViolations") or 0) for aid in ids)
    sizing_relaxed = any(bool((tel[aid].get("v6") or {}).get("sizingLayerRelaxed")) for aid in ids)
    run_valid = bool(p0 and not owner_spec_changed and oos_rows == 0 and not run_invalid_unknown and witness_total == 0 and not sizing_relaxed)
    holm = _v3_holm({vid: unc[vid]["bootstrapOneSidedPValue"] for vid in EXP_AB_C1_V6_VARIANTS}, EXP_AB_C1_V6_ALPHA)
    c = econ[ctrl]
    c_seg = _v5_segments(monthly[ctrl])
    gates: dict[str, Any] = {}
    kill: dict[str, Any] = {"KS7_runInvalid_P0Failed": not p0, "KS6_runInvalid_protectionChanged": owner_spec_changed,
                            "KS6_runInvalid_v6ZeroRelaxationViolations": witness_total, "KS6_runInvalid_sizingLayerRelaxed": sizing_relaxed,
                            "runInvalid_oosRowsSeen": oos_rows != 0, "runInvalid_legsWithUnknownFamily": run_invalid_unknown,
                            "legsWithUnknownFamily": unknown_family, "runValid": run_valid}
    eligible = []
    for vid in EXP_AB_C1_V6_VARIANTS + EXP_AB_C1_V6_INFORMATIONAL:
        g, k = _v6_variant_gates(vid, arm_by_id[vid], econ[vid], c, monthly[vid], c_seg, unc[vid], bool(holm["rejected"].get(vid, False)),
                                 symbols[vid]["perSymbol"], tel[vid]["v6"], tel[vid], fx4[vid], fx4[ctrl], fx4[base], cls_seg[vid],
                                 p0, run_valid, owner_spec_changed, oos_rows, unknown_family[vid])
        gates[vid], kill[vid] = g, k
        if vid in EXP_AB_C1_V6_VARIANTS and g["allPreregisteredGatesPassed"] and not k["variantRejected"]:
            eligible.append(vid)
    d = lambda x, y, kk: None if x.get(kk) is None or y.get(kk) is None else x[kk] - y[kk]
    keys = ("grossMidEur_BRUT", "costsSpreadCommissionSlippageEur", "swapEur", "netEur_NET", "closedCycles", "stopPlusStopGapNetEur")
    comparisons = {vid + "_minus_" + ref: {kk: d(econ[vid], econ[ref], kk) for kk in keys}
                   for vid in EXP_AB_C1_V6_VARIANTS + EXP_AB_C1_V6_INFORMATIONAL for ref in (ctrl, base)}
    inter = None
    if all(econ[x]["netEur_NET"] is not None for x in ("V6QP", "V6Q", "V6P", base)):
        inter = econ["V6QP"]["netEur_NET"] - econ["V6Q"]["netEur_NET"] - econ["V6P"]["netEur_NET"] + econ[base]["netEur_NET"]
    return {"schema": "mxm.expab-c1.v6.reading.v1", "optIn": True, "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
            "window": DEV_WINDOW, "universe": {"assembledRoster": ux["assembledRoster"], "assembledCount": len(ux["assembledRoster"])},
            "oos_rows_seen": oos_rows, "control": ctrl, "factorialBase": base,
            "arms": dict({ctrl: "control C0: UX_V2_C1on (must reproduce 51993046785 exactly)"}, **{x["arm_id"]: x["role"] for x in EXP_AB_C1_V6_ARMS}),
            "factors": {x["arm_id"]: {"U_signalOnlyClass": bool(x.get("v5u")), "Q_hardClassDemotion": x["v6q"], "P_headroomReservation": x["v6p"],
                                      "R_remainderBreakEven": False} for x in EXP_AB_C1_V6_ARMS},
            "preregistration": EXP_AB_C1_V6_PREREGISTRATION,
            "reproduction": dict(repro, P0_reproductionPassed=p0),
            "econ": econ, "monthlyNetEur": monthly, "perLegNetUncertainty": unc, "holmBonferroni": holm,
            "passiveTelemetryReconciliation": recon, "familyHorizonReconciliation": recon_fh,
            "v6Telemetry": {aid: tel[aid].get("v6") for aid in ids}, "fx4": fx4, "classFamilySegments": cls_seg,
            "perSymbolDynamicMonetaryRoleNetWinRateCycles": symbols,
            "comparisons_preregistered": comparisons, "interactionNetEur_QP_minus_Q_minus_P_plus_V5U": inter,
            "gates": gates, "killSwitch": kill, "variantsPassingAllGatesHolmAndKillSwitches": eligible,
            "protections": {"ownerSpecChanged": owner_spec_changed, "ownerSpecBlobPreregistered": EXP_AB_OWNER_SPEC_BLOB},
            "noPostHocTuning": "PREREGISTERED_V6_FACTOR_Q_HARD_CLASS_DEMOTION_FACTOR_P_HEADROOM_RESERVATION; NO NEW NUMERIC PARAMETER; NO SYMBOL SELECTION; NO PROTECTION RELAXED",
            "verdict_epistemic": "UNDEMONSTRATED"}


def _find(d, key):
    if isinstance(d, dict):
        if key in d:
            return d[key]
        for v in d.values():
            r = _find(v, key)
            if r is not None:
                return r
    return None



# ---------------------------------------------------------------------------------------------------------------------------
# ED60 forensic causal telemetry (opt-in, --exp-ed60-forensic). SCOPE: DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false.
# Ed. 60 E250-E252 (INDEPENDENT_RESEARCH_REGISTER_ed60_6326d89b.md sha256 5b06705b...d211), DIRECTOR ask-ikywfh.
# 4 decision-neutral arms (same decisions as V2 / B_pistaA C1 ON / OFF) + ID-correlated reading of the 8 OWNER phenomena.
# Only aggregates are published; per-ID rows (exp_q1_*, exp_ed60_*, cycles.csv) stay private and are sealed by custody.
# Status economic: UNDEMONSTRATED. No decision-changing arm here: the hypotheses below are PREREGISTERED (premise checks only).
# ---------------------------------------------------------------------------------------------------------------------------
EXP_ED60_PRIVATE_FILES = ("exp_ed60_allocator.csv", "exp_ed60_positions.csv")
EXP_ED60_ARMS = tuple(
    {"arm_id": aid, "mode": "CompactAlpha", "info": (), "roster17": True, "abv": True, "abv3": True, "abv4": g, "v4g": g, "aba": True, "abb": True,
     "c1": c1, "pistaA": True, "pistaB": True, "tsm": tsm, "ed60": True, "reference": ref, "role": role}
    for aid, c1, tsm, g, ref, role in (
        ("ED60_V2_control", True, "AdverseOnly", False, ("51817011817/51841546755", 43.77137882845891),
         "V2 = Track B + Track A rule 4 AdverseOnly + EXP-C1 ON + ED60 passive telemetry (must reproduce V2 exactly)"),
        ("ED60_V2_C1off", False, "AdverseOnly", False, None,
         "V2 with EXP-C1 OFF + ED60 passive telemetry (pair partner of ED60_V2_control; diagnostic, no reference)"),
        ("ED60_B_C1on", True, "Standard", False, ("51799411516", 41.02406208064021),
         "B_pistaA_C1on + ED60 passive telemetry (must reproduce a1 B_pistaA_C1on exactly)"),
        ("ED60_B_C1off", False, "Standard", False, ("51799411516", 14.086392126210303),
         "B_pistaA_C1off + ED60 passive telemetry (must reproduce a1 B_pistaA_C1off exactly)"),
        ("ED60_V4G", True, "AdverseOnly", True, ("51944007725", 54.14542130392368),
         "V4G = V2 + Factor G (confirmed positive in 51944007725; Factor P falsified on 2025 and excluded) + ED60 passive telemetry "
         "(must reproduce V4G NET exactly; its UNKNOWN ETHUSD STOP leg must now carry the entry family => runValid restored)"),
    ))
EXP_ED60_PAIRS = (("ED60_B_C1off", "ED60_B_C1on"), ("ED60_V2_C1off", "ED60_V2_control"), ("ED60_V2_control", "ED60_V4G"))  # last: G off -> G on
EXP_ED60_REPRO_TOL_EUR = 1e-6
EXP_ED60_FX4 = ("EURUSD", "GBPUSD", "USDJPY", "EURJPY")
EXP_ED60_SEG2_MS = int(datetime(2025, 1, 1, tzinfo=timezone.utc).timestamp() * 1000)
EXP_ED60_ALPHA = 0.05
EXP_ED60_M = 3  # three preregistered hypotheses => Bonferroni 98.33% two-sided
EXP_ED60_Q = (EXP_ED60_ALPHA / EXP_ED60_M / 2, 1 - EXP_ED60_ALPHA / EXP_ED60_M / 2)
EXP_ED60_MEMORY_CAUSES = ("XIXA_TRUST_MULTIPLIER", "EDGE_CALIBRATOR_SHRINK", "STOP_TAIL_COST_MEMORY")
EXP_ED60_NOT_FINANCEABLE = ("REJECT_TWO_TIER_STOP_RISK_CAP", "REJECT_TWO_TIER_STRESS_WCL_CAP", "REJECT_SINGLE_POSITION_WCL_CAP",
                            "REJECT_GRANULARITY_FRONTIER", "REJECT_GRANULARITY_WCL", "REJECT_GRANULARITY_STEP", "REJECT_MARGIN_CAP", "REJECT_FACTOR_CAP")
EXP_ED60_PREREGISTRATION = ("team/quant-ed60-forensic-causal-pr.md; Ed. 60 E250-E252 register sha256 "
                            "5b06705b9746ef1339b0fe7b022e0464dda221248cfed808e0e1edf370e5d211; DIRECTOR ask-ikywfh")


def _arm_private_files(arm: dict[str, Any]) -> tuple[str, ...]:
    base = PER_TRADE_FILES if arm.get("recorder", True) else BASE_PRIVATE_FILES
    return base + (EXP_ED60_PRIVATE_FILES if arm.get("ed60") else ())


def _f(x: Any) -> float | None:
    try:
        v = float(x)
    except (TypeError, ValueError):
        return None
    return v if math.isfinite(v) else None


def _ed60_month(ms: int) -> str:
    return datetime.fromtimestamp(int(ms) / 1000, timezone.utc).strftime("%Y-%m")


def _ed60_shadow_stats(vals: list[tuple[int, float]], with_ci: bool = False) -> dict[str, Any]:
    n = len(vals)
    out: dict[str, Any] = {"maturedShadow": n, "meanShadowNetBps": (sum(v for _, v in vals) / n) if n else None,
                           "sumShadowNetBps": sum(v for _, v in vals), "positiveRate": (sum(1 for _, v in vals if v > 0) / n) if n else None}
    if with_ci and n >= 8:
        boot = sorted(block_bootstrap(sorted(vals), lambda xs: sum(xs) / len(xs) if xs else 0.0))
        lo = boot[int(EXP_ED60_Q[0] * (len(boot) - 1))]
        hi = boot[int(EXP_ED60_Q[1] * (len(boot) - 1))]
        out["meanShadowNetBpsCI_bonferroni_m3"] = [lo, hi]
    return out


def _ed60_pair(stage: Path, off_id: str, on_id: str) -> dict[str, Any]:
    """Pair decomposition on the SAME opportunity key (decisionMs|symbol|horizon|direction, same family): common executed
    opportunities at common feasible volume (linear per-unit scaling, declared approximation) and native, exclusive entries
    of each arm with the other arm's final reason, reconciled to the arm NET."""
    def load(aid: str):
        pos = {r["opp_key"]: r for r in _rows(stage / aid / "exp_ed60_positions.csv") if r.get("opp_key")}
        opp = {r["opp_key"]: r for r in _rows(stage / aid / "exp_q1_opportunities.csv")}
        net = sum(float(r["net_eur"]) for r in _rows(stage / aid / "cycles.csv"))
        return pos, opp, net
    p_off, o_off, net_off = load(off_id)
    p_on, o_on, net_on = load(on_id)
    seg = lambda k: "2024-11..12" if int(k.split("|")[0]) < EXP_ED60_SEG2_MS else "2025-01..09"
    acc: dict[str, dict[str, Any]] = {}

    def a(s: str) -> dict[str, Any]:
        return acc.setdefault(s, {"commonExecuted": 0, "commonFamilyMismatch": 0, "commonNetOffNative": 0.0, "commonNetOnNative": 0.0,
                                  "commonNetOffAtCommonVolume": 0.0, "commonNetOnAtCommonVolume": 0.0,
                                  "exclusiveOn": 0, "exclusiveOnNet": 0.0, "exclusiveOff": 0, "exclusiveOffNet": 0.0,
                                  "exclusiveOnOffArmFinalReason": {}, "exclusiveOffOnArmFinalReason": {}})
    for k in sorted(set(p_off) | set(p_on)):
        s = a(seg(k))
        x, y = p_off.get(k), p_on.get(k)
        if x and y:
            s["commonExecuted"] += 1
            if x.get("family") != y.get("family"):
                s["commonFamilyMismatch"] += 1
            ux, uy = _f(x.get("units_entry")) or 0.0, _f(y.get("units_entry")) or 0.0
            nx, ny = float(x["net_eur"]), float(y["net_eur"])
            cu = min(ux, uy)
            s["commonNetOffNative"] += nx
            s["commonNetOnNative"] += ny
            s["commonNetOffAtCommonVolume"] += nx * cu / ux if ux > 0 else 0.0
            s["commonNetOnAtCommonVolume"] += ny * cu / uy if uy > 0 else 0.0
        elif y:
            s["exclusiveOn"] += 1
            s["exclusiveOnNet"] += float(y["net_eur"])
            r = _public_reason((o_off.get(k) or {}).get("final_reason") or "NOT_A_CANDIDATE_IN_OFF_ARM")
            s["exclusiveOnOffArmFinalReason"][r] = s["exclusiveOnOffArmFinalReason"].get(r, 0) + 1
        else:
            s["exclusiveOff"] += 1
            s["exclusiveOffNet"] += float(x["net_eur"])
            r = _public_reason((o_on.get(k) or {}).get("final_reason") or "NOT_A_CANDIDATE_IN_ON_ARM")
            s["exclusiveOffOnArmFinalReason"][r] = s["exclusiveOffOnArmFinalReason"].get(r, 0) + 1
    for s in acc.values():
        s["sizingEffectOn_nativeMinusCommon"] = s["commonNetOnNative"] - s["commonNetOnAtCommonVolume"]
        s["sizingEffectOff_nativeMinusCommon"] = s["commonNetOffNative"] - s["commonNetOffAtCommonVolume"]
        s["sameVolumeQualityDelta_OnMinusOff"] = s["commonNetOnAtCommonVolume"] - s["commonNetOffAtCommonVolume"]
    tot_off = sum(s["commonNetOffNative"] + s["exclusiveOffNet"] for s in acc.values())
    tot_on = sum(s["commonNetOnNative"] + s["exclusiveOnNet"] for s in acc.values())
    return {"off": off_id, "on": on_id, "key": "decisionMs|symbol|horizon|direction (EXP-Q1 OppKey), family checked",
            "commonVolumeMethod": "LINEAR_PER_UNIT_SCALING_OF_NATIVE_LEG_NET (declared approximation; minimum commission not re-modelled)",
            "bySegment": acc, "reconciliation": {"pairNetOff": tot_off, "armNetOff": net_off, "pairNetOn": tot_on, "armNetOn": net_on,
                                                 "reconciled": abs(tot_off - net_off) <= 1e-6 and abs(tot_on - net_on) <= 1e-6}}


def _ed60_arm(stage: Path, aid: str, s: dict[str, Any]) -> dict[str, Any]:
    t, ab = s["expEd60Forensic"], s["expAb"]
    temporal = t["temporalAttribution"]["rows"]
    net = float(s["netEur"])
    tnet = sum(float(r["netEur_NET"]) for r in temporal)
    tgross = sum(float(r["grossMidEur_BRUT"]) for r in temporal)
    if abs(tnet - net) > 1e-6 or abs(tgross - float(s["grossMidEur"])) > 1e-6:
        raise SystemExit("MXM_EXP_ED60_TEMPORAL_UNRECONCILED:" + aid)

    def group(keys: tuple[str, ...], rows=temporal) -> dict[str, dict[str, float]]:
        g: dict[str, dict[str, float]] = {}
        for r in rows:
            k = "|".join(str(r[x]) for x in keys)
            a = g.setdefault(k, {"legs": 0, "grossMidEur_BRUT": 0.0, "costsSpreadCommissionSlippageEur": 0.0, "swapEur_signed": 0.0, "netEur_NET": 0.0})
            for x in a:
                a[x] += float(r[x])
        return dict(sorted(g.items()))
    by62 = group(("segment62d",))
    first62 = by62.get("FIRST_62D", {}).get("netEur_NET", 0.0)
    fx_rows = [dict(r, fx4="FX4" if r["symbol"] in EXP_ED60_FX4 else "REST") for r in temporal]
    # (2) monthly activity + adaptive memory decomposition at the allocator input
    alloc_rows = t["allocatorInputDecomposition"]["rows"]
    months = sorted({r["month"] for r in alloc_rows} | set(t.get("monthlyDecisions", {})) | {r["exitMonth"] for r in temporal})
    tradable = {r["month"]: r["tradablePassed"] for r in ((ab.get("pistaBCounters") or {}).get("byMonth") or [])}
    monthly = {}
    for m in months:
        nne = [r for r in alloc_rows if r["month"] == m and r["allocatorReason"] == "REJECT_NO_NET_EDGE"]
        causes = {}
        for r in nne:
            causes[r["noNetEdgeCause"]] = causes.get(r["noNetEdgeCause"], 0) + int(r["evaluations"])
        tot = sum(causes.values())
        dec = t.get("monthlyDecisions", {}).get(m, {})
        monthly[m] = {"tradableSignalsPassed": tradable.get(m), "allocatorEvaluations": sum(int(r["evaluations"]) for r in alloc_rows if r["month"] == m),
                      "noNetEdge": tot, "noNetEdgeByCause": dict(sorted(causes.items())),
                      "noNetEdgeMemoryShare": (sum(causes.get(c, 0) for c in EXP_ED60_MEMORY_CAUSES) / tot) if tot else None,
                      "admitDecisions": sum(int(v) for k, v in dec.items() if k.startswith("ADMIT")),
                      "breakerMinVolumeAdmits": int(dec.get("ADMIT_BREAKER_MIN_VOLUME", 0)),
                      "fullExits": int(sum(float(r["legs"]) for r in temporal if r["exitMonth"] == m and r["legType"] == "FULL_EXIT")),
                      "decisionsByReason": dec}
    # private join: allocator ledger <-> EXP-Q1 shadow outcome (same OppKey) => quality of memory-suppressed candidates
    opps = {r["opp_key"]: r for r in _rows(stage / aid / "exp_q1_opportunities.csv")}
    alloc_priv = _rows(stage / aid / "exp_ed60_allocator.csv")
    by_cause: dict[str, list[tuple[int, float]]] = {}
    unlinked = 0
    for r in alloc_priv:
        o = opps.get(r["opp_key"])
        if o is None:
            unlinked += 1
            continue
        if r["allocator_reason"] == "REJECT_NO_NET_EDGE" and o.get("shadow_matured") == "1" and _f(o.get("shadow_net_bps")) is not None:
            by_cause.setdefault(r["no_net_edge_cause"], []).append((int(r["decision_ms"]), float(o["shadow_net_bps"])))
    memory_all = sorted(x for c in EXP_ED60_MEMORY_CAUSES for x in by_cause.get(c, []))
    # (7) rejected-candidate quality by final reason (EXP-Q1 shadow) + financeability + ShadowReplay population reconciliation
    rej: dict[str, list[tuple[int, float]]] = {}
    counts: dict[str, int] = {}
    reached_alloc = {r["opp_key"] for r in alloc_priv}
    fin: dict[str, dict[str, int]] = {}
    for k, o in opps.items():
        fr = _public_reason(o.get("final_reason") or "")
        counts[fr] = counts.get(fr, 0) + 1
        f = "FINANCEABLE_MIN_LOT_TWO_TIER_PASSED" if k in reached_alloc else ("NOT_FINANCEABLE_AT_DECISION_EQUITY" if fr in EXP_ED60_NOT_FINANCEABLE else "NOT_SIZED")
        fin.setdefault(fr, {}).setdefault(f, 0)
        fin[fr][f] += 1
        if o.get("shadow_matured") == "1" and _f(o.get("shadow_net_bps")) is not None:
            rej.setdefault(fr, []).append((int(o["decision_ms"]), float(o["shadow_net_bps"])))
    sh = s.get("shadowReplay") or {}
    shadow_recon = {"nativeEnqueued": sh.get("enqueuedEpisodes"), "nativeMatured": sh.get("maturedEpisodes"),
                    "q1ShadowEnqueued": sum(1 for o in opps.values() if o.get("shadow_enqueued") == "1"),
                    "q1ShadowMatured": sum(1 for o in opps.values() if o.get("shadow_matured") == "1"),
                    "q1Opportunities": len(opps), "nativeDecisionEvents": sum(int(v) for v in (s.get("decisions") or {}).values()),
                    "allocatorEvaluations": len(alloc_priv), "allocatorRowsWithoutQ1Opportunity": unlinked}
    # (3) weekly funnel vs Core HARD21 eligible weeks + ID chain cycles <-> q1 <-> ed60
    fit = s.get("cleanSlateFitness") or {}
    ew = fit.get("eligibleWeekRoundTrips") or {}
    wk = t["weeklyFunnel"]["rows"]
    boundary = [{"weekStartUtc": r["weekStartUtc"], "hard21EligibleExits": r["hard21EligibleExitsByExitWeek"]} for r in wk
                if r["weekStartUtc"] not in ew and int(r["hard21EligibleExitsByExitWeek"]) > 0]
    mism = [r["weekStartUtc"] for r in wk if r["weekStartUtc"] in ew and int(ew[r["weekStartUtc"]]) != int(r["hard21EligibleExitsByExitWeek"])]
    ew_sorted = sorted(ew)
    cyc_ids = {r["id"] for r in _rows(stage / aid / "cycles.csv")}
    q1_ids = {o["position_id"] for o in opps.values() if o.get("position_id")}
    ed_ids = {r["position_id"] for r in _rows(stage / aid / "exp_ed60_positions.csv")}
    hard21 = {"eligibleWeeks": len(ew), "eligibleWeekRoundTripsSum": sum(int(v) for v in ew.values()),
              "hard21EligibleExitsTotal": sum(int(r["hard21EligibleExitsByExitWeek"]) for r in wk),
              "boundaryWeeksOutsideEligibleCalendar": boundary, "eligibleWeeksCountMismatch": mism,
              "first9EligibleWeeks": sum(int(ew[k]) for k in ew_sorted[:9]), "remainingEligibleWeeks": sum(int(ew[k]) for k in ew_sorted[9:]),
              "maxPerEligibleWeek": max([int(v) for v in ew.values()] or [0]), "eligibleWeeksWithZero": sum(1 for v in ew.values() if int(v) == 0),
              "weeksMeeting21": sum(1 for v in ew.values() if int(v) >= 21),
              "admissionReconciliation": t["admissionReconciliation"],
              "idChain": {"cyclesIds": len(cyc_ids), "q1FilledIds": len(q1_ids), "ed60PositionIds": len(ed_ids),
                          "cyclesEqualsEd60": cyc_ids == ed_ids, "q1FilledMinusCycles": len(q1_ids - cyc_ids), "cyclesMinusQ1Filled": len(cyc_ids - q1_ids)}}
    if cyc_ids != ed_ids:
        raise SystemExit("MXM_EXP_ED60_ID_CHAIN_BROKEN:" + aid)
    # (6) geometry, reconciled with expAb.givebackExecutedPositions and the Core partial-reduction totals
    geo = t["positionGeometry"]
    gb = ab.get("givebackExecutedPositions") or {}
    pos = _rows(stage / aid / "exp_ed60_positions.csv")
    part_net = sum(float(r["partial_net_eur"]) for r in pos)
    rem_after_partial = sum(float(r["remainder_net_eur"]) for r in pos if int(r["partial_legs"]) > 0)
    gave = [r for r in pos if (_f(r["mfe_bps_h1close"]) or 0) >= 20 and (_f(r["realized_exec_bps"]) or 0) <= 0]
    bands = {}
    for r in gave:
        q = _f(r["mfe_over_d0"])
        b = "D0_UNKNOWN" if q is None else "LT_0.25" if q < 0.25 else "0.25_0.5" if q < 0.5 else "0.5_1" if q < 1 else "GE_1"
        bands[b] = bands.get(b, 0) + 1
    geometry = {"reachedMfe20Bps": geo["reachedMfe20Bps"], "gaveBackToLe0": geo["reachedMfe20BpsExitedAtOrBelow0"],
                "reconciledWithExpAbGiveback": geo["reachedMfe20Bps"] == gb.get("reachedMfe20Bps") and geo["reachedMfe20BpsExitedAtOrBelow0"] == gb.get("reachedMfe20BpsExitedAtOrBelow0"),
                "gaveBackNotArmed": geo["gaveBackNotArmed"], "gaveBackNotArmedMfeBelowHalfD0": geo["gaveBackNotArmedMfeBelowHalfD0"],
                "gaveBackArmed": geo["gaveBackArmed"], "gaveBackVolumeBelow2MinLot": geo["gaveBackVolumeBelow2MinLot"],
                "gaveBackByMfeOverD0Band": dict(sorted(bands.items())),
                "partialLegsNetEur": part_net, "corePartialReductionNetEur": fit.get("partialReductionNetEur"),
                "partialReconciled": fit.get("partialReductionNetEur") is None or abs(part_net - float(fit["partialReductionNetEur"])) <= 1e-6,
                "remainderNetAfterPartialEur": rem_after_partial, "rows": geo["rows"]}
    fam_rows = ab.get("symbolMonthExitReasonFamilyHorizon", {}).get("rows") or []
    unknown = [r for r in fam_rows if r.get("family") in ("UNKNOWN", "")]
    if unknown or int(t["familyIntegrity"]["unknownFamilyLegs"]) != 0:
        raise SystemExit("MXM_EXP_ED60_UNKNOWN_FAMILY:" + aid)
    return {
        "p1_temporal": {"netEur_NET": net, "first62DaysNetEur": first62, "after62DaysNetEur": by62.get("AFTER_62D", {}).get("netEur_NET", 0.0),
                        "first62DaysShareOfNet": first62 / net if net else None, "bySegment62d": by62,
                        "bySemesterFamily": group(("semester", "family")), "bySemesterAssetClass": group(("semester", "assetClass"))},
        "p2_activityAndMemory": {"monthly": monthly, "noNetEdgeShadowByCause": {c: _ed60_shadow_stats(v) for c, v in sorted(by_cause.items())},
                                 "noNetEdgeMemoryCausedShadow": _ed60_shadow_stats(memory_all, with_ci=True)},
        "p3_hard21Funnel": hard21,
        "p4_familyClassSemester": {"byFx4SemesterFamily": group(("fx4", "semester", "family"), fx_rows),
                                   "bySemesterFamilyClass": group(("semester", "family", "assetClass"))},
        "p6_geometry": geometry,
        "p7_rejectedQuality": {"byFinalReason": {r: dict(_ed60_shadow_stats(v), opportunities=counts.get(r, 0), financeability=fin.get(r, {}))
                                                 for r, v in sorted(rej.items())},
                               "shadowPopulationReconciliation": shadow_recon},
        "p8_familyIntegrity": {"unknownFamilyRows": 0, "familyAuthority": t["familyIntegrity"]["familyAuthority"],
                               "floorGuardRows": [{k: r.get(k) for k in ("symbol", "month", "family", "netEur_NET")} for r in fam_rows if r.get("exitReason") == "FLOOR_GUARD"]},
    }


def _ed60_hypotheses(arms: dict[str, Any], pairs: dict[str, Any]) -> dict[str, Any]:
    v2 = arms.get("ED60_V2_control") or {}  # base = V2 (V4G edge NOT demonstrated: diagnostic arm only)
    geo = v2.get("p6_geometry") or {}
    gave = int(geo.get("gaveBackToLe0") or 0)
    bands = geo.get("gaveBackByMfeOverD0Band") or {}
    ha_support = gave > 0 and (int(bands.get("0.5_1", 0)) / gave) >= 0.5
    ha_premise = None if gave == 0 else ("SUPPORTED" if ha_support else "FALSIFIED")
    mem = (v2.get("p2_activityAndMemory") or {}).get("noNetEdgeMemoryCausedShadow") or {}
    ci = mem.get("meanShadowNetBpsCI_bonferroni_m3")
    hb_premise = "UNKNOWN" if ci is None else ("SUPPORTED" if ci[0] > 0 else "FALSIFIED")
    pv = ((pairs.get("ED60_V2_C1off__ED60_V2_control") or {}).get("bySegment") or {}).get("2025-01..09") or {}
    hc_premise = "UNKNOWN" if not pv else ("SUPPORTED" if pv.get("exclusiveOnNet", 0.0) < 0 and pv.get("sizingEffectOn_nativeMinusCommon", 0.0) < 0 else "FALSIFIED")
    gates = {"P0": "control arms reproduce V2 NET +43.7713788285, V4G +54.1454213039 and B_pistaA C1 ON/OFF references +- 1e-6",
             "P1": "NET_variant > NET_V2_control (BRUT, costs, swap, NET reported separately) AND same-opportunity (common id) delta > 0",
             "P2": "DD_A <= DD_B < 30% continuous, zero breach events, DD_B_variant <= DD_B_V2_control",
             "P3": ">= 9/12 positive months", "P4": "per-leg NET CI lower > 0 at Bonferroni 98.33% (m=3) block bootstrap",
             "P5": "HARD21 weeks meeting 21 non-decreasing vs control; full cycles signal-driven (no forcing)",
             "P6": "ex-best-symbol NET > 0", "P7": "generalisation: NET > 0 separately in 2024-11..12 and 2025-01..09 (no extra qualification condition)",
             "P8": "oos_rows_seen == 0, unknown family legs == 0, protections unchanged (DD 30%, HARD21, real costs, FloorGuard, initial stop)"}
    kill = ["STOP + STOP_GAP NET < -100 EUR", "NET < V2_control or DD_B > V2_control", "any arm containing Factor P",
            "any arm containing Factor G that rejects a B1 (PISTAB_B1_LEADLAG) candidate (G is a B2 stop-geometry gate only)",
            "variant gain explained by a single leg (ex-best-leg NET <= control) or by slot reallocation (exclusive-entry NET > same-opportunity delta)", "ex-FX4 NET below control ex-FX4",
            "any protection mismatch / OWNER_SPEC change", "any unknown family leg"]
    return {
        "preregistration": EXP_ED60_PREREGISTRATION, "multipleComparisons": {"m": EXP_ED60_M, "method": "Bonferroni", "twoSidedQuantiles": list(EXP_ED60_Q)},
        "overfittingVsGeneralisation": "Dev window declared EXPOSED (OWNER_SPEC L12/37/107/119); premises below are diagnostic and are evaluated BEFORE any arm; generalisation is measured separately (P7 segments now, unexposed window only when OWNER authorises); no additional qualification condition",
        "baseControl": "ED60_V2_control (V2). Factor P FALSIFIED (51944007725: -10.18 EUR in 2025-01..09) and EXCLUDED from every arm. "
                       "Factor G: stop mechanism confirmed but economic edge NOT demonstrated (51944007725 V4G +54.1454213039 vs V2 +43.7713788285; "
                       "it also blocked ~61% of B1 ETHUSD, the +10.37 EUR is largely path-dependent slot reallocation and 2025-01..09 hangs on one "
                       "EURJPY Feb leg +12.73). ED60_V4G is a DIAGNOSTIC arm only: its G off -> G on pair decomposition on the same opportunity id "
                       "separates same-opportunity quality from slot reallocation. No variant is built on V4G.",
        "gFactorDiagnostic": _ed60_g_diagnostic(pairs),
        "gates": gates, "killSwitches": kill,
        "hypotheses": {
            "H_ED60_A_breakEvenGeometry": {
                "mechanism": "Track A arms break-even only at 1.0*D0 while D0 is clipped up to 250 bps; MFE in [0.5*D0, 1*D0) is unprotected and is given back (31/84)",
                "arm": "break-even trigger at the existing rule-4 progress literal 0.5*D0 (no new number); stop never relaxed; partial rule unchanged",
                "premise": ">= 50% of the MFE>=20bps->NET<=0 positions have MFE/D0 in [0.5,1)", "premiseStatus": ha_premise},
            "H_ED60_B_adaptiveMemory": {
                "mechanism": "activity collapse = REJECT_NO_NET_EDGE growth caused by adaptive memory (XIX-A trust, edge calibrator shrink, stop-tail EWMA), not by the 2 SOFT_DEMOTED",
                "arm": "remove ONLY the dominant memory channel from the edge test (sizing, soft-demote, breaker, caps, DD, HARD21, FloorGuard, stop unchanged)",
                "premise": "matured shadow of memory-caused NO_NET_EDGE candidates: Bonferroni 98.33% CI lower > 0 (else memory is protective and the collapse is edge decay)",
                "premiseStatus": hb_premise},
            "H_ED60_C_c1Crowding": {
                "mechanism": "C1 ON adds exclusive entries and larger size that lose in 2025-01..09 while same-volume quality is unchanged",
                "arm": "C1 ON for admission with volume capped at the C1 OFF two-tier caps (min of both existing caps; strictly more restrictive)",
                "premise": "2025-01..09: C1-ON-exclusive NET < 0 AND C1 ON sizing effect (native - common volume) < 0",
                "premiseStatus": hc_premise},
        },
    }


def _ed60_g_diagnostic(pairs: dict[str, Any]) -> dict[str, Any]:
    """G off (V2) -> G on (V4G) on the SAME opportunity id: same-opportunity delta vs slot reallocation (exclusive entries),
    per segment, plus the arms' final reasons for the lost / gained entries (G rejects appear as the V4G final reason)."""
    p = pairs.get("ED60_V2_control__ED60_V4G") or {}
    seg = p.get("bySegment") or {}
    out = {}
    for s, a in seg.items():
        same = a.get("commonNetOnNative", 0.0) - a.get("commonNetOffNative", 0.0)
        realloc = a.get("exclusiveOnNet", 0.0) - a.get("exclusiveOffNet", 0.0)
        out[s] = {"sameOpportunityDeltaEur": same, "slotReallocationDeltaEur": realloc,
                  "lostEntriesByV4GFinalReason": a.get("exclusiveOffOnArmFinalReason", {}),
                  "gainedEntriesByV2FinalReason": a.get("exclusiveOnOffArmFinalReason", {}),
                  "edgeAttribution": "SAME_OPPORTUNITY" if same > abs(realloc) else "SLOT_REALLOCATION_OR_MIXED"}
    return {"pair": "ED60_V2_control -> ED60_V4G", "bySegment": out}


def exp_ed60_forensic_reading(stage: Path, out: Path, summaries: dict[str, Any], owner_spec_path: Path | None = None) -> dict[str, Any]:
    """ED60 forensic reading (scope DEV_WAVE2EVAL_ONLY). Fail-closed on missing / non-neutral telemetry, hook faults, scope or parity
    claim, protection change, factor leak, window after the Dev end, OOS rows, unreconciled telemetry, broken ID chain, unknown family."""
    ids = [a["arm_id"] for a in EXP_ED60_ARMS]
    owner_spec_changed = _ab_owner_spec_changed(owner_spec_path)
    for arm in EXP_ED60_ARMS:
        aid, s = arm["arm_id"], summaries[arm["arm_id"]]
        t, ab = s.get("expEd60Forensic"), s.get("expAb")
        if not isinstance(t, dict) or not isinstance(ab, dict) or t.get("decisionNeutral") is not True:
            raise SystemExit("MXM_EXP_ED60_TELEMETRY_MISSING:" + aid)
        if t.get("scope") != EXP_AB_SCOPE or t.get("replayCloudParityClaimed") is not False or ab.get("replayCloudParityClaimed") is not False:
            raise SystemExit("MXM_EXP_ED60_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:" + aid)
        if int(t.get("hookFaults") or 0) != 0:
            raise SystemExit("MXM_EXP_ED60_HOOK_FAULT:" + aid)
        if ab.get("pistaA") is not True or ab.get("pistaB") is not True or ab.get("pistaATimeStopMode", "Standard") != arm["tsm"]:
            raise SystemExit("MXM_EXP_ED60_FLAG_NOT_ISOLATED:" + aid)
        c1 = s.get("expC1ConstraintCleanup")
        if bool(isinstance(c1, dict) and c1.get("enabled") is True) is not arm["c1"]:
            raise SystemExit("MXM_EXP_ED60_EXPC1_FLAG_NOT_ISOLATED:" + aid)
        v3, v4 = ab.get("v3") or {}, ab.get("v4") or {}
        if v3.get("factorA_classFamilyHorizonPooling") or v3.get("factorB_b2MultiHorizon") or v4.get("factorP_adapterPersistPostCooldown") \
                or bool(v4.get("factorG_rejectVolCapClippedEntries")) is not bool(arm.get("v4g")) or "remediationR1" in s or "remediationD2" in s or "expS1" in s:
            raise SystemExit("MXM_EXP_ED60_FOREIGN_FLAG_LEAK:" + aid)
        if owner_spec_changed or any(ab.get(k) is not False for k in ("riskLimitsChanged", "softDemotedRelaxed", "xixaBreakerRelaxed")) \
                or (ab.get("protectionMismatches") or []) != []:
            raise SystemExit("MXM_EXP_ED60_PROTECTION_CHANGED:" + aid)
        prm = {k: float(x) for k, x in (ab.get("pistaAParameters") or {}).items() if k in EXP_AB_PISTA_A_PREREGISTERED}
        if prm != EXP_AB_PISTA_A_PREREGISTERED or not _v3_pista_b_params_ok(ab, False):
            raise SystemExit("MXM_EXP_ED60_PARAMETERS_NOT_PREREGISTERED:" + aid)
        for we in (t.get("windowEndUtcMs"), ab.get("windowEndUtcMs")):
            if we is None or int(we) > OOS_BOUNDARY_MS:
                raise SystemExit("MXM_EXP_ED60_WINDOW_AFTER_DEV_END:" + aid)
    oos_rows = 0
    for aid in ids:
        guard = oos_boundary_guard(_rows(stage / aid / "exp_q1_opportunities.csv"), _rows(stage / aid / "cycles.csv"))
        if guard["offending"]:
            raise OosRowSeen(guard)
        oos_rows += sum(int(guard.get(k, 0) or 0) for k in ("decisionsAfterBoundary", "decisionsEqualBoundaryRejectedNonH1", "exitsAfterBoundary",
                                                            "entriesEqualBoundary", "entriesAfterBoundary", "unparsableRows"))
    if oos_rows != 0:
        raise SystemExit("MXM_EXP_ED60_OOS_ROWS_SEEN")
    repro = {}
    for arm in EXP_ED60_ARMS:
        if arm["reference"] is None:
            continue
        run, ref = arm["reference"]
        got = float(summaries[arm["arm_id"]]["netEur"])
        repro[arm["arm_id"]] = {"referenceRun": run, "referenceNetEur": ref, "netEur": got, "toleranceEur": EXP_ED60_REPRO_TOL_EUR,
                                "reproduced": abs(got - ref) <= EXP_ED60_REPRO_TOL_EUR}
    evals = {aid: json.loads((out / "arms" / aid / "wave2_custody_evaluation.json").read_text()) for aid in ids}
    econ = {aid: _econ(e) for aid, e in evals.items()}
    arms = {aid: _ed60_arm(stage, aid, summaries[aid]) for aid in ids}
    pairs = {"%s__%s" % p: _ed60_pair(stage, *p) for p in EXP_ED60_PAIRS}
    if not all(p["reconciliation"]["reconciled"] for p in pairs.values()):
        raise SystemExit("MXM_EXP_ED60_PAIR_UNRECONCILED")
    valid = all(r["reproduced"] for r in repro.values())
    return {
        "schema": "mxm.ed60.forensic-reading.v1", "optIn": "--exp-ed60-forensic", "scope": EXP_AB_SCOPE, "replayCloudParityClaimed": False,
        "window": DEV_WINDOW, "universe": list(ROSTER_17), "oos_rows_seen": 0, "decisionNeutral": True,
        "arms": {a["arm_id"]: a["role"] for a in EXP_ED60_ARMS}, "reproduction": repro, "forensicValid": valid,
        "econ": econ, "phenomena": arms, "p5_pairDecomposition": pairs,
        "preregisteredHypotheses": _ed60_hypotheses(arms, pairs),
        "authority": "Mxm.Core native Wave2Eval (no Python portfolio simulator); Python only joins private ledgers by ID and aggregates",
        "verdict_epistemic": "UNDEMONSTRATED",
    }


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--window", required=True)
    ap.add_argument("--work", required=True)
    ap.add_argument("--output-dir", required=True)
    ap.add_argument("--run-native", action="store_true", required=True)
    ap.add_argument("--next-dev-arms", action="store_true", default=False,
                   help="opt-in: also run the next Dev arms N0..N3 (control 25, real roster 17, HK50 info, HK50+PLTR info)")
    ap.add_argument("--r1-pair", action="store_true", default=False,
                    help="opt-in (PR #1283): paired Dev measurement N1 (roster 17) vs N1 + R1 complete-cycle calibration feed")
    ap.add_argument("--r1-pair-d2", action="store_true", default=False,
                    help="opt-in (PR #1283, requires --r1-pair): add the third arm N1 + R1 + D2 realizable rejected-candidate feed")
    ap.add_argument("--exp-s1-passive", action="store_true", default=False,
                    help="opt-in (EXP-S1): add the passive realizable attribution arms S1_N1_control and S1_N1_passive_attribution")
    ap.add_argument("--exp-ab-c1-combined", action="store_true", default=False,
                    help="opt-in (EXP-AB+C1, scope DEV_WAVE2EVAL_ONLY): run the 4 combined arms N1_control, B_pistaA_C1off, B_pistaA_C1on, B_legacyExit_C1on on roster 17 (no U25) with the preregistered gates; exclusive with --exp-ab-2x2")
    ap.add_argument("--exp-ab-c1-v1v2", action="store_true", default=False,
                    help="opt-in (EXP-AB+C1 V1/V2, scope DEV_WAVE2EVAL_ONLY): run the 4 arms N1_control, B_pistaA_C1on, V1_noTimeStop, V2_timeStopAdverseOnly on roster 17 (no U25) with the preregistered gates; exclusive with --exp-ab-2x2 and --exp-ab-c1-combined")
    ap.add_argument("--exp-ab-c1-v3", action="store_true", default=False,
                    help="opt-in (EXP-AB+C1 V3, scope DEV_WAVE2EVAL_ONLY): run the 2x2 arms V2_control, V3A (class x family x horizon pooling), V3B (B2 H {8,12,24}), V3AB on roster 17 (no U25) with the preregistered gates; exclusive with --exp-ab-2x2, --exp-ab-c1-combined, --exp-ab-c1-v1v2 and --exp-universe-supplement-dev")
    ap.add_argument("--exp-ab-c1-v4", action="store_true", default=False,
                    help="opt-in (EXP-AB+C1 V4, scope DEV_WAVE2EVAL_ONLY): run the 2x2 arms V2_control, V4P (persistent-evidence cooldown probe), V4G (reject stop-geometry clamped Track B entries), V4PG on roster 17 (no U25, B2 H24 only) with the preregistered gates; exclusive with --exp-ab-2x2, --exp-ab-c1-combined, --exp-ab-c1-v1v2, --exp-ab-c1-v3 and --exp-universe-supplement-dev")
    ap.add_argument("--exp-ed60-forensic", action="store_true", default=False,
                    help="opt-in (ED60 forensic causal telemetry, scope DEV_WAVE2EVAL_ONLY): run the 5 decision-neutral forensic arms ED60_V2_control, ED60_V2_C1off, ED60_B_C1on, ED60_B_C1off, ED60_V4G (Factor P excluded) on roster 17 (no U25, B2 H24 only) with P0 reproduction, the 8 OWNER phenomena and the preregistered Ed. 60 hypotheses; exclusive with every prior EXP-AB / EXP-UX opt-in")
    ap.add_argument("--exp-ab-2x2", action="store_true", default=False,
                    help="opt-in (EXP-AB, scope DEV_WAVE2EVAL_ONLY): add the PURE 2x2 factorial arms N1_control, N1_pistaA, B_legacyExit, B_pistaA (all on roster 17) with preregistered gates, plus the separate universe-attribution arm U25_B_pistaA (compared only with B_pistaA)")
    ap.add_argument("--exp-universe-supplement-dev", action="store_true", default=False,
                    help="opt-in (EXP-UX, scope DEV_WAVE2EVAL_ONLY, requires --exp-ab-c1-v1v2): accept validated additional Dev supplements after the 3 preregistered supplemental run ids and add the separate extended-universe arm UX_V2_C1on")
    ap.add_argument("--exp-ab-c1-v5", action="store_true", default=False,
                    help="opt-in (EXP-AB+C1 V5, scope DEV_WAVE2EVAL_ONLY, requires --exp-universe-supplement-dev and --exp-ab-c1-v1v2): run the 2x2 arms V5U (class map completion), V5R (remainder break-even), V5UR on the assembled Dev universe with UX_V2_C1on as control (P0 = 51958373101), Holm m=3 and the preregistered gates; exclusive with --exp-ab-2x2, --exp-ab-c1-combined, --exp-ab-c1-v3, --exp-ab-c1-v4 and --exp-ed60-forensic")
    ap.add_argument("--exp-ab-c1-v6", action="store_true", default=False,
                    help="opt-in (EXP-AB+C1 V6, scope DEV_WAVE2EVAL_ONLY, requires --exp-universe-supplement-dev and --exp-ab-c1-v1v2): run the reference arm V5U and the arms V6Q (hard class demotion), V6P (headroom reservation), V6QP and the informational V6Q0 on the assembled Dev universe with UX_V2_C1on as control (P0 = 51993046785), Holm m=3 and the preregistered gates; exclusive with --exp-ab-2x2, --exp-ab-c1-combined, --exp-ab-c1-v3, --exp-ab-c1-v4, --exp-ed60-forensic and --exp-ab-c1-v5")
    a = ap.parse_args(argv)
    rep = run_native_arms(Path(a.work), Path(a.output_dir), a.window, next_dev_arms=a.next_dev_arms, r1_pair=a.r1_pair,
                          r1_pair_d2=a.r1_pair_d2, exp_s1_passive=a.exp_s1_passive, exp_ab_2x2=a.exp_ab_2x2,
                          exp_ab_c1_combined=a.exp_ab_c1_combined, exp_ab_c1_v1v2=a.exp_ab_c1_v1v2,
                          exp_universe_supplement_dev=a.exp_universe_supplement_dev, exp_ab_c1_v3=a.exp_ab_c1_v3,
                          exp_ab_c1_v4=a.exp_ab_c1_v4, exp_ed60_forensic=a.exp_ed60_forensic, exp_ab_c1_v5=a.exp_ab_c1_v5,
                          exp_ab_c1_v6=a.exp_ab_c1_v6)
    print(json.dumps({"experiment": rep["experiment"], "verdict_epistemic": rep["verdict_epistemic"],
                      "oos_rows_seen": rep["oos_rows_seen"], "decisions": rep["decisions"]}, indent=1, default=str))
    return 0


if __name__ == "__main__":
    sys.exit(main())
