// MXM Val 13 — Regression & Parity Checks: pure time-series 3-factor composite (tsmom_2d / tsmom_10d / donchian_72h,
// zero cross-symbol dependency), long-memory cross-horizon pooled beta_hat_c per PepperstoneAssetClass,
// multi-horizon HARD21 emission (SelectBestHorizonPerSymbol = false), 36h horizon-aligned stop (1.35 sigma,
// [0.0025, 0.0250]), ProgressiveDdThrottle 0.14/0.24/0.70, TwoTierRiskCaps 0.22/0.045 & 0.55/0.150,
// calibrator 0.96/0.25 validity, Val 12 R1-m1 post-reset (0, 0, 0) cooldown probe, zero look-ahead, capital invariance.
// (Val 12 R1-m2 IsShadowMarginFeasible(0m, ...) == false is executed in Wave2Eval --selftest: internal to Program.cs.)
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mxm.Core;
using Mxm.Core.CleanSlate;

internal static class W13PureTsPooledAlphaChecks
{
    private const long HourMs = 3_600_000L;
    private const long BaseMs = 1_735_689_600_000L; // 2025-01-01T00:00:00Z
    private const string Fam = CausalCompactAlphaSignalEngine.FamilyCompactAlpha;

    internal static void Run(Action<bool, string> check)
    {
        CheckDefaultsAndConfigFailClosed(check);
        CheckPureTimeSeriesZeroCrossSymbolDependency(check);
        CheckCrossHorizonPooledBetaPerAssetClass(check);
        CheckMultiHorizonEmission(check);
        CheckStopAnchoredAt36h(check);
        CheckGovernanceDdThrottleAndTwoTierCaps(check);
        CheckCalibratorConfig(check);
        CheckR1m1PostResetCooldownProbeZeroes(check);
        CheckZeroLookAheadBitExact(check);
        CheckCapitalAndPriceScaleInvariance(check);
        CheckRandomWalkGateAndBoundedBeta(check);
    }

    private static void CheckDefaultsAndConfigFailClosed(Action<bool, string> check)
    {
        var c = new CausalCompactAlphaConfig();
        check(c.HorizonsHours.SequenceEqual(new[] { 12, 24, 48 }) &&
              c.WeightTsmom2d == 0.40d && c.WeightTsmom10d == 0.35d && c.WeightDonchian72h == 0.25d &&
              c.MinHistoryBarsForFeatures == 241 && c.MaxHistoryBarsPerSymbol >= 241 &&
              c.EffectiveTauCycles == 1500.0d && c.PriorBeta0 == 0.0d && c.PriorLambda0 == 30.0d &&
              c.LcbZ == 0.25d && c.MinEffectiveObsForLive == 30.0d && c.MinAbsCompositeScore == 0.45d &&
              !c.SelectBestHorizonPerSymbol && c.PoolHorizonsPerAssetClass && c.UsePerAssetClassHeads &&
              c.MaxStopHorizonRefHours == 36 && c.StopVolatilityMultiple == 1.35d &&
              c.MinStopFraction == 0.0025d && c.MaxStopFraction == 0.0250d &&
              CausalCompactAlphaSignalEngine.IsValidConfig(c) &&
              new CausalCompactAlphaSignalEngine(c).HorizonsHours.SequenceEqual(new[] { 12, 24, 48 }),
            "W13_DEFAULTS_PURE_TS_POOLED_H12_H24_H48_STOP36");

        bool Throws(CausalCompactAlphaConfig cfg)
        {
            try { _ = new CausalCompactAlphaSignalEngine(cfg); return false; }
            catch (ArgumentException) { return true; }
        }
        bool Invalid(CausalCompactAlphaConfig cfg) => !CausalCompactAlphaSignalEngine.IsValidConfig(cfg) && Throws(cfg);
        check(Invalid(c with { MinHistoryBarsForFeatures = 240 }) &&
              Invalid(c with { MinHistoryBarsForFeatures = 73 }) &&
              Invalid(c with { MaxHistoryBarsPerSymbol = 240 }) &&
              Invalid(c with { WeightTsmom10d = double.NaN }) &&
              Invalid(c with { WeightTsmom10d = -0.01d }) &&
              Invalid(c with { WeightTsmom2d = 0d, WeightTsmom10d = 0d, WeightDonchian72h = 0d }) &&
              Invalid(c with { EffectiveTauCycles = double.PositiveInfinity }) &&
              Invalid(c with { PriorLambda0 = 0d }) &&
              Invalid(c with { LcbZ = -0.25d }) &&
              Invalid(c with { MinEffectiveObsForLive = double.NaN }) &&
              Invalid(c with { MinAbsCompositeScore = -0.45d }) &&
              Invalid(c with { StopVolatilityMultiple = 0d }) &&
              Invalid(c with { MaxStopHorizonRefHours = 0 }) &&
              Invalid(c with { MinStopFraction = 0.03d, MaxStopFraction = 0.025d }) &&
              Invalid(c with { HorizonsHours = new[] { 12, 12 } }),
            "W13_CONFIG_FAIL_CLOSED");
    }

    private static CausalRlsH1Bar MakeBar(string sym, long closeMs, decimal px, double spreadBps, double rtCostBps,
        CausalFinancingProfile? financing = null)
    {
        var hi = px * 1.0015m;
        var lo = px * 0.9985m;
        return new CausalRlsH1Bar(sym, closeMs - HourMs, closeMs, px, hi, lo, px, spreadBps, rtCostBps, financing);
    }

    // Energy pair: persistent 220h wave (trend). FX cross pair: 72h wave (contrarian at 12h-48h).
    private static List<(int Step, CausalRlsSignalCandidate C)> RunTrend(
        CausalCompactAlphaConfig cfg, out CausalCompactAlphaSignalEngine eng, int steps = 800, decimal priceScale = 1m,
        int perturbAfter = int.MaxValue)
    {
        eng = new CausalCompactAlphaSignalEngine(cfg);
        var all = new List<(int Step, CausalRlsSignalCandidate C)>();
        double pE = 100d, pB = 80d, pX = 100d, pY = 120d;
        for (var step = 1; step <= steps; step++)
        {
            var t = BaseMs + step * HourMs;
            pE *= 1d + 0.0038d * Math.Sin(step * 2.0d * Math.PI / 220.0d) + 0.0004d * Math.Cos(step * 0.7d);
            pB *= 1d + 0.0036d * Math.Sin(step * 2.0d * Math.PI / 220.0d + 0.3d) + 0.0004d * Math.Sin(step * 0.9d);
            pX *= 1d + 0.0042d * Math.Sin(step * 2.0d * Math.PI / 72.0d) + 0.0003d * Math.Cos(step * 1.1d);
            pY *= 1d + 0.0040d * Math.Sin(step * 2.0d * Math.PI / 72.0d + 0.5d) + 0.0003d * Math.Sin(step * 1.3d);
            var k = step > perturbAfter ? 3m : 1m;
            var stepNo = step;
            all.AddRange(eng.OnTimestampClosed(t, new[]
            {
                MakeBar("SpotCrude", t, (decimal)pE * priceScale * k, 0.8d, 1.5d),
                MakeBar("SpotBrent", t, (decimal)pB * priceScale, 0.8d, 1.5d),
                MakeBar("EURJPY", t, (decimal)pX * priceScale, 0.8d, 1.5d),
                MakeBar("GBPJPY", t, (decimal)pY * priceScale / k, 0.8d, 1.5d),
            }).Select(c => (stepNo, c)));
        }
        return all;
    }

    private static string Ser(CausalRlsSignalCandidate c) => string.Join("|",
        c.Symbol, c.Timeframe, c.HorizonHours.ToString(CultureInfo.InvariantCulture), c.Direction.ToString(CultureInfo.InvariantCulture),
        c.PredictedGrossEdgeBps.ToString("R", CultureInfo.InvariantCulture), c.EdgeLcbBps.ToString("R", CultureInfo.InvariantCulture),
        c.StopDistanceFraction.ToString("R", CultureInfo.InvariantCulture),
        string.Join(",", c.FeatureSnapshot.Select(x => x.ToString("R", CultureInfo.InvariantCulture))));

    private static List<string> RunSingleFx(bool withCompanion, bool shockCompanion, string companion)
    {
        var eng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var outp = new List<string>();
        double e = 100d, comp = 100d;
        for (var step = 1; step <= 700; step++)
        {
            var t = BaseMs + step * HourMs;
            e *= 1d + 0.0035d * Math.Sin(step * 2.0d * Math.PI / 200.0d) + 0.0004d * Math.Cos(step * 0.7d);
            comp *= 1d + (shockCompanion ? 0.03d * Math.Sin(step * 0.37d) + 0.01d : 0.002d * Math.Sin(step * 0.21d));
            var batch = new List<CausalRlsH1Bar> { MakeBar("EURUSD", t, (decimal)e, 0.5d, 1.0d) };
            if (withCompanion) batch.Add(MakeBar(companion, t, (decimal)comp, 0.5d, 1.0d));
            foreach (var c in eng.OnTimestampClosed(t, batch))
                if (c.Symbol == "EURUSD")
                    outp.Add(step.ToString(CultureInfo.InvariantCulture) + "#" + Ser(c));
        }
        return outp;
    }

    private static void CheckPureTimeSeriesZeroCrossSymbolDependency(Action<bool, string> check)
    {
        // Cross-class companion (crypto) shocked vs calm vs absent: EURUSD output must be bit-identical.
        var alone = RunSingleFx(false, false, "BTCUSD");
        var calm = RunSingleFx(true, false, "BTCUSD");
        var shock = RunSingleFx(true, true, "BTCUSD");
        check(alone.Count > 0 && alone.SequenceEqual(calm, StringComparer.Ordinal) && alone.SequenceEqual(shock, StringComparer.Ordinal),
            "W13_PURE_TS_ZERO_CROSS_SYMBOL_DEPENDENCY_CROSS_CLASS n=" + alone.Count.ToString(CultureInfo.InvariantCulture));

        // Same-class companion (GBPUSD) only shares the pooled class beta; EURUSD FEATURES stay bit-identical.
        static Dictionary<int, string> Features(List<string> rows) => rows
            .GroupBy(r => int.Parse(r[..r.IndexOf('#')], CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.First()[(g.First().LastIndexOf('|') + 1)..]);
        var fA = Features(RunSingleFx(true, false, "GBPUSD"));
        var fB = Features(RunSingleFx(true, true, "GBPUSD"));
        var common = fA.Keys.Intersect(fB.Keys).ToList();
        var fAlone = Features(alone);
        check(common.Count > 0 && common.All(k => fA[k] == fB[k]) &&
              fAlone.Keys.Intersect(fA.Keys).All(k => fAlone[k] == fA[k]),
            "W13_PURE_TS_FEATURES_INDEPENDENT_OF_SAME_CLASS_PEERS common=" + common.Count.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckCrossHorizonPooledBetaPerAssetClass(Action<bool, string> check)
    {
        RunTrend(new CausalCompactAlphaConfig(), out var pooled);
        RunTrend(new CausalCompactAlphaConfig { PoolHorizonsPerAssetClass = false }, out var split);
        bool Identical(CausalCompactAlphaSignalEngine e, PepperstoneAssetClass cls, out double b12)
        {
            e.TryGetClassHorizonSlope(cls, 12, out b12, out var s12, out var n12);
            e.TryGetClassHorizonSlope(cls, 24, out var b24, out var s24, out var n24);
            e.TryGetClassHorizonSlope(cls, 48, out var b48, out var s48, out var n48);
            return b12.Equals(b24) && b24.Equals(b48) && s12.Equals(s24) && s24.Equals(s48) && n12.Equals(n24) && n24.Equals(n48);
        }
        var energyPooled = Identical(pooled, PepperstoneAssetClass.EnergyCfd, out var bE);
        var crossPooled = Identical(pooled, PepperstoneAssetClass.FxMinorOrCross, out var bX);
        var energySplit = Identical(split, PepperstoneAssetClass.EnergyCfd, out _);
        var snap = pooled.GetTelemetrySnapshot();
        var telemetryPooled = snap.SlopeBetaByClassHorizon is not null &&
            snap.SlopeBetaByClassHorizon["ENERGY_CFD_12h"].Equals(snap.SlopeBetaByClassHorizon["ENERGY_CFD_48h"]);
        check(energyPooled && crossPooled && !energySplit && telemetryPooled && bE > 0d && bX < 0d &&
              !pooled.TryGetClassHorizonSlope(PepperstoneAssetClass.EnergyCfd, 16, out _, out _, out _),
            "W13_CROSS_HORIZON_POOLED_BETA_IDENTICAL_PER_CLASS bE=" + bE.ToString("F4", CultureInfo.InvariantCulture) +
            " bX=" + bX.ToString("F4", CultureInfo.InvariantCulture));
    }

    private static void CheckMultiHorizonEmission(Action<bool, string> check)
    {
        var steps = RunTrend(new CausalCompactAlphaConfig(), out var eng);
        var multi = steps.GroupBy(x => (x.C.Symbol, x.Step)).Count(g => g.Select(x => x.C.HorizonHours).Distinct().Count() >= 2);
        var horizons = steps.Select(x => x.C.HorizonHours).Distinct().OrderBy(h => h).ToArray();
        var timeframesOk = steps.All(x => x.C.Timeframe == "H" + x.C.HorizonHours.ToString(CultureInfo.InvariantCulture) &&
                                          x.C.FamilyId == Fam);
        var stepsBest = RunTrend(new CausalCompactAlphaConfig { SelectBestHorizonPerSymbol = true }, out _);
        var bestSingle = stepsBest.GroupBy(x => (x.C.Symbol, x.Step)).All(g => g.Count() == 1);
        check(multi > 0 && horizons.SequenceEqual(new[] { 12, 24, 48 }) && timeframesOk && bestSingle &&
              steps.Count > stepsBest.Count && eng.GetTelemetrySnapshot().EmittedCandidates == steps.Count,
            "W13_SELECT_BEST_FALSE_MULTI_HORIZON_EMISSION multi=" + multi.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckStopAnchoredAt36h(Action<bool, string> check)
    {
        var steps = RunTrend(new CausalCompactAlphaConfig(), out _);
        var formulaOk = true;
        var anchored48 = 0;
        foreach (var (_, c) in steps)
        {
            var sigma1h = c.SigmaHorizon / Math.Sqrt(c.HorizonHours);
            var expected = Math.Clamp(1.35d * sigma1h * Math.Sqrt(Math.Min(c.HorizonHours, 36)), 0.0025d, 0.0250d);
            if (Math.Abs(c.StopDistanceFraction - expected) > 1e-12d ||
                c.StopDistanceFraction < 0.0025d - 1e-15d || c.StopDistanceFraction > 0.0250d + 1e-15d)
                formulaOk = false;
        }
        foreach (var g in steps.GroupBy(x => (x.C.Symbol, x.Step), x => x.C))
        {
            var s24 = g.FirstOrDefault(x => x.HorizonHours == 24);
            var s48 = g.FirstOrDefault(x => x.HorizonHours == 48);
            if (s24 is null || s48 is null) continue;
            var ratio = s48.StopDistanceFraction / s24.StopDistanceFraction;
            var unclamped = s48.StopDistanceFraction < 0.0250d && s24.StopDistanceFraction > 0.0025d;
            if (unclamped && Math.Abs(ratio - Math.Sqrt(36d / 24d)) <= 1e-9d) anchored48++;
        }
        // Synthetic sigma check: 48h stop = 1.35 * sigma_36h = 1.169 * sigma_48h (not 0.664 * sigma_48h of the 16h anchor).
        var ratioToSigma48 = 1.35d * Math.Sqrt(36d / 48d);
        check(steps.Count > 0 && formulaOk && anchored48 > 0 && Math.Abs(ratioToSigma48 - 1.1691d) < 1e-3d,
            "W13_STOP_ANCHOR_36H_1_35_SIGMA_CLAMP anchored48=" + anchored48.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckGovernanceDdThrottleAndTwoTierCaps(Action<bool, string> check)
    {
        var d = new ProgressiveDdThrottleConfig();
        var t = new TwoTierRiskCapConfig();
        var t14 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(258m, 300m);   // 14% DD -> not throttled
        var t19 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(243m, 300m);   // 19% DD -> 0.85
        var t24 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(228m, 300m);   // 24% DD -> 0.70 floor
        var t28 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(216m, 300m);   // 28% DD -> 0.70 floor
        var t19Big = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(2430m, 3000m);
        check(d.ThrottleStartDdFraction == 0.14d && d.ThrottleFullDdFraction == 0.24d && d.MinWclCapMultiplier == 0.70m &&
              CausalUnitEconomicsGovernance.IsValidConfig(d) &&
              !t14.IsThrottled && t14.WclCapMultiplier == 1.0m &&
              t19.IsThrottled && Math.Abs((double)t19.WclCapMultiplier - 0.85d) < 1e-9d &&
              t24.WclCapMultiplier == 0.70m && t24.IsRecoveryMode && t28.WclCapMultiplier == 0.70m &&
              t19Big.WclCapMultiplier == t19.WclCapMultiplier &&
              !CausalUnitEconomicsGovernance.IsValidConfig(d with { ThrottleFullDdFraction = 0.14d }) &&
              !CausalUnitEconomicsGovernance.IsValidConfig(d with { MinWclCapMultiplier = 0m }) &&
              !CausalUnitEconomicsGovernance.IsValidConfig(d with { ThrottleStartDdFraction = double.NaN }),
            "W13_DD_THROTTLE_014_024_070");

        // room = E - 0.72 * Peak. At E = Peak = 300: room 84 -> Stop min(18.48, 13.50) = 13.50; Stress min(46.20, 45.00) = 45.00.
        var c300 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(300m, 300m);
        var c3000 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(3000m, 3000m);
        // Design arithmetic (E = 277.395, Peak = 328.93 => room 40.5654): Stop = 0.22 * room, Stress = 0.55 * room (x mult).
        var cDd = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(277.395m, 328.93m);
        var room = 277.395m - 0.72m * 328.93m;
        check(t.StopRiskRoomCapFraction == 0.22m && t.StopRiskEquityCapFraction == 0.045m &&
              t.StressWclRoomCapFraction == 0.55m && t.StressWclEquityCapFraction == 0.150m &&
              c300.Valid && c300.StopRiskCapEur == 13.50m && c300.StressWclCapEur == 45.00m &&
              c3000.Valid && c3000.StopRiskCapEur == 135.00m && c3000.StressWclCapEur == 450.00m &&
              cDd.Valid && cDd.StopRiskCapEur == Math.Min(0.22m * room, 0.045m * 277.395m) &&
              cDd.StressWclCapEur == Math.Min(0.55m * room, 0.150m * 277.395m) &&
              cDd.StopRiskCapEur > 8.0m && cDd.StressWclCapEur > 20.0m,
            "W13_TWO_TIER_CAPS_022_0045_055_0150 stop=" + cDd.StopRiskCapEur.ToString(CultureInfo.InvariantCulture) +
            " stress=" + cDd.StressWclCapEur.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckCalibratorConfig(Action<bool, string> check)
    {
        var v13 = new CausalEdgeCalibratorConfig { DecayLambda = 0.96d, UncertaintyZ = 0.25d };
        bool Throws(CausalEdgeCalibratorConfig cfg)
        {
            try { _ = new CausalOnlineEdgeCalibrator(cfg); return false; }
            catch (ArgumentException) { return true; }
        }
        check(CausalOnlineEdgeCalibrator.IsValidConfig(v13) && !Throws(v13) &&
              Throws(v13 with { DecayLambda = 1.0d }) && Throws(v13 with { DecayLambda = double.NaN }) &&
              Throws(v13 with { UncertaintyZ = -0.25d }) && Throws(v13 with { UncertaintyZ = double.PositiveInfinity }),
            "W13_CALIBRATOR_DECAY_096_UNCERTAINTY_025_VALID_FAIL_CLOSED");
    }

    private static void CheckR1m1PostResetCooldownProbeZeroes(Action<bool, string> check)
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
        var demoted = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, demotedAt + 47L * HourMs);
        var probe = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, demotedAt + 48L * HourMs);
        var after = ad.EvaluateTuple("USDJPY", Fam, "H48", 0d, demotedAt + 48L * HourMs);
        check(demotedAt > 0L && demoted.IsDemoted && demoted.EwmaMeanNetBps < 0d &&
              probe.Admitted && !probe.IsDemoted && probe.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE" &&
              probe.EwmaMeanNetBps == 0d && probe.StdErrBps == 0d && probe.EffectiveObservations == 0d &&
              after.ReasonCode == "ADMIT_WARMUP_NEUTRAL" && after.EwmaMeanNetBps == 0d,
            "W13_R1M1_COOLDOWN_PROBE_POST_RESET_RETURNS_ZERO_ZERO_ZERO");
    }

    private static void CheckZeroLookAheadBitExact(Action<bool, string> check)
    {
        const int cut = 600;
        var a = RunTrend(new CausalCompactAlphaConfig(), out _);
        var b = RunTrend(new CausalCompactAlphaConfig(), out _, perturbAfter: cut);
        var pa = a.Where(x => x.Step <= cut).Select(x => Ser(x.C)).ToList();
        var pb = b.Where(x => x.Step <= cut).Select(x => Ser(x.C)).ToList();
        var futEng = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
        var futOut = futEng.OnTimestampClosed(BaseMs + 10 * HourMs, new[] { MakeBar("EURUSD", BaseMs + 11 * HourMs, 1.1m, 0.5d, 1.0d) });
        var differsAfter = !a.Where(x => x.Step > cut).Select(x => Ser(x.C)).SequenceEqual(b.Where(x => x.Step > cut).Select(x => Ser(x.C)));
        check(pa.Count > 0 && pa.SequenceEqual(pb, StringComparer.Ordinal) && differsAfter &&
              futOut.Count == 0 && futEng.GetTelemetrySnapshot().IgnoredFutureUpdates == 1,
            "W13_ZERO_LOOKAHEAD_BIT_EXACT prefix=" + pa.Count.ToString(CultureInfo.InvariantCulture));
    }

    private static void CheckCapitalAndPriceScaleInvariance(Action<bool, string> check)
    {
        // The engine carries no capital at all; price-scale (x10) invariance of the bps decisions.
        var a = RunTrend(new CausalCompactAlphaConfig(), out _);
        var b = RunTrend(new CausalCompactAlphaConfig(), out _, priceScale: 10m);
        var sameShape = a.Count == b.Count && a.Zip(b).All(p =>
            p.First.Step == p.Second.Step && p.First.C.Symbol == p.Second.C.Symbol &&
            p.First.C.HorizonHours == p.Second.C.HorizonHours && p.First.C.Direction == p.Second.C.Direction &&
            Math.Abs(p.First.C.EdgeLcbBps - p.Second.C.EdgeLcbBps) <= 1e-6d * Math.Max(1d, Math.Abs(p.First.C.EdgeLcbBps)) &&
            Math.Abs(p.First.C.StopDistanceFraction - p.Second.C.StopDistanceFraction) <= 1e-9d);
        // Governance scales exactly x10 with capital (300 vs 3,000 EUR) at identical DD fraction.
        var dd300 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(249m, 300m);
        var dd3000 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(2490m, 3000m);
        var c300 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(249m, 300m, dd300.WclCapMultiplier);
        var c3000 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(2490m, 3000m, dd3000.WclCapMultiplier);
        check(a.Count > 0 && sameShape && dd300.WclCapMultiplier == dd3000.WclCapMultiplier &&
              c3000.StopRiskCapEur == 10m * c300.StopRiskCapEur && c3000.StressWclCapEur == 10m * c300.StressWclCapEur,
            "W13_CAPITAL_300_VS_3000_AND_PRICE_SCALE_INVARIANCE");
    }

    private static void CheckRandomWalkGateAndBoundedBeta(Action<bool, string> check)
    {
        var cfg = new CausalCompactAlphaConfig();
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
        var firstEmitStep = int.MaxValue;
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
                firstEmitStep = Math.Min(firstEmitStep, step);
                eng.TryGetClassHorizonSlope(PepperstoneSymbolTaxonomy.Classify(c.Symbol).AssetClass, c.HorizonHours, out _, out _, out var nEff);
                if (nEff < cfg.MinEffectiveObsForLive || c.PooledEffectiveObs < cfg.MinEffectiveObsForLive) gate = false;
            }
        }
        var maxAbsBeta = syms.Select(s => PepperstoneSymbolTaxonomy.Classify(s).AssetClass).Distinct()
            .Select(cls => { eng.TryGetClassHorizonSlope(cls, 24, out var b, out _, out _); return Math.Abs(b); }).Max();
        var snap = eng.GetTelemetrySnapshot();
        // Structural guarantees only: zero emission before tsmom_10d + standardization warmup (>= 241 + 72 bars)
        // and before MinEffectiveObsForLive = 30 pooled observations; Bayesian shrinkage keeps |beta_c| bounded.
        check(gate && firstEmitStep > 241 + 72 && snap.TotalMaturedUpdates > 1000 && maxAbsBeta < 0.25d,
            "W13_RANDOM_WALK_WARMUP_AND_MIN_EFFECTIVE_OBS_GATE maxAbsBeta=" + maxAbsBeta.ToString("F4", CultureInfo.InvariantCulture) +
            " emitted=" + snap.EmittedCandidates.ToString(CultureInfo.InvariantCulture) +
            " evals=" + snap.TotalEvaluations.ToString(CultureInfo.InvariantCulture));
    }
}
