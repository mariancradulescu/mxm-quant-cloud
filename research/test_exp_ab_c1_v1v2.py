"""EXP-AB+C1 V1/V2 time-stop ablation (rule 4): workflow opt-in default OFF, 4 clean arms on roster 17, fail-closed guards,
preregistered gates P0..P8, kill-switch STOP+STOP_GAP < -100 EUR, passive family/horizon telemetry reconciliation,
MINOR-2 (P3 8/12 vs 9/12 boundary on the combined and V1/V2 readings) and MINOR-3 (default: false on every opt-in input).

SYNTHETIC only (fake native evaluator) plus native Wave2Eval on synthetic ticks. No Dev/OOS market data, no sealed files,
no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ab_c1_v1v2 -v
"""
from __future__ import annotations

import filecmp
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_exp_ab_2x2_workflow as AB  # noqa: E402
from research import test_exp_ab_c1_combined as C1  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

IDS = ("N1_control", "B_pistaA_C1on", "V1_noTimeStop", "V2_timeStopAdverseOnly")
MONTHS = C1.MONTHS
WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_AB_C1_V1V2_BASELINE_REF", "ee1c6cec283131aa307cbc475a5e4890e099336e")


def _ledger(led: Path, aid: str, npos_override=None, stop_net=None):
    led.mkdir(parents=True, exist_ok=True)
    spec = {
        "N1_control": (0.9609, 4, 72), "B_pistaA_C1on": (41.0240620806, 5, 144),
        "V1_noTimeStop": (45.0, 9, 150), "V2_timeStopAdverseOnly": (43.0, 9, 146)}[aid]
    total, npos, n = spec
    if npos_override is not None:
        npos = npos_override
    rows = []
    syms = ("ETHUSD", "AMD.US", "EURUSD", "US500")
    reasons = ("STOP", "HORIZON", "PISTAA_NO_PROGRESS_TIME_STOP", "STOP_GAP")
    per = total / n
    for i in range(n):
        m = MONTHS[i % 12]
        ex = C1._ms(int(m[:4]), int(m[5:]), 15)
        sign = 1 if (i % 12) < npos else -1
        net = per * sign * (1.0 + 0.01 * (i % 3))
        rows.append({"id": "P%d" % (i // 2), "symbol": syms[i % 4], "horizon": 8 if syms[i % 4] == "ETHUSD" and i % 3 == 0 else 24,
                     "exit_reason": reasons[i % 4], "gross_mid_eur": net + 0.05,
                     "spread_cost_eur": 0.03, "commission_eur": 0.01, "slippage_eur": 0.01, "swap_eur": 0.0, "net_eur": net,
                     "entry_ms": ex - 7_200_000, "exit_ms": ex})
    drift = total - sum(r["net_eur"] for r in rows)
    rows[0]["net_eur"] += drift
    rows[0]["gross_mid_eur"] += drift
    if stop_net is not None:
        cur = sum(r["net_eur"] for r in rows if r["exit_reason"] in ("STOP", "STOP_GAP"))
        idx_stop = next(i for i, r in enumerate(rows) if r["exit_reason"] == "STOP")
        idx_other = next(i for i, r in enumerate(rows) if r["exit_reason"] == "HORIZON")
        delta = stop_net - cur
        rows[idx_stop]["net_eur"] += delta
        rows[idx_stop]["gross_mid_eur"] += delta
        rows[idx_other]["net_eur"] -= delta
        rows[idx_other]["gross_mid_eur"] -= delta
    DP._write_csv(led / "cycles.csv", DP.CYC_H.split(",") if isinstance(DP.CYC_H, str) else list(DP.CYC_H), rows)
    opps = [{"opp_key": "k%d" % i, "path": "H1", "decision_ms": r["entry_ms"], "symbol": r["symbol"], "position_id": "",
             "final_reason": "REJECT_NO_NET_EDGE" if i % 2 else "REJECT_GRANULARITY_FRONTIER"} for i, r in enumerate(rows)]
    DP._write_csv(led / "exp_q1_opportunities.csv", DP.OPP_H.split(",") if isinstance(DP.OPP_H, str) else DP.OPP_H, opps)
    DP._write_csv(led / "exp_q1_executed.csv", ["position_id", "opp_key", "net_eur"], [])
    (led / "equity_daily.csv").write_text("date,equity_eur\n2024-10-27,300\n")
    (led / "terms.normalized.json").write_text("{}\n")
    (led / "exp_q1_manifest.json").write_text(json.dumps({"schema": "mxm.expq1.passive_attribution.v1"}))
    return rows


def _fh_rows(rows):
    agg = {}
    for r in rows:
        fam = "PISTAB_B1_LEADLAG" if int(r["horizon"]) == 8 else "PISTAB_B2_VOLREGIME"
        k = (r["symbol"], Q._c1_month(r["exit_ms"]), r["exit_reason"], fam, int(r["horizon"]))
        a = agg.setdefault(k, {"legs": 0, "gross": 0.0, "net": 0.0})
        a["legs"] += 1
        a["gross"] += r["gross_mid_eur"]
        a["net"] += r["net_eur"]
    return [{"symbol": k[0], "month": k[1], "exitReason": k[2], "family": k[3], "horizonBars": k[4], "legs": a["legs"],
             "positions": a["legs"], "grossMidEur_BRUT": a["gross"], "spreadCostEur": 0.0, "commissionEur": 0.0, "slippageEur": 0.0,
             "swapEur": 0.0, "costsSpreadCommissionSlippageEur": 0.0, "netEur_NET": a["net"]} for k, a in sorted(agg.items())]


class VFake(AB.ABFake):
    def __init__(self, work, **kw):
        self.vkw = kw
        super().__init__(work)

    def __call__(self, cmd, check=False):
        out = Path(cmd[cmd.index("--out") + 1])
        aid = out.name
        if aid not in IDS or "--exp-ab-c1-v1v2-passive-telemetry" not in cmd:
            return super().__call__(cmd, check)
        self.calls.append(cmd)
        kw = self.vkw
        rows = _ledger(self.work / "private-ledgers", aid, kw.get("npos", {}).get(aid), kw.get("stop_net", {}).get(aid))
        arm = next(a for a in Q.EXP_AB_C1_V1V2_ARMS if a["arm_id"] == aid)
        t = AB._telemetry(arm["pistaA"], arm["pistaB"], 100.0)
        t["combinedPassiveTelemetry"] = True
        t["v1v2PassiveTelemetry"] = True
        t["symbolMonthExitReason"] = {"schema": "mxm.expab-c1.symbol-month-exit-reason.v1", "decisionNeutral": True,
                                      "monthBasis": "EXIT_MONTH_UTC", "rows": C1._telemetry_rows(rows)}
        t["symbolMonthExitReasonFamilyHorizon"] = {"schema": "x", "decisionNeutral": True, "rows": _fh_rows(rows)}
        mode = cmd[cmd.index("--exp-ab-pista-a-time-stop-mode") + 1] if "--exp-ab-pista-a-time-stop-mode" in cmd else "Standard"
        t["pistaATimeStopMode"] = mode
        if kw.get("mode_leak") and aid == "B_pistaA_C1on":
            t["pistaATimeStopMode"] = "Disabled"
        if kw.get("parity") is not None and aid == "V1_noTimeStop":
            t["replayCloudParityClaimed"] = kw["parity"]
        if kw.get("tamper") and aid == "V2_timeStopAdverseOnly":
            t["symbolMonthExitReasonFamilyHorizon"]["rows"][0]["netEur_NET"] += 1.0
        ns = {"decisionDigestSha256": "d" * 64, "expAb": t}
        if "--exp-c1-causal-constraint-cleanup" in cmd:
            ns["expC1ConstraintCleanup"] = {"enabled": True}
        out.mkdir(parents=True, exist_ok=True)
        (out / "native_summary.json").write_text(json.dumps(ns))
        net = sum(r["net_eur"] for r in rows)
        gross = sum(r["gross_mid_eur"] for r in rows)
        months = {}
        for r in rows:
            m = Q._c1_month(r["exit_ms"])
            months[m] = months.get(m, 0.0) + r["net_eur"]
        dd = {"N1_control": 0.0759828354216, "B_pistaA_C1on": 0.0890097789, "V1_noTimeStop": 0.09, "V2_timeStopAdverseOnly": 0.085}[aid]
        per = {}
        for r in rows:
            p = per.setdefault(r["symbol"], {"cycles": 0, "grossMidEur": 0.0, "spreadCostEur": 0.0, "commissionEur": 0.0,
                                             "slippageEur": 0.0, "swapEur": 0.0, "netEur": 0.0})
            p["cycles"] += 1
            for k, c in (("grossMidEur", "gross_mid_eur"), ("spreadCostEur", "spread_cost_eur"), ("commissionEur", "commission_eur"),
                         ("slippageEur", "slippage_eur"), ("swapEur", "swap_eur"), ("netEur", "net_eur")):
                p[k] += r[c]
        (out / "wave2_custody_evaluation.json").write_text(json.dumps({
            "status": "EVALUATED", "provenance": {"prepare": {"roster": list(Q.ROSTER_25)}},
            "aggregation": {"symbols": list(Q.ROSTER_17)}, "expQ1": {"reconciled": True},
            "pnl": {"grossMidEur": str(gross), "spreadCostEur": "1", "commissionEur": "0", "slippageEur": "0", "swapEur": "0", "netEur": repr(net)},
            "monthly": {m: {"cycles": 1, "netEur": repr(v)} for m, v in months.items()},
            "drawdown": {"maxContinuousDrawdownFraction": dd, "breachEventsAtOrAbove30Pct": 0,
                         "dualCertification": {"ddCertifiedBelow30Pct": True, "ddExactSimultaneousMax": str(dd - 0.0001)}},
            "consistency": {"positiveMonths": sum(1 for v in months.values() if v > 0), "inactiveMonths": 0},
            "hard21": {"eligibleWeeks": 47, "weeksWithAtLeast21ClosedCycles": 0, "medianClosedCyclesPerEligibleWeek": 1,
                       "maxClosedCyclesPerEligibleWeek": 12, "all_eligible_weeks_ge_21": False},
            "floorGuard": {"events": 1 if aid != "N1_control" else 0},
            "cycles": {"closed": len({r["id"] for r in rows}) if aid != "B_pistaA_C1on" else 144},
            "perSymbol": per}))
        return mock.Mock(returncode=0)


class V1V2Arms(unittest.TestCase):
    def run_arms(self, fake_kw=None, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = VFake(work, **(fake_kw or {}))
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake

    def test_default_off_unchanged(self):
        rep, fake = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("expAbC1V1V2", rep)
        self.assertFalse(any("--exp-ab-c1-v1v2-passive-telemetry" in c or "--exp-ab-pista-a-time-stop-mode" in c for c in fake.calls))

    def test_four_clean_arms_modes_and_p0(self):
        rep, fake = self.run_arms(exp_ab_c1_v1v2=True)
        self.assertEqual(len(fake.calls), 10)
        calls = {Path(c[c.index("--out") + 1]).name: c for c in fake.calls[6:]}
        self.assertEqual(sorted(calls), sorted(IDS))
        self.assertNotIn("U25_B_pistaA", calls)
        flags = {a: ("--exp-ab-pista-a" in c, "--exp-ab-pista-b" in c, "--exp-c1-causal-constraint-cleanup" in c,
                     "--exp-ab-c1-v1v2-passive-telemetry" in c, "--exp-q1-roster-17" in c,
                     c[c.index("--exp-ab-pista-a-time-stop-mode") + 1] if "--exp-ab-pista-a-time-stop-mode" in c else "Standard")
                 for a, c in calls.items()}
        self.assertEqual(flags, {"N1_control": (False, False, False, True, True, "Standard"),
                                 "B_pistaA_C1on": (True, True, True, True, True, "Standard"),
                                 "V1_noTimeStop": (True, True, True, True, True, "Disabled"),
                                 "V2_timeStopAdverseOnly": (True, True, True, True, True, "AdverseOnly")})
        r = rep["expAbC1V1V2"]
        self.assertEqual(r["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(r["replayCloudParityClaimed"], False)
        self.assertEqual(r["oos_rows_seen"], 0)
        self.assertTrue(r["reproduction"]["P0_reproductionPassed"], json.dumps(r["reproduction"]))
        self.assertEqual(r["reproduction"]["B_pistaA_C1on"]["reference"]["netEur"], 41.0240620806)
        for aid in IDS:
            self.assertTrue(r["passiveTelemetryReconciliation"][aid]["reconciled"], aid)
            self.assertTrue(r["familyHorizonReconciliation"][aid]["reconciled"], aid)
        for v in ("V1_noTimeStop", "V2_timeStopAdverseOnly"):
            self.assertTrue(r["gates"][v]["P3_recurrence"]["positiveMonthsAtLeast9of12"])
            self.assertFalse(r["killSwitch"][v]["variantRejected_stopPlusStopGapBelowMinus100Eur"])

    def test_exclusive(self):
        for kw in ({"exp_ab_2x2": True}, {"exp_ab_c1_combined": True}):
            with self.subTest(kw=kw), self.assertRaises(SystemExit) as cm:
                self.run_arms(exp_ab_c1_v1v2=True, **kw)
            self.assertIn("MXM_EXP_AB_C1_V1V2_EXCLUDES_EXP_AB_2X2_AND_COMBINED", str(cm.exception))

    def test_mode_leak_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"mode_leak": True}, exp_ab_c1_v1v2=True)
        self.assertIn("MXM_EXP_AB_C1_V1V2_TIME_STOP_MODE_NOT_ISOLATED:B_pistaA_C1on", str(cm.exception))

    def test_parity_claim_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"parity": True}, exp_ab_c1_v1v2=True)
        self.assertIn("MXM_EXP_AB_C1_V1V2_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:V1_noTimeStop", str(cm.exception))

    def test_tampered_family_horizon_telemetry_fails_closed(self):
        with self.assertRaises(SystemExit) as cm:
            self.run_arms(fake_kw={"tamper": True}, exp_ab_c1_v1v2=True)
        self.assertIn("MXM_EXP_AB_C1_V1V2_PASSIVE_TELEMETRY_NOT_RECONCILED:V2_timeStopAdverseOnly", str(cm.exception))

    def test_kill_switch_stop_plus_stop_gap_below_minus_100(self):
        rep, _ = self.run_arms(fake_kw={"stop_net": {"V1_noTimeStop": -100.01, "V2_timeStopAdverseOnly": -100.0}}, exp_ab_c1_v1v2=True)
        r = rep["expAbC1V1V2"]
        self.assertAlmostEqual(r["econ"]["V1_noTimeStop"]["stopPlusStopGapNetEur"], -100.01, places=6)
        self.assertTrue(r["killSwitch"]["V1_noTimeStop"]["variantRejected_stopPlusStopGapBelowMinus100Eur"])
        self.assertFalse(r["gates"]["V1_noTimeStop"]["P6_robustness"]["stopPlusStopGapAtLeastMinus100Eur"])
        self.assertAlmostEqual(r["econ"]["V2_timeStopAdverseOnly"]["stopPlusStopGapNetEur"], -100.0, places=6)
        self.assertFalse(r["killSwitch"]["V2_timeStopAdverseOnly"]["variantRejected_stopPlusStopGapBelowMinus100Eur"])
        self.assertTrue(r["gates"]["V2_timeStopAdverseOnly"]["P6_robustness"]["stopPlusStopGapAtLeastMinus100Eur"])

    def test_minor2_p3_boundary_8_fail_9_pass_v1v2(self):
        for npos, expect in ((8, False), (9, True)):
            rep, _ = self.run_arms(fake_kw={"npos": {"V1_noTimeStop": npos}}, exp_ab_c1_v1v2=True)
            g = rep["expAbC1V1V2"]["gates"]["V1_noTimeStop"]["P3_recurrence"]
            with self.subTest(positiveMonths=npos):
                self.assertEqual(g["positiveMonths"], npos)
                self.assertIs(g["positiveMonthsAtLeast9of12"], expect)


class Minor2CombinedBoundary(unittest.TestCase):
    def test_minor2_p3_boundary_8_fail_9_pass_combined_reading(self):
        for npos, expect in ((8, False), (9, True), (10, True)):
            td = tempfile.mkdtemp()
            self.addCleanup(shutil.rmtree, td, True)
            work = Path(td) / "work"
            work.mkdir()
            fake = C1.C1Fake(work)
            orig = fake.__call__

            def wrapped(cmd, check=False, npos=npos, orig=orig):
                r = orig(cmd, check)
                out = Path(cmd[cmd.index("--out") + 1])
                if out.name == "B_pistaA_C1on":
                    ev = json.loads((out / "wave2_custody_evaluation.json").read_text())
                    ev["monthly"] = {m: {"cycles": 1, "netEur": repr(0.5 if i < npos else -0.5)} for i, m in enumerate(MONTHS)}
                    (out / "wave2_custody_evaluation.json").write_text(json.dumps(ev))
                return r
            with mock.patch.object(Q.subprocess, "run", wrapped):
                rep = Q.run_native_arms(work, Path(td) / "out", exp_ab_c1_combined=True)
            g = rep["expAbC1Combined"]["gates"]["P3_recurrence"]
            with self.subTest(positiveMonths=npos):
                self.assertEqual(g["positiveMonths"], npos)
                self.assertIs(g["positiveMonthsAtLeast9of12"], expect)


class Minor3WorkflowDefaults(unittest.TestCase):
    def test_minor3_every_opt_in_boolean_input_defaults_false(self):
        text = WF.read_text()
        block = text.split("\n    inputs:\n", 1)[1].split("\npermissions:", 1)[0]
        inputs = {}
        cur = None
        for line in block.splitlines():
            m = re.match(r"^      ([a-z0-9_]+):\s*$", line)
            if m:
                cur = m.group(1)
                inputs[cur] = {}
            elif cur and re.match(r"^        [a-z]+:", line):
                k, v = line.strip().split(":", 1)
                inputs[cur][k] = v.strip()
        booleans = {k: v for k, v in inputs.items() if v.get("type") == "boolean"}
        for name in ("exp_q1_next_dev_arms", "remediation_r1_pair", "remediation_r1_pair_d2", "exp_s1_passive_attribution",
                     "exp_ab_2x2", "exp_ab_c1_combined", "exp_ab_c1_v1v2"):
            self.assertIn(name, booleans)
        for name, v in booleans.items():
            with self.subTest(input=name):
                self.assertEqual(v.get("default"), "false", name)

    def plan(self, over):
        return DP._plan(over)

    def test_default_plan_byte_identical(self):
        outs = []
        for over in ({}, {"IN_EXP_AB_C1_V1V2": "false"}, {"IN_EXP_AB_C1_V1V2": ""}):
            p, o = self.plan(over)
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append(o.split("plan=", 1)[1])
        self.assertEqual(outs[0], outs[1])
        self.assertEqual(outs[0], outs[2])
        self.assertNotIn("expAbC1V1V2", json.loads(outs[0].strip()))

    def test_opt_in_and_rejections(self):
        p, o = self.plan({"IN_EXP_AB_C1_V1V2": "true"})
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertIs(json.loads(o.split("plan=", 1)[1].strip())["expAbC1V1V2"], True)
        for over, code in (({"IN_EXP_AB_C1_V1V2": "true", "IN_WINDOW": "annual_2025_2026"}, "MXM_RESEARCH_EXP_AB_C1_V1V2_DEV_ONLY"),
                           ({"IN_EXP_AB_C1_V1V2": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"}, "MXM_RESEARCH_EXP_AB_C1_V1V2_DEV_ONLY"),
                           ({"IN_EXP_AB_C1_V1V2": "yes"}, "MXM_RESEARCH_EXP_AB_C1_V1V2_INVALID"),
                           ({"IN_EXP_AB_C1_V1V2": "true", "IN_EXP_AB_2X2": "true"}, "MXM_RESEARCH_EXP_AB_C1_V1V2_EXCLUDES_EXP_AB_2X2_AND_COMBINED"),
                           ({"IN_EXP_AB_C1_V1V2": "true", "IN_EXP_AB_C1_COMBINED": "true"}, "MXM_RESEARCH_EXP_AB_C1_V1V2_EXCLUDES_EXP_AB_2X2_AND_COMBINED")):
            with self.subTest(over=over):
                p, _ = self.plan(over)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr + p.stdout)

    def test_workflow_wiring(self):
        t = WF.read_text()
        self.assertIn("      exp_ab_c1_v1v2:\n", t)
        self.assertIn('+ (["--exp-ab-c1-v1v2"] if plan.get("expAbC1V1V2") is True else [])', t)


from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, NATIVE_FILES, DAYS  # noqa: E402

VTEL = "expAbC1V1V2PassiveTelemetry"
# passive expAb sections keyed by entry family (the only ones the ED60 D3 UNKNOWN-family fix may change; decisions never change)
ED60_D3_FAMILY_KEYED = frozenset({"symbolMonthExitReasonFamilyHorizon", "entrySessionBucket", "b2ConfirmationAtEntry", "volCapRejectedTelemetry"})


# numeric fields that IDENTIFY a row (grouping keys), never summed
_D3_ID_FIELDS = frozenset({"horizonBars", "horizon", "horizonHours", "direction", "hour", "entryHourUtc"})


def _d3_num(v, k=None):
    return isinstance(v, (int, float)) and not isinstance(v, bool) and k not in _D3_ID_FIELDS


def _d3_rows_by_key(rows, drop_family):
    """Group row dicts by every non-numeric field (family dropped when drop_family) and sum every numeric field."""
    out = {}
    for r in rows:
        key = json.dumps({k: v for k, v in r.items() if not _d3_num(v, k) and not (drop_family and k == "family")}, sort_keys=True)
        acc = out.setdefault(key, {})
        for k, v in r.items():
            if _d3_num(v, k):
                acc[k] = acc.get(k, 0.0) + float(v)
    return out


def ed60_d3_assert_relabel_only(tc, base, head, label, path="$"):
    """Audit MINOR-1 (PR #1294): head may differ from base ONLY by relabelling baseline family == "UNKNOWN" rows to a real
    family. Scalars / strings / non-row structure: exactly equal. Row lists: (i) every non-family field and every numeric
    aggregate equal after dropping the family key (catches session-bucket relabels, swap / NET drifts, lost or added legs);
    (ii) rows with a known family in base keep their identity: per full key (family included) head >= base on positive-only
    counters (legs / positions) and the head contains no UNKNOWN; (iii) head families are a subset of base known families plus
    the families that replaced the UNKNOWN rows (the totals moved out of UNKNOWN equal the totals moved into the known keys)."""
    if isinstance(base, dict):
        tc.assertEqual(sorted(base), sorted(head), (label, path))
        for k in base:
            ed60_d3_assert_relabel_only(tc, base[k], head[k], label, path + "." + k)
        return
    if isinstance(base, list) and base and all(isinstance(r, dict) and "family" in r for r in base):
        tc.assertTrue(isinstance(head, list) and all(isinstance(r, dict) and "family" in r for r in head), (label, path))
        tc.assertFalse(any(r["family"] in ("UNKNOWN", "") for r in head), (label, path, "head UNKNOWN"))
        a, b = _d3_rows_by_key(base, True), _d3_rows_by_key(head, True)
        tc.assertEqual(sorted(a), sorted(b), (label, path, "row keys without family"))
        for k in a:
            tc.assertEqual(sorted(a[k]), sorted(b[k]), (label, path, k))
            for f in a[k]:
                tc.assertAlmostEqual(a[k][f], b[k][f], places=9, msg=(label, path, k, f))
        fa = _d3_rows_by_key([r for r in base if r["family"] != "UNKNOWN"], False)
        fb = _d3_rows_by_key(head, False)
        unk = _d3_rows_by_key([r for r in base if r["family"] == "UNKNOWN"], True)
        moved = {}
        for k, acc in fb.items():
            prev = fa.get(k, {})
            for f in ("legs", "positions"):
                if f in acc:
                    tc.assertGreaterEqual(acc[f] + 1e-9, prev.get(f, 0.0), (label, path, k, f))
            nk = json.dumps({x: y for x, y in json.loads(k).items() if x != "family"}, sort_keys=True)
            m = moved.setdefault(nk, {})
            for f, v in acc.items():
                m[f] = m.get(f, 0.0) + v - prev.get(f, 0.0)
        for k in fa:
            tc.assertIn(k, fb, (label, path, "known-family row disappeared", k))
        for nk, m in moved.items():
            for f, v in m.items():
                tc.assertAlmostEqual(v, unk.get(nk, {}).get(f, 0.0), places=9, msg=(label, path, "moved != UNKNOWN", nk, f))
        return
    if isinstance(base, list):
        tc.assertEqual(len(base), len(head), (label, path))
        for i, (x, y) in enumerate(zip(base, head)):
            ed60_d3_assert_relabel_only(tc, x, y, label, "%s[%d]" % (path, i))
        return
    tc.assertEqual(json.dumps(base, sort_keys=True), json.dumps(head, sort_keys=True), (label, path))


class Ed60D3RelabelUnit(unittest.TestCase):
    """Audit MINOR-1 mutants M29 (session bucket relabel) and M30 (swap drift) must be KILLED by the relabel-only comparison."""
    BASE = {"schema": "s", "rows": [
        {"symbol": "ETHUSD", "family": "UNKNOWN", "bucket": "UTC00-04", "legs": 1, "swapEur": 0.0, "netEur_NET": -0.88},
        {"symbol": "ETHUSD", "family": "PISTAB_B1_LEADLAG", "bucket": "UTC00-04", "legs": 2, "swapEur": 0.1, "netEur_NET": 1.0},
        {"symbol": "EURUSD", "family": "PISTAB_B2_VOLREGIME", "bucket": "UTC08-12", "legs": 1, "swapEur": -0.2, "netEur_NET": 0.5}]}

    def head(self):
        h = json.loads(json.dumps(self.BASE))
        h["rows"] = [dict(h["rows"][1], legs=3, netEur_NET=0.12), h["rows"][2]]
        return h

    def test_pure_relabel_accepted(self):
        ed60_d3_assert_relabel_only(self, self.BASE, self.head(), "ok")

    def test_mutants_killed(self):
        m29 = self.head()
        m29["rows"][1]["bucket"] = "UTC04-08"
        m30 = self.head()
        m30["rows"][1]["swapEur"] += 0.001
        m_unknown = self.head()
        m_unknown["rows"].append(dict(self.BASE["rows"][0], legs=0, netEur_NET=0.0))
        m_struct = self.head()
        m_struct["schema"] = "t"
        for name, m in (("M29", m29), ("M30", m30), ("UNKNOWN_KEPT", m_unknown), ("STRUCT", m_struct)):
            with self.subTest(name=name), self.assertRaises(AssertionError):
                ed60_d3_assert_relabel_only(self, self.BASE, m, name)


class NativeByteIdentity(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expabv-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-head")
        tree = cls.tmp / "main-tree"
        tree.mkdir()
        blob = subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF, "src", "research/wave2eval",
                               "Directory.Build.props", "Directory.Build.targets", "global.json"], capture_output=True, check=True).stdout
        with tarfile.open(fileobj=io.BytesIO(blob)) as tf:
            tf.extractall(tree, filter="data")
        cls.base_dll = _build(tree / "research" / "wave2eval", cls.tmp / "bin-main")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def run_native(self, dll, mode, name, flags):
        out = self.tmp / ("out-%s-%s" % (mode, name))
        cfg = self.tmp / ("cfg-%s-%s.json" % (mode, name))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY,
                "dataLabel": "SYNTHETIC_TEST", "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF", "termsPurpose": "SENSITIVITY", "allowCapturedTermsForSensitivity": True, "signalEngineMode": mode}
        body.update(flags)
        cfg.write_text(json.dumps(body))
        p = subprocess.run([_dotnet(), str(dll), "--h1", str(self.h1), "--m5", str(self.m5), "--terms", str(self.terms),
                            "--config", str(cfg), "--out", str(out)], capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "log": p.stdout[-1500:] + p.stderr[-1500:]}

    def assert_same(self, a, b, label, strip=()):
        """Decision outputs identical: cycles.csv and equity_daily.csv byte-identical; native_summary.json identical
        (decisionDigestSha256 included) after removing only the passive telemetry keys listed in strip."""
        self.assertEqual(a["rc"], 0, a["log"])
        self.assertEqual(b["rc"], 0, b["log"])
        for f in ("cycles.csv", "equity_daily.csv"):
            self.assertTrue(filecmp.cmp(a["out"] / f, b["out"] / f, shallow=False), (label, f))
        if not strip:
            self.assertTrue(filecmp.cmp(a["out"] / "native_summary.json", b["out"] / "native_summary.json", shallow=False), (label, "native_summary.json"))
        ja = json.loads((a["out"] / "native_summary.json").read_text())
        jb = json.loads((b["out"] / "native_summary.json").read_text())
        for j in (ja, jb):
            for k in strip:
                if isinstance(j.get("expAb"), dict):
                    j["expAb"].pop(k, None)
        self.assertEqual(Q._find(ja, "decisionDigestSha256"), Q._find(jb, "decisionDigestSha256"), label)
        self.assertEqual(json.dumps(ja, sort_keys=True), json.dumps(jb, sort_keys=True), label)

    def assert_same_modulo_d3(self, a, b, label):
        """ED60 D3 fix (UNKNOWN family root cause): decisions byte-identical (cycles.csv, equity_daily.csv, decisionDigestSha256);
        native_summary.json identical EXCEPT, only when the baseline carries an UNKNOWN family leg, inside the passive family-keyed
        expAb sections (ED60_D3_FAMILY_KEYED). The head summary must never carry an UNKNOWN family."""
        self.assertEqual(a["rc"], 0, a["log"])
        self.assertEqual(b["rc"], 0, b["log"])
        for f in ("cycles.csv", "equity_daily.csv"):
            self.assertTrue(filecmp.cmp(a["out"] / f, b["out"] / f, shallow=False), (label, f))
        ja = json.loads((a["out"] / "native_summary.json").read_text())
        jb = json.loads((b["out"] / "native_summary.json").read_text())
        self.assertEqual(Q._find(ja, "decisionDigestSha256"), Q._find(jb, "decisionDigestSha256"), label)
        self.assertNotIn('"UNKNOWN"', json.dumps(jb.get("expAb", {})), label)
        if '"UNKNOWN"' not in json.dumps(ja.get("expAb", {})):
            self.assertEqual(json.dumps(ja, sort_keys=True), json.dumps(jb, sort_keys=True), label)
            return
        diff = sorted({k for k in set(ja.get("expAb", {})) | set(jb.get("expAb", {}))
                       if json.dumps(ja["expAb"].get(k), sort_keys=True) != json.dumps(jb["expAb"].get(k), sort_keys=True)})
        print("ED60_D3_DIFF", label, diff)
        self.assertTrue(set(diff) <= ED60_D3_FAMILY_KEYED, (label, diff))
        # audit MINOR-1: the family-keyed sections are COMPARED modulo the UNKNOWN -> entry-family relabel, never dropped
        for k in diff:
            ed60_d3_assert_relabel_only(self, ja["expAb"][k], jb["expAb"][k], (label, k))
        for j in (ja, jb):
            for k in diff:
                j["expAb"].pop(k, None)
        self.assertEqual(json.dumps(ja, sort_keys=True), json.dumps(jb, sort_keys=True), label)

    def test_default_off_byte_identical_to_main_ee1c6cec(self):
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "base", {})
            for name, flags in (("absent", {}), ("false", {VTEL: False, "expAbPistaATimeStopMode": "Standard",
                                                       "expAbC1CombinedPassiveTelemetry": False})):
                r = self.run_native(self.dll, mode, name, flags)
                self.assert_same(base, r, (mode, name))
                self.assertNotIn("expAb", json.loads((r["out"] / "native_summary.json").read_text()))

    def test_standard_mode_pista_a_identical_to_main_ee1c6cec(self):
        flags = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
                 "expAbC1CombinedPassiveTelemetry": True}
        for mode in MODES:
            base = self.run_native(self.base_dll, mode, "baseA", flags)
            r = self.run_native(self.dll, mode, "stdA", dict(flags, expAbPistaATimeStopMode="Standard"))
            self.assertEqual(json.loads((r["out"] / "native_summary.json").read_text())["expAb"]["pistaATimeStopMode"], "Standard")
            self.assert_same(base, r, (mode, "standard"), strip=("pistaATimeStopMode",))

    def test_v1v2_passive_telemetry_decision_neutral(self):
        for mode in MODES:
            for tsm in ("Standard", "Disabled", "AdverseOnly"):
                base_flags = {"expAbPistaAAsymmetricExit": True, "expAbPistaBSignalEngine": True, "expC1CausalConstraintCleanup": True,
                              "expAbC1CombinedPassiveTelemetry": True, "expAbPistaATimeStopMode": tsm}
                off = self.run_native(self.dll, mode, "off-" + tsm, base_flags)
                on = self.run_native(self.dll, mode, "on-" + tsm, dict(base_flags, **{VTEL: True}))
                self.assert_same(off, on, (mode, tsm), strip=("v1v2PassiveTelemetry", "symbolMonthExitReasonFamilyHorizon",
                                                             "rule4TimeStopState", "floorGuardContext"))
                a = json.loads((off["out"] / "native_summary.json").read_text())
                b = json.loads((on["out"] / "native_summary.json").read_text())
                self.assertEqual(Q._find(a, "decisionDigestSha256"), Q._find(b, "decisionDigestSha256"))
                tb = b["expAb"]
                self.assertIs(tb["v1v2PassiveTelemetry"], True)
                fh = tb["symbolMonthExitReasonFamilyHorizon"]
                self.assertIs(fh["decisionNeutral"], True)
                self.assertAlmostEqual(sum(r["netEur_NET"] for r in fh["rows"]),
                                       sum(r["netEur_NET"] for r in tb["symbolMonthExitReason"]["rows"]), places=6)
                self.assertEqual(sum(r["legs"] for r in fh["rows"]), sum(r["legs"] for r in tb["symbolMonthExitReason"]["rows"]))
                self.assertIn("rule4TimeStopState", tb)
                self.assertIn("floorGuardContext", tb)
                print("EXPABV_NATIVE", mode, tsm, "fhRows", len(fh["rows"]), "rule4", tb["rule4TimeStopState"]["predicateTrueEvaluations"],
                      "fg", len(tb["floorGuardContext"]["events"]))

    def test_invalid_mode_fails_closed(self):
        r = self.run_native(self.dll, MODES[0], "badmode", {"expAbPistaAAsymmetricExit": True, "expAbPistaATimeStopMode": "Off"})
        self.assertNotEqual(r["rc"], 0)
        self.assertIn("INPUT_EXP_AB_TIME_STOP_MODE_INVALID", r["log"])


if __name__ == "__main__":
    unittest.main()
