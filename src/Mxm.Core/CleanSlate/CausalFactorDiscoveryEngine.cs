// MXM Val 10 Phase A — Causal Factor Discovery Engine (Strictly Read-Only Observer, B5-Compliant).
//
// Design contract:
//  * Pure C# .NET 10 computation: zero external dependencies, zero LocalStorage, zero I/O,
//    zero DateTime.UtcNow, zero Random, zero hardcoded symbols/dates/capital.
//  * Strictly read-only observer: zero impact on trading decisions, ShadowReplay, HARD21, or accounting.
//  * Strictly causal (bit-exact zero look-ahead): all factors, EWMA z-scores, volatility, and
//    cross-sectional medians at decisionTimeUtcMs use ONLY bars with CloseTimeUtcMs <= decisionTimeUtcMs,
//    and z-score standardization uses prior EWMA mean/variance BEFORE observing bar t.
//  * B5-compliant export: contains ONLY aggregated statistics over (Factor, Horizon) pairs,
//    generic PepperstoneSymbolTaxonomy asset classes, and factor correlations — ZERO prices,
//    ZERO bars, ZERO individual timestamps, ZERO trade ledgers, ZERO individual symbol names.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core.CleanSlate;

public readonly record struct CausalFactorDiscoveryBar(
    string Symbol,
    string AssetClass,
    long OpenTimeUtcMs,
    long CloseTimeUtcMs,
    decimal OpenMid,
    decimal HighMid,
    decimal LowMid,
    decimal CloseMid,
    double SpreadBps,
    double CommissionBps,
    double SlippageBpsPerSide,
    CausalFinancingProfile? Financing = null);

public sealed record CausalFactorDiscoveryConfig
{
    public int MaxHistoryBarsPerSymbol { get; init; } = 512;
    public double EwmaAlpha { get; init; } = 1.0d / 168.0d;
    public int MinStandardizationSamples { get; init; } = 24;
    public double ActiveZThreshold { get; init; } = 1.0d;
    public double ZClip { get; init; } = 4.0d;
    public double HighCorrelationThreshold { get; init; } = 0.50d;
    public int MaxRankSamplesPerPair { get; init; } = 100_000;
    public int TopAssetClassPairsCount { get; init; } = 20;
    public IReadOnlyList<int> HorizonsHours { get; init; } = new[] { 4, 8, 16, 24, 48, 72 };
}

public sealed record CausalFactorPairReport(
    string FactorCode,
    string Family,
    int HorizonHours,
    int NObs,
    double NEff,
    double PearsonIc,
    double SpearmanIc,
    double IcTstatNw,
    double PValue,
    double QBh,
    double PHolm,
    int ActiveObs,
    double HitRate,
    double MeanGrossBps,
    double MeanSpreadBps,
    double MeanCommBps,
    double MeanSignedSwapBps,
    double MeanSlippageBps,
    double MeanTrueCostBps,
    double MeanNetBps,
    double NetTstatNw,
    double EstimatedCyclesPerWeek,
    double[] QuarterlyMeanNetBps,
    int ConsistentQuarters,
    double LowVolMeanNetBps,
    double HighVolMeanNetBps,
    double PositiveCarryMeanNetBps,
    double NegativeCarryMeanNetBps);

public sealed record CausalFactorAssetClassStats(
    string AssetClass,
    int ActiveObs,
    double HitRate,
    double MeanGrossBps,
    double MeanTrueCostBps,
    double MeanNetBps);

public sealed record CausalFactorAssetClassBreakdown(
    string FactorCode,
    string Family,
    int HorizonHours,
    double NetTstatNw,
    double QBh,
    IReadOnlyList<CausalFactorAssetClassStats> AssetClasses);

public sealed record CausalFactorCorrelationPair(
    string FactorA,
    string FactorB,
    double Correlation,
    int Samples);

public sealed record CausalFactorDiscoveryReport(
    string SchemaVersion,
    bool ReadOnlyObserver,
    bool B5AggregateOnly,
    int FactorCount,
    int HorizonCount,
    int PairCount,
    int EvalTimestampsObserved,
    int AssetClassesObserved,
    int IgnoredFutureBars,
    int InvalidBarsRejected,
    int NonMonotonicBarsRejected,
    int SurvivorsQBh05NetPos3Q,
    IReadOnlyList<CausalFactorPairReport> Pairs,
    IReadOnlyList<CausalFactorAssetClassBreakdown> PerAssetClassTopPairs,
    IReadOnlyList<CausalFactorCorrelationPair> HighCorrelationPairs);

public sealed class CausalFactorDiscoveryEngine
{
    public const long HourMs = 3_600_000L;
    public const int FactorCount = 20;

    public static readonly (string Code, string Family)[] FactorSpecs =
    {
        ("carry_net_bps", "Carry"),
        ("carry_dir_sign", "Carry"),
        ("tsmom_2d", "MultiDayTrend"),
        ("tsmom_5d", "MultiDayTrend"),
        ("tsmom_10d", "MultiDayTrend"),
        ("tsmom_20d", "MultiDayTrend"),
        ("mr_4h", "MeanReversion"),
        ("mr_12h", "MeanReversion"),
        ("mr_24h", "MeanReversion"),
        ("ema_dev_24h", "MeanReversion"),
        ("donchian_24h", "BreakoutVol"),
        ("donchian_72h", "BreakoutVol"),
        ("vol_comp_breakout", "BreakoutVol"),
        ("clv_bar_pressure", "BreakoutVol"),
        ("utc_session_sin", "SessionUtc"),
        ("utc_session_cos", "SessionUtc"),
        ("overlap_momentum", "SessionUtc"),
        ("xs_rel_strength_24h", "CrossMarket"),
        ("xs_rel_strength_120h", "CrossMarket"),
        ("micro_efficiency_dir", "Microstructure"),
    };

    private static readonly double[] TodSin = BuildTrigTable(Math.Sin);
    private static readonly double[] TodCos = BuildTrigTable(Math.Cos);

    private readonly CausalFactorDiscoveryConfig _config;
    private readonly int[] _horizons;
    private readonly Dictionary<string, SymbolState> _symbols = new(StringComparer.Ordinal);
    private readonly HashSet<string> _assetClassesSeen = new(StringComparer.Ordinal);
    private readonly EwmaStat _pooledCarryStat = new();

    // Pair-level accumulators [factorIdx, horizonIdx]
    private readonly PairAccumulator[,] _pairs;

    // 20x20 factor correlation accumulators
    private readonly int[,] _corrN = new int[FactorCount, FactorCount];
    private readonly double[,] _corrSumX = new double[FactorCount, FactorCount];
    private readonly double[,] _corrSumY = new double[FactorCount, FactorCount];
    private readonly double[,] _corrSumXX = new double[FactorCount, FactorCount];
    private readonly double[,] _corrSumYY = new double[FactorCount, FactorCount];
    private readonly double[,] _corrSumXY = new double[FactorCount, FactorCount];

    private int _evalStepIndex;
    private long _firstEvalCloseMs = long.MaxValue;
    private long _lastEvalCloseMs = long.MinValue;
    private int _ignoredFutureBars;
    private int _invalidBarsRejected;
    private int _nonMonotonicBarsRejected;

    public static bool IsValidConfig(CausalFactorDiscoveryConfig? cfg)
    {
        if (cfg is null) return false;
        if (cfg.MaxHistoryBarsPerSymbol < 4) return false;
        if (!double.IsFinite(cfg.EwmaAlpha) || cfg.EwmaAlpha <= 0d || cfg.EwmaAlpha >= 1.0d) return false;
        if (cfg.MinStandardizationSamples < 2) return false;
        if (!double.IsFinite(cfg.ActiveZThreshold) || cfg.ActiveZThreshold <= 0d) return false;
        if (!double.IsFinite(cfg.ZClip) || cfg.ZClip <= 0d) return false;
        if (!double.IsFinite(cfg.HighCorrelationThreshold) || cfg.HighCorrelationThreshold <= 0d || cfg.HighCorrelationThreshold > 1.0d) return false;
        if (cfg.MaxRankSamplesPerPair < 2) return false;
        if (cfg.TopAssetClassPairsCount < 1) return false;
        if (cfg.HorizonsHours is null || cfg.HorizonsHours.Count == 0) return false;
        var seen = new HashSet<int>();
        foreach (var h in cfg.HorizonsHours)
        {
            if (h <= 0 || h > 720) return false;
            if (!seen.Add(h)) return false;
        }
        return true;
    }

    public CausalFactorDiscoveryEngine(CausalFactorDiscoveryConfig? config = null)
    {
        _config = config ?? new CausalFactorDiscoveryConfig();
        if (!IsValidConfig(_config))
            throw new ArgumentOutOfRangeException(nameof(config), "Invalid CausalFactorDiscoveryConfig.");

        _horizons = _config.HorizonsHours.OrderBy(h => h).ToArray();
        _pairs = new PairAccumulator[FactorCount, _horizons.Length];
        for (var f = 0; f < FactorCount; f++)
            for (var h = 0; h < _horizons.Length; h++)
                _pairs[f, h] = new PairAccumulator(_config.MaxRankSamplesPerPair);
    }

    public int IgnoredFutureBars => _ignoredFutureBars;
    public int InvalidBarsRejected => _invalidBarsRejected;
    public int NonMonotonicBarsRejected => _nonMonotonicBarsRejected;
    public IReadOnlyList<int> HorizonsHours => _horizons;

    private sealed class EwmaStat
    {
        public int Count;
        public double Mean;
        public double Var = 1.0d;
    }

    private sealed class PendingObs
    {
        public required long OpenTimeUtcMs { get; init; }
        public required int HorizonIndex { get; init; }
        public required int HorizonHours { get; init; }
        public required int EvalStep { get; init; }
        public required decimal EntryMid { get; init; }
        public required double EntrySpreadBps { get; init; }
        public required double EntryCommBps { get; init; }
        public required double SlippageBpsPerSide { get; init; }
        public required double Sigma1h { get; init; }
        public required string AssetClass { get; init; }
        public required bool IsHighVol { get; init; }
        public required CausalFinancingProfile? Financing { get; init; }
        public required double[] ZFactors { get; init; }
    }

    private sealed class SymbolState
    {
        public readonly List<CausalFactorDiscoveryBar> Bars = new(520);
        public readonly LinkedList<PendingObs> Pending = new();
        public readonly EwmaStat[] FactorStats = BuildFactorStats();
        public readonly long[,] LastNonOverlapEntryMs;
        public long LastCloseTimeUtcMs = long.MinValue;
        public bool HasEwmaSpread;
        public double EwmaSpreadBps;
        public bool HasEma24;
        public double Ema24;
        public bool HasAtr24;
        public double Atr24;

        public SymbolState(int horizonCount)
        {
            LastNonOverlapEntryMs = new long[FactorCount, horizonCount];
            for (var f = 0; f < FactorCount; f++)
                for (var h = 0; h < horizonCount; h++)
                    LastNonOverlapEntryMs[f, h] = long.MinValue;
        }

        private static EwmaStat[] BuildFactorStats()
        {
            var arr = new EwmaStat[FactorCount];
            for (var i = 0; i < FactorCount; i++)
                arr[i] = new EwmaStat();
            return arr;
        }
    }

    private sealed class EconAccum
    {
        public int Count;
        public int Wins;
        public double SumGross;
        public double SumSpread;
        public double SumComm;
        public double SumSignedSwap;
        public double SumSlip;
        public double SumTrueCost;
        public double SumNet;

        public void Add(double gross, double spread, double comm, double signedSwap, double slip, double trueCost, double net)
        {
            Count++;
            if (net > 0d) Wins++;
            SumGross += gross;
            SumSpread += spread;
            SumComm += comm;
            SumSignedSwap += signedSwap;
            SumSlip += slip;
            SumTrueCost += trueCost;
            SumNet += net;
        }
    }

    private sealed class StepSum
    {
        public double Sum;
        public int Count;
    }

    private sealed class PairAccumulator
    {
        private readonly int _maxRankSamples;
        public int NObs;
        public double SumZ;
        public double SumY;
        public double SumZZ;
        public double SumYY;
        public double SumZY;
        public readonly List<float> RankZ = new();
        public readonly List<float> RankY = new();
        public readonly Dictionary<int, StepSum> IcByStep = new();
        public readonly Dictionary<int, StepSum> NetByStep = new();
        public readonly EconAccum Active = new();
        public readonly EconAccum LowVol = new();
        public readonly EconAccum HighVol = new();
        public readonly EconAccum PosCarry = new();
        public readonly EconAccum NegCarry = new();
        public readonly Dictionary<string, EconAccum> ByAssetClass = new(StringComparer.Ordinal);
        public int NonOverlappingCycles;

        public PairAccumulator(int maxRankSamples)
        {
            _maxRankSamples = Math.Max(100, maxRankSamples);
        }

        public void AddIcSample(int step, double z, double normRet)
        {
            NObs++;
            SumZ += z;
            SumY += normRet;
            SumZZ += z * z;
            SumYY += normRet * normRet;
            SumZY += z * normRet;

            if (RankZ.Count < _maxRankSamples)
            {
                RankZ.Add((float)z);
                RankY.Add((float)normRet);
            }
            else
            {
                // Deterministic stride replacement (zero Random) so large streams stay bounded and reproducible.
                var idx = (int)((long)NObs * 2654435761L % _maxRankSamples);
                if (idx < 0) idx = -idx;
                RankZ[idx] = (float)z;
                RankY[idx] = (float)normRet;
            }

            if (!IcByStep.TryGetValue(step, out var st))
            {
                st = new StepSum();
                IcByStep[step] = st;
            }
            st.Sum += z * normRet;
            st.Count++;
        }

        public void AddActiveSample(
            int step,
            string assetClass,
            bool isHighVol,
            double gross,
            double spread,
            double comm,
            double signedSwap,
            double slip,
            double trueCost,
            double net,
            bool isNewNonOverlappingCycle)
        {
            Active.Add(gross, spread, comm, signedSwap, slip, trueCost, net);
            if (isNewNonOverlappingCycle)
                NonOverlappingCycles++;

            if (isHighVol)
                HighVol.Add(gross, spread, comm, signedSwap, slip, trueCost, net);
            else
                LowVol.Add(gross, spread, comm, signedSwap, slip, trueCost, net);

            if (signedSwap >= 0d)
                PosCarry.Add(gross, spread, comm, signedSwap, slip, trueCost, net);
            else
                NegCarry.Add(gross, spread, comm, signedSwap, slip, trueCost, net);

            if (!ByAssetClass.TryGetValue(assetClass, out var ac))
            {
                ac = new EconAccum();
                ByAssetClass[assetClass] = ac;
            }
            ac.Add(gross, spread, comm, signedSwap, slip, trueCost, net);

            if (!NetByStep.TryGetValue(step, out var st))
            {
                st = new StepSum();
                NetByStep[step] = st;
            }
            st.Sum += net;
            st.Count++;
        }
    }

    public void OnTimestampClosed(
        long decisionTimeUtcMs,
        IReadOnlyList<CausalFactorDiscoveryBar> closedBars,
        bool isEvaluationWindow = true)
    {
        if (closedBars is null || closedBars.Count == 0)
            return;

        var validBars = new List<CausalFactorDiscoveryBar>(closedBars.Count);
        for (var i = 0; i < closedBars.Count; i++)
        {
            var b = closedBars[i];
            if (b.CloseTimeUtcMs > decisionTimeUtcMs)
            {
                _ignoredFutureBars++;
                continue;
            }
            if (string.IsNullOrWhiteSpace(b.Symbol) ||
                b.CloseTimeUtcMs <= b.OpenTimeUtcMs ||
                b.OpenMid <= 0m || b.HighMid <= 0m || b.LowMid <= 0m || b.CloseMid <= 0m ||
                b.HighMid < b.LowMid ||
                !double.IsFinite(b.SpreadBps) || b.SpreadBps < 0d ||
                !double.IsFinite(b.CommissionBps) || b.CommissionBps < 0d ||
                !double.IsFinite(b.SlippageBpsPerSide) || b.SlippageBpsPerSide < 0d)
            {
                _invalidBarsRejected++;
                continue;
            }
            validBars.Add(b);
        }

        if (validBars.Count == 0)
            return;

        // Deterministic sort by (Symbol, CloseTimeUtcMs) for permutation invariance.
        validBars.Sort(static (a, b) =>
        {
            var cmp = string.Compare(a.Symbol, b.Symbol, StringComparison.Ordinal);
            return cmp != 0 ? cmp : a.CloseTimeUtcMs.CompareTo(b.CloseTimeUtcMs);
        });

        var fresh = new List<(CausalFactorDiscoveryBar Bar, SymbolState State, string AssetClass, double PriorEwmaSpread, double Ema24, double Atr24)>(validBars.Count);

        for (var i = 0; i < validBars.Count; i++)
        {
            var bar = validBars[i];
            if (!_symbols.TryGetValue(bar.Symbol, out var state))
            {
                state = new SymbolState(_horizons.Length);
                _symbols[bar.Symbol] = state;
            }
            if (bar.CloseTimeUtcMs <= state.LastCloseTimeUtcMs)
            {
                _nonMonotonicBarsRejected++;
                continue;
            }

            // Step 1: Mature eligible pending observations strictly at/before decisionTimeUtcMs.
            var node = state.Pending.First;
            while (node is not null)
            {
                var next = node.Next;
                var p = node.Value;
                var maturityMs = p.OpenTimeUtcMs + p.HorizonHours * HourMs;
                if (bar.CloseTimeUtcMs >= maturityMs && maturityMs <= decisionTimeUtcMs)
                {
                    MatureObservation(state, p, bar);
                    state.Pending.Remove(node);
                }
                node = next;
            }

            // Step 2: Capture prior causal EWMA spread before updating with bar t.
            var priorEwmaSpread = state.HasEwmaSpread ? state.EwmaSpreadBps : bar.SpreadBps;
            state.EwmaSpreadBps = state.HasEwmaSpread
                ? (1.0d - _config.EwmaAlpha) * state.EwmaSpreadBps + _config.EwmaAlpha * bar.SpreadBps
                : bar.SpreadBps;
            state.HasEwmaSpread = true;

            // Step 3: Update causal EMA24 & ATR24.
            var closeD = (double)bar.CloseMid;
            var highD = (double)bar.HighMid;
            var lowD = (double)bar.LowMid;
            var prevCloseD = state.Bars.Count > 0 ? (double)state.Bars[^1].CloseMid : closeD;
            var tr = Math.Max(highD - lowD, Math.Max(Math.Abs(highD - prevCloseD), Math.Abs(lowD - prevCloseD)));
            if (!double.IsFinite(tr) || tr < 0d) tr = 0d;

            const double emaAlpha24 = 2.0d / 25.0d;
            state.Ema24 = state.HasEma24 ? emaAlpha24 * closeD + (1.0d - emaAlpha24) * state.Ema24 : closeD;
            state.HasEma24 = true;

            const double atrAlpha24 = 1.0d / 24.0d;
            state.Atr24 = state.HasAtr24 ? atrAlpha24 * tr + (1.0d - atrAlpha24) * state.Atr24 : tr;
            state.HasAtr24 = true;

            // Append bar to circular history buffer.
            state.Bars.Add(bar);
            if (state.Bars.Count > _config.MaxHistoryBarsPerSymbol)
                state.Bars.RemoveRange(0, state.Bars.Count - _config.MaxHistoryBarsPerSymbol);
            state.LastCloseTimeUtcMs = bar.CloseTimeUtcMs;

            var assetClass = string.IsNullOrWhiteSpace(bar.AssetClass)
                ? PepperstoneSymbolTaxonomy.Classify(bar.Symbol).AssetClassName
                : bar.AssetClass.Trim().ToUpperInvariant();
            _assetClassesSeen.Add(assetClass);

            fresh.Add((bar, state, assetClass, priorEwmaSpread, state.Ema24, state.Atr24));
        }

        if (fresh.Count == 0)
            return;

        // Cross-sectional quantities computed strictly from current closed bars at decisionTimeUtcMs.
        var xs24List = new List<double>(fresh.Count);
        var xs120List = new List<double>(fresh.Count);
        var vol24List = new List<double>(fresh.Count);
        var perFreshMeta = new (double Sigma1h24, double Sigma24h, double Ret24Norm, double Ret120Norm)[fresh.Count];

        for (var i = 0; i < fresh.Count; i++)
        {
            var bars = fresh[i].State.Bars;
            var s24 = ComputeReturnStd(bars, 24);
            var sigma24h = s24 * Math.Sqrt(24.0d);
            var r24Norm = bars.Count > 24 ? ComputeSimpleReturn(bars, 24) / Math.Max(sigma24h, 1e-5d) : double.NaN;
            var s120 = ComputeReturnStd(bars, 120);
            var r120Norm = bars.Count > 120 ? ComputeSimpleReturn(bars, 120) / Math.Max(s120 * Math.Sqrt(120.0d), 1e-5d) : double.NaN;

            perFreshMeta[i] = (s24, sigma24h, r24Norm, r120Norm);
            if (double.IsFinite(r24Norm)) xs24List.Add(r24Norm);
            if (double.IsFinite(r120Norm)) xs120List.Add(r120Norm);
            if (double.IsFinite(sigma24h)) vol24List.Add(sigma24h);
        }

        var xs24Median = ComputeMedian(xs24List);
        var xs120Median = ComputeMedian(xs120List);
        var vol24Median = ComputeMedian(vol24List);

        var currentEvalStep = _evalStepIndex;
        if (isEvaluationWindow)
        {
            _evalStepIndex++;
            if (decisionTimeUtcMs < _firstEvalCloseMs) _firstEvalCloseMs = decisionTimeUtcMs;
            if (decisionTimeUtcMs > _lastEvalCloseMs) _lastEvalCloseMs = decisionTimeUtcMs;
        }

        var hourUtc = (int)(((decisionTimeUtcMs / HourMs) % 24L + 24L) % 24L);

        // Step 4: Compute raw factors, standardize strictly causally (prior EWMA), update EWMA, and enqueue pending obs.
        for (var i = 0; i < fresh.Count; i++)
        {
            var (bar, state, assetClass, priorEwmaSpread, ema24, atr24) = fresh[i];
            var (s24, sigma24h, r24Norm, r120Norm) = perFreshMeta[i];
            var bars = state.Bars;

            var raw = ComputeRawFactors(
                bar, bars, s24, sigma24h, r24Norm, r120Norm,
                xs24Median, xs120Median, priorEwmaSpread, ema24, atr24, hourUtc);

            var z = new double[FactorCount];
            for (var f = 0; f < FactorCount; f++)
            {
                var v = raw[f];
                if (!double.IsFinite(v))
                {
                    z[f] = double.NaN;
                    continue;
                }

                if (f == 1)
                {
                    // carry_dir_sign is already discrete in {-1, 0, +1}; preserve sign without per-symbol demeaning.
                    z[f] = Math.Clamp(v, -_config.ZClip, _config.ZClip);
                }
                else if (f == 0)
                {
                    // carry_net_bps: pooled cross-sectional causal EWMA so positive vs negative carry symbols keep sign.
                    z[f] = StandardizeAndUpdateCausal(_pooledCarryStat, v);
                }
                else
                {
                    z[f] = StandardizeAndUpdateCausal(state.FactorStats[f], v);
                }
            }

            if (!isEvaluationWindow)
                continue;

            // Update 20x20 factor correlation matrix on standardized z-scores in evaluation window.
            for (var a = 0; a < FactorCount; a++)
            {
                var za = z[a];
                if (!double.IsFinite(za)) continue;
                for (var bIdx = a + 1; bIdx < FactorCount; bIdx++)
                {
                    var zb = z[bIdx];
                    if (!double.IsFinite(zb)) continue;
                    _corrN[a, bIdx]++;
                    _corrSumX[a, bIdx] += za;
                    _corrSumY[a, bIdx] += zb;
                    _corrSumXX[a, bIdx] += za * za;
                    _corrSumYY[a, bIdx] += zb * zb;
                    _corrSumXY[a, bIdx] += za * zb;
                }
            }

            var isHighVol = double.IsFinite(sigma24h) && double.IsFinite(vol24Median) && sigma24h >= vol24Median;
            for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
            {
                state.Pending.AddLast(new PendingObs
                {
                    OpenTimeUtcMs = decisionTimeUtcMs,
                    HorizonIndex = hIdx,
                    HorizonHours = _horizons[hIdx],
                    EvalStep = currentEvalStep,
                    EntryMid = bar.CloseMid,
                    EntrySpreadBps = bar.SpreadBps,
                    EntryCommBps = bar.CommissionBps,
                    SlippageBpsPerSide = bar.SlippageBpsPerSide,
                    Sigma1h = s24,
                    AssetClass = assetClass,
                    IsHighVol = isHighVol,
                    Financing = bar.Financing,
                    ZFactors = z,
                });
            }
        }
    }

    private double StandardizeAndUpdateCausal(EwmaStat stat, double raw)
    {
        double z;
        if (stat.Count >= _config.MinStandardizationSamples)
        {
            var std = Math.Sqrt(Math.Max(stat.Var, 1e-12d));
            z = std > 1e-6d
                ? Math.Clamp((raw - stat.Mean) / std, -_config.ZClip, _config.ZClip)
                : 0d;
        }
        else
        {
            z = double.NaN;
        }

        // Causal EWMA update AFTER computing z using prior mean & variance.
        if (stat.Count == 0)
        {
            stat.Mean = raw;
            stat.Var = 1.0d;
            stat.Count = 1;
        }
        else
        {
            var alpha = _config.EwmaAlpha;
            var delta = raw - stat.Mean;
            stat.Mean += alpha * delta;
            stat.Var = (1.0d - alpha) * (stat.Var + alpha * delta * delta);
            if (!double.IsFinite(stat.Var) || stat.Var < 1e-12d)
                stat.Var = 1e-12d;
            stat.Count++;
        }

        return z;
    }

    private void MatureObservation(SymbolState state, PendingObs p, CausalFactorDiscoveryBar closeBar)
    {
        var retFrac = SafeRelativeReturn(closeBar.CloseMid, p.EntryMid);
        if (!double.IsFinite(retFrac))
            return;

        var grossBpsLong = retFrac * 10_000.0d;
        var sigmaH = Math.Max(p.Sigma1h * Math.Sqrt(p.HorizonHours), 1e-4d);
        var normRet = retFrac / sigmaH;
        if (!double.IsFinite(normRet))
            return;

        var spreadBps = 0.5d * (p.EntrySpreadBps + closeBar.SpreadBps);
        var commBps = p.EntryCommBps;
        var slipBps = 2.0d * p.SlippageBpsPerSide;

        var swapLongBps = 0d;
        var swapShortBps = 0d;
        if (p.Financing.HasValue)
        {
            var sl = CausalFinancingCostEstimator.EstimateSignedSwapBps(1, p.HorizonHours, p.OpenTimeUtcMs, p.Financing.Value);
            var ss = CausalFinancingCostEstimator.EstimateSignedSwapBps(-1, p.HorizonHours, p.OpenTimeUtcMs, p.Financing.Value);
            swapLongBps = double.IsFinite(sl) ? sl : 0d;
            swapShortBps = double.IsFinite(ss) ? ss : 0d;
        }

        var hIdx = p.HorizonIndex;
        var horizonMs = p.HorizonHours * HourMs;
        for (var f = 0; f < FactorCount; f++)
        {
            var zf = p.ZFactors[f];
            if (!double.IsFinite(zf))
                continue;

            var acc = _pairs[f, hIdx];
            acc.AddIcSample(p.EvalStep, zf, normRet);

            if (Math.Abs(zf) >= _config.ActiveZThreshold)
            {
                var dir = zf > 0d ? 1 : -1;
                var gross = dir * grossBpsLong;
                var signedSwap = dir > 0 ? swapLongBps : swapShortBps;
                var adverseSwap = Math.Max(0d, -signedSwap);
                var trueCost = spreadBps + commBps + slipBps + adverseSwap;
                var net = gross - trueCost;
                if (!double.IsFinite(net))
                    continue;

                var lastEntry = state.LastNonOverlapEntryMs[f, hIdx];
                var isNewCycle = lastEntry == long.MinValue || p.OpenTimeUtcMs >= lastEntry + horizonMs;
                if (isNewCycle)
                    state.LastNonOverlapEntryMs[f, hIdx] = p.OpenTimeUtcMs;

                acc.AddActiveSample(
                    p.EvalStep, p.AssetClass, p.IsHighVol,
                    gross, spreadBps, commBps, signedSwap, slipBps, trueCost, net,
                    isNewCycle);
            }
        }
    }

    private double[] ComputeRawFactors(
        CausalFactorDiscoveryBar bar,
        List<CausalFactorDiscoveryBar> bars,
        double s24,
        double sigma24h,
        double r24Norm,
        double r120Norm,
        double xs24Median,
        double xs120Median,
        double priorEwmaSpread,
        double ema24,
        double atr24,
        int hourUtc)
    {
        var raw = new double[FactorCount];
        for (var i = 0; i < FactorCount; i++) raw[i] = double.NaN;

        var n = bars.Count;

        // 0-1: Carry & Swap
        if (bar.Financing.HasValue)
        {
            var swL = bar.Financing.Value.SwapLongBpsPerDay;
            var swS = bar.Financing.Value.SwapShortBpsPerDay;
            if (double.IsFinite(swL) && double.IsFinite(swS))
            {
                var volBps24 = Math.Max(sigma24h * 10_000.0d, 1.0d);
                raw[0] = (swL - swS) / volBps24;

                if (swL > 0d && swL > swS) raw[1] = 1.0d;
                else if (swS > 0d && swS > swL) raw[1] = -1.0d;
                else if (Math.Abs(swL - swS) > 0.5d) raw[1] = swL > swS ? 1.0d : -1.0d;
                else raw[1] = 0d;
            }
        }

        // 2-5: Multi-Day Trend (TSMOM 2d, 5d, 10d, 20d)
        if (n > 48)
        {
            var s48 = ComputeReturnStd(bars, 48);
            raw[2] = ComputeSimpleReturn(bars, 48) / Math.Max(s48 * Math.Sqrt(48.0d), 1e-5d);
        }
        if (n > 120)
        {
            var s120 = ComputeReturnStd(bars, 120);
            raw[3] = ComputeSimpleReturn(bars, 120) / Math.Max(s120 * Math.Sqrt(120.0d), 1e-5d);
        }
        if (n > 240)
        {
            var s240 = ComputeReturnStd(bars, 240);
            raw[4] = ComputeSimpleReturn(bars, 240) / Math.Max(s240 * Math.Sqrt(240.0d), 1e-5d);
        }
        if (n > 480)
        {
            var s480 = ComputeReturnStd(bars, 480);
            raw[5] = ComputeSimpleReturn(bars, 480) / Math.Max(s480 * Math.Sqrt(480.0d), 1e-5d);
        }

        // 6-9: Mean-Reversion (4h, 12h, 24h, EMA24 deviation)
        if (n > 4)
            raw[6] = -ComputeSimpleReturn(bars, 4) / Math.Max(s24 * 2.0d, 1e-5d);
        if (n > 12)
            raw[7] = -ComputeSimpleReturn(bars, 12) / Math.Max(s24 * Math.Sqrt(12.0d), 1e-5d);
        if (n > 24)
        {
            var s72 = ComputeReturnStd(bars, 72);
            raw[8] = -ComputeSimpleReturn(bars, 24) / Math.Max(s72 * Math.Sqrt(24.0d), 1e-5d);
        }
        if (n >= 24)
        {
            var closeD = (double)bar.CloseMid;
            raw[9] = -(closeD - ema24) / Math.Max(atr24, 1e-8d);
        }

        // 10-13: Breakout & Vol (Donchian 24h/72h, Vol-compression breakout, CLV)
        if (n >= 24)
            raw[10] = ComputeDonchianPosition(bars, 24);
        if (n >= 72)
            raw[11] = ComputeDonchianPosition(bars, 72);
        if (n > 120)
        {
            var s12 = ComputeReturnStd(bars, 12);
            var s120 = ComputeReturnStd(bars, 120);
            var compressed = s120 > 1e-6d && (s12 / s120) < 0.70d ? 1.0d : 0.0d;
            var r4 = ComputeSimpleReturn(bars, 4);
            raw[12] = compressed * Math.Tanh(r4 / Math.Max(s12 * 2.0d, 1e-5d));
        }
        {
            var highD = (double)bar.HighMid;
            var lowD = (double)bar.LowMid;
            var closeD = (double)bar.CloseMid;
            var rng = highD - lowD;
            raw[13] = double.IsFinite(rng) && rng > 1e-8d
                ? Math.Clamp((2.0d * closeD - highD - lowD) / rng, -1.0d, 1.0d)
                : 0d;
        }

        // 14-16: Session UTC (cyclic sin/cos + overlap momentum UTC 12..16)
        raw[14] = TodSin[hourUtc];
        raw[15] = TodCos[hourUtc];
        if (n > 4)
        {
            var inOverlap = hourUtc is >= 12 and <= 16 ? 1.0d : 0.0d;
            var r4 = ComputeSimpleReturn(bars, 4);
            var mag = Math.Min(Math.Abs(r4) / Math.Max(s24 * 2.0d, 1e-5d), 3.0d);
            raw[16] = inOverlap * Math.Sign(r4) * mag;
        }

        // 17-18: Cross-Market relative strength (24h & 120h)
        if (double.IsFinite(r24Norm) && double.IsFinite(xs24Median))
            raw[17] = r24Norm - xs24Median;
        if (double.IsFinite(r120Norm) && double.IsFinite(xs120Median))
            raw[18] = r120Norm - xs120Median;

        // 19: Microstructure efficiency filtered by causal liquidity & cost/vol ratio
        {
            var openD = (double)bar.OpenMid;
            var closeD = (double)bar.CloseMid;
            var highD = (double)bar.HighMid;
            var lowD = (double)bar.LowMid;
            var rng = highD - lowD;
            var body = closeD - openD;
            var eff = double.IsFinite(rng) && rng > 1e-8d ? Math.Clamp(Math.Abs(body) / rng, 0d, 1d) : 0d;
            var liquidOk = bar.SpreadBps <= 2.0d * Math.Max(priorEwmaSpread, 1e-6d);
            var costBps = bar.SpreadBps + bar.CommissionBps + 2.0d * bar.SlippageBpsPerSide;
            var costVolOk = costBps / Math.Max(sigma24h * 10_000.0d, 1.0d) <= 0.25d;
            raw[19] = (liquidOk && costVolOk) ? Math.Sign(body) * eff : 0d;
        }

        return raw;
    }

    public CausalFactorDiscoveryReport BuildReport()
    {
        var totalPairs = FactorCount * _horizons.Length;
        var rawReports = new List<(CausalFactorPairReport Report, int FactorIdx, int HorizonIdx)>(totalPairs);

        var evalWeeks = (_firstEvalCloseMs < _lastEvalCloseMs)
            ? Math.Max(1.0d / 7.0d, (_lastEvalCloseMs - _firstEvalCloseMs) / (168.0d * HourMs))
            : Math.Max(1.0d / 7.0d, _evalStepIndex / 168.0d);

        var minEvalStep = 0;
        var maxEvalStep = Math.Max(0, _evalStepIndex - 1);

        for (var f = 0; f < FactorCount; f++)
        {
            var (code, family) = FactorSpecs[f];
            for (var hIdx = 0; hIdx < _horizons.Length; hIdx++)
            {
                var h = _horizons[hIdx];
                var acc = _pairs[f, hIdx];

                var pearsonIc = ComputePearson(acc.NObs, acc.SumZ, acc.SumY, acc.SumZZ, acc.SumYY, acc.SumZY);
                var spearmanIc = ComputeSpearman(acc.RankZ, acc.RankY);
                var (icTstatNw, tStepsIc) = ComputeNeweyWestTstat(acc.IcByStep, h - 1);
                var nEff = tStepsIc > 0 ? (double)tStepsIc / h : 0d;
                var pVal = TwoSidedNormalPValue(icTstatNw);

                var (netTstatNw, _) = ComputeNeweyWestTstat(acc.NetByStep, h - 1);
                var activeN = acc.Active.Count;
                var hitRate = activeN > 0 ? (double)acc.Active.Wins / activeN : 0d;
                var meanGross = activeN > 0 ? acc.Active.SumGross / activeN : 0d;
                var meanSpread = activeN > 0 ? acc.Active.SumSpread / activeN : 0d;
                var meanComm = activeN > 0 ? acc.Active.SumComm / activeN : 0d;
                var meanSwap = activeN > 0 ? acc.Active.SumSignedSwap / activeN : 0d;
                var meanSlip = activeN > 0 ? acc.Active.SumSlip / activeN : 0d;
                var meanTrueCost = activeN > 0 ? acc.Active.SumTrueCost / activeN : 0d;
                var meanNet = activeN > 0 ? acc.Active.SumNet / activeN : 0d;
                var cyclesPerWeek = acc.NonOverlappingCycles / evalWeeks;

                var (quarterlyNet, consistentQ) = ComputeQuarterlyNet(acc.NetByStep, minEvalStep, maxEvalStep);

                var lowVolNet = acc.LowVol.Count > 0 ? acc.LowVol.SumNet / acc.LowVol.Count : 0d;
                var highVolNet = acc.HighVol.Count > 0 ? acc.HighVol.SumNet / acc.HighVol.Count : 0d;
                var posCarryNet = acc.PosCarry.Count > 0 ? acc.PosCarry.SumNet / acc.PosCarry.Count : 0d;
                var negCarryNet = acc.NegCarry.Count > 0 ? acc.NegCarry.SumNet / acc.NegCarry.Count : 0d;

                var rpt = new CausalFactorPairReport(
                    FactorCode: code,
                    Family: family,
                    HorizonHours: h,
                    NObs: acc.NObs,
                    NEff: Round4(nEff),
                    PearsonIc: Round6(pearsonIc),
                    SpearmanIc: Round6(spearmanIc),
                    IcTstatNw: Round4(icTstatNw),
                    PValue: Round6(pVal),
                    QBh: 1.0d,
                    PHolm: 1.0d,
                    ActiveObs: activeN,
                    HitRate: Round4(hitRate),
                    MeanGrossBps: Round4(meanGross),
                    MeanSpreadBps: Round4(meanSpread),
                    MeanCommBps: Round4(meanComm),
                    MeanSignedSwapBps: Round4(meanSwap),
                    MeanSlippageBps: Round4(meanSlip),
                    MeanTrueCostBps: Round4(meanTrueCost),
                    MeanNetBps: Round4(meanNet),
                    NetTstatNw: Round4(netTstatNw),
                    EstimatedCyclesPerWeek: Round4(cyclesPerWeek),
                    QuarterlyMeanNetBps: quarterlyNet,
                    ConsistentQuarters: consistentQ,
                    LowVolMeanNetBps: Round4(lowVolNet),
                    HighVolMeanNetBps: Round4(highVolNet),
                    PositiveCarryMeanNetBps: Round4(posCarryNet),
                    NegativeCarryMeanNetBps: Round4(negCarryNet));

                rawReports.Add((rpt, f, hIdx));
            }
        }

        // Multiple-testing correction across all M = 120 (Factor, Horizon) pairs: BH-FDR & Holm-Bonferroni.
        var m = rawReports.Count;
        var order = Enumerable.Range(0, m)
            .OrderBy(i => rawReports[i].Report.PValue)
            .ThenBy(i => rawReports[i].FactorIdx)
            .ThenBy(i => rawReports[i].HorizonIdx)
            .ToArray();

        var qBhArr = new double[m];
        var pHolmArr = new double[m];

        // Benjamini-Hochberg step-up
        var runningMin = 1.0d;
        for (var rank = m - 1; rank >= 0; rank--)
        {
            var idx = order[rank];
            var p = rawReports[idx].Report.PValue;
            var q = Math.Min(1.0d, p * m / (rank + 1));
            runningMin = Math.Min(runningMin, q);
            qBhArr[idx] = runningMin;
        }

        // Holm-Bonferroni step-down
        var runningMax = 0.0d;
        for (var rank = 0; rank < m; rank++)
        {
            var idx = order[rank];
            var p = rawReports[idx].Report.PValue;
            var adj = Math.Min(1.0d, p * (m - rank));
            runningMax = Math.Max(runningMax, adj);
            pHolmArr[idx] = runningMax;
        }

        var finalPairs = new List<CausalFactorPairReport>(m);
        var survivors = 0;
        for (var i = 0; i < m; i++)
        {
            var updated = rawReports[i].Report with
            {
                QBh = Round6(qBhArr[i]),
                PHolm = Round6(pHolmArr[i]),
            };
            if (updated.QBh < 0.05d && updated.MeanNetBps > 0d && updated.ConsistentQuarters >= 3)
                survivors++;
            finalPairs.Add(updated);
        }

        // Per-Asset-Class breakdown for top K pairs by |NetTstatNw| (tie-break |IcTstatNw|).
        var topIndices = Enumerable.Range(0, m)
            .Where(i => finalPairs[i].ActiveObs > 0)
            .OrderByDescending(i => finalPairs[i].NetTstatNw)
            .ThenByDescending(i => finalPairs[i].MeanNetBps)
            .ThenBy(i => finalPairs[i].FactorCode, StringComparer.Ordinal)
            .ThenBy(i => finalPairs[i].HorizonHours)
            .Take(Math.Max(1, _config.TopAssetClassPairsCount))
            .ToArray();

        var perAssetClassTop = new List<CausalFactorAssetClassBreakdown>(topIndices.Length);
        foreach (var idx in topIndices)
        {
            var pair = finalPairs[idx];
            var acc = _pairs[rawReports[idx].FactorIdx, rawReports[idx].HorizonIdx];
            var acStats = acc.ByAssetClass
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv =>
                {
                    var a = kv.Value;
                    var n = a.Count;
                    return new CausalFactorAssetClassStats(
                        AssetClass: kv.Key,
                        ActiveObs: n,
                        HitRate: n > 0 ? Round4((double)a.Wins / n) : 0d,
                        MeanGrossBps: n > 0 ? Round4(a.SumGross / n) : 0d,
                        MeanTrueCostBps: n > 0 ? Round4(a.SumTrueCost / n) : 0d,
                        MeanNetBps: n > 0 ? Round4(a.SumNet / n) : 0d);
                })
                .ToArray();

            perAssetClassTop.Add(new CausalFactorAssetClassBreakdown(
                FactorCode: pair.FactorCode,
                Family: pair.Family,
                HorizonHours: pair.HorizonHours,
                NetTstatNw: pair.NetTstatNw,
                QBh: pair.QBh,
                AssetClasses: acStats));
        }

        // High-correlation factor pairs (|corr| > threshold)
        var highCorr = new List<CausalFactorCorrelationPair>();
        for (var a = 0; a < FactorCount; a++)
        {
            for (var bIdx = a + 1; bIdx < FactorCount; bIdx++)
            {
                var nCorr = _corrN[a, bIdx];
                if (nCorr < 20) continue;
                var c = ComputePearson(
                    nCorr,
                    _corrSumX[a, bIdx], _corrSumY[a, bIdx],
                    _corrSumXX[a, bIdx], _corrSumYY[a, bIdx],
                    _corrSumXY[a, bIdx]);
                if (double.IsFinite(c) && Math.Abs(c) > _config.HighCorrelationThreshold)
                {
                    highCorr.Add(new CausalFactorCorrelationPair(
                        FactorA: FactorSpecs[a].Code,
                        FactorB: FactorSpecs[bIdx].Code,
                        Correlation: Round4(c),
                        Samples: nCorr));
                }
            }
        }
        highCorr.Sort(static (x, y) =>
        {
            var cmp = Math.Abs(y.Correlation).CompareTo(Math.Abs(x.Correlation));
            return cmp != 0 ? cmp : string.Compare(x.FactorA, y.FactorA, StringComparison.Ordinal);
        });

        return new CausalFactorDiscoveryReport(
            SchemaVersion: "MXM_W10A_CAUSAL_FACTOR_DISCOVERY_V1",
            ReadOnlyObserver: true,
            B5AggregateOnly: true,
            FactorCount: FactorCount,
            HorizonCount: _horizons.Length,
            PairCount: finalPairs.Count,
            EvalTimestampsObserved: _evalStepIndex,
            AssetClassesObserved: _assetClassesSeen.Count,
            IgnoredFutureBars: _ignoredFutureBars,
            InvalidBarsRejected: _invalidBarsRejected,
            NonMonotonicBarsRejected: _nonMonotonicBarsRejected,
            SurvivorsQBh05NetPos3Q: survivors,
            Pairs: finalPairs,
            PerAssetClassTopPairs: perAssetClassTop,
            HighCorrelationPairs: highCorr);
    }

    private static (double[] QuarterlyNet, int ConsistentQuarters) ComputeQuarterlyNet(
        Dictionary<int, StepSum> netByStep, int minStep, int maxStep)
    {
        var sums = new double[4];
        var counts = new int[4];
        var span = Math.Max(1L, (long)maxStep - minStep + 1L);

        foreach (var kv in netByStep)
        {
            var rel = Math.Max(0L, (long)kv.Key - minStep);
            var q = (int)Math.Min(3L, rel * 4L / span);
            sums[q] += kv.Value.Sum;
            counts[q] += kv.Value.Count;
        }

        var res = new double[4];
        var consistent = 0;
        for (var q = 0; q < 4; q++)
        {
            var mean = counts[q] > 0 ? sums[q] / counts[q] : 0d;
            res[q] = Round4(mean);
            if (counts[q] > 0 && mean > 0d)
                consistent++;
        }
        return (res, consistent);
    }

    private static (double TstatNw, int Steps) ComputeNeweyWestTstat(Dictionary<int, StepSum> byStep, int maxLag)
    {
        var t = byStep.Count;
        if (t < 3) return (0d, t);

        var orderedKeys = byStep.Keys.OrderBy(k => k).ToArray();
        var s = new double[t];
        var sum = 0d;
        for (var i = 0; i < t; i++)
        {
            var st = byStep[orderedKeys[i]];
            s[i] = st.Count > 0 ? st.Sum / st.Count : 0d;
            sum += s[i];
        }

        var mean = sum / t;
        var lag = Math.Clamp(maxLag, 0, t - 2);

        // Gamma_0
        var gamma0 = 0d;
        for (var i = 0; i < t; i++)
        {
            var d = s[i] - mean;
            gamma0 += d * d;
        }
        gamma0 /= t;

        var vNw = gamma0;
        for (var k = 1; k <= lag; k++)
        {
            var weight = 1.0d - (double)k / (lag + 1.0d);
            var gammaK = 0d;
            for (var i = k; i < t; i++)
                gammaK += (s[i] - mean) * (s[i - k] - mean);
            gammaK /= t;
            vNw += 2.0d * weight * gammaK;
        }

        if (!double.IsFinite(vNw) || vNw <= 1e-12d)
            vNw = Math.Max(gamma0, 1e-12d);

        var se = Math.Sqrt(vNw / t);
        if (!double.IsFinite(se) || se <= 1e-12d)
            return (0d, t);

        var tStat = mean / se;
        return (double.IsFinite(tStat) ? Math.Clamp(tStat, -100d, 100d) : 0d, t);
    }

    private static double ComputePearson(int n, double sumX, double sumY, double sumXX, double sumYY, double sumXY)
    {
        if (n < 3) return 0d;
        var num = n * sumXY - sumX * sumY;
        var dx = n * sumXX - sumX * sumX;
        var dy = n * sumYY - sumY * sumY;
        if (dx <= 1e-12d || dy <= 1e-12d) return 0d;
        var r = num / Math.Sqrt(dx * dy);
        return double.IsFinite(r) ? Math.Clamp(r, -1.0d, 1.0d) : 0d;
    }

    private static double ComputeSpearman(List<float> xs, List<float> ys)
    {
        var n = Math.Min(xs.Count, ys.Count);
        if (n < 3) return 0d;

        var rx = ComputeAverageRanks(xs, n);
        var ry = ComputeAverageRanks(ys, n);

        double sx = 0d, sy = 0d, sxx = 0d, syy = 0d, sxy = 0d;
        for (var i = 0; i < n; i++)
        {
            var a = rx[i];
            var b = ry[i];
            sx += a;
            sy += b;
            sxx += a * a;
            syy += b * b;
            sxy += a * b;
        }
        return ComputePearson(n, sx, sy, sxx, syy, sxy);
    }

    private static double[] ComputeAverageRanks(List<float> values, int n)
    {
        var idx = new int[n];
        for (var i = 0; i < n; i++) idx[i] = i;
        Array.Sort(idx, (a, b) => values[a].CompareTo(values[b]));

        var ranks = new double[n];
        var iPos = 0;
        while (iPos < n)
        {
            var j = iPos + 1;
            var v = values[idx[iPos]];
            while (j < n && values[idx[j]] == v) j++;
            var avgRank = 0.5d * (iPos + j - 1) + 1.0d;
            for (var k = iPos; k < j; k++)
                ranks[idx[k]] = avgRank;
            iPos = j;
        }
        return ranks;
    }

    /// <summary>
    /// Two-sided asymptotic normal p-value using Abramowitz-Stegun 7.1.26 erfc approximation (max error 1.5e-7).
    /// </summary>
    public static double TwoSidedNormalPValue(double z)
    {
        if (!double.IsFinite(z)) return 1.0d;
        var x = Math.Abs(z) / Math.Sqrt(2.0d);
        if (x > 26.0d) return 0.0d;

        const double p = 0.3275911d;
        const double a1 = 0.254829592d;
        const double a2 = -0.284496736d;
        const double a3 = 1.421413741d;
        const double a4 = -1.453152027d;
        const double a5 = 1.061405429d;

        var t = 1.0d / (1.0d + p * x);
        var poly = (((((a5 * t + a4) * t) + a3) * t + a2) * t + a1) * t;
        var erfc = poly * Math.Exp(-x * x);
        return double.IsFinite(erfc) ? Math.Clamp(erfc, 0.0d, 1.0d) : 1.0d;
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

    private static double ComputeSimpleReturn(List<CausalFactorDiscoveryBar> bars, int lag)
    {
        var n = bars.Count;
        if (n <= lag) return 0d;
        return SafeRelativeReturn(bars[n - 1].CloseMid, bars[n - 1 - lag].CloseMid);
    }

    private static double ComputeReturnStd(List<CausalFactorDiscoveryBar> bars, int window)
    {
        var n = bars.Count;
        var count = Math.Min(window, n - 1);
        if (count < 2) return 1e-4d;
        var start = n - count;
        var rets = new double[count];
        var sum = 0d;
        for (var i = 0; i < count; i++)
        {
            var r = SafeRelativeReturn(bars[start + i].CloseMid, bars[start + i - 1].CloseMid);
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

    private static double ComputeDonchianPosition(List<CausalFactorDiscoveryBar> bars, int window)
    {
        var n = bars.Count;
        var start = Math.Max(0, n - window);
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
        var span = high - low;
        if (!double.IsFinite(span) || span <= 1e-8d)
            return 0d;
        return Math.Clamp(2.0d * (close - low) / span - 1.0d, -1.0d, 1.0d);
    }

    private static double ComputeMedian(List<double> values)
    {
        if (values.Count == 0) return double.NaN;
        values.Sort();
        var mid = values.Count / 2;
        return (values.Count & 1) == 1
            ? values[mid]
            : 0.5d * (values[mid - 1] + values[mid]);
    }

    private static double[] BuildTrigTable(Func<double, double> fn)
    {
        var arr = new double[24];
        for (var h = 0; h < 24; h++)
            arr[h] = fn(2.0d * Math.PI * h / 24.0d);
        return arr;
    }

    private static double Round4(double v) => double.IsFinite(v) ? Math.Round(v, 4) : 0d;
    private static double Round6(double v) => double.IsFinite(v) ? Math.Round(v, 6) : 0d;
}
