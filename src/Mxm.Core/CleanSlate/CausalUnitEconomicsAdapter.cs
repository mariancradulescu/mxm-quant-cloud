// MXM Val 8 Component B — Strictly Causal Online Unit-Economics Adapter & Market-Structure Filter.
//
// Design contract:
//  * Pure C# .NET 10, deterministic, in-memory reconstructible, ZERO LocalStorage, ZERO file I/O,
//    ZERO DateTime.UtcNow, ZERO Random, ZERO hardcoded symbols/dates.
//  * Arithmetic restricted to + - * / and Math.Sqrt (no Math.Exp/Log/Pow).
//  * Strict anti-lookahead: observations with CloseTimeUtcMs > decisionTimeUtcMs are rejected fail-closed.
//  * Tracks EWMA realized net bps per (Symbol, FamilyId, Timeframe) from BOTH ShadowReplay and real closes:
//      - Soft-demotes tuples where E[NetBps] < 0 at DemoteZ * stderr after MinObservationsForDemote.
//      - Automatically re-admits demoted tuples when subsequent shadow episodes push E[NetBps] >= ReadmitMinMeanNetBps.
//  * Causal market-structure filters:
//      - Liquidity spread spike filter: spread_t <= MaxSpreadToEwmaMultiple * EWMA(spread).
//      - Friction-to-volatility filter: TrueCostBps / (sigmaHorizon * 10_000) <= MaxFrictionToVolatilityRatio.
//  * EXP-AB+C1 V4 Factor P (opt-in, default OFF; wired only into research/wave2eval, scope DEV_WAVE2EVAL_ONLY): when
//    EnablePersistentEvidenceProbe() is called on a fresh instance, the cooldown expiry admits the probe (IsDemoted = false,
//    DemotedAtUtcMs = 0, reason ADMIT_ADAPTER_COOLDOWN_PROBE_PERSISTENT) WITHOUT resetting Weight / SumNet / SumNetSq / SumGross /
//    SumCost, so the unchanged demote test (MinObs, DemoteZ, lambda) re-demotes at the next accepted observation when the
//    accumulated evidence is still negative. No new parameter; the configuration record is unchanged (Config == Core default).
//    Default (not enabled): byte-identical behaviour (reset to neutral zero at cooldown expiry, Val 12).
//  * Passive per-tuple counters (demotions, cooldown expiries, readmissions, z-test satisfied below MinObs) and a read-only
//    snapshot are exposed for telemetry only; they are never read by any decision path.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record CausalUnitEconomicsAdapterConfig
{
    /// <summary>EWMA decay lambda in (0, 1); default 39/40 (~40 effective observations).</summary>
    public double DecayLambda { get; init; } = 39.0d / 40.0d;
    /// <summary>Minimum effective observations before a tuple can be soft-demoted.</summary>
    public double MinObservationsForDemote { get; init; } = 10.0d;
    /// <summary>Z-score for demote test: demote when meanNetBps + DemoteZ * stderr &lt; 0.</summary>
    public double DemoteZ { get; init; } = 1.0d;
    /// <summary>Hysteresis mean net bps required to automatically re-admit a demoted tuple.</summary>
    public double ReadmitMinMeanNetBps { get; init; } = 0.0d;
    /// <summary>EWMA decay for causal spread baseline.</summary>
    public double SpreadEwmaLambda { get; init; } = 47.0d / 48.0d;
    /// <summary>Maximum allowed ratio of current spread to causal EWMA spread.</summary>
    public double MaxSpreadToEwmaMultiple { get; init; } = 2.0d;
    /// <summary>Maximum allowed TrueCostBps / (sigmaHorizon * 10_000).</summary>
    public double MaxFrictionToVolatilityRatio { get; init; } = 0.20d;
    /// <summary>Symmetric clip for observed net bps.</summary>
    public double ObservationClipBps { get; init; } = 500.0d;
    /// <summary>Causal cooldown in H1 bars before re-probing a soft-demoted tuple (0 disables cooldown).</summary>
    public int DemotedCooldownBarsH1 { get; init; } = 48;
}

public readonly record struct UnitEconomicsObservation(
    string Symbol,
    string FamilyId,
    string Timeframe,
    double RealizedNetBps,
    double RealizedGrossBps,
    double RealizedCostBps,
    long CloseTimeUtcMs,
    bool IsShadowEpisode,
    int OverlapHorizonBars = 1);

public readonly record struct TupleEconomicsAssessment(
    bool Admitted,
    bool IsDemoted,
    double TrustMultiplier,
    double EwmaMeanNetBps,
    double StdErrBps,
    double EffectiveObservations,
    string ReasonCode);

/// <summary>Read-only per-tuple adapter state (telemetry only).</summary>
public readonly record struct UnitEconomicsTupleSnapshot(
    string Symbol,
    string FamilyId,
    string Timeframe,
    double EffectiveObservations,
    double EwmaMeanNetBps,
    double StdErrBps,
    bool IsDemoted,
    long DemotionCount,
    long CooldownExpiryCount,
    long ReadmitMeanRecoveredCount,
    long ZOkBelowMinObsCount);

public sealed class CausalUnitEconomicsAdapter
{
    private sealed class TupleState
    {
        public double Weight;
        public double SumNet;
        public double SumNetSq;
        public double SumGross;
        public double SumCost;
        public bool IsDemoted;
        public long DemotedAtUtcMs;
        public long LastNegativeObsUtcMs;
        // passive counters (telemetry only; never read by any decision path)
        public long DemotionCount;
        public long CooldownExpiryCount;
        public long ReadmitMeanRecoveredCount;
        public long ZOkBelowMinObsCount;
    }

    private sealed class SpreadState
    {
        public double EwmaSpreadBps;
        public int Count;
    }

    private readonly CausalUnitEconomicsAdapterConfig _cfg;
    private readonly Dictionary<(string Symbol, string FamilyId, string Timeframe), TupleState> _tuples = new();
    private readonly Dictionary<string, SpreadState> _spreads = new(StringComparer.Ordinal);
    private int _ignoredFutureCount;
    private bool _persistEvidenceAfterCooldown;

    /// <summary>
    /// EXP-AB+C1 V4 Factor P switch (default false = Val 12 reset at cooldown expiry). One-way and only on a fresh instance
    /// (no tuple observed yet), otherwise fail-closed, so a run can never change semantics midway.
    /// </summary>
    public void EnablePersistentEvidenceProbe()
    {
        if (_tuples.Count != 0)
            throw new InvalidOperationException("EnablePersistentEvidenceProbe must be called before any observation (fail-closed).");
        _persistEvidenceAfterCooldown = true;
    }

    /// <summary>True when the V4 Factor P persistent-evidence probe is enabled (default false).</summary>
    public bool PersistEvidenceAfterCooldown => _persistEvidenceAfterCooldown;

    public CausalUnitEconomicsAdapter(CausalUnitEconomicsAdapterConfig? config = null)
    {
        var cfg = config ?? new CausalUnitEconomicsAdapterConfig();
        if (!IsValidConfig(cfg))
            throw new ArgumentException("Invalid CausalUnitEconomicsAdapterConfig.", nameof(config));
        _cfg = cfg;
    }

    /// <summary>Effective configuration of this instance (read-only; used by EXP-AB protection telemetry, IA-1287-m4).</summary>
    public CausalUnitEconomicsAdapterConfig Config => _cfg;

    public int IgnoredFutureObservations => _ignoredFutureCount;

    public static bool IsValidConfig(CausalUnitEconomicsAdapterConfig? cfg)
    {
        if (cfg is null) return false;
        if (!double.IsFinite(cfg.DecayLambda) || cfg.DecayLambda <= 0d || cfg.DecayLambda >= 1.0d) return false;
        if (!double.IsFinite(cfg.MinObservationsForDemote) || cfg.MinObservationsForDemote < 1.0d) return false;
        if (!double.IsFinite(cfg.DemoteZ) || cfg.DemoteZ < 0d) return false;
        if (!double.IsFinite(cfg.ReadmitMinMeanNetBps) || cfg.ReadmitMinMeanNetBps < 0d) return false;
        if (!double.IsFinite(cfg.SpreadEwmaLambda) || cfg.SpreadEwmaLambda <= 0d || cfg.SpreadEwmaLambda >= 1.0d) return false;
        if (!double.IsFinite(cfg.MaxSpreadToEwmaMultiple) || cfg.MaxSpreadToEwmaMultiple < 1.0d) return false;
        if (!double.IsFinite(cfg.MaxFrictionToVolatilityRatio) || cfg.MaxFrictionToVolatilityRatio <= 0d) return false;
        if (!double.IsFinite(cfg.ObservationClipBps) || cfg.ObservationClipBps <= 0d) return false;
        if (cfg.DemotedCooldownBarsH1 < 0) return false;
        return true;
    }

    /// <summary>
    /// Strictly causal observation update (accepts both ShadowReplay matured outcomes and real closed trades).
    /// Ignores any observation with CloseTimeUtcMs > decisionTimeUtcMs.
    /// </summary>
    public bool ObserveEpisode(UnitEconomicsObservation obs, long decisionTimeUtcMs)
    {
        if (string.IsNullOrWhiteSpace(obs.Symbol) ||
            string.IsNullOrWhiteSpace(obs.FamilyId) ||
            string.IsNullOrWhiteSpace(obs.Timeframe))
            return false;
        if (!double.IsFinite(obs.RealizedNetBps) ||
            !double.IsFinite(obs.RealizedGrossBps) ||
            !double.IsFinite(obs.RealizedCostBps) ||
            obs.RealizedCostBps < 0d)
            return false;
        // Val 12: Newey-West overlap weighting requires OverlapHorizonBars >= 1 (fail-closed).
        if (obs.OverlapHorizonBars < 1)
            return false;
        if (obs.CloseTimeUtcMs > decisionTimeUtcMs)
        {
            _ignoredFutureCount++;
            return false;
        }

        var key = (obs.Symbol, obs.FamilyId, obs.Timeframe);
        if (!_tuples.TryGetValue(key, out var st))
        {
            st = new TupleState();
            _tuples[key] = st;
        }

        var net = Clip(obs.RealizedNetBps, _cfg.ObservationClipBps);
        var gross = Clip(obs.RealizedGrossBps, _cfg.ObservationClipBps);
        var cost = Clip(obs.RealizedCostBps, _cfg.ObservationClipBps);
        if (cost < 0d) cost = 0d;

        // Val 12 Newey-West anti-overlap weighting: H overlapping H1 episodes count as ~1 independent cycle.
        var wObs = 1.0d / obs.OverlapHorizonBars;
        var effLam = 1.0d - (1.0d - _cfg.DecayLambda) * wObs;
        st.Weight = effLam * st.Weight + wObs;
        st.SumNet = effLam * st.SumNet + wObs * net;
        st.SumNetSq = effLam * st.SumNetSq + wObs * net * net;
        st.SumGross = effLam * st.SumGross + wObs * gross;
        st.SumCost = effLam * st.SumCost + wObs * cost;

        // Update demote / re-admit state with hysteresis.
        if (st.Weight >= _cfg.MinObservationsForDemote)
        {
            var meanNet = st.SumNet / st.Weight;
            var variance = Math.Max(0d, st.SumNetSq / st.Weight - meanNet * meanNet);
            var stderr = Math.Sqrt(variance / st.Weight);
            var upperNet = meanNet + _cfg.DemoteZ * stderr;

            if (net < 0d && obs.CloseTimeUtcMs > st.LastNegativeObsUtcMs)
            {
                st.LastNegativeObsUtcMs = obs.CloseTimeUtcMs;
            }

            if (!st.IsDemoted && upperNet < 0d)
            {
                st.IsDemoted = true;
                st.DemotionCount++;
                st.DemotedAtUtcMs = obs.CloseTimeUtcMs;
                if (obs.CloseTimeUtcMs > st.LastNegativeObsUtcMs)
                    st.LastNegativeObsUtcMs = obs.CloseTimeUtcMs;
            }
            else if (st.IsDemoted && meanNet >= _cfg.ReadmitMinMeanNetBps)
            {
                st.IsDemoted = false;
                st.ReadmitMeanRecoveredCount++;
            }
        }
        else if (st.Weight > 1e-12d)
        {
            // passive counter only: the z-test would demote but the effective weight is still below MinObservationsForDemote
            var meanLow = st.SumNet / st.Weight;
            var varLow = Math.Max(0d, st.SumNetSq / st.Weight - meanLow * meanLow);
            if (meanLow + _cfg.DemoteZ * Math.Sqrt(varLow / st.Weight) < 0d) st.ZOkBelowMinObsCount++;
        }

        return true;
    }

    public TupleEconomicsAssessment EvaluateTuple(
        string symbol,
        string familyId,
        string timeframe,
        double minRequiredTrust = 0d,
        long? decisionTimeUtcMs = null)
    {
        if (string.IsNullOrWhiteSpace(symbol) ||
            string.IsNullOrWhiteSpace(familyId) ||
            string.IsNullOrWhiteSpace(timeframe) ||
            !double.IsFinite(minRequiredTrust) || minRequiredTrust < 0d || minRequiredTrust > 1d)
        {
            return new TupleEconomicsAssessment(false, true, 0d, 0d, 0d, 0d, "REJECT_ADAPTER_INVALID_INPUT");
        }

        if (!_tuples.TryGetValue((symbol, familyId, timeframe), out var st) || st.Weight <= 1e-12d)
        {
            var trust = 1.0d;
            var ok = trust >= minRequiredTrust;
            return new TupleEconomicsAssessment(ok, false, trust, 0d, 0d, 0d, ok ? "ADMIT_WARMUP_NEUTRAL" : "REJECT_RECOVERY_MIN_TRUST");
        }

        var meanNet = st.SumNet / st.Weight;
        var variance = Math.Max(0d, st.SumNetSq / st.Weight - meanNet * meanNet);
        var stderr = Math.Sqrt(variance / st.Weight);

        if (st.IsDemoted)
        {
            if (decisionTimeUtcMs.HasValue && _cfg.DemotedCooldownBarsH1 > 0)
            {
                var cooldownMs = (long)_cfg.DemotedCooldownBarsH1 * 3_600_000L;
                var refMs = st.DemotedAtUtcMs;
                if (decisionTimeUtcMs.Value >= refMs + cooldownMs)
                {
                    st.CooldownExpiryCount++;
                    if (_persistEvidenceAfterCooldown)
                    {
                        // EXP-AB+C1 V4 Factor P: probe admitted WITHOUT amnesia (accumulated EWMA evidence kept); the unchanged
                        // demote test re-demotes at the next accepted observation if upper < 0 persists.
                        st.IsDemoted = false;
                        st.DemotedAtUtcMs = 0L;
                        var persistTrust = 1.0d;
                        var okPersist = persistTrust >= minRequiredTrust;
                        return new TupleEconomicsAssessment(
                            okPersist, false, persistTrust, meanNet, stderr, st.Weight,
                            okPersist ? ReasonCooldownProbePersistent : "REJECT_RECOVERY_MIN_TRUST");
                    }
                    // Val 12: causal cooldown expired -> re-admit and reset stale negative memory to neutral zero,
                    // so the post-cooldown probe gets a fair MinObservationsForDemote effective cycles.
                    st.IsDemoted = false;
                    st.Weight = 0d;
                    st.SumNet = 0d;
                    st.SumNetSq = 0d;
                    st.SumGross = 0d;
                    st.SumCost = 0d;
                    st.DemotedAtUtcMs = 0L;
                    var probeTrust = 1.0d;
                    var okProbe = probeTrust >= minRequiredTrust;
                    return new TupleEconomicsAssessment(
                        okProbe, false, probeTrust, 0d, 0d, 0d,
                        okProbe ? "ADMIT_ADAPTER_COOLDOWN_PROBE" : "REJECT_RECOVERY_MIN_TRUST");
                }
            }
            return new TupleEconomicsAssessment(false, true, 0d, meanNet, stderr, st.Weight, "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED");
        }

        // Smooth trust multiplier in [0.1, 1.0] for non-demoted tuples.
        double trustMult;
        if (st.Weight < _cfg.MinObservationsForDemote)
        {
            trustMult = 1.0d;
        }
        else if (meanNet >= 0d)
        {
            trustMult = 1.0d;
        }
        else
        {
            // Mean is mildly negative but still within 1*stderr of 0 -> smoothly reduce trust.
            var denom = Math.Max(1e-6d, _cfg.DemoteZ * stderr);
            var ratio = Math.Min(1.0d, Math.Abs(meanNet) / denom);
            trustMult = Math.Max(0.10d, 1.0d - 0.90d * ratio);
        }

        if (trustMult < minRequiredTrust)
        {
            return new TupleEconomicsAssessment(false, false, trustMult, meanNet, stderr, st.Weight, "REJECT_RECOVERY_MIN_TRUST");
        }

        return new TupleEconomicsAssessment(true, false, trustMult, meanNet, stderr, st.Weight, "ADMIT_ADAPTER_OK");
    }

    public int DemotedTupleCount
    {
        get
        {
            var count = 0;
            foreach (var kv in _tuples)
                if (kv.Value.IsDemoted) count++;
            return count;
        }
    }

    public int TrackedTupleCount => _tuples.Count;

    /// <summary>Reason code of the V4 Factor P persistent-evidence cooldown probe.</summary>
    public const string ReasonCooldownProbePersistent = "ADMIT_ADAPTER_COOLDOWN_PROBE_PERSISTENT";

    /// <summary>
    /// Read-only snapshot of every tracked tuple (ordinal order by symbol, family, timeframe). No decision time, no cooldown side
    /// effect, no state change. Telemetry only.
    /// </summary>
    public IReadOnlyList<UnitEconomicsTupleSnapshot> SnapshotTuples()
    {
        var outp = new List<UnitEconomicsTupleSnapshot>(_tuples.Count);
        foreach (var kv in _tuples)
        {
            var st = kv.Value;
            double mean = 0d, se = 0d;
            if (st.Weight > 1e-12d)
            {
                mean = st.SumNet / st.Weight;
                se = Math.Sqrt(Math.Max(0d, st.SumNetSq / st.Weight - mean * mean) / st.Weight);
            }
            outp.Add(new UnitEconomicsTupleSnapshot(kv.Key.Symbol, kv.Key.FamilyId, kv.Key.Timeframe, st.Weight, mean, se, st.IsDemoted,
                st.DemotionCount, st.CooldownExpiryCount, st.ReadmitMeanRecoveredCount, st.ZOkBelowMinObsCount));
        }
        outp.Sort((x, y) =>
        {
            var c = string.CompareOrdinal(x.Symbol, y.Symbol);
            if (c != 0) return c;
            c = string.CompareOrdinal(x.FamilyId, y.FamilyId);
            return c != 0 ? c : string.CompareOrdinal(x.Timeframe, y.Timeframe);
        });
        return outp;
    }

    /// <summary>Updates causal EWMA of spread (bps) for a symbol on a closed bar.</summary>
    public bool ObserveSpread(string symbol, double spreadBps)
    {
        if (string.IsNullOrWhiteSpace(symbol) || !double.IsFinite(spreadBps) || spreadBps < 0d)
            return false;

        if (!_spreads.TryGetValue(symbol, out var st))
        {
            _spreads[symbol] = new SpreadState { EwmaSpreadBps = spreadBps, Count = 1 };
            return true;
        }

        var lam = _cfg.SpreadEwmaLambda;
        st.EwmaSpreadBps = lam * st.EwmaSpreadBps + (1.0d - lam) * spreadBps;
        st.Count++;
        return true;
    }

    public double GetEwmaSpreadBps(string symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol) || !_spreads.TryGetValue(symbol, out var st))
            return 0d;
        return st.EwmaSpreadBps;
    }

    /// <summary>
    /// Causal liquidity filter: rejects entries when current spread exceeds MaxSpreadToEwmaMultiple * EWMA(spread).
    /// </summary>
    public bool PassesLiquiditySpreadFilter(string symbol, double currentSpreadBps)
    {
        if (string.IsNullOrWhiteSpace(symbol) || !double.IsFinite(currentSpreadBps) || currentSpreadBps < 0d)
            return false;
        if (!_spreads.TryGetValue(symbol, out var st) || st.Count < 3 || st.EwmaSpreadBps <= 1e-9d)
            return true;
        return currentSpreadBps <= _cfg.MaxSpreadToEwmaMultiple * st.EwmaSpreadBps;
    }

    /// <summary>
    /// Causal friction-to-volatility filter: rejects horizons/regimes where
    /// TrueCostBps / (sigmaHorizonFraction * 10_000) > MaxFrictionToVolatilityRatio (default 0.25).
    /// </summary>
    public static bool PassesFrictionToVolatilityFilter(
        double trueRoundTripCostBps,
        double sigmaHorizonFraction,
        double maxRatio = 0.20d)
    {
        if (!double.IsFinite(trueRoundTripCostBps) || trueRoundTripCostBps < 0d ||
            !double.IsFinite(sigmaHorizonFraction) || sigmaHorizonFraction <= 0d ||
            !double.IsFinite(maxRatio) || maxRatio <= 0d)
            return false;

        var sigmaBps = sigmaHorizonFraction * 10_000d;
        if (sigmaBps <= 1e-9d) return false;
        return (trueRoundTripCostBps / sigmaBps) <= maxRatio;
    }

    private static double Clip(double value, double limit)
    {
        if (value > limit) return limit;
        if (value < -limit) return -limit;
        return value;
    }
}
