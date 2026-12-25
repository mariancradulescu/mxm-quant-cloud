// MXM Track A PR-A2 (A5 / IV.2) — Single Native Executive Authority (Core–Replay–Cloud).
// One canonical, deterministic, stateless-reconstructible decision authority consumed by Wave2Eval,
// Mxm.Replay (CleanSlateCoreSession) and Mxm.Cloud (CleanSlateCloudStatelessAdapter):
//  * Signal: canonical CausalCompactAlphaSignalEngine (Val 13, no new/unpromoted alpha).
//  * Universe: explicit InformationalUniverse vs ExecutableUniverse partition on REAL current equity E
//    (MinLotMargin <= MarginFraction*E, MinLotWCL <= WclFraction*E), fail-closed, zero hardcoded capital.
//  * Determinism: clock comes exclusively from closed bars; no I/O, no wall clock, no randomness.
//  * Digest: SHA-256 over a canonical invariant-culture decision stream (cross-surface parity proof).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Mxm.Core.CleanSlate;

/// <summary>Fail-closed config for the Informational vs Executable universe partition (fractions of real equity E).</summary>
public sealed record UniversePartitionConfig
{
    public decimal MaxMinLotMarginFractionOfEquity { get; init; } = 0.35m;
    public decimal MaxMinLotWorstCaseLossFractionOfEquity { get; init; } = 0.045m;

    public static bool IsValid(UniversePartitionConfig? cfg) =>
        cfg is not null &&
        cfg.MaxMinLotMarginFractionOfEquity > 0m && cfg.MaxMinLotMarginFractionOfEquity <= 1m &&
        cfg.MaxMinLotWorstCaseLossFractionOfEquity > 0m && cfg.MaxMinLotWorstCaseLossFractionOfEquity <= 1m;
}

/// <summary>Per-symbol min-lot economics in EUR used to partition the executable universe.</summary>
public readonly record struct ExecutiveInstrumentEconomics(
    string Symbol,
    decimal MinLotMarginEur,
    decimal MinLotWorstCaseLossEur)
{
    /// <summary>
    /// Canonical, surface-independent min-lot economics from a closed quote:
    /// margin = minUnits * marginPerUnit; WCL = minUnits * (mid*eurPerUnitPerPrice*(worstStopFraction + gapQ99)
    ///   + spread*eurPerUnitPerPrice + adverseSlippage*eurPerUnitPerPrice + entryCost + closeCost).
    /// Non-finite / non-positive inputs return zero values (which are then rejected fail-closed).
    /// </summary>
    public static ExecutiveInstrumentEconomics FromQuote(
        string symbol,
        decimal bid,
        decimal ask,
        decimal eurPerUnitPerPrice,
        decimal minVolumeUnits,
        decimal marginPerUnitEur,
        decimal entryCostPerUnitEur,
        decimal closeCostPerUnitEur,
        decimal adverseSlippagePrice,
        decimal gapFractionQ99,
        decimal worstStopFraction)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        if (bid <= 0m || ask < bid || eurPerUnitPerPrice <= 0m || minVolumeUnits <= 0m || marginPerUnitEur <= 0m ||
            entryCostPerUnitEur < 0m || closeCostPerUnitEur < 0m || adverseSlippagePrice < 0m || gapFractionQ99 < 0m ||
            worstStopFraction <= 0m)
            return new ExecutiveInstrumentEconomics(symbol, 0m, 0m);
        var mid = (bid + ask) / 2m;
        var perUnit = mid * eurPerUnitPerPrice * (worstStopFraction + gapFractionQ99)
                      + (ask - bid) * eurPerUnitPerPrice
                      + adverseSlippagePrice * eurPerUnitPerPrice
                      + entryCostPerUnitEur + closeCostPerUnitEur;
        return new ExecutiveInstrumentEconomics(symbol, marginPerUnitEur * minVolumeUnits, perUnit * minVolumeUnits);
    }
}

public sealed record UniverseExclusion(string Symbol, string Reason);

/// <summary>Explicit separation: InformationalUniverse (context) vs ExecutableUniverse (affordable on real equity E).</summary>
public sealed record UniversePartition(
    decimal EquityEur,
    IReadOnlyList<string> InformationalUniverse,
    IReadOnlyList<string> ExecutableUniverse,
    IReadOnlyList<UniverseExclusion> Exclusions)
{
    public const string RejectInvalidEquity = "REJECT_INVALID_EQUITY";
    public const string RejectMissingEconomics = "REJECT_MISSING_ECONOMICS";
    public const string RejectNonPositiveMargin = "REJECT_NONPOSITIVE_MIN_LOT_MARGIN";
    public const string RejectNonPositiveWcl = "REJECT_NONPOSITIVE_MIN_LOT_WCL";
    public const string RejectMarginOverEquityFraction = "REJECT_MIN_LOT_MARGIN_OVER_EQUITY_FRACTION";
    public const string RejectWclOverEquityFraction = "REJECT_MIN_LOT_WCL_OVER_EQUITY_FRACTION";

    public bool IsExecutable(string symbol)
    {
        for (var i = 0; i < ExecutableUniverse.Count; i++)
            if (string.Equals(ExecutableUniverse[i], symbol, StringComparison.Ordinal)) return true;
        return false;
    }

    public static UniversePartition Compute(
        decimal equityEur,
        IEnumerable<string> informationalSymbols,
        IReadOnlyDictionary<string, ExecutiveInstrumentEconomics>? economics,
        UniversePartitionConfig config)
    {
        ArgumentNullException.ThrowIfNull(informationalSymbols);
        if (!UniversePartitionConfig.IsValid(config))
            throw new ArgumentException("Invalid UniversePartitionConfig (fractions must be in (0,1]).", nameof(config));
        var info = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var s in informationalSymbols)
            if (!string.IsNullOrWhiteSpace(s)) info.Add(s);
        var infoList = new List<string>(info);
        var exec = new List<string>();
        var excl = new List<UniverseExclusion>();
        foreach (var s in infoList)
        {
            string? reason = null;
            if (equityEur <= 0m) reason = RejectInvalidEquity;
            else if (economics is null || !economics.TryGetValue(s, out var e)) reason = RejectMissingEconomics;
            else if (e.MinLotMarginEur <= 0m) reason = RejectNonPositiveMargin;
            else if (e.MinLotWorstCaseLossEur <= 0m) reason = RejectNonPositiveWcl;
            else if (e.MinLotMarginEur > config.MaxMinLotMarginFractionOfEquity * equityEur) reason = RejectMarginOverEquityFraction;
            else if (e.MinLotWorstCaseLossEur > config.MaxMinLotWorstCaseLossFractionOfEquity * equityEur) reason = RejectWclOverEquityFraction;
            if (reason is null) exec.Add(s);
            else excl.Add(new UniverseExclusion(s, reason));
        }
        return new UniversePartition(equityEur, infoList, exec, excl);
    }
}

/// <summary>Stateless broker-derived snapshot for one closed-bar decision timestamp (AUTO-01).</summary>
public sealed record ExecutiveSnapshot(
    long DecisionTimeUtcMs,
    IReadOnlyList<CausalRlsH1Bar> ClosedBars,
    decimal EquityEur,
    IReadOnlyDictionary<string, ExecutiveInstrumentEconomics> Economics,
    IReadOnlyCollection<(string Symbol, int HorizonHours)>? OpenSymbolHorizons = null,
    // EXP-C1 (opt-in, default OFF): per-symbol min-lot inputs for the per-candidate partition, current peak and committed margin.
    // Ignored unless the authority was built with expC1CausalConstraintCleanup = true.
    IReadOnlyDictionary<string, ExpC1InstrumentInputs>? ExpC1Inputs = null,
    decimal ExpC1PeakEquityEur = 0m,
    decimal ExpC1UsedMarginEur = 0m,
    decimal? ExpC1BrokerFreeMarginEur = null);

public sealed record ExecutiveDecision(
    long DecisionTimeUtcMs,
    string Symbol,
    int HorizonHours,
    int Direction,
    string Action,
    string Reason,
    double PredictedGrossEdgeBps,
    double EdgeLcbBps,
    double StopDistanceFraction,
    decimal MinLotMarginEur,
    decimal MinLotWorstCaseLossEur);

public sealed record ExecutiveDecisionSet(
    long DecisionTimeUtcMs,
    UniversePartition Partition,
    IReadOnlyList<CausalRlsSignalCandidate> ExecutableSignals,
    IReadOnlyList<ExecutiveDecision> Decisions,
    IReadOnlyList<(string Symbol, int HorizonHours)> OpenSymbolHorizons,
    IReadOnlyList<CausalRlsSignalCandidate>? InformationalSignals = null)
{
    /// <summary>
    /// E14/E180 remediation: every causal candidate emitted at this timestamp, in canonical order, BEFORE the
    /// entry-admission filters (capital partition / already-open pair). Information for managing EXISTING
    /// positions only; it never grants entry authority (entries must keep using <see cref="ExecutableSignals"/>).
    /// Not part of <see cref="NativeExecutiveAuthority.CanonicalLine"/>: Decisions already record every candidate,
    /// so decision digests and Core–Replay–Cloud parity are unchanged.
    /// </summary>
    public IReadOnlyList<CausalRlsSignalCandidate> ManagementSignals => InformationalSignals ?? ExecutableSignals;
}

/// <summary>Single native executive decision contract shared by Wave2Eval, Mxm.Replay and Mxm.Cloud.</summary>
public interface IExecutiveAuthority
{
    UniversePartitionConfig PartitionConfig { get; }
    CausalCompactAlphaConfig SignalConfig { get; }
    IReadOnlyList<int> HorizonsHours { get; }
    decimal WorstStopFraction { get; }
    ExecutiveDecisionSet Decide(ExecutiveSnapshot snapshot);
    CausalCompactAlphaTelemetrySnapshot GetTelemetrySnapshot();
}

public sealed class NativeExecutiveAuthority : IExecutiveAuthority
{
    public const string ActionAdmit = "ADMIT";
    public const string ActionReject = "REJECT";
    public const string ReasonAdmitExecutable = "ADMIT_EXECUTABLE_UNIVERSE";
    public const string ReasonNotExecutable = "REJECT_NOT_IN_EXECUTABLE_UNIVERSE";
    public const string ReasonAlreadyOpen = "SKIP_ALREADY_OPEN_SYMBOL_HORIZON";

    private readonly CausalCompactAlphaSignalEngine? _engine;
    private readonly CausalMacroMicroSignalEngine? _macroMicroEngine;
    private readonly CausalIntradayStructureSignalEngine? _intradayEngine;
    private long _lastDecisionTimeUtcMs = long.MinValue;

    public NativeExecutiveAuthority(
        CausalCompactAlphaConfig? signalConfig = null,
        UniversePartitionConfig? partitionConfig = null,
        CausalMacroMicroConfig? macroMicroConfig = null,
        CausalIntradayStructureConfig? intradayConfig = null,
        bool expC1CausalConstraintCleanup = false)
    {
        ExpC1ConstraintCleanupEnabled = expC1CausalConstraintCleanup;
        SignalConfig = signalConfig ?? new CausalCompactAlphaConfig();
        PartitionConfig = partitionConfig ?? new UniversePartitionConfig();
        if (!UniversePartitionConfig.IsValid(PartitionConfig))
            throw new ArgumentException("Invalid UniversePartitionConfig.", nameof(partitionConfig));
        MacroMicroConfig = macroMicroConfig;
        IntradayConfig = intradayConfig;

        bool useMacroMicro = macroMicroConfig is not null && macroMicroConfig.Arm != MacroMicroArm.Arm0ControlCompactAlpha;
        bool useIntraday = intradayConfig is not null && intradayConfig.Arm != IntradayStructureArm.Arm0ControlCompactAlpha;
        if (useMacroMicro && useIntraday)
            throw new ArgumentException("Cannot activate both MacroMicroConfig and IntradayConfig simultaneously.", nameof(intradayConfig));

        if (useIntraday)
        {
            ActiveArm = MacroMicroArm.Arm0ControlCompactAlpha;
            ActiveIntradayArm = intradayConfig!.Arm;
            _intradayEngine = new CausalIntradayStructureSignalEngine(intradayConfig);
        }
        else if (useMacroMicro)
        {
            ActiveArm = macroMicroConfig!.Arm;
            ActiveIntradayArm = IntradayStructureArm.Arm0ControlCompactAlpha;
            _macroMicroEngine = new CausalMacroMicroSignalEngine(macroMicroConfig);
        }
        else
        {
            ActiveArm = MacroMicroArm.Arm0ControlCompactAlpha;
            ActiveIntradayArm = IntradayStructureArm.Arm0ControlCompactAlpha;
            _engine = new CausalCompactAlphaSignalEngine(SignalConfig);
        }
    }

    public UniversePartitionConfig PartitionConfig { get; }
    /// <summary>EXP-C1 Causal Constraint Cleanup (opt-in, default false). When false Decide is byte-identical to main.</summary>
    public bool ExpC1ConstraintCleanupEnabled { get; }
    public CausalCompactAlphaConfig SignalConfig { get; }
    public CausalMacroMicroConfig? MacroMicroConfig { get; }
    public CausalIntradayStructureConfig? IntradayConfig { get; }
    public MacroMicroArm ActiveArm { get; }
    public IntradayStructureArm ActiveIntradayArm { get; }
    public IReadOnlyList<int> HorizonsHours =>
        _intradayEngine is not null ? _intradayEngine.HorizonsHours
        : (_macroMicroEngine is not null ? _macroMicroEngine.HorizonsHours : _engine!.HorizonsHours);
    public decimal WorstStopFraction =>
        _intradayEngine is not null ? _intradayEngine.WorstStopFraction
        : (_macroMicroEngine is not null ? _macroMicroEngine.WorstStopFraction : (decimal)SignalConfig.MaxStopFraction);
    public CausalCompactAlphaTelemetrySnapshot GetTelemetrySnapshot() =>
        _intradayEngine is not null ? _intradayEngine.GetCompactCompatibleTelemetrySnapshot()
        : (_macroMicroEngine is not null ? _macroMicroEngine.GetCompactCompatibleTelemetrySnapshot() : _engine!.GetTelemetrySnapshot());
    public CausalMacroMicroTelemetrySnapshot? GetMacroMicroTelemetrySnapshot() => _macroMicroEngine?.GetMacroMicroTelemetrySnapshot();
    public CausalIntradayStructureTelemetrySnapshot? GetIntradayTelemetrySnapshot() => _intradayEngine?.GetIntradayTelemetrySnapshot();

    /// <summary>
    /// AUTO-01: rebuilds an authority purely from broker closed-bar history (zero LocalStorage). Each historical
    /// timestamp is fed through the exact same causal update path as live Decide, so the reconstructed state is
    /// identical to a continuously running instance.
    /// </summary>
    public static NativeExecutiveAuthority ReconstructFromHistory(
        IEnumerable<(long DecisionTimeUtcMs, IReadOnlyList<CausalRlsH1Bar> ClosedBars)> history,
        CausalCompactAlphaConfig? signalConfig = null,
        UniversePartitionConfig? partitionConfig = null,
        CausalMacroMicroConfig? macroMicroConfig = null,
        CausalIntradayStructureConfig? intradayConfig = null,
        bool expC1CausalConstraintCleanup = false)
    {
        ArgumentNullException.ThrowIfNull(history);
        var a = new NativeExecutiveAuthority(signalConfig, partitionConfig, macroMicroConfig, intradayConfig, expC1CausalConstraintCleanup);
        foreach (var (t, bars) in history)
            a.WarmupTimestamp(t, bars);
        return a;
    }

    /// <summary>Causal warmup of one historical timestamp (no decisions emitted).</summary>
    public void WarmupTimestamp(
        long decisionTimeUtcMs,
        IReadOnlyList<CausalRlsH1Bar> closedBars)
    {
        ArgumentNullException.ThrowIfNull(closedBars);
        AdvanceClock(decisionTimeUtcMs);
        _ = _intradayEngine is not null
            ? _intradayEngine.OnTimestampClosed(decisionTimeUtcMs, closedBars)
            : (_macroMicroEngine is not null
                ? _macroMicroEngine.OnTimestampClosed(decisionTimeUtcMs, closedBars)
                : _engine!.OnTimestampClosed(decisionTimeUtcMs, closedBars));
    }

    public ExecutiveDecisionSet Decide(ExecutiveSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(snapshot.ClosedBars);
        ArgumentNullException.ThrowIfNull(snapshot.Economics);
        AdvanceClock(snapshot.DecisionTimeUtcMs);
        var infoSymbols = new List<string>(snapshot.ClosedBars.Count);
        for (var i = 0; i < snapshot.ClosedBars.Count; i++) infoSymbols.Add(snapshot.ClosedBars[i].Symbol);
        // EXP-C1 (opt-in): one margin cap at symbol level; the WCL check moves to each candidate (real stop, causal gap).
        var partition = ExpC1ConstraintCleanupEnabled
            ? ExpC1CausalConstraintCleanup.ComputePartition(snapshot, infoSymbols)
            : UniversePartition.Compute(snapshot.EquityEur, infoSymbols, snapshot.Economics, PartitionConfig);

        // Informational universe always feeds the causal state (class pooling/telemetry), regardless of capital.
        var signals = _intradayEngine is not null
            ? _intradayEngine.OnTimestampClosed(snapshot.DecisionTimeUtcMs, snapshot.ClosedBars)
            : (_macroMicroEngine is not null
                ? _macroMicroEngine.OnTimestampClosed(snapshot.DecisionTimeUtcMs, snapshot.ClosedBars)
                : _engine!.OnTimestampClosed(snapshot.DecisionTimeUtcMs, snapshot.ClosedBars));

        var open = new SortedSet<(string, int)>();
        if (snapshot.OpenSymbolHorizons is not null)
            foreach (var oh in snapshot.OpenSymbolHorizons)
            {
                if (string.IsNullOrWhiteSpace(oh.Symbol) || oh.HorizonHours <= 0)
                    throw new ArgumentException("Invalid open (symbol, horizon) pair.", nameof(snapshot));
                open.Add((oh.Symbol, oh.HorizonHours));
            }
        var openList = new List<(string Symbol, int HorizonHours)>(open.Count);
        foreach (var oh in open) openList.Add(oh);

        var ordered = new List<CausalRlsSignalCandidate>(signals);
        ordered.Sort(static (x, y) =>
        {
            var c = string.CompareOrdinal(x.Symbol, y.Symbol);
            if (c != 0) return c;
            c = x.HorizonHours.CompareTo(y.HorizonHours);
            return c != 0 ? c : x.Direction.CompareTo(y.Direction);
        });
        var executable = new List<CausalRlsSignalCandidate>(ordered.Count);
        var decisions = new List<ExecutiveDecision>(ordered.Count);
        foreach (var s in ordered)
        {
            snapshot.Economics.TryGetValue(s.Symbol, out var econ);
            string action, reason;
            decimal expC1Wcl = 0m;
            string? expC1Reason = null;
            if (!partition.IsExecutable(s.Symbol))
            {
                action = ActionReject;
                reason = ReasonNotExecutable;
                for (var i = 0; i < partition.Exclusions.Count; i++)
                    if (string.Equals(partition.Exclusions[i].Symbol, s.Symbol, StringComparison.Ordinal))
                    { reason = ReasonNotExecutable + ":" + partition.Exclusions[i].Reason; break; }
            }
            else if (ExpC1ConstraintCleanupEnabled &&
                     !ExpC1CausalConstraintCleanup.EvaluateCandidate(snapshot, s, out expC1Wcl, out expC1Reason))
            {
                action = ActionReject;
                reason = ReasonNotExecutable + ":" + expC1Reason;
            }
            else if (open.Contains((s.Symbol, s.HorizonHours)))
            {
                action = ActionReject;
                reason = ReasonAlreadyOpen;
            }
            else
            {
                action = ActionAdmit;
                reason = ReasonAdmitExecutable;
                executable.Add(s);
            }
            decisions.Add(new ExecutiveDecision(
                snapshot.DecisionTimeUtcMs, s.Symbol, s.HorizonHours, s.Direction, action, reason,
                s.PredictedGrossEdgeBps, s.EdgeLcbBps, s.StopDistanceFraction, econ.MinLotMarginEur,
                ExpC1ConstraintCleanupEnabled ? expC1Wcl : econ.MinLotWorstCaseLossEur));
        }
        return new ExecutiveDecisionSet(snapshot.DecisionTimeUtcMs, partition, executable, decisions, openList, ordered.AsReadOnly());
    }

    private void AdvanceClock(long t)
    {
        if (t <= _lastDecisionTimeUtcMs)
            throw new ArgumentException("Executive authority timestamps must be strictly increasing.", nameof(t));
        _lastDecisionTimeUtcMs = t;
    }

    /// <summary>Canonical invariant-culture line for one decision set (partition + decisions).</summary>
    public static string CanonicalLine(ExecutiveDecisionSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var ic = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("T=").Append(set.DecisionTimeUtcMs.ToString(ic))
          .Append("|E=").Append(set.Partition.EquityEur.ToString(ic))
          .Append("|INFO=").Append(string.Join(",", set.Partition.InformationalUniverse))
          .Append("|EXEC=").Append(string.Join(",", set.Partition.ExecutableUniverse))
          .Append("|OPEN=");
        foreach (var o in set.OpenSymbolHorizons) sb.Append(o.Symbol).Append(':').Append(o.HorizonHours.ToString(ic)).Append(';');
        sb.Append("|EXCL=");
        foreach (var x in set.Partition.Exclusions) sb.Append(x.Symbol).Append(':').Append(x.Reason).Append(';');
        foreach (var d in set.Decisions)
            sb.Append("|D=").Append(d.Symbol).Append(',').Append(d.HorizonHours.ToString(ic)).Append(',')
              .Append(d.Direction.ToString(ic)).Append(',').Append(d.Action).Append(',').Append(d.Reason).Append(',')
              .Append(d.PredictedGrossEdgeBps.ToString("R", ic)).Append(',').Append(d.EdgeLcbBps.ToString("R", ic)).Append(',')
              .Append(d.StopDistanceFraction.ToString("R", ic)).Append(',').Append(d.MinLotMarginEur.ToString(ic)).Append(',')
              .Append(d.MinLotWorstCaseLossEur.ToString(ic));
        return sb.ToString();
    }

    /// <summary>SHA-256 (lowercase hex) over the canonical decision stream.</summary>
    public static string ComputeDecisionDigest(IEnumerable<ExecutiveDecisionSet> stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var sb = new StringBuilder();
        foreach (var s in stream) sb.Append(CanonicalLine(s)).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}

/// <summary>Canonical bar conversion shared by every surface (closed H1 bar -> CausalRlsH1Bar).</summary>
public static class ExecutiveBarAdapter
{
    public const long H1Ms = 3_600_000L;

    /// <summary>Builds the canonical closed H1 bar from bid/ask quote fields; returns null when not usable (fail-closed).</summary>
    public static CausalRlsH1Bar? FromQuote(
        string symbol, long closeTimeUtcMs, decimal bid, decimal ask, decimal high, decimal low, decimal? open,
        double costBps, CausalFinancingProfile? financing = null, double m5ToH1RealizedVolRatio = double.NaN,
        CausalIntradayM5Snapshot? intradayM5Snapshot = null)
    {
        if (string.IsNullOrWhiteSpace(symbol) || bid <= 0m || ask < bid) return null;
        // Track A PR-A2 R1-m1: invalid round-trip cost is fail-closed (never coerced to 0).
        if (!double.IsFinite(costBps) || costBps < 0d) return null;
        var mid = (bid + ask) / 2m;
        var o = open is > 0m ? open.Value : mid;
        var h = Math.Max(Math.Max(high, o), mid);
        var l = low > 0m ? Math.Min(Math.Min(low, o), mid) : Math.Min(o, mid);
        var spreadBps = (double)((ask - bid) / mid * 10_000m);
        var sanitizedRvRatio = double.IsFinite(m5ToH1RealizedVolRatio) && m5ToH1RealizedVolRatio > 0d
            ? m5ToH1RealizedVolRatio
            : double.NaN;
        CausalIntradayM5Snapshot? sanitizedIntraday = intradayM5Snapshot.HasValue &&
            intradayM5Snapshot.Value.IsValid &&
            intradayM5Snapshot.Value.DecisionTimeUtcMs <= closeTimeUtcMs
            ? intradayM5Snapshot.Value
            : null;
        return new CausalRlsH1Bar(symbol, closeTimeUtcMs - H1Ms, closeTimeUtcMs, o, h, l, mid,
            Math.Max(0d, double.IsFinite(spreadBps) ? spreadBps : 0d),
            costBps, financing, sanitizedRvRatio, sanitizedIntraday);
    }

    /// <summary>
    /// Track A PR-A2 R1-M1: canonical causal financing profile for a closed bar, shared by Replay and Cloud
    /// (same CausalFinancingCostEstimator.FromAdverseDailySwapPerUnitEur call as the legacy MhTsr/shadow paths).
    /// Null when swap is disabled, non-positive, or the conversion inputs are not positive.
    /// </summary>
    public static CausalFinancingProfile? FinancingFromDailySwap(
        bool includeCausalSwap, decimal adverseSwapPerDayPerUnitEur, decimal bid, decimal ask, decimal eurPerUnitPerPrice,
        DayOfWeek tripleSwapWeekday, int rolloverUtcMinute, long decisionCloseTimeUtcMs, bool chargeWeekends)
    {
        if (!includeCausalSwap || adverseSwapPerDayPerUnitEur <= 0m || bid <= 0m || ask < bid || eurPerUnitPerPrice <= 0m)
            return null;
        return CausalFinancingCostEstimator.FromAdverseDailySwapPerUnitEur(
            adverseSwapPerDayPerUnitEur, (bid + ask) / 2m, eurPerUnitPerPrice,
            tripleSwapDayOfWeek: tripleSwapWeekday,
            rolloverHourUtc: Math.Clamp(rolloverUtcMinute / 60, 0, 23),
            decisionCloseTimeUtcMs: decisionCloseTimeUtcMs,
            chargeWeekends: chargeWeekends);
    }
}

/// <summary>
/// Track A PR-A2 (A5 cutover): candidate source for Replay and Cloud. NativeExecutiveAuthority is the DEFAULT;
/// LegacyMhTsr exists only as an explicit opt-in for legacy MhTsrEngine-specific tests.
/// </summary>
public enum ExecutiveSignalMode
{
    NativeExecutiveAuthority = 0,
    LegacyMhTsr = 1,
}

/// <summary>One executable candidate actually emitted by a surface into the allocator / order-intent pipeline.</summary>
public sealed record ExecutiveEmittedCandidate(long DecisionTimeUtcMs, int HorizonHours, CleanSlateCandidate Candidate);

/// <summary>Stateless open (symbol, horizon) book shared by every surface.</summary>
public static class ExecutiveOpenBook
{
    /// <summary>
    /// Open pairs from broker position labels (AUTO-01: the label carries the horizon, zero LocalStorage).
    /// A position whose label cannot be parsed blocks EVERY horizon of its symbol (fail-closed).
    /// </summary>
    public static IReadOnlyCollection<(string Symbol, int HorizonHours)> FromLabels(
        IEnumerable<(string Symbol, string? Label)> positions, IReadOnlyList<int> horizons)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(horizons);
        var set = new SortedSet<(string, int)>();
        foreach (var (sym, label) in positions)
        {
            if (string.IsNullOrWhiteSpace(sym)) continue;
            if (CleanSlateOrderLabel.TryParse(label, out var parsed) && parsed is not null &&
                string.Equals(parsed.Symbol, sym, StringComparison.Ordinal))
                set.Add((sym, parsed.HorizonBars));
            else
                foreach (var h in horizons) set.Add((sym, h));
        }
        var list = new List<(string Symbol, int HorizonHours)>(set.Count);
        foreach (var x in set) list.Add(x);
        return list;
    }

    /// <summary>Canonical SHA-256 over the emitted executable candidates (exact decimal/double fields).</summary>
    public static string ComputeEmittedCandidateDigest(IEnumerable<ExecutiveEmittedCandidate> emitted)
    {
        ArgumentNullException.ThrowIfNull(emitted);
        var ic = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        foreach (var e in emitted)
        {
            var c = e.Candidate;
            sb.Append(e.DecisionTimeUtcMs.ToString(ic)).Append('|').Append(c.Symbol).Append('|').Append(e.HorizonHours.ToString(ic))
              .Append('|').Append(c.Direction.ToString(ic)).Append('|').Append(c.ReferencePrice.ToString(ic))
              .Append('|').Append(c.StopDistancePrice.ToString(ic)).Append('|').Append(c.ExpectedGrossPerUnitEur.ToString(ic))
              .Append('|').Append(c.ExpectedCostPerUnitEur.ToString(ic)).Append('|').Append(c.SigmaCyclePerUnitEur.ToString(ic))
              .Append('|').Append(c.MarginPerUnitEur.ToString(ic)).Append('|').Append(c.ScoreLowerBound.ToString("R", ic))
              .Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}
