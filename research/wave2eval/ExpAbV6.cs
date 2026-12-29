using System.Text.Json;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-AB+C1 V6 "V6-EPA" (edge-priority allocation without cannibalisation; OPT-IN, default OFF; scope DEV_WAVE2EVAL_ONLY,
/// replayCloudParityClaimed = false). Preregistered in team/quant-v5-postmortem-and-v6-architecture.md section 6.1 (Option 1,
/// sha256 391385824cee374d25bf639dfa216f9b4180f9ed17bf6a8c5272903d041c4225) after the V5 post-mortem of 51993046785 + 51965779554.
/// Factorial on the V5U base (34-symbol assembled Dev universe, Factor U signal-only class, Factor R OFF / excluded):
///  - Factor Q "expAbV6HardClassDemotion": HARD class x family x horizon quality gate. A V6-owned CausalClassPooledAdapterDemotion
///    (Mxm.Core, SAME Core default configuration as the per-symbol adapter: MinObservationsForDemote 10, DemoteZ 1.0,
///    ReadmitMinMeanNetBps 0, DemotedCooldownBarsH1 48, DecayLambda 39/40 - ZERO new numeric parameter) receives exactly the
///    per-symbol adapter observations (real closes + matured shadow episodes, same Newey-West overlap weighting, same anti-lookahead
///    guard). The class key is the ex-ante class seen by the Track B confirmation (Factor U signal-only class for the 9 Dev supplement
///    symbols, SymbolTerms.AssetClass otherwise). A candidate ADMITTED by the per-symbol adapter whose class tuple is demoted is
///    rejected (REJECT_V6_HARD_CLASS_DEMOTION; an unmapped class is REJECT_V6_HARD_CLASS_DEMOTION_UNMAPPED, fail-closed). A candidate
///    rejected by the per-symbol adapter stays rejected with its own reason; an admitted candidate keeps its EXACT per-symbol
///    assessment (trust multiplier unchanged). Root cause of the former 0 rejections (MINOR-7): the per-symbol tuples fragment the
///    evidence (Newey-West weight 1/H per H24 shadow episode, amnesia at cooldown expiry) and never reach 10 effective
///    observations with upper < 0; the class pool aggregates the same evidence across the symbols of one class.
///  - Factor P "expAbV6HeadroomReservation": headroom reservation for the priority tuple tau*. tau* = the class pool tuple with the
///    highest causal lower bound LCB = EwmaMeanNetBps - DemoteZ * StdErrBps among the non-demoted tuples with
///    EffectiveObservations >= MinObservationsForDemote and LCB > ReadmitMinMeanNetBps (same constants as Q; ties broken by
///    ordinal label). r* = the smallest causal min-lot WCL (the run's own CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur
///    x MinimumUnits, last value observed at or before the decision) among the symbols of tau*. A candidate ADMITTED by the allocator
///    whose tuple is not tau* is rejected (REJECT_V6_HEADROOM_RESERVATION) when E - Floor - (held/pending WCL + its own WCL) < r*,
///    every term read from the allocator's own CleanSlateDecision. No tau* or no r* observed -> no reservation (control decision).
///  - "expAbC1V6PassiveTelemetry": decision-neutral observers (pool, tau*, counterfactual Q/P counters); the factor arms always carry it.
/// ZERO RELAXATION, by construction and by a runtime fail-closed witness: Q and P can only turn an admission into a rejection.
/// Every V6 admission is checked to be an admission of the control rule in the same state (V6WitnessAssessment /
/// V6WitnessHeadroom); any violation throws EXP_AB_V6_RELAXATION_DETECTED. Protections (risk caps, soft demote, XIX-A breaker),
/// the Factor U sizing layer (GapFloor 0.030, EXP-C1 AlwaysFloor true, spread-cap class) and the pool configuration are re-verified
/// at telemetry time (fail-closed). V6 excludes V3 / V4 factors and V5 Factor R (fail-closed). When every V6 key is absent or false
/// every V6 method is an exact identity (no state, no telemetry key). Economic verdict: UNDEMONSTRATED.
/// </summary>
internal sealed partial class ExpAbFlags
{
    internal const string ConfigV6HardClassDemotion = "expAbV6HardClassDemotion";
    internal const string ConfigV6HeadroomReservation = "expAbV6HeadroomReservation";
    internal const string ConfigV6Telemetry = "expAbC1V6PassiveTelemetry";
    internal const string ReasonV6HardClassDemotion = "REJECT_V6_HARD_CLASS_DEMOTION";
    internal const string ReasonV6HardClassUnmapped = "REJECT_V6_HARD_CLASS_DEMOTION_UNMAPPED";
    internal const string ReasonV6HeadroomReservation = "REJECT_V6_HEADROOM_RESERVATION";
    internal const string V6RelaxationDetected = "EXP_AB_V6_RELAXATION_DETECTED";
    internal const string V6Preregistration = "team/quant-v5-postmortem-and-v6-architecture.md sha256 391385824cee374d25bf639dfa216f9b4180f9ed17bf6a8c5272903d041c4225 section 6.1 (Option 1 V6-EPA); DIRECTOR GO Option 1";

    internal bool V6Q { get; }
    internal bool V6P { get; }
    internal bool V6Tel { get; }
    private bool V6Any => V6Q || V6P || V6Tel;

    private readonly CausalClassPooledAdapterDemotion? _v6Pool;
    private readonly Dictionary<(string Symbol, string Family, string Tf), (string ClassKey, decimal Wcl, long Ms)> _v6MinLotWcl = new();
    private long _v6QEvaluated, _v6QSymbolRejected, _v6QRejectApplied, _v6QUnmappedRejectApplied, _v6QWouldRejectCounterfactual;
    private long _v6PEvaluated, _v6PControlRejectedUntouched, _v6PInactiveNoPriorityTuple, _v6PInactiveNoReserve, _v6PExemptPriorityTuple;
    private long _v6PRejectApplied, _v6PWouldRejectCounterfactual;
    private long _v6WitnessChecks, _v6WitnessViolations;
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _v6QByClassMonth = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _v6PByClassMonth = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _v6PriorityByMonth = new(StringComparer.Ordinal);
    private readonly List<(string Month, string Tuple, string To)> _v6Transitions = new();
    private readonly SortedSet<string> _v6EverDemoted = new(StringComparer.Ordinal);

    private static (bool Q, bool P, bool Tel) ReadV6(JsonElement cfg, bool pistaB, bool v3a, bool v3b, bool v3tel, bool v4p, bool v4g, bool v4tel, bool v5r)
    {
        var q = ReadBool(cfg, ConfigV6HardClassDemotion, "INPUT_EXP_AB_V6_HARD_CLASS_DEMOTION_FLAG_INVALID");
        var p = ReadBool(cfg, ConfigV6HeadroomReservation, "INPUT_EXP_AB_V6_HEADROOM_RESERVATION_FLAG_INVALID");
        var tel = ReadBool(cfg, ConfigV6Telemetry, "INPUT_EXP_AB_C1_V6_FLAG_INVALID");
        // fail-closed: V6 is defined on the Track B (UX_V2_C1on / V5U) base and is orthogonal to V3 / V4 and to the falsified V5 Factor R
        if ((q || p) && !pistaB) throw new Wave2Failure("INPUT_EXP_AB_V6_REQUIRES_PISTA_B");
        if ((q || p || tel) && (v3a || v3b || v3tel || v4p || v4g || v4tel)) throw new Wave2Failure("INPUT_EXP_AB_V6_EXCLUDES_V3_V4_FACTORS");
        if ((q || p || tel) && v5r) throw new Wave2Failure("INPUT_EXP_AB_V6_EXCLUDES_V5_FACTOR_R");
        return (q, p, tel || q || p);
    }

    /// <summary>The pool must carry EXACTLY the preregistered Core defaults (verification literals, not new parameters).</summary>
    internal static bool IsPreregisteredV6PoolConfig(CausalUnitEconomicsAdapterConfig c) =>
        c.MinObservationsForDemote == 10d && c.DemoteZ == 1.0d && c.ReadmitMinMeanNetBps == 0d && c.DemotedCooldownBarsH1 == 48 &&
        c.DecayLambda == 39.0d / 40.0d;

    private static CausalClassPooledAdapterDemotion NewV6Pool()
    {
        var pool = new CausalClassPooledAdapterDemotion(new CausalUnitEconomicsAdapterConfig());
        if (!IsPreregisteredV6PoolConfig(pool.Config)) throw new Wave2Failure("EXP_AB_V6_POOL_CONFIG_NOT_PREREGISTERED");
        return pool;
    }

    /// <summary>Ex-ante class used by V6: the Factor U signal-only class when mapped, otherwise the terms class (never a sizing input).</summary>
    private string V6ClassOf(string symbol, string? assetClass) =>
        _v5SignalClass.TryGetValue(symbol, out var c) ? c : (assetClass ?? string.Empty);

    private static void V6Bump(SortedDictionary<string, SortedDictionary<string, long>> d, string a, string b)
    {
        if (!d.TryGetValue(a, out var x)) d[a] = x = new SortedDictionary<string, long>(StringComparer.Ordinal);
        x[b] = x.GetValueOrDefault(b) + 1;
    }

    // ---------------- zero-relaxation witness (runtime, fail-closed)

    /// <summary>Q contract: a V6 admission must be the control's admission with the IDENTICAL assessment. Throws on a violation.</summary>
    internal void V6WitnessAssessment(TupleEconomicsAssessment control, TupleEconomicsAssessment v6)
    {
        _v6WitnessChecks++;
        if (v6.Admitted && !(control.Admitted && v6.Equals(control)))
        {
            _v6WitnessViolations++;
            throw new Wave2Failure(V6RelaxationDetected);
        }
    }

    /// <summary>P contract: V6 may admit only what the control rule (allocator + every earlier gate) admitted. Throws on a violation.</summary>
    internal void V6WitnessHeadroom(bool controlAdmitted, bool v6Admitted)
    {
        _v6WitnessChecks++;
        if (v6Admitted && !controlAdmitted)
        {
            _v6WitnessViolations++;
            throw new Wave2Failure(V6RelaxationDetected);
        }
    }

    // ---------------- decision hooks (identity unless a V6 key is on)

    /// <summary>Feeds the per-symbol adapter observation (unchanged) into the V6 class pool. No-op when V6 is off.</summary>
    private void ObserveV6ClassEpisode(string? assetClass, UnitEconomicsObservation obs, long decisionMs)
    {
        if (_v6Pool is null) return;
        var cls = V6ClassOf(obs.Symbol, assetClass);
        var key = CausalClassPooledAdapterDemotion.ClassKey(cls);
        var before = key is not null && _v6Pool.Peek(key, obs.FamilyId, obs.Timeframe).IsDemoted;
        if (!_v6Pool.Observe(cls, obs, decisionMs) || key is null) return;
        var label = CausalClassPooledAdapterDemotion.TupleLabel(key, obs.FamilyId, obs.Timeframe);
        var after = _v6Pool.Peek(key, obs.FamilyId, obs.Timeframe).IsDemoted;
        if (!before && after) { _v6Transitions.Add((Month(decisionMs), label, "DEMOTED")); _v6EverDemoted.Add(label); }
        else if (before && !after) _v6Transitions.Add((Month(decisionMs), label, "READMITTED_MEAN_RECOVERED"));
    }

    /// <summary>
    /// Factor Q at decision time (after the per-symbol adapter). Symbol rejected -> unchanged. Symbol admitted -> the class tuple is
    /// evaluated (same lazy cooldown semantics as the Core adapter, in EVERY V6 arm so the pool dynamics do not depend on Q);
    /// Q ON and class demoted / unmapped -> rejection; otherwise the symbol assessment is returned UNCHANGED.
    /// </summary>
    private TupleEconomicsAssessment ApplyV6ClassDemotion(TupleEconomicsAssessment symbolEval, string? assetClass, string symbol, string familyId, string timeframe, long decisionMs)
    {
        if (!V6Any || _v6Pool is null) return symbolEval;
        if (!symbolEval.Admitted) { _v6QSymbolRejected++; V6WitnessAssessment(symbolEval, symbolEval); return symbolEval; }
        _v6QEvaluated++;
        var cls = V6ClassOf(symbol, assetClass);
        var key = CausalClassPooledAdapterDemotion.ClassKey(cls);
        var label = key is null ? "UNMAPPED|" + familyId + "|" + timeframe : CausalClassPooledAdapterDemotion.TupleLabel(key, familyId, timeframe);
        var beforeDemoted = key is not null && _v6Pool.Peek(key, familyId, timeframe).IsDemoted;
        var c = _v6Pool.EvaluateClass(cls, familyId, timeframe, decisionMs);
        if (beforeDemoted && c.Admitted) _v6Transitions.Add((Month(decisionMs), label, "READMITTED_COOLDOWN_PROBE"));
        var result = symbolEval;
        if (!c.Admitted)
        {
            if (V6Q)
            {
                var reason = key is null ? ReasonV6HardClassUnmapped : ReasonV6HardClassDemotion;
                result = new TupleEconomicsAssessment(false, true, 0d, c.EwmaMeanNetBps, c.StdErrBps, c.EffectiveObservations, reason);
                if (key is null) _v6QUnmappedRejectApplied++; else _v6QRejectApplied++;
                V6Bump(_v6QByClassMonth, label, Month(decisionMs));
            }
            else _v6QWouldRejectCounterfactual++;
        }
        V6WitnessAssessment(symbolEval, result);
        return result;
    }

    /// <summary>Causal min-lot WCL of a candidate (the run's own allocator WCL x MinimumUnits), keyed by symbol x family x horizon.</summary>
    internal void ObserveV6MinLotWcl(string symbol, string familyId, string timeframe, SymbolTerms t, decimal minLotWclEur, long closeTime)
    {
        if (!V6Any) return;
        if (minLotWclEur <= 0m || minLotWclEur == decimal.MaxValue) return;
        var key = CausalClassPooledAdapterDemotion.ClassKey(V6ClassOf(symbol, t.AssetClass));
        if (key is null) return;
        _v6MinLotWcl[(symbol, familyId, timeframe)] = (key, minLotWclEur, closeTime);
    }

    /// <summary>tau*: highest causal LCB = mean - DemoteZ * stderr among eligible non-demoted class tuples (null when none).</summary>
    private (string Label, string ClassKey, string Family, string Tf, double Lcb)? V6PriorityTuple()
    {
        if (_v6Pool is null) return null;
        var cfg = _v6Pool.Config;
        (string Label, string ClassKey, string Family, string Tf, double Lcb)? best = null;
        foreach (var s in _v6Pool.SnapshotTuples())
        {
            if (s.IsDemoted || !(s.EffectiveObservations >= cfg.MinObservationsForDemote)) continue;
            var lcb = s.EwmaMeanNetBps - cfg.DemoteZ * s.StdErrBps;
            if (!double.IsFinite(lcb) || !(lcb > cfg.ReadmitMinMeanNetBps)) continue;
            var label = CausalClassPooledAdapterDemotion.TupleLabel(s.Symbol, s.FamilyId, s.Timeframe);
            if (best is null || lcb > best.Value.Lcb || (lcb == best.Value.Lcb && string.CompareOrdinal(label, best.Value.Label) < 0))
                best = (label, s.Symbol, s.FamilyId, s.Timeframe, lcb);
        }
        return best;
    }

    /// <summary>
    /// Factor P after the allocator (and every XIX-A / two-tier gate). Returns true ONLY for a decision the control admitted and
    /// only when P is ON and the reservation is violated; a control rejection is never touched (it stays rejected).
    /// </summary>
    internal bool RejectV6Headroom(CleanSlateDecision decision, string symbol, string familyId, string timeframe, SymbolTerms t, long closeTime)
    {
        if (!V6Any) return false;
        var controlAdmitted = decision.Admitted && decision.VolumeUnits > 0m;
        if (!controlAdmitted) { _v6PControlRejectedUntouched++; V6WitnessHeadroom(false, false); return false; }
        _v6PEvaluated++;
        var star = V6PriorityTuple();
        if (star is null) { _v6PInactiveNoPriorityTuple++; V6WitnessHeadroom(true, true); return false; }
        V6Bump(_v6PriorityByMonth, Month(closeTime), star.Value.Label);
        var key = CausalClassPooledAdapterDemotion.ClassKey(V6ClassOf(symbol, t.AssetClass));
        var label = key is null ? "UNMAPPED|" + familyId + "|" + timeframe : CausalClassPooledAdapterDemotion.TupleLabel(key, familyId, timeframe);
        if (label == star.Value.Label) { _v6PExemptPriorityTuple++; V6WitnessHeadroom(true, true); return false; }
        decimal? rStar = null;
        foreach (var kv in _v6MinLotWcl)
            if (kv.Value.ClassKey == star.Value.ClassKey && kv.Key.Family == star.Value.Family && kv.Key.Tf == star.Value.Tf && kv.Value.Ms <= closeTime)
                rStar = rStar is null ? kv.Value.Wcl : Math.Min(rStar.Value, kv.Value.Wcl);
        if (rStar is null) { _v6PInactiveNoReserve++; V6WitnessHeadroom(true, true); return false; }
        var residual = decision.EquityEur - decision.FloorEur - decision.HeldPendingWorstCaseEur - decision.WorstCaseNewEur;
        if (residual >= rStar.Value) { V6WitnessHeadroom(true, true); return false; }
        if (!V6P) { _v6PWouldRejectCounterfactual++; V6WitnessHeadroom(true, true); return false; }
        _v6PRejectApplied++;
        V6Bump(_v6PByClassMonth, label, Month(closeTime));
        V6WitnessHeadroom(true, false);
        return true;
    }

    /// <summary>Factor U sizing-layer invariants of every mapped symbol (computed with the run's own functions): never relaxed.</summary>
    private (bool Relaxed, List<Dictionary<string, object?>> Rows) V6SizingWitness()
    {
        var rows = new List<Dictionary<string, object?>>();
        var relaxed = false;
        foreach (var a in _v5ClassMapApplied)
        {
            var sym = (string)a["symbol"]!;
            var sizing = (string?)a["sizingAssetClass"] ?? string.Empty;
            var inv = V5SizingInvariants(sym, sizing);
            var ctl = V5SizingInvariants(sym, "unknown");
            var ok = V5IsUnknown(sizing) && inv == ctl && inv.GapFloorCore == Program.UnknownGapFloor && inv.GapFloorW2E == Program.UnknownGapFloor && inv.AlwaysFloor;
            relaxed |= !ok;
            rows.Add(new Dictionary<string, object?>
            {
                ["symbol"] = sym, ["sizingAssetClass"] = sizing, ["gapFloor"] = inv.GapFloorCore, ["gapFloorWave2Eval"] = inv.GapFloorW2E,
                ["expC1AlwaysFloor"] = inv.AlwaysFloor, ["spreadCapClass"] = inv.SpreadCapClass.ToString(),
                ["spreadCapClassControl"] = ctl.SpreadCapClass.ToString(), ["identicalToControl"] = ok,
            });
        }
        return (relaxed, rows);
    }

    private void AddV6Telemetry(Dictionary<string, object?> t, ExpAbProtectionState protections)
    {
        if (!V6Any) return;
        var (sizingRelaxed, sizingRows) = V6SizingWitness();
        var protectionsChanged = protections.RiskLimitsChanged || protections.SoftDemotedRelaxed || protections.XixaBreakerRelaxed || protections.Mismatches.Count != 0;
        // fail-closed: a decision-changing V6 factor never runs with a relaxed protection or a relaxed Factor U sizing layer
        if ((V6Q || V6P) && (sizingRelaxed || protectionsChanged)) throw new Wave2Failure(V6RelaxationDetected);
        if (_v6WitnessViolations != 0) throw new Wave2Failure(V6RelaxationDetected);
        var cfg = _v6Pool!.Config;
        var star = V6PriorityTuple();
        static Dictionary<string, object?> Nest(SortedDictionary<string, SortedDictionary<string, long>> d) =>
            d.ToDictionary(kv => kv.Key, kv => (object?)kv.Value.ToDictionary(x => x.Key, x => (object?)x.Value));
        t["v6"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1.v6.v1",
            ["scope"] = Scope,
            ["replayCloudParityClaimed"] = false,
            ["passiveTelemetry"] = V6Tel,
            ["factorQ_hardClassDemotion"] = V6Q,
            ["factorP_headroomReservation"] = V6P,
            ["factorU_signalOnlyClassBase"] = V5U,
            ["factorR_remainderBreakEven"] = V5R,
            ["preregistration"] = V6Preregistration,
            ["poolConfig"] = new Dictionary<string, object?>
            {
                ["minObservationsForDemote"] = cfg.MinObservationsForDemote, ["demoteZ"] = cfg.DemoteZ,
                ["readmitMinMeanNetBps"] = cfg.ReadmitMinMeanNetBps, ["demotedCooldownBarsH1"] = cfg.DemotedCooldownBarsH1,
                ["decayLambda"] = cfg.DecayLambda, ["preregisteredCoreDefaults"] = IsPreregisteredV6PoolConfig(cfg),
                ["newNumericParameters"] = 0,
            },
            ["factorQ"] = new Dictionary<string, object?>
            {
                ["mode"] = V6Q ? "APPLIED" : "COUNTERFACTUAL",
                ["reason"] = ReasonV6HardClassDemotion,
                ["classKeySource"] = "Factor U signal-only class when mapped, else SymbolTerms.AssetClass (never a sizing input)",
                ["symbolAdmittedClassEvaluated"] = _v6QEvaluated,
                ["symbolRejectedUntouched"] = _v6QSymbolRejected,
                ["rejectApplied"] = _v6QRejectApplied,
                ["unmappedRejectApplied"] = _v6QUnmappedRejectApplied,
                ["wouldRejectCounterfactual"] = _v6QWouldRejectCounterfactual,
                ["tuplesEverDemoted"] = _v6EverDemoted.ToList(),
                ["demotedTuplesAtEnd"] = _v6Pool.DemotedTupleCount,
                ["trackedTuples"] = _v6Pool.TrackedTupleCount,
                ["ignoredFutureObservations"] = _v6Pool.IgnoredFutureObservations,
                ["rejectsByTupleMonth"] = Nest(_v6QByClassMonth),
                ["transitions"] = _v6Transitions.Select(x => new Dictionary<string, object?> { ["month"] = x.Month, ["tuple"] = x.Tuple, ["to"] = x.To }).ToList(),
                ["tuplesAtEnd"] = _v6Pool.SnapshotTuples().Select(s => new Dictionary<string, object?>
                {
                    ["tuple"] = CausalClassPooledAdapterDemotion.TupleLabel(s.Symbol, s.FamilyId, s.Timeframe),
                    ["effectiveObservations"] = s.EffectiveObservations, ["ewmaMeanNetBps"] = s.EwmaMeanNetBps, ["stdErrBps"] = s.StdErrBps,
                    ["isDemoted"] = s.IsDemoted, ["demotionCount"] = s.DemotionCount, ["cooldownExpiryCount"] = s.CooldownExpiryCount,
                    ["readmitMeanRecoveredCount"] = s.ReadmitMeanRecoveredCount, ["zOkBelowMinObsCount"] = s.ZOkBelowMinObsCount,
                }).ToList(),
            },
            ["factorP"] = new Dictionary<string, object?>
            {
                ["mode"] = V6P ? "APPLIED" : "COUNTERFACTUAL",
                ["reason"] = ReasonV6HeadroomReservation,
                ["rule"] = "reject a non-tau* admission when E - Floor - (heldPendingWCL + WCL_new) < r* (min-lot WCL of tau*); tau* = argmax LCB",
                ["controlAdmittedEvaluated"] = _v6PEvaluated,
                ["controlRejectedUntouched"] = _v6PControlRejectedUntouched,
                ["inactiveNoPriorityTuple"] = _v6PInactiveNoPriorityTuple,
                ["inactiveNoReserveObserved"] = _v6PInactiveNoReserve,
                ["exemptPriorityTuple"] = _v6PExemptPriorityTuple,
                ["rejectApplied"] = _v6PRejectApplied,
                ["wouldRejectCounterfactual"] = _v6PWouldRejectCounterfactual,
                ["rejectsByTupleMonth"] = Nest(_v6PByClassMonth),
                ["priorityTupleByMonth"] = Nest(_v6PriorityByMonth),
                ["priorityTupleAtEnd"] = star?.Label,
                ["minLotWclObservedTuples"] = _v6MinLotWcl.Count,
            },
            ["zeroRelaxationWitness"] = new Dictionary<string, object?>
            {
                ["rule"] = "admittedV6 => admittedControlRule(same state); Q/P only add rejections",
                ["checks"] = _v6WitnessChecks,
                ["violations"] = _v6WitnessViolations,
            },
            ["v6ZeroRelaxationViolations"] = _v6WitnessViolations,
            ["sizingLayerRelaxed"] = sizingRelaxed,
            ["sizingInvariants"] = sizingRows,
            ["protectionsChanged"] = protectionsChanged,
        };
    }

    private static void SelfTestV6(Action<bool, string> check, ExpAbProtectionState canonical, long end)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); var f = Parse(d.RootElement.Clone()); f.ApplyV5ClassMap(new Dictionary<string, SymbolTerms>(StringComparer.Ordinal)); return f; }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        static SymbolTerms T(string sym, string cls) => new() { Symbol = sym, AssetClass = cls, Factor = cls.ToUpperInvariant(), Contract = Contract(1000m, 1000m) };
        static CleanSlateDecision D(bool admitted, decimal equity, decimal floor, decimal held, decimal wclNew) =>
            new(admitted, admitted ? "ADMIT" : "REJECT_GRANULARITY_WCL", admitted ? 1000m : 0m, equity, 300m, floor, held, wclNew, 0m, 0m, 0m, 0m, false);
        const string A = "\"expAbPistaAAsymmetricExit\": true";
        const string B = "\"expAbPistaBSignalEngine\": true";
        const string U = "\"expAbV5ClassMapCompletion\": true";
        const string Q = "\"expAbV6HardClassDemotion\": true";
        const string Pp = "\"expAbV6HeadroomReservation\": true";
        const string Tl = "\"expAbC1V6PassiveTelemetry\": true";
        const long H = 3_600_000L;
        var none = new List<ClosedCycle>();
        var admit = new TupleEconomicsAssessment(true, false, 1d, 0d, 0d, 0d, "ADMIT_ADAPTER_OK");
        var symRej = new TupleEconomicsAssessment(false, true, 0d, -5d, 1d, 12d, "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED");
        static void Neg(ExpAbFlags f, string cls, string sym, string fam, long upto) { for (var i = 1; i <= upto; i++) f.ObserveClassEpisode(cls, new UnitEconomicsObservation(sym, fam, "H24", -10d - (i % 3), -8d, 2d, i * H, false), i * H); }
        static void Pos(ExpAbFlags f, string cls, string sym, string fam, long upto) { for (var i = 1; i <= upto; i++) f.ObserveClassEpisode(cls, new UnitEconomicsObservation(sym, fam, "H24", 20d + (i % 3), 22d, 2d, i * H, false), i * H); }

        // 1. default OFF identity + invalid / unsupported combinations fail closed
        var off = P("{" + A + ", " + B + "}");
        Neg(off, "fx", "EURUSD", "F", 12);
        off.ObserveV6MinLotWcl("EURUSD", "F", "H24", T("EURUSD", "fx"), 30m, 12 * H);
        var offEval = off.ApplyClassPooling(admit, "fx", "EURUSD", "F", "H24", 13 * H);
        var offRej = off.RejectV6Headroom(D(true, 300m, 216m, 70m, 10m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H);
        check(!off.V6Q && !off.V6P && !off.V6Tel && off._v6Pool is null && offEval.Equals(admit) && !offRej && off._v6MinLotWcl.Count == 0 &&
              !off.Telemetry(end, none, canonical).ContainsKey("v6") &&
              Fails(() => P("{" + Q + "}"), "INPUT_EXP_AB_V6_REQUIRES_PISTA_B") &&
              Fails(() => P("{" + Pp + "}"), "INPUT_EXP_AB_V6_REQUIRES_PISTA_B") &&
              Fails(() => P("{" + B + ", \"expAbV6HardClassDemotion\": \"true\"}"), "INPUT_EXP_AB_V6_HARD_CLASS_DEMOTION_FLAG_INVALID") &&
              Fails(() => P("{" + B + ", \"expAbV6HeadroomReservation\": 1}"), "INPUT_EXP_AB_V6_HEADROOM_RESERVATION_FLAG_INVALID") &&
              Fails(() => P("{\"expAbC1V6PassiveTelemetry\": \"yes\"}"), "INPUT_EXP_AB_C1_V6_FLAG_INVALID") &&
              Fails(() => P("{" + A + ", " + B + ", " + Q + ", \"expAbV3ClassFamilyHorizonPooling\": true}"), "INPUT_EXP_AB_V6_EXCLUDES_V3_V4_FACTORS") &&
              Fails(() => P("{" + A + ", " + B + ", " + Pp + ", \"expAbC1V3PassiveTelemetry\": true}"), "INPUT_EXP_AB_V6_EXCLUDES_V3_V4_FACTORS") &&
              Fails(() => P("{" + A + ", " + B + ", " + Tl + ", \"expAbV4RejectVolCapClippedEntries\": true}"), "INPUT_EXP_AB_V6_EXCLUDES_V3_V4_FACTORS") &&
              Fails(() => P("{" + A + ", " + B + ", " + Q + ", \"expAbV5RemainderBreakEven\": true}"), "INPUT_EXP_AB_V6_EXCLUDES_V5_FACTOR_R") &&
              IsPreregisteredV6PoolConfig(new CausalUnitEconomicsAdapterConfig()) &&
              !IsPreregisteredV6PoolConfig(new CausalUnitEconomicsAdapterConfig { DemoteZ = 0.5d }),
            "EXPABC1V6_W2E_DEFAULT_OFF_IDENTITY_AND_INVALID_FLAGS_FAIL_CLOSED");

        // 2. Factor Q: hard rejection of a demoted class tuple; other tuples / horizons untouched; symbol rejection kept; the admitted
        //    assessment is returned UNCHANGED (trust multiplier included); telemetry-only arm is decision-neutral (counterfactual only)
        var q = P("{" + A + ", " + B + ", " + Q + "}");
        Neg(q, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", 12);
        var qRej = q.ApplyClassPooling(admit, "fx", "GBPUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var qEnergy = q.ApplyClassPooling(admit, "energy", "SpotBrent", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var qOtherH = q.ApplyClassPooling(admit, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H8", 13 * H);
        var qKeep = q.ApplyClassPooling(symRej, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var qUnm = q.ApplyClassPooling(admit, "unknown", "XYZ", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var tq = P("{" + A + ", " + B + ", " + Tl + "}");
        Neg(tq, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", 12);
        var tqEval = tq.ApplyClassPooling(admit, "fx", "GBPUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var qTel = (Dictionary<string, object?>)((Dictionary<string, object?>)q.Telemetry(end, none, canonical)["v6"]!)["factorQ"]!;
        var tqTel = (Dictionary<string, object?>)((Dictionary<string, object?>)tq.Telemetry(end, none, canonical)["v6"]!)["factorQ"]!;
        check(!qRej.Admitted && qRej.ReasonCode == ReasonV6HardClassDemotion && qEnergy.Equals(admit) && qOtherH.Equals(admit) &&
              qKeep.Equals(symRej) && !qUnm.Admitted && qUnm.ReasonCode == ReasonV6HardClassUnmapped &&
              tqEval.Equals(admit) && (long)tqTel["wouldRejectCounterfactual"]! == 1 && (long)tqTel["rejectApplied"]! == 0 &&
              (long)qTel["rejectApplied"]! == 1 && (long)qTel["unmappedRejectApplied"]! == 1 && (string)qTel["mode"]! == "APPLIED" &&
              ((List<string>)qTel["tuplesEverDemoted"]!).Contains("CLASS:fx|PISTAB_B2_VOLREGIME|H24"),
            $"EXPABC1V6_W2E_FACTOR_Q_HARD_DEMOTION_ONLY_ADDS_REJECTIONS (rej {qRej.ReasonCode}, unmapped {qUnm.ReasonCode})");

        // 2b. Factor Q on the V5U base: a Factor U symbol pools into its SIGNAL-ONLY class (sizing class stays "unknown")
        var qu = P("{" + A + ", " + B + ", " + U + ", " + Q + "}");
        var tu = new Dictionary<string, SymbolTerms>(StringComparer.Ordinal) { ["AUDUSD"] = T("AUDUSD", "unknown") };
        tu["AUDUSD"].Factor = "UNKNOWN_AUDUSD";
        var qu2 = Parse(JsonDocument.Parse("{" + A + ", " + B + ", " + U + ", " + Q + "}").RootElement.Clone());
        qu2.ApplyV5ClassMap(tu);
        Neg(qu2, "unknown", "AUDUSD", "PISTAB_B2_VOLREGIME", 12); // Program passes SymbolTerms.AssetClass ("unknown"); V6 maps it to "fx"
        var quRej = qu2.ApplyClassPooling(admit, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        check(qu.V5U && qu.V6Q && tu["AUDUSD"].AssetClass == "unknown" && qu2.V6ClassOf("AUDUSD", "unknown") == "fx" &&
              !quRej.Admitted && quRej.ReasonCode == ReasonV6HardClassDemotion,
            "EXPABC1V6_W2E_FACTOR_Q_USES_SIGNAL_ONLY_CLASS_ON_V5U_BASE");

        // 3. Factor P: tau* = fx tuple (positive LCB); r* = its min-lot WCL; a non-tau* admission is rejected only when the residual
        //    headroom after it falls below r*; tau* itself is exempt; a control rejection is never touched; no tau* -> no reservation
        var p = P("{" + A + ", " + B + ", " + Pp + "}");
        Pos(p, "fx", "EURUSD", "F", 12);
        Neg(p, "energy", "SpotBrent", "F", 3);
        p.ObserveV6MinLotWcl("EURUSD", "F", "H24", T("EURUSD", "fx"), 30m, 12 * H);
        p.ObserveV6MinLotWcl("USDJPY", "F", "H24", T("USDJPY", "fx"), 34m, 12 * H);
        p.ObserveV6MinLotWcl("SpotBrent", "F", "H24", T("SpotBrent", "energy"), 5m, 12 * H);
        var pKeep = p.RejectV6Headroom(D(true, 300m, 216m, 20m, 10m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H); // residual 54 >= 30
        var pRej = p.RejectV6Headroom(D(true, 300m, 216m, 40m, 20m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H);  // residual 24 < 30
        var pEdge = p.RejectV6Headroom(D(true, 300m, 216m, 34m, 20m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H); // residual 30 == r* -> admitted
        var pFx = p.RejectV6Headroom(D(true, 300m, 216m, 40m, 20m), "GBPUSD", "F", "H24", T("GBPUSD", "fx"), 13 * H);              // tau* exempt
        var pCtl = p.RejectV6Headroom(D(false, 300m, 216m, 40m, 0m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H);   // control rejection stays
        var p0 = P("{" + A + ", " + B + ", " + Pp + "}");
        var pNoStar = p0.RejectV6Headroom(D(true, 300m, 216m, 80m, 3m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H);
        var pc = P("{" + A + ", " + B + ", " + Tl + "}");
        Pos(pc, "fx", "EURUSD", "F", 12);
        pc.ObserveV6MinLotWcl("EURUSD", "F", "H24", T("EURUSD", "fx"), 30m, 12 * H);
        var pcRej = pc.RejectV6Headroom(D(true, 300m, 216m, 40m, 20m), "SpotBrent", "F", "H24", T("SpotBrent", "energy"), 13 * H);
        var pTel = (Dictionary<string, object?>)((Dictionary<string, object?>)p.Telemetry(end, none, canonical)["v6"]!)["factorP"]!;
        var pcTel = (Dictionary<string, object?>)((Dictionary<string, object?>)pc.Telemetry(end, none, canonical)["v6"]!)["factorP"]!;
        check(!pKeep && pRej && !pEdge && !pFx && !pCtl && !pNoStar && !pcRej &&
              (string?)pTel["priorityTupleAtEnd"] == "CLASS:fx|F|H24" && (long)pTel["rejectApplied"]! == 1 && (long)pTel["exemptPriorityTuple"]! == 1 &&
              (long)pTel["controlRejectedUntouched"]! == 1 && (long)pcTel["wouldRejectCounterfactual"]! == 1 && (long)pcTel["rejectApplied"]! == 0,
            $"EXPABC1V6_W2E_FACTOR_P_HEADROOM_RESERVATION_REJECTS_NON_FX_NOT_FX (keep {pKeep}, rej {pRej}, edge {pEdge}, fx {pFx}, ctl {pCtl})");

        // 4. zero-relaxation witness catches a mutant (V6 admits what the control rejected / changes an admitted assessment)
        var w = P("{" + A + ", " + B + ", " + Q + ", " + Pp + "}");
        var mutQ = Fails(() => w.V6WitnessAssessment(symRej, admit), V6RelaxationDetected);
        var mutTrust = Fails(() => w.V6WitnessAssessment(admit, admit with { TrustMultiplier = 0.5d }), V6RelaxationDetected);
        var mutP = Fails(() => w.V6WitnessHeadroom(false, true), V6RelaxationDetected);
        var okQ = !Fails(() => w.V6WitnessAssessment(admit, admit), V6RelaxationDetected) && !Fails(() => w.V6WitnessAssessment(admit, symRej), V6RelaxationDetected);
        var okP = !Fails(() => w.V6WitnessHeadroom(true, false), V6RelaxationDetected) && !Fails(() => w.V6WitnessHeadroom(false, false), V6RelaxationDetected);
        var telFails = Fails(() => w.Telemetry(end, none, canonical), V6RelaxationDetected);
        var relaxedProt = canonical with { SoftDemotedRelaxed = true };
        var protFails = Fails(() => P("{" + A + ", " + B + ", " + Q + "}").Telemetry(end, none, relaxedProt), V6RelaxationDetected);
        check(mutQ && mutTrust && mutP && okQ && okP && w._v6WitnessViolations == 3 && telFails && protFails,
            "EXPABC1V6_W2E_ZERO_RELAXATION_WITNESS_CATCHES_MUTANTS");

        // 5. Factor U sizing layer on the V6 base: ALL 9 symbols identical to the unknown-class control (sizingLayerRelaxed = false)
        var s9 = Parse(JsonDocument.Parse("{" + A + ", " + B + ", " + U + ", " + Q + ", " + Pp + "}").RootElement.Clone());
        var t9 = V5ClassMap.ToDictionary(x => x.Symbol, x => new SymbolTerms { Symbol = x.Symbol, AssetClass = "unknown", Factor = "UNKNOWN_" + x.Symbol, Contract = Contract(1000m, 1000m) }, StringComparer.Ordinal);
        s9.ApplyV5ClassMap(t9);
        var v6s9 = (Dictionary<string, object?>)s9.Telemetry(end, none, canonical)["v6"]!;
        var rows9 = (List<Dictionary<string, object?>>)v6s9["sizingInvariants"]!;
        check(rows9.Count == 9 && (bool)v6s9["sizingLayerRelaxed"]! == false && (long)v6s9["v6ZeroRelaxationViolations"]! == 0 &&
              rows9.All(r => (decimal)r["gapFloor"]! == 0.030m && (decimal)r["gapFloorWave2Eval"]! == 0.030m && (bool)r["expC1AlwaysFloor"]! &&
                             Equals(r["spreadCapClass"], r["spreadCapClassControl"]) && (bool)r["identicalToControl"]!) &&
              t9.Values.All(x => x.AssetClass == "unknown"),
            "EXPABC1V6_W2E_SIZING_LAYER_NOT_RELAXED_ALL_9");
    }
}
