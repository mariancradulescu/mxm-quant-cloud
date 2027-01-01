// MXM Phase 2: Pure Stateless Core -> Cloud Operational Adapter.
// Shares 100% of canonical Mxm.Core.CleanSlate math (CashFlowAdjustedPeakEngine,
// DualModeContinuousRiskAllocator, MhTsrEngine) with ZERO duplicated formulas,
// ZERO LocalStorage, ZERO disk/network I/O, and strictly fail-closed execution gating.
#nullable enable
using System;
using System.Collections.Generic;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

public enum CloudStatelessOperationalState
{
    Uninitialized = 0,
    Operational = 1,
    HaltedFailClosed = 2,
    Reconstructing = 3,
}

public sealed record CleanSlateCloudConfig(
    OperationalCapitalMode Mode,
    ContinuousRiskConfig RiskConfig,
    MhTsrConfig? MhTsrConfig,
    string Provenance = "CLOUD_STATELESS_BROKER_LEDGER",
    bool RequireMatureSignal = true,
    double MinScoreLowerBound = 0.0,
    DynamicUniverseEligibilityConfig? DynamicUniverseConfig = null,
    CrossMarketConfig? CrossMarketConfig = null,
    ShadowReplayConfig? ShadowReplayConfig = null,
    bool EnforceDynamicUniverseGate = true,
    CausalCompactAlphaConfig? ExecutiveSignalConfig = null,
    UniversePartitionConfig? UniversePartitionConfig = null,
    ExecutiveSignalMode SignalMode = ExecutiveSignalMode.NativeExecutiveAuthority,
    CausalMacroMicroConfig? MacroMicroConfig = null,
    CausalIntradayStructureConfig? IntradayConfig = null,
    // IA-1285-M2: duration of the evaluated closed bar (canonical H1). A deal belongs to the bar whose open is ts only when it was
    // closed in (ts, ts + BarPeriodMs]; deals at/before the bar open belong to an earlier bar.
    long BarPeriodMs = 3_600_000L,
    // IA-1285-M3: restart-grade intrabar peak. When true, the stateless restart (ReconstructFromBrokerLedger) and the live
    // restart-parity shadow add the bar-period pass (IA-1285-M5 simultaneous rule, as Replay/Cloud) of HistoricalFloatingPeakReconstructor over the
    // authentic M1 coverage, and the OnBar shadow reconstructs up to the close of the evaluated bar. Live and restart then observe the
    // intrabar floating peak through the SAME function on the SAME broker data (no live-only peak source). Opt-in (cBot sets it).
    bool RestartGradeIntrabarPeak = false,
    // EXP-C1 Causal Constraint Cleanup (opt-in, default false = byte-identical to main). Same flag as Replay and Wave2Eval.
    bool ExpC1CausalConstraintCleanup = false)
{
    public static CleanSlateCloudConfig CreateLiveOperational(
        string provenance = "CLOUD_STATELESS_LIVE_OPERATIONAL",
        bool requireMatureSignal = true,
        double minScoreLowerBound = 0.0) =>
        new(
            Mode: OperationalCapitalMode.LiveOperational,
            RiskConfig: ContinuousRiskConfig.Canonical,
            MhTsrConfig: null,
            Provenance: provenance,
            RequireMatureSignal: requireMatureSignal,
            MinScoreLowerBound: minScoreLowerBound);

    /// <summary>
    /// IA-1285-M3/MUT-M3b (TEAM_DIRECTION_2026-12-25_0031): the ONE config of every cBot adapter (START, START_MFE, RESYNC, HALT):
    /// live operational, chart-timeframe bar period and the restart-grade intrabar peak (RestartGradeIntrabarPeak = true), so a
    /// continuous session and a restart observe the intrabar floating peak through the same reconstruction. Used by
    /// MxmCloud.CreateCleanSlateLiveConfig; covered by --gate1-ia-cp-i2.
    /// </summary>
    public static CleanSlateCloudConfig CreateCBotLive(string provenance, long barPeriodMs) =>
        CreateLiveOperational(provenance) with
        {
            BarPeriodMs = barPeriodMs > 0L ? barPeriodMs : 3_600_000L,
            RestartGradeIntrabarPeak = true,
        };

    public static CleanSlateCloudConfig CreateHistoricalQualification(
        string provenance = "CLOUD_STATELESS_HIST_QUAL_300EUR",
        bool requireMatureSignal = true,
        double minScoreLowerBound = 0.0) =>
        new(
            Mode: OperationalCapitalMode.HistoricalQualification,
            RiskConfig: ContinuousRiskConfig.Canonical,
            MhTsrConfig: null,
            Provenance: provenance,
            RequireMatureSignal: requireMatureSignal,
            MinScoreLowerBound: minScoreLowerBound);
}

public sealed record CloudStartupReconstructionResult(
    CloudStatelessOperationalState State,
    bool CanOpenNewRisk,
    string? HaltReason,
    decimal InferredInitialBalanceEur,
    CashFlowAdjustedPeakSnapshot PeakSnapshot,
    IReadOnlyList<string> ImmediateFloorGuardCloseIds);

public sealed record CloudLedgerSyncResult(
    CloudStatelessOperationalState State,
    bool CanOpenNewRisk,
    string? HaltReason,
    int NewCashFlowsApplied,
    int NewDealsApplied,
    CashFlowAdjustedPeakSnapshot PeakSnapshot,
    IReadOnlyList<string> FloorGuardCloseIds);

public sealed record CloudEvaluatedDecision(
    long TimestampUtcMs,
    string Symbol,
    int HorizonBars,
    int Direction,
    bool Admitted,
    string Reason,
    decimal VolumeUnits,
    decimal EntryPrice,
    decimal StopPrice,
    decimal EquityEur,
    decimal EffectivePeakEquityEur,
    decimal FloorEur,
    decimal NavPerUnit,
    decimal PeakNavPerUnit,
    decimal DrawdownFraction,
    // Wave 1A follow-up (m-N3 / m-N2): the margin this admitted decision RESERVES (the same value added to usedMargin and to the
    // intent exposure below); null when not admitted. It is the consumed value, not a separate trace.
    decimal? ReservedMarginEur = null);

public sealed record CloudAdvisoryOrderIntent(
    long TimestampUtcMs,
    string Symbol,
    int Direction,
    decimal VolumeUnits,
    decimal EntryPrice,
    decimal StopPrice,
    int HorizonBars,
    string Reason,
    string? IdempotentLabel = null,
    decimal ExpectedGrossPerUnitEur = 0m);

public sealed record CloudHorizonExitIntent(
    long TimestampUtcMs,
    string PositionId,
    string Symbol,
    int Direction,
    decimal VolumeUnits,
    int HorizonBars,
    int BarsHeld,
    string Label,
    string Reason);

public sealed record CloudDiagnosticSnapshot(
    CloudStatelessOperationalState State,
    bool CanOpenNewRisk,
    string? HaltReason,
    long LastBarTimestampUtcMs,
    CashFlowAdjustedPeakSnapshot? PeakSnapshot,
    decimal MaxDrawdownFraction,
    DynamicUniverseTelemetrySummary DynamicUniverse,
    ShadowCounterfactualTelemetrySummary ShadowCounterfactual,
    CrossMarketTelemetrySummary CrossMarket);

public sealed record CloudBarEvaluationResult(
    CloudStatelessOperationalState State,
    bool CanOpenNewRisk,
    string? HaltReason,
    CashFlowAdjustedPeakSnapshot PeakSnapshot,
    IReadOnlyList<string> FloorGuardCloseIds,
    IReadOnlyList<CloudEvaluatedDecision> Decisions,
    IReadOnlyList<CloudAdvisoryOrderIntent> AdvisoryOrderIntents,
    DynamicUniverseTelemetrySummary? DynamicUniverseTelemetry = null,
    ShadowCounterfactualTelemetrySummary? ShadowCounterfactualTelemetry = null,
    CrossMarketTelemetrySummary? CrossMarketTelemetry = null,
    IReadOnlyList<CloudActiveManagementIntent>? ActiveManagementIntents = null);

/// <summary>
/// Causal HOLD/REDUCE/CLOSE advisory for an EXISTING broker position (dry-run only, ZERO orders).
/// REDUCE/CLOSE are PendingClose intentions decided at the closed bar; they fill no earlier than the next bar.
/// </summary>
public sealed record CloudActiveManagementIntent(
    long TimestampUtcMs,
    string PositionId,
    string Symbol,
    int Direction,
    ActivePositionAction Action,
    string ExitReason,
    string ReasonCode,
    decimal CloseVolumeUnits,
    decimal RemainingVolumeUnits,
    bool InputValid,
    bool ManagementStateReconstructed);

public sealed class CleanSlateCloudStatelessAdapter
{
    private readonly CleanSlateCloudConfig _config;
    private MhTsrEngine _mhTsr;
    // Track A PR-A2 (A5): the SAME native executive authority as Wave2Eval and Mxm.Replay (stateless, AUTO-01).
    private NativeExecutiveAuthority _executive;
    private readonly List<ExecutiveDecisionSet> _executiveDecisions = new();
    private readonly List<ExecutiveEmittedCandidate> _executiveEmitted = new();
    private CrossMarketIntelligenceEngine _crossMarket;
    private ShadowCounterfactualReplay _shadowReplay;
    private readonly DynamicUniverseEligibilityConfig _dynamicUniverseConfig;
    private readonly CleanSlateObservabilityTracker _observability = new();
    private readonly Dictionary<long, BrokerCashFlowTransaction> _seenCashFlows = new();
    private readonly Dictionary<long, BrokerRealizedDeal> _seenDeals = new();
    private readonly Dictionary<string, CloudBarQuote> _lastBarBySymbol = new(StringComparer.Ordinal);
    // IA-CP-i2: intrabar floating peak observation, enabled only for the ledger sync of a closed-bar step.
    private bool _observeIntrabarOnThisSync;
    // IA-1285-M2: ONLY the bars of the evaluated closed-bar timestamp (never the stale _lastBarBySymbol of earlier steps).
    private long _intrabarStepTimestampUtcMs = long.MinValue;
    private IReadOnlyDictionary<string, CloudBarQuote>? _intrabarStepBars;
    // IA-1285-M3: as-of instant of the OnBar restart-parity shadow peak reconstruction (close of the evaluated bar - 1 ms).
    private long? _shadowPeakAsOfUtcMs;
    private int _intrabarPeakWitnessOnlyCount;
    private int _intrabarWitnessAboveRestartCount;
    private decimal _intrabarWitnessMaxExcessNavPerUnit;
    private int _intrabarPeakDealOutsideBarCount;
    private int _intrabarPeakDealClosedInsideBarCount;
    private int _intrabarPeakUncertifiableCount;
    /// <summary>IA-1285-M3: closed-bar steps where the bar-quote intrabar peak was computed as a WITNESS only (restart-parity shadow active:
    /// the authoritative intrabar peak is the restart-grade reconstruction shared by live and restart).</summary>
    public int IntrabarPeakWitnessOnlyCount => _intrabarPeakWitnessOnlyCount;
    /// <summary>IA-1285-M3: witness steps where the real-OHLC bar-quote peak/unit exceeded the restart-grade peak/unit (diagnostic, not applied).</summary>
    public int IntrabarWitnessAboveRestartCount => _intrabarWitnessAboveRestartCount;
    /// <summary>IA-1285-M3: maximum excess (peak/unit) of the bar-quote witness over the restart-grade peak (diagnostic).</summary>
    public decimal IntrabarWitnessMaxExcessNavPerUnit => _intrabarWitnessMaxExcessNavPerUnit;
    /// <summary>IA-1285-M2: closed deals ignored because they were not closed in (open, close] of the current bar (incl. exact bar-open deals).</summary>
    public int IntrabarPeakDealOutsideBarCount => _intrabarPeakDealOutsideBarCount;
    /// <summary>IA-1285-M5: deals closed strictly inside the bar (or at a non-closing price): realized in E, never a simultaneous intrabar leg.</summary>
    public int IntrabarPeakDealClosedInsideBarCount => _intrabarPeakDealClosedInsideBarCount;
    /// <summary>IA-1285-M5: closed-bar steps whose intrabar excursion was refused because an exposure was not certifiable (missing/stale bar, unobserved range, entry inside the bar).</summary>
    public int IntrabarPeakUncertifiableCount => _intrabarPeakUncertifiableCount;
    private int _intrabarPeakObservationCount;
    private int _intrabarPeakRangeNotObservedCount;
    private int _intrabarPeakEntryInsideBarCount;
    private int _intrabarPeakBarMissingCount;
    private int _intrabarPeakClosedAtBarCloseCount;
    /// <summary>IA-CP-i2: positions closed at the closing mark of the bar (held through the bar) included in the intrabar peak.</summary>
    public int IntrabarPeakClosedAtBarCloseCount => _intrabarPeakClosedAtBarCloseCount;
    /// <summary>IA-CP-i2: closed-bar steps whose intrabar floating peak (Replay ObserveIntrabarFloatingPeak semantics) was observed.</summary>
    public int IntrabarPeakObservationCount => _intrabarPeakObservationCount;
    /// <summary>IA-CP-i2: open positions skipped because the bar quote declares no observed intrabar range (no invented peak).</summary>
    public int IntrabarPeakRangeNotObservedCount => _intrabarPeakRangeNotObservedCount;
    /// <summary>IA-CP-i2: open positions skipped because they were entered after the open of the bar (range may predate the entry).</summary>
    public int IntrabarPeakEntryInsideBarCount => _intrabarPeakEntryInsideBarCount;
    /// <summary>IA-CP-i2: open positions skipped because no bar of their symbol is known.</summary>
    public int IntrabarPeakBarMissingCount => _intrabarPeakBarMissingCount;
    // PR #1279 rotation inputs: causal Wave2Eval gap Q99 per symbol from the closed H1 bars observed so far.
    private readonly Dictionary<string, CleanSlateCausalGapState> _causalGapBySymbol = new(StringComparer.Ordinal);
    private ExpC1GapLayer? _expC1GapLayer;
    private readonly Dictionary<string, string> _causalGapAssetClassBySymbol = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _observedBarCountBySymbol = new(StringComparer.Ordinal);
    // Causal management (HOLD/REDUCE/CLOSE) reconstruction state, rebuilt from fed closed bars (AUTO-01, ZERO LocalStorage).
    private readonly List<(long TimestampUtcMs, IReadOnlyList<CloudBarQuote> Bars)> _managementBarHistory = new();
    // Wave 1A-2 (E452): in-memory memo of σ_cycle per unit at entry by order label, a pure function of the retained causal
    // closed-bar history (recomputed after every restart; never persisted; ZERO LocalStorage).
    private readonly Dictionary<string, decimal?> _breakerSigmaPerUnitByLabel = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _ewmaRangeFracBySymbol = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> _closedBarTimesBySymbol = new(StringComparer.Ordinal);
    private readonly List<(long TimestampUtcMs, CausalActiveManagementDecision Decision)> _activeManagementDecisions = new();

    private CashFlowAdjustedPeakEngine? _peakEngine;
    private DualModeContinuousRiskAllocator? _allocator;
    private decimal _inferredInitialBalanceEur;
    // Late-evidence remedy R1 (2026-12-24): startup override kept so the live retry calls the restart path byte-identically.
    private decimal? _startupInitialBalanceOverrideEur;
    private int _lateEvidenceReanchorCount;
    /// <summary>Number of live syncs at which the R1 retry lifted a pre-flow suspension (diagnostic, in-memory only).</summary>
    public int LateEvidenceReanchorCount => _lateEvidenceReanchorCount;
    private int _lateEvidenceResuspensionCount;
    /// <summary>Number of live syncs at which re-derivation suspended a previously demonstrated lift (IA2-M2 WD; diagnostic).</summary>
    public int LateEvidenceResuspensionCount => _lateEvidenceResuspensionCount;
    private const decimal RederivationUnitsTolerance = 0.000000001m;
    // IA3-M1 (2026-12-24): broker equities observed by live while equity authority was known, compressed to the maximum per
    // ledger cash-flow epoch (units are constant between cash flows). In-memory only (ZERO STORAGE LOCAL), cleared on restart.
    // Re-injected into every R1 re-derivation so adoption never discards a live-demonstrated pre-flow equity peak and the
    // R2 window gate reads max(live-known peak, re-derived peak).
    private readonly List<(int CashFlowEpoch, ObservedEquityAnchor Anchor)> _liveObservedEquityAnchors = new();
    // V4 (b)+(c) (2026-12-24): flows the current session did not observe live (timestamp <= startup capture) require native
    // historical pre-flow peak coverage, at startup AND in every later R1 re-derivation (otherwise R1 would undo (b)).
    private IReadOnlyDictionary<string, HistoricalSymbolCoverage>? _startupHistoricalCoverage;
    private long _sessionStartCapturedAtUtcMs = long.MinValue;
    // cBot pre-flow evidence (2026-12-24 17:33): the native tick evidence extracted at startup is reused by every later live
    // sync that passes none, so the R1 re-derivation reads the SAME evidence restart used (never resuspends for lack of it).
    private PreFlowMarketEvidence? _sessionPreFlowEvidence;
    // Live/restart parity (17:35): restart-equivalent shadow reconstruction at every live sync of a cBot-shaped session
    // (started with requireHistoricalPeakCoverage) on the latest extracted coverage; never loosens live.
    private bool _restartParityShadowEnabled;
    private IReadOnlyDictionary<string, HistoricalSymbolCoverage>? _liveHistoricalCoverage;
    private string? _restartParityHoldReason;
    private string? _liveCoverageRefreshFailure;
    private int _restartParityAdoptionCount;
    private int _restartParityStateAdoptionOnRefusalCount;
    public int RestartParityStateAdoptionOnRefusalCount => _restartParityStateAdoptionOnRefusalCount;
    // TEAM_ASSIGNMENT 2026-12-24 19:17: non-null while RESTART_PARITY_HOLD is active and live did NOT adopt a restart monetary
    // state (restart not Operational, invalid restart engine, discontinuous balance, shadow exception, coverage refresh failure).
    // The REPORTED live state then carries EquityAuthorityUnknown (DD=1, floors=MAX, risk budget 0). Transient by construction:
    // recomputed at every sync, cleared as soon as the restart on the same inputs is Operational and certifies; the underlying
    // live engine is never marked unknown by it (no permanent sticky suspension).
    private string? _restartParityAuthorityUnknownReason;
    private int _restartParityAuthorityUnknownCount;
    public string? RestartParityAuthorityUnknownReason => _restartParityAuthorityUnknownReason;
    public int RestartParityAuthorityUnknownCount => _restartParityAuthorityUnknownCount;
    /// <summary>Monetary state reported by live (SYNC/OnBar results): the engine snapshot, or the fail-closed unknown-authority
    /// overlay while the restart-parity hold has no certified restart state to adopt.</summary>
    public CashFlowAdjustedPeakSnapshot? ReportedPeakSnapshot => _peakEngine is null ? null : BuildReportedPeakSnapshot();
    private CashFlowAdjustedPeakSnapshot BuildReportedPeakSnapshot()
    {
        var s = _peakEngine!.Snapshot();
        if (_restartParityAuthorityUnknownReason is null || s.EquityAuthorityUnknown)
            return s;
        return s with
        {
            EquityAuthorityUnknown = true,
            DrawdownFraction = 1m,
            FloorEur = decimal.MaxValue,
            HardLimitFloorEur = decimal.MaxValue,
            RemainingRiskBudgetEur = 0m,
        };
    }
    private void MarkRestartParityAuthorityUnknown(string reason)
    {
        _restartParityAuthorityUnknownReason = reason;
        _restartParityAuthorityUnknownCount++;
    }

    /// <summary>Live session: newest extracted M1/FX coverage (cBot rebuilds it from the live-updating broker bars). Null ignored.</summary>
    public void UpdateSessionHistoricalCoverage(IReadOnlyDictionary<string, HistoricalSymbolCoverage>? coverage)
    {
        if (coverage is null) return;
        _liveHistoricalCoverage = coverage;
        _liveCoverageRefreshFailure = null;
    }

    /// <summary>
    /// IA4-m2 (2026-12-24 18:04): the live coverage refresh FAILED. The last known coverage is no longer treated as current:
    /// until a successful refresh, the restart-parity shadow holds new risk (a restart at this moment would have to extract
    /// again and could fail closed). Protections keep running.
    /// </summary>
    public void InvalidateSessionHistoricalCoverage(string reason)
    {
        _liveCoverageRefreshFailure = string.IsNullOrWhiteSpace(reason) ? "UNSPECIFIED" : reason;
    }

    /// <summary>
    /// Live (continuous) session: replaces the session pre-flow evidence with a newer native-tick extraction so continuous
    /// operation reads the SAME evidence a restart would extract (TEAM_DIRECTION 17:35: no live/restart risk divergence).
    /// Null is ignored (a failed refresh never discards earlier extracted evidence; the builder stays fail-closed).
    /// </summary>
    public void UpdateSessionPreFlowEvidence(PreFlowMarketEvidence? evidence)
    {
        if (evidence is not null) _sessionPreFlowEvidence = evidence;
    }
    /// <summary>Live-observed broker equity anchors (max per cash-flow epoch) re-injected into R1 re-derivations (diagnostic).</summary>
    public IReadOnlyList<ObservedEquityAnchor> LiveObservedEquityAnchors => _liveObservedEquityAnchors.ConvertAll(static x => x.Anchor);

    private void RecordLiveObservedEquityAnchor(CloudBrokerLedgerSnapshot ledger)
    {
        if (_peakEngine is null || !_peakEngine.IsValid || _peakEngine.EquityAuthorityUnknown || ledger is null || ledger.EquityEur <= 0m)
            return;
        var epoch = ledger.CashFlows?.Count ?? 0;
        var anchor = new ObservedEquityAnchor(ledger.CapturedAtUtcMs, ledger.EquityEur);
        for (var i = 0; i < _liveObservedEquityAnchors.Count; i++)
        {
            if (_liveObservedEquityAnchors[i].CashFlowEpoch != epoch) continue;
            if (anchor.EquityEur > _liveObservedEquityAnchors[i].Anchor.EquityEur)
                _liveObservedEquityAnchors[i] = (epoch, anchor);
            return;
        }
        _liveObservedEquityAnchors.Add((epoch, anchor));
    }

    /// <summary>True when the current ledger holds a cash flow with unknown pre-flow equity and non-excluded exposure.</summary>
    private static bool CashFlowNeedsPreEquityRederivation(CloudBrokerLedgerSnapshot ledger, IReadOnlyList<CashFlowExposureWindow> exposureWindows)
    {
        if (ledger?.CashFlows is null) return false;
        foreach (var c in ledger.CashFlows)
            if (c is not null && !c.PreCashFlowEquityEur.HasValue &&
                CashFlowExposureWitness.ExposureNotExcludedAtCashFlow(exposureWindows, c.TimestampUtcMs))
                return true;
        return false;
    }
    private decimal _maxDrawdownFraction;
    private long _lastBarTimestampUtcMs = long.MinValue;
    private long _stepBarIndex;

    public CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig? config = null)
    {
        _config = config ?? CleanSlateCloudConfig.CreateLiveOperational();
        _config.RiskConfig.Validate();
        _mhTsr = new MhTsrEngine(_config.MhTsrConfig);
        _executive = new NativeExecutiveAuthority(_config.ExecutiveSignalConfig, _config.UniversePartitionConfig, _config.MacroMicroConfig, _config.IntradayConfig);
        if (!Enum.IsDefined(_config.SignalMode))
            throw new ArgumentException("Invalid ExecutiveSignalMode.", nameof(config));
        _crossMarket = new CrossMarketIntelligenceEngine(_config.CrossMarketConfig ?? new CrossMarketConfig());
        _shadowReplay = new ShadowCounterfactualReplay(_config.ShadowReplayConfig ?? new ShadowReplayConfig());
        _dynamicUniverseConfig = _config.DynamicUniverseConfig ?? CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig();
        if (_config.ExpC1CausalConstraintCleanup) _dynamicUniverseConfig = ExpC1CausalConstraintCleanup.ApplyToEligibility(_dynamicUniverseConfig);
        State = CloudStatelessOperationalState.Uninitialized;
    }

    public CleanSlateCloudConfig Config => _config;
    public CloudStatelessOperationalState State { get; private set; }
    public string? HaltReason { get; private set; }
    public bool IsMhTsrWarmedUp { get; private set; }
    // Gate 1 (2026-12-24): new-risk admission is also suspended while equity authority is unknown
    // (cash flow with unknown pre-flow equity and unexcluded open exposure); protections keep operating.
    public bool CanOpenNewRisk => State == CloudStatelessOperationalState.Operational &&
                                  _peakEngine is { IsValid: true, EquityAuthorityUnknown: false } &&
                                  _restartParityHoldReason is null;
    /// <summary>
    /// Live/restart parity (TEAM_DIRECTION 2026-12-24 17:35): non-null while the restart reconstruction computed at the last sync
    /// on the SAME ledger + extracted coverage + evidence would not admit new risk (live keeps protections, refuses new risk).
    /// </summary>
    public string? RestartParityHoldReason => _restartParityHoldReason;
    public int RestartParityAdoptionCount => _restartParityAdoptionCount;
    public CashFlowAdjustedPeakEngine? PeakEngine => _peakEngine;
    public DualModeContinuousRiskAllocator? Allocator => _allocator;
    public MhTsrEngine MhTsr => _mhTsr;
    /// <summary>Track A PR-A2 (A5): canonical native executive authority (same contract as Wave2Eval and Mxm.Replay).</summary>
    public IExecutiveAuthority ExecutiveAuthority => _executive;
    public IReadOnlyList<ExecutiveDecisionSet> ExecutiveDecisions => _executiveDecisions;
    public string ExecutiveDecisionDigest => NativeExecutiveAuthority.ComputeDecisionDigest(_executiveDecisions);
    /// <summary>Executable candidates actually emitted into the allocator / advisory-intent pipeline (native mode).</summary>
    public IReadOnlyList<ExecutiveEmittedCandidate> ExecutiveEmittedCandidates => _executiveEmitted;
    // Free margin unică: the gate evaluations of the LAST evaluated closed bar only (bounded, reset every bar: stateless, no growth).
    private readonly List<CleanSlateGateAccountTrace> _lastBarGateAccountTrace = new();
    public IReadOnlyList<CleanSlateGateAccountTrace> LastBarGateAccountTrace => _lastBarGateAccountTrace;
    // #1314 m-1 / #1322 I-3: the (Used, Free) pair CONSUMED by post-sizing and by the fill revalidation of the LAST evaluated closed bar
    // (bounded, reset every bar: stateless); Phase is POST_SIZING or FILL_REVALIDATION.
    private readonly List<CloudFreeMarginConsumptionTrace> _lastBarFreeMarginConsumptionTrace = new();
    public IReadOnlyList<CloudFreeMarginConsumptionTrace> LastBarFreeMarginConsumptionTrace => _lastBarFreeMarginConsumptionTrace;
    /// <summary>Causal HOLD/REDUCE/CLOSE decisions produced by EvaluateClosedBarTimestamp, in evaluation order.</summary>
    public IReadOnlyList<(long TimestampUtcMs, CausalActiveManagementDecision Decision)> ActiveManagementDecisions => _activeManagementDecisions;
    private readonly List<(long TimestampUtcMs, ActiveManagementBudget Budget)> _activeManagementBudgets = new();
    /// <summary>Wave 1A (audit M2/m4): the Core APM budget actually fed to the manager at each evaluated close (session-level T2 evidence; never read back).</summary>
    public IReadOnlyList<(long TimestampUtcMs, ActiveManagementBudget Budget)> ActiveManagementBudgets => _activeManagementBudgets;
    public string ExecutiveEmittedCandidateDigest => ExecutiveOpenBook.ComputeEmittedCandidateDigest(_executiveEmitted);
    public ExecutiveSignalMode SignalMode => _config.SignalMode;

    // ---- IA-CP-m2: SKIP_UNEXECUTED_ACTIVE_CLOSE parity (Wave2Eval research/wave2eval/Program.cs Phase B1/B2) ----
    private sealed record CloudPendingFullClose(string PositionId, string Symbol, long DecisionOpenMs, int HorizonBars, long EntryTimeUtcMs);
    private readonly List<CloudPendingFullClose> _cloudPendingFullCloses = new();
    private readonly List<(long DecisionOpenMs, string Symbol, int HorizonHours)> _cloudPendingEntries = new();
    private readonly HashSet<long> _cloudUnexecutedFullCloseDecisions = new();
    private readonly List<ExecutiveEmittedCandidate> _cloudAbortedEmittedCandidates = new();
    public int PendingEntryIntentsAbortedOnUnexecutedActiveClose { get; private set; }
    public IReadOnlyList<ExecutiveEmittedCandidate> AbortedEmittedCandidates => _cloudAbortedEmittedCandidates;

    // Action path: entries decided on the same close as a planned full active CLOSE are withheld from
    // AdvisoryOrderIntents (the cBot submits advisory intents immediately to the dry-run gateway) until the CLOSE outcome
    // at the next open is known. Released intents are emitted then; aborted intents are never emitted.
    private readonly List<(long DecisionOpenMs, CloudAdvisoryOrderIntent Intent)> _cloudHeldEntryIntents = new();

    // Wave 1A-2 (W1A2-F2), same rule as Replay HasHeldEntryForSymbolFromEarlierDecision: only a held entry of an EARLIER decision
    // blocks the symbol. Entries decided on THIS close are deduplicated per (symbol, horizon), so the second horizon of the same
    // decision is held (and, on an unexecuted CLOSE, aborted) exactly as in Replay and Wave2Eval.
    private bool HasHeldEntryIntentForSymbolFromEarlierDecision(string sym, long decisionTimeUtcMs)
    {
        foreach (var (dOpen, held) in _cloudHeldEntryIntents)
            if (string.Equals(held.Symbol, sym, StringComparison.Ordinal) && dOpen != decisionTimeUtcMs) return true;
        return false;
    }
    private readonly List<CloudAdvisoryOrderIntent> _cloudAbortedEntryIntents = new();
    private readonly List<CloudAdvisoryOrderIntent> _cloudReleasedEntryIntents = new();
    private readonly List<CloudAdvisoryOrderIntent> _cloudReleaseThisBar = new();
    public IReadOnlyList<CloudAdvisoryOrderIntent> AbortedEntryIntents => _cloudAbortedEntryIntents;
    public IReadOnlyList<CloudAdvisoryOrderIntent> ReleasedEntryIntents => _cloudReleasedEntryIntents;
    public int HeldEntryIntentsPending => _cloudHeldEntryIntents.Count;
    private readonly List<CloudAdvisoryOrderIntent> _cloudExpiredStaleEntryIntents = new();
    public IReadOnlyList<CloudAdvisoryOrderIntent> ExpiredStaleEntryIntents => _cloudExpiredStaleEntryIntents;
    /// <summary>IA-CP-M5 / IA-CP-m7: held entry intents whose planned CLOSE was resolved only at the close of the fill bar
    /// (missing forming-bar open at the decision close, or no next opens supplied). They are expired fail-closed and never
    /// emitted late with stale decision price/stop/size.</summary>
    public int DeferredHeldEntryIntentsExpiredStale { get; private set; }

    // IA-CP-m4: canonical decision-bar period, observed as the smallest positive spacing between consecutive evaluated
    // closed-bar opens (H1 = 3 600 000 ms on the canonical H1 feed; weekend gaps are larger and never shrink it).
    private long _cloudDecisionBarPeriodMs = long.MaxValue;
    private long DecisionBarPeriodMs => _cloudDecisionBarPeriodMs == long.MaxValue ? 3_600_000L : _cloudDecisionBarPeriodMs;

    /// <summary>IA-CP-m3: outcome of a planned full active CLOSE whose position is missing from the ledger observed at the
    /// close of the fill bar. ClosingTime (CloudBrokerDealRaw.TimestampUtcMs, broker History) tells whether the position was
    /// still open at the fill-bar open. Null = ClosingTime evidence unavailable.</summary>
    public int MissingPositionClosedAtOrAfterFillOpen { get; private set; }
    public int MissingPositionClosedBeforeFillOpen { get; private set; }
    public int MissingPositionClosingTimeUnavailable { get; private set; }
    /// <summary>IA-CP-m6: planned full active CLOSE whose symbol had no forming-bar open in nextBarOpenBySymbol at the decision
    /// close (race: non-chart symbol has not yet received the opening bar). Resolution is deferred to the evaluation of the
    /// fill bar (ClosingTime path), never aborted for this reason.</summary>
    public int NextOpenFormingBarMissingDeferred { get; private set; }

    private bool? ClosedAtOrAfterFillOpen(CloudPendingFullClose pc, long fillBarOpenMs, CloudBrokerLedgerSnapshot ledger)
    {
        var deals = ledger.ClosedDeals;
        if (deals is null || deals.Count == 0 || pc.EntryTimeUtcMs <= 0L) return null;
        long? last = null;
        foreach (var d in deals)
        {
            if (d is null || !string.Equals(d.Symbol, pc.Symbol, StringComparison.Ordinal)) continue;
            if (d.EntryTimeUtcMs is long et)
            {
                if (et != pc.EntryTimeUtcMs) continue;
                if (d.TimestampUtcMs >= pc.EntryTimeUtcMs && (last is null || d.TimestampUtcMs > last)) last = d.TimestampUtcMs;
            }
        }
        if (last is long l) return l >= fillBarOpenMs;
        return null; // no closing deal identifiable for this position: ClosingTime unavailable
    }

    private void ResolveUnexecutedActiveCloseAbort(
        long timestampUtcMs, IReadOnlyDictionary<string, CloudBarQuote> barBySymbol, CloudBrokerLedgerSnapshot ledger,
        bool atDecisionOpen = false, IReadOnlyDictionary<string, decimal?>? nextOpenBySymbol = null)
    {
        if (_cloudPendingFullCloses.Count == 0 && _cloudPendingEntries.Count == 0) return;
        var h1 = DecisionBarPeriodMs;
        var open = ledger.OpenPositions ?? Array.Empty<CloudBrokerOpenPositionRaw>();
        foreach (var pc in _cloudPendingFullCloses.ToList())
        {
            // atDecisionOpen: evaluated at the decision close = fill-bar open; the ledger is the book at the fill open.
            var fillBarOpenMs = atDecisionOpen ? pc.DecisionOpenMs + h1 : timestampUtcMs;
            if (!atDecisionOpen && timestampUtcMs < pc.DecisionOpenMs + h1) continue;
            if (atDecisionOpen && pc.DecisionOpenMs != timestampUtcMs) continue;
            var pos = open.FirstOrDefault(p => p is not null && string.Equals(p.PositionId, pc.PositionId, StringComparison.Ordinal));
            var inWindow = fillBarOpenMs >= pc.DecisionOpenMs + h1 && fillBarOpenMs < pc.DecisionOpenMs + 2L * h1;
            if (pos is null)
            {
                if (atDecisionOpen)
                {
                    // Defensive branch (IA-CP-i3): on the cBot path the planned CLOSE and this lookup read the same ledger
                    // snapshot, so a position missing at D is never planned for CLOSE in the same evaluation and this branch is
                    // not reached for same-evaluation plans. It stays for a pending close planned on an earlier evaluation whose
                    // position is missing from the book at the fill open: disappeared before the fill => unexecuted.
                    _cloudUnexecutedFullCloseDecisions.Add(pc.DecisionOpenMs);
                }
                else
                {
                    // IA-CP-m3: book observed at the close of the fill bar. Use ClosingTime from broker history.
                    var after = ClosedAtOrAfterFillOpen(pc, fillBarOpenMs, ledger);
                    if (after is true) MissingPositionClosedAtOrAfterFillOpen++;
                    else if (after is false) { MissingPositionClosedBeforeFillOpen++; _cloudUnexecutedFullCloseDecisions.Add(pc.DecisionOpenMs); }
                    else { MissingPositionClosingTimeUnavailable++; _cloudUnexecutedFullCloseDecisions.Add(pc.DecisionOpenMs); }
                }
                _cloudPendingFullCloses.Remove(pc);
                continue;
            }
            if (!inWindow)
            {
                // No executable bar within [closeTime, closeTime + H1): unexecuted, never a late fill.
                _cloudUnexecutedFullCloseDecisions.Add(pc.DecisionOpenMs);
                _cloudPendingFullCloses.Remove(pc);
                continue;
            }
            decimal? fillOpen;
            if (atDecisionOpen)
            {
                if (nextOpenBySymbol is null || !nextOpenBySymbol.TryGetValue(pc.Symbol, out fillOpen))
                {
                    // IA-CP-m6: forming-bar open missing (race), not an explicit unavailable open: defer, do not abort.
                    NextOpenFormingBarMissingDeferred++;
                    continue;
                }
            }
            else
            {
                if (!barBySymbol.TryGetValue(pc.Symbol, out var bar) || bar.Ask < bar.Bid || bar.Bid <= 0m) continue; // wait inside window
                fillOpen = bar.Open;
            }
            var horizonDue = pc.HorizonBars > 0 &&
                (_closedBarTimesBySymbol.TryGetValue(pc.Symbol, out var times) && times.Count > 0
                    ? CleanSlateOrderLabel.ComputeBarsHeldFromClosedBarTimes(pc.EntryTimeUtcMs, fillBarOpenMs, times)
                    : pos.BarsHeld) >= pc.HorizonBars;
            // An explicit unavailable fill open (key present with null / Open=null) remains unexecuted, as before.
            if (fillOpen is not decimal fo || fo <= 0m || horizonDue)
                _cloudUnexecutedFullCloseDecisions.Add(pc.DecisionOpenMs); // no observed open, or horizon exit at the open wins
            _cloudPendingFullCloses.Remove(pc);
        }
        foreach (var e in _cloudPendingEntries.ToList())
        {
            if (atDecisionOpen ? e.DecisionOpenMs != timestampUtcMs : timestampUtcMs < e.DecisionOpenMs + h1) continue;
            var waiting = _cloudPendingFullCloses.Any(pc => pc.DecisionOpenMs == e.DecisionOpenMs);
            if (waiting) continue;
            _cloudPendingEntries.Remove(e);
            var abort = _cloudUnexecutedFullCloseDecisions.Contains(e.DecisionOpenMs);
            for (var k = 0; k < _cloudHeldEntryIntents.Count; k++)
            {
                var (dOpen, held) = _cloudHeldEntryIntents[k];
                if (dOpen != e.DecisionOpenMs || !string.Equals(held.Symbol, e.Symbol, StringComparison.Ordinal) || held.HorizonBars != e.HorizonHours) continue;
                _cloudHeldEntryIntents.RemoveAt(k);
                k--;
                if (abort) _cloudAbortedEntryIntents.Add(held);
                else if (atDecisionOpen) { _cloudReleasedEntryIntents.Add(held); _cloudReleaseThisBar.Add(held); }
                else
                {
                    // IA-CP-M5 / IA-CP-m7: resolved at the close of the fill bar (open of F+1): the held D intent is stale
                    // (D price/stop/size) and would be appended after F's decision loop, outside F's risk book. Expire it
                    // fail-closed; F's own decision loop decides afresh on the current ledger.
                    _cloudExpiredStaleEntryIntents.Add(held);
                    DeferredHeldEntryIntentsExpiredStale++;
                }
            }
            if (!abort) continue;
            PendingEntryIntentsAbortedOnUnexecutedActiveClose++;
            for (var k = _executiveEmitted.Count - 1; k >= 0; k--)
            {
                var c = _executiveEmitted[k];
                if (c.DecisionTimeUtcMs == e.DecisionOpenMs && string.Equals(c.Candidate.Symbol, e.Symbol, StringComparison.Ordinal) &&
                    c.HorizonHours == e.HorizonHours)
                {
                    _cloudAbortedEmittedCandidates.Add(c);
                    _executiveEmitted.RemoveAt(k);
                    break;
                }
            }
        }
    }

    /// <summary>Canonical executive inputs from a Cloud closed bar (same Core formulas as Mxm.Replay).</summary>
    public static (CausalRlsH1Bar? Bar, ExecutiveInstrumentEconomics Economics) BuildExecutiveInputs(
        CloudBarQuote b, decimal worstStopFraction, bool includeCausalSwap)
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

    /// <summary>EXP-C1 (opt-in) gap layer: bounded causal windows + canonical gap-layer digest; null when OFF or before reconstruction.</summary>
    public ExpC1GapLayer? ExpC1GapLayer => _expC1GapLayer;

    /// <summary>
    /// EXP-C1 (opt-in): per-symbol inputs (bar slippage, Bid-only causal gap window), effective peak and committed margin of the
    /// open broker positions; free margin = equity - used margin on every surface (Replay, Cloud, Wave2Eval: same definition).
    /// </summary>
    private static ExecutiveSnapshot WithExpC1Inputs(ExecutiveSnapshot snapshot, IReadOnlyList<CloudBarQuote> bars, long decisionMs,
        ExpC1GapLayer layer, decimal peakEquityEur, decimal usedMarginEur)
    {
        var inputs = new Dictionary<string, ExpC1InstrumentInputs>(bars.Count, StringComparer.Ordinal);
        foreach (var b in bars)
            inputs[b.Symbol] = ExpC1CausalConstraintCleanup.BuildInputs(b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits,
                b.MarginPerUnitEur, b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice, layer.Profile(b.Symbol, b.AssetClass, decisionMs));
        return snapshot with { ExpC1Inputs = inputs, ExpC1PeakEquityEur = peakEquityEur, ExpC1UsedMarginEur = usedMarginEur };
    }

    /// <summary>EXP-C1 (opt-in): committed margin of the OTHER open broker positions (shadow reconstruction of an existing entry).</summary>
    private static decimal ExpC1OtherPositionsMarginEur(CloudBrokerLedgerSnapshot ledger, CloudBrokerOpenPositionRaw pos)
    {
        decimal m = 0m;
        foreach (var p in ledger.OpenPositions)
            if (p is not null && !string.Equals(p.PositionId, pos.PositionId, StringComparison.Ordinal)) m += Math.Max(0m, p.MarginEur);
        return m;
    }

    /// <summary>EXP-C1 (opt-in) AUTO-01: warmup feeds the bounded window exactly like EvaluateClosedBarTimestamp (Bid open/close).</summary>
    private void ObserveExpC1WarmupGap(CloudBarQuote gb) =>
        _expC1GapLayer?.Observe(gb.Symbol, gb.AssetClass, gb.TimestampUtcMs, gb.Open, gb.Bid);

    private (List<CausalRlsH1Bar> Bars, Dictionary<string, ExecutiveInstrumentEconomics> Economics) BuildExecutiveSlice(
        IReadOnlyList<CloudBarQuote> bars)
    {
        var h1 = new List<CausalRlsH1Bar>(bars.Count);
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(bars.Count, StringComparer.Ordinal);
        for (var i = 0; i < bars.Count; i++)
        {
            var (bar, e) = BuildExecutiveInputs(bars[i], _executive.WorstStopFraction, includeCausalSwap: true);
            if (bar.HasValue) h1.Add(bar.Value);
            econ[bars[i].Symbol] = e;
        }
        return (h1, econ);
    }
    public CrossMarketIntelligenceEngine CrossMarket => _crossMarket;
    public ShadowCounterfactualReplay ShadowReplay => _shadowReplay;
    public DynamicUniverseEligibilityConfig DynamicUniverseConfig => _dynamicUniverseConfig;
    public decimal InferredInitialBalanceEur => _inferredInitialBalanceEur;
    public decimal MaxDrawdownFraction => _maxDrawdownFraction;

    public CloudDiagnosticSnapshot BuildDiagnosticSnapshot() => new(
        State: State,
        CanOpenNewRisk: CanOpenNewRisk,
        HaltReason: HaltReason,
        LastBarTimestampUtcMs: _lastBarTimestampUtcMs,
        PeakSnapshot: _peakEngine?.Snapshot(),
        MaxDrawdownFraction: _maxDrawdownFraction,
        DynamicUniverse: _observability.BuildDynamicUniverseSummary(_config.EnforceDynamicUniverseGate),
        ShadowCounterfactual: _observability.BuildShadowSummary(_shadowReplay),
        CrossMarket: _observability.BuildCrossMarketSummary(_crossMarket));

    /// <summary>
    /// Stateless startup / restart reconstruction from native broker surfaces (Account, Transactions,
    /// History, Positions). ZERO LocalStorage. Fail-closed: any invalid ledger halts new risk and
    /// flags all open positions for immediate FloorGuard protection.
    /// </summary>
    /// <summary>
    /// Transitions adapter into explicit Reconstructing fail-closed state (CanOpenNewRisk = false)
    /// while bounded async M1/FX history acquisition is in progress (P0.1).
    /// </summary>
    public void BeginReconstructing(string reason = "HISTORICAL_PEAK_RECONSTRUCTING")
    {
        State = CloudStatelessOperationalState.Reconstructing;
        HaltReason = reason;
    }

    /// <summary>
    /// Explicitly transitions the adapter into HaltedFailClosed (CanOpenNewRisk = false)
    /// when live broker contract resolution or observation fails closed (R1-B3).
    /// </summary>
    public void HaltFailClosed(string reason)
    {
        State = CloudStatelessOperationalState.HaltedFailClosed;
        HaltReason = string.IsNullOrWhiteSpace(reason) ? "FAIL_CLOSED_HALT" : reason;
    }

    public CloudStartupReconstructionResult ReconstructFromBrokerLedger(
        CloudBrokerLedgerSnapshot ledger,
        decimal? initialBalanceOverrideEur = null,
        IReadOnlyDictionary<string, CloudBarQuote>? currentBars = null,
        IReadOnlyDictionary<string, HistoricalSymbolCoverage>? historicalCoverage = null,
        bool requireHistoricalPeakCoverage = false,
        PreFlowMarketEvidence? preFlowEvidence = null,
        long? peakAsOfUtcMs = null)
    {
        // R1-M1: Cleanly reset ALL derived per-session state so stop/restart reconstruction
        // never leaks prior ShadowReplay/CrossMarket/MhTsr state or stale _lastBarTimestampUtcMs.
        _seenCashFlows.Clear();
        _seenDeals.Clear();
        _lastBarBySymbol.Clear();
        _observedBarCountBySymbol.Clear();
        _managementBarHistory.Clear();
        _breakerSigmaPerUnitByLabel.Clear();
        LastReconstructedBreaker = null;
        BreakerUnpriceableCycleCount = 0;
        // PR #1279 AUTO-01: the causal rotation gap history is derived state; a restart reconstruction must rebuild it
        // only from the closed-bar history replayed after reconstruction, never leak gaps observed before the restart.
        _causalGapBySymbol.Clear();
        _causalGapAssetClassBySymbol.Clear();
        // EXP-C1 (opt-in): bounded causal gap window rebuilt only from bars replayed after reconstruction; null when OFF.
        _expC1GapLayer = _config.ExpC1CausalConstraintCleanup ? new ExpC1GapLayer() : null;
        _ewmaRangeFracBySymbol.Clear();
        _closedBarTimesBySymbol.Clear();
        _activeManagementDecisions.Clear();
        _activeManagementBudgets.Clear();
        _cloudPendingFullCloses.Clear();
        _cloudPendingEntries.Clear();
        _cloudUnexecutedFullCloseDecisions.Clear();
        _cloudAbortedEmittedCandidates.Clear();
        _cloudHeldEntryIntents.Clear();
        _cloudAbortedEntryIntents.Clear();
        _cloudReleasedEntryIntents.Clear();
        _cloudReleaseThisBar.Clear();
        _cloudExpiredStaleEntryIntents.Clear();
        DeferredHeldEntryIntentsExpiredStale = 0;
        NextOpenFormingBarMissingDeferred = 0;
        MissingPositionClosedAtOrAfterFillOpen = 0;
        MissingPositionClosedBeforeFillOpen = 0;
        MissingPositionClosingTimeUnavailable = 0;
        PendingEntryIntentsAbortedOnUnexecutedActiveClose = 0;
        _observability.Reset();
        _mhTsr = new MhTsrEngine(_config.MhTsrConfig);
        _executive = new NativeExecutiveAuthority(_config.ExecutiveSignalConfig, _config.UniversePartitionConfig, _config.MacroMicroConfig, _config.IntradayConfig,
            _config.ExpC1CausalConstraintCleanup);
        _executiveDecisions.Clear();
        _executiveEmitted.Clear();
        _crossMarket = new CrossMarketIntelligenceEngine(_config.CrossMarketConfig ?? new CrossMarketConfig());
        _shadowReplay = new ShadowCounterfactualReplay(_config.ShadowReplayConfig ?? new ShadowReplayConfig());
        _lastBarTimestampUtcMs = long.MinValue;
        _stepBarIndex = 0L;
        IsMhTsrWarmedUp = false;
        _peakEngine = null;
        _allocator = null;
        _inferredInitialBalanceEur = 0m;
        _startupInitialBalanceOverrideEur = initialBalanceOverrideEur;
        _lateEvidenceReanchorCount = 0;
        _lateEvidenceResuspensionCount = 0;
        _liveObservedEquityAnchors.Clear();
        _maxDrawdownFraction = 0m;
        _startupHistoricalCoverage = historicalCoverage;
        _sessionPreFlowEvidence = preFlowEvidence;
        _sessionStartCapturedAtUtcMs = ledger.CapturedAtUtcMs;
        _restartParityShadowEnabled = requireHistoricalPeakCoverage;
        _liveHistoricalCoverage = null;
        _liveCoverageRefreshFailure = null;
        _restartParityHoldReason = null;
        _restartParityAdoptionCount = 0;
        _restartParityStateAdoptionOnRefusalCount = 0;
        _restartParityAuthorityUnknownReason = null;
        _restartParityAuthorityUnknownCount = 0;

        var outcome = CleanSlateBrokerLedgerBridge.ReconstructEngine(
            _config.Mode,
            ledger,
            initialBalanceOverrideEur,
            _config.Provenance,
            preFlowEvidence,
            liveObservedEquityAnchors: null,
            peakCoverageRequirement: new PreFlowPeakCoverageRequirement(historicalCoverage, _sessionStartCapturedAtUtcMs));

        if (!outcome.IsValid || outcome.Engine is null)
        {
            State = CloudStatelessOperationalState.HaltedFailClosed;
            HaltReason = outcome.FailureReason ?? "STATELESS_RECONSTRUCTION_FAILED";
            return new CloudStartupReconstructionResult(
                State: State,
                CanOpenNewRisk: false,
                HaltReason: HaltReason,
                InferredInitialBalanceEur: outcome.InferredInitialBalanceEur,
                PeakSnapshot: outcome.Snapshot,
                ImmediateFloorGuardCloseIds: CollectAllExposureIds(ledger));
        }

        _peakEngine = outcome.Engine;
        _allocator = new DualModeContinuousRiskAllocator(_peakEngine, _config.RiskConfig);
        _inferredInitialBalanceEur = outcome.InferredInitialBalanceEur;

        // P0.1: Incorporate historical floating peak MFE upper bounds + Transaction.MaxEquity floors.
        var intervals = CleanSlateBrokerLedgerBridge.ExtractHistoricalPositionIntervals(ledger);
        var txFloors = CleanSlateBrokerLedgerBridge.ExtractTransactionFloors(ledger);
        if (historicalCoverage is not null || requireHistoricalPeakCoverage || txFloors.Count > 0)
        {
            var effectivePositions = (historicalCoverage is not null || requireHistoricalPeakCoverage)
                ? intervals
                : Array.Empty<HistoricalPositionInterval>();
            var peakInput = new HistoricalFloatingPeakInput(
                Mode: _config.Mode,
                InitialBalanceEur: _inferredInitialBalanceEur,
                OrderedCashFlows: outcome.OrderedCashFlows,
                OrderedDeals: outcome.OrderedDeals,
                Positions: effectivePositions,
                SymbolCoverage: historicalCoverage ?? new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal),
                // IA-1285-M3: the OnBar restart-parity shadow reconstructs up to the close of the evaluated bar (never before capture).
                AsOfUtcMs: peakAsOfUtcMs is long pa && pa > ledger.CapturedAtUtcMs ? pa : ledger.CapturedAtUtcMs,
                CurrentEquityEur: ledger.EquityEur,
                TransactionFloors: txFloors,
                ExposureWindows: CleanSlateBrokerLedgerBridge.BuildCashFlowExposureWindows(ledger, outcome.OrderedDeals),
                PreEquityIntervalResolver: cf => PreCashFlowEquityIntervalBuilder.Build(
                    cf, CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(ledger, outcome.OrderedDeals), preFlowEvidence,
                    CleanSlateBrokerLedgerBridge.BuildPreFlowBalanceEvents(ledger)),
                IntrabarBarPeriodMs: _config.RestartGradeIntrabarPeak ? _config.BarPeriodMs : null);

            var peakResult = HistoricalFloatingPeakReconstructor.Reconstruct(peakInput);
            if (peakResult.PeakNavPerUnit > 0m)
                _peakEngine.ObserveHistoricalPeakNavPerUnit(peakResult.PeakNavPerUnit);

            if (peakResult.HasCoverageGap || !peakResult.CanOpenNewRisk)
            {
                State = CloudStatelessOperationalState.HaltedFailClosed;
                HaltReason = peakResult.FailureReason ?? HistoricalFloatingPeakReconstructor.CoverageGapPrefix;
                RecordMaxDrawdown();
                return new CloudStartupReconstructionResult(
                    State: State,
                    CanOpenNewRisk: false,
                    HaltReason: HaltReason,
                    InferredInitialBalanceEur: _inferredInitialBalanceEur,
                    PeakSnapshot: _peakEngine.Snapshot() with { IsValid = false, FailureReason = HaltReason },
                    ImmediateFloorGuardCloseIds: CollectAllExposureIds(ledger));
            }
        }

        // Record immutable broker prefix (including initial funding transaction when present, MC-26 R1-m2).
        for (var i = 0; i < ledger.CashFlows.Count; i++)
        {
            if (CleanSlateBrokerLedgerBridge.TryParseCashFlow(ledger.CashFlows[i], out var parsedCf, out _) && parsedCf is not null)
                _seenCashFlows[parsedCf.TransactionId] = parsedCf;
        }
        for (var i = 0; i < outcome.OrderedDeals.Count; i++)
            _seenDeals[outcome.OrderedDeals[i].DealId] = outcome.OrderedDeals[i];

        var effectiveBars = currentBars ?? _lastBarBySymbol;
        if (!CleanSlateBrokerLedgerBridge.TryBuildBookExposures(ledger.OpenPositions, ledger.PendingOrders, effectiveBars, out var openExposures, out var expErr))
        {
            State = CloudStatelessOperationalState.HaltedFailClosed;
            HaltReason = expErr ?? "BOOK_EXPOSURES_INVALID";
            return new CloudStartupReconstructionResult(
                State: State,
                CanOpenNewRisk: false,
                HaltReason: HaltReason,
                InferredInitialBalanceEur: _inferredInitialBalanceEur,
                PeakSnapshot: _peakEngine.Snapshot() with { IsValid = false, FailureReason = HaltReason },
                ImmediateFloorGuardCloseIds: CollectAllExposureIds(ledger));
        }

        State = CloudStatelessOperationalState.Operational;
        HaltReason = null;
        RecordLiveObservedEquityAnchor(ledger);
        RecordMaxDrawdown();

        var fgCloseIds = _allocator.FloorGuard(ledger.EquityEur, openExposures);
        RecordMaxDrawdown();

        return new CloudStartupReconstructionResult(
            State: State,
            CanOpenNewRisk: CanOpenNewRisk,
            HaltReason: _peakEngine.EquityAuthorityUnknownReason,
            InferredInitialBalanceEur: _inferredInitialBalanceEur,
            PeakSnapshot: _peakEngine.Snapshot(),
            ImmediateFloorGuardCloseIds: fgCloseIds);
    }

    /// <summary>
    /// Causally warms up MhTsrEngine from historical closed bars during stateless startup/restart.
    /// Matches CleanSlateCoreSession.WarmupMhTsrFromBarHistory bit-exact.
    /// </summary>
    public void WarmupMhTsrFromBars(IReadOnlyList<CloudBarQuote> historicalBars)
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
            var execQuotes = new List<CloudBarQuote>();
            while (i < historicalBars.Count && historicalBars[i].TimestampUtcMs == ts)
            {
                var b = historicalBars[i++];
                ValidateBarQuote(b);
                execQuotes.Add(b);
                if (_config.ExpC1CausalConstraintCleanup) ObserveExpC1WarmupGap(b); // EXP-C1 AUTO-01: same causal gap history after restart
                _lastBarBySymbol[b.Symbol] = b;
                _observedBarCountBySymbol[b.Symbol] = _observedBarCountBySymbol.TryGetValue(b.Symbol, out var cnt) ? cnt + 1 : 1;
                var mid = (b.Bid + b.Ask) / 2m;
                slice.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(b.TimestampUtcMs, mid), b.CostBps));
                cmSlice.Add(new CrossMarketBar(b.Symbol, b.AssetClass, b.TimestampUtcMs, mid));
            }
            if (cmSlice.Count > 0)
            {
                _crossMarket.OnTimestampClosed(ts, cmSlice);
                _observability.RecordCrossMarketClosedTimestamp();
            }
            if (_config.SignalMode == ExecutiveSignalMode.LegacyMhTsr)
                _mhTsr.OnTimestampClosed(ts, slice);
            _executive.WarmupTimestamp(ts, BuildExecutiveSlice(execQuotes).Bars);
            _lastBarTimestampUtcMs = ts;
        }
    }

    /// <summary>
    /// Synchronizes live broker cash-flow transactions (deposits/withdrawals), newly realized deals,
    /// and live equity against the live CashFlowAdjustedPeakEngine without misclassifying withdrawals as DD
    /// or deposits as profit. Never reconstructs from scratch (preserving intraday HWM peaks, MC-26 R1-B1),
    /// never injects final floating PnL onto intermediate delta events (MC-26 R1-B2), resolves same-timestamp
    /// causal ordering from BalanceAfterEur (MC-26 R1-B3), enforces live quotes & valid StopLoss (MC-26 R1-B4),
    /// and verifies immutability of already-seen broker history (MC-26 R1-m2).
    /// </summary>
    public CloudLedgerSyncResult SynchronizeLiveLedgerDelta(
        CloudBrokerLedgerSnapshot currentLedger,
        IReadOnlyDictionary<string, CloudBarQuote>? currentBars = null,
        PreFlowMarketEvidence? preFlowEvidence = null,
        IReadOnlyDictionary<string, HistoricalSymbolCoverage>? historicalCoverage = null)
    {
        // Explicit evidence (newest extraction) becomes the session evidence, so the OnBar internal sync of
        // EvaluateClosedBarTimestamp reads the same evidence as the last explicit sync (never an older/missing one).
        if (preFlowEvidence is not null) _sessionPreFlowEvidence = preFlowEvidence;
        preFlowEvidence ??= _sessionPreFlowEvidence;
        UpdateSessionHistoricalCoverage(historicalCoverage);
        if (State != CloudStatelessOperationalState.Operational || _peakEngine is null || !_peakEngine.IsValid || _allocator is null)
        {
            return BuildHaltedSyncResult(currentLedger, HaltReason ?? "ADAPTER_NOT_OPERATIONAL");
        }
        var unitsAtSyncStart = _peakEngine.Units;

        if (currentLedger is null)
            return HaltAndBuildSyncResult(null, "LEDGER_NULL");
        if (!string.Equals(currentLedger.Currency?.Trim(), CleanSlateBrokerLedgerBridge.CanonicalCurrency, StringComparison.OrdinalIgnoreCase))
            return HaltAndBuildSyncResult(currentLedger, $"NON_EUR_ACCOUNT_CURRENCY:{currentLedger.Currency ?? "NULL"}");
        if (currentLedger.BalanceEur <= 0m)
            return HaltAndBuildSyncResult(currentLedger, "NON_POSITIVE_BROKER_BALANCE");
        if (currentLedger.EquityEur <= 0m)
            return HaltAndBuildSyncResult(currentLedger, "NON_POSITIVE_BROKER_EQUITY");
        if (currentLedger.MarginEur < 0m)
            return HaltAndBuildSyncResult(currentLedger, "NEGATIVE_BROKER_MARGIN");
        if (currentLedger.CashFlows is null || currentLedger.ClosedDeals is null || currentLedger.OpenPositions is null)
            return HaltAndBuildSyncResult(currentLedger, "LEDGER_COLLECTION_NULL");

        var newCashFlows = new List<BrokerCashFlowTransaction>();
        var batchTxIds = new HashSet<long>();
        var matchedSeenCfs = 0;
        for (var i = 0; i < currentLedger.CashFlows.Count; i++)
        {
            var rawCf = currentLedger.CashFlows[i];
            if (rawCf is null)
                return HaltAndBuildSyncResult(currentLedger, "CASHFLOW_NULL");
            if (!batchTxIds.Add(rawCf.TransactionId))
                return HaltAndBuildSyncResult(currentLedger, $"DUPLICATE_TRANSACTION_ID:{rawCf.TransactionId}");
            if (!CleanSlateBrokerLedgerBridge.TryParseCashFlow(rawCf, out var parsedCf, out var err) || parsedCf is null)
                return HaltAndBuildSyncResult(currentLedger, err ?? "CASHFLOW_PARSE_FAILED");

            if (_seenCashFlows.TryGetValue(parsedCf.TransactionId, out var prevCf))
            {
                if (!CashFlowsEqual(prevCf, parsedCf))
                    return HaltAndBuildSyncResult(currentLedger, $"HISTORICAL_CASHFLOW_MUTATED:{parsedCf.TransactionId}");
                matchedSeenCfs++;
                continue;
            }

            if (parsedCf.PreCashFlowEquityEur.HasValue && parsedCf.PreCashFlowEquityEur.Value <= 0m)
                return HaltAndBuildSyncResult(currentLedger, "NON_POSITIVE_PRE_CASH_FLOW_EQUITY");

            newCashFlows.Add(parsedCf);
        }
        if (matchedSeenCfs != _seenCashFlows.Count)
            return HaltAndBuildSyncResult(currentLedger, "HISTORICAL_CASHFLOW_MISSING");

        var newDealsRaw = new List<BrokerRealizedDeal>();
        var batchDealIds = new HashSet<long>();
        var matchedSeenDeals = 0;
        for (var i = 0; i < currentLedger.ClosedDeals.Count; i++)
        {
            var rawDeal = currentLedger.ClosedDeals[i];
            if (rawDeal is null)
                return HaltAndBuildSyncResult(currentLedger, "DEAL_NULL");
            if (!batchDealIds.Add(rawDeal.DealId))
                return HaltAndBuildSyncResult(currentLedger, $"DUPLICATE_DEAL_ID:{rawDeal.DealId}");
            if (!CleanSlateBrokerLedgerBridge.TryParseDeal(rawDeal, out var parsedDeal, out var err) || parsedDeal is null)
                return HaltAndBuildSyncResult(currentLedger, err ?? "DEAL_PARSE_FAILED");

            if (_seenDeals.TryGetValue(parsedDeal.DealId, out var prevDeal))
            {
                if (!DealsImmutableFieldsEqual(prevDeal, parsedDeal))
                    return HaltAndBuildSyncResult(currentLedger, $"HISTORICAL_DEAL_MUTATED:{parsedDeal.DealId}");
                matchedSeenDeals++;
                continue;
            }

            newDealsRaw.Add(parsedDeal);
        }
        if (matchedSeenDeals != _seenDeals.Count)
            return HaltAndBuildSyncResult(currentLedger, "HISTORICAL_DEAL_MISSING");

        newCashFlows.Sort(static (a, b) =>
        {
            var cmp = a.TimestampUtcMs.CompareTo(b.TimestampUtcMs);
            return cmp != 0 ? cmp : a.TransactionId.CompareTo(b.TransactionId);
        });

        // Resolve same-timestamp causal ordering deterministically from BalanceAfterEur (MC-26 R1-B3).
        if (!CleanSlateBrokerLedgerBridge.ResolveSameTimestampCausalOrder(
                _peakEngine.RealizedBalanceEur,
                newCashFlows,
                newDealsRaw,
                out var newDeals,
                out var orderErr))
        {
            return HaltAndBuildSyncResult(currentLedger, orderErr ?? "SAME_TIMESTAMP_CAUSAL_ORDER_FAILED");
        }

        try
        {
            // Apply all delta events directly onto the live _peakEngine (MC-26 R1-B1 & R1-B2):
            // - Simultaneous multi-deal batches settle atomically via ApplyRealizedDealBatch with 0m floating PnL.
            // - Single realized deals settle via ApplyRealizedDeal with 0m floating PnL.
            // - Cash flows settle via ApplyCashFlow with their broker-verified PreCashFlowEquityEur (or 0m floating PnL).
            // - Live mark-to-market equity is observed ONCE after all delta events settle.
            // Gate 1 (2026-12-24): exposure witness from the broker ledger (closed deals + open positions), with the
            // causally resolved phases of already-seen and new deals. Same rule as stateless restart reconstruction.
            var settledForWitness = new List<BrokerRealizedDeal>(_seenDeals.Values);
            settledForWitness.AddRange(newDeals);
            var exposureWindows = CleanSlateBrokerLedgerBridge.BuildCashFlowExposureWindows(currentLedger, settledForWitness);
            var preFlowPositions = CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(currentLedger, settledForWitness);
            var preFlowBalanceEvents = CleanSlateBrokerLedgerBridge.BuildPreFlowBalanceEvents(currentLedger);
            int cfIdx = 0;
            int dealIdx = 0;
            while (cfIdx < newCashFlows.Count || dealIdx < newDeals.Count)
            {
                bool takeDeal;
                if (dealIdx >= newDeals.Count)
                    takeDeal = false;
                else if (cfIdx >= newCashFlows.Count)
                    takeDeal = true;
                else
                {
                    var d = newDeals[dealIdx];
                    var cf = newCashFlows[cfIdx];
                    if (d.TimestampUtcMs < cf.TimestampUtcMs)
                        takeDeal = true;
                    else if (d.TimestampUtcMs > cf.TimestampUtcMs)
                        takeDeal = false;
                    else
                        takeDeal = !d.AfterSameTimestampCashFlows;
                }

                if (takeDeal)
                {
                    var batchTs = newDeals[dealIdx].TimestampUtcMs;
                    var batchAfterCf = newDeals[dealIdx].AfterSameTimestampCashFlows;
                    var batchEnd = dealIdx + 1;
                    while (batchEnd < newDeals.Count &&
                           newDeals[batchEnd].TimestampUtcMs == batchTs &&
                           newDeals[batchEnd].AfterSameTimestampCashFlows == batchAfterCf)
                    {
                        batchEnd++;
                    }

                    if (batchEnd - dealIdx == 1)
                    {
                        var deal = newDeals[dealIdx];
                        // Gate 1: peak-neutral while another exposure is demonstrably open (its floating is unknown here).
                        if (CashFlowExposureWitness.OtherExposureDemonstratedAtDeal(exposureWindows, deal.TimestampUtcMs, deal.AfterSameTimestampCashFlows))
                            _peakEngine.ApplyRealizedDealPeakNeutral(deal);
                        else
                            _peakEngine.ApplyRealizedDeal(deal, remainingOpenFloatingPnlEur: 0m);
                        _seenDeals[deal.DealId] = deal;
                    }
                    else
                    {
                        var batch = newDeals.GetRange(dealIdx, batchEnd - dealIdx);
                        if (CashFlowExposureWitness.OtherExposureDemonstratedAtDeal(exposureWindows, batchTs, batchAfterCf))
                            _peakEngine.ApplyRealizedDealBatchPeakNeutral(batch);
                        else
                            _peakEngine.ApplyRealizedDealBatch(batch, remainingOpenFloatingPnlEur: 0m);
                        for (var b = 0; b < batch.Count; b++)
                            _seenDeals[batch[b].DealId] = batch[b];
                    }

                    dealIdx = batchEnd;
                    RecordMaxDrawdown();
                }
                else
                {
                    var cf = newCashFlows[cfIdx++];
                    // Gate 1: floating 0 only when absence of exposure at the cash-flow moment is demonstrated;
                    // otherwise provisional units at last observed NAV + sticky new-risk suspension (protections kept).
                    if (!cf.PreCashFlowEquityEur.HasValue &&
                        CashFlowExposureWitness.ExposureNotExcludedAtCashFlow(exposureWindows, cf.TimestampUtcMs))
                        _peakEngine.ApplyCashFlowWithUnknownPreEquityResolved(cf, PreCashFlowEquityIntervalBuilder.Build(cf, preFlowPositions, preFlowEvidence, preFlowBalanceEvents));
                    else
                        _peakEngine.ApplyCashFlow(cf, floatingPnlEur: 0m);
                    _seenCashFlows[cf.TransactionId] = cf;
                    RecordMaxDrawdown();
                }
            }

            var balanceDrift = Math.Abs(_peakEngine.RealizedBalanceEur - currentLedger.BalanceEur);
            if (balanceDrift > CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
                return HaltAndBuildSyncResult(currentLedger, "LIVE_BROKER_BALANCE_MISMATCH");

            // Late-evidence remedy R1 + R4 + IA2-M2 (2026-12-24): while the ledger holds ANY cash flow with unknown pre-flow equity
            // whose exposure cannot be excluded, live re-derives the monetary state at every sync with the EXACT stateless restart
            // function on the current ledger + evidence (same rows, same [L, H], same R2 window gate) and adopts it whenever the
            // decision or the units differ:
            //   WC (evidence completes after the flow): live suspended -> re-derivation lifts at the first sync >= t_e (R1/R4).
            //   WD (evidence that live had at the flow is no longer derivable, e.g. Position.Swap now dated >= 24 h after entry, or
            //       tick depth lost): live lifted -> re-derivation refuses -> live suspends too (fail-closed in both modes; the
            //       pre-flow evidence is never persisted locally, ZERO STORAGE LOCAL, and never invented).
            // Both suspended: adopted (same balance-basis units, DD = 1, fail-closed floors, identical refusal reason).
            // Both demonstrated with identical units: live keeps its engine. IA3-M1 (2026-12-24): every re-derivation receives the
            // live-observed broker equity anchors, so an adopted engine (and its R2 gate) never holds a lower pre-flow peak than
            // live demonstrated. No R3: live observations never grant a lift; they only raise the peak the R2 gate must clear.
            if (CashFlowNeedsPreEquityRederivation(currentLedger, exposureWindows))
            {
                // IA3-M1: the live-observed broker equity anchors are re-injected at their own timestamps, so the re-derived
                // engine (and its R2 window gate) can never hold a lower pre-flow peak than the one live demonstrated.
                var retry = CleanSlateBrokerLedgerBridge.ReconstructEngine(
                    _config.Mode, currentLedger, _startupInitialBalanceOverrideEur, _config.Provenance, preFlowEvidence,
                    _liveObservedEquityAnchors.ConvertAll(static x => x.Anchor),
                    new PreFlowPeakCoverageRequirement(_startupHistoricalCoverage, _sessionStartCapturedAtUtcMs));
                if (retry.IsValid && retry.Engine is { IsValid: true } re &&
                    Math.Abs(re.RealizedBalanceEur - currentLedger.BalanceEur) <= CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
                {
                    var wasUnknown = _peakEngine.EquityAuthorityUnknown;
                    var adopt = wasUnknown != re.EquityAuthorityUnknown || re.EquityAuthorityUnknown ||
                                Math.Abs(re.Units - _peakEngine.Units) > RederivationUnitsTolerance;
                    if (adopt)
                    {
                        _peakEngine = re;
                        _allocator = new DualModeContinuousRiskAllocator(_peakEngine, _config.RiskConfig);
                        if (wasUnknown && !re.EquityAuthorityUnknown) _lateEvidenceReanchorCount++;
                        if (!wasUnknown && re.EquityAuthorityUnknown) _lateEvidenceResuspensionCount++;
                    }
                }
                else
                {
                    // Re-derivation itself failed: never keep a lift that restart could not reproduce.
                    if (!_peakEngine.EquityAuthorityUnknown)
                    {
                        _peakEngine.MarkEquityAuthorityUnknown(CashFlowExposureWitness.UnknownPreEquityReasonPrefix + ":REDERIVATION_FAILED:" + (retry.FailureReason ?? "UNKNOWN"));
                        _lateEvidenceResuspensionCount++;
                    }
                }
            }

            // IA-1285-M3: with the restart-parity shadow active (cBot), the bar-quote excursion is a WITNESS only: the intrabar peak
            // enters live exclusively through the restart-grade reconstruction (same function, same broker data as a restart), so a
            // live-only peak source can never make live diverge from restart. Without the shadow (Replay-parity harness), it applies.
            decimal? intrabarWitnessNav = null;
            if (_observeIntrabarOnThisSync && _intrabarStepBars is not null)
                intrabarWitnessNav = ObserveIntrabarFloatingPeak(currentLedger, _intrabarStepBars, _intrabarStepTimestampUtcMs, unitsAtSyncStart,
                    witnessOnly: _restartParityShadowEnabled);
            _peakEngine.ObserveEquity(currentLedger.EquityEur);
            RecordLiveObservedEquityAnchor(currentLedger);
            RecordMaxDrawdown();

            var effectiveBars = currentBars ?? _lastBarBySymbol;
            ApplyRestartParityShadow(currentLedger, effectiveBars, preFlowEvidence);
            if (intrabarWitnessNav is decimal witnessNav && _restartParityShadowEnabled)
            {
                _intrabarPeakWitnessOnlyCount++;
                if (_peakEngine is { IsValid: true } pe && witnessNav > pe.PeakNavPerUnit)
                {
                    _intrabarWitnessAboveRestartCount++;
                    _intrabarWitnessMaxExcessNavPerUnit = Math.Max(_intrabarWitnessMaxExcessNavPerUnit, witnessNav - pe.PeakNavPerUnit);
                }
            }
            if (!CleanSlateBrokerLedgerBridge.TryBuildBookExposures(currentLedger.OpenPositions, currentLedger.PendingOrders, effectiveBars, out var openExposures, out var expErr))
                return HaltAndBuildSyncResult(currentLedger, expErr ?? "BOOK_EXPOSURES_INVALID");

            var fgCloseIds = _allocator.FloorGuard(currentLedger.EquityEur, openExposures);
            RecordMaxDrawdown();

            return new CloudLedgerSyncResult(
                State: State,
                CanOpenNewRisk: CanOpenNewRisk,
                HaltReason: _peakEngine.EquityAuthorityUnknownReason ?? _restartParityHoldReason,
                NewCashFlowsApplied: newCashFlows.Count,
                NewDealsApplied: newDeals.Count,
                PeakSnapshot: BuildReportedPeakSnapshot(),
                FloorGuardCloseIds: fgCloseIds);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            return HaltAndBuildSyncResult(currentLedger, ex.Message);
        }
    }

    /// <summary>
    /// Performs strictly causal MhTsrEngine warmup from historical closed bars (ordered by ascending timestamp).
    /// Zero lookahead: only closed bars strictly older than the current bar are fed.
    /// </summary>
    public int WarmupClosedBars(IReadOnlyList<(long TimestampUtcMs, IReadOnlyList<CloudBarQuote> Bars)> historicalSteps)
    {
        if (historicalSteps is null || historicalSteps.Count == 0)
        {
            IsMhTsrWarmedUp = true;
            return 0;
        }

        var fed = 0;
        for (var s = 0; s < historicalSteps.Count; s++)
        {
            var (ts, bars) = historicalSteps[s];
            if (bars is null || bars.Count == 0 || ts <= _lastBarTimestampUtcMs)
                continue;

            var mhBars = new List<MhTsrSymbolBar>(bars.Count);
            var cmBars = new List<CrossMarketBar>(bars.Count);
            var execQuotes = new List<CloudBarQuote>(bars.Count);
            for (var i = 0; i < bars.Count; i++)
            {
                var b = bars[i];
                if (b is null || b.Bid <= 0m || b.Ask < b.Bid)
                    continue;
                execQuotes.Add(b);
                if (_config.ExpC1CausalConstraintCleanup) ObserveExpC1WarmupGap(b); // EXP-C1 AUTO-01: same causal gap history after restart
                var mid = (b.Bid + b.Ask) / 2m;
                mhBars.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(ts, mid), b.CostBps));
                cmBars.Add(new CrossMarketBar(b.Symbol, b.AssetClass, ts, mid));
                _lastBarBySymbol[b.Symbol] = b;
                _observedBarCountBySymbol[b.Symbol] = _observedBarCountBySymbol.TryGetValue(b.Symbol, out var cnt) ? cnt + 1 : 1;
            }
            RecordManagementBarHistory(ts, execQuotes);

            if (mhBars.Count > 0)
            {
                _crossMarket.OnTimestampClosed(ts, cmBars);
                _observability.RecordCrossMarketClosedTimestamp();
                if (_config.SignalMode == ExecutiveSignalMode.LegacyMhTsr)
                    _mhTsr.OnTimestampClosed(ts, mhBars);
                _executive.WarmupTimestamp(ts, BuildExecutiveSlice(execQuotes).Bars);
                _lastBarTimestampUtcMs = ts;
                fed++;
            }
        }

        IsMhTsrWarmedUp = true;
        return fed;
    }

    /// <summary>Wave2Eval GapQ99 of the causal H1 gap history; falls back to the bar reserve only if the symbol was never observed.</summary>
    private decimal RotationGapFractionQ99(string symbol, decimal barGap) =>
        _causalGapBySymbol.TryGetValue(symbol, out var g)
            ? CleanSlateCausalGapReserve.GapQ99(g, _causalGapAssetClassBySymbol.GetValueOrDefault(symbol, string.Empty))
            : barGap;

    private void RecordManagementBarHistory(long ts, IReadOnlyList<CloudBarQuote> bars)
    {
        if (bars.Count == 0) return;
        if (_managementBarHistory.Count > 0 && _managementBarHistory[^1].TimestampUtcMs >= ts) return;
        var copy = new List<CloudBarQuote>(bars.Count);
        for (var i = 0; i < bars.Count; i++)
        {
            var b = bars[i];
            if (b is null || b.Bid <= 0m || b.Ask < b.Bid) continue;
            copy.Add(b);
            var mid = (b.Bid + b.Ask) / 2m;
            if (mid > 0m && b.High >= b.Low)
            {
                var rngFrac = (double)((b.High - b.Low) / mid);
                _ewmaRangeFracBySymbol[b.Symbol] = _ewmaRangeFracBySymbol.TryGetValue(b.Symbol, out var prev)
                    ? 0.1d * rngFrac + 0.9d * prev
                    : rngFrac;
            }
            if (!_closedBarTimesBySymbol.TryGetValue(b.Symbol, out var times))
            {
                times = new List<long>();
                _closedBarTimesBySymbol[b.Symbol] = times;
            }
            times.Add(ts);
        }
        if (copy.Count > 0) _managementBarHistory.Add((ts, copy));
    }

    /// <summary>Entry-time volatility (bps): EWMA range fraction after the last closed bar with open &lt;= entryTime (Wave2Eval entry fill bar).</summary>
    private double ReconstructEntryVolatilityBps(string symbol, long entryTimeUtcMs)
    {
        double? ewma = null;
        foreach (var (ts, bars) in _managementBarHistory)
        {
            if (ts > entryTimeUtcMs) break;
            foreach (var b in bars)
            {
                if (!string.Equals(b.Symbol, symbol, StringComparison.Ordinal)) continue;
                var mid = (b.Bid + b.Ask) / 2m;
                if (mid > 0m && b.High >= b.Low)
                {
                    var rngFrac = (double)((b.High - b.Low) / mid);
                    ewma = ewma.HasValue ? 0.1d * rngFrac + 0.9d * ewma.Value : rngFrac;
                }
            }
        }
        return ewma.HasValue && ewma.Value > 0d ? ewma.Value * 10_000d : 25d;
    }

    /// <summary>
    /// AUTO-01 reconstruction of the entry economics of an existing broker position: replays a SHADOW executive authority
    /// over the retained causal closed-bar history up to the label signal timestamp and prices the admitted candidate.
    /// Returns null when the entry cannot be reconstructed (history starts after the signal, label absent, signal absent).
    /// </summary>
    private decimal? ReconstructInitialExpectedEdgeEur(CloudBrokerOpenPositionRaw pos, CleanSlateParsedOrderLabel label, decimal equityEur) =>
        ReconstructInitialExpectedEdgeEurCore(pos, label, equityEur, 0m);

    // EXP-C1 (opt-in): the shadow receives the used margin of the OTHER open positions (as the live entry decision did).
    private decimal? ReconstructInitialExpectedEdgeEurCore(CloudBrokerOpenPositionRaw pos, CleanSlateParsedOrderLabel label, decimal equityEur, decimal expC1UsedMarginEur)
    {
        if (_managementBarHistory.Count == 0 || _managementBarHistory[0].TimestampUtcMs > label.SignalTimestampUtcMs)
            return null;
        var shadow = new NativeExecutiveAuthority(_config.ExecutiveSignalConfig, _config.UniversePartitionConfig, _config.MacroMicroConfig, _config.IntradayConfig,
            _config.ExpC1CausalConstraintCleanup);
        // EXP-C1 (opt-in): the shadow rebuilds its own bounded windows from the same bar history (no look-ahead); null when OFF.
        var shadowGaps = _config.ExpC1CausalConstraintCleanup ? new ExpC1GapLayer() : null;
        foreach (var (ts, bars) in _managementBarHistory)
        {
            if (ts > label.SignalTimestampUtcMs) break;
            if (shadowGaps is not null) foreach (var gb in bars) shadowGaps.Observe(gb.Symbol, gb.AssetClass, gb.TimestampUtcMs, gb.Open, gb.Bid);
            var slice = BuildExecutiveSlice(bars);
            if (ts < label.SignalTimestampUtcMs)
            {
                shadow.WarmupTimestamp(ts, slice.Bars);
                continue;
            }
            var shadowSnapshot = new ExecutiveSnapshot(ts, slice.Bars, equityEur, slice.Economics);
            // Same peak / committed-margin definitions as the live decision (other open positions' margin; free = E - used).
            if (shadowGaps is not null)
                shadowSnapshot = WithExpC1Inputs(shadowSnapshot, bars, ts, shadowGaps, Math.Max(_peakEngine?.EffectivePeakEquityEur ?? equityEur, equityEur), expC1UsedMarginEur);
            var set = shadow.Decide(shadowSnapshot);
            foreach (var sig in set.ExecutableSignals)
            {
                if (!string.Equals(sig.Symbol, pos.Symbol, StringComparison.Ordinal) || sig.Direction != pos.Direction ||
                    sig.HorizonHours != label.HorizonBars)
                    continue;
                CloudBarQuote? bar = null;
                foreach (var b in bars) if (string.Equals(b.Symbol, pos.Symbol, StringComparison.Ordinal)) { bar = b; break; }
                if (bar is null) return null;
                var cand = CleanSlateBrokerLedgerBridge.BuildCandidateFromExecutive(bar, sig);
                if (cand is null) return null;
                return Math.Max(0m, (cand.ExpectedGrossPerUnitEur - cand.ExpectedCostPerUnitEur) * pos.VolumeUnits);
            }
            return null;
        }
        return null;
    }

    /// <summary>Wave 1A-2: last family breaker state rebuilt from the broker History (null before the first native evaluation).</summary>
    public CleanSlateBreakerState? LastReconstructedBreaker { get; private set; }

    /// <summary>Wave 1A-2: MXM-labelled cycles inside the breaker window whose σ at entry could not be rebuilt (→ fail-closed trip).</summary>
    public int BreakerUnpriceableCycleCount { get; private set; }

    /// <summary>Wave 1A-2 (checks): memoized σ_cycle per unit at entry rebuilt for an order label (null = not reconstructable / not yet resolved).</summary>
    internal decimal? BreakerSigmaPerUnitForLabel(string label) =>
        _breakerSigmaPerUnitByLabel.TryGetValue(label, out var v) ? v : null;

    /// <summary>
    /// Wave 1A-2 (E452) stateless family circuit breaker. For the closed bar whose open is <paramref name="stepTimestampUtcMs"/> the
    /// evaluation instant is its close (open + BarPeriodMs, IA-1285-M2 broker stamping), so the trailing window is
    /// (close − WindowMs, close] on broker close times — exactly Replay's (ts − WindowMs, ts] on bar-open stamps.
    /// Every MXM-labelled closed deal (MXM/CS/H{h}/{sym}/{dir}/{signalTs}) is one cycle; realized NET IR =
    /// CleanSlateFamilyCircuitBreaker.ClosedCycleNetIr(broker NetProfit, σ_cycle per unit at entry, closed volume). σ per unit at entry is
    /// rebuilt by a SHADOW executive replayed over the retained causal closed bars up to the label signal timestamp and priced with the
    /// same candidate builder as the live entry (identical to Replay's CleanSlateCandidate.SigmaCyclePerUnitEur). Deals without an MXM
    /// label are not family cycles. If an in-window MXM cycle cannot be priced (history starts after its signal, signal absent),
    /// the breaker fails CLOSED (tripped). No new parameter; ZERO LocalStorage.
    /// </summary>
    public CleanSlateBreakerState ReconstructFamilyBreaker(long stepTimestampUtcMs, CloudBrokerLedgerSnapshot ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var period = _config.BarPeriodMs > 0L ? _config.BarPeriodMs : 3_600_000L;
        var nowMs = stepTimestampUtcMs + period;
        var windowStartExclusive = nowMs - CleanSlateFamilyCircuitBreaker.WindowMs;
        var inWindow = new List<(long Ts, long DealId, CloudBrokerDealRaw Deal, CleanSlateParsedOrderLabel Label)>();
        if (ledger.ClosedDeals is not null)
        {
            for (var i = 0; i < ledger.ClosedDeals.Count; i++)
            {
                var d = ledger.ClosedDeals[i];
                if (d is null || d.TimestampUtcMs > nowMs || d.TimestampUtcMs <= windowStartExclusive) continue;
                if (!CleanSlateOrderLabel.TryParse(d.Label, out var label) || label is null) continue;
                inWindow.Add((d.TimestampUtcMs, d.DealId, d, label));
            }
        }
        inWindow.Sort(static (x, y) => x.Ts != y.Ts ? x.Ts.CompareTo(y.Ts) : x.DealId.CompareTo(y.DealId));
        ResolveBreakerSigmaPerUnit(inWindow.ConvertAll(static x => x.Label), ledger.EquityEur);

        var cycles = new List<(long CloseUnixMs, double NetIr)>(inWindow.Count);
        var unpriceable = 0;
        foreach (var (ts, _, deal, label) in inWindow)
        {
            var units = deal.VolumeUnits ?? 0m;
            if (!_breakerSigmaPerUnitByLabel.TryGetValue(label.RawLabel, out var sigmaPerUnit) || sigmaPerUnit is not { } spu || spu <= 0m ||
                units <= 0m || !string.Equals(deal.Symbol, label.Symbol, StringComparison.Ordinal))
            {
                unpriceable++;
                continue;
            }
            cycles.Add((ts, CleanSlateFamilyCircuitBreaker.ClosedCycleNetIr(deal.NetProfitEur, spu, units)));
        }
        var state = unpriceable > 0
            ? CleanSlateFamilyCircuitBreaker.FailClosedUnpriceable(inWindow.Count)
            : CleanSlateFamilyCircuitBreaker.Evaluate(nowMs, cycles);
        LastReconstructedBreaker = state;
        BreakerUnpriceableCycleCount = unpriceable;
        return state;
    }

    /// <summary>
    /// Wave 1A-2: one SHADOW executive pass over the retained causal closed bars resolves σ_cycle per unit at entry for every
    /// not-yet-memoized label (same shadow construction as ReconstructInitialExpectedEdgeEurCore). The shadow's engine state is a
    /// function of the bars only, so σ_H of the (symbol, horizon, direction) signal equals the live entry's; the candidate is priced
    /// on the signal bar by the same builder. A label whose signal precedes the retained history, or whose signal is absent, maps to null.
    /// </summary>
    private void ResolveBreakerSigmaPerUnit(List<CleanSlateParsedOrderLabel> labels, decimal equityEur)
    {
        if (_managementBarHistory.Count == 0) return;
        var lastHistoryTs = _managementBarHistory[^1].TimestampUtcMs;
        var firstHistoryTs = _managementBarHistory[0].TimestampUtcMs;
        var wanted = new Dictionary<long, List<CleanSlateParsedOrderLabel>>();
        var maxTs = long.MinValue;
        foreach (var l in labels)
        {
            if (_breakerSigmaPerUnitByLabel.ContainsKey(l.RawLabel) || l.SignalTimestampUtcMs > lastHistoryTs) continue;
            if (l.SignalTimestampUtcMs < firstHistoryTs) { _breakerSigmaPerUnitByLabel[l.RawLabel] = null; continue; }
            if (!wanted.TryGetValue(l.SignalTimestampUtcMs, out var list)) { list = new List<CleanSlateParsedOrderLabel>(); wanted[l.SignalTimestampUtcMs] = list; }
            if (!list.Exists(x => string.Equals(x.RawLabel, l.RawLabel, StringComparison.Ordinal))) list.Add(l);
            if (l.SignalTimestampUtcMs > maxTs) maxTs = l.SignalTimestampUtcMs;
        }
        if (wanted.Count == 0) return;
        var shadow = new NativeExecutiveAuthority(_config.ExecutiveSignalConfig, _config.UniversePartitionConfig, _config.MacroMicroConfig, _config.IntradayConfig,
            _config.ExpC1CausalConstraintCleanup);
        var shadowGaps = _config.ExpC1CausalConstraintCleanup ? new ExpC1GapLayer() : null;
        foreach (var (ts, bars) in _managementBarHistory)
        {
            if (ts > maxTs) break;
            if (shadowGaps is not null) foreach (var gb in bars) shadowGaps.Observe(gb.Symbol, gb.AssetClass, gb.TimestampUtcMs, gb.Open, gb.Bid);
            var slice = BuildExecutiveSlice(bars);
            if (!wanted.TryGetValue(ts, out var targets))
            {
                shadow.WarmupTimestamp(ts, slice.Bars);
                continue;
            }
            var snapshot = new ExecutiveSnapshot(ts, slice.Bars, equityEur, slice.Economics);
            if (shadowGaps is not null)
                snapshot = WithExpC1Inputs(snapshot, bars, ts, shadowGaps, Math.Max(_peakEngine?.EffectivePeakEquityEur ?? equityEur, equityEur), 0m);
            var set = shadow.Decide(snapshot);
            foreach (var l in targets)
            {
                decimal? sigmaPerUnit = null;
                foreach (var sig in set.ManagementSignals)
                {
                    if (!string.Equals(sig.Symbol, l.Symbol, StringComparison.Ordinal) || sig.Direction != l.Direction || sig.HorizonHours != l.HorizonBars)
                        continue;
                    CloudBarQuote? bar = null;
                    foreach (var b in bars) if (string.Equals(b.Symbol, l.Symbol, StringComparison.Ordinal)) { bar = b; break; }
                    var cand = bar is null ? null : CleanSlateBrokerLedgerBridge.BuildCandidateFromExecutive(bar, sig);
                    sigmaPerUnit = cand?.SigmaCyclePerUnitEur;
                    break;
                }
                _breakerSigmaPerUnitByLabel[l.RawLabel] = sigmaPerUnit;
            }
        }
        // A wanted signal timestamp with no retained bar (gap in history) is not reconstructable: fail-closed via null.
        foreach (var list in wanted.Values)
            foreach (var l in list)
                _breakerSigmaPerUnitByLabel.TryAdd(l.RawLabel, null);
    }

    private List<CloudActiveManagementIntent> EvaluateActivePositionManagement(
        long timestampUtcMs,
        IReadOnlyDictionary<string, CloudBarQuote> barBySymbol,
        CloudBrokerLedgerSnapshot ledger,
        ExecutiveDecisionSet execSet)
    {
        var intents = new List<CloudActiveManagementIntent>();
        if (ledger.OpenPositions is null || ledger.OpenPositions.Count == 0) return intents;

        // main 5ff3af1f (PR #1276, E14/E180): Wave2Eval feeds executiveSet.ManagementSignals to APM (all causal
        // candidates before the entry-admission filters). Entries and rotation candidates stay on ExecutableSignals.
        IReadOnlyList<CausalRlsSignalCandidate> managementSignals = execSet.ManagementSignals;

        // Wave 1A (E258 / D1 / E461): APM budget from the single Core authority (same as Replay / Wave2Eval):
        // Σ effective Core WCL of the held book at the live reference price, free risk above F_t = 0.72 × causal peak,
        // free margin under the 50% margin cap (never the broker free margin E − usedMargin).
        // Audit m4: the SAME Core function and the SAME inputs as Replay and the allocator: the Held + Pending book built by
        // CleanSlateBrokerLedgerBridge.TryBuildBookExposures (pending included), live bars over the last causal bars. A missing quote
        // (book not buildable) or an unknown peak is FAIL-CLOSED (zero free margin / risk), never skipped; no "?? equity" peak fallback.
        var equity = ledger.EquityEur;
        var apmBars = new Dictionary<string, CloudBarQuote>(_lastBarBySymbol, StringComparer.Ordinal);
        foreach (var kv in barBySymbol) apmBars[kv.Key] = kv.Value;
        var bookOk = CleanSlateBrokerLedgerBridge.TryBuildBookExposures(ledger.OpenPositions, ledger.PendingOrders, apmBars, out var apmBook, out _);
        var apmPeakKnown = _peakEngine is { IsValid: true, EquityAuthorityUnknown: false } && _peakEngine.FloorEur != decimal.MaxValue;
        var apmBudget = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(_config.RiskConfig, equity,
            apmPeakKnown ? _peakEngine!.EffectivePeakEquityEur : null, bookOk ? apmBook : null, bookComplete: bookOk);
        var freeMargin = apmBudget.FreeMarginEur;
        var freeRisk = apmBudget.FreeRiskBudgetEur;
        _activeManagementBudgets.Add((timestampUtcMs, apmBudget with { FreeMarginEur = freeMargin, FreeRiskBudgetEur = freeRisk })); // exactly what the manager receives

        var competing = new List<CompetingCandidateSnapshot>();
        foreach (var es in execSet.ExecutableSignals)
        {
            if (es.Direction == 0 || !barBySymbol.TryGetValue(es.Symbol, out var cb)) continue;
            if (CleanSlateBrokerLedgerBridge.BuildCandidateFromExecutive(cb, es) is null) continue; // same validity gate as before
            var snap = CleanSlateCompetingCandidatePricing.FromBarTerms(new CleanSlateCompetingCandidateInput(
                cb.Symbol, cb.Bid, cb.Ask, cb.EurPerUnitPerPrice, cb.MinVolumeUnits, cb.MarginPerUnitEur,
                cb.EntryCostPerUnitEur, cb.CloseCostPerUnitEur, cb.MinimumCommissionEur,
                CleanSlateCompetingCandidatePricing.Wave2EvalSlippagePrice((cb.Bid + cb.Ask) / 2m), RotationGapFractionQ99(cb.Symbol, cb.GapFractionQ99), cb.SwapPerDayPerUnitEur, cb.RolloverUtcMinute,
                cb.TripleSwapWeekday, cb.ChargeSwapAtWeekends, timestampUtcMs + 3_600_000L,
                cb.DirectionalSwapLongPerUnitEur, cb.DirectionalSwapShortPerUnitEur, cb.Factor), es, _config.RiskConfig);
            if (snap is not null) competing.Add(snap);
        }

        var ordered = new List<CloudBrokerOpenPositionRaw>(ledger.OpenPositions);
        ordered.Sort((a, b) => string.CompareOrdinal(a.PositionId, b.PositionId));
        foreach (var pos in ordered)
        {
            if (pos is null || string.IsNullOrWhiteSpace(pos.PositionId) || pos.VolumeUnits <= 0m) continue;
            if (!TryManagementBar(pos.Symbol, barBySymbol, out var bar) || bar.Ask < bar.Bid || bar.Bid <= 0m) continue;
            if (!CleanSlateOrderLabel.TryParse(pos.Label, out var label) || label is null)
            {
                intents.Add(new CloudActiveManagementIntent(timestampUtcMs, pos.PositionId, pos.Symbol, pos.Direction,
                    ActivePositionAction.Hold, CleanSlateCausalActiveManagement.ReasonStateUnreconstructed,
                    CleanSlateCausalActiveManagement.ReasonStateUnreconstructed, 0m, pos.VolumeUnits, false, false));
                continue;
            }
            int barsHeld;
            if (_closedBarTimesBySymbol.TryGetValue(pos.Symbol, out var times) && times.Count > 0)
                barsHeld = CleanSlateOrderLabel.ComputeBarsHeldFromClosedBarTimes(pos.EntryTimeUtcMs, timestampUtcMs, times);
            else
                barsHeld = pos.BarsHeld;
            if (timestampUtcMs <= pos.EntryTimeUtcMs || barsHeld >= label.HorizonBars) continue;

            var initialEdge = _expC1GapLayer is null ? ReconstructInitialExpectedEdgeEur(pos, label, equity)
                : ReconstructInitialExpectedEdgeEurCore(pos, label, equity, ExpC1OtherPositionsMarginEur(ledger, pos)); // EXP-C1 (opt-in)
            if (initialEdge is null)
            {
                intents.Add(new CloudActiveManagementIntent(timestampUtcMs, pos.PositionId, pos.Symbol, pos.Direction,
                    ActivePositionAction.Hold, CleanSlateCausalActiveManagement.ReasonStateUnreconstructed,
                    CleanSlateCausalActiveManagement.ReasonStateUnreconstructed, 0m, pos.VolumeUnits, false, false));
                continue;
            }

            var fx = bar.EurPerUnitPerPrice;
            var curPx = pos.Direction > 0 ? bar.Bid : bar.Ask;
            var gross = pos.Direction * (curPx - pos.EntryPrice) * pos.VolumeUnits * fx;
            var exitComm = TrackACostAccounting.EffectiveSideCommissionEur(pos.VolumeUnits * bar.CloseCostPerUnitEur, bar.MinimumCommissionEur);
            var exitSlip = bar.AdverseSlippagePrice * pos.VolumeUnits * fx;
            var unreal = gross - exitComm - exitSlip;
            var riskUsed = apmBudget.RiskOf(pos.PositionId);
            var curVol = _ewmaRangeFracBySymbol.TryGetValue(pos.Symbol, out var rf) && rf > 0d ? rf * 10_000d : 1d;
            var input = new CausalManagedPositionInput(
                PositionId: pos.PositionId,
                Symbol: pos.Symbol,
                Direction: pos.Direction,
                HorizonBars: label.HorizonBars,
                BarsHeld: barsHeld,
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
                MarginUsedEur: Math.Max(0m, pos.MarginEur),
                RiskBudgetUsedEur: riskUsed,
                CurrentVolatilityBps: curVol,
                EntryVolatilityBps: ReconstructEntryVolatilityBps(pos.Symbol, pos.EntryTimeUtcMs),
                BestUnrealizedNetEur: 0m,
                InitialExpectedEdgeEur: initialEdge.Value);
            var dec = CleanSlateCausalActiveManagement.EvaluatePosition(input, managementSignals, competing, freeMargin, freeRisk);
            _activeManagementDecisions.Add((timestampUtcMs, new CausalActiveManagementDecision(pos.PositionId, pos.Symbol, dec)));
            var closeVol = dec.Action == ActivePositionAction.Close ? pos.VolumeUnits
                : dec.Action == ActivePositionAction.Reduce ? dec.CloseVolume : 0m;
            intents.Add(new CloudActiveManagementIntent(timestampUtcMs, pos.PositionId, pos.Symbol, pos.Direction,
                dec.InputValid ? dec.Action : ActivePositionAction.Hold, dec.ExitReason, dec.ReasonCode,
                dec.InputValid ? closeVol : 0m, dec.InputValid ? dec.RemainingVolume : pos.VolumeUnits, dec.InputValid, true));
        }
        return intents;
    }

    private bool TryManagementBar(string symbol, IReadOnlyDictionary<string, CloudBarQuote> barBySymbol, out CloudBarQuote bar)
    {
        if (barBySymbol.TryGetValue(symbol, out var b) || _lastBarBySymbol.TryGetValue(symbol, out b))
        {
            bar = b;
            return b.EurPerUnitPerPrice > 0m;
        }
        bar = null!;
        return false;
    }

    /// <summary>
    /// Statelessly computes deterministic HorizonExit intents from open broker positions by parsing
    /// CleanSlateOrderLabel (MXM/CS/H{h}/{sym}/{dir}/{ts}) and comparing elapsed closed bars against HorizonBars.
    /// Works identically across stop/restart cycles with ZERO LocalStorage.
    /// </summary>
    public static IReadOnlyList<CloudHorizonExitIntent> ComputeHorizonExitIntents(
        long currentBarTimeUtcMs,
        long barPeriodMs,
        IReadOnlyList<CloudBrokerOpenPositionRaw>? openPositions,
        IReadOnlyDictionary<string, IReadOnlyList<long>>? closedBarOpenTimesBySymbol = null,
        IReadOnlyDictionary<string, MarketHoursSchedule>? marketHoursBySymbol = null)
    {
        if (openPositions is null || openPositions.Count == 0 || barPeriodMs <= 0L)
            return Array.Empty<CloudHorizonExitIntent>();

        var exits = new List<CloudHorizonExitIntent>();
        for (var i = 0; i < openPositions.Count; i++)
        {
            var pos = openPositions[i];
            if (pos is null || string.IsNullOrWhiteSpace(pos.PositionId))
                continue;
            if (!CleanSlateOrderLabel.TryParse(pos.Label, out var parsed) || parsed is null)
                continue;

            int barsHeld;
            if (closedBarOpenTimesBySymbol is not null &&
                closedBarOpenTimesBySymbol.TryGetValue(pos.Symbol, out var symClosedTimes) &&
                symClosedTimes is { Count: > 0 })
            {
                barsHeld = CleanSlateOrderLabel.ComputeBarsHeldFromClosedBarTimes(
                    pos.EntryTimeUtcMs, currentBarTimeUtcMs, symClosedTimes);
            }
            else
            {
                MarketHoursSchedule? schedule = null;
                marketHoursBySymbol?.TryGetValue(pos.Symbol, out schedule);
                barsHeld = CleanSlateOrderLabel.ComputeBarsHeld(
                    pos.EntryTimeUtcMs, currentBarTimeUtcMs, barPeriodMs, schedule);
            }
            if (barsHeld >= parsed.HorizonBars)
            {
                exits.Add(new CloudHorizonExitIntent(
                    TimestampUtcMs: currentBarTimeUtcMs,
                    PositionId: pos.PositionId,
                    Symbol: pos.Symbol,
                    Direction: pos.Direction,
                    VolumeUnits: pos.VolumeUnits,
                    HorizonBars: parsed.HorizonBars,
                    BarsHeld: barsHeld,
                    Label: parsed.RawLabel,
                    Reason: "HORIZON_EXIT"));
            }
        }

        return exits;
    }

    /// <summary>
    /// Evaluates dynamic symbol eligibility strictly from actual live runtime equity &amp; free margin
    /// (ZERO hardcoded 300 EUR constant).
    /// </summary>
    public CleanSlateDynamicSymbolEligibilityResult EvaluateDynamicSymbolEligibility(
        CloudBarQuote bar,
        decimal currentEquityEur,
        decimal freeMarginEur)
    {
        ArgumentNullException.ThrowIfNull(bar);
        var floorEur = _peakEngine is { IsValid: true }
            ? BuildReportedPeakSnapshot().FloorEur
            : currentEquityEur;
        return DynamicRuntimeCapitalPolicy.EvaluateSymbolEligibility(
            symbol: bar.Symbol,
            currentEquityEur: currentEquityEur,
            freeMarginEur: freeMarginEur,
            floorEur: floorEur,
            minVolumeUnits: bar.MinVolumeUnits,
            marginPerUnitEur: bar.MarginPerUnitEur,
            entryCostPerUnitEur: bar.EntryCostPerUnitEur,
            closeCostPerUnitEur: bar.CloseCostPerUnitEur,
            minimumCommissionEur: bar.MinimumCommissionEur,
            riskConfig: _config.RiskConfig);
    }

    /// <summary>
    /// Evaluates a closed-bar timestamp using the EXACT same MhTsrEngine + DualModeContinuousRiskAllocator
    /// math as CleanSlateCoreSession.StepTimestamp, ensuring bit-exact Core == Replay == Cloud parity.
    /// Emits pure advisory order intents (ZERO direct broker order transmission).
    /// </summary>
    public CloudBarEvaluationResult EvaluateClosedBarTimestamp(
        long timestampUtcMs,
        IReadOnlyList<CloudBarQuote> barsAtTimestamp,
        CloudBrokerLedgerSnapshot currentLedger,
        CleanSlateBreakerState? breaker = null,
        Func<CloudBarQuote, MhTsrSignal?, CleanSlateCandidate?>? candidateOverride = null,
        Func<string, int, decimal, decimal?>? postSizingMarginEstimator = null,
        Func<string, CloudBarQuote?>? fillTimeQuoteProvider = null,
        IReadOnlyDictionary<string, decimal?>? nextBarOpenBySymbol = null,
        IReadOnlyList<CloudBarQuote>? intrabarRangeBars = null)
    {
        ArgumentNullException.ThrowIfNull(barsAtTimestamp);
        if (barsAtTimestamp.Count == 0)
            throw new ArgumentException("At least one bar is required for a timestamp step.", nameof(barsAtTimestamp));
        if (timestampUtcMs <= _lastBarTimestampUtcMs)
            throw new ArgumentException($"Timestamps must be strictly increasing: {timestampUtcMs} <= {_lastBarTimestampUtcMs}.");

        var barBySymbol = new Dictionary<string, CloudBarQuote>(barsAtTimestamp.Count, StringComparer.Ordinal);
        for (var i = 0; i < barsAtTimestamp.Count; i++)
        {
            var b = barsAtTimestamp[i];
            if (b.TimestampUtcMs != timestampUtcMs)
                throw new ArgumentException($"Bar timestamp {b.TimestampUtcMs} != step timestamp {timestampUtcMs}.");
            ValidateBarQuote(b);
            if (!barBySymbol.TryAdd(b.Symbol, b))
                throw new ArgumentException($"Duplicate symbol {b.Symbol} at timestamp {timestampUtcMs}.");
            _lastBarBySymbol[b.Symbol] = b;
        }
        RecordManagementBarHistory(timestampUtcMs, barsAtTimestamp);
        // Wave 1A-2 (E452): production Cloud now feeds the family circuit breaker. Same Core breaker, same NET/σ unit and same σ
        // (the allocator's SigmaCyclePerUnitEur at entry) as Replay, rebuilt statelessly from the broker History + retained causal
        // bars. Only the native executive path (the cBot path) can rebuild the entry signal; an explicit breaker (tests) wins.
        if (breaker is null && candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority)
            breaker = ReconstructFamilyBreaker(timestampUtcMs, currentLedger);
        // IA-CP-m2: Wave2Eval Phase B2 — pending entries decided on the previous close are abandoned
        // (SKIP_UNEXECUTED_ACTIVE_CLOSE) when a planned full active CLOSE of that close is unexecuted at this open.
        _cloudReleaseThisBar.Clear();
        ResolveUnexecutedActiveCloseAbort(timestampUtcMs, barBySymbol, currentLedger);
        foreach (var gb in barsAtTimestamp)
        {
            if (!_causalGapBySymbol.TryGetValue(gb.Symbol, out var gapState))
            {
                gapState = new CleanSlateCausalGapState();
                _causalGapBySymbol[gb.Symbol] = gapState;
                _causalGapAssetClassBySymbol[gb.Symbol] = CleanSlateCausalGapReserve.NormalizeAssetClass(gb.AssetClass, gb.Symbol);
            }
            CleanSlateCausalGapReserve.ObserveClosedBar(gapState, gb.TimestampUtcMs, gb.Open, gb.Bid, gb.Ask, null, null);
            _expC1GapLayer?.Observe(gb.Symbol, gb.AssetClass, gb.TimestampUtcMs, gb.Open, gb.Bid); // EXP-C1 (opt-in): Bid-only window
        }

        // IA-1285-M1/M2: intrabar observation reads ONLY bars of THIS timestamp: the evaluated bars, plus the real closed-bar OHLC of
        // exposure symbols (cBot MarketData.GetBars) passed in intrabarRangeBars. Range bars are observation-only (never added to the
        // evaluation universe or to _lastBarBySymbol); a range bar replaces an evaluated quote of the same symbol only when that quote
        // declares no observed range.
        var stepBars = new Dictionary<string, CloudBarQuote>(barBySymbol, StringComparer.Ordinal);
        if (intrabarRangeBars is not null)
        {
            var seenRange = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < intrabarRangeBars.Count; i++)
            {
                var rb = intrabarRangeBars[i];
                if (rb is null) continue;
                if (rb.TimestampUtcMs != timestampUtcMs)
                    throw new ArgumentException($"Intrabar range bar timestamp {rb.TimestampUtcMs} != step timestamp {timestampUtcMs}.");
                ValidateBarQuote(rb);
                if (!seenRange.Add(rb.Symbol))
                    throw new ArgumentException($"Duplicate intrabar range symbol {rb.Symbol} at timestamp {timestampUtcMs}.");
                if (!stepBars.TryGetValue(rb.Symbol, out var existing) || (!existing.IntrabarRangeObserved && rb.IntrabarRangeObserved))
                    stepBars[rb.Symbol] = rb;
            }
        }

        CloudLedgerSyncResult sync;
        _observeIntrabarOnThisSync = true;
        _intrabarStepTimestampUtcMs = timestampUtcMs;
        _intrabarStepBars = stepBars;
        _shadowPeakAsOfUtcMs = _config.RestartGradeIntrabarPeak && _config.BarPeriodMs > 0L ? timestampUtcMs + _config.BarPeriodMs - 1L : null;
        try { sync = SynchronizeLiveLedgerDelta(currentLedger, _lastBarBySymbol); }
        finally
        {
            _observeIntrabarOnThisSync = false;
            _intrabarStepBars = null;
            _intrabarStepTimestampUtcMs = long.MinValue;
            _shadowPeakAsOfUtcMs = null;
        }
        if (sync.State != CloudStatelessOperationalState.Operational || _peakEngine is null || !_peakEngine.IsValid || _allocator is null)
        {
            return new CloudBarEvaluationResult(
                State: sync.State,
                CanOpenNewRisk: false,
                HaltReason: sync.HaltReason,
                PeakSnapshot: sync.PeakSnapshot,
                FloorGuardCloseIds: sync.FloorGuardCloseIds,
                Decisions: Array.Empty<CloudEvaluatedDecision>(),
                AdvisoryOrderIntents: Array.Empty<CloudAdvisoryOrderIntent>());
        }

        // Advance CrossMarket, ShadowCounterfactualReplay (causal maturity), and MhTsrEngine strictly causally.
        _stepBarIndex++;
        var mhBars = new List<MhTsrSymbolBar>(barsAtTimestamp.Count);
        var cmBars = new List<CrossMarketBar>(barsAtTimestamp.Count);
        var shadowQuotes = new Dictionary<string, ShadowClosedQuote>(barsAtTimestamp.Count, StringComparer.Ordinal);
        for (var i = 0; i < barsAtTimestamp.Count; i++)
        {
            var b = barsAtTimestamp[i];
            var mid = (b.Bid + b.Ask) / 2m;
            _observedBarCountBySymbol[b.Symbol] = _observedBarCountBySymbol.TryGetValue(b.Symbol, out var cnt) ? cnt + 1 : 1;
            mhBars.Add(new MhTsrSymbolBar(b.Symbol, b.AssetClass, new MhTsrBar(b.TimestampUtcMs, mid), b.CostBps));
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
        // Stateless open (symbol, horizon) book: horizons recovered from broker position labels (AUTO-01).
        var openPairs = new List<(string Symbol, string? Label)>(currentLedger.OpenPositions.Count);
        for (var i = 0; i < currentLedger.OpenPositions.Count; i++)
            openPairs.Add((currentLedger.OpenPositions[i].Symbol, currentLedger.OpenPositions[i].Label));
        var execSnapshot = new ExecutiveSnapshot(timestampUtcMs, execSlice.Bars, currentLedger.EquityEur, execSlice.Economics,
            ExecutiveOpenBook.FromLabels(openPairs, _executive.HorizonsHours));
        if (_expC1GapLayer is not null)
        {
            _expC1GapLayer.Record(timestampUtcMs, barsAtTimestamp.Select(x => (x.Symbol, (string?)x.AssetClass)));
            execSnapshot = WithExpC1Inputs(execSnapshot, barsAtTimestamp, timestampUtcMs, _expC1GapLayer,
                Math.Max(_peakEngine!.EffectivePeakEquityEur, currentLedger.EquityEur), Math.Max(0m, currentLedger.MarginEur));
        }
        var execSet = _executive.Decide(execSnapshot);
        _executiveDecisions.Add(execSet);
        if (_lastBarTimestampUtcMs != long.MinValue && timestampUtcMs - _lastBarTimestampUtcMs > 0L &&
            timestampUtcMs - _lastBarTimestampUtcMs < _cloudDecisionBarPeriodMs)
            _cloudDecisionBarPeriodMs = timestampUtcMs - _lastBarTimestampUtcMs;
        _lastBarTimestampUtcMs = timestampUtcMs;

        // If FloorGuard requires immediate liquidation, block all new risk admissions until flat/settled.
        if (sync.FloorGuardCloseIds.Count > 0)
        {
            return new CloudBarEvaluationResult(
                State: State,
                CanOpenNewRisk: false,
                HaltReason: "FLOOR_GUARD_LIQUIDATION_PENDING",
                PeakSnapshot: BuildReportedPeakSnapshot(),
                FloorGuardCloseIds: sync.FloorGuardCloseIds,
                Decisions: Array.Empty<CloudEvaluatedDecision>(),
                AdvisoryOrderIntents: Array.Empty<CloudAdvisoryOrderIntent>());
        }

        // Gate 1 (2026-12-24): equity authority unknown -> no new-risk admission (causal state above already advanced).
        // IA4-M1 (2026-12-24 18:04): the restart-parity hold computed by the internal sync is enforced on the OnBar admission
        // path too: when the restart reconstruction on the same ledger + extracted coverage refuses new risk, live refuses it.
        if (_peakEngine.EquityAuthorityUnknown || _restartParityHoldReason is not null)
        {
            return new CloudBarEvaluationResult(
                State: State,
                CanOpenNewRisk: false,
                HaltReason: _peakEngine.EquityAuthorityUnknownReason ?? _restartParityHoldReason,
                PeakSnapshot: BuildReportedPeakSnapshot(),
                FloorGuardCloseIds: sync.FloorGuardCloseIds,
                Decisions: Array.Empty<CloudEvaluatedDecision>(),
                AdvisoryOrderIntents: Array.Empty<CloudAdvisoryOrderIntent>());
        }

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

        var sortedSymbols = new List<string>(barBySymbol.Keys);
        sortedSymbols.Sort(StringComparer.Ordinal);

        var openSymbols = new HashSet<string>(StringComparer.Ordinal);
        decimal usedMargin = 0m;
        _lastBarGateAccountTrace.Clear();
        _lastBarFreeMarginConsumptionTrace.Clear();
        // Free margin unică: every committed margin (open, pending, admitted on this close) also goes to the ONE Core canonical sum.
        var gateMargins = new List<decimal>();
        for (var i = 0; i < currentLedger.OpenPositions.Count; i++)
        {
            openSymbols.Add(currentLedger.OpenPositions[i].Symbol);
            usedMargin += currentLedger.OpenPositions[i].MarginEur;
            gateMargins.Add(currentLedger.OpenPositions[i].MarginEur);
        }
        if (currentLedger.PendingOrders is not null)
        {
            for (var i = 0; i < currentLedger.PendingOrders.Count; i++)
            {
                openSymbols.Add(currentLedger.PendingOrders[i].Symbol);
                gateMargins.Add(currentLedger.PendingOrders[i].MarginEur);
            }
        }

        if (!CleanSlateBrokerLedgerBridge.TryBuildBookExposures(currentLedger.OpenPositions, currentLedger.PendingOrders, _lastBarBySymbol, out var builtExposures, out var expErr))
        {
            var halted = HaltAndBuildSyncResult(currentLedger, expErr ?? "BOOK_EXPOSURES_INVALID");
            return new CloudBarEvaluationResult(
                State: halted.State,
                CanOpenNewRisk: false,
                HaltReason: halted.HaltReason,
                PeakSnapshot: halted.PeakSnapshot,
                FloorGuardCloseIds: halted.FloorGuardCloseIds,
                Decisions: Array.Empty<CloudEvaluatedDecision>(),
                AdvisoryOrderIntents: Array.Empty<CloudAdvisoryOrderIntent>());
        }

        var openExposures = new List<CleanSlateExposure>(builtExposures);
        var decisions = new List<CloudEvaluatedDecision>();
        var intents = new List<CloudAdvisoryOrderIntent>();

        // Causal HOLD/REDUCE/CLOSE on EXISTING broker positions (Wave2Eval R1-M4 in-loop APM parity), decided on this
        // closed bar BEFORE new admissions; advisory only. Decided closes do not release Held margin here (PendingClose).
        var managementIntents = candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority
            ? EvaluateActivePositionManagement(timestampUtcMs, barBySymbol, currentLedger, execSet)
            : new List<CloudActiveManagementIntent>();

        // Candidate source: NativeExecutiveAuthority (DEFAULT, Track A PR-A2 A5 cutover) or explicit LegacyMhTsr opt-in.
        var work = new List<(string Sym, CloudBarQuote Bar, MhTsrSignal? Sig, CleanSlateCandidate Candidate, int HorizonBars)>();
        if (candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority)
        {
            var pendingSymbols = new HashSet<string>(StringComparer.Ordinal);
            if (currentLedger.PendingOrders is not null)
                for (var i = 0; i < currentLedger.PendingOrders.Count; i++) pendingSymbols.Add(currentLedger.PendingOrders[i].Symbol);
            foreach (var es in execSet.ExecutableSignals)
            {
                if (pendingSymbols.Contains(es.Symbol) || !barBySymbol.TryGetValue(es.Symbol, out var ebar))
                    continue;
                var ecand = CleanSlateBrokerLedgerBridge.BuildCandidateFromExecutive(ebar, es);
                if (ecand is null)
                    continue;
                // Emitted in the evaluation loop below, after the held-entry symbol skip (exact Replay order: skip, emit, evaluate).
                work.Add((es.Symbol, ebar, null, ecand, es.HorizonHours));
            }
        }
        else
        {
            for (var i = 0; i < sortedSymbols.Count; i++)
            {
                var lsym = sortedSymbols[i];
                if (openSymbols.Contains(lsym))
                    continue;
                var lbar = barBySymbol[lsym];
                bestSignalBySymbol.TryGetValue(lsym, out var lsig);
                CleanSlateCandidate? lcand;
                int lh;
                if (candidateOverride is not null)
                {
                    lcand = candidateOverride(lbar, lsig);
                    lh = lsig?.Horizon ?? 4;
                }
                else
                {
                    if (lsig is null || lsig.Direction == 0)
                        continue;
                    if (_config.RequireMatureSignal && !lsig.Mature)
                        continue;
                    if (lsig.ScoreLowerBound < _config.MinScoreLowerBound)
                        continue;
                    lcand = CleanSlateBrokerLedgerBridge.BuildCandidateFromSignal(lbar, lsig);
                    lh = lsig.Horizon;
                }
                if (lcand is not null)
                    work.Add((lsym, lbar, lsig, lcand, lh));
            }
        }

        var nativeWork = candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority;
        foreach (var (sym, bar, sig, candidate, horizonBars) in work)
        {
            if (nativeWork)
            {
                // #501 root-cause (parity with Replay): an entry withheld because a planned active CLOSE is pending (IA-CP-m2) is a
                // pending entry of its symbol; like a broker pending order it blocks any further candidate of that symbol on this close
                // (no decision, no emitted candidate), exactly as Replay. Wave 1A-2 (W1A2-F2): only held entries of an EARLIER decision.
                if (HasHeldEntryIntentForSymbolFromEarlierDecision(sym, timestampUtcMs))
                    continue;
                _executiveEmitted.Add(new ExecutiveEmittedCandidate(timestampUtcMs, horizonBars, candidate));
            }

            // SEM-M5: Active fail-closed DynamicUniverseEligibilityEngine gate BEFORE candidate admission
            // using real dynamic capital (Account.Equity / EffectivePeak / FreeMargin — ZERO hardcoded 300m).
            if (_config.EnforceDynamicUniverseGate)
            {
                // Wave 1A (E488): single Core basis of the existing same-symbol notional (identical function in Replay).
                var existingSymNotionalEur = CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(openExposures, sym);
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
                    gapFractionQ99: _expC1GapLayer is not null
                        ? _expC1GapLayer.Profile(sym, bar.AssetClass, timestampUtcMs).Fraction(timestampUtcMs, Math.Max(1, horizonBars))
                        : bar.GapFractionQ99,
                    quoteAsset: bar.QuoteAsset,
                    candidate: candidate,
                    signal: sig,
                    horizonHours: Math.Max(1, horizonBars),
                    existingSymbolNotionalEur: existingSymNotionalEur);

                var peakSnapForGate = _peakEngine.Snapshot();
                var gateOutcome = CleanSlateDynamicUniverseGate.EvaluateCandidateGate(
                    currentEquityEur: currentLedger.EquityEur,
                    peakEquityEur: peakSnapForGate.EffectivePeakEquityEur,
                    // Free margin unică: broker Account.Margin / Account.FreeMargin from the ledger + committed (open + pending); the
                    // (Used, Free) pair is computed only inside the Core gate (pinned by lint D1-GATE-MARGIN, F-14).
                    brokerMarginEur: currentLedger.MarginEur,
                    brokerFreeMarginEur: currentLedger.FreeMarginEur,
                    committedMarginEur: CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins),
                    asOfUtcMs: timestampUtcMs,
                    spec: uniSpec,
                    config: _dynamicUniverseConfig,
                    crossMarket: _crossMarket);
                _observability.RecordDynamicUniverseBatch(gateOutcome.Selection);
                _lastBarGateAccountTrace.Add(gateOutcome.GateAccount);

                if (!gateOutcome.Eligible)
                {
                    var rejReason = gateOutcome.RejectionReason ?? (CleanSlateDynamicUniverseGate.RejectionReasonPrefix + "REJECT_UNIVERSE_INELIGIBLE");
                    var rejEntry = candidate.Direction > 0 ? bar.Ask : bar.Bid;
                    var rejStop = candidate.Direction > 0
                        ? rejEntry - candidate.StopDistancePrice
                        : rejEntry + candidate.StopDistancePrice;
                    decisions.Add(new CloudEvaluatedDecision(
                        TimestampUtcMs: timestampUtcMs,
                        Symbol: sym,
                        HorizonBars: horizonBars,
                        Direction: candidate.Direction,
                        Admitted: false,
                        Reason: rejReason,
                        VolumeUnits: 0m,
                        EntryPrice: rejEntry,
                        StopPrice: rejStop,
                        EquityEur: currentLedger.EquityEur,
                        EffectivePeakEquityEur: peakSnapForGate.EffectivePeakEquityEur,
                        FloorEur: peakSnapForGate.FloorEur,
                        NavPerUnit: peakSnapForGate.NavPerUnit,
                        PeakNavPerUnit: peakSnapForGate.PeakNavPerUnit,
                        DrawdownFraction: peakSnapForGate.DrawdownFraction));

                    var rejEpisode = CleanSlateDynamicUniverseGate.BuildShadowEpisode(
                        sym, timestampUtcMs, bar.Bid, bar.Ask, bar.CostBps, sig, candidate,
                        horizonBars, _stepBarIndex, _crossMarket, uniSpec.FinancingProfile);
                    if (rejEpisode is not null && _shadowReplay.EnqueueEpisode(rejEpisode))
                        _observability.RecordShadowEnqueued(rejEpisode, admitted: false, rejReason);
                    continue;
                }
            }

            // SEM-M2: Canonical Core causal swap with daily rollover + triple-swap Wednesday (3x Wed).
            var estSwapPerUnit = CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
                bar.SwapPerDayPerUnitEur,
                timestampUtcMs,
                Math.Max(1, horizonBars),
                bar.RolloverUtcMinute,
                bar.TripleSwapWeekday,
                bar.ChargeSwapAtWeekends);
            var decision = _allocator.Evaluate(
                currentLedger.EquityEur,
                usedMargin,
                openExposures,
                candidate,
                breaker,
                minimumCommissionEur: bar.MinimumCommissionEur,
                estimatedSwapPerUnitEur: estSwapPerUnit);

            decimal? verifiedPostSizingMargin = null;
            // Wave 1A follow-up m-N2 (E488 in Cloud): post-sizing runs on the SAME trigger as Replay (broker tiered DynamicLeverage terms on
            // the bar) or when the cBot supplies its broker estimator, and always on the ONE Core basis: tiered marginal margin over the
            // SAME existing same-symbol notional the DynamicUniverse gate used in this step; GetEstimatedMargin is only a conservative floor.
            if (decision.Admitted && decision.VolumeUnits > 0m &&
                (postSizingMarginEstimator is not null || (bar.DynamicLeverageTiers is { Count: > 0 } && bar.AccountPreciseLeverage is > 0m)))
            {
                // #1314 m-1 / #1322 I-3 (blocant Dev/DEMO): post-sizing consumes the ONE Core pair of the gate, CleanSlateGateAccountMargin.Compute
                // over the canonical committed sum (open + pending + admitted earlier on this close); no local free-margin formula.
                var postSizingCommittedMarginEur = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);
                var (postSizingUsedMarginEur, postSizingFreeMarginEur) = CleanSlateGateAccountMargin.Compute(
                    currentLedger.EquityEur, currentLedger.MarginEur, currentLedger.FreeMarginEur, postSizingCommittedMarginEur);
                var totalCommittedMargin = postSizingUsedMarginEur;
                var availableFreeMargin = postSizingFreeMarginEur;
                _lastBarFreeMarginConsumptionTrace.Add(new CloudFreeMarginConsumptionTrace(timestampUtcMs, sym, "POST_SIZING",
                    currentLedger.EquityEur, currentLedger.MarginEur, currentLedger.FreeMarginEur,
                    postSizingCommittedMarginEur, totalCommittedMargin, availableFreeMargin));
                var postExistingSymNotionalEur = CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(openExposures, sym);
                var postRefPrice = candidate.Direction > 0 ? bar.Ask : bar.Bid;
                var postCheck = CleanSlateSignalCandidateBuilder.VerifyPostSizingMargin(
                    decision,
                    currentLedger.EquityEur,
                    totalCommittedMargin,
                    availableFreeMargin,
                    NativeContinuousRiskAllocator.MarginCapFraction,
                    vol => CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(
                        vol, postRefPrice, bar.EurPerUnitPerPrice, bar.DynamicLeverageTiers, bar.AccountPreciseLeverage, postExistingSymNotionalEur,
                        postSizingMarginEstimator?.Invoke(sym, candidate.Direction, vol), brokerEstimateSupplied: postSizingMarginEstimator is not null));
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

            var entryPrice = candidate.Direction > 0 ? bar.Ask : bar.Bid;
            var stopPrice = candidate.Direction > 0
                ? entryPrice - candidate.StopDistancePrice
                : entryPrice + candidate.StopDistancePrice;

            // SEM-M4 & R1-M4 (docs/OWNER_SPEC.md:119): Post-decision / pre-fill revalidation when fill-time quote is supplied.
            var effectiveBar = bar;
            decimal? revalidatedMarginEur = null;
            if (decision.Admitted && decision.VolumeUnits > 0m && fillTimeQuoteProvider is not null)
            {
                var fillQuote = fillTimeQuoteProvider(sym);
                if (fillQuote is null)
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
                    // #1314 m-1 / #1322 I-3 (blocant Dev/DEMO): the fill revalidation consumes the ONE Core pair of the gate, as post-sizing.
                    var fillCommittedMarginEur = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);
                    var (fillUsedMarginEur, fillFreeMarginEur) = CleanSlateGateAccountMargin.Compute(
                        currentLedger.EquityEur, currentLedger.MarginEur, currentLedger.FreeMarginEur, fillCommittedMarginEur);
                    var totalCommittedMargin = fillUsedMarginEur;
                    var availableFreeMargin = fillFreeMarginEur;
                    _lastBarFreeMarginConsumptionTrace.Add(new CloudFreeMarginConsumptionTrace(timestampUtcMs, sym, "FILL_REVALIDATION",
                        currentLedger.EquityEur, currentLedger.MarginEur, currentLedger.FreeMarginEur,
                        fillCommittedMarginEur, totalCommittedMargin, availableFreeMargin));
                    var reqMargin = verifiedPostSizingMargin ?? (decision.VolumeUnits * fillQuote.MarginPerUnitEur);
                    var fillEstSwapPerUnit = CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
                        fillQuote.SwapPerDayPerUnitEur,
                        timestampUtcMs,
                        Math.Max(1, horizonBars),
                        fillQuote.RolloverUtcMinute,
                        fillQuote.TripleSwapWeekday,
                        fillQuote.ChargeSwapAtWeekends);
                    var taxonomy = PepperstoneSymbolTaxonomy.Classify(sym, fillQuote.QuoteAsset ?? bar.QuoteAsset);
                    var revalReq = new CleanSlateFillRevalidationRequest(
                        Symbol: sym,
                        Factor: bar.Factor,
                        Direction: candidate.Direction,
                        VolumeUnits: decision.VolumeUnits,
                        DecisionEntryPrice: entryPrice,
                        StopPrice: stopPrice,
                        DecisionSpreadPrice: Math.Max(0m, bar.Ask - bar.Bid),
                        CurrentBid: fillQuote.Bid,
                        CurrentAsk: fillQuote.Ask,
                        EurPerUnitPerPrice: fillQuote.EurPerUnitPerPrice,
                        AdverseSlippagePrice: fillQuote.AdverseSlippagePrice,
                        GapFractionQ99: fillQuote.GapFractionQ99,
                        CanCrossClose: fillQuote.CanCrossClose,
                        EntryCostPerUnitEur: fillQuote.EntryCostPerUnitEur,
                        CloseCostPerUnitEur: fillQuote.CloseCostPerUnitEur,
                        MinimumCommissionEur: fillQuote.MinimumCommissionEur,
                        EstimatedSwapPerUnitEur: fillEstSwapPerUnit,
                        PnlConversionFeeRate: fillQuote.PnlConversionFeeRate,
                        IsEurQuoted: taxonomy.IsEurQuoted,
                        ExpectedGrossPerUnitEur: candidate.ExpectedGrossPerUnitEur,
                        CurrentEquityEur: currentLedger.EquityEur,
                        EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                        CurrentUsedMarginEur: totalCommittedMargin,
                        CurrentFreeMarginEur: availableFreeMargin,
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
                        effectiveBar = fillQuote;
                        revalidatedMarginEur = reqMargin;
                    }
                }
            }

            decimal? reservedMarginEur = decision.Admitted && decision.VolumeUnits > 0m
                ? revalidatedMarginEur ?? verifiedPostSizingMargin ?? (decision.VolumeUnits * effectiveBar.MarginPerUnitEur)
                : null;
            decisions.Add(new CloudEvaluatedDecision(
                TimestampUtcMs: timestampUtcMs,
                Symbol: sym,
                HorizonBars: horizonBars,
                Direction: candidate.Direction,
                Admitted: decision.Admitted,
                Reason: decision.Reason,
                VolumeUnits: decision.VolumeUnits,
                EntryPrice: entryPrice,
                StopPrice: stopPrice,
                EquityEur: currentLedger.EquityEur,
                EffectivePeakEquityEur: _peakEngine.EffectivePeakEquityEur,
                FloorEur: decision.FloorEur,
                NavPerUnit: _peakEngine.NavPerUnit,
                PeakNavPerUnit: _peakEngine.PeakNavPerUnit,
                DrawdownFraction: _peakEngine.DrawdownFraction,
                ReservedMarginEur: reservedMarginEur));

            {
                var shadowMid = (effectiveBar.Bid + effectiveBar.Ask) / 2m;
                CausalFinancingProfile? shadowFin = effectiveBar.SwapPerDayPerUnitEur > 0m && shadowMid > 0m && effectiveBar.EurPerUnitPerPrice > 0m
                    ? CausalFinancingCostEstimator.FromAdverseDailySwapPerUnitEur(
                        effectiveBar.SwapPerDayPerUnitEur, shadowMid, effectiveBar.EurPerUnitPerPrice,
                        tripleSwapDayOfWeek: effectiveBar.TripleSwapWeekday,
                        rolloverHourUtc: Math.Clamp(effectiveBar.RolloverUtcMinute / 60, 0, 23),
                        decisionCloseTimeUtcMs: timestampUtcMs,
                        chargeWeekends: effectiveBar.ChargeSwapAtWeekends)
                    : null;
                var shadowEp = CleanSlateDynamicUniverseGate.BuildShadowEpisode(
                    sym, timestampUtcMs, effectiveBar.Bid, effectiveBar.Ask, effectiveBar.CostBps, sig, candidate,
                    horizonBars, _stepBarIndex, _crossMarket, shadowFin);
                if (shadowEp is not null && _shadowReplay.EnqueueEpisode(shadowEp))
                    _observability.RecordShadowEnqueued(shadowEp, decision.Admitted, decision.Reason);
            }

            if (decision.Admitted && decision.VolumeUnits > 0m)
            {
                var effectiveHorizon = Math.Max(1, horizonBars);
                var label = CleanSlateOrderLabel.Format(effectiveHorizon, sym, candidate.Direction, timestampUtcMs);
                var intent = new CloudAdvisoryOrderIntent(
                    TimestampUtcMs: timestampUtcMs,
                    Symbol: sym,
                    Direction: candidate.Direction,
                    VolumeUnits: decision.VolumeUnits,
                    EntryPrice: entryPrice,
                    StopPrice: stopPrice,
                    HorizonBars: effectiveHorizon,
                    Reason: decision.Reason,
                    IdempotentLabel: label,
                    ExpectedGrossPerUnitEur: candidate.ExpectedGrossPerUnitEur);
                var plannedCloseHere = candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority &&
                    managementIntents.Any(mi => mi.InputValid && mi.Action == ActivePositionAction.Close);
                if (plannedCloseHere)
                {
                    // IA-CP-m2: withhold (do not emit) until the planned CLOSE outcome is known at the next open.
                    _cloudHeldEntryIntents.Add((timestampUtcMs, intent));
                }
                else
                {
                    // IA-CP-M4: a decision taken at this close is a new decision (entry at the next open); it is never
                    // suppressed by a released intent of the previous decision.
                    intents.Add(intent);
                }

                // Mirror CleanSlateCoreSession.StepTimestamp: accumulate newly admitted exposure
                // and margin immediately using R1-M4 updated effectiveBar (fillQuote when revalidated).
                var addedMargin = reservedMarginEur ?? 0m; // admitted here, so never null (single consumed value)
                usedMargin += addedMargin;
                gateMargins.Add(addedMargin);
                openSymbols.Add(sym);
                openExposures.Add(new CleanSlateExposure(
                    Id: $"CS-INTENT-{intents.Count}",
                    Symbol: sym,
                    Factor: effectiveBar.Factor,
                    Family: effectiveBar.Family,
                    Kind: CleanSlateExposureKind.Held,
                    VolumeUnits: decision.VolumeUnits,
                    ReferencePrice: candidate.Direction > 0 ? effectiveBar.Bid : effectiveBar.Ask,
                    StopPrice: stopPrice,
                    AdverseSlippagePrice: effectiveBar.AdverseSlippagePrice,
                    EurPerUnitPerPrice: effectiveBar.EurPerUnitPerPrice,
                    GapFractionQ99: effectiveBar.GapFractionQ99,
                    CanCrossClose: effectiveBar.CanCrossClose,
                    CloseCostEur: TrackACostAccounting.EffectiveSideCommissionEur(decision.VolumeUnits * effectiveBar.CloseCostPerUnitEur, effectiveBar.MinimumCommissionEur),
                    EntryCostEur: 0m,
                    MarginEur: addedMargin,
                    ObservedMarketPrice: effectiveBar.ObservedMarketPrice));
            }
        }

        // IA-CP-M5: nothing is appended after the decision loop here. _cloudReleaseThisBar is only populated by the
        // atDecisionOpen resolution below (decision close = fill-bar open), which appends its released intents there.

        if (candidateOverride is null && _config.SignalMode == ExecutiveSignalMode.NativeExecutiveAuthority)
        {
            foreach (var mi in managementIntents)
            {
                if (!mi.InputValid || mi.Action != ActivePositionAction.Close) continue;
                var mp = currentLedger.OpenPositions?.FirstOrDefault(p => p is not null && string.Equals(p.PositionId, mi.PositionId, StringComparison.Ordinal));
                var hz = mp is not null && CleanSlateOrderLabel.TryParse(mp.Label, out var ml) && ml is not null ? ml.HorizonBars : 0;
                _cloudPendingFullCloses.RemoveAll(pc => string.Equals(pc.PositionId, mi.PositionId, StringComparison.Ordinal));
                _cloudPendingFullCloses.Add(new CloudPendingFullClose(mi.PositionId, mi.Symbol, timestampUtcMs, hz, mp?.EntryTimeUtcMs ?? 0L));
            }
            if (managementIntents.Any(mi => mi.InputValid && mi.Action == ActivePositionAction.Close))
                foreach (var it in intents)
                    _cloudPendingEntries.Add((timestampUtcMs, it.Symbol, it.HorizonBars));
            foreach (var (dOpen, held) in _cloudHeldEntryIntents)
                if (dOpen == timestampUtcMs && !_cloudPendingEntries.Contains((timestampUtcMs, held.Symbol, held.HorizonBars)))
                    _cloudPendingEntries.Add((timestampUtcMs, held.Symbol, held.HorizonBars));
        }

        // IA-CP-M4: when the caller supplies the opens of the bar that opens at this decision close (cBot OnBar runs at that
        // open), the planned CLOSE outcome is known now, at the same instant as the Replay entry fill. Released held intents
        // are emitted in THIS evaluation, i.e. at the fill-bar open; aborted ones are never emitted.
        if (nextBarOpenBySymbol is not null && (_cloudPendingFullCloses.Count > 0 || _cloudPendingEntries.Count > 0))
        {
            ResolveUnexecutedActiveCloseAbort(timestampUtcMs, barBySymbol, currentLedger, atDecisionOpen: true, nextOpenBySymbol: nextBarOpenBySymbol);
            foreach (var rl in _cloudReleaseThisBar)
                if (!intents.Any(x => string.Equals(x.Symbol, rl.Symbol, StringComparison.Ordinal) && x.HorizonBars == rl.HorizonBars && x.TimestampUtcMs == rl.TimestampUtcMs))
                    intents.Add(rl);
            _cloudReleaseThisBar.Clear();
        }

        return new CloudBarEvaluationResult(
            State: State,
            CanOpenNewRisk: true,
            HaltReason: null,
            PeakSnapshot: _peakEngine.Snapshot(),
            FloorGuardCloseIds: Array.Empty<string>(),
            Decisions: decisions,
            AdvisoryOrderIntents: intents,
            DynamicUniverseTelemetry: _observability.BuildDynamicUniverseSummary(_config.EnforceDynamicUniverseGate),
            ShadowCounterfactualTelemetry: _observability.BuildShadowSummary(_shadowReplay),
            CrossMarketTelemetry: _observability.BuildCrossMarketSummary(_crossMarket),
            ActiveManagementIntents: managementIntents);
    }

    private static bool CashFlowsEqual(BrokerCashFlowTransaction a, BrokerCashFlowTransaction b) =>
        a.TransactionId == b.TransactionId &&
        a.TimestampUtcMs == b.TimestampUtcMs &&
        a.Kind == b.Kind &&
        a.AmountEur == b.AmountEur &&
        a.BalanceAfterEur == b.BalanceAfterEur &&
        a.PreCashFlowEquityEur == b.PreCashFlowEquityEur;

    private static bool DealsImmutableFieldsEqual(BrokerRealizedDeal a, BrokerRealizedDeal b) =>
        a.DealId == b.DealId &&
        a.TimestampUtcMs == b.TimestampUtcMs &&
        string.Equals(a.Symbol, b.Symbol, StringComparison.Ordinal) &&
        a.NetProfitEur == b.NetProfitEur &&
        a.BalanceAfterEur == b.BalanceAfterEur;

    /// <summary>
    /// TEAM_DIRECTION 2026-12-24 17:35 (no live/restart risk divergence; no new risk without certified equity/prior DD):
    /// runs the EXACT stateless restart (ReconstructFromBrokerLedger, requireHistoricalPeakCoverage) on the current ledger with
    /// the newest extracted coverage and pre-flow evidence, and makes live at least as conservative:
    ///   restart would not admit new risk (coverage gap / extraction failure / uncertified [L, H] / pre-flow peak, e.g. V0b
    ///   spike between live syncs) => live holds new risk with the same reason (protections keep running);
    ///   restart DD or floor stricter than live (historical MFE peak between syncs) => live adopts the restart engine.
    /// Never loosens live: a live suspension is lifted only by the existing R1 re-derivation, not by this shadow.
    /// </summary>
    private void ApplyRestartParityShadow(
        CloudBrokerLedgerSnapshot currentLedger,
        IReadOnlyDictionary<string, CloudBarQuote> effectiveBars,
        PreFlowMarketEvidence? preFlowEvidence)
    {
        _restartParityAuthorityUnknownReason = null;
        if (!_restartParityShadowEnabled || _peakEngine is null)
            return;
        if (_liveCoverageRefreshFailure is not null)
        {
            _restartParityHoldReason = "RESTART_PARITY_HOLD:LIVE_COVERAGE_REFRESH_FAILED:" + _liveCoverageRefreshFailure;
            MarkRestartParityAuthorityUnknown(_restartParityHoldReason);
            return;
        }
        var coverage = _liveHistoricalCoverage ?? _startupHistoricalCoverage;
        var shadow = new CleanSlateCloudStatelessAdapter(_config);
        CloudStartupReconstructionResult r;
        try
        {
            r = shadow.ReconstructFromBrokerLedger(currentLedger, _startupInitialBalanceOverrideEur,
                currentBars: new Dictionary<string, CloudBarQuote>(effectiveBars, StringComparer.Ordinal),
                historicalCoverage: coverage, requireHistoricalPeakCoverage: true, preFlowEvidence: preFlowEvidence,
                peakAsOfUtcMs: _shadowPeakAsOfUtcMs);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            _restartParityHoldReason = "RESTART_PARITY_HOLD:SHADOW_EXCEPTION:" + ex.Message;
            MarkRestartParityAuthorityUnknown(_restartParityHoldReason);
            return;
        }

        if (r.State != CloudStatelessOperationalState.Operational || !r.CanOpenNewRisk || shadow._peakEngine is not { IsValid: true } se)
        {
            _restartParityHoldReason = "RESTART_PARITY_HOLD:" + (r.HaltReason ?? se_reason(shadow) ?? "RESTART_WOULD_NOT_ADMIT_NEW_RISK");
            // TEAM_ASSIGNMENT 2026-12-24 18:58 (audit §3.4): when the restart is Operational but REFUSES new risk (e.g. equity
            // authority not certifiable: window worst-case DD >= OWNER limit), live adopts the restart MONETARY state as well,
            // so the reported live state (U, DD, peak/u, floors, authority) is at least as conservative as restart's.
            // IA3-M1 kept: the live-observed peak/unit survives when the unit bases are identical (never lowers the peak).
            // A non-Operational restart (coverage gap, extraction/refresh failure) has no certified monetary state to adopt:
            // decision hold only (transient; never a permanent sticky suspension of live).
            if (r.State == CloudStatelessOperationalState.Operational && shadow._peakEngine is { IsValid: true } refusedEngine &&
                Math.Abs(refusedEngine.RealizedBalanceEur - currentLedger.BalanceEur) <= CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
            {
                var liveBefore = _peakEngine.Snapshot();
                var restartState = refusedEngine.Snapshot();
                if (Math.Abs(liveBefore.Units - restartState.Units) <= 0.000001m && liveBefore.PeakNavPerUnit > restartState.PeakNavPerUnit)
                    refusedEngine.ObserveHistoricalPeakNavPerUnit(liveBefore.PeakNavPerUnit);
                refusedEngine.ObserveEquity(currentLedger.EquityEur);
                _peakEngine = refusedEngine;
                _allocator = new DualModeContinuousRiskAllocator(_peakEngine, _config.RiskConfig);
                _restartParityAdoptionCount++;
                _restartParityStateAdoptionOnRefusalCount++;
            }
            else
            {
                // TEAM_ASSIGNMENT 19:17: no certified restart monetary state to adopt (restart not Operational, invalid restart
                // engine, or discontinuous balance) -> the reported live equity authority is UNKNOWN while the hold is active.
                MarkRestartParityAuthorityUnknown(_restartParityHoldReason);
            }
            return;
        }
        _restartParityHoldReason = null;

        var live = _peakEngine.Snapshot();
        var rs = se.Snapshot();
        if (!_peakEngine.EquityAuthorityUnknown &&
            (rs.DrawdownFraction > live.DrawdownFraction + 1e-9m || rs.FloorEur > live.FloorEur + 0.01m) &&
            Math.Abs(se.RealizedBalanceEur - currentLedger.BalanceEur) <= CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
        {
            se.ObserveEquity(currentLedger.EquityEur);
            _peakEngine = se;
            _allocator = new DualModeContinuousRiskAllocator(_peakEngine, _config.RiskConfig);
            _restartParityAdoptionCount++;
        }

        static string? se_reason(CleanSlateCloudStatelessAdapter a) => a._peakEngine?.EquityAuthorityUnknownReason ?? a.HaltReason;
    }

    private CloudLedgerSyncResult HaltAndBuildSyncResult(CloudBrokerLedgerSnapshot? ledger, string reason)
    {
        State = CloudStatelessOperationalState.HaltedFailClosed;
        HaltReason = reason;
        return BuildHaltedSyncResult(ledger, reason);
    }

    private CloudLedgerSyncResult BuildHaltedSyncResult(CloudBrokerLedgerSnapshot? ledger, string reason)
    {
        var snap = _peakEngine is not null
            ? _peakEngine.Snapshot() with { IsValid = false, FailureReason = reason }
            : CashFlowAdjustedPeakEngine.TryReconstructSnapshot(_config.Mode, -1m, null, null, -1m, _config.Provenance) with
            {
                IsValid = false,
                FailureReason = reason,
            };

        return new CloudLedgerSyncResult(
            State: CloudStatelessOperationalState.HaltedFailClosed,
            CanOpenNewRisk: false,
            HaltReason: reason,
            NewCashFlowsApplied: 0,
            NewDealsApplied: 0,
            PeakSnapshot: snap,
            FloorGuardCloseIds: CollectAllOpenPositionIds(ledger));
    }

    private static IReadOnlyList<string> CollectAllExposureIds(CloudBrokerLedgerSnapshot? ledger)
    {
        var ids = new List<string>();
        if (ledger?.PendingOrders is not null)
        {
            for (var i = 0; i < ledger.PendingOrders.Count; i++)
            {
                var ord = ledger.PendingOrders[i];
                if (ord is not null && !string.IsNullOrWhiteSpace(ord.OrderId))
                    ids.Add(ord.OrderId);
            }
        }
        if (ledger?.OpenPositions is not null)
        {
            for (var i = 0; i < ledger.OpenPositions.Count; i++)
            {
                var pos = ledger.OpenPositions[i];
                if (pos is not null && !string.IsNullOrWhiteSpace(pos.PositionId))
                    ids.Add(pos.PositionId);
            }
        }
        return ids;
    }

    private static IReadOnlyList<string> CollectAllOpenPositionIds(CloudBrokerLedgerSnapshot? ledger) =>
        CollectAllExposureIds(ledger);

    /// <summary>IA-1285-M5: result of the simultaneous intrabar excursion of one closed-bar step (pure, testable).</summary>
    internal readonly record struct IntrabarExcursionResult(
        decimal? Excursion, int Legs, int Symbols, int BarMissing, int RangeNotObserved, int EntryInsideBar, int DealOutsideBar,
        int DealClosedInsideBar, int ClosedAtBarClose, bool Blocked);

    /// <summary>
    /// IA-CP-i2 / IA-1285-M2 / IA-1285-M5 (TEAM_DIRECTION_2026-12-25_0031): simultaneous intrabar excursion of the broker book over the
    /// closed bar [step, step + BarPeriodMs), relative to the ledger equity E marked at the bar close (Long Bid, Short Ask).
    /// Legs: open positions held for the whole bar (EntryTimeUtcMs &lt;= bar open) and deals closed AT the bar close
    /// (TimestampUtcMs == bar open + BarPeriodMs) at the closing mark (end-of-bar exit: open at every intrabar instant, as Replay
    /// step 3 runs before step 4 horizon exits). Deals closed inside the bar (stop/stop-out, or a closing price != closing mark) stay at
    /// their realized result inside E, as Replay stops before step 3: never at their floating extreme.
    /// Per SYMBOL every leg moves to the SAME scenario of the bar: Bid = High (Long at High, Short at High + spread) and Bid = Low
    /// (Long at Low, Short at Low + spread), so hedged legs never combine Long@High with Short@Low. Across symbols:
    /// SimultaneousPortfolioPeak.Combine (Best_s + SUM Worst_j; never SUM Best_s), floored at 0 (= E, the close mark).
    /// Fail-closed to null (no observation, never an invented peak) when any exposure of the bar is not certifiable: its bar is missing
    /// or stale (TimestampUtcMs != step), its range was not really observed (IntrabarRangeObserved = false), or it entered inside the bar.
    /// Same rule as Replay ComputeIntrabarPeakEquityEur and Core HistoricalFloatingPeakReconstructor.
    /// </summary>
    internal static IntrabarExcursionResult ComputeSimultaneousIntrabarExcursion(CloudBrokerLedgerSnapshot ledger,
        IReadOnlyDictionary<string, CloudBarQuote> bars, long stepTimestampUtcMs, long barPeriodMs)
    {
        if (barPeriodMs <= 0L) barPeriodMs = 3_600_000L;
        int legs = 0, missing = 0, noRange = 0, entryInside = 0, outside = 0, inside = 0, atClose = 0;
        var blocked = false;
        var excBySymbol = new SortedDictionary<string, (decimal AtHigh, decimal AtLow)>(StringComparer.Ordinal);
        void AddLeg(string symbol, int dir, decimal volume, decimal mark, CloudBarQuote bar, decimal fx)
        {
            var spread = Math.Max(0m, bar.Ask - bar.Bid);
            var pxHigh = dir > 0 ? bar.High : bar.High + spread;
            var pxLow = dir > 0 ? bar.Low : bar.Low + spread;
            var excHigh = dir * (pxHigh - mark) * volume * fx;
            var excLow = dir * (pxLow - mark) * volume * fx;
            excBySymbol[symbol] = excBySymbol.TryGetValue(symbol, out var acc) ? (acc.AtHigh + excHigh, acc.AtLow + excLow) : (excHigh, excLow);
            legs++;
        }
        if (ledger.OpenPositions is not null)
        {
            for (var i = 0; i < ledger.OpenPositions.Count; i++)
            {
                var p = ledger.OpenPositions[i];
                if (p is null) continue;
                if (!bars.TryGetValue(p.Symbol, out var bar) || bar.TimestampUtcMs != stepTimestampUtcMs) { missing++; blocked = true; continue; }
                if (!bar.IntrabarRangeObserved) { noRange++; blocked = true; continue; }
                if (p.EntryTimeUtcMs > bar.TimestampUtcMs) { entryInside++; blocked = true; continue; }
                var fx = bar.EurPerUnitPerPrice > 0m ? bar.EurPerUnitPerPrice : p.EurPerUnitPerPrice;
                AddLeg(p.Symbol, p.Direction, p.VolumeUnits, p.Direction > 0 ? bar.Bid : bar.Ask, bar, fx);
            }
        }
        if (ledger.ClosedDeals is not null)
        {
            var barCloseUtcMs = stepTimestampUtcMs + barPeriodMs;
            for (var i = 0; i < ledger.ClosedDeals.Count; i++)
            {
                var d = ledger.ClosedDeals[i];
                if (d is null || d.Direction is not (1 or -1) || d.VolumeUnits is not > 0m || d.EntryTimeUtcMs is not long entryAt || d.ClosingPrice is not > 0m)
                    continue;
                if (d.TimestampUtcMs <= stepTimestampUtcMs || d.TimestampUtcMs > barCloseUtcMs) { outside++; continue; }
                if (d.TimestampUtcMs < barCloseUtcMs) { inside++; continue; } // closed inside the bar: realized in E, not a simultaneous leg
                if (!bars.TryGetValue(d.Symbol, out var bar) || bar.TimestampUtcMs != stepTimestampUtcMs) { missing++; blocked = true; continue; }
                if (!bar.IntrabarRangeObserved) { noRange++; blocked = true; continue; }
                if (entryAt > stepTimestampUtcMs) { entryInside++; blocked = true; continue; }
                var dir = d.Direction.Value;
                var closeMark = dir > 0 ? bar.Bid : bar.Ask;
                if (d.ClosingPrice.Value != closeMark) { inside++; continue; } // stop / stop-out stamped at the close: realized, as Replay step 2
                var fx = bar.EurPerUnitPerPrice;
                if (fx <= 0m) { blocked = true; continue; }
                AddLeg(d.Symbol, dir, d.VolumeUnits.Value, closeMark, bar, fx);
                atClose++;
            }
        }
        decimal? excursion = null;
        if (!blocked && legs > 0)
        {
            var bounds = new List<(decimal Best, decimal Worst)>(excBySymbol.Count);
            foreach (var v in excBySymbol.Values)
                bounds.Add((Math.Max(v.AtHigh, v.AtLow), Math.Min(v.AtHigh, v.AtLow)));
            var c = SimultaneousPortfolioPeak.Combine(bounds) ?? 0m;
            excursion = c > 0m ? c : 0m;
        }
        return new IntrabarExcursionResult(excursion, legs, excBySymbol.Count, missing, noRange, entryInside, outside, inside, atClose, blocked);
    }

    /// <summary>
    /// IA-CP-i2: applies (or, with the restart-parity shadow, only witnesses) the simultaneous intrabar excursion of
    /// ComputeSimultaneousIntrabarExcursion: peak = E + excursion. The excursion only raises PeakNavPerUnit (never lowers it, never
    /// touches current equity/NAV). When cash flows moved the units during this sync, the excursion per unit uses the smaller unit base
    /// (conservative). IA-1285-M3: witnessOnly = true computes the peak/unit without applying it.
    /// Returns the observed peak/unit, or null when nothing was observable or certifiable.
    /// </summary>
    private decimal? ObserveIntrabarFloatingPeak(CloudBrokerLedgerSnapshot ledger, IReadOnlyDictionary<string, CloudBarQuote> bars, long stepTimestampUtcMs,
        decimal unitsAtSyncStart, bool witnessOnly)
    {
        if (_peakEngine is not { IsValid: true } engine || ledger.OpenPositions is null)
            return null;
        var r = ComputeSimultaneousIntrabarExcursion(ledger, bars, stepTimestampUtcMs, _config.BarPeriodMs);
        _intrabarPeakBarMissingCount += r.BarMissing;
        _intrabarPeakRangeNotObservedCount += r.RangeNotObserved;
        _intrabarPeakEntryInsideBarCount += r.EntryInsideBar;
        _intrabarPeakDealOutsideBarCount += r.DealOutsideBar;
        _intrabarPeakDealClosedInsideBarCount += r.DealClosedInsideBar;
        _intrabarPeakClosedAtBarCloseCount += r.ClosedAtBarClose;
        if (r.Blocked && r.Legs + r.BarMissing + r.RangeNotObserved + r.EntryInsideBar > 0) _intrabarPeakUncertifiableCount++;
        if (r.Excursion is not decimal excursion) return null;
        var peakEquity = ledger.EquityEur + excursion;
        if (peakEquity <= 0m) return null;
        var units = engine.Units;
        decimal peakNav;
        if (units == unitsAtSyncStart || unitsAtSyncStart <= 0m)
            peakNav = peakEquity / units;
        else
            peakNav = ledger.EquityEur / units + (excursion > 0m ? excursion / Math.Min(units, unitsAtSyncStart) : excursion / Math.Max(units, unitsAtSyncStart));
        if (peakNav <= 0m) return null;
        if (witnessOnly) return peakNav;
        engine.ObserveHistoricalPeakNavPerUnit(peakNav);
        _intrabarPeakObservationCount++;
        RecordMaxDrawdown();
        return peakNav;
    }

    private void RecordMaxDrawdown()
    {
        if (_peakEngine is null) return;
        var dd = _peakEngine.DrawdownFraction;
        if (dd > _maxDrawdownFraction)
            _maxDrawdownFraction = dd;
    }

    private static void ValidateBarQuote(CloudBarQuote bar)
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
}

/// <summary>One closed/forming bar of a symbol series as observed by the cTrader host (index order preserved).</summary>
public readonly record struct CloudSeriesBarSample(
    long OpenTimeUtcMs,
    double Open,
    double High,
    double Low,
    double Close);

/// <summary>
/// Pure multi-symbol synchronization helpers for the Cloud host: builds the evaluation universe and selects, per symbol,
/// ONLY the bar whose open time equals the decision bar open and that is already closed at the decision instant.
/// Never returns a forming bar, a later bar, or a carried-forward stale bar.
/// </summary>
public static class CleanSlateCloudMultiSymbolFeed
{
    /// <summary>Deterministic universe: chart symbol first, then configured symbols, open-position and pending-order symbols (ordinal distinct).</summary>
    public static IReadOnlyList<string> ResolveUniverse(
        string? chartSymbol,
        string? configuredUniverse,
        IEnumerable<string>? openPositionSymbols,
        IEnumerable<string>? pendingOrderSymbols)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<string>();
        void Add(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return;
            var t = s.Trim();
            if (seen.Add(t)) list.Add(t);
        }
        Add(chartSymbol);
        if (!string.IsNullOrWhiteSpace(configuredUniverse))
            foreach (var part in configuredUniverse.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                Add(part);
        if (openPositionSymbols is not null)
            foreach (var s in openPositionSymbols.OrderBy(x => x, StringComparer.Ordinal)) Add(s);
        if (pendingOrderSymbols is not null)
            foreach (var s in pendingOrderSymbols.OrderBy(x => x, StringComparer.Ordinal)) Add(s);
        return list;
    }

    /// <summary>
    /// Index of the synchronized closed bar: OpenTime == decisionBarOpenUtcMs, and closed at decisionCloseUtcMs
    /// (a later bar exists in the series, or decisionBarOpenUtcMs + barPeriodMs &lt;= decisionCloseUtcMs).
    /// Returns -1 when absent (symbol omitted from this timestamp; never substituted).
    /// </summary>
    public static int FindSynchronizedClosedBarIndex(
        IReadOnlyList<CloudSeriesBarSample>? series,
        long decisionBarOpenUtcMs,
        long barPeriodMs,
        long decisionCloseUtcMs)
    {
        if (series is null || series.Count == 0 || barPeriodMs <= 0L) return -1;
        for (var i = series.Count - 1; i >= 0; i--)
        {
            var t = series[i].OpenTimeUtcMs;
            if (t > decisionBarOpenUtcMs) continue;
            if (t < decisionBarOpenUtcMs) return -1;
            var hasLaterBar = i < series.Count - 1;
            var periodElapsed = decisionBarOpenUtcMs + barPeriodMs <= decisionCloseUtcMs;
            return hasLaterBar || periodElapsed ? i : -1;
        }
        return -1;
    }
}
