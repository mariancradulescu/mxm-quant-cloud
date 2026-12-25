using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-C1 Causal Constraint Cleanup (OPT-IN, default OFF; DIRECTOR ask-bvubmb). Config: "expC1CausalConstraintCleanup": true.
/// When absent or false every method is an exact identity (no state is touched, no telemetry key is emitted), so
/// native_summary.json / decisionDigestSha256 / cycles.csv stay byte-identical to main. When true, Wave2Eval runs the SAME Core
/// path as Replay and Cloud (ExpC1CausalConstraintCleanup): real-stop per-candidate partition, causal Q99 gap reserve with the
/// class floor only on missing history or an observed session/weekend close, one per-position WCL cap (allocator factor cap
/// on the DD room) for both Val 9 tiers, one margin cap, and no execution-time duplicate of the friction/volatility filter.
/// The allocator (aggregate Held+Pending WCL vs 0.70 x peak, flash-gap floor, 50% margin), DD &lt; 30%, real costs and NET &gt; 0
/// are untouched. Decision-changing when enabled, by design. Economic status UNDEMONSTRATED.
/// </summary>
internal sealed class ExpC1Flags
{
    internal bool Enabled { get; }
    private readonly Dictionary<string, CleanSlateCausalGapState> _calendars = new(StringComparer.Ordinal);
    private Dictionary<string, ExpC1InstrumentInputs>? _inputs;
    internal long SnapshotsWithInputs;
    internal long TwoTierCapsUnified;
    internal long DuplicateFrictionFilterSkipped;

    private ExpC1Flags(bool enabled) => Enabled = enabled;

    internal static ExpC1Flags Parse(JsonElement cfg)
    {
        var on = false;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(ExpC1CausalConstraintCleanup.ConfigKey, out var v))
        {
            if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_EXP_C1_FLAG_INVALID");
            on = v.GetBoolean();
        }
        return new ExpC1Flags(on);
    }

    /// <summary>Observed session/weekend close calendar (bar close-time convention, as Replay/Cloud). Identity when disabled.</summary>
    internal void OnH1Closed(long closeTimeMs, IEnumerable<H1Bar> bars)
    {
        if (!Enabled) return;
        foreach (var b in bars)
        {
            if (!_calendars.TryGetValue(b.Symbol, out var g)) { g = new CleanSlateCausalGapState(); _calendars[b.Symbol] = g; }
            CleanSlateCausalGapReserve.ObserveClosedBar(g, b.OpenMs + 3_600_000L, b.BidO, b.BidC, b.AskC, b.BidO, b.AskO);
        }
    }

    /// <summary>Registers the EXP-C1 inputs of one symbol for the next snapshot. Identity when disabled.</summary>
    internal void AddInputs(string symbol, decimal bid, decimal ask, decimal eurPerUnitPerPrice, decimal minUnits, decimal marginPerUnitEur,
        decimal commissionPerUnitEur, GapState gaps, string assetClass, long decisionMs)
    {
        if (!Enabled) return;
        _inputs ??= new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
        var profile = ExpC1CausalConstraintCleanup.BuildGapProfile(gaps.Sorted, gaps.FirstSeenMs, _calendars.GetValueOrDefault(symbol), assetClass, decisionMs);
        _inputs[symbol] = ExpC1CausalConstraintCleanup.BuildInputs(symbol, bid, ask, eurPerUnitPerPrice, minUnits, marginPerUnitEur,
            commissionPerUnitEur, commissionPerUnitEur, 0m, profile);
    }

    /// <summary>Returns the snapshot unchanged when disabled; otherwise attaches the registered inputs, peak and used margin.</summary>
    internal ExecutiveSnapshot Snapshot(ExecutiveSnapshot snapshot, decimal peakEquityEur, decimal usedMarginEur)
    {
        if (!Enabled) return snapshot;
        var inputs = _inputs ?? new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
        _inputs = null;
        SnapshotsWithInputs++;
        return snapshot with { ExpC1Inputs = inputs, ExpC1PeakEquityEur = peakEquityEur, ExpC1UsedMarginEur = usedMarginEur };
    }

    /// <summary>Identity when disabled; otherwise both Val 9 tiers become the single per-position cap (DD throttle kept).</summary>
    internal TwoTierRiskCaps UnifiedCaps(TwoTierRiskCaps legacy, decimal equityEur, decimal peakEquityEur, decimal ddThrottleMultiplier)
    {
        if (!Enabled) return legacy;
        TwoTierCapsUnified++;
        return ExpC1CausalConstraintCleanup.UnifiedTwoTierCaps(equityEur, peakEquityEur, ddThrottleMultiplier);
    }

    /// <summary>False when disabled (the execution-time friction/volatility filter runs as on main); true (skip) when enabled.</summary>
    internal bool SkipDuplicateFrictionFilter()
    {
        if (!Enabled) return false;
        DuplicateFrictionFilterSkipped++;
        return true;
    }

    internal Dictionary<string, object?> Telemetry() => new()
    {
        ["schema"] = "mxm.exp-c1.causal-constraint-cleanup.v1",
        ["decisionChanging"] = true,
        ["ownerSpecInvariantsChanged"] = false,
        ["allocatorUnchanged"] = true,
        ["economicVerdict"] = "UNDEMONSTRATED",
        ["enabled"] = Enabled,
        ["snapshotsWithInputs"] = SnapshotsWithInputs,
        ["twoTierCapsUnified"] = TwoTierCapsUnified,
        ["duplicateFrictionFilterSkipped"] = DuplicateFrictionFilterSkipped,
    };
}
