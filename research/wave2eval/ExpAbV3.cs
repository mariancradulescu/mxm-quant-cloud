using System.Text.Json;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-AB+C1 V3 (2x2 on top of V2; OPT-IN, default OFF; scope DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false).
/// Preregistered in team/quant-51817011817-v2-postmortem.md section 7 (sha256 a6d4ffda...160e), validated by DIRECTOR (ask-5w77ua).
///  - Factor A "expAbV3ClassFamilyHorizonPooling": a second Core CausalUnitEconomicsAdapter with the SAME (Core default) configuration,
///    keyed (CLASS:assetClass, FamilyId, Timeframe), fed with EXACTLY the per-symbol observations; OR rule (symbol demoted ||
///    class tuple demoted) -> strictly more restrictive. Asset class = SymbolTerms.AssetClass (ex-ante terms map). ZERO symbol list.
///  - Factor B "expAbV3B2MultiHorizon": Track B B2 emits the same causal event at H in {8, 12, 24} (CausalPistaBConfig
///    .PreregisteredV3B2MultiHorizon); costs, XIX-A, allocator, stops, B1 unchanged. Requires Track B (fail-closed).
///  - "expAbC1V3PassiveTelemetry": decision-neutral observers (rule-4 mid counterfactual side, entry session bucket, D0 / stop
///    loss distribution, B2 confirmation at entry, adapter class state incl. the passive counterfactual when Factor A is OFF,
///    shadow by class). Implies the V1/V2 passive telemetry. Never read by any decision path.
/// When every V3 key is absent or false every V3 method is an exact identity (no state, no telemetry key).
/// Economic verdict: UNDEMONSTRATED.
/// </summary>
internal sealed partial class ExpAbFlags
{
    internal const string V3Preregistration = "team/quant-51817011817-v2-postmortem.md sha256 a6d4ffdab03062d3524a539f5c0cb3cbac25858850c76d1515bf00068848160e";
    internal static readonly string[] V3SessionBucketLabels = { "UTC00-04", "UTC04-08", "UTC08-12", "UTC12-16", "UTC16-20", "UTC20-24" };

    private readonly CausalClassPooledAdapterDemotion? _classPool;
    private long _bB2Events, _classRejectsApplied;
    private bool _v3ClassMappingChecked;
    // passive V3 observers (never read by any decision path)
    private readonly Dictionary<string, decimal> _v3LastStop = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Symbol, string Family, int Horizon, double D0Bps)> _v3D0 = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _v3LastBarMs = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Symbol, int Horizon, int Dir), List<(long T, string Source, double? AgeHours)>> _v3B2Sig = new();
    private readonly SortedDictionary<string, long[]> _v3B2BySource = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, long> _v3Rule4Mid = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _v3ClassCounters = new(StringComparer.Ordinal);
    private readonly List<(string Month, string Tuple, string To)> _v3ClassTransitions = new();
    private readonly SortedSet<string> _v3EverDemoted = new(StringComparer.Ordinal);
    private readonly List<Dictionary<string, object?>> _v3Snapshots = new();
    private string? _v3SnapMonth;
    private readonly SortedDictionary<string, double[]> _v3ShadowByClass = new(StringComparer.Ordinal); // [n, sumNetBps, positives]
    private readonly SortedDictionary<string, double[]> _v3RealByClass = new(StringComparer.Ordinal);   // [n, sumNetBps, positives]

    private static (bool A, bool B, bool Tel) ReadV3(JsonElement cfg, bool pistaB)
    {
        var a = ReadBool(cfg, ConfigV3ClassPooling, "INPUT_EXP_AB_V3_CLASS_POOLING_FLAG_INVALID");
        var b = ReadBool(cfg, ConfigV3B2MultiHorizon, "INPUT_EXP_AB_V3_B2_MULTI_HORIZON_FLAG_INVALID");
        var tel = ReadBool(cfg, ConfigV3Telemetry, "INPUT_EXP_AB_C1_V3_FLAG_INVALID");
        // fail-closed: V3 factors are defined only on top of Track B (V2 base); without it they would be silently inert / undefined
        if (b && !pistaB) throw new Wave2Failure("INPUT_EXP_AB_V3_B2_MULTI_HORIZON_REQUIRES_PISTA_B");
        if (a && !pistaB) throw new Wave2Failure("INPUT_EXP_AB_V3_CLASS_POOLING_REQUIRES_PISTA_B");
        return (a, b, tel);
    }

    /// <summary>V3 Factor B: the multi-horizon Track B config must equal the pinned preregistered literals (fail-closed).</summary>
    internal static void ValidatePistaBV3Config(CausalPistaBConfig c)
    {
        if (!CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(c)) throw new Wave2Failure("EXP_AB_V3_B2_MULTI_HORIZON_NOT_PREREGISTERED");
    }

    /// <summary>V3 Factor A: every non-excluded symbol must map to an ex-ante asset class (no "unknown" / empty), fail-closed.</summary>
    private void AssertV3ClassMapping(Dictionary<string, SymbolTerms> terms)
    {
        if (_v3ClassMappingChecked) return;
        foreach (var kv in terms.OrderBy(k => k.Key, StringComparer.Ordinal))
            if (kv.Value.Exclusion is null && CausalClassPooledAdapterDemotion.ClassKey(kv.Value.AssetClass) is null)
                throw new Wave2Failure("EXP_AB_V3_FACTOR_A_ASSET_CLASS_UNMAPPED");
        _v3ClassMappingChecked = true;
    }

    // ---------------- Factor A: decision hooks (identity unless Factor A is on; passive counterfactual when only V3 telemetry is on)

    /// <summary>Feeds the per-symbol adapter observation (unchanged) into the class x family x horizon pool. No-op when off.</summary>
    internal void ObserveClassEpisode(string? assetClass, UnitEconomicsObservation obs, long decisionMs)
    {
        ObserveV6ClassEpisode(assetClass, obs, decisionMs); // EXP-AB+C1 V6: same observation into the V6 class pool (no-op unless V6 is on)
        if (_classPool is null) return;
        var key = CausalClassPooledAdapterDemotion.ClassKey(assetClass);
        var before = false;
        if (V3Tel)
        {
            V3SnapshotIfMonthChanged(decisionMs);
            if (key is not null) before = _classPool.Peek(key, obs.FamilyId, obs.Timeframe).IsDemoted;
        }
        var ok = _classPool.Observe(assetClass, obs, decisionMs);
        if (!V3Tel || !ok || key is null) return;
        var label = CausalClassPooledAdapterDemotion.TupleLabel(key, obs.FamilyId, obs.Timeframe);
        var after = _classPool.Peek(key, obs.FamilyId, obs.Timeframe).IsDemoted;
        if (!before && after) { _v3ClassTransitions.Add((Month(decisionMs), label, "DEMOTED")); _v3EverDemoted.Add(label); }
        else if (before && !after) _v3ClassTransitions.Add((Month(decisionMs), label, "READMITTED_MEAN_RECOVERED"));
        var agg = obs.IsShadowEpisode ? _v3ShadowByClass : _v3RealByClass;
        if (!agg.TryGetValue(label, out var r)) agg[label] = r = new double[3];
        r[0]++; r[1] += obs.RealizedNetBps; if (obs.RealizedNetBps > 0d) r[2]++;
    }

    /// <summary>
    /// OR rule at decision time (after the per-symbol adapter). Factor A OFF -> returns symbolEval unchanged (the class tuple is
    /// evaluated only as a passive counterfactual when the V3 telemetry is on). Factor A ON -> symbol rejected stays rejected;
    /// symbol admitted and class tuple soft-demoted -> REJECT_CAUSAL_ADAPTER_CLASS_SOFT_DEMOTED (never more permissive).
    /// </summary>
    internal TupleEconomicsAssessment ApplyClassPooling(TupleEconomicsAssessment symbolEval, string? assetClass, string symbol, string familyId, string timeframe, long decisionMs)
    {
        if (V6Any) return ApplyV6ClassDemotion(symbolEval, assetClass, symbol, familyId, timeframe, decisionMs); // EXP-AB+C1 V6 Factor Q (V6 excludes V3/V4, fail-closed)
        if (V4Tel) ObserveV4AdapterDecision(symbolEval, assetClass, symbol, familyId, timeframe); // V4 passive (observer only)
        if (_classPool is null) return symbolEval;
        var key = CausalClassPooledAdapterDemotion.ClassKey(assetClass);
        var label = key is null ? "UNMAPPED|" + familyId + "|" + timeframe : CausalClassPooledAdapterDemotion.TupleLabel(key, familyId, timeframe);
        if (V3Tel) V3SnapshotIfMonthChanged(decisionMs);
        if (!symbolEval.Admitted)
        {
            if (V3Tel) V3Bump(label, "symbolRejected:" + symbolEval.ReasonCode);
            return symbolEval;
        }
        var before = V3Tel && key is not null && _classPool.Peek(key, familyId, timeframe).IsDemoted;
        var cls = _classPool.EvaluateClass(assetClass, familyId, timeframe, decisionMs);
        if (V3Tel)
        {
            V3Bump(label, "symbolAdmittedClassEvaluated");
            if (before && cls.Admitted) _v3ClassTransitions.Add((Month(decisionMs), label, "READMITTED_COOLDOWN_PROBE"));
            if (!cls.Admitted) V3Bump(label, V3A ? "classRejectApplied" : "classWouldRejectCounterfactual");
        }
        if (!V3A) return symbolEval;
        var combined = CausalClassPooledAdapterDemotion.CombineOr(symbolEval, cls);
        if (!combined.Admitted) _classRejectsApplied++;
        return combined;
    }

    private void V3Bump(string label, string counter)
    {
        if (!_v3ClassCounters.TryGetValue(label, out var d)) _v3ClassCounters[label] = d = new SortedDictionary<string, long>(StringComparer.Ordinal);
        d[counter] = d.GetValueOrDefault(counter) + 1;
    }

    private void V3SnapshotIfMonthChanged(long decisionMs)
    {
        var m = Month(decisionMs);
        if (_v3SnapMonth is not null && string.CompareOrdinal(m, _v3SnapMonth) > 0) _v3Snapshots.AddRange(V3Snapshot(_v3SnapMonth));
        if (_v3SnapMonth is null || string.CompareOrdinal(m, _v3SnapMonth) > 0) _v3SnapMonth = m;
    }

    /// <summary>Read-only month-end snapshot of every class tuple (Peek: no decision time, no cooldown side effect).</summary>
    private List<Dictionary<string, object?>> V3Snapshot(string month)
    {
        var outp = new List<Dictionary<string, object?>>();
        if (_classPool is null) return outp;
        foreach (var label in _classPool.TupleLabels)
        {
            var parts = label.Split('|');
            var a = _classPool.Peek(parts[0], parts[1], parts[2]);
            outp.Add(new Dictionary<string, object?>
            {
                ["month"] = month, ["tuple"] = label, ["demoted"] = a.IsDemoted, ["ewmaMeanNetBps"] = a.EwmaMeanNetBps,
                ["stdErrBps"] = a.StdErrBps, ["effectiveObservations"] = a.EffectiveObservations,
            });
        }
        return outp;
    }

    // ---------------- passive V3 observers (observer only; never read by any decision path)

    private void ObserveV3Bars(long closeTime, IReadOnlyList<CausalRlsH1Bar> bars)
    {
        foreach (var b in bars)
            if (b.CloseTimeUtcMs == closeTime) _v3LastBarMs[b.Symbol] = b.CloseTimeUtcMs;
    }

    /// <summary>Confirmation source of a tradable B2 signal, derived from the engine's fixed confirmation map (descriptive only).</summary>
    private void ObserveV3B2Signal(long closeTime, CausalRlsSignalCandidate s, string? assetClass)
    {
        var c = _bEngine!.Config;
        var cls = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        string src;
        double? age = null;
        double? Age(string sym) => _v3LastBarMs.TryGetValue(sym, out var ms) ? (closeTime - ms) / 3_600_000d : null;
        if (string.Equals(s.Symbol, c.EquityConfirmSymbol, StringComparison.Ordinal)) src = "SELF_" + c.EquityConfirmSymbol + "_NOT_REQUIRED";
        else if (cls is "equity" or "index_eu_us" or "index_asia" or "crypto" or "index") { src = "CROSS_" + c.EquityConfirmSymbol; age = Age(c.EquityConfirmSymbol); }
        else if (cls == "energy")
        {
            src = "CROSS_" + c.EnergyConfirmA + "_AND_" + c.EnergyConfirmB;
            var a1 = Age(c.EnergyConfirmA);
            var a2 = Age(c.EnergyConfirmB);
            age = a1 is null || a2 is null ? null : Math.Max(a1.Value, a2.Value);
        }
        else src = "NOT_REQUIRED_CLASS_" + (cls.Length == 0 ? "EMPTY" : cls);
        var k = (s.Symbol, s.HorizonHours, s.Direction);
        if (!_v3B2Sig.TryGetValue(k, out var list)) _v3B2Sig[k] = list = new List<(long, string, double?)>();
        list.Add((closeTime, src, age));
        var row = Row(_v3B2BySource, src, 1);
        row[0]++;
    }

    private void ObserveV3Stop(Position p)
    {
        if (!_v3D0.ContainsKey(p.Id) && p.EntryExec > 0m)
            _v3D0[p.Id] = (p.Symbol, p.FamilyId, p.Horizon, (double)(p.StopDistance / p.EntryExec * 10_000m));
        _v3LastStop[p.Id] = p.StopPrice;
    }

    private void ObserveV3Rule4Mid(Position p, long decisionMs, int dir, decimal signedExec, decimal closeMid, string outcome)
    {
        var signedMid = dir * (closeMid - p.EntryMid);
        string Side(decimal v) => v < 0m ? "ADVERSE" : v > 0m ? "FAVOURABLE" : "FLAT";
        var fam = _familyById.TryGetValue(p.Id, out var f) ? f : p.FamilyId;
        var k = string.Join("|", p.Symbol, fam, p.Horizon.ToString("D4", Inv), outcome, Side(signedExec), Side(signedMid));
        _v3Rule4Mid[k] = _v3Rule4Mid.GetValueOrDefault(k) + 1;
    }

    private static double? Pct(List<double> sorted, double q) => sorted.Count == 0 ? null : sorted[(int)Math.Floor(q * (sorted.Count - 1))];

    private void AddV3Telemetry(Dictionary<string, object?> t, IReadOnlyList<ClosedCycle> closed)
    {
        t["v3"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.flags.v1",
            ["preregistration"] = V3Preregistration,
            ["factorA_classFamilyHorizonPooling"] = V3A,
            ["factorB_b2MultiHorizon"] = V3B,
            ["passiveTelemetry"] = V3Tel,
            ["b2EmissionHorizonsHours"] = _bEngine?.Config.B2EmissionHorizonsHours().ToList(),
            ["b2MultiHorizonLiteralsVerified"] = _bEngine is null ? null : V3B ? CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(_bEngine.Config) : CausalPistaBConfig.IsPreregistered(_bEngine.Config),
            ["b2EmittedEvents"] = _bEngine is null ? null : _bB2Events,
            ["classPoolPresent"] = _classPool is not null,
            ["classPoolAdapterConfigEqualsCoreDefault"] = _classPool is null ? null : _classPool.Config == new CausalUnitEconomicsAdapterConfig(),
            ["classPoolIgnoredFutureObservations"] = _classPool?.IgnoredFutureObservations,
            ["classRejectsApplied"] = _classRejectsApplied,
            ["rule"] = "OR: reject when symbol tuple demoted || (CLASS:assetClass, FamilyId, Timeframe) tuple soft-demoted; same Core adapter config (MinObs 10, DemoteZ 1.0, lambda 39/40, readmit 0, cooldown 48 H1); class = SymbolTerms.AssetClass (ex-ante); NO SYMBOL LIST",
            ["economicVerdict"] = "UNDEMONSTRATED",
        };
        if (!V3Tel) return;

        // 1. rule-4 counterfactual side on MID vs executable close (decision unchanged: V2 still classifies on the executable close)
        var r4 = _v3Rule4Mid.Select(kv =>
        {
            var p = kv.Key.Split('|');
            return new Dictionary<string, object?> { ["symbol"] = p[0], ["family"] = p[1], ["horizonBars"] = int.Parse(p[2], Inv), ["outcome"] = p[3],
                ["closeSideExecutable"] = p[4], ["closeSideMid"] = p[5], ["evaluations"] = kv.Value };
        }).ToList();
        long spreadOnlyAdverse = _v3Rule4Mid.Where(kv => kv.Key.EndsWith("|ADVERSE|FAVOURABLE", StringComparison.Ordinal) || kv.Key.EndsWith("|ADVERSE|FLAT", StringComparison.Ordinal)).Sum(kv => kv.Value);
        long spreadOnlyAdverseApplied = _v3Rule4Mid.Where(kv => kv.Key.Contains("|APPLIED|ADVERSE|", StringComparison.Ordinal) && !kv.Key.EndsWith("|ADVERSE", StringComparison.Ordinal)).Sum(kv => kv.Value);
        t["rule4MidCounterfactual"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.rule4-mid-counterfactual.v1", ["decisionNeutral"] = true,
            ["definition"] = "for every rule-4 predicate-true evaluation: closeSideExecutable = sign(dir*(executable close - entry exec)) (the side V2 decides on), closeSideMid = sign(dir*(H1 close mid - entry mid)); spreadOnlyAdverse = executable ADVERSE while mid is FAVOURABLE or FLAT",
            ["spreadOnlyAdverseEvaluations"] = spreadOnlyAdverse,
            ["spreadOnlyAdverseApplied"] = spreadOnlyAdverseApplied,
            ["rows"] = r4,
        };

        // 2. entry session bucket (UTC hour of the entry, 6 deterministic 4h buckets) x symbol x family x horizon x exit reason
        var sess = new SortedDictionary<string, (string S, string F, int H, string B, string R, decimal[] V)>(StringComparer.Ordinal);
        foreach (var c in closed)
        {
            var fam = ResolveClosedFamily(c, _familyById); // ED60: family authority = ClosedCycle.FamilyId (fail-closed)
            var b = V3SessionBucketLabels[DateTimeOffset.FromUnixTimeMilliseconds(c.EntryMs).UtcDateTime.Hour / 4];
            var reason = c.ExitReason ?? string.Empty;
            var k = string.Join("|", c.Symbol, fam, c.Horizon.ToString("D4", Inv), b, reason);
            if (!sess.TryGetValue(k, out var a)) sess[k] = a = (c.Symbol, fam, c.Horizon, b, reason, new decimal[5]);
            a.V[0]++; a.V[1] += c.GrossMidEur; a.V[2] += c.SpreadCostEur + c.CommissionEur + c.SlippageEur; a.V[3] += c.SwapEur; a.V[4] += c.NetEur;
        }
        t["entrySessionBucket"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.entry-session-bucket.v1", ["decisionNeutral"] = true,
            ["definition"] = "bucket = UTC hour of the leg entry / 4 (UTC00-04 Asia, UTC04-08 Asia/Europe overlap, UTC08-12 Europe, UTC12-16 Europe/US overlap, UTC16-20 US, UTC20-24 US late / off-hours); legs, BRUT (mid), costs (spread+commission+slippage), swap (signed), NET",
            ["rows"] = sess.Values.Select(a => new Dictionary<string, object?>
            {
                ["symbol"] = a.S, ["family"] = a.F, ["horizonBars"] = a.H, ["entryBucketUtc"] = a.B, ["exitReason"] = a.R, ["legs"] = (long)a.V[0],
                ["grossMidEur_BRUT"] = a.V[1], ["costsSpreadCommissionSlippageEur"] = a.V[2], ["swapEur"] = a.V[3], ["netEur_NET"] = a.V[4],
            }).ToList(),
        };

        // 3. initial stop D0 distribution and stop-loss legs per symbol (D0 observed at the first Track A H1 evaluation)
        var stopLegs = closed.Where(c => c.ExitReason is "STOP" or "STOP_GAP").GroupBy(c => c.Symbol, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var symbolsD0 = new SortedSet<string>(_v3D0.Values.Select(x => x.Symbol), StringComparer.Ordinal);
        foreach (var s in stopLegs.Keys) symbolsD0.Add(s);
        var d0Rows = new List<Dictionary<string, object?>>();
        foreach (var s in symbolsD0)
        {
            var d0s = _v3D0.Values.Where(x => x.Symbol == s).Select(x => x.D0Bps).OrderBy(x => x).ToList();
            var legs = stopLegs.TryGetValue(s, out var l) ? l : new List<ClosedCycle>();
            var over = legs.Where(c => _v3LastStop.ContainsKey(c.Id) && c.EntryExec > 0m)
                .Select(c => (double)(c.Direction * (_v3LastStop[c.Id] - c.ExitExec) / c.EntryExec * 10_000m)).ToList();
            d0Rows.Add(new Dictionary<string, object?>
            {
                ["symbol"] = s, ["positionsWithD0"] = d0s.Count, ["d0BpsP10"] = Pct(d0s, 0.10), ["d0BpsP50"] = Pct(d0s, 0.50), ["d0BpsP90"] = Pct(d0s, 0.90),
                ["stopLegs"] = legs.Count, ["stopLegsNetEur"] = legs.Sum(c => c.NetEur), ["meanNetEurPerStopLeg"] = legs.Count > 0 ? legs.Sum(c => c.NetEur) / legs.Count : null,
                ["stopLegsWithObservedStop"] = over.Count, ["meanOvershootBeyondStopBps"] = over.Count > 0 ? over.Average() : null,
                ["maxOvershootBeyondStopBps"] = over.Count > 0 ? over.Max() : null,
            });
        }
        var d0Fam = _v3D0.Values.GroupBy(x => string.Join("|", x.Symbol, x.Family, x.Horizon.ToString("D4", Inv)), StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
            {
                var v = g.Select(x => x.D0Bps).OrderBy(x => x).ToList();
                var f = g.First();
                return new Dictionary<string, object?> { ["symbol"] = f.Symbol, ["family"] = f.Family, ["horizonBars"] = f.Horizon, ["positions"] = v.Count,
                    ["d0BpsP10"] = Pct(v, 0.10), ["d0BpsP50"] = Pct(v, 0.50), ["d0BpsP90"] = Pct(v, 0.90) };
            }).ToList();
        t["d0AndStopLoss"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.d0-stop-loss.v1", ["decisionNeutral"] = true,
            ["definition"] = "D0 bps = initial StopDistance / entry exec at the first Track A H1 evaluation; stop legs = exit reason STOP / STOP_GAP; overshoot bps = dir*(stop in force last observed at an H1 close - exit exec)/entry exec (>0 = filled beyond the stop); descriptive",
            ["positionsClosedWithoutD0Observation"] = closed.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count(id => !_v3D0.ContainsKey(id)),
            ["bySymbol"] = d0Rows,
            ["bySymbolFamilyHorizon"] = d0Fam,
        };

        // 4. B2 confirmation at entry: executed B2 positions joined with the last tradable B2 signal (same symbol, horizon,
        //    direction) emitted at or before the entry time; independent B2 events = distinct (symbol, signal time).
        var confRows = new SortedDictionary<string, (string S, int H, string Src, long N, double AgeSum, long AgeN, double AgeMax)>(StringComparer.Ordinal);
        var events = new HashSet<(string, long)>();
        long b2Positions = 0, unmatched = 0;
        foreach (var g in closed.GroupBy(c => c.Id, StringComparer.Ordinal))
        {
            var c = g.First();
            var fam = ResolveClosedFamily(c, _familyById); // ED60: family authority = ClosedCycle.FamilyId (fail-closed)
            if (fam != CausalPistaBSignalEngine.FamilyB2) continue;
            b2Positions++;
            if (!_v3B2Sig.TryGetValue((c.Symbol, c.Horizon, c.Direction), out var list)) { unmatched++; continue; }
            (long T, string Source, double? AgeHours)? hit = null;
            foreach (var x in list) if (x.T <= c.EntryMs) hit = x;
            if (hit is null) { unmatched++; continue; }
            events.Add((c.Symbol, hit.Value.T));
            var k = string.Join("|", c.Symbol, c.Horizon.ToString("D4", Inv), hit.Value.Source);
            if (!confRows.TryGetValue(k, out var r)) r = (c.Symbol, c.Horizon, hit.Value.Source, 0L, 0d, 0L, 0d);
            r.N++;
            if (hit.Value.AgeHours is double ah) { r.AgeSum += ah; r.AgeN++; r.AgeMax = Math.Max(r.AgeMax, ah); }
            confRows[k] = r;
        }
        t["b2ConfirmationAtEntry"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.b2-confirmation-at-entry.v1", ["decisionNeutral"] = true,
            ["definition"] = "source derived from the engine's fixed confirmation map: SELF_US500_NOT_REQUIRED | CROSS_US500 (equity/index/crypto) | CROSS_SpotBrent_AND_SpotCrude (energy) | NOT_REQUIRED_CLASS_fx/metal; feed age = hours between the signal and the last closed H1 bar of the confirmation feed (energy: max of the two)",
            ["tradableB2SignalsBySource"] = _v3B2BySource.ToDictionary(kv => kv.Key, kv => (object?)kv.Value[0]),
            ["executedB2Positions"] = b2Positions,
            ["executedB2PositionsUnmatched"] = unmatched,
            ["executedB2IndependentEvents"] = (long)events.Count,
            ["rows"] = confRows.Values.Select(r => new Dictionary<string, object?> { ["symbol"] = r.S, ["horizonBars"] = r.H, ["source"] = r.Src, ["positions"] = r.N,
                ["meanFeedAgeHours"] = r.AgeN > 0 ? r.AgeSum / r.AgeN : null, ["maxFeedAgeHours"] = r.AgeN > 0 ? r.AgeMax : null }).ToList(),
        };

        // 5. adapter class state (in every arm with V3 telemetry, incl. the passive counterfactual when Factor A is OFF)
        var snaps = _v3Snapshots.ToList();
        if (_v3SnapMonth is not null) snaps.AddRange(V3Snapshot(_v3SnapMonth)); // final month (read-only; Telemetry() stays re-callable)
        t["adapterClassState"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.adapter-class-state.v1", ["decisionNeutral"] = true,
            ["factorAApplied"] = V3A,
            ["definition"] = "class tuple = (CLASS:assetClass, FamilyId, Timeframe) in a second Core adapter with the per-symbol config; counters per class tuple: symbolRejected:<reason>, symbolAdmittedClassEvaluated, classRejectApplied (Factor A ON) or classWouldRejectCounterfactual (Factor A OFF, passive); month-end snapshots via read-only Peek",
            ["classTuplesEverDemoted"] = _v3EverDemoted.ToList(),
            ["transitions"] = _v3ClassTransitions.Select(x => new Dictionary<string, object?> { ["month"] = x.Month, ["tuple"] = x.Tuple, ["to"] = x.To }).ToList(),
            ["countersByClassTuple"] = _v3ClassCounters.ToDictionary(kv => kv.Key, kv => (object?)kv.Value.ToDictionary(x => x.Key, x => (object?)x.Value)),
            ["monthEndSnapshots"] = snaps,
        };

        // 6. shadow (and real) adapter observations by class tuple
        Dictionary<string, object?> ByClass(SortedDictionary<string, double[]> d) => d.ToDictionary(kv => kv.Key, kv => (object?)new Dictionary<string, object?>
        {
            ["episodes"] = (long)kv.Value[0], ["meanNetBps"] = kv.Value[0] > 0 ? kv.Value[1] / kv.Value[0] : null,
            ["positiveRate"] = kv.Value[0] > 0 ? kv.Value[2] / kv.Value[0] : null,
        });
        t["shadowByClass"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1-v3.shadow-by-class.v1", ["decisionNeutral"] = true,
            ["definition"] = "accepted adapter observations per class tuple (raw net bps before the adapter clip): matured shadow episodes and real closed cycles separately",
            ["shadow"] = ByClass(_v3ShadowByClass),
            ["real"] = ByClass(_v3RealByClass),
        };
    }

    /// <summary>V3 behavioural selftest: default-off identity, fail-closed flags, Factor A OR rule / causality / no symbol list,
    /// Factor B emission set and literals, V3 passive telemetry incl. the spread-only adverse classification.</summary>
    private static void SelfTestV3(Action<bool, string> check, ExpAbProtectionState canonical, long end)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        const string B = "\"expAbPistaBSignalEngine\": true";
        var admit = new TupleEconomicsAssessment(true, false, 1d, 0d, 0d, 0d, "ADMIT_ADAPTER_OK");
        var symRej = new TupleEconomicsAssessment(false, true, 0d, -5d, 1d, 12d, "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED");
        const long H = 3_600_000L;

        // 1. default OFF identity + invalid / unsupported combinations fail closed
        var off = P("{}");
        off.ObserveClassEpisode("fx", new UnitEconomicsObservation("EURUSD", "F", "H24", -10d, -8d, 2d, H, true), H);
        var idOff = off.ApplyClassPooling(admit, "fx", "EURUSD", "F", "H24", 2 * H);
        check(!off.V3A && !off.V3B && !off.V3Tel && off._classPool is null && idOff.Equals(admit) &&
              Fails(() => P("{\"expAbV3B2MultiHorizon\": true}"), "INPUT_EXP_AB_V3_B2_MULTI_HORIZON_REQUIRES_PISTA_B") &&
              Fails(() => P("{\"expAbV3ClassFamilyHorizonPooling\": true}"), "INPUT_EXP_AB_V3_CLASS_POOLING_REQUIRES_PISTA_B") &&
              Fails(() => P("{" + B + ", \"expAbV3B2MultiHorizon\": \"true\"}"), "INPUT_EXP_AB_V3_B2_MULTI_HORIZON_FLAG_INVALID") &&
              Fails(() => P("{" + B + ", \"expAbV3ClassFamilyHorizonPooling\": 1}"), "INPUT_EXP_AB_V3_CLASS_POOLING_FLAG_INVALID") &&
              Fails(() => P("{\"expAbC1V3PassiveTelemetry\": \"yes\"}"), "INPUT_EXP_AB_C1_V3_FLAG_INVALID") &&
              Fails(() => ValidatePistaBV3Config(CausalPistaBConfig.Preregistered), "EXP_AB_V3_B2_MULTI_HORIZON_NOT_PREREGISTERED") &&
              Fails(() => ValidatePistaBV3Config(CausalPistaBConfig.Preregistered with { B2AdditionalHorizonsHours = new[] { 8, 16 } }), "EXP_AB_V3_B2_MULTI_HORIZON_NOT_PREREGISTERED") &&
              Fails(() => ValidatePistaBConfig(CausalPistaBConfig.PreregisteredV3B2MultiHorizon), "EXP_AB_PISTA_B_PARAMETERS_NOT_PREREGISTERED"),
            "EXPABC1V3_W2E_DEFAULT_OFF_IDENTITY_AND_INVALID_FLAGS_FAIL_CLOSED");

        // 2. Factor A: 6 + 6 negative observations on two fx symbols. Per symbol (weight 6 < MinObs 10) nothing can demote; the
        //    class x family x horizon pool (weight 12) demotes -> OR rule rejects an admitted fx candidate; energy untouched;
        //    a symbol rejection keeps its own reason; Factor A OFF + V3 telemetry -> unchanged (passive counterfactual only).
        ExpAbFlags Fed(string json, CausalUnitEconomicsAdapter? perSymbol = null)
        {
            var f = P(json);
            for (var i = 1; i <= 12; i++)
            {
                var o = new UnitEconomicsObservation(i % 2 == 0 ? "EURUSD" : "GBPUSD", "PISTAB_B2_VOLREGIME", "H24", -10d, -8d, 2d, i * H, false);
                perSymbol?.ObserveEpisode(o, i * H);
                f.ObserveClassEpisode("FX", o, i * H);
            }
            return f;
        }
        var perSym = new CausalUnitEconomicsAdapter();
        var fa = Fed("{" + B + ", \"expAbV3ClassFamilyHorizonPooling\": true}", perSym);
        var symEval = perSym.EvaluateTuple("EURUSD", "PISTAB_B2_VOLREGIME", "H24", 0d, 13 * H);
        var rejA = fa.ApplyClassPooling(symEval, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var energy = fa.ApplyClassPooling(admit, "energy", "SpotBrent", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var otherHorizon = fa.ApplyClassPooling(admit, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H8", 13 * H);
        var keep = fa.ApplyClassPooling(symRej, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var unmapped = fa.ApplyClassPooling(admit, "unknown", "XYZ", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var cf = Fed("{" + B + ", \"expAbC1V3PassiveTelemetry\": true}");
        var cfEval = cf.ApplyClassPooling(admit, "fx", "EURUSD", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        check(symEval.Admitted && !rejA.Admitted && rejA.ReasonCode == CausalClassPooledAdapterDemotion.ReasonClassSoftDemoted &&
              energy.Equals(admit) && otherHorizon.Equals(admit) && keep.Equals(symRej) &&
              !unmapped.Admitted && unmapped.ReasonCode == CausalClassPooledAdapterDemotion.ReasonClassUnmapped &&
              cfEval.Equals(admit) && cf._v3ClassCounters["CLASS:fx|PISTAB_B2_VOLREGIME|H24"].GetValueOrDefault("classWouldRejectCounterfactual") == 1 &&
              fa._classRejectsApplied == 2 && fa._classPool!.Config == new CausalUnitEconomicsAdapterConfig(),
            $"EXPABC1V3_W2E_FACTOR_A_OR_RULE_CLASS_POOL_STRICTLY_MORE_RESTRICTIVE (sym {symEval.ReasonCode}, A {rejA.ReasonCode}, cf {cfEval.ReasonCode})");

        // 3. Factor A causality: an observation closing after the decision time is ignored (anti-lookahead); before the 10th
        //    effective observation nothing is demoted (walk-forward, no full-sample information).
        var ca = P("{" + B + ", \"expAbV3ClassFamilyHorizonPooling\": true}");
        // EWMA weight with lambda 39/40 reaches MinObs 10 only at the 12th observation (40*(1-0.975^12) = 10.48)
        for (var i = 1; i <= 10; i++) ca.ObserveClassEpisode("fx", new UnitEconomicsObservation("EURUSD", "F", "H24", -10d, -8d, 2d, i * H, false), i * H);
        ca.ObserveClassEpisode("fx", new UnitEconomicsObservation("GBPUSD", "F", "H24", -10d, -8d, 2d, 50 * H, false), 10 * H); // future: ignored
        ca.ObserveClassEpisode("fx", new UnitEconomicsObservation("GBPUSD", "F", "H24", -10d, -8d, 2d, 11 * H, false), 11 * H);
        var early = ca.ApplyClassPooling(admit, "fx", "GBPUSD", "F", "H24", 11 * H);
        ca.ObserveClassEpisode("fx", new UnitEconomicsObservation("GBPUSD", "F", "H24", -10d, -8d, 2d, 12 * H, false), 12 * H);
        var late = ca.ApplyClassPooling(admit, "fx", "GBPUSD", "F", "H24", 13 * H);
        check(early.Admitted && ca._classPool!.IgnoredFutureObservations == 1 && !late.Admitted,
            "EXPABC1V3_W2E_FACTOR_A_ONLINE_CAUSAL_NO_LOOKAHEAD");

        // 4. Factor B: emission horizons {8, 12, 24} only when on; literals verified; telemetry keys only when on
        var bOn = P("{" + B + ", \"expAbV3B2MultiHorizon\": true}");
        var bOff = P("{" + B + "}");
        var tOn = bOn.Telemetry(end, new List<ClosedCycle>(), canonical);
        var tOff = bOff.Telemetry(end, new List<ClosedCycle>(), canonical);
        var b2On = (Dictionary<string, object?>)((Dictionary<string, object?>)tOn["pistaBParameters"]!)["b2"]!;
        var b2Off = (Dictionary<string, object?>)((Dictionary<string, object?>)tOff["pistaBParameters"]!)["b2"]!;
        check(string.Join(",", bOn._bEngine!.Config.B2EmissionHorizonsHours()) == "8,12,24" && string.Join(",", bOff._bEngine!.Config.B2EmissionHorizonsHours()) == "24" &&
              string.Join(",", (List<int>)b2On["additionalHorizonsHours"]!) == "8,12" && !b2Off.ContainsKey("additionalHorizonsHours") &&
              ((Dictionary<string, object?>)tOn["pistaBParameters"]!)["preregisteredLiteralsVerified"] is true && (int)b2On["horizonHours"]! == 24 &&
              tOn.ContainsKey("v3") && !tOff.ContainsKey("v3") && !tOn.ContainsKey("rule4MidCounterfactual"),
            "EXPABC1V3_W2E_FACTOR_B_HORIZONS_8_12_24_ONLY_WHEN_ON");

        // 5. V3 passive telemetry: spread-only ADVERSE (executable close below entry exec, mid above entry mid) -> V2 applies the
        //    time stop identically with and without the V3 telemetry; the mid counterfactual records ADVERSE/FAVOURABLE.
        const string A2 = "\"expAbPistaAAsymmetricExit\": true, \"expAbPistaATimeStopMode\": \"AdverseOnly\"";
        (bool Decided, int Pending, decimal Stop, ExpAbFlags F) Step(string json)
        {
            var f = P(json);
            var q = new Position { Id = "M", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100.01m, EntryMid = 100m, StopDistance = 1m, StopPrice = 99.01m, Horizon = 24, BarsHeld = 12, FamilyId = "PISTAB_B2_VOLREGIME", EntryMs = end - 13 * H };
            var pend = new List<(Position Pos, ActivePositionDecision Decision)>();
            var st = new SymbolTerms { Symbol = "SYN", Contract = Contract(1000m, 1000m) };
            var d = f.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", OpenMs = end - 2 * H, BidC = 100.00m, AskC = 100.02m }, 0m, 0m, 1m, pend);
            return (d, pend.Count, q.StopPrice, f);
        }
        var sNo = Step("{" + A2 + "}");
        var sTel = Step("{" + A2 + ", \"expAbC1V3PassiveTelemetry\": true}");
        var legs = new List<ClosedCycle> { new() { Id = "M", Symbol = "SYN", Horizon = 24, Direction = 1, EntryExec = 100.01m, ExitExec = 98.9m, EntryMs = end - 13 * H, ExitMs = end - H, ExitReason = "STOP", GrossMidEur = -1m, NetEur = -1.1m } };
        var tv = sTel.F.Telemetry(end, legs, canonical);
        var mid = (Dictionary<string, object?>)tv["rule4MidCounterfactual"]!;
        var rows = (List<Dictionary<string, object?>>)mid["rows"]!;
        var d0 = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)tv["d0AndStopLoss"]!)["bySymbol"]!;
        var sessRows = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)tv["entrySessionBucket"]!)["rows"]!;
        check(sNo.Decided == sTel.Decided && sNo.Pending == 1 && sTel.Pending == 1 && sNo.Stop == sTel.Stop &&
              (long)mid["spreadOnlyAdverseEvaluations"]! == 1 && (long)mid["spreadOnlyAdverseApplied"]! == 1 && rows.Count == 1 &&
              (string)rows[0]["closeSideExecutable"]! == "ADVERSE" && (string)rows[0]["closeSideMid"]! == "FAVOURABLE" &&
              d0.Count == 1 && Math.Abs((double)d0[0]["d0BpsP50"]! - 99.990001d) < 1e-3 && (int)d0[0]["stopLegs"]! == 1 &&
              sessRows.Count == 1 && (string)sessRows[0]["family"]! == "PISTAB_B2_VOLREGIME" &&
              tv["v1v2PassiveTelemetry"] is true && tv.ContainsKey("adapterClassState") && tv.ContainsKey("shadowByClass") && tv.ContainsKey("b2ConfirmationAtEntry") &&
              !sNo.F.Telemetry(end, legs, canonical).ContainsKey("rule4MidCounterfactual"),
            $"EXPABC1V3_W2E_PASSIVE_TELEMETRY_DECISION_NEUTRAL_AND_SPREAD_ONLY_ADVERSE (pending {sNo.Pending}/{sTel.Pending})");
    }
}
