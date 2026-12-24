// MXM resume 2026-12-24 — PR #1279: rotation-pricing INPUTS (gap Q99 and slippage) aligned with Wave2Eval.
// Deterministic synthetic checks only (SYNTHETIC label); authentic aggregates are quoted in the report, not here.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

internal static class CtraderParityRotationInputsChecks
{
    private const long HourMs = 3_600_000L;

    // Literal transcription of research/wave2eval/Program.cs gap model (GapState, AddGap, GapQ99, GapFloor).
    private sealed class W2Gap { public readonly List<decimal> Sorted = new(); public readonly HashSet<long> Seen = new(); public int SessionCloses; }
    private static decimal W2Floor(string a) => a switch
    {
        "fx" => 0.020m, "metal" => 0.030m, "energy" => 0.030m, "index_eu_us" => 0.025m,
        "index_asia" => 0.025m, "equity" => 0.030m, "crypto" => 0.050m, _ => 0.030m,
    };
    private static void W2Add(W2Gap g, long key, decimal fraction, long closedMs)
    {
        if (!g.Seen.Add(key)) return;
        var idx = g.Sorted.BinarySearch(fraction);
        g.Sorted.Insert(idx < 0 ? ~idx : idx, fraction);
        if (closedMs >= 2 * HourMs) g.SessionCloses++;
    }
    private static decimal W2Q99(W2Gap g, string a)
    {
        var floor = Math.Max(W2Floor(a), 0.001m);
        if (g.Sorted.Count == 0) return floor;
        var rank = (int)Math.Ceiling(0.99 * g.Sorted.Count) - 1;
        if (rank < 0) rank = 0;
        return Math.Max(floor, g.Sorted[Math.Min(rank, g.Sorted.Count - 1)]);
    }

    internal static void Run(Action<bool, string> check)
    {
        // Synthetic H1 series with weekend-like closures and random reopen gaps, per asset class.
        ulong st = 0xD1B54A32D192ED03UL;
        double Next() { st = st * 6364136223846793005UL + 1442695040888963407UL; return ((st >> 11) / (double)(1UL << 53)); }
        var classes = new[] { "fx", "metal", "index_eu_us", "equity", "crypto", "unknown_x" };
        int compared = 0, mismatch = 0, aboveFloor = 0, events = 0;
        foreach (var cls in classes)
        {
            var g = new CleanSlateCausalGapState();
            var w = new W2Gap();
            long t = 0;
            decimal prevBidC = 0m, prevAskC = 0m;
            long prevOpen = long.MinValue;
            decimal px = 100m;
            for (var i = 0; i < 1500; i++)
            {
                // closure: every 120 bars skip 48 hours; occasional 1h holes
                if (i > 0 && i % 120 == 0) t += 48 * HourMs;
                else if (i > 0 && i % 37 == 0) t += HourMs;
                var gapJump = (i > 0 && (i % 120 == 0 || i % 37 == 0)) ? (decimal)((Next() - 0.5) * 0.12) : 0m;
                var open = px * (1m + gapJump);
                var close = open * (1m + (decimal)((Next() - 0.5) * 0.01));
                var spread = close * 0.0002m;
                var bidC = close - spread / 2m; var askC = close + spread / 2m;
                var bidO = open; var askO = open + spread; // Replay/Cloud Open = BidO
                if (prevOpen != long.MinValue && t - prevOpen > HourMs && prevBidC > 0m && prevAskC > 0m)
                {
                    var fr = Math.Max(Math.Abs(bidO / prevBidC - 1m), Math.Abs(askO / prevAskC - 1m));
                    W2Add(w, t, fr, t - (prevOpen + HourMs));
                    events++;
                }
                // Core tracker receives Open = BidO (Replay/Cloud convention) and close quotes; no AskOpen.
                CleanSlateCausalGapReserve.ObserveClosedBar(g, t, open, bidC, askC, bidO, askO);
                var a = CleanSlateCausalGapReserve.NormalizeAssetClass(cls, "X");
                var q1 = CleanSlateCausalGapReserve.GapQ99(g, a);
                var q2 = W2Q99(w, cls == "unknown_x" ? "" : cls);
                compared++;
                if (q1 != q2 || g.ObservedGaps != w.Sorted.Count) mismatch++;
                if (q1 > W2Floor(cls == "unknown_x" ? "" : cls)) aboveFloor++;
                prevOpen = t; prevBidC = bidC; prevAskC = askC; px = close;
                t += HourMs;
            }
        }
        check(compared > 0 && mismatch == 0 && events > 0 && aboveFloor > 0,
            $"CPR7-1: causal H1 gap Q99 (Core CleanSlateCausalGapReserve) == Wave2Eval GapState/AddGap/GapQ99 transcription incl. asset-class floors (compared={compared}, mismatches={mismatch}, gapEvents={events}, aboveFloor={aboveFloor})");

        // Label mapping used by Replay/Cloud bars.
        check(CleanSlateCausalGapReserve.NormalizeAssetClass("FX", "EURUSD") == "fx" &&
              CleanSlateCausalGapReserve.NormalizeAssetClass("FX_MAJOR", "EURUSD") == "fx" &&
              CleanSlateCausalGapReserve.GapFloor("fx") == 0.020m && CleanSlateCausalGapReserve.GapFloor("") == 0.030m,
            "CPR7-2: Replay/Cloud asset-class labels map to Wave2Eval floors (FX -> fx 0.020; unknown -> 0.030)");

        // Slippage input: Wave2Eval slippageBpsPerSide 0.5 x mid.
        var mid = 1.2345m;
        check(CleanSlateCompetingCandidatePricing.Wave2EvalSlippagePrice(mid) == mid * 0.5m / 10_000m &&
              CleanSlateCompetingCandidatePricing.Wave2EvalSlippageBpsPerSide == 0.5m,
            $"CPR7-3: rotation slippage input == Wave2Eval slippageBpsPerSide/1e4 x mid ({CleanSlateCompetingCandidatePricing.Wave2EvalSlippagePrice(mid)})");

        // Replay session: after the deterministic stream, the rotation gap input is the causal Wave2Eval Q99, not the bar reserve.
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var sess = new Mxm.Replay.CleanSlate.CleanSlateCoreSession(new Mxm.Replay.CleanSlate.CleanSlateReplayConfig(
            OperationalCapitalMode.LiveOperational, 1000m, "CPR7", RequireMatureSignal: false,
            ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));
        foreach (var row in stream) sess.StepTimestamp(row[0].TimestampUtcMs, row);
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var gaps = (Dictionary<string, CleanSlateCausalGapState>)typeof(Mxm.Replay.CleanSlate.CleanSlateCoreSession)
            .GetField("_causalGapBySymbol", flags)!.GetValue(sess)!;
        var mRot = typeof(Mxm.Replay.CleanSlate.CleanSlateCoreSession).GetMethod("RotationGapFractionQ99", flags)!;
        int syms = 0, eqFloor = 0, differFromBar = 0;
        var lastBars = stream[^1];
        foreach (var b in lastBars)
        {
            if (!gaps.TryGetValue(b.Symbol, out var g)) continue;
            syms++;
            var q = (decimal)mRot.Invoke(sess, new object[] { b.Symbol, b.GapFractionQ99 })!;
            var cls = CleanSlateCausalGapReserve.NormalizeAssetClass(b.AssetClass, b.Symbol);
            if (q == CleanSlateCausalGapReserve.GapQ99(g, cls)) eqFloor++;
            if (q != b.GapFractionQ99) differFromBar++;
        }
        check(syms > 0 && eqFloor == syms && differFromBar == syms,
            $"CPR7-4: Replay rotation gap input == causal Wave2Eval gap Q99 and differs from the bar GapFractionQ99 (symbols={syms}, equalCausalQ99={eqFloor}, differsFromBarReserve={differFromBar})");
    }
}
