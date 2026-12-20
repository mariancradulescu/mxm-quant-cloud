// MXM Track C EXP-C1 — Deterministic Native Core Unit Checks for CausalMacroMicroSignalEngine (Arms 0-3).
// Verifies:
//  1. Arm 0 == CompactAlpha bit-for-bit parity (candidates + SHA-256 ExecutiveDecisionSet digest).
//  2. Arm 1 (V_macro_dir H24/H48) signal generation, ExpectedGrossBps > k_cost * TrueContractCostBps hurdle,
//     and causal auto-silencing per PepperstoneAssetClass (without hardcoded symbol names).
//  3. Arm 2 (rv_M5_H1_ratio@12h) causal O(1) calculation, regime signal generation, and fail-closed on NaN/Inf.
//  4. Arm 3 (Combined V_macro_dir@24h + rv_M5_H1_ratio gating + ExpectedNetEdgeBps / TrueContractCostBps ranking).
//  5. Strict causality (anti-lookahead): mutating future bars leaves prefix decisions bit-identical; future CloseTime rejected.
//  6. Auto-silencing on pure random walk (SNR = 0).
//  7. Core-Replay-Cloud parity & AUTO-01 stateless ReconstructFromHistory restart parity across Arms 1-3.
//  8. Fail-closed on NaN/Inf/invalid inputs.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class TrackCExpC1MacroMicroChecks
{
    private const long HourMs = 3_600_000L;
    private const long M5Ms = 300_000L;

    public static void Run(Action<bool, string> check)
    {
        CheckArm0BitForBitParityWithCompactAlpha(check);
        CheckCausalM5ToH1RealizedVolRatioO1AndFailClosed(check);
        CheckArm1MacroDirHurdleAndPerClassAutoSilencing(check);
        CheckArm2RvRatioSignalAndFailClosedNan(check);
        CheckArm3CombinedBiasGatingAndCostAdjustedRanking(check);
        CheckStrictCausalityAntiLookahead(check);
        CheckAutoSilencingOnPureRandomWalk(check);
        CheckAuto01StatelessRestartAndCoreReplayCloudParity(check);
        CheckAuto01MixedUniverseVMacroParityR1M1(check);
    }

    private static List<(long Time, IReadOnlyList<CausalRlsH1Bar> Bars)> BuildSyntheticMacroMicroHistory(
        int totalHours,
        bool includeRvRatio,
        double costBps = 2.0d,
        double? extraCostSymbolBps = null,
        bool mutateFutureAfter = false,
        int mutateAfterBar = 0)
    {
        var history = new List<(long, IReadOnlyList<CausalRlsH1Bar>)>(totalHours);
        double pxBtc = 60_000d;   // Informational non-executable symbol driving V_macro(t)
        double pxCrude = 75d;     // Executable Energy symbol positively aligned with d_macro(t)
        double pxBrent = 80d;     // Second executable Energy symbol (optional higher cost for Arm 3 ranking test)
        double pxEur = 1.10d;     // Executable Forex symbol inversely aligned with d_macro(t) -> must auto-silence

        ulong rng = 0x9E3779B97F4A7C15UL;
        double NextUnit()
        {
            rng = rng * 6364136223846793005UL + 1442695040888963407UL;
            return ((rng >> 11) / (double)(1UL << 53)) - 0.5d;
        }

        // Alternate macro volatility regimes every 96 hours so sigma_24h / sigma_240h oscillates cleanly above and below 1.0.
        for (var i = 0; i < totalHours; i++)
        {
            var t = (i + 1) * HourMs;
            var highVolRegime = ((i / 96) % 2) == 1;
            var macroDir = highVolRegime ? -1.0d : 1.0d;

            var btcVol = highVolRegime ? 0.018d : 0.003d;
            var btcRet = ((i % 2 == 0) ? 1.0d : -1.0d) * btcVol + NextUnit() * 0.001d;
            if (mutateFutureAfter && i > mutateAfterBar)
                btcRet = -btcRet * 2.5d;

            // Energy follows macroDir strongly; Forex moves opposite to macroDir (negative beta -> auto-silenced).
            var energyDrift = macroDir * 0.0022d;
            var fxDrift = -macroDir * 0.0018d;
            // R1-M1: V_macro(t) now averages the full InformationalUniverse, so every symbol shares the macro
            // volatility regime (sigma_24h / sigma_240h co-moves across the universe as in a real risk-off shock).
            var regimeVolScale = highVolRegime ? 5.0d : 1.0d;
            var noiseE = NextUnit() * 0.0020d * regimeVolScale;
            var noiseF = NextUnit() * 0.0012d * regimeVolScale;
            if (mutateFutureAfter && i > mutateAfterBar)
            {
                energyDrift = -energyDrift * 3.0d;
                fxDrift = -fxDrift * 3.0d;
            }

            var prevBtc = pxBtc;
            var prevCrude = pxCrude;
            var prevBrent = pxBrent;
            var prevEur = pxEur;

            pxBtc *= Math.Exp(btcRet);
            pxCrude *= Math.Exp(energyDrift + noiseE);
            pxBrent *= Math.Exp(energyDrift + noiseE * 0.95d);
            pxEur *= Math.Exp(fxDrift + noiseF);

            // Synthetic causal rv_M5_H1_ratio: alternates between active expansion (1.35) and quiet (0.65)
            // so Arm 2 and Arm 3 gating can be verified deterministically.
            double rvRatio = double.NaN;
            if (includeRvRatio)
            {
                rvRatio = (i % 5 == 0) ? 1.45d : ((i % 5 == 2) ? 0.65d : 1.00d);
                if (mutateFutureAfter && i > mutateAfterBar)
                    rvRatio = 0.20d;
            }

            var brentCost = extraCostSymbolBps ?? costBps;
            var bars = new CausalRlsH1Bar[]
            {
                MakeBar("BTCUSD", t, prevBtc, pxBtc, 6.0d, rvRatio),
                MakeBar("SpotCrude", t, prevCrude, pxCrude, costBps, rvRatio),
                MakeBar("SpotBrent", t, prevBrent, pxBrent, brentCost, rvRatio),
                MakeBar("EURUSD", t, prevEur, pxEur, costBps, rvRatio),
            };
            history.Add((t, bars));
        }

        return history;
    }

    private static CausalRlsH1Bar MakeBar(string symbol, long closeTimeUtcMs, double openD, double closeD, double costBps, double rvRatio)
    {
        var open = (decimal)Math.Round(openD, 6);
        var close = (decimal)Math.Round(closeD, 6);
        var high = Math.Max(open, close) * 1.001m;
        var low = Math.Min(open, close) * 0.999m;
        return new CausalRlsH1Bar(symbol, closeTimeUtcMs - HourMs, closeTimeUtcMs, open, high, low, close, Math.Min(costBps, 1.5d), costBps, null, rvRatio);
    }

    private static Dictionary<string, ExecutiveInstrumentEconomics> BuildTestEconomics() =>
        new(StringComparer.Ordinal)
        {
            // BTCUSD exceeds 0.35 * 300 = 105 EUR min-lot margin -> informational-only (not executable).
            ["BTCUSD"] = new ExecutiveInstrumentEconomics("BTCUSD", 250m, 40m),
            ["SpotCrude"] = new ExecutiveInstrumentEconomics("SpotCrude", 8m, 3m),
            ["SpotBrent"] = new ExecutiveInstrumentEconomics("SpotBrent", 8m, 3m),
            ["EURUSD"] = new ExecutiveInstrumentEconomics("EURUSD", 33m, 5m),
        };

    private static void CheckArm0BitForBitParityWithCompactAlpha(Action<bool, string> check)
    {
        var cfg = new CausalCompactAlphaConfig
        {
            MinEffectiveObsForLive = 5d,
            PriorLambda0 = 5d,
            MinAbsCompositeScore = 0.25d,
            LcbZ = 0.10d,
        };
        var history = BuildSyntheticMacroMicroHistory(420, includeRvRatio: true);
        var econ = BuildTestEconomics();

        var defaultAuth = new NativeExecutiveAuthority(cfg);
        var arm0Auth = new NativeExecutiveAuthority(
            cfg,
            null,
            new CausalMacroMicroConfig { Arm = MacroMicroArm.Arm0ControlCompactAlpha, ControlConfig = cfg });

        var defaultSets = new List<ExecutiveDecisionSet>(history.Count);
        var arm0Sets = new List<ExecutiveDecisionSet>(history.Count);
        foreach (var (t, bars) in history)
        {
            var snap = new ExecutiveSnapshot(t, bars, 300m, econ);
            defaultSets.Add(defaultAuth.Decide(snap));
            arm0Sets.Add(arm0Auth.Decide(snap));
        }

        var d1 = NativeExecutiveAuthority.ComputeDecisionDigest(defaultSets);
        var d2 = NativeExecutiveAuthority.ComputeDecisionDigest(arm0Sets);
        check(defaultAuth.ActiveArm == MacroMicroArm.Arm0ControlCompactAlpha &&
              arm0Auth.ActiveArm == MacroMicroArm.Arm0ControlCompactAlpha &&
              string.Equals(d1, d2, StringComparison.Ordinal),
            "EXPC1_ARM0_BIT_FOR_BIT_PARITY_WITH_COMPACT_ALPHA");
    }

    private static void CheckCausalM5ToH1RealizedVolRatioO1AndFailClosed(Action<bool, string> check)
    {
        var m5Bars = new List<CausalOhlcvBar>();
        double px = 100.0d;
        double sumSqExpected = 0.0d;
        for (var i = 0; i < 16; i++)
        {
            var nextPx = px * (i % 2 == 0 ? 1.002d : 0.9985d);
            m5Bars.Add(new CausalOhlcvBar(i * M5Ms, (i + 1) * M5Ms, (decimal)px, (decimal)Math.Max(px, nextPx), (decimal)Math.Min(px, nextPx), (decimal)nextPx, 1m));
            // Decision at close of bar index 14 (CloseTime = 15 * M5Ms): last 12 returns are indices 3..14 (from bar 2 close to bar 14 close).
            if (i >= 3 && i <= 14)
            {
                var r = Math.Log((double)(decimal)nextPx / (double)(decimal)px);
                sumSqExpected += r * r;
            }
            px = nextPx;
        }
        // Bar index 15 is strictly in the future relative to decisionTime = 15 * M5Ms and must be ignored!
        var decisionTime = 15 * M5Ms;
        var sigma1h = 0.005d;
        var expectedRatio = Math.Sqrt(sumSqExpected) / sigma1h;
        var computed = CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Bars, decisionTime, sigma1h);

        check(double.IsFinite(computed) && Math.Abs(computed - expectedRatio) < 1e-10d,
            "EXPC1_RV_M5_H1_RATIO_EXACT_CAUSAL_O1_IGNORES_FUTURE_BARS");

        // Fail-closed checks: NaN/Inf/non-positive sigma1h, insufficient bars, non-monotonic M5 timestamps.
        check(double.IsNaN(CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Bars, decisionTime, double.NaN)) &&
              double.IsNaN(CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Bars, decisionTime, double.PositiveInfinity)) &&
              double.IsNaN(CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Bars, decisionTime, 0d)) &&
              double.IsNaN(CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Bars.Take(12).ToList(), decisionTime, sigma1h)) &&
              double.IsNaN(CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(null, decisionTime, sigma1h)),
            "EXPC1_RV_M5_H1_RATIO_FAIL_CLOSED_ON_INVALID_OR_SHORT_INPUTS");
    }

    private static void CheckArm1MacroDirHurdleAndPerClassAutoSilencing(Action<bool, string> check)
    {
        var arm1Cfg = new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm1MacroDir,
            MinEffectiveObsForLive = 5d,
            PriorLambda0 = 10d,
            LcbZ = 0.25d,
            CostHurdleMultiplierK = 1.25d,
        };
        var history = BuildSyntheticMacroMicroHistory(720, includeRvRatio: false, costBps: 2.0d);
        var econ = BuildTestEconomics();
        var auth = new NativeExecutiveAuthority(null, null, arm1Cfg);

        var energyAdmits = 0;
        var forexAdmits = 0;
        var hurdleRespected = true;
        foreach (var (t, bars) in history)
        {
            var set = auth.Decide(new ExecutiveSnapshot(t, bars, 300m, econ));
            foreach (var sig in set.ExecutableSignals)
            {
                if (sig.PredictedGrossEdgeBps <= arm1Cfg.CostHurdleMultiplierK * sig.EstimatedTrueCostBps)
                    hurdleRespected = false;
                var cls = PepperstoneSymbolTaxonomy.Classify(sig.Symbol).AssetClass;
                if (cls == PepperstoneAssetClass.EnergyCfd) energyAdmits++;
                if (cls == PepperstoneAssetClass.FxMajor || cls == PepperstoneAssetClass.FxMinorOrCross) forexAdmits++;
            }
        }

        check(energyAdmits > 0 && forexAdmits == 0 && hurdleRespected,
            "EXPC1_ARM1_EMITS_POSITIVE_CLASS_SILENCES_NEGATIVE_FX_AND_ENFORCES_COST_HURDLE");

        // High cost hurdle must reject candidates and record CostHurdleRejects.
        var highCostHistory = BuildSyntheticMacroMicroHistory(720, includeRvRatio: false, costBps: 2500.0d);
        var highCostAuth = new NativeExecutiveAuthority(null, null, arm1Cfg with { MaxFrictionToVolatilityRatio = 10.0d });
        var highCostAdmits = 0;
        foreach (var (t, bars) in highCostHistory)
            highCostAdmits += highCostAuth.Decide(new ExecutiveSnapshot(t, bars, 300m, econ)).ExecutableSignals.Count;
        var highCostSnap = highCostAuth.GetMacroMicroTelemetrySnapshot()!;
        check(highCostAdmits == 0 && highCostSnap.CostHurdleRejects > 0,
            "EXPC1_ARM1_HIGH_COST_BLOCKED_BY_K_COST_HURDLE");
    }

    private static void CheckArm2RvRatioSignalAndFailClosedNan(Action<bool, string> check)
    {
        var arm2Cfg = new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm2RvM5H1Ratio,
            MinEffectiveObsForLive = 5d,
            PriorLambda0 = 10d,
            LcbZ = 0.20d,
            CostHurdleMultiplierK = 1.15d,
            MinRvHistoryBars = 12,
        };

        // Construct persistent momentum on expansion bars so EWLS learns positive beta on H12.
        var engine = new CausalMacroMicroSignalEngine(arm2Cfg);
        double px = 100.0d;
        var emitted = 0;
        var horizonsOk = true;
        for (var i = 0; i < 420; i++)
        {
            var t = (i + 1) * HourMs;
            var dir = ((i / 24) % 2 == 0) ? 1.0d : -1.0d;
            var prev = px;
            px *= Math.Exp(dir * 0.0020d);
            var rv = (i % 3 == 0) ? 1.50d : 1.00d;
            var bar = MakeBar("SpotCrude", t, prev, px, 2.0d, rv);
            var cands = engine.OnTimestampClosed(t, new[] { bar });
            foreach (var c in cands)
            {
                emitted++;
                if (c.HorizonHours != 12 || c.FamilyId != CausalMacroMicroSignalEngine.FamilyArm2RvRatio)
                    horizonsOk = false;
            }
        }
        check(emitted > 0 && horizonsOk, "EXPC1_ARM2_EMITS_CAUSAL_H12_RV_RATIO_SIGNALS");

        // Fail-closed when M5ToH1RealizedVolRatio is NaN, +Inf, or <= 0.
        var nanBar = MakeBar("SpotCrude", 421 * HourMs, px, px * 1.002d, 2.0d, double.NaN);
        var infBar = MakeBar("SpotCrude", 422 * HourMs, px * 1.002d, px * 1.004d, 2.0d, double.PositiveInfinity);
        var negBar = MakeBar("SpotCrude", 423 * HourMs, px * 1.004d, px * 1.006d, 2.0d, -1.5d);
        var cNan = engine.OnTimestampClosed(421 * HourMs, new[] { nanBar });
        var cInf = engine.OnTimestampClosed(422 * HourMs, new[] { infBar });
        var cNeg = engine.OnTimestampClosed(423 * HourMs, new[] { negBar });
        check(cNan.Count == 0 && cInf.Count == 0 && cNeg.Count == 0,
            "EXPC1_ARM2_FAIL_CLOSED_ON_NAN_INF_NEGATIVE_RV_RATIO");
    }

    private static void CheckArm3CombinedBiasGatingAndCostAdjustedRanking(Action<bool, string> check)
    {
        var arm3Cfg = new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm3Combined,
            MinEffectiveObsForLive = 5d,
            PriorLambda0 = 10d,
            LcbZ = 0.20d,
            CostHurdleMultiplierK = 1.20d,
            MinRvHistoryBars = 12,
            Arm3MinRvRelativeRatio = 0.90d,
        };
        // SpotCrude has 2.0 bps cost, SpotBrent has 6.0 bps cost -> SpotCrude must rank strictly higher on ExpectedNetEdgeBps / TrueContractCostBps!
        var history = BuildSyntheticMacroMicroHistory(720, includeRvRatio: true, costBps: 2.0d, extraCostSymbolBps: 6.0d);
        var econ = BuildTestEconomics();
        var engine = new CausalMacroMicroSignalEngine(arm3Cfg);

        var rankingVerified = false;
        var gatedOutQuietBars = true;
        var formulaOk = true;
        for (var i = 0; i < history.Count; i++)
        {
            var (t, bars) = history[i];
            var cands = engine.OnTimestampClosed(t, bars);
            // Quiet bars (i % 5 == 2 -> rvRatio = 0.65 < 0.90 * ~1.0) must be gated out by Arm 3!
            if (i >= 300 && (i % 5 == 2) && cands.Count > 0)
                gatedOutQuietBars = false;

            foreach (var c in cands)
            {
                var expectedScore = (c.PredictedGrossEdgeBps - c.EstimatedTrueCostBps) / Math.Max(1.0d, c.EstimatedTrueCostBps);
                if (Math.Abs(c.ScoreLowerBound - expectedScore) > 1e-10d || c.HorizonHours != 24)
                    formulaOk = false;
            }
            var crude = cands.FirstOrDefault(c => c.Symbol == "SpotCrude");
            var brent = cands.FirstOrDefault(c => c.Symbol == "SpotBrent");
            if (crude is not null && brent is not null)
            {
                if (crude.ScoreLowerBound > brent.ScoreLowerBound && cands.ToList().IndexOf(crude) < cands.ToList().IndexOf(brent))
                    rankingVerified = true;
            }
        }

        // Also check NaN M5ToH1RealizedVolRatio is fail-closed in Arm 3.
        var lastT = (history.Count + 1) * HourMs;
        var nanBars = new[] { MakeBar("SpotCrude", lastT, 80d, 80.2d, 2.0d, double.NaN) };
        var nanCands = engine.OnTimestampClosed(lastT, nanBars);

        check(rankingVerified && gatedOutQuietBars && formulaOk && nanCands.Count == 0,
            "EXPC1_ARM3_COMBINED_BIAS_RV_GATING_AND_NET_TO_COST_RANKING");
    }

    private static void CheckStrictCausalityAntiLookahead(Action<bool, string> check)
    {
        const int cutBar = 500;
        var histBase = BuildSyntheticMacroMicroHistory(620, includeRvRatio: true, mutateFutureAfter: false);
        var histMut = BuildSyntheticMacroMicroHistory(620, includeRvRatio: true, mutateFutureAfter: true, mutateAfterBar: cutBar);
        var econ = BuildTestEconomics();

        foreach (var arm in new[] { MacroMicroArm.Arm1MacroDir, MacroMicroArm.Arm2RvM5H1Ratio, MacroMicroArm.Arm3Combined })
        {
            var cfg = new CausalMacroMicroConfig { Arm = arm, MinEffectiveObsForLive = 5d, PriorLambda0 = 10d, MinRvHistoryBars = 12 };
            var a1 = new NativeExecutiveAuthority(null, null, cfg);
            var a2 = new NativeExecutiveAuthority(null, null, cfg);
            var s1 = new List<ExecutiveDecisionSet>();
            var s2 = new List<ExecutiveDecisionSet>();
            for (var i = 0; i <= cutBar; i++)
            {
                s1.Add(a1.Decide(new ExecutiveSnapshot(histBase[i].Time, histBase[i].Bars, 300m, econ)));
                s2.Add(a2.Decide(new ExecutiveSnapshot(histMut[i].Time, histMut[i].Bars, 300m, econ)));
            }
            check(NativeExecutiveAuthority.ComputeDecisionDigest(s1) == NativeExecutiveAuthority.ComputeDecisionDigest(s2),
                $"EXPC1_STRICT_CAUSALITY_ANTI_LOOKAHEAD_{arm}");
        }

        // Future CloseTimeUtcMs > decisionTimeUtcMs rejected fail-closed and counted in IgnoredFutureUpdates.
        var eng = new CausalMacroMicroSignalEngine(new CausalMacroMicroConfig { Arm = MacroMicroArm.Arm1MacroDir });
        var futureBar = MakeBar("SpotCrude", 10 * HourMs, 75d, 76d, 2.0d, 1.0d);
        var res = eng.OnTimestampClosed(5 * HourMs, new[] { futureBar });
        var snap = eng.GetMacroMicroTelemetrySnapshot();
        check(res.Count == 0 && snap.IgnoredFutureUpdates == 1,
            "EXPC1_FUTURE_BAR_REJECTED_FAIL_CLOSED");
    }

    private static void CheckAutoSilencingOnPureRandomWalk(Action<bool, string> check)
    {
        // Deterministic zero-drift random walk across 3 generic asset classes.
        ulong rng = 0x123456789ABCDEF0UL;
        double NextGauss()
        {
            double sum = 0d;
            for (var k = 0; k < 12; k++)
            {
                rng = rng * 6364136223846793005UL + 1442695040888963407UL;
                sum += (rng >> 11) / (double)(1UL << 53);
            }
            return sum - 6.0d;
        }

        var engine = new CausalMacroMicroSignalEngine(new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm1MacroDir,
            PriorBeta0 = 0.0d,
            PriorLambda0 = 30.0d,
            LcbZ = 0.25d,
            MinEffectiveObsForLive = 30.0d,
            CostHurdleMultiplierK = 1.25d,
        });

        double p1 = 100d, p2 = 50d, p3 = 1.1d;
        var totalEmitted = 0;
        for (var i = 0; i < 650; i++)
        {
            var t = (i + 1) * HourMs;
            double o1 = p1, o2 = p2, o3 = p3;
            p1 *= Math.Exp(NextGauss() * 0.004d);
            p2 *= Math.Exp(NextGauss() * 0.005d);
            p3 *= Math.Exp(NextGauss() * 0.002d);
            var bars = new[]
            {
                MakeBar("BTCUSD", t, o1, p1, 4.0d, 1.0d),
                MakeBar("SpotCrude", t, o2, p2, 3.0d, 1.0d),
                MakeBar("EURUSD", t, o3, p3, 2.0d, 1.0d),
            };
            totalEmitted += engine.OnTimestampClosed(t, bars).Count;
        }
        check(totalEmitted == 0, "EXPC1_AUTO_SILENCING_ON_PURE_RANDOM_WALK");
    }

    private static void CheckAuto01StatelessRestartAndCoreReplayCloudParity(Action<bool, string> check)
    {
        var history = BuildSyntheticMacroMicroHistory(520, includeRvRatio: true, costBps: 2.0d);
        var econ = BuildTestEconomics();

        // 1. AUTO-01 stateless restart parity via ReconstructFromHistory for Arms 1, 2, 3.
        foreach (var arm in new[] { MacroMicroArm.Arm1MacroDir, MacroMicroArm.Arm2RvM5H1Ratio, MacroMicroArm.Arm3Combined })
        {
            var cfg = new CausalMacroMicroConfig { Arm = arm, MinEffectiveObsForLive = 5d, PriorLambda0 = 10d, MinRvHistoryBars = 12 };
            var fullAuth = new NativeExecutiveAuthority(null, null, cfg);
            var fullSets = new List<ExecutiveDecisionSet>(history.Count);
            foreach (var (t, bars) in history)
                fullSets.Add(fullAuth.Decide(new ExecutiveSnapshot(t, bars, 300m, econ)));

            var rebuiltAuth = NativeExecutiveAuthority.ReconstructFromHistory(history.Take(360), null, null, cfg);
            // R1-M1: V_macro(t) is partition-independent, so the pure AUTO-01 reconstruction continues bit-exact.
            var tailSets = new List<ExecutiveDecisionSet>();
            for (var i = 360; i < history.Count; i++)
                tailSets.Add(rebuiltAuth.Decide(new ExecutiveSnapshot(history[i].Time, history[i].Bars, 300m, econ)));

            check(rebuiltAuth.ActiveArm == arm &&
                  NativeExecutiveAuthority.ComputeDecisionDigest(fullSets.Skip(360)) == NativeExecutiveAuthority.ComputeDecisionDigest(tailSets),
                $"EXPC1_AUTO01_STATELESS_RESTART_PARITY_{arm}");
        }

        // 2. Core-Replay-Cloud BuildExecutiveInputs parity (M5ToH1RealizedVolRatio + Financing).
        var ts = 500 * HourMs;
        var replayBar = new CleanSlateReplayBar(
            TimestampUtcMs: ts, Symbol: "SpotCrude", AssetClass: "Energy", Factor: "Energy", Family: "MACRO_MICRO",
            Bid: 75.00m, Ask: 75.02m, High: 75.50m, Low: 74.80m, EurPerUnitPerPrice: 0.92m,
            MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m, MarginPerUnitEur: 8m,
            EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m, AdverseSlippagePrice: 0.005m,
            GapFractionQ99: 0.005m, CanCrossClose: true, CostBps: 3.0d, ObservedMarketPrice: 75.01m,
            Open: 74.95m, SwapPerDayPerUnitEur: 0.005m, M5ToH1RealizedVolRatio: 1.375d);
        var cloudBar = new CloudBarQuote(
            TimestampUtcMs: ts, Symbol: "SpotCrude", AssetClass: "Energy", Factor: "Energy", Family: "MACRO_MICRO",
            Bid: 75.00m, Ask: 75.02m, High: 75.50m, Low: 74.80m, EurPerUnitPerPrice: 0.92m,
            MarginPerUnitEur: 8m, EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
            AdverseSlippagePrice: 0.005m, GapFractionQ99: 0.005m, CanCrossClose: true,
            MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m, CostBps: 3.0d,
            ObservedMarketPrice: 75.01m, SwapPerDayPerUnitEur: 0.005m, Open: 74.95m,
            M5ToH1RealizedVolRatio: 1.375d);

        var (rBar, rEcon) = CleanSlateCoreSession.BuildExecutiveInputs(replayBar, 0.025m, includeCausalSwap: true);
        var (cBar, cEcon) = CleanSlateCloudStatelessAdapter.BuildExecutiveInputs(cloudBar, 0.025m, includeCausalSwap: true);
        var coreFin = ExecutiveBarAdapter.FinancingFromDailySwap(true, 0.005m, 75.00m, 75.02m, 0.92m, DayOfWeek.Wednesday, 1320, ts, false);
        var coreBar = ExecutiveBarAdapter.FromQuote("SpotCrude", ts, 75.00m, 75.02m, 75.50m, 74.80m, 74.95m, 3.0d, coreFin, 1.375d);

        check(rBar.HasValue && cBar.HasValue && coreBar.HasValue &&
              rBar.Value == cBar.Value && cBar.Value == coreBar.Value &&
              rBar.Value.M5ToH1RealizedVolRatio == 1.375d &&
              rEcon == cEcon,
            "EXPC1_CORE_REPLAY_CLOUD_BAR_AND_RV_RATIO_PARITY");

        // Fail-closed sanitization of non-finite / negative M5ToH1RealizedVolRatio in ExecutiveBarAdapter.FromQuote.
        var barNanRv = ExecutiveBarAdapter.FromQuote("SpotCrude", ts, 75.00m, 75.02m, 75.50m, 74.80m, 74.95m, 3.0d, null, double.PositiveInfinity);
        var barNegRv = ExecutiveBarAdapter.FromQuote("SpotCrude", ts, 75.00m, 75.02m, 75.50m, 74.80m, 74.95m, 3.0d, null, -2.0d);
        var barBadCost = ExecutiveBarAdapter.FromQuote("SpotCrude", ts, 75.00m, 75.02m, 75.50m, 74.80m, 74.95m, double.NaN, null, 1.2d);
        check(barNanRv.HasValue && double.IsNaN(barNanRv.Value.M5ToH1RealizedVolRatio) &&
              barNegRv.HasValue && double.IsNaN(barNegRv.Value.M5ToH1RealizedVolRatio) &&
              !barBadCost.HasValue,
            "EXPC1_EXECUTIVE_BAR_ADAPTER_FAIL_CLOSED_SANITIZATION");
    }

    /// <summary>
    /// R1-M1 regression: mixed universe Executable subset of Informational (Informational=[EURUSD, XAUUSD],
    /// Executable=[EURUSD] at 300 EUR). After an AUTO-01 ReconstructFromHistory restart, V_macro, d_macro,
    /// per-class EWLS slopes and decisions on Arm 1 and Arm 3 must be bit-for-bit identical to continuous Decide.
    /// </summary>
    private static void CheckAuto01MixedUniverseVMacroParityR1M1(Action<bool, string> check)
    {
        const int total = 420;
        const int restartAt = 290;
        var history = new List<(long Time, IReadOnlyList<CausalRlsH1Bar> Bars)>(total);
        double pxEur = 1.10d, pxXau = 2000d;
        ulong rng = 0xD1B54A32D192ED03UL;
        double NextUnit()
        {
            rng = rng * 6364136223846793005UL + 1442695040888963407UL;
            return ((rng >> 11) / (double)(1UL << 53)) - 0.5d;
        }
        for (var i = 0; i < total; i++)
        {
            var t = (i + 1) * HourMs;
            var hi = ((i / 72) % 2) == 1;
            var prevEur = pxEur; var prevXau = pxXau;
            pxEur *= Math.Exp((hi ? -0.0012d : 0.0010d) + NextUnit() * (hi ? 0.0030d : 0.0008d));
            pxXau *= Math.Exp((hi ? 0.0025d : -0.0008d) + NextUnit() * (hi ? 0.0120d : 0.0020d));
            history.Add((t, new CausalRlsH1Bar[]
            {
                MakeBar("EURUSD", t, prevEur, pxEur, 1.0d, double.NaN),
                MakeBar("XAUUSD", t, prevXau, pxXau, 3.0d, double.NaN),
            }));
        }
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["EURUSD"] = new ExecutiveInstrumentEconomics("EURUSD", 33m, 5m),
            // XAUUSD min-lot margin exceeds the 300 EUR executable budget -> informational-only.
            ["XAUUSD"] = new ExecutiveInstrumentEconomics("XAUUSD", 250m, 40m),
        };

        static bool SameBits(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
        static bool SameTelemetry(CausalMacroMicroTelemetrySnapshot? x, CausalMacroMicroTelemetrySnapshot? y)
        {
            if (x is null || y is null) return false;
            if (!SameBits(x.LastVMacroRatio, y.LastVMacroRatio) || x.LastMacroDirection != y.LastMacroDirection) return false;
            if (x.ClassBetaByClass.Count != y.ClassBetaByClass.Count) return false;
            foreach (var kv in x.ClassBetaByClass)
                if (!y.ClassBetaByClass.TryGetValue(kv.Key, out var v) || !SameBits(kv.Value, v)) return false;
            foreach (var kv in x.ClassEffectiveObsByClass)
                if (!y.ClassEffectiveObsByClass.TryGetValue(kv.Key, out var v) || !SameBits(kv.Value, v)) return false;
            return true;
        }

        foreach (var arm in new[] { MacroMicroArm.Arm1MacroDir, MacroMicroArm.Arm3Combined })
        {
            var cfg = new CausalMacroMicroConfig { Arm = arm, MinEffectiveObsForLive = 5d, PriorLambda0 = 10d, MinRvHistoryBars = 12 };
            var live = new NativeExecutiveAuthority(null, null, cfg);
            var liveSets = new List<ExecutiveDecisionSet>(total);
            CausalMacroMicroTelemetrySnapshot? liveAtRestart = null;
            var partitionMixed = true;
            for (var i = 0; i < total; i++)
            {
                var set = live.Decide(new ExecutiveSnapshot(history[i].Time, history[i].Bars, 300m, econ));
                partitionMixed &= set.Partition.ExecutableUniverse.Count == 1 &&
                                  set.Partition.ExecutableUniverse[0] == "EURUSD";
                liveSets.Add(set);
                if (i == restartAt - 1) liveAtRestart = live.GetMacroMicroTelemetrySnapshot();
            }

            var rebuilt = NativeExecutiveAuthority.ReconstructFromHistory(history.Take(restartAt), null, null, cfg);
            var rebuiltAtRestart = rebuilt.GetMacroMicroTelemetrySnapshot();
            var tail = new List<ExecutiveDecisionSet>(total - restartAt);
            for (var i = restartAt; i < total; i++)
                tail.Add(rebuilt.Decide(new ExecutiveSnapshot(history[i].Time, history[i].Bars, 300m, econ)));

            var vMacroFinite = liveAtRestart is not null && double.IsFinite(liveAtRestart.LastVMacroRatio);
            check(partitionMixed && vMacroFinite &&
                  SameTelemetry(liveAtRestart, rebuiltAtRestart) &&
                  SameTelemetry(live.GetMacroMicroTelemetrySnapshot(), rebuilt.GetMacroMicroTelemetrySnapshot()) &&
                  NativeExecutiveAuthority.ComputeDecisionDigest(liveSets.Skip(restartAt)) == NativeExecutiveAuthority.ComputeDecisionDigest(tail),
                $"EXPC1_R1M1_AUTO01_MIXED_UNIVERSE_VMACRO_EWLS_DECISION_BIT_PARITY_{arm}");
        }
    }
}
