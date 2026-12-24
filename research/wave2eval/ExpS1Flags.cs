using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-S1 passive realizable attribution (OPT-IN, default OFF). Config: "expS1PassiveRealizableAttribution": true.
/// When absent or false every method returns immediately (no state, no telemetry key), so native outputs stay byte-identical.
/// When enabled it only STAGES candidates and observes closed H1 bars; it never feeds the edge calibrator and never touches
/// cash, equity, DD, cycles, HARD21, positions, the allocator or any decision (decisionChanging = false).
/// </summary>
internal sealed class ExpS1Flags
{
    private readonly PassiveRealizableAttributionObserver? _observer;
    internal bool Enabled => _observer is not null;
    internal long ReasonsResolved;

    private ExpS1Flags(bool on) => _observer = on ? new PassiveRealizableAttributionObserver() : null;

    internal static ExpS1Flags Parse(JsonElement cfg)
    {
        var on = false;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(PassiveRealizableAttributionObserver.ConfigKey, out var v))
        {
            if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_EXP_S1_FLAG_INVALID");
            on = v.GetBoolean();
        }
        return new ExpS1Flags(on);
    }

    internal void Stage(string symbol, int direction, int horizon, long decisionMs, decimal bid, decimal ask, decimal stopDistance,
        decimal stopReserve, double commBps, double slipBps, double swapBps, Func<string>? feasibility)
    {
        if (_observer is null) return;
        _observer.Stage(symbol, direction, horizon, decisionMs, bid, ask, stopDistance, stopReserve, commBps, slipBps, swapBps, feasibility);
    }

    internal void Resolve(long decisionMs, string symbol, int horizon, int direction, string reason)
    {
        if (_observer is null) return;
        _observer.Resolve(decisionMs, symbol, horizon, direction, reason);
        ReasonsResolved++;
    }

    internal void Commit()
    {
        if (_observer is null) return;
        _observer.CommitStaged();
    }

    internal void OnH1Closed(long closeTimeMs, IEnumerable<H1Bar> bars)
    {
        if (_observer is null) return;
        var rb = bars.Select(b => new RealizableBidAskBar(b.Symbol, b.OpenMs, b.OpenMs + 3_600_000L,
            b.BidO, b.BidH, b.BidL, b.BidC, b.AskO, b.AskH, b.AskL, b.AskC));
        _observer.OnBarsClosed(closeTimeMs, rb); // outcomes only aggregated; never forwarded anywhere
    }

    /// <summary>Fails closed if any matured EXP-S1 outcome exits after the evaluation window end.</summary>
    internal Dictionary<string, object?> Telemetry(long windowEndMs)
    {
        var o = _observer!;
        if (o.MaxOutcomeExitMs != long.MinValue && o.MaxOutcomeExitMs > windowEndMs) throw new Wave2Failure("EXP_S1_OUTCOME_AFTER_WINDOW_END");
        var t = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.exp.s1.passive-realizable-attribution.v1",
            ["decisionChanging"] = false,
            ["calibratorFeed"] = false,
            ["riskLimitsChanged"] = false,
            ["midToMidShadowFeedEnabled"] = false,
            ["ledgerImpact"] = "NONE_PASSIVE_OBSERVER_ONLY",
            ["economicVerdict"] = "UNDEMONSTRATED",
            ["population"] = "ALL_EXECUTIVE_ADMITTED_COMPACT_ALPHA_CANDIDATES_FILLED_AND_REJECTED",
            ["finalReasonSemantics"] = "FIRST_RECORDED_DECISION_REASON_AFTER_STAGING; ADMITTED_CANDIDATES_NOT_FILLED_GET_THE_FILL_SKIP_REASON; FILLED_KEEP_THE_ADMIT_REASON",
            ["entryConvention"] = "DECISION_QUOTE_EXECUTABLE_SIDE_LONG_ASK_SHORT_BID",
            ["stopSpreadConvention"] = "MAX_OPEN_CLOSE_SPREAD_OF_TRIGGER_BAR_SAME_AS_D2_AND_EXECUTED_CYCLES",
            ["stopBarMfeRule"] = "FAVORABLE_EXTREME_OF_STOP_BAR_EXCLUDED_ADVERSE_EXTREME_INCLUDED",
            ["netExecBpsFormula"] = "executableBps - commissionRoundTripBps(minLot,decisionQuote) - 2*slippageBpsPerSide - expectedAdverseSwapBps(minLot,[decision,decision+H])",
            ["deOverlap"] = "ONE_PENDING_PER_SYMBOL_HORIZON_DIRECTION",
            ["staged"] = o.StagedCount,
            ["committed"] = o.Committed,
            ["unresolvedFinalReason"] = o.UnresolvedStaged,
            ["registered"] = o.Registered,
            ["duplicatePendingSkipped"] = o.RejectedDuplicatePending,
            ["invalidSkipped"] = o.RejectedInvalid,
            ["capacitySkipped"] = o.RejectedCapacity,
            ["matured"] = o.Matured,
            ["pendingAtEnd"] = o.PendingCount,
            ["maxOutcomeExitUtc"] = o.MaxOutcomeExitMs == long.MinValue ? null
                : DateTimeOffset.FromUnixTimeMilliseconds(o.MaxOutcomeExitMs).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            ["maxOutcomeExitUtcMs"] = o.MaxOutcomeExitMs == long.MinValue ? null : o.MaxOutcomeExitMs,
            ["windowEndUtcMs"] = windowEndMs,
        };
        foreach (var kv in o.PublicAggregates()) t[kv.Key] = kv.Value;
        return t;
    }
}
