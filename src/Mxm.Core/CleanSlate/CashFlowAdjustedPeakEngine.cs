// MXM Phase 1 Dual-Mode Operational & Cash-Flow Adjusted Unitized NAV HWM Engine.
//
//  * HistoricalQualification: canonical 300 EUR OWNER_SPEC baseline, ZERO deposits/withdrawals,
//    strictly < 30% continuous DD (preserves Wave 2 bit-exact semantics).
//  * LiveOperational: ANY strictly positive balance (<300, =300, >300 EUR), with or without
//    prior trades, across stop/restart cycles, using institutional unitized NAV accounting:
//      - Deposits issue new units at current NAV/unit -> NEVER treated as profit, NEVER erase DD.
//      - Withdrawals redeem units at current NAV/unit -> NEVER treated as drawdown, NEVER trigger false FloorGuard.
//      - Real trading gains/losses move NAV/unit cleanly -> continuous DD = 1 - (NavPerUnit / PeakNavPerUnit)
//        is mathematically invariant to deposits & withdrawals.
//  * Stateless stop/restart reconstruction from ordered broker cash-flow + deal history + current equity
//    produces bit-exact identical NavPerUnit, PeakNavPerUnit, DrawdownFraction, FloorEur, and RemainingRiskBudgetEur.
//  * Pure decimal arithmetic, ZERO I/O, ZERO LocalStorage, AccessRights.None compatible, strictly fail-closed.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Mxm.Core.CleanSlate;

public enum OperationalCapitalMode
{
    /// <summary>
    /// Canonical OWNER_SPEC.md historical qualification baseline: exact 300 EUR initial capital,
    /// zero deposits/withdrawals, strictly &lt; 30% continuous drawdown.
    /// </summary>
    HistoricalQualification = 0,

    /// <summary>
    /// Real operational mode: any strictly positive balance (&lt;300, =300, &gt;300 EUR), with or without
    /// prior trades, across stop/restart cycles, with unitized NAV HWM adjusted for broker cash flows.
    /// </summary>
    LiveOperational = 1,
}

public enum BrokerCashFlowKind
{
    Deposit = 1,
    Withdrawal = -1,
}

/// <summary>
/// Broker-verified cash-flow event matching cTrader Algo.Transactions semantics.
/// AmountEur is always strictly positive; Kind determines sign (+Deposit, -Withdrawal).
/// </summary>
public sealed record BrokerCashFlowTransaction(
    long TransactionId,
    long TimestampUtcMs,
    BrokerCashFlowKind Kind,
    decimal AmountEur,
    decimal? BalanceAfterEur = null,
    decimal? PreCashFlowEquityEur = null)
{
    public decimal SignedDeltaEur => Kind switch
    {
        BrokerCashFlowKind.Deposit => AmountEur,
        BrokerCashFlowKind.Withdrawal => -AmountEur,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), "Cash-flow kind must be Deposit or Withdrawal."),
    };
}

/// <summary>
/// Broker-verified closed trade settlement matching cTrader Algo.History semantics.
/// </summary>
public sealed record BrokerRealizedDeal(
    long DealId,
    long TimestampUtcMs,
    string Symbol,
    decimal NetProfitEur,
    decimal? BalanceAfterEur = null,
    bool AfterSameTimestampCashFlows = false);

/// <summary>
/// Immutable point-in-time snapshot of the unitized NAV HWM and continuous DD state.
/// </summary>
public sealed record CashFlowAdjustedPeakSnapshot(
    OperationalCapitalMode Mode,
    bool IsValid,
    string? FailureReason,
    decimal InitialCapitalEur,
    decimal CurrentEquityEur,
    decimal RealizedBalanceEur,
    decimal Units,
    decimal NavPerUnit,
    decimal PeakNavPerUnit,
    decimal EffectivePeakEquityEur,
    decimal DrawdownFraction,
    decimal FloorEur,
    decimal HardLimitFloorEur,
    decimal RemainingRiskBudgetEur,
    decimal CumulativeDepositsEur,
    decimal CumulativeWithdrawalsEur,
    decimal CumulativeNetCashFlowEur,
    decimal CumulativeRealizedPnlEur,
    long LastEventTimestampUtcMs,
    int ProcessedCashFlowCount,
    int ProcessedDealCount,
    string Provenance,
    bool EquityAuthorityUnknown = false,
    decimal? ProvisionalDrawdownFraction = null);

/// <summary>
/// IA3-M1 (2026-12-24): a broker-reported account equity that the LIVE adapter observed at a sync (ledger capture time)
/// while its equity authority was known. In-memory only (ZERO STORAGE LOCAL). Re-injected into a stateless re-derivation
/// at its own timestamp, divided by the re-derived units at that moment, so adoption of a re-derived engine can never
/// discard a pre-flow equity peak that live has demonstrated from the broker.
/// </summary>
public sealed record ObservedEquityAnchor(long TimestampUtcMs, decimal EquityEur);

/// <summary>
/// DIRECTOR V4 decision (b)+(c), 2026-12-24: historical pre-flow peak coverage for a cash flow with unknown pre-flow
/// equity and unexcluded exposure, computed natively (HistoricalFloatingPeakReconstructor on the ledger prefix strictly
/// before the flow). Not covered => the flow stays suspended (b). Covered => PeakNavPerUnit is injected BEFORE the R2
/// window gate (c), so the gate reads max(ledger peak, historical pre-flow peak).
/// </summary>
public sealed record PreFlowPeakCoverage(bool IsCovered, decimal PeakNavPerUnit, string? Reason)
{
    public static PreFlowPeakCoverage Missing(string reason) => new(false, 0m, reason);
}

/// <summary>
/// Deterministic, zero-I/O, stateless-reconstructible Dual-Mode Cash-Flow Adjusted Unitized NAV HWM engine.
/// </summary>
public sealed class CashFlowAdjustedPeakEngine
{
    public const decimal CanonicalInitialCapitalEur = NativeContinuousRiskAllocator.InitialCapitalEur;
    public const decimal HardDrawdownLimitFraction = 0.30m;
    public const decimal FloorFraction = NativeContinuousRiskAllocator.FloorFraction;
    public const decimal SafetyBufferFraction = NativeContinuousRiskAllocator.SafetyBufferFraction;
    public const decimal BalanceContinuityToleranceEur = 0.02m;

    private readonly HashSet<long> _seenCashFlowIds = new();
    private readonly HashSet<long> _seenDealIds = new();
    private decimal _peakEquityNoCashFlow;
    private bool _isValid;
    private string? _failureReason;

    public CashFlowAdjustedPeakEngine(
        OperationalCapitalMode mode,
        decimal initialBalanceEur,
        string provenance,
        long initialTimestampUtcMs = 0L)
    {
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), "Unsupported operational capital mode.");
        if (string.IsNullOrWhiteSpace(provenance))
            throw new ArgumentException("Provenance must be non-empty.", nameof(provenance));
        if (initialTimestampUtcMs < 0L)
            throw new ArgumentOutOfRangeException(nameof(initialTimestampUtcMs), "Initial timestamp cannot be negative.");
        if (initialBalanceEur <= 0m)
            throw new ArgumentOutOfRangeException(nameof(initialBalanceEur), "Initial balance must be strictly positive.");
        if (mode == OperationalCapitalMode.HistoricalQualification && initialBalanceEur != CanonicalInitialCapitalEur)
            throw new ArgumentException(
                $"HistoricalQualification requires exact canonical initial capital {CanonicalInitialCapitalEur.ToString(CultureInfo.InvariantCulture)} EUR; got {initialBalanceEur.ToString(CultureInfo.InvariantCulture)} EUR.",
                nameof(initialBalanceEur));

        Mode = mode;
        Provenance = provenance;
        InitialCapitalEur = initialBalanceEur;
        RealizedBalanceEur = initialBalanceEur;
        CurrentEquityEur = initialBalanceEur;
        Units = initialBalanceEur;
        NavPerUnit = 1m;
        PeakNavPerUnit = 1m;
        _peakEquityNoCashFlow = initialBalanceEur;
        LastEventTimestampUtcMs = initialTimestampUtcMs;
        _isValid = true;
    }

    private CashFlowAdjustedPeakEngine(
        OperationalCapitalMode mode,
        decimal initialBalanceEur,
        string provenance,
        string failureReason)
    {
        Mode = mode;
        Provenance = string.IsNullOrWhiteSpace(provenance) ? "INVALID_PROVENANCE" : provenance;
        InitialCapitalEur = initialBalanceEur;
        _isValid = false;
        _failureReason = failureReason;
    }

    public OperationalCapitalMode Mode { get; }
    public string Provenance { get; }
    public bool IsValid => _isValid;
    public string? FailureReason => _failureReason;

    public decimal InitialCapitalEur { get; }
    public decimal RealizedBalanceEur { get; private set; }
    public decimal CurrentEquityEur { get; private set; }
    public decimal Units { get; private set; }
    public decimal NavPerUnit { get; private set; }
    public decimal PeakNavPerUnit { get; private set; }
    public decimal CumulativeDepositsEur { get; private set; }
    public decimal CumulativeWithdrawalsEur { get; private set; }
    public decimal CumulativeNetCashFlowEur => CumulativeDepositsEur - CumulativeWithdrawalsEur;
    public decimal CumulativeRealizedPnlEur { get; private set; }
    public long LastEventTimestampUtcMs { get; private set; }
    public int ProcessedCashFlowCount { get; private set; }
    public int ProcessedDealCount { get; private set; }

    /// <summary>
    /// Gate 1 (2026-12-24): true once a cash flow was settled while open exposure at the cash-flow moment could not be
    /// excluded AND the broker pre-flow equity (Transaction.Equity) was unknown. Units issued/redeemed at that flow are
    /// provisional (last observed NAV, never realized balance + invented 0 floating). Sticky: new-risk admission must stay
    /// suspended; protections (FloorGuard, stops) keep operating on the provisional NAV.
    /// </summary>
    public bool EquityAuthorityUnknown { get; private set; }
    public string? EquityAuthorityUnknownReason { get; private set; }

    /// <summary>
    /// Gate 1 (2026-12-24): true after a peak-neutral realized deal (other exposure open, its floating PnL at the deal
    /// moment unknown) until the next observed-equity update. NAV/peak are never raised from realized-only balance.
    /// </summary>
    public bool IsEquityObservationStale { get; private set; }

    /// <summary>Marks equity authority unknown (sticky) without changing balance, units, NAV, or peak.</summary>
    public void MarkEquityAuthorityUnknown(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Reason must be non-empty.", nameof(reason));
        if (!EquityAuthorityUnknown)
            EquityAuthorityUnknownReason = reason;
        EquityAuthorityUnknown = true;
    }

    /// <summary>
    /// Cash-flow adjusted High-Water Mark in current EUR: PeakNavPerUnit * Units
    /// (exact _peakEquityNoCashFlow when zero cash flows have occurred for bit-exact HistoricalQualification parity).
    /// </summary>
    public decimal EffectivePeakEquityEur
    {
        get
        {
            if (!_isValid) return 0m;
            if (ProcessedCashFlowCount == 0) return _peakEquityNoCashFlow;
            try { return checked(PeakNavPerUnit * Units); }
            catch (OverflowException) { return decimal.MaxValue; }
        }
    }

    /// <summary>
    /// Continuous drawdown fraction: 1 - (NavPerUnit / PeakNavPerUnit), invariant to deposits &amp; withdrawals.
    /// Returns 1m (100% DD) if invalid (fail-closed).
    /// </summary>
    public decimal DrawdownFraction
    {
        get
        {
            if (!_isValid || PeakNavPerUnit <= 0m) return 1m;
            // IG-M2 (2026-12-24): while equity authority is unknown the true DD is not demonstrable -> fail-closed 1.
            if (EquityAuthorityUnknown) return 1m;
            return ProvisionalDrawdownFraction;
        }
    }

    /// <summary>
    /// Diagnostic-only DD computed on the current (possibly provisional, balance-basis) units. Never used for protection
    /// or admission while <see cref="EquityAuthorityUnknown"/> is true (IG-M2).
    /// </summary>
    public decimal ProvisionalDrawdownFraction
    {
        get
        {
            if (!_isValid || PeakNavPerUnit <= 0m) return 1m;
            if (ProcessedCashFlowCount == 0 && _peakEquityNoCashFlow > 0m)
            {
                var ddNoCf = 1m - (CurrentEquityEur / _peakEquityNoCashFlow);
                return ddNoCf < 0m ? 0m : ddNoCf;
            }
            var dd = 1m - (NavPerUnit / PeakNavPerUnit);
            return dd < 0m ? 0m : dd;
        }
    }

    /// <summary>
    /// Continuous operational safety floor: (0.70 + 0.02) * EffectivePeakEquityEur.
    /// Unbounded (decimal.MaxValue) when invalid (fail-closed).
    /// </summary>
    public decimal FloorEur
    {
        get
        {
            if (!_isValid) return decimal.MaxValue;
            if (EquityAuthorityUnknown) return decimal.MaxValue; // IG-M2: unknown peak scale -> fail-closed floor
            var peak = EffectivePeakEquityEur;
            if (peak <= 0m || peak == decimal.MaxValue) return decimal.MaxValue;
            try { return checked(NativeContinuousRiskAllocator.AdmissionFloorEur(peak)); }
            catch (OverflowException) { return decimal.MaxValue; }
        }
    }

    /// <summary>
    /// Hard OWNER_SPEC 30% drawdown floor: 0.70 * EffectivePeakEquityEur.
    /// </summary>
    public decimal HardLimitFloorEur
    {
        get
        {
            if (!_isValid) return decimal.MaxValue;
            if (EquityAuthorityUnknown) return decimal.MaxValue; // IG-M2: unknown peak scale -> fail-closed floor
            var peak = EffectivePeakEquityEur;
            if (peak <= 0m || peak == decimal.MaxValue) return decimal.MaxValue;
            try { return checked(NativeContinuousRiskAllocator.HardDrawdownFloorEur(peak)); }
            catch (OverflowException) { return decimal.MaxValue; }
        }
    }

    /// <summary>
    /// Remaining EUR risk budget above the operational safety floor (0 when invalid or at/below floor).
    /// </summary>
    public decimal RemainingRiskBudgetEur
    {
        get
        {
            if (!_isValid) return 0m;
            var floor = FloorEur;
            if (floor == decimal.MaxValue) return 0m;
            var rem = CurrentEquityEur - floor;
            return rem > 0m ? rem : 0m;
        }
    }

    /// <summary>
    /// True strictly when continuous drawdown is below the 30% OWNER_SPEC limit and state is valid.
    /// </summary>
    public bool IsWithinHardDrawdownLimit => _isValid && DrawdownFraction < HardDrawdownLimitFraction;

    /// <summary>
    /// Converts a broker double value to decimal fail-closed (rejecting NaN, +/-Infinity, or decimal overflow).
    /// </summary>
    public static decimal ValidateFiniteDoubleToDecimal(double value, string paramName)
    {
        if (!double.IsFinite(value))
            throw new ArgumentException($"Non-finite numeric value for {paramName}.", paramName);
        try { return Convert.ToDecimal(value); }
        catch (OverflowException ex)
        {
            throw new ArgumentOutOfRangeException($"Numeric overflow converting {paramName} to decimal.", ex);
        }
    }

    /// <summary>
    /// Converts a broker double amount to a strictly positive decimal fail-closed.
    /// </summary>
    public static decimal ValidatePositiveDoubleToDecimal(double value, string paramName)
    {
        var d = ValidateFiniteDoubleToDecimal(value, paramName);
        if (d <= 0m)
            throw new ArgumentOutOfRangeException(paramName, $"{paramName} must be strictly positive.");
        return d;
    }

    /// <summary>
    /// Applies a broker-verified deposit or withdrawal using unitized NAV accounting.
    /// Deposits issue units at pre-cash-flow NAV; withdrawals redeem units at pre-cash-flow NAV.
    /// Neither changes NavPerUnit, PeakNavPerUnit, or DrawdownFraction.
    /// Fails closed (marks state invalid and throws) on any contract violation.
    /// </summary>
    /// <summary>
    /// Gate 1 (2026-12-24): settles a cash flow whose broker pre-flow equity is unknown while open exposure at the
    /// cash-flow moment cannot be excluded. Does NOT invent floating 0: units are issued/redeemed at the last observed
    /// NAV (provisional), the flow is still never profit/drawdown, and equity authority is marked unknown (sticky).
    /// When the broker pre-flow equity is present, this is exactly ApplyCashFlow.
    /// </summary>
    public CashFlowAdjustedPeakSnapshot ApplyCashFlowWithUnknownPreEquity(BrokerCashFlowTransaction transaction, string reason)
    {
        if (!_isValid)
            throw new InvalidOperationException($"Engine is in fail-closed invalid state: {_failureReason}");
        if (transaction is null)
            return FailClosedAndThrow("CASH_FLOW_NULL", new ArgumentNullException(nameof(transaction)));
        if (transaction.PreCashFlowEquityEur.HasValue)
            return ApplyCashFlow(transaction);
        // IG-M1 (2026-12-24): balance-basis provisional unitization. The pre-flow REALIZED balance is ledger-exact and identical
        // in live sync and stateless Reconstruct (the last observed NAV is not reproducible after restart). It is NOT an equity
        // claim: while EquityAuthorityUnknown, DrawdownFraction=1, FloorEur/HardLimitFloorEur=MaxValue, RemainingRiskBudget=0,
        // DualModeContinuousRiskAllocator.FloorGuard takes the unknown-peak path (IA2-M1 fix, 2026-12-24) and new risk is suspended,
        // so no protection or admission reads these provisional units.
        var provisionalPreEquity = RealizedBalanceEur;
        ApplyCashFlow(transaction with { PreCashFlowEquityEur = provisionalPreEquity });
        MarkEquityAuthorityUnknown(reason);
        return Snapshot();
    }

    /// <summary>
    /// Gate 1 interval (2026-12-24): cash flow with unknown pre-flow equity and unexcluded exposure. If a native
    /// [L, H] interval is demonstrated, applies the worst-case reanchor; otherwise the provisional + sticky-suspension path.
    /// </summary>
    public const string PreFlowPeakCoverageMissingPrefix = "PRE_FLOW_PEAK_HISTORICAL_COVERAGE_MISSING";

    /// <summary>
    /// V4 (b)+(c): same as the two-argument overload, but when a pre-flow peak coverage requirement applies (coverage != null):
    /// not covered => suspension kept (b); covered => historical pre-flow peak injected before the R2 window gate (c).
    /// coverage == null means "no requirement" (live-observed flows): unchanged behavior.
    /// </summary>
    public CashFlowAdjustedPeakSnapshot ApplyCashFlowWithUnknownPreEquityResolved(BrokerCashFlowTransaction transaction, PreCashFlowEquityInterval? interval, PreFlowPeakCoverage? coverage)
    {
        if (coverage is not null && interval is { IsDemonstrated: true } && transaction is not null && !transaction.PreCashFlowEquityEur.HasValue)
        {
            if (!coverage.IsCovered || coverage.PeakNavPerUnit <= 0m)
            {
                // If the R2 gate refuses anyway (no window envelope, or window DD >= limit with the peak already known),
                // keep that refusal reason (identical to live); (b) only replaces a lift that coverage could not justify.
                var ddKnown = interval.IsWindowDemonstrated ? WindowWorstCaseDrawdownFraction(transaction, interval) : null;
                if (!interval.IsWindowDemonstrated || !ddKnown.HasValue || ddKnown.Value >= HardDrawdownLimitFraction)
                    return ApplyCashFlowWithUnknownPreEquityResolved(transaction, interval);
                return ApplyCashFlowWithUnknownPreEquity(transaction,
                    CashFlowExposureWitness.UnknownPreEquityReason(transaction.TransactionId) + ":" + PreFlowPeakCoverageMissingPrefix + ":" + (coverage.Reason ?? "UNKNOWN"));
            }
            if (_isValid && !EquityAuthorityUnknown)
                ObserveHistoricalPeakNavPerUnit(coverage.PeakNavPerUnit);
        }
        return ApplyCashFlowWithUnknownPreEquityResolved(transaction!, interval);
    }

    public CashFlowAdjustedPeakSnapshot ApplyCashFlowWithUnknownPreEquityResolved(BrokerCashFlowTransaction transaction, PreCashFlowEquityInterval? interval)
    {
        if (interval is { IsDemonstrated: true } && transaction is not null && !transaction.PreCashFlowEquityEur.HasValue)
        {
            // Late-evidence remedy R2 (2026-12-24): lift only if the worst-case DD over the whole window [t_flow, t_e] stays
            // strictly below the OWNER limit, using the native equity envelope. Missing envelope => suspension kept.
            // Live (R1 retry) and restart call this same pure rule on the same ledger rows => identical decision.
            if (!interval.IsWindowDemonstrated)
                return ApplyCashFlowWithUnknownPreEquity(transaction,
                    CashFlowExposureWitness.UnknownPreEquityReason(transaction.TransactionId) + ":" + WindowRefusedPrefix + ":" + interval.WindowRefusalSummary);
            var windowDd = WindowWorstCaseDrawdownFraction(transaction, interval);
            if (!windowDd.HasValue || windowDd.Value >= HardDrawdownLimitFraction)
                return ApplyCashFlowWithUnknownPreEquity(transaction,
                    CashFlowExposureWitness.UnknownPreEquityReason(transaction.TransactionId) + ":" + WindowDdAtLimitPrefix + ":" +
                    (windowDd?.ToString("0.######", CultureInfo.InvariantCulture) ?? "UNCOMPUTABLE"));
            return ApplyCashFlowWithDemonstratedPreEquityInterval(transaction, interval);
        }
        var reason = CashFlowExposureWitness.UnknownPreEquityReason(transaction?.TransactionId ?? -1L) +
                     (interval is null || interval.Refusals.Count == 0 ? "" : ":" + PreCashFlowEquityIntervalBuilder.RefusalPrefix + ":" + interval.RefusalSummary);
        return ApplyCashFlowWithUnknownPreEquity(transaction!, reason);
    }

    public const string WindowRefusedPrefix = "PRE_FLOW_WINDOW_REFUSED";
    public const string WindowDdAtLimitPrefix = "WINDOW_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT";

    /// <summary>
    /// R2: worst-case DD over [t_flow, t_e] under the worst-case reanchor. U* = maximum possible units (deposit issued at L,
    /// withdrawal redeemed at H); peak bound P_win = max(current peak/unit, H/U0, E_hi_max/U*); DD_win = 1 - (E_lo_min/U*)/P_win.
    /// Conservative: global min equity vs global max peak regardless of order. Null if not computable (=> suspension kept).
    /// </summary>
    public decimal? WindowWorstCaseDrawdownFraction(BrokerCashFlowTransaction transaction, PreCashFlowEquityInterval interval)
    {
        if (transaction is null || interval is null || !interval.IsWindowDemonstrated || Units <= 0m) return null;
        try
        {
            var l = interval.LowerEur; var h = interval.UpperEur; var amount = Math.Abs(transaction.SignedDeltaEur);
            if (l <= 0m || h < l) return null;
            var uStar = transaction.Kind == BrokerCashFlowKind.Deposit
                ? checked(Units * (l + amount) / l)
                : checked(Units * (h - amount) / h);
            if (uStar <= 0m) return null;
            var pWin = Math.Max(PeakNavPerUnit, checked(h / Units));
            pWin = Math.Max(pWin, checked(interval.WindowEquityUpperEur!.Value / uStar));
            if (pWin <= 0m) return null;
            var eLo = interval.WindowEquityLowerEur!.Value;
            if (eLo <= 0m) return 1m;
            var dd = 1m - checked(eLo / uStar) / pWin;
            return dd < 0m ? 0m : dd;
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException) { return null; }
    }

    /// <summary>
    /// Worst-case reanchor for a demonstrated pre-flow equity interval [L, H] (design: coordinator-gate1-reanchor.md):
    /// (1) peak candidate H/U0; (2) units issued at L (deposit) or redeemed at H (withdrawal) = maximum possible units;
    /// (3) equity at the flow instant evaluated with L. DD/floors are then >= those of every possible truth in [L, H].
    /// If that worst-case DD is already >= the OWNER limit, equity authority stays unknown (suspension, fail-closed floors).
    /// </summary>
    public CashFlowAdjustedPeakSnapshot ApplyCashFlowWithDemonstratedPreEquityInterval(BrokerCashFlowTransaction transaction, PreCashFlowEquityInterval interval)
    {
        if (!_isValid)
            throw new InvalidOperationException($"Engine is in fail-closed invalid state: {_failureReason}");
        if (transaction is null)
            return FailClosedAndThrow("CASH_FLOW_NULL", new ArgumentNullException(nameof(transaction)));
        if (interval is null || !interval.IsDemonstrated || interval.LowerEur <= 0m || interval.UpperEur < interval.LowerEur)
            return FailClosedAndThrow("PRE_FLOW_INTERVAL_INVALID", new ArgumentException("Pre-flow equity interval must be demonstrated with 0 < L <= H.", nameof(interval)));
        if (transaction.PreCashFlowEquityEur.HasValue)
            return ApplyCashFlow(transaction);
        decimal peakCandidate;
        try { peakCandidate = checked(interval.UpperEur / Units); }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException) { return FailClosedAndThrow("CASH_FLOW_NUMERIC_OVERFLOW", ex); }
        ObserveHistoricalPeakNavPerUnit(peakCandidate);
        var unitsPreEquity = transaction.Kind == BrokerCashFlowKind.Deposit ? interval.LowerEur : interval.UpperEur;
        ApplyCashFlow(transaction with { PreCashFlowEquityEur = unitsPreEquity });
        if (!_isValid) return Snapshot();
        try
        {
            var worstPost = checked(interval.LowerEur + transaction.SignedDeltaEur);
            if (worstPost <= 0m)
                return FailClosedAndThrow("NON_POSITIVE_WORST_CASE_POST_CASH_FLOW_EQUITY", new InvalidOperationException("L + signed amount must be positive."));
            CurrentEquityEur = worstPost;
            NavPerUnit = checked(worstPost / Units);
            IsEquityObservationStale = true;
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException) { return FailClosedAndThrow("CASH_FLOW_NUMERIC_OVERFLOW", ex); }
        if (ProvisionalDrawdownFraction >= HardDrawdownLimitFraction)
            MarkEquityAuthorityUnknown($"REANCHOR_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT:{transaction.TransactionId}");
        return Snapshot();
    }

    public CashFlowAdjustedPeakSnapshot ApplyCashFlow(BrokerCashFlowTransaction transaction, decimal floatingPnlEur = 0m)
    {
        if (!_isValid)
            throw new InvalidOperationException($"Engine is in fail-closed invalid state: {_failureReason}");
        if (transaction is null)
            return FailClosedAndThrow("CASH_FLOW_NULL", new ArgumentNullException(nameof(transaction)));
        if (Mode == OperationalCapitalMode.HistoricalQualification)
            return FailClosedAndThrow("HISTORICAL_QUALIFICATION_FORBIDS_CASH_FLOWS",
                new InvalidOperationException("HistoricalQualification mode strictly forbids deposits and withdrawals."));
        if (!Enum.IsDefined(transaction.Kind))
            return FailClosedAndThrow("CASH_FLOW_INVALID_KIND",
                new ArgumentOutOfRangeException(nameof(transaction), "Cash-flow kind must be Deposit or Withdrawal."));
        if (transaction.TransactionId < 0L)
            return FailClosedAndThrow("CASH_FLOW_NEGATIVE_ID",
                new ArgumentOutOfRangeException(nameof(transaction), "TransactionId cannot be negative."));
        if (transaction.TimestampUtcMs < 0L)
            return FailClosedAndThrow("CASH_FLOW_NEGATIVE_TIMESTAMP",
                new ArgumentOutOfRangeException(nameof(transaction), "TimestampUtcMs cannot be negative."));
        if (transaction.TimestampUtcMs < LastEventTimestampUtcMs)
            return FailClosedAndThrow("OUT_OF_ORDER_CASH_FLOW_TIMESTAMP",
                new ArgumentException($"Out-of-order cash-flow timestamp {transaction.TimestampUtcMs} < {LastEventTimestampUtcMs}."));
        if (!_seenCashFlowIds.Add(transaction.TransactionId))
            return FailClosedAndThrow("DUPLICATE_CASH_FLOW_ID",
                new ArgumentException($"Duplicate cash-flow TransactionId {transaction.TransactionId}."));
        if (transaction.AmountEur <= 0m)
            return FailClosedAndThrow("NON_POSITIVE_CASH_FLOW_AMOUNT",
                new ArgumentOutOfRangeException(nameof(transaction), "Cash-flow AmountEur must be strictly positive."));

        decimal preEquity;
        decimal signedDelta;
        decimal newRealizedBalance;
        decimal postEquity;
        decimal navBefore;
        decimal newUnits;

        try
        {
            preEquity = transaction.PreCashFlowEquityEur ?? checked(RealizedBalanceEur + floatingPnlEur);
            if (preEquity <= 0m)
                return FailClosedAndThrow("NON_POSITIVE_PRE_CASH_FLOW_EQUITY",
                    new InvalidOperationException("Pre-cash-flow equity must be strictly positive."));

            signedDelta = transaction.SignedDeltaEur;
            if (transaction.Kind == BrokerCashFlowKind.Withdrawal && transaction.AmountEur >= preEquity)
                return FailClosedAndThrow("WITHDRAWAL_EXCEEDS_OR_EXHAUSTS_EQUITY",
                    new InvalidOperationException(
                        $"Withdrawal {transaction.AmountEur.ToString(CultureInfo.InvariantCulture)} EUR exceeds or exhausts pre-withdrawal equity {preEquity.ToString(CultureInfo.InvariantCulture)} EUR."));

            newRealizedBalance = checked(RealizedBalanceEur + signedDelta);
            if (newRealizedBalance <= 0m)
                return FailClosedAndThrow("WITHDRAWAL_EXHAUSTS_REALIZED_BALANCE",
                    new InvalidOperationException("Cash flow results in non-positive realized balance."));

            if (transaction.BalanceAfterEur.HasValue)
            {
                var diff = Math.Abs(newRealizedBalance - transaction.BalanceAfterEur.Value);
                if (diff > BalanceContinuityToleranceEur)
                    return FailClosedAndThrow("BALANCE_CONTINUITY_BROKEN_CASH_FLOW",
                        new InvalidOperationException(
                            $"Broker BalanceAfterEur mismatch: expected {newRealizedBalance.ToString(CultureInfo.InvariantCulture)}, broker reported {transaction.BalanceAfterEur.Value.ToString(CultureInfo.InvariantCulture)}."));
            }

            postEquity = checked(preEquity + signedDelta);
            if (postEquity <= 0m)
                return FailClosedAndThrow("NON_POSITIVE_POST_CASH_FLOW_EQUITY",
                    new InvalidOperationException("Post-cash-flow equity must be strictly positive."));

            navBefore = checked(preEquity / Units);
            if (navBefore <= 0m)
                return FailClosedAndThrow("NON_POSITIVE_NAV_BEFORE_CASH_FLOW",
                    new InvalidOperationException("NAV per unit must remain strictly positive."));

            if (navBefore > PeakNavPerUnit)
                PeakNavPerUnit = navBefore;

            // Issue (deposit) or redeem (withdrawal) units at exact pre-cash-flow NAV so that
            // NavPerUnit = postEquity / newUnits == navBefore (strictly invariant to cash flows).
            newUnits = checked(postEquity / navBefore);
            if (newUnits <= 0m)
                return FailClosedAndThrow("NON_POSITIVE_POST_CASH_FLOW_UNITS",
                    new InvalidOperationException("Post-cash-flow NAV units must be strictly positive."));
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            return FailClosedAndThrow("CASH_FLOW_NUMERIC_OVERFLOW", ex);
        }

        RealizedBalanceEur = newRealizedBalance;
        CurrentEquityEur = postEquity;
        Units = newUnits;
        NavPerUnit = navBefore;
        if (transaction.Kind == BrokerCashFlowKind.Deposit)
            CumulativeDepositsEur += transaction.AmountEur;
        else
            CumulativeWithdrawalsEur += transaction.AmountEur;
        LastEventTimestampUtcMs = transaction.TimestampUtcMs;
        ProcessedCashFlowCount++;
        return Snapshot();
    }

    /// <summary>
    /// Applies a broker-verified closed trade settlement (realized net PnL).
    /// When other positions remain open simultaneously, callers MUST pass their mark-to-market
    /// remainingOpenFloatingPnlEur so CurrentEquityEur, NavPerUnit, PeakNavPerUnit, and DrawdownFraction
    /// reflect true total equity (realized balance + remaining open floating PnL) without fabricating
    /// artificial peaks or drawdowns (MAI-27 R1-B2).
    /// </summary>
    public CashFlowAdjustedPeakSnapshot ApplyRealizedDeal(
        BrokerRealizedDeal deal,
        decimal remainingOpenFloatingPnlEur = 0m) =>
        ApplyRealizedDealCore(deal, remainingOpenFloatingPnlEur, peakNeutral: false);

    /// <summary>
    /// Gate 1 (2026-12-24): settles a realized deal while other positions remain open and their floating PnL at the
    /// deal moment is unknown. Realized balance/continuity are updated exactly; NAV, CurrentEquityEur and PeakNavPerUnit
    /// are left untouched (peak-neutral) until the next ObserveEquity, so realized-only balance never fabricates a peak.
    /// </summary>
    public CashFlowAdjustedPeakSnapshot ApplyRealizedDealPeakNeutral(BrokerRealizedDeal deal) =>
        ApplyRealizedDealCore(deal, 0m, peakNeutral: true);

    private CashFlowAdjustedPeakSnapshot ApplyRealizedDealCore(
        BrokerRealizedDeal deal,
        decimal remainingOpenFloatingPnlEur,
        bool peakNeutral)
    {
        if (!_isValid)
            throw new InvalidOperationException($"Engine is in fail-closed invalid state: {_failureReason}");
        if (deal is null)
            return FailClosedAndThrow("DEAL_NULL", new ArgumentNullException(nameof(deal)));
        if (deal.DealId < 0L)
            return FailClosedAndThrow("DEAL_NEGATIVE_ID",
                new ArgumentOutOfRangeException(nameof(deal), "DealId cannot be negative."));
        if (string.IsNullOrWhiteSpace(deal.Symbol))
            return FailClosedAndThrow("DEAL_BLANK_SYMBOL",
                new ArgumentException("Deal symbol must be non-empty.", nameof(deal)));
        if (deal.TimestampUtcMs < 0L)
            return FailClosedAndThrow("DEAL_NEGATIVE_TIMESTAMP",
                new ArgumentOutOfRangeException(nameof(deal), "TimestampUtcMs cannot be negative."));
        if (deal.TimestampUtcMs < LastEventTimestampUtcMs)
            return FailClosedAndThrow("OUT_OF_ORDER_DEAL_TIMESTAMP",
                new ArgumentException($"Out-of-order deal timestamp {deal.TimestampUtcMs} < {LastEventTimestampUtcMs}."));
        if (!_seenDealIds.Add(deal.DealId))
            return FailClosedAndThrow("DUPLICATE_DEAL_ID",
                new ArgumentException($"Duplicate DealId {deal.DealId}."));

        decimal newRealizedBalance;
        decimal postEquity;
        decimal newNav;
        try
        {
            newRealizedBalance = checked(RealizedBalanceEur + deal.NetProfitEur);
            if (newRealizedBalance <= 0m)
                return FailClosedAndThrow("NON_POSITIVE_REALIZED_BALANCE",
                    new InvalidOperationException("Realized deal resulted in non-positive balance."));

            if (deal.BalanceAfterEur.HasValue)
            {
                var diff = Math.Abs(newRealizedBalance - deal.BalanceAfterEur.Value);
                if (diff > BalanceContinuityToleranceEur)
                    return FailClosedAndThrow("BALANCE_CONTINUITY_BROKEN_DEAL",
                        new InvalidOperationException(
                            $"Broker BalanceAfterEur mismatch: expected {newRealizedBalance.ToString(CultureInfo.InvariantCulture)}, broker reported {deal.BalanceAfterEur.Value.ToString(CultureInfo.InvariantCulture)}."));
            }

            if (peakNeutral)
            {
                postEquity = CurrentEquityEur;
                newNav = NavPerUnit;
            }
            else
            {
                postEquity = checked(newRealizedBalance + remainingOpenFloatingPnlEur);
                if (postEquity <= 0m)
                    return FailClosedAndThrow("NON_POSITIVE_POST_DEAL_EQUITY",
                        new InvalidOperationException("Post-deal total equity (realized + remaining floating PnL) must be strictly positive."));

                newNav = checked(postEquity / Units);
            }
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            return FailClosedAndThrow("DEAL_NUMERIC_OVERFLOW", ex);
        }

        RealizedBalanceEur = newRealizedBalance;
        if (peakNeutral)
        {
            IsEquityObservationStale = true;
        }
        else
        {
            CurrentEquityEur = postEquity;
            NavPerUnit = newNav;
            if (NavPerUnit > PeakNavPerUnit)
                PeakNavPerUnit = NavPerUnit;
            if (ProcessedCashFlowCount == 0 && postEquity > _peakEquityNoCashFlow)
                _peakEquityNoCashFlow = postEquity;
        }
        CumulativeRealizedPnlEur += deal.NetProfitEur;
        LastEventTimestampUtcMs = deal.TimestampUtcMs;
        ProcessedDealCount++;
        return Snapshot();
    }

    /// <summary>
    /// Atomically settles a simultaneous batch of realized deals sharing the same
    /// (TimestampUtcMs, AfterSameTimestampCashFlows) phase directly on this live engine (MAI-29 R3-B1 / MC-26 R1-B1).
    /// Preserves existing intraday PeakNavPerUnit while validating each deal's metadata, DealId uniqueness,
    /// strictly positive running balance, and BalanceAfterEur continuity sequentially (fail-closed on any mismatch),
    /// then updates CurrentEquityEur, NavPerUnit, and PeakNavPerUnit once at the end of the batch.
    /// </summary>
    public CashFlowAdjustedPeakSnapshot ApplyRealizedDealBatch(
        IReadOnlyList<BrokerRealizedDeal> batch,
        decimal remainingOpenFloatingPnlEur = 0m) =>
        ValidateAndApplyRealizedDealBatch(batch, remainingOpenFloatingPnlEur, peakNeutral: false);

    /// <summary>Gate 1 (2026-12-24): peak-neutral variant of ApplyRealizedDealBatch (see ApplyRealizedDealPeakNeutral).</summary>
    public CashFlowAdjustedPeakSnapshot ApplyRealizedDealBatchPeakNeutral(IReadOnlyList<BrokerRealizedDeal> batch) =>
        ValidateAndApplyRealizedDealBatch(batch, 0m, peakNeutral: true);

    private CashFlowAdjustedPeakSnapshot ValidateAndApplyRealizedDealBatch(
        IReadOnlyList<BrokerRealizedDeal> batch,
        decimal remainingOpenFloatingPnlEur,
        bool peakNeutral)
    {
        if (!_isValid)
            throw new InvalidOperationException($"Engine is in fail-closed invalid state: {_failureReason}");
        if (batch is null)
            return FailClosedAndThrow("DEAL_BATCH_NULL", new ArgumentNullException(nameof(batch)));
        if (batch.Count == 0)
            return Snapshot();

        var first = batch[0];
        if (first is null)
            return FailClosedAndThrow("DEAL_NULL", new ArgumentNullException(nameof(batch)));
        for (var i = 1; i < batch.Count; i++)
        {
            var d = batch[i];
            if (d is null)
                return FailClosedAndThrow("DEAL_NULL", new ArgumentNullException(nameof(batch)));
            if (d.TimestampUtcMs != first.TimestampUtcMs ||
                d.AfterSameTimestampCashFlows != first.AfterSameTimestampCashFlows)
            {
                return FailClosedAndThrow(
                    "DEAL_BATCH_PHASE_MISMATCH",
                    new ArgumentException(
                        $"All deals in an atomic batch must share (TimestampUtcMs, AfterSameTimestampCashFlows). Expected ({first.TimestampUtcMs}, {first.AfterSameTimestampCashFlows}), got ({d.TimestampUtcMs}, {d.AfterSameTimestampCashFlows}) at index {i}.",
                        nameof(batch)));
            }
        }

        return ApplyRealizedDealBatch(batch, 0, batch.Count, remainingOpenFloatingPnlEur, peakNeutral);
    }

    private CashFlowAdjustedPeakSnapshot ApplyRealizedDealBatch(
        IReadOnlyList<BrokerRealizedDeal> deals,
        int startIndex,
        int count,
        decimal remainingOpenFloatingPnlEur = 0m,
        bool peakNeutral = false)
    {
        if (!_isValid)
            throw new InvalidOperationException($"Engine is in fail-closed invalid state: {_failureReason}");
        if (count <= 0)
            return Snapshot();

        var batchTimestampUtcMs = deals[startIndex].TimestampUtcMs;
        var runningRealizedBalance = RealizedBalanceEur;
        var batchNetProfit = 0m;

        for (var i = 0; i < count; i++)
        {
            var deal = deals[startIndex + i];
            if (deal is null)
                return FailClosedAndThrow("DEAL_NULL", new ArgumentNullException(nameof(deals)));
            if (deal.DealId < 0L)
                return FailClosedAndThrow("DEAL_NEGATIVE_ID",
                    new ArgumentOutOfRangeException(nameof(deals), "DealId cannot be negative."));
            if (string.IsNullOrWhiteSpace(deal.Symbol))
                return FailClosedAndThrow("DEAL_BLANK_SYMBOL",
                    new ArgumentException("Deal symbol must be non-empty.", nameof(deals)));
            if (deal.TimestampUtcMs < 0L)
                return FailClosedAndThrow("DEAL_NEGATIVE_TIMESTAMP",
                    new ArgumentOutOfRangeException(nameof(deals), "TimestampUtcMs cannot be negative."));
            if (deal.TimestampUtcMs < LastEventTimestampUtcMs)
                return FailClosedAndThrow("OUT_OF_ORDER_DEAL_TIMESTAMP",
                    new ArgumentException($"Out-of-order deal timestamp {deal.TimestampUtcMs} < {LastEventTimestampUtcMs}."));
            if (!_seenDealIds.Add(deal.DealId))
                return FailClosedAndThrow("DUPLICATE_DEAL_ID",
                    new ArgumentException($"Duplicate DealId {deal.DealId}."));

            try
            {
                runningRealizedBalance = checked(runningRealizedBalance + deal.NetProfitEur);
                batchNetProfit = checked(batchNetProfit + deal.NetProfitEur);
                if (runningRealizedBalance <= 0m)
                    return FailClosedAndThrow("NON_POSITIVE_REALIZED_BALANCE",
                        new InvalidOperationException("Realized deal resulted in non-positive balance."));

                if (deal.BalanceAfterEur.HasValue)
                {
                    var diff = Math.Abs(runningRealizedBalance - deal.BalanceAfterEur.Value);
                    if (diff > BalanceContinuityToleranceEur)
                        return FailClosedAndThrow("BALANCE_CONTINUITY_BROKEN_DEAL",
                            new InvalidOperationException(
                                $"Broker BalanceAfterEur mismatch: expected {runningRealizedBalance.ToString(CultureInfo.InvariantCulture)}, broker reported {deal.BalanceAfterEur.Value.ToString(CultureInfo.InvariantCulture)}."));
                }
            }
            catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
            {
                return FailClosedAndThrow("DEAL_NUMERIC_OVERFLOW", ex);
            }
        }

        decimal postEquity;
        decimal newNav;
        decimal newCumulativeRealizedPnl;
        try
        {
            if (peakNeutral)
            {
                postEquity = CurrentEquityEur;
                newNav = NavPerUnit;
            }
            else
            {
                postEquity = checked(runningRealizedBalance + remainingOpenFloatingPnlEur);
                if (postEquity <= 0m)
                    return FailClosedAndThrow("NON_POSITIVE_POST_DEAL_EQUITY",
                        new InvalidOperationException("Post-deal total equity (realized + remaining floating PnL) must be strictly positive."));

                newNav = checked(postEquity / Units);
            }
            newCumulativeRealizedPnl = checked(CumulativeRealizedPnlEur + batchNetProfit);
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            return FailClosedAndThrow("DEAL_NUMERIC_OVERFLOW", ex);
        }

        RealizedBalanceEur = runningRealizedBalance;
        if (peakNeutral)
        {
            IsEquityObservationStale = true;
        }
        else
        {
            CurrentEquityEur = postEquity;
            NavPerUnit = newNav;
            if (NavPerUnit > PeakNavPerUnit)
                PeakNavPerUnit = NavPerUnit;
            if (ProcessedCashFlowCount == 0 && postEquity > _peakEquityNoCashFlow)
                _peakEquityNoCashFlow = postEquity;
        }
        CumulativeRealizedPnlEur = newCumulativeRealizedPnl;
        LastEventTimestampUtcMs = batchTimestampUtcMs;
        ProcessedDealCount += count;
        return Snapshot();
    }

    /// <summary>
    /// Causal mark-to-market equity observation. Updates NavPerUnit and monotonically updates PeakNavPerUnit.
    /// Never throws on non-positive equity (marks engine fail-closed and returns decimal.MaxValue floor for FloorGuard).
    /// </summary>
    public decimal ObserveEquity(decimal currentEquityEur)
    {
        if (!_isValid) return decimal.MaxValue;
        if (currentEquityEur <= 0m)
        {
            _isValid = false;
            _failureReason = "NON_POSITIVE_OBSERVED_EQUITY";
            CurrentEquityEur = currentEquityEur;
            NavPerUnit = 0m;
            return decimal.MaxValue;
        }

        try
        {
            var nav = checked(currentEquityEur / Units);
            CurrentEquityEur = currentEquityEur;
            NavPerUnit = nav;
            IsEquityObservationStale = false;
            if (nav > PeakNavPerUnit)
                PeakNavPerUnit = nav;
            if (ProcessedCashFlowCount == 0 && currentEquityEur > _peakEquityNoCashFlow)
                _peakEquityNoCashFlow = currentEquityEur;
            return FloorEur;
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            _isValid = false;
            _failureReason = "OBSERVE_EQUITY_NUMERIC_OVERFLOW";
            return decimal.MaxValue;
        }
    }

    /// <summary>
    /// Monotonically incorporates a reconstructed historical floating peak NAV/unit (MFE upper bound
    /// and/or broker Transaction.MaxEquity floor). Never lowers PeakNavPerUnit; fails closed on invalid input.
    /// </summary>
    public decimal ObserveHistoricalPeakNavPerUnit(decimal historicalPeakNavPerUnit)
    {
        if (!_isValid) return decimal.MaxValue;
        if (historicalPeakNavPerUnit <= 0m)
        {
            _isValid = false;
            _failureReason = "NON_POSITIVE_HISTORICAL_PEAK_NAV";
            return decimal.MaxValue;
        }

        try
        {
            if (historicalPeakNavPerUnit > PeakNavPerUnit)
                PeakNavPerUnit = historicalPeakNavPerUnit;
            if (ProcessedCashFlowCount == 0)
            {
                var impliedPeakEquity = checked(historicalPeakNavPerUnit * Units);
                if (impliedPeakEquity > _peakEquityNoCashFlow)
                    _peakEquityNoCashFlow = impliedPeakEquity;
            }
            return FloorEur;
        }
        catch (OverflowException)
        {
            _isValid = false;
            _failureReason = "OBSERVE_HISTORICAL_PEAK_NUMERIC_OVERFLOW";
            return decimal.MaxValue;
        }
    }

    public CashFlowAdjustedPeakSnapshot Snapshot() => new(
        Mode: Mode,
        IsValid: _isValid,
        FailureReason: _failureReason,
        InitialCapitalEur: InitialCapitalEur,
        CurrentEquityEur: CurrentEquityEur,
        RealizedBalanceEur: RealizedBalanceEur,
        Units: Units,
        NavPerUnit: NavPerUnit,
        PeakNavPerUnit: PeakNavPerUnit,
        EffectivePeakEquityEur: EffectivePeakEquityEur,
        DrawdownFraction: DrawdownFraction,
        FloorEur: FloorEur,
        HardLimitFloorEur: HardLimitFloorEur,
        RemainingRiskBudgetEur: RemainingRiskBudgetEur,
        CumulativeDepositsEur: CumulativeDepositsEur,
        CumulativeWithdrawalsEur: CumulativeWithdrawalsEur,
        CumulativeNetCashFlowEur: CumulativeNetCashFlowEur,
        CumulativeRealizedPnlEur: CumulativeRealizedPnlEur,
        LastEventTimestampUtcMs: LastEventTimestampUtcMs,
        ProcessedCashFlowCount: ProcessedCashFlowCount,
        ProcessedDealCount: ProcessedDealCount,
        Provenance: Provenance,
        EquityAuthorityUnknown: EquityAuthorityUnknown,
        ProvisionalDrawdownFraction: _isValid ? ProvisionalDrawdownFraction : 1m);

    /// <summary>
    /// Stateless stop/restart reconstruction from ordered broker cash-flow transactions,
    /// ordered realized deals, and current equity. Throws on any invalid/out-of-order input.
    /// Canonical tie-breaking rule (identical to CleanSlateCoreSession.StepTimestamp): at equal
    /// TimestampUtcMs, normal realized deals (AfterSameTimestampCashFlows == false) settle strictly
    /// BEFORE cash-flow transactions, while post-cash-flow FloorGuard liquidations
    /// (AfterSameTimestampCashFlows == true) settle strictly AFTER same-timestamp cash flows (MAI-28 R2-B1).
    /// Recovers the exact realized/cash-flow equity trajectory and current equity; vanished intrabar
    /// floating peaks prior to restart that were never realized or recorded in broker transaction
    /// history are inherently non-recoverable without broker intrabar tick history (MAI-27 R1-m1).
    /// </summary>
    public static CashFlowAdjustedPeakEngine Reconstruct(
        OperationalCapitalMode mode,
        decimal initialBalanceEur,
        IReadOnlyList<BrokerCashFlowTransaction>? cashFlows,
        IReadOnlyList<BrokerRealizedDeal>? realizedDeals,
        decimal currentEquityEur,
        string provenance,
        long initialTimestampUtcMs = 0L,
        Func<BrokerRealizedDeal, bool>? isPeakNeutralDeal = null,
        Func<BrokerCashFlowTransaction, bool>? isPreEquityExposureUnknown = null,
        Func<BrokerCashFlowTransaction, PreCashFlowEquityInterval?>? resolvePreEquityInterval = null,
        IReadOnlyList<ObservedEquityAnchor>? observedEquityAnchors = null,
        Func<BrokerCashFlowTransaction, PreFlowPeakCoverage?>? resolvePreFlowPeakCoverage = null)
    {
        if (currentEquityEur <= 0m)
            throw new ArgumentOutOfRangeException(nameof(currentEquityEur), "Current equity must be strictly positive.");

        var engine = new CashFlowAdjustedPeakEngine(mode, initialBalanceEur, provenance, initialTimestampUtcMs);

        var cfList = cashFlows ?? Array.Empty<BrokerCashFlowTransaction>();
        var dealList = realizedDeals ?? Array.Empty<BrokerRealizedDeal>();

        // Enforce strict chronological ordering within each input stream (fail-closed on out-of-order history).
        long prevCfTs = long.MinValue;
        HashSet<long>? cfTimestamps = cfList.Count > 0 ? new HashSet<long>() : null;
        for (var i = 0; i < cfList.Count; i++)
        {
            var cf = cfList[i] ?? throw new ArgumentException($"Null cash flow at index {i}.", nameof(cashFlows));
            if (cf.TimestampUtcMs < prevCfTs)
                throw new ArgumentException($"Out-of-order cash-flow stream at index {i}: {cf.TimestampUtcMs} < {prevCfTs}.", nameof(cashFlows));
            prevCfTs = cf.TimestampUtcMs;
            cfTimestamps!.Add(cf.TimestampUtcMs);
        }

        long prevDealTs = long.MinValue;
        bool prevDealAfterCf = false;
        for (var i = 0; i < dealList.Count; i++)
        {
            var d = dealList[i] ?? throw new ArgumentException($"Null realized deal at index {i}.", nameof(realizedDeals));
            if (d.TimestampUtcMs < prevDealTs)
                throw new ArgumentException($"Out-of-order realized deal stream at index {i}: {d.TimestampUtcMs} < {prevDealTs}.", nameof(realizedDeals));
            if (d.TimestampUtcMs == prevDealTs && prevDealAfterCf && !d.AfterSameTimestampCashFlows)
                throw new ArgumentException(
                    $"Out-of-order realized deal phase at index {i}: AfterSameTimestampCashFlows false after true at timestamp {d.TimestampUtcMs}.",
                    nameof(realizedDeals));
            if (d.AfterSameTimestampCashFlows && (cfTimestamps is null || !cfTimestamps.Contains(d.TimestampUtcMs)))
                throw new ArgumentException(
                    $"Orphan post-cash-flow realized deal at index {i}: AfterSameTimestampCashFlows is true at timestamp {d.TimestampUtcMs}, which has no matching cash-flow transaction.",
                    nameof(realizedDeals));
            prevDealTs = d.TimestampUtcMs;
            prevDealAfterCf = d.AfterSameTimestampCashFlows;
        }

        // Deterministic merge of the two ordered streams: at equal timestamp, normal realized deals
        // (AfterSameTimestampCashFlows == false) settle strictly before cash flows, while post-cash-flow
        // FloorGuard liquidations (AfterSameTimestampCashFlows == true) settle strictly after (MAI-28 R2-B1).
        // MAI-29 R3-B1: Consecutive deals sharing (TimestampUtcMs, AfterSameTimestampCashFlows) form a
        // simultaneous settlement batch and are settled atomically so intermediate realized-only balances
        // never fabricate phantom HWM peaks or inflate drawdown on multi-position liquidations.
        // IA3-M1 (2026-12-24): live-observed broker equity anchors, applied in causal order. An anchor captured at t
        // already includes every ledger event with timestamp <= t, so it is applied just before the first event with
        // timestamp > t. Applied only while the re-derived equity authority is known (suspension floors are fail-closed
        // and never read the peak); monotone (never lowers PeakNavPerUnit). Restart passes none => unchanged behavior.
        var anchors = SortAnchors(observedEquityAnchors);
        int anchorIdx = 0;
        int cfIdx = 0;
        int dealIdx = 0;
        while (cfIdx < cfList.Count || dealIdx < dealList.Count)
        {
            var nextEventTs = Math.Min(
                cfIdx < cfList.Count ? cfList[cfIdx].TimestampUtcMs : long.MaxValue,
                dealIdx < dealList.Count ? dealList[dealIdx].TimestampUtcMs : long.MaxValue);
            while (anchorIdx < anchors.Count && anchors[anchorIdx].TimestampUtcMs < nextEventTs)
                engine.ApplyObservedEquityAnchor(anchors[anchorIdx++]);

            bool takeDeal;
            if (dealIdx >= dealList.Count)
                takeDeal = false;
            else if (cfIdx >= cfList.Count)
                takeDeal = true;
            else
            {
                var d = dealList[dealIdx];
                var cf = cfList[cfIdx];
                if (d.TimestampUtcMs < cf.TimestampUtcMs)
                    takeDeal = true;
                else if (d.TimestampUtcMs > cf.TimestampUtcMs)
                    takeDeal = false;
                else
                    takeDeal = !d.AfterSameTimestampCashFlows;
            }

            if (takeDeal)
            {
                var batchTs = dealList[dealIdx].TimestampUtcMs;
                var batchAfterCf = dealList[dealIdx].AfterSameTimestampCashFlows;
                var batchEnd = dealIdx + 1;
                while (batchEnd < dealList.Count &&
                       dealList[batchEnd].TimestampUtcMs == batchTs &&
                       dealList[batchEnd].AfterSameTimestampCashFlows == batchAfterCf)
                {
                    batchEnd++;
                }

                // Gate 1: realized deals settled while other exposure is demonstrably open are peak-neutral.
                var neutral = isPeakNeutralDeal is not null && isPeakNeutralDeal(dealList[dealIdx]);
                if (batchEnd - dealIdx == 1)
                    engine.ApplyRealizedDealCore(dealList[dealIdx], 0m, neutral);
                else
                    engine.ApplyRealizedDealBatch(dealList, dealIdx, batchEnd - dealIdx, 0m, neutral);

                dealIdx = batchEnd;
            }
            else
            {
                // Gate 1: floating 0 only when absence of exposure at the cash-flow moment is demonstrated.
                var cfNext = cfList[cfIdx++];
                if (cfNext.PreCashFlowEquityEur is null && isPreEquityExposureUnknown is not null && isPreEquityExposureUnknown(cfNext))
                {
                    var interval = resolvePreEquityInterval?.Invoke(cfNext);
                    // V4 (b)+(c): coverage is consulted only when a lift is otherwise possible (demonstrated interval).
                    var coverage = interval is { IsDemonstrated: true } && resolvePreFlowPeakCoverage is not null
                        ? resolvePreFlowPeakCoverage(cfNext)
                        : null;
                    engine.ApplyCashFlowWithUnknownPreEquityResolved(cfNext, interval, coverage);
                }
                else
                    engine.ApplyCashFlow(cfNext);
            }
        }

        while (anchorIdx < anchors.Count)
            engine.ApplyObservedEquityAnchor(anchors[anchorIdx++]);

        engine.ObserveEquity(currentEquityEur);
        if (!engine.IsValid)
            throw new InvalidOperationException($"Reconstruction failed closed: {engine.FailureReason}");
        return engine;
    }

    private static List<ObservedEquityAnchor> SortAnchors(IReadOnlyList<ObservedEquityAnchor>? anchors)
    {
        var list = new List<ObservedEquityAnchor>(anchors?.Count ?? 0);
        if (anchors is null) return list;
        for (var i = 0; i < anchors.Count; i++)
        {
            var a = anchors[i] ?? throw new ArgumentException($"Null observed equity anchor at index {i}.", nameof(anchors));
            if (a.EquityEur <= 0m)
                throw new ArgumentException($"Non-positive observed equity anchor at index {i}.", nameof(anchors));
            list.Add(a);
        }
        list.Sort(static (x, y) => x.TimestampUtcMs.CompareTo(y.TimestampUtcMs));
        return list;
    }

    /// <summary>
    /// IA3-M1: incorporates a live-observed broker equity at the re-derived units of its own timestamp (peak only,
    /// monotone). Skipped while equity authority is unknown: suspension already forces DD = 1 and fail-closed floors.
    /// </summary>
    private void ApplyObservedEquityAnchor(ObservedEquityAnchor anchor)
    {
        if (!_isValid || EquityAuthorityUnknown || Units <= 0m) return;
        decimal nav;
        try { nav = checked(anchor.EquityEur / Units); }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException) { FailClosedAndThrow("OBSERVED_EQUITY_ANCHOR_NUMERIC_OVERFLOW", ex); return; }
        ObserveHistoricalPeakNavPerUnit(nav);
    }

    /// <summary>
    /// Non-throwing fail-closed reconstruction wrapper returning an explicit invalid snapshot on any error.
    /// </summary>
    public static CashFlowAdjustedPeakSnapshot TryReconstructSnapshot(
        OperationalCapitalMode mode,
        decimal initialBalanceEur,
        IReadOnlyList<BrokerCashFlowTransaction>? cashFlows,
        IReadOnlyList<BrokerRealizedDeal>? realizedDeals,
        decimal currentEquityEur,
        string provenance,
        long initialTimestampUtcMs = 0L,
        Func<BrokerRealizedDeal, bool>? isPeakNeutralDeal = null,
        Func<BrokerCashFlowTransaction, bool>? isPreEquityExposureUnknown = null,
        Func<BrokerCashFlowTransaction, PreCashFlowEquityInterval?>? resolvePreEquityInterval = null,
        IReadOnlyList<ObservedEquityAnchor>? observedEquityAnchors = null,
        Func<BrokerCashFlowTransaction, PreFlowPeakCoverage?>? resolvePreFlowPeakCoverage = null)
    {
        try
        {
            var engine = Reconstruct(mode, initialBalanceEur, cashFlows, realizedDeals, currentEquityEur, provenance, initialTimestampUtcMs, isPeakNeutralDeal, isPreEquityExposureUnknown, resolvePreEquityInterval, observedEquityAnchors, resolvePreFlowPeakCoverage);
            return engine.Snapshot();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            var failed = new CashFlowAdjustedPeakEngine(mode, initialBalanceEur, provenance, ex.Message);
            return failed.Snapshot();
        }
    }

    private CashFlowAdjustedPeakSnapshot FailClosedAndThrow(string reason, Exception ex)
    {
        _isValid = false;
        _failureReason = reason;
        throw ex;
    }
}

/// <summary>
/// Dual-Mode risk allocator wrapping CashFlowAdjustedPeakEngine and delegating all WCL,
/// reserve, ObservedMarketPrice, Granularity Law, and FloorGuard math directly to the
/// audited NativeContinuousRiskAllocator without modifying its canonical Wave 2 surface (MAI-11 R6A02).
/// </summary>
public sealed class DualModeContinuousRiskAllocator
{
    private readonly CashFlowAdjustedPeakEngine _peakEngine;

    public DualModeContinuousRiskAllocator(CashFlowAdjustedPeakEngine peakEngine, ContinuousRiskConfig? config = null)
    {
        ArgumentNullException.ThrowIfNull(peakEngine);
        _peakEngine = peakEngine;
        Config = config ?? ContinuousRiskConfig.Canonical;
        Config.Validate();
    }

    public CashFlowAdjustedPeakEngine PeakEngine => _peakEngine;
    public ContinuousRiskConfig Config { get; }
    public OperationalCapitalMode OperatingMode => _peakEngine.Mode;
    public bool PeakKnown => _peakEngine.IsValid;
    public string PeakProvenance => _peakEngine.IsValid
        ? _peakEngine.Provenance
        : (_peakEngine.FailureReason ?? "PEAK_ENGINE_INVALID");
    public decimal PeakEquityEur => _peakEngine.EffectivePeakEquityEur;
    public decimal FloorEur => _peakEngine.FloorEur;

    public decimal ObserveEquity(decimal equityEur) => _peakEngine.ObserveEquity(equityEur);

    public const string RejectNoNetEdgeAfterMinCommissionAndSwap = "REJECT_NO_NET_EDGE_AFTER_MIN_COMMISSION_AND_SWAP";
    public const string RejectMinCommissionBreachesFloor = "REJECT_MIN_COMMISSION_BREACHES_FLOOR";
    public const string RejectMinCommissionBreachesReentryReserve = "REJECT_MIN_COMMISSION_BREACHES_REENTRY_RESERVE";

    public CleanSlateDecision Evaluate(
        decimal equityEur,
        decimal usedMarginEur,
        IReadOnlyList<CleanSlateExposure> book,
        CleanSlateCandidate c,
        CleanSlateBreakerState? breaker = null,
        decimal minimumCommissionEur = 0m,
        decimal estimatedSwapPerUnitEur = 0m)
    {
        if (minimumCommissionEur < 0m || estimatedSwapPerUnitEur < 0m)
        {
            return new CleanSlateDecision(
                false, NativeContinuousRiskAllocator.RejectNegativeCost, 0m,
                equityEur, PeakEquityEur, FloorEur, 0m, 0m, 0m, 0m, 0m, 0m, breaker?.Tripped == true);
        }

        // MAI-27 R1-m3: call ObserveEquity consistently with FloorGuard (including equityEur <= 0m -> fail-closed).
        _peakEngine.ObserveEquity(equityEur);

        var effectivePeak = _peakEngine.EffectivePeakEquityEur;
        // IG-M2 (2026-12-24): unknown equity authority -> unknown-peak FloorGuard (fail-closed), never provisional units.
        if (!_peakEngine.IsValid || effectivePeak <= 0m || _peakEngine.EquityAuthorityUnknown)
        {
            var closedAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Unknown(PeakProvenance), Config);
            return closedAlloc.Evaluate(equityEur, usedMarginEur, book, c, breaker);
        }

        // MAI-27 R1-M2: fail-closed on scale overflow instead of throwing an uncaught OverflowException.
        if (!TryComputeExactIntegerScale(effectivePeak, out var scale))
        {
            return new CleanSlateDecision(
                false, NativeContinuousRiskAllocator.RejectDegradedBook, 0m,
                equityEur, effectivePeak, _peakEngine.FloorEur, 0m, 0m, 0m, 0m, 0m, 0m, breaker?.Tripped == true);
        }

        CleanSlateDecision result;
        if (scale == 1m)
        {
            var directAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Known(effectivePeak, _peakEngine.Provenance), Config);
            result = directAlloc.Evaluate(equityEur, usedMarginEur, book, c, breaker);
        }
        else
        {
            if (!TryScaleBook(book, scale, out var scaledBook) || !TryScaleCandidate(c, scale, out var scaledCand))
            {
                return new CleanSlateDecision(
                    false, NativeContinuousRiskAllocator.RejectDegradedBook, 0m,
                    equityEur, effectivePeak, _peakEngine.FloorEur, 0m, 0m, 0m, 0m, 0m, 0m, breaker?.Tripped == true);
            }

            decimal scaledPeak, scaledEq, scaledMargin;
            try
            {
                scaledPeak = checked(effectivePeak * scale);
                scaledEq = checked(equityEur * scale);
                scaledMargin = checked(usedMarginEur * scale);
                if (minimumCommissionEur > 0m)
                    _ = checked(minimumCommissionEur * scale);
            }
            catch (OverflowException)
            {
                return new CleanSlateDecision(
                    false, NativeContinuousRiskAllocator.RejectDegradedBook, 0m,
                    equityEur, effectivePeak, _peakEngine.FloorEur, 0m, 0m, 0m, 0m, 0m, 0m, breaker?.Tripped == true);
            }

            var scaledAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Known(scaledPeak, _peakEngine.Provenance), Config);
            var d = scaledAlloc.Evaluate(scaledEq, scaledMargin, scaledBook, scaledCand, breaker);

            result = new CleanSlateDecision(
                Admitted: d.Admitted,
                Reason: d.Reason,
                VolumeUnits: d.VolumeUnits,
                EquityEur: equityEur,
                PeakEquityEur: effectivePeak,
                FloorEur: _peakEngine.FloorEur,
                HeldPendingWorstCaseEur: d.HeldPendingWorstCaseEur / scale,
                WorstCaseNewEur: d.WorstCaseNewEur / scale,
                FrontierVolume: d.FrontierVolume,
                WclVolume: d.WclVolume,
                FactorVolume: d.FactorVolume,
                MarginVolume: d.MarginVolume,
                BreakerTripped: d.BreakerTripped)
            {
                // Val 1C: the re-entry reserve is an EUR quantity (scaled back like every EUR field); the exception flag is copied.
                ReentryReserveEur = d.ReentryReserveEur / scale,
                ReentryException = d.ReentryException,
            };
        }

        // MAI-27 R1-M3: enforce fixed per-ticket MinimumCommissionEur and estimated Swap cost so small accounts
        // (25-120 EUR) never admit negative-NET-edge trades or breach the 30% continuous DD floor via fixed fees.
        if (result.Admitted && c is not null && (minimumCommissionEur > 0m || estimatedSwapPerUnitEur > 0m))
        {
            try
            {
                var vol = result.VolumeUnits;
                var linearRoundTripCost = checked(vol * (c.EntryCostPerUnitEur + c.CloseCostPerUnitEur));
                // Wave 1A (E474): the SAME per-side minimum rule that Replay / revalidation / Wave2Eval realize
                // (previously one minimum for the whole round trip at admission vs one per side at realization).
                var effectiveCommission = TrackACostAccounting.EffectiveRoundTripCommissionEur(
                    checked(vol * c.EntryCostPerUnitEur), checked(vol * c.CloseCostPerUnitEur), minimumCommissionEur);
                var swapCost = checked(vol * estimatedSwapPerUnitEur);
                var totalEffectiveCost = checked(effectiveCommission + swapCost);
                var expectedGross = checked(vol * c.ExpectedGrossPerUnitEur);
                if (expectedGross <= totalEffectiveCost)
                {
                    return result with
                    {
                        Admitted = false,
                        Reason = RejectNoNetEdgeAfterMinCommissionAndSwap,
                        VolumeUnits = 0m,
                        WorstCaseNewEur = 0m,
                    };
                }

                var extraFixedCost = checked((effectiveCommission - linearRoundTripCost) + swapCost);
                if (extraFixedCost > 0m)
                {
                    var adjustedWclNew = checked(result.WorstCaseNewEur + extraFixedCost);
                    var worstCaseEquity = checked(equityEur - result.HeldPendingWorstCaseEur - adjustedWclNew);
                    if (worstCaseEquity < result.FloorEur)
                    {
                        return result with
                        {
                            Admitted = false,
                            Reason = RejectMinCommissionBreachesFloor,
                            VolumeUnits = 0m,
                            WorstCaseNewEur = 0m,
                        };
                    }
                    // Val 1C: the same constraint the Core allocator admitted against - F + R, except the empty-book re-entry (F).
                    if (!result.ReentryException && worstCaseEquity < checked(result.FloorEur + result.ReentryReserveEur))
                    {
                        return result with
                        {
                            Admitted = false,
                            Reason = RejectMinCommissionBreachesReentryReserve,
                            VolumeUnits = 0m,
                            WorstCaseNewEur = 0m,
                        };
                    }
                    result = result with { WorstCaseNewEur = adjustedWclNew };
                }
            }
            catch (OverflowException)
            {
                return result with
                {
                    Admitted = false,
                    Reason = NativeContinuousRiskAllocator.RejectDegradedBook,
                    VolumeUnits = 0m,
                    WorstCaseNewEur = 0m,
                };
            }
        }

        return result;
    }

    public IReadOnlyList<string> FloorGuard(decimal equityEur, IReadOnlyList<CleanSlateExposure>? book)
    {
        _peakEngine.ObserveEquity(equityEur);
        var effectivePeak = _peakEngine.EffectivePeakEquityEur;
        // IA2-M1 (2026-12-24): while equity authority is unknown the units are provisional (balance basis) and the peak in EUR
        // is NOT an equity claim, so FloorGuard must take the unknown-peak path (fail-closed: every exposure is returned as a
        // protective-close candidate), exactly like Evaluate / admission. Never calibrate a protection on provisional units.
        if (!_peakEngine.IsValid || _peakEngine.EquityAuthorityUnknown || effectivePeak <= 0m)
        {
            var closedAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Unknown(PeakProvenance), Config);
            return closedAlloc.FloorGuard(equityEur, book);
        }

        // MAI-27 R1-M2: fail-closed liquidating all open positions on scale overflow.
        if (!TryComputeExactIntegerScale(effectivePeak, out var scale))
        {
            var closedAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Unknown("SCALE_OVERFLOW_FAIL_CLOSED"), Config);
            return closedAlloc.FloorGuard(equityEur, book);
        }

        if (scale == 1m)
        {
            var directAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Known(effectivePeak, _peakEngine.Provenance), Config);
            return directAlloc.FloorGuard(equityEur, book);
        }

        if (book is null)
            return Array.Empty<string>();

        decimal scaledPeak, scaledEq;
        try
        {
            scaledPeak = checked(effectivePeak * scale);
            scaledEq = checked(equityEur * scale);
        }
        catch (OverflowException)
        {
            var closedAlloc = new NativeContinuousRiskAllocator(
                ReconstructedPeakState.Unknown("SCALE_OVERFLOW_FAIL_CLOSED"), Config);
            return closedAlloc.FloorGuard(equityEur, book);
        }

        var scaledBook = new CleanSlateExposure[book.Count];
        for (var i = 0; i < book.Count; i++)
        {
            var e = book[i];
            if (e is null) { scaledBook[i] = null!; continue; }
            try
            {
                scaledBook[i] = e with
                {
                    EurPerUnitPerPrice = checked(e.EurPerUnitPerPrice * scale),
                    CloseCostEur = checked(e.CloseCostEur * scale),
                    EntryCostEur = checked(e.EntryCostEur * scale),
                    MarginEur = checked(e.MarginEur * scale),
                };
            }
            catch (OverflowException)
            {
                // MAI-27 R1-B1: NEVER fall back to unscaled exposure (which would shrink WCL by factor scale and fail OPEN).
                // Fail CLOSED immediately: liquidate ALL open positions deterministically via unknown-peak FloorGuard.
                var closedAlloc = new NativeContinuousRiskAllocator(
                    ReconstructedPeakState.Unknown("EXPOSURE_SCALE_OVERFLOW_FAIL_CLOSED"), Config);
                return closedAlloc.FloorGuard(equityEur, book);
            }
        }

        var scaledAlloc = new NativeContinuousRiskAllocator(
            ReconstructedPeakState.Known(scaledPeak, _peakEngine.Provenance), Config);
        return scaledAlloc.FloorGuard(scaledEq, scaledBook);
    }

    private static bool TryComputeExactIntegerScale(decimal effectivePeakEur, out decimal scale)
    {
        scale = 1m;
        if (effectivePeakEur <= 0m) return false;
        if (effectivePeakEur >= NativeContinuousRiskAllocator.InitialCapitalEur) return true;
        try
        {
            scale = Math.Ceiling(checked(NativeContinuousRiskAllocator.InitialCapitalEur / effectivePeakEur));
            return scale >= 1m;
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            scale = 0m;
            return false;
        }
    }

    private static bool TryScaleBook(IReadOnlyList<CleanSlateExposure>? book, decimal scale, out IReadOnlyList<CleanSlateExposure> scaled)
    {
        if (book is null)
        {
            scaled = null!;
            return true;
        }
        var arr = new CleanSlateExposure[book.Count];
        for (var i = 0; i < book.Count; i++)
        {
            var e = book[i];
            if (e is null) { arr[i] = null!; continue; }
            try
            {
                arr[i] = e with
                {
                    EurPerUnitPerPrice = checked(e.EurPerUnitPerPrice * scale),
                    CloseCostEur = checked(e.CloseCostEur * scale),
                    EntryCostEur = checked(e.EntryCostEur * scale),
                    MarginEur = checked(e.MarginEur * scale),
                };
            }
            catch (OverflowException)
            {
                scaled = Array.Empty<CleanSlateExposure>();
                return false;
            }
        }
        scaled = arr;
        return true;
    }

    private static bool TryScaleCandidate(CleanSlateCandidate? c, decimal scale, out CleanSlateCandidate scaled)
    {
        if (c is null)
        {
            scaled = null!;
            return true;
        }
        try
        {
            scaled = c with
            {
                EurPerUnitPerPrice = checked(c.EurPerUnitPerPrice * scale),
                EntryCostPerUnitEur = checked(c.EntryCostPerUnitEur * scale),
                CloseCostPerUnitEur = checked(c.CloseCostPerUnitEur * scale),
                ExpectedGrossPerUnitEur = checked(c.ExpectedGrossPerUnitEur * scale),
                ExpectedCostPerUnitEur = checked(c.ExpectedCostPerUnitEur * scale),
                SigmaCyclePerUnitEur = checked(c.SigmaCyclePerUnitEur * scale),
                MarginPerUnitEur = checked(c.MarginPerUnitEur * scale),
            };
            return true;
        }
        catch (OverflowException)
        {
            scaled = null!;
            return false;
        }
    }
}
