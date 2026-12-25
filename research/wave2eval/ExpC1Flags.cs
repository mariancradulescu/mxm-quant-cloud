using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-C1 Causal Constraint Cleanup (OPT-IN, default OFF). Config: "expC1CausalConstraintCleanup": true.
/// When absent or false every method is an exact identity (no state is touched, no telemetry key is emitted), so
/// native_summary.json / decisionDigestSha256 / cycles.csv stay byte-identical to main. When true, Wave2Eval runs the SAME Core
/// path as Replay and Cloud (ExpC1CausalConstraintCleanup):
///  - gap layer: the SAME bounded causal window (ExpC1GapLayer, Bid open/close only, bar close-time timestamps, 256 h) fed ONLY
///    with the H1 bars (never the external gapsPath events, never the Wave2Eval GapState / FirstSeenMs open-time convention);
///  - inputs: real configured slippage (slippageBpsPerSide x mid) like the bar AdverseSlippagePrice of Replay/Cloud;
///  - one per-position WCL cap = allocator factor cap on the DD room WITHOUT the Wave2Eval-only progressive DD multiplier
///    (Replay/Cloud have none; Core EvaluateCandidate uses 1), one margin cap with used margin = open positions' margin and
///    free margin = equity - used margin (same definition on every surface);
///  - friction/volatility: the execution-time 0.20 check is skipped ONLY when the active signal engine already applies a
///    friction/volatility gate with a threshold &lt;= 0.20 (CompactAlpha); MacroMicro (engine 0.25), intraday and legacy modes keep
///    the 0.20 execution check (no relaxation to 0.25).
/// The allocator (aggregate Held+Pending WCL vs 0.70 x peak, flash-gap floor, 50% margin), DD &lt; 30%, real costs and NET &gt; 0
/// are untouched. Decision-changing when enabled, by design. Economic status UNDEMONSTRATED.
/// </summary>
internal sealed class ExpC1Flags
{
    internal bool Enabled { get; }
    private readonly ExpC1GapLayer? _layer;
    private readonly SortedDictionary<string, string> _assetClasses = new(StringComparer.Ordinal);
    private Dictionary<string, ExpC1InstrumentInputs>? _inputs;
    internal long SnapshotsWithInputs;
    internal long TwoTierCapsUnified;
    internal long DuplicateFrictionFilterSkipped;
    internal long FrictionFilterKept;

    private ExpC1Flags(bool enabled)
    {
        Enabled = enabled;
        if (enabled) _layer = new ExpC1GapLayer();
    }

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

    /// <summary>
    /// Feeds the bounded Bid-only gap window with every closed H1 bar (timestamp = bar close = OpenMs + 1 h, the Replay/Cloud bar
    /// timestamp convention) and records the canonical gap-layer lines of this decision instant. Identity when disabled.
    /// </summary>
    internal void OnH1Closed(long closeTimeMs, IEnumerable<H1Bar> bars, IReadOnlyDictionary<string, SymbolTerms> terms)
    {
        if (_layer is null) return;
        var seen = new List<(string Symbol, string? AssetClass)>();
        foreach (var b in bars)
        {
            var cls = terms.TryGetValue(b.Symbol, out var t) ? t.AssetClass : null;
            _assetClasses[b.Symbol] = cls ?? string.Empty;
            _layer.Observe(b.Symbol, cls, b.OpenMs + CleanSlateCausalGapReserve.HourMs, b.BidO, b.BidC);
            seen.Add((b.Symbol, cls));
        }
        _layer.Record(closeTimeMs, seen);
    }

    /// <summary>Registers the EXP-C1 inputs of one symbol for the next snapshot. Identity when disabled.</summary>
    internal void AddInputs(string symbol, decimal bid, decimal ask, decimal eurPerUnitPerPrice, decimal minUnits, decimal marginPerUnitEur,
        decimal commissionPerUnitEur, string assetClass, long decisionMs, decimal adverseSlippagePrice)
    {
        if (_layer is null) return;
        _inputs ??= new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
        _inputs[symbol] = ExpC1CausalConstraintCleanup.BuildInputs(symbol, bid, ask, eurPerUnitPerPrice, minUnits, marginPerUnitEur,
            commissionPerUnitEur, commissionPerUnitEur, adverseSlippagePrice, _layer.Profile(symbol, assetClass, decisionMs));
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

    /// <summary>
    /// Identity when disabled; otherwise both Val 9 tiers become the single per-position cap. The Wave2Eval-only progressive DD
    /// multiplier is NOT applied on the EXP-C1 path (Replay/Cloud/Core have none): parity with the live surfaces.
    /// </summary>
    internal TwoTierRiskCaps UnifiedCaps(TwoTierRiskCaps legacy, decimal equityEur, decimal peakEquityEur, decimal ddThrottleMultiplier)
    {
        if (!Enabled) return legacy;
        _ = ddThrottleMultiplier;
        TwoTierCapsUnified++;
        return ExpC1CausalConstraintCleanup.UnifiedTwoTierCaps(equityEur, peakEquityEur, 1m);
    }

    /// <summary>
    /// False when disabled (the execution-time friction/volatility filter runs as on main). When enabled: true (skip) only when
    /// the active signal engine gate threshold is &lt;= the execution threshold (a true duplicate of the threshold); otherwise the
    /// 0.20 execution check is kept (MacroMicro 0.25, intraday, legacy).
    /// </summary>
    internal bool SkipDuplicateFrictionFilter(double signalEngineFrictionRatio)
    {
        if (!Enabled) return false;
        var exec = new CausalUnitEconomicsAdapterConfig().MaxFrictionToVolatilityRatio;
        if (double.IsFinite(signalEngineFrictionRatio) && signalEngineFrictionRatio > 0d && signalEngineFrictionRatio <= exec)
        {
            DuplicateFrictionFilterSkipped++;
            return true;
        }
        FrictionFilterKept++;
        return false;
    }

    internal Dictionary<string, object?> Telemetry() => new()
    {
        ["schema"] = "mxm.exp-c1.causal-constraint-cleanup.v2",
        ["decisionChanging"] = true,
        ["ownerSpecInvariantsChanged"] = false,
        ["allocatorUnchanged"] = true,
        ["economicVerdict"] = "UNDEMONSTRATED",
        ["enabled"] = Enabled,
        ["gapWindowHours"] = ExpC1CausalGapWindow.WindowHours,
        ["gapLayerLines"] = _layer?.Lines ?? 0L,
        ["gapLayerDigestSha256"] = _layer?.Digest ?? string.Empty,
        ["gapLayerAssetClasses"] = _assetClasses,
        ["snapshotsWithInputs"] = SnapshotsWithInputs,
        ["twoTierCapsUnified"] = TwoTierCapsUnified,
        ["progressiveDdMultiplierAppliedOnExpC1Cap"] = false,
        ["duplicateFrictionFilterSkipped"] = DuplicateFrictionFilterSkipped,
        ["frictionFilterKept"] = FrictionFilterKept,
    };
}
