// MXM Val 13 — Pure Time-Series, Long-Memory Pooled Per-AssetClass Compact Causal Alpha Signal Engine (Native C# .NET 10).
//
// Design contract:
//  * Pure C# .NET 10 computation: ZERO external dependencies, ZERO LocalStorage, ZERO file I/O,
//    ZERO DateTime.UtcNow, ZERO Random, ZERO hardcoded symbols/dates/capital (300m never appears here).
//  * Generic asset-class classification exclusively via PepperstoneSymbolTaxonomy.Classify(bar.Symbol).AssetClass.
//  * Strictly causal (zero look-ahead bit-exact):
//      - Features, cross-sectional medians, EWMA standardization (prior-before-update), and volatility
//        at decisionTimeUtcMs use ONLY closed bars with CloseTimeUtcMs <= decisionTimeUtcMs.
//      - Pending labels opened at t0 for horizon H mature ONLY when CloseTimeUtcMs >= t0 + H*3600000
//        and CloseTimeUtcMs <= decisionTimeUtcMs; future bars are rejected fail-closed.
//      - R1-m1 fix: EWLS exponential decay is applied per active asset class ONLY AFTER bar validation
//        confirms accepted.Count > 0 (zero decay on invalid/duplicate/future-only calls or closed-market classes).
//  * Val 13: active horizons exclusively H in {12h, 24h, 48h}; SelectBestHorizonPerSymbol = false emits every
//    eligible horizon (deduplicated downstream by SKIP_ALREADY_OPEN_SYMBOL_HORIZON).
//  * Val 13 pure time-series 3-factor composite (ZERO cross-symbol dependency; xs_rel_strength_24h removed):
//      1) tsmom_2d     (weight 0.40): 48h vol-scaled return.
//      2) tsmom_10d    (weight 0.35): 240h vol-scaled return (MinHistoryBarsForFeatures = 241).
//      3) donchian_72h (weight 0.25): position within 72h high-low channel in [-1, +1].
//  * Homoscedastic unit-variance target: y_{i,H} = clip(r_i(t0 -> t0+H) / max(sigma_{i,H}(t0), 1e-4), -4, +4).
//  * Val 13 long-memory 1D Bayesian-Shrinkage EWLS per (AssetClass, H) accumulators (PriorBeta0 = 0.0,
//    PriorLambda0 = 30, EffectiveTauCycles = 1500, Newey-West omega = 1/H), POOLED across all horizons of the
//    asset class (PoolHorizonsPerAssetClass = true): beta_hat_c is identical for every H of class c.
//      - Bidirectional causal direction: sign(beta_hat_c * S_i(t)) learns trend (+beta) vs contrarian (-beta)
//        per generic asset class, with native auto-silencing on pure random walk (LcbZ = 0.25, MinEffectiveObs = 30).
//      - Adverse swap is evaluated on the EFFECTIVE proposed direction (not raw sign(S)).
//  * Generic XIX-A Friction-to-Volatility filter: TrueCostBps / (sigma_H * 10_000) <= 0.20.
//  * Val 13 horizon-aligned stop: Clamp(1.35 * sigma_1h * sqrt(min(H, 36)), 0.0025, 0.0250).
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Mxm.Core.CleanSlate;

public sealed record CausalCompactAlphaConfig
{
    public int[] HorizonsHours { get; init; } = new[] { 12, 24, 48 };
    public double WeightTsmom2d { get; init; } = 0.40d;
    public double WeightTsmom10d { get; init; } = 0.35d;
    public double WeightDonchian72h { get; init; } = 0.25d;
    public double FeatureEwmaAlpha { get; init; } = 1.0d / 336.0d;
    public int MinStandardizationWarmupBars { get; init; } = 72;
    public double FeatureWinsorClip { get; init; } = 3.0d;
    public double TargetClipZ { get; init; } = 4.0d;
    public double TargetSigmaFloor { get; init; } = 1e-4d;
    public double EffectiveTauCycles { get; init; } = 1500.0d;
    public double PriorBeta0 { get; init; } = 0.0d;
    public double PriorLambda0 { get; init; } = 30.0d;
    public double InitialResidualVariance { get; init; } = 1.0d;
    public double MinAbsCompositeScore { get; init; } = 0.45d;
    public double LcbZ { get; init; } = 0.25d;
    public double MinEffectiveObsForLive { get; init; } = 30.0d;
    public double MaxFrictionToVolatilityRatio { get; init; } = 0.20d;
    public double StopVolatilityMultiple { get; init; } = 1.35d;
    public int MaxStopHorizonRefHours { get; init; } = 36;
    public double MinStopFraction { get; init; } = 0.0025d;
    public double MaxStopFraction { get; init; } = 0.0250d;
    public int MinHistoryBarsForFeatures { get; init; } = 241;
    public int MaxHistoryBarsPerSymbol { get; init; } = 264;
    public int MaxPendingLabelsPerSymbol { get; init; } = 256;
    public bool SelectBestHorizonPerSymbol { get; init; } = false;
    public bool UsePerAssetClassHeads { get; init; } = true;
    /// <summary>Val 13: pool the (AssetClass, H) EWLS accumulators across all horizons of the class (beta_hat_c).</summary>
    public bool PoolHorizonsPerAssetClass { get; init; } = true;
    public bool AllowBidirectionalSign { get; init; } = true;
}

public sealed record CausalCompactAlphaTelemetrySnapshot(
    int HorizonsTracked,
    int SymbolsTracked,
    long TotalMaturedUpdates,
    long IgnoredFutureUpdates,
    long TotalEvaluations,
    long WarmupRejects,
    long FrictionToVolRejects,
    long LcbRejects,
    long EmittedCandidates,
    long InvalidInputRejects,
    IReadOnlyDictionary<int, double> SlopeBetaByHorizon,
    IReadOnlyDictionary<int, double> StandardErrorByHorizon,
    IReadOnlyDictionary<int, double> EffectiveObsByHorizon,
    long EmittedTrendCandidates = 0,
    long EmittedContrarianCandidates = 0,
    IReadOnlyDictionary<string, double>? SlopeBetaByClassHorizon = null,
    IReadOnlyDictionary<string, double>? StandardErrorByClassHorizon = null,
    IReadOnlyDictionary<string, double>? EffectiveObsByClassHorizon = null,
    IReadOnlyDictionary<string, long>? EmittedByClass = null);

public sealed class CausalCompactAlphaSignalEngine
{
    public const string FamilyCompactAlpha = "CAUSAL_COMPACT_ALPHA";
    public const string TimeframeH1 = "H1";

    /// <summary>Val 12: per-horizon timeframe key ("H12", "H16", "H24", "H48") isolating adapter/calibrator tuples.</summary>
    public static string TimeframeForHorizon(int horizonHours)
    {
        if (horizonHours < 1)
            throw new ArgumentOutOfRangeException(nameof(horizonHours), "horizonHours must be >= 1.");
        return "H" + horizonHours.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
    public const int FactorDimension = 3;
    private const long HourMs = 3_600_000L;

    private sealed class HorizonHead
    {
        public double SumWSY;
        public double SumWSS;
        public double SumW;
        public double Sigma2Eps;
        public long Updates;

        public HorizonHead(double initialResidualVar)
        {
            Sigma2Eps = initialResidualVar;
        }
    }

    private sealed class PendingLabel
    {
        public required long OpenTimeUtcMs { get; init; }
        public required int HorizonHours { get; init; }
        public required PepperstoneAssetClass AssetClass { get; init; }
        public required double EntryMidDouble { get; init; }
        public required double CompositeScore { get; init; }
        public required double SigmaHorizon { get; init; }
    }

    private sealed class SymbolState
    {
        public required PepperstoneAssetClass AssetClass { get; init; }
        public required string AssetClassName { get; init; }
        public readonly List<CausalRlsH1Bar> Bars = new();
        public readonly LinkedList<PendingLabel> Pending = new();
        public readonly double[] EwmaMean = new double[FactorDimension];
        public readonly double[] EwmaVar = new double[FactorDimension];
        public readonly int[] EwmaCount = new int[FactorDimension];
        public long LastCloseTimeUtcMs = long.MinValue;
    }

    private readonly CausalCompactAlphaConfig _config;
    private readonly int[] _horizons;
    private readonly double[] _weights;
    private readonly Dictionary<(PepperstoneAssetClass AssetClass, int HorizonHours), HorizonHead> _classHeads = new();
    private readonly Dictionary<PepperstoneAssetClass, long> _lastDecayDecisionTimeByClass = new();
    private readonly Dictionary<PepperstoneAssetClass, string> _assetClassNames = new();
    private readonly Dictionary<PepperstoneAssetClass, long> _emittedByClass = new();
    private readonly Dictionary<string, SymbolState> _symbols = new(StringComparer.Ordinal);

    private long _totalMaturedUpdates;
    private long _ignoredFutureUpdates;
    private long _totalEvaluations;
    private long _warmupRejects;
    private long _frictionToVolRejects;
    private long _lcbRejects;
    private long _emittedCandidates;
    private long _emittedTrendCandidates;
    private long _emittedContrarianCandidates;
    private long _invalidInputRejects;

    public CausalCompactAlphaSignalEngine(CausalCompactAlphaConfig? config = null)
    {
        _config = config ?? new CausalCompactAlphaConfig();
        ValidateConfigOrThrow(_config);

        _horizons = _config.HorizonsHours.OrderBy(h => h).ToArray();
        _weights = new[]
        {
            _config.WeightTsmom2d,
            _config.WeightTsmom10d,
            _config.WeightDonchian72h,
        };
    }

    public IReadOnlyList<int> HorizonsHours => _horizons;

    public static bool IsValidConfig(CausalCompactAlphaConfig? cfg)
    {
        if (cfg is null) return false;
        if (cfg.HorizonsHours is null || cfg.HorizonsHours.Length == 0) return false;
        var seen = new HashSet<int>();
        foreach (var h in cfg.HorizonsHours)
        {
            if (h <= 0 || h > 240) return false;
            if (!seen.Add(h)) return false;
        }
        if (!double.IsFinite(cfg.WeightTsmom2d) || cfg.WeightTsmom2d < 0d) return false;
        if (!double.IsFinite(cfg.WeightTsmom10d) || cfg.WeightTsmom10d < 0d) return false;
        if (!double.IsFinite(cfg.WeightDonchian72h) || cfg.WeightDonchian72h < 0d) return false;
        var wSum = cfg.WeightTsmom2d + cfg.WeightTsmom10d + cfg.WeightDonchian72h;
        if (!double.IsFinite(wSum) || wSum <= 0d) return false;
        if (!double.IsFinite(cfg.FeatureEwmaAlpha) || cfg.FeatureEwmaAlpha <= 0d || cfg.FeatureEwmaAlpha >= 1.0d) return false;
        if (cfg.MinStandardizationWarmupBars < 2) return false;
        if (!double.IsFinite(cfg.FeatureWinsorClip) || cfg.FeatureWinsorClip <= 0d) return false;
        if (!double.IsFinite(cfg.TargetClipZ) || cfg.TargetClipZ <= 0d) return false;
        if (!double.IsFinite(cfg.TargetSigmaFloor) || cfg.TargetSigmaFloor <= 0d) return false;
        if (!double.IsFinite(cfg.EffectiveTauCycles) || cfg.EffectiveTauCycles < 2.0d) return false;
        if (!double.IsFinite(cfg.PriorBeta0)) return false;
        if (!double.IsFinite(cfg.PriorLambda0) || cfg.PriorLambda0 <= 0d) return false;
        if (!double.IsFinite(cfg.InitialResidualVariance) || cfg.InitialResidualVariance <= 0d) return false;
        if (!double.IsFinite(cfg.MinAbsCompositeScore) || cfg.MinAbsCompositeScore < 0d) return false;
        if (!double.IsFinite(cfg.LcbZ) || cfg.LcbZ < 0d) return false;
        if (!double.IsFinite(cfg.MinEffectiveObsForLive) || cfg.MinEffectiveObsForLive < 0d) return false;
        if (!double.IsFinite(cfg.MaxFrictionToVolatilityRatio) || cfg.MaxFrictionToVolatilityRatio <= 0d) return false;
        if (!double.IsFinite(cfg.StopVolatilityMultiple) || cfg.StopVolatilityMultiple <= 0d) return false;
        if (cfg.MaxStopHorizonRefHours < 1 || cfg.MaxStopHorizonRefHours > 240) return false;
        if (!double.IsFinite(cfg.MinStopFraction) || cfg.MinStopFraction <= 0d) return false;
        if (!double.IsFinite(cfg.MaxStopFraction) || cfg.MaxStopFraction < cfg.MinStopFraction) return false;
        if (cfg.MinHistoryBarsForFeatures < 241) return false;
        if (cfg.MaxHistoryBarsPerSymbol < cfg.MinHistoryBarsForFeatures) return false;
        if (cfg.MaxPendingLabelsPerSymbol < 1) return false;
        return true;
    }

    private static void ValidateConfigOrThrow(CausalCompactAlphaConfig cfg)
    {
        if (cfg is null)
            throw new ArgumentNullException(nameof(cfg));
        if (cfg.HorizonsHours is null || cfg.HorizonsHours.Length == 0)
            throw new ArgumentException("HorizonsHours must be non-empty.", nameof(cfg));
        var seen = new HashSet<int>();
        foreach (var h in cfg.HorizonsHours)
        {
            if (h <= 0 || h > 240)
                throw new ArgumentOutOfRangeException(nameof(cfg), "All HorizonsHours must be in (0, 240].");
            if (!seen.Add(h))
                throw new ArgumentException("HorizonsHours must not contain duplicates.", nameof(cfg));
        }
        if (!double.IsFinite(cfg.WeightTsmom2d) || cfg.WeightTsmom2d < 0d ||
            !double.IsFinite(cfg.WeightTsmom10d) || cfg.WeightTsmom10d < 0d ||
            !double.IsFinite(cfg.WeightDonchian72h) || cfg.WeightDonchian72h < 0d ||
            !double.IsFinite(cfg.WeightTsmom2d + cfg.WeightTsmom10d + cfg.WeightDonchian72h) ||
            (cfg.WeightTsmom2d + cfg.WeightTsmom10d + cfg.WeightDonchian72h) <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Factor weights must be finite, non-negative, and have positive sum.");
        if (!double.IsFinite(cfg.FeatureEwmaAlpha) || cfg.FeatureEwmaAlpha <= 0d || cfg.FeatureEwmaAlpha >= 1.0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "FeatureEwmaAlpha must be finite in (0, 1).");
        if (cfg.MinStandardizationWarmupBars < 2)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MinStandardizationWarmupBars must be >= 2.");
        if (!double.IsFinite(cfg.FeatureWinsorClip) || cfg.FeatureWinsorClip <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "FeatureWinsorClip must be finite and > 0.");
        if (!double.IsFinite(cfg.TargetClipZ) || cfg.TargetClipZ <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "TargetClipZ must be finite and > 0.");
        if (!double.IsFinite(cfg.TargetSigmaFloor) || cfg.TargetSigmaFloor <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "TargetSigmaFloor must be finite and > 0.");
        if (!double.IsFinite(cfg.EffectiveTauCycles) || cfg.EffectiveTauCycles < 2.0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "EffectiveTauCycles must be finite and >= 2.");
        if (!double.IsFinite(cfg.PriorBeta0))
            throw new ArgumentOutOfRangeException(nameof(cfg), "PriorBeta0 must be finite.");
        if (!double.IsFinite(cfg.PriorLambda0) || cfg.PriorLambda0 <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "PriorLambda0 must be finite and > 0.");
        if (!double.IsFinite(cfg.InitialResidualVariance) || cfg.InitialResidualVariance <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "InitialResidualVariance must be finite and > 0.");
        if (!double.IsFinite(cfg.MinAbsCompositeScore) || cfg.MinAbsCompositeScore < 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MinAbsCompositeScore must be finite and >= 0.");
        if (!double.IsFinite(cfg.LcbZ) || cfg.LcbZ < 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "LcbZ must be finite and >= 0.");
        if (!double.IsFinite(cfg.MinEffectiveObsForLive) || cfg.MinEffectiveObsForLive < 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MinEffectiveObsForLive must be finite and >= 0.");
        if (!double.IsFinite(cfg.MaxFrictionToVolatilityRatio) || cfg.MaxFrictionToVolatilityRatio <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MaxFrictionToVolatilityRatio must be finite and > 0.");
        if (!double.IsFinite(cfg.StopVolatilityMultiple) || cfg.StopVolatilityMultiple <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "StopVolatilityMultiple must be finite and > 0.");
        if (cfg.MaxStopHorizonRefHours < 1 || cfg.MaxStopHorizonRefHours > 240)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MaxStopHorizonRefHours must be in [1, 240].");
        if (!double.IsFinite(cfg.MinStopFraction) || cfg.MinStopFraction <= 0d ||
            !double.IsFinite(cfg.MaxStopFraction) || cfg.MaxStopFraction < cfg.MinStopFraction)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Stop fraction bounds must be finite with 0 < Min <= Max.");
        if (cfg.MinHistoryBarsForFeatures < 241)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MinHistoryBarsForFeatures must be >= 241 (tsmom_10d needs 240 closed returns).");
        if (cfg.MaxHistoryBarsPerSymbol < cfg.MinHistoryBarsForFeatures)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MaxHistoryBarsPerSymbol must be >= MinHistoryBarsForFeatures.");
        if (cfg.MaxPendingLabelsPerSymbol < 1)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MaxPendingLabelsPerSymbol must be >= 1.");
    }

    private HorizonHead GetOrCreateHead(PepperstoneAssetClass assetClass, int horizonHours)
    {
        var key = (assetClass, horizonHours);
        if (!_classHeads.TryGetValue(key, out var head))
        {
            head = new HorizonHead(_config.InitialResidualVariance);
            _classHeads[key] = head;
        }
        return head;
    }

    private void ComputeSlopeFromHead(HorizonHead head, out double betaHat, out double seBeta, out double nEff)
    {
        var denom = head.SumWSS + _config.PriorLambda0;
        betaHat = (head.SumWSY + _config.PriorLambda0 * _config.PriorBeta0) / denom;
        seBeta = Math.Sqrt(Math.Max(1e-12d, head.Sigma2Eps / denom));
        nEff = head.SumW;
    }

    public bool TryGetClassHorizonSlope(
        PepperstoneAssetClass assetClass,
        int horizonHours,
        out double betaHat,
        out double seBeta,
        out double nEff)
    {
        if (Array.IndexOf(_horizons, horizonHours) < 0)
        {
            betaHat = 0d;
            seBeta = 0d;
            nEff = 0d;
            return false;
        }

        var bucket = _config.UsePerAssetClassHeads ? assetClass : PepperstoneAssetClass.Unknown;
        if (_config.PoolHorizonsPerAssetClass)
        {
            ComputePooledClassSlope(bucket, out betaHat, out seBeta, out nEff);
            return true;
        }
        if (!_classHeads.TryGetValue((bucket, horizonHours), out var head))
        {
            betaHat = _config.PriorBeta0;
            seBeta = Math.Sqrt(Math.Max(1e-12d, _config.InitialResidualVariance / _config.PriorLambda0));
            nEff = 0d;
            return true;
        }

        ComputeSlopeFromHead(head, out betaHat, out seBeta, out nEff);
        return true;
    }

    /// <summary>
    /// Val 13: beta_hat_c pooled across all active horizons of the asset class (omega = 1/H already applied
    /// on update). Deterministic iteration over the sorted horizon array; identical for every H of class c.
    /// </summary>
    private void ComputePooledClassSlope(PepperstoneAssetClass bucket, out double betaHat, out double seBeta, out double nEff)
    {
        double sumWsy = 0d, sumWss = 0d, sumW = 0d, weightedVar = 0d;
        var matched = 0;
        foreach (var h in _horizons)
        {
            if (!_classHeads.TryGetValue((bucket, h), out var head))
                continue;
            sumWsy += head.SumWSY;
            sumWss += head.SumWSS;
            sumW += head.SumW;
            weightedVar += Math.Max(1e-9d, head.SumW) * head.Sigma2Eps;
            matched++;
        }
        if (matched == 0)
        {
            betaHat = _config.PriorBeta0;
            seBeta = Math.Sqrt(Math.Max(1e-12d, _config.InitialResidualVariance / _config.PriorLambda0));
            nEff = 0d;
            return;
        }
        var weightSum = 0d;
        foreach (var h in _horizons)
            if (_classHeads.TryGetValue((bucket, h), out var hd))
                weightSum += Math.Max(1e-9d, hd.SumW);
        var sigma2 = weightSum > 1e-9d ? weightedVar / weightSum : _config.InitialResidualVariance;
        var denom = sumWss + _config.PriorLambda0;
        betaHat = (sumWsy + _config.PriorLambda0 * _config.PriorBeta0) / denom;
        seBeta = Math.Sqrt(Math.Max(1e-12d, sigma2 / denom));
        nEff = sumW;
    }

    public bool TryGetHorizonSlope(int horizonHours, out double betaHat, out double seBeta, out double nEff)
    {
        if (Array.IndexOf(_horizons, horizonHours) < 0)
        {
            betaHat = 0d;
            seBeta = 0d;
            nEff = 0d;
            return false;
        }

        double sumWsy = 0d;
        double sumWss = 0d;
        double sumW = 0d;
        double weightedVar = 0d;
        int matched = 0;

        foreach (var kv in _classHeads)
        {
            if (kv.Key.HorizonHours != horizonHours)
                continue;
            var head = kv.Value;
            sumWsy += head.SumWSY;
            sumWss += head.SumWSS;
            sumW += head.SumW;
            var weight = Math.Max(1e-9d, head.SumW);
            weightedVar += weight * head.Sigma2Eps;
            matched++;
        }

        if (matched == 0)
        {
            betaHat = _config.PriorBeta0;
            seBeta = Math.Sqrt(Math.Max(1e-12d, _config.InitialResidualVariance / _config.PriorLambda0));
            nEff = 0d;
            return true;
        }

        var denom = sumWss + _config.PriorLambda0;
        var sigma2 = sumW > 1e-9d ? weightedVar / sumW : _config.InitialResidualVariance;
        betaHat = (sumWsy + _config.PriorLambda0 * _config.PriorBeta0) / denom;
        seBeta = Math.Sqrt(Math.Max(1e-12d, sigma2 / denom));
        nEff = sumW;
        return true;
    }

    public CausalCompactAlphaTelemetrySnapshot GetTelemetrySnapshot()
    {
        var betas = new Dictionary<int, double>(_horizons.Length);
        var ses = new Dictionary<int, double>(_horizons.Length);
        var neffs = new Dictionary<int, double>(_horizons.Length);
        foreach (var h in _horizons)
        {
            TryGetHorizonSlope(h, out var b, out var se, out var n);
            betas[h] = b;
            ses[h] = se;
            neffs[h] = n;
        }

        var orderedClasses = _assetClassNames.Keys.OrderBy(c => (int)c).ToArray();
        var betaByClassH = new Dictionary<string, double>(orderedClasses.Length * _horizons.Length, StringComparer.Ordinal);
        var seByClassH = new Dictionary<string, double>(orderedClasses.Length * _horizons.Length, StringComparer.Ordinal);
        var neffByClassH = new Dictionary<string, double>(orderedClasses.Length * _horizons.Length, StringComparer.Ordinal);
        var emittedByClass = new Dictionary<string, long>(orderedClasses.Length, StringComparer.Ordinal);

        foreach (var cls in orderedClasses)
        {
            var clsName = _assetClassNames[cls];
            emittedByClass[clsName] = _emittedByClass.TryGetValue(cls, out var cnt) ? cnt : 0L;
            foreach (var h in _horizons)
            {
                var key = string.Concat(clsName, "_", h.ToString(CultureInfo.InvariantCulture), "h");
                TryGetClassHorizonSlope(cls, h, out var cb, out var cse, out var cn);
                betaByClassH[key] = cb;
                seByClassH[key] = cse;
                neffByClassH[key] = cn;
            }
        }

        return new CausalCompactAlphaTelemetrySnapshot(
            HorizonsTracked: _horizons.Length,
            SymbolsTracked: _symbols.Count,
            TotalMaturedUpdates: _totalMaturedUpdates,
            IgnoredFutureUpdates: _ignoredFutureUpdates,
            TotalEvaluations: _totalEvaluations,
            WarmupRejects: _warmupRejects,
            FrictionToVolRejects: _frictionToVolRejects,
            LcbRejects: _lcbRejects,
            EmittedCandidates: _emittedCandidates,
            InvalidInputRejects: _invalidInputRejects,
            SlopeBetaByHorizon: betas,
            StandardErrorByHorizon: ses,
            EffectiveObsByHorizon: neffs,
            EmittedTrendCandidates: _emittedTrendCandidates,
            EmittedContrarianCandidates: _emittedContrarianCandidates,
            SlopeBetaByClassHorizon: betaByClassH,
            StandardErrorByClassHorizon: seByClassH,
            EffectiveObsByClassHorizon: neffByClassH,
            EmittedByClass: emittedByClass);
    }

    /// <summary>
    /// Strictly causal step at H1 bar close timestamp.
    /// Guarantees permutation invariance (sorts by Symbol Ordinal, CloseTimeUtcMs, OpenTimeUtcMs),
    /// bit-exact zero look-ahead, zero decay on empty/rejected batches (R1-m1), and overflow safety
    /// on extreme decimal prices.
    /// </summary>
    public IReadOnlyList<CausalRlsSignalCandidate> OnTimestampClosed(
        long decisionTimeUtcMs,
        IReadOnlyList<CausalRlsH1Bar> closedBars)
    {
        if (closedBars is null || closedBars.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        // Permutation-invariant deterministic ordering (with CloseTimeUtcMs tie-breaker).
        var ordered = new List<CausalRlsH1Bar>(closedBars.Count);
        for (var i = 0; i < closedBars.Count; i++)
            ordered.Add(closedBars[i]);
        ordered.Sort((a, b) =>
        {
            var cmp = string.CompareOrdinal(a.Symbol, b.Symbol);
            if (cmp != 0) return cmp;
            cmp = a.CloseTimeUtcMs.CompareTo(b.CloseTimeUtcMs);
            if (cmp != 0) return cmp;
            return a.OpenTimeUtcMs.CompareTo(b.OpenTimeUtcMs);
        });

        // Pass 1a: strictly validate bars BEFORE applying any EWLS decay (R1-m1).
        var accepted = new List<(CausalRlsH1Bar Bar, SymbolState State, double CloseDouble)>(ordered.Count);
        var activeClasses = new HashSet<PepperstoneAssetClass>();

        foreach (var bar in ordered)
        {
            if (string.IsNullOrWhiteSpace(bar.Symbol) ||
                bar.OpenMid <= 0m || bar.HighMid <= 0m || bar.LowMid <= 0m || bar.CloseMid <= 0m ||
                bar.HighMid < bar.LowMid ||
                !double.IsFinite(bar.SpreadBps) || bar.SpreadBps < 0d ||
                !double.IsFinite(bar.RoundTripCostBps) || bar.RoundTripCostBps < 0d)
            {
                _invalidInputRejects++;
                continue;
            }

            if (bar.CloseTimeUtcMs > decisionTimeUtcMs)
            {
                _ignoredFutureUpdates++;
                continue;
            }

            var closeDouble = (double)bar.CloseMid;
            if (!double.IsFinite(closeDouble) || closeDouble <= 0d)
            {
                _invalidInputRejects++;
                continue;
            }

            if (!_symbols.TryGetValue(bar.Symbol, out var st))
            {
                var classification = PepperstoneSymbolTaxonomy.Classify(bar.Symbol);
                var bucketClass = _config.UsePerAssetClassHeads
                    ? classification.AssetClass
                    : PepperstoneAssetClass.Unknown;
                var bucketName = _config.UsePerAssetClassHeads
                    ? classification.AssetClassName
                    : "GLOBAL";
                st = new SymbolState
                {
                    AssetClass = bucketClass,
                    AssetClassName = bucketName,
                };
                _symbols[bar.Symbol] = st;
                _assetClassNames[bucketClass] = bucketName;
                foreach (var h in _horizons)
                    _ = GetOrCreateHead(bucketClass, h);
            }

            if (bar.CloseTimeUtcMs <= st.LastCloseTimeUtcMs)
            {
                _invalidInputRejects++;
                continue;
            }

            // Advance monotonic bar timestamp immediately so duplicate bars within the same batch are rejected.
            st.LastCloseTimeUtcMs = bar.CloseTimeUtcMs;
            activeClasses.Add(st.AssetClass);
            accepted.Add((bar, st, closeDouble));
        }

        // R1-m1: zero valid bars accepted -> ZERO EWLS decay.
        if (accepted.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        // Apply per-timestamp exponential decay ONCE per active asset class (deterministic order).
        // Closed-market classes (e.g. FX/Equity on weekends while Crypto trades) retain their memory untouched.
        foreach (var cls in activeClasses.OrderBy(c => (int)c))
        {
            if (!_lastDecayDecisionTimeByClass.TryGetValue(cls, out var lastDecayMs))
            {
                _lastDecayDecisionTimeByClass[cls] = decisionTimeUtcMs;
            }
            else if (decisionTimeUtcMs > lastDecayMs)
            {
                foreach (var h in _horizons)
                {
                    var head = GetOrCreateHead(cls, h);
                    var tauH = _config.EffectiveTauCycles * h;
                    var lambda = 1.0d - 1.0d / tauH;
                    head.SumWSY *= lambda;
                    head.SumWSS *= lambda;
                    head.SumW *= lambda;
                }
                _lastDecayDecisionTimeByClass[cls] = decisionTimeUtcMs;
            }
        }

        // Pass 1b: ingest accepted bars and mature eligible pending labels strictly at CloseTimeUtcMs >= t0 + H*HourMs.
        foreach (var (bar, st, closeDouble) in accepted)
        {
            st.Bars.Add(bar);
            if (st.Bars.Count > _config.MaxHistoryBarsPerSymbol)
                st.Bars.RemoveAt(0);

            var node = st.Pending.First;
            while (node is not null)
            {
                var next = node.Next;
                var lbl = node.Value;
                var maturityMs = checked(lbl.OpenTimeUtcMs + (long)lbl.HorizonHours * HourMs);
                if (bar.CloseTimeUtcMs >= maturityMs)
                {
                    var relRet = SafeRelativeReturn(closeDouble, lbl.EntryMidDouble);
                    var sigmaEff = Math.Max(lbl.SigmaHorizon, _config.TargetSigmaFloor);
                    var y = Math.Clamp(relRet / sigmaEff, -_config.TargetClipZ, _config.TargetClipZ);
                    if (double.IsFinite(y) && double.IsFinite(lbl.CompositeScore))
                        UpdateHorizonHead(lbl.AssetClass, lbl.HorizonHours, lbl.CompositeScore, y);
                    st.Pending.Remove(node);
                }
                node = next;
            }
        }

        // Pass 2 (Val 13): pure per-symbol time-series features (ZERO cross-symbol dependency).
        var perSymRaw = new Dictionary<string, (double Tsmom2d, double Tsmom10d, double Donchian72, double Sigma1h)>(
            accepted.Count, StringComparer.Ordinal);

        foreach (var (bar, st, _) in accepted)
        {
            if (st.Bars.Count < _config.MinHistoryBarsForFeatures)
                continue;

            var n = st.Bars.Count;
            var cNow = (double)st.Bars[n - 1].CloseMid;
            var c48 = (double)st.Bars[n - 1 - 48].CloseMid;
            var c240 = (double)st.Bars[n - 1 - 240].CloseMid;

            var r48 = SafeRelativeReturn(cNow, c48);
            var r240 = SafeRelativeReturn(cNow, c240);

            var sigma1h48 = ComputeReturnStdDev(st.Bars, 48);
            var sigma1h72 = ComputeReturnStdDev(st.Bars, 72);
            var sigma1h240 = ComputeReturnStdDev(st.Bars, 240);

            var sigma48h = Math.Max(sigma1h48 * Math.Sqrt(48.0d), 1e-5d);
            var sigma240h = Math.Max(sigma1h240 * Math.Sqrt(240.0d), 1e-5d);

            var tsmom2d = r48 / sigma48h;
            var tsmom10d = r240 / sigma240h;
            var donchian72 = ComputeDonchianPosition(st.Bars, 72);

            if (!double.IsFinite(tsmom2d) || !double.IsFinite(tsmom10d) ||
                !double.IsFinite(donchian72) || !double.IsFinite(sigma1h72) || sigma1h72 <= 0d)
                continue;

            perSymRaw[bar.Symbol] = (tsmom2d, tsmom10d, donchian72, sigma1h72);
        }

        if (perSymRaw.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        var candidates = new List<CausalRlsSignalCandidate>(accepted.Count);

        // Pass 3: standardize causally (prior before update), compute composite score S, enqueue labels, emit signals.
        foreach (var (bar, st, closeDouble) in accepted)
        {
            if (!perSymRaw.TryGetValue(bar.Symbol, out var raw))
                continue;

            var rawVec = new[]
            {
                raw.Tsmom2d,
                raw.Tsmom10d,
                raw.Donchian72,
            };

            // Strictly causal EWMA standardization: compute z BEFORE updating EWMA with bar t.
            var zVec = new double[FactorDimension];
            var warmedUp = true;
            for (var k = 0; k < FactorDimension; k++)
            {
                var x = rawVec[k];
                if (!double.IsFinite(x)) x = 0d;

                var cnt = st.EwmaCount[k];
                if (cnt < _config.MinStandardizationWarmupBars)
                    warmedUp = false;

                if (cnt >= 2)
                {
                    var std = Math.Sqrt(Math.Max(st.EwmaVar[k], 1e-12d));
                    var z = (x - st.EwmaMean[k]) / std;
                    zVec[k] = double.IsFinite(z)
                        ? Math.Clamp(z, -_config.FeatureWinsorClip, _config.FeatureWinsorClip)
                        : 0d;
                }
                else
                {
                    zVec[k] = 0d;
                }

                // Update EWMA AFTER computing z.
                if (cnt == 0)
                {
                    st.EwmaMean[k] = x;
                    st.EwmaVar[k] = 1.0d;
                    st.EwmaCount[k] = 1;
                }
                else
                {
                    var alpha = _config.FeatureEwmaAlpha;
                    var diff = x - st.EwmaMean[k];
                    st.EwmaMean[k] += alpha * diff;
                    var diff2 = x - st.EwmaMean[k];
                    st.EwmaVar[k] = (1.0d - alpha) * st.EwmaVar[k] + alpha * diff * diff2;
                    if (!double.IsFinite(st.EwmaVar[k]) || st.EwmaVar[k] < 1e-12d)
                        st.EwmaVar[k] = 1e-12d;
                    st.EwmaCount[k] = cnt + 1;
                }
            }

            if (!warmedUp)
            {
                _warmupRejects += _horizons.Length;
                continue;
            }

            var compositeScore =
                _weights[0] * zVec[0] +
                _weights[1] * zVec[1] +
                _weights[2] * zVec[2];

            if (!double.IsFinite(compositeScore))
                continue;

            // Enqueue strictly causal pending labels for every active horizon.
            foreach (var h in _horizons)
            {
                var sigmaH = raw.Sigma1h * Math.Sqrt(h);
                if (!double.IsFinite(sigmaH) || sigmaH <= 0d)
                    continue;

                if (st.Pending.Count >= _config.MaxPendingLabelsPerSymbol)
                    st.Pending.RemoveFirst();

                st.Pending.AddLast(new PendingLabel
                {
                    OpenTimeUtcMs = bar.CloseTimeUtcMs,
                    HorizonHours = h,
                    AssetClass = st.AssetClass,
                    EntryMidDouble = closeDouble,
                    CompositeScore = compositeScore,
                    SigmaHorizon = sigmaH,
                });
            }

            var absScore = Math.Abs(compositeScore);
            CausalRlsSignalCandidate? bestForSymbol = null;
            bool bestIsTrend = true;

            foreach (var h in _horizons)
            {
                _totalEvaluations++;
                if (absScore < _config.MinAbsCompositeScore || absScore <= 1e-12d)
                {
                    _lcbRejects++;
                    continue;
                }

                var sigmaH = raw.Sigma1h * Math.Sqrt(h);
                var sigmaHBps = sigmaH * 10_000d;
                if (!double.IsFinite(sigmaHBps) || sigmaHBps <= 1e-9d)
                {
                    _invalidInputRejects++;
                    continue;
                }

                TryGetClassHorizonSlope(st.AssetClass, h, out var betaHat, out var seBeta, out var nEff);
                if (!double.IsFinite(betaHat) || !double.IsFinite(seBeta))
                {
                    _lcbRejects++;
                    continue;
                }

                // Val 12 R1-m2: anti-warmup-loss gate — no live emission before enough effective observations.
                if (!double.IsFinite(nEff) || nEff < _config.MinEffectiveObsForLive)
                {
                    _warmupRejects++;
                    continue;
                }

                int direction;
                double expectedGrossBps;
                if (_config.AllowBidirectionalSign)
                {
                    var signedPrediction = betaHat * compositeScore;
                    if (!double.IsFinite(signedPrediction) || Math.Abs(betaHat) <= 1e-12d || Math.Abs(signedPrediction) <= 1e-12d)
                    {
                        _lcbRejects++;
                        continue;
                    }
                    direction = signedPrediction > 0d ? 1 : -1;
                    expectedGrossBps = Math.Abs(signedPrediction) * sigmaHBps;
                }
                else
                {
                    if (betaHat <= 1e-12d)
                    {
                        _lcbRejects++;
                        continue;
                    }
                    direction = compositeScore > 0d ? 1 : -1;
                    expectedGrossBps = betaHat * absScore * sigmaHBps;
                }

                // Conservative TrueCostBps including adverse swap evaluated on the EFFECTIVE proposed direction.
                var adverseSwapBps = bar.Financing.HasValue
                    ? CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                        direction,
                        h,
                        bar.CloseTimeUtcMs,
                        bar.Financing.Value)
                    : 0d;
                // Val 12 R1-m1: fail-closed on invalid swap estimate (never coerced to 0).
                if (!double.IsFinite(adverseSwapBps) || adverseSwapBps < 0d)
                {
                    _invalidInputRejects++;
                    continue;
                }

                var trueCostBps = bar.RoundTripCostBps + adverseSwapBps;
                if (!double.IsFinite(trueCostBps) || trueCostBps < 0d)
                {
                    _invalidInputRejects++;
                    continue;
                }

                // Generic XIX-A Friction-to-Volatility gate (zero hardcoded symbols/dates/capital).
                if (trueCostBps > 0d && (trueCostBps / sigmaHBps) > _config.MaxFrictionToVolatilityRatio)
                {
                    _frictionToVolRejects++;
                    continue;
                }

                var seBps = seBeta * absScore * sigmaHBps;
                var edgeLcbBps = expectedGrossBps - _config.LcbZ * seBps - trueCostBps;

                if (!double.IsFinite(edgeLcbBps) || edgeLcbBps <= 0d)
                {
                    _lcbRejects++;
                    continue;
                }

                // Val 13: stop distance anchored at min(H, MaxStopHorizonRefHours = 36h) => 1.35 sigma_36h at H = 48h.
                var stopHorizonRef = Math.Min(h, _config.MaxStopHorizonRefHours);
                var sigmaStopRef = raw.Sigma1h * Math.Sqrt(stopHorizonRef);
                var stopDist = Math.Clamp(
                    _config.StopVolatilityMultiple * sigmaStopRef,
                    _config.MinStopFraction,
                    _config.MaxStopFraction);
                var scoreLowerBound = edgeLcbBps / Math.Max(1.0d, sigmaHBps);
                var isTrend = betaHat > 0d;

                var cand = new CausalRlsSignalCandidate(
                    Symbol: bar.Symbol,
                    FamilyId: FamilyCompactAlpha,
                    Timeframe: TimeframeForHorizon(h),
                    HorizonHours: h,
                    Direction: direction,
                    PredictedGrossEdgeBps: expectedGrossBps,
                    StandardErrorBps: seBps,
                    EdgeLcbBps: edgeLcbBps,
                    EstimatedTrueCostBps: trueCostBps,
                    StopDistanceFraction: stopDist,
                    SigmaHorizon: sigmaH,
                    ScoreLowerBound: scoreLowerBound,
                    PooledEffectiveObs: nEff,
                    ResidualEffectiveObs: 0d,
                    FeatureSnapshot: (double[])zVec.Clone());

                if (_config.SelectBestHorizonPerSymbol)
                {
                    if (bestForSymbol is null ||
                        cand.EdgeLcbBps > bestForSymbol.EdgeLcbBps ||
                        (cand.EdgeLcbBps == bestForSymbol.EdgeLcbBps && cand.ScoreLowerBound > bestForSymbol.ScoreLowerBound) ||
                        (cand.EdgeLcbBps == bestForSymbol.EdgeLcbBps && cand.ScoreLowerBound == bestForSymbol.ScoreLowerBound && cand.HorizonHours < bestForSymbol.HorizonHours))
                    {
                        bestForSymbol = cand;
                        bestIsTrend = isTrend;
                    }
                }
                else
                {
                    candidates.Add(cand);
                    RecordEmission(st.AssetClass, isTrend);
                }
            }

            if (_config.SelectBestHorizonPerSymbol && bestForSymbol is not null)
            {
                candidates.Add(bestForSymbol);
                RecordEmission(st.AssetClass, bestIsTrend);
            }
        }

        return candidates;
    }

    private void RecordEmission(PepperstoneAssetClass assetClass, bool isTrend)
    {
        _emittedCandidates++;
        if (isTrend) _emittedTrendCandidates++;
        else _emittedContrarianCandidates++;
        _emittedByClass[assetClass] = _emittedByClass.TryGetValue(assetClass, out var cur) ? cur + 1L : 1L;
    }

    private void UpdateHorizonHead(PepperstoneAssetClass assetClass, int horizonHours, double score, double y)
    {
        var head = GetOrCreateHead(assetClass, horizonHours);

        var omega = 1.0d / horizonHours;
        var tauH = _config.EffectiveTauCycles * horizonHours;
        var eta = 1.0d / tauH;

        var denomBefore = head.SumWSS + _config.PriorLambda0;
        var betaBefore = (head.SumWSY + _config.PriorLambda0 * _config.PriorBeta0) / denomBefore;
        var residual = y - betaBefore * score;

        head.SumWSY += omega * score * y;
        head.SumWSS += omega * score * score;
        head.SumW += omega;
        head.Sigma2Eps = Math.Clamp((1.0d - eta) * head.Sigma2Eps + eta * residual * residual, 1e-4d, 16.0d);
        head.Updates++;
        _totalMaturedUpdates++;
    }

    private static double SafeRelativeReturn(double cur, double prev)
    {
        if (!double.IsFinite(cur) || !double.IsFinite(prev) || prev <= 0d)
            return 0d;
        var r = (cur - prev) / prev;
        return double.IsFinite(r) ? r : 0d;
    }

    private static double ComputeReturnStdDev(List<CausalRlsH1Bar> bars, int window)
    {
        var n = bars.Count;
        var count = Math.Min(window, n - 1);
        if (count < 2) return 0d;
        var start = n - count;
        var mean = 0d;
        var rets = new double[count];
        for (var i = 0; i < count; i++)
        {
            var r = SafeRelativeReturn((double)bars[start + i].CloseMid, (double)bars[start + i - 1].CloseMid);
            rets[i] = r;
            mean += r;
        }
        mean /= count;
        var sq = 0d;
        for (var i = 0; i < count; i++)
        {
            var d = rets[i] - mean;
            sq += d * d;
        }
        var varVal = sq / (count - 1);
        return double.IsFinite(varVal) && varVal > 0d ? Math.Sqrt(varVal) : 0d;
    }

    private static double ComputeDonchianPosition(List<CausalRlsH1Bar> bars, int window)
    {
        var n = bars.Count;
        var count = Math.Min(window, n);
        if (count < 2) return 0d;
        var start = n - count;
        var high = double.NegativeInfinity;
        var low = double.PositiveInfinity;
        for (var i = start; i < n; i++)
        {
            var h = (double)bars[i].HighMid;
            var l = (double)bars[i].LowMid;
            if (h > high) high = h;
            if (l < low) low = l;
        }
        var close = (double)bars[n - 1].CloseMid;
        var range = high - low;
        if (!double.IsFinite(range) || range <= 1e-8d * Math.Max(1.0d, Math.Abs(close)))
            return 0d;
        var pos = (2.0d * close - high - low) / range;
        return double.IsFinite(pos) ? Math.Clamp(pos, -1.0d, 1.0d) : 0d;
    }
}
