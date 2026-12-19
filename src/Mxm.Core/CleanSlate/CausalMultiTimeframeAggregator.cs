// MXM Val 6 SEM-M6 (Part 1) — Strictly Causal, Anti-Lookahead Multi-Timeframe OHLCV Aggregator.
//
// Design contract:
//  * Pure C# .NET 10 computation: zero LocalStorage, zero I/O, zero DateTime.Now/UtcNow, zero Random.
//  * Absolute anti-lookahead invariant:
//      - Ignores any source bar with CloseTimeUtcMs > decisionTimeUtcMs.
//      - Emits an aggregated target bar for [bucketStart, bucketStart + tfMs) ONLY when
//        bucketEnd <= decisionTimeUtcMs (the higher-timeframe bar is completely closed) AND
//        minimum coverage fraction is met. No partial/in-progress higher-timeframe bars ever leak.
//  * 100% deterministic and invariant to input ordering of source bars.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public enum CausalTimeframe
{
    M5 = 5,
    M15 = 15,
    M30 = 30,
    H1 = 60,
    H4 = 240,
}

public static class CausalTimeframeExtensions
{
    public static long DurationMs(this CausalTimeframe tf) => (long)tf * 60_000L;

    public static string ToCode(this CausalTimeframe tf) => tf switch
    {
        CausalTimeframe.M5 => "M5",
        CausalTimeframe.M15 => "M15",
        CausalTimeframe.M30 => "M30",
        CausalTimeframe.H1 => "H1",
        CausalTimeframe.H4 => "H4",
        _ => "UNKNOWN",
    };
}

public readonly record struct CausalOhlcvBar(
    long OpenTimeUtcMs,
    long CloseTimeUtcMs,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    decimal Volume);

public static class CausalMultiTimeframeAggregator
{
    /// <summary>
    /// Aggregates closed source bars into strictly closed target-timeframe bars as of decisionTimeUtcMs.
    /// Any source bar with CloseTimeUtcMs > decisionTimeUtcMs or any target bucket whose CloseTimeUtcMs > decisionTimeUtcMs
    /// is strictly excluded (zero look-ahead).
    /// </summary>
    public static IReadOnlyList<CausalOhlcvBar> Aggregate(
        IReadOnlyList<CausalOhlcvBar>? sourceBars,
        CausalTimeframe sourceTimeframe,
        CausalTimeframe targetTimeframe,
        long decisionTimeUtcMs,
        double minCoverageFraction = 1.0d)
    {
        if (sourceBars is null || sourceBars.Count == 0)
            return Array.Empty<CausalOhlcvBar>();

        var srcMin = (int)sourceTimeframe;
        var tgtMin = (int)targetTimeframe;
        if (srcMin <= 0 || tgtMin <= 0 || tgtMin < srcMin || tgtMin % srcMin != 0)
            return Array.Empty<CausalOhlcvBar>();
        if (!double.IsFinite(minCoverageFraction) || minCoverageFraction <= 0d || minCoverageFraction > 1.0d)
            return Array.Empty<CausalOhlcvBar>();

        var srcMs = sourceTimeframe.DurationMs();
        var tgtMs = targetTimeframe.DurationMs();
        var expectedBarsPerBucket = tgtMin / srcMin;
        var minRequiredBars = Math.Max(1, (int)Math.Ceiling(expectedBarsPerBucket * minCoverageFraction - 1e-12d));

        // Filter strictly causal & OHLC-consistent source bars and deduplicate by OpenTimeUtcMs
        // in a strictly order-invariant, fail-closed manner:
        //   - R1-m2 (W4): enforce High >= max(Open, Close) and Low <= min(Open, Close).
        //   - R1-m3 (W5): exact duplicates collapse to one bar; conflicting duplicates at the same
        //                 OpenTimeUtcMs are rejected fail-closed regardless of input ordering.
        var validByOpen = new SortedDictionary<long, CausalOhlcvBar>();
        var conflictedOpenTimes = new HashSet<long>();
        for (var i = 0; i < sourceBars.Count; i++)
        {
            var b = sourceBars[i];
            if (b.CloseTimeUtcMs > decisionTimeUtcMs)
                continue;
            if (b.CloseTimeUtcMs <= b.OpenTimeUtcMs)
                continue;
            if (b.CloseTimeUtcMs - b.OpenTimeUtcMs > srcMs)
                continue;
            if (b.Open <= 0m || b.High <= 0m || b.Low <= 0m || b.Close <= 0m ||
                b.High < b.Low ||
                b.High < Math.Max(b.Open, b.Close) ||
                b.Low > Math.Min(b.Open, b.Close) ||
                b.Volume < 0m)
                continue;
            if (conflictedOpenTimes.Contains(b.OpenTimeUtcMs))
                continue;
            if (validByOpen.TryGetValue(b.OpenTimeUtcMs, out var existing))
            {
                if (existing != b)
                {
                    validByOpen.Remove(b.OpenTimeUtcMs);
                    conflictedOpenTimes.Add(b.OpenTimeUtcMs);
                }
            }
            else
            {
                validByOpen[b.OpenTimeUtcMs] = b;
            }
        }

        if (validByOpen.Count == 0)
            return Array.Empty<CausalOhlcvBar>();

        if (targetTimeframe == sourceTimeframe)
        {
            var direct = new List<CausalOhlcvBar>(validByOpen.Count);
            foreach (var kv in validByOpen)
                direct.Add(kv.Value);
            return direct;
        }

        var result = new List<CausalOhlcvBar>();
        long currentBucketStart = long.MinValue;
        decimal open = 0m, high = 0m, low = 0m, close = 0m, volume = 0m;
        int count = 0;

        void FlushBucket()
        {
            if (currentBucketStart == long.MinValue || count < minRequiredBars)
                return;
            var bucketEnd = currentBucketStart + tgtMs;
            if (bucketEnd <= decisionTimeUtcMs)
            {
                result.Add(new CausalOhlcvBar(currentBucketStart, bucketEnd, open, high, low, close, volume));
            }
        }

        foreach (var kv in validByOpen)
        {
            var b = kv.Value;
            var bucketStart = FloorToGrid(b.OpenTimeUtcMs, tgtMs);
            var bucketEnd = bucketStart + tgtMs;

            // Never emit or accumulate a bucket that has not fully closed by decisionTimeUtcMs.
            if (bucketEnd > decisionTimeUtcMs)
                continue;
            if (b.CloseTimeUtcMs > bucketEnd)
                continue;

            if (bucketStart != currentBucketStart)
            {
                FlushBucket();
                currentBucketStart = bucketStart;
                open = b.Open;
                high = b.High;
                low = b.Low;
                close = b.Close;
                volume = b.Volume;
                count = 1;
            }
            else
            {
                if (b.High > high) high = b.High;
                if (b.Low < low) low = b.Low;
                close = b.Close;
                volume += b.Volume;
                count++;
            }
        }

        FlushBucket();
        return result;
    }

    public static IReadOnlyDictionary<CausalTimeframe, IReadOnlyList<CausalOhlcvBar>> AggregateAll(
        IReadOnlyList<CausalOhlcvBar>? sourceBars,
        CausalTimeframe sourceTimeframe,
        IReadOnlyList<CausalTimeframe>? targetTimeframes,
        long decisionTimeUtcMs,
        double minCoverageFraction = 1.0d)
    {
        var map = new Dictionary<CausalTimeframe, IReadOnlyList<CausalOhlcvBar>>();
        if (targetTimeframes is null || targetTimeframes.Count == 0)
            return map;

        for (var i = 0; i < targetTimeframes.Count; i++)
        {
            var tf = targetTimeframes[i];
            if (map.ContainsKey(tf)) continue;
            map[tf] = Aggregate(sourceBars, sourceTimeframe, tf, decisionTimeUtcMs, minCoverageFraction);
        }

        return map;
    }

    private static long FloorToGrid(long timestampMs, long stepMs)
    {
        var rem = timestampMs % stepMs;
        if (rem < 0) rem += stepMs;
        return timestampMs - rem;
    }
}
