// MXM D2 remediation (2026-12-24, TEAM_DIRECTION_2026-12-24_2104): realizable observation of rejected candidates.
//
// Problem (D2): the edge calibrator learns only from the system's own executed cycles. A bucket whose calibrated gross
// edge reaches zero produces REJECT_NO_NET_EDGE for every later candidate, so it receives no new observation and stays
// frozen. The existing shadow feed (A1-bis) is mid-to-mid, without stop, margin or de-overlap and stays DISABLED.
//
// This observer is NOT that shadow feed. It follows ONLY candidates that passed the executive partition and the risk
// pre-caps and were then refused by the allocator with REJECT_NO_NET_EDGE (and, IA-1283-m2, that the caller verified as
// feasible at the broker minimum lot under the allocator's WCL / factor / margin caps), and measures what an executable cycle would
// have realized:
//   * entry at the decision quote side (long ASK, short BID), the candidate's reference price;
//   * protective stop at the candidate's own stop distance, triggered on the documented side (long BID low <= stop,
//     short ASK high >= stop); fill = stop -/+ the candidate's adverse reserve, or the bar open if the bar gapped through;
//   * a stop touched inside a bar wins over the horizon exit of the same bar (conservative);
//   * horizon exit after HorizonBars completed H1 bars at the executable close side (long BID, short ASK);
//   * one pending observation per (symbol, horizon, direction), like the real "already open" rule (no overlap inflation);
//   * the outcome is released ONLY at the close of the bar that decided it (no lookahead); bars closing later are ignored.
// The observation is a counterfactual research measurement for the calibrator: it never enters cash, equity, DD, cycles,
// HARD21 or NET. No risk limit, cap, hurdle, prior or decay is changed. Opt-in, default OFF. Economic effect UNDEMONSTRATED.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public readonly record struct RejectedCandidateRegistration(
    string Symbol,
    int Direction,
    int HorizonBars,
    long DecisionTimeUtcMs,
    decimal EntryBid,
    decimal EntryAsk,
    decimal StopDistancePrice,
    decimal StopReservePrice,
    string CalibrationFamilyKey,
    string Timeframe,
    CausalVolatilityRegime Regime,
    double PredictedGrossBps);

public readonly record struct RealizableBidAskBar(
    string Symbol, long OpenUtcMs, long CloseUtcMs,
    decimal BidO, decimal BidH, decimal BidL, decimal BidC,
    decimal AskO, decimal AskH, decimal AskL, decimal AskC);

public readonly record struct RealizableCounterfactualOutcome(
    RejectedCandidateRegistration Candidate,
    long ExitTimeUtcMs,
    string ExitReason,
    decimal EntryExecPrice,
    decimal ExitExecPrice,
    double GrossMidBps,
    double ExecutableBps)
{
    /// <summary>Calibrator observation on the same scale as executed cycles (gross mid bps), dated at the exit bar close.</summary>
    public EdgeCalibrationObservation ToCalibrationObservation() => new(
        Candidate.CalibrationFamilyKey, Candidate.Timeframe, Candidate.Regime, Candidate.PredictedGrossBps, GrossMidBps, ExitTimeUtcMs);
}

public sealed class RealizableRejectedCandidateObserver
{
    public const string ConfigKey = "remediationRealizableRejectedCandidateFeed";
    public const string EligibleReason = "REJECT_NO_NET_EDGE";
    public const string ExitStop = "CF_STOP";
    public const string ExitStopGap = "CF_STOP_GAP";
    public const string ExitHorizon = "CF_HORIZON";
    public const int DefaultMaxPending = 4096;

    private sealed class Pending
    {
        public RejectedCandidateRegistration R;
        public decimal EntryExec, EntryMid, Stop;
        public int BarsHeld;
        public long LastBarOpenMs = long.MinValue;
    }

    private readonly List<Pending> _pending = new();
    private readonly int _maxPending;

    public long Registered { get; private set; }
    public long RejectedIneligibleReason { get; private set; }
    public long RejectedDuplicatePending { get; private set; }
    public long RejectedInvalid { get; private set; }
    public long RejectedCapacity { get; private set; }
    public long IgnoredBarsNotYetClosed { get; private set; }
    public long Matured { get; private set; }
    public long StopExits { get; private set; }
    public long StopGapExits { get; private set; }
    public long HorizonExits { get; private set; }
    public int PendingCount => _pending.Count;

    public RealizableRejectedCandidateObserver(int maxPending = DefaultMaxPending)
    {
        if (maxPending <= 0) throw new ArgumentOutOfRangeException(nameof(maxPending));
        _maxPending = maxPending;
    }

    /// <summary>Registers a refused candidate. Only REJECT_NO_NET_EDGE is eligible; everything else is ignored.</summary>
    public bool TryRegister(string? reason, RejectedCandidateRegistration r)
    {
        if (!string.Equals(reason, EligibleReason, StringComparison.Ordinal)) { RejectedIneligibleReason++; return false; }
        if (string.IsNullOrWhiteSpace(r.Symbol) || r.Direction is not (1 or -1) || r.HorizonBars <= 0 ||
            r.EntryBid <= 0m || r.EntryAsk < r.EntryBid || r.StopDistancePrice <= 0m || r.StopReservePrice < 0m ||
            string.IsNullOrWhiteSpace(r.CalibrationFamilyKey) || string.IsNullOrWhiteSpace(r.Timeframe) ||
            !double.IsFinite(r.PredictedGrossBps) || r.PredictedGrossBps < 0d)
        { RejectedInvalid++; return false; }
        foreach (var p in _pending)
            if (p.R.Direction == r.Direction && p.R.HorizonBars == r.HorizonBars && string.Equals(p.R.Symbol, r.Symbol, StringComparison.Ordinal))
            { RejectedDuplicatePending++; return false; }
        if (_pending.Count >= _maxPending) { RejectedCapacity++; return false; }
        var entryExec = r.Direction > 0 ? r.EntryAsk : r.EntryBid;
        var stop = r.Direction > 0 ? entryExec - r.StopDistancePrice : entryExec + r.StopDistancePrice;
        if (stop <= 0m) { RejectedInvalid++; return false; }
        _pending.Add(new Pending { R = r, EntryExec = entryExec, EntryMid = (r.EntryBid + r.EntryAsk) / 2m, Stop = stop });
        Registered++;
        return true;
    }

    /// <summary>
    /// Advances pending observations with the bars that closed at closeTimeUtcMs. Only bars that opened at or after the
    /// decision and closed at or before closeTimeUtcMs are used; each pending candidate advances at most once per bar.
    /// Returns the outcomes decided by these bars, each dated at its bar close.
    /// </summary>
    public IReadOnlyList<RealizableCounterfactualOutcome> OnBarsClosed(long closeTimeUtcMs, IEnumerable<RealizableBidAskBar> bars)
    {
        ArgumentNullException.ThrowIfNull(bars);
        var outcomes = new List<RealizableCounterfactualOutcome>();
        if (_pending.Count == 0) return outcomes;
        var bySymbol = new Dictionary<string, RealizableBidAskBar>(StringComparer.Ordinal);
        foreach (var b in bars)
        {
            if (b.CloseUtcMs > closeTimeUtcMs) { IgnoredBarsNotYetClosed++; continue; } // anti-lookahead
            if (b.BidL <= 0m || b.AskH < b.BidL || b.BidC <= 0m || b.AskC < b.BidC || b.BidO <= 0m || b.AskO < b.BidO) continue;
            if (!bySymbol.TryGetValue(b.Symbol, out var prev) || b.CloseUtcMs > prev.CloseUtcMs) bySymbol[b.Symbol] = b;
        }
        for (var i = 0; i < _pending.Count; i++)
        {
            var p = _pending[i];
            if (!bySymbol.TryGetValue(p.R.Symbol, out var b)) continue;
            if (b.OpenUtcMs < p.R.DecisionTimeUtcMs || b.OpenUtcMs <= p.LastBarOpenMs) continue; // only bars after the decision
            p.LastBarOpenMs = b.OpenUtcMs;
            var dir = p.R.Direction;
            string? reason = null;
            decimal exit = 0m;
            if (dir > 0 ? b.BidL <= p.Stop : b.AskH >= p.Stop)
            {
                var gap = dir > 0 ? b.BidO <= p.Stop : b.AskO >= p.Stop;
                if (dir > 0) exit = gap ? Math.Min(b.BidO, p.Stop - p.R.StopReservePrice) : p.Stop - p.R.StopReservePrice;
                else exit = gap ? Math.Max(b.AskO, p.Stop + p.R.StopReservePrice) : p.Stop + p.R.StopReservePrice;
                if (exit <= 0m) exit = dir > 0 ? b.BidL : b.AskH;
                reason = gap ? ExitStopGap : ExitStop;
            }
            else
            {
                p.BarsHeld++;
                if (p.BarsHeld >= p.R.HorizonBars) { exit = dir > 0 ? b.BidC : b.AskC; reason = ExitHorizon; }
            }
            if (reason is null) continue;
            // IA-1283-m3 (supersedes the IA-1283-m1 min convention, by MXM DIRECTOR decision 2026-12-24 22:22 EET):
            // stop exits (CF_STOP and CF_STOP_GAP alike) convert the BID/ASK fill to mid with max(open spread, close spread)
            // of the triggering bar, EXACTLY the convention of the executed cycles that feed the same calibrator bucket
            // (Wave2Eval: Close(p, fill, Math.Max(bar.AskO - bar.BidO, bar.AskC - bar.BidC), c, gap ? "STOP_GAP" : "STOP")).
            // The executed convention is NOT changed (R1_N1_control stays comparable to authentic N1). Consequence, declared:
            // this reintroduces the optimistic stop-spread convention removed by m1 (a wider bar spread makes a stop gross-mid
            // outcome less negative), now SHARED by both calibrator sources instead of biasing D2 alone (IA-1283-i6, executed
            // convention, out of scope). ExecutableBps and every NET identity are unaffected. Difference that remains: D2 reads
            // the triggering H1 bar, executed cycles the triggering M5 bar. Horizon exits fill at the close: close spread.
            var spread = reason == ExitHorizon ? b.AskC - b.BidC : Math.Max(b.AskO - b.BidO, b.AskC - b.BidC);
            var exitMid = dir > 0 ? exit + spread / 2m : exit - spread / 2m;
            var gross = (double)(dir * (exitMid - p.EntryMid) / p.EntryMid * 10_000m);
            var exec = (double)(dir * (exit - p.EntryExec) / p.EntryMid * 10_000m);
            outcomes.Add(new RealizableCounterfactualOutcome(p.R, b.CloseUtcMs, reason, p.EntryExec, exit, gross, exec));
            Matured++;
            if (reason == ExitHorizon) HorizonExits++; else if (reason == ExitStopGap) StopGapExits++; else StopExits++;
            _pending.RemoveAt(i);
            i--;
        }
        return outcomes;
    }
}
