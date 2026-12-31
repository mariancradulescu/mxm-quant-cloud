"""Wave 1A (PR #1300, audit M2 / M6) END-TO-END Wave2Eval run on the shared SYNTHETIC fixture (same generator, seed and 70-day window as
research/test_remediation_r1_cycle_feed.py) for the three signal-engine modes:
  * pins the exact decision counts of the single-Core-authority engine (a regression oracle that changes when the Wave2Eval APM budget,
    the candidate WCL or the floor deviates from the single authority, e.g. audit mutants M3b / M6c);
  * when the base main c2fdf9ff is available, rebuilds it and records the declared synthetic decision delta base -> head (audit M6).
SYNTHETIC only, economically UNDEMONSTRATED; no market data, no network, no dispatch.
    python3 -m unittest research.test_wave1a_single_authority_e2e -v
"""
import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402
from research.test_remediation_r1_cycle_feed import _build, _dotnet, MODES, DAYS  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
BASE_REF = os.environ.get("MXM_WAVE1A_BASELINE_REF", "c2fdf9ff99a96d11a3547022d03de2dcfe82bc22")  # main before PR #1300
METRICS = ("admittedEntries", "executedOpportunityRotations", "executedActiveCloses", "executedPartialReductions")
# Exact head decision counts on the synthetic fixture (measured on the PR #1300 head). Declared delta vs base main c2fdf9ff (audit M6):
#   IntradayC3TrendM15Cooldown: admittedEntries 534 -> 541, executedOpportunityRotations 0 -> 4, executedActiveCloses 1 -> 5,
#   executedPartialReductions 525 -> 531, cycles 1059 -> 1072; CompactAlpha and MacroMicroArm1MacroDir unchanged.
# Cause: the Wave2Eval APM budget is the single Core authority (FreeRisk = E - (0.70P + 0.02P) - sum effective WCL, FreeMargin =
# 0.50E - used margin) instead of the parallel local E - 0.70P / E - usedMargin with the max(stop, gap) WCL without asset floor.
EXPECTED_HEAD = {
    # FloorGuard varianta A (DIRECTOR ask-w6svy7), rebaseline declarat: CompactAlpha admittedEntries 108 -> 102, cycles 130 -> 124.
    # Valorile vechi raman aici in comentariu. Cauza: cele 2 inchideri FLOOR_GUARD in profit dispar, iar traseul ulterior schimba admiterile.
    "CompactAlpha": {"admittedEntries": 102, "cycles": 124, "executedOpportunityRotations": 0, "executedActiveCloses": 0, "executedPartialReductions": 22},
    "MacroMicroArm1MacroDir": {"admittedEntries": 33, "cycles": 33, "executedOpportunityRotations": 0, "executedActiveCloses": 9, "executedPartialReductions": 0},
    "IntradayC3TrendM15Cooldown": {"admittedEntries": 541, "cycles": 1072, "executedOpportunityRotations": 4, "executedActiveCloses": 5, "executedPartialReductions": 531},
}
EXPECTED_BASE = {
    "IntradayC3TrendM15Cooldown": {"admittedEntries": 534, "cycles": 1059, "executedOpportunityRotations": 0, "executedActiveCloses": 1, "executedPartialReductions": 525},
}


def _has_ref(ref):
    return subprocess.run(["git", "-C", str(ROOT), "rev-parse", "--verify", "-q", ref + "^{commit}"], capture_output=True).returncode == 0


def measure(dll, tmp, label):
    out = {}
    for mode in MODES:
        o = tmp / ("out-%s-%s" % (label, mode))
        cfg = tmp / ("cfg-%s-%s.json" % (label, mode))
        cfg.write_text(json.dumps({"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                                   "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY, "dataLabel": "SYNTHETIC_TEST",
                                   "projectCurrentTariffBackward": True, "signalEngineMode": mode}))
        p = subprocess.run([_dotnet(), str(dll), "--h1", str(tmp / "h1.csv"), "--m5", str(tmp / "m5.csv"), "--terms", str(tmp / "terms.json"),
                            "--config", str(cfg), "--out", str(o)], capture_output=True, text=True)
        if p.returncode != 0:
            raise RuntimeError("%s %s rc=%d %s" % (label, mode, p.returncode, (p.stdout + p.stderr)[-1500:]))
        s = json.loads((o / "native_summary.json").read_text())
        rows = len((o / "cycles.csv").read_text().strip().splitlines()) - 1
        apm = s.get("activePositionManagement") or {}
        out[mode] = {k: (s.get(k) if k == "admittedEntries" else apm.get(k)) for k in METRICS}
        out[mode]["cycles"] = rows
        out[mode]["netProfitEur"] = _find(s, "netProfitEur")
        out[mode]["maxContinuousDrawdownFraction"] = s.get("maxContinuousDrawdownFraction")
        out[mode]["drawdownBreachEventsAtOrAbove30Pct"] = s.get("drawdownBreachEventsAtOrAbove30Pct")
    return out


def _find(node, key):
    if isinstance(node, dict):
        if key in node:
            return node[key]
        for v in node.values():
            r = _find(v, key)
            if r is not None:
                return r
    return None


def fixture(tmp):
    recs = T.gen_records(days=DAYS, seed=11)
    T.write_ticks(tmp / "ticks.bin.gz", recs)
    ev.aggregate_ticks([tmp / "ticks.bin.gz"], T.SY, tmp / "h1.csv", tmp / "m5.csv")
    T.norm_file(tmp / "terms.json", T.custody_terms())


def build_base(tmp):
    """Faithful base: export the WHOLE base tree (src/ + research/wave2eval/ + build props) with git archive (no worktree, no checkout)."""
    tree = tmp / "base-tree"
    tree.mkdir()
    arc = subprocess.run(["git", "-C", str(ROOT), "archive", "--format=tar", BASE_REF], capture_output=True, check=True).stdout
    subprocess.run(["tar", "-x", "-C", str(tree)], input=arc, check=True)
    return _build(tree / "research" / "wave2eval", tmp / "bin-base")


class Wave1aSingleAuthorityE2E(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="w1a-e2e-"))
        fixture(cls.tmp)
        cls.head = measure(_build(ROOT / "research" / "wave2eval", cls.tmp / "bin-head"), cls.tmp, "head")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def test_risk_certification_preserved(self):
        for mode, m in self.head.items():
            self.assertLess(float(m["maxContinuousDrawdownFraction"]), 0.30, mode)
            self.assertEqual(int(m["drawdownBreachEventsAtOrAbove30Pct"]), 0, mode)

    def test_declared_delta_vs_base(self):
        if not _has_ref(BASE_REF):
            self.skipTest("base ref %s not available" % BASE_REF)
        base = measure(build_base(self.tmp), self.tmp, "base")
        print("WAVE1A_E2E_BASE=" + json.dumps(base, sort_keys=True))
        for mode in MODES:
            for k in ("cycles",) + METRICS:
                print("WAVE1A_E2E_DELTA %s %s %s -> %s" % (mode, k, base[mode][k], self.head[mode][k]))
        for k, v in EXPECTED_BASE["IntradayC3TrendM15Cooldown"].items():  # the declared delta is reproducible
            self.assertEqual(base["IntradayC3TrendM15Cooldown"][k], v, k)
        for mode in ("MacroMicroArm1MacroDir",):
            for k in ("cycles",) + METRICS:
                self.assertEqual(base[mode][k], self.head[mode][k], (mode, k))
        # FloorGuard varianta A: CompactAlpha nu mai este neschimbat fata de baza c2fdf9ff. Delta declarata, valori vechi pastrate in comentariu.
        self.assertEqual(base["CompactAlpha"]["cycles"], 130)
        self.assertEqual(base["CompactAlpha"]["admittedEntries"], 108)
        self.assertEqual(self.head["CompactAlpha"]["cycles"], 124)
        self.assertEqual(self.head["CompactAlpha"]["admittedEntries"], 102)
        for k in ("executedOpportunityRotations", "executedActiveCloses", "executedPartialReductions"):
            self.assertEqual(base["CompactAlpha"][k], self.head["CompactAlpha"][k], ("CompactAlpha", k))
        for mode in MODES:  # base risk certification also holds (the delta is not bought with drawdown)
            self.assertEqual(int(base[mode]["drawdownBreachEventsAtOrAbove30Pct"]), 0, mode)

    def test_head_decisions_pinned(self):
        print("WAVE1A_E2E_HEAD=" + json.dumps(self.head, sort_keys=True))
        for mode, exp in EXPECTED_HEAD.items():
            for k, v in exp.items():
                self.assertEqual(self.head[mode][k], v, (mode, k))


if __name__ == "__main__":
    unittest.main()
