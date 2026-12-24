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
import random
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


def arm_metrics(ledgers: Path, native_summary: dict) -> dict[str, Any]:
    ops = _rows(ledgers / "exp_q1_opportunities.csv")
    cyc = _rows(ledgers / "cycles.csv")
    ex = _rows(ledgers / "exp_q1_executed.csv")
    if any(int(o["decision_ms"]) >= OOS_BOUNDARY_MS for o in ops) or any(int(c["exit_ms"]) >= OOS_BOUNDARY_MS for c in cyc):
        raise SystemExit("MXM_EXP_Q1_OOS_ROW_SEEN")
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


def run_native_arms(work: Path, out: Path, window: str = DEV_WINDOW) -> dict[str, Any]:
    assert_dev_window(window)
    work, out = work.resolve(), out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    stage = work / "exp-q1-arm-ledgers"
    stage.mkdir(mode=0o700, parents=True, exist_ok=True)
    exit_codes, summaries = {}, {}
    for idx, arm in enumerate(ARMS):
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
        if arm["residual"]:
            cmd.append("--exp-q1-residual-horizon-ablation")
        if idx > 0:
            cmd.append("--reuse-bars")
        rc = subprocess.run(cmd, check=False).returncode
        exit_codes[aid] = rc
        if rc not in (0, 3, 4):
            raise SystemExit("MXM_EXP_Q1_NATIVE_ARM_FAILED:%s:%d" % (aid, rc))
        rep = json.loads((arm_out / "wave2_custody_evaluation.json").read_text())
        roster = sorted(_find(rep, "roster") or [])
        if tuple(roster) != ROSTER_25:
            raise SystemExit("MXM_EXP_Q1_UNIVERSE_NOT_PREREGISTERED")
        if recorder and not (rep.get("expQ1") or {}).get("reconciled"):
            raise SystemExit("MXM_EXP_Q1_REGISTRY_NOT_RECONCILED:" + aid)
        dst = stage / aid
        if dst.exists():
            shutil.rmtree(dst)
        dst.mkdir(mode=0o700)
        for n in (PER_TRADE_FILES if recorder else BASE_PRIVATE_FILES):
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
    metrics = {a["arm_id"]: arm_metrics(stage / a["arm_id"], summaries[a["arm_id"]]) for a in ARMS if a.get("recorder", True)}
    public_agg = {a["arm_id"]: public_arm_aggregates(
        json.loads((out / "arms" / a["arm_id"] / "wave2_custody_evaluation.json").read_text()), summaries[a["arm_id"]])
        for a in ARMS if a.get("recorder", True)}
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
    # flatten every arm's per-trade files into private-ledgers so the workflow 'seal' step seals ALL of them
    led = work / "private-ledgers"
    led.mkdir(mode=0o700, parents=True, exist_ok=True)
    for a in ARMS:
        for n in (PER_TRADE_FILES if a.get("recorder", True) else BASE_PRIVATE_FILES):
            shutil.move(str(stage / a["arm_id"] / n), str(led / ("%s__%s" % (a["arm_id"], n))))
    shutil.rmtree(stage)
    (work / "eval-out.json").write_text(json.dumps({"out": str(out)}, indent=2) + "\n")
    leaked = sorted(p.relative_to(out).as_posix() for p in out.rglob("*") if p.is_file() and p.name.split("__")[-1] in PER_TRADE_FILES)
    if leaked:
        raise SystemExit("MXM_EXP_Q1_PER_TRADE_IN_PUBLIC_OUTPUT:" + ",".join(leaked[:5]))
    (out / "exp_q1_report.json").write_text(json.dumps(report, indent=1, default=str) + "\n")
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(x for x in out.rglob("*") if x.is_file() and x.name != "SHA256SUMS"):
            f.write("%s  ./%s\n" % (hashlib.sha256(p.read_bytes()).hexdigest(), p.relative_to(out).as_posix()))
    return report


def _find(d, key):
    if isinstance(d, dict):
        if key in d:
            return d[key]
        for v in d.values():
            r = _find(v, key)
            if r is not None:
                return r
    return None


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--window", required=True)
    ap.add_argument("--work", required=True)
    ap.add_argument("--output-dir", required=True)
    ap.add_argument("--run-native", action="store_true", required=True)
    a = ap.parse_args(argv)
    rep = run_native_arms(Path(a.work), Path(a.output_dir), a.window)
    print(json.dumps({"experiment": rep["experiment"], "verdict_epistemic": rep["verdict_epistemic"],
                      "oos_rows_seen": rep["oos_rows_seen"], "decisions": rep["decisions"]}, indent=1, default=str))
    return 0


if __name__ == "__main__":
    sys.exit(main())
