using System.Text.Json;
using Mxm.Core;

namespace Mxm.Wave2Eval;

/// <summary>
/// OOS_DATED_TERMS gate (fail-closed). Broker contract terms captured AFTER the bars they price (e.g. D1 captures dated
/// Dec 2026 pricing the Dev window 2024-10-01..2025-10-01) may only be projected backward when the config declares the
/// run as the labelled "termsScenario": "STRESS_CURRENT_TARIFF". Every projection is reported in native_summary.json
/// ("termsDating"); a projection can never be silent, and post-capture terms without that label fail the run.
/// The historical central case lives in research/terms/historical_tariffs.v1.json (consumed by Core via CTRADER), not here.
/// </summary>
internal static class OosDatedTerms
{
    internal const string Label = "OOS_DATED_TERMS";
    internal const string InWindowLabel = "IN_WINDOW_DATED_TERMS";
    internal const string StressScenario = "STRESS_CURRENT_TARIFF";
    internal const string ScenarioKey = "termsScenario";
    internal const string PurposeKey = "termsPurpose";
    internal const string AllowKey = "allowCapturedTermsForSensitivity";
    internal const string PreregKey = "quantPreregId";
    private static readonly string[] CapturedAllowedPurposes = { "SENSITIVITY", "REPORTING" };
    private static readonly string[] DevResultPurposes = { "DEV_DECISION", "QUALIFICATION" };

    [ThreadStatic] private static List<(string Symbol, long ObservedMs, long ProjectedMs)>? projected;
    [ThreadStatic] private static long windowEndMs;
    [ThreadStatic] private static string? purpose;
    [ThreadStatic] private static bool allowCaptured;
    [ThreadStatic] private static string? preregId;

    internal static void Begin(JsonElement cfg, bool projectTariff, long endMs)
    {
        projected = new();
        windowEndMs = endMs;
        string? scenario = cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(ScenarioKey, out var s)
            ? (s.ValueKind == JsonValueKind.String ? s.GetString() : throw new Wave2Failure("OOS_DATED_TERMS_SCENARIO_INVALID"))
            : null;
        purpose = Str(cfg, PurposeKey);
        preregId = Str(cfg, PreregKey);
        allowCaptured = cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(AllowKey, out var a)
            && (a.ValueKind is JsonValueKind.True or JsonValueKind.False ? a.GetBoolean() : throw new Wave2Failure("OOS_DATED_TERMS_OPT_IN_INVALID"));
        if (string.IsNullOrWhiteSpace(preregId)) preregId = null;
        if (!projectTariff)
        {
            if (scenario is not null || purpose is not null || allowCaptured || preregId is not null)
                throw new Wave2Failure("OOS_DATED_TERMS_SCENARIO_WITHOUT_PROJECTION");
            return;
        }
        // Projecting the capture = using captured (OOS-dated) terms: opt-in only, never a Dev result without a QUANT prereg.
        if (scenario != StressScenario) throw new Wave2Failure("OOS_DATED_TERMS_PROJECTION_UNLABELLED");
        if (purpose is null) throw new Wave2Failure("OOS_DATED_TERMS_PURPOSE_MISSING");
        if (Array.IndexOf(CapturedAllowedPurposes, purpose) >= 0)
        {
            if (!allowCaptured) throw new Wave2Failure("OOS_DATED_TERMS_CAPTURED_REQUIRES_OPT_IN");
        }
        else if (Array.IndexOf(DevResultPurposes, purpose) >= 0)
        {
            if (!allowCaptured) throw new Wave2Failure("OOS_DATED_TERMS_CAPTURED_REQUIRES_OPT_IN");
            if (preregId is null) throw new Wave2Failure("OOS_DATED_TERMS_CAPTURED_FORBIDDEN_FOR_DEV_RESULT");
        }
        else throw new Wave2Failure("OOS_DATED_TERMS_PURPOSE_INVALID");
    }

    private static string? Str(JsonElement cfg, string key) =>
        cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(key, out var v)
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : throw new Wave2Failure("OOS_DATED_TERMS_CONFIG_INVALID:" + key))
            : null;

    internal static NativeObservedContractTerms Project(NativeObservedContractTerms contract, bool projectTariff, long firstMs)
    {
        if (!projectTariff) throw new Wave2Failure("OOS_DATED_TERMS_WITHOUT_HISTORICAL_OVERRIDE");
        (projected ??= new()).Add((contract.Symbol, contract.ObservedAtUtcMs, firstMs));
        return contract with { ObservedAtUtcMs = firstMs };
    }

    internal static bool Any => projected is { Count: > 0 };

    internal static Dictionary<string, object?> Telemetry()
    {
        var rows = (projected ?? new()).OrderBy(p => p.Symbol, StringComparer.Ordinal).Select(p => new Dictionary<string, object?>
        {
            ["symbol"] = p.Symbol,
            ["observedAtUtcMs"] = p.ObservedMs,
            ["projectedToUtcMs"] = p.ProjectedMs,
            ["label"] = p.ObservedMs >= windowEndMs ? Label : InWindowLabel,
        }).ToList();
        return new Dictionary<string, object?>
        {
            ["label"] = Label,
            ["scenario"] = StressScenario,
            ["centralCase"] = false,
            ["purpose"] = purpose,
            ["allowCapturedTermsForSensitivity"] = allowCaptured,
            ["quantPreregId"] = preregId,
            ["devResult"] = purpose is not null && Array.IndexOf(DevResultPurposes, purpose) >= 0 && preregId is not null,
            ["labels"] = new List<string> { "PROXY", Label, "CAPTURED_TERMS_FOR_SENSITIVITY" },
            ["historicalTermsCertified"] = false,
            ["windowEndUtcMs"] = windowEndMs,
            ["oosDatedSymbols"] = rows.Count(r => (string)r["label"]! == Label),
            ["projected"] = rows,
        };
    }
}
