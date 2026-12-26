using System.Text.Json;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-AB+C1 V5 (2x2 on top of UX_V2_C1on = V2 + EXP-C1 on the assembled 34-symbol Dev universe; OPT-IN, default OFF;
/// scope DEV_WAVE2EVAL_ONLY, replayCloudParityClaimed = false). Preregistered in
/// team/quant-ed60-causal-synthesis-and-v5-design.md section 5 (Ed. 60 causal synthesis of runs 51965779554 + 51958373101).
///  - Factor U "expAbV5ClassMapCompletion" (requires Track B): ROOT-CAUSE FIX of the 0-cycle extended universe. The 9 validated
///    additional Dev supplement symbols reach Wave2Eval with assetClass "unknown" / factor "UNKNOWN_&lt;symbol&gt;"
///    (research/mxm_wave2_custody_eval.py ASSET_CLASS / FACTOR have no entry, infer_asset_class falls back to "unknown"),
///    so CausalPistaBSignalEngine.Confirm returns FeedAbsent (fail-closed) and B2 never emits for them (51958373101:
///    0 Track B emissions, 0 allocator rows, 27,097 ADMIT_EXECUTABLE_UNIVERSE steps for AUDUSD/NZDUSD/NZDJPY/USDCAD/AUS200).
///    U assigns the ex-ante instrument class and factor (same conventions as the existing maps: fx factor = quote currency,
///    indices by region) ONCE at load, only where the class is unknown; a conflicting existing class or any symbol still
///    unknown after the map fails the run closed. Audit R1 MAJOR-1, option (a) (0 collateral relaxation, 100% pure attribution):
///    the mapped class is a SIGNAL-ONLY class (_v5SignalClass) delivered exclusively to CausalPistaBSignalEngine.Confirm
///    (ExpAbFlags.PistaBSignals -> V5SignalClass); SymbolTerms.AssetClass stays "unknown" for the mapped symbols, so every sizing /
///    WCL / gap consumer (GapQ99 / CanCross -> UnknownGapFloor 0.030, EXP-C1 ExpC1CausalGapWindow AlwaysFloor = true,
///    MapPepperstoneAssetClass spread-cap class, calibrator family key, MH-TSR / cross-market / multi-family class inputs) is
///    byte-for-byte the control's. Only SymbolTerms.Factor takes the shared factor (USD/JPY/CAD/INDEX_ASIA/INDEX_EU_US), which makes
///    factor caps strictly MORE restrictive than the per-symbol UNKNOWN_&lt;symbol&gt; factor. No threshold, cap, stop, gap floor or
///    signal parameter changes; un-financeable symbols (GER40/NAS100/UK100/US30) stay rejected by the unchanged WCL / margin caps.
///  - Factor R "expAbV5RemainderBreakEven" (requires Track A): after a NON-Track-A partial reduction has been executed (legacy
///    active position manager) while Track A break-even is not armed, the remainder's stop moves to entry +/- C, where C is the
///    SAME Track A cost-cover expression of rule 1 (no new number), as soon as the current executable close is beyond it (a
///    crossed target is deferred, rule 3). The stop is only ever tightened (strictly-tighter check against the stop in force);
///    a later Track A proposal that is not strictly tighter than the V5 stop keeps the tighter stop instead of failing.
///  - "expAbC1V5PassiveTelemetry": decision-neutral observers (class map audit, R counterfactual counters); the factor arms
///    always carry it. When every V5 key is absent or false every V5 method is an exact identity (no state, no telemetry key).
/// V5 excludes the V3 / V4 factors (fail-closed) so the 2x2 stays orthogonal on the UX_V2_C1on base. Economic verdict: UNDEMONSTRATED.
/// </summary>
internal sealed partial class ExpAbFlags
{
    internal const string ConfigV5ClassMap = "expAbV5ClassMapCompletion";
    internal const string ConfigV5RemainderBreakEven = "expAbV5RemainderBreakEven";
    internal const string ConfigV5Telemetry = "expAbC1V5PassiveTelemetry";
    internal const string V5Preregistration = "team/quant-ed60-causal-synthesis-and-v5-design.md section 5; DIRECTOR Ed. 60 mandate (51965779554 + 51958373101)";

    /// <summary>Preregistered ex-ante class / factor of the 9 validated additional Dev supplement symbols (instrument identity only).</summary>
    internal static readonly IReadOnlyList<(string Symbol, string AssetClass, string Factor)> V5ClassMap = new[]
    {
        ("AUDUSD", "fx", "USD"), ("AUS200", "index_asia", "INDEX_ASIA"), ("GER40", "index_eu_us", "INDEX_EU_US"),
        ("NAS100", "index_eu_us", "INDEX_EU_US"), ("NZDJPY", "fx", "JPY"), ("NZDUSD", "fx", "USD"),
        ("UK100", "index_eu_us", "INDEX_EU_US"), ("US30", "index_eu_us", "INDEX_EU_US"), ("USDCAD", "fx", "CAD"),
    };

    internal bool V5U { get; }
    internal bool V5R { get; }
    internal bool V5Tel { get; }
    private bool V5Any => V5U || V5R || V5Tel;

    private bool _v5ClassMapCalled;
    private readonly List<string> _v5UnknownBefore = new();
    private readonly List<Dictionary<string, object?>> _v5ClassMapApplied = new();
    private int _v5UnknownAfter;
    /// <summary>Factor U signal-only class (MAJOR-1 option a): consumed ONLY by the Track B confirmation; empty when V5U is off.</summary>
    private readonly Dictionary<string, string> _v5SignalClass = new(StringComparer.Ordinal);
    private readonly Dictionary<string, decimal> _v5Units0 = new(StringComparer.Ordinal);
    private readonly HashSet<string> _v5PartialSeen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _v5Armed = new(StringComparer.Ordinal);
    private long _v5Eligible, _v5Applied, _v5WouldArm, _v5AlreadyTighter, _v5DeferredCrossed, _v5TrackAKeptTighter;

    private static (bool U, bool R, bool Tel) ReadV5(JsonElement cfg, bool pistaA, bool pistaB, bool v3a, bool v3b, bool v4p, bool v4g)
    {
        var u = ReadBool(cfg, ConfigV5ClassMap, "INPUT_EXP_AB_V5_CLASS_MAP_FLAG_INVALID");
        var r = ReadBool(cfg, ConfigV5RemainderBreakEven, "INPUT_EXP_AB_V5_REMAINDER_BE_FLAG_INVALID");
        var tel = ReadBool(cfg, ConfigV5Telemetry, "INPUT_EXP_AB_C1_V5_FLAG_INVALID");
        // fail-closed: U only matters through the Track B confirmation; R acts on the Track A state; V5 is orthogonal to V3/V4
        if (u && !pistaB) throw new Wave2Failure("INPUT_EXP_AB_V5_CLASS_MAP_REQUIRES_PISTA_B");
        if (r && !pistaA) throw new Wave2Failure("INPUT_EXP_AB_V5_REMAINDER_BE_REQUIRES_PISTA_A");
        if ((u || r || tel) && (v3a || v3b || v4p || v4g)) throw new Wave2Failure("INPUT_EXP_AB_V5_EXCLUDES_V3_V4_FACTORS");
        return (u, r, tel || u || r);
    }

    internal static bool IsPreregisteredV5ClassMap(IReadOnlyList<(string Symbol, string AssetClass, string Factor)> map) =>
        map.Count == 9 && map.Select(x => x.Symbol).Distinct(StringComparer.Ordinal).Count() == 9 &&
        map.All(x => x.AssetClass is "fx" or "index_asia" or "index_eu_us" && x.Factor.Length > 0 && !x.Factor.StartsWith("UNKNOWN", StringComparison.Ordinal));

    private static bool V5IsUnknown(string? s)
    {
        var c = (s ?? string.Empty).Trim();
        return c.Length == 0 || string.Equals(c, "unknown", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Class seen by CausalPistaBSignalEngine.Confirm: the Factor U signal-only class when mapped, otherwise the terms class
    /// (exact identity when V5U is off). Sizing / WCL / gap / spread-cap consumers keep reading SymbolTerms.AssetClass.</summary>
    internal string V5SignalClass(string symbol, SymbolTerms t) =>
        _v5SignalClass.TryGetValue(symbol, out var c) ? c : t.AssetClass;

    /// <summary>MAJOR-1 witness: the sizing-layer invariants of one symbol, computed with the SAME functions the run uses.</summary>
    internal static (decimal GapFloorCore, decimal GapFloorW2E, bool AlwaysFloor, decimal C1ClassFloor, PepperstoneAssetClass SpreadCapClass) V5SizingInvariants(string symbol, string sizingAssetClass)
    {
        var prof = new ExpC1CausalGapWindow(sizingAssetClass, symbol).Profile(0L);
        return (CleanSlateCausalGapReserve.GapFloor(sizingAssetClass), Program.GapQ99(new GapState(), sizingAssetClass), prof.AlwaysFloor,
            prof.ClassFloor, Program.MapPepperstoneAssetClass(symbol, sizingAssetClass));
    }

    private static bool V5IsUnknownFactor(string? s) =>
        V5IsUnknown(s) || (s ?? string.Empty).StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Called ONCE right after LoadTerms (before any decision). Identity when every V5 key is off. Telemetry only: records the
    /// symbols that carry an unknown class. Factor U: assigns the preregistered class / factor where (and only where) unknown.
    /// </summary>
    internal void ApplyV5ClassMap(Dictionary<string, SymbolTerms> terms)
    {
        if (!V5Any) return;
        if (terms is null) throw new Wave2Failure("EXP_AB_V5_TERMS_MISSING");
        if (_v5ClassMapCalled) throw new Wave2Failure("EXP_AB_V5_CLASS_MAP_APPLIED_TWICE");
        if (!IsPreregisteredV5ClassMap(V5ClassMap)) throw new Wave2Failure("EXP_AB_V5_CLASS_MAP_NOT_PREREGISTERED");
        _v5ClassMapCalled = true;
        foreach (var kv in terms.OrderBy(k => k.Key, StringComparer.Ordinal))
            if (V5IsUnknown(kv.Value.AssetClass)) _v5UnknownBefore.Add(kv.Key);
        if (V5U)
        {
            foreach (var (sym, cls, factor) in V5ClassMap)
            {
                if (!terms.TryGetValue(sym, out var t)) continue;
                var clsUnknown = V5IsUnknown(t.AssetClass);
                if (!clsUnknown && !string.Equals(t.AssetClass.Trim(), cls, StringComparison.Ordinal)) throw new Wave2Failure("EXP_AB_V5_CLASS_MAP_CONFLICT");
                var facUnknown = V5IsUnknownFactor(t.Factor);
                if (!facUnknown && !string.Equals(t.Factor, factor, StringComparison.Ordinal)) throw new Wave2Failure("EXP_AB_V5_CLASS_MAP_CONFLICT");
                if (!clsUnknown && !facUnknown) continue;
                // MAJOR-1 option (a): the class goes to the Track B confirmation only; SymbolTerms.AssetClass is NOT mutated.
                var fromFactor = t.Factor;
                if (clsUnknown) _v5SignalClass[sym] = cls;
                t.Factor = factor;
                var inv = V5SizingInvariants(sym, t.AssetClass);
                var ctl = V5SizingInvariants(sym, "unknown");
                if (clsUnknown && (inv != ctl || inv.GapFloorCore != Program.UnknownGapFloor || inv.GapFloorW2E != Program.UnknownGapFloor || !inv.AlwaysFloor))
                    throw new Wave2Failure("EXP_AB_V5_SIZING_LAYER_RELAXED");
                _v5ClassMapApplied.Add(new Dictionary<string, object?>
                {
                    ["symbol"] = sym, ["fromAssetClass"] = t.AssetClass, ["toAssetClass"] = cls, ["fromFactor"] = fromFactor, ["toFactor"] = factor,
                    ["signalAssetClass"] = V5SignalClass(sym, t), ["sizingAssetClass"] = t.AssetClass,
                    ["gapFloor"] = inv.GapFloorCore, ["gapFloorWave2Eval"] = inv.GapFloorW2E, ["expC1AlwaysFloor"] = inv.AlwaysFloor,
                    ["expC1ClassFloor"] = inv.C1ClassFloor, ["spreadCapClass"] = inv.SpreadCapClass.ToString(),
                    ["spreadCapClassControl"] = ctl.SpreadCapClass.ToString(),
                });
            }
        }
        _v5UnknownAfter = terms.Count(kv => V5IsUnknown(V5SignalClass(kv.Key, kv.Value)));
        if (V5U && _v5UnknownAfter != 0) throw new Wave2Failure("EXP_AB_V5_UNMAPPED_ASSET_CLASS");
    }

    /// <summary>Units at the first Track A evaluation (before any partial can execute). Observer; identity when V5 is off.</summary>
    private void ObserveV5Units(Position p)
    {
        if (!V5Any) return;
        if (!_v5Units0.ContainsKey(p.Id)) _v5Units0[p.Id] = p.Units;
    }

    /// <summary>Factor R guard: a Track A stop proposal that is not strictly tighter than the V5 remainder stop keeps the tighter
    /// stop in force (never a looser stop). False (= unchanged Track A behaviour) unless Factor R armed this position.</summary>
    private bool V5KeepsTighterStop(Position p, decimal proposedStop)
    {
        if (!V5R || !_v5Armed.Contains(p.Id)) return false;
        if (CausalAsymmetricExitPolicy.IsStrictlyTighter(p.Direction, proposedStop, p.StopPrice)) return false;
        _v5TrackAKeptTighter++;
        return true;
    }

    /// <summary>
    /// Factor R (applied) / R counterfactual (telemetry only): after an executed non-Track-A partial while Track A break-even is
    /// not armed, move the remainder stop to entry +/- costCover (Track A rule-1 expression) once the executable close is beyond it.
    /// The new stop is checked from the next M5 bar only (same contract as Track A).
    /// </summary>
    private void ApplyV5RemainderBreakEven(Position p, CausalAsymmetricExitState next, decimal curPx, decimal costCover)
    {
        if (!V5Any) return;
        if (next.BreakEvenArmed || _v5Armed.Contains(p.Id)) return;
        if (!_v5Units0.TryGetValue(p.Id, out var u0) || p.Units >= u0) return;
        if (_v5PartialSeen.Add(p.Id)) _v5Eligible++;
        var target = p.EntryExec + p.Direction * costCover;
        var crossed = p.Direction > 0 ? curPx <= target : curPx >= target;
        if (crossed) { _v5DeferredCrossed++; return; }
        _v5Armed.Add(p.Id);
        if (!CausalAsymmetricExitPolicy.IsStrictlyTighter(p.Direction, target, p.StopPrice)) { _v5AlreadyTighter++; return; }
        if (!V5R) { _v5WouldArm++; return; }
        p.StopPrice = target;
        _v5Applied++;
    }

    private void AddV5Telemetry(Dictionary<string, object?> t)
    {
        if (!V5Any) return;
        if (!_v5ClassMapCalled) throw new Wave2Failure("EXP_AB_V5_CLASS_MAP_NOT_APPLIED");
        t["v5"] = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab-c1.v5.v1",
            ["scope"] = Scope,
            ["replayCloudParityClaimed"] = false,
            ["passiveTelemetry"] = V5Tel,
            ["factorU_classMapCompletion"] = V5U,
            ["factorR_remainderBreakEven"] = V5R,
            ["preregistration"] = V5Preregistration,
            ["classMap"] = new Dictionary<string, object?>
            {
                ["literals"] = V5ClassMap.Select(x => new Dictionary<string, object?> { ["symbol"] = x.Symbol, ["assetClass"] = x.AssetClass, ["factor"] = x.Factor }).ToList(),
                ["literalsVerified"] = IsPreregisteredV5ClassMap(V5ClassMap),
                ["unknownBeforeMap"] = _v5UnknownBefore.ToList(),
                ["applied"] = _v5ClassMapApplied.ToList(),
                ["unknownAfterMap"] = _v5UnknownAfter,
                ["mode"] = V5U ? "APPLIED" : "OBSERVED",
                ["classScope"] = "SIGNAL_ONLY_CausalPistaBSignalEngine.Confirm_plus_shared_factor",
                ["sizingAssetClassUnchanged"] = true,
                ["sizingLayerRelaxed"] = false,
            },
            ["remainderBreakEven"] = new Dictionary<string, object?>
            {
                ["mode"] = V5R ? "APPLIED" : "COUNTERFACTUAL",
                ["stopRule"] = "entry +/- Track A rule-1 costCover; strictly tighter only; crossed target deferred (rule 3)",
                ["positionsWithExecutedNonTrackAPartialNotArmed"] = _v5Eligible,
                ["applied"] = _v5Applied,
                ["wouldArmCounterfactual"] = _v5WouldArm,
                ["alreadyTighter"] = _v5AlreadyTighter,
                ["deferredCrossedBars"] = _v5DeferredCrossed,
                ["trackAProposalKeptTighterStop"] = _v5TrackAKeptTighter,
            },
        };
    }

    private static void SelfTestV5(Action<bool, string> check, ExpAbProtectionState canonical, long end)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        static Dictionary<string, SymbolTerms> Terms(params (string Sym, string Cls, string Fac)[] xs) =>
            xs.ToDictionary(x => x.Sym, x => new SymbolTerms { Symbol = x.Sym, AssetClass = x.Cls, Factor = x.Fac, Contract = Contract(1000m, 1000m) }, StringComparer.Ordinal);
        const string A = "\"expAbPistaAAsymmetricExit\": true";
        const string B = "\"expAbPistaBSignalEngine\": true";
        const string U = "\"expAbV5ClassMapCompletion\": true";
        const string R = "\"expAbV5RemainderBreakEven\": true";
        const string Tl = "\"expAbC1V5PassiveTelemetry\": true";
        var none = new List<ClosedCycle>();
        static ExpAbFlags PV(string json) { var f = P(json); f.ApplyV5ClassMap(new Dictionary<string, SymbolTerms>(StringComparer.Ordinal)); return f; } // Program.cs wiring: map applied once at load

        // 1. default OFF identity (terms untouched, no v5 key) + invalid / unsupported combinations fail closed
        var off = P("{" + A + ", " + B + "}");
        var tOff = Terms(("AUDUSD", "unknown", "UNKNOWN_AUDUSD"));
        off.ApplyV5ClassMap(tOff);
        var offTel = off.Telemetry(end, none, canonical);
        check(!off.V5U && !off.V5R && !off.V5Tel && tOff["AUDUSD"].AssetClass == "unknown" && tOff["AUDUSD"].Factor == "UNKNOWN_AUDUSD" &&
              !off._v5ClassMapCalled && !offTel.ContainsKey("v5") &&
              Fails(() => P("{" + U + "}"), "INPUT_EXP_AB_V5_CLASS_MAP_REQUIRES_PISTA_B") &&
              Fails(() => P("{" + R + "}"), "INPUT_EXP_AB_V5_REMAINDER_BE_REQUIRES_PISTA_A") &&
              Fails(() => P("{" + A + ", " + B + ", " + U + ", \"expAbV3ClassFamilyHorizonPooling\": true}"), "INPUT_EXP_AB_V5_EXCLUDES_V3_V4_FACTORS") &&
              Fails(() => P("{" + A + ", " + B + ", " + R + ", \"expAbV3B2MultiHorizon\": true}"), "INPUT_EXP_AB_V5_EXCLUDES_V3_V4_FACTORS") &&
              Fails(() => P("{" + A + ", " + B + ", " + Tl + ", \"expAbV4RejectVolCapClippedEntries\": true}"), "INPUT_EXP_AB_V5_EXCLUDES_V3_V4_FACTORS") &&
              Fails(() => P("{" + B + ", \"expAbV5ClassMapCompletion\": \"true\"}"), "INPUT_EXP_AB_V5_CLASS_MAP_FLAG_INVALID") &&
              Fails(() => P("{" + A + ", \"expAbV5RemainderBreakEven\": 1}"), "INPUT_EXP_AB_V5_REMAINDER_BE_FLAG_INVALID") &&
              Fails(() => P("{\"expAbC1V5PassiveTelemetry\": \"yes\"}"), "INPUT_EXP_AB_C1_V5_FLAG_INVALID") &&
              IsPreregisteredV5ClassMap(V5ClassMap) &&
              !IsPreregisteredV5ClassMap(V5ClassMap.Take(8).ToList()) &&
              !IsPreregisteredV5ClassMap(V5ClassMap.Select(x => x.Symbol == "USDCAD" ? (x.Symbol, "unknown", x.Factor) : x).ToList()),
            "EXPABC1V5_W2E_DEFAULT_OFF_IDENTITY_AND_INVALID_FLAGS_FAIL_CLOSED");

        // 2. Factor U: only unknown classes are mapped; conflicts and residual unknown classes fail closed; telemetry-only observes
        var on = P("{" + A + ", " + B + ", " + U + "}");
        var tOn = Terms(("AUDUSD", "unknown", "UNKNOWN_AUDUSD"), ("US30", "unknown", "UNKNOWN_US30"), ("EURUSD", "fx", "USD"), ("AAPL.US", "equity", "EQUITY"));
        on.ApplyV5ClassMap(tOn);
        var onTel = (Dictionary<string, object?>)on.Telemetry(end, none, canonical)["v5"]!;
        var cm = (Dictionary<string, object?>)onTel["classMap"]!;
        var tel = P("{" + B + ", " + Tl + "}");
        var tTel = Terms(("AUDUSD", "unknown", "UNKNOWN_AUDUSD"));
        tel.ApplyV5ClassMap(tTel);
        var telCm = (Dictionary<string, object?>)((Dictionary<string, object?>)tel.Telemetry(end, none, canonical)["v5"]!)["classMap"]!;
        check(on.V5U && on.V5Tel && tOn["AUDUSD"].AssetClass == "unknown" && on.V5SignalClass("AUDUSD", tOn["AUDUSD"]) == "fx" && tOn["AUDUSD"].Factor == "USD" &&
              tOn["US30"].AssetClass == "unknown" && on.V5SignalClass("US30", tOn["US30"]) == "index_eu_us" &&
              tOn["US30"].Factor == "INDEX_EU_US" && tOn["EURUSD"].AssetClass == "fx" && on.V5SignalClass("EURUSD", tOn["EURUSD"]) == "fx" && off.V5SignalClass("AUDUSD", tOff["AUDUSD"]) == "unknown" && tOn["AAPL.US"].Factor == "EQUITY" &&
              ((List<Dictionary<string, object?>>)cm["applied"]!).Count == 2 && (int)cm["unknownAfterMap"]! == 0 &&
              ((List<string>)cm["unknownBeforeMap"]!).SequenceEqual(new[] { "AUDUSD", "US30" }) &&
              Fails(() => P("{" + A + ", " + B + ", " + U + "}").ApplyV5ClassMap(Terms(("AUDUSD", "equity", "EQUITY"))), "EXP_AB_V5_CLASS_MAP_CONFLICT") &&
              Fails(() => P("{" + A + ", " + B + ", " + U + "}").ApplyV5ClassMap(Terms(("NZDJPY", "unknown", "USD"))), "EXP_AB_V5_CLASS_MAP_CONFLICT") &&
              Fails(() => P("{" + A + ", " + B + ", " + U + "}").ApplyV5ClassMap(Terms(("ZZZ", "unknown", "UNKNOWN_ZZZ"))), "EXP_AB_V5_UNMAPPED_ASSET_CLASS") &&
              Fails(() => { var x = P("{" + B + ", " + U + "}"); var tt = Terms(("AUDUSD", "fx", "USD")); x.ApplyV5ClassMap(tt); x.ApplyV5ClassMap(tt); }, "EXP_AB_V5_CLASS_MAP_APPLIED_TWICE") &&
              Fails(() => P("{" + B + ", " + U + "}").Telemetry(end, none, canonical), "EXP_AB_V5_CLASS_MAP_NOT_APPLIED") &&
              tTel["AUDUSD"].AssetClass == "unknown" && (string)telCm["mode"]! == "OBSERVED" && (int)telCm["unknownAfterMap"]! == 1,
            "EXPABC1V5_W2E_FACTOR_U_CLASS_MAP_ONLY_UNKNOWN_FAIL_CLOSED");

        // 3. Root cause, mechanically: the REAL Track B engine emits NOTHING for an fx B2 breakout whose class is "unknown"
        //    (confirmation FeedAbsent, fail-closed) and exactly one candidate once the ex-ante class "fx" is known.
        static (int Emitted, int FeedAbsent) LastStep(string cls)
        {
            var eng = new CausalPistaBSignalEngine(CausalPistaBConfig.Preregistered);
            var px = 1m; var t = 1_700_000_000_000L / 3_600_000L * 3_600_000L; CausalPistaBSignalSet? last = null;
            for (var i = 0; i < 270; i++) { px *= 1m + (i % 2 == 0 ? 0.005m : -0.005m); t += 3_600_000L; last = eng.OnTimestampClosed(t, new[] { new CausalRlsH1Bar("AUDUSD", t - 3_600_000L, t, Math.Round(px, 6), Math.Round(px, 6) + 0.00001m, Math.Round(px, 6) - 0.00001m, Math.Round(px, 6), 0d, 0d) }, _ => cls); }
            for (var j = 0; j < 29; j++) { px *= 1m + (j % 2 == 0 ? 0.0002m : -0.0002m); t += 3_600_000L; last = eng.OnTimestampClosed(t, new[] { new CausalRlsH1Bar("AUDUSD", t - 3_600_000L, t, Math.Round(px, 6), Math.Round(px, 6) + 0.00001m, Math.Round(px, 6) - 0.00001m, Math.Round(px, 6), 0d, 0d) }, _ => cls); }
            var c = Math.Round(px * 1.05m, 6); t += 3_600_000L;
            last = eng.OnTimestampClosed(t, new[] { new CausalRlsH1Bar("AUDUSD", t - 3_600_000L, t, c, c + 0.00001m, c - 0.00001m, c, 0d, 0d) }, _ => cls);
            return (last!.B2Emitted, last.B2RejectedFeedAbsent);
        }
        var unk = LastStep("unknown"); var fx = LastStep("fx");
        // Same mechanics with the preregistered US500 equity/index confirmation feed present (same path -> same 24 h sign): returns
        // the B2 events of the probed symbol and the FeedAbsent count (index classes require US500; an unknown class has no feed).
        static (int Emitted, int FeedAbsent) LastStepWithUs500(string cls)
        {
            var eng = new CausalPistaBSignalEngine(CausalPistaBConfig.Preregistered);
            var px = 1m; var t = 1_700_000_000_000L / 3_600_000L * 3_600_000L; CausalPistaBSignalSet? last = null;
            IReadOnlyList<CausalRlsH1Bar> Bars(decimal p, long tt) { var r = Math.Round(p, 6); return new[] {
                new CausalRlsH1Bar("AUDUSD", tt - 3_600_000L, tt, r, r + 0.00001m, r - 0.00001m, r, 0d, 0d),
                new CausalRlsH1Bar("US500", tt - 3_600_000L, tt, r, r + 0.00001m, r - 0.00001m, r, 0d, 0d) }; }
            string Cls(string s) => s == "US500" ? "index_eu_us" : cls;
            for (var i = 0; i < 270; i++) { px *= 1m + (i % 2 == 0 ? 0.005m : -0.005m); t += 3_600_000L; last = eng.OnTimestampClosed(t, Bars(px, t), Cls); }
            for (var j = 0; j < 29; j++) { px *= 1m + (j % 2 == 0 ? 0.0002m : -0.0002m); t += 3_600_000L; last = eng.OnTimestampClosed(t, Bars(px, t), Cls); }
            t += 3_600_000L;
            last = eng.OnTimestampClosed(t, Bars(px * 1.05m, t), Cls);
            return (last!.Signals.Count(x => x.Symbol == "AUDUSD" && x.FamilyId == CausalPistaBSignalEngine.FamilyB2), last.B2RejectedFeedAbsent);
        }
        check(unk.Emitted == 0 && unk.FeedAbsent == 1 && fx.Emitted == 1 && fx.FeedAbsent == 0,
            $"EXPABC1V5_W2E_ROOT_CAUSE_UNKNOWN_CLASS_SILENCES_B2 (unknown emitted {unk.Emitted} absent {unk.FeedAbsent}; fx emitted {fx.Emitted})");

        // 3b. Audit R1 MAJOR-1 option (a): for ALL 9 Factor U symbols the sizing / WCL / gap layer is EXACTLY the control's
        //     (GapFloor 0.030, EXP-C1 AlwaysFloor true, spread-cap class unchanged - AUS200 stays FxMinorOrCross) while the Track B
        //     confirmation sees the mapped class (B2 emits, no FeedAbsent) and the shared factor is applied.
        var u9 = P("{" + A + ", " + B + ", " + U + "}");
        var t9 = Terms(V5ClassMap.Select(x => (x.Symbol, "unknown", "UNKNOWN_" + x.Symbol)).ToArray());
        u9.ApplyV5ClassMap(t9);
        var c9 = P("{}");
        var t9c = Terms(V5ClassMap.Select(x => (x.Symbol, "unknown", "UNKNOWN_" + x.Symbol)).ToArray());
        c9.ApplyV5ClassMap(t9c);
        var bad9 = new List<string>();
        foreach (var (sym9, cls9, fac9) in V5ClassMap)
        {
            var on9 = V5SizingInvariants(sym9, t9[sym9].AssetClass);
            var ctl9 = V5SizingInvariants(sym9, t9c[sym9].AssetClass);
            var sig9 = LastStepWithUs500(u9.V5SignalClass(sym9, t9[sym9]));
            var sig9c = LastStepWithUs500(c9.V5SignalClass(sym9, t9c[sym9]));
            var ok9 = t9[sym9].AssetClass == "unknown" && on9 == ctl9 && on9.GapFloorCore == 0.030m && on9.GapFloorW2E == 0.030m &&
                      on9.C1ClassFloor == 0.030m && on9.AlwaysFloor && on9.SpreadCapClass == Program.MapPepperstoneAssetClass(sym9, "unknown") &&
                      u9.V5SignalClass(sym9, t9[sym9]) == cls9 && c9.V5SignalClass(sym9, t9c[sym9]) == "unknown" &&
                      t9[sym9].Factor == fac9 && t9c[sym9].Factor == "UNKNOWN_" + sym9 && sig9.Emitted == 1 && sig9.FeedAbsent == 0 && sig9c.Emitted == 0 && sig9c.FeedAbsent == 1;
            if (!ok9) bad9.Add($"{sym9}:gap {on9.GapFloorCore}/{on9.GapFloorW2E} always {on9.AlwaysFloor} spread {on9.SpreadCapClass} sig {u9.V5SignalClass(sym9, t9[sym9])} b2 {sig9.Emitted}/{sig9.FeedAbsent} ctl {sig9c.Emitted}/{sig9c.FeedAbsent}");
        }
        var applied9 = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)((Dictionary<string, object?>)u9.Telemetry(end, none, canonical)["v5"]!)["classMap"]!)["applied"]!;
        check(bad9.Count == 0 && applied9.Count == 9 && applied9.All(a => (decimal)a["gapFloor"]! == 0.030m && (bool)a["expC1AlwaysFloor"]! &&
                  (string)a["sizingAssetClass"]! == "unknown" && Equals(a["spreadCapClass"], a["spreadCapClassControl"])) &&
              Program.MapPepperstoneAssetClass("AUS200", t9["AUS200"].AssetClass) == PepperstoneAssetClass.FxMinorOrCross,
            "EXPABC1V5_W2E_FACTOR_U_SIZING_LAYER_IDENTICAL_TO_CONTROL_ALL_9 (" + string.Join("; ", bad9) + ")");

        // 4. Factor R mechanics (long): no action before a partial; after an executed non-Track-A partial the remainder stop moves
        //    to entry + C once the close is beyond it (crossed -> deferred); never looser; a later Track A proposal that is not
        //    strictly tighter keeps the V5 stop (no failure); telemetry-only leaves the stop untouched (decision-neutral).
        var st = new SymbolTerms { Symbol = "SYN", Contract = Contract(1000m, 1000m) };
        var pend = new List<(Position Pos, ActivePositionDecision Decision)>();
        (decimal S1, decimal S2, decimal S3, decimal S4, bool Mono, ExpAbFlags F) RunLong(string json)
        {
            var f = PV(json);
            var p = new Position { Id = "R1", Symbol = "SYN", Direction = 1, Units = 2000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
            var stops = new List<decimal>();
            f.ApplyPistaA(p, st, new H1Bar { Symbol = "SYN", BidC = 100.2m, AskC = 100.22m }, 0m, 0m, 1m, pend); stops.Add(p.StopPrice);
            p.Units = 1000m; p.BarsHeld = 2; // executed legacy partial (50%)
            f.ApplyPistaA(p, st, new H1Bar { Symbol = "SYN", BidC = 99.9m, AskC = 99.92m }, 0m, 0m, 1m, pend); stops.Add(p.StopPrice);
            p.BarsHeld = 3;
            f.ApplyPistaA(p, st, new H1Bar { Symbol = "SYN", BidC = 100.4m, AskC = 100.42m }, 0m, 0m, 1m, pend); stops.Add(p.StopPrice);
            p.BarsHeld = 4;
            f.ApplyPistaA(p, st, new H1Bar { Symbol = "SYN", BidC = 101.05m, AskC = 101.07m }, 0m, 0m, 1m, pend); stops.Add(p.StopPrice);
            var mono = stops.Zip(stops.Skip(1)).All(z => z.Second >= z.First);
            return (stops[0], stops[1], stops[2], stops[3], mono, f);
        }
        var rOn = RunLong("{" + A + ", " + R + "}");
        var rTel = RunLong("{" + A + ", " + Tl + "}");
        var rOff = RunLong("{" + A + "}");
        var rbOn = (Dictionary<string, object?>)((Dictionary<string, object?>)rOn.F.Telemetry(end, none, canonical)["v5"]!)["remainderBreakEven"]!;
        var rbTel = (Dictionary<string, object?>)((Dictionary<string, object?>)rTel.F.Telemetry(end, none, canonical)["v5"]!)["remainderBreakEven"]!;
        check(rOn.S1 == 99m && rOn.S2 == 99m && rOn.S3 == 100m && rOn.S4 >= 100m && rOn.Mono &&
              (long)rbOn["applied"]! == 1 && (long)rbOn["deferredCrossedBars"]! == 1 && (long)rbOn["positionsWithExecutedNonTrackAPartialNotArmed"]! == 1 &&
              (string)rbOn["mode"]! == "APPLIED" &&
              rTel.S1 == rOff.S1 && rTel.S2 == rOff.S2 && rTel.S3 == rOff.S3 && rTel.S4 == rOff.S4 && rTel.S3 == 99m &&
              (long)rbTel["applied"]! == 0 && (long)rbTel["wouldArmCounterfactual"]! == 1 && (string)rbTel["mode"]! == "COUNTERFACTUAL",
            $"EXPABC1V5_W2E_FACTOR_R_REMAINDER_BREAK_EVEN_LONG (stops {rOn.S1}/{rOn.S2}/{rOn.S3}/{rOn.S4}, off {rOff.S3}/{rOff.S4})");

        // 5. Factor R vs Track A at 1*D0: Track A arms entry + C = 100, NOT strictly tighter than the V5 stop 100 -> the V5 stop is
        //    kept (counted) instead of EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED; without R the same external stop still fails closed.
        var g = PV("{" + A + ", " + R + "}");
        var q = new Position { Id = "R2", Symbol = "SYN", Direction = 1, Units = 2000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
        g.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = 100.2m, AskC = 100.22m }, 0m, 0m, 1m, pend);
        q.Units = 1000m; q.BarsHeld = 2;
        g.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = 100.5m, AskC = 100.52m }, 0m, 0m, 1m, pend);
        var v5Stop = q.StopPrice;
        q.BarsHeld = 3;
        var kept = !Fails(() => g.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = 101.0m, AskC = 101.02m }, 0m, 0m, 1m, pend), "EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED");
        var rbG = (Dictionary<string, object?>)((Dictionary<string, object?>)g.Telemetry(end, none, canonical)["v5"]!)["remainderBreakEven"]!;
        var plain = P("{" + A + "}");
        var q2 = new Position { Id = "R3", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
        plain.ApplyPistaA(q2, st, new H1Bar { Symbol = "SYN", BidC = 100.2m, AskC = 100.22m }, 0m, 0m, 1m, pend);
        q2.StopPrice = 100m; q2.BarsHeld = 2;
        var plainRefused = Fails(() => plain.ApplyPistaA(q2, st, new H1Bar { Symbol = "SYN", BidC = 101.0m, AskC = 101.02m }, 0m, 0m, 1m, pend), "EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED");
        check(v5Stop == 100m && kept && q.StopPrice >= 100m && (long)rbG["trackAProposalKeptTighterStop"]! >= 1 && plainRefused,
            $"EXPABC1V5_W2E_FACTOR_R_KEEPS_TIGHTER_STOP_VS_TRACK_A (v5 {v5Stop}, after {q.StopPrice})");

        // 6. Factor R (short) mirror + Track A's own rule-5 partial (break-even armed) is never touched by V5
        var s = PV("{" + A + ", " + R + "}");
        var sp = new Position { Id = "R4", Symbol = "SYN", Direction = -1, Units = 2000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 101m, Horizon = 24, BarsHeld = 1 };
        s.ApplyPistaA(sp, st, new H1Bar { Symbol = "SYN", BidC = 99.78m, AskC = 99.8m }, 0m, 0m, 1m, pend);
        sp.Units = 1000m; sp.BarsHeld = 2;
        s.ApplyPistaA(sp, st, new H1Bar { Symbol = "SYN", BidC = 99.58m, AskC = 99.6m }, 0m, 0m, 1m, pend);
        var shortStop = sp.StopPrice;
        var ta = PV("{" + A + ", " + R + "}");
        var tp = new Position { Id = "R5", Symbol = "SYN", Direction = 1, Units = 2000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
        var pend5 = new List<(Position Pos, ActivePositionDecision Decision)>();
        ta.ApplyPistaA(tp, st, new H1Bar { Symbol = "SYN", BidC = 101.05m, AskC = 101.07m }, 0m, 0m, 1m, pend5); // Track A arms BE + rule-5 partial
        tp.Units = 1000m; tp.BarsHeld = 2;
        ta.ApplyPistaA(tp, st, new H1Bar { Symbol = "SYN", BidC = 101.1m, AskC = 101.12m }, 0m, 0m, 1m, pend5);
        var rbTa = (Dictionary<string, object?>)((Dictionary<string, object?>)ta.Telemetry(end, none, canonical)["v5"]!)["remainderBreakEven"]!;
        check(shortStop == 100m && pend5.Count >= 1 && (long)rbTa["applied"]! == 0 && (long)rbTa["positionsWithExecutedNonTrackAPartialNotArmed"]! == 0,
            $"EXPABC1V5_W2E_FACTOR_R_SHORT_AND_TRACK_A_PARTIAL_UNTOUCHED (short stop {shortStop}, trackA pending {pend5.Count})");
    }
}
