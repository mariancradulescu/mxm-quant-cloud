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

    [Parameter("Clean-Slate dry-run OnBar evaluation (NO REAL ORDERS)", DefaultValue = true)]
    public bool EnableCleanSlateOnBarDryRun { get; set; } = true;

    [Parameter("Clean-Slate execution enabled (locked false in W4-A)", DefaultValue = false)]
    public bool EnableCleanSlateExecution { get; set; } = false;

    [Parameter("Clean-Slate multi-symbol evaluation universe (comma separated; blank = read-only research universe)", DefaultValue = "")]
    public string CleanSlateEvaluationUniverse { get; set; } = "";

    private CleanSlateCloudStatelessAdapter? _cleanSlateAdapter;
    private CleanSlateHistoryLoader? _cleanSlateHistoryLoader;
    private IReadOnlyDictionary<string, HistoricalSymbolCoverage>? _cleanSlateHistoricalCoverage;
    private CleanSlateTickHistoryLoader? _cleanSlateTickHistoryLoader;
    private PreFlowMarketEvidence? _cleanSlatePreFlowEvidence;
    private CleanSlateTickHistoryLoader? _cleanSlateLiveTickRefreshLoader;
    private long _cleanSlatePreFlowEvidenceCoverageEndUtcMs = long.MinValue;
    private readonly DryRunExecutionGateway _cleanSlateDryRunGateway = new();
    private long _lastCleanSlateClosedBarMs = long.MinValue;
    private string _lastCleanSlateStatus = "";

    /// <summary>
    /// IA-1285-M3 (TEAM_DIRECTION_2026-12-24_2337): every cBot adapter (START, START_MFE, RESYNC, HALT) uses the SAME config: chart
    /// timeframe bar period and the restart-grade intrabar peak, so a continuous session and a restart observe the intrabar floating
    /// peak through the same reconstruction over the same authentic broker M1 history (no live/restart divergence).
    /// </summary>
    private CleanSlateCloudConfig CreateCleanSlateLiveConfig(string provenance) =>
        CleanSlateCloudConfig.CreateCBotLive(provenance, CleanSlateOrderLabel.ResolveCanonicalTimeFramePeriodMs(TimeFrame?.ToString()));

    /// <summary>
    /// IA-1285-M1: real closed-bar OHLC for every exposure/roster symbol at the evaluated closed bar. For each symbol (chart symbol,
    /// open positions, deals closed in (open, close] of the bar, and every symbol whose contract terms were resolved in this capture),
    /// reads the broker bar series of the chart timeframe (MarketData.GetBars) and takes the CLOSED bar whose open time equals
    /// closedBarOpenMs exactly. Only then the quote carries the real High/Low with IntrabarRangeObserved = true; a symbol without that
    /// exact closed bar gets no range quote (no invented range). Observation-only: never added to the evaluated universe.
    /// </summary>
    private List<CloudBarQuote> BuildCleanSlateIntrabarRangeBars(
        long closedBarOpenMs,
        long barPeriodMs,
        Bars chartBars,
        CloudBarQuote chartQuote,
        IReadOnlyDictionary<string, CloudBarQuote> currentBars,
        CloudBrokerLedgerSnapshot ledger)
    {
        var symbols = new SortedSet<string>(StringComparer.Ordinal) { chartQuote.Symbol };
        foreach (var k in currentBars.Keys) symbols.Add(k);
        if (ledger.OpenPositions is not null)
            foreach (var p in ledger.OpenPositions)
                if (p is not null && !string.IsNullOrWhiteSpace(p.Symbol)) symbols.Add(p.Symbol);
        if (ledger.ClosedDeals is not null)
            foreach (var d in ledger.ClosedDeals)
                if (d is not null && !string.IsNullOrWhiteSpace(d.Symbol) && d.TimestampUtcMs > closedBarOpenMs && d.TimestampUtcMs <= closedBarOpenMs + barPeriodMs)
                    symbols.Add(d.Symbol);

        var result = new List<CloudBarQuote>(symbols.Count);
        foreach (var s in symbols)
        {
            try
            {
                var baseQuote = string.Equals(s, chartQuote.Symbol, StringComparison.Ordinal)
                    ? chartQuote
                    : (currentBars.TryGetValue(s, out var cq) ? cq : null);
                if (baseQuote is null) continue;
                var series = string.Equals(s, SymbolName, StringComparison.Ordinal)
                    ? chartBars
                    : (Symbols.Exists(s) ? MarketData.GetBars(TimeFrame, s) : null);
                if (series is null || series.Count < 2) continue;
                var rangeQuote = CleanSlateBrokerLedgerBridge.TryBuildClosedBarRangeQuote(baseQuote, closedBarOpenMs, series.Count,
                    i => Stamp(series.OpenTimes[i]), i => series.HighPrices[i], i => series.LowPrices[i]);
                if (rangeQuote is not null) result.Add(rangeQuote);
            }
            catch (Exception)
            {
                // unavailable series: no range quote for this symbol (no invented range; restart-grade reconstruction stays authoritative)
            }
        }
        return result;
    }

    private void StartCleanSlateStateless()
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            _cleanSlateAdapter = new CleanSlateCloudStatelessAdapter(
                CreateCleanSlateLiveConfig("CTRADER_CLOUD_STATELESS_ONSTART"));
            _cleanSlateHistoricalCoverage = null;
            _cleanSlatePreFlowEvidence = null;
            _cleanSlatePreFlowEvidenceCoverageEndUtcMs = long.MinValue;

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
                // No position history to collect: the extracted coverage is the (complete) empty set; kept for RESYNC.
                _cleanSlateHistoricalCoverage = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
                var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(
                    ledger,
                    currentBars: currentBars,
                    historicalCoverage: _cleanSlateHistoricalCoverage,
                    requireHistoricalPeakCoverage: true);
                EmitCleanSlateStatus(
                    "START",
                    startup.State,
                    startup.CanOpenNewRisk,
                    startup.HaltReason,
                    startup.PeakSnapshot,
                    startup.ImmediateFloorGuardCloseIds.Count);
                WarmupCleanSlateMhTsrIfNeeded(Stamp(Server.TimeInUtc));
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
                CreateCleanSlateLiveConfig("CTRADER_CLOUD_STATELESS_ONSTART"));

            var (ledger, _, contractFailure) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            if (contractFailure is not null)
            {
                _cleanSlateAdapter.HaltFailClosed(contractFailure);
                Print("MXM Clean-Slate contract terms fail-closed after history load: {0}; orders disabled.", contractFailure);
                return;
            }

            // Gate 1 (2026-12-24 17:33): extract the broker's native bid/ask tick history for every cash flow with unknown
            // pre-flow equity so PreCashFlowEquityIntervalBuilder can demonstrate [L, H] at restart. Failure => fail-closed.
            var traded = CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(ledger);
            if (traded.Count == 0)
            {
                CompleteCleanSlateStartupReconstruction(coverage, null);
                return;
            }

            var tradedWindows = new List<(string Symbol, long EarliestEntryUtcMs)>(traded.Count);
            foreach (var kv in traded) tradedWindows.Add((kv.Key, kv.Value));
            var plans = CleanSlateSymbolHistoryPlanner.PlanWindows(
                tradedWindows,
                s => Symbols.Exists(s) ? Symbols.GetSymbol(s)?.QuoteAsset?.Name : null,
                s => Symbols.Exists(s),
                Account.Asset?.Name ?? "EUR");
            var conversions = CleanSlatePreFlowEvidenceFactory.BuildConversions(plans, traded.Keys);
            var loads = CleanSlatePreFlowEvidenceFactory.PlanTickLoads(traded, conversions);
            _cleanSlateAdapter.BeginReconstructing("PRE_FLOW_EVIDENCE_LOADING_NATIVE_TICKS");
            _cleanSlateTickHistoryLoader = new CleanSlateTickHistoryLoader(MarketData);
            _cleanSlateTickHistoryLoader.BeginLoad(loads, extracted =>
            {
                PreFlowMarketEvidence? evidence = null;
                try { evidence = CleanSlatePreFlowEvidenceFactory.BuildEvidence(extracted, conversions); }
                catch (Exception) { evidence = null; } // builder then refuses MARKET_EVIDENCE_MISSING (fail-closed)
                CompleteCleanSlateStartupReconstruction(coverage, evidence);
            });
        }
        catch (Exception)
        {
            _cleanSlateAdapter = null;
            Print("MXM Clean-Slate stateless MFE startup reconstruction exception; fail-closed, orders disabled.");
        }
    }

    private static long LastTickUtcMs(PreFlowMarketEvidence? evidence)
    {
        var last = long.MinValue;
        if (evidence?.QuoteSeries is null) return last;
        foreach (var kv in evidence.QuoteSeries)
        {
            var ticks = kv.Value?.Ticks;
            if (ticks is { Count: > 0 } && ticks[ticks.Count - 1].TimestampUtcMs > last) last = ticks[ticks.Count - 1].TimestampUtcMs;
        }
        return last;
    }

    /// <summary>
    /// Continuous operation (TEAM_DIRECTION 2026-12-24 17:35 / 17:43): while ANY unknown-pre-equity cash flow with unexcluded
    /// exposure is not spanned by the extracted ticks (no non-truncated series with a recorded tick at/after the flow), the cBot
    /// re-extracts the native tick history — repeatedly, throttled to one bounded extraction per
    /// CleanSlatePreFlowTickRefreshIntervalMs, until the extraction spans the flow — and always adopts the NEWEST extraction (what a
    /// restart would extract now). Until then sync keeps refusing the flow (fail-closed): new risk stays suspended.
    /// </summary>
    private const long CleanSlatePreFlowTickRefreshIntervalMs = 60_000L;
    private long _cleanSlateLastTickRefreshStartUtcMs = long.MinValue;

    private void MaybeRefreshCleanSlatePreFlowEvidence(CloudBrokerLedgerSnapshot ledger)
    {
        try
        {
            if (_cleanSlateLiveTickRefreshLoader is { IsLoading: true } || ledger?.CashFlows is null) return;
            var traded = CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(ledger);
            if (traded.Count == 0) return;

            var tradedWindows = new List<(string Symbol, long EarliestEntryUtcMs)>(traded.Count);
            foreach (var kv in traded) tradedWindows.Add((kv.Key, kv.Value));
            var plans = CleanSlateSymbolHistoryPlanner.PlanWindows(
                tradedWindows,
                s => Symbols.Exists(s) ? Symbols.GetSymbol(s)?.QuoteAsset?.Name : null,
                s => Symbols.Exists(s),
                Account.Asset?.Name ?? "EUR");
            var conversions = CleanSlatePreFlowEvidenceFactory.BuildConversions(plans, traded.Keys);
            var loads = CleanSlatePreFlowEvidenceFactory.PlanTickLoads(traded, conversions);
            if (CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(_cleanSlatePreFlowEvidence, ledger, loads)) return;
            var now = ledger.CapturedAtUtcMs;
            if (_cleanSlateLastTickRefreshStartUtcMs != long.MinValue && now - _cleanSlateLastTickRefreshStartUtcMs < CleanSlatePreFlowTickRefreshIntervalMs) return;
            _cleanSlateLastTickRefreshStartUtcMs = now;

            _cleanSlateLiveTickRefreshLoader ??= new CleanSlateTickHistoryLoader(MarketData);
            _cleanSlateLiveTickRefreshLoader.BeginLoad(loads, extracted =>
            {
                try
                {
                    var evidence = CleanSlatePreFlowEvidenceFactory.BuildEvidence(extracted, conversions);
                    _cleanSlatePreFlowEvidence = evidence;
                    _cleanSlatePreFlowEvidenceCoverageEndUtcMs = LastTickUtcMs(evidence);
                    _cleanSlateAdapter?.UpdateSessionPreFlowEvidence(evidence);
                }
                catch (Exception)
                {
                    // keep previous evidence; the interval builder keeps refusing the uncovered flow (fail-closed); next sync retries
                }
            });
        }
        catch (Exception)
        {
            // refresh unavailable: no evidence change, sync stays fail-closed for the uncovered flow
        }
    }

    /// <summary>
    /// Live/restart parity (17:35): coverage passed to every live sync = the extraction a restart would perform now. Positions on
    /// symbols not yet loaded trigger a bounded background history load; until it completes the coverage lacks the symbol, so the
    /// adapter's restart-parity shadow reports a coverage gap and new risk stays held (fail-closed).
    /// </summary>
    private CleanSlateHistoryLoader? _cleanSlateLiveHistoryLoader;

    private IReadOnlyDictionary<string, HistoricalSymbolCoverage>? RefreshCleanSlateLiveCoverage(CloudBrokerLedgerSnapshot ledger)
    {
        try
        {
            var windows = BuildSymbolHistoryWindows(CleanSlateBrokerLedgerBridge.ExtractHistoricalPositionIntervals(ledger));
            var symbols = new List<string>(windows.Count);
            foreach (var w in windows) symbols.Add(w.Symbol);
            var current = _cleanSlateLiveHistoryLoader ?? _cleanSlateHistoryLoader;
            if (current is not null && current.CoversSymbols(symbols))
                return current.BuildCurrentCoverage();
            if (_cleanSlateLiveHistoryLoader is { IsReconstructing: true })
                return current?.BuildCurrentCoverage() ?? new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
            if (windows.Count == 0)
                return new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
            var loader = new CleanSlateHistoryLoader(MarketData, Symbols, Account.Asset?.Name ?? "EUR");
            _cleanSlateLiveHistoryLoader = loader;
            loader.BeginLoad(windows, _ => { });
            return current?.BuildCurrentCoverage() ?? new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
        }
        catch (Exception)
        {
            return null; // IA4-m2: caller invalidates the session coverage => restart-parity hold until a successful refresh
        }
    }

    private void CompleteCleanSlateStartupReconstruction(
        IReadOnlyDictionary<string, HistoricalSymbolCoverage> coverage,
        PreFlowMarketEvidence? preFlowEvidence)
    {
        if (!EnableCleanSlateStatelessObservation)
            return;

        try
        {
            _cleanSlatePreFlowEvidence = preFlowEvidence;
            _cleanSlatePreFlowEvidenceCoverageEndUtcMs = LastTickUtcMs(preFlowEvidence);
            _cleanSlateAdapter ??= new CleanSlateCloudStatelessAdapter(
                CreateCleanSlateLiveConfig("CTRADER_CLOUD_STATELESS_ONSTART"));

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
                requireHistoricalPeakCoverage: true,
                preFlowEvidence: preFlowEvidence);
            EmitCleanSlateStatus(
                preFlowEvidence is null ? "START_MFE" : "START_MFE_PREFLOW",
                startup.State,
                startup.CanOpenNewRisk,
                startup.HaltReason,
                startup.PeakSnapshot,
                startup.ImmediateFloorGuardCloseIds.Count);
            WarmupCleanSlateMhTsrIfNeeded(Stamp(Server.TimeInUtc));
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
                _cleanSlateTickHistoryLoader is { IsLoading: true } ||
                _cleanSlateAdapter is { State: CloudStatelessOperationalState.Reconstructing })
            {
                // Fail-closed while bounded historical peak reconstruction is still loading.
                return;
            }

            var (ledger, currentBars, contractFailure) = CaptureCleanSlateBrokerLedger(Stamp(Server.TimeInUtc));
            if (contractFailure is not null)
            {
                _cleanSlateAdapter ??= new CleanSlateCloudStatelessAdapter(
                    CreateCleanSlateLiveConfig("CTRADER_CLOUD_STATELESS_HALT"));
                _cleanSlateAdapter.HaltFailClosed(contractFailure);
                Print("MXM Clean-Slate contract terms fail-closed during observation: {0}; state=HaltedFailClosed; orders disabled.", contractFailure);
                return;
            }

            if (_cleanSlateAdapter is null || _cleanSlateAdapter.State == CloudStatelessOperationalState.Uninitialized)
            {
                _cleanSlateAdapter = new CleanSlateCloudStatelessAdapter(
                    CreateCleanSlateLiveConfig("CTRADER_CLOUD_STATELESS_RESYNC"));
                var startup = _cleanSlateAdapter.ReconstructFromBrokerLedger(
                    ledger,
                    currentBars: currentBars,
                    historicalCoverage: _cleanSlateHistoricalCoverage,
                    requireHistoricalPeakCoverage: true,
                    preFlowEvidence: _cleanSlatePreFlowEvidence);
                EmitCleanSlateStatus(
                    "RESYNC",
                    startup.State,
                    startup.CanOpenNewRisk,
                    startup.HaltReason,
                    startup.PeakSnapshot,
                    startup.ImmediateFloorGuardCloseIds.Count);
                return;
            }

            MaybeRefreshCleanSlatePreFlowEvidence(ledger);
            var liveCoverage = RefreshCleanSlateLiveCoverage(ledger);
            if (liveCoverage is null) _cleanSlateAdapter.InvalidateSessionHistoricalCoverage("CBOT_REFRESH_EXCEPTION");
            var sync = _cleanSlateAdapter.SynchronizeLiveLedgerDelta(ledger, currentBars: currentBars, preFlowEvidence: _cleanSlatePreFlowEvidence,
                historicalCoverage: liveCoverage);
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
                SwapEur: double.IsFinite(h.Swap) ? (decimal)h.Swap : null,
                Label: h.Label));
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
            if (!CloudContractTermsResolver.TryResolve(sym, Account, AssetConverter, canonicalGapReserve, out var terms, out var err, Symbols) || terms is null)
            {
                contractFailure ??= err ?? $"CONTRACT_TERMS_UNAVAILABLE:{symbolName}";
                return null;
            }

            resolvedTermsBySymbol[symbolName] = terms;
            var resolvedClass = PepperstoneSymbolTaxonomy.Classify(terms.Symbol, terms.QuoteAsset);
            currentBars[symbolName] = new CloudBarQuote(
                TimestampUtcMs: capturedAtUtcMs,
                Symbol: terms.Symbol,
                AssetClass: resolvedClass.AssetClassName,
                Factor: resolvedClass.Factor,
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
                SwapPerDayPerUnitEur: terms.WorstCaseSwapCostPerDayPerUnitEur,
                DirectionalSwapLongPerUnitEur: terms.SwapLongPerDayPerUnitEur,
                DirectionalSwapShortPerUnitEur: terms.SwapShortPerDayPerUnitEur,
                TripleSwapWeekday: terms.Swap3DaysRollover ?? DayOfWeek.Wednesday,
                PnlConversionFeeRate: terms.PnlConversionFeeRate,
                QuoteAsset: terms.QuoteAsset,
                MarketIsOpened: terms.MarketIsOpened,
                DynamicLeverageTiers: terms.DynamicLeverageTiers,
                AccountPreciseLeverage: terms.AccountPreciseLeverage,
                IntrabarRangeObserved: false); // IA-CP-i2: High/Low = Ask/Bid, no intrabar range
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
                ? TrackACostAccounting.EffectiveSideCommissionEur(terms.CloseCostPerUnitEur * vol, terms.MinimumCommissionEur)
                : -1m;

            var posClass = PepperstoneSymbolTaxonomy.Classify(p.SymbolName, terms?.QuoteAsset);
            openPositions.Add(new CloudBrokerOpenPositionRaw(
                PositionId: p.Id.ToString(CultureInfo.InvariantCulture),
                Symbol: p.SymbolName,
                Factor: posClass.Factor,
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
                BarsHeld: 0,
                Label: p.Label));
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
                ? TrackACostAccounting.EffectiveSideCommissionEur(terms.EntryCostPerUnitEur * vol, terms.MinimumCommissionEur)
                : 0m;

            var ordClass = PepperstoneSymbolTaxonomy.Classify(o.SymbolName, terms?.QuoteAsset);
            pendingOrders.Add(new CloudBrokerPendingOrderRaw(
                OrderId: $"PEND-{o.Id.ToString(CultureInfo.InvariantCulture)}",
                Symbol: o.SymbolName,
                Factor: ordClass.Factor,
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
                OrderType: o.OrderType.ToString(),
                Label: o.Label));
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

    private static List<CloudSeriesBarSample> SampleSeries(Bars? series)
    {
        var list = new List<CloudSeriesBarSample>();
        if (series is null) return list;
        for (var i = 0; i < series.Count; i++)
            list.Add(new CloudSeriesBarSample(Stamp(series.OpenTimes[i]), series.OpenPrices[i], series.HighPrices[i], series.LowPrices[i], series.ClosePrices[i]));
        return list;
    }

    private IReadOnlyList<string> ResolveCleanSlateUniverse(CloudBrokerLedgerSnapshot? ledger)
    {
        var configured = string.IsNullOrWhiteSpace(CleanSlateEvaluationUniverse) ? ReadOnlyResearchUniverse : CleanSlateEvaluationUniverse;
        return CleanSlateCloudMultiSymbolFeed.ResolveUniverse(
            SymbolName,
            configured,
            ledger?.OpenPositions?.Select(p => p.Symbol),
            ledger?.PendingOrders?.Select(o => o.Symbol));
    }

    /// <summary>
    /// Builds the synchronized CLOSED bar quote of one universe symbol at decisionBarOpenUtcMs (causal: never a forming
    /// or future bar; absent symbols are omitted). Historical ASK is reconstructed as Bid + CURRENT spread (declared
    /// approximation, unchanged from the previous single-symbol warmup).
    /// </summary>
    private CloudBarQuote? BuildSynchronizedClosedQuote(
        string symbol, long decisionBarOpenUtcMs, long barPeriodMs, long decisionCloseUtcMs, bool isChartSymbol, Bars chartBars)
    {
        if (string.IsNullOrWhiteSpace(symbol) || !Symbols.Exists(symbol)) return null;
        var series = isChartSymbol ? chartBars : MarketData.GetBars(TimeFrame, symbol);
        var samples = SampleSeries(series);
        var idx = CleanSlateCloudMultiSymbolFeed.FindSynchronizedClosedBarIndex(samples, decisionBarOpenUtcMs, barPeriodMs, decisionCloseUtcMs);
        if (idx < 0) return null;
        var sym = Symbols.GetSymbol(symbol);
        var canonicalGapReserve = ContinuousRiskConfig.Canonical.MinGapReserveFraction;
        if (!CloudContractTermsResolver.TryResolve(sym, Account, AssetConverter, canonicalGapReserve, out var terms, out _, Symbols) || terms is null)
            return null;
        var smp = samples[idx];
        if (!double.IsFinite(smp.Close) || smp.Close <= 0d || !double.IsFinite(smp.High) || !double.IsFinite(smp.Low) || !double.IsFinite(smp.Open))
            return null;
        var bid = (decimal)smp.Close;
        var spread = Math.Max(0m, terms.Ask - terms.Bid);
        var ask = bid + spread;
        var cls = PepperstoneSymbolTaxonomy.Classify(symbol, terms.QuoteAsset);
        return new CloudBarQuote(
            TimestampUtcMs: decisionBarOpenUtcMs,
            Symbol: symbol,
            AssetClass: cls.AssetClassName,
            Factor: cls.Factor,
            Family: "CLEAN_SLATE",
            Bid: bid,
            Ask: ask,
            High: Math.Max(ask, (decimal)smp.High),
            Low: Math.Min(bid, (decimal)smp.Low),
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
            ObservedMarketPrice: (bid + ask) / 2m,
            MinimumCommissionEur: terms.MinimumCommissionEur,
            SwapPerDayPerUnitEur: terms.WorstCaseSwapCostPerDayPerUnitEur,
            DirectionalSwapLongPerUnitEur: terms.SwapLongPerDayPerUnitEur,
            DirectionalSwapShortPerUnitEur: terms.SwapShortPerDayPerUnitEur,
            TripleSwapWeekday: terms.Swap3DaysRollover ?? DayOfWeek.Wednesday,
            PnlConversionFeeRate: terms.PnlConversionFeeRate,
            QuoteAsset: terms.QuoteAsset,
            MarketIsOpened: terms.MarketIsOpened,
            DynamicLeverageTiers: terms.DynamicLeverageTiers,
            AccountPreciseLeverage: terms.AccountPreciseLeverage,
            Open: (decimal)smp.Open);
    }

    private void WarmupCleanSlateMhTsrIfNeeded(long asOfUtcMs)
    {
        if (!EnableCleanSlateOnBarDryRun || _cleanSlateAdapter is null || _cleanSlateAdapter.IsMhTsrWarmedUp)
            return;
        if (_cleanSlateAdapter.State != CloudStatelessOperationalState.Operational)
            return;

        try
        {
            var symName = SymbolName;
            if (string.IsNullOrWhiteSpace(symName))
                return;
            var bars = Bars;
            if (bars is null || bars.Count < 3)
            {
                _cleanSlateAdapter.WarmupClosedBars(Array.Empty<(long, IReadOnlyList<CloudBarQuote>)>());
                return;
            }
            var barPeriodMs = CleanSlateOrderLabel.ResolveCanonicalTimeFramePeriodMs(TimeFrame?.ToString());

            // Strictly causal warmup: only closed bars strictly older than the last closed bar (index Count - 2).
            var lastWarmupIdx = bars.Count - 3;
            var firstWarmupIdx = Math.Max(0, lastWarmupIdx - 256);
            var universe = ResolveCleanSlateUniverse(null);
            var steps = new List<(long TimestampUtcMs, IReadOnlyList<CloudBarQuote> Bars)>();
            for (var i = firstWarmupIdx; i <= lastWarmupIdx; i++)
            {
                var ts = Stamp(bars.OpenTimes[i]);
                if (ts >= asOfUtcMs)
                    break;
                // The warmup bar ts is closed once the next chart bar opened; decision close = ts + period.
                var stepClose = ts + barPeriodMs;
                var quotes = new List<CloudBarQuote>(universe.Count);
                foreach (var u in universe)
                {
                    var q = BuildSynchronizedClosedQuote(u, ts, barPeriodMs, stepClose, string.Equals(u, symName, StringComparison.Ordinal), bars);
                    if (q is not null) quotes.Add(q);
                }
                if (quotes.Count > 0)
                    steps.Add((ts, quotes));
            }

            _cleanSlateAdapter.WarmupClosedBars(steps);
        }
        catch (Exception)
        {
            Print("MXM Clean-Slate causal warmup skipped due to broker data exception; dry-run only, orders=0.");
        }
    }

    private void OnCleanSlateBar()
    {
        if (!EnableCleanSlateStatelessObservation || !EnableCleanSlateOnBarDryRun)
            return;

        if (EnableCleanSlateExecution)
            Print("MXM Clean-Slate guardrail: EnableCleanSlateExecution ignored in W4-A; DryRunExecutionGateway enforced (orders=0).");

        try
        {
            if (_cleanSlateHistoryLoader is { IsReconstructing: true } ||
                _cleanSlateTickHistoryLoader is { IsLoading: true } ||
                _cleanSlateAdapter is null ||
                _cleanSlateAdapter.State == CloudStatelessOperationalState.Reconstructing)
            {
                return;
            }

            var bars = Bars;
            if (bars is null || bars.Count < 2)
                return;

            var closedIdx = bars.Count - 2;
            var closedBarOpenMs = Stamp(bars.OpenTimes[closedIdx]);
            if (closedBarOpenMs <= _lastCleanSlateClosedBarMs)
                return;

            // R1-M1: Derive barPeriodMs from canonical TimeFrame (never delta of last 2 bars across a weekend!).
            var barPeriodMs = CleanSlateOrderLabel.ResolveCanonicalTimeFramePeriodMs(TimeFrame?.ToString());

            var (ledger, currentBars, contractFailure) = CaptureCleanSlateBrokerLedger(closedBarOpenMs);
            if (contractFailure is not null)
            {
                _cleanSlateAdapter.HaltFailClosed(contractFailure);
                Print("MXM Clean-Slate OnBar contract terms fail-closed: {0}; orders=0.", contractFailure);
                return;
            }

            WarmupCleanSlateMhTsrIfNeeded(closedBarOpenMs);

            var symName = SymbolName;
            if (!currentBars.TryGetValue(symName, out var symQuote))
            {
                var sym = Symbols.Exists(symName) ? Symbols.GetSymbol(symName) : null;
                var canonicalGapReserve = ContinuousRiskConfig.Canonical.MinGapReserveFraction;
                if (!CloudContractTermsResolver.TryResolve(sym, Account, AssetConverter, canonicalGapReserve, out var terms, out var err, Symbols) || terms is null)
                {
                    _cleanSlateAdapter.HaltFailClosed(err ?? $"CONTRACT_TERMS_UNAVAILABLE:{symName}");
                    return;
                }
                var barClass = PepperstoneSymbolTaxonomy.Classify(terms.Symbol, terms.QuoteAsset);
                symQuote = new CloudBarQuote(
                    TimestampUtcMs: closedBarOpenMs,
                    Symbol: terms.Symbol,
                    AssetClass: barClass.AssetClassName,
                    Factor: barClass.Factor,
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
                    SwapPerDayPerUnitEur: terms.WorstCaseSwapCostPerDayPerUnitEur,
                    DirectionalSwapLongPerUnitEur: terms.SwapLongPerDayPerUnitEur,
                    DirectionalSwapShortPerUnitEur: terms.SwapShortPerDayPerUnitEur,
                    TripleSwapWeekday: terms.Swap3DaysRollover ?? DayOfWeek.Wednesday,
                    PnlConversionFeeRate: terms.PnlConversionFeeRate,
                    QuoteAsset: terms.QuoteAsset,
                    MarketIsOpened: terms.MarketIsOpened,
                    DynamicLeverageTiers: terms.DynamicLeverageTiers,
                    AccountPreciseLeverage: terms.AccountPreciseLeverage,
                    IntrabarRangeObserved: false); // IA-CP-i2: High/Low = Ask/Bid, no intrabar range
            }

            // Multi-symbol synchronized causal feed: every universe symbol contributes ONLY its bar opened at
            // closedBarOpenMs and already closed at the decision instant (closedBarOpenMs + barPeriodMs). Symbols without
            // such a bar (closed market / missing history) are omitted, never carried forward or filled from the future.
            var decisionCloseUtcMs = closedBarOpenMs + barPeriodMs;
            var universeQuotes = new List<CloudBarQuote>();
            foreach (var u in ResolveCleanSlateUniverse(ledger))
            {
                try
                {
                    var q = BuildSynchronizedClosedQuote(u, closedBarOpenMs, barPeriodMs, decisionCloseUtcMs,
                        string.Equals(u, symName, StringComparison.Ordinal), bars);
                    if (q is not null) universeQuotes.Add(q);
                }
                catch (Exception)
                {
                    // Fail-closed per symbol: an unavailable symbol is omitted from this timestamp.
                }
            }
            if (universeQuotes.Count == 0)
                universeQuotes.Add(symQuote);

            // Dynamic runtime symbol eligibility strictly from actual live Account.Equity & FreeMargin (ZERO 300m).
            var eligibility = _cleanSlateAdapter.EvaluateDynamicSymbolEligibility(symQuote, ledger.EquityEur, ledger.FreeMarginEur);

            // Live/restart parity (17:35): the step's internal sync reads the same coverage/evidence a restart would extract now.
            MaybeRefreshCleanSlatePreFlowEvidence(ledger);
            var stepCoverage = RefreshCleanSlateLiveCoverage(ledger);
            if (stepCoverage is null) _cleanSlateAdapter.InvalidateSessionHistoricalCoverage("CBOT_REFRESH_EXCEPTION");
            else _cleanSlateAdapter.UpdateSessionHistoricalCoverage(stepCoverage);
            _cleanSlateAdapter.UpdateSessionPreFlowEvidence(_cleanSlatePreFlowEvidence);
            var intrabarRangeBars = BuildCleanSlateIntrabarRangeBars(closedBarOpenMs, barPeriodMs, bars, symQuote, currentBars, ledger);
            // IA-CP-M4: OnBar runs when the next bar opens (decision close = fill-bar open). The open of that forming bar is
            // already known and is exactly the next-open fill price used by Replay/Wave2Eval. Supply it so a held entry decided
            // on this close is released or abandoned now, at the fill-bar open, not one bar later.
            var nextBarOpenBySymbol = new Dictionary<string, decimal?>(StringComparer.Ordinal);
            foreach (var q in universeQuotes)
            {
                try
                {
                    var series = string.Equals(q.Symbol, symName, StringComparison.Ordinal) ? bars : MarketData.GetBars(TimeFrame, q.Symbol);
                    if (series is null || series.Count < 1) continue;
                    var last = series.Count - 1;
                    if (Stamp(series.OpenTimes[last]) != decisionCloseUtcMs) continue; // no forming bar opened at this decision close
                    var o = series.OpenPrices[last];
                    nextBarOpenBySymbol[q.Symbol] = double.IsFinite(o) && o > 0d ? (decimal)o : null;
                }
                catch (Exception)
                {
                    // Next open unavailable: the symbol is omitted. IA-CP-m6: the adapter defers the planned CLOSE
                    // resolution (counted in NextOpenFormingBarMissingDeferred) instead of treating it as unexecuted.
                    // A held entry resolved only at the close of the fill bar expires fail-closed (IA-CP-M5/m7).
                }
            }

            var eval = _cleanSlateAdapter.EvaluateClosedBarTimestamp(
                closedBarOpenMs,
                universeQuotes,
                ledger,
                intrabarRangeBars: intrabarRangeBars,
                postSizingMarginEstimator: (s, dir, vol) =>
                {
                    if (!Symbols.Exists(s)) return null;
                    var brokerSym = Symbols.GetSymbol(s);
                    if (brokerSym is null) return null;
                    var est = brokerSym.GetEstimatedMargin(dir > 0 ? TradeType.Buy : TradeType.Sell, (double)vol);
                    return double.IsFinite(est) && est > 0d ? (decimal)est : null;
                },
                fillTimeQuoteProvider: s =>
                {
                    if (!Symbols.Exists(s)) return null;
                    var liveSym = Symbols.GetSymbol(s);
                    if (liveSym is null || !double.IsFinite(liveSym.Bid) || liveSym.Bid <= 0d ||
                        !double.IsFinite(liveSym.Ask) || liveSym.Ask < liveSym.Bid)
                        return null;
                    var baseBar = currentBars.TryGetValue(s, out var cb) ? cb : symQuote;
                    var liveBid = (decimal)liveSym.Bid;
                    var liveAsk = (decimal)liveSym.Ask;
                    return baseBar with { Bid = liveBid, Ask = liveAsk, ObservedMarketPrice = (liveBid + liveAsk) / 2m };
                },
                nextBarOpenBySymbol: nextBarOpenBySymbol);
            _lastCleanSlateClosedBarMs = closedBarOpenMs;

            // R1-M1: Count actual closed bars per open position's symbol (immune to weekends/holidays).
            var closedBarTimesBySymbol = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal);
            for (var i = 0; i < ledger.OpenPositions.Count; i++)
            {
                var posSym = ledger.OpenPositions[i].Symbol;
                if (string.IsNullOrWhiteSpace(posSym) || closedBarTimesBySymbol.ContainsKey(posSym))
                    continue;
                var symBars = string.Equals(posSym, symName, StringComparison.Ordinal)
                    ? bars
                    : (Symbols.Exists(posSym) ? MarketData.GetBars(TimeFrame, posSym) : null);
                if (symBars is not null && symBars.Count >= 2)
                {
                    var times = new List<long>(symBars.Count - 1);
                    for (var b = 0; b < symBars.Count - 1; b++)
                        times.Add(Stamp(symBars.OpenTimes[b]));
                    closedBarTimesBySymbol[posSym] = times;
                }
            }

            var horizonExits = CleanSlateCloudStatelessAdapter.ComputeHorizonExitIntents(
                closedBarOpenMs,
                barPeriodMs,
                ledger.OpenPositions,
                closedBarOpenTimesBySymbol: closedBarTimesBySymbol);

            // R1-m1: Build pre-flight context per target symbol (never reuse chart SymbolName for another symbol's close).
            var preFlightBySymbol = new Dictionary<string, CloudExecutionPreFlightContext>(StringComparer.Ordinal);
            CloudExecutionPreFlightContext GetPreFlight(string targetSym)
            {
                if (!preFlightBySymbol.TryGetValue(targetSym, out var ctx))
                {
                    ctx = BuildDryRunPreFlightContext(targetSym, ledger);
                    preFlightBySymbol[targetSym] = ctx;
                }
                return ctx;
            }

            // Route FloorGuard closes -> HorizonExit closes -> New Entry intents through DryRunExecutionGateway (ZERO real orders).
            for (var i = 0; i < eval.FloorGuardCloseIds.Count; i++)
            {
                var posId = eval.FloorGuardCloseIds[i];
                var pos = ledger.OpenPositions.FirstOrDefault(p => string.Equals(p.PositionId, posId, StringComparison.Ordinal));
                if (pos is null) continue;
                _cleanSlateDryRunGateway.SubmitClose(
                    new CloudCloseExecutionRequest(closedBarOpenMs, pos.PositionId, pos.Symbol, pos.VolumeUnits, "FLOOR_GUARD"),
                    GetPreFlight(pos.Symbol));
            }

            for (var i = 0; i < horizonExits.Count; i++)
            {
                var hx = horizonExits[i];
                _cleanSlateDryRunGateway.SubmitClose(
                    new CloudCloseExecutionRequest(closedBarOpenMs, hx.PositionId, hx.Symbol, hx.VolumeUnits, hx.Reason),
                    GetPreFlight(hx.Symbol));
            }

            // Causal HOLD/REDUCE/CLOSE advisories for EXISTING positions -> DryRunExecutionGateway (ZERO real orders).
            var mgmt = eval.ActiveManagementIntents;
            if (mgmt is not null)
            {
                for (var i = 0; i < mgmt.Count; i++)
                {
                    var m = mgmt[i];
                    if (!m.InputValid || m.CloseVolumeUnits <= 0m) continue;
                    if (m.Action != ActivePositionAction.Close && m.Action != ActivePositionAction.Reduce) continue;
                    if (eval.FloorGuardCloseIds.Contains(m.PositionId)) continue;
                    if (horizonExits.Any(h => string.Equals(h.PositionId, m.PositionId, StringComparison.Ordinal))) continue;
                    _cleanSlateDryRunGateway.SubmitClose(
                        new CloudCloseExecutionRequest(closedBarOpenMs, m.PositionId, m.Symbol, m.CloseVolumeUnits, m.ExitReason),
                        GetPreFlight(m.Symbol));
                }
            }

            if (eligibility.IsEligible && eval.CanOpenNewRisk && eval.AdvisoryOrderIntents.Count > 0)
            {
                // R1-M3: Compute REAL Held + Pending WCL & per-Factor WCL from the broker book (never 0m placeholders).
                var bookOk = CleanSlateBrokerLedgerBridge.TryBuildBookExposures(
                    ledger.OpenPositions, ledger.PendingOrders, currentBars, out var liveBookExposures, out _);
                // Wave 1A B1 + follow-up M-N1: the ONLY book WCL / notional source consumed at fill is the Core CleanSlateFillBookRisk
                // (validated EFFECTIVE Core WCL with the asset-class / flash-gap floor, never the base WCL). This file needs the cTrader
                // runtime and is not compiled by Mxm.Checks: lint D1-FILL-BOOK pins that the fill request below takes both WCL values
                // from fillBook and that no WCL is computed here.
                var revalRiskConfig = _cleanSlateAdapter?.Config.RiskConfig ?? ContinuousRiskConfig.Canonical;
                var fillBook = CleanSlateFillBookRisk.FromBook(revalRiskConfig, bookOk ? liveBookExposures : null);
                decimal runningUsedMargin = ledger.MarginEur;
                decimal runningFreeMargin = ledger.FreeMarginEur;

                for (var i = 0; i < eval.AdvisoryOrderIntents.Count; i++)
                {
                    var intent = eval.AdvisoryOrderIntents[i];
                    var label = intent.IdempotentLabel
                        ?? CleanSlateOrderLabel.Format(intent.HorizonBars, intent.Symbol, intent.Direction, intent.TimestampUtcMs);
                    var preFlight = GetPreFlight(intent.Symbol);
                    var intentSym = Symbols.Exists(intent.Symbol) ? Symbols.GetSymbol(intent.Symbol) : null;
                    var intentQuote = currentBars.TryGetValue(intent.Symbol, out var iq) ? iq : symQuote;
                    CleanSlateFillRevalidationRequest? revalReq = null;
                    decimal fillNotionalPerUnitEur = 0m;
                    if (bookOk &&
                        intentSym is not null &&
                        double.IsFinite(intentSym.Bid) && intentSym.Bid > 0d &&
                        double.IsFinite(intentSym.Ask) && intentSym.Ask >= intentSym.Bid)
                    {
                        var intentClass = PepperstoneSymbolTaxonomy.Classify(intent.Symbol, intentQuote.QuoteAsset);
                        var estSwap = CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
                            intentQuote.SwapPerDayPerUnitEur,
                            intent.TimestampUtcMs,
                            Math.Max(1, intent.HorizonBars),
                            intentQuote.RolloverUtcMinute,
                            intentQuote.TripleSwapWeekday,
                            intentQuote.ChargeSwapAtWeekends);
                        // Wave 1A follow-up m-N2 (E488 in Cloud): the ONE Core order-margin basis (tiered marginal margin over the existing
                        // same-symbol notional of the running book); GetEstimatedMargin is only a conservative floor. Unavailable -> fail-closed.
                        var fillRefPrice = intent.Direction > 0 ? (decimal)intentSym.Ask : (decimal)intentSym.Bid;
                        var reqMarginOrNull = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(
                            intent.VolumeUnits, fillRefPrice, intentQuote.EurPerUnitPerPrice,
                            intentQuote.DynamicLeverageTiers, intentQuote.AccountPreciseLeverage,
                            fillBook.ExistingSymbolNotionalEur(intent.Symbol),
                            CloudContractTermsResolver.TryEstimateMarginEur(intentSym, intent.Direction, intent.VolumeUnits),
                            brokerEstimateSupplied: true);
                        if (reqMarginOrNull is decimal reqMargin)
                        {
                            fillNotionalPerUnitEur = fillRefPrice * intentQuote.EurPerUnitPerPrice;
                            revalReq = new CleanSlateFillRevalidationRequest(
                                Symbol: intent.Symbol,
                                Factor: intentClass.Factor,
                                Direction: intent.Direction,
                                VolumeUnits: intent.VolumeUnits,
                                DecisionEntryPrice: intent.EntryPrice,
                                StopPrice: intent.StopPrice,
                                DecisionSpreadPrice: Math.Max(0m, intentQuote.Ask - intentQuote.Bid),
                                CurrentBid: (decimal)intentSym.Bid,
                                CurrentAsk: (decimal)intentSym.Ask,
                                EurPerUnitPerPrice: intentQuote.EurPerUnitPerPrice,
                                AdverseSlippagePrice: intentQuote.AdverseSlippagePrice,
                                GapFractionQ99: intentQuote.GapFractionQ99,
                                CanCrossClose: intentQuote.CanCrossClose,
                                EntryCostPerUnitEur: intentQuote.EntryCostPerUnitEur,
                                CloseCostPerUnitEur: intentQuote.CloseCostPerUnitEur,
                                MinimumCommissionEur: intentQuote.MinimumCommissionEur,
                                EstimatedSwapPerUnitEur: estSwap,
                                PnlConversionFeeRate: intentQuote.PnlConversionFeeRate,
                                IsEurQuoted: intentClass.IsEurQuoted,
                                ExpectedGrossPerUnitEur: intent.ExpectedGrossPerUnitEur,
                                CurrentEquityEur: ledger.EquityEur,
                                EffectivePeakEquityEur: eval.PeakSnapshot.EffectivePeakEquityEur,
                                CurrentUsedMarginEur: runningUsedMargin,
                                CurrentFreeMarginEur: runningFreeMargin,
                                RequiredMarginForOrderEur: reqMargin,
                                HeldPendingWorstCaseEur: fillBook.HeldPendingWorstCaseEur,
                                ExistingFactorWorstCaseEur: fillBook.ExistingFactorWorstCaseEur(intentClass.Factor),
                                RiskConfig: revalRiskConfig,
                                EnforcePositiveNetEdge: true);
                        }
                    }

                    if (revalReq is not null)
                    {
                        preFlight = preFlight with { FillRevalidation = revalReq };
                        var receipt = _cleanSlateDryRunGateway.SubmitEntry(
                            new CloudEntryExecutionRequest(
                                TimestampUtcMs: intent.TimestampUtcMs,
                                Symbol: intent.Symbol,
                                Direction: intent.Direction,
                                RequestedVolumeUnits: intent.VolumeUnits,
                                EntryPrice: intent.EntryPrice,
                                StopPrice: intent.StopPrice,
                                HorizonBars: intent.HorizonBars,
                                Label: label,
                                Reason: intent.Reason),
                            preFlight);
                        if (receipt.PreFlightPassed)
                        {
                            var revalCheck = CleanSlateFillRevalidator.Validate(revalReq with { VolumeUnits = receipt.NormalizedVolumeUnits });
                            fillBook.CommitFill(revalReq.Factor, intent.Symbol, revalCheck.UpdatedWorstCaseLossEur,
                                receipt.NormalizedVolumeUnits * fillNotionalPerUnitEur);
                            runningUsedMargin += revalReq.RequiredMarginForOrderEur;
                            runningFreeMargin = Math.Max(0m, runningFreeMargin - revalReq.RequiredMarginForOrderEur);
                        }
                    }
                    else
                    {
                        // Fail-closed: FillRevalidation remains null -> DryRunExecutionGateway rejects PREFLIGHT_MISSING_FILL_REVALIDATION.
                        _cleanSlateDryRunGateway.SubmitEntry(
                            new CloudEntryExecutionRequest(
                                TimestampUtcMs: intent.TimestampUtcMs,
                                Symbol: intent.Symbol,
                                Direction: intent.Direction,
                                RequestedVolumeUnits: intent.VolumeUnits,
                                EntryPrice: intent.EntryPrice,
                                StopPrice: intent.StopPrice,
                                HorizonBars: intent.HorizonBars,
                                Label: label,
                                Reason: intent.Reason),
                            preFlight);
                    }
                }
            }

            EmitCleanSlateStatus(
                "ONBAR_DRYRUN",
                eval.State,
                eval.CanOpenNewRisk,
                eval.HaltReason,
                eval.PeakSnapshot,
                eval.FloorGuardCloseIds.Count);
        }
        catch (Exception)
        {
            Print("MXM Clean-Slate OnBar dry-run exception; fail-closed, orders=0.");
        }
    }

    private CloudExecutionPreFlightContext BuildDryRunPreFlightContext(string symbolName, CloudBrokerLedgerSnapshot ledger)
    {
        var sym = Symbols.Exists(symbolName) ? Symbols.GetSymbol(symbolName) : null;
        var minVol = sym is not null && double.IsFinite(sym.VolumeInUnitsMin) ? (decimal)sym.VolumeInUnitsMin : 0m;
        var stepVol = sym is not null && double.IsFinite(sym.VolumeInUnitsStep) ? (decimal)sym.VolumeInUnitsStep : 0m;
        var maxVol = sym is not null && double.IsFinite(sym.VolumeInUnitsMax) ? (decimal)sym.VolumeInUnitsMax : 0m;
        var minStopPrice = sym is not null && double.IsFinite(sym.PipSize) && sym.PipSize > 0d ? (decimal)sym.PipSize : 0m;
        var marketOpen = sym?.MarketHours?.IsOpened() ?? false;
        var isTradingEnabled = sym?.IsTradingEnabled ?? false;

        var openLabels = new List<string>();
        var openIds = new List<string>();
        for (var i = 0; i < ledger.OpenPositions.Count; i++)
        {
            openIds.Add(ledger.OpenPositions[i].PositionId);
            if (!string.IsNullOrWhiteSpace(ledger.OpenPositions[i].Label))
                openLabels.Add(ledger.OpenPositions[i].Label!);
        }

        var pendingLabels = new List<string>();
        if (ledger.PendingOrders is not null)
        {
            for (var i = 0; i < ledger.PendingOrders.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(ledger.PendingOrders[i].Label))
                    pendingLabels.Add(ledger.PendingOrders[i].Label!);
            }
        }

        var historyLabels = new List<string>();
        for (var i = 0; i < ledger.ClosedDeals.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(ledger.ClosedDeals[i].Label))
                historyLabels.Add(ledger.ClosedDeals[i].Label!);
        }

        return new CloudExecutionPreFlightContext(
            IsTradingEnabled: isTradingEnabled,
            MarketHoursIsOpened: marketOpen,
            MinVolumeUnits: minVol,
            VolumeStepUnits: stepVol,
            MaxVolumeUnits: maxVol,
            MinStopLossDistancePrice: minStopPrice,
            ExistingOpenPositionLabels: openLabels,
            ExistingPendingOrderLabels: pendingLabels,
            ExistingHistoryLabels: historyLabels,
            OpenPositionIds: openIds);
    }

    public CloudDiagnosticSnapshot? GetCleanSlateDiagnosticSnapshot() =>
        _cleanSlateAdapter?.BuildDiagnosticSnapshot();

    private void EmitCleanSlateStatus(
        string phase,
        CloudStatelessOperationalState state,
        bool canOpenNewRisk,
        string? haltReason,
        CashFlowAdjustedPeakSnapshot snap,
        int floorGuardCloseCount)
    {
        var diag = _cleanSlateAdapter?.BuildDiagnosticSnapshot();
        var status = string.Format(
            CultureInfo.InvariantCulture,
            "{0}|state={1}|canOpen={2}|valid={3}|nav={4:F6}|peakNav={5:F6}|dd={6:F4}|floor={7:F2}|fg={8}|duElig={9}|duRej={10}|shMat={11}|cmSym={12}|reason={13}|orders=0",
            phase,
            state,
            canOpenNewRisk,
            snap.IsValid,
            snap.NavPerUnit,
            snap.PeakNavPerUnit,
            snap.DrawdownFraction,
            snap.FloorEur,
            floorGuardCloseCount,
            diag?.DynamicUniverse.CumulativeEligibleCount ?? 0,
            diag?.DynamicUniverse.CumulativeRejectedCount ?? 0,
            diag?.ShadowCounterfactual.MaturedEpisodes ?? 0,
            diag?.CrossMarket.ActiveSymbols ?? 0,
            haltReason ?? "NONE");
        if (!string.Equals(status, _lastCleanSlateStatus, StringComparison.Ordinal))
        {
            Print("MXM Clean-Slate stateless observation: {0}", status);
            _lastCleanSlateStatus = status;
        }
    }
}
#endif
