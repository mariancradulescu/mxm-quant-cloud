// MXM R1 remediation (2026-12-24, OWNER change order TEAM_DIRECTION_2026-12-24_2039): complete-cycle calibration feed.
//
// Defect (confirmed in research/wave2eval/Program.cs at main eb0e2368): when a position that was partially REDUCED is
// finally closed, the edge calibrator and the unit-economics adapter observe ONLY the residual leg
// (residual gross / residual notional). The realized gross and NET of every earlier partial REDUCE leg are never
// observed. The calibration target therefore differs from the economics of the cycle the policy actually executed:
// favorable partial reductions are dropped and the residual (stop / horizon) leg is over-weighted, which biases the
// calibrated gross edge downward and can freeze buckets at zero (REJECT_NO_NET_EDGE) with no new observation to recover.
//
// Remedy (OPT-IN, default OFF): observe the COMPLETE cycle once, at the final close:
//   grossBps = (sum partial grossMid + residual grossMid) / (initial units * entry mid * EUR per price unit) * 1e4
//   netBps   = (sum partial NET      + residual NET     ) / same notional * 1e4
//   costBps  = max(0, grossBps - netBps)
// With no partial reduction the observation is bit-identical to the legacy residual observation.
// No risk limit, hurdle, prior, decay, threshold or sizing rule is changed. Pure, deterministic, no I/O, no clock.
// Economic effect: UNDEMONSTRATED (synthetic checks only; Mxm.Core remains the only economic authority).
#nullable enable
using System;

namespace Mxm.Core.CleanSlate;

/// <summary>One calibration observation in bps of the entry notional (the calibrator/adapter scale).</summary>
public readonly record struct CycleCalibrationObservation(double GrossBps, double NetBps, double CostBps, bool Valid, bool IncludesPartials);

public static class CompleteCycleCalibrationFeed
{
    /// <summary>Config key of the opt-in Dev remediation arm in Wave2Eval.</summary>
    public const string ConfigKey = "remediationCompleteCycleCalibrationFeed";

    /// <summary>Legacy observation: residual leg only (what main eb0e2368 feeds).</summary>
    public static CycleCalibrationObservation Residual(decimal residualGrossMidEur, decimal residualNetEur, decimal residualUnits,
        decimal entryMid, decimal eurPerUnitPerPrice) =>
        Build(residualGrossMidEur, residualNetEur, residualUnits * entryMid * eurPerUnitPerPrice, includesPartials: false);

    /// <summary>
    /// Complete-cycle observation. initialUnits must be the units at entry (>= residualUnits). When no partial leg
    /// exists (partial sums zero and initialUnits == residualUnits) the result equals <see cref="Residual"/> exactly.
    /// Invalid inputs return Valid=false (caller keeps fail-closed behaviour: no observation).
    /// </summary>
    public static CycleCalibrationObservation CompleteCycle(decimal residualGrossMidEur, decimal residualNetEur, decimal residualUnits,
        decimal partialGrossMidEur, decimal partialNetEur, decimal initialUnits, decimal entryMid, decimal eurPerUnitPerPrice)
    {
        if (residualUnits <= 0m || entryMid <= 0m || eurPerUnitPerPrice <= 0m) return default;
        var units = initialUnits > 0m ? initialUnits : residualUnits;
        if (units < residualUnits) return default; // units can only shrink through REDUCE
        var hasPartials = units > residualUnits || partialGrossMidEur != 0m || partialNetEur != 0m;
        if (!hasPartials) return Residual(residualGrossMidEur, residualNetEur, residualUnits, entryMid, eurPerUnitPerPrice);
        decimal gross, net, notional;
        try
        {
            gross = checked(residualGrossMidEur + partialGrossMidEur);
            net = checked(residualNetEur + partialNetEur);
            notional = checked(units * entryMid * eurPerUnitPerPrice);
        }
        catch (OverflowException) { return default; }
        return Build(gross, net, notional, includesPartials: true);
    }

    private static CycleCalibrationObservation Build(decimal gross, decimal net, decimal notional, bool includesPartials)
    {
        if (notional <= 0m) return default;
        var grossBps = (double)(gross / notional * 10_000m);
        var netBps = (double)(net / notional * 10_000m);
        if (!double.IsFinite(grossBps) || !double.IsFinite(netBps)) return default;
        return new CycleCalibrationObservation(grossBps, netBps, Math.Max(0d, grossBps - netBps), true, includesPartials);
    }
}
