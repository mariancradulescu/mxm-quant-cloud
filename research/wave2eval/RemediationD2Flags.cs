using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// D2 Dev remediation (OPT-IN, default OFF): realizable rejected-candidate calibration feed
/// (see Mxm.Core RealizableRejectedCandidateObserver). Config: "remediationRealizableRejectedCandidateFeed": true.
/// When absent or false every method returns immediately (no state, no telemetry key), so native outputs stay
/// byte-identical. When enabled it feeds ONLY the edge calibrator; never cash, equity, DD, cycles, HARD21 or NET.
/// The A1-bis mid-to-mid shadow feed policy is not touched (Wave2ShadowCalibratorFeedPolicy stays false).
/// </summary>
internal sealed class RemediationD2Flags
{
    private readonly RealizableRejectedCandidateObserver? _observer;
    internal bool Enabled => _observer is not null;
    internal long CalibratorAccepted, CalibratorRefused;
    internal double SumGrossBps, SumExecutableBps;
    internal long InfeasibleAtMinLotExcluded, EligibleSeen, FeasiblePassedToObserver;
    internal readonly SortedDictionary<string, long> InfeasibleByReason = new(StringComparer.Ordinal);
    internal long MaxOutcomeExitMs = long.MinValue;

    private RemediationD2Flags(bool on) => _observer = on ? new RealizableRejectedCandidateObserver() : null;

    internal static RemediationD2Flags Parse(JsonElement cfg)
    {
        var on = false;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(RealizableRejectedCandidateObserver.ConfigKey, out var v))
        {
            if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_REMEDIATION_D2_FLAG_INVALID");
            on = v.GetBoolean();
        }
        return new RemediationD2Flags(on);
    }

    internal void Register(string reason, long decisionTimeMs, string symbol, int direction, int horizonBars, H1Bar bar,
        decimal stopDistance, decimal stopReserve, string familyKey, string timeframe, CausalVolatilityRegime regime, double rawGrossBps,
        Func<string> minimumLotFeasibility)
    {
        if (_observer is null) return;
        // IA-1283-m2: only candidates whose broker minimum lot passes the allocator's WCL / factor / margin caps (native,
        // read-only Mxm.Core MinimumLotFeasibility.Check) may feed the calibrator; the others are counted.
        if (string.Equals(reason, RealizableRejectedCandidateObserver.EligibleReason, StringComparison.Ordinal))
        {
            EligibleSeen++;
            var feas = minimumLotFeasibility();
            if (!string.Equals(feas, MinimumLotFeasibility.Feasible, StringComparison.Ordinal))
            {
                InfeasibleAtMinLotExcluded++;
                InfeasibleByReason[feas] = InfeasibleByReason.GetValueOrDefault(feas) + 1;
                return;
            }
            FeasiblePassedToObserver++;
        }
        _observer.TryRegister(reason, new RejectedCandidateRegistration(symbol, direction, horizonBars, decisionTimeMs,
            bar.BidC, bar.AskC, stopDistance, stopReserve, familyKey, timeframe, regime, rawGrossBps));
    }

    internal void OnH1Closed(long closeTimeMs, IEnumerable<H1Bar> bars, CausalOnlineEdgeCalibrator calibrator)
    {
        if (_observer is null) return;
        var rb = bars.Select(b => new RealizableBidAskBar(b.Symbol, b.OpenMs, b.OpenMs + 3_600_000L,
            b.BidO, b.BidH, b.BidL, b.BidC, b.AskO, b.AskH, b.AskL, b.AskC));
        foreach (var o in _observer.OnBarsClosed(closeTimeMs, rb))
        {
            if (calibrator.ObserveIfMatured(o.ToCalibrationObservation(), closeTimeMs)) CalibratorAccepted++; else CalibratorRefused++;
            SumGrossBps += o.GrossMidBps;
            SumExecutableBps += o.ExecutableBps;
            if (o.ExitTimeUtcMs > MaxOutcomeExitMs) MaxOutcomeExitMs = o.ExitTimeUtcMs;
        }
    }

    /// <summary>IA-1283-i1: fails closed if any outcome fed to the calibrator exits after the evaluation window end.</summary>
    internal Dictionary<string, object?> Telemetry(long windowEndMs)
    {
        var o = _observer!;
        if (MaxOutcomeExitMs != long.MinValue && MaxOutcomeExitMs > windowEndMs) throw new Wave2Failure("D2_OUTCOME_AFTER_WINDOW_END");
        return new()
        {
            ["schema"] = "mxm.remediation.d2.realizable-rejected-candidate-feed.v1",
            ["decisionChanging"] = true,
            ["riskLimitsChanged"] = false,
            ["midToMidShadowFeedEnabled"] = false,
            ["ledgerImpact"] = "NONE_CALIBRATOR_ONLY",
            ["economicVerdict"] = "UNDEMONSTRATED",
            ["eligibleReason"] = RealizableRejectedCandidateObserver.EligibleReason,
            ["registered"] = o.Registered,
            ["duplicatePendingSkipped"] = o.RejectedDuplicatePending,
            ["invalidSkipped"] = o.RejectedInvalid,
            ["capacitySkipped"] = o.RejectedCapacity,
            ["matured"] = o.Matured,
            ["stopExits"] = o.StopExits,
            ["stopGapExits"] = o.StopGapExits,
            ["horizonExits"] = o.HorizonExits,
            ["pendingAtEnd"] = o.PendingCount,
            ["calibratorAccepted"] = CalibratorAccepted,
            ["calibratorRefused"] = CalibratorRefused,
            ["meanGrossMidBps"] = o.Matured > 0 ? SumGrossBps / o.Matured : null,
            ["meanExecutableBps"] = o.Matured > 0 ? SumExecutableBps / o.Matured : null,
            ["feasibilityFilter"] = "MIN_LOT_WCL_FACTOR_MARGIN_NATIVE",
            ["infeasibleAtMinLotExcluded"] = InfeasibleAtMinLotExcluded,
            ["eligibleNoNetEdgeSeen"] = EligibleSeen,
            ["feasiblePassedToObserver"] = FeasiblePassedToObserver,
            ["stopSpreadConvention"] = "MAX_OPEN_CLOSE_SPREAD_OF_TRIGGER_BAR_SAME_AS_EXECUTED_CYCLES",
            ["infeasibleAtMinLotByReason"] = new SortedDictionary<string, long>(InfeasibleByReason, StringComparer.Ordinal),
            ["maxOutcomeExitUtc"] = MaxOutcomeExitMs == long.MinValue ? null
                : DateTimeOffset.FromUnixTimeMilliseconds(MaxOutcomeExitMs).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            ["maxOutcomeExitUtcMs"] = MaxOutcomeExitMs == long.MinValue ? null : MaxOutcomeExitMs,
            ["windowEndUtcMs"] = windowEndMs,
        };
    }
}
