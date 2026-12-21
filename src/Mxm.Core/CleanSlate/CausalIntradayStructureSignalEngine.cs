// MXM Track C EXP-C2 — Native Causal Intraday Structure Signal Engine (M5/H1, Horizons H2/H4/H8).
//
// Design contract (strictly faithful to exp-c2-native-intraday-and-universe-design-2026-12-21.md):
//  * Pure C# .NET 10 computation: ZERO external dependencies, ZERO LocalStorage, ZERO file I/O,
//    ZERO DateTime.UtcNow, ZERO Random, ZERO hardcoded symbols/dates/capital (300m never appears here).
//  * Strictly causal (zero look-ahead bit-exact, AUTO-01 stateless reconstructible):
//      - M5 snapshot & H1 features at decisionTimeUtcMs use ONLY closed bars with CloseTimeUtcMs <= decisionTimeUtcMs.
//      - Pending labels opened at t0 for horizon H in {2, 4, 8}h mature ONLY when CloseTimeUtcMs >= t0 + H*3600000
//        and CloseTimeUtcMs <= decisionTimeUtcMs; future bars (CloseTimeUtcMs > decisionTimeUtcMs) are rejected fail-closed.
//      - ZERO dependency on executableSymbols, equity, or open positions -> bit-exact parity between continuous Decide
//        and AUTO-01 ReconstructFromHistory on mixed universes (Executable subset of Informational).
//  * 6 orthogonal intraday features (causally z-scored per symbol via EWMA, winsorized to [-3, +3]):
//      f1 = IntradayRangeBreakout_H4     : (Close - MidChannel_4h) / max(ATR_4h, eps) on strictly prior [t-48..t-1] M5 bars
//      f2 = MicroPullbackInTrend_M5      : sign(ret_H4) * (EMA_12(M5) - Close) / max(ATR_1h(M5), eps)
//      f3 = KaufmanEfficiencyRatio_H4    : |Close_t - Close_{t-48}| / max(sum |dClose_M5|, eps) in [0, 1]
//      f4 = CloseLocationInBar_H1        : ((Close - Low) - (High - Close)) / max(High - Low, eps) in [-1, +1]
//      f5 = VolCompressionRatio_M5_H4    : log(max(ATR_1h(M5), eps) / max(ATR_24h(H1), eps))
//      f6 = CostToVolatilityEdgeRoom     : -TrueContractCostBps / max(ATR_H_bps, eps)
//  * Prior-Anchored Cholesky Information-Form RLS (PR-A1):
//      H_t = lambda * H_{t-1} + (1 - lambda) * lambda0 * I + omega * x_t x_t^T (SPD forever, 0 Cholesky collapses)
//      g_t = lambda * g_{t-1} + omega * x_t * y_huber
//      Pooled per PepperstoneAssetClass (symbol-name invariant), Newey-West overlap correction omega = 1/(H*stepsPerHour).
//  * Bidirectional Long/Short prediction (NO asymmetric auto-silencing):
//      mu_hat_bps = (w_hat^T x_t) * sigma_H_bps, Direction = sign(mu_hat_bps), ExpectedGrossBps = |mu_hat_bps|.
//  * Strict unit-economics gating (XIX-A compatible):
//      ATR_H_bps / max(TrueContractCostBps, 1.0) >= 6.0
//      EdgeLcbBps = |mu_hat_bps| - z_lcb * SE_bps - TrueContractCostBps > 0  (z_lcb = 0.50)
//      ScoreLowerBound = EdgeLcbBps / max(TrueContractCostBps, 1.0)
//  * 4 ablation arms:
//      Arm 0: Control CompactAlpha (bit-for-bit unchanged)
//      Arm 1: IntradayBreakout (ER_4h >= 0.30, H in {2, 4, 8})
//      Arm 2: IntradayRegimeSwitch (Trend head for ER_4h >= 0.30, Range/MR head for ER_4h <= 0.20)
//      Arm 3: IntradayFullM5Cadence (Arm 2 + M15/M30 sub-hour cadence + f5 compression filter + ATR/Cost >= 6x)
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Mxm.Core.CleanSlate;

public enum IntradayStructureArm
{
    Arm0ControlCompactAlpha = 0,
    Arm1IntradayBreakout = 1,
    Arm2IntradayRegimeSwitch = 2,
    Arm3IntradayFullM5Cadence = 3,
    Arm4C3TrendM30 = 4,
    Arm5C3TrendM15 = 5,
    Arm6C3TrendM15Cooldown = 6,
}

/// <summary>
/// Strictly causal M5 intraday structure snapshot computed solely from closed M5 bars with CloseTimeUtcMs &lt;= DecisionTimeUtcMs.
/// Carried optionally on CausalRlsH1Bar, CleanSlateReplayBar and CloudBarInput for Core-Replay-Cloud parity.
/// </summary>
public readonly record struct CausalIntradayM5Snapshot(
    long DecisionTimeUtcMs,
    double IntradayRangeBreakoutH4,
    double MicroPullbackInTrendM5,
    double KaufmanEfficiencyRatioH4,
    double Atr1hRelativeM5,
    double CloseLocationLast1hM5,
    int ClosedM5BarsUsed)
{
    public bool IsValid =>
        ClosedM5BarsUsed >= CausalIntradayStructureSignalEngine.MinClosedM5BarsForSnapshot &&
        double.IsFinite(IntradayRangeBreakoutH4) &&
        double.IsFinite(MicroPullbackInTrendM5) &&
        double.IsFinite(KaufmanEfficiencyRatioH4) &&
        KaufmanEfficiencyRatioH4 >= 0d && KaufmanEfficiencyRatioH4 <= 1d &&
        double.IsFinite(Atr1hRelativeM5) && Atr1hRelativeM5 > 0d &&
        double.IsFinite(CloseLocationLast1hM5) &&
        CloseLocationLast1hM5 >= -1.000001d && CloseLocationLast1hM5 <= 1.000001d;
}

public sealed record CausalIntradayStructureConfig
{
    public IntradayStructureArm Arm { get; init; } = IntradayStructureArm.Arm0ControlCompactAlpha;
    public CausalCompactAlphaConfig ControlConfig { get; init; } = new();
    public int[] HorizonsHours { get; init; } = new[] { 2, 4, 8 };

    // Prior-Anchored Cholesky Information-Form RLS (PR-A1, pooled per PepperstoneAssetClass)
    public double PriorAnchorLambda0 { get; init; } = 15.0d;
    public double EffectiveTauCycles { get; init; } = 400.0d;
    public double FeatureEwmaAlpha { get; init; } = 1.0d / 96.0d;
    public double FeatureWinsorClip { get; init; } = 3.0d;
    public double TargetClipZ { get; init; } = 4.0d;
    public double HuberSigmaMultiple { get; init; } = 3.0d;
    public double MinEffectiveObsForLive { get; init; } = 20.0d;

    // Causal regime thresholds on KaufmanEfficiencyRatio_H4 (ER_4h in [0, 1])
    public double TrendEfficiencyThreshold { get; init; } = 0.30d;
    public double RangeEfficiencyThreshold { get; init; } = 0.20d;

    // Arm 3 compression filter (f5 = log(ATR_1h(M5) / ATR_24h(H1)) <= threshold) and sub-hour cadence
    public double Arm3MaxVolCompressionLogRatio { get; init; } = 0.50d;
    public int SubHourCadenceMinutes { get; init; } = 15; // 15 (M15) or 30 (M30)

    // EXP-C3 causal per-symbol anti-reentry cooldown (0 = disabled; 120 min for IntradayC3TrendM15Cooldown).
    // Reconstructed 100% deterministically from closed market bar history (AUTO-01 stateless parity).
    public int SymbolCooldownMinutes { get; init; } = 0;

    // Strict unit-economics gating (EXP-C2 design Section 3.2)
    public double MinAtrToCostRatio { get; init; } = 6.0d;
    public double LcbZ { get; init; } = 0.50d;

    // Causal stop sizing
    public double StopVolatilityMultiple { get; init; } = 2.0d;
    public double MinStopFraction { get; init; } = 0.0015d;
    public double MaxStopFraction { get; init; } = 0.0500d;

    // Causal history & label windows
    public int MinH1BarsForAtr24h { get; init; } = 24;
    public int MaxH1HistoryBarsPerSymbol { get; init; } = 96;
    public int MaxPendingLabelsPerSymbol { get; init; } = 512;
    public bool SelectBestHorizonPerSymbol { get; init; } = true;

    public IReadOnlyList<int> EffectiveHorizonsHours =>
        Arm == IntradayStructureArm.Arm0ControlCompactAlpha ? ControlConfig.HorizonsHours : HorizonsHours;

    public bool UsesSubHourCadence =>
        Arm is IntradayStructureArm.Arm3IntradayFullM5Cadence
            or IntradayStructureArm.Arm4C3TrendM30
            or IntradayStructureArm.Arm5C3TrendM15
            or IntradayStructureArm.Arm6C3TrendM15Cooldown;

    public bool IsC3TrendOnlyArm =>
        Arm is IntradayStructureArm.Arm4C3TrendM30
            or IntradayStructureArm.Arm5C3TrendM15
            or IntradayStructureArm.Arm6C3TrendM15Cooldown;

    public static CausalIntradayStructureConfig ForSignalEngineMode(
        SignalEngineMode mode,
        CausalCompactAlphaConfig? controlConfig = null) => mode switch
    {
        SignalEngineMode.CompactAlpha => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm0ControlCompactAlpha,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.IntradayArm1Breakout => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm1IntradayBreakout,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.IntradayArm2RegimeSwitch => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm2IntradayRegimeSwitch,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.IntradayArm3FullM5Cadence => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm3IntradayFullM5Cadence,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.IntradayC3TrendM30 => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm4C3TrendM30,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
            HorizonsHours = new[] { 4, 8 },
            SubHourCadenceMinutes = 30,
            MinAtrToCostRatio = 8.0d,
            TrendEfficiencyThreshold = 0.25d,
            RangeEfficiencyThreshold = 0.0d,
            SymbolCooldownMinutes = 0,
        },
        SignalEngineMode.IntradayC3TrendM15 => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm5C3TrendM15,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
            HorizonsHours = new[] { 4, 8 },
            SubHourCadenceMinutes = 15,
            MinAtrToCostRatio = 8.0d,
            TrendEfficiencyThreshold = 0.25d,
            RangeEfficiencyThreshold = 0.0d,
            SymbolCooldownMinutes = 0,
        },
        SignalEngineMode.IntradayC3TrendM15Cooldown => new CausalIntradayStructureConfig
        {
            Arm = IntradayStructureArm.Arm6C3TrendM15Cooldown,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
            HorizonsHours = new[] { 4, 8 },
            SubHourCadenceMinutes = 15,
            MinAtrToCostRatio = 8.0d,
            TrendEfficiencyThreshold = 0.25d,
            RangeEfficiencyThreshold = 0.0d,
            SymbolCooldownMinutes = 120,
        },
        _ => throw new ArgumentException("SignalEngineMode is not an IntradayStructure/CompactAlpha arm.", nameof(mode)),
    };
}

public sealed record CausalIntradayStructureTelemetrySnapshot(
    IntradayStructureArm Arm,
    int SymbolsTracked,
    long TotalRlsUpdates,
    long CholeskyRejects,
    double MinCholeskyDiagonalObserved,
    long IgnoredFutureUpdates,
    long InvalidInputRejects,
    long MissingM5SnapshotRejects,
    long WarmupRejects,
    long RegimeRejects,
    long CompressionRejects,
    long AtrToCostRejects,
    long LcbRejects,
    long EmittedCandidates,
    long EmittedLongCandidates,
    long EmittedShortCandidates,
    long EmittedTrendRegimeCandidates,
    long EmittedRangeRegimeCandidates,
    IReadOnlyDictionary<string, double> EffectiveObsByHead,
    IReadOnlyDictionary<string, long> EmittedByClass,
    long CooldownSuppressedCount = 0);

public sealed class CausalIntradayStructureSignalEngine
{
    public const string FamilyArm1Breakout = "INTRADAY_ARM1_BREAKOUT";
    public const string FamilyArm2RegimeSwitch = "INTRADAY_ARM2_REGIME_SWITCH";
    public const string FamilyArm3FullM5Cadence = "INTRADAY_ARM3_FULL_M5_CADENCE";
    public const string FamilyC3TrendM30 = "INTRADAY_C3_TREND_M30";
    public const string FamilyC3TrendM15 = "INTRADAY_C3_TREND_M15";
    public const string FamilyC3TrendM15Cooldown = "INTRADAY_C3_TREND_M15_COOLDOWN";
    public const int FeatureDimension = 6;
    public const int M5BarsPerHour = 12;
    public const int M5BarsPer4Hours = 48;
    public const int MinClosedM5BarsForSnapshot = M5BarsPer4Hours + 1; // 49 bars: [t-48..t-1] strictly prior + current bar t
    private const long HourMs = 3_600_000L;
    private const double PriceEps = 1e-12d;
    private const double RatioEps = 1e-9d;
    private const int RegimeTrend = 1;
    private const int RegimeRange = 2;

    private readonly CausalIntradayStructureConfig _config;
    private readonly CausalCompactAlphaSignalEngine? _controlEngine;
    private readonly int[] _horizons;
    private readonly double _stepsPerHour;
    private readonly string _familyId;
    private readonly string _timeframeLabel;

    private readonly Dictionary<string, SymbolState> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<(PepperstoneAssetClass AssetClass, int Horizon, int Regime), PriorAnchoredCholeskyRlsHead> _heads = new();
    private readonly Dictionary<string, long> _emittedByClass = new(StringComparer.Ordinal);

    private long _lastDecisionTimeUtcMs = long.MinValue;
    private long _totalRlsUpdates;
    private long _choleskyRejects;
    private double _minCholeskyDiagonalObserved = double.PositiveInfinity;
    private long _ignoredFutureUpdates;
    private long _invalidInputRejects;
    private long _missingM5SnapshotRejects;
    private long _warmupRejects;
    private long _regimeRejects;
    private long _compressionRejects;
    private long _atrToCostRejects;
    private long _lcbRejects;
    private long _cooldownSuppressedCount;
    private long _emittedCandidates;
    private long _emittedLongCandidates;
    private long _emittedShortCandidates;
    private long _emittedTrendRegimeCandidates;
    private long _emittedRangeRegimeCandidates;

    public CausalIntradayStructureSignalEngine(CausalIntradayStructureConfig? config = null)
    {
        _config = config ?? new CausalIntradayStructureConfig();
        ValidateConfig(_config);

        if (_config.Arm == IntradayStructureArm.Arm0ControlCompactAlpha)
        {
            _controlEngine = new CausalCompactAlphaSignalEngine(_config.ControlConfig);
            _horizons = _controlEngine.HorizonsHours.ToArray();
            _stepsPerHour = 1.0d;
            _familyId = CausalCompactAlphaSignalEngine.FamilyCompactAlpha;
            _timeframeLabel = CausalCompactAlphaSignalEngine.TimeframeH1;
        }
        else
        {
            _horizons = _config.HorizonsHours.Distinct().OrderBy(h => h).ToArray();
            _stepsPerHour = _config.UsesSubHourCadence
                ? 60.0d / _config.SubHourCadenceMinutes
                : 1.0d;
            _familyId = _config.Arm switch
            {
                IntradayStructureArm.Arm1IntradayBreakout => FamilyArm1Breakout,
                IntradayStructureArm.Arm2IntradayRegimeSwitch => FamilyArm2RegimeSwitch,
                IntradayStructureArm.Arm3IntradayFullM5Cadence => FamilyArm3FullM5Cadence,
                IntradayStructureArm.Arm4C3TrendM30 => FamilyC3TrendM30,
                IntradayStructureArm.Arm5C3TrendM15 => FamilyC3TrendM15,
                IntradayStructureArm.Arm6C3TrendM15Cooldown => FamilyC3TrendM15Cooldown,
                _ => throw new ArgumentOutOfRangeException(nameof(config), "Unsupported IntradayStructureArm."),
            };
            _timeframeLabel = _config.UsesSubHourCadence
                ? (_config.SubHourCadenceMinutes == 30 ? "M30" : "M15")
                : "H1";
        }
    }

    public IntradayStructureArm Arm => _config.Arm;
    public IReadOnlyList<int> HorizonsHours => _horizons;
    public decimal WorstStopFraction => _controlEngine is not null
        ? (decimal)_config.ControlConfig.MaxStopFraction
        : (decimal)_config.MaxStopFraction;

    /// <summary>
    /// Computes the strictly causal M5 intraday structure snapshot at decisionTimeUtcMs from closed M5 bars.
    /// Returns null fail-closed when insufficient valid closed M5 bars (&lt; 49) exist or any OHLC is invalid/non-finite.
    /// Any bar with CloseTimeUtcMs &gt; decisionTimeUtcMs is strictly ignored (zero look-ahead).
    /// </summary>
    public static CausalIntradayM5Snapshot? ComputeCausalM5Snapshot(
        IReadOnlyList<CausalOhlcvBar>? closedM5Bars,
        long decisionTimeUtcMs)
    {
        if (closedM5Bars is null || closedM5Bars.Count < MinClosedM5BarsForSnapshot)
            return null;

        // Locate the last bar with CloseTimeUtcMs <= decisionTimeUtcMs (binary search on ordered closed bars, fallback scan).
        int endIdx = -1;
        for (int i = closedM5Bars.Count - 1; i >= 0; i--)
        {
            if (closedM5Bars[i].CloseTimeUtcMs <= decisionTimeUtcMs)
            {
                endIdx = i;
                break;
            }
        }
        if (endIdx < MinClosedM5BarsForSnapshot - 1)
            return null;

        int startIdx = endIdx - M5BarsPer4Hours; // 49 bars: [startIdx .. endIdx]
        // Validate all 49 bars fail-closed (monotonic, strictly <= decisionTimeUtcMs, positive finite OHLC).
        long prevCloseMs = long.MinValue;
        for (int i = startIdx; i <= endIdx; i++)
        {
            var b = closedM5Bars[i];
            if (b.CloseTimeUtcMs > decisionTimeUtcMs || b.CloseTimeUtcMs <= prevCloseMs || b.OpenTimeUtcMs >= b.CloseTimeUtcMs)
                return null;
            prevCloseMs = b.CloseTimeUtcMs;
            double o = (double)b.Open, h = (double)b.High, l = (double)b.Low, c = (double)b.Close;
            if (!double.IsFinite(o) || !double.IsFinite(h) || !double.IsFinite(l) || !double.IsFinite(c))
                return null;
            if (o <= 0d || h <= 0d || l <= 0d || c <= 0d || h < l)
                return null;
        }

        double closeT = (double)closedM5Bars[endIdx].Close;
        double close4hAgo = (double)closedM5Bars[startIdx].Close;

        // 1) Strictly prior 4h channel [startIdx .. endIdx - 1] (48 closed M5 bars, excluding current bar endIdx)
        double maxHigh4h = double.NegativeInfinity;
        double minLow4h = double.PositiveInfinity;
        double sumTr4h = 0d;
        for (int i = startIdx; i < endIdx; i++)
        {
            var b = closedM5Bars[i];
            double h = (double)b.High;
            double l = (double)b.Low;
            if (h > maxHigh4h) maxHigh4h = h;
            if (l < minLow4h) minLow4h = l;

            double tr = h - l;
            if (i > startIdx)
            {
                double prevC = (double)closedM5Bars[i - 1].Close;
                tr = Math.Max(tr, Math.Max(Math.Abs(h - prevC), Math.Abs(l - prevC)));
            }
            sumTr4h += tr;
        }
        double midChannel4h = 0.5d * (maxHigh4h + minLow4h);
        double meanTr4h = sumTr4h / M5BarsPer4Hours;
        double atr4h = meanTr4h * Math.Sqrt(M5BarsPer4Hours);
        if (!double.IsFinite(atr4h) || atr4h <= PriceEps)
            atr4h = Math.Max(maxHigh4h - minLow4h, closeT * 1e-6d);

        // 2) Last 1h (12 closed M5 bars: [endIdx - 11 .. endIdx]) ATR_1h(M5) and CloseLocationLast1hM5
        int h1Start = endIdx - (M5BarsPerHour - 1);
        double sumTr1h = 0d;
        double high1h = double.NegativeInfinity;
        double low1h = double.PositiveInfinity;
        for (int i = h1Start; i <= endIdx; i++)
        {
            var b = closedM5Bars[i];
            double h = (double)b.High;
            double l = (double)b.Low;
            if (h > high1h) high1h = h;
            if (l < low1h) low1h = l;
            double prevC = (double)closedM5Bars[i - 1].Close;
            double tr = Math.Max(h - l, Math.Max(Math.Abs(h - prevC), Math.Abs(l - prevC)));
            sumTr1h += tr;
        }
        double atr1h = (sumTr1h / M5BarsPerHour) * Math.Sqrt(M5BarsPerHour);
        if (!double.IsFinite(atr1h) || atr1h <= PriceEps)
            return null;
        double atr1hRel = atr1h / closeT;
        if (!double.IsFinite(atr1hRel) || atr1hRel <= RatioEps)
            return null;

        double range1h = high1h - low1h;
        double clv1h = range1h > PriceEps
            ? Math.Clamp(((closeT - low1h) - (high1h - closeT)) / range1h, -1.0d, 1.0d)
            : 0.0d;

        // 3) EMA_12(M5) across [startIdx .. endIdx] and Kaufman Efficiency Ratio H4
        const double emaAlpha = 2.0d / 13.0d;
        double ema12 = close4hAgo;
        double pathSum4h = 0d;
        for (int i = startIdx + 1; i <= endIdx; i++)
        {
            double c = (double)closedM5Bars[i].Close;
            double prevC = (double)closedM5Bars[i - 1].Close;
            ema12 = emaAlpha * c + (1.0d - emaAlpha) * ema12;
            pathSum4h += Math.Abs(c - prevC);
        }

        double retH4 = Math.Log(closeT / close4hAgo);
        int trendSignH4 = retH4 > 1e-12d ? 1 : (retH4 < -1e-12d ? -1 : 0);

        double f1Breakout = (closeT - midChannel4h) / Math.Max(atr4h, PriceEps);
        double f2Pullback = trendSignH4 * ((ema12 - closeT) / Math.Max(atr1h, PriceEps));
        double f3Er4h = pathSum4h > PriceEps
            ? Math.Clamp(Math.Abs(closeT - close4hAgo) / pathSum4h, 0.0d, 1.0d)
            : 0.0d;

        if (!double.IsFinite(f1Breakout) || !double.IsFinite(f2Pullback) || !double.IsFinite(f3Er4h) || !double.IsFinite(clv1h))
            return null;

        return new CausalIntradayM5Snapshot(
            DecisionTimeUtcMs: decisionTimeUtcMs,
            IntradayRangeBreakoutH4: f1Breakout,
            MicroPullbackInTrendM5: f2Pullback,
            KaufmanEfficiencyRatioH4: f3Er4h,
            Atr1hRelativeM5: atr1hRel,
            CloseLocationLast1hM5: clv1h,
            ClosedM5BarsUsed: MinClosedM5BarsForSnapshot);
    }

    public IReadOnlyList<CausalRlsSignalCandidate> OnTimestampClosed(
        long decisionTimeUtcMs,
        IReadOnlyList<CausalRlsH1Bar> closedBars)
    {
        ArgumentNullException.ThrowIfNull(closedBars);

        if (_controlEngine is not null)
            return _controlEngine.OnTimestampClosed(decisionTimeUtcMs, closedBars);

        if (decisionTimeUtcMs <= _lastDecisionTimeUtcMs)
            throw new ArgumentException("Decision timestamps must be strictly increasing.", nameof(decisionTimeUtcMs));
        _lastDecisionTimeUtcMs = decisionTimeUtcMs;

        // Deterministic symbol order (ordinal) guarantees bit-exact reproducibility regardless of caller order.
        var ordered = new List<CausalRlsH1Bar>(closedBars.Count);
        for (int i = 0; i < closedBars.Count; i++)
            ordered.Add(closedBars[i]);
        ordered.Sort(static (a, b) => string.CompareOrdinal(a.Symbol, b.Symbol));

        var validBars = new List<(CausalRlsH1Bar Bar, SymbolState State)>(ordered.Count);

        // Pass 1: Validate inputs fail-closed, update causal symbol history, mature due pending labels.
        for (int i = 0; i < ordered.Count; i++)
        {
            var bar = ordered[i];
            if (bar.CloseTimeUtcMs > decisionTimeUtcMs)
            {
                _ignoredFutureUpdates++;
                continue;
            }
            if (!IsValidBar(bar))
            {
                _invalidInputRejects++;
                continue;
            }

            if (!_symbols.TryGetValue(bar.Symbol, out var st))
            {
                st = new SymbolState(
                    bar.Symbol,
                    PepperstoneSymbolTaxonomy.Classify(bar.Symbol).AssetClass,
                    _config.MaxH1HistoryBarsPerSymbol,
                    _config.MaxPendingLabelsPerSymbol);
                _symbols[bar.Symbol] = st;
            }

            // Mature pending labels strictly before updating features/decisions at decisionTimeUtcMs.
            MaturePendingLabels(st, bar, decisionTimeUtcMs);

            // Update hourly ATR_24h / sigma1h history strictly on hourly boundaries (immune to M15/M30 cadence distortion).
            st.AppendBar(bar);
            validBars.Add((bar, st));
        }

        // Pass 2: Extract 6 orthogonal intraday features, apply causal regime/cost/LCB gating, emit bidirectional signals,
        // and enqueue new pending labels for future causal maturation.
        var emitted = new List<CausalRlsSignalCandidate>();

        for (int i = 0; i < validBars.Count; i++)
        {
            var (bar, st) = validBars[i];
            if (!bar.IntradayM5Snapshot.HasValue || !bar.IntradayM5Snapshot.Value.IsValid ||
                bar.IntradayM5Snapshot.Value.DecisionTimeUtcMs > decisionTimeUtcMs)
            {
                _missingM5SnapshotRejects++;
                continue;
            }

            if (!st.TryComputeAtr24hAndSigma1h(_config.MinH1BarsForAtr24h, out double atr24hRel, out double sigma1hRel))
            {
                _warmupRejects++;
                continue;
            }

            var snap = bar.IntradayM5Snapshot.Value;
            double er4h = snap.KaufmanEfficiencyRatioH4;
            int activeRegime = ResolveRegime(er4h);
            if (activeRegime == 0)
            {
                _regimeRejects++;
                continue;
            }

            // f4 = CloseLocationInBar_H1: use closed H1 bar range when full H1 bar, else closed last-1h M5 range.
            double barRange = (double)(bar.HighMid - bar.LowMid);
            bool isFullH1Bar = (bar.CloseTimeUtcMs - bar.OpenTimeUtcMs) >= HourMs;
            double f4Clv = isFullH1Bar && barRange > PriceEps
                ? Math.Clamp((((double)bar.CloseMid - (double)bar.LowMid) - ((double)bar.HighMid - (double)bar.CloseMid)) / barRange, -1.0d, 1.0d)
                : Math.Clamp(snap.CloseLocationLast1hM5, -1.0d, 1.0d);

            // f5 = VolCompressionRatio_M5_H4 = log(ATR_1h(M5) / ATR_24h(H1))
            double f5VolComp = Math.Log(Math.Max(snap.Atr1hRelativeM5, RatioEps) / Math.Max(atr24hRel, RatioEps));
            if (!double.IsFinite(f5VolComp))
            {
                _invalidInputRejects++;
                continue;
            }

            // Arm 3 compression filter: skip exhausted volatility spikes
            if (_config.Arm == IntradayStructureArm.Arm3IntradayFullM5Cadence &&
                f5VolComp > _config.Arm3MaxVolCompressionLogRatio)
            {
                _compressionRejects++;
                continue;
            }

            double atr1hBps = snap.Atr1hRelativeM5 * 10_000.0d;
            double sigma1hBps = Math.Max(sigma1hRel * 10_000.0d, atr1hBps * 0.25d);
            if (!double.IsFinite(atr1hBps) || atr1hBps <= 1e-6d || !double.IsFinite(sigma1hBps) || sigma1hBps <= 1e-6d)
            {
                _invalidInputRejects++;
                continue;
            }

            // Base raw features f1..f5 (horizon-independent) + reference f6 at H=4 for causal EWMA z-scoring
            double refAtr4hBps = atr1hBps * 2.0d; // sqrt(4)
            double baseCostBps = Math.Max(0d, bar.RoundTripCostBps);
            double refF6 = -baseCostBps / Math.Max(refAtr4hBps, 1.0d);

            // Standardize strictly BEFORE updating EWMA stats (zero same-bar leakage for all 6 features)
            double[] rawBase =
            {
                snap.IntradayRangeBreakoutH4,
                snap.MicroPullbackInTrendM5,
                er4h,
                f4Clv,
                f5VolComp,
                refF6,
            };
            double[] zBase = st.StandardizeSnapshot(rawBase, _config.FeatureWinsorClip);
            double[] z6ByHorizon = new double[_horizons.Length];
            for (int hIdx = 0; hIdx < _horizons.Length; hIdx++)
            {
                double atrHBpsPre = atr1hBps * Math.Sqrt(_horizons[hIdx]);
                double f6RawH = -baseCostBps / Math.Max(atrHBpsPre, 1.0d);
                z6ByHorizon[hIdx] = st.StandardizeSingleFeature(5, f6RawH, _config.FeatureWinsorClip);
            }
            st.UpdateEwma(rawBase, _config.FeatureEwmaAlpha);

            CausalRlsSignalCandidate? bestCandidateForSymbol = null;
            bool inCooldownAtDecision = IsInSymbolCooldown(st, decisionTimeUtcMs);
            bool emittedAnyForSymbol = false;

            for (int hIdx = 0; hIdx < _horizons.Length; hIdx++)
            {
                int h = _horizons[hIdx];
                double sqrtH = Math.Sqrt(h);
                double atrHBps = atr1hBps * sqrtH;
                double sigmaHBps = sigma1hBps * sqrtH;
                double z6H = z6ByHorizon[hIdx];
                double[] x = { zBase[0], zBase[1], zBase[2], zBase[3], zBase[4], z6H };

                // Enqueue pending label BEFORE gating so the Cholesky RLS learns across all valid regime states
                // (never selection-biased toward only previously admitted bars, and 100% independent of executableSymbols).
                st.EnqueuePendingLabel(new PendingLabel(
                    OpenTimeUtcMs: bar.CloseTimeUtcMs,
                    MatureAtUtcMs: bar.CloseTimeUtcMs + h * HourMs,
                    HorizonHours: h,
                    Regime: activeRegime,
                    EntryMid: (double)bar.CloseMid,
                    SigmaHBps: sigmaHBps,
                    Features: x));

                var head = GetOrCreateHead(st.AssetClass, h, activeRegime);
                if (head.EffectiveObs < _config.MinEffectiveObsForLive)
                {
                    _warmupRejects++;
                    continue;
                }

                // Bidirectional prediction: mu_hat_bps can be > 0 (Long) OR < 0 (Short)
                double muZ = head.PredictMean(x);
                if (!double.IsFinite(muZ))
                {
                    _invalidInputRejects++;
                    continue;
                }
                double muHatBps = muZ * sigmaHBps;
                int direction = muHatBps > 1e-12d ? 1 : (muHatBps < -1e-12d ? -1 : 0);
                if (direction == 0)
                {
                    _lcbRejects++;
                    continue;
                }

                double expectedGrossBps = Math.Abs(muHatBps);
                double seBps = head.PredictStdError(x) * sigmaHBps;
                if (!double.IsFinite(expectedGrossBps) || !double.IsFinite(seBps) || seBps < 0d)
                {
                    _invalidInputRejects++;
                    continue;
                }

                double adverseSwapBps = bar.Financing.HasValue
                    ? CausalFinancingCostEstimator.EstimateAdverseSwapBps(direction, h, decisionTimeUtcMs, bar.Financing.Value)
                    : 0d;
                if (!double.IsFinite(adverseSwapBps) || adverseSwapBps < 0d)
                    adverseSwapBps = 0d;
                double trueCostBps = baseCostBps + adverseSwapBps;

                // Strict unit-economics gate 1: ATR_H / max(TrueCost, 1.0) >= 6.0
                if (atrHBps / Math.Max(trueCostBps, 1.0d) < _config.MinAtrToCostRatio)
                {
                    _atrToCostRejects++;
                    continue;
                }

                // Strict unit-economics gate 2: EdgeLcbBps = |mu_hat| - z_lcb * SE - TrueCost > 0
                double edgeLcbBps = expectedGrossBps - _config.LcbZ * seBps - trueCostBps;
                if (!double.IsFinite(edgeLcbBps) || edgeLcbBps <= 0d)
                {
                    _lcbRejects++;
                    continue;
                }

                double scoreLowerBound = edgeLcbBps / Math.Max(trueCostBps, 1.0d);
                double sigmaHFrac = sigmaHBps / 10_000.0d;
                double stopFrac = Math.Clamp(
                    _config.StopVolatilityMultiple * sigmaHFrac,
                    _config.MinStopFraction,
                    _config.MaxStopFraction);

                var candidate = new CausalRlsSignalCandidate(
                    Symbol: bar.Symbol,
                    FamilyId: _familyId,
                    Timeframe: _timeframeLabel,
                    HorizonHours: h,
                    Direction: direction,
                    PredictedGrossEdgeBps: expectedGrossBps,
                    StandardErrorBps: seBps,
                    EdgeLcbBps: edgeLcbBps,
                    EstimatedTrueCostBps: trueCostBps,
                    StopDistanceFraction: stopFrac,
                    SigmaHorizon: sigmaHFrac,
                    ScoreLowerBound: scoreLowerBound,
                    PooledEffectiveObs: head.EffectiveObs,
                    ResidualEffectiveObs: 0d,
                    FeatureSnapshot: (double[])x.Clone());

                if (_config.SelectBestHorizonPerSymbol)
                {
                    if (bestCandidateForSymbol is null ||
                        candidate.ScoreLowerBound > bestCandidateForSymbol.ScoreLowerBound ||
                        (candidate.ScoreLowerBound == bestCandidateForSymbol.ScoreLowerBound && candidate.HorizonHours < bestCandidateForSymbol.HorizonHours))
                    {
                        bestCandidateForSymbol = candidate;
                    }
                }
                else
                {
                    if (inCooldownAtDecision)
                    {
                        _cooldownSuppressedCount++;
                    }
                    else
                    {
                        emittedAnyForSymbol = true;
                        RecordEmittedCandidate(st.AssetClass, activeRegime, candidate);
                        emitted.Add(candidate);
                    }
                }
            }

            if (_config.SelectBestHorizonPerSymbol && bestCandidateForSymbol is not null)
            {
                if (inCooldownAtDecision)
                {
                    _cooldownSuppressedCount++;
                }
                else
                {
                    emittedAnyForSymbol = true;
                    RecordEmittedCandidate(st.AssetClass, activeRegime, bestCandidateForSymbol);
                    emitted.Add(bestCandidateForSymbol);
                }
            }

            if (emittedAnyForSymbol)
                st.LastEmittedSignalTimeUtcMs = decisionTimeUtcMs;
        }

        return emitted;
    }

    public CausalCompactAlphaTelemetrySnapshot GetCompactCompatibleTelemetrySnapshot()
    {
        if (_controlEngine is not null)
            return _controlEngine.GetTelemetrySnapshot();

        var emptyByHorizon = new Dictionary<int, double>();
        var effByClassHorizon = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var kv in _heads.OrderBy(k => k.Key.AssetClass.ToString(), StringComparer.Ordinal)
                                 .ThenBy(k => k.Key.Horizon)
                                 .ThenBy(k => k.Key.Regime))
        {
            var key = FormattableString.Invariant($"{kv.Key.AssetClass}:H{kv.Key.Horizon}:R{kv.Key.Regime}");
            effByClassHorizon[key] = kv.Value.EffectiveObs;
        }
        return new CausalCompactAlphaTelemetrySnapshot(
            HorizonsTracked: _horizons.Length,
            SymbolsTracked: _symbols.Count,
            TotalMaturedUpdates: _totalRlsUpdates,
            IgnoredFutureUpdates: _ignoredFutureUpdates,
            TotalEvaluations: _emittedCandidates + _warmupRejects + _regimeRejects + _compressionRejects + _atrToCostRejects + _lcbRejects + _cooldownSuppressedCount,
            WarmupRejects: _warmupRejects,
            FrictionToVolRejects: _atrToCostRejects,
            LcbRejects: _lcbRejects,
            EmittedCandidates: _emittedCandidates,
            InvalidInputRejects: _invalidInputRejects + _missingM5SnapshotRejects,
            SlopeBetaByHorizon: emptyByHorizon,
            StandardErrorByHorizon: emptyByHorizon,
            EffectiveObsByHorizon: emptyByHorizon,
            SlopeBetaByClassHorizon: new Dictionary<string, double>(StringComparer.Ordinal),
            StandardErrorByClassHorizon: new Dictionary<string, double>(StringComparer.Ordinal),
            EffectiveObsByClassHorizon: effByClassHorizon,
            EmittedTrendCandidates: _emittedTrendRegimeCandidates,
            EmittedContrarianCandidates: _emittedRangeRegimeCandidates,
            EmittedByClass: new Dictionary<string, long>(_emittedByClass, StringComparer.Ordinal));
    }

    public CausalIntradayStructureTelemetrySnapshot GetIntradayTelemetrySnapshot()
    {
        var effByHead = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var kv in _heads.OrderBy(k => k.Key.AssetClass.ToString(), StringComparer.Ordinal)
                                 .ThenBy(k => k.Key.Horizon)
                                 .ThenBy(k => k.Key.Regime))
        {
            var regName = kv.Key.Regime == RegimeTrend ? "TREND" : "RANGE";
            var key = string.Create(CultureInfo.InvariantCulture, $"{kv.Key.AssetClass}:H{kv.Key.Horizon}:{regName}");
            effByHead[key] = kv.Value.EffectiveObs;
        }

        return new CausalIntradayStructureTelemetrySnapshot(
            Arm: _config.Arm,
            SymbolsTracked: _symbols.Count,
            TotalRlsUpdates: _totalRlsUpdates,
            CholeskyRejects: _choleskyRejects,
            MinCholeskyDiagonalObserved: double.IsFinite(_minCholeskyDiagonalObserved) ? _minCholeskyDiagonalObserved : 0d,
            IgnoredFutureUpdates: _ignoredFutureUpdates,
            InvalidInputRejects: _invalidInputRejects,
            MissingM5SnapshotRejects: _missingM5SnapshotRejects,
            WarmupRejects: _warmupRejects,
            RegimeRejects: _regimeRejects,
            CompressionRejects: _compressionRejects,
            AtrToCostRejects: _atrToCostRejects,
            LcbRejects: _lcbRejects,
            EmittedCandidates: _emittedCandidates,
            EmittedLongCandidates: _emittedLongCandidates,
            EmittedShortCandidates: _emittedShortCandidates,
            EmittedTrendRegimeCandidates: _emittedTrendRegimeCandidates,
            EmittedRangeRegimeCandidates: _emittedRangeRegimeCandidates,
            EffectiveObsByHead: effByHead,
            EmittedByClass: new Dictionary<string, long>(_emittedByClass, StringComparer.Ordinal),
            CooldownSuppressedCount: _cooldownSuppressedCount);
    }

    private bool IsInSymbolCooldown(SymbolState st, long decisionTimeUtcMs)
    {
        long cooldownMs = _config.SymbolCooldownMinutes * 60_000L;
        if (cooldownMs <= 0L || st.LastEmittedSignalTimeUtcMs == long.MinValue)
            return false;
        return (decisionTimeUtcMs - st.LastEmittedSignalTimeUtcMs) < cooldownMs;
    }

    private int ResolveRegime(double er4h) => _config.Arm switch
    {
        IntradayStructureArm.Arm1IntradayBreakout
            or IntradayStructureArm.Arm4C3TrendM30
            or IntradayStructureArm.Arm5C3TrendM15
            or IntradayStructureArm.Arm6C3TrendM15Cooldown =>
            er4h >= _config.TrendEfficiencyThreshold ? RegimeTrend : 0,
        IntradayStructureArm.Arm2IntradayRegimeSwitch or IntradayStructureArm.Arm3IntradayFullM5Cadence =>
            er4h >= _config.TrendEfficiencyThreshold ? RegimeTrend
            : (er4h <= _config.RangeEfficiencyThreshold ? RegimeRange : 0),
        _ => 0,
    };

    private void MaturePendingLabels(SymbolState st, CausalRlsH1Bar bar, long decisionTimeUtcMs)
    {
        if (st.Pending.Count == 0) return;
        double closeNow = (double)bar.CloseMid;
        int writeIdx = 0;
        for (int i = 0; i < st.Pending.Count; i++)
        {
            var p = st.Pending[i];
            if (bar.CloseTimeUtcMs >= p.MatureAtUtcMs && bar.CloseTimeUtcMs <= decisionTimeUtcMs)
            {
                if (p.EntryMid > PriceEps && closeNow > PriceEps && p.SigmaHBps > 1e-6d)
                {
                    double realizedRetBps = Math.Log(closeNow / p.EntryMid) * 10_000.0d;
                    if (double.IsFinite(realizedRetBps))
                    {
                        double yZ = Math.Clamp(realizedRetBps / p.SigmaHBps, -_config.TargetClipZ, _config.TargetClipZ);
                        double omega = 1.0d / (p.HorizonHours * _stepsPerHour);
                        var head = GetOrCreateHead(st.AssetClass, p.HorizonHours, p.Regime);
                        if (head.Update(p.Features, yZ, omega, _config.HuberSigmaMultiple, out double minCholDiag))
                        {
                            _totalRlsUpdates++;
                            if (minCholDiag < _minCholeskyDiagonalObserved)
                                _minCholeskyDiagonalObserved = minCholDiag;
                        }
                        else
                        {
                            _choleskyRejects++;
                        }
                    }
                }
            }
            else
            {
                st.Pending[writeIdx++] = p;
            }
        }
        if (writeIdx < st.Pending.Count)
            st.Pending.RemoveRange(writeIdx, st.Pending.Count - writeIdx);
    }

    private PriorAnchoredCholeskyRlsHead GetOrCreateHead(PepperstoneAssetClass assetClass, int horizon, int regime)
    {
        var key = (assetClass, horizon, regime);
        if (!_heads.TryGetValue(key, out var head))
        {
            double lambda = Math.Exp(-1.0d / _config.EffectiveTauCycles);
            head = new PriorAnchoredCholeskyRlsHead(FeatureDimension, lambda, _config.PriorAnchorLambda0);
            _heads[key] = head;
        }
        return head;
    }

    private void RecordEmittedCandidate(PepperstoneAssetClass assetClass, int regime, CausalRlsSignalCandidate c)
    {
        _emittedCandidates++;
        if (c.Direction > 0) _emittedLongCandidates++;
        else if (c.Direction < 0) _emittedShortCandidates++;
        if (regime == RegimeTrend) _emittedTrendRegimeCandidates++;
        else if (regime == RegimeRange) _emittedRangeRegimeCandidates++;
        var clsKey = assetClass.ToString();
        _emittedByClass[clsKey] = _emittedByClass.GetValueOrDefault(clsKey) + 1;
    }

    private static bool IsValidBar(CausalRlsH1Bar bar)
    {
        if (string.IsNullOrWhiteSpace(bar.Symbol)) return false;
        if (bar.OpenTimeUtcMs >= bar.CloseTimeUtcMs) return false;
        if (bar.OpenMid <= 0m || bar.HighMid <= 0m || bar.LowMid <= 0m || bar.CloseMid <= 0m) return false;
        if (bar.HighMid < bar.LowMid) return false;
        if (!double.IsFinite(bar.SpreadBps) || bar.SpreadBps < 0d) return false;
        if (!double.IsFinite(bar.RoundTripCostBps) || bar.RoundTripCostBps < 0d) return false;
        return true;
    }

    private static void ValidateConfig(CausalIntradayStructureConfig cfg)
    {
        if (cfg.HorizonsHours is null || cfg.HorizonsHours.Length == 0 || cfg.HorizonsHours.Any(h => h <= 0))
            throw new ArgumentException("HorizonsHours must contain positive horizons.", nameof(cfg));
        if (!double.IsFinite(cfg.PriorAnchorLambda0) || cfg.PriorAnchorLambda0 <= 0d)
            throw new ArgumentException("PriorAnchorLambda0 must be finite positive.", nameof(cfg));
        if (!double.IsFinite(cfg.EffectiveTauCycles) || cfg.EffectiveTauCycles <= 1d)
            throw new ArgumentException("EffectiveTauCycles must be > 1.", nameof(cfg));
        if (!double.IsFinite(cfg.FeatureEwmaAlpha) || cfg.FeatureEwmaAlpha <= 0d || cfg.FeatureEwmaAlpha >= 1d)
            throw new ArgumentException("FeatureEwmaAlpha must be in (0, 1).", nameof(cfg));
        if (!double.IsFinite(cfg.FeatureWinsorClip) || cfg.FeatureWinsorClip <= 0d)
            throw new ArgumentException("FeatureWinsorClip must be positive.", nameof(cfg));
        if (!double.IsFinite(cfg.TargetClipZ) || cfg.TargetClipZ <= 0d)
            throw new ArgumentException("TargetClipZ must be positive.", nameof(cfg));
        if (!double.IsFinite(cfg.HuberSigmaMultiple) || cfg.HuberSigmaMultiple <= 0d)
            throw new ArgumentException("HuberSigmaMultiple must be positive.", nameof(cfg));
        if (!double.IsFinite(cfg.MinEffectiveObsForLive) || cfg.MinEffectiveObsForLive < 0d)
            throw new ArgumentException("MinEffectiveObsForLive must be non-negative.", nameof(cfg));
        if (!double.IsFinite(cfg.TrendEfficiencyThreshold) || !double.IsFinite(cfg.RangeEfficiencyThreshold) ||
            cfg.RangeEfficiencyThreshold < 0d || cfg.TrendEfficiencyThreshold > 1d ||
            cfg.RangeEfficiencyThreshold >= cfg.TrendEfficiencyThreshold)
            throw new ArgumentException("Invalid ER_4h regime thresholds.", nameof(cfg));
        if (cfg.SubHourCadenceMinutes != 15 && cfg.SubHourCadenceMinutes != 30)
            throw new ArgumentException("SubHourCadenceMinutes must be 15 or 30.", nameof(cfg));
        if (cfg.SymbolCooldownMinutes < 0)
            throw new ArgumentException("SymbolCooldownMinutes must be non-negative.", nameof(cfg));
        if (!double.IsFinite(cfg.MinAtrToCostRatio) || cfg.MinAtrToCostRatio <= 0d)
            throw new ArgumentException("MinAtrToCostRatio must be positive.", nameof(cfg));
        if (!double.IsFinite(cfg.LcbZ) || cfg.LcbZ < 0d)
            throw new ArgumentException("LcbZ must be non-negative.", nameof(cfg));
        if (!double.IsFinite(cfg.StopVolatilityMultiple) || cfg.StopVolatilityMultiple <= 0d)
            throw new ArgumentException("StopVolatilityMultiple must be positive.", nameof(cfg));
        if (!double.IsFinite(cfg.MinStopFraction) || !double.IsFinite(cfg.MaxStopFraction) ||
            cfg.MinStopFraction <= 0d || cfg.MaxStopFraction < cfg.MinStopFraction)
            throw new ArgumentException("Invalid stop fraction bounds.", nameof(cfg));
        if (cfg.MinH1BarsForAtr24h < 4 || cfg.MaxH1HistoryBarsPerSymbol < cfg.MinH1BarsForAtr24h)
            throw new ArgumentException("Invalid H1 history window parameters.", nameof(cfg));
    }

    private readonly record struct PendingLabel(
        long OpenTimeUtcMs,
        long MatureAtUtcMs,
        int HorizonHours,
        int Regime,
        double EntryMid,
        double SigmaHBps,
        double[] Features);

    private sealed class SymbolState
    {
        private readonly int _maxH1Bars;
        private readonly int _maxPending;
        private readonly List<(long CloseMs, double Close, double RelTr)> _h1Bars;
        private readonly double[] _ewmaMean = new double[FeatureDimension];
        private readonly double[] _ewmaVar = new double[FeatureDimension];
        private long _ewmaCount;
        private long _lastHourlyCloseMs = long.MinValue;
        private double _lastHourlyClose = double.NaN;

        public SymbolState(string symbol, PepperstoneAssetClass assetClass, int maxH1Bars, int maxPending)
        {
            Symbol = symbol;
            AssetClass = assetClass;
            _maxH1Bars = maxH1Bars;
            _maxPending = maxPending;
            _h1Bars = new List<(long, double, double)>(maxH1Bars + 8);
            Pending = new List<PendingLabel>(Math.Min(maxPending, 64));
        }

        public string Symbol { get; }
        public PepperstoneAssetClass AssetClass { get; }
        public long LastEmittedSignalTimeUtcMs { get; set; } = long.MinValue;
        public List<PendingLabel> Pending { get; }

        public void AppendBar(CausalRlsH1Bar bar)
        {
            // Sample H1 volatility/ATR strictly at hourly spacing so M15/M30 sub-hour calls never distort ATR_24h(H1).
            bool isHourlyBoundary = (bar.CloseTimeUtcMs - bar.OpenTimeUtcMs) >= HourMs ||
                                    _lastHourlyCloseMs == long.MinValue ||
                                    (bar.CloseTimeUtcMs - _lastHourlyCloseMs) >= HourMs;
            if (!isHourlyBoundary)
                return;

            double close = (double)bar.CloseMid;
            double high = (double)bar.HighMid;
            double low = (double)bar.LowMid;
            double tr = high - low;
            if (double.IsFinite(_lastHourlyClose) && _lastHourlyClose > PriceEps)
                tr = Math.Max(tr, Math.Max(Math.Abs(high - _lastHourlyClose), Math.Abs(low - _lastHourlyClose)));
            double relTr = close > PriceEps ? tr / close : 0d;

            _h1Bars.Add((bar.CloseTimeUtcMs, close, Math.Max(0d, relTr)));
            if (_h1Bars.Count > _maxH1Bars)
                _h1Bars.RemoveRange(0, _h1Bars.Count - _maxH1Bars);

            _lastHourlyCloseMs = bar.CloseTimeUtcMs;
            _lastHourlyClose = close;
        }

        public bool TryComputeAtr24hAndSigma1h(int minBars, out double atr24hRel, out double sigma1hRel)
        {
            atr24hRel = 0d;
            sigma1hRel = 0d;
            if (_h1Bars.Count < minBars)
                return false;

            int window = Math.Min(minBars, _h1Bars.Count);
            int start = _h1Bars.Count - window;
            double sumRelTr = 0d;
            double sumR = 0d;
            double sumR2 = 0d;
            int rCount = 0;

            for (int i = start; i < _h1Bars.Count; i++)
            {
                sumRelTr += _h1Bars[i].RelTr;
                if (i > start)
                {
                    double c0 = _h1Bars[i - 1].Close;
                    double c1 = _h1Bars[i].Close;
                    if (c0 > PriceEps && c1 > PriceEps)
                    {
                        double r = Math.Log(c1 / c0);
                        if (double.IsFinite(r))
                        {
                            sumR += r;
                            sumR2 += r * r;
                            rCount++;
                        }
                    }
                }
            }

            atr24hRel = sumRelTr / window;
            if (rCount >= 2)
            {
                double m = sumR / rCount;
                double v = Math.Max(0d, (sumR2 / rCount) - m * m);
                sigma1hRel = Math.Sqrt(v);
            }
            if (!double.IsFinite(sigma1hRel) || sigma1hRel <= RatioEps)
                sigma1hRel = atr24hRel * 0.5d;

            return double.IsFinite(atr24hRel) && atr24hRel > RatioEps &&
                   double.IsFinite(sigma1hRel) && sigma1hRel > RatioEps;
        }

        public double[] StandardizeSnapshot(double[] raw, double clip)
        {
            var z = new double[FeatureDimension];
            for (int j = 0; j < FeatureDimension; j++)
                z[j] = StandardizeSingleFeature(j, raw[j], clip);
            return z;
        }

        public void UpdateEwma(double[] raw, double alpha)
        {
            // Update causal EWMA mean & variance strictly AFTER computing standardized z
            if (_ewmaCount == 0)
            {
                for (int j = 0; j < FeatureDimension; j++)
                {
                    _ewmaMean[j] = raw[j];
                    _ewmaVar[j] = 1.0d;
                }
            }
            else
            {
                for (int j = 0; j < FeatureDimension; j++)
                {
                    double delta = raw[j] - _ewmaMean[j];
                    _ewmaMean[j] += alpha * delta;
                    double postDelta = raw[j] - _ewmaMean[j];
                    _ewmaVar[j] = Math.Max(1e-8d, (1.0d - alpha) * _ewmaVar[j] + alpha * delta * postDelta);
                }
            }
            _ewmaCount++;
        }

        public double StandardizeSingleFeature(int idx, double rawVal, double clip)
        {
            if (_ewmaCount < 5)
                return Math.Clamp(rawVal, -clip, clip);
            double std = Math.Sqrt(Math.Max(_ewmaVar[idx], 1e-8d));
            return Math.Clamp((rawVal - _ewmaMean[idx]) / std, -clip, clip);
        }

        public void EnqueuePendingLabel(PendingLabel label)
        {
            Pending.Add(label);
            if (Pending.Count > _maxPending)
                Pending.RemoveRange(0, Pending.Count - _maxPending);
        }
    }

    /// <summary>
    /// Prior-Anchored Cholesky Information-Form RLS head (PR-A1):
    ///   H_t = lambda * H_{t-1} + (1 - lambda) * lambda0 * I + omega * x x^T
    ///   g_t = lambda * g_{t-1} + omega * x * y_huber
    ///   H_t = L L^T (exact Cholesky), w_t = H_t^{-1} g_t, Var(x^T w_t) = residVar * ||L^{-1} x||^2.
    /// Guaranteed SPD forever (min eigenvalue >= lambda0 > 0) with 0 PSD collapses.
    /// </summary>
    private sealed class PriorAnchoredCholeskyRlsHead
    {
        private readonly int _d;
        private readonly double _lambda;
        private readonly double _lambda0;
        private readonly double[,] _h;
        private readonly double[,] _l;
        private readonly double[] _g;
        private readonly double[] _w;
        private double _nEff;
        private double _rss;

        public PriorAnchoredCholeskyRlsHead(int d, double lambda, double lambda0)
        {
            _d = d;
            _lambda = lambda;
            _lambda0 = lambda0;
            _h = new double[d, d];
            _l = new double[d, d];
            _g = new double[d];
            _w = new double[d];
            double sqrtL0 = Math.Sqrt(lambda0);
            for (int i = 0; i < d; i++)
            {
                _h[i, i] = lambda0;
                _l[i, i] = sqrtL0;
            }
            _nEff = 0d;
            _rss = 0d;
        }

        public double EffectiveObs => _nEff;

        public double PredictMean(double[] x)
        {
            double s = 0d;
            for (int i = 0; i < _d; i++) s += _w[i] * x[i];
            return s;
        }

        public double PredictStdError(double[] x)
        {
            var z = ForwardSolve(_l, x);
            double quad = 0d;
            for (int i = 0; i < _d; i++) quad += z[i] * z[i];
            double residVar = _nEff > 1.0d ? Math.Max(0.05d, _rss / _nEff) : 1.0d;
            return Math.Sqrt(Math.Max(0d, residVar * quad));
        }

        public bool Update(double[] x, double y, double omega, double huberSigmaMultiple, out double minCholDiag)
        {
            minCholDiag = double.PositiveInfinity;
            if (!double.IsFinite(y) || !double.IsFinite(omega) || omega <= 0d)
                return false;

            double yHat = PredictMean(x);
            double err = y - yHat;
            double sigmaEps = _nEff > 1.0d ? Math.Sqrt(Math.Max(0.05d, _rss / _nEff)) : 1.0d;
            double huberCap = huberSigmaMultiple * sigmaEps;
            double errClipped = Math.Clamp(err, -huberCap, huberCap);
            double yHuber = yHat + errClipped;

            var hNew = new double[_d, _d];
            var gNew = new double[_d];
            double anchorDiag = (1.0d - _lambda) * _lambda0;
            for (int i = 0; i < _d; i++)
            {
                for (int j = 0; j < _d; j++)
                    hNew[i, j] = _lambda * _h[i, j] + (i == j ? anchorDiag : 0d) + omega * x[i] * x[j];
                gNew[i] = _lambda * _g[i] + omega * x[i] * yHuber;
            }

            var lNew = new double[_d, _d];
            if (!TryCholesky(hNew, lNew))
                return false;

            var wNew = CholeskySolve(lNew, gNew);
            for (int i = 0; i < _d; i++)
                if (!double.IsFinite(wNew[i]))
                    return false;

            for (int i = 0; i < _d; i++)
            {
                _g[i] = gNew[i];
                _w[i] = wNew[i];
                if (lNew[i, i] < minCholDiag) minCholDiag = lNew[i, i];
                for (int j = 0; j < _d; j++)
                {
                    _h[i, j] = hNew[i, j];
                    _l[i, j] = lNew[i, j];
                }
            }

            _nEff = _lambda * _nEff + omega;
            _rss = _lambda * _rss + omega * errClipped * errClipped;
            return true;
        }

        private static bool TryCholesky(double[,] a, double[,] l)
        {
            int n = a.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j <= i; j++)
                {
                    double sum = a[i, j];
                    for (int k = 0; k < j; k++) sum -= l[i, k] * l[j, k];
                    if (i == j)
                    {
                        if (!(sum > 0d) || !double.IsFinite(sum)) return false;
                        l[i, i] = Math.Sqrt(sum);
                    }
                    else
                    {
                        l[i, j] = sum / l[j, j];
                        if (!double.IsFinite(l[i, j])) return false;
                    }
                }
            }
            return true;
        }

        private static double[] ForwardSolve(double[,] l, double[] b)
        {
            int n = b.Length;
            var z = new double[n];
            for (int i = 0; i < n; i++)
            {
                double s = b[i];
                for (int k = 0; k < i; k++) s -= l[i, k] * z[k];
                z[i] = s / l[i, i];
            }
            return z;
        }

        private static double[] CholeskySolve(double[,] l, double[] b)
        {
            int n = b.Length;
            var z = ForwardSolve(l, b);
            var xs = new double[n];
            for (int i = n - 1; i >= 0; i--)
            {
                double s = z[i];
                for (int k = i + 1; k < n; k++) s -= l[k, i] * xs[k];
                xs[i] = s / l[i, i];
            }
            return xs;
        }
    }
}
