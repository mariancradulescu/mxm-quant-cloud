// MXM EXP-AB (2026-12-25) — Track A (Pista A): causal asymmetric exit / MFE capture.
// Shared pure policy for Wave2Eval, Mxm.Replay (CleanSlateReplayRunner) and Mxm.Cloud (CleanSlateCloudStatelessAdapter).
//
// Contract (preregistered, fixed before any Dev measurement; any change is a NEW hypothesis):
//  * Pure, stateless, deterministic: ZERO I/O, ZERO clocks, ZERO randomness. The whole per-position state is a fold of
//    closed-bar executable closes from entry (Reconstruct), so live == restart by construction.
//  * Evaluated ONLY at the close of a decision bar (H1). The stop returned is the stop IN FORCE FROM THE NEXT BAR (t+1).
//    Inside a bar the caller checks the stop that was in force BEFORE this close (adverse first, favourable update after).
//  * Rules (D0 = initial stop distance at entry, price units; C = cost-cover distance, price units):
//     1. Break-even + costs: once the best executable close since entry is >= entry + 1.0*D0 (long; symmetric short),
//        the stop moves to entry + C.
//     2. Chandelier on CLOSE: after (1), stop = max(stop, bestClose - 1.0*D0) (long; min/+ for short).
//     3. The stop is strictly monotonic in the profit-locking direction: it is NEVER relaxed. A target that is already
//        crossed by the current executable close is not applied on this bar (never an instant exit at an unknown price).
//     4. Time stop / no progress: when BarsHeld >= 0.5*Horizon and the best favourable close progress < 0.5*D0 -> CLOSE
//        (executed by the caller at the next executable open, same PendingClose path as HOLD/REDUCE/CLOSE).
//     5. Partial: 50% reduce at the bar that arms (1), only when volume >= 2*minLot so that BOTH the reduced part and the
//        remainder are >= minLot after volume-step flooring. At min lot only the stop ratchet applies.
//  * The initial stop, FloorGuard, WCL/margin/factor caps and DD < 30% are untouched: this policy only REDUCES risk.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>Preregistered Track A parameters (EXP-AB). Defaults are the frozen values; no tuning on Dev results.</summary>
public sealed record CausalAsymmetricExitConfig
{
    public decimal BreakEvenTriggerD0Multiple { get; init; } = 1.0m;
    public decimal ChandelierD0Multiple { get; init; } = 1.0m;
    public decimal TimeStopHorizonFraction { get; init; } = 0.5m;
    public decimal TimeStopMinProgressD0Multiple { get; init; } = 0.5m;
    public decimal PartialReduceFraction { get; init; } = 0.5m;

    public static CausalAsymmetricExitConfig Preregistered { get; } = new();

    public static bool IsValid(CausalAsymmetricExitConfig? c) =>
        c is not null &&
        c.BreakEvenTriggerD0Multiple > 0m && c.ChandelierD0Multiple > 0m &&
        c.TimeStopHorizonFraction > 0m && c.TimeStopHorizonFraction <= 1m &&
        c.TimeStopMinProgressD0Multiple >= 0m &&
        c.PartialReduceFraction > 0m && c.PartialReduceFraction < 1m;
}

/// <summary>Complete per-position Track A state (reconstructible from entry facts + closed-bar closes).</summary>
public readonly record struct CausalAsymmetricExitState(
    int Direction,
    decimal EntryPrice,
    decimal InitialStopDistance,
    decimal InitialStopPrice,
    decimal CurrentStop,
    decimal BestClose,
    bool BreakEvenArmed,
    bool PartialTaken,
    int ClosesObserved);

/// <summary>One closed decision bar for an open position (all prices in the instrument quote).</summary>
public readonly record struct CausalAsymmetricExitBar(
    decimal ExecutableClose,
    int BarsHeld,
    int HorizonBars,
    decimal CostCoverPrice,
    decimal VolumeUnits,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits);

public sealed record CausalAsymmetricExitDecision(
    CausalAsymmetricExitState NextState,
    decimal StopForNextBar,
    bool StopTightened,
    bool BreakEvenArmedNow,
    bool StopTargetDeferredCrossed,
    ActivePositionAction Action,
    decimal CloseVolume,
    string ReasonCode,
    bool InputValid);

public enum CausalAsymmetricExitRecovery
{
    Recovered,
    Ambiguous,
    Inconsistent,
    InvalidInput,
}

public static class CausalAsymmetricExitPolicy
{
    public const string ReasonHold = "PISTAA_HOLD";
    public const string ReasonTimeStop = "PISTAA_NO_PROGRESS_TIME_STOP";
    public const string ReasonPartialAtBreakEven = "PISTAA_PARTIAL_AT_BREAKEVEN";
    public const string ReasonInputInvalid = "PISTAA_INPUT_INVALID_FAIL_CLOSED";
    public const string ReasonStateUnrecoverable = "PISTAA_STATE_UNRECOVERABLE_HOLD_BROKER_STOP";

    /// <summary>Entry state: stop0 = entry - dir*D0, bestClose = entry. Throws on invalid input (fail-closed).</summary>
    public static CausalAsymmetricExitState Initial(int direction, decimal entryPrice, decimal initialStopDistance)
    {
        if (direction is not (1 or -1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (entryPrice <= 0m) throw new ArgumentOutOfRangeException(nameof(entryPrice));
        if (initialStopDistance <= 0m || initialStopDistance >= entryPrice) throw new ArgumentOutOfRangeException(nameof(initialStopDistance));
        var stop0 = entryPrice - direction * initialStopDistance;
        return new CausalAsymmetricExitState(direction, entryPrice, initialStopDistance, stop0, stop0, entryPrice, false, false, 0);
    }

    private static bool Tighter(int dir, decimal candidate, decimal current) => dir > 0 ? candidate > current : candidate < current;

    private static bool ValidState(in CausalAsymmetricExitState s) =>
        s.Direction is 1 or -1 && s.EntryPrice > 0m && s.InitialStopDistance > 0m && s.BestClose > 0m;

    private static bool ValidBar(in CausalAsymmetricExitBar b) =>
        b.ExecutableClose > 0m && b.BarsHeld >= 0 && b.HorizonBars > 0 && b.CostCoverPrice >= 0m &&
        b.VolumeUnits > 0m && b.MinVolumeUnits > 0m && b.VolumeStepUnits > 0m;

    /// <summary>
    /// One causal step at the close of a decision bar. Precondition: the caller already applied the stop in force for this
    /// bar intrabar (adverse first); the position is still open. The returned StopForNextBar applies from bar t+1 only.
    /// </summary>
    public static CausalAsymmetricExitDecision Step(CausalAsymmetricExitConfig config, CausalAsymmetricExitState state, CausalAsymmetricExitBar bar)
    {
        if (!CausalAsymmetricExitConfig.IsValid(config) || !ValidState(state) || !ValidBar(bar))
            return new CausalAsymmetricExitDecision(state, state.CurrentStop, false, false, false, ActivePositionAction.Hold, 0m, ReasonInputInvalid, false);
        var dir = state.Direction;
        var d0 = state.InitialStopDistance;
        var close = bar.ExecutableClose;
        var best = dir > 0 ? Math.Max(state.BestClose, close) : Math.Min(state.BestClose, close);
        var progress = dir * (best - state.EntryPrice);
        var armed = state.BreakEvenArmed;
        var armedNow = false;
        if (!armed && progress >= config.BreakEvenTriggerD0Multiple * d0) { armed = true; armedNow = true; }

        var newStop = state.CurrentStop;
        var deferred = false;
        if (armed)
        {
            var be = state.EntryPrice + dir * bar.CostCoverPrice;
            var ch = best - dir * config.ChandelierD0Multiple * d0;
            var target = dir > 0 ? Math.Max(be, ch) : Math.Min(be, ch);
            if (Tighter(dir, target, newStop))
            {
                // never place a stop that the current executable close already crossed (would be an instant exit at an unknown price)
                if (dir * (close - target) > 0m) newStop = target;
                else deferred = true;
            }
        }
        var tightened = newStop != state.CurrentStop;

        var action = ActivePositionAction.Hold;
        var closeVol = 0m;
        var reason = ReasonHold;
        var partialTaken = state.PartialTaken;
        if (armedNow && !state.PartialTaken && bar.VolumeUnits >= 2m * bar.MinVolumeUnits)
        {
            var raw = bar.VolumeUnits * config.PartialReduceFraction;
            var stepped = Math.Floor(raw / bar.VolumeStepUnits) * bar.VolumeStepUnits;
            if (stepped >= bar.MinVolumeUnits && bar.VolumeUnits - stepped >= bar.MinVolumeUnits)
            {
                action = ActivePositionAction.Reduce;
                closeVol = stepped;
                reason = ReasonPartialAtBreakEven;
                partialTaken = true;
            }
        }
        else if (!armed && bar.BarsHeld >= config.TimeStopHorizonFraction * bar.HorizonBars &&
                 progress < config.TimeStopMinProgressD0Multiple * d0)
        {
            action = ActivePositionAction.Close;
            closeVol = bar.VolumeUnits;
            reason = ReasonTimeStop;
        }

        var next = state with
        {
            CurrentStop = newStop,
            BestClose = best,
            BreakEvenArmed = armed,
            PartialTaken = partialTaken,
            ClosesObserved = state.ClosesObserved + 1,
        };
        return new CausalAsymmetricExitDecision(next, newStop, tightened, armedNow, deferred, action, closeVol, reason, true);
    }

    /// <summary>
    /// Restart-safe reconstruction: folds Step over the closed decision bars since entry (in order). Identical to the live
    /// incremental state by construction. A partial is marked taken when the fold decided it (the caller's volume history
    /// supplies VolumeUnits per bar).
    /// </summary>
    public static CausalAsymmetricExitState Reconstruct(CausalAsymmetricExitConfig config, int direction, decimal entryPrice,
        decimal initialStopDistance, IReadOnlyList<CausalAsymmetricExitBar> barsSinceEntry)
    {
        if (barsSinceEntry is null) throw new ArgumentNullException(nameof(barsSinceEntry));
        var s = Initial(direction, entryPrice, initialStopDistance);
        for (var i = 0; i < barsSinceEntry.Count; i++)
        {
            var d = Step(config, s, barsSinceEntry[i]);
            if (!d.InputValid) throw new ArgumentException("Invalid bar in reconstruction (fail-closed).", nameof(barsSinceEntry));
            s = d.NextState;
        }
        return s;
    }

    /// <summary>
    /// Stateless broker-side recovery (Cloud restart): finds the UNIQUE D0 whose fold over the closed bars since entry
    /// reproduces the broker-held stop exactly. Before break-even arming the broker stop is the untouched initial stop, so
    /// D0 = |entry - stop| (exact). After arming with a binding Chandelier, D0 = dir*(bestClose_k - stop) for some prefix
    /// best close. When the break-even level binds, several D0 reproduce the stop: Ambiguous -> the caller must HOLD the broker
    /// stop (never relax, never guess). Any non-reproducible stop is Inconsistent (fail-closed HOLD).
    /// </summary>
    public static CausalAsymmetricExitRecovery TryRecoverInitialStopDistance(CausalAsymmetricExitConfig config, int direction,
        decimal entryPrice, decimal brokerStop, IReadOnlyList<CausalAsymmetricExitBar> barsSinceEntry, out decimal initialStopDistance,
        out CausalAsymmetricExitState state)
    {
        initialStopDistance = 0m;
        state = default;
        if (!CausalAsymmetricExitConfig.IsValid(config) || direction is not (1 or -1) || entryPrice <= 0m || brokerStop <= 0m || barsSinceEntry is null)
            return CausalAsymmetricExitRecovery.InvalidInput;
        for (var i = 0; i < barsSinceEntry.Count; i++)
            if (!ValidBar(barsSinceEntry[i])) return CausalAsymmetricExitRecovery.InvalidInput;
        var candidates = new SortedSet<decimal>();
        if (direction * (entryPrice - brokerStop) > 0m) candidates.Add(Math.Abs(entryPrice - brokerStop));
        var best = entryPrice;
        for (var i = 0; i < barsSinceEntry.Count; i++)
        {
            var c = barsSinceEntry[i].ExecutableClose;
            best = direction > 0 ? Math.Max(best, c) : Math.Min(best, c);
            var d = direction * (best - brokerStop) / config.ChandelierD0Multiple;
            if (d > 0m && d < entryPrice) candidates.Add(d);
        }
        var verified = new List<(decimal D0, CausalAsymmetricExitState State)>();
        foreach (var d0 in candidates)
        {
            CausalAsymmetricExitState s;
            try { s = Reconstruct(config, direction, entryPrice, d0, barsSinceEntry); }
            catch (ArgumentException) { continue; }
            if (s.CurrentStop == brokerStop) verified.Add((d0, s));
        }
        if (verified.Count == 0) return CausalAsymmetricExitRecovery.Inconsistent;
        if (verified.Count > 1) return CausalAsymmetricExitRecovery.Ambiguous;
        // A binding break-even level makes the broker stop locally independent of D0 (a whole interval of D0 reproduces it),
        // so a single discrete candidate is NOT proof of the true D0: perturb D0 on both sides; if the stop is unchanged the
        // state is Ambiguous (fail-closed HOLD of the broker stop). Pre-arm (stop = entry - dir*D0) and a binding Chandelier
        // (stop = bestClose - dir*k*D0) both move with D0, so they stay Recovered.
        var eps = verified[0].D0 * 0.000000001m;
        foreach (var dp in new[] { verified[0].D0 - eps, verified[0].D0 + eps })
        {
            if (dp <= 0m || dp >= entryPrice) continue;
            CausalAsymmetricExitState sp;
            try { sp = Reconstruct(config, direction, entryPrice, dp, barsSinceEntry); }
            catch (ArgumentException) { continue; }
            if (sp.CurrentStop == brokerStop) return CausalAsymmetricExitRecovery.Ambiguous;
        }
        initialStopDistance = verified[0].D0;
        state = verified[0].State;
        return CausalAsymmetricExitRecovery.Recovered;
    }
}
