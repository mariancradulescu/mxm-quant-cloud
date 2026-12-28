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
        if (Enabled) calibrator.AdvanceCausalClock(decisionTimeMs);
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
        if (!_entryRegimeByPosition.Remove(p.Id, out var entry)) { ClosesWithoutEntryRegime++; return closeTimeRegime; }
        ClosesAligned++;
        if (entry != closeTimeRegime) ClosesRegimeDiffersFromCloseTime++;
        return entry;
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
        on.AdvanceClock(cal, tLast); // the clock never moves backwards
        check(cal.CausalClockUtcMs == tLast + 40L * 24 * H, "WAVE1B_T5_CLOCK_MONOTONE");
        var tel = on.Telemetry();
        check((string?)tel["economicVerdict"] == "UNDEMONSTRATED" && (bool?)tel["riskLimitsChanged"] == false && (bool?)tel["decisionChanging"] == true,
            "WAVE1B_T5_TELEMETRY_DECLARES_SCOPE");
    }
}
