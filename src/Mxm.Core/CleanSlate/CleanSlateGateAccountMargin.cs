using System;
using System.Collections.Generic;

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
        // Used = max(committed, broker Margin) (audit PR #1314 @94f19393 M-1): a broker Margin above the margin the book commits (Σ position
        // margins below Account.Margin: tiered leverage, margin add-ons, double → decimal conversion) is used margin too — never free.
        var used = Math.Max(Math.Max(0m, committedMarginEur), brokerMarginEur);
        var reservedBeyondBroker = Math.Max(0m, committedMarginEur - brokerMarginEur);
        // Canonical form (audit PR #1314 m-1 / m-2): when the broker FreeMargin is the cTrader identity Equity − Margin (or more), the
        // broker imposes nothing beyond E − Used (Used >= Margin, so E − Used <= E − Margin <= FreeMargin in real arithmetic) and Free =
        // E − Used with ONE rounding — the correctly rounded value, independent of how the committed margin splits into broker Margin +
        // reservations. A broker FreeMargin BELOW E − Margin constrains further: it is honoured net of the reservations beyond the broker
        // Margin. Both branches meet at FreeMargin = E − Margin up to rounding (continuous in FreeMargin, no jump).
        var free = brokerFreeMarginEur >= equityEur - brokerMarginEur
            ? equityEur - used
            : Math.Min(brokerFreeMarginEur - reservedBeyondBroker, equityEur - used);
        return (used, Math.Max(0m, free));
    }

    /// <summary>
    /// Free margin unică (audit PR #1314 m-2): the ONE Core summation of a set of margins (open positions, held entries, pending orders,
    /// entries admitted earlier on the same close). Decimal addition is not associative at 28 digits, so Replay and Cloud summing the
    /// same margins in their own book order could differ by an ulp (Used == E in one, E + 1 ulp in the other). The canonical order —
    /// ascending value — makes the sum a function of the multiset only: bit-identical in Replay and Cloud.
    /// </summary>
    public static decimal CanonicalMarginSumEur(List<decimal> margins)
    {
        ArgumentNullException.ThrowIfNull(margins);
        var sorted = new List<decimal>(margins);
        sorted.Sort();
        var sum = 0m;
        for (var i = 0; i < sorted.Count; i++) sum += sorted[i];
        return sum;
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

/// <summary>
/// #1314 m-1 / #1322 I-3: evidence of the (Used, Free) pair CONSUMED by the Cloud adapter outside the gate — post-sizing after the gate
/// (Phase POST_SIZING) and the fill revalidation (Phase FILL_REVALIDATION) — with the broker-side inputs and the canonical committed sum
/// handed to <see cref="CleanSlateGateAccountMargin.Compute"/>. Recorded so the checks can prove the consumed pair IS the Core pair.
/// </summary>
public readonly record struct CloudFreeMarginConsumptionTrace(
    long TimestampUtcMs,
    string Symbol,
    string Phase,
    decimal EquityEur,
    decimal BrokerMarginEur,
    decimal BrokerFreeMarginEur,
    decimal CommittedMarginEur,
    decimal UsedMarginEur,
    decimal FreeMarginEur);
