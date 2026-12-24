// MXM resume 2026-12-24 — PR #1279: Cloud AUTO-01 for the causal rotation gap history (restart reconstruction must
// not leak gap history observed before the restart). Deterministic SYNTHETIC checks only.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityCloudGapRestartChecks
{
    private const long HourMs = 3_600_000L;
    private const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

    private static CloudBrokerLedgerSnapshot Flat(long at, decimal equity) => new(
        "ctrader-parity-gap-restart-account", "EUR", at, equity, equity, 0m, equity,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open);

    // Insert weekend-like closures with reopen gaps so the causal Q99 rises above the asset-class floor.
    private static List<List<CleanSlateReplayBar>> WithClosures(List<List<CleanSlateReplayBar>> stream)
    {
        var res = new List<List<CleanSlateReplayBar>>();
        long shift = 0;
        var level = new Dictionary<string, decimal>(StringComparer.Ordinal);
        for (var s = 0; s < stream.Count; s++)
        {
            if (s > 0 && s % 96 == 0) shift += 48 * HourMs;
            var row = new List<CleanSlateReplayBar>();
            foreach (var b in stream[s])
            {
                if (s > 0 && s % 96 == 0)
                {
                    var jump = ((s / 96) % 2 == 0 ? 1m : -1m) * (0.01m + 0.004m * ((s / 96) % 5));
                    level[b.Symbol] = level.GetValueOrDefault(b.Symbol, 1m) * (1m + jump);
                }
                var k = level.GetValueOrDefault(b.Symbol, 1m);
                row.Add(b with
                {
                    TimestampUtcMs = b.TimestampUtcMs + shift,
                    Bid = b.Bid * k, Ask = b.Ask * k, High = b.High * k, Low = b.Low * k,
                    Open = b.Open * k, AskOpen = b.AskOpen * k,
                });
            }
            res.Add(row);
        }
        return res;
    }

    private static Dictionary<string, (decimal Q99, int Gaps)> CloudGaps(CleanSlateCloudStatelessAdapter cloud)
    {
        var gaps = (Dictionary<string, CleanSlateCausalGapState>)typeof(CleanSlateCloudStatelessAdapter).GetField("_causalGapBySymbol", F)!.GetValue(cloud)!;
        var cls = (Dictionary<string, string>)typeof(CleanSlateCloudStatelessAdapter).GetField("_causalGapAssetClassBySymbol", F)!.GetValue(cloud)!;
        var m = typeof(CleanSlateCloudStatelessAdapter).GetMethod("RotationGapFractionQ99", F)!;
        var res = new Dictionary<string, (decimal, int)>(StringComparer.Ordinal);
        foreach (var kv in gaps)
            res[kv.Key] = ((decimal)m.Invoke(cloud, new object[] { kv.Key, -1m })!, kv.Value.ObservedGaps);
        _ = cls;
        return res;
    }

    private static Dictionary<string, (decimal Q99, int Gaps)> ReplayGaps(CleanSlateCoreSession replay, IEnumerable<string> symbols)
    {
        var gaps = (Dictionary<string, CleanSlateCausalGapState>)typeof(CleanSlateCoreSession).GetField("_causalGapBySymbol", F)!.GetValue(replay)!;
        var m = typeof(CleanSlateCoreSession).GetMethod("RotationGapFractionQ99", F)!;
        var res = new Dictionary<string, (decimal, int)>(StringComparer.Ordinal);
        foreach (var s in symbols)
            if (gaps.TryGetValue(s, out var g)) res[s] = ((decimal)m.Invoke(replay, new object[] { s, -1m })!, g.ObservedGaps);
        return res;
    }

    private static bool Same(Dictionary<string, (decimal Q99, int Gaps)> a, Dictionary<string, (decimal Q99, int Gaps)> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    internal static void Run(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var stream = WithClosures(TrackAPrA2ExecutiveParityChecks.BuildStream());
        CleanSlateCloudStatelessAdapter NewCloud() => new(CleanSlateCloudConfig.CreateLiveOperational("CPR8_CLOUD", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });

        // Reference Cloud: fresh adapter over the whole history.
        var fresh = NewCloud();
        fresh.ReconstructFromBrokerLedger(Flat(0L, equity), initialBalanceOverrideEur: equity);
        foreach (var row in stream) fresh.EvaluateClosedBarTimestamp(row[0].TimestampUtcMs, row.Select(ToCloud).ToList(), Flat(row[0].TimestampUtcMs, equity));
        var reference = CloudGaps(fresh);

        // Replay reference over the same history (Replay passes AskOpen; the fixture has none, so both use BidO + close spread).
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR8_REPLAY",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        foreach (var row in stream) replay.StepTimestamp(row[0].TimestampUtcMs, row);
        var replayRef = ReplayGaps(replay, reference.Keys);

        var totalGaps = reference.Values.Sum(v => v.Gaps);
        check(reference.Count > 0 && totalGaps > 0 && Same(reference, replayRef),
            $"CPR8-1: Cloud rotation gap Q99 == Replay rotation gap Q99 on the same closed-bar history with closures (symbols={reference.Count}, gapEvents={totalGaps}, q99=[{string.Join(",", reference.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + ":" + k.Value.Q99 + "/" + k.Value.Gaps))}])");

        // Restart: the SAME adapter first observes a different prior history (shifted prices, extra closures), then reconstructs
        // from the broker ledger and replays the same closed-bar history as the fresh adapter.
        var restarted = NewCloud();
        restarted.ReconstructFromBrokerLedger(Flat(0L, equity), initialBalanceOverrideEur: equity);
        var prior = stream.Select(row => row.Select(b => b with
        {
            TimestampUtcMs = b.TimestampUtcMs - 5000 * HourMs,
            Bid = b.Bid * 1.7m, Ask = b.Ask * 1.7m, High = b.High * 1.7m, Low = b.Low * 1.7m, Open = b.Open * 1.7m,
        }).ToList()).ToList();
        // prior history with its own closures at different offsets
        long sh = 0;
        for (var s = 0; s < prior.Count; s++)
        {
            if (s > 0 && s % 50 == 0) sh += 30 * HourMs;
            prior[s] = prior[s].Select(b => b with { TimestampUtcMs = b.TimestampUtcMs + sh, Bid = s > 0 && s % 50 == 0 ? b.Bid * 1.05m : b.Bid, Ask = s > 0 && s % 50 == 0 ? b.Ask * 1.05m : b.Ask, High = s > 0 && s % 50 == 0 ? b.High * 1.05m : b.High, Low = s > 0 && s % 50 == 0 ? b.Low * 1.05m : b.Low, Open = s > 0 && s % 50 == 0 ? b.Open * 1.05m : b.Open }).ToList();
        }
        foreach (var row in prior) restarted.EvaluateClosedBarTimestamp(row[0].TimestampUtcMs, row.Select(ToCloud).ToList(), Flat(row[0].TimestampUtcMs, equity));
        var beforeRestart = CloudGaps(restarted);
        restarted.ReconstructFromBrokerLedger(Flat(0L, equity), initialBalanceOverrideEur: equity);
        var afterReconstruct = CloudGaps(restarted);
        foreach (var row in stream) restarted.EvaluateClosedBarTimestamp(row[0].TimestampUtcMs, row.Select(ToCloud).ToList(), Flat(row[0].TimestampUtcMs, equity));
        var afterReplay = CloudGaps(restarted);

        check(beforeRestart.Values.Sum(v => v.Gaps) > 0 && afterReconstruct.Count == 0,
            $"CPR8-2: AUTO-01 ReconstructFromBrokerLedger clears the causal rotation gap history (priorGapEvents={beforeRestart.Values.Sum(v => v.Gaps)}, symbolsAfterReconstruct={afterReconstruct.Count})");
        check(reference.Count > 0 && Same(reference, afterReplay),
            $"CPR8-3: AUTO-01 reconstruction + same closed-bar history reproduces the fresh rotation gap Q99 after a prior history was observed (symbols={afterReplay.Count}, identical={Same(reference, afterReplay)}, priorDiffersFromReference={!Same(reference, beforeRestart)})");

        // Cloud bar contract: CloudBarQuote carries no AskOpen, so Cloud derives AskO = BidO + close spread (Replay uses AskOpen when supplied).
        var hasAskOpen = typeof(CloudBarQuote).GetProperties().Any(p => p.Name == "AskOpen");
        check(!hasAskOpen,
            $"CPR8-4: CloudBarQuote has no AskOpen field; Cloud gap observation uses AskO = Open(BidO) + close spread (cloudBarHasAskOpen={hasAskOpen})");
    }
}
