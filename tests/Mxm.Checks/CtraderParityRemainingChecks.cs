// MXM resume 2026-12-24 — PR #1279 remaining differences: rotation candidate pricing (Wave2Eval formula),
// IA-CP-m1 (Cloud initial-edge reconstruction executed for real, after partial reductions, at different equity),
// IA-CP-m3 (CPR2-2 strengthened: fill matched to the decision that registered it).
// Deterministic synthetic checks only. Not an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityRemainingChecks
{
    private const long HourMs = 3_600_000L;
    private const string Binding = "ctrader-parity-remaining-account";

    internal static void Run(Action<bool, string> check)
    {
        CheckRotationPricing(check);
        CheckCloudInitialEdgeReconstruction(check);
        CheckFillMatchesRegisteringDecision(check);
    }

    private static CausalRlsSignalCandidate Sig(string sym, int dir, int h, double mu, double stop, double score) => new(
        sym, "COMPACT", "H1", h, dir, mu, 1d, mu - 1d, 1d, stop, 0.01d, score, 50d, 50d, Array.Empty<double>());

    // Literal transcription of research/wave2eval/Program.cs competing-candidate construction.
    private static CompetingCandidateSnapshot? Wave2Reference(
        CleanSlateCompetingCandidateInput b, CausalRlsSignalCandidate sig, decimal slippageBps)
    {
        var cv = b.EurPerUnitPerPrice;
        var minU = b.MinVolumeUnits;
        var mid = (b.Bid + b.Ask) / 2m;
        var stop = (decimal)sig.StopDistanceFraction * mid;
        var spread = b.Ask - b.Bid;
        var slip = Math.Max(spread, Math.Max(slippageBps / 10_000m * mid, Math.Max(0.001m * stop, 0.00001m)));
        var gap = b.GapFractionQ99;
        var gross = (decimal)Math.Abs(sig.PredictedGrossEdgeBps) / 10_000m * mid * cv;
        // Audit m6 (T3): independent closed-form oracle, no production helper: per-side minimum = max(proportional, minimum).
        var entryComm = Math.Max(b.EntryCostPerUnitEur * minU, b.MinimumCommissionEur) / minU;
        var exitComm = Math.Max(b.CloseCostPerUnitEur * minU, b.MinimumCommissionEur) / minU;
        var swapDays = CausalFinancingCostEstimator.CountRolloverSwapDays(b.DecisionCloseUtcMs, b.DecisionCloseUtcMs + sig.HorizonHours * HourMs,
            b.RolloverUtcMinute, b.TripleSwapWeekday, b.ChargeSwapAtWeekends);
        var swapCost = Math.Max(0m, b.SwapPerDayPerUnitEur) * swapDays;
        var expCost = spread * cv + entryComm + exitComm + swapCost + 2m * slippageBps / 10_000m * mid * cv;
        var expNet = (gross - expCost) * minU;
        if (expNet <= 0m) return null;
        var notional = minU * mid * cv;
        var expNetBps = notional > 0m ? (double)(expNet / notional * 10_000m) : 0d;
        var entryBps = notional > 0m ? (double)((spread * cv / 2m + entryComm + slippageBps / 10_000m * mid * cv) * minU / notional * 10_000m) : 0d;
        var reqMargin = b.MarginPerUnitEur * minU;
        // Audit m6 (T3): independent closed form of the allocator's additive WCL (stop + slippage) + gap at the OWNER FX
        // flash-gap floor (literal 2%: EURUSD is a 6-char ISO FX pair) + close + entry commission. A max(stop, gap) kernel fails here.
        var effGap = gap > 0.020m ? gap : 0.020m;
        var reqRisk = minU * (stop + slip) * cv + minU * mid * cv * effGap + exitComm * minU + entryComm * minU;
        return new CompetingCandidateSnapshot(b.Symbol, sig.FamilyId, sig.Timeframe, sig.Direction,
            expNetBps, expNet, reqMargin, reqRisk, Math.Max(0m, expCost * minU), Math.Max(0d, entryBps));
    }

    private static bool SameSnapshot(CompetingCandidateSnapshot? a, CompetingCandidateSnapshot? b)
    {
        if (a is null || b is null) return a is null && b is null;
        static bool C(decimal x, decimal y) => Math.Abs(x - y) <= 0.000000000000000001m * Math.Max(1m, Math.Abs(y));
        return a.Symbol == b.Symbol && a.FamilyId == b.FamilyId && a.Timeframe == b.Timeframe && a.Direction == b.Direction &&
               a.ExpectedNetEdgeBps == b.ExpectedNetEdgeBps && C(a.ExpectedNetEdgeEur, b.ExpectedNetEdgeEur) &&
               C(a.RequiredMarginEur, b.RequiredMarginEur) && C(a.RequiredRiskBudgetEur, b.RequiredRiskBudgetEur) &&
               C(a.RotationRoundTripCostEur, b.RotationRoundTripCostEur) && a.EntryCostBps == b.EntryCostBps;
    }

    private static void CheckRotationPricing(Action<bool, string> check)
    {
        ulong st = 0xA5A5F00D12345678UL;
        double Next() { st = st * 6364136223846793005UL + 1442695040888963407UL; return (st >> 11) / (double)(1UL << 53); }
        int compared = 0, mismatch = 0, bothNull = 0, swapNonZero = 0, minCommApplied = 0, acceptanceDisagreement = 0;
        const int N = 3000;
        for (var i = 0; i < N; i++)
        {
            var mid = 1.0m + (decimal)(Next() * 2000d);
            var spread = mid * (decimal)(Next() * 0.001d);
            var bid = mid - spread / 2m;
            var ask = bid + spread;
            var bps = (decimal)(Next() * 3d);
            // Equivalent inputs: bar per-side slippage price == slippageBps/1e4 × mid.
            var slipPrice = bps / 10_000m * mid;
            var minU = new[] { 1m, 100m, 1000m }[(int)(Next() * 3) % 3];
            var h = new[] { 4, 12, 24, 48 }[(int)(Next() * 4) % 4];
            var t = (1_700_000_000_000L / HourMs + (long)(Next() * 24 * 40)) * HourMs;
            var minComm = Next() < 0.3 ? 0.05m : 0m;
            if (minComm > 0m) minCommApplied++;
            var swap = Next() < 0.5 ? (decimal)(Next() * 0.002d) : 0m;
            if (swap > 0m) swapNonZero++;
            var input = new CleanSlateCompetingCandidateInput("EURUSD", bid, ask, 0.8m + (decimal)Next() * 0.4m, minU,
                mid * 0.03m, (decimal)(Next() * 0.0005d) * mid, (decimal)(Next() * 0.0005d) * mid, minComm,
                slipPrice, (decimal)(Next() * 0.02d), swap, 1320, DayOfWeek.Wednesday, Next() < 0.2, t);
            var sig = Sig("EURUSD", Next() < 0.5 ? 1 : -1, h, (Next() - 0.2) * 60d, 0.002d + Next() * 0.01d, Next() * 3d);
            var a = CleanSlateCompetingCandidatePricing.FromBarTerms(input, sig);
            var b = Wave2Reference(input, sig, bps);
            if (a is null && b is null) { bothNull++; continue; }
            compared++;
            // IA-PR1279L-m1: actually compare acceptance and every snapshot field against the Wave2Eval transcription.
            if (!SameSnapshot(a, b)) mismatch++;
            if ((a is null) != (b is null)) acceptanceDisagreement++;
        }
        check(compared > 0 && bothNull > 0 && mismatch == 0 && acceptanceDisagreement == 0,
            $"CPR5-1: rotation candidate pricing on Replay/Cloud bar terms == Wave2Eval competing-candidate transcription when inputs are equivalent (compared={compared}, mismatches={mismatch}, acceptanceDisagreements={acceptanceDisagreement}, bothRejected={bothNull}, swapNonZero={swapNonZero}, minCommissionCases={minCommApplied})");

        // Old executive-economics pricing differs from Wave2Eval: documents that the previous pricing was not parity.
        var inp = new CleanSlateCompetingCandidateInput("EURUSD", 1.09995m, 1.10005m, 1m, 1000m, 0.0367m, 0.0001m, 0.0001m, 0m,
            0.0001m, 0.002m, 0m, 1320, DayOfWeek.Wednesday, false, 1_704_200_400_000L);
        var s = Sig("EURUSD", 1, 24, 40d, 0.004d, 1d);
        var now = CleanSlateCompetingCandidatePricing.FromBarTerms(inp, s);
        var reference = Wave2Reference(inp, s, 0.0001m / ((inp.Bid + inp.Ask) / 2m) * 10_000m);
        check(now is not null && reference is not null && SameSnapshot(now, reference),
            $"CPR5-2: fixed EURUSD rotation candidate equals the Wave2Eval reference (net={now?.ExpectedNetEdgeEur}, rotCost={now?.RotationRoundTripCostEur})");
    }

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open);

    private static void CheckCloudInitialEdgeReconstruction(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR5_REPLAY",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CPR5_CLOUD", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var mirrorEquity = equity;
        CloudBrokerLedgerSnapshot LedgerFromReplay(long at)
        {
            var pos = new List<CloudBrokerOpenPositionRaw>();
            foreach (var v in replay.OpenPositionViews)
            {
                if (!labels.TryGetValue(v.Id, out var lab))
                {
                    lab = CleanSlateOrderLabel.Format(v.HorizonBars, v.Symbol, v.Direction, v.EntryTimeUtcMs);
                    labels[v.Id] = lab;
                }
                pos.Add(new CloudBrokerOpenPositionRaw(v.Id, v.Symbol, v.Factor, "CLEAN_SLATE", v.Direction, v.VolumeUnits, v.EntryTimeUtcMs,
                    v.EntryPrice, v.StopPrice, 0.0001m, 1.0m, 0.002m, false, 0m, 0m, 0m, 0m, v.MarginEur, 0m, v.BarsHeld, lab));
            }
            var used = pos.Sum(p => p.MarginEur);
            return new CloudBrokerLedgerSnapshot(Binding, "EUR", at, mirrorEquity, mirrorEquity, used, Math.Max(0m, mirrorEquity - used),
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), pos);
        }
        cloud.ReconstructFromBrokerLedger(LedgerFromReplay(0L), initialBalanceOverrideEur: equity);

        var replayPositionsField = typeof(CleanSlateCoreSession).GetField("_openPositions", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var reconstruct = typeof(CleanSlateCloudStatelessAdapter).GetMethod("ReconstructInitialExpectedEdgeEur", BindingFlags.NonPublic | BindingFlags.Instance)!;
        check(replayPositionsField is not null && reconstruct is not null, "CPR5-3: Replay position state and Cloud reconstruction are reachable for the parity probe");

        int samples = 0, afterReduce = 0, mismatch = 0, equityDiffSamples = 0, equityDiffMismatch = 0, equityDiffNull = 0;
        var equities = new[] { 1000m, 600m, 300m, 280m };
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            replay.StepTimestamp(ts, row);
            cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), LedgerFromReplay(ts));
            var positions = (System.Collections.IEnumerable)replayPositionsField!.GetValue(replay)!;
            var reduced = new HashSet<string>(replay.BuildResult().ClosedCycles
                .Where(c => c.ExitReason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce).Select(c => c.PositionId), StringComparer.Ordinal);
            foreach (var p in positions)
            {
                var t = p.GetType();
                object G(string n) => t.GetProperty(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(p)
                    ?? t.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(p)!;
                var id = (string)G("Id");
                var sym = (string)G("Symbol");
                var dir = (int)G("Direction");
                var hz = (int)G("HorizonBars");
                var vol = (decimal)G("VolumeUnits");
                var entryTs = (long)G("EntryTimeUtcMs");
                var edge = (decimal)G("InitialExpectedEdgeEur");
                if (!labels.TryGetValue(id, out var lab)) { lab = CleanSlateOrderLabel.Format(hz, sym, dir, entryTs); labels[id] = lab; }
                var raw = new CloudBrokerOpenPositionRaw(id, sym, "F", "CLEAN_SLATE", dir, vol, entryTs, 0m, 0m, 0m, 1m, 0m, false, 0m, 0m, 0m, 0m, 0m, 0m, 0, lab);
                CleanSlateOrderLabel.TryParse(lab, out var parsed);
                foreach (var eq in equities)
                {
                    var rec = (decimal?)reconstruct!.Invoke(cloud, new object?[] { raw, parsed!, eq });
                    var bad = rec is null || Math.Abs(rec.Value - edge) > 0.0000000001m;
                    if (eq == equity)
                    {
                        samples++;
                        if (reduced.Contains(id)) afterReduce++;
                        if (bad) mismatch++;
                    }
                    else
                    {
                        equityDiffSamples++;
                        if (rec is null) equityDiffNull++;
                        if (bad) equityDiffMismatch++;
                    }
                }
            }
        }
        check(samples > 0 && afterReduce > 0 && mismatch == 0,
            $"CPR5-4: IA-CP-m1 real Cloud ReconstructInitialExpectedEdgeEur == Replay InitialExpectedEdgeEur (rescaled by partial reductions) (samples={samples}, afterPartialReduce={afterReduce}, mismatches={mismatch})");
        check(equityDiffSamples > 0 && equityDiffMismatch == 0 && equityDiffNull == 0,
            $"CPR5-5: IA-CP-m1 Cloud reconstruction at equity different from the decision equity (samples={equityDiffSamples}, mismatches={equityDiffMismatch}, unreconstructed={equityDiffNull})");
    }

    private static bool IsActive(string reason) =>
        reason.StartsWith("ACTIVE_", StringComparison.Ordinal) || reason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce;

    private static void CheckFillMatchesRegisteringDecision(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR5_M3",
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));
        foreach (var row in stream) replay.StepTimestamp(row[0].TimestampUtcMs, row);

        // IA-CP-m3: reconstruct, per position, the decision that registered each pending order: a non-HOLD decision registers
        // only if no order is already pending for that position (PendingCloseBook keeps the first registration).
        var pendingSince = new Dictionary<string, (long Ts, string Reason, decimal CloseVolume)>(StringComparer.Ordinal);
        var registered = new List<(string Id, long Ts, string Reason, decimal CloseVolume)>();
        var fills = replay.BuildResult().ClosedCycles.Where(c => IsActive(c.ExitReason)).OrderBy(c => c.ExitTimeUtcMs).ToList();
        var events = new List<(long Ts, int Kind, string Id, string Reason, decimal Vol)>();
        foreach (var d in replay.ActiveManagementDecisions)
            if (d.Decision.Decision.InputValid && d.Decision.Action != ActivePositionAction.Hold)
                events.Add((d.TimestampUtcMs, 0, d.Decision.PositionId, d.Decision.Decision.ExitReason, d.Decision.Decision.CloseVolume));
        foreach (var c in fills) events.Add((c.ExitTimeUtcMs, 1, c.PositionId, c.ExitReason, c.VolumeUnits));
        // Decisions at close T register for the next bar; a fill at open X belongs to a decision at X − H1.
        events = events.OrderBy(e => e.Kind == 0 ? e.Ts + HourMs : e.Ts).ThenBy(e => e.Kind).ToList();
        int matched = 0, unmatched = 0, notExactNext = 0;
        foreach (var e in events)
        {
            if (e.Kind == 0)
            {
                if (!pendingSince.ContainsKey(e.Id)) pendingSince[e.Id] = (e.Ts, e.Reason, e.Vol);
                continue;
            }
            if (pendingSince.TryGetValue(e.Id, out var reg))
            {
                pendingSince.Remove(e.Id);
                var ok = reg.Reason == e.Reason && e.Ts == reg.Ts + HourMs;
                if (e.Reason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce && reg.CloseVolume != e.Vol) ok = false;
                if (ok) matched++; else { unmatched++; if (e.Ts != reg.Ts + HourMs) notExactNext++; }
                registered.Add((e.Id, reg.Ts, reg.Reason, reg.CloseVolume));
            }
            else unmatched++;
        }
        check(fills.Count > 0 && matched == fills.Count && unmatched == 0,
            $"CPR5-6: IA-CP-m3 every active fill matches the decision that registered its PendingClose (same reason, partial volume) and occurs exactly at decision + H1 (fills={fills.Count}, matched={matched}, unmatched={unmatched}, notExactNextBar={notExactNext})");
    }
}
