// MXM Wave 2 clean-slate Family A: MH-TSR (multi-horizon trend/reversal with
// strictly causal online RLS and variance-ratio regime gating).
//
// Design contract (see clean_slate_alpha_architecture.md §4-§5.A):
//  * pure computation: no LocalStorage, no file I/O, no network, no clock, no
//    randomness; compatible with AccessRights.None;
//  * stateless / reconstructible: every value is a deterministic function of
//    the sequence of CLOSED H1 bars replayed in time order;
//  * ZERO lookahead: a target y_{t,H} enters RLS only after bar t+H closed
//    (explicit maturity queue per symbol and horizon);
//  * double arithmetic restricted to + - * / and Math.Sqrt (correctly rounded
//    IEEE operations; no Exp/Log/Pow) for replay/Cloud bit parity;
//  * GLOBAL CLOCK + two-phase per timestamp (MAI-6 B3): the engine owns one
//    strictly increasing clock across ALL symbols. All bars sharing an open
//    time are consumed atomically by OnTimestampClosed: phase 1 updates every
//    symbol (EWMA, maturity queue, own + class RLS) in canonical ordinal
//    symbol order; phase 2 predicts every symbol in that same order against
//    the frozen post-phase-1 class pool. Input order inside a timestamp is
//    therefore irrelevant (bit-identical Replay / Cloud), and a bar older
//    than the clock is rejected (no cross-symbol lookahead via the pool);
//  * exit is the fixed horizon H plus a protective stop at
//    StopSigmaMultiple * sigma_hat * sqrt(H). There is NO mean take-profit.
// Synthetic checks only; nothing here is an economic qualification.
namespace Mxm.Core.CleanSlate;

/// <summary>
/// One closed H1 bar. Broker prices stay decimal at the boundary; the close is
/// projected once to double for the statistical (RLS/EWMA) math only.
/// </summary>
public readonly record struct MhTsrBar(long OpenTimeUnixMs, decimal Close);

/// <summary>One closed H1 bar of one symbol inside a per-timestamp batch.</summary>
public readonly record struct MhTsrSymbolBar(string Symbol, string AssetClass, MhTsrBar Bar, double CostBps, CausalFinancingProfile? Financing = null);

public sealed record MhTsrConfig
{
    /// <summary>EWMA span n; lambda = 1 - 2/(n+1).</summary>
    public int EwmaBars { get; init; } = 60;
    /// <summary>RLS forgetting factor rho.</summary>
    public double Forgetting { get; init; } = 0.999d;
    /// <summary>Ridge prior: P_0 = I / RidgeLambda.</summary>
    public double RidgeLambda { get; init; } = 10d;
    /// <summary>Asset-class pooling: w_i = n_eff / (n_eff + PoolPrior).</summary>
    public double PoolPrior { get; init; } = 500d;
    /// <summary>One-sided 95% normal quantile for the lower-bound score.</summary>
    public double LowerBoundZ { get; init; } = 1.645d;
    public double FeatureClip { get; init; } = 3d;
    public double VarianceRatioScale { get; init; } = 0.25d;
    public double StopSigmaMultiple { get; init; } = 3d;
    /// <summary>Entry horizons in closed H1 bars, fixed ex ante.</summary>
    public IReadOnlyList<int> Horizons { get; init; } = new[] { 4, 12, 24 };
    /// <summary>
    /// Overlapping H-bar targets sampled every bar are serially correlated, so
    /// the i.i.d. RLS variance understates parameter uncertainty by ~H
    /// (Hansen-Hodrick). When true, v_hat is multiplied by H (conservative).
    /// </summary>
    public bool OverlapVarianceInflation { get; init; } = true;
    /// <summary>Informational maturity flag on signals (symbol effective observations).</summary>
    public double MatureEffectiveObservations { get; init; } = 30d;
}

public sealed record MhTsrSignal(
    string Symbol,
    string AssetClass,
    int Horizon,
    long DecisionTimeUnixMs,
    int Direction,
    double PredictedStandardized,
    double MuHatBps,
    double CostBps,
    double SigmaHat,
    double SigmaHorizon,
    double VarianceHat,
    double ScoreLowerBound,
    double StopDistanceFraction,
    double SymbolEffectiveObservations,
    double PoolWeight,
    bool Mature,
    IReadOnlyList<double> Features);

/// <summary>Strictly causal exponentially-forgetting recursive least squares (d = 6).</summary>
internal sealed class MhTsrRls
{
    internal const int D = 6;
    private readonly double[] _beta = new double[D];
    private readonly double[] _p = new double[D * D];
    internal const double PriorResidualVariance = 1d;
    internal const double ResidualVariancePriorStrength = 1d;
    internal const double MinResidualVariance = 1e-4d;
    private double _residualSumSq;
    internal double EffectiveObservations { get; private set; }
    internal double ResidualVariance { get; private set; } = PriorResidualVariance; // standardized target prior
    internal int Updates { get; private set; }

    private readonly double _maxTrace;

    internal MhTsrRls(double ridgeLambda)
    {
        var diagonal = 1d / ridgeLambda;
        // Covariance wind-up guard: P never grows above the prior trace D/lambda
        // (forgetting in non-excited directions, e.g. collinear saturated VR features).
        _maxTrace = D * diagonal;
        for (var i = 0; i < D; i++) _p[i * D + i] = diagonal;
    }

    internal double Predict(double[] x)
    {
        var s = 0d;
        for (var i = 0; i < D; i++) s += _beta[i] * x[i];
        return s;
    }

    internal double Coefficient(int i) => _beta[i];

    internal double Quadratic(double[] x)
    {
        var s = 0d;
        for (var i = 0; i < D; i++)
        {
            var row = 0d;
            for (var j = 0; j < D; j++) row += _p[i * D + j] * x[j];
            s += x[i] * row;
        }
        return s;
    }

    internal void Update(double[] x, double y, double rho)
    {
        var px = new double[D];
        for (var i = 0; i < D; i++)
        {
            var row = 0d;
            for (var j = 0; j < D; j++) row += _p[i * D + j] * x[j];
            px[i] = row;
        }
        var denom = rho;
        for (var i = 0; i < D; i++) denom += x[i] * px[i];
        var error = y - Predict(x); // a-priori residual
        if (!(denom > 0d) || !double.IsFinite(denom) || !double.IsFinite(error)) return; // fail-safe: no non-finite update
        var previous = EffectiveObservations;
        EffectiveObservations = rho * previous + 1d;
        _residualSumSq = rho * _residualSumSq + error * error;
        // Bayesian prior-anchored variance shrinkage (MAI-19 DEFECT-1): never collapse to 0 on flat targets.
        var posteriorVariance = (ResidualVariancePriorStrength * PriorResidualVariance + _residualSumSq)
            / (ResidualVariancePriorStrength + EffectiveObservations);
        ResidualVariance = posteriorVariance > MinResidualVariance ? posteriorVariance : MinResidualVariance;
        for (var i = 0; i < D; i++) _beta[i] += px[i] / denom * error;
        // P <- (P - K x'P)/rho with K = Px/denom and x'P = (Px)' (P symmetric).
        // Wind-up guard: if dividing by rho would push trace(P) above the prior
        // trace, this step does not inflate P (divisor 1; identical when rho = 1).
        var trace = 0d;
        for (var i = 0; i < D; i++) trace += _p[i * D + i] - px[i] * px[i] / denom;
        var divisor = trace / rho > _maxTrace ? 1d : rho;
        for (var i = 0; i < D; i++)
            for (var j = 0; j < D; j++)
                _p[i * D + j] = (_p[i * D + j] - px[i] * px[j] / denom) / divisor;
        for (var i = 0; i < D; i++)
            for (var j = i + 1; j < D; j++)
            {
                var m = (_p[i * D + j] + _p[j * D + i]) / 2d;
                _p[i * D + j] = m;
                _p[j * D + i] = m;
            }
        Updates++;
    }
}

/// <summary>Family A engine over closed H1 bars for a multi-symbol universe.</summary>
public sealed class MhTsrEngine
{
    private static readonly int[] FeatureLags = { 1, 4, 24, 120 };
    private const int MaxLag = 120;
    private const int CloseBufferCapacity = 512;

    private readonly MhTsrConfig _config;
    private readonly double _lambda;
    private readonly Dictionary<string, SymbolState> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<(string AssetClass, int Horizon), MhTsrRls> _classModels = new();
    private long _globalClockUnixMs = long.MinValue;

    private readonly record struct PendingTarget(long Index, double[] Features, double Sigma, double EntryClose);

    private sealed class SymbolState
    {
        internal SymbolState(string assetClass) => AssetClass = assetClass;
        internal readonly string AssetClass;
        internal readonly List<double> Closes = new();
        internal long Index = -1;          // index of the last processed bar
        internal long Dropped;             // closes removed from the head of the buffer
        internal long LastTime = long.MinValue;
        internal int Returns;
        internal int Returns24;
        internal double Var1;
        internal double Var24;
        internal readonly Dictionary<int, MhTsrRls> Models = new();
        internal readonly Dictionary<int, Queue<PendingTarget>> Queues = new();
        internal double CloseAt(long index) => Closes[(int)(index - Dropped)];
    }

    public MhTsrEngine(MhTsrConfig? config = null)
    {
        _config = config ?? new MhTsrConfig();
        Validate(_config);
        _lambda = 1d - 2d / (_config.EwmaBars + 1d);
    }

    public MhTsrConfig Config => _config;

    /// <summary>Last processed open time (global clock across all symbols); long.MinValue before the first bar.</summary>
    public long GlobalClockUnixMs => _globalClockUnixMs;

    /// <summary>
    /// Range-checks every configuration field so an invalid config can never
    /// reach the RLS (MAI-6 N2: rho = 0.99 / 0.95 produced NaN; 1e-300 was accepted).
    /// </summary>
    public static void Validate(MhTsrConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        static bool Finite(double v) => double.IsFinite(v);
        if (config.EwmaBars < 2 || config.EwmaBars > 10_000) throw new ArgumentException("EWMA span must be in [2, 10000] bars.");
        if (!(config.Forgetting >= MinForgetting && config.Forgetting <= 1d))
            throw new ArgumentException("Forgetting must be in [0.99, 1.0] (smaller rho winds up the RLS covariance to NaN).");
        if (!Finite(config.RidgeLambda) || !(config.RidgeLambda > 0d)) throw new ArgumentException("Ridge lambda must be finite and positive.");
        if (!Finite(config.PoolPrior) || !(config.PoolPrior >= 0d)) throw new ArgumentException("Pool prior must be finite and non-negative.");
        if (!Finite(config.LowerBoundZ) || !(config.LowerBoundZ >= 1d && config.LowerBoundZ <= 10d))
            throw new ArgumentException("Lower-bound z must be in [1, 10] (one-sided, conservative).");
        if (!Finite(config.FeatureClip) || !(config.FeatureClip > 0d && config.FeatureClip <= 10d)) throw new ArgumentException("Feature clip must be in (0, 10].");
        if (!Finite(config.VarianceRatioScale) || !(config.VarianceRatioScale > 0d)) throw new ArgumentException("Variance-ratio scale must be finite and positive.");
        if (!Finite(config.StopSigmaMultiple) || !(config.StopSigmaMultiple > 0d)) throw new ArgumentException("Stop sigma multiple must be finite and positive.");
        if (!Finite(config.MatureEffectiveObservations) || !(config.MatureEffectiveObservations >= 0d))
            throw new ArgumentException("Mature effective observations must be finite and non-negative.");
        if (config.Horizons is null || config.Horizons.Count == 0 || config.Horizons.Any(h => h < 1 || h > 240) ||
            config.Horizons.Distinct().Count() != config.Horizons.Count)
            throw new ArgumentException("Horizons must be distinct strictly positive integers in [1,240] closed H1 bars.");
    }

    /// <summary>Smallest admissible RLS forgetting factor.</summary>
    public const double MinForgetting = 0.99d;

    /// <summary>
    /// Single-bar entry point. Equivalent to OnTimestampClosed with a batch of
    /// one bar: the global clock is enforced, so a second symbol at the same
    /// open time (or any older bar of any symbol) is REJECTED. Multi-symbol
    /// universes must deliver each timestamp as one batch via OnTimestampClosed.
    /// </summary>
    public IReadOnlyList<MhTsrSignal> OnBarClosed(string symbol, string assetClass, MhTsrBar bar, double costBps) =>
        OnTimestampClosed(bar.OpenTimeUnixMs, new[] { new MhTsrSymbolBar(symbol, assetClass, bar, costBps) });

    /// <summary>
    /// Consumes every CLOSED H1 bar that shares one open time, atomically and
    /// deterministically. The whole batch is validated before any state change.
    /// Phase 1 (canonical ordinal symbol order): close buffer, EWMA, maturity
    /// queue and own + class RLS updates for every bar. Phase 2 (same order):
    /// predictions for every bar against the frozen post-phase-1 class pool.
    /// The result does not depend on the order of barsAtTimestamp.
    /// </summary>
    public IReadOnlyList<MhTsrSignal> OnTimestampClosed(long openTimeUnixMs, IReadOnlyList<MhTsrSymbolBar> barsAtTimestamp)
    {
        ArgumentNullException.ThrowIfNull(barsAtTimestamp);
        if (barsAtTimestamp.Count == 0) throw new ArgumentException("A closed timestamp needs at least one bar.");
        if (openTimeUnixMs <= _globalClockUnixMs)
            throw new ArgumentException("MXM_MHTSR_GLOBAL_CLOCK: bars must arrive in strictly increasing global time across all symbols " +
                                        "(one batch per timestamp); an older or repeated timestamp would leak the future through the class pool.");
        foreach (var b in barsAtTimestamp)
        {
            if (string.IsNullOrWhiteSpace(b.Symbol) || string.IsNullOrWhiteSpace(b.AssetClass))
                throw new ArgumentException("Symbol and asset class are required.");
            if (b.Bar.OpenTimeUnixMs != openTimeUnixMs) throw new ArgumentException("Every bar of the batch must share the batch open time.");
            if (b.Bar.Close <= 0m) throw new ArgumentException("Close must be positive.");
            if (!(b.CostBps >= 0d) || double.IsInfinity(b.CostBps)) throw new ArgumentException("Cost must be finite and non-negative.");
            if (_symbols.TryGetValue(b.Symbol, out var known) && !string.Equals(known.AssetClass, b.AssetClass, StringComparison.Ordinal))
                throw new ArgumentException("A symbol cannot change asset class during replay.");
        }
        var ordered = barsAtTimestamp.OrderBy(b => b.Symbol, StringComparer.Ordinal).ToArray();
        for (var i = 1; i < ordered.Length; i++)
            if (string.Equals(ordered[i].Symbol, ordered[i - 1].Symbol, StringComparison.Ordinal))
                throw new ArgumentException("A symbol can appear only once per timestamp.");

        _globalClockUnixMs = openTimeUnixMs;
        var states = new SymbolState[ordered.Length];
        // Phase 1: all updates (maturations enter own and class RLS) in canonical order.
        for (var i = 0; i < ordered.Length; i++)
        {
            var b = ordered[i];
            if (!_symbols.TryGetValue(b.Symbol, out var s))
            {
                s = new SymbolState(b.AssetClass);
                foreach (var h in _config.Horizons)
                {
                    s.Models[h] = new MhTsrRls(_config.RidgeLambda);
                    s.Queues[h] = new Queue<PendingTarget>();
                }
                _symbols[b.Symbol] = s;
            }
            if (openTimeUnixMs <= s.LastTime) throw new InvalidOperationException("MXM_MHTSR_CLOCK_INVARIANT_BREACH");
            s.LastTime = openTimeUnixMs;
            Advance(s, (double)b.Bar.Close);
            states[i] = s;
        }
        // Phase 2: all predictions against the frozen post-phase-1 pool, same canonical order.
        var signals = new List<MhTsrSignal>(ordered.Length * _config.Horizons.Count);
        for (var i = 0; i < ordered.Length; i++)
            Predict(ordered[i].Symbol, states[i], (double)ordered[i].Bar.Close, ordered[i].CostBps, ordered[i].Financing, openTimeUnixMs, signals);
        return signals;
    }

    private void Advance(SymbolState s, double close)
    {
        s.Closes.Add(close);
        s.Index++;
        if (s.Closes.Count > CloseBufferCapacity)
        {
            var remove = s.Closes.Count - (MaxLag + 1);
            s.Closes.RemoveRange(0, remove);
            s.Dropped += remove;
        }

        // 1) causal EWMA variance updates using returns that end at this close.
        if (s.Index >= 1)
        {
            var r1 = close / s.CloseAt(s.Index - 1) - 1d;
            s.Returns++;
            s.Var1 = Ewma(s.Var1, r1 * r1, s.Returns);
        }
        if (s.Index >= 24)
        {
            var r24 = close / s.CloseAt(s.Index - 24) - 1d;
            s.Returns24++;
            s.Var24 = Ewma(s.Var24, r24 * r24, s.Returns24);
        }

        // 2) maturity queue: only targets whose bar t+H has now closed enter RLS.
        foreach (var h in _config.Horizons)
        {
            var queue = s.Queues[h];
            while (queue.Count > 0 && queue.Peek().Index + h <= s.Index)
            {
                var pending = queue.Dequeue();
                var y = (s.CloseAt(pending.Index + h) / pending.EntryClose - 1d) / (pending.Sigma * Math.Sqrt(h));
                s.Models[h].Update(pending.Features, y, _config.Forgetting);
                ClassModel(s.AssetClass, h).Update(pending.Features, y, _config.Forgetting);
            }
        }
    }

    private void Predict(string symbol, SymbolState s, double close, double costBps, CausalFinancingProfile? financing, long openTimeUnixMs, List<MhTsrSignal> signals)
    {
        // 3) features at t (require 120-bar lag and seeded EWMAs).
        if (s.Index < MaxLag || s.Returns < _config.EwmaBars || s.Returns24 < _config.EwmaBars) return;
        var sigma = Math.Sqrt(s.Var1);
        if (!(sigma > 0d) || !double.IsFinite(sigma)) return;
        var clip = _config.FeatureClip;
        var z = new double[FeatureLags.Length];
        for (var k = 0; k < FeatureLags.Length; k++)
        {
            var lag = FeatureLags[k];
            var r = close / s.CloseAt(s.Index - lag) - 1d;
            z[k] = Clip(r / (sigma * Math.Sqrt(lag)), clip);
        }
        var vr = s.Var24 / (24d * s.Var1);
        var v = Clip((vr - 1d) / _config.VarianceRatioScale, clip);
        var x = new[] { z[0], z[1], z[2], z[3], v * z[1], v * z[2] };

        foreach (var h in _config.Horizons)
        {
            var own = s.Models[h];
            var pooled = ClassModel(s.AssetClass, h);
            var n = own.EffectiveObservations;
            var w = n / (n + _config.PoolPrior);
            if (double.IsNaN(w)) w = 1d; // PoolPrior == 0 and n == 0: no pooling prior
            var yHat = 0d;
            for (var i = 0; i < MhTsrRls.D; i++) yHat += (w * own.Coefficient(i) + (1d - w) * pooled.Coefficient(i)) * x[i];
            // Var(w a + (1-w) b) <= w Var(a) + (1-w) Var(b) (convexity): conservative.
            // Combine own and pooled predictive variances separately so own.ResidualVariance
            // never scales (or collapses) the pooled component (MAI-19 DEFECT-1).
            var vOwn = own.Quadratic(x) * own.ResidualVariance;
            var vPooled = pooled.Quadratic(x) * pooled.ResidualVariance;
            var vHat = w * vOwn + (1d - w) * vPooled;
            if (_config.OverlapVarianceInflation) vHat *= h;
            var sigmaH = sigma * Math.Sqrt(h);
            var direction = yHat > 0d ? 1 : yHat < 0d ? -1 : 0;
            var muBps = yHat * sigmaH * 10_000d;
            var absMu = muBps < 0d ? -muBps : muBps;
            var decisionCloseMs = financing.HasValue && financing.Value.DecisionCloseTimeUtcMs.HasValue
                ? financing.Value.DecisionCloseTimeUtcMs.Value
                : openTimeUnixMs + CausalFinancingCostEstimator.HourMs;
            var swapCostBps = financing.HasValue && direction != 0
                ? CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                    direction, h, decisionCloseMs, financing.Value)
                : 0d;
            var totalCostBps = costBps + swapCostBps;
            var score = (absMu - totalCostBps) / (sigmaH * 10_000d) - _config.LowerBoundZ * Math.Sqrt(vHat);
            // The target is always queued (it is a pure function of closed bars);
            // a non-finite or negative-variance prediction is never emitted (fail-safe).
            s.Queues[h].Enqueue(new PendingTarget(s.Index, (double[])x.Clone(), sigma, close));
            if (!(vHat >= 0d) || !double.IsFinite(vHat) || !double.IsFinite(yHat) || !double.IsFinite(score)) continue;
            signals.Add(new MhTsrSignal(symbol, s.AssetClass, h, openTimeUnixMs, direction, yHat, muBps, totalCostBps,
                sigma, sigmaH, vHat, score, _config.StopSigmaMultiple * sigmaH, n, w,
                n >= _config.MatureEffectiveObservations, Array.AsReadOnly((double[])x.Clone())));
        }
    }

    /// <summary>Number of matured targets that entered the symbol RLS for horizon H.</summary>
    public int MaturedTargets(string symbol, int horizon) =>
        _symbols.TryGetValue(symbol, out var s) && s.Models.TryGetValue(horizon, out var m) ? m.Updates : 0;

    /// <summary>Number of targets still waiting for bar t+H to close.</summary>
    public int PendingTargets(string symbol, int horizon) =>
        _symbols.TryGetValue(symbol, out var s) && s.Queues.TryGetValue(horizon, out var q) ? q.Count : 0;

    /// <summary>
    /// Deterministic reconstruction: replays closed bars (non-decreasing time)
    /// through a fresh engine, one atomic two-phase batch per timestamp, and
    /// returns every decision made. Order inside a timestamp is irrelevant.
    /// </summary>
    public static IReadOnlyList<MhTsrSignal> Replay(MhTsrConfig? config,
        IEnumerable<(string Symbol, string AssetClass, MhTsrBar Bar, double CostBps)> orderedClosedBars)
    {
        ArgumentNullException.ThrowIfNull(orderedClosedBars);
        var engine = new MhTsrEngine(config);
        var output = new List<MhTsrSignal>();
        var batch = new List<MhTsrSymbolBar>();
        long last = long.MinValue;
        foreach (var item in orderedClosedBars)
        {
            if (item.Bar.OpenTimeUnixMs < last) throw new ArgumentException("Replay input must be in non-decreasing time order.");
            if (item.Bar.OpenTimeUnixMs != last && batch.Count > 0)
            {
                output.AddRange(engine.OnTimestampClosed(last, batch));
                batch.Clear();
            }
            last = item.Bar.OpenTimeUnixMs;
            batch.Add(new MhTsrSymbolBar(item.Symbol, item.AssetClass, item.Bar, item.CostBps));
        }
        if (batch.Count > 0) output.AddRange(engine.OnTimestampClosed(last, batch));
        return output;
    }

    private MhTsrRls ClassModel(string assetClass, int horizon)
    {
        if (!_classModels.TryGetValue((assetClass, horizon), out var model))
        {
            model = new MhTsrRls(_config.RidgeLambda);
            _classModels[(assetClass, horizon)] = model;
        }
        return model;
    }

    private double Ewma(double previous, double square, int count) =>
        count <= _config.EwmaBars
            ? previous + (square - previous) / count  // seed: running mean of the first n squares
            : _lambda * previous + (1d - _lambda) * square;

    private static double Clip(double value, double bound) =>
        value > bound ? bound : value < -bound ? -bound : value;
}
