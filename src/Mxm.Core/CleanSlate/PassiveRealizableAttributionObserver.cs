// MXM EXP-S1 (2026-12-24, TEAM_DIRECTION_2026-12-24_2348): passive, decision-neutral realizable attribution of ALL
// executive-admitted CompactAlpha candidates (filled AND allocator/decision-rejected), with MFE/MAE excursion telemetry.
//
// Mechanics reuse the causal realizable path of RealizableRejectedCandidateObserver (D2) WITHOUT changing D2:
//   * entry at the decision quote executable side (long ASK, short BID), entry mid = (bid + ask) / 2;
//   * protective stop at the candidate's own stop distance, triggered on the executable side (long BID low <= stop,
//     short ASK high >= stop); fill = stop -/+ the candidate's adverse reserve, or the bar open if the bar gapped through;
//   * a stop touched inside a bar wins over the horizon exit of the same bar (stop-first, conservative);
//   * horizon exit after HorizonBars completed H1 bars at the executable close side (long BID, short ASK);
//   * one pending observation per (symbol, horizon, direction): no overlap inflation (non-overlapping observations);
//   * only bars with OpenUtcMs >= DecisionTimeUtcMs and CloseUtcMs <= now are used; the outcome is released only at the
//     close of the bar that decided it (no lookahead).
// Unlike D2, EVERY final decision reason is eligible, and the observer NEVER produces a calibrator observation: it only
// accumulates PUBLIC AGGREGATES (symbol x horizon x decision month x final reason). It never touches cash, equity, DD,
// cycles, HARD21, positions, the allocator or any decision. Opt-in, default OFF. Economic effect UNDEMONSTRATED.
//
// Formulas (bps, denominator = entry mid M0; d = +1 long, -1 short; E = entry executable; X = exit executable):
//   stop-exit mid conversion: exitMid = X +/- max(spread open, spread close)/2 of the triggering bar (same convention as
//     D2 after IA-1283-m3 and as executed cycles); horizon exit: close spread.
//   grossMidBps   = d * (exitMid - M0) / M0 * 1e4
//   executableBps = d * (X - E) / M0 * 1e4                    (spread paid on both sides, no commission/slippage/swap)
//   netExecBps    = executableBps - commissionRoundTripBps - slippageRoundTripBps - swapCostBps
//     commissionRoundTripBps = (entry + exit commission at the broker minimum lot, decision quote) / min-lot notional * 1e4
//     slippageRoundTripBps   = 2 * slippageBpsPerSide
//     swapCostBps            = expected ADVERSE swap over [decision, decision + H] at min lot / min-lot notional * 1e4 (>= 0)
//   MFE (executable side) long  = max(0, (BidH - E) / M0 * 1e4);  short = max(0, (E - AskL) / M0 * 1e4)
//   MAE (executable side) long  = max(0, (E - BidL) / M0 * 1e4);  short = max(0, (AskH - E) / M0 * 1e4)
//   givebackBps = MFE - executableBps
//   CONSERVATIVE STOP-BAR RULE: on a stop-triggered bar the intrabar order is unknown, so that bar's favorable extreme is
//   EXCLUDED from MFE (it may have happened after the stop); its adverse extreme is INCLUDED in MAE (conservative).
//   On a horizon-exit bar the exit is at the close, so the whole bar is included.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public readonly record struct PassiveAttributionRegistration(
    string Symbol,
    int Direction,
    int HorizonBars,
    long DecisionTimeUtcMs,
    decimal EntryBid,
    decimal EntryAsk,
    decimal StopDistancePrice,
    decimal StopReservePrice,
    string FinalReason,
    string MinLotFeasibility,
    double CommissionRoundTripBps,
    double SlippageRoundTripBps,
    double SwapCostBps);

public readonly record struct PassiveAttributionOutcome(
    PassiveAttributionRegistration Candidate,
    long ExitTimeUtcMs,
    string ExitReason,
    double GrossMidBps,
    double ExecutableBps,
    double NetExecBps,
    double MfeBps,
    double MaeBps,
    double StopDistanceBps);

public sealed class PassiveAttributionAggregate
{
    public long Count, StopExits, StopGapExits, HorizonExits, PositiveNetCount, MfePositiveThenNegativeExitCount;
    public long MfeGeStopDistanceCount, MfeGe20BpsCount, MfeGe50BpsCount;
    public long MfeGeStopDistanceThenNonPositiveExitCount, MfeGe20BpsThenNonPositiveExitCount, MfeGe50BpsThenNonPositiveExitCount;
    public long MinLotFeasibleCount, MinLotInfeasibleCount;
    public double SumGrossMidBps, SumExecutableBps, SumNetExecBps, SumSqNetExecBps, SumMfeBps, SumMaeBps, SumGivebackBps;

    public void Add(PassiveAttributionOutcome o)
    {
        Count++;
        if (o.ExitReason == PassiveRealizableAttributionObserver.ExitStop) StopExits++;
        else if (o.ExitReason == PassiveRealizableAttributionObserver.ExitStopGap) StopGapExits++;
        else HorizonExits++;
        SumGrossMidBps += o.GrossMidBps;
        SumExecutableBps += o.ExecutableBps;
        SumNetExecBps += o.NetExecBps;
        SumSqNetExecBps += o.NetExecBps * o.NetExecBps;
        SumMfeBps += o.MfeBps;
        SumMaeBps += o.MaeBps;
        SumGivebackBps += o.MfeBps - o.ExecutableBps;
        if (o.NetExecBps > 0d) PositiveNetCount++;
        if (o.MfeBps > 0d && o.ExecutableBps < 0d) MfePositiveThenNegativeExitCount++;
        var nonPos = o.ExecutableBps <= 0d;
        if (o.MfeBps >= o.StopDistanceBps) { MfeGeStopDistanceCount++; if (nonPos) MfeGeStopDistanceThenNonPositiveExitCount++; }
        if (o.MfeBps >= 20d) { MfeGe20BpsCount++; if (nonPos) MfeGe20BpsThenNonPositiveExitCount++; }
        if (o.MfeBps >= 50d) { MfeGe50BpsCount++; if (nonPos) MfeGe50BpsThenNonPositiveExitCount++; }
        if (string.Equals(o.Candidate.MinLotFeasibility, MinimumLotFeasibility.Feasible, StringComparison.Ordinal)) MinLotFeasibleCount++;
        else MinLotInfeasibleCount++;
    }

    public Dictionary<string, object?> ToPublic() => new()
    {
        ["count"] = Count,
        ["stopExits"] = StopExits,
        ["stopGapExits"] = StopGapExits,
        ["horizonExits"] = HorizonExits,
        ["sumGrossMidBps"] = SumGrossMidBps,
        ["sumExecutableBps"] = SumExecutableBps,
        ["sumNetExecBps"] = SumNetExecBps,
        ["sumSqNetExecBps"] = SumSqNetExecBps,
        ["meanGrossMidBps"] = Count > 0 ? SumGrossMidBps / Count : null,
        ["meanExecutableBps"] = Count > 0 ? SumExecutableBps / Count : null,
        ["meanNetExecBps"] = Count > 0 ? SumNetExecBps / Count : null,
        ["stdNetExecBps"] = Count > 1 ? Math.Sqrt(Math.Max(0d, (SumSqNetExecBps - SumNetExecBps * SumNetExecBps / Count) / (Count - 1))) : null,
        ["meanMfeBps"] = Count > 0 ? SumMfeBps / Count : null,
        ["meanMaeBps"] = Count > 0 ? SumMaeBps / Count : null,
        ["meanGivebackBps"] = Count > 0 ? SumGivebackBps / Count : null,
        ["positiveNetCount"] = PositiveNetCount,
        ["mfePositiveThenNegativeExitCount"] = MfePositiveThenNegativeExitCount,
        ["mfeGeStopDistanceCount"] = MfeGeStopDistanceCount,
        ["mfeGeStopDistanceThenNonPositiveExitCount"] = MfeGeStopDistanceThenNonPositiveExitCount,
        ["mfeGe20BpsCount"] = MfeGe20BpsCount,
        ["mfeGe20BpsThenNonPositiveExitCount"] = MfeGe20BpsThenNonPositiveExitCount,
        ["mfeGe50BpsCount"] = MfeGe50BpsCount,
        ["mfeGe50BpsThenNonPositiveExitCount"] = MfeGe50BpsThenNonPositiveExitCount,
        ["minLotFeasibleCount"] = MinLotFeasibleCount,
        ["minLotInfeasibleCount"] = MinLotInfeasibleCount,
    };
}

public sealed class PassiveRealizableAttributionObserver
{
    public const string ConfigKey = "expS1PassiveRealizableAttribution";
    public const string ExitStop = "CF_STOP";
    public const string ExitStopGap = "CF_STOP_GAP";
    public const string ExitHorizon = "CF_HORIZON";
    public const string ReasonFilled = "EXECUTED_FILLED";
    public const int DefaultMaxPending = 65536;

    private sealed class Pending
    {
        public PassiveAttributionRegistration R;
        public decimal EntryExec, EntryMid, Stop;
        public int BarsHeld;
        public long LastBarOpenMs = long.MinValue;
        public double Mfe, Mae;
        public string Month = "";
    }

    private readonly record struct Staged(string Symbol, int Direction, int Horizon, long DecisionMs, decimal Bid, decimal Ask,
        decimal StopDistance, decimal StopReserve, double CommBps, double SlipBps, double SwapBps, Func<string>? Feasibility, string? Reason);

    private readonly List<Pending> _pending = new();
    private readonly List<Staged> _staged = new();
    private readonly int _maxPending;
    private readonly SortedDictionary<string, PassiveAttributionAggregate> _groups = new(StringComparer.Ordinal);
    private readonly PassiveAttributionAggregate _overall = new();

    public long StagedCount { get; private set; }
    public long Committed { get; private set; }
    public long UnresolvedStaged { get; private set; }
    public long Registered { get; private set; }
    public long RejectedDuplicatePending { get; private set; }
    public long RejectedInvalid { get; private set; }
    public long RejectedCapacity { get; private set; }
    public long IgnoredBarsNotYetClosed { get; private set; }
    public long Matured { get; private set; }
    public long MaxOutcomeExitMs { get; private set; } = long.MinValue;
    public int PendingCount => _pending.Count;

    public PassiveRealizableAttributionObserver(int maxPending = DefaultMaxPending)
    {
        if (maxPending <= 0) throw new ArgumentOutOfRangeException(nameof(maxPending));
        _maxPending = maxPending;
    }

    public static string DecisionMonth(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Stages a candidate seen at a decision point; its FINAL reason is attached later (fill outcome included).</summary>
    public void Stage(string symbol, int direction, int horizonBars, long decisionTimeMs, decimal bid, decimal ask,
        decimal stopDistance, decimal stopReserve, double commBps, double slipBps, double swapBps, Func<string>? feasibility)
    {
        _staged.Add(new Staged(symbol, direction, horizonBars, decisionTimeMs, bid, ask, stopDistance, stopReserve, commBps, slipBps, swapBps, feasibility, null));
        StagedCount++;
    }

    /// <summary>Attaches the final decision reason to the first staged candidate of this key that has none yet.</summary>
    public void Resolve(long decisionTimeMs, string symbol, int horizon, int direction, string reason)
    {
        for (var i = 0; i < _staged.Count; i++)
        {
            var s = _staged[i];
            if (s.Reason is null && s.DecisionMs == decisionTimeMs && s.Horizon == horizon && s.Direction == direction &&
                string.Equals(s.Symbol, symbol, StringComparison.Ordinal))
            {
                _staged[i] = s with { Reason = string.IsNullOrWhiteSpace(reason) ? "UNKNOWN_REASON" : reason };
                return;
            }
        }
    }

    /// <summary>Registers every staged candidate (unresolved ones are counted, never silently dropped) and clears the stage.</summary>
    public void CommitStaged()
    {
        foreach (var s in _staged)
        {
            var reason = s.Reason;
            if (reason is null) { UnresolvedStaged++; reason = "UNRESOLVED_FINAL_REASON"; }
            var feas = "NOT_EVALUATED";
            if (s.Feasibility is not null)
            {
                try { feas = s.Feasibility(); } catch (Exception) { feas = "NOT_EVALUATED"; }
            }
            TryRegister(new PassiveAttributionRegistration(s.Symbol, s.Direction, s.Horizon, s.DecisionMs, s.Bid, s.Ask,
                s.StopDistance, s.StopReserve, reason, feas, s.CommBps, s.SlipBps, s.SwapBps));
            Committed++;
        }
        _staged.Clear();
    }

    public bool TryRegister(PassiveAttributionRegistration r)
    {
        if (string.IsNullOrWhiteSpace(r.Symbol) || r.Direction is not (1 or -1) || r.HorizonBars <= 0 ||
            r.EntryBid <= 0m || r.EntryAsk < r.EntryBid || r.StopDistancePrice <= 0m || r.StopReservePrice < 0m ||
            string.IsNullOrWhiteSpace(r.FinalReason) ||
            !double.IsFinite(r.CommissionRoundTripBps) || !double.IsFinite(r.SlippageRoundTripBps) || !double.IsFinite(r.SwapCostBps))
        { RejectedInvalid++; return false; }
        foreach (var p in _pending)
            if (p.R.Direction == r.Direction && p.R.HorizonBars == r.HorizonBars && string.Equals(p.R.Symbol, r.Symbol, StringComparison.Ordinal))
            { RejectedDuplicatePending++; return false; }
        if (_pending.Count >= _maxPending) { RejectedCapacity++; return false; }
        var entryExec = r.Direction > 0 ? r.EntryAsk : r.EntryBid;
        var stop = r.Direction > 0 ? entryExec - r.StopDistancePrice : entryExec + r.StopDistancePrice;
        if (stop <= 0m) { RejectedInvalid++; return false; }
        _pending.Add(new Pending { R = r, EntryExec = entryExec, EntryMid = (r.EntryBid + r.EntryAsk) / 2m, Stop = stop,
            Month = DecisionMonth(r.DecisionTimeUtcMs) });
        Registered++;
        return true;
    }

    private static double Bps(decimal x, decimal m0) => (double)(x / m0 * 10_000m);

    public IReadOnlyList<PassiveAttributionOutcome> OnBarsClosed(long closeTimeUtcMs, IEnumerable<RealizableBidAskBar> bars)
    {
        ArgumentNullException.ThrowIfNull(bars);
        var outcomes = new List<PassiveAttributionOutcome>();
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
            var fav = dir > 0 ? Math.Max(0d, Bps(b.BidH - p.EntryExec, p.EntryMid)) : Math.Max(0d, Bps(p.EntryExec - b.AskL, p.EntryMid));
            var adv = dir > 0 ? Math.Max(0d, Bps(p.EntryExec - b.BidL, p.EntryMid)) : Math.Max(0d, Bps(b.AskH - p.EntryExec, p.EntryMid));
            string? reason = null;
            decimal exit = 0m;
            if (dir > 0 ? b.BidL <= p.Stop : b.AskH >= p.Stop)
            {
                var gap = dir > 0 ? b.BidO <= p.Stop : b.AskO >= p.Stop;
                if (dir > 0) exit = gap ? Math.Min(b.BidO, p.Stop - p.R.StopReservePrice) : p.Stop - p.R.StopReservePrice;
                else exit = gap ? Math.Max(b.AskO, p.Stop + p.R.StopReservePrice) : p.Stop + p.R.StopReservePrice;
                if (exit <= 0m) exit = dir > 0 ? b.BidL : b.AskH;
                reason = gap ? ExitStopGap : ExitStop;
                p.Mae = Math.Max(p.Mae, adv); // stop bar: adverse included, favorable EXCLUDED (intrabar order unknown)
            }
            else
            {
                p.Mfe = Math.Max(p.Mfe, fav);
                p.Mae = Math.Max(p.Mae, adv);
                p.BarsHeld++;
                if (p.BarsHeld >= p.R.HorizonBars) { exit = dir > 0 ? b.BidC : b.AskC; reason = ExitHorizon; }
            }
            if (reason is null) continue;
            var spread = reason == ExitHorizon ? b.AskC - b.BidC : Math.Max(b.AskO - b.BidO, b.AskC - b.BidC);
            var exitMid = dir > 0 ? exit + spread / 2m : exit - spread / 2m;
            var gross = (double)(dir * (exitMid - p.EntryMid) / p.EntryMid * 10_000m);
            var exec = (double)(dir * (exit - p.EntryExec) / p.EntryMid * 10_000m);
            var net = exec - p.R.CommissionRoundTripBps - p.R.SlippageRoundTripBps - p.R.SwapCostBps;
            var o = new PassiveAttributionOutcome(p.R, b.CloseUtcMs, reason, gross, exec, net, p.Mfe, p.Mae,
                Bps(p.R.StopDistancePrice, p.EntryMid));
            outcomes.Add(o);
            Matured++;
            if (b.CloseUtcMs > MaxOutcomeExitMs) MaxOutcomeExitMs = b.CloseUtcMs;
            _overall.Add(o);
            var key = string.Join("|", p.R.Symbol, p.R.HorizonBars.ToString(System.Globalization.CultureInfo.InvariantCulture), p.Month, p.R.FinalReason);
            if (!_groups.TryGetValue(key, out var g)) _groups[key] = g = new PassiveAttributionAggregate();
            g.Add(o);
            _pending.RemoveAt(i);
            i--;
        }
        return outcomes;
    }

    private static PassiveAttributionAggregate Merge(IEnumerable<PassiveAttributionAggregate> src)
    {
        var m = new PassiveAttributionAggregate();
        foreach (var s in src)
        {
            m.Count += s.Count; m.StopExits += s.StopExits; m.StopGapExits += s.StopGapExits; m.HorizonExits += s.HorizonExits;
            m.PositiveNetCount += s.PositiveNetCount; m.MfePositiveThenNegativeExitCount += s.MfePositiveThenNegativeExitCount;
            m.MfeGeStopDistanceCount += s.MfeGeStopDistanceCount; m.MfeGe20BpsCount += s.MfeGe20BpsCount; m.MfeGe50BpsCount += s.MfeGe50BpsCount;
            m.MfeGeStopDistanceThenNonPositiveExitCount += s.MfeGeStopDistanceThenNonPositiveExitCount;
            m.MfeGe20BpsThenNonPositiveExitCount += s.MfeGe20BpsThenNonPositiveExitCount;
            m.MfeGe50BpsThenNonPositiveExitCount += s.MfeGe50BpsThenNonPositiveExitCount;
            m.MinLotFeasibleCount += s.MinLotFeasibleCount; m.MinLotInfeasibleCount += s.MinLotInfeasibleCount;
            m.SumGrossMidBps += s.SumGrossMidBps; m.SumExecutableBps += s.SumExecutableBps; m.SumNetExecBps += s.SumNetExecBps;
            m.SumSqNetExecBps += s.SumSqNetExecBps; m.SumMfeBps += s.SumMfeBps; m.SumMaeBps += s.SumMaeBps; m.SumGivebackBps += s.SumGivebackBps;
        }
        return m;
    }

    /// <summary>Public aggregates only: no per-candidate rows, timestamps or prices.</summary>
    public Dictionary<string, object?> PublicAggregates()
    {
        var cells = new List<Dictionary<string, object?>>();
        var bySymH = new SortedDictionary<string, List<PassiveAttributionAggregate>>(StringComparer.Ordinal);
        var bySymHM = new SortedDictionary<string, List<PassiveAttributionAggregate>>(StringComparer.Ordinal);
        var byReason = new SortedDictionary<string, List<PassiveAttributionAggregate>>(StringComparer.Ordinal);
        foreach (var kv in _groups)
        {
            var parts = kv.Key.Split('|');
            var row = kv.Value.ToPublic();
            row["symbol"] = parts[0]; row["horizon"] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            row["month"] = parts[2]; row["finalReason"] = parts[3];
            cells.Add(row);
            void Put(SortedDictionary<string, List<PassiveAttributionAggregate>> d, string k)
            { if (!d.TryGetValue(k, out var l)) d[k] = l = new List<PassiveAttributionAggregate>(); l.Add(kv.Value); }
            Put(bySymH, parts[0] + "|" + parts[1]);
            Put(bySymHM, parts[0] + "|" + parts[1] + "|" + parts[2]);
            Put(byReason, parts[3]);
        }
        List<Dictionary<string, object?>> Roll(SortedDictionary<string, List<PassiveAttributionAggregate>> d, string[] names)
        {
            var list = new List<Dictionary<string, object?>>();
            foreach (var kv in d)
            {
                var row = Merge(kv.Value).ToPublic();
                var parts = kv.Key.Split('|');
                for (var j = 0; j < names.Length; j++)
                    row[names[j]] = names[j] == "horizon" ? int.Parse(parts[j], System.Globalization.CultureInfo.InvariantCulture) : parts[j];
                list.Add(row);
            }
            return list;
        }
        return new Dictionary<string, object?>
        {
            ["overall"] = _overall.ToPublic(),
            ["bySymbolHorizon"] = Roll(bySymH, new[] { "symbol", "horizon" }),
            ["bySymbolHorizonMonth"] = Roll(bySymHM, new[] { "symbol", "horizon", "month" }),
            ["byFinalReason"] = Roll(byReason, new[] { "finalReason" }),
            ["cells"] = cells,
        };
    }
}
