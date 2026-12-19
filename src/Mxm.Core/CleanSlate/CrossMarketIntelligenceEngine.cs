// MXM Val 3 — Cross-Market Global Intelligence Engine (strictly causal on closed bars).
//
// Computes deterministic cross-sectional global factors and an O(N^2) causal EWMA
// correlation matrix across the multi-asset universe:
//  * F_USD    : standardized USD factor from USD-containing FX pairs
//  * F_RISK   : standardized global risk-on/risk-off factor from equity indices / risk crosses
//  * F_ENERGY : standardized energy factor from crude / gas / energy instruments
//  * G_VOL    : cross-sectional mean volatility across active symbols
//  * G_DISP   : cross-sectional return dispersion (std dev of returns across symbols)
//  * EWMA Corr: strictly causal O(N^2) pairwise EWMA correlation matrix
//
// Design contract:
//  * Pure C# .NET 10, deterministic, stateless (reconstructible from closed bars),
//    ZERO LocalStorage, ZERO file I/O, ZERO clock, ZERO Random, ZERO Math.Exp
//    (arithmetic strictly restricted to + - * / and Math.Sqrt).
//  * 100% invariant to input symbol ordering (canonical StringComparer.Ordinal sort).
//  * Strictly causal: rejects out-of-order / lookahead timestamps.
// Synthetic checks only; nothing here is an economic qualification.
namespace Mxm.Core.CleanSlate;

public readonly record struct CrossMarketBar(
    string Symbol,
    string AssetClass,
    long TimestampUtcMs,
    decimal Close);

public sealed record CrossMarketConfig
{
    /// <summary>EWMA span for per-symbol volatility; lambda = 1 - 2/(n+1).</summary>
    public int VolatilityEwmaBars { get; init; } = 60;
    /// <summary>EWMA span for pairwise covariance/correlation; lambda = 1 - 2/(n+1).</summary>
    public int CorrelationEwmaBars { get; init; } = 120;
    /// <summary>Minimum pairwise joint observations before exposing non-zero correlation.</summary>
    public int MinCorrelationObservations { get; init; } = 20;
    /// <summary>Symmetric clip bound for standardized returns.</summary>
    public double ReturnZClip { get; init; } = 3.0d;
    /// <summary>Numerical floor for denominator stabilization.</summary>
    public double VarianceFloor { get; init; } = 1e-12d;
}

public readonly record struct CrossMarketGlobalState(
    long TimestampUtcMs,
    double FactorUsd,
    double FactorRisk,
    double FactorEnergy,
    double GlobalVolatility,
    double GlobalDispersion,
    int ActiveSymbols);

public readonly record struct CrossMarketSymbolContext(
    string Symbol,
    long TimestampUtcMs,
    double FactorUsd,
    double FactorRisk,
    double FactorEnergy,
    double GlobalVolatility,
    double GlobalDispersion,
    double SymbolStandardizedReturn,
    double AverageAbsoluteCorrelation,
    bool IsReady);

public sealed class CrossMarketIntelligenceEngine
{
    private static readonly string[] RiskIndexTokens =
    {
        "US500", "US100", "US30", "US2000", "UK100", "GER40", "GER30", "DE40",
        "FRA40", "EU50", "STOXX", "JPN225", "JP225", "HK50", "AUS200", "SPA35",
        "SWI20", "NAS100", "SPX500", "NDX"
    };

    private static readonly string[] EnergyTokens =
    {
        "CRUDE", "BRENT", "WTI", "NGAS", "NATGAS", "OIL", "GASOLINE", "HEATING"
    };

    private readonly CrossMarketConfig _config;
    private readonly double _volLambda;
    private readonly double _corrLambda;
    private readonly Dictionary<string, SymbolSeries> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<(string A, string B), PairStats> _pairs = new();
    private long _clockMs = long.MinValue;
    private CrossMarketGlobalState _latestState = new(long.MinValue, 0d, 0d, 0d, 0d, 0d, 0);

    private sealed class SymbolSeries
    {
        public string AssetClass = string.Empty;
        public double LastClose;
        public bool HasClose;
        public double EwmaVar;
        public double LastReturn;
        public double LastZ;
        public int ReturnCount;
        public long LastTimestampMs = long.MinValue;
    }

    private sealed class PairStats
    {
        public double Cov;
        public double VarA;
        public double VarB;
        public int Count;
    }

    public CrossMarketIntelligenceEngine(CrossMarketConfig? config = null)
    {
        _config = config ?? new CrossMarketConfig();
        if (_config.VolatilityEwmaBars < 2) throw new ArgumentOutOfRangeException(nameof(config), "VolatilityEwmaBars must be >= 2.");
        if (_config.CorrelationEwmaBars < 2) throw new ArgumentOutOfRangeException(nameof(config), "CorrelationEwmaBars must be >= 2.");
        if (_config.MinCorrelationObservations < 1) throw new ArgumentOutOfRangeException(nameof(config), "MinCorrelationObservations must be >= 1.");
        if (!(_config.ReturnZClip > 0d) || !double.IsFinite(_config.ReturnZClip))
            throw new ArgumentOutOfRangeException(nameof(config), "ReturnZClip must be finite and > 0.");
        if (!(_config.VarianceFloor > 0d) || !double.IsFinite(_config.VarianceFloor))
            throw new ArgumentOutOfRangeException(nameof(config), "VarianceFloor must be finite and > 0.");

        _volLambda = 1d - 2d / (_config.VolatilityEwmaBars + 1d);
        _corrLambda = 1d - 2d / (_config.CorrelationEwmaBars + 1d);
    }

    public CrossMarketGlobalState LatestState => _latestState;

    /// <summary>
    /// Consumes all closed bars sharing timestampUtcMs atomically in canonical Ordinal symbol order.
    /// Input order is irrelevant (100% permutation-invariant). Rejects out-of-order timestamps.
    /// </summary>
    public CrossMarketGlobalState OnTimestampClosed(long timestampUtcMs, IReadOnlyList<CrossMarketBar> closedBars)
    {
        ArgumentNullException.ThrowIfNull(closedBars);
        if (timestampUtcMs <= _clockMs)
            throw new ArgumentException($"Out-of-order timestamp {timestampUtcMs} <= clock {_clockMs}.");
        _clockMs = timestampUtcMs;

        if (closedBars.Count == 0)
        {
            _latestState = new CrossMarketGlobalState(timestampUtcMs, 0d, 0d, 0d, 0d, 0d, 0);
            return _latestState;
        }

        // Canonical sort for strict permutation invariance.
        var ordered = new List<CrossMarketBar>(closedBars.Count);
        for (var i = 0; i < closedBars.Count; i++)
        {
            var b = closedBars[i];
            if (b.TimestampUtcMs != timestampUtcMs)
                throw new ArgumentException($"Bar timestamp {b.TimestampUtcMs} for {b.Symbol} != batch timestamp {timestampUtcMs}.");
            ordered.Add(b);
        }
        ordered.Sort((a, b) => string.CompareOrdinal(a.Symbol, b.Symbol));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var updatedSymbols = new List<(string Symbol, SymbolSeries Series)>(ordered.Count);

        // Phase 1: update per-symbol returns, EWMA volatility, and standardized returns.
        for (var i = 0; i < ordered.Count; i++)
        {
            var bar = ordered[i];
            if (!seen.Add(bar.Symbol))
                throw new ArgumentException($"Duplicate symbol '{bar.Symbol}' at timestamp {timestampUtcMs}.");
            if (bar.Close <= 0m)
                continue;

            var close = (double)bar.Close;
            if (!double.IsFinite(close) || close <= 0d)
                continue;

            if (!_symbols.TryGetValue(bar.Symbol, out var s))
            {
                s = new SymbolSeries { AssetClass = bar.AssetClass ?? string.Empty };
                _symbols[bar.Symbol] = s;
            }
            else if (!string.IsNullOrEmpty(bar.AssetClass))
            {
                s.AssetClass = bar.AssetClass;
            }

            if (s.HasClose && s.LastClose > 0d)
            {
                var r = close / s.LastClose - 1d;
                if (double.IsFinite(r))
                {
                    s.ReturnCount++;
                    var sq = r * r;
                    s.EwmaVar = s.ReturnCount <= _config.VolatilityEwmaBars
                        ? s.EwmaVar + (sq - s.EwmaVar) / s.ReturnCount
                        : _volLambda * s.EwmaVar + (1d - _volLambda) * sq;
                    var sigma = Math.Sqrt(s.EwmaVar > _config.VarianceFloor ? s.EwmaVar : _config.VarianceFloor);
                    s.LastReturn = r;
                    s.LastZ = Clip(r / sigma, _config.ReturnZClip);
                    s.LastTimestampMs = timestampUtcMs;
                    updatedSymbols.Add((bar.Symbol, s));
                }
            }

            s.LastClose = close;
            s.HasClose = true;
        }

        // Phase 2: update O(N^2) causal pairwise EWMA covariance/variance across simultaneously updated symbols.
        var m = updatedSymbols.Count;
        for (var i = 0; i < m; i++)
        {
            var (symA, sA) = updatedSymbols[i];
            var rA = sA.LastReturn;
            var rA2 = rA * rA;
            for (var j = i + 1; j < m; j++)
            {
                var (symB, sB) = updatedSymbols[j];
                var rB = sB.LastReturn;
                var rB2 = rB * rB;
                var key = (symA, symB); // already canonical since updatedSymbols is sorted Ordinal
                if (!_pairs.TryGetValue(key, out var p))
                {
                    p = new PairStats();
                    _pairs[key] = p;
                }
                p.Count++;
                var prod = rA * rB;
                if (p.Count <= _config.CorrelationEwmaBars)
                {
                    var invN = 1d / p.Count;
                    p.Cov += (prod - p.Cov) * invN;
                    p.VarA += (rA2 - p.VarA) * invN;
                    p.VarB += (rB2 - p.VarB) * invN;
                }
                else
                {
                    var oneMinus = 1d - _corrLambda;
                    p.Cov = _corrLambda * p.Cov + oneMinus * prod;
                    p.VarA = _corrLambda * p.VarA + oneMinus * rA2;
                    p.VarB = _corrLambda * p.VarB + oneMinus * rB2;
                }
            }
        }

        // Phase 3: compute cross-sectional global factors F_USD, F_RISK, F_ENERGY, G_VOL, G_DISP.
        double usdSum = 0d; int usdCount = 0;
        double riskSum = 0d; int riskCount = 0;
        double energySum = 0d; int energyCount = 0;
        double volSum = 0d;
        double retSum = 0d;

        for (var i = 0; i < m; i++)
        {
            var (sym, s) = updatedSymbols[i];
            var sigma = Math.Sqrt(s.EwmaVar > 0d ? s.EwmaVar : 0d);
            volSum += sigma;
            retSum += s.LastReturn;

            var usdSign = GetUsdFactorSign(sym);
            if (usdSign != 0)
            {
                usdSum += usdSign * s.LastZ;
                usdCount++;
            }

            var riskSign = GetRiskFactorSign(sym, s.AssetClass);
            if (riskSign != 0)
            {
                riskSum += riskSign * s.LastZ;
                riskCount++;
            }

            if (IsEnergySymbol(sym, s.AssetClass))
            {
                energySum += s.LastZ;
                energyCount++;
            }
        }

        var fUsd = usdCount > 0 ? usdSum / usdCount : 0d;
        var fRisk = riskCount > 0 ? riskSum / riskCount : 0d;
        var fEnergy = energyCount > 0 ? energySum / energyCount : 0d;
        var gVol = m > 0 ? volSum / m : 0d;

        double gDisp = 0d;
        if (m > 1)
        {
            var meanRet = retSum / m;
            var dispVar = 0d;
            for (var i = 0; i < m; i++)
            {
                var diff = updatedSymbols[i].Series.LastReturn - meanRet;
                dispVar += diff * diff;
            }
            gDisp = Math.Sqrt(dispVar / m);
        }

        _latestState = new CrossMarketGlobalState(
            TimestampUtcMs: timestampUtcMs,
            FactorUsd: double.IsFinite(fUsd) ? fUsd : 0d,
            FactorRisk: double.IsFinite(fRisk) ? fRisk : 0d,
            FactorEnergy: double.IsFinite(fEnergy) ? fEnergy : 0d,
            GlobalVolatility: double.IsFinite(gVol) ? gVol : 0d,
            GlobalDispersion: double.IsFinite(gDisp) ? gDisp : 0d,
            ActiveSymbols: m);

        return _latestState;
    }

    /// <summary>
    /// Returns the strictly causal EWMA correlation between symbolA and symbolB in [-1, 1].
    /// Returns 1.0 when symbolA == symbolB, and 0.0 when insufficient joint observations exist.
    /// </summary>
    public double GetCorrelation(string symbolA, string symbolB)
    {
        if (string.Equals(symbolA, symbolB, StringComparison.Ordinal))
            return 1d;

        var key = string.CompareOrdinal(symbolA, symbolB) < 0
            ? (symbolA, symbolB)
            : (symbolB, symbolA);

        if (!_pairs.TryGetValue(key, out var p) || p.Count < _config.MinCorrelationObservations)
            return 0d;

        var denom = Math.Sqrt(p.VarA * p.VarB) + _config.VarianceFloor;
        if (!(denom > 0d) || !double.IsFinite(denom))
            return 0d;

        var rho = p.Cov / denom;
        if (!double.IsFinite(rho)) return 0d;
        return rho > 1d ? 1d : rho < -1d ? -1d : rho;
    }

    /// <summary>
    /// Exposes the cross-market context vector for a symbol at the latest closed timestamp.
    /// </summary>
    public CrossMarketSymbolContext GetSymbolContext(string symbol)
    {
        if (!_symbols.TryGetValue(symbol, out var s) || s.ReturnCount < 1)
        {
            return new CrossMarketSymbolContext(
                symbol, _latestState.TimestampUtcMs,
                _latestState.FactorUsd, _latestState.FactorRisk, _latestState.FactorEnergy,
                _latestState.GlobalVolatility, _latestState.GlobalDispersion,
                0d, 0d, false);
        }

        double absCorrSum = 0d;
        int corrCount = 0;
        // Iterate in canonical order to guarantee floating-point summation determinism.
        var otherSymbols = new List<string>(_symbols.Keys);
        otherSymbols.Sort(StringComparer.Ordinal);
        for (var i = 0; i < otherSymbols.Count; i++)
        {
            var other = otherSymbols[i];
            if (string.Equals(other, symbol, StringComparison.Ordinal)) continue;
            var key = string.CompareOrdinal(symbol, other) < 0 ? (symbol, other) : (other, symbol);
            if (_pairs.TryGetValue(key, out var p) && p.Count >= _config.MinCorrelationObservations)
            {
                var c = GetCorrelation(symbol, other);
                absCorrSum += c < 0d ? -c : c;
                corrCount++;
            }
        }

        var avgAbsCorr = corrCount > 0 ? absCorrSum / corrCount : 0d;
        var isReady = s.ReturnCount >= _config.MinCorrelationObservations && _latestState.ActiveSymbols > 0;

        return new CrossMarketSymbolContext(
            Symbol: symbol,
            TimestampUtcMs: _latestState.TimestampUtcMs,
            FactorUsd: _latestState.FactorUsd,
            FactorRisk: _latestState.FactorRisk,
            FactorEnergy: _latestState.FactorEnergy,
            GlobalVolatility: _latestState.GlobalVolatility,
            GlobalDispersion: _latestState.GlobalDispersion,
            SymbolStandardizedReturn: s.LastZ,
            AverageAbsoluteCorrelation: double.IsFinite(avgAbsCorr) ? avgAbsCorr : 0d,
            IsReady: isReady);
    }

    private static int GetUsdFactorSign(string symbol)
    {
        if (symbol.Length == 6)
        {
            var baseCcy = symbol[..3];
            var quoteCcy = symbol[3..];
            if (string.Equals(baseCcy, "USD", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(quoteCcy, "USD", StringComparison.OrdinalIgnoreCase)) return -1;
        }
        return 0;
    }

    private static int GetRiskFactorSign(string symbol, string assetClass)
    {
        if (assetClass.Contains("INDEX", StringComparison.OrdinalIgnoreCase) ||
            assetClass.Contains("EQUITY", StringComparison.OrdinalIgnoreCase) ||
            ContainsAny(symbol, RiskIndexTokens))
            return 1;

        if (string.Equals(symbol, "AUDUSD", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(symbol, "NZDUSD", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(symbol, "AUDJPY", StringComparison.OrdinalIgnoreCase))
            return 1;

        if (string.Equals(symbol, "USDJPY", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(symbol, "USDCHF", StringComparison.OrdinalIgnoreCase))
            return 0; // handled by F_USD

        return 0;
    }

    private static bool IsEnergySymbol(string symbol, string assetClass) =>
        assetClass.Contains("ENERGY", StringComparison.OrdinalIgnoreCase) ||
        ContainsAny(symbol, EnergyTokens);

    private static bool ContainsAny(string value, string[] tokens)
    {
        for (var i = 0; i < tokens.Length; i++)
        {
            if (value.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static double Clip(double value, double bound) =>
        value > bound ? bound : value < -bound ? -bound : value;
}
