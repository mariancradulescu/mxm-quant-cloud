// MXM Val 3 — In-Memory Bounded Shadow Counterfactual Experience Replay
// with Zero-Prior Regularized Bayesian-RLS and Quadratic FTRL Meta-Aggregator.
//
// Design contract:
//  * Pure C# .NET 10, deterministic, stateless (reconstructible from closed bars),
//    ZERO LocalStorage, ZERO file I/O, ZERO clock, ZERO Random, ZERO Math.Exp
//    (arithmetic strictly restricted to + - * / and Math.Sqrt).
//  * Strictly bounded memory: FIFO queue capped at MaxPendingEpisodes with
//    deterministic head eviction when full.
//  * Strictly causal: a shadow episode created at bar t with horizon H enters
//    learning ONLY when currentBarIndex >= maturityBarIndex (t + H) on a real
//    closed quote, evaluated NET of spread, commission, swap, and slippage.
//  * Zero prior (beta_0 = 0), fail-closed toward 0 / NO TRADE; ZERO HARD21 forcing.
// Synthetic checks only; nothing here is an economic qualification.
namespace Mxm.Core.CleanSlate;

public sealed record ShadowReplayConfig
{
    /// <summary>Maximum number of pending (unmatured) shadow episodes held in memory.</summary>
    public int MaxPendingEpisodes { get; init; } = 512;
    /// <summary>Fixed feature dimension for the Bayesian-RLS counterfactual predictor.</summary>
    public int FeatureDimension { get; init; } = 8;
    /// <summary>Fixed number of experts aggregated by quadratic FTRL.</summary>
    public int NumExperts { get; init; } = 3;
    /// <summary>RLS forgetting factor rho in (0, 1).</summary>
    public double ForgettingFactor { get; init; } = 0.998d;
    /// <summary>Diagonal ridge prior lambda &gt; 0 (P_0 = I / lambda, beta_0 = 0).</summary>
    public double RidgeLambda { get; init; } = 10.0d;
    /// <summary>Track A PR-A1 (A1-bis): information-form prior anchor lambda0 &gt; 0 (H_t &gt;= lambda0 I).</summary>
    public double InformationAnchorLambda0 { get; init; } = 0.1d;
    /// <summary>FTRL quadratic regularization eta &gt; 0.</summary>
    public double FtrlRegularization { get; init; } = 1.0d;
    /// <summary>Minimum matured episodes before exposing non-zero context adjustment.</summary>
    public int MinMaturedEpisodes { get; init; } = 20;
    /// <summary>Symmetric clip for feature values and target bps.</summary>
    public double FeatureClip { get; init; } = 5.0d;
    public double TargetClipBps { get; init; } = 500.0d;
    /// <summary>Lower-bound Z multiplier for conservative counterfactual net score.</summary>
    public double LowerBoundZ { get; init; } = 1.645d;
    /// <summary>Prior residual variance in bps^2 (Bayesian shrinkage floor).</summary>
    public double PriorResidualVarianceBps2 { get; init; } = 100.0d;
    public double PriorResidualDegrees { get; init; } = 20.0d;
}

public sealed record ShadowEpisodeCandidate(
    string Symbol,
    int Direction,
    int HorizonBars,
    decimal EntryPrice,
    double ExpectedCostBps,
    double[] Features,
    double[] ExpertPredictionsBps,
    long CreatedBarIndex,
    long MaturityBarIndex,
    long CreatedTimestampUtcMs = 0L,
    CausalFinancingProfile? Financing = null,
    string FamilyId = "LEGACY",
    string Timeframe = "H1",
    double PredictedGrossEdgeBps = 0d,
    double VolatilityRatio = 1.0d);

public readonly record struct ShadowClosedQuote(
    string Symbol,
    decimal MidClose,
    double RealizedSpreadBps,
    double RealizedCommissionBps,
    double RealizedSwapBps,
    double RealizedSlippageBps,
    double RealizedSwapBpsPerDay = 0d,
    CausalFinancingProfile? RealizedFinancing = null);

public readonly record struct ShadowMaturedOutcome(
    string Symbol,
    int Direction,
    int HorizonBars,
    long CreatedBarIndex,
    long MaturedBarIndex,
    double GrossBps,
    double TotalRealizedCostBps,
    double NetShadowBps,
    string FamilyId = "LEGACY",
    string Timeframe = "H1",
    double PredictedGrossEdgeBps = 0d,
    double VolatilityRatio = 1.0d);

public sealed record ShadowContextEvaluation(
    double RlsPredictedNetBps,
    double FtrlAggregatedNetBps,
    double UncertaintyBps,
    double LowerBoundNetBps,
    IReadOnlyList<double> ExpertWeights,
    int MaturedEpisodes,
    bool IsReady);

public sealed class ShadowCounterfactualReplay
{
    private readonly ShadowReplayConfig _config;
    private readonly int _d;
    private readonly int _k;
    private readonly LinkedList<ShadowEpisodeCandidate> _pending = new();

    // Bayesian-RLS state with zero prior (beta_0 = 0, P_0 = I / lambda).
    private readonly double[] _beta;
    private readonly double[,] _p;
    private double _nEff;
    private long _rlsAcceptedUpdates, _rlsRejectedUpdates;
    private readonly double[,] _h, _l;
    private readonly double[] _g;
    private double _rss;
    private int _maturedCount;
    private int _evictedCount;
    private long _lastBarIndex = long.MinValue;

    // Quadratic FTRL state over experts (projected onto probability simplex without Math.Exp).
    private readonly double[] _cumLossGrad;
    private readonly double[] _expertWeights;

    public ShadowCounterfactualReplay(ShadowReplayConfig? config = null)
    {
        _config = config ?? new ShadowReplayConfig();
        if (_config.MaxPendingEpisodes < 1) throw new ArgumentOutOfRangeException(nameof(config), "MaxPendingEpisodes must be >= 1.");
        if (_config.FeatureDimension < 1 || _config.FeatureDimension > 64) throw new ArgumentOutOfRangeException(nameof(config), "FeatureDimension must be in [1, 64].");
        if (_config.NumExperts < 1 || _config.NumExperts > 32) throw new ArgumentOutOfRangeException(nameof(config), "NumExperts must be in [1, 32].");
        if (!(_config.ForgettingFactor > 0d && _config.ForgettingFactor <= 1d)) throw new ArgumentOutOfRangeException(nameof(config), "ForgettingFactor must be in (0, 1].");
        if (!(_config.RidgeLambda > 0d) || !double.IsFinite(_config.RidgeLambda)) throw new ArgumentOutOfRangeException(nameof(config), "RidgeLambda must be finite and > 0.");
        if (!(_config.InformationAnchorLambda0 > 0d) || !double.IsFinite(_config.InformationAnchorLambda0)) throw new ArgumentOutOfRangeException(nameof(config), "InformationAnchorLambda0 must be finite and > 0.");
        if (!(_config.FtrlRegularization > 0d) || !double.IsFinite(_config.FtrlRegularization)) throw new ArgumentOutOfRangeException(nameof(config), "FtrlRegularization must be finite and > 0.");

        _d = _config.FeatureDimension;
        _k = _config.NumExperts;
        _beta = new double[_d];
        _p = new double[_d, _d];
        var invLambda = 1d / _config.RidgeLambda;
        for (var i = 0; i < _d; i++) _p[i, i] = invLambda;
        _h = new double[_d, _d];
        _l = new double[_d, _d];
        _g = new double[_d];
        var sqrtLambda = Math.Sqrt(_config.RidgeLambda);
        for (var i = 0; i < _d; i++) { _h[i, i] = _config.RidgeLambda; _l[i, i] = sqrtLambda; }

        _cumLossGrad = new double[_k];
        _expertWeights = new double[_k];
        var uniform = 1d / _k;
        for (var i = 0; i < _k; i++) _expertWeights[i] = uniform;
    }

    public int PendingCount => _pending.Count;
    public int MaxPendingEpisodes => _config.MaxPendingEpisodes;
    public int MaturedCount => _maturedCount;
    public int EvictedCount => _evictedCount;
    public double EffectiveObservations => _nEff;
    /// <summary>Track A PR-A1 (A1-bis): RLS updates accepted / rejected (rejected must stay 0).</summary>
    public long RlsAcceptedUpdates => _rlsAcceptedUpdates;
    public long RlsRejectedUpdates => _rlsRejectedUpdates;

    /// <summary>Smallest eigenvalue of the current RLS covariance P (Jacobi, deterministic).</summary>
    public double RlsCovarianceMinEigenvalue()
    {
        var m = (double[,])_p.Clone();
        var ev = JacobiEigen(m, out _);
        var min = double.PositiveInfinity;
        foreach (var e in ev) if (e < min) min = e;
        return min;
    }

    /// <summary>Quadratic form x^T P x of the current RLS covariance.</summary>
    public double RlsQuadraticForm(IReadOnlyList<double> x)
    {
        if (x is null || x.Count != _d) throw new ArgumentException("x dimension mismatch", nameof(x));
        var q = 0d;
        for (var i = 0; i < _d; i++) for (var j = 0; j < _d; j++) q += x[i] * _p[i, j] * x[j];
        return q;
    }

    /// <summary>Cyclic Jacobi eigen-decomposition of a symmetric matrix (overwrites a). Columns of v are eigenvectors.</summary>
    private static double[] JacobiEigen(double[,] a, out double[,] v)
    {
        var n = a.GetLength(0);
        v = new double[n, n];
        for (var i = 0; i < n; i++) v[i, i] = 1d;
        for (var sweep = 0; sweep < 64; sweep++)
        {
            var off = 0d;
            for (var p = 0; p < n; p++) for (var q = p + 1; q < n; q++) off += a[p, q] * a[p, q];
            if (off < 1e-30d) break;
            for (var p = 0; p < n; p++)
                for (var q = p + 1; q < n; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300d) continue;
                    var theta = (a[q, q] - a[p, p]) / (2d * a[p, q]);
                    var t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1d));
                    if (theta == 0d) t = 1d;
                    var c = 1d / Math.Sqrt(t * t + 1d);
                    var s = t * c;
                    for (var k = 0; k < n; k++)
                    {
                        var akp = a[k, p];
                        var akq = a[k, q];
                        a[k, p] = c * akp - s * akq;
                        a[k, q] = s * akp + c * akq;
                    }
                    for (var k = 0; k < n; k++)
                    {
                        var apk = a[p, k];
                        var aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk;
                        a[q, k] = s * apk + c * aqk;
                    }
                    for (var k = 0; k < n; k++)
                    {
                        var vkp = v[k, p];
                        var vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq;
                        v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        var ev = new double[n];
        for (var i = 0; i < n; i++) ev[i] = a[i, i];
        return ev;
    }

    public double ResidualVarianceBps2 =>
        (_rss + _config.PriorResidualDegrees * _config.PriorResidualVarianceBps2) /
        (_nEff + _config.PriorResidualDegrees);

    /// <summary>
    /// Enqueues a shadow episode for future strictly-causal evaluation at MaturityBarIndex.
    /// If the queue is at MaxPendingEpisodes, deterministically evicts the oldest (FIFO head) episode.
    /// Invalid/non-finite candidates are rejected fail-closed without mutating state.
    /// </summary>
    public bool EnqueueEpisode(ShadowEpisodeCandidate episode)
    {
        ArgumentNullException.ThrowIfNull(episode);
        if (string.IsNullOrEmpty(episode.Symbol) || episode.Direction == 0 || episode.HorizonBars <= 0)
            return false;
        if (episode.EntryPrice <= 0m || !double.IsFinite(episode.ExpectedCostBps) || episode.ExpectedCostBps < 0d)
            return false;
        if (episode.MaturityBarIndex <= episode.CreatedBarIndex)
            return false;
        if (episode.Features is null || episode.Features.Length != _d)
            return false;
        if (episode.ExpertPredictionsBps is null || episode.ExpertPredictionsBps.Length != _k)
            return false;

        var featCopy = new double[_d];
        for (var i = 0; i < _d; i++)
        {
            var v = episode.Features[i];
            if (!double.IsFinite(v)) return false;
            featCopy[i] = Clip(v, _config.FeatureClip);
        }

        var expCopy = new double[_k];
        for (var i = 0; i < _k; i++)
        {
            var v = episode.ExpertPredictionsBps[i];
            if (!double.IsFinite(v)) return false;
            expCopy[i] = Clip(v, _config.TargetClipBps);
        }

        while (_pending.Count >= _config.MaxPendingEpisodes)
        {
            _pending.RemoveFirst();
            _evictedCount++;
        }

        _pending.AddLast(episode with { Features = featCopy, ExpertPredictionsBps = expCopy });
        return true;
    }

    /// <summary>
    /// Strictly causal resolution on closed bar currentBarIndex: resolves ONLY episodes with
    /// MaturityBarIndex &lt;= currentBarIndex whose symbol has a valid closed quote.
    /// Episodes with MaturityBarIndex &gt; currentBarIndex remain untouched (zero lookahead).
    /// </summary>
    public IReadOnlyList<ShadowMaturedOutcome> OnBarClosed(
        long currentBarIndex,
        IReadOnlyDictionary<string, ShadowClosedQuote> closedQuotes)
    {
        ArgumentNullException.ThrowIfNull(closedQuotes);
        if (currentBarIndex < _lastBarIndex)
            throw new ArgumentException($"Out-of-order bar index {currentBarIndex} < {_lastBarIndex}.");
        _lastBarIndex = currentBarIndex;

        if (_pending.Count == 0 || closedQuotes.Count == 0)
            return Array.Empty<ShadowMaturedOutcome>();

        var matured = new List<ShadowMaturedOutcome>();
        var node = _pending.First;
        while (node is not null)
        {
            var next = node.Next;
            var ep = node.Value;
            if (ep.MaturityBarIndex <= currentBarIndex && closedQuotes.TryGetValue(ep.Symbol, out var quote))
            {
                _pending.Remove(node);
                if (quote.MidClose > 0m)
                {
                    // M31-m2 fail-closed: any non-finite or negative realized cost component rejects the
                    // episode without mutating Bayesian-RLS or FTRL state (never silently coerced to 0).
                    if (!double.IsFinite(quote.RealizedSpreadBps) || quote.RealizedSpreadBps < 0d ||
                        !double.IsFinite(quote.RealizedCommissionBps) || quote.RealizedCommissionBps < 0d ||
                        !double.IsFinite(quote.RealizedSwapBps) || quote.RealizedSwapBps < 0d ||
                        !double.IsFinite(quote.RealizedSlippageBps) || quote.RealizedSlippageBps < 0d ||
                        !double.IsFinite(quote.RealizedSwapBpsPerDay) || quote.RealizedSwapBpsPerDay < 0d)
                    {
                        node = next;
                        continue;
                    }

                    var dir = ep.Direction > 0 ? 1d : -1d;
                    var grossBps = dir * (double)((quote.MidClose - ep.EntryPrice) / ep.EntryPrice) * 10_000d;
                    var spread = quote.RealizedSpreadBps;
                    var comm = quote.RealizedCommissionBps;
                    // M31-M2: horizon-aware realized swap (explicit episode swap if provided; else causal rollover
                    // schedule on [CreatedTimestampUtcMs, +HorizonBars]; else daily rate scaled by HorizonBars / 24).
                    double swap;
                    if (quote.RealizedSwapBps > 0d)
                    {
                        swap = quote.RealizedSwapBps;
                    }
                    else if (quote.RealizedFinancing.HasValue && ep.CreatedTimestampUtcMs > 0L)
                    {
                        // Track A PR-A1 (A1-bis): realized (maturity-time) contract financing over the episode's exact
                        // rollover schedule [CreatedTimestampUtcMs, +HorizonBars], direction-aware.
                        swap = CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                            ep.Direction, ep.HorizonBars, ep.CreatedTimestampUtcMs, quote.RealizedFinancing.Value);
                    }
                    else if (ep.Financing.HasValue && ep.CreatedTimestampUtcMs > 0L)
                    {
                        swap = CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                            ep.Direction, ep.HorizonBars, ep.CreatedTimestampUtcMs, ep.Financing.Value);
                    }
                    else
                    {
                        swap = quote.RealizedSwapBpsPerDay * (ep.HorizonBars / 24d);
                    }
                    if (!double.IsFinite(swap) || swap < 0d)
                    {
                        node = next;
                        continue;
                    }
                    var slip = quote.RealizedSlippageBps;
                    var totalCostBps = spread + comm + swap + 2d * slip;
                    if (totalCostBps <= 0d && ep.ExpectedCostBps > 0d)
                        totalCostBps = ep.ExpectedCostBps;

                    var netBps = grossBps - totalCostBps;
                    if (double.IsFinite(netBps))
                    {
                        var clippedTarget = Clip(netBps, _config.TargetClipBps);
                        UpdateBayesianRls(ep.Features, clippedTarget);
                        UpdateQuadraticFtrl(ep.ExpertPredictionsBps, clippedTarget);
                        _maturedCount++;
                        matured.Add(new ShadowMaturedOutcome(
                            ep.Symbol, ep.Direction, ep.HorizonBars,
                            ep.CreatedBarIndex, currentBarIndex,
                            grossBps, totalCostBps, netBps,
                            ep.FamilyId, ep.Timeframe, ep.PredictedGrossEdgeBps, ep.VolatilityRatio));
                    }
                }
            }
            node = next;
        }

        return matured;
    }

    /// <summary>
    /// Evaluates the causal shadow context for a candidate feature vector and expert predictions.
    /// Returns a zero-prior, fail-closed evaluation when MaturedCount &lt; MinMaturedEpisodes.
    /// </summary>
    public ShadowContextEvaluation EvaluateContext(
        ReadOnlySpan<double> features,
        ReadOnlySpan<double> expertPredictionsBps)
    {
        var weightsCopy = (double[])_expertWeights.Clone();
        if (features.Length != _d || expertPredictionsBps.Length != _k)
        {
            return new ShadowContextEvaluation(0d, 0d, 0d, 0d, Array.AsReadOnly(weightsCopy), _maturedCount, false);
        }

        var clippedX = new double[_d];
        for (var i = 0; i < _d; i++)
        {
            if (!double.IsFinite(features[i]))
                return new ShadowContextEvaluation(0d, 0d, 0d, 0d, Array.AsReadOnly(weightsCopy), _maturedCount, false);
            clippedX[i] = Clip(features[i], _config.FeatureClip);
        }

        double rlsPred = 0d;
        for (var i = 0; i < _d; i++) rlsPred += _beta[i] * clippedX[i];

        double ftrlPred = 0d;
        for (var i = 0; i < _k; i++)
        {
            var ep = double.IsFinite(expertPredictionsBps[i]) ? Clip(expertPredictionsBps[i], _config.TargetClipBps) : 0d;
            ftrlPred += _expertWeights[i] * ep;
        }

        var quad = QuadraticForm(clippedX);
        var predVar = quad * ResidualVarianceBps2;
        var uncertainty = predVar > 0d && double.IsFinite(predVar) ? Math.Sqrt(predVar) : 0d;

        var isReady = _maturedCount >= _config.MinMaturedEpisodes;
        if (!isReady || !double.IsFinite(rlsPred) || !double.IsFinite(ftrlPred))
        {
            return new ShadowContextEvaluation(0d, 0d, uncertainty, 0d, Array.AsReadOnly(weightsCopy), _maturedCount, false);
        }

        var lowerBound = rlsPred - _config.LowerBoundZ * uncertainty;
        if (!double.IsFinite(lowerBound)) lowerBound = 0d;

        return new ShadowContextEvaluation(
            RlsPredictedNetBps: rlsPred,
            FtrlAggregatedNetBps: ftrlPred,
            UncertaintyBps: uncertainty,
            LowerBoundNetBps: lowerBound,
            ExpertWeights: Array.AsReadOnly(weightsCopy),
            MaturedEpisodes: _maturedCount,
            IsReady: true);
    }

    public bool AreWeightsFinite()
    {
        for (var i = 0; i < _d; i++)
        {
            if (!double.IsFinite(_beta[i])) return false;
            for (var j = 0; j < _d; j++)
                if (!double.IsFinite(_p[i, j])) return false;
        }
        for (var i = 0; i < _k; i++)
        {
            if (!double.IsFinite(_expertWeights[i]) || !double.IsFinite(_cumLossGrad[i])) return false;
        }
        return true;
    }

    private void UpdateBayesianRls(double[] x, double y)
    {
        // Track A PR-A1 (A1-bis, MXM QUANT RESEARCHER ask-77pah2): prior-anchored Cholesky information-form RLS.
        //   H_t = rho * H_{t-1} + (1 - rho) * lambda0 * I + x x^T     (H_t >= lambda0 * I forever: SPD, no nullspace blow-up)
        //   g_t = rho * g_{t-1} + x y
        //   H_t = L L^T (exact Cholesky); theta = H_t^{-1} g_t; P_t = H_t^{-1} (predictive variance x^T P x = ||L^{-1} x||^2).
        // Replaces the covariance-form update whose diagonal-only clamp broke PSD and froze 93.24% of updates.
        var rho = _config.ForgettingFactor;
        var lambda0 = _config.InformationAnchorLambda0;
        var yHat = 0d;
        for (var i = 0; i < _d; i++) yHat += _beta[i] * x[i];
        var err = y - yHat;

        var hNew = new double[_d, _d];
        var gNew = new double[_d];
        for (var i = 0; i < _d; i++)
        {
            for (var j = 0; j < _d; j++)
                hNew[i, j] = rho * _h[i, j] + (i == j ? (1d - rho) * lambda0 : 0d) + x[i] * x[j];
            gNew[i] = rho * _g[i] + x[i] * y;
        }
        var l = new double[_d, _d];
        if (!TryCholesky(hNew, l)) { _rlsRejectedUpdates++; return; }
        var theta = CholeskySolve(l, gNew);
        for (var i = 0; i < _d; i++) if (!double.IsFinite(theta[i])) { _rlsRejectedUpdates++; return; }

        for (var i = 0; i < _d; i++)
        {
            _g[i] = gNew[i];
            _beta[i] = theta[i];
            for (var j = 0; j < _d; j++) { _h[i, j] = hNew[i, j]; _l[i, j] = l[i, j]; }
        }
        // P = H^{-1} column by column (kept for the existing predictive-variance / IsFinite consumers).
        var e = new double[_d];
        for (var c = 0; c < _d; c++)
        {
            for (var i = 0; i < _d; i++) e[i] = i == c ? 1d : 0d;
            var col = CholeskySolve(l, e);
            for (var i = 0; i < _d; i++) _p[i, c] = col[i];
        }
        for (var i = 0; i < _d; i++)
            for (var j = i + 1; j < _d; j++) { var m = 0.5d * (_p[i, j] + _p[j, i]); _p[i, j] = m; _p[j, i] = m; }
        _rlsAcceptedUpdates++;

        _nEff = rho * _nEff + 1d;
        _rss = rho * _rss + err * err;
    }

    private static bool TryCholesky(double[,] a, double[,] l)
    {
        var n = a.GetLength(0);
        for (var i = 0; i < n; i++)
            for (var j = 0; j <= i; j++)
            {
                var sum = a[i, j];
                for (var k = 0; k < j; k++) sum -= l[i, k] * l[j, k];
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
        return true;
    }

    private static double[] ForwardSolve(double[,] l, double[] b)
    {
        var n = b.Length; var z = new double[n];
        for (var i = 0; i < n; i++) { var s = b[i]; for (var k = 0; k < i; k++) s -= l[i, k] * z[k]; z[i] = s / l[i, i]; }
        return z;
    }

    private static double[] CholeskySolve(double[,] l, double[] b)
    {
        var n = b.Length; var z = ForwardSolve(l, b); var xs = new double[n];
        for (var i = n - 1; i >= 0; i--) { var s = z[i]; for (var k = i + 1; k < n; k++) s -= l[k, i] * xs[k]; xs[i] = s / l[i, i]; }
        return xs;
    }

    /// <summary>Smallest diagonal entry of the Cholesky factor L of the information matrix H (strictly &gt; 0 = SPD).</summary>
    public double RlsCholeskyMinDiagonal()
    {
        var m = double.PositiveInfinity;
        for (var i = 0; i < _d; i++) m = Math.Min(m, _l[i, i]);
        return m;
    }

    /// <summary>Smallest eigenvalue of the information matrix H (guaranteed &gt;= InformationAnchorLambda0 after warm-up).</summary>
    public double RlsInformationMinEigenvalue()
    {
        var ev = JacobiEigen((double[,])_h.Clone(), out _);
        var min = double.PositiveInfinity;
        foreach (var v in ev) if (v < min) min = v;
        return min;
    }

    /// <summary>Predictive variance x^T H^{-1} x = ||L^{-1} x||^2 (strictly positive for x != 0).</summary>
    public double RlsPredictiveVariance(IReadOnlyList<double> x)
    {
        if (x is null || x.Count != _d) throw new ArgumentException("x dimension mismatch", nameof(x));
        var b = new double[_d]; for (var i = 0; i < _d; i++) b[i] = x[i];
        var z = ForwardSolve(_l, b);
        var q = 0d; foreach (var v in z) q += v * v;
        return q;
    }

    private void UpdateQuadraticFtrl(double[] expertPredsBps, double realizedNetBps)
    {
        // Quadratic loss l_k = ((pred_k - y) / scale)^2; accumulate gradient / loss for each expert.
        const double lossScale = 100d;
        for (var i = 0; i < _k; i++)
        {
            var diff = (expertPredsBps[i] - realizedNetBps) / lossScale;
            var sqLoss = diff * diff;
            if (sqLoss > 25d) sqLoss = 25d; // bounded loss prevents single outlier domination
            _cumLossGrad[i] += sqLoss;
        }

        // FTRL with adaptive quadratic regularizer eta * sqrt(t + 1) around uniform prior w_0 = 1/K:
        // argmin_{w in simplex} <G, w> + 0.5 * eta * sqrt(t+1) * ||w - w_0||^2
        // = ProjectOntoSimplex(w_0 - G / (eta * sqrt(t+1))). Zero Math.Exp!
        var stepDenom = _config.FtrlRegularization * Math.Sqrt(_maturedCount + 1d);
        var uniform = 1d / _k;
        var raw = new double[_k];
        for (var i = 0; i < _k; i++)
            raw[i] = uniform - _cumLossGrad[i] / stepDenom;

        ProjectOntoSimplex(raw, _expertWeights);
    }

    /// <summary>
    /// Exact deterministic Euclidean projection onto the probability simplex {w >= 0, sum(w) = 1}
    /// (Duchi et al. 2008). Uses only comparisons and + - * / (zero Math.Exp).
    /// </summary>
    private static void ProjectOntoSimplex(double[] v, double[] dest)
    {
        var n = v.Length;
        var u = (double[])v.Clone();
        Array.Sort(u);
        Array.Reverse(u);

        double cssv = 0d;
        int rho = -1;
        for (var i = 0; i < n; i++)
        {
            cssv += u[i];
            var t = (cssv - 1d) / (i + 1d);
            if (u[i] - t > 0d)
                rho = i;
        }

        double theta = 0d;
        if (rho >= 0)
        {
            double sum = 0d;
            for (var i = 0; i <= rho; i++) sum += u[i];
            theta = (sum - 1d) / (rho + 1d);
        }

        double total = 0d;
        for (var i = 0; i < n; i++)
        {
            var val = v[i] - theta;
            dest[i] = val > 0d ? val : 0d;
            total += dest[i];
        }

        if (total > 0d && double.IsFinite(total))
        {
            for (var i = 0; i < n; i++) dest[i] /= total;
        }
        else
        {
            var uniform = 1d / n;
            for (var i = 0; i < n; i++) dest[i] = uniform;
        }
    }

    private double QuadraticForm(double[] x)
    {
        var sum = 0d;
        for (var i = 0; i < _d; i++)
        {
            var row = 0d;
            for (var j = 0; j < _d; j++) row += _p[i, j] * x[j];
            sum += x[i] * row;
        }
        return sum > 0d && double.IsFinite(sum) ? sum : 0d;
    }

    private static double Clip(double value, double bound) =>
        value > bound ? bound : value < -bound ? -bound : value;
}
