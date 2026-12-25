using System.Globalization;
using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-AB 2x2 factorial (OPT-IN, default OFF). Config keys (booleans; any other JSON type fails closed):
///  - "expAbPassiveTelemetry": decision-neutral telemetry only (dynamic monetary roles, MFE/giveback on executed positions);
///  - "expAbPistaAAsymmetricExit": Track A, causal asymmetric exit (Mxm.Core CausalAsymmetricExitPolicy) - decision-changing;
///  - "expAbPistaBSignalEngine": Track B, B1+B2 causal engines (Mxm.Core CausalPistaBSignalEngine) replace CompactAlpha H1
///    as the ENTRY signal source; tradability = canonical UniversePartition at E_t - decision-changing.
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
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal bool Passive { get; }
    internal bool PistaA { get; }
    internal bool PistaB { get; }
    internal bool Enabled => Passive || PistaA || PistaB;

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

    private ExpAbFlags(bool passive, bool a, bool b)
    {
        Passive = passive;
        PistaA = a;
        PistaB = b;
        _bEngine = b ? new CausalPistaBSignalEngine(CausalPistaBConfig.Preregistered) : null;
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
        ReadBool(cfg, ConfigPistaB, "INPUT_EXP_AB_PISTA_B_FLAG_INVALID"));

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
        _bFeedAbsent += set.B2UnconfirmedFeedAbsent; _bAbstainExp += set.B2AbstainExpansion;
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
            if (p.Direction > 0 ? dec.StopForNextBar <= p.StopPrice : dec.StopForNextBar >= p.StopPrice) throw new Wave2Failure("EXP_AB_PISTA_A_STOP_RELAXATION_REFUSED");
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

    internal Dictionary<string, object?> Telemetry(long windowEndMs, IReadOnlyList<ClosedCycle> closed)
    {
        foreach (var c in closed)
            if (c.ExitMs > windowEndMs && c.ExitReason != "END_OF_WINDOW") throw new Wave2Failure("EXP_AB_EXIT_AFTER_WINDOW_END");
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
            ["riskLimitsChanged"] = false,
            ["ownerSpecChanged"] = false,
            ["softDemotedRelaxed"] = false,
            ["xixaBreakerRelaxed"] = false,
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
                    ["energyConfirm"] = new[] { bc.EnergyConfirmA, bc.EnergyConfirmB }, ["confirmLookbackBars"] = bc.ConfirmLookbackBars },
                ["stop"] = new Dictionary<string, object?> { ["sigmaMultiple"] = bc.StopSigmaMultiple, ["min"] = bc.MinStopFraction, ["max"] = bc.MaxStopFraction },
                ["universe"] = "ALL_CUSTODIED_SYMBOLS_IN_RUN; TRADABLE = UniversePartition(E_t).ExecutableUniverse; NO HARDCODED SYMBOL LIST",
            };
            t["pistaBCounters"] = new Dictionary<string, object?>
            {
                ["steps"] = _bSteps, ["b1Emitted"] = _bB1, ["b2Emitted"] = _bB2, ["b2RejectedByConfirmation"] = _bRejConf,
                ["b2RejectedStaleConfirmation"] = _bRejStale, ["b2UnconfirmedFeedAbsent"] = _bFeedAbsent, ["b2AbstainExpansion"] = _bAbstainExp,
                ["tradableSignalsPassedToPipeline"] = _bTradablePassed, ["informationalOnlySignalsNeverOrdered"] = _bInformationalDropped,
                ["excludedSymbolSignalsDropped"] = _bExcludedDropped,
                ["ignoredFutureBars"] = _bEngine.IgnoredFutureBars,
                ["byMonth"] = _bByMonth.Select(kv => new Dictionary<string, object?> { ["month"] = kv.Key, ["b1Emitted"] = kv.Value[0], ["b2Emitted"] = kv.Value[1],
                    ["tradablePassed"] = kv.Value[2], ["informationalOnlyDropped"] = kv.Value[3] }).ToList(),
                ["bySymbol"] = _bBySymbol.Select(kv => new Dictionary<string, object?> { ["symbol"] = kv.Key, ["emitted"] = kv.Value[0], ["tradablePassed"] = kv.Value[1],
                    ["informationalOnlyDropped"] = kv.Value[2] }).ToList(),
            };
        }
        return t;
    }
}
