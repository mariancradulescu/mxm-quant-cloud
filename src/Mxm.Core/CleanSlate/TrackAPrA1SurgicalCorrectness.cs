// MXM Track A — PR-A1 surgical engineering correctness (no economic promotion).
// Pure, deterministic, allocation-light helpers shared by research/wave2eval (and future Replay/Cloud authority):
//   A1  gross-vs-net calibrator scale identity, stop-tail inclusive expected cost, sigma aligned with the stop formula;
//   A2  PendingClose lifecycle (capital, risk and direction locked until the actual fill);
//   A4  dual continuous drawdown certification (DD_A exact simultaneous path, DD_B conservative envelope);
//   A1-bis shadow (mid-to-mid) feed policy for the edge calibrator (decoupled by default until Track B validates H3).
// No clocks, no randomness, no storage, no broker access.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>A1: one scale for the edge calibrator, identical at inference and at training.</summary>
public static class CalibratorPredictionScale
{
    /// <summary>
    /// The calibrator input is the UNCALIBRATED GROSS prediction |MuHatBps| (bps, pre-cost, pre-calibration).
    /// It is what CalibrateGrossEdgeBps receives at inference and what must be stored on the position and replayed
    /// into ObserveIfMatured at maturity. NET expected edge (gross - cost) must never be used here.
    /// Non-finite input fails closed (NaN), never silently 0.
    /// </summary>
    public static double UncalibratedGrossPredictionBps(double muHatBps)
        => double.IsFinite(muHatBps) ? Math.Abs(muHatBps) : double.NaN;
}

/// <summary>A1: per-unit EUR cost accounting shared by the allocator candidate and the XIX-A execution gate.</summary>
public static class TrackACostAccounting
{
    /// <summary>
    /// Wave 1A (E474 / E476): the ONLY minimum-commission rule in MXM. The broker minimum applies PER SIDE (per ticket
    /// leg): effective side commission = max(linear side commission at the real volume, minimum per side). Admission
    /// (CashFlowAdjustedPeakEngine), fill revalidation, rotation pricing, universe eligibility and realization
    /// (Replay / NativeBrokerContractCosts used by Wave2Eval) all call this function.
    /// </summary>
    public static decimal EffectiveSideCommissionEur(decimal linearSideCommissionEur, decimal minimumCommissionPerSideEur) =>
        Math.Max(linearSideCommissionEur, minimumCommissionPerSideEur);

    /// <summary>Round trip = entry side + close side, each with the per-side minimum (never one minimum for the round trip).</summary>
    public static decimal EffectiveRoundTripCommissionEur(decimal linearEntryCommissionEur, decimal linearCloseCommissionEur, decimal minimumCommissionPerSideEur) =>
        EffectiveSideCommissionEur(linearEntryCommissionEur, minimumCommissionPerSideEur) +
        EffectiveSideCommissionEur(linearCloseCommissionEur, minimumCommissionPerSideEur);

    /// <summary>EWMA stop-tail cost (bps of mid notional) converted to EUR per unit. Non-finite/negative -> fail-closed exception.</summary>
    public static decimal StopTailPerUnitEur(double stopTailBps, decimal mid, decimal quoteToEur)
    {
        if (!double.IsFinite(stopTailBps) || stopTailBps < 0d || mid <= 0m || quoteToEur <= 0m)
            throw new ArgumentException("TRACKA_STOP_TAIL_INPUT_INVALID");
        return (decimal)(stopTailBps / 10_000d) * mid * quoteToEur;
    }

    /// <summary>
    /// Expected round-trip cost per unit (EUR) = spread + entry/exit commission + expected adverse swap
    /// + 2 * slippage + stop-tail. Identical friction definition to ComputeTrueRoundTripCostBps, so the allocator
    /// never sees a lower cost than the XIX-A gate.
    /// </summary>
    public static decimal ExpectedRoundTripCostPerUnitEur(decimal spreadQuote, decimal quoteToEur, decimal entryCommissionPerUnitEur,
        decimal exitCommissionPerUnitEur, decimal expectedSwapCostPerUnitEur, decimal slippageBps, decimal mid, decimal stopTailPerUnitEur)
    {
        if (spreadQuote < 0m || quoteToEur <= 0m || entryCommissionPerUnitEur < 0m || exitCommissionPerUnitEur < 0m ||
            expectedSwapCostPerUnitEur < 0m || slippageBps < 0m || mid <= 0m || stopTailPerUnitEur < 0m)
            throw new ArgumentException("TRACKA_EXPECTED_COST_INPUT_INVALID");
        return spreadQuote * quoteToEur + entryCommissionPerUnitEur + exitCommissionPerUnitEur + expectedSwapCostPerUnitEur
            + 2m * slippageBps / 10_000m * mid * quoteToEur + stopTailPerUnitEur;
    }

    /// <summary>
    /// One-sigma EUR risk at entry over the declared horizon: SigmaHorizon (fraction) * mid * units * quoteToEur.
    /// This is the same sigma the stop formula is built from (stop = k * sigma, clamped), not StopDistance / 3.
    /// </summary>
    public static decimal SigmaEurAtEntry(double sigmaHorizonFraction, decimal mid, decimal units, decimal quoteToEur)
    {
        if (!double.IsFinite(sigmaHorizonFraction) || sigmaHorizonFraction <= 0d || mid <= 0m || units <= 0m || quoteToEur <= 0m)
            throw new ArgumentException("TRACKA_SIGMA_INPUT_INVALID");
        return (decimal)sigmaHorizonFraction * mid * units * quoteToEur;
    }
}

/// <summary>A2: a decided (full or partial) close that has not been filled yet.</summary>
public sealed record PendingCloseOrder(string PositionId, string Symbol, long DueOpenMs, decimal CloseUnits, bool IsPartial, string Reason);

/// <summary>
/// A2: PendingClose lifecycle. A close decided at H1 close T is only an intention until the first executable M5 bar
/// with OpenMs &gt;= DueOpenMs is processed. Until then the position keeps its margin, risk (stop/stress WCL), direction,
/// marking, stop, FloorGuard and swap accrual. Capital released by the fill can only fund entries whose own fill is not
/// earlier than the close fill (cross-symbol next.OpenMs chronology).
/// </summary>
public sealed class PendingCloseBook
{
    private readonly Dictionary<string, PendingCloseOrder> _pending = new(StringComparer.Ordinal);

    public int Count => _pending.Count;
    public int Registered { get; private set; }
    public int Executed { get; private set; }
    public int Cancelled { get; private set; }
    public int Upgraded { get; private set; }

    public bool Register(PendingCloseOrder order)
    {
        if (order is null || string.IsNullOrWhiteSpace(order.PositionId) || string.IsNullOrWhiteSpace(order.Symbol) ||
            order.DueOpenMs <= 0L || order.CloseUnits <= 0m || string.IsNullOrWhiteSpace(order.Reason))
            throw new ArgumentException("TRACKA_PENDING_CLOSE_INVALID");
        if (_pending.TryGetValue(order.PositionId, out var existing))
        {
            // R2 (R1-m3): full close takes precedence: explicit upgrade partial -> full allowed, never downgrade/stack.
            if (existing.IsPartial && !order.IsPartial)
            {
                _pending[order.PositionId] = order;
                Upgraded++;
                return true;
            }
            return false;
        }
        _pending[order.PositionId] = order;
        Registered++;
        return true;
    }

    public bool IsPending(string positionId) => _pending.ContainsKey(positionId);

    public static bool IsFillDue(long dueOpenMs, long barOpenMs) => dueOpenMs > 0L && barOpenMs >= dueOpenMs;

    /// <summary>Cross-symbol chronology: released capital is usable only by an entry filling at or after the close fill.</summary>
    public static bool EntryMayUseReleasedCapital(long entryFillOpenMs, long closeFillOpenMs) => entryFillOpenMs >= closeFillOpenMs;

    /// <summary>Returns the pending order for the position iff the given fresh bar executes it, and removes it.</summary>
    public PendingCloseOrder? TakeIfDue(string positionId, long barOpenMs)
    {
        if (!_pending.TryGetValue(positionId, out var o) || !IsFillDue(o.DueOpenMs, barOpenMs)) return null;
        _pending.Remove(positionId);
        Executed++;
        return o;
    }

    /// <summary>The position left the book by another path (stop, horizon, FloorGuard) before the planned fill.</summary>
    public bool Cancel(string positionId)
    {
        if (!_pending.Remove(positionId)) return false;
        Cancelled++;
        return true;
    }
}

/// <summary>
/// A4: dual continuous drawdown certification.
/// DD_A: exact simultaneous mark (all positions at the SAME M5 close). The peak is maintained EXCLUSIVELY on this path.
/// DD_B: conservative adverse envelope (simultaneous adverse extremes, including pre-removal adverse marks of positions
/// stopped/closed inside the bar) measured against the same DD_A peak. Invariant DD_A &lt;= DD_B holds by construction.
/// </summary>
public sealed class DualContinuousDrawdownTracker
{
    public DualContinuousDrawdownTracker(decimal initialEquity)
    {
        if (initialEquity <= 0m) throw new ArgumentException("TRACKA_DD_INITIAL_EQUITY_INVALID");
        Peak = initialEquity;
    }

    public decimal Peak { get; private set; }
    public decimal MaxDdExact { get; private set; }
    public decimal MaxDdEnvelope { get; private set; }
    public int InvariantViolations { get; private set; }
    public long Observations { get; private set; }

    public (decimal DdExact, decimal DdEnvelope) Observe(decimal exactEquity, decimal adverseEnvelopeEquity)
    {
        var envelope = Math.Min(exactEquity, adverseEnvelopeEquity);
        if (exactEquity > Peak) Peak = exactEquity;
        var ddA = Peak > 0m ? Math.Max(0m, (Peak - exactEquity) / Peak) : 1m;
        var ddB = Peak > 0m ? Math.Max(0m, (Peak - envelope) / Peak) : 1m;
        if (ddA > ddB) InvariantViolations++;
        if (ddA > MaxDdExact) MaxDdExact = ddA;
        if (ddB > MaxDdEnvelope) MaxDdEnvelope = ddB;
        Observations++;
        return (ddA, ddB);
    }

    public bool IsCertifiedBelow(decimal limit) => InvariantViolations == 0 && MaxDdExact <= MaxDdEnvelope && MaxDdEnvelope < limit;

    /// <summary>Realized balance drawdown from chronologically ordered closed cycles (distinct from equity DD).</summary>
    public static decimal BalanceDrawdownFraction(decimal initialBalance, IEnumerable<(long ExitMs, decimal NetEur)> closedCycles)
    {
        if (initialBalance <= 0m) throw new ArgumentException("TRACKA_DD_INITIAL_BALANCE_INVALID");
        var list = new List<(long ExitMs, decimal NetEur)>(closedCycles);
        list.Sort((a, b) => a.ExitMs.CompareTo(b.ExitMs));
        decimal bal = initialBalance, peak = initialBalance, max = 0m;
        foreach (var c in list)
        {
            bal += c.NetEur;
            if (bal > peak) peak = bal;
            var dd = peak > 0m ? (peak - bal) / peak : 1m;
            if (dd > max) max = dd;
        }
        return max;
    }
}

/// <summary>
/// A1-bis: mid-to-mid shadow counterfactual episodes (no stop, no margin, overlapping horizons) are NOT realizable
/// executions. They keep feeding ShadowCounterfactualReplay telemetry, but feed the edge calibrator only when explicitly
/// enabled (default false until Track B validates H3).
/// </summary>
public sealed record ShadowCalibratorFeedPolicy
{
    public static ShadowCalibratorFeedPolicy Default { get; } = new();
    public bool FeedMidToMidShadowIntoEdgeCalibrator { get; init; }
    public bool ShouldFeedEdgeCalibrator(bool isMidToMidShadowEpisode) => !isMidToMidShadowEpisode || FeedMidToMidShadowIntoEdgeCalibrator;
}
