using System.Text.Json;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-AB+C1 V4 (2x2 on top of V2; OPT-IN, default OFF; scope DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false).
/// Preregistered in team/quant-51841546755-v3-postmortem.md section 5 (sha256 ca86b2f8...6f86), approved by DIRECTOR (ask-ymo44q).
///  - Factor P "expAbV4AdapterPersistPostCooldown" (requires Track B and V3 Factor A): the per-symbol XIX-A adapter AND the V3A
///    class x family x horizon pool admit the post-cooldown probe WITHOUT resetting their EWMA evidence (Core
///    CausalUnitEconomicsAdapter.EnablePersistentEvidenceProbe); the unchanged demote test (MinObs 10, DemoteZ 1, lambda 39/40,
///    cooldown 48 H1) re-demotes at the next accepted observation while upper &lt; 0. Strictly more restrictive. No new parameter.
///  - Factor G "expAbV4RejectVolCapClippedEntries" (requires Track B): a Track B candidate (B1 or B2) whose requested stop
///    1.35 * sigma1h * sqrt(H) exceeds the existing MaxStopFraction 2.5% (upper clamp binds) is REJECTED
///    (REJECT_STOP_GEOMETRY_CLAMPED) at the XIX-A admission point instead of being clamped to 250 bps. Candidates whose stop is
///    &lt;= 2.5% are unchanged. Only existing literals; the rejected candidate keeps its shadow episode (same adapter learning).
///  - "expAbC1V4PassiveTelemetry": decision-neutral observers (implies the V3 passive telemetry): per-symbol adapter state
///    (month-end snapshots + counters), the G rejected / would-be-rejected candidates and their matured shadow episodes,
///    b2CandidatesTotal at the gate, executed legs by clamp bucket. Never read by any decision path.
/// V4 never enables V3 Factor B: B2 stays strictly at H24 (fail-closed). When every V4 key is absent or false every V4 method
/// is an exact identity (no state, no telemetry key). Economic verdict: UNDEMONSTRATED.
/// </summary>
internal sealed partial class ExpAbFlags
{
    internal const string ConfigV4Persist = "expAbV4AdapterPersistPostCooldown";
    internal const string ConfigV4VolCapGate = "expAbV4RejectVolCapClippedEntries";
    internal const string ConfigV4Telemetry = "expAbC1V4PassiveTelemetry";
    internal const string ReasonStopGeometryClamped = "REJECT_STOP_GEOMETRY_CLAMPED";
    internal const string V4Preregistration = "team/quant-51841546755-v3-postmortem.md sha256 ca86b2f8e4db86c22c26572f339851f7f2e7c5bbf4752fb33f4dbd8c55266f86 section 5; DIRECTOR ask-ymo44q";

    internal bool V4P { get; }
    internal bool V4G { get; }
    internal bool V4Tel { get; }
    private bool V4Any => V4P || V4G || V4Tel;

    private CausalUnitEconomicsAdapter? _v4SymbolAdapter;
    private long _v4GeomStepMs = long.MinValue;
    private readonly HashSet<(string Symbol, string Family, int Horizon, int Dir)> _v4ClampedNow = new();
    private long _v4EngineEmitted, _v4EngineUpperClamped, _v4GateCandidates, _v4GateB1Candidates, _v4GateB2Candidates;
    private long _v4ClampedAtGate, _v4ClampedB2AtGate, _v4RejectsApplied, _v4B2RejectsApplied;
    // per "symbol|class|family|H" -> [clampedAtGate, rejectsApplied, shadowMatured, shadowSumNetBps, shadowPositives, shadowWeight, shadowWeightedSumNetBps]
    private readonly SortedDictionary<string, double[]> _v4GRows = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Symbol, int Dir, int Horizon, long Step, string Family), string> _v4GShadowKeys = new();
    private long _v4GShadowRegistered;
    private readonly List<(string Symbol, int Horizon, int Dir, long DecisionMs)> _v4PassedClamped = new();
    // per symbol tuple "symbol|family|tf" -> [evaluations, softDemotedRejects, cooldownProbeAdmits, persistentProbeAdmits, minTrustRejects]
    private readonly SortedDictionary<string, long[]> _v4SymDecisions = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _v4SymClass = new(StringComparer.Ordinal);
    private readonly List<Dictionary<string, object?>> _v4Snapshots = new();
    private string? _v4SnapMonth;

    private static (bool P, bool G, bool Tel) ReadV4(JsonElement cfg, bool pistaB, bool v3a, bool v3b)
    {
        var p = ReadBool(cfg, ConfigV4Persist, "INPUT_EXP_AB_V4_PERSIST_FLAG_INVALID");
        var g = ReadBool(cfg, ConfigV4VolCapGate, "INPUT_EXP_AB_V4_VOL_CAP_GATE_FLAG_INVALID");
        var tel = ReadBool(cfg, ConfigV4Telemetry, "INPUT_EXP_AB_C1_V4_FLAG_INVALID");
        // fail-closed: V4 factors are defined only on top of Track B (V2 base); P = V3 Factor A + persistence (one coherent
        // intervention); V4 keeps B2 strictly at H24 (no H8/H12)
        if ((p || g) && !pistaB) throw new Wave2Failure("INPUT_EXP_AB_V4_REQUIRES_PISTA_B");
        if (p && !v3a) throw new Wave2Failure("INPUT_EXP_AB_V4_PERSIST_REQUIRES_CLASS_POOLING");
        if ((p || g || tel) && v3b) throw new Wave2Failure("INPUT_EXP_AB_V4_EXCLUDES_B2_MULTI_HORIZON");
        return (p, g, tel);
    }

    /// <summary>
    /// Called once right after the per-symbol Wave2Eval adapter is created. Identity (no state) when every V4 key is off.
    /// Factor P ON: enables the Core persistent-evidence probe on that fresh adapter (fail-closed if already observed).
    /// </summary>
    internal void AttachSymbolAdapter(CausalUnitEconomicsAdapter adapter)
    {
        if (!V4Any) return;
        if (V4P) adapter.EnablePersistentEvidenceProbe();
        _v4SymbolAdapter = adapter;
    }

    /// <summary>Stop geometry of the Track B candidates emitted at closeTime (observer; the gate reads it at the same step).</summary>
    private void ObserveV4Geometry(long closeTime, CausalPistaBSignalSet set)
    {
        if (!V4Any) return;
        if (V4Tel) V4SnapshotIfMonthChanged(closeTime);
        _v4GeomStepMs = closeTime;
        _v4ClampedNow.Clear();
        foreach (var g in set.StopGeometry ?? Array.Empty<CausalPistaBStopGeometry>())
        {
            _v4EngineEmitted++;
            if (!g.UpperClamped) continue;
            _v4EngineUpperClamped++;
            _v4ClampedNow.Add((g.Symbol, g.FamilyId, g.HorizonHours, g.Direction));
        }
    }

    /// <summary>
    /// Factor G at the XIX-A admission point (after the per-symbol adapter and the V3 class OR rule). Returns true (reject) only
    /// when Factor G is ON and the Track B candidate's requested stop exceeds MaxStopFraction. With only the V4 telemetry on it
    /// records the would-be rejection (counterfactual) and returns false. Identity (false, no state) when V4 is off.
    /// </summary>
    internal bool RejectStopGeometry(string symbol, string familyId, int horizon, int direction, string? assetClass, long closeTime, long h1Step)
    {
        if (!V4Any) return false;
        var b1 = familyId == CausalPistaBSignalEngine.FamilyB1;
        var b2 = familyId == CausalPistaBSignalEngine.FamilyB2;
        if (!b1 && !b2) return false;
        _v4GateCandidates++;
        if (b1) _v4GateB1Candidates++; else _v4GateB2Candidates++;
        if (_v4GeomStepMs != closeTime || !_v4ClampedNow.Contains((symbol, familyId, horizon, direction))) return false;
        _v4ClampedAtGate++;
        if (b2) _v4ClampedB2AtGate++;
        var cls = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        var label = string.Join("|", symbol, cls.Length == 0 ? "UNMAPPED" : cls, familyId, "H" + horizon.ToString(Inv));
        if (!_v4GRows.TryGetValue(label, out var row)) _v4GRows[label] = row = new double[7];
        row[0]++;
        if (_v4GShadowKeys.TryAdd((symbol, direction, horizon, h1Step, familyId), label)) _v4GShadowRegistered++;
        if (!V4G)
        {
            _v4PassedClamped.Add((symbol, horizon, direction, closeTime));
            return false;
        }
        row[1]++;
        _v4RejectsApplied++;
        if (b2) _v4B2RejectsApplied++;
        return true;
    }

    /// <summary>Matured shadow episode of a G-rejected (or would-be-rejected) candidate (observer only; same shadow replay).</summary>
    internal void ObserveV4ShadowMatured(ShadowMaturedOutcome mo)
    {
        if (!V4Any || _v4GShadowKeys.Count == 0) return;
        var k = (mo.Symbol, mo.Direction, mo.HorizonBars, mo.CreatedBarIndex, mo.FamilyId);
        if (!_v4GShadowKeys.Remove(k, out var label)) return;
        var row = _v4GRows[label];
        var w = 1.0d / Math.Max(1, mo.HorizonBars); // same Newey-West overlap weight as the XIX-A adapter
        row[2]++;
        row[3] += mo.NetShadowBps;
        if (mo.NetShadowBps > 0d) row[4]++;
        row[5] += w;
        row[6] += w * mo.NetShadowBps;
    }

    /// <summary>Per-symbol adapter decision at admission (observer only, called from the V3 OR hook before any class logic).</summary>
    private void ObserveV4AdapterDecision(TupleEconomicsAssessment symbolEval, string? assetClass, string symbol, string familyId, string timeframe)
    {
        var label = string.Join("|", symbol, familyId, timeframe);
        if (!_v4SymDecisions.TryGetValue(label, out var r)) _v4SymDecisions[label] = r = new long[5];
        _v4SymClass[label] = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        r[0]++;
        if (symbolEval.ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED") r[1]++;
        else if (symbolEval.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE") r[2]++;
        else if (symbolEval.ReasonCode == CausalUnitEconomicsAdapter.ReasonCooldownProbePersistent) r[3]++;
        else if (symbolEval.ReasonCode == "REJECT_RECOVERY_MIN_TRUST") r[4]++;
    }

    private void V4SnapshotIfMonthChanged(long decisionMs)
    {
        var m = Month(decisionMs);
        if (_v4SnapMonth is not null && string.CompareOrdinal(m, _v4SnapMonth) > 0) _v4Snapshots.AddRange(V4Snapshot(_v4SnapMonth));
        if (_v4SnapMonth is null || string.CompareOrdinal(m, _v4SnapMonth) > 0) _v4SnapMonth = m;
    }

    private static Dictionary<string, object?> V4TupleRow(UnitEconomicsTupleSnapshot s) => new()
    {
        ["symbol"] = s.Symbol, ["familyId"] = s.FamilyId, ["horizon"] = s.Timeframe, ["obsCount"] = s.EffectiveObservations,
        ["ewmaMeanNetBps"] = s.EwmaMeanNetBps, ["ewmaStdErrBps"] = s.StdErrBps, ["demoted"] = s.IsDemoted,
        ["demotionCount"] = s.DemotionCount, ["cooldownExpiryCount"] = s.CooldownExpiryCount,
        ["readmitMeanRecoveredCount"] = s.ReadmitMeanRecoveredCount, ["zOkButBelowMinObs"] = s.ZOkBelowMinObsCount,
    };

    /// <summary>Read-only month-end snapshot of every per-symbol and class tuple (no decision time, no side effect).</summary>
    private List<Dictionary<string, object?>> V4Snapshot(string month)
    {
        var outp = new List<Dictionary<string, object?>>();
        foreach (var s in _v4SymbolAdapter?.SnapshotTuples() ?? Array.Empty<UnitEconomicsTupleSnapshot>())
        {
            var r = V4TupleRow(s);
            r["month"] = month; r["scope"] = "SYMBOL";
            outp.Add(r);
        }
        foreach (var s in _classPool?.SnapshotTuples() ?? Array.Empty<UnitEconomicsTupleSnapshot>())
        {
            var r = V4TupleRow(s);
            r["month"] = month; r["scope"] = "CLASS";
            outp.Add(r);
        }
        return outp;
    }

    private void AddV4Telemetry(Dictionary<string, object?> t, IReadOnlyList<ClosedCycle> closed)
    {
        var pb = _bEngine?.Config;
        t["v4"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v4.flags.v1",
            ["preregistration"] = V4Preregistration,
            ["factorP_adapterPersistPostCooldown"] = V4P,
            ["factorG_rejectVolCapClippedEntries"] = V4G,
            ["passiveTelemetry"] = V4Tel,
            ["factorA_classFamilyHorizonPooling"] = V3A,
            ["decisionChanging"] = V4P || V4G,
            ["scope"] = Scope,
            ["replayCloudParityClaimed"] = false,
            ["symbolAdapterAttached"] = _v4SymbolAdapter is not null,
            ["symbolAdapterPersistEvidenceAfterCooldown"] = _v4SymbolAdapter?.PersistEvidenceAfterCooldown,
            ["classPoolPersistEvidenceAfterCooldown"] = _classPool?.PersistEvidenceAfterCooldown,
            ["symbolAdapterConfigEqualsCoreDefault"] = _v4SymbolAdapter is null ? null : _v4SymbolAdapter.Config == new CausalUnitEconomicsAdapterConfig(),
            ["classPoolAdapterConfigEqualsCoreDefault"] = _classPool is null ? null : _classPool.Config == new CausalUnitEconomicsAdapterConfig(),
            ["b2EmissionHorizonsHours"] = pb?.B2EmissionHorizonsHours().ToList(),
            ["pistaBLiteralsVerified"] = pb is null ? null : CausalPistaBConfig.IsPreregistered(pb),
            ["stopSigmaMultiple"] = pb?.StopSigmaMultiple,
            ["maxStopFraction"] = pb?.MaxStopFraction,
            ["volCapRejectsApplied"] = _v4RejectsApplied,
            ["ruleP"] = "cooldown expiry admits the probe without resetting Weight/SumNet/SumNetSq/SumGross/SumCost on the per-symbol adapter AND the V3A class pool; unchanged demote test (MinObs 10, DemoteZ 1.0, lambda 39/40, readmit 0, cooldown 48 H1) re-demotes at the next accepted observation; NO NEW PARAMETER; NO SYMBOL LIST",
            ["ruleG"] = "reject a Track B (B1/B2) candidate when StopSigmaMultiple*sigma1h*sqrt(H) > MaxStopFraction (upper clamp binds) at the XIX-A admission point; stop <= MaxStopFraction unchanged; existing literals only; shadow episode kept",
            ["economicVerdict"] = "UNDEMONSTRATED",
        };
        if (!V4Tel) return;

        // 1. per-symbol adapter state (final + month-end snapshots) and decision counters; class pool state with counters
        var final = new List<Dictionary<string, object?>>();
        foreach (var s in _v4SymbolAdapter?.SnapshotTuples() ?? Array.Empty<UnitEconomicsTupleSnapshot>())
        {
            var r = V4TupleRow(s);
            var label = string.Join("|", s.Symbol, s.FamilyId, s.Timeframe);
            var d = _v4SymDecisions.TryGetValue(label, out var dd) ? dd : new long[5];
            r["assetClass"] = _v4SymClass.TryGetValue(label, out var c) ? c : null;
            r["admissionEvaluations"] = d[0]; r["softDemotedRejectsApplied"] = d[1]; r["cooldownProbeAdmits"] = d[2];
            r["persistentCooldownProbeAdmits"] = d[3]; r["minTrustRejects"] = d[4];
            final.Add(r);
        }
        // tuples evaluated at admission but never observed (warm-up neutral): decision counters only
        foreach (var kv in _v4SymDecisions)
            if (!final.Any(x => string.Join("|", (string)x["symbol"]!, (string)x["familyId"]!, (string)x["horizon"]!) == kv.Key))
            {
                var p = kv.Key.Split('|');
                final.Add(new Dictionary<string, object?> { ["symbol"] = p[0], ["familyId"] = p[1], ["horizon"] = p[2], ["obsCount"] = 0d,
                    ["assetClass"] = _v4SymClass[kv.Key], ["admissionEvaluations"] = kv.Value[0], ["softDemotedRejectsApplied"] = kv.Value[1],
                    ["cooldownProbeAdmits"] = kv.Value[2], ["persistentCooldownProbeAdmits"] = kv.Value[3], ["minTrustRejects"] = kv.Value[4] });
            }
        var classFinal = new List<Dictionary<string, object?>>();
        foreach (var s in _classPool?.SnapshotTuples() ?? Array.Empty<UnitEconomicsTupleSnapshot>())
        {
            var r = V4TupleRow(s);
            var label = CausalClassPooledAdapterDemotion.TupleLabel(s.Symbol, s.FamilyId, s.Timeframe);
            var cnt = _v3ClassCounters.TryGetValue(label, out var cc) ? cc : new SortedDictionary<string, long>(StringComparer.Ordinal);
            r["tuple"] = label;
            r["classRejectsApplied"] = cnt.GetValueOrDefault("classRejectApplied");
            r["classWouldRejectCounterfactual"] = cnt.GetValueOrDefault("classWouldRejectCounterfactual");
            classFinal.Add(r);
        }
        var fxSym = final.Where(x => (string?)x["assetClass"] == "fx").ToList();
        var fxCls = classFinal.Where(x => ((string)x["tuple"]!).StartsWith("CLASS:fx|", StringComparison.Ordinal)).ToList();
        t["symbolAdapterState"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v4.symbol-adapter-state.v1", ["decisionNeutral"] = true,
            ["persistEvidenceAfterCooldown"] = _v4SymbolAdapter?.PersistEvidenceAfterCooldown,
            ["definition"] = "per (Symbol, FamilyId, Horizon) XIX-A tuple: obsCount = EWMA effective weight W, ewmaMeanNetBps, ewmaStdErrBps, demoted, demotionCount, cooldownExpiryCount, readmitMeanRecoveredCount, zOkButBelowMinObs (z-test would demote while W < MinObs), plus admission counters (softDemotedRejectsApplied = per-symbol REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED, cooldownProbeAdmits, persistentCooldownProbeAdmits, minTrustRejects); read-only snapshots, no cooldown side effect",
            ["final"] = final,
            ["classFinal"] = classFinal,
            ["monthEndSnapshots"] = _v4Snapshots.Concat(_v4SnapMonth is null ? new List<Dictionary<string, object?>>() : V4Snapshot(_v4SnapMonth)).ToList(),
            ["fxDegradation"] = new Dictionary<string, object?>
            {
                ["fxSymbolTuplesEverDemoted"] = fxSym.Where(x => x.TryGetValue("demotionCount", out var v) && v is long n && n > 0).Select(x => string.Join("|", x["symbol"], x["familyId"], x["horizon"])).ToList(),
                ["fxSymbolSoftDemotedRejectsApplied"] = fxSym.Sum(x => (long)x["softDemotedRejectsApplied"]!),
                ["fxClassTuplesEverDemoted"] = fxCls.Where(x => (long)x["demotionCount"]! > 0).Select(x => (string)x["tuple"]!).ToList(),
                ["fxClassRejectsApplied"] = fxCls.Sum(x => (long)x["classRejectsApplied"]!),
            },
        };

        // 2. Factor G candidates (applied or counterfactual) and their matured shadow episodes
        var rows = new List<Dictionary<string, object?>>();
        double sm = 0d, ss = 0d, sp = 0d, sw = 0d, sws = 0d, sc = 0d;
        foreach (var kv in _v4GRows)
        {
            var p = kv.Key.Split('|');
            var r = kv.Value;
            sc += r[0]; sm += r[2]; ss += r[3]; sp += r[4]; sw += r[5]; sws += r[6];
            rows.Add(new Dictionary<string, object?>
            {
                ["symbol"] = p[0], ["assetClass"] = p[1], ["family"] = p[2], ["horizon"] = p[3], ["clampedAtGate"] = (long)r[0],
                ["rejectsApplied"] = (long)r[1], ["shadowEpisodes"] = (long)r[2], ["shadowSumNetBps"] = r[3],
                ["shadowMeanNetBps"] = r[2] > 0 ? r[3] / r[2] : null, ["shadowPositives"] = (long)r[4],
                ["shadowEffectiveObservations"] = r[5], ["shadowWeightedMeanNetBps"] = r[5] > 0 ? r[6] / r[5] : null,
            });
        }
        // executed legs by clamp bucket (G OFF arms only: clamped candidates that passed the gate), matched on symbol, horizon,
        // direction and the first entry in (decision, decision + 1h]
        var bucket = new SortedDictionary<string, double[]>(StringComparer.Ordinal); // [legs, netEur, grossEur]
        var clampedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in closed.GroupBy(c => c.Id, StringComparer.Ordinal))
        {
            var f = g.First();
            if (_v4PassedClamped.Any(x => x.Symbol == f.Symbol && x.Horizon == f.Horizon && x.Dir == f.Direction && f.EntryMs > x.DecisionMs && f.EntryMs <= x.DecisionMs + 3_600_000L))
                clampedIds.Add(g.Key);
        }
        foreach (var c in closed)
        {
            var fam = ResolveClosedFamily(c, _familyById); // ED60: family authority = ClosedCycle.FamilyId (fail-closed)
            if (fam != CausalPistaBSignalEngine.FamilyB1 && fam != CausalPistaBSignalEngine.FamilyB2) continue;
            var k = (clampedIds.Contains(c.Id) ? "CLAMPED" : "UNCLAMPED") + "|" + fam;
            if (!bucket.TryGetValue(k, out var b)) bucket[k] = b = new double[3];
            b[0]++; b[1] += (double)c.NetEur; b[2] += (double)c.GrossMidEur;
        }
        t["volCapRejectedTelemetry"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v4.vol-cap-rejected.v1", ["decisionNeutral"] = true,
            ["mode"] = V4G ? "APPLIED" : "COUNTERFACTUAL",
            ["definition"] = "Track B candidates reaching the XIX-A admission point whose requested stop StopSigmaMultiple*sigma1h*sqrt(H) > MaxStopFraction; shadow = the matured ShadowCounterfactualReplay episode created for the same candidate (symbol, direction, horizon, H1 step, family); shadowEffectiveObservations = sum 1/H (same Newey-West weight as the adapter)",
            ["engineEmitted"] = _v4EngineEmitted, ["engineUpperClamped"] = _v4EngineUpperClamped,
            ["gateCandidatesTotal"] = _v4GateCandidates, ["b1CandidatesTotal"] = _v4GateB1Candidates, ["b2CandidatesTotal"] = _v4GateB2Candidates,
            ["clampedAtGate"] = _v4ClampedAtGate, ["clampedB2AtGate"] = _v4ClampedB2AtGate,
            ["rejectsApplied"] = _v4RejectsApplied, ["b2RejectsApplied"] = _v4B2RejectsApplied,
            ["b2BlockRateAtGate"] = _v4GateB2Candidates > 0 ? (double)_v4ClampedB2AtGate / _v4GateB2Candidates : null,
            ["shadowRegistered"] = _v4GShadowRegistered, ["shadowEpisodes"] = (long)sm, ["shadowUnmaturedOrNotEnqueued"] = _v4GShadowRegistered - (long)sm,
            ["shadowSumNetBps"] = ss, ["shadowMeanNetBps"] = sm > 0 ? ss / sm : null, ["shadowPositives"] = (long)sp,
            ["shadowEffectiveObservations"] = sw, ["shadowWeightedMeanNetBps"] = sw > 0 ? sws / sw : null,
            ["rows"] = rows,
            ["executedLegsByClampBucket"] = bucket.Select(kv => new Dictionary<string, object?> { ["bucket"] = kv.Key.Split('|')[0], ["family"] = kv.Key.Split('|')[1],
                ["legs"] = (long)kv.Value[0], ["netEur_NET"] = kv.Value[1], ["grossMidEur_BRUT"] = kv.Value[2] }).ToList(),
            ["executedClampMatchRule"] = "position first entry in (decision, decision + 1h] with the same symbol, horizon and direction as a clamped candidate that passed the gate",
        };
    }

    private static void SelfTestV4(Action<bool, string> check, ExpAbProtectionState canonical, long end)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        const string B = "\"expAbPistaBSignalEngine\": true";
        const string A = "\"expAbV3ClassFamilyHorizonPooling\": true";
        const string Pp = "\"expAbV4AdapterPersistPostCooldown\": true";
        const string G = "\"expAbV4RejectVolCapClippedEntries\": true";
        const string Tl = "\"expAbC1V4PassiveTelemetry\": true";
        const long H = 3_600_000L;
        const string B2 = CausalPistaBSignalEngine.FamilyB2;

        // 1. default OFF identity + invalid / unsupported combinations fail closed
        var off = P("{" + B + "}");
        var offAdapter = new CausalUnitEconomicsAdapter();
        off.AttachSymbolAdapter(offAdapter);
        off.ObserveV4Geometry(H, new CausalPistaBSignalSet(H, Array.Empty<CausalRlsSignalCandidate>(), 0, 1, 0, 0, 0, 0, 1,
            new[] { new CausalPistaBStopGeometry("X", B2, 24, 1, 0.04d, 0.025d, true) }));
        var offRej = off.RejectStopGeometry("X", B2, 24, 1, "fx", H, 1);
        var offTel = off.Telemetry(end, new List<ClosedCycle>(), canonical);
        check(!off.V4P && !off.V4G && !off.V4Tel && !offRej && !offAdapter.PersistEvidenceAfterCooldown && off._v4SymbolAdapter is null &&
              off._v4ClampedNow.Count == 0 && off._v4GateCandidates == 0 && !offTel.ContainsKey("v4") && !offTel.ContainsKey("symbolAdapterState") &&
              !offTel.ContainsKey("volCapRejectedTelemetry") &&
              Fails(() => P("{" + A.Replace("V3ClassFamilyHorizonPooling", "V4AdapterPersistPostCooldown") + "}"), "INPUT_EXP_AB_V4_REQUIRES_PISTA_B") &&
              Fails(() => P("{" + G + "}"), "INPUT_EXP_AB_V4_REQUIRES_PISTA_B") &&
              Fails(() => P("{" + B + ", " + Pp + "}"), "INPUT_EXP_AB_V4_PERSIST_REQUIRES_CLASS_POOLING") &&
              Fails(() => P("{" + B + ", " + G + ", \"expAbV3B2MultiHorizon\": true}"), "INPUT_EXP_AB_V4_EXCLUDES_B2_MULTI_HORIZON") &&
              Fails(() => P("{" + B + ", " + Tl + ", \"expAbV3B2MultiHorizon\": true}"), "INPUT_EXP_AB_V4_EXCLUDES_B2_MULTI_HORIZON") &&
              Fails(() => P("{" + B + ", " + A + ", \"expAbV4AdapterPersistPostCooldown\": \"true\"}"), "INPUT_EXP_AB_V4_PERSIST_FLAG_INVALID") &&
              Fails(() => P("{" + B + ", \"expAbV4RejectVolCapClippedEntries\": 1}"), "INPUT_EXP_AB_V4_VOL_CAP_GATE_FLAG_INVALID") &&
              Fails(() => P("{\"expAbC1V4PassiveTelemetry\": \"yes\"}"), "INPUT_EXP_AB_C1_V4_FLAG_INVALID"),
            "EXPABC1V4_W2E_DEFAULT_OFF_IDENTITY_AND_INVALID_FLAGS_FAIL_CLOSED");

        // 2. Factor P wiring: P (with V3 Factor A) enables the persistent probe on BOTH the per-symbol adapter and the class pool;
        //    A alone / V4 telemetry alone keep the Val 12 reset (V3 identity); configuration record unchanged (Core default)
        var pOn = P("{" + B + ", " + A + ", " + Pp + "}");
        var pAd = new CausalUnitEconomicsAdapter();
        pOn.AttachSymbolAdapter(pAd);
        var aOnly = P("{" + B + ", " + A + ", " + Tl + "}");
        var aAd = new CausalUnitEconomicsAdapter();
        aOnly.AttachSymbolAdapter(aAd);
        var used = new CausalUnitEconomicsAdapter();
        used.ObserveEpisode(new UnitEconomicsObservation("S", "F", "H24", 1d, 1d, 0d, H, false), H);
        var lateAttach = false;
        try { P("{" + B + ", " + A + ", " + Pp + "}").AttachSymbolAdapter(used); } catch (InvalidOperationException) { lateAttach = true; }
        check(pOn.V4P && pAd.PersistEvidenceAfterCooldown && pOn._classPool!.PersistEvidenceAfterCooldown && pAd.Config == new CausalUnitEconomicsAdapterConfig() &&
              pOn._classPool.Config == new CausalUnitEconomicsAdapterConfig() && !aAd.PersistEvidenceAfterCooldown && !aOnly._classPool!.PersistEvidenceAfterCooldown &&
              aOnly.V3Tel && aOnly.V1V2 && lateAttach,
            "EXPABC1V4_W2E_FACTOR_P_PERSISTENCE_ON_SYMBOL_ADAPTER_AND_CLASS_POOL_ONLY_WHEN_ON");

        // 3. Factor P end-to-end through the hooks: 14 negative fx observations demote the symbol tuple; at cooldown expiry the
        //    persistent probe keeps W / mean, one more negative observation re-demotes immediately; without P the probe resets
        //    to neutral zero and stays admitted (W 1 < MinObs 10).
        (string Probe, double W, bool AdmittedAfter) Probe(string json)
        {
            var fl = P(json);
            var ad = new CausalUnitEconomicsAdapter();
            fl.AttachSymbolAdapter(ad);
            for (var i = 1; i <= 14; i++)
            {
                var o = new UnitEconomicsObservation("EURUSD", B2, "H24", -10d, -8d, 2d, i * H, true);
                ad.ObserveEpisode(o, i * H);
                fl.ObserveClassEpisode("fx", o, i * H);
            }
            var probe = fl.ApplyClassPooling(ad.EvaluateTuple("EURUSD", B2, "H24", 0d, 70 * H), "fx", "EURUSD", B2, "H24", 70 * H);
            var o2 = new UnitEconomicsObservation("EURUSD", B2, "H24", -10d, -8d, 2d, 71 * H, true);
            ad.ObserveEpisode(o2, 71 * H);
            fl.ObserveClassEpisode("fx", o2, 71 * H);
            var after = fl.ApplyClassPooling(ad.EvaluateTuple("EURUSD", B2, "H24", 0d, 72 * H), "fx", "EURUSD", B2, "H24", 72 * H);
            return (probe.ReasonCode, probe.EffectiveObservations, after.Admitted);
        }
        var withP = Probe("{" + B + ", " + A + ", " + Pp + ", " + Tl + "}");
        var withoutP = Probe("{" + B + ", " + A + ", " + Tl + "}");
        check(withP.Probe == CausalUnitEconomicsAdapter.ReasonCooldownProbePersistent && withP.W > 10d && !withP.AdmittedAfter &&
              withoutP.Probe == "ADMIT_ADAPTER_COOLDOWN_PROBE" && withoutP.W == 0d && withoutP.AdmittedAfter,
            $"EXPABC1V4_W2E_FACTOR_P_PROBE_WITHOUT_AMNESIA_REDEMOTES_IMMEDIATELY (P {withP.Probe} W {withP.W:R} after {withP.AdmittedAfter}; no-P {withoutP.Probe} after {withoutP.AdmittedAfter})");

        // 4. Factor G discriminant: requested stop > 2.5% (upper clamp binds) -> rejected ONLY when G is on (counterfactual with
        //    the V4 telemetry alone); requested <= 2.5% passes unchanged; non Track B family untouched
        ExpAbFlags Geo(string json, long t)
        {
            var fl = P(json);
            fl.ObserveV4Geometry(t, new CausalPistaBSignalSet(t, Array.Empty<CausalRlsSignalCandidate>(), 0, 2, 0, 0, 0, 0, 2, new[]
            {
                new CausalPistaBStopGeometry("AMD.US", B2, 24, 1, 0.0312d, 0.025d, true),
                new CausalPistaBStopGeometry("EURUSD", B2, 24, -1, 0.0081d, 0.0081d, false),
                new CausalPistaBStopGeometry("CAP", B2, 24, 1, 0.025d, 0.025d, false),
            }));
            return fl;
        }
        var gOn = Geo("{" + B + ", " + G + ", " + Tl + "}", 10 * H);
        var gCf = Geo("{" + B + ", " + Tl + "}", 10 * H);
        var rOn = gOn.RejectStopGeometry("AMD.US", B2, 24, 1, "equity", 10 * H, 10);
        var rCf = gCf.RejectStopGeometry("AMD.US", B2, 24, 1, "equity", 10 * H, 10);
        var passOn = gOn.RejectStopGeometry("EURUSD", B2, 24, -1, "fx", 10 * H, 10);
        var capOn = gOn.RejectStopGeometry("CAP", B2, 24, 1, "fx", 10 * H, 10);
        var otherFam = gOn.RejectStopGeometry("AMD.US", "MH-TSR", 24, 1, "equity", 10 * H, 10);
        var otherDir = gOn.RejectStopGeometry("AMD.US", B2, 24, -1, "equity", 10 * H, 10);
        var tg = gOn.Telemetry(end, new List<ClosedCycle>(), canonical);
        var vg = (Dictionary<string, object?>)tg["volCapRejectedTelemetry"]!;
        check(rOn && !rCf && !passOn && !capOn && !otherFam && !otherDir && gOn._v4RejectsApplied == 1 && gCf._v4RejectsApplied == 0 &&
              gCf._v4ClampedAtGate == 1 && (string)vg["mode"]! == "APPLIED" && (long)vg["b2CandidatesTotal"]! == 4 && (long)vg["b2RejectsApplied"]! == 1 &&
              Math.Abs((double)vg["b2BlockRateAtGate"]! - 0.25d) < 1e-12 &&
              (string)((Dictionary<string, object?>)gCf.Telemetry(end, new List<ClosedCycle>(), canonical)["volCapRejectedTelemetry"]!)["mode"]! == "COUNTERFACTUAL" &&
              CausalPistaBSignalEngine.IsUpperClamped(CausalPistaBConfig.Preregistered, 0.0250000001d) &&
              !CausalPistaBSignalEngine.IsUpperClamped(CausalPistaBConfig.Preregistered, 0.025d) &&
              CausalPistaBSignalEngine.IsUpperClamped(CausalPistaBConfig.Preregistered, double.NaN),
            "EXPABC1V4_W2E_FACTOR_G_REJECTS_ONLY_CLAMPED_TRACK_B_ONLY_WHEN_ON");

        // 5. causal +1h guard: the geometry observed at step t is never used at another decision time (earlier or later); a
        //    shadow outcome is counted only for a candidate registered BEFORE it matured and only once
        var cg = Geo("{" + B + ", " + G + ", " + Tl + "}", 20 * H);
        var early = cg.RejectStopGeometry("AMD.US", B2, 24, 1, "equity", 19 * H, 19);
        var late = cg.RejectStopGeometry("AMD.US", B2, 24, 1, "equity", 21 * H, 21);
        cg.ObserveV4ShadowMatured(new ShadowMaturedOutcome("AMD.US", 1, 24, 20, 44, 30d, 6d, 24d, B2, "H24")); // before registration: ignored
        var now = cg.RejectStopGeometry("AMD.US", B2, 24, 1, "equity", 20 * H, 20);
        cg.ObserveV4ShadowMatured(new ShadowMaturedOutcome("AMD.US", 1, 24, 19, 43, 30d, 6d, 24d, B2, "H24")); // other step: ignored
        cg.ObserveV4ShadowMatured(new ShadowMaturedOutcome("AMD.US", 1, 24, 20, 44, -10d, 6d, -16d, B2, "H24"));
        cg.ObserveV4ShadowMatured(new ShadowMaturedOutcome("AMD.US", 1, 24, 20, 44, 30d, 6d, 24d, B2, "H24")); // duplicate: ignored
        var vs = (Dictionary<string, object?>)cg.Telemetry(end, new List<ClosedCycle>(), canonical)["volCapRejectedTelemetry"]!;
        check(!early && !late && now && (long)vs["shadowEpisodes"]! == 1 && (double)vs["shadowSumNetBps"]! == -16d &&
              (long)vs["shadowPositives"]! == 0 && Math.Abs((double)vs["shadowEffectiveObservations"]! - 1d / 24d) < 1e-15 &&
              (double)vs["shadowWeightedMeanNetBps"]! == -16d && (long)vs["shadowRegistered"]! == 1,
            "EXPABC1V4_W2E_CAUSAL_GUARD_SAME_STEP_GEOMETRY_AND_SHADOW_AFTER_REGISTRATION");

        // 6. V4 telemetry keys only when on; symbol adapter state exported read-only (two exports identical, no side effect)
        var tOn = P("{" + B + ", " + A + ", " + Pp + ", " + Tl + "}");
        var tAd = new CausalUnitEconomicsAdapter();
        tOn.AttachSymbolAdapter(tAd);
        for (var i = 1; i <= 13; i++) tAd.ObserveEpisode(new UnitEconomicsObservation("USDJPY", B2, "H24", -9d, -7d, 2d, i * H, true), i * H);
        tOn.ApplyClassPooling(tAd.EvaluateTuple("USDJPY", B2, "H24", 0d, 14 * H), "fx", "USDJPY", B2, "H24", 14 * H);
        var e1 = JsonSerializer.Serialize(tOn.Telemetry(end, new List<ClosedCycle>(), canonical));
        var e2 = JsonSerializer.Serialize(tOn.Telemetry(end, new List<ClosedCycle>(), canonical));
        var ts = (Dictionary<string, object?>)tOn.Telemetry(end, new List<ClosedCycle>(), canonical)["symbolAdapterState"]!;
        var fin = (List<Dictionary<string, object?>>)ts["final"]!;
        var fxd = (Dictionary<string, object?>)ts["fxDegradation"]!;
        var tNoTel = P("{" + B + ", " + A + ", " + Pp + "}").Telemetry(end, new List<ClosedCycle>(), canonical);
        check(e1 == e2 && fin.Count == 1 && (bool)fin[0]["demoted"]! && (long)fin[0]["demotionCount"]! == 1 && (long)fin[0]["softDemotedRejectsApplied"]! == 1 &&
              (string?)fin[0]["assetClass"] == "fx" && (long)fxd["fxSymbolSoftDemotedRejectsApplied"]! == 1 &&
              ((List<string>)fxd["fxSymbolTuplesEverDemoted"]!).Count == 1 &&
              tNoTel.ContainsKey("v4") && !tNoTel.ContainsKey("symbolAdapterState") && !tNoTel.ContainsKey("volCapRejectedTelemetry") &&
              tAd.EvaluateTuple("USDJPY", B2, "H24", 0d, 15 * H).ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED",
            "EXPABC1V4_W2E_PASSIVE_TELEMETRY_READ_ONLY_AND_ONLY_WHEN_ON");
    }
}
