// MXM resume 2026-12-24 — Cloud multi-symbol feed + causal HOLD/REDUCE/CLOSE in Replay and Cloud.
// Deterministic synthetic checks only (fixed LCG, no clocks, no storage, no OOS data). Not an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityCloudReplayRemediationChecks
{
    private const long HourMs = 3_600_000L;
    private const string Binding = "ctrader-parity-remediation-account";

    internal static void Run(Action<bool, string> check)
    {
        CheckSharedDecisionMatchesWave2EvalFormula(check);
        CheckMultiSymbolSynchronization(check);
        CheckReplayCloudManagementParity(check);
        CheckReplayFillWindow(check);
        CheckPartialReduceEdgeScaling(check);
    }

    private static void CheckReplayFillWindow(Action<bool, string> check)
    {
        const long H = HourMs;
        long d = 500 * H;
        check(CleanSlateCoreSession.IsWithinWave2FillWindow(d, d + H) &&
              CleanSlateCoreSession.IsWithinWave2FillWindow(d, d + 2 * H - 1) &&
              !CleanSlateCoreSession.IsWithinWave2FillWindow(d, d + 2 * H) &&
              !CleanSlateCoreSession.IsWithinWave2FillWindow(d, d + H - 1),
            "CPR2-1: Replay fill window == Wave2Eval NextExecutableBar window [closeTime, closeTime + H1)");

        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR2_FILL",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        foreach (var row in stream) replay.StepTimestamp(row[0].TimestampUtcMs, row);
        var decisions = replay.ActiveManagementDecisions
            .Where(x => x.Decision.Decision.InputValid && x.Decision.Action != ActivePositionAction.Hold)
            .ToList();
        var cycles = replay.BuildResult().ClosedCycles;
        var activeCycles = cycles.Where(c => c.ExitReason.StartsWith("ACTIVE_", StringComparison.Ordinal) ||
                                            c.ExitReason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce).ToList();
        var badTiming = 0;
        foreach (var c in activeCycles)
        {
            var matched = decisions.Any(x => x.Decision.PositionId == c.PositionId &&
                c.ExitTimeUtcMs >= x.TimestampUtcMs + H && c.ExitTimeUtcMs < x.TimestampUtcMs + 2 * H);
            if (!matched) badTiming++;
        }
        check(replay.ActiveManagementPendingRegistered > 0 && activeCycles.Count > 0 && badTiming == 0,
            $"CPR2-2: every Replay ACTIVE_*/PARTIAL_ACTIVE_REDUCE fill occurs inside the Wave2Eval latency window of its decision (registered={replay.ActiveManagementPendingRegistered}, fills={activeCycles.Count}, badTiming={badTiming}, unexecuted={replay.ActiveManagementUnexecuted})");

        // Gap: drop the bar immediately after a decision -> the pending order must not fill late.
        var gapReplay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR2_GAP",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var decisionBars = new HashSet<long>(decisions.Select(x => x.TimestampUtcMs));
        long? skipped = null;
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            if (skipped is null && decisionBars.Contains(ts - H) && ts - H >= stream[0][0].TimestampUtcMs)
            {
                skipped = ts; // omit the first bar of the fill window
                continue;
            }
            gapReplay.StepTimestamp(ts, row);
        }
        var gapCycles = gapReplay.BuildResult().ClosedCycles.Where(c => c.ExitReason.StartsWith("ACTIVE_", StringComparison.Ordinal) ||
                                            c.ExitReason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce).ToList();
        var lateFill = skipped is long sk && gapCycles.Any(c => c.ExitTimeUtcMs == sk + H &&
            decisions.Any(x => x.Decision.PositionId == c.PositionId && x.TimestampUtcMs == sk - H));
        check(skipped is not null && gapReplay.ActiveManagementUnexecuted > 0 && !lateFill,
            $"CPR2-3: missing bar in the fill window -> PendingClose unexecuted, no late fill (skipped={skipped}, unexecuted={gapReplay.ActiveManagementUnexecuted}, lateFill={lateFill})");
    }

    private static void CheckPartialReduceEdgeScaling(Action<bool, string> check)
    {
        // Wave2Eval: InitialExpectedEdgeEur_entry = perUnit * entryVolume; each ReducePartial multiplies by (1 - ratio).
        // Therefore after any sequence of partial reductions InitialExpectedEdgeEur == perUnit * currentVolume.
        ulong st = 0x1234567UL;
        double Next() { st = st * 6364136223846793005UL + 1442695040888963407UL; return (st >> 11) / (double)(1UL << 53); }
        var mismatches = 0;
        for (var i = 0; i < 500; i++)
        {
            var perUnit = (decimal)(Next() * 0.01);
            var entryVol = 1000m * (2 + (int)(Next() * 8));
            var edge = Math.Max(0m, perUnit * entryVol);
            var vol = entryVol;
            var k = (int)(Next() * 4);
            for (var j = 0; j < k && vol > 1000m; j++)
            {
                var closeUnits = 1000m;
                if (closeUnits >= vol) break;
                var ratio = closeUnits / vol;
                vol -= closeUnits;
                edge *= 1m - ratio;
            }
            var reconstructedFromCurrentVolume = Math.Max(0m, perUnit * vol);
            if (Math.Abs(edge - reconstructedFromCurrentVolume) > 0.0000000001m) mismatches++;
        }
        check(mismatches == 0, $"CPR2-4: Wave2Eval rescaled InitialExpectedEdgeEur after partial reductions == perUnitNetEdge * currentVolume (mismatches={mismatches}/500)");
    }

    // ---- Reference: literal transcription of the Wave2Eval in-loop APM input construction (main 0e85f67d). ----
    private static (double, decimal) Wave2Residual(int pd, int sd, double conf, double edge, double baseBps, decimal baseEur, decimal notional, double rev)
    {
        if (sd == pd) { var a = Math.Abs(edge); return (a, notional * (decimal)(a / 10_000d)); }
        if (conf >= rev) { var r = -Math.Abs(edge); return (r, notional * (decimal)(r / 10_000d)); }
        var atten = Math.Clamp(1d - conf, 0d, 1d);
        return (baseBps * atten, baseEur * (decimal)atten);
    }

    private static ActivePositionDecision Wave2Reference(
        CausalManagedPositionInput p, IReadOnlyList<CausalRlsSignalCandidate> sigs,
        IReadOnlyList<CompetingCandidateSnapshot> competing, decimal freeMargin, decimal freeRisk)
    {
        var curPx = p.Direction > 0 ? p.Bid : p.Ask;
        var exitHalf = Math.Max(0m, (p.Ask - p.Bid) * 0.5m) * p.VolumeUnits * p.EurPerUnitPerPrice;
        var closeCost = Math.Max(0m, exitHalf + p.ExitCommissionEstimateEur + p.ExitSlippageEstimateEur);
        var notional = p.VolumeUnits * curPx * p.EurPerUnitPerPrice;
        var closeCostBps = notional > 0m ? (double)(closeCost / notional * 10_000m) : 0d;
        var curVol = p.CurrentVolatilityBps;
        var entryVol = p.EntryVolatilityBps > 0d ? p.EntryVolatilityBps : curVol;
        var dir = p.Direction; var conf = 0d;
        var remFrac = (decimal)Math.Max(0, p.HorizonBars - p.BarsHeld) / Math.Max(1, p.HorizonBars);
        var resEur = p.InitialExpectedEdgeEur * remFrac;
        var resBps = notional > 0m ? (double)(resEur / notional * 10_000m) : 0d;
        var best = sigs.Where(s => s.Symbol == p.Symbol && s.Direction != 0 && s.EdgeLcbBps > 0d)
            .OrderByDescending(s => s.ScoreLowerBound).FirstOrDefault();
        if (best is not null)
        {
            dir = best.Direction;
            conf = Math.Clamp(best.ScoreLowerBound / (1d + best.ScoreLowerBound), 0d, 1d);
            (resBps, resEur) = Wave2Residual(p.Direction, dir, conf, best.EdgeLcbBps, resBps, resEur, notional, 0.55d);
        }
        var snap = new OpenPositionSnapshot(p.PositionId, p.Symbol, p.Direction, p.VolumeUnits, p.MinVolumeUnits, p.VolumeStepUnits,
            p.EntryPrice, curPx, p.UnrealizedNetEur, p.RealizedSoFarEur, resBps, resEur, dir, conf, closeCostBps, closeCost,
            curVol, entryVol, p.MarginUsedEur, p.RiskBudgetUsedEur, p.BarsHeld, p.BestUnrealizedNetEur, p.InitialExpectedEdgeEur);
        var cfg = new ActivePositionManagementConfig
        {
            SignalReversalMinConfidence = 0.55d, StrongReversalOverrideConfidence = 0.80d, MinHoldingBarsBeforeEdgeClose = 2,
            MinHoldingBarsBeforeRotation = 3, RequireNegativeResidualForEdgeClose = true, DegradationCloseThresholdEur = 0m,
            DegradationCloseFrictionMultiple = 1.50m, MinOpportunityAdvantageEur = 0.15m, MinOpportunityAdvantageBps = 8.0d,
            MinOpportunityFrictionMultiple = 2.00m,
        };
        return CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(snap, competing, freeMargin, freeRisk, cfg));
    }

    private static CausalRlsSignalCandidate Sig(string sym, int dir, int h, double lcb, double score) => new(
        sym, "COMPACT", "H1", h, dir, lcb + 2d, 1d, lcb, 1d, 0.004d, 0.01d, score, 50d, 50d, Array.Empty<double>());

    private static void CheckSharedDecisionMatchesWave2EvalFormula(Action<bool, string> check)
    {
        var cfg = CleanSlateCausalActiveManagement.Wave2AntiChurnConfig;
        check(cfg.SignalReversalMinConfidence == 0.55d && cfg.StrongReversalOverrideConfidence == 0.80d &&
              cfg.MinHoldingBarsBeforeEdgeClose == 2 && cfg.MinHoldingBarsBeforeRotation == 3 && cfg.RequireNegativeResidualForEdgeClose &&
              cfg.DegradationCloseFrictionMultiple == 1.50m && cfg.MinOpportunityAdvantageEur == 0.15m &&
              cfg.MinOpportunityAdvantageBps == 8.0d && cfg.MinOpportunityFrictionMultiple == 2.00m,
            "CPR-1: shared APM config bit-identical to Wave2Eval Wave2AntiChurnApmConfig");

        ulong st = 0xD1B54A32D192ED03UL;
        double Next() { st = st * 6364136223846793005UL + 1442695040888963407UL; return (st >> 11) / (double)(1UL << 53); }
        var actions = new Dictionary<ActivePositionAction, int>();
        var mismatches = 0;
        const int N = 4000;
        for (var i = 0; i < N; i++)
        {
            var dir = Next() < 0.5 ? 1 : -1;
            var bid = 1.0m + (decimal)(Next() * 0.2);
            var ask = bid + (decimal)(Next() * 0.0006);
            var horizon = new[] { 2, 4, 8 }[(int)(Next() * 3) % 3];
            var held = (int)(Next() * (horizon + 2));
            var p = new CausalManagedPositionInput(
                "P" + i, Next() < 0.5 ? "EURUSD" : "XAUUSD", dir, horizon, held,
                VolumeUnits: 1000m * (1 + (int)(Next() * 4)), MinVolumeUnits: 1000m, VolumeStepUnits: 1000m,
                EntryPrice: bid, Bid: bid, Ask: ask, EurPerUnitPerPrice: 1m,
                UnrealizedNetEur: (decimal)((Next() - 0.4) * 20d),
                ExitCommissionEstimateEur: (decimal)(Next() * 0.2), ExitSlippageEstimateEur: (decimal)(Next() * 0.2),
                MarginUsedEur: (decimal)(Next() * 80d), RiskBudgetUsedEur: (decimal)(Next() * 10d),
                CurrentVolatilityBps: 10d + Next() * 80d, EntryVolatilityBps: 10d + Next() * 40d,
                BestUnrealizedNetEur: 0m, InitialExpectedEdgeEur: (decimal)(Next() * 8d));
            var sigs = new List<CausalRlsSignalCandidate>();
            var k = (int)(Next() * 4);
            for (var j = 0; j < k; j++)
                sigs.Add(Sig(Next() < 0.7 ? p.Symbol : "US500", Next() < 0.5 ? 1 : -1, horizon, (Next() - 0.2) * 20d, Next() * 5d));
            var competing = new List<CompetingCandidateSnapshot>();
            if (Next() < 0.5)
                competing.Add(new CompetingCandidateSnapshot("US500", "COMPACT", "H1", 1, 30d, (decimal)(Next() * 10d),
                    (decimal)(Next() * 100d), (decimal)(Next() * 10d), 0.5m, 1d));
            var fm = (decimal)(Next() * 200d);
            var fr = (decimal)(Next() * 20d);
            var a = CleanSlateCausalActiveManagement.EvaluatePosition(p, sigs, competing, fm, fr);
            var b = Wave2Reference(p, sigs, competing, fm, fr);
            if (a != b) mismatches++;
            actions[a.Action] = actions.GetValueOrDefault(a.Action) + 1;
        }
        check(mismatches == 0, $"CPR-2: shared causal management decision == Wave2Eval reference on {N} deterministic cases (mismatches={mismatches})");
        check(actions.GetValueOrDefault(ActivePositionAction.Hold) > 0 && actions.GetValueOrDefault(ActivePositionAction.Reduce) > 0 &&
              actions.GetValueOrDefault(ActivePositionAction.Close) > 0,
            $"CPR-3: fixture exercises HOLD/REDUCE/CLOSE (HOLD={actions.GetValueOrDefault(ActivePositionAction.Hold)}, REDUCE={actions.GetValueOrDefault(ActivePositionAction.Reduce)}, CLOSE={actions.GetValueOrDefault(ActivePositionAction.Close)})");

        var bad = new CausalManagedPositionInput("", "EURUSD", 1, 4, 2, 1000m, 1000m, 1000m, 1.1m, 1.1m, 1.1001m, 1m,
            decimal.MaxValue, -1m, 0m, 1m, 1m, 20d, 20d, 0m, 1m);
        var badDec = CleanSlateCausalActiveManagement.EvaluatePosition(bad, null, null, 0m, 0m);
        check(!badDec.InputValid && badDec == Wave2Reference(bad, Array.Empty<CausalRlsSignalCandidate>(), Array.Empty<CompetingCandidateSnapshot>(), 0m, 0m),
            "CPR-4: invalid (blank position id) input is fail-closed identically to Wave2Eval");
    }

    private static void CheckMultiSymbolSynchronization(Action<bool, string> check)
    {
        var uni = CleanSlateCloudMultiSymbolFeed.ResolveUniverse("EURUSD", "GBPUSD, EURUSD,XAUUSD", new[] { "US500", "GBPUSD" }, new[] { "USDJPY" });
        check(uni.SequenceEqual(new[] { "EURUSD", "GBPUSD", "XAUUSD", "US500", "USDJPY" }),
            "CPR-5: universe = chart + configured + open positions + pending, ordinal distinct, deterministic (" + string.Join(",", uni) + ")");

        long t = 100 * HourMs;
        var synced = new List<CloudSeriesBarSample> { new(t - HourMs, 1, 1, 1, 1), new(t, 1, 1, 1, 1), new(t + HourMs, 1, 1, 1, 1) };
        check(CleanSlateCloudMultiSymbolFeed.FindSynchronizedClosedBarIndex(synced, t, HourMs, t + HourMs) == 1,
            "CPR-6: synchronized closed bar selected by exact open time");
        var future = new List<CloudSeriesBarSample> { new(t - HourMs, 1, 1, 1, 1), new(t + HourMs, 1, 1, 1, 1) };
        check(CleanSlateCloudMultiSymbolFeed.FindSynchronizedClosedBarIndex(future, t, HourMs, t + HourMs) == -1,
            "CPR-7: missing synchronized bar -> symbol omitted (no stale carry-forward, no future bar)");
        var forming = new List<CloudSeriesBarSample> { new(t - HourMs, 1, 1, 1, 1), new(t, 1, 1, 1, 1) };
        check(CleanSlateCloudMultiSymbolFeed.FindSynchronizedClosedBarIndex(forming, t, HourMs, t + HourMs / 2) == -1,
            "CPR-8: still-forming last bar is never used before its close");
        check(CleanSlateCloudMultiSymbolFeed.FindSynchronizedClosedBarIndex(forming, t, HourMs, t + HourMs) == 1,
            "CPR-9: last bar used only once its period has fully elapsed");
        var stale = new List<CloudSeriesBarSample> { new(t - 3 * HourMs, 1, 1, 1, 1) };
        check(CleanSlateCloudMultiSymbolFeed.FindSynchronizedClosedBarIndex(stale, t, HourMs, t + HourMs) == -1,
            "CPR-10: stale (closed-market) series is omitted");
    }

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open);

    // Val 1C: test-only read of the Replay position's close commission (Replay API unchanged).
    internal static (decimal Close, decimal MinComm) ReplayCloseCosts(CleanSlateCoreSession r, string id)
    {
        var fld = typeof(CleanSlateCoreSession).GetField("_openPositions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?? throw new InvalidOperationException("_openPositions");
        foreach (var o in (System.Collections.IList)fld.GetValue(r)!)
        {
            var ty = o!.GetType();
            if ((string)ty.GetProperty("Id")!.GetValue(o)! != id) continue;
            return ((decimal)ty.GetProperty("CloseCostEur")!.GetValue(o)!, (decimal)ty.GetProperty("MinimumCommissionEur")!.GetValue(o)!);
        }
        return (0m, 0m);
    }

    private static void CheckReplayCloudManagementParity(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR_REPLAY",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CPR_CLOUD", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });

        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        CloudBrokerLedgerSnapshot LedgerFromReplay(long at)
        {
            var pos = new List<CloudBrokerOpenPositionRaw>();
            foreach (var v in replay.OpenPositionViews)
            {
                // Val 1C: a position Replay opened at this bar was admitted AFTER this bar's APM pass; the broker ledger the cBot
                // reads at this closed bar cannot contain it yet (it is the fill of this bar's intent). Mirroring it early made
                // Cloud's APM see a smaller free risk budget than Replay's APM did (binding under the re-entry reserve).
                if (at != 0L && v.EntryTimeUtcMs == at) continue;
                if (!labels.TryGetValue(v.Id, out var lab))
                {
                    lab = CleanSlateOrderLabel.Format(v.HorizonBars, v.Symbol, v.Direction, v.EntryTimeUtcMs);
                    labels[v.Id] = lab;
                }
                // Val 1C: the mirrored broker position carries the closing commission the broker reports (Replay's Held WCL includes it;
                // a 0 here made Cloud's Held WCL lower - harmless under the retired factor cap, binding under the re-entry reserve).
                var (cc, mc) = ReplayCloseCosts(replay, v.Id);
                pos.Add(new CloudBrokerOpenPositionRaw(v.Id, v.Symbol, v.Factor, "CLEAN_SLATE", v.Direction, v.VolumeUnits, v.EntryTimeUtcMs,
                    v.EntryPrice, v.StopPrice, 0.0001m, 1.0m, 0.002m, false, 0m, cc, mc, 0m, v.MarginEur, 0m, v.BarsHeld, lab));
            }
            var used = pos.Sum(p => p.MarginEur);
            // Val 1C: the broker reports the account's real equity (Replay's marked equity), not a frozen 1000; a frozen ledger equity
            // made Cloud's FloorGuard see E - Held < F once a re-entry-reserve-sized position is held while Replay (real E) did not.
            var eq = at == 0L ? equity : replay.PeakEngine.CurrentEquityEur;
            return new CloudBrokerLedgerSnapshot(Binding, "EUR", at, equity, eq, used, Math.Max(0m, eq - used),
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), pos);
        }
        cloud.ReconstructFromBrokerLedger(LedgerFromReplay(0L), initialBalanceOverrideEur: equity);

        var cloudLines = new List<string>();
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            replay.StepTimestamp(ts, row);
            // Mirror the broker book AFTER this bar's protective exits and due PendingClose fills (state seen by APM).
            var ledger = LedgerFromReplay(ts);
            var res = cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), ledger);
            if (res.ActiveManagementIntents is not null)
                foreach (var m in res.ActiveManagementIntents)
                    cloudLines.Add($"{ts}|{m.PositionId}|{m.Symbol}|{m.Action}|{m.ExitReason}|{m.ReasonCode}|{m.ManagementStateReconstructed}");
        }
        var replayLines = replay.ActiveManagementDecisions
            .Select(d => $"{d.TimestampUtcMs}|{d.Decision.PositionId}|{d.Decision.Symbol}|{d.Decision.Action}|{d.Decision.Decision.ExitReason}|{d.Decision.Decision.ReasonCode}|True")
            .ToList();
        var replayActions = replay.ActiveManagementDecisions.GroupBy(d => d.Decision.Action).ToDictionary(g => g.Key, g => g.Count());
        check(stream.All(r => r.Count > 1), "CPR-11: fixture feeds a multi-symbol universe on every step");
        check(replayLines.Count > 0, $"CPR-12: Replay evaluates causal HOLD/REDUCE/CLOSE on open positions (evaluations={replayLines.Count}, registered={replay.ActiveManagementPendingRegistered})");
        var unreconstructed = cloudLines.Count(l => l.EndsWith("|False", StringComparison.Ordinal));
        check(cloudLines.Count > 0, $"CPR-13: Cloud evaluates causal HOLD/REDUCE/CLOSE on mirrored broker positions (intents={cloudLines.Count}, unreconstructed={unreconstructed})");
        var common = Math.Min(replayLines.Count, cloudLines.Count);
        var diff = 0;
        for (var i = 0; i < common; i++) if (replayLines[i] != cloudLines[i]) diff++;
        if (diff > 0 || replayLines.Count != cloudLines.Count)
        {
            var shown = 0;
            for (var i = 0; i < common && shown < 5; i++)
                if (replayLines[i] != cloudLines[i]) { Console.WriteLine("CPR-DIFF replay: " + replayLines[i] + " | cloud: " + cloudLines[i]); shown++; }
            if (replayLines.Count != cloudLines.Count)
            {
                Console.WriteLine("CPR replay sample: " + string.Join(" ; ", replayLines.Take(3)));
                Console.WriteLine("CPR cloud sample: " + string.Join(" ; ", cloudLines.Take(3)));
            }
        }
        check(replayLines.Count == cloudLines.Count && diff == 0,
            $"CPR-14: Replay == Cloud management decision stream (replay={replayLines.Count}, cloud={cloudLines.Count}, diffs={diff}; actions " +
            string.Join(",", replayActions.Select(kv => kv.Key + ":" + kv.Value)) + ")");
    }
}
