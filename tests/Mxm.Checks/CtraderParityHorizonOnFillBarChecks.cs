// MXM resume 2026-12-24 — PR #1279: IA-PR1279-m1 (horizon due on the fill bar while an active PendingClose is waiting)
// and IA-PR1279-m2 (CPR4-4 made a real control). Deterministic synthetic checks only; SYNTHETIC label applies.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityHorizonOnFillBarChecks
{
    private const long HourMs = 3_600_000L;
    private const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

    private static bool IsActive(string reason) =>
        reason.StartsWith("ACTIVE_", StringComparison.Ordinal) ||
        reason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce;

    private static CleanSlateCoreSession New(decimal equity) =>
        new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "CPR6",
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));

    private static object? PF(object p, string n) =>
        p.GetType().GetProperty(n)?.GetValue(p) ?? p.GetType().GetField(n, F | BindingFlags.Public)?.GetValue(p);

    private static List<object> Pos(CleanSlateCoreSession r) =>
        ((System.Collections.IEnumerable)typeof(CleanSlateCoreSession).GetField("_openPositions", F)!.GetValue(r)!).Cast<object>().ToList();

    internal static void Run(Action<bool, string> check)
    {
        const decimal equity = 1000m;
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var base0 = New(equity);
        foreach (var row in stream) base0.StepTimestamp(row[0].TimestampUtcMs, row);
        var cycles = base0.BuildResult().ClosedCycles;
        var active = cycles.Where(c => IsActive(c.ExitReason)).ToList();

        var fBook = typeof(CleanSlateCoreSession).GetField("_pendingActiveCloseBook", F)!;
        var mRegister = fBook.FieldType.GetMethod("Register")!;
        var mIsPending = fBook.FieldType.GetMethod("IsPending")!;
        var fDec = typeof(CleanSlateCoreSession).GetField("_pendingActiveDecisionOpenMs", F)!;

        int tested = 0, injected = 0, plainHorizon = 0, wickHorizon = 0, activeTaken = 0, stopTaken = 0, other = 0;
        int priceOk = 0, costOk = 0, partialResidualOk = 0, partialCases = 0;
        foreach (var c in active)
        {
            foreach (var wick in new[] { 0m, 0.10m })
            {
                var s2 = stream.Select(r => r.ToList()).ToList();
                var fillTs = c.ExitTimeUtcMs;
                var decTs = fillTs - HourMs;
                var ri = s2.FindIndex(r => r[0].TimestampUtcMs == fillTs);
                if (ri < 0) continue;
                var bi = s2[ri].FindIndex(b => b.Symbol == c.Symbol);
                if (bi < 0) continue;
                var fb = s2[ri][bi];
                if (wick > 0m && fb.Open is decimal op)
                {
                    s2[ri][bi] = c.Direction > 0
                        ? fb with { Low = Math.Min(fb.Low, op * (1m - wick)) }
                        : fb with { High = Math.Max(fb.High, op * (1m + wick)), AskHigh = Math.Max(fb.AskHigh ?? 0m, op * (1m + wick) + (fb.Ask - fb.Bid)) };
                }
                fb = s2[ri][bi];
                var r = New(equity);
                var decStep = s2.FindIndex(row => row[0].TimestampUtcMs == decTs);
                if (decStep < 0) continue;
                for (var s = 0; s <= decStep; s++) r.StepTimestamp(s2[s][0].TimestampUtcMs, s2[s]);
                var p = Pos(r).FirstOrDefault(x => (string)PF(x, "Id")! == c.PositionId);
                if (p is null) continue;
                var bk = fBook.GetValue(r)!;
                var posVol = (decimal)PF(p, "VolumeUnits")!;
                if (!(bool)mIsPending.Invoke(bk, new object[] { c.PositionId })!)
                {
                    var ctor = typeof(PendingCloseOrder).GetConstructors()[0];
                    mRegister.Invoke(bk, new object[] { ctor.Invoke(new object[] { c.PositionId, c.Symbol, decTs + 1L, posVol / 2m, true, CleanSlateActivePositionManager.ExitReasonPartialActiveReduce }) });
                    ((Dictionary<string, long>)fDec.GetValue(r)!)[c.PositionId] = decTs;
                    injected++;
                }
                var held = (int)PF(p, "BarsHeld")!;
                p.GetType().GetProperty("HorizonBars")!.SetValue(p, held + 1);
                for (var s = decStep + 1; s < s2.Count; s++) r.StepTimestamp(s2[s][0].TimestampUtcMs, s2[s]);
                var at = r.BuildResult().ClosedCycles.Where(x => x.PositionId == c.PositionId && x.ExitTimeUtcMs == fillTs).ToList();
                tested++;
                if (at.Any(x => IsActive(x.ExitReason))) activeTaken++;
                if (at.Any(x => x.ExitReason == "STOP_LOSS")) stopTaken++;
                var hz = at.Where(x => x.ExitReason == CleanSlateCoreSession.ExitReasonHorizonExit).ToList();
                if (hz.Count == 1 && at.Count == 1)
                {
                    if (wick > 0m) wickHorizon++; else plainHorizon++;
                    var h = hz[0];
                    if (fb.Open is decimal o)
                    {
                        var expected = c.Direction > 0 ? o : (fb.AskOpen ?? o + Math.Max(0m, fb.Ask - fb.Bid));
                        if (h.ExitPrice == Math.Max(0.00000001m, expected)) priceOk++;
                    }
                    // Horizon close at the open carries the Wave2Eval exit slippage as an explicit cost (as active fills do).
                    var eb = stream.SelectMany(x => x).FirstOrDefault(b => b.TimestampUtcMs == h.EntryTimeUtcMs && b.Symbol == h.Symbol);
                    if (eb is not null)
                    {
                        var exp = Math.Max(h.VolumeUnits * eb.EntryCostPerUnitEur, eb.MinimumCommissionEur)
                                + Math.Max(h.VolumeUnits * fb.CloseCostPerUnitEur, fb.MinimumCommissionEur)
                                + Math.Max(0m, fb.AdverseSlippagePrice) * h.VolumeUnits * fb.EurPerUnitPerPrice;
                        if (Math.Abs(h.TotalCostEur - exp) <= 0.0000000001m) costOk++;
                    }
                    if (h.VolumeUnits == posVol) partialResidualOk++;
                    partialCases++;
                }
                else other++;
            }
        }
        var plain = tested / 2;
        check(tested > 0 && plainHorizon == plain && wickHorizon == tested - plain && activeTaken == 0 && stopTaken == 0 && other == 0,
            $"CPR6-1: IA-PR1279-m1 horizon due on the fill bar with a pending active order exits HORIZON_EXIT at the open, before the active fill and before a stop reached by the adverse wick (tested={tested}, injected={injected}, plainHorizon={plainHorizon}, wickHorizon={wickHorizon}, activeTaken={activeTaken}, stopTaken={stopTaken}, other={other})");
        check(tested > 0 && priceOk == tested && partialResidualOk == tested,
            $"CPR6-2: IA-PR1279-m1 horizon exit price == fill-bar open quote (Long BidO / Short AskO) and the whole remaining volume is closed (priceOk={priceOk}, fullVolume={partialResidualOk}, tested={tested})");
        check(tested > 0 && costOk == tested,
            $"CPR6-3: IA-PR1279-m1 horizon exit at the open accounts entry+exit commission + exit slippage (Wave2Eval total cost) (costOk={costOk}, tested={tested})");
    }
}
