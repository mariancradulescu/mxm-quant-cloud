using System.Globalization;
using System.Text.Json;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-AB 2x2 factorial (OPT-IN, default OFF). Config keys (booleans; any other JSON type fails closed):
///  - "expAbPassiveTelemetry": decision-neutral telemetry only (dynamic monetary roles, MFE/giveback on executed positions);
///  - "expAbPistaAAsymmetricExit": Track A, causal asymmetric exit (Mxm.Core CausalAsymmetricExitPolicy) - decision-changing;
///  - "expAbPistaBSignalEngine": Track B, B1+B2 causal engines (Mxm.Core CausalPistaBSignalEngine) replace CompactAlpha H1
///    as the ENTRY signal source; tradability = canonical UniversePartition at E_t - decision-changing.
/// SCOPE: DEV_WAVE2EVAL_ONLY (IA-1287-M1/M2/M3). Track A and Track B are wired ONLY here (Dev evaluator). Mxm.Replay and Mxm.Cloud
/// are untouched (identical to main 1e67efaf) and NO Replay/Cloud parity is claimed; a port happens later and only for a
/// mechanism that passes the preregistered Dev economic gates.
/// Protection flags in the telemetry are observed from the real runtime configuration (Mxm.Core ExpAbProtectionObserver),
/// never literals (IA-1287-m4); Track A/B parameters are validated against the preregistered literals (fail-closed).
/// When every key is absent or false every method is an exact identity (no state, no telemetry key), so native_summary.json,
/// decisionDigestSha256, cycles.csv and equity_daily.csv stay byte-identical to main. Track B signals go through the SAME
/// pipeline (ranker, calibrator, XIX-A, breaker, DD throttle, two-tier caps, allocator, costs) as CompactAlpha candidates.
/// Economic verdict: UNDEMONSTRATED.
/// </summary>
internal sealed partial class ExpAbFlags
{
    internal const string ConfigPassive = "expAbPassiveTelemetry";
    internal const string ConfigPistaA = "expAbPistaAAsymmetricExit";
    internal const string ConfigPistaB = "expAbPistaBSignalEngine";
    // EXP-AB+C1 combined Dev profile (opt-in, default OFF): passive symbol x exit-month x exit-reason aggregates. Observer only.
    internal const string ConfigCombined = "expAbC1CombinedPassiveTelemetry";
    // EXP-AB+C1 V1/V2 time-stop ablation (opt-in, default OFF): rule-4 mode "Standard" (default) | "Disabled" (V1) | "AdverseOnly" (V2).
    internal const string ConfigTimeStopMode = "expAbPistaATimeStopMode";
    // EXP-AB+C1 V1/V2 passive telemetry (opt-in, default OFF): implies the combined passive telemetry and adds
    // symbol x exit-month x exit-reason x family/horizon, the rule-4 evaluation state and the FloorGuard event context.
    internal const string ConfigV1V2 = "expAbC1V1V2PassiveTelemetry";
    // EXP-AB+C1 V3 (opt-in, default OFF; ExpAbV3.cs): Factor A class x family x horizon pooled soft-demote (OR rule), Factor B
    // B2 multi-horizon {8, 12, 24}, and the V3 passive telemetry (implies the V1/V2 passive telemetry). Booleans only (fail-closed).
    internal const string ConfigV3ClassPooling = "expAbV3ClassFamilyHorizonPooling";
    internal const string ConfigV3B2MultiHorizon = "expAbV3B2MultiHorizon";
    internal const string ConfigV3Telemetry = "expAbC1V3PassiveTelemetry";
    internal const string Scope = "DEV_WAVE2EVAL_ONLY";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal bool Passive { get; }
    internal bool PistaA { get; }
    internal bool PistaB { get; }
    internal bool Combined { get; }
    internal bool V1V2 { get; }
    internal CausalAsymmetricTimeStopMode TimeStopMode { get; }
    internal bool V3A { get; }
    internal bool V3B { get; }
    internal bool V3Tel { get; }
    internal bool Enabled => Passive || PistaA || PistaB || Combined || V1V2 || V3A || V3B || V3Tel || V4P || V4G || V4Tel || V5U || V5R || V5Tel || V6Q || V6P || V6Tel;

    private readonly CausalAsymmetricExitConfig _aCfg = CausalAsymmetricExitConfig.Preregistered;
    private readonly Dictionary<string, CausalAsymmetricExitState> _aState = new(StringComparer.Ordinal);
    private readonly CausalPistaBSignalEngine? _bEngine;
    private readonly DynamicMonetaryRoleTracker _roles = new();
    // MFE bookkeeping (executable H1 close, same definition in every arm)
    private readonly Dictionary<string, (int Dir, decimal Entry, decimal Best, long EntryMs)> _mfe = new(StringComparer.Ordinal);

    private long _aEvaluations, _aStopTightenings, _aBreakEvenArmed, _aDeferredCrossed, _aPartialDecisions, _aTimeStopDecisions, _aInitMismatchSkipped, _aInvalid;
    private long _bSteps, _bB1, _bB2, _bRejConf, _bRejStale, _bFeedAbsent, _bAbstainExp, _bTradablePassed, _bInformationalDropped, _bExcludedDropped;
    private readonly SortedDictionary<string, long[]> _bByMonth = new(StringComparer.Ordinal); // [B1 emitted, B2 emitted, tradable passed, informational dropped]
    private readonly SortedDictionary<string, long[]> _bBySymbol = new(StringComparer.Ordinal); // [emitted, tradable passed, informational dropped]

    // passive V1/V2 observers (never read by any decision path)
    private readonly Dictionary<string, string> _familyById = new(StringComparer.Ordinal);
    private readonly List<Dictionary<string, object?>> _rule4 = new();
    private readonly List<Dictionary<string, object?>> _floorGuard = new();
    private long _rule4Applied, _rule4Suppressed, _rule4PreemptedByPartial;

    private ExpAbFlags(bool passive, bool a, bool b, bool combined = false, bool v1v2 = false,
        CausalAsymmetricTimeStopMode mode = CausalAsymmetricTimeStopMode.Standard, bool v3a = false, bool v3b = false, bool v3tel = false,
        bool v4p = false, bool v4g = false, bool v4tel = false, bool v5u = false, bool v5r = false, bool v5tel = false,
        bool v6q = false, bool v6p = false, bool v6tel = false)
    {
        V6Q = v6q;
        V6P = v6p;
        V6Tel = v6tel || v6q || v6p; // the V6 factor arms always carry the V6 passive telemetry
        _v6Pool = V6Tel ? NewV6Pool() : null; // V6 class pool: Core default adapter configuration (no new parameter); null when V6 is off
        V5U = v5u;
        V5R = v5r;
        V5Tel = v5tel || v5u || v5r; // the V5 factor arms always carry the V5 passive telemetry
        V4P = v4p;
        V4G = v4g;
        V4Tel = v4tel;
        v3tel = v3tel || v4tel; // the V4 profile always carries the V3 passive telemetry
        V3A = v3a;
        V3B = v3b;
        V3Tel = v3tel;
        V1V2 = v1v2 || v3tel; // the V3 profile always carries the V1/V2 passive telemetry
        TimeStopMode = mode;
        Combined = combined || v1v2; // the V1/V2 profile always carries the combined passive telemetry
        Passive = passive || Combined; // the combined profile always carries the decision-neutral passive telemetry
        PistaA = a;
        PistaB = b;
        if (a) ValidatePistaAConfig(_aCfg);
        var bCfg = v3b ? CausalPistaBConfig.PreregisteredV3B2MultiHorizon : CausalPistaBConfig.Preregistered;
        if (b && v3b) ValidatePistaBV3Config(bCfg);
        else if (b) ValidatePistaBConfig(bCfg);
        _bEngine = b ? new CausalPistaBSignalEngine(bCfg) : null;
        // V3 Factor A pool: SAME configuration as the per-symbol Wave2Eval adapter (new CausalUnitEconomicsAdapter() = Core defaults)
        // V4 Factor P: the pool keeps its evidence at cooldown expiry (Core persistent-evidence probe); default false = V3 identity
        _classPool = v3a || v3tel ? new CausalClassPooledAdapterDemotion(new CausalUnitEconomicsAdapterConfig(), v4p) : null;
    }

    /// <summary>IA-1287-m4: Track A parameters must equal the preregistered literals (fail-closed).</summary>
    internal static void ValidatePistaAConfig(CausalAsymmetricExitConfig c)
    {
        if (!CausalAsymmetricExitConfig.IsValid(c) || c.BreakEvenTriggerD0Multiple != 1.0m || c.ChandelierD0Multiple != 1.0m ||
            c.TimeStopHorizonFraction != 0.5m || c.TimeStopMinProgressD0Multiple != 0.5m || c.PartialReduceFraction != 0.5m)
            throw new Wave2Failure("EXP_AB_PISTA_A_PARAMETERS_NOT_PREREGISTERED");
    }

    /// <summary>IA-1287-m4: every Track B (B1/B2/confirmation/stop) parameter must equal the preregistered literals (fail-closed).</summary>
    internal static void ValidatePistaBConfig(CausalPistaBConfig c)
    {
        if (!CausalPistaBConfig.IsPreregistered(c)) throw new Wave2Failure("EXP_AB_PISTA_B_PARAMETERS_NOT_PREREGISTERED");
    }

    /// <summary>OOS fail-closed guard: no executed exit may lie after the Dev window end (END_OF_WINDOW marks are at the end).</summary>
    internal static void AssertNoExitAfterWindowEnd(long windowEndMs, IReadOnlyList<ClosedCycle> closed)
    {
        foreach (var c in closed)
            if (c.ExitMs > windowEndMs && c.ExitReason != "END_OF_WINDOW") throw new Wave2Failure("EXP_AB_EXIT_AFTER_WINDOW_END");
    }

    private static bool ReadBool(JsonElement cfg, string key, string failure)
    {
        if (cfg.ValueKind != JsonValueKind.Object || !cfg.TryGetProperty(key, out var v)) return false;
        if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure(failure);
        return v.GetBoolean();
    }

    internal static ExpAbFlags Parse(JsonElement cfg)
    {
        var a = ReadBool(cfg, ConfigPistaA, "INPUT_EXP_AB_PISTA_A_FLAG_INVALID");
        var mode = ReadTimeStopMode(cfg);
        // fail-closed: a non-standard rule-4 mode without Track A would be silently ignored
        if (mode != CausalAsymmetricTimeStopMode.Standard && !a) throw new Wave2Failure("INPUT_EXP_AB_TIME_STOP_MODE_REQUIRES_PISTA_A");
        var passive = ReadBool(cfg, ConfigPassive, "INPUT_EXP_AB_PASSIVE_FLAG_INVALID");
        var b = ReadBool(cfg, ConfigPistaB, "INPUT_EXP_AB_PISTA_B_FLAG_INVALID");
        var combined = ReadBool(cfg, ConfigCombined, "INPUT_EXP_AB_C1_COMBINED_FLAG_INVALID");
        var v1v2 = ReadBool(cfg, ConfigV1V2, "INPUT_EXP_AB_C1_V1V2_FLAG_INVALID");
        var (v3a, v3b, v3tel) = ReadV3(cfg, b);
        var (v4p, v4g, v4tel) = ReadV4(cfg, b, v3a, v3b);
        var (v5u, v5r, v5tel) = ReadV5(cfg, a, b, v3a, v3b, v4p, v4g);
        var (v6q, v6p, v6tel) = ReadV6(cfg, b, v3a, v3b, v3tel, v4p, v4g, v4tel, v5r);
        return new ExpAbFlags(passive, a, b, combined, v1v2, mode, v3a, v3b, v3tel, v4p, v4g, v4tel, v5u, v5r, v5tel, v6q, v6p, v6tel);
    }

    /// <summary>Absent -> Standard. Only the exact strings "Standard", "Disabled", "AdverseOnly" are accepted (fail-closed).</summary>
    internal static CausalAsymmetricTimeStopMode ReadTimeStopMode(JsonElement cfg)
    {
        if (cfg.ValueKind != JsonValueKind.Object || !cfg.TryGetProperty(ConfigTimeStopMode, out var v)) return CausalAsymmetricTimeStopMode.Standard;
        if (v.ValueKind != JsonValueKind.String) throw new Wave2Failure("INPUT_EXP_AB_TIME_STOP_MODE_INVALID");
        return v.GetString() switch
        {
            "Standard" => CausalAsymmetricTimeStopMode.Standard,
            "Disabled" => CausalAsymmetricTimeStopMode.Disabled,
            "AdverseOnly" => CausalAsymmetricTimeStopMode.AdverseOnly,
            _ => throw new Wave2Failure("INPUT_EXP_AB_TIME_STOP_MODE_INVALID"),
        };
    }

    internal static string ModeName(CausalAsymmetricTimeStopMode m) => m switch
    {
        CausalAsymmetricTimeStopMode.Disabled => "Disabled",
        CausalAsymmetricTimeStopMode.AdverseOnly => "AdverseOnly",
        _ => "Standard",
    };

    private static string Month(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM", Inv);

    private static long[] Row(SortedDictionary<string, long[]> d, string k, int n)
    {
        if (!d.TryGetValue(k, out var r)) d[k] = r = new long[n];
        return r;
    }

    /// <summary>
    /// Track B entry/management signal source (identity when off). Called once per closed H1 in executive mode, after the
    /// executive authority computed the canonical partition at E_t. Roles are observed whenever EXP-AB is enabled.
    /// </summary>
    internal (IReadOnlyList<CausalRlsSignalCandidate> Entry, IReadOnlyList<CausalRlsSignalCandidate> Management) PistaBSignals(
        long closeTime, IEnumerable<H1Bar> closedBars, Dictionary<string, SymbolTerms> terms, UniversePartition partition,
        IReadOnlyList<CausalRlsSignalCandidate> entry, IReadOnlyList<CausalRlsSignalCandidate> management)
    {
        if (!Enabled) return (entry, management);
        _roles.Observe(closeTime, partition);
        if (_bEngine is null) return (entry, management);
        var bars = closedBars.OrderBy(b => b.Symbol, StringComparer.Ordinal).Select(b => new CausalRlsH1Bar(
            b.Symbol, b.OpenMs, b.OpenMs + 3_600_000L, (b.BidO + b.AskO) / 2m, (b.BidH + b.AskH) / 2m, (b.BidL + b.AskL) / 2m, b.MidC, 0d, 0d)).ToList();
        if (V3A) AssertV3ClassMapping(terms); // V3 Factor A: every tradable roster symbol must carry an ex-ante asset class (fail-closed)
        if (V3Tel) ObserveV3Bars(closeTime, bars);
        // V5 Factor U (MAJOR-1 option a): the mapped class reaches ONLY the Track B confirmation; identity (= t.AssetClass) when V5U is off
        var set = _bEngine.OnTimestampClosed(closeTime, bars, s => terms.TryGetValue(s, out var t) ? V5SignalClass(s, t) : string.Empty);
        ObserveV4Geometry(closeTime, set); // V4: stop geometry for Factor G / V4 telemetry (identity when V4 is off)
        _bSteps++;
        _bB2Events += set.B2EmittedEvents;
        _bB1 += set.B1Emitted; _bB2 += set.B2Emitted; _bRejConf += set.B2RejectedByConfirmation; _bRejStale += set.B2RejectedStaleConfirmation;
        _bFeedAbsent += set.B2RejectedFeedAbsent; _bAbstainExp += set.B2AbstainExpansion;
        var m = Row(_bByMonth, Month(closeTime), 4);
        m[0] += set.B1Emitted; m[1] += set.B2Emitted;
        var tradable = new List<CausalRlsSignalCandidate>(set.Signals.Count);
        foreach (var s in set.Signals)
        {
            var sr = Row(_bBySymbol, s.Symbol, 3);
            sr[0]++;
            if (terms.TryGetValue(s.Symbol, out var st) && st.Exclusion is not null) { _bExcludedDropped++; continue; }
            if (!partition.IsExecutable(s.Symbol)) { _bInformationalDropped++; m[3]++; sr[2]++; continue; } // INFORMATIONAL_ONLY: never an order
            tradable.Add(s);
            _bTradablePassed++; m[2]++; sr[1]++;
            if (V3Tel && s.FamilyId == CausalPistaBSignalEngine.FamilyB2) ObserveV3B2Signal(closeTime, s, st?.AssetClass);
        }
        return (tradable, set.Signals);
    }

    /// <summary>
    /// Track A at the close of H1 bar hb (identity when off; passive MFE bookkeeping when only telemetry is on). The new stop
    /// is written to p.StopPrice and is therefore checked only from the next M5 bar (t+1). Returns true when Track A decided a
    /// REDUCE/CLOSE (queued on the same PendingClose path, executed at the next executable open); the legacy manager then skips.
    /// </summary>
    internal bool ApplyPistaA(Position p, SymbolTerms st, H1Bar hb, decimal exitCommEst, decimal exitSlipEst, decimal pcv,
        List<(Position Pos, ActivePositionDecision Decision)> pendingActiveActions)
    {
        if (!Enabled) return false;
        ObserveV5Units(p); // V5: units at the first Track A evaluation (observer; identity when V5 is off)
        if (V1V2) _familyById[p.Id] = p.FamilyId; // passive family bookkeeping (observer only)
        if (V3Tel) ObserveV3Stop(p); // V3 passive: initial D0 and the stop in force (observer only)
        var curPx = p.Direction > 0 ? hb.BidC : hb.AskC;
        if (!_mfe.TryGetValue(p.Id, out var mf)) mf = (p.Direction, p.EntryExec, p.EntryExec, p.EntryMs);
        mf.Best = p.Direction > 0 ? Math.Max(mf.Best, curPx) : Math.Min(mf.Best, curPx);
        _mfe[p.Id] = mf;
        if (!PistaA) return false;
        if (!_aState.TryGetValue(p.Id, out var state))
        {
            if (p.StopDistance <= 0m || p.StopDistance >= p.EntryExec || p.StopPrice != p.EntryExec - p.Direction * p.StopDistance)
            {
                _aInitMismatchSkipped++;
                return false; // fail-closed: legacy management only, stop untouched
            }
            state = CausalAsymmetricExitPolicy.Initial(p.Direction, p.EntryExec, p.StopDistance);
        }
        if (p.Units <= 0m || pcv <= 0m) { _aInvalid++; return false; }
        var adverseSwap = p.SwapEur < 0m ? -p.SwapEur : 0m;
        var costCover = (p.EntryCommissionEur + p.EntrySlippageEur + exitCommEst + exitSlipEst + adverseSwap) / (p.Units * pcv) + p.SlipReserve;
        var abar = new CausalAsymmetricExitBar(curPx, p.BarsHeld, p.Horizon, costCover,
            p.Units, st.Contract.MinimumUnits, st.Contract.VolumeStepUnits);
        var dec = CausalAsymmetricExitPolicy.Step(_aCfg, state, abar, TimeStopMode);
        if (V1V2 && dec.InputValid) ObserveRule4(p, hb.OpenMs + 3_600_000L, state, abar, dec, hb.MidC); // passive observer, after the decision, never feeds back
        _aEvaluations++;
        if (!dec.InputValid) { _aInvalid++; return false; }
        _aState[p.Id] = dec.NextState;
        if (dec.BreakEvenArmedNow) _aBreakEvenArmed++;
        if (dec.StopTargetDeferredCrossed) _aDeferredCrossed++;
        if (dec.StopTightened && !V5KeepsTighterStop(p, dec.StopForNextBar)) // V5 Factor R: keep a strictly tighter remainder stop (false unless R armed it)
        {
            // anti-relaxation against the stop actually in force on the position (fail-closed, never a looser stop)
            if (!CausalAsymmetricExitPolicy.IsStrictlyTighter(p.Direction, dec.StopForNextBar, p.StopPrice)) throw new Wave2Failure("EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED");
            p.StopPrice = dec.StopForNextBar; // applies from the next M5 bar only
            _aStopTightenings++;
            if (V3Tel) _v3LastStop[p.Id] = p.StopPrice; // V3 passive: stop in force (observer only)
        }
        ApplyV5RemainderBreakEven(p, dec.NextState, curPx, costCover); // V5 Factor R / R counterfactual (identity when V5 is off)
        if (dec.Action == ActivePositionAction.Hold) return false;
        var partial = dec.Action == ActivePositionAction.Reduce;
        if (partial) _aPartialDecisions++; else _aTimeStopDecisions++;
        pendingActiveActions.Add((p, new ActivePositionDecision(dec.Action, dec.ReasonCode, dec.ReasonCode, partial, dec.CloseVolume,
            partial ? p.Units - dec.CloseVolume : 0m, 0m, 0m, null, null, null, 0d, 0d, true)));
        return true;
    }

    internal Dictionary<string, object?> Telemetry(long windowEndMs, IReadOnlyList<ClosedCycle> closed, ExpAbProtectionState protections)
    {
        if (protections is null) throw new Wave2Failure("EXP_AB_PROTECTIONS_NOT_OBSERVED");
        AssertNoExitAfterWindowEnd(windowEndMs, closed);
        // giveback on executed positions: MFE (best executable H1 close vs entry exec) - realized exec move (unit-weighted over legs)
        var legs = closed.GroupBy(c => c.Id, StringComparer.Ordinal);
        int n = 0, n20 = 0, n50 = 0, n20GaveAll = 0;
        double sMfe = 0d, sReal = 0d, sGive = 0d;
        var byMonth = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var g in legs)
        {
            var first = g.First();
            if (first.EntryExec <= 0m) continue;
            var units = g.Sum(x => x.Units);
            if (units <= 0m) continue;
            var realized = (double)(g.Sum(x => x.Direction * (x.ExitExec - x.EntryExec) / x.EntryExec * x.Units) / units * 10_000m);
            var mfe = 0d;
            if (_mfe.TryGetValue(g.Key, out var mf))
                mfe = Math.Max(0d, (double)(mf.Dir * (mf.Best - mf.Entry) / mf.Entry * 10_000m));
            mfe = Math.Max(mfe, realized > 0d ? realized : 0d);
            var give = mfe - realized;
            n++; sMfe += mfe; sReal += realized; sGive += give;
            if (mfe >= 20d) { n20++; if (realized <= 0d) n20GaveAll++; }
            if (mfe >= 50d) n50++;
            var row = byMonth.TryGetValue(Month(first.EntryMs), out var r) ? r : byMonth[Month(first.EntryMs)] = new double[4];
            row[0]++; row[1] += mfe; row[2] += realized; row[3] += give;
        }
        var t = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.expab.2x2.v1",
            ["passiveTelemetry"] = Passive,
            ["pistaA"] = PistaA,
            ["pistaB"] = PistaB,
            ["decisionChanging"] = PistaA || PistaB,
            ["scope"] = Scope,
            ["replayCloudParityClaimed"] = false,
            // observed from the runtime configuration objects this run actually used (IA-1287-m4), never literals
            ["riskLimitsChanged"] = protections.RiskLimitsChanged,
            ["softDemotedRelaxed"] = protections.SoftDemotedRelaxed,
            ["xixaBreakerRelaxed"] = protections.XixaBreakerRelaxed,
            ["protectionMismatches"] = protections.Mismatches.ToList(),
            ["protectionBaseline"] = ExpAbProtectionObserver.Baseline,
            ["ownerSpecCheckedBy"] = "ATTRIBUTION_READING_GIT_BLOB_OF_docs/OWNER_SPEC.md",
            ["economicVerdict"] = "UNDEMONSTRATED",
            ["noPostHocTuning"] = "PREREGISTERED_PARAMETERS_FIXED_IN_CODE; ANY CHANGE AFTER A DEV RESULT IS A NEW HYPOTHESIS",
            ["windowEndUtcMs"] = windowEndMs,
            ["pistaAParameters"] = new Dictionary<string, object?>
            {
                ["breakEvenTriggerD0Multiple"] = _aCfg.BreakEvenTriggerD0Multiple, ["chandelierD0Multiple"] = _aCfg.ChandelierD0Multiple,
                ["timeStopHorizonFraction"] = _aCfg.TimeStopHorizonFraction, ["timeStopMinProgressD0Multiple"] = _aCfg.TimeStopMinProgressD0Multiple,
                ["partialReduceFraction"] = _aCfg.PartialReduceFraction, ["partialRequiresVolumeAtLeast2MinLot"] = true,
                ["stopAppliedFrom"] = "NEXT_BAR_T_PLUS_1", ["sameBarOrdering"] = "ADVERSE_FIRST_STOP_CHECK_BEFORE_FAVOURABLE_UPDATE",
                ["closeBasis"] = "EXECUTABLE_H1_CLOSE_LONG_BID_SHORT_ASK",
                ["costCover"] = "(entryComm + entrySlip + exitCommEst + exitSlipEst + adverseSwap)/(units*eurPerPrice) + stopSlipReserve",
            },
            ["pistaACounters"] = new Dictionary<string, object?>
            {
                ["evaluations"] = _aEvaluations, ["stopTightenings"] = _aStopTightenings, ["breakEvenArmed"] = _aBreakEvenArmed,
                ["targetDeferredCrossed"] = _aDeferredCrossed, ["partialDecisions"] = _aPartialDecisions, ["timeStopDecisions"] = _aTimeStopDecisions,
                ["initMismatchSkipped"] = _aInitMismatchSkipped, ["invalidInputs"] = _aInvalid,
            },
            ["givebackExecutedPositions"] = new Dictionary<string, object?>
            {
                ["definition"] = "MFE = best executable H1 close since entry vs entry exec (bps, >= realized if positive); giveback = MFE - realized exec bps (unit-weighted over legs)",
                ["positions"] = n,
                ["meanMfeBps"] = n > 0 ? sMfe / n : null,
                ["meanRealizedExecBps"] = n > 0 ? sReal / n : null,
                ["meanGivebackBps"] = n > 0 ? sGive / n : null,
                ["reachedMfe20Bps"] = n20, ["reachedMfe20BpsExitedAtOrBelow0"] = n20GaveAll, ["reachedMfe50Bps"] = n50,
                ["byEntryMonth"] = byMonth.Select(kv => new Dictionary<string, object?>
                {
                    ["month"] = kv.Key, ["positions"] = (long)kv.Value[0], ["meanMfeBps"] = kv.Value[1] / kv.Value[0],
                    ["meanRealizedExecBps"] = kv.Value[2] / kv.Value[0], ["meanGivebackBps"] = kv.Value[3] / kv.Value[0],
                }).ToList(),
            },
            ["dynamicMonetaryRoles"] = _roles.Telemetry(),
        };
        if (_bEngine is not null)
        {
            var bc = _bEngine.Config;
            t["pistaBParameters"] = new Dictionary<string, object?>
            {
                ["b1"] = new Dictionary<string, object?> { ["leader"] = bc.LeaderSymbol, ["follower"] = bc.FollowerSymbol, ["lookbackBars"] = bc.B1LookbackBars,
                    ["volWindowBars"] = bc.B1VolWindowBars, ["leaderMinZ"] = bc.B1LeaderMinZ, ["followerMaxReplicationRatio"] = bc.B1FollowerMaxReplicationRatio,
                    ["horizonHours"] = bc.B1HorizonHours, ["catchUpFraction"] = bc.B1CatchUpFraction },
                ["b2"] = new Dictionary<string, object?> { ["shortVolBars"] = bc.B2ShortVolBars, ["longVolBars"] = bc.B2LongVolBars,
                    ["compressionRatio"] = bc.B2CompressionRatio, ["expansionRatio"] = bc.B2ExpansionRatio, ["channelBars"] = bc.B2ChannelBars,
                    ["horizonHours"] = bc.B2HorizonHours, ["driftSigmaFraction"] = bc.B2DriftSigmaFraction, ["equityConfirm"] = bc.EquityConfirmSymbol,
                    ["energyConfirm"] = new[] { bc.EnergyConfirmA, bc.EnergyConfirmB }, ["confirmLookbackBars"] = bc.ConfirmLookbackBars,
                    ["confirmMaxStalenessMs"] = bc.ConfirmMaxStalenessMs },
                ["stop"] = new Dictionary<string, object?> { ["sigmaMultiple"] = bc.StopSigmaMultiple, ["min"] = bc.MinStopFraction, ["max"] = bc.MaxStopFraction },
                ["universe"] = "ALL_SYMBOLS_IN_THE_RUN_ROSTER (pure 2x2: roster 17 in every factorial arm; universe 25 only in the separate attribution arm); TRADABLE = UniversePartition(E_t).ExecutableUniverse; NO HARDCODED SYMBOL LIST",
                ["confirmation"] = "FAIL_CLOSED: absent / stale / short / disagreeing feed -> no B2 signal",
                ["preregisteredLiteralsVerified"] = CausalPistaBConfig.IsPreregistered(bc) || (V3B && CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(bc)),
            };
            if (V3B) ((Dictionary<string, object?>)((Dictionary<string, object?>)t["pistaBParameters"]!)["b2"]!)["additionalHorizonsHours"] = bc.B2AdditionalHorizonsHours.ToList();
            t["pistaBCounters"] = new Dictionary<string, object?>
            {
                ["steps"] = _bSteps, ["b1Emitted"] = _bB1, ["b2Emitted"] = _bB2, ["b2RejectedByConfirmation"] = _bRejConf,
                ["b2RejectedStaleConfirmation"] = _bRejStale, ["b2RejectedFeedAbsentFailClosed"] = _bFeedAbsent, ["b2AbstainExpansion"] = _bAbstainExp,
                ["tradableSignalsPassedToPipeline"] = _bTradablePassed, ["informationalOnlySignalsNeverOrdered"] = _bInformationalDropped,
                ["excludedSymbolSignalsDropped"] = _bExcludedDropped,
                ["ignoredFutureBars"] = _bEngine.IgnoredFutureBars,
                ["byMonth"] = _bByMonth.Select(kv => new Dictionary<string, object?> { ["month"] = kv.Key, ["b1Emitted"] = kv.Value[0], ["b2Emitted"] = kv.Value[1],
                    ["tradablePassed"] = kv.Value[2], ["informationalOnlyDropped"] = kv.Value[3] }).ToList(),
                ["bySymbol"] = _bBySymbol.Select(kv => new Dictionary<string, object?> { ["symbol"] = kv.Key, ["emitted"] = kv.Value[0], ["tradablePassed"] = kv.Value[1],
                    ["informationalOnlyDropped"] = kv.Value[2] }).ToList(),
            };
        }
        if (PistaA || V1V2) t["pistaATimeStopMode"] = ModeName(TimeStopMode);
        if (V1V2)
        {
            t["v1v2PassiveTelemetry"] = true;
            t["symbolMonthExitReasonFamilyHorizon"] = new Dictionary<string, object?>
            {
                ["schema"] = "mxm.expab-c1-v1v2.symbol-month-exit-reason-family-horizon.v1",
                ["decisionNeutral"] = true,
                ["monthBasis"] = "EXIT_MONTH_UTC",
                ["familyBasis"] = "POSITION_FAMILY_ID_AT_ENTRY (PISTAB_B1_LEADLAG / PISTAB_B2_VOLREGIME / CompactAlpha families)",
                ["rows"] = SymbolMonthExitReasonFamilyHorizon(closed, _familyById),
            };
            var legsByReason = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (var c in closed)
            {
                var k = c.ExitReason ?? string.Empty;
                legsByReason[k] = legsByReason.TryGetValue(k, out var cnt) ? cnt + 1 : 1;
            }
            t["rule4TimeStopState"] = new Dictionary<string, object?>
            {
                ["schema"] = "mxm.expab-c1-v1v2.rule4-time-stop-state.v1",
                ["decisionNeutral"] = true,
                ["definition"] = "one aggregate per (symbol, decision month, horizon, family, closeSide, outcome) where the frozen rule-4 predicate held (!armed, BarsHeld >= 0.5*Horizon, best progress < 0.5*D0); closeSide = sign of dir*(executable close - entry); progress = best favourable close progress / D0",
                ["timeStopMode"] = ModeName(TimeStopMode),
                ["predicateTrueEvaluations"] = (long)_rule4.Count,
                ["applied"] = _rule4Applied,
                ["suppressedByMode"] = _rule4Suppressed,
                ["preemptedByPartial"] = _rule4PreemptedByPartial,
                ["timeStopDecisionsCounter"] = _aTimeStopDecisions,
                ["closedLegsByExitReason"] = legsByReason.ToDictionary(kv => kv.Key, kv => (object?)kv.Value),
                ["rows"] = AggregateRule4(),
            };
            t["floorGuardContext"] = new Dictionary<string, object?>
            {
                ["schema"] = "mxm.expab-c1-v1v2.floor-guard-context.v1",
                ["decisionNeutral"] = true,
                ["definition"] = "one row per position selected by the portfolio FloorGuard at an M5 mark: equityAdverse, peakEquity (allocator), F_t = FloorEur = 0.72*Peak, sumWclBook = sum of public base WorstCaseLoss over the guard book (excludes the asset-class gap floor, so descriptive), deferred = market closed (N4)",
                ["events"] = _floorGuard,
            };
        }
        if (V3A || V3B || V3Tel) AddV3Telemetry(t, closed);
        if (V4P || V4G || V4Tel) AddV4Telemetry(t, closed);
        AddV5Telemetry(t); // V5: identity (no key) when every V5 flag is off
        AddV6Telemetry(t, protections); // V6: identity (no key) when every V6 flag is off
        if (Combined)
        {
            t["combinedPassiveTelemetry"] = true;
            t["symbolMonthExitReason"] = new Dictionary<string, object?>
            {
                ["schema"] = "mxm.expab-c1.symbol-month-exit-reason.v1",
                ["decisionNeutral"] = true,
                ["monthBasis"] = "EXIT_MONTH_UTC",
                ["rows"] = SymbolMonthExitReason(closed),
            };
        }
        return t;
    }

    /// <summary>
    /// EXP-AB+C1 passive telemetry (strictly decision-neutral observer): aggregates the CLOSED legs per (symbol, exit month,
    /// exit reason): legs, distinct positions, BRUT (mid-to-mid), spread, commission, slippage, swap (signed), NET. Reads the
    /// finished ledger only; nothing here feeds back into signals, sizing, entries or exits. Aggregates only (no per-trade rows).
    /// </summary>
    internal static List<Dictionary<string, object?>> SymbolMonthExitReason(IReadOnlyList<ClosedCycle> closed)
    {
        var agg = new SortedDictionary<(string Symbol, string Month, string Reason), decimal[]>(Comparer<(string, string, string)>.Create((x, y) =>
        {
            var c = string.CompareOrdinal(x.Item1, y.Item1);
            if (c != 0) return c;
            c = string.CompareOrdinal(x.Item2, y.Item2);
            return c != 0 ? c : string.CompareOrdinal(x.Item3, y.Item3);
        }));
        var ids = new Dictionary<(string, string, string), HashSet<string>>();
        foreach (var c in closed)
        {
            var k = (c.Symbol, Month(c.ExitMs), c.ExitReason ?? string.Empty);
            if (!agg.TryGetValue(k, out var r)) { agg[k] = r = new decimal[8]; ids[k] = new HashSet<string>(StringComparer.Ordinal); }
            r[0]++; r[1] += c.GrossMidEur; r[2] += c.SpreadCostEur; r[3] += c.CommissionEur; r[4] += c.SlippageEur; r[5] += c.SwapEur; r[6] += c.NetEur;
            ids[k].Add(c.Id);
        }
        return agg.Select(kv => new Dictionary<string, object?>
        {
            ["symbol"] = kv.Key.Symbol, ["month"] = kv.Key.Month, ["exitReason"] = kv.Key.Reason,
            ["legs"] = (long)kv.Value[0], ["positions"] = (long)ids[kv.Key].Count,
            ["grossMidEur_BRUT"] = kv.Value[1], ["spreadCostEur"] = kv.Value[2], ["commissionEur"] = kv.Value[3],
            ["slippageEur"] = kv.Value[4], ["swapEur"] = kv.Value[5],
            ["costsSpreadCommissionSlippageEur"] = kv.Value[2] + kv.Value[3] + kv.Value[4], ["netEur_NET"] = kv.Value[6],
        }).ToList();
    }

    /// <summary>Passive: remember the entry family of every position (observer only).</summary>
    internal void ObserveFamily(string id, string family)
    {
        if (!V1V2) return;
        _familyById[id] = family ?? string.Empty;
    }

    private void ObserveRule4(Position p, long decisionMs, in CausalAsymmetricExitState before, in CausalAsymmetricExitBar bar, CausalAsymmetricExitDecision dec, decimal closeMid)
    {
        if (!CausalAsymmetricExitPolicy.Rule4Predicate(_aCfg, before, bar, dec.NextState.BreakEvenArmed)) return;
        var dir = before.Direction;
        var signed = dir * (bar.ExecutableClose - before.EntryPrice);
        var best = dir > 0 ? Math.Max(before.BestClose, bar.ExecutableClose) : Math.Min(before.BestClose, bar.ExecutableClose);
        var progress = dir * (best - before.EntryPrice);
        var applied = dec.Action == ActivePositionAction.Close && dec.ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop;
        string outcome;
        if (applied) { outcome = "APPLIED"; _rule4Applied++; }
        else if (dec.Action != ActivePositionAction.Hold) { outcome = "PREEMPTED_BY_PARTIAL"; _rule4PreemptedByPartial++; }
        else { outcome = "SUPPRESSED_BY_MODE"; _rule4Suppressed++; }
        _rule4.Add(new Dictionary<string, object?>
        {
            ["symbol"] = p.Symbol, ["month"] = Month(decisionMs), ["horizon"] = p.Horizon,
            ["family"] = _familyById.TryGetValue(p.Id, out var f) ? f : p.FamilyId,
            ["closeSide"] = signed < 0m ? "ADVERSE" : signed > 0m ? "FAVOURABLE" : "FLAT",
            ["outcome"] = outcome, ["barsHeld"] = p.BarsHeld, ["progressD0"] = before.InitialStopDistance > 0m ? progress / before.InitialStopDistance : 0m,
        });
        if (V3Tel) ObserveV3Rule4Mid(p, decisionMs, dir, signed, closeMid, outcome); // V3 passive: mid-based counterfactual side, never feeds back
    }

    private List<Dictionary<string, object?>> AggregateRule4()
    {
        var agg = new SortedDictionary<string, (Dictionary<string, object?> Key, long N, decimal Bars, decimal Prog)>(StringComparer.Ordinal);
        foreach (var r in _rule4)
        {
            var k = string.Join("|", r["symbol"], r["month"], r["horizon"], r["family"], r["closeSide"], r["outcome"]);
            if (!agg.TryGetValue(k, out var a))
                a = (new Dictionary<string, object?> { ["symbol"] = r["symbol"], ["month"] = r["month"], ["horizonBars"] = r["horizon"],
                    ["family"] = r["family"], ["closeSide"] = r["closeSide"], ["outcome"] = r["outcome"] }, 0L, 0m, 0m);
            agg[k] = (a.Key, a.N + 1, a.Bars + (int)r["barsHeld"]!, a.Prog + (decimal)r["progressD0"]!);
        }
        return agg.Values.Select(a => { var d = new Dictionary<string, object?>(a.Key) { ["evaluations"] = a.N, ["meanBarsHeld"] = a.Bars / a.N,
            ["meanProgressD0"] = a.Prog / a.N }; return d; }).ToList();
    }

    /// <summary>Passive FloorGuard context observer (called by the evaluator only when V1/V2 telemetry is on; reads only).</summary>
    internal void ObserveFloorGuard(long atMs, decimal equityAdverse, NativeContinuousRiskAllocator allocator, IReadOnlyList<CleanSlateExposure> book,
        IReadOnlyList<string> selected, Func<string, (string Symbol, bool Deferred)> describe)
    {
        if (!V1V2) return;
        var sum = 0m;
        foreach (var e in book)
        {
            if (e is null) continue;
            try { sum += NativeContinuousRiskAllocator.WorstCaseLoss(e); } catch (ArgumentException) { }
        }
        foreach (var id in selected)
        {
            var (sym, deferred) = describe(id);
            _floorGuard.Add(new Dictionary<string, object?>
            {
                ["positionId"] = id, ["symbol"] = sym, ["timestampUtcMs"] = atMs, ["month"] = Month(atMs),
                ["equityAdverseEur"] = equityAdverse, ["peakEquityEur"] = allocator.PeakEquityEur, ["peakKnown"] = allocator.PeakKnown,
                ["floorEur_Ft"] = allocator.FloorEur, ["sumWclBookEur_publicBase"] = sum, ["bookExposures"] = book.Count,
                ["selectedCount"] = selected.Count, ["deferred"] = deferred,
            });
        }
    }

    internal static List<Dictionary<string, object?>> SymbolMonthExitReasonFamilyHorizon(IReadOnlyList<ClosedCycle> closed, IReadOnlyDictionary<string, string> familyById)
    {
        var agg = new SortedDictionary<string, (string S, string M, string R, string F, int H, decimal[] V)>(StringComparer.Ordinal);
        var ids = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var c in closed)
        {
            var fam = ResolveClosedFamily(c, familyById); // ED60: family authority = ClosedCycle.FamilyId (FLOOR_GUARD UNKNOWN fix, fail-closed)
            var m = Month(c.ExitMs);
            var reason = c.ExitReason ?? string.Empty;
            var k = string.Join("|", c.Symbol, m, reason, fam, c.Horizon.ToString("D4", Inv));
            if (!agg.TryGetValue(k, out var a)) { agg[k] = a = (c.Symbol, m, reason, fam, c.Horizon, new decimal[7]); ids[k] = new HashSet<string>(StringComparer.Ordinal); }
            var v = a.V;
            v[0]++; v[1] += c.GrossMidEur; v[2] += c.SpreadCostEur; v[3] += c.CommissionEur; v[4] += c.SlippageEur; v[5] += c.SwapEur; v[6] += c.NetEur;
            ids[k].Add(c.Id);
        }
        return agg.Select(kv => new Dictionary<string, object?>
        {
            ["symbol"] = kv.Value.S, ["month"] = kv.Value.M, ["exitReason"] = kv.Value.R, ["family"] = kv.Value.F, ["horizonBars"] = kv.Value.H,
            ["legs"] = (long)kv.Value.V[0], ["positions"] = (long)ids[kv.Key].Count,
            ["grossMidEur_BRUT"] = kv.Value.V[1], ["spreadCostEur"] = kv.Value.V[2], ["commissionEur"] = kv.Value.V[3],
            ["slippageEur"] = kv.Value.V[4], ["swapEur"] = kv.Value.V[5],
            ["costsSpreadCommissionSlippageEur"] = kv.Value.V[2] + kv.Value.V[3] + kv.Value.V[4], ["netEur_NET"] = kv.Value.V[6],
        }).ToList();
    }

    /// <summary>
    /// Behavioural selftest (IA-1287-m6: replaces the former source-string test). Exercises the REAL ExpAbFlags paths: default-off
    /// identity, OOS window-end guard, anti-relaxation guard against the stop in force, parameter preregistration guards and
    /// protection flags read from the runtime configuration.
    /// </summary>
    internal static void SelfTest(Action<bool, string> check)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        var canonical = ExpAbProtectionObserver.Observe(300m, false, ContinuousRiskConfig.Canonical, new UniversePartitionConfig(),
            new CausalUnitEconomicsAdapterConfig(), new ExecutionUnitEconomicsConfig(), new ProgressiveDdThrottleConfig());
        const long end = 1_759_276_800_000L; // 2025-10-01T00:00:00Z (Dev end)

        // 1. default OFF: exact identity, nothing touched
        var off = P("{}");
        var pOff = new Position { Id = "X", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
        var stOff = new SymbolTerms { Symbol = "SYN", Contract = Contract(1000m, 1000m) };
        var pending = new List<(Position Pos, ActivePositionDecision Decision)>();
        var e0 = new List<CausalRlsSignalCandidate>(); var m0 = new List<CausalRlsSignalCandidate>();
        var idB = off.PistaBSignals(1L, Array.Empty<H1Bar>(), new Dictionary<string, SymbolTerms>(), null!, e0, m0);
        check(!off.Enabled && !off.ApplyPistaA(pOff, stOff, new H1Bar { Symbol = "SYN", BidC = 105m, AskC = 105m }, 0m, 0m, 1m, pending) &&
              pOff.StopPrice == 99m && pending.Count == 0 && ReferenceEquals(idB.Entry, e0) && ReferenceEquals(idB.Management, m0),
            "EXPAB_W2E_DEFAULT_OFF_EXACT_IDENTITY");

        // 2. OOS window-end guard through the real Telemetry path
        var pas = P("{\"expAbPassiveTelemetry\": true}");
        var after = new List<ClosedCycle> { new() { Id = "c", Symbol = "SYN", Direction = 1, Units = 1m, EntryExec = 100m, ExitExec = 101m, EntryMs = end - 7_200_000L, ExitMs = end + 1, ExitReason = "STOP" } };
        var eow = new List<ClosedCycle> { new() { Id = "c", Symbol = "SYN", Direction = 1, Units = 1m, EntryExec = 100m, ExitExec = 101m, EntryMs = end - 7_200_000L, ExitMs = end + 1, ExitReason = "END_OF_WINDOW" } };
        var atEnd = new List<ClosedCycle> { new() { Id = "c", Symbol = "SYN", Direction = 1, Units = 1m, EntryExec = 100m, ExitExec = 101m, EntryMs = end - 7_200_000L, ExitMs = end, ExitReason = "STOP" } };
        check(Fails(() => pas.Telemetry(end, after, canonical), "EXP_AB_EXIT_AFTER_WINDOW_END") &&
              !Fails(() => pas.Telemetry(end, eow, canonical), "EXP_AB_EXIT_AFTER_WINDOW_END") &&
              !Fails(() => pas.Telemetry(end, atEnd, canonical), "EXP_AB_EXIT_AFTER_WINDOW_END"),
            "EXPAB_W2E_EXIT_AFTER_WINDOW_END_FAILS_CLOSED_BOUNDARY_ALLOWED");

        // 3. anti-relaxation: Track A tightens the real position stop from t+1; a policy proposal looser than the stop in force
        //    (e.g. a stop tightened by another path) is refused fail-closed and the stop in force is left untouched.
        var a = P("{\"expAbPistaAAsymmetricExit\": true}");
        var pos = new Position { Id = "P1", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
        var st = new SymbolTerms { Symbol = "SYN", Contract = Contract(1000m, 1000m) };
        var armed = a.ApplyPistaA(pos, st, new H1Bar { Symbol = "SYN", BidC = 101m, AskC = 101.02m }, 0m, 0m, 1m, pending);
        var tightenedOnce = pos.StopPrice == 100m;
        pos.BarsHeld = 2;
        pos.StopPrice = 102.5m; // stop in force already tighter than the policy target (bestClose 103 - D0 = 102)
        var refused = Fails(() => a.ApplyPistaA(pos, st, new H1Bar { Symbol = "SYN", BidC = 103m, AskC = 103.02m }, 0m, 0m, 1m, pending), "EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED");
        check(!armed && tightenedOnce && refused && pos.StopPrice == 102.5m && pending.Count == 0, "EXPAB_W2E_STOP_RELAXATION_REFUSED_BEHAVIOURAL");
        var sh = new Position { Id = "P2", Symbol = "SYN", Direction = -1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 101m, Horizon = 24, BarsHeld = 1 };
        a.ApplyPistaA(sh, st, new H1Bar { Symbol = "SYN", BidC = 98.98m, AskC = 99m }, 0m, 0m, 1m, pending);
        var shTight = sh.StopPrice == 100m;
        sh.StopPrice = 97.5m;
        check(shTight && Fails(() => a.ApplyPistaA(sh, st, new H1Bar { Symbol = "SYN", BidC = 96.98m, AskC = 97m }, 0m, 0m, 1m, pending), "EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED") &&
              sh.StopPrice == 97.5m, "EXPAB_W2E_STOP_RELAXATION_REFUSED_SHORT");

        // 4. parameters: preregistered literals accepted, any altered Track A / Track B parameter fails closed
        check(!Fails(() => ValidatePistaBConfig(CausalPistaBConfig.Preregistered), "EXP_AB_PISTA_B_PARAMETERS_NOT_PREREGISTERED") &&
              Fails(() => ValidatePistaBConfig(CausalPistaBConfig.Preregistered with { B2CompressionRatio = 0.85d }), "EXP_AB_PISTA_B_PARAMETERS_NOT_PREREGISTERED") &&
              Fails(() => ValidatePistaBConfig(CausalPistaBConfig.Preregistered with { B1LeaderMinZ = 0.9d }), "EXP_AB_PISTA_B_PARAMETERS_NOT_PREREGISTERED") &&
              Fails(() => ValidatePistaBConfig(CausalPistaBConfig.Preregistered with { EquityConfirmSymbol = "US30" }), "EXP_AB_PISTA_B_PARAMETERS_NOT_PREREGISTERED") &&
              Fails(() => ValidatePistaAConfig(CausalAsymmetricExitConfig.Preregistered with { ChandelierD0Multiple = 1.5m }), "EXP_AB_PISTA_A_PARAMETERS_NOT_PREREGISTERED"),
            "EXPAB_W2E_PARAMETERS_NOT_PREREGISTERED_FAIL_CLOSED");

        // 5. protection flags come from the runtime configuration objects (not literals)
        var tCanon = pas.Telemetry(end, atEnd, canonical);
        var relaxed = ExpAbProtectionObserver.Observe(300m, false, ContinuousRiskConfig.Canonical, new UniversePartitionConfig(),
            new CausalUnitEconomicsAdapterConfig { DemoteZ = 0.5d }, new ExecutionUnitEconomicsConfig { BreakerMinNetEdgeBps = 3.0d },
            new ProgressiveDdThrottleConfig());
        var tRel = pas.Telemetry(end, atEnd, relaxed);
        var risk = pas.Telemetry(end, atEnd, ExpAbProtectionObserver.Observe(300m, true, ContinuousRiskConfig.Canonical,
            new UniversePartitionConfig { MaxMinLotWorstCaseLossFractionOfEquity = 0.06m }, new CausalUnitEconomicsAdapterConfig(),
            new ExecutionUnitEconomicsConfig(), new ProgressiveDdThrottleConfig()));
        check(tCanon["riskLimitsChanged"] is false && tCanon["softDemotedRelaxed"] is false && tCanon["xixaBreakerRelaxed"] is false &&
              tRel["softDemotedRelaxed"] is true && tRel["xixaBreakerRelaxed"] is true && tRel["riskLimitsChanged"] is false &&
              risk["riskLimitsChanged"] is true && risk["softDemotedRelaxed"] is false && (string)tCanon["scope"]! == Scope &&
              tCanon["replayCloudParityClaimed"] is false, "EXPAB_W2E_PROTECTION_FLAGS_OBSERVED_FROM_RUNTIME_CONFIG");
        check(Fails(() => pas.Telemetry(end, atEnd, null!), "EXP_AB_PROTECTIONS_NOT_OBSERVED"), "EXPAB_W2E_PROTECTIONS_REQUIRED");

        // 6. IA-1287R-m2 / X11: the Track A cost cover includes the ADVERSE accrued swap (negative swap), never a positive swap.
        decimal ArmStop(decimal swap)
        {
            var f = P("{\"expAbPistaAAsymmetricExit\": true}");
            var q = new Position { Id = "S", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1, SwapEur = swap };
            var pend = new List<(Position Pos, ActivePositionDecision Decision)>();
            f.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = 101m, AskC = 101.02m }, 0.01m, 0.01m, 1m, pend);
            return q.StopPrice;
        }
        var s0 = ArmStop(0m); var sAdv = ArmStop(-20m); var sFav = ArmStop(20m);
        check(s0 > 100m && sAdv > s0 && Math.Abs((sAdv - s0) - 20m / 1000m) < 0.0000001m && sFav == s0,
            $"EXPAB_W2E_X11_COST_COVER_INCLUDES_ADVERSE_SWAP (swap0 {s0}, adverse {sAdv}, favourable {sFav})");

        // 7. IA-1287R-m2 / X18: a position whose stop in force is not entry -/+ D0 is NOT initialised by Track A (fail-closed,
        //    legacy management only, stop untouched, counted in initMismatchSkipped).
        var mism = P("{\"expAbPistaAAsymmetricExit\": true}");
        var pm = new Position { Id = "M", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 98.5m, Horizon = 24, BarsHeld = 1 };
        var pendM = new List<(Position Pos, ActivePositionDecision Decision)>();
        var actedM = mism.ApplyPistaA(pm, st, new H1Bar { Symbol = "SYN", BidC = 101.5m, AskC = 101.52m }, 0m, 0m, 1m, pendM);
        var tm = mism.Telemetry(end, atEnd, canonical);
        var ok = P("{\"expAbPistaAAsymmetricExit\": true}");
        var po = new Position { Id = "O", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
        ok.ApplyPistaA(po, st, new H1Bar { Symbol = "SYN", BidC = 101.5m, AskC = 101.52m }, 0m, 0m, 1m, pendM);
        var to = ok.Telemetry(end, atEnd, canonical);
        check(!actedM && pm.StopPrice == 98.5m && pendM.Count == 0 && (long)((Dictionary<string, object?>)tm["pistaACounters"]!)["initMismatchSkipped"]! == 1 &&
              po.StopPrice > 99m && (long)((Dictionary<string, object?>)to["pistaACounters"]!)["initMismatchSkipped"]! == 0,
            $"EXPAB_W2E_X18_INITIAL_STOP_MISMATCH_SKIPS_PISTA_A (mismatch stop {pm.StopPrice}, consistent stop {po.StopPrice})");

        // 8. IA-1287R-m3 / X10: INFORMATIONAL_ONLY signals are never an order. A B2 breakout on EURUSD (fx) emitted by the real
        //    Track B engine passes to the entry pipeline only when the canonical partition says the symbol is executable.
        static H1Bar HB(string sym, long close, decimal c) => new() { Symbol = sym, OpenMs = close - 3_600_000L, BidO = c, BidH = c + 0.01m, BidL = c - 0.01m, BidC = c, AskO = c, AskH = c + 0.01m, AskL = c - 0.01m, AskC = c };
        static List<List<H1Bar>> Breakout()
        {
            var steps = new List<List<H1Bar>>();
            var px = 100m; var t = 1_700_000_000_000L / 3_600_000L * 3_600_000L; var i = 0;
            for (; i < 270; i++) { px *= 1m + (i % 2 == 0 ? 0.005m : -0.005m); t += 3_600_000L; steps.Add(new List<H1Bar> { HB("EURUSD", t, Math.Round(px, 6)) }); }
            for (var j = 0; j < 29; j++, i++) { px *= 1m + (j % 2 == 0 ? 0.0002m : -0.0002m); t += 3_600_000L; steps.Add(new List<H1Bar> { HB("EURUSD", t, Math.Round(px, 6)) }); }
            var c = Math.Round(px * 1.05m, 6); t += 3_600_000L; steps.Add(new List<H1Bar> { HB("EURUSD", t, c) });
            return steps;
        }
        var termsFx = new Dictionary<string, SymbolTerms>(StringComparer.Ordinal) { ["EURUSD"] = new SymbolTerms { Symbol = "EURUSD", AssetClass = "fx", Contract = Contract(1000m, 1000m) } };
        (int Entry, long Dropped, long Passed) RunRole(bool executable)
        {
            var f = P("{\"expAbPistaBSignalEngine\": true}");
            var part = executable ? new UniversePartition(300m, Array.Empty<string>(), new[] { "EURUSD" }, Array.Empty<UniverseExclusion>())
                                  : new UniversePartition(300m, new[] { "EURUSD" }, Array.Empty<string>(), new[] { new UniverseExclusion("EURUSD", "REJECT_MIN_LOT_WCL_OVER_EQUITY_FRACTION") });
            var entryCount = 0;
            foreach (var bars in Breakout())
            {
                var res = f.PistaBSignals(bars[0].OpenMs + 3_600_000L, bars, termsFx, part, Array.Empty<CausalRlsSignalCandidate>(), Array.Empty<CausalRlsSignalCandidate>());
                entryCount += res.Entry.Count(x => x.Symbol == "EURUSD");
            }
            var tt = (Dictionary<string, object?>)f.Telemetry(end, atEnd, canonical)["pistaBCounters"]!;
            return (entryCount, (long)tt["informationalOnlySignalsNeverOrdered"]!, (long)tt["tradableSignalsPassedToPipeline"]!);
        }
        var info = RunRole(false); var trad = RunRole(true);
        check(info.Entry == 0 && info.Dropped >= 1 && info.Passed == 0 && trad.Entry >= 1 && trad.Passed == trad.Entry && trad.Dropped == 0,
            $"EXPAB_W2E_M3_INFORMATIONAL_ONLY_SIGNAL_NEVER_ORDERED (informational entry {info.Entry}, dropped {info.Dropped}; tradable entry {trad.Entry})");

        // 9. EXP-AB+C1 combined passive telemetry: default OFF emits no key; ON aggregates symbol x exit month x exit reason and
        //    is otherwise identical to the passive telemetry; invalid value fails closed.
        var comb = P("{\"expAbC1CombinedPassiveTelemetry\": true}");
        var legs = new List<ClosedCycle>
        {
            new() { Id = "a", Symbol = "EURUSD", ExitMs = end - 40L * 86_400_000L, ExitReason = "STOP", GrossMidEur = 1m, SpreadCostEur = 0.2m, CommissionEur = 0.1m, SlippageEur = 0.05m, SwapEur = -0.01m, NetEur = 0.64m },
            new() { Id = "a", Symbol = "EURUSD", ExitMs = end - 40L * 86_400_000L, ExitReason = "PARTIAL_ACTIVE_REDUCE", GrossMidEur = 2m, SpreadCostEur = 0.1m, NetEur = 1.9m },
            new() { Id = "b", Symbol = "EURUSD", ExitMs = end - 40L * 86_400_000L, ExitReason = "STOP", GrossMidEur = -1m, SpreadCostEur = 0.2m, NetEur = -1.2m },
            new() { Id = "c", Symbol = "AMD.US", ExitMs = end - 3L * 86_400_000L, ExitReason = "HORIZON", GrossMidEur = 0.5m, NetEur = 0.5m },
        };
        var tc = comb.Telemetry(end, legs, canonical);
        var tp = pas.Telemetry(end, legs, canonical);
        var rows = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)tc["symbolMonthExitReason"]!)["rows"]!;
        var stop = rows.FirstOrDefault(r => (string)r["symbol"]! == "EURUSD" && (string)r["exitReason"]! == "STOP");
        tc.Remove("symbolMonthExitReason"); tc.Remove("combinedPassiveTelemetry");
        check(comb.Enabled && comb.Passive && !comb.PistaA && !comb.PistaB && !tp.ContainsKey("symbolMonthExitReason") && rows.Count == 3 &&
              stop is not null && (long)stop["legs"]! == 2 && (long)stop["positions"]! == 2 && (decimal)stop["grossMidEur_BRUT"]! == 0m &&
              (decimal)stop["netEur_NET"]! == -0.56m && (decimal)stop["swapEur"]! == -0.01m && (string)rows[0]["symbol"]! == "AMD.US" &&
              JsonSerializer.Serialize(tc) == JsonSerializer.Serialize(tp) &&
              Fails(() => P("{\"expAbC1CombinedPassiveTelemetry\": \"true\"}"), "INPUT_EXP_AB_C1_COMBINED_FLAG_INVALID"),
            $"EXPABC1_W2E_COMBINED_SYMBOL_MONTH_EXIT_REASON_PASSIVE_AGGREGATES (rows {rows.Count})");

        // 10. EXP-AB+C1 V1/V2 rule-4 modes and passive telemetry
        SelfTestV1V2(check, st, canonical, end);
    }

    // 10. EXP-AB+C1 V1/V2: rule-4 modes through the real ApplyPistaA path; V1/V2 passive telemetry default OFF emits no key.
    private static void SelfTestV1V2(Action<bool, string> check, SymbolTerms st, ExpAbProtectionState canonical, long end)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        string? Run(string json, decimal close, int held)
        {
            var f = P(json);
            var q = new Position { Id = "V", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = held };
            var pend = new List<(Position Pos, ActivePositionDecision Decision)>();
            var decided = f.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = close, AskC = close + 0.02m }, 0m, 0m, 1m, pend);
            return decided && pend.Count == 1 ? pend[0].Decision.ReasonCode : null;
        }
        const string A = "\"expAbPistaAAsymmetricExit\": true";
        var std = Run("{" + A + "}", 100.4m, 12);
        var stdExplicit = Run("{" + A + ", \"expAbPistaATimeStopMode\": \"Standard\"}", 100.4m, 12);
        var v1 = Run("{" + A + ", \"expAbPistaATimeStopMode\": \"Disabled\"}", 100.4m, 12);
        var v2fav = Run("{" + A + ", \"expAbPistaATimeStopMode\": \"AdverseOnly\"}", 100.4m, 12);
        var v2adv = Run("{" + A + ", \"expAbPistaATimeStopMode\": \"AdverseOnly\"}", 99.7m, 12);
        var v1adv = Run("{" + A + ", \"expAbPistaATimeStopMode\": \"Disabled\"}", 99.7m, 12);
        var stdAdv = Run("{" + A + "}", 99.7m, 12);
        var ts = CausalAsymmetricExitPolicy.ReasonTimeStop;
        check(std == ts && stdExplicit == ts && v1 is null && v2fav is null && v2adv == ts && v1adv is null && stdAdv == ts,
            $"EXPABC1V1V2_W2E_TIME_STOP_MODES_DISTINCT (std {std}, v1 {v1 ?? "hold"}, v2fav {v2fav ?? "hold"}, v2adv {v2adv}, v1adv {v1adv ?? "hold"})");
        decimal StopAfter(string json)
        {
            var f = P(json);
            var q = new Position { Id = "B", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 1 };
            var pend = new List<(Position Pos, ActivePositionDecision Decision)>();
            f.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = 101m, AskC = 101.02m }, 0m, 0m, 1m, pend);
            q.BarsHeld = 2;
            f.ApplyPistaA(q, st, new H1Bar { Symbol = "SYN", BidC = 103m, AskC = 103.02m }, 0m, 0m, 1m, pend);
            return q.StopPrice;
        }
        var sStd = StopAfter("{" + A + "}");
        check(sStd == 102m && StopAfter("{" + A + ", \"expAbPistaATimeStopMode\": \"Disabled\"}") == sStd &&
              StopAfter("{" + A + ", \"expAbPistaATimeStopMode\": \"AdverseOnly\"}") == sStd,
            $"EXPABC1V1V2_W2E_BREAKEVEN_CHANDELIER_STOP_IDENTICAL_ALL_MODES (stop {sStd})");
        check(Fails(() => P("{" + A + ", \"expAbPistaATimeStopMode\": \"disabled\"}"), "INPUT_EXP_AB_TIME_STOP_MODE_INVALID") &&
              Fails(() => P("{" + A + ", \"expAbPistaATimeStopMode\": true}"), "INPUT_EXP_AB_TIME_STOP_MODE_INVALID") &&
              Fails(() => P("{\"expAbPistaATimeStopMode\": \"Disabled\"}"), "INPUT_EXP_AB_TIME_STOP_MODE_REQUIRES_PISTA_A") &&
              Fails(() => P("{\"expAbC1V1V2PassiveTelemetry\": \"true\"}"), "INPUT_EXP_AB_C1_V1V2_FLAG_INVALID") &&
              P("{}").TimeStopMode == CausalAsymmetricTimeStopMode.Standard && !P("{}").Enabled,
            "EXPABC1V1V2_W2E_MODE_AND_FLAG_INVALID_FAIL_CLOSED");
        var tel = P("{" + A + ", \"expAbC1V1V2PassiveTelemetry\": true, \"expAbPistaATimeStopMode\": \"AdverseOnly\"}");
        var q2 = new Position { Id = "T", Symbol = "SYN", Direction = 1, Units = 1000m, EntryExec = 100m, StopDistance = 1m, StopPrice = 99m, Horizon = 24, BarsHeld = 12 };
        var pend2 = new List<(Position Pos, ActivePositionDecision Decision)>();
        var d2 = tel.ApplyPistaA(q2, st, new H1Bar { Symbol = "SYN", BidC = 100.4m, AskC = 100.42m }, 0m, 0m, 1m, pend2);
        tel.ObserveFamily("T", "PISTAB_B2_VOLREGIME");
        var legs = new List<ClosedCycle> { new() { Id = "T", Symbol = "SYN", Horizon = 24, ExitMs = end - 86_400_000L, ExitReason = "HORIZON", GrossMidEur = 1m, NetEur = 1m } };
        var t = tel.Telemetry(end, legs, canonical);
        var r4 = (Dictionary<string, object?>)t["rule4TimeStopState"]!;
        var fh = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)t["symbolMonthExitReasonFamilyHorizon"]!)["rows"]!;
        var off = P("{" + A + ", \"expAbPistaATimeStopMode\": \"AdverseOnly\"}").Telemetry(end, legs, canonical);
        check(!d2 && pend2.Count == 0 && (long)r4["predicateTrueEvaluations"]! == 1 && (long)r4["suppressedByMode"]! == 1 && (long)r4["applied"]! == 0 &&
              fh.Count == 1 && (string)fh[0]["family"]! == "PISTAB_B2_VOLREGIME" && (int)fh[0]["horizonBars"]! == 24 &&
              t["combinedPassiveTelemetry"] is true && (string)t["pistaATimeStopMode"]! == "AdverseOnly" &&
              !off.ContainsKey("rule4TimeStopState") && !off.ContainsKey("v1v2PassiveTelemetry"),
            $"EXPABC1V1V2_W2E_PASSIVE_RULE4_STATE_AND_FAMILY_HORIZON (suppressed {r4["suppressedByMode"]}, rows {fh.Count})");
        SelfTestV3(check, canonical, end);
        SelfTestV4(check, canonical, end);
        SelfTestV5(check, canonical, end);
        SelfTestV6(check, canonical, end);
        SelfTestEd60Family(check, canonical, end);
        ExpEd60Forensic.SelfTest(check);
    }

    private static NativeObservedContractTerms Contract(decimal minUnits, decimal stepUnits) => new(
        "SYN", "EUR", 0L, minUnits, stepUnits, 1_000_000m, 100_000m, 0, 0L, 0, 0L, null, 0, null, null, null, null, null, null, null, null, null);
}
