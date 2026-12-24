// Gate 1 V4 (b)+(c) test fixture (2026-12-24): native historical symbol coverage built from the SAME synthetic ticks as the
// pre-flow market evidence (one M1 bucket at 0 ms, server history from 0). Synthetic, zero I/O.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

static class Gate1HistoricalCoverageFixture
{
    /// <param name="barsOnly">true mirrors the cBot CleanSlateHistoryLoader output (M1 Bid bars, Ticks = null).</param>
    /// <param name="truncated">true mirrors a failed extraction (IsTruncated = true).</param>
    public static IReadOnlyDictionary<string, HistoricalSymbolCoverage>? FromEvidence(PreFlowMarketEvidence? m, bool barsOnly = false, bool truncated = false)
    {
        if (m is null) return null;
        var d = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
        foreach (var kv in m.QuoteSeries)
        {
            var ticks = kv.Value.Ticks;
            if (ticks is null || ticks.Count == 0) continue;
            // One M1 bar per minute from 0 to the last tick (carry-forward of the last Bid when a minute has no tick).
            var ordered = ticks.OrderBy(x => x.TimestampUtcMs).ToArray();
            var lastBucket = ordered[^1].TimestampUtcMs / 60_000L;
            var bars = new List<HistoricalM1Bar>((int)lastBucket + 1);
            var idx = 0; var prev = ordered[0].Bid;
            for (var b = 0L; b <= lastBucket; b++)
            {
                decimal hi = prev, lo = prev, close = prev; var any = false;
                while (idx < ordered.Length && ordered[idx].TimestampUtcMs / 60_000L == b)
                {
                    var bid = ordered[idx++].Bid;
                    if (!any) { hi = lo = bid; any = true; } else { hi = Math.Max(hi, bid); lo = Math.Min(lo, bid); }
                    close = bid;
                }
                prev = close;
                bars.Add(new HistoricalM1Bar(b * 60_000L, hi, lo, close));
            }
            d[kv.Key] = new HistoricalSymbolCoverage(kv.Key, 0L, bars, barsOnly ? null : ordered, FxToEurSymbol: kv.Key, FxInvert: true,
                IsTruncated: truncated);
        }
        return d.Count == 0 ? null : d;
    }
}
