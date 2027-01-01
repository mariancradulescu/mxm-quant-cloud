// MXM Wave 6 (SEM-M5): Shared Core Active Dynamic Universe, Cross-Market & Shadow Counterfactual
// Observability Telemetry and Fail-Closed Gate Helpers.
//
// Shared identically by Mxm.Cloud (CleanSlateCloudStatelessAdapter / MxmCloud) and
// Mxm.Replay (CleanSlateReplayRunner / CleanSlateReplayCli) for 100% Core-Replay-Cloud parity.
// Pure C# .NET 10, deterministic, stateless (in-memory per run), ZERO LocalStorage, ZERO I/O,
// ZERO Random, ZERO DateTime.Now/UtcNow, AccessRights.None compatible.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record DynamicUniverseTelemetrySummary(
    bool Enabled,
    int TotalEvaluationBatches,
    int LastEligibleCount,
    int LastRejectedCount,
    int CumulativeEligibleCount,
    int CumulativeRejectedCount,
    decimal LastEquityEur,
    decimal LastContinuousFloorEur,
    IReadOnlyDictionary<string, int> RejectionReasonCounts,
    IReadOnlyList<DynamicUniverseSymbolAssessment> LastAssessments);

public sealed record ShadowCounterfactualTelemetrySummary(
    bool Enabled,
    int EnqueuedEpisodes,
    int EnqueuedAcceptedEpisodes,
    int EnqueuedRejectedEpisodes,
    int PendingEpisodes,
    int MaturedEpisodes,
    int EvictedEpisodes,
    double MeanMaturedNetShadowBps,
    double MeanAcceptedNetShadowBps,
    double MeanRejectedNetShadowBps,
    double EffectiveObservations,
    bool WeightsFinite,
    IReadOnlyDictionary<string, int> EnqueuedByDecisionReason);

public sealed record CrossMarketTelemetrySummary(
    bool Enabled,
    int ClosedTimestampCount,
    long LatestTimestampUtcMs,
    int ActiveSymbols,
    double FactorUsd,
    double FactorRisk,
    double FactorEnergy,
    double GlobalVolatility,
    double GlobalDispersion);

public readonly record struct DynamicUniverseCandidateGateOutcome(
    bool Eligible,
    string? RejectionReason,
    DynamicUniverseSelectionResult Selection,
    DynamicUniverseSymbolAssessment? Assessment,
    CleanSlateGateAccountTrace GateAccount);

public static class CleanSlateDynamicUniverseGate
{
    public const string RejectionReasonPrefix = "UNIVERSE_INELIGIBLE:";

    /// <summary>
    /// Canonical runtime default config for active fail-closed DynamicUniverse gating in Cloud and Replay.
    /// Preserves all capital, margin, WCL/DD-floor, spread, cost (incl. min-commission, causal swap,
    /// PnL conversion fee), market-open, and positive net-edge fail-closed gates.
    /// Sets MinValidHistoryBars = 0 (signal maturity is controlled by MhTsrConfig / RequireMatureSignal
    /// unless a stricter history floor is explicitly configured) and RequireCanCrossClose = false
    /// (because bar.CanCrossClose denotes whether a position is exposed to crossing market close).
    /// </summary>
    public static DynamicUniverseEligibilityConfig CreateRuntimeDefaultConfig() => new()
    {
        MaxRiskPerPositionFraction = 0.06m,
        MinValidHistoryBars = 0,
        RequireCanCrossClose = false,
    };

    public static DynamicUniverseSymbolSpec BuildSymbolSpec(
        string symbol,
        string factor,
        decimal bid,
        decimal ask,
        decimal eurPerUnitPerPrice,
        decimal minVolumeUnits,
        decimal volumeStepUnits,
        decimal maxVolumeUnits,
        decimal marginPerUnitEur,
        decimal entryCostPerUnitEur,
        decimal closeCostPerUnitEur,
        decimal minimumCommissionPerSideEur,
        decimal pnlConversionFeeRate,
        decimal? accountPreciseLeverage,
        IReadOnlyList<DynamicLeverageTierSpec>? dynamicLeverageTiers,
        decimal swapPerDayPerUnitEur,
        int rolloverUtcMinute,
        DayOfWeek tripleSwapWeekday,
        bool chargeSwapAtWeekends,
        bool canCrossClose,
        bool marketIsOpened,
        int validHistoryBars,
        long timestampUtcMs,
        decimal adverseSlippagePrice,
        decimal gapFractionQ99,
        string? quoteAsset,
        CleanSlateCandidate? candidate = null,
        MhTsrSignal? signal = null,
        int horizonHours = 24,
        decimal existingSymbolNotionalEur = 0m)
    {
        var trimmedSym = symbol?.Trim() ?? string.Empty;
        var taxonomy = PepperstoneSymbolTaxonomy.Classify(trimmedSym, quoteAsset);
        var resolvedFactor = !string.IsNullOrWhiteSpace(factor) ? factor.Trim() : taxonomy.Factor;
        var resolvedQuote = !string.IsNullOrWhiteSpace(quoteAsset) ? quoteAsset.Trim().ToUpperInvariant() : taxonomy.QuoteCurrency;
        var mid = (bid + ask) / 2m;
        var notionalPerUnit = mid > 0m && eurPerUnitPerPrice > 0m ? mid * eurPerUnitPerPrice : 0m;

        decimal effectiveAccountLev;
        var impliedSymbolLev = (marginPerUnitEur > 0m && notionalPerUnit > 0m)
            ? notionalPerUnit / marginPerUnitEur
            : 0m;
        if (accountPreciseLeverage.HasValue && accountPreciseLeverage.Value > 0m)
        {
            // R1-M2: Never override upward a more restrictive symbol leverage (e.g. BTCUSD 2x vs 30x account)
            // when DynamicLeverageTiers are absent/empty; cap fail-closed by impliedSymbolLev.
            var hasTiers = dynamicLeverageTiers is { Count: > 0 };
            effectiveAccountLev = (!hasTiers && impliedSymbolLev > 0m)
                ? Math.Min(accountPreciseLeverage.Value, impliedSymbolLev)
                : accountPreciseLeverage.Value;
        }
        else if (impliedSymbolLev > 0m)
        {
            effectiveAccountLev = impliedSymbolLev;
        }
        else
        {
            effectiveAccountLev = 0m; // Fail-closed inside DynamicUniverseEligibilityEngine
        }

        var rolloverHour = Math.Clamp(rolloverUtcMinute / 60, 0, 23);
        CausalFinancingProfile financing;
        if (swapPerDayPerUnitEur > 0m && mid > 0m && eurPerUnitPerPrice > 0m)
        {
            // R1-M3: Propagate chargeSwapAtWeekends (e.g. 7/7 Crypto) into CausalFinancingProfile.
            financing = CausalFinancingCostEstimator.FromAdverseDailySwapPerUnitEur(
                swapPerDayPerUnitEur,
                mid,
                eurPerUnitPerPrice,
                tripleSwapDayOfWeek: tripleSwapWeekday,
                rolloverHourUtc: rolloverHour,
                decisionCloseTimeUtcMs: timestampUtcMs,
                chargeWeekends: chargeSwapAtWeekends);
        }
        else
        {
            financing = new CausalFinancingProfile(
                SwapLongBpsPerDay: 0d,
                SwapShortBpsPerDay: 0d,
                TripleSwapDayOfWeek: tripleSwapWeekday,
                RolloverHourUtc: rolloverHour,
                DecisionCloseTimeUtcMs: timestampUtcMs > 0L ? timestampUtcMs : null,
                ChargeSwapAtWeekends: chargeSwapAtWeekends);
        }

        double stopDistFrac;
        if (candidate is not null && mid > 0m && candidate.StopDistancePrice > 0m)
        {
            stopDistFrac = (double)(candidate.StopDistancePrice / mid);
        }
        else if (signal is not null && double.IsFinite(signal.StopDistanceFraction) && signal.StopDistanceFraction > 0d)
        {
            stopDistFrac = signal.StopDistanceFraction;
        }
        else
        {
            stopDistFrac = Math.Max((double)gapFractionQ99, 0.005d);
        }

        var adverseSlipBps = mid > 0m && adverseSlippagePrice > 0m
            ? (double)(adverseSlippagePrice / mid * 10_000m)
            : 0d;

        double expectedGrossEdgeBps;
        if (candidate is not null && notionalPerUnit > 0m)
        {
            expectedGrossEdgeBps = (double)(candidate.ExpectedGrossPerUnitEur / notionalPerUnit * 10_000m);
        }
        else if (signal is not null && double.IsFinite(signal.MuHatBps))
        {
            expectedGrossEdgeBps = Math.Abs(signal.MuHatBps);
        }
        else
        {
            expectedGrossEdgeBps = 0d;
        }

        var commPerSide = (entryCostPerUnitEur + closeCostPerUnitEur) / 2m;
        var dir = candidate?.Direction ?? signal?.Direction ?? 0;
        var clampedHorizon = Math.Clamp(horizonHours > 0 ? horizonHours : 24, 1, DynamicUniverseEligibilityEngine.MaxAllowedHorizonHours);

        return new DynamicUniverseSymbolSpec(
            Symbol: trimmedSym,
            AssetClass: taxonomy.AssetClass,
            Factor: resolvedFactor,
            Bid: bid,
            Ask: ask,
            EurPerUnitPerPrice: eurPerUnitPerPrice,
            MinVolumeUnits: minVolumeUnits,
            VolumeStepUnits: volumeStepUnits,
            MaxVolumeUnits: maxVolumeUnits,
            CommissionPerSidePerUnitEur: commPerSide,
            MinimumCommissionPerSideEur: minimumCommissionPerSideEur,
            PnlConversionFeeRate: pnlConversionFeeRate,
            AccountPreciseLeverage: effectiveAccountLev,
            DynamicLeverageTiers: dynamicLeverageTiers,
            FinancingProfile: financing,
            UsesCanonicalDailySwapSchedule: true,
            CanCrossClose: canCrossClose,
            MarketIsOpened: marketIsOpened,
            ValidHistoryBars: Math.Max(0, validHistoryBars),
            LastQuoteTimestampUtcMs: timestampUtcMs,
            StopDistanceFraction: stopDistFrac,
            AdverseSlippageBps: adverseSlipBps,
            GapFractionQ99: canCrossClose ? gapFractionQ99 : 0m,
            ExpectedGrossEdgeBps: expectedGrossEdgeBps,
            CandidateDirection: dir,
            HorizonHours: clampedHorizon,
            ExistingSymbolNotionalEur: Math.Max(0m, existingSymbolNotionalEur),
            QuoteAsset: resolvedQuote);
    }

    public static DynamicUniverseCandidateGateOutcome EvaluateCandidateGate(
        decimal currentEquityEur,
        decimal peakEquityEur,
        decimal brokerMarginEur,
        decimal? brokerFreeMarginEur,
        decimal committedMarginEur,
        long asOfUtcMs,
        DynamicUniverseSymbolSpec spec,
        DynamicUniverseEligibilityConfig config,
        CrossMarketIntelligenceEngine? crossMarket = null)
    {
        // Free margin unică (ask DIRECTOR 23:18, FM1): the gate receives ONLY broker-side inputs (Equity, broker Margin, broker FreeMargin
        // when the broker reports one, committed = Margin + held/pending reservations). The (Used, Free) pair is computed HERE, once, by
        // CleanSlateGateAccountMargin — Replay and the Cloud adapter hold no Free/Used computation of their own. brokerFreeMarginEur null
        // = no broker report (Replay): cTrader semantics FreeMargin = Equity − Margin, derived here.
        var brokerFree = brokerFreeMarginEur ?? (currentEquityEur - brokerMarginEur);
        var (usedForGate, freeForGate) = CleanSlateGateAccountMargin.Compute(currentEquityEur, brokerMarginEur, brokerFree, committedMarginEur);
        var account = CleanSlateGateAccountMargin.GateAccountState(currentEquityEur, peakEquityEur, usedForGate, freeForGate, asOfUtcMs);
        var gateAccount = new CleanSlateGateAccountTrace(asOfUtcMs, spec.Symbol, currentEquityEur, brokerMarginEur, brokerFree,
            committedMarginEur, account.UsedMarginEur, account.FreeMarginEur);

        var selection = DynamicUniverseEligibilityEngine.Evaluate(
            account,
            new[] { spec },
            config,
            crossMarket);

        if (!selection.AccountStateValid)
        {
            return new DynamicUniverseCandidateGateOutcome(
                Eligible: false,
                RejectionReason: $"{RejectionReasonPrefix}{selection.AccountFailureReason ?? "INVALID_ACCOUNT_STATE"}",
                Selection: selection,
                Assessment: null,
                GateAccount: gateAccount);
        }

        var assessment = selection.AllAssessments.Count > 0 ? selection.AllAssessments[0] : null;
        if (assessment is null || !assessment.Eligible)
        {
            var reason = assessment?.RejectionReason ?? "REJECT_UNIVERSE_INELIGIBLE";
            return new DynamicUniverseCandidateGateOutcome(
                Eligible: false,
                RejectionReason: $"{RejectionReasonPrefix}{reason}",
                Selection: selection,
                Assessment: assessment,
                GateAccount: gateAccount);
        }

        return new DynamicUniverseCandidateGateOutcome(
            Eligible: true,
            RejectionReason: null,
            Selection: selection,
            Assessment: assessment,
            GateAccount: gateAccount);
    }

    public static ShadowClosedQuote? BuildShadowClosedQuote(
        string symbol,
        decimal bid,
        decimal ask,
        decimal eurPerUnitPerPrice,
        decimal minVolumeUnits,
        decimal entryCostPerUnitEur,
        decimal closeCostPerUnitEur,
        decimal minimumCommissionEur,
        decimal swapPerDayPerUnitEur,
        decimal adverseSlippagePrice)
    {
        var mid = (bid + ask) / 2m;
        if (mid <= 0m) return null;

        var spreadBps = (double)((ask - bid) / mid * 10_000m);
        var notionalUnit = mid * eurPerUnitPerPrice;
        double commBps = 0d;
        if (notionalUnit > 0m)
        {
            var effEntry = minVolumeUnits > 0m
                ? Math.Max(entryCostPerUnitEur, minimumCommissionEur / minVolumeUnits)
                : entryCostPerUnitEur;
            var effClose = minVolumeUnits > 0m
                ? Math.Max(closeCostPerUnitEur, minimumCommissionEur / minVolumeUnits)
                : closeCostPerUnitEur;
            commBps = (double)((effEntry + effClose) / notionalUnit * 10_000m);
        }

        var swapDailyBps = notionalUnit > 0m && swapPerDayPerUnitEur > 0m
            ? (double)(swapPerDayPerUnitEur / notionalUnit * 10_000m)
            : 0d;
        var slippageBps = adverseSlippagePrice > 0m
            ? (double)(adverseSlippagePrice / mid * 10_000m)
            : 0d;

        return new ShadowClosedQuote(
            Symbol: symbol,
            MidClose: mid,
            RealizedSpreadBps: Math.Max(0d, spreadBps),
            RealizedCommissionBps: Math.Max(0d, commBps),
            RealizedSwapBps: 0d,
            RealizedSlippageBps: Math.Max(0d, slippageBps),
            RealizedSwapBpsPerDay: Math.Max(0d, swapDailyBps));
    }

    public static ShadowEpisodeCandidate? BuildShadowEpisode(
        string symbol,
        long timestampUtcMs,
        decimal bid,
        decimal ask,
        double barCostBps,
        MhTsrSignal? sig,
        CleanSlateCandidate candidate,
        int horizonBars,
        long stepBarIndex,
        CrossMarketIntelligenceEngine? crossMarket,
        CausalFinancingProfile? financing)
    {
        var mid = (bid + ask) / 2m;
        if (mid <= 0m || candidate.Direction == 0)
            return null;

        var cm = crossMarket?.GetSymbolContext(symbol);
        var muBps = sig?.MuHatBps ?? 0d;
        var costBps = sig?.CostBps ?? barCostBps;
        if (!double.IsFinite(costBps) || costBps < 0d) costBps = 0d;
        var scoreLb = sig?.ScoreLowerBound ?? candidate.ScoreLowerBound;
        if (!double.IsFinite(scoreLb)) scoreLb = 0d;
        if (!double.IsFinite(muBps)) muBps = 0d;

        var features = new double[]
        {
            scoreLb,
            muBps / 100d,
            costBps / 100d,
            cm?.FactorUsd ?? 0d,
            cm?.FactorRisk ?? 0d,
            cm?.FactorEnergy ?? 0d,
            (cm?.GlobalVolatility ?? 0d) * 100d,
            (cm?.GlobalDispersion ?? 0d) * 100d
        };
        var dirNetPred = (muBps < 0d ? -muBps : muBps) - costBps;
        var cmPred = cm is { IsReady: true } cmVal ? cmVal.SymbolStandardizedReturn * 10d : 0d;
        var experts = new double[] { dirNetPred, 0d, cmPred };
        var effHorizon = Math.Max(1, horizonBars);

        return new ShadowEpisodeCandidate(
            Symbol: symbol,
            Direction: candidate.Direction,
            HorizonBars: effHorizon,
            EntryPrice: mid,
            ExpectedCostBps: costBps,
            Features: features,
            ExpertPredictionsBps: experts,
            CreatedBarIndex: stepBarIndex,
            MaturityBarIndex: stepBarIndex + effHorizon,
            CreatedTimestampUtcMs: timestampUtcMs,
            Financing: financing);
    }
}

/// <summary>
/// Bounded, stateless-per-run in-memory observability tracker for DynamicUniverse,
/// ShadowCounterfactualReplay, and CrossMarketIntelligenceEngine. ZERO LocalStorage, ZERO I/O.
/// </summary>
public sealed class CleanSlateObservabilityTracker
{
    private readonly record struct EpisodeKey(string Symbol, int Direction, int HorizonBars, long CreatedBarIndex);

    private const int MaxTrackedPendingTags = 2048;

    private int _universeBatches;
    private int _lastEligibleCount;
    private int _lastRejectedCount;
    private int _cumulativeEligibleCount;
    private int _cumulativeRejectedCount;
    private decimal _lastEquityEur;
    private decimal _lastContinuousFloorEur;
    private readonly Dictionary<string, int> _universeRejectionCounts = new(StringComparer.Ordinal);
    private readonly List<DynamicUniverseSymbolAssessment> _lastAssessments = new();

    private int _shadowEnqueued;
    private int _shadowEnqueuedAccepted;
    private int _shadowEnqueuedRejected;
    private int _shadowMaturedTotal;
    private double _shadowMaturedNetSum;
    private int _shadowMaturedAccepted;
    private double _shadowMaturedAcceptedNetSum;
    private int _shadowMaturedRejected;
    private double _shadowMaturedRejectedNetSum;
    private readonly Dictionary<string, int> _shadowReasonCounts = new(StringComparer.Ordinal);
    private readonly Dictionary<EpisodeKey, bool> _pendingAdmittedByKey = new();
    private readonly Queue<EpisodeKey> _pendingKeyOrder = new();

    private int _crossMarketClosedTimestamps;

    public void Reset()
    {
        _universeBatches = 0;
        _lastEligibleCount = 0;
        _lastRejectedCount = 0;
        _cumulativeEligibleCount = 0;
        _cumulativeRejectedCount = 0;
        _lastEquityEur = 0m;
        _lastContinuousFloorEur = 0m;
        _universeRejectionCounts.Clear();
        _lastAssessments.Clear();

        _shadowEnqueued = 0;
        _shadowEnqueuedAccepted = 0;
        _shadowEnqueuedRejected = 0;
        _shadowMaturedTotal = 0;
        _shadowMaturedNetSum = 0d;
        _shadowMaturedAccepted = 0;
        _shadowMaturedAcceptedNetSum = 0d;
        _shadowMaturedRejected = 0;
        _shadowMaturedRejectedNetSum = 0d;
        _shadowReasonCounts.Clear();
        _pendingAdmittedByKey.Clear();
        _pendingKeyOrder.Clear();

        _crossMarketClosedTimestamps = 0;
    }

    public void RecordCrossMarketClosedTimestamp()
    {
        _crossMarketClosedTimestamps++;
    }

    public void RecordDynamicUniverseBatch(DynamicUniverseSelectionResult selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        _universeBatches++;
        _lastEquityEur = selection.EquityEur;
        _lastContinuousFloorEur = selection.ContinuousFloorEur;
        _lastAssessments.Clear();

        if (!selection.AccountStateValid)
        {
            _lastEligibleCount = 0;
            _lastRejectedCount = 1;
            _cumulativeRejectedCount++;
            var key = selection.AccountFailureReason ?? "REJECT_INVALID_ACCOUNT_STATE";
            _universeRejectionCounts[key] = _universeRejectionCounts.TryGetValue(key, out var c) ? c + 1 : 1;
            return;
        }

        var elig = 0;
        var rej = 0;
        for (var i = 0; i < selection.AllAssessments.Count; i++)
        {
            var a = selection.AllAssessments[i];
            _lastAssessments.Add(a);
            if (a.Eligible)
            {
                elig++;
                _cumulativeEligibleCount++;
            }
            else
            {
                rej++;
                _cumulativeRejectedCount++;
                var key = a.RejectionReason ?? "REJECT_UNKNOWN";
                _universeRejectionCounts[key] = _universeRejectionCounts.TryGetValue(key, out var c) ? c + 1 : 1;
            }
        }
        _lastEligibleCount = elig;
        _lastRejectedCount = rej;
    }

    public void RecordShadowEnqueued(ShadowEpisodeCandidate episode, bool admitted, string decisionReason)
    {
        ArgumentNullException.ThrowIfNull(episode);
        _shadowEnqueued++;
        if (admitted) _shadowEnqueuedAccepted++;
        else _shadowEnqueuedRejected++;

        var reasonKey = string.IsNullOrWhiteSpace(decisionReason) ? "UNKNOWN" : decisionReason;
        _shadowReasonCounts[reasonKey] = _shadowReasonCounts.TryGetValue(reasonKey, out var c) ? c + 1 : 1;

        var key = new EpisodeKey(episode.Symbol, episode.Direction, episode.HorizonBars, episode.CreatedBarIndex);
        if (!_pendingAdmittedByKey.ContainsKey(key))
        {
            if (_pendingKeyOrder.Count >= MaxTrackedPendingTags)
            {
                var oldest = _pendingKeyOrder.Dequeue();
                _pendingAdmittedByKey.Remove(oldest);
            }
            _pendingKeyOrder.Enqueue(key);
        }
        _pendingAdmittedByKey[key] = admitted;
    }

    public void RecordShadowMatured(IReadOnlyList<ShadowMaturedOutcome> outcomes)
    {
        if (outcomes is null || outcomes.Count == 0)
            return;

        for (var i = 0; i < outcomes.Count; i++)
        {
            var o = outcomes[i];
            if (!double.IsFinite(o.NetShadowBps))
                continue;
            _shadowMaturedTotal++;
            _shadowMaturedNetSum += o.NetShadowBps;

            var key = new EpisodeKey(o.Symbol, o.Direction, o.HorizonBars, o.CreatedBarIndex);
            if (_pendingAdmittedByKey.Remove(key, out var wasAdmitted))
            {
                if (wasAdmitted)
                {
                    _shadowMaturedAccepted++;
                    _shadowMaturedAcceptedNetSum += o.NetShadowBps;
                }
                else
                {
                    _shadowMaturedRejected++;
                    _shadowMaturedRejectedNetSum += o.NetShadowBps;
                }
            }
        }
    }

    public DynamicUniverseTelemetrySummary BuildDynamicUniverseSummary(bool enabled)
    {
        var sortedReasons = new SortedDictionary<string, int>(_universeRejectionCounts, StringComparer.Ordinal);
        return new DynamicUniverseTelemetrySummary(
            Enabled: enabled,
            TotalEvaluationBatches: _universeBatches,
            LastEligibleCount: _lastEligibleCount,
            LastRejectedCount: _lastRejectedCount,
            CumulativeEligibleCount: _cumulativeEligibleCount,
            CumulativeRejectedCount: _cumulativeRejectedCount,
            LastEquityEur: _lastEquityEur,
            LastContinuousFloorEur: _lastContinuousFloorEur,
            RejectionReasonCounts: sortedReasons,
            LastAssessments: _lastAssessments.ToArray());
    }

    public ShadowCounterfactualTelemetrySummary BuildShadowSummary(ShadowCounterfactualReplay? replay)
    {
        var sortedReasons = new SortedDictionary<string, int>(_shadowReasonCounts, StringComparer.Ordinal);
        return new ShadowCounterfactualTelemetrySummary(
            Enabled: replay is not null,
            EnqueuedEpisodes: _shadowEnqueued,
            EnqueuedAcceptedEpisodes: _shadowEnqueuedAccepted,
            EnqueuedRejectedEpisodes: _shadowEnqueuedRejected,
            PendingEpisodes: replay?.PendingCount ?? 0,
            MaturedEpisodes: replay?.MaturedCount ?? 0,
            EvictedEpisodes: replay?.EvictedCount ?? 0,
            MeanMaturedNetShadowBps: _shadowMaturedTotal > 0 ? _shadowMaturedNetSum / _shadowMaturedTotal : 0d,
            MeanAcceptedNetShadowBps: _shadowMaturedAccepted > 0 ? _shadowMaturedAcceptedNetSum / _shadowMaturedAccepted : 0d,
            MeanRejectedNetShadowBps: _shadowMaturedRejected > 0 ? _shadowMaturedRejectedNetSum / _shadowMaturedRejected : 0d,
            EffectiveObservations: replay?.EffectiveObservations ?? 0d,
            WeightsFinite: replay is null || replay.AreWeightsFinite(),
            EnqueuedByDecisionReason: sortedReasons);
    }

    public CrossMarketTelemetrySummary BuildCrossMarketSummary(CrossMarketIntelligenceEngine? crossMarket)
    {
        var st = crossMarket?.LatestState ?? default;
        return new CrossMarketTelemetrySummary(
            Enabled: crossMarket is not null,
            ClosedTimestampCount: _crossMarketClosedTimestamps,
            LatestTimestampUtcMs: st.TimestampUtcMs,
            ActiveSymbols: st.ActiveSymbols,
            FactorUsd: st.FactorUsd,
            FactorRisk: st.FactorRisk,
            FactorEnergy: st.FactorEnergy,
            GlobalVolatility: st.GlobalVolatility,
            GlobalDispersion: st.GlobalDispersion);
    }
}
