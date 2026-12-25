"""EXP-UX Dev universe supplement (opt-in, default OFF, scope DEV_WAVE2EVAL_ONLY): workflow input default false, plan
validation (preregistered prefix + additional Dev supplements, Dev-only), staged supplement validation fail-closed,
extended-universe arm UX_V2_C1on attribution vs roster17 V2_timeStopAdverseOnly / B_pistaA_C1on, and strict OFF identity
with main 07e7d73c.

SYNTHETIC only (fake native evaluator) plus orchestrator runs on synthetic ledgers. No Dev/OOS market data, no sealed
files, no GitHub, no network, no dispatch. Economic status UNDEMONSTRATED.
    python3 -m unittest research.test_exp_ux_universe_supplement -v
"""
from __future__ import annotations

import io
import json
import os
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
from research import test_exp_ab_c1_combined as C1  # noqa: E402
from research import test_exp_ab_c1_v1v2 as V  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

WF = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
BASE_REF = os.environ.get("MXM_EXP_UX_BASELINE_REF", "07e7d73cbb645cda9318dcdd21c593ab2417703e")
PRE = ["50680886349", "50712703160", "50712722422"]
PRE_SYMS = {"50680886349": ["HK50", "JPN225-F", "AMD.US", "NatGas"], "50712703160": ["AMZN.US", "GOOGL.US", "INTC.US", "JPM.US"],
            "50712722422": ["NVDA.US", "PLTR.US", "USDHKD", "XOM.US"]}
BASE13 = ["AAPL.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F", "SpotBrent", "SpotCrude", "US500", "USDJPY",
          "XAGUSD", "XAUUSD"]
NEW = {"51803373440": ["AUDUSD", "NZDJPY", "NZDUSD", "USDCAD"], "51803493962": ["AUS200", "GER40", "NAS100", "UK100", "US30"]}
EXTENDED = sorted(list(Q.ROSTER_25) + [s for v in NEW.values() for s in v])


def _stage(work: Path, extra=None, mutate=None):
    extra = NEW if extra is None else extra
    plain = work / "plain"
    runs = []
    base = list(BASE13)
    allsupp = []
    for rid, syms in list(PRE_SYMS.items()) + list(extra.items()):
        rd = plain / "supplemental" / ("run-" + rid)
        rd.mkdir(parents=True, exist_ok=True)
        (rd / "collection-status.json").write_text(json.dumps({"complete": True}))
        (rd / "contract_specs.json").write_text(json.dumps({"termsStatus": "TERMS_CAPTURED", "termsComplete": True}))
        runs.append({"runId": rid, "relDir": "supplemental/run-" + rid, "symbols": list(syms), "chunkCount": 13,
                     "windowUtc": ["2024-10-01T00:00:00Z", "2025-10-01T00:00:00Z"]})
        allsupp += list(syms)
    sm = {"schema": "mxm.wave2.supplemental-dev-manifest.v1", "window": ["2024-10-01T00:00:00Z", "2025-10-01T00:00:00Z"],
          "baseSymbols": base, "supplementalSymbols": sorted(allsupp), "assembledRoster": sorted(base + allsupp),
          "oosRowsSeen": 0, "runs": runs}
    if mutate:
        mutate(sm, plain)
    plain.mkdir(parents=True, exist_ok=True)
    (plain / "supplemental-manifest.json").write_text(json.dumps(sm))
    return sm


def _fix_roster(out: Path, roster):
    p = out / "wave2_custody_evaluation.json"
    if p.is_file():
        j = json.loads(p.read_text())
        if isinstance(j.get("provenance"), dict) and "prepare" in j["provenance"]:
            j["provenance"]["prepare"]["roster"] = list(roster)
            p.write_text(json.dumps(j))


class UXFake(V.VFake):
    """V1/V2 fake evaluator extended with the UX arm and an assembled roster that may exceed ROSTER_25."""

    def __init__(self, work, roster=None, ux_kw=None, **kw):
        self.ux_kw = ux_kw or {}
        super().__init__(work, **kw)
        self.roster = list(roster or Q.ROSTER_25)  # after super(): the base fake sets self.roster = ROSTER_25

    def __call__(self, cmd, check=False):
        out = Path(cmd[cmd.index("--out") + 1])
        aid = out.name
        if aid != "UX_V2_C1on":
            r = super().__call__(cmd, check)
            _fix_roster(out, self.roster)
            return r
        self.calls.append(cmd)
        rows = V._ledger(self.work / "private-ledgers", "V2_timeStopAdverseOnly")
        extra_syms = [s for s in self.roster if s not in Q.ROSTER_25]
        for i, s in enumerate(extra_syms):
            ex = C1._ms(2024 if i % 2 == 0 else 2025, 11 if i % 2 == 0 else 3, 10)
            rows.append({"id": "UX%d" % i, "symbol": s, "horizon": 24, "exit_reason": "HORIZON", "gross_mid_eur": 1.05,
                         "spread_cost_eur": 0.03, "commission_eur": 0.01, "slippage_eur": 0.01, "swap_eur": 0.0, "net_eur": 1.0,
                         "entry_ms": ex - 7_200_000, "exit_ms": ex})
        led = self.work / "private-ledgers"
        DP._write_csv(led / "cycles.csv", DP.CYC_H.split(",") if isinstance(DP.CYC_H, str) else list(DP.CYC_H), rows)
        t = V.AB._telemetry(True, True, 100.0)
        t["combinedPassiveTelemetry"] = True
        t["v1v2PassiveTelemetry"] = True
        t["symbolMonthExitReason"] = {"schema": "mxm.expab-c1.symbol-month-exit-reason.v1", "decisionNeutral": True,
                                      "monthBasis": "EXIT_MONTH_UTC", "rows": C1._telemetry_rows(rows)}
        t["symbolMonthExitReasonFamilyHorizon"] = {"schema": "x", "decisionNeutral": True, "rows": V._fh_rows(rows)}
        t["pistaATimeStopMode"] = cmd[cmd.index("--exp-ab-pista-a-time-stop-mode") + 1] if "--exp-ab-pista-a-time-stop-mode" in cmd else "Standard"
        t["dynamicMonetaryRoles"] = {"perSymbol": {s: {"finalRole": "TRADABLE" if i % 2 == 0 else "INFORMATIONAL_ONLY"}
                                                   for i, s in enumerate(sorted(self.roster))}}
        if self.ux_kw.get("parity") is not None:
            t["replayCloudParityClaimed"] = self.ux_kw["parity"]
        ns = {"decisionDigestSha256": "d" * 64, "expAb": t, "expC1ConstraintCleanup": {"enabled": True}}
        out.mkdir(parents=True, exist_ok=True)
        (out / "native_summary.json").write_text(json.dumps(ns))
        net = sum(r["net_eur"] for r in rows)
        gross = sum(r["gross_mid_eur"] for r in rows)
        months = {}
        per = {}
        for r in rows:
            m = Q._c1_month(r["exit_ms"])
            months[m] = months.get(m, 0.0) + r["net_eur"]
            p = per.setdefault(r["symbol"], {"cycles": 0, "wins": 0, "grossMidEur": 0.0, "spreadCostEur": 0.0, "commissionEur": 0.0,
                                             "slippageEur": 0.0, "swapEur": 0.0, "netEur": 0.0})
            p["cycles"] += 1
            p["wins"] += 1 if r["net_eur"] > 0 else 0
            for k, c in (("grossMidEur", "gross_mid_eur"), ("spreadCostEur", "spread_cost_eur"), ("commissionEur", "commission_eur"),
                         ("slippageEur", "slippage_eur"), ("swapEur", "swap_eur"), ("netEur", "net_eur")):
                p[k] += r[c]
        for p in per.values():
            p["winRate"] = p["wins"] / p["cycles"]
        evaluated = list(self.roster)
        if self.ux_kw.get("evaluated") is not None:
            evaluated = self.ux_kw["evaluated"]
        (out / "wave2_custody_evaluation.json").write_text(json.dumps({
            "status": "EVALUATED", "provenance": {"prepare": {"roster": list(self.roster)}},
            "aggregation": {"symbols": evaluated}, "expQ1": {"reconciled": True},
            "pnl": {"grossMidEur": str(gross), "spreadCostEur": "1", "commissionEur": "0", "slippageEur": "0", "swapEur": "0", "netEur": repr(net)},
            "monthly": {m: {"cycles": 1, "netEur": repr(v)} for m, v in months.items()},
            "drawdown": {"maxContinuousDrawdownFraction": 0.08, "breachEventsAtOrAbove30Pct": 0,
                         "dualCertification": {"ddCertifiedBelow30Pct": True, "ddExactSimultaneousMax": "0.0799"}},
            "consistency": {"positiveMonths": sum(1 for v in months.values() if v > 0), "inactiveMonths": 0},
            "hard21": {"eligibleWeeks": 47, "weeksWithAtLeast21ClosedCycles": 0, "medianClosedCyclesPerEligibleWeek": 2,
                       "maxClosedCyclesPerEligibleWeek": 14, "all_eligible_weeks_ge_21": False},
            "floorGuard": {"events": 1},
            "cycles": {"closed": len({r["id"] for r in rows})},
            "perSymbol": per}))
        return mock.Mock(returncode=0)


def _run(stage=True, roster=None, fake_kw=None, **kw):
    td = tempfile.mkdtemp()
    work = Path(td) / "work"
    work.mkdir()
    if stage:
        _stage(work)
    fake = UXFake(work, roster=roster if roster is not None else (EXTENDED if stage else None), **(fake_kw or {}))
    try:
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        err = None
    except SystemExit as e:
        rep, err = None, str(e.code)
    return rep, fake, err, td


class WorkflowPlan(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_workflow_default_false(self):
        t = WF.read_text()
        block = t.split("\n      exp_universe_supplement_dev:\n", 1)
        self.assertEqual(len(block), 2)
        body = block[1].split("\npermissions:", 1)[0]
        self.assertIn("type: boolean", body)
        self.assertIn("default: false", body)
        self.assertIn("IN_EXP_UNIVERSE_SUPPLEMENT_DEV: ${{ inputs.exp_universe_supplement_dev }}", t)
        self.assertIn('+ (["--exp-universe-supplement-dev"] if plan.get("expUniverseSupplementDev") is True else [])', t)

    def test_default_plan_identical_for_absent_false_empty(self):
        outs = []
        for over in ({}, {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "false"}, {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": ""}):
            p, o = self.plan(over)
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append(o.split("plan=", 1)[1])
        self.assertEqual(outs[0], outs[1])
        self.assertEqual(outs[0], outs[2])
        self.assertNotIn("expUniverseSupplementDev", outs[0])

    def test_off_keeps_preregistered_universe_gate(self):
        for supp in ("", PRE[0], ",".join(PRE + ["51803373440"]), ",".join(reversed(PRE))):
            for flag in ({}, {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "false"}):
                p, _ = self.plan(dict({"IN_SUPP_RUN_IDS": supp}, **flag))
                self.assertNotEqual(p.returncode, 0, supp)
                self.assertIn("MXM_RESEARCH_EXP_Q1_UNIVERSE_NOT_PREREGISTERED", p.stderr + p.stdout)

    def test_on_accepts_prefix_plus_additional(self):
        p, o = self.plan({"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true", "IN_EXP_AB_C1_V1V2": "true",
                          "IN_SUPP_RUN_IDS": ",".join(PRE + list(NEW))})
        self.assertEqual(p.returncode, 0, p.stderr)
        plan = json.loads(o.split("plan=", 1)[1].strip())
        self.assertIs(plan["expUniverseSupplementDev"], True)
        self.assertIs(plan["expAbC1V1V2"], True)
        self.assertEqual(plan["supplementalDevCollectionRunIds"], PRE + list(NEW))

    def test_on_rejections(self):
        ok = ",".join(PRE + ["51803373440"])
        cases = (
            ({"IN_SUPP_RUN_IDS": ",".join(PRE)}, "MXM_RESEARCH_EXP_UX_UNIVERSE_SUPPLEMENT_PREFIX_REQUIRED"),
            ({"IN_SUPP_RUN_IDS": ""}, "MXM_RESEARCH_EXP_UX_UNIVERSE_SUPPLEMENT_PREFIX_REQUIRED"),
            ({"IN_SUPP_RUN_IDS": ",".join(["51803373440"] + PRE)}, "MXM_RESEARCH_EXP_UX_UNIVERSE_SUPPLEMENT_PREFIX_REQUIRED"),
            ({"IN_SUPP_RUN_IDS": ",".join(PRE + [PRE[0]])}, "MXM_RESEARCH_SUPPLEMENTAL_DEV_RUN_IDS_DUPLICATE"),
            ({"IN_SUPP_RUN_IDS": ok, "IN_WINDOW": "oos_2025_2026_present"}, "DEV_ONLY"),
            ({"IN_SUPP_RUN_IDS": ok, "IN_PROFILE": "wave2_custody_eval"}, "DEV_ONLY"),
            ({"IN_SUPP_RUN_IDS": ok, "IN_EXP_AB_C1_V1V2": "false"}, "MXM_RESEARCH_EXP_UX_UNIVERSE_SUPPLEMENT_REQUIRES_EXP_AB_C1_V1V2"),
            ({"IN_SUPP_RUN_IDS": ok, "IN_EXP_S1_PASSIVE_ATTRIBUTION": "true"}, "MXM_RESEARCH_EXP_UX_UNIVERSE_SUPPLEMENT_EXCLUDES_OTHER_OPT_INS"),
        )
        for over, code in cases:
            base = {"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "true", "IN_EXP_AB_C1_V1V2": "true"}
            base.update(over)
            with self.subTest(over=over):
                p, _ = self.plan(base)
                self.assertNotEqual(p.returncode, 0)
                self.assertIn(code, p.stderr + p.stdout)
        p, _ = self.plan({"IN_EXP_UNIVERSE_SUPPLEMENT_DEV": "yes"})
        self.assertIn("MXM_RESEARCH_EXP_UX_UNIVERSE_SUPPLEMENT_INVALID", p.stderr + p.stdout)


class StagedValidation(unittest.TestCase):
    def check(self, mutate=None):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td)
        _stage(work, mutate=mutate)
        return Q._exp_ux_validate_staged_universe(work)

    def test_valid(self):
        ux = self.check()
        self.assertEqual(ux["assembledRoster"], EXTENDED)
        self.assertEqual(ux["additionalSupplementalRunIds"], list(NEW))
        self.assertEqual(ux["additionalSymbols"], sorted(s for v in NEW.values() for s in v))

    def test_fail_closed(self):
        cases = {
            "oos": lambda sm, plain: sm.update(oosRowsSeen=1),
            "window": lambda sm, plain: sm.update(window=["2025-10-01T00:00:00Z", "2026-10-01T00:00:00Z"]),
            "run_window": lambda sm, plain: sm["runs"][-1].update(windowUtc=["2025-10-01T00:00:00Z", "2026-01-01T00:00:00Z"]),
            "prefix": lambda sm, plain: sm["runs"].reverse(),
            "no_additional": lambda sm, plain: sm["runs"].__delitem__(slice(3, None)),
            "overlap": lambda sm, plain: sm["runs"][-1]["symbols"].append("EURUSD"),
            "overlap_between_new": lambda sm, plain: sm["runs"][-1]["symbols"].append("NZDUSD"),
            "incomplete": lambda sm, plain: (plain / "supplemental" / "run-51803373440" / "collection-status.json").write_text('{"complete": false}'),
            "complete_missing": lambda sm, plain: (plain / "supplemental" / "run-51803373440" / "collection-status.json").unlink(),
            "terms": lambda sm, plain: (plain / "supplemental" / "run-51803493962" / "contract_specs.json").write_text('{"termsStatus": "TERMS_PARTIAL"}'),
            "terms_missing": lambda sm, plain: (plain / "supplemental" / "run-51803493962" / "contract_specs.json").unlink(),
            "roster_extra_undeclared": lambda sm, plain: sm["assembledRoster"].append("ZZZUSD"),
            "base": lambda sm, plain: sm["baseSymbols"].append("NZDUSD"),
        }
        for name, m in cases.items():
            with self.subTest(case=name):
                with self.assertRaises(SystemExit) as cm:
                    self.check(m)
                self.assertTrue(str(cm.exception.code).startswith("MXM_EXP_UX_"), cm.exception.code)

    def test_manifest_missing(self):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        with self.assertRaises(SystemExit) as cm:
            Q._exp_ux_validate_staged_universe(Path(td))
        self.assertEqual(cm.exception.code, "MXM_EXP_UX_SUPPLEMENTAL_MANIFEST_MISSING")


class Orchestrator(unittest.TestCase):
    def test_requires_v1v2_and_dev_window(self):
        rep, fake, err, td = _run(exp_universe_supplement_dev=True)
        shutil.rmtree(td)
        self.assertEqual(err, "MXM_EXP_UX_UNIVERSE_SUPPLEMENT_REQUIRES_EXP_AB_C1_V1V2")
        rep, fake, err, td = _run(exp_universe_supplement_dev=True, exp_ab_c1_v1v2=True, window="oos_2025_2026_present")
        shutil.rmtree(td)
        self.assertEqual(err, "MXM_EXP_Q1_DEV_ONLY_VIOLATION")

    def test_off_rejects_extended_roster(self):
        rep, fake, err, td = _run(exp_ab_c1_v1v2=True)
        shutil.rmtree(td)
        self.assertEqual(err, "MXM_EXP_Q1_UNIVERSE_NOT_PREREGISTERED")
        self.assertFalse(any("--exp-ux-restrict-roster-25" in c for c in fake.calls))

    def test_on_missing_manifest_fails_closed(self):
        rep, fake, err, td = _run(stage=False, roster=EXTENDED, exp_ab_c1_v1v2=True, exp_universe_supplement_dev=True)
        shutil.rmtree(td)
        self.assertEqual(err, "MXM_EXP_UX_SUPPLEMENTAL_MANIFEST_MISSING")

    def test_on_extended_arm_reading(self):
        rep, fake, err, td = _run(exp_ab_c1_v1v2=True, exp_universe_supplement_dev=True)
        self.addCleanup(shutil.rmtree, td, True)
        self.assertIsNone(err)
        ux = rep["expUxUniverseSupplement"]
        self.assertEqual(ux["scope"], "DEV_WAVE2EVAL_ONLY")
        self.assertIs(ux["replayCloudParityClaimed"], False)
        self.assertEqual(ux["oos_rows_seen"], 0)
        self.assertEqual(ux["universe"]["assembledRoster"], EXTENDED)
        self.assertIn("expAbC1V1V2", rep)
        calls = {Path(c[c.index("--out") + 1]).name: c for c in fake.calls}
        self.assertIn("UX_V2_C1on", calls)
        ux_cmd = calls["UX_V2_C1on"]
        for flag in ("--exp-ab-pista-a", "--exp-ab-pista-b", "--exp-c1-causal-constraint-cleanup", "--exp-ab-c1-v1v2-passive-telemetry"):
            self.assertIn(flag, ux_cmd)
        self.assertEqual(ux_cmd[ux_cmd.index("--exp-ab-pista-a-time-stop-mode") + 1], "AdverseOnly")
        self.assertNotIn("--exp-q1-roster-17", ux_cmd)
        self.assertNotIn("--exp-ux-restrict-roster-25", ux_cmd)
        for aid in ("N1_control", "B_pistaA_C1on", "V1_noTimeStop", "V2_timeStopAdverseOnly"):
            self.assertIn("--exp-q1-roster-17", calls[aid])
            self.assertNotIn("--exp-ux-restrict-roster-25", calls[aid])
        for aid in ("A_c1_macro", "C_control_25", "C0_recorder_off", "Bp_info_new8_hk50", "Cp_info_new8", "D_residual_horizon"):
            self.assertIn("--exp-ux-restrict-roster-25", calls[aid])
        d = ux["attributionDelta"]
        self.assertEqual(set(d), {"UX_V2_C1on_minus_V2_timeStopAdverseOnly", "UX_V2_C1on_minus_B_pistaA_C1on"})
        self.assertAlmostEqual(d["UX_V2_C1on_minus_V2_timeStopAdverseOnly"]["netEur_NET"],
                               ux["econ"]["UX_V2_C1on"]["netEur_NET"] - ux["econ"]["V2_timeStopAdverseOnly"]["netEur_NET"])
        ps = ux["perSymbolDynamicMonetaryRoleNetWinRateCycles"]["UX_V2_C1on"]["perSymbol"]
        self.assertTrue(set(EXTENDED) <= set(ps))
        for s in NEW["51803373440"]:
            self.assertTrue(ps[s]["additionalDevSupplement"])
            self.assertEqual(ps[s]["cycles"], 1)
            self.assertEqual(ps[s]["winRate"], 1.0)
            self.assertAlmostEqual(ps[s]["netEur_NET"], 1.0)
            self.assertIn(ps[s]["finalDynamicMonetaryRole"], ("TRADABLE", "INFORMATIONAL_ONLY"))
        g = ux["gates"]["UX_V2_C1on"]
        for k in ("P0_reproduction", "P1_economic", "P2_risk", "P3_recurrence", "P4_uncertainty", "P5_hard21_reported",
                  "P6_robustness", "P7_protections", "P8_oos", "allPreregisteredGatesPassed"):
            self.assertIn(k, g)
        self.assertIn("weeksWithAtLeast21ClosedCycles", g["P5_hard21_reported"])
        self.assertEqual(ux["verdict_epistemic"], "UNDEMONSTRATED")

    def test_on_ux_not_on_extended_universe_fails_closed(self):
        rep, fake, err, td = _run(fake_kw={"ux_kw": {"evaluated": sorted(Q.ROSTER_17)}}, exp_ab_c1_v1v2=True,
                                  exp_universe_supplement_dev=True)
        shutil.rmtree(td)
        self.assertEqual(err, "MXM_EXP_UX_EXTENDED_UNIVERSE_NOT_EVALUATED:UX_V2_C1on")

    def test_on_parity_claim_fails_closed(self):
        rep, fake, err, td = _run(fake_kw={"ux_kw": {"parity": True}}, exp_ab_c1_v1v2=True, exp_universe_supplement_dev=True)
        shutil.rmtree(td)
        self.assertEqual(err, "MXM_EXP_UX_SCOPE_NOT_DEV_WAVE2EVAL_ONLY:UX_V2_C1on")


class OffIdentityVsMain(unittest.TestCase):
    """Flag OFF: orchestrator public report and private ledgers byte-identical to main 07e7d73c (default and V1/V2 ON)."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expux-base-"))
        blob = subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF, "research", "docs"], capture_output=True, check=True).stdout
        with tarfile.open(fileobj=io.BytesIO(blob)) as tf:
            tf.extractall(cls.tmp, filter="data")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def _tree_run(self, tree: Path, v1v2: bool):
        td = Path(tempfile.mkdtemp())
        script = (
            "import json, sys\n"
            "from pathlib import Path\n"
            "from unittest import mock\n"
            "sys.path.insert(0, %r)\n"
            "from research import track_c_dev_exp_q1_attribution as Q\n"
            "from research import test_exp_ab_c1_v1v2 as V\n"
            "work = Path(%r); out = Path(%r)\n"
            "work.mkdir()\n"
            "fake = V.VFake(work)\n"
            "with mock.patch.object(Q.subprocess, 'run', fake):\n"
            "    Q.run_native_arms(work, out, exp_ab_c1_v1v2=%r)\n"
            "print(json.dumps(sorted(Path(c[c.index('--out') + 1]).name + ' ' + ' '.join(x for x in c[5:] if not x.startswith('/')) for c in fake.calls)))\n"
        ) % (str(tree), str(td / "work"), str(td / "out"), v1v2)
        p = subprocess.run([sys.executable, "-c", script], capture_output=True, text=True, cwd=str(tree))
        self.assertEqual(p.returncode, 0, p.stderr[-2000:])
        files = {q.relative_to(td).as_posix(): q.read_bytes().replace(str(td).encode(), b"<TMP>") for q in td.rglob("*") if q.is_file()}
        shutil.rmtree(td)
        return files, p.stdout

    def test_off_byte_identical_to_main(self):
        for v1v2 in (False, True):
            with self.subTest(v1v2=v1v2):
                a, ca = self._tree_run(self.tmp, v1v2)
                b, cb = self._tree_run(ROOT, v1v2)
                self.assertEqual(ca, cb)
                self.assertEqual(sorted(a), sorted(b))
                for k in a:
                    self.assertEqual(a[k], b[k], k)
                self.assertIn("out/exp_q1_report.json", a)

    def test_plan_off_identical_to_main(self):
        base_wf = subprocess.run(["git", "-C", str(ROOT), "show", BASE_REF + ":.github/workflows/mxm-custody-evaluation-and-research.yml"],
                                 capture_output=True, check=True, text=True).stdout

        def extract(text):
            lines = text.splitlines()
            start = next(i for i, l in enumerate(lines) if l.strip() == "python - <<'PY'")
            body = []
            for l in lines[start + 1:]:
                if l.strip() == "PY":
                    break
                body.append(l)
            ind = min(len(l) - len(l.lstrip()) for l in body if l.strip())
            return "\n".join(l[ind:] for l in body) + "\n"
        outs = []
        for text in (base_wf, WF.read_text()):
            td = Path(tempfile.mkdtemp())
            env = dict(os.environ, IN_PROFILE="track_c_dev_exp_q1_attribution", IN_ENGINE="clean_slate_mhtsr",
                       IN_WINDOW="annual_2024_2025", IN_RUN_IDS="", IN_OOS_END="", IN_STUDY_SCRIPT="",
                       IN_SUPP_RUN_IDS="50680886349,50712703160,50712722422", GITHUB_OUTPUT=str(td / "out"),
                       GITHUB_STEP_SUMMARY=str(td / "sum"))
            p = subprocess.run([sys.executable, "-c", extract(text)], capture_output=True, text=True, env=env, cwd=str(ROOT))
            self.assertEqual(p.returncode, 0, p.stderr)
            outs.append((p.stdout, (td / "out").read_text()))
            shutil.rmtree(td)
        self.assertEqual(outs[0], outs[1])


if __name__ == "__main__":
    unittest.main()
