#if !MXM_OPERATIONAL_RECOVERY
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using cAlgo.API;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

namespace cAlgo.Robots;

public partial class MxmCloud
{
    [Parameter("Clean-Slate stateless NAV observation (NO ORDERS)", DefaultValue = true)]
    public bool EnableCleanSlateStatelessObservation { get; set; } = true;

    private CleanSlateCloudStatelessAdapter? _cleanSlateAdapter;
    private CleanSlateHistoryLoader? _cleanSlateHistoryLoader;
    private IReadOnlyDictionary<string, HistoricalSymbolCoverage>? _cleanSlateHistoricalCoverage;
    private string _lastCleanSlateStatus = "";

    private void StartCleanSlateStateless()
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            _cleanSlateAdapter = new CleanSlateCloudStatelessAdapter(
                CleanSlateCloudConfig.CreateLiveOperational("CTRADER_CLOUD_STATELESS_ONSTART"));
            _cleanSlateHistoricalCoverage = null;

            var (ledger, currentBars, contractFailure) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            if (contractFailure is not null)
            {
                _cleanSlateAdapter.HaltFailClosed(contractFailure);
                Print("MXM Clean-Slate contract terms fail-closed at startup: {0}; orders disabled.", contractFailure);
                return;
            }

            var intervals = CleanSlateBrokerLedgerBridge.ExtractHistoricalPositionIntervals(ledger);
            if (intervals.Count == 0)
            {
                var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(
                    ledger,
                    currentBars: currentBars,
                    historicalCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal),
                    requireHistoricalPeakCoverage: true);
                EmitCleanSlateStatus(
                    "START",
                    startup.State,
                    startup.CanOpenNewRisk,
                    startup.HaltReason,
                    startup.PeakSnapshot,
                    startup.ImmediateFloorGuardCloseIds.Count);
                return;
            }

            // P0.1: Enter explicit Reconstructing fail-closed state (CanOpenNewRisk = false)
            // until bounded async M1/FX history acquisition completes.
            _cleanSlateAdapter.BeginReconstructing("HISTORICAL_PEAK_LOADING_M1_AND_FX");
            var windows = BuildSymbolHistoryWindows(intervals);
            _cleanSlateHistoryLoader = new CleanSlateHistoryLoader(
                MarketData,
                Symbols,
                Account.Asset?.Name ?? "EUR");
            _cleanSlateHistoryLoader.BeginLoad(windows, OnCleanSlateHistoryLoaded);
        }
        catch (Exception)
        {
            _cleanSlateAdapter = null;
            Print("MXM Clean-Slate stateless startup reconstruction unavailable; fail-closed, orders disabled.");
        }
    }

    private void OnCleanSlateHistoryLoaded(IReadOnlyDictionary<string, HistoricalSymbolCoverage> coverage)
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            _cleanSlateHistoricalCoverage = coverage;
            _cleanSlateAdapter ??= new CleanSlateCloudStatelessAdapter(
                CleanSlateCloudConfig.CreateLiveOperational("CTRADER_CLOUD_STATELESS_ONSTART"));

            var (ledger, currentBars, contractFailure) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            if (contractFailure is not null)
            {
                _cleanSlateAdapter.HaltFailClosed(contractFailure);
                Print("MXM Clean-Slate contract terms fail-closed after history load: {0}; orders disabled.", contractFailure);
                return;
            }

            var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(
                ledger,
                currentBars: currentBars,
                historicalCoverage: coverage,
                requireHistoricalPeakCoverage: true);
            EmitCleanSlateStatus(
                "START_MFE",
                startup.State,
                startup.CanOpenNewRisk,
                startup.HaltReason,
                startup.PeakSnapshot,
                startup.ImmediateFloorGuardCloseIds.Count);
        }
        catch (Exception)
        {
            _cleanSlateAdapter = null;
            Print("MXM Clean-Slate stateless MFE startup reconstruction exception; fail-closed, orders disabled.");
        }
    }

    private void ObserveCleanSlateStateless()
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            if (_cleanSlateHistoryLoader is { IsReconstructing: true } ||
                _cleanSlateAdapter is { State: CloudStatelessOperationalState.Reconstructing })
            {
                // Fail-closed while bounded historical peak reconstruction is still loading.
                return;
            }

            var (ledger, currentBars, contractFailure) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            if (contractFailure is not null)
            {
                _cleanSlateAdapter ??= new CleanSlateCloudStatelessAdapter(
                    CleanSlateCloudConfig.CreateLiveOperational("CTRADER_CLOUD_STATELESS_HALT"));
                _cleanSlateAdapter.HaltFailClosed(contractFailure);
                Print("MXM Clean-Slate contract terms fail-closed during observation: {0}; state=HaltedFailClosed; orders disabled.", contractFailure);
                return;
            }

            if (_cleanSlateAdapter is null || _cleanSlateAdapter.State == CloudStatelessOperationalState.Uninitialized)
            {
                _cleanSlateAdapter = new CleanSlateCloudStatelessAdapter(
                    CleanSlateCloudConfig.CreateLiveOperational("CTRADER_CLOUD_STATELESS_RESYNC"));
                var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(
                    ledger,
                    currentBars: currentBars,
                    historicalCoverage: _cleanSlateHistoricalCoverage,
                    requireHistoricalPeakCoverage: true);
                EmitCleanSlateStatus(
                    "RESYNC",
                    startup.State,
                    startup.CanOpenNewRisk,
                    startup.HaltReason,
                    startup.PeakSnapshot,
                    startup.ImmediateFloorGuardCloseIds.Count);
                return;
            }

            var sync = _cleanSlateAdapter.SynchronizeLiveLedgerDelta(ledger, currentBars: currentBars);
            EmitCleanSlateStatus(
                "SYNC",
                sync.State,
                sync.CanOpenNewRisk,
                sync.HaltReason,
                sync.PeakSnapshot,
                sync.FloorGuardCloseIds.Count);
        }
        catch (Exception)
        {
            Print("MXM Clean-Slate stateless observation exception; fail-closed, orders disabled.");
        }
    }

    private static IReadOnlyList<(string Symbol, long EarliestEntryUtcMs)> BuildSymbolHistoryWindows(
        IReadOnlyList<HistoricalPositionInterval> intervals)
    {
        var earliestBySymbol = new Dictionary<string, long>(StringComparer.Ordinal);
        for (var i = 0; i < intervals.Count; i++)
        {
            var iv = intervals[i];
            if (string.IsNullOrWhiteSpace(iv.Symbol))
                continue;
            if (!earliestBySymbol.TryGetValue(iv.Symbol, out var cur) || iv.EntryTimeUtcMs < cur)
                earliestBySymbol[iv.Symbol] = iv.EntryTimeUtcMs;
        }
        var result = new List<(string Symbol, long EarliestEntryUtcMs)>(earliestBySymbol.Count);
        foreach (var kv in earliestBySymbol)
            result.Add((kv.Key, kv.Value));
        return result;
    }

    private (CloudBrokerLedgerSnapshot Ledger, IReadOnlyDictionary<string, CloudBarQuote> CurrentBars, string? ContractFailure)
        CaptureCleanSlateBrokerLedger(long capturedAtUtcMs)
    {
        var rawTransactions = Transactions.ToArray();
        var cashFlows = new List<CloudBrokerCashFlowRaw>(rawTransactions.Length);
        for (var i = 0; i < rawTransactions.Length; i++)
        {
            var t = rawTransactions[i];
            var typeStr = t.Type.ToString();
            var rawAmt = double.IsFinite(t.Amount) ? (decimal)t.Amount : 0m;
            var balAfter = double.IsFinite(t.Balance) ? (decimal)t.Balance : -1m;
            var preCfEquity = CleanSlateBrokerLedgerBridge.InferPreCashFlowEquityEur(typeStr, rawAmt, t.Equity);
            decimal? maxEq = t.MaxEquity.HasValue && double.IsFinite(t.MaxEquity.Value) && t.MaxEquity.Value > 0d
                ? (decimal)t.MaxEquity.Value
                : null;
            decimal? minEq = t.MinEquity.HasValue && double.IsFinite(t.MinEquity.Value) && t.MinEquity.Value > 0d
                ? (decimal)t.MinEquity.Value
                : null;
            cashFlows.Add(new CloudBrokerCashFlowRaw(
                TransactionId: t.Id,
                TimestampUtcMs: Stamp(t.Time),
                TransactionType: typeStr,
                SignedAmountEur: rawAmt,
                BalanceAfterEur: balAfter,
                PreCashFlowEquityEur: preCfEquity,
                MaxEquityEur: maxEq,
                MinEquityEur: minEq));
        }

        var rawHistory = History.ToArray();
        var deals = new List<CloudBrokerDealRaw>(rawHistory.Length);
        for (var i = 0; i < rawHistory.Length; i++)
        {
            var h = rawHistory[i];
            deals.Add(new CloudBrokerDealRaw(
                DealId: h.ClosingDealId,
                TimestampUtcMs: Stamp(h.ClosingTime),
                Symbol: h.SymbolName,
                NetProfitEur: double.IsFinite(h.NetProfit) ? (decimal)h.NetProfit : 0m,
                BalanceAfterEur: double.IsFinite(h.Balance) ? (decimal)h.Balance : -1m,
                AfterSameTimestampCashFlows: false,
                EntryTimeUtcMs: Stamp(h.EntryTime),
                EntryPrice: double.IsFinite(h.EntryPrice) && h.EntryPrice > 0d ? (decimal)h.EntryPrice : null,
                ClosingPrice: double.IsFinite(h.ClosingPrice) && h.ClosingPrice > 0d ? (decimal)h.ClosingPrice : null,
                Direction: h.TradeType == TradeType.Buy ? 1 : -1,
                VolumeUnits: double.IsFinite(h.VolumeInUnits) && h.VolumeInUnits > 0d ? (decimal)h.VolumeInUnits : null,
                CommissionsEur: double.IsFinite(h.Commissions) ? (decimal)h.Commissions : null,
                SwapEur: double.IsFinite(h.Swap) ? (decimal)h.Swap : null));
        }

        var canonicalGapReserve = ContinuousRiskConfig.Canonical.MinGapReserveFraction;
        var resolvedTermsBySymbol = new Dictionary<string, CloudResolvedContractTerms>(StringComparer.Ordinal);
        var currentBars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal);
        string? contractFailure = null;

        CloudResolvedContractTerms? ResolveSymbolTerms(string symbolName)
        {
            if (resolvedTermsBySymbol.TryGetValue(symbolName, out var cached))
                return cached;

            var sym = Symbols.Exists(symbolName) ? Symbols.GetSymbol(symbolName) : null;
            if (!CloudContractTermsResolver.TryResolve(sym, Account, AssetConverter, canonicalGapReserve, out var terms, out var err) || terms is null)
            {
                contractFailure ??= err ?? $"CONTRACT_TERMS_UNAVAILABLE:{symbolName}";
                return null;
            }

            resolvedTermsBySymbol[symbolName] = terms;
            currentBars[symbolName] = new CloudBarQuote(
                TimestampUtcMs: capturedAtUtcMs,
                Symbol: terms.Symbol,
                AssetClass: "LIVE_BROKER",
                Factor: terms.Symbol,
                Family: "CLEAN_SLATE",
                Bid: terms.Bid,
                Ask: terms.Ask,
                High: terms.Ask,
                Low: terms.Bid,
                EurPerUnitPerPrice: terms.EurPerUnitPerPrice,
                MarginPerUnitEur: terms.MarginPerUnitEur,
                EntryCostPerUnitEur: terms.EntryCostPerUnitEur,
                CloseCostPerUnitEur: terms.CloseCostPerUnitEur,
                AdverseSlippagePrice: terms.AdverseSlippagePrice,
                GapFractionQ99: terms.GapFractionQ99,
                CanCrossClose: terms.CanCrossClose,
                MinVolumeUnits: terms.MinVolumeUnits,
                VolumeStepUnits: terms.VolumeStepUnits,
                MaxVolumeUnits: terms.MaxVolumeUnits,
                CostBps: terms.CostBps,
                ObservedMarketPrice: terms.Mid,
                MinimumCommissionEur: terms.MinimumCommissionEur,
                SwapPerDayPerUnitEur: terms.WorstCaseSwapCostPerDayPerUnitEur);
            return terms;
        }

        var rawPositions = Positions.ToArray();
        var openPositions = new List<CloudBrokerOpenPositionRaw>(rawPositions.Length);
        for (var i = 0; i < rawPositions.Length; i++)
        {
            var p = rawPositions[i];
            var terms = ResolveSymbolTerms(p.SymbolName);
            var entryPrice = double.IsFinite(p.EntryPrice) && p.EntryPrice > 0d ? (decimal)p.EntryPrice : 0m;
            var stopPrice = p.StopLoss.HasValue && double.IsFinite(p.StopLoss.Value) && p.StopLoss.Value > 0d
                ? (decimal)p.StopLoss.Value
                : 0m;
            var vol = double.IsFinite(p.VolumeInUnits) && p.VolumeInUnits > 0d ? (decimal)p.VolumeInUnits : 0m;
            var entryComm = double.IsFinite(p.Commissions) ? Math.Abs((decimal)p.Commissions) : -1m;
            var closeComm = terms is not null && vol > 0m
                ? Math.Max(terms.CloseCostPerUnitEur * vol, terms.MinimumCommissionEur)
                : -1m;

            openPositions.Add(new CloudBrokerOpenPositionRaw(
                PositionId: p.Id.ToString(CultureInfo.InvariantCulture),
                Symbol: p.SymbolName,
                Factor: p.SymbolName,
                Family: "CLEAN_SLATE",
                Direction: p.TradeType == TradeType.Buy ? 1 : -1,
                VolumeUnits: vol,
                EntryTimeUtcMs: Stamp(p.EntryTime),
                EntryPrice: entryPrice,
                StopPrice: stopPrice,
                AdverseSlippagePrice: terms?.AdverseSlippagePrice ?? 0m,
                EurPerUnitPerPrice: terms?.EurPerUnitPerPrice ?? 0m,
                GapFractionQ99: terms?.GapFractionQ99 ?? 0m,
                CanCrossClose: terms?.CanCrossClose ?? true,
                EntryCostEur: entryComm,
                CloseCostEur: closeComm,
                MinimumCommissionEur: terms?.MinimumCommissionEur ?? 0m,
                SwapPerDayPerUnitEur: terms?.WorstCaseSwapCostPerDayPerUnitEur ?? 0m,
                MarginEur: double.IsFinite(p.Margin) ? (decimal)p.Margin : -1m,
                FloatingNetProfitEur: double.IsFinite(p.NetProfit) ? (decimal)p.NetProfit : 0m,
                BarsHeld: 0));
        }

        // P0.3: Capture real PendingOrders into the canonical Held+Pending risk book.
        var rawPending = PendingOrders.ToArray();
        var pendingOrders = new List<CloudBrokerPendingOrderRaw>(rawPending.Length);
        for (var i = 0; i < rawPending.Length; i++)
        {
            var o = rawPending[i];
            var terms = ResolveSymbolTerms(o.SymbolName);
            var sym = Symbols.Exists(o.SymbolName) ? Symbols.GetSymbol(o.SymbolName) : null;
            var vol = double.IsFinite(o.VolumeInUnits) && o.VolumeInUnits > 0d ? (decimal)o.VolumeInUnits : 0m;
            var targetPrice = double.IsFinite(o.TargetPrice) && o.TargetPrice > 0d ? (decimal)o.TargetPrice : 0m;
            var stopPrice = o.StopLoss.HasValue && double.IsFinite(o.StopLoss.Value) && o.StopLoss.Value > 0d
                ? (decimal)o.StopLoss.Value
                : 0m;
            var dir = o.TradeType == TradeType.Buy ? 1 : -1;
            var estMargin = CloudContractTermsResolver.TryEstimateMarginEur(sym, dir, vol) ?? -1m;
            var oneSideComm = terms is not null && vol > 0m
                ? Math.Max(terms.EntryCostPerUnitEur * vol, terms.MinimumCommissionEur)
                : 0m;

            pendingOrders.Add(new CloudBrokerPendingOrderRaw(
                OrderId: $"PEND-{o.Id.ToString(CultureInfo.InvariantCulture)}",
                Symbol: o.SymbolName,
                Factor: o.SymbolName,
                Family: "CLEAN_SLATE",
                Direction: dir,
                VolumeUnits: vol,
                TargetPrice: targetPrice,
                StopPrice: stopPrice,
                AdverseSlippagePrice: terms?.AdverseSlippagePrice ?? 0m,
                EurPerUnitPerPrice: terms?.EurPerUnitPerPrice ?? 0m,
                GapFractionQ99: terms?.GapFractionQ99 ?? 0m,
                CanCrossClose: terms?.CanCrossClose ?? true,
                EntryCostEur: oneSideComm,
                CloseCostEur: oneSideComm,
                MarginEur: estMargin,
                OrderType: o.OrderType.ToString()));
        }

        var ledger = new CloudBrokerLedgerSnapshot(
            AccountBinding: _accountBinding,
            Currency: Account.Asset?.Name ?? "",
            CapturedAtUtcMs: capturedAtUtcMs,
            BalanceEur: double.IsFinite(Account.Balance) ? (decimal)Account.Balance : -1m,
            EquityEur: double.IsFinite(Account.Equity) ? (decimal)Account.Equity : -1m,
            MarginEur: double.IsFinite(Account.Margin) ? (decimal)Account.Margin : -1m,
            FreeMarginEur: double.IsFinite(Account.FreeMargin) ? (decimal)Account.FreeMargin : 0m,
            CashFlows: cashFlows,
            ClosedDeals: deals,
            OpenPositions: openPositions,
            PendingOrders: pendingOrders);

        return (ledger, currentBars, contractFailure);
    }

    private void EmitCleanSlateStatus(
        string phase,
        CloudStatelessOperationalState state,
        bool canOpenNewRisk,
        string? haltReason,
        CashFlowAdjustedPeakSnapshot snap,
        int floorGuardCloseCount)
    {
        var status = string.Format(
            CultureInfo.InvariantCulture,
            "{0}|state={1}|canOpen={2}|valid={3}|nav={4:F6}|peakNav={5:F6}|dd={6:F4}|floor={7:F2}|fg={8}|reason={9}|orders=0",
            phase,
            state,
            canOpenNewRisk,
            snap.IsValid,
            snap.NavPerUnit,
            snap.PeakNavPerUnit,
            snap.DrawdownFraction,
            snap.FloorEur,
            floorGuardCloseCount,
            haltReason ?? "NONE");
        if (!string.Equals(status, _lastCleanSlateStatus, StringComparison.Ordinal))
        {
            Print("MXM Clean-Slate stateless observation: {0}", status);
            _lastCleanSlateStatus = status;
        }
    }
}
#endif
