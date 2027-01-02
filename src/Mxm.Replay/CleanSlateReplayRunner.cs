// MXM Phase 1 Native Clean-Slate Core -> Replay Runner.
//
// Wires MhTsrEngine (legacy candidate path) + DualModeContinuousRiskAllocator + CashFlowAdjustedPeakEngine and the
// canonical NativeExecutiveAuthority (Track A PR-A2 / A5, shared with Wave2Eval and Mxm.Cloud) into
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
    decimal SwapPerDayPerUnitEur = 0m,
    IReadOnlyList<DynamicLeverageTierSpec>? DynamicLeverageTiers = null,
    decimal? AccountPreciseLeverage = null,
    int RolloverUtcMinute = 1320,
    DayOfWeek TripleSwapWeekday = DayOfWeek.Wednesday,
    bool ChargeSwapAtWeekends = false,
    decimal? AskHigh = null,
    decimal? AskLow = null,
    decimal? AskOpen = null,
    decimal PnlConversionFeeRate = 0m,
    string? QuoteAsset = null,
    bool MarketIsOpened = true,
    int? ValidHistoryBars = null,
    double M5ToH1RealizedVolRatio = double.NaN,
    CausalIntradayM5Snapshot? IntradayM5Snapshot = null,
    // Directional swap carried from the caller (Wave2Eval ObservedDailySwapEur, ExactFractional): SIGNED daily swap in EUR per
    // unit for Long (+1) / Short (-1); negative = cost, positive = credit. Null = not supplied: rotation pricing keeps the
    // worst-case SwapPerDayPerUnitEur x rollover days. Never inferred or invented.
    decimal? DirectionalSwapLongPerUnitEur = null,
    decimal? DirectionalSwapShortPerUnitEur = null);

public sealed record CleanSlateReplayPendingOrder(
    string OrderId,
    string Symbol,
    string Factor,
    string Family,
    int Direction,
    decimal VolumeUnits,
    decimal TargetPrice,
    decimal StopPrice,
    decimal AdverseSlippagePrice,
    decimal EurPerUnitPerPrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal EntryCostEur,
    decimal CloseCostEur,
    decimal MarginEur,
    decimal ObservedMarketPrice);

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
    ShadowReplayConfig? ShadowReplayConfig = null,
    bool ObserveIntrabarFloatingPeak = true,
    bool UseCalendarRolloverSwap = true,
    Func<CleanSlateReplayBar, CleanSlateCandidate, decimal, CleanSlateReplayBar?>? FillTimeQuoteProvider = null,
    DynamicUniverseEligibilityConfig? DynamicUniverseConfig = null,
    bool EnforceDynamicUniverseGate = true,
    CausalCompactAlphaConfig? ExecutiveSignalConfig = null,
    UniversePartitionConfig? UniversePartitionConfig = null,
    ExecutiveSignalMode SignalMode = ExecutiveSignalMode.NativeExecutiveAuthority,
    CausalMacroMicroConfig? MacroMicroConfig = null,
    CausalIntradayStructureConfig? IntradayConfig = null,
    // EXP-C1 Causal Constraint Cleanup (opt-in, default false = byte-identical to main). Same flag as Cloud and Wave2Eval.
    bool ExpC1CausalConstraintCleanup = false)
{
    /// <summary>Wave 1A m3: the minimum commission is enforced per side in EVERY configuration (single Core rule
    /// TrackACostAccounting.EffectiveSideCommissionEur); the former legacy round-trip switch no longer exists.</summary>
    public bool MinimumCommissionPerSide => true;

    /// <summary>
    /// Canonical P0.1+P0.2 strict broker-parity Replay configuration (now the DEFAULT):
    ///   * Intrabar MFE HWM observation enabled (Long Bar.High, Short Bar.Low, live FX)
    ///   * MinimumCommissionEur enforced per side (entry and exit separately)
    ///   * Live FX conversion at mark/exit + calendar rollover swap accounting
    /// </summary>
    public static CleanSlateReplayConfig CreateStrictBrokerParity(
        OperationalCapitalMode mode,
        decimal initialBalanceEur,
        string provenance,
        MhTsrConfig? mhTsrConfig = null,
        ContinuousRiskConfig? riskConfig = null,
        bool requireMatureSignal = false,
        double minScoreLowerBound = 0d,
        bool includeCausalSwapInSignalCostBps = true,
        bool usePortfolioCandidateRanking = false,
        CrossMarketConfig? crossMarketConfig = null,
        ShadowReplayConfig? shadowReplayConfig = null) =>
        new(
            Mode: mode,
            InitialBalanceEur: initialBalanceEur,
            Provenance: provenance,
            MhTsrConfig: mhTsrConfig,
            RiskConfig: riskConfig,
            RequireMatureSignal: requireMatureSignal,
            MinScoreLowerBound: minScoreLowerBound,
            IncludeCausalSwapInSignalCostBps: includeCausalSwapInSignalCostBps,
            UsePortfolioCandidateRanking: usePortfolioCandidateRanking,
            CrossMarketConfig: crossMarketConfig,
            ShadowReplayConfig: shadowReplayConfig,
            ObserveIntrabarFloatingPeak: true,
            UseCalendarRolloverSwap: true);

    /// <summary>
    /// Explicitly isolated test-only legacy synthetic configuration for pre-Val3 synthetic regression
    /// witnesses that assert realized-only Reconstruct parity or 1-second synthetic swap bars (R1-M1).
    /// NEVER use for operational or broker-parity evaluation.
    /// </summary>
    public static CleanSlateReplayConfig CreateSyntheticLegacyTestConfig(
        OperationalCapitalMode mode,
        decimal initialBalanceEur,
        string provenance,
        MhTsrConfig? mhTsrConfig = null,
        ContinuousRiskConfig? riskConfig = null,
        bool requireMatureSignal = false,
        double minScoreLowerBound = 0d,
        bool includeCausalSwapInSignalCostBps = true,
        bool usePortfolioCandidateRanking = false,
        CrossMarketConfig? crossMarketConfig = null,
        ShadowReplayConfig? shadowReplayConfig = null) =>
        new(
            Mode: mode,
            InitialBalanceEur: initialBalanceEur,
            Provenance: provenance,
            MhTsrConfig: mhTsrConfig,
            RiskConfig: riskConfig,
            RequireMatureSignal: requireMatureSignal,
            MinScoreLowerBound: minScoreLowerBound,
            IncludeCausalSwapInSignalCostBps: includeCausalSwapInSignalCostBps,
            UsePortfolioCandidateRanking: usePortfolioCandidateRanking,
            CrossMarketConfig: crossMarketConfig,
            ShadowReplayConfig: shadowReplayConfig,
            ObserveIntrabarFloatingPeak: false,
            UseCalendarRolloverSwap: false,
            EnforceDynamicUniverseGate: false);
}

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
    decimal DrawdownFraction,
    // Wave 1A follow-up (m-N3 / A5): the margin this admitted decision RESERVES = the MarginEur of the position it opens (the same
    // variable); null when not admitted. It is the consumed value, not a separate trace.
    decimal? ReservedMarginEur = null);

public sealed record CleanSlateReplayOpenPositionView(
    string Id,
    string Symbol,
    string Factor,
    int Direction,
    int HorizonBars,
    decimal VolumeUnits,
    long EntryTimeUtcMs,
    decimal EntryPrice,
    decimal StopPrice,
    decimal MarginEur,
    int BarsHeld);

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
    bool IsHard21Eligible,
    // Wave 1A-2: horizon of the order label (MXM/CS/H{h}/...) and σ EUR at entry of the CLOSED units (breaker NET/σ denominator).
    int HorizonBars = 0,
    decimal SigmaEurAtEntry = 0m);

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
    string DeterministicDigestSha256,
    DynamicUniverseTelemetrySummary? DynamicUniverseTelemetry = null,
    ShadowCounterfactualTelemetrySummary? ShadowCounterfactualTelemetry = null,
    CrossMarketTelemetrySummary? CrossMarketTelemetry = null);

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
        public required decimal VolumeUnits { get; set; }
        public required long EntryTimeUtcMs { get; init; }
        public required decimal EntryPrice { get; init; }
        public required decimal StopPrice { get; init; }
        public required decimal AdverseSlippagePrice { get; init; }
        public required decimal EurPerUnitPerPrice { get; init; }
        public required decimal GapFractionQ99 { get; init; }
        public required bool CanCrossClose { get; init; }
        public required decimal EntryCostEur { get; set; }
        public required decimal CloseCostEur { get; set; }
        public required decimal MinimumCommissionEur { get; init; }
        public required decimal SwapPerDayPerUnitEur { get; init; }
        public required decimal MarginEur { get; set; }
        public int RolloverUtcMinute { get; init; } = 1320;
        public DayOfWeek TripleSwapWeekday { get; init; } = DayOfWeek.Wednesday;
        public bool ChargeSwapAtWeekends { get; init; }
        public int BarsHeld { get; set; }
        // Causal HOLD/REDUCE/CLOSE management state (Wave2Eval Position parity fields).
        public double EntryVolatilityBps { get; set; }
        public decimal InitialExpectedEdgeEur { get; set; }
        public decimal BestUnrealizedNetEur { get; set; }
        public decimal RealizedSoFarEur { get; set; }
        // Wave 1A-2: σ_cycle per unit at entry (CleanSlateCandidate.SigmaCyclePerUnitEur, the σ that sized the position).
        public decimal SigmaCyclePerUnitEurAtEntry { get; init; }
    }

    private readonly CleanSlateReplayConfig _config;
    private readonly MhTsrEngine _mhTsr;
    // Track A PR-A2 (A5): single native executive authority shared with Wave2Eval and Mxm.Cloud.
    private readonly NativeExecutiveAuthority _executive;
    private readonly List<ExecutiveDecisionSet> _executiveDecisions = new();
    private readonly List<ExecutiveEmittedCandidate> _executiveEmitted = new();
    // Causal active position management (HOLD/REDUCE/CLOSE), Wave2Eval parity.
    private readonly PendingCloseBook _pendingActiveCloseBook = new();
    private readonly Dictionary<string, double> _ewmaRangeFracBySymbol = new(StringComparer.Ordinal);
    private readonly List<(long TimestampUtcMs, CausalActiveManagementDecision Decision)> _activeManagementDecisions = new();
    private int _activeManagementPendingRegistered;
    private readonly Dictionary<string, long> _pendingActiveDecisionOpenMs = new(StringComparer.Ordinal);
    private int _activeManagementUnexecuted;
    private readonly CrossMarketIntelligenceEngine _crossMarket;
    private readonly ShadowCounterfactualReplay _shadowReplay;
    private readonly DynamicUniverseEligibilityConfig _dynamicUniverseConfig;
    private readonly CleanSlateObservabilityTracker _observability = new();
    private readonly Dictionary<string, int> _observedBarCountBySymbol = new(StringComparer.Ordinal);
    private readonly CashFlowAdjustedPeakEngine _peakEngine;
    private readonly DualModeContinuousRiskAllocator _allocator;
    private readonly Func<CleanSlateReplayBar, MhTsrSignal?, CleanSlateCandidate?>? _candidateOverride;
    private long _stepBarIndex;

    private readonly List<OpenPositionState> _openPositions = new();
    private readonly Dictionary<string, CleanSlateReplayBar> _lastBarBySymbol = new(StringComparer.Ordinal);
    // PR #1279 rotation inputs: causal Wave2Eval gap Q99 per symbol, rebuilt from the closed H1 bars observed so far.
    private readonly Dictionary<string, CleanSlateCausalGapState> _causalGapBySymbol = new(StringComparer.Ordinal);
    private readonly ExpC1GapLayer? _expC1GapLayer;
    private readonly Dictionary<string, string> _causalGapAssetClassBySymbol = new(StringComparer.Ordinal);
    private readonly List<CleanSlateReplayDecisionRecord> _decisions = new();
    private readonly List<CleanSlateReplayClosedCycle> _closedCycles = new();
    private readonly List<BrokerRealizedDeal> _realizedDeals = new();
    private readonly List<(long CloseUnixMs, double NetIr)> _cycleReturns = new();
    /// <summary>Wave 1A-2: family breaker state of the last candidate evaluation (same Core breaker as Cloud).</summary>
    public CleanSlateBreakerState? LastFamilyBreaker { get; private set; }
    /// <summary>Wave 1A-2: the breaker cycle series (close time, realized NET / σ of the closed units), in close order.</summary>
    public IReadOnlyList<(long CloseUnixMs, double NetIr)> FamilyBreakerCycles => _cycleReturns;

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
        _executive = new NativeExecutiveAuthority(config.ExecutiveSignalConfig, config.UniversePartitionConfig, config.MacroMicroConfig, config.IntradayConfig,
            config.ExpC1CausalConstraintCleanup);
        if (!Enum.IsDefined(config.SignalMode))
            throw new ArgumentException("Invalid ExecutiveSignalMode.", nameof(config));
        if (config.UsePortfolioCandidateRanking && config.SignalMode != ExecutiveSignalMode.LegacyMhTsr)
            throw new ArgumentException("UsePortfolioCandidateRanking is a LegacyMhTsr-only path; opt in explicitly.", nameof(config));
        _crossMarket = new CrossMarketIntelligenceEngine(config.CrossMarketConfig ?? new CrossMarketConfig());
        _shadowReplay = new ShadowCounterfactualReplay(config.ShadowReplayConfig ?? new ShadowReplayConfig());
        _dynamicUniverseConfig = config.DynamicUniverseConfig ?? CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig();
        if (config.ExpC1CausalConstraintCleanup)
        {
            _dynamicUniverseConfig = ExpC1CausalConstraintCleanup.ApplyToEligibility(_dynamicUniverseConfig);
            _expC1GapLayer = new ExpC1GapLayer(); // EXP-C1: bounded causal gap window (Bid only), null when OFF
        }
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
    /// <summary>Track A PR-A2 (A5): canonical native executive authority (same contract as Wave2Eval and Mxm.Cloud).</summary>
    public IExecutiveAuthority ExecutiveAuthority => _executive;
    public IReadOnlyList<ExecutiveDecisionSet> ExecutiveDecisions => _executiveDecisions;
    public string ExecutiveDecisionDigest => NativeExecutiveAuthority.ComputeDecisionDigest(_executiveDecisions);
    /// <summary>Executable candidates actually emitted into the allocator (NativeExecutiveAuthority mode).</summary>
    public IReadOnlyList<ExecutiveEmittedCandidate> ExecutiveEmittedCandidates => _executiveEmitted;
    public string ExecutiveEmittedCandidateDigest => ExecutiveOpenBook.ComputeEmittedCandidateDigest(_executiveEmitted);
    public ExecutiveSignalMode SignalMode => _config.SignalMode;
    /// <summary>Causal HOLD/REDUCE/CLOSE decisions (one per evaluated open position per closed bar), in evaluation order.</summary>
    public IReadOnlyList<(long TimestampUtcMs, CausalActiveManagementDecision Decision)> ActiveManagementDecisions => _activeManagementDecisions;
    private readonly List<(long TimestampUtcMs, ActiveManagementBudget Budget)> _activeManagementBudgets = new();
    /// <summary>Wave 1A (audit M2/m4): the Core APM budget actually fed to the manager at each evaluated close (session-level T2 evidence; never read back).</summary>
    public IReadOnlyList<(long TimestampUtcMs, ActiveManagementBudget Budget)> ActiveManagementBudgets => _activeManagementBudgets;
    private readonly List<(CleanSlateCandidate Candidate, decimal WclEur)> _candidateRankWclTrace = new();
    /// <summary>Wave 1A (audit M3c): the minimum-lot candidate WCL actually fed to the portfolio ranker (session-level evidence; never read back).</summary>
    public IReadOnlyList<(CleanSlateCandidate Candidate, decimal WclEur)> CandidateRankWclTrace => _candidateRankWclTrace;
    public const string ExistingNotionalPhaseGate = "GATE";
    public const string ExistingNotionalPhasePostSizing = "POST_SIZING";
    private readonly List<(long TimestampUtcMs, string Symbol, string Phase, decimal NotionalEur)> _existingSymbolNotionalTrace = new();
    /// <summary>Wave 1A (E488): the existing same-symbol notional actually fed to the DynamicUniverse gate and to the post-sizing tiered margin (session-level evidence; never read back).</summary>
    public IReadOnlyList<(long TimestampUtcMs, string Symbol, string Phase, decimal NotionalEur)> ExistingSymbolNotionalTrace => _existingSymbolNotionalTrace;
    // Free margin unică: every dynamic-universe gate evaluation (Core inputs + the pair the gate received), same record as the Cloud adapter.
    private readonly List<CleanSlateGateAccountTrace> _gateAccountTrace = new();
    public IReadOnlyList<CleanSlateGateAccountTrace> GateAccountTrace => _gateAccountTrace;
    public int ActiveManagementPendingRegistered => _activeManagementPendingRegistered;
    /// <summary>PendingClose orders cancelled because no executable bar opened within the Wave2Eval latency window, or no Open price.</summary>
    public int ActiveManagementUnexecuted => _activeManagementUnexecuted;
    /// <summary>Canonical decision bar period of CleanSlate Replay/Wave2Eval (H1).</summary>
    public const long DecisionBarPeriodMs = 3_600_000L;

    /// <summary>
    /// Wave2Eval NextExecutableBar latency window: a close decided at the close of the H1 bar opened at
    /// decisionBarOpenMs fills at the open of the first executable bar in [decisionBarOpen + H1, decisionBarOpen + 2*H1).
    /// </summary>
    public static bool IsWithinWave2FillWindow(long decisionBarOpenMs, long fillBarOpenMs) =>
        fillBarOpenMs >= decisionBarOpenMs + DecisionBarPeriodMs && fillBarOpenMs < decisionBarOpenMs + 2L * DecisionBarPeriodMs;
    /// <summary>Read-only view of the open Replay book (parity checks / Cloud ledger mirroring).</summary>
    public IReadOnlyList<CleanSlateReplayOpenPositionView> OpenPositionViews => _openPositions
        .Select(p => new CleanSlateReplayOpenPositionView(p.Id, p.Symbol, p.Factor, p.Direction, p.HorizonBars, p.VolumeUnits,
            p.EntryTimeUtcMs, p.EntryPrice, p.StopPrice, p.MarginEur, p.BarsHeld))
        .ToList();

    private IReadOnlyCollection<(string Symbol, int HorizonHours)> OpenSymbolHorizons()
    {
        var set = new SortedSet<(string, int)>();
        foreach (var p in _openPositions) set.Add((p.Symbol, p.HorizonBars));
        // IA-CP-m2: a held (pending) entry occupies its (symbol, horizon) exactly like the legacy open entry.
        foreach (var h in _heldEntryFills) set.Add((h.Symbol, h.Position.HorizonBars));
        var list = new List<(string Symbol, int HorizonHours)>(set.Count);
        foreach (var x in set) list.Add(x);
        return list;
    }

    /// <summary>Canonical executive inputs (H1 bar + min-lot economics) from a Replay bar; shared formula with Mxm.Cloud.</summary>
    public static (CausalRlsH1Bar? Bar, ExecutiveInstrumentEconomics Economics) BuildExecutiveInputs(
        CleanSlateReplayBar b, decimal worstStopFraction, bool includeCausalSwap)
    {
        ArgumentNullException.ThrowIfNull(b);
        // R1-M1: the causal swap financing profile reaches the executive authority on every surface.
        var financing = ExecutiveBarAdapter.FinancingFromDailySwap(
            includeCausalSwap, b.SwapPerDayPerUnitEur, b.Bid, b.Ask, b.EurPerUnitPerPrice,
            b.TripleSwapWeekday, b.RolloverUtcMinute, b.TimestampUtcMs, b.ChargeSwapAtWeekends);
        var bar = ExecutiveBarAdapter.FromQuote(b.Symbol, b.TimestampUtcMs, b.Bid, b.Ask, b.High, b.Low, b.Open, b.CostBps, financing, b.M5ToH1RealizedVolRatio, b.IntradayM5Snapshot);
        var econ = ExecutiveInstrumentEconomics.FromQuote(
            b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits, b.MarginPerUnitEur,
            b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice, b.GapFractionQ99, worstStopFraction);
        return (bar, econ);
    }

    /// <summary>EXP-C1 (opt-in) gap layer: bounded causal windows + canonical gap-layer digest; null when the flag is OFF.</summary>
    public ExpC1GapLayer? ExpC1GapLayer => _expC1GapLayer;

    /// <summary>EXP-C1 (opt-in): causal gap profile of a symbol at a decision instant (Core helper shared with Cloud and Wave2Eval).</summary>
    private ExpC1GapProfile ExpC1Gap(string symbol, long decisionMs) =>
        _expC1GapLayer!.Profile(symbol, _lastBarBySymbol.GetValueOrDefault(symbol)?.AssetClass, decisionMs);

    /// <summary>EXP-C1 (opt-in) AUTO-01: warmup feeds the bounded window exactly like StepTimestamp (Bid open/close only).</summary>
    private void ObserveExpC1WarmupGap(CleanSlateReplayBar b) =>
        _expC1GapLayer!.Observe(b.Symbol, b.AssetClass, b.TimestampUtcMs, b.Open, b.Bid);

    /// <summary>EXP-C1 (opt-in): per-symbol inputs, current effective peak and committed margin (open + held entries).</summary>
    private ExecutiveSnapshot WithExpC1Inputs(ExecutiveSnapshot snapshot, IReadOnlyList<CleanSlateReplayBar> bars, long decisionMs)
    {
        var inputs = new Dictionary<string, ExpC1InstrumentInputs>(bars.Count, StringComparer.Ordinal);
        foreach (var b in bars)
            inputs[b.Symbol] = ExpC1CausalConstraintCleanup.BuildInputs(b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits,
                b.MarginPerUnitEur, b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice, ExpC1Gap(b.Symbol, decisionMs));
        decimal used = 0m;
        foreach (var p in _openPositions) used += p.MarginEur;
        foreach (var h in _heldEntryFills) used += h.MarginEur;
        return snapshot with { ExpC1Inputs = inputs, ExpC1PeakEquityEur = _peakEngine.EffectivePeakEquityEur, ExpC1UsedMarginEur = used };
    }

    private (List<CausalRlsH1Bar> Bars, Dictionary<string, ExecutiveInstrumentEconomics> Economics) BuildExecutiveSlice(
        IReadOnlyList<CleanSlateReplayBar> bars)
    {
        var h1 = new List<CausalRlsH1Bar>(bars.Count);
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(bars.Count, StringComparer.Ordinal);
        for (var i = 0; i < bars.Count; i++)
        {
            var (bar, e) = BuildExecutiveInputs(bars[i], _executive.WorstStopFraction, _config.IncludeCausalSwapInSignalCostBps);
            if (bar.HasValue) h1.Add(bar.Value);
            econ[bars[i].Symbol] = e;
        }
        return (h1, econ);
    }
    public CrossMarketIntelligenceEngine CrossMarket => _crossMarket;
    public ShadowCounterfactualReplay ShadowReplay => _shadowReplay;
    public DynamicUniverseEligibilityConfig DynamicUniverseConfig => _dynamicUniverseConfig;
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
            var cmSlice = new List<CrossMarketBar>();
            while (i < historicalBars.Count && historicalBars[i].TimestampUtcMs == ts)
            {
                var b = historicalBars[i++];
                ValidateBarQuotes(b);
                if (_config.ExpC1CausalConstraintCleanup) ObserveExpC1WarmupGap(b); // EXP-C1 AUTO-01: same causal gap history after restart
                var mid = (b.Bid + b.Ask) / 2m;
                _observedBarCountBySymbol[b.Symbol] = _observedBarCountBySymbol.TryGetValue(b.Symbol, out var cnt) ? cnt + 1 : 1;
                var financing = BuildFinancingProfile(b, mid);
                slice.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(b.TimestampUtcMs, mid), b.CostBps, financing));
                cmSlice.Add(new CrossMarketBar(b.Symbol, b.AssetClass, b.TimestampUtcMs, mid));
            }
            if (cmSlice.Count > 0)
            {
                _crossMarket.OnTimestampClosed(ts, cmSlice);
                _observability.RecordCrossMarketClosedTimestamp();
            }
            if (_config.SignalMode == ExecutiveSignalMode.LegacyMhTsr)
                _mhTsr.OnTimestampClosed(ts, slice);
            var execBars = new List<CleanSlateReplayBar>();
            for (var k = i - slice.Count; k < i; k++) execBars.Add(historicalBars[k]);
            _executive.WarmupTimestamp(ts, BuildExecutiveSlice(execBars).Bars);
        }
    }

    /// <summary>
    /// Deterministic single-timestamp step: applies cash flows, checks stops/exits/FloorGuard,
    /// updates MhTsrEngine, evaluates candidate admissions via NativeContinuousRiskAllocator.
    /// </summary>
    public void StepTimestamp(
        long timestampUtcMs,
        IReadOnlyList<CleanSlateReplayBar> barsAtTimestamp,
        IReadOnlyList<BrokerCashFlowTransaction>? cashFlowsAtStep = null,
        IReadOnlyList<CleanSlateReplayPendingOrder>? pendingOrders = null)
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
            if (!_causalGapBySymbol.TryGetValue(b.Symbol, out var gapState))
            {
                gapState = new CleanSlateCausalGapState();
                _causalGapBySymbol[b.Symbol] = gapState;
                _causalGapAssetClassBySymbol[b.Symbol] = CleanSlateCausalGapReserve.NormalizeAssetClass(b.AssetClass, b.Symbol);
            }
            CleanSlateCausalGapReserve.ObserveClosedBar(gapState, b.TimestampUtcMs, b.Open, b.Bid, b.Ask, null, b.AskOpen);
            _expC1GapLayer?.Observe(b.Symbol, b.AssetClass, b.TimestampUtcMs, b.Open, b.Bid); // EXP-C1 (opt-in): Bid-only window
        }
        _expC1GapLayer?.Record(timestampUtcMs, barBySymbol.Values.Select(x => (x.Symbol, (string?)x.AssetClass))); // EXP-C1 gap-layer digest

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
                var floatingAtCf = ComputeTotalFloatingPnlEur(barBySymbol, timestampUtcMs);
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

        // IA-CP-m2: entries decided on the same close as a planned full active CLOSE that is still pending are pending entries
        // until the CLOSE outcome at this open is known (covers a CLOSE registered for that decision).
        HoldEntriesForPendingFullClose();

        // 2a. IA-CP-M2: causal HOLD/REDUCE/CLOSE PendingClose orders decided at the PREVIOUS closed bar fill at THIS bar's
        //     open (Wave2Eval ProcessM5Window step 1b), BEFORE the pessimistic stops of step 3 / Replay step 2b, which
        //     observe the later part of the bar. A stop reached after the open cannot replace a fill executed at the open.
        //     Wave2Eval step 1 (latency horizon exit at the open) precedes step 1b: a position whose ex-ante horizon is
        //     already reached on this bar exits by HORIZON and its pending order is superseded (step 4 below).
        //     IA-PR1279-m1: when the horizon is due on this bar and an active PendingClose is waiting, the horizon exit is
        //     executed HERE at this bar's open (Wave2Eval step 1 at the open, before step 1b and before the stops), not at
        //     the bar close after the stop check. Horizon exits without a pending active order keep the existing step 4 path.
        ExecuteDueHorizonExitsAtOpenForPendingActive(timestampUtcMs, barBySymbol);
        ExecuteDueActiveManagementFills(timestampUtcMs, barBySymbol, horizonDueSupersedes: true);
        // IA-CP-m2: Wave2Eval Phase B2 follows Phase B1. Entries held because a planned active CLOSE was decided on the same
        // close are released (or aborted if that CLOSE is unexecuted) at this open, BEFORE the stops of this bar, so a released
        // entry sees exactly the same bar path as the legacy same-bar entry.
        ReleaseOrAbortHeldEntryFills(timestampUtcMs, barBySymbol);

        // 2b. Check stop-losses on open positions.
        //     MAI-27 R1-B4: realistic gap-through stop fill clamped to observed bar range / Open;
        //     MAI-28 R2-m2: guard exit fill price strictly > 0 under extreme AdverseSlippagePrice.
        for (var i = _openPositions.Count - 1; i >= 0; i--)
        {
            var pos = _openPositions[i];
            if (!barBySymbol.TryGetValue(pos.Symbol, out var bar))
                continue;

            // SEM-M3 (docs/OWNER_SPEC.md:21): Long stops trigger on Bid (bar.Low), Short stops trigger on Ask (AskHigh = HighBid + spread).
            var barSpread = Math.Max(0m, bar.Ask - bar.Bid);
            var bidHigh = bar.High;
            var bidLow = bar.Low;
            var bidOpen = bar.Open;
            var askHigh = bar.AskHigh ?? (bar.High + barSpread);
            var askLow = bar.AskLow ?? (bar.Low + barSpread);
            var askOpen = bar.AskOpen ?? (bar.Open.HasValue ? bar.Open.Value + barSpread : (decimal?)null);

            bool stopHit = pos.Direction > 0
                ? bidLow <= pos.StopPrice
                : askHigh >= pos.StopPrice;

            if (stopHit)
            {
                decimal fillExit;
                if (pos.Direction > 0)
                {
                    var rawStopFill = bidOpen.HasValue
                        ? (bidOpen.Value <= pos.StopPrice ? bidOpen.Value : Math.Min(pos.StopPrice, bidHigh))
                        : Math.Min(pos.StopPrice, bidHigh);
                    fillExit = Math.Max(0.00000001m, rawStopFill - pos.AdverseSlippagePrice);
                }
                else
                {
                    var rawStopFill = askOpen.HasValue
                        ? (askOpen.Value >= pos.StopPrice ? askOpen.Value : Math.Max(pos.StopPrice, askLow))
                        : Math.Max(pos.StopPrice, askLow);
                    fillExit = Math.Max(0.00000001m, rawStopFill + pos.AdverseSlippagePrice);
                }
                ClosePosition(i, timestampUtcMs, fillExit, ExitReasonStopLoss, barBySymbol);
            }
        }

        // 3. P0.1 Intrabar MFE equity observation (IA-1285-M5 simultaneous portfolio peak, live FX) BEFORE close-of-bar
        //    so Replay HWM/DD matches Cloud continuous HWM semantics and never underestimates drawdown.
        if (_config.ObserveIntrabarFloatingPeak && _openPositions.Count > 0)
        {
            var intrabarPeakEquity = ComputeIntrabarPeakEquityEur(barBySymbol, timestampUtcMs);
            if (intrabarPeakEquity > 0m)
            {
                _allocator.ObserveEquity(intrabarPeakEquity);
                RecordMaxDrawdown();
            }
        }

        var currentEquity = ComputeCurrentEquityEur(barBySymbol, timestampUtcMs);
        _allocator.ObserveEquity(currentEquity);
        RecordMaxDrawdown();

        if (_openPositions.Count > 0 || (pendingOrders is not null && pendingOrders.Count > 0))
        {
            var exposures = BuildOpenExposures(barBySymbol, pendingOrders);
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
                currentEquity = ComputeCurrentEquityEur(barBySymbol, timestampUtcMs);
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
                var floatingAtCf = ComputeTotalFloatingPnlEur(barBySymbol, timestampUtcMs);
                _peakEngine.ApplyCashFlow(cf, floatingAtCf);
                RecordMaxDrawdown();
            }
        }

        currentEquity = ComputeCurrentEquityEur(barBySymbol, timestampUtcMs);
        _allocator.ObserveEquity(currentEquity);
        RecordMaxDrawdown();

        // 4c. MAI-28 R2-B1: Re-evaluate FloorGuard immediately after same-timestamp cash flows
        //     so withdrawals can never leave open positions oversized relative to post-withdrawal capital.
        //     Post-cash-flow liquidation deals are marked AfterSameTimestampCashFlows = true to preserve
        //     exact causal Online == Reconstruct parity without synthetic timestamp shifts.
        if (sameTimestampCashFlows is not null && _openPositions.Count > 0)
        {
            var postCfExposures = BuildOpenExposures(barBySymbol, pendingOrders);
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
                currentEquity = ComputeCurrentEquityEur(barBySymbol, timestampUtcMs);
                _allocator.ObserveEquity(currentEquity);
                RecordMaxDrawdown();
            }
        }

        // 4e. Pending active orders whose position disappeared (horizon / FloorGuard / stop) are superseded.
        CancelSupersededActiveManagementOrders();

        // 5. Feed closed bars to CrossMarket, ShadowReplay (causal maturity), and MhTsrEngine.
        _stepBarIndex++;
        var mhBars = new List<MhTsrSymbolBar>(barsAtTimestamp.Count);
        var cmBars = new List<CrossMarketBar>(barsAtTimestamp.Count);
        var shadowQuotes = new Dictionary<string, ShadowClosedQuote>(barsAtTimestamp.Count, StringComparer.Ordinal);
        for (var i = 0; i < barsAtTimestamp.Count; i++)
        {
            var b = barsAtTimestamp[i];
            var mid = (b.Bid + b.Ask) / 2m;
            _observedBarCountBySymbol[b.Symbol] = _observedBarCountBySymbol.TryGetValue(b.Symbol, out var cnt) ? cnt + 1 : 1;
            UpdateCausalRangeEwma(b, mid);
            var financing = BuildFinancingProfile(b, mid);
            mhBars.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(b.TimestampUtcMs, mid), b.CostBps, financing));
            cmBars.Add(new CrossMarketBar(b.Symbol, b.AssetClass, b.TimestampUtcMs, mid));
            var sq = CleanSlateDynamicUniverseGate.BuildShadowClosedQuote(
                b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits,
                b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.MinimumCommissionEur,
                b.SwapPerDayPerUnitEur, b.AdverseSlippagePrice);
            if (sq.HasValue)
                shadowQuotes[b.Symbol] = sq.Value;
        }
        _crossMarket.OnTimestampClosed(timestampUtcMs, cmBars);
        _observability.RecordCrossMarketClosedTimestamp();
        var maturedShadow = _shadowReplay.OnBarClosed(_stepBarIndex, shadowQuotes);
        _observability.RecordShadowMatured(maturedShadow);
        var signals = _config.SignalMode == ExecutiveSignalMode.LegacyMhTsr
            ? _mhTsr.OnTimestampClosed(timestampUtcMs, mhBars)
            : Array.Empty<MhTsrSignal>();
        var execSlice = BuildExecutiveSlice(barsAtTimestamp);
        var execSnapshot = new ExecutiveSnapshot(
            timestampUtcMs, execSlice.Bars, currentEquity, execSlice.Economics, OpenSymbolHorizons());
        if (_config.ExpC1CausalConstraintCleanup) execSnapshot = WithExpC1Inputs(execSnapshot, barsAtTimestamp, timestampUtcMs);
        var execSet = _executive.Decide(execSnapshot);
        _executiveDecisions.Add(execSet);

        // 5b. Causal HOLD/REDUCE/CLOSE on every open position (Wave2Eval R1-M4 in-loop APM), decided on this closed bar.
        //     Decided closes/reductions are only PendingClose until the next bar's fill: margin, risk and direction stay
        //     locked, so they cannot fund new entries decided on this timestamp.
        EvaluateActivePositionManagement(timestampUtcMs, barBySymbol, pendingOrders, execSet, signals, currentEquity);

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
        LastFamilyBreaker = breaker;
        if (_config.UsePortfolioCandidateRanking)
        {
            EvaluateCandidatesWithPortfolioRanking(timestampUtcMs, currentEquity, barBySymbol, pendingOrders, signals, breaker);
        }
        else if (_candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority)
        {
            // Track A PR-A2 (A5 cutover): the native executive authority is the ACTUAL candidate source.
            // Open (symbol, horizon) pairs were already suppressed inside Decide (SKIP_ALREADY_OPEN_SYMBOL_HORIZON).
            foreach (var es in execSet.ExecutableSignals)
            {
                // Wave 1A-2 (W1A2-F2): only a held entry of an EARLIER decision blocks the symbol. Entries decided on THIS close are
                // deduplicated per (symbol, horizon) inside Decide (SKIP_ALREADY_OPEN_SYMBOL_HORIZON, held pairs included), exactly as
                // Wave2Eval pendingFills and the Cloud adapter; a symbol-level skip dropped the second horizon of the same decision
                // only when a full active CLOSE was planned (never in the legacy timing), so Replay held 1 entry where Wave2Eval /
                // Cloud hold (and, on an unexecuted CLOSE, abort) every entry of the decision. Held entries stay in the Held+Pending book.
                if (HasHeldEntryForSymbolFromEarlierDecision(es.Symbol, timestampUtcMs) || HasPendingOrderForSymbol(pendingOrders, es.Symbol) || !barBySymbol.TryGetValue(es.Symbol, out var ebar))
                    continue;
                var ecand = BuildCandidateFromExecutive(ebar, es);
                if (ecand is null)
                    continue;
                _executiveEmitted.Add(new ExecutiveEmittedCandidate(timestampUtcMs, es.HorizonHours, ecand));
                EvaluateAndAdmitCandidate(timestampUtcMs, currentEquity, barBySymbol, pendingOrders, es.Symbol, ebar, null, ecand, es.HorizonHours, breaker);
            }
        }
        else
        {
            for (var i = 0; i < sortedSymbols.Count; i++)
            {
                var sym = sortedSymbols[i];
                if (HasOpenPositionForSymbol(sym) || HasHeldEntryForSymbol(sym) || HasPendingOrderForSymbol(pendingOrders, sym))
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

                EvaluateAndAdmitCandidate(timestampUtcMs, currentEquity, barBySymbol, pendingOrders, sym, bar, sig, candidate, horizonBars, breaker);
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
        var floatingAtCf = ComputeTotalFloatingPnlEur(_lastBarBySymbol, cashFlow.TimestampUtcMs);
        _peakEngine.ApplyCashFlow(cashFlow, floatingAtCf);
        RecordMaxDrawdown();
    }

    private void UpdateCausalRangeEwma(CleanSlateReplayBar b, decimal mid)
    {
        // Wave2Eval: ewma = 0.1 * rangeFrac + 0.9 * prev, seeded with the first observed range fraction.
        if (mid > 0m && b.High >= b.Low)
        {
            var rngFrac = (double)((b.High - b.Low) / mid);
            _ewmaRangeFracBySymbol[b.Symbol] = _ewmaRangeFracBySymbol.TryGetValue(b.Symbol, out var prevRng)
                ? 0.1d * rngFrac + 0.9d * prevRng
                : rngFrac;
        }
    }

    private double CausalEntryVolatilityBps(string symbol) =>
        _ewmaRangeFracBySymbol.TryGetValue(symbol, out var ev) && ev > 0d ? ev * 10_000d : 25d;

    private int FindOpenPositionIndex(string positionId)
    {
        for (var i = 0; i < _openPositions.Count; i++)
            if (string.Equals(_openPositions[i].Id, positionId, StringComparison.Ordinal))
                return i;
        return -1;
    }

    // ---- IA-CP-m2: held entries decided on the same close as a planned active CLOSE ----
    private sealed record HeldEntryFill(OpenPositionState Position, long DecisionOpenMs, int EmittedIndex)
    {
        public string Id => Position.Id;
        public string Symbol => Position.Symbol;
        public decimal MarginEur => Position.MarginEur;
    }

    private readonly List<HeldEntryFill> _heldEntryFills = new();
    private readonly HashSet<long> _fullCloseDecidedAt = new();
    private readonly HashSet<string> _pendingFullCloseIds = new(StringComparer.Ordinal);
    private readonly HashSet<long> _unexecutedFullCloseDecisions = new();
    public int HeldEntryFillsAbortedOnUnexecutedActiveClose { get; private set; }
    public int HeldEntryFillsReleased { get; private set; }

    private bool HasFullActiveCloseDecidedAt(long timestampUtcMs) => _fullCloseDecidedAt.Contains(timestampUtcMs);

    // Candidate digest alignment: an entry abandoned by SKIP_UNEXECUTED_ACTIVE_CLOSE is removed from the emitted candidates,
    // so Replay/Cloud digests only contain entries that were not abandoned. Indices of later held entries are shifted.
    private readonly List<ExecutiveEmittedCandidate> _abortedEmittedCandidates = new();
    public IReadOnlyList<ExecutiveEmittedCandidate> AbortedEmittedCandidates => _abortedEmittedCandidates;

    private void AbortEmittedCandidate(HeldEntryFill h)
    {
        var idx = h.EmittedIndex;
        if (idx < 0 || idx >= _executiveEmitted.Count) return;
        var e = _executiveEmitted[idx];
        if (e.DecisionTimeUtcMs != h.DecisionOpenMs || !string.Equals(e.Candidate.Symbol, h.Symbol, StringComparison.Ordinal)) return;
        _executiveEmitted.RemoveAt(idx);
        _abortedEmittedCandidates.Add(e);
        for (var k = 0; k < _heldEntryFills.Count; k++)
            if (_heldEntryFills[k].EmittedIndex > idx)
                _heldEntryFills[k] = _heldEntryFills[k] with { EmittedIndex = _heldEntryFills[k].EmittedIndex - 1 };
    }

    private void HoldEntriesForPendingFullClose()
    {
        if (_pendingFullCloseIds.Count == 0 || _candidateOverride is not null ||
            _config.SignalMode != ExecutiveSignalMode.NativeExecutiveAuthority || _config.UsePortfolioCandidateRanking) return;
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var p = _openPositions[i];
            if (_pendingFullCloseIds.Contains(p.Id)) continue;
            var planned = _pendingActiveDecisionOpenMs.Any(kv => kv.Value == p.EntryTimeUtcMs && _pendingFullCloseIds.Contains(kv.Key) &&
                _pendingActiveCloseBook.IsPending(kv.Key));
            if (!planned) continue;
            if (_heldEntryFills.Any(h => string.Equals(h.Id, p.Id, StringComparison.Ordinal))) continue;
            var emitted = -1;
            for (var k = _executiveEmitted.Count - 1; k >= 0; k--)
                if (_executiveEmitted[k].DecisionTimeUtcMs == p.EntryTimeUtcMs &&
                    string.Equals(_executiveEmitted[k].Candidate.Symbol, p.Symbol, StringComparison.Ordinal) &&
                    _executiveEmitted[k].HorizonHours == p.HorizonBars) { emitted = k; break; }
            _heldEntryFills.Add(new HeldEntryFill(p, p.EntryTimeUtcMs, emitted));
            _openPositions.RemoveAt(i);
            i--;
        }
    }

    private bool HasHeldEntryForSymbolFromEarlierDecision(string sym, long decisionTimeUtcMs)
    {
        foreach (var h in _heldEntryFills)
            if (string.Equals(h.Symbol, sym, StringComparison.Ordinal) && h.DecisionOpenMs != decisionTimeUtcMs) return true;
        return false;
    }

    private bool HasHeldEntryForSymbol(string sym)
    {
        foreach (var h in _heldEntryFills)
            if (string.Equals(h.Symbol, sym, StringComparison.Ordinal)) return true;
        return false;
    }

    private void ReleaseOrAbortHeldEntryFills(long timestampUtcMs, IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol)
    {
        if (_heldEntryFills.Count == 0) return;
        for (var i = 0; i < _heldEntryFills.Count; i++)
        {
            var h = _heldEntryFills[i];
            if (timestampUtcMs < h.DecisionOpenMs + DecisionBarPeriodMs) continue; // outcome not yet observable
            foreach (var kv in _pendingActiveDecisionOpenMs)
                if (kv.Value == h.DecisionOpenMs && _pendingFullCloseIds.Contains(kv.Key) && FindOpenPositionIndex(kv.Key) < 0)
                    _unexecutedFullCloseDecisions.Add(h.DecisionOpenMs);
            var stillWaiting = _pendingActiveDecisionOpenMs.Any(kv => kv.Value == h.DecisionOpenMs && _pendingFullCloseIds.Contains(kv.Key) &&
                FindOpenPositionIndex(kv.Key) >= 0 && IsWithinWave2FillWindow(h.DecisionOpenMs, timestampUtcMs) &&
                !barBySymbol.ContainsKey(_openPositions[FindOpenPositionIndex(kv.Key)].Symbol));
            if (stillWaiting) continue;
            _heldEntryFills.RemoveAt(i);
            i--;
            if (_unexecutedFullCloseDecisions.Contains(h.DecisionOpenMs))
            {
                HeldEntryFillsAbortedOnUnexecutedActiveClose++;
                AbortEmittedCandidate(h);
                continue;
            }
            // Released: the stored object is exactly the position the legacy same-bar entry created (EntryTime = decision open,
            // BarsHeld = 0 at the decision close), so it is exposed to this bar exactly like the legacy entry.
            var released = h.Position;
            released.BarsHeld = barBySymbol.ContainsKey(released.Symbol) ? 1 : 0;
            _openPositions.Add(released);
            HeldEntryFillsReleased++;
        }
        _ = barBySymbol;
    }

    /// <summary>IA-PR1279-m1: horizon exit at the open of the bar where the horizon is due, for positions with a pending active order.</summary>
    private void ExecuteDueHorizonExitsAtOpenForPendingActive(
        long timestampUtcMs, IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol)
    {
        if (_pendingActiveCloseBook.Count == 0) return;
        for (var i = _openPositions.Count - 1; i >= 0; i--)
        {
            var pos = _openPositions[i];
            if (pos.BarsHeld < pos.HorizonBars) continue;
            if (!_pendingActiveCloseBook.IsPending(pos.Id)) continue;
            if (!_pendingActiveDecisionOpenMs.TryGetValue(pos.Id, out var decisionOpenMs)) continue;
            if (!IsWithinWave2FillWindow(decisionOpenMs, timestampUtcMs)) continue;
            if (!barBySymbol.TryGetValue(pos.Symbol, out var bar) || bar.Ask < bar.Bid || bar.Bid <= 0m) continue;
            if (!bar.Open.HasValue || bar.Open.Value <= 0m) continue; // no observed open: existing close-based horizon path
            var spread = Math.Max(0m, bar.Ask - bar.Bid);
            var askOpen = bar.AskOpen ?? (bar.Open.Value + spread);
            var fill = Math.Max(0.00000001m, pos.Direction > 0 ? bar.Open.Value : askOpen);
            var id = pos.Id;
            ClosePosition(i, timestampUtcMs, fill, ExitReasonHorizonExit, barBySymbol, applyExitSlippageCost: true);
            CancelPendingActive(id);
        }
    }

    private void ExecuteDueActiveManagementFills(
        long timestampUtcMs, IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol, bool horizonDueSupersedes = false)
    {
        if (_pendingActiveCloseBook.Count == 0) return;
        var ids = new List<string>();
        for (var i = 0; i < _openPositions.Count; i++) ids.Add(_openPositions[i].Id);
        foreach (var id in ids)
        {
            if (!_pendingActiveCloseBook.IsPending(id)) continue;
            if (!_pendingActiveDecisionOpenMs.TryGetValue(id, out var decisionOpenMs)) continue;
            var idx = FindOpenPositionIndex(id);
            if (idx < 0) { CancelPendingActive(id); continue; }
            var pos = _openPositions[idx];
            // Not yet at the decision close (the next bar opens at/after decision close): keep pending.
            if (timestampUtcMs < decisionOpenMs + DecisionBarPeriodMs) continue;
            if (!IsWithinWave2FillWindow(decisionOpenMs, timestampUtcMs))
            {
                // Wave2Eval: no executable bar within [closeTime, closeTime + H1) -> unexecuted (never a late fill).
                if (_pendingFullCloseIds.Contains(id)) _unexecutedFullCloseDecisions.Add(decisionOpenMs);
                CancelPendingActive(id);
                _activeManagementUnexecuted++;
                continue;
            }
            if (!barBySymbol.TryGetValue(pos.Symbol, out var bar) || bar.Ask < bar.Bid || bar.Bid <= 0m) continue;
            if (horizonDueSupersedes && pos.BarsHeld >= pos.HorizonBars) continue; // horizon exit at this open wins (Wave2Eval step 1)
            if (!bar.Open.HasValue || bar.Open.Value <= 0m)
            {
                // No observed open price: fail-closed, never substitute the bar close for the next-bar open.
                if (_pendingFullCloseIds.Contains(id)) _unexecutedFullCloseDecisions.Add(decisionOpenMs);
                CancelPendingActive(id);
                _activeManagementUnexecuted++;
                continue;
            }
            var po = _pendingActiveCloseBook.TakeIfDue(id, timestampUtcMs);
            if (po is null) continue;
            _pendingActiveDecisionOpenMs.Remove(id);
            var spread = Math.Max(0m, bar.Ask - bar.Bid);
            // Wave2Eval NextOpenFill(exit): Long exits at BidO, Short exits at AskO (slippage accounted separately as cost).
            var askOpen = bar.AskOpen ?? (bar.Open.Value + spread);
            var fill = Math.Max(0.00000001m, pos.Direction > 0 ? bar.Open.Value : askOpen);
            idx = FindOpenPositionIndex(id);
            if (!po.IsPartial || po.CloseUnits >= pos.VolumeUnits)
                ClosePosition(idx, timestampUtcMs, fill, po.Reason, barBySymbol, applyExitSlippageCost: true);
            else
                ReducePositionPartial(idx, po.CloseUnits, timestampUtcMs, fill, po.Reason, barBySymbol, applyExitSlippageCost: true);
        }
    }

    private void CancelSupersededActiveManagementOrders()
    {
        if (_pendingActiveCloseBook.Count == 0) return;
        foreach (var kv in _pendingActiveDecisionOpenMs.ToList())
            if (FindOpenPositionIndex(kv.Key) < 0 && _pendingActiveCloseBook.IsPending(kv.Key))
            {
                if (_pendingFullCloseIds.Contains(kv.Key)) _unexecutedFullCloseDecisions.Add(kv.Value);
                CancelPendingActive(kv.Key);
            }
    }

    private void CancelPendingActive(string id)
    {
        _pendingActiveCloseBook.Cancel(id);
        _pendingActiveDecisionOpenMs.Remove(id);
        _pendingFullCloseIds.Remove(id);
    }

    /// <summary>Proportional partial reduction (Wave2Eval ReducePartial): realizes the closed fraction, keeps the residual open.</summary>
    private void ReducePositionPartial(
        int index, decimal closeUnits, long exitTimeUtcMs, decimal exitPrice, string exitReason,
        IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars,
        bool applyExitSlippageCost = false)
    {
        var pos = _openPositions[index];
        if (closeUnits <= 0m || closeUnits >= pos.VolumeUnits) return;
        var ratio = closeUnits / pos.VolumeUnits;
        var liveFx = currentBars.TryGetValue(pos.Symbol, out var exitBar) && exitBar.EurPerUnitPerPrice > 0m
            ? exitBar.EurPerUnitPerPrice
            : pos.EurPerUnitPerPrice;
        var grossPnl = pos.Direction * (exitPrice - pos.EntryPrice) * closeUnits * liveFx;
        var fullCommission = ComputeRoundTripCommissionEur(pos);
        var commission = fullCommission * ratio;
        var swapCost = ComputeSwapCostEur(pos, exitTimeUtcMs) * ratio;
        // IA-CP-M1: Wave2Eval ReducePartial subtracts exit slippage as an explicit cost on the closed units.
        var exitSlippage = applyExitSlippageCost ? Math.Max(0m, pos.AdverseSlippagePrice) * closeUnits * liveFx : 0m;
        var totalCost = commission + swapCost + exitSlippage;
        var netPnl = grossPnl - totalCost;

        var dealId = _nextDealId++;
        var deal = new BrokerRealizedDeal(dealId, exitTimeUtcMs, pos.Symbol, netPnl, AfterSameTimestampCashFlows: false);
        pos.VolumeUnits -= closeUnits;
        pos.MarginEur *= (1m - ratio);
        pos.EntryCostEur *= (1m - ratio);
        pos.CloseCostEur *= (1m - ratio);
        pos.InitialExpectedEdgeEur *= (1m - ratio);
        pos.BestUnrealizedNetEur *= (1m - ratio);
        pos.RealizedSoFarEur += netPnl;
        ApplyRealizedDealAtomicStep(deal);
        RecordMaxDrawdown();
        _realizedDeals.Add(deal);
        // Wave 1A-2: breaker input = NET / σ of the CLOSED units (single Core authority, same function as Cloud; Wave2Eval RealizedNetIr).
        var closedSigmaEur = CleanSlateFamilyCircuitBreaker.ClosedUnitsSigmaEur(pos.SigmaCyclePerUnitEurAtEntry, closeUnits);
        _cycleReturns.Add((exitTimeUtcMs, CleanSlateFamilyCircuitBreaker.ClosedCycleNetIr(netPnl, pos.SigmaCyclePerUnitEurAtEntry, closeUnits)));
        _closedCycles.Add(new CleanSlateReplayClosedCycle(
            DealId: dealId,
            PositionId: pos.Id,
            Symbol: pos.Symbol,
            Direction: pos.Direction,
            VolumeUnits: closeUnits,
            EntryTimeUtcMs: pos.EntryTimeUtcMs,
            ExitTimeUtcMs: exitTimeUtcMs,
            EntryPrice: pos.EntryPrice,
            ExitPrice: exitPrice,
            GrossPnlEur: grossPnl,
            TotalCostEur: totalCost,
            NetPnlEur: netPnl,
            ExitReason: exitReason,
            IsHard21Eligible: CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(exitReason, requireNonEmpty: true),
            HorizonBars: pos.HorizonBars,
            SigmaEurAtEntry: closedSigmaEur));
    }

    private void EvaluateActivePositionManagement(
        long timestampUtcMs,
        IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol,
        IReadOnlyList<CleanSlateReplayPendingOrder>? pendingOrders,
        ExecutiveDecisionSet execSet,
        IReadOnlyList<MhTsrSignal> legacySignals,
        decimal currentEquity)
    {
        if (_openPositions.Count == 0 || _candidateOverride is not null) return;
        if (_config.SignalMode != ExecutiveSignalMode.NativeExecutiveAuthority) return;

        // main 5ff3af1f (PR #1276, E14/E180): Wave2Eval feeds executiveSet.ManagementSignals to APM (all causal
        // candidates before the entry-admission filters). Entries and rotation candidates stay on ExecutableSignals.
        IReadOnlyList<CausalRlsSignalCandidate> managementSignals = execSet.ManagementSignals;

        // Wave 1A (E258 / D1 / E461): the APM budget is the allocator's own budget, from the single Core authority:
        // usedRisk = Σ effective Core WCL over the same Held + Pending book the allocator sums, free risk above the
        // pre-trade floor F_t = 0.72 × causal peak, free margin under the 50% margin cap (never E − usedMargin).
        // Audit m4: ONE Core function with the allocator's exact inputs (Held + Pending book incl. margins), identical in Cloud / Wave2Eval.
        var apmBudget = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(_config.RiskConfig, currentEquity,
            _peakEngine.FloorEur != decimal.MaxValue ? _peakEngine.EffectivePeakEquityEur : null, BuildOpenExposures(barBySymbol, pendingOrders), bookComplete: true);
        var freeMargin = apmBudget.FreeMarginEur;
        var freeRisk = apmBudget.FreeRiskBudgetEur;
        _activeManagementBudgets.Add((timestampUtcMs, apmBudget with { FreeMarginEur = freeMargin, FreeRiskBudgetEur = freeRisk })); // exactly what the manager receives

        var competing = BuildCompetingSnapshots(execSet, barBySymbol);

        var ordered = new List<OpenPositionState>(_openPositions);
        ordered.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        foreach (var pos in ordered)
        {
            if (timestampUtcMs <= pos.EntryTimeUtcMs) continue;
            if (!barBySymbol.TryGetValue(pos.Symbol, out var bar) || bar.Ask < bar.Bid || bar.Bid <= 0m) continue;
            if (pos.BarsHeld >= pos.HorizonBars) continue;
            var fx = bar.EurPerUnitPerPrice > 0m ? bar.EurPerUnitPerPrice : pos.EurPerUnitPerPrice;
            var curPx = pos.Direction > 0 ? bar.Bid : bar.Ask;
            var gross = pos.Direction * (curPx - pos.EntryPrice) * pos.VolumeUnits * fx;
            var exitComm = TrackACostAccounting.EffectiveSideCommissionEur(pos.CloseCostEur, pos.MinimumCommissionEur);
            var exitSlip = pos.AdverseSlippagePrice * pos.VolumeUnits * fx;
            var unreal = gross - exitComm - exitSlip;
            if (unreal > pos.BestUnrealizedNetEur) pos.BestUnrealizedNetEur = unreal;
            var riskUsed = apmBudget.RiskOf(pos.Id);
            var curVol = _ewmaRangeFracBySymbol.TryGetValue(pos.Symbol, out var rngF) && rngF > 0d
                ? rngF * 10_000d
                : Math.Max(1d, pos.EntryVolatilityBps);
            var input = new CausalManagedPositionInput(
                PositionId: pos.Id,
                Symbol: pos.Symbol,
                Direction: pos.Direction,
                HorizonBars: pos.HorizonBars,
                BarsHeld: pos.BarsHeld,
                VolumeUnits: pos.VolumeUnits,
                MinVolumeUnits: bar.MinVolumeUnits,
                VolumeStepUnits: bar.VolumeStepUnits,
                EntryPrice: pos.EntryPrice,
                Bid: bar.Bid,
                Ask: bar.Ask,
                EurPerUnitPerPrice: fx,
                UnrealizedNetEur: unreal,
                ExitCommissionEstimateEur: exitComm,
                ExitSlippageEstimateEur: exitSlip,
                MarginUsedEur: pos.MarginEur,
                RiskBudgetUsedEur: riskUsed,
                CurrentVolatilityBps: curVol,
                EntryVolatilityBps: pos.EntryVolatilityBps,
                BestUnrealizedNetEur: pos.BestUnrealizedNetEur,
                InitialExpectedEdgeEur: pos.InitialExpectedEdgeEur,
                RealizedSoFarEur: pos.RealizedSoFarEur);
            var dec = CleanSlateCausalActiveManagement.EvaluatePosition(input, managementSignals, competing, freeMargin, freeRisk);
            var rec = new CausalActiveManagementDecision(pos.Id, pos.Symbol, dec);
            _activeManagementDecisions.Add((timestampUtcMs, rec));
            if (!dec.InputValid || dec.Action == ActivePositionAction.Hold) continue;
            var due = timestampUtcMs + 1L;
            bool registered;
            if (dec.Action == ActivePositionAction.Close)
                registered = _pendingActiveCloseBook.Register(new PendingCloseOrder(pos.Id, pos.Symbol, due, pos.VolumeUnits, false, dec.ExitReason));
            else
                registered = dec.CloseVolume > 0m && dec.CloseVolume < pos.VolumeUnits &&
                    _pendingActiveCloseBook.Register(new PendingCloseOrder(pos.Id, pos.Symbol, due, dec.CloseVolume, true, dec.ExitReason));
            if (registered)
            {
                _activeManagementPendingRegistered++;
                _pendingActiveDecisionOpenMs[pos.Id] = timestampUtcMs;
                if (dec.Action == ActivePositionAction.Close) { _fullCloseDecidedAt.Add(timestampUtcMs); _pendingFullCloseIds.Add(pos.Id); }
            }
        }
        _ = legacySignals;
    }

    /// <summary>Opportunity-rotation candidates from the executive executable signals, priced with the Wave2Eval competing-candidate formula.</summary>
    /// <summary>Wave2Eval GapQ99 of the causal H1 gap history; falls back to the bar reserve only if the symbol was never observed.</summary>
    private decimal RotationGapFractionQ99(string symbol, decimal barGap)
    {
        if (!_causalGapBySymbol.TryGetValue(symbol, out var g)) return barGap;
        // Wave2Eval competing candidates use GapQ99(gaps[sym], assetClass) directly (not the canCross-gated effective reserve).
        return CleanSlateCausalGapReserve.GapQ99(g, _causalGapAssetClassBySymbol.GetValueOrDefault(symbol, string.Empty));
    }

    private List<CompetingCandidateSnapshot> BuildCompetingSnapshots(
        ExecutiveDecisionSet execSet, IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol)
    {
        var list = new List<CompetingCandidateSnapshot>();
        foreach (var es in execSet.ExecutableSignals)
        {
            if (es.Direction == 0 || !barBySymbol.TryGetValue(es.Symbol, out var bar)) continue;
            if (BuildCandidateFromExecutive(bar, es) is null) continue; // same validity gate as before
            var snap = CleanSlateCompetingCandidatePricing.FromBarTerms(new CleanSlateCompetingCandidateInput(
                bar.Symbol, bar.Bid, bar.Ask, bar.EurPerUnitPerPrice, bar.MinVolumeUnits, bar.MarginPerUnitEur,
                bar.EntryCostPerUnitEur, bar.CloseCostPerUnitEur, bar.MinimumCommissionEur,
                CleanSlateCompetingCandidatePricing.Wave2EvalSlippagePrice((bar.Bid + bar.Ask) / 2m), RotationGapFractionQ99(bar.Symbol, bar.GapFractionQ99), bar.SwapPerDayPerUnitEur, bar.RolloverUtcMinute,
                bar.TripleSwapWeekday, bar.ChargeSwapAtWeekends, bar.TimestampUtcMs + DecisionBarPeriodMs,
                bar.DirectionalSwapLongPerUnitEur, bar.DirectionalSwapShortPerUnitEur, bar.Factor), es, _config.RiskConfig);
            if (snap is not null) list.Add(snap);
        }
        return list;
    }

    public CleanSlateReplayResult BuildResult()
    {
        var finalEquity = ComputeCurrentEquityEur(_lastBarBySymbol, _lastTimestampUtcMs > 0 ? _lastTimestampUtcMs : 0L);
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
            DeterministicDigestSha256: digest,
            DynamicUniverseTelemetry: _observability.BuildDynamicUniverseSummary(_config.EnforceDynamicUniverseGate),
            ShadowCounterfactualTelemetry: _observability.BuildShadowSummary(_shadowReplay),
            CrossMarketTelemetry: _observability.BuildCrossMarketSummary(_crossMarket));
    }

    private CausalFinancingProfile? BuildFinancingProfile(CleanSlateReplayBar bar, decimal mid)
    {
        if (!_config.IncludeCausalSwapInSignalCostBps || bar.SwapPerDayPerUnitEur <= 0m)
            return null;
        return CausalFinancingCostEstimator.FromAdverseDailySwapPerUnitEur(
            bar.SwapPerDayPerUnitEur, mid, bar.EurPerUnitPerPrice,
            tripleSwapDayOfWeek: bar.TripleSwapWeekday,
            rolloverHourUtc: Math.Clamp(bar.RolloverUtcMinute / 60, 0, 23),
            decisionCloseTimeUtcMs: bar.TimestampUtcMs,
            chargeWeekends: bar.ChargeSwapAtWeekends);
    }

    /// <summary>Wave 1A (E258, audit M3c): candidate WCL at the minimum lot from the single Core candidate kernel (no local formula).</summary>
    private decimal CandidateMinLotWclEur(CleanSlateCandidate cand) => CandidateMinLotWclEur(_config.RiskConfig, cand);

    /// <summary>Wave 1A (audit M3c): the ranker's candidate WCL at the minimum lot, exposed so Mxm.Checks pins it to a literal oracle (T2-30).</summary>
    public static decimal CandidateMinLotWclEur(ContinuousRiskConfig? riskConfig, CleanSlateCandidate cand) =>
        NativeContinuousRiskAllocator.CandidateWorstCaseLossEur(riskConfig, cand, cand.MinVolumeUnits);

    private void EvaluateCandidatesWithPortfolioRanking(
        long timestampUtcMs,
        decimal currentEquity,
        IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol,
        IReadOnlyList<CleanSlateReplayPendingOrder>? pendingOrders,
        IReadOnlyList<MhTsrSignal> signals,
        CleanSlateBreakerState breaker)
    {
        // Wave 1A (E258): ranker risk book = the allocator's effective Core WCL of the same Held + Pending exposures.
        var openRiskBook = new List<PortfolioRiskExposure>(_openPositions.Count + (pendingOrders?.Count ?? 0));
        var rankWclById = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var ex in BuildOpenExposures(barBySymbol, pendingOrders))
            rankWclById[ex.Id] = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(_config.RiskConfig, ex);
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var pos = _openPositions[i];
            var wcl = (double)rankWclById.GetValueOrDefault(pos.Id);
            openRiskBook.Add(new PortfolioRiskExposure(pos.Symbol, pos.Direction, wcl));
        }
        if (pendingOrders is not null)
        {
            for (var i = 0; i < pendingOrders.Count; i++)
            {
                var p = pendingOrders[i];
                var wcl = (double)rankWclById.GetValueOrDefault(p.OrderId);
                openRiskBook.Add(new PortfolioRiskExposure(p.Symbol, p.Direction, wcl));
            }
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
                var wclEur = CandidateMinLotWclEur(cand);
                _candidateRankWclTrace.Add((cand, wclEur));
                var wcl = (double)wclEur;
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
                if (cand is null) continue;
                // SEM-M3 + P1 swap: Canonical Core causal swap with daily rollover + 3x Wednesday.
                var estSwap = CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
                    bar.SwapPerDayPerUnitEur,
                    timestampUtcMs,
                    Math.Max(1, sig.Horizon),
                    bar.RolloverUtcMinute,
                    bar.TripleSwapWeekday,
                    bar.ChargeSwapAtWeekends);
                var expNet = (double)((cand.ExpectedGrossPerUnitEur - cand.ExpectedCostPerUnitEur - estSwap) * cand.MinVolumeUnits);
                var wclEur = CandidateMinLotWclEur(cand);
                _candidateRankWclTrace.Add((cand, wclEur));
                var wcl = (double)wclEur;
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
                EnqueueShadowEpisode(entry.Bar, entry.Sig, entry.Candidate, item.Candidate.HorizonHours, admitted: false, item.Reason);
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
                EnqueueShadowEpisode(entry.Bar, entry.Sig, entry.Candidate, item.Candidate.HorizonHours, admitted: false, dirReject);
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
                EnqueueShadowEpisode(entry.Bar, entry.Sig, entry.Candidate, item.Candidate.HorizonHours, admitted: false, "SKIP_ALREADY_OPEN_SYMBOL_HORIZON");
                continue;
            }

            if (EvaluateAndAdmitCandidate(timestampUtcMs, currentEquity, barBySymbol, pendingOrders, item.Candidate.Symbol, entry.Bar, entry.Sig, entry.Candidate, item.Candidate.HorizonHours, breaker))
            {
                activeDirections[item.Candidate.Symbol] = item.Candidate.Direction > 0 ? 1 : -1;
                openSymbolHorizons.Add((item.Candidate.Symbol, item.Candidate.HorizonHours));
            }
        }
    }

    private void EnqueueShadowEpisode(
        CleanSlateReplayBar bar,
        MhTsrSignal? sig,
        CleanSlateCandidate candidate,
        int horizonBars,
        bool admitted,
        string decisionReason)
    {
        var mid = (bar.Bid + bar.Ask) / 2m;
        var ep = CleanSlateDynamicUniverseGate.BuildShadowEpisode(
            bar.Symbol, bar.TimestampUtcMs, bar.Bid, bar.Ask, bar.CostBps, sig, candidate,
            horizonBars, _stepBarIndex, _crossMarket, BuildFinancingProfile(bar, mid));
        if (ep is not null && _shadowReplay.EnqueueEpisode(ep))
            _observability.RecordShadowEnqueued(ep, admitted, decisionReason);
    }

    private bool EvaluateAndAdmitCandidate(
        long timestampUtcMs,
        decimal currentEquity,
        IReadOnlyDictionary<string, CleanSlateReplayBar> barBySymbol,
        IReadOnlyList<CleanSlateReplayPendingOrder>? pendingOrders,
        string sym,
        CleanSlateReplayBar bar,
        MhTsrSignal? sig,
        CleanSlateCandidate candidate,
        int horizonBars,
        CleanSlateBreakerState breaker)
    {
        var openExposures = BuildOpenExposures(barBySymbol, pendingOrders);
        decimal usedMargin = 0m;
        // Free margin unică: the gate margins (open positions, then held / pending reservations) are summed by the ONE Core canonical sum.
        var gateMargins = new List<decimal>(_openPositions.Count + _heldEntryFills.Count + 4);
        for (var m = 0; m < _openPositions.Count; m++) { usedMargin += _openPositions[m].MarginEur; gateMargins.Add(_openPositions[m].MarginEur); }
        // broker Account.Margin = margin of the OPEN positions only (held / pending entries are reservations beyond it, as the Cloud ledger
        // reports them).
        var brokerMarginForGate = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);
        // IA-CP-m2: entries held on this same close lock margin exactly as if already open.
        foreach (var h in _heldEntryFills)
        {
            usedMargin += h.MarginEur;
            gateMargins.Add(h.MarginEur);
        }

        // SEM-M5: Active fail-closed DynamicUniverseEligibilityEngine gate BEFORE candidate admission
        // using real dynamic capital (currentEquity / EffectivePeak — ZERO hardcoded 300m).
        if (_config.EnforceDynamicUniverseGate)
        {
            if (pendingOrders is not null)
            {
                for (var po = 0; po < pendingOrders.Count; po++)
                    gateMargins.Add(pendingOrders[po].MarginEur);
            }
            var committedMarginForGate = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);
            // Wave 1A (E488): same-symbol notional on the SINGLE Core basis (same book, same function as the post-sizing check).
            var existingSymNotionalEur = CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(openExposures, sym);
            _existingSymbolNotionalTrace.Add((timestampUtcMs, sym, ExistingNotionalPhaseGate, existingSymNotionalEur));
            var observedBars = _observedBarCountBySymbol.TryGetValue(sym, out var ob) ? ob : 1;
            var uniSpec = CleanSlateDynamicUniverseGate.BuildSymbolSpec(
                symbol: sym,
                factor: bar.Factor,
                bid: bar.Bid,
                ask: bar.Ask,
                eurPerUnitPerPrice: bar.EurPerUnitPerPrice,
                minVolumeUnits: bar.MinVolumeUnits,
                volumeStepUnits: bar.VolumeStepUnits,
                maxVolumeUnits: bar.MaxVolumeUnits,
                marginPerUnitEur: bar.MarginPerUnitEur,
                entryCostPerUnitEur: bar.EntryCostPerUnitEur,
                closeCostPerUnitEur: bar.CloseCostPerUnitEur,
                minimumCommissionPerSideEur: bar.MinimumCommissionEur,
                pnlConversionFeeRate: bar.PnlConversionFeeRate,
                accountPreciseLeverage: bar.AccountPreciseLeverage,
                dynamicLeverageTiers: bar.DynamicLeverageTiers,
                swapPerDayPerUnitEur: bar.SwapPerDayPerUnitEur,
                rolloverUtcMinute: bar.RolloverUtcMinute,
                tripleSwapWeekday: bar.TripleSwapWeekday,
                chargeSwapAtWeekends: bar.ChargeSwapAtWeekends,
                canCrossClose: bar.CanCrossClose,
                marketIsOpened: bar.MarketIsOpened,
                validHistoryBars: bar.ValidHistoryBars ?? observedBars,
                timestampUtcMs: timestampUtcMs,
                adverseSlippagePrice: bar.AdverseSlippagePrice,
                gapFractionQ99: _config.ExpC1CausalConstraintCleanup
                    ? ExpC1Gap(sym, timestampUtcMs).Fraction(timestampUtcMs, Math.Max(1, horizonBars))
                    : bar.GapFractionQ99,
                quoteAsset: bar.QuoteAsset,
                candidate: candidate,
                signal: sig,
                horizonHours: Math.Max(1, horizonBars),
                existingSymbolNotionalEur: existingSymNotionalEur);

            var gateOutcome = CleanSlateDynamicUniverseGate.EvaluateCandidateGate(
                currentEquityEur: currentEquity,
                peakEquityEur: _peakEngine.EffectivePeakEquityEur,
                // Free margin unică: broker-side inputs only (Margin = open positions; no broker FreeMargin in Replay -> Core derives
                // E − Margin; committed = open + held + pending). Replay computes NO Free/Used pair (pinned by lint D1-GATE-MARGIN, F-14).
                brokerMarginEur: brokerMarginForGate,
                brokerFreeMarginEur: null,
                committedMarginEur: committedMarginForGate,
                asOfUtcMs: timestampUtcMs,
                spec: uniSpec,
                config: _dynamicUniverseConfig,
                crossMarket: _crossMarket);
            _observability.RecordDynamicUniverseBatch(gateOutcome.Selection);
            _gateAccountTrace.Add(gateOutcome.GateAccount);

            if (!gateOutcome.Eligible)
            {
                var rejReason = gateOutcome.RejectionReason ?? (CleanSlateDynamicUniverseGate.RejectionReasonPrefix + "REJECT_UNIVERSE_INELIGIBLE");
                _decisions.Add(new CleanSlateReplayDecisionRecord(
                    TimestampUtcMs: timestampUtcMs,
                    Symbol: sym,
                    Horizon: horizonBars,
                    Direction: candidate.Direction,
                    Admitted: false,
                    Reason: rejReason,
                    VolumeUnits: 0m,
                    EquityEur: currentEquity,
                    EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                    FloorEur: _peakEngine.FloorEur,
                    NavPerUnit: _peakEngine.NavPerUnit,
                    PeakNavPerUnit: _peakEngine.PeakNavPerUnit,
                    DrawdownFraction: _peakEngine.DrawdownFraction));
                EnqueueShadowEpisode(bar, sig, candidate, horizonBars, admitted: false, rejReason);
                return false;
            }
        }
        // SEM-M3 + P1 swap: Canonical Core causal swap with daily rollover + 3x Wednesday.
        var estSwapPerUnit = CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
            bar.SwapPerDayPerUnitEur,
            timestampUtcMs,
            Math.Max(1, horizonBars),
            bar.RolloverUtcMinute,
            bar.TripleSwapWeekday,
            bar.ChargeSwapAtWeekends);
        var decision = _allocator.Evaluate(
            currentEquity, usedMargin, openExposures, candidate, breaker,
            minimumCommissionEur: bar.MinimumCommissionEur,
            estimatedSwapPerUnitEur: estSwapPerUnit);

        decimal? verifiedPostSizingMargin = null;
        if (decision.Admitted && decision.VolumeUnits > 0m &&
            bar.DynamicLeverageTiers is { Count: > 0 } &&
            bar.AccountPreciseLeverage is > 0m)
        {
            decimal pendingMargin = 0m;
            if (pendingOrders is not null)
            {
                for (var p = 0; p < pendingOrders.Count; p++)
                    pendingMargin += pendingOrders[p].MarginEur;
            }
            var committedMargin = usedMargin + pendingMargin;
            var freeMargin = Math.Max(0m, currentEquity - committedMargin);
            var refPrice = candidate.Direction > 0 ? bar.Ask : bar.Bid;
            // Wave 1A (E488): the SAME basis as the DynamicUniverse gate of this step (one Core function over the same book).
            var existingSymNotionalEur = CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(openExposures, sym);
            _existingSymbolNotionalTrace.Add((timestampUtcMs, sym, ExistingNotionalPhasePostSizing, existingSymNotionalEur));
            var postCheck = CleanSlateSignalCandidateBuilder.VerifyPostSizingMargin(
                decision,
                currentEquity,
                committedMargin,
                freeMargin,
                NativeContinuousRiskAllocator.MarginCapFraction,
                // Wave 1A follow-up m-N2: the ONE Core order-margin basis shared with the Cloud adapter (no broker estimate in Replay).
                vol => CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(
                    vol, refPrice, bar.EurPerUnitPerPrice, bar.DynamicLeverageTiers, bar.AccountPreciseLeverage, existingSymNotionalEur,
                    brokerEstimatedMarginEur: null, brokerEstimateSupplied: false));
            if (!postCheck.Passed)
            {
                decision = decision with
                {
                    Admitted = false,
                    Reason = postCheck.RejectionReason ?? "REJECT_POST_SIZING_DYNAMIC_LEVERAGE_MARGIN",
                    VolumeUnits = 0m,
                };
            }
            else
            {
                verifiedPostSizingMargin = postCheck.VerifiedMarginEur;
            }
        }

        var decisionEntryPrice = candidate.Direction > 0 ? bar.Ask : bar.Bid;
        var entryPrice = decisionEntryPrice;
        var stopPrice = candidate.Direction > 0
            ? decisionEntryPrice - candidate.StopDistancePrice
            : decisionEntryPrice + candidate.StopDistancePrice;
        var fillBar = bar;

        // SEM-M4 (docs/OWNER_SPEC.md:119): Deterministic post-decision / pre-fill revalidation.
        if (decision.Admitted && decision.VolumeUnits > 0m && _config.FillTimeQuoteProvider is not null)
        {
            var suppliedFillBar = _config.FillTimeQuoteProvider(bar, candidate, decision.VolumeUnits);
            if (suppliedFillBar is null)
            {
                decision = decision with
                {
                    Admitted = false,
                    Reason = CleanSlateFillRevalidator.ReasonInvalidQuote,
                    VolumeUnits = 0m,
                };
            }
            else
            {
                fillBar = suppliedFillBar;
                decimal pendingMargin = 0m;
                if (pendingOrders is not null)
                {
                    for (var po = 0; po < pendingOrders.Count; po++)
                        pendingMargin += pendingOrders[po].MarginEur;
                }
                var committedMargin = usedMargin + pendingMargin;
                var freeMargin = Math.Max(0m, currentEquity - committedMargin);
                var reqMargin = verifiedPostSizingMargin ?? (decision.VolumeUnits * fillBar.MarginPerUnitEur);
                var taxonomy = PepperstoneSymbolTaxonomy.Classify(sym, fillBar.QuoteAsset ?? bar.QuoteAsset);
                var revalReq = new CleanSlateFillRevalidationRequest(
                    Symbol: sym,
                    Factor: bar.Factor,
                    Direction: candidate.Direction,
                    VolumeUnits: decision.VolumeUnits,
                    DecisionEntryPrice: decisionEntryPrice,
                    StopPrice: stopPrice,
                    DecisionSpreadPrice: Math.Max(0m, bar.Ask - bar.Bid),
                    CurrentBid: fillBar.Bid,
                    CurrentAsk: fillBar.Ask,
                    EurPerUnitPerPrice: fillBar.EurPerUnitPerPrice,
                    AdverseSlippagePrice: fillBar.AdverseSlippagePrice,
                    GapFractionQ99: fillBar.GapFractionQ99,
                    CanCrossClose: fillBar.CanCrossClose,
                    EntryCostPerUnitEur: fillBar.EntryCostPerUnitEur,
                    CloseCostPerUnitEur: fillBar.CloseCostPerUnitEur,
                    MinimumCommissionEur: fillBar.MinimumCommissionEur,
                    EstimatedSwapPerUnitEur: CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
                        fillBar.SwapPerDayPerUnitEur,
                        timestampUtcMs,
                        Math.Max(1, horizonBars),
                        fillBar.RolloverUtcMinute,
                        fillBar.TripleSwapWeekday,
                        fillBar.ChargeSwapAtWeekends),
                    PnlConversionFeeRate: fillBar.PnlConversionFeeRate,
                    IsEurQuoted: taxonomy.IsEurQuoted,
                    ExpectedGrossPerUnitEur: candidate.ExpectedGrossPerUnitEur,
                    CurrentEquityEur: currentEquity,
                    EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                    CurrentUsedMarginEur: committedMargin,
                    CurrentFreeMarginEur: freeMargin,
                    RequiredMarginForOrderEur: reqMargin,
                    HeldPendingWorstCaseEur: decision.HeldPendingWorstCaseEur,
                    // Wave 1A B1 + follow-up M-N1: the consumed factor WCL comes ONLY from the Core fill-book authority (effective WCL).
                    ExistingFactorWorstCaseEur: CleanSlateFillBookRisk.ExistingFactorWorstCaseEur(_config.RiskConfig, openExposures, bar.Factor),
                    RiskConfig: _config.RiskConfig);
                var reval = CleanSlateFillRevalidator.Validate(revalReq);
                if (!reval.Passed)
                {
                    decision = decision with
                    {
                        Admitted = false,
                        Reason = reval.Reason,
                        VolumeUnits = 0m,
                    };
                }
                else
                {
                    entryPrice = reval.ExecutableFillPrice;
                }
            }
        }

        decimal? reservedMarginEur = decision.Admitted && decision.VolumeUnits > 0m
            ? verifiedPostSizingMargin ?? (decision.VolumeUnits * fillBar.MarginPerUnitEur)
            : null;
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
            DrawdownFraction: _peakEngine.DrawdownFraction,
            ReservedMarginEur: reservedMarginEur));

        EnqueueShadowEpisode(fillBar, sig, candidate, horizonBars, decision.Admitted, decision.Reason);

        if (!decision.Admitted || decision.VolumeUnits <= 0m)
            return false;

        _nextPositionSeq++;
        // R1-M4: Record position using updated fillBar costs, margin, FX, and swap schedule (never stale decision bar).
        _openPositions.Add(new OpenPositionState
        {
            Id = $"CS-{_nextPositionSeq}",
            Symbol = sym,
            Factor = fillBar.Factor,
            Family = fillBar.Family,
            Direction = candidate.Direction,
            HorizonBars = Math.Max(1, horizonBars),
            VolumeUnits = decision.VolumeUnits,
            EntryTimeUtcMs = timestampUtcMs,
            EntryPrice = entryPrice,
            StopPrice = stopPrice,
            AdverseSlippagePrice = fillBar.AdverseSlippagePrice,
            EurPerUnitPerPrice = fillBar.EurPerUnitPerPrice,
            GapFractionQ99 = fillBar.GapFractionQ99,
            CanCrossClose = fillBar.CanCrossClose,
            EntryCostEur = decision.VolumeUnits * fillBar.EntryCostPerUnitEur,
            CloseCostEur = decision.VolumeUnits * fillBar.CloseCostPerUnitEur,
            MinimumCommissionEur = fillBar.MinimumCommissionEur,
            SwapPerDayPerUnitEur = fillBar.SwapPerDayPerUnitEur,
            MarginEur = reservedMarginEur ?? 0m, // admitted here, so never null (single consumed value)
            RolloverUtcMinute = fillBar.RolloverUtcMinute,
            TripleSwapWeekday = fillBar.TripleSwapWeekday,
            ChargeSwapAtWeekends = fillBar.ChargeSwapAtWeekends,
            BarsHeld = 0,
            EntryVolatilityBps = CausalEntryVolatilityBps(sym),
            InitialExpectedEdgeEur = Math.Max(0m, (candidate.ExpectedGrossPerUnitEur - candidate.ExpectedCostPerUnitEur) * decision.VolumeUnits),
            BestUnrealizedNetEur = 0m,
            SigmaCyclePerUnitEurAtEntry = candidate.SigmaCyclePerUnitEur,
        });
        if (_candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority &&
            !_config.UsePortfolioCandidateRanking && HasFullActiveCloseDecidedAt(timestampUtcMs))
        {
            // IA-CP-m2: a planned active CLOSE decided at this close may fail to execute at the next open. Only entries decided
            // on the same close wait (as pending entries) until that outcome is known; every other entry keeps the legacy timing.
            // The held object is exactly the position the legacy same-bar entry created.
            var legacy = _openPositions[^1];
            _openPositions.RemoveAt(_openPositions.Count - 1);
            _heldEntryFills.Add(new HeldEntryFill(legacy, timestampUtcMs, _executiveEmitted.Count - 1));
        }
        return true;
    }

    /// <summary>Exact executive candidate for a Replay bar (shared Core builder; also used by parity checks).</summary>
    public static CleanSlateCandidate? BuildCandidateFromExecutive(CleanSlateReplayBar bar, CausalRlsSignalCandidate sig) =>
        CleanSlateSignalCandidateBuilder.BuildCandidateFromExecutive(ToCandidateMarketInput(bar), sig);

    private static CleanSlateCandidate? BuildCandidateFromSignal(CleanSlateReplayBar bar, MhTsrSignal sig) =>
        CleanSlateSignalCandidateBuilder.BuildCandidateFromSignal(ToCandidateMarketInput(bar), sig);

    private static CleanSlateCandidateMarketInput ToCandidateMarketInput(CleanSlateReplayBar bar)
    {
        return new CleanSlateCandidateMarketInput(
            Symbol: bar.Symbol,
            Factor: bar.Factor,
            Family: bar.Family,
            Bid: bar.Bid,
            Ask: bar.Ask,
            EurPerUnitPerPrice: bar.EurPerUnitPerPrice,
            MarginPerUnitEur: bar.MarginPerUnitEur,
            EntryCostPerUnitEur: bar.EntryCostPerUnitEur,
            CloseCostPerUnitEur: bar.CloseCostPerUnitEur,
            AdverseSlippagePrice: bar.AdverseSlippagePrice,
            GapFractionQ99: bar.GapFractionQ99,
            CanCrossClose: bar.CanCrossClose,
            MinVolumeUnits: bar.MinVolumeUnits,
            VolumeStepUnits: bar.VolumeStepUnits,
            MaxVolumeUnits: bar.MaxVolumeUnits,
            ObservedMarketPrice: bar.ObservedMarketPrice);
    }

    private void ClosePosition(
        int index,
        long exitTimeUtcMs,
        decimal exitPrice,
        string exitReason,
        IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars,
        bool afterSameTimestampCashFlows = false,
        bool applyExitSlippageCost = false)
    {
        var pos = _openPositions[index];
        _openPositions.RemoveAt(index);

        var liveFx = currentBars.TryGetValue(pos.Symbol, out var exitBar) && exitBar.EurPerUnitPerPrice > 0m
            ? exitBar.EurPerUnitPerPrice
            : (_lastBarBySymbol.TryGetValue(pos.Symbol, out var lastExitBar) && lastExitBar.EurPerUnitPerPrice > 0m
                ? lastExitBar.EurPerUnitPerPrice
                : pos.EurPerUnitPerPrice);
        var grossPnl = pos.Direction * (exitPrice - pos.EntryPrice) * pos.VolumeUnits * liveFx;
        var commission = ComputeRoundTripCommissionEur(pos);
        var swapCost = ComputeSwapCostEur(pos, exitTimeUtcMs);
        // IA-CP-M1: Wave2Eval Close subtracts exit slippage as an explicit cost (exitSlip = slip × exitExec × units × FX).
        var exitSlippage = applyExitSlippageCost ? Math.Max(0m, pos.AdverseSlippagePrice) * pos.VolumeUnits * liveFx : 0m;
        var totalCost = commission + swapCost + exitSlippage;
        var netPnl = grossPnl - totalCost;

        var dealId = _nextDealId++;
        var deal = new BrokerRealizedDeal(
            dealId, exitTimeUtcMs, pos.Symbol, netPnl, AfterSameTimestampCashFlows: afterSameTimestampCashFlows);
        // MAI-27 R1-B2: pass exact mark-to-market floating PnL of all remaining open positions so
        // ApplyRealizedDeal updates NAV/Peak/DD from true total equity (never realized-only balance).
        ApplyRealizedDealAtomicStep(deal);
        RecordMaxDrawdown();

        _realizedDeals.Add(deal);
        // Wave 1A-2: breaker input = NET / σ of the closed units (single Core authority, same function as Cloud; Wave2Eval RealizedNetIr).
        var closedSigmaEur = CleanSlateFamilyCircuitBreaker.ClosedUnitsSigmaEur(pos.SigmaCyclePerUnitEurAtEntry, pos.VolumeUnits);
        _cycleReturns.Add((exitTimeUtcMs, CleanSlateFamilyCircuitBreaker.ClosedCycleNetIr(netPnl, pos.SigmaCyclePerUnitEurAtEntry, pos.VolumeUnits)));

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
            IsHard21Eligible: CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(exitReason, requireNonEmpty: true),
            HorizonBars: pos.HorizonBars,
            SigmaEurAtEntry: closedSigmaEur));
    }

    private decimal ComputeRoundTripCommissionEur(OpenPositionState pos)
    {
        // P0.2 strict broker parity: MinimumCommissionEur enforced per side in EVERY configuration (Wave 1A m3: the single Core
        // rule; the former legacy round-trip branch max(min, entry + close) made realization asymmetric to admission).
        return TrackACostAccounting.EffectiveRoundTripCommissionEur(pos.EntryCostEur, pos.CloseCostEur, pos.MinimumCommissionEur);
    }

    private decimal ComputeSwapCostEur(OpenPositionState pos, long atUtcMs)
    {
        var rate = Math.Max(0m, pos.SwapPerDayPerUnitEur);
        if (rate == 0m) return 0m;
        if (_config.UseCalendarRolloverSwap)
        {
            var rolloverDays = CountRolloverSwapDays(
                pos.EntryTimeUtcMs, atUtcMs, pos.RolloverUtcMinute, pos.TripleSwapWeekday, pos.ChargeSwapAtWeekends);
            return pos.VolumeUnits * rate * rolloverDays;
        }
        return pos.VolumeUnits * rate * (pos.BarsHeld / 24m);
    }

    /// <summary>
    /// Counts actual calendar 24h UTC rollover swap days (including triple-swap weekday and weekend skip)
    /// between entryTimeUtcMs (exclusive) and currentTimeUtcMs (inclusive).
    /// </summary>
    public static int CountRolloverSwapDays(
        long entryTimeUtcMs,
        long currentTimeUtcMs,
        int rolloverUtcMinute = 1320,
        DayOfWeek tripleSwapWeekday = DayOfWeek.Wednesday,
        bool chargeWeekends = false) =>
        CausalFinancingCostEstimator.CountRolloverSwapDays(
            entryTimeUtcMs, currentTimeUtcMs, rolloverUtcMinute, tripleSwapWeekday, chargeWeekends);

    /// <summary>
    /// P0.1 intrabar floating peak, IA-1285-M5 (TEAM_DIRECTION_2026-12-25_0031): the simultaneous portfolio peak of the bar, never a
    /// sum of per-position maxima. Close-mark floating (Long Bid, Short Ask, live FX, round-trip commission and swap: exactly
    /// ComputeTotalFloatingPnlEur) plus the simultaneous excursion of the positions still open at step 3 (stops already executed in
    /// step 2 are realized). Per SYMBOL every leg is moved to the SAME scenario of the current bar: Bid = High (Long at High, Short at
    /// AskHigh ?? High + spread) and Bid = Low (Long at Low, Short at AskLow ?? Low + spread), so hedged legs never combine Long@High
    /// with Short@Low. Across symbols: SimultaneousPortfolioPeak.Combine (Best_s + SUM Worst_j, never SUM Best_s), floored at the
    /// close mark. A symbol without a bar at this step keeps its last mark (no stale extreme re-applied). Same rule as Core
    /// HistoricalFloatingPeakReconstructor and Cloud ObserveIntrabarFloatingPeak.
    /// </summary>
    private decimal ComputeIntrabarPeakEquityEur(IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars, long atUtcMs)
    {
        decimal closeFloating = 0m;
        var excBySymbol = new SortedDictionary<string, (decimal AtHigh, decimal AtLow)>(StringComparer.Ordinal);
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var pos = _openPositions[i];
            var hasCurrent = currentBars.TryGetValue(pos.Symbol, out var bar);
            if (!hasCurrent && !_lastBarBySymbol.TryGetValue(pos.Symbol, out bar))
                continue;
            var mark = pos.Direction > 0 ? bar!.Bid : bar!.Ask;
            var liveFx = bar.EurPerUnitPerPrice > 0m ? bar.EurPerUnitPerPrice : pos.EurPerUnitPerPrice;
            var gross = pos.Direction * (mark - pos.EntryPrice) * pos.VolumeUnits * liveFx;
            var commission = ComputeRoundTripCommissionEur(pos);
            var swapCost = ComputeSwapCostEur(pos, atUtcMs);
            closeFloating += gross - (commission + swapCost);
            if (!hasCurrent)
                continue; // no bar at this step: the symbol stays at its mark (scenario-invariant)
            var spread = Math.Max(0m, bar.Ask - bar.Bid);
            var pxHigh = pos.Direction > 0 ? bar.High : (bar.AskHigh ?? (bar.High + spread));
            var pxLow = pos.Direction > 0 ? bar.Low : (bar.AskLow ?? (bar.Low + spread));
            var excHigh = pos.Direction * (pxHigh - mark) * pos.VolumeUnits * liveFx;
            var excLow = pos.Direction * (pxLow - mark) * pos.VolumeUnits * liveFx;
            excBySymbol[pos.Symbol] = excBySymbol.TryGetValue(pos.Symbol, out var acc)
                ? (acc.AtHigh + excHigh, acc.AtLow + excLow)
                : (excHigh, excLow);
        }
        var bounds = new List<(decimal Best, decimal Worst)>(excBySymbol.Count);
        foreach (var v in excBySymbol.Values)
            bounds.Add((Math.Max(v.AtHigh, v.AtLow), Math.Min(v.AtHigh, v.AtLow)));
        var lift = SimultaneousPortfolioPeak.Combine(bounds) is decimal c && c > 0m ? c : 0m;
        return _peakEngine.RealizedBalanceEur + closeFloating + lift;
    }

    /// <summary>
    /// Wave 1A-2 (W1A2-F1): a realized deal settled while other exposure is still open in this step is PEAK-NEUTRAL; the peak
    /// is observed once on the consistent end-of-phase equity (ObserveEquity after the stops / FloorGuard / horizon phases),
    /// exactly the broker-ledger semantics of the Cloud adapter (MC-26 atomic batch / Gate 1 peak-neutral). Marking the
    /// remaining units at the bar CLOSE right after a fill at the bar OPEN (or at a stop) mixed two instants and fabricated an
    /// artificial peak/trough that never existed at the broker (contrary to the ApplyRealizedDeal contract, MAI-27 R1-B2).
    /// With no other exposure open, the post-deal equity is the realized balance (no floating), observed immediately.
    /// </summary>
    private void ApplyRealizedDealAtomicStep(BrokerRealizedDeal deal)
    {
        if (_openPositions.Count > 0)
            _peakEngine.ApplyRealizedDealPeakNeutral(deal);
        else
            _peakEngine.ApplyRealizedDeal(deal, 0m);
    }

    private decimal ComputeTotalFloatingPnlEur(IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars, long atUtcMs)
    {
        decimal floating = 0m;
        for (var i = 0; i < _openPositions.Count; i++)
        {
            var pos = _openPositions[i];
            if (!currentBars.TryGetValue(pos.Symbol, out var bar) &&
                !_lastBarBySymbol.TryGetValue(pos.Symbol, out bar))
                continue;
            var exitPrice = pos.Direction > 0 ? bar.Bid : bar.Ask;
            var liveFx = bar.EurPerUnitPerPrice > 0m ? bar.EurPerUnitPerPrice : pos.EurPerUnitPerPrice;
            var gross = pos.Direction * (exitPrice - pos.EntryPrice) * pos.VolumeUnits * liveFx;
            var commission = ComputeRoundTripCommissionEur(pos);
            var swapCost = ComputeSwapCostEur(pos, atUtcMs);
            floating += gross - (commission + swapCost);
        }
        return floating;
    }

    private decimal ComputeCurrentEquityEur(IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars, long atUtcMs) =>
        _peakEngine.RealizedBalanceEur + ComputeTotalFloatingPnlEur(currentBars, atUtcMs);

    private static bool HasPendingOrderForSymbol(IReadOnlyList<CleanSlateReplayPendingOrder>? pendingOrders, string symbol)
    {
        if (pendingOrders is null) return false;
        for (var i = 0; i < pendingOrders.Count; i++)
        {
            if (string.Equals(pendingOrders[i].Symbol, symbol, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>FloorGuard varianta A (DIRECTOR ask-w6svy7): distanta initiala de stop |intrare - stop| de la fill / pretul tinta; null daca nu e pozitiva (ramane distanta curenta).</summary>
    private static decimal? InitialStopDistance(decimal entryPrice, decimal stopPrice)
    {
        if (entryPrice <= 0m || stopPrice <= 0m) return null;
        var d = Math.Abs(entryPrice - stopPrice);
        return d > 0m ? d : null;
    }

    private IReadOnlyList<CleanSlateExposure> BuildOpenExposures(
        IReadOnlyDictionary<string, CleanSlateReplayBar> currentBars,
        IReadOnlyList<CleanSlateReplayPendingOrder>? pendingOrders = null)
    {
        var pendingCount = pendingOrders?.Count ?? 0;
        if (_openPositions.Count == 0 && pendingCount == 0 && _heldEntryFills.Count == 0) return Array.Empty<CleanSlateExposure>();
        var list = new List<CleanSlateExposure>(_openPositions.Count + pendingCount);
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
                CloseCostEur: TrackACostAccounting.EffectiveSideCommissionEur(pos.CloseCostEur, pos.MinimumCommissionEur),
                EntryCostEur: 0m,
                MarginEur: pos.MarginEur,
                ObservedMarketPrice: bar.ObservedMarketPrice,
                InitialStopDistancePrice: InitialStopDistance(pos.EntryPrice, pos.StopPrice)));
        }
        foreach (var h in _heldEntryFills)
        {
            var hp = h.Position;
            var pb = currentBars.TryGetValue(h.Symbol, out var pbb) ? pbb : _lastBarBySymbol[h.Symbol];
            list.Add(new CleanSlateExposure(
                Id: h.Id,
                Symbol: h.Symbol,
                Factor: hp.Factor,
                Family: hp.Family,
                Kind: CleanSlateExposureKind.Held,
                VolumeUnits: hp.VolumeUnits,
                ReferencePrice: hp.Direction > 0 ? pb.Bid : pb.Ask,
                StopPrice: hp.StopPrice,
                AdverseSlippagePrice: hp.AdverseSlippagePrice,
                EurPerUnitPerPrice: hp.EurPerUnitPerPrice,
                GapFractionQ99: hp.GapFractionQ99,
                CanCrossClose: hp.CanCrossClose,
                CloseCostEur: TrackACostAccounting.EffectiveSideCommissionEur(hp.CloseCostEur, hp.MinimumCommissionEur),
                EntryCostEur: 0m,
                MarginEur: hp.MarginEur,
                ObservedMarketPrice: pb.ObservedMarketPrice,
                InitialStopDistancePrice: InitialStopDistance(hp.EntryPrice, hp.StopPrice)));
        }
        if (pendingOrders is not null)
        {
            for (var i = 0; i < pendingOrders.Count; i++)
            {
                var p = pendingOrders[i];
                list.Add(new CleanSlateExposure(
                    Id: p.OrderId,
                    Symbol: p.Symbol,
                    Factor: p.Factor,
                    Family: p.Family,
                    Kind: CleanSlateExposureKind.Pending,
                    VolumeUnits: p.VolumeUnits,
                    ReferencePrice: p.TargetPrice,
                    StopPrice: p.StopPrice,
                    AdverseSlippagePrice: p.AdverseSlippagePrice,
                    EurPerUnitPerPrice: p.EurPerUnitPerPrice,
                    GapFractionQ99: p.GapFractionQ99,
                    CanCrossClose: p.CanCrossClose,
                    CloseCostEur: p.CloseCostEur,
                    EntryCostEur: p.EntryCostEur,
                    MarginEur: p.MarginEur,
                    ObservedMarketPrice: p.ObservedMarketPrice,
                    InitialStopDistancePrice: InitialStopDistance(p.TargetPrice, p.StopPrice)));
            }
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
