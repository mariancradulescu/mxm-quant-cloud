// MXM EXP-AB (2026-12-25) — Track B (Pista B): causal replacement prediction engines + dynamic monetary role.
//  * B1 cross-asset lead-lag: leader (informational, e.g. BTCUSD) moved >= 1 sigma over the last 4 closed H1 bars while the
//    follower (e.g. ETHUSD) replicated <= 50% of the normalised move -> follower signal in the leader direction, horizon 8h.
//  * B2 volatility-regime directional structure: in compression (sigma24/sigma240 < 0.80) a close beyond the prior 24-bar
//    Donchian channel gives a breakout signal; expansion (> 1.25) and the neutral band abstain. Cross-asset informational
//    confirmation: US500 24h return sign for equity / index / crypto, SpotBrent-SpotCrude 24h concordance for energy.
//  * Every parameter is preregistered and fixed (CausalPistaBConfig defaults). Strictly causal: only bars whose close time is
//    <= the decision time are used; sigma windows end BEFORE the measured move (no overlap with the move itself).
//  * The engines NEVER decide monetary roles: tradability comes from the canonical UniversePartition at the current equity
//    (min-lot margin <= 0.35*E_t, min-lot WCL <= 0.045*E_t). Symbols outside the executable universe keep a strictly
//    INFORMATIONAL_ONLY role and are promoted automatically when E_t crosses their dynamic threshold.
//  * Signals are candidates only: admission, sizing, costs, XIX-A, breaker, DD throttle and the allocator are unchanged.
//  * Confirmation is FAIL-CLOSED (IA-1287-m2): when a required confirmation feed is absent, stale/short or disagrees, B2 emits
//    NOTHING for that symbol (never an unconfirmed signal). IA-1287R-m1: NotRequired only for the explicit whitelist fx / metal
//    (or US500 itself); an unknown, empty or null asset class is rejected fail-closed.
//  * EXP-AB+C1 V3 Factor B (opt-in, default OFF): B2AdditionalHorizonsHours (default EMPTY = frozen single-horizon B2 at
//    B2HorizonHours) lets the SAME causal B2 event (compression + close beyond the channel + confirmation) emit one candidate
//    per horizon in {additional} U {B2HorizonHours}, each with the existing formulas pred = 0.25*sigmaS*sqrt(H) and
//    stop = clamp(1.35*sigmaS*sqrt(H); 0.25%; 2.5%). Only the pinned set {8, 12} is accepted (IsPreregisteredV3B2MultiHorizon).
//  * EXP-AB+C1 V4 Factor G support (decision-neutral here): every emitted candidate carries its stop geometry in
//    CausalPistaBSignalSet.StopGeometry: RequestedStopFraction = StopSigmaMultiple * sigma1h * sqrt(H) (the SAME expression the
//    clamp uses), AppliedStopFraction = clamp(requested; MinStopFraction; MaxStopFraction) and UpperClamped = requested >
//    MaxStopFraction. The engine never filters on it; the opt-in rejection lives in research/wave2eval (ExpAbV4.cs) and uses only
//    the existing literals (no new parameter). Default output (Signals and every counter) is unchanged.
//  * SCOPE: DEV_WAVE2EVAL_ONLY (IA-1287-M3): wired only into research/wave2eval (opt-in, default OFF); not wired into Mxm.Replay
//    or Mxm.Cloud and no Replay/Cloud parity is claimed. A port happens later, only if the mechanism passes the Dev gates.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core.CleanSlate;

public sealed record CausalPistaBConfig
{
    public string LeaderSymbol { get; init; } = "BTCUSD";
    public string FollowerSymbol { get; init; } = "ETHUSD";
    public int B1LookbackBars { get; init; } = 4;
    public int B1VolWindowBars { get; init; } = 120;
    public double B1LeaderMinZ { get; init; } = 1.0d;
    public double B1FollowerMaxReplicationRatio { get; init; } = 0.5d;
    public int B1HorizonHours { get; init; } = 8;
    public double B1CatchUpFraction { get; init; } = 0.5d;

    public int B2ShortVolBars { get; init; } = 24;
    public int B2LongVolBars { get; init; } = 240;
    public double B2CompressionRatio { get; init; } = 0.80d;
    public double B2ExpansionRatio { get; init; } = 1.25d;
    public int B2ChannelBars { get; init; } = 24;
    public int B2HorizonHours { get; init; } = 24;
    public double B2DriftSigmaFraction { get; init; } = 0.25d;
    public string EquityConfirmSymbol { get; init; } = "US500";
    public string EnergyConfirmA { get; init; } = "SpotBrent";
    public string EnergyConfirmB { get; init; } = "SpotCrude";
    public int ConfirmLookbackBars { get; init; } = 24;
    public long ConfirmMaxStalenessMs { get; init; } = 72L * 3_600_000L;

    public double StopSigmaMultiple { get; init; } = 1.35d;
    public double MinStopFraction { get; init; } = 0.0025d;
    public double MaxStopFraction { get; init; } = 0.025d;

    /// <summary>
    /// EXP-AB+C1 V3 Factor B (opt-in): extra B2 horizons emitted for the same causal B2 event, strictly ascending, positive and
    /// distinct from B2HorizonHours. Default EMPTY = frozen single-horizon B2 (identity).
    /// </summary>
    public IReadOnlyList<int> B2AdditionalHorizonsHours { get; init; } = Array.Empty<int>();

    public static CausalPistaBConfig Preregistered { get; } = new();

    /// <summary>EXP-AB+C1 V3 Factor B preregistered set: B2 at {8, 12} in addition to the frozen 24 (all other literals frozen).</summary>
    public static CausalPistaBConfig PreregisteredV3B2MultiHorizon { get; } = new() { B2AdditionalHorizonsHours = new[] { 8, 12 } };

    /// <summary>
    /// IA-1287-m4: true only when EVERY parameter equals the value preregistered before any Dev measurement (pinned literals,
    /// not the mutable defaults). Any change is a new hypothesis and must fail closed (PARAMETERS_NOT_PREREGISTERED).
    /// </summary>
    public static bool IsPreregistered(CausalPistaBConfig? c) =>
        BaseLiteralsPreregistered(c) && c!.B2AdditionalHorizonsHours is { Count: 0 };

    /// <summary>EXP-AB+C1 V3 Factor B: every frozen literal unchanged AND the additional B2 horizons are exactly {8, 12}.</summary>
    public static bool IsPreregisteredV3B2MultiHorizon(CausalPistaBConfig? c) =>
        BaseLiteralsPreregistered(c) && c!.B2AdditionalHorizonsHours is { Count: 2 } h && h[0] == 8 && h[1] == 12;

    /// <summary>B2 emission horizons, ascending: B2AdditionalHorizonsHours U {B2HorizonHours}. Default = {B2HorizonHours}.</summary>
    public IReadOnlyList<int> B2EmissionHorizonsHours() =>
        (B2AdditionalHorizonsHours ?? Array.Empty<int>()).Append(B2HorizonHours).Distinct().OrderBy(x => x).ToArray();

    private static bool BaseLiteralsPreregistered(CausalPistaBConfig? c) =>
        c is not null &&
        c.LeaderSymbol == "BTCUSD" && c.FollowerSymbol == "ETHUSD" && c.B1LookbackBars == 4 && c.B1VolWindowBars == 120 &&
        c.B1LeaderMinZ == 1.0d && c.B1FollowerMaxReplicationRatio == 0.5d && c.B1HorizonHours == 8 && c.B1CatchUpFraction == 0.5d &&
        c.B2ShortVolBars == 24 && c.B2LongVolBars == 240 && c.B2CompressionRatio == 0.80d && c.B2ExpansionRatio == 1.25d &&
        c.B2ChannelBars == 24 && c.B2HorizonHours == 24 && c.B2DriftSigmaFraction == 0.25d && c.EquityConfirmSymbol == "US500" &&
        c.EnergyConfirmA == "SpotBrent" && c.EnergyConfirmB == "SpotCrude" && c.ConfirmLookbackBars == 24 &&
        c.ConfirmMaxStalenessMs == 72L * 3_600_000L && c.StopSigmaMultiple == 1.35d && c.MinStopFraction == 0.0025d &&
        c.MaxStopFraction == 0.025d;

    public int HistoryCapacity => Math.Max(B1VolWindowBars + B1LookbackBars, Math.Max(B2LongVolBars, B2ChannelBars + ConfirmLookbackBars)) + 8;
}

public enum CausalPistaBConfirmation { NotRequired, Confirmed, Rejected, FeedAbsent, FeedStaleOrShort }

public sealed record CausalPistaBSignalSet(
    long DecisionTimeUtcMs,
    IReadOnlyList<CausalRlsSignalCandidate> Signals,
    int B1Emitted,
    int B2Emitted,
    int B2RejectedByConfirmation,
    int B2RejectedStaleConfirmation,
    int B2RejectedFeedAbsent,
    int B2AbstainExpansion,
    int B2EmittedEvents = 0,
    IReadOnlyList<CausalPistaBStopGeometry>? StopGeometry = null);

/// <summary>
/// EXP-AB+C1 V4: stop geometry of one emitted candidate (same order as Signals). UpperClamped is true exactly when the upper
/// clamp binds, i.e. the stop the engine's own model asks for (1.35 * sigma1h * sqrt(H)) exceeds MaxStopFraction (2.5%).
/// </summary>
public readonly record struct CausalPistaBStopGeometry(
    string Symbol,
    string FamilyId,
    int HorizonHours,
    int Direction,
    double RequestedStopFraction,
    double AppliedStopFraction,
    bool UpperClamped);

/// <summary>Causal B1+B2 engine. One instance per evaluation; feed every closed H1 timestamp in order.</summary>
public sealed class CausalPistaBSignalEngine
{
    public const string FamilyB1 = "PISTAB_B1_LEADLAG";
    public const string FamilyB2 = "PISTAB_B2_VOLREGIME";

    private readonly CausalPistaBConfig _cfg;
    private readonly Dictionary<string, List<CausalRlsH1Bar>> _hist = new(StringComparer.Ordinal);
    private long _lastDecisionMs = long.MinValue;
    public long IgnoredFutureBars { get; private set; }
    public long IgnoredStaleOrDuplicateBars { get; private set; }

    public CausalPistaBSignalEngine(CausalPistaBConfig? config = null)
    {
        _cfg = config ?? CausalPistaBConfig.Preregistered;
        if (_cfg.B1LookbackBars <= 0 || _cfg.B1VolWindowBars < 8 || _cfg.B2ShortVolBars < 4 || _cfg.B2LongVolBars <= _cfg.B2ShortVolBars ||
            _cfg.B2ChannelBars <= 0 || _cfg.B1HorizonHours <= 0 || _cfg.B2HorizonHours <= 0 || _cfg.ConfirmLookbackBars <= 0 ||
            !(_cfg.MinStopFraction > 0d) || !(_cfg.MaxStopFraction >= _cfg.MinStopFraction) || !(_cfg.B1LeaderMinZ > 0d) ||
            !(_cfg.B2CompressionRatio > 0d) || !(_cfg.B2ExpansionRatio > _cfg.B2CompressionRatio) || !ValidAdditionalHorizons(_cfg))
            throw new ArgumentException("Invalid CausalPistaBConfig (fail-closed).", nameof(config));
        _b2Horizons = _cfg.B2EmissionHorizonsHours();
    }

    private readonly IReadOnlyList<int> _b2Horizons;

    /// <summary>V3 Factor B: additional B2 horizons must be non-null, strictly ascending, positive and != B2HorizonHours (fail-closed).</summary>
    private static bool ValidAdditionalHorizons(CausalPistaBConfig c)
    {
        if (c.B2AdditionalHorizonsHours is null) return false;
        var prev = 0;
        foreach (var h in c.B2AdditionalHorizonsHours)
        {
            if (h <= prev || h == c.B2HorizonHours) return false;
            prev = h;
        }
        return true;
    }

    public CausalPistaBConfig Config => _cfg;

    /// <summary>Appends the bars that close exactly at decisionTimeUtcMs, then evaluates B1 and B2. Bars closing later are ignored.</summary>
    public CausalPistaBSignalSet OnTimestampClosed(long decisionTimeUtcMs, IReadOnlyList<CausalRlsH1Bar> closedBars, Func<string, string> assetClassOf)
    {
        if (closedBars is null) throw new ArgumentNullException(nameof(closedBars));
        if (assetClassOf is null) throw new ArgumentNullException(nameof(assetClassOf));
        if (decisionTimeUtcMs <= _lastDecisionMs) throw new ArgumentException("Non-monotonic decision time (fail-closed).", nameof(decisionTimeUtcMs));
        _lastDecisionMs = decisionTimeUtcMs;
        var fresh = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var b in closedBars)
        {
            if (b.CloseTimeUtcMs > decisionTimeUtcMs) { IgnoredFutureBars++; continue; }
            if (b.CloseTimeUtcMs != decisionTimeUtcMs || b.CloseMid <= 0m || b.HighMid < b.LowMid) { IgnoredStaleOrDuplicateBars++; continue; }
            if (!_hist.TryGetValue(b.Symbol, out var list)) _hist[b.Symbol] = list = new List<CausalRlsH1Bar>(_cfg.HistoryCapacity + 4);
            if (list.Count > 0 && list[^1].CloseTimeUtcMs >= b.CloseTimeUtcMs) { IgnoredStaleOrDuplicateBars++; continue; }
            list.Add(b);
            if (list.Count > _cfg.HistoryCapacity) list.RemoveRange(0, list.Count - _cfg.HistoryCapacity);
            fresh.Add(b.Symbol);
        }
        var signals = new List<CausalRlsSignalCandidate>();
        _requested.Clear();
        var b1 = EvaluateB1(decisionTimeUtcMs, fresh, signals);
        int b2 = 0, b2Events = 0, rejConf = 0, rejStale = 0, absent = 0, abstainExp = 0;
        foreach (var sym in fresh)
        {
            var emitted = EvaluateB2(decisionTimeUtcMs, sym, assetClassOf(sym) ?? string.Empty, signals, out var conf, out var expansion);
            if (expansion) abstainExp++;
            if (emitted == 0)
            {
                if (conf == CausalPistaBConfirmation.Rejected) rejConf++;
                else if (conf == CausalPistaBConfirmation.FeedStaleOrShort) rejStale++;
                else if (conf == CausalPistaBConfirmation.FeedAbsent) absent++;
                continue;
            }
            b2 += emitted; // one candidate per emission horizon (default: exactly one, H = B2HorizonHours)
            b2Events++;
        }
        signals.Sort((x, y) =>
        {
            var c = string.CompareOrdinal(x.Symbol, y.Symbol);
            if (c != 0) return c;
            c = x.HorizonHours.CompareTo(y.HorizonHours);
            return c != 0 ? c : string.CompareOrdinal(x.FamilyId, y.FamilyId);
        });
        var geometry = new List<CausalPistaBStopGeometry>(signals.Count);
        foreach (var s in signals)
        {
            var req = _requested.TryGetValue(s, out var rq) ? rq : double.NaN;
            geometry.Add(new CausalPistaBStopGeometry(s.Symbol, s.FamilyId, s.HorizonHours, s.Direction, req, s.StopDistanceFraction,
                IsUpperClamped(_cfg, req)));
        }
        return new CausalPistaBSignalSet(decisionTimeUtcMs, signals, b1, b2, rejConf, rejStale, absent, abstainExp, b2Events, geometry);
    }

    private static double LogRet(CausalRlsH1Bar a, CausalRlsH1Bar b) => Math.Log((double)b.CloseMid / (double)a.CloseMid);

    /// <summary>Sample sd of 1-bar log returns over bars [endExclusive - n - 1, endExclusive - 1] (n returns).</summary>
    private static double Sigma(List<CausalRlsH1Bar> h, int endExclusive, int n)
    {
        if (endExclusive - n - 1 < 0 || n < 2) return double.NaN;
        double s = 0d, sq = 0d;
        for (var i = endExclusive - n; i < endExclusive; i++)
        {
            var r = LogRet(h[i - 1], h[i]);
            s += r; sq += r * r;
        }
        var v = (sq - s * s / n) / (n - 1);
        return v > 0d && double.IsFinite(v) ? Math.Sqrt(v) : double.NaN;
    }

    private double StopFraction(double sigma1h, int horizonHours) =>
        Math.Clamp(RequestedStopFraction(_cfg, sigma1h, horizonHours), _cfg.MinStopFraction, _cfg.MaxStopFraction);

    /// <summary>The stop the engine's model asks for BEFORE clamping: StopSigmaMultiple * sigma1h * sqrt(H) (frozen expression).</summary>
    public static double RequestedStopFraction(CausalPistaBConfig cfg, double sigma1h, int horizonHours) =>
        cfg.StopSigmaMultiple * sigma1h * Math.Sqrt(horizonHours);

    /// <summary>EXP-AB+C1 V4 Factor G predicate: the upper clamp binds (requested &gt; MaxStopFraction). NaN / non-finite -> true
    /// (fail-closed: a geometry that cannot be verified is treated as inconsistent).</summary>
    public static bool IsUpperClamped(CausalPistaBConfig cfg, double requestedStopFraction) =>
        !double.IsFinite(requestedStopFraction) || requestedStopFraction > cfg.MaxStopFraction;

    private readonly Dictionary<CausalRlsSignalCandidate, double> _requested = new(ReferenceEqualityComparer.Instance);

    private CausalRlsSignalCandidate Candidate(string symbol, string family, int horizon, int dir, double predBps, double sigma1h, double[] features, double obs)
    {
        var sigmaH = sigma1h * Math.Sqrt(horizon);
        var lcb = 0.5d * predBps;
        var slb = sigmaH > 0d ? lcb / (sigmaH * 10_000d) : 0d;
        var c = new CausalRlsSignalCandidate(symbol, family, "H" + horizon.ToString(System.Globalization.CultureInfo.InvariantCulture), horizon, dir,
            predBps, 0.5d * predBps, lcb, 0d, StopFraction(sigma1h, horizon), sigmaH, slb, obs, 0d, features);
        _requested[c] = RequestedStopFraction(_cfg, sigma1h, horizon); // V4 telemetry / Factor G input only (never read here)
        return c;
    }

    private int EvaluateB1(long t, SortedSet<string> fresh, List<CausalRlsSignalCandidate> outSignals)
    {
        if (!fresh.Contains(_cfg.LeaderSymbol) || !fresh.Contains(_cfg.FollowerSymbol)) return 0;
        var lh = _hist[_cfg.LeaderSymbol];
        var fh = _hist[_cfg.FollowerSymbol];
        var L = _cfg.B1LookbackBars;
        var need = _cfg.B1VolWindowBars + L + 1;
        if (lh.Count < need || fh.Count < need) return 0;
        // the L-bar move must be contiguous H1 bars ending exactly at t (no stale/weekend gaps inside the window)
        if (lh[^1].CloseTimeUtcMs - lh[^(L + 1)].CloseTimeUtcMs != L * 3_600_000L) return 0;
        if (fh[^1].CloseTimeUtcMs - fh[^(L + 1)].CloseTimeUtcMs != L * 3_600_000L) return 0;
        var sL = Sigma(lh, lh.Count - L, _cfg.B1VolWindowBars);
        var sF = Sigma(fh, fh.Count - L, _cfg.B1VolWindowBars);
        if (!double.IsFinite(sL) || !double.IsFinite(sF)) return 0;
        var rL = LogRet(lh[^(L + 1)], lh[^1]);
        var rF = LogRet(fh[^(L + 1)], fh[^1]);
        var zL = rL / (sL * Math.Sqrt(L));
        var zF = rF / (sF * Math.Sqrt(L));
        if (!double.IsFinite(zL) || !double.IsFinite(zF) || Math.Abs(zL) < _cfg.B1LeaderMinZ) return 0;
        var dir = zL > 0d ? 1 : -1;
        if (dir * zF > _cfg.B1FollowerMaxReplicationRatio * Math.Abs(zL)) return 0;
        var gap = Math.Abs(zL) - dir * zF;
        var pred = _cfg.B1CatchUpFraction * gap * sF * Math.Sqrt(L) * 10_000d;
        if (!(pred > 0d) || !double.IsFinite(pred)) return 0;
        outSignals.Add(Candidate(_cfg.FollowerSymbol, FamilyB1, _cfg.B1HorizonHours, dir, pred, sF, new[] { zL, zF }, _cfg.B1VolWindowBars));
        return 1;
    }

    private (int Sign, bool Ok, bool Present) Ret24Sign(string symbol, long t)
    {
        if (!_hist.TryGetValue(symbol, out var h) || h.Count == 0) return (0, false, false);
        var n = _cfg.ConfirmLookbackBars;
        if (h.Count < n + 1 || t - h[^1].CloseTimeUtcMs > _cfg.ConfirmMaxStalenessMs) return (0, false, true);
        var r = LogRet(h[^(n + 1)], h[^1]);
        return (r > 0d ? 1 : r < 0d ? -1 : 0, true, true);
    }

    /// <summary>IA-1287R-m1: NotRequired is allowed ONLY for this explicit whitelist (fx, metal) or for the confirmation symbol
    /// US500 itself. Any other class (unknown, empty, null, "indices", "stock", "oil", ...) is fail-closed.</summary>
    public static readonly IReadOnlyList<string> ConfirmationNotRequiredClasses = new[] { "fx", "metal" };

    private CausalPistaBConfirmation Confirm(string symbol, string? assetClass, int dir, long t)
    {
        var cls = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        if (cls is "equity" or "index_eu_us" or "index_asia" or "crypto" or "index")
        {
            if (string.Equals(symbol, _cfg.EquityConfirmSymbol, StringComparison.Ordinal)) return CausalPistaBConfirmation.NotRequired;
            var (s, ok, present) = Ret24Sign(_cfg.EquityConfirmSymbol, t);
            if (!present) return CausalPistaBConfirmation.FeedAbsent;
            if (!ok) return CausalPistaBConfirmation.FeedStaleOrShort;
            return s == dir ? CausalPistaBConfirmation.Confirmed : CausalPistaBConfirmation.Rejected;
        }
        if (cls == "energy")
        {
            var a = Ret24Sign(_cfg.EnergyConfirmA, t);
            var b = Ret24Sign(_cfg.EnergyConfirmB, t);
            if (!a.Present || !b.Present) return CausalPistaBConfirmation.FeedAbsent;
            if (!a.Ok || !b.Ok) return CausalPistaBConfirmation.FeedStaleOrShort;
            return a.Sign == dir && b.Sign == dir ? CausalPistaBConfirmation.Confirmed : CausalPistaBConfirmation.Rejected;
        }
        // IA-1287R-m1: explicit whitelist only; unknown / empty / null / unmapped class -> fail-closed (never unconfirmed)
        if (ConfirmationNotRequiredClasses.Contains(cls, StringComparer.Ordinal) ||
            string.Equals(symbol, _cfg.EquityConfirmSymbol, StringComparison.Ordinal))
            return CausalPistaBConfirmation.NotRequired;
        return CausalPistaBConfirmation.FeedAbsent;
    }

    /// <summary>Evaluates one B2 event; appends one candidate per emission horizon (default {B2HorizonHours}); returns the count.</summary>
    private int EvaluateB2(long t, string symbol, string assetClass, List<CausalRlsSignalCandidate> outSignals, out CausalPistaBConfirmation conf, out bool expansion)
    {
        conf = CausalPistaBConfirmation.NotRequired;
        expansion = false;
        var h = _hist[symbol];
        var need = _cfg.B2LongVolBars + 1;
        if (h.Count < Math.Max(need, _cfg.B2ChannelBars + 1)) return 0;
        var sS = Sigma(h, h.Count - 1, _cfg.B2ShortVolBars); // windows end at t-1: the breakout bar is not in its own regime estimate
        var sL = Sigma(h, h.Count - 1, _cfg.B2LongVolBars);
        if (!double.IsFinite(sS) || !double.IsFinite(sL) || sL <= 0d) return 0;
        var ratio = sS / sL;
        if (ratio > _cfg.B2ExpansionRatio) { expansion = true; return 0; }
        if (ratio >= _cfg.B2CompressionRatio) return 0;
        decimal hi = decimal.MinValue, lo = decimal.MaxValue;
        for (var i = h.Count - 1 - _cfg.B2ChannelBars; i < h.Count - 1; i++) { hi = Math.Max(hi, h[i].HighMid); lo = Math.Min(lo, h[i].LowMid); }
        var c = h[^1].CloseMid;
        var dir = c > hi ? 1 : c < lo ? -1 : 0;
        if (dir == 0) return 0;
        conf = Confirm(symbol, assetClass, dir, t);
        // fail-closed: only Confirmed or NotRequired may emit (absent / stale / short / disagreeing feed -> no signal)
        if (conf is not (CausalPistaBConfirmation.Confirmed or CausalPistaBConfirmation.NotRequired)) return 0;
        // pred_H = 0.25*sigmaS*sqrt(H) is positive and finite for every H or for none (same sigmaS > 0): all-or-nothing per event
        var n = 0;
        foreach (var hz in _b2Horizons)
        {
            var pred = _cfg.B2DriftSigmaFraction * sS * Math.Sqrt(hz) * 10_000d;
            if (!(pred > 0d) || !double.IsFinite(pred)) return 0;
        }
        foreach (var hz in _b2Horizons)
        {
            var pred = _cfg.B2DriftSigmaFraction * sS * Math.Sqrt(hz) * 10_000d;
            outSignals.Add(Candidate(symbol, FamilyB2, hz, dir, pred, sS, new[] { ratio, (double)dir }, _cfg.B2LongVolBars));
            n++;
        }
        return n;
    }
}

/// <summary>
/// Auditable dynamic monetary role per symbol from the canonical UniversePartition at the current equity E_t:
/// TRADABLE_AT_CURRENT_EQUITY (executable universe) vs INFORMATIONAL_ONLY. Records promotions/demotions with the equity.
/// </summary>
public sealed class DynamicMonetaryRoleTracker
{
    public const string RoleTradable = "TRADABLE_AT_CURRENT_EQUITY";
    public const string RoleInformational = "INFORMATIONAL_ONLY";

    private readonly Dictionary<string, string> _role = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _hours = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _exclusionReasons = new(StringComparer.Ordinal);
    private readonly List<(long AtMs, string Symbol, string From, string To, decimal EquityEur)> _transitions = new();
    public IReadOnlyList<(long AtMs, string Symbol, string From, string To, decimal EquityEur)> Transitions => _transitions;
    public long Steps { get; private set; }

    public static string RoleOf(UniversePartition partition, string symbol) =>
        partition is not null && partition.IsExecutable(symbol) ? RoleTradable : RoleInformational;

    public void Observe(long atMs, UniversePartition partition)
    {
        if (partition is null) throw new ArgumentNullException(nameof(partition));
        Steps++;
        var excl = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var e in partition.Exclusions) excl[e.Symbol] = e.Reason;
        foreach (var s in partition.InformationalUniverse.OrderBy(x => x, StringComparer.Ordinal))
        {
            var role = RoleOf(partition, s);
            if (!_hours.TryGetValue(s, out var hm)) _hours[s] = hm = new SortedDictionary<string, long>(StringComparer.Ordinal);
            hm[role] = hm.GetValueOrDefault(role) + 1;
            if (role == RoleInformational)
            {
                var why = excl.TryGetValue(s, out var r) ? r : "NOT_IN_EXECUTABLE_UNIVERSE";
                if (!_exclusionReasons.TryGetValue(s, out var em)) _exclusionReasons[s] = em = new SortedDictionary<string, long>(StringComparer.Ordinal);
                em[why] = em.GetValueOrDefault(why) + 1;
            }
            if (_role.TryGetValue(s, out var prev) && prev != role) _transitions.Add((atMs, s, prev, role, partition.EquityEur));
            _role[s] = role;
        }
    }

    public IReadOnlyDictionary<string, string> CurrentRoles => _role;

    public Dictionary<string, object?> Telemetry()
    {
        var per = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kv in _hours)
        {
            per[kv.Key] = new Dictionary<string, object?>
            {
                ["decisionStepsTradable"] = kv.Value.GetValueOrDefault(RoleTradable),
                ["decisionStepsInformationalOnly"] = kv.Value.GetValueOrDefault(RoleInformational),
                ["finalRole"] = _role.GetValueOrDefault(kv.Key),
                ["informationalReasons"] = _exclusionReasons.TryGetValue(kv.Key, out var em) ? new SortedDictionary<string, long>(em, StringComparer.Ordinal) : new SortedDictionary<string, long>(StringComparer.Ordinal),
                ["promotions"] = _transitions.Count(x => x.Symbol == kv.Key && x.To == RoleTradable),
                ["demotions"] = _transitions.Count(x => x.Symbol == kv.Key && x.To == RoleInformational),
            };
        }
        return new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab.dynamic-monetary-role.v1",
            ["rule"] = "UniversePartition(E_t): minLotMargin <= 0.35*E_t AND minLotWCL(worstStop 2.5% + gapQ99 + costs) <= 0.045*E_t AND valid FX/economics",
            ["steps"] = Steps,
            ["perSymbol"] = per,
            // public aggregates only: month + symbol + direction of the role change (no timestamps, no equity path)
            ["transitionsByMonth"] = _transitions
                .GroupBy(x => (Month: DateTimeOffset.FromUnixTimeMilliseconds(x.AtMs).UtcDateTime.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), x.Symbol, x.To))
                .OrderBy(g => g.Key.Month, StringComparer.Ordinal).ThenBy(g => g.Key.Symbol, StringComparer.Ordinal).ThenBy(g => g.Key.To, StringComparer.Ordinal)
                .Select(g => new Dictionary<string, object?> { ["month"] = g.Key.Month, ["symbol"] = g.Key.Symbol, ["to"] = g.Key.To, ["count"] = g.Count() })
                .ToList(),
        };
    }
}
