// MXM Phase 1 Native Clean-Slate Core -> Replay Runner.
//
// Wires MhTsrEngine + NativeContinuousRiskAllocator + CashFlowAdjustedPeakEngine into
// a single deterministic, zero-I/O, fail-closed replay & step-session engine supporting both:
//   * OperationalCapitalMode.HistoricalQualification (canonical 300 EUR OWNER_SPEC baseline)
//   * OperationalCapitalMode.LiveOperational (any positive balance, deposit/withdrawal neutral unitized NAV HWM)
//
// Guarantees:
//   * Mandatory broker-bound ObservedMarketPrice (never fabricated; fail-closed if missing/non-positive).
//   * Strict continuous DD < 30% enforcement via NativeContinuousRiskAllocator.FloorGuard.
//   * Bit-exact Core == Replay determinism and stateless stop/restart reconstruction parity.
//   * HARD21 eligibility excludes synthetic END_OF_WINDOW / FLOOR_GUARD_PENDING_AT_END closures.
//   * ZERO LocalStorage, ZERO file I/O, ZERO network; AccessRights.None compatible.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Mxm.Core.CleanSlate;

namespace Mxm.Replay.CleanSlate;

public sealed record CleanSlateReplayBar(
    long TimestampUtcMs,
    string Symbol,
    string AssetClass,
    string Factor,
    string Family,
    decimal Bid,
    decimal Ask,
    decimal High,
    decimal Low,
    decimal EurPerUnitPerPrice,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    decimal MarginPerUnitEur,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal AdverseSlippagePrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    double CostBps,
    decimal? ObservedMarketPrice,
    decimal? Open = null,
    decimal MinimumCommissionEur = 0m,
    decimal SwapPerDayPerUnitEur = 0m);

public sealed record CleanSlateReplayConfig(
    OperationalCapitalMode Mode,
    decimal InitialBalanceEur,
    string Provenance,
    MhTsrConfig? MhTsrConfig = null,
    ContinuousRiskConfig? RiskConfig = null,
    bool RequireMatureSignal = false,
    double MinScoreLowerBound = 0d,
    bool IncludeCausalSwapInSignalCostBps = true,
    bool UsePortfolioCandidateRanking = false,
    CrossMarketConfig? CrossMarketConfig = null,
    ShadowReplayConfig? ShadowReplayConfig = null);

public sealed record CleanSlateReplayDecisionRecord(
    long TimestampUtcMs,
    string Symbol,
    int Horizon,
    int Direction,
    bool Admitted,
    string Reason,
    decimal VolumeUnits,
    decimal EquityEur,
    decimal EffectivePeakEquityEur,
    decimal FloorEur,
    decimal NavPerUnit,
    decimal PeakNavPerUnit,
    decimal DrawdownFraction);

public sealed record CleanSlateReplayClosedCycle(
    long DealId,
    string PositionId,
    string Symbol,
    int Direction,
    decimal VolumeUnits,
    long EntryTimeUtcMs,
    long ExitTimeUtcMs,
    decimal EntryPrice,
    decimal ExitPrice,
    decimal GrossPnlEur,
    decimal TotalCostEur,
    decimal NetPnlEur,
    string ExitReason,
    bool IsHard21Eligible);

public sealed record CleanSlateReplayResult(
    OperationalCapitalMode Mode,
    CashFlowAdjustedPeakSnapshot FinalPeakSnapshot,
    decimal MaxDrawdownFraction,
    decimal FinalEquityEur,
    decimal RealizedNetPnlEur,
    int TotalClosedCycles,
    int Hard21EligibleClosedCycles,
    int FloorGuardTriggeredCount,
    int OpenPositionsAtEnd,
    IReadOnlyList<CleanSlateReplayDecisionRecord> Decisions,
    IReadOnlyList<CleanSlateReplayClosedCycle> ClosedCycles,
    IReadOnlyList<BrokerRealizedDeal> BrokerRealizedDeals,
    string DeterministicDigestSha256);

/// <summary>
/// Pure deterministic Core step session shared identically by Core online stepping and Replay archive execution.
/// </summary>
public sealed class CleanSlateCoreSession
{
    public const string ExitReasonStopLoss = "STOP_LOSS";
    public const string ExitReasonHorizonExit = "HORIZON_EXIT";
    public const string ExitReasonFloorGuard = "FLOOR_GUARD";

    private sealed class OpenPositionState
    {
        public required string Id { get; init; }
        public required string Symbol { get; init; }
        public required string Factor { get; init; }
        public required string Family { get; init; }
        public required int Direction { get; init; }
        public required int HorizonBars { get; init; }
        public required decimal VolumeUnits { get; init; }
        public required long EntryTimeUtcMs { get; init; }
        public required decimal EntryPrice { get; init; }
        public required decimal StopPrice { get; init; }
        public required decimal AdverseSlippagePrice { get; init; }
        public required decimal EurPerUnitPerPrice { get; init; }
        public required decimal GapFractionQ99 { get; init; }
        public required bool CanCrossClose { get; init; }
        public required decimal EntryCostEur { get; init; }
        public required decimal CloseCostEur { get; init; }
        public required decimal MinimumCommissionEur { get; init; }
        public required decimal SwapPerDayPerUnitEur { get; init; }
        public required decimal MarginEur { get; init; }
        public int BarsHeld { get; set; }
    }

    private readonly CleanSlateReplayConfig _config;
    private readonly MhTsrEngine _mhTsr;
    private readonly CrossMarketIntelligenceEngine? _crossMarket;
    private readonly ShadowCounterfactualReplay? _shadowReplay;
    private readonly CashFlowAdjustedPeakEngine _peakEngine;
    private readonly DualModeContinuousRiskAllocator _allocator;
    private readonly Func<CleanSlateReplayBar, MhTsrSignal?, CleanSlateCandidate?>? _candidateOverride;
    private long _stepBarIndex;

    private readonly List<OpenPositionState> _openPositions = new();
    private readonly Dictionary<string, CleanSlateReplayBar> _lastBarBySymbol = new(StringComparer.Ordinal);
    private readonly List<CleanSlateReplayDecisionRecord> _decisions = new();
    private readonly List<CleanSlateReplayClosedCycle> _closedCycles = new();
    private readonly List<BrokerRealizedDeal> _realizedDeals = new();
    private readonly List<(long CloseUnixMs, double NetIr)> _cycleReturns = new();

    private long _lastTimestampUtcMs = long.MinValue;
    private long _nextDealId;
    private long _nextPositionSeq;
    private decimal _maxDrawdownFraction;
    private int _floorGuardTriggeredCount;

    public CleanSlateCoreSession(
        CleanSlateReplayConfig config,
        IReadOnlyList<BrokerCashFlowTransaction>? priorCashFlows = null,
        IReadOnlyList<BrokerRealizedDeal>? priorDeals = null,
        decimal? reconstructedCurrentEquityEur = null,
        Func<CleanSlateReplayBar, MhTsrSignal?, CleanSlateCandidate?>? candidateOverride = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
        _mhTsr = new MhTsrEngine(config.MhTsrConfig);
        _crossMarket = config.CrossMarketConfig is not null ? new CrossMarketIntelligenceEngine(config.CrossMarketConfig) : null;
        _shadowReplay = config.ShadowReplayConfig is not null ? new ShadowCounterfactualReplay(config.ShadowReplayConfig) : null;
        _candidateOverride = candidateOverride;

        var hasPriorHistory = (priorCashFlows is { Count: > 0 }) || (priorDeals is { Count: > 0 });
        if (hasPriorHistory)
        {
            var initialEq = reconstructedCurrentEquityEur ?? ComputeFinalBalance(config.InitialBalanceEur, priorCashFlows, priorDeals);
            _peakEngine = CashFlowAdjustedPeakEngine.Reconstruct(
                config.Mode,
                config.InitialBalanceEur,
                priorCashFlows,
                priorDeals,
                initialEq,
                config.Provenance);
            _nextDealId = ComputeMaxDealId(priorDeals) + 1L;
            if (priorDeals is not null)
                _realizedDeals.AddRange(priorDeals);
        }
        else
        {
            _peakEngine = new CashFlowAdjustedPeakEngine(
                config.Mode,
                config.InitialBalanceEur,
                config.Provenance);
            if (reconstructedCurrentEquityEur.HasValue)
            {
                if (reconstructedCurrentEquityEur.Value <= 0m)
                    throw new ArgumentOutOfRangeException(nameof(reconstructedCurrentEquityEur), "Reconstructed equity must be strictly positive.");
                _peakEngine.ObserveEquity(reconstructedCurrentEquityEur.Value);
            }
            _nextDealId = 1L;
        }

        _allocator = new DualModeContinuousRiskAllocator(_peakEngine, config.RiskConfig);
        _maxDrawdownFraction = _peakEngine.DrawdownFraction;
    }

    public CashFlowAdjustedPeakEngine PeakEngine => _peakEngine;
    public DualModeContinuousRiskAllocator Allocator => _allocator;
    public MhTsrEngine MhTsr => _mhTsr;
    public CrossMarketIntelligenceEngine? CrossMarket => _crossMarket;
    public ShadowCounterfactualReplay? ShadowReplay => _shadowReplay;
    public int OpenPositionCount => _openPositions.Count;
    public decimal MaxDrawdownFraction => _maxDrawdownFraction;

    /// <summary>
    /// Feeds historical closed bars into MhTsrEngine ONLY (used during stateless stop/restart reconstruction
    /// to rebuild causal RLS state from broker bar history without executing historical trades again).
    /// </summary>
    public void WarmupMhTsrFromBarHistory(IReadOnlyList<CleanSlateReplayBar> historicalBars)
    {
        ArgumentNullException.ThrowIfNull(historicalBars);
        if (historicalBars.Count == 0) return;

        long prevTs = long.MinValue;
        int i = 0;
        while (i < historicalBars.Count)
        {
            var ts = historicalBars[i].TimestampUtcMs;
            if (ts <= prevTs)
                throw new ArgumentException($"Historical warmup bars must be strictly ordered by timestamp: {ts} <= {prevTs}.");
            prevTs = ts;

            var slice = new List<MhTsrSymbolBar>();
            var cmSlice = _crossMarket is not null ? new List<CrossMarketBar>() : null;
            while (i < historicalBars.Count && historicalBars[i].TimestampUtcMs == ts)
            {
                var b = historicalBars[i++];
                ValidateBarQuotes(b);
                var mid = (b.Bid + b.Ask) / 2m;
                var financing = BuildFinancingProfile(b, mid);
                slice.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(b.TimestampUtcMs, mid), b.CostBps, financing));
                cmSlice?.Add(new CrossMarketBar(b.Symbol, b.AssetClass, b.TimestampUtcMs, mid));
            }
            if (cmSlice is not null) _crossMarket!.OnTimestampClosed(ts, cmSlice);
            _mhTsr.OnTimestampClosed(ts, slice);
        }
    }

    /// <summary>
    /// Deterministic single-timestamp step: applies cash flows, checks stops/exits/FloorGuard,
    /// updates MhTsrEngine, evaluates candidate admissions via NativeContinuousRiskAllocator.
    /// </summary>
    public void StepTimestamp(
        long timestampUtcMs,
        IReadOnlyList<CleanSlateReplayBar> barsAtTimestamp,
        IReadOnlyList<BrokerCashFlowTransaction>? cashFlowsAtStep = null)
    {
        if (timestampUtcMs < 0L)
            throw new ArgumentOutOfRangeException(nameof(timestampUtcMs), "Timestamp cannot be negative.");
        if (timestampUtcMs <= _lastTimestampUtcMs)
            throw new ArgumentException($"Out-of-order bar timestamp {timestampUtcMs} <= {_lastTimestampUtcMs}.");
        ArgumentNullException.ThrowIfNull(barsAtTimestamp);
        if (barsAtTimestamp.Count == 0)
            throw new ArgumentException("At least one bar is required per timestamp step.", nameof(barsAtTimestamp));

        var barBySymbol = new Dictionary<string, CleanSlateReplayBar>(StringComparer.Ordinal);
        for (var i = 0; i < barsAtTimestamp.Count; i++)
        {
            var b = barsAtTimestamp[i] ?? throw new ArgumentException($"Null bar at index {i}.");
            if (b.TimestampUtcMs != timestampUtcMs)
                throw new ArgumentException($"Bar timestamp {b.TimestampUtcMs} != step timestamp {timestampUtcMs}.");
            ValidateBarQuotes(b);
            if (!barBySymbol.TryAdd(b.Symbol, b))
                throw new ArgumentException($"Duplicate symbol {b.Symbol} at timestamp {timestampUtcMs}.");
            _lastBarBySymbol[b.Symbol] = b;
        }

        // 1. Canonical tie-breaking (MAI-27 R1-B3, identical to CashFlowAdjustedPeakEngine.Reconstruct):
        //    Cash flows strictly BEFORE this timestamp (< timestampUtcMs) apply prior to bar exits;
        //    cash flows at EQUAL timestamp (== timestampUtcMs) apply strictly AFTER realized deal exits at this timestamp.
        List<BrokerCashFlowTransaction>? sameTimestampCashFlows = null;
        if (cashFlowsAtStep is not null)
        {
            for (var i = 0; i < cashFlowsAtStep.Count; i++)
            {
                var cf = cashFlowsAtStep[i] ?? throw new ArgumentException($"Null cash flow at index {i}.");
                if (cf.TimestampUtcMs > timestampUtcMs)
                    throw new ArgumentException($"Cash-flow timestamp {cf.TimestampUtcMs} > step timestamp {timestampUtcMs}.");
                if (cf.TimestampUtcMs == timestampUtcMs)
                {
                    sameTimestampCashFlows ??= new List<BrokerCashFlowTransaction>();
                    sameTimestampCashFlows.Add(cf);
                    continue;
                }
                var floatingAtCf = ComputeTotalFloatingPnlEur(barBySymbol);
                _peakEngine.ApplyCashFlow(cf, floatingAtCf);
                RecordMaxDrawdown();
            }
        }

        // 2. Increment holding bars on all open positions with a bar at this timestamp first (MAI-28 R2-m1)
        //    so intermediate ComputeTotalFloatingPnlEur calls during StopLoss closes see consistent swap accrual.
        for (var i = 0; i < _openPositions.Count; i++)
        {
            if (barBySymbol.ContainsKey(_openPositions[i].Symbol))
                _openPositions[i].BarsHeld++;
        }

        // 2b. Check stop-losses on open positions.
        //     MAI-27 R1-B4: realistic gap-through stop fill clamped to observed bar range / Open;
        //     MAI-28 R2-m2: guard exit fill price strictly > 0 under extreme AdverseSlippagePrice.
        for (var i = _openPositions.Count - 1; i >= 0; i--)
        {
            var pos = _openPositions[i];
            if (!barBySymbol.TryGetValue(pos.Symbol, out var bar))
                continue;

            bool stopHit = pos.Direction > 0
                ? bar.Low <= pos.StopPrice
                : bar.High >= pos.StopPrice;

            if (stopHit)
            {
                decimal fillExit;
                if (pos.Direction > 0)
                {
                    var rawStopFill = bar.Open.HasValue
                        ? (bar.Open.Value <= pos.StopPrice ? bar.Open.Value : Math.Min(pos.StopPrice, bar.High))
                        : Math.Min(pos.StopPrice, bar.High);
                    fillExit = Math.Max(0.00000001m, rawStopFill - pos.AdverseSlippagePrice);
                }
                else
                {
                    var rawStopFill = bar.Open.HasValue
                        ? (bar.Open.Value >= pos.StopPrice ? bar.Open.Value : Math.Max(pos.StopPrice, bar.Low))
                        : Math.Max(pos.StopPrice, bar.Low);
                    fillExit = Math.Max(0.00000001m, rawStopFill + pos.AdverseSlippagePrice);
                }
                ClosePosition(i, timestampUtcMs, fillExit, ExitReasonStopLoss, barBySymbol);
            }
        }

        // 3. Mark-to-market equity observation and continuous FloorGuard check (DD strictly < 30%).
        var currentEquity = ComputeCurrentEquityEur(barBySymbol);
        _allocator.ObserveEquity(currentEquity);
        RecordMaxDrawdown();

        if (_openPositions.Count > 0)
        {
            var exposures = BuildOpenExposures(barBySymbol);
            var toClose = _allocator.FloorGuard(currentEquity, exposures);
            if (toClose.Count > 0)
            {
                _floorGuardTriggeredCount++;
                var closeSet = new HashSet<string>(toClose, StringComparer.Ordinal);
                for (var i = _openPositions.Count - 1; i >= 0; i--)
                {
                    var pos = _openPositions[i];
                    if (!closeSet.Contains(pos.Id))
                        continue;
                    var bar = barBySymbol.TryGetValue(pos.Symbol, out var b) ? b : _lastBarBySymbol[pos.Symbol];
                    var exitPrice = Math.Max(0.00000001m, pos.Direction > 0 ? bar.Bid : bar.Ask);
                    ClosePosition(i, timestampUtcMs, exitPrice, ExitReasonFloorGuard, barBySymbol);
                }
                currentEquity = ComputeCurrentEquityEur(barBySymbol);
                _allocator.ObserveEquity(currentEquity);
                RecordMaxDrawdown();
            }
        }

        // 4. Horizon exits for open positions that reached their ex-ante horizon.
        for (var i = _openPositions.Count - 1; i >= 0; i--)
        {
            var pos = _openPositions[i];
            if (pos.BarsHeld < pos.HorizonBars)
                continue;
            if (!barBySymbol.TryGetValue(pos.Symbol, out var bar))
                continue;
            var exitPrice = pos.Direction > 0 ? bar.Bid : bar.Ask;
            ClosePosition(i, timestampUtcMs, exitPrice, ExitReasonHorizonExit, barBySymbol);
        }

        // 4b. Apply cash flows occurring at this exact timestamp (strictly AFTER realized deals at timestampUtcMs).
        if (sameTimestampCashFlows is not null)
        {
            for (var i = 0; i < sameTimestampCashFlows.Count; i++)
            {
                var cf = sameTimestampCashFlows[i];
                var floatingAtCf = ComputeTotalFloatingPnlEur(barBySymbol);
                _peakEngine.ApplyCashFlow(cf, floatingAtCf);
                RecordMaxDrawdown();
            }
        }

        currentEquity = ComputeCurrentEquityEur(barBySymbol);
        _allocator.ObserveEquity(currentEquity);
        RecordMaxDrawdown();

        // 4c. MAI-28 R2-B1: Re-evaluate FloorGuard immediately after same-timestamp cash flows
        //     so withdrawals can never leave open positions oversized relative to post-withdrawal capital.
        //     Post-cash-flow liquidation deals are marked AfterSameTimestampCashFlows = true to preserve
        //     exact causal Online == Reconstruct parity without synthetic timestamp shifts.
        if (sameTimestampCashFlows is not null && _openPositions.Count > 0)
        {
            var postCfExposures = BuildOpenExposures(barBySymbol);
            var postCfToClose = _allocator.FloorGuard(currentEquity, postCfExposures);
            if (postCfToClose.Count > 0)
            {
                _floorGuardTriggeredCount++;
                var closeSet = new HashSet<string>(postCfToClose, StringComparer.Ordinal);
                for (var i = _openPositions.Count - 1; i >= 0; i--)
                {
                    var pos = _openPositions[i];
                    if (!closeSet.Contains(pos.Id))
                        continue;
                    var bar = barBySymbol.TryGetValue(pos.Symbol, out var b) ? b : _lastBarBySymbol[pos.Symbol];
                    var exitPrice = Math.Max(0.00000001m, pos.Direction > 0 ? bar.Bid : bar.Ask);
                    ClosePosition(i, timestampUtcMs, exitPrice, ExitReasonFloorGuard, barBySymbol, afterSameTimestampCashFlows: true);
                }
                currentEquity = ComputeCurrentEquityEur(barBySymbol);
                _allocator.ObserveEquity(currentEquity);
                RecordMaxDrawdown();
            }
        }

        // 5. Feed closed bars to CrossMarket, ShadowReplay (causal maturity), and MhTsrEngine.
        _stepBarIndex++;
        var mhBars = new List<MhTsrSymbolBar>(barsAtTimestamp.Count);
        var cmBars = _crossMarket is not null ? new List<CrossMarketBar>(barsAtTimestamp.Count) : null;
        var shadowQuotes = _shadowReplay is not null ? new Dictionary<string, ShadowClosedQuote>(StringComparer.Ordinal) : null;
        for (var i = 0; i < barsAtTimestamp.Count; i++)
        {
            var b = barsAtTimestamp[i];
            var mid = (b.Bid + b.Ask) / 2m;
            var financing = BuildFinancingProfile(b, mid);
            mhBars.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(b.TimestampUtcMs, mid), b.CostBps, financing));
            cmBars?.Add(new CrossMarketBar(b.Symbol, b.AssetClass, b.TimestampUtcMs, mid));
            if (shadowQuotes is not null && mid > 0m)
            {
                var spreadBps = (double)((b.Ask - b.Bid) / mid * 10_000m);
                var notionalUnit = mid * b.EurPerUnitPerPrice;
                var commBps = notionalUnit > 0m ? (double)((b.EntryCostPerUnitEur + b.CloseCostPerUnitEur) / notionalUnit * 10_000m) : 0d;
                var swapDailyBps = notionalUnit > 0m && b.SwapPerDayPerUnitEur > 0m ? (double)(b.SwapPerDayPerUnitEur / notionalUnit * 10_000m) : 0d;
                var slippageBps = b.AdverseSlippagePrice > 0m ? (double)(b.AdverseSlippagePrice / mid * 10_000m) : 0d;
                shadowQuotes[b.Symbol] = new ShadowClosedQuote(
                    b.Symbol, mid, Math.Max(0d, spreadBps), Math.Max(0d, commBps),
                    RealizedSwapBps: 0d,
                    RealizedSlippageBps: Math.Max(0d, slippageBps),
                    RealizedSwapBpsPerDay: Math.Max(0d, swapDailyBps));
            }
        }
        if (cmBars is not null) _crossMarket!.OnTimestampClosed(timestampUtcMs, cmBars);
        if (shadowQuotes is not null) _shadowReplay!.OnBarClosed(_stepBarIndex, shadowQuotes);
        var signals = _mhTsr.OnTimestampClosed(timestampUtcMs, mhBars);

        // Select strongest signal per symbol (by ScoreLowerBound, deterministic tie-break on Horizon).
        var bestSignalBySymbol = new Dictionary<string, MhTsrSignal>(StringComparer.Ordinal);
        for (var i = 0; i < signals.Count; i++)
        {
            var s = signals[i];
            if (!bestSignalBySymbol.TryGetValue(s.Symbol, out var existing) ||
                s.ScoreLowerBound > existing.ScoreLowerBound ||
                (s.ScoreLowerBound == existing.ScoreLowerBound && s.Horizon < existing.Horizon))
            {
                bestSignalBySymbol[s.Symbol] = s;
            }
        }

        // 6. Evaluate candidates deterministically in symbol-sorted order.
        var sortedSymbols = new List<string>(barBySymbol.Keys);
        sortedSymbols.Sort(StringComparer.Ordinal);

        var breaker = CleanSlateFamilyCircuitBreaker.Evaluate(timestampUtcMs, _cycleReturns);
        if (_config.UsePortfolioCandidateRanking)
        {
            EvaluateCandidatesWithPortfolioRanking(timestampUtcMs, currentEquity, barBySymbol, signals, breaker);
        }
        else
        {
            for (var i = 0; i < sortedSymbols.Count; i++)
            {
                var sym = sortedSymbols[i];
                if (HasOpenPositionForSymbol(sym))
                    continue;

                var bar = barBySymbol[sym];
                bestSignalBySymbol.TryGetValue(sym, out var sig);

                CleanSlateCandidate? candidate;
                int horizonBars;
                if (_candidateOverride is not null)
                {
                    candidate = _candidateOverride(bar, sig);
                    horizonBars = sig?.Horizon ?? 4;
                }
                else
                {
                    if (sig is null || sig.Direction == 0)
                        continue;
                    if (_config.RequireMatureSignal && !sig.Mature)
                        continue;
                    if (sig.ScoreLowerBound < _config.MinScoreLowerBound)
                        continue;
                    candidate = BuildCandidateFromSignal(bar, sig);
                    horizonBars = sig.Horizon;
                }

                if (candidate is null)
                    continue;

                EnqueueShadowEpisodeIfEnabled(bar, sig, candidate, horizonBars);
                EvaluateAndAdmitCandidate(timestampUtcMs, currentEquity, barBySymbol, sym, bar, candidate, horizonBars, breaker);
            }
        }

        _lastTimestampUtcMs = timestampUtcMs;
    }

    /// <summary>
    /// Applies a trailing cash flow occurring after the final bar timestamp while preserving
    /// mark-to-market floating PnL of any still-open positions and updating MaxDrawdownFraction (MAI-27 R1-M1).
    /// </summary>
    public void ApplyTrailingCashFlow(BrokerCashFlowTransaction cashFlow)
    {
        ArgumentNullException.ThrowIfNull(cashFlow);
        var floatingAtCf = ComputeTotalFloatingPnlEur(_lastBarBySymbol);
        _peakEngine.ApplyCashFlow(cashFlow, floatingAtCf);
        RecordMaxDrawdown();
    }

    public CleanSlateReplayResult BuildResult()
    {
        var finalEquity = ComputeCurrentEquityEur(_lastBarBySymbol);
        if (_peakEngine.IsValid && finalEquity > 0m)
        {
            _peakEngine.ObserveEquity(finalEquity);
            RecordMaxDrawdown();
        }

        var snap = _peakEngine.Snapshot();
        var hard21Count = 0;
        var realizedNet = 0m;
        for (var i = 0; i < _closedCycles.Count; i++)
        {
            var c = _closedCycles[i];
            realizedNet += c.NetPnlEur;
            if (c.IsHard21Eligible) hard21Count++;
        }

        var digest = ComputeDeterministicDigest(snap, _decisions, _closedCycles, _maxDrawdownFraction);
        return new CleanSlateReplayResult(
            Mode: _config.Mode,
            FinalPeakSnapshot: snap,
            MaxDrawdownFraction: _maxDrawdownFraction,
            FinalEquityEur: snap.CurrentEquityEur,
            RealizedNetPnlEur: realizedNet,
            TotalClosedCycles: _closedCycles.Count,
            Hard21EligibleClosedCycles: hard21Count,
            FloorGuardTriggeredCount: _floorGuardTriggeredCount,
            OpenPositionsAtEnd: _openPositions.Count,
            Decisions: _decisions.ToArray(),
            ClosedCycles: _closedCycles.ToArray(),
            BrokerRealizedDeals: _realizedDeals.ToArray(),
            DeterministicDigestSha256: digest);
    }

    private CausalFinancingProfile? BuildFinancingProfile(CleanSlateReplayBar bar, decimal mid)
    {
        if (!_config.IncludeCausalSwapInSignalCostBps || bar.SwapPerDayPerUnitEur <= 0m)
            return null;
        return CausalFinancingCostEstimator.FromAdverseDailySwapPerUnitEur(
            bar.SwapPerDayPerUnitEur, mid, bar.EurPerUnitPerPrice,
            decisionCloseTimeUtcMs: bar.TimestampUtcMs);
    }

    private void EvaluateCandidatesWithPortfolioRanking(
        long timestampUtcMs,
        decimal currentEquity,
        IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol,
        IReadOnlyList<MhTsrSignal> signals,
        CleanSlateBreakerState breaker)
    {
        var openRiskBook = new List<PortfolioRiskExposure>(_openPositions.Count);
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var pos = _openPositions[i];
            var b = barBySymbol.TryGetValue(pos.Symbol, out var cur) ? cur : _lastBarBySymbol[pos.Symbol];
            var stopDist = Math.Abs(pos.EntryPrice - pos.StopPrice);
            var wcl = (double)((Math.Max(stopDist, pos.EntryPrice * pos.GapFractionQ99) + pos.AdverseSlippagePrice) * pos.VolumeUnits * pos.EurPerUnitPerPrice);
            openRiskBook.Add(new PortfolioRiskExposure(pos.Symbol, pos.Direction, wcl));
        }
        var activeDirections = PortfolioCandidateRanker.BuildOpenSymbolDirections(openRiskBook);
        var openSymbolHorizons = new HashSet<(string Symbol, int Horizon)>();
        for (var i = 0; i < _openPositions.Count; i++)
            openSymbolHorizons.Add((_openPositions[i].Symbol, _openPositions[i].HorizonBars));

        var candidateMap = new Dictionary<(string Symbol, int Horizon, int Direction), (CleanSlateReplayBar Bar, MhTsrSignal? Sig, CleanSlateCandidate Candidate)>();
        var rankInputs = new List<PortfolioCandidateInput>();

        if (_candidateOverride is not null)
        {
            var syms = new List<string>(barBySymbol.Keys);
            syms.Sort(StringComparer.Ordinal);
            for (var i = 0; i < syms.Count; i++)
            {
                var bar = barBySymbol[syms[i]];
                var cand = _candidateOverride(bar, null);
                if (cand is null) continue;
                var h = 4;
                var expNet = (double)((cand.ExpectedGrossPerUnitEur - cand.ExpectedCostPerUnitEur) * cand.MinVolumeUnits);
                var wcl = (double)((Math.Max(cand.StopDistancePrice, cand.ReferencePrice * cand.GapFractionQ99) + cand.AdverseSlippagePrice) * cand.MinVolumeUnits * cand.EurPerUnitPerPrice);
                var key = (cand.Symbol, h, cand.Direction);
                if (candidateMap.TryAdd(key, (bar, null, cand)))
                    rankInputs.Add(new PortfolioCandidateInput(cand.Symbol, h, cand.Direction, expNet, wcl, cand.ScoreLowerBound));
            }
        }
        else
        {
            for (var i = 0; i < signals.Count; i++)
            {
                var sig = signals[i];
                if (sig.Direction == 0) continue;
                if (_config.RequireMatureSignal && !sig.Mature) continue;
                if (sig.ScoreLowerBound < _config.MinScoreLowerBound) continue;
                if (!barBySymbol.TryGetValue(sig.Symbol, out var bar)) continue;

                var cand = BuildCandidateFromSignal(bar, sig);
                var estSwap = Math.Max(0m, bar.SwapPerDayPerUnitEur) * (Math.Max(1, sig.Horizon) / 24m);
                var expNet = (double)((cand.ExpectedGrossPerUnitEur - cand.ExpectedCostPerUnitEur - estSwap) * cand.MinVolumeUnits);
                var wcl = (double)((Math.Max(cand.StopDistancePrice, cand.ReferencePrice * cand.GapFractionQ99) + cand.AdverseSlippagePrice) * cand.MinVolumeUnits * cand.EurPerUnitPerPrice);
                var key = (sig.Symbol, sig.Horizon, sig.Direction);
                if (candidateMap.TryAdd(key, (bar, sig, cand)))
                    rankInputs.Add(new PortfolioCandidateInput(sig.Symbol, sig.Horizon, sig.Direction, expNet, wcl, sig.ScoreLowerBound));
            }
        }

        Func<string, string, double>? getCorr = _crossMarket is not null ? _crossMarket.GetCorrelation : null;
        var ranked = PortfolioCandidateRanker.RankCandidates(rankInputs, openRiskBook, getCorr);

        for (var i = 0; i < ranked.Count; i++)
        {
            var item = ranked[i];
            var key = (item.Candidate.Symbol, item.Candidate.HorizonHours, item.Candidate.Direction);
            if (!candidateMap.TryGetValue(key, out var entry)) continue;

            EnqueueShadowEpisodeIfEnabled(entry.Bar, entry.Sig, entry.Candidate, item.Candidate.HorizonHours);

            if (!item.Eligible)
            {
                _decisions.Add(new CleanSlateReplayDecisionRecord(
                    TimestampUtcMs: timestampUtcMs,
                    Symbol: item.Candidate.Symbol,
                    Horizon: item.Candidate.HorizonHours,
                    Direction: item.Candidate.Direction,
                    Admitted: false,
                    Reason: item.Reason,
                    VolumeUnits: 0m,
                    EquityEur: currentEquity,
                    EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                    FloorEur: _peakEngine.FloorEur,
                    NavPerUnit: _peakEngine.NavPerUnit,
                    PeakNavPerUnit: _peakEngine.PeakNavPerUnit,
                    DrawdownFraction: _peakEngine.DrawdownFraction));
                continue;
            }

            if (!PortfolioCandidateRanker.TryValidateSymbolDirection(item.Candidate.Symbol, item.Candidate.Direction, activeDirections, out var dirReject))
            {
                _decisions.Add(new CleanSlateReplayDecisionRecord(
                    TimestampUtcMs: timestampUtcMs,
                    Symbol: item.Candidate.Symbol,
                    Horizon: item.Candidate.HorizonHours,
                    Direction: item.Candidate.Direction,
                    Admitted: false,
                    Reason: dirReject,
                    VolumeUnits: 0m,
                    EquityEur: currentEquity,
                    EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                    FloorEur: _peakEngine.FloorEur,
                    NavPerUnit: _peakEngine.NavPerUnit,
                    PeakNavPerUnit: _peakEngine.PeakNavPerUnit,
                    DrawdownFraction: _peakEngine.DrawdownFraction));
                continue;
            }

            if (openSymbolHorizons.Contains((item.Candidate.Symbol, item.Candidate.HorizonHours)))
            {
                _decisions.Add(new CleanSlateReplayDecisionRecord(
                    TimestampUtcMs: timestampUtcMs,
                    Symbol: item.Candidate.Symbol,
                    Horizon: item.Candidate.HorizonHours,
                    Direction: item.Candidate.Direction,
                    Admitted: false,
                    Reason: "SKIP_ALREADY_OPEN_SYMBOL_HORIZON",
                    VolumeUnits: 0m,
                    EquityEur: currentEquity,
                    EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                    FloorEur: _peakEngine.FloorEur,
                    NavPerUnit: _peakEngine.NavPerUnit,
                    PeakNavPerUnit: _peakEngine.PeakNavPerUnit,
                    DrawdownFraction: _peakEngine.DrawdownFraction));
                continue;
            }

            if (EvaluateAndAdmitCandidate(timestampUtcMs, currentEquity, barBySymbol, item.Candidate.Symbol, entry.Bar, entry.Candidate, item.Candidate.HorizonHours, breaker))
            {
                activeDirections[item.Candidate.Symbol] = item.Candidate.Direction > 0 ? 1 : -1;
                openSymbolHorizons.Add((item.Candidate.Symbol, item.Candidate.HorizonHours));
            }
        }
    }

    private void EnqueueShadowEpisodeIfEnabled(CleanSlateReplayBar bar, MhTsrSignal? sig, CleanSlateCandidate candidate, int horizonBars)
    {
        if (_shadowReplay is null) return;
        var mid = (bar.Bid + bar.Ask) / 2m;
        if (mid <= 0m) return;

        var cm = _crossMarket?.GetSymbolContext(bar.Symbol);
        var muBps = sig?.MuHatBps ?? 0d;
        var costBps = sig?.CostBps ?? bar.CostBps;
        var scoreLb = sig?.ScoreLowerBound ?? candidate.ScoreLowerBound;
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

        _shadowReplay.EnqueueEpisode(new ShadowEpisodeCandidate(
            Symbol: bar.Symbol,
            Direction: candidate.Direction,
            HorizonBars: Math.Max(1, horizonBars),
            EntryPrice: mid,
            ExpectedCostBps: Math.Max(0d, costBps),
            Features: features,
            ExpertPredictionsBps: experts,
            CreatedBarIndex: _stepBarIndex,
            MaturityBarIndex: _stepBarIndex + Math.Max(1, horizonBars),
            CreatedTimestampUtcMs: bar.TimestampUtcMs,
            Financing: BuildFinancingProfile(bar, mid)));
    }

    private bool EvaluateAndAdmitCandidate(
        long timestampUtcMs,
        decimal currentEquity,
        IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol,
        string sym,
        CleanSlateReplayBar bar,
        CleanSlateCandidate candidate,
        int horizonBars,
        CleanSlateBreakerState breaker)
    {
        var openExposures = BuildOpenExposures(barBySymbol);
        decimal usedMargin = 0m;
        for (var m = 0; m < _openPositions.Count; m++) usedMargin += _openPositions[m].MarginEur;
        var estSwapPerUnit = Math.Max(0m, bar.SwapPerDayPerUnitEur) * (Math.Max(1, horizonBars) / 24m);
        var decision = _allocator.Evaluate(
            currentEquity, usedMargin, openExposures, candidate, breaker,
            minimumCommissionEur: bar.MinimumCommissionEur,
            estimatedSwapPerUnitEur: estSwapPerUnit);
        _decisions.Add(new CleanSlateReplayDecisionRecord(
            TimestampUtcMs: timestampUtcMs,
            Symbol: sym,
            Horizon: horizonBars,
            Direction: candidate.Direction,
            Admitted: decision.Admitted,
            Reason: decision.Reason,
            VolumeUnits: decision.VolumeUnits,
            EquityEur: currentEquity,
            EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
            FloorEur: decision.FloorEur,
            NavPerUnit: _peakEngine.NavPerUnit,
            PeakNavPerUnit: _peakEngine.PeakNavPerUnit,
            DrawdownFraction: _peakEngine.DrawdownFraction));

        if (!decision.Admitted || decision.VolumeUnits <= 0m)
            return false;

        var entryPrice = candidate.Direction > 0 ? bar.Ask : bar.Bid;
        var stopPrice = candidate.Direction > 0
            ? entryPrice - candidate.StopDistancePrice
            : entryPrice + candidate.StopDistancePrice;

        _nextPositionSeq++;
        _openPositions.Add(new OpenPositionState
        {
            Id = $"CS-{_nextPositionSeq}",
            Symbol = sym,
            Factor = bar.Factor,
            Family = bar.Family,
            Direction = candidate.Direction,
            HorizonBars = Math.Max(1, horizonBars),
            VolumeUnits = decision.VolumeUnits,
            EntryTimeUtcMs = timestampUtcMs,
            EntryPrice = entryPrice,
            StopPrice = stopPrice,
            AdverseSlippagePrice = bar.AdverseSlippagePrice,
            EurPerUnitPerPrice = bar.EurPerUnitPerPrice,
            GapFractionQ99 = bar.GapFractionQ99,
            CanCrossClose = bar.CanCrossClose,
            EntryCostEur = decision.VolumeUnits * bar.EntryCostPerUnitEur,
            CloseCostEur = decision.VolumeUnits * bar.CloseCostPerUnitEur,
            MinimumCommissionEur = bar.MinimumCommissionEur,
            SwapPerDayPerUnitEur = bar.SwapPerDayPerUnitEur,
            MarginEur = decision.VolumeUnits * bar.MarginPerUnitEur,
            BarsHeld = 0,
        });
        return true;
    }

    private static CleanSlateCandidate BuildCandidateFromSignal(CleanSlateReplayBar bar, MhTsrSignal sig)
    {
        var entryPrice = sig.Direction > 0 ? bar.Ask : bar.Bid;
        var stopFrac = double.IsFinite(sig.StopDistanceFraction) && sig.StopDistanceFraction > 0d
            ? Math.Min(sig.StopDistanceFraction, 0.25d)
            : 0.01d;
        var stopDistance = entryPrice * Convert.ToDecimal(stopFrac);
        var muFrac = double.IsFinite(sig.MuHatBps) ? Math.Abs(sig.MuHatBps) / 10000d : 0d;
        var expectedGrossPerUnit = entryPrice * Convert.ToDecimal(muFrac) * bar.EurPerUnitPerPrice;
        var expectedCostPerUnit = bar.EntryCostPerUnitEur + bar.CloseCostPerUnitEur;
        var sigmaFrac = double.IsFinite(sig.SigmaHorizon) && sig.SigmaHorizon > 0d ? sig.SigmaHorizon : 0.005d;
        var sigmaPerUnit = entryPrice * Convert.ToDecimal(sigmaFrac) * bar.EurPerUnitPerPrice;

        return new CleanSlateCandidate(
            Symbol: bar.Symbol,
            Factor: bar.Factor,
            Family: bar.Family,
            Direction: sig.Direction,
            ReferencePrice: entryPrice,
            StopDistancePrice: stopDistance,
            AdverseSlippagePrice: bar.AdverseSlippagePrice,
            EurPerUnitPerPrice: bar.EurPerUnitPerPrice,
            GapFractionQ99: bar.GapFractionQ99,
            CanCrossClose: bar.CanCrossClose,
            EntryCostPerUnitEur: bar.EntryCostPerUnitEur,
            CloseCostPerUnitEur: bar.CloseCostPerUnitEur,
            ExpectedGrossPerUnitEur: expectedGrossPerUnit,
            ExpectedCostPerUnitEur: expectedCostPerUnit,
            SigmaCyclePerUnitEur: sigmaPerUnit,
            MarginPerUnitEur: bar.MarginPerUnitEur,
            MinVolumeUnits: bar.MinVolumeUnits,
            VolumeStepUnits: bar.VolumeStepUnits,
            MaxVolumeUnits: bar.MaxVolumeUnits,
            ScoreLowerBound: sig.ScoreLowerBound,
            ObservedMarketPrice: bar.ObservedMarketPrice);
    }

    private void ClosePosition(
        int index,
        long exitTimeUtcMs,
        decimal exitPrice,
        string exitReason,
        IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars,
        bool afterSameTimestampCashFlows = false)
    {
        var pos = _openPositions[index];
        _openPositions.RemoveAt(index);

        var grossPnl = pos.Direction * (exitPrice - pos.EntryPrice) * pos.VolumeUnits * pos.EurPerUnitPerPrice;
        var linearComm = pos.EntryCostEur + pos.CloseCostEur;
        var commission = pos.MinimumCommissionEur > linearComm ? pos.MinimumCommissionEur : linearComm;
        var swapCost = pos.VolumeUnits * Math.Max(0m, pos.SwapPerDayPerUnitEur) * (pos.BarsHeld / 24m);
        var totalCost = commission + swapCost;
        var netPnl = grossPnl - totalCost;

        var dealId = _nextDealId++;
        var deal = new BrokerRealizedDeal(
            dealId, exitTimeUtcMs, pos.Symbol, netPnl, AfterSameTimestampCashFlows: afterSameTimestampCashFlows);
        var equityBefore = _peakEngine.CurrentEquityEur;
        // MAI-27 R1-B2: pass exact mark-to-market floating PnL of all remaining open positions so
        // ApplyRealizedDeal updates NAV/Peak/DD from true total equity (never realized-only balance).
        var remainingFloating = ComputeTotalFloatingPnlEur(currentBars);
        _peakEngine.ApplyRealizedDeal(deal, remainingFloating);
        RecordMaxDrawdown();

        _realizedDeals.Add(deal);
        if (equityBefore > 0m)
            _cycleReturns.Add((exitTimeUtcMs, (double)(netPnl / equityBefore)));

        _closedCycles.Add(new CleanSlateReplayClosedCycle(
            DealId: dealId,
            PositionId: pos.Id,
            Symbol: pos.Symbol,
            Direction: pos.Direction,
            VolumeUnits: pos.VolumeUnits,
            EntryTimeUtcMs: pos.EntryTimeUtcMs,
            ExitTimeUtcMs: exitTimeUtcMs,
            EntryPrice: pos.EntryPrice,
            ExitPrice: exitPrice,
            GrossPnlEur: grossPnl,
            TotalCostEur: totalCost,
            NetPnlEur: netPnl,
            ExitReason: exitReason,
            IsHard21Eligible: true));
    }

    private decimal ComputeTotalFloatingPnlEur(IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars)
    {
        decimal floating = 0m;
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var pos = _openPositions[i];
            if (!currentBars.TryGetValue(pos.Symbol, out var bar) &&
                !_lastBarBySymbol.TryGetValue(pos.Symbol, out bar))
                continue;
            var exitPrice = pos.Direction > 0 ? bar.Bid : bar.Ask;
            var gross = pos.Direction * (exitPrice - pos.EntryPrice) * pos.VolumeUnits * pos.EurPerUnitPerPrice;
            var linearComm = pos.EntryCostEur + pos.CloseCostEur;
            var commission = pos.MinimumCommissionEur > linearComm ? pos.MinimumCommissionEur : linearComm;
            var swapCost = pos.VolumeUnits * Math.Max(0m, pos.SwapPerDayPerUnitEur) * (pos.BarsHeld / 24m);
            floating += gross - (commission + swapCost);
        }
        return floating;
    }

    private decimal ComputeCurrentEquityEur(IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars) =>
        _peakEngine.RealizedBalanceEur + ComputeTotalFloatingPnlEur(currentBars);

    private IReadOnlyList<CleanSlateExposure> BuildOpenExposures(IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars)
    {
        if (_openPositions.Count == 0) return Array.Empty<CleanSlateExposure>();
        var list = new List<CleanSlateExposure>(_openPositions.Count);
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var pos = _openPositions[i];
            var bar = currentBars.TryGetValue(pos.Symbol, out var b) ? b : _lastBarBySymbol[pos.Symbol];
            var refPrice = pos.Direction > 0 ? bar.Bid : bar.Ask;
            list.Add(new CleanSlateExposure(
                Id: pos.Id,
                Symbol: pos.Symbol,
                Factor: pos.Factor,
                Family: pos.Family,
                Kind: CleanSlateExposureKind.Held,
                VolumeUnits: pos.VolumeUnits,
                ReferencePrice: refPrice,
                StopPrice: pos.StopPrice,
                AdverseSlippagePrice: pos.AdverseSlippagePrice,
                EurPerUnitPerPrice: pos.EurPerUnitPerPrice,
                GapFractionQ99: pos.GapFractionQ99,
                CanCrossClose: pos.CanCrossClose,
                CloseCostEur: pos.CloseCostEur,
                EntryCostEur: 0m,
                MarginEur: pos.MarginEur,
                ObservedMarketPrice: bar.ObservedMarketPrice));
        }
        return list;
    }

    private bool HasOpenPositionForSymbol(string symbol)
    {
        for (var i = 0; i < _openPositions.Count; i++)
            if (string.Equals(_openPositions[i].Symbol, symbol, StringComparison.Ordinal))
                return true;
        return false;
    }

    private void RecordMaxDrawdown()
    {
        var dd = _peakEngine.DrawdownFraction;
        if (dd > _maxDrawdownFraction) _maxDrawdownFraction = dd;
    }

    private static void ValidateBarQuotes(CleanSlateReplayBar bar)
    {
        if (string.IsNullOrWhiteSpace(bar.Symbol))
            throw new ArgumentException("Bar symbol cannot be blank.");
        if (bar.Bid <= 0m || bar.Ask <= 0m || bar.Ask < bar.Bid)
            throw new ArgumentException($"Invalid Bid/Ask quotes for {bar.Symbol}: Bid={bar.Bid}, Ask={bar.Ask}.");
        if (bar.Low <= 0m || bar.High < bar.Low)
            throw new ArgumentException($"Invalid High/Low quotes for {bar.Symbol}: Low={bar.Low}, High={bar.High}.");
        if (bar.EurPerUnitPerPrice <= 0m)
            throw new ArgumentException($"Invalid EurPerUnitPerPrice for {bar.Symbol}.");
        if (bar.Open.HasValue && (bar.Open.Value < bar.Low || bar.Open.Value > bar.High))
            throw new ArgumentException($"Invalid Open {bar.Open.Value} outside [{bar.Low}, {bar.High}] for {bar.Symbol}.");
        if (bar.MinimumCommissionEur < 0m)
            throw new ArgumentException($"MinimumCommissionEur cannot be negative for {bar.Symbol}.");
        if (bar.SwapPerDayPerUnitEur < 0m)
            throw new ArgumentException($"SwapPerDayPerUnitEur cannot be negative for {bar.Symbol}.");
    }

    private static decimal ComputeFinalBalance(
        decimal initialBalance,
        IReadOnlyList<BrokerCashFlowTransaction>? cashFlows,
        IReadOnlyList<BrokerRealizedDeal>? deals)
    {
        decimal bal = initialBalance;
        if (cashFlows is not null)
            for (var i = 0; i < cashFlows.Count; i++)
                bal += cashFlows[i].SignedDeltaEur;
        if (deals is not null)
            for (var i = 0; i < deals.Count; i++)
                bal += deals[i].NetProfitEur;
        return bal;
    }

    private static long ComputeMaxDealId(IReadOnlyList<BrokerRealizedDeal>? deals)
    {
        long max = 0L;
        if (deals is not null)
            for (var i = 0; i < deals.Count; i++)
                if (deals[i].DealId > max) max = deals[i].DealId;
        return max;
    }

    private static string ComputeDeterministicDigest(
        CashFlowAdjustedPeakSnapshot snap,
        IReadOnlyList<CleanSlateReplayDecisionRecord> decisions,
        IReadOnlyList<CleanSlateReplayClosedCycle> cycles,
        decimal maxDd)
    {
        var ic = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("MODE=").Append((int)snap.Mode)
          .Append("|VALID=").Append(snap.IsValid ? "1" : "0")
          .Append("|EQ=").Append(snap.CurrentEquityEur.ToString("G29", ic))
          .Append("|UNITS=").Append(snap.Units.ToString("G29", ic))
          .Append("|NAV=").Append(snap.NavPerUnit.ToString("G29", ic))
          .Append("|PNAV=").Append(snap.PeakNavPerUnit.ToString("G29", ic))
          .Append("|EPEAK=").Append(snap.EffectivePeakEquityEur.ToString("G29", ic))
          .Append("|DD=").Append(snap.DrawdownFraction.ToString("G29", ic))
          .Append("|MAXDD=").Append(maxDd.ToString("G29", ic))
          .Append("|FLOOR=").Append(snap.FloorEur.ToString("G29", ic))
          .Append((char)10);

        for (var i = 0; i < decisions.Count; i++)
        {
            var d = decisions[i];
            sb.Append("D|").Append(d.TimestampUtcMs)
              .Append('|').Append(d.Symbol)
              .Append('|').Append(d.Direction)
              .Append('|').Append(d.Admitted ? "1" : "0")
              .Append('|').Append(d.Reason)
              .Append('|').Append(d.VolumeUnits.ToString("G29", ic))
              .Append((char)10);
        }

        for (var i = 0; i < cycles.Count; i++)
        {
            var c = cycles[i];
            sb.Append("C|").Append(c.DealId)
              .Append('|').Append(c.Symbol)
              .Append('|').Append(c.Direction)
              .Append('|').Append(c.VolumeUnits.ToString("G29", ic))
              .Append('|').Append(c.NetPnlEur.ToString("G29", ic))
              .Append('|').Append(c.ExitReason)
              .Append('|').Append(c.IsHard21Eligible ? "1" : "0")
              .Append((char)10);
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash);
    }
}

/// <summary>
/// Deterministic archive runner wrapping CleanSlateCoreSession for full Core == Replay parity.
/// </summary>
public static class CleanSlateReplayRunner
{
    public static CleanSlateReplayResult Run(
        CleanSlateReplayConfig config,
        IReadOnlyList<CleanSlateReplayBar> bars,
        IReadOnlyList<BrokerCashFlowTransaction>? scheduledCashFlows = null,
        IReadOnlyList<BrokerCashFlowTransaction>? priorCashFlows = null,
        IReadOnlyList<BrokerRealizedDeal>? priorDeals = null,
        decimal? reconstructedCurrentEquityEur = null,
        Func<CleanSlateReplayBar, MhTsrSignal?, CleanSlateCandidate?>? candidateOverride = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(bars);

        var session = new CleanSlateCoreSession(
            config,
            priorCashFlows,
            priorDeals,
            reconstructedCurrentEquityEur,
            candidateOverride);

        var cfList = scheduledCashFlows ?? Array.Empty<BrokerCashFlowTransaction>();
        // Validate chronological ordering of scheduled cash flows upfront.
        long prevCfTs = long.MinValue;
        for (var i = 0; i < cfList.Count; i++)
        {
            var cf = cfList[i] ?? throw new ArgumentException($"Null scheduled cash flow at index {i}.");
            if (cf.TimestampUtcMs < prevCfTs)
                throw new ArgumentException($"Out-of-order scheduled cash flow at index {i}: {cf.TimestampUtcMs} < {prevCfTs}.");
            prevCfTs = cf.TimestampUtcMs;
        }

        int cfIdx = 0;
        int barIdx = 0;
        while (barIdx < bars.Count)
        {
            var ts = bars[barIdx].TimestampUtcMs;
            var slice = new List<CleanSlateReplayBar>();
            while (barIdx < bars.Count && bars[barIdx].TimestampUtcMs == ts)
                slice.Add(bars[barIdx++]);

            List<BrokerCashFlowTransaction>? stepCashFlows = null;
            while (cfIdx < cfList.Count && cfList[cfIdx].TimestampUtcMs <= ts)
            {
                stepCashFlows ??= new List<BrokerCashFlowTransaction>();
                stepCashFlows.Add(cfList[cfIdx++]);
            }

            session.StepTimestamp(ts, slice, stepCashFlows);
        }

        // Apply any trailing cash flows occurring after the last bar timestamp (preserving open floating PnL, MAI-27 R1-M1).
        while (cfIdx < cfList.Count)
            session.ApplyTrailingCashFlow(cfList[cfIdx++]);

        return session.BuildResult();
    }
}
