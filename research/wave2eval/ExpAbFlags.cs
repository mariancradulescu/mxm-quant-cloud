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
internal sealed class ExpAbFlags
{
    internal const string ConfigPassive = "expAbPassiveTelemetry";
    internal const string ConfigPistaA = "expAbPistaAAsymmetricExit";
    internal const string ConfigPistaB = "expAbPistaBSignalEngine";
    // EXP-AB+C1 combined Dev profile (opt-in, default OFF): passive symbol x exit-month x exit-reason aggregates. Observer only.
    internal const string ConfigCombined = "expAbC1CombinedPassiveTelemetry";
    internal const string Scope = "DEV_WAVE2EVAL_ONLY";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal bool Passive { get; }
    internal bool PistaA { get; }
    internal bool PistaB { get; }
    internal bool Combined { get; }
    internal bool Enabled => Passive || PistaA || PistaB || Combined;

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

    private ExpAbFlags(bool passive, bool a, bool b, bool combined = false)
    {
        Combined = combined;
        Passive = passive || combined; // the combined profile always carries the decision-neutral passive telemetry
        PistaA = a;
        PistaB = b;
        if (a) ValidatePistaAConfig(_aCfg);
        if (b) ValidatePistaBConfig(CausalPistaBConfig.Preregistered);
        _bEngine = b ? new CausalPistaBSignalEngine(CausalPistaBConfig.Preregistered) : null;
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

    internal static ExpAbFlags Parse(JsonElement cfg) => new(
        ReadBool(cfg, ConfigPassive, "INPUT_EXP_AB_PASSIVE_FLAG_INVALID"),
        ReadBool(cfg, ConfigPistaA, "INPUT_EXP_AB_PISTA_A_FLAG_INVALID"),
        ReadBool(cfg, ConfigPistaB, "INPUT_EXP_AB_PISTA_B_FLAG_INVALID"),
        ReadBool(cfg, ConfigCombined, "INPUT_EXP_AB_C1_COMBINED_FLAG_INVALID"));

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
        var set = _bEngine.OnTimestampClosed(closeTime, bars, s => terms.TryGetValue(s, out var t) ? t.AssetClass : string.Empty);
        _bSteps++;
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
        var dec = CausalAsymmetricExitPolicy.Step(_aCfg, state, new CausalAsymmetricExitBar(curPx, p.BarsHeld, p.Horizon, costCover,
            p.Units, st.Contract.MinimumUnits, st.Contract.VolumeStepUnits));
        _aEvaluations++;
        if (!dec.InputValid) { _aInvalid++; return false; }
        _aState[p.Id] = dec.NextState;
        if (dec.BreakEvenArmedNow) _aBreakEvenArmed++;
        if (dec.StopTargetDeferredCrossed) _aDeferredCrossed++;
        if (dec.StopTightened)
        {
            // anti-relaxation against the stop actually in force on the position (fail-closed, never a looser stop)
            if (!CausalAsymmetricExitPolicy.IsStrictlyTighter(p.Direction, dec.StopForNextBar, p.StopPrice)) throw new Wave2Failure("EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED");
            p.StopPrice = dec.StopForNextBar; // applies from the next M5 bar only
            _aStopTightenings++;
        }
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
                ["preregisteredLiteralsVerified"] = CausalPistaBConfig.IsPreregistered(bc),
            };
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
    }

    private static NativeObservedContractTerms Contract(decimal minUnits, decimal stepUnits) => new(
        "SYN", "EUR", 0L, minUnits, stepUnits, 1_000_000m, 100_000m, 0, 0L, 0, 0L, null, 0, null, null, null, null, null, null, null, null, null);
}
