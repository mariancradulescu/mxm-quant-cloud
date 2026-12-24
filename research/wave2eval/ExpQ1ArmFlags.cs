using System.Text.Json;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-Q1 preregistered research arms (OPT-IN, default OFF). Unlike ExpQ1PassiveRecorder these arms DO change decisions
/// when enabled, by design; when both are absent from the config every method is an exact identity (no arithmetic, no
/// counters observable in outputs), so native_summary.json / decisionDigestSha256 / cycles.csv stay byte-identical.
///  - C' : "expQ1InformationalOnlySymbols": [..] -> listed symbols keep every informational role (bars, executive
///         authority input, cross-market context, FX conversion route, Shadow learning) but get NO monetary admission
///         (excluded before the portfolio ranker and from APM competing/rotation snapshots; sub-hour path likewise).
///  - D  : "expQ1ResidualHorizonAblation": true -> E180 ablation: when the current signal is ALIGNED with the open
///         position, residual edge = |edge| * min(1, barsRemaining / H_signal) instead of |edge|.
/// Economic status of any arm stays UNDEMONSTRATED; Mxm.Core remains the only economic authority.
/// </summary>
internal sealed class ExpQ1ArmFlags
{
    internal const string RejectInformationalOnly = "REJECT_EXPQ1_INFORMATIONAL_ONLY";
    internal const string ConfigInformationalOnly = "expQ1InformationalOnlySymbols";
    internal const string ConfigResidualHorizon = "expQ1ResidualHorizonAblation";

    private readonly HashSet<string>? _informationalOnly;
    internal bool ResidualHorizonAblation { get; }
    internal long InformationalOnlyRejects;
    internal long ResidualHorizonScaledEvaluations;
    internal long ResidualHorizonAlignedEvaluations;
    internal double ResidualHorizonFactorSum;

    private ExpQ1ArmFlags(HashSet<string>? informationalOnly, bool residualHorizonAblation)
    {
        _informationalOnly = informationalOnly;
        ResidualHorizonAblation = residualHorizonAblation;
    }

    internal bool AnyEnabled => _informationalOnly is not null || ResidualHorizonAblation;

    internal static ExpQ1ArmFlags Parse(JsonElement cfg, ICollection<string> knownSymbols)
    {
        HashSet<string>? info = null;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(ConfigInformationalOnly, out var arr))
        {
            if (arr.ValueKind != JsonValueKind.Array) throw new Wave2Failure("INPUT_EXPQ1_INFORMATIONAL_SYMBOLS_INVALID");
            info = new HashSet<string>(StringComparer.Ordinal);
            foreach (var el in arr.EnumerateArray())
            {
                var s = el.ValueKind == JsonValueKind.String ? el.GetString() : null;
                if (string.IsNullOrWhiteSpace(s) || !knownSymbols.Contains(s)) throw new Wave2Failure("INPUT_EXPQ1_INFORMATIONAL_SYMBOL_UNKNOWN");
                info.Add(s);
            }
            if (info.Count == 0) throw new Wave2Failure("INPUT_EXPQ1_INFORMATIONAL_SYMBOLS_EMPTY");
        }
        var residual = false;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(ConfigResidualHorizon, out var rh))
        {
            if (rh.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_EXPQ1_RESIDUAL_HORIZON_INVALID");
            residual = rh.GetBoolean();
        }
        return new ExpQ1ArmFlags(info, residual);
    }

    internal bool IsInformationalOnly(string symbol) => _informationalOnly is not null && _informationalOnly.Contains(symbol);

    /// <summary>Identity unless arm D is on and the signal is aligned with the position.</summary>
    internal (double ResidualEdgeBps, decimal ResidualEdgeEur) ApplyResidualHorizon(
        int positionDirection, int signalDirection, int barsRemaining, int signalHorizonBars, double residualEdgeBps, decimal residualEdgeEur)
    {
        if (!ResidualHorizonAblation || signalDirection != positionDirection) return (residualEdgeBps, residualEdgeEur);
        ResidualHorizonAlignedEvaluations++;
        if (signalHorizonBars <= 0) return (residualEdgeBps, residualEdgeEur);
        var factor = Math.Min(1d, Math.Max(0, barsRemaining) / (double)signalHorizonBars);
        ResidualHorizonFactorSum += factor;
        if (factor >= 1d) return (residualEdgeBps, residualEdgeEur);
        ResidualHorizonScaledEvaluations++;
        return (residualEdgeBps * factor, residualEdgeEur * (decimal)factor);
    }

    internal Dictionary<string, object?> Telemetry() => new()
    {
        ["schema"] = "mxm.expq1.arms.v1",
        ["decisionChanging"] = true,
        ["economicVerdict"] = "UNDEMONSTRATED",
        ["informationalOnlySymbols"] = _informationalOnly?.OrderBy(s => s, StringComparer.Ordinal).ToList(),
        ["informationalOnlyRejects"] = InformationalOnlyRejects,
        ["residualHorizonAblation"] = ResidualHorizonAblation,
        ["residualHorizonAlignedEvaluations"] = ResidualHorizonAlignedEvaluations,
        ["residualHorizonScaledEvaluations"] = ResidualHorizonScaledEvaluations,
        ["residualHorizonMeanFactor"] = ResidualHorizonAlignedEvaluations > 0 ? ResidualHorizonFactorSum / ResidualHorizonAlignedEvaluations : null,
    };
}
