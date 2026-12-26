// MXM EXP-AB+C1 V3 Factor A (2026-12-25) — causal online class x family x horizon pooling for the XIX-A unit-economics
// soft-demote (OPT-IN, default OFF; wired only into research/wave2eval, scope DEV_WAVE2EVAL_ONLY, no Replay/Cloud parity claimed).
//
// Design contract (preregistered in team/quant-51817011817-v2-postmortem.md section 7.1, sha256 a6d4ffda...160e):
//  * A SECOND CausalUnitEconomicsAdapter instance with EXACTLY the same configuration as the per-symbol adapter (Core defaults:
//    MinObservationsForDemote 10, DemoteZ 1.0, DecayLambda 39/40, ReadmitMinMeanNetBps 0, DemotedCooldownBarsH1 48). No new
//    parameter, no new threshold. Its tuple key is (CLASS:<assetClass>, FamilyId, Timeframe), where assetClass is the asset class
//    already fixed ex-ante in the symbol terms (fx, energy, index_asia, index_eu_us, equity, crypto, metal). ZERO symbol list.
//  * It receives EXACTLY the same observations as the per-symbol adapter (real closes + matured shadow episodes, same Newey-West
//    overlap weighting, same anti-lookahead guard: CloseTimeUtcMs > decisionTimeUtcMs is ignored fail-closed).
//  * Decision rule OR (strictly more restrictive, never more permissive): a candidate admitted by the per-symbol tuple is rejected
//    when the class tuple is soft-demoted. A candidate rejected by the per-symbol tuple stays rejected with its own reason.
//    The class tuple never changes the per-symbol trust multiplier and never re-admits anything.
//  * Unknown / empty asset class -> the class tuple cannot be formed -> REJECT (fail-closed; Wave2Eval also refuses the run).
// Synthetic checks only; nothing here is an economic qualification (Economic verdict: UNDEMONSTRATED).
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed class CausalClassPooledAdapterDemotion
{
    public const string ReasonClassSoftDemoted = "REJECT_CAUSAL_ADAPTER_CLASS_SOFT_DEMOTED";
    public const string ReasonClassUnmapped = "REJECT_CAUSAL_ADAPTER_CLASS_UNMAPPED_FAIL_CLOSED";
    public const string ClassKeyPrefix = "CLASS:";

    private readonly CausalUnitEconomicsAdapter _pooled;
    private readonly SortedSet<string> _keys = new(StringComparer.Ordinal);

    /// <summary>The pooled adapter is built from the SAME configuration object as the per-symbol adapter (Core defaults when null).</summary>
    /// <param name="persistEvidenceAfterCooldown">EXP-AB+C1 V4 Factor P (default false = identical to V3): the pooled adapter keeps
    /// its accumulated EWMA evidence at cooldown expiry (CausalUnitEconomicsAdapter.EnablePersistentEvidenceProbe).</param>
    public CausalClassPooledAdapterDemotion(CausalUnitEconomicsAdapterConfig? config = null, bool persistEvidenceAfterCooldown = false)
    {
        _pooled = new CausalUnitEconomicsAdapter(config);
        if (persistEvidenceAfterCooldown) _pooled.EnablePersistentEvidenceProbe();
    }

    /// <summary>True when the V4 Factor P persistent-evidence probe is enabled on the pool.</summary>
    public bool PersistEvidenceAfterCooldown => _pooled.PersistEvidenceAfterCooldown;

    /// <summary>Read-only snapshot of every class tuple (Symbol = "CLASS:x"); telemetry only, no side effect.</summary>
    public IReadOnlyList<UnitEconomicsTupleSnapshot> SnapshotTuples() => _pooled.SnapshotTuples();

    public CausalUnitEconomicsAdapterConfig Config => _pooled.Config;
    public int IgnoredFutureObservations => _pooled.IgnoredFutureObservations;
    public int TrackedTupleCount => _pooled.TrackedTupleCount;
    public int DemotedTupleCount => _pooled.DemotedTupleCount;

    /// <summary>Normalised class key ("CLASS:fx"), or null for an unknown / empty / whitespace asset class (fail-closed).</summary>
    public static string? ClassKey(string? assetClass)
    {
        var c = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        if (c.Length == 0 || c == "unknown") return null;
        return ClassKeyPrefix + c;
    }

    /// <summary>Tuple label "CLASS:fx|FAMILY|H24" used by the passive telemetry.</summary>
    public static string TupleLabel(string classKey, string familyId, string timeframe) => classKey + "|" + familyId + "|" + timeframe;

    /// <summary>Feeds the per-symbol observation into the class x family x horizon pool (identical fields, symbol replaced by the class key).</summary>
    public bool Observe(string? assetClass, UnitEconomicsObservation obs, long decisionTimeUtcMs)
    {
        var key = ClassKey(assetClass);
        if (key is null) return false;
        var ok = _pooled.ObserveEpisode(obs with { Symbol = key }, decisionTimeUtcMs);
        if (ok) _keys.Add(TupleLabel(key, obs.FamilyId, obs.Timeframe));
        return ok;
    }

    /// <summary>
    /// Decision-time class assessment (same lazy cooldown semantics as the per-symbol adapter). Admission is judged with
    /// minRequiredTrust = 0, i.e. ONLY a soft-demoted class tuple (or an unmapped class) is a rejection.
    /// </summary>
    public TupleEconomicsAssessment EvaluateClass(string? assetClass, string familyId, string timeframe, long decisionTimeUtcMs)
    {
        var key = ClassKey(assetClass);
        if (key is null) return new TupleEconomicsAssessment(false, true, 0d, 0d, 0d, 0d, ReasonClassUnmapped);
        return _pooled.EvaluateTuple(key, familyId, timeframe, 0d, decisionTimeUtcMs);
    }

    /// <summary>Read-only snapshot of a class tuple (no decision time -> no cooldown side effect). Telemetry only.</summary>
    public TupleEconomicsAssessment Peek(string classKey, string familyId, string timeframe) =>
        _pooled.EvaluateTuple(classKey, familyId, timeframe);

    /// <summary>Every class tuple that received at least one accepted observation, as "CLASS:x|FAMILY|TF" (ordinal order).</summary>
    public IReadOnlyCollection<string> TupleLabels => _keys;

    /// <summary>
    /// OR rule: symbol rejected -> symbol assessment unchanged; symbol admitted and class rejected -> rejection with the class
    /// reason (trust 0); otherwise the symbol assessment unchanged (the class never raises or lowers the per-symbol trust).
    /// </summary>
    public static TupleEconomicsAssessment CombineOr(TupleEconomicsAssessment symbol, TupleEconomicsAssessment cls)
    {
        if (!symbol.Admitted) return symbol;
        if (cls.Admitted) return symbol;
        var reason = cls.ReasonCode == ReasonClassUnmapped ? ReasonClassUnmapped : ReasonClassSoftDemoted;
        return new TupleEconomicsAssessment(false, true, 0d, cls.EwmaMeanNetBps, cls.StdErrBps, cls.EffectiveObservations, reason);
    }
}
