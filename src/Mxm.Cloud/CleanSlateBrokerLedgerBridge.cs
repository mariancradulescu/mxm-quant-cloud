// MXM Phase 2: Pure Stateless Broker Ledger Bridge (Core -> Cloud).
// Converts cTrader-native broker surfaces (Account, Transactions, History, Positions, MarketData)
// into canonical Mxm.Core.CleanSlate inputs with ZERO LocalStorage, ZERO I/O, and strictly fail-closed validation.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

public sealed record CloudBrokerCashFlowRaw(
    long TransactionId,
    long TimestampUtcMs,
    string TransactionType,
    decimal SignedAmountEur,
    decimal? BalanceAfterEur = null,
    decimal? PreCashFlowEquityEur = null,
    decimal? MaxEquityEur = null,
    decimal? MinEquityEur = null);

public sealed record CloudBrokerDealRaw(
    long DealId,
    long TimestampUtcMs,
    string Symbol,
    decimal NetProfitEur,
    decimal? BalanceAfterEur = null,
    bool AfterSameTimestampCashFlows = false,
    long? EntryTimeUtcMs = null,
    decimal? EntryPrice = null,
    decimal? ClosingPrice = null,
    int? Direction = null,
    decimal? VolumeUnits = null,
    decimal? CommissionsEur = null,
    decimal? SwapEur = null,
    string? Label = null);

public sealed record CloudBrokerPendingOrderRaw(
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
    string OrderType = "Limit",
    string? Label = null);

public sealed record CloudBrokerOpenPositionRaw(
    string PositionId,
    string Symbol,
    string Factor,
    string Family,
    int Direction,
    decimal VolumeUnits,
    long EntryTimeUtcMs,
    decimal EntryPrice,
    decimal StopPrice,
    decimal AdverseSlippagePrice,
    decimal EurPerUnitPerPrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal EntryCostEur,
    decimal CloseCostEur,
    decimal MinimumCommissionEur,
    decimal SwapPerDayPerUnitEur,
    decimal MarginEur,
    decimal FloatingNetProfitEur,
    int BarsHeld = 0,
    string? Label = null,
    decimal? BrokerSwapEur = null,
    decimal? BrokerCommissionOneWayEur = null);

/// <summary>
/// DIRECTOR V4 decision (b)+(c), 2026-12-24: cash flows with unknown pre-flow equity and unexcluded exposure whose timestamp
/// is &lt;= RequiredForFlowsAtOrBeforeUtcMs (i.e. NOT observed by the current live session) require native historical
/// pre-flow peak coverage before the R2 gate may lift. Coverage == null => not covered => suspension kept.
/// </summary>
public sealed record PreFlowPeakCoverageRequirement(
    IReadOnlyDictionary<string, HistoricalSymbolCoverage>? Coverage,
    long RequiredForFlowsAtOrBeforeUtcMs);

public sealed record CloudBrokerLedgerSnapshot(
    string AccountBinding,
    string Currency,
    long CapturedAtUtcMs,
    decimal BalanceEur,
    decimal EquityEur,
    decimal MarginEur,
    decimal FreeMarginEur,
    IReadOnlyList<CloudBrokerCashFlowRaw> CashFlows,
    IReadOnlyList<CloudBrokerDealRaw> ClosedDeals,
    IReadOnlyList<CloudBrokerOpenPositionRaw> OpenPositions,
    IReadOnlyList<CloudBrokerPendingOrderRaw>? PendingOrders = null);

public sealed record CloudBarQuote(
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
    decimal MarginPerUnitEur,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal AdverseSlippagePrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    double CostBps,
    decimal? ObservedMarketPrice,
    decimal MinimumCommissionEur = 0m,
    decimal SwapPerDayPerUnitEur = 0m,
    decimal? Open = null,
    int RolloverUtcMinute = 1320,
    DayOfWeek TripleSwapWeekday = DayOfWeek.Wednesday,
    bool ChargeSwapAtWeekends = false,
    decimal PnlConversionFeeRate = 0m,
    string? QuoteAsset = null,
    bool MarketIsOpened = true,
    IReadOnlyList<DynamicLeverageTierSpec>? DynamicLeverageTiers = null,
    decimal? AccountPreciseLeverage = null,
    int? ValidHistoryBars = null,
    double M5ToH1RealizedVolRatio = double.NaN,
    CausalIntradayM5Snapshot? IntradayM5Snapshot = null,
    // Directional swap carried from the caller (Wave2Eval ObservedDailySwapEur, ExactFractional): SIGNED daily swap in EUR per
    // unit for Long (+1) / Short (-1); negative = cost, positive = credit. Null = not supplied (worst-case fallback).
    decimal? DirectionalSwapLongPerUnitEur = null,
    decimal? DirectionalSwapShortPerUnitEur = null,
    // IA-CP-i2 (2026-12-24): true ONLY when High/Low are the real observed range of the closed bar (Replay CleanSlateReplayBar
    // semantics, e.g. cBot MarketData.GetBars High/Low of the bar whose open time equals the step timestamp).
    // IA-1285-m4 (TEAM_DIRECTION_2026-12-24_2337): default FALSE (fail-closed). A quote whose High/Low are only the current Ask/Bid
    // (cBot live capture) or that does not declare the flag carries no intrabar range, so the adapter never derives an intrabar
    // floating peak from it (no invented spread peak). Producers of real OHLC must opt in explicitly.
    bool IntrabarRangeObserved = false);

public sealed record CloudLedgerReconstructionOutcome(
    bool IsValid,
    string? FailureReason,
    CashFlowAdjustedPeakEngine? Engine,
    CashFlowAdjustedPeakSnapshot Snapshot,
    decimal InferredInitialBalanceEur,
    long? InitialFundingTransactionId,
    IReadOnlyList<BrokerCashFlowTransaction> OrderedCashFlows,
    IReadOnlyList<BrokerRealizedDeal> OrderedDeals);

public static class CleanSlateBrokerLedgerBridge
{
    /// <summary>
    /// IA-1285-M1/MUT-M1 (TEAM_DIRECTION_2026-12-25_0031): the cBot range-bar builder (MxmCloud.BuildCleanSlateIntrabarRangeBars) for
    /// ONE symbol. Scans the CLOSED bars of a broker series (index count - 1 is the forming bar and is never read), newest first, and
    /// returns the base quote carrying the real High/Low of the closed bar whose open time equals closedBarOpenMs exactly, marked
    /// IntrabarRangeObserved = true (the only producer of that flag on the cBot path). Null when that exact closed bar is absent or
    /// its High/Low are not finite/positive/ordered (no invented range).
    /// </summary>
    public static CloudBarQuote? TryBuildClosedBarRangeQuote(CloudBarQuote baseQuote, long closedBarOpenMs, int seriesCount,
        Func<int, long> openTimeUtcMs, Func<int, double> high, Func<int, double> low)
    {
        if (baseQuote is null || seriesCount < 2) return null;
        for (var i = seriesCount - 2; i >= 0; i--) // closed bars only (index Count - 1 is forming)
        {
            var open = openTimeUtcMs(i);
            if (open < closedBarOpenMs) return null;
            if (open != closedBarOpenMs) continue;
            var hi = high(i);
            var lo = low(i);
            if (!double.IsFinite(hi) || !double.IsFinite(lo) || lo <= 0d || hi < lo) return null;
            return baseQuote with
            {
                TimestampUtcMs = closedBarOpenMs,
                High = (decimal)hi,
                Low = (decimal)lo,
                Open = null,
                IntrabarRangeObserved = true,
            };
        }
        return null;
    }

    public const string CanonicalCurrency = "EUR";
    public const string CloudProvenancePrefix = "CLOUD_STATELESS_BROKER_LEDGER";

    /// <summary>
    /// Strict explicit allowlist for canonical cTrader cash-flow transaction types (MC-26 R1-m1).
    /// Rejects bonuses, credits, dividends, transfers, and non-canonical prefixes such as "DepositBonus".
    /// </summary>
    public static bool TryClassifyTransactionType(
        string? transactionType,
        out BrokerCashFlowKind kind,
        out string? error)
    {
        kind = default;
        error = null;
        if (string.IsNullOrWhiteSpace(transactionType))
        {
            error = "CASHFLOW_BLANK_TYPE";
            return false;
        }

        var normalized = transactionType.Trim().ToUpperInvariant();
        switch (normalized)
        {
            case "DEPOSIT":
                kind = BrokerCashFlowKind.Deposit;
                return true;
            case "WITHDRAW":
            case "WITHDRAWAL":
                kind = BrokerCashFlowKind.Withdrawal;
                return true;
            default:
                error = $"CASHFLOW_UNSUPPORTED_TYPE:{normalized}";
                return false;
        }
    }

    /// <summary>
    /// Computes pre-cash-flow equity from cTrader's Transaction.Equity (post-transaction equity)
    /// without silently falling back to null when inferred pre-equity is non-positive (MC-26 R1-M1).
    /// Initial funding deposits yield ~0m (validated and extracted during reconstruction), whereas
    /// post-initial transactions with non-positive pre-equity fail closed.
    /// </summary>
    public static decimal? InferPreCashFlowEquityEur(
        string? transactionType,
        decimal signedAmountEur,
        double? postCashFlowEquity)
    {
        if (!postCashFlowEquity.HasValue)
            return null;
        if (!double.IsFinite(postCashFlowEquity.Value))
            return -1m;
        if (!TryClassifyTransactionType(transactionType, out var kind, out _))
            return null;

        try
        {
            var eqAfter = (decimal)postCashFlowEquity.Value;
            var mag = Math.Abs(signedAmountEur);
            var signedDelta = kind == BrokerCashFlowKind.Withdrawal ? -mag : mag;
            return checked(eqAfter - signedDelta);
        }
        catch (OverflowException)
        {
            return -1m;
        }
    }

    public static bool TryParseCashFlow(
        CloudBrokerCashFlowRaw raw,
        out BrokerCashFlowTransaction? parsed,
        out string? error)
    {
        parsed = null;
        error = null;
        if (raw is null)
        {
            error = "CASHFLOW_NULL";
            return false;
        }
        if (raw.TransactionId < 0L)
        {
            error = "CASHFLOW_NEGATIVE_ID";
            return false;
        }
        if (raw.TimestampUtcMs < 0L)
        {
            error = "CASHFLOW_NEGATIVE_TIMESTAMP";
            return false;
        }
        if (!TryClassifyTransactionType(raw.TransactionType, out var kind, out var typeErr))
        {
            error = typeErr;
            return false;
        }
        if (raw.SignedAmountEur == 0m)
        {
            error = "CASHFLOW_ZERO_AMOUNT";
            return false;
        }

        decimal magnitude;
        if (kind == BrokerCashFlowKind.Deposit)
        {
            if (raw.SignedAmountEur <= 0m)
            {
                error = "CASHFLOW_DEPOSIT_NON_POSITIVE";
                return false;
            }
            magnitude = raw.SignedAmountEur;
        }
        else
        {
            // cTrader Transaction.Amount may be reported as positive magnitude or signed negative.
            magnitude = raw.SignedAmountEur < 0m ? -raw.SignedAmountEur : raw.SignedAmountEur;
            if (magnitude <= 0m)
            {
                error = "CASHFLOW_WITHDRAWAL_NON_POSITIVE";
                return false;
            }
        }

        parsed = new BrokerCashFlowTransaction(
            TransactionId: raw.TransactionId,
            TimestampUtcMs: raw.TimestampUtcMs,
            Kind: kind,
            AmountEur: magnitude,
            BalanceAfterEur: raw.BalanceAfterEur,
            PreCashFlowEquityEur: raw.PreCashFlowEquityEur);
        return true;
    }

    public static bool TryParseDeal(
        CloudBrokerDealRaw raw,
        out BrokerRealizedDeal? parsed,
        out string? error)
    {
        parsed = null;
        error = null;
        if (raw is null)
        {
            error = "DEAL_NULL";
            return false;
        }
        if (raw.DealId < 0L)
        {
            error = "DEAL_NEGATIVE_ID";
            return false;
        }
        if (raw.TimestampUtcMs < 0L)
        {
            error = "DEAL_NEGATIVE_TIMESTAMP";
            return false;
        }
        if (string.IsNullOrWhiteSpace(raw.Symbol))
        {
            error = "DEAL_BLANK_SYMBOL";
            return false;
        }

        parsed = new BrokerRealizedDeal(
            DealId: raw.DealId,
            TimestampUtcMs: raw.TimestampUtcMs,
            Symbol: raw.Symbol.Trim(),
            NetProfitEur: raw.NetProfitEur,
            BalanceAfterEur: raw.BalanceAfterEur,
            AfterSameTimestampCashFlows: raw.AfterSameTimestampCashFlows);
        return true;
    }

    /// <summary>
    /// FloorGuard varianta A (DIRECTOR ask-w6svy7): reconstructie stateless a distantei initiale de stop din pozitia broker,
    /// |EntryPrice - StopLoss| (pentru ordinele Pending |TargetPrice - StopPrice|). Null daca lipseste sau nu e pozitiva:
    /// FloorGuard ramane atunci pe distanta curenta (comportamentul anterior, fail-closed).
    /// </summary>
    public static decimal? InitialStopDistanceFromBroker(decimal entryPrice, decimal stopPrice)
    {
        if (entryPrice <= 0m || stopPrice <= 0m) return null;
        var d = Math.Abs(entryPrice - stopPrice);
        return d > 0m ? d : null;
    }

    public static bool ValidateOpenPosition(CloudBrokerOpenPositionRaw? pos, out string? error)
    {
        error = null;
        if (pos is null || string.IsNullOrWhiteSpace(pos.PositionId) || string.IsNullOrWhiteSpace(pos.Symbol))
        {
            error = "OPEN_POSITION_INVALID";
            return false;
        }
        if (pos.Direction != 1 && pos.Direction != -1)
        {
            error = $"OPEN_POSITION_INVALID_DIRECTION:{pos.PositionId}";
            return false;
        }
        if (pos.VolumeUnits <= 0m || pos.EntryPrice <= 0m || pos.MarginEur < 0m)
        {
            error = $"OPEN_POSITION_NUMERIC_INVALID:{pos.PositionId}";
            return false;
        }
        if (pos.EntryCostEur < 0m || pos.CloseCostEur < 0m)
        {
            error = $"OPEN_POSITION_NEGATIVE_COST:{pos.PositionId}";
            return false;
        }
        if (pos.StopPrice <= 0m)
        {
            error = $"OPEN_POSITION_MISSING_OR_INVALID_STOPLOSS:{pos.PositionId}";
            return false;
        }
        if (pos.EurPerUnitPerPrice <= 0m)
        {
            error = $"OPEN_POSITION_INVALID_QUOTE_TO_EUR:{pos.PositionId}";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Deterministically infers AfterSameTimestampCashFlows for deals sharing a timestamp with
    /// cash-flow transactions by enforcing exact running BalanceAfterEur continuity (MC-26 R1-B3).
    /// Fails closed when no causal phase split matches BalanceAfterEur or when the split is ambiguous.
    /// When no event at an equal timestamp carries BalanceAfterEur, preserves caller-supplied phases.
    /// </summary>
    public static bool ResolveSameTimestampCausalOrder(
        decimal startingBalanceEur,
        IReadOnlyList<BrokerCashFlowTransaction> sortedCashFlows,
        IReadOnlyList<BrokerRealizedDeal> deals,
        out List<BrokerRealizedDeal> resolvedDeals,
        out string? error)
    {
        resolvedDeals = new List<BrokerRealizedDeal>(deals.Count);
        error = null;

        if (deals.Count == 0)
            return true;

        var dealsByTime = new List<BrokerRealizedDeal>(deals);
        dealsByTime.Sort(static (a, b) =>
        {
            var cmp = a.TimestampUtcMs.CompareTo(b.TimestampUtcMs);
            if (cmp != 0) return cmp;
            cmp = a.DealId.CompareTo(b.DealId);
            return cmp;
        });

        var runningBalance = startingBalanceEur;
        var cfIdx = 0;
        var dealIdx = 0;
        const decimal tol = CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur;

        try
        {
            while (cfIdx < sortedCashFlows.Count || dealIdx < dealsByTime.Count)
            {
                long nextTs;
                if (cfIdx >= sortedCashFlows.Count)
                    nextTs = dealsByTime[dealIdx].TimestampUtcMs;
                else if (dealIdx >= dealsByTime.Count)
                    nextTs = sortedCashFlows[cfIdx].TimestampUtcMs;
                else
                    nextTs = Math.Min(sortedCashFlows[cfIdx].TimestampUtcMs, dealsByTime[dealIdx].TimestampUtcMs);

                var cfStart = cfIdx;
                while (cfIdx < sortedCashFlows.Count && sortedCashFlows[cfIdx].TimestampUtcMs == nextTs)
                    cfIdx++;
                var cfCount = cfIdx - cfStart;

                var dealStart = dealIdx;
                while (dealIdx < dealsByTime.Count && dealsByTime[dealIdx].TimestampUtcMs == nextTs)
                    dealIdx++;
                var dealCount = dealIdx - dealStart;

                if (dealCount == 0)
                {
                    for (var c = cfStart; c < cfIdx; c++)
                        runningBalance = checked(runningBalance + sortedCashFlows[c].SignedDeltaEur);
                    continue;
                }

                if (cfCount == 0)
                {
                    var group = dealsByTime.GetRange(dealStart, dealCount);
                    group.Sort(static (a, b) =>
                    {
                        var cmp = a.AfterSameTimestampCashFlows.CompareTo(b.AfterSameTimestampCashFlows);
                        return cmp != 0 ? cmp : a.DealId.CompareTo(b.DealId);
                    });
                    for (var j = 0; j < group.Count; j++)
                    {
                        runningBalance = checked(runningBalance + group[j].NetProfitEur);
                        resolvedDeals.Add(group[j]);
                    }
                    continue;
                }

                // Both cash flows and deals occur at nextTs.
                bool anyBalanceAfter = false;
                for (var c = cfStart; c < cfIdx; c++)
                {
                    if (sortedCashFlows[c].BalanceAfterEur.HasValue)
                    {
                        anyBalanceAfter = true;
                        break;
                    }
                }
                if (!anyBalanceAfter)
                {
                    for (var d = dealStart; d < dealIdx; d++)
                    {
                        if (dealsByTime[d].BalanceAfterEur.HasValue)
                        {
                            anyBalanceAfter = true;
                            break;
                        }
                    }
                }

                if (!anyBalanceAfter)
                {
                    var group = dealsByTime.GetRange(dealStart, dealCount);
                    group.Sort(static (a, b) =>
                    {
                        var cmp = a.AfterSameTimestampCashFlows.CompareTo(b.AfterSameTimestampCashFlows);
                        return cmp != 0 ? cmp : a.DealId.CompareTo(b.DealId);
                    });
                    for (var j = 0; j < group.Count; j++)
                    {
                        runningBalance = checked(runningBalance + group[j].NetProfitEur);
                        resolvedDeals.Add(group[j]);
                    }
                    for (var c = cfStart; c < cfIdx; c++)
                        runningBalance = checked(runningBalance + sortedCashFlows[c].SignedDeltaEur);
                    continue;
                }

                // Test every prefix/suffix causal split s in [0..dealCount]:
                // deals[0..s-1] settle before cash flows (false), deals[s..dealCount-1] settle after cash flows (true).
                int validSplitCount = 0;
                int winningSplit = -1;
                decimal winningPostBalance = runningBalance;

                for (var split = 0; split <= dealCount; split++)
                {
                    var b = runningBalance;
                    var ok = true;

                    for (var j = 0; j < split && ok; j++)
                    {
                        var d = dealsByTime[dealStart + j];
                        b = checked(b + d.NetProfitEur);
                        if (b <= 0m) { ok = false; break; }
                        if (d.BalanceAfterEur.HasValue && Math.Abs(b - d.BalanceAfterEur.Value) > tol)
                            ok = false;
                    }

                    for (var c = cfStart; c < cfIdx && ok; c++)
                    {
                        var cf = sortedCashFlows[c];
                        b = checked(b + cf.SignedDeltaEur);
                        if (b <= 0m) { ok = false; break; }
                        if (cf.BalanceAfterEur.HasValue && Math.Abs(b - cf.BalanceAfterEur.Value) > tol)
                            ok = false;
                    }

                    for (var j = split; j < dealCount && ok; j++)
                    {
                        var d = dealsByTime[dealStart + j];
                        b = checked(b + d.NetProfitEur);
                        if (b <= 0m) { ok = false; break; }
                        if (d.BalanceAfterEur.HasValue && Math.Abs(b - d.BalanceAfterEur.Value) > tol)
                            ok = false;
                    }

                    if (ok)
                    {
                        validSplitCount++;
                        winningSplit = split;
                        winningPostBalance = b;
                    }
                }

                if (validSplitCount == 0)
                {
                    error = $"SAME_TIMESTAMP_BALANCE_CONTINUITY_FAILED:{nextTs}";
                    return false;
                }
                if (validSplitCount > 1)
                {
                    error = $"AMBIGUOUS_SAME_TIMESTAMP_CAUSAL_ORDER:{nextTs}";
                    return false;
                }

                for (var j = 0; j < dealCount; j++)
                {
                    var d = dealsByTime[dealStart + j];
                    resolvedDeals.Add(d with { AfterSameTimestampCashFlows = j >= winningSplit });
                }
                runningBalance = winningPostBalance;
            }
        }
        catch (OverflowException)
        {
            error = "SAME_TIMESTAMP_CAUSAL_ORDER_OVERFLOW";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Statelessly reconstructs CashFlowAdjustedPeakEngine from a raw broker ledger snapshot.
    /// Never uses LocalStorage, disk, or external services. Strictly fail-closed on any inconsistency.
    /// </summary>
    public static CloudLedgerReconstructionOutcome ReconstructEngine(
        OperationalCapitalMode mode,
        CloudBrokerLedgerSnapshot ledger,
        decimal? initialBalanceOverrideEur = null,
        string? provenance = null,
        PreFlowMarketEvidence? preFlowEvidence = null,
        IReadOnlyList<ObservedEquityAnchor>? liveObservedEquityAnchors = null,
        PreFlowPeakCoverageRequirement? peakCoverageRequirement = null)
    {
        // IA3-M1 (2026-12-24): liveObservedEquityAnchors is passed ONLY by the live R1 re-derivation (broker equities live
        // observed while its equity authority was known). Stateless restart passes none (it has no intrasession memory).
        var resolvedProvenance = string.IsNullOrWhiteSpace(provenance)
            ? $"{CloudProvenancePrefix}:{mode}"
            : provenance.Trim();

        CloudLedgerReconstructionOutcome Fail(string reason, decimal initBal = 0m)
        {
            var invalidSnap = CashFlowAdjustedPeakEngine.TryReconstructSnapshot(
                mode,
                initBal > 0m ? initBal : -1m,
                null,
                null,
                -1m,
                resolvedProvenance);
            return new CloudLedgerReconstructionOutcome(
                IsValid: false,
                FailureReason: reason,
                Engine: null,
                Snapshot: invalidSnap with { IsValid = false, FailureReason = reason },
                InferredInitialBalanceEur: initBal,
                InitialFundingTransactionId: null,
                OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
                OrderedDeals: Array.Empty<BrokerRealizedDeal>());
        }

        if (ledger is null)
            return Fail("LEDGER_NULL");
        if (string.IsNullOrWhiteSpace(ledger.AccountBinding))
            return Fail("ACCOUNT_BINDING_BLANK");
        if (!string.Equals(ledger.Currency?.Trim(), CanonicalCurrency, StringComparison.OrdinalIgnoreCase))
            return Fail($"NON_EUR_ACCOUNT_CURRENCY:{ledger.Currency ?? "NULL"}");
        if (ledger.CapturedAtUtcMs < 0L)
            return Fail("NEGATIVE_CAPTURED_TIMESTAMP");
        if (ledger.BalanceEur <= 0m)
            return Fail("NON_POSITIVE_BROKER_BALANCE");
        if (ledger.EquityEur <= 0m)
            return Fail("NON_POSITIVE_BROKER_EQUITY");
        if (ledger.MarginEur < 0m)
            return Fail("NEGATIVE_BROKER_MARGIN");
        if (ledger.CashFlows is null || ledger.ClosedDeals is null || ledger.OpenPositions is null)
            return Fail("LEDGER_COLLECTION_NULL");

        for (var i = 0; i < ledger.OpenPositions.Count; i++)
        {
            if (!ValidateOpenPosition(ledger.OpenPositions[i], out var posErr))
                return Fail(posErr ?? "OPEN_POSITION_INVALID");
        }

        if (ledger.PendingOrders is not null)
        {
            for (var i = 0; i < ledger.PendingOrders.Count; i++)
            {
                if (!ValidatePendingOrder(ledger.PendingOrders[i], out var pendErr))
                    return Fail(pendErr ?? "PENDING_ORDER_INVALID");
            }
        }

        var parsedCfs = new List<BrokerCashFlowTransaction>(ledger.CashFlows.Count);
        var seenTxIds = new HashSet<long>();
        for (var i = 0; i < ledger.CashFlows.Count; i++)
        {
            if (!TryParseCashFlow(ledger.CashFlows[i], out var cf, out var err) || cf is null)
                return Fail(err ?? "CASHFLOW_PARSE_FAILED");
            if (!seenTxIds.Add(cf.TransactionId))
                return Fail($"DUPLICATE_TRANSACTION_ID:{cf.TransactionId}");
            parsedCfs.Add(cf);
        }

        var parsedDeals = new List<BrokerRealizedDeal>(ledger.ClosedDeals.Count);
        var seenDealIds = new HashSet<long>();
        for (var i = 0; i < ledger.ClosedDeals.Count; i++)
        {
            if (!TryParseDeal(ledger.ClosedDeals[i], out var deal, out var err) || deal is null)
                return Fail(err ?? "DEAL_PARSE_FAILED");
            if (!seenDealIds.Add(deal.DealId))
                return Fail($"DUPLICATE_DEAL_ID:{deal.DealId}");
            parsedDeals.Add(deal);
        }

        parsedCfs.Sort(static (a, b) =>
        {
            var cmp = a.TimestampUtcMs.CompareTo(b.TimestampUtcMs);
            return cmp != 0 ? cmp : a.TransactionId.CompareTo(b.TransactionId);
        });

        decimal initialBalanceEur;
        long initialTimestampUtcMs = 0L;
        long? initialFundingTxId = null;
        List<BrokerCashFlowTransaction> effectiveCfs = parsedCfs;

        if (initialBalanceOverrideEur.HasValue)
        {
            if (initialBalanceOverrideEur.Value <= 0m)
                return Fail("NON_POSITIVE_INITIAL_BALANCE_OVERRIDE");
            initialBalanceEur = initialBalanceOverrideEur.Value;
        }
        else if (parsedCfs.Count == 0 && parsedDeals.Count == 0)
        {
            // Empty account at ANY strictly positive balance (<300, =300, >300 EUR).
            initialBalanceEur = ledger.BalanceEur;
            initialTimestampUtcMs = ledger.CapturedAtUtcMs;
        }
        else
        {
            decimal sumCf = 0m;
            decimal sumDeals = 0m;
            try
            {
                for (var i = 0; i < parsedCfs.Count; i++)
                    sumCf = checked(sumCf + parsedCfs[i].SignedDeltaEur);
                for (var i = 0; i < parsedDeals.Count; i++)
                    sumDeals = checked(sumDeals + parsedDeals[i].NetProfitEur);
                initialBalanceEur = checked(ledger.BalanceEur - sumCf - sumDeals);
            }
            catch (OverflowException)
            {
                return Fail("INITIAL_BALANCE_INFERENCE_OVERFLOW");
            }

            if (Math.Abs(initialBalanceEur) <= CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
            {
                // Real broker account whose very first chronological event is the initial funding Deposit.
                if (parsedCfs.Count > 0 &&
                    parsedCfs[0].Kind == BrokerCashFlowKind.Deposit &&
                    (parsedDeals.Count == 0 || parsedCfs[0].TimestampUtcMs <= parsedDeals[0].TimestampUtcMs))
                {
                    var funding = parsedCfs[0];
                    if (funding.BalanceAfterEur.HasValue &&
                        Math.Abs(funding.BalanceAfterEur.Value - funding.AmountEur) > CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
                    {
                        return Fail("INITIAL_FUNDING_DEPOSIT_BALANCE_MISMATCH");
                    }
                    if (funding.PreCashFlowEquityEur.HasValue &&
                        Math.Abs(funding.PreCashFlowEquityEur.Value) > CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
                    {
                        return Fail("INITIAL_FUNDING_PRE_EQUITY_INVALID");
                    }

                    initialBalanceEur = funding.AmountEur;
                    initialTimestampUtcMs = funding.TimestampUtcMs;
                    initialFundingTxId = funding.TransactionId;
                    effectiveCfs = parsedCfs.GetRange(1, parsedCfs.Count - 1);
                }
                else
                {
                    return Fail("INVALID_ZERO_INITIAL_BALANCE");
                }
            }
            else if (initialBalanceEur < 0m)
            {
                return Fail("NEGATIVE_INFERRED_INITIAL_BALANCE");
            }
        }

        // Enforce MC-26 R1-M1: post-initial cash flows with non-positive PreCashFlowEquityEur fail closed.
        for (var i = 0; i < effectiveCfs.Count; i++)
        {
            if (effectiveCfs[i].PreCashFlowEquityEur is <= 0m)
                return Fail("NON_POSITIVE_PRE_CASH_FLOW_EQUITY", initialBalanceEur);
        }

        // Enforce MC-26 R1-B3: deterministic causal phase inference for same-timestamp deals & cash flows.
        if (!ResolveSameTimestampCausalOrder(initialBalanceEur, effectiveCfs, parsedDeals, out var resolvedDeals, out var orderErr))
            return Fail(orderErr ?? "SAME_TIMESTAMP_CAUSAL_ORDER_FAILED", initialBalanceEur);

        // Gate 1 (2026-12-24): exposure witness shared with live delta sync (stateless AUTO-01 parity).
        var exposureWindows = BuildCashFlowExposureWindows(ledger, resolvedDeals);
        Func<BrokerRealizedDeal, bool> isPeakNeutralDeal = d =>
            CashFlowExposureWitness.OtherExposureDemonstratedAtDeal(exposureWindows, d.TimestampUtcMs, d.AfterSameTimestampCashFlows);
        Func<BrokerCashFlowTransaction, bool> isPreEquityExposureUnknown = cf =>
            CashFlowExposureWitness.ExposureNotExcludedAtCashFlow(exposureWindows, cf.TimestampUtcMs);
        // Gate 1 interval: same ledger rows as the exposure windows -> identical [L, H] in live sync and restart.
        var preFlowPositions = BuildPreFlowPositionEvidence(ledger, resolvedDeals);
        var preFlowBalanceEvents = BuildPreFlowBalanceEvents(ledger);
        Func<BrokerCashFlowTransaction, PreCashFlowEquityInterval?> resolvePreEquityInterval = cf =>
            PreCashFlowEquityIntervalBuilder.Build(cf, preFlowPositions, preFlowEvidence, preFlowBalanceEvents);
        // V4 (b)+(c): historical pre-flow peak coverage for flows not observed by the current live session (restart: all flows).
        Func<BrokerCashFlowTransaction, PreFlowPeakCoverage?>? resolvePreFlowPeakCoverage = null;
        if (peakCoverageRequirement is not null)
        {
            var histPositions = ExtractHistoricalPositionIntervals(ledger);
            var histFloors = ExtractTransactionFloors(ledger);
            resolvePreFlowPeakCoverage = cf => cf.TimestampUtcMs > peakCoverageRequirement.RequiredForFlowsAtOrBeforeUtcMs
                ? null
                : ComputePreFlowPeakCoverage(mode, cf, initialBalanceEur, effectiveCfs, resolvedDeals, histPositions, histFloors,
                    exposureWindows, peakCoverageRequirement.Coverage, resolvePreEquityInterval);
        }

        // First run non-throwing TryReconstructSnapshot to enforce fail-closed verification.
        var verifiedSnapshot = CashFlowAdjustedPeakEngine.TryReconstructSnapshot(
            mode,
            initialBalanceEur,
            effectiveCfs,
            resolvedDeals,
            ledger.EquityEur,
            resolvedProvenance,
            initialTimestampUtcMs,
            isPeakNeutralDeal,
            isPreEquityExposureUnknown,
            resolvePreEquityInterval,
            liveObservedEquityAnchors,
            resolvePreFlowPeakCoverage);

        if (!verifiedSnapshot.IsValid)
            return Fail(verifiedSnapshot.FailureReason ?? "PEAK_RECONSTRUCTION_INVALID", initialBalanceEur);

        try
        {
            var engine = CashFlowAdjustedPeakEngine.Reconstruct(
                mode,
                initialBalanceEur,
                effectiveCfs,
                resolvedDeals,
                ledger.EquityEur,
                resolvedProvenance,
                initialTimestampUtcMs,
                isPeakNeutralDeal,
                isPreEquityExposureUnknown,
                resolvePreEquityInterval,
                liveObservedEquityAnchors,
                resolvePreFlowPeakCoverage);

            var balanceDrift = Math.Abs(engine.RealizedBalanceEur - ledger.BalanceEur);
            if (balanceDrift > CashFlowAdjustedPeakEngine.BalanceContinuityToleranceEur)
            {
                return Fail(
                    $"BROKER_BALANCE_MISMATCH:expected={engine.RealizedBalanceEur.ToString(CultureInfo.InvariantCulture)},broker={ledger.BalanceEur.ToString(CultureInfo.InvariantCulture)}",
                    initialBalanceEur);
            }

            return new CloudLedgerReconstructionOutcome(
                IsValid: true,
                FailureReason: null,
                Engine: engine,
                Snapshot: engine.Snapshot(),
                InferredInitialBalanceEur: initialBalanceEur,
                InitialFundingTransactionId: initialFundingTxId,
                OrderedCashFlows: effectiveCfs,
                OrderedDeals: resolvedDeals);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            return Fail(ex.Message, initialBalanceEur);
        }
    }

    /// <summary>
    /// Converts broker open positions into canonical CleanSlateExposure records using live Bid/Ask quotes.
    /// Strictly fail-closed (MC-26 R1-B4): never fabricates StopLoss, never falls back to EntryPrice,
    /// and never accepts non-positive quoteToEur or missing live market quotes.
    /// </summary>
    public static bool TryBuildOpenExposures(
        IReadOnlyList<CloudBrokerOpenPositionRaw>? openPositions,
        IReadOnlyDictionary<string, CloudBarQuote>? currentBars,
        out IReadOnlyList<CleanSlateExposure> exposures,
        out string? error)
    {
        exposures = Array.Empty<CleanSlateExposure>();
        error = null;
        if (openPositions is null || openPositions.Count == 0)
            return true;

        var list = new List<CleanSlateExposure>(openPositions.Count);
        for (var i = 0; i < openPositions.Count; i++)
        {
            var pos = openPositions[i];
            if (!ValidateOpenPosition(pos, out var posErr))
            {
                error = posErr ?? "OPEN_POSITION_INVALID";
                return false;
            }

            if (currentBars is null || !currentBars.TryGetValue(pos.Symbol, out var bar) || bar is null)
            {
                error = $"OPEN_POSITION_MISSING_LIVE_QUOTE:{pos.PositionId}:{pos.Symbol}";
                return false;
            }
            if (bar.Bid <= 0m || bar.Ask <= 0m || bar.Ask < bar.Bid)
            {
                error = $"OPEN_POSITION_INVALID_LIVE_QUOTE:{pos.PositionId}:{pos.Symbol}";
                return false;
            }
            if (bar.ObservedMarketPrice is not decimal observedMarketPrice || observedMarketPrice <= 0m)
            {
                error = $"OPEN_POSITION_MISSING_OBSERVED_MARKET_PRICE:{pos.PositionId}:{pos.Symbol}";
                return false;
            }

            var refPrice = pos.Direction > 0 ? bar.Bid : bar.Ask;

            list.Add(new CleanSlateExposure(
                Id: pos.PositionId,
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
                ObservedMarketPrice: observedMarketPrice,
                InitialStopDistancePrice: InitialStopDistanceFromBroker(pos.EntryPrice, pos.StopPrice)));
        }

        exposures = list;
        return true;
    }

    /// <summary>
    /// Throwing wrapper over TryBuildOpenExposures; never falls back to pos.EntryPrice (MC-26 R1-B4).
    /// </summary>
    public static IReadOnlyList<CleanSlateExposure> BuildOpenExposures(
        IReadOnlyList<CloudBrokerOpenPositionRaw> openPositions,
        IReadOnlyDictionary<string, CloudBarQuote>? currentBars = null)
    {
        if (!TryBuildOpenExposures(openPositions, currentBars, out var exposures, out var error))
            throw new InvalidOperationException(error ?? "OPEN_EXPOSURES_INVALID");
        return exposures;
    }

    public static bool ValidatePendingOrder(CloudBrokerPendingOrderRaw? order, out string? error)
    {
        error = null;
        if (order is null || string.IsNullOrWhiteSpace(order.OrderId) || string.IsNullOrWhiteSpace(order.Symbol))
        {
            error = "PENDING_ORDER_INVALID";
            return false;
        }
        if (order.Direction != 1 && order.Direction != -1)
        {
            error = $"PENDING_ORDER_INVALID_DIRECTION:{order.OrderId}";
            return false;
        }
        if (order.VolumeUnits <= 0m || order.TargetPrice <= 0m || order.MarginEur < 0m)
        {
            error = $"PENDING_ORDER_NUMERIC_INVALID:{order.OrderId}";
            return false;
        }
        if (order.StopPrice <= 0m)
        {
            error = $"PENDING_ORDER_MISSING_OR_INVALID_STOPLOSS:{order.OrderId}";
            return false;
        }
        if (order.Direction > 0 && order.StopPrice >= order.TargetPrice)
        {
            error = $"PENDING_ORDER_INVALID_LONG_STOP_GEOMETRY:{order.OrderId}";
            return false;
        }
        if (order.Direction < 0 && order.StopPrice <= order.TargetPrice)
        {
            error = $"PENDING_ORDER_INVALID_SHORT_STOP_GEOMETRY:{order.OrderId}";
            return false;
        }
        if (order.EurPerUnitPerPrice <= 0m)
        {
            error = $"PENDING_ORDER_INVALID_QUOTE_TO_EUR:{order.OrderId}";
            return false;
        }
        if (order.AdverseSlippagePrice <= 0m)
        {
            error = $"PENDING_ORDER_INVALID_ADVERSE_SLIPPAGE:{order.OrderId}";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Converts Held open positions + Pending orders into canonical CleanSlateExposure book
    /// (CleanSlateExposureKind.Held + CleanSlateExposureKind.Pending) with strictly fail-closed live quote validation.
    /// </summary>
    public static bool TryBuildBookExposures(
        IReadOnlyList<CloudBrokerOpenPositionRaw> openPositions,
        IReadOnlyList<CloudBrokerPendingOrderRaw>? pendingOrders,
        IReadOnlyDictionary<string, CloudBarQuote>? currentBars,
        out IReadOnlyList<CleanSlateExposure> exposures,
        out string? error)
    {
        if (!TryBuildOpenExposures(openPositions, currentBars, out var held, out error))
        {
            exposures = Array.Empty<CleanSlateExposure>();
            return false;
        }

        if (pendingOrders is null || pendingOrders.Count == 0)
        {
            exposures = held;
            return true;
        }

        var list = new List<CleanSlateExposure>(held.Count + pendingOrders.Count);
        for (var i = 0; i < held.Count; i++) list.Add(held[i]);

        for (var i = 0; i < pendingOrders.Count; i++)
        {
            var order = pendingOrders[i];
            if (!ValidatePendingOrder(order, out var pendErr))
            {
                exposures = Array.Empty<CleanSlateExposure>();
                error = pendErr ?? "PENDING_ORDER_INVALID";
                return false;
            }
            if (currentBars is null || !currentBars.TryGetValue(order.Symbol, out var bar) || bar is null)
            {
                exposures = Array.Empty<CleanSlateExposure>();
                error = $"PENDING_ORDER_MISSING_LIVE_QUOTE:{order.OrderId}:{order.Symbol}";
                return false;
            }
            if (bar.ObservedMarketPrice is not decimal observedMarketPrice || observedMarketPrice <= 0m)
            {
                exposures = Array.Empty<CleanSlateExposure>();
                error = $"PENDING_ORDER_MISSING_OBSERVED_MARKET_PRICE:{order.OrderId}:{order.Symbol}";
                return false;
            }

            list.Add(new CleanSlateExposure(
                Id: order.OrderId,
                Symbol: order.Symbol,
                Factor: order.Factor,
                Family: order.Family,
                Kind: CleanSlateExposureKind.Pending,
                VolumeUnits: order.VolumeUnits,
                ReferencePrice: order.TargetPrice,
                StopPrice: order.StopPrice,
                AdverseSlippagePrice: order.AdverseSlippagePrice,
                EurPerUnitPerPrice: order.EurPerUnitPerPrice,
                GapFractionQ99: order.GapFractionQ99,
                CanCrossClose: order.CanCrossClose,
                CloseCostEur: order.CloseCostEur,
                EntryCostEur: order.EntryCostEur,
                MarginEur: order.MarginEur,
                ObservedMarketPrice: observedMarketPrice,
                InitialStopDistancePrice: InitialStopDistanceFromBroker(order.TargetPrice, order.StopPrice)));
        }

        exposures = list;
        return true;
    }

    /// <summary>
    /// Extracts HistoricalPositionInterval entries from ClosedDeals (that carry interval fields)
    /// and OpenPositions for stateless historical floating peak reconstruction (P0.1).
    /// </summary>
    /// <summary>
    /// Gate 1 (2026-12-24): exposure windows for cash-flow / realized-deal settlement. Every closed deal contributes a
    /// window (EntryTimeUtcMs may be null = flatness not provable); every open position contributes an open window.
    /// Closing phases come from the causally resolved settled deals (AfterSameTimestampCashFlows) when available.
    /// </summary>
    public static IReadOnlyList<CashFlowExposureWindow> BuildCashFlowExposureWindows(
        CloudBrokerLedgerSnapshot ledger,
        IEnumerable<BrokerRealizedDeal>? settledDeals)
    {
        var list = new List<CashFlowExposureWindow>();
        if (ledger is null) return list;
        var phase = new Dictionary<long, bool>();
        if (settledDeals is not null)
        {
            foreach (var d in settledDeals)
            {
                if (d is not null)
                    phase[d.DealId] = d.AfterSameTimestampCashFlows;
            }
        }
        if (ledger.ClosedDeals is not null)
        {
            for (var i = 0; i < ledger.ClosedDeals.Count; i++)
            {
                var d = ledger.ClosedDeals[i];
                if (d is null) continue;
                var after = phase.TryGetValue(d.DealId, out var resolved) ? resolved : d.AfterSameTimestampCashFlows;
                list.Add(new CashFlowExposureWindow(d.EntryTimeUtcMs, d.TimestampUtcMs, after));
            }
        }
        if (ledger.OpenPositions is not null)
        {
            for (var i = 0; i < ledger.OpenPositions.Count; i++)
            {
                var p = ledger.OpenPositions[i];
                if (p is null) continue;
                list.Add(new CashFlowExposureWindow(p.EntryTimeUtcMs, null));
            }
        }
        return list;
    }

    /// <summary>
    /// Gate 1 interval (2026-12-24): one PreFlowPositionEvidence per ledger exposure row (closed deals + open positions),
    /// built from exactly the rows used by BuildCashFlowExposureWindows. Missing broker fields stay null (fail-closed in
    /// PreCashFlowEquityIntervalBuilder). Swap snapshots: deal SwapEur at close time; open Position.Swap at capture time.
    /// Commission: deal CommissionsEur (total) or 2 x Position.Commissions (documented one-way).
    /// </summary>
    /// <summary>Late-evidence remedy R2: ledger balance events (cash flows + closed deals) with broker BalanceAfter.</summary>
    public static IReadOnlyList<PreFlowBalanceEvent> BuildPreFlowBalanceEvents(CloudBrokerLedgerSnapshot ledger)
    {
        var list = new List<PreFlowBalanceEvent>();
        if (ledger is null) return list;
        if (ledger.CashFlows is not null)
            foreach (var c in ledger.CashFlows)
                if (c is not null) list.Add(new PreFlowBalanceEvent(c.TimestampUtcMs, c.BalanceAfterEur, true, c.TransactionId));
        if (ledger.ClosedDeals is not null)
            foreach (var d in ledger.ClosedDeals)
                if (d is not null) list.Add(new PreFlowBalanceEvent(d.TimestampUtcMs, d.BalanceAfterEur, false, d.DealId));
        return list;
    }

    public static IReadOnlyList<PreFlowPositionEvidence> BuildPreFlowPositionEvidence(
        CloudBrokerLedgerSnapshot ledger,
        IEnumerable<BrokerRealizedDeal>? settledDeals)
    {
        var list = new List<PreFlowPositionEvidence>();
        if (ledger is null) return list;
        var phase = new Dictionary<long, bool>();
        if (settledDeals is not null)
            foreach (var d in settledDeals)
                if (d is not null) phase[d.DealId] = d.AfterSameTimestampCashFlows;
        if (ledger.ClosedDeals is not null)
        {
            for (var i = 0; i < ledger.ClosedDeals.Count; i++)
            {
                var d = ledger.ClosedDeals[i];
                if (d is null) continue;
                var after = phase.TryGetValue(d.DealId, out var resolved) ? resolved : d.AfterSameTimestampCashFlows;
                list.Add(new PreFlowPositionEvidence(
                    PositionId: $"DEAL-{d.DealId}", Symbol: d.Symbol, Direction: d.Direction, VolumeUnits: d.VolumeUnits,
                    EntryPrice: d.EntryPrice, EntryTimeUtcMs: d.EntryTimeUtcMs, CloseTimeUtcMs: d.TimestampUtcMs,
                    ClosedAfterSameTimestampCashFlows: after,
                    CommissionRoundTripEur: d.CommissionsEur.HasValue ? Math.Abs(d.CommissionsEur.Value) : null,
                    LaterSwapSnapshots: d.SwapEur.HasValue ? new[] { new PreFlowSwapSnapshot(d.TimestampUtcMs, d.SwapEur.Value) } : null));
            }
        }
        if (ledger.OpenPositions is not null)
        {
            for (var i = 0; i < ledger.OpenPositions.Count; i++)
            {
                var p = ledger.OpenPositions[i];
                if (p is null) continue;
                list.Add(new PreFlowPositionEvidence(
                    PositionId: p.PositionId, Symbol: p.Symbol, Direction: p.Direction, VolumeUnits: p.VolumeUnits,
                    EntryPrice: p.EntryPrice, EntryTimeUtcMs: p.EntryTimeUtcMs, CloseTimeUtcMs: null,
                    ClosedAfterSameTimestampCashFlows: false,
                    CommissionRoundTripEur: p.BrokerCommissionOneWayEur.HasValue ? 2m * Math.Abs(p.BrokerCommissionOneWayEur.Value) : null,
                    LaterSwapSnapshots: p.BrokerSwapEur.HasValue ? new[] { new PreFlowSwapSnapshot(ledger.CapturedAtUtcMs, p.BrokerSwapEur.Value) } : null));
            }
        }
        return list;
    }

    /// <summary>
    /// V4 (b)+(c): native historical peak NAV/unit strictly BEFORE cash flow cf, via HistoricalFloatingPeakReconstructor on the
    /// ledger prefix (cash flows &lt; t, deals &lt; t or settled before same-timestamp flows, positions clipped at t: still open at t
    /// =&gt; evaluated up to AsOf = t). Terminal equity point = demonstrated lower bound L of [L, H] (never above the truth).
    /// Fail-closed: missing coverage, any coverage gap, invalid result or non-demonstrated interval =&gt; not covered.
    /// </summary>
    public static PreFlowPeakCoverage ComputePreFlowPeakCoverage(
        OperationalCapitalMode mode,
        BrokerCashFlowTransaction cf,
        decimal initialBalanceEur,
        IReadOnlyList<BrokerCashFlowTransaction> orderedCashFlows,
        IReadOnlyList<BrokerRealizedDeal> orderedDeals,
        IReadOnlyList<HistoricalPositionInterval> positions,
        IReadOnlyList<HistoricalTransactionFloor> floors,
        IReadOnlyList<CashFlowExposureWindow> exposureWindows,
        IReadOnlyDictionary<string, HistoricalSymbolCoverage>? coverage,
        Func<BrokerCashFlowTransaction, PreCashFlowEquityInterval?> resolvePreEquityInterval)
    {
        // OWNER 17:23 EET: coverage exists once the collected history is extracted (cBot: CleanSlateHistoryLoader, cTrader
        // MarketData M1 + FX legs). null = extraction not performed => fail-closed. An extracted but EMPTY set is complete
        // when no pre-flow position needs coverage; otherwise the reconstructor reports MISSING_SYMBOL_COVERAGE (fail-closed).
        if (coverage is null)
            return PreFlowPeakCoverage.Missing("HISTORICAL_COVERAGE_NOT_EXTRACTED");
        var t = cf.TimestampUtcMs;
        var interval = resolvePreEquityInterval(cf);
        if (interval is not { IsDemonstrated: true } || interval.LowerEur <= 0m)
            return PreFlowPeakCoverage.Missing("PRE_FLOW_INTERVAL_NOT_DEMONSTRATED");
        try
        {
            var cfs = new List<BrokerCashFlowTransaction>();
            for (var i = 0; i < orderedCashFlows.Count; i++)
                if (orderedCashFlows[i].TimestampUtcMs < t) cfs.Add(orderedCashFlows[i]);
            var deals = new List<BrokerRealizedDeal>();
            for (var i = 0; i < orderedDeals.Count; i++)
            {
                var d = orderedDeals[i];
                if (d.TimestampUtcMs < t || (d.TimestampUtcMs == t && !d.AfterSameTimestampCashFlows)) deals.Add(d);
            }
            var pos = new List<HistoricalPositionInterval>();
            for (var i = 0; i < positions.Count; i++)
            {
                var p = positions[i];
                if (p is null || p.EntryTimeUtcMs >= t) continue;
                if (p.ClosingTimeUtcMs.HasValue && p.ClosingTimeUtcMs.Value <= t) pos.Add(p);
                else pos.Add(p with { ClosingTimeUtcMs = null, ClosingPrice = null });
            }
            var fl = new List<HistoricalTransactionFloor>();
            for (var i = 0; i < floors.Count; i++)
                if (floors[i] is not null && floors[i].TimestampUtcMs < t) fl.Add(floors[i]);
            var result = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                Mode: mode,
                InitialBalanceEur: initialBalanceEur,
                OrderedCashFlows: cfs,
                OrderedDeals: deals,
                Positions: pos,
                SymbolCoverage: coverage,
                AsOfUtcMs: t,
                CurrentEquityEur: interval.LowerEur,
                TransactionFloors: fl,
                ExposureWindows: exposureWindows,
                PreEquityIntervalResolver: resolvePreEquityInterval));
            if (!result.IsValid || result.HasCoverageGap || !result.CanOpenNewRisk || result.PeakNavPerUnit <= 0m)
                return PreFlowPeakCoverage.Missing(result.FailureReason ?? (result.CoverageGaps.Count > 0 ? string.Join("|", result.CoverageGaps) : "HISTORICAL_PEAK_INVALID"));
            return new PreFlowPeakCoverage(true, result.PeakNavPerUnit, null);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            return PreFlowPeakCoverage.Missing("HISTORICAL_PEAK_EXCEPTION:" + ex.Message);
        }
    }

    public static IReadOnlyList<HistoricalPositionInterval> ExtractHistoricalPositionIntervals(
        CloudBrokerLedgerSnapshot ledger)
    {
        var list = new List<HistoricalPositionInterval>();
        if (ledger is null) return list;

        if (ledger.ClosedDeals is not null)
        {
            for (var i = 0; i < ledger.ClosedDeals.Count; i++)
            {
                var d = ledger.ClosedDeals[i];
                if (d is null || !d.EntryTimeUtcMs.HasValue || !d.EntryPrice.HasValue || !d.Direction.HasValue || !d.VolumeUnits.HasValue)
                    continue;
                list.Add(new HistoricalPositionInterval(
                    PositionId: $"DEAL-{d.DealId}",
                    Symbol: d.Symbol,
                    Direction: d.Direction.Value,
                    VolumeUnits: d.VolumeUnits.Value,
                    EntryTimeUtcMs: d.EntryTimeUtcMs.Value,
                    ClosingTimeUtcMs: d.TimestampUtcMs,
                    EntryPrice: d.EntryPrice.Value,
                    ClosingPrice: d.ClosingPrice,
                    CommissionsEur: d.CommissionsEur ?? 0m,
                    SwapEur: d.SwapEur ?? 0m));
            }
        }

        if (ledger.OpenPositions is not null)
        {
            for (var i = 0; i < ledger.OpenPositions.Count; i++)
            {
                var p = ledger.OpenPositions[i];
                if (p is null) continue;
                list.Add(new HistoricalPositionInterval(
                    PositionId: p.PositionId,
                    Symbol: p.Symbol,
                    Direction: p.Direction,
                    VolumeUnits: p.VolumeUnits,
                    EntryTimeUtcMs: p.EntryTimeUtcMs,
                    ClosingTimeUtcMs: null,
                    EntryPrice: p.EntryPrice,
                    ClosingPrice: null,
                    CommissionsEur: p.EntryCostEur > 0m ? -p.EntryCostEur : 0m,
                    SwapEur: 0m));
            }
        }

        return list;
    }

    public static IReadOnlyList<HistoricalTransactionFloor> ExtractTransactionFloors(
        CloudBrokerLedgerSnapshot ledger)
    {
        if (ledger?.CashFlows is null || ledger.CashFlows.Count == 0)
            return Array.Empty<HistoricalTransactionFloor>();
        var list = new List<HistoricalTransactionFloor>();
        for (var i = 0; i < ledger.CashFlows.Count; i++)
        {
            var cf = ledger.CashFlows[i];
            if (cf is null || (!cf.MaxEquityEur.HasValue && !cf.MinEquityEur.HasValue))
                continue;
            list.Add(new HistoricalTransactionFloor(cf.TransactionId, cf.TimestampUtcMs, cf.MaxEquityEur, cf.MinEquityEur));
        }
        return list;
    }

    /// <summary>
    /// Canonical signal-to-candidate mapping delegated directly to Mxm.Core CleanSlateSignalCandidateBuilder.
    /// Strictly fail-closed: returns null instead of fabricating 0.01/0.005 fallbacks.
    /// </summary>
    public static CleanSlateCandidate? BuildCandidateFromSignal(CloudBarQuote bar, MhTsrSignal sig) =>
        bar is null || sig is null ? null : CleanSlateSignalCandidateBuilder.BuildCandidateFromSignal(ToCandidateMarketInput(bar), sig);

    /// <summary>Track A PR-A2 (A5 cutover): exact candidate from the native executive authority (same builder as Replay).</summary>
    public static CleanSlateCandidate? BuildCandidateFromExecutive(CloudBarQuote bar, CausalRlsSignalCandidate sig) =>
        bar is null || sig is null ? null : CleanSlateSignalCandidateBuilder.BuildCandidateFromExecutive(ToCandidateMarketInput(bar), sig);

    private static CleanSlateCandidateMarketInput ToCandidateMarketInput(CloudBarQuote bar)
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
}

public sealed record PlannedSymbolHistoryWindow(
    string Symbol,
    long RequiredEarliestUtcMs,
    bool IsQuoteEur,
    string? FxToEurSymbol,
    bool FxInvert,
    string? FxLeg2ToEurSymbol = null,
    bool FxLeg2Invert = false);

/// <summary>
/// Gate 1 cBot pre-flow market evidence (DIRECTOR 2026-12-24 17:33): pure, deterministic, zero I/O. Plans which native
/// bid/ask TICK histories (cTrader MarketData.GetTicks + Ticks.LoadMoreHistory) the restart must extract so that
/// PreCashFlowEquityIntervalBuilder can demonstrate [L, H], and assembles the extracted ticks into PreFlowMarketEvidence.
/// No evidence is invented: ticks are the broker's own recorded Bid/Ask; truncated or failed extraction => IsTruncated
/// (builder refuses, suspension kept); unsupported FX conversion (2-hop) => no conversion entry (builder refuses).
/// A5 is NOT asserted (CoverageEndUtcMs = null): coverage of an instant requires a recorded tick at or after it.
/// </summary>
public static class CleanSlatePreFlowEvidenceFactory
{
    public const long DefaultClockToleranceMs = 1000L;

    /// <summary>
    /// Traded symbols whose tick history is needed, each with the instant at or before which at least one tick must be
    /// loaded (t_flow - tolerance, minimum over flows). Only cash flows with unknown pre-flow equity and unexcluded exposure
    /// count; a symbol is included if any of its positions overlaps [t_flow - tolerance, capture]. Empty => nothing needed.
    /// </summary>
    public static IReadOnlyDictionary<string, long> PlanTradedSymbolWindows(CloudBrokerLedgerSnapshot ledger, long clockToleranceMs = DefaultClockToleranceMs)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        if (ledger?.CashFlows is null || ledger.CashFlows.Count == 0) return result;
        var windows = CleanSlateBrokerLedgerBridge.BuildCashFlowExposureWindows(ledger, null);
        var positions = CleanSlateBrokerLedgerBridge.ExtractHistoricalPositionIntervals(ledger);
        for (var i = 0; i < ledger.CashFlows.Count; i++)
        {
            var raw = ledger.CashFlows[i];
            if (raw is null || raw.PreCashFlowEquityEur.HasValue) continue;
            if (!CashFlowExposureWitness.ExposureNotExcludedAtCashFlow(windows, raw.TimestampUtcMs)) continue;
            var from = raw.TimestampUtcMs - Math.Max(0L, clockToleranceMs);
            for (var p = 0; p < positions.Count; p++)
            {
                var pos = positions[p];
                if (pos is null || string.IsNullOrWhiteSpace(pos.Symbol)) continue;
                var end = pos.ClosingTimeUtcMs ?? long.MaxValue;
                if (pos.EntryTimeUtcMs > ledger.CapturedAtUtcMs || end < from) continue;
                if (!result.TryGetValue(pos.Symbol, out var cur) || from < cur) result[pos.Symbol] = from;
            }
        }
        return result;
    }

    /// <summary>Maps the R1-B2 planner's own-quote FX resolution to PreFlowConversion. 2-hop (leg2) or unresolved => omitted.</summary>
    public static IReadOnlyDictionary<string, PreFlowConversion> BuildConversions(
        IReadOnlyDictionary<string, PlannedSymbolHistoryWindow> plans, IEnumerable<string> tradedSymbols)
    {
        var d = new Dictionary<string, PreFlowConversion>(StringComparer.Ordinal);
        foreach (var s in tradedSymbols)
        {
            if (s is null || !plans.TryGetValue(s, out var plan) || plan is null) continue;
            if (plan.IsQuoteEur) { d[s] = new PreFlowConversion(PreFlowConversionKind.QuoteIsEur); continue; }
            if (string.IsNullOrWhiteSpace(plan.FxToEurSymbol) || !string.IsNullOrWhiteSpace(plan.FxLeg2ToEurSymbol)) continue;
            d[s] = new PreFlowConversion(plan.FxInvert ? PreFlowConversionKind.InverseEurQuote : PreFlowConversionKind.DirectQuoteToEur, plan.FxToEurSymbol);
        }
        return d;
    }

    /// <summary>Tick loads = traded symbols plus their single-hop FX-to-EUR symbols, each at the earliest required instant.</summary>
    public static IReadOnlyDictionary<string, long> PlanTickLoads(
        IReadOnlyDictionary<string, long> tradedWindows, IReadOnlyDictionary<string, PreFlowConversion> conversions)
    {
        var d = new Dictionary<string, long>(tradedWindows, StringComparer.Ordinal);
        foreach (var kv in tradedWindows)
        {
            if (!conversions.TryGetValue(kv.Key, out var c) || string.IsNullOrWhiteSpace(c.FxSymbol)) continue;
            if (!d.TryGetValue(c.FxSymbol!, out var cur) || kv.Value < cur) d[c.FxSymbol!] = kv.Value;
        }
        return d;
    }

    /// <summary>
    /// True when the evidence spans every unknown-pre-equity cash flow with unexcluded exposure: each planned tick symbol has a
    /// non-truncated series whose last recorded tick is at or after the flow. False => the cBot must re-extract (live), since
    /// without a tick after the flow (A5 not asserted) [L, H] cannot be certified.
    /// </summary>
    public static bool EvidenceSpansUnknownFlows(
        PreFlowMarketEvidence? evidence, CloudBrokerLedgerSnapshot ledger, IReadOnlyDictionary<string, long> tickLoads,
        long clockToleranceMs = DefaultClockToleranceMs)
    {
        if (ledger?.CashFlows is null || tickLoads.Count == 0) return true;
        var windows = CleanSlateBrokerLedgerBridge.BuildCashFlowExposureWindows(ledger, null);
        var latestFlow = long.MinValue;
        foreach (var cf in ledger.CashFlows)
            if (cf is not null && !cf.PreCashFlowEquityEur.HasValue &&
                CashFlowExposureWitness.ExposureNotExcludedAtCashFlow(windows, cf.TimestampUtcMs) && cf.TimestampUtcMs > latestFlow)
                latestFlow = cf.TimestampUtcMs;
        if (latestFlow == long.MinValue) return true;
        if (evidence?.QuoteSeries is null) return false;
        foreach (var kv in tickLoads)
        {
            if (!evidence.QuoteSeries.TryGetValue(kv.Key, out var s) || s is null || s.IsTruncated || s.Ticks is not { Count: > 0 } t) return false;
            if (t[0].TimestampUtcMs > kv.Value) return false;
            if (t[t.Count - 1].TimestampUtcMs < latestFlow) return false;
        }
        return true;
    }

    /// <summary>Assembles extracted native ticks (sorted by time) into PreFlowMarketEvidence; never adds or interpolates ticks.</summary>
    public static PreFlowMarketEvidence BuildEvidence(
        IReadOnlyDictionary<string, (IReadOnlyList<HistoricalTickPoint> Ticks, bool IsTruncated)> extracted,
        IReadOnlyDictionary<string, PreFlowConversion> conversions,
        long clockToleranceMs = DefaultClockToleranceMs)
    {
        var series = new Dictionary<string, PreFlowQuoteSeries>(StringComparer.Ordinal);
        foreach (var kv in extracted)
        {
            var list = new List<HistoricalTickPoint>(kv.Value.Ticks ?? Array.Empty<HistoricalTickPoint>());
            list.Sort(static (a, b) => a.TimestampUtcMs.CompareTo(b.TimestampUtcMs));
            series[kv.Key] = new PreFlowQuoteSeries(kv.Key, list, kv.Value.IsTruncated || list.Count == 0, CoverageEndUtcMs: null);
        }
        return new PreFlowMarketEvidence(series, new Dictionary<string, PreFlowConversion>(conversions, StringComparer.Ordinal), clockToleranceMs);
    }
}

/// <summary>
/// Pure deterministic planner for M1 + FX history windows (R1-B2).
/// Every symbol's (IsQuoteEur, FxToEurSymbol, FxInvert) is ALWAYS resolved strictly from that symbol's OWN
/// QuoteAsset, NEVER contaminated by being registered as an auxiliary FX cross for another traded symbol.
/// </summary>
public static class CleanSlateSymbolHistoryPlanner
{
    public static IReadOnlyDictionary<string, PlannedSymbolHistoryWindow> PlanWindows(
        IReadOnlyList<(string Symbol, long EarliestEntryUtcMs)> tradedSymbolWindows,
        Func<string, string?> quoteAssetResolver,
        Func<string, bool> symbolExists,
        string accountCurrency = "EUR")
    {
        var result = new Dictionary<string, PlannedSymbolHistoryWindow>(StringComparer.Ordinal);
        if (tradedSymbolWindows is null || tradedSymbolWindows.Count == 0)
            return result;

        var acct = string.IsNullOrWhiteSpace(accountCurrency) ? "EUR" : accountCurrency.Trim().ToUpperInvariant();

        void RegisterOrWiden(string symbol, long earliestUtcMs)
        {
            if (string.IsNullOrWhiteSpace(symbol))
                return;

            if (result.TryGetValue(symbol, out var existing))
            {
                // ONLY widen RequiredEarliestUtcMs; NEVER overwrite symbol's own FX metadata!
                if (earliestUtcMs < existing.RequiredEarliestUtcMs)
                    result[symbol] = existing with { RequiredEarliestUtcMs = earliestUtcMs };
                return;
            }

            var quoteAsset = quoteAssetResolver(symbol)?.Trim().ToUpperInvariant() ?? "";
            var isQuoteEur = string.Equals(quoteAsset, acct, StringComparison.OrdinalIgnoreCase);
            string? fxSym = null;
            bool fxInvert = false;
            string? fxLeg2Sym = null;
            bool fxLeg2Invert = false;

            if (!isQuoteEur && !string.IsNullOrWhiteSpace(quoteAsset))
            {
                var direct = quoteAsset + acct;
                if (symbolExists(direct))
                {
                    fxSym = direct;
                    fxInvert = false;
                }
                else
                {
                    var inverse = acct + quoteAsset;
                    if (symbolExists(inverse))
                    {
                        fxSym = inverse;
                        fxInvert = true;
                    }
                    else if (!string.Equals(quoteAsset, "USD", StringComparison.OrdinalIgnoreCase) &&
                             !string.Equals(acct, "USD", StringComparison.OrdinalIgnoreCase))
                    {
                        // R2-m2: Deterministic 2-hop FX conversion via USD (Quote -> USD -> AccountCurrency).
                        string? leg1 = null;
                        bool leg1Inv = false;
                        if (symbolExists(quoteAsset + "USD"))
                        {
                            leg1 = quoteAsset + "USD";
                            leg1Inv = false;
                        }
                        else if (symbolExists("USD" + quoteAsset))
                        {
                            leg1 = "USD" + quoteAsset;
                            leg1Inv = true;
                        }

                        string? leg2 = null;
                        bool leg2Inv = false;
                        if (symbolExists("USD" + acct))
                        {
                            leg2 = "USD" + acct;
                            leg2Inv = false;
                        }
                        else if (symbolExists(acct + "USD"))
                        {
                            leg2 = acct + "USD";
                            leg2Inv = true;
                        }

                        if (!string.IsNullOrWhiteSpace(leg1) && !string.IsNullOrWhiteSpace(leg2))
                        {
                            fxSym = leg1;
                            fxInvert = leg1Inv;
                            fxLeg2Sym = leg2;
                            fxLeg2Invert = leg2Inv;
                        }
                    }
                }
            }

            result[symbol] = new PlannedSymbolHistoryWindow(
                Symbol: symbol,
                RequiredEarliestUtcMs: earliestUtcMs,
                IsQuoteEur: isQuoteEur,
                FxToEurSymbol: fxSym,
                FxInvert: fxInvert,
                FxLeg2ToEurSymbol: fxLeg2Sym,
                FxLeg2Invert: fxLeg2Invert);

            if (!isQuoteEur && !string.IsNullOrWhiteSpace(fxSym) &&
                !string.Equals(fxSym, symbol, StringComparison.Ordinal))
            {
                RegisterOrWiden(fxSym, earliestUtcMs);
            }
            if (!isQuoteEur && !string.IsNullOrWhiteSpace(fxLeg2Sym) &&
                !string.Equals(fxLeg2Sym, symbol, StringComparison.Ordinal))
            {
                RegisterOrWiden(fxLeg2Sym, earliestUtcMs);
            }
        }

        for (var i = 0; i < tradedSymbolWindows.Count; i++)
        {
            var (sym, earliest) = tradedSymbolWindows[i];
            RegisterOrWiden(sym, earliest);
        }

        return result;
    }
}
