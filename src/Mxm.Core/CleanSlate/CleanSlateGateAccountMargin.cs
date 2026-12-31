using System;

namespace Mxm.Core.CleanSlate;

/// <summary>
/// Free margin unică: the ONE Core computation of the (used, free) margin pair fed to the dynamic-universe gate, consumed identically
/// by Replay (CleanSlateReplayRunner) and the Cloud adapter (CleanSlateCloudStatelessAdapter).
/// cTrader semantics: Account.FreeMargin = Equity − Margin; the margin reserved by held / pending entries beyond the broker Margin is
/// committed, hence not free. Used = Committed (passed through, never reconstructed as E − Free). Free is fail-closed: never above the
/// broker free margin net of the reservations, never above E − Used (the SAME decimal expression DynamicUniverseEligibilityEngine
/// evaluates, so the pair is exactly consistent: no tolerance). An over-committed account (Used &gt; E) gets Free = 0 and stays invalid.
/// </summary>
public static class CleanSlateGateAccountMargin
{
    public static (decimal UsedMarginEur, decimal FreeMarginEur) Compute(
        decimal equityEur, decimal brokerMarginEur, decimal brokerFreeMarginEur, decimal committedMarginEur)
    {
        var used = Math.Max(0m, committedMarginEur);
        var reservedBeyondBroker = Math.Max(0m, committedMarginEur - brokerMarginEur);
        var brokerFree = Math.Min(brokerFreeMarginEur, equityEur - brokerMarginEur) - reservedBeyondBroker;
        var free = Math.Max(0m, Math.Min(brokerFree, equityEur - used));
        return (used, free);
    }
}
