// Wave 1B (RC-1) T5 statistical-consistency checks for CausalOnlineEdgeCalibrator under the REAL Wave2 configuration
// (DecayLambda = 0.96, UncertaintyZ = 0.25, n0 = 20, prior variance 25 bps^2: research/wave2eval/Program.cs Wave2EdgeCalibratorConfig).
// Synthetic and deterministic; nothing here is an economic qualification. Economic status UNDEMONSTRATED.
#nullable enable
using System;
using Mxm.Core.CleanSlate;

public static class Wave1BCausalCalibratorConvergenceChecks
{
    private const long H = 3_600_000L;
    private const string Cell = "fx|PISTAB_B2_VOLREGIME";

    // Mirror of Wave2EdgeCalibratorConfig (Mxm.Checks cannot reference Wave2Eval); asserted equal to it by Wave2Eval --selftest.
    private static CausalEdgeCalibratorConfig Wave2Legacy() => new() { DecayLambda = 0.96d, UncertaintyZ = 0.25d };
    private static CausalEdgeCalibratorConfig Wave2Wave1B() => Wave2Legacy() with
    {
        ShrinkMode = CalibratorShrinkMode.SingleShrinkKish,
        IdleDecayMode = CalibratorIdleDecayMode.PerCellHorizon,
    };

    public static void Run(Action<bool, string> check)
    {
        var lam = 0.96d;
        var n0 = 20d;
        var wMax = 1d / (1d - lam);          // 25
        var cMax = wMax / (wMax + n0);       // 25/45 = 0.5556
        var kishMax = (1d + lam) / (1d - lam); // 49

        // ---- 0. defaults are the legacy behaviour; invalid enum values are rejected ----
        var def = new CausalEdgeCalibratorConfig();
        check(def.ShrinkMode == CalibratorShrinkMode.LegacyV8DoubleShrink && def.IdleDecayMode == CalibratorIdleDecayMode.Off,
            "WAVE1B_T5_DEFAULT_MODES_ARE_LEGACY");
        check(!CausalOnlineEdgeCalibrator.IsValidConfig(def with { ShrinkMode = (CalibratorShrinkMode)7 }) &&
              !CausalOnlineEdgeCalibrator.IsValidConfig(def with { IdleDecayMode = (CalibratorIdleDecayMode)9 }),
            "WAVE1B_T5_UNDEFINED_MODE_REJECTED");

        // ---- 1. convergence at constant realized edge +20 / +30 bps: ONE shrink c (new) vs c^2 (legacy) ----
        foreach (var g in new[] { 20d, 30d })
        {
            var calL = new CausalOnlineEdgeCalibrator(Wave2Legacy());
            var calN = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            long t = 1_700_000_000_000L;
            for (var i = 0; i < 400; i++)
            {
                t += 1 * H; // H1 cell observed every horizon: no idle decay
                var o = new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, 25d, g, t);
                calL.ObserveIfMatured(o, t);
                calN.ObserveIfMatured(o, t);
            }
            var eL = calL.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 25d);
            var eN = calN.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 25d);
            var gi = (int)g;
            check(Math.Abs(eN.EffectiveObservations - wMax) < 1e-5d && Math.Abs(eL.EffectiveObservations - wMax) < 1e-5d,
                "WAVE1B_T5_EWMA_WEIGHT_SATURATES_AT_25_LAMBDA_096_G" + gi);
            var wN = eN.EffectiveObservations;
            var cN = wN / (wN + n0);
            // pre-penalty transmission: new = c*g (single shrink), legacy = c^2*g (double shrink)
            check(Math.Abs(eN.CalibratedGrossEdgeBps + eN.UncertaintyPenaltyBps - cN * g) < 1e-9d,
                "WAVE1B_T5_SINGLE_SHRINK_BLEND_EQUALS_C_TIMES_MEAN_G" + gi);
            check(Math.Abs(eL.CalibratedGrossEdgeBps + eL.UncertaintyPenaltyBps - cN * cN * g) < 1e-9d,
                "WAVE1B_T5_LEGACY_WITNESS_BLEND_EQUALS_C_SQUARED_G" + gi);
            check(eN.CalibratedGrossEdgeBps / g > 0.54d && eL.CalibratedGrossEdgeBps / g < 0.3087d && Math.Abs(cMax * cMax - 0.30864d) < 1e-5d,
                "WAVE1B_T5_NO_30_9_PCT_CAP_TRANSMISSION_ABOVE_54_PCT_G" + gi);
            check(double.IsFinite(eN.UncertaintyPenaltyBps) && eN.UncertaintyPenaltyBps > 0d && eN.UncertaintyPenaltyBps < 0.25d * g,
                "WAVE1B_T5_PENALTY_FINITE_POSITIVE_BOUNDED_G" + gi);
            check(Math.Abs(eN.KishEffectiveObservations - kishMax) < 1e-4d, "WAVE1B_T5_KISH_LIMIT_49_AT_LAMBDA_096_G" + gi);
        }

        // ---- 1b. slope path: realized == predicted (varying) => alpha = 1, blended = c*raw (not c^2*raw) ----
        {
            var calN = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            var calL = new CausalOnlineEdgeCalibrator(Wave2Legacy());
            long t = 1_700_000_000_000L;
            for (var i = 0; i < 400; i++)
            {
                t += H;
                var pred = 10d + (i % 5) * 5d;
                var o = new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, pred, pred, t);
                calN.ObserveIfMatured(o, t);
                calL.ObserveIfMatured(o, t);
            }
            var eN = calN.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 30d);
            var eL = calL.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 30d);
            var c = eN.EffectiveObservations / (eN.EffectiveObservations + n0);
            check(Math.Abs(eN.CausalSlopeAlpha - 1d) < 1e-9d && Math.Abs(eN.CalibratedGrossEdgeBps + eN.UncertaintyPenaltyBps - c * 30d) < 1e-6d,
                "WAVE1B_T5_SLOPE_PATH_SINGLE_SHRINK");
            check(Math.Abs(eL.CausalSlopeAlpha - c) < 1e-9d, "WAVE1B_T5_LEGACY_WITNESS_SLOPE_SHRUNK_BY_C");
        }

        // ---- 2. Kish n_eff exactness at lambda = 0.96 for every N (closed form) and SE sanity ----
        {
            var cal = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            long t = 1_700_000_000_000L;
            var exact = true; var finite = true; var positive = true;
            var lamN = 1d; var lam2N = 1d;
            for (var n = 1; n <= 300; n++)
            {
                t += H;
                cal.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, 20d, (n % 7) - 3d, t), t);
                lamN *= lam; lam2N *= lam * lam;
                var wExact = (1d - lamN) / (1d - lam);
                var v2Exact = (1d - lam2N) / (1d - lam * lam);
                var e = cal.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 20d);
                if (Math.Abs(e.KishEffectiveObservations - wExact * wExact / v2Exact) > 1e-8d * Math.Max(1d, wExact)) exact = false;
                if (!double.IsFinite(e.UncertaintyPenaltyBps) || !double.IsFinite(e.CalibratedGrossEdgeBps) || !double.IsFinite(e.KishEffectiveObservations)) finite = false;
                if (!(e.UncertaintyPenaltyBps > 0d)) positive = false;
            }
            check(exact, "WAVE1B_T5_KISH_NEFF_EXACT_CLOSED_FORM_N1_TO_300");
            check(finite, "WAVE1B_T5_SE_NO_NAN_OR_INF");
            check(positive, "WAVE1B_T5_SE_STRICTLY_POSITIVE");
            // single observation: Kish = 1 => dispersion unknown => prior variance used (no zero SE)
            var one = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            one.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, 20d, 20d, 1000L), 1000L);
            var e1 = one.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 20d);
            check(Math.Abs(e1.KishEffectiveObservations - 1d) < 1e-12d && e1.UncertaintyPenaltyBps > 0d && double.IsFinite(e1.UncertaintyPenaltyBps),
                "WAVE1B_T5_SINGLE_OBSERVATION_SE_USES_PRIOR_VARIANCE");
        }

        // ---- 2b. SE calibration by deterministic Monte Carlo: sd of the EWMA mean == sigma/sqrt(Kish) (legacy W-scale overstates) ----
        {
            const int reps = 400;
            const double sigma = 10d;
            ulong state = 0x9E3779B97F4A7C15UL;
            double Uniform() { state = state * 6364136223846793005UL + 1442695040888963407UL; return ((state >> 11) * (1.0d / 9007199254740992d)); }
            double Normal() { var s = 0d; for (var k = 0; k < 12; k++) s += Uniform(); return s - 6d; }
            var sum = 0d; var sumSq = 0d;
            for (var r = 0; r < reps; r++)
            {
                var cal = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
                long t = 1_700_000_000_000L;
                for (var i = 0; i < 300; i++) { t += H; cal.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, 20d, 40d + sigma * Normal(), t), t); }
                var e = cal.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 20d);
                var c = e.EffectiveObservations / (e.EffectiveObservations + n0);
                var m = (e.CalibratedGrossEdgeBps + e.UncertaintyPenaltyBps) / c; // alpha = 0 (constant pred), mu0 = 0
                sum += m; sumSq += m * m;
            }
            var mean = sum / reps;
            var sd = Math.Sqrt(Math.Max(0d, sumSq / reps - mean * mean));
            var kishSe = sigma / Math.Sqrt(kishMax);  // 1.4286
            var legacyWSe = sigma / Math.Sqrt(wMax);  // 2.0
            check(Math.Abs(mean - 40d) < 0.5d, "WAVE1B_T5_EWMA_MEAN_UNBIASED_MONTE_CARLO");
            check(Math.Abs(sd / kishSe - 1d) < 0.12d && Math.Abs(sd / legacyWSe - 1d) > 0.2d, "WAVE1B_T5_SE_MATCHES_KISH_NEFF_MONTE_CARLO");
        }

        // ---- 3. regime alignment witness (Core mechanism): crediting a different regime starves the decision cell ----
        {
            var cal = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            long t = 1_700_000_000_000L;
            for (var i = 0; i < 50; i++) { t += 24 * H; cal.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.High, 20d, 30d, t), t); }
            cal.AdvanceCausalClock(t);
            var decidedLow = cal.CalibrateGrossEdgeBps(Cell, "H24", CausalVolatilityRegime.Low, 20d);
            var credHigh = cal.CalibrateGrossEdgeBps(Cell, "H24", CausalVolatilityRegime.High, 20d);
            check(decidedLow.EffectiveObservations == 0d && credHigh.EffectiveObservations > 20d,
                "WAVE1B_T5_MISALIGNED_REGIME_NEVER_UPDATES_DECISION_CELL");
            var aligned = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            t = 1_700_000_000_000L;
            for (var i = 0; i < 50; i++) { t += 24 * H; aligned.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.Low, 20d, 30d, t), t); }
            aligned.AdvanceCausalClock(t);
            var e = aligned.CalibrateGrossEdgeBps(Cell, "H24", CausalVolatilityRegime.Low, 20d);
            check(e.EffectiveObservations > 20d && e.CalibratedGrossEdgeBps > 0.5d * 30d, "WAVE1B_T5_ALIGNED_REGIME_UPDATES_DECISION_CELL");
        }

        // ---- 4. causal idle decay: exits the permanent NO_NET_EDGE block, deterministic, read-only, no lookahead ----
        {
            var cfg = Wave2Wave1B();
            CausalOnlineEdgeCalibrator Build()
            {
                var c = new CausalOnlineEdgeCalibrator(cfg);
                long tt = 1_700_000_000_000L;
                for (var i = 0; i < 60; i++) { tt += 24 * H; c.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.Mid, 20d, -15d, tt), tt); }
                return c;
            }
            var a = Build(); var b = Build();
            long tLast = 1_700_000_000_000L + 60L * 24 * H;
            var fresh = a.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tLast);
            var oneHorizon = a.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tLast + 47L * H);
            var aged = a.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tLast + 30L * 24 * H);
            var agedB = b.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tLast + 30L * 24 * H);
            var expectedD = CausalOnlineEdgeCalibrator.PowLambda(lam, 29);
            check(fresh.CalibratedGrossEdgeBps == 0d && fresh.EffectiveObservations > 20d && fresh.IdleDecayFactor == 1d,
                "WAVE1B_T5_NEGATIVE_CELL_BLOCKED_AT_ZERO_BEFORE_IDLE");
            check(oneHorizon.IdleDecayFactor == 1d, "WAVE1B_T5_FIRST_HORIZON_IS_NOT_IDLE");
            check(Math.Abs(aged.IdleDecayFactor - expectedD) < 1e-15d && Math.Abs(aged.EffectiveObservations - expectedD * fresh.EffectiveObservations) < 1e-9d,
                "WAVE1B_T5_IDLE_DECAY_LAMBDA_PER_IDLE_HORIZON");
            // Wave2Eval blends raw signal back in as EffectiveObservations falls below 10 (warmupBlendW = min(10, W)/10).
            check(aged.EffectiveObservations < 10d, "WAVE1B_T5_IDLE_DECAY_EXITS_PERMANENT_NO_NET_EDGE_BLOCK");
            check(aged == agedB, "WAVE1B_T5_IDLE_DECAY_DETERMINISTIC");
            var again = a.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tLast);
            check(again == fresh, "WAVE1B_T5_IDLE_DECAY_READ_ONLY");
            var past = a.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tLast - 100L * H);
            check(past == fresh, "WAVE1B_T5_IDLE_DECAY_NO_LOOKAHEAD_NO_NEGATIVE_TIME");
            check(!a.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.Mid, 20d, 50d, tLast + 5L * H), tLast), "WAVE1B_T5_FUTURE_OBSERVATION_STILL_REJECTED");
            // a positive cell decays toward the neutral prior and its relative uncertainty grows
            var pos = new CausalOnlineEdgeCalibrator(cfg);
            long tp = 1_700_000_000_000L;
            for (var i = 0; i < 60; i++) { tp += 24 * H; pos.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.Mid, 20d, 30d + (i % 3), tp), tp); }
            var p0 = pos.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tp);
            var p1 = pos.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tp + 30L * 24 * H);
            check(p1.CalibratedGrossEdgeBps < p0.CalibratedGrossEdgeBps && p1.UncertaintyPenaltyBps > p0.UncertaintyPenaltyBps,
                "WAVE1B_T5_IDLE_DECAY_TOWARD_PRIOR_WITH_MORE_UNCERTAINTY");
            // the next observation after idle starts from the decayed evidence (same causal rule at update time)
            var w0 = p1.EffectiveObservations;
            pos.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.Mid, 20d, 30d, tp + 30L * 24 * H), tp + 30L * 24 * H);
            var p2 = pos.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tp + 30L * 24 * H);
            check(Math.Abs(p2.EffectiveObservations - (lam * w0 + 1d)) < 1e-9d && pos.IdleDecayApplications == 1L,
                "WAVE1B_T5_UPDATE_AFTER_IDLE_USES_DECAYED_EVIDENCE");
            // Off mode: explicit time is ignored (legacy identity)
            var off = new CausalOnlineEdgeCalibrator(Wave2Legacy());
            tp = 1_700_000_000_000L;
            for (var i = 0; i < 10; i++) { tp += 24 * H; off.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H24", CausalVolatilityRegime.Mid, 20d, 30d, tp), tp); }
            check(off.CalibrateGrossEdgeBpsAt(Cell, "H24", CausalVolatilityRegime.Mid, 20d, tp + 1000L * 24 * H) == off.CalibrateGrossEdgeBps(Cell, "H24", CausalVolatilityRegime.Mid, 20d),
                "WAVE1B_T5_IDLE_DECAY_OFF_IS_LEGACY_IDENTITY");
            check(CausalOnlineEdgeCalibrator.CellHorizonMs("H24") == 24 * H && CausalOnlineEdgeCalibrator.CellHorizonMs("M15") == 15 * 60_000L &&
                  CausalOnlineEdgeCalibrator.CellHorizonMs("H") == 0L && CausalOnlineEdgeCalibrator.CellHorizonMs("X4") == 0L && CausalOnlineEdgeCalibrator.CellHorizonMs("H2x") == 0L,
                "WAVE1B_T5_CELL_HORIZON_PARSE_FAIL_SAFE");
        }

        // ---- 5. complete cycle (partial REDUCE + final close) => ONE aggregated observation ----
        {
            var cal = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            // 4 units at entry mid 100 (EUR per price 1): partial 2 units +3/unit (gross +6, net +5.6); residual 2 units -2/unit (gross -4, net -4.4)
            var full = CompleteCycleCalibrationFeed.CompleteCycle(-4m, -4.4m, 2m, 6m, 5.6m, 4m, 100m, 1m);
            var residual = CompleteCycleCalibrationFeed.Residual(-4m, -4.4m, 2m, 100m, 1m);
            var before = cal.TotalObserved;
            check(cal.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, 20d, full.GrossBps, 1000L), 1000L),
                "WAVE1B_T5_COMPLETE_CYCLE_ACCEPTED");
            var e = cal.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 20d);
            check(cal.TotalObserved - before == 1 && Math.Abs(e.EffectiveObservations - 1d) < 1e-12d, "WAVE1B_T5_ONE_OBSERVATION_PER_CYCLE");
            check(Math.Abs(full.GrossBps - 50d) < 1e-9d && Math.Abs(residual.GrossBps + 200d) < 1e-9d &&
                  Math.Abs(e.EmpiricalBayesMeanGrossBps - 50d * 1d / 21d) < 1e-9d, "WAVE1B_T5_CYCLE_GROSS_INCLUDES_PARTIAL_LEG");
        }

        // ---- 6. continuity at W -> 0 and legacy bit-identity of the default configuration ----
        {
            var cal = new CausalOnlineEdgeCalibrator(Wave2Wave1B());
            var empty = cal.CalibrateGrossEdgeBps(Cell, "H1", CausalVolatilityRegime.Mid, 20d);
            cal.ObserveIfMatured(new EdgeCalibrationObservation(Cell, "H1", CausalVolatilityRegime.Mid, 20d, 10d, 1000L), 1000L);
            var vanished = cal.CalibrateGrossEdgeBpsAt(Cell, "H1", CausalVolatilityRegime.Mid, 20d, 1000L + 100_000L * H);
            check(empty.CalibratedGrossEdgeBps == vanished.CalibratedGrossEdgeBps && empty.UncertaintyPenaltyBps == vanished.UncertaintyPenaltyBps,
                "WAVE1B_T5_FULLY_DECAYED_CELL_EQUALS_EMPTY_PRIOR");
            var a = new CausalOnlineEdgeCalibrator(Wave2Legacy());
            var b = new CausalOnlineEdgeCalibrator(Wave2Legacy() with { ShrinkMode = CalibratorShrinkMode.LegacyV8DoubleShrink, IdleDecayMode = CalibratorIdleDecayMode.Off });
            var same = true;
            long t = 1_700_000_000_000L;
            for (var i = 0; i < 120; i++)
            {
                t += (i % 9 + 1) * 7 * H;
                var o = new EdgeCalibrationObservation(Cell, "H4", (CausalVolatilityRegime)(i % 3), 10d + (i % 11), -20d + (i * 37 % 53), t);
                a.ObserveIfMatured(o, t); b.ObserveIfMatured(o, t);
                for (var r = 0; r < 3; r++)
                    if (a.CalibrateGrossEdgeBps(Cell, "H4", (CausalVolatilityRegime)r, 25d) != b.CalibrateGrossEdgeBps(Cell, "H4", (CausalVolatilityRegime)r, 25d)) same = false;
            }
            check(same, "WAVE1B_T5_DEFAULT_CONFIG_BIT_IDENTICAL_LEGACY");
        }
    }
}
