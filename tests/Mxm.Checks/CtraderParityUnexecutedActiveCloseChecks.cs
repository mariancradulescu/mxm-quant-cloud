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

    private sealed record CloudRun(CleanSlateCloudStatelessAdapter Cloud, List<(long Ts, CloudActiveManagementIntent Intent)> Management,
        int Halts, Dictionary<long, List<string>> LedgerIdsAt);

    /// <summary>Cloud fed with the broker ledger a stateless adapter would observe: positions decided before this close
    /// (entries decided at this close are still pending entries, filled at the next open).</summary>
    private static CloudRun RunCloud(List<List<CleanSlateReplayBar>> stream)
    {
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CPR9", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });
        cloud.ReconstructFromBrokerLedger(new CloudBrokerLedgerSnapshot("acct", "EUR", 0, Equity, Equity, 0, Equity,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>()),
            initialBalanceOverrideEur: Equity);
        var mgmt = new List<(long, CloudActiveManagementIntent)>();
        var ledgerIds = new Dictionary<long, List<string>>();
        var halts = 0;
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            replay.StepTimestamp(ts, row);
            var eq = replay.ExecutiveDecisions[^1].Partition.EquityEur;
            var deals = replay.BuildResult().BrokerRealizedDeals.Where(d => d.TimestampUtcMs <= ts)
                .Select(d => new CloudBrokerDealRaw(d.DealId + 1, d.TimestampUtcMs, d.Symbol, d.NetProfitEur, AfterSameTimestampCashFlows: d.AfterSameTimestampCashFlows)).ToList();
            var pos = replay.OpenPositionViews.Where(p => p.EntryTimeUtcMs < ts).Select(p =>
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
        }
        return new CloudRun(cloud, mgmt, halts, ledgerIds);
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
        var cExec = RunCloud(fx);
        var cUnx = RunCloud(WithoutOpen(fx, DecisionTs + HourMs, "EURUSD"));
        var cRed = RunCloud(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"));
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
    }
}
