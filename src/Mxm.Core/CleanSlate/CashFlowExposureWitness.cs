// MXM Gate 1 (2026-12-24): exposure witness for cash-flow / realized-deal settlement.
// Pure, deterministic, zero I/O. Used identically by live Cloud delta sync and stateless restart reconstruction.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>
/// One broker exposure interval. EntryTimeUtcMs is null when the broker history does not carry the entry time
/// (flatness then cannot be proven while the interval might overlap). CloseTimeUtcMs is null for still-open positions.
/// ClosedAfterSameTimestampCashFlows is the resolved causal phase of the closing deal at its timestamp.
/// </summary>
public sealed record CashFlowExposureWindow(
    long? EntryTimeUtcMs,
    long? CloseTimeUtcMs,
    bool ClosedAfterSameTimestampCashFlows = false);

public static class CashFlowExposureWitness
{
    public const string UnknownPreEquityReasonPrefix = "PRE_CASH_FLOW_EQUITY_UNKNOWN_WITH_UNEXCLUDED_EXPOSURE";

    public static string UnknownPreEquityReason(long transactionId) => $"{UnknownPreEquityReasonPrefix}:{transactionId}";

    /// <summary>
    /// True unless the absence of exposure at a cash flow at timestampUtcMs is demonstrated: every interval either closed
    /// strictly before it (close &lt; ts, or close == ts settled before same-timestamp cash flows) or opened strictly after it.
    /// Unknown entry times are treated as possibly open (fail-closed).
    /// </summary>
    public static bool ExposureNotExcludedAtCashFlow(IReadOnlyList<CashFlowExposureWindow> windows, long timestampUtcMs)
    {
        ArgumentNullException.ThrowIfNull(windows);
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w is null) return true;
            var openedBefore = !w.EntryTimeUtcMs.HasValue || w.EntryTimeUtcMs.Value <= timestampUtcMs;
            var stillOpen = !w.CloseTimeUtcMs.HasValue || w.CloseTimeUtcMs.Value > timestampUtcMs ||
                            (w.CloseTimeUtcMs.Value == timestampUtcMs && w.ClosedAfterSameTimestampCashFlows);
            if (openedBefore && stillOpen) return true;
        }
        return false;
    }

    /// <summary>
    /// True when another exposure is DEMONSTRABLY open at a realized deal (known entry at/before the deal and not closed
    /// in the same settlement phase). Unknown entry times keep the legacy realized-peak update (the conservative side for DD).
    /// </summary>
    public static bool OtherExposureDemonstratedAtDeal(
        IReadOnlyList<CashFlowExposureWindow> windows, long timestampUtcMs, bool dealAfterSameTimestampCashFlows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w is null || !w.EntryTimeUtcMs.HasValue || w.EntryTimeUtcMs.Value > timestampUtcMs) continue;
            var stillOpen = !w.CloseTimeUtcMs.HasValue || w.CloseTimeUtcMs.Value > timestampUtcMs ||
                            (w.CloseTimeUtcMs.Value == timestampUtcMs && !dealAfterSameTimestampCashFlows && w.ClosedAfterSameTimestampCashFlows);
            if (stillOpen) return true;
        }
        return false;
    }
}
