// MXM Track C EXP-C1 — Native Causal Macro/Micro Signal Engine (Pure C# .NET 10).
//
// Design contract (exp-c1-native-core-design-2026-12-20.md):
//  * Pure C# .NET 10 computation: ZERO external dependencies, ZERO LocalStorage, ZERO file I/O,
//    ZERO DateTime.UtcNow, ZERO Random, ZERO hardcoded symbols/dates/capital (300m never appears here).
//  * Generic asset-class classification exclusively via PepperstoneSymbolTaxonomy.Classify(bar.Symbol).AssetClass.
//  * Strictly causal (zero look-ahead bit-exact):
//      - V_macro(t) = mean_j(sigma_24h(j, t) / sigma_240h(j, t)) computed over non-executable informational
//        symbols (fallback: full InformationalUniverse) using ONLY closed H1 bars with CloseTimeUtcMs <= t.
//      - rv_M5_H1_ratio(i, t) = rv_1h(12 closed M5 bars <= t) / sigma_1h(i, t) computed in O(1); NaN/non-finite
//        inputs are rejected fail-closed.
//      - Pending labels opened at t0 for horizon H mature ONLY when CloseTimeUtcMs >= t0 + H * 3_600_000
//        and CloseTimeUtcMs <= decisionTimeUtcMs; future bars are rejected fail-closed.
//  * 4 Arms:
//      - Arm 0 (Arm0ControlCompactAlpha): delegates 100% to CausalCompactAlphaSignalEngine (bit-for-bit parity).
//      - Arm 1 (Arm1MacroDir): V_macro_dir native (H24 primary, H48 secondary) + 1D Bayesian-Shrinkage EWLS per
//        PepperstoneAssetClass (PriorBeta0 = 0, PriorLambda0 = 30, LcbZ = 0.25) + ExpectedGrossBps > k_cost * TrueContractCostBps
//        + native causal auto-silencing per PepperstoneAssetClass (beta_hat_c <= 0 or EdgeLcbBps <= 0).
//      - Arm 2 (Arm2RvM5H1Ratio): native causal O(1) rv_M5_H1_ratio@12h regime/directional signal + EWLS per class
//        + cost-aware hurdle + adaptive horizon/stop scaling.
//      - Arm 3 (Arm3Combined): V_macro_dir@24h directional bias + rv_M5_H1_ratio@12h microstructure timing/gating
//        + priority ranking ScoreLowerBound = ExpectedNetEdgeBps / TrueContractCostBps.
//  * Stateless AUTO-01 compatible: bit-identical reconstruction via replay of closed bars from clean state.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public enum MacroMicroArm
{
    Arm0ControlCompactAlpha = 0,
    Arm1MacroDir = 1,
    Arm2RvM5H1Ratio = 2,
    Arm3Combined = 3,
}

public sealed record CausalMacroMicroConfig
{
    public MacroMicroArm Arm { get; init; } = MacroMicroArm.Arm0ControlCompactAlpha;
    public CausalCompactAlphaConfig ControlConfig { get; init; } = new();

    public int[] Arm1HorizonsHours { get; init; } = new[] { 24, 48 };
    public int[] Arm2HorizonsHours { get; init; } = new[] { 12 };
    public int[] Arm3HorizonsHours { get; init; } = new[] { 24 };

    public int ShortVolWindowBars { get; init; } = 24;
    public int LongVolWindowBars { get; init; } = 240;
    public double MacroRatioEpsilon { get; init; } = 1e-6d;

    public double PriorBeta0 { get; init; } = 0.0d;
    public double PriorLambda0 { get; init; } = 30.0d;
    public double EffectiveTauCycles { get; init; } = 1500.0d;
    public double LcbZ { get; init; } = 0.25d;
    public double MinEffectiveObsForLive { get; init; } = 30.0d;
    public double InitialResidualVariance { get; init; } = 1.0d;
    public double TargetClipZ { get; init; } = 4.0d;
    public double TargetSigmaFloor { get; init; } = 1e-4d;

    public double CostHurdleMultiplierK { get; init; } = 1.25d;
    public double MaxFrictionToVolatilityRatio { get; init; } = 0.25d;

    public int RvMedianWindowBars { get; init; } = 72;
    public int MinRvHistoryBars { get; init; } = 24;
    public double RvExpansionThreshold { get; init; } = 1.15d;
    public double RvCompressionThreshold { get; init; } = 0.85d;
    public double Arm3MinRvRelativeRatio { get; init; } = 0.90d;

    public double StopVolatilityMultiple { get; init; } = 1.35d;
    public int MaxStopHorizonRefHours { get; init; } = 36;
    public double MinStopFraction { get; init; } = 0.0025d;
    public double MaxStopFraction { get; init; } = 0.0250d;

    public int MaxHistoryBarsPerSymbol { get; init; } = 264;
    public int MaxPendingLabelsPerSymbol { get; init; } = 256;

    public IReadOnlyList<int> GetActiveHorizons() => Arm switch
    {
        MacroMicroArm.Arm0ControlCompactAlpha => ControlConfig.HorizonsHours,
        MacroMicroArm.Arm1MacroDir => Arm1HorizonsHours,
        MacroMicroArm.Arm2RvM5H1Ratio => Arm2HorizonsHours,
        MacroMicroArm.Arm3Combined => Arm3HorizonsHours,
        _ => throw new ArgumentOutOfRangeException(nameof(Arm), "Unsupported MacroMicroArm."),
    };

    public static CausalMacroMicroConfig ForSignalEngineMode(SignalEngineMode mode, CausalCompactAlphaConfig? controlConfig = null) => mode switch
    {
        SignalEngineMode.CompactAlpha => new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm0ControlCompactAlpha,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.MacroMicroArm1MacroDir => new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm1MacroDir,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.MacroMicroArm2RvRatio => new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm2RvM5H1Ratio,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        SignalEngineMode.MacroMicroArm3Combined => new CausalMacroMicroConfig
        {
            Arm = MacroMicroArm.Arm3Combined,
            ControlConfig = controlConfig ?? new CausalCompactAlphaConfig(),
        },
        _ => throw new ArgumentException("SignalEngineMode is not a MacroMicro/CompactAlpha arm.", nameof(mode)),
    };
}

public sealed record CausalMacroMicroTelemetrySnapshot(
    MacroMicroArm Arm,
    int SymbolsTracked,
    long TotalEwlsUpdates,
    long IgnoredFutureUpdates,
    long InvalidInputRejects,
    long WarmupRejects,
    long CostHurdleRejects,
    long FrictionToVolRejects,
    long LcbOrSilenceRejects,
    long RvGateRejects,
    long EmittedCandidates,
    double LastVMacroRatio,
    int LastMacroDirection,
    IReadOnlyDictionary<string, double> ClassBetaByClass,
    IReadOnlyDictionary<string, double> ClassEffectiveObsByClass,
    IReadOnlyDictionary<string, long> EmittedByClass);

public sealed class CausalMacroMicroSignalEngine
{
    public const string FamilyArm1MacroDir = "MACRO_MICRO_ARM1_VMACRO_DIR";
    public const string FamilyArm2RvRatio = "MACRO_MICRO_ARM2_RV_M5_H1_RATIO";
    public const string FamilyArm3Combined = "MACRO_MICRO_ARM3_COMBINED";
    private const long HourMs = 3_600_000L;
    private const int M5BarsPerHour = 12;

    private readonly CausalMacroMicroConfig _config;
    private readonly CausalCompactAlphaSignalEngine? _controlEngine;
    private readonly int[] _horizons;
    private readonly Dictionary<string, SymbolState> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<(PepperstoneAssetClass AssetClass, int Horizon), Ewls1dState> _ewls = new();
    private readonly Dictionary<string, long> _emittedByClass = new(StringComparer.Ordinal);

    private long _lastDecisionTimeUtcMs = long.MinValue;
    private long _totalEwlsUpdates;
    private long _ignoredFutureUpdates;
    private long _invalidInputRejects;
    private long _warmupRejects;
    private long _costHurdleRejects;
    private long _frictionToVolRejects;
    private long _lcbOrSilenceRejects;
    private long _rvGateRejects;
    private long _emittedCandidates;
    private double _lastVMacroRatio = double.NaN;
    private int _lastMacroDirection;

    public CausalMacroMicroSignalEngine(CausalMacroMicroConfig? config = null)
    {
        _config = config ?? new CausalMacroMicroConfig();
        ValidateConfigOrThrow(_config);

        if (_config.Arm == MacroMicroArm.Arm0ControlCompactAlpha)
        {
            _controlEngine = new CausalCompactAlphaSignalEngine(_config.ControlConfig);
            _horizons = new int[_controlEngine.HorizonsHours.Count];
            for (var i = 0; i < _horizons.Length; i++)
                _horizons[i] = _controlEngine.HorizonsHours[i];
        }
        else
        {
            var src = _config.GetActiveHorizons();
            _horizons = new int[src.Count];
            for (var i = 0; i < src.Count; i++)
                _horizons[i] = src[i];
            Array.Sort(_horizons);
        }
    }

    public MacroMicroArm Arm => _config.Arm;
    public CausalMacroMicroConfig Config => _config;
    public IReadOnlyList<int> HorizonsHours => _horizons;
    public decimal WorstStopFraction => _config.Arm == MacroMicroArm.Arm0ControlCompactAlpha
        ? (decimal)_config.ControlConfig.MaxStopFraction
        : (decimal)_config.MaxStopFraction;

    /// <summary>
    /// Strictly causal O(1) computation of rv_M5_H1_ratio = rv_1h / sigma_1h from the last 12 closed M5 bars
    /// with CloseTimeUtcMs &lt;= decisionCloseTimeUtcMs and the causal H1 1h return volatility sigma_1h.
    /// Returns double.NaN fail-closed when fewer than 12 valid M5 returns exist or any input is non-finite/non-positive.
    /// </summary>
    public static double ComputeCausalM5ToH1RealizedVolRatio(
        IReadOnlyList<CausalOhlcvBar>? closedM5Bars,
        long decisionCloseTimeUtcMs,
        double causalH1Sigma1h)
    {
        if (closedM5Bars is null || closedM5Bars.Count < M5BarsPerHour + 1)
            return double.NaN;
        if (!double.IsFinite(causalH1Sigma1h) || causalH1Sigma1h <= 1e-8d)
            return double.NaN;

        // Find the last index whose CloseTimeUtcMs <= decisionCloseTimeUtcMs (usually the tail element).
        var endIdx = closedM5Bars.Count - 1;
        while (endIdx >= 0 && closedM5Bars[endIdx].CloseTimeUtcMs > decisionCloseTimeUtcMs)
            endIdx--;

        if (endIdx < M5BarsPerHour)
            return double.NaN;

        var sumSq = 0.0d;
        var prevClose = (double)closedM5Bars[endIdx - M5BarsPerHour].Close;
        var prevCloseTime = closedM5Bars[endIdx - M5BarsPerHour].CloseTimeUtcMs;
        if (!double.IsFinite(prevClose) || prevClose <= 0d)
            return double.NaN;

        for (var i = endIdx - M5BarsPerHour + 1; i <= endIdx; i++)
        {
            var bar = closedM5Bars[i];
            if (bar.CloseTimeUtcMs <= prevCloseTime || bar.CloseTimeUtcMs > decisionCloseTimeUtcMs)
                return double.NaN;
            var c = (double)bar.Close;
            if (!double.IsFinite(c) || c <= 0d)
                return double.NaN;
            var r = Math.Log(c / prevClose);
            if (!double.IsFinite(r))
                return double.NaN;
            sumSq += r * r;
            prevClose = c;
            prevCloseTime = bar.CloseTimeUtcMs;
        }

        var rv1h = Math.Sqrt(sumSq);
        if (!double.IsFinite(rv1h) || rv1h <= 0d)
            return double.NaN;

        var ratio = rv1h / causalH1Sigma1h;
        return double.IsFinite(ratio) && ratio > 0d ? ratio : double.NaN;
    }

    public IReadOnlyList<CausalRlsSignalCandidate> OnTimestampClosed(
        long decisionTimeUtcMs,
        IReadOnlyList<CausalRlsH1Bar> closedBars,
        IReadOnlyCollection<string>? executableSymbols = null)
    {
        if (_controlEngine is not null)
            return _controlEngine.OnTimestampClosed(decisionTimeUtcMs, closedBars);

        if (closedBars is null || closedBars.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        if (decisionTimeUtcMs <= _lastDecisionTimeUtcMs)
        {
            _invalidInputRejects += closedBars.Count;
            return Array.Empty<CausalRlsSignalCandidate>();
        }

        // Step 1: Validate bars strictly causally (CloseTimeUtcMs <= decisionTimeUtcMs, finite positive prices, finite non-negative costs).
        var accepted = new List<CausalRlsH1Bar>(closedBars.Count);
        var seenSymbols = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < closedBars.Count; i++)
        {
            var bar = closedBars[i];
            if (string.IsNullOrWhiteSpace(bar.Symbol))
            {
                _invalidInputRejects++;
                continue;
            }
            if (bar.CloseTimeUtcMs > decisionTimeUtcMs)
            {
                _ignoredFutureUpdates++;
                continue;
            }
            if (bar.CloseTimeUtcMs < bar.OpenTimeUtcMs ||
                bar.OpenMid <= 0m || bar.HighMid <= 0m || bar.LowMid <= 0m || bar.CloseMid <= 0m ||
                bar.HighMid < bar.LowMid ||
                !double.IsFinite(bar.SpreadBps) || bar.SpreadBps < 0d ||
                !double.IsFinite(bar.RoundTripCostBps) || bar.RoundTripCostBps < 0d)
            {
                _invalidInputRejects++;
                continue;
            }
            if (!seenSymbols.Add(bar.Symbol))
            {
                _invalidInputRejects++;
                continue;
            }
            if (_symbols.TryGetValue(bar.Symbol, out var existingSt) && bar.CloseTimeUtcMs <= existingSt.LastCloseTimeUtcMs)
            {
                _invalidInputRejects++;
                continue;
            }
            accepted.Add(bar);
        }

        if (accepted.Count == 0)
            return Array.Empty<CausalRlsSignalCandidate>();

        _lastDecisionTimeUtcMs = decisionTimeUtcMs;
        accepted.Sort(static (a, b) => string.CompareOrdinal(a.Symbol, b.Symbol));

        // Step 2: Update per-symbol causal H1 ring buffer, settle mature pending labels, and track active classes.
        var activeClasses = new HashSet<PepperstoneAssetClass>();
        var settledAny = false;
        var closeDoubleBySymbol = new Dictionary<string, double>(accepted.Count, StringComparer.Ordinal);
        var ret1hBySymbol = new Dictionary<string, double>(accepted.Count, StringComparer.Ordinal);

        for (var i = 0; i < accepted.Count; i++)
        {
            var bar = accepted[i];
            var closeDouble = (double)bar.CloseMid;
            if (!double.IsFinite(closeDouble) || closeDouble <= 0d)
            {
                _invalidInputRejects++;
                continue;
            }
            closeDoubleBySymbol[bar.Symbol] = closeDouble;

            if (!_symbols.TryGetValue(bar.Symbol, out var st))
            {
                var assetClass = PepperstoneSymbolTaxonomy.Classify(bar.Symbol).AssetClass;
                st = new SymbolState(assetClass, _config.MaxHistoryBarsPerSymbol, _config.RvMedianWindowBars);
                _symbols[bar.Symbol] = st;
            }

            activeClasses.Add(st.AssetClass);

            var prevClose = st.HasLastClose ? st.LastCloseDouble : (double)bar.OpenMid;
            var r1h = prevClose > 0d ? Math.Log(closeDouble / prevClose) : 0d;
            if (!double.IsFinite(r1h)) r1h = 0d;
            ret1hBySymbol[bar.Symbol] = r1h;

            if (st.HasLastClose)
                st.AppendReturn(r1h);

            st.LastCloseDouble = closeDouble;
            st.HasLastClose = true;
            st.LastCloseTimeUtcMs = bar.CloseTimeUtcMs;

            // Update causal rolling window of finite positive M5ToH1RealizedVolRatio when supplied.
            if (double.IsFinite(bar.M5ToH1RealizedVolRatio) && bar.M5ToH1RealizedVolRatio > 0d)
                st.AppendRvRatio(bar.M5ToH1RealizedVolRatio);

            // Settle strictly mature pending labels (OpenTime + H*1h <= bar.CloseTimeUtcMs <= decisionTimeUtcMs).
            if (st.Pending.Count > 0)
            {
                var node = st.Pending.First;
                while (node is not null)
                {
                    var next = node.Next;
                    var lbl = node.Value;
                    var matureTime = lbl.OpenTimeUtcMs + lbl.HorizonHours * HourMs;
                    if (bar.CloseTimeUtcMs >= matureTime)
                    {
                        var realizedLogRet = Math.Log(closeDouble / lbl.EntryMidDouble);
                        if (double.IsFinite(realizedLogRet))
                        {
                            var denom = Math.Max(lbl.SigmaHorizon, _config.TargetSigmaFloor);
                            var y = Math.Clamp(realizedLogRet / denom, -_config.TargetClipZ, _config.TargetClipZ);
                            if (double.IsFinite(y))
                            {
                                UpdateEwls(lbl.AssetClass, lbl.HorizonHours, lbl.SignalInput, y);
                                settledAny = true;
                            }
                        }
                        st.Pending.Remove(node);
                    }
                    node = next;
                }
            }
        }

        // Apply EWLS exponential decay per active class once per valid timestamp step.
        if (activeClasses.Count > 0)
        {
            var gamma = Math.Exp(-1.0d / _config.EffectiveTauCycles);
            foreach (var cls in activeClasses)
            {
                for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
                {
                    if (_ewls.TryGetValue((cls, _horizons[hIdx]), out var ewlsState))
                        ewlsState.Decay(gamma);
                }
            }
        }
        _ = settledAny;

        // Step 3: Compute generic V_macro(t) = mean_j(sigma_24h(j, t) / sigma_240h(j, t)) for Arms 1 & 3.
        double vMacro = double.NaN;
        int dMacro = 0;
        if (_config.Arm == MacroMicroArm.Arm1MacroDir || _config.Arm == MacroMicroArm.Arm3Combined)
        {
            HashSet<string>? execSet = null;
            if (executableSymbols is not null && executableSymbols.Count > 0)
                execSet = new HashSet<string>(executableSymbols, StringComparer.Ordinal);

            var nonExecSum = 0.0d;
            var nonExecCnt = 0;
            var allSum = 0.0d;
            var allCnt = 0;

            for (var i = 0; i < accepted.Count; i++)
            {
                var sym = accepted[i].Symbol;
                if (!_symbols.TryGetValue(sym, out var st)) continue;
                if (!st.TryGetVolatilityPair(_config.ShortVolWindowBars, _config.LongVolWindowBars, out var sigmaShort, out var sigmaLong))
                    continue;
                if (sigmaLong <= 1e-9d) continue;
                var vr = sigmaShort / sigmaLong;
                if (!double.IsFinite(vr) || vr <= 0d) continue;

                allSum += vr;
                allCnt++;
                if (execSet is not null && !execSet.Contains(sym))
                {
                    nonExecSum += vr;
                    nonExecCnt++;
                }
            }

            if (nonExecCnt > 0)
                vMacro = nonExecSum / nonExecCnt;
            else if (allCnt > 0)
                vMacro = allSum / allCnt;

            if (double.IsFinite(vMacro))
            {
                dMacro = vMacro > 1.0d + _config.MacroRatioEpsilon ? -1 : 1;
                _lastVMacroRatio = vMacro;
                _lastMacroDirection = dMacro;
            }
            else
            {
                _lastVMacroRatio = double.NaN;
                _lastMacroDirection = 0;
            }
        }

        // Step 4: Evaluate candidate signals per symbol & horizon according to active Arm.
        var candidates = new List<CausalRlsSignalCandidate>();
        for (var i = 0; i < accepted.Count; i++)
        {
            var bar = accepted[i];
            if (!closeDoubleBySymbol.TryGetValue(bar.Symbol, out var closeDouble)) continue;
            if (!_symbols.TryGetValue(bar.Symbol, out var st)) continue;

            if (!st.TryGetSigma1h(_config.ShortVolWindowBars, out var sigma1h))
            {
                _warmupRejects += _horizons.Length;
                continue;
            }

            if (_config.Arm == MacroMicroArm.Arm1MacroDir)
            {
                EvaluateArm1(bar, st, closeDouble, sigma1h, vMacro, dMacro, candidates);
            }
            else if (_config.Arm == MacroMicroArm.Arm2RvM5H1Ratio)
            {
                var r1h = ret1hBySymbol.GetValueOrDefault(bar.Symbol);
                EvaluateArm2(bar, st, closeDouble, sigma1h, r1h, candidates);
            }
            else if (_config.Arm == MacroMicroArm.Arm3Combined)
            {
                EvaluateArm3(bar, st, closeDouble, sigma1h, vMacro, dMacro, candidates);
            }
        }

        // Deterministic ordering: highest ScoreLowerBound first, tie-break by Symbol, Horizon, Direction.
        candidates.Sort(static (a, b) =>
        {
            var c = b.ScoreLowerBound.CompareTo(a.ScoreLowerBound);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Symbol, b.Symbol);
            if (c != 0) return c;
            c = a.HorizonHours.CompareTo(b.HorizonHours);
            return c != 0 ? c : a.Direction.CompareTo(b.Direction);
        });

        return candidates;
    }

    private void EvaluateArm1(
        CausalRlsH1Bar bar,
        SymbolState st,
        double closeDouble,
        double sigma1h,
        double vMacro,
        int dMacro,
        List<CausalRlsSignalCandidate> candidates)
    {
        if (dMacro == 0 || !double.IsFinite(vMacro))
        {
            _warmupRejects += _horizons.Length;
            return;
        }

        var signalInput = (double)dMacro;
        for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
        {
            var h = _horizons[hIdx];
            var sigmaH = sigma1h * Math.Sqrt(h);
            var sigmaHBps = sigmaH * 10_000d;
            if (!double.IsFinite(sigmaHBps) || sigmaHBps <= 1e-9d)
            {
                _invalidInputRejects++;
                continue;
            }

            EnqueuePendingLabel(st, bar.CloseTimeUtcMs, h, closeDouble, signalInput, sigmaH);

            if (!TryGetEwlsEstimate(st.AssetClass, h, out var betaHat, out var seBeta, out var nEff))
            {
                _warmupRejects++;
                continue;
            }
            if (nEff < _config.MinEffectiveObsForLive)
            {
                _warmupRejects++;
                continue;
            }
            // Native causal auto-silencing per PepperstoneAssetClass: negative/non-positive slope is silenced.
            if (betaHat <= 1e-12d)
            {
                _lcbOrSilenceRejects++;
                continue;
            }

            var expectedGrossBps = betaHat * sigmaHBps;
            if (!TryComputeTrueCostBps(bar, dMacro, h, out var trueCostBps))
            {
                _invalidInputRejects++;
                continue;
            }
            // Cost-aware hurdle: ExpectedGrossBps > k_cost * TrueContractCostBps.
            if (expectedGrossBps <= _config.CostHurdleMultiplierK * trueCostBps)
            {
                _costHurdleRejects++;
                continue;
            }
            if (trueCostBps > 0d && (trueCostBps / sigmaHBps) > _config.MaxFrictionToVolatilityRatio)
            {
                _frictionToVolRejects++;
                continue;
            }

            var seBps = seBeta * sigmaHBps;
            var edgeLcbBps = expectedGrossBps - _config.LcbZ * seBps - trueCostBps;
            if (!double.IsFinite(edgeLcbBps) || edgeLcbBps <= 0d)
            {
                _lcbOrSilenceRejects++;
                continue;
            }

            var stopDist = ComputeStopDistance(sigma1h, h, stopScale: 1.0d);
            var expectedNetBps = expectedGrossBps - trueCostBps;
            var scoreLb = expectedNetBps / Math.Max(1.0d, trueCostBps);

            candidates.Add(new CausalRlsSignalCandidate(
                Symbol: bar.Symbol,
                FamilyId: FamilyArm1MacroDir,
                Timeframe: TimeframeForHorizon(h),
                HorizonHours: h,
                Direction: dMacro,
                PredictedGrossEdgeBps: expectedGrossBps,
                StandardErrorBps: seBps,
                EdgeLcbBps: edgeLcbBps,
                EstimatedTrueCostBps: trueCostBps,
                StopDistanceFraction: stopDist,
                SigmaHorizon: sigmaH,
                ScoreLowerBound: scoreLb,
                PooledEffectiveObs: nEff,
                ResidualEffectiveObs: 0d,
                FeatureSnapshot: new[] { vMacro, signalInput, betaHat }));
            RecordEmission(st.AssetClass);
        }
    }

    private void EvaluateArm2(
        CausalRlsH1Bar bar,
        SymbolState st,
        double closeDouble,
        double sigma1h,
        double ret1h,
        List<CausalRlsSignalCandidate> candidates)
    {
        // Fail-closed when M5ToH1RealizedVolRatio is missing / NaN / non-positive.
        if (!double.IsFinite(bar.M5ToH1RealizedVolRatio) || bar.M5ToH1RealizedVolRatio <= 0d)
        {
            _rvGateRejects += _horizons.Length;
            return;
        }
        if (!st.TryGetRvCausalMedian(_config.MinRvHistoryBars, out var causalMedian) || causalMedian <= 1e-9d)
        {
            _warmupRejects += _horizons.Length;
            return;
        }

        var relRatio = bar.M5ToH1RealizedVolRatio / causalMedian;
        if (!double.IsFinite(relRatio) || relRatio <= 0d)
        {
            _invalidInputRejects += _horizons.Length;
            return;
        }

        var isExpansion = relRatio >= _config.RvExpansionThreshold;
        var isCompression = relRatio <= _config.RvCompressionThreshold;
        if (!isExpansion && !isCompression)
        {
            _rvGateRejects += _horizons.Length;
            return;
        }

        var rawDir = ret1h > 1e-12d ? 1 : (ret1h < -1e-12d ? -1 : 0);
        if (rawDir == 0)
        {
            _rvGateRejects += _horizons.Length;
            return;
        }

        var strength = Math.Clamp(Math.Abs(relRatio - 1.0d) / 0.25d, 0.5d, 2.0d);
        var signalInput = rawDir * strength;

        for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
        {
            var h = _horizons[hIdx];
            var sigmaH = sigma1h * Math.Sqrt(h);
            var sigmaHBps = sigmaH * 10_000d;
            if (!double.IsFinite(sigmaHBps) || sigmaHBps <= 1e-9d)
            {
                _invalidInputRejects++;
                continue;
            }

            EnqueuePendingLabel(st, bar.CloseTimeUtcMs, h, closeDouble, signalInput, sigmaH);

            if (!TryGetEwlsEstimate(st.AssetClass, h, out var betaHat, out var seBeta, out var nEff))
            {
                _warmupRejects++;
                continue;
            }
            if (nEff < _config.MinEffectiveObsForLive)
            {
                _warmupRejects++;
                continue;
            }
            if (betaHat <= 1e-12d)
            {
                _lcbOrSilenceRejects++;
                continue;
            }

            var expectedGrossBps = betaHat * Math.Abs(signalInput) * sigmaHBps;
            if (!TryComputeTrueCostBps(bar, rawDir, h, out var trueCostBps))
            {
                _invalidInputRejects++;
                continue;
            }
            if (expectedGrossBps <= _config.CostHurdleMultiplierK * trueCostBps)
            {
                _costHurdleRejects++;
                continue;
            }
            if (trueCostBps > 0d && (trueCostBps / sigmaHBps) > _config.MaxFrictionToVolatilityRatio)
            {
                _frictionToVolRejects++;
                continue;
            }

            var seBps = seBeta * Math.Abs(signalInput) * sigmaHBps;
            var edgeLcbBps = expectedGrossBps - _config.LcbZ * seBps - trueCostBps;
            if (!double.IsFinite(edgeLcbBps) || edgeLcbBps <= 0d)
            {
                _lcbOrSilenceRejects++;
                continue;
            }

            // Adaptive stop scaling by microstructure regime relative ratio.
            var stopScale = Math.Clamp(relRatio, 0.75d, 1.35d);
            var stopDist = ComputeStopDistance(sigma1h, h, stopScale);
            var expectedNetBps = expectedGrossBps - trueCostBps;
            var scoreLb = expectedNetBps / Math.Max(1.0d, trueCostBps);

            candidates.Add(new CausalRlsSignalCandidate(
                Symbol: bar.Symbol,
                FamilyId: FamilyArm2RvRatio,
                Timeframe: TimeframeForHorizon(h),
                HorizonHours: h,
                Direction: rawDir,
                PredictedGrossEdgeBps: expectedGrossBps,
                StandardErrorBps: seBps,
                EdgeLcbBps: edgeLcbBps,
                EstimatedTrueCostBps: trueCostBps,
                StopDistanceFraction: stopDist,
                SigmaHorizon: sigmaH,
                ScoreLowerBound: scoreLb,
                PooledEffectiveObs: nEff,
                ResidualEffectiveObs: 0d,
                FeatureSnapshot: new[] { bar.M5ToH1RealizedVolRatio, relRatio, signalInput, betaHat }));
            RecordEmission(st.AssetClass);
        }
    }

    private void EvaluateArm3(
        CausalRlsH1Bar bar,
        SymbolState st,
        double closeDouble,
        double sigma1h,
        double vMacro,
        int dMacro,
        List<CausalRlsSignalCandidate> candidates)
    {
        if (dMacro == 0 || !double.IsFinite(vMacro))
        {
            _warmupRejects += _horizons.Length;
            return;
        }

        // Always update pending macro bias labels so EWLS class learning stays unbiased by microstructure gating.
        var signalInput = (double)dMacro;
        for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
        {
            var h = _horizons[hIdx];
            var sigmaH = sigma1h * Math.Sqrt(h);
            if (double.IsFinite(sigmaH) && sigmaH > 1e-9d)
                EnqueuePendingLabel(st, bar.CloseTimeUtcMs, h, closeDouble, signalInput, sigmaH);
        }

        // Timing/gating via rv_M5_H1_ratio (fail-closed when NaN / non-positive / below threshold).
        if (!double.IsFinite(bar.M5ToH1RealizedVolRatio) || bar.M5ToH1RealizedVolRatio <= 0d)
        {
            _rvGateRejects += _horizons.Length;
            return;
        }
        if (!st.TryGetRvCausalMedian(_config.MinRvHistoryBars, out var causalMedian) || causalMedian <= 1e-9d)
        {
            _warmupRejects += _horizons.Length;
            return;
        }

        var relRatio = bar.M5ToH1RealizedVolRatio / causalMedian;
        if (!double.IsFinite(relRatio) || relRatio < _config.Arm3MinRvRelativeRatio)
        {
            _rvGateRejects += _horizons.Length;
            return;
        }

        for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
        {
            var h = _horizons[hIdx];
            var sigmaH = sigma1h * Math.Sqrt(h);
            var sigmaHBps = sigmaH * 10_000d;
            if (!double.IsFinite(sigmaHBps) || sigmaHBps <= 1e-9d)
            {
                _invalidInputRejects++;
                continue;
            }

            if (!TryGetEwlsEstimate(st.AssetClass, h, out var betaHat, out var seBeta, out var nEff))
            {
                _warmupRejects++;
                continue;
            }
            if (nEff < _config.MinEffectiveObsForLive)
            {
                _warmupRejects++;
                continue;
            }
            if (betaHat <= 1e-12d)
            {
                _lcbOrSilenceRejects++;
                continue;
            }

            var expectedGrossBps = betaHat * sigmaHBps;
            if (!TryComputeTrueCostBps(bar, dMacro, h, out var trueCostBps))
            {
                _invalidInputRejects++;
                continue;
            }
            if (expectedGrossBps <= _config.CostHurdleMultiplierK * trueCostBps)
            {
                _costHurdleRejects++;
                continue;
            }
            if (trueCostBps > 0d && (trueCostBps / sigmaHBps) > _config.MaxFrictionToVolatilityRatio)
            {
                _frictionToVolRejects++;
                continue;
            }

            var seBps = seBeta * sigmaHBps;
            var edgeLcbBps = expectedGrossBps - _config.LcbZ * seBps - trueCostBps;
            if (!double.IsFinite(edgeLcbBps) || edgeLcbBps <= 0d)
            {
                _lcbOrSilenceRejects++;
                continue;
            }

            // Combined ranking priority: ExpectedNetEdgeBps / TrueContractCostBps.
            var expectedNetEdgeBps = expectedGrossBps - trueCostBps;
            var scoreLowerBound = expectedNetEdgeBps / Math.Max(1.0d, trueCostBps);
            var stopDist = ComputeStopDistance(sigma1h, h, stopScale: Math.Clamp(relRatio, 0.85d, 1.25d));

            candidates.Add(new CausalRlsSignalCandidate(
                Symbol: bar.Symbol,
                FamilyId: FamilyArm3Combined,
                Timeframe: TimeframeForHorizon(h),
                HorizonHours: h,
                Direction: dMacro,
                PredictedGrossEdgeBps: expectedGrossBps,
                StandardErrorBps: seBps,
                EdgeLcbBps: edgeLcbBps,
                EstimatedTrueCostBps: trueCostBps,
                StopDistanceFraction: stopDist,
                SigmaHorizon: sigmaH,
                ScoreLowerBound: scoreLowerBound,
                PooledEffectiveObs: nEff,
                ResidualEffectiveObs: 0d,
                FeatureSnapshot: new[] { vMacro, signalInput, bar.M5ToH1RealizedVolRatio, relRatio, betaHat }));
            RecordEmission(st.AssetClass);
        }
    }

    public CausalMacroMicroTelemetrySnapshot GetMacroMicroTelemetrySnapshot()
    {
        var betaByClass = new Dictionary<string, double>(StringComparer.Ordinal);
        var nEffByClass = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var kv in _ewls)
        {
            var key = kv.Key.AssetClass + "_H" + kv.Key.Horizon;
            var (beta, _, nEff) = kv.Value.Estimate(_config.PriorBeta0, _config.PriorLambda0, _config.InitialResidualVariance);
            betaByClass[key] = beta;
            nEffByClass[key] = nEff;
        }
        return new CausalMacroMicroTelemetrySnapshot(
            Arm: _config.Arm,
            SymbolsTracked: _symbols.Count,
            TotalEwlsUpdates: _totalEwlsUpdates,
            IgnoredFutureUpdates: _ignoredFutureUpdates,
            InvalidInputRejects: _invalidInputRejects,
            WarmupRejects: _warmupRejects,
            CostHurdleRejects: _costHurdleRejects,
            FrictionToVolRejects: _frictionToVolRejects,
            LcbOrSilenceRejects: _lcbOrSilenceRejects,
            RvGateRejects: _rvGateRejects,
            EmittedCandidates: _emittedCandidates,
            LastVMacroRatio: _lastVMacroRatio,
            LastMacroDirection: _lastMacroDirection,
            ClassBetaByClass: betaByClass,
            ClassEffectiveObsByClass: nEffByClass,
            EmittedByClass: new Dictionary<string, long>(_emittedByClass, StringComparer.Ordinal));
    }

    public CausalCompactAlphaTelemetrySnapshot GetCompactCompatibleTelemetrySnapshot()
    {
        if (_controlEngine is not null)
            return _controlEngine.GetTelemetrySnapshot();

        var betaByClass = new Dictionary<string, double>(StringComparer.Ordinal);
        var seByClass = new Dictionary<string, double>(StringComparer.Ordinal);
        var nEffByClass = new Dictionary<string, double>(StringComparer.Ordinal);
        var betaByH = new Dictionary<int, double>();
        var seByH = new Dictionary<int, double>();
        var nEffByH = new Dictionary<int, double>();
        foreach (var kv in _ewls)
        {
            var key = kv.Key.AssetClass + "_H" + kv.Key.Horizon;
            var (beta, se, nEff) = kv.Value.Estimate(_config.PriorBeta0, _config.PriorLambda0, _config.InitialResidualVariance);
            betaByClass[key] = beta;
            seByClass[key] = se;
            nEffByClass[key] = nEff;
            if (!nEffByH.TryGetValue(kv.Key.Horizon, out var prevN) || nEff > prevN)
            {
                betaByH[kv.Key.Horizon] = beta;
                seByH[kv.Key.Horizon] = se;
                nEffByH[kv.Key.Horizon] = nEff;
            }
        }
        return new CausalCompactAlphaTelemetrySnapshot(
            HorizonsTracked: _horizons.Length,
            SymbolsTracked: _symbols.Count,
            TotalMaturedUpdates: _totalEwlsUpdates,
            IgnoredFutureUpdates: _ignoredFutureUpdates,
            TotalEvaluations: _totalEwlsUpdates + _emittedCandidates + _lcbOrSilenceRejects + _costHurdleRejects + _rvGateRejects,
            WarmupRejects: _warmupRejects,
            FrictionToVolRejects: _frictionToVolRejects + _costHurdleRejects + _rvGateRejects,
            LcbRejects: _lcbOrSilenceRejects,
            EmittedCandidates: _emittedCandidates,
            InvalidInputRejects: _invalidInputRejects,
            SlopeBetaByHorizon: betaByH,
            StandardErrorByHorizon: seByH,
            EffectiveObsByHorizon: nEffByH,
            EmittedTrendCandidates: _emittedCandidates,
            EmittedContrarianCandidates: 0L,
            SlopeBetaByClassHorizon: betaByClass,
            StandardErrorByClassHorizon: seByClass,
            EffectiveObsByClassHorizon: nEffByClass,
            EmittedByClass: new Dictionary<string, long>(_emittedByClass, StringComparer.Ordinal));
    }

    private void EnqueuePendingLabel(
        SymbolState st,
        long openTimeUtcMs,
        int horizonHours,
        double entryMidDouble,
        double signalInput,
        double sigmaHorizon)
    {
        if (st.Pending.Count >= _config.MaxPendingLabelsPerSymbol)
            st.Pending.RemoveFirst();
        st.Pending.AddLast(new PendingLabel
        {
            OpenTimeUtcMs = openTimeUtcMs,
            HorizonHours = horizonHours,
            AssetClass = st.AssetClass,
            EntryMidDouble = entryMidDouble,
            SignalInput = signalInput,
            SigmaHorizon = sigmaHorizon,
        });
    }

    private void UpdateEwls(PepperstoneAssetClass assetClass, int horizonHours, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || horizonHours <= 0)
            return;
        if (!_ewls.TryGetValue((assetClass, horizonHours), out var state))
        {
            state = new Ewls1dState(_config.InitialResidualVariance);
            _ewls[(assetClass, horizonHours)] = state;
        }
        var omega = 1.0d / horizonHours;
        state.Update(x, y, omega, _config.PriorBeta0, _config.PriorLambda0);
        _totalEwlsUpdates++;
    }

    private bool TryGetEwlsEstimate(
        PepperstoneAssetClass assetClass,
        int horizonHours,
        out double betaHat,
        out double seBeta,
        out double nEff)
    {
        if (!_ewls.TryGetValue((assetClass, horizonHours), out var state))
        {
            betaHat = _config.PriorBeta0;
            seBeta = Math.Sqrt(_config.InitialResidualVariance / _config.PriorLambda0);
            nEff = 0.0d;
            return false;
        }
        (betaHat, seBeta, nEff) = state.Estimate(_config.PriorBeta0, _config.PriorLambda0, _config.InitialResidualVariance);
        return double.IsFinite(betaHat) && double.IsFinite(seBeta) && double.IsFinite(nEff);
    }

    private static bool TryComputeTrueCostBps(CausalRlsH1Bar bar, int direction, int horizonHours, out double trueCostBps)
    {
        trueCostBps = double.NaN;
        if (!double.IsFinite(bar.RoundTripCostBps) || bar.RoundTripCostBps < 0d)
            return false;
        var adverseSwapBps = bar.Financing.HasValue
            ? CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                direction,
                horizonHours,
                bar.CloseTimeUtcMs,
                bar.Financing.Value)
            : 0d;
        if (!double.IsFinite(adverseSwapBps) || adverseSwapBps < 0d)
            return false;
        var total = bar.RoundTripCostBps + adverseSwapBps;
        if (!double.IsFinite(total) || total < 0d)
            return false;
        trueCostBps = total;
        return true;
    }

    private double ComputeStopDistance(double sigma1h, int horizonHours, double stopScale)
    {
        var refH = Math.Min(horizonHours, _config.MaxStopHorizonRefHours);
        var sigmaStop = sigma1h * Math.Sqrt(refH);
        return Math.Clamp(
            _config.StopVolatilityMultiple * sigmaStop * stopScale,
            _config.MinStopFraction,
            _config.MaxStopFraction);
    }

    private void RecordEmission(PepperstoneAssetClass assetClass)
    {
        _emittedCandidates++;
        var key = assetClass.ToString();
        _emittedByClass[key] = _emittedByClass.GetValueOrDefault(key) + 1L;
    }

    private static string TimeframeForHorizon(int h) => "H" + h.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void ValidateConfigOrThrow(CausalMacroMicroConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        if (!Enum.IsDefined(typeof(MacroMicroArm), cfg.Arm))
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid MacroMicroArm.");
        if (cfg.ControlConfig is null)
            throw new ArgumentNullException(nameof(cfg), "ControlConfig must not be null.");

        var horizons = cfg.GetActiveHorizons();
        if (horizons is null || horizons.Count == 0)
            throw new ArgumentException("Active horizons must be non-empty.", nameof(cfg));
        var seen = new HashSet<int>();
        for (var i = 0; i < horizons.Count; i++)
        {
            if (horizons[i] <= 0 || horizons[i] > 240)
                throw new ArgumentOutOfRangeException(nameof(cfg), "All horizons must be in (0, 240].");
            if (!seen.Add(horizons[i]))
                throw new ArgumentException("Active horizons must not contain duplicates.", nameof(cfg));
        }

        if (cfg.ShortVolWindowBars < 4 || cfg.LongVolWindowBars <= cfg.ShortVolWindowBars)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid ShortVolWindowBars / LongVolWindowBars.");
        if (!double.IsFinite(cfg.MacroRatioEpsilon) || cfg.MacroRatioEpsilon < 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MacroRatioEpsilon must be finite and >= 0.");
        if (!double.IsFinite(cfg.PriorBeta0) || !double.IsFinite(cfg.PriorLambda0) || cfg.PriorLambda0 <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid EWLS prior.");
        if (!double.IsFinite(cfg.EffectiveTauCycles) || cfg.EffectiveTauCycles < 2.0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "EffectiveTauCycles must be >= 2.");
        if (!double.IsFinite(cfg.LcbZ) || cfg.LcbZ < 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "LcbZ must be finite and >= 0.");
        if (!double.IsFinite(cfg.MinEffectiveObsForLive) || cfg.MinEffectiveObsForLive < 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MinEffectiveObsForLive must be finite and >= 0.");
        if (!double.IsFinite(cfg.InitialResidualVariance) || cfg.InitialResidualVariance <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "InitialResidualVariance must be > 0.");
        if (!double.IsFinite(cfg.TargetClipZ) || cfg.TargetClipZ <= 0d || !double.IsFinite(cfg.TargetSigmaFloor) || cfg.TargetSigmaFloor <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid TargetClipZ / TargetSigmaFloor.");
        if (!double.IsFinite(cfg.CostHurdleMultiplierK) || cfg.CostHurdleMultiplierK < 1.0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "CostHurdleMultiplierK must be finite and >= 1.0.");
        if (!double.IsFinite(cfg.MaxFrictionToVolatilityRatio) || cfg.MaxFrictionToVolatilityRatio <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "MaxFrictionToVolatilityRatio must be > 0.");
        if (cfg.RvMedianWindowBars < 4 || cfg.MinRvHistoryBars < 2 || cfg.MinRvHistoryBars > cfg.RvMedianWindowBars)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid RvMedianWindowBars / MinRvHistoryBars.");
        if (!double.IsFinite(cfg.RvExpansionThreshold) || cfg.RvExpansionThreshold <= 1.0d ||
            !double.IsFinite(cfg.RvCompressionThreshold) || cfg.RvCompressionThreshold <= 0d || cfg.RvCompressionThreshold >= 1.0d ||
            !double.IsFinite(cfg.Arm3MinRvRelativeRatio) || cfg.Arm3MinRvRelativeRatio <= 0d)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid RV thresholds.");
        if (!double.IsFinite(cfg.StopVolatilityMultiple) || cfg.StopVolatilityMultiple <= 0d ||
            cfg.MaxStopHorizonRefHours < 1 ||
            !double.IsFinite(cfg.MinStopFraction) || cfg.MinStopFraction <= 0d ||
            !double.IsFinite(cfg.MaxStopFraction) || cfg.MaxStopFraction < cfg.MinStopFraction)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid stop configuration.");
        if (cfg.MaxHistoryBarsPerSymbol < cfg.LongVolWindowBars || cfg.MaxPendingLabelsPerSymbol < 1)
            throw new ArgumentOutOfRangeException(nameof(cfg), "Invalid buffer capacities.");
    }

    private sealed class PendingLabel
    {
        public long OpenTimeUtcMs;
        public int HorizonHours;
        public PepperstoneAssetClass AssetClass;
        public double EntryMidDouble;
        public double SignalInput;
        public double SigmaHorizon;
    }

    private sealed class Ewls1dState
    {
        private double _sxx;
        private double _sxy;
        private double _sumW;
        private double _residVar;

        public Ewls1dState(double initialResidualVariance)
        {
            _residVar = initialResidualVariance;
        }

        public void Decay(double gamma)
        {
            _sxx *= gamma;
            _sxy *= gamma;
            _sumW *= gamma;
        }

        public void Update(double x, double y, double weight, double priorBeta0, double priorLambda0)
        {
            var denomPrior = priorLambda0 + _sxx;
            var betaPrior = denomPrior > 1e-12d ? (priorLambda0 * priorBeta0 + _sxy) / denomPrior : priorBeta0;
            var resid = y - betaPrior * x;
            if (double.IsFinite(resid))
            {
                var alphaVar = Math.Clamp(weight / Math.Max(10.0d, _sumW + 10.0d), 0.001d, 0.10d);
                var updatedVar = (1.0d - alphaVar) * _residVar + alphaVar * resid * resid;
                if (double.IsFinite(updatedVar) && updatedVar > 1e-6d)
                    _residVar = Math.Clamp(updatedVar, 0.05d, 25.0d);
            }

            _sxx += weight * x * x;
            _sxy += weight * x * y;
            _sumW += weight;
        }

        public (double BetaHat, double SeBeta, double NEff) Estimate(double priorBeta0, double priorLambda0, double initialResidVar)
        {
            var denom = priorLambda0 + _sxx;
            if (!double.IsFinite(denom) || denom <= 1e-12d)
                return (priorBeta0, Math.Sqrt(initialResidVar / Math.Max(1e-9d, priorLambda0)), 0.0d);
            var betaHat = (priorLambda0 * priorBeta0 + _sxy) / denom;
            var seBeta = Math.Sqrt(Math.Max(1e-9d, _residVar) / denom);
            return (betaHat, seBeta, _sumW);
        }
    }

    private sealed class SymbolState
    {
        private readonly double[] _returns;
        private int _retHead;
        private int _retCount;

        private readonly double[] _rvRatios;
        private readonly double[] _rvScratch;
        private int _rvHead;
        private int _rvCount;

        public SymbolState(PepperstoneAssetClass assetClass, int maxReturns, int maxRvWindow)
        {
            AssetClass = assetClass;
            _returns = new double[maxReturns];
            _rvRatios = new double[maxRvWindow];
            _rvScratch = new double[maxRvWindow];
            Pending = new LinkedList<PendingLabel>();
        }

        public PepperstoneAssetClass AssetClass { get; }
        public LinkedList<PendingLabel> Pending { get; }
        public bool HasLastClose;
        public double LastCloseDouble;
        public long LastCloseTimeUtcMs = long.MinValue;

        public void AppendReturn(double r)
        {
            _returns[_retHead] = r;
            _retHead = (_retHead + 1) % _returns.Length;
            if (_retCount < _returns.Length) _retCount++;
        }

        public void AppendRvRatio(double ratio)
        {
            _rvRatios[_rvHead] = ratio;
            _rvHead = (_rvHead + 1) % _rvRatios.Length;
            if (_rvCount < _rvRatios.Length) _rvCount++;
        }

        public bool TryGetSigma1h(int shortWindow, out double sigma1h)
        {
            sigma1h = double.NaN;
            if (_retCount < shortWindow) return false;
            var s = ComputeWindowStd(shortWindow);
            if (!double.IsFinite(s) || s <= 1e-8d) return false;
            sigma1h = s;
            return true;
        }

        public bool TryGetVolatilityPair(int shortWindow, int longWindow, out double sigmaShort, out double sigmaLong)
        {
            sigmaShort = double.NaN;
            sigmaLong = double.NaN;
            if (_retCount < longWindow) return false;
            var sShort = ComputeWindowStd(shortWindow);
            var sLong = ComputeWindowStd(longWindow);
            if (!double.IsFinite(sShort) || sShort <= 1e-9d || !double.IsFinite(sLong) || sLong <= 1e-9d)
                return false;
            sigmaShort = sShort;
            sigmaLong = sLong;
            return true;
        }

        public bool TryGetRvCausalMedian(int minHistory, out double median)
        {
            median = double.NaN;
            if (_rvCount < minHistory) return false;
            var n = _rvCount;
            for (var i = 0; i < n; i++)
                _rvScratch[i] = _rvRatios[i];
            Array.Sort(_rvScratch, 0, n);
            median = (n & 1) == 1
                ? _rvScratch[n / 2]
                : 0.5d * (_rvScratch[n / 2 - 1] + _rvScratch[n / 2]);
            return double.IsFinite(median) && median > 0d;
        }

        private double ComputeWindowStd(int window)
        {
            var len = _returns.Length;
            var sum = 0.0d;
            var sumSq = 0.0d;
            for (var k = 1; k <= window; k++)
            {
                var idx = (_retHead - k + len) % len;
                var v = _returns[idx];
                sum += v;
                sumSq += v * v;
            }
            var mean = sum / window;
            var varVal = Math.Max(0.0d, (sumSq / window) - mean * mean);
            return Math.Sqrt(varVal);
        }
    }
}
