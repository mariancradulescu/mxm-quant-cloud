"""Wave 1B (RC-1) Dev remediation: default-OFF byte identity + opt-in witnesses on SYNTHETIC data only.

Run from the repository root (dotnet 10 at /workspace/tools/dotnet or on PATH):
    python3 -m unittest research.test_wave1b_calibrator_convergence -v
- Builds the current Wave2Eval and a baseline Wave2Eval from MXM_W1B_BASELINE_REF (default main efcc1a0c, after #1300; F9 re-baseline).
- Proves that, with the flag absent and with the flag explicitly false, native_summary.json (incl. decisionDigestSha256),
  cycles.csv and equity_daily.csv are byte-identical to the baseline (historical arms cannot change silently).
- With the flag on: run succeeds, telemetry declares decisionChanging=true / riskLimitsChanged=false / UNDEMONSTRATED,
  the calibrator runs SingleShrinkKish + PerCellHorizon with the unchanged Wave2 numbers (lambda 0.96, z 0.25, n0 20),
  and the end-to-end wiring witnesses hold (audit PR #1299 F3/F6): closesAligned > 0 and == R1 closes, one calibrator
  observation per HARD21 close (incl. cycles with partial legs), clock advanced at every decision, real idle decay.
- Invalid flag values and "flag on + R1 explicitly false" fail closed (non-zero exit).
- Never touches Dev/OOS data, sealed collections, GitHub or any network resource. Economic status stays UNDEMONSTRATED.
"""
import filecmp
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import test_mxm_wave2_hooks as T  # noqa: E402
from research import mxm_wave2_custody_eval as ev  # noqa: E402

BASE_REF = os.environ.get("MXM_W1B_BASELINE_REF", "efcc1a0c95e3ca34574460cfddaac953f7bd2b9d")  # main after #1300 (F9 re-baseline; was c2fdf9ff, main after #1297)
MODES = ("CompactAlpha", "MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown")
NATIVE_FILES = ("native_summary.json", "cycles.csv", "equity_daily.csv")
FLAG = "remediationWave1bCalibratorConvergence"
R1_FLAG = "remediationCompleteCycleCalibrationFeed"
DAYS = 70


# FloorGuard varianta A (DIRECTOR 2027-01-01 13:39, varianta A pentru garda Wave 1B):
# audit: team/internal-audit-pr1323-a718b859-binding.md sha256:c3df66c71de2c530a7b9c7a00d571e25fffb2693920935f963d628fc00aa204a
# Exceptie EXPLICITA si ingusta pentru test_default_off_byte_identical_to_main: numai CompactAlpha (native_summary.json,
# numai cand fiecare frunza diferita (cale exacta, valoare baseline exacta, valoare head exacta) este in lista de mai jos
# si fiecare intrare din lista chiar difera. Orice alta diferenta (camp, familie, fisier) ramane esec.
# cycles.csv si equity_daily.csv sunt exceptate numai prin sha256 exact baseline si head (clarificare coordonator 13:45).
FLOORGUARD_A_W1B_COMPACTALPHA_SUMMARY_DIFFS = {
    ('activePositionManagement', 'evaluations'): (1538, 1489),
    ('activePositionManagement', 'holdDecisions'): (1516, 1467),
    ('admittedEntries',): (108, 102),
    ('cleanSlateFitness', 'allClosedNetProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'completeRoundTrips'): (108, 102),
    ('cleanSlateFitness', 'conservativeNetProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'effectiveMaxDrawdownFraction'): (0.1546855892099926, 0.16158828406878523),
    ('cleanSlateFitness', 'eligibleGrossProfitEur'): (1.3140271841884572, 0.09189277714518568),
    ('cleanSlateFitness', 'eligibleNetProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'eligibleProfitFactor'): (0.981762578393779, 0.96988049979678),
    ('cleanSlateFitness', 'eligibleWeekRoundTrips', '2024-11-11'): (18, 17),
    ('cleanSlateFitness', 'eligibleWeekRoundTrips', '2024-11-25'): (8, 7),
    ('cleanSlateFitness', 'fullExitOnlyNetEur'): (-16.69962271750621, -17.737552569594456),
    ('cleanSlateFitness', 'hard21EligibleTrades'): (108, 102),
    ('cleanSlateFitness', 'losingTrades'): (70, 67),
    ('cleanSlateFitness', 'maxBalanceDrawdownFraction'): (0.09481246939244901, 0.09654554495706122),
    ('cleanSlateFitness', 'maxSingleTradeProfitShare'): (0.1140685584334438, 0.1507057605158566),
    ('cleanSlateFitness', 'netProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'profitFactor'): (0.981762578393779, 0.96988049979678),
    ('cleanSlateFitness', 'totalTrades'): (108, 102),
    ('cleanSlateFitness', 'winningTrades'): (38, 35),
    ('closedCycles',): (108, 102),
    ('commissionEur',): (0.5443682247205639, 0.5085316380431681),
    ('decisions', 'ADMIT_BREAKER_MIN_VOLUME'): (95, 89),
    ('decisions', 'REJECT_BREAKER_MIN_VOLUME_XIXA_HURDLE'): (14, 10),
    ('decisions', 'REJECT_BREAKER_SCORE'): (552, 561),
    ('decisions', 'REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED'): (129, 101),
    ('decisions', 'REJECT_FACTOR_CAP'): (22, 25),
    ('decisions', 'REJECT_GRANULARITY_FRONTIER'): (1869, 1874),
    ('decisions', 'REJECT_NO_NET_EDGE'): (1977, 2014),
    ('decisions', 'REJECT_XIXA_NET_TO_WCL_RATIO'): (8, 10),
    ('decisions', 'SKIP_SWAP_UNPRICEABLE'): (372, 360),
    ('dynamicUniverse', 'atEndOfWindow', 'continuousFloorEur'): (252.8414585488174, 254.03177820149853),
    ('dynamicUniverse', 'atEndOfWindow', 'equityEur'): (298.0776605330478, 297.03973068095956),
    ('dynamicUniverse', 'atEndOfWindow', 'peakEquityEur'): (351.16869242891306, 352.8219141687479),
    ('finalBalanceEur',): (298.0776605330478, 297.03973068095956),
    ('floorGuardClosed',): (2, 0),
    ('floorGuardEvents',): (2, 0),
    ('fxReconversionDeltaEur',): (-8.54e-26, -9.03e-26),
    ('gapStopExits',): (52, 53),
    ('grossMidEur',): (1.3140271841884572, 0.09189277714518568),
    ('hard21EligibleClosedCycles',): (108, 102),
    ('horizonExits',): (47, 45),
    ('maxBalanceDrawdownFraction',): (0.09481246939244901, 0.09654554495706122),
    ('maxCloseEquityEur',): (351.16869242891306, 352.8219141687479),
    ('maxContinuousDrawdownAbsEur',): (54.320736100469084, 57.0118876923922),
    ('maxContinuousDrawdownEquityEur',): (296.84795632844396, 295.81002647635574),
    ('maxContinuousDrawdownFraction',): (0.1546855892099926, 0.16158828406878523),
    ('maxContinuousDrawdownPeakEur',): (351.16869242891306, 352.8219141687479),
    ('maxFavorableEquityEur',): (351.16869242891306, 352.8219141687479),
    ('monthEndEquityEur', '2024-11'): (298.4288063415831, 297.3908764894948),
    ('monthEndEquityEur', '2024-12'): (298.0776605330478, 297.03973068095956),
    ('multiFamilySignals', 'admittedNetPositiveSignals'): (5101, 5107),
    ('multiFamilySignals', 'countsByFamily', 'CAUSAL_COMPACT_ALPHA'): (5101, 5107),
    ('multiFamilySignals', 'countsByTimeframe', 'H12'): (1824, 1846),
    ('multiFamilySignals', 'countsByTimeframe', 'H24'): (1692, 1687),
    ('multiFamilySignals', 'countsByTimeframe', 'H48'): (1585, 1574),
    ('multiFamilySignals', 'executedEntriesByFamily', 'CAUSAL_COMPACT_ALPHA'): (108, 102),
    ('multiFamilySignals', 'executedEntriesByTimeframe', 'H12'): (40, 38),
    ('multiFamilySignals', 'executedEntriesByTimeframe', 'H24'): (37, 35),
    ('multiFamilySignals', 'executedEntriesByTimeframe', 'H48'): (31, 29),
    ('multiFamilySignals', 'totalRawSignals'): (5101, 5107),
    ('netEur',): (-1.922339466952214, -2.9602693190404588),
    ('shadowReplay', 'effectiveObservations'): (499.9752098064174, 499.9755058052893),
    ('shadowReplay', 'enqueuedEpisodes'): (5101, 5107),
    ('shadowReplay', 'maturedEpisodes'): (4951, 4957),
    ('shadowReplay', 'meanNetShadowBps'): (-38.95776272910968, -16.462276303154013),
    ('shadowReplay', 'positiveNetShadowRate'): (0.4734397091496667, 0.47468226750050435),
    ('shadowReplay', 'residualVarianceBps2'): (80229.1846106708, 79669.98667597059),
    ('signalsMature',): (5101, 5107),
    ('signalsPositiveScore',): (5101, 5107),
    ('slippageEur',): (0.7776688924579485, 0.7264737686330974),
    ('spreadCostEur',): (1.5639198174021136, 1.4619434245977272),
    ('stopExits',): (59, 57),
    ('stopFillBeyondStopEur',): (3.8545857370540944, 4.036537462408141),
    ('swapEur',): (-0.35040971656004527, -0.3552132649116519),
    ('totalAdmissionDecisions',): (5101, 5107),
    ('totalReconciledCycles',): (130, 124),
    ('trackAPrA1', 'ddConservativeEnvelopeMax'): (0.1546855892099926, 0.16158828406878523),
    ('trackAPrA1', 'ddExactSimultaneousMax'): (0.1546318815951773, 0.16153482811236428),
    ('trackAPrA1', 'ddPeakOnExactPathEur'): (351.16869242891306, 352.8219141687479),
    ('trackAPrA1', 'shadowCalibratorFeedSkipped'): (4951, 4957),
    ('trackAPrA1', 'shadowRlsAcceptedUpdates'): (4951, 4957),
    ('trackAPrA2ExecutiveAuthority', 'admittedSignals'): (6176, 6182),
    ('trackAPrA2ExecutiveAuthority', 'decisionDigestSha256'): ('8a107afb719c2ff04941c21ad54eac832fdce0bf382d228bfbc486f068260cf3', '6b3bdd88df43baccdb45b2190e1985f12fc18a2972e336bd8d9c52931a6d2747'),
    ('trackAPrA2ExecutiveAuthority', 'notExecutableUniverseRejects'): (11204, 11228),
    ('val8Governance', 'adapterSoftDemoteRejects'): (129, 101),
    ('val8Governance', 'calibratorTotalObserved'): (108, 102),
    ('val8Governance', 'ddThrottleActiveSteps'): (301, 557),
    ('val8Governance', 'minWclCapMultiplierObserved'): (0.9565301967842554, 0.9358193618619067),
}


def _leaf_diffs(base, head, path=()):
    """Exact leaf differences between two JSON values: list of (path, base_value, head_value)."""
    if isinstance(base, dict) and isinstance(head, dict):
        out = []
        for k in sorted(set(base) | set(head)):
            if k not in base or k not in head:
                out.append((path + (k,), base.get(k, "<MISSING>"), head.get(k, "<MISSING>")))
            else:
                out.extend(_leaf_diffs(base[k], head[k], path + (k,)))
        return out
    if isinstance(base, list) and isinstance(head, list):
        if len(base) != len(head):
            return [(path, "<LIST_LEN_%d>" % len(base), "<LIST_LEN_%d>" % len(head))]
        out = []
        for i, (x, y) in enumerate(zip(base, head)):
            out.extend(_leaf_diffs(x, y, path + (i,)))
        return out
    if base != head or type(base) is not type(head):
        return [(path, base, head)]
    return []


# sha256 exact pentru fisierele CompactAlpha cycles.csv si equity_daily.csv: (baseline efcc1a0c, head FloorGuard A).
FLOORGUARD_A_W1B_COMPACTALPHA_FILE_SHA256 = {
    "cycles.csv": ("c333d4aaaf0a3be9313c8006d1147eaea10e2d7c0f95604ebd1d1bc62d28f322",
                   "08bb7954301bd6771d5315e64c9a4c88bbf348fe2d4015a39b4b12a23738023f"),
    "equity_daily.csv": ("7fe7a8ca156c1e0e347841510f69af6a43c91183bb03052aeec918e6aeccd4ef",
                         "1e6a4db967fd39bdd745365b934f2a801e41e5e0caab7394cf3e17e11923c6be"),
}


def floorguard_a_w1b_exception_applies(mode, name, base_bytes, head_bytes):
    """True only for CompactAlpha: native_summary.json with exactly the declared leaf diffs, or cycles.csv /
    equity_daily.csv whose baseline AND head sha256 equal the declared values. Anything else is rejected."""
    if mode != "CompactAlpha":
        return False
    if name == "native_summary.json":
        return floorguard_a_w1b_summary_exception_applies(mode, name, base_bytes, head_bytes)
    exp = FLOORGUARD_A_W1B_COMPACTALPHA_FILE_SHA256.get(name)
    if exp is None:
        return False
    return (hashlib.sha256(base_bytes).hexdigest() == exp[0]
            and hashlib.sha256(head_bytes).hexdigest() == exp[1])


def floorguard_a_w1b_summary_exception_applies(mode, name, base_bytes, head_bytes):
    """True only for CompactAlpha / native_summary.json when the differing leaves are exactly the declared FloorGuard A set."""
    if mode != "CompactAlpha" or name != "native_summary.json":
        return False
    try:
        base = json.loads(base_bytes.decode("utf-8"))
        head = json.loads(head_bytes.decode("utf-8"))
    except (UnicodeDecodeError, ValueError):
        return False
    diffs = _leaf_diffs(base, head)
    if len(diffs) != len(FLOORGUARD_A_W1B_COMPACTALPHA_SUMMARY_DIFFS):
        return False
    for path, b, h in diffs:
        exp = FLOORGUARD_A_W1B_COMPACTALPHA_SUMMARY_DIFFS.get(path)
        if exp is None or type(b) is not type(exp[0]) or type(h) is not type(exp[1]) or b != exp[0] or h != exp[1]:
            return False
    return True


def _dotnet():
    return shutil.which("dotnet") or "/workspace/tools/dotnet/dotnet"


def _build(project_dir: Path, out: Path):
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    p = subprocess.run([_dotnet(), "build", str(project_dir), "-c", "Release", "-p:TreatWarningsAsErrors=true", "-o", str(out), "-nologo"],
                       env=env, capture_output=True, text=True)
    if p.returncode != 0:
        raise RuntimeError("build failed: " + p.stdout[-2000:])
    return out / "Wave2Eval.dll"


class Wave1BCalibratorConvergence(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="w1bcal-"))
        recs = T.gen_records(days=DAYS, seed=11)
        T.write_ticks(cls.tmp / "ticks.bin.gz", recs)
        cls.h1, cls.m5 = cls.tmp / "h1.csv", cls.tmp / "m5.csv"
        ev.aggregate_ticks([cls.tmp / "ticks.bin.gz"], T.SY, cls.h1, cls.m5)
        cls.terms = cls.tmp / "terms.json"
        T.norm_file(cls.terms, T.custody_terms())
        cls.dll = _build(ROOT / "research" / "wave2eval", cls.tmp / "bin-w1b")
        # The baseline is built from git objects of BASE_REF (Core + Wave2Eval) in a temporary tree, so the baseline
        # Wave2Eval links the baseline Mxm.Core (the calibrator itself changed in this PR).
        cls.base_root = cls.tmp / "baseline-tree"
        cls.base_root.mkdir()
        archive = subprocess.run(["git", "-C", str(ROOT), "archive", BASE_REF, "src/Mxm.Core", "research/wave2eval", "Directory.Build.props",
                                  "global.json"], capture_output=True)
        if archive.returncode != 0:  # optional root files may not exist at BASE_REF
            archive = subprocess.run(["git", "-C", str(ROOT), "archive", BASE_REF, "src/Mxm.Core", "research/wave2eval"], capture_output=True, check=True)
        subprocess.run(["tar", "-x", "-C", str(cls.base_root)], input=archive.stdout, check=True)
        cls.base_dll = _build(cls.base_root / "research" / "wave2eval", cls.tmp / "bin-baseline")
        cls.runs = {}
        for mode in MODES:
            cls.runs[(mode, "base")] = cls._run(cls.base_dll, mode, "base", {})
            cls.runs[(mode, "absent")] = cls._run(cls.dll, mode, "absent", {})
            cls.runs[(mode, "false")] = cls._run(cls.dll, mode, "false", {FLAG: False})
            cls.runs[(mode, "on")] = cls._run(cls.dll, mode, "on", {FLAG: True})
        cls.runs[("CompactAlpha", "invalid")] = cls._run(cls.dll, "CompactAlpha", "invalid", {FLAG: "yes"})
        cls.runs[("CompactAlpha", "r1off")] = cls._run(cls.dll, "CompactAlpha", "r1off", {FLAG: True, R1_FLAG: False})

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    @classmethod
    def _run(cls, dll, mode, variant, extra):
        out = cls.tmp / ("out-%s-%s" % (mode, variant))
        cfg = cls.tmp / ("cfg-%s-%s.json" % (mode, variant))
        body = {"initialCapitalEur": 300, "nonCanonical": False, "slippageBpsPerSide": 0.5, "requireMature": False,
                "tradeFromMs": T.START + 30 * T.DAY, "endMs": T.START + DAYS * T.DAY, "dataLabel": "SYNTHETIC_TEST",
                "projectCurrentTariffBackward": True, "signalEngineMode": mode}
        body.update(extra)
        cfg.write_text(json.dumps(body))
        cmd = [_dotnet(), str(dll), "--h1", str(cls.h1), "--m5", str(cls.m5), "--terms", str(cls.terms), "--config", str(cfg), "--out", str(out)]
        p = subprocess.run(cmd, capture_output=True, text=True)
        return {"rc": p.returncode, "out": out, "stdout": p.stdout[-1500:] + p.stderr[-1500:]}

    def _summary(self, run):
        return json.loads((run["out"] / "native_summary.json").read_text())

    def test_default_off_byte_identical_to_main(self):
        for mode in MODES:
            base = self.runs[(mode, "base")]
            self.assertEqual(base["rc"], 0, (mode, base["stdout"]))
            for variant in ("absent", "false"):
                r = self.runs[(mode, variant)]
                self.assertEqual(r["rc"], 0, (mode, variant, r["stdout"]))
                for name in NATIVE_FILES:
                    if filecmp.cmp(base["out"] / name, r["out"] / name, shallow=False):
                        continue
                    # FloorGuard varianta A: exceptie explicita, doar CompactAlpha, doar diferentele / sha256 declarate exact.
                    self.assertTrue(floorguard_a_w1b_exception_applies(
                        mode, name, (base["out"] / name).read_bytes(), (r["out"] / name).read_bytes()), (mode, variant, name))
                s = self._summary(r)
                self.assertNotIn("remediationWave1bCalibrator", s, (mode, variant))
                self.assertNotIn("remediationR1", s, (mode, variant))

    def test_flag_on_runs_and_declares_scope(self):
        for mode in MODES:
            r = self.runs[(mode, "on")]
            self.assertEqual(r["rc"], 0, (mode, r["stdout"]))
            s = self._summary(r)
            tel = s["remediationWave1bCalibrator"]
            self.assertTrue(tel["enabled"])
            self.assertTrue(tel["decisionChanging"])
            self.assertFalse(tel["riskLimitsChanged"])
            self.assertEqual(tel["economicVerdict"], "UNDEMONSTRATED")
            self.assertEqual(tel["shrinkMode"], "SingleShrinkKish")
            self.assertEqual(tel["idleDecayMode"], "PerCellHorizon")
            self.assertEqual(tel["decayLambda"], 0.96)
            self.assertEqual(tel["uncertaintyZ"], 0.25)
            self.assertEqual(tel["priorPseudoCount"], 20.0)
            self.assertEqual(tel["idleDecayUnparsedTimeframe"], 0, mode)
            self.assertTrue(s["remediationR1"]["enabled"], mode)  # complete-cycle feed implied

    def test_flag_on_end_to_end_wiring(self):
        """F3 / F6 (audit PR #1299): non-trivial end-to-end witnesses of every Program.cs hook on the synthetic ON runs
        (replaces the trivially-true "0 >= 0" assertions). Kills M2b (AlignRegime hook removed), M3d (AdvanceClock hook removed),
        M5c (extra calibrator update in ReducePartial) and M5d (r1Flags.Apply bypassed); audit @329feaae: N6 (F4 veto hook removed)
        and N8 (r1Flags.Apply called but its result discarded: the calibrator would learn the residual leg)."""
        partials = 0
        for mode in MODES:
            s = self._summary(self.runs[(mode, "on")])
            tel, r1 = s["remediationWave1bCalibrator"], s["remediationR1"]
            closes = int(r1["closesObserved"])  # HARD21-eligible final closes that reached the calibrator feed (R1 Apply)
            vetoed = int(tel["observationsVetoedMissingEntryRegime"]) + int(tel["observationsVetoedInvalidCompleteCycle"])
            # regime alignment (M2b): every HARD21 close is aligned to its entry regime
            self.assertGreater(tel["closesAligned"], 0, mode)
            self.assertEqual(tel["closesAligned"] + tel["closesWithoutEntryRegime"], closes, mode)
            self.assertEqual(tel["closesWithoutEntryRegime"], 0, mode)
            self.assertGreater(tel["entryRegimesFromDecision"], 0, mode)
            self.assertGreaterEqual(tel["entryRegimesBound"], tel["closesAligned"], mode)
            # complete cycle = exactly ONE calibrator observation per HARD21 close (M5c, M5d), fail-closed vetoes accounted (F4)
            self.assertGreater(closes, 0, mode)
            self.assertEqual(int(tel["calibratorTotalObserved"]), closes - vetoed, mode)
            self.assertEqual(int(r1["invalidObservationsKeptLegacy"]), 0, mode)
            self.assertEqual(vetoed, 0, mode)
            partials += int(r1["closesWithPartials"])
            # causal decision clock (M3d): advanced at every calibrated decision, never behind it
            self.assertGreater(tel["decisionsCalibrated"], 0, mode)
            self.assertEqual(tel["clockAdvances"], tel["decisionsCalibrated"], mode)
            self.assertEqual(tel["decisionsClockBehindDecision"], 0, mode)
            # real idle decay happens (at update and at decision) and the F1 policy is declared
            self.assertGreater(tel["idleDecayApplications"], 0, mode)
            self.assertGreater(tel["decisionsIdleDecayed"], 0, mode)
            self.assertEqual(tel["idleDecayedCellWarmupPolicy"],
                             "ACCUMULATED_UNDECAYED_EVIDENCE_WEIGHT_PERSISTS_THROUGH_UPDATES_FAIL_CLOSED_TO_PRIOR")
            # F4-R / N6 (audit @329feaae): the F4 veto hook is reached once per calibrator feed point (deleting it -> 0 checks)
            self.assertEqual(int(tel["observationVetoChecks"]), closes, mode)
            self.assertEqual(int(tel["observationsFed"]), closes - vetoed, mode)
            # F6-R / N8: the calibrator learns the R1 COMPLETE-cycle gross, not the residual leg (Apply result discarded -> mismatch)
            fed, acc = float(tel["fedR1AppliedGrossBpsSum"]), float(tel["calibratorAcceptedRealizedGrossBpsSum"])
            self.assertAlmostEqual(acc, fed, delta=1e-6 * max(1.0, abs(fed)), msg=mode)
            if int(r1["closesWithPartials"]) > 0:
                self.assertNotEqual(float(r1["meanGrossDeltaBpsOnPartialCycles"]), 0.0, mode)  # complete != residual on these cycles
        self.assertGreater(partials, 0)  # real cycles with partial REDUCE legs are exercised
        self.assertGreater(int(self._summary(self.runs[("CompactAlpha", "on")])["remediationR1"]["closesWithPartials"]), 0)

    def test_flag_on_preserves_risk_certification(self):
        for mode in MODES:
            s = self._summary(self.runs[(mode, "on")])
            self.assertLess(float(s["maxContinuousDrawdownFraction"]), 0.30, mode)
            self.assertEqual(int(s["drawdownBreachEventsAtOrAbove30Pct"]), 0, mode)

    def test_invalid_flag_or_r1_off_fails_closed(self):
        self.assertNotEqual(self.runs[("CompactAlpha", "invalid")]["rc"], 0)
        self.assertNotEqual(self.runs[("CompactAlpha", "r1off")]["rc"], 0)


class FloorGuardAWave1BExceptionNegatives(unittest.TestCase):
    """Teste negative pentru exceptia FloorGuard A din Wave 1B (audit: team/internal-audit-pr1323-a718b859-binding.md sha256:c3df66c71de2c530a7b9c7a00d571e25fffb2693920935f963d628fc00aa204a).
    Refolosesc rularile clasei Wave 1B; orice diferenta in afara listei exacte trebuie sa fie respinsa."""

    @classmethod
    def setUpClass(cls):
        Wave1BCalibratorConvergence.setUpClass()

    @classmethod
    def tearDownClass(cls):
        Wave1BCalibratorConvergence.tearDownClass()

    @staticmethod
    def _bytes(mode, variant, name):
        return (Wave1BCalibratorConvergence.runs[(mode, variant)]["out"] / name).read_bytes()

    @staticmethod
    def _set(doc, path, value):
        cur = doc
        for k in path[:-1]:
            cur = cur[k]
        cur[path[-1]] = value

    def test_control_declared_compactalpha_summary_difference_is_accepted(self):
        base = self._bytes("CompactAlpha", "base", "native_summary.json")
        for variant in ("absent", "false"):
            self.assertTrue(floorguard_a_w1b_summary_exception_applies(
                "CompactAlpha", "native_summary.json", base, self._bytes("CompactAlpha", variant, "native_summary.json")))

    def test_negative_compactalpha_field_outside_list_is_rejected(self):
        base = self._bytes("CompactAlpha", "base", "native_summary.json")
        head = json.loads(self._bytes("CompactAlpha", "absent", "native_summary.json"))
        self._set(head, ("initialCapitalEur",), head["initialCapitalEur"] + 1)
        self.assertFalse(floorguard_a_w1b_summary_exception_applies(
            "CompactAlpha", "native_summary.json", base, json.dumps(head).encode("utf-8")))

    def test_negative_compactalpha_listed_field_with_other_value_is_rejected(self):
        base = self._bytes("CompactAlpha", "base", "native_summary.json")
        head = json.loads(self._bytes("CompactAlpha", "absent", "native_summary.json"))
        self._set(head, ("admittedEntries",), 101)
        self.assertFalse(floorguard_a_w1b_summary_exception_applies(
            "CompactAlpha", "native_summary.json", base, json.dumps(head).encode("utf-8")))

    def test_negative_other_family_summary_difference_is_rejected(self):
        for mode in ("MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown"):
            base = json.loads(self._bytes(mode, "base", "native_summary.json"))
            head = json.loads(self._bytes(mode, "absent", "native_summary.json"))
            self._set(head, ("admittedEntries",), 102)
            self._set(base, ("admittedEntries",), 108)
            self.assertFalse(floorguard_a_w1b_summary_exception_applies(
                mode, "native_summary.json", json.dumps(base).encode("utf-8"), json.dumps(head).encode("utf-8")), mode)

    def test_control_declared_compactalpha_cycles_and_equity_are_accepted(self):
        for name in ("cycles.csv", "equity_daily.csv"):
            for variant in ("absent", "false"):
                self.assertTrue(floorguard_a_w1b_exception_applies(
                    "CompactAlpha", name, self._bytes("CompactAlpha", "base", name), self._bytes("CompactAlpha", variant, name)), (name, variant))

    def test_negative_compactalpha_cycles_one_byte_changed_is_rejected(self):
        base = self._bytes("CompactAlpha", "base", "cycles.csv")
        head = bytearray(self._bytes("CompactAlpha", "absent", "cycles.csv"))
        head[-2] = head[-2] ^ 0x01
        self.assertFalse(floorguard_a_w1b_exception_applies("CompactAlpha", "cycles.csv", base, bytes(head)))
        base2 = bytearray(base)
        base2[-2] = base2[-2] ^ 0x01
        self.assertFalse(floorguard_a_w1b_exception_applies(
            "CompactAlpha", "cycles.csv", bytes(base2), self._bytes("CompactAlpha", "absent", "cycles.csv")))

    def test_negative_compactalpha_equity_one_byte_changed_is_rejected(self):
        head = bytearray(self._bytes("CompactAlpha", "absent", "equity_daily.csv"))
        head[-2] = head[-2] ^ 0x01
        self.assertFalse(floorguard_a_w1b_exception_applies(
            "CompactAlpha", "equity_daily.csv", self._bytes("CompactAlpha", "base", "equity_daily.csv"), bytes(head)))

    def test_negative_compactalpha_extra_differing_file_is_rejected(self):
        base = self._bytes("CompactAlpha", "base", "cycles.csv")
        head = self._bytes("CompactAlpha", "absent", "cycles.csv")
        for name in ("extra_report.csv", "native_summary_copy.json", "cycles.csv.bak"):
            self.assertFalse(floorguard_a_w1b_exception_applies("CompactAlpha", name, base, head), name)

    def test_negative_other_family_cycles_and_equity_are_rejected(self):
        for mode in ("MacroMicroArm1MacroDir", "IntradayC3TrendM15Cooldown"):
            for name in ("cycles.csv", "equity_daily.csv"):
                self.assertFalse(floorguard_a_w1b_exception_applies(
                    mode, name, self._bytes("CompactAlpha", "base", name), self._bytes("CompactAlpha", "absent", name)), (mode, name))


if __name__ == "__main__":
    unittest.main()
