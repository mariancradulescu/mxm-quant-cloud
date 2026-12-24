// MXM resume 2026-12-24 — PR #1279: IA-CP-m2, Wave2Eval SKIP_UNEXECUTED_ACTIVE_CLOSE parity in Replay, Cloud and the
// emitted-candidate digest. The planned active CLOSE is produced by CleanSlateActivePositionManager through the normal
// decision path (CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM); nothing is injected. Deterministic SYNTHETIC fixture.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityUnexecutedActiveCloseChecks
{
    private const long HourMs = 3_600_000L;
    private const long DecisionTs = 2_160_000_000L; // manager CLOSE on CS-6, entry CS-16 decided on the same close
    private const string CloseId = "CS-6";
    private const string EntryId = "CS-16";
    private const long ReduceTs = 2_026_800_000L;   // manager REDUCE on CS-7, entry CS-8 decided on the same close
    private const string ReduceId = "CS-7";
    private const string ReduceEntryId = "CS-8";
    private const decimal Equity = 1000m;

    private static List<List<CleanSlateReplayBar>> Fixture()
    {
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream().Select(r => r.ToList()).ToList();
        // Periodic synthetic range spikes (volatility expansion) so the manager escalates a blocked partial reduce to CLOSE.
        for (var s = 0; s < stream.Count; s++)
            if (s % 60 >= 55)
                for (var k = 0; k < stream[s].Count; k++)
                {
                    var b = stream[s][k];
                    var mid = (b.Bid + b.Ask) / 2m;
                    stream[s][k] = b with { High = Math.Max(b.High, mid * 1.02m), Low = Math.Min(b.Low, mid * 0.98m) };
                }
        return stream;
    }

    private static List<List<CleanSlateReplayBar>> WithoutOpen(List<List<CleanSlateReplayBar>> stream, long ts, string symbol)
    {
        var s2 = stream.Select(r => r.ToList()).ToList();
        var i = s2.FindIndex(r => r[0].TimestampUtcMs == ts);
        var j = s2[i].FindIndex(b => b.Symbol == symbol);
        s2[i][j] = s2[i][j] with { Open = null }; // no observed next open: Wave2Eval fail-closed unexecuted
        return s2;
    }

    private static CleanSlateCoreSession RunReplay(List<List<CleanSlateReplayBar>> stream)
    {
        var r = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));
        foreach (var row in stream) r.StepTimestamp(row[0].TimestampUtcMs, row);
        return r;
    }

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open);

    // Ledger observation instant. PostFillClose: ledger built from Replay state AFTER StepTimestamp(ts) (positions closed at the
    // open of bar ts are already gone). PreFillOpen: ledger built from Replay state BEFORE StepTimestamp(ts), i.e. the broker book
    // at the open of bar ts before any fill of that open (cBot OnBar runs when the new bar opens).
    private enum LedgerAt { PostFillClose, PreFillOpen }

    private sealed record CloudRun(CleanSlateCloudStatelessAdapter Cloud, List<(long Ts, CloudActiveManagementIntent Intent)> Management,
        int Halts, Dictionary<long, List<string>> LedgerIdsAt,
        Dictionary<long, List<CloudAdvisoryOrderIntent>> IntentsAt, Dictionary<long, List<CloudEvaluatedDecision>> DecisionsAt);

    /// <summary>Cloud fed with the broker ledger a stateless adapter would observe: positions decided before this close
    /// (entries decided at this close are still pending entries, filled at the next open).</summary>
    private static CloudRun RunCloud(List<List<CleanSlateReplayBar>> stream, LedgerAt ledgerAt = LedgerAt.PostFillClose,
        string? dropBeforeFillId = null, long dropAtTs = 0)
    {
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CPR9", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });
        cloud.ReconstructFromBrokerLedger(new CloudBrokerLedgerSnapshot("acct", "EUR", 0, Equity, Equity, 0, Equity,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>()),
            initialBalanceOverrideEur: Equity);
        var mgmt = new List<(long, CloudActiveManagementIntent)>();
        var intentsAt = new Dictionary<long, List<CloudAdvisoryOrderIntent>>();
        var decisionsAt = new Dictionary<long, List<CloudEvaluatedDecision>>();
        var ledgerIds = new Dictionary<long, List<string>>();
        var halts = 0;
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            var pre = replay.OpenPositionViews.ToList();
            replay.StepTimestamp(ts, row);
            var eq = replay.ExecutiveDecisions[^1].Partition.EquityEur;
            var deals = replay.BuildResult().BrokerRealizedDeals.Where(d => d.TimestampUtcMs <= ts)
                .Select(d => new CloudBrokerDealRaw(d.DealId + 1, d.TimestampUtcMs, d.Symbol, d.NetProfitEur, AfterSameTimestampCashFlows: d.AfterSameTimestampCashFlows)).ToList();
            var source = ledgerAt == LedgerAt.PreFillOpen && (ts == DecisionTs + HourMs || ts == ReduceTs + HourMs) ? pre : replay.OpenPositionViews;
            var pos = source.Where(p => p.EntryTimeUtcMs < ts).Where(p => !(dropBeforeFillId is not null && ts == dropAtTs && p.Id == dropBeforeFillId)).Select(p =>
            {
                var b = row.FirstOrDefault(x => x.Symbol == p.Symbol) ?? row[0];
                return new CloudBrokerOpenPositionRaw(p.Id, p.Symbol, p.Factor, "TREND", p.Direction, p.VolumeUnits, p.EntryTimeUtcMs,
                    p.EntryPrice, p.StopPrice, b.AdverseSlippagePrice, b.EurPerUnitPerPrice, b.GapFractionQ99, b.CanCrossClose,
                    0m, 0m, 0m, 0m, p.MarginEur, 0m, p.BarsHeld, CleanSlateOrderLabel.Format(p.HorizonBars, p.Symbol, p.Direction, p.EntryTimeUtcMs));
            }).ToList();
            var bal = Equity + deals.Sum(d => d.NetProfitEur);
            if (pos.Count > 0) pos[0] = pos[0] with { FloatingNetProfitEur = eq - bal };
            var m = pos.Sum(p => p.MarginEur);
            var led = new CloudBrokerLedgerSnapshot("acct", "EUR", ts, bal, eq, m, eq - m, Array.Empty<CloudBrokerCashFlowRaw>(), deals, pos);
            ledgerIds[ts] = pos.Select(p => p.PositionId).ToList();
            var res = cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), led);
            if (res.State != CloudStatelessOperationalState.Operational) halts++;
            foreach (var mi in res.ActiveManagementIntents ?? Array.Empty<CloudActiveManagementIntent>()) mgmt.Add((ts, mi));
            intentsAt[ts] = res.AdvisoryOrderIntents.ToList();
            decisionsAt[ts] = res.Decisions.ToList();

        }
        return new CloudRun(cloud, mgmt, halts, ledgerIds, intentsAt, decisionsAt);
    }

    private static bool ReplayHasEntry(CleanSlateCoreSession r, long ts, string id) =>
        r.BuildResult().ClosedCycles.Any(c => c.PositionId == id && c.EntryTimeUtcMs == ts) ||
        r.OpenPositionViews.Any(p => p.Id == id && p.EntryTimeUtcMs == ts);

    internal static void Run(Action<bool, string> check)
    {
        var fx = Fixture();

        // Reference run: the manager itself plans a full active CLOSE, executed at the next open.
        var exec = RunReplay(fx);
        var closeDec = exec.ActiveManagementDecisions.Where(d => d.TimestampUtcMs == DecisionTs && d.Decision.PositionId == CloseId).ToList();
        var closeCycle = exec.BuildResult().ClosedCycles.Where(c => c.PositionId == CloseId && c.ExitTimeUtcMs == DecisionTs + HourMs).ToList();
        check(closeDec.Count == 1 && closeDec[0].Decision.Action == ActivePositionAction.Close &&
              closeDec[0].Decision.Decision.ReasonCode == "CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM" &&
              closeCycle.Count == 1 && closeCycle[0].ExitReason == CleanSlateActivePositionManager.ExitReasonEmergencyVolatilityClose,
            $"CPR9-0: fixture produces a planned active CLOSE from CleanSlateActivePositionManager itself (decision={(closeDec.Count == 1 ? closeDec[0].Decision.Action + ":" + closeDec[0].Decision.Decision.ReasonCode : "none")}, fill={(closeCycle.Count == 1 ? closeCycle[0].ExitReason : "none")})");

        // Control A: executed active CLOSE -> the entry decided on the same close is kept.
        var execEntry = ReplayHasEntry(exec, DecisionTs, EntryId);
        check(execEntry && exec.HeldEntryFillsReleased == 1 && exec.HeldEntryFillsAbortedOnUnexecutedActiveClose == 0 &&
              exec.AbortedEmittedCandidates.Count == 0,
            $"CPR9-1: control, executed active CLOSE does not abandon the same-close entry (entryPresent={execEntry}, released={exec.HeldEntryFillsReleased}, aborted={exec.HeldEntryFillsAbortedOnUnexecutedActiveClose})");

        // Unexecuted planned CLOSE: no observed open on the fill bar.
        var unx = RunReplay(WithoutOpen(fx, DecisionTs + HourMs, "EURUSD"));
        var unxDec = unx.ActiveManagementDecisions.Where(d => d.TimestampUtcMs == DecisionTs && d.Decision.PositionId == CloseId).ToList();
        var unxEntry = ReplayHasEntry(unx, DecisionTs, EntryId);
        var unxCloseFilled = unx.BuildResult().ClosedCycles.Any(c => c.PositionId == CloseId && c.ExitTimeUtcMs == DecisionTs + HourMs &&
            c.ExitReason == CleanSlateActivePositionManager.ExitReasonEmergencyVolatilityClose);
        check(unxDec.Count == 1 && unxDec[0].Decision.Action == ActivePositionAction.Close && !unxCloseFilled &&
              unx.ActiveManagementUnexecuted >= 1 && !unxEntry && unx.HeldEntryFillsAbortedOnUnexecutedActiveClose == 1,
            $"CPR9-2: IA-CP-m2 Replay abandons the pending entry of the same decision when the planned active CLOSE is unexecuted (closeUnexecuted={!unxCloseFilled}, entryPresent={unxEntry}, aborted={unx.HeldEntryFillsAbortedOnUnexecutedActiveClose}, unexecuted={unx.ActiveManagementUnexecuted})");
        var abortedOk = unx.AbortedEmittedCandidates.Count == 1 && unx.AbortedEmittedCandidates[0].DecisionTimeUtcMs == DecisionTs &&
            unx.AbortedEmittedCandidates[0].Candidate.Symbol == "EURUSD" &&
            !unx.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" &&
                e.HorizonHours == unx.AbortedEmittedCandidates[0].HorizonHours);
        check(abortedOk && exec.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD"),
            $"CPR9-3: IA-CP-m2 Replay emitted-candidate digest drops exactly the abandoned entry (abortedEmitted={unx.AbortedEmittedCandidates.Count}, emittedAtDecisionInExecutedRun={exec.ExecutiveEmittedCandidates.Count(e => e.DecisionTimeUtcMs == DecisionTs)})");

        // Control B: unexecuted REDUCE does not trigger the abort.
        var red = RunReplay(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"));
        var redDec = red.ActiveManagementDecisions.Where(d => d.TimestampUtcMs == ReduceTs && d.Decision.PositionId == ReduceId).ToList();
        var redEntry = ReplayHasEntry(red, ReduceTs, ReduceEntryId);
        check(redDec.Count == 1 && redDec[0].Decision.Action == ActivePositionAction.Reduce && red.ActiveManagementUnexecuted >= 1 &&
              redEntry && red.HeldEntryFillsAbortedOnUnexecutedActiveClose == 0,
            $"CPR9-4: control, unexecuted REDUCE does not abandon the same-close entry (decision={(redDec.Count == 1 ? redDec[0].Decision.Action.ToString() : "none")}, unexecuted={red.ActiveManagementUnexecuted}, entryPresent={redEntry}, aborted={red.HeldEntryFillsAbortedOnUnexecutedActiveClose})");

        // Cloud: same fixture, manager CLOSE through the normal Cloud decision path.
        // Executed-CLOSE control observes the ledger at the open of the fill bar (before the fill removes CS-6).
        var cExec = RunCloud(fx, LedgerAt.PreFillOpen);
        var cUnx = RunCloud(WithoutOpen(fx, DecisionTs + HourMs, "EURUSD"));
        var cRed = RunCloud(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"), LedgerAt.PreFillOpen);
        var cClose = cUnx.Management.Where(x => x.Ts == DecisionTs && x.Intent.PositionId == CloseId).ToList();
        check(cExec.Halts == 0 && cUnx.Halts == 0 && cRed.Halts == 0 && cClose.Count == 1 &&
              cClose[0].Intent.Action == ActivePositionAction.Close && cClose[0].Intent.ReasonCode == "CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM",
            $"CPR9-5: Cloud manager emits the same planned active CLOSE (halts={cExec.Halts}/{cUnx.Halts}/{cRed.Halts}, intent={(cClose.Count == 1 ? cClose[0].Intent.Action + ":" + cClose[0].Intent.ReasonCode : "none")})");
        bool CloudStillEmitted(CloudRun c) => c.Cloud.AbortedEmittedCandidates.Count == 1 && c.Cloud.ExecutiveEmittedCandidates.Any(e =>
            e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" && e.HorizonHours == c.Cloud.AbortedEmittedCandidates[0].HorizonHours);
        var cUnxEmittedAtDecision = CloudStillEmitted(cUnx);
        var cExecEmittedAtDecision = cExec.Cloud.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD");
        check(cUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 1 && cUnx.Cloud.AbortedEmittedCandidates.Count == 1 &&
              cUnx.Cloud.AbortedEmittedCandidates[0].DecisionTimeUtcMs == DecisionTs && !cUnxEmittedAtDecision,
            $"CPR9-6: IA-CP-m2 Cloud abandons the pending entry and drops it from the emitted-candidate digest when the planned active CLOSE is unexecuted (aborted={cUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, abortedEmitted={cUnx.Cloud.AbortedEmittedCandidates.Count}, stillEmitted={cUnxEmittedAtDecision})");
        check(cExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 && cExecEmittedAtDecision &&
              cRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0,
            $"CPR9-7: Cloud controls, executed active CLOSE and unexecuted REDUCE do not abandon entries (executedCloseAborted={cExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, unexecutedReduceAborted={cRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, entryEmitted={cExecEmittedAtDecision})");

        // Replay/Cloud digest parity of the abandonment: same aborted candidate identity on both surfaces.
        var sameAborted = unx.AbortedEmittedCandidates.Count == 1 && cUnx.Cloud.AbortedEmittedCandidates.Count == 1 &&
            unx.AbortedEmittedCandidates[0].DecisionTimeUtcMs == cUnx.Cloud.AbortedEmittedCandidates[0].DecisionTimeUtcMs &&
            unx.AbortedEmittedCandidates[0].HorizonHours == cUnx.Cloud.AbortedEmittedCandidates[0].HorizonHours &&
            unx.AbortedEmittedCandidates[0].Candidate.Symbol == cUnx.Cloud.AbortedEmittedCandidates[0].Candidate.Symbol;
        check(sameAborted,
            $"CPR9-8: the abandoned emitted candidate is the same (decision, symbol, horizon) in Replay and Cloud (same={sameAborted})");

        // ask-oiqvvc: broker ledger observed at the OPEN of the fill bar, before any fill of that open (cBot OnBar runs when the
        // new bar opens). A position with an executed planned CLOSE is still in the ledger there; a position missing there
        // disappeared before the fill.
        const long FillTs = DecisionTs + HourMs;
        static bool H12(CloudAdvisoryOrderIntent i, long ts) => i.Symbol == "EURUSD" && i.HorizonBars == 12 && i.TimestampUtcMs == ts;
        var pExec = RunCloud(fx, LedgerAt.PreFillOpen);
        var pGone = RunCloud(fx, LedgerAt.PreFillOpen, CloseId, FillTs);
        var pGoneNoOpen = RunCloud(WithoutOpen(fx, FillTs, "EURUSD"), LedgerAt.PreFillOpen, CloseId, FillTs);
        var pUnx = RunCloud(WithoutOpen(fx, FillTs, "EURUSD"), LedgerAt.PreFillOpen);
        var pRed = RunCloud(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"), LedgerAt.PreFillOpen);
        var goneLedgerHasClose = pGone.LedgerIdsAt[FillTs].Contains(CloseId);
        var execLedgerHasClose = pExec.LedgerIdsAt[FillTs].Contains(CloseId);
        check(pGone.Halts == 0 && pGoneNoOpen.Halts == 0 && !goneLedgerHasClose && execLedgerHasClose &&
              pGone.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 1 && pGoneNoOpen.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 1 &&
              !pGone.Cloud.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" && e.HorizonHours == 12) &&
              pGone.Cloud.ExecutiveEmittedCandidateDigest != pExec.Cloud.ExecutiveEmittedCandidateDigest,
            $"CPR9-9: Cloud treats a planned active CLOSE as unexecuted when the position is missing from the ledger before the fill, horizon not due, Open present or absent (goneLedgerHasCS6={goneLedgerHasClose}, execLedgerHasCS6={execLedgerHasClose}, abortedGone={pGone.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, abortedGoneNoOpen={pGoneNoOpen.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose})");

        // Action path: the entry decided on the same close as a planned full CLOSE is withheld from AdvisoryOrderIntents at the
        // decision (the cBot submits every advisory intent immediately to DryRunExecutionGateway).
        var withheld = !pExec.IntentsAt[DecisionTs].Any(i => H12(i, DecisionTs)) && !pGone.IntentsAt[DecisionTs].Any(i => H12(i, DecisionTs)) &&
            !pUnx.IntentsAt[DecisionTs].Any(i => H12(i, DecisionTs)) &&
            pExec.DecisionsAt[DecisionTs].Any(d => d.Symbol == "EURUSD" && d.HorizonBars == 12 && d.Admitted);
        check(withheld,
            $"CPR9-10: Cloud withholds the advisory intent of the same-close entry at the decision while a planned active CLOSE is pending (withheld={withheld}, decisionIntents=[{string.Join(";", pExec.IntentsAt[DecisionTs].Select(i => i.Symbol + "/h" + i.HorizonBars))}])");
        var goneFillReadmit = pGone.IntentsAt[FillTs].Any(i => i.Symbol == "EURUSD" && i.HorizonBars == 12) ||
            pGone.DecisionsAt[FillTs].Any(d => d.Symbol == "EURUSD" && d.HorizonBars == 12 && d.Admitted);
        var unxFillReadmit = pUnx.IntentsAt[FillTs].Any(i => i.Symbol == "EURUSD" && i.HorizonBars == 12) ||
            pUnx.DecisionsAt[FillTs].Any(d => d.Symbol == "EURUSD" && d.HorizonBars == 12 && d.Admitted);
        var unxSkip = pUnx.DecisionsAt[FillTs].Any(d => d.Symbol == "EURUSD" && d.HorizonBars == 12 && !d.Admitted && d.Reason == "SKIP_UNEXECUTED_ACTIVE_CLOSE");
        var goneSkip = pGone.DecisionsAt[FillTs].Any(d => d.Symbol == "EURUSD" && d.HorizonBars == 12 && !d.Admitted && d.Reason == "SKIP_UNEXECUTED_ACTIVE_CLOSE");
        check(!goneFillReadmit && !unxFillReadmit && unxSkip && goneSkip &&
              pUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 1,
            $"CPR9-11: an abandoned entry is never submitted and is not re-admitted on the fill bar (goneReadmit={goneFillReadmit}, noOpenReadmit={unxFillReadmit}, goneSkip={goneSkip}, noOpenSkip={unxSkip})");
        var releasedOnce = pExec.IntentsAt[FillTs].Count(i => H12(i, DecisionTs)) == 1 &&
            pExec.IntentsAt.Where(kv => kv.Key != FillTs).All(kv => !kv.Value.Any(i => H12(i, DecisionTs)));
        check(pExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 && releasedOnce &&
              pExec.Cloud.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" && e.HorizonHours == 12),
            $"CPR9-12: control, executed active CLOSE releases the withheld advisory intent exactly once at the fill bar (aborted={pExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, releasedOnce={releasedOnce})");
        var redImmediate = pRed.IntentsAt[ReduceTs].Any(i => H12(i, ReduceTs));
        check(pRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 && redImmediate,
            $"CPR9-13: control, unexecuted REDUCE does not withhold or abandon the same-close advisory intent (aborted={pRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, emittedAtDecision={redImmediate})");
    }
}
