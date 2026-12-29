using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// R1 Dev remediation (OPT-IN, default OFF): complete-cycle calibration feed (see Mxm.Core CompleteCycleCalibrationFeed).
/// Config: "remediationCompleteCycleCalibrationFeed": true. When absent or false every method is an exact identity and no
/// telemetry key is emitted, so native_summary.json / decisionDigestSha256 / cycles.csv stay byte-identical to main.
/// Partial-leg bookkeeping (RecordPartial) only writes two Position fields that nothing else reads.
/// Decision-changing when enabled, by design. Economic status UNDEMONSTRATED.
/// </summary>
internal sealed class RemediationR1Flags
{
    internal bool Enabled { get; }
    internal long ClosesObserved;
    internal long ClosesWithPartials;
    internal long InvalidObservations;
    internal double SumGrossDeltaBps; // complete-cycle minus residual-only gross bps (closes with partials)
    internal bool LastApplyInvalid;   // set by Apply; consumed by Wave 1B ObservationVetoed (F4 fail-closed); unused by R1 alone
    internal double LastAppliedGrossBps; // gross bps returned by the last enabled Apply; read only by Wave 1B wiring telemetry (F6)

    private RemediationR1Flags(bool enabled) => Enabled = enabled;

    internal static RemediationR1Flags Parse(JsonElement cfg)
    {
        var on = false;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(CompleteCycleCalibrationFeed.ConfigKey, out var v))
        {
            if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_REMEDIATION_R1_FLAG_INVALID");
            on = v.GetBoolean();
        }
        on = on || Wave1BCalibratorFlags.IsRequested(cfg); // Wave 1B (RC-1) requires the complete-cycle feed (requirement 4)
        return new RemediationR1Flags(on);
    }

    /// <summary>Passive bookkeeping, called by ReducePartial BEFORE the units are reduced.</summary>
    internal static void RecordPartial(Position p, decimal partialGrossMidEur)
    {
        if (p.InitialUnits <= 0m) p.InitialUnits = p.Units;
        p.PartialGrossMidEur += partialGrossMidEur;
    }

    /// <summary>Identity when disabled. When enabled returns the complete-cycle observation (residual + partial legs).</summary>
    internal (double GrossBps, double NetBps, double CostBps) Apply(Position p, decimal residualGrossMidEur, decimal residualNetEur,
        decimal eurPerUnitPerPrice, double legacyGrossBps, double legacyNetBps, double legacyCostBps)
    {
        if (!Enabled) return (legacyGrossBps, legacyNetBps, legacyCostBps);
        ClosesObserved++;
        LastApplyInvalid = false;
        var o = CompleteCycleCalibrationFeed.CompleteCycle(residualGrossMidEur, residualNetEur, p.Units,
            p.PartialGrossMidEur, p.RealizedSoFarEur, p.InitialUnits, p.EntryMid, eurPerUnitPerPrice);
        if (!o.Valid) { InvalidObservations++; LastApplyInvalid = true; LastAppliedGrossBps = legacyGrossBps; return (legacyGrossBps, legacyNetBps, legacyCostBps); }
        if (o.IncludesPartials) { ClosesWithPartials++; SumGrossDeltaBps += o.GrossBps - legacyGrossBps; }
        LastAppliedGrossBps = o.GrossBps;
        return (o.GrossBps, o.NetBps, o.CostBps);
    }

    internal Dictionary<string, object?> Telemetry() => new()
    {
        ["schema"] = "mxm.remediation.r1.complete-cycle-calibration-feed.v1",
        ["decisionChanging"] = true,
        ["riskLimitsChanged"] = false,
        ["economicVerdict"] = "UNDEMONSTRATED",
        ["enabled"] = Enabled,
        ["closesObserved"] = ClosesObserved,
        ["closesWithPartials"] = ClosesWithPartials,
        ["invalidObservationsKeptLegacy"] = InvalidObservations,
        ["meanGrossDeltaBpsOnPartialCycles"] = ClosesWithPartials > 0 ? SumGrossDeltaBps / ClosesWithPartials : null,
    };
}
