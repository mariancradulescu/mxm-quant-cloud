using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// Wave 1B (RC-1) Dev remediation, OPT-IN and default OFF: "remediationWave1bCalibratorConvergence": true.
/// When enabled (and only then):
///   1. the edge calibrator runs with ShrinkMode = SingleShrinkKish (one contraction c, not c^2; Kish SE);
///   2. the volatility regime credited at close is the regime used at the entry decision (stored per position);
///   3. IdleDecayMode = PerCellHorizon with the causal H1 decision clock (cells rejected as NO_NET_EDGE are not frozen);
///   4. the complete cycle (partial REDUCE legs + final leg) is observed once at the final close (implies R1 feed).
/// When absent or false every method is an exact identity and no telemetry key is emitted, so native_summary.json,
/// decisionDigestSha256 and cycles.csv stay byte-identical to main. No risk limit, cap, hurdle, prior, lambda, z or
/// threshold is changed. Decision-changing when enabled, by design. Economic status UNDEMONSTRATED.
/// </summary>
internal sealed class Wave1BCalibratorFlags
{
    internal const string ConfigKey = "remediationWave1bCalibratorConvergence";
    internal bool Enabled { get; }
    internal long EntryRegimesBound;
    internal long EntryRegimesFromDecision;
    internal long EntryRegimesFromFill;
    internal long ClosesAligned;
    internal long ClosesRegimeDiffersFromCloseTime;
    internal long ClosesWithoutEntryRegime;
    internal long ClockAdvances;
    internal long DecisionsCalibrated;
    internal long DecisionsClockBehindDecision;
    internal long DecisionsIdleDecayed;
    internal long WarmupRawBlendSuppressed;
    internal long ObservationsVetoedMissingEntryRegime;
    internal long ObservationsVetoedInvalidCompleteCycle;
    private bool _lastCloseMissingEntryRegime;
    private CausalOnlineEdgeCalibrator? _calibrator;
    private long _pendingDecisionTime = long.MinValue;
    private readonly Dictionary<(string Symbol, int Horizon), CausalVolatilityRegime> _pendingDecisionRegime = new();
    private readonly Dictionary<string, CausalVolatilityRegime> _entryRegimeByPosition = new(StringComparer.Ordinal);

    private Wave1BCalibratorFlags(bool enabled) => Enabled = enabled;

    internal static bool IsRequested(JsonElement cfg)
    {
        if (cfg.ValueKind != JsonValueKind.Object || !cfg.TryGetProperty(ConfigKey, out var v)) return false;
        if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_WAVE1B_CALIBRATOR_FLAG_INVALID");
        return v.GetBoolean();
    }

    internal static Wave1BCalibratorFlags Parse(JsonElement cfg)
    {
        var on = IsRequested(cfg);
        if (on && cfg.TryGetProperty(CompleteCycleCalibrationFeed.ConfigKey, out var r1) && r1.ValueKind == JsonValueKind.False)
            throw new Wave2Failure("INPUT_WAVE1B_REQUIRES_COMPLETE_CYCLE_FEED"); // fail-closed: requirement 4 cannot be switched off
        return new Wave1BCalibratorFlags(on);
    }

    /// <summary>Wave 1B calibrator configuration: the Wave2 configuration (lambda 0.96, z 0.25, n0 20) with the two RC-1 modes on.</summary>
    internal static CausalEdgeCalibratorConfig Wave1BConfig(CausalEdgeCalibratorConfig wave2) => wave2 with
    {
        ShrinkMode = CalibratorShrinkMode.SingleShrinkKish,
        IdleDecayMode = CalibratorIdleDecayMode.PerCellHorizon,
    };

    /// <summary>Identity when off (returns the legacy instance untouched).</summary>
    internal CausalOnlineEdgeCalibrator Calibrator(CausalOnlineEdgeCalibrator legacy, CausalEdgeCalibratorConfig wave2)
    {
        if (!Enabled) return legacy;
        _calibrator = new CausalOnlineEdgeCalibrator(Wave1BConfig(wave2));
        return _calibrator;
    }

    /// <summary>Advances the calibrator causal clock to the H1 decision time (identity when off).</summary>
    internal void AdvanceClock(CausalOnlineEdgeCalibrator calibrator, long decisionTimeMs)
    {
        if (!Enabled) return;
        calibrator.AdvanceCausalClock(decisionTimeMs);
        ClockAdvances++;
    }

    /// <summary>Records the regime used by CalibrateGrossEdgeBps for an admitted H1 decision (identity when off).</summary>
    internal void NoteDecisionRegime(long decisionTimeMs, string symbol, int horizon, CausalVolatilityRegime regime)
    {
        if (!Enabled) return;
        if (decisionTimeMs != _pendingDecisionTime) { _pendingDecisionRegime.Clear(); _pendingDecisionTime = decisionTimeMs; }
        _pendingDecisionRegime[(symbol, horizon)] = regime;
    }

    /// <summary>
    /// Binds the entry regime to a freshly opened position. H1 path: the regime of the decision made at decisionTimeMs.
    /// Sub-hour path (no calibrator decision): the regime classified causally from the volatility state at the fill.
    /// </summary>
    internal void BindEntryRegime(Position p, long decisionTimeMs, CausalOnlineEdgeCalibrator calibrator,
        Dictionary<string, double> ewmaShort, Dictionary<string, double> ewmaLong)
    {
        if (!Enabled) return;
        CausalVolatilityRegime regime;
        if (decisionTimeMs != long.MinValue && decisionTimeMs == _pendingDecisionTime && _pendingDecisionRegime.Remove((p.Symbol, p.Horizon), out var decided))
        {
            regime = decided;
            EntryRegimesFromDecision++;
        }
        else
        {
            regime = calibrator.ClassifyVolatilityRegime(VolRatio(p.Symbol, ewmaShort, ewmaLong));
            EntryRegimesFromFill++;
        }
        _entryRegimeByPosition[p.Id] = regime;
        EntryRegimesBound++;
    }

    /// <summary>Same ratio as the decision path in Program.cs (shortVol / longVol, 1.0 when longVol is ~0).</summary>
    internal static double VolRatio(string symbol, Dictionary<string, double> ewmaShort, Dictionary<string, double> ewmaLong)
    {
        var shortVol = ewmaShort.GetValueOrDefault(symbol, 0d);
        var longVol = ewmaLong.GetValueOrDefault(symbol, shortVol);
        return longVol > 1e-9d ? shortVol / longVol : 1.0d;
    }

    /// <summary>Identity when off. When on: the regime credited by ObserveIfMatured is the entry/decision regime.</summary>
    internal CausalVolatilityRegime AlignRegime(Position p, CausalVolatilityRegime closeTimeRegime)
    {
        if (!Enabled) return closeTimeRegime;
        if (!_entryRegimeByPosition.Remove(p.Id, out var entry))
        {
            ClosesWithoutEntryRegime++;
            _lastCloseMissingEntryRegime = true; // F4 fail-closed: ObservationVetoed() drops this calibrator observation
            return closeTimeRegime;
        }
        _lastCloseMissingEntryRegime = false;
        ClosesAligned++;
        if (entry != closeTimeRegime) ClosesRegimeDiffersFromCloseTime++;
        return entry;
    }

    /// <summary>
    /// F4 (audit PR #1299) fail-closed: identity (false) when off. When on, the calibrator observation of the close just processed is
    /// vetoed (consumed once) when the position had no bound entry regime (no close-time regime is ever credited) or when the R1
    /// complete-cycle observation was invalid (no fragmented residual is ever credited). Only the calibrator observation is dropped.
    /// </summary>
    internal bool ObservationVetoed(RemediationR1Flags r1)
    {
        if (!Enabled) return false;
        var missing = _lastCloseMissingEntryRegime;
        var invalid = r1.LastApplyInvalid;
        _lastCloseMissingEntryRegime = false;
        r1.LastApplyInvalid = false;
        if (missing) ObservationsVetoedMissingEntryRegime++;
        if (invalid) ObservationsVetoedInvalidCompleteCycle++;
        return missing || invalid;
    }

    /// <summary>
    /// F1 (audit PR #1299) fail-closed: identity (legacyWeight) when off. The legacy warm-up blend
    ///   calibratedGross = (w*calibrated + (1-w)*raw)*trust,  w = min(10, W)/10
    /// must never let idle decay re-admit the raw, uncalibrated signal. When on and the cell's evidence has been idle-decayed
    /// (IdleDecayFactor d &lt; 1), w is computed on the UNDECAYED evidence W/d (decay ages the calibrated estimate toward the neutral
    /// prior mu0 = 0 bps, it never moves weight from the calibrated estimate to the raw signal); a fully decayed cell (prior branch,
    /// W = 0) gets w = 1, i.e. exactly the prior estimate max(0, mu0 - z*sqrt(s0^2/n0)) = 0 bps. Consequence: the raw share of a cell
    /// can only shrink with evidence, never grow with elapsed time, so a cell with negative evidence cannot become admissible through
    /// the passage of time alone. Cells never decayed keep the legacy warm-up blend exactly. No new parameter.
    /// </summary>
    internal double WarmupBlendWeight(CalibratedEdgeEstimate est, double legacyWeight, CausalOnlineEdgeCalibrator calibrator, long decisionTimeMs)
    {
        if (!Enabled) return legacyWeight;
        DecisionsCalibrated++;
        if (calibrator.CausalClockUtcMs < decisionTimeMs) DecisionsClockBehindDecision++;
        var d = est.IdleDecayFactor;
        if (!(d < 1d)) return legacyWeight;
        DecisionsIdleDecayed++;
        var undecayed = d > 0d && est.EffectiveObservations > 0d ? est.EffectiveObservations / d : double.PositiveInfinity;
        var w = Math.Max(legacyWeight, Math.Min(10.0d, undecayed) / 10.0d);
        if (!double.IsFinite(w) || w > 1d) w = 1d;
        if (w > legacyWeight) WarmupRawBlendSuppressed++;
        return w;
    }

    internal Dictionary<string, object?> Telemetry() => new()
    {
        ["schema"] = "mxm.remediation.wave1b.causal-calibrator-convergence.v1",
        ["decisionChanging"] = true,
        ["riskLimitsChanged"] = false,
        ["economicVerdict"] = "UNDEMONSTRATED",
        ["enabled"] = Enabled,
        ["shrinkMode"] = _calibrator?.Config.ShrinkMode.ToString(),
        ["idleDecayMode"] = _calibrator?.Config.IdleDecayMode.ToString(),
        ["decayLambda"] = _calibrator?.Config.DecayLambda,
        ["priorPseudoCount"] = _calibrator?.Config.PriorPseudoCount,
        ["uncertaintyZ"] = _calibrator?.Config.UncertaintyZ,
        ["completeCycleFeedImplied"] = true,
        ["entryRegimesBound"] = EntryRegimesBound,
        ["entryRegimesFromDecision"] = EntryRegimesFromDecision,
        ["entryRegimesFromFill"] = EntryRegimesFromFill,
        ["closesAligned"] = ClosesAligned,
        ["closesRegimeDiffersFromCloseTime"] = ClosesRegimeDiffersFromCloseTime,
        ["closesWithoutEntryRegime"] = ClosesWithoutEntryRegime,
        ["idleDecayApplications"] = _calibrator?.IdleDecayApplications,
        ["idleDecayUnparsedTimeframe"] = _calibrator?.IdleDecayUnparsedTimeframe,
        ["calibratorTotalObserved"] = _calibrator?.TotalObserved,
        ["clockAdvances"] = ClockAdvances,
        ["decisionsCalibrated"] = DecisionsCalibrated,
        ["decisionsClockBehindDecision"] = DecisionsClockBehindDecision,
        ["decisionsIdleDecayed"] = DecisionsIdleDecayed,
        ["warmupRawBlendSuppressed"] = WarmupRawBlendSuppressed,
        ["observationsVetoedMissingEntryRegime"] = ObservationsVetoedMissingEntryRegime,
        ["observationsVetoedInvalidCompleteCycle"] = ObservationsVetoedInvalidCompleteCycle,
        ["idleDecayedCellWarmupPolicy"] = "UNDECAYED_EVIDENCE_WEIGHT_FAIL_CLOSED_TO_PRIOR",
    };

    /// <summary>Wave2Eval --selftest witnesses (T5 wiring under the REAL Wave2 configuration, lambda = 0.96).</summary>
    internal static void SelfTest(Action<bool, string> check)
    {
        var w2 = Program.Wave2EdgeCalibratorConfig;
        check(w2.DecayLambda == 0.96d && w2.UncertaintyZ == 0.25d && w2.PriorPseudoCount == 20d &&
              w2.ShrinkMode == CalibratorShrinkMode.LegacyV8DoubleShrink && w2.IdleDecayMode == CalibratorIdleDecayMode.Off,
            "WAVE1B_T5_WAVE2_CONFIG_IS_LAMBDA_096_AND_DEFAULT_LEGACY");
        var cfg1b = Wave1BConfig(w2);
        check(cfg1b.DecayLambda == 0.96d && cfg1b.UncertaintyZ == 0.25d && cfg1b.PriorPseudoCount == 20d &&
              cfg1b.PriorResidualVarianceBps2 == w2.PriorResidualVarianceBps2 && cfg1b.ObservationClipBps == w2.ObservationClipBps &&
              cfg1b.ShrinkMode == CalibratorShrinkMode.SingleShrinkKish && cfg1b.IdleDecayMode == CalibratorIdleDecayMode.PerCellHorizon,
            "WAVE1B_T5_ONLY_MODES_CHANGE_NO_NUMERIC_PARAMETER");

        // Flag parsing: absent/false => identity, invalid => fail-closed, R1 explicitly false => fail-closed.
        static JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
        var off = Parse(J("{}"));
        var legacyCal = new CausalOnlineEdgeCalibrator(w2);
        check(!off.Enabled && ReferenceEquals(off.Calibrator(legacyCal, w2), legacyCal) && !Parse(J("{\"" + ConfigKey + "\":false}")).Enabled,
            "WAVE1B_T5_DEFAULT_OFF_IDENTITY");
        var threwInvalid = false;
        try { Parse(J("{\"" + ConfigKey + "\":\"yes\"}")); } catch (Wave2Failure) { threwInvalid = true; }
        var threwR1Off = false;
        try { Parse(J("{\"" + ConfigKey + "\":true,\"" + CompleteCycleCalibrationFeed.ConfigKey + "\":false}")); } catch (Wave2Failure) { threwR1Off = true; }
        check(threwInvalid && threwR1Off, "WAVE1B_T5_INVALID_OR_R1_OFF_FAILS_CLOSED");
        check(RemediationR1Flags.Parse(J("{\"" + ConfigKey + "\":true}")).Enabled && !RemediationR1Flags.Parse(J("{}")).Enabled,
            "WAVE1B_T5_COMPLETE_CYCLE_FEED_IMPLIED_ONLY_WHEN_ON");

        // Regime alignment: decision regime (Low) is credited at close even if the close-time regime is High.
        var on = Parse(J("{\"" + ConfigKey + "\":true}"));
        var cal = on.Calibrator(legacyCal, w2);
        const long H = 3_600_000L;
        long t0 = 1_700_000_000_000L;
        var shortV = new Dictionary<string, double>(StringComparer.Ordinal) { ["EURUSD"] = 0.5d };
        var longV = new Dictionary<string, double>(StringComparer.Ordinal) { ["EURUSD"] = 1.0d };
        var decisionRegime = cal.ClassifyVolatilityRegime(VolRatio("EURUSD", shortV, longV));
        on.NoteDecisionRegime(t0, "EURUSD", 24, decisionRegime);
        var p = new Position { Id = "C1", Symbol = "EURUSD", Horizon = 24, Timeframe = "H24" };
        on.BindEntryRegime(p, t0, cal, shortV, longV);
        shortV["EURUSD"] = 2.0d; // regime at close moves to High
        var closeRegime = cal.ClassifyVolatilityRegime(VolRatio("EURUSD", shortV, longV));
        var credited = on.AlignRegime(p, closeRegime);
        check(decisionRegime == CausalVolatilityRegime.Low && closeRegime == CausalVolatilityRegime.High && credited == CausalVolatilityRegime.Low &&
              on.ClosesAligned == 1 && on.ClosesRegimeDiffersFromCloseTime == 1 && on.EntryRegimesFromDecision == 1,
            "WAVE1B_T5_REGIME_ALIGNED_DECISION_TO_UPDATE");
        check(off.AlignRegime(p, closeRegime) == closeRegime, "WAVE1B_T5_REGIME_ALIGNMENT_IDENTITY_WHEN_OFF");
        // A stale decision regime (different decision time) is never reused: the fill-time regime is taken instead.
        on.NoteDecisionRegime(t0 + H, "EURUSD", 24, CausalVolatilityRegime.Low);
        var p2 = new Position { Id = "C2", Symbol = "EURUSD", Horizon = 24, Timeframe = "H24" };
        on.BindEntryRegime(p2, t0 + 2 * H, cal, shortV, longV);
        check(on.AlignRegime(p2, CausalVolatilityRegime.Mid) == CausalVolatilityRegime.High && on.EntryRegimesFromFill == 1,
            "WAVE1B_T5_STALE_DECISION_REGIME_NOT_REUSED");

        // Idle decay through the causal clock: a cell frozen at NO_NET_EDGE recovers exploration weight after idle horizons.
        for (var i = 0; i < 60; i++)
            cal.ObserveIfMatured(new EdgeCalibrationObservation("fx|PISTAB_B2_VOLREGIME", "H24", CausalVolatilityRegime.Mid, 20d, -15d, t0 + i * 24 * H), t0 + i * 24 * H);
        var tLast = t0 + 59 * 24 * H;
        on.AdvanceClock(cal, tLast);
        var frozen = cal.CalibrateGrossEdgeBps("fx|PISTAB_B2_VOLREGIME", "H24", CausalVolatilityRegime.Mid, 20d);
        on.AdvanceClock(cal, tLast + 40L * 24 * H);
        var aged = cal.CalibrateGrossEdgeBps("fx|PISTAB_B2_VOLREGIME", "H24", CausalVolatilityRegime.Mid, 20d);
        check(frozen.CalibratedGrossEdgeBps == 0d && frozen.EffectiveObservations > 20d &&
              aged.EffectiveObservations < 10d && aged.IdleDecayFactor < 0.25d && aged.IdleDecayFactor > 0d,
            "WAVE1B_T5_IDLE_DECAY_UNFREEZES_EXPLORATION_WEIGHT");
        // F1 (audit PR #1299): the idle-decayed negative-evidence cell must NOT re-admit the raw signal through the warm-up blend.
        const double rawGross = 30d;
        var legacyW = Math.Min(10.0d, aged.EffectiveObservations) / 10.0d;
        var legacyBlend = legacyW * aged.CalibratedGrossEdgeBps + (1d - legacyW) * rawGross;
        var w1bW = on.WarmupBlendWeight(aged, legacyW, cal, tLast + 40L * 24 * H);
        var w1bBlend = w1bW * aged.CalibratedGrossEdgeBps + (1d - w1bW) * rawGross;
        check(legacyW < 1d && legacyBlend > 0d && w1bW == 1d && w1bBlend == 0d && aged.CalibratedGrossEdgeBps == 0d &&
              on.WarmupRawBlendSuppressed == 1 && on.DecisionsIdleDecayed == 1 && on.DecisionsClockBehindDecision == 0,
            "WAVE1B_F1_IDLE_DECAYED_NEGATIVE_CELL_NEVER_READMITS_RAW_SIGNAL");
        var vanished = cal.CalibrateGrossEdgeBpsAt("fx|PISTAB_B2_VOLREGIME", "H24", CausalVolatilityRegime.Mid, rawGross, tLast + 200_000L * 24 * H);
        check(on.WarmupBlendWeight(vanished, 0d, cal, tLast + 40L * 24 * H) == 1d && vanished.CalibratedGrossEdgeBps == 0d && vanished.IdleDecayFactor == 0d,
            "WAVE1B_F1_FULLY_DECAYED_CELL_FAILS_CLOSED_TO_PRIOR");
        check(on.WarmupBlendWeight(frozen, 0.3d, cal, tLast + 40L * 24 * H) == 0.3d && off.WarmupBlendWeight(aged, legacyW, cal, 0L) == legacyW &&
              off.DecisionsCalibrated == 0,
            "WAVE1B_F1_UNDECAYED_CELL_KEEPS_LEGACY_WARMUP_AND_IDENTITY_WHEN_OFF");
        // F1: low-evidence cell (3 observations, W < 10): the raw share is the pre-decay one and never grows with idle time.
        var calLow = new CausalOnlineEdgeCalibrator(Wave1BConfig(w2));
        for (var i = 0; i < 3; i++) calLow.ObserveIfMatured(new EdgeCalibrationObservation("fx|LOW", "H24", CausalVolatilityRegime.Mid, 20d, -10d, t0 + i * 24 * H), t0 + i * 24 * H);
        var tl = t0 + 2 * 24 * H;
        var e0 = calLow.CalibrateGrossEdgeBpsAt("fx|LOW", "H24", CausalVolatilityRegime.Mid, rawGross, tl);
        var e5 = calLow.CalibrateGrossEdgeBpsAt("fx|LOW", "H24", CausalVolatilityRegime.Mid, rawGross, tl + 5L * 24 * H);
        var e40 = calLow.CalibrateGrossEdgeBpsAt("fx|LOW", "H24", CausalVolatilityRegime.Mid, rawGross, tl + 40L * 24 * H);
        double Lw(CalibratedEdgeEstimate e) => Math.Min(10.0d, e.EffectiveObservations) / 10.0d;
        var w0 = on.WarmupBlendWeight(e0, Lw(e0), calLow, 0L);
        var w5 = on.WarmupBlendWeight(e5, Lw(e5), calLow, 0L);
        var w40 = on.WarmupBlendWeight(e40, Lw(e40), calLow, 0L);
        check(e0.IdleDecayFactor == 1d && e5.IdleDecayFactor < 1d && e40.IdleDecayFactor < e5.IdleDecayFactor && w0 < 1d &&
              Math.Abs(w5 - w0) < 1e-12d && Math.Abs(w40 - w0) < 1e-12d && Lw(e40) < w0 &&
              w40 * e40.CalibratedGrossEdgeBps + (1d - w40) * rawGross <= w0 * e0.CalibratedGrossEdgeBps + (1d - w0) * rawGross + 1e-12d,
            "WAVE1B_F1_RAW_SHARE_NEVER_GROWS_WITH_IDLE_TIME");
        check(on.WarmupBlendWeight(frozen, 0.3d, cal, tLast + 41L * 24 * H) == 0.3d && on.DecisionsClockBehindDecision == 1,
            "WAVE1B_F3_CLOCK_BEHIND_DECISION_IS_COUNTED");
        // F4 (audit PR #1299): fail-closed veto of the calibrator observation (missing entry regime / invalid complete cycle).
        var r1On = RemediationR1Flags.Parse(J("{\"" + ConfigKey + "\":true}"));
        var unbound = new Position { Id = "C9", Symbol = "EURUSD", Horizon = 24, Timeframe = "H24" };
        var creditedUnbound = on.AlignRegime(unbound, CausalVolatilityRegime.Mid);
        var vetoMissing = on.ObservationVetoed(r1On);
        var consumed = !on.ObservationVetoed(r1On);
        r1On.LastApplyInvalid = true;
        var vetoInvalid = on.ObservationVetoed(r1On);
        r1On.LastApplyInvalid = true;
        check(creditedUnbound == CausalVolatilityRegime.Mid && vetoMissing && consumed && vetoInvalid && r1On.LastApplyInvalid &&
              on.ObservationsVetoedMissingEntryRegime == 1 && on.ObservationsVetoedInvalidCompleteCycle == 1 && !off.ObservationVetoed(r1On),
            "WAVE1B_F4_OBSERVATION_VETO_FAIL_CLOSED_AND_IDENTITY_WHEN_OFF");
        on.AdvanceClock(cal, tLast); // the clock never moves backwards
        check(cal.CausalClockUtcMs == tLast + 40L * 24 * H && on.ClockAdvances == 3 && off.ClockAdvances == 0, "WAVE1B_T5_CLOCK_MONOTONE");
        var tel = on.Telemetry();
        check((string?)tel["economicVerdict"] == "UNDEMONSTRATED" && (bool?)tel["riskLimitsChanged"] == false && (bool?)tel["decisionChanging"] == true,
            "WAVE1B_T5_TELEMETRY_DECLARES_SCOPE");
    }
}
