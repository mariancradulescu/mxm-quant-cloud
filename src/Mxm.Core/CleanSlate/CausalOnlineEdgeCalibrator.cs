// MXM Val 8 Component A — Strictly Causal Online Empirical-Bayes EWMA Edge & True-Cost Calibrator.
//
// Design contract:
//  * Pure C# .NET 10, deterministic, in-memory reconstructible, ZERO LocalStorage, ZERO file I/O,
//    ZERO DateTime.UtcNow, ZERO Random, ZERO hardcoded symbols/dates.
//  * Arithmetic restricted to + - * / and Math.Sqrt (no Math.Exp/Log/Pow).
//  * Strict anti-lookahead: observations with CloseTimeUtcMs > decisionTimeUtcMs are rejected fail-closed.
//  * Buckets are strictly generic: (FamilyId, Timeframe, VolatilityRegime) where VolatilityRegime is
//    computed causally from sigmaShort / sigmaLong.
//  * Neutral conservative zero-prior (mu_0 = 0 bps, n_0 = 20 pseudo-observations):
//    buckets earn positive calibrated gross edge from realized matured episodes, not fixed multipliers.
//  * Tracks TrueRoundTripCostBps including causal EWMA of stopFillBeyondStopBps (XIX-A v2).
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public enum CausalVolatilityRegime
{
    Low = 0,
    Mid = 1,
    High = 2,
}

public sealed record CausalEdgeCalibratorConfig
{
    /// <summary>EWMA decay factor lambda in (0, 1); default 59/60 (~60 effective observations).</summary>
    public double DecayLambda { get; init; } = 59.0d / 60.0d;
    /// <summary>Conservative Empirical Bayes prior mean in bps (zero prior).</summary>
    public double PriorMeanGrossBps { get; init; } = 0.0d;
    /// <summary>Empirical Bayes pseudo-observation strength n_0.</summary>
    public double PriorPseudoCount { get; init; } = 20.0d;
    /// <summary>Uncertainty LCB multiplier z_unc (>= 0).</summary>
    public double UncertaintyZ { get; init; } = 0.50d;
    /// <summary>Prior residual variance in bps^2 for LCB uncertainty shrinkage.</summary>
    public double PriorResidualVarianceBps2 { get; init; } = 25.0d;
    /// <summary>Conservative prior stop-tail cost as a fraction of current spread bps before observations.</summary>
    public double PriorStopTailSpreadFraction { get; init; } = 0.25d;
    /// <summary>Symmetric clip for observed gross/pred bps to guard against extreme data outliers.</summary>
    public double ObservationClipBps { get; init; } = 500.0d;
    /// <summary>Thresholds for VolatilityRegime = sigmaShort / sigmaLong.</summary>
    public double LowVolRatioThreshold { get; init; } = 0.80d;
    public double HighVolRatioThreshold { get; init; } = 1.25d;
}

public readonly record struct EdgeCalibrationObservation(
    string FamilyId,
    string Timeframe,
    CausalVolatilityRegime VolatilityRegime,
    double PredictedGrossEdgeBps,
    double RealizedGrossBps,
    long CloseTimeUtcMs,
    double StopTailBeyondBps = 0d,
    string? StopTailKey = null);

public readonly record struct CalibratedEdgeEstimate(
    double CalibratedGrossEdgeBps,
    double EmpiricalBayesMeanGrossBps,
    double CausalSlopeAlpha,
    double UncertaintyPenaltyBps,
    double EffectiveObservations,
    bool InputValid);

public sealed class CausalOnlineEdgeCalibrator
{
    private sealed class BucketState
    {
        public double Weight;
        public double SumGross;
        public double SumGrossSq;
        public double SumPred;
        public double SumPredSq;
        public double SumPredGross;
    }

    private sealed class TailState
    {
        public double Weight;
        public double SumTailBps;
    }

    private readonly CausalEdgeCalibratorConfig _cfg;
    private readonly Dictionary<(string FamilyId, string Timeframe, CausalVolatilityRegime Regime), BucketState> _buckets = new();
    private readonly Dictionary<string, TailState> _stopTailByKey = new(StringComparer.Ordinal);
    private int _totalObserved;
    private int _ignoredFutureCount;

    public CausalOnlineEdgeCalibrator(CausalEdgeCalibratorConfig? config = null)
    {
        var cfg = config ?? new CausalEdgeCalibratorConfig();
        if (!IsValidConfig(cfg))
            throw new ArgumentException("Invalid CausalEdgeCalibratorConfig.", nameof(config));
        _cfg = cfg;
    }

    public int TotalObserved => _totalObserved;
    public int IgnoredFutureObservations => _ignoredFutureCount;

    public static bool IsValidConfig(CausalEdgeCalibratorConfig? cfg)
    {
        if (cfg is null) return false;
        if (!double.IsFinite(cfg.DecayLambda) || cfg.DecayLambda <= 0d || cfg.DecayLambda >= 1.0d) return false;
        if (!double.IsFinite(cfg.PriorMeanGrossBps)) return false;
        if (!double.IsFinite(cfg.PriorPseudoCount) || cfg.PriorPseudoCount <= 0d) return false;
        if (!double.IsFinite(cfg.UncertaintyZ) || cfg.UncertaintyZ < 0d) return false;
        if (!double.IsFinite(cfg.PriorResidualVarianceBps2) || cfg.PriorResidualVarianceBps2 < 0d) return false;
        if (!double.IsFinite(cfg.PriorStopTailSpreadFraction) || cfg.PriorStopTailSpreadFraction < 0d) return false;
        if (!double.IsFinite(cfg.ObservationClipBps) || cfg.ObservationClipBps <= 0d) return false;
        if (!double.IsFinite(cfg.LowVolRatioThreshold) || cfg.LowVolRatioThreshold <= 0d) return false;
        if (!double.IsFinite(cfg.HighVolRatioThreshold) || cfg.HighVolRatioThreshold <= cfg.LowVolRatioThreshold) return false;
        return true;
    }

    public CausalVolatilityRegime ClassifyVolatilityRegime(double volatilityRatio)
    {
        if (!double.IsFinite(volatilityRatio) || volatilityRatio <= 0d)
            return CausalVolatilityRegime.Mid;
        if (volatilityRatio < _cfg.LowVolRatioThreshold)
            return CausalVolatilityRegime.Low;
        if (volatilityRatio > _cfg.HighVolRatioThreshold)
            return CausalVolatilityRegime.High;
        return CausalVolatilityRegime.Mid;
    }

    /// <summary>
    /// Strictly causal update: ignores any observation with CloseTimeUtcMs > decisionTimeUtcMs
    /// or non-finite values. Returns true iff the observation was accepted.
    /// </summary>
    public bool ObserveIfMatured(EdgeCalibrationObservation obs, long decisionTimeUtcMs)
    {
        if (string.IsNullOrWhiteSpace(obs.FamilyId) || string.IsNullOrWhiteSpace(obs.Timeframe))
            return false;
        if (!double.IsFinite(obs.PredictedGrossEdgeBps) || !double.IsFinite(obs.RealizedGrossBps))
            return false;
        if (!double.IsFinite(obs.StopTailBeyondBps) || obs.StopTailBeyondBps < 0d)
            return false;
        if (obs.CloseTimeUtcMs > decisionTimeUtcMs)
        {
            _ignoredFutureCount++;
            return false;
        }

        var key = (obs.FamilyId, obs.Timeframe, obs.VolatilityRegime);
        if (!_buckets.TryGetValue(key, out var st))
        {
            st = new BucketState();
            _buckets[key] = st;
        }

        var pred = Clip(obs.PredictedGrossEdgeBps, _cfg.ObservationClipBps);
        var gross = Clip(obs.RealizedGrossBps, _cfg.ObservationClipBps);
        var lam = _cfg.DecayLambda;

        st.Weight = lam * st.Weight + 1.0d;
        st.SumGross = lam * st.SumGross + gross;
        st.SumGrossSq = lam * st.SumGrossSq + gross * gross;
        st.SumPred = lam * st.SumPred + pred;
        st.SumPredSq = lam * st.SumPredSq + pred * pred;
        st.SumPredGross = lam * st.SumPredGross + pred * gross;

        if (!string.IsNullOrWhiteSpace(obs.StopTailKey))
        {
            ObserveStopTail(obs.StopTailKey!, obs.StopTailBeyondBps);
        }

        _totalObserved++;
        return true;
    }

    /// <summary>
    /// Updates causal EWMA of realized stopFillBeyondStopBps (must only be called for closed stops with CloseTimeUtcMs <= t).
    /// </summary>
    public bool ObserveStopTailIfMatured(string key, double stopTailBeyondBps, long closeTimeUtcMs, long decisionTimeUtcMs)
    {
        if (string.IsNullOrWhiteSpace(key) || !double.IsFinite(stopTailBeyondBps) || stopTailBeyondBps < 0d)
            return false;
        if (closeTimeUtcMs > decisionTimeUtcMs)
        {
            _ignoredFutureCount++;
            return false;
        }
        ObserveStopTail(key, stopTailBeyondBps);
        return true;
    }

    private void ObserveStopTail(string key, double stopTailBeyondBps)
    {
        if (!_stopTailByKey.TryGetValue(key, out var ts))
        {
            ts = new TailState();
            _stopTailByKey[key] = ts;
        }
        var clipped = Clip(stopTailBeyondBps, _cfg.ObservationClipBps);
        if (clipped < 0d) clipped = 0d;
        var lam = _cfg.DecayLambda;
        ts.Weight = lam * ts.Weight + 1.0d;
        ts.SumTailBps = lam * ts.SumTailBps + clipped;
    }

    /// <summary>
    /// Returns Empirical-Bayes shrunk causal EWMA of stop-tail excess bps (or conservative prior before observations).
    /// </summary>
    public double GetStopTailCostBps(string? key, double currentSpreadBps)
    {
        var spread = double.IsFinite(currentSpreadBps) && currentSpreadBps >= 0d ? currentSpreadBps : 0d;
        var priorTail = _cfg.PriorStopTailSpreadFraction * spread;
        if (string.IsNullOrWhiteSpace(key) || !_stopTailByKey.TryGetValue(key!, out var ts) || ts.Weight <= 0d)
            return priorTail;

        var n0 = _cfg.PriorPseudoCount;
        return (n0 * priorTail + ts.SumTailBps) / (n0 + ts.Weight);
    }

    /// <summary>
    /// Component A XIX-A v2 True Round-Trip Cost in bps:
    /// TrueCostBps = SpreadBps + CommissionBps + AdverseSwapBps + 2 * SlippageBps + StopTailCostBps_EWMA.
    /// </summary>
    public double ComputeTrueRoundTripCostBps(
        double spreadBps,
        double commissionBps,
        double adverseSwapBps,
        double slippageBps,
        string? stopTailKey = null)
    {
        if (!double.IsFinite(spreadBps) || spreadBps < 0d ||
            !double.IsFinite(commissionBps) || commissionBps < 0d ||
            !double.IsFinite(adverseSwapBps) || adverseSwapBps < 0d ||
            !double.IsFinite(slippageBps) || slippageBps < 0d)
            return double.NaN;

        var stopTail = GetStopTailCostBps(stopTailKey, spreadBps);
        return spreadBps + commissionBps + adverseSwapBps + 2.0d * slippageBps + stopTail;
    }

    /// <summary>
    /// Computes the Empirical-Bayes calibrated gross edge (bps) after causal uncertainty LCB.
    /// At n = 0 (no matured observations), shrinks strictly to PriorMeanGrossBps (0 bps).
    /// </summary>
    public CalibratedEdgeEstimate CalibrateGrossEdgeBps(
        string familyId,
        string timeframe,
        CausalVolatilityRegime regime,
        double rawSignalGrossEdgeBps)
    {
        if (string.IsNullOrWhiteSpace(familyId) || string.IsNullOrWhiteSpace(timeframe) ||
            !double.IsFinite(rawSignalGrossEdgeBps) || rawSignalGrossEdgeBps < 0d)
        {
            return new CalibratedEdgeEstimate(0d, 0d, 0d, 0d, 0d, InputValid: false);
        }

        var n0 = _cfg.PriorPseudoCount;
        var mu0 = _cfg.PriorMeanGrossBps;

        if (!_buckets.TryGetValue((familyId, timeframe, regime), out var st) || st.Weight <= 1e-12d)
        {
            var priorUnc = _cfg.UncertaintyZ * Math.Sqrt(_cfg.PriorResidualVarianceBps2 / n0);
            var priorEdge = Math.Max(0d, mu0 - priorUnc);
            return new CalibratedEdgeEstimate(priorEdge, mu0, 0d, priorUnc, 0d, InputValid: true);
        }

        var w = st.Weight;
        var meanGross = st.SumGross / w;
        var ebMeanGross = (n0 * mu0 + st.SumGross) / (n0 + w);

        // Causal 1D regression slope through origin / demeaned covariance, shrunk by w / (n0 + w).
        var meanPred = st.SumPred / w;
        var varPred = Math.Max(0d, st.SumPredSq / w - meanPred * meanPred);
        var covPredGross = st.SumPredGross / w - meanPred * meanGross;
        var rawSlope = varPred > 1e-6d ? covPredGross / varPred : 0d;
        var shrunkSlope = rawSlope * (w / (n0 + w));
        var alpha = Clamp(shrunkSlope, 0d, 1d);

        // Empirical Bayes blend: shrinks raw signal toward ebMeanGross and overall weight toward 0 when w << n0.
        var obsConfidence = w / (n0 + w);
        var blended = obsConfidence * (alpha * rawSignalGrossEdgeBps + (1d - alpha) * ebMeanGross) + (1d - obsConfidence) * mu0;

        // Posterior residual variance (shrunk toward PriorResidualVarianceBps2).
        var varGross = Math.Max(0d, st.SumGrossSq / w - meanGross * meanGross);
        var postVar = (n0 * _cfg.PriorResidualVarianceBps2 + w * varGross) / (n0 + w);
        var uncPenalty = _cfg.UncertaintyZ * Math.Sqrt(Math.Max(0d, postVar) / (n0 + w));

        var calibrated = Math.Max(0d, blended - uncPenalty);
        return new CalibratedEdgeEstimate(calibrated, ebMeanGross, alpha, uncPenalty, w, InputValid: true);
    }

    private static double Clip(double value, double limit)
    {
        if (value > limit) return limit;
        if (value < -limit) return -limit;
        return value;
    }

    private static double Clamp(double value, double min, double max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
