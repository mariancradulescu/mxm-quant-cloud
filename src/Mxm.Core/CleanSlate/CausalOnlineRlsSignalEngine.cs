// MXM Val 9 — Causal Online Discounted RLS / Ridge L2 Signal Engine (Native C# .NET 10).
//
// Design contract:
//  * Pure C# .NET 10 computation: ZERO external dependencies, ZERO LocalStorage, ZERO file I/O,
//    ZERO DateTime.UtcNow, ZERO Random, ZERO hardcoded symbols/dates/capital (300m never appears here).
//  * Strictly causal (zero look-ahead bit-exact):
//      - Features at decisionTimeUtcMs use ONLY closed bars with CloseTimeUtcMs <= decisionTimeUtcMs.
//      - Pending labels opened at t0 for horizon H mature ONLY when CloseTimeUtcMs >= t0 + H*3600000
//        and CloseTimeUtcMs <= decisionTimeUtcMs; any observation with CloseTimeUtcMs > decisionTimeUtcMs
//        is rejected fail-closed and counted in IgnoredFutureUpdates.
//  * Pooled Cross-Sectional RLS head per horizon H in {4h, 8h, 16h, 24h, 32h} (symbol-name invariant)
//    + Empirical Bayes Residual head per (Symbol, H) with shrinkage N_eff / (N_eff + N_0).
//  * Newey-West overlapping-label correction (omega = 1/H), Huber clipping (+/-3*sigma_eps),
//    symmetric positive-definite covariance projection P_t = 0.5*(P_t + P_t^T) + ridge leak + diag bounds.
//  * Uncertainty Lower Confidence Bound (LCB) gate:
//      Edge_LCB = |mu_hat| - z_lcb * SE - TrueCostBps > 0 -> native auto-silencing on pure noise (SNR=0).
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core.CleanSlate;

public enum SignalEngineMode
{
    CausalOnlineRls = 0,
    LegacyMultiFamily = 1,
    CompactAlpha = 2,
    MacroMicroArm1MacroDir = 3,
    MacroMicroArm2RvRatio = 4,
    MacroMicroArm3Combined = 5,
    IntradayArm1Breakout = 6,
    IntradayArm2RegimeSwitch = 7,
    IntradayArm3FullM5Cadence = 8,
    IntradayC3TrendM30 = 9,
    IntradayC3TrendM15 = 10,
    IntradayC3TrendM15Cooldown = 11,
}

public sealed record CausalOnlineRlsConfig
{
    public int[] HorizonsHours { get; init; } = new[] { 4, 8, 16, 24, 32 };
    public double EffectiveTauCycles { get; init; } = 120.0d;
    public double InitialRidgeAlpha { get; init; } = 10.0d;
    public double RidgeLeakGamma { get; init; } = 1e-5d;
    public double DiagonalFloor { get; init; } = 1e-6d;
    public double DiagonalCap { get; init; } = 10.0d;
    public double FeatureWinsorClip { get; init; } = 4.0d;
    public double TargetClipBps { get; init; } = 500.0d;
    public double HuberSigmaMultiple { get; init; } = 3.0d;
    public double ResidualPriorN0 { get; init; } = 80.0d;
    public double LcbZ { get; init; } = 0.75d;
    public double MinPooledEffectiveObservations { get; init; } = 30.0d;
    public double FeatureEwmaAlpha { get; init; } = 1.0d / 168.0d;
    public double InitialResidualVarianceBps2 { get; init; } = 400.0d;
    public double StopVolatilityMultiple { get; init; } = 2.0d;
    public double MinStopFraction { get; init; } = 0.0015d;
    public double MaxStopFraction { get; init; } = 0.0500d;
    public int MinHistoryBarsForFeatures { get; init; } = 73;
    public int MaxHistoryBarsPerSymbol { get; init; } = 96;
    public int MaxPendingLabelsPerSymbol { get; init; } = 256;
}

public readonly record struct CausalRlsH1Bar(
    string Symbol,
    long OpenTimeUtcMs,
    long CloseTimeUtcMs,
    decimal OpenMid,
    decimal HighMid,
    decimal LowMid,
    decimal CloseMid,
    double SpreadBps,
    double RoundTripCostBps,
    CausalFinancingProfile? Financing = null,
    double M5ToH1RealizedVolRatio = double.NaN,
    CausalIntradayM5Snapshot? IntradayM5Snapshot = null);

public sealed record CausalRlsSignalCandidate(
    string Symbol,
    string FamilyId,
    string Timeframe,
    int HorizonHours,
    int Direction,
    double PredictedGrossEdgeBps,
    double StandardErrorBps,
    double EdgeLcbBps,
    double EstimatedTrueCostBps,
    double StopDistanceFraction,
    double SigmaHorizon,
    double ScoreLowerBound,
    double PooledEffectiveObs,
    double ResidualEffectiveObs,
    double[] FeatureSnapshot);

public sealed record CausalRlsTelemetrySnapshot(
    int HorizonsTracked,
    int SymbolsTracked,
    long TotalPooledUpdates,
    long TotalResidualUpdates,
    long IgnoredFutureUpdates,
    long TotalEvaluations,
    long WarmupRejects,
    long LcbRejects,
    long EmittedCandidates,
    long InvalidInputRejects);

public sealed class CausalOnlineRlsSignalEngine
{
    public const string FamilyCausalOnlineRls = "CAUSAL_ONLINE_RLS";
    public const string TimeframeH1 = "H1";
    public const int FeatureDimension = 14;
    private const long HourMs = 3_600_000L;

    // Precomputed exact UTC hour-of-day sin/cos tables (24 discrete H1 values; bit-exact deterministic).
    private static readonly double[] TodSin =
    {
         0.0000000000000000d,  0.2588190451025207d,  0.5000000000000000d,  0.7071067811865475d,
         0.8660254037844386d,  0.9659258262890683d,  1.0000000000000000d,  0.9659258262890683d,
         0.8660254037844387d,  0.7071067811865476d,  0.5000000000000001d,  0.2588190451025209d,
         0.0000000000000000d, -0.2588190451025206d, -0.5000000000000000d, -0.7071067811865475d,
        -0.8660254037844386d, -0.9659258262890682d, -1.0000000000000000d, -0.9659258262890684d,
        -0.8660254037844388d, -0.7071067811865477d, -0.5000000000000004d, -0.2588190451025210d,
    };

    private static readonly double[] TodCos =
    {
         1.0000000000000000d,  0.9659258262890683d,  0.8660254037844387d,  0.7071067811865476d,
         0.5000000000000001d,  0.2588190451025209d,  0.0000000000000000d, -0.2588190451025206d,
        -0.5000000000000000d, -0.7071067811865475d, -0.8660254037844386d, -0.9659258262890682d,
        -1.0000000000000000d, -0.9659258262890684d, -0.8660254037844388d, -0.7071067811865477d,
        -0.5000000000000004d, -0.2588190451025210d,  0.0000000000000000d,  0.2588190451025205d,
         0.5000000000000000d,  0.7071067811865474d,  0.8660254037844384d,  0.9659258262890681d,
    };

    private sealed class RlsHead
    {
        public readonly double[] W = new double[FeatureDimension];
        public readonly double[,] P = new double[FeatureDimension, FeatureDimension];
        public double Sigma2Eps;
        public double NEff;
        public long Updates;

        public RlsHead(double initialRidgeAlpha, double initialResidualVar)
        {
            var diag = 1.0d / initialRidgeAlpha;
            for (var i = 0; i < FeatureDimension; i++)
                P[i, i] = diag;
            Sigma2Eps = initialResidualVar;
        }
    }

    private sealed class PendingLabel
    {
        public required long OpenTimeUtcMs { get; init; }
        public required int HorizonHours { get; init; }
        public required decimal EntryMid { get; init; }
        public required double[] Features { get; init; }
    }

    private sealed class SymbolState
    {
        public readonly List<CausalRlsH1Bar> Bars = new();
        public readonly LinkedList<PendingLabel> Pending = new();
        public readonly double[] EwmaMean = new double[FeatureDimension];
        public readonly double[] EwmaVar = new double[FeatureDimension];
        public readonly bool[] EwmaInit = new bool[FeatureDimension];
        public long LastCloseTimeUtcMs = long.MinValue;
    }

    private readonly CausalOnlineRlsConfig _config;
    private readonly int[] _horizons;
    private readonly Dictionary<int, RlsHead> _pooledHeads = new();
    private readonly Dictionary<(string Symbol, int Horizon), RlsHead> _residualHeads = new();
    private readonly Dictionary<string, SymbolState> _symbols = new(StringComparer.Ordinal);
    private readonly bool _configValid;

    private long _totalPooledUpdates;
    private long _totalResidualUpdates;
    private long _ignoredFutureUpdates;
    private long _totalEvaluations;
    private long _warmupRejects;
    private long _lcbRejects;
    private long _emittedCandidates;
    private long _invalidInputRejects;

    public CausalOnlineRlsSignalEngine(CausalOnlineRlsConfig? config = null)
    {
        _config = config ?? new CausalOnlineRlsConfig();
        _configValid = ValidateConfig(_config);
        if (_configValid)
        {
            _horizons = _config.HorizonsHours.Distinct().OrderBy(h => h).ToArray();
            foreach (var h in _horizons)
                _pooledHeads[h] = new RlsHead(_config.InitialRidgeAlpha, _config.InitialResidualVarianceBps2);
        }
        else
        {
            _horizons = Array.Empty<int>();
        }
    }

    public bool IsConfigValid => _configValid;
    public IReadOnlyList<int> HorizonsHours => _horizons;

    public static bool ValidateConfig(CausalOnlineRlsConfig? cfg)
    {
        if (cfg is null) return false;
        if (cfg.HorizonsHours is null || cfg.HorizonsHours.Length == 0) return false;
        foreach (var h in cfg.HorizonsHours)
            if (h <= 0 || h > 240) return false;
        if (!double.IsFinite(cfg.EffectiveTauCycles) || cfg.EffectiveTauCycles < 2.0d) return false;
        if (!double.IsFinite(cfg.InitialRidgeAlpha) || cfg.InitialRidgeAlpha <= 0d) return false;
        if (!double.IsFinite(cfg.RidgeLeakGamma) || cfg.RidgeLeakGamma < 0d) return false;
        if (!double.IsFinite(cfg.DiagonalFloor) || cfg.DiagonalFloor <= 0d) return false;
        if (!double.IsFinite(cfg.DiagonalCap) || cfg.DiagonalCap <= cfg.DiagonalFloor) return false;
        if (!double.IsFinite(cfg.FeatureWinsorClip) || cfg.FeatureWinsorClip <= 0d) return false;
        if (!double.IsFinite(cfg.TargetClipBps) || cfg.TargetClipBps <= 0d) return false;
        if (!double.IsFinite(cfg.HuberSigmaMultiple) || cfg.HuberSigmaMultiple <= 0d) return false;
        if (!double.IsFinite(cfg.ResidualPriorN0) || cfg.ResidualPriorN0 <= 0d) return false;
        if (!double.IsFinite(cfg.LcbZ) || cfg.LcbZ < 0d) return false;
        if (!double.IsFinite(cfg.MinPooledEffectiveObservations) || cfg.MinPooledEffectiveObservations < 0d) return false;
        if (!double.IsFinite(cfg.FeatureEwmaAlpha) || cfg.FeatureEwmaAlpha <= 0d || cfg.FeatureEwmaAlpha > 1.0d) return false;
        if (!double.IsFinite(cfg.InitialResidualVarianceBps2) || cfg.InitialResidualVarianceBps2 <= 0d) return false;
        if (!double.IsFinite(cfg.StopVolatilityMultiple) || cfg.StopVolatilityMultiple <= 0d) return false;
        if (!double.IsFinite(cfg.MinStopFraction) || cfg.MinStopFraction <= 0d) return false;
        if (!double.IsFinite(cfg.MaxStopFraction) || cfg.MaxStopFraction < cfg.MinStopFraction) return false;
        if (cfg.MinHistoryBarsForFeatures < 73) return false;
        if (cfg.MaxHistoryBarsPerSymbol < cfg.MinHistoryBarsForFeatures) return false;
        if (cfg.MaxPendingLabelsPerSymbol < 1) return false;
        return true;
    }

    public CausalRlsTelemetrySnapshot GetTelemetrySnapshot() => new(
        HorizonsTracked: _horizons.Length,
        SymbolsTracked: _symbols.Count,
        TotalPooledUpdates: _totalPooledUpdates,
        TotalResidualUpdates: _totalResidualUpdates,
        IgnoredFutureUpdates: _ignoredFutureUpdates,
        TotalEvaluations: _totalEvaluations,
        WarmupRejects: _warmupRejects,
        LcbRejects: _lcbRejects,
        EmittedCandidates: _emittedCandidates,
        InvalidInputRejects: _invalidInputRejects);

    public bool TryGetPooledWeights(int horizonHours, out double[] weights)
    {
        if (!_pooledHeads.TryGetValue(horizonHours, out var head))
        {
            weights = Array.Empty<double>();
            return false;
        }
        weights = (double[])head.W.Clone();
        return true;
    }

    public bool TryGetPooledCovarianceMatrix(int horizonHours, out double[,] matrix)
    {
        if (!_pooledHeads.TryGetValue(horizonHours, out var head))
        {
            matrix = new double[0, 0];
            return false;
        }
        matrix = (double[,])head.P.Clone();
        return true;
    }

    /// <summary>
    /// Strictly causal online RLS update for a matured label (pooled head + Empirical Bayes residual head).
    /// Fail-closed: rejects future labels (labelCloseTimeUtcMs > decisionTimeUtcMs), non-finite inputs, or unknown horizons.
    /// </summary>
    public bool ObserveMaturedLabel(
        string symbol,
        int horizonHours,
        double[] features,
        double realizedGrossReturnBps,
        long labelCloseTimeUtcMs,
        long decisionTimeUtcMs)
    {
        if (!_configValid) return false;
        if (labelCloseTimeUtcMs > decisionTimeUtcMs)
        {
            _ignoredFutureUpdates++;
            return false;
        }
        if (string.IsNullOrWhiteSpace(symbol) || features is null || features.Length != FeatureDimension ||
            !double.IsFinite(realizedGrossReturnBps) || !_pooledHeads.TryGetValue(horizonHours, out var pooled))
        {
            _invalidInputRejects++;
            return false;
        }

        for (var i = 0; i < FeatureDimension; i++)
        {
            if (!double.IsFinite(features[i]))
            {
                _invalidInputRejects++;
                return false;
            }
        }

        var y = Math.Clamp(realizedGrossReturnBps, -_config.TargetClipBps, _config.TargetClipBps);
        var pooledPredBefore = Dot(pooled.W, features);
        var residualTarget = y - pooledPredBefore;

        var omega = 1.0d / horizonHours;
        var tauH = _config.EffectiveTauCycles * horizonHours;
        var lambda = 1.0d - 1.0d / tauH;
        var eta = 1.0d / tauH;

        if (!UpdateHead(pooled, features, y, omega, lambda, eta))
            return false;
        _totalPooledUpdates++;

        var resKey = (symbol, horizonHours);
        if (!_residualHeads.TryGetValue(resKey, out var resHead))
        {
            resHead = new RlsHead(_config.InitialRidgeAlpha, _config.InitialResidualVarianceBps2);
            _residualHeads[resKey] = resHead;
        }
        if (UpdateHead(resHead, features, residualTarget, omega, lambda, eta))
            _totalResidualUpdates++;

        return true;
    }

    /// <summary>
    /// Atomic H1 close ingestion & candidate evaluation at decisionTimeUtcMs.
    /// Processes symbols in canonical Ordinal order for strict permutation invariance.
    /// </summary>
    public IReadOnlyList<CausalRlsSignalCandidate> OnTimestampClosed(
        long decisionTimeUtcMs,
        IReadOnlyList<CausalRlsH1Bar> closedBars)
    {
        if (!_configValid || closedBars is null || closedBars.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        // Filter & canonicalize by Symbol (Ordinal) so caller list ordering never affects state.
        var validBars = new List<CausalRlsH1Bar>(closedBars.Count);
        for (var i = 0; i < closedBars.Count; i++)
        {
            var b = closedBars[i];
            if (b.CloseTimeUtcMs > decisionTimeUtcMs)
            {
                _ignoredFutureUpdates++;
                continue;
            }
            if (string.IsNullOrWhiteSpace(b.Symbol) ||
                b.CloseTimeUtcMs <= b.OpenTimeUtcMs ||
                b.OpenMid <= 0m || b.HighMid <= 0m || b.LowMid <= 0m || b.CloseMid <= 0m ||
                b.HighMid < b.LowMid ||
                !double.IsFinite(b.SpreadBps) || b.SpreadBps < 0d ||
                !double.IsFinite(b.RoundTripCostBps) || b.RoundTripCostBps < 0d)
            {
                _invalidInputRejects++;
                continue;
            }
            validBars.Add(b);
        }

        if (validBars.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        validBars.Sort(static (a, b) =>
        {
            var cmp = string.Compare(a.Symbol, b.Symbol, StringComparison.Ordinal);
            return cmp != 0 ? cmp : a.CloseTimeUtcMs.CompareTo(b.CloseTimeUtcMs);
        });

        // Step 1: Mature pending labels strictly at/before decisionTimeUtcMs and append closed bars.
        var freshBars = new List<(CausalRlsH1Bar Bar, SymbolState State)>(validBars.Count);
        for (var i = 0; i < validBars.Count; i++)
        {
            var bar = validBars[i];
            if (!_symbols.TryGetValue(bar.Symbol, out var state))
            {
                state = new SymbolState();
                _symbols[bar.Symbol] = state;
            }
            if (bar.CloseTimeUtcMs <= state.LastCloseTimeUtcMs)
                continue;

            // Mature eligible pending labels using this closed bar's CloseMid.
            var node = state.Pending.First;
            while (node is not null)
            {
                var next = node.Next;
                var p = node.Value;
                var maturityMs = p.OpenTimeUtcMs + p.HorizonHours * HourMs;
                if (bar.CloseTimeUtcMs >= maturityMs && maturityMs <= decisionTimeUtcMs)
                {
                    if (p.EntryMid > 0m)
                    {
                        var retBps = SafeRelativeReturn(bar.CloseMid, p.EntryMid) * 10_000d;
                        ObserveMaturedLabel(bar.Symbol, p.HorizonHours, p.Features, retBps, bar.CloseTimeUtcMs, decisionTimeUtcMs);
                    }
                    state.Pending.Remove(node);
                }
                node = next;
            }

            state.Bars.Add(bar);
            if (state.Bars.Count > _config.MaxHistoryBarsPerSymbol)
                state.Bars.RemoveRange(0, state.Bars.Count - _config.MaxHistoryBarsPerSymbol);
            state.LastCloseTimeUtcMs = bar.CloseTimeUtcMs;
            freshBars.Add((bar, state));
        }

        if (freshBars.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        // Step 2: Precompute raw 4h normalized return per symbol for cross-sectional median (feature 12).
        var raw4hNormBySymbol = new Dictionary<string, double>(freshBars.Count, StringComparer.Ordinal);
        var sigma1hBySymbol = new Dictionary<string, double>(freshBars.Count, StringComparer.Ordinal);
        var csValues = new List<double>(freshBars.Count);
        for (var i = 0; i < freshBars.Count; i++)
        {
            var (bar, state) = freshBars[i];
            if (state.Bars.Count < _config.MinHistoryBarsForFeatures) continue;
            var s24 = ComputeReturnStd(state.Bars, 24);
            var r4 = ComputeSimpleReturn(state.Bars, 4);
            var r4Norm = r4 / Math.Max(s24, 1e-5d);
            if (double.IsFinite(r4Norm))
            {
                raw4hNormBySymbol[bar.Symbol] = r4Norm;
                sigma1hBySymbol[bar.Symbol] = Math.Max(s24, 1e-4d);
                csValues.Add(r4Norm);
            }
        }
        var csMedian = ComputeMedian(csValues);

        // Step 3: Build standardized 14D causal feature vector, enqueue pending labels, evaluate all horizons.
        var candidates = new List<CausalRlsSignalCandidate>();
        var hourUtc = (int)(((decisionTimeUtcMs / HourMs) % 24L + 24L) % 24L);

        for (var i = 0; i < freshBars.Count; i++)
        {
            var (bar, state) = freshBars[i];
            if (state.Bars.Count < _config.MinHistoryBarsForFeatures) continue;
            if (!sigma1hBySymbol.TryGetValue(bar.Symbol, out var sigma1h)) continue;

            var x = BuildCausalFeatureVector(bar, state, hourUtc, csMedian);
            if (x is null) continue;

            // Enqueue pending labels for every configured horizon (dense, unbiased causal learning).
            for (var hi = 0; hi < _horizons.Length; hi++)
            {
                var h = _horizons[hi];
                if (state.Pending.Count >= _config.MaxPendingLabelsPerSymbol)
                    state.Pending.RemoveFirst();
                state.Pending.AddLast(new PendingLabel
                {
                    OpenTimeUtcMs = bar.CloseTimeUtcMs,
                    HorizonHours = h,
                    EntryMid = bar.CloseMid,
                    Features = x,
                });
            }

            // Evaluate every horizon H with Pooled + Empirical Bayes Residual + LCB gate.
            for (var hi = 0; hi < _horizons.Length; hi++)
            {
                var h = _horizons[hi];
                _totalEvaluations++;

                var pooled = _pooledHeads[h];
                if (pooled.NEff < _config.MinPooledEffectiveObservations)
                {
                    _warmupRejects++;
                    continue;
                }

                _residualHeads.TryGetValue((bar.Symbol, h), out var resHead);
                var resNEff = resHead?.NEff ?? 0d;
                var rho = resHead is not null && resNEff > 0d
                    ? resNEff / (resNEff + _config.ResidualPriorN0)
                    : 0d;

                var muPool = Dot(pooled.W, x);
                var muRes = resHead is not null ? Dot(resHead.W, x) : 0d;
                var muHat = muPool + rho * muRes;

                var qPool = QuadForm(pooled.P, x);
                var qRes = resHead is not null ? QuadForm(resHead.P, x) : 0d;
                var qEff = Math.Max(0d, qPool + rho * rho * qRes);
                var se = Math.Sqrt(qEff * Math.Max(1.0d, pooled.Sigma2Eps));

                if (!double.IsFinite(muHat) || !double.IsFinite(se) || Math.Abs(muHat) <= 1e-9d)
                {
                    _lcbRejects++;
                    continue;
                }

                var dir = muHat > 0d ? 1 : -1;
                var adverseSwapBps = 0d;
                if (bar.Financing.HasValue)
                {
                    adverseSwapBps = CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                        dir, h, decisionTimeUtcMs, bar.Financing.Value);
                    if (!double.IsFinite(adverseSwapBps) || adverseSwapBps < 0d)
                    {
                        _invalidInputRejects++;
                        continue;
                    }
                }

                var trueCostBps = bar.RoundTripCostBps + adverseSwapBps;
                var edgeLcb = Math.Abs(muHat) - _config.LcbZ * se - trueCostBps;
                if (!double.IsFinite(edgeLcb) || edgeLcb <= 0d)
                {
                    _lcbRejects++;
                    continue;
                }

                var sigmaHorizon = Math.Max(1e-5d, sigma1h * Math.Sqrt(h));
                var stopDistFrac = Math.Clamp(_config.StopVolatilityMultiple * sigmaHorizon, _config.MinStopFraction, _config.MaxStopFraction);
                var scoreLb = edgeLcb / (sigmaHorizon * 10_000d);
                if (!double.IsFinite(scoreLb) || scoreLb <= 0d)
                {
                    _lcbRejects++;
                    continue;
                }

                _emittedCandidates++;
                candidates.Add(new CausalRlsSignalCandidate(
                    Symbol: bar.Symbol,
                    FamilyId: FamilyCausalOnlineRls,
                    Timeframe: TimeframeH1,
                    HorizonHours: h,
                    Direction: dir,
                    PredictedGrossEdgeBps: Math.Abs(muHat),
                    StandardErrorBps: se,
                    EdgeLcbBps: edgeLcb,
                    EstimatedTrueCostBps: trueCostBps,
                    StopDistanceFraction: stopDistFrac,
                    SigmaHorizon: sigmaHorizon,
                    ScoreLowerBound: scoreLb,
                    PooledEffectiveObs: pooled.NEff,
                    ResidualEffectiveObs: resNEff,
                    FeatureSnapshot: (double[])x.Clone()));
            }
        }

        return candidates;
    }

    private double[]? BuildCausalFeatureVector(CausalRlsH1Bar bar, SymbolState state, int hourUtc, double csMedian)
    {
        var bars = state.Bars;
        var s24 = Math.Max(ComputeReturnStd(bars, 24), 1e-5d);
        var s6 = ComputeReturnStd(bars, 6);
        var s72 = Math.Max(ComputeReturnStd(bars, 72), 1e-5d);

        var r1 = ComputeSimpleReturn(bars, 1) / s24;
        var r4 = ComputeSimpleReturn(bars, 4) / s24;
        var r12 = ComputeSimpleReturn(bars, 12) / s24;
        var r24 = ComputeSimpleReturn(bars, 24) / s24;
        var r72 = ComputeSimpleReturn(bars, 72) / s24;

        var varRatio4h = ComputeVarianceRatio4h(bars);
        var autocorr1 = ComputeLag1Autocorr(bars, 24);
        var volRegime = s6 / s72 - 1.0d;
        var highD = (double)bar.HighMid;
        var lowD = (double)bar.LowMid;
        var closeD = (double)bar.CloseMid;
        var range = highD - lowD;
        var clv = double.IsFinite(range) && range > 1e-8d
            ? Math.Clamp((2.0d * closeD - highD - lowD) / range, -1.0d, 1.0d)
            : 0d;
        var csRelStr = r4 - csMedian;
        var costToVol = bar.SpreadBps / Math.Max(s24 * 10_000d, 1.0d);

        var raw = new double[FeatureDimension];
        raw[0] = 1.0d;
        raw[1] = r1;
        raw[2] = r4;
        raw[3] = r12;
        raw[4] = r24;
        raw[5] = r72;
        raw[6] = varRatio4h;
        raw[7] = autocorr1;
        raw[8] = volRegime;
        raw[9] = clv;
        raw[10] = TodSin[hourUtc];
        raw[11] = TodCos[hourUtc];
        raw[12] = csRelStr;
        raw[13] = costToVol;

        for (var j = 0; j < FeatureDimension; j++)
            if (!double.IsFinite(raw[j])) return null;

        var x = new double[FeatureDimension];
        x[0] = 1.0d;
        x[10] = raw[10];
        x[11] = raw[11];

        var alpha = _config.FeatureEwmaAlpha;
        var clip = _config.FeatureWinsorClip;

        for (var j = 1; j < FeatureDimension; j++)
        {
            if (j == 10 || j == 11) continue;
            var val = raw[j];
            if (!state.EwmaInit[j])
            {
                state.EwmaMean[j] = val;
                state.EwmaVar[j] = 1.0d;
                state.EwmaInit[j] = true;
                x[j] = Math.Clamp(val, -clip, clip);
            }
            else
            {
                // Strictly causal: standardize with PRIOR EWMA mean/std before updating EWMA with val.
                var std = Math.Sqrt(Math.Max(state.EwmaVar[j], 1e-6d));
                var z = (val - state.EwmaMean[j]) / std;
                x[j] = double.IsFinite(z) ? Math.Clamp(z, -clip, clip) : 0d;

                var diff = val - state.EwmaMean[j];
                state.EwmaMean[j] += alpha * diff;
                state.EwmaVar[j] = (1.0d - alpha) * state.EwmaVar[j] + alpha * diff * diff;
                if (!double.IsFinite(state.EwmaVar[j]) || state.EwmaVar[j] < 1e-6d)
                    state.EwmaVar[j] = 1e-6d;
                if (state.EwmaVar[j] > 1e6d)
                    state.EwmaVar[j] = 1e6d;
            }
        }

        return x;
    }

    private bool UpdateHead(RlsHead head, double[] x, double targetY, double omega, double lambda, double eta)
    {
        var pred = Dot(head.W, x);
        if (!double.IsFinite(pred)) return false;

        var err = targetY - pred;
        var sigmaEps = Math.Sqrt(Math.Max(1.0d, head.Sigma2Eps));
        var huberBound = _config.HuberSigmaMultiple * sigmaEps;
        var errClipped = Math.Clamp(err, -huberBound, huberBound);

        var px = new double[FeatureDimension];
        for (var i = 0; i < FeatureDimension; i++)
        {
            var sum = 0d;
            for (var j = 0; j < FeatureDimension; j++)
                sum += head.P[i, j] * x[j];
            px[i] = sum;
        }

        var xPx = Math.Max(0d, Dot(x, px));
        var denom = lambda + omega * xPx;
        if (!double.IsFinite(denom) || denom <= 1e-12d)
            return false;

        var k = new double[FeatureDimension];
        var newW = new double[FeatureDimension];
        for (var i = 0; i < FeatureDimension; i++)
        {
            k[i] = (omega * px[i]) / denom;
            newW[i] = head.W[i] + k[i] * errClipped;
            if (!double.IsFinite(newW[i]))
                return false;
        }

        var newP = new double[FeatureDimension, FeatureDimension];
        var invLambda = 1.0d / lambda;
        for (var i = 0; i < FeatureDimension; i++)
        {
            for (var j = 0; j < FeatureDimension; j++)
            {
                var v = (head.P[i, j] - k[i] * px[j]) * invLambda;
                if (i == j) v += _config.RidgeLeakGamma;
                if (!double.IsFinite(v))
                    return false;
                newP[i, j] = v;
            }
        }

        // Exact symmetrization + diagonal bounds + Cauchy-Schwarz off-diagonal projection + global Cholesky PSD enforcement (W10A R1-m1).
        for (var i = 0; i < FeatureDimension; i++)
            newP[i, i] = Math.Clamp(newP[i, i], _config.DiagonalFloor, _config.DiagonalCap);

        for (var i = 0; i < FeatureDimension; i++)
        {
            for (var j = i + 1; j < FeatureDimension; j++)
            {
                var sym = 0.5d * (newP[i, j] + newP[j, i]);
                var maxOff = 0.999d * Math.Sqrt(newP[i, i] * newP[j, j]);
                var clamped = Math.Clamp(sym, -maxOff, maxOff);
                newP[i, j] = clamped;
                newP[j, i] = clamped;
            }
        }

        EnforceStrictPsd(newP, _config.DiagonalFloor);

        // Commit atomically.
        Array.Copy(newW, head.W, FeatureDimension);
        Array.Copy(newP, head.P, FeatureDimension * FeatureDimension);
        var nextVar = (1.0d - eta) * head.Sigma2Eps + eta * errClipped * errClipped;
        head.Sigma2Eps = double.IsFinite(nextVar) ? Math.Clamp(nextVar, 1.0d, 250_000.0d) : _config.InitialResidualVarianceBps2;
        head.NEff = lambda * head.NEff + omega;
        head.Updates++;
        return true;
    }

    private static double ComputeSimpleReturn(List<CausalRlsH1Bar> bars, int lag)
    {
        var n = bars.Count;
        if (n <= lag) return 0d;
        var prev = bars[n - 1 - lag].CloseMid;
        var cur = bars[n - 1].CloseMid;
        return SafeRelativeReturn(cur, prev);
    }

    private static double ComputeReturnStd(List<CausalRlsH1Bar> bars, int window)
    {
        var n = bars.Count;
        var count = Math.Min(window, n - 1);
        if (count < 2) return 1e-4d;
        var start = n - count;
        var sum = 0d;
        var rets = new double[count];
        for (var i = 0; i < count; i++)
        {
            var p0 = bars[start + i - 1].CloseMid;
            var p1 = bars[start + i].CloseMid;
            var r = SafeRelativeReturn(p1, p0);
            rets[i] = r;
            sum += r;
        }
        var mean = sum / count;
        var sq = 0d;
        for (var i = 0; i < count; i++)
        {
            var d = rets[i] - mean;
            sq += d * d;
        }
        var std = Math.Sqrt(sq / (count - 1));
        return double.IsFinite(std) && std > 1e-5d ? std : 1e-5d;
    }

    private static double ComputeVarianceRatio4h(List<CausalRlsH1Bar> bars)
    {
        var n = bars.Count;
        if (n < 28) return 0d;
        const int w1 = 24;
        var v1 = ComputeSampleVarianceOfLagReturns(bars, 1, w1);
        var v4 = ComputeSampleVarianceOfLagReturns(bars, 4, w1);
        if (v1 <= 1e-12d) return 0d;
        var vr = v4 / (4.0d * v1) - 1.0d;
        return double.IsFinite(vr) ? Math.Clamp(vr, -2.0d, 4.0d) : 0d;
    }

    private static double ComputeSampleVarianceOfLagReturns(List<CausalRlsH1Bar> bars, int lag, int count)
    {
        var n = bars.Count;
        var actual = Math.Min(count, n - lag);
        if (actual < 2) return 0d;
        var rets = new double[actual];
        var sum = 0d;
        var start = n - actual;
        for (var i = 0; i < actual; i++)
        {
            var p0 = bars[start + i - lag].CloseMid;
            var p1 = bars[start + i].CloseMid;
            var r = SafeRelativeReturn(p1, p0);
            rets[i] = r;
            sum += r;
        }
        var mean = sum / actual;
        var sq = 0d;
        for (var i = 0; i < actual; i++)
        {
            var d = rets[i] - mean;
            sq += d * d;
        }
        return sq / (actual - 1);
    }

    private static double ComputeLag1Autocorr(List<CausalRlsH1Bar> bars, int window)
    {
        var n = bars.Count;
        var count = Math.Min(window, n - 2);
        if (count < 4) return 0d;
        var start = n - count;
        var x = new double[count];
        var y = new double[count];
        double mx = 0d, my = 0d;
        for (var i = 0; i < count; i++)
        {
            var idx = start + i;
            var p0 = bars[idx - 2].CloseMid;
            var p1 = bars[idx - 1].CloseMid;
            var p2 = bars[idx].CloseMid;
            x[i] = SafeRelativeReturn(p1, p0);
            y[i] = SafeRelativeReturn(p2, p1);
            mx += x[i];
            my += y[i];
        }
        mx /= count;
        my /= count;
        double cov = 0d, vx = 0d, vy = 0d;
        for (var i = 0; i < count; i++)
        {
            var dx = x[i] - mx;
            var dy = y[i] - my;
            cov += dx * dy;
            vx += dx * dx;
            vy += dy * dy;
        }
        var denom = Math.Sqrt(vx * vy);
        if (denom <= 1e-12d) return 0d;
        var corr = cov / denom;
        return double.IsFinite(corr) ? Math.Clamp(corr, -1.0d, 1.0d) : 0d;
    }

    private static double ComputeMedian(List<double> values)
    {
        if (values.Count == 0) return 0d;
        values.Sort();
        var mid = values.Count / 2;
        return (values.Count & 1) == 1 ? values[mid] : 0.5d * (values[mid - 1] + values[mid]);
    }

    private static double Dot(double[] a, double[] b)
    {
        var s = 0d;
        for (var i = 0; i < FeatureDimension; i++)
            s += a[i] * b[i];
        return s;
    }

    private static double SafeRelativeReturn(decimal cur, decimal prev)
    {
        var p0 = (double)prev;
        var p1 = (double)cur;
        if (!double.IsFinite(p0) || !double.IsFinite(p1) || p0 <= 0d)
            return 0d;
        var r = (p1 - p0) / p0;
        return double.IsFinite(r) ? r : 0d;
    }

    public static bool IsStrictPsd(double[,] matrix, double minPivot = 1e-12d)
    {
        var n = matrix.GetLength(0);
        if (n != matrix.GetLength(1) || n == 0)
            return false;
        var l = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = matrix[i, j];
                if (!double.IsFinite(sum))
                    return false;
                for (var k = 0; k < j; k++)
                    sum -= l[i, k] * l[j, k];
                if (i == j)
                {
                    if (!double.IsFinite(sum) || sum <= minPivot)
                        return false;
                    l[i, j] = Math.Sqrt(sum);
                }
                else
                {
                    l[i, j] = sum / l[j, j];
                    if (!double.IsFinite(l[i, j]))
                        return false;
                }
            }
        }
        return true;
    }

    private static void EnforceStrictPsd(double[,] matrix, double diagonalFloor)
    {
        var minPivot = Math.Max(1e-12d, diagonalFloor * 1e-4d);
        if (IsStrictPsd(matrix, minPivot))
            return;

        // Shrink off-diagonals geometrically toward diagonal matrix (guaranteed strict PSD since diag >= diagonalFloor > 0).
        const int maxShrinkSteps = 24;
        const double shrinkFactor = 0.85d;
        var n = matrix.GetLength(0);
        for (var step = 0; step < maxShrinkSteps; step++)
        {
            for (var i = 0; i < n; i++)
            {
                for (var j = i + 1; j < n; j++)
                {
                    var scaled = matrix[i, j] * shrinkFactor;
                    matrix[i, j] = scaled;
                    matrix[j, i] = scaled;
                }
            }
            if (IsStrictPsd(matrix, minPivot))
                return;
        }

        // Deterministic fail-closed fallback: pure diagonal matrix with guaranteed strictly positive diagonal.
        for (var i = 0; i < n; i++)
        {
            matrix[i, i] = Math.Max(matrix[i, i], diagonalFloor);
            for (var j = i + 1; j < n; j++)
            {
                matrix[i, j] = 0d;
                matrix[j, i] = 0d;
            }
        }
    }

    private static double QuadForm(double[,] p, double[] x)
    {
        var s = 0d;
        for (var i = 0; i < FeatureDimension; i++)
        {
            var row = 0d;
            for (var j = 0; j < FeatureDimension; j++)
                row += p[i, j] * x[j];
            s += x[i] * row;
        }
        return s;
    }
}
