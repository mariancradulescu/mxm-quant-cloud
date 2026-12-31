// MXM Wave 2 clean-slate continuous drawdown risk allocator for the single
// common 300 EUR portfolio (clean_slate_alpha_architecture.md §4.3).
//
//  * decimal is authoritative for every money quantity (equity, peak, floor,
//    worst-case loss, margin, volume); only the breaker statistic uses double;
//  * one common book, never a reset of capital or of the equity peak: the
//    allocator has NO default peak. This Wave 2 allocator is the canonical
//    OWNER_SPEC historical qualification profile ONLY: one common EUR300
//    initial book, no deposits or resets (OWNER_SPEC:8/:11); a fresh account
//    whose starting capital is not exactly 300 EUR is Unknown (fail-closed) and
//    there is NO external cash-flow API. Live flexible capital and
//    broker-verified deposit/withdrawal peak adjustment are DEFERRED to the
//    subsequent Mxm.Cloud integration, wired directly to Algo.Transactions with
//    real broker provenance (MAI-10 R5-B1(a)); see
//    docs/wave2-clean-slate-disclosures.md. ZERO STORAGE means the peak is rebuilt
//    at every (re)start from broker history (ReconstructedPeakState); an
//    unknown peak fails closed (every admission REJECT_PEAK_UNBOUNDED_FAIL_CLOSED,
//    FloorGuard returns the whole book, Pending first) (MAI-6 B1);
//  * continuous floor F_t = 0.70 * Peak + 0.02 * Peak (DD strictly < 30% with
//    a 2% safety buffer), checked on Held + Pending with stop, adverse
//    slippage/spread, gap reserve and close cost; no diversification credit;
//  * Granularity Law: a cycle whose frontier or WCL volume is below the broker
//    minimum is REJECTED, never rounded up to the minimum;
//  * Val 1C (R3 v3 §6B, min-lot lockout): the fixed factor cap (0.40 x room) is
//    RETIRED. Tail risk is the common-scenario CVaR at its most conservative level
//    (every Held + Pending exposure and the candidate hit stop + slippage + gap +
//    costs together, co-monotone, no diversification credit), i.e. the Held +
//    Pending WCL sum; correlations are included by construction as the rho = 1
//    upper bound. Every admission keeps E - CVaR >= F + R (re-entry reserve
//    R = ReentryReserveLots x WCL_min of the candidate), with ONE exception: a
//    single minimum-lot entry on an EMPTY book, admitted only if E - WCL_min >= F
//    (gap included), so DD < 30% holds in the modeled worst case. The loss of the
//    option to trade enters the value function: the frontier's ruin barrier is
//    F + R (the re-entry option), not F. Peak stays monotone; no reset, no
//    round-up, no deposit, no gap relaxation;
//  * no LocalStorage, file I/O or network; AccessRights.None compatible.
namespace Mxm.Core.CleanSlate;

public enum CleanSlateExposureKind { Held, Pending }

/// <summary>
/// An open position (Held, ReferencePrice = current executable exit price) or a
/// pending order (Pending, ReferencePrice = worst admissible fill price).
/// EurPerUnitPerPrice converts one unit and one price point into EUR.
/// </summary>
public sealed record CleanSlateExposure(
    string Id,
    string Symbol,
    string Factor,
    string Family,
    CleanSlateExposureKind Kind,
    decimal VolumeUnits,
    decimal ReferencePrice,
    decimal StopPrice,
    decimal AdverseSlippagePrice,
    decimal EurPerUnitPerPrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal CloseCostEur,
    decimal EntryCostEur,
    decimal MarginEur,
    decimal? ObservedMarketPrice = null);

public sealed record CleanSlateCandidate(
    string Symbol,
    string Factor,
    string Family,
    int Direction,
    decimal ReferencePrice,
    decimal StopDistancePrice,
    decimal AdverseSlippagePrice,
    decimal EurPerUnitPerPrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal ExpectedGrossPerUnitEur,
    decimal ExpectedCostPerUnitEur,
    decimal SigmaCyclePerUnitEur,
    decimal MarginPerUnitEur,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    double ScoreLowerBound,
    decimal? ObservedMarketPrice = null);

public sealed record CleanSlateBreakerState(bool Tripped, double HacLowerBound, int Cycles);

public sealed record CleanSlateDecision(
    bool Admitted,
    string Reason,
    decimal VolumeUnits,
    decimal EquityEur,
    decimal PeakEquityEur,
    decimal FloorEur,
    decimal HeldPendingWorstCaseEur,
    decimal WorstCaseNewEur,
    decimal FrontierVolume,
    decimal WclVolume,
    decimal FactorVolume,
    decimal MarginVolume,
    bool BreakerTripped)
{
    /// <summary>
    /// Val 1C: FactorVolume now carries the volume admissible above F + R (the re-entry reserve); the fixed 0.40 factor cap is
    /// retired. ReentryReserveEur is the reserve R of the decision (0 when refused before sizing); ReentryException is true only
    /// for the single empty-book minimum-lot re-entry admitted against F.
    /// </summary>
    public decimal ReentryReserveEur { get; init; }
    public bool ReentryException { get; init; }
}

/// <summary>Causal family circuit breaker: HAC lower bound of realized net IR over 8 weeks.</summary>
public static class CleanSlateFamilyCircuitBreaker
{
    public const long WindowMs = 8L * 7L * 86_400_000L;
    public const double TripLevel = -0.02d;
    public const double RequiredScoreWhenTripped = 0.02d;
    public const double LowerBoundZ = 1.645d;
    public const int MinimumCycles = 8;

    /// <summary>
    /// Wave 1A: the ONLY breaker input definition. Realized net IR of a closed cycle = realized NET EUR / one-sigma EUR risk
    /// at entry (σ_H × p × units × cv) for the closed units. TripLevel (-0.02) and RequiredScoreWhenTripped are expressed in
    /// this unit; NET / equity (a return on the book) is a different physical quantity and must never be fed here.
    /// A non-positive σ contributes 0 (Wave2Eval historical behaviour, preserved).
    /// </summary>
    public static double RealizedNetIr(decimal realizedNetEur, decimal sigmaEurAtEntry) =>
        sigmaEurAtEntry > 0m ? (double)(realizedNetEur / sigmaEurAtEntry) : 0d;

    /// <summary>
    /// Uses only cycles closed at or before nowUnixMs and inside the trailing
    /// 8-week window (no calendar reset: the window simply slides).
    /// Newey-West (Bartlett) long-run variance with the given lag.
    /// </summary>
    public static CleanSlateBreakerState Evaluate(long nowUnixMs, IEnumerable<(long CloseUnixMs, double NetIr)> cycles, int hacLag = 4)
    {
        if (hacLag < 0) throw new ArgumentException("HAC lag must be non-negative.");
        var window = cycles
            .Where(c => c.CloseUnixMs <= nowUnixMs && c.CloseUnixMs > nowUnixMs - WindowMs)
            .OrderBy(c => c.CloseUnixMs)
            .Select(c => c.NetIr)
            .ToArray();
        var n = window.Length;
        if (n < MinimumCycles) return new CleanSlateBreakerState(false, double.NaN, n);
        if (window.Any(v => double.IsNaN(v) || double.IsInfinity(v))) throw new ArgumentException("Realized IR must be finite.");
        var mean = 0d;
        foreach (var v in window) mean += v;
        mean /= n;
        double Gamma(int lag)
        {
            var s = 0d;
            for (var t = lag; t < n; t++) s += (window[t] - mean) * (window[t - lag] - mean);
            return s / n;
        }
        var longRun = Gamma(0);
        var maxLag = Math.Min(hacLag, n - 1);
        for (var l = 1; l <= maxLag; l++) longRun += 2d * (1d - l / (maxLag + 1d)) * Gamma(l);
        if (longRun < 0d) longRun = 0d;
        var lower = mean - LowerBoundZ * Math.Sqrt(longRun / n);
        return new CleanSlateBreakerState(lower < TripLevel, lower, n);
    }
}

/// <summary>
/// Provenance-carrying equity peak for a (re)started allocator. Under ZERO
/// STORAGE the peak must be reconstructed causally from the broker history
/// (deals / transactions / equity marks) at every start. A known peak is
/// strictly positive; an unknown peak fails closed.
/// Note: discrete equity marks give a lower bound of the true intrabar peak.
/// </summary>
public sealed record ReconstructedPeakState
{
    private ReconstructedPeakState(bool isKnown, decimal peakEquityEur, string provenance)
    {
        IsKnown = isKnown;
        PeakEquityEur = peakEquityEur;
        Provenance = provenance;
    }

    public bool IsKnown { get; }
    public decimal PeakEquityEur { get; }
    public string Provenance { get; }

    /// <summary>Peak cannot be bounded (no or unreadable broker history): fail closed.</summary>
    public static ReconstructedPeakState Unknown(string reason) =>
        new(false, 0m, string.IsNullOrWhiteSpace(reason) ? "PEAK_PROVENANCE_MISSING" : reason);

    /// <summary>
    /// Fresh account (MAI-7 B1): Known(300) ONLY with explicit broker proof of zero
    /// closed deals AND zero transactions AND a non-empty provenance. Any other
    /// case (including negative counts) is Unknown: fail-closed. MAI-10 R5-B2: the
    /// starting capital must be exactly the canonical 300 EUR OWNER_SPEC initial
    /// book; any other starting capital (e.g. 50, 250, 1000) is Unknown
    /// (fail-closed). Flexible live starting capital is deferred to the Mxm.Cloud
    /// integration (see docs/wave2-clean-slate-disclosures.md).
    /// </summary>
    public static ReconstructedPeakState FreshAccount(int verifiedClosedDealCount, int verifiedTransactionCount, string provenance,
        decimal startingCapitalEur = NativeContinuousRiskAllocator.InitialCapitalEur)
    {
        if (verifiedClosedDealCount != 0 || verifiedTransactionCount != 0)
            return Unknown("PEAK_FRESH_ACCOUNT_UNPROVEN_HISTORY:deals=" + verifiedClosedDealCount + ":tx=" + verifiedTransactionCount);
        if (string.IsNullOrWhiteSpace(provenance)) return Unknown("PEAK_PROVENANCE_MISSING");
        if (startingCapitalEur != NativeContinuousRiskAllocator.InitialCapitalEur)
            return Unknown("PEAK_FRESH_ACCOUNT_NON_CANONICAL_STARTING_CAPITAL:" + startingCapitalEur.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new(true, NativeContinuousRiskAllocator.InitialCapitalEur, provenance);
    }

    /// <summary>
    /// Known peak with provenance. A non-positive value is rejected (ArgumentException). MAI-11 R6-B1:
    /// under the canonical OWNER_SPEC 300 EUR profile (one initial EUR300 book, no deposits), a peak is
    /// at least the initial 300 EUR, so a positive peak below 300 EUR is Unknown (fail-closed),
    /// exactly like FreshAccount with a non-canonical start.
    /// </summary>
    public static ReconstructedPeakState Known(decimal peakEquityEur, string provenance)
    {
        if (string.IsNullOrWhiteSpace(provenance)) throw new ArgumentException("Peak provenance is required.");
        if (peakEquityEur <= 0m)
            throw new ArgumentException("A reconstructed peak must be strictly positive.");
        if (peakEquityEur < NativeContinuousRiskAllocator.InitialCapitalEur)
            return Unknown("PEAK_BELOW_CANONICAL_INITIAL_CAPITAL:" + peakEquityEur.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new(true, peakEquityEur, provenance);
    }

    /// <summary>
    /// Causal reconstruction (MAI-7 B1/N1): peak = max(every equity mark); the peak is
    /// never raised to 300 EUR artificially. Discrete marks are only a LOWER bound of the true peak, so Known is
    /// returned ONLY when the caller proves that the history is anchored at the
    /// account opening (first record = initial deposit) AND reconciled with the
    /// current broker balance, with a non-empty provenance. Otherwise (unanchored,
    /// unreconciled, truncated, empty or null history, blank provenance): Unknown,
    /// which fails closed (REJECT_PEAK_UNBOUNDED_FAIL_CLOSED).
    /// </summary>
    public static ReconstructedPeakState FromEquityHistory(IEnumerable<decimal>? equityMarksEur, bool historyAnchoredAtAccountOpen,
        bool balanceReconciled, string provenance)
    {
        if (!historyAnchoredAtAccountOpen) return Unknown("PEAK_HISTORY_NOT_ANCHORED_AT_ACCOUNT_OPEN");
        if (!balanceReconciled) return Unknown("PEAK_HISTORY_NOT_RECONCILED_WITH_BALANCE");
        if (string.IsNullOrWhiteSpace(provenance)) return Unknown("PEAK_PROVENANCE_MISSING");
        if (equityMarksEur is null) return Unknown("PEAK_PROVENANCE_MISSING_EMPTY_HISTORY");
        var any = false;
        var first = 0m;
        var peak = 0m;
        foreach (var mark in equityMarksEur)
        {
            if (mark < 0m) throw new ArgumentException("Equity marks cannot be negative.");
            if (!any) first = mark;
            any = true;
            if (mark > peak) peak = mark;
        }
        if (!any) return Unknown("PEAK_PROVENANCE_MISSING_EMPTY_HISTORY:" + provenance);
        if (peak <= 0m) return Unknown("PEAK_HISTORY_NON_POSITIVE:" + provenance);
        // MAI-11 R6-B1: an anchored history starts at the account opening (first record = initial
        // deposit). Under the canonical OWNER_SPEC profile that deposit is exactly 300 EUR, and the
        // peak (max of all marks, including the first) is therefore at least 300 EUR. Otherwise Unknown.
        if (first != NativeContinuousRiskAllocator.InitialCapitalEur || peak < NativeContinuousRiskAllocator.InitialCapitalEur)
            return Unknown("PEAK_HISTORY_NON_CANONICAL_INITIAL_CAPITAL:first=" + first.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                           ":peak=" + peak.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new(true, peak, provenance);
    }
}

/// <summary>
/// Continuous risk allocator configuration for the canonical 300 EUR OWNER_SPEC
/// historical qualification profile (MAI-9 / MAI-10). There is no live /
/// historical mode toggle in Wave 2 (MAI-10 R5-B1(a)).
/// Minimum reserve floors are instrument-relative (MAI-10 R5-M1; engineering
/// thresholds, not OWNER limits): the adverse slippage reserve (price units) must
/// be at least MinAdverseSlippageFractionOfPrice * reference price, and, when the
/// instrument can cross the close, the q99 gap reserve (fraction of notional) must
/// be at least MinGapReserveFraction. A reserve below its floor is a missing
/// reserve: mandatory-close in FloorGuard, refused in Evaluate. Both floors may be
/// made stricter but never weaker than their defaults (validated).
/// </summary>
public sealed record ContinuousRiskConfig
{
    public decimal MinAdverseSlippageFractionOfPrice { get; init; } = DefaultMinAdverseSlippageFractionOfPrice;
    public decimal MinGapReserveFraction { get; init; } = DefaultMinGapReserveFraction;
    public decimal FxGapReserveFloor { get; init; } = DefaultFxGapReserveFloor;
    public decimal MetalGapReserveFloor { get; init; } = DefaultMetalGapReserveFloor;
    public decimal IndexGapReserveFloor { get; init; } = DefaultIndexGapReserveFloor;
    public decimal CryptoFlashGapReserveFloor { get; init; } = DefaultCryptoFlashGapReserveFloor;
    public decimal EquityGapReserveFloor { get; init; } = DefaultEquityGapReserveFloor;
    public decimal EnergyGapReserveFloor { get; init; } = DefaultEnergyGapReserveFloor;
    public decimal UnknownGapReserveFloor { get; init; } = DefaultUnknownGapReserveFloor;
    public decimal MaxReferencePriceDeviationFraction { get; init; } = DefaultMaxReferencePriceDeviationFraction;

    /// <summary>0.2 bp of the reference price (EURUSD 1.08 -> 0.0000216, so the legitimate 0.00003 passes; SpotCrude 72 -> 0.00144; ETHUSD 2300 -> 0.046).</summary>
    public const decimal DefaultMinAdverseSlippageFractionOfPrice = 0.00002m;
    /// <summary>10 bp of notional: a q99 gap reserve below 0.1% on a close-crossing instrument is treated as missing (engineering threshold).</summary>
    public const decimal DefaultMinGapReserveFraction = 0.001m;
    /// <summary>Asset-class effective gap floors (MAI-19 RISK-2) keeping continuous DD strictly &lt; 30% under realistic 1.5%-5% single and correlated gaps.</summary>
    public const decimal DefaultFxGapReserveFloor = 0.020m;
    public const decimal DefaultMetalGapReserveFloor = 0.030m;
    public const decimal DefaultIndexGapReserveFloor = 0.025m;
    public const decimal DefaultCryptoFlashGapReserveFloor = 0.050m;
    public const decimal DefaultEquityGapReserveFloor = 0.030m;
    public const decimal DefaultEnergyGapReserveFloor = 0.030m;
    /// <summary>Fail-closed default for an unknown/unlisted factor or symbol (MAI-20 R1-B1): never falls back to 0.1% or 0%.</summary>
    public const decimal DefaultUnknownGapReserveFloor = 0.030m;
    /// <summary>Maximum allowed relative deviation between caller-supplied ReferencePrice and ObservedMarketPrice (MAI-19 M-R7-1 mitigation).</summary>
    public const decimal DefaultMaxReferencePriceDeviationFraction = 0.05m;

    public ContinuousRiskConfig()
    {
    }

    public static ContinuousRiskConfig Create(
        decimal minAdverseSlippageFractionOfPrice = DefaultMinAdverseSlippageFractionOfPrice,
        decimal minGapReserveFraction = DefaultMinGapReserveFraction)
    {
        var c = new ContinuousRiskConfig
        {
            MinAdverseSlippageFractionOfPrice = minAdverseSlippageFractionOfPrice,
            MinGapReserveFraction = minGapReserveFraction,
        };
        c.Validate();
        return c;
    }

    public void Validate()
    {
        if (!(MinAdverseSlippageFractionOfPrice >= DefaultMinAdverseSlippageFractionOfPrice))
            throw new ArgumentException("MinAdverseSlippageFractionOfPrice must be at least the default 0.00002 (never weaker).");
        if (!(MinGapReserveFraction >= DefaultMinGapReserveFraction))
            throw new ArgumentException("MinGapReserveFraction must be at least the default 0.001 (never weaker).");
        if (!(FxGapReserveFloor >= DefaultFxGapReserveFloor))
            throw new ArgumentException("FxGapReserveFloor must be at least the default 0.020 (never weaker).");
        if (!(MetalGapReserveFloor >= DefaultMetalGapReserveFloor))
            throw new ArgumentException("MetalGapReserveFloor must be at least the default 0.030 (never weaker).");
        if (!(IndexGapReserveFloor >= DefaultIndexGapReserveFloor))
            throw new ArgumentException("IndexGapReserveFloor must be at least the default 0.025 (never weaker).");
        if (!(CryptoFlashGapReserveFloor >= DefaultCryptoFlashGapReserveFloor))
            throw new ArgumentException("CryptoFlashGapReserveFloor must be at least the default 0.050 (never weaker).");
        if (!(EquityGapReserveFloor >= DefaultEquityGapReserveFloor))
            throw new ArgumentException("EquityGapReserveFloor must be at least the default 0.030 (never weaker).");
        if (!(EnergyGapReserveFloor >= DefaultEnergyGapReserveFloor))
            throw new ArgumentException("EnergyGapReserveFloor must be at least the default 0.030 (never weaker).");
        if (!(UnknownGapReserveFloor >= DefaultUnknownGapReserveFloor))
            throw new ArgumentException("UnknownGapReserveFloor must be at least the default 0.030 (never weaker).");
        if (!(MaxReferencePriceDeviationFraction > 0m && MaxReferencePriceDeviationFraction <= DefaultMaxReferencePriceDeviationFraction))
            throw new ArgumentException("MaxReferencePriceDeviationFraction must be in (0, 0.05] (never weaker).");
    }

    private static readonly HashSet<string> FxCurrencies = new(StringComparer.OrdinalIgnoreCase)
        { "USD", "EUR", "JPY", "GBP", "CHF", "AUD", "CAD", "NZD", "SEK", "NOK", "DKK", "SGD", "HKD", "MXN", "ZAR", "PLN", "CNH", "CZK", "HUF", "TRY" };
    private static readonly string[] IndexTokens =
        { "US500", "US100", "US30", "US2000", "UK100", "GER40", "GER30", "DE40", "FRA40", "EU50", "STOXX", "JPN225", "JP225", "HK50", "AUS200", "SPA35", "SWI20", "NAS100", "SPX500", "NDX" };
    private static readonly string[] EnergyTokens = { "CRUDE", "BRENT", "WTI", "NGAS", "NATGAS", "OIL", "GASOLINE", "HEATING" };
    private static readonly string[] CryptoTokens =
        { "BTC", "ETH", "SOL", "XRP", "ADA", "DOGE", "LTC", "BCH", "DOT", "LINK", "BNB", "AVAX", "MATIC", "POL", "XLM", "TRX", "UNI", "ATOM", "ETC", "SHIB", "CRYPTO", "ALT" };

    private static bool ContainsAny(string s, string[] tokens)
    {
        foreach (var t in tokens) if (s.Contains(t, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool IsFxPair(string s)
    {
        if (s.Length != 6) return false;
        return FxCurrencies.Contains(s[..3]) && FxCurrencies.Contains(s[3..]);
    }

    /// <summary>
    /// Asset-class gap floor (MAI-19 RISK-2, MAI-20 R1-B1): crypto/altcoins 5%, metals/energy/equities 3%,
    /// indices 2.5%, FX 2%, and any unknown/unlisted factor or symbol the fail-closed 3% default.
    /// </summary>
    internal decimal AssetClassGapFloor(string? factor, string? symbol)
    {
        var f = factor ?? string.Empty;
        var s = symbol ?? string.Empty;
        decimal floor;
        if (ContainsAny(f, CryptoTokens) || ContainsAny(s, CryptoTokens)) floor = CryptoFlashGapReserveFloor;
        else if (f.Contains("METAL", StringComparison.OrdinalIgnoreCase) || s.StartsWith("XAU", StringComparison.OrdinalIgnoreCase) ||
                 s.StartsWith("XAG", StringComparison.OrdinalIgnoreCase) || s.StartsWith("XPT", StringComparison.OrdinalIgnoreCase) ||
                 s.StartsWith("XPD", StringComparison.OrdinalIgnoreCase)) floor = MetalGapReserveFloor;
        else if (f.Contains("ENERGY", StringComparison.OrdinalIgnoreCase) || ContainsAny(s, EnergyTokens)) floor = EnergyGapReserveFloor;
        else if (f.Contains("INDEX", StringComparison.OrdinalIgnoreCase) || ContainsAny(s, IndexTokens)) floor = IndexGapReserveFloor;
        else if (f.Contains("EQUITY", StringComparison.OrdinalIgnoreCase) || f.Contains("STOCK", StringComparison.OrdinalIgnoreCase) ||
                 s.Contains('.', StringComparison.Ordinal)) floor = EquityGapReserveFloor;
        else if (IsFxPair(s)) floor = FxGapReserveFloor; // MAI-21 R2-m1: require an actual 6-char ISO FX pair (non-FX symbols with currency factor get 3% fail-closed floor)
        else floor = UnknownGapReserveFloor;
        return floor > MinGapReserveFraction ? floor : MinGapReserveFraction;
    }

    /// <summary>
    /// Effective gap reserve fraction. MAI-20 R1-B1 / A2-7 / A2-10: a non-zero asset-class flash-gap floor is
    /// enforced across ALL asset classes even when CanCrossClose == false (flash/halt/liquidity gaps are not
    /// limited to session closes).
    /// </summary>
    internal decimal EffectiveGapFraction(string factor, string symbol, decimal declaredGap, bool canCrossClose)
    {
        _ = canCrossClose;
        var floor = AssetClassGapFloor(factor, symbol);
        return declaredGap > floor ? declaredGap : floor;
    }

    public static ContinuousRiskConfig Canonical { get; } = new();
}

public sealed class NativeContinuousRiskAllocator
{
    public const decimal InitialCapitalEur = 300m;
    public const decimal FloorFraction = 0.70m;
    public const decimal SafetyBufferFraction = 0.02m;
    /// <summary>Wave 1A (D1): derived pre-trade floor fraction F_t / Peak = 0.70 + 0.02 (NOT a new parameter). Every floor fraction outside the allocator derives from this constant.</summary>
    public const decimal AdmissionFloorFraction = FloorFraction + SafetyBufferFraction;
    /// <summary>
    /// Val 1C (R3 v3 §6B.2): number of minimum-lot re-entries the reserve R keeps fundable after the modeled worst case of
    /// every other decision. 1 is the smallest value that keeps the option to trade non-zero (derived, not tuned); any larger
    /// value is an OWNER/QUANT decision (R0 Q11, not preregistered). The retired fixed factor cap (0.40 x room) has NO
    /// replacement constant: tail risk = common-scenario CVaR (co-monotone Held + Pending WCL sum), see the file header.
    /// </summary>
    public const decimal ReentryReserveLots = 1m;
    public const string AdmitReentryMinVolume = "ADMIT_REENTRY_MIN_VOLUME";
    public const string RejectReentryReserve = "REJECT_REENTRY_RESERVE";
    public const decimal MarginCapFraction = 0.50m;
    public const decimal FrontierShrink = 0.8m;
    /// <summary>ln(20) = ln(1/alpha) with alpha = 5%, as a decimal constant (no Math.Log at runtime).</summary>
    public const decimal Ln20 = 2.9957322735539909934352235761m;

    public const string RejectPeakUnboundedFailClosed = "REJECT_PEAK_UNBOUNDED_FAIL_CLOSED";
    public const string RejectDegradedBook = "REJECT_DEGRADED_BOOK_FAIL_CLOSED";
    public const string RejectInvalidCandidate = "REJECT_INVALID_CANDIDATE";
    public const string RejectReserveBelowMinimum = "REJECT_RESERVE_BELOW_MINIMUM";
    public const string RejectNegativeCost = "REJECT_NEGATIVE_COST";
    public const string RejectReferencePriceDeviation = "REJECT_REFERENCE_PRICE_DEVIATION";
    public const string RejectMissingObservedMarketPrice = "REJECT_MISSING_OBSERVED_MARKET_PRICE";

    /// <summary>
    /// The peak is mandatory: there is no default (a silent 300 EUR default after a
    /// restart lowered the floor from 288 to 216 at a real peak of 400, MAI-6 B1).
    /// </summary>
    public NativeContinuousRiskAllocator(ReconstructedPeakState peak, ContinuousRiskConfig? config = null)
    {
        ArgumentNullException.ThrowIfNull(peak);
        Config = config ?? ContinuousRiskConfig.Canonical;
        Config.Validate();
        if (peak.IsKnown && peak.PeakEquityEur <= 0m)
            throw new ArgumentException("A reconstructed peak must be strictly positive.");
        // MAI-11 R6-B1: a known peak below the canonical 300 EUR initial book is treated as unknown (fail-closed).
        var peakBelowCanonical = peak.IsKnown && peak.PeakEquityEur < InitialCapitalEur;
        PeakKnown = peak.IsKnown && !peakBelowCanonical;
        PeakProvenance = peakBelowCanonical ? "PEAK_BELOW_CANONICAL_INITIAL_CAPITAL" : peak.Provenance;
        // Unknown peak: PeakEquityEur is only a lower bound of observed equity and is never used to admit.
        PeakEquityEur = PeakKnown ? peak.PeakEquityEur : InitialCapitalEur;
    }

    /// <summary>Validated configuration (canonical 300 EUR historical qualification profile).</summary>
    public ContinuousRiskConfig Config { get; }

    public bool PeakKnown { get; private set; }
    public string PeakProvenance { get; private set; }
    public decimal PeakEquityEur { get; private set; }

    /// <summary>F_t = 0.70 * Peak + 0.02 * Peak; unbounded (decimal.MaxValue) when the peak is unknown (fail-closed).</summary>
    public decimal FloorEur => PeakKnown ? AdmissionFloorEur(PeakEquityEur) : decimal.MaxValue;

    // ---------------------------------------------------------------------------------------------
    // Wave 1A (E258 / D1): SINGLE Core economic authority. Every component (allocator, cash-flow peak
    // engine, fill revalidator, active position manager feed in Replay / Wave2Eval / Cloud) calls these
    // functions instead of re-deriving floor, WCL, margin budget or minimum commission locally.
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// OWNER_SPEC hard limit (maximum drawdown 30% including floating equity and costs): 0.70 * Peak.
    /// This is the limit itself, NOT an admission threshold; it is used only to measure / report a breach.
    /// </summary>
    public static decimal HardDrawdownFloorEur(decimal peakEquityEur) => FloorFraction * peakEquityEur;

    /// <summary>
    /// Pre-trade floor F_t = 0.70 * Peak + 0.02 * Peak (OWNER 30% limit + 2% execution-uncertainty reserve).
    /// The ONLY floor used by every pre-trade decision: allocator admission, fill revalidation, FloorGuard and the
    /// active-position-manager risk budget (a rotation must be admissible under the same floor that admits it).
    /// </summary>
    public static decimal AdmissionFloorEur(decimal peakEquityEur) => FloorFraction * peakEquityEur + SafetyBufferFraction * peakEquityEur;

    /// <summary>
    /// EUR room above F_t evaluated on the causal peak max(peak, equity) (the same monotone update ObserveEquity
    /// applies before every admission), clamped at 0.
    /// </summary>
    public static decimal AdmissionRiskHeadroomEur(decimal equityEur, decimal peakEquityEur)
    {
        var peak = peakEquityEur > equityEur ? peakEquityEur : equityEur;
        var room = equityEur - AdmissionFloorEur(peak);
        return room > 0m ? room : 0m;
    }

    /// <summary>
    /// Operational free margin under the canonical 50% margin cap: max(0, 0.50 * E - usedMargin(Held + Pending)).
    /// The same budget the allocator admits against (uMargin); never the broker free margin E - usedMargin.
    /// </summary>
    public static decimal OperationalFreeMarginEur(decimal equityEur, decimal usedMarginEur)
    {
        var free = MarginCapFraction * equityEur - usedMarginEur;
        return free > 0m ? free : 0m;
    }

    /// <summary>
    /// Canonical WCL kernel: u * (stopDistance + adverseSlippage) * cv + u * p_ref * cv * gapFraction + closeCost + entryCost.
    /// gapFraction is the caller's EFFECTIVE gap (0 when the exposure cannot cross a close and no asset-class floor
    /// applies); entryCost is non-zero only for exposures whose entry is not yet paid (Pending / candidate).
    /// Stop and gap are ADDITIVE (a gap may open after price has already travelled to the stop): this is the
    /// admission formula, and no component may substitute max(stop, gap).
    /// </summary>
    public static decimal WorstCaseLossEur(
        decimal volumeUnits, decimal stopDistancePrice, decimal adverseSlippagePrice, decimal referencePrice,
        decimal eurPerUnitPerPrice, decimal gapFraction, decimal closeCostEur, decimal entryCostEur)
    {
        var stop = stopDistancePrice + adverseSlippagePrice;
        var gap = gapFraction > 0m ? volumeUnits * referencePrice * eurPerUnitPerPrice * gapFraction : 0m;
        return volumeUnits * stop * eurPerUnitPerPrice + gap + closeCostEur + entryCostEur;
    }

    /// <summary>
    /// Canonical WCL with the configured asset-class / flash-gap floor (ContinuousRiskConfig.EffectiveGapFraction),
    /// exactly as the allocator sizes a new exposure. Used by every risk budget outside the allocator.
    /// </summary>
    public static decimal EffectiveWorstCaseLossEur(
        ContinuousRiskConfig? config, string factor, string symbol,
        decimal volumeUnits, decimal stopDistancePrice, decimal adverseSlippagePrice, decimal referencePrice,
        decimal eurPerUnitPerPrice, decimal declaredGapFractionQ99, bool canCrossClose, decimal closeCostEur, decimal entryCostEur)
    {
        var cfg = config ?? ContinuousRiskConfig.Canonical;
        var effGap = cfg.EffectiveGapFraction(factor, symbol, declaredGapFractionQ99, canCrossClose);
        return WorstCaseLossEur(volumeUnits, stopDistancePrice, adverseSlippagePrice, referencePrice, eurPerUnitPerPrice, effGap, closeCostEur, entryCostEur);
    }

    /// <summary>
    /// Effective WCL of one book exposure (Held or Pending), identical to the WCL the allocator adds to the Held + Pending
    /// sum before admitting a candidate (stop distance from the exposure's current reference price; entry cost only for
    /// Pending). Used by the active-position-manager risk budget in Replay / Wave2Eval / Cloud.
    /// </summary>
    public static decimal EffectiveWorstCaseLossEur(ContinuousRiskConfig? config, CleanSlateExposure e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var entry = e.Kind == CleanSlateExposureKind.Pending ? e.EntryCostEur : 0m;
        return EffectiveWorstCaseLossEur(config, e.Factor, e.Symbol, e.VolumeUnits, Math.Abs(e.ReferencePrice - e.StopPrice),
            e.AdverseSlippagePrice, e.ReferencePrice, e.EurPerUnitPerPrice, e.GapFractionQ99, e.CanCrossClose, e.CloseCostEur, entry);
    }

    /// <summary>
    /// Wave 1A B1: validated effective WCL of one book exposure = exactly what the allocator adds to Held + Pending and to the
    /// factor sum (base invariants validated, throws ArgumentException on an invalid exposure, then the effective kernel with the
    /// asset-class / flash-gap floor). The ONLY per-exposure WCL used by fill revalidation, feasibility and APM budgets.
    /// </summary>
    public static decimal ValidatedEffectiveWorstCaseLossEur(ContinuousRiskConfig? config, CleanSlateExposure e)
    {
        _ = WorstCaseLoss(e);
        return EffectiveWorstCaseLossEur(config, e);
    }

    /// <summary>Wave 1A: effective Core WCL of a candidate at volumeUnits (per-unit costs scaled by volume); per-unit sizing uses volumeUnits = 1.</summary>
    public static decimal CandidateWorstCaseLossEur(ContinuousRiskConfig? config, CleanSlateCandidate c, decimal volumeUnits)
    {
        ArgumentNullException.ThrowIfNull(c);
        return EffectiveWorstCaseLossEur(config, c.Factor, c.Symbol, volumeUnits, c.StopDistancePrice, c.AdverseSlippagePrice, c.ReferencePrice,
            c.EurPerUnitPerPrice, c.GapFractionQ99, c.CanCrossClose, c.CloseCostPerUnitEur * volumeUnits, c.EntryCostPerUnitEur * volumeUnits);
    }

    /// <summary>
    /// Wave 1A (E258 / D1 / E461, audit m4): the ONLY active-position-manager budget, computed identically by Replay, the Cloud
    /// adapter and Wave2Eval from the SAME inputs the allocator admits against: the full Held + Pending book (effective Core WCL,
    /// margin of every exposure), the causal peak and the equity. Fail-closed: an incomplete book (an exposure without a valid live
    /// quote) or an unknown peak gives zero free margin and zero free risk (no rotation can be funded from free resources).
    /// </summary>
    public static ActiveManagementBudget ActiveManagementBudgetEur(
        ContinuousRiskConfig? config, decimal equityEur, decimal? peakEquityEur, IReadOnlyList<CleanSlateExposure>? book, bool bookComplete)
    {
        var riskById = new Dictionary<string, decimal>(StringComparer.Ordinal);
        decimal usedRisk = 0m, usedMargin = 0m;
        var complete = bookComplete && peakEquityEur is decimal pk && pk > 0m && equityEur > 0m;
        if (book is not null)
        {
            foreach (var e in book)
            {
                if (e is null) { complete = false; continue; }
                usedMargin += e.MarginEur > 0m ? e.MarginEur : 0m;
                decimal w;
                try { w = ValidatedEffectiveWorstCaseLossEur(config, e); }
                catch (Exception ex) when (ex is ArgumentException or OverflowException) { complete = false; continue; }
                usedRisk += w;
                riskById[e.Id] = riskById.TryGetValue(e.Id, out var prev) ? prev + w : w;
            }
        }
        if (!complete)
            return new ActiveManagementBudget(0m, 0m, usedRisk, usedMargin, riskById, FailClosed: true, equityEur, peakEquityEur);
        var freeMargin = OperationalFreeMarginEur(equityEur, usedMargin);
        var freeRisk = AdmissionRiskHeadroomEur(equityEur, peakEquityEur!.Value) - usedRisk;
        return new ActiveManagementBudget(freeMargin, freeRisk > 0m ? freeRisk : 0m, usedRisk, usedMargin, riskById, FailClosed: false, equityEur, peakEquityEur);
    }

    /// <summary>
    /// Val 1C (R3 v3 §6B.2): re-entry reserve R = ReentryReserveLots x effective Core WCL of the candidate at its broker
    /// minimum lot (stop + slippage + asset-class gap floor + entry/close costs). Derived only from existing quantities
    /// (WCL_min, gap reserve); after the modeled worst case of a non-exception admission, E' >= F + R, so at least one
    /// minimum-lot re-entry on the same instrument stays admissible.
    /// </summary>
    public static decimal ReentryReserveEur(ContinuousRiskConfig? config, CleanSlateCandidate c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return ReentryReserveLots * CandidateWorstCaseLossEur(config, c, c.MinVolumeUnits);
    }

    /// <summary>
    /// Kelly-type frontier volume shrink x edge / (k sigma^2) with k = ln(1/alpha) / (2 x barrierRoom): the volume whose
    /// probability of reaching the ruin barrier stays below alpha = 5%. Val 1C: barrierRoom = E - (F + R) for every decision
    /// (losing the option to trade is the ruin event) and E - F only for the single empty-book minimum-lot re-entry.
    /// </summary>
    public static decimal FrontierVolumeUnits(decimal edgePerUnitEur, decimal sigmaCyclePerUnitEur, decimal barrierRoomEur)
    {
        if (barrierRoomEur <= 0m || edgePerUnitEur <= 0m || sigmaCyclePerUnitEur <= 0m) return 0m;
        var k = Ln20 / (2m * barrierRoomEur);
        return FrontierShrink * edgePerUnitEur / (k * sigmaCyclePerUnitEur * sigmaCyclePerUnitEur);
    }

    /// <summary>Causal peak update (monotone, never reset). Returns the new floor.</summary>
    public decimal ObserveEquity(decimal equityEur)
    {
        if (equityEur > PeakEquityEur) PeakEquityEur = equityEur;
        return FloorEur;
    }

    /// <summary>WCL_j = u(|p_ref - SL| + slip)cv + u p_ref cv q99gap 1{cross} + close cost + pending entry cost.</summary>
    public static decimal WorstCaseLoss(CleanSlateExposure e)
    {
        if (e.VolumeUnits < 0m || e.ReferencePrice <= 0m || e.StopPrice <= 0m || e.AdverseSlippagePrice <= 0m ||
            (e.CanCrossClose && e.GapFractionQ99 <= 0m) ||
            e.EurPerUnitPerPrice <= 0m || e.GapFractionQ99 < 0m || e.CloseCostEur < 0m || e.EntryCostEur < 0m || e.MarginEur < 0m)
            throw new ArgumentException("Invalid exposure " + e.Id);
        var entry = e.Kind == CleanSlateExposureKind.Pending ? e.EntryCostEur : 0m;
        return WorstCaseLossEur(e.VolumeUnits, Math.Abs(e.ReferencePrice - e.StopPrice), e.AdverseSlippagePrice, e.ReferencePrice,
            e.EurPerUnitPerPrice, e.CanCrossClose ? e.GapFractionQ99 : 0m, e.CloseCostEur, entry);
    }

    /// <summary>Engineering threshold (not an OWNER limit): the stop distance may not exceed this fraction of the reference price.</summary>
    public const decimal MaxStopDistanceFractionOfReferencePrice = 0.50m;
    /// <summary>Engineering threshold (not an OWNER limit): adverse slippage reserve at least 0.1% of the stop distance (MAI-11 M-R6-1).</summary>
    public const decimal MinAdverseSlippageFractionOfStopDistance = 0.001m;
    /// <summary>Minimum realistic broker volume step accepted by Evaluate (MAI-11 m-R6-3).</summary>
    public const decimal MinVolumeStepUnits = 0.000000000000000001m;

    /// <summary>
    /// MAI-11 M-R6-1: the reference price is caller-supplied; a stop distance that is non-positive, not
    /// strictly below the reference price, or above MaxStopDistanceFractionOfReferencePrice * reference
    /// price (e.g. a forged reference price of 1e-28 against an honest stop) is inconsistent geometry.
    /// </summary>
    private static bool StopGeometryInvalid(decimal stopDistance, decimal referencePrice)
    {
        if (stopDistance <= 0m || referencePrice <= 0m) return true;
        if (stopDistance >= referencePrice) return true;
        try { return stopDistance / referencePrice > MaxStopDistanceFractionOfReferencePrice; }
        catch (OverflowException) { return true; }
    }

    /// <summary>
    /// True when the adverse slippage reserve is non-positive (MAI-11 m-R6-2) or below the
    /// instrument-relative minimum max(MinAdverseSlippageFractionOfPrice * referencePrice,
    /// MinAdverseSlippageFractionOfStopDistance * stopDistance) (MAI-11 M-R6-1), when the stop geometry
    /// is inconsistent with the reference price, or when a required gap reserve (CanCrossClose) is below
    /// MinGapReserveFraction (MAI-9 R4-M1 / MAI-10 R5-M1: an epsilon or merely absolute-small reserve such
    /// as 1e-28, 1e-6 or 1e-5 price units on a high-priced instrument is a missing reserve, never an
    /// honest one). A non-positive reference price or an overflowing product is treated as a missing reserve.
    /// </summary>
    private bool ReserveBelowMinimum(decimal adverseSlippagePrice, decimal referencePrice, decimal stopDistance, decimal gapFractionQ99, bool canCrossClose)
    {
        if (referencePrice <= 0m || adverseSlippagePrice <= 0m) return true;
        if (StopGeometryInvalid(stopDistance, referencePrice)) return true;
        decimal minSlip;
        try
        {
            var relative = checked(Config.MinAdverseSlippageFractionOfPrice * referencePrice);
            var fromStop = checked(MinAdverseSlippageFractionOfStopDistance * stopDistance);
            minSlip = Math.Max(relative, fromStop);
        }
        catch (OverflowException) { return true; }
        return adverseSlippagePrice < minSlip ||
               (canCrossClose && gapFractionQ99 < Config.MinGapReserveFraction);
    }

    /// <summary>Sentinel id returned by FloorGuard for a null book entry (which has no id of its own).</summary>
    public const string InvalidNullExposureId = "INVALID_NULL_EXPOSURE";

    /// <summary>Base label used by FloorGuard for an entry whose Id is null or blank (label = base + "#" + index).</summary>
    public const string InvalidBlankIdExposureId = "INVALID_BLANK_ID_EXPOSURE";

    /// <summary>
    /// Guard WCL used ONLY by FloorGuard (N7, MAI-8 R3-B1 / R3-M1). Returns false
    /// (the exposure is mandatory-close, fail-closed) when the exposure is invalid
    /// (negative volume, non-positive prices / EUR conversion, negative costs), when
    /// the adverse slippage reserve is missing or non-positive, when a required gap
    /// reserve (CanCrossClose) is missing or non-positive, or when the decimal
    /// computation overflows. A missing reserve is NEVER replaced by 0.
    /// </summary>
    private bool TryWorstCaseLossForGuard(CleanSlateExposure e, out decimal wcl)
    {
        wcl = 0m;
        if (e is null) return false;
        if (e.VolumeUnits < 0m || e.ReferencePrice <= 0m || e.StopPrice <= 0m || e.EurPerUnitPerPrice <= 0m ||
            e.CloseCostEur < 0m || e.EntryCostEur < 0m || e.MarginEur < 0m || e.GapFractionQ99 < 0m)
            return false;
        decimal stopDistance;
        try { stopDistance = Math.Abs(e.ReferencePrice - e.StopPrice); }
        catch (OverflowException) { return false; }
        if (ObservedMarketPriceMissing(e.ObservedMarketPrice) || ReferencePriceDeviationInvalid(e.ReferencePrice, e.ObservedMarketPrice))
            return false;
        if (ReserveBelowMinimum(e.AdverseSlippagePrice, e.ReferencePrice, stopDistance, e.GapFractionQ99, e.CanCrossClose))
            return false;
        try
        {
            var entry = e.Kind == CleanSlateExposureKind.Pending ? e.EntryCostEur : 0m;
            wcl = EffectiveWorstCaseLossEur(Config, e.Factor, e.Symbol, e.VolumeUnits, stopDistance, e.AdverseSlippagePrice,
                e.ReferencePrice, e.EurPerUnitPerPrice, e.GapFractionQ99, e.CanCrossClose, e.CloseCostEur, entry);
            return true;
        }
        catch (OverflowException) { wcl = 0m; return false; }
    }

    /// <summary>Per-unit WCL of a candidate (entry cost included: it is a certain loss).</summary>
    public static decimal WorstCaseLossPerUnit(CleanSlateCandidate c) =>
        WorstCaseLossEur(1m, c.StopDistancePrice, c.AdverseSlippagePrice, c.ReferencePrice, c.EurPerUnitPerPrice,
            c.CanCrossClose ? c.GapFractionQ99 : 0m, c.CloseCostPerUnitEur, c.EntryCostPerUnitEur);

    private bool ReferencePriceDeviationInvalid(decimal referencePrice, decimal? observedMarketPrice)
    {
        if (observedMarketPrice is not decimal obs) return true; // MAI-20 R1-M2: missing observed quote is never trusted
        if (obs <= 0m || referencePrice <= 0m) return true;
        try { return Math.Abs(referencePrice - obs) / obs > Config.MaxReferencePriceDeviationFraction; }
        catch (OverflowException) { return true; }
    }

    private static bool ObservedMarketPriceMissing(decimal? observedMarketPrice) =>
        observedMarketPrice is not decimal obs || obs <= 0m;

    private decimal EffectiveWorstCaseLoss(CleanSlateExposure e) => ValidatedEffectiveWorstCaseLossEur(Config, e);

    private decimal EffectiveWorstCaseLossPerUnit(CleanSlateCandidate c) => CandidateWorstCaseLossEur(Config, c, 1m);

    /// <summary>Converts an admitted candidate into a Pending exposure at its worst admissible price.</summary>
    public static CleanSlateExposure ToPendingExposure(CleanSlateCandidate c, decimal volumeUnits, string id)
    {
        var stop = c.Direction > 0 ? c.ReferencePrice - c.StopDistancePrice : c.ReferencePrice + c.StopDistancePrice;
        return new CleanSlateExposure(id, c.Symbol, c.Factor, c.Family, CleanSlateExposureKind.Pending, volumeUnits,
            c.ReferencePrice, stop, c.AdverseSlippagePrice, c.EurPerUnitPerPrice, c.GapFractionQ99, c.CanCrossClose,
            c.CloseCostPerUnitEur * volumeUnits, c.EntryCostPerUnitEur * volumeUnits, c.MarginPerUnitEur * volumeUnits,
            c.ObservedMarketPrice);
    }

    /// <summary>
    /// Admission of one new cycle against the common book. usedMarginEur is the
    /// account margin of Held positions; margins of Pending orders are added.
    /// </summary>
    public CleanSlateDecision Evaluate(decimal equityEur, decimal usedMarginEur, IReadOnlyList<CleanSlateExposure> book,
        CleanSlateCandidate c, CleanSlateBreakerState? breaker = null)
    {
        // MAI-9 minor m1: Evaluate never throws on a degraded book / candidate; it refuses.
        CleanSlateDecision RefuseEarly(string reason) =>
            new(false, reason, 0m, equityEur, PeakEquityEur, FloorEur, 0m, 0m, 0m, 0m, 0m, 0m, breaker?.Tripped == true);
        if (book is null) return RefuseEarly(RejectDegradedBook);
        if (c is null) return RefuseEarly(RejectInvalidCandidate);
        if (c.Direction is not (1 or -1) || c.ReferencePrice <= 0m || c.StopDistancePrice <= 0m || c.AdverseSlippagePrice <= 0m ||
            (c.CanCrossClose && c.GapFractionQ99 <= 0m) ||
            c.EurPerUnitPerPrice <= 0m || c.GapFractionQ99 < 0m || c.EntryCostPerUnitEur < 0m || c.CloseCostPerUnitEur < 0m ||
            c.ExpectedCostPerUnitEur < 0m || c.SigmaCyclePerUnitEur <= 0m || c.MarginPerUnitEur < 0m ||
            c.MinVolumeUnits <= 0m || c.VolumeStepUnits <= 0m || c.MaxVolumeUnits < c.MinVolumeUnits ||
            usedMarginEur < 0m || double.IsNaN(c.ScoreLowerBound))
            return RefuseEarly(RejectInvalidCandidate);
        // MAI-11 m-R6-3: a degenerate volume step (e.g. 1e-28) is refused, never evaluated.
        if (c.VolumeStepUnits < MinVolumeStepUnits) return RefuseEarly(RejectInvalidCandidate);
        // MAI-11 M-R6-1: caller-supplied reference price inconsistent with the stop distance is refused.
        if (StopGeometryInvalid(c.StopDistancePrice, c.ReferencePrice)) return RefuseEarly(RejectInvalidCandidate);
        // MAI-19 M-R7-1 mitigation: reject caller-supplied ReferencePrice diverging from observed market quote.
        if (ObservedMarketPriceMissing(c.ObservedMarketPrice)) return RefuseEarly(RejectMissingObservedMarketPrice);
        if (ReferencePriceDeviationInvalid(c.ReferencePrice, c.ObservedMarketPrice)) return RefuseEarly(RejectReferencePriceDeviation);
        // MAI-9 R4-M1 / S04: an epsilon reserve is a missing reserve.
        if (ReserveBelowMinimum(c.AdverseSlippagePrice, c.ReferencePrice, c.StopDistancePrice, c.GapFractionQ99, c.CanCrossClose))
            return RefuseEarly(RejectReserveBelowMinimum);

        ObserveEquity(equityEur);
        var floor = FloorEur;
        var tripped = breaker?.Tripped == true;
        var held = 0m; var factorUsed = 0m; var pendingMargin = 0m;
        CleanSlateDecision Reject(string reason, decimal uf = 0m, decimal uw = 0m, decimal ufac = 0m, decimal um = 0m) =>
            new(false, reason, 0m, equityEur, PeakEquityEur, floor, held, 0m, uf, uw, ufac, um, tripped);
        foreach (var e in book)
        {
            if (e is null) return Reject(RejectDegradedBook);
            if (e.CloseCostEur < 0m || e.EntryCostEur < 0m || e.MarginEur < 0m) return Reject(RejectNegativeCost);
            if (ObservedMarketPriceMissing(e.ObservedMarketPrice))
                return Reject(RejectMissingObservedMarketPrice);
            if (ReferencePriceDeviationInvalid(e.ReferencePrice, e.ObservedMarketPrice))
                return Reject(RejectReferencePriceDeviation);
            if (e.VolumeUnits >= 0m && e.ReferencePrice > 0m && e.StopPrice > 0m && e.EurPerUnitPerPrice > 0m && e.GapFractionQ99 >= 0m &&
                ReserveBelowMinimum(e.AdverseSlippagePrice, e.ReferencePrice, Math.Abs(e.ReferencePrice - e.StopPrice), e.GapFractionQ99, e.CanCrossClose))
                return Reject(RejectReserveBelowMinimum);
            decimal wcl;
            try
            {
                wcl = EffectiveWorstCaseLoss(e);
                held = checked(held + wcl);
                if (string.Equals(e.Factor, c.Factor, StringComparison.Ordinal)) factorUsed = checked(factorUsed + wcl);
                if (e.Kind == CleanSlateExposureKind.Pending) pendingMargin = checked(pendingMargin + e.MarginEur);
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            {
                return Reject(RejectDegradedBook);
            }
        }

        if (!PeakKnown) return Reject(RejectPeakUnboundedFailClosed);
        decimal room;
        try { room = checked(equityEur - floor); }
        catch (OverflowException) { return Reject("REJECT_EQUITY_AT_OR_BELOW_FLOOR"); } // extreme negative equity
        if (room <= 0m) return Reject("REJECT_EQUITY_AT_OR_BELOW_FLOOR");
        if (!(c.ScoreLowerBound > 0d)) return Reject("REJECT_SCORE_LOWER_BOUND");
        if (tripped && c.ScoreLowerBound < CleanSlateFamilyCircuitBreaker.RequiredScoreWhenTripped)
            return Reject("REJECT_BREAKER_SCORE");
        // Val 1C: factorUsed is kept only as a diagnostic of the same-factor share of the book (the fixed factor cap is retired).
        _ = factorUsed;
        decimal volume = 0m, wclNew = 0m, uFrontier = 0m, uWcl = 0m, uReserve = 0m, uMargin = 0m, reserve = 0m;
        var reentry = false;
        try
        {
            // MAI-10 m1: edge arithmetic inside the try so extreme inputs refuse instead of throwing.
            var edge = checked(c.ExpectedGrossPerUnitEur - c.ExpectedCostPerUnitEur);
            if (edge <= 0m) return Reject("REJECT_NO_NET_EDGE");
            var perUnit = EffectiveWorstCaseLossPerUnit(c);
            // Val 1C (R3 v3 §6B.2): re-entry reserve R (derived from WCL_min) and the common-scenario CVaR constraint
            // E - (Held + Pending WCL) - WCL_new >= F + R. uWcl is the volume above F alone (diagnostic of the hard constraint).
            reserve = ReentryReserveEur(Config, c);
            uWcl = (equityEur - held - floor) / perUnit;
            uReserve = (equityEur - held - floor - reserve) / perUnit;
            uMargin = c.MarginPerUnitEur == 0m
                ? c.MaxVolumeUnits
                : (MarginCapFraction * equityEur - usedMarginEur - pendingMargin) / c.MarginPerUnitEur;
            // Val 1C (R3 v3 §6B.3 point 3): option value of trading - the ruin barrier of the frontier is F + R.
            var roomAboveReserve = room - reserve;
            uFrontier = FrontierVolumeUnits(edge, c.SigmaCyclePerUnitEur, roomAboveReserve);

            if (uFrontier >= c.MinVolumeUnits && uReserve >= c.MinVolumeUnits && uMargin >= c.MinVolumeUnits)
            {
                if (tripped) volume = c.MinVolumeUnits;
                else
                {
                    var raw = Math.Min(Math.Min(Math.Min(uFrontier, uReserve), uMargin), c.MaxVolumeUnits);
                    volume = c.MinVolumeUnits + Math.Floor((raw - c.MinVolumeUnits) / c.VolumeStepUnits) * c.VolumeStepUnits;
                }
                if (volume < c.MinVolumeUnits) return Reject("REJECT_GRANULARITY_STEP", uFrontier, uWcl, uReserve, uMargin);
                wclNew = perUnit * volume;
                if (equityEur - held - wclNew < floor + reserve ||
                    (c.MarginPerUnitEur > 0m && usedMarginEur + pendingMargin + c.MarginPerUnitEur * volume > MarginCapFraction * equityEur))
                    return Reject("REJECT_ROUNDING_INVARIANT_FAIL_CLOSED", uFrontier, uWcl, uReserve, uMargin); // MAI-11 m-R6-3: refuse, never throw
            }
            else if (book.Count == 0)
            {
                // Val 1C: the SINGLE exception - one minimum-lot re-entry on an empty book, against F (not F + R), with the
                // full effective WCL at the minimum lot (stop + slippage + asset-class gap floor + costs): E - WCL_min >= F.
                var wclReentry = CandidateWorstCaseLossEur(Config, c, c.MinVolumeUnits);
                var uFrontierReentry = FrontierVolumeUnits(edge, c.SigmaCyclePerUnitEur, room);
                // Granularity Law: never round up to the broker minimum.
                if (uFrontierReentry < c.MinVolumeUnits) return Reject("REJECT_GRANULARITY_FRONTIER", uFrontierReentry, uWcl, uReserve, uMargin);
                if (equityEur - wclReentry < floor) return Reject("REJECT_GRANULARITY_WCL", uFrontierReentry, uWcl, uReserve, uMargin);
                if (uMargin < c.MinVolumeUnits) return Reject("REJECT_MARGIN_CAP", uFrontierReentry, uWcl, uReserve, uMargin);
                reentry = true;
                uFrontier = uFrontierReentry;
                volume = c.MinVolumeUnits;
                wclNew = wclReentry;
                if (equityEur - wclNew < floor ||
                    (c.MarginPerUnitEur > 0m && usedMarginEur + c.MarginPerUnitEur * volume > MarginCapFraction * equityEur))
                    return Reject("REJECT_ROUNDING_INVARIANT_FAIL_CLOSED", uFrontier, uWcl, uReserve, uMargin);
            }
            else
            {
                // Granularity Law: never round up to the broker minimum.
                if (roomAboveReserve > 0m && uFrontier < c.MinVolumeUnits) return Reject("REJECT_GRANULARITY_FRONTIER", uFrontier, uWcl, uReserve, uMargin);
                if (uWcl < c.MinVolumeUnits) return Reject("REJECT_GRANULARITY_WCL", uFrontier, uWcl, uReserve, uMargin);
                if (uReserve < c.MinVolumeUnits) return Reject(RejectReentryReserve, uFrontier, uWcl, uReserve, uMargin);
                return Reject("REJECT_MARGIN_CAP", uFrontier, uWcl, uReserve, uMargin);
            }
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException) { return Reject(RejectDegradedBook); }
        var reason = reentry ? AdmitReentryMinVolume : tripped ? "ADMIT_BREAKER_MIN_VOLUME" : "ADMIT";
        return new CleanSlateDecision(true, reason, volume, equityEur, PeakEquityEur,
            floor, held, wclNew, uFrontier, uWcl, uReserve, uMargin, tripped)
        {
            ReentryReserveEur = reserve,
            ReentryException = reentry,
        };
    }

    /// <summary>
    /// Continuous floor guard. After a new peak or adverse move, returns the
    /// exposures to cancel (Pending first) or close (Held) until E_t - sum WCL >= F_t
    /// holds again. Null book entries, invalid exposures, exposures with missing or
    /// non-positive slippage / required gap reserve and overflowing WCL are
    /// mandatory-close and are returned FIRST (Pending before Held), without ever
    /// entering the WCL sum; a null entry is reported as InvalidNullExposureId.
    /// The remaining valid exposures follow (Pending first, then Held, largest WCL
    /// first) only as far as needed. The valid WCL sum saturates at decimal.MaxValue
    /// instead of overflowing. A null book is treated as empty. With an unknown peak
    /// the floor is unbounded, so the whole book is returned: fail-closed. This
    /// method never throws on degraded book data (MAI-8 R3-B1 / R3-M1).
    /// </summary>
    public IReadOnlyList<string> FloorGuard(decimal equityEur, IReadOnlyList<CleanSlateExposure>? book)
    {
        ObserveEquity(equityEur);
        var floor = FloorEur;
        // Entries carry their book index so that labels stay unambiguous (MAI-9 minor m2).
        var mandatory = new List<(int Index, CleanSlateExposure? Exposure)>();
        var valid = new List<(int Index, CleanSlateExposure Exposure, decimal Wcl)>();
        var idCount = new Dictionary<string, int>(StringComparer.Ordinal);
        if (book is not null)
        {
            for (var i = 0; i < book.Count; i++)
            {
                var e = book[i];
                if (e is not null && !string.IsNullOrWhiteSpace(e.Id))
                    idCount[e.Id] = idCount.TryGetValue(e.Id, out var n) ? n + 1 : 1;
            }
            for (var i = 0; i < book.Count; i++)
            {
                var e = book[i];
                if (e is not null && TryWorstCaseLossForGuard(e, out var wcl)) valid.Add((i, e, wcl));
                else mandatory.Add((i, e));
            }
        }

        static int KindRank(CleanSlateExposure? e) => e is null ? 2 : e.Kind == CleanSlateExposureKind.Pending ? 0 : 1;
        static string SortId(CleanSlateExposure? e) => e?.Id ?? string.Empty;
        // A null entry, a null/blank id, an id equal to the null sentinel, an id that already
        // contains the label separator, or an id duplicated in the book gets a deterministic
        // "<id>#<index>" label, so no returned label can be confused with another entry.
        string Label(int index, CleanSlateExposure? e)
        {
            if (e is null) return InvalidNullExposureId + "#" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var id = e.Id;
            if (string.IsNullOrWhiteSpace(id) || id == InvalidNullExposureId || id.Contains('#') ||
                (idCount.TryGetValue(id, out var n) && n > 1))
                return (string.IsNullOrWhiteSpace(id) ? InvalidBlankIdExposureId : id) + "#" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return id;
        }

        var remove = new List<string>();
        foreach (var m in mandatory.OrderBy(m => KindRank(m.Exposure)).ThenBy(m => SortId(m.Exposure), StringComparer.Ordinal).ThenBy(m => m.Index))
            remove.Add(Label(m.Index, m.Exposure));

        var total = 0m;
        foreach (var x in valid)
            total = decimal.MaxValue - total < x.Wcl ? decimal.MaxValue : total + x.Wcl;

        bool Compliant(decimal remainingWcl)
        {
            if (floor == decimal.MaxValue) return false; // unknown peak: fail-closed
            try { return checked(equityEur - remainingWcl) >= floor; }
            catch (OverflowException) { return false; } // extreme negative equity: close, never throw
        }

        var ordered = valid
            .OrderBy(x => KindRank(x.Exposure))
            .ThenByDescending(x => x.Wcl)
            .ThenBy(x => SortId(x.Exposure), StringComparer.Ordinal)
            .ThenBy(x => x.Index)
            .ToArray();
        var removedIdx = new HashSet<int>();
        foreach (var x in ordered)
        {
            if (Compliant(total)) break;
            remove.Add(Label(x.Index, x.Exposure));
            removedIdx.Add(x.Index);
            // MAI-10 m2: recompute the remaining sum instead of subtracting, so a huge WCL
            // cannot swallow small WCLs through decimal precision cancellation.
            total = 0m;
            foreach (var y in valid)
                if (!removedIdx.Contains(y.Index))
                    total = decimal.MaxValue - total < y.Wcl ? decimal.MaxValue : total + y.Wcl;
        }
        return remove;
    }
}

/// <summary>Wave 1A (audit m4): the single active-position-manager budget (see NativeContinuousRiskAllocator.ActiveManagementBudgetEur).</summary>
public sealed record ActiveManagementBudget(
    decimal FreeMarginEur,
    decimal FreeRiskBudgetEur,
    decimal UsedRiskEur,
    decimal UsedMarginEur,
    IReadOnlyDictionary<string, decimal> RiskByExposureId,
    bool FailClosed,
    decimal EquityEur,
    decimal? PeakEquityEur)
{
    /// <summary>Effective Core WCL of one book exposure; 0 when it is not in the book (it then unlocks no risk budget: conservative).</summary>
    public decimal RiskOf(string exposureId) => RiskByExposureId.TryGetValue(exposureId, out var w) ? w : 0m;
}
