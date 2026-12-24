// MXM resume 2026-12-24 — PR #1279: internal audit IA-CP-M1 (exit slippage on active Replay fills) and
// IA-CP-M2 (PendingClose at the fill-bar open before the stop check). Deterministic synthetic checks only.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityActiveFillAccountingChecks
{
    private const long HourMs = 3_600_000L;

    private static bool IsActive(string reason) =>
        reason.StartsWith("ACTIVE_", StringComparison.Ordinal) ||
        reason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce;

    private static CleanSlateCoreSession Run(List<List<CleanSlateReplayBar>> stream, decimal equity, string label)
    {
        var s = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, label,
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));
        foreach (var row in stream) s.StepTimestamp(row[0].TimestampUtcMs, row);
        return s;
    }

    internal static void Run(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var baseline = Run(stream, equity, "CPR4_BASE");
        var cycles = baseline.BuildResult().ClosedCycles;
        var bars = new Dictionary<(long, string), CleanSlateReplayBar>();
        foreach (var row in stream) foreach (var b in row) bars[(b.TimestampUtcMs, b.Symbol)] = b;

        // ---------- IA-CP-M1: exit slippage accounted on active fills, Wave2Eval total-cost identity ----------
        var active = cycles.Where(c => IsActive(c.ExitReason)).ToList();
        int costMismatch = 0, netMismatch = 0, priceNotOpen = 0, zeroSlip = 0;
        decimal slipTotal = 0m, closedUnits = 0m;
        foreach (var c in active)
        {
            if (!bars.TryGetValue((c.ExitTimeUtcMs, c.Symbol), out var fb) || !bars.TryGetValue((c.EntryTimeUtcMs, c.Symbol), out var eb))
            { costMismatch++; continue; }
            var fx = fb.EurPerUnitPerPrice;
            // Entry-side costs: Replay prices entries at the quote; commission per side with the configured minimum.
            var entryComm = Math.Max(c.VolumeUnits * eb.EntryCostPerUnitEur, eb.MinimumCommissionEur);
            var exitComm = Math.Max(c.VolumeUnits * fb.CloseCostPerUnitEur, fb.MinimumCommissionEur);
            // Wave2Eval Close/ReducePartial: exitSlip is an explicit cost on the closed units (Replay: AdverseSlippagePrice × units × FX).
            var exitSlip = Math.Max(0m, fb.AdverseSlippagePrice) * c.VolumeUnits * fx;
            var swap = 0m; // fixture swap is zero (asserted below)
            if (eb.SwapPerDayPerUnitEur != 0m || fb.SwapPerDayPerUnitEur != 0m) swap = decimal.MinValue;
            var expectedTotalCost = entryComm + exitComm + swap + exitSlip;
            if (Math.Abs(c.TotalCostEur - expectedTotalCost) > 0.0000000001m) costMismatch++;
            if (Math.Abs(c.NetPnlEur - (c.GrossPnlEur - c.TotalCostEur)) > 0.0000000001m) netMismatch++;
            if (exitSlip == 0m) zeroSlip++;
            slipTotal += exitSlip;
            closedUnits += c.VolumeUnits;
            // Fill price stays the Wave2Eval next-open quote: Long BidO, Short AskO (slippage not folded into price).
            if (fb.Open is not decimal o) { priceNotOpen++; continue; }
            var expectedFill = c.Direction > 0 ? o : (fb.AskOpen ?? o + Math.Max(0m, fb.Ask - fb.Bid));
            if (c.ExitPrice != expectedFill) priceNotOpen++;
        }
        check(active.Count > 0 && zeroSlip == 0 && costMismatch == 0,
            $"CPR4-1: IA-CP-M1 active Replay fills account exit slippage; TotalCostEur == entry+exit commission + swap + exit slippage (Wave2Eval total cost) (activeFills={active.Count}, mismatches={costMismatch}, zeroSlippage={zeroSlip}, slippageTotalEur={slipTotal}, closedUnits={closedUnits})");
        check(active.Count > 0 && netMismatch == 0 && priceNotOpen == 0,
            $"CPR4-2: IA-CP-M1 NetEur == GrossPnlEur − TotalCostEur and active fill price == next-bar open quote (netMismatch={netMismatch}, priceNotOpen={priceNotOpen})");

        // Non-active exits are unchanged by IA-CP-M1 (stop fills keep slippage in the stop price model).
        var stops = cycles.Where(c => c.ExitReason == "STOP_LOSS").ToList();

        // ---------- IA-CP-M2: PendingClose fills at the open before stops on the later part of the bar ----------
        // Witness W-A of the internal audit: keep the fill-bar Open unchanged and stretch the adverse wick so that the
        // stop is reached after the open. The active fill executed at the open must survive.
        int tested = 0, survived = 0, replacedByStop = 0, costChanged = 0, residualStops = 0;
        foreach (var c in active)
        {
            var stretched = stream.Select(row => row.Select(b =>
            {
                if (b.TimestampUtcMs != c.ExitTimeUtcMs || !string.Equals(b.Symbol, c.Symbol, StringComparison.Ordinal)) return b;
                if (c.Direction > 0)
                {
                    var low = Math.Min(b.Low, b.Bid * 0.90m);
                    return b with { Low = low };
                }
                var high = Math.Max(b.High, b.Ask * 1.10m);
                var askHigh = Math.Max(b.AskHigh ?? high, b.Ask * 1.10m);
                return b with { High = high, AskHigh = askHigh };
            }).ToList()).ToList();
            var rerun = Run(stretched, equity, "CPR4_WICK");
            var at = rerun.BuildResult().ClosedCycles.Where(x => x.PositionId == c.PositionId && x.ExitTimeUtcMs == c.ExitTimeUtcMs).ToList();
            tested++;
            var same = at.FirstOrDefault(x => IsActive(x.ExitReason) && x.VolumeUnits == c.VolumeUnits && x.ExitPrice == c.ExitPrice);
            if (same is not null)
            {
                survived++;
                if (same.TotalCostEur != c.TotalCostEur || same.NetPnlEur != c.NetPnlEur) costChanged++;
            }
            if (at.Any(x => x.ExitReason == "STOP_LOSS" && x.VolumeUnits >= c.VolumeUnits) && same is null) replacedByStop++;
            if (at.Any(x => x.ExitReason == "STOP_LOSS")) residualStops++;
        }
        check(tested > 0 && survived == tested && replacedByStop == 0 && costChanged == 0,
            $"CPR4-3: IA-CP-M2 adverse wick reaching the stop after the open does not replace the active fill executed at the open (tested={tested}, survived={survived}, replacedByStop={replacedByStop}, costChanged={costChanged})");

        // Control: the stretched wick is effective — a position still open after the open on that bar can be stopped.
        // Count STOP_LOSS exits on stretched bars across all reruns versus baseline.
        var baselineStops = stops.Count;
        // IA-PR1279-m2: real control. (a) The stretched adverse wick of CPR4-3 must be effective: at least one rerun must show a
        // STOP_LOSS on the stretched fill bar (residual or another position). (b) Negative control: positions that are still open
        // after the open (baseline STOP_LOSS exits) are re-run with the wick stretched on their own stop bar and must exit STOP_LOSS
        // on that bar, so the wick demonstrably reaches the stop when nothing was filled at the open.
        int ctrlTested = 0, ctrlStopped = 0;
        foreach (var st in stops)
        {
            var stretched = stream.Select(row => row.Select(b =>
            {
                if (b.TimestampUtcMs != st.ExitTimeUtcMs || !string.Equals(b.Symbol, st.Symbol, StringComparison.Ordinal)) return b;
                if (st.Direction > 0) return b with { Low = Math.Min(b.Low, b.Bid * 0.90m) };
                var high = Math.Max(b.High, b.Ask * 1.10m);
                return b with { High = high, AskHigh = Math.Max(b.AskHigh ?? high, b.Ask * 1.10m) };
            }).ToList()).ToList();
            var rerun = Run(stretched, equity, "CPR4_CTRL");
            ctrlTested++;
            if (rerun.BuildResult().ClosedCycles.Any(x => x.PositionId == st.PositionId && x.ExitTimeUtcMs == st.ExitTimeUtcMs && x.ExitReason == "STOP_LOSS"))
                ctrlStopped++;
        }
        check(tested > 0 && residualStops > 0 && baselineStops > 0 && ctrlTested == baselineStops && ctrlStopped == ctrlTested,
            $"CPR4-4: IA-PR1279-m2 control — the stretched adverse wick reaches the stop on the fill bar (rerunsWithStopOnStretchedBar={residualStops}/{tested}; baseline stop exits re-run with stretched wick stopped on the same bar={ctrlStopped}/{ctrlTested}; baselineStops={baselineStops})");
    }
}
