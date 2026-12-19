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
    private string _lastCleanSlateStatus = "";

    private void StartCleanSlateStateless()
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            _cleanSlateAdapter = new CleanSlateCloudStatelessAdapter(
                CleanSlateCloudConfig.CreateLiveOperational("CTRADER_CLOUD_STATELESS_ONSTART"));
            var (ledger, currentBars) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(ledger, currentBars: currentBars);
            EmitCleanSlateStatus(
                "START",
                startup.State,
                startup.CanOpenNewRisk,
                startup.HaltReason,
                startup.PeakSnapshot,
                startup.ImmediateFloorGuardCloseIds.Count);
        }
        catch (Exception)
        {
            _cleanSlateAdapter = null;
            Print("MXM Clean-Slate stateless startup reconstruction unavailable; fail-closed, orders disabled.");
        }
    }

    private void ObserveCleanSlateStateless()
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            var (ledger, currentBars) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            if (_cleanSlateAdapter is null || _cleanSlateAdapter.State == CloudStatelessOperationalState.Uninitialized)
            {
                _cleanSlateAdapter = new CleanSlateCloudStatelessAdapter(
                    CleanSlateCloudConfig.CreateLiveOperational("CTRADER_CLOUD_STATELESS_RESYNC"));
                var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(ledger, currentBars: currentBars);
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

    private (CloudBrokerLedgerSnapshot Ledger, IReadOnlyDictionary<string, CloudBarQuote> CurrentBars) CaptureCleanSlateBrokerLedger(long capturedAtUtcMs)
    {
        var rawTransactions = Transactions.ToArray();
        var cashFlows = new List<CloudBrokerCashFlowRaw>(rawTransactions.Length);
        for (var i = 0; i < rawTransactions.Length; i++)
        {
            var t = rawTransactions[i];
            var typeStr = t.Type.ToString();
            var rawAmt = double.IsFinite(t.Amount) ? (decimal)t.Amount : 0m;
            var balAfter = double.IsFinite(t.Balance) ? (decimal)t.Balance : -1m;
            // MC-26 R1-M1: preserve non-positive inferred pre-cash-flow equity so post-initial
            // corrupted transactions fail closed instead of silently falling back to null.
            var preCfEquity = CleanSlateBrokerLedgerBridge.InferPreCashFlowEquityEur(typeStr, rawAmt, t.Equity);
            cashFlows.Add(new CloudBrokerCashFlowRaw(
                TransactionId: t.Id,
                TimestampUtcMs: Stamp(t.Time),
                TransactionType: typeStr,
                SignedAmountEur: rawAmt,
                BalanceAfterEur: balAfter,
                PreCashFlowEquityEur: preCfEquity));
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
                AfterSameTimestampCashFlows: false));
        }

        var rawPositions = Positions.ToArray();
        var openPositions = new List<CloudBrokerOpenPositionRaw>(rawPositions.Length);
        var currentBars = new Dictionary<string, CloudBarQuote>(rawPositions.Length, StringComparer.Ordinal);
        for (var i = 0; i < rawPositions.Length; i++)
        {
            var p = rawPositions[i];
            var sym = Symbols.GetSymbol(p.SymbolName);

            // MC-26 R1-B4: NEVER fall back to quoteToEur = 1m when symbol or conversion is unavailable.
            decimal quoteToEur = 0m;
            if (sym is not null && sym.QuoteAsset is not null && Account.Asset is not null)
            {
                var converted = AssetConverter.Convert(1d, sym.QuoteAsset, Account.Asset);
                if (double.IsFinite(converted) && converted > 0d)
                    quoteToEur = (decimal)converted;
            }

            var entryPrice = double.IsFinite(p.EntryPrice) && p.EntryPrice > 0d ? (decimal)p.EntryPrice : 0m;
            // MC-26 R1-B4: NEVER fabricate a 1% StopLoss when p.StopLoss is missing or invalid;
            // pass 0m so CleanSlateBrokerLedgerBridge fails closed and triggers FloorGuard protection.
            var stopPrice = p.StopLoss.HasValue && double.IsFinite(p.StopLoss.Value) && p.StopLoss.Value > 0d
                ? (decimal)p.StopLoss.Value
                : 0m;
            var tickSize = sym is not null && double.IsFinite(sym.TickSize) && sym.TickSize > 0d ? (decimal)sym.TickSize : 0m;

            // MC-26 R1-B4: capture real live Bid/Ask quotes for FloorGuard; omit invalid quotes so bridge fails closed.
            if (sym is not null &&
                quoteToEur > 0m &&
                double.IsFinite(sym.Bid) &&
                double.IsFinite(sym.Ask) &&
                sym.Bid > 0d &&
                sym.Ask >= sym.Bid &&
                !currentBars.ContainsKey(p.SymbolName))
            {
                var bid = (decimal)sym.Bid;
                var ask = (decimal)sym.Ask;
                var mid = (bid + ask) / 2m;
                currentBars[p.SymbolName] = new CloudBarQuote(
                    TimestampUtcMs: capturedAtUtcMs,
                    Symbol: p.SymbolName,
                    AssetClass: "LIVE_BROKER",
                    Factor: p.SymbolName,
                    Family: "CLEAN_SLATE",
                    Bid: bid,
                    Ask: ask,
                    High: ask,
                    Low: bid,
                    EurPerUnitPerPrice: quoteToEur,
                    MarginPerUnitEur: 0m,
                    EntryCostPerUnitEur: 0m,
                    CloseCostPerUnitEur: 0m,
                    AdverseSlippagePrice: tickSize,
                    GapFractionQ99: 0.005m,
                    CanCrossClose: false,
                    MinVolumeUnits: sym.VolumeInUnitsMin > 0d && double.IsFinite(sym.VolumeInUnitsMin) ? (decimal)sym.VolumeInUnitsMin : 1m,
                    VolumeStepUnits: sym.VolumeInUnitsStep > 0d && double.IsFinite(sym.VolumeInUnitsStep) ? (decimal)sym.VolumeInUnitsStep : 1m,
                    MaxVolumeUnits: sym.VolumeInUnitsMax > 0d && double.IsFinite(sym.VolumeInUnitsMax) ? (decimal)sym.VolumeInUnitsMax : 1m,
                    CostBps: 0d,
                    ObservedMarketPrice: mid);
            }

            openPositions.Add(new CloudBrokerOpenPositionRaw(
                PositionId: p.Id.ToString(CultureInfo.InvariantCulture),
                Symbol: p.SymbolName,
                Factor: p.SymbolName,
                Family: "CLEAN_SLATE",
                Direction: p.TradeType == TradeType.Buy ? 1 : -1,
                VolumeUnits: double.IsFinite(p.VolumeInUnits) ? (decimal)p.VolumeInUnits : 0m,
                EntryTimeUtcMs: Stamp(p.EntryTime),
                EntryPrice: entryPrice,
                StopPrice: stopPrice,
                AdverseSlippagePrice: tickSize,
                EurPerUnitPerPrice: quoteToEur,
                GapFractionQ99: 0.005m,
                CanCrossClose: false,
                EntryCostEur: double.IsFinite(p.Commissions) ? Math.Abs((decimal)p.Commissions) : 0m,
                CloseCostEur: double.IsFinite(p.Commissions) ? Math.Abs((decimal)p.Commissions) : 0m,
                MinimumCommissionEur: 0m,
                SwapPerDayPerUnitEur: 0m,
                MarginEur: double.IsFinite(p.Margin) ? (decimal)p.Margin : -1m,
                FloatingNetProfitEur: double.IsFinite(p.NetProfit) ? (decimal)p.NetProfit : 0m,
                BarsHeld: 0));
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
            OpenPositions: openPositions);

        return (ledger, currentBars);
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
