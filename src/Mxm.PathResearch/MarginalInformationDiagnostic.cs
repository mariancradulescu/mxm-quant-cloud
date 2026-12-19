using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core;

namespace Mxm.PathResearch;

// Strictly diagnostic leave-one-origin-day-out sensitivity for matched price observations.
// Kept out of Mxm.Core / Mxm.Cloud so unconsumed research diagnostics never enter the cBot binary.
// Deliberately NOT a statistical significance test, does NOT control multiple comparisons,
// and carries zero monetary or execution authority.
public sealed record MarginalInformationFoldDiagnostic(
    string Id,
    decimal DailyMeanPairedGain,
    decimal? WorstLeaveOneDayOutGain,
    bool AllLeaveOneDayOutFoldsAboveThreshold);

public sealed record MarginalInformationDiagnosticResult(
    NativeInformationValueChoice Choice,
    MarginalInformationFoldDiagnostic[] Diagnostics,
    decimal MinimumEffectThreshold,
    int NonBaselineCandidateCount,
    bool DiagnosticOnly = true,
    bool IsSignificanceTest = false,
    bool ControlsMultipleComparisons = false);

public static class MarginalInformationDiagnostic
{
    public const decimal DefaultMinimumEffectThreshold = 0.0001m;

    public static MarginalInformationDiagnosticResult EvaluateLeaveOneDayOut(
        IEnumerable<NativeMatchedInformationObservation> history,
        NativeInformationValueQuery q,
        decimal minimumEffectThreshold = DefaultMinimumEffectThreshold)
    {
        if (minimumEffectThreshold <= 0m)
            throw new ArgumentOutOfRangeException(nameof(minimumEffectThreshold), "INFORMATION_DIAGNOSTIC_THRESHOLD_MUST_BE_POSITIVE");
        if (q.At <= 0 || q.LookbackDays < 0 || q.MinimumDays < 1 || q.MinimumLabels < 1 || q.Candidates.Length == 0 ||
            q.Candidates.Distinct(StringComparer.Ordinal).Count() != q.Candidates.Length || !q.Candidates.Contains(q.Baseline) ||
            q.Objective is not ("PRICE_REWARD" or "ABSOLUTE_ERROR") || string.IsNullOrWhiteSpace(q.Domain))
            throw new ArgumentException("INFORMATION_VALUE_QUERY");

        long from = q.LookbackDays == 0 ? 0 : Math.Max(0, q.At - q.LookbackDays * 86_400_000L);
        var rows = history
            .Where(r => r.Domain == q.Domain && (q.Context is null || r.Context == q.Context) &&
                r.AvailableAt < q.At && r.At >= from)
            .OrderBy(r => r.At).ThenBy(r => r.Id, StringComparer.Ordinal)
            .ToArray();

        if (rows.Any(r => r.At <= 0 || r.AvailableAt <= r.At ||
                r.Predictions.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != r.Predictions.Length ||
                !q.Candidates.All(id => r.Predictions.Any(p => p.Id == id))) ||
            rows.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != rows.Length)
            throw new ArgumentException("INFORMATION_MATCHED_ORIGIN_IDENTITY");

        // Audit PR #1237 W1 fix: bind unique economic origin (Domain, At, AvailableAt), not only Id,
        // so duplicating favorable rows under synthetic Ids cannot manufacture leave-one-day-out support.
        if (rows.Select(r => (r.Domain, r.At, r.AvailableAt)).Distinct().Count() != rows.Length)
            throw new ArgumentException("INFORMATION_DUPLICATE_ECONOMIC_ORIGIN");

        var baseChoice = NativeCausalInformationValue.Select(rows, q);
        int nonBaselineCount = q.Candidates.Count(id => !string.Equals(id, q.Baseline, StringComparison.Ordinal));
        if (baseChoice.Values.Length == 0)
        {
            return new MarginalInformationDiagnosticResult(
                baseChoice,
                Array.Empty<MarginalInformationFoldDiagnostic>(),
                minimumEffectThreshold,
                nonBaselineCount);
        }

        var days = rows.GroupBy(r => r.At / 86_400_000L).ToArray();
        decimal Utility(NativeMatchedInformationObservation r, string id)
        {
            decimal mean = r.Predictions.Single(p => p.Id == id).Mean;
            return q.Objective == "PRICE_REWARD" ? Math.Sign(mean) * r.PriceReward : -Math.Abs(mean - r.PriceReward);
        }

        var diagnostics = q.Candidates.Select(id =>
        {
            var gains = days.Select(day => day.Average(r => Utility(r, id) - Utility(r, q.Baseline))).ToArray();
            decimal total = gains.Sum();
            decimal mean = total / gains.Length;
            decimal? worst = gains.Length < 2 ? null : gains.Min(g => (total - g) / (gains.Length - 1));
            bool aboveThreshold = !string.Equals(id, q.Baseline, StringComparison.Ordinal)
                && mean >= minimumEffectThreshold
                && worst is { } w && w >= minimumEffectThreshold;
            return new MarginalInformationFoldDiagnostic(id, mean, worst, aboveThreshold);
        }).ToArray();

        string selected = diagnostics
            .Where(v => v.AllLeaveOneDayOutFoldsAboveThreshold)
            .OrderByDescending(v => v.WorstLeaveOneDayOutGain)
            .ThenByDescending(v => v.DailyMeanPairedGain)
            .ThenBy(v => v.Id, StringComparer.Ordinal)
            .FirstOrDefault()?.Id ?? q.Baseline;

        return new MarginalInformationDiagnosticResult(
            baseChoice with { Selected = selected },
            diagnostics,
            minimumEffectThreshold,
            nonBaselineCount);
    }
}
