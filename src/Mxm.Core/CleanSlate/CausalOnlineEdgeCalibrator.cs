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
//  * Wave 1B (RC-1, opt-in, default OFF => bit-identical legacy V8 behaviour):
//      ShrinkMode = SingleShrinkKish     : ONE empirical-Bayes contraction c = W/(n0+W) (legacy applies c twice => c^2),
//                                          Kish n_eff = W^2 / sum(w^2) for the standard error, unbiased weighted variance.
//      IdleDecayMode = PerCellHorizon     : causal idle decay of a cell's evidence by lambda per elapsed cell horizon without
//                                          observations (bar-time only, no lookahead), so a cell rejected as NO_NET_EDGE is
//                                          not frozen forever; its evidence ages toward the neutral prior.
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

/// <summary>Wave 1B (RC-1): how the empirical-Bayes contraction is applied. Default = legacy (bit-identical).</summary>
public enum CalibratorShrinkMode
{
    /// <summary>Legacy Val 8: c applied to the EB mean, to the slope AND to the blend => c^2 on both paths.</summary>
    LegacyV8DoubleShrink = 0,
    /// <summary>Wave 1B: a single contraction c = W/(n0+W); SE from Kish n_eff with unbiased weighted variance.</summary>
    SingleShrinkKish = 1,
}

/// <summary>Wave 1B (RC-1): causal idle decay of cell evidence. Default = Off (bit-identical legacy).</summary>
public enum CalibratorIdleDecayMode
{
    Off = 0,
    /// <summary>Evidence is multiplied by lambda once per full cell horizon (parsed from the timeframe, e.g. H24) elapsed
    /// beyond the first horizon after the cell's last matured observation. Unparseable timeframe => no decay (fail-safe legacy).</summary>
    PerCellHorizon = 1,
}

public sealed record CausalEdgeCalibratorConfig
{
    /// <summary>Wave 1B (RC-1): contraction mode. Default legacy (no behaviour change unless explicitly opted in).</summary>
    public CalibratorShrinkMode ShrinkMode { get; init; } = CalibratorShrinkMode.LegacyV8DoubleShrink;
    /// <summary>Wave 1B (RC-1): causal idle decay mode. Default Off.</summary>
    public CalibratorIdleDecayMode IdleDecayMode { get; init; } = CalibratorIdleDecayMode.Off;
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
    bool InputValid,
    double KishEffectiveObservations = 0d,
    double IdleDecayFactor = 1d,
    double UndecayedEffectiveObservations = 0d);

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
        /// <summary>Wave 1B: sum of squared EWMA weights (decays by lambda^2) => Kish n_eff = Weight^2 / SumW2.</summary>
        public double SumW2;
        /// <summary>
        /// Wave 1B (F1-R, audit PR #1299): accumulated EWMA weight WITHOUT idle decay (lambda per observation only). Never read by the
        /// estimator itself; equals Weight bit for bit while the cell has never been idle-decayed. Reported as
        /// UndecayedEffectiveObservations so the warm-up blend can be computed on undecayed evidence also after an update.
        /// </summary>
        public double UndecayedWeight;
        /// <summary>Wave 1B: close time of the last accepted observation (idle-decay anchor).</summary>
        public long LastObservationUtcMs;
        public bool HasObservation;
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
    private double _sumAcceptedRealizedGrossBps;
    private int _ignoredFutureCount;
    private long _causalClockUtcMs = long.MinValue;
    private long _idleDecayApplications;
    private long _idleDecayUnparsedTimeframe;

    public CausalOnlineEdgeCalibrator(CausalEdgeCalibratorConfig? config = null)
    {
        var cfg = config ?? new CausalEdgeCalibratorConfig();
        if (!IsValidConfig(cfg))
            throw new ArgumentException("Invalid CausalEdgeCalibratorConfig.", nameof(config));
        _cfg = cfg;
    }

    public int TotalObserved => _totalObserved;
    /// <summary>Wave 1B (F3/F6 wiring witness): sum of RealizedGrossBps of every accepted observation (passive, never read).</summary>
    public double SumAcceptedRealizedGrossBps => _sumAcceptedRealizedGrossBps;
    public int IgnoredFutureObservations => _ignoredFutureCount;
    public CausalEdgeCalibratorConfig Config => _cfg;
    /// <summary>Wave 1B: latest causal decision time seen (monotone max); used only when IdleDecayMode != Off.</summary>
    public long CausalClockUtcMs => _causalClockUtcMs;
    public long IdleDecayApplications => _idleDecayApplications;
    public long IdleDecayUnparsedTimeframe => _idleDecayUnparsedTimeframe;

    /// <summary>
    /// Wave 1B: advances the causal decision clock (monotone, never moves backwards). Pure bookkeeping: it never mutates
    /// bucket evidence and is ignored unless IdleDecayMode != Off.
    /// </summary>
    public void AdvanceCausalClock(long decisionTimeUtcMs)
    {
        if (decisionTimeUtcMs > _causalClockUtcMs) _causalClockUtcMs = decisionTimeUtcMs;
    }

    /// <summary>
    /// Wave 1B: horizon of a cell in ms parsed from its timeframe label ("M15", "H1", "H24", "D1"). 0 when unparseable.
    /// </summary>
    public static long CellHorizonMs(string? timeframe)
    {
        if (string.IsNullOrWhiteSpace(timeframe) || timeframe!.Length < 2) return 0L;
        long unit = timeframe[0] switch { 'M' => 60_000L, 'H' => 3_600_000L, 'D' => 86_400_000L, _ => 0L };
        if (unit == 0L) return 0L;
        long n = 0L;
        for (var i = 1; i < timeframe.Length; i++)
        {
            var ch = timeframe[i];
            if (ch < '0' || ch > '9') return 0L;
            n = n * 10L + (ch - '0');
            if (n > 1_000_000L) return 0L;
        }
        return n > 0L ? n * unit : 0L;
    }

    /// <summary>lambda^k by binary exponentiation (multiplications only); k is capped (the result underflows to 0 anyway).</summary>
    public static double PowLambda(double lambda, long k)
    {
        if (k <= 0L) return 1d;
        if (k > 100_000L) return 0d;
        var result = 1d;
        var b = lambda;
        var e = k;
        while (e > 0L)
        {
            if ((e & 1L) == 1L) result *= b;
            b *= b;
            e >>= 1;
        }
        return result;
    }

    /// <summary>
    /// Wave 1B: number of FULL idle cell horizons (beyond the first) between the cell's last matured observation and t (0 when the mode is
    /// Off, the cell is empty, t is not later, or the timeframe is unparseable). Depends only on past data and t.
    /// </summary>
    private long IdleSteps(string timeframe, BucketState st, long t, bool countUnparsed)
    {
        if (_cfg.IdleDecayMode != CalibratorIdleDecayMode.PerCellHorizon || !st.HasObservation || t == long.MinValue) return 0L;
        var h = CellHorizonMs(timeframe);
        if (h <= 0L)
        {
            if (countUnparsed) _idleDecayUnparsedTimeframe++;
            return 0L;
        }
        if (t <= st.LastObservationUtcMs) return 0L;
        // The first horizon after the last observation is not idle: new evidence for an entry decided at the time of the last
        // observation cannot mature earlier than one horizon later. Only FULL horizons beyond that one are idle.
        var full = (t - st.LastObservationUtcMs) / h;
        return full > 1L ? full - 1L : 0L;
    }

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
        if (!Enum.IsDefined(cfg.ShrinkMode) || !Enum.IsDefined(cfg.IdleDecayMode)) return false;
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
        AdvanceCausalClock(decisionTimeUtcMs);

        // Wave 1B idle decay (no-op unless IdleDecayMode == PerCellHorizon): evidence ages by lambda per full idle horizon.
        var idle = IdleSteps(obs.Timeframe, st, obs.CloseTimeUtcMs, countUnparsed: true);
        if (idle > 0L)
        {
            var d = PowLambda(lam, idle);
            st.Weight *= d; st.SumGross *= d; st.SumGrossSq *= d; st.SumPred *= d; st.SumPredSq *= d; st.SumPredGross *= d;
            st.SumW2 *= d * d;
            _idleDecayApplications++;
        }

        st.SumW2 = lam * lam * st.SumW2 + 1.0d;
        if (!st.HasObservation || obs.CloseTimeUtcMs > st.LastObservationUtcMs) st.LastObservationUtcMs = obs.CloseTimeUtcMs;
        st.HasObservation = true;
        st.Weight = lam * st.Weight + 1.0d;
        st.UndecayedWeight = lam * st.UndecayedWeight + 1.0d; // Wave 1B F1-R: same recursion, never idle-decayed
        st.SumGross = lam * st.SumGross + gross;
        st.SumGrossSq = lam * st.SumGrossSq + gross * gross;
        st.SumPred = lam * st.SumPred + pred;
        st.SumPredSq = lam * st.SumPredSq + pred * pred;
        st.SumPredGross = lam * st.SumPredGross + pred * gross;

        if (!string.IsNullOrWhiteSpace(obs.StopTailKey))
        {
            ObserveStopTail(obs.StopTailKey!, obs.StopTailBeyondBps);
        }

        _sumAcceptedRealizedGrossBps += obs.RealizedGrossBps;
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
        double rawSignalGrossEdgeBps) =>
        CalibrateCore(familyId, timeframe, regime, rawSignalGrossEdgeBps, _causalClockUtcMs);

    /// <summary>
    /// Wave 1B: same estimate evaluated at an explicit causal decision time (idle decay uses only t - lastObservation).
    /// Read-only: never mutates bucket evidence or the clock. Identical to the 4-argument overload when IdleDecayMode = Off.
    /// </summary>
    public CalibratedEdgeEstimate CalibrateGrossEdgeBpsAt(
        string familyId,
        string timeframe,
        CausalVolatilityRegime regime,
        double rawSignalGrossEdgeBps,
        long decisionTimeUtcMs) =>
        CalibrateCore(familyId, timeframe, regime, rawSignalGrossEdgeBps, decisionTimeUtcMs);

    private CalibratedEdgeEstimate CalibrateCore(
        string familyId,
        string timeframe,
        CausalVolatilityRegime regime,
        double rawSignalGrossEdgeBps,
        long decisionTimeUtcMs)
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

        if (_cfg.ShrinkMode == CalibratorShrinkMode.SingleShrinkKish || _cfg.IdleDecayMode != CalibratorIdleDecayMode.Off)
            return CalibrateWave1B(st, timeframe, rawSignalGrossEdgeBps, decisionTimeUtcMs, n0, mu0);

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

    /// <summary>
    /// Wave 1B (RC-1) estimator. With idle decay factor d = lambda^k (k = full idle cell horizons, causal):
    ///   W = d*Weight, V2 = d^2*SumW2, m = SumGross/Weight (d cancels in every mean), c = W/(n0+W)   [ONE contraction]
    ///   alpha = clamp(cov(pred,gross)/var(pred), 0, 1)                                              [NOT multiplied by c]
    ///   blended = c*(m + alpha*(raw - mPred)) + (1-c)*mu0   [affine: intercept m - alpha*mPred, E528 level-bias fix]
    ///   nK = W^2/V2 (Kish), s2 = var_w * nK/(nK-1) (unbiased reliability-weight variance; prior variance when nK &lt;= 1)
    ///   postVar = (n0*s0^2 + W*s2)/(n0+W),  SE^2 = c^2*postVar/nK + (1-c)^2*s0^2/n0
    ///   calibrated = max(0, blended - z*SE)
    /// Continuity: W -> 0 gives c -> 0, SE -> sqrt(s0^2/n0), i.e. exactly the empty-cell prior branch.
    /// With LegacyV8DoubleShrink + IdleDecay the legacy formula is evaluated on the decayed evidence (shrink unchanged).
    /// </summary>
    private CalibratedEdgeEstimate CalibrateWave1B(BucketState st, string timeframe, double raw, long t, double n0, double mu0)
    {
        var idle = IdleSteps(timeframe, st, t, countUnparsed: false);
        var d = PowLambda(_cfg.DecayLambda, idle);
        var w = d * st.Weight;
        var v2 = d * d * st.SumW2;
        var s0Sq = _cfg.PriorResidualVarianceBps2;
        if (!(w > 1e-12d) || !(v2 > 0d) || !double.IsFinite(w) || !double.IsFinite(v2))
        {
            var priorUnc = _cfg.UncertaintyZ * Math.Sqrt(s0Sq / n0);
            return new CalibratedEdgeEstimate(Math.Max(0d, mu0 - priorUnc), mu0, 0d, priorUnc, 0d, InputValid: true,
                KishEffectiveObservations: 0d, IdleDecayFactor: d, UndecayedEffectiveObservations: st.UndecayedWeight);
        }

        // Means are invariant to the common factor d, so they are taken on the undecayed sums (no cancellation error).
        var wRaw = st.Weight;
        var meanGross = st.SumGross / wRaw;
        var meanPred = st.SumPred / wRaw;
        var varPred = Math.Max(0d, st.SumPredSq / wRaw - meanPred * meanPred);
        var covPredGross = st.SumPredGross / wRaw - meanPred * meanGross;
        var rawSlope = varPred > 1e-6d ? covPredGross / varPred : 0d;
        var varGrossBiased = Math.Max(0d, st.SumGrossSq / wRaw - meanGross * meanGross);
        var kish = w * w / v2; // invariant to d as well (d^2 / d^2)

        double c, alpha, blended, uncPenalty;
        if (_cfg.ShrinkMode == CalibratorShrinkMode.SingleShrinkKish)
        {
            c = w / (n0 + w);
            alpha = Clamp(rawSlope, 0d, 1d);
            // E528 (level bias): affine causal regression E[gross|raw] = meanGross + alpha*(raw - meanPred), i.e. intercept
            // meanGross - alpha*meanPred from the same EWMA sums (no new parameter). The former alpha*raw + (1-alpha)*meanGross
            // implicitly assumed meanPred == meanGross, so at alpha = 1 a constant shift (gross = pred + b) was never learned.
            // Identical to the former expression when alpha = 0 or meanPred == meanGross.
            blended = c * (meanGross + alpha * (raw - meanPred)) + (1d - c) * mu0;
            var s2 = kish > 1d + 1e-9d ? varGrossBiased * kish / (kish - 1d) : s0Sq;
            var postVar = (n0 * s0Sq + w * s2) / (n0 + w);
            var se2 = c * c * Math.Max(0d, postVar) / kish + (1d - c) * (1d - c) * s0Sq / n0;
            uncPenalty = _cfg.UncertaintyZ * Math.Sqrt(Math.Max(0d, se2));
        }
        else
        {
            // Legacy V8 formula on (possibly idle-decayed) evidence: kept only so IdleDecay can be ablated on its own.
            c = w / (n0 + w);
            var ebMean = (n0 * mu0 + w * meanGross) / (n0 + w);
            alpha = Clamp(rawSlope * c, 0d, 1d);
            blended = c * (alpha * raw + (1d - alpha) * ebMean) + (1d - c) * mu0;
            var postVar = (n0 * s0Sq + w * varGrossBiased) / (n0 + w);
            uncPenalty = _cfg.UncertaintyZ * Math.Sqrt(Math.Max(0d, postVar) / (n0 + w));
        }

        var ebMeanReport = (n0 * mu0 + w * meanGross) / (n0 + w);
        var calibrated = Math.Max(0d, blended - uncPenalty);
        if (!double.IsFinite(calibrated) || !double.IsFinite(uncPenalty))
            return new CalibratedEdgeEstimate(0d, 0d, 0d, 0d, 0d, InputValid: false);
        return new CalibratedEdgeEstimate(calibrated, ebMeanReport, alpha, uncPenalty, w, InputValid: true,
            KishEffectiveObservations: kish, IdleDecayFactor: d, UndecayedEffectiveObservations: st.UndecayedWeight);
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
