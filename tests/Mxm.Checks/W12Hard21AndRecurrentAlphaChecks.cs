// MXM Val 12 — Regression & Parity Checks: per-horizon timeframes (H12..H48), R1-m1 fail-closed swap,
// R1-m2 LcbZ 0.65 + MinEffectiveObsForLive, R1-m3 per-AssetClass xsMedian, 16h stop anchor,
// Newey-West overlap weighting and neutral post-cooldown reset in CausalUnitEconomicsAdapter.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mxm.Core;
using Mxm.Core.CleanSlate;

internal static class W12Hard21AndRecurrentAlphaChecks
{
    private const long HourMs = 3_600_000L;
    private const long BaseMs = 1_735_689_600_000L; // 2025-01-01T00:00:00Z (Wednesday)
    private const string Fam = CausalCompactAlphaSignalEngine.FamilyCompactAlpha;

    internal static void Run(Action<bool, string> check)
    {
        CheckDefaultsAndConfigFailClosed(check);
        CheckPerHorizonTimeframes(check);
        CheckR1m1FailClosedSwap(check);
        CheckR1m2RandomWalkAndMinEffectiveObs(check);
        CheckR1m3PerClassXsMedian(check);
        CheckStopAnchor16h(check);
        CheckAdapterTimeframeIsolation(check);
        CheckNeweyWestOverlapWeighting(check);
        CheckNeutralResetPostCooldown(check);
        CheckDeterminismAndCapitalInvariance(check);
    }

    private static void CheckDefaultsAndConfigFailClosed(Action<bool, string> check)
    {
        var c = new CausalCompactAlphaConfig();
        var a = new CausalUnitEconomicsAdapterConfig();
        bool Throws(Action f) { try { f(); return false; } catch (ArgumentException) { return true; } }
        // Val 13 moved the CompactAlpha defaults (asserted in W13PureTsPooledAlphaChecks); the Val 12 parameter set
        // must remain an explicitly pinnable, valid configuration and the Val 12 adapter defaults stay unchanged.
        var v12 = LegacyGovernanceConfigs.Val12CompactAlpha;
        check(CausalCompactAlphaSignalEngine.IsValidConfig(v12) &&
              v12.HorizonsHours.SequenceEqual(new[] { 12, 16, 24, 48 }) &&
              v12.LcbZ == 0.65d && v12.MinEffectiveObsForLive == 15.0d &&
              v12.StopVolatilityMultiple == 1.15d && v12.MaxStopHorizonRefHours == 16 && v12.MaxStopFraction == 0.0200d &&
              a.DemotedCooldownBarsH1 == 48 &&
              new UnitEconomicsObservation("S", "F", "H12", 0d, 0d, 0d, 0L, true).OverlapHorizonBars == 1,
            "W12_LEGACY_PIN_HORIZONS_LCB_MINEFF_STOP16_AND_ADAPTER_COOLDOWN48");

        check(!CausalCompactAlphaSignalEngine.IsValidConfig(c with { MinEffectiveObsForLive = double.NaN }) &&
              !CausalCompactAlphaSignalEngine.IsValidConfig(c with { MinEffectiveObsForLive = double.PositiveInfinity }) &&
              !CausalCompactAlphaSignalEngine.IsValidConfig(c with { MinEffectiveObsForLive = -1d }) &&
              !CausalCompactAlphaSignalEngine.IsValidConfig(c with { MaxStopHorizonRefHours = 0 }) &&
              !CausalCompactAlphaSignalEngine.IsValidConfig(c with { MaxStopHorizonRefHours = 241 }) &&
              Throws(() => _ = new CausalCompactAlphaSignalEngine(c with { MinEffectiveObsForLive = double.NaN })) &&
              Throws(() => _ = new CausalCompactAlphaSignalEngine(c with { MinEffectiveObsForLive = -0.5d })) &&
              Throws(() => _ = new CausalCompactAlphaSignalEngine(c with { MaxStopHorizonRefHours = 0 })) &&
              !CausalUnitEconomicsAdapter.IsValidConfig(a with { DemotedCooldownBarsH1 = -1 }) &&
              Throws(() => _ = new CausalUnitEconomicsAdapter(a with { DemotedCooldownBarsH1 = -1 })) &&
              Throws(() => CausalCompactAlphaSignalEngine.TimeframeForHorizon(0)),
            "W12_CONFIG_FAIL_CLOSED");
    }

    private static List<CausalRlsSignalCandidate> RunTrend(
        CausalCompactAlphaEngineFactory factory, CausalFinancingProfile? energyFin, out CausalCompactAlphaSignalEngine eng, int steps = 600) =>
        RunTrendSteps(factory, energyFin, out eng, steps).Select(x => x.C).ToList();

    private static List<(int Step, CausalRlsSignalCandidate C)> RunTrendSteps(
        CausalCompactAlphaEngineFactory factory, CausalFinancingProfile? energyFin, out CausalCompactAlphaSignalEngine eng, int steps = 600)
    {
        eng = factory();
        var all = new List<(int Step, CausalRlsSignalCandidate C)>();
        double pE = 100d, pB = 80d, pX = 100d, pY = 120d;
        for (var step = 1; step <= steps; step++)
        {
            var t = BaseMs + step * HourMs;
            var rE = 0.0038d * Math.Sin(step * 2.0d * Math.PI / 220.0d) + 0.0004d * Math.Cos(step * 0.7d);
            var rB = 0.0036d * Math.Sin(step * 2.0d * Math.PI / 220.0d + 0.3d) + 0.0004d * Math.Sin(step * 0.9d);
            var rX = 0.0042d * Math.Sin(step * 2.0d * Math.PI / 48.0d) + 0.0003d * Math.Cos(step * 1.1d);
            var rY = 0.0040d * Math.Sin(step * 2.0d * Math.PI / 48.0d + 0.5d) + 0.0003d * Math.Sin(step * 1.3d);
            pE *= 1d + rE; pB *= 1d + rB; pX *= 1d + rX; pY *= 1d + rY;
            var stepNo = step;
            all.AddRange(eng.OnTimestampClosed(t, new[]
            {
                MakeBar("SpotCrude", t, (decimal)pE, 0.8d, 1.5d, energyFin),
                MakeBar("SpotBrent", t, (decimal)pB, 0.8d, 1.5d, energyFin),
                MakeBar("EURJPY", t, (decimal)pX, 0.8d, 1.5d),
                MakeBar("GBPJPY", t, (decimal)pY, 0.8d, 1.5d),
            }).Select(c => (stepNo, c)));
        }
        return all;
    }

    private delegate CausalCompactAlphaSignalEngine CausalCompactAlphaEngineFactory();

    private static void CheckPerHorizonTimeframes(Action<bool, string> check)
    {
        var cands = RunTrend(() => new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig()), null, out _);
        var tfs = cands.Select(c => c.Timeframe).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        check(cands.Count > 0 &&
              cands.All(c => c.Timeframe == "H" + c.HorizonHours.ToString(CultureInfo.InvariantCulture)) &&
              cands.All(c => c.HorizonHours is 12 or 16 or 24 or 48) &&
              cands.All(c => c.Timeframe != CausalCompactAlphaSignalEngine.TimeframeH1) &&
              tfs.All(x => x is "H12" or "H16" or "H24" or "H48") &&
              CausalCompactAlphaSignalEngine.TimeframeForHorizon(12) == "H12" &&
              CausalCompactAlphaSignalEngine.TimeframeForHorizon(48) == "H48",
            "W12_PER_HORIZON_TIMEFRAMES_H12_H48 n=" + cands.Count.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckR1m1FailClosedSwap(Action<bool, string> check)
    {
        CausalCompactAlphaSignalEngine Mk() => new(new CausalCompactAlphaConfig());
        var baseline = RunTrend(Mk, null, out var engBase);
        var baseEnergy = baseline.Count(c => c.Symbol is "SpotCrude" or "SpotBrent");
        var baseInvalid = engBase.GetTelemetrySnapshot().InvalidInputRejects;
        var ok = baseEnergy > 0;
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var prof = new CausalFinancingProfile(bad, bad, DayOfWeek.Wednesday, 21, ChargeSwapAtWeekends: false);
            var outBad = RunTrend(Mk, prof, out var engBad);
            var badEnergy = outBad.Count(c => c.Symbol is "SpotCrude" or "SpotBrent");
            var snap = engBad.GetTelemetrySnapshot();
            ok &= badEnergy == 0 && snap.InvalidInputRejects > baseInvalid &&
                  outBad.Where(c => c.Symbol is "EURJPY" or "GBPJPY").Count() ==
                  baseline.Count(c => c.Symbol is "EURJPY" or "GBPJPY");
        }
        // Negative adverse swap can never be produced by the estimator; finite adverse swap is still charged.
        var neg = CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, 24, BaseMs, new CausalFinancingProfile(+5d, +5d));
        check(ok && neg >= 0d, "W12_R1M1_FAIL_CLOSED_NONFINITE_SWAP base=" + baseEnergy.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckR1m2RandomWalkAndMinEffectiveObs(Action<bool, string> check)
    {
        static (long Emitted, long Evals, bool Gate) RunRw(CausalCompactAlphaConfig cfg)
        {
            var eng = new CausalCompactAlphaSignalEngine(cfg);
            ulong state = 0x2545F4914F6CDD1DUL;
            static double Next(ref ulong s)
            {
                s += 0x9E3779B97F4A7C15UL;
                var z = s;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return ((z >> 11) * (1.0d / (1UL << 53)) - 0.5d) * 2.0d;
            }
            var syms = new[] { "EURUSD", "GBPUSD", "SpotCrude", "SpotBrent", "ETHUSD", "US500" };
            var px = syms.Select(_ => 100d).ToArray();
            var gate = true;
            for (var step = 1; step <= 900; step++)
            {
                var t = BaseMs + step * HourMs;
                var batch = new List<CausalRlsH1Bar>();
                for (var i = 0; i < syms.Length; i++)
                {
                    px[i] *= 1d + Next(ref state) * 0.004d;
                    batch.Add(MakeBar(syms[i], t, (decimal)px[i], 1.5d, 2.5d));
                }
                foreach (var c in eng.OnTimestampClosed(t, batch))
                {
                    var cls = PepperstoneSymbolTaxonomy.Classify(c.Symbol).AssetClass;
                    eng.TryGetClassHorizonSlope(cls, c.HorizonHours, out _, out _, out var nEff);
                    if (nEff < cfg.MinEffectiveObsForLive) gate = false;
                }
            }
            var snap = eng.GetTelemetrySnapshot();
            return (snap.EmittedCandidates, snap.TotalEvaluations, gate);
        }

        // Explicit Val 12 LcbZ = 0.65 invariant (named in the check) pinned; Val 13 defaults covered in W13 suite.
        var v12 = RunRw(LegacyGovernanceConfigs.Val12CompactAlpha);
        var v11 = RunRw(LegacyGovernanceConfigs.Val12CompactAlpha with { LcbZ = 0.35d, MinEffectiveObsForLive = 0d });
        var rate12 = v12.Evals > 0 ? (double)v12.Emitted / v12.Evals : 1d;
        check(v12.Gate && v12.Emitted <= v11.Emitted && rate12 <= 0.10d,
            "W12_R1M2_RANDOM_WALK_AUTO_SILENCING_LCBZ065 e12=" + v12.Emitted.ToString(CultureInfo.InvariantCulture) +
            " e11=" + v11.Emitted.ToString(CultureInfo.InvariantCulture));

        // Trend scenario: no emission before 15 effective obs; an unreachable MinEffectiveObsForLive silences all.
        var trend = RunTrend(() => new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig()), null, out var eTrend);
        var gateOk = trend.All(c =>
        {
            eTrend.TryGetClassHorizonSlope(PepperstoneSymbolTaxonomy.Classify(c.Symbol).AssetClass, c.HorizonHours, out _, out _, out var n);
            return n >= 15.0d;
        });
        var silenced = RunTrend(() => new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig { MinEffectiveObsForLive = 1e9d }), null, out var eSil);
        check(gateOk && trend.Count > 0 && silenced.Count == 0 && eSil.GetTelemetrySnapshot().WarmupRejects > eTrend.GetTelemetrySnapshot().WarmupRejects,
            "W12_R1M2_MIN_EFFECTIVE_OBS_FOR_LIVE_15");
    }

    private static string RunXs(bool shockCrypto, bool fxSingleton, out double fxBeta, out double cryptoBeta)
    {
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        double e = 100d, g = 120d, b = 100d, h = 100d;
        var fx = new List<CausalRlsSignalCandidate>();
        for (var step = 1; step <= 500; step++)
        {
            var t = BaseMs + step * HourMs;
            e *= 1d + 0.0030d * Math.Sin(step * 2.0d * Math.PI / 200.0d) + 0.0004d * Math.Cos(step * 0.7d);
            g *= 1d + 0.0028d * Math.Sin(step * 2.0d * Math.PI / 200.0d + 0.4d) + 0.0004d * Math.Sin(step * 1.1d);
            var cr = shockCrypto ? 0.03d * Math.Sin(step * 0.37d) + 0.02d : 0.002d * Math.Sin(step * 0.21d);
            b *= 1d + cr;
            h *= 1d + cr * 0.9d + 0.0003d * Math.Cos(step * 0.5d);
            var batch = new List<CausalRlsH1Bar> { MakeBar("EURUSD", t, (decimal)e, 0.5d, 1.0d) };
            if (!fxSingleton) batch.Add(MakeBar("GBPUSD", t, (decimal)g, 0.5d, 1.0d));
            batch.Add(MakeBar("BTCUSD", t, (decimal)b, 0.5d, 1.0d));
            batch.Add(MakeBar("ETHUSD", t, (decimal)h, 0.5d, 1.0d));
            fx.AddRange(eng.OnTimestampClosed(t, batch).Where(c => c.Symbol is "EURUSD" or "GBPUSD"));
        }
        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.FxMajor, 24, out fxBeta, out _, out _);
        eng.TryGetClassHorizonSlope(PepperstoneAssetClass.CryptoCfd, 24, out cryptoBeta, out _, out _);
        return Serialize(fx);
    }

    private static void CheckR1m3PerClassXsMedian(Action<bool, string> check)
    {
        var fxA = RunXs(false, false, out var fxBetaA, out var crBetaA);
        var fxB = RunXs(true, false, out var fxBetaB, out var crBetaB);
        check(fxA == fxB && fxBetaA.Equals(fxBetaB) && !crBetaA.Equals(crBetaB) && fxBetaA != 0d,
            "W12_R1M3_PER_CLASS_XS_MEDIAN_CRYPTO_SHOCK_DOES_NOT_LEAK_INTO_FX");
        RunXs(false, true, out var sFxA, out _);
        RunXs(true, true, out var sFxB, out _);
        // Val 13 removed xs_rel_strength_24h (and its global-median singleton fallback) per design: a singleton FX
        // class is now strictly independent of any crypto shock (zero cross-symbol dependency).
        check(sFxA.Equals(sFxB), "W12_R1M3_SUPERSEDED_VAL13_SINGLETON_ZERO_CROSS_SYMBOL_LEAK");
    }

    private static void CheckStopAnchor16h(Action<bool, string> check)
    {
        var stepped = RunTrendSteps(() => new CausalCompactAlphaSignalEngine(LegacyGovernanceConfigs.Val12CompactAlpha with { MinEffectiveObsForLive = 0d, LcbZ = 0.35d }), null, out _);
        var cands = stepped.Select(x => x.C).ToList();
        var bounds = cands.All(c => c.StopDistanceFraction >= 0.0020d - 1e-12d && c.StopDistanceFraction <= 0.0200d + 1e-12d);
        var groups = stepped.GroupBy(x => (x.C.Symbol, x.Step), x => x.C).ToList();
        var anchored = 0;
        var violations = 0;
        foreach (var gr in groups)
        {
            var s16 = gr.FirstOrDefault(x => x.HorizonHours == 16)?.StopDistanceFraction;
            var s12 = gr.FirstOrDefault(x => x.HorizonHours == 12)?.StopDistanceFraction;
            foreach (var x in gr.Where(x => x.HorizonHours is 24 or 48))
            {
                if (s16 is null) continue;
                if (Math.Abs(x.StopDistanceFraction - s16.Value) <= 1e-15d) anchored++; else violations++;
            }
            if (s12 is not null && s16 is not null && s12.Value > s16.Value + 1e-15d) violations++;
        }
        check(bounds && anchored >= 3 && violations == 0,
            "W12_STOP_ANCHOR_16H anchored=" + anchored.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckAdapterTimeframeIsolation(Action<bool, string> check)
    {
        var ad = new CausalUnitEconomicsAdapter();
        for (var i = 1; i <= 20; i++)
        {
            var t = BaseMs + i * HourMs;
            ad.ObserveEpisode(new UnitEconomicsObservation("EURUSD", Fam, "H16", -12d, -10d, 2d, t, false), t);
        }
        var tEval = BaseMs + 21 * HourMs;
        var h16 = ad.EvaluateTuple("EURUSD", Fam, "H16", 0d, tEval);
        var h48 = ad.EvaluateTuple("EURUSD", Fam, "H48", 0d, tEval);
        var h12 = ad.EvaluateTuple("EURUSD", Fam, "H12", 0d, tEval);
        check(!h16.Admitted && h16.IsDemoted && h48.Admitted && h48.ReasonCode == "ADMIT_WARMUP_NEUTRAL" &&
              h12.Admitted && h12.ReasonCode == "ADMIT_WARMUP_NEUTRAL",
            "W12_ADAPTER_H16_DEMOTION_DOES_NOT_BLOCK_H48");
    }

    private static void CheckNeweyWestOverlapWeighting(Action<bool, string> check)
    {
        var lam = new CausalUnitEconomicsAdapterConfig().DecayLambda;
        var ad = new CausalUnitEconomicsAdapter();
        var ad1 = new CausalUnitEconomicsAdapter();
        double expW = 0d;
        const int H = 24;
        var w = 1.0d / H;
        var effLam = 1.0d - (1.0d - lam) * w;
        for (var i = 1; i <= H; i++)
        {
            var t = BaseMs + i * HourMs;
            ad.ObserveEpisode(new UnitEconomicsObservation("ETHUSD", Fam, "H24", 3d, 5d, 2d, t, true, OverlapHorizonBars: H), t);
            ad1.ObserveEpisode(new UnitEconomicsObservation("ETHUSD", Fam, "H24", 3d, 5d, 2d, t, true), t);
            expW = effLam * expW + w;
        }
        var tE = BaseMs + (H + 1) * HourMs;
        var aH = ad.EvaluateTuple("ETHUSD", Fam, "H24", 0d, tE);
        var a1 = ad1.EvaluateTuple("ETHUSD", Fam, "H24", 0d, tE);
        var rej0 = !ad.ObserveEpisode(new UnitEconomicsObservation("X", Fam, "H24", 1d, 1d, 0d, BaseMs, true, OverlapHorizonBars: 0), tE);
        var rejNeg = !ad.ObserveEpisode(new UnitEconomicsObservation("X", Fam, "H24", 1d, 1d, 0d, BaseMs, true, OverlapHorizonBars: -3), tE);
        var untouched = ad.EvaluateTuple("X", Fam, "H24", 0d, tE).ReasonCode == "ADMIT_WARMUP_NEUTRAL";
        check(aH.EffectiveObservations.Equals(expW) && aH.EffectiveObservations > 0.95d && aH.EffectiveObservations <= 1.0d &&
              a1.EffectiveObservations > 15d && Math.Abs(aH.EwmaMeanNetBps - 3d) < 1e-9d &&
              rej0 && rejNeg && untouched,
            "W12_NEWEY_WEST_OVERLAP_1_OVER_H_AND_FAIL_CLOSED");

        // 24 overlapping negative shadow episodes alone (~1 effective cycle) cannot soft-demote a tuple.
        var ad2 = new CausalUnitEconomicsAdapter();
        for (var i = 1; i <= 48; i++)
        {
            var t = BaseMs + i * HourMs;
            ad2.ObserveEpisode(new UnitEconomicsObservation("ETHUSD", Fam, "H24", -20d, -15d, 5d, t, true, OverlapHorizonBars: H), t);
        }
        check(ad2.EvaluateTuple("ETHUSD", Fam, "H24", 0d, BaseMs + 49 * HourMs).Admitted,
            "W12_NEWEY_WEST_OVERLAPPED_EPISODES_DO_NOT_INSTANT_DEMOTE");
    }

    private static void CheckNeutralResetPostCooldown(Action<bool, string> check)
    {
        var ad = new CausalUnitEconomicsAdapter();
        long demotedAt = 0L;
        for (var i = 1; i <= 20; i++)
        {
            var t = BaseMs + i * HourMs;
            ad.ObserveEpisode(new UnitEconomicsObservation("USDJPY", Fam, "H48", -12d, -10d, 2d, t, false), t);
            if (demotedAt == 0L && !ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, t).Admitted)
                demotedAt = t;
        }
        var before = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, demotedAt + 47L * HourMs);
        var atExpiry = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, demotedAt + 48L * HourMs);
        var afterReset = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, demotedAt + 48L * HourMs);
        var stillAdmitted = true;
        for (var k = 1; k <= 5; k++)
        {
            var t = demotedAt + (48L + k) * HourMs;
            ad.ObserveEpisode(new UnitEconomicsObservation("USDJPY", Fam, "H48", -12d, -10d, 2d, t, false), t);
            var a = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, t);
            stillAdmitted &= a.Admitted && !a.IsDemoted;
        }
        check(demotedAt > 0L && !before.Admitted && before.ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED" &&
              atExpiry.Admitted && atExpiry.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE" && atExpiry.EffectiveObservations == 0d &&
              afterReset.Admitted && afterReset.ReasonCode == "ADMIT_WARMUP_NEUTRAL" &&
              stillAdmitted,
            "W12_NEUTRAL_ZERO_RESET_POST_COOLDOWN_NO_INSTANT_REDEMOTION");
    }

    private static void CheckDeterminismAndCapitalInvariance(Action<bool, string> check)
    {
        var a = Serialize(RunTrend(() => new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig()), null, out _));
        var b = Serialize(RunTrend(() => new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig()), null, out _));
        check(a == b && a.Length > 0, "W12_DETERMINISTIC_BIT_EXACT_REPLAY");
    }

    private static CausalRlsH1Bar MakeBar(string sym, long closeMs, decimal px, double spreadBps, double rtCostBps,
        CausalFinancingProfile? financing = null)
    {
        var hi = px * 1.0015m;
        var lo = px * 0.9985m;
        return new CausalRlsH1Bar(sym, closeMs - HourMs, closeMs, px, hi, lo, px, spreadBps, rtCostBps, financing);
    }

    private static string Serialize(IReadOnlyList<CausalRlsSignalCandidate> list) =>
        string.Join("|", list.Select(c => string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3}:{4:R}:{5:R}:{6:R}",
            c.Symbol, c.Timeframe, c.HorizonHours, c.Direction, c.PredictedGrossEdgeBps, c.EdgeLcbBps, c.StopDistanceFraction)));
}
