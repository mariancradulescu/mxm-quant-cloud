// MXM resume 2026-12-24 — PR #1279: causal H1 gap reserve identical to Wave2Eval (GapState / AddGap / GapQ99),
// reconstructed from closed H1 bars only, so Replay and Cloud rotation inputs use the Wave2Eval gap Q99 instead of the
// bar / canonical minimum reserve. Stateless: rebuilt from the closed-bar history on every reconstruction.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>Per-symbol causal gap history (Wave2Eval GapState).</summary>
public sealed class CleanSlateCausalGapState
{
    internal readonly List<decimal> Sorted = new();
    internal readonly HashSet<long> Seen = new();
    internal long FirstSeenMs = long.MaxValue;
    internal int SessionCloses;
    internal long LastOpenMs = long.MinValue;
    public long LastObservedCloseMs => LastOpenMs == long.MinValue ? 0L : LastOpenMs + CleanSlateCausalGapReserve.HourMs;
    internal decimal LastBidC;
    internal decimal LastAskC;
    public int ObservedGaps => Sorted.Count;
    /// <summary>EXP-C1 (opt-in, passive): observed close calendar, hour-of-week bitmask (168 bits). Never read when EXP-C1 is OFF.</summary>
    internal readonly ulong[] ExpC1CloseMask = new ulong[3];
}

/// <summary>
/// Wave2Eval gap model on H1 bars: a gap event exists when the current H1 open is more than one hour after the previous
/// H1 open of the same symbol; fraction = max(|BidO/prevBidC − 1|, |AskO/prevAskC − 1|); Q99 = max(asset-class floor,
/// ceil(0.99·n)-th observed gap). Requires the bar Open (Bid open); bars without an observed Open contribute no gap event.
/// </summary>
public static class CleanSlateCausalGapReserve
{
    public const long HourMs = 3_600_000L;
    public const long SessionCloseMinMs = 2 * HourMs;
    public const long CanCrossHistoryMs = 14 * 24 * HourMs;
    public const decimal UnknownGapFloor = 0.030m;

    public static decimal GapFloor(string? assetClass)
    {
        var floor = (assetClass ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "fx" => 0.020m,
            "metal" => 0.030m,
            "energy" => 0.030m,
            "index_eu_us" => 0.025m,
            "index_asia" => 0.025m,
            "equity" => 0.030m,
            "crypto" => 0.050m,
            _ => UnknownGapFloor,
        };
        return Math.Max(floor, ContinuousRiskConfig.DefaultMinGapReserveFraction);
    }

    /// <summary>Maps Replay/Cloud asset-class labels (for example FX, FX_MAJOR) to the Wave2Eval asset class keys.</summary>
    public static string NormalizeAssetClass(string? assetClass, string? symbol)
    {
        var a = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        if (a is "fx" or "metal" or "energy" or "index_eu_us" or "index_asia" or "equity" or "crypto") return a;
        if (a.StartsWith("fx", StringComparison.Ordinal)) return "fx";
        if (a.StartsWith("metal", StringComparison.Ordinal)) return "metal";
        if (a.StartsWith("energy", StringComparison.Ordinal)) return "energy";
        if (a.StartsWith("crypto", StringComparison.Ordinal)) return "crypto";
        if (a.StartsWith("equity", StringComparison.Ordinal) || a.StartsWith("stock", StringComparison.Ordinal)) return "equity";
        if (a.StartsWith("index", StringComparison.Ordinal))
            return a.Contains("asia", StringComparison.Ordinal) ? "index_asia" : "index_eu_us";
        return string.Empty;
    }

    public static void ObserveClosedBar(
        CleanSlateCausalGapState g, long openMs, decimal? open, decimal bidClose, decimal askClose, decimal? bidOpen, decimal? askOpen)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (openMs <= g.LastOpenMs) return; // strictly chronological, duplicates ignored
        if (g.FirstSeenMs == long.MaxValue) g.FirstSeenMs = openMs;
        if (g.LastOpenMs != long.MinValue && openMs - g.LastOpenMs > HourMs && g.LastBidC > 0m && g.LastAskC > 0m &&
            open is decimal o && o > 0m)
        {
            // Replay/Cloud convention (see Replay active fills): bar Open is the Bid open (BidO); AskO = AskOpen ?? BidO + close spread.
            var bo = bidOpen ?? o;
            var ao = askOpen ?? (o + Math.Max(0m, askClose - bidClose));
            if (bo > 0m && ao > 0m)
            {
                var fr = Math.Max(Math.Abs(bo / g.LastBidC - 1m), Math.Abs(ao / g.LastAskC - 1m));
                if (g.Seen.Add(openMs))
                {
                    var idx = g.Sorted.BinarySearch(fr);
                    g.Sorted.Insert(idx < 0 ? ~idx : idx, fr);
                    if (openMs - (g.LastOpenMs + HourMs) >= SessionCloseMinMs) g.SessionCloses++;
                }
            }
        }
        // EXP-C1 (opt-in, passive): the last bar before any observed gap marks a session/weekend close in the calendar.
        if (g.LastOpenMs != long.MinValue && openMs - g.LastOpenMs > HourMs) ExpC1CausalConstraintCleanup.MarkClose(g.ExpC1CloseMask, g.LastOpenMs);
        g.LastOpenMs = openMs;
        g.LastBidC = bidClose;
        g.LastAskC = askClose;
    }

    public static decimal GapQ99(CleanSlateCausalGapState g, string wave2AssetClass)
    {
        ArgumentNullException.ThrowIfNull(g);
        var floor = GapFloor(wave2AssetClass);
        if (g.Sorted.Count == 0) return floor;
        var rank = (int)Math.Ceiling(0.99 * g.Sorted.Count) - 1;
        if (rank < 0) rank = 0;
        return Math.Max(floor, g.Sorted[Math.Min(rank, g.Sorted.Count - 1)]);
    }

    public static bool CanCross(CleanSlateCausalGapState g, long nowMs, string wave2AssetClass)
    {
        if (string.Equals(wave2AssetClass, "crypto", StringComparison.OrdinalIgnoreCase)) return true;
        if (g.SessionCloses > 0) return true;
        if (g.FirstSeenMs == long.MaxValue) return true;
        return nowMs - g.FirstSeenMs < CanCrossHistoryMs;
    }
}
