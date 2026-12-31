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

    /// <summary>
    /// The account state the dynamic-universe gate hands to <see cref="DynamicUniverseEligibilityEngine"/> (the ONLY caller path:
    /// CleanSlateDynamicUniverseGate.EvaluateCandidateGate, used by Replay and by the Cloud adapter the cBot runs). Used is consumed as
    /// given (never reconstructed); Free is bounded by E − Used, the SAME decimal expression the engine evaluates, so for any decimal
    /// inputs (broker Free, Used from another summation) the engine identity Free &lt;= E − Used holds by construction: the account is
    /// invalid exactly when Used &gt; E (no tolerance).
    /// </summary>
    public static DynamicUniverseAccountState GateAccountState(
        decimal equityEur, decimal peakEquityEur, decimal usedMarginEur, decimal freeMarginEur, long asOfUtcMs)
    {
        var clampedUsed = Math.Max(0m, usedMarginEur);
        var clampedFree = Math.Max(0m, Math.Min(freeMarginEur, equityEur - clampedUsed));
        return new DynamicUniverseAccountState(
            EquityEur: equityEur,
            PeakEquityEur: Math.Max(peakEquityEur, equityEur),
            UsedMarginEur: clampedUsed,
            FreeMarginEur: clampedFree,
            AsOfUtcMs: asOfUtcMs);
    }
}

/// <summary>
/// Free margin unică — evidence of ONE gate evaluation: the broker-side inputs handed to <see cref="CleanSlateGateAccountMargin.Compute"/>
/// and the (Used, Free) pair the dynamic-universe gate actually received. Recorded identically by Replay and the Cloud adapter so the
/// checks can prove, per evaluation, that the gate pair IS the Core pair (single authority), not an equivalent re-derivation.
/// </summary>
public readonly record struct CleanSlateGateAccountTrace(
    long TimestampUtcMs,
    string Symbol,
    decimal EquityEur,
    decimal BrokerMarginEur,
    decimal BrokerFreeMarginEur,
    decimal CommittedMarginEur,
    decimal GateUsedMarginEur,
    decimal GateFreeMarginEur);
