// MXM EXP-AB (2026-12-25) — Track A (Pista A): causal asymmetric exit / MFE capture.
// SCOPE: DEV_WAVE2EVAL_ONLY (internal audit IA-1287-M1/M2/M3 closure). This pure policy is wired ONLY into the Dev evaluator
// research/wave2eval (opt-in, default OFF). It is NOT wired into Mxm.Replay or Mxm.Cloud and NO Core=Replay=Cloud parity is
// claimed. A port to Replay/Cloud (with its own parity proof) is a later, separate change, made exclusively for a mechanism
// that passes the preregistered Dev economic gates.
//
// Contract (preregistered, fixed before any Dev measurement; any change is a NEW hypothesis):
//  * Pure, stateless, deterministic: ZERO I/O, ZERO clocks, ZERO randomness. The whole per-position state is a fold of
//    closed-bar executable closes from entry (Reconstruct): the fold equals the live incremental state (Dev evaluator only).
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

/// <summary>
/// EXP-AB+C1 V1/V2 preregistered ablation of rule 4 (PISTAA_NO_PROGRESS_TIME_STOP) only (team/quant-51799411516-combined-postmortem.md
/// sha256 2bda271f...cc30, section 3.1). Standard = the frozen behaviour; Disabled = V1 (rule 4 never closes); AdverseOnly = V2
/// (rule 4 closes only when the current executable close is adverse to the entry: dir*(close - entry) &lt; 0, threshold = the sign).
/// Rules 1, 2, 3 and 5 (break-even + costs, chandelier, strict monotonicity, partial) are identical in every mode.
/// </summary>
public enum CausalAsymmetricTimeStopMode
{
    Standard = 0,
    Disabled = 1,
    AdverseOnly = 2,
}

public static class CausalAsymmetricExitPolicy
{
    /// <summary>Declared scope of this PR: Dev evaluator (Wave2Eval) only; no Replay/Cloud wiring and no parity claim.</summary>
    public const string Scope = "DEV_WAVE2EVAL_ONLY";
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

    /// <summary>Rule-4 gate by mode. Standard: always (frozen). Disabled (V1): never. AdverseOnly (V2): only if dir*(close-entry) &lt; 0.</summary>
    public static bool Rule4Applies(CausalAsymmetricTimeStopMode mode, int dir, decimal executableClose, decimal entryPrice) => mode switch
    {
        CausalAsymmetricTimeStopMode.Standard => true,
        CausalAsymmetricTimeStopMode.Disabled => false,
        CausalAsymmetricTimeStopMode.AdverseOnly => dir * (executableClose - entryPrice) < 0m,
        _ => false,
    };

    /// <summary>True when the frozen rule-4 predicate holds (independent of the mode): used by the passive V1/V2 telemetry only.</summary>
    public static bool Rule4Predicate(CausalAsymmetricExitConfig config, in CausalAsymmetricExitState stateBefore, in CausalAsymmetricExitBar bar,
        bool armedAfter)
    {
        if (!CausalAsymmetricExitConfig.IsValid(config) || !ValidState(stateBefore) || !ValidBar(bar)) return false;
        var best = stateBefore.Direction > 0 ? Math.Max(stateBefore.BestClose, bar.ExecutableClose) : Math.Min(stateBefore.BestClose, bar.ExecutableClose);
        var progress = stateBefore.Direction * (best - stateBefore.EntryPrice);
        return !armedAfter && bar.BarsHeld >= config.TimeStopHorizonFraction * bar.HorizonBars &&
               progress < config.TimeStopMinProgressD0Multiple * stateBefore.InitialStopDistance;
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
    public static CausalAsymmetricExitDecision Step(CausalAsymmetricExitConfig config, CausalAsymmetricExitState state, CausalAsymmetricExitBar bar) =>
        Step(config, state, bar, CausalAsymmetricTimeStopMode.Standard);

    /// <summary>Same causal step with the preregistered rule-4 ablation mode. Standard is exactly the frozen behaviour.</summary>
    public static CausalAsymmetricExitDecision Step(CausalAsymmetricExitConfig config, CausalAsymmetricExitState state, CausalAsymmetricExitBar bar,
        CausalAsymmetricTimeStopMode timeStopMode)
    {
        if (timeStopMode is not (CausalAsymmetricTimeStopMode.Standard or CausalAsymmetricTimeStopMode.Disabled or CausalAsymmetricTimeStopMode.AdverseOnly))
            return new CausalAsymmetricExitDecision(state, state.CurrentStop, false, false, false, ActivePositionAction.Hold, 0m, ReasonInputInvalid, false);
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
                 progress < config.TimeStopMinProgressD0Multiple * d0 &&
                 Rule4Applies(timeStopMode, dir, close, state.EntryPrice))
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
    /// Fold reconstruction: folds Step over the closed decision bars since entry (in order). Identical to the live
    /// incremental state by construction (Dev evaluator; no broker-side / Cloud restart claim in this PR). A partial is marked taken when the fold decided it (the caller's volume history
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
    /// Anti-relaxation guard used by the caller before writing a new stop over the stop currently in force: true only when
    /// the proposed stop is STRICTLY tighter in the profit-locking direction (long: higher, short: lower). Any equal or looser
    /// proposal must be refused (fail-closed).
    /// </summary>
    public static bool IsStrictlyTighter(int direction, decimal proposedStop, decimal stopInForce) =>
        direction is 1 or -1 && Tighter(direction, proposedStop, stopInForce);
}
