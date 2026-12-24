// R1 remediation checks (synthetic, no economic qualification): complete-cycle calibration feed.
// Witnesses: (1) no partial leg -> bit-identical to the legacy residual observation; (2) partial REDUCE legs are
// included on the entry notional; (3) the residual-only observation is biased when a favorable partial was banked;
// (4) fail-closed on invalid inputs; (5) the calibrator fed residual-only legs freezes at zero edge while the same
// cycles fed complete stay positive (mechanism of REJECT_NO_NET_EDGE inactivity), with NO change to calibrator config.
#nullable enable
using System;
using Mxm.Core.CleanSlate;

public static class RemediationR1CompleteCycleFeedChecks
{
    public static void Run(Action<bool, string> check)
    {
        // (1) identity without partials
        var legacy = CompleteCycleCalibrationFeed.Residual(1.25m, 0.80m, 2m, 2500m, 0.9m);
        var cycle = CompleteCycleCalibrationFeed.CompleteCycle(1.25m, 0.80m, 2m, 0m, 0m, 0m, 2500m, 0.9m);
        check(cycle.Valid && !cycle.IncludesPartials && cycle == legacy with { IncludesPartials = false }, "R1_NO_PARTIAL_IDENTICAL_TO_LEGACY");
        var cycle2 = CompleteCycleCalibrationFeed.CompleteCycle(1.25m, 0.80m, 2m, 0m, 0m, 2m, 2500m, 0.9m);
        check(cycle2 == legacy, "R1_NO_PARTIAL_EXPLICIT_INITIAL_UNITS_IDENTICAL");

        // (2) partial leg included on the ENTRY notional: 4 units entered at 100 (EUR per price 1),
        // 2 units reduced at +3/unit (gross +6, net +5.6), residual 2 units stopped at -2/unit (gross -4, net -4.4).
        var res = CompleteCycleCalibrationFeed.Residual(-4m, -4.4m, 2m, 100m, 1m);
        var full = CompleteCycleCalibrationFeed.CompleteCycle(-4m, -4.4m, 2m, 6m, 5.6m, 4m, 100m, 1m);
        check(Math.Abs(res.GrossBps - (-200d)) < 1e-9 && Math.Abs(res.NetBps - (-220d)) < 1e-9, "R1_LEGACY_RESIDUAL_ONLY_VALUES");
        check(full.Valid && full.IncludesPartials && Math.Abs(full.GrossBps - 50d) < 1e-9 && Math.Abs(full.NetBps - 30d) < 1e-9 &&
              Math.Abs(full.CostBps - 20d) < 1e-9, "R1_COMPLETE_CYCLE_VALUES");
        // (3) sign flip: the executed cycle was profitable, the residual-only observation says it lost.
        check(full.NetBps > 0d && res.NetBps < 0d, "R1_RESIDUAL_ONLY_SIGN_BIAS_WITNESS");
        // Cycle-level NET in EUR is preserved exactly (bps * notional / 1e4 == 5.6 - 4.4).
        check(Math.Abs(full.NetBps * 400d / 10_000d - 1.2d) < 1e-12, "R1_COMPLETE_CYCLE_NET_EUR_RECONCILES");

        // (4) fail-closed
        check(!CompleteCycleCalibrationFeed.CompleteCycle(1m, 1m, 0m, 0m, 0m, 0m, 100m, 1m).Valid, "R1_ZERO_RESIDUAL_UNITS_INVALID");
        check(!CompleteCycleCalibrationFeed.CompleteCycle(1m, 1m, 2m, 0m, 0m, 1m, 100m, 1m).Valid, "R1_INITIAL_BELOW_RESIDUAL_INVALID");
        check(!CompleteCycleCalibrationFeed.CompleteCycle(1m, 1m, 2m, 0m, 0m, 2m, 0m, 1m).Valid, "R1_ZERO_ENTRY_MID_INVALID");
        check(!CompleteCycleCalibrationFeed.CompleteCycle(1m, 1m, 2m, 0m, 0m, 2m, 100m, 0m).Valid, "R1_ZERO_FX_INVALID");
        check(!CompleteCycleCalibrationFeed.CompleteCycle(decimal.MaxValue, 1m, 2m, decimal.MaxValue, 0m, 4m, 100m, 1m).Valid, "R1_OVERFLOW_INVALID");

        // (5) mechanism witness on the UNCHANGED canonical calibrator configuration.
        var cfg = new CausalEdgeCalibratorConfig();
        var calResidual = new CausalOnlineEdgeCalibrator(cfg);
        var calComplete = new CausalOnlineEdgeCalibrator(cfg);
        const long H = 3_600_000L;
        long t = 1_700_000_000_000L;
        for (var i = 0; i < 40; i++)
        {
            t += 24 * H;
            // predicted gross varies so the calibrator slope is identifiable; each cycle banks a favorable partial.
            var pred = 40d + (i % 5) * 10d;
            var residualGross = -0.6d * pred;          // residual leg after the favorable partial: adverse
            var completeGross = 0.5d * pred;           // whole executed cycle: favorable
            calResidual.ObserveIfMatured(new EdgeCalibrationObservation("CryptoCfd|MH-TSR", "H1", CausalVolatilityRegime.Mid, pred, residualGross, t), t);
            calComplete.ObserveIfMatured(new EdgeCalibrationObservation("CryptoCfd|MH-TSR", "H1", CausalVolatilityRegime.Mid, pred, completeGross, t), t);
        }
        var eR = calResidual.CalibrateGrossEdgeBps("CryptoCfd|MH-TSR", "H1", CausalVolatilityRegime.Mid, 60d);
        var eC = calComplete.CalibrateGrossEdgeBps("CryptoCfd|MH-TSR", "H1", CausalVolatilityRegime.Mid, 60d);
        check(eR.InputValid && eR.CalibratedGrossEdgeBps == 0d, "R1_RESIDUAL_ONLY_FEED_FREEZES_AT_ZERO_EDGE");
        check(eC.InputValid && eC.CalibratedGrossEdgeBps > 0d, "R1_COMPLETE_CYCLE_FEED_KEEPS_POSITIVE_EDGE");
        check(cfg == new CausalEdgeCalibratorConfig(), "R1_CALIBRATOR_CONFIG_UNCHANGED");
    }
}
