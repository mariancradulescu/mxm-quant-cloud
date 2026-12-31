// MXM resume 2026-12-24 — PR #1279: Replay/Cloud causal HOLD/REDUCE/CLOSE follow ExecutiveDecisionSet.ManagementSignals
// (Wave2Eval on main 5ff3af1f, PR #1276 E14/E180). Deterministic synthetic checks only. Not an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityManagementSignalsChecks
{
    private const string Binding = "ctrader-parity-management-signals-account";
    private const decimal Tol = 0.000000000001m;

    private readonly record struct Pred(bool Computable, decimal ResidualAfterCloseCost);

    internal static void Run(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR3_REPLAY",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CPR3_CLOUD", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var dirById = new Dictionary<string, int>(StringComparer.Ordinal);
        CloudBrokerLedgerSnapshot LedgerFromReplay(long at)
        {
            var pos = new List<CloudBrokerOpenPositionRaw>();
            foreach (var v in replay.OpenPositionViews)
            {
                // Val 1C: same mirror rules as CPR-14 (CtraderParityCloudReplayRemediationChecks): a same-bar entry is not yet on the
                // broker ledger at this closed bar; the mirrored position carries its close commission; the ledger carries real equity.
                if (at != 0L && v.EntryTimeUtcMs == at) continue;
                if (!labels.TryGetValue(v.Id, out var lab))
                {
                    lab = CleanSlateOrderLabel.Format(v.HorizonBars, v.Symbol, v.Direction, v.EntryTimeUtcMs);
                    labels[v.Id] = lab;
                }
                dirById[v.Id] = v.Direction;
                var (cc, mc) = CtraderParityCloudReplayRemediationChecks.ReplayCloseCosts(replay, v.Id);
                pos.Add(new CloudBrokerOpenPositionRaw(v.Id, v.Symbol, v.Factor, "CLEAN_SLATE", v.Direction, v.VolumeUnits, v.EntryTimeUtcMs,
                    v.EntryPrice, v.StopPrice, 0.0001m, 1.0m, 0.002m, false, 0m, cc, mc, 0m, v.MarginEur, 0m, v.BarsHeld, lab));
            }
            var used = pos.Sum(p => p.MarginEur);
            var eq = at == 0L ? equity : replay.PeakEngine.CurrentEquityEur;
            return new CloudBrokerLedgerSnapshot(Binding, "EUR", at, equity, eq, used, Math.Max(0m, eq - used),
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), pos);
        }
        cloud.ReconstructFromBrokerLedger(LedgerFromReplay(0L), initialBalanceOverrideEur: equity);
        var barsByTs = new Dictionary<long, Dictionary<string, CleanSlateReplayBar>>();
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            barsByTs[ts] = row.ToDictionary(b => b.Symbol, StringComparer.Ordinal);
            replay.StepTimestamp(ts, row);
            cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), LedgerFromReplay(ts));
        }

        static string Key(CausalRlsSignalCandidate x) => x.Symbol + "|" + x.HorizonHours + "|" + x.Direction + "|" + x.EdgeLcbBps.ToString("R") + "|" + x.ScoreLowerBound.ToString("R");

        // Independent transcription of the Wave2Eval residual rule for an aligned best signal:
        // residualEur = notional × |EdgeLcbBps| / 1e4; recorded value = residualEur − closeCostEur.
        Pred PredictAligned(CausalManagedKey k, IReadOnlyList<CausalRlsSignalCandidate> sigs)
        {
            var best = CleanSlateCausalActiveManagement.SelectBestManagementSignal(sigs, k.Symbol);
            if (best is null || best.Direction != k.Direction) return new Pred(false, 0m);
            var residual = k.Notional * (decimal)(Math.Abs(best.EdgeLcbBps) / 10_000d);
            return new Pred(true, residual - k.CloseCost);
        }

        (int evaluated, int listsDiffer, int discriminating, int matchMgmt, int matchExecOnly, int notComputable) Analyze(
            IReadOnlyList<(long TimestampUtcMs, CausalActiveManagementDecision Decision)> decisions,
            IReadOnlyList<ExecutiveDecisionSet> sets)
        {
            var byTs = sets.GroupBy(s => s.DecisionTimeUtcMs).ToDictionary(g => g.Key, g => g.Last());
            int evaluated = 0, listsDiffer = 0, discriminating = 0, matchMgmt = 0, matchExecOnly = 0, notComputable = 0;
            foreach (var (ts, d) in decisions)
            {
                if (!d.Decision.InputValid) continue;
                if (!byTs.TryGetValue(ts, out var set)) continue;
                if (!barsByTs.TryGetValue(ts, out var bars) || !bars.TryGetValue(d.Symbol, out var bar)) continue;
                if (!dirById.TryGetValue(d.PositionId, out var dir)) continue;
                evaluated++;
                var differs = !set.ManagementSignals.Select(Key).SequenceEqual(set.ExecutableSignals.Select(Key));
                if (differs) listsDiffer++;
                var vol = d.Decision.CloseVolume + d.Decision.RemainingVolume;
                if (d.Action == ActivePositionAction.Close) vol = d.Decision.CloseVolume > 0m ? d.Decision.CloseVolume : vol;
                var fx = bar.EurPerUnitPerPrice;
                var curPx = dir > 0 ? bar.Bid : bar.Ask;
                var exitHalf = Math.Max(0m, (bar.Ask - bar.Bid) * 0.5m) * vol * fx;
                var exitComm = Math.Max(vol * bar.CloseCostPerUnitEur, bar.MinimumCommissionEur);
                var exitSlip = bar.AdverseSlippagePrice * vol * fx;
                var k = new CausalManagedKey(d.Symbol, dir, vol * curPx * fx, Math.Max(0m, exitHalf + exitComm + exitSlip));
                var pm = PredictAligned(k, set.ManagementSignals);
                var pe = PredictAligned(k, set.ExecutableSignals);
                if (!pm.Computable || !pe.Computable) { notComputable++; continue; }
                if (Math.Abs(pm.ResidualAfterCloseCost - pe.ResidualAfterCloseCost) <= Tol) continue;
                discriminating++;
                var rec = d.Decision.ResidualNetEdgeAfterCloseCostEur;
                var mOk = Math.Abs(rec - pm.ResidualAfterCloseCost) <= Tol;
                var eOk = Math.Abs(rec - pe.ResidualAfterCloseCost) <= Tol;
                if (mOk) matchMgmt++;
                if (eOk && !mOk) matchExecOnly++;
            }
            return (evaluated, listsDiffer, discriminating, matchMgmt, matchExecOnly, notComputable);
        }

        var r = Analyze(replay.ActiveManagementDecisions, replay.ExecutiveDecisions);
        var c = Analyze(cloud.ActiveManagementDecisions, cloud.ExecutiveDecisions);
        var setDiffReplay = replay.ExecutiveDecisions.Count(s => !s.ManagementSignals.Select(Key).SequenceEqual(s.ExecutableSignals.Select(Key)));

        check(setDiffReplay > 0 && r.listsDiffer > 0 && c.listsDiffer > 0,
            $"CPR3-1: fixture separates ManagementSignals from ExecutableSignals (timestamps differing={setDiffReplay}/{replay.ExecutiveDecisions.Count}; management evaluations at differing timestamps replay={r.listsDiffer}, cloud={c.listsDiffer})");
        check(r.discriminating > 0 && r.matchMgmt == r.discriminating && r.matchExecOnly == 0,
            $"CPR3-2: Replay HOLD/REDUCE/CLOSE residual follows ManagementSignals, never ExecutableSignals, where the two predict different residuals (discriminating={r.discriminating}, matchesManagement={r.matchMgmt}, matchesExecutableOnly={r.matchExecOnly}, evaluated={r.evaluated})");
        check(c.discriminating > 0 && c.matchMgmt == c.discriminating && c.matchExecOnly == 0,
            $"CPR3-3: Cloud HOLD/REDUCE/CLOSE residual follows ManagementSignals, never ExecutableSignals, where the two predict different residuals (discriminating={c.discriminating}, matchesManagement={c.matchMgmt}, matchesExecutableOnly={c.matchExecOnly}, evaluated={c.evaluated})");

        string Line((long TimestampUtcMs, CausalActiveManagementDecision Decision) x) =>
            $"{x.TimestampUtcMs}|{x.Decision.PositionId}|{x.Decision.Symbol}|{x.Decision.Action}|{x.Decision.Decision.ExitReason}|{x.Decision.Decision.ReasonCode}|{x.Decision.Decision.CloseVolume}|{x.Decision.Decision.RemainingVolume}";
        var rl = replay.ActiveManagementDecisions.Select(Line).ToList();
        var cl = cloud.ActiveManagementDecisions.Select(Line).ToList();
        check(rl.Count > 0 && rl.SequenceEqual(cl),
            $"CPR3-4: Replay == Cloud management decision stream with ManagementSignals (replay={rl.Count}, cloud={cl.Count})");

        // Entries stay on ExecutableSignals: every emitted executive candidate is an executable signal of its timestamp.
        var execKeys = replay.ExecutiveDecisions.ToDictionary(s => s.DecisionTimeUtcMs,
            s => new HashSet<string>(s.ExecutableSignals.Select(x => x.Symbol + "|" + x.HorizonHours), StringComparer.Ordinal));
        var emittedNotExecutable = replay.ExecutiveEmittedCandidates.Count(e =>
            !execKeys.TryGetValue(e.DecisionTimeUtcMs, out var ks) || !ks.Contains(e.Candidate.Symbol + "|" + e.HorizonHours));
        check(replay.ExecutiveEmittedCandidates.Count > 0 && emittedNotExecutable == 0,
            $"CPR3-5: entry candidates remain sourced from ExecutableSignals (emitted={replay.ExecutiveEmittedCandidates.Count}, notExecutable={emittedNotExecutable})");
    }

    private readonly record struct CausalManagedKey(string Symbol, int Direction, decimal Notional, decimal CloseCost);

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open);
}
