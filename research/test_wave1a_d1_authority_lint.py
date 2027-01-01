"""Wave 1A D1 lint tests (audit PR #1300 M1): passes on the current tree, flags every reintroduced duplicate formula, and flags the
pre-remediation sites of the base main c2fdf9ff (B1 fill-revalidation base WCL, private feasibility copy, parallel 0.72m literals).
    python3 -m unittest research.test_wave1a_d1_authority_lint -v
"""
import subprocess
import unittest
from pathlib import Path

from research import wave1a_d1_authority_lint as D1

ROOT = Path(__file__).resolve().parents[1]
BASE_REF = "c2fdf9ff99a96d11a3547022d03de2dcfe82bc22"  # main before PR #1300


def _show(ref, path):
    p = subprocess.run(["git", "-C", str(ROOT), "show", "%s:%s" % (ref, path)], capture_output=True, text=True)
    return p.stdout if p.returncode == 0 else None


class Wave1aD1Lint(unittest.TestCase):
    def test_current_tree_clean(self):
        self.assertEqual(D1.lint_tree(), [])

    def test_selftest_negative_and_positive_controls(self):
        self.assertEqual(D1.selftest(), [])

    def test_each_rule_fires(self):
        fired = {v.split(": ")[1] for b in D1.SELFTEST_BAD for v in D1.lint_text("x.cs", b)}
        self.assertEqual(fired, {r for r, _ in D1.RULES})

    def test_duplicate_injected_into_a_real_file_fails(self):
        path = "src/Mxm.Replay/CleanSlateReplayRunner.cs"
        text = (ROOT / path).read_text()
        bad = text.replace("CleanSlateFillBookRisk.ExistingFactorWorstCaseEur(_config.RiskConfig, openExposures, bar.Factor)",
                           "NativeContinuousRiskAllocator.WorstCaseLoss(openExposures[0])", 1)
        self.assertNotEqual(bad, text)
        found = {v.split(": ")[1] for v in D1.lint_text(path, bad)}
        self.assertIn("D1-WCL-BASE", found)
        self.assertIn("D1-FILL-BOOK", found)

    def test_cbot_fill_book_raw_kernel_mutant_is_flagged(self):
        # Follow-up M-N1 / A3: a base-gap raw kernel at the cBot fill site must fail.
        # M-N1 cBot (ask-ybdutd): the fill request now lives in the pure CleanSlateCbotFillLoop.cs (compiled by Mxm.Checks).
        path = "src/Mxm.Cloud/CleanSlateCbotFillLoop.cs"
        text = (ROOT / path).read_text()
        bad = text.replace("ExistingFactorWorstCaseEur: fillBook.ExistingFactorWorstCaseEur(intentClass.Factor),",
                           "ExistingFactorWorstCaseEur: liveBookExposures.Sum(e => NativeContinuousRiskAllocator.WorstCaseLossEur(e.VolumeUnits, Math.Abs(e.ReferencePrice - e.StopPrice), e.AdverseSlippagePrice, e.ReferencePrice, e.EurPerUnitPerPrice, e.CanCrossClose ? e.GapFractionQ99 : 0m, e.CloseCostEur, 0m)),", 1)
        self.assertNotEqual(bad, text)
        found = {v.split(": ")[1] for v in D1.lint_text(path, bad)}
        self.assertIn("D1-WCL-KERNEL", found)
        self.assertIn("D1-FILL-BOOK", found)
        self.assertEqual(D1.lint_text(path, text), [])

    def test_base_main_pre_remediation_sites_are_flagged(self):
        expected = {
            "src/Mxm.Cloud/MxmCloud.CleanSlate.cs": "D1-WCL-BASE",
            "src/Mxm.Replay/CleanSlateReplayRunner.cs": "D1-WCL-BASE",
            "src/Mxm.Cloud/CleanSlateCloudStatelessAdapter.cs": "D1-WCL-BASE",
            "src/Mxm.Core/CleanSlate/MinimumLotFeasibility.cs": "D1-WCL-BASE",
            "src/Mxm.Core/CleanSlate/CausalUnitEconomicsGovernance.cs": "D1-FLOOR-072",
            "src/Mxm.Core/CleanSlate/DynamicUniverseEligibilityEngine.cs": "D1-FLOOR-072",
            "src/Mxm.Core/CleanSlate/ExpC1CausalConstraintCleanup.cs": "D1-FLOOR-SUM",
            "src/Mxm.Core/NativeContinuationDecision.cs": "D1-FLOOR-070",
            "src/Mxm.Replay/Pve3NativeActionResearch.cs": "D1-FLOOR-070",
            "research/wave2eval/Program.cs": "D1-WCL-MAX",
            "src/Mxm.Core/CleanSlate/CleanSlateFillRevalidator.cs": "D1-WCL-MAX",
            "src/Mxm.Core/CleanSlate/CleanSlateCausalActiveManagement.cs": "D1-WCL-MAX",
        }
        for path, rule in expected.items():
            text = _show(BASE_REF, path)
            if text is None:
                self.skipTest("base ref %s not available in this clone" % BASE_REF)
            with self.subTest(path=path):
                self.assertTrue(any(rule in v for v in D1.lint_text(path, text)), path)

    def test_replay_gate_free_used_reintroduction_is_flagged(self):
        """FM1 (ask DIRECTOR 23:18): a Free/Used computation injected into the REAL Replay file is flagged by D1-GATE-MARGIN."""
        p = "src/Mxm.Replay/CleanSlateReplayRunner.cs"
        real = (D1.ROOT / p).read_text(encoding="utf-8")
        self.assertEqual(D1.lint_text(p, real), [])
        bad = real.replace("brokerFreeMarginEur: null,", "brokerFreeMarginEur: Math.Max(0m, currentEquity - committedMarginForGate),", 1)
        self.assertNotEqual(bad, real)
        self.assertTrue(any("D1-GATE-MARGIN" in v for v in D1.lint_text(p, bad)))
        bad2 = real.replace("_gateAccountTrace.Add(gateOutcome.GateAccount);", "_gateAccountTrace.Add(gateOutcome.GateAccount); var x = CleanSlateGateAccountMargin.Compute(1m, 0m, 1m, 0m);", 1)
        self.assertTrue(any("D1-GATE-MARGIN" in v for v in D1.lint_text(p, bad2)))


if __name__ == "__main__":
    unittest.main()
