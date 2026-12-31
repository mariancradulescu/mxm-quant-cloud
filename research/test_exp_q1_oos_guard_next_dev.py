"""EXP-Q1: OOS boundary guard aligned with EXP-C3 + opt-in next Dev arms (N0..N3).

SYNTHETIC data only (SYNTHETIC_NOT_BROKER_DATA / repo synthetic fixtures). No Dev/OOS market data, no sealed files,
no GitHub, no network. Economic status stays UNDEMONSTRATED.
    python3 -m unittest research.test_exp_q1_oos_guard_next_dev -v
"""
from __future__ import annotations

from datetime import datetime, timezone

import csv
import json
import os
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research import test_exp_q1_dev_profile as DP  # noqa: E402
from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import track_c_dev_exp_q1_attribution as Q  # noqa: E402

B = Q.OOS_BOUNDARY_MS
H1 = 3_600_000
OPP_H = DP.OPP_H
CYC_H = DP.CYC_H


def _w(p: Path, header, rows):
    with open(p, "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=header)
        w.writeheader()
        for r in rows:
            w.writerow({k: r.get(k, "") for k in header})


def make_ledgers(d: Path, opps, cycs):
    d.mkdir(parents=True, exist_ok=True)
    _w(d / "exp_q1_opportunities.csv", OPP_H, opps)
    _w(d / "cycles.csv", CYC_H, cycs)
    _w(d / "exp_q1_executed.csv", ["position_id", "opp_key", "net_eur"], [])


def opp(ms, path="H1"):
    return {"opp_key": "%d|ETHUSD|24|1|%s" % (ms, path), "path": path, "decision_ms": ms, "symbol": "ETHUSD", "position_id": "",
            "executed_net_bps": "", "shadow_matured": "0", "shadow_net_bps": ""}


def cyc(entry, exit_, reason="HORIZON"):
    return {"id": "P", "symbol": "ETHUSD", "net_eur": 1.0, "gross_mid_eur": 1.1, "swap_eur": 0.0,
            "entry_ms": entry, "exit_ms": exit_, "exit_reason": reason}


class GuardUnit(unittest.TestCase):
    def g(self, opps, cycs):
        return Q.oos_boundary_guard(opps, cycs)

    def test_h1_decision_equal_boundary_is_last_dev_h1_close_and_allowed(self):
        d = self.g([opp(B - H1), opp(B, "H1")], [cyc(B - 5 * H1, B - H1)])
        self.assertFalse(d["offending"])
        self.assertEqual(d["decisionsEqualBoundaryAcceptedH1Close"], 1)
        self.assertEqual(d["relation"], "NONE")

    def test_exit_equal_boundary_allowed_like_exp_c3(self):
        d = self.g([opp(B - H1)], [cyc(B - 30 * H1, B, "END_OF_WINDOW")])
        self.assertFalse(d["offending"])
        self.assertEqual(d["exitsEqualBoundaryAccepted"], 1)

    def test_decision_after_boundary_fails_closed(self):
        d = self.g([opp(B + 1)], [])
        self.assertTrue(d["offending"])
        self.assertEqual(d["relation"], "AFTER_BOUNDARY")
        d = self.g([opp(B + H1, "H1")], [])
        self.assertEqual(d["relation"], "AFTER_BOUNDARY")

    def test_exit_after_boundary_fails_closed(self):
        d = self.g([], [cyc(B - H1, B + 1)])
        self.assertTrue(d["offending"])
        self.assertEqual(d["relation"], "AFTER_BOUNDARY")

    def test_sub_decision_equal_boundary_accepted_as_last_dev_sub_hour_close(self):
        d = self.g([opp(B, "SUB")], [])
        self.assertFalse(d["offending"])
        self.assertEqual(d["decisionsEqualBoundaryAcceptedSubClose"], 1)

    def test_unknown_path_or_unaligned_equal_boundary_not_accepted(self):
        for o in (opp(B, ""), opp(B, "OTHER"), dict(opp(B, "SUB"), decision_ms=B)):
            pass
        d = self.g([opp(B, "")], [])
        self.assertTrue(d["offending"])
        self.assertEqual(d["offendingByKind"], {"decision": ["EQUAL_BOUNDARY_NOT_DEV_BAR_CLOSE"]})
        self.assertTrue(self.g([opp(B, "OTHER")], [])["offending"])

    def test_sub_decision_after_boundary_fails_closed(self):
        d = self.g([opp(B + 300_000, "SUB")], [])
        self.assertTrue(d["offending"])
        self.assertEqual(d["relation"], "AFTER_BOUNDARY")

    def test_entry_equal_boundary_is_open_at_boundary_and_forbidden(self):
        d = self.g([], [cyc(B, B)])
        self.assertTrue(d["offending"])
        self.assertEqual(d["relation"], "EQUAL_BOUNDARY")
        self.assertEqual(d["entriesEqualBoundary"], 1)

    def test_equal_and_after_reported_together(self):
        d = self.g([opp(B, "OTHER"), opp(B + 5)], [])
        self.assertEqual(d["relation"], "EQUAL_AND_AFTER_BOUNDARY")

    def test_unparsable_fails_closed(self):
        d = self.g([{"decision_ms": "x", "path": "H1"}], [])
        self.assertTrue(d["offending"])

    def test_diagnostic_has_no_row_contents(self):
        d = self.g([dict(opp(B, "OTHER"), symbol="SECRET_SYMBOL")], [dict(cyc(B - H1, B + 7), id="SECRET_ID")])
        txt = json.dumps(d)
        for leak in ("SECRET_SYMBOL", "SECRET_ID", str(B), str(B + 7)):
            self.assertNotIn(leak, txt)
        self.assertFalse(d["sealedRowsPublished"])

    def test_arm_metrics_raises_with_diagnostic(self):
        with tempfile.TemporaryDirectory() as td:
            d = Path(td)
            make_ledgers(d, [opp(B, "H1")], [cyc(B - 2 * H1, B)])
            m = Q.arm_metrics(d, {})
            self.assertEqual(m["oosBoundaryGuard"]["decisionsEqualBoundaryAcceptedH1Close"], 1)
            make_ledgers(d, [opp(B + H1)], [])
            with self.assertRaises(Q.OosRowSeen) as cm:
                Q.arm_metrics(d, {})
            self.assertEqual(str(cm.exception), "MXM_EXP_Q1_OOS_ROW_SEEN")
            self.assertEqual(cm.exception.diagnostic["relation"], "AFTER_BOUNDARY")


class NextDevFake(DP.FakeEvaluate):
    """Extends the dev-profile fake to the opt-in arms; records commands."""

    def __call__(self, cmd, check=False):
        idx = len(self.calls)
        if idx < 6:
            return super().__call__(cmd, check)
        self.calls.append(cmd)
        out = Path(cmd[cmd.index("--out") + 1])
        led = self.work / "private-ledgers"
        DP.fake_ledgers(led, 1, False)
        syms = list(Q.ROSTER_17) if "--exp-q1-roster-17" in cmd else list(Q.ROSTER_25)
        (out / "wave2_custody_evaluation.json").write_text(json.dumps({
            "status": "EVALUATED", "economicStatus": "UNDEMONSTRATED",
            "provenance": {"prepare": {"roster": list(Q.ROSTER_25)}}, "aggregation": {"symbols": syms},
            "expQ1": {"reconciled": True},
            "pnl": {"grossMidEur": "-1", "spreadCostEur": "0.1", "commissionEur": "0", "slippageEur": "0.1", "swapEur": "0", "netEur": "-1.2"},
            "monthly": {"2025-02": {"cycles": 0}}, "perSymbol": {}}))
        (out / "native_summary.json").write_text(json.dumps({"decisionDigestSha256": "d" * 64}))
        return mock.Mock(returncode=0)


class NextDevArms(unittest.TestCase):
    def run_arms(self, **kw):
        td = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, td, True)
        work = Path(td) / "work"
        work.mkdir()
        fake = NextDevFake(work)
        with mock.patch.object(Q.subprocess, "run", fake):
            rep = Q.run_native_arms(work, Path(td) / "out", **kw)
        return rep, fake, Path(td)

    def test_default_off_runs_only_six_preregistered_arms(self):
        rep, fake, td = self.run_arms()
        self.assertEqual(len(fake.calls), 6)
        self.assertNotIn("nextDevExperiment", rep)
        self.assertFalse(any("--exp-q1-roster-17" in c for c in fake.calls))
        self.assertFalse(any("--next-dev-arms" in c for c in fake.calls))

    def test_opt_in_adds_exactly_n0_to_n3_without_residual_ablation(self):
        rep, fake, td = self.run_arms(next_dev_arms=True)
        self.assertEqual(len(fake.calls), 10)
        extra = fake.calls[6:]
        self.assertFalse(any("--exp-q1-residual-horizon-ablation" in c for c in extra))
        self.assertNotIn("--exp-q1-informational-symbols", extra[0])
        self.assertNotIn("--exp-q1-roster-17", extra[0])
        self.assertIn("--exp-q1-roster-17", extra[1])
        i2 = extra[2].index("--exp-q1-informational-symbols")
        self.assertEqual(extra[2][i2 + 1], "HK50")
        i3 = extra[3].index("--exp-q1-informational-symbols")
        self.assertEqual(extra[3][i3 + 1:i3 + 3], ["HK50", "PLTR.US"])
        nd = rep["nextDevExperiment"]
        self.assertEqual(sorted(nd["arms"]), ["N0_C_control_25", "N1_roster17_real", "N2_C_hk50_info", "N3_C_hk50_pltr_info"])
        self.assertFalse(nd["residualHorizonAblationRepeated"])
        self.assertTrue(nd["controlReproduction"]["identical"])
        self.assertEqual(nd["verdict_epistemic"], "UNDEMONSTRATED")
        led = sorted(p.name for p in (td / "work" / "private-ledgers").iterdir())
        self.assertTrue(any(n.startswith("N1_roster17_real__") for n in led))
        pub = [p.name for p in (td / "out").rglob("*") if p.name.split("__")[-1] in Q.PER_TRADE_FILES]
        self.assertEqual(pub, [])

    def test_roster17_arm_requires_17_evaluated_symbols(self):
        orig = NextDevFake.__call__

        def bad(self_, cmd, check=False):
            r = orig(self_, cmd, check)
            if "--exp-q1-roster-17" in cmd:
                out = Path(cmd[cmd.index("--out") + 1])
                j = json.loads((out / "wave2_custody_evaluation.json").read_text())
                j["aggregation"]["symbols"] = list(Q.ROSTER_25)
                (out / "wave2_custody_evaluation.json").write_text(json.dumps(j))
            return r
        with mock.patch.object(NextDevFake, "__call__", bad), tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            work.mkdir()
            with mock.patch.object(Q.subprocess, "run", NextDevFake(work)), self.assertRaises(SystemExit) as cm:
                Q.run_native_arms(work, Path(td) / "out", next_dev_arms=True)
            self.assertIn("MXM_EXP_Q1_ROSTER17_NOT_EVALUATED", str(cm.exception))


class GuardPublication(unittest.TestCase):
    def test_stop_publishes_relation_only_and_keeps_ledgers_for_seal(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            work.mkdir()
            out = Path(td) / "out"
            with mock.patch.object(Q.subprocess, "run", DP.FakeEvaluate(work, oos=True)), self.assertRaises(SystemExit) as cm:
                Q.run_native_arms(work, out)
            self.assertEqual(str(cm.exception), "MXM_EXP_Q1_OOS_ROW_SEEN")
            diag = json.loads((out / "exp_q1_oos_guard_diagnostic.json").read_text())
            self.assertEqual(diag["relation"], "AFTER_BOUNDARY")
            self.assertFalse(diag["sealedRowsPublished"])
            self.assertFalse((out / "exp_q1_report.json").exists())
            self.assertTrue(any((work / "private-ledgers").iterdir()))
            names = [p.name for p in out.rglob("*") if p.is_file()]
            self.assertFalse([n for n in names if n.split("__")[-1] in Q.PER_TRADE_FILES])


class Roster17NativeSynthetic(unittest.TestCase):
    """Native synthetic run: flag OFF byte-identical; flag ON fails closed when the 17 symbols are not all present."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="expq1-r17-"))
        cls.plain = cls.tmp / "plain"
        cls.plain.mkdir()
        T.write_ticks(cls.plain / "annual-ticks.bin.gz", T.gen_records())
        (cls.plain / "FIXTURE.json").write_text(json.dumps({"label": "SYNTHETIC_NOT_BROKER_DATA"}))
        ev.write_json(cls.plain / "shared" / "terms.json", T.custody_terms())
        if shutil.which("dotnet") is None:
            os.environ["PATH"] = "/workspace/tools/dotnet:" + os.environ.get("PATH", "")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def _evaluate(self, name, extra):
        work, out = self.tmp / ("work-" + name), self.tmp / ("out-" + name)
        work.mkdir(exist_ok=True)
        args = ["evaluate", "--allow-captured-terms-for-sensitivity", "--out", str(out), "--plain-root", str(self.plain), "--work", str(work),
                "--scratch", str(self.tmp / ("scratch-" + name)), "--until-utc", "2024-12-10T00:00:00Z", "--non-canonical"] + extra
        with mock.patch.dict(os.environ, {"MXM_WAVE2_PLAN": ""}):
            try:
                rc = ev.main(args)
            except SystemExit as e:
                rc = e.code if isinstance(e.code, int) else 1
        return rc, work, out

    def test_flag_off_identical_and_flag_on_fail_closed_on_missing_symbols(self):
        rc0, w0, o0 = self._evaluate("base", [])
        rc1, w1, o1 = self._evaluate("r17", ["--exp-q1-roster-17"])
        self.assertEqual(rc0, 0)
        self.assertNotEqual(rc1, 0)
        self.assertEqual(json.loads((o1 / "status.json").read_text())["code"], "EXP_Q1_ROSTER17_SYMBOLS_MISSING")
        self.assertFalse((self.tmp / "scratch-base" / "exp-q1-roster17").exists())


class MonthlyCounters(unittest.TestCase):
    def test_counts_by_decision_month_and_no_ids(self):
        jan = int(datetime(2025, 1, 15, tzinfo=timezone.utc).timestamp() * 1000)
        feb = int(datetime(2025, 2, 15, tzinfo=timezone.utc).timestamp() * 1000)
        ops = [dict(opp(jan), final_reason="REJECT_NO_NET_EDGE", reason_trail="CANDIDATE|REJECT_NO_NET_EDGE", executive_action="REJECT",
                    executive_reason="NOT_EXECUTABLE"),
               dict(opp(jan, "SUB"), position_id="P7", final_reason="FILLED:P7", reason_trail="CANDIDATE|EXEC:ADMIT:ADMIT_EXECUTABLE_UNIVERSE|FILLED:P7"),
               dict(opp(feb), final_reason="REJECT_BREAKER_SCORE", reason_trail="CANDIDATE|REJECT_BREAKER_SCORE")]
        cycs = [cyc(jan, jan + H1)]
        m = Q.monthly_decision_counters(ops, cycs)
        months = m["months"]
        self.assertEqual(months["2025-01"]["opportunities"], 2)
        self.assertEqual(months["2025-01"]["filled"], 1)
        self.assertEqual(months["2025-01"]["byPath"], {"H1": 1, "SUB": 1})
        # native value for an executed opportunity is final_reason=FILLED:<positionId>; it must be published as FILLED
        self.assertEqual(months["2025-01"]["finalReason"], {"FILLED": 1, "REJECT_NO_NET_EDGE": 1})
        self.assertEqual(months["2025-01"]["reasonTrail"].get("FILLED"), 1)
        self.assertEqual(months["2025-01"]["executiveReason"], {"REJECT:NOT_EXECUTABLE": 1})
        self.assertEqual(months["2025-02"]["opportunities"], 1)
        self.assertEqual(months["2025-02"]["filled"], 0)
        self.assertEqual(months["2025-01"]["closedCyclesByExitMonth"], 1)
        txt = json.dumps(m)
        self.assertNotIn("P7", txt)
        self.assertNotIn("FILLED:", txt)
        self.assertTrue(m["passive"] and not m["decisionChanging"])

    def test_arm_metrics_includes_counters(self):
        with tempfile.TemporaryDirectory() as td:
            d = Path(td)
            make_ledgers(d, [opp(B, "H1")], [cyc(B - 2 * H1, B)])
            self.assertIn("monthlyDecisionCounters", Q.arm_metrics(d, {}))


    def test_native_filled_ids_normalized_in_every_public_counter_field(self):
        jan = int(datetime(2025, 1, 15, tzinfo=timezone.utc).timestamp() * 1000)
        ops = [dict(opp(jan), position_id="C12", final_reason="FILLED:C12", reason_trail="CANDIDATE|FILLED:C12",
                    executive_action="ADMIT", executive_reason="ADMIT_EXECUTABLE_UNIVERSE"),
               dict(opp(jan, "SUB"), position_id="C130", final_reason="FILLED:C130", reason_trail="CANDIDATE|FILLED:C130",
                    executive_action="ADMIT", executive_reason="FILLED:C130"),
               dict(opp(jan, "FILLED:C131"), position_id="", final_reason="REJECT_NO_NET_EDGE", reason_trail="CANDIDATE|REJECT_NO_NET_EDGE")]
        m = Q.monthly_decision_counters(ops, [])
        b = m["months"]["2025-01"]
        self.assertEqual(b["finalReason"], {"FILLED": 2, "REJECT_NO_NET_EDGE": 1})
        self.assertEqual(b["reasonTrail"]["FILLED"], 2)
        self.assertEqual(b["executiveReason"], {"ADMIT:ADMIT_EXECUTABLE_UNIVERSE": 1, "ADMIT:FILLED": 1})
        self.assertEqual(b["byPath"], {"FILLED": 1, "H1": 1, "SUB": 1})
        self.assertEqual(b["filled"], 2)
        txt = json.dumps(m)
        for leak in ("C12", "C130", "C131", "FILLED:"):
            self.assertNotIn(leak, txt)


class EntryMsFailClosed(unittest.TestCase):
    def test_empty_or_absent_entry_ms_is_unparsable_and_stops_guard(self):
        for c in ({"entry_ms": "", "exit_ms": str(B - H1)}, {"entry_ms": "   ", "exit_ms": str(B - H1)},
                  {"exit_ms": str(B - H1)}):
            with self.subTest(c=c):
                d = Q.oos_boundary_guard([opp(B - H1)], [c])
                self.assertTrue(d["offending"])
                self.assertEqual(d["relation"], "UNPARSABLE")
                self.assertEqual(d["offendingByKind"], {"entry": ["UNPARSABLE"]})
                self.assertGreaterEqual(d["unparsableRows"], 1)

    def test_arm_metrics_stops_on_blank_entry_ms(self):
        with tempfile.TemporaryDirectory() as td:
            d = Path(td)
            make_ledgers(d, [opp(B - H1)], [dict(cyc(B - 2 * H1, B - H1), entry_ms="")])
            with self.assertRaises(Q.OosRowSeen) as cm:
                Q.arm_metrics(d, {})
            self.assertEqual(str(cm.exception), "MXM_EXP_Q1_OOS_ROW_SEEN")
            self.assertEqual(cm.exception.diagnostic["relation"], "UNPARSABLE")

    def test_boundary_rules_preserved_with_valid_entry_ms(self):
        g = Q.oos_boundary_guard
        self.assertFalse(g([opp(B, "SUB")], [])["offending"])
        self.assertFalse(g([opp(B, "H1")], [])["offending"])
        self.assertFalse(g([], [cyc(B - 2 * H1, B)])["offending"])
        self.assertEqual(g([], [cyc(B, B)])["relation"], "EQUAL_BOUNDARY")
        self.assertTrue(g([opp(B + 1, "SUB")], [])["offending"])
        self.assertTrue(g([], [cyc(B - H1, B + 1)])["offending"])
        self.assertTrue(g([], [cyc(B + 1, B + H1)])["offending"])
        self.assertTrue(g([], [{"entry_ms": "x", "exit_ms": str(B - H1)}])["offending"])


class WorkflowOptIn(unittest.TestCase):
    def plan(self, over):
        return DP._plan(over)

    def test_default_plan_unchanged_and_flag_absent(self):
        proc, out = self.plan({})
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertNotIn("expQ1NextDevArms", plan)
        proc2, out2 = self.plan({"IN_EXPQ1_NEXT_DEV_ARMS": "false"})
        self.assertEqual(proc2.returncode, 0, proc2.stderr)
        self.assertEqual(out.split("plan=", 1)[1], out2.split("plan=", 1)[1])

    def test_opt_in_sets_plan_flag(self):
        proc, out = self.plan({"IN_EXPQ1_NEXT_DEV_ARMS": "true"})
        self.assertEqual(proc.returncode, 0, proc.stderr)
        self.assertIs(json.loads(out.split("plan=", 1)[1].strip())["expQ1NextDevArms"], True)

    def test_opt_in_rejected_outside_q1_dev(self):
        for over, code in (({"IN_EXPQ1_NEXT_DEV_ARMS": "true", "IN_PROFILE": "track_c_dev_exp_c3_native_trend_cadence"},
                            "MXM_RESEARCH_EXP_Q1_NEXT_DEV_ARMS_DEV_ONLY"),
                           ({"IN_EXPQ1_NEXT_DEV_ARMS": "yes"}, "MXM_RESEARCH_EXP_Q1_NEXT_DEV_ARMS_INVALID")):
            with self.subTest(over=over):
                proc, _ = self.plan(over)
                self.assertNotEqual(proc.returncode, 0)
                self.assertIn(code, proc.stderr)

    def test_evaluate_step_passes_flag_only_when_plan_opt_in_and_env_protection_unchanged(self):
        t = DP.WF_PATH.read_text()
        self.assertIn('+ (["--next-dev-arms"] if plan.get("expQ1NextDevArms") is True else [])', t)
        self.assertIn("environment: mxm-r3-custody-v1", t)
        self.assertIn("github.actor == 'mariancradulescu' && github.actor_id == '322088485'", t)
        self.assertIn("exp_q1_next_dev_arms:\n", t.replace("      exp_q1_next_dev_arms:\n", "      exp_q1_next_dev_arms:\n"))



if __name__ == "__main__":
    unittest.main()
